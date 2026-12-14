using System.Collections.Concurrent;
using DemaConsulting.Speech.Diagnostics;

namespace DemaConsulting.Speech.ModelManagementSubsystem;

/// <summary>
///     Enumerates the library's host-registered known models alongside each one's current
///     install state, and orchestrates downloading a known model through
///     <see cref="SpeechModelStore"/> and <see cref="SpeechModelDownloader"/>.
/// </summary>
/// <remarks>
///     This type composes the storage/download machinery with a mutable,
///     host-populated list of known models. This catalog ships with zero built-in models: core
///     has no reference to any concrete model implementation, and a host appends models via
///     <see cref="AddModels"/> (or an extension method such as the
///     <c>DemaConsulting.Speech.Onnx.Kokoro</c> package's <c>AddKokoroModels</c>) before first use.
///     <para>
///     <b>Builder contract</b>: <see cref="AddModels"/> must complete before any concurrent
///     <see cref="Enumerate"/> or <see cref="DownloadAsync"/> call begins - this type is a
///     builder for its known-model list, not a thread-safe mutable collection; mutating the list
///     concurrently with use is not supported.
///     </para>
///     <para>
///     <see cref="SpeechModelStore"/> itself only distinguishes installed/not-installed; this
///     catalog layers <see cref="SpeechModelState.Downloading"/> and
///     <see cref="SpeechModelState.FailedOrCorrupt"/> on top by tracking, in memory, which model
///     ids currently have a <see cref="DownloadAsync"/> call in flight and which model ids' most
///     recent attempt did not result in an installed model. This in-memory tracking is scoped to
///     one <see cref="SpeechModelCatalog"/> instance's lifetime; a fresh instance (for example
///     after an application restart) reports <see cref="SpeechModelState.NotDownloaded"/> for a
///     model whose only history is a prior failed attempt, since no durable "last attempt
///     failed" record exists on disk - this is an honest degradation, not a defect, consistent
///     with the fixed, small state set this library defines.
///     </para>
///     <para>
///     <b>Updates</b>: a model installed from older pins than its descriptor now declares (for example a bundle
///     revision bump under the same model id) is still installed and loadable, so it keeps reporting
///     <see cref="SpeechModelState.Downloaded"/>; the separate <see cref="IsUpdateAvailable"/> signal (and
///     <see cref="SpeechModelDescriptor.IsUpdateAvailable"/>) reports that an upgrade exists, and
///     <see cref="DownloadAsync"/> performs it side by side: the new bundle is installed beside the old one and the
///     store switches to it atomically, so the old files stay active and usable until the switch and after any failure.
///     </para>
///     <para>
///     <b>Thread safety</b>: <see cref="Enumerate"/> and <see cref="GetState"/> are safe to
///     call concurrently, from any thread, including while a <see cref="DownloadAsync"/> call
///     is in flight for the same or a different model. Concurrent <see cref="DownloadAsync"/>
///     calls for <em>different</em> model ids run fully in parallel; concurrent calls for the
///     <em>same</em> model id are serialized - a second call queues behind the first rather
///     than racing it - by the same per-model-id lock <see cref="SpeechModelDownloader"/>
///     documents on its own <c>DownloadAsync</c> overloads.
///     </para>
/// </remarks>
public sealed class SpeechModelCatalog : IDisposable
{
    /// <summary>The host-registered models this catalog instance enumerates.</summary>
    private readonly List<ISpeechModel> _knownModels;

    /// <summary>The store used to determine each known model's installed/not-installed state.</summary>
    private readonly SpeechModelStore _store;

    /// <summary>The downloader used to fetch, verify, and install a known model on request.</summary>
    private readonly SpeechModelDownloader _downloader;

    /// <summary>The set of model ids with a <see cref="DownloadAsync"/> call currently in flight.</summary>
    private readonly ConcurrentDictionary<string, byte> _downloadingModelIds = new(StringComparer.Ordinal);

    /// <summary>The set of model ids whose most recent download attempt did not install the model.</summary>
    private readonly ConcurrentDictionary<string, byte> _failedModelIds = new(StringComparer.Ordinal);

