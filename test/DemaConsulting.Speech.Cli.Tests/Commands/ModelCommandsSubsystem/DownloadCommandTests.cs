// Copyright (c) DEMA Consulting
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

using DemaConsulting.Speech.Cli.Cli;
using DemaConsulting.Speech.Cli.Commands.ModelCommandsSubsystem;
using DemaConsulting.Speech.ModelManagementSubsystem;

namespace DemaConsulting.Speech.Cli.Tests.Commands.ModelCommandsSubsystem;

/// <summary>
///     Unit tests for <see cref="DownloadCommand"/>, using <see cref="FakeCliModelCatalog"/> so
///     every scenario runs deterministically with no real catalog, network access, or download.
/// </summary>
[Collection("Sequential")]
public sealed class DownloadCommandTests
{
    /// <summary>
    ///     Test that a successful download of a single model reports installation and leaves the
    ///     exit code clean.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_SingleModel_Succeeds_ReportsInstalled()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog().WithModel(new FakeSpeechModel("model-1"), SpeechModelState.NotDownloaded);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["download", "model-1"]);

            // Act
            await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);

            // Assert
            var output = writer.ToString();
            Assert.Contains("Downloading model 'model-1'", output);
            Assert.Contains("Model 'model-1' installed successfully.", output);
            Assert.Equal(0, context.ExitCode);
            Assert.Equal(["model-1"], catalog.DownloadCalls);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that multiple requested model ids are downloaded sequentially, in order.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_MultipleModels_DownloadsEachSequentially()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog()
            .WithModel(new FakeSpeechModel("model-1"), SpeechModelState.NotDownloaded)
            .WithModel(new FakeSpeechModel("model-2"), SpeechModelState.NotDownloaded);
        using var context = Context.Create(["download", "model-1", "model-2"]);

        // Act
        await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);

        // Assert
        Assert.Equal(["model-1", "model-2"], catalog.DownloadCalls);
        Assert.Equal(0, context.ExitCode);
    }

    /// <summary>
    ///     Test that a download reported as a non-installed outcome sets a non-zero exit code
    ///     without throwing, and still lets remaining requested models proceed.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_ChecksumMismatch_ReportsErrorAndContinues()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog
        {
            DownloadResultFactory = _ => new SpeechModelDownloadResult(SpeechModelDownloadOutcome.ChecksumMismatch),
        };
        catalog.WithModel(new FakeSpeechModel("model-1"), SpeechModelState.NotDownloaded);
        catalog.WithModel(new FakeSpeechModel("model-2"), SpeechModelState.NotDownloaded);
        using var context = Context.Create(["download", "model-1", "model-2"]);

        // Act
        await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);

        // Assert: both models were still attempted, and the exit code reflects the failure
        Assert.Equal(["model-1", "model-2"], catalog.DownloadCalls);
        Assert.Equal(1, context.ExitCode);
    }

    /// <summary>
    ///     Test that an unknown model id is reported as a failure but does not abort remaining
    ///     requested models.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_UnknownModelId_ReportsErrorAndContinues()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog().WithModel(new FakeSpeechModel("model-2"), SpeechModelState.NotDownloaded);
        using var context = Context.Create(["download", "does-not-exist", "model-2"]);

        // Act
        await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);

        // Assert
        Assert.Equal(["does-not-exist", "model-2"], catalog.DownloadCalls);
        Assert.Equal(1, context.ExitCode);
    }

    /// <summary>
    ///     Test that <c>--force</c> uninstalls an already-downloaded model before downloading it
    ///     again, since <c>DownloadAsync</c> is otherwise a no-op for an already-installed model.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_ForceOnDownloadedModel_UninstallsFirst()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog().WithModel(new FakeSpeechModel("model-1"), SpeechModelState.Downloaded);
        using var context = Context.Create(["download", "model-1", "--force"]);

        // Act
        await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);

        // Assert
        Assert.Equal(["model-1"], catalog.UninstallCalls);
        Assert.Equal(["model-1"], catalog.DownloadCalls);
    }

    /// <summary>
    ///     Test that <c>--force</c> does not attempt an uninstall for a model that is not
    ///     currently downloaded.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_ForceOnMissingModel_DoesNotUninstall()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog().WithModel(new FakeSpeechModel("model-1"), SpeechModelState.NotDownloaded);
        using var context = Context.Create(["download", "model-1", "--force"]);

        // Act
        await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);

        // Assert
        Assert.Empty(catalog.UninstallCalls);
        Assert.Equal(["model-1"], catalog.DownloadCalls);
    }

    /// <summary>
    ///     Test that progress reports are forwarded through to the caller-supplied progress sink.
    /// </summary>
    /// <remarks>
    ///     <see cref="Progress{T}"/> marshals its callback through the
    ///     <see cref="SynchronizationContext"/> captured at construction (falling back to the
    ///     thread pool when none is current), so this test installs a synchronous context for
    ///     the duration of the call to make the callback's completion deterministic instead of
    ///     racing a background thread-pool callback against the assertion below.
    /// </remarks>
    [Fact]
    public async Task DownloadCommand_RunAsync_ReportsProgress_WritesPercentLine()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog
        {
            OnDownload = (_, progress) => progress?.Report(new SpeechModelDownloadProgress(0, 1, 50, 100)),
        };
        catalog.WithModel(new FakeSpeechModel("model-1"), SpeechModelState.NotDownloaded);
        var originalOut = Console.Out;
        var originalSyncContext = SynchronizationContext.Current;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            SynchronizationContext.SetSynchronizationContext(new ImmediateSynchronizationContext());
            using var context = Context.Create(["download", "model-1"]);

            // Act
            await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);

            // Assert
            Assert.Contains("50%", writer.ToString());
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(originalSyncContext);
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     A <see cref="SynchronizationContext"/> that runs every posted or sent callback
    ///     synchronously and inline, used only to make <see cref="Progress{T}"/> callback
    ///     delivery deterministic in tests.
    /// </summary>
    private sealed class ImmediateSynchronizationContext : SynchronizationContext
    {
        /// <inheritdoc/>
        public override void Post(SendOrPostCallback d, object? state) => d(state);

        /// <inheritdoc/>
        public override void Send(SendOrPostCallback d, object? state) => d(state);
    }

    /// <summary>
    ///     Test that a token already canceled before the batch starts is reported cleanly and
    ///     stops the batch, without attempting any requested model.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_CanceledBeforeStart_ReportsErrorAndStopsBatch()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var catalog = new FakeCliModelCatalog()
            .WithModel(new FakeSpeechModel("model-1"), SpeechModelState.NotDownloaded)
            .WithModel(new FakeSpeechModel("model-2"), SpeechModelState.NotDownloaded);
        using var context = Context.Create(["download", "model-1", "model-2"]);

        // Act
        await DownloadCommand.RunAsync(context, catalog, cts.Token);

        // Assert: canceled before it started - nothing was attempted, and the exit code reflects it
        Assert.Empty(catalog.DownloadCalls);
        Assert.Equal(1, context.ExitCode);
    }

    /// <summary>
    ///     Test that a genuine in-progress cancellation is reported cleanly and stops the
    ///     remaining batch, distinct from the pre-start cancellation check.
    /// </summary>
    /// <remarks>
    ///     The token is deliberately canceled from inside <see cref="FakeCliModelCatalog.OnDownload"/>
    ///     - after <c>model-1</c>'s download has genuinely started and reported progress - rather
    ///     than before <c>DownloadCommand.RunAsync</c> is even called, so this test proves
    ///     the documented "stops the whole batch" behavior for a real in-flight cancellation, not
    ///     just the trivial pre-start check.
    /// </remarks>
    [Fact]
    public async Task DownloadCommand_RunAsync_Canceled_ReportsErrorAndStopsBatch()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var catalog = new FakeCliModelCatalog
        {
            OnDownload = (modelId, progress) =>
            {
                if (modelId != "model-1")
                {
                    return;
                }

                // Prove the download genuinely started before canceling.
                progress?.Report(new SpeechModelDownloadProgress(0, 1, 50, 100));
                cts.Cancel();
            },
        };
        catalog
            .WithModel(new FakeSpeechModel("model-1"), SpeechModelState.NotDownloaded)
            .WithModel(new FakeSpeechModel("model-2"), SpeechModelState.NotDownloaded);
        using var context = Context.Create(["download", "model-1", "model-2"]);
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();
        Console.SetError(errorWriter);

        // Act
        try
        {
            await DownloadCommand.RunAsync(context, catalog, cts.Token);
        }
        finally
        {
            Console.SetError(originalError);
        }

        // Assert: model-1 genuinely started and was then canceled mid-flight; model-2 was never
        // attempted because a genuine cancellation stops the whole batch, and the error names the
        // model whose download was in progress.
        Assert.Equal(["model-1"], catalog.DownloadCalls);
        Assert.Equal(1, context.ExitCode);
        Assert.Contains("model-1", errorWriter.ToString());
        Assert.DoesNotContain("model-2", errorWriter.ToString());
    }

    /// <summary>
    ///     Test that an unexpected exception (not a documented operator error) is not masked as a
    ///     per-model failure: it propagates and later requested models are not attempted.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_UnexpectedException_Propagates()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog { DownloadException = new IOException("disk fault") };
        catalog
            .WithModel(new FakeSpeechModel("model-1"), SpeechModelState.NotDownloaded)
            .WithModel(new FakeSpeechModel("model-2"), SpeechModelState.NotDownloaded);
        using var context = Context.Create(["download", "model-1", "model-2"]);

        // Act
        var exception = await Assert.ThrowsAsync<IOException>(
            () => DownloadCommand.RunAsync(context, catalog, CancellationToken.None));

        // Assert
        Assert.Equal("disk fault", exception.Message);
        Assert.Equal(["model-1"], catalog.DownloadCalls);
    }

    /// <summary>
    ///     Test that an <see cref="InvalidOperationException"/> (a documented operator error) is
    ///     reported for that model with its message and the remaining models are still attempted.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_InvalidOperation_ReportsErrorAndContinues()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog { DownloadException = new InvalidOperationException("store busy") };
        catalog
            .WithModel(new FakeSpeechModel("model-1"), SpeechModelState.NotDownloaded)
            .WithModel(new FakeSpeechModel("model-2"), SpeechModelState.NotDownloaded);
        using var context = Context.Create(["download", "model-1", "model-2"]);
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();
        Console.SetError(errorWriter);

        // Act
        try
        {
            await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);
        }
        finally
        {
            Console.SetError(originalError);
        }

        // Assert
        Assert.Equal(["model-1", "model-2"], catalog.DownloadCalls);
        Assert.Equal(1, context.ExitCode);
        Assert.Contains("Model 'model-1' failed: store busy", errorWriter.ToString());
    }

    /// <summary>
    ///     Test that a cancellation raised by the catalog mid-download is reported cleanly (a
    ///     one-line message naming the model, no stack trace) and is not treated as a failure to continue past.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_CancellationFromCatalog_ReportsCleanMessageAndStops()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog { DownloadException = new OperationCanceledException() };
        catalog
            .WithModel(new FakeSpeechModel("model-1"), SpeechModelState.NotDownloaded)
            .WithModel(new FakeSpeechModel("model-2"), SpeechModelState.NotDownloaded);
        using var context = Context.Create(["download", "model-1", "model-2"]);
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();
        Console.SetError(errorWriter);

        // Act
        try
        {
            await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);
        }
        finally
        {
            Console.SetError(originalError);
        }

        // Assert
        var error = errorWriter.ToString();
        Assert.Equal(["model-1"], catalog.DownloadCalls);
        Assert.Equal(1, context.ExitCode);
        Assert.Contains("Download of 'model-1' was canceled.", error);
        Assert.DoesNotContain("   at ", error);
    }

    /// <summary>
    ///     Test that no requested model id throws a clean <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_NoModelIds_ThrowsArgumentException()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog();
        using var context = Context.Create(["download"]);

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => DownloadCommand.RunAsync(context, catalog, CancellationToken.None));
    }

    /// <summary>
    ///     Test that an unsupported flag throws a clean <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_UnsupportedFlag_ThrowsArgumentException()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog();
        using var context = Context.Create(["download", "model-1", "--bogus"]);

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => DownloadCommand.RunAsync(context, catalog, CancellationToken.None));
    }

    /// <summary>
    ///     Test that a null context is rejected.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_NullContext_ThrowsArgumentNullException()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => DownloadCommand.RunAsync(null!, catalog, CancellationToken.None));
    }

    /// <summary>
    ///     Test that a null catalog is rejected.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_NullCatalog_ThrowsArgumentNullException()
    {
        // Arrange
        using var context = Context.Create(["download", "model-1"]);

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => DownloadCommand.RunAsync(context, null!, CancellationToken.None));
    }

    /// <summary>
    ///     Test that an installed model with an update available is upgraded by a plain
    ///     <c>download</c> (no <c>--force</c>, no uninstall) and the upgrade is reported clearly.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_OutdatedModel_UpgradesWithoutForceAndReportsUpdating()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog().WithModel(
            new FakeSpeechModel("model-1"),
            SpeechModelState.Downloaded,
            isUpdateAvailable: true,
            installedBundles: ["bundle-b1"],
            currentBundles: ["bundle-b2"]);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["download", "model-1"]);

            // Act
            await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);

            // Assert
            var output = writer.ToString();
            Assert.Contains("Updating model 'model-1' (installed: bundle-b1, current: bundle-b2)", output);
            Assert.Contains("Model 'model-1' updated successfully.", output);
            Assert.Contains("previous bundle is kept", output);
            Assert.Empty(catalog.UninstallCalls);
            Assert.Equal(["model-1"], catalog.DownloadCalls);
            Assert.False(catalog.Enumerate().Single().IsUpdateAvailable);
            Assert.Equal(0, context.ExitCode);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that an up-to-date installed model prints no <c>Updating</c> line.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_UpToDateModel_PrintsNoUpdatingLine()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog().WithModel(new FakeSpeechModel("model-1"), SpeechModelState.Downloaded);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["download", "model-1"]);

            // Act
            await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);

            // Assert
            var output = writer.ToString();
            Assert.DoesNotContain("Updating model", output);
            Assert.Contains("Model 'model-1' installed successfully.", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that <c>--force</c> on a model with an update available keeps its existing
    ///     uninstall-then-download behavior.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_ForceOnOutdatedModel_StillUninstallsFirst()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog().WithModel(
            new FakeSpeechModel("model-1"), SpeechModelState.Downloaded, isUpdateAvailable: true);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["download", "model-1", "--force"]);

            // Act
            await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);

            // Assert
            Assert.Equal(["model-1"], catalog.UninstallCalls);
            Assert.Equal(["model-1"], catalog.DownloadCalls);
            Assert.Contains("Uninstalling existing 'model-1'", writer.ToString());
            Assert.DoesNotContain("Updating model", writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that a failed (for example offline) upgrade exits non-zero and says the previously
    ///     installed version remains usable.
    /// </summary>
    [Fact]
    public async Task DownloadCommand_RunAsync_OutdatedModelUpgradeFails_ReportsOldInstallRemainsUsable()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog
        {
            DownloadResultFactory = _ => new SpeechModelDownloadResult(SpeechModelDownloadOutcome.NetworkBlocked),
        };
        catalog.WithModel(new FakeSpeechModel("model-1"), SpeechModelState.Downloaded, isUpdateAvailable: true);
        using var context = Context.Create(["download", "model-1"]);
        var originalError = Console.Error;
        using var errorWriter = new StringWriter();
        Console.SetError(errorWriter);

        // Act
        try
        {
            await DownloadCommand.RunAsync(context, catalog, CancellationToken.None);
        }
        finally
        {
            Console.SetError(originalError);
        }

        // Assert
        var error = errorWriter.ToString();
        Assert.Contains("Model 'model-1' failed to update", error);
        Assert.Contains("remains usable", error);
        Assert.Equal(1, context.ExitCode);
        Assert.True(catalog.Enumerate().Single().IsUpdateAvailable);
    }
}
