using System.Globalization;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The readings of numbers that the decision table calls (ideas I-26, I-34, I-36, I-43 and I-64): clock and military times,
///     plain values, decimals, range endpoints, ranges and scores. Each reading takes the digit groups of a piece and returns the
///     spoken words; whether a piece is one of these is decided by the rules, never here. Stateless and thread-safe.
/// </summary>
internal static class NumericReadings
{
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
    ///     Reads a number as written (I-43, I-64): a cardinal, a decimal with every fraction zero kept, thousands separators ignored.
    /// </summary>
    /// <param name="text">The number, such as <c>1,234.50</c>, <c>3.14</c>, <c>.5</c> or <c>42</c>.</param>
    /// <returns>The words.</returns>
    internal static string Amount(ReadOnlySpan<char> text)
    {
        SplitAmount(text, european: false, out var whole, out var fraction);
        return fraction.Length == 0 ? Value(whole) : Decimal(whole, fraction);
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

        var top = ParseSmall(numerator);
        var bottom = ParseSmall(denominator);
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
        var cut = 0;
        while (cut < body.Length && char.IsAsciiDigit(body[cut]))
        {
            cut++;
        }

        var whole = body[..cut];
        var rest = body[cut..];
        (string Top, string Bottom) parts;
        if (rest.Length == 1 && VulgarGlyphs.IndexOf(rest[0]) is >= 0 and var at)
        {
            parts = VulgarParts[at];
        }
        else if (rest.Length > 1 && rest[0] == '\u2044' && whole.Length > 0 && rest.Skip(1).All(char.IsAsciiDigit))
        {
            (parts, whole) = ((whole, rest[1..]), string.Empty);
        }
        else
        {
            return null;
        }

        var fraction = Fraction(parts.Top, parts.Bottom, data, mixed: whole.Length > 0 || afterWhole);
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
    internal static string? Power(string text)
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

        var bare = cut > 0 ? text[..cut] : text[..^1];
        var exponent = cut > 0 ? text[(cut + width)..] : superscript.ToString(CultureInfo.InvariantCulture);
        var negative = exponent.StartsWith('-');
        var digits = negative ? exponent[1..] : exponent;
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

            if (digits.Length <= NumberVerbalizer.MaxCardinalDigits)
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
        return parts.Count switch
        {
            0 => "zero seconds",
            1 => parts[0],
            _ => string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1],
        };
    }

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

    /// <summary>
    ///     Parses at most four ASCII digits.
    /// </summary>
    /// <param name="digits">One to four ASCII digits.</param>
    /// <returns>The value.</returns>
    private static int ParseSmall(ReadOnlySpan<char> digits) => int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
}
