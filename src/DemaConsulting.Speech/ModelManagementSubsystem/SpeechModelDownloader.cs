using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using DemaConsulting.Speech.Diagnostics;

namespace DemaConsulting.Speech.ModelManagementSubsystem;

/// <summary>
///     Orchestrates a single model's download: fetching its declared file(s) through an
///     <see cref="IModelDownloadClient"/>, verifying each against its declared SHA-256 checksum,
///     and handing a fully verified result to <see cref="SpeechModelStore"/> for installation.
/// </summary>
/// <remarks>
///     Per this library's "download integrity and progress" decision, downloads of different
///     models run fully concurrently with no pool limit, since each model is staged and installed
///     under its own isolated subtree in <see cref="SpeechModelStore"/>. A per-model-id lock
///     serializes only two concurrent <c>DownloadAsync</c> calls for the *same* model id in this instance, and the
///     store's cross-process writer lock (taken with a bounded wait; a timeout is reported as
///     <see cref="SpeechModelDownloadOutcome.IoFailure"/>) serializes writers of the same model across instances and
///     processes, so a second concurrent call for the same model id queues behind the
///     first while calls for different model ids proceed in parallel. A corrupted, partial, or
///     checksum-mismatched download is never handed to the store's install step, so a prior
///     successful install of the same model (if any) is left completely untouched and still
///     reports installed - a failed repair or upgrade attempt never regresses an already-working model.
///     A model that is already installed from the descriptor's current pins makes a call a cheap, lock-free no-op;
///     one installed from older pins (a bundle revision bump under the same model id, see
///     <see cref="SpeechModelStore.IsOutdated"/>) is upgraded <em>side by side</em>: the new bundle is downloaded and
///     verified into fresh staging, published as its own bundle folder and only then made active by an atomic pointer
///     flip, so the old files stay active and usable until the flip and after any failure (including being offline),
///     and a bundle committed by an interrupted attempt is adopted without downloading again.
///     When the download client is the concrete <see cref="HttpModelDownloadClient"/> (the default), each file is
///     fetched into a resumable partial file kept in the store's <c>.partial/</c> directory, so a later call after a
///     network failure or cancellation continues from the bytes already received; the partial files are removed once
///     the model installs. A host-supplied client keeps the non-resumable behavior.
/// </remarks>
public sealed class SpeechModelDownloader : IDisposable
{
    /// <summary>The store used to stage, install, and clean up this downloader's results.</summary>
    private readonly SpeechModelStore _store;

    /// <summary>The seam used to fetch each declared file's bytes.</summary>
    private readonly IModelDownloadClient _client;

    /// <summary>The sink used to report structural download failures.</summary>
    private readonly ISpeechDiagnostics _diagnostics;

    /// <summary>
    ///     Per-model-id locks that serialize only concurrent <c>DownloadAsync</c> calls sharing the
    ///     same model id, keyed by model id. Different model ids resolve to different semaphores
    ///     (created on first use via <see cref="ConcurrentDictionary{TKey,TValue}.GetOrAdd(TKey,System.Func{TKey,TValue})"/>)
    ///     and so never block one another, allowing unlimited cross-model concurrency.
    /// </summary>
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _perModelLocks = new(StringComparer.Ordinal);

    /// <summary>Whether <see cref="_client"/> was created internally and so must be disposed by this instance.</summary>
    private readonly bool _ownsClient;

    /// <summary>
    ///     The mirror every declared file's effective download URI is resolved beneath, or
    ///     <see langword="null"/> to fetch every file from exactly the URI its own
    ///     <see cref="SpeechModelDownloadFile.Uri"/> declares.
    /// </summary>
    private readonly DownloadMirror? _mirror;

    /// <summary>Whether <see cref="Dispose"/> has been called; later downloads throw <see cref="ObjectDisposedException"/>.</summary>
    private volatile bool _disposed;

    /// <summary>
    ///     Initializes a new instance of the <see cref="SpeechModelDownloader"/> class.
    /// </summary>
    /// <param name="store">The store used to stage and install downloaded models.</param>
    /// <param name="client">
    ///     An optional download seam, or <see langword="null"/> to create and own a default
    ///     <see cref="HttpModelDownloadClient"/> internally. Tests substitute a fake here to
    ///     exercise queueing, checksum verification, and install logic deterministically
    ///     without any real network access.
    /// </param>
    /// <param name="diagnostics">
    ///     The sink to report structural download failures to, or <see langword="null"/> to use
    ///     <see cref="NullSpeechDiagnostics.Instance"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="store"/> is <see langword="null"/>.</exception>
    /// <remarks>
    ///     This overload's signature is never changed (see the
    ///     <see cref="SpeechModelDownloader(SpeechModelStore,IModelDownloadClient?,ISpeechDiagnostics?,SpeechModelDownloaderOptions?)"/>
    ///     overload's remarks for why) - existing compiled callers of this exact three-parameter
    ///     constructor keep resolving to it unchanged. Use the four-parameter overload to also
    ///     supply <see cref="SpeechModelDownloaderOptions"/>.
    /// </remarks>
    public SpeechModelDownloader(
        SpeechModelStore store,
        IModelDownloadClient? client = null,
        ISpeechDiagnostics? diagnostics = null)
        : this(store, client, diagnostics, options: null)
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="SpeechModelDownloader"/> class with
    ///     host-configurable download options.
    /// </summary>
    /// <param name="store">The store used to stage and install downloaded models.</param>
    /// <param name="client">
    ///     An optional download seam, or <see langword="null"/> to create and own a default
    ///     <see cref="HttpModelDownloadClient"/> internally. Tests substitute a fake here to
    ///     exercise queueing, checksum verification, and install logic deterministically
    ///     without any real network access.
    ///     <para>
    ///     Supplying a non-<see langword="null"/> <paramref name="client"/> together with an
    ///     <paramref name="options"/> specifying a credentialed
    ///     <see cref="SpeechModelDownloaderOptions.Mirror"/> (one whose
    ///     <see cref="DownloadMirror.Credentials"/> or <see cref="DownloadMirror.BearerToken"/> is
    ///     set) is rejected by this constructor: <paramref name="client"/> only ever receives each
    ///     file's mirror-rewritten effective request URI (see <see cref="ResolveEffectiveUri"/>),
    ///     never the mirror's credential, since <see cref="IModelDownloadClient"/> has no
    ///     authentication parameter for an arbitrary host-supplied implementation to accept -
    ///     silently proceeding would otherwise look like a configured credential is being applied
    ///     when it never reaches the wire. Authentication is applied only by the internally
    ///     created <see cref="HttpModelDownloadClient"/> this constructor builds when
    ///     <paramref name="client"/> is <see langword="null"/>. A host that needs both its own
    ///     <paramref name="client"/> and a credentialed mirror must apply that mirror's
    ///     authentication itself, inside that <paramref name="client"/> implementation, and
    ///     configure an auth-free <see cref="DownloadMirror"/> here (the mirror's
    ///     <see cref="DownloadMirror.BaseUri"/> still rewrites each file's request URI).
    ///     </para>
    /// </param>
    /// <param name="diagnostics">
    ///     The sink to report structural download failures to, or <see langword="null"/> to use
    ///     <see cref="NullSpeechDiagnostics.Instance"/>.
    /// </param>
    /// <param name="options">
    ///     Host-configurable download options, or <see langword="null"/> to fetch every file from
    ///     exactly the URI its own <see cref="SpeechModelDownloadFile.Uri"/> declares -
    ///     byte-for-byte identical to this type's behavior before
    ///     <see cref="SpeechModelDownloaderOptions"/> existed. See
    ///     <see cref="SpeechModelDownloaderOptions.Mirror"/> for the one behavior this parameter
    ///     currently controls, and <paramref name="client"/>'s remarks for the one combination
    ///     (a credentialed mirror alongside a caller-supplied <paramref name="client"/>) this
    ///     constructor rejects.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="client"/> is not <see langword="null"/> and
    ///     <paramref name="options"/> specifies a credentialed
    ///     <see cref="SpeechModelDownloaderOptions.Mirror"/> - see <paramref name="client"/>'s
    ///     remarks.
    /// </exception>
    /// <remarks>
    ///     Declared as a distinct overload - rather than a fourth parameter appended to the
    ///     pre-existing three-parameter constructor - because an appended optional parameter
    ///     would still be <em>binary</em>-incompatible: an existing compiled caller's call site
    ///     to the three-argument constructor is bound to that exact constructor's metadata token,
    ///     which would no longer exist once a fourth parameter were added to it. None of this
    ///     overload's parameters carry a default value, so a one-, two-, or three-argument
    ///     constructor call can only ever resolve to the original overload above, never this one -
    ///     keeping both source- and binary-compatible for every pre-existing call shape.
    /// </remarks>
    public SpeechModelDownloader(
        SpeechModelStore store,
        IModelDownloadClient? client,
        ISpeechDiagnostics? diagnostics,
        SpeechModelDownloaderOptions? options)
    {
        ArgumentNullException.ThrowIfNull(store);

        // A caller-supplied client never receives the mirror's credential (IModelDownloadClient
        // has no authentication parameter to carry it) - proceeding silently would leave a
        // credentialed mirror configured but never actually applied to any outgoing request,
        // which is a configuration error a host must notice immediately rather than discover as
        // an unexplained authentication failure against the mirror.
        if (client is not null && options?.Mirror is { Credentials: not null } or { BearerToken: not null })
        {
            throw new ArgumentException(
                "A caller-supplied client cannot be combined with a credentialed Mirror (Credentials or BearerToken set): the client never receives the mirror's credential. Either omit client (so this constructor creates an HttpModelDownloadClient that applies the credential itself), or configure an auth-free Mirror and apply authentication inside the supplied client.",
                nameof(options));
        }

        _store = store;
        _ownsClient = client is null;
        _client = client ?? new HttpModelDownloadClient(httpClient: null, options?.Mirror);
        _diagnostics = diagnostics ?? NullSpeechDiagnostics.Instance;
        _mirror = options?.Mirror;
    }

