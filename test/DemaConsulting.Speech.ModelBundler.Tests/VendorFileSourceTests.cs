using DemaConsulting.Speech.ModelBundler.Tests.Fakes;
using DemaConsulting.Speech.ModelManagementSubsystem;

namespace DemaConsulting.Speech.ModelBundler.Tests;

/// <summary>
///     Unit tests for <see cref="VendorFileSource"/>: the source order (store, cache, download), the fallback across
///     model ids, the pin check on every source, and the confinement of store paths to the store root.
/// </summary>
public sealed class VendorFileSourceTests
{
    /// <summary>The fixture's weights declaration.</summary>
    private static readonly SpeechModelDownloadFile Weights = TestBundles.CreateContents().Files[0];

    /// <summary>Validates that an installed copy in the source store is used first, without any download.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_FileInSourceStore_UsesStoreCopy()
    {
        // Arrange: the file is installed, cached and downloadable
        using var directory = new TemporaryDirectory();
        TestBundles.WriteStore(directory.Combine("store"), TestBundles.ModelId);
        Directory.CreateDirectory(directory.Combine("cache"));
        await File.WriteAllBytesAsync(directory.Combine("cache", Weights.Sha256Checksum), TestBundles.WeightsBytes, TestContext.Current.CancellationToken);
        using var handler = new FakeHttpMessageHandler();
        handler.Serve(TestBundles.WeightsUri, TestBundles.WeightsBytes);
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act: resolve the weights
        var resolved = await source.ResolveAsync(Weights, [TestBundles.ModelId], TestContext.Current.CancellationToken);

        // Assert: the store copy is used and nothing is downloaded
        Assert.Equal(VendorFileOrigin.SourceStore, resolved.Origin);
        Assert.Equal(directory.Combine("store", TestBundles.ModelId, "current", "onnx", "weights.bin"), resolved.LocalPath);
        Assert.Equal(TestBundles.WeightsBytes.Length, resolved.Size);
        Assert.Equal("onnx/weights.bin", resolved.EntryName);
        Assert.Empty(handler.Requests);
    }

