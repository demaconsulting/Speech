using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DemaConsulting.Speech.ModelManagementSubsystem;

/// <summary>
///     Owns the on-disk layout of downloaded models under a single per-user root directory: side-by-side installed
///     bundles, the pointer that names the active one, staged installs, retention of the previous bundle, and uninstall.
/// </summary>
/// <remarks>
///     <para>
///     <b>Layout</b> (per model id, under <c>{root}/{model-id}/</c>): every installed bundle lives complete and
///     immutable in its own folder <c>bundles/{bundle-folder}/</c> (for example <c>bundles/kokoro-en-v1.0-int8-b2/</c>),
///     and the small file <c>active-bundle.json</c> (the <em>pointer</em>) names the active one. The active bundle is
///     therefore changed by atomically replacing one tiny file, never by renaming a folder that an in-use recognizer or
///     synthesizer may hold open files in. <c>.tmp/{operation-id}/</c> is scratch space for an install in progress,
///     <c>.partial/</c> keeps the bytes of interrupted downloads so a later attempt can resume them, and <c>.lock</c> is
///     the writer lock (see <see cref="ModelStoreLock"/>); none of them is ever read as installed content.
///     </para>
///     <para>
///     <b>Install and upgrade</b>: a bundle is downloaded and verified into a fresh staging folder, its
///     <c>.bundle-manifest.json</c> (the pins it was installed from) is written as the last staging step, the staging
///     folder is moved to <c>bundles/{bundle-folder}/</c> (a folder nobody has opened yet), and only then is the
///     pointer flipped. A crash or failure at any point therefore leaves the pointer naming a complete bundle (or no
///     install at all): before the move nothing but scratch space changed, and after the move but before the flip the
///     committed bundle is complete but inactive, ready to be adopted by the next install without downloading again.
///     </para>
///     <para>
///     <b>Active-bundle resolution</b> (the single rule every reader shares): a valid pointer whose bundle is complete
///     wins. Otherwise (the pointer is absent, malformed, or names a missing or incomplete bundle) the model falls back,
///     in this order, to the pointer's complete <em>previous</em> bundle, a complete 0.3.x <em>legacy</em> install
///     (<c>current/</c> with its <c>install-manifest.json</c>), and the newest complete bundle under <c>bundles/</c>
///     (latest manifest install time, lowest folder name among equal times); the model is not installed only when none
///     of them is complete. A bundle is complete when its <c>.bundle-manifest.json</c> is present and well-formed
///     (current schema version, required arrays, per-file confined relative paths and 64-digit SHA-256 pins). A fallback
///     bundle is never pinned. <see cref="GetCurrentDirectory"/> returns the resolved bundle's directory, so the
///     recognizer and synthesizer factories, <see cref="ReferenceVoiceLibrary"/> and host code follow the pointer
///     without any API change. A pointer that is malformed, of an unknown schema or names a location outside the model
///     folder is ignored, never trusted and never thrown on.
///     A pointer that is present but stays unreadable (for example locked by another program) after a bounded retry
///     of about half a second is the one exception: it raises <see cref="SpeechModelStoreException"/> instead of being
///     mistaken for an absent pointer, which would silently resolve an older bundle. Readers never write; the next
///     writer-lock holder (an install, activation or <see cref="CleanUpLeftovers(string)"/>) rewrites a pointer that
///     does not name the resolved bundle so it does, and retention keeps the resolved bundle meanwhile.
///     </para>
///     <para>
///     <b>Active bundle directory is not stable</b>: <see cref="GetCurrentDirectory"/> returns the directory of the
///     <em>active bundle</em>, which changes with every upgrade (a new <c>bundles/{bundle-folder}</c>). One previous
///     bundle is retained, so a path a host cached stays valid across <em>one</em> upgrade; a host should re-query after an
///     upgrade and must not cache the path across more than one.
///     </para>
///     <para>
///     <b>Durability</b>: the pointer file content is flushed to disk before its atomic rename, but neither the rename
///     nor the move of a bundle folder is followed by a directory fsync (.NET has no portable directory flush). After a
///     power loss the persisted pointer can therefore name a bundle whose move was not persisted; that bundle reads as
///     incomplete and the resolution recovers through the fallback order above (previous bundle, legacy install, newest
///     complete bundle), never to a partial bundle and never to "not installed" while a complete bundle exists.
///     </para>
///     <para>
///     <b>Migration</b>: a 0.3.x install is adopted in place. It is resolved as just another bundle location
///     (<c>current</c>) whenever no valid pointer exists, with no write at all, and the first upgrade writes the first
///     pointer (<c>active = bundles/{new}</c>, <c>previous = current</c>). The legacy folder is never moved, rewritten
///     or deleted by migration, because moving it is exactly the rename of a possibly in-use folder this design
///     avoids; it is removed only by the retention policy below.
///     </para>
///     <para>
///     <b>Retention</b>: the active bundle and the one before it are kept, so a bad bundle can be rolled back from.
///     <see cref="CleanUpLeftovers(string)"/> (and every successful activation) removes older bundles and, once superseded
///     twice, the legacy <c>current/</c>; <see cref="CleanUpLeftovers(string, bool)"/> with <c>includePrevious</c> also
///     removes the previous bundle (never the active one), which is what <c>speech-cli clean --previous</c> uses. A
///     bundle that was committed but never activated (a crash between its commit and its pointer flip) is removed like
///     any other non-active, non-previous bundle while another bundle is active; the next install downloads it again.
///     Removal is best-effort, including the in-use check: every file of a candidate is
///     probed with an exclusive open, and a candidate with any file open elsewhere is skipped whole and retried by a
///     later cleanup. The probe is a best-effort skip, not a guarantee (on Unix an open file does not prevent deletion,
///     and a reader could open a file between the probe and the delete). Only a bundle that is neither active nor the
///     fallback the resolution would pick is a candidate, and readers never resolve those, so only a caller holding a
///     path cached from two or more upgrades ago is exposed. A candidate's completeness marker is deleted first, so a
///     partly deleted folder never reads as a complete bundle. A reader that resolved an old bundle and has not yet
///     opened any of its files could still find it removed if <em>two</em> upgrades complete in the meantime; keeping
///     the previous bundle makes that a two-upgrade window.
///     </para>
///     <para>
///     <b>Concurrency</b>: readers (<see cref="IsInstalled"/>, <see cref="GetCurrentDirectory"/>, a loaded model) take no
///     lock. Every writer (install, activation, rollback, <see cref="Uninstall"/>, <see cref="CleanUpLeftovers(string)"/>) takes
///     the model's operating-system-backed writer lock, so writers in different threads, store instances and
///     processes never interleave. The internal install steps assume the caller (<see cref="SpeechModelDownloader"/>)
///     already holds that lock. All query members are safe to call concurrently with a writer.
///     </para>
/// </remarks>
public sealed class SpeechModelStore
{
    /// <summary>The name of the legacy (0.3.x) installed-content directory, and the pointer location that names it.</summary>
    private const string CurrentDirectoryName = "current";

    /// <summary>The name of the legacy install-manifest sidecar file within a model's directory.</summary>
    private const string ManifestFileName = "install-manifest.json";

    /// <summary>The name of the scratch/staging directory within a model's directory.</summary>
    private const string StagingRootName = ".tmp";

    /// <summary>The prefix given to a renamed-away former <c>current/</c> directory by 0.3.x, pending best-effort cleanup.</summary>
    private const string ReplacedDirectoryPrefix = "current.replaced-";

    /// <summary>
    ///     The name of the directory, within a model's directory, that keeps the bytes of interrupted downloads so a
    ///     later attempt can resume them.
    /// </summary>
    private const string PartialDirectoryName = ".partial";

    /// <summary>The name of the directory, within a model's directory, that holds the side-by-side bundle folders.</summary>
    private const string BundlesDirectoryName = "bundles";

    /// <summary>The name of the pointer file, within a model's directory, that names the active bundle.</summary>
    private const string PointerFileName = "active-bundle.json";

    /// <summary>The name of the writer-lock file within a model's directory.</summary>
    private const string LockFileName = ".lock";

    /// <summary>The name of the completeness marker and pin record written inside every bundle folder.</summary>
    internal const string BundleManifestFileName = ".bundle-manifest.json";

    /// <summary>The prefix of a pointer location that names a bundle folder (<c>bundles/{folder}</c>).</summary>
    private const string BundleLocationPrefix = BundlesDirectoryName + "/";

    /// <summary>The schema version this library reads and writes for the pointer and the bundle manifest.</summary>
    private const int CurrentSchemaVersion = 1;

    /// <summary>How many hexadecimal characters of a SHA-256 hash name a generated bundle folder (keeps Windows paths short).</summary>
    private const int FolderHashLength = 16;

    /// <summary>The number of attempts made to atomically replace the pointer or move a staged bundle into place.</summary>
    private const int TransientRetryAttempts = 20;

    /// <summary>The file-name pattern of the temporary files a pointer flip writes before its atomic rename.</summary>
    private const string PointerTemporaryPattern = PointerFileName + ".tmp-*";

    /// <summary>The default time a writer waits for another writer of the same model before giving up.</summary>
    private static readonly TimeSpan DefaultLockTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     The default waits between the attempts to read the pointer, about half a second in total, so a reader rides
    ///     out a writer replacing the pointer (or a scanner holding it open) instead of mistaking it for absent.
    /// </summary>
    private static readonly TimeSpan[] DefaultPointerReadDelays =
    [
        TimeSpan.FromMilliseconds(1),
        TimeSpan.FromMilliseconds(2),
        TimeSpan.FromMilliseconds(5),
        TimeSpan.FromMilliseconds(10),
        TimeSpan.FromMilliseconds(20),
        TimeSpan.FromMilliseconds(40),
        TimeSpan.FromMilliseconds(80),
        TimeSpan.FromMilliseconds(160),
        TimeSpan.FromMilliseconds(180),
    ];

    /// <summary>The serializer options shared by the pointer and the bundle manifest (camel-case members, lenient on read).</summary>
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>The waits between pointer-read attempts.</summary>
    private readonly IReadOnlyList<TimeSpan> _pointerReadDelays;

    /// <summary>Performs one wait between pointer-read attempts.</summary>
    private readonly Action<TimeSpan> _pointerReadSleep;

