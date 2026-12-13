using System.Globalization;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The readings of numbers that the decision table calls (ideas I-26, I-34, I-36, I-43 and I-64): clock and military times,
///     plain values, decimals, range endpoints, ranges and scores. Each reading takes the digit groups of a piece and returns the
///     spoken words; whether a piece is one of these is decided by the rules, never here. Stateless and thread-safe.
/// </summary>
internal static class NumericReadings
{
    /// <summary>
    ///     Tells whether four digits are a valid 24-hour time: an hour from 0 to 24 and a minute from 0 to 59.
    /// </summary>
    /// <param name="digits">Four ASCII digits.</param>
    /// <returns><see langword="true"/> for a valid hour and minute.</returns>
    internal static bool IsMilitaryTime(ReadOnlySpan<char> digits) =>
        digits.Length == 4 && ParseSmall(digits[..2]) <= 24 && digits[2] <= '5';

    /// <summary>
    ///     Reads a military time (I-26, R6): <c>0000</c> is midnight, a round hour is "hundred", otherwise the hour and minute as
    ///     numbers; a leading zero of the hour is read one by one (<c>0530</c> is "zero five thirty").
    /// </summary>
    /// <param name="digits">Four ASCII digits that <see cref="IsMilitaryTime"/> accepts.</param>
    /// <returns>The words.</returns>
    internal static string MilitaryTime(ReadOnlySpan<char> digits)
    {
        if (digits.SequenceEqual("0000"))
        {
            return "midnight";
        }

        var hour = digits[0] == '0' ? Verbalizers.Digits(digits[..2]) : Verbalizers.Cardinal(digits[..2]);
        return digits[2..].SequenceEqual("00") ? hour + " hundred" : hour + " " + Verbalizers.Year(digits[2..]);
    }

    /// <summary>
    ///     Reads a clock time written <c>h.mm</c> (I-26, Q17): the hour and the minute as numbers, a single zero as "oh", and a round
    ///     hour as "o'clock" up to 12 and "hundred" after.
    /// </summary>
    /// <param name="hour">One or two digits.</param>
    /// <param name="minute">Two digits.</param>
    /// <returns>The words.</returns>
    internal static string ClockTime(ReadOnlySpan<char> hour, ReadOnlySpan<char> minute)
    {
        var hourWords = Verbalizers.Cardinal(hour);
        if (!minute.SequenceEqual("00"))
        {
            return hourWords + " " + Verbalizers.Year(minute);
        }

        return hourWords + (ParseSmall(hour) <= 12 ? " o'clock" : " hundred");
    }

    /// <summary>
    ///     Reads a whole number that no cue explains (I-43): a cardinal, or digit by digit when it has a leading zero or is too
    ///     long for a cardinal.
    /// </summary>
    /// <param name="digits">One or more ASCII digits.</param>
    /// <returns>The words.</returns>
    internal static string Value(ReadOnlySpan<char> digits) =>
        digits.Length <= NumberVerbalizer.MaxCardinalDigits && digits[0] != '0'
            ? Verbalizers.Cardinal(digits)
            : TechnicalReadings.SpellDigits(digits);

    /// <summary>
    ///     Reads a decimal number (I-64, Q19): the whole part as <see cref="Value"/> (zero when missing), "point" and the fraction
    ///     digits with every zero kept; a fraction of more than 15 digits is read like a long identifier.
    /// </summary>
    /// <param name="whole">The digits before the point; may be empty.</param>
    /// <param name="fraction">The digits after the point; at least one.</param>
    /// <returns>The words.</returns>
    internal static string Decimal(ReadOnlySpan<char> whole, ReadOnlySpan<char> fraction)
    {
        var wholeWords = whole.IsEmpty ? "zero" : Value(whole);
        var fractionWords = fraction.Length > 15
            ? "point " + TechnicalReadings.SpellDigits(fraction)
            : Verbalizers.Decimal([], fraction, leadingPointOnly: true);
        return wholeWords + " " + fractionWords;
    }

