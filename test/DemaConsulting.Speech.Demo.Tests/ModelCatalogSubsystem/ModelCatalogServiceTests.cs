using System.Linq;
using System.Security.Cryptography;
using DemaConsulting.Speech.Demo.ModelCatalogSubsystem;
using DemaConsulting.Speech.ModelManagementSubsystem;
using DemaConsulting.Speech.Onnx.Kokoro;
using DemaConsulting.Speech.Onnx.NemotronStt;
using DemaConsulting.Speech.Onnx.Piper;

namespace DemaConsulting.Speech.Demo.Tests.ModelCatalogSubsystem;

/// <summary>
///     Unit tests for <see cref="ModelCatalogService"/>.
/// </summary>
public class ModelCatalogServiceTests
{
    /// <summary>
    ///     Builds catalog options rooted inside this test run's own output directory, so no test
    ///     ever reads or writes a developer's real installed-model store.
    /// </summary>
    /// <returns>Options whose store root is a fresh directory under the test output folder.</returns>
    private static SpeechModelStoreOptions IsolatedOptions() => new()
    {
        RootPathOverride = Path.Join(
            AppContext.BaseDirectory, "ModelCatalogServiceTests", Guid.NewGuid().ToString("N"))
    };

    /// <summary>
    ///     Builds a catalog/library composition rooted in an isolated store, standing in for the
    ///     demo composition root's factory.
    /// </summary>
    /// <param name="root">The store root to use.</param>
    /// <param name="options">The downloader options (mirror) for this composition.</param>
    /// <returns>The composed pair.</returns>
    private static ModelCatalogComposition Compose(string root, SpeechModelDownloaderOptions? options)
    {
        var catalog = new SpeechModelCatalog(new SpeechModelStoreOptions { RootPathOverride = root }, options, diagnostics: null);
        return new ModelCatalogComposition(catalog, new ReferenceVoiceLibrary(catalog.Store, options));
    }

