using System.Security.Cryptography;
using DemaConsulting.Speech.ModelManagementSubsystem;

namespace DemaConsulting.Speech.ModelBundler;

/// <summary>Where a vendor file's bytes were found.</summary>
internal enum VendorFileOrigin
{
    /// <summary>An installed copy in the per-user model store (<c>--source-store</c>).</summary>
    SourceStore,

    /// <summary>The tool's SHA-keyed download cache.</summary>
    Cache,

    /// <summary>A fresh HTTPS download of the file's original upstream URL (then cached).</summary>
    Download,

    /// <summary>A file derived from a verified upstream file by a pinned transformation.</summary>
    Derived,
}

/// <summary>Where a derived vendor file comes from: the verified upstream file and the transformation applied to it.</summary>
/// <param name="Upstream">The upstream file as declared by the model package: its original URL and SHA-256 pin.</param>
/// <param name="UpstreamSize">The verified upstream copy's length in bytes.</param>
/// <param name="Transform">The id of the transformation.</param>
/// <param name="Description">The statement of what the transformation changes.</param>
internal sealed record DerivedFrom(SpeechModelDownloadFile Upstream, long UpstreamSize, string Transform, string Description);

/// <summary>A vendor file whose local copy has been verified against its compiled SHA-256 pin.</summary>
/// <param name="File">The compiled declaration: original URL, pin and install path.</param>
/// <param name="EntryName">The <c>/</c>-separated install path, which is also the zip entry name.</param>
/// <param name="LocalPath">The verified local copy.</param>
/// <param name="Size">The verified copy's length in bytes.</param>
/// <param name="Origin">Where the copy was found.</param>
/// <param name="DerivedFrom">The upstream file and transformation of a derived file; <see langword="null"/> for an unmodified copy.</param>
internal sealed record ResolvedVendorFile(
    SpeechModelDownloadFile File,
    string EntryName,
    string LocalPath,
    long Size,
    VendorFileOrigin Origin,
    DerivedFrom? DerivedFrom = null);

/// <summary>
///     Thrown when a vendor file cannot be obtained from any source (not installed, not cached and not downloadable),
///     which <c>build --skip-unavailable</c> turns into a skipped bundle.
/// </summary>
/// <remarks>
///     A copy that exists but fails its pin is never "unavailable": it is an <see cref="InvalidDataException"/>, which
///     always fails the build, because it means some source holds altered bytes.
/// </remarks>
public sealed class VendorFileUnavailableException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="VendorFileUnavailableException"/> class.</summary>
    public VendorFileUnavailableException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="VendorFileUnavailableException"/> class.</summary>
    /// <param name="message">The reason the file is unavailable.</param>
    public VendorFileUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="VendorFileUnavailableException"/> class.</summary>
    /// <param name="message">The reason the file is unavailable.</param>
    /// <param name="innerException">The download failure that made the file unavailable.</param>
    public VendorFileUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
///     Finds a local copy of each vendor file and proves it equals the compiled SHA-256 pin before the bundle uses it.
/// </summary>
/// <remarks>
///     <para>
///     Sources are tried in a fixed order: (1) with a source store, the installed copy in the model's active bundle
///     (the bundle folder named by the store's pointer, or the legacy <c>{store}/{modelId}/current/</c> of an older
///     install) for each of the bundle's model ids in turn (each id must be one safe
///     directory name and each candidate must resolve beneath the store root, or the resolution fails before any
///     probe); (2) the SHA-keyed cache file
///     <c>{cache}/{sha256}</c>; (3) an HTTPS download of the file's original upstream URL into the cache. The first
///     copy found is hashed in full; a copy that fails its pin is an error and never falls through to the next source,
///     because altered bytes in any source must be investigated, not silently bypassed.
///     </para>
///     <para>
///     A download is written to <c>{cache}/{sha256}.download</c>, hashed as it arrives, and renamed to the cache name
///     only after it matches its pin, so the cache never holds an unverified file. The source store is only read.
///     Not thread-safe for concurrent resolution of the same file.
///     </para>
///     <para>
///     A derived file (see <see cref="ResolveDerivedAsync"/>) is never read from a source: its upstream file is resolved
///     in the order above, transformed into <c>{cache}/derived/</c> and hashed against the derived pin, so a rebuild
///     always re-derives the bytes it ships.
///     </para>
/// </remarks>
internal sealed class VendorFileSource
{
    /// <summary>The copy buffer size for downloads.</summary>
    private const int BufferSize = 1024 * 1024;

    /// <summary>The per-user model store root to search first, or <see langword="null"/> for none.</summary>
    private readonly string? _sourceStoreRoot;

