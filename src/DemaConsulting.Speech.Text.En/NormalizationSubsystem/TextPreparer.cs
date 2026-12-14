using System.Globalization;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     A run of consecutive invisible characters of the original text that the prepared view shows as whitespace.
/// </summary>
/// <param name="Start">The UTF-16 offset of the first character of the run.</param>
/// <param name="Length">The number of characters of the run; positive.</param>
/// <param name="IsSpace">
///     Whether the run is spoken as one space (a zero-width joiner or non-joiner between letters) instead of as nothing
///     (a zero-width space, a soft hyphen, a bidirectional mark, a combining mark after a digit).
/// </param>
internal readonly record struct InvisibleRun(int Start, int Length, bool IsSpace)
{
    /// <summary>
    ///     Gets the exclusive end offset of the run.
    /// </summary>
    internal int End => Start + Length;
}

/// <summary>
///     The text as the classifier reads it: a folded view of exactly the same length as the original, and the invisible
///     runs that the view shows as whitespace.
/// </summary>
/// <remarks>
///     Every offset in the view is the offset in the original text, because the folding is one UTF-16 unit for one unit.
///     The view is the original string itself when nothing had to be folded. Immutable and thread-safe.
/// </remarks>
internal sealed class PreparedText
{
    /// <summary>
    ///     Initializes a new instance.
    /// </summary>
    /// <param name="view">The folded text, as long as the original.</param>
    /// <param name="runs">The invisible runs, ascending and disjoint.</param>
    internal PreparedText(string view, IReadOnlyList<InvisibleRun> runs)
    {
        View = view;
        Runs = runs;
    }

    /// <summary>Gets the folded text; every index is an index of the original text.</summary>
    internal string View { get; }

    /// <summary>Gets the invisible runs of the original text, ascending and disjoint; empty for most texts.</summary>
    internal IReadOnlyList<InvisibleRun> Runs { get; }
}

/// <summary>
///     The character-level preparation of idea I-01 (<c>data/normalization-examples/IDEAS.md</c>): look-alike characters
///     are folded to the plain ones and invisible characters become whitespace of the view, before anything is read.
/// </summary>
/// <remarks>
///     <para>
///     Folded (no span of its own, so no rule id): full-width ASCII, the decimal digits of other scripts and the minus sign
///     U+2212 become their plain characters, one unit for one unit, so the spans the readings make over the view are the
///     spans over the original text; so does an en dash that is a minus sign (directly before a number, after white space or an
///     opening mark, and not after a number: <c>from –107.4°C</c>, but <c>5 –10</c> is a range, R54). Invisible: the soft hyphen, zero-width space, word joiner, byte
///     order mark and bidirectional marks and a combining mark after a digit are spoken as nothing (rule <c>P-01</c>, a
///     <see cref="NormalizationKind.Dropped"/> span); a zero-width joiner or
///     non-joiner between two letters or digits is spoken as one space (rule <c>P-02</c>). Both are whitespace of the view, so a chunk never
///     contains one; the engine emits the matching spans where no reading covers them.
///     </para>
///     <para>
///     Not folded here: the supplementary-plane mathematical letters and digits and the single-character Roman numerals
///     (they would change the length), the superscript digits and the insertion of a missing space after a sentence period;
///     the later groups of the decision table read those. The ideas I-02 to I-07 (markup, entities, marks, emoticons,
///     restated numbers, list labels) need context and are decided by T-12 and T-14. Stateless and thread-safe.
///     </para>
/// </remarks>
internal static class TextPreparer
{
    /// <summary>The runs of a text with no invisible character.</summary>
    private static readonly InvisibleRun[] NoRuns = [];

    /// <summary>The rule id of a character that is spoken as nothing.</summary>
    internal const string DropRuleId = "P-01";

    /// <summary>The rule id of a joiner that is spoken as one space.</summary>
    internal const string SpaceRuleId = "P-02";

    /// <summary>
    ///     Prepares a text for classification.
    /// </summary>
    /// <param name="text">The text. Must not be null.</param>
    /// <returns>The folded view of the same length and the invisible runs; the view is <paramref name="text"/> itself when nothing changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    internal static PreparedText Prepare(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        char[]? view = null;
        List<InvisibleRun>? runs = null;
        for (var i = 0; i < text.Length; i++)
        {
            var kind = Fold(text, i, out var folded);
            if (folded == text[i])
            {
                continue;
            }

            view ??= text.ToCharArray();
            view[i] = folded;
            if (kind == InvisibleKind.None)
            {
                continue;
            }

            // Consecutive invisible characters of one kind are one run, so each run becomes one span
            runs ??= [];
            var isSpace = kind == InvisibleKind.Space;
            if (runs.Count > 0 && runs[^1].End == i && runs[^1].IsSpace == isSpace)
            {
                runs[^1] = runs[^1] with { Length = runs[^1].Length + 1 };
            }
            else
            {
                runs.Add(new InvisibleRun(i, 1, isSpace));
            }
        }

