using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Snapshot test of the normalization examples (<c>data/normalization-examples/examples.tsv</c>): the examples are
///     evidence for a future rewrite of the normalizer, so the <c>current</c> column records what the current normalizer
///     speaks for every input, and the test fails when that changes. Run the test once with the environment variable
///     <c>SPEECH_UPDATE_EXAMPLES=1</c> to rewrite the <c>current</c> column instead of asserting it. The <c>ideal</c>
///     column is the labeling standard and is never compared here.
/// </summary>
public sealed class NormalizationExamplesTests
{
    /// <summary>The environment variable that makes the test rewrite the <c>current</c> column.</summary>
    private const string UpdateVariable = "SPEECH_UPDATE_EXAMPLES";

    /// <summary>The path of the examples file below the repository root.</summary>
    private static readonly string[] ExamplesPath = ["data", "normalization-examples", "examples.tsv"];

    /// <summary>The header of the examples file.</summary>
    private static readonly string[] Header = ["id", "input", "ideal", "tags", "source", "status", "current", "note", "basis", "ideas"];

    /// <summary>The pattern of the ideas column: none, gap or the ids of the ideas of IDEAS.md joined with <c>+</c>.</summary>
    private static readonly Regex IdeasPattern = new(@"^(none|gap|I-\d\d(\+I-\d\d)*)$", RegexOptions.CultureInvariant);

    /// <summary>The pattern of a basis: agreed, resolved, judged or the numbers of the decisions of CONVENTIONS.md (Q1 to Q35, R1 to R51) that set the label.</summary>
    private static readonly Regex BasisPattern = new(@"^(agreed|resolved|judged|convention:(Q([1-9]|[12][0-9]|3[0-5])b?|R([1-9]|[1-4][0-9]|5[01]))(\+(Q([1-9]|[12][0-9]|3[0-5])b?|R([1-9]|[1-4][0-9]|5[01])))*)$", RegexOptions.CultureInvariant);

    /// <summary>The status values of the examples file.</summary>
    private static readonly string[] Statuses = ["test-labeled", "finding", "needs-label", "real-labeled", "model-authored", "generated"];

    /// <summary>Proves the normalizer speaks every example input as the file's <c>current</c> column records (or rewrites that column when <c>SPEECH_UPDATE_EXAMPLES=1</c>).</summary>
    [Fact]
    public void NormalizationExamples_Normalize_EveryRow_MatchesTheCurrentColumn()
    {
        // Arrange
        var path = FindExamplesFile();
        var lines = File.ReadAllText(path, Encoding.UTF8).Split('\n');
        var update = Environment.GetEnvironmentVariable(UpdateVariable) == "1";
        var failures = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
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
                failures.Add($"line {i + 1}: expected {Header.Length} columns, found {columns.Length}");
                continue;
            }

            if (i == 0)
            {
                if (!columns.SequenceEqual(Header))
                {
                    failures.Add("line 1: the header must be " + string.Join('\t', Header));
                }

                output.Append(line).Append('\n');
                continue;
            }

            rows++;
            CheckRow(columns, i + 1, ids, failures);
            var actual = Escape(Speak(Unescape(columns[1])));
            if (!update && columns[6] != actual)
            {
                failures.Add($"{columns[0]}: input '{columns[1]}' now gives '{actual}' but the file records '{columns[6]}'");
            }

            columns[6] = actual;
            output.Append(string.Join('\t', columns)).Append('\n');
        }

        if (update && failures.Count == 0)
        {
            File.WriteAllText(path, output.ToString(), new UTF8Encoding(false));
        }

        // Assert
        Assert.True(rows > 0, "the examples file has no rows");
        Assert.True(failures.Count == 0, $"{failures.Count} problem(s); set {UpdateVariable}=1 to refresh the current column:{Environment.NewLine}{string.Join(Environment.NewLine, failures.Take(25))}");
    }

    /// <summary>
    ///     Speaks a text through the current normalizer, as the golden-file test does. A text the normalizer throws on
    ///     is recorded as <c>!EXCEPTION TypeName</c>, so a defect found by an example is evidence, not a failure of the file.
    /// </summary>
    /// <param name="text">The unescaped input.</param>
    /// <returns>The spoken text, or the exception marker.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of the normalizer on an example is recorded in the file as evidence.")]
    private static string Speak(string text)
    {
        try
        {
            return NormalizationHarness.Normalize(text).ApplySpokenForms();
        }
        catch (Exception ex)
        {
            return "!EXCEPTION " + ex.GetType().Name;
        }
    }

    /// <summary>
    ///     Checks the format of one row: a unique id, an input and an ideal, and a known status.
    /// </summary>
    /// <param name="columns">The row's cells.</param>
    /// <param name="lineNumber">The 1-based line number, for the message.</param>
    /// <param name="ids">The ids seen so far.</param>
    /// <param name="failures">Receives one message per problem.</param>
    private static void CheckRow(string[] columns, int lineNumber, HashSet<string> ids, List<string> failures)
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
