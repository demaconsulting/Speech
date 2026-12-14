using System.Net.Sockets;
using System.Security.Authentication;
using DemaConsulting.Speech.Diagnostics;
using DemaConsulting.Speech.ModelManagementSubsystem;
using DemaConsulting.Speech.Tests.ModelManagementSubsystem.Fakes;
using NSubstitute;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace DemaConsulting.Speech.Tests.ModelManagementSubsystem;

/// <summary>
///     Unit tests for the <see cref="SpeechModelDownloader"/> class, using a fake
///     <see cref="IModelDownloadClient"/> so every scenario runs deterministically with no real
///     network access.
/// </summary>
public sealed class SpeechModelDownloaderTests : IDisposable
{
    /// <summary>A scratch root directory unique to this test instance, cleaned up on dispose.</summary>
    private readonly string _testRoot;

    /// <summary>
    ///     Initializes a fresh, unique scratch directory for each test.
    /// </summary>
    public SpeechModelDownloaderTests()
    {
        _testRoot = Path.Join(Path.GetTempPath(), "DemaConsulting.Speech.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup only; a leftover temp directory does not fail the test.
        }
    }

    /// <summary>
    ///     Proves that a successful download verifies the checksum, installs the model, and
    ///     reports monotonically increasing progress.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_ValidPayload_InstallsModelAndReportsProgress()
    {
        // Arrange
        var payload = "hello, model!"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        var client = new FakeModelDownloadClient(payload, chunkSize: 4);
        var downloader = new SpeechModelDownloader(store, client);
        var reports = new List<SpeechModelDownloadProgress>();
        var progress = new SynchronousProgress<SpeechModelDownloadProgress>(reports.Add);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, progress, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.True(store.IsInstalled("model-a"));
        var installedBytes = await File.ReadAllBytesAsync(
            Path.Join(store.GetCurrentDirectory("model-a"), "model.bin"), TestContext.Current.CancellationToken);
        Assert.Equal(payload, installedBytes);
        Assert.NotEmpty(reports);
        Assert.All(reports, r => Assert.Equal(0, r.FileIndex));
        Assert.All(reports, r => Assert.Equal(1, r.FileCount));

        // Bytes transferred must never decrease across successive reports.
        for (var i = 1; i < reports.Count; i++)
        {
            Assert.True(reports[i].BytesTransferred >= reports[i - 1].BytesTransferred);
        }
    }

    /// <summary>
    ///     Proves that a declared <see cref="SpeechModelDownloadFile.RelativeInstallPath"/> using
    ///     the "wrong" separator for the current platform (a literal <c>\</c> on a Unix CI runner,
    ///     or a literal <c>/</c> on Windows - both accepted by
    ///     <see cref="SpeechModelDownloadFile"/>) is still staged under the same logical nested
    ///     subdirectory that <see cref="SpeechModelDownloader.ResolveEffectiveUri"/> targets for a
    ///     mirror request, rather than creating a single file whose name literally contains the
    ///     other platform's separator character.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_RelativeInstallPathWithForeignSeparator_StagesUnderNestedSubdirectory()
    {
        // Arrange: declare a path using the separator opposite this platform's own, so a naive
        // Path.Join(stagingDirectory, file.RelativeInstallPath) would create one wrongly-named
        // file instead of the intended nested subdirectory.
        var foreignSeparator = Path.DirectorySeparatorChar == '\\' ? '/' : '\\';
        var relativeInstallPath = $"tokens{foreignSeparator}vocab.txt";
        var payload = "vocab-payload"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, relativeInstallPath);
        var store = NewStore();
        var client = new FakeModelDownloadClient(payload, chunkSize: 4);
        var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        var installedDirectory = store.GetCurrentDirectory("model-a");
        var expectedNestedPath = Path.Combine(installedDirectory, "tokens", "vocab.txt");
        Assert.True(File.Exists(expectedNestedPath));
        var installedBytes = await File.ReadAllBytesAsync(
            expectedNestedPath, TestContext.Current.CancellationToken);
        Assert.Equal(payload, installedBytes);

