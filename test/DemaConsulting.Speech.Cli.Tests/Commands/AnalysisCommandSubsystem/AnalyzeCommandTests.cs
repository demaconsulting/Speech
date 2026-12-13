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

using System.Globalization;
using DemaConsulting.Speech.Cli.Cli;
using DemaConsulting.Speech.Cli.Commands.AnalysisCommandSubsystem;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;

namespace DemaConsulting.Speech.Cli.Tests.Commands.AnalysisCommandSubsystem;

/// <summary>
///     Unit tests for <see cref="AnalyzeCommand"/>, running the real English text analyzer (it needs no model
///     download, network access or audio hardware) with the console and standard input simulated, so every
///     scenario is deterministic.
/// </summary>
[Collection("Sequential")]
public sealed class AnalyzeCommandTests
{
    /// <summary>A sentence whose abbreviation is spoken as a word and whose period does not end it.</summary>
    private const string TitleSentence = "Dr. Smith lives here.";

    /// <summary>The spoken form of <see cref="TitleSentence"/>.</summary>
    private const string TitleSentenceSpoken = "Doctor Smith lives here.";

    /// <summary>
    ///     Runs the <c>analyze</c> command with a simulated console and returns what it printed.
    /// </summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="inputRedirected">Whether standard input is simulated as redirected.</param>
    /// <param name="standardInput">The simulated piped text, or <see langword="null"/>.</param>
    /// <param name="analyzerFactory">The analyzer seam, or <see langword="null"/> for the real analyzer.</param>
    /// <returns>Everything written to standard output.</returns>
    private static string RunAnalyze(
        string[] args,
        bool inputRedirected = false,
        TextReader? standardInput = null,
        Func<EnglishTextAnalyzerOptions, EnglishTextAnalyzer>? analyzerFactory = null)
    {
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["analyze", .. args]);

            AnalyzeCommand.Run(context, CancellationToken.None, () => inputRedirected, standardInput, analyzerFactory);

            Assert.Equal(0, context.ExitCode);
            return writer.ToString();
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>A reader whose read never completes, like a pipe that stays open.</summary>
    private sealed class OpenPipeReader : TextReader
    {
        /// <inheritdoc />
        public override Task<string> ReadToEndAsync(CancellationToken cancellationToken) => new TaskCompletionSource<string>().Task;
    }

    /// <summary>Test that Ctrl+C (a canceled token) stops the wait for piped input that never ends.</summary>
    [Fact]
    public void AnalyzeCommand_Run_StdinThatNeverEnds_StopsWhenCanceled()
    {
        // Arrange
        using var context = Context.Create(["analyze"]);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        using var input = new OpenPipeReader();

        // Act / Assert
        Assert.ThrowsAny<OperationCanceledException>(() => AnalyzeCommand.Run(context, cancellation.Token, () => true, input));
    }

    /// <summary>Test that the plain spoken text selects the normalization alone, and --explain keeps the full selection.</summary>
    /// <param name="explain">Whether --explain is given.</param>
    /// <param name="expected">The expected annotation selection.</param>
    [Theory]
    [InlineData(false, TextEnAnnotationSelection.Normalization)]
    [InlineData(true, TextEnAnnotationSelection.PartOfSpeech | TextEnAnnotationSelection.Normalization | TextEnAnnotationSelection.Reading)]
    public void AnalyzeCommand_Run_ExplainFlag_DecidesTheAnnotationSelection(bool explain, TextEnAnnotationSelection expected)
    {
        // Arrange
        EnglishTextAnalyzerOptions? seen = null;
        string[] args = explain ? ["--text", "Hi.", "--explain"] : ["--text", "Hi."];

        // Act
        RunAnalyze(args, analyzerFactory: options =>
        {
            seen = options;
            return new EnglishTextAnalyzer(options);
        });

        // Assert
        Assert.NotNull(seen);
        Assert.Equal(expected, seen.Annotations);
    }

    // --- ParseArguments ---

    /// <summary>Test that --text parses into the options.</summary>
    [Fact]
    public void AnalyzeCommand_ParseArguments_TextFlag_ParsesText()
    {
        // Arrange
        string[] args = ["--text", "hello world"];

        // Act
        var options = AnalyzeCommand.ParseArguments(args);

        // Assert
        Assert.Equal("hello world", options.Text);
        Assert.Null(options.FilePath);
        Assert.False(options.Explain);
        Assert.Null(options.Culture);
    }

