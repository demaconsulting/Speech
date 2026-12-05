using System.Globalization;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     Recognizes the tokens that mix letters and digits in the ways of identifiers and names - <c>A4</c>, <c>B12</c>,
///     <c>H2O</c>, <c>R2D2</c>, <c>MP3</c>, <c>COVID-19</c> - and says how each part is spoken, so <c>A4</c> is read
///     <i>A four</i> (not the article and <i>four</i>) and <c>COVID-19</c> is read <i>COVID nineteen</i> (not a pause and
///     <i>one nine</i>).
/// </summary>
/// <remarks>
///     <para>
///     An identifier is a token of ASCII capital letters and digits that starts with letters and alternates runs of one
///     to three letters and one to four digits. Each letter run is spelled; each digit run is read as a cardinal when it
///     has at most three digits and no leading zero (<c>B12</c> is <i>B twelve</i>, <c>A100</c> is <i>A one hundred</i>),
///     in year style when it has four digits and no leading zero (<c>RTX4090</c> is <i>R T X forty ninety</i>,
///     <c>M1911</c> is <i>M nineteen eleven</i>; the reading is the year verbalizer's, see
///     <see cref="NumberVerbalizer.AppendYearStyle"/>) and digit by digit otherwise (a leading zero: <c>A007</c> is
///     <i>A zero zero seven</i>). A word of four or more capital
///     letters before digits (<c>COVID19</c>) is not an identifier and is left alone.
///     </para>
///     <para>
///     A name joined to a number by a hyphen (<c>SCP-184</c>, <c>F-16</c>, <c>COVID-19</c>, <c>Catch-22</c>) is a token of
///     letters, a hyphen and digits. The hyphen and the digits are replaced together by the number, so the name and the
///     number are two words with nothing between them (not one hyphenated compound, which ran the letters into the
///     number: <i>S-C-P-one</i>, and not a pause). Letters that are one to three capitals are an identifier's letter run
///     and are spelled, each by its name, like the letter runs of <c>MP3</c> (<c>SCP-184</c> is <i>S C P one hundred eighty
///     four</i>, <c>A-1</c> is <i>A one</i>, not the article); any other name (<c>COVID</c>, <c>Catch</c>, <c>Boeing</c>) is
///     left as written. The digits follow the identifier convention: a cardinal for one to three digits without a leading
///     zero, digit by digit with a leading zero (<c>SCP-049</c> is <i>zero four nine</i>); four digits are accepted after
///     spelled capitals only and are read in year style (<c>SCP-2639</c> is <i>S C P twenty six thirty nine</i>,
///     <c>SCP-4715</c> is <i>forty seven fifteen</i>, <c>SCP-2000</c> is <i>two thousand</i>, <c>SCP-3008</c> is
///     <i>three thousand eight</i>, <c>SCP-1001</c> is <i>ten oh one</i>); four digits after any other name are
///     left to the numeric rules, as before. A hyphen between two digits (a later group that starts with a digit after
///     a group that ends with one: <c>SCP-049-2</c>, <c>MK-12-3</c>, <c>ID-123-45</c>) is the word <i>dash</i>, in a span
///     over the hyphen alone, so the groups stay apart (<c>SCP-049-2</c> is <i>S C P zero four nine dash two</i>); the
///     hyphen between letters and digits, and before a letter group (<c>SCP-093-T2</c>), is still not spoken. The name
///     may itself be an identifier of letters and digits (<c>O5-2</c>, <c>B12-3</c>, <c>MK12-3-4</c>); then every later
///     group must be digits, and the hyphen after its last digit is the word <i>dash</i> as well (<c>O5-2</c> is
///     <i>O five dash two</i>). A later group that is letters or an identifier (<c>R2-D2</c>, <c>A4-sized</c>,
///     <c>MP3-player</c>) leaves the token alone.
///     </para>
///     <para>
///     A lower-case prefix before either form (<c>pre-SCP-035</c>, <c>post-SCP-4715</c>, <c>pre-WW2</c>) is a word of its
///     own: it stays as written and the hyphen is replaced together with the first spelled letters of the tail, so
///     <c>pre-SCP-035</c> is <i>pre S C P zero three five</i> (not a hyphenated compound with a pause before the number).
///     A prefix has one to eight letters with at least one lower-case letter; a tail whose name is not spelled capitals
///     (<c>pre-COVID-19</c>) is left to the other rules.
///     </para>
///     <para>
///     A Roman numeral is read as a cardinal in two contexts only. A short name joined to a numeral by a hyphen
///     (<c>AR-II</c>, <c>MK-IV</c>: one to three capitals, at least one of them not a numeral letter, a hyphen and a
///     canonical numeral of two or more letters, value 2 to 39) is the spelled letters and the cardinal
///     (<i>A R two</i>), like the digits of <c>SCP-184</c>. The numeral itself is read by
///     <see cref="TryReadRomanNumeral"/>, which accepts only the canonical form and only 1 to 39, so a word that has
///     only numeral letters (<c>MIX</c>, <c>CIVIL</c>, <c>DID</c>, <c>LCD</c>, <c>MD</c>) never matches; the context of
///     a numeral after a designator noun (<see cref="IsRomanDesignator"/>) is decided by the caller.
///     </para>
///     The class is stateless and thread-safe. Every span has only capital letters or letters, single spaces and no digit,
///     comma, colon, semicolon or whitespace.
/// </remarks>
internal static class AlphanumericTokenRecognizer
{
    /// <summary>The longest token that is examined.</summary>
    internal const int MaxTokenLength = 12;

