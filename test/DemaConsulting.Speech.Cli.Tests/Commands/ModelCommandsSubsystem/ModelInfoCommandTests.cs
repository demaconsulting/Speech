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
///     Unit tests for <see cref="ModelInfoCommand"/>, using <see cref="FakeCliModelCatalog"/> so
///     every scenario runs deterministically with no real catalog or network access.
/// </summary>
[Collection("Sequential")]
public sealed class ModelInfoCommandTests
{
    /// <summary>
    ///     Test that a known model's identity, state, license, and audio-tag support are printed.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_KnownModel_PrintsIdentityAndState()
    {
        // Arrange
        var model = new FakeSpeechModel(
            "model-1",
            "Model One",
            SpeechModelRole.Synthesis,
            audioTagSupport: SpeechModelAudioTagSupport.Native,
            licenseName: "Apache-2.0",
            licenseUrl: new Uri("https://example.test/license"));
        var catalog = new FakeCliModelCatalog().WithModel(model, SpeechModelState.Downloaded);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["model-info", "model-1"]);

            // Act
            ModelInfoCommand.Run(context, catalog);

            // Assert
            var output = writer.ToString();
            Assert.Contains("Id: model-1", output);
            Assert.Contains("Display Name: Model One", output);
            Assert.Contains("Role: Synthesis", output);
            Assert.Contains("State: Downloaded", output);
            Assert.Contains("License: Apache-2.0 (https://example.test/license)", output);
            Assert.Contains("Audio Tag Support: Native", output);
            Assert.Contains("Parameters: (none)", output);
            Assert.Equal(0, context.ExitCode);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that a numeric parameter's min/max/step/default/unit are printed.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_NumericParameter_PrintsBounds()
    {
        // Arrange
        var parameter = new NumericParameter(
            "rate",
            "Speaking rate",
            "Controls how fast speech is spoken.",
            new NumericParameterBounds(0.5, 2.0, 0.1, 1.0),
            unit: "x");
        var model = new FakeSpeechModel("model-numeric", parameters: [parameter]);
        var catalog = new FakeCliModelCatalog().WithModel(model, SpeechModelState.NotDownloaded);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["model-info", "model-numeric"]);

            // Act
            ModelInfoCommand.Run(context, catalog);

            // Assert
            var output = writer.ToString();
            Assert.Contains("rate (Speaking rate)", output);
            Assert.Contains("Controls how fast speech is spoken.", output);
            Assert.Contains("min=0.5, max=2, step=0.1, default=1", output);
            Assert.Contains("x", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that a choice parameter's options and default are printed.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_ChoiceParameter_PrintsOptions()
    {
        // Arrange
        var parameter = new ChoiceParameter(
            "voice",
            "Voice",
            "Selects the voice.",
            [new ChoiceParameterOption("a", "Voice A"), new ChoiceParameterOption("b", "Voice B")],
            "a");
        var model = new FakeSpeechModel("model-choice", parameters: [parameter]);
        var catalog = new FakeCliModelCatalog().WithModel(model, SpeechModelState.NotDownloaded);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["model-info", "model-choice"]);

            // Act
            ModelInfoCommand.Run(context, catalog);

            // Assert
            var output = writer.ToString();
            Assert.Contains("voice (Voice)", output);
            Assert.Contains("a (Voice A)", output);
            Assert.Contains("b (Voice B)", output);
            Assert.Contains("default=a", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that a boolean parameter's default is printed.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_BooleanParameter_PrintsDefault()
    {
        // Arrange
        var parameter = new BooleanParameter("denoise", "Denoise", "Removes background noise.", true);
        var model = new FakeSpeechModel("model-bool", parameters: [parameter]);
        var catalog = new FakeCliModelCatalog().WithModel(model, SpeechModelState.NotDownloaded);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["model-info", "model-bool"]);

            // Act
            ModelInfoCommand.Run(context, catalog);

            // Assert
            var output = writer.ToString();
            Assert.Contains("denoise (Denoise)", output);
            Assert.Contains("Type: boolean, default=True", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that a numeric parameter's min/max/step/default are printed using invariant
    ///     culture formatting, regardless of the current thread's culture, so a comma-decimal
    ///     locale (e.g. <c>de-DE</c>) does not produce a locale-specific (and un-parseable-by-
    ///     -script) decimal separator.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_NumericParameter_CommaDecimalCulture_PrintsInvariantFormat()
    {
        // Arrange
        var parameter = new NumericParameter(
            "rate",
            "Speaking rate",
            "Controls how fast speech is spoken.",
            new NumericParameterBounds(0.5, 2.0, 0.1, 1.5));
        var model = new FakeSpeechModel("model-numeric", parameters: [parameter]);
        var catalog = new FakeCliModelCatalog().WithModel(model, SpeechModelState.NotDownloaded);
        var originalOut = Console.Out;
        var originalCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["model-info", "model-numeric"]);

            // Act
            ModelInfoCommand.Run(context, catalog);

            // Assert
            var output = writer.ToString();
            Assert.Contains("min=0.5, max=2, step=0.1, default=1.5", output);
            Assert.DoesNotContain("0,5", output);
            Assert.DoesNotContain("1,5", output);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = originalCulture;
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that an unknown model id throws a clean <see cref="ArgumentException"/> naming
    ///     the id and pointing at <c>list-models</c>.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_UnknownModelId_ThrowsArgumentException()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog();
        using var context = Context.Create(["model-info", "does-not-exist"]);

        // Act & Assert
        var ex = Assert.Throws<ArgumentException>(() => ModelInfoCommand.Run(context, catalog));
        Assert.Contains("Unknown model id 'does-not-exist'", ex.Message);
        Assert.Contains("list-models", ex.Message);
        Assert.Null(ex.ParamName);
    }

    /// <summary>
    ///     Test that omitting the required <c>&lt;modelId&gt;</c> argument throws.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_MissingModelIdArgument_ThrowsArgumentException()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog();
        using var context = Context.Create(["model-info"]);

        // Act & Assert
        var ex = Assert.Throws<ArgumentException>(() => ModelInfoCommand.Run(context, catalog));
        Assert.Contains("model-info requires a <modelId> argument.", ex.Message);
        Assert.Null(ex.ParamName);
    }

    /// <summary>
    ///     Test that a second, unsupported positional argument throws and the message names the argument.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_ExtraArgument_ThrowsArgumentException()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog();
        using var context = Context.Create(["model-info", "model-1", "extra"]);

        // Act & Assert
        var ex = Assert.Throws<ArgumentException>(() => ModelInfoCommand.Run(context, catalog));
        Assert.Contains("Unsupported argument 'extra' for 'model-info'.", ex.Message);
        Assert.Null(ex.ParamName);
    }

