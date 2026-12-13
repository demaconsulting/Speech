namespace DemaConsulting.Speech.ModelManagementSubsystem;

/// <summary>
///     A lease on one model's cross-process writer lock: an operating-system-backed exclusive open of the model's
///     <c>.lock</c> file that serializes every writer (install, upgrade, activation, uninstall, cleanup) of that model
///     across threads, store instances and processes.
/// </summary>
/// <remarks>
///     <para>
///     <b>Why an OS lock</b>: the lock is the exclusive (<see cref="FileShare.None"/>) open handle itself. Windows
///     enforces it through the file sharing mode; on Unix .NET emulates the sharing mode with <c>flock</c>. Either way
///     the operating system releases it when the lease is disposed <em>and when the owning process dies</em>, so there
///     is no stale-lock, journal or recovery problem: a crashed installer never leaves a model locked. The lock file is
///     never deleted (deleting a file another process may be about to open is a classic race) and is always empty.
///     </para>
///     <para>
///     <b>Who takes it</b>: only writers. Readers (<see cref="SpeechModelStore.IsInstalled"/>,
///     <see cref="SpeechModelStore.GetCurrentDirectory"/>, a loaded recognizer or synthesizer) never touch the lock, so
///     a long install never blocks the application from using the model that is already installed.
///     </para>
///     <para>
///     <b>Bounded wait</b>: a contended acquire retries with a short back-off until its timeout elapses and then throws
///     <see cref="SpeechModelStoreException"/> with an actionable message, so a stuck or very slow other process turns
///     into a clear error rather than a hang. Permanent failures (for example an unwritable directory) fail
///     immediately with the same exception type. The lease is not re-entrant: acquiring it twice for the same model
///     contends with itself, which is why the store's public writers take it and its internal <c>...Core</c> steps
///     assume it is held. Not thread-safe once acquired: dispose it exactly once.
///     </para>
/// </remarks>
internal sealed class ModelStoreLock : IDisposable
{
    /// <summary>The first back-off delay between attempts to take a contended lock.</summary>
    private static readonly TimeSpan InitialRetryDelay = TimeSpan.FromMilliseconds(50);

    /// <summary>The longest back-off delay between attempts, so a released lock is noticed reasonably quickly.</summary>
    private static readonly TimeSpan MaximumRetryDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>The open exclusive handle that is the lock; <see langword="null"/> once disposed.</summary>
    private FileStream? _handle;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ModelStoreLock"/> class around an already exclusive handle.
    /// </summary>
    /// <param name="handle">The exclusive lock-file handle this lease owns and closes on disposal.</param>
    private ModelStoreLock(FileStream handle) => _handle = handle;