    /// <summary>The most letters in one run of an identifier.</summary>
    private const int MaxLetterRun = 3;

    /// <summary>The most digits in one run of an identifier or after a hyphen.</summary>
    private const int MaxDigitRun = 4;

    /// <summary>The most digits that are read as a cardinal; a run of four digits is read in year style, a longer one is not recognized.</summary>
    private const int MaxCardinalRun = 3;

    /// <summary>The most tens (<c>X</c>) of a Roman numeral that is read: XXXIX is 39.</summary>
    private const int MaxRomanTens = 3;

    /// <summary>The fewest letters of a Roman numeral read after a hyphen: a single letter is never a numeral there.</summary>
    private const int MinRomanLetters = 2;

    /// <summary>The Roman numerals of the units, I to IX, at the index of their value (index 0 is no units).</summary>
    private static readonly string[] RomanUnits = ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX"];

    /// <summary>
    ///     The singular nouns that number a member of a series, so that a numeral after one of them is its number
    ///     (<c>Class III</c>, <c>Chapter IV</c>): a closed class of the nouns of divisions, grades and versions.
    /// </summary>
    private static readonly string[] RomanDesignators =
    [
        "class", "level", "type", "phase", "chapter", "part", "volume", "act", "scene", "stage", "tier", "grade",
        "category", "section", "book", "appendix", "article", "mark",
    ];

    /// <summary>
    ///     Finds the spans of a token that is an identifier of capital letters and digits.
    /// </summary>
    /// <param name="token">The token's characters.</param>
    /// <param name="tokenStart">The offset of the token in the text; the spans index the text.</param>
    /// <returns>The spans in text order (letters spelled, digits read), or <see langword="null"/> when the token is not an identifier.</returns>
    internal static IReadOnlyList<NumericSpan>? RecognizeIdentifier(ReadOnlySpan<char> token, int tokenStart)
    {
        // A possessive tail stays as written after the last spoken word (B12's)
        token = WithoutPossessive(token);
        if (token.Length < 2 || token.Length > MaxTokenLength || token[0] is not (>= 'A' and <= 'Z'))
        {
            return null;
        }

        // First pass: the token must be alternating runs of capital letters and digits, within the limits
        var runs = 0;
        var hasDigits = false;
        var position = 0;
        while (position < token.Length)
        {
            var isLetter = token[position] is >= 'A' and <= 'Z';
            var end = position;
            while (end < token.Length && (isLetter ? token[end] is >= 'A' and <= 'Z' : token[end] is >= '0' and <= '9'))
            {
                end++;
            }

            var length = end - position;
            if (length == 0 || length > (isLetter ? MaxLetterRun : MaxDigitRun))
            {
                return null;
            }

            hasDigits |= !isLetter;
            runs++;
            position = end;
        }

        if (!hasDigits || runs < 2)
        {
            return null;
        }

        // Second pass: one span per run
        var spans = new List<NumericSpan>(runs);
        position = 0;
        while (position < token.Length)
        {
            var isLetter = token[position] is >= 'A' and <= 'Z';
            var end = position;
            while (end < token.Length && (isLetter ? token[end] is >= 'A' and <= 'Z' : token[end] is >= '0' and <= '9'))
            {
                end++;
            }

            var run = token[position..end];
            spans.Add(isLetter
                ? new NumericSpan(tokenStart + position, run.Length, SpelledLetters(run), NormalizationKind.Initialism)
                : new NumericSpan(tokenStart + position, run.Length, ReadDigits(run), NormalizationKind.Number));
            position = end;
        }

        return spans;
    }

