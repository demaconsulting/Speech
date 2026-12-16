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
/// <param name="IsMarkup">Whether the run is a paired emphasis marker (<c>_word_</c>), spoken as nothing by rule <c>P-03</c> (idea I-02, Q33).</param>
/// <param name="IsJoin">Whether the run belongs to a detached <c>n't</c> (<c>did n't</c>, rule <c>P-04</c>, idea I-01, R61): the auxiliary, spoken as nothing, or the negation (<paramref name="IsJoinTail"/>), spoken as the whole word.</param>
/// <param name="IsJoinTail">Whether the run is the detached negation itself.</param>
internal readonly record struct InvisibleRun(int Start, int Length, bool IsSpace, bool IsMarkup = false, bool IsJoin = false, bool IsJoinTail = false)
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

    /// <summary>The rule id of a paired emphasis marker (<c>_word_</c>) that is spoken as nothing (idea I-02, Q33).</summary>
    internal const string MarkupRuleId = "P-03";

    /// <summary>The rule id of the space before a detached <c>n't</c> that is spoken as nothing (idea I-01, R61).</summary>
    internal const string JoinRuleId = "P-04";

    /// <summary>The words a detached <c>n't</c> (<c>did n't</c>, <c>ca n't</c>, <c>wo n't</c>) is joined to.</summary>
    private static readonly HashSet<string> NegationHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "did", "do", "does", "is", "are", "was", "were", "has", "have", "had", "could", "would", "should", "must", "might", "need", "ca", "wo",
    };

    /// <summary>The longest stretch of text, in characters, that one pair of emphasis markers may wrap.</summary>
    private const int MaxEmphasisSpan = 300;

    /// <summary>The marks a leading emphasis marker may stand after (besides white space and the start of the text).</summary>
    private const string EmphasisOpeners = "([{\"'\u201C\u2018\u00AB\u2014\u2013-*";

    /// <summary>The marks a trailing emphasis marker may stand before (besides white space and the end of the text).</summary>
    private const string EmphasisClosers = ".,;:!?)]}\"'\u201D\u2019\u00BB\u2014\u2013-*";

    /// <summary>The marks that a trailing emphasis marker with no letter before it follows (the end of a sentence or a quote inside the emphasis).</summary>
    private const string EmphasisEnders = ".,;:!?)]}\"'\u201D\u2019\u00BB\u2026";

    /// <summary>
    ///     Finds the underscores that mark emphasis (<c>_word_</c>, <c>_several words_</c>), as Gutenberg plain text and Markdown write italics (R60, Q33): a leading one
    ///     at the start of a word (after white space, an opening quote or bracket or a dash) with a letter or digit after it, and the trailing one after the words
    ///     (before white space, a mark or the end). They are paired in order within <see cref="MaxEmphasisSpan"/> characters. A trailing one with no leading one
    ///     counts only after a sentence mark or a closing quote (<c>Wrong._</c>) and a leading one with no trailing one only before a dash or an opening quote
    ///     (<c>_—All</c>), which an identifier never has: an underscore inside a word (<c>snake_case</c>, <c>MAX_VALUE</c>, <c>my_file.txt</c>), a double one
    ///     (<c>__init__</c>) and a lone leading one (<c>_private</c>) are left alone.
    /// </summary>
    /// <param name="text">The original text.</param>
    /// <param name="joiners">The hyphens that join a marker to the word on its other side (<c>to-_night_</c>, <c>_too_-too</c>), or <see langword="null"/>.</param>
    /// <returns>The offsets of the markers, or <see langword="null"/> when there is none.</returns>
    private static HashSet<int>? FindEmphasisMarkers(string text, out HashSet<int>? joiners)
    {
        joiners = null;
        var first = text.IndexOf('_', StringComparison.Ordinal);
        if (first < 0)
        {
            return null;
        }

        HashSet<int>? markers = null;
        HashSet<int>? hyphens = null;
        var open = -1;
        for (var i = first; i >= 0; i = text.IndexOf('_', i + 1))
        {
            var before = i > 0 ? text[i - 1] : '\0';
            var after = i + 1 < text.Length ? text[i + 1] : '\0';
            var startsWord = before == '\0' || char.IsWhiteSpace(before) || EmphasisOpeners.Contains(before, StringComparison.Ordinal);
            var endsWord = after == '\0' || char.IsWhiteSpace(after) || EmphasisClosers.Contains(after, StringComparison.Ordinal);
            if (startsWord && char.IsLetterOrDigit(after))
            {
                open = i;
            }
            else if (startsWord && after is '\u2014' or '\u2013' or '\u201C' or '\u2018' or '"' or '\'' or '(')
            {
                // A leading marker before a dash or an opening quote is never an identifier: it counts without a trailing one
                Add(ref markers, ref hyphens, text, i);
                open = i;
            }
            else if (endsWord && char.IsLetterOrDigit(before) && open >= 0 && i - open <= MaxEmphasisSpan)
            {
                Add(ref markers, ref hyphens, text, open);
                Add(ref markers, ref hyphens, text, i);
                open = -1;
            }
            else if (endsWord && EmphasisEnders.Contains(before, StringComparison.Ordinal))
            {
                if (open >= 0 && i - open <= MaxEmphasisSpan)
                {
                    Add(ref markers, ref hyphens, text, open);
                }

                Add(ref markers, ref hyphens, text, i);
                open = -1;
            }
        }

        joiners = hyphens;
        return markers;
    }

    /// <summary>
    ///     Finds the auxiliaries that are followed by a detached <c>n't</c> or <c>n’t</c>, as Gutenberg plain text prints
    ///     <c>did n't</c>, <c>ca n't</c> and <c>wo n't</c> (R61), also where the line is wrapped between them. The negation must be a word of
    ///     its own (no letter after it), and the white space holds at most one line break.
    /// </summary>
    /// <param name="text">The original text.</param>
    /// <returns>For each auxiliary start, its length and the start of its negation, or <see langword="null"/> when there is none.</returns>
    private static Dictionary<int, (int HostLength, int NegationStart)>? FindDetachedNegations(string text)
    {
        Dictionary<int, (int HostLength, int NegationStart)>? found = null;
        for (var i = 1; i + 3 < text.Length; i++)
        {
            if (!char.IsWhiteSpace(text[i]) || char.IsWhiteSpace(text[i - 1]))
            {
                continue;
            }

            var end = i;
            var breaks = 0;
            while (end < text.Length && char.IsWhiteSpace(text[end]))
            {
                breaks += text[end] == '\n' ? 1 : 0;
                end++;
            }

            if (breaks > 1 || end + 2 >= text.Length || char.ToLowerInvariant(text[end]) != 'n' || text[end + 1] is not ('\'' or '\u2019') || char.ToLowerInvariant(text[end + 2]) != 't')
            {
                continue;
            }

            if (end + 3 < text.Length && char.IsLetter(text[end + 3]))
            {
                continue;
            }

            var start = i;
            while (start > 0 && char.IsLetter(text[start - 1]))
            {
                start--;
            }

            if (start < i && NegationHosts.Contains(text.AsSpan(start, i - start).ToString()))
            {
                (found ??= [])[start] = (i - start, end);
            }
        }

        return found;
    }

    /// <summary>
    ///     Adds a marker, and the hyphen that joins it to a word on its other side.
    /// </summary>
    /// <param name="markers">The markers; created on first use.</param>
    /// <param name="hyphens">The joining hyphens; created on first use.</param>
    /// <param name="text">The original text.</param>
    /// <param name="index">The offset of the marker.</param>
    private static void Add(ref HashSet<int>? markers, ref HashSet<int>? hyphens, string text, int index)
    {
        var before = index > 0 ? text[index - 1] : '\0';
        var after = index + 1 < text.Length ? text[index + 1] : '\0';
        markers ??= [];
        if (!markers.Add(index))
        {
            return;
        }

        // to-_night_ and _too_-too: the hyphen between a word and a marker only separates the two words in the view
        if (before == '-' && index >= 2 && char.IsLetterOrDigit(text[index - 2]))
        {
            (hyphens ??= []).Add(index - 1);
        }
        else if (after == '-' && index + 2 < text.Length && char.IsLetterOrDigit(text[index + 2]))
        {
            (hyphens ??= []).Add(index + 1);
        }
    }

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
        var markers = FindEmphasisMarkers(text, out var joiners);
        var negations = FindDetachedNegations(text);
        for (var i = 0; i < text.Length; i++)
        {
            // "did n't" is spoken as one word, "didn't": the auxiliary as nothing and its negation as the whole word (no span holds white space)
            if (negations is not null && negations.TryGetValue(i, out var found))
            {
                runs ??= [];
                runs.Add(new InvisibleRun(i, found.HostLength, false, false, true));
                runs.Add(new InvisibleRun(found.NegationStart, 3, false, false, true, true));
            }

            // A joiner (the hyphen of to-_night_) only shows as a space, so the words around it stay apart; the text keeps it
            if (joiners is not null && joiners.Contains(i))
            {
                view ??= text.ToCharArray();
                view[i] = ' ';
                continue;
            }

            char folded;
            InvisibleKind kind;
            if (markers is not null && markers.Contains(i))
            {
                kind = InvisibleKind.Markup;
                folded = ' ';
            }
            else
            {
                kind = Fold(text, i, out folded);
            }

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
            var isMarkup = kind == InvisibleKind.Markup;
            if (runs.Count > 0 && runs[^1].End == i && runs[^1].IsSpace == isSpace && runs[^1].IsMarkup == isMarkup && !runs[^1].IsJoin)
            {
                runs[^1] = runs[^1] with { Length = runs[^1].Length + 1 };
            }
            else
            {
                runs.Add(new InvisibleRun(i, 1, isSpace, isMarkup));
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

        /// <summary>A paired emphasis marker that is spoken as nothing.</summary>
        Markup,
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

        if (c >= '\u0300' && index > 0 && IsAfterDigit(text, index) && char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)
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
    ///     Tells whether the character at an index follows a digit, directly or through the variation selector of a key cap emoji (<c>1️⃣</c>: digit, U+FE0F, U+20E3).
    /// </summary>
    /// <param name="text">The original text.</param>
    /// <param name="index">The index of the character.</param>
    /// <returns><see langword="true"/> when a digit stands before it.</returns>
    private static bool IsAfterDigit(string text, int index) =>
        char.IsDigit(text[index - 1]) || (text[index - 1] == '\uFE0F' && index > 1 && char.IsDigit(text[index - 2]));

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

        if (next >= text.Length || !char.IsDigit(text[next]))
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
            if (char.IsDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }
}
