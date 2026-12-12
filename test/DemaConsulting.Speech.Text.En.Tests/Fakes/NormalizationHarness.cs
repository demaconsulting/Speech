using System.Globalization;
using System.Text;
using DemaConsulting.PartOfSpeech;
using DemaConsulting.Speech.SynthesisSubsystem;
using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.Fakes;

/// <summary>
///     One row of the golden normalization file: an input text and what the normalization must
///     make of it.
/// </summary>
/// <param name="Id">The row's identifier, quoted in every failure message.</param>
/// <param name="Input">The input text (placeholders as U+FFFC).</param>
/// <param name="Spoken">The text with every normalization applied.</param>
/// <param name="Sentences">The reconciled sentences, each trimmed, joined by U+00A6.</param>
/// <param name="Ambiguous">The expected number of ambiguous resolutions.</param>
/// <param name="Fallbacks">The expected number of numeric fallbacks; 0 for a file without that column.</param>
internal sealed record NormalizationCase(string Id, string Input, string Spoken, string Sentences, int Ambiguous, int Fallbacks = 0);

/// <summary>
///     One row of the override golden file: an input text and what the dictionary must make of it.
/// </summary>
/// <param name="Id">The row's identifier, quoted in every failure message.</param>
/// <param name="Input">The input text (placeholders as U+FFFC).</param>
/// <param name="Spoken">The text with every replacement (<c>en.norm</c> and <c>en.spell</c>) applied.</param>
/// <param name="Pronunciations">The expected pronunciation marks as <c>source=value</c>, in order; empty for none.</param>
/// <param name="Spelled">The expected source text of every spelled replacement, in order; empty for none.</param>
/// <param name="Applied">The expected number of overrides applied.</param>
/// <param name="Ignored">The expected number of overrides ignored.</param>
internal sealed record OverrideCase(string Id, string Input, string Spoken, IReadOnlyList<string> Pronunciations, IReadOnlyList<string> Spelled, int Applied, int Ignored);

/// <summary>
///     One piece of the full partition of a text into changed spans and untouched gaps.
/// </summary>
/// <param name="Start">The UTF-16 offset of the piece.</param>
/// <param name="Length">The piece's length in UTF-16 code units.</param>
/// <param name="Spoken">The spoken text of a changed span, or the source characters of an untouched gap.</param>
/// <param name="Kind">The kind of a changed span, or <see langword="null"/> for an untouched gap.</param>
internal readonly record struct AlignedSegment(int Start, int Length, string Spoken, NormalizationKind? Kind);

/// <summary>
///     Test helper that feeds the normalizer with the tokens the real tokenizer produces (no
///     tagger is involved), applies annotations independently of the production
///     <c>AlignedText</c> code, and reads the golden file.
/// </summary>
internal static class NormalizationHarness
{
    /// <summary>The separator that joins the sentences in the golden file.</summary>
    private const char SentenceSeparator = '\u00A6';

    /// <summary>The number of tab-separated columns of a golden file without the fallbacks column.</summary>
    private const int GoldenColumnCount = 6;

    /// <summary>The number of tab-separated columns of a golden file with the fallbacks column.</summary>
    private const int GoldenColumnCountWithFallbacks = 7;

    /// <summary>
    ///     Replaces every tag placeholder by a space, as the analyzer does before normalizing.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The same-length neutralized text.</returns>
    public static string Neutralize(string text) => text.Replace(TextAnalysisConventions.TagPlaceholder, ' ');