    /// <summary>
    ///     Downloads, verifies, and installs one model's declared files.
    /// </summary>
    /// <param name="modelId">The model identifier to install under in the store. Must be a valid directory name.</param>
    /// <param name="descriptor">The ordered files to download and their expected checksums.</param>
    /// <param name="progress">
    ///     An optional progress sink invoked as each file transfers, with
    ///     <see cref="SpeechModelDownloadProgress.FileIndex"/>/<see cref="SpeechModelDownloadProgress.FileCount"/>
    ///     rewritten to reflect each file's true position within <paramref name="descriptor"/>.
    /// </param>
    /// <param name="cancellationToken">
    ///     A token that, when canceled, aborts the in-progress download after the current chunk,
    ///     discards its staging directory, and propagates as <see cref="OperationCanceledException"/>.
    ///     A token canceled while queued behind another download of the same model id also aborts before this
    ///     download's own work begins.
    /// </param>
    /// <returns>
    ///     A <see cref="SpeechModelDownloadResult"/> describing whether the model was installed,
    ///     or the honest, specifically classified failure reason when it was not: a checksum
    ///     mismatch, network/mirror blocking (TLS interception or DNS/connection failure, or an
    ///     internal request timeout), a real HTTP error response, a local disk/I/O failure, or
    ///     the generic fallback for any other failure - see <see cref="SpeechModelDownloadOutcome"/>'s
    ///     own members for the precise classification rules. Never reports success for a
    ///     corrupted, partial, or checksum-mismatched download.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="descriptor"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this instance has already been disposed.</exception>
    public async Task<SpeechModelDownloadResult> DownloadAsync(
        string modelId,
        SpeechModelDownloadDescriptor descriptor,
        IProgress<SpeechModelDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Validate modelId (and thereby fail fast, before ever touching the queue or disk) by
        // resolving its directory - GetModelDirectory performs the same validation the store
        // itself relies on everywhere else.
        _store.GetModelDirectory(modelId);

        // Serialize only against other concurrent calls for this same model id; calls for a
        // different model id resolve to a different semaphore and proceed fully in parallel.
        var modelLock = _perModelLocks.GetOrAdd(modelId, static _ => new SemaphoreSlim(1, 1));
        await modelLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await DownloadWhileLockedAsync(modelId, descriptor, installHook: null, progress, variant: null, forceNewBundle: false, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            ReleaseQuietly(modelLock);
        }
    }

    /// <summary>
    ///     Downloads, verifies, installs, and runs the model's own
    ///     <see cref="ISpeechModel.InstallAsync"/> hook for one model's declared files.
    /// </summary>
    /// <param name="model">
    ///     The model to install, supplying both its <see cref="ISpeechModel.DownloadDescriptor"/>
    ///     (via <see cref="ISpeechModel.Id"/>/<see cref="ISpeechModel.DownloadDescriptor"/>) and
    ///     its own <see cref="ISpeechModel.InstallAsync"/> hook, invoked on the verified staged
    ///     files before the staged files are published as a bundle.
    /// </param>
    /// <param name="progress">
    ///     An optional progress sink invoked as each file transfers, with
    ///     <see cref="SpeechModelDownloadProgress.FileIndex"/>/<see cref="SpeechModelDownloadProgress.FileCount"/>
    ///     rewritten to reflect each file's true position within <paramref name="model"/>'s
    ///     <see cref="ISpeechModel.DownloadDescriptor"/>.
    /// </param>
    /// <param name="cancellationToken">
    ///     A token that, when canceled, aborts the in-progress download after the current chunk,
    ///     discards its staging directory, and propagates as <see cref="OperationCanceledException"/>.
    ///     A token canceled while queued behind another download of the same model id also aborts before this
    ///     download's own work begins.
    /// </param>
    /// <returns>
    ///     A <see cref="SpeechModelDownloadResult"/> describing whether the model was installed,
    ///     or the honest, specifically classified failure reason when it was not: a checksum
    ///     mismatch, an install-hook failure, network/mirror blocking, a real HTTP error
    ///     response, a local disk/I/O failure, or the generic fallback for any other failure -
    ///     see <see cref="SpeechModelDownloadOutcome"/>'s own members for the precise
    ///     classification rules. Never reports success for a corrupted, partial, or
    ///     checksum-mismatched download, nor for one whose <see cref="ISpeechModel.InstallAsync"/>
    ///     hook failed.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="model"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <see cref="ISpeechModel.Id"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this instance has already been disposed.</exception>
    /// <remarks>
    ///     The existing <see cref="DownloadAsync(string,SpeechModelDownloadDescriptor,IProgress{SpeechModelDownloadProgress}?,CancellationToken)"/>
    ///     overload's behavior is completely unchanged by this overload's addition: it internally
    ///     calls the same private core with a <see langword="null"/> model, so a model's
    ///     <see cref="ISpeechModel.InstallAsync"/> hook only ever runs when this
    ///     <see cref="ISpeechModel"/>-aware overload is used, as is the case for every
    ///     <see cref="SpeechModelCatalog"/>-driven download.
    /// </remarks>
    public async Task<SpeechModelDownloadResult> DownloadAsync(
        ISpeechModel model,
        IProgress<SpeechModelDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Validate the model's id (and thereby fail fast, before ever touching the queue or
        // disk) by resolving its directory - GetModelDirectory performs the same validation the
        // store itself relies on everywhere else.
        _store.GetModelDirectory(model.Id);

        // Serialize only against other concurrent calls for this same model id; calls for a
        // different model id resolve to a different semaphore and proceed fully in parallel.
        var modelLock = _perModelLocks.GetOrAdd(model.Id, static _ => new SemaphoreSlim(1, 1));
        await modelLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await DownloadWhileLockedAsync(model.Id, model.DownloadDescriptor, model.InstallAsync, progress, variant: null, forceNewBundle: false, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            ReleaseQuietly(modelLock);
        }
    }