    /// <summary>
    ///     Test that a model without a license URL prints the license name alone, with no URL or
    ///     empty parentheses.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_NoLicenseUrl_PrintsLicenseNameWithoutUrl()
    {
        // Arrange
        var model = new FakeSpeechModel("model-nolicense", licenseName: "MIT", licenseUrl: null);
        var catalog = new FakeCliModelCatalog().WithModel(model, SpeechModelState.NotDownloaded);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["model-info", "model-nolicense"]);

            // Act
            ModelInfoCommand.Run(context, catalog);

            // Assert
            var lines = writer.ToString().Split('\n').Select(line => line.TrimEnd('\r')).ToList();
            Assert.Contains("License: MIT", lines);
            Assert.DoesNotContain("(", lines.Single(line => line.StartsWith("License:", StringComparison.Ordinal)));
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that a null context is rejected.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_NullContext_ThrowsArgumentNullException()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => ModelInfoCommand.Run(null!, catalog));
    }

    /// <summary>
    ///     Test that a null catalog is rejected.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_NullCatalog_ThrowsArgumentNullException()
    {
        // Arrange
        using var context = Context.Create(["model-info", "model-1"]);

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => ModelInfoCommand.Run(context, null!));
    }

    /// <summary>
    ///     Test that a model with an update available shows the annotated state and both the
    ///     installed and current bundle names.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_UpdateAvailable_PrintsInstalledAndCurrentBundle()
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
            using var context = Context.Create(["model-info", "model-1"]);

            // Act
            ModelInfoCommand.Run(context, catalog);

            // Assert
            var output = writer.ToString();
            Assert.Contains("State: Downloaded (update available)", output);
            Assert.Contains("Installed Bundle: bundle-b1", output);
            Assert.Contains("Current Bundle: bundle-b2", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that an up-to-date installed model prints its installed bundle but no current-bundle line.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_InstalledUpToDate_PrintsInstalledBundleOnly()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog().WithModel(
            new FakeSpeechModel("model-1"),
            SpeechModelState.Downloaded,
            isUpdateAvailable: false,
            installedBundles: ["bundle-b2"],
            currentBundles: ["bundle-b2"]);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["model-info", "model-1"]);

            // Act
            ModelInfoCommand.Run(context, catalog);

            // Assert
            var output = writer.ToString();
            Assert.Contains("State: Downloaded", output);
            Assert.DoesNotContain("update available", output);
            Assert.Contains("Installed Bundle: bundle-b2", output);
            Assert.DoesNotContain("Current Bundle:", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that a model that is not installed prints neither bundle line.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_NotInstalled_PrintsNoBundleLines()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog().WithModel(
            new FakeSpeechModel("model-1"),
            SpeechModelState.NotDownloaded,
            isUpdateAvailable: false,
            installedBundles: [],
            currentBundles: ["bundle-b2"]);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["model-info", "model-1"]);

            // Act
            ModelInfoCommand.Run(context, catalog);

            // Assert
            var output = writer.ToString();
            Assert.Contains("State: NotDownloaded", output);
            Assert.DoesNotContain("Installed Bundle:", output);
            Assert.DoesNotContain("Current Bundle:", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>
    ///     Test that a legacy install that records no bundle names (and has no update available)
    ///     prints its state without any bundle line.
    /// </summary>
    [Fact]
    public void ModelInfoCommand_Run_LegacyInstallWithoutBundleNames_PrintsNoBundleLines()
    {
        // Arrange
        var catalog = new FakeCliModelCatalog().WithModel(
            new FakeSpeechModel("model-1"),
            SpeechModelState.Downloaded,
            isUpdateAvailable: false,
            installedBundles: [],
            currentBundles: []);
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["model-info", "model-1"]);

            // Act
            ModelInfoCommand.Run(context, catalog);

            // Assert
            var output = writer.ToString();
            Assert.Contains("State: Downloaded", output);
            Assert.DoesNotContain("update available", output);
            Assert.DoesNotContain("Installed Bundle:", output);
            Assert.DoesNotContain("Current Bundle:", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }
}