    /// <summary>The SHA-keyed cache directory (created on first download).</summary>
    private readonly string _cacheDirectory;

    /// <summary>The HTTP client used for downloads; owned by the caller.</summary>
    private readonly HttpClient _httpClient;

    /// <summary>
    ///     Initializes a new instance of the <see cref="VendorFileSource"/> class.
    /// </summary>
    /// <param name="sourceStoreRoot">The model store root to search first, or <see langword="null"/> to skip it.</param>
    /// <param name="cacheDirectory">The SHA-keyed cache directory. Must not be empty.</param>
    /// <param name="httpClient">The client used to download a file missing from the store and cache. Not disposed.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="cacheDirectory"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> is <see langword="null"/>.</exception>
    public VendorFileSource(string? sourceStoreRoot, string cacheDirectory, HttpClient httpClient)
    {
        ArgumentException.ThrowIfNullOrEmpty(cacheDirectory);
        ArgumentNullException.ThrowIfNull(httpClient);
        _sourceStoreRoot = string.IsNullOrEmpty(sourceStoreRoot) ? null : sourceStoreRoot;
        _cacheDirectory = cacheDirectory;
        _httpClient = httpClient;
    }

    /// <summary>
    ///     Normalizes a declared install path to the <c>/</c>-separated form used as the zip entry name and in
    ///     <c>model.json</c>.
    /// </summary>
    /// <param name="file">The declared vendor file.</param>
    /// <returns>The install path with each separator replaced by <c>/</c> and empty segments removed.</returns>
    public static string GetEntryName(SpeechModelDownloadFile file) =>
        string.Join('/', file.RelativeInstallPath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    ///     Finds a verified local copy of one vendor file.
    /// </summary>
    /// <param name="file">The compiled declaration of the file (original URL, pin, install path).</param>
    /// <param name="modelIds">The catalog model ids whose installed copies may hold the file, in search order.</param>
    /// <param name="cancellationToken">A token that aborts hashing or downloading.</param>
    /// <returns>The verified copy.</returns>
    /// <exception cref="InvalidDataException">Thrown when a copy is found but its SHA-256 differs from the pin.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown, with a source store, when a model id is not a single safe directory name or a store path would
    ///     resolve outside the store root.
    /// </exception>
    /// <exception cref="VendorFileUnavailableException">
    ///     Thrown when no source holds the file and the download fails (network, HTTP status or timeout).
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<ResolvedVendorFile> ResolveAsync(
        SpeechModelDownloadFile file,
        IReadOnlyList<string> modelIds,
        CancellationToken cancellationToken) =>
        ResolveUnmodifiedAsync(file, modelIds, ignoredSha256: null, cancellationToken);

    /// <summary>
    ///     Derives a vendor file: finds and verifies its upstream file, applies the pinned transformation to a scratch
    ///     copy and proves the result equals the derived file's compiled pin.
    /// </summary>
    /// <remarks>
    ///     The upstream file is found like any vendor file (see <see cref="ResolveAsync"/>) and must equal
    ///     <paramref name="upstream"/>'s pin. An installed copy that already equals the derived pin (an installed copy
    ///     of the derived bundle) is skipped, never an error, so the file is always re-derived from the upstream bytes.
    ///     The derived bytes are written to <c>{cache}/derived/{sha256}.partial</c> and renamed to
    ///     <c>{cache}/derived/{sha256}</c> only after they match the pin.
    /// </remarks>
    /// <param name="derived">The compiled declaration of the derived file (its install path and derived pin).</param>
    /// <param name="upstream">The compiled declaration of the upstream file (original URL and upstream pin).</param>
    /// <param name="derivation">The transformation to apply and its description.</param>
    /// <param name="modelIds">The catalog model ids whose installed copies may hold the upstream file, in search order.</param>
    /// <param name="cancellationToken">A token that aborts hashing or downloading.</param>
    /// <returns>The derived file, verified against its pin, with its provenance.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the upstream copy differs from its pin, the upstream file is not the graph the transformation
    ///     expects, or the derived bytes differ from the derived pin (the message names the actual SHA-256).
    /// </exception>
    /// <exception cref="VendorFileUnavailableException">Thrown when no source holds the upstream file and the download fails.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<ResolvedVendorFile> ResolveDerivedAsync(
        SpeechModelDownloadFile derived,
        SpeechModelDownloadFile upstream,
        BundleDerivation derivation,
        IReadOnlyList<string> modelIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(derived);
        ArgumentNullException.ThrowIfNull(upstream);
        ArgumentNullException.ThrowIfNull(derivation);
        ArgumentNullException.ThrowIfNull(modelIds);
        var pin = derived.Sha256Checksum.ToLowerInvariant();
        var source = await ResolveUnmodifiedAsync(upstream, modelIds, pin, cancellationToken).ConfigureAwait(false);

        // Derive into a scratch name, and let only bytes that equal the derived pin take the final name
        var directory = Path.Combine(_cacheDirectory, "derived");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, pin);
        var partial = path + ".partial";
        try
        {
            VendorFileTransforms.Apply(derivation.Transform, source.LocalPath, partial, upstream.Sha256Checksum.ToLowerInvariant());
            var actual = await BundleBuilder.HashFileAsync(partial, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(actual, pin, StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"The file '{GetEntryName(derived)}' derived from '{source.LocalPath}' by '{derivation.Transform}' has SHA-256 {actual}, but the compiled pin is {pin}.");
            }

            File.Move(partial, path, overwrite: true);
        }
        finally
        {
            File.Delete(partial);
        }