        // Neither separator character should ever appear literally within a single file name.
        var installedFileNames = Directory
            .EnumerateFiles(installedDirectory, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetFileName(path) ?? string.Empty);
        Assert.All(installedFileNames, name => Assert.DoesNotContain(foreignSeparator, name));
    }

    /// <summary>
    ///     Proves that a checksum mismatch reports <see cref="SpeechModelDownloadOutcome.ChecksumMismatch"/>
    ///     and installs nothing.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_ChecksumMismatch_ReportsChecksumMismatchAndInstallsNothing()
    {
        // Arrange: declare a checksum that does not match the payload the fake client returns
        var payload = "hello, model!"u8.ToArray();
        var wrongChecksum = new string('0', 64);
        var file = new SpeechModelDownloadFile(new Uri("https://example.test/model.bin"), wrongChecksum, "model.bin");
        var descriptor = new SpeechModelDownloadDescriptor([file]);
        var store = NewStore();
        var client = new FakeModelDownloadClient(payload, chunkSize: 1024);
        var diagnostics = Substitute.For<ISpeechDiagnostics>();
        var downloader = new SpeechModelDownloader(store, client, diagnostics);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.ChecksumMismatch, result.Outcome);
        Assert.False(store.IsInstalled("model-a"));
        Assert.NotNull(result.Error);
        Assert.Contains("model-a", result.Error.Message, StringComparison.Ordinal);
        diagnostics.Received(1).Report(SpeechDiagnosticLevel.Error, "ModelManagementSubsystem", Arg.Any<string>());
    }

    /// <summary>
    ///     Proves that <see cref="SpeechModelDownloader.DownloadAsync(string,SpeechModelDownloadDescriptor,IProgress{SpeechModelDownloadProgress}?,CancellationToken)"/>
    ///     is a genuine no-op for an already-installed model: it reports
    ///     <see cref="SpeechModelDownloadOutcome.Installed"/> without ever invoking the download
    ///     client, and reports an <see cref="SpeechDiagnosticLevel.Info"/> diagnostic.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_AlreadyInstalled_ReturnsInstalledWithoutFetchingOrStaging()
    {
        // Arrange: install the model for real once, then swap in a client that must never be called
        var payload = "hello, model!"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(payload, 1024));
        var firstResult = await firstDownloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, firstResult.Outcome);

        var client = Substitute.For<IModelDownloadClient>();
        var diagnostics = Substitute.For<ISpeechDiagnostics>();
        var secondDownloader = new SpeechModelDownloader(store, client, diagnostics);

        // Act
        var result = await secondDownloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: reported installed, without ever touching the network client
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        await client.DidNotReceive().DownloadAsync(
            Arg.Any<Uri>(), Arg.Any<Stream>(), Arg.Any<IProgress<SpeechModelDownloadProgress>?>(), Arg.Any<CancellationToken>());
        diagnostics.Received(1).Report(SpeechDiagnosticLevel.Info, "ModelManagementSubsystem", Arg.Any<string>());
        Assert.False(Directory.Exists(Path.Join(store.GetModelDirectory("model-a"), ".tmp")));
    }

    /// <summary>
    ///     Proves that the already-installed fast path still opportunistically cleans up a
    ///     leftover staging directory from a prior interrupted attempt, rather than leaving it
    ///     in place indefinitely on every future launch's no-op <c>DownloadAsync</c> call.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_AlreadyInstalledWithLeftoverStaging_CleansUpLeftover()
    {
        // Arrange: install the model for real, then leave behind an abandoned staging directory
        // as if a prior repair attempt had been interrupted mid-flight.
        var payload = "hello, model!"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(payload, 1024));
        var firstResult = await firstDownloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, firstResult.Outcome);

        var (_, leftoverStagingDirectory) = store.BeginStaging("model-a");
        Assert.True(Directory.Exists(leftoverStagingDirectory));

        var secondDownloader = new SpeechModelDownloader(store, Substitute.For<IModelDownloadClient>());

        // Act: a subsequent no-op call for the already-installed model
        var result = await secondDownloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: still reports the fast-path outcome, but the leftover is gone
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.False(Directory.Exists(leftoverStagingDirectory));
    }

    /// <summary>
    ///     Proves that a second <c>DownloadAsync</c> call for an already-installed model whose descriptor pins are
    ///     unchanged takes the already-installed fast path - returning <see cref="SpeechModelDownloadOutcome.Installed"/>
    ///     without ever invoking the download client - leaving the prior successful install completely untouched. A
    ///     call whose descriptor pins <em>differ</em> is an upgrade instead.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_InstalledAndPinsUnchanged_StillNoOp()
    {
        // Arrange: a successful first install
        var goodPayload = "good payload"u8.ToArray();
        var goodDescriptor = SingleFileDescriptor(goodPayload, "model.bin");
        var store = NewStore();
        var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(goodPayload, 1024));
        var firstResult = await firstDownloader.DownloadAsync(
            "model-a", goodDescriptor, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, firstResult.Outcome);

        // Act: a second call with an equal descriptor and a client that must never be called
        var client = Substitute.For<IModelDownloadClient>();
        var secondDownloader = new SpeechModelDownloader(store, client);
        var secondResult = await secondDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(goodPayload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);

        // Assert: the fast path took over and the prior good install is untouched
        Assert.Equal(SpeechModelDownloadOutcome.Installed, secondResult.Outcome);
        await client.DidNotReceive().DownloadAsync(
            Arg.Any<Uri>(), Arg.Any<Stream>(), Arg.Any<IProgress<SpeechModelDownloadProgress>?>(), Arg.Any<CancellationToken>());
        Assert.True(store.IsInstalled("model-a"));
        var installedBytes = await File.ReadAllBytesAsync(
            Path.Join(store.GetCurrentDirectory("model-a"), "model.bin"), TestContext.Current.CancellationToken);
        Assert.Equal(goodPayload, installedBytes);
    }

    /// <summary>
    ///     Proves that canceling mid-download propagates <see cref="OperationCanceledException"/>
    ///     and installs nothing.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_CanceledMidDownload_ThrowsAndInstallsNothing()
    {
        // Arrange
        var payload = new byte[1024];
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        using var cts = new CancellationTokenSource();
        var client = new FakeModelDownloadClient(payload, chunkSize: 64, cancelAfterChunks: 2, cancellationSource: cts);
        var downloader = new SpeechModelDownloader(store, client);

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => downloader.DownloadAsync("model-a", descriptor, cancellationToken: cts.Token));
        Assert.False(store.IsInstalled("model-a"));

        // Assert: nothing but the writer's empty lock file remains (no staging, no partial, no bundle)
        Assert.All(
            Directory.GetFiles(_testRoot, "*", SearchOption.AllDirectories),
            path => Assert.Equal(".lock", Path.GetFileName(path)));
    }

    /// <summary>
    ///     Proves that disposing the downloader while a download using a caller-supplied client is
    ///     still in flight neither fails that download nor throws from its lock release (the
    ///     documented disposal race). A downloader-owned client is released by disposal and so
    ///     gives no such guarantee; hosts cancel and await outstanding downloads first.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_DisposedWhileInFlight_StillCompletes()
    {
        // Arrange
        var payload = "payload-a"u8.ToArray();
        var descriptor = SingleFileDescriptorFor(payload, "a.bin");
        var store = NewStore();
        var client = new OrderTrackingModelDownloadClient(new Dictionary<Uri, byte[]> { [descriptor.Files[0].Uri] = payload });
        var downloader = new SpeechModelDownloader(store, client);
        var inFlight = downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);
        await client.FirstCallEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // Act
        downloader.Dispose();
        client.ReleaseFirstCall();
        var result = await inFlight;

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that two concurrent download requests for two <em>different</em> model ids run
    ///     fully concurrently, with no pool limit or global gate serializing them.
    /// </summary>
    /// <remarks>
    ///     Uses a deterministic barrier (rather than a timing-based delay) that requires both
    ///     calls to have genuinely reached the download client at the same time before either is
    ///     allowed to proceed: if a regression reintroduced a global single-flight lock, the
    ///     second call would never reach the client while the first held it, and this test would
    ///     fail with a bounded timeout rather than hang or pass by coincidence.
    /// </remarks>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_TwoConcurrentRequestsForDifferentModels_RunConcurrently()
    {
        // Arrange
        var payloadA = "payload-a"u8.ToArray();
        var payloadB = "payload-b"u8.ToArray();
        var descriptorA = SingleFileDescriptorFor(payloadA, "a.bin");
        var descriptorB = SingleFileDescriptorFor(payloadB, "b.bin");
        var store = NewStore();
        var barrierClient = new BarrierModelDownloadClient(
            new Dictionary<Uri, byte[]>
            {
                [descriptorA.Files[0].Uri] = payloadA,
                [descriptorB.Files[0].Uri] = payloadB
            },
            expectedConcurrentCalls: 2);
        var downloader = new SpeechModelDownloader(store, barrierClient);

        // Act: issue two downloads for two different models concurrently
        var taskA = downloader.DownloadAsync("model-a", descriptorA, cancellationToken: TestContext.Current.CancellationToken);
        var taskB = downloader.DownloadAsync("model-b", descriptorB, cancellationToken: TestContext.Current.CancellationToken);
        await Task.WhenAll(taskA, taskB);

        // Assert: both downloads reached the client and both completed successfully
        Assert.True(store.IsInstalled("model-a"));
        Assert.True(store.IsInstalled("model-b"));
    }

    /// <summary>
    ///     Proves that two concurrent download requests for the <em>same</em> model id are still
    ///     serialized, guarding against the same-model-id race in <c>SpeechModelStore</c>'s
    ///     atomic-swap install (two concurrent <c>Directory.Move</c> calls for the same model's
    ///     <c>current/</c> directory are not otherwise safe).
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_TwoConcurrentRequestsForSameModelId_AreSerialized()
    {
        // Arrange
        var payloadA = "payload-a"u8.ToArray();
        var descriptorA = SingleFileDescriptorFor(payloadA, "a.bin");
        var store = NewStore();
        var orderTrackingClient = new OrderTrackingModelDownloadClient(
            new Dictionary<Uri, byte[]> { [descriptorA.Files[0].Uri] = payloadA });
        using var downloader = new SpeechModelDownloader(store, orderTrackingClient);

        // Act: start a first download for "model-a" and wait until it has genuinely reached the
        // client (and is held open there), then start a second download for the same model id.
        var taskA = downloader.DownloadAsync("model-a", descriptorA, cancellationToken: TestContext.Current.CancellationToken);
        await orderTrackingClient.FirstCallEntered.Task.WaitAsync(
            TimeSpan.FromSeconds(5),
            TestContext.Current.CancellationToken);
        var taskB = downloader.DownloadAsync("model-a", descriptorA, cancellationToken: TestContext.Current.CancellationToken);

        // Give the second call a brief window to run - since the first call still holds the
        // per-model-id lock open, the second call must still be queued behind it and so must not
        // yet have reached the client or completed. This is a proof of a negative: absence cannot
        // be awaited on directly (no event fires when a call stays queued), so the wait is bounded;
        // the delay can only ever let a regression slip through, never fail a correct
        // implementation, so it cannot cause a spurious failure on a slow machine.
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(1, orderTrackingClient.CallCount);
        Assert.False(taskB.IsCompleted);

        // Release the first call so it can complete and install the model. The second call was
        // genuinely serialized behind the first (never raced its atomic-swap install); once it
        // acquires the lock in turn, it now observes the already-installed fast path and
        // short-circuits to Installed without ever reaching the client a second time
        // - proving both that serialization held (only entry order [1] was ever recorded) and
        // that the fast path itself is race-safe when checked while holding the same lock a
        // concurrent first-time install just released.
        orderTrackingClient.ReleaseFirstCall();
        var resultA = await taskA;
        var resultB = await taskB;

        Assert.Equal([1], orderTrackingClient.EntryOrder);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, resultA.Outcome);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, resultB.Outcome);
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a download canceled while queued behind another download of the same model id
    ///     throws <see cref="OperationCanceledException"/> without ever reaching the client, and does
    ///     not disturb the first download.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_CanceledWhileQueued_ThrowsWithoutReachingClient()
    {
        // Arrange
        var payload = "payload-a"u8.ToArray();
        var descriptor = SingleFileDescriptorFor(payload, "a.bin");
        var store = NewStore();
        var client = new OrderTrackingModelDownloadClient(new Dictionary<Uri, byte[]> { [descriptor.Files[0].Uri] = payload });
        using var downloader = new SpeechModelDownloader(store, client);
        using var queuedCancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var first = downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);
        await client.FirstCallEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var queued = downloader.DownloadAsync("model-a", descriptor, cancellationToken: queuedCancellation.Token);

        // Act
        await queuedCancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
        client.ReleaseFirstCall();
        var result = await first;

        // Assert
        Assert.Equal([1], client.EntryOrder);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
    }

    /// <summary>
    ///     Proves that every download overload throws <see cref="ObjectDisposedException"/> after the downloader is
    ///     disposed, and that disposing twice is harmless.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_AfterDispose_ThrowsObjectDisposed()
    {
        // Arrange
        var payload = "payload-a"u8.ToArray();
        var descriptor = SingleFileDescriptorFor(payload, "a.bin");
        var downloader = new SpeechModelDownloader(NewStore(), new OrderTrackingModelDownloadClient(new Dictionary<Uri, byte[]>()));

        // Act
        downloader.Dispose();
        downloader.Dispose();

        // Assert
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            downloader.DownloadAsync("model-a", descriptor, installHook: null, progress: null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            downloader.DownloadAsync(
                new RecordingInstallHookModel("model-a", descriptor), cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that a null descriptor or null model is rejected with <see cref="ArgumentNullException"/>
    ///     before any download is attempted.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_NullDescriptorOrModel_ThrowsArgumentNullException()
    {
        // Arrange
        var store = NewStore();
        using var downloader = new SpeechModelDownloader(store, new OrderTrackingModelDownloadClient(new Dictionary<Uri, byte[]>()));

        // Act / Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            downloader.DownloadAsync("model-a", null!, cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            downloader.DownloadAsync("model-a", null!, installHook: null, progress: null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            downloader.DownloadAsync((ISpeechModel)null!, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a null, empty or invalid model id is rejected with <see cref="ArgumentException"/>
    ///     before any download is attempted.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_InvalidModelId_ThrowsArgumentException()
    {
        // Arrange
        var descriptor = SingleFileDescriptorFor("payload-a"u8.ToArray(), "a.bin");
        using var downloader = new SpeechModelDownloader(NewStore(), new OrderTrackingModelDownloadClient(new Dictionary<Uri, byte[]>()));

        // Act / Assert
        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            downloader.DownloadAsync(null!, descriptor, cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            downloader.DownloadAsync(string.Empty, descriptor, cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            downloader.DownloadAsync("..", descriptor, cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            downloader.DownloadAsync("..", descriptor, installHook: null, progress: null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            downloader.DownloadAsync(
                new RecordingInstallHookModel("..", descriptor), cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that the <see cref="ISpeechModel"/>-aware overload invokes the model's own
    ///     <see cref="ISpeechModel.InstallAsync"/> hook after checksum verification but before
    ///     <c>current/</c> exists, passing it the staging directory containing the verified file.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_WithModel_InvokesInstallAsyncBeforeCompleteInstall()
    {
        // Arrange
        var payload = "hello, model!"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        var client = new FakeModelDownloadClient(payload, chunkSize: 1024);
        var downloader = new SpeechModelDownloader(store, client);
        var model = new RecordingInstallHookModel("model-a", descriptor);

        // Act
        var result = await downloader.DownloadAsync(model, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.True(model.InstallAsyncCalled);
        Assert.True(model.StagingDirectoryContainedVerifiedFileWhenInstallAsyncRan);
        Assert.False(model.CurrentDirectoryExistedWhenInstallAsyncRan);
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that the internal install-hook-delegate overload runs the delegate on the verified
    ///     staging directory before <c>current/</c> exists, and that what the delegate leaves behind
    ///     is what gets installed.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_WithInstallHookDelegate_RunsHookBeforeSwapAndInstallsItsOutput()
    {
        // Arrange
        var payload = "hello, hook!"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(payload, chunkSize: 1024));
        var currentExistedInHook = true;

        // Act
        var result = await downloader.DownloadAsync(
            "pack-a",
            descriptor,
            (staging, _) =>
            {
                currentExistedInHook = Directory.Exists(store.GetCurrentDirectory("pack-a"));
                File.Delete(Path.Join(staging, "model.bin"));
                File.WriteAllText(Path.Join(staging, "extracted.txt"), "done");
                return Task.CompletedTask;
            },
            progress: null,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.False(currentExistedInHook);
        Assert.True(File.Exists(Path.Join(store.GetCurrentDirectory("pack-a"), "extracted.txt")));
        Assert.False(File.Exists(Path.Join(store.GetCurrentDirectory("pack-a"), "model.bin")));
    }

    /// <summary>
    ///     Proves that an install-hook delegate that throws leaves nothing installed and reports a
    ///     failure rather than success.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_WithThrowingInstallHookDelegate_ReportsFailureAndInstallsNothing()
    {
        // Arrange
        var payload = "hello, hook!"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(payload, chunkSize: 1024));

        // Act
        var result = await downloader.DownloadAsync(
            "pack-b",
            descriptor,
            (_, _) => throw new InvalidDataException("bad pack"),
            progress: null,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Failed, result.Outcome);
        Assert.IsType<InvalidDataException>(result.Error);
        Assert.False(store.IsInstalled("pack-b"));
    }

    /// <summary>
    ///     Proves that an install-hook delegate throwing an <see cref="IOException"/> is classified
    ///     as <see cref="SpeechModelDownloadOutcome.IoFailure"/> and installs nothing.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_InstallHookThrowsIOException_ReportsIoFailure()
    {
        // Arrange
        var payload = "hello, hook!"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(payload, chunkSize: 1024));

        // Act
        var result = await downloader.DownloadAsync(
            "pack-c",
            descriptor,
            (_, _) => throw new IOException("Disk full."),
            progress: null,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.IoFailure, result.Outcome);
        Assert.IsType<IOException>(result.Error);
        Assert.False(store.IsInstalled("pack-c"));
    }

    /// <summary>
    ///     Proves that caller cancellation observed inside an install-hook delegate propagates as
    ///     an <see cref="OperationCanceledException"/> and installs nothing.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_InstallHookCanceled_ThrowsAndInstallsNothing()
    {
        // Arrange
        var payload = "hello, hook!"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(payload, chunkSize: 1024));
        using var cts = new CancellationTokenSource();

        // Act / Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => downloader.DownloadAsync(
            "pack-d",
            descriptor,
            async (_, token) =>
            {
                await cts.CancelAsync();
                token.ThrowIfCancellationRequested();
            },
            progress: null,
            cts.Token));
        Assert.False(store.IsInstalled("pack-d"));
    }

    /// <summary>
    ///     Proves that a multi-file descriptor reports each file's own
    ///     <see cref="SpeechModelDownloadProgress.FileIndex"/> and the shared
    ///     <see cref="SpeechModelDownloadProgress.FileCount"/> in its progress reports.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_MultipleFiles_ReportsFileIndexAndFileCount()
    {
        // Arrange: two files served with the same payload so both checksums match
        var payload = "multi-file payload"u8.ToArray();
        var checksum = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(payload));
        var descriptor = new SpeechModelDownloadDescriptor(
        [
            new SpeechModelDownloadFile(new Uri("https://example.test/one.bin"), checksum, "one.bin"),
            new SpeechModelDownloadFile(new Uri("https://example.test/two.bin"), checksum, "two.bin")
        ]);
        var store = NewStore();
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(payload, chunkSize: 4));
        var reports = new List<SpeechModelDownloadProgress>();
        var progress = new SynchronousProgress<SpeechModelDownloadProgress>(reports.Add);

        // Act
        var result = await downloader.DownloadAsync(
            "model-multi", descriptor, progress, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.All(reports, r => Assert.Equal(2, r.FileCount));
        Assert.Contains(reports, r => r.FileIndex == 0);
        Assert.Contains(reports, r => r.FileIndex == 1);
        Assert.All(reports.Select(r => r.FileIndex), index => Assert.InRange(index, 0, 1));

        // File indexes never move backwards
        for (var i = 1; i < reports.Count; i++)
        {
            Assert.True(reports[i].FileIndex >= reports[i - 1].FileIndex);
        }

        Assert.True(File.Exists(Path.Join(store.GetCurrentDirectory("model-multi"), "one.bin")));
        Assert.True(File.Exists(Path.Join(store.GetCurrentDirectory("model-multi"), "two.bin")));
    }

    /// <summary>
    ///     Proves that a zip-archive-payload model, downloaded end to end through the
    ///     <see cref="ISpeechModel"/>-aware overload, results in the store's <c>current/</c>
    ///     directory containing the archive's extracted entry rather than the archive itself.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_WithZipArchiveModel_CurrentContainsExtractedFilesNotTheArchive()
    {
        // Arrange
        var model = new FakeRecognitionModel("model-zip", useZipArchivePayload: true);
        var store = NewStore();
        var client = new FakeModelDownloadClient(FakeModelDescriptors.ZipArchiveBytes, chunkSize: 1024);
        var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync(model, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        var currentDirectory = store.GetCurrentDirectory("model-zip");
        var extractedPath = Path.Join(currentDirectory, FakeModelDescriptors.ZipArchiveEntryName);
        var archivePath = Path.Join(currentDirectory, FakeModelDescriptors.ZipArchiveRelativeInstallPath);
        Assert.True(File.Exists(extractedPath));
        var extractedBytes = await File.ReadAllBytesAsync(extractedPath, TestContext.Current.CancellationToken);
        Assert.Equal(FakeModelDescriptors.ZipArchiveEntryContent, extractedBytes);
        Assert.False(File.Exists(archivePath));
    }

    /// <summary>
    ///     Proves that a second <c>DownloadAsync</c> call for an already-installed model id whose pins are unchanged
    ///     takes the already-installed fast path even when supplied a model whose
    ///     <see cref="ISpeechModel.InstallAsync"/> hook would throw - the hook is never invoked
    ///     at all, since the fast path returns before any staging/install work begins - leaving
    ///     the prior successful install completely untouched.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_WithModel_SecondCallWithUnchangedPins_TakesFastPathAndNeverInvokesInstallHook()
    {
        // Arrange: a successful first install using the bare (modelId, descriptor, ...) overload
        var goodPayload = "good payload"u8.ToArray();
        var goodDescriptor = SingleFileDescriptor(goodPayload, "model.bin");
        var store = NewStore();
        var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(goodPayload, 1024));
        var firstResult = await firstDownloader.DownloadAsync(
            "model-a", goodDescriptor, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, firstResult.Outcome);

        // Act: a second call (same pins) whose model's InstallAsync hook would throw if it were ever invoked
        var secondDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(goodPayload, 1024));
        var throwingModel = new ThrowingInstallHookModel("model-a", goodDescriptor);
        var secondResult = await secondDownloader.DownloadAsync(
            throwingModel, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: the fast path took over - Installed, not Failed - the hook never ran, and the
        // prior good install is untouched
        Assert.Equal(SpeechModelDownloadOutcome.Installed, secondResult.Outcome);
        Assert.Null(secondResult.Error);
        Assert.True(store.IsInstalled("model-a"));
        var installedBytes = await File.ReadAllBytesAsync(
            Path.Join(store.GetCurrentDirectory("model-a"), "model.bin"), TestContext.Current.CancellationToken);
        Assert.Equal(goodPayload, installedBytes);
    }

    /// <summary>
    ///     Proves that an <see cref="ISpeechModel.InstallAsync"/> failure of an exception type
    ///     outside the previously narrow allow-list (here <see cref="InvalidOperationException"/>)
    ///     is still converted into a <see cref="SpeechModelDownloadOutcome.Failed"/> result rather
    ///     than escaping <see cref="SpeechModelDownloader.DownloadAsync(ISpeechModel,IProgress{SpeechModelDownloadProgress}?,CancellationToken)"/>,
    ///     per <see cref="ISpeechModel.InstallAsync"/>'s documented "handled identically to a
    ///     download failure" contract for any exception it throws.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_WithModel_InstallAsyncThrowsUnlistedExceptionType_ReportsFailed()
    {
        // Arrange: a model whose InstallAsync hook throws an exception type not in the old
        // narrow allow-list (IOException/HttpRequestException/UnauthorizedAccessException/InvalidDataException)
        var payload = "payload"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(payload, 1024));
        var throwingModel = new ThrowingInstallHookModel(
            "model-a", descriptor, () => new InvalidOperationException("Simulated unlisted install-hook failure."));

        // Act
        var result = await downloader.DownloadAsync(throwingModel, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: reported as an honest failure rather than throwing out of DownloadAsync
        Assert.Equal(SpeechModelDownloadOutcome.Failed, result.Outcome);
        Assert.IsType<InvalidOperationException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that <see cref="SpeechModelDownloader.ResolveEffectiveUri"/> returns the
    ///     original URI unchanged (byte-for-byte, including the original <see cref="Uri"/>
    ///     instance itself) when no mirror is configured, preserving this library's exact
    ///     pre-mirror behavior for every existing caller.
    /// </summary>
    [Fact]
    public void SpeechModelDownloader_ResolveEffectiveUri_NoMirror_ReturnsOriginalUriUnchanged()
    {
        // Arrange
        var original = new Uri("https://huggingface.co/some-model/resolve/main/model.bin");

        // Act
        var resolved = SpeechModelDownloader.ResolveEffectiveUri(original, mirror: null, "model-a", "model.bin");

        // Assert
        Assert.Same(original, resolved);
    }

    /// <summary>
    ///     Proves that a mirror base URI with and without a trailing slash resolve to the exact
    ///     same effective URI, with exactly one separating slash between the base, the model id,
    ///     and the relative install path.
    /// </summary>
    [Theory]
    [InlineData("https://mirror.internal/models")]
    [InlineData("https://mirror.internal/models/")]
    public void SpeechModelDownloader_ResolveEffectiveUri_TrailingSlashVariations_ResolveIdentically(string baseUri)
    {
        // Arrange
        var mirror = new DownloadMirror(new Uri(baseUri));
        var original = new Uri("https://example.test/model.bin");

        // Act
        var resolved = SpeechModelDownloader.ResolveEffectiveUri(original, mirror, "model-a", "model.bin");

        // Assert
        Assert.Equal(new Uri("https://mirror.internal/models/model-a/model.bin"), resolved);
    }

    /// <summary>
    ///     Proves that a <see cref="SpeechModelDownloadFile.RelativeInstallPath"/> containing
    ///     subdirectories is appended beneath the mirror base and model id with every path
    ///     segment preserved (and separated by <c>/</c>, regardless of whether the declared path
    ///     used <c>/</c> or <c>\</c>).
    /// </summary>
    [Theory]
    [InlineData("tokens/vocab.txt")]
    [InlineData(@"tokens\vocab.txt")]
    public void SpeechModelDownloader_ResolveEffectiveUri_SubdirectoryRelativePath_PreservesAllSegments(string relativeInstallPath)
    {
        // Arrange
        var mirror = new DownloadMirror(new Uri("https://mirror.internal/models/"));
        var original = new Uri("https://example.test/tokens/vocab.txt");

        // Act
        var resolved = SpeechModelDownloader.ResolveEffectiveUri(original, mirror, "model-a", relativeInstallPath);

        // Assert
        Assert.Equal(new Uri("https://mirror.internal/models/model-a/tokens/vocab.txt"), resolved);
    }

    /// <summary>
    ///     Proves that a model id containing URL-unsafe characters is percent-escaped as its own
    ///     segment, without disturbing the surrounding slashes.
    /// </summary>
    [Fact]
    public void SpeechModelDownloader_ResolveEffectiveUri_ModelIdWithUnsafeCharacters_IsEscaped()
    {
        // Arrange
        var mirror = new DownloadMirror(new Uri("https://mirror.internal/models"));
        var original = new Uri("https://example.test/model.bin");

        // Act
        var resolved = SpeechModelDownloader.ResolveEffectiveUri(original, mirror, "model a/b", "model.bin");

        // Assert: the model id segment is escaped (space -> %20, '/' -> %2F) and does not
        // introduce an extra path segment of its own.
        Assert.Equal(new Uri("https://mirror.internal/models/model%20a%2Fb/model.bin"), resolved);
    }

    /// <summary>
    ///     Proves that a relative install path segment containing URL-unsafe characters (a space)
    ///     is percent-escaped individually, rather than the whole combined URI being escaped as
    ///     one string (which would incorrectly also encode the separating slashes).
    /// </summary>
    [Fact]
    public void SpeechModelDownloader_ResolveEffectiveUri_PathSegmentWithUnsafeCharacters_IsEscapedPerSegment()
    {
        // Arrange
        var mirror = new DownloadMirror(new Uri("https://mirror.internal/models"));
        var original = new Uri("https://example.test/my%20file.bin");

        // Act
        var resolved = SpeechModelDownloader.ResolveEffectiveUri(original, mirror, "model-a", "my file.bin");

        // Assert
        Assert.Equal(new Uri("https://mirror.internal/models/model-a/my%20file.bin"), resolved);
    }

    /// <summary>
    ///     Proves that, when no mirror is configured, <see cref="SpeechModelDownloader"/> invokes
    ///     <see cref="IModelDownloadClient.DownloadAsync"/> with each file's own declared source
    ///     URI unchanged - the exact pre-mirror call shape - proving the feature is fully opt-in
    ///     with zero behavior change for existing callers.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_NoMirrorConfigured_ForwardsOriginalUriUnchanged()
    {
        // Arrange
        var payload = "payload"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        var client = new FakeModelDownloadClient(payload, 1024);
        var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        var call = Assert.Single(client.Calls);
        Assert.Equal(new Uri("https://example.test/model.bin"), call);
    }

    /// <summary>
    ///     Proves that, when an auth-free mirror is configured, <see cref="SpeechModelDownloader"/>
    ///     rewrites each file's effective request URI beneath the mirror before invoking
    ///     <see cref="IModelDownloadClient.DownloadAsync"/>. Combining a credentialed mirror with
    ///     a caller-supplied client is rejected outright - see
    ///     <see cref="SpeechModelDownloader_Constructor_CredentialedMirrorWithCallerSuppliedClient_ThrowsArgumentException"/>.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_MirrorConfigured_ForwardsEffectiveUri()
    {
        // Arrange
        var payload = "payload"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        var client = new FakeModelDownloadClient(payload, 1024);
        var mirror = new DownloadMirror(new Uri("https://mirror.internal/models"));
        var options = new SpeechModelDownloaderOptions { Mirror = mirror };
        var downloader = new SpeechModelDownloader(store, client, diagnostics: null, options: options);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        var call = Assert.Single(client.Calls);
        Assert.Equal(new Uri("https://mirror.internal/models/model-a/model.bin"), call);
    }

    /// <summary>
    ///     Proves that combining a caller-supplied <see cref="IModelDownloadClient"/> with a
    ///     credentialed <see cref="DownloadMirror"/> (one with <see cref="DownloadMirror.BearerToken"/>
    ///     or <see cref="DownloadMirror.Credentials"/> set) is rejected at construction, rather than
    ///     silently proceeding with the credential never actually applied to any outgoing request -
    ///     <see cref="IModelDownloadClient"/> has no authentication parameter for an arbitrary
    ///     host-supplied implementation to accept.
    /// </summary>
    [Fact]
    public void SpeechModelDownloader_Constructor_CredentialedMirrorWithCallerSuppliedClient_ThrowsArgumentException()
    {
        // Arrange
        var store = NewStore();
        var client = new FakeModelDownloadClient("payload"u8.ToArray(), 1024);
        var mirror = new DownloadMirror(new Uri("https://mirror.internal/models"), bearerToken: "secret-token");
        var options = new SpeechModelDownloaderOptions { Mirror = mirror };

        // Act
        var exception = Record.Exception(
            () => new SpeechModelDownloader(store, client, diagnostics: null, options: options));

        // Assert
        Assert.IsType<ArgumentException>(exception);
    }

    /// <summary>
    ///     Proves that a credentialed <see cref="DownloadMirror"/> combined with no caller-supplied
    ///     client is honored end to end: the downloader's own client sends the mirror's bearer
    ///     token to the (loopback) mirror for the effective mirror URI, and the verified model
    ///     installs.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_CredentialedLoopbackMirrorWithOwnedClient_SendsAuthorizationAndInstalls()
    {
        // Arrange
        var payload = "mirror-payload"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/models/model-a/model.bin").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(payload));
        var mirror = new DownloadMirror(new Uri($"{server.Urls[0]}/models"), bearerToken: "secret-token");
        var options = new SpeechModelDownloaderOptions { Mirror = mirror };
        using var downloader = new SpeechModelDownloader(store, client: null, diagnostics: null, options: options);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.True(store.IsInstalled("model-a"));
        var request = Assert.Single(server.LogEntries).RequestMessage;
        Assert.NotNull(request);
        Assert.NotNull(request.Headers);
        Assert.True(request.Headers.ContainsKey("Authorization"));
        Assert.Equal(new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "secret-token").ToString(),
            request.Headers["Authorization"].Single());
    }

    /// <summary>
    ///     Proves that an <see cref="HttpRequestException"/> carrying a real HTTP response status
    ///     code classifies as <see cref="SpeechModelDownloadOutcome.HttpError"/>.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_HttpRequestExceptionWithStatusCode_ReportsHttpError()
    {
        // Arrange
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        var client = new ThrowingModelDownloadClient(
            () => new HttpRequestException("Not Found", inner: null, System.Net.HttpStatusCode.NotFound));
        var diagnostics = Substitute.For<ISpeechDiagnostics>();
        var downloader = new SpeechModelDownloader(store, client, diagnostics);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.HttpError, result.Outcome);
        Assert.IsType<HttpRequestException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
        diagnostics.Received(1).Report(
            SpeechDiagnosticLevel.Error,
            "ModelManagementSubsystem",
            Arg.Is<string>(message => message.Contains("model-a", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Proves that an <see cref="HttpRequestException"/> wrapping an
    ///     <see cref="AuthenticationException"/> (a TLS/certificate failure, as seen when a
    ///     network appliance intercepts and re-signs TLS traffic with an untrusted root
    ///     certificate) classifies as <see cref="SpeechModelDownloadOutcome.NetworkBlocked"/>.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_HttpRequestExceptionWrappingAuthenticationException_ReportsNetworkBlocked()
    {
        // Arrange
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        var client = new ThrowingModelDownloadClient(
            () => new HttpRequestException(
                "TLS failure", new AuthenticationException("The remote certificate is invalid.")));
        var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.NetworkBlocked, result.Outcome);
        Assert.IsType<HttpRequestException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that an <see cref="HttpRequestException"/> wrapping a
    ///     <see cref="SocketException"/> (DNS resolution failure, connection refused, or host
    ///     unreachable) classifies as <see cref="SpeechModelDownloadOutcome.NetworkBlocked"/>.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_HttpRequestExceptionWrappingSocketException_ReportsNetworkBlocked()
    {
        // Arrange
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        var client = new ThrowingModelDownloadClient(
            () => new HttpRequestException(
                "Connection failure", new SocketException((int)SocketError.ConnectionRefused)));
        var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.NetworkBlocked, result.Outcome);
        Assert.IsType<HttpRequestException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a <see cref="TaskCanceledException"/> thrown by a host-injected
    ///     <see cref="IModelDownloadClient"/> implementation that is not the concrete
    ///     <see cref="HttpModelDownloadClient"/> classifies as the generic
    ///     <see cref="SpeechModelDownloadOutcome.Failed"/> fallback - not
    ///     <see cref="SpeechModelDownloadOutcome.NetworkBlocked"/> - since this type has no way to
    ///     know whether an arbitrary custom implementation's own
    ///     <see cref="TaskCanceledException"/> genuinely signals a network-level timeout.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_TaskCanceledExceptionFromInjectedClient_ReportsFailed()
    {
        // Arrange
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        var client = new ThrowingModelDownloadClient(
            () => new TaskCanceledException("The request timed out."));
        var downloader = new SpeechModelDownloader(store, client);

        // Act: the caller's own token is never canceled, so this cannot be a genuine cancellation
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Failed, result.Outcome);
        Assert.IsType<TaskCanceledException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a <see cref="TaskCanceledException"/> thrown by the concrete
    ///     <see cref="HttpModelDownloadClient"/> itself (simulating its own internal HTTP request
    ///     timeout, via a stub <see cref="HttpMessageHandler"/>), with the caller's own
    ///     <see cref="CancellationToken"/> never canceled, classifies as
    ///     <see cref="SpeechModelDownloadOutcome.NetworkBlocked"/>.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_HttpModelDownloadClientInternalTimeout_ReportsNetworkBlocked()
    {
        // Arrange
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        using var httpClient = new HttpClient(new ThrowingHttpMessageHandler());
        using var client = new HttpModelDownloadClient(httpClient);
        using var downloader = new SpeechModelDownloader(store, client);

        // Act: the caller's own token is never canceled, so this cannot be a genuine cancellation
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.NetworkBlocked, result.Outcome);
        Assert.IsType<TaskCanceledException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a <see cref="TaskCanceledException"/> thrown by the concrete
    ///     <see cref="HttpModelDownloadClient"/>, when its <see cref="Exception.InnerException"/>
    ///     is not a <see cref="TimeoutException"/> (simulating a caller-supplied
    ///     <see cref="HttpClient"/> whose own custom <see cref="HttpMessageHandler"/> cancels for
    ///     some unrelated reason, rather than <see cref="HttpClient.Timeout"/> elapsing), still
    ///     classifies as the generic <see cref="SpeechModelDownloadOutcome.Failed"/> fallback -
    ///     not <see cref="SpeechModelDownloadOutcome.NetworkBlocked"/> - since the concrete client
    ///     type alone does not prove the cancellation was a genuine HTTP request timeout.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_HttpModelDownloadClientNonTimeoutCancellation_ReportsFailed()
    {
        // Arrange
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        using var httpClient = new HttpClient(new NonTimeoutCancelingHttpMessageHandler());
        using var client = new HttpModelDownloadClient(httpClient);
        using var downloader = new SpeechModelDownloader(store, client);

        // Act: the caller's own token is never canceled, so this cannot be a genuine cancellation
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Failed, result.Outcome);
        Assert.IsType<TaskCanceledException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that an <see cref="IOException"/> (for example disk full) classifies as
    ///     <see cref="SpeechModelDownloadOutcome.IoFailure"/>.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_IoException_ReportsIoFailure()
    {
        // Arrange
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        var client = new ThrowingModelDownloadClient(() => new IOException("Disk full."));
        var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.IoFailure, result.Outcome);
        Assert.IsType<IOException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a failure to create the staging directory is classified as
    ///     <see cref="SpeechModelDownloadOutcome.IoFailure"/> and reported as an Error diagnostic, rather than
    ///     escaping as an exception, and that the download client is never invoked.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_StagingCreationFails_ReportsIoFailure()
    {
        // Arrange: a file occupying the model's .tmp path makes creating a staging directory fail
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        Directory.CreateDirectory(store.GetModelDirectory("model-a"));
        await File.WriteAllTextAsync(Path.Join(store.GetModelDirectory("model-a"), ".tmp"), "not a directory", TestContext.Current.CancellationToken);
        var client = Substitute.For<IModelDownloadClient>();
        var diagnostics = Substitute.For<ISpeechDiagnostics>();
        var downloader = new SpeechModelDownloader(store, client, diagnostics);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.IoFailure, result.Outcome);
        Assert.IsAssignableFrom<IOException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
        diagnostics.Received(1).Report(SpeechDiagnosticLevel.Error, "ModelManagementSubsystem", Arg.Any<string>());
        await client.DidNotReceive().DownloadAsync(
            Arg.Any<Uri>(), Arg.Any<Stream>(), Arg.Any<IProgress<SpeechModelDownloadProgress>?>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    ///     Proves that an <see cref="UnauthorizedAccessException"/> (for example permission
    ///     denied writing the staged file) classifies as
    ///     <see cref="SpeechModelDownloadOutcome.IoFailure"/>.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_UnauthorizedAccessException_ReportsIoFailure()
    {
        // Arrange
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        var client = new ThrowingModelDownloadClient(() => new UnauthorizedAccessException("Access denied."));
        var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.IoFailure, result.Outcome);
        Assert.IsType<UnauthorizedAccessException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that an exception type matching none of the specific classifications (here
    ///     <see cref="InvalidOperationException"/>) falls back to
    ///     <see cref="SpeechModelDownloadOutcome.Failed"/>, the final generic classification.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_UnmatchedExceptionType_ReportsFailed()
    {
        // Arrange
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        var client = new ThrowingModelDownloadClient(() => new InvalidOperationException("Simulated unmatched failure."));
        var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Failed, result.Outcome);
        Assert.IsType<InvalidOperationException>(result.Error);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a model distributed as a bundle downloads the single zip, installs every vendor file at its
    ///     install path with the bundle's metadata under <c>licenses/{name}/</c>, and keeps no zip in the installed
    ///     model.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_ValidBundle_InstallsVendorFilesAndLicenses()
    {
        // Arrange
        var zip = ModelBundleTestZips.BuildZip(ModelBundleTestZips.BundleEntries());
        var bundle = ModelBundleTestZips.BundleFor(zip);
        var store = NewStore();
        var client = new FakeModelDownloadClient(zip, chunkSize: 64);
        using var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync(
            "bundled-model",
            SpeechModelBundle.CreateDescriptor([bundle]),
            (staging, token) => SpeechModelBundle.InstallAsync([bundle], staging, token),
            progress: null,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.Equal(
            [
                ".bundle-manifest.json",
                "licenses/test-model-v1.0-int8-b1/LICENSE",
                "licenses/test-model-v1.0-int8-b1/NOTICE",
                "licenses/test-model-v1.0-int8-b1/README.txt",
                "licenses/test-model-v1.0-int8-b1/model.json",
                "onnx/model.onnx",
                "voices/af.bin",
            ],
            ModelBundleTestZips.ListFiles(store.GetCurrentDirectory("bundled-model")));
    }

    /// <summary>
    ///     Proves that a bundle zip whose bytes differ from its pin is reported as a checksum mismatch and never
    ///     reaches extraction.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_BundleZipChecksumMismatch_ReportsChecksumMismatch()
    {
        // Arrange: the server delivers a tampered zip (one byte changed)
        var zip = ModelBundleTestZips.BuildZip(ModelBundleTestZips.BundleEntries());
        var bundle = ModelBundleTestZips.BundleFor(zip);
        var tampered = (byte[])zip.Clone();
        tampered[^1] ^= 0xFF;
        var store = NewStore();
        var hookRan = false;
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(tampered, chunkSize: 64));

        // Act
        var result = await downloader.DownloadAsync(
            "bundled-model",
            SpeechModelBundle.CreateDescriptor([bundle]),
            (_, _) =>
            {
                hookRan = true;
                return Task.CompletedTask;
            },
            progress: null,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.ChecksumMismatch, result.Outcome);
        Assert.False(hookRan);
        Assert.False(store.IsInstalled("bundled-model"));
    }

    /// <summary>
    ///     Proves that a bundle that fails extraction (here a tampered vendor file inside a correctly pinned zip)
    ///     installs nothing, reports <see cref="SpeechModelDownloadOutcome.Failed"/>, discards its staging directory,
    ///     and leaves the bundle a previous install made active untouched.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_BundleExtractionFails_LeavesNothingInstalledAndKeepsPriorInstall()
    {
        // Arrange: a zip whose model graph differs from what its model.json declares, pinned as published
        var entries = ModelBundleTestZips.BundleEntries();
        var index = entries.FindIndex(entry => entry.Name == "onnx/model.onnx");
        var tampered = (byte[])entries[index].Content.Clone();
        tampered[0] ^= 0xFF;
        entries[index] = ("onnx/model.onnx", tampered);
        var zip = ModelBundleTestZips.BuildZip(entries);
        var bundle = ModelBundleTestZips.BundleFor(zip);
        var descriptor = SpeechModelBundle.CreateDescriptor([bundle]);
        var store = NewStore();
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(zip, chunkSize: 64));
        Task InstallHook(string staging, CancellationToken token) => SpeechModelBundle.InstallAsync([bundle], staging, token);

        // Act 1: a first-time install
        var fresh = await downloader.DownloadAsync("fresh-model", descriptor, InstallHook, null, TestContext.Current.CancellationToken);

        // Assert 1: nothing is installed and no bundle or staging directory is left
        Assert.Equal(SpeechModelDownloadOutcome.Failed, fresh.Outcome);
        Assert.IsType<InvalidDataException>(fresh.Error);
        Assert.False(store.IsInstalled("fresh-model"));
        Assert.False(Directory.Exists(Path.Join(store.GetModelDirectory("fresh-model"), "bundles")));
        Assert.False(Directory.Exists(Path.Join(store.GetModelDirectory("fresh-model"), ".tmp")) &&
                     Directory.EnumerateFileSystemEntries(Path.Join(store.GetModelDirectory("fresh-model"), ".tmp")).Any());

        // Arrange 2: an earlier install whose recorded pins differ from the descriptor, so the downloader upgrades it
        var (operationId, priorStaging) = store.BeginStaging("repaired-model");
        await File.WriteAllTextAsync(Path.Join(priorStaging, "prior.bin"), "prior content", TestContext.Current.CancellationToken);
        store.CompleteInstall("repaired-model", operationId, priorStaging, 13);

        // Act 2
        var repair = await downloader.DownloadAsync("repaired-model", descriptor, InstallHook, null, TestContext.Current.CancellationToken);

        // Assert 2: the earlier content is exactly as it was, still active
        Assert.Equal(SpeechModelDownloadOutcome.Failed, repair.Outcome);
        Assert.Equal([".bundle-manifest.json", "prior.bin"], ModelBundleTestZips.ListFiles(store.GetCurrentDirectory("repaired-model")));
        Assert.Equal("prior content", await File.ReadAllTextAsync(Path.Join(store.GetCurrentDirectory("repaired-model"), "prior.bin"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that the mirror path of a bundle is <c>{mirror}/{model-id}/{bundle}.zip</c>.
    /// </summary>
    [Fact]
    public void SpeechModelDownloader_ResolveEffectiveUri_Bundle_UsesModelIdAndZipName()
    {
        // Arrange
        var zip = ModelBundleTestZips.BuildZip(ModelBundleTestZips.BundleEntries());
        var bundle = ModelBundleTestZips.BundleFor(zip);
        var mirror = new DownloadMirror(new Uri("https://mirror.example.test/models/"));

        // Act
        var effective = SpeechModelDownloader.ResolveEffectiveUri(
            bundle.DownloadFile.Uri, mirror, "kokoro-onnx-v1_0-en", bundle.DownloadFile.RelativeInstallPath);

        // Assert
        Assert.Equal("https://mirror.example.test/models/kokoro-onnx-v1_0-en/test-model-v1.0-int8-b1.zip", effective.AbsoluteUri);
    }

    /// <summary>
    ///     Proves that a transfer interrupted by a network failure keeps its received bytes, and that the next call
    ///     asks only for the remaining bytes with <c>Range</c>, reports the resume, installs the verified file, and
    ///     removes the partial directory.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_InterruptedTransfer_ResumesFromPartialOnRetry()
    {
        // Arrange: a server whose first response drops the connection after 100 bytes
        var payload = Enumerable.Range(0, 1000).Select(value => (byte)value).ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        var handler = new FakeRangeHttpMessageHandler(payload) { FailAfterBytes = 100 };
        using var httpClient = new HttpClient(handler);
        using var client = new HttpModelDownloadClient(httpClient);
        var diagnostics = Substitute.For<ISpeechDiagnostics>();
        using var downloader = new SpeechModelDownloader(store, client, diagnostics);
        var partialFile = Path.Join(store.GetPartialDirectory("model-a"), descriptor.Files[0].Sha256Checksum + ".part");

        // Act 1: the interrupted attempt
        var first = await downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert 1: nothing installed, the received bytes kept
        Assert.NotEqual(SpeechModelDownloadOutcome.Installed, first.Outcome);
        Assert.Equal(100, new FileInfo(partialFile).Length);

        // Act 2: the retry
        var second = await downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert 2: resumed at byte 100, installed intact, partials removed
        Assert.Equal(SpeechModelDownloadOutcome.Installed, second.Outcome);
        Assert.Equal("bytes=100-", handler.ReceivedRanges[^1]?.ToString());
        Assert.Equal(payload, await File.ReadAllBytesAsync(Path.Join(store.GetCurrentDirectory("model-a"), "model.bin"), TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(store.GetPartialDirectory("model-a")));
        diagnostics.Received(1).Report(
            SpeechDiagnosticLevel.Info,
            "ModelManagementSubsystem",
            Arg.Is<string>(message => message.Contains("Resuming 'model.bin'", StringComparison.Ordinal) && message.Contains("100 bytes", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Proves that a caller cancellation mid-transfer keeps the received bytes for a later resume.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_CanceledMidTransfer_KeepsPartial()
    {
        // Arrange: the server's body cancels the caller's token after 50 bytes
        var payload = Enumerable.Range(0, 400).Select(value => (byte)value).ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        using var cancellation = new CancellationTokenSource();
        var handler = new FakeRangeHttpMessageHandler(payload)
        {
            FaultAfterBytes = (50, () =>
            {
                cancellation.Cancel();
                return new OperationCanceledException(cancellation.Token);
            }
            ),
        };
        using var httpClient = new HttpClient(handler);
        using var client = new HttpModelDownloadClient(httpClient);
        using var downloader = new SpeechModelDownloader(store, client);

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            downloader.DownloadAsync("model-a", descriptor, cancellationToken: cancellation.Token));

        // Assert
        var partialFile = Path.Join(store.GetPartialDirectory("model-a"), descriptor.Files[0].Sha256Checksum + ".part");
        Assert.Equal(50, new FileInfo(partialFile).Length);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that when the server ignores <c>Range</c> the download restarts from the beginning and still installs
    ///     the verified file.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_ServerIgnoresRange_RestartsAndInstalls()
    {
        // Arrange: a partial file left by an earlier attempt, and a server that always sends the whole file
        var payload = Enumerable.Range(0, 300).Select(value => (byte)value).ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        Directory.CreateDirectory(store.GetPartialDirectory("model-a"));
        await File.WriteAllBytesAsync(
            Path.Join(store.GetPartialDirectory("model-a"), descriptor.Files[0].Sha256Checksum + ".part"),
            payload[..120],
            TestContext.Current.CancellationToken);
        var handler = new FakeRangeHttpMessageHandler(payload) { IgnoreRange = true };
        using var httpClient = new HttpClient(handler);
        using var client = new HttpModelDownloadClient(httpClient);
        using var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.Equal("bytes=120-", Assert.Single(handler.ReceivedRanges)?.ToString());
        Assert.Equal(payload, await File.ReadAllBytesAsync(Path.Join(store.GetCurrentDirectory("model-a"), "model.bin"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that a resumed file that fails its checksum (stale bytes in the partial file) is reported as a
    ///     checksum mismatch and its partial file discarded, so the next attempt downloads cleanly and installs.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_ResumedFileFailsChecksum_DiscardsPartial()
    {
        // Arrange: a partial file whose bytes do not match the start of the real file
        var payload = Enumerable.Range(0, 300).Select(value => (byte)value).ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        var partialFile = Path.Join(store.GetPartialDirectory("model-a"), descriptor.Files[0].Sha256Checksum + ".part");
        Directory.CreateDirectory(store.GetPartialDirectory("model-a"));
        await File.WriteAllBytesAsync(partialFile, new byte[120], TestContext.Current.CancellationToken);
        var handler = new FakeRangeHttpMessageHandler(payload);
        using var httpClient = new HttpClient(handler);
        using var client = new HttpModelDownloadClient(httpClient);
        using var downloader = new SpeechModelDownloader(store, client);

        // Act 1
        var first = await downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert 1
        Assert.Equal(SpeechModelDownloadOutcome.ChecksumMismatch, first.Outcome);
        Assert.False(File.Exists(partialFile));

        // Act 2
        var second = await downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert 2: the retry downloaded the whole file without Range and installed it
        Assert.Equal(SpeechModelDownloadOutcome.Installed, second.Outcome);
        Assert.Null(handler.ReceivedRanges[^1]);
    }

    /// <summary>
    ///     Proves that a partial file named for a different checksum (bytes left by an older pin) is never resumed:
    ///     the download sends no <c>Range</c>, reports no resume, and installs the verified file.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_PartialFileForOtherChecksum_IsNotResumed()
    {
        // Arrange: a partial file of wrong bytes named for another checksum
        var payload = Enumerable.Range(0, 300).Select(value => (byte)value).ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        Directory.CreateDirectory(store.GetPartialDirectory("model-a"));
        await File.WriteAllBytesAsync(
            Path.Join(store.GetPartialDirectory("model-a"), new string('0', 64) + ".part"),
            new byte[120],
            TestContext.Current.CancellationToken);
        var handler = new FakeRangeHttpMessageHandler(payload);
        using var httpClient = new HttpClient(handler);
        using var client = new HttpModelDownloadClient(httpClient);
        var diagnostics = Substitute.For<ISpeechDiagnostics>();
        using var downloader = new SpeechModelDownloader(store, client, diagnostics);

        // Act
        var result = await downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: one whole-file request, no resume reported, the exact file installed
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.Null(Assert.Single(handler.ReceivedRanges));
        Assert.Equal(payload, await File.ReadAllBytesAsync(Path.Join(store.GetCurrentDirectory("model-a"), "model.bin"), TestContext.Current.CancellationToken));
        diagnostics.DidNotReceive().Report(
            SpeechDiagnosticLevel.Info,
            Arg.Any<string>(),
            Arg.Is<string>(message => message.Contains("Resuming", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Proves that a successful install removes the partial-download directory, including partial files of other
    ///     pins left by earlier attempts.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_SuccessfulInstall_RemovesPartials()
    {
        // Arrange: a stale partial file for an older pin
        var payload = "fresh payload"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var store = NewStore();
        Directory.CreateDirectory(store.GetPartialDirectory("model-a"));
        await File.WriteAllTextAsync(Path.Join(store.GetPartialDirectory("model-a"), new string('0', 64) + ".part"), "stale", TestContext.Current.CancellationToken);
        using var httpClient = new HttpClient(new FakeRangeHttpMessageHandler(payload));
        using var client = new HttpModelDownloadClient(httpClient);
        using var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.False(Directory.Exists(store.GetPartialDirectory("model-a")));
    }

    /// <summary>
    ///     Proves that a host-supplied <see cref="IModelDownloadClient"/> keeps the non-resumable behavior: no partial
    ///     directory is created even when its transfer fails.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_HostSuppliedClient_CreatesNoPartials()
    {
        // Arrange
        var descriptor = SingleFileDescriptor("payload"u8.ToArray(), "model.bin");
        var store = NewStore();
        var client = new ThrowingModelDownloadClient(() => new IOException("Simulated connection reset."));
        using var downloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.IoFailure, result.Outcome);
        Assert.False(Directory.Exists(store.GetPartialDirectory("model-a")));
    }

    // ----- side-by-side upgrade, crash safety, pinning and locking -----

    /// <summary>
    ///     Proves that a <c>DownloadAsync</c> call for an installed model whose descriptor now pins a different
    ///     checksum upgrades it without any force option: the client is called, the new bytes are active, the old
    ///     bundle is kept beside it as the previous one and the install is no longer outdated.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_InstalledButOutdated_UpgradesWithoutForceAndKeepsOldBundle()
    {
        // Arrange: an installed first version, then a descriptor pinning a second version at the same path
        var oldPayload = "version one"u8.ToArray();
        var newPayload = "version two, newer"u8.ToArray();
        var newDescriptor = SingleFileDescriptor(newPayload, "model.bin");
        var store = NewStore();
        using var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(oldPayload, 1024));
        await firstDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(oldPayload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);
        var oldDirectory = store.GetCurrentDirectory("model-a");
        Assert.True(store.IsOutdated("model-a", newDescriptor));
        var client = new FakeModelDownloadClient(newPayload, 1024);
        using var secondDownloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await secondDownloader.DownloadAsync(
            "model-a", newDescriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.Single(client.Calls);
        Assert.NotEqual(oldDirectory, store.GetCurrentDirectory("model-a"));
        Assert.Equal(
            newPayload,
            await File.ReadAllBytesAsync(Path.Join(store.GetCurrentDirectory("model-a"), "model.bin"), TestContext.Current.CancellationToken));
        Assert.Equal(
            oldPayload,
            await File.ReadAllBytesAsync(Path.Join(oldDirectory, "model.bin"), TestContext.Current.CancellationToken));
        Assert.False(store.IsOutdated("model-a", newDescriptor));
        Assert.Equal("bundles/" + Path.GetFileName(oldDirectory), store.ResolveActive("model-a")!.PreviousLocation);
    }

    /// <summary>
    ///     Proves the motivating migration case end to end: a bundle <c>b1</c> install made by an earlier library
    ///     version (a <c>current/</c> folder with a manifest without pins and bundle metadata under
    ///     <c>licenses/</c>) is detected as outdated once the model pins bundle <c>b2</c>; a plain
    ///     <c>DownloadAsync</c> installs <c>b2</c> beside it, flips to it, and leaves every legacy file byte-identical.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_LegacyCurrentB1_UpgradesToB2SideBySideLegacyUntouched()
    {
        // Arrange: a hand-built 0.3.x install of b1, and the b2 bundle the model now pins
        var (bundle2, zip2) = BuildBundle(2, "model graph two");
        var descriptor2 = SpeechModelBundle.CreateDescriptor([bundle2]);
        var store = NewStore();
        var legacyManifest = BuildLegacyBundleInstall(store, "bundled-model", "model graph one");
        var legacyBefore = HashTree(store.GetLegacyCurrentDirectory("bundled-model"));
        var manifestBefore = await File.ReadAllTextAsync(legacyManifest, TestContext.Current.CancellationToken);
        Assert.True(store.IsOutdated("bundled-model", descriptor2));
        Assert.Equal(["test-model-v1.0-int8-b1"], store.GetInstalledBundleNames("bundled-model"));
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(zip2, 64));

        // Act
        var upgrade = await downloader.DownloadAsync(
            "bundled-model",
            descriptor2,
            (staging, token) => SpeechModelBundle.InstallAsync([bundle2], staging, token),
            progress: null,
            TestContext.Current.CancellationToken);

        // Assert: b2 is active in its own folder, the legacy install is intact and recorded as the previous bundle
        Assert.Equal(SpeechModelDownloadOutcome.Installed, upgrade.Outcome);
        Assert.Equal(["test-model-v1.0-int8-b2"], store.GetInstalledBundleNames("bundled-model"));
        Assert.False(store.IsOutdated("bundled-model", descriptor2));
        Assert.Equal(
            Path.Join(store.GetModelDirectory("bundled-model"), "bundles", "test-model-v1.0-int8-b2"),
            store.GetCurrentDirectory("bundled-model"));
        Assert.Equal(
            "model graph two"u8.ToArray(),
            await File.ReadAllBytesAsync(Path.Join(store.GetCurrentDirectory("bundled-model"), "onnx", "model.onnx"), TestContext.Current.CancellationToken));
        Assert.Equal("current", store.ResolveActive("bundled-model")!.PreviousLocation);
        Assert.Equal(legacyBefore, HashTree(store.GetLegacyCurrentDirectory("bundled-model")));
        Assert.Equal(manifestBefore, await File.ReadAllTextAsync(legacyManifest, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that an upgrade reports an <see cref="SpeechDiagnosticLevel.Info"/> diagnostic naming the model as
    ///     out of date.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_OutdatedUpgrade_ReportsInfoDiagnostic()
    {
        // Arrange
        var store = NewStore();
        var (oldPayload, newPayload) = ("old"u8.ToArray(), "newer"u8.ToArray());
        using var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(oldPayload, 1024));
        await firstDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(oldPayload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);
        var diagnostics = Substitute.For<ISpeechDiagnostics>();
        using var secondDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(newPayload, 1024), diagnostics);

        // Act
        await secondDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(newPayload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        diagnostics.Received(1).Report(
            SpeechDiagnosticLevel.Info,
            "ModelManagementSubsystem",
            Arg.Is<string>(message => message.Contains("model-a") && message.Contains("out of date")));
    }

    /// <summary>
    ///     Proves that an upgrade runs the model's install hook on the newly staged files, and that a second call with
    ///     unchanged pins never runs the hook.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_OutdatedUpgradeRunsInstallHook()
    {
        // Arrange: installed first version
        var store = NewStore();
        var (oldPayload, newPayload) = ("old"u8.ToArray(), "newer"u8.ToArray());
        using var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(oldPayload, 1024));
        await firstDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(oldPayload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);
        var model = new RecordingInstallHookModel("model-a", SingleFileDescriptor(newPayload, "model.bin"));
        using var secondDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(newPayload, 1024));

        // Act: the upgrade, then an unchanged-pins call with a throwing hook that must never run
        var upgrade = await secondDownloader.DownloadAsync(model, cancellationToken: TestContext.Current.CancellationToken);
        var noOp = await secondDownloader.DownloadAsync(
            new ThrowingInstallHookModel("model-a", SingleFileDescriptor(newPayload, "model.bin")),
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, upgrade.Outcome);
        Assert.True(model.InstallAsyncCalled);
        Assert.True(model.StagingDirectoryContainedVerifiedFileWhenInstallAsyncRan);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, noOp.Outcome);
        Assert.Null(noOp.Error);
    }

    /// <summary>
    ///     Proves that an upgrade whose new download fails its checksum reports the mismatch, never reports installed,
    ///     and leaves the old bundle active, readable and still outdated with no staging directory left.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_OutdatedUpgradeChecksumMismatch_KeepsOldActive()
    {
        // Arrange
        var store = NewStore();
        var (oldPayload, newPayload) = ("old payload"u8.ToArray(), "newer payload"u8.ToArray());
        using var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(oldPayload, 1024));
        await firstDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(oldPayload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);
        var newDescriptor = SingleFileDescriptor(newPayload, "model.bin");
        using var secondDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient("tampered bytes"u8.ToArray(), 1024));

        // Act
        var result = await secondDownloader.DownloadAsync(
            "model-a", newDescriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.ChecksumMismatch, result.Outcome);
        AssertOldInstallStillUsable(store, "model-a", oldPayload, newDescriptor);
    }

    /// <summary>
    ///     Proves that an upgrade attempted while offline (the network is blocked) reports
    ///     <see cref="SpeechModelDownloadOutcome.NetworkBlocked"/> and leaves the old bundle active and readable, so an
    ///     offline user keeps a working model.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_OutdatedUpgradeOffline_ReportsNetworkBlockedAndKeepsOldActive()
    {
        // Arrange
        var store = NewStore();
        var (oldPayload, newPayload) = ("old payload"u8.ToArray(), "newer payload"u8.ToArray());
        using var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(oldPayload, 1024));
        await firstDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(oldPayload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);
        var newDescriptor = SingleFileDescriptor(newPayload, "model.bin");
        using var offlineDownloader = new SpeechModelDownloader(
            store,
            new ThrowingModelDownloadClient(() => new HttpRequestException("offline", new SocketException())));

        // Act
        var result = await offlineDownloader.DownloadAsync(
            "model-a", newDescriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.NetworkBlocked, result.Outcome);
        AssertOldInstallStillUsable(store, "model-a", oldPayload, newDescriptor);
    }

    /// <summary>
    ///     Proves that an upgrade whose install hook fails reports <see cref="SpeechModelDownloadOutcome.IoFailure"/>
    ///     and leaves the old bundle and its manifest untouched.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_OutdatedUpgradeInstallHookFails_KeepsOldBundleAndManifest()
    {
        // Arrange
        var store = NewStore();
        var (oldPayload, newPayload) = ("old payload"u8.ToArray(), "newer payload"u8.ToArray());
        using var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(oldPayload, 1024));
        await firstDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(oldPayload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);
        var manifestPath = Path.Join(store.GetCurrentDirectory("model-a"), ".bundle-manifest.json");
        var manifestBefore = await File.ReadAllTextAsync(manifestPath, TestContext.Current.CancellationToken);
        var newDescriptor = SingleFileDescriptor(newPayload, "model.bin");
        using var secondDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(newPayload, 1024));

        // Act
        var result = await secondDownloader.DownloadAsync(
            new ThrowingInstallHookModel("model-a", newDescriptor), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.IoFailure, result.Outcome);
        Assert.Equal(manifestBefore, await File.ReadAllTextAsync(manifestPath, TestContext.Current.CancellationToken));
        AssertOldInstallStillUsable(store, "model-a", oldPayload, newDescriptor);
    }

    /// <summary>
    ///     Proves that canceling an upgrade mid-download propagates the cancellation and leaves the old bundle active
    ///     and usable.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_OutdatedUpgradeCanceled_ThrowsAndKeepsOldActive()
    {
        // Arrange
        var store = NewStore();
        var oldPayload = "old payload"u8.ToArray();
        var newPayload = new byte[1024];
        using var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(oldPayload, 1024));
        await firstDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(oldPayload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);
        var newDescriptor = SingleFileDescriptor(newPayload, "model.bin");
        using var cts = new CancellationTokenSource();
        using var secondDownloader = new SpeechModelDownloader(
            store, new FakeModelDownloadClient(newPayload, chunkSize: 64, cancelAfterChunks: 2, cancellationSource: cts));

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => secondDownloader.DownloadAsync("model-a", newDescriptor, cancellationToken: cts.Token));
        AssertOldInstallStillUsable(store, "model-a", oldPayload, newDescriptor);
    }

    /// <summary>
    ///     Proves the crash-after-move recovery: a bundle that was moved into place but never activated (the process
    ///     died before the pointer flipped) leaves the old bundle active, and the next download adopts the committed
    ///     bundle - flipping the pointer - without downloading anything.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_BundleCommittedButNotActivated_AdoptsWithoutDownloading()
    {
        // Arrange: an installed old version and a new version committed but not activated
        var store = NewStore();
        var (oldPayload, newPayload) = ("old payload"u8.ToArray(), "newer payload"u8.ToArray());
        using var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(oldPayload, 1024));
        await firstDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(oldPayload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);
        var oldLocation = store.ResolveActive("model-a")!.Location;
        var newDescriptor = SingleFileDescriptor(newPayload, "model.bin");
        var (operationId, staging) = store.BeginStaging("model-a");
        await File.WriteAllBytesAsync(Path.Join(staging, "model.bin"), newPayload, TestContext.Current.CancellationToken);
        store.CommitBundle(
            "model-a", operationId, staging, SpeechModelStore.GetBundleFolderName(newDescriptor.Files), newDescriptor.Files, newPayload.Length);
        Assert.Equal(oldLocation, store.ResolveActive("model-a")!.Location);
        var forbidden = new ThrowingModelDownloadClient(() => new InvalidOperationException("must not download"));
        using var downloader = new SpeechModelDownloader(store, forbidden);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", newDescriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.Equal(
            newPayload,
            await File.ReadAllBytesAsync(Path.Join(store.GetCurrentDirectory("model-a"), "model.bin"), TestContext.Current.CancellationToken));
        Assert.False(store.IsOutdated("model-a", newDescriptor));
        Assert.Equal(oldLocation, store.ResolveActive("model-a")!.PreviousLocation);
    }

    /// <summary>
    ///     Proves that a staging directory left behind by a crashed install is swept by the next install, which then
    ///     succeeds.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_StagingLeftBehind_IsSweptAndInstallSucceeds()
    {
        // Arrange
        var store = NewStore();
        var payload = "payload"u8.ToArray();
        var (_, abandoned) = store.BeginStaging("model-a");
        await File.WriteAllTextAsync(Path.Join(abandoned, "partial.bin"), "partial", TestContext.Current.CancellationToken);
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(payload, 1024));

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", SingleFileDescriptor(payload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        Assert.False(Directory.Exists(abandoned));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a failure to flip the pointer (here a directory occupying the pointer path) is reported as an
    ///     I/O failure with the store's own error, and the legacy install stays active and usable.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_PointerFlipFails_OldInstallStillActiveAndReportsIoFailure()
    {
        // Arrange: a legacy b1 install, the b2 bundle, and a directory in the way of the pointer file
        var (bundle2, zip2) = BuildBundle(2, "model graph two");
        var descriptor2 = SpeechModelBundle.CreateDescriptor([bundle2]);
        var store = NewStore();
        BuildLegacyBundleInstall(store, "bundled-model", "model graph one");
        Directory.CreateDirectory(Path.Join(store.GetModelDirectory("bundled-model"), "active-bundle.json"));
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(zip2, 64));

        // Act
        var result = await downloader.DownloadAsync(
            "bundled-model",
            descriptor2,
            (staging, token) => SpeechModelBundle.InstallAsync([bundle2], staging, token),
            progress: null,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.IoFailure, result.Outcome);
        Assert.IsType<SpeechModelStoreException>(result.Error);
        Assert.Equal(["test-model-v1.0-int8-b1"], store.GetInstalledBundleNames("bundled-model"));
        Assert.Equal(
            "model graph one",
            await File.ReadAllTextAsync(Path.Join(store.GetCurrentDirectory("bundled-model"), "onnx", "model.onnx"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that a published bundle name reused for different content (violating the append-only release rule)
    ///     is refused with a clear error and the installed bundle stays active.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_BundleNameReusedWithDifferentPins_FailsAndKeepsInstalled()
    {
        // Arrange: bundle b1 installed, then a "b1" with different bytes
        var (original, originalZip) = BuildBundle(1, "model graph one");
        var (reused, reusedZip) = BuildBundle(1, "different graph");
        var store = NewStore();
        using var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(originalZip, 64));
        await firstDownloader.DownloadAsync(
            "bundled-model",
            SpeechModelBundle.CreateDescriptor([original]),
            (staging, token) => SpeechModelBundle.InstallAsync([original], staging, token),
            progress: null,
            TestContext.Current.CancellationToken);
        var client = new FakeModelDownloadClient(reusedZip, 64);
        using var secondDownloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await secondDownloader.DownloadAsync(
            "bundled-model",
            SpeechModelBundle.CreateDescriptor([reused]),
            (staging, token) => SpeechModelBundle.InstallAsync([reused], staging, token),
            progress: null,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Failed, result.Outcome);
        Assert.Contains("different", result.Error!.Message);
        Assert.Empty(client.Calls);
        Assert.Equal(
            "model graph one"u8.ToArray(),
            await File.ReadAllBytesAsync(Path.Join(store.GetCurrentDirectory("bundled-model"), "onnx", "model.onnx"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that a model whose active bundle is pinned (as after an internal rollback) is never upgraded: a
    ///     download with a newer descriptor is a no-op that never calls the client.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_WhilePinned_IsNoOpAndKeepsPinnedBundle()
    {
        // Arrange: two generations installed, then rolled back to the first (which pins it)
        var store = NewStore();
        var (first, second, third) = ("version one"u8.ToArray(), "version two"u8.ToArray(), "version three"u8.ToArray());
        using var firstDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(first, 1024));
        await firstDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(first, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);
        using var secondDownloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(second, 1024));
        await secondDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(second, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);
        store.RollBack("model-a");
        var client = Substitute.For<IModelDownloadClient>();
        using var thirdDownloader = new SpeechModelDownloader(store, client);

        // Act
        var result = await thirdDownloader.DownloadAsync(
            "model-a", SingleFileDescriptor(third, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome);
        await client.DidNotReceive().DownloadAsync(
            Arg.Any<Uri>(), Arg.Any<Stream>(), Arg.Any<IProgress<SpeechModelDownloadProgress>?>(), Arg.Any<CancellationToken>());
        Assert.Equal(
            first,
            await File.ReadAllBytesAsync(Path.Join(store.GetCurrentDirectory("model-a"), "model.bin"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves the variant mechanism the reference voice packs use: forcing a new bundle of a variant installs the
    ///     same files side by side as a second bundle (the first becomes the previous one), while a call without force
    ///     stays a no-op.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_VariantWithForceNewBundle_InstallsSideBySide()
    {
        // Arrange: a plain install of the descriptor
        var store = NewStore();
        var payload = "payload"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        using var downloader = new SpeechModelDownloader(store, new FakeModelDownloadClient(payload, 1024));
        await downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);
        var plainLocation = store.ResolveActive("model-a")!.Location;

        // Act: without force the variant is a no-op, with force it is a new bundle
        var withoutForce = await downloader.DownloadAsync(
            "model-a", descriptor, installHook: null, progress: null, TestContext.Current.CancellationToken, variant: "emotions");
        var activeAfterNoOp = store.ResolveActive("model-a")!.Location;
        var withForce = await downloader.DownloadAsync(
            "model-a",
            descriptor,
            installHook: null,
            progress: null,
            TestContext.Current.CancellationToken,
            variant: "emotions",
            forceNewBundle: true);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.Installed, withoutForce.Outcome);
        Assert.Equal(plainLocation, activeAfterNoOp);
        Assert.Equal(SpeechModelDownloadOutcome.Installed, withForce.Outcome);
        var active = store.ResolveActive("model-a")!;
        Assert.EndsWith("-emotions", active.Location);
        Assert.Equal(plainLocation, active.PreviousLocation);
    }

    /// <summary>
    ///     Proves that a writer waits a bounded time for a model's cross-process lock and then reports an
    ///     <see cref="SpeechModelDownloadOutcome.IoFailure"/> with a clear message, without downloading or disturbing
    ///     the model.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_LockHeldByOtherStore_ReturnsIoFailureWithClearMessage()
    {
        // Arrange: another store instance holds the model's writer lock; this downloader's store waits only briefly
        var holder = NewStore();
        var contender = new SpeechModelStore(
            new SpeechModelStoreOptions { RootPathOverride = _testRoot }, TimeSpan.FromMilliseconds(100));
        var payload = "payload"u8.ToArray();
        var client = new FakeModelDownloadClient(payload, 1024);
        using var downloader = new SpeechModelDownloader(contender, client);
        using var lease = await holder.AcquireLockAsync("model-a", TestContext.Current.CancellationToken);

        // Act
        var result = await downloader.DownloadAsync(
            "model-a", SingleFileDescriptor(payload, "model.bin"), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.IoFailure, result.Outcome);
        Assert.IsType<SpeechModelStoreException>(result.Error);
        Assert.Contains("another process", result.Error.Message);
        Assert.Empty(client.Calls);
        Assert.False(contender.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a pointer that stays locked by another program is reported as an
    ///     <see cref="SpeechModelDownloadOutcome.IoFailure"/> with the store's clear message rather than escaping as an
    ///     exception or being mistaken for "not installed" (which would re-download the model).
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_PointerPersistentlyLocked_ReturnsIoFailureWithoutDownloading()
    {
        // Arrange: an installed model whose pointer is locked, read by a store that gives up at once
        var payload = "payload"u8.ToArray();
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        using var installer = new SpeechModelDownloader(NewStore(), new FakeModelDownloadClient(payload, 1024));
        await installer.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);
        var store = new SpeechModelStore(
            new SpeechModelStoreOptions { RootPathOverride = _testRoot },
            TimeSpan.FromSeconds(5),
            pointerReadDelays: [],
            pointerReadSleep: _ => { });
        var client = new FakeModelDownloadClient(payload, 1024);
        using var downloader = new SpeechModelDownloader(store, client);
        using var held = new FileStream(
            Path.Join(store.GetModelDirectory("model-a"), "active-bundle.json"), FileMode.Open, FileAccess.Read, FileShare.None);

        // Act
        var result = await downloader.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SpeechModelDownloadOutcome.IoFailure, result.Outcome);
        Assert.IsType<SpeechModelStoreException>(result.Error);
        Assert.Empty(client.Calls);
    }

    /// <summary>
    ///     Proves that two independent downloader and store instances installing the same model at once serialize on
    ///     the cross-process lock: both succeed, and the loser finds the winner's finished install under the lock
    ///     instead of downloading it a second time.
    /// </summary>
    [Fact]
    public async Task SpeechModelDownloader_DownloadAsync_TwoStoreInstancesSameModel_SecondWaitsThenFindsInstalled()
    {
        // Arrange
        var payload = new byte[4096];
        var descriptor = SingleFileDescriptor(payload, "model.bin");
        var clientA = new FakeModelDownloadClient(payload, chunkSize: 64);
        var clientB = new FakeModelDownloadClient(payload, chunkSize: 64);
        using var downloaderA = new SpeechModelDownloader(NewStore(), clientA);
        using var downloaderB = new SpeechModelDownloader(NewStore(), clientB);

        // Act
        var results = await Task.WhenAll(
            downloaderA.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken),
            downloaderB.DownloadAsync("model-a", descriptor, cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        Assert.All(results, result => Assert.Equal(SpeechModelDownloadOutcome.Installed, result.Outcome));
        Assert.Equal(1, clientA.Calls.Count + clientB.Calls.Count);
        Assert.True(NewStore().IsInstalled("model-a"));
    }

    /// <summary>
    ///     Asserts that a failed upgrade left the old bundle active, readable and still outdated, created no bundle
    ///     for the new pins and left no staging directory.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="modelId">The model id.</param>
    /// <param name="oldPayload">The bytes of the old <c>model.bin</c>.</param>
    /// <param name="newDescriptor">The descriptor the failed upgrade tried to install.</param>
    private static void AssertOldInstallStillUsable(
        SpeechModelStore store,
        string modelId,
        byte[] oldPayload,
        SpeechModelDownloadDescriptor newDescriptor)
    {
        Assert.True(store.IsInstalled(modelId));
        Assert.Equal(oldPayload, File.ReadAllBytes(Path.Join(store.GetCurrentDirectory(modelId), "model.bin")));
        Assert.True(store.IsOutdated(modelId, newDescriptor));
        var newFolder = SpeechModelStore.GetBundleFolderName(newDescriptor.Files);
        Assert.False(Directory.Exists(Path.Join(store.GetModelDirectory(modelId), "bundles", newFolder)));
        var staging = Path.Join(store.GetModelDirectory(modelId), ".tmp");
        Assert.False(Directory.Exists(staging) && Directory.EnumerateFileSystemEntries(staging).Any());
    }

    /// <summary>
    ///     Builds a bundle revision whose model graph holds the given text.
    /// </summary>
    /// <param name="revision">The bundle revision number (<c>b{revision}</c>).</param>
    /// <param name="graphContent">The text of <c>onnx/model.onnx</c>.</param>
    /// <returns>The bundle declaration and its zip bytes.</returns>
    private static (SpeechModelBundle Bundle, byte[] Zip) BuildBundle(int revision, string graphContent)
    {
        var name = $"test-model-v1.0-int8-b{revision}";
        IReadOnlyList<(string Path, byte[] Content)> vendorFiles =
        [
            ("onnx/model.onnx", System.Text.Encoding.UTF8.GetBytes(graphContent)),
            ("voices/af.bin", "voice-embedding-bytes"u8.ToArray()),
        ];
        var zip = ModelBundleTestZips.BuildZip(ModelBundleTestZips.BundleEntries(vendorFiles, name));
        return (ModelBundleTestZips.BundleFor(zip, vendorFiles, name + ".zip"), zip);
    }

    /// <summary>
    ///     Hand-builds a legacy (0.3.x) install of bundle <c>b1</c>: a <c>current/</c> folder with the model graph and
    ///     <c>licenses/test-model-v1.0-int8-b1/</c> metadata, and a manifest that records no pins.
    /// </summary>
    /// <param name="store">The store whose root to build under.</param>
    /// <param name="modelId">The model id.</param>
    /// <param name="graphContent">The text of <c>onnx/model.onnx</c>.</param>
    /// <returns>The path of the legacy manifest file.</returns>
    private static string BuildLegacyBundleInstall(SpeechModelStore store, string modelId, string graphContent)
    {
        var current = store.GetLegacyCurrentDirectory(modelId);
        Directory.CreateDirectory(Path.Join(current, "onnx"));
        Directory.CreateDirectory(Path.Join(current, "licenses", "test-model-v1.0-int8-b1"));
        File.WriteAllText(Path.Join(current, "onnx", "model.onnx"), graphContent);
        File.WriteAllText(Path.Join(current, "licenses", "test-model-v1.0-int8-b1", "LICENSE"), "old license");
        var manifestPath = Path.Join(store.GetModelDirectory(modelId), "install-manifest.json");
        File.WriteAllText(manifestPath, """{"TotalSizeBytes":30,"InstalledAtUtc":"2026-01-01T00:00:00+00:00"}""");
        return manifestPath;
    }

    /// <summary>
    ///     Captures every file under a directory as <c>path|sha256</c> lines so a test can prove it is unchanged.
    /// </summary>
    /// <param name="directory">The directory to capture.</param>
    private static string[] HashTree(string directory) =>
        [.. ModelBundleTestZips.ListFiles(directory).Select(relative =>
            relative + "|" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Join(directory, relative)))))];

    /// <summary>
    ///     Constructs a store rooted at this test's scratch directory.
    /// </summary>
    private SpeechModelStore NewStore() =>
        new(new SpeechModelStoreOptions { RootPathOverride = _testRoot });

    /// <summary>
    ///     Builds a single-file descriptor whose declared checksum genuinely matches the given
    ///     payload's SHA-256 hash, using a fixed local placeholder URI (never actually
    ///     dereferenced, since the fake client ignores it).
    /// </summary>
    private static SpeechModelDownloadDescriptor SingleFileDescriptor(byte[] payload, string relativeInstallPath) =>
        SingleFileDescriptorFor(payload, relativeInstallPath);

    /// <summary>See <see cref="SingleFileDescriptor"/>.</summary>
    private static SpeechModelDownloadDescriptor SingleFileDescriptorFor(byte[] payload, string relativeInstallPath)
    {
        var checksum = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(payload));
        var file = new SpeechModelDownloadFile(
            new Uri($"https://example.test/{relativeInstallPath}"),
            checksum,
            relativeInstallPath);
        return new SpeechModelDownloadDescriptor([file]);
    }

    /// <summary>
    ///     Fake <see cref="IModelDownloadClient"/> that serves a fixed in-memory payload in
    ///     controlled chunk sizes, optionally canceling mid-transfer to exercise cancellation.
    /// </summary>
    private sealed class FakeModelDownloadClient(
        byte[] payload,
        int chunkSize,
        int? cancelAfterChunks = null,
        CancellationTokenSource? cancellationSource = null) : IModelDownloadClient
    {
        /// <summary>Gets every source URI this fake was invoked with, in call order.</summary>
        public List<Uri> Calls { get; } = [];

        /// <inheritdoc/>
        public async Task DownloadAsync(
            Uri sourceUri,
            Stream destination,
            IProgress<SpeechModelDownloadProgress>? progress,
            CancellationToken cancellationToken)
        {
            Calls.Add(sourceUri);

            var offset = 0;
            var chunkNumber = 0;
            while (offset < payload.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();

                chunkNumber++;
                if (cancelAfterChunks is not null && chunkNumber > cancelAfterChunks)
                {
                    if (cancellationSource is not null)
                    {
                        await cancellationSource.CancelAsync();
                    }
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var length = Math.Min(chunkSize, payload.Length - offset);
                await destination.WriteAsync(payload.AsMemory(offset, length), cancellationToken);
                offset += length;
                progress?.Report(new SpeechModelDownloadProgress(0, 1, offset, payload.Length));
            }
        }
    }

    /// <summary>
    ///     Fake <see cref="IModelDownloadClient"/> that requires a fixed number of calls to have
    ///     genuinely arrived concurrently before any of them may proceed, used to deterministically
    ///     prove the downloader's cross-model concurrency policy without relying on timing. Serves
    ///     a fixed payload per requested URI so its output still matches each descriptor's
    ///     declared checksum.
    /// </summary>
    private sealed class BarrierModelDownloadClient(IReadOnlyDictionary<Uri, byte[]> payloadsByUri, int expectedConcurrentCalls)
        : IModelDownloadClient
    {
        private readonly TaskCompletionSource _allArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivedCount;

        /// <inheritdoc/>
        public async Task DownloadAsync(
            Uri sourceUri,
            Stream destination,
            IProgress<SpeechModelDownloadProgress>? progress,
            CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _arrivedCount) == expectedConcurrentCalls)
            {
                _allArrived.TrySetResult();
            }

            // If a regression reintroduced a global single-flight lock, the other expected
            // call(s) would never reach this point while this one is blocked earlier waiting for
            // the (now-global) lock, so this would time out rather than silently pass.
            await _allArrived.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

            var payload = payloadsByUri[sourceUri];
            await destination.WriteAsync(payload, cancellationToken);
            progress?.Report(new SpeechModelDownloadProgress(0, 1, payload.Length, payload.Length));
        }
    }

    /// <summary>
    ///     Fake <see cref="IModelDownloadClient"/> that holds its first call open until the test
    ///     explicitly releases it and records the order in which subsequent calls reach it, used
    ///     to deterministically prove that two concurrent downloads for the same model id are
    ///     serialized rather than run in parallel.
    /// </summary>
    private sealed class OrderTrackingModelDownloadClient(IReadOnlyDictionary<Uri, byte[]> payloadsByUri)
        : IModelDownloadClient
    {
        private readonly TaskCompletionSource _releaseFirstCallGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<int> _entryOrder = [];
        private int _callCount;

        /// <summary>Completes once the first call has reached <see cref="DownloadAsync"/> and is holding it open.</summary>
        public TaskCompletionSource FirstCallEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the number of calls that have reached <see cref="DownloadAsync"/> so far.</summary>
        public int CallCount => Volatile.Read(ref _callCount);

        /// <summary>Gets the order (by 1-based call index) in which calls reached <see cref="DownloadAsync"/>.</summary>
        public IReadOnlyList<int> EntryOrder
        {
            get
            {
                lock (_entryOrder)
                {
                    return [.. _entryOrder];
                }
            }
        }

        /// <summary>Releases the first call, allowing it (and any queued behind it) to proceed.</summary>
        public void ReleaseFirstCall() => _releaseFirstCallGate.TrySetResult();

        /// <inheritdoc/>
        public async Task DownloadAsync(
            Uri sourceUri,
            Stream destination,
            IProgress<SpeechModelDownloadProgress>? progress,
            CancellationToken cancellationToken)
        {
            var callIndex = Interlocked.Increment(ref _callCount);
            lock (_entryOrder)
            {
                _entryOrder.Add(callIndex);
            }

            if (callIndex == 1)
            {
                FirstCallEntered.TrySetResult();
                await _releaseFirstCallGate.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }

            var payload = payloadsByUri[sourceUri];
            await destination.WriteAsync(payload, cancellationToken);
            progress?.Report(new SpeechModelDownloadProgress(0, 1, payload.Length, payload.Length));
        }
    }

    /// <summary>
    ///     Fake <see cref="IModelDownloadClient"/> that always throws a caller-supplied exception,
    ///     used to deterministically prove <see cref="SpeechModelDownloader"/>'s
    ///     <c>ClassifyFailure</c> classification of each distinct exception shape into its
    ///     corresponding <see cref="SpeechModelDownloadOutcome"/>.
    /// </summary>
    /// <param name="exceptionFactory">Produces the exception <see cref="DownloadAsync"/> throws on every call.</param>
    private sealed class ThrowingModelDownloadClient(Func<Exception> exceptionFactory) : IModelDownloadClient
    {
        /// <inheritdoc/>
        public Task DownloadAsync(
            Uri sourceUri,
            Stream destination,
            IProgress<SpeechModelDownloadProgress>? progress,
            CancellationToken cancellationToken) =>
            throw exceptionFactory();
    }

    /// <summary>
    ///     Stub <see cref="HttpMessageHandler"/> that always throws a <see cref="TaskCanceledException"/>
    ///     whose <see cref="Exception.InnerException"/> is a <see cref="TimeoutException"/> -
    ///     exactly the shape documented for a real <see cref="HttpClient.Timeout"/> expiry (see
    ///     <see href="https://learn.microsoft.com/dotnet/api/system.net.http.httpclient.timeout"/>)
    ///     - used to deterministically simulate <see cref="HttpClient"/>'s own internal request
    ///     timeout (without a real, flaky, time-based network delay) when wrapped by a real
    ///     <see cref="HttpModelDownloadClient"/>.
    /// </summary>
    private sealed class ThrowingHttpMessageHandler : HttpMessageHandler
    {
        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            throw new TaskCanceledException("The request timed out.", new TimeoutException());
    }

    /// <summary>
    ///     Stub <see cref="HttpMessageHandler"/> that always throws a <see cref="TaskCanceledException"/>
    ///     with no inner exception, simulating a caller-supplied custom handler that cancels a
    ///     request for a reason unrelated to <see cref="HttpClient.Timeout"/> elapsing - unlike
    ///     <see cref="ThrowingHttpMessageHandler"/>, this does not carry the inner
    ///     <see cref="TimeoutException"/> that a genuine <see cref="HttpClient.Timeout"/> expiry
    ///     produces.
    /// </summary>
    private sealed class NonTimeoutCancelingHttpMessageHandler : HttpMessageHandler
    {
        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            throw new TaskCanceledException("The request was canceled for an unrelated reason.");
    }

    /// <summary>
    ///     A trivial <see cref="IProgress{T}"/> implementation that invokes its callback
    ///     synchronously and in-order on the reporting thread.
    /// </summary>
    /// <remarks>
    ///     Unlike <see cref="Progress{T}"/>, which posts each report independently (via a
    ///     captured <see cref="SynchronizationContext"/> or the thread pool) with no ordering
    ///     guarantee across successive calls, this adapter forwards deterministically in the
    ///     exact order <c>Report</c> is invoked - required for this test suite's assertions about
    ///     monotonically increasing byte counts across successive reports.
    /// </remarks>
    private sealed class SynchronousProgress<T>(Action<T> callback) : IProgress<T>
    {
        /// <inheritdoc/>
        public void Report(T value) => callback(value);
    }

    /// <summary>
    ///     Test-only <see cref="ISpeechModel"/> stub recording whether/how its
    ///     <see cref="InstallAsync"/> hook was invoked, used to prove
    ///     <see cref="SpeechModelDownloader"/> invokes it at the correct point in the
    ///     fetch/verify/install sequence.
    /// </summary>
    private sealed class RecordingInstallHookModel(string id, SpeechModelDownloadDescriptor downloadDescriptor)
        : ISpeechModel
    {
        /// <summary>Gets whether <see cref="InstallAsync"/> was ever invoked.</summary>
        public bool InstallAsyncCalled { get; private set; }

        /// <summary>
        ///     Gets whether the staging directory already contained the verified downloaded
        ///     file(s) when <see cref="InstallAsync"/> was invoked.
        /// </summary>
        public bool StagingDirectoryContainedVerifiedFileWhenInstallAsyncRan { get; private set; }

        /// <summary>
        ///     Gets whether a sibling <c>current/</c> directory already existed (it must not)
        ///     when <see cref="InstallAsync"/> was invoked.
        /// </summary>
        public bool CurrentDirectoryExistedWhenInstallAsyncRan { get; private set; }

        /// <inheritdoc/>
        public string Id { get; } = id;

        /// <inheritdoc/>
        public string DisplayName => "Recording Install Hook Model";

        /// <inheritdoc/>
        public SpeechModelRole Role => SpeechModelRole.Recognition;

        /// <inheritdoc/>
        public IReadOnlyList<ISpeechModelParameter> Parameters { get; } = [];

        /// <inheritdoc/>
        public SpeechModelAudioTagSupport AudioTagSupport => SpeechModelAudioTagSupport.None;

        /// <inheritdoc/>
        public SpeechModelDownloadDescriptor DownloadDescriptor { get; } = downloadDescriptor;

        /// <inheritdoc/>
        public Task InstallAsync(string stagedFilesDirectory, CancellationToken cancellationToken = default)
        {
            InstallAsyncCalled = true;
            StagingDirectoryContainedVerifiedFileWhenInstallAsyncRan =
                DownloadDescriptor.Files.All(file => File.Exists(Path.Join(stagedFilesDirectory, file.RelativeInstallPath)));

            // The staging directory's own parent's "current" sibling must not exist yet.
            var currentDirectory = Path.Join(Path.GetDirectoryName(Path.GetDirectoryName(stagedFilesDirectory))!, "current");
            CurrentDirectoryExistedWhenInstallAsyncRan = Directory.Exists(currentDirectory);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    ///     Test-only <see cref="ISpeechModel"/> stub whose <see cref="InstallAsync"/> hook always
    ///     throws, used to prove an install-hook failure is handled identically to a download
    ///     failure - nothing is installed, and a prior successful install is left untouched.
    /// </summary>
    /// <param name="id">This model's stable identifier.</param>
    /// <param name="downloadDescriptor">The files this model declares for download.</param>
    /// <param name="exceptionFactory">
    ///     Produces the exception <see cref="InstallAsync"/> throws, or <see langword="null"/> to
    ///     default to throwing <see cref="IOException"/>. Lets tests prove that
    ///     <see cref="SpeechModelDownloader"/>'s safe-failure handling is not limited to a narrow
    ///     allow-list of exception types.
    /// </param>
    private sealed class ThrowingInstallHookModel(
        string id,
        SpeechModelDownloadDescriptor downloadDescriptor,
        Func<Exception>? exceptionFactory = null)
        : ISpeechModel
    {
        /// <inheritdoc/>
        public string Id { get; } = id;

        /// <inheritdoc/>
        public string DisplayName => "Throwing Install Hook Model";

        /// <inheritdoc/>
        public SpeechModelRole Role => SpeechModelRole.Recognition;

        /// <inheritdoc/>
        public IReadOnlyList<ISpeechModelParameter> Parameters { get; } = [];

        /// <inheritdoc/>
        public SpeechModelAudioTagSupport AudioTagSupport => SpeechModelAudioTagSupport.None;

        /// <inheritdoc/>
        public SpeechModelDownloadDescriptor DownloadDescriptor { get; } = downloadDescriptor;

        /// <inheritdoc/>
        public Task InstallAsync(string stagedFilesDirectory, CancellationToken cancellationToken = default) =>
            throw (exceptionFactory?.Invoke() ?? new IOException("Simulated install-hook failure."));
    }
}
