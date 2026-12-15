using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Acceptance test of the normalization examples (<c>data/normalization-examples/examples.tsv</c>): the <c>ideal</c> column
///     is the specification, so the shipped normalizer must speak every input as its ideal (compared as speech: runs of plain
///     spaces count as one), except the rows listed in <c>known-deviations.tsv</c> (<c>id</c> and a one-line <c>reason</c>). The test
///     asserts exactly that set: every row that is not listed matches its ideal, and every listed row still deviates, so a stale
///     entry fails the test and tells the maintainer to remove it. The <c>current</c> column records what the shipped normalizer
///     speaks for every input; run the test once with the environment variable <c>SPEECH_UPDATE_EXAMPLES=1</c> to refresh it. A second,
///     opt-in test (<c>SPEECH_EXAMPLES_REPORT=1</c>) runs the normalizer over every row and writes a report for the developers.
/// </summary>
public sealed partial class NormalizationExamplesTests
{
    /// <summary>The environment variable that makes the test rewrite the <c>current</c> column.</summary>
    private const string UpdateVariable = "SPEECH_UPDATE_EXAMPLES";

    /// <summary>The environment variable that makes the report test run the new normalizer and write <c>artifacts/examples-report.tsv</c>.</summary>
    private const string ReportVariable = "SPEECH_EXAMPLES_REPORT";

    /// <summary>The name of the file, next to the examples file, that lists the rows allowed to deviate from their ideal.</summary>
    private const string KnownDeviationsFile = "known-deviations.tsv";

    /// <summary>The header of the known-deviations file.</summary>
    private const string KnownDeviationsHeader = "id\treason";

    /// <summary>The exact-match rate the normalizer aims at; reported in the failure message, never a failure by itself (the known-deviations file defines acceptance).</summary>
    private const double TargetMatchRate = 0.97;

    /// <summary>The path of the examples file below the repository root.</summary>
    private static readonly string[] ExamplesPath = ["data", "normalization-examples", "examples.tsv"];

    /// <summary>The header of the examples file.</summary>
    private static readonly string[] Header = ["id", "input", "ideal", "tags", "source", "status", "current", "note", "basis", "ideas"];

    /// <summary>The pattern of the ideas column: none, gap or the ids of the ideas of IDEAS.md joined with <c>+</c>.</summary>
    private static readonly Regex IdeasPattern = new(@"^(none|gap|I-\d\d(\+I-\d\d)*)$", RegexOptions.CultureInvariant);

    /// <summary>The pattern of a basis: agreed, resolved, judged or the ids of the decisions of CONVENTIONS.md (<c>Q8b</c>, <c>R56</c>) joined with <c>+</c>; the ids are checked against the file.</summary>
    private static readonly Regex BasisPattern = new(@"^(agreed|resolved|judged|convention:[QR][0-9]+b?(\+[QR][0-9]+b?)*)$", RegexOptions.CultureInvariant);

    /// <summary>The heading of a decision block of CONVENTIONS.md, such as <c>### R56: Title</c>.</summary>
    private static readonly Regex ConventionHeading = new(@"^### ([QR][0-9]+b?):", RegexOptions.CultureInvariant | RegexOptions.Multiline);

    /// <summary>The status values of the examples file.</summary>
    private static readonly string[] Statuses = ["test-labeled", "finding", "needs-label", "real-labeled", "model-authored", "generated"];