    /// <summary>
    ///     Initializes a new instance of the <see cref="SpeechModelStore"/> class.
    /// </summary>
    /// <param name="options">
    ///     Optional host-configured storage options, or <see langword="null"/> to use the default
    ///     per-user <see cref="Environment.SpecialFolder.LocalApplicationData"/> root. A null,
    ///     empty, or whitespace-only <see cref="SpeechModelStoreOptions.RootPathOverride"/> also selects the default.
    /// </param>
    /// <remarks>Never throws; the root directory is created lazily on first write.</remarks>
    public SpeechModelStore(SpeechModelStoreOptions? options = null)
        : this(options, DefaultLockTimeout)
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="SpeechModelStore"/> class with a custom writer-lock wait and
    ///     retention, so tests can exercise lock contention and retention quickly and deterministically.
    /// </summary>
    /// <param name="options">Optional storage options; see <see cref="SpeechModelStore(SpeechModelStoreOptions)"/>.</param>
    /// <param name="lockTimeout">How long a writer waits for another writer of the same model before it fails.</param>
    /// <param name="retainedPreviousBundles">
    ///     How many superseded bundles are kept besides the active one: <c>1</c> (the default) keeps the previous bundle
    ///     for rollback, <c>0</c> keeps only the active bundle. Values above one behave as one, because the pointer
    ///     records a single previous bundle.
    /// </param>
    /// <param name="pointerReadDelays">
    ///     The waits between the attempts to read the pointer (one more attempt than waits), or <see langword="null"/>
    ///     for the default of about 500 ms in total.
    /// </param>
    /// <param name="pointerReadSleep">
    ///     Performs one wait between pointer-read attempts, or <see langword="null"/> to sleep the thread; tests inject
    ///     it to run the retries instantly and to act (for example release a lock) between attempts.
    /// </param>
    internal SpeechModelStore(
        SpeechModelStoreOptions? options,
        TimeSpan lockTimeout,
        int retainedPreviousBundles = 1,
        IReadOnlyList<TimeSpan>? pointerReadDelays = null,
        Action<TimeSpan>? pointerReadSleep = null)
    {
        RootPath = !string.IsNullOrWhiteSpace(options?.RootPathOverride)
            ? options.RootPathOverride
            : Path.Join(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DemaConsulting.Speech",
                "Models");
        LockTimeout = lockTimeout;
        RetainedPreviousBundles = retainedPreviousBundles;
        _pointerReadDelays = pointerReadDelays ?? DefaultPointerReadDelays;
        _pointerReadSleep = pointerReadSleep ?? Thread.Sleep;
    }

    /// <summary>
    ///     Gets the root directory under which every model's own directory is stored. It is the
    ///     absolute per-user default, or <see cref="SpeechModelStoreOptions.RootPathOverride"/>
    ///     verbatim (so as absolute as the host made it).
    /// </summary>
    public string RootPath { get; }

    /// <summary>Gets how long a writer waits for another writer of the same model before it fails.</summary>
    internal TimeSpan LockTimeout { get; }

    /// <summary>Gets how many superseded bundles are kept besides the active one (see the constructor).</summary>
    internal int RetainedPreviousBundles { get; }

    /// <summary>
    ///     Gets the directory containing every artifact (installed bundles, pointer, scratch space and lock) for one model.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <returns>The absolute path <c>{RootPath}/{modelId}</c>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    public string GetModelDirectory(string modelId)
    {
        ValidateModelId(modelId);
        return Path.Join(RootPath, modelId);
    }

    /// <summary>
    ///     Gets the directory holding a model's active bundle: the content a recognizer or synthesizer loads.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <returns>
    ///     The absolute path of the active bundle directory (<c>bundles/{bundle-folder}</c> named by the pointer, or the
    ///     legacy <c>current/</c> directory of a 0.3.x install). When the model is not installed it is the legacy
    ///     <c>{RootPath}/{modelId}/current</c> path, which then does not exist.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="SpeechModelStoreException">Thrown when the active-bundle pointer exists but stays unreadable (see <see cref="ResolveActive"/>).</exception>
    /// <remarks>
    ///     The name is historical: since side-by-side bundles the result is the <em>active bundle's</em> directory, which
    ///     is no longer always <c>{modelId}/current</c> and <strong>changes whenever the model is upgraded</strong>. One
    ///     previous bundle is retained, so a path a host cached stays valid across one upgrade; re-query after an upgrade
    ///     and do not cache the path across more than one upgrade. Resolve it again for
    ///     each load rather than caching or hard-coding it. Reads only the pointer and manifest files and takes no lock;
    ///     it never throws for ordinary storage state, but a pointer that is present and stays locked after a bounded
    ///     retry raises <see cref="SpeechModelStoreException"/> rather than being treated as absent.
    /// </remarks>
    public string GetCurrentDirectory(string modelId) =>
        ResolveActive(modelId)?.Directory ?? GetLegacyCurrentDirectory(modelId);

    /// <summary>
    ///     Gets the legacy (0.3.x) <c>current/</c> directory of a model, whether or not it exists or is the active bundle.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <returns>The absolute path <c>{RootPath}/{modelId}/current</c>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    internal string GetLegacyCurrentDirectory(string modelId) =>
        Path.Join(GetModelDirectory(modelId), CurrentDirectoryName);

    /// <summary>
    ///     Gets the directory that keeps a model's partially downloaded files between download attempts.
    /// </summary>
    /// <remarks>
    ///     <c>{root}/{model-id}/.partial/</c> lives beside, never inside, the staging and installed directories: it
    ///     must survive an abandoned staging directory and the leftover cleanup that runs before every attempt (see
    ///     <see cref="CleanUpLeftovers(string)"/>), because keeping it is what lets the next attempt resume. It is never read
    ///     as installed content. <see cref="SpeechModelDownloader"/> removes it after a successful install, and
    ///     <see cref="Uninstall"/> removes it best-effort.
    /// </remarks>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <returns>The absolute path to the model's <c>.partial/</c> directory. The directory itself may not exist.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    internal string GetPartialDirectory(string modelId) =>
        Path.Join(GetModelDirectory(modelId), PartialDirectoryName);

    /// <summary>
    ///     Best-effort deletes a model's <c>.partial/</c> directory, once the files it held are no longer needed.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <remarks>Never throws for a deletion failure; a directory that cannot be removed is left for a later call.</remarks>
    internal void DeletePartialDirectory(string modelId) => TryDeleteDirectoryRecursively(GetPartialDirectory(modelId));

    /// <summary>
    ///     Determines whether a model is currently installed and ready to use.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <returns>
    ///     <see langword="true"/> when the model has an active bundle: a valid pointer naming a complete bundle, or the
    ///     recovery fallback (previous bundle, complete legacy (0.3.x) <c>current/</c> install, newest complete bundle);
    ///     <see langword="false"/> only when no bundle is complete, including when a bundle folder exists but its
    ///     completeness marker is missing, unreadable or malformed (a crash during an install), which is
    ///     treated as not installed rather than falsely "installed".
    /// </returns>
    /// <exception cref="SpeechModelStoreException">Thrown when the active-bundle pointer exists but stays unreadable (see <see cref="ResolveActive"/>).</exception>
    /// <remarks>
    ///     Never throws for ordinary storage state; an unreadable bundle file is treated as "not installed". Only an
    ///     active-bundle pointer that is present and stays locked after a bounded retry raises
    ///     <see cref="SpeechModelStoreException"/>, because treating it as absent could report an older bundle.
    /// </remarks>
    public bool IsInstalled(string modelId) => ResolveActive(modelId) is not null;

    /// <summary>
    ///     Determines whether an installed model was installed from different files than a download descriptor now
    ///     pins, so a host can offer (or <see cref="SpeechModelDownloader"/> can perform) an upgrade.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="descriptor">The model's current download descriptor, whose per-file pins are compared.</param>
    /// <returns>
    ///     <see langword="true"/> only when <see cref="IsInstalled"/> is <see langword="true"/>, the active bundle is not
    ///     pinned (see the remarks) and the install is known to differ from <paramref name="descriptor"/>;
    ///     <see langword="false"/> when the model is not installed, when the installed pins match, when the active
    ///     bundle is pinned, or when the install cannot be told apart from the descriptor.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="descriptor"/> is <see langword="null"/>.</exception>
    /// <remarks>
    ///     <para>
    ///     A bundle's pins (its relative install path and SHA-256 checksum, per file) are recorded in its
    ///     <c>.bundle-manifest.json</c> when it is installed, so this check reads only that small file; it never
    ///     re-hashes the installed content. The install is outdated when the recorded set differs from the
    ///     descriptor's set: any changed checksum (compared without regard to letter case), added file or removed file
    ///     (paths compared exactly). For a bundled model the pinned file is the bundle zip, so a new bundle revision
    ///     changes its checksum. An outdated install stays installed and loadable.
    ///     </para>
    ///     <para>
    ///     A legacy (0.3.x) install records no pins. Re-downloading every such model would silently fetch gigabytes for
    ///     models that did not change, and ignoring them would leave a replaced bundle installed forever, so a cheap
    ///     probe decides: an installed bundle leaves its metadata under <c>licenses/{bundle-name}/</c>, so a descriptor
    ///     naming a bundle zip (see <see cref="SpeechModelBundle"/>) is current only when each named bundle's folder
    ///     exists. A descriptor with no bundle-shaped file gives no evidence either way and is treated as current.
    ///     </para>
    ///     <para>
    ///     A bundle whose pointer is <em>pinned</em> (an explicit "do not upgrade this bundle", set by an internal
    ///     rollback) is never reported outdated and is never replaced by <see cref="SpeechModelDownloader"/>. Never
    ///     throws for ordinary storage state (a pointer that stays locked raises <see cref="SpeechModelStoreException"/>,
    ///     see <see cref="IsInstalled"/>).
    ///     </para>
    /// </remarks>
    public bool IsOutdated(string modelId, SpeechModelDownloadDescriptor descriptor)
    {
        // Validate both arguments before looking at the disk, so a bad call fails the same way for every store state
        _ = GetModelDirectory(modelId);
        ArgumentNullException.ThrowIfNull(descriptor);

        // A model that is not installed has nothing to be out of date; it needs a first install, not an upgrade. A
        // pinned bundle is deliberately kept as it is.
        var active = ResolveActive(modelId);
        if (active is null || active.Pinned)
        {
            return false;
        }

        // A legacy install recorded no pins: use the cheap bundle probe
        if (active.Manifest is null)
        {
            return IsLegacyInstallOutdated(active.Directory, descriptor);
        }

        return PinsDiffer(active.Manifest.Files, descriptor.Files);
    }

    /// <summary>
    ///     Lists the bundles an installed model was installed from.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <returns>
    ///     The names (for example <c>kokoro-en-v1.0-int8-b2</c>) of the active bundle's bundle zips as recorded in its
    ///     manifest or, for a legacy install, the names of the directories under <c>current/licenses/</c>; sorted
    ///     ordinally. Empty when the model is not installed or installed no bundle zip.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <remarks>
    ///     Lets a host show which bundle is installed (for example next to an update-available marker). Reads only a
    ///     small file or one directory listing; never throws for ordinary storage state (a pointer that stays locked
    ///     raises <see cref="SpeechModelStoreException"/>, see <see cref="IsInstalled"/>).
    /// </remarks>
    public IReadOnlyList<string> GetInstalledBundleNames(string modelId)
    {
        var active = ResolveActive(modelId);
        if (active is null)
        {
            return [];
        }

        // A bundle written by this library lists its bundle names in its manifest
        if (active.Manifest is not null)
        {
            return [.. (active.Manifest.Bundles ?? []).Where(name => name is not null).Order(StringComparer.Ordinal)];
        }

        // A legacy install left one metadata folder per bundle under licenses/
        try
        {
            var licensesDirectory = Path.Join(active.Directory, SpeechModelBundle.LicensesDirectoryName);
            return Directory.Exists(licensesDirectory)
                ? [.. Directory.EnumerateDirectories(licensesDirectory)
                    .Select(directory => Path.GetFileName(directory))
                    .Order(StringComparer.Ordinal)]
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort: a folder that cannot be listed simply reports no bundle names
            return [];
        }
    }

