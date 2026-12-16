using System.Globalization;
using static DemaConsulting.Speech.Text.En.NormalizationSubsystem.NumericFacts;
using static DemaConsulting.Speech.Text.En.NormalizationSubsystem.Reading;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The readings of numbers that the decision table calls (ideas I-26, I-34, I-36, I-43 and I-64): clock and military times,
///     plain values, decimals, range endpoints, ranges and scores, and the readings that build the spans of a numeric rule: dates, durations,
///     currency amounts, percent signs, units and months (<c>Date</c>, <c>CurrencyAmount</c>, <c>CompleteQuantity</c>). Each reading takes the digit groups of a piece and returns the
///     spoken words or the <see cref="Reading"/>; whether a piece is one of these is decided by the rules, never here. Stateless and thread-safe.
/// </summary>
internal static class NumericReadings
{
    /// <summary>The most groups after the first that spaced digit groups scan: a longer run is no number, and the scan stays bounded per piece.</summary>
    private const int MaxSpacedGroups = 6;

    /// <summary>The vulgar fraction glyphs and, in the same order, the numerator and denominator each stands for.</summary>
    private const string VulgarGlyphs = "\u00BD\u2153\u2154\u00BC\u00BE\u2155\u2156\u2157\u2158\u2159\u215A\u215B\u215C\u215D\u215E";

    /// <summary>The superscript digits <c>⁰</c> to <c>⁹</c>, at the index of the digit.</summary>
    private const string Superscripts = "\u2070\u00B9\u00B2\u00B3\u2074\u2075\u2076\u2077\u2078\u2079";

    /// <summary>The numerators and denominators of <see cref="VulgarGlyphs"/>.</summary>
    private static readonly (string Top, string Bottom)[] VulgarParts =
        [("1", "2"), ("1", "3"), ("2", "3"), ("1", "4"), ("3", "4"), ("1", "5"), ("2", "5"), ("3", "5"), ("4", "5"), ("1", "6"), ("5", "6"), ("1", "8"), ("3", "8"), ("5", "8"), ("7", "8")];

    /// <summary>
    ///     Tells whether four digits are a valid 24-hour time: an hour from 0 to 24 and a minute from 0 to 59.
    /// </summary>
    /// <param name="digits">Four ASCII digits.</param>
    /// <returns><see langword="true"/> for a valid hour and minute.</returns>
    internal static bool IsMilitaryTime(ReadOnlySpan<char> digits) =>
        digits.Length == 4 && IsClockRange(Verbalizers.ParseSmall(digits[..2]), Verbalizers.ParseSmall(digits[2..]));

    /// <summary>
    ///     The one range check of a time of day: an hour from 0 to 23 and a minute from 0 to 59, or the hour 24 with minute 0 only (24:00 is the end of the day, 24:30 is no time).
    /// </summary>
    /// <param name="hour">The hour.</param>
    /// <param name="minute">The minute.</param>
    /// <returns><see langword="true"/> for a valid time of day.</returns>
    internal static bool IsClockRange(int hour, int minute) =>
        minute is >= 0 and <= 59 && (hour is >= 0 and <= 23 || (hour == 24 && minute == 0));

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
    ///     Reads an hour and minutes written with no colon before a meridiem (I-26): the hour as a number and the minutes as a pair, a round hour with no minutes (<c>500</c> is "five",
    ///     <c>1050</c> is "ten fifty", <c>0705</c> is "seven oh five").
    /// </summary>
    /// <param name="digits">Three or four ASCII digits that <see cref="IsCompactClock"/> accepts.</param>
    /// <returns>The words.</returns>
    internal static string CompactClock(ReadOnlySpan<char> digits)
    {
        var hour = Verbalizers.Cardinal(Verbalizers.ParseSmall(digits[..^2]));
        var minute = digits[^2..];
        return minute.SequenceEqual("00") ? hour : hour + " " + Verbalizers.Year(minute);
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

        return hourWords + (Verbalizers.ParseSmall(hour) <= 12 ? " o'clock" : " hundred");
    }

    /// <summary>
    ///     Reads a whole number that no cue explains (I-43): a cardinal, or digit by digit when it has a leading zero or is too
    ///     long for a cardinal.
    /// </summary>
    /// <param name="digits">One or more ASCII digits.</param>
    /// <param name="maxDigits">The most digits read as a cardinal: <see cref="Verbalizers.MaxCardinalDigits"/> by default.</param>
    /// <returns>The words.</returns>
    internal static string Value(ReadOnlySpan<char> digits, int maxDigits = Verbalizers.MaxCardinalDigits) =>
        digits.Length <= maxDigits && digits[0] != '0'
            ? Verbalizers.Cardinal(digits, maxDigits)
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
        left.Length == 4 && (left[0] is '1' or '2') && right.Length is 1 or 2 && Verbalizers.ParseSmall(right) > Verbalizers.ParseSmall(left[^right.Length..]);

    /// <summary>
    ///     Tells whether a pair of numbers with no cue is a range (T-04.9, I-12): neither has a leading zero, the left has at most four
    ///     digits and the right at most one more (a descending pair such as <c>9-5</c> is a range, a four-digit left with a right of one or two digits is none), or the right is a shorthand year end.
    /// </summary>
    /// <param name="left">The digits of the first group.</param>
    /// <param name="right">The digits of the second group.</param>
    /// <returns><see langword="true"/> for a range.</returns>
    internal static bool IsRange(ReadOnlySpan<char> left, ReadOnlySpan<char> right) =>
        IsShorthandYearEnd(left, right)
        || (!HasLeadingZero(left) && !HasLeadingZero(right) && left.Length <= 4 && right.Length <= left.Length + 1 && !(left.Length == 4 && right.Length <= 2));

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
    ///     Splits a written amount into its whole and fraction digits (I-43): commas are thousands separators and the point is the decimal
    ///     mark, or the reverse in the European style.
    /// </summary>
    /// <param name="text">The amount, digits with separators only.</param>
    /// <param name="european">Whether the point groups thousands and the comma is the decimal mark.</param>
    /// <param name="whole">The digits before the decimal mark; may be empty.</param>
    /// <param name="fraction">The digits after the decimal mark; empty for a whole number.</param>
    internal static void SplitAmount(ReadOnlySpan<char> text, bool european, out string whole, out string fraction)
    {
        var clean = string.Concat(text.ToString().Split(european ? '.' : ','));
        var mark = clean.IndexOf(european ? ',' : '.');
        whole = mark < 0 ? clean : clean[..mark];
        fraction = mark < 0 ? string.Empty : clean[(mark + 1)..];
    }

    /// <summary>
    ///     Reads a number as written (I-43, I-64): a cardinal, a decimal with every fraction zero kept, thousands separators ignored; a whole number
    ///     written with separators is read as a cardinal up to <see cref="Verbalizers.MaxWrittenDigits"/> digits.
    /// </summary>
    /// <param name="text">The number, such as <c>1,234.50</c>, <c>3.14</c>, <c>.5</c> or <c>42</c>.</param>
    /// <returns>The words.</returns>
    internal static string Amount(ReadOnlySpan<char> text)
    {
        // A comma after a group that starts with zero (0,123, 01,234) is no thousands separator: the first group is a number, the others are read digit by digit
        if (text.Length > 1 && text[0] == '0' && text.Contains(',') && !text.Contains('.'))
        {
            return string.Join(" comma ", text.ToString().Split(',').Select((group, at) => at == 0 ? Value(group) : TechnicalReadings.SpellDigits(group)));
        }

        SplitAmount(text, european: false, out var whole, out var fraction);
        var maxDigits = text.Contains(',') ? Verbalizers.MaxWrittenDigits : Verbalizers.MaxCardinalDigits;
        return fraction.Length == 0 ? Value(whole, maxDigits) : Decimal(whole, fraction);
    }

    /// <summary>
    ///     Makes the last word of spoken number words plural (<c>ninety</c> to <c>nineties</c>, <c>six</c> to <c>sixes</c>).
    /// </summary>
    /// <param name="words">The words.</param>
    /// <returns>The plural.</returns>
    internal static string Plural(string words)
    {
        if (words.EndsWith('y'))
        {
            return string.Concat(words.AsSpan(0, words.Length - 1), "ies");
        }

        return words.EndsWith('x') ? words + "es" : words + "s";
    }

    /// <summary>
    ///     Reads a number with a plural <c>s</c> (I-55, R29): a four-digit decade or year as a year (<c>1990s</c> is "nineteen nineties"),
    ///     any other number as its reading (<c>5s</c> is "fives", <c>90s</c> is "nineties").
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns>The words.</returns>
    internal static string PluralNumber(string digits) => Plural(digits.Length == 4 && digits[0] != '0' ? Verbalizers.Year(digits) : Value(digits));

    /// <summary>
    ///     Reads a fraction (I-33, Q10, R18): named when the denominator is on the list L-14 and the numerator is below 20 or zero or the
    ///     denominator is 32 or more, a numerator with a leading zero digit by digit, otherwise "over".
    /// </summary>
    /// <param name="numerator">The numerator digits.</param>
    /// <param name="denominator">The denominator digits.</param>
    /// <param name="data">The word lists (the named denominators).</param>
    /// <param name="mixed">Whether the fraction follows a whole number (<c>a half</c>).</param>
    /// <returns>The words.</returns>
    internal static string Fraction(ReadOnlySpan<char> numerator, ReadOnlySpan<char> denominator, NormalizationData data, bool mixed = false)
    {
        if (numerator.Length > 9 || denominator.Length > 9 || HasLeadingZero(numerator) || HasLeadingZero(denominator))
        {
            return Value(numerator) + " over " + Value(denominator);
        }

        var top = Verbalizers.ParseSmall(numerator);
        var bottom = Verbalizers.ParseSmall(denominator);
        if (bottom > 0 && (top == 0 || (top >= 20 && bottom >= 32)) && data.TryGetDenominator(bottom, out var name))
        {
            return Verbalizers.Cardinal(top) + " " + (top == 1 ? name.Singular : name.Plural);
        }

        return bottom == 0 ? Verbalizers.Cardinal(top) + " over zero" : Verbalizers.Fraction(top, bottom, data, mixed);
    }

    /// <summary>
    ///     Tells whether a character is a vulgar fraction glyph (<c>½</c>, <c>⅔</c>).
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for a glyph of the list.</returns>
    internal static bool IsVulgar(char c) => VulgarGlyphs.Contains(c, StringComparison.Ordinal);

    /// <summary>
    ///     Reads a fraction written with a glyph (<c>½</c>, <c>5½</c>, <c>-½</c>, <c>62½%</c>) or a fraction slash (<c>1⁄2</c>): the fraction, after a whole number
    ///     "and" and the mixed form (I-33, Q10).
    /// </summary>
    /// <param name="text">The text of the piece: an optional sign, the digits of a whole number, the glyph or the two digit groups of the slash, an optional percent sign.</param>
    /// <param name="data">The word lists (the named denominators).</param>
    /// <param name="afterWhole">Whether a whole number was written as the piece before (<c>3 ½</c>).</param>
    /// <returns>The words, or <see langword="null"/> when the text is no such fraction.</returns>
    internal static string? Vulgar(string text, NormalizationData data, bool afterWhole)
    {
        var sign = text.Length > 0 && text[0] is '-' or '+' or '\u00B1' ? text[0] : '\0';
        var body = sign == '\0' ? text : text[1..];
        var percent = body.EndsWith('%');
        body = percent ? body[..^1] : body;
        var cut = body.AsSpan().IndexOfAnyExceptInRange('0', '9');
        cut = cut < 0 ? body.Length : cut;
        var whole = body[..cut];
        var rest = body[cut..];
        (string Top, string Bottom) parts;
        var slash = false;
        if (rest.Length == 1 && VulgarGlyphs.IndexOf(rest[0]) is >= 0 and var at)
        {
            parts = VulgarParts[at];
        }
        else if (rest.Length > 1 && rest[0] is '\u2044' or '/' && whole.Length > 0 && rest.Skip(1).All(char.IsAsciiDigit))
        {
            (parts, whole, slash) = ((whole, rest[1..]), string.Empty, true);
        }
        else
        {
            return null;
        }

        // A fraction written with a slash keeps its numerator after a whole number (2 1⁄4 is "two and one quarter"); a glyph says "a quarter"
        var fraction = Fraction(parts.Top, parts.Bottom, data, mixed: !slash && (whole.Length > 0 || afterWhole));
        var lead = afterWhole ? "and " : string.Empty;
        var words = whole.Length > 0 ? Value(whole) + " and " + fraction : lead + fraction;
        var signWords = sign switch { '-' => "minus ", '+' => "plus ", '\u00B1' => "plus or minus ", _ => string.Empty };
        return signWords + words + (percent ? " percent" : string.Empty);
    }

    /// <summary>
    ///     Reads an amount with a per mille sign glued behind it (I-30): <c>35‰</c> is "thirty five per mille".
    /// </summary>
    /// <param name="text">The text of the piece.</param>
    /// <returns>The words, or <see langword="null"/> when the text is no such amount.</returns>
    internal static string? PerMille(string text)
    {
        var body = text.Length > 1 && text[^1] == '\u2030' ? text[..^1] : string.Empty;
        var plain = body.Length > 0 && char.IsAsciiDigit(body[0]) && char.IsAsciiDigit(body[^1]) && body.Count(c => c == '.') <= 1 && body.All(c => char.IsAsciiDigit(c) || c == '.');
        return plain ? Amount(body) + " per mille" : null;
    }