        return new PreparedText(view is null ? text : new string(view), (IReadOnlyList<InvisibleRun>?)runs ?? NoRuns);
    }

    /// <summary>
    ///     Tells whether a character is an invisible format character that is spoken as nothing.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>
    ///     <see langword="true"/> for the soft hyphen, zero-width space, word joiner, byte-order mark, the left-to-right and
    ///     right-to-left marks and the bidirectional embedding and isolate controls.
    /// </returns>
    internal static bool IsDroppedCharacter(char character) =>
        character is '\u00AD' or '\u200B' or '\u2060' or '\uFEFF' or '\u200E' or '\u200F'
        || character is >= '\u202A' and <= '\u202E'
        || character is >= '\u2066' and <= '\u2069';

    /// <summary>The kinds of character the preparation finds.</summary>
    private enum InvisibleKind
    {
        /// <summary>A character that is kept or folded to a visible one.</summary>
        None,

        /// <summary>A character that is spoken as nothing.</summary>
        Dropped,

        /// <summary>A character that is spoken as one space.</summary>
        Space,
    }

    /// <summary>
    ///     Decides what the view shows for one character of the original.
    /// </summary>
    /// <param name="text">The original text.</param>
    /// <param name="index">The index of the character.</param>
    /// <param name="folded">The character of the view: the same one, its plain look-alike or a space.</param>
    /// <returns>Whether the character is invisible, and how it is spoken.</returns>
    private static InvisibleKind Fold(string text, int index, out char folded)
    {
        var c = text[index];
        folded = c;

        // Invisible characters: spoken as nothing, or as one space between two letters or digits
        if (IsDroppedCharacter(c))
        {
            folded = ' ';
            return InvisibleKind.Dropped;
        }

        if (c is '\u200C' or '\u200D')
        {
            var between = index > 0 && index + 1 < text.Length && char.IsLetterOrDigit(text[index - 1]) && char.IsLetterOrDigit(text[index + 1]);
            folded = between ? ' ' : c;
            return between ? InvisibleKind.Space : InvisibleKind.None;
        }

        if (c >= '\u0300' && index > 0 && char.IsDigit(text[index - 1]) && char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
        {
            folded = ' ';
            return InvisibleKind.Dropped;
        }

        // Look-alike characters: one unit for one unit
        if (c is >= '\uFF01' and <= '\uFF5E')
        {
            folded = (char)(c - 0xFEE0);
        }
        else if (c == '\u2212')
        {
            folded = '-';
        }
        else if (c == '\u2013' && IsEnDashSign(text, index))
        {
            folded = '-';
        }
        else if (c > '\u007F' && char.IsDigit(c))
        {
            folded = (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c));
        }

        return InvisibleKind.None;
    }

    /// <summary>
    ///     Tells whether an en dash is a minus sign (R54): it is directly followed by a digit (or a point and a digit), stands at the start of
    ///     the text or after white space or an opening mark, and the word before it holds no digit, because a number before it makes it a range
    ///     (<c>5 –10</c> stays a range, <c>from –107.4°C</c> is a minus).
    /// </summary>
    /// <param name="text">The original text.</param>
    /// <param name="index">The index of the en dash.</param>
    /// <returns><see langword="true"/> when the en dash is read as a minus sign.</returns>
    private static bool IsEnDashSign(string text, int index)
    {
        var next = index + 1;
        if (next < text.Length && text[next] == '.')
        {
            next++;
        }

        if (next >= text.Length || !char.IsAsciiDigit(text[next]))
        {
            return false;
        }

        if (index > 0 && !char.IsWhiteSpace(text[index - 1]) && text[index - 1] is not ('(' or '[' or '{' or '"' or '\'' or '\u201C' or '\u2018'))
        {
            return false;
        }

        // The word before the dash: a number there makes the dash the middle of a range
        var i = index - 1;
        while (i >= 0 && char.IsWhiteSpace(text[i]))
        {
            i--;
        }

        for (; i >= 0 && !char.IsWhiteSpace(text[i]); i--)
        {
            if (char.IsAsciiDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }
}