    /// <summary>
    ///     Builds a culture from the invariant culture with an explicit short date pattern, so a test of the day/month
    ///     order depends on neither the machine's culture nor the globalization data (ICU, NLS or invariant mode).
    /// </summary>
    /// <param name="shortDatePattern">The short date pattern, such as <c>dd/MM/yyyy</c>.</param>
    /// <returns>A writable culture whose <see cref="DateTimeFormatInfo.ShortDatePattern"/> is <paramref name="shortDatePattern"/>.</returns>
    public static CultureInfo CultureWithShortDatePattern(string shortDatePattern)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.DateTimeFormat.ShortDatePattern = shortDatePattern;
        return culture;
    }

    /// <summary>
    ///     Splits a text with the real tokenizer, exactly as the analyzer feeds the normalizer.
    /// </summary>
    /// <param name="neutralizedText">The text without placeholders.</param>
    /// <returns>The tokens of every sentence in order, the first of each sentence flagged.</returns>
    public static NormalizationToken[] Tokenize(string neutralizedText)
    {
        var tokens = new List<NormalizationToken>();
        foreach (var sentence in Tokenizer.Tokenize(neutralizedText))
        {
            for (var i = 0; i < sentence.Tokens.Count; i++)
            {
                tokens.Add(new NormalizationToken(sentence.Tokens[i].Start, sentence.Tokens[i].Length, i == 0));
            }
        }

        return [.. tokens];
    }

    /// <summary>
    ///     Normalizes a text with the default lexicons, over the real tokenizer's tokens.
    /// </summary>
    /// <param name="text">The text; placeholders are neutralized first.</param>
    /// <param name="classifyClitics">Whether to classify clitics.</param>
    /// <param name="directives">User override directives resolved to token indices; none when null.</param>
    /// <param name="dateOrder">The day/month order of an ambiguous numeric date; month first (the tests never depend on the machine's culture).</param>
    /// <returns>The aligned result over the neutralized text.</returns>
    public static AlignedText Normalize(string text, bool classifyClitics = false, TokenDirective[]? directives = null, DateFieldOrder dateOrder = DateFieldOrder.MonthFirst)
    {
        var neutralized = Neutralize(text);
        return TextNormalizer.Default.Normalize(neutralized, Tokenize(neutralized), classifyClitics, CancellationToken.None, directives, dateOrder);
    }

    /// <summary>
    ///     Normalizes a text with a given engine of the new normalizer, over the real tokenizer's tokens exactly as the analyzer
    ///     feeds the normalizer.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="text">The text; placeholders are neutralized first.</param>
    /// <param name="classifyClitics">Whether to classify clitics.</param>
    /// <param name="directives">User override directives resolved to token indices; none when null.</param>
    /// <param name="dateOrder">The day/month order of an ambiguous numeric date; month first by default.</param>
    /// <returns>The aligned result over the neutralized text.</returns>
    public static AlignedText NormalizeWith(NormalizationEngine engine, string text, bool classifyClitics = false, TokenDirective[]? directives = null, DateFieldOrder dateOrder = DateFieldOrder.MonthFirst)
    {
        var neutralized = Neutralize(text);
        return engine.Normalize(neutralized, Tokenize(neutralized), classifyClitics, CancellationToken.None, directives, dateOrder);
    }

    /// <summary>
    ///     Resolves a dictionary against a text with the real tokenizer and normalizes the text
    ///     with the resulting directives, exactly as the analyzer does.
    /// </summary>
    /// <param name="text">The text; placeholders are neutralized first.</param>
    /// <param name="overrides">The dictionary.</param>
    /// <returns>The aligned result over the neutralized text.</returns>
    public static AlignedText NormalizeWithOverrides(string text, DemaConsulting.Speech.Text.En.AnalysisSubsystem.PronunciationOverrides overrides)
    {
        var neutralized = Neutralize(text);
        var tokens = Tokenize(neutralized);
        var directives = overrides.Resolve(neutralized, tokens, CancellationToken.None);
        return TextNormalizer.Default.Normalize(neutralized, tokens, classifyClitics: false, CancellationToken.None, directives, DateFieldOrder.MonthFirst);
    }

    /// <summary>
    ///     Gets the tokenizer's sentence breaks for a text (the offset of the first token of every
    ///     sentence after the first).
    /// </summary>
    /// <param name="neutralizedText">The text without placeholders.</param>
    /// <returns>The ascending break offsets.</returns>
    public static List<int> TokenizerBreaks(string neutralizedText)
    {
        var breaks = new List<int>();
        var first = true;
        foreach (var sentence in Tokenizer.Tokenize(neutralizedText))
        {
            if (sentence.Tokens.Count == 0)
            {
                continue;
            }

            if (!first)
            {
                breaks.Add(sentence.Tokens[0].Start);
            }

            first = false;
        }

        return breaks;
    }

    /// <summary>
    ///     Splits a text at the reconciled breaks of a normalization and trims each piece.
    /// </summary>
    /// <param name="text">The (original) text.</param>
    /// <param name="breaks">The reconciled break offsets, ascending.</param>
    /// <returns>The trimmed, non-empty sentences joined by the golden file's separator.</returns>
    public static string JoinSentences(string text, IReadOnlyList<int> breaks)
    {
        var pieces = new List<string>();
        var start = 0;
        foreach (var offset in breaks)
        {
            pieces.Add(text[start..offset].Trim());
            start = offset;
        }

        pieces.Add(text[start..].Trim());
        return string.Join(SentenceSeparator, pieces.Where(piece => piece.Length > 0));
    }

    /// <summary>
    ///     Applies the replacement annotations (<c>en.norm</c> and <c>en.spell</c>) to a text the
    ///     way a backend would, without using any production alignment code: sort by start, copy
    ///     the gaps, insert each value.
    /// </summary>
    /// <param name="text">The text the annotations index.</param>
    /// <param name="annotations">The annotations; those of other kinds are ignored.</param>
    /// <returns>The spoken text.</returns>
    /// <exception cref="InvalidOperationException">Two replacement annotations overlap or one lies outside the text.</exception>
    public static string ApplyNormalizations(string text, IEnumerable<SegmentAnnotation> annotations)
    {
        var builder = new StringBuilder();
        var position = 0;
        foreach (var annotation in annotations.Where(a => a.Kind is "en.norm" or "en.spell").OrderBy(a => a.Start))
        {
            if (annotation.Start < position || annotation.End > text.Length)
            {
                throw new InvalidOperationException($"Annotation [{annotation.Start},{annotation.End}) overlaps or is out of range.");
            }

            builder.Append(text, position, annotation.Start - position);
            builder.Append(annotation.Value);
            position = annotation.End;
        }

        builder.Append(text, position, text.Length - position);
        return builder.ToString();
    }

    /// <summary>
    ///     Enumerates the full partition of a normalization: every changed span and every
    ///     untouched gap between them, in order, contiguous and covering the whole text.
    /// </summary>
    /// <param name="aligned">The normalization result.</param>
    /// <returns>The segments; empty for an empty text.</returns>
    public static IEnumerable<AlignedSegment> Segments(this AlignedText aligned)
    {
        var position = 0;
        foreach (var span in aligned.Spans)
        {
            if (span.Start > position)
            {
                yield return new AlignedSegment(position, span.Start - position, aligned.Source.Substring(position, span.Start - position), null);
            }

            yield return new AlignedSegment(span.Start, span.Length, span.Spoken, span.Kind);
            position = span.End;
        }

        if (position < aligned.Source.Length)
        {
            yield return new AlignedSegment(position, aligned.Source.Length - position, aligned.Source[position..], null);
        }
    }

    /// <summary>
    ///     Applies every span of a normalization: the text a backend would speak.
    /// </summary>
    /// <param name="aligned">The normalization result.</param>
    /// <returns>The source with each span replaced by its spoken text.</returns>
    public static string ApplySpokenForms(this AlignedText aligned)
    {
        var builder = new StringBuilder(aligned.Source.Length + 16);
        var position = 0;
        foreach (var span in aligned.Spans)
        {
            builder.Append(aligned.Source, position, span.Start - position);
            builder.Append(span.Spoken);
            position = span.End;
        }

        builder.Append(aligned.Source, position, aligned.Source.Length - position);
        return builder.ToString();
    }

    /// <summary>
    ///     Speaks a year-style number through the production writer API.
    /// </summary>
    /// <param name="digits">Exactly four ASCII digits.</param>
    /// <returns>The words.</returns>
    public static string Year(ReadOnlySpan<char> digits)
    {
        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        NumberVerbalizer.AppendYear(ref writer, digits);
        return writer.ToString();
    }

    /// <summary>
    ///     Speaks a decimal number through the production writer API.
    /// </summary>
    /// <param name="integerDigits">The digits before the point; may be empty.</param>
    /// <param name="fractionDigits">The digits after the point.</param>
    /// <returns>The words.</returns>
    public static string Decimal(ReadOnlySpan<char> integerDigits, ReadOnlySpan<char> fractionDigits)
    {
        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        NumberVerbalizer.AppendDecimal(ref writer, integerDigits, fractionDigits);
        return writer.ToString();
    }

    /// <summary>
    ///     Speaks a clock time through the production writer API.
    /// </summary>
    /// <param name="hour">One or two ASCII digits.</param>
    /// <param name="minute">Exactly two ASCII digits.</param>
    /// <param name="omitZeroMinute">Whether minute 00 is left out.</param>
    /// <returns>The words.</returns>
    public static string Clock(ReadOnlySpan<char> hour, ReadOnlySpan<char> minute, bool omitZeroMinute)
    {
        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        NumberVerbalizer.AppendClock(ref writer, hour, minute, omitZeroMinute);
        return writer.ToString();
    }

    /// <summary>
    ///     Speaks a calendar date through the production writer API.
    /// </summary>
    /// <param name="month">The month, 1 to 12.</param>
    /// <param name="day">The day, 1 to 31.</param>
    /// <param name="yearDigits">Two or four ASCII digits.</param>
    /// <returns>The words.</returns>
    public static string Date(int month, int day, ReadOnlySpan<char> yearDigits)
    {
        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        NumberVerbalizer.AppendDate(ref writer, month, day, yearDigits);
        return writer.ToString();
    }

    /// <summary>
    ///     Loads the sample override dictionary file (<c>TestData/overrides-dictionary.tsv</c>) next
    ///     to the test assembly.
    /// </summary>
    /// <returns>The parsed dictionary.</returns>
    public static DemaConsulting.Speech.Text.En.AnalysisSubsystem.PronunciationOverrides LoadSampleDictionary()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", "overrides-dictionary.tsv");
        return DemaConsulting.Speech.Text.En.AnalysisSubsystem.PronunciationOverrides.FromTsv(new StringReader(File.ReadAllText(path)));
    }

    /// <summary>
    ///     Reads the golden file next to the test assembly.
    /// </summary>
    /// <param name="fileName">The file name inside the <c>TestData</c> folder.</param>
    /// <returns>The rows in file order; the fallbacks column is optional (0 when the file has six columns).</returns>
    /// <exception cref="InvalidDataException">A row is malformed (the message names the line).</exception>
    public static IReadOnlyList<NormalizationCase> ReadCases(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", fileName);
        var cases = new List<NormalizationCase>();
        var columnCount = 0;
        var lineNumber = 0;
        foreach (var rawLine in File.ReadAllLines(path))
        {
            lineNumber++;
            if (rawLine.Length == 0 || rawLine[0] == '#')
            {
                continue;
            }

            var columns = rawLine.Split('\t');

            // The first data line is the header and fixes the column count of the file.
            if (columnCount == 0)
            {
                columnCount = columns.Length;
                if (columnCount is not (GoldenColumnCount or GoldenColumnCountWithFallbacks) || columns[0] != "id")
                {
                    throw new InvalidDataException($"{fileName} line {lineNumber}: the header must start with 'id' and have {GoldenColumnCount} or {GoldenColumnCountWithFallbacks} columns.");
                }

                continue;
            }

            if (columns.Length != columnCount)
            {
                throw new InvalidDataException($"{fileName} line {lineNumber}: expected {columnCount} columns, found {columns.Length}.");
            }

            cases.Add(new NormalizationCase(
                columns[0],
                Unescape(columns[1]),
                Unescape(columns[2]),
                Unescape(columns[3]),
                int.Parse(columns[4], CultureInfo.InvariantCulture),
                columnCount == GoldenColumnCountWithFallbacks ? int.Parse(columns[5], CultureInfo.InvariantCulture) : 0));
        }

        return cases;
    }

    /// <summary>
    ///     Reads the override golden file next to the test assembly.
    /// </summary>
    /// <param name="fileName">The file name inside the <c>TestData</c> folder.</param>
    /// <returns>The rows in file order.</returns>
    /// <exception cref="InvalidDataException">A row is malformed (the message names the line).</exception>
    public static IReadOnlyList<OverrideCase> ReadOverrideCases(string fileName)
    {
        const int columnCount = 8;
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", fileName);
        var cases = new List<OverrideCase>();
        var headerSeen = false;
        var lineNumber = 0;
        foreach (var rawLine in File.ReadAllLines(path))
        {
            lineNumber++;
            if (rawLine.Length == 0 || rawLine[0] == '#')
            {
                continue;
            }

            var columns = rawLine.Split('\t');
            if (columns.Length != columnCount)
            {
                throw new InvalidDataException($"{fileName} line {lineNumber}: expected {columnCount} columns, found {columns.Length}.");
            }

            if (!headerSeen)
            {
                headerSeen = true;
                continue;
            }

            cases.Add(new OverrideCase(
                columns[0],
                Unescape(columns[1]),
                Unescape(columns[2]),
                SplitList(columns[3]),
                SplitList(columns[4]),
                int.Parse(columns[5], CultureInfo.InvariantCulture),
                int.Parse(columns[6], CultureInfo.InvariantCulture)));
        }

        return cases;
    }

    /// <summary>
    ///     Splits a list cell of the override golden file at U+00A6; a lone hyphen is the empty list.
    /// </summary>
    /// <param name="cell">The cell text.</param>
    /// <returns>The items.</returns>
    private static string[] SplitList(string cell) => cell == "-" ? [] : cell.Split(SentenceSeparator);

    /// <summary>
    ///     Decodes the escapes of the golden file: <c>\t</c>, <c>\n</c>, <c>\r</c>,
    ///     <c>\uXXXX</c> and <c>\\</c>.
    /// </summary>
    /// <param name="cell">The cell text.</param>
    /// <returns>The decoded text.</returns>
    /// <exception cref="InvalidDataException">The cell holds an unknown or truncated escape.</exception>
    private static string Unescape(string cell)
    {
        var builder = new StringBuilder(cell.Length);
        var i = 0;
        while (i < cell.Length)
        {
            if (cell[i] != '\\')
            {
                builder.Append(cell[i]);
                i++;
                continue;
            }

            if (i + 1 >= cell.Length)
            {
                throw new InvalidDataException($"Dangling backslash in '{cell}'.");
            }

            var escape = cell[i + 1];
            i += 2;
            switch (escape)
            {
                case 't':
                    builder.Append('\t');
                    break;
                case 'n':
                    builder.Append('\n');
                    break;
                case 'r':
                    builder.Append('\r');
                    break;
                case '\\':
                    builder.Append('\\');
                    break;
                case 'u' when i + 4 <= cell.Length:
                    builder.Append((char)int.Parse(cell.AsSpan(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 4;
                    break;
                default:
                    throw new InvalidDataException($"Unknown escape '\\{escape}' in '{cell}'.");
            }
        }

        return builder.ToString();
    }
}