    /// <summary>
    ///     Tells whether a pair is a year with a shorthand end (Q20, R35): a year from 1000 to 2999 and one or two digits that are
    ///     larger than the last digits of the year (<c>1995-97</c>, <c>2008-09</c>).
    /// </summary>
    /// <param name="left">The digits of the first group.</param>
    /// <param name="right">The digits of the second group.</param>
    /// <returns><see langword="true"/> for a year and a larger shorthand end.</returns>
    internal static bool IsShorthandYearEnd(ReadOnlySpan<char> left, ReadOnlySpan<char> right) =>
        left.Length == 4 && (left[0] is '1' or '2') && right.Length is 1 or 2 && ParseSmall(right) > ParseSmall(left[^right.Length..]);

    /// <summary>
    ///     Tells whether a pair of numbers with no cue is a range (T-04.9, I-12): neither has a leading zero, the left has at most four
    ///     digits and the right at most one more (a descending pair such as <c>9-5</c> is a range), or the right is a shorthand year end.
    /// </summary>
    /// <param name="left">The digits of the first group.</param>
    /// <param name="right">The digits of the second group.</param>
    /// <returns><see langword="true"/> for a range.</returns>
    internal static bool IsRange(ReadOnlySpan<char> left, ReadOnlySpan<char> right) =>
        IsShorthandYearEnd(left, right)
        || (!HasLeadingZero(left) && !HasLeadingZero(right) && left.Length <= 4 && right.Length <= left.Length + 1);

    /// <summary>
    ///     Reads a pair of numbers joined by a connector (I-34, I-36, I-44): a contiguous set (pages, lines) reads its endpoints as
    ///     identifier digits, any other pair reads years as years, a shorthand year end as a year, and other numbers as numbers.
    /// </summary>
    /// <param name="left">The digits of the first group.</param>
    /// <param name="right">The digits of the second group.</param>
    /// <param name="connector">The word between the numbers (<c>to</c>, <c>through</c>, <c>and</c>, <c>minus</c>).</param>
    /// <param name="contiguous">Whether the pair names a contiguous set, read like identifiers (R12).</param>
    /// <returns>The words.</returns>
    internal static string NumberPair(ReadOnlySpan<char> left, ReadOnlySpan<char> right, string connector, bool contiguous)
    {
        if (contiguous)
        {
            return TechnicalReadings.DashedComponent(left) + " " + connector + " " + TechnicalReadings.DashedComponent(right);
        }

        var rightWords = IsShorthandYearEnd(left, right) ? Verbalizers.Year(right) : Endpoint(right);
        return Endpoint(left) + " " + connector + " " + rightWords;
    }

    /// <summary>
    ///     Reads single digits joined by dashes as a list (I-34, R13): "one, two, three".
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns>The words.</returns>
    internal static string NumberList(string[] groups) => string.Join(", ", groups.Select(group => Verbalizers.Cardinal(group)));

    /// <summary>
    ///     Reads one endpoint of a range or score: a year as a year, a group with a leading zero one by one, any other as a number.
    /// </summary>
    /// <param name="group">The digits of the group.</param>
    /// <returns>The words.</returns>
    private static string Endpoint(ReadOnlySpan<char> group)
    {
        if (HasLeadingZero(group))
        {
            return TechnicalReadings.SpellDigits(group);
        }

        return group.Length == 4 ? Verbalizers.Year(group) : Value(group);
    }

    /// <summary>
    ///     Tells whether a group of digits has more than one digit and starts with zero.
    /// </summary>
    /// <param name="group">The digits.</param>
    /// <returns><see langword="true"/> for <c>01</c> and <c>007</c>, not for <c>0</c>.</returns>
    private static bool HasLeadingZero(ReadOnlySpan<char> group) => group.Length > 1 && group[0] == '0';

    /// <summary>
    ///     Parses at most four ASCII digits.
    /// </summary>
    /// <param name="digits">One to four ASCII digits.</param>
    /// <returns>The value.</returns>
    private static int ParseSmall(ReadOnlySpan<char> digits) => int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
}