    /// <summary>
    ///     Decides whether a legacy install made without recorded pins is out of date, using the bundle metadata folders.
    /// </summary>
    /// <param name="activeDirectory">The legacy <c>current/</c> directory.</param>
    /// <param name="descriptor">The model's current download descriptor.</param>
    /// <returns>
    ///     <see langword="true"/> when the descriptor names at least one bundle zip whose
    ///     <c>licenses/{name}/</c> folder is missing; otherwise <see langword="false"/> (including when it names no
    ///     bundle at all, where there is no evidence).
    /// </returns>
    private static bool IsLegacyInstallOutdated(string activeDirectory, SpeechModelDownloadDescriptor descriptor)
    {
        var licensesDirectory = Path.Join(activeDirectory, SpeechModelBundle.LicensesDirectoryName);
        foreach (var file in descriptor.Files)
        {
            if (SpeechModelBundle.TryGetBundleName(file, out var bundleName)
                && !Directory.Exists(Path.Join(licensesDirectory, bundleName)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Compares the pins recorded in a bundle manifest with a descriptor's files.
    /// </summary>
    /// <param name="recorded">The recorded pins; <see langword="null"/> (a hand-edited manifest) counts as none.</param>
    /// <param name="files">The descriptor's files.</param>
    /// <returns><see langword="true"/> when any path or checksum differs, or a file was added or removed.</returns>
    /// <remarks>Lenient by design: a hand-edited manifest with a null entry, null member or repeated path never throws.</remarks>
    private static bool PinsDiffer(IReadOnlyList<BundleFile?>? recorded, IReadOnlyList<SpeechModelDownloadFile> files)
    {
        // Build the recorded set leniently, then require the same paths, the same checksums and nothing added or removed
        var installed = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var entry in recorded ?? [])
        {
            if (entry?.RelativePath is { } recordedPath)
            {
                installed[recordedPath] = entry.Sha256;
            }
        }

        if (installed.Count != files.Count)
        {
            return true;
        }

        foreach (var file in files)
        {
            if (!installed.TryGetValue(SpeechModelBundle.NormalizePath(file), out var recordedChecksum)
                || !string.Equals(recordedChecksum, file.Sha256Checksum, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Derives the name of the side-by-side folder a bundle is installed into from the files of its download descriptor.
    /// </summary>
    /// <param name="files">The download descriptor's files. Must not be null.</param>
    /// <param name="variant">
    ///     An optional internal variant of the same files (for example the emotion clips of a reference voice pack),
    ///     appended as <c>-{variant}</c> so two variants of one download install side by side; or <see langword="null"/>.
    /// </param>
    /// <returns>
    ///     The bundle's own name when exactly one file is a bundle zip (for example <c>kokoro-en-v1.0-int8-b2</c>);
    ///     <c>set-{hash}</c> when several are (a short hash of the sorted names, keeping Windows paths short);
    ///     <c>files-{hash}</c> when none is (a short hash of the sorted install paths and checksums); with the variant
    ///     suffix when one is given. Always a single safe path segment.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="files"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="variant"/> is not a single valid directory-name segment.</exception>
    /// <remarks>
    ///     A pure function of its arguments, so the same descriptor always maps to the same folder: that is what lets
    ///     an install find (and adopt) a bundle an earlier, interrupted attempt already committed.
    /// </remarks>
    internal static string GetBundleFolderName(IReadOnlyList<SpeechModelDownloadFile> files, string? variant = null)
    {
        ArgumentNullException.ThrowIfNull(files);

        // Name the folder after the bundle itself, or after a hash when there is no single bundle name to use
        var bundleNames = GetBundleNames(files);
        var name = bundleNames.Count switch
        {
            1 => bundleNames[0],
            > 1 => "set-" + HashPrefix(string.Join('\n', bundleNames.Order(StringComparer.Ordinal))),
            _ => "files-" + HashPrefix(string.Join(
                '\n',
                files
                    .Select(file => SpeechModelBundle.NormalizePath(file) + ":" + file.Sha256Checksum.ToLowerInvariant())
                    .Order(StringComparer.Ordinal))),
        };

        if (variant is null)
        {
            return name;
        }

        ValidatePathSegment(variant, nameof(variant));
        return name + "-" + variant;
    }

    /// <summary>
    ///     Lists the bundle names among a descriptor's files, in descriptor order.
    /// </summary>
    /// <param name="files">The descriptor's files.</param>
    /// <returns>The names of the files that are bundle zips; empty when none is.</returns>
    private static List<string> GetBundleNames(IReadOnlyList<SpeechModelDownloadFile> files)
    {
        var names = new List<string>();
        foreach (var file in files)
        {
            if (SpeechModelBundle.TryGetBundleName(file, out var name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>
    ///     Hashes text with SHA-256 and returns the leading hexadecimal characters, used to name generated folders.
    /// </summary>
    /// <param name="text">The text to hash (UTF-8).</param>
    /// <returns>The first <see cref="FolderHashLength"/> lower-case hexadecimal characters of the hash.</returns>
    private static string HashPrefix(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..FolderHashLength];

    /// <summary>
    ///     Begins a new install/repair operation for a model by creating a fresh, empty staging
    ///     directory that is never mistaken for installed content.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <returns>
    ///     A tuple of a new, unique operation id and the absolute path to its staging directory
    ///     (<c>{ModelDirectory}/.tmp/{operationId}</c>), already created and empty.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <remarks>
    ///     Called by <see cref="SpeechModelDownloader"/> before downloading; no installed bundle and not the pointer is
    ///     touched by this call, so any model already in use is unaffected.
    /// </remarks>
    internal (string OperationId, string StagingDirectory) BeginStaging(string modelId)
    {
        var operationId = Guid.NewGuid().ToString("N");
        var stagingDirectory = Path.Join(GetModelDirectory(modelId), StagingRootName, operationId);

        // Another installer finishing may delete the empty .tmp parent between its creation and ours
        // (TryDeleteEmptyDirectory), so retry the creation a few times
        var attempt = 0;
        while (true)
        {
            try
            {
                Directory.CreateDirectory(stagingDirectory);
                break;
            }
            catch (Exception ex) when (++attempt < 5 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(10 * attempt);
            }
        }

        return (operationId, stagingDirectory);
    }

    /// <summary>
    ///     Installs a fully verified staging directory as a new bundle and makes it the active one: commits it
    ///     (<see cref="CommitBundle"/>), flips the pointer to it (<see cref="ActivateBundle"/>) and prunes superseded
    ///     bundles (<see cref="PruneBundles"/>).
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="operationId">The operation id returned by the matching <see cref="BeginStaging"/> call.</param>
    /// <param name="stagingDirectory">The verified staging directory to install, as returned by <see cref="BeginStaging"/>.</param>
    /// <param name="totalSizeBytes">The total installed size in bytes, recorded in the bundle manifest for cheap reporting.</param>
    /// <param name="files">
    ///     The download descriptor's files, whose pins are recorded in the bundle manifest (so <see cref="IsOutdated"/>
    ///     can later compare them with a changed descriptor) and which name the bundle folder; or <see langword="null"/>
    ///     to record none and name the folder after the operation.
    /// </param>
    /// <param name="variant">An optional bundle variant (see <see cref="GetBundleFolderName"/>), or <see langword="null"/>.</param>
    /// <returns>The name of the bundle folder that is now active.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="modelId"/> is invalid, when <paramref name="operationId"/> is not a single
    ///     valid directory-name segment, or when <paramref name="stagingDirectory"/> is not exactly the staging
    ///     directory (<c>.tmp/{operationId}</c>) of that operation; nothing is touched in any of these cases.
    /// </exception>
    /// <remarks>
    ///     The caller must hold the model's writer lock (<see cref="AcquireLock"/>). Failures of the individual steps
    ///     propagate as documented there; the previously active bundle stays active unless the pointer flip itself succeeds.
    /// </remarks>
    internal string CompleteInstall(
        string modelId,
        string operationId,
        string stagingDirectory,
        long totalSizeBytes,
        IReadOnlyList<SpeechModelDownloadFile>? files = null,
        string? variant = null)
    {
        // A bundle without pins (a hand-built test install) is named after its operation so installs never collide
        var folderName = files is null
            ? "op-" + operationId
            : GetBundleFolderName(files, variant);

        CommitBundle(modelId, operationId, stagingDirectory, folderName, files ?? [], totalSizeBytes);
        ActivateBundle(modelId, folderName);

        // Superseded bundles are removed best-effort now that the new one is active
        PruneBundles(modelId);
        return folderName;
    }

    /// <summary>
    ///     Publishes a fully verified staging directory as a complete, inactive bundle folder: writes its manifest as the
    ///     last staging step and then moves the whole folder to <c>bundles/{folderName}</c>.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="operationId">The operation id returned by the matching <see cref="BeginStaging"/> call.</param>
    /// <param name="stagingDirectory">The verified staging directory to publish.</param>
    /// <param name="folderName">The bundle folder name (see <see cref="GetBundleFolderName"/>); a single valid segment.</param>
    /// <param name="files">The descriptor files whose pins are recorded in the manifest.</param>
    /// <param name="totalSizeBytes">The total installed size in bytes.</param>
    /// <exception cref="ArgumentException">Thrown when an id, the folder name or the staging directory is invalid; nothing is touched.</exception>
    /// <exception cref="InvalidDataException">Thrown when the staged content already contains the reserved <c>.bundle-manifest.json</c> file name.</exception>
    /// <exception cref="IOException">
    ///     Thrown when a complete bundle already occupies the folder name, or the folder cannot be moved into place.
    /// </exception>
    /// <remarks>
    ///     The manifest is the bundle's completeness marker, so it is written into the staging folder <em>before</em>
    ///     the single directory move that publishes it: a bundle folder is either absent or complete. The staging folder
    ///     was never opened by a reader, so renaming it is safe; no folder that may contain open files is ever renamed.
    ///     The new bundle is not yet active - a crash after this step leaves the old bundle active and this one
    ///     adoptable. A leftover folder of that name without a marker (a partly deleted bundle) is garbage and is
    ///     replaced. The caller must hold the model's writer lock.
    /// </remarks>
    internal void CommitBundle(
        string modelId,
        string operationId,
        string stagingDirectory,
        string folderName,
        IReadOnlyList<SpeechModelDownloadFile> files,
        long totalSizeBytes)
    {
        var modelDirectory = GetModelDirectory(modelId);

        // The operation id and folder name become part of paths and the staging directory is renamed into the model's
        // bundles folder, so guard all of them
        ValidatePathSegment(operationId, nameof(operationId));
        ValidatePathSegment(folderName, nameof(folderName));
        ArgumentException.ThrowIfNullOrWhiteSpace(stagingDirectory);
        var expectedStaging = Path.GetFullPath(Path.Join(modelDirectory, StagingRootName, operationId));
        var actualStaging = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stagingDirectory));
        if (!string.Equals(actualStaging, expectedStaging, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"Staging directory '{stagingDirectory}' is not the staging directory of operation '{operationId}' " +
                $"for model '{modelId}'.",
                nameof(stagingDirectory));
        }

        // Write the manifest last so the one directory move below publishes a complete bundle. The pins are recorded
        // with the path normalized and the checksum lower-cased, ordered by path, so IsOutdated can compare them later.
        var manifestPath = Path.Join(stagingDirectory, BundleManifestFileName);
        if (File.Exists(manifestPath))
        {
            throw new InvalidDataException(
                $"The staged content of model '{modelId}' contains the reserved file name '{BundleManifestFileName}'.");
        }

        var manifest = new BundleManifest(
            CurrentSchemaVersion,
            [.. GetBundleNames(files).Order(StringComparer.Ordinal)],
            [.. files
                .Select(file => new BundleFile(
                    SpeechModelBundle.NormalizePath(file),
                    file.Sha256Checksum.ToLowerInvariant()))
                .OrderBy(file => file.RelativePath, StringComparer.Ordinal)],
            totalSizeBytes,
            DateTimeOffset.UtcNow);
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, JsonOptions));

        // A complete bundle must never be overwritten; a marker-less folder is garbage from a partly deleted bundle
        var bundlesDirectory = Path.Join(modelDirectory, BundlesDirectoryName);
        var destination = Path.Join(bundlesDirectory, folderName);
        if (Directory.Exists(destination))
        {
            if (TryReadBundleManifest(destination) is not null)
            {
                throw new IOException($"Bundle folder '{folderName}' of model '{modelId}' is already installed.");
            }

            TryDeleteDirectoryRecursively(destination);
            if (Directory.Exists(destination))
            {
                throw new IOException(
                    $"A partly removed bundle folder '{folderName}' of model '{modelId}' could not be cleared.");
            }
        }

        // Publish: a same-volume directory rename, retried because antivirus/indexers can hold a new folder briefly
        Directory.CreateDirectory(bundlesDirectory);
        RetryTransient(() => Directory.Move(stagingDirectory, destination));

        // The staging root is now usually empty; remove it so no stray .tmp folder is left behind
        TryDeleteEmptyDirectory(Path.Join(modelDirectory, StagingRootName));
    }

    /// <summary>
    ///     Reports how a bundle folder of the model compares with a download descriptor, so an install can adopt a bundle
    ///     an earlier attempt already committed instead of downloading it again.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="folderName">The bundle folder name (see <see cref="GetBundleFolderName"/>).</param>
    /// <param name="files">The descriptor files the bundle should have been installed from.</param>
    /// <returns>The state of the bundle slot.</returns>
    /// <exception cref="ArgumentException">Thrown when the model id or folder name is invalid.</exception>
    internal BundleSlotState InspectBundle(string modelId, string folderName, IReadOnlyList<SpeechModelDownloadFile> files)
    {
        ValidatePathSegment(folderName, nameof(folderName));
        var directory = Path.Join(GetModelDirectory(modelId), BundlesDirectoryName, folderName);
        if (!Directory.Exists(directory))
        {
            return BundleSlotState.Absent;
        }

        var manifest = TryReadBundleManifest(directory);
        if (manifest is null)
        {
            return BundleSlotState.Incomplete;
        }

        return PinsDiffer(manifest.Files, files) ? BundleSlotState.DiffersFromPins : BundleSlotState.MatchesPins;
    }

    /// <summary>
    ///     Makes a committed bundle the active one by atomically replacing the pointer file, recording the bundle that was
    ///     active as the previous one.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="folderName">The name of a complete bundle folder under <c>bundles/</c>.</param>
    /// <exception cref="ArgumentException">Thrown when the model id or folder name is invalid.</exception>
    /// <exception cref="SpeechModelStoreException">
    ///     Thrown when the bundle is missing or incomplete, or when the pointer could not be replaced; the previously
    ///     active bundle is then still active.
    /// </exception>
    /// <remarks>
    ///     The pointer is written to a temporary file, flushed to disk and moved over the pointer in one atomic rename, so
    ///     a reader sees the old pointer or the new one, never a partial one, and a crash leaves one of the two.
    ///     Activating the bundle that is already active leaves the active and previous bundles as they are, and only
    ///     clears a pin if there is one (no write at all when the bundle is active and not pinned). The new pointer is
    ///     not pinned (an upgrade clears a pin). Stray pointer temporary files of an earlier crashed flip are removed
    ///     first (see <see cref="WritePointer"/>). The caller must hold the model's writer lock.
    /// </remarks>
    internal void ActivateBundle(string modelId, string folderName)
    {
        var modelDirectory = GetModelDirectory(modelId);
        ValidatePathSegment(folderName, nameof(folderName));

        // Only a complete bundle may ever be named by the pointer
        var newLocation = BundleLocationPrefix + folderName;
        if (TryResolveLocation(modelDirectory, newLocation) is null)
        {
            throw new SpeechModelStoreException(
                $"Cannot activate bundle '{folderName}' of model '{modelId}': it is missing or incomplete.");
        }

        // The bundle that is active now (a bundle folder or the legacy current/) becomes the rollback target
        var active = ResolveActive(modelId);
        if (string.Equals(active?.Location, newLocation, StringComparison.Ordinal))
        {
            // Already active: nothing to switch, but an activation still clears a pin so the bundle can be upgraded again,
            // and rewrites a pointer that did not name it (the resolution had fallen back to this bundle)
            if (active!.Pinned || active.NeedsRepair)
            {
                WritePointer(modelDirectory, new ActiveBundlePointer(CurrentSchemaVersion, newLocation, active.PreviousLocation, false, DateTimeOffset.UtcNow));
            }

            return;
        }

        WritePointer(modelDirectory, new ActiveBundlePointer(CurrentSchemaVersion, newLocation, active?.Location, false, DateTimeOffset.UtcNow));
    }

    /// <summary>
    ///     Switches back to the previous bundle and pins it, so a bad upgrade can be undone without downloading.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <returns>The name of the bundle folder that is now active (<c>current</c> for a legacy install).</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="SpeechModelStoreException">
    ///     Thrown when there is no complete previous bundle to go back to, when the writer lock cannot be taken in time,
    ///     or when the pointer could not be replaced.
    /// </exception>
    /// <remarks>
    ///     Internal (tested) primitive: no public rollback API exists yet. The active and previous bundles trade places,
    ///     and the pointer is pinned so <see cref="IsOutdated"/> reports <see langword="false"/> and the downloader does
    ///     not upgrade again until the pin is cleared (a later activation clears it). Takes the model's writer lock itself.
    /// </remarks>
    internal string RollBack(string modelId)
    {
        var modelDirectory = GetModelDirectory(modelId);

        // A model with no folder has nothing to go back to (and no lock file may be created for it)
        if (!Directory.Exists(modelDirectory))
        {
            throw new SpeechModelStoreException($"Model '{modelId}' has no previous bundle to roll back to.");
        }

        using var lease = AcquireLock(modelId, CancellationToken.None);
        var active = ResolveActive(modelId);
        if (active?.PreviousLocation is not { } previousLocation)
        {
            throw new SpeechModelStoreException($"Model '{modelId}' has no previous bundle to roll back to.");
        }

        WritePointer(modelDirectory, new ActiveBundlePointer(CurrentSchemaVersion, previousLocation, active.Location, true, DateTimeOffset.UtcNow));
        return previousLocation.StartsWith(BundleLocationPrefix, StringComparison.Ordinal)
            ? previousLocation[BundleLocationPrefix.Length..]
            : previousLocation;
    }

    /// <summary>
    ///     Removes bundles that are neither the active one nor the retained previous one, best-effort and only when no
    ///     file of the candidate is in use.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="includePrevious">
    ///     When <see langword="true"/> the previous bundle is a candidate too, so only the active bundle remains.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="SpeechModelStoreException">Thrown when the pointer exists but could not be read (see <see cref="ResolveActive"/>).</exception>
    /// <remarks>
    ///     Candidates are the other folders under <c>bundles/</c> and a legacy <c>current/</c> that is neither active nor
    ///     previous (or, with <paramref name="includePrevious"/>, is not active). Nothing is pruned for a model that is
    ///     not installed, and the active bundle is never a candidate. A bundle that was committed but never activated
    ///     is a candidate like any other once something is active. For each candidate every file is probed with an
    ///     exclusive open (Windows reports any other handle, including a loaded model; Unix reports any other .NET
    ///     handle): one file in use skips the whole candidate, leaving it intact for a later cleanup. The probe is best
    ///     effort, not a guarantee: on Unix an open file does not prevent its deletion (and a program that does not use
    ///     .NET file sharing is not seen), and a reader could open a file between the probe and the delete. That exposure
    ///     is narrow because a candidate is neither the active bundle nor the fallback the resolution would pick, so
    ///     readers never resolve it: only a caller holding a path cached from two or more upgrades ago is affected. A
    ///     candidate that passes has its completeness marker deleted first, then its folder, so a partly deleted folder
    ///     never reads as a complete bundle; deletion errors are swallowed. The pointer is not rewritten when the
    ///     previous bundle goes: a previous location whose bundle is no longer complete is ignored on read. Never throws
    ///     for sharing or I/O errors. The caller must hold the model's writer lock.
    /// </remarks>
    internal void PruneBundles(string modelId, bool includePrevious = false)
    {
        var modelDirectory = GetModelDirectory(modelId);

        // Nothing is "superseded" unless something is active; an inactive committed bundle may still be adopted
        var active = ResolveActive(modelId);
        if (active is null)
        {
            return;
        }

        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { active.Location };
        if (!includePrevious && RetainedPreviousBundles > 0 && active.PreviousLocation is { } previousLocation)
        {
            keep.Add(previousLocation);
        }

        try
        {
            // Every other bundle folder is a candidate, including marker-less garbage from a partly deleted bundle
            var bundlesDirectory = Path.Join(modelDirectory, BundlesDirectoryName);
            if (Directory.Exists(bundlesDirectory))
            {
                foreach (var directory in Directory.EnumerateDirectories(bundlesDirectory)
                             .Where(candidate => !keep.Contains(BundleLocationPrefix + Path.GetFileName(candidate)))
                             .ToList())
                {
                    TryPruneCandidate(directory, Path.Join(directory, BundleManifestFileName));
                }

                TryDeleteEmptyDirectory(bundlesDirectory);
            }

            // The legacy install is just another bundle location, pruned once it is no longer active or previous
            var legacyDirectory = Path.Join(modelDirectory, CurrentDirectoryName);
            if (!keep.Contains(CurrentDirectoryName) && Directory.Exists(legacyDirectory))
            {
                TryPruneCandidate(legacyDirectory, Path.Join(modelDirectory, ManifestFileName));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort: a folder that cannot even be listed is left for a later cleanup
        }
    }

    /// <summary>
    ///     Removes one superseded bundle folder if no file in it is in use, deleting its completeness marker first.
    /// </summary>
    /// <param name="directory">The bundle folder to remove.</param>
    /// <param name="markerPath">The path of the bundle's completeness marker file (it may not exist).</param>
    /// <remarks>Never throws for sharing or I/O errors; a candidate that cannot be fully removed stays for a later cleanup.</remarks>
    private static void TryPruneCandidate(string directory, string markerPath)
    {
        try
        {
            // Probe every file with an exclusive open: any other handle (a loaded model) makes the open fail, and the
            // whole candidate is then skipped rather than half deleted
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                using var probe = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
            }

            // Delete the marker first: from here on the folder can no longer read as a complete bundle
            if (File.Exists(markerPath))
            {
                File.Delete(markerPath);
            }

            Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Skipped: the candidate is in use (or half removed) and a later cleanup retries it
        }
    }

    /// <summary>
    ///     Abandons a failed or canceled install/repair operation by deleting its staging
    ///     directory, without touching any installed bundle or the pointer.
    /// </summary>
    /// <param name="stagingDirectory">The staging directory returned by <see cref="BeginStaging"/> to discard.</param>
    /// <remarks>
    ///     Best-effort: a deletion failure is swallowed and left for <see cref="CleanUpLeftovers(string)"/>
    ///     to retry later, consistent with this store's non-blocking cleanup policy.
    /// </remarks>
    internal static void AbandonStaging(string stagingDirectory) => TryDeleteDirectoryRecursively(stagingDirectory);

    /// <summary>
    ///     Takes the model's cross-process writer lock, waiting up to the store's lock timeout.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="cancellationToken">A token observed while waiting.</param>
    /// <returns>The lease; dispose it to release the lock.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="SpeechModelStoreException">Thrown when another writer keeps the lock for the whole wait, or the lock file cannot be opened.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled while waiting.</exception>
    internal ModelStoreLock AcquireLock(string modelId, CancellationToken cancellationToken) =>
        ModelStoreLock.Acquire(GetLockPath(modelId), DescribeModel(modelId), LockTimeout, cancellationToken);

    /// <summary>
    ///     Takes the model's cross-process writer lock without blocking the calling thread, waiting up to the store's lock timeout.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="cancellationToken">A token observed while waiting.</param>
    /// <returns>A task producing the lease; dispose it to release the lock.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="SpeechModelStoreException">Thrown (through the task) when another writer keeps the lock for the whole wait, or the lock file cannot be opened.</exception>
    /// <exception cref="OperationCanceledException">Thrown (through the task) when <paramref name="cancellationToken"/> is canceled while waiting.</exception>
    internal Task<ModelStoreLock> AcquireLockAsync(string modelId, CancellationToken cancellationToken) =>
        ModelStoreLock.AcquireAsync(GetLockPath(modelId), DescribeModel(modelId), LockTimeout, cancellationToken);

    /// <summary>Gets the absolute path of a model's writer-lock file.</summary>
    /// <param name="modelId">The model identifier.</param>
    private string GetLockPath(string modelId) => Path.Join(GetModelDirectory(modelId), LockFileName);

    /// <summary>Describes a model for lock messages.</summary>
    /// <param name="modelId">The model identifier.</param>
    private static string DescribeModel(string modelId) => $"model '{modelId}'";

    /// <summary>
    ///     Removes a model completely: every installed bundle, the legacy install, the pointer and manifests, any
    ///     superseded <c>current.replaced-*</c> directories, and (best-effort) its <c>.partial/</c> directory.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="SpeechModelStoreException">
    ///     Thrown when a bundle folder cannot be removed, most commonly because another process
    ///     (e.g. an in-use recognizer/synthesizer) still holds an open file handle into it, when an install manifest or
    ///     the pointer cannot be deleted, when the pointer exists but cannot be read (nothing is removed then), or when
    ///     another writer of the model keeps its writer lock for the whole wait.
    /// </exception>
    /// <remarks>
    ///     This is an explicit, user-invoked operation (never called during composition or
    ///     catalog enumeration), so throwing on failure here is consistent with this library's
    ///     "nothing throws at composition" decision - it does not apply to explicit, first-use
    ///     actions like an intentional uninstall. The removal order keeps a failure consistent: the completeness markers
    ///     (each bundle's manifest and the legacy manifest) go first, the superseded locations before the retained
    ///     previous one and the active one last, then the folders, then the pointer. A marker that cannot be deleted
    ///     therefore leaves the active install (and anything that outranks what was removed) intact and resolvable,
    ///     never a surprise older install; once every marker is gone the model reads as not installed even when an
    ///     in-use folder cannot be deleted. Repeating the call finishes the job. It removes the retained previous bundle
    ///     too (so <c>speech-cli download --force</c> frees that disk space), and takes the model's writer lock.
    /// </remarks>
    public void Uninstall(string modelId)
    {
        // A model with no folder has nothing to remove (and no lock file may be created for it)
        if (!Directory.Exists(GetModelDirectory(modelId)))
        {
            return;
        }

        using var lease = AcquireLock(modelId, CancellationToken.None);
        UninstallCore(modelId);
    }

    /// <summary>
    ///     Performs <see cref="Uninstall"/> while the caller holds the model's writer lock.
    /// </summary>
    /// <param name="modelId">The model identifier.</param>
    /// <exception cref="SpeechModelStoreException">Thrown when a marker or bundle folder cannot be removed.</exception>
    private void UninstallCore(string modelId)
    {
        var modelDirectory = GetModelDirectory(modelId);
        var bundlesDirectory = Path.Join(modelDirectory, BundlesDirectoryName);

        // An unreadable pointer stops the uninstall before anything is touched: nothing changes, so a failure never
        // leaves a model that reports "installed" after an uninstall that reported failure
        var pointer = TryReadPointer(modelDirectory);

        // Every install location with its completeness marker, ranked by how readily the resolution rule picks it:
        // the active location last, the retained previous one before it, everything else first
        var locations = new List<(int Rank, string Directory, string Marker)>();
        SpeechModelStoreException? failure = null;
        try
        {
            if (Directory.Exists(bundlesDirectory))
            {
                foreach (var directory in Directory.EnumerateDirectories(bundlesDirectory))
                {
                    var location = BundleLocationPrefix + Path.GetFileName(directory);
                    locations.Add((RankLocation(pointer, location), directory, Path.Join(directory, BundleManifestFileName)));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failure = CreateUninstallFailure(modelId, ex);
        }

        locations.Add((
            RankLocation(pointer, CurrentDirectoryName),
            Path.Join(modelDirectory, CurrentDirectoryName),
            Path.Join(modelDirectory, ManifestFileName)));
        var ordered = locations.OrderBy(location => location.Rank).ToList();

        // Phase 1: remove the completeness markers, the lowest-ranked locations first and the active one last. A
        // recursive directory delete is not atomic (an in-use file stops it partway) and a bundle whose marker is still
        // there reads as complete, so the markers go first. Should one fail, every location still holding its marker
        // outranks what was already removed, so the resolution returns the same install as before, never an older one.
        foreach (var (_, _, marker) in ordered)
        {
            DeleteMarkerFile(marker, modelId, "an install manifest", "The active install was not removed; repeat the uninstall to finish.");
        }

        // Phase 2: remove the folders (the markers are gone, so the model already reads as not installed), the lowest
        // ranked first; keep going after a failure so one in-use bundle does not shield the others
        foreach (var (_, directory, _) in ordered.Where(location => Directory.Exists(location.Directory)))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failure ??= CreateUninstallFailure(modelId, ex);
            }
        }

        // Phase 3: the pointer goes last, so it never vouches for less than what is left on disk
        try
        {
            DeleteMarkerFile(
                Path.Join(modelDirectory, PointerFileName),
                modelId,
                "its active-bundle pointer",
                "The model now reads as not installed; repeat the uninstall to finish removing it.");
        }
        catch (SpeechModelStoreException ex)
        {
            failure ??= ex;
        }

        if (failure is not null)
        {
            throw failure;
        }

        TryDeleteEmptyDirectory(bundlesDirectory);

        // Only superseded current.replaced-* directories are removed here; .tmp/* is left for CleanUpLeftovers
        DeleteReplacedDirectories(modelDirectory);

        // An uninstalled model needs no resumable bytes; remove them best-effort so they do not hold disk space
        DeletePartialDirectory(modelId);
    }

    /// <summary>Ranks an install location for the uninstall order: 2 for the pointer's active one, 1 for its previous one, else 0.</summary>
    /// <param name="pointer">The pointer, or <see langword="null"/> when there is none.</param>
    /// <param name="location">The location (<c>current</c> or <c>bundles/{folder}</c>).</param>
    private static int RankLocation(ActiveBundlePointer? pointer, string location)
    {
        if (string.Equals(pointer?.Active, location, StringComparison.Ordinal))
        {
            return 2;
        }

        return string.Equals(pointer?.Previous, location, StringComparison.Ordinal) ? 1 : 0;
    }

    /// <summary>Builds the exception reported when a bundle folder cannot be removed during an uninstall.</summary>
    /// <param name="modelId">The model identifier.</param>
    /// <param name="inner">The underlying failure.</param>
    private static SpeechModelStoreException CreateUninstallFailure(string modelId, Exception inner) =>
        new(
            $"Failed to uninstall model '{modelId}': an installed directory could not be removed, " +
            "most likely because another process still has an open file handle into it. " +
            "The model now reads as not installed; repeat the uninstall to finish removing it.",
            inner);

    /// <summary>
    ///     Deletes a marker file (an install manifest or the pointer) that vouches for an install.
    /// </summary>
    /// <param name="path">The marker file path.</param>
    /// <param name="modelId">The model identifier, for the error message.</param>
    /// <param name="what">What the marker is, for the error message.</param>
    /// <param name="consequence">What the failure means for the model's state, for the error message.</param>
    /// <exception cref="SpeechModelStoreException">Thrown when the file exists but cannot be deleted.</exception>
    private static void DeleteMarkerFile(string path, string modelId, string what, string consequence)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SpeechModelStoreException(
                $"Failed to uninstall model '{modelId}': {what} could not be removed, " +
                $"most likely because another process still has an open file handle into it. {consequence}",
                ex);
        }
    }

    /// <summary>
    ///     Asynchronously removes a model completely; the awaitable form of <see cref="Uninstall"/> for callers that must
    ///     not block (a UI thread).
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="cancellationToken">
    ///     A token observed before the removal starts. Once it starts the removal runs to completion, so a model is never
    ///     left half-removed by a cancellation.
    /// </param>
    /// <returns>A task that completes when the model is removed (or was not installed).</returns>
    /// <exception cref="ArgumentException">Thrown (synchronously) when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled before the removal starts.</exception>
    /// <exception cref="SpeechModelStoreException">
    ///     Thrown (through the task) when a bundle cannot be removed, most commonly because another process still
    ///     holds an open file handle into it, or when another writer keeps the model's writer lock.
    /// </exception>
    /// <remarks>
    ///     Directory deletion has no asynchronous file-system API, so the work runs on the thread pool
    ///     (<see cref="Task.Run(Action, CancellationToken)"/>) rather than on the caller's thread.
    /// </remarks>
    public Task UninstallAsync(string modelId, CancellationToken cancellationToken = default)
    {
        // Validate eagerly so a bad id fails at the call site like Uninstall
        _ = GetModelDirectory(modelId);
        return Task.Run(() => Uninstall(modelId), cancellationToken);
    }

    /// <summary>
    ///     Best-effort deletes the leftovers of interrupted installs and reclaims superseded bundles for a model.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <remarks>
    ///     Removes abandoned <c>.tmp/*</c> staging directories, 0.3.x <c>current.replaced-*</c> directories, stray
    ///     <c>active-bundle.json.tmp-*</c> files of a crashed pointer flip and every
    ///     bundle that is neither active nor the retained previous one (see <see cref="PruneBundles"/>), skipping any
    ///     that it finds in use (a best-effort probe, see <see cref="PruneBundles"/>). Never throws: a directory that
    ///     cannot be removed (e.g. an open file handle) is left for a
    ///     later call, and when another writer holds the model's lock the whole pass is skipped rather than waited for.
    ///     Safe to call at any time, including when nothing is left to clean up. The <c>.partial/</c> directory (see
    ///     <see cref="GetPartialDirectory"/>) is deliberately kept: the downloader runs this cleanup before every
    ///     attempt, and the interrupted-download bytes it holds are what lets that attempt resume. A bundle that was
    ///     committed but never activated (an install interrupted between its commit and its pointer flip) is removed
    ///     too while another bundle is active; the next install then downloads it again.
    /// </remarks>
    public void CleanUpLeftovers(string modelId) => CleanUpLeftovers(modelId, includePrevious: false);

    /// <summary>
    ///     Best-effort deletes the leftovers of interrupted installs and reclaims superseded bundles for a model, and
    ///     optionally the retained previous bundle as well.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="includePrevious">
    ///     <see langword="true"/> to also remove the previous bundle (the rollback target; a legacy 0.3.x <c>current/</c>
    ///     counts as one), leaving only the active bundle; <see langword="false"/> to keep it as
    ///     <see cref="CleanUpLeftovers(string)"/> does.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <remarks>
    ///     Behaves exactly like <see cref="CleanUpLeftovers(string)"/> except for the previous bundle. The active bundle is
    ///     never removed, a bundle found in use is skipped (best effort, see <see cref="PruneBundles"/>), and nothing is removed for a model that is not
    ///     installed. Never throws.
    /// </remarks>
    public void CleanUpLeftovers(string modelId, bool includePrevious)
    {
        var modelDirectory = GetModelDirectory(modelId);
        if (!Directory.Exists(modelDirectory))
        {
            return;
        }

        try
        {
            // Only the lock holder may delete staging directories (they may be a live installer's), and cleanup never waits
            using var lease = ModelStoreLock.TryAcquire(GetLockPath(modelId), DescribeModel(modelId));
            if (lease is not null)
            {
                CleanUpLeftoversCore(modelId, includePrevious);
            }
        }
        catch (SpeechModelStoreException)
        {
            // Best-effort: a lock file that cannot be opened (or a pointer that stays unreadable) skips this cleanup pass
        }
    }

    /// <summary>
    ///     Performs <see cref="CleanUpLeftovers(string, bool)"/> while the caller holds the model's writer lock.
    /// </summary>
    /// <param name="modelId">The model identifier.</param>
    /// <param name="includePrevious">Whether the previous bundle is removed too.</param>
    /// <exception cref="SpeechModelStoreException">Thrown when the pointer exists but stays unreadable.</exception>
    /// <remarks>Never throws for sharing or I/O errors.</remarks>
    internal void CleanUpLeftoversCore(string modelId, bool includePrevious = false)
    {
        SweepStaging(modelId);

        // Make the pointer name the bundle resolution fell back to (if it fell back) before deciding what to prune
        RepairPointer(modelId);
        PruneBundles(modelId, includePrevious);
    }

    /// <summary>
    ///     Deletes every abandoned staging directory, 0.3.x <c>current.replaced-*</c> directory and stray pointer
    ///     temporary file of a model.
    /// </summary>
    /// <param name="modelId">The model identifier.</param>
    /// <remarks>
    ///     Safe only for the writer-lock holder: it is the only writer, so every <c>.tmp/*</c> directory and every
    ///     <c>active-bundle.json.tmp-*</c> file is abandoned. Never throws for sharing or I/O errors.
    /// </remarks>
    internal void SweepStaging(string modelId)
    {
        var modelDirectory = GetModelDirectory(modelId);
        if (!Directory.Exists(modelDirectory))
        {
            return;
        }

        SweepPointerTemporaries(modelDirectory);
        try
        {
            DeleteReplacedDirectories(modelDirectory);
            var stagingRoot = Path.Join(modelDirectory, StagingRootName);
            if (Directory.Exists(stagingRoot))
            {
                foreach (var directory in Directory.EnumerateDirectories(stagingRoot))
                {
                    TryDeleteDirectoryRecursively(directory);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort: a directory that cannot even be listed is left for a future call to retry
        }
    }

    /// <summary>
    ///     Asynchronously and best-effort cleans up a model's leftovers; the awaitable form of <see cref="CleanUpLeftovers(string)"/>.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="cancellationToken">A token observed before the cleanup starts.</param>
    /// <returns>A task that completes when the cleanup pass has finished.</returns>
    /// <exception cref="ArgumentException">Thrown (synchronously) when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled before the cleanup starts.</exception>
    /// <remarks>Runs on the thread pool because directory deletion has no asynchronous file-system API.</remarks>
    public Task CleanUpLeftoversAsync(string modelId, CancellationToken cancellationToken = default) =>
        CleanUpLeftoversAsync(modelId, includePrevious: false, cancellationToken);

    /// <summary>
    ///     Asynchronously and best-effort cleans up a model's leftovers and optionally its previous bundle; the awaitable
    ///     form of <see cref="CleanUpLeftovers(string, bool)"/>.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <param name="includePrevious">Whether the previous bundle is removed too.</param>
    /// <param name="cancellationToken">A token observed before the cleanup starts.</param>
    /// <returns>A task that completes when the cleanup pass has finished.</returns>
    /// <exception cref="ArgumentException">Thrown (synchronously) when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled before the cleanup starts.</exception>
    /// <remarks>Runs on the thread pool because directory deletion has no asynchronous file-system API.</remarks>
    public Task CleanUpLeftoversAsync(string modelId, bool includePrevious, CancellationToken cancellationToken = default)
    {
        _ = GetModelDirectory(modelId);
        return Task.Run(() => CleanUpLeftovers(modelId, includePrevious), cancellationToken);
    }

    /// <summary>Best-effort deletes the 0.3.x <c>current.replaced-*</c> directories of a model.</summary>
    /// <param name="modelDirectory">The model's directory.</param>
    private static void DeleteReplacedDirectories(string modelDirectory)
    {
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(modelDirectory, ReplacedDirectoryPrefix + "*"))
            {
                TryDeleteDirectoryRecursively(directory);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort: superseded directories that cannot be listed are left for a later cleanup
        }
    }

    /// <summary>
    ///     Reads and parses a model's legacy (0.3.x) install manifest, if present and well-formed.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <returns>
    ///     The parsed manifest, or <see langword="null"/> when the manifest file does not exist,
    ///     cannot be read, or is not valid JSON - all of which are treated identically by
    ///     <see cref="IsInstalled"/> as "not installed" rather than as an error.
    /// </returns>
    internal InstallManifest? TryReadManifest(string modelId) =>
        TryReadLegacyManifest(GetModelDirectory(modelId));

    /// <summary>
    ///     Reads the legacy install manifest of a model directory.
    /// </summary>
    /// <param name="modelDirectory">The model's directory.</param>
    /// <returns>The manifest, or <see langword="null"/> when absent, unreadable or malformed.</returns>
    private static InstallManifest? TryReadLegacyManifest(string modelDirectory)
    {
        var manifestPath = Path.Join(modelDirectory, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            return null;
        }

        try
        {
            var manifest = JsonSerializer.Deserialize<InstallManifest>(File.ReadAllText(manifestPath));

            // A "{}" (or otherwise field-less) manifest deserializes to default values; a genuine
            // manifest always records a real install timestamp, so treat defaults as malformed
            return manifest is not null && manifest.InstalledAtUtc != default ? manifest : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Reads the manifest of a bundle folder, which doubles as its completeness marker.
    /// </summary>
    /// <param name="bundleDirectory">The bundle folder.</param>
    /// <returns>
    ///     The manifest, or <see langword="null"/> when absent, unreadable, malformed (see <see cref="IsValidBundleManifest"/>)
    ///     or lacking an install time.
    /// </returns>
    private static BundleManifest? TryReadBundleManifest(string bundleDirectory)
    {
        try
        {
            var path = Path.Join(bundleDirectory, BundleManifestFileName);
            if (!File.Exists(path))
            {
                return null;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var manifest = JsonSerializer.Deserialize<BundleManifest>(stream, JsonOptions);

            // A genuine manifest always records a real install timestamp, so treat defaults as malformed
            return manifest is not null && manifest.InstalledAtUtc != default && IsValidBundleManifest(manifest)
                ? manifest
                : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Determines whether a deserialized bundle manifest is well-formed enough to vouch that its bundle is complete.
    /// </summary>
    /// <param name="manifest">The deserialized manifest.</param>
    /// <returns>
    ///     <see langword="true"/> when the schema version is the current one, the bundle-name and file arrays are present
    ///     with no null entry, every file has a distinct relative path confined to the bundle folder and a 64-digit
    ///     hexadecimal SHA-256, every recorded bundle name has its zip among the files, and the total size is not negative.
    /// </returns>
    private static bool IsValidBundleManifest(BundleManifest manifest)
    {
        if (manifest.SchemaVersion != CurrentSchemaVersion
            || manifest.Bundles is null
            || manifest.Files is null
            || manifest.TotalSizeBytes < 0)
        {
            return false;
        }

        // Every file entry is a safe, confined relative path with a well-formed pin
        var paths = new List<string>();
        foreach (var file in manifest.Files)
        {
            if (file?.RelativePath is not { } relativePath
                || !IsConfinedRelativePath(relativePath)
                || file.Sha256 is not { Length: 64 } checksum
                || !checksum.All(char.IsAsciiHexDigit))
            {
                return false;
            }

            paths.Add(relativePath);
        }

        if (SpeechModelBundle.FindPathCollision(paths) is not null)
        {
            return false;
        }

        // Bundle identity: each recorded bundle name must be a real name whose zip is one of the pinned files
        return manifest.Bundles.All(name => !string.IsNullOrWhiteSpace(name) && paths.Contains(name + ".zip", StringComparer.Ordinal));
    }

    /// <summary>
    ///     Determines whether a recorded install path is a <c>/</c>-separated relative path that cannot leave the bundle folder.
    /// </summary>
    /// <param name="path">The recorded path.</param>
    /// <returns><see langword="true"/> for a non-empty path of plain segments (no root, no <c>.</c> or <c>..</c>, no separators of the other kind).</returns>
    private static bool IsConfinedRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains('\\'))
        {
            return false;
        }

        return path.Split('/').All(segment =>
            !string.IsNullOrWhiteSpace(segment)
            && segment is not ("." or "..")
            && segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    }

    /// <summary>
    ///     Resolves a model's active bundle: the pointer's complete bundle, else (pointer absent, unusable or naming a
    ///     missing or incomplete bundle) the complete previous bundle, the complete legacy install, the newest complete
    ///     bundle, else none.
    /// </summary>
    /// <param name="modelId">The model identifier. Must not be null, empty, or an invalid directory name.</param>
    /// <returns>The active bundle, or <see langword="null"/> when the model is not installed.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="modelId"/> is null, empty, or not a valid directory name.</exception>
    /// <exception cref="SpeechModelStoreException">Thrown when the pointer exists but could not be read after the bounded retry.</exception>
    /// <remarks>
    ///     The single resolution rule behind every public query. Never throws for storage state other than a present
    ///     but unreadable pointer (a present pointer is never mistaken for an absent one) and writes nothing, so
    ///     it is safe for every reader and leaves a legacy install untouched.
    /// </remarks>
    internal ActiveBundle? ResolveActive(string modelId)
    {
        var modelDirectory = GetModelDirectory(modelId);

        // A valid pointer naming a complete bundle wins; the previous bundle counts only while it is complete too
        var pointer = TryReadPointer(modelDirectory);
        if (pointer?.Active is { } activeLocation && TryResolveLocation(modelDirectory, activeLocation) is { } active)
        {
            var previous = pointer.Previous is { } previousLocation && TryResolveLocation(modelDirectory, previousLocation) is not null
                ? previousLocation
                : null;
            return active with { PreviousLocation = previous, Pinned = pointer.Pinned };
        }

        // The pointer is absent, unusable or names a missing or incomplete bundle (after a power loss the pointer can be
        // persisted while a bundle folder rename is not). Never report the model missing while a complete bundle
        // exists: first the pointer's own previous bundle, then a 0.3.x install in current/ (resolved in place without
        // touching it), then the newest complete bundle. A fallback bundle is never pinned: a pin names one bundle.
        if (pointer?.Previous is { } fallbackPrevious
            && TryResolveLocation(modelDirectory, fallbackPrevious) is { } previousBundle)
        {
            return previousBundle with { NeedsRepair = true };
        }

        if (TryResolveLocation(modelDirectory, CurrentDirectoryName) is { } legacy)
        {
            // With no usable pointer a legacy install is simply resolved in place (nothing to repair, nothing written)
            return legacy with { NeedsRepair = pointer is not null };
        }

        return TryFindNewestBundle(modelDirectory) is { } newest ? newest with { NeedsRepair = true } : null;
    }

    /// <summary>
    ///     Finds the newest complete bundle under <c>bundles/</c>: the last resort of the active-bundle resolution.
    /// </summary>
    /// <param name="modelDirectory">The model's directory.</param>
    /// <returns>
    ///     The complete bundle with the latest manifest install time (the lowest folder name, ordinally, among equal
    ///     times), or <see langword="null"/> when no bundle is complete or the folder cannot be listed.
    /// </returns>
    private static ActiveBundle? TryFindNewestBundle(string modelDirectory)
    {
        try
        {
            var bundlesDirectory = Path.Join(modelDirectory, BundlesDirectoryName);
            if (!Directory.Exists(bundlesDirectory))
            {
                return null;
            }

            ActiveBundle? newest = null;
            foreach (var directory in Directory.EnumerateDirectories(bundlesDirectory))
            {
                var location = BundleLocationPrefix + Path.GetFileName(directory);
                if (!IsValidLocation(location) || TryResolveLocation(modelDirectory, location) is not { Manifest: { } manifest } candidate)
                {
                    continue;
                }

                var comparison = newest is null ? 1 : manifest.InstalledAtUtc.CompareTo(newest.Manifest!.InstalledAtUtc);
                if (comparison > 0
                    || (comparison == 0 && string.CompareOrdinal(location, newest!.Location) < 0))
                {
                    newest = candidate;
                }
            }

            return newest;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort: a folder that cannot be listed has no resolvable bundle
            return null;
        }
    }

    /// <summary>
    ///     Rewrites the pointer so it names the bundle the active-bundle resolution fell back to, when it does not already.
    /// </summary>
    /// <param name="modelId">The model identifier.</param>
    /// <remarks>
    ///     Best-effort and only for the writer-lock holder; the readers never repair. The repaired pointer is not pinned
    ///     and records no previous bundle (the pointer's own active bundle is gone). A failure to write it is swallowed:
    ///     resolution keeps falling back to the same bundle, which retention keeps.
    /// </remarks>
    internal void RepairPointer(string modelId)
    {
        if (ResolveActive(modelId) is not { NeedsRepair: true } active)
        {
            return;
        }

        try
        {
            WritePointer(
                GetModelDirectory(modelId),
                new ActiveBundlePointer(CurrentSchemaVersion, active.Location, null, false, DateTimeOffset.UtcNow));
        }
        catch (SpeechModelStoreException)
        {
            // Best-effort: the next write, clean or download path tries again
        }
    }

    /// <summary>
    ///     Resolves one pointer location to a bundle if (and only if) that bundle is complete.
    /// </summary>
    /// <param name="modelDirectory">The model's directory.</param>
    /// <param name="location"><c>current</c> or <c>bundles/{folder}</c>; assumed already validated.</param>
    /// <returns>The bundle, or <see langword="null"/> when its folder is missing or its completeness marker is absent or invalid.</returns>
    private static ActiveBundle? TryResolveLocation(string modelDirectory, string location)
    {
        if (!IsValidLocation(location))
        {
            return null;
        }

        // The legacy install is complete when its manifest is valid; a bundle is complete when its own manifest is
        if (location == CurrentDirectoryName)
        {
            var legacyDirectory = Path.Join(modelDirectory, CurrentDirectoryName);
            return Directory.Exists(legacyDirectory) && TryReadLegacyManifest(modelDirectory) is not null
                ? new ActiveBundle(location, legacyDirectory, null)
                : null;
        }

        var bundleDirectory = Path.Join(modelDirectory, BundlesDirectoryName, location[BundleLocationPrefix.Length..]);
        if (!Directory.Exists(bundleDirectory))
        {
            return null;
        }

        return TryReadBundleManifest(bundleDirectory) is { } manifest
            ? new ActiveBundle(location, bundleDirectory, manifest)
            : null;
    }

    /// <summary>
    ///     Determines whether a pointer location is exactly <c>current</c> or <c>bundles/{single safe segment}</c>, so a
    ///     tampered pointer can never escape the model folder.
    /// </summary>
    /// <param name="location">The location text read from a pointer, possibly null.</param>
    /// <returns><see langword="true"/> for a well-formed location.</returns>
    private static bool IsValidLocation(string? location)
    {
        if (location is null)
        {
            return false;
        }

        if (location == CurrentDirectoryName)
        {
            return true;
        }

        // The segment must be one plain name: no separators of either kind, no relative segments, no invalid characters
        if (!location.StartsWith(BundleLocationPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var segment = location[BundleLocationPrefix.Length..];
        return !string.IsNullOrWhiteSpace(segment)
               && segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
               && segment.IndexOfAny(['/', '\\']) < 0
               && segment is not ("." or "..");
    }

    /// <summary>
    ///     Reads and validates the pointer file of a model directory.
    /// </summary>
    /// <param name="modelDirectory">The model's directory.</param>
    /// <returns>
    ///     The pointer, or <see langword="null"/> when it is absent, malformed, of another schema version, or
    ///     names an invalid active location. An invalid previous location is dropped rather than rejecting the pointer.
    /// </returns>
    /// <exception cref="SpeechModelStoreException">
    ///     Thrown when the pointer file is present but could not be read after every retry (for example another program
    ///     keeps it locked): a present pointer is never mistaken for an absent one, which would silently resolve an
    ///     older bundle.
    /// </exception>
    /// <remarks>
    ///     Opens the file with full sharing (including delete) and retries a transient I/O, sharing or access error with a
    ///     bounded back-off (about 500 ms in total by default), so a reader rides out a writer replacing the pointer at
    ///     that very moment; it never takes the writer lock. A file that is not found is looked at once more after the
    ///     first wait (an atomic replace can show a momentary gap) and is then genuinely absent; a model folder that does
    ///     not exist at all is absent at once. Malformed content is not retried: it is simply no pointer.
    /// </remarks>
    private ActiveBundlePointer? TryReadPointer(string modelDirectory)
    {
        var path = Path.Join(modelDirectory, PointerFileName);
        var absenceSeen = false;
        Exception? lastFailure = null;
        for (var attempt = 0; attempt <= _pointerReadDelays.Count; attempt++)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var pointer = JsonSerializer.Deserialize<ActiveBundlePointer>(stream, JsonOptions);
                if (pointer is null || pointer.SchemaVersion != CurrentSchemaVersion || !IsValidLocation(pointer.Active))
                {
                    return null;
                }

                return IsValidLocation(pointer.Previous) ? pointer : pointer with { Previous = null };
            }
            catch (JsonException)
            {
                // Malformed: there is no usable pointer
                return null;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                // A model with no folder, or a pointer already confirmed absent by a second look, has no pointer
                if (absenceSeen || !Directory.Exists(modelDirectory))
                {
                    return null;
                }

                absenceSeen = true;
                lastFailure = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A directory occupying the pointer path is not a pointer (and never becomes readable), so it is absent
                if (Directory.Exists(path))
                {
                    return null;
                }

                // Possibly a writer replacing the pointer at this very moment, or a scanner holding it: look again
                lastFailure = ex;
            }

            if (attempt < _pointerReadDelays.Count)
            {
                _pointerReadSleep(_pointerReadDelays[attempt]);
            }
        }

        // Absent after the retries: no pointer. Otherwise the file is there but unreadable, which must not read as absent
        return lastFailure is null
            ? null
            : throw new SpeechModelStoreException(
                $"The active-bundle pointer '{path}' exists but could not be read; it is probably locked by another program. Try again shortly.",
                lastFailure);
    }

    /// <summary>
    ///     Atomically replaces the pointer file: write a temporary file, flush it to disk, then rename it over the pointer.
    /// </summary>
    /// <param name="modelDirectory">The model's directory.</param>
    /// <param name="pointer">The new pointer content.</param>
    /// <exception cref="SpeechModelStoreException">Thrown when the pointer could not be replaced; the old pointer is then intact.</exception>
    /// <remarks>
    ///     <c>File.Move(..., overwrite: true)</c> replaces the target in one step on every platform (a rename on Unix,
    ///     <c>MoveFileEx(REPLACE_EXISTING)</c> on Windows) so a concurrent reader sees the old file or the new one. A
    ///     writer can briefly collide with a reader's open handle on Windows, so the rename is retried a bounded number
    ///     of times. The temporary file is removed when the replacement finally fails. Before writing, stray temporary
    ///     files of an earlier crashed flip are swept: callers hold the writer lock, so any such file is stale.
    /// </remarks>
    private static void WritePointer(string modelDirectory, ActiveBundlePointer pointer)
    {
        var path = Path.Join(modelDirectory, PointerFileName);
        SweepPointerTemporaries(modelDirectory);
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, pointer, JsonOptions);

                // Force the bytes to disk before the rename, so a crash cannot leave a renamed but empty pointer
                stream.Flush(flushToDisk: true);
            }

            RetryTransient(() => File.Move(temporary, path, overwrite: true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteFile(temporary);
            throw new SpeechModelStoreException(
                $"Failed to switch the active bundle: the pointer file '{path}' could not be replaced.",
                ex);
        }
    }

    /// <summary>
    ///     Best-effort deletes the stray <c>active-bundle.json.tmp-*</c> files a crashed pointer flip left behind.
    /// </summary>
    /// <param name="modelDirectory">The model's directory.</param>
    /// <remarks>
    ///     Safe only for the writer-lock holder: the lock holder is the only writer of pointer temporary files, so
    ///     under the lock every one of them is stale (a crash between writing it and renaming it). Never throws.
    /// </remarks>
    private static void SweepPointerTemporaries(string modelDirectory)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(modelDirectory, PointerTemporaryPattern))
            {
                TryDeleteFile(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort: litter that cannot be listed is left for a later sweep
        }
    }

    /// <summary>
    ///     Runs an action, retrying it a bounded number of times with a short back-off when it fails with a transient
    ///     sharing or access error.
    /// </summary>
    /// <param name="action">The file-system action.</param>
    /// <exception cref="IOException">Thrown (as the last failure) when every attempt failed.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown (as the last failure) when every attempt failed.</exception>
    private static void RetryTransient(Action action)
    {
        for (var attempt = 1; attempt < TransientRetryAttempts; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(Math.Min(2 * attempt, 50));
            }
        }

        // The last attempt is made outside the loop so its failure propagates to the caller
        action();
    }

    /// <summary>
    ///     Validates that a model identifier is non-empty and safe to use as a single directory
    ///     name segment.
    /// </summary>
    /// <param name="modelId">The model identifier to validate.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="modelId"/> is null, empty, whitespace-only, contains a
    ///     character invalid in a file name (which would otherwise let a model id escape its own
    ///     directory or collide with the store's reserved directory/file names), or is exactly
    ///     <c>"."</c> or <c>".."</c> (a relative-path segment that <see cref="Path.Join(string,string)"/>
    ///     and <see cref="Uri"/> construction would both silently normalize into traversing out
    ///     of this model's own directory/mirror subtree, bypassing every other character check).
    /// </exception>
    private static void ValidateModelId(string modelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);

        if (modelId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException($"Model id '{modelId}' is not a valid directory name.", nameof(modelId));
        }

        // Neither "." nor ".." contains an invalid file name character, so the check above alone
        // never rejects them - yet both are reserved relative-path segments that Path.Join (for
        // the on-disk model directory) and Uri construction (for a resolved mirror request URI)
        // both normalize away, letting a model id escape its own directory/mirror subtree
        // entirely rather than naming a literal "." or ".." subdirectory within it.
        if (modelId is "." or "..")
        {
            throw new ArgumentException(
                $"Model id '{modelId}' must not be a relative-path segment ('.' or '..').",
                nameof(modelId));
        }
    }

    /// <summary>
    ///     Validates that a value is a single, safe file-name segment (used for the operation id, bundle folder and variant).
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The parameter name reported in the exception.</param>
    /// <exception cref="ArgumentException">Thrown when the value is null, blank, contains an invalid file-name character, or is "." or "..".</exception>
    private static void ValidatePathSegment(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("The value must not be null, empty, or whitespace.", paramName);
        }

        if (value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || value.IndexOfAny(['/', '\\']) >= 0 || value is "." or "..")
        {
            throw new ArgumentException($"'{value}' is not a valid single directory-name segment.", paramName);
        }
    }

    /// <summary>
    ///     Deletes a directory only when it is empty, swallowing any failure so cleanup never blocks or throws.
    /// </summary>
    /// <param name="path">The directory to delete, if it exists and is empty.</param>
    private static void TryDeleteEmptyDirectory(string path)
    {
        try
        {
            // A non-recursive delete fails (and is ignored) when another operation still has a staging directory in it
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
            {
                Directory.Delete(path, recursive: false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort: a concurrent operation may be using it; leave it for a later cleanup.
        }
    }

    /// <summary>
    ///     Deletes a file, swallowing any failure.
    /// </summary>
    /// <param name="path">The file to delete, if it exists.</param>
    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort: a stray temporary file is harmless and never read as installed content.
        }
    }

    /// <summary>
    ///     Deletes a directory tree, swallowing any failure so cleanup never blocks or throws.
    /// </summary>
    /// <param name="path">The directory to delete, if it exists.</param>
    /// <remarks>
    ///     A failure here is almost always an open file handle held by another process (most
    ///     commonly seen on Windows); the directory is simply left for a later cleanup attempt
    ///     rather than treated as an error, per this store's non-blocking cleanup policy.
    /// </remarks>
    private static void TryDeleteDirectoryRecursively(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort: leave the directory for a future CleanUpLeftovers call to retry.
        }
    }

    /// <summary>
    ///     The legacy (0.3.x) sidecar recorded beside <c>current/</c> after a successful install, which vouches that the
    ///     legacy install is complete without re-hashing gigabytes of content on every query. Only ever read.
    /// </summary>
    /// <param name="TotalSizeBytes">The total installed size in bytes, for cheap reporting.</param>
    /// <param name="InstalledAtUtc">The UTC timestamp at which the install/repair completed.</param>
    internal sealed record InstallManifest(long TotalSizeBytes, DateTimeOffset InstalledAtUtc);

    /// <summary>
    ///     The pointer file <c>active-bundle.json</c>: which bundle is active, which is the rollback target, and whether
    ///     the active bundle is pinned against automatic upgrade.
    /// </summary>
    /// <param name="SchemaVersion">The pointer schema version (<c>1</c>).</param>
    /// <param name="Active">The active bundle's location: <c>current</c> or <c>bundles/{folder}</c>.</param>
    /// <param name="Previous">The previous bundle's location, or <see langword="null"/> when there is none.</param>
    /// <param name="Pinned"><see langword="true"/> to keep the active bundle (no automatic upgrade).</param>
    /// <param name="UpdatedAtUtc">The UTC time the pointer was written, for diagnostics.</param>
    internal sealed record ActiveBundlePointer(
        int SchemaVersion,
        string? Active,
        string? Previous,
        bool Pinned,
        DateTimeOffset UpdatedAtUtc);

    /// <summary>
    ///     A bundle folder's <c>.bundle-manifest.json</c>: its completeness marker and the pins it was installed from.
    /// </summary>
    /// <param name="SchemaVersion">The manifest schema version (<c>1</c>).</param>
    /// <param name="Bundles">The names of the bundle zips the folder was installed from, ordered ordinally.</param>
    /// <param name="Files">The descriptor's per-file pins, ordered by path.</param>
    /// <param name="TotalSizeBytes">The total installed size in bytes, for cheap reporting.</param>
    /// <param name="InstalledAtUtc">The UTC timestamp at which the bundle was installed.</param>
    internal sealed record BundleManifest(
        int SchemaVersion,
        IReadOnlyList<string>? Bundles,
        IReadOnlyList<BundleFile?>? Files,
        long TotalSizeBytes,
        DateTimeOffset InstalledAtUtc);

    /// <summary>
    ///     One pin recorded in a bundle manifest: where a descriptor file installs and the checksum it was pinned to.
    /// </summary>
    /// <param name="RelativePath">The file's install path, normalized to <c>/</c>-separated segments.</param>
    /// <param name="Sha256">The file's pinned SHA-256 checksum, lower-case hexadecimal.</param>
    internal sealed record BundleFile(
        [property: JsonPropertyName("path")] string RelativePath,
        [property: JsonPropertyName("sha256")] string Sha256);

    /// <summary>
    ///     A resolved active bundle.
    /// </summary>
    /// <param name="Location">The pointer location that names it: <c>current</c> or <c>bundles/{folder}</c>.</param>
    /// <param name="Directory">The absolute path of the bundle's directory.</param>
    /// <param name="Manifest">The bundle manifest, or <see langword="null"/> for a legacy install (which has none).</param>
    /// <param name="PreviousLocation">The location of the complete previous bundle, or <see langword="null"/>.</param>
    /// <param name="Pinned">Whether the pointer pins this bundle against automatic upgrade.</param>
    /// <param name="NeedsRepair">
    ///     <see langword="true"/> when the pointer does not name this bundle (the resolution fell back to it because the
    ///     pointer's own active bundle is missing or incomplete) and the writer should rewrite the pointer.
    /// </param>
    internal sealed record ActiveBundle(
        string Location,
        string Directory,
        BundleManifest? Manifest,
        string? PreviousLocation = null,
        bool Pinned = false,
        bool NeedsRepair = false);

    /// <summary>
    ///     How a bundle folder of a model compares with a download descriptor (see <see cref="InspectBundle"/>).
    /// </summary>
    internal enum BundleSlotState
    {
        /// <summary>No folder of that name exists.</summary>
        Absent,

        /// <summary>A folder exists without a valid completeness marker (a partly removed bundle).</summary>
        Incomplete,

        /// <summary>A complete bundle exists and was installed from exactly the descriptor's pins.</summary>
        MatchesPins,

        /// <summary>A complete bundle of that name exists but was installed from different pins.</summary>
        DiffersFromPins,
    }
}
