using System.Globalization;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The facts the numeric rules of the decision table (groups T-00 to T-08, T-13 and T-15) test: whether a cue word stands before or
///     after a number, whether digit groups have the shape of a date, a version, a phone number or a clock time, whether a unit or a
///     counted noun follows. Each fact is a pure test over the <see cref="CueContext"/> (or the digit groups of a
///     <see cref="NumericPiece"/>) that gives a condition of a rule its name, so a rule block of <see cref="DecisionTable"/> reads
///     like the catalog; a fact never builds a <see cref="Reading"/>. Stateless and thread-safe.
/// </summary>
internal static class NumericFacts
{
    /// <summary>The characters that join dashed digit groups: a hyphen and an en dash.</summary>
    internal static readonly char[] DashSeparators = ['-', '\u2013'];

    /// <summary>The characters that join the sides of a times sign: <c>x</c>, <c>X</c> and <c>×</c>.</summary>
    internal static readonly char[] TimesSeparators = ['x', 'X', '\u00D7'];

    /// <summary>The exponent markers of scientific notation: <c>e</c> and <c>E</c>.</summary>
    internal static readonly char[] ExponentMarkers = ['e', 'E'];

    /// <summary>The cue groups whose words are ordinary words, never a letter code (<c>OF 500</c>, <c>NOT 250</c>).</summary>
    private static readonly CueGroup[] WordCueGroups =
        [CueGroup.Year, CueGroup.Quantity, CueGroup.Approximator, CueGroup.InitialismLead, CueGroup.FunctionWord, CueGroup.Pronoun];

    // ---- Shapes of digit groups -------------------------------------------------------------------------------------------

    /// <summary>
    ///     Tells whether a number piece is three digit groups that the date test T-00 decides: the year (four digits) comes
    ///     first, or last after two groups of at most two digits, or the last group has two digits and every group is zero-padded or the separator is a slash.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a shape T-03.6, T-04.1 and T-05.2 hand to T-00; a dotted year-first shape is a version, not a date.</returns>
    internal static bool IsDateShaped(CueContext cue, int index)
    {
        if (cue[index].PrefixLength > 0 || !TrySplitGroups(cue.SpanOf(index), out var first, out var second, out var third, out var separator))
        {
            return false;
        }

        if (first.Length == 4)
        {
            return separator != '.';
        }

        var yearLast = third.Length == 4 && first.Length <= 2 && second.Length <= 2;
        return yearLast || (third.Length == 2 && IsShortYearDate(first, second, separator));
    }

    /// <summary>
    ///     Tells whether two groups before a two-digit year make a date: both are zero-padded, or the separator is a slash.
    /// </summary>
    /// <param name="first">The first group.</param>
    /// <param name="second">The second group.</param>
    /// <param name="separator">The separator between the groups.</param>
    /// <returns><see langword="true"/> for a shape that may take a two-digit year.</returns>
    internal static bool IsShortYearDate(ReadOnlySpan<char> first, ReadOnlySpan<char> second, char separator) =>
        (first.Length == 2 && second.Length == 2) || separator == '/';

    /// <summary>
    ///     Tells whether three dashed groups look like a date: two groups of at most two digits and the others of two or four.
    /// </summary>
    /// <param name="groups">The three digit groups.</param>
    /// <returns><see langword="true"/> for the shapes <c>2024-13-01</c> and <c>13-13-2024</c>, not for a phone or SSN shape.</returns>
    internal static bool IsDateLiteralShape(string[] groups) =>
        groups.Length == 3 && groups[1].Length <= 2 && groups[0].Length is <= 2 or 4 && groups[2].Length is <= 2 or 4;

    /// <summary>
    ///     Splits characters into exactly three groups of digits joined by one kind of separator.
    /// </summary>
    /// <param name="text">The characters, digits and separators only.</param>
    /// <param name="first">The first group.</param>
    /// <param name="second">The second group.</param>
    /// <param name="third">The third group.</param>
    /// <param name="separator">The separator; an en dash is reported as a hyphen.</param>
    /// <returns><see langword="true"/> for three non-empty groups with two equal separators.</returns>
    internal static bool TrySplitGroups(ReadOnlySpan<char> text, out ReadOnlySpan<char> first, out ReadOnlySpan<char> second, out ReadOnlySpan<char> third, out char separator)
    {
        first = second = third = default;
        separator = '\0';
        var firstEnd = IndexOfNonDigit(text, 0);
        var secondEnd = firstEnd < 0 ? -1 : IndexOfNonDigit(text, firstEnd + 1);
        if (firstEnd <= 0 || secondEnd < 0 || IndexOfNonDigit(text, secondEnd + 1) >= 0)
        {
            return false;
        }

        var one = text[firstEnd] == '\u2013' ? '-' : text[firstEnd];
        var two = text[secondEnd] == '\u2013' ? '-' : text[secondEnd];
        if (one != two || secondEnd == firstEnd + 1 || secondEnd == text.Length - 1)
        {
            return false;
        }

        first = text[..firstEnd];
        second = text[(firstEnd + 1)..secondEnd];
        third = text[(secondEnd + 1)..];
        separator = one;
        return true;
    }

