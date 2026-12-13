using DemaConsulting.Speech.ModelManagementSubsystem;

namespace DemaConsulting.Speech.Tests.ModelManagementSubsystem;

/// <summary>
///     Unit tests for the <see cref="ModelStoreLock"/> class: the exclusive, operating-system-backed writer lock that
///     serializes writers of one model across threads, store instances and processes.
/// </summary>
public sealed class ModelStoreLockTests : IDisposable
{
    /// <summary>A short wait that keeps contention tests fast; the assertions never depend on how long it took.</summary>
    private static readonly TimeSpan ShortWait = TimeSpan.FromMilliseconds(100);

    /// <summary>A scratch directory unique to this test instance, cleaned up on dispose.</summary>
    private readonly string _testRoot;

    /// <summary>The lock file path used by the tests.</summary>
    private readonly string _lockPath;

    /// <summary>
    ///     Initializes a fresh, unique scratch directory for each test.
    /// </summary>
    public ModelStoreLockTests()
    {
        _testRoot = Path.Join(Path.GetTempPath(), "DemaConsulting.Speech.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
        _lockPath = Path.Join(_testRoot, "model-a", ".lock");
    }

    /// <summary>
    ///     Deletes the scratch directory tree created for this test instance.
    /// </summary>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testRoot))
            {
                Directory.Delete(_testRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup only; a leftover temp directory does not fail the test.
        }
    }

    /// <summary>
    ///     Proves that while one lease holds the lock a second acquire - the situation of two independent store
    ///     instances - cannot take it and reports a bounded-wait timeout.
    /// </summary>
    [Fact]
    public void ModelStoreLock_Acquire_HeldByOtherLease_TimesOutWithSpeechModelStoreException()
    {
        // Arrange
        using var first = Acquire(ShortWait);

        // Act
        var exception = Assert.Throws<SpeechModelStoreException>(() => Acquire(ShortWait));

        // Assert
        Assert.Contains("model 'a'", exception.Message);
        Assert.Contains("another process", exception.Message);
    }

    /// <summary>
    ///     Proves that disposing a lease releases the lock so a second acquire succeeds, and that disposing twice is
    ///     harmless.
    /// </summary>
    [Fact]
    public void ModelStoreLock_Dispose_ReleasesLockForNextAcquire()
    {
        // Arrange
        var first = Acquire(ShortWait);

        // Act
        first.Dispose();
        first.Dispose();
        using var second = Acquire(ShortWait);

        // Assert: the second acquire returned (it would have thrown otherwise) and the lock file was kept
        Assert.NotNull(second);
        Assert.True(File.Exists(_lockPath));
    }

    /// <summary>
    ///     Proves that the lock file is created on demand, with its directory, and left empty and in place after release.
    /// </summary>
    [Fact]
    public void ModelStoreLock_Acquire_NoFileYet_CreatesEmptyLockFileAndKeepsItAfterRelease()
    {
        // Arrange
        Assert.False(Directory.Exists(Path.GetDirectoryName(_lockPath)));

        // Act
        using (Acquire(ShortWait))
        {
            Assert.True(File.Exists(_lockPath));
        }

        // Assert
        Assert.True(File.Exists(_lockPath));
        Assert.Equal(0, new FileInfo(_lockPath).Length);
    }

    /// <summary>
    ///     Proves that a zero wait makes exactly one attempt: an immediate failure when held, and
    ///     <see cref="ModelStoreLock.TryAcquire"/> reports a held lock as <see langword="null"/> instead of throwing.
    /// </summary>
    [Fact]
    public void ModelStoreLock_TryAcquireAndZeroWait_MakeSingleAttempt()
    {
        // Arrange
        using var held = ModelStoreLock.TryAcquire(_lockPath, "model 'a'");

        // Act & Assert
        Assert.NotNull(held);
        Assert.Null(ModelStoreLock.TryAcquire(_lockPath, "model 'a'"));
        Assert.Throws<SpeechModelStoreException>(() => Acquire(TimeSpan.Zero));
    }

    /// <summary>
    ///     Proves that an asynchronous acquire is granted once the holder releases the lock.
    /// </summary>
    [Fact]
    public async Task ModelStoreLock_AcquireAsync_ReleasedWhileWaiting_IsGranted()
    {
        // Arrange: a holder that releases shortly after the waiter starts
        var holder = await AcquireAsync(ShortWait);
        var release = Task.Run(
            async () =>
            {
                await Task.Delay(150, TestContext.Current.CancellationToken);
                holder.Dispose();
            },
            TestContext.Current.CancellationToken);

        // Act
        using var waiter = await AcquireAsync(TimeSpan.FromSeconds(30));
        await release;

        // Assert
        Assert.NotNull(waiter);
    }

    /// <summary>
    ///     Proves that an asynchronous acquire that never gets the lock fails with the same clear error as the
    ///     synchronous one after its bounded wait.
    /// </summary>
    [Fact]
    public async Task ModelStoreLock_AcquireAsync_HeldByOtherLease_TimesOutWithSpeechModelStoreException()
    {
        // Arrange
        using var first = await AcquireAsync(ShortWait);

        // Act & Assert
        await Assert.ThrowsAsync<SpeechModelStoreException>(() => AcquireAsync(ShortWait));
    }

    /// <summary>
    ///     Proves that an already canceled token stops a synchronous acquire before the lock file is ever touched.
    /// </summary>
    [Fact]
    public async Task ModelStoreLock_Acquire_CanceledToken_ThrowsOperationCanceledExceptionWithoutTouchingFile()
    {
        // Arrange
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        // Act & Assert
        Assert.Throws<OperationCanceledException>(
            () => ModelStoreLock.Acquire(_lockPath, "model 'a'", TimeSpan.FromSeconds(30), canceled.Token));
        Assert.False(File.Exists(_lockPath));
    }

    /// <summary>
    ///     Proves that cancellation is honored while waiting for a held lock, asynchronously.
    /// </summary>
    [Fact]
    public async Task ModelStoreLock_AcquireAsync_CanceledWhileWaiting_ThrowsOperationCanceledException()
    {
        // Arrange
        using var held = await AcquireAsync(ShortWait);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var waiter = ModelStoreLock.AcquireAsync(_lockPath, "model 'a'", TimeSpan.FromSeconds(30), cancellation.Token);

        // Act
        await cancellation.CancelAsync();

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiter);
    }