    /// <summary>
    ///     Finds the spans of a token that is a name joined to a number by a hyphen.
    /// </summary>
    /// <param name="token">The token's characters.</param>
    /// <param name="tokenStart">The offset of the token in the text; the spans index the text.</param>
    /// <returns>
    ///     The spans in text order: the spelled letters when the name is one to three capitals (or the spans of an
    ///     identifier name such as <c>O5</c>, then only digit groups follow), then each hyphen with the
    ///     group after it (digits read as a number, an identifier such as <c>T2</c> spelled and read); or
    ///     <see langword="null"/> when the token is not of the form letters, hyphen, one to three digits (one to four after
    ///     spelled capitals), optionally more hyphenated groups after spelled capitals, and optionally a possessive
    ///     <c>'s</c>, which is left as written after the last spoken word.
    /// </returns>
    internal static IReadOnlyList<NumericSpan>? RecognizeHyphenatedNumber(ReadOnlySpan<char> token, int tokenStart)
    {
        var body = WithoutPossessive(token);
        var hyphen = body.IndexOf('-');
        if (hyphen < 1 || body.Length > MaxTokenLength + MaxDigitRun)
        {
            return null;
        }

        // The name before the first hyphen: letters, or an identifier of letters and digits (O5-2, B12-3, MK12-3)
        var letters = body[..hyphen];
        var identifierName = RecognizeIdentifier(letters, tokenStart);
        var capitals = letters.Length <= MaxLetterRun;
        if (identifierName is null)
        {
            foreach (var character in letters)
            {
                if (!(character is >= 'a' and <= 'z' or >= 'A' and <= 'Z'))
                {
                    return null;
                }

                capitals &= character is >= 'A' and <= 'Z';
            }
        }
        else
        {
            capitals = true;
        }

        // The spelled letters of an identifier, then each group in place of its hyphen: separate words, no joint
        var spans = new List<NumericSpan>(4);
        if (identifierName is not null)
        {
            spans.AddRange(identifierName);
        }
        else if (capitals)
        {
            spans.Add(new NumericSpan(tokenStart, hyphen, SpelledLetters(letters), NormalizationKind.Initialism));
        }

        // A hyphen between a digit and a digit is the word dash (SCP-049-2 is "zero four nine dash two", O5-2 is
        // "O five dash two"); the hyphen between letters and digits is not spoken, as before
        var previousEndsWithDigit = identifierName is not null && letters[^1] is >= '0' and <= '9';
        var position = hyphen;
        while (position < body.Length)
        {
            var next = body[(position + 1)..].IndexOf('-');
            var end = next < 0 ? body.Length : position + 1 + next;
            var group = body[(position + 1)..end];
            if (group.IsEmpty)
            {
                return null;
            }

            var dash = previousEndsWithDigit && group[0] is >= '0' and <= '9';
            if (AllDigits(group))
            {
                // The first group is the number of the name; a later one only after spelled capitals (SCP-093-7)
                if (group.Length > (capitals ? MaxDigitRun : MaxCardinalRun) || (position != hyphen && !capitals))
                {
                    return null;
                }

                if (dash)
                {
                    spans.Add(new NumericSpan(tokenStart + position, 1, "dash", NormalizationKind.Symbol));
                    spans.Add(new NumericSpan(tokenStart + position + 1, group.Length, ReadDigits(group), NormalizationKind.Number));
                }
                else
                {
                    spans.Add(new NumericSpan(tokenStart + position, end - position, ReadDigits(group), NormalizationKind.Number));
                }
            }
            else if (identifierName is null && capitals && position != hyphen && (IsCapitals(group) || RecognizeIdentifier(group, tokenStart + position + 1) is not null))
            {
                // A later identifier group (SCP-093-T2, SCP-093-EX): its letters and digits, the first span taking the hyphen
                var groupSpans = IsCapitals(group)
                    ? [new NumericSpan(tokenStart + position + 1, group.Length, SpelledLetters(group), NormalizationKind.Initialism)]
                    : RecognizeIdentifier(group, tokenStart + position + 1)!;
                var first = groupSpans[0];
                spans.Add(first with { Start = first.Start - 1, Length = first.Length + 1 });
                for (var i = 1; i < groupSpans.Count; i++)
                {
                    spans.Add(groupSpans[i]);
                }
            }
            else
            {
                return null;
            }

            previousEndsWithDigit = group[^1] is >= '0' and <= '9';
            position = end;
        }

        return spans;
    }