    /// <summary>Test that --file, --explain and --culture parse into the options.</summary>
    [Fact]
    public void AnalyzeCommand_ParseArguments_FileExplainAndCulture_ParsesEach()
    {
        // Arrange
        string[] args = ["--file", "in.txt", "--explain", "--culture", "en-GB"];

        // Act
        var options = AnalyzeCommand.ParseArguments(args);

        // Assert
        Assert.Null(options.Text);
        Assert.Equal("in.txt", options.FilePath);
        Assert.True(options.Explain);
        Assert.Equal("en-GB", options.Culture);
    }

    /// <summary>Test that an unsupported argument throws and names the argument.</summary>
    [Fact]
    public void AnalyzeCommand_ParseArguments_UnsupportedArgument_ThrowsArgumentException()
    {
        // Arrange
        string[] args = ["--text", "hi", "--bogus"];

        // Act
        var exception = Assert.Throws<ArgumentException>(() => AnalyzeCommand.ParseArguments(args));

        // Assert
        Assert.Contains("--bogus", exception.Message);
        Assert.Contains("'analyze'", exception.Message);
    }

    /// <summary>Test that a value-taking flag at the end of the arguments is reported as missing its value.</summary>
    [Theory]
    [InlineData("--text")]
    [InlineData("--file")]
    [InlineData("--culture")]
    public void AnalyzeCommand_ParseArguments_ValueFlagAtEndOfArgs_ThrowsArgumentException(string flag)
    {
        // Arrange
        string[] args = [flag];

        // Act
        var exception = Assert.Throws<ArgumentException>(() => AnalyzeCommand.ParseArguments(args));

        // Assert
        Assert.Contains($"{flag} requires a value", exception.Message);
    }

    /// <summary>Test that a value-taking flag directly followed by another recognized option is reported as missing its value.</summary>
    [Theory]
    [InlineData("--text")]
    [InlineData("--file")]
    [InlineData("--culture")]
    public void AnalyzeCommand_ParseArguments_ValueFlagFollowedByRecognizedOption_ThrowsArgumentException(string flag)
    {
        // Arrange
        string[] args = [flag, "--explain"];

        // Act
        var exception = Assert.Throws<ArgumentException>(() => AnalyzeCommand.ParseArguments(args));

        // Assert
        Assert.Contains($"{flag} requires a value", exception.Message);
    }

    // --- Run: text sources ---

    /// <summary>Test that --text prints the spoken text.</summary>
    [Fact]
    public void AnalyzeCommand_Run_TextSource_PrintsSpokenText()
    {
        // Act
        var output = RunAnalyze(["--text", TitleSentence]);

        // Assert
        Assert.Equal(TitleSentenceSpoken, output.Trim());
    }