    /// <summary>Validates that an installed copy in the model's active side-by-side bundle (named by the pointer) is used.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_ActiveBundleNamedByPointer_UsesActiveBundleCopy()
    {
        // Arrange: a store in the side-by-side layout - two bundle folders, the pointer naming the second - and no legacy folder
        using var directory = new TemporaryDirectory();
        var modelDirectory = directory.Combine("store", TestBundles.ModelId);
        foreach (var (bundle, weights) in new[] { ("kokoro-test-int8-b1", "stale weights"u8.ToArray()), ("kokoro-test-int8-b2", TestBundles.WeightsBytes) })
        {
            Directory.CreateDirectory(Path.Combine(modelDirectory, "bundles", bundle, "onnx"));
            await File.WriteAllBytesAsync(Path.Combine(modelDirectory, "bundles", bundle, "onnx", "weights.bin"), weights, TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(
                Path.Combine(modelDirectory, "bundles", bundle, ".bundle-manifest.json"),
                """{"schemaVersion":1,"bundles":[],"files":[],"totalSizeBytes":1,"installedAtUtc":"2026-01-01T00:00:00Z"}""",
                TestContext.Current.CancellationToken);
        }

        await File.WriteAllTextAsync(
            Path.Combine(modelDirectory, "active-bundle.json"),
            """{"schemaVersion":1,"active":"bundles/kokoro-test-int8-b2","previous":"bundles/kokoro-test-int8-b1","pinned":false,"updatedAtUtc":"2026-01-01T00:00:00Z"}""",
            TestContext.Current.CancellationToken);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act
        var resolved = await source.ResolveAsync(Weights, [TestBundles.ModelId], TestContext.Current.CancellationToken);

        // Assert: the active bundle's copy is the one verified and used, and nothing is downloaded
        Assert.Equal(VendorFileOrigin.SourceStore, resolved.Origin);
        Assert.Equal(Path.Combine(modelDirectory, "bundles", "kokoro-test-int8-b2", "onnx", "weights.bin"), resolved.LocalPath);
        Assert.Empty(handler.Requests);
    }

    /// <summary>Validates that each model id is tried in turn when the first has no installed copy.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_FileOnlyUnderSecondModelId_UsesSecondModelCopy()
    {
        // Arrange: only the alternate model is installed
        using var directory = new TemporaryDirectory();
        TestBundles.WriteStore(directory.Combine("store"), TestBundles.AlternateModelId);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act: resolve with both model ids
        var resolved = await source.ResolveAsync(
            Weights, [TestBundles.ModelId, TestBundles.AlternateModelId], TestContext.Current.CancellationToken);

        // Assert: the alternate model's copy is used
        Assert.Equal(VendorFileOrigin.SourceStore, resolved.Origin);
        Assert.Contains(TestBundles.AlternateModelId, resolved.LocalPath, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    /// <summary>
    ///     Validates that a source-store model whose active-bundle pointer stays locked is an unavailable source: the
    ///     next model id's installed copy is used, then the cache, instead of the locked pointer stopping the resolution.
    /// </summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_PointerLocked_FallsBackToNextModelThenCache()
    {
        // Arrange: the first model has a pointer held open exclusively; only the alternate model has an installed copy
        using var directory = new TemporaryDirectory();
        TestBundles.WriteStore(directory.Combine("store"), TestBundles.ModelId);
        TestBundles.WriteStore(directory.Combine("store"), TestBundles.AlternateModelId);
        Directory.CreateDirectory(directory.Combine("cache"));
        await File.WriteAllBytesAsync(directory.Combine("cache", Weights.Sha256Checksum), TestBundles.WeightsBytes, TestContext.Current.CancellationToken);
        var pointerPath = directory.Combine("store", TestBundles.ModelId, "active-bundle.json");
        await File.WriteAllTextAsync(
            pointerPath,
            """{"schemaVersion":1,"active":"current","pinned":false,"updatedAtUtc":"2026-01-01T00:00:00Z"}""",
            TestContext.Current.CancellationToken);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));
        using var held = new FileStream(pointerPath, FileMode.Open, FileAccess.Read, FileShare.None);

        // Act: resolve with the locked model first, then with only the locked model
        var withFallbackModel = await source.ResolveAsync(
            Weights, [TestBundles.ModelId, TestBundles.AlternateModelId], TestContext.Current.CancellationToken);
        var onlyLockedModel = await source.ResolveAsync(Weights, [TestBundles.ModelId], TestContext.Current.CancellationToken);

        // Assert: the alternate model's copy, then the cache copy; nothing is downloaded and nothing throws
        Assert.Equal(VendorFileOrigin.SourceStore, withFallbackModel.Origin);
        Assert.Contains(TestBundles.AlternateModelId, withFallbackModel.LocalPath, StringComparison.Ordinal);
        Assert.Equal(VendorFileOrigin.Cache, onlyLockedModel.Origin);
        Assert.Empty(handler.Requests);
    }

    /// <summary>Validates that the SHA-keyed cache is used when the store has no copy.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_FileOnlyInCache_UsesCacheCopy()
    {
        // Arrange: an empty store and a cached copy
        using var directory = new TemporaryDirectory();
        Directory.CreateDirectory(directory.Combine("store"));
        Directory.CreateDirectory(directory.Combine("cache"));
        await File.WriteAllBytesAsync(directory.Combine("cache", Weights.Sha256Checksum), TestBundles.WeightsBytes, TestContext.Current.CancellationToken);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act: resolve the weights
        var resolved = await source.ResolveAsync(Weights, [TestBundles.ModelId], TestContext.Current.CancellationToken);

        // Assert: the cache copy is used and nothing is downloaded
        Assert.Equal(VendorFileOrigin.Cache, resolved.Origin);
        Assert.Empty(handler.Requests);
    }

    /// <summary>Validates that a missing file is downloaded from its original URL and cached under its SHA-256.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_FileNowhereLocal_DownloadsIntoCache()
    {
        // Arrange: no store, an empty cache, a server with the file
        using var directory = new TemporaryDirectory();
        using var handler = new FakeHttpMessageHandler();
        handler.Serve(TestBundles.WeightsUri, TestBundles.WeightsBytes);
        var source = new VendorFileSource(null, directory.Combine("cache"), new HttpClient(handler, false));

        // Act: resolve the weights
        var resolved = await source.ResolveAsync(Weights, [TestBundles.ModelId], TestContext.Current.CancellationToken);

        // Assert: downloaded from the original URL into the SHA-keyed cache name
        Assert.Equal(VendorFileOrigin.Download, resolved.Origin);
        Assert.Equal([TestBundles.WeightsUri.AbsoluteUri], handler.Requests);
        Assert.Equal(directory.Combine("cache", Weights.Sha256Checksum), resolved.LocalPath);
        Assert.Equal(TestBundles.WeightsBytes, (await File.ReadAllBytesAsync(resolved.LocalPath, TestContext.Current.CancellationToken)));
    }

    /// <summary>Validates that a store copy that differs from its pin fails, without falling through to a download.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_StoreCopyDiffersFromPin_ThrowsInvalidDataException()
    {
        // Arrange: a tampered installed copy and a server with the genuine file
        using var directory = new TemporaryDirectory();
        TestBundles.WriteStore(directory.Combine("store"), TestBundles.ModelId, weights: [1, 2, 3]);
        using var handler = new FakeHttpMessageHandler();
        handler.Serve(TestBundles.WeightsUri, TestBundles.WeightsBytes);
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act / Assert: the mismatch fails and nothing is downloaded
        await Assert.ThrowsAsync<InvalidDataException>(
            () => source.ResolveAsync(Weights, [TestBundles.ModelId], TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    /// <summary>Validates that a download that differs from its pin fails and never enters the cache.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_DownloadDiffersFromPin_ThrowsAndCachesNothing()
    {
        // Arrange: a server returning altered bytes
        using var directory = new TemporaryDirectory();
        using var handler = new FakeHttpMessageHandler();
        handler.Serve(TestBundles.WeightsUri, [9, 9, 9]);
        var source = new VendorFileSource(null, directory.Combine("cache"), new HttpClient(handler, false));

        // Act / Assert: the mismatch fails and the cache holds no file
        await Assert.ThrowsAsync<InvalidDataException>(
            () => source.ResolveAsync(Weights, [TestBundles.ModelId], TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(directory.Combine("cache")));
    }

    /// <summary>Validates that a model id climbing out of the source store is rejected before any probe or download.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_ModelIdTraversesOutOfStore_ThrowsArgumentException()
    {
        // Arrange: a genuine copy sits beside (outside) the store, reachable only through '../outside'
        using var directory = new TemporaryDirectory();
        Directory.CreateDirectory(directory.Combine("store"));
        TestBundles.WriteStore(directory.Path, "outside");
        using var handler = new FakeHttpMessageHandler();
        handler.Serve(TestBundles.WeightsUri, TestBundles.WeightsBytes);
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act / Assert: the id is rejected, the outside copy is never used and nothing is downloaded
        await Assert.ThrowsAsync<ArgumentException>(
            () => source.ResolveAsync(Weights, ["../outside"], TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    /// <summary>Validates that a rooted model id, which would replace the store root, is rejected.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_RootedModelId_ThrowsArgumentException()
    {
        // Arrange: a genuine copy outside the store, named by its absolute path
        using var directory = new TemporaryDirectory();
        Directory.CreateDirectory(directory.Combine("store"));
        TestBundles.WriteStore(directory.Path, "outside");
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act / Assert: the id is rejected and nothing is downloaded
        await Assert.ThrowsAsync<ArgumentException>(
            () => source.ResolveAsync(Weights, [directory.Combine("outside")], TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    /// <summary>Validates that a model id that is rooted or drive-qualified on any platform is rejected.</summary>
    /// <param name="modelId">The unsafe model id.</param>
    [Theory]
    [InlineData("\\absolute")]
    [InlineData("/absolute")]
    [InlineData("C:")]
    [InlineData("C:model")]
    [InlineData("a:b")]
    public async Task VendorFileSource_ResolveAsync_PlatformDependentRootedModelId_ThrowsArgumentException(string modelId)
    {
        // Arrange: a source with an empty store
        using var directory = new TemporaryDirectory();
        Directory.CreateDirectory(directory.Combine("store"));
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act / Assert: the id is rejected on every platform and nothing is downloaded
        await Assert.ThrowsAsync<ArgumentException>(
            () => source.ResolveAsync(Weights, [modelId], TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    /// <summary>Validates that an unsafe model id anywhere in the list fails even when an earlier id holds the file.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_UnsafeLaterModelId_ThrowsBeforeProbing()
    {
        // Arrange: the first model is installed, the second id is a traversal
        using var directory = new TemporaryDirectory();
        TestBundles.WriteStore(directory.Combine("store"), TestBundles.ModelId);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act / Assert: every id is validated before any store probe
        await Assert.ThrowsAsync<ArgumentException>(
            () => source.ResolveAsync(Weights, [TestBundles.ModelId, ".."], TestContext.Current.CancellationToken));
    }

    /// <summary>Validates that a file no source holds and the server cannot serve is reported as unavailable.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveAsync_DownloadFails_ThrowsVendorFileUnavailableException()
    {
        // Arrange: a server that answers 404
        using var directory = new TemporaryDirectory();
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(null, directory.Combine("cache"), new HttpClient(handler, false));

        // Act / Assert: the file is unavailable and no partial download remains
        await Assert.ThrowsAsync<VendorFileUnavailableException>(
            () => source.ResolveAsync(Weights, [TestBundles.ModelId], TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(directory.Combine("cache")));
    }

    /// <summary>Validates that a derived file is derived from the verified upstream copy in the store and carries its provenance.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveDerivedAsync_UpstreamInStore_DerivesVerifiedFile()
    {
        // Arrange: the upstream graph is installed
        using var directory = new TemporaryDirectory();
        TestBundles.WriteDerivedStore(directory.Combine("store"), TestBundles.ModelId);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act: derive it
        var resolved = await source.ResolveDerivedAsync(
            TestBundles.DerivedModelFile,
            TestBundles.UpstreamModelFile,
            TestBundles.Derivation,
            [TestBundles.ModelId],
            TestContext.Current.CancellationToken);

        // Assert: the derived bytes are in the cache's derived folder, named by the derived pin, with the provenance
        Assert.Equal(VendorFileOrigin.Derived, resolved.Origin);
        Assert.Equal(TestBundles.ModelPath, resolved.EntryName);
        Assert.Equal(directory.Combine("cache", "derived", TestBundles.DerivedModelFile.Sha256Checksum), resolved.LocalPath);
        Assert.Equal(TestBundles.DerivedModelBytes, await File.ReadAllBytesAsync(resolved.LocalPath, TestContext.Current.CancellationToken));
        Assert.Equal(TestBundles.DerivedModelBytes.Length, resolved.Size);
        var derivedFrom = Assert.IsType<DerivedFrom>(resolved.DerivedFrom);
        Assert.Equal(TestBundles.UpstreamModelFile, derivedFrom.Upstream);
        Assert.Equal(TestBundles.UpstreamModelBytes.Length, derivedFrom.UpstreamSize);
        Assert.Equal("kokoro-duration-cap", derivedFrom.Transform);
        Assert.Equal("Fixture change.", derivedFrom.Description);
        Assert.Empty(handler.Requests);
        Assert.Empty(Directory.GetFiles(directory.Combine("cache", "derived"), "*.partial"));
    }

    /// <summary>Validates that an installed copy that is already the derived file is ignored, not an error.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveDerivedAsync_StoreHoldsDerivedCopy_IgnoresItAndUsesCachedUpstream()
    {
        // Arrange: the store holds the derived graph (a b2 installation) and the cache holds the upstream graph
        using var directory = new TemporaryDirectory();
        TestBundles.WriteDerivedStore(directory.Combine("store"), TestBundles.ModelId, TestBundles.DerivedModelBytes);
        Directory.CreateDirectory(directory.Combine("cache"));
        await File.WriteAllBytesAsync(
            directory.Combine("cache", TestBundles.UpstreamModelFile.Sha256Checksum),
            TestBundles.UpstreamModelBytes,
            TestContext.Current.CancellationToken);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act: derive it
        var resolved = await source.ResolveDerivedAsync(
            TestBundles.DerivedModelFile,
            TestBundles.UpstreamModelFile,
            TestBundles.Derivation,
            [TestBundles.ModelId],
            TestContext.Current.CancellationToken);

        // Assert: the file is re-derived from the cached upstream bytes
        Assert.Equal(VendorFileOrigin.Derived, resolved.Origin);
        Assert.Equal(TestBundles.DerivedModelBytes, await File.ReadAllBytesAsync(resolved.LocalPath, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    /// <summary>Validates that a missing upstream graph is downloaded by its original URL and then derived.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveDerivedAsync_UpstreamNowhereLocal_DownloadsUpstreamAndDerives()
    {
        // Arrange: nothing local and a server that has the upstream graph
        using var directory = new TemporaryDirectory();
        using var handler = new FakeHttpMessageHandler();
        handler.Serve(TestBundles.ModelUri, TestBundles.UpstreamModelBytes);
        var source = new VendorFileSource(null, directory.Combine("cache"), new HttpClient(handler, false));

        // Act: derive it
        var resolved = await source.ResolveDerivedAsync(
            TestBundles.DerivedModelFile,
            TestBundles.UpstreamModelFile,
            TestBundles.Derivation,
            [TestBundles.ModelId],
            TestContext.Current.CancellationToken);

        // Assert: the upstream bytes were cached under the upstream pin and the derived file is correct
        Assert.Equal([TestBundles.ModelUri.AbsoluteUri], handler.Requests);
        Assert.True(File.Exists(directory.Combine("cache", TestBundles.UpstreamModelFile.Sha256Checksum)));
        Assert.Equal(TestBundles.DerivedModelBytes, await File.ReadAllBytesAsync(resolved.LocalPath, TestContext.Current.CancellationToken));
    }

    /// <summary>Validates that an upstream copy that differs from the upstream pin fails before any transformation.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveDerivedAsync_UpstreamCopyDiffersFromPin_ThrowsInvalidDataException()
    {
        // Arrange: an installed copy that is neither the upstream nor the derived graph
        using var directory = new TemporaryDirectory();
        TestBundles.WriteDerivedStore(directory.Combine("store"), TestBundles.ModelId, model: [1, 2, 3]);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));

        // Act / Assert: the mismatch fails and nothing is derived
        await Assert.ThrowsAsync<InvalidDataException>(
            () => source.ResolveDerivedAsync(
                TestBundles.DerivedModelFile,
                TestBundles.UpstreamModelFile,
                TestBundles.Derivation,
                [TestBundles.ModelId],
                TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(directory.Combine("cache", "derived")));
    }

    /// <summary>Validates that a derived result that differs from the derived pin fails, naming the actual SHA-256.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveDerivedAsync_ResultDiffersFromDerivedPin_ThrowsAndKeepsNothing()
    {
        // Arrange: a derived declaration with the wrong pin
        using var directory = new TemporaryDirectory();
        TestBundles.WriteDerivedStore(directory.Combine("store"), TestBundles.ModelId);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));
        var wrongPin = new string('a', 64);
        var derived = new SpeechModelDownloadFile(TestBundles.ModelUri, wrongPin, TestBundles.ModelPath);

        // Act / Assert: the failure names both digests, and neither a partial nor a final derived file remains
        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => source.ResolveDerivedAsync(
                derived,
                TestBundles.UpstreamModelFile,
                TestBundles.Derivation,
                [TestBundles.ModelId],
                TestContext.Current.CancellationToken));
        Assert.Contains(TestBundles.DerivedModelFile.Sha256Checksum, exception.Message, StringComparison.Ordinal);
        Assert.Contains(wrongPin, exception.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(directory.Combine("cache", "derived")));
    }

    /// <summary>Validates that an upstream file that is not the expected graph fails the derivation and leaves no partial file.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveDerivedAsync_UpstreamIsNotTheExpectedGraph_ThrowsInvalidDataException()
    {
        // Arrange: an upstream file that matches its pin but is not a graph the transformation accepts
        using var directory = new TemporaryDirectory();
        byte[] notAGraph = [8, 9];
        TestBundles.WriteDerivedStore(directory.Combine("store"), TestBundles.ModelId, notAGraph);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));
        var upstream = new SpeechModelDownloadFile(TestBundles.ModelUri, TestBundles.Sha256(notAGraph), TestBundles.ModelPath);

        // Act / Assert: the transformation rejects it
        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => source.ResolveDerivedAsync(
                TestBundles.DerivedModelFile,
                upstream,
                TestBundles.Derivation,
                [TestBundles.ModelId],
                TestContext.Current.CancellationToken));
        Assert.Contains("kokoro-duration-cap", exception.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(directory.Combine("cache", "derived")));
    }

    /// <summary>Validates that a derived file is always re-derived, replacing a tampered earlier result.</summary>
    [Fact]
    public async Task VendorFileSource_ResolveDerivedAsync_EarlierResultTampered_IsDerivedAgain()
    {
        // Arrange: derive once, then overwrite the derived file in the cache
        using var directory = new TemporaryDirectory();
        TestBundles.WriteDerivedStore(directory.Combine("store"), TestBundles.ModelId);
        using var handler = new FakeHttpMessageHandler();
        var source = new VendorFileSource(directory.Combine("store"), directory.Combine("cache"), new HttpClient(handler, false));
        var first = await source.ResolveDerivedAsync(
            TestBundles.DerivedModelFile,
            TestBundles.UpstreamModelFile,
            TestBundles.Derivation,
            [TestBundles.ModelId],
            TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(first.LocalPath, [0], TestContext.Current.CancellationToken);

        // Act: derive again
        var second = await source.ResolveDerivedAsync(
            TestBundles.DerivedModelFile,
            TestBundles.UpstreamModelFile,
            TestBundles.Derivation,
            [TestBundles.ModelId],
            TestContext.Current.CancellationToken);

        // Assert: the file holds the derived bytes again
        Assert.Equal(TestBundles.DerivedModelBytes, await File.ReadAllBytesAsync(second.LocalPath, TestContext.Current.CancellationToken));
    }
}