    /// <summary>
    ///     Initializes a new instance of the <see cref="SpeechModelCatalog"/> class with an
    ///     initially empty known-model list, a real <see cref="SpeechModelStore"/>, and a real
    ///     <see cref="HttpModelDownloadClient"/>.
    /// </summary>
    /// <param name="options">
    ///     Optional host-configured storage options, or <see langword="null"/> to use the
    ///     default per-user storage root. Forwarded to the internally created
    ///     <see cref="SpeechModelStore"/>.
    /// </param>
    /// <param name="diagnostics">
    ///     The sink to report structural download failures to, or <see langword="null"/> to use
    ///     <see cref="NullSpeechDiagnostics.Instance"/>.
    /// </param>
    /// <remarks>
    ///     Never throws; composition always succeeds, consistent with this library's design. This
    ///     library core ships zero built-in models - call <see cref="AddModels"/> (or an
    ///     extension method such as the <c>DemaConsulting.Speech.Onnx.Kokoro</c> package's
    ///     <c>AddKokoroModels</c>) before using <see cref="Enumerate"/> or
    ///     <see cref="DownloadAsync"/>, or this catalog enumerates to an empty list.
    /// </remarks>
    public SpeechModelCatalog(SpeechModelStoreOptions? options = null, ISpeechDiagnostics? diagnostics = null)
        : this([], new SpeechModelStore(options), null, null, diagnostics)
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="SpeechModelCatalog"/> class with an
    ///     initially empty known-model list, a real <see cref="SpeechModelStore"/>, and a real
    ///     <see cref="HttpModelDownloadClient"/> configured with host-supplied download options.
    /// </summary>
    /// <param name="options">
    ///     Optional host-configured storage options, or <see langword="null"/> to use the
    ///     default per-user storage root. Forwarded to the internally created
    ///     <see cref="SpeechModelStore"/>.
    /// </param>
    /// <param name="downloaderOptions">
    ///     Host-configurable download options (for example an internal mirror), forwarded to the
    ///     internally created <see cref="SpeechModelDownloader"/> - see
    ///     <see cref="SpeechModelDownloaderOptions.Mirror"/>.
    /// </param>
    /// <param name="diagnostics">
    ///     The sink to report structural download failures to, or <see langword="null"/> to use
    ///     <see cref="NullSpeechDiagnostics.Instance"/>.
    /// </param>
    /// <remarks>
    ///     Declared as a distinct, all-required-parameter overload (rather than a third optional
    ///     parameter appended to the two-parameter constructor above) specifically so a one- or
    ///     two-argument constructor call can only ever resolve to that original overload, never
    ///     this one - keeping this addition unambiguous with every pre-existing call shape while
    ///     still exposing the catalog's normal composition path (<see cref="AddModels"/> /
    ///     <c>AddKokoroModels</c>) to a mirror, which previously only a direct
    ///     <see cref="SpeechModelDownloader"/> construction (bypassing the catalog's model
    ///     install-hook orchestration entirely) could reach.
    /// </remarks>
    public SpeechModelCatalog(
        SpeechModelStoreOptions? options,
        SpeechModelDownloaderOptions? downloaderOptions,
        ISpeechDiagnostics? diagnostics)
        : this([], new SpeechModelStore(options), null, downloaderOptions, diagnostics)
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="SpeechModelCatalog"/> class with an
    ///     injected known-model list, store, and download client, for deterministic testing
    ///     without a real network.
    /// </summary>
    /// <param name="knownModels">
    ///     The known models this catalog instance's mutable list is seeded with. Must not be
    ///     null; may be empty. More models may be appended later via <see cref="AddModels"/>.
    /// </param>
    /// <param name="store">The store used to determine each model's installed/not-installed state. Must not be null.</param>
    /// <param name="client">
    ///     An optional download seam, or <see langword="null"/> to create and own a default
    ///     <see cref="HttpModelDownloadClient"/> internally.
    /// </param>
    /// <param name="downloaderOptions">
    ///     Host-configurable download options forwarded to the internally created
    ///     <see cref="SpeechModelDownloader"/>, or <see langword="null"/> for no mirror.
    /// </param>
    /// <param name="diagnostics">
    ///     The sink to report structural download failures to, or <see langword="null"/> to use
    ///     <see cref="NullSpeechDiagnostics.Instance"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="knownModels"/> or <paramref name="store"/> is <see langword="null"/>.
    /// </exception>
    internal SpeechModelCatalog(
        IReadOnlyList<ISpeechModel> knownModels,
        SpeechModelStore store,
        IModelDownloadClient? client,
        SpeechModelDownloaderOptions? downloaderOptions = null,
        ISpeechDiagnostics? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(knownModels);
        ArgumentNullException.ThrowIfNull(store);

        _knownModels = [.. knownModels];
        _store = store;
        _downloader = new SpeechModelDownloader(store, client, diagnostics, downloaderOptions);
    }