    /// <summary>
    ///     Reads an abbreviated year (I-28, Q20): an apostrophe and two digits, as written with no century: <c>'77</c> is "seventy seven", <c>'05</c> "oh five", <c>'00</c> "zero zero".
    /// </summary>
    /// <param name="text">The text of the piece.</param>
    /// <returns>The words, or <see langword="null"/> when the text is no abbreviated year.</returns>
    internal static string? AbbreviatedYear(string text)
    {
        if (text.Length != 3 || text[0] is not ('\'' or '\u2019') || !char.IsAsciiDigit(text[1]) || !char.IsAsciiDigit(text[2]))
        {
            return null;
        }

        if (text[1] != '0')
        {
            return Verbalizers.Cardinal(text.AsSpan(1));
        }

        return text[2] == '0' ? "zero zero" : "oh " + Verbalizers.Cardinal(text.AsSpan(2));
    }

    /// <summary>
    ///     Reads a power written in one piece (I-44, R30): <c>x²</c>, <c>x^2</c>, <c>5²</c>, <c>10⁶</c>, <c>2^n</c>, <c>10^-3</c>, <c>2**10</c>: the base, then "squared", "cubed"
    ///     or "to the" and an ordinal; a letter exponent is said as written.
    /// </summary>
    /// <param name="text">The text of the piece: a base of digits or one or two letters, then a caret, two stars or superscript digits, then the exponent.</param>
    /// <returns>The words, or <see langword="null"/> when the text is no such power.</returns>
    internal static string? PowerGlyph(string text)
    {
        var cut = text.IndexOf('^');
        var width = 1;
        if (cut < 0)
        {
            cut = text.IndexOf("**", StringComparison.Ordinal);
            width = 2;
        }

        var superscript = cut < 0 && text.Length > 1 ? Superscripts.IndexOf(text[^1]) : -1;
        if (cut <= 0 && superscript < 0)
        {
            return null;
        }

        // A superscript minus before the superscript digit (10⁻³) makes the exponent negative
        var superMinus = superscript >= 0 && text.Length > 2 && text[^2] == '\u207B';
        var bareEnd = superMinus ? 2 : 1;
        var bare = cut > 0 ? text[..cut] : text[..^bareEnd];
        var exponent = cut > 0 ? text[(cut + width)..] : superscript.ToString(CultureInfo.InvariantCulture);
        var negative = superMinus || exponent.StartsWith('-');
        var digits = exponent.StartsWith('-') ? exponent[1..] : exponent;
        var letter = digits.Length == 1 && char.IsAsciiLetter(digits[0]);
        var numeric = digits.Length is >= 1 and <= 4 && digits.All(char.IsAsciiDigit);
        var plain = bare.Length is >= 1 and <= 15 && (bare.All(char.IsAsciiDigit) || (bare.Length <= 2 && bare.All(char.IsAsciiLetter)));
        if (!plain || !(letter || numeric) || (letter && negative))
        {
            return null;
        }

        var baseWords = char.IsAsciiDigit(bare[0]) ? Value(bare) : bare;
        if (negative || letter || digits is not ("2" or "3"))
        {
            return baseWords + " to the " + (negative ? "minus " : string.Empty) + (letter ? digits : Verbalizers.Ordinal(digits));
        }

        return baseWords + (digits == "2" ? " squared" : " cubed");
    }

    /// <summary>
    ///     Reads a money amount (I-29, Q25): dollars and cents, the short pound and euro form, and a decimal with the currency name
    ///     when there are more than two decimals or the currency has no minor unit.
    /// </summary>
    /// <param name="currency">The currency.</param>
    /// <param name="whole">The whole digits; empty means zero.</param>
    /// <param name="fraction">The digits after the decimal mark; empty for none.</param>
    /// <returns>The words.</returns>
    internal static string Money(CurrencyInfo currency, string whole, string fraction)
    {
        if (fraction.Length > 2 || (fraction.Length > 0 && currency.Form == CurrencyForm.None))
        {
            return Decimal(whole, fraction) + " " + currency.MajorPlural;
        }

        // The short form says "oh five" for a leading zero of the minor unit, which a sum under one major unit never does
        var cents = fraction.Length == 1 ? fraction + "0" : fraction;
        if (currency.Form == CurrencyForm.Short && whole.AsSpan().TrimStart('0').IsEmpty)
        {
            cents = cents.TrimStart('0');
        }

        return Verbalizers.Currency(currency, whole, cents);
    }

    /// <summary>
    ///     Reads a number with a magnitude (I-32, Q28): <c>10K</c> "ten thousand", <c>1.5k</c> "fifteen hundred", <c>2.7M</c> "two point seven million".
    /// </summary>
    /// <param name="whole">The whole digits.</param>
    /// <param name="fraction">The digits after the decimal mark; empty for none.</param>
    /// <param name="word">The magnitude word: <c>thousand</c>, <c>million</c> or <c>billion</c>.</param>
    /// <returns>The words.</returns>
    internal static string Magnitude(string whole, string fraction, string word)
    {
        if (word == "thousand" && fraction.Length <= 3)
        {
            // A value from 1100 to 9999 that is no round thousand is said in hundreds
            var digits = (whole + fraction.PadRight(3, '0')).TrimStart('0');
            if (digits.Length == 4 && digits[1..] != "000")
            {
                return Verbalizers.Cardinal(digits.AsSpan(0, 2)) + " hundred" + (digits.AsSpan(2).SequenceEqual("00") ? string.Empty : " " + Verbalizers.Cardinal(digits.AsSpan(2)));
            }

            if (digits.Length <= Verbalizers.MaxCardinalDigits)
            {
                return Verbalizers.Cardinal(digits.Length == 0 ? "0" : digits);
            }
        }

        return (fraction.Length == 0 ? Value(whole) : Decimal(whole, fraction)) + " " + word;
    }

    /// <summary>
    ///     Reads a time of day <c>h:mm</c> or <c>h:mm:ss</c> (I-26, Q17, R26): midnight for zero, otherwise the hour and minute, with the
    ///     seconds as "and ss seconds" and zero seconds dropped.
    /// </summary>
    /// <param name="hour">The hour digits.</param>
    /// <param name="minute">The minute digits.</param>
    /// <param name="second">The second digits; empty for none.</param>
    /// <returns>The words.</returns>
    internal static string Clock(ReadOnlySpan<char> hour, ReadOnlySpan<char> minute, ReadOnlySpan<char> second = default)
    {
        var time = IsZero(hour) && IsZero(minute) ? "midnight" : ClockTime(hour, minute);
        return IsZero(second) ? time : time + " and " + Counted(second, "second");
    }

    /// <summary>
    ///     Reads a duration <c>h:mm:ss</c> as counted units (I-27, Q35, R26): zero units are dropped and the last is joined by "and".
    /// </summary>
    /// <param name="hour">The hour digits.</param>
    /// <param name="minute">The minute digits.</param>
    /// <param name="second">The second digits.</param>
    /// <returns>The words.</returns>
    internal static string Duration(ReadOnlySpan<char> hour, ReadOnlySpan<char> minute, ReadOnlySpan<char> second)
    {
        var parts = new[] { (Digits: hour.ToString(), Unit: "hour"), (Digits: minute.ToString(), Unit: "minute"), (Digits: second.ToString(), Unit: "second") }
            .Where(part => !IsZero(part.Digits))
            .Select(part => Counted(part.Digits, part.Unit))
            .ToList();
        return parts.Count == 0 ? "zero seconds" : JoinWithAnd(parts);
    }

