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
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;

namespace DemaConsulting.Speech.Cli.Commands.AnalysisCommandSubsystem;

/// <summary>
///     Implements the <c>analyze</c> subcommand: runs the English text analyzer over text (supplied via
///     <c>--text</c>, <c>--file</c>, or piped stdin) and prints how it is spoken, optionally with an explanation
///     of every decision (<c>--explain</c>): which idea and rule of the normalizer produced each spoken form, and
///     why each heteronym word has its reading.
/// </summary>
/// <remarks>
///     <para>
///     The command needs no model, no network and no audio device. The explanation comes from the Text.En library's
///     internal explain API, which this tool reaches through <c>InternalsVisibleTo</c>; the libraries' public API is
///     not widened for it.
///     </para>
///     <para>
///     A pronunciation override is not a normalization span, so the printed spoken text is the analyzer's
///     normalization applied to the text; the command supplies no overrides.
///     </para>
/// </remarks>
internal static class AnalyzeCommand
{
    /// <summary>The flag that supplies the text on the command line.</summary>
    private const string TextFlag = "--text";

    /// <summary>The flag that names a text file.</summary>
    private const string FileFlag = "--file";

    /// <summary>The flag that adds the explanation to the output.</summary>
    private const string ExplainFlag = "--explain";

    /// <summary>The flag that sets the culture whose date order reads an ambiguous numeric date.</summary>
    private const string CultureFlag = "--culture";

    /// <summary>The text printed under a section that has no entry.</summary>
    private const string NoneText = "(none)";

    /// <summary>
    ///     The option tokens <c>analyze</c> recognizes; one of these in value position means the
    ///     preceding flag's value is missing.
    /// </summary>
    private static readonly HashSet<string> KnownOptions = new(StringComparer.Ordinal)
    {
        TextFlag, FileFlag, ExplainFlag, CultureFlag
    };

    /// <summary>
    ///     Runs the <c>analyze</c> subcommand with the real English text analyzer, wiring <c>Ctrl+C</c> to
    ///     cooperative cancellation for the duration of the call.
    /// </summary>
    /// <param name="context">The invocation context. Must not be null.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown for any usage error: unsupported flag, missing flag value, conflicting or missing text source, empty text or unknown culture.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the <c>--file</c> text file cannot be read.</exception>
    public static void Run(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);