        return new ResolvedVendorFile(
            derived,
            GetEntryName(derived),
            path,
            new FileInfo(path).Length,
            VendorFileOrigin.Derived,
            new DerivedFrom(upstream, source.Size, derivation.Transform, derivation.Description));
    }

    /// <summary>Finds a verified local copy of one unmodified vendor file (the shared source order).</summary>
    /// <param name="file">The compiled declaration of the file.</param>
    /// <param name="modelIds">The catalog model ids whose installed copies may hold the file, in search order.</param>
    /// <param name="ignoredSha256">
    ///     The lowercase SHA-256 of an installed copy to skip (the derived file's pin), or <see langword="null"/> to skip none.
    /// </param>
    /// <param name="cancellationToken">A token that aborts hashing or downloading.</param>
    /// <returns>The verified copy.</returns>
    private async Task<ResolvedVendorFile> ResolveUnmodifiedAsync(
        SpeechModelDownloadFile file,
        IReadOnlyList<string> modelIds,
        string? ignoredSha256,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(modelIds);
        var entryName = GetEntryName(file);
        var pin = file.Sha256Checksum.ToLowerInvariant();

        // 1. The installed copy of any model that uses the bundle; every candidate is confined to the store first. A model
        // whose pointer cannot be read is an unavailable source, not a failure: the cache and upstream come next
        if (_sourceStoreRoot is not null)
        {
            var candidates = modelIds.Select(modelId => GetStoreCandidate(modelId, entryName)).ToList();
            foreach (var installed in candidates.OfType<string>().Where(File.Exists))
            {
                var resolved = await VerifyAsync(file, entryName, installed, VendorFileOrigin.SourceStore, ignoredSha256, cancellationToken).ConfigureAwait(false);
                if (resolved is not null)
                {
                    return resolved;
                }
            }
        }

        // 2. The SHA-keyed cache
        var cached = Path.Combine(_cacheDirectory, pin);
        if (File.Exists(cached))
        {
            return (await VerifyAsync(file, entryName, cached, VendorFileOrigin.Cache, null, cancellationToken).ConfigureAwait(false))!;
        }

        // 3. The original upstream URL, verified before it enters the cache
        await DownloadAsync(file, pin, cached, cancellationToken).ConfigureAwait(false);
        return new ResolvedVendorFile(file, entryName, cached, new FileInfo(cached).Length, VendorFileOrigin.Download);
    }

    /// <summary>
    ///     Builds the source-store path of a vendor file for one model id, confined to the store root.
    /// </summary>
    /// <param name="modelId">The catalog model id, which must be one safe directory name.</param>
    /// <param name="entryName">The normalized install path.</param>
    /// <returns>
    ///     The full path of the file inside the model's active bundle (a bundle folder or the legacy <c>current/</c>),
    ///     beneath the store root; or <see langword="null"/> when the model's active-bundle pointer cannot be read (locked
    ///     by another program), so the model's installed copy is unavailable.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="modelId"/> is not a single safe directory name or the path resolves outside the
    ///     store root.
    /// </exception>
    private string? GetStoreCandidate(string modelId, string entryName)
    {
        // A model id is one directory name: never empty, '.', '..', rooted, or holding a separator or invalid character
        if (string.IsNullOrWhiteSpace(modelId)
            || modelId is "." or ".."
            || BundleDefinitions.IsRootedOnAnyPlatform(modelId)
            || modelId.IndexOfAny(['/', '\\', ':']) >= 0
            || modelId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException($"The model id '{modelId}' is not a single safe directory name.", nameof(modelId));
        }

        // Canonicalize and require the candidate (including the install path) to stay beneath the store root. The
        // installed copy is the model's active bundle: the store resolves it through the pointer (a side-by-side bundle
        // folder) or, for a 0.3.x install, the legacy current/ folder, and only ever reads.
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_sourceStoreRoot!)) + Path.DirectorySeparatorChar;
        string activeDirectory;
        try
        {
            activeDirectory = new SpeechModelStore(new SpeechModelStoreOptions { RootPathOverride = _sourceStoreRoot })
                .GetCurrentDirectory(modelId);
        }
        catch (SpeechModelStoreException)
        {
            // A pointer that stays unreadable (locked by another program) makes this installed copy unavailable, like a
            // model that is not installed: the cache and the upstream source still apply
            return null;
        }

        var candidate = Path.GetFullPath(Path.Combine([activeDirectory, .. entryName.Split('/')]));
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!candidate.StartsWith(root, comparison))
        {
            throw new ArgumentException(
                $"The source-store path of '{entryName}' for model '{modelId}' resolves outside the store root '{_sourceStoreRoot}'.",
                nameof(entryName));
        }

        return candidate;
    }

    /// <summary>Hashes an existing copy and accepts it only when it equals the pin.</summary>
    /// <param name="file">The compiled declaration.</param>
    /// <param name="entryName">The normalized install path.</param>
    /// <param name="path">The copy to verify.</param>
    /// <param name="origin">Where the copy was found.</param>
    /// <param name="ignoredSha256">The lowercase SHA-256 of a copy to skip, or <see langword="null"/> to skip none.</param>
    /// <param name="cancellationToken">A token that aborts hashing.</param>
    /// <returns>The verified copy, or <see langword="null"/> when the copy equals <paramref name="ignoredSha256"/>.</returns>
    /// <exception cref="InvalidDataException">Thrown when the copy's SHA-256 differs from the pin (and is not the ignored one).</exception>
    private static async Task<ResolvedVendorFile?> VerifyAsync(
        SpeechModelDownloadFile file,
        string entryName,
        string path,
        VendorFileOrigin origin,
        string? ignoredSha256,
        CancellationToken cancellationToken)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
            if (ignoredSha256 is not null && string.Equals(actual, ignoredSha256, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (!string.Equals(actual, file.Sha256Checksum, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"The {origin} copy '{path}' of '{entryName}' has SHA-256 {actual}, but the compiled pin is {file.Sha256Checksum.ToLowerInvariant()}.");
            }

            return new ResolvedVendorFile(file, entryName, path, stream.Length, origin);
        }
    }

    /// <summary>Downloads the original URL into the cache, keeping it only when it equals the pin.</summary>
    /// <param name="file">The compiled declaration.</param>
    /// <param name="pin">The lowercase pin.</param>
    /// <param name="cached">The final cache path.</param>
    /// <param name="cancellationToken">A token that aborts the download.</param>
    /// <returns>A task that completes when the verified file is in the cache.</returns>
    /// <exception cref="InvalidDataException">Thrown when the downloaded bytes differ from the pin.</exception>
    /// <exception cref="VendorFileUnavailableException">Thrown when the download fails.</exception>
    private async Task DownloadAsync(SpeechModelDownloadFile file, string pin, string cached, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_cacheDirectory);
        var partial = cached + ".download";
        string actual;
        try
        {
            // Stream the body to a temporary name, hashing it as it arrives
            using var response = await _httpClient
                .GetAsync(file.Uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (body.ConfigureAwait(false))
            {
                var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
                await using (output.ConfigureAwait(false))
                {
                    var buffer = new byte[BufferSize];
                    int read;
                    while ((read = await body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        sha.AppendData(buffer, 0, read);
                        await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    }
                }
            }

            actual = Convert.ToHexStringLower(sha.GetHashAndReset());
        }
        catch (Exception ex) when (ex is HttpRequestException or HttpIOException)
        {
            File.Delete(partial);
            throw new VendorFileUnavailableException($"Downloading '{file.Uri}' failed: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient reports its own timeout as a cancellation the caller did not request
            File.Delete(partial);
            throw new VendorFileUnavailableException($"Downloading '{file.Uri}' timed out.", ex);
        }

        // Only bytes that equal the pin ever take the cache name
        if (!string.Equals(actual, pin, StringComparison.Ordinal))
        {
            File.Delete(partial);
            throw new InvalidDataException($"The download of '{file.Uri}' has SHA-256 {actual}, but the compiled pin is {pin}.");
        }

        File.Move(partial, cached, overwrite: true);
    }
}