    /// <summary>
    ///     Finds the spans of a token that is a lower-case prefix, a hyphen and an identifier or a hyphenated number
    ///     whose name is spelled capitals (<c>pre-SCP-035</c>, <c>anti-SCP-4715</c>, <c>pre-WW2</c>, <c>post-MP3</c>).
    /// </summary>
    /// <param name="token">The token's characters.</param>
    /// <param name="tokenStart">The offset of the token in the text; the spans index the text.</param>
    /// <returns>
    ///     The spans of the tail in text order, the first one widened to cover the hyphen after the prefix, which stays as
    ///     written and is a word of its own (<c>pre S C P zero three five</c>); or <see langword="null"/> when the token is
    ///     not of that form: the prefix is one to eight ASCII letters with at least one lower-case letter (so an
    ///     all-capital prefix such as <c>T</c> of <c>T-SQL</c> is not one), and the tail is an identifier or a hyphenated
    ///     number whose name is spelled capitals (a name such as <c>COVID</c> or <c>Catch</c> is left as written).
    /// </returns>
    internal static IReadOnlyList<NumericSpan>? RecognizePrefixed(ReadOnlySpan<char> token, int tokenStart)
    {
        var hyphen = token.IndexOf('-');
        if (hyphen < 1 || hyphen + 1 >= token.Length || !AcronymRecognizer.IsPrefix(token[..hyphen]))
        {
            return null;
        }

        var tail = token[(hyphen + 1)..];
        if (tail[0] is not (>= 'A' and <= 'Z'))
        {
            return null;
        }

        // The tail as the recognizers read it alone; a hyphenated number counts only when its name is spelled capitals
        var tailStart = tokenStart + hyphen + 1;
        var spans = RecognizeIdentifier(tail, tailStart) ?? RecognizeHyphenatedNumber(tail, tailStart);
        if (spans is null || spans[0].Kind != NormalizationKind.Initialism)
        {
            return null;
        }

        // The first span takes the hyphen, as the later groups of a hyphenated name do
        var result = new List<NumericSpan>(spans.Count) { spans[0] with { Start = spans[0].Start - 1, Length = spans[0].Length + 1 } };
        for (var i = 1; i < spans.Count; i++)
        {
            result.Add(spans[i]);
        }

        return result;
    }