    /// <summary>
    ///     Downloads, verifies, installs, and runs a caller-supplied install hook for
    ///     one payload identified by a store id (used by the reference-voice pack, which is not an
    ///     <see cref="ISpeechModel"/>).
    /// </summary>
    /// <param name="modelId">The id to install under in the store. Must be a valid directory name.</param>
    /// <param name="descriptor">The ordered files to download and their expected checksums.</param>
    /// <param name="installHook">
    ///     Invoked with the staging directory after every file is verified and before the staged files are moved
    ///     into place; a thrown exception abandons the staging directory and is classified as an
    ///     install-hook failure.
    /// </param>
    /// <param name="progress">An optional progress sink invoked as each file transfers.</param>
    /// <param name="cancellationToken">A token that, when canceled, aborts the in-progress download.</param>
    /// <param name="variant">
    ///     An optional variant of the same download (for example the reference-voice pack's emotion clips) that installs
    ///     into its own side-by-side bundle folder, or <see langword="null"/>.
    /// </param>
    /// <param name="forceNewBundle">
    ///     <see langword="true"/> to install even though the installed pins already match the descriptor, which is how a
    ///     variant of an installed download (the same files, extracted differently) is added as a new bundle; the
    ///     previously active bundle stays usable until the pointer flips.
    /// </param>
    /// <returns>A <see cref="SpeechModelDownloadResult"/> describing the outcome.</returns>
    internal async Task<SpeechModelDownloadResult> DownloadAsync(
        string modelId,
        SpeechModelDownloadDescriptor descriptor,
        Func<string, CancellationToken, Task>? installHook,
        IProgress<SpeechModelDownloadProgress>? progress,
        CancellationToken cancellationToken,
        string? variant = null,
        bool forceNewBundle = false)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ObjectDisposedException.ThrowIf(_disposed, this);
        _store.GetModelDirectory(modelId);

