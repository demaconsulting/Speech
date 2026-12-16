using System.Text;
using System.Text.RegularExpressions;

namespace DemaConsulting.Speech.TextReview;

/// <summary>
///     One row of the review: something in a sentence that a listener could object to.
/// </summary>
/// <param name="File">The file the sentence is from, as given on the command line.</param>
/// <param name="SentenceIndex">The one-based sentence number, the one the Proofreader shows and flags use.</param>
/// <param name="Kind">The kind: <c>normalized</c>, <c>guessed-pronunciation</c>, <c>heteronym</c> or <c>word</c>.</param>
/// <param name="Span">The sentence-relative <c>start-end</c> offsets (end exclusive) of a normalized or heteronym row; the word itself of a guessed-pronunciation or word row.</param>
/// <param name="SourceText">The text as written.</param>
/// <param name="Reading">How it is read: the spoken text of a normalization.</param>
/// <param name="Rule">The normalizer rule id (and idea id) of a normalization.</param>
/// <param name="Phonemes">The ARPAbet phones of the word.</param>
/// <param name="PhonemeSource">Where the phones came from (the phonemizer's source).</param>
/// <param name="Heteronym">The chosen reading of a heteronym with its runner-up.</param>
/// <param name="Confidence">The confidence of the chosen heteronym reading.</param>
/// <param name="Sentence">The sentence.</param>
internal sealed record ReviewRow(
    string File,
    int SentenceIndex,
    string Kind,
    string Span,
    string SourceText,
    string Reading,
    string Rule,
    string Phonemes,
    string PhonemeSource,
    string Heteronym,
    string Confidence,
    string Sentence);

/// <summary>
///     Writes review rows as tab-separated text.
/// </summary>
/// <remarks>
///     UTF-8 with LF line endings, one header row, one line per row. A field never holds a tab or line break (a run of
///     them becomes one space), a field with a double quote is quoted with the quote doubled, and a field that starts
///     with <c>=</c>, <c>+</c>, <c>-</c> or <c>@</c> gets a leading apostrophe so a spreadsheet does not evaluate it, the
///     same rules as the Proofreader's export.
/// </remarks>
internal static partial class TsvWriter
{
    /// <summary>The column names, in output order.</summary>
    public static IReadOnlyList<string> Columns { get; } =
        ["file", "sentence_index", "kind", "span", "source_text", "reading", "rule", "phonemes", "phoneme_source", "heteronym", "confidence", "sentence"];

    /// <summary>
    ///     Writes the header row.
    /// </summary>
    /// <param name="writer">The writer.</param>
    public static void WriteHeader(TextWriter writer) => writer.Write(string.Join('\t', Columns) + "\n");

    /// <summary>
    ///     Writes one row.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="row">The row.</param>
    public static void WriteRow(TextWriter writer, ReviewRow row)
    {
        var builder = new StringBuilder();
        string[] fields =
        [
            row.File,
            row.SentenceIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
            row.Kind,
            row.Span,
            row.SourceText,
            row.Reading,
            row.Rule,
            row.Phonemes,
            row.PhonemeSource,
            row.Heteronym,
            row.Confidence,
            row.Sentence,
        ];

        for (var i = 0; i < fields.Length; i++)
        {
            builder.Append(i == 0 ? string.Empty : "\t").Append(Escape(fields[i]));
        }

        writer.Write(builder.Append('\n').ToString());
    }

    /// <summary>
    ///     Makes a field safe for one TSV cell.
    /// </summary>
    /// <param name="value">The field value.</param>
    /// <returns>The escaped field.</returns>
    private static string Escape(string value)
    {
        var flat = ControlRunRegex().Replace(value, " ");
        if (flat.Length > 0 && flat[0] is '=' or '+' or '-' or '@')
        {
            flat = "'" + flat;
        }

        return flat.Contains('"') ? string.Concat("\"", flat.Replace("\"", "\"\""), "\"") : flat;
    }

    /// <summary>Matches a run of tab, CR and LF characters.</summary>
    [GeneratedRegex(@"[\t\r\n]+")]
    private static partial Regex ControlRunRegex();
}