    /// <summary>
    ///     Appends one or more models to this catalog's known-model list.
    /// </summary>
    /// <param name="models">The models to append, in order. Must not be null, and must not contain a null entry.</param>
    /// <returns>This same <see cref="SpeechModelCatalog"/> instance, to allow call chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="models"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="models"/> contains a <see langword="null"/> entry. Failing
    ///     fast here, naming the offending index, is preferable to letting a null slip into the
    ///     known-model list and surface later as a deferred, harder-to-diagnose
    ///     <see cref="NullReferenceException"/> from <see cref="Enumerate"/> or
    ///     <see cref="DownloadAsync"/>.
    /// </exception>
    /// <remarks>
    ///     This is the builder-style seam a host (or an extension method such as the
    ///     <c>DemaConsulting.Speech.Onnx.Kokoro</c> package's <c>AddKokoroModels</c>) uses to populate
    ///     this catalog after construction, since core itself ships no built-in models. Per this
    ///     type's builder contract (see the type-level remarks), every <see cref="AddModels"/>
    ///     call must complete before any concurrent <see cref="Enumerate"/> or
    ///     <see cref="DownloadAsync"/> call begins - this method is not safe to call concurrently
    ///     with those members.
    /// </remarks>
    public SpeechModelCatalog AddModels(params ISpeechModel[] models)
    {
        ArgumentNullException.ThrowIfNull(models);

        // Reject any null entry before mutating _knownModels, so a caller's mistake fails
        // immediately at this API boundary instead of being silently accepted and only
        // surfacing later as a deferred NullReferenceException from Enumerate/DownloadAsync.
        for (var i = 0; i < models.Length; i++)
        {
            if (models[i] is null)
            {
                throw new ArgumentException(
                    $"Entry at index {i} is null; every entry in '{nameof(models)}' must be non-null.",
                    nameof(models));
            }
        }

        _knownModels.AddRange(models);
        return this;
    }

    /// <summary>
    ///     Gets the store this catalog uses to resolve each known model's installed/not-installed
    ///     state and installed-files directory.
    /// </summary>
    /// <remarks>
    ///     Exposing this lets a host compose exactly one <see cref="SpeechModelCatalog"/> for
    ///     enumeration, download, and recognizer/synthesizer composition, instead of constructing
    ///     a second, potentially divergent <see cref="SpeechModelStore"/>. See
    ///     <see cref="RecognitionSubsystem.SpeechRecognizerFactory"/> and
    ///     <see cref="SynthesisSubsystem.SpeechSynthesizerFactory"/>, whose catalog-based
    ///     <c>LoadAsync</c> overloads use this property internally. <c>Store.GetCurrentDirectory(modelId)</c> returns
    ///     the model's <em>active bundle</em> directory, which changes with every upgrade; one previous bundle is
    ///     retained, so a path a host cached survives one upgrade. Re-query it after an upgrade and do not cache it
    ///     across more than one.
    /// </remarks>
    public SpeechModelStore Store => _store;


    /// <summary>
    ///     Enumerates every known model alongside its current install state.
    /// </summary>
    /// <returns>
    ///     A snapshot list of <see cref="SpeechModelDescriptor"/>, one per entry in the known
    ///     model list this catalog was constructed with, in the same order. Empty when no models
    ///     are known.
    /// </returns>
    /// <remarks>
    ///     Never throws; a missing/unreadable store manifest degrades to an honest state, not an error. A model whose
    ///     active-bundle pointer is present but stays unreadable (for example locked by another program) does not fail
    ///     the enumeration: that one model is reported as <see cref="SpeechModelState.FailedOrCorrupt"/> with
    ///     <see cref="SpeechModelDescriptor.UnavailableReason"/> set, and every other model is described normally.
    /// </remarks>
    public IReadOnlyList<SpeechModelDescriptor> Enumerate() =>
        _knownModels
            .Select(model =>
            {
                // The update flag is only meaningful (and only allowed by the descriptor) for a Downloaded state,
                // so derive both from one state read to keep the snapshot self-consistent. A locked pointer fails
                // only this model, so catch it per model rather than letting it fail the whole snapshot.
                try
                {
                    var state = GetStateCore(model.Id);
                    return new SpeechModelDescriptor(
                        model,
                        state,
                        state == SpeechModelState.Downloaded && _store.IsOutdated(model.Id, model.DownloadDescriptor));
                }
                catch (SpeechModelStoreException ex)
                {
                    return new SpeechModelDescriptor(model, SpeechModelState.FailedOrCorrupt, false, ex.Message);
                }
            })
            .ToList();