    /// <summary>Test that the public entry point, which wires Ctrl+C itself, prints the spoken text.</summary>
    [Fact]
    public void AnalyzeCommand_Run_PublicOverload_PrintsSpokenText()
    {
        // Arrange
        var originalOut = Console.Out;
        try
        {
            using var writer = new StringWriter();
            Console.SetOut(writer);
            using var context = Context.Create(["analyze", "--text", TitleSentence]);

            // Act
            AnalyzeCommand.Run(context);

            // Assert
            Assert.Equal(TitleSentenceSpoken, writer.ToString().Trim());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    /// <summary>Test that --file reads the text from the file.</summary>
    [Fact]
    public void AnalyzeCommand_Run_FileSource_PrintsSpokenText()
    {
        // Arrange
        var path = Path.Join(Path.GetTempPath(), $"DemaConsulting.Speech.Cli.Tests.{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, TitleSentence + Environment.NewLine);
        try
        {
            // Act
            var output = RunAnalyze(["--file", path]);

            // Assert
            Assert.Equal(TitleSentenceSpoken, output.Trim());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Test that piped standard input is read when neither --text nor --file is given.</summary>
    [Fact]
    public void AnalyzeCommand_Run_PipedStdin_PrintsSpokenText()
    {
        // Act
        using var input = new StringReader(TitleSentence + Environment.NewLine);
        var output = RunAnalyze([], inputRedirected: true, standardInput: input);

        // Assert
        Assert.Equal(TitleSentenceSpoken, output.Trim());
    }

    /// <summary>Test that supplying both --text and --file is a usage error naming both flags.</summary>
    [Fact]
    public void AnalyzeCommand_Run_TextAndFile_ThrowsArgumentException()
    {
        // Arrange
        using var context = Context.Create(["analyze", "--text", "hi", "--file", "in.txt"]);

        // Act
        var exception = Assert.Throws<ArgumentException>(() => AnalyzeCommand.Run(context, CancellationToken.None, () => false));

        // Assert
        Assert.Contains("--text", exception.Message);
        Assert.Contains("--file", exception.Message);
    }

    /// <summary>Test that no text source and no piped input is a usage error naming the accepted sources.</summary>
    [Fact]
    public void AnalyzeCommand_Run_NoTextSourceAndNoPipedInput_ThrowsArgumentException()
    {
        // Arrange
        using var context = Context.Create(["analyze"]);

        // Act
        var exception = Assert.Throws<ArgumentException>(() => AnalyzeCommand.Run(context, CancellationToken.None, () => false, TextReader.Null));

        // Assert
        Assert.Contains("--text, --file, or piped stdin", exception.Message);
    }

    /// <summary>Test that empty piped input is a usage error, like empty text for the other text commands.</summary>
    [Fact]
    public void AnalyzeCommand_Run_EmptyPipedInput_ThrowsArgumentException()
    {
        // Arrange
        using var context = Context.Create(["analyze"]);

        // Act
        using var input = new StringReader("   ");
        var exception = Assert.Throws<ArgumentException>(() => AnalyzeCommand.Run(context, CancellationToken.None, () => true, input));

        // Assert
        Assert.Contains("non-empty text", exception.Message);
    }

    /// <summary>Test that a text file that cannot be read is reported as an operator error naming the file.</summary>
    [Fact]
    public void AnalyzeCommand_Run_MissingFile_ThrowsInvalidOperationException()
    {
        // Arrange
        var path = Path.Join(Path.GetTempPath(), $"DemaConsulting.Speech.Cli.Tests.{Guid.NewGuid():N}.missing.txt");
        using var context = Context.Create(["analyze", "--file", path]);

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => AnalyzeCommand.Run(context, CancellationToken.None, () => false));

        // Assert
        Assert.Contains("Cannot read the text file", exception.Message);
    }

    /// <summary>Test that an unsupported option is a usage error.</summary>
    [Fact]
    public void AnalyzeCommand_Run_UnknownOption_ThrowsArgumentException()
    {
        // Arrange
        using var context = Context.Create(["analyze", "--text", "hi", "--bogus"]);

        // Act
        var exception = Assert.Throws<ArgumentException>(() => AnalyzeCommand.Run(context, CancellationToken.None));

        // Assert
        Assert.Contains("--bogus", exception.Message);
    }

    /// <summary>Test that a null context is rejected.</summary>
    [Fact]
    public void AnalyzeCommand_Run_NullContext_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => AnalyzeCommand.Run(null!));
    }

    /// <summary>Test that a canceled token cancels the analysis.</summary>
    [Fact]
    public void AnalyzeCommand_Run_CanceledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        using var context = Context.Create(["analyze", "--text", TitleSentence]);

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => AnalyzeCommand.Run(context, new CancellationToken(canceled: true)));
    }

    // --- Run: --explain ---

    /// <summary>Test that without --explain neither section is printed.</summary>
    [Fact]
    public void AnalyzeCommand_Run_WithoutExplain_PrintsNoSections()
    {
        // Act
        var output = RunAnalyze(["--text", TitleSentence]);

        // Assert
        Assert.DoesNotContain("Normalizations", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Readings", output, StringComparison.Ordinal);
    }

    /// <summary>Test that --explain prints the spoken text, a Normalizations line with the idea and rule of each span, and a Readings block for each heteronym word.</summary>
    [Fact]
    public void AnalyzeCommand_Run_Explain_PrintsSpokenTextNormalizationsAndReadings()
    {
        // Act
        var output = RunAnalyze(["--text", "Dr. Smith lives here. I want to record a record.", "--explain"]);

        // Assert: the spoken text comes first, then the two sections in order
        var lines = output.Split(["\r\n", "\n"], StringSplitOptions.None);
        Assert.StartsWith("Doctor Smith lives here.", lines[0], StringComparison.Ordinal);
        var normalizations = output.IndexOf("Normalizations", StringComparison.Ordinal);
        var readings = output.IndexOf("Readings", StringComparison.Ordinal);
        Assert.InRange(normalizations, 1, readings - 1);

        // Assert: a span line names the source, the spoken form, the idea, the rule and the kind exactly as recorded
        Assert.Matches(@"(?m)^  Dr\. -> Doctor  \[idea I-\d{2}, rule (T-\d{2}\.\S+|P-\d{2}|D-0), kind \w+\]\s*$", output);

        // Assert: both heteronym words get a block with the chosen reading, the confidence, the runner-up and the margin
        Assert.Matches(@"(?m)^  record \(offset \d+\) -> record\.(verb|noun)  \[confidence [01]\.\d{3}\]\s*$", output);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(output, @"(?m)^    runner-up record\.(verb|noun), margin \d+ \(score scale [\d.]+\)\s*$"));
        Assert.DoesNotContain("(none)", output, StringComparison.Ordinal);
    }