    /// <summary>
    ///     Proves the normalizer speaks every example input as its ideal, except exactly the rows of <c>known-deviations.tsv</c>
    ///     (and refreshes the <c>current</c> column when <c>SPEECH_UPDATE_EXAMPLES=1</c>).
    /// </summary>
    [Fact]
    public void NormalizationExamples_Normalize_EveryRow_SpeaksItsIdealExceptTheKnownDeviations()
    {
        // Arrange
        var path = FindExamplesFile();
        var folder = Path.GetDirectoryName(path) ?? throw new InvalidDataException("The examples file has no folder.");
        var lines = File.ReadAllText(path, Encoding.UTF8).Split('\n');
        var update = Environment.GetEnvironmentVariable(UpdateVariable) == "1";
        var formatFailures = new List<string>();
        var known = ReadKnownDeviations(Path.Combine(folder, KnownDeviationsFile), formatFailures);
        var conventions = ConventionHeading.Matches(File.ReadAllText(Path.Combine(folder, "CONVENTIONS.md"), Encoding.UTF8))
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var deviating = new HashSet<string>(StringComparer.Ordinal);
        var unexplained = new List<string>();
        var output = new StringBuilder();
        var rows = 0;

        // Act: normalize the unescaped input of every row at the golden-file boundary
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (i == lines.Length - 1 && line.Length == 0)
            {
                break;
            }

            var columns = line.Split('\t');
            if (columns.Length != Header.Length)
            {
                formatFailures.Add($"line {i + 1}: expected {Header.Length} columns, found {columns.Length}");
                continue;
            }

            if (i == 0)
            {
                if (!columns.SequenceEqual(Header))
                {
                    formatFailures.Add("line 1: the header must be " + string.Join('\t', Header));
                }

                output.Append(line).Append('\n');
                continue;
            }

            rows++;
            CheckRow(columns, i + 1, ids, conventions, formatFailures);
            var actual = NormalizationHarness.Normalize(Unescape(columns[1])).ApplySpokenForms();
            var ideal = Unescape(columns[2]);
            if (!SameSpeech(actual, ideal))
            {
                deviating.Add(columns[0]);
                if (!known.ContainsKey(columns[0]))
                {
                    unexplained.Add($"{columns[0]}: input '{columns[1]}' speaks '{Escape(actual)}' but the ideal is '{columns[2]}'");
                }
            }

            columns[6] = Escape(actual);
            output.Append(string.Join('\t', columns)).Append('\n');
        }

        if (update && formatFailures.Count == 0)
        {
            File.WriteAllText(path, output.ToString(), new UTF8Encoding(false));
        }