    /// <summary>
    ///     Determines whether a known, installed model was installed from different files than its descriptor now
    ///     pins, so an upgrade is available.
    /// </summary>
    /// <param name="modelId">The model identifier to query.</param>
    /// <returns>
    ///     <see langword="true"/> when the model is in this catalog's known-model list, is installed and
    ///     <see cref="SpeechModelStore.IsOutdated"/> reports it outdated; <see langword="false"/> otherwise, including
    ///     for an id that is not a known model, a model that is not installed or a pinned install.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <remarks>
    ///     An outdated model is still installed and loadable (<see cref="GetState"/> reports
    ///     <see cref="SpeechModelState.Downloaded"/>); <see cref="DownloadAsync"/> installs the new bundle beside it
    ///     and switches to it. Reads only the active bundle's small manifest and, for a legacy install, one directory
    ///     listing; never hashes content.
    /// </remarks>
    public bool IsUpdateAvailable(string modelId)
    {
        _store.GetModelDirectory(modelId);
        var model = FindModel(modelId);
        if (model is null)
        {
            return false;
        }

        try
        {
            return _store.IsOutdated(modelId, model.DownloadDescriptor);
        }
        catch (SpeechModelStoreException)
        {
            // A locked pointer means this model's install cannot be told apart; it offers no update (see Enumerate)
            return false;
        }
    }

    /// <summary>
    ///     Lists the bundles an installed model is currently running from, as recorded by its active bundle.
    /// </summary>
    /// <param name="modelId">The model identifier to query.</param>
    /// <returns>The installed bundle names, sorted ordinally; empty when the model is not installed or has none.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <remarks>
    ///     Delegates to <see cref="SpeechModelStore.GetInstalledBundleNames"/>; never throws for ordinary storage state.
    ///     A model whose active-bundle pointer is present but stays unreadable reports no bundle names rather than
    ///     throwing (see <see cref="Enumerate"/>, which reports the reason).
    /// </remarks>
    public IReadOnlyList<string> GetInstalledBundleNames(string modelId)
    {
        try
        {
            return _store.GetInstalledBundleNames(modelId);
        }
        catch (SpeechModelStoreException)
        {
            return [];
        }
    }