    /// <summary>Test that --explain prints (none) under a section that has no entry.</summary>
    [Fact]
    public void AnalyzeCommand_Run_ExplainWithoutSpansOrHeteronyms_PrintsNoneUnderBothSections()
    {
        // Act
        var output = RunAnalyze(["--text", "The cat sat on the mat.", "--explain"]);

        // Assert
        Assert.Matches(@"Normalizations\s+\(none\)\s+Readings\s+\(none\)", output);
    }

    // --- Run: --culture ---

    /// <summary>Test that --culture reaches the analyzer as an explicit culture, and that its absence leaves the culture to the analyzer's default.</summary>
    [Fact]
    public void AnalyzeCommand_Run_CultureFlag_PassesTheCultureToTheAnalyzer()
    {
        // Arrange
        EnglishTextAnalyzerOptions? withFlag = null;
        EnglishTextAnalyzerOptions? withoutFlag = null;

        // Act: the invariant culture has the empty name and needs no globalization data
        RunAnalyze(
            ["--text", "Hi.", "--culture", string.Empty],
            analyzerFactory: options =>
            {
                withFlag = options;
                return new EnglishTextAnalyzer(options);
            });
        RunAnalyze(
            ["--text", "Hi."],
            analyzerFactory: options =>
            {
                withoutFlag = options;
                return new EnglishTextAnalyzer(options);
            });

        // Assert
        Assert.NotNull(withFlag);
        Assert.NotNull(withFlag.Culture);
        Assert.Equal(CultureInfo.InvariantCulture.Name, withFlag.Culture.Name);
        Assert.NotNull(withoutFlag);
        Assert.Null(withoutFlag.Culture);
    }

    /// <summary>Test that --culture decides the day/month order of an ambiguous numeric date (skipped when the runtime has no en-GB or en-US data).</summary>
    [Fact]
    public void AnalyzeCommand_Run_CultureFlag_DecidesTheDateOrder()
    {
        // Arrange
        try
        {
            Assert.SkipUnless(
                CultureInfo.GetCultureInfo("en-GB").DateTimeFormat.ShortDatePattern.StartsWith("dd", StringComparison.Ordinal)
                && CultureInfo.GetCultureInfo("en-US").DateTimeFormat.ShortDatePattern.StartsWith('M'),
                "The globalization data of this runtime does not carry the en-GB and en-US date patterns.");
        }
        catch (CultureNotFoundException)
        {
            Assert.Skip("The en-GB and en-US cultures are not available in this environment.");
        }

        // Act
        var british = RunAnalyze(["--text", "Pay by 07/12/2026.", "--culture", "en-GB"]);
        var american = RunAnalyze(["--text", "Pay by 07/12/2026.", "--culture", "en-US"]);

        // Assert
        Assert.Contains("the seventh of December twenty twenty six", british, StringComparison.Ordinal);
        Assert.Contains("July twelfth twenty twenty six", american, StringComparison.Ordinal);
    }

    /// <summary>Test that an unknown culture name is a usage error naming the culture.</summary>
    [Fact]
    public void AnalyzeCommand_Run_UnknownCulture_ThrowsArgumentException()
    {
        // Arrange
        using var context = Context.Create(["analyze", "--text", "hi", "--culture", "not a culture!"]);

        // Act
        var exception = Assert.Throws<ArgumentException>(() => AnalyzeCommand.Run(context, CancellationToken.None));

        // Assert
        Assert.Contains("Unknown culture 'not a culture!'", exception.Message);
    }
}