    /// <summary>
    ///     Finds the first character at or after an index that is not an ASCII digit.
    /// </summary>
    /// <param name="text">The characters.</param>
    /// <param name="from">The index to start at; may be the length of the text.</param>
    /// <returns>The index, or -1 when every remaining character is a digit.</returns>
    internal static int IndexOfNonDigit(ReadOnlySpan<char> text, int from)
    {
        for (var i = from; i < text.Length; i++)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Reads two day/month groups in one order.
    /// </summary>
    /// <param name="first">The first group.</param>
    /// <param name="second">The second group.</param>
    /// <param name="dayFirst">Whether the first group is the day.</param>
    /// <param name="month">The month, 1 to 12, when the order is valid.</param>
    /// <param name="day">The day, 1 to 31, when the order is valid; the day need not exist in the month (2/30).</param>
    /// <returns><see langword="true"/> when both groups have one or two digits and the month and day are in range.</returns>
    internal static bool TryOrder(ReadOnlySpan<char> first, ReadOnlySpan<char> second, bool dayFirst, out int month, out int day)
    {
        month = 0;
        day = 0;
        if (first.Length > 2 || second.Length > 2)
        {
            return false;
        }

        var a = int.Parse(first, NumberStyles.None, CultureInfo.InvariantCulture);
        var b = int.Parse(second, NumberStyles.None, CultureInfo.InvariantCulture);
        month = dayFirst ? b : a;
        day = dayFirst ? a : b;
        return month is >= 1 and <= 12 && day is >= 1 and <= 31;
    }

    /// <summary>
    ///     Tells whether eight digits right after a date cue are a date <c>yyyymmdd</c> (T-04.1, compact form): no leading zero and a valid month and day.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="digits">The digits.</param>
    /// <param name="month">The month when the digits are a date.</param>
    /// <param name="day">The day when the digits are a date.</param>
    /// <returns><see langword="true"/> for a compact date.</returns>
    internal static bool IsCompactDate(CueContext cue, int index, ReadOnlySpan<char> digits, out int month, out int day)
    {
        month = 0;
        day = 0;
        return digits.Length == 8 && digits[0] != '0' && cue.PreviousIs(CueGroup.Date, index) && TryOrder(digits[4..6], digits[6..], dayFirst: false, out month, out day);
    }

    /// <summary>
    ///     Tells whether dotted groups are one to three digits followed by groups of exactly three (<c>1.234.567</c>), the shape of thousands separators.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns><see langword="true"/> for two to five such groups.</returns>
    internal static bool IsThousandsGroups(string[] groups) =>
        groups.Length is >= 2 and <= 5 && groups[0].Length is >= 1 and <= 3 && groups.Skip(1).All(group => group.Length == 3);

    /// <summary>
    ///     Tells whether two dotted groups are a clock time <c>h.mm</c>: a meridiem after, or a time cue before with an hour from 1 to 12 that no counted noun follows.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="groups">The digit groups.</param>
    /// <param name="prefix">The sign glued before the first group, or <c>'\0'</c>.</param>
    /// <returns><see langword="true"/> for a clock time.</returns>
    internal static bool IsClockTime(CueContext cue, int index, string[] groups, char prefix)
    {
        if (groups.Length != 2 || prefix != '\0' || groups[0].Length is not (1 or 2) || groups[1].Length != 2 || groups[1][0] > '5')
        {
            return false;
        }

        var hour = int.Parse(groups[0], NumberStyles.None, CultureInfo.InvariantCulture);
        return NumericReadings.IsClockRange(hour, int.Parse(groups[1], NumberStyles.None, CultureInfo.InvariantCulture)) && (MeridiemAfter(cue, index) || (cue.PreviousIs(CueGroup.Time, index) && hour is >= 1 and <= 12 && !IsCountedAfter(cue, index)));
    }

    /// <summary>
    ///     Tells whether colon groups are a time of day and reads it.
    /// </summary>
    /// <param name="groups">The two or three groups.</param>
    /// <param name="words">The words of the time; empty when the groups are no time.</param>
    /// <returns><see langword="true"/> for an hour of 1 or 2 digits up to 24 and minutes and seconds of two digits up to 59.</returns>
    internal static bool TryClock(string[] groups, out string words)
    {
        words = string.Empty;
        var valid = groups.Length is 2 or 3 && groups.All(group => group.Length > 0 && group.All(char.IsAsciiDigit))
            && groups[0].Length <= 2 && groups.Skip(1).All(group => group.Length == 2 && group[0] <= '5');
        if (valid && !NumericReadings.IsClockRange(int.Parse(groups[0], CultureInfo.InvariantCulture), int.Parse(groups[1], CultureInfo.InvariantCulture)))
        {
            valid = false;
        }

        if (valid && groups[0] == "24" && groups.Skip(1).Any(group => group != "00"))
        {
            valid = false;
        }

        if (valid)
        {
            words = NumericReadings.Clock(groups[0], groups[1], groups.Length == 3 ? groups[2] : string.Empty);
        }

        return valid;
    }

    /// <summary>
    ///     Tells whether two numbers look like a blood pressure reading: the first from 70 to 260, the second from 40 to 140 and smaller.
    /// </summary>
    internal static bool IsPressureLike(string left, string right) =>
        left.Length is 2 or 3 && right.Length is 2 or 3
        && int.Parse(left, CultureInfo.InvariantCulture) is >= 70 and <= 260
        && int.Parse(right, CultureInfo.InvariantCulture) is >= 40 and <= 140
        && int.Parse(left, CultureInfo.InvariantCulture) > int.Parse(right, CultureInfo.InvariantCulture);

    /// <summary>
    ///     Tells whether two plain numbers are a fraction smaller than one (<c>1/2</c>, <c>3/4</c>).
    /// </summary>
    internal static bool IsFractionBelowOne(string numerator, string denominator) =>
        numerator.Length is >= 1 and <= 9 && denominator.Length is >= 1 and <= 9 && numerator.All(char.IsAsciiDigit) && denominator.All(char.IsAsciiDigit)
        && long.Parse(numerator, CultureInfo.InvariantCulture) < long.Parse(denominator, CultureInfo.InvariantCulture);

    /// <summary>
    ///     Tells whether two plain numbers of two digits make a hundred (<c>70/30</c>).
    /// </summary>
    internal static bool IsSplitOfHundred(string left, string right) =>
        left.Length == 2 && right.Length == 2 && int.Parse(left, CultureInfo.InvariantCulture) + int.Parse(right, CultureInfo.InvariantCulture) == 100;

    /// <summary>
    ///     Tells whether a price word stands before two dotted groups that are an amount with no currency sign (<c>paid 8.45</c>): the second group has two digits and no unit or counted noun follows.
    /// </summary>
    internal static bool IsBarePrice(CueContext cue, int index, string[] groups, char prefix) =>
        groups.Length == 2 && prefix == '\0' && groups[0].Length is >= 1 and <= 9 && groups[1].Length == 2
        && CueBefore(cue, index, CueGroup.PriceVerb) && !cue.Is(CueGroup.For, cue.Previous(index)) && !IsCountedAfter(cue, index);

    /// <summary>
    ///     Tells whether a number with a decimal point and then a comma has the comma after the fraction digits (<c>1.234,5</c>, <c>1,234.5,6</c>): the part before the comma is
    ///     a number as written and the digits after it follow the comma.
    /// </summary>
    internal static bool IsDecimalThenComma(string text)
    {
        var dot = text.IndexOf('.', StringComparison.Ordinal);
        var comma = text.LastIndexOf(',');
        return dot > 0 && comma > dot + 1 && comma < text.Length - 1 && comma == text.IndexOf(',', dot + 1) && IsPlainAmount(text[..comma]) && text[(comma + 1)..].All(char.IsAsciiDigit);
    }

    /// <summary>
    ///     Tells whether text is a number with comma thousands separators and at most one decimal point, which <see cref="NumericReadings.Amount"/> reads.
    /// </summary>
    internal static bool IsPlainAmount(string text) =>
        text.Length > 0 && text.Count(c => c == '.') <= 1 && text.All(c => char.IsAsciiDigit(c) || c is '.' or ',')
        && char.IsAsciiDigit(text[^1]) && text.Any(char.IsAsciiDigit) && !text.Contains(",,", StringComparison.Ordinal);

    /// <summary>
    ///     Finds the end of the number that starts at an index: digits, with a point or comma (and a colon for a clock time) between digits.
    /// </summary>
    internal static int NumberEnd(string text, int start, bool clock)
    {
        var end = start;
        while (end < text.Length && (char.IsAsciiDigit(text[end]) || IsNumberJoint(text, end, clock)))
        {
            end++;
        }

        return end;
    }

    /// <summary>
    ///     Tells whether the character at an index joins two digits of one number: a point or comma (and a colon for a clock time) with a digit after it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the character.</param>
    /// <param name="clock">Whether a colon joins too.</param>
    /// <returns><see langword="true"/> for a joint inside a number.</returns>
    private static bool IsNumberJoint(string text, int index, bool clock) =>
        (text[index] is '.' or ',' || (clock && text[index] == ':')) && index + 1 < text.Length && char.IsAsciiDigit(text[index + 1]);

    /// <summary>
    ///     Tells whether an amount after a euro sign uses European separators: a comma and two decimals, or only dots in groups of three.
    /// </summary>
    internal static bool IsEuropean(string number)
    {
        var comma = number.LastIndexOf(',');
        return (comma >= 0 && number.Length - comma - 1 == 2) || (comma < 0 && number.Contains('.', StringComparison.Ordinal) && IsThousandsGroups(number.Split('.')));
    }

    /// <summary>
    ///     Tells whether four digits are a round hundred from 1100 to 9900: not a thousand, not starting with 0.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns><see langword="true"/> for <c>1500</c>, not for <c>2000</c> or <c>0100</c>.</returns>
    internal static bool IsRoundHundred(ReadOnlySpan<char> digits) =>
        digits.Length == 4 && digits[0] != '0' && digits[1] != '0' && digits[2..].SequenceEqual("00");

    /// <summary>
    ///     Tells whether three digit groups are a number with a letter suffix that names an identifier: no sign, one to
    ///     <see cref="Verbalizers.MaxCardinalDigits"/> digits with no separator and one to three letters (<c>12B</c>, <c>4U</c>).
    /// </summary>
    /// <param name="sign">The sign words of the number, or empty.</param>
    /// <param name="number">The number before the suffix.</param>
    /// <param name="suffix">The letters after it.</param>
    internal static bool IsLetteredIdentifier(string sign, string number, string suffix) =>
        sign.Length == 0 && number.Length is > 0 and <= Verbalizers.MaxCardinalDigits && number.All(char.IsAsciiDigit)
        && suffix.Length is > 0 and <= 3 && suffix.All(char.IsAsciiLetter);

    // ---- Cue words before and after a piece -------------------------------------------------------------------------------

    /// <summary>
    ///     Tells whether a cue word stands before a piece directly, after a copula (<c>the odds were 2/1</c>) or after a joining word (<c>moved to 12/11</c>).
    /// </summary>
    internal static bool CueBefore(CueContext cue, int index, CueGroup group)
    {
        var previous = cue.Previous(index);
        return cue.PreviousIs(group, index)
            || IsCopulaCue(cue, index, group)
            || (previous >= 0 && cue.IsCue(CueGroup.FunctionWord, previous, CuePosition.Either) && cue.PreviousIs(group, previous));
    }

    /// <summary>
    ///     Tells whether a cue word stands after a piece directly or after a joining word (<c>3:1 by volume</c>, <c>1:1 of water</c>).
    /// </summary>
    internal static bool CueAfter(CueContext cue, int index, CueGroup group)
    {
        var next = cue.Next(index);
        return cue.NextIs(group, index) || (next >= 0 && cue.IsCue(CueGroup.FunctionWord, next, CuePosition.Either) && cue.NextIs(group, next));
    }

    /// <summary>
    ///     Tells whether a cue word stands within the three words before a piece.
    /// </summary>
    internal static bool WithinBefore(CueContext cue, int index, CueGroup group) =>
        AnyOfThree(cue, index, at => cue.PreviousIs(group, at));

    /// <summary>
    ///     Tells whether a test holds for a piece or for one of the two pieces before it.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="start">The index of the first piece to test; negative for none.</param>
    /// <param name="test">The test of one piece, given its index.</param>
    internal static bool AnyOfThree(CueContext cue, int start, Func<int, bool> test)
    {
        var at = start;
        for (var hop = 0; hop < 3 && at >= 0; hop++)
        {
            if (test(at))
            {
                return true;
            }

            at = cue.Previous(at);
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a cue group has a word before a copula that stands before the piece (<c>The code is 2134</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="group">The cue group.</param>
    /// <returns><see langword="true"/> for a cue word, a verb of the auxiliary list, then the piece.</returns>
    internal static bool IsCopulaCue(CueContext cue, int index, CueGroup group)
    {
        var verb = cue.Previous(index);
        return verb >= 0 && cue.IsCue(CueGroup.Auxiliary, verb, CuePosition.Either) && cue.PreviousIs(group, verb);
    }

    /// <summary>
    ///     Tells whether a plural noun that is no container or unit follows a piece (<c>3/4 jobs</c>).
    /// </summary>
    internal static bool PluralNounAfter(CueContext cue, int index)
    {
        var next = index + 1;
        if (next >= cue.Count || cue[next].Shape != PieceShape.Word)
        {
            return false;
        }

        var word = cue.Word(next);
        var plural = word.Length > 3 && char.IsLower(word[0]) && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal)
            && !cue.IsCue(CueGroup.FunctionWord, next, CuePosition.Either) && !cue.IsCue(CueGroup.Auxiliary, next, CuePosition.Either)
            && !cue.IsCue(CueGroup.MeasureVerb, next, CuePosition.Either) && !cue.IsCue(CueGroup.Container, next, CuePosition.Either);
        return (plural || cue.NextIs(CueGroup.CountedNoun, index)) && !cue.Data.TryGetUnit(word, out _);
    }

    /// <summary>
    ///     Tells whether a piece of digits is counted: a counted noun, magnitude word, unit, currency or percent follows it.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> when the word after the piece makes it a quantity.</returns>
    internal static bool IsCountedAfter(CueContext cue, int index)
    {
        var next = cue.Next(index);
        if (next < 0 || cue[next].Shape == PieceShape.Punct)
        {
            return false;
        }

        var word = cue.Word(next);
        return cue.NextIs(CueGroup.CountedNoun, index) || cue.NextIs(CueGroup.Magnitude, index) || cue.Data.TryGetUnit(word, out _) || cue.Data.TryGetCurrency(word, out _);
    }

    /// <summary>
    ///     Tells whether a meridiem follows a piece: <c>pm</c>, <c>p.m.</c> or a letter A or P, a period and M (<c>P. M.</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a listed meridiem or the spaced form.</returns>
    internal static bool MeridiemAfter(CueContext cue, int index)
    {
        var next = cue.Next(index);
        if (next < 0)
        {
            return false;
        }

        var word = cue.Word(next);
        if (cue.Data.TryGetZone(word, ZoneKind.Meridiem, out _))
        {
            return true;
        }

        return word.Length == 1 && (char.ToLowerInvariant(word[0]) is 'a' or 'p') && next + 2 < cue.Count
            && cue.Text[cue[next + 1].Start] == '.' && cue.Word(next + 2).Equals("m", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Tells whether a period touches the end of a piece.
    /// </summary>
    internal static bool IsPeriodAfter(CueContext cue, int index) =>
        index + 1 < cue.Count && cue.TouchesNext(index) && cue[index + 1].Shape == PieceShape.Punct && cue.Word(index + 1) == ".";

    /// <summary>
    ///     Tells whether a number and a letter are a video resolution: three or four digits (no leading zero) and a <c>p</c> or an <c>i</c> (<c>720p</c>, <c>1080p</c>, <c>1080i</c>).
    /// </summary>
    /// <param name="number">The digits before the suffix.</param>
    /// <param name="suffix">The letters after them.</param>
    /// <returns><see langword="true"/> for a resolution.</returns>
    internal static bool IsVideoResolution(string number, string suffix) =>
        number.Length is 3 or 4 && number[0] != '0' && suffix is "p" or "i";

    /// <summary>
    ///     Tells whether a digit piece is the number of a book of the Bible that a capitalized book name follows (<c>2 Kings</c>, <c>1 Cor.</c>, <c>1 John</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for the digit 1, 2 or 3 before a book name.</returns>
    internal static bool IsBookNumber(CueContext cue, int index)
    {
        var next = cue.Next(index);
        return cue[index].Shape == PieceShape.Digits && cue[index].Length == 1 && cue[index].PrefixLength == 0 && cue.SpanOf(index)[0] is >= '1' and <= '3'
            && next >= 0 && IsCapitalized(cue, next) && cue.IsCue(CueGroup.Book, next, CuePosition.Before);
    }

    /// <summary>
    ///     Tells whether an operator of the symbol table (an equals sign, a division sign, a plus) follows the pair a times sign joins within the next pieces (<c>3 x 4 = 12</c>, <c>3 × 4 ÷ 2</c>): a calculation.
    /// </summary>
    internal static bool OperatorAfter(CueContext cue, int index)
    {
        for (var at = index + 2; at <= index + 5 && at < cue.Count && cue[at].Shape != PieceShape.Punct; at++)
        {
            if (cue.Data.TryGetSymbol(cue.Word(at), SymbolContext.Operand, out _))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether the word score, scored or scores stands within three words before a piece (<c>Scored 6/8</c>): a rating, not a game score.
    /// </summary>
    internal static bool ScoreNounBefore(CueContext cue, int index) =>
        AnyOfThree(cue, cue.Previous(index), at => cue.Word(at).StartsWith("score", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///     Tells whether a K stands before a noun that keeps the letter (<c>5K race</c>, <c>4K display</c>).
    /// </summary>
    internal static bool KNameAfter(CueContext cue, int index)
    {
        var next = cue.Next(index);
        return next >= 0 && cue.Data.TryGetNameToken(cue.Word(next), out var token) && token.Kind == NameTokenKind.KName;
    }

    /// <summary>
    ///     Tells whether a running word stands within three words before a piece (<c>ran the 10K</c>, <c>the race is 10K long</c>).
    /// </summary>
    internal static bool RunBefore(CueContext cue, int index) =>
        AnyOfThree(cue, cue.Previous(index), at => cue.IsExact(CueGroup.Running, at));

    /// <summary>
    ///     Tells whether a number follows another counted time unit directly (<c>2 h 15 min</c>), which makes it the "and" part of a duration.
    /// </summary>
    internal static bool FollowsDuration(CueContext cue, int index) =>
        index >= 2 && cue[index - 1].Shape == PieceShape.Word && cue[index - 2].Shape == PieceShape.Digits
        && cue.Data.GetUnits(cue.Word(index - 1)).Any(unit => unit.Family == UnitFamily.Time);

    // ---- Units ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Finds the unit a symbol after (or glued to) a number stands for: the reading that needs no cue, or the one whose cue group stands around the number.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="numberIndex">The index of the number piece.</param>
    /// <param name="unitIndex">The index of the unit piece (the number piece when they are glued).</param>
    /// <param name="symbol">The unit symbol as written.</param>
    /// <returns>The unit, or <see langword="null"/> when the symbol is no unit here.</returns>
    internal static UnitInfo? FindUnit(CueContext cue, int numberIndex, int unitIndex, string symbol)
    {
        UnitInfo? plain = null;

        // The period of an abbreviation (4 in. long) is looked through, and it marks the inch symbol: a bare "in" after a number has none;
        // a temperature word may stand before a joining word or a copula (dropped to -5 C, the high is 72 F)
        var period = IsPeriodAfter(cue, unitIndex);
        var after = period && !(unitIndex + 2 < cue.Count && cue.StartsSentence(unitIndex + 2)) ? unitIndex + 1 : unitIndex;
        foreach (var unit in cue.Data.GetUnits(symbol))
        {
            if (unit.LetterCue is not { } group)
            {
                plain = unit;
            }
            else if (UnitCueStands(cue, unit, group, numberIndex, after) || IsInchSymbolReading(cue, symbol, period, numberIndex, unitIndex))
            {
                return unit;
            }
        }

        return plain;
    }

    /// <summary>
    ///     Tells whether the cue group of an ambiguous unit stands around the number: before it (a temperature word may stand further back), or after the unit.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="unit">The unit reading.</param>
    /// <param name="group">The cue group that selects the reading.</param>
    /// <param name="numberIndex">The index of the number piece.</param>
    /// <param name="after">The index after which the following cue is looked for.</param>
    /// <returns><see langword="true"/> when the cue is there.</returns>
    private static bool UnitCueStands(CueContext cue, UnitInfo unit, CueGroup group, int numberIndex, int after) =>
        (unit.Family == UnitFamily.Temperature ? CueBefore(cue, numberIndex, group) : cue.PreviousIs(group, numberIndex) || RangeStartHasCue(cue, group, numberIndex)) || cue.NextIs(group, after);

    /// <summary>
    ///     Tells whether the number is the end of a range (<c>from 20 to 60 nm</c>) whose first number has the cue group before it.
    /// </summary>
    private static bool RangeStartHasCue(CueContext cue, CueGroup group, int numberIndex) =>
        numberIndex >= 2 && cue.Word(numberIndex - 1) is var connector && IsRangeConnector(connector) && cue[numberIndex - 2].Shape is PieceShape.Digits or PieceShape.Number && cue.PreviousIs(group, numberIndex - 2);

    /// <summary>Tells whether a word joins the two ends of a range (<c>to</c>, <c>through</c>, <c>and</c>, <c>or</c>), in any case.</summary>
    private static bool IsRangeConnector(string word) =>
        word.Equals("to", StringComparison.OrdinalIgnoreCase) || word.Equals("through", StringComparison.OrdinalIgnoreCase)
        || word.Equals("and", StringComparison.OrdinalIgnoreCase) || word.Equals("or", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Tells whether an inch symbol (<c>in</c>) is the inch here: it has a period, an inch mark around it, or a determiner before the number and a noun after.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="symbol">The unit symbol as written.</param>
    /// <param name="period">Whether a period follows the symbol.</param>
    /// <param name="numberIndex">The index of the number piece.</param>
    /// <param name="unitIndex">The index of the unit piece.</param>
    /// <returns><see langword="true"/> for the inch.</returns>
    private static bool IsInchSymbolReading(CueContext cue, string symbol, bool period, int numberIndex, int unitIndex) =>
        cue.Data.IsExact(CueGroup.InchSymbol, symbol)
        && (period || IsInchSymbolHere(cue, numberIndex, unitIndex) || (cue.PreviousIs(CueGroup.Determiner, numberIndex) && NounFollows(cue, unitIndex, numberIndex)));

    /// <summary>
    ///     Tells whether the two words "per cent", the percent sign written out, stand at an index.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece that may be <c>per</c>.</param>
    /// <returns><see langword="true"/> for <c>per</c> and <c>cent</c>.</returns>
    internal static bool IsPerCent(CueContext cue, int index) =>
        index + 1 < cue.Count && cue.IsCue(CueGroup.PercentWord, index, CuePosition.Before) && cue.IsCue(CueGroup.PercentWord, index + 1, CuePosition.After);

    /// <summary>
    ///     Tells whether a bare <c>in</c> after a number can only be the inch symbol: glued to the number and no determiner after it (<c>5in on each side</c>, but <c>5in the box</c> is a preposition),
    ///     or spaced with the text or sentence ending after it, another <c>in</c> or an auxiliary verb following (<c>I read 5 in</c>, <c>3 in in diameter</c>, <c>36 in should be</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="numberIndex">The index of the number piece.</param>
    /// <param name="unitIndex">The index of the unit piece (the number piece when they are glued).</param>
    /// <returns><see langword="true"/> when the word cannot be a preposition here.</returns>
    internal static bool IsInchSymbolHere(CueContext cue, int numberIndex, int unitIndex)
    {
        var after = unitIndex + 1;
        var next = cue.Next(unitIndex);
        if (unitIndex == numberIndex)
        {
            return !cue.IsCue(CueGroup.Determiner, next, CuePosition.Before);
        }

        return after >= cue.Count || cue[after].Shape == PieceShape.Punct || cue.Data.IsExact(CueGroup.InchSymbol, cue.Word(after)) || cue.IsCue(CueGroup.Auxiliary, next, CuePosition.Either);
    }

    /// <summary>
    ///     Tells whether a unit symbol is written in the plural (<c>lbs</c>, <c>hrs</c>, <c>oz</c>), which stays plural before a noun: the labels read <c>5 lbs. lean beef</c> and <c>2 oz. flour</c> as plurals.
    /// </summary>
    internal static bool IsWrittenPlural(CueContext cue, string symbol, bool period) =>
        cue.Data.IsExact(CueGroup.WrittenPlural, symbol) && period
        || (symbol.Length > 2 && symbol[^1] == 's' && cue.Data.GetUnits(symbol).Any(unit => cue.Data.GetUnits(symbol[..^1]).Any(single => single.Singular == unit.Singular)));

    /// <summary>
    ///     Tells whether a noun follows a quantity, which makes its unit singular (<c>a 10 km walk</c>): a lower-case content word of two or more letters that is no function word, auxiliary
    ///     or verb of a measure; a dimension word (<c>a 10 m long room</c>) only after a determiner.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="lastIndex">The index of the last piece of the quantity.</param>
    /// <param name="numberIndex">The index of the number piece.</param>
    internal static bool NounFollows(CueContext cue, int lastIndex, int numberIndex)
    {
        var follow = lastIndex + 1 + (IsPeriodAfter(cue, lastIndex) ? 1 : 0);
        if (follow >= cue.Count || cue.StartsSentence(follow) || cue[follow].Shape is not (PieceShape.Word or PieceShape.Hyphenated) || cue[follow].Length < 2 || IsCapitalized(cue, follow)
            || cue.IsCue(CueGroup.FunctionWord, follow, CuePosition.Either) || cue.IsCue(CueGroup.Auxiliary, follow, CuePosition.Either)
            || cue.IsCue(CueGroup.MeasureVerb, follow, CuePosition.Either))
        {
            return false;
        }

        // A dimension word (a 10 m long room) is attributive only after a determiner and only when a noun follows it too (a 10 m long and 4 m wide room is plural)
        return !cue.IsCue(CueGroup.Dimension, follow, CuePosition.After)
            || ((cue.PreviousIs(CueGroup.Determiner, numberIndex) || cue.PreviousIs(CueGroup.Modifier, numberIndex)) && NounFollows(cue, follow, numberIndex));
    }

    /// <summary>
    ///     Tells whether a range word and a number with the same closing mark follow a number glued to a unit mark (<c>5° to 10°</c>): the first number leaves the unit word to the second.
    /// </summary>
    internal static bool IsRangeStart(CueContext cue, int index) =>
        index + 2 < cue.Count && cue.IsExact(CueGroup.To, index + 1) && cue.SpanOf(index + 2)[^1] == cue.SpanOf(index)[^1];

    /// <summary>
    ///     Tells whether a unit, a size noun or a dimension stands after a pair of numbers (<c>3 x 4 cm</c>, <c>2 x 4 inch</c>): the times sign is then "by".
    /// </summary>
    internal static bool HasSizeCue(CueContext cue, int index) =>
        cue.NextIs(CueGroup.DimensionNoun, index) || cue.NextIs(CueGroup.Dimension, index) || (index + 1 < cue.Count && FindUnit(cue, index, index + 1, cue.Word(index + 1)) is not null);

    /// <summary>
    ///     Tells whether a unit letter stands before a noun it cannot measure, or a <c>g</c> beside a force word (<c>3d printer</c>, <c>5g force</c>): a label.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="suffix">The unit letter.</param>
    internal static bool IsLabelUnit(CueContext cue, int index, string suffix) =>
        cue.NextIs(CueGroup.LabelNoun, index) || (suffix == "g" && (cue.PreviousIs(CueGroup.Force, index) || cue.NextIs(CueGroup.Force, index)));

    /// <summary>
    ///     Tells whether the letter after a number is a magnitude letter that no unit takes in this context (<c>5M</c>, <c>10k</c>): an <c>m</c> needs a counted noun after it.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="number">The number before the suffix.</param>
    /// <param name="suffix">The letters after it.</param>
    internal static bool IsMagnitudeContext(CueContext cue, int index, string number, string suffix) =>
        IsPlainAmount(number) && FindUnit(cue, index, index, suffix)?.LetterCue is null && (suffix != "m" || IsCountedAfter(cue, index));

    // ---- Version, identifier and phone cues (T-01 to T-04) ----------------------------------------------------------------

    /// <summary>
    ///     Tells whether a version cue stands before dotted groups: a leading <c>v</c>, a version word or a product name (<c>Python 3.12</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="prefix">The character glued before the first group, or <c>'\0'</c>.</param>
    internal static bool HasVersionCue(CueContext cue, int index, char prefix) =>
        prefix is 'v' or 'V' || cue.PreviousIs(CueGroup.Version, index) || IsProductBefore(cue, cue.Previous(index));

    /// <summary>
    ///     Tells whether a piece directly before is a product name that is a version cue (<c>Python</c>, <c>iOS</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece before; negative for none.</param>
    /// <returns><see langword="true"/> for a name listed as a product.</returns>
    internal static bool IsProductBefore(CueContext cue, int neighbor) =>
        neighbor >= 0 && cue.Data.TryGetNameToken(cue.Word(neighbor), out var token) && token.Kind == NameTokenKind.Product;

    /// <summary>
    ///     Tells whether dotted groups are a section number: a section word before, or two groups after a letter code (a citation).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="groups">The digit groups.</param>
    internal static bool IsSectionNumber(CueContext cue, int index, string[] groups) =>
        cue.PreviousIs(CueGroup.Section, index) || (groups.Length == 2 && IsLetterCode(cue, cue.Previous(index)));

    /// <summary>
    ///     Tells whether a hash sign stands directly before a piece.
    /// </summary>
    internal static bool IsHashBefore(CueContext cue, int index)
    {
        var previous = cue.Previous(index);
        return previous >= 0 && cue.Word(previous) == "#";
    }

    /// <summary>
    ///     Tells whether dotted groups are a phone number: a phone shape of three or more groups, or of two groups after a call cue.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="groups">The digit groups.</param>
    /// <param name="prefix">The character glued before the first group, or <c>'\0'</c>.</param>
    internal static bool IsPhoneNumberShape(CueContext cue, int index, string[] groups, char prefix) =>
        (groups.Length >= 3 || cue.PreviousIs(CueGroup.Phone, index)) && TechnicalReadings.IsPhoneShape(groups, prefix);

    /// <summary>
    ///     Tells whether a euro sign stands before dotted groups of exactly three digits after the first (<c>€1.234.567</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="groups">The digit groups.</param>
    internal static bool IsEuroThousands(CueContext cue, int index, string[] groups)
    {
        var previous = cue.Previous(index);
        return IsThousandsGroups(groups) && previous >= 0 && cue.Word(previous) == "\u20AC";
    }

    /// <summary>
    ///     Tells whether a version cue follows a number, directly (<c>1.2 or later</c> through a joining word).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for <c>later</c> or <c>or later</c> after the piece.</returns>
    internal static bool IsLaterAfter(CueContext cue, int index)
    {
        var next = cue.Next(index);
        return cue.NextIs(CueGroup.Version, index) || (next >= 0 && cue.IsCue(CueGroup.FunctionWord, next, CuePosition.Either) && cue.NextIs(CueGroup.Version, next));
    }

    /// <summary>
    ///     Tells whether two dotted groups are a batting average (<c>.375</c>): an empty first group, three digits and a batting cue next to it.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="groups">The digit groups.</param>
    internal static bool IsBattingAverage(CueContext cue, int index, string[] groups) =>
        groups.Length == 2 && groups[0].Length == 0 && groups[1].Length == 3 && (cue.PreviousIs(CueGroup.Batting, index) || cue.NextIs(CueGroup.Batting, index));

    /// <summary>
    ///     Tells whether an identifier head (not a plural set noun such as pages) stands before dashed groups that carry no sign.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="prefix">The character glued before the first group, or <c>'\0'</c>.</param>
    /// <param name="contiguous">Whether a contiguous-set noun (pages) stands before the piece.</param>
    internal static bool IsIdentifierDashed(CueContext cue, int index, char prefix, bool contiguous) =>
        prefix == '\0' && !contiguous && (cue.PreviousIs(CueGroup.Identifier, index) || cue.PreviousIs(CueGroup.PairLabel, index));

    /// <summary>
    ///     Tells whether dashed groups are an SSN <c>3-2-4</c>, a card <c>4-4-4-4</c> or an ISBN, which are read with pauses and no dash.
    /// </summary>
    /// <param name="prefix">The character glued before the first group, or <c>'\0'</c>.</param>
    /// <param name="shape">The digit counts of the groups, as <see cref="TechnicalReadings.ShapeOf"/> writes them.</param>
    /// <param name="groups">The digit groups.</param>
    internal static bool IsPausedGroupShape(char prefix, string shape, string[] groups) =>
        prefix == '\0' && (shape is "324" or "4444" || TechnicalReadings.IsIsbn(groups));

    /// <summary>
    ///     Tells whether a bare digit group of three to six digits is the ending of a card or account number: it follows <c>ending in</c>, <c>ends in</c> or <c>last four</c>,
    ///     also through a colon or a few filler words (<c>the last four digits are 4242</c>) (R71).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="digits">The digits.</param>
    /// <returns><see langword="true"/> for the ending of a card or account number.</returns>
    internal static bool IsEndingDigits(CueContext cue, int index, ReadOnlySpan<char> digits)
    {
        if (digits.Length is < 3 or > 6)
        {
            return false;
        }

        var words = EndingCueWords(cue, index);
        if (words.Count < 2)
        {
            return false;
        }

        // Only "ends in" lets an exact thousand stand as a value ("The calendar ends in 3000"); "ending in" and "last four" always name digits
        var endsIn = words[0] == "in" && words[1] == "ends";
        var endingIn = words[0] == "in" && words[1] == "ending";
        var lastFour = words[0] == "four" && words[1] == "last";
        return endingIn || lastFour || (endsIn && !IsExactThousand(digits));
    }

    /// <summary>
    ///     Collects the words before a digit piece for <see cref="IsEndingDigits"/>, nearest first, through marks and a few filler words.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns>At most four lower-case words.</returns>
    private static List<string> EndingCueWords(CueContext cue, int index)
    {
        var words = new List<string>(4);
        for (var k = index - 1; k >= 0 && k >= index - 8 && words.Count < 4; k--)
        {
            if (cue[k].Shape == PieceShape.Punct || cue.Word(k) is "#" or "-" or "\u2013" or "*")
            {
                continue;
            }

            var word = cue.Word(k).ToLowerInvariant();
            if (word is "digits" or "digit" or "are" or "is" or "was" or "were" or "the" or "of" or "card" or "account" or "number")
            {
                continue;
            }

            words.Add(word);
        }

        return words;
    }

    /// <summary>
    ///     Tells whether four digits are an exact thousand (<c>3000</c>).
    /// </summary>
    private static bool IsExactThousand(ReadOnlySpan<char> digits) =>
        digits.Length == 4 && digits[1] == '0' && digits[2] == '0' && digits[3] == '0';

    /// <summary>
    ///     Tells whether a bare digit group of three to six digits is an issue or pull request number: it follows <c>PR</c>, <c>issue</c> or <c>pull request</c> (R64).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="digits">The digits.</param>
    /// <returns><see langword="true"/> for an issue or pull request number.</returns>
    internal static bool IsIssueReference(CueContext cue, int index, ReadOnlySpan<char> digits)
    {
        var before = cue.Previous(index);
        if (digits.Length is < 3 or > 6 || before < 0)
        {
            return false;
        }

        var word = cue.Word(before);
        if (word.Equals("PR", StringComparison.Ordinal) || word.Equals("PRs", StringComparison.Ordinal) || word.Equals("issue", StringComparison.OrdinalIgnoreCase) || word.Equals("issues", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var earlier = cue.Previous(before);
        return earlier >= 0 && word.Equals("request", StringComparison.OrdinalIgnoreCase) && cue.Word(earlier).Equals("pull", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Tells whether a bare digit group is a letter-free identifier by its cue: a head word, a call cue, a street, a letter code or such a word after a copula.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for an identifier cue.</returns>
    internal static bool IsIdentifierCue(CueContext cue, int index)
    {
        var previous = cue.Previous(index);
        var head = cue.PreviousIs(CueGroup.Identifier, index) || IsCopulaCue(cue, index, CueGroup.Identifier) || IsLabelBefore(cue, index, CueGroup.Identifier);
        return ((head || IsCitationNumber(cue, index)) && !IsCountedAfter(cue, index)) || cue.PreviousIs(CueGroup.Phone, index) || IsShortcode(cue, index, previous) || IsStreetNumber(cue, index)
            || IsStreetWord(cue, previous) || IsLetterCode(cue, previous) || IsAircraftModel(cue, index);
    }

    /// <summary>
    ///     Tells whether a bare number is a number of a legal citation: a capitalized dotted abbreviation and its period right before it (<c>42 U.S.C. 7401</c>, <c>H.R. 1234</c>), or one that
    ///     another number follows (<c>410 U.S. 113</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a number of a citation.</returns>
    internal static bool IsCitationNumber(CueContext cue, int index)
    {
        var after = index + 1;
        return (IsCitationAbbreviation(cue, index - 2) && cue[index - 1].Shape == PieceShape.Punct && cue.Word(index - 1) == ".")
            || (after + 2 < cue.Count && IsCitationAbbreviation(cue, after) && cue.Word(after + 1) == "." && cue[after + 2].Shape == PieceShape.Digits);
    }

    /// <summary>
    ///     Tells whether a piece is a capitalized abbreviation of letters and periods that its own period touches (<c>U.S.C.</c>, <c>H.R.</c>).
    /// </summary>
    private static bool IsCitationAbbreviation(CueContext cue, int index) =>
        index >= 0 && cue[index].Shape == PieceShape.DottedLetters && char.IsUpper(cue.Text[cue[index].Start]) && cue.TouchesNext(index);

    /// <summary>
    ///     Tells whether a head of a fixed format, a secret or an established name (<c>port</c>, <c>PIN</c>, <c>code</c>, <c>Boeing</c>) stands before a number directly, after a copula (<c>the code was 1001</c>)
    ///     or as a label (<c>code: 1001</c>), so that the thousand reading of a designation (R55) leaves the number alone.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a fixed-number head.</returns>
    internal static bool IsFixedNumberHead(CueContext cue, int index) =>
        cue.PreviousIs(CueGroup.FixedNumber, index) || IsCopulaCue(cue, index, CueGroup.FixedNumber) || IsLabelBefore(cue, index, CueGroup.FixedNumber);

    /// <summary>
    ///     Tells whether a number follows "to" after a phone word within three words (<c>Text STOP to 55555</c>), unless a counted noun follows it: a short code to send a message to.
    /// </summary>
    internal static bool IsShortcode(CueContext cue, int index, int previous) =>
        cue.Is(CueGroup.To, previous) && WithinBefore(cue, index, CueGroup.Phone) && !IsCountedAfter(cue, index);

    /// <summary>
    ///     Tells whether a listed aircraft model stands after a determiner (<c>the 747</c>), which reads it as a name unless a counted noun follows.
    /// </summary>
    internal static bool IsAircraftModel(CueContext cue, int index) =>
        cue.PreviousIs(CueGroup.Determiner, index) && cue.Data.TryGetIdiom(cue.Word(index), out var model) && model.Kind == IdiomKind.Aircraft && !IsCountedAfter(cue, index);

    /// <summary>
    ///     Tells whether an identifier head or a letter head stands before a piece (<c>Room 4U</c>, <c>Gate 12B</c>).
    /// </summary>
    internal static bool HasLetterHeadBefore(CueContext cue, int index) =>
        cue.PreviousIs(CueGroup.LetterHead, index) || cue.PreviousIs(CueGroup.Identifier, index);

    /// <summary>
    ///     Tells whether a street type follows a number, directly or after one or two capitalized name words (<c>110 Broad St.</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the number.</param>
    /// <returns><see langword="true"/> for a street number.</returns>
    internal static bool IsStreetNumber(CueContext cue, int index)
    {
        var first = cue.Next(index);
        var second = first >= 0 && IsCapitalized(cue, first) ? cue.Next(first) : -1;
        if (IsStreetWord(cue, first))
        {
            return true;
        }

        return second >= 0 && (IsStreetWord(cue, second) || (IsCapitalized(cue, second) && IsStreetWord(cue, cue.Next(second))));
    }

    /// <summary>
    ///     Tells whether a piece is a street type (<c>St</c>, <c>Ave</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece; negative for none.</param>
    /// <returns><see langword="true"/> for a word listed as a street type.</returns>
    internal static bool IsStreetWord(CueContext cue, int neighbor) =>
        neighbor >= 0 && cue[neighbor].Shape == PieceShape.Word && cue.Data.GetPlaces(cue.Word(neighbor)).Any(place => place.Kind == PlaceKind.Street);

    /// <summary>
    ///     Tells whether a piece is a word that starts with a capital letter.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece.</param>
    /// <returns><see langword="true"/> for a capitalized word.</returns>
    internal static bool IsCapitalized(CueContext cue, int neighbor) => cue[neighbor].Shape == PieceShape.Word && char.IsUpper(cue.Text[cue[neighbor].Start]);

    /// <summary>
    ///     Tells whether a piece is a letter code (<c>NGC</c>, <c>GTX</c>, <c>HD</c>): two or more capitals that are no ordinary word or month.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece; negative for none.</param>
    /// <returns><see langword="true"/> for a letter code.</returns>
    internal static bool IsLetterCode(CueContext cue, int neighbor) =>
        neighbor >= 0
        && (cue[neighbor].Shape is PieceShape.Capitals or PieceShape.Roman)
        && cue[neighbor].Length >= 2
        && !IsMonth(cue, neighbor)
        && !Array.Exists(WordCueGroups, group => cue.IsCue(group, neighbor, CuePosition.Before));

    /// <summary>
    ///     Tells whether four digits are a military time by their cue: a time word after (not after a duration or quantity word), or a time word before and a round hour with a leading zero.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="digits">The digits.</param>
    /// <returns><see langword="true"/> for a military time.</returns>
    internal static bool IsMilitaryTimeCue(CueContext cue, int index, ReadOnlySpan<char> digits) =>
        NumericReadings.IsMilitaryTime(digits)
        && (IsTimeBeforeWord(cue, index) || IsZeroHundredAfterTimeWord(cue, index, digits));

    /// <summary>
    ///     Tells whether a time word follows a number that no duration or quantity word precedes (<c>0530 hours</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a number before a time word.</returns>
    private static bool IsTimeBeforeWord(CueContext cue, int index) =>
        cue.NextIs(CueGroup.Time, index) && !cue.PreviousIs(CueGroup.Duration, index) && !cue.PreviousIs(CueGroup.Quantity, index);

    /// <summary>
    ///     Tells whether a time word precedes a number of the form <c>0n00</c> (<c>at 0600</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="digits">The digits.</param>
    /// <returns><see langword="true"/> for a round hour after a time word.</returns>
    private static bool IsZeroHundredAfterTimeWord(CueContext cue, int index, ReadOnlySpan<char> digits) =>
        cue.PreviousIs(CueGroup.Time, index) && digits[0] == '0' && digits[2..].SequenceEqual("00");

    /// <summary>
    ///     Tells whether three or four digits are an hour and minutes written with no colon before a meridiem (<c>500 PM</c>, <c>1050 AM</c>, <c>0715 AM</c>): an hour from 1 to 12 and minutes up to 59.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="digits">The digits.</param>
    /// <returns><see langword="true"/> for a compact clock time.</returns>
    internal static bool IsCompactClock(CueContext cue, int index, ReadOnlySpan<char> digits) =>
        digits.Length is 3 or 4 && digits[^2] <= '5' && MeridiemAfter(cue, index)
        && int.Parse(digits[..^2], NumberStyles.None, CultureInfo.InvariantCulture) is >= 1 and <= 12;

    // ---- Year cues (T-01.4) -----------------------------------------------------------------------------------------------

    /// <summary>
    ///     Tells whether a year cue makes a bare digit group a year (T-01.4): three digits only with an era word after, four digits by any year cue.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="digits">The digits.</param>
    /// <param name="counted">Whether a counted noun, unit or magnitude word follows, which cancels the cue unless the number dates the noun (<c>1995 dollars</c>).</param>
    /// <returns><see langword="true"/> for a year.</returns>
    internal static bool IsYearCue(CueContext cue, int index, ReadOnlySpan<char> digits, bool counted)
    {
        if (digits[0] == '0' || digits.Length > 4 || IsValueContext(cue, index) || (counted && !cue.NextIs(CueGroup.DatedNoun, index)))
        {
            return false;
        }

        return digits.Length == 3 ? cue.NextIs(CueGroup.Year, index) : HasYearCue(cue, index);
    }

    /// <summary>
    ///     Tells whether any year cue stands around a four-digit number: a year word, a date, an event, a year list, a title or comma before, a label.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a year cue.</returns>
    internal static bool HasYearCue(CueContext cue, int index) =>
        cue.PreviousIs(CueGroup.Year, index) || cue.NextIs(CueGroup.Year, index) || cue.PreviousIs(CueGroup.Determiner, index)
        || IsDateContextBefore(cue, index) || IsEventYear(cue, index) || IsCopulaCue(cue, index, CueGroup.Year) || IsYearList(cue, index)
        || IsTitleBefore(cue, index) || IsYearAfterComma(cue, index) || IsLabelBefore(cue, index) || IsEnclosedYear(cue, index) || IsMonth(cue, cue.Next(index))
        || (cue.NextIs(CueGroup.Auxiliary, index) && cue.StartsSentence(index));

    /// <summary>
    ///     Tells whether a number from 1000 to 2099 stands alone in brackets or quotes (<c>(1999)</c>, <c>[1999]</c>, <c>"1999"</c>): a date set apart from the text.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for an enclosed year.</returns>
    internal static bool IsEnclosedYear(CueContext cue, int index) =>
        index > 0 && index + 1 < cue.Count && cue.SpanOf(index) is ['1', ..] or ['2', '0', ..] && cue.TouchesNext(index - 1) && cue.TouchesNext(index)
        && cue.Word(index - 1) is "(" or "[" or "\"" or "\u201C" && cue.Word(index + 1) is ")" or "]" or "\"" or "\u201D";

    /// <summary>
    ///     Tells whether a letter-digit token is a year word and four digits (<c>FY2027</c>, <c>CY2026</c>): a year after its letters, no chemical formula.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> for a year word glued to a year.</returns>
    internal static bool IsYearCode(CueContext cue, string token)
    {
        var digitAt = token.AsSpan().IndexOfAnyInRange('0', '9');
        return digitAt > 0 && token.Length - digitAt == 4 && token.AsSpan(digitAt).IndexOfAnyExceptInRange('0', '9') < 0 && cue.Data.IsCue(CueGroup.Year, token[..digitAt], CuePosition.Before);
    }

    /// <summary>
    ///     Tells whether a number is a value although a year cue stands before it: a quantity noun and "of" (<c>population of 1812</c>) or a joining word after a number that is no year (<c>1 to 1999</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a value context.</returns>
    internal static bool IsValueContext(CueContext cue, int index)
    {
        var joiner = cue.Previous(index);
        var earlier = cue.Previous(joiner);
        if (joiner < 0 || earlier < 0 || !cue.IsCue(CueGroup.FunctionWord, joiner, CuePosition.Either))
        {
            return false;
        }

        var ofQuantity = cue.Is(CueGroup.Of, joiner) && cue.IsCue(CueGroup.Quantity, earlier, CuePosition.Before);
        return ofQuantity || (cue[earlier].Shape is PieceShape.Digits or PieceShape.Number && cue[earlier].Length != 4);
    }

    /// <summary>
    ///     Tells whether a month, or a day after a month, stands before a piece, commas and periods looked through (<c>Dec 25, 2024</c>, <c>Mar. 2024</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a date context.</returns>
    internal static bool IsDateContextBefore(CueContext cue, int index)
    {
        var before = SkipBefore(cue, index, 2);
        if (before < 0)
        {
            return false;
        }

        var isDay = cue[before].Shape is PieceShape.Ordinal or PieceShape.Dashed || (cue[before].Shape == PieceShape.Digits && cue[before].Length <= 2)
            || NumericReadings.TryDayRange(cue, before, out _, out _);
        return IsMonth(cue, before) || (isDay && IsMonth(cue, SkipBefore(cue, before, 1))) || IsSpacedDayRangeEnd(cue, before);
    }

    /// <summary>
    ///     Tells whether a piece is the second day of a range written with a spaced dash after a month (<c>January 1st – 14th</c>), so a year after it is a year.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="end">The index of the second day.</param>
    private static bool IsSpacedDayRangeEnd(CueContext cue, int end)
    {
        var dash = end - 1;
        var start = dash - 1;
        return start >= 1 && cue[end].Shape is PieceShape.Ordinal or PieceShape.Digits && cue[dash].Shape == PieceShape.Symbol && cue.SpanOf(dash).IndexOfAnyExcept('-', '\u2013') < 0
            && NumericReadings.TryDayRangeSpaced(cue, dash, start, end, out _);
    }

    /// <summary>
    ///     Tells whether an approximator before a number follows an event word (<c>built about 1999</c>, <c>fell around 1066</c>), starts a sentence or is followed by a comma (<c>About 1840 it rent</c>) before a number in the year range.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for an approximate date of an event.</returns>
    internal static bool IsEventYear(CueContext cue, int index)
    {
        var approximator = cue.Previous(index);
        if (!cue.IsCue(CueGroup.Approximator, approximator, CuePosition.Before))
        {
            return false;
        }

        var inRange = cue.SpanOf(index) is ['1', ..] or ['2', '0', ..];
        var comma = cue.TouchesNext(index) && cue.Text[cue[index + 1].Start] == ',';
        var second = cue.Previous(approximator);
        return (inRange && (comma || cue.StartsSentence(approximator))) || cue.IsCue(CueGroup.Event, second, CuePosition.Before) || cue.IsCue(CueGroup.Event, cue.Previous(second), CuePosition.Before);
    }

    /// <summary>
    ///     Tells whether a joining word follows a year that a cue explains (<c>between 1984 and 1993</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for the second year of a list.</returns>
    internal static bool IsYearList(CueContext cue, int index)
    {
        var joiner = cue.Previous(index);
        var earlier = cue.Previous(joiner);
        return joiner >= 0 && earlier >= 0 && cue.IsCue(CueGroup.FunctionWord, joiner, CuePosition.Either)
            && cue[earlier].Shape == PieceShape.Digits && cue[earlier].Length == 4 && (cue.PreviousIs(CueGroup.Year, earlier) || IsDateContextBefore(cue, earlier) || IsEventYear(cue, earlier));
    }

    /// <summary>
    ///     Tells whether a capitalized word that starts no sentence stands before a number (<c>Windows Server 2022</c>, <c>Paris 2024</c>), the title of a work or event;
    ///     a numbered place name (a capitalized name word of three letters or more, a hyphen and digits: <c>Site-19</c>, <c>Area-51</c>, <c>Sector-7</c>) counts as such a word (R58).
    ///     A code in capitals (<c>SCP-3966</c>) and a one-letter head (<c>B-12</c>) do not.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a title before.</returns>
    internal static bool IsTitleBefore(CueContext cue, int index)
    {
        var previous = cue.Previous(index);
        return previous >= 0
            && (IsCapitalized(cue, previous) || IsNumberedPlaceName(cue, previous) || (cue[previous].Shape == PieceShape.ApostropheS && char.IsUpper(cue.Text[cue[previous].Start])))
            && !cue.StartsSentence(previous);
    }

    /// <summary>
    ///     Tells whether a piece is a numbered place name: a name word with a capital first letter and a lower-case rest of at least three letters, a hyphen and digits (<c>Site-19</c>, <c>Area-51</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece.</param>
    /// <returns><see langword="true"/> for a numbered place name.</returns>
    private static bool IsNumberedPlaceName(CueContext cue, int neighbor) =>
        cue[neighbor].Shape is PieceShape.Hyphenated or PieceShape.Mixed
        && cue.Word(neighbor).Split('-') is [var name, var number]
        && name.Length >= 3 && char.IsAsciiLetterUpper(name[0]) && name.Skip(1).All(char.IsAsciiLetterLower)
        && number.Length > 0 && number.All(char.IsAsciiDigit);

    /// <summary>
    ///     Tells whether a comma stands before a number after a name, an abbreviation, a year or a year word (<c>Smith et al., 1996</c>, <c>Montana, 2023</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a title comma or a year list.</returns>
    internal static bool IsYearAfterComma(CueContext cue, int index)
    {
        if (index < 2 || cue[index - 1].Shape != PieceShape.Punct || cue.Text[cue[index - 1].Start] != ',')
        {
            return false;
        }

        var before = cue[index - 2];
        var first = cue.Text[before.Start];
        return char.IsUpper(first) || first == '.' || (before.Shape == PieceShape.Digits && before.Length == 4) || cue.IsCue(CueGroup.Year, index - 2, CuePosition.Before);
    }

    /// <summary>
    ///     Tells whether a cue word and a colon stand before a number (<c>Year: 2026</c>, <c>Tests: 18/20</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="group">The cue group of the label word; the year words by default.</param>
    /// <returns><see langword="true"/> for a labeled number.</returns>
    internal static bool IsLabelBefore(CueContext cue, int index, CueGroup group = CueGroup.Year) =>
        index >= 2 && cue[index - 1].Shape == PieceShape.Punct && cue.Text[cue[index - 1].Start] == ':' && cue.IsCue(group, index - 2, CuePosition.Before);

    // ---- Slash, dash and colon pairs (T-04 to T-06) -----------------------------------------------------------------------

    /// <summary>
    ///     Tells whether a fraction follows a whole number that it does not touch (<c>1 1/2</c>), which makes it a mixed number.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the slash piece.</param>
    /// <param name="sign">The sign words of the fraction, or empty.</param>
    /// <param name="groups">The two groups.</param>
    internal static bool IsMixedNumberFraction(CueContext cue, int index, string sign, string[] groups) =>
        index > 0 && cue[index - 1].Shape == PieceShape.Digits && sign.Length == 0 && !cue.TouchesNext(index - 1) && IsFractionBelowOne(groups[0], groups[1]);

    /// <summary>
    ///     Tells whether a date cue stands before a numeric pair: a date word (also through a joining word or a copula), a weekday or month,
    ///     a clock time after, or an earlier date of a list (<c>on 1/2, 2/3 and 3/4</c>).
    /// </summary>
    internal static bool HasDateCue(CueContext cue, int index)
    {
        var at = index;
        for (var hop = 0; hop < 4 && at >= 0; hop++)
        {
            var before = SkipBefore(cue, at, 2);
            if (CueBefore(cue, at, CueGroup.Date)
                || (before >= 0 && !IsModalMay(cue, before) && cue.Data.TryGetCalendar(cue.Word(before), out _))
                || (at + 2 < cue.Count && cue.IsExact(CueGroup.AtMark, at + 1) && cue[at + 2].Shape == PieceShape.Colon))
            {
                return true;
            }

            at = PreviousSlashItem(cue, at);
        }

        return false;
    }

    /// <summary>
    ///     Finds the slash piece that stands before a piece in a list (<c>1/2, 2/3, and 3/4</c>).
    /// </summary>
    /// <returns>The index of the earlier piece, or -1.</returns>
    internal static int PreviousSlashItem(CueContext cue, int index)
    {
        var before = index - 1;
        if (cue.IsExact(CueGroup.Conjunction, before))
        {
            before--;
        }

        if (before >= 0 && cue[before].Shape == PieceShape.Punct && cue.Word(before) == ",")
        {
            before--;
        }

        return before >= 0 && before < index - 1 && cue[before].Shape == PieceShape.Slash ? before : -1;
    }

    /// <summary>
    ///     Tells whether a price verb stands before a sixpence shape (<c>2/6</c>, but not after "for" and not before "of"): old British money.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the slash piece.</param>
    /// <param name="left">The first number.</param>
    /// <param name="right">The second number.</param>
    internal static bool IsOldMoney(CueContext cue, int index, string left, string right) =>
        right == "6" && left.Length <= 3 && CueBefore(cue, index, CueGroup.PriceVerb) && !cue.Is(CueGroup.For, cue.Previous(index)) && !cue.Is(CueGroup.Of, index + 1);

    /// <summary>
    ///     Tells whether a counter or identifier head stands before a pair, or a counter noun after it (<c>Slide 3/10</c>).
    /// </summary>
    internal static bool HasCounterCue(CueContext cue, int index) =>
        cue.PreviousIs(CueGroup.Counter, index) || cue.PreviousIs(CueGroup.Identifier, index) || cue.NextIs(CueGroup.Counter, index);

    /// <summary>
    ///     Tells whether a pair of digits is a rating on a scale of five or ten (<c>5/5, would sip again</c>, <c>0/10 would not recommend</c>): the denominator is 5 or 10, the numerator
    ///     does not exceed it, a rating word follows in the same sentence, and the pair is no fraction of a thing (R73).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="left">The first number as written.</param>
    /// <param name="right">The second number as written.</param>
    /// <returns><see langword="true"/> for a rating written as a pair.</returns>
    internal static bool IsScaledRating(CueContext cue, int index, string left, string right)
    {
        if (right is not ("5" or "10") || left.Length > 2 || !left.All(char.IsAsciiDigit) || int.Parse(left, CultureInfo.InvariantCulture) > int.Parse(right, CultureInfo.InvariantCulture) || IsFractionContext(cue, index))
        {
            return false;
        }

        var would = false;
        for (var k = index + 1; k < cue.Count && k <= index + 8 && !cue.StartsSentence(k); k++)
        {
            if (cue[k].Shape == PieceShape.Punct)
            {
                continue;
            }

            var word = cue.Word(k).ToLowerInvariant();
            would |= word is "would" or "will";
            if (word is "stars" or "star" or "recommend" or "recommended" or "recommends" || (would && word == "again"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a rating, test or score word stands within three words before a pair (<c>she passed 0/5 of the tests</c>).
    /// </summary>
    internal static bool HasRatingCue(CueContext cue, int index) =>
        WithinBefore(cue, index, CueGroup.Rating) || ScoreNounBefore(cue, index) || IsLabelBefore(cue, index, CueGroup.Rating);

    /// <summary>
    ///     Tells whether a blood pressure cue (BP, pressure, mmHg) stands next to a pair.
    /// </summary>
    internal static bool HasBloodPressureCue(CueContext cue, int index) =>
        cue.NextIs(CueGroup.BloodPressure, index) || CueBefore(cue, index, CueGroup.BloodPressure);

    /// <summary>
    ///     Tells whether <c>of</c>, a container or a unit follows a pair (<c>1/2 of</c>, <c>1/2 cup</c>, <c>3/4 in</c>): a fraction.
    /// </summary>
    internal static bool IsFractionContext(CueContext cue, int index) =>
        cue.Is(CueGroup.Of, index + 1) || cue.NextIs(CueGroup.Container, index) || (index + 1 < cue.Count && FindUnit(cue, index, index + 1, cue.Word(index + 1)) is not null);

    /// <summary>
    ///     Tells whether a quantity word stands before a pair or a plural noun follows it (<c>3/4 jobs</c>).
    /// </summary>
    internal static bool HasQuantityCue(CueContext cue, int index) =>
        cue.PreviousIs(CueGroup.Quantity, index) || PluralNounAfter(cue, index);

    /// <summary>
    ///     Tells whether a ratio, odds or scale cue stands next to a pair, a score cue within three words before it, or odds are written "to win".
    /// </summary>
    internal static bool HasRatioCue(CueContext cue, int index) =>
        CueBefore(cue, index, CueGroup.Ratio) || cue.NextIs(CueGroup.Ratio, index) || WithinBefore(cue, index, CueGroup.Score)
        || (cue.Is(CueGroup.To, index + 1) && cue.IsExact(CueGroup.Win, index + 2));

    /// <summary>
    ///     Tells whether a month stands before two dashed numbers that can be days (<c>Jan. 1-3</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the dashed piece.</param>
    /// <param name="left">The first number.</param>
    /// <param name="right">The second number.</param>
    internal static bool IsDayRange(CueContext cue, int index, string left, string right) =>
        IsMonthBefore(cue, index) && left.Length <= 2 && right.Length <= 2;

    /// <summary>
    ///     Tells whether a range cue stands next to two dashed numbers: a contiguous-set noun, a range word before, a counted noun or a meridiem after.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the dashed piece.</param>
    /// <param name="contiguous">Whether a contiguous-set noun (pages) stands before the piece.</param>
    internal static bool HasRangeCue(CueContext cue, int index, bool contiguous) =>
        contiguous || cue.PreviousIs(CueGroup.Range, index) || IsCountedAfter(cue, index) || MeridiemAfter(cue, index);

    /// <summary>
    ///     Tells whether a duration cue stands before or after a colon time (<c>runs 1:30:15</c>).
    /// </summary>
    internal static bool HasDurationCue(CueContext cue, int index) =>
        CueBefore(cue, index, CueGroup.Duration) || cue.NextIs(CueGroup.Duration, index) || IsLabelBefore(cue, index, CueGroup.Duration);

    /// <summary>
    ///     Finds the word a ratio, aspect or score cue puts between the numbers of a colon pair, and the idea that says it.
    /// </summary>
    /// <returns><c>by</c> or <c>to</c>, or <see langword="null"/> when the pair is no ratio or score.</returns>
    internal static (string Word, string Idea)? ColonConnector(CueContext cue, int index, string text, bool clock)
    {
        if (cue.Is(CueGroup.Aspect, index + 1) || CueBefore(cue, index, CueGroup.Aspect))
        {
            return ("by", "I-35");
        }

        if (CueBefore(cue, index, CueGroup.Ratio) || CueAfter(cue, index, CueGroup.Ratio) || (!clock && WithinBefore(cue, index, CueGroup.Ratio)))
        {
            return ("to", "I-35");
        }

        // A clock-shaped pair is a score only right after a score word; any other pair is one within three words
        if (cue.PreviousIs(CueGroup.Score, index) || (!clock && WithinBefore(cue, index, CueGroup.Score)))
        {
            return ("to", "I-36");
        }

        return cue.Data.IsExact(CueGroup.AspectRatio, text) ? ("by", "I-35") : null;
    }

    /// <summary>
    ///     Tells whether a spaced <c>x</c> or <c>×</c> is read as "times" (I-45) and not as "by" (I-35): before a power of ten, after money, with an <c>=</c> after the pair,
    ///     or when no unit stands before it.
    /// </summary>
    internal static bool ReadsAsTimes(CueContext cue, int index)
    {
        var before = index - 1;
        var after = index + 1;
        return after >= cue.Count || cue[after].Shape == PieceShape.Punct
            || cue[after].Shape == PieceShape.Power
            || cue[before].PrefixLength > 0 || cue[after].PrefixLength > 0
            || OperatorAfter(cue, index) || cue.PreviousIs(CueGroup.Calculation, before)
            || (cue[before].Shape == PieceShape.Word && cue.Data.GetUnits(cue.Word(before)).Count == 0);
    }

    // ---- Months and days (T-13) -------------------------------------------------------------------------------------------

    /// <summary>
    ///     Tells whether a word is a month name with a day number directly before or after it, the shape group T-13 decides.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word piece.</param>
    /// <returns><see langword="true"/> for <c>May 5</c>, <c>5 Mar</c> and <c>Dec 25th</c>.</returns>
    internal static bool IsMonthBesideDay(CueContext cue, int index) =>
        IsMonthName(cue, cue.Word(index)) && !IsModalMay(cue, index)
        && (IsDayNumber(cue, DayAfterMonth(cue, index)) || IsDayNumber(cue, cue.Previous(index)) || IsMonthBeforeNumber(cue, index, DayAfterMonth(cue, index)));

    /// <summary>
    ///     Tells whether a month abbreviation stands before a number that is no day of the month: a year, an abbreviated year, a range of days or a day beyond 31
    ///     (<c>Dec 2026</c>, <c>Dec '26</c>, <c>Dec 11-12</c>, <c>Dec 32</c>), so the month is named and the number reads by its own rule.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the month word.</param>
    /// <param name="number">The index of the piece after it (a period of the abbreviation looked through); negative for none.</param>
    /// <returns><see langword="true"/> for an abbreviation before such a number.</returns>
    internal static bool IsMonthBeforeNumber(CueContext cue, int index, int number) =>
        number >= 0 && !cue.StartsSentence(number) && cue[number].PrefixLength == 0
        && cue.Data.TryGetCalendar(cue.Word(index), out var entry) && entry.Kind == CalendarKind.Month
        && !cue.Word(index).Equals(cue.Data.GetMonthName(entry.Number), StringComparison.OrdinalIgnoreCase)
        && cue[number].Shape switch
        {
            PieceShape.Digits => DayOf(cue, number) is < 1 or > 31,
            PieceShape.Dashed => true,
            PieceShape.Mixed or PieceShape.DigitsLetters => NumericReadings.TryDayRange(cue, number, out _, out _),
            PieceShape.LetterDigit => NumericReadings.AbbreviatedYear(cue.Word(number)) is not null,
            _ => false,
        };

    /// <summary>
    ///     Tells whether a piece is a number that can be a day of the month: one or two digits, or an ordinal.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece; negative for none.</param>
    /// <returns><see langword="true"/> for a short plain number or an ordinal.</returns>
    internal static bool IsDayNumber(CueContext cue, int neighbor) =>
        neighbor >= 0
        && (cue[neighbor].Shape == PieceShape.Ordinal
            || (cue[neighbor].Shape == PieceShape.Digits && cue[neighbor].Length <= 2 && cue[neighbor].PrefixLength == 0));

    /// <summary>
    ///     Tells whether a sentence boundary stands between a month word and the number after it, so that no date is read (the period of a listed abbreviation, <c>Jan. 5</c>, is no boundary).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the month word.</param>
    /// <param name="day">The index of the number after it.</param>
    internal static bool IsSentenceBoundaryAfterMonth(CueContext cue, int index, int day) =>
        cue.StartsSentence(day) && !(day > index + 1 && cue.Data.TryGetCalendar(cue.Word(index) + ".", out _));

    /// <summary>
    ///     Finds the piece after a month word, looking through the period of an abbreviation that touches it.
    /// </summary>
    /// <returns>The index of the piece, or -1 when the text ends.</returns>
    internal static int DayAfterMonth(CueContext cue, int index)
    {
        var next = index + 1;
        if (next < cue.Count && cue.TouchesNext(index) && cue[next].Shape == PieceShape.Punct && cue.Word(next) == ".")
        {
            next++;
        }

        return next < cue.Count ? next : -1;
    }

    /// <summary>
    ///     Tells whether a number piece is a day of the month (1 to 31) that a month word follows (<c>5 Jan</c>, <c>15th March</c>).
    /// </summary>
    internal static bool IsDayBeforeMonth(CueContext cue, int index)
    {
        var next = index + 1;
        var day = DayOf(cue, index);
        return cue[index].PrefixLength == 0 && day is >= 1 and <= 31 && next < cue.Count && cue[next].Shape is PieceShape.Word or PieceShape.Capitals
            && !cue.StartsSentence(next) && IsMonthName(cue, cue.Word(next)) && !IsModalMay(cue, next);
    }

    /// <summary>
    ///     Gets the leading digits of a day number piece (<c>5</c> of <c>5th</c>).
    /// </summary>
    internal static ReadOnlySpan<char> DayDigits(CueContext cue, int index)
    {
        var span = cue.SpanOf(index);
        var length = span.IndexOfAnyExceptInRange('0', '9');
        return length < 0 ? span : span[..length];
    }

    /// <summary>
    ///     Gets the day number of a piece that starts with one or two digits.
    /// </summary>
    /// <returns>The day, or 0 when the piece does not start with one or two digits.</returns>
    internal static int DayOf(CueContext cue, int index)
    {
        var digits = DayDigits(cue, index);
        return digits.Length is 1 or 2 && cue[index].Shape is PieceShape.Digits or PieceShape.Ordinal ? int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture) : 0;
    }

    /// <summary>
    ///     Tells whether a month name stands directly before a piece, a period of an abbreviation looked through (<c>Jan. 1-3</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a month before the piece.</returns>
    internal static bool IsMonthBefore(CueContext cue, int index) => IsMonth(cue, SkipBefore(cue, index, 1));

    /// <summary>
    ///     Gets the piece before an index, looking through up to a number of comma and period pieces.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="hops">The most punctuation pieces to look through.</param>
    /// <returns>The index of the piece, or -1 when the text starts.</returns>
    internal static int SkipBefore(CueContext cue, int index, int hops)
    {
        var before = index - 1;
        for (var hop = 0; hop < hops && before >= 0 && cue[before].Shape == PieceShape.Punct && (cue.Text[cue[before].Start] is ',' or '.'); hop++)
        {
            before--;
        }

        return before;
    }

    /// <summary>
    ///     Tells whether a piece is a month name or abbreviation in any case, or a range that ends in one (<c>September–November</c>, <c>2025–February</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece; negative for none.</param>
    /// <returns><see langword="true"/> for a month.</returns>
    internal static bool IsMonth(CueContext cue, int neighbor) =>
        neighbor >= 0 && !IsModalMay(cue, neighbor) && (IsMonthName(cue, cue.Word(neighbor)) || IsMonthRange(cue, neighbor));

    /// <summary>
    ///     Tells whether a word is a month name or abbreviation in any case, except the lower-case <c>may</c>, which is the verb and never the month (R57).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="word">The word.</param>
    /// <returns><see langword="true"/> for a month.</returns>
    internal static bool IsMonthName(CueContext cue, string word) =>
        cue.Data.TryGetCalendar(word, out var entry) && entry.Kind == CalendarKind.Month;

    /// <summary>
    ///     Tells whether a piece is <c>may</c> written with a lower-case first letter after a number and not before one: the modal verb, never the month (R57, <c>3 may enter</c>).
    ///     Before a number (<c>may 5</c>, <c>15 may 2027</c>) it stays the month (R5); <c>May</c>, <c>MAY</c> and every other month are not affected.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word piece.</param>
    /// <returns><see langword="true"/> for the modal <c>may</c>.</returns>
    internal static bool IsModalMay(CueContext cue, int index)
    {
        var word = cue.Word(index);
        if (word.Length != 3 || !char.IsAsciiLetterLower(word[0]) || !word.Equals("may", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var before = cue.Previous(index);
        var next = cue.Next(index);
        return before >= 0 && cue[before].Shape is PieceShape.Digits or PieceShape.Ordinal && !(next >= 0 && cue[next].Shape is PieceShape.Digits or PieceShape.Ordinal);
    }

    /// <summary>
    ///     Tells whether a mixed piece is two words or numbers joined by a dash that end in a month name: two months (<c>September–November</c>), a year and a month (<c>2025–February</c>)
    ///     or a day and a month (<c>27–April</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a range that ends in a month.</returns>
    internal static bool IsMonthRange(CueContext cue, int index) =>
        cue[index].Shape == PieceShape.Mixed && cue[index].PrefixLength == 0
        && cue.Word(index).Split(DashSeparators) is [var left, var right]
        && IsMonthName(cue, right) && (IsMonthName(cue, left) || (left.Length is 1 or 2 or 4 && left.All(char.IsAsciiDigit)));

    // ---- Routing facts ----------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Routes the numeric pieces whose group the shape and the glued prefix alone do not tell: a sign and a currency sign, a day before a month,
    ///     a month in capitals, a times sign between numbers, a number glued to <c>x</c>, a currency sign next to a number.
    /// </summary>
    /// <returns>The group 7, 13 or 15, or 0 when the shape decides.</returns>
    internal static int SpecialGroupOf(CueContext cue, int index)
    {
        var piece = cue[index];
        switch (piece.Shape)
        {
            case PieceShape.Digits or PieceShape.Ordinal when IsDayBeforeMonth(cue, index):
                return 13;
            case PieceShape.Capitals when IsMonthBesideDay(cue, index):
                return 13;
            case PieceShape.Word or PieceShape.Symbol when piece.Length == 1 && cue.SpanOf(index)[0] is 'x' or 'X' or '\u00D7' && IsMultiplyBetween(cue, index):
                return 7;
            case PieceShape.Symbol or PieceShape.Mixed when NumericReadings.Vulgar(cue.Word(index), cue.Data, afterWhole: false) is not null:
                return 15;
            case PieceShape.Symbol when piece.Length == 1 && IsCurrencySign(cue.SpanOf(index)[0]) && index + 1 < cue.Count && cue[index + 1].PrefixLength == 0 && cue[index + 1].Shape is PieceShape.Digits or PieceShape.Number or PieceShape.Dotted:
                return 15;
            case PieceShape.Mixed when piece.Length > 1 && IsCurrencySign(cue.SpanOf(index)[^1]) && IsPlainAmount(cue.SpanOf(index)[..^1].ToString()):
                return 15;
            case PieceShape.Mixed when IsCodedDollar(cue, index):
                return 15;
            case PieceShape.DigitsLetters when cue.SpanOf(index)[^1] is 'x' or 'X' or '\u00D7' && char.IsAsciiDigit(cue.SpanOf(index)[^2]):
                return 7;
            default:
                var marks = cue.SpanOf(index);
                return piece.PrefixLength == 2 && IsSignAndCurrency(marks) ? 15 : 0;
        }
    }

    /// <summary>
    ///     Tells whether a mixed piece is a currency sign of several characters and a plain amount (<c>US$5</c>, <c>A$5.50</c>).
    /// </summary>
    internal static bool IsCodedDollar(CueContext cue, int index)
    {
        var text = cue.Word(index);
        var dollar = text.IndexOf('$') + 1;
        return dollar > 1 && dollar < text.Length && IsPlainAmount(text[dollar..]) && cue.Data.TryGetCurrency(text[..dollar], out _);
    }

    /// <summary>
    ///     Tells whether a spaced <c>x</c> or <c>×</c> stands between two quantities: a number, or a unit or noun after a number, before it and a number after it.
    /// </summary>
    internal static bool IsMultiplyBetween(CueContext cue, int index)
    {
        var before = index - 1;
        if (before < 0 || !(IsQuantityPiece(cue, before) || (cue[before].Shape == PieceShape.Word && before > 0 && IsQuantityPiece(cue, before - 1))))
        {
            return false;
        }

        var after = index + 1;
        return after >= cue.Count || cue[after].Shape == PieceShape.Punct || IsQuantityPiece(cue, after);
    }

    /// <summary>
    ///     Tells whether a piece is a number of any written form.
    /// </summary>
    internal static bool IsQuantityPiece(CueContext cue, int index) =>
        cue[index].Shape is PieceShape.Digits or PieceShape.Number or PieceShape.Dotted or PieceShape.Slash or PieceShape.NumericMixed or PieceShape.DigitsLetters or PieceShape.Power;

    /// <summary>
    ///     Tells whether a character is the sign of a currency the data lists with a single character.
    /// </summary>
    internal static bool IsCurrencySign(char c) => c is '$' or '\u00A2' or '\u00A3' or '\u20AC' or '\u00A5' or '\u20B9';

    /// <summary>
    ///     Tells whether two prefix marks are a plus or minus sign and a currency sign in either order (<c>-$5</c>, <c>$-5</c>).
    /// </summary>
    /// <param name="marks">The two marks.</param>
    /// <returns><see langword="true"/> for a sign with a currency sign.</returns>
    private static bool IsSignAndCurrency(ReadOnlySpan<char> marks) =>
        (marks[0] is '-' or '+' && IsCurrencySign(marks[1])) || (IsCurrencySign(marks[0]) && marks[1] is '-' or '+');

    /// <summary>
    ///     Tells whether an exponent is one or more ASCII digits with an optional sign first.
    /// </summary>
    /// <param name="exponent">The exponent text.</param>
    /// <returns><see langword="true"/> for a readable exponent.</returns>
    internal static bool IsSignedDigits(string exponent)
    {
        var digits = exponent.Length > 0 && exponent[0] is '-' or '+' ? exponent.AsSpan(1) : exponent.AsSpan();
        return !digits.IsEmpty && digits.IndexOfAnyExceptInRange('0', '9') < 0;
    }

    /// <summary>
    ///     Tells whether a part that a number is joined to by a hyphen is a code and not an ordinary word (R56): a letter in either case that no unit names, a
    ///     part with a digit (<c>B2</c>, <c>3B</c>), capital letters (a Roman numeral, an initialism, <c>ALPHA</c>) or a listed Greek-letter name in any case or NATO word capitalized, with an optional possessive. A number joined to a code, whichever side the code is on, is an identifier.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="part">The part after (or before) the hyphen.</param>
    /// <returns><see langword="true"/> for a code part; <see langword="false"/> for an ordinary word (<c>seat</c>, <c>Gauge</c>) or a unit (<c>Hz</c>, <c>kg</c>).</returns>
    internal static bool IsCodePart(NormalizationData data, string part)
    {
        var word = part.Length > 2 && part[^2] is '\'' or '\u2019' && part[^1] is 's' ? part[..^2] : part;
        return word.Length > 0 && (IsCodeShape(data, word) || IsCodeWord(data, word));
    }

    /// <summary>
    ///     Tells whether a part is a code by its shape: it has a digit (<c>3B</c>), it is in capitals (<c>IV</c>), or it is a lone lower-case letter that no unit names (R56).
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="word">The part without a possessive.</param>
    private static bool IsCodeShape(NormalizationData data, string word) =>
        word.Any(char.IsAsciiDigit)
        || WordReadings.IsUpperLetters(word)
        || (word.Length == 1 && char.IsAsciiLetterLower(word[0]) && !data.TryGetUnit(word, out _));

    /// <summary>
    ///     Tells whether a part is a listed code word: a Greek-letter name in any case, or a NATO word with a capital first letter (R56).
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="word">The part without a possessive.</param>
    private static bool IsCodeWord(NormalizationData data, string word)
    {
        if (!data.TryGetNameToken(word.ToLowerInvariant(), out var tag))
        {
            return false;
        }

        return tag.Kind == NameTokenKind.Greek || (tag.Kind == NameTokenKind.Nato && char.IsAsciiLetterUpper(word[0]));
    }
}