        var modelLock = _perModelLocks.GetOrAdd(modelId, static _ => new SemaphoreSlim(1, 1));
        await modelLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await DownloadWhileLockedAsync(modelId, descriptor, installHook, progress, variant, forceNewBundle, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            ReleaseQuietly(modelLock);
        }
    }

    /// <summary>
    ///     Runs <see cref="DownloadWhileLockedCoreAsync"/> and reports a store failure as a result rather than an exception.
    /// </summary>
    /// <param name="modelId">The model identifier to install under in the store.</param>
    /// <param name="descriptor">The ordered files to download and their expected checksums.</param>
    /// <param name="installHook">The install hook, or <see langword="null"/> when no install hook runs at all.</param>
    /// <param name="progress">An optional progress sink invoked as each file transfers.</param>
    /// <param name="variant">An optional bundle variant, or <see langword="null"/>.</param>
    /// <param name="forceNewBundle">Whether to install even when the installed pins already match the descriptor.</param>
    /// <param name="cancellationToken">A token that, when canceled, aborts the in-progress download.</param>
    /// <returns>
    ///     The classified result; a <see cref="SpeechModelStoreException"/> (for example an active-bundle pointer that
    ///     stays locked by another program) becomes <see cref="SpeechModelDownloadOutcome.IoFailure"/>.
    /// </returns>
    private async Task<SpeechModelDownloadResult> DownloadWhileLockedAsync(
        string modelId,
        SpeechModelDownloadDescriptor descriptor,
        Func<string, CancellationToken, Task>? installHook,
        IProgress<SpeechModelDownloadProgress>? progress,
        string? variant,
        bool forceNewBundle,
        CancellationToken cancellationToken)
    {
        try
        {
            return await DownloadWhileLockedCoreAsync(modelId, descriptor, installHook, progress, variant, forceNewBundle, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (SpeechModelStoreException ex)
        {
            _diagnostics.Report(
                SpeechDiagnosticLevel.Error,
                "ModelManagementSubsystem",
                $"Failed to download model '{modelId}': {ex.Message}");
            return new SpeechModelDownloadResult(SpeechModelDownloadOutcome.IoFailure, ex);
        }
    }

    /// <summary>
    ///     Performs the actual fetch/verify/install sequence for one model, assuming the
    ///     model's own per-model-id lock is already held.
    /// </summary>
    /// <param name="modelId">The model identifier to install under in the store.</param>
    /// <param name="descriptor">The ordered files to download and their expected checksums.</param>
    /// <param name="installHook">
    ///     The install hook (an <see cref="ISpeechModel.InstallAsync"/> delegate, or a caller-owned
    ///     equivalent) invoked on the verified staged files before the staged files are moved into place, or
    ///     <see langword="null"/> when no install hook runs at all.
    /// </param>
    /// <param name="progress">An optional progress sink invoked as each file transfers.</param>
    /// <param name="variant">An optional bundle variant (see <see cref="SpeechModelStore.GetBundleFolderName"/>), or <see langword="null"/>.</param>
    /// <param name="forceNewBundle">Whether to install even when the installed pins already match the descriptor.</param>
    /// <param name="cancellationToken">A token that, when canceled, aborts the in-progress download.</param>
    private async Task<SpeechModelDownloadResult> DownloadWhileLockedCoreAsync(
        string modelId,
        SpeechModelDownloadDescriptor descriptor,
        Func<string, CancellationToken, Task>? installHook,
        IProgress<SpeechModelDownloadProgress>? progress,
        string? variant,
        bool forceNewBundle,
        CancellationToken cancellationToken)
    {
        // Already-installed fast path, taken without the cross-process writer lock so a launch that has nothing to do
        // never waits for (or disturbs) another process. It applies only to an install that matches the descriptor's
        // pins: an install made from older pins (a bundle revision bump under the same model id) falls through to the
        // install sequence below, which leaves the active bundle untouched until the new one is verified and
        // committed, so the old install stays usable until the pointer flips and after any failure. A pinned install is
        // never reported outdated, so it stays here. Still opportunistically retries leftover cleanup (non-blocking:
        // skipped when another process holds the lock) so a model that stays "already installed" across every future
        // launch does not leak leftover staging directories or superseded bundles indefinitely.
        if (await TryFastPathAsync(modelId, descriptor, forceNewBundle, cancellationToken).ConfigureAwait(false))
        {
            return new SpeechModelDownloadResult(SpeechModelDownloadOutcome.Installed);
        }

        // Every write below happens under the model's cross-process writer lock, with a bounded wait: a second process
        // installing the same model, or an uninstall, must finish first. A busy or unusable lock is an honest local
        // failure, never a hang and never a reason to disturb the installed model.
        ModelStoreLock lease;
        try
        {
            lease = await _store.AcquireLockAsync(modelId, cancellationToken).ConfigureAwait(false);
        }
        catch (SpeechModelStoreException ex)
        {
            _diagnostics.Report(
                SpeechDiagnosticLevel.Error,
                "ModelManagementSubsystem",
                $"Failed to download model '{modelId}': {ex.Message}");
            return new SpeechModelDownloadResult(SpeechModelDownloadOutcome.IoFailure, ex);
        }

        using (lease)
        {
            // Another process may have finished the same install while this call waited for the lock
            if (await TryFastPathAsync(modelId, descriptor, forceNewBundle, cancellationToken).ConfigureAwait(false))
            {
                return new SpeechModelDownloadResult(SpeechModelDownloadOutcome.Installed);
            }

            return await InstallLockedAsync(modelId, descriptor, installHook, progress, variant, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Takes the already-installed shortcut when the installed model matches the descriptor.
    /// </summary>
    /// <param name="modelId">The model identifier.</param>
    /// <param name="descriptor">The model's current download descriptor.</param>
    /// <param name="forceNewBundle">When <see langword="true"/> the shortcut is never taken.</param>
    /// <param name="cancellationToken">A token observed before the cleanup starts.</param>
    /// <returns>
    ///     <see langword="true"/> when the model is installed from the descriptor's current pins (or pinned) and nothing
    ///     needs to be downloaded; <see langword="false"/> otherwise.
    /// </returns>
    private async Task<bool> TryFastPathAsync(
        string modelId,
        SpeechModelDownloadDescriptor descriptor,
        bool forceNewBundle,
        CancellationToken cancellationToken)
    {
        if (forceNewBundle || !_store.IsInstalled(modelId) || _store.IsOutdated(modelId, descriptor))
        {
            return false;
        }

        await _store.CleanUpLeftoversAsync(modelId, cancellationToken).ConfigureAwait(false);
        _diagnostics.Report(
            SpeechDiagnosticLevel.Info,
            "ModelManagementSubsystem",
            $"Model '{modelId}' is already installed; DownloadAsync is a no-op.");
        return true;
    }

    /// <summary>
    ///     Fetches, verifies and installs one model's bundle while the caller holds the model's cross-process writer lock:
    ///     adopts an already committed bundle if there is one, otherwise stages, verifies, commits and activates a new one.
    /// </summary>
    /// <param name="modelId">The model identifier to install under in the store.</param>
    /// <param name="descriptor">The ordered files to download and their expected checksums.</param>
    /// <param name="installHook">The install hook run on the verified staged files, or <see langword="null"/>.</param>
    /// <param name="progress">An optional progress sink invoked as each file transfers.</param>
    /// <param name="variant">An optional bundle variant, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token that, when canceled, aborts the in-progress download.</param>
    /// <returns>The classified result.</returns>
    /// <remarks>
    ///     Order of effects, so a crash at any point leaves the pointer naming a complete bundle (or none): abandoned
    ///     staging is swept, then a bundle that an earlier attempt committed but never activated is adopted without
    ///     downloading, else the files are downloaded into fresh staging, verified, passed through the install hook,
    ///     published as a complete bundle folder and only then activated by the atomic pointer flip. Nothing before the
    ///     flip changes what readers see, so a failure (including being offline) keeps the previous bundle active.
    /// </remarks>
    private async Task<SpeechModelDownloadResult> InstallLockedAsync(
        string modelId,
        SpeechModelDownloadDescriptor descriptor,
        Func<string, CancellationToken, Task>? installHook,
        IProgress<SpeechModelDownloadProgress>? progress,
        string? variant,
        CancellationToken cancellationToken)
    {
        if (_store.IsInstalled(modelId))
        {
            _diagnostics.Report(
                SpeechDiagnosticLevel.Info,
                "ModelManagementSubsystem",
                $"Model '{modelId}' is out of date or being extended; installing the new bundle beside the current one.");
        }

        // The lock holder is the only writer, so every staging directory left behind is abandoned
        _store.SweepStaging(modelId);

        // Adopt a bundle an earlier, interrupted attempt already committed (a crash after the move and before the
        // pointer flip), a retained previous bundle, or one whose pointer was lost: no download is needed
        var folderName = SpeechModelStore.GetBundleFolderName(descriptor.Files, variant);
        var slot = _store.InspectBundle(modelId, folderName, descriptor.Files);
        if (slot == SpeechModelStore.BundleSlotState.DiffersFromPins)
        {
            // A published bundle name is append-only: the same name must never mean different bytes
            var conflict = new InvalidOperationException(
                $"Bundle folder '{folderName}' of model '{modelId}' is already installed from different files than the " +
                "model now pins. Published bundle names must not be reused for different content.");
            _diagnostics.Report(SpeechDiagnosticLevel.Error, "ModelManagementSubsystem", conflict.Message);
            return new SpeechModelDownloadResult(SpeechModelDownloadOutcome.Failed, conflict);
        }

        if (slot == SpeechModelStore.BundleSlotState.MatchesPins)
        {
            try
            {
                _store.ActivateBundle(modelId, folderName);
                _store.PruneBundles(modelId);
                _store.DeletePartialDirectory(modelId);
                return new SpeechModelDownloadResult(SpeechModelDownloadOutcome.Installed);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SpeechModelStoreException)
            {
                _diagnostics.Report(
                    SpeechDiagnosticLevel.Error,
                    "ModelManagementSubsystem",
                    $"Failed to download model '{modelId}': {ex.Message}");
                return new SpeechModelDownloadResult(SpeechModelDownloadOutcome.IoFailure, ex);
            }
        }

        string operationId;
        string stagingDirectory;
        try
        {
            (operationId, stagingDirectory) = _store.BeginStaging(modelId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Creating the staging directory is a local file-system step, so a failure here is reported as an
            // IoFailure result like every other disk failure rather than escaping as an exception
            _diagnostics.Report(
                SpeechDiagnosticLevel.Error,
                "ModelManagementSubsystem",
                $"Failed to download model '{modelId}': {ex.Message}");
            return new SpeechModelDownloadResult(SpeechModelDownloadOutcome.IoFailure, ex);
        }

        try
        {
            long totalSizeBytes = 0;
            for (var fileIndex = 0; fileIndex < descriptor.Files.Count; fileIndex++)
            {
                var file = descriptor.Files[fileIndex];

                // Resolve via the same public helper an ISpeechModel.InstallAsync override must
                // use to locate one of its own declared files within stagedFilesDirectory, so the
                // downloader and every install hook agree on exactly the same staged path for a
                // given declared RelativeInstallPath regardless of which separator it used to
                // declare it (a raw Path.Join of file.RelativeInstallPath would otherwise create
                // a single, wrongly named file on a platform whose separator differs - for
                // example a literal "tokens\vocab.txt" staged as one file literally named
                // "tokens\vocab.txt" on Linux, while the mirror-rewritten URI correctly requests
                // "/tokens/vocab.txt").
                var destinationPath = file.ResolveStagedPath(stagingDirectory);
                Directory.CreateDirectory(Path.GetDirectoryName(destinationPath) ?? stagingDirectory);

                var effectiveUri = ResolveEffectiveUri(file.Uri, _mirror, modelId, file.RelativeInstallPath);
                await FetchFileAsync(
                        modelId,
                        file,
                        effectiveUri,
                        destinationPath,
                        fileIndex,
                        descriptor.Files.Count,
                        progress,
                        cancellationToken)
                    .ConfigureAwait(false);

                if (!await VerifyChecksumAsync(destinationPath, file.Sha256Checksum, cancellationToken).ConfigureAwait(false))
                {
                    var checksumError = new InvalidOperationException(
                        $"Checksum mismatch downloading model '{modelId}', file '{file.RelativeInstallPath}'.");
                    _diagnostics.Report(
                        SpeechDiagnosticLevel.Error,
                        "ModelManagementSubsystem",
                        checksumError.Message);
                    SpeechModelStore.AbandonStaging(stagingDirectory);
                    return new SpeechModelDownloadResult(SpeechModelDownloadOutcome.ChecksumMismatch, checksumError);
                }

                totalSizeBytes += new FileInfo(destinationPath).Length;
            }

            // Every file verified - let the model unpack/process its own staged files (if it
            // declares an install hook) before the bundle is published. The default
            // ISpeechModel.InstallAsync implementation is a no-op, so this is always safe to
            // call even for a model that needs no post-download processing at all.
            if (installHook is not null)
            {
                await installHook(stagingDirectory, cancellationToken).ConfigureAwait(false);

                // The install hook may have expanded, shrunk, added, or removed files (e.g. by
                // unpacking an archive and deleting it), so recompute the installed size from
                // the staging directory's actual post-install file tree rather than trusting the
                // pre-unpack per-file download sizes, keeping the manifest's reported size honest.
                totalSizeBytes = ComputeDirectorySizeBytes(stagingDirectory);
            }

            // Hand off the fully verified (and, if applicable, installed) staging directory to the store: it publishes
            // the bundle as a complete folder, flips the pointer to it and prunes superseded bundles. Until the flip the
            // previously active bundle is untouched, so a failure up to here keeps it active and usable.
            _store.CompleteInstall(modelId, operationId, stagingDirectory, totalSizeBytes, descriptor.Files, variant);

            // Every file is installed, so any interrupted-download bytes kept for resuming are now redundant
            _store.DeletePartialDirectory(modelId);
            return new SpeechModelDownloadResult(SpeechModelDownloadOutcome.Installed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Only a genuine caller cancellation (the supplied token itself was signaled) takes
            // this branch and propagates unchanged. An OperationCanceledException/
            // TaskCanceledException NOT caused by this token falls through to the catch below
            // instead: the HTTP fetch step's own request timeout (wrapped in
            // HttpFetchTimeoutException) is classified as NetworkBlocked there, and any other
            // such cancellation is reported as Failed, never mistaken for a caller cancellation.
            SpeechModelStore.AbandonStaging(stagingDirectory);
            throw;
        }
        catch (Exception ex)
        {
            // Intentionally broad: this top-level download/install boundary must convert any
            // non-cancellation network, checksum, archive, or file-system failure into an honest,
            // specifically classified outcome after cleaning up the staging directory. See
            // ClassifyFailure for exactly which exception shapes map to which outcome.
            var outcome = ClassifyFailure(ex);

            // HttpFetchTimeoutException only exists to let ClassifyFailure narrowly scope its
            // NetworkBlocked classification to the HTTP fetch step's own internal timeout (see
            // FetchFileAsync) - a caller inspecting SpeechModelDownloadResult.Error should see
            // the original TaskCanceledException it wraps, never this internal-only marker type.
            var reportedException = ex is HttpFetchTimeoutException { InnerException: { } original }
                ? original
                : ex;
            _diagnostics.Report(
                SpeechDiagnosticLevel.Error,
                "ModelManagementSubsystem",
                $"Failed to download model '{modelId}': {reportedException.Message}");
            SpeechModelStore.AbandonStaging(stagingDirectory);
            return new SpeechModelDownloadResult(outcome, reportedException);
        }
    }

    /// <summary>
    ///     Classifies a download/install failure into the most honest, specific
    ///     <see cref="SpeechModelDownloadOutcome"/> it matches, so a host can distinguish a
    ///     network/mirror-blocked failure from a real HTTP error response from a local disk/
    ///     permission failure, rather than collapsing every failure into one generic
    ///     <see cref="SpeechModelDownloadOutcome.Failed"/>.
    /// </summary>
    /// <param name="ex">
    ///     The exception to classify. Never an <see cref="OperationCanceledException"/> caused by
    ///     the caller's own <see cref="CancellationToken"/> - that case is filtered out by the
    ///     guarded <c>catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)</c>
    ///     clause before this method is ever called.
    /// </param>
    /// <returns>
    ///     <see cref="SpeechModelDownloadOutcome.NetworkBlocked"/> for an
    ///     <see cref="HttpRequestException"/> whose <see cref="Exception.InnerException"/> is an
    ///     <see cref="AuthenticationException"/> (a TLS/certificate failure, as seen when a
    ///     network appliance intercepts and re-signs TLS traffic with an untrusted root) or a
    ///     <see cref="SocketException"/> (DNS resolution failure, connection refused, or host
    ///     unreachable), or for an <see cref="HttpFetchTimeoutException"/> (by construction, only
    ///     ever thrown by <see cref="FetchFileAsync"/>'s own guarded catch clause, and only when
    ///     <see cref="_client"/> is the concrete <see cref="HttpModelDownloadClient"/> - never a
    ///     genuine caller cancellation, and never a <see cref="TaskCanceledException"/> thrown by
    ///     <see cref="ISpeechModel.InstallAsync"/> or by any other, host-injected
    ///     <see cref="IModelDownloadClient"/> implementation for an unrelated reason, both of
    ///     which instead fall through to the generic <see cref="SpeechModelDownloadOutcome.Failed"/>
    ///     fallback below); <see cref="SpeechModelDownloadOutcome.HttpError"/> for an
    ///     <see cref="HttpRequestException"/> with a non-<see langword="null"/>
    ///     <see cref="HttpRequestException.StatusCode"/> (a real HTTP response was received, for
    ///     example <c>404</c>/<c>403</c>/a <c>5xx</c> server error); <see cref="SpeechModelDownloadOutcome.IoFailure"/>
    ///     for an <see cref="IOException"/>, <see cref="UnauthorizedAccessException"/> or
    ///     <see cref="SpeechModelStoreException"/> (the store's own local failures: the model's writer lock stayed busy,
    ///     or the pointer could not be replaced) not
    ///     otherwise matched above (disk full, permission denied, path too long); otherwise,
    ///     <see cref="SpeechModelDownloadOutcome.Failed"/> as the final, generic fallback for any
    ///     unmatched exception type - this classification never throws, and an unmatched
    ///     exception still produces <see cref="SpeechModelDownloadOutcome.Failed"/> with the
    ///     exception preserved in <see cref="SpeechModelDownloadResult.Error"/>.
    /// </returns>
    private static SpeechModelDownloadOutcome ClassifyFailure(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: not null } => SpeechModelDownloadOutcome.HttpError,
        HttpRequestException { InnerException: AuthenticationException or SocketException } =>
            SpeechModelDownloadOutcome.NetworkBlocked,
        HttpFetchTimeoutException => SpeechModelDownloadOutcome.NetworkBlocked,
        IOException or UnauthorizedAccessException or SpeechModelStoreException => SpeechModelDownloadOutcome.IoFailure,
        _ => SpeechModelDownloadOutcome.Failed,
    };

    /// <summary>
    ///     Resolves the effective request URI for one declared file: the file's own declared
    ///     <paramref name="originalUri"/> unchanged when no mirror is configured, or a
    ///     mirror-relative URI built from <paramref name="mirror"/>'s <see cref="DownloadMirror.BaseUri"/>,
    ///     <paramref name="modelId"/>, and <paramref name="relativeInstallPath"/> when one is.
    /// </summary>
    /// <param name="originalUri">The file's own declared source URI.</param>
    /// <param name="mirror">The configured mirror, or <see langword="null"/> to fetch from <paramref name="originalUri"/> unchanged.</param>
    /// <param name="modelId">The model id the file belongs to, used as the mirror-relative path's first segment.</param>
    /// <param name="relativeInstallPath">
    ///     The file's declared relative install path (for example <c>"model.bin"</c> or
    ///     <c>"tokens/vocab.txt"</c>), appended beneath <paramref name="modelId"/> on the mirror.
    /// </param>
    /// <returns>
    ///     <paramref name="originalUri"/> unchanged when <paramref name="mirror"/> is <see langword="null"/>;
    ///     otherwise, <c>{mirror.BaseUri}/{modelId}/{relativeInstallPath}</c>, with
    ///     <paramref name="modelId"/> and each <paramref name="relativeInstallPath"/> segment
    ///     individually percent-escaped and exactly one separating slash between every segment
    ///     regardless of whether <see cref="DownloadMirror.BaseUri"/> itself ends with a
    ///     trailing slash.
    /// </returns>
    /// <remarks>
    ///     Marked <see langword="internal"/> (rather than <see langword="private"/>) specifically
    ///     so <c>DemaConsulting.Speech.Tests</c> can exercise every edge case (trailing-slash
    ///     variations, subdirectories, URL-unsafe characters) directly, via this assembly's
    ///     existing <c>InternalsVisibleTo</c> grant to that test project.
    /// </remarks>
    internal static Uri ResolveEffectiveUri(
        Uri originalUri,
        DownloadMirror? mirror,
        string modelId,
        string relativeInstallPath)
    {
        if (mirror is null)
        {
            return originalUri;
        }

        // Trim exactly one trailing slash from the mirror's base so "https://mirror/" and
        // "https://mirror" both combine identically with the segments that follow.
        var baseUri = mirror.BaseUri.AbsoluteUri;
        var basePath = baseUri.EndsWith('/') ? baseUri[..^1] : baseUri;

        // RelativeInstallPath may use either path separator (SpeechModelDownloadFile accepts
        // both when validating "no parent-escaping segments"), so split on both and
        // percent-escape each segment (and modelId) individually before rejoining with '/' -
        // never escape the already-combined string as a whole, which would incorrectly encode
        // the separating slashes themselves.
        var segments = SpeechModelDownloadFile.SplitRelativeInstallPathSegments(relativeInstallPath);
        var escapedSegments = segments.Select(Uri.EscapeDataString);
        var combined = string.Join('/', [basePath, Uri.EscapeDataString(modelId), .. escapedSegments]);
        return new Uri(combined);
    }

    /// <summary>
    ///     Sums the length of every file within a directory tree, used to recompute a model's
    ///     installed size after its own <see cref="ISpeechModel.InstallAsync"/> hook has run.
    /// </summary>
    /// <param name="directory">The directory tree to sum.</param>
    /// <returns>The total size, in bytes, of every file found under <paramref name="directory"/>.</returns>
    private static long ComputeDirectorySizeBytes(string directory) =>
        Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Sum(path => new FileInfo(path).Length);

    /// <summary>
    ///     Fetches one declared file through <see cref="_client"/>, translating its
    ///     single-file-relative progress reports into the caller's overall, multi-file view.
    /// </summary>
    /// <remarks>
    ///     When <see cref="_client"/> is the concrete <see cref="HttpModelDownloadClient"/> the file is fetched into a
    ///     resumable partial file, <c>{model}/.partial/{sha256}.part</c> (see <see cref="SpeechModelStore.GetPartialDirectory"/>),
    ///     continuing from whatever bytes an earlier, interrupted attempt left there (an <c>Info</c> diagnostic reports
    ///     the resume offset), and the completed file is then moved to <paramref name="destinationPath"/>. The partial
    ///     file is named by the file's expected SHA-256, so bytes from an earlier, differently pinned file are never
    ///     resumed. It stays in place when the transfer fails or is canceled, which is what lets the next call resume.
    ///     Any other, host-supplied <see cref="IModelDownloadClient"/> keeps the original behavior: the file is
    ///     written straight to <paramref name="destinationPath"/> and an interrupted transfer starts over.
    /// </remarks>
    /// <param name="modelId">The model id the file belongs to (locates its partial directory).</param>
    /// <param name="file">The declared file (its checksum names the partial file).</param>
    /// <param name="effectiveUri">The URI to fetch from (mirror-resolved).</param>
    /// <param name="destinationPath">The staged path the complete file must end up at.</param>
    /// <param name="fileIndex">The file's position within the descriptor.</param>
    /// <param name="fileCount">The number of files in the descriptor.</param>
    /// <param name="progress">An optional progress sink.</param>
    /// <param name="cancellationToken">A token that aborts the transfer.</param>
    /// <returns>A task that completes when the file is at <paramref name="destinationPath"/>.</returns>
    /// <exception cref="HttpFetchTimeoutException">
    ///     Thrown when <see cref="_client"/> is the concrete <see cref="HttpModelDownloadClient"/>
    ///     and its download call itself throws a <see cref="TaskCanceledException"/>
    ///     not caused by <paramref name="cancellationToken"/> whose
    ///     <see cref="Exception.InnerException"/> is a <see cref="TimeoutException"/> - the
    ///     documented .NET <see cref="HttpClient"/> behavior that proves the cancellation
    ///     genuinely came from <see cref="HttpClient.Timeout"/> elapsing, never from some other,
    ///     caller-supplied handler canceling the request for an unrelated reason - wrapped so
    ///     <see cref="ClassifyFailure"/> can honestly classify only a genuine HTTP fetch timeout
    ///     as <see cref="SpeechModelDownloadOutcome.NetworkBlocked"/>. A
    ///     <see cref="TaskCanceledException"/> without that inner <see cref="TimeoutException"/>
    ///     signal - whether thrown by <see cref="HttpModelDownloadClient"/> itself (for example a
    ///     caller-supplied <see cref="HttpClient"/> whose own handler cancels for some other
    ///     reason) or by any other, host-injected <see cref="IModelDownloadClient"/>
    ///     implementation - is deliberately left unwrapped and falls through to
    ///     <see cref="ClassifyFailure"/>'s generic <see cref="SpeechModelDownloadOutcome.Failed"/>
    ///     fallback instead, since this type has no other way to know whether such a cancellation
    ///     genuinely signals a network-level timeout.
    /// </exception>
    private async Task FetchFileAsync(
        string modelId,
        SpeechModelDownloadFile file,
        Uri effectiveUri,
        string destinationPath,
        int fileIndex,
        int fileCount,
        IProgress<SpeechModelDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        var fileProgress = progress is null
            ? null
            : new RelayProgress(progress, fileIndex, fileCount);

        try
        {
            if (_client is HttpModelDownloadClient httpClient)
            {
                await FetchResumableAsync(httpClient, modelId, file, effectiveUri, destinationPath, fileProgress, cancellationToken)
                    .ConfigureAwait(false);
                return;
            }

            await using var destinationStream =
                new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
            await _client.DownloadAsync(effectiveUri, destinationStream, fileProgress, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TaskCanceledException ex) when (_client is HttpModelDownloadClient &&
                                                !cancellationToken.IsCancellationRequested &&
                                                ex.InnerException is TimeoutException)
        {
            // A TaskCanceledException reaching here, with the caller's own token not canceled,
            // whose InnerException is a TimeoutException can only be HttpClient's own documented
            // Timeout-elapsed cancellation (see https://learn.microsoft.com/dotnet/api/system.net.http.httpclient.timeout) -
            // wrap it so ClassifyFailure's HttpFetchTimeoutException match cannot also
            // accidentally catch an unrelated TaskCanceledException thrown by a caller-supplied
            // HttpClient's own handler (for example a custom DelegatingHandler canceling for a
            // non-timeout reason) or by some other, host-injected IModelDownloadClient
            // implementation (this class has no way to know what such an implementation's own
            // TaskCanceledException actually signals, so any TaskCanceledException without this
            // precise inner-exception shape is deliberately left unwrapped and falls through to
            // the generic Failed classification instead).
            throw new HttpFetchTimeoutException(ex);
        }
    }

    /// <summary>
    ///     Fetches one file through the concrete HTTP client into its resumable partial file, continuing any bytes an
    ///     earlier attempt left there, then moves the completed file to its staged path.
    /// </summary>
    /// <param name="httpClient">The concrete HTTP client (<see cref="_client"/>).</param>
    /// <param name="modelId">The model id the file belongs to.</param>
    /// <param name="file">The declared file.</param>
    /// <param name="effectiveUri">The URI to fetch from (mirror-resolved).</param>
    /// <param name="destinationPath">The staged path the complete file must end up at.</param>
    /// <param name="fileProgress">The per-file progress relay, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token that aborts the transfer.</param>
    /// <returns>A task that completes when the file is at <paramref name="destinationPath"/>.</returns>
    private async Task FetchResumableAsync(
        HttpModelDownloadClient httpClient,
        string modelId,
        SpeechModelDownloadFile file,
        Uri effectiveUri,
        string destinationPath,
        IProgress<SpeechModelDownloadProgress>? fileProgress,
        CancellationToken cancellationToken)
    {
        // The partial file is keyed by the expected checksum, so a changed pin never resumes stale bytes
        var partialDirectory = _store.GetPartialDirectory(modelId);
        Directory.CreateDirectory(partialDirectory);
        var partialPath = Path.Join(partialDirectory, file.Sha256Checksum.ToLowerInvariant() + ".part");

        await using (var partialStream = new FileStream(partialPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
        {
            // Continue after whatever an earlier, interrupted attempt already wrote
            var offset = partialStream.Seek(0, SeekOrigin.End);
            if (offset > 0)
            {
                _diagnostics.Report(
                    SpeechDiagnosticLevel.Info,
                    "ModelManagementSubsystem",
                    $"Resuming '{file.RelativeInstallPath}' of model '{modelId}' at {offset} bytes.");
            }

            await httpClient.DownloadFromOffsetAsync(effectiveUri, partialStream, offset, fileProgress, cancellationToken)
                .ConfigureAwait(false);
        }

        // Both paths are under the model's directory, so this is a same-volume rename; the caller then verifies the
        // checksum, and a mismatching file is discarded with the staging directory so the next attempt starts clean
        File.Move(partialPath, destinationPath);
    }

    /// <summary>
    ///     Marks a <see cref="TaskCanceledException"/> that genuinely originated from the HTTP
    ///     fetch step's own internal request timeout (never a genuine caller cancellation - see
    ///     <see cref="FetchFileAsync"/>), so <see cref="ClassifyFailure"/> can classify only this
    ///     specific, narrowly-scoped shape as <see cref="SpeechModelDownloadOutcome.NetworkBlocked"/>.
    /// </summary>
    /// <param name="innerException">The original <see cref="TaskCanceledException"/> this instance wraps.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Major Code Smell",
        "S3871:Exception types should be \"public\"",
        Justification = "Intentionally private: an internal-only classification marker, never thrown or caught outside this class, and always unwrapped back to its original exception before being exposed to callers.")]
    private sealed class HttpFetchTimeoutException(TaskCanceledException innerException)
        : Exception("The HTTP fetch request timed out.", innerException);

    /// <summary>
    ///     Computes a downloaded file's SHA-256 checksum and compares it against the expected
    ///     value.
    /// </summary>
    /// <param name="path">The downloaded file's path.</param>
    /// <param name="expectedSha256Checksum">The declared SHA-256 checksum to compare against, as a hexadecimal string.</param>
    /// <param name="cancellationToken">A token to observe while hashing.</param>
    /// <returns><see langword="true"/> when the computed checksum matches; otherwise, <see langword="false"/>.</returns>
    private static async Task<bool> VerifyChecksumAsync(
        string path,
        string expectedSha256Checksum,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var actualHash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        var actualChecksum = Convert.ToHexStringLower(actualHash);
        return string.Equals(actualChecksum, expectedSha256Checksum, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Disposes every per-model-id lock held in <see cref="_perModelLocks"/> and, when this
    ///     instance created it internally, the underlying download client.
    /// </summary>
    /// <remarks>
    ///     Dispose is idempotent but is not synchronized with in-flight downloads: a download that
    ///     started before disposal may still be running, and its <c>finally</c> block then releases a
    ///     semaphore that has already been disposed. That release swallows the resulting
    ///     <see cref="ObjectDisposedException"/>, so an in-flight download never fails because of a
    ///     concurrent disposal; it can, however, fail or be canceled when the owned download client is
    ///     disposed under it. Callers should cancel and await outstanding downloads before disposing.
    /// </remarks>
    public void Dispose()
    {
        _disposed = true;
        foreach (var modelLock in _perModelLocks.Values)
        {
            modelLock.Dispose();
        }

        if (_ownsClient && _client is IDisposable disposableClient)
        {
            disposableClient.Dispose();
        }
    }

    /// <summary>
    ///     Releases a per-model-id lock, ignoring the <see cref="ObjectDisposedException"/> that results when
    ///     <see cref="Dispose"/> ran while the download was still in flight.
    /// </summary>
    private static void ReleaseQuietly(SemaphoreSlim modelLock)
    {
        try
        {
            modelLock.Release();
        }
        catch (ObjectDisposedException)
        {
            // The downloader was disposed while this download was in flight; nothing is left to release.
        }
    }

    /// <summary>
    ///     Forwards one file's progress reports to the caller's overall <see cref="IProgress{T}"/>,
    ///     rewriting <see cref="SpeechModelDownloadProgress.FileIndex"/>/<see cref="SpeechModelDownloadProgress.FileCount"/>
    ///     to reflect the file's true position within the descriptor.
    /// </summary>
    /// <remarks>
    ///     Implemented as a direct, synchronous <see cref="IProgress{T}"/> adapter rather than by
    ///     wrapping the caller's progress in another <see cref="Progress{T}"/> instance: each
    ///     <see cref="Progress{T}"/> posts its callback independently (via a captured
    ///     <see cref="SynchronizationContext"/> or the thread pool) with no ordering guarantee
    ///     across successive reports, so stacking two such instances would let same-file progress
    ///     reports for one download arrive at the caller out of order. Forwarding synchronously
    ///     here means the order in which <see cref="_client"/> calls <c>Report</c> is exactly the
    ///     order the caller's own <see cref="IProgress{T}"/> receives them.
    /// </remarks>
    private sealed class RelayProgress(
        IProgress<SpeechModelDownloadProgress> target,
        int fileIndex,
        int fileCount) : IProgress<SpeechModelDownloadProgress>
    {
        /// <inheritdoc/>
        public void Report(SpeechModelDownloadProgress value) =>
            target.Report(value with { FileIndex = fileIndex, FileCount = fileCount });
    }
}

/// <summary>
///     Describes why a <c>SpeechModelDownloader.DownloadAsync</c> call did or did not
///     result in an installed model.
/// </summary>
/// <remarks>
///     These members are intentionally declared in this order (<see cref="Failed"/> before the
///     three richer, later-added classifications) so every existing member's ordinal value stays
///     byte-identical to this enum's original three-member shape; <see cref="Failed"/> remains
///     the classification logic's final, generic fallback (a property of
///     <c>SpeechModelDownloader.ClassifyFailure</c>'s behavior, not of declaration order) for any
///     exception shape none of <see cref="NetworkBlocked"/>/<see cref="HttpError"/>/
///     <see cref="IoFailure"/> recognizes.
/// </remarks>
public enum SpeechModelDownloadOutcome
{
    /// <summary>Every declared file was fetched, verified, and installed.</summary>
    Installed,

    /// <summary>
    ///     A downloaded file's SHA-256 checksum did not match its declared value; nothing was
    ///     installed, and any prior successful install of the same model is untouched.
    /// </summary>
    ChecksumMismatch,

    /// <summary>
    ///     A download or install failure occurred whose exception type did not match any of the
    ///     more specific classifications below (<see cref="NetworkBlocked"/>,
    ///     <see cref="HttpError"/>, <see cref="IoFailure"/>) - the final, generic fallback.
    ///     Nothing was installed, and any prior successful install of the same model is
    ///     untouched.
    /// </summary>
    Failed,

    /// <summary>
    ///     The request never reached a real server, or never got a real response, in a way
    ///     consistent with network-level blocking rather than an application-level HTTP error:
    ///     either a TLS/certificate failure (for example a network appliance intercepting and
    ///     re-signing TLS traffic with an untrusted root certificate, surfacing as an
    ///     <c>HttpRequestException</c> wrapping an
    ///     <see cref="System.Security.Authentication.AuthenticationException"/>), a DNS/
    ///     connection-level failure (an <c>HttpRequestException</c> wrapping a
    ///     <see cref="System.Net.Sockets.SocketException"/> - DNS resolution failure, connection
    ///     refused, or host unreachable), or the HTTP fetch step's own request timeout (the
    ///     <c>HttpClient</c>'s <c>Timeout</c> elapsing, which is not caused by the caller's own
    ///     <see cref="CancellationToken"/>; any other cancellation that the caller's token did not
    ///     cause is reported as <see cref="Failed"/>, and a genuine caller cancellation still
    ///     propagates unchanged as <see cref="OperationCanceledException"/>, never this outcome).
    ///     Nothing was installed, and any prior successful install of the same model is
    ///     untouched.
    /// </summary>
    NetworkBlocked,

    /// <summary>
    ///     A real HTTP response was received from a server, but its status code indicated
    ///     failure (for example <c>404 Not Found</c>, <c>403 Forbidden</c>, or a <c>5xx</c>
    ///     server error) - an <c>HttpRequestException</c> with a non-<see langword="null"/>
    ///     <c>StatusCode</c>. Nothing was installed, and any prior successful install of the
    ///     same model is untouched.
    /// </summary>
    HttpError,

    /// <summary>
    ///     A local file-system failure prevented the download from completing or being staged
    ///     (for example disk full, permission denied, or a path too long) - an
    ///     <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> not otherwise
    ///     classified above. Nothing was installed, and any prior successful install of the same
    ///     model is untouched.
    /// </summary>
    IoFailure,
}

/// <summary>
///     The outcome of one <c>SpeechModelDownloader.DownloadAsync</c> call.
/// </summary>
/// <param name="Outcome">Why the download did or did not result in an installed model.</param>
/// <param name="Error">
///     The underlying/descriptive exception for any non-<see cref="SpeechModelDownloadOutcome.Installed"/>
///     outcome (<see cref="SpeechModelDownloadOutcome.ChecksumMismatch"/>,
///     <see cref="SpeechModelDownloadOutcome.Failed"/>, <see cref="SpeechModelDownloadOutcome.NetworkBlocked"/>,
///     <see cref="SpeechModelDownloadOutcome.HttpError"/>, or <see cref="SpeechModelDownloadOutcome.IoFailure"/>);
///     otherwise, <see langword="null"/>.
/// </param>
public sealed record SpeechModelDownloadResult(SpeechModelDownloadOutcome Outcome, Exception? Error = null);