    /// <summary>
    ///     Joins counted units into a list: the units separated by commas, the last joined by "and" (<c>one hour, two minutes and three seconds</c>).
    /// </summary>
    /// <param name="parts">The words of each unit; at least one.</param>
    /// <returns>The words.</returns>
    private static string JoinWithAnd(List<string> parts) =>
        parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];

    /// <summary>
    ///     Reads a caret power (I-44, R30): <c>x^2</c> "squared", <c>^3</c> "cubed", any other exponent "to the" and an ordinal.
    /// </summary>
    /// <param name="value">The base, a written number.</param>
    /// <param name="exponent">The exponent digits, at most 15.</param>
    /// <returns>The words.</returns>
    internal static string Power(ReadOnlySpan<char> value, ReadOnlySpan<char> exponent)
    {
        var words = Amount(value);
        if (exponent.SequenceEqual("2"))
        {
            return words + " squared";
        }

        return exponent.SequenceEqual("3") ? words + " cubed" : words + " to the " + Verbalizers.Ordinal(exponent);
    }

    /// <summary>
    ///     Reads scientific notation (R18): <c>3e-4</c> "three times ten to the minus fourth".
    /// </summary>
    /// <param name="mantissa">The number before the <c>e</c>.</param>
    /// <param name="exponent">The exponent digits, at most 15, with an optional sign first.</param>
    /// <returns>The words.</returns>
    internal static string Scientific(ReadOnlySpan<char> mantissa, ReadOnlySpan<char> exponent)
    {
        var negative = exponent[0] == '-';
        var digits = exponent[0] is '-' or '+' ? exponent[1..] : exponent;
        return Amount(mantissa) + " times ten to the " + (negative ? "minus " : string.Empty) + Verbalizers.Ordinal(digits);
    }

    /// <summary>
    ///     Reads one side of a size pair (I-35, Q24): four digits as a pair reading (<c>1920</c> "nineteen twenty"), any other number as a number.
    /// </summary>
    /// <param name="text">The number.</param>
    /// <returns>The words.</returns>
    internal static string Side(ReadOnlySpan<char> text) =>
        text.Length == 4 && text[0] != '0' && !text.ContainsAnyExceptInRange('0', '9') ? Verbalizers.Grouped(text) : Amount(text);

    /// <summary>
    ///     Tells whether digits are all zero.
    /// </summary>
    /// <param name="digits">The digits; may be empty.</param>
    /// <returns><see langword="true"/> for no digits or only zeros.</returns>
    private static bool IsZero(ReadOnlySpan<char> digits) => digits.TrimStart('0').IsEmpty;

    /// <summary>
    ///     Reads a count and its unit, singular for exactly one.
    /// </summary>
    /// <param name="digits">The count.</param>
    /// <param name="unit">The singular unit name.</param>
    /// <returns>For example <c>one hour</c>, <c>two minutes</c>.</returns>
    private static string Counted(ReadOnlySpan<char> digits, string unit) =>
        Verbalizers.Cardinal(digits) + " " + unit + (digits.TrimStart('0').SequenceEqual("1") ? string.Empty : "s");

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

    // ---- Dates and times: the words of a rule's reading -------------------------------------------------------------------

    /// <summary>
    ///     Builds the date reading of a whole piece (T-00.1 to T-00.3): month day year, or day first with "the" and "of".
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="piece">The piece the date covers.</param>
    /// <param name="ruleId">The rule that decided.</param>
    /// <param name="month">The month, 1 to 12.</param>
    /// <param name="day">The day, 1 to 31.</param>
    /// <param name="year">The year digits, two or four.</param>
    /// <param name="dayFirst">Whether the date is spoken day first.</param>
    /// <returns>The reading with one span over the piece.</returns>
    internal static Reading Date(CueContext cue, Piece piece, string ruleId, int month, int day, ReadOnlySpan<char> year, bool dayFirst)
    {
        var dayWords = Verbalizers.Ordinal(day.ToString(CultureInfo.InvariantCulture));
        var monthName = cue.Data.GetMonthName(month);
        var yearWords = year.Length == 4 && year[0] == '0' ? Verbalizers.Digits(year) : Verbalizers.Year(year);
        var spoken = dayFirst ? $"the {dayWords} of {monthName} {yearWords}" : $"{monthName} {dayWords} {yearWords}";
        return Say("I-25", ruleId, NormalizationKind.DateTime, piece.Start, piece.Length, spoken);
    }

    /// <summary>
    ///     Builds the literal reading of three groups (T-00.5): each group as a number, the separator spoken between them.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="piece">The piece the reading covers.</param>
    /// <param name="ruleId">The rule that decided.</param>
    /// <param name="first">The first group.</param>
    /// <param name="second">The second group.</param>
    /// <param name="third">The third group.</param>
    /// <param name="separator">The separator.</param>
    /// <returns>The reading with one span over the piece; a group of more than 15 digits is left as written and counted as a fallback.</returns>
    internal static Reading Literal(CueContext cue, Piece piece, string ruleId, ReadOnlySpan<char> first, ReadOnlySpan<char> second, ReadOnlySpan<char> third, char separator)
    {
        if (first.Length > 15 || second.Length > 15 || third.Length > 15)
        {
            return Leave("I-66", ruleId) with { Fallback = true };
        }

        var word = Verbalizers.Separator(separator, SeparatorDialect.Any, cue.Data) ?? separator switch
        {
            '.' => "dot",
            '/' => "slash",
            _ => "dash",
        };
        var spoken = $"{GroupWords(first)} {word} {GroupWords(second)} {word} {GroupWords(third)}";
        return Say("I-66", ruleId, NormalizationKind.Number, piece.Start, piece.Length, spoken);
    }

    /// <summary>
    ///     Gets the words of one digit group of a literal reading: a group with a leading zero is read digit by digit, a four-digit
    ///     group is a year (a date context is a year cue, R16), any other a cardinal.
    /// </summary>
    /// <param name="digits">The group, 1 to 15 digits.</param>
    /// <returns>The words.</returns>
    internal static string GroupWords(ReadOnlySpan<char> digits)
    {
        if (digits.Length > 1 && digits[0] == '0')
        {
            return Verbalizers.Digits(digits);
        }

        return digits.Length == 4 ? Verbalizers.Year(digits) : Verbalizers.Cardinal(digits);
    }

    /// <summary>
    ///     Reads old British money written <c>s/6</c> (I-29, Q25): <c>12/6</c> is "twelve shillings and sixpence".
    /// </summary>
    internal static string Shillings(string shillings) =>
        Verbalizers.Cardinal(shillings) + (shillings.TrimStart('0') == "1" ? " shilling" : " shillings") + " and sixpence";

    /// <summary>
    ///     Gets the word between the two numbers of a range.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="contiguous">Whether a contiguous-set noun stands before the piece.</param>
    /// <returns><c>through</c> for a contiguous set, <c>and</c> after <c>between</c>, otherwise <c>to</c>.</returns>
    internal static string RangeConnector(CueContext cue, int index, bool contiguous)
    {
        if (contiguous)
        {
            return "through";
        }

        var previous = cue.Previous(index);
        return cue.Is(CueGroup.Between, previous) ? "and" : "to";
    }

    /// <summary>
    ///     Gets the word of a hyphen spaced between two numbers (<c>5 - 10</c>): "minus" after a calculation verb, before an equals sign or between anything but plain numbers, otherwise a range, "through" for a contiguous set (T-04.7 to T-04.9).
    /// </summary>
    internal static string SpacedDashWord(CueContext cue, int index, int before, int after)
    {
        var plain = cue[before].Shape == PieceShape.Digits && cue[after].Shape == PieceShape.Digits && cue[before].PrefixLength == 0 && cue[after].PrefixLength == 0;
        if (!plain || CueBefore(cue, before, CueGroup.Calculation) || OperatorAfter(cue, index) || !IsRange(cue.Word(before), cue.Word(after)))
        {
            return "minus";
        }

        return cue.PreviousIs(CueGroup.Contiguous, before) ? "through" : "to";
    }

    /// <summary>
    ///     Gets the magnitude word a letter suffix stands for.
    /// </summary>
    /// <returns><c>thousand</c>, <c>million</c> or <c>billion</c>, or <see langword="null"/> for any other suffix.</returns>
    internal static string? MagnitudeWord(string suffix) => suffix switch
    {
        "k" or "K" => "thousand",
        "m" or "M" or "mn" or "MM" => "million",
        "b" or "B" or "bn" => "billion",
        _ => null,
    };

    /// <summary>
    ///     Reads one end of a range of amounts: a number with thousands commas or a decimal point, or digits whose comma is no thousands separator (<c>1,23</c> is "one comma two three").
    /// </summary>
    internal static string RangeEndWords(string text) =>
        text.Contains(',', StringComparison.Ordinal) && !IsThousandsGroups(text.Split('.')[0].Split(',')) ? MixedNumberWords(text) : Amount(text);

    /// <summary>
    ///     Reads an amount written with no currency sign after a price word (<c>paid 8.45</c>): the whole number and the cents as a pair, "eight forty five" (I-29).
    /// </summary>
    internal static string BarePrice(string whole, string cents) => Value(whole) + " " + Verbalizers.Year(cents);

    /// <summary>
    ///     Reads a number whose comma follows a decimal point (<c>1.234,5</c>, <c>1,234.5,6</c>): the number before the comma as written, "comma", the digits after it one by one (Q19).
    /// </summary>
    internal static string DecimalThenComma(string text)
    {
        var comma = text.LastIndexOf(',');
        return Amount(text.AsSpan(0, comma)) + " comma " + TechnicalReadings.SpellDigits(text.AsSpan(comma + 1));
    }

    /// <summary>
    ///     Reads a number with a comma that is no thousands separator as written (<c>3,14</c> is "three comma one four", Q19).
    /// </summary>
    internal static string MixedNumberWords(string number)
    {
        var comma = number.IndexOf(',');
        return comma > 0 && number.Count(c => c == ',') == 1 && number[(comma + 1)..].Length is >= 1 and <= 32 && number[(comma + 1)..].All(char.IsAsciiDigit) && number[..comma].Length <= Verbalizers.MaxCardinalDigits && number[..comma].All(char.IsAsciiDigit)
            ? Verbalizers.Decimal(number.AsSpan(0, comma), number.AsSpan(comma + 1), "comma")
            : Amount(number);
    }

    /// <summary>
    ///     Reads counted units written one after the other (<c>1d 4h 2m</c>): "one day, four hours and two minutes" (I-27, Q35).
    /// </summary>
    internal static bool TryDuration(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var parts = new List<(string Digits, char Unit)>();
        const string order = "dhms";
        for (var at = index; at < cue.Count && cue[at].Shape == PieceShape.DigitsLetters && cue[at].PrefixLength == 0; at++)
        {
            var text = cue.Word(at);
            if (text.Length < 2 || text.Length > 16 || !text[..^1].All(char.IsAsciiDigit) || order.IndexOf(text[^1], StringComparison.Ordinal) < 0
                || (parts.Count > 0 && order.IndexOf(text[^1], StringComparison.Ordinal) <= order.IndexOf(parts[^1].Unit, StringComparison.Ordinal)))
            {
                break;
            }

            parts.Add((text[..^1], text[^1]));
        }

        if (parts.Count < 2)
        {
            return false;
        }

        var spans = new ReadSpan[parts.Count];
        for (var i = 0; i < parts.Count; i++)
        {
            var name = parts[i].Unit switch { 'd' => "day", 'h' => "hour", 'm' => "minute", _ => "second" };
            var tail = (parts.Count - 1 - i) switch { > 1 => ",", 1 => " and", _ => string.Empty };
            var piece = cue[index + i];
            spans[i] = new ReadSpan(piece.Start, piece.Length, Verbalizers.Cardinal(parts[i].Digits) + " " + name + (parts[i].Digits.TrimStart('0') == "1" ? string.Empty : "s") + tail, NormalizationKind.Unit);
        }

        reading = new Reading("I-27", "T-08.0", parts.Count, spans);
        return true;
    }

    /// <summary>
    ///     Reads counted units glued into one piece (<c>1h30m</c>, <c>5h30</c>): "one hour and thirty minutes"; minutes may stand without their letter after hours (I-27, Q35).
    /// </summary>
    internal static bool TryGluedDuration(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        const string order = "dhms";
        string[] names = ["day", "hour", "minute", "second"];
        var text = cue.Word(index);
        var parts = new List<string>();
        var rank = -1;
        var at = 0;
        while (at < text.Length)
        {
            var digitsEnd = at;
            while (digitsEnd < text.Length && char.IsAsciiDigit(text[digitsEnd]))
            {
                digitsEnd++;
            }

            // The minutes after hours (5h30) have no letter; any other number needs its unit letter, in the order days, hours, minutes, seconds
            var unitAfterHours = rank == 1 ? 2 : -1;
            var unit = digitsEnd < text.Length ? order.IndexOf(text[digitsEnd]) : unitAfterHours;
            var number = text.AsSpan(at, digitsEnd - at);
            if (number.IsEmpty || number.Length > 3 || unit <= rank)
            {
                return false;
            }

            parts.Add(Counted(number, names[unit]));
            rank = unit;
            at = digitsEnd + 1;
        }

        if (parts.Count < 2)
        {
            return false;
        }

        reading = Spoken(cue[index], "I-27", "T-08.0", JoinWithAnd(parts));
        return true;
    }

    /// <summary>
    ///     Reads two ordinals joined by a hyphen (<c>10th-12th</c>, <c>May 5th-7th</c>): "tenth through twelfth"; after "the" the second ordinal has its own "the". After a month
    ///     one end may be a plain day (<c>December 26-29th</c>, <c>May 5th-7</c>): both ends read as ordinal days, "through" (I-34, I-40, Q12).
    /// </summary>
    internal static bool TryOrdinalRange(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        if (!TryDayRange(cue, index, out var first, out var second))
        {
            return false;
        }

        var month = IsMonthBefore(cue, index);
        var article = !month && cue.Is(CueGroup.Article, index - 1);
        reading = Spoken(cue[index], "I-34", "T-04.7", Verbalizers.Ordinal(first) + " through " + (article ? "the " : string.Empty) + Verbalizers.Ordinal(second));
        return true;
    }

    /// <summary>
    ///     Splits a glued range of days (<c>5th-7th</c>, <c>26-29th</c>, <c>26th-29</c>) into its two digit groups: two ordinals, or after a month an ordinal and a plain day.
    /// </summary>
    internal static bool TryDayRange(CueContext cue, int index, out string first, out string second)
    {
        first = second = string.Empty;
        var text = cue.Word(index);
        var dash = text.IndexOfAny(DashSeparators);
        if (dash < 1 || cue[index].PrefixLength > 0 || cue[index].Shape is not (PieceShape.Mixed or PieceShape.DigitsLetters))
        {
            return false;
        }

        var month = IsMonthBefore(cue, index);
        return TryDayEnd(cue, text[..dash], month, out first, out var firstOrdinal) && TryDayEnd(cue, text[(dash + 1)..], month, out second, out var secondOrdinal) && (firstOrdinal || secondOrdinal);
    }

    /// <summary>
    ///     Reads a day range written as two pieces around a spaced dash after a month (<c>January 1st – 14th</c>, <c>May 5 - 7</c>): the dash is "through" and the number after it an ordinal (I-34, Q12).
    /// </summary>
    internal static bool TryDayRangeSpaced(CueContext cue, int index, int before, int after, out Reading reading)
    {
        reading = default;
        if (before < 0 || after < 0 || !IsMonthBefore(cue, before) || !IsDayEnd(cue, before) || !IsDayEnd(cue, after) || DayOf(cue, before) is < 1 or > 31 || DayOf(cue, after) is < 1 or > 31)
        {
            return false;
        }

        var spans = new[]
        {
            new ReadSpan(cue[index].Start, cue[index].Length, "through", NormalizationKind.Symbol),
            new ReadSpan(cue[after].Start, cue[after].Length, Verbalizers.Ordinal(DayDigits(cue, after)), NormalizationKind.DateTime),
        };
        reading = new Reading("I-34", "T-04.7", after - index + 1, spans);
        return true;
    }

    /// <summary>
    ///     Tells whether a piece is an ordinal or a one or two digit number without a sign.
    /// </summary>
    private static bool IsDayEnd(CueContext cue, int index) =>
        cue[index].PrefixLength == 0 && (cue[index].Shape == PieceShape.Ordinal || (cue[index].Shape == PieceShape.Digits && cue[index].Length <= 2));

    /// <summary>
    ///     Splits one end of a day range into its digits: an ordinal as written (<c>12th</c>), or after a month a plain day of one or two digits.
    /// </summary>
    private static bool TryDayEnd(CueContext cue, string text, bool month, out string digits, out bool ordinal)
    {
        digits = string.Empty;
        ordinal = text.Length > 2 && TryOrdinalDigits(cue, text, out digits);
        if (ordinal)
        {
            return true;
        }

        digits = text;
        return month && text.Length is 1 or 2 && text.All(char.IsAsciiDigit);
    }

    /// <summary>
    ///     Splits an ordinal as written (<c>12th</c>) into its digits.
    /// </summary>
    private static bool TryOrdinalDigits(CueContext cue, string text, out string digits)
    {
        digits = text.Length > 2 ? text[..^2] : string.Empty;
        return digits.Length is >= 1 and <= 9 && digits.All(char.IsAsciiDigit) && cue.Data.IsCue(CueGroup.OrdinalSuffix, text[^2..], CuePosition.Either);
    }

    /// <summary>
    ///     Reads digit groups that underscores separate as one number (<c>1_000</c>, <c>1_000_000</c>): a first group of one to three digits and groups of three (I-43).
    /// </summary>
    internal static bool TryUnderscoreGroups(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var groups = cue.Word(index).Split('_');
        if (cue[index].PrefixLength > 0 || groups.Length < 2 || groups[0].Length is < 1 or > 3 || groups[0][0] == '0' || groups.Skip(1).Any(group => group.Length != 3)
            || groups.Any(group => group.Any(character => !char.IsAsciiDigit(character))) || groups.Sum(group => group.Length) > Verbalizers.MaxCardinalDigits)
        {
            return false;
        }

        reading = Spoken(cue[index], "I-43", "T-15.default", Verbalizers.Cardinal(string.Concat(groups)));
        return true;
    }

    /// <summary>
    ///     Reads an approximation or comparison sign, a number and a unit glued into one piece (<c>~14,000km</c>, <c>≤40°F</c>): the sign by the symbol table, the amount (a round hundred of four digits
    ///     as "N hundred") and the unit name (I-31).
    /// </summary>
    internal static bool TryPrefixedUnit(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Word(index);
        var rest = text.Length > 1 ? text[1..] : string.Empty;
        var cut = NumberEnd(rest, 0, clock: false);
        var prefix = text[0];
        if (cue[index].PrefixLength != 1 || prefix is '#' || cut == 0 || cut == rest.Length || !IsPlainAmount(rest[..cut]) || !rest[cut..].All(char.IsAsciiLetter)
            || !cue.Data.TryGetSymbol(prefix.ToString(), SymbolContext.BeforeNumber, out var sign) || FindUnit(cue, index, index, rest[cut..]) is not { } unit)
        {
            return false;
        }

        var amount = rest[..cut];
        var words = amount.All(char.IsAsciiDigit) && IsRoundHundred(amount) ? Verbalizers.Grouped(amount) : Amount(amount);
        reading = Spoken(cue[index], "I-31", "T-08.8", sign + " " + words + " " + Verbalizers.Unit(unit, amount, NounFollows(cue, index, index)));
        return true;
    }

    /// <summary>
    ///     Reads a number with a suffix or marks glued to it that no number shape covers (a mixed piece), by the first of the readings that knows it: degree, minute and second marks, a height in feet and inches,
    ///     counted units, a range or a times sign, an ordinal range, underscore groups, old money, an inch or foot mark, a range of percentages and a range with a unit.
    /// </summary>
    internal static bool TryMixed(CueContext cue, int index, out Reading reading) =>
        TryMonthRange(cue, index, out reading) || TryAngleMarks(cue, index, out reading) || TryFootInch(cue, index, out reading) || TryGluedDuration(cue, index, out reading)
        || TryDashRange(cue, index, out reading) || TryOrdinalRange(cue, index, out reading) || TryTimesPower(cue, index, out reading)
        || TryUnderscoreGroups(cue, index, out reading) || TryOldMoney(cue, index, out reading) || TryLengthMark(cue, index, out reading)
        || TryPercentRange(cue, index, out reading) || TryRangeUnit(cue, index, out reading);

    /// <summary>
    ///     Reads a range that ends in a month name and is written with one dash (<c>September–November</c>, <c>2025–February</c>, <c>27–April 17</c>): "September to November",
    ///     a year as a year, a day as an ordinal that takes the day number after the month along (I-34, I-25, Q12).
    /// </summary>
    internal static bool TryMonthRange(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        if (!IsMonthRange(cue, index))
        {
            return false;
        }

        var parts = cue.Word(index).Split(DashSeparators);
        var month = MonthWord(cue, parts[1]);
        var next = index + 1;
        var numeric = char.IsAsciiDigit(parts[0][0]);
        if (!numeric || parts[0].Length == 4)
        {
            var left = numeric ? Verbalizers.Year(parts[0]) : MonthWord(cue, parts[0]);
            reading = Timed(cue[index], "I-34", "T-04.7", left + " to " + month);
        }
        else if (next < cue.Count && IsDayNumber(cue, next) && Verbalizers.ParseSmall(parts[0]) is >= 1 and <= 31)
        {
            ReadSpan[] spans =
            [
                new ReadSpan(cue[index].Start, cue[index].Length, Verbalizers.Ordinal(parts[0]) + " to " + month, NormalizationKind.DateTime),
                new ReadSpan(cue[next].Start, cue[next].Length, Verbalizers.Ordinal(DayDigits(cue, next)), NormalizationKind.DateTime),
            ];
            reading = new Reading("I-34", "T-04.7", 2, spans);
        }

        return reading.Changes;
    }

    /// <summary>
    ///     Gets the full name of a month written as a word.
    /// </summary>
    private static string MonthWord(CueContext cue, string word) =>
        cue.Data.TryGetCalendar(word, out var entry) ? cue.Data.GetMonthName(entry.Number) : word;

    /// <summary>
    ///     Reads a fraction with a plural suffix glued to it (<c>3/4s</c>, <c>3/4ths</c>): "three quarters", "three fourths" (I-33).
    /// </summary>
    internal static bool TryFractionSuffix(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Word(index);
        var slash = text.IndexOf('/', StringComparison.Ordinal);
        var cut = slash > 0 ? NumberEnd(text, slash + 1, clock: false) : -1;
        if (cue[index].PrefixLength > 0 || cut <= slash + 1 || cut == text.Length || !text[..slash].All(char.IsAsciiDigit) || !text[(slash + 1)..cut].All(char.IsAsciiDigit) || text[..slash].Length > 9 || cut - slash > 10)
        {
            return false;
        }

        var (top, bottom, suffix) = (text[..slash], text[(slash + 1)..cut], text[cut..]);
        if (suffix == "s")
        {
            reading = Spoken(cue[index], "I-33", "T-05.default", Fraction(top, bottom, cue.Data));
        }
        else if (suffix is "ths" or "rds" or "nds" && !HasLeadingZero(bottom) && bottom != "0")
        {
            var ordinal = Verbalizers.Ordinal(bottom);
            reading = Spoken(cue[index], "I-33", "T-05.default", Verbalizers.Cardinal(top) + " " + (top.TrimStart('0') == "1" ? ordinal : Plural(ordinal)));
        }

        return reading.Changes;
    }

    /// <summary>
    ///     Reads a number and a times sign glued into one piece that no number shape covers (<c>1.2×10^6</c>, <c>1.5×10⁻³</c>, <c>8.5x11</c>, <c>12×</c>): "one point two times ten to the sixth", "eight point five by eleven" (I-44, I-35, I-45).
    /// </summary>
    internal static bool TryTimesPower(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Word(index);
        var times = text.IndexOfAny('\u00D7', 'x', 'X');
        if (times <= 0 || cue[index].PrefixLength > 0 || !IsPlainAmount(text[..times]))
        {
            return false;
        }

        var (left, right) = (text[..times], text[(times + 1)..]);
        if (right.Length == 0 && text[times] == '\u00D7')
        {
            reading = Spoken(cue[index], "I-45", "T-07.5", Amount(left) + " times");
        }
        else if (PowerGlyph(right) is { } power)
        {
            reading = Spoken(cue[index], "I-44", "T-07.7", Amount(left) + " times " + power);
        }
        else if (IsPlainAmount(right))
        {
            reading = Spoken(cue[index], "I-35", "T-07.8", Side(left) + " by " + Side(right));
        }

        return reading.Changes;
    }

    /// <summary>
    ///     Reads digit groups no other rule knows (I-43, I-26, I-27): commas that are no thousands separators (<c>12,34,567</c>) say "comma" between numbers, and seconds
    ///     with a fraction after hours and minutes (<c>00:03:42.118</c>) are a duration after a duration cue and a time of day otherwise.
    /// </summary>
    internal static bool TryGroups(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        if (cue[index].PrefixLength > 0)
        {
            return false;
        }

        if (cue[index].Shape == PieceShape.Digits)
        {
            return TrySpacedGroups(cue, index, out reading);
        }

        if (cue[index].Shape != PieceShape.NumericMixed)
        {
            return false;
        }

        if (TryTimesPower(cue, index, out reading))
        {
            return true;
        }

        var text = cue.Word(index);
        reading = text.All(c => char.IsAsciiDigit(c) || c == ',') ? CommaGroups(cue, index, text) : ColonSeconds(cue, index, text);
        return reading.Changes;
    }

    /// <summary>
    ///     Reads digit groups that single spaces separate: groups of three after a short first group (<c>1 234 fans</c>, <c>76 483 522</c>) are one number unless another number stands right before
    ///     or after them (a table of columns); four groups of four are a card number read in groups (I-43, I-22).
    /// </summary>
    private static bool TrySpacedGroups(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var width = cue[index].Length == 4 ? 4 : 3;
        var last = index;
        while (last - index < MaxSpacedGroups && IsGroupAfter(cue, last, width))
        {
            last++;
        }

        if (last == index)
        {
            return false;
        }

        var count = last - index + 1;
        var groups = Enumerable.Range(index, count).Select(at => cue.Word(at)).ToArray();
        if (width == 4 && count == 4)
        {
            // A card number: one span for each group of four digits, the pause a comma at the end of its words (a span never holds the spaces between the groups, A5')
            var spans = new ReadSpan[count];
            for (var i = 0; i < count; i++)
            {
                spans[i] = new ReadSpan(cue[index + i].Start, cue[index + i].Length, TechnicalReadings.SpellDigits(groups[i]) + (i < count - 1 ? "," : string.Empty), NormalizationKind.Number);
            }

            reading = new Reading("I-22", "T-04.4", count, spans);
        }
        else if (width == 3 && count >= 2 && cue[index].Length <= 3 && groups[0][0] != '0' && groups.Sum(group => group.Length) <= Verbalizers.MaxCardinalDigits
            && (index == 0 || !IsQuantityPiece(cue, index - 1)) && (last + 1 >= cue.Count || !IsQuantityPiece(cue, last + 1)))
        {
            // One number: each group says its own part of the cardinal (and its scale word); a group of zeros is silent
            var spans = new ReadSpan[count];
            for (var i = 0; i < count; i++)
            {
                var words = groups[i].TrimStart('0').Length == 0 ? string.Empty : Verbalizers.Cardinal(groups[i] + new string('0', 3 * (count - 1 - i)));
                spans[i] = new ReadSpan(cue[index + i].Start, cue[index + i].Length, words, words.Length == 0 ? NormalizationKind.Dropped : NormalizationKind.Number);
            }

            reading = new Reading("I-43", "T-15.default", count, spans);
        }

        return reading.Changes;
    }

    /// <summary>
    ///     Tells whether a digit group of an exact width follows a piece after one space (a no-break or narrow no-break space too).
    /// </summary>
    private static bool IsGroupAfter(CueContext cue, int before, int width)
    {
        var next = before + 1;
        return next < cue.Count && cue[next].Shape == PieceShape.Digits && cue[next].PrefixLength == 0 && cue[next].Length == width
            && cue[next].Start - cue[before].End == 1 && cue.Text[cue[before].End] is ' ' or '\u00A0' or '\u202F';
    }

    /// <summary>
    ///     Reads groups that a comma separates and that are no thousands (<c>12,34,567</c>): each a number, a run of thousands groups (<c>1,234,5678</c>) the first, "comma" between them.
    /// </summary>
    private static Reading CommaGroups(CueContext cue, int index, string text)
    {
        var groups = text.Split(',');
        if (groups.Any(group => group.Length == 0) || (groups.Length == 2 && !IsCountedAfter(cue, index)))
        {
            return default;
        }

        var run = 1;
        while (run < groups.Length && groups[run].Length == 3)
        {
            run++;
        }

        var numbers = groups.Skip(run).Select(group => Value(group)).Prepend(Amount(string.Concat(groups.Take(run))));
        return Spoken(cue[index], "I-43", "T-15.default", string.Join(cue.PreviousIs(CueGroup.Range, index) ? ", " : " comma ", numbers));
    }

    /// <summary>
    ///     Reads hours, minutes and seconds with a fraction (<c>1:05:33.5</c>, <c>17:30:05,123</c>): counted units after a duration cue, a time and "and" its seconds otherwise.
    /// </summary>
    private static Reading ColonSeconds(CueContext cue, int index, string text)
    {
        var groups = text.Split(':');
        var seconds = groups.Length == 3 ? groups[2] : string.Empty;
        if (seconds.Length < 4 || seconds[2] is not ('.' or ',') || !seconds[..2].All(char.IsAsciiDigit) || seconds.AsSpan(3).IndexOfAnyExceptInRange('0', '9') >= 0
            || groups[0].Length > 2 || groups[1].Length != 2 || !groups[..2].All(group => group.All(char.IsAsciiDigit)) || groups[1][0] > '5' || seconds[0] > '5')
        {
            return default;
        }

        var whole = int.Parse(seconds[..2], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        var spoken = (seconds[2] == '.' ? Decimal(whole, seconds.AsSpan(3)) : Verbalizers.Decimal(whole, seconds.AsSpan(3), "comma")) + " seconds";
        if (!HasDurationCue(cue, index))
        {
            // A time of day reads the fraction digits with the zero rule (fifteen point two five oh seconds), a duration keeps every zero
            var timeSeconds = seconds[2] == '.' ? Value(whole) + " point " + TechnicalReadings.SpellDigits(seconds.AsSpan(3)) + " seconds" : spoken;
            return Timed(cue[index], "I-26", "T-06.4", Clock(groups[0], groups[1]) + " and " + timeSeconds);
        }

        var parts = new[] { (Digits: groups[0], Unit: "hour"), (Digits: groups[1], Unit: "minute") }.Where(part => !IsZero(part.Digits)).Select(part => Counted(part.Digits, part.Unit)).Append(spoken).ToList();
        var words = JoinWithAnd(parts);
        return Timed(cue[index], "I-27", "T-06.1", words);
    }

    /// <summary>
    ///     Reads a time of day glued to its meridiem, <c>Z</c> or zone (<c>5pm</c>, <c>5:30PM</c>, <c>18:03Z</c>, <c>9:30ET</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="number">The hour or clock time before the suffix.</param>
    /// <param name="suffix">The letters after it.</param>
    /// <param name="words">The words of the time and the suffix, or of the time alone when the suffix stays as written.</param>
    /// <param name="consumed">Whether the words include the suffix.</param>
    /// <returns><see langword="true"/> for an hour with a meridiem or a clock time with any suffix.</returns>
    internal static bool TryTimeSuffix(CueContext cue, string number, string suffix, out string words, out bool consumed)
    {
        words = string.Empty;
        consumed = true;
        var clock = number.Contains(':', StringComparison.Ordinal);
        string? time = null;
        if (clock)
        {
            time = TryClock(number.Split(':'), out var clockWords) ? clockWords : null;
        }
        else if (number.Length is 1 or 2 && number.All(char.IsAsciiDigit))
        {
            time = Verbalizers.Cardinal(number);
        }
        else if (suffix == "Z" && number.Length == 4 && number.All(char.IsAsciiDigit) && IsMilitaryTime(number))
        {
            // Four digits and Z are a military time in Zulu (1730Z)
            time = MilitaryTime(number);
        }

        if (time is null)
        {
            return false;
        }

        if (cue.Data.TryGetZone(suffix, ZoneKind.Meridiem, out var zone))
        {
            words = time + " " + zone.Spoken;
        }
        else if (suffix == "Z" && cue.Data.TryGetZone(suffix, ZoneKind.Special, out var zulu))
        {
            words = time + " " + zulu.Spoken;
        }
        else if (clock && suffix.Length is >= 2 and <= 4 && suffix.All(char.IsAsciiLetterUpper))
        {
            words = time + " " + Verbalizers.Letters(suffix);
        }
        else
        {
            // Any other suffix after a clock time stays as written
            words = time;
            consumed = false;
        }

        return clock || consumed;
    }

    /// <summary>
    ///     Reads an inch or foot mark glued behind a number (<c>3"</c>, <c>0.5"</c>, <c>6'</c>): the number and the unit, singular before a noun and for exactly one (I-31, Q21).
    /// </summary>
    internal static bool TryLengthMark(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Word(index);
        var symbol = text[^1] switch { '"' => "in", '\'' => "ft", _ => string.Empty };
        var number = text[..^1];
        if (symbol.Length == 0 || cue[index].PrefixLength > 0 || !IsPlainAmount(number) || cue.Data.GetUnits(symbol).FirstOrDefault() is not { } unit)
        {
            return false;
        }

        reading = Spoken(cue[index], "I-31", "T-08.8", Amount(number) + " " + Verbalizers.Unit(unit, number, NounFollows(cue, index, index)));
        return true;
    }

    /// <summary>
    ///     Reads a degree sign and the letter after it (<c>32° F.</c>, <c>40.7° N</c>, I-31, I-38): the temperature or compass name takes the letter and its period.
    /// </summary>
    internal static bool TryDegreeLetter(CueContext cue, int index, string amount, string number, out Reading reading)
    {
        reading = default;
        var next = index + 1;
        var letter = SingleLetterAt(cue, next);
        var unit = cue.Data.GetUnits(letter).FirstOrDefault(found => found.Family == UnitFamily.Temperature);
        var place = cue.Data.GetPlaces(letter).FirstOrDefault(found => found.Kind == PlaceKind.Compass);
        if (unit is null && place is null)
        {
            return false;
        }

        var last = IsPeriodAfter(cue, next) ? next + 1 : next;
        var name = string.Empty;
        if (unit is not null)
        {
            name = Verbalizers.Unit(unit, number, last == next && NounFollows(cue, last, index));
        }
        else if (place is not null)
        {
            // A compass name after a period inside a sentence is capitalized: N., W.
            name = (number == "1" ? "degree " : "degrees ") + CompassName(cue, place, next, last);
        }

        ReadSpan[] spans = [new(cue[index].Start, cue[index].Length, amount, NormalizationKind.Number), new(cue[next].Start, cue[last].End - cue[next].Start, name, NormalizationKind.Unit)];
        reading = new Reading(unit is null ? "I-38" : "I-31", "T-08.8", last - index + 1, spans, last > next ? AbbreviationRole.Suffix : null, last > next ? cue[last].End : -1);
        return true;
    }

    /// <summary>
    ///     Gets the spoken name of a compass letter: capitalized when its period stands inside a sentence (<c>N.</c>, <c>W.</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="place">The compass row.</param>
    /// <param name="letter">The index of the letter piece.</param>
    /// <param name="last">The index of the last piece of the reading: the letter, or its period.</param>
    /// <returns>The name.</returns>
    private static string CompassName(CueContext cue, PlaceInfo place, int letter, int last) =>
        last > letter && last + 1 < cue.Count ? Verbalizers.CapitalizeFirst(place.Spoken) : place.Spoken;

    /// <summary>
    ///     Gets the text of a piece that is a single letter (a unit symbol or a compass point after a number).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece; one at or beyond the end is none.</param>
    /// <returns>The letter, or an empty string when the piece is none or is no single letter.</returns>
    private static string SingleLetterAt(CueContext cue, int index) =>
        index < cue.Count && cue[index].Length == 1 && cue[index].Shape is PieceShape.Word or PieceShape.Capitals or PieceShape.Roman ? cue.Word(index) : string.Empty;

    /// <summary>
    ///     Reads degrees, minutes and seconds written with marks (<c>23°30'</c>, <c>40°44′55″N</c>, or <c>15′</c> and <c>20″</c> after <c>36°</c>): the single mark is minutes and the
    ///     double mark seconds, not feet and inches; a compass point after the last of them takes its name (I-38).
    /// </summary>
    internal static bool TryAngleMarks(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Word(index);
        if (cue[index].PrefixLength > 0 || text.Length < 2)
        {
            return false;
        }

        var degree = text.AsSpan().IndexOfAny('\u00B0', '\u00BA');
        if (degree > 0)
        {
            return TryWholeAngle(cue, index, text, degree, out reading);
        }

        var minutes = text[^1] is '\'' or '\u2032';
        var number = text.AsSpan(0, text.Length - 1);
        if ((!minutes && text[^1] is not ('"' or '\u2033')) || number.Length > 2 || number.ContainsAnyExceptInRange('0', '9') || !IsAngleBefore(cue, index, minutes))
        {
            return false;
        }

        var words = Counted(number, minutes ? "minute" : "second");
        var next = index + 1;
        var place = cue.Data.GetPlaces(SingleLetterAt(cue, next)).FirstOrDefault(found => found.Kind == PlaceKind.Compass);
        if (place is null)
        {
            reading = Spoken(cue[index], "I-38", "T-08.8", words);
            return true;
        }

        var last = IsPeriodAfter(cue, next) ? next + 1 : next;
        var compass = CompassName(cue, place, next, last);
        ReadSpan[] spans = [new(cue[index].Start, cue[index].Length, words, NormalizationKind.Unit), new(cue[next].Start, cue[last].End - cue[next].Start, compass, NormalizationKind.Unit)];
        reading = new Reading("I-38", "T-08.8", last - index + 1, spans, last > next ? AbbreviationRole.Suffix : null, last > next ? cue[last].End : -1);
        return true;
    }

    /// <summary>
    ///     Reads degrees, minutes, optional seconds and an optional compass letter written as one piece (<c>23°30'</c>, <c>40°44′55″N</c>).
    /// </summary>
    private static bool TryWholeAngle(CueContext cue, int index, string text, int degree, out Reading reading)
    {
        reading = default;
        var rest = text.AsSpan(degree + 1);
        var minuteEnd = rest.IndexOfAnyExceptInRange('0', '9');
        if (minuteEnd is < 1 or > 2 || rest[minuteEnd] is not ('\'' or '\u2032') || text.AsSpan(0, degree).ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }

        var words = Counted(text.AsSpan(0, degree), "degree") + " " + Counted(rest[..minuteEnd], "minute");
        rest = rest[(minuteEnd + 1)..];
        var secondEnd = rest.IndexOfAnyExceptInRange('0', '9');
        if (secondEnd is >= 1 and <= 2 && rest[secondEnd] is '"' or '\u2033')
        {
            words += " " + Counted(rest[..secondEnd], "second");
            rest = rest[(secondEnd + 1)..];
        }

        var place = rest.Length == 1 ? cue.Data.GetPlaces(rest.ToString()).FirstOrDefault(found => found.Kind == PlaceKind.Compass) : null;
        if (rest.Length > 0 && place is null)
        {
            return false;
        }

        reading = Spoken(cue[index], "I-38", "T-08.8", place is null ? words : words + " " + place.Spoken);
        return true;
    }

    /// <summary>
    ///     Tells whether degrees stand before a mark piece: a degree sign glued to a number for minutes, minutes before for seconds (<c>36° 15′ 20″</c>).
    /// </summary>
    private static bool IsAngleBefore(CueContext cue, int index, bool minutes)
    {
        var before = index - 1;
        if (before < 0)
        {
            return false;
        }

        var text = cue.SpanOf(before);
        return minutes ? text.Length > 1 && text[^1] is '\u00B0' or '\u00BA' : text is [.., '\'' or '\u2032'] && IsAngleBefore(cue, before, minutes: true);
    }

    /// <summary>
    ///     Reads feet and inches written with marks (<c>5′10″</c>, <c>5' 10"</c>): "five foot ten", the inches left unnamed as people say a height (I-31).
    /// </summary>
    internal static bool TryFootInch(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Word(index);
        var mark = text.AsSpan().IndexOfAny('\'', '\u2032');
        if (cue[index].PrefixLength > 0 || mark <= 0 || text.AsSpan(0, mark).ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }

        var feet = Amount(text.AsSpan(0, mark)) + " foot";
        var rest = text.AsSpan(mark + 1);
        if (!rest.IsEmpty)
        {
            reading = IsInchMark(rest) ? Spoken(cue[index], "I-31", "T-08.8", feet + " " + Amount(rest[..^1])) : default;
            return reading.Changes;
        }

        var next = index + 1;
        if (next >= cue.Count || !IsInchMark(cue.SpanOf(next)))
        {
            return false;
        }

        ReadSpan[] spans = [new(cue[index].Start, cue[index].Length, feet, NormalizationKind.Unit), new(cue[next].Start, cue[next].Length, Amount(cue.SpanOf(next)[..^1]), NormalizationKind.Unit)];
        reading = new Reading("I-31", "T-08.8", 2, spans);
        return true;
    }

    /// <summary>
    ///     Tells whether characters are one or two digits and an inch mark.
    /// </summary>
    private static bool IsInchMark(ReadOnlySpan<char> text) =>
        text.Length is 2 or 3 && text[^1] is '"' or '\u2033' && !text[..^1].ContainsAnyExceptInRange('0', '9');

    /// <summary>
    ///     Reads two percentages joined by a dash (<c>5%-10%</c>, I-34, I-30): "five to ten percent".
    /// </summary>
    internal static bool TryPercentRange(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var parts = cue.Word(index).Split('%');
        if (parts.Length != 3 || parts[2].Length > 0 || parts[1].Length < 2 || parts[1][0] is not ('-' or '\u2013') || !IsPlainAmount(parts[0]) || !IsPlainAmount(parts[1][1..]))
        {
            return false;
        }

        reading = Spoken(cue[index], "I-34", "T-15.4", Amount(parts[0]) + " to " + Amount(parts[1].AsSpan(1)) + " percent");
        return true;
    }

    /// <summary>
    ///     Reads a range written with an en dash, an em dash or two hyphens that no number shape covers (<c>5–.5</c>, <c>5--10</c>, <c>5—10</c>, <c>5– 10</c>, <c>5 –10</c>): "to" between the
    ///     endpoints; a leading en dash after no number is "minus" (<c>–5</c>) and a trailing one before no number is "dash" (I-34, I-44).
    /// </summary>
    internal static bool TryDashRange(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Word(index);
        var cut = text.AsSpan().IndexOfAny('\u2013', '\u2014', '-');
        if (cut < 0 || cue[index].PrefixLength > 0 || (text[cut] == '-' && !text.AsSpan(cut).StartsWith("--", StringComparison.Ordinal)))
        {
            return false;
        }

        var (left, right) = (text[..cut], text[(cut + (text[cut] == '-' ? 2 : 1))..]);
        var numberBefore = index > 0 && IsQuantityPiece(cue, index - 1);
        string? words = null;
        if (left.Length == 0 && text[cut] == '\u2013' && IsPlainAmount(right))
        {
            words = (numberBefore ? "to " : "minus ") + RangeEndWords(right);
        }
        else if (IsPlainAmount(left) && IsPlainAmount(right))
        {
            words = left.All(char.IsAsciiDigit) && right.All(char.IsAsciiDigit) ? NumberPair(left, right, "to", contiguous: false) : RangeEndWords(left) + " to " + RangeEndWords(right);
        }
        else if (IsPlainAmount(left) && right.Length == 0)
        {
            var numberAfter = index + 1 < cue.Count && cue[index + 1].PrefixLength == 0 && cue[index + 1].Shape is PieceShape.Digits or PieceShape.Number;
            words = RangeEndWords(left) + (numberAfter ? " to" : " dash");
        }

        if (words is null)
        {
            return false;
        }

        reading = Spoken(cue[index], "I-34", "T-04.9", words);
        return true;
    }

    /// <summary>
    ///     Reads a range with a unit or a times sign glued behind its end (<c>10-20kg</c>, <c>5kg-10kg</c>, <c>5–10x</c>, <c>1-1.5"</c>): "ten to twenty kilograms", "five to ten times", "one to one point five inches"
    ///     (I-34, I-31); the first number may carry the same unit. A bare number, a typed hyphen and a number with a code letter or word glued to it
    ///     (<c>3966-3B</c>, <c>800-63B</c>) is no range but an identifier, read by the hyphen reader like <c>SCP-3966-3B</c> (R56); an en dash keeps the range.
    /// </summary>
    internal static bool TryRangeUnit(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Word(index);
        var dash = text.IndexOfAny(DashSeparators);
        var start = NumberEnd(text, 0, clock: false);
        var end = NumberEnd(text, dash + 1, clock: false);

        if (dash <= 0 || end == dash + 1 || end == text.Length || start > dash || !IsPlainAmount(text[..start]) || !IsPlainAmount(text[(dash + 1)..end]))
        {
            return false;
        }

        var (first, second, symbol) = (text[..start], text[(dash + 1)..end], text[end..]);
        if (start < dash && text[start..dash] != symbol)
        {
            return false;
        }

        string? name = (symbol is "x" or "X" or "\u00D7") ? "times" : null;
        if (name is null && FindUnit(cue, index, index, symbol) is { } unit)
        {
            name = Verbalizers.Unit(unit, second, NounFollows(cue, index, index));
        }
        else if (name is null && symbol is "\"" or "'" && cue.Data.GetUnits(symbol == "\"" ? "in" : "ft").FirstOrDefault() is { } mark)
        {
            name = Verbalizers.Unit(mark, second, NounFollows(cue, index, index));
        }
        else if (name is null)
        {
            name = cue.Data.TryGetZone(symbol, ZoneKind.Meridiem, out var zone) ? zone.Spoken : null;
        }

        // A bare number, a hyphen and a code (3966-3B, 800-63B) is an identifier, read like SCP-3966-3B and 3966-A (R56); an en dash keeps its range (5–10D)
        if (name is null && start == dash && text[dash] == '-' && NumericFacts.IsCodePart(cue.Data, symbol))
        {
            reading = DialectReadings.Hyphenated(cue, index);
            return reading.Changes;
        }

        name ??= symbol.Length is >= 1 and <= 3 && symbol.All(char.IsAsciiLetterUpper) ? Verbalizers.Letters(symbol) : null;

        if (name is null)
        {
            return false;
        }

        reading = Spoken(cue[index], "I-34", "T-08.8", RangeEndWords(first) + " to " + RangeEndWords(second) + " " + name);
        return true;
    }

    /// <summary>
    ///     Reads a number that brackets restate (<c>one (1) light</c>, <c>3 (three) boys</c>, <c>half (1/2)</c>, I-06): the brackets and the form in them are silent when both forms say the same number.
    /// </summary>
    internal static bool TryRestated(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        if (index == 0 || cue[index].Shape != PieceShape.Punct || cue.Word(index) != "(")
        {
            return false;
        }

        var close = index + 1;
        while (close < cue.Count && close < index + 6 && cue[close].Shape != PieceShape.Punct)
        {
            close++;
        }

        if (close == index + 1 || close >= cue.Count || cue.Word(close) != ")" || !cue.TouchesNext(index) || !cue.TouchesNext(close - 1))
        {
            return false;
        }

        var inner = cue.Text[cue[index + 1].Start..cue[close - 1].End].ToLowerInvariant().Replace('-', ' ');
        var forms = SpokenForms(inner, cue.Data);
        var restated = forms.Length > 0
            ? SaidBefore(cue.Text, cue[index].Start, forms)
            : Array.IndexOf(SpokenForms(cue.Word(index - 1), cue.Data), inner) >= 0;
        if (!restated)
        {
            return false;
        }

        var spans = new ReadSpan[close - index + 1];
        for (var i = 0; i < spans.Length; i++)
        {
            spans[i] = new ReadSpan(cue[index + i].Start, cue[index + i].Length, string.Empty, NormalizationKind.Dropped);
        }

        reading = new Reading("I-06", "T-12.5", spans.Length, spans);
        return true;
    }

    /// <summary>
    ///     Gets the words a number written in figures is spoken with: the amount (also without the zeros of its fraction) or the fraction in lowest terms (also without its "one").
    /// </summary>
    private static string[] SpokenForms(string text, NormalizationData data)
    {
        if (IsPlainAmount(text))
        {
            return [Amount(text), Amount(text.Contains('.', StringComparison.Ordinal) ? text.TrimEnd('0').TrimEnd('.') : text)];
        }

        var parts = text.Split('/');
        if (parts.Length != 2 || !parts.All(part => part.Length is >= 1 and <= 9 && part.All(char.IsAsciiDigit)) || parts[1].TrimStart('0').Length == 0)
        {
            return [];
        }

        var (top, bottom) = (long.Parse(parts[0], CultureInfo.InvariantCulture), long.Parse(parts[1], CultureInfo.InvariantCulture));
        var divisor = (long)System.Numerics.BigInteger.GreatestCommonDivisor(top, bottom);
        var named = Fraction((top / divisor).ToString(CultureInfo.InvariantCulture), (bottom / divisor).ToString(CultureInfo.InvariantCulture), data);
        return named.StartsWith("one ", StringComparison.Ordinal) ? [named, named[4..]] : [named];
    }

    /// <summary>
    ///     Tells whether one of the forms ends the text before an offset as whole words that no further number word precedes (<c>one hundred and five</c> ends in "five" but not in the number 5);
    ///     an opening bracket or quote directly before the form is a word boundary (<c>(fifty (50) centimeter thickness)</c>).
    /// </summary>
    private static bool SaidBefore(string text, int end, string[] forms)
    {
        var written = text[Math.Max(0, end - 80)..end].ToLowerInvariant().Replace('-', ' ').Replace(" and ", " ", StringComparison.Ordinal).TrimEnd();
        foreach (var form in forms)
        {
            if (!written.EndsWith(form, StringComparison.Ordinal))
            {
                continue;
            }

            var rest = written[..^form.Length];
            var opened = rest.TrimEnd('(', '[', '{', '"', '\u201C', '\u2018');
            var words = opened.TrimEnd();
            if ((words.Length == 0 || words.Length < opened.Length || opened.Length < rest.Length) && !Verbalizers.IsNumberWord(words[(words.LastIndexOf(' ') + 1)..]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Reads old British money written with the letters of £ s d (I-29, Q25): <c>26s. 4d.</c> is "twenty six shillings and fourpence", also <c>7s 6d</c>, <c>4d.</c>, <c>5l. 10s.</c> and <c>10/-</c>.
    /// </summary>
    internal static bool TryOldMoney(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        if (!OldMoneyPart(cue, index, out var digits, out var letter))
        {
            return false;
        }

        var dot = letter != '-' && IsPeriodAfter(cue, index);
        var next = index + (dot ? 2 : 1);
        var other = string.Empty;
        var nextLetter = next < cue.Count && OldMoneyPart(cue, next, out other, out var found) ? found : '\0';
        var eligible = letter switch
        {
            's' => (dot || nextLetter == 'd') && digits.Length <= 3 && digits[0] != '0' && !cue.PreviousIs(CueGroup.DecadeLead, index),
            'd' => dot && Verbalizers.ParseSmall(digits) is >= 1 and <= 12 && !IsMonthBefore(cue, index),
            'l' => dot && nextLetter == 's',
            _ => true,
        };
        var sign = letter switch { 'l' => "\u00A3", '-' => "s.", _ => letter + "." };
        if (!eligible || !cue.Data.TryGetCurrency(sign, out var coin))
        {
            return false;
        }

        var singular = digits.TrimStart('0') == "1" || (letter == '-' && NounFollows(cue, index, index));
        var unitName = singular ? coin.MajorSingular : coin.MajorPlural;
        var main = letter == 'd' ? Pence(coin, digits) : Verbalizers.Cardinal(digits) + " " + unitName;
        var last = index + (dot ? 1 : 0);
        var spans = new List<ReadSpan> { new(cue[index].Start, cue[last].End - cue[index].Start, main, NormalizationKind.Currency) };
        if (letter == 's' && nextLetter == 'd' && cue.Data.TryGetCurrency("d.", out var penny))
        {
            last = next + (IsPeriodAfter(cue, next) ? 1 : 0);
            var none = Verbalizers.ParseSmall(other) == 0;
            spans.Add(new ReadSpan(cue[next].Start, cue[last].End - cue[next].Start, none ? string.Empty : "and " + Pence(penny, other), none ? NormalizationKind.Dropped : NormalizationKind.Currency));
        }

        var ends = cue[last].Shape == PieceShape.Punct && letter is 's' or 'd';
        reading = new Reading("I-29", "T-08.8", last - index + 1, [.. spans], ends ? AbbreviationRole.Suffix : null, ends ? cue[last].End : -1);
        return true;
    }

    /// <summary>
    ///     Reads the digits and the letter of a piece that may be a part of old British money: <c>26s</c>, <c>4d</c>, <c>5l</c>, <c>10/-</c>.
    /// </summary>
    private static bool OldMoneyPart(CueContext cue, int index, out string digits, out char letter)
    {
        var text = cue.Word(index);
        digits = text.TrimEnd('s', 'd', 'l', '/', '-');
        letter = text[^1];
        var tail = text.Length - digits.Length;
        return cue[index].Shape is PieceShape.DigitsLetters or PieceShape.Mixed && cue[index].PrefixLength == 0 && digits.Length is >= 1 and <= 4
            && digits.All(char.IsAsciiDigit) && (tail == 1 ? letter is 's' or 'd' or 'l' : text.EndsWith("/-", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Reads an amount of pence: <c>one penny</c>, the fused <c>sixpence</c> up to eleven, <c>twelve pence</c> after.
    /// </summary>
    private static string Pence(CurrencyInfo coin, string digits)
    {
        if (digits.TrimStart('0') == "1")
        {
            return "one " + coin.MajorSingular;
        }

        return Verbalizers.Cardinal(digits) + (Verbalizers.ParseSmall(digits) < 12 ? string.Empty : " ") + coin.MajorPlural;
    }

    // ---- Months ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Reads a day number before a month word (<c>5 Jan.</c>, <c>15th March</c>): "the fifth of January" (T-13.3, I-25, Q4).
    /// </summary>
    internal static Reading DayFirstDate(CueContext cue, int index)
    {
        var piece = cue[index];
        var month = index + 1;
        var abbreviation = cue.TouchesNext(month) && month + 1 < cue.Count && cue[month + 1].Shape == PieceShape.Punct && cue.Word(month + 1) == "."
            && cue.Data.TryGetCalendar(cue.Word(month) + ".", out _);
        var end = abbreviation ? cue[month + 1].End : cue[month].End;
        var the = cue.Is(CueGroup.Article, index - 1) ? string.Empty : "the ";
        var spans = new[]
        {
            new ReadSpan(piece.Start, piece.Length, the + Verbalizers.Ordinal(DayDigits(cue, index)) + " of", NormalizationKind.DateTime),
            new ReadSpan(cue[month].Start, end - cue[month].Start, MonthName(cue, month), NormalizationKind.DateTime),
        };
        return abbreviation
            ? new Reading("I-25", "T-13.3", 3, spans, AbbreviationRole.Suffix, end)
            : new Reading("I-25", "T-13.3", 2, spans);
    }

    /// <summary>
    ///     Gets the full name of a month piece, in capitals inside shouted text.
    /// </summary>
    internal static string MonthName(CueContext cue, int index)
    {
        var name = MonthWord(cue, cue.Word(index));
        return cue[index].Shape == PieceShape.Capitals && index > 0 && cue[index - 1].Shape == PieceShape.Capitals ? name.ToUpperInvariant() : name;
    }

    // ---- Currency, percent and the pieces that complete a quantity (T-15) -------------------------------------------------

    /// <summary>
    ///     Reads a percent piece (I-30): the number or range or fraction before the sign, then "percent"; a range <c>A% to B%</c> says it once at the end unless <c>from</c> is before it.
    /// </summary>
    internal static Reading PercentReading(CueContext cue, int index, string sign, string number)
    {
        var piece = cue[index];
        var dash = number.IndexOfAny(DashSeparators);
        var slash = number.IndexOf('/', StringComparison.Ordinal);
        var parts = number.Split(DashSeparators);
        string? words = null;
        if (dash > 0 && parts.Length == 2 && parts.All(IsPlainAmount))
        {
            words = Amount(parts[0]) + " to " + Amount(parts[1]);
        }
        else if (slash > 0 && number[..slash].All(char.IsAsciiDigit) && number[(slash + 1)..].All(char.IsAsciiDigit))
        {
            words = Fraction(number.AsSpan(0, slash), number.AsSpan(slash + 1), cue.Data);
        }
        else if (IsPlainAmount(number))
        {
            words = Amount(number);
        }

        if (words is null)
        {
            return Leave("I-30", "T-15.4") with { Fallback = true };
        }

        // The percent sign of the first of two percentages is left to the second (97% to 99% is "ninety seven to ninety nine percent")
        var before = cue.Previous(index);
        var fromBefore = cue.Is(CueGroup.RangeOpener, before);
        var range = index + 2 < cue.Count && cue.IsExact(CueGroup.To, index + 1) && cue[index + 2].Shape == PieceShape.Percent && !fromBefore;
        return Spoken(piece, "I-30", "T-15.4", sign + words + (range ? string.Empty : " percent"));
    }

    /// <summary>
    ///     Reads a range whose second amount repeats the currency sign (<c>$5-$10</c>): the currency is said once at the end, "five to ten dollars" (I-29, Q34).
    /// </summary>
    /// <returns>The reading, or <see langword="null"/> when the text is no such range.</returns>
    internal static Reading? CurrencyRange(CueContext cue, int index, string text)
    {
        var dash = text.IndexOfAny(DashSeparators);
        if (dash < 2 || text.Length <= dash + 2 || !IsCurrencySign(text[0]) || text[dash + 1] != text[0] || !cue.Data.TryGetCurrency(text[..1], out var currency))
        {
            return null;
        }

        var (left, right) = (text[1..dash], text[(dash + 2)..]);
        return IsPlainAmount(left) && IsPlainAmount(right) ? AmountRange(cue, index, currency, Amount(left) + " to " + Amount(right)) : null;
    }

    /// <summary>
    ///     Reads a currency amount glued to its sign (I-29, I-32, Q25, Q34, R17): <c>$5.50</c>, <c>€1.200,50</c>, <c>$5M</c>, <c>$5 million</c>, <c>$5-10</c>.
    /// </summary>
    internal static Reading CurrencyAmount(CueContext cue, int index, string coin, string sign, string body)
    {
        var piece = cue[index];
        if (!cue.Data.TryGetCurrency(coin, out var currency) || body.Length == 0 || body.Length > 60)
        {
            return Default(cue, index, "T-15.default");
        }

        var signChar = coin[^1];
        // A range after the sign says the currency once at the end: $5-10 is "five to ten dollars" (Q34)
        var dash = body.IndexOfAny(DashSeparators);
        if (piece.Shape == PieceShape.Dashed && dash > 0 && IsPlainAmount(body[..dash]) && IsPlainAmount(body[(dash + 1)..]))
        {
            return AmountRange(cue, index, currency, sign + Amount(body.AsSpan(0, dash)) + " to " + Amount(body.AsSpan(dash + 1)));
        }

        // The number, then what is glued behind it: a magnitude letter ($5M, $10k) or other letters ($5X)
        var cut = 0;
        while (cut < body.Length && (char.IsAsciiDigit(body[cut]) || body[cut] is '.' or ','))
        {
            cut++;
        }

        var number = body[..cut];
        var letters = body[cut..];
        var european = signChar == '\u20AC' && IsEuropean(number);
        if (!european && !IsPlainAmount(number))
        {
            return Leave("I-29", "T-15.2") with { Fallback = true };
        }

        SplitAmount(number, european, out var whole, out var fraction);
        if (whole.Length > Verbalizers.MaxCardinalDigits)
        {
            return Leave("I-29", "T-15.2") with { Fallback = true };
        }

        // A comma that is no thousands separator is read as written: $1,23 is "one comma two three dollars" (Q19)
        if (piece.Shape == PieceShape.NumericMixed && !european)
        {
            return Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, sign + MixedNumberWords(number) + " " + currency.MajorPlural);
        }

        var magnitude = MagnitudeWord(letters);
        if (magnitude is not null)
        {
            return Say("I-32", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, sign + Magnitude(whole, fraction, magnitude) + " " + currency.MajorPlural);
        }

        // A unit after a slash is "per" and its name ($25/hr is "twenty five dollars per hour"); other letters after the amount stay as written: $5X is "five dollars X"
        if (letters.Length > 0)
        {
            var per = PerUnit(cue, letters);
            return Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, per.Length == 0 ? piece.PrefixLength + number.Length : piece.Length, sign + Money(currency, whole, fraction) + per);
        }

        // A magnitude word after the number: the currency name follows it ($5 million is "five million dollars")
        var next = index + 1;
        if (next < cue.Count && cue[next].Shape == PieceShape.Word && cue.IsCue(CueGroup.Magnitude, next, CuePosition.After))
        {
            var coinName = NounFollows(cue, next, index) ? currency.MajorSingular : currency.MajorPlural;
            var spans = new[]
            {
                new ReadSpan(piece.Start, piece.Length, sign + Amount(number), NormalizationKind.Number),
                new ReadSpan(cue[next].Start, cue[next].Length, (MagnitudeWord(cue.Word(next)) ?? cue.Word(next).ToLowerInvariant()) + " " + coinName, NormalizationKind.Currency),
            };
            return new Reading("I-32", "T-15.6", 2, spans);
        }

        // A whole amount before a noun names the currency in the singular ($500 application fee)
        var wholeOrZero = whole.Length == 0 ? "0" : whole;
        if (IsZero(fraction) && AmountBeforeWord(cue, index, currency, signChar, sign, wholeOrZero) is { } companion)
        {
            return companion;
        }

        var words = IsZero(fraction) && NounFollows(cue, index, index) && !IsParticipleAfterBareAmount(cue, index)
            ? Verbalizers.Cardinal(wholeOrZero) + " " + currency.MajorSingular
            : Money(currency, whole, fraction);
        return Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, sign + words);
    }

    /// <summary>
    ///     Tells whether the word after a currency amount is a past participle or past-tense verb and no determiner stands before the amount (<c>only £300 borrowed money</c>,
    ///     <c>the other £300 represented my keep</c>): the amount is a plain amount, so the currency is plural (R60). <c>a £300 borrowed sum</c> keeps the singular of a compound adjective.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the amount piece.</param>
    private static bool IsParticipleAfterBareAmount(CueContext cue, int index)
    {
        var next = cue.Next(index);
        return next >= 0 && cue[next].Shape == PieceShape.Word && cue.Word(next).Length > 4 && cue.Word(next).EndsWith("ed", StringComparison.Ordinal)
            && !cue.PreviousIs(CueGroup.Determiner, index);
    }

    /// <summary>
    ///     Reads the unit after a slash behind an amount: <c>/hr</c> is " per hour".
    /// </summary>
    /// <returns>The words with their leading space; empty when the letters are no slash and name.</returns>
    internal static string PerUnit(CueContext cue, string letters) =>
        letters.Length > 1 && letters[0] == '/' && letters.Skip(1).All(char.IsAsciiLetter)
            ? " per " + (cue.Data.GetUnits(letters[1..]).FirstOrDefault()?.Singular ?? letters[1..])
            : string.Empty;

    /// <summary>
    ///     Reads a range of two amounts after a currency sign: the currency name once at its end, or behind the magnitude word that follows it (<c>$5-10 billion</c> is "five to ten billion dollars", Q34).
    /// </summary>
    internal static Reading AmountRange(CueContext cue, int index, CurrencyInfo currency, string range)
    {
        var piece = cue[index];
        var next = index + 1;
        if (next >= cue.Count || cue[next].Shape != PieceShape.Word || !cue.IsCue(CueGroup.Magnitude, next, CuePosition.After))
        {
            return Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, range + " " + currency.MajorPlural);
        }

        ReadSpan[] scaled =
        [
            new(piece.Start, piece.Length, range, NormalizationKind.Number),
            new(cue[next].Start, cue[next].Length, (MagnitudeWord(cue.Word(next)) ?? cue.Word(next).ToLowerInvariant()) + " " + currency.MajorPlural, NormalizationKind.Currency),
        ];
        return new Reading("I-32", "T-15.6", 2, scaled);
    }

    /// <summary>
    ///     Reads a whole currency amount by the word after it: the code of the same currency (<c>$5 USD</c>) is the currency name, and the first amount of
    ///     <c>$5 to $10</c> or <c>between $5 and $10</c> leaves the name to the second (Q34).
    /// </summary>
    /// <returns>The reading, or <see langword="null"/> when no such word follows.</returns>
    internal static Reading? AmountBeforeWord(CueContext cue, int index, CurrencyInfo currency, char signChar, string sign, string whole)
    {
        var piece = cue[index];
        var next = index + 1;
        if (next >= cue.Count)
        {
            return null;
        }

        var word = cue.Word(next);
        if (cue[next].Shape == PieceShape.Capitals && word == currency.Code)
        {
            ReadSpan[] pair =
            [
                new(piece.Start, piece.Length, sign + Verbalizers.Cardinal(whole), NormalizationKind.Currency),
                new(cue[next].Start, cue[next].Length, whole.TrimStart('0') == "1" ? currency.MajorSingular : currency.MajorPlural, NormalizationKind.Currency),
            ];
            return new Reading("I-29", "T-15.2", 2, pair);
        }

        var between = cue.Is(CueGroup.Between, index - 1);
        var second = next + 1 < cue.Count && cue[next + 1].PrefixLength > 0 && cue.Text[cue[next + 1].Start] == signChar;
        if (second && (cue.IsExact(CueGroup.To, next) || (between && cue.IsExact(CueGroup.And, next)) || (cue.IsExact(CueGroup.Conjunction, next) && !cue.IsExact(CueGroup.And, next))))
        {
            return Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, sign + Verbalizers.Cardinal(whole));
        }

        return null;
    }

    /// <summary>
    ///     Reads a currency sign standing before the number it belongs to (<c>£ 4</c>): the sign is dropped and the number says the money.
    /// </summary>
    internal static Reading SignBeforeNumber(CueContext cue, int index)
    {
        var sign = cue.SpanOf(index)[0];
        var next = cue[index + 1];
        var body = cue.Word(index + 1);
        if (!cue.Data.TryGetCurrency(sign.ToString(), out var currency) || !IsPlainAmount(body))
        {
            return Default(cue, index, "T-15.default");
        }

        SplitAmount(body, european: false, out var whole, out var fraction);
        if (whole.Length > Verbalizers.MaxCardinalDigits)
        {
            return Leave("I-29", "T-15.2") with { Fallback = true };
        }

        var spans = new[]
        {
            new ReadSpan(cue[index].Start, cue[index].Length, string.Empty, NormalizationKind.Dropped),
            new ReadSpan(next.Start, next.Length, Money(currency, whole, fraction), NormalizationKind.Currency),
        };
        return new Reading("I-29", "T-15.2", 2, spans);
    }

    /// <summary>
    ///     Reads a currency code or sign word beside its amount (I-29, Q25): <c>USD 5</c>, <c>EUR5</c>, <c>5USD</c> and <c>Rs. 500</c> are the amount and the currency name.
    /// </summary>
    internal static bool TryCurrencyCode(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var piece = cue[index];
        var text = cue.Word(index);
        var dot = piece.Shape is PieceShape.Word or PieceShape.Capitals && text.Length > 1 && IsPeriodAfter(cue, index);
        var number = index + (dot ? 2 : 1);
        var spaced = piece.Shape is PieceShape.Word or PieceShape.Capitals && text.Length > 1 && number < cue.Count
            && cue[number].PrefixLength == 0 && cue[number].Shape is PieceShape.Digits or PieceShape.Number or PieceShape.Dotted;
        var (code, amount) = (string.Empty, string.Empty);
        if (spaced)
        {
            (code, amount) = (dot ? text + "." : text, cue.Word(number));
        }
        else if (piece.Shape == PieceShape.LetterDigit && text.Length > 3)
        {
            (code, amount) = (text[..3], text[3..]);
        }
        else if (piece.Shape == PieceShape.DigitsLetters)
        {
            var cut = NumberEnd(text, 0, clock: false);
            (code, amount) = (text[cut..], text[..cut]);
        }

        if (!IsPlainAmount(amount) || !cue.Data.TryGetCurrency(code, out var coin))
        {
            return false;
        }

        // A currency symbol of one letter (the penny p) names a minor unit, so an amount of more than two digits is none of it (1080p)
        if (code.Length == 1 && char.IsAsciiLetter(code[0]) && amount.Length > 2)
        {
            return false;
        }

        SplitAmount(amount, european: false, out var whole, out var fraction);
        if (whole.Length > Verbalizers.MaxCardinalDigits)
        {
            return false;
        }

        var words = Money(coin, whole, fraction);
        if (!spaced)
        {
            reading = Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, words);
            return true;
        }

        ReadSpan[] spans = [new(piece.Start, (dot ? cue[index + 1].End : piece.End) - piece.Start, string.Empty, NormalizationKind.Dropped), new(cue[number].Start, cue[number].Length, words, NormalizationKind.Currency)];
        reading = new Reading("I-29", "T-15.2", number - index + 1, spans);
        return true;
    }

    /// <summary>
    ///     Takes the piece after a number reading into the reading when it completes the quantity: a percent sign, a currency sign or code, a unit symbol,
    ///     or the meridiem of a time (I-30, I-29, I-31, I-26).
    /// </summary>
    internal static Reading CompleteQuantity(CueContext cue, int index, Reading reading)
    {
        if (reading.Pieces != 1 || reading.Spans is not { Length: 1 } || index + 1 >= cue.Count)
        {
            return reading;
        }

        if (reading.IdeaId == "I-26" || (reading.IdeaId == "I-43" && cue[index].Shape == PieceShape.Digits && cue[index].Length <= 2))
        {
            var timed = AttachMeridiem(cue, index, reading);
            if (timed.Pieces > 1)
            {
                return timed;
            }
        }

        return reading.IdeaId is "I-33" or "I-34" or "I-37" or "I-43" or "I-59" or "I-61" or "I-64" || reading.RuleId == "T-07.7" || IsSignedNumber(cue, index, reading) ? AttachMeasure(cue, index, reading) : reading;
    }

    /// <summary>
    ///     Tells whether a reading is a number with a sign glued before it that the symbol table names (<c>±5</c>, <c>~5</c>, <c>≥5</c>), which a unit after it completes.
    /// </summary>
    private static bool IsSignedNumber(CueContext cue, int index, Reading reading) =>
        reading.IdeaId == "I-53" && cue[index].PrefixLength > 0 && cue[index].Shape is PieceShape.Digits or PieceShape.Number or PieceShape.Dotted;

    /// <summary>
    ///     Takes the meridiem after a time into the reading: <c>pm</c>, <c>p.m.</c> or <c>P. M.</c> is "P M" and its period is part of the abbreviation (R37).
    /// </summary>
    internal static Reading AttachMeridiem(CueContext cue, int index, Reading reading)
    {
        var next = index + 1;
        var word = cue.Word(next);
        var first = reading.Spans![0];
        if (cue.Data.TryGetZone(word, ZoneKind.Meridiem, out var zone) && cue[next].Shape is PieceShape.Word or PieceShape.Capitals or PieceShape.Roman or PieceShape.DottedLetters)
        {
            var end = next + (IsPeriodAfter(cue, next) ? 1 : 0);
            return reading with { Pieces = end - index + 1, Spans = SpansAfter(first, cue[next].Start, cue[end].End, zone.Spoken, NormalizationKind.DateTime), Role = end > next ? WordReadings.MeridiemRole(cue, end, AbbreviationRole.Suffix) : null, PeriodEnd = end > next ? cue[end].End : -1 };
        }

        // The spaced form: A, a period, M and a period
        if (word.Length == 1 && word[0] is 'A' or 'a' or 'P' or 'p' && next + 2 < cue.Count && cue.TouchesNext(next) && cue.Word(next + 1) == "." && cue.Word(next + 2) is "M" or "m")
        {
            var end = next + 2 + (IsPeriodAfter(cue, next + 2) ? 1 : 0);
            var letter = new ReadSpan(cue[next].Start, cue[next + 1].End - cue[next].Start, char.ToUpperInvariant(word[0]).ToString(), NormalizationKind.DateTime);
            var tail = new ReadSpan(cue[next + 2].Start, cue[end].End - cue[next + 2].Start, "M", NormalizationKind.DateTime);
            return reading with { Pieces = end - index + 1, Spans = [first, letter, tail], Role = end > next + 2 ? WordReadings.MeridiemRole(cue, end, AbbreviationRole.Suffix) : null, PeriodEnd = end > next + 2 ? cue[end].End : -1 };
        }

        return reading;
    }

    /// <summary>
    ///     Takes the period that touches a piece into its reading when the reading is a unit written as an abbreviation (<c>5ft.</c>): the period is part of the unit unless it ends the sentence.
    /// </summary>
    internal static Reading TakePeriod(CueContext cue, int index, Reading reading)
    {
        if (!IsPeriodAfter(cue, index) || reading.Spans is not { Length: 1 } spans)
        {
            return reading;
        }

        var end = cue[index + 1].End;
        return reading with { Pieces = 2, Spans = [spans[0] with { Length = end - spans[0].Start }], Role = AbbreviationRole.Suffix, PeriodEnd = end };
    }

    /// <summary>
    ///     Takes the piece after a number reading into it: a percent sign (modulo before another number), a currency sign or code, or a unit symbol (I-30, I-29, I-31, I-44).
    /// </summary>
    internal static Reading AttachMeasure(CueContext cue, int index, Reading reading)
    {
        var next = index + 1;
        var piece = cue[next];
        if (piece.Shape == PieceShape.Punct)
        {
            return reading;
        }

        var word = cue.Word(next);
        var number = reading.Spans![0];

        // A currency code after a magnitude word (5 million USD) is the currency name: "five million dollars"
        if (cue.IsCue(CueGroup.Magnitude, next, CuePosition.After) && next + 1 < cue.Count && cue[next + 1].Shape == PieceShape.Capitals && cue.Data.TryGetCurrency(cue.Word(next + 1), out var coin))
        {
            return reading with { IdeaId = "I-32", RuleId = "T-15.6", Pieces = 3, Spans = [number, new ReadSpan(cue[next + 1].Start, cue[next + 1].Length, coin.MajorPlural, NormalizationKind.Currency)] };
        }

        // T-15.3 A percent sign between two numbers with spaces: modulo; T-15.4 otherwise: percent (I-44, I-30)
        if (word == "%")
        {
            var modulo = next + 1 < cue.Count && cue[next + 1].Shape is PieceShape.Digits or PieceShape.Number && cue[next + 1].PrefixLength == 0;
            return reading with { IdeaId = modulo ? "I-44" : "I-30", RuleId = modulo ? "T-15.3" : "T-15.4", Pieces = 2, Spans = SpansAfter(number, piece.Start, piece.End, modulo ? "modulo" : "percent", NormalizationKind.Number) };
        }

        // T-15.4 "per cent" written out is the percent sign (I-30)
        if (IsPerCent(cue, next))
        {
            return PerCent(cue, index, reading);
        }

        var amount = cue.Word(index);
        var currencyWord = (word.Length == 3 && word.All(char.IsAsciiLetterUpper)) || (word.Length == 1 && IsCurrencySign(word[0]));
        if (currencyWord && cue.Data.TryGetCurrency(word, out var currency))
        {
            return WithCurrency(cue, index, reading, currency);
        }

        // T-15.5 Fluid ounces written "fl oz" (4 fl oz): the two words are one unit (I-31)
        if (word == "fl" && next + 1 < cue.Count && cue.Word(next + 1) == "oz")
        {
            var ounce = next + 1;
            var stop = IsPeriodAfter(cue, ounce);
            var last = stop ? cue[ounce + 1].End : cue[ounce].End;
            var fluid = Verbalizers.Unit(new UnitInfo("fl oz", "fluid ounce", "fluid ounces", UnitFamily.Volume, null), amount.TrimStart('-', '+', '\u00B1'), NounFollows(cue, ounce, index) && !IsWrittenPlural(cue, "oz", stop));
            var ounces = fluid["fluid ".Length..];
            return reading with { IdeaId = "I-31", RuleId = "T-15.5", Pieces = ounce - index + (stop ? 2 : 1), Spans = [reading.Spans[0], new ReadSpan(cue[next].Start, cue[next].Length, "fluid", NormalizationKind.Unit), new ReadSpan(cue[ounce].Start, last - cue[ounce].Start, ounces, NormalizationKind.Unit)], Role = stop ? AbbreviationRole.Suffix : null, PeriodEnd = stop ? last : -1 };
        }

        // T-15.5 A listed unit symbol after the number, or after a magnitude word (2 million lbs.) (I-31)
        if (FindUnit(cue, index, next, word) is { } unit)
        {
            return WithUnit(cue, index, reading, next, unit, amount, adjacent: true);
        }

        var scaled = next + 1 < cue.Count && cue.IsCue(CueGroup.Magnitude, next, CuePosition.After) ? FindUnit(cue, index, next + 1, cue.Word(next + 1)) : null;
        return scaled is { LetterCue: null } ? WithUnit(cue, index, reading, next + 1, scaled, "2", adjacent: false) : reading;
    }

    /// <summary>
    ///     Takes "per cent" after a number into the reading: the percent sign written out is "percent", and the period of the abbreviation (<c>per cent.</c>) is part of it unless it ends the sentence (I-30).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the number piece; "per" and "cent" follow it.</param>
    /// <param name="reading">The reading of the number.</param>
    /// <returns>The reading of the number and the percent word.</returns>
    internal static Reading PerCent(CueContext cue, int index, Reading reading)
    {
        var cent = index + 2;
        var period = IsPeriodAfter(cue, cent);
        var end = period ? cue[cent + 1].End : cue[cent].End;
        return reading with
        {
            IdeaId = "I-30",
            RuleId = "T-15.4",
            Pieces = cent - index + (period ? 2 : 1),
            Spans = SpansAfter(reading.Spans![0], cue[index + 1].Start, end, "percent", NormalizationKind.Number),
            Role = period ? AbbreviationRole.Suffix : null,
            PeriodEnd = period ? end : -1,
        };
    }

    /// <summary>
    ///     Takes a unit symbol into the reading of the number before it (I-31): the number and the unit name, singular for exactly one and before a noun; the period of an abbreviation is part of the unit.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the number piece.</param>
    /// <param name="reading">The reading of the number.</param>
    /// <param name="unitIndex">The index of the unit piece.</param>
    /// <param name="unit">The unit.</param>
    /// <param name="amount">The amount as written, which decides singular or plural (a magnitude word makes it plural).</param>
    /// <param name="adjacent">Whether the unit stands right after the number, so a gap other than a plain space is replaced by one space; otherwise a magnitude word stands between and is left as written.</param>
    private static Reading WithUnit(CueContext cue, int index, Reading reading, int unitIndex, UnitInfo unit, string amount, bool adjacent)
    {
        var piece = cue[unitIndex];
        var number = reading.Spans![0];
        var bare = amount.TrimStart('-', '+', '\u00B1');
        var below = !number.Spoken.StartsWith("and ", StringComparison.Ordinal)
            && ((amount.Contains('/', StringComparison.Ordinal) && amount.Split('/') is [var top, var bottom] && IsFractionBelowOne(top, bottom)) || (bare.Length == 1 && IsVulgar(bare[0])));
        var period = IsPeriodAfter(cue, unitIndex);
        var name = Verbalizers.Unit(unit, below ? "1" : bare, NounFollows(cue, unitIndex, index) && !IsWrittenPlural(cue, cue.Word(unitIndex), period));
        var end = period ? cue[unitIndex + 1].End : piece.End;
        var counted = number with { Spoken = (unit.Family == UnitFamily.Time && FollowsDuration(cue, index) ? "and " : string.Empty) + number.Spoken };
        var spans = adjacent ? SpansAfter(counted, piece.Start, end, name, NormalizationKind.Unit) : [counted, new ReadSpan(piece.Start, end - piece.Start, name, NormalizationKind.Unit)];
        return reading with { IdeaId = "I-31", RuleId = "T-15.5", Pieces = unitIndex - index + (period ? 2 : 1), Spans = spans, Role = period ? AbbreviationRole.Suffix : null, PeriodEnd = period ? end : -1 };
    }

    /// <summary>
    ///     Takes the currency sign or code after a number into the reading (<c>5 USD</c>, <c>5.50 EUR</c>): the number, then the currency name with any minor unit (I-29, Q25).
    /// </summary>
    internal static Reading WithCurrency(CueContext cue, int index, Reading reading, CurrencyInfo currency)
    {
        var next = index + 1;
        var text = cue.Word(index);
        var piece = cue[next];
        if (cue[index].PrefixLength > 0 || !IsPlainAmount(text))
        {
            return reading;
        }

        SplitAmount(text, european: false, out var whole, out var fraction);
        if (whole.Length == 0 || whole.Length > Verbalizers.MaxCardinalDigits)
        {
            return reading;
        }

        // A whole amount keeps its words and the currency name follows; a decimal splits the money words around the name: "five" and "euros fifty"
        var first = reading.Spans![0];
        var name = whole.TrimStart('0') == "1" ? currency.MajorSingular : currency.MajorPlural;
        if (fraction.Length > 0)
        {
            var money = Money(currency, whole, fraction);
            var lead = Verbalizers.Cardinal(whole);
            if (money.StartsWith(lead + " ", StringComparison.Ordinal))
            {
                first = new ReadSpan(cue[index].Start, cue[index].Length, lead, NormalizationKind.Number);
                name = money[(lead.Length + 1)..];
            }
        }

        return reading with { IdeaId = "I-29", RuleId = "T-15.2", Pieces = 2, Spans = SpansAfter(first, piece.Start, piece.End, name, NormalizationKind.Currency) };
    }

    /// <summary>
    ///     Gets the spans of a number and the word after it: always two spans, one for the number and one for the word, so no span ever holds white space (A5'). A gap of
    ///     anything but a plain space (a no-break space, a tab, a line break) stays as written between them.
    /// </summary>
    /// <param name="number">The span of the number, before the word.</param>
    /// <param name="start">The start offset of the word.</param>
    /// <param name="end">The exclusive end offset of the word, its period included.</param>
    /// <param name="spoken">The words that replace the word.</param>
    /// <param name="kind">What produced the words.</param>
    /// <returns>The spans.</returns>
    private static ReadSpan[] SpansAfter(ReadSpan number, int start, int end, string spoken, NormalizationKind kind) =>
        [number, new ReadSpan(start, end - start, spoken, kind)];
}