        using var cancellationSource = new CancellationTokenSource();
        using var cancelRegistration = ConsoleCancellation.Register(cancellationSource);
        Run(context, cancellationSource.Token);
    }

    /// <summary>
    ///     Runs the <c>analyze</c> subcommand's text-source resolution, analysis and output, with seams for unit
    ///     testing without a real console.
    /// </summary>
    /// <param name="context">The invocation context. Must not be null.</param>
    /// <param name="cancellationToken">A token that, when canceled, aborts the analysis.</param>
    /// <param name="isInputRedirected">
    ///     Optional seam reporting whether standard input is redirected; defaults to the console's own state.
    /// </param>
    /// <param name="standardInput">
    ///     Optional seam supplying the piped text when standard input is redirected; defaults to the console's
    ///     standard input.
    /// </param>
    /// <param name="analyzerFactory">
    ///     Optional seam creating the analyzer from the options the command derived (the culture); defaults to
    ///     <see cref="EnglishTextAnalyzer"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown for any usage error: unsupported flag, missing flag value, conflicting or missing text source, empty text or unknown culture.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the <c>--file</c> text file cannot be read.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    internal static void Run(
        Context context,
        CancellationToken cancellationToken,
        Func<bool>? isInputRedirected = null,
        TextReader? standardInput = null,
        Func<EnglishTextAnalyzerOptions, EnglishTextAnalyzer>? analyzerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        var options = ParseArguments(context.CommandArgs);

        // Text-source and culture errors are cheap input mistakes: report them before the analyzer is built.
        var text = ResolveText(options, isInputRedirected ?? (() => Console.IsInputRedirected), standardInput, cancellationToken);
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException(
                "analyze requires non-empty text; the supplied text is empty or whitespace only.",
                nameof(context));
        }

        // Only --explain needs the part-of-speech and heteronym work; the plain spoken text needs the normalization alone
        var analyzerOptions = new EnglishTextAnalyzerOptions
        {
            Culture = ResolveCulture(options.Culture),
            Annotations = options.Explain
                ? TextEnAnnotationSelection.PartOfSpeech | TextEnAnnotationSelection.Normalization | TextEnAnnotationSelection.Reading
                : TextEnAnnotationSelection.Normalization,
        };

        var analyzer = analyzerFactory is null ? new EnglishTextAnalyzer(analyzerOptions) : analyzerFactory(analyzerOptions);
        var explanation = analyzer.Explain(text, cancellationToken);

        context.WriteLine(explanation.SpokenText.Trim());
        if (options.Explain)
        {
            WriteExplanation(context, explanation);
        }
    }

    /// <summary>
    ///     Parses <c>analyze</c>'s own arguments: <c>--text</c>, <c>--file</c>, <c>--explain</c> and <c>--culture</c>.
    /// </summary>
    /// <param name="args">The command's arguments.</param>
    /// <returns>The parsed flags.</returns>
    /// <exception cref="ArgumentException">Thrown when a flag's value is missing or an unsupported argument is given.</exception>
    internal static AnalyzeOptions ParseArguments(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        string? text = null;
        string? filePath = null;
        string? culture = null;
        var explain = false;

        var index = 0;
        while (index < args.Count)
        {
            var arg = args[index++];
            switch (arg)
            {
                case TextFlag:
                    text = RequireValue(args, ref index, TextFlag);
                    break;

                case FileFlag:
                    filePath = RequireValue(args, ref index, FileFlag);
                    break;

                case CultureFlag:
                    culture = RequireValue(args, ref index, CultureFlag);
                    break;

                case ExplainFlag:
                    explain = true;
                    break;

                default:
                    throw new ArgumentException($"Unsupported argument '{arg}' for 'analyze'.", nameof(args));
            }
        }

        return new AnalyzeOptions(text, filePath, explain, culture);
    }

    /// <summary>
    ///     Gets the value following a flag, throwing a clean <see cref="ArgumentException"/> when
    ///     none was supplied.
    /// </summary>
    private static string RequireValue(IReadOnlyList<string> args, ref int index, string flag)
    {
        if (index >= args.Count || KnownOptions.Contains(args[index]))
        {
            throw new ArgumentException($"{flag} requires a value.", nameof(args));
        }

        return args[index++];
    }

    /// <summary>
    ///     Resolves the text to analyze from exactly one of <c>--text</c>, <c>--file</c>, or a redirected
    ///     stdin stream.
    /// </summary>
    /// <param name="options">The parsed <c>analyze</c> flags.</param>
    /// <param name="isInputRedirected">Reports whether standard input is redirected.</param>
    /// <param name="standardInput">The piped-text reader, or <see langword="null"/> for the console's input.</param>
    /// <param name="cancellationToken">A token that stops the wait for piped input.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when more than one text source was given, or when none was given and stdin is not redirected.
    /// </exception>
    /// <exception cref="InvalidOperationException">Thrown when the text file cannot be read.</exception>
    private static string ResolveText(AnalyzeOptions options, Func<bool> isInputRedirected, TextReader? standardInput, CancellationToken cancellationToken)
    {
        if (options.Text is not null && options.FilePath is not null)
        {
            throw new ArgumentException(
                "analyze accepts only one of --text or --file, not both.",
                nameof(options));
        }

        if (options.Text is not null)
        {
            return options.Text;
        }

        if (options.FilePath is not null)
        {
            try
            {
                return File.ReadAllText(options.FilePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException($"Cannot read the text file '{options.FilePath}': {ex.Message}", ex);
            }
        }

        if (!isInputRedirected())
        {
            throw new ArgumentException(
                "analyze requires text from --text, --file, or piped stdin.",
                nameof(options));
        }

        // A blocking ReadToEnd would ignore Ctrl+C until the pipe closes: read asynchronously and stop waiting when canceled
        return (standardInput ?? Console.In).ReadToEndAsync(cancellationToken).WaitAsync(cancellationToken).GetAwaiter().GetResult();
    }

    /// <summary>
    ///     Resolves the <c>--culture</c> value to a culture.
    /// </summary>
    /// <param name="name">The culture name, or <see langword="null"/> when <c>--culture</c> was not given.</param>
    /// <returns>The culture, or <see langword="null"/> for the analyzer's default (the current culture).</returns>
    /// <exception cref="ArgumentException">Thrown when the name is not a known culture.</exception>
    private static CultureInfo? ResolveCulture(string? name)
    {
        if (name is null)
        {
            return null;
        }

        try
        {
            return CultureInfo.GetCultureInfo(name);
        }
        catch (CultureNotFoundException ex)
        {
            throw new ArgumentException($"Unknown culture '{name}' for --culture.", nameof(name), ex);
        }
    }

    /// <summary>
    ///     Writes the <c>Normalizations</c> and <c>Readings</c> sections of an explanation.
    /// </summary>
    /// <param name="context">The context for output.</param>
    /// <param name="explanation">The explanation to write.</param>
    private static void WriteExplanation(Context context, AnalysisExplanation explanation)
    {
        context.WriteLine("");
        context.WriteLine("Normalizations");
        if (explanation.Spans.Count == 0)
        {
            context.WriteLine($"  {NoneText}");
        }

        foreach (var span in explanation.Spans)
        {
            var idea = span.IdeaId.Length == 0 ? "-" : span.IdeaId;
            var rule = span.RuleId.Length == 0 ? "-" : span.RuleId;
            context.WriteLine($"  {span.Source} -> {span.Spoken.Trim()}  [idea {idea}, rule {rule}, kind {span.Kind}]");
        }

        context.WriteLine("");
        context.WriteLine("Readings");
        if (explanation.Readings.Count == 0)
        {
            context.WriteLine($"  {NoneText}");
        }

        foreach (var reading in explanation.Readings)
        {
            WriteReading(context, reading);
        }
    }

    /// <summary>
    ///     Writes the block of one heteronym word: its reading and confidence, the runner-up and margin, and the
    ///     terms that made the margin.
    /// </summary>
    /// <param name="context">The context for output.</param>
    /// <param name="reading">The reading to write.</param>
    private static void WriteReading(Context context, ReadingExplanation reading)
    {
        var confidence = reading.Confidence.ToString("0.000", CultureInfo.InvariantCulture);
        context.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {reading.Token} (offset {reading.Start}) -> {reading.ReadingId}  [confidence {confidence}]"));
        if (reading.Origin == ReadingOrigin.SingleCandidate)
        {
            context.WriteLine("    the form has one reading; no decision was needed");
            return;
        }

        if (reading.Origin == ReadingOrigin.Override)
        {
            context.WriteLine("    the reading was set by a pronunciation override");
            return;
        }

        context.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    runner-up {reading.RunnerUpId}, margin {reading.Margin} (score scale {reading.ScoreScale:0.###})"));
        foreach (var term in reading.Terms)
        {
            var kind = term.Kind?.ToString() ?? "Other";
            context.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    {kind}: {term.Name} = {term.Score:+0;-0;0}"));
        }
    }

    /// <summary>The parsed <c>analyze</c> flags.</summary>
    /// <param name="Text">The text supplied via <c>--text</c>, or <see langword="null"/>.</param>
    /// <param name="FilePath">The file path supplied via <c>--file</c>, or <see langword="null"/>.</param>
    /// <param name="Explain">Whether <c>--explain</c> was given.</param>
    /// <param name="Culture">The culture name supplied via <c>--culture</c>, or <see langword="null"/>.</param>
    internal sealed record AnalyzeOptions(string? Text, string? FilePath, bool Explain, string? Culture);
}