    /// <summary>
    ///     Proves that the composition constructor rejects missing arguments.
    /// </summary>
    [Fact]
    public void ModelCatalogService_Constructor_NullComposition_ThrowsArgumentNullException()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        var composition = Compose(root, null);

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new ModelCatalogService(null!, null, o => Compose(root, o)));
        Assert.Throws<ArgumentNullException>(() => new ModelCatalogService(composition, null, null!));
        composition.Catalog.Dispose();
        composition.VoiceLibrary.Dispose();
    }

    /// <summary>
    ///     Proves that a service built without a voice library reports no packs and no user voices folder.
    /// </summary>
    [Fact]
    public void ModelCatalogService_ReferenceVoices_NoLibrary_ReportsNoPacks()
    {
        // Arrange
        using var catalog = new SpeechModelCatalog(IsolatedOptions());
        var service = new ModelCatalogService(catalog);

        // Act & Assert
        Assert.Empty(service.ReferenceVoicePacks);
        Assert.Null(service.UserVoicesDirectory);
    }

    /// <summary>
    ///     Proves that a service built without a voice library refuses a pack state request.
    /// </summary>
    [Fact]
    public void ModelCatalogService_ReferenceVoices_NoLibrary_RefusesPackStateRequest()
    {
        // Arrange
        using var catalog = new SpeechModelCatalog(IsolatedOptions());
        var service = new ModelCatalogService(catalog);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => service.GetReferenceVoicePackState("voice-zero-1.0"));
    }

    /// <summary>
    ///     Proves that a service built without a voice library refuses an emotion-variant request.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_ReferenceVoices_NoLibrary_RefusesEmotionsRequest()
    {
        // Arrange
        using var catalog = new SpeechModelCatalog(IsolatedOptions());
        var service = new ModelCatalogService(catalog);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ReferenceVoicePackHasEmotionsAsync("voice-zero-1.0", TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that a service built without a voice library refuses a pack uninstall request.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_ReferenceVoices_NoLibrary_RefusesUninstallRequest()
    {
        // Arrange
        using var catalog = new SpeechModelCatalog(IsolatedOptions());
        var service = new ModelCatalogService(catalog);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UninstallReferenceVoicePackAsync("voice-zero-1.0", TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that a composed service lists the built-in pack as not installed.
    /// </summary>
    [Fact]
    public void ModelCatalogService_ReferenceVoices_Composed_ListsPack()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        using var service = new ModelCatalogService(Compose(root, null), null, o => Compose(root, o));

        // Act & Assert
        var pack = Assert.Single(service.ReferenceVoicePacks);
        Assert.Equal("voice-zero-1.0", pack.Id);
        Assert.Equal(SpeechModelState.NotDownloaded, service.GetReferenceVoicePackState(pack.Id));
    }

    /// <summary>
    ///     Proves that a composed service answers the emotion-variants question through its voice library: a pack
    ///     that is not installed has none.
    /// </summary>
    /// <returns>A task that completes when the test finishes.</returns>
    [Fact]
    public async Task ModelCatalogService_ReferenceVoices_Composed_NotInstalledPackHasNoEmotions()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        using var service = new ModelCatalogService(Compose(root, null), null, o => Compose(root, o));

        // Act
        var hasEmotions = await service.ReferenceVoicePackHasEmotionsAsync("voice-zero-1.0", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(hasEmotions);
    }

    /// <summary>
    ///     Proves that a composed service reports a user voices folder inside the catalog's store root.
    /// </summary>
    [Fact]
    public void ModelCatalogService_ReferenceVoices_Composed_ReportsUserVoicesDirectory()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        using var service = new ModelCatalogService(Compose(root, null), null, o => Compose(root, o));

        // Act
        var directory = service.UserVoicesDirectory;

        // Assert
        Assert.StartsWith(root, directory, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Proves that uninstalling a pack rebuilds the catalog and raises
    ///     <see cref="IModelCatalogService.ReferenceVoicesChanged"/> exactly once.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_UninstallReferenceVoicePack_RebuildsCatalogAndRaisesEvent()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        var builds = 0;
        var initial = Compose(root, null);
        using var service = new ModelCatalogService(
            initial,
            null,
            o =>
            {
                builds++;
                return Compose(root, o);
            });
        var raised = 0;
        service.ReferenceVoicesChanged += (_, _) => raised++;

        // Act
        await service.UninstallReferenceVoicePackAsync("voice-zero-1.0", TestContext.Current.CancellationToken);

        // Assert: one rebuild, one notification, the replaced library is disposed, and the service still works afterwards
        Assert.Equal(1, builds);
        Assert.Equal(1, raised);
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => initial.VoiceLibrary.InstallPackAsync("voice-zero-1.0", false, null, TestContext.Current.CancellationToken));
        Assert.Equal(SpeechModelState.NotDownloaded, service.GetReferenceVoicePackState("voice-zero-1.0"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UninstallReferenceVoicePackAsync("missing-pack", TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that applying a mirror to a composed service rebuilds the pair with the new
    ///     options and raises <see cref="IModelCatalogService.ReferenceVoicesChanged"/>.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_ApplyMirror_Composed_RebuildsPairAndRaisesEvent()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        SpeechModelDownloaderOptions? lastOptions = null;
        var initial = Compose(root, null);
        using var service = new ModelCatalogService(
            initial,
            null,
            o =>
            {
                lastOptions = o;
                return Compose(root, o);
            });
        var raised = 0;
        service.ReferenceVoicesChanged += (_, _) => raised++;
        var mirror = new DownloadMirror(new Uri("https://mirror.example.test/"));

        // Act
        service.ApplyMirror(mirror);

        // Assert: the pair was rebuilt with the new options and the replaced library was disposed
        Assert.Equal(1, raised);
        Assert.Same(mirror, lastOptions!.Mirror);
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => initial.VoiceLibrary.InstallPackAsync("voice-zero-1.0", false, null, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that a pack install that does not succeed (here an unreachable loopback mirror)
    ///     reports the failure and still rebuilds the catalog and raises the changed event, since an upgrade may
    ///     have changed (or restored) the pack's installed state.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_InstallReferenceVoicePackAsync_Failure_StillRebuildsAndRaises()
    {
        // Arrange: a loopback mirror with nothing listening, so the download fails quickly
        var root = IsolatedOptions().RootPathOverride!;
        var builds = 0;
        var mirrorOptions = new SpeechModelDownloaderOptions
        {
            Mirror = new DownloadMirror(new Uri("http://127.0.0.1:1/")),
        };
        using var service = new ModelCatalogService(
            Compose(root, mirrorOptions),
            mirrorOptions,
            o =>
            {
                builds++;
                return Compose(root, o);
            });
        var raised = 0;
        service.ReferenceVoicesChanged += (_, _) => raised++;

        // Act
        var result = await service.InstallReferenceVoicePackAsync(
            "voice-zero-1.0", true, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEqual(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.Equal(1, builds);
        Assert.Equal(1, raised);
    }

    /// <summary>
    ///     Proves that a canceled pack install (which throws) still rebuilds the catalog and raises the changed event.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_InstallReferenceVoicePackAsync_Canceled_StillRebuildsAndRaises()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        var builds = 0;
        using var service = new ModelCatalogService(
            Compose(root, null),
            null,
            o =>
            {
                builds++;
                return Compose(root, o);
            });
        var raised = 0;
        service.ReferenceVoicesChanged += (_, _) => raised++;
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.InstallReferenceVoicePackAsync("voice-zero-1.0", true, null, cts.Token));

        // Assert
        Assert.Equal(1, builds);
        Assert.Equal(1, raised);
    }

    /// <summary>
    ///     Proves that when a canceled pack install is followed by a failing catalog rebuild, the cancellation (the
    ///     install's own exception) propagates rather than the rebuild's failure.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_InstallReferenceVoicePackAsync_RebuildFailsAfterCancel_RethrowsCancellation()
    {
        // Arrange: a factory that cannot rebuild
        var root = IsolatedOptions().RootPathOverride!;
        using var service = new ModelCatalogService(
            Compose(root, null),
            null,
            _ => throw new InvalidOperationException("cannot rebuild"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act & Assert: the install's own exception wins
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.InstallReferenceVoicePackAsync("voice-zero-1.0", true, null, cts.Token));
    }

    /// <summary>
    ///     Builds a composed service whose voice library installs a tiny synthetic pack through an in-memory
    ///     download client, so a successful install can be exercised without any network access.
    /// </summary>
    /// <param name="root">The store root to use.</param>
    /// <param name="onBuild">Invoked by every rebuild after the initial composition.</param>
    /// <param name="rebuildFails">Whether rebuilds after the initial composition throw.</param>
    /// <param name="packId">Receives the synthetic pack's id.</param>
    /// <returns>The service under test.</returns>
    private static ModelCatalogService SyntheticPackService(string root, Action onBuild, bool rebuildFails, out string packId)
    {
        var zip = SyntheticPackZip();
        var pack = SyntheticPack(zip);
        packId = pack.Id;
        var client = new InMemoryZipClient(zip);
        ModelCatalogComposition Build(SpeechModelDownloaderOptions? options)
        {
            var catalog = new SpeechModelCatalog(new SpeechModelStoreOptions { RootPathOverride = root }, options, diagnostics: null);
            return new ModelCatalogComposition(
                catalog,
                new ReferenceVoiceLibrary(catalog.Store, options, diagnostics: null, client, [pack]));
        }

        return new ModelCatalogService(
            Build(null),
            null,
            options =>
            {
                onBuild();
                return rebuildFails ? throw new InvalidOperationException("cannot rebuild") : Build(options);
            });
    }

    /// <summary>Builds the bytes of a tiny, well-formed voice pack archive.</summary>
    /// <returns>The zip bytes.</returns>
    private static byte[] SyntheticPackZip()
    {
        using var stream = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in new[] { ("voice-zero/LICENSE.md", "license"), ("voice-zero/voices/alana_jordan.flac", "flac") })
            {
                using var entryStream = archive.CreateEntry(name).Open();
                var bytes = System.Text.Encoding.UTF8.GetBytes(text);
                entryStream.Write(bytes, 0, bytes.Length);
            }
        }

        return stream.ToArray();
    }

    /// <summary>Builds a pack descriptor whose checksum matches <paramref name="zip"/>.</summary>
    /// <param name="zip">The archive bytes.</param>
    /// <returns>The descriptor.</returns>
    private static ReferenceVoicePack SyntheticPack(byte[] zip) => new(
        "voice-zero-1.0",
        "Test pack",
        new Uri("https://example.invalid/voice-zero-1.0.zip"),
        Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant(),
        zip.Length,
        "voice-zero-1.0.zip",
        "voice-zero",
        "CC0 1.0 Universal",
        new Uri("https://creativecommons.org/publicdomain/zero/1.0/"),
        "Test attribution",
        new Uri("https://example.invalid/project"));

    /// <summary>Fake client that serves one fixed in-memory archive.</summary>
    /// <param name="payload">The archive bytes.</param>
    private sealed class InMemoryZipClient(byte[] payload) : IModelDownloadClient
    {
        /// <inheritdoc/>
        public async Task DownloadAsync(
            Uri sourceUri,
            Stream destination,
            IProgress<SpeechModelDownloadProgress>? progress,
            CancellationToken cancellationToken) =>
            await destination.WriteAsync(payload, cancellationToken);
    }

    /// <summary>
    ///     Proves that a successful pack install rebuilds the catalog and voice library, raises
    ///     <see cref="IModelCatalogService.ReferenceVoicesChanged"/>, and then reports the pack as installed
    ///     (with the emotions query delegated to the new library).
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_InstallReferenceVoicePackAsync_Success_RebuildsAndRaises()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        var builds = 0;
        using var service = SyntheticPackService(root, () => builds++, rebuildFails: false, out var packId);
        var raised = 0;
        service.ReferenceVoicesChanged += (_, _) => raised++;

        // Act
        var result = await service.InstallReferenceVoicePackAsync(packId, false, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.Equal(1, builds);
        Assert.Equal(1, raised);
        Assert.Equal(SpeechModelState.Downloaded, service.GetReferenceVoicePackState(packId));
        Assert.False(await service.ReferenceVoicePackHasEmotionsAsync(packId, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that when a pack install succeeds but the catalog rebuild that follows fails, the rebuild's
    ///     failure propagates to the caller.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_InstallReferenceVoicePackAsync_SuccessThenRebuildFails_Propagates()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        using var service = SyntheticPackService(root, () => { }, rebuildFails: true, out var packId);

        // Act & Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.InstallReferenceVoicePackAsync(packId, false, null, TestContext.Current.CancellationToken));
        Assert.Equal("cannot rebuild", exception.Message);
    }

    /// <summary>
    ///     Proves that an uninstall that throws neither rebuilds the catalog nor raises the changed event.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_UninstallReferenceVoicePackAsync_Fails_DoesNotRebuildOrRaise()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        var builds = 0;
        using var service = new ModelCatalogService(Compose(root, null), null, o =>
        {
            builds++;
            return Compose(root, o);
        });
        var raised = 0;
        service.ReferenceVoicesChanged += (_, _) => raised++;

        // Act
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.UninstallReferenceVoicePackAsync("missing-pack", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(0, builds);
        Assert.Equal(0, raised);
    }

    /// <summary>
    ///     Proves that a composition factory that fails during a mirror change leaves the previous catalog and
    ///     voice library published and still usable (not disposed).
    /// </summary>
    [Fact]
    public void ModelCatalogService_ApplyMirror_Composed_FactoryFails_KeepsPreviousPair()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        var initial = Compose(root, null);
        using var service = new ModelCatalogService(initial, null, _ => throw new InvalidOperationException("cannot rebuild"));
        var raised = 0;
        service.ReferenceVoicesChanged += (_, _) => raised++;

        // Act
        Assert.Throws<InvalidOperationException>(() => service.ApplyMirror(new DownloadMirror(new Uri("https://mirror.example.test/"))));

        // Assert: nothing was announced, and the previous pair still works
        Assert.Equal(0, raised);
        Assert.Equal(SpeechModelState.NotDownloaded, service.GetReferenceVoicePackState("voice-zero-1.0"));
        Assert.Equal(SpeechModelState.NotDownloaded, initial.VoiceLibrary.GetPackState("voice-zero-1.0"));
    }

    /// <summary>
    ///     Proves that disposing a composed service disposes both its current catalog and its voice library.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_Dispose_Composed_DisposesCatalogAndVoiceLibrary()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        var initial = Compose(root, null);
        var service = new ModelCatalogService(initial, null, o => Compose(root, o));

        // Act
        service.Dispose();

        // Assert
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => initial.VoiceLibrary.InstallPackAsync("voice-zero-1.0", false, null, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Regression test: when disposing the catalog throws, the shared voice library is still disposed and the
    ///     catalog's exception propagates; a second dispose then does nothing.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_Dispose_CatalogDisposalThrows_StillDisposesVoiceLibrary()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        var initial = Compose(root, null);
        var service = new ModelCatalogService(initial, null, o => Compose(root, o))
        {
            CatalogDisposer = _ => throw new InvalidOperationException("catalog disposal failed")
        };

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => service.Dispose());
        service.Dispose();

        // Assert
        Assert.Equal("catalog disposal failed", exception.Message);
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => initial.VoiceLibrary.InstallPackAsync("voice-zero-1.0", false, null, TestContext.Current.CancellationToken));
        initial.Catalog.Dispose();
    }

    /// <summary>
    ///     Proves that disposing a composed service twice is harmless.
    /// </summary>
    [Fact]
    public void ModelCatalogService_Dispose_CalledTwice_DoesNotThrow()
    {
        // Arrange
        var root = IsolatedOptions().RootPathOverride!;
        var service = new ModelCatalogService(Compose(root, null), null, o => Compose(root, o));
        service.Dispose();

        // Act
        var exception = Record.Exception(service.Dispose);

        // Assert
        Assert.Null(exception);
    }
    /// <summary>
    ///     Proves that a composition must have both a catalog and a voice library.
    /// </summary>
    [Fact]
    public void ModelCatalogComposition_Constructor_NullMember_ThrowsArgumentNullException()
    {
        // Arrange
        using var catalog = new SpeechModelCatalog(IsolatedOptions());
        using var library = new ReferenceVoiceLibrary(catalog.Store);

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new ModelCatalogComposition(null!, library));
        Assert.Throws<ArgumentNullException>(() => new ModelCatalogComposition(catalog, null!));
    }

    /// <summary>
    ///     Proves that uninstalling a pack while its install is in flight waits for the install (nothing is rebuilt or
    ///     announced while it runs) and then removes the pack, rebuilding and announcing once more.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_UninstallReferenceVoicePackAsync_InstallInFlight_WaitsThenUninstalls()
    {
        // Arrange: a loopback "mirror" that accepts the connection but never answers, holding the install open
        var root = IsolatedOptions().RootPathOverride!;
        var builds = 0;
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        var mirrorOptions = new SpeechModelDownloaderOptions
        {
            Mirror = new DownloadMirror(new Uri($"http://127.0.0.1:{port}/")),
        };
        using var service = new ModelCatalogService(
            Compose(root, mirrorOptions),
            mirrorOptions,
            o =>
            {
                Interlocked.Increment(ref builds);
                return Compose(root, o);
            });
        var raised = 0;
        service.ReferenceVoicesChanged += (_, _) => Interlocked.Increment(ref raised);
        using var cts = new CancellationTokenSource();
        var install = service.InstallReferenceVoicePackAsync("voice-zero-1.0", true, null, cts.Token);
        using var connection = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);

        // Act
        var uninstall = service.UninstallReferenceVoicePackAsync("voice-zero-1.0", TestContext.Current.CancellationToken);

        // Assert: the uninstall is waiting, and nothing was rebuilt or announced while the install is still running
        Assert.False(uninstall.IsCompleted);
        Assert.Equal(0, Volatile.Read(ref builds));
        Assert.Equal(0, Volatile.Read(ref raised));

        // Cleanup: end the install; the waiting uninstall then runs and completes
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => install);
        await uninstall;
        Assert.Equal(2, Volatile.Read(ref builds));
        Assert.Equal(2, Volatile.Read(ref raised));
    }

    /// <summary>
    ///     Proves that the adapter rejects a missing catalog rather than deferring the failure to
    ///     the first enumeration.
    /// </summary>
    [Fact]
    public void ModelCatalogService_Constructor_NullCatalog_ThrowsArgumentNullException()
    {
        // Act & Assert: composing without a catalog is a programming error surfaced immediately
        Assert.Throws<ArgumentNullException>(() => new ModelCatalogService(null!));
    }

    /// <summary>
    ///     Proves that the factory-taking constructor rejects a missing factory, just as it
    ///     rejects a missing catalog.
    /// </summary>
    [Fact]
    public void ModelCatalogService_Constructor_NullCatalogFactory_ThrowsArgumentNullException()
    {
        // Arrange
        using var catalog = new SpeechModelCatalog(IsolatedOptions());

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new ModelCatalogService(catalog, null!));
    }

    /// <summary>
    ///     Proves that a service constructed without a catalog factory refuses to change its
    ///     mirror, rather than silently doing nothing.
    /// </summary>
    [Fact]
    public void ModelCatalogService_ApplyMirror_NoFactory_ThrowsInvalidOperationException()
    {
        // Arrange
        using var catalog = new SpeechModelCatalog(IsolatedOptions());
        var service = new ModelCatalogService(catalog);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => service.ApplyMirror(null));
    }

    /// <summary>
    ///     Proves that a service constructed with a catalog factory rebuilds its catalog through
    ///     that factory when a mirror is applied, so subsequent calls observe the new catalog's
    ///     known models.
    /// </summary>
    [Fact]
    public void ModelCatalogService_ApplyMirror_WithFactory_RebuildsCatalogThroughFactory()
    {
        // Arrange: the factory returns a catalog with a different known-model count each time it
        // is invoked, so a successful rebuild is observable through Enumerate() alone
        var store = new SpeechModelStore(IsolatedOptions());
        var callCount = 0;
        var requestedOptions = new List<SpeechModelDownloaderOptions?>();
        SpeechModelCatalog Factory(SpeechModelDownloaderOptions? options)
        {
            callCount++;
            requestedOptions.Add(options);
            var models = callCount == 1
                ? []
                : new List<ISpeechModel> { new FakeModel("model-after-apply") };
            return new SpeechModelCatalog(models, store, null, null, null);
        }

        var initialCatalog = Factory(null);
        var service = new ModelCatalogService(initialCatalog, Factory);
        Assert.Empty(service.Enumerate());
        var mirror = new DownloadMirror(new Uri("https://mirror.example.test/"));

        // Act: apply a mirror, then clear it
        service.ApplyMirror(mirror);
        service.ApplyMirror(null);

        // Assert: the factory received the requested mirror, then no mirror, and the service forwards to the rebuilt catalog
        Assert.Equal(3, callCount);
        Assert.Same(mirror, requestedOptions[1]!.Mirror);
        Assert.Null(requestedOptions[2]);
        Assert.Single(service.Enumerate());
        Assert.Equal("model-after-apply", service.Enumerate()[0].Id);
    }

    /// <summary>
    ///     Proves that applying a mirror disposes the catalog it replaces, rather than leaking it
    ///     for the lifetime of the application.
    /// </summary>
    /// <remarks>
    ///     Uses the same successful-download-first technique as
    ///     <see cref="ModelCatalogService_Dispose_WithFactory_DisposesCurrentCatalog"/>: a
    ///     per-model-id lock already exists on the replaced catalog's downloader before
    ///     <see cref="ModelCatalogService.ApplyMirror"/> runs, so a genuinely disposed replaced
    ///     catalog surfaces <see cref="ObjectDisposedException"/> from a later download attempt
    ///     against it directly.
    /// </remarks>
    [Fact]
    public async Task ModelCatalogService_ApplyMirror_WithFactory_DisposesReplacedCatalog()
    {
        // Arrange
        var payload = "genuine model bytes"u8.ToArray();
        var model = new DownloadableFakeModel("replaced-catalog-probe-model", SpeechModelRole.Synthesis, payload);
        var store = new SpeechModelStore(IsolatedOptions());
        var initialCatalog = new SpeechModelCatalog([model], store, new SucceedingModelDownloadClient(payload));
        var service = new ModelCatalogService(
            initialCatalog, _ => new SpeechModelCatalog([model], store, new SucceedingModelDownloadClient(payload)));

        // One successful download so the model id's per-model-id lock already exists
        var firstResult = await initialCatalog.DownloadAsync(model.Id, null, CancellationToken.None);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, firstResult.Outcome);

        // Act
        service.ApplyMirror(null);

        // Assert: the replaced catalog is genuinely disposed, not merely detached
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => initialCatalog.DownloadAsync(model.Id, null, CancellationToken.None));
    }

    /// <summary>
    ///     Proves that disposing a factory-constructed service disposes its current catalog, so
    ///     the composition root does not need to separately track every catalog ever built.
    /// </summary>
    /// <remarks>
    ///     A successful download first, so the per-model-id lock this model's id resolves to
    ///     already exists in the catalog's downloader before disposal - the same lock is reused
    ///     on the next <see cref="SpeechModelCatalog.DownloadAsync(string,IProgress{SpeechModelDownloadProgress}?,CancellationToken)"/>
    ///     call rather than one created fresh. Disposing therefore leaves a genuinely disposed
    ///     lock in place, and a later call to download the same model id surfaces the documented
    ///     <see cref="ObjectDisposedException"/>.
    /// </remarks>
    [Fact]
    public async Task ModelCatalogService_Dispose_WithFactory_DisposesCurrentCatalog()
    {
        // Arrange
        var payload = "genuine model bytes"u8.ToArray();
        var model = new DownloadableFakeModel("disposal-probe-model", SpeechModelRole.Synthesis, payload);
        var store = new SpeechModelStore(IsolatedOptions());
        var catalog = new SpeechModelCatalog([model], store, new SucceedingModelDownloadClient(payload));
        var service = new ModelCatalogService(
            catalog, _ => new SpeechModelCatalog([model], store, new SucceedingModelDownloadClient(payload)));

        // One successful download so the model id's per-model-id lock already exists
        var firstResult = await catalog.DownloadAsync(model.Id, null, CancellationToken.None);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, firstResult.Outcome);

        // Act
        service.Dispose();

        // Assert: the now-disposed, reused per-model-id lock surfaces the documented
        // ObjectDisposedException rather than silently succeeding against a disposed catalog
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => catalog.DownloadAsync(model.Id, null, CancellationToken.None));
    }

    /// <summary>
    ///     Proves that disposing a service constructed with the single-catalog constructor does
    ///     not dispose the catalog, preserving the pre-existing "shared catalog outlives any one
    ///     adapter" contract for callers that never apply a mirror.
    /// </summary>
    [Fact]
    public void ModelCatalogService_Dispose_WithoutFactory_DoesNotDisposeCatalog()
    {
        // Arrange
        using var catalog = new SpeechModelCatalog(IsolatedOptions());
        var service = new ModelCatalogService(catalog);

        // Act
        service.Dispose();

        // Assert: the catalog is still usable
        Assert.Empty(catalog.Enumerate());
    }

    /// <summary>
    ///     Minimal <see cref="ISpeechModel"/> stand-in used only to prove that
    ///     <see cref="ModelCatalogService.ApplyMirror"/> genuinely swaps which catalog is in use.
    /// </summary>
    private sealed class FakeModel(string id) : ISpeechModel
    {
        /// <inheritdoc/>
        public string Id => id;

        /// <inheritdoc/>
        public string DisplayName => id;

        /// <inheritdoc/>
        public SpeechModelRole Role => SpeechModelRole.Synthesis;

        /// <inheritdoc/>
        public IReadOnlyList<ISpeechModelParameter> Parameters => [];

        /// <inheritdoc/>
        public SpeechModelAudioTagSupport AudioTagSupport => SpeechModelAudioTagSupport.None;

        /// <inheritdoc/>
        public SpeechModelDownloadDescriptor DownloadDescriptor { get; } = new(
        [
            new SpeechModelDownloadFile(
                new Uri($"https://example.test/{id}.bin"),
                new string('0', 64),
                "model.bin")
        ]);
    }

    /// <summary>
    ///     Proves that the adapter reports exactly what the library's catalog reports - the
    ///     three real models the Kokoro, Piper and Nemotron packages register (one recognition, two
    ///     synthesis) - rather than
    ///     inventing placeholder models to fill the panel.
    /// </summary>
    [Fact]
    public void ModelCatalogService_Enumerate_LibraryKnowsRealModels_ReturnsThem()
    {
        // Arrange: the real library catalog, whose compiled-in known-model registry now
        // contains the three real ONNX models
        using var catalog = new SpeechModelCatalog(IsolatedOptions())
            .AddKokoroModels().AddPiperModels().AddNemotronSttModels();
        var service = new ModelCatalogService(catalog);

        // Act: enumerate through the demo's seam
        var models = service.Enumerate();

        // Assert: the same models the library itself knows about are passed through unchanged,
        // preserving each model's own declared role rather than assuming they are all one role
        Assert.Equal(3, models.Count);
        Assert.Equal(1, models.Count(m => m.Role == SpeechModelRole.Recognition));
        Assert.Equal(2, models.Count(m => m.Role == SpeechModelRole.Synthesis));
    }

    /// <summary>
    ///     Proves that requesting a model the library does not know surfaces the library's own
    ///     documented exception rather than being swallowed by the adapter.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_DownloadAsync_UnknownModelId_ThrowsArgumentException()
    {
        // Arrange: the real library catalog; "no-such-model" still matches none of its known models
        using var catalog = new SpeechModelCatalog(IsolatedOptions());
        var service = new ModelCatalogService(catalog);

        // Act & Assert: the library's caller-error contract is preserved through the seam
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.DownloadAsync("no-such-model", null, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that a download request is carried out by the library's own catalog: the model
    ///     is installed there and the library's installed state is what the service then reports.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_DownloadAsync_LibraryModel_InstallsThroughLibraryCatalog()
    {
        // Arrange: a model known only to the library catalog, served by a succeeding download client
        var payload = "genuine model bytes"u8.ToArray();
        var model = new DownloadableFakeModel("fake-delegated-model", SpeechModelRole.Recognition, payload);
        var store = new SpeechModelStore(IsolatedOptions());
        using var catalog = new SpeechModelCatalog([model], store, new SucceedingModelDownloadClient(payload));
        var service = new ModelCatalogService(catalog);

        // Act
        var result = await service.DownloadAsync(model.Id, progress: null, TestContext.Current.CancellationToken);

        // Assert: the library catalog itself now reports the model installed
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.Equal(SpeechModelState.Downloaded, Assert.Single(catalog.Enumerate()).State);
    }

    /// <summary>
    ///     Proves that the adapter does not dispose the catalog it was given, so a catalog shared
    ///     with other parts of the application outlives any one adapter.
    /// </summary>
    [Fact]
    public void ModelCatalogService_Enumerate_AfterAnotherAdapterFallsOutOfUse_StillWorks()
    {
        // Arrange: two adapters over one shared catalog
        using var catalog = new SpeechModelCatalog(IsolatedOptions())
            .AddKokoroModels().AddPiperModels().AddNemotronSttModels();
        var first = new ModelCatalogService(catalog);
        var second = new ModelCatalogService(catalog);

        // Act: use the first adapter, abandon it, then use the second
        first.Enumerate();
        var models = second.Enumerate();

        // Assert: the shared catalog is still usable and reports the same known models
        Assert.Equal(3, models.Count);
    }

    /// <summary>
    ///     Proves that <see cref="IModelCatalogService.ModelInstalled"/> fires exactly once, with
    ///     the correct model id and role, after a download that genuinely installs the model.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_DownloadAsync_Installed_RaisesModelInstalledWithCorrectIdAndRole()
    {
        // Arrange: an injected fake model and a download client that always succeeds, so the
        // download genuinely completes with SpeechModelDownloadOutcome.Installed - no real
        // network access
        var payload = "genuine model bytes"u8.ToArray();
        var model = new DownloadableFakeModel("fake-recognition-model", SpeechModelRole.Recognition, payload);
        var store = new SpeechModelStore(IsolatedOptions());
        using var catalog = new SpeechModelCatalog([model], store, new SucceedingModelDownloadClient(payload));
        var service = new ModelCatalogService(catalog);
        var raisedEvents = new List<ModelInstalledEventArgs>();
        service.ModelInstalled += (_, e) => raisedEvents.Add(e);

        // Act
        var result = await service.DownloadAsync(
            model.Id, progress: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        var raised = Assert.Single(raisedEvents);
        Assert.Equal(model.Id, raised.ModelId);
        Assert.Equal(SpeechModelRole.Recognition, raised.Role);
    }

    /// <summary>
    ///     Proves that <see cref="IModelCatalogService.ModelInstalled"/> is never raised for a
    ///     download that fails rather than installs.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_DownloadAsync_Failed_DoesNotRaiseModelInstalled()
    {
        // Arrange: an injected fake model and a download client that always fails
        var payload = "genuine model bytes"u8.ToArray();
        var model = new DownloadableFakeModel("fake-synthesis-model", SpeechModelRole.Synthesis, payload);
        var store = new SpeechModelStore(IsolatedOptions());
        using var catalog = new SpeechModelCatalog([model], store, new FailingModelDownloadClient());
        var service = new ModelCatalogService(catalog);
        var raisedEvents = new List<ModelInstalledEventArgs>();
        service.ModelInstalled += (_, e) => raisedEvents.Add(e);

        // Act
        var result = await service.DownloadAsync(
            model.Id, progress: null, TestContext.Current.CancellationToken);

        // Assert: the simulated failure is an IOException, which this library's richer
        // SpeechModelDownloadOutcome classification now honestly reports as IoFailure rather
        // than the old generic Failed fallback - the event-not-raised behavior under test is
        // unaffected by which specific non-Installed outcome was reported.
        Assert.Equal(SpeechModelDownloadOutcome.IoFailure, result.Outcome);
        Assert.Empty(raisedEvents);
    }

    /// <summary>
    ///     Proves that <see cref="IModelCatalogService.ModelInstalled"/> is never raised for a
    ///     download whose files do not match the declared checksums.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_DownloadAsync_ChecksumMismatch_DoesNotRaiseModelInstalled()
    {
        // Arrange: a model declaring one payload's checksum, served different bytes
        var declaredPayload = "genuine model bytes"u8.ToArray();
        var servedPayload = "tampered model bytes"u8.ToArray();
        var model = new DownloadableFakeModel("fake-mismatch-model", SpeechModelRole.Synthesis, declaredPayload);
        var store = new SpeechModelStore(IsolatedOptions());
        using var catalog = new SpeechModelCatalog([model], store, new SucceedingModelDownloadClient(servedPayload));
        var service = new ModelCatalogService(catalog);
        var raisedEvents = new List<ModelInstalledEventArgs>();
        service.ModelInstalled += (_, e) => raisedEvents.Add(e);

        // Act
        var result = await service.DownloadAsync(
            model.Id, progress: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.ChecksumMismatch, result.Outcome);
        Assert.Empty(raisedEvents);
    }

    /// <summary>
    ///     Proves that <see cref="IModelCatalogService.ModelInstalled"/> is never raised for a
    ///     download that is canceled, and that the cancellation propagates to the caller.
    /// </summary>
    [Fact]
    public async Task ModelCatalogService_DownloadAsync_Canceled_DoesNotRaiseModelInstalled()
    {
        // Arrange: a download client that observes the caller canceling mid-transfer
        var payload = "genuine model bytes"u8.ToArray();
        var model = new DownloadableFakeModel("fake-canceled-model", SpeechModelRole.Synthesis, payload);
        var store = new SpeechModelStore(IsolatedOptions());
        using var cancellation = new CancellationTokenSource();
        using var catalog = new SpeechModelCatalog([model], store, new CancelingModelDownloadClient(cancellation));
        var service = new ModelCatalogService(catalog);
        var raisedEvents = new List<ModelInstalledEventArgs>();
        service.ModelInstalled += (_, e) => raisedEvents.Add(e);

        // Act & Assert: the library propagates the cancellation, and nothing is announced
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.DownloadAsync(model.Id, progress: null, cancellation.Token));
        Assert.Empty(raisedEvents);
    }

    /// <summary>
    ///     Fake <see cref="IModelDownloadClient"/> that cancels the caller's token and then
    ///     observes it, used to prove a canceled download never raises
    ///     <see cref="IModelCatalogService.ModelInstalled"/>.
    /// </summary>
    private sealed class CancelingModelDownloadClient(CancellationTokenSource cancellation) : IModelDownloadClient
    {
        /// <inheritdoc/>
        public Task DownloadAsync(
            Uri sourceUri,
            Stream destination,
            IProgress<SpeechModelDownloadProgress>? progress,
            CancellationToken cancellationToken)
        {
            cancellation.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }

    /// <summary>
    ///     Fake <see cref="ISpeechModel"/> whose single declared download file's checksum
    ///     genuinely matches a given in-memory payload, so a fake
    ///     <see cref="IModelDownloadClient"/> serving that exact payload results in a real,
    ///     verified <see cref="SpeechModelDownloadOutcome.Installed"/> outcome with no real
    ///     network access.
    /// </summary>
    private sealed class DownloadableFakeModel(string id, SpeechModelRole role, byte[] payload) : ISpeechModel
    {
        /// <inheritdoc/>
        public string Id => id;

        /// <inheritdoc/>
        public string DisplayName => id;

        /// <inheritdoc/>
        public SpeechModelRole Role => role;

        /// <inheritdoc/>
        public IReadOnlyList<ISpeechModelParameter> Parameters => [];

        /// <inheritdoc/>
        public SpeechModelAudioTagSupport AudioTagSupport => SpeechModelAudioTagSupport.None;

        /// <inheritdoc/>
        public SpeechModelDownloadDescriptor DownloadDescriptor { get; } = new(
        [
            new SpeechModelDownloadFile(
                new Uri($"https://example.test/{id}.bin"),
                Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant(),
                "model.bin")
        ]);
    }

    /// <summary>
    ///     Fake <see cref="IModelDownloadClient"/> that always serves a fixed in-memory payload,
    ///     used to prove a genuinely successful install with no real network access.
    /// </summary>
    private sealed class SucceedingModelDownloadClient(byte[] payload) : IModelDownloadClient
    {
        /// <inheritdoc/>
        public async Task DownloadAsync(
            Uri sourceUri,
            Stream destination,
            IProgress<SpeechModelDownloadProgress>? progress,
            CancellationToken cancellationToken)
        {
            await destination.WriteAsync(payload, cancellationToken);
            progress?.Report(new SpeechModelDownloadProgress(0, 1, payload.Length, payload.Length));
        }
    }

    /// <summary>
    ///     Fake <see cref="IModelDownloadClient"/> that always fails, used to prove
    ///     <see cref="IModelCatalogService.ModelInstalled"/> is never raised for a failed
    ///     download.
    /// </summary>
    private sealed class FailingModelDownloadClient : IModelDownloadClient
    {
        /// <inheritdoc/>
        public Task DownloadAsync(
            Uri sourceUri,
            Stream destination,
            IProgress<SpeechModelDownloadProgress>? progress,
            CancellationToken cancellationToken) =>
            throw new IOException("Simulated download failure.");
    }
}