    /// <summary>
    ///     Takes the lock, waiting up to a bounded time for another holder to release it.
    /// </summary>
    /// <param name="lockFilePath">The absolute path of the lock file; its directory is created when missing.</param>
    /// <param name="description">A short phrase naming what is locked (for example <c>model 'x'</c>), used in error messages.</param>
    /// <param name="timeout">
    ///     How long to keep retrying while another holder has the lock. A zero or negative value makes exactly one attempt.
    /// </param>
    /// <param name="cancellationToken">A token observed between attempts.</param>
    /// <returns>The lease; dispose it to release the lock.</returns>
    /// <exception cref="SpeechModelStoreException">
    ///     Thrown when the lock is still held by someone else after <paramref name="timeout"/>, or when the lock file
    ///     cannot be opened for a reason that waiting cannot fix.
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled while waiting.</exception>
    /// <remarks>Blocks the calling thread between attempts; use <see cref="AcquireAsync"/> from asynchronous code.</remarks>
    public static ModelStoreLock Acquire(
        string lockFilePath,
        string description,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + timeout;
        var delay = InitialRetryDelay;
        while (true)
        {
            // Check the token first so an already canceled caller never even touches the lock file
            cancellationToken.ThrowIfCancellationRequested();
            if (TryOpen(lockFilePath, description) is { } lease)
            {
                return lease;
            }

            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                throw CreateTimeoutException(description, lockFilePath, timeout);
            }

            // Wait without exceeding the deadline, then back off so a long wait does not spin
            cancellationToken.WaitHandle.WaitOne(remaining < delay ? remaining : delay);
            delay = NextDelay(delay);
        }
    }

    /// <summary>
    ///     Takes the lock, waiting up to a bounded time without blocking the calling thread.
    /// </summary>
    /// <param name="lockFilePath">The absolute path of the lock file; its directory is created when missing.</param>
    /// <param name="description">A short phrase naming what is locked (for example <c>model 'x'</c>), used in error messages.</param>
    /// <param name="timeout">
    ///     How long to keep retrying while another holder has the lock. A zero or negative value makes exactly one attempt.
    /// </param>
    /// <param name="cancellationToken">A token observed between attempts.</param>
    /// <returns>A task producing the lease; dispose it to release the lock.</returns>
    /// <exception cref="SpeechModelStoreException">
    ///     Thrown (through the task) when the lock is still held by someone else after <paramref name="timeout"/>, or
    ///     when the lock file cannot be opened for a reason that waiting cannot fix.
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown (through the task) when <paramref name="cancellationToken"/> is canceled while waiting.</exception>
    public static async Task<ModelStoreLock> AcquireAsync(
        string lockFilePath,
        string description,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + timeout;
        var delay = InitialRetryDelay;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (TryOpen(lockFilePath, description) is { } lease)
            {
                return lease;
            }

            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                throw CreateTimeoutException(description, lockFilePath, timeout);
            }

            await Task.Delay(remaining < delay ? remaining : delay, cancellationToken).ConfigureAwait(false);
            delay = NextDelay(delay);
        }
    }

    /// <summary>
    ///     Takes the lock only if it is free right now.
    /// </summary>
    /// <param name="lockFilePath">The absolute path of the lock file; its directory is created when missing.</param>
    /// <param name="description">A short phrase naming what is locked, used in error messages.</param>
    /// <returns>The lease, or <see langword="null"/> when another holder has the lock.</returns>
    /// <exception cref="SpeechModelStoreException">Thrown when the lock file cannot be opened for a reason that waiting cannot fix.</exception>
    public static ModelStoreLock? TryAcquire(string lockFilePath, string description) =>
        TryOpen(lockFilePath, description);

    /// <summary>
    ///     Releases the lock; safe to call more than once.
    /// </summary>
    /// <remarks>Closing the handle is what releases the operating-system lock; the lock file itself is left in place.</remarks>
    public void Dispose()
    {
        _handle?.Dispose();
        _handle = null;
    }

    /// <summary>
    ///     Makes one attempt to open the lock file exclusively.
    /// </summary>
    /// <param name="lockFilePath">The absolute path of the lock file.</param>
    /// <param name="description">A short phrase naming what is locked, used in error messages.</param>
    /// <returns>The lease, or <see langword="null"/> when the file is currently open elsewhere.</returns>
    /// <exception cref="SpeechModelStoreException">Thrown when the attempt fails for a reason other than contention.</exception>
    private static ModelStoreLock? TryOpen(string lockFilePath, string description)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lockFilePath)!);
            return new ModelStoreLock(
                new FileStream(lockFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
        }
        catch (UnauthorizedAccessException ex)
        {
            // A permission failure is permanent for this attempt (Windows also reports an exclusive-open conflict
            // on a file that is being deleted this way, but this file is never deleted)
            throw new SpeechModelStoreException(
                $"Cannot lock {description}: access to '{lockFilePath}' was denied.",
                ex);
        }
        catch (IOException) when (File.Exists(lockFilePath))
        {
            // The file exists but cannot be opened exclusively: another holder has it (sharing violation on Windows,
            // flock contention on Unix), so the caller should wait and retry
            return null;
        }
        catch (IOException ex)
        {
            // The file does not exist and still could not be created: waiting cannot fix that
            throw new SpeechModelStoreException(
                $"Cannot lock {description}: the lock file '{lockFilePath}' could not be created.",
                ex);
        }
    }

    /// <summary>Builds the exception reported when the lock stays contended for the whole wait.</summary>
    /// <param name="description">A short phrase naming what is locked.</param>
    /// <param name="lockFilePath">The lock file that stayed contended.</param>
    /// <param name="timeout">The wait that elapsed.</param>
    /// <returns>An exception telling the user what happened and what to do.</returns>
    private static SpeechModelStoreException CreateTimeoutException(
        string description,
        string lockFilePath,
        TimeSpan timeout) =>
        new(
            $"Timed out after {Math.Max(0, timeout.TotalSeconds):0.#} s waiting to modify {description}: it is being " +
            $"installed or modified by another process or instance (lock file '{lockFilePath}'). " +
            "Wait for that operation to finish and try again.");

    /// <summary>Computes the next back-off delay: doubled, capped at the maximum.</summary>
    /// <param name="delay">The delay just used.</param>
    /// <returns>The delay to use after it.</returns>
    private static TimeSpan NextDelay(TimeSpan delay) =>
        delay * 2 > MaximumRetryDelay ? MaximumRetryDelay : delay * 2;
}