    /// <summary>
    ///     Reads a Roman numeral written in capitals, strictly in its canonical form, from I (1) to XXXIX (39).
    /// </summary>
    /// <param name="token">The token's characters.</param>
    /// <param name="value">The value, 1 to 39, when this method returns <see langword="true"/>.</param>
    /// <returns>
    ///     <see langword="true"/> for the canonical numerals (up to three <c>X</c> and one of <c>I</c> to <c>IX</c>:
    ///     <c>II</c>, <c>IV</c>, <c>XIV</c>, <c>XXXIX</c>); <see langword="false"/> for everything else, lower or mixed
    ///     case, a non-canonical order (<c>IIII</c>, <c>VX</c>, <c>IXX</c>), a value above 39 (<c>XL</c>, <c>LVII</c>) and a
    ///     word that only has the letters of a numeral (<c>MIX</c>, <c>CIVIL</c>, <c>DID</c>, <c>LIVID</c>, <c>MI</c>, <c>DC</c>,
    ///     <c>CD</c>, <c>MD</c>, <c>CV</c>, <c>LCD</c>).
    /// </returns>
    internal static bool TryReadRomanNumeral(ReadOnlySpan<char> token, out int value)
    {
        value = 0;
        var tens = 0;
        while (tens < token.Length && tens < MaxRomanTens && token[tens] == 'X')
        {
            tens++;
        }

        var rest = token[tens..];
        for (var unit = 0; unit < RomanUnits.Length; unit++)
        {
            if (rest.SequenceEqual(RomanUnits[unit]) && (tens > 0 || unit > 0))
            {
                value = (tens * 10) + unit;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a word is a designator noun: a noun that numbers one member of a series, so that a Roman numeral
    ///     after it is its number (<c>Class III</c>, <c>Type II</c>, <c>Chapter IV</c>).
    /// </summary>
    /// <param name="word">The word's characters, in any letter case.</param>
    /// <returns><see langword="true"/> for a word of the closed class of singular designator nouns.</returns>
    internal static bool IsRomanDesignator(ReadOnlySpan<char> word)
    {
        foreach (var designator in RomanDesignators)
        {
            if (word.Equals(designator, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Finds the spans of a token that is a short name joined to a Roman numeral by a hyphen (<c>AR-II</c>, <c>MK-IV</c>).
    /// </summary>
    /// <param name="token">The token's characters.</param>
    /// <param name="tokenStart">The offset of the token in the text; the spans index the text.</param>
    /// <returns>
    ///     The two spans in text order - the spelled letters, then the hyphen with the numeral read as a cardinal - or
    ///     <see langword="null"/> when the token is not one to three capitals with at least one letter that is not a
    ///     numeral letter (so <c>CD-II</c> and <c>X-II</c> are left), a hyphen and a canonical Roman numeral of two or more
    ///     letters with a value of 2 to 39, optionally followed by a possessive <c>'s</c>, which is left as written.
    /// </returns>
    internal static IReadOnlyList<NumericSpan>? RecognizeHyphenatedRoman(ReadOnlySpan<char> token, int tokenStart)
    {
        var body = WithoutPossessive(token);
        var hyphen = body.IndexOf('-');
        if (hyphen is < 1 or > MaxLetterRun || hyphen + 1 >= body.Length)
        {
            return null;
        }

        // The name: capitals, not only the letters of a numeral
        var letters = body[..hyphen];
        var onlyNumeralLetters = true;
        foreach (var character in letters)
        {
            if (character is not (>= 'A' and <= 'Z'))
            {
                return null;
            }

            onlyNumeralLetters &= character is 'I' or 'V' or 'X' or 'L' or 'C' or 'D' or 'M';
        }

        var numeral = body[(hyphen + 1)..];
        if (onlyNumeralLetters || numeral.Length < MinRomanLetters || !TryReadRomanNumeral(numeral, out var value) || value < 2)
        {
            return null;
        }

        return
        [
            new NumericSpan(tokenStart, hyphen, SpelledLetters(letters), NormalizationKind.Initialism),
            new NumericSpan(tokenStart + hyphen, body.Length - hyphen, NumberVerbalizer.Cardinal(value.ToString(CultureInfo.InvariantCulture)), NormalizationKind.Number),
        ];
    }

    /// <summary>
    ///     Removes a possessive tail (<c>'s</c> or <c>’s</c>) from the end of a token.
    /// </summary>
    /// <param name="token">The token's characters.</param>
    /// <returns>The token without the tail, or the token itself when it has none.</returns>
    private static ReadOnlySpan<char> WithoutPossessive(ReadOnlySpan<char> token) =>
        token.Length > 2 && token[^1] == 's' && token[^2] is '\'' or '\u2019' ? token[..^2] : token;

    /// <summary>
    ///     Tells whether a group is one to three capital letters.
    /// </summary>
    /// <param name="group">The group's characters.</param>
    /// <returns><see langword="true"/> for <c>T</c>, <c>EX</c>, <c>ABC</c>.</returns>
    private static bool IsCapitals(ReadOnlySpan<char> group)
    {
        if (group.Length is 0 or > MaxLetterRun)
        {
            return false;
        }

        foreach (var character in group)
        {
            if (character is not (>= 'A' and <= 'Z'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Tells whether a group is only ASCII digits.
    /// </summary>
    /// <param name="group">The group's characters.</param>
    /// <returns><see langword="true"/> when the group is not empty and has only digits.</returns>
    private static bool AllDigits(ReadOnlySpan<char> group)
    {
        foreach (var character in group)
        {
            if (character is not (>= '0' and <= '9'))
            {
                return false;
            }
        }

        return !group.IsEmpty;
    }
    /// <summary>
    ///     Reads a run of digits by the identifier convention: four digits without a leading zero in year style (the
    ///     year verbalizer's reading, <c>2639</c> is <i>twenty six thirty nine</i>), a cardinal when it has at most
    ///     three digits and no leading zero, digit by digit otherwise (a leading zero).
    /// </summary>
    /// <param name="digits">The ASCII digits.</param>
    /// <returns>The spoken words.</returns>
    private static string ReadDigits(ReadOnlySpan<char> digits)
    {
        if (digits.Length == MaxDigitRun && digits[0] != '0')
        {
            return NumberVerbalizer.YearStyle(digits);
        }

        return digits.Length <= MaxCardinalRun && (digits.Length == 1 || digits[0] != '0')
            ? NumberVerbalizer.Cardinal(digits)
            : NumberVerbalizer.Digits(digits);
    }

    /// <summary>
    ///     Writes capital letters as a spelled sequence separated by single spaces.
    /// </summary>
    /// <param name="letters">The capital letters.</param>
    /// <returns>The letter sequence, for example <c>M P</c>.</returns>
    private static string SpelledLetters(ReadOnlySpan<char> letters)
    {
        var spoken = new char[(letters.Length * 2) - 1];
        for (var i = 0; i < letters.Length; i++)
        {
            spoken[i * 2] = letters[i];
            if (i > 0)
            {
                spoken[(i * 2) - 1] = ' ';
            }
        }

        return new string(spoken);
    }
}