    /// <summary>
    ///     Lists the bundles a known model's current download descriptor declares - the latest ones a download would
    ///     install - for comparison with <see cref="GetInstalledBundleNames"/>.
    /// </summary>
    /// <param name="modelId">The identifier of a model in this catalog's known-model list.</param>
    /// <returns>
    ///     The names (file name without <c>.zip</c>) of the descriptor's bundle zips, in descriptor order; empty when
    ///     the descriptor names no bundle zip.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="modelId"/> is null, empty, not a valid directory name, or does not match any known model.
    /// </exception>
    public IReadOnlyList<string> GetCurrentBundleNames(string modelId)
    {
        _store.GetModelDirectory(modelId);
        var model = FindModel(modelId)
            ?? throw new ArgumentException(
                $"'{modelId}' does not match any model in this catalog's known-model list.",
                nameof(modelId));

        var names = new List<string>();
        foreach (var file in model.DownloadDescriptor.Files)
        {
            if (SpeechModelBundle.TryGetBundleName(file, out var name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>
    ///     Finds a known model by its exact (ordinal) identifier.
    /// </summary>
    /// <param name="modelId">The model identifier to look up.</param>
    /// <returns>The matching model, or <see langword="null"/> when none matches.</returns>
    private ISpeechModel? FindModel(string modelId) =>
        _knownModels.FirstOrDefault(candidate => string.Equals(candidate.Id, modelId, StringComparison.Ordinal));

    /// <summary>
    ///     Determines a single model id's current install state.
    /// </summary>
    /// <param name="modelId">The model identifier to query.</param>
    /// <returns>
    ///     <see cref="SpeechModelState.Downloaded"/> when <see cref="SpeechModelStore.IsInstalled"/> reports it
    ///     installed (also while an upgrade of it is in flight, and also when its install is outdated: the old files
    ///     stay active and usable, see <see cref="IsUpdateAvailable"/>); otherwise <see cref="SpeechModelState.Downloading"/> when
    ///     a <see cref="DownloadAsync"/> call for <paramref name="modelId"/> is currently in flight on this catalog
    ///     instance; otherwise <see cref="SpeechModelState.FailedOrCorrupt"/> when this
    ///     catalog instance most recently observed a failed attempt for it; otherwise
    ///     <see cref="SpeechModelState.NotDownloaded"/>. A model whose active-bundle pointer is present but
    ///     stays unreadable (see <see cref="SpeechModelStore.IsInstalled"/>) reports
    ///     <see cref="SpeechModelState.FailedOrCorrupt"/>: it is neither known to be installed nor never installed.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <remarks>
    ///     Never throws for an honest state query; only argument validation can fail. Use <see cref="Enumerate"/> to
    ///     also learn the reason a model is unavailable.
    /// </remarks>
    public SpeechModelState GetState(string modelId)
    {
        try
        {
            return GetStateCore(modelId);
        }
        catch (SpeechModelStoreException)
        {
            return SpeechModelState.FailedOrCorrupt;
        }
    }

    /// <summary>
    ///     Determines a single model id's current install state, letting a locked active-bundle pointer's
    ///     <see cref="SpeechModelStoreException"/> reach the caller so <see cref="Enumerate"/> can report its reason.
    /// </summary>
    /// <param name="modelId">The model identifier to query.</param>
    /// <returns>The state, as described on <see cref="GetState"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="SpeechModelStoreException">Thrown when the model's active-bundle pointer exists but stays unreadable.</exception>
    private SpeechModelState GetStateCore(string modelId)
    {
        // Validate modelId the same way the store does, so an invalid id fails the same way for
        // every catalog member rather than silently reporting NotDownloaded for a typo'd id.
        _store.GetModelDirectory(modelId);

        // An installed model wins over an in-flight download: while an upgrade runs, or after a failed one, the old
        // install is still complete and loadable, so a host gating on Downloaded must not lock it out
        if (_store.IsInstalled(modelId))
        {
            return SpeechModelState.Downloaded;
        }

        if (_downloadingModelIds.ContainsKey(modelId))
        {
            return SpeechModelState.Downloading;
        }

        return _failedModelIds.ContainsKey(modelId)
            ? SpeechModelState.FailedOrCorrupt
            : SpeechModelState.NotDownloaded;
    }

    /// <summary>
    ///     Downloads, verifies, and installs a known model (or upgrades an outdated install of it side by side),
    ///     tracking a first-time download's state as <see cref="SpeechModelState.Downloading"/> for the duration of the call.
    /// </summary>
    /// <param name="modelId">
    ///     The identifier of a model present in this catalog's known-model list. Must match the
    ///     <see cref="ISpeechModel.Id"/> of one of the models returned by <see cref="Enumerate"/>.
    /// </param>
    /// <param name="progress">An optional progress sink invoked as the model's file(s) transfer.</param>
    /// <param name="cancellationToken">A token that, when canceled, aborts the in-progress download.</param>
    /// <returns>
    ///     The <see cref="SpeechModelDownloadResult"/> describing whether the model was
    ///     installed, or the honest failure reason when it was not.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="modelId"/> does not match any known model. This is an
    ///     explicit, user-invoked action (never composition or enumeration), so throwing here is
    ///     consistent with this library's "nothing throws at composition" carve-out.
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<SpeechModelDownloadResult> DownloadAsync(
        string modelId,
        IProgress<SpeechModelDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var model = FindModel(modelId);
        if (model is null)
        {
            throw new ArgumentException(
                $"'{modelId}' does not match any model in this catalog's known-model list.",
                nameof(modelId));
        }

        // Mark the model as downloading for the duration of this call, and clear any stale
        // failed marker up front - a fresh attempt deserves a fresh chance to report success.
        _downloadingModelIds[modelId] = 0;
        _failedModelIds.TryRemove(modelId, out _);
        try
        {
            // Use the ISpeechModel-aware overload (not the bare modelId/descriptor form) so the
            // model's own InstallAsync hook genuinely runs on its verified staged files before
            // the install - required for any model whose declared payload is an archive.
            var result = await _downloader
                .DownloadAsync(model, progress, cancellationToken)
                .ConfigureAwait(false);

            if (result.Outcome != SpeechModelDownloadOutcome.Installed)
            {
                _failedModelIds[modelId] = 0;
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            // Cancellation is not a "failed/corrupt" outcome - the caller asked to stop, and the
            // store's own cleanup already guarantees nothing was installed; report NotDownloaded
            // going forward rather than a misleading FailedOrCorrupt.
            throw;
        }
        catch
        {
            _failedModelIds[modelId] = 0;
            throw;
        }
        finally
        {
            _downloadingModelIds.TryRemove(modelId, out _);
        }
    }

    /// <summary>
    ///     Disposes the underlying <see cref="SpeechModelDownloader"/>.
    /// </summary>
    public void Dispose() => _downloader.Dispose();
}