    /// <summary>
    ///     Proves that a lock file that cannot be created (a directory occupies its path) fails fast with the store's
    ///     exception rather than waiting out the timeout as if it were contended.
    /// </summary>
    [Fact]
    public void ModelStoreLock_Acquire_LockPathIsDirectory_FailsFastWithSpeechModelStoreException()
    {
        // Arrange: a directory where the lock file should be
        Directory.CreateDirectory(_lockPath);

        // Act & Assert
        Assert.Throws<SpeechModelStoreException>(() => Acquire(TimeSpan.FromSeconds(30)));
    }

    /// <summary>
    ///     Proves that two store instances over one root contend for the same model's lock but not for different models'
    ///     locks, and that reading installed state needs no lock at all.
    /// </summary>
    [Fact]
    public void ModelStoreLock_TwoStoreInstances_ContendPerModelAndReadersNeedNoLock()
    {
        // Arrange
        var options = new SpeechModelStoreOptions { RootPathOverride = _testRoot };
        var storeA = new SpeechModelStore(options, ShortWait);
        var storeB = new SpeechModelStore(options, ShortWait);
        using var lease = storeA.AcquireLock("model-a", TestContext.Current.CancellationToken);

        // Act & Assert
        Assert.Throws<SpeechModelStoreException>(() => storeB.AcquireLock("model-a", TestContext.Current.CancellationToken));
        using (storeB.AcquireLock("model-b", TestContext.Current.CancellationToken))
        {
            Assert.False(storeB.IsInstalled("model-a"));
            Assert.Equal(storeB.GetLegacyCurrentDirectory("model-a"), storeB.GetCurrentDirectory("model-a"));
        }
    }

    /// <summary>Takes this test's lock synchronously with the given wait.</summary>
    /// <param name="wait">The bounded wait.</param>
    private ModelStoreLock Acquire(TimeSpan wait) =>
        ModelStoreLock.Acquire(_lockPath, "model 'a'", wait, TestContext.Current.CancellationToken);

    /// <summary>Takes this test's lock asynchronously with the given wait.</summary>
    /// <param name="wait">The bounded wait.</param>
    private Task<ModelStoreLock> AcquireAsync(TimeSpan wait) =>
        ModelStoreLock.AcquireAsync(_lockPath, "model 'a'", wait, TestContext.Current.CancellationToken);
}