        // Assert: the format is right, every deviation is listed, and every listed deviation is real
        var stale = known.Keys
            .Where(id => !deviating.Contains(id))
            .Select(id => ids.Contains(id)
                ? $"{id}: listed in {KnownDeviationsFile} but it now speaks its ideal; remove the entry from {KnownDeviationsFile}"
                : $"{id}: listed in {KnownDeviationsFile} but no such row exists in the examples file; remove the entry from {KnownDeviationsFile}")
            .ToList();
        var failures = formatFailures.Concat(unexplained).Concat(stale).ToList();
        var matched = rows - deviating.Count;
        var rate = rows == 0 ? 0.0 : (double)matched / rows;
        var rateText = string.Create(CultureInfo.InvariantCulture, $"exact-match rate {Percent(matched, rows)}% ({matched}/{rows}; the target is {TargetMatchRate * 100:F0}%, {(rate >= TargetMatchRate ? "reached" : "not reached")})");
        Assert.True(rows > 0, "the examples file has no rows");
        Assert.True(
            failures.Count == 0,
            $"{failures.Count} problem(s), {rateText}; list a deviation with a reason in {KnownDeviationsFile} or fix the normalizer; set {UpdateVariable}=1 to refresh the current column:{Environment.NewLine}{string.Join(Environment.NewLine, failures.Take(25))}");
    }

    /// <summary>
    ///     Reads the known-deviations file: a header <c>id</c> and <c>reason</c>, then one line per row with a unique id and a
    ///     non-empty one-line reason. A file with the header only lists no deviation.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="failures">Receives one message per problem with the file.</param>
    /// <returns>The reason of every listed id.</returns>
    private static Dictionary<string, string> ReadKnownDeviations(string path, List<string> failures)
    {
        var known = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            failures.Add($"{KnownDeviationsFile} is missing; it holds the header '{KnownDeviationsHeader}' (tab separated) and one line per deviating row");
            return known;
        }

        var lines = File.ReadAllText(path, Encoding.UTF8).Split('\n');
        if (lines[0].TrimEnd('\r') != KnownDeviationsHeader)
        {
            failures.Add($"{KnownDeviationsFile} line 1: the header must be 'id', a tab and 'reason'");
        }

        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (i == lines.Length - 1 && line.Length == 0)
            {
                break;
            }

            var columns = line.Split('\t');
            if (columns.Length != 2 || columns[0].Length == 0 || columns[1].Trim().Length == 0)
            {
                failures.Add($"{KnownDeviationsFile} line {i + 1}: expected an id, a tab and a non-empty one-line reason");
            }
            else if (!known.TryAdd(columns[0], columns[1]))
            {
                failures.Add($"{KnownDeviationsFile} line {i + 1}: duplicate id '{columns[0]}'");
            }
        }

        return known;
    }

    /// <summary>Gets whether two spoken texts are the same speech: runs of plain spaces count as one (a dropped mark leaves its neighbors' spaces, which a voice never hears).</summary>
    /// <param name="actual">What the normalizer speaks.</param>
    /// <param name="ideal">The labeled spoken text.</param>
    /// <returns><see langword="true"/> when the texts are equal after collapsing runs of spaces.</returns>
    private static bool SameSpeech(string actual, string ideal) =>
        string.Equals(SpaceRuns().Replace(actual, " ").Trim(' '), SpaceRuns().Replace(ideal, " ").Trim(' '), StringComparison.Ordinal);

    /// <summary>Matches a run of two or more plain spaces.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(" {2,}", RegexOptions.CultureInvariant)]
    private static partial Regex SpaceRuns();

    /// <summary>
    ///     Developer tool: runs the new normalizer over every example and writes <c>artifacts/examples-report.tsv</c> (id, input,
    ///     ideal, actual, match, spans, clean) with the exact-match rate overall and on the rows the review left clean. It does
    ///     nothing unless <c>SPEECH_EXAMPLES_REPORT=1</c>, and it never fails the run: what the new normalizer speaks is
    ///     evidence for its rules, not a requirement yet.
    /// </summary>
    [Fact]
    public void NormalizationExamples_Report_EveryRow_IsWrittenOnlyWhenRequested()
    {
        // Arrange: the report is a developer tool, so without the variable the test returns at once
        if (Environment.GetEnvironmentVariable(ReportVariable) != "1")
        {
            return;
        }

        var examplesPath = FindExamplesFile();
        var folder = Path.GetDirectoryName(examplesPath) ?? throw new InvalidDataException("The examples file has no folder.");
        var reviewed = ReadReviewedIds(Path.Combine(folder, "ideas-review.tsv"));
        var holdout = ReadHoldoutIds(Path.Combine(folder, "holdout.tsv"));
        var report = new StringBuilder("id\tinput\tideal\tactual\tmatch\tspans\tclean\tholdout\n");
        var counts = new int[6];

        // Act: run the new engine over the unescaped input of every row, exactly as the snapshot test does for the old one
        var lines = File.ReadAllText(examplesPath, Encoding.UTF8).Split('\n');
        foreach (var columns in lines.Skip(1).Where(row => row.Length > 0).Select(row => row.Split('\t')))
        {
            if (columns.Length != Header.Length)
            {
                continue;
            }

            var ideal = Unescape(columns[2]);
            var (actual, spans) = SpeakWithTheNewEngine(Unescape(columns[1]));
            var match = SameSpeech(actual, ideal);
            var clean = !reviewed.Contains(columns[0]);
            report.Append(columns[0]).Append('\t').Append(columns[1]).Append('\t').Append(columns[2]).Append('\t')
                .Append(Escape(actual)).Append('\t').Append(match ? '1' : '0').Append('\t').Append(spans).Append('\t').Append(clean ? '1' : '0').Append('\t').Append(holdout.Contains(columns[0]) ? '1' : '0').Append('\n');
            counts[4] += holdout.Contains(columns[0]) ? 1 : 0;
            counts[5] += holdout.Contains(columns[0]) && match ? 1 : 0;
            counts[0]++;
            counts[1] += match ? 1 : 0;
            counts[2] += clean ? 1 : 0;
            counts[3] += match && clean ? 1 : 0;
        }

        // Assert: the report file and the summary line are the result; the only check is that the file was written
        var root = Path.GetFullPath(Path.Combine(folder, "..", ".."));
        Directory.CreateDirectory(Path.Combine(root, "artifacts"));
        var reportPath = Path.Combine(root, "artifacts", "examples-report.tsv");
        File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false));
        Assert.True(File.Exists(reportPath), "the report file was not written");
        var summary = string.Create(
            CultureInfo.InvariantCulture,
            $"Examples report: exact match {counts[1]}/{counts[0]} ({Percent(counts[1], counts[0])}%), clean rows {counts[3]}/{counts[2]} ({Percent(counts[3], counts[2])}%), holdout {counts[5]}/{counts[4]} ({Percent(counts[5], counts[4])}%), written to {reportPath}");
        Console.WriteLine(summary);
        TestContext.Current.SendDiagnosticMessage(summary);
    }

    /// <summary>
    ///     Speaks a text through the new normalizer over the real tokenizer's tokens, and describes its spans.
    ///     A text the engine throws on is recorded as <c>!EXCEPTION TypeName</c>, so a defect is evidence in the report.
    /// </summary>
    /// <param name="text">The unescaped input.</param>
    /// <returns>The spoken text, and the spans as <c>start:length&gt;spoken [idea rule]</c> joined by <c> | </c>.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of the engine on an example is recorded in the report as evidence.")]
    private static (string Actual, string Spans) SpeakWithTheNewEngine(string text)
    {
        try
        {
            var aligned = NormalizationHarness.NormalizeWith(TextNormalizer.Default, text);
            var spans = string.Join(" | ", aligned.Spans.Select(span => string.Create(CultureInfo.InvariantCulture, $"{span.Start}:{span.Length}>{Escape(span.Spoken)} [{span.IdeaId} {span.RuleId}]")));
            return (aligned.ApplySpokenForms(), spans);
        }
        catch (Exception ex)
        {
            return ("!EXCEPTION " + ex.GetType().Name, string.Empty);
        }
    }

    /// <summary>Reads the ids of the examples the review of the ideas flagged (<c>ideas-review.tsv</c>).</summary>
    /// <param name="path">The path of the review file.</param>
    /// <returns>The flagged ids; empty when the file does not exist.</returns>
    private static HashSet<string> ReadReviewedIds(string path) =>
        File.Exists(path)
            ? File.ReadAllLines(path, Encoding.UTF8).Skip(1).Where(row => row.Length > 0).Select(row => row.Split('\t')[0]).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Reads the ids of the holdout file: rows that are never used to tune the normalizer (comment lines start with <c>#</c>, then the header <c>id</c>).</summary>
    /// <param name="path">The holdout file; a missing file is an empty holdout.</param>
    /// <returns>The ids.</returns>
    private static HashSet<string> ReadHoldoutIds(string path) =>
        File.Exists(path)
            ? File.ReadAllLines(path, Encoding.UTF8).Where(row => row.Length > 0 && row[0] != '#' && row != "id").ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Formats a part of a whole as a percentage with one decimal.</summary>
    /// <param name="part">The part.</param>
    /// <param name="whole">The whole; may be zero.</param>
    /// <returns>For example <c>52.2</c>; <c>0.0</c> for an empty whole.</returns>
    private static string Percent(int part, int whole) =>
        (whole == 0 ? 0.0 : 100.0 * part / whole).ToString("F1", CultureInfo.InvariantCulture);

    /// <summary>
    ///     Checks the format of one row: a unique id, an input and an ideal, and a known status.
    /// </summary>
    /// <param name="columns">The row's cells.</param>
    /// <param name="lineNumber">The 1-based line number, for the message.</param>
    /// <param name="ids">The ids seen so far.</param>
    /// <param name="conventions">The decision ids that CONVENTIONS.md defines.</param>
    /// <param name="failures">Receives one message per problem.</param>
    private static void CheckRow(string[] columns, int lineNumber, HashSet<string> ids, HashSet<string> conventions, List<string> failures)
    {
        if (!ids.Add(columns[0]))
        {
            failures.Add($"line {lineNumber}: duplicate id '{columns[0]}'");
        }

        if (columns[1].Length == 0 || columns[2].Length == 0)
        {
            failures.Add($"line {lineNumber}: '{columns[0]}' has an empty input or ideal");
        }

        if (!Statuses.Contains(columns[5]))
        {
            failures.Add($"line {lineNumber}: '{columns[0]}' has the unknown status '{columns[5]}'");
        }

        if (!BasisPattern.IsMatch(columns[8]))
        {
            failures.Add($"line {lineNumber}: '{columns[0]}' has the invalid basis '{columns[8]}'");
        }
        else if (columns[8].StartsWith("convention:", StringComparison.Ordinal))
        {
            foreach (var id in columns[8]["convention:".Length..].Split('+').Where(id => !conventions.Contains(id)))
            {
                failures.Add($"line {lineNumber}: '{columns[0]}' names the decision '{id}', which CONVENTIONS.md does not define");
            }
        }

        if (!IdeasPattern.IsMatch(columns[9]))
        {
            failures.Add($"line {lineNumber}: '{columns[0]}' has the invalid ideas '{columns[9]}'");
        }
    }

    /// <summary>
    ///     Finds the examples file by walking up from the test assembly's folder to the repository root.
    /// </summary>
    /// <returns>The full path of the examples file.</returns>
    /// <exception cref="FileNotFoundException">No parent folder holds the examples file.</exception>
    private static string FindExamplesFile()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            var candidate = Path.Combine([folder.FullName, .. ExamplesPath]);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("The examples file " + string.Join('/', ExamplesPath) + " was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>
    ///     Writes a text as a cell: backslash, tab, line breaks and every character that is not a letter, number,
    ///     punctuation, symbol or plain space as an escape.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The cell text.</returns>
    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        var units = new char[2];
        var position = 0;
        while (position < text.Length)
        {
            // A lone surrogate is not a rune: write its code unit as an escape instead of the replacement character
            if (!Rune.TryGetRuneAt(text, position, out var rune))
            {
                builder.Append("\\u").Append(((int)text[position]).ToString("X4", CultureInfo.InvariantCulture));
                position++;
                continue;
            }

            position += rune.Utf16SequenceLength;
            if (rune.Value == '\\')
            {
                builder.Append("\\\\");
            }
            else if (rune.Value == ' ' || IsPlain(rune))
            {
                builder.Append(rune);
            }
            else if (rune.Value == '\t')
            {
                builder.Append("\\t");
            }
            else if (rune.Value == '\n')
            {
                builder.Append("\\n");
            }
            else if (rune.Value == '\r')
            {
                builder.Append("\\r");
            }
            else
            {
                var length = rune.EncodeToUtf16(units);
                for (var i = 0; i < length; i++)
                {
                    builder.Append("\\u").Append(((int)units[i]).ToString("X4", CultureInfo.InvariantCulture));
                }
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Gets whether a character is written as itself in a cell: a letter, number, punctuation or symbol.
    /// </summary>
    /// <param name="rune">The character.</param>
    /// <returns><see langword="true"/> for a letter, number, punctuation or symbol.</returns>
    private static bool IsPlain(Rune rune) => Rune.IsLetter(rune) || Rune.IsNumber(rune) || Rune.IsPunctuation(rune) || Rune.IsSymbol(rune);

    /// <summary>
    ///     Decodes the escapes of a cell: <c>\t</c>, <c>\n</c>, <c>\r</c>, <c>\uXXXX</c> and <c>\\</c>.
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
                    if (!int.TryParse(cell.AsSpan(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var unit))
                    {
                        throw new InvalidDataException($"Malformed \\u escape '\\u{cell.Substring(i, 4)}' in '{cell}'.");
                    }

                    builder.Append((char)unit);
                    i += 4;
                    break;
                case 'u':
                    throw new InvalidDataException($"Truncated \\u escape in '{cell}'.");
                default:
                    throw new InvalidDataException($"Unknown escape '\\{escape}' in '{cell}'.");
            }
        }

        return builder.ToString();
    }
}
