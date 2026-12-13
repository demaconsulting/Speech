using System.Globalization;
using System.Text;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The shared ways of speaking numbers, letters and separators that every reading of the normalizer calls (ideas
///     I-59 to I-66 of <c>data/normalization-examples/IDEAS.md</c>, and the capital of I-67): cardinal, digit by digit
///     with the one zero rule, pairs and grouped digits, years, ordinals, decimals, fractions, currency, units, letter
///     spelling, separator names and the syllable arithmetic of L-22.
/// </summary>
/// <remarks>
///     The readings choose <i>which</i> verbalizer a text gets (the decision table); a verbalizer never looks at the
///     context, so one rule (the zero rule, the year rule) has one implementation. Every method reads ASCII digits only,
///     returns lower-case words separated by single spaces (no hyphen, no digit, no "and" inside a cardinal) and is
///     culture independent. The number words are built here from the small word tables below. Stateless and thread-safe;
///     a malformed argument throws, because the reading that calls has already tested the shape.
/// </remarks>
internal static class Verbalizers
{
    /// <summary>The largest number of significant digits a cardinal, ordinal or year-like reading accepts when the number is not written with separators (999 trillion).</summary>
    internal const int MaxCardinalDigits = 15;

    /// <summary>The largest number of significant digits <see cref="Cardinal(ReadOnlySpan{char}, int)"/> reads (999 quintillion): a number written with thousands separators or as an ordinal is read up to it.</summary>
    internal const int MaxWrittenDigits = 21;

    /// <summary>The largest number of digits that is read digit by digit.</summary>
    internal const int MaxSpelledDigits = 64;

    /// <summary>The largest number of digits after a decimal point that is read.</summary>
    internal const int MaxFractionDigits = 32;

    /// <summary>The documented upper bound of the length of any spoken value, in characters.</summary>
    internal const int MaxSpokenLength = 1024;

    /// <summary>The words of the numbers 0 to 19 (the first ten are the digit words).</summary>
    private static readonly string[] Ones =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
    ];

    /// <summary>The words of the multiples of ten, indexed by the tens digit (the first two entries are unused).</summary>
    private static readonly string[] Tens =
        [string.Empty, string.Empty, "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    /// <summary>The scale words, indexed by the number of groups of three digits below them.</summary>
    private static readonly string[] Scales = [string.Empty, "thousand", "million", "billion", "trillion", "quadrillion", "quintillion"];

    /// <summary>The plural decade words, indexed by the tens digit (the first entry is unused).</summary>
    private static readonly string[] Decades =
        [string.Empty, "tens", "twenties", "thirties", "forties", "fifties", "sixties", "seventies", "eighties", "nineties"];

    /// <summary>
    ///     Gets the cardinal words of a number written in ASCII digits (I-59).
    /// </summary>
    /// <param name="digits">The digits; leading zeros are ignored.</param>
    /// <param name="maxDigits">The most significant digits to read: <see cref="MaxCardinalDigits"/> by default, <see cref="MaxWrittenDigits"/> for a number written with separators or as an ordinal.</param>
    /// <returns>For example <c>one thousand two hundred thirty four</c>; <c>zero</c> for <c>0</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> is empty, holds another character or is too long.</exception>
    internal static string Cardinal(ReadOnlySpan<char> digits, int maxDigits = MaxCardinalDigits)
    {
        RequireDigits(digits);
        var significant = digits.TrimStart('0');
        if (significant.Length > maxDigits)
        {
            throw new ArgumentException("A cardinal has too many significant digits.", nameof(digits));
        }

        // Read in groups of three digits from the right, so only the first (leftmost) group may be shorter
        var parts = new List<string>();
        for (var end = significant.Length; end > 0; end -= 3)
        {
            var group = ParseSmall(significant[Math.Max(0, end - 3)..end]);
            if (group != 0)
            {
                var words = UnderThousand(group);
                var scale = (significant.Length - end) / 3;
                parts.Insert(0, scale == 0 ? words : words + " " + Scales[scale]);
            }
        }

        return parts.Count == 0 ? "zero" : string.Join(' ', parts);
    }

    /// <summary>
    ///     Gets the cardinal words of a non-negative whole number (I-59).
    /// </summary>
    /// <param name="value">The value, 0 or more.</param>
    /// <returns>The words.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
    internal static string Cardinal(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        return Cardinal(value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    ///     Gets the ordinal words of a number written in ASCII digits (I-63); a leading zero is ignored (<c>01st</c> is <c>first</c>, R50).
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <param name="maxDigits">The most significant digits to read, as for <see cref="Cardinal(ReadOnlySpan{char}, int)"/>.</param>
    /// <returns>For example <c>twenty third</c>, <c>one hundredth</c>, <c>zeroth</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> is empty, holds another character or is too long.</exception>
    internal static string Ordinal(ReadOnlySpan<char> digits, int maxDigits = MaxCardinalDigits)
    {
        // Only the last word of the cardinal changes: twenty one becomes twenty first
        var cardinal = Cardinal(digits, maxDigits);
        var last = cardinal.LastIndexOf(' ') + 1;
        return string.Concat(cardinal.AsSpan(0, last), OrdinalWord(cardinal[last..]));
    }

    /// <summary>
    ///     Gets the words of the digits one at a time with the one zero rule (I-60, Q8b, R25): a single zero among other
    ///     digits is <c>oh</c>; a zero that starts the number (unless <paramref name="leadingZeroIsOh"/>), a repeated
    ///     zero and a zero standing alone are <c>zero</c>.
    /// </summary>
    /// <param name="digits">The digits, 1 to 64.</param>
    /// <param name="leadingZeroIsOh">Whether a single zero that starts the string is <c>oh</c> too (the start of a phone group, <c>0199</c>).</param>
    /// <returns>For example <c>nine oh two one oh</c> for <c>90210</c>, <c>three zero zero seven</c> for <c>3007</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> is empty, holds another character or is longer than 64.</exception>
    internal static string Digits(ReadOnlySpan<char> digits, bool leadingZeroIsOh = false)
    {
        RequireSpellable(digits);
        var words = new StringBuilder(digits.Length * 6);
        for (var i = 0; i < digits.Length; i++)
        {
            if (i > 0)
            {
                words.Append(' ');
            }

            if (digits[i] != '0')
            {
                words.Append(Ones[digits[i] - '0']);
                continue;
            }

            // A zero is "oh" only when it stands alone among other digits
            var repeated = (i > 0 && digits[i - 1] == '0') || (i + 1 < digits.Length && digits[i + 1] == '0');
            var startsNumber = i == 0 && !leadingZeroIsOh;
            words.Append(digits.Length == 1 || repeated || startsNumber ? "zero" : "oh");
        }

        return words.ToString();
    }

    /// <summary>
    ///     Gets the grouped reading of a digit string (I-61): two digits are one pair, three are a digit and a pair
    ///     (<c>128</c> is <c>one twenty eight</c>), four are two pairs (<c>1234</c> is <c>twelve thirty four</c>); a round
    ///     hundred is <c>fifteen hundred</c> and a round thousand its cardinal.
    /// </summary>
    /// <param name="digits">Two, three or four digits.</param>
    /// <returns>The words.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> is not two to four ASCII digits.</exception>
    internal static string Grouped(ReadOnlySpan<char> digits)
    {
        RequireDigits(digits);
        switch (digits.Length)
        {
            case 2:
                return Pair(digits);
            case 3:
                return digits[1] == '0' && digits[2] == '0' ? Cardinal(digits) : Cardinal(digits[..1]) + " " + Pair(digits[1..]);
            case 4:
                if (digits[1..].SequenceEqual("000"))
                {
                    return Cardinal(digits);
                }

                return digits[2] == '0' && digits[3] == '0' ? Cardinal(digits[..2]) + " hundred" : Pair(digits[..2]) + " " + Pair(digits[2..]);
            default:
                throw new ArgumentException("A grouped reading takes two to four digits.", nameof(digits));
        }
    }

    /// <summary>
    ///     Gets the reading of exactly four identifier digits (T-02.4): two pairs when neither pair starts with 0 and the
    ///     pairs say no more syllables than the digits one by one (ties go to pairs, L-22), otherwise the digits one by one.
    /// </summary>
    /// <param name="digits">Exactly four digits.</param>
    /// <returns>For example <c>forty ninety</c> for <c>4090</c> and <c>two oh four eight</c> for <c>2048</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> is not exactly four ASCII digits.</exception>
    internal static string FourDigitIdentifier(ReadOnlySpan<char> digits)
    {
        RequireDigits(digits);
        if (digits.Length != 4)
        {
            throw new ArgumentException("An identifier of this kind has exactly four digits.", nameof(digits));
        }

        var spelled = Digits(digits);
        if (digits[0] == '0' || digits[2] == '0')
        {
            return spelled;
        }

        var pairs = Pair(digits[..2]) + " " + Pair(digits[2..]);
        return Syllables(pairs) <= Syllables(spelled) ? pairs : spelled;
    }

    /// <summary>
    ///     Gets the year reading of a number (I-62, Q11): four digits are two pairs (<c>1905</c> is <c>nineteen oh five</c>,
    ///     <c>2010</c> is <c>twenty ten</c>, <c>1900</c> is <c>nineteen hundred</c>) except 2000 to 2009 and whole thousands
    ///     (<c>two thousand five</c>); three digits are a digit and a pair; one or two digits are an abbreviated year
    ///     (<c>05</c> is <c>oh five</c>, <c>26</c> is <c>twenty six</c>, Q20).
    /// </summary>
    /// <param name="digits">One to four digits.</param>
    /// <returns>The words.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> is not one to four ASCII digits.</exception>
    internal static string Year(ReadOnlySpan<char> digits)
    {
        RequireDigits(digits);
        return digits.Length switch
        {
            4 => FourDigitYear(digits),
            3 => Grouped(digits),
            2 => digits[0] == '0' ? Pair(digits) : Cardinal(digits),
            1 => Cardinal(digits),
            _ => throw new ArgumentException("A year has one to four digits.", nameof(digits)),
        };
    }

    /// <summary>
    ///     Gets the plural decade words (I-55): <c>1990</c> is <c>nineteen nineties</c>, <c>90</c> is <c>nineties</c>,
    ///     <c>2000</c> is <c>two thousands</c>.
    /// </summary>
    /// <param name="digits">Two digits ending in zero, or four digits ending in zero from 1000 to 2099.</param>
    /// <returns>The words, without any <c>s</c> of the source.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> is not a decade.</exception>
    internal static string Decade(ReadOnlySpan<char> digits)
    {
        RequireDigits(digits);
        if (digits.Length == 2 && digits[0] != '0' && digits[1] == '0')
        {
            return Decades[digits[0] - '0'];
        }

        var value = digits.Length == 4 && digits[3] == '0' ? ParseSmall(digits) : 0;
        if (value is < 1000 or > 2099)
        {
            throw new ArgumentException("A decade is two digits, or four digits from 1000 to 2099, ending in zero.", nameof(digits));
        }

        if (value % 1000 == 0)
        {
            return UnderThousand(value / 1000) + " thousands";
        }

        return UnderThousand(value / 100) + " " + (value % 100 == 0 ? "hundreds" : Decades[value % 100 / 10]);
    }

    /// <summary>
    ///     Gets the words of a decimal number (I-64, Q19, R36): the integer part, the separator word and each fraction digit
    ///     (zeros kept); a missing integer part is <c>zero</c>.
    /// </summary>
    /// <param name="integerDigits">The digits before the separator; may be empty.</param>
    /// <param name="fractionDigits">The digits after the separator, 1 to 32.</param>
    /// <param name="separator">The word for the separator: <c>point</c>, or <c>comma</c> for a comma decimal (<c>3,14</c>).</param>
    /// <param name="leadingPointOnly">Whether an empty integer part is left out instead of <c>zero</c> (a batting average style).</param>
    /// <returns>For example <c>three point one four</c>, <c>zero point five</c>.</returns>
    /// <exception cref="ArgumentException">A part holds another character, the fraction is empty or too long, or the integer part is too long.</exception>
    internal static string Decimal(ReadOnlySpan<char> integerDigits, ReadOnlySpan<char> fractionDigits, string separator = "point", bool leadingPointOnly = false)
    {
        if (fractionDigits.Length is 0 or > MaxFractionDigits)
        {
            throw new ArgumentException("A decimal has one to 32 fraction digits.", nameof(fractionDigits));
        }

        var words = new List<string>();
        if (!integerDigits.IsEmpty)
        {
            // A number with a leading zero (and more than one digit) is an identifier read digit by digit
            RequireDigits(integerDigits);
            words.Add(integerDigits.Length > 1 && integerDigits[0] == '0' ? Spelled(integerDigits) : Cardinal(integerDigits));
        }
        else if (!leadingPointOnly)
        {
            words.Add("zero");
        }

        words.Add(separator);
        words.Add(Spelled(fractionDigits));
        return string.Join(' ', words);
    }

    /// <summary>
    ///     Gets the batting-average reading of a leading-point number (Q19): <c>.300</c> is <c>point three hundred</c>.
    /// </summary>
    /// <param name="fractionDigits">The digits after the point, 1 to 15.</param>
    /// <returns>The words.</returns>
    /// <exception cref="ArgumentException"><paramref name="fractionDigits"/> is not one to 15 ASCII digits.</exception>
    internal static string BattingAverage(ReadOnlySpan<char> fractionDigits) => "point " + Cardinal(fractionDigits);

    /// <summary>
    ///     Gets the words of a fraction (I-33, Q10, R18): named when the denominator is on the list L-14 and the numerator
    ///     is below 20 (<c>three quarters</c>), otherwise <c>N over M</c> (<c>twenty two over seven</c>).
    /// </summary>
    /// <param name="numerator">The numerator, 0 or more.</param>
    /// <param name="denominator">The denominator, 1 or more.</param>
    /// <param name="data">The word lists (the named denominators).</param>
    /// <param name="mixed">Whether the fraction follows a whole number, where one half and one quarter are <c>a half</c> and <c>a quarter</c> instead of <c>one half</c>.</param>
    /// <returns>The words.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The numerator is negative or the denominator is below 1.</exception>
    internal static string Fraction(long numerator, long denominator, NormalizationData data, bool mixed = false)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfLessThan(denominator, 1);
        if (numerator is >= 1 and < 20 && denominator <= int.MaxValue && data.TryGetDenominator((int)denominator, out var name))
        {
            if (numerator == 1)
            {
                return mixed && denominator is 2 or 4 ? "a " + name.Singular : "one " + name.Singular;
            }

            return Cardinal(numerator) + " " + name.Plural;
        }

        return Cardinal(numerator) + " over " + Cardinal(denominator);
    }

    /// <summary>
    ///     Gets the words of a money amount (I-29, Q25): <c>five dollars and fifty cents</c>, <c>five pounds fifty</c>,
    ///     <c>five hundred yen</c>; exactly one is singular.
    /// </summary>
    /// <param name="currency">The currency and how its minor unit is spoken.</param>
    /// <param name="whole">The whole digits (no separators); empty means zero.</param>
    /// <param name="cents">The two minor-unit digits, or empty for none; <c>00</c> is the same as none.</param>
    /// <returns>The words.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="currency"/> is null.</exception>
    /// <exception cref="ArgumentException">A part holds another character or is too long.</exception>
    internal static string Currency(CurrencyInfo currency, ReadOnlySpan<char> whole, ReadOnlySpan<char> cents)
    {
        ArgumentNullException.ThrowIfNull(currency);
        var wholeText = whole.IsEmpty ? "0" : whole.ToString();
        var wholeIsZero = wholeText.AsSpan().TrimStart('0').IsEmpty;
        var major = wholeText.AsSpan().TrimStart('0').SequenceEqual("1") ? currency.MajorSingular : currency.MajorPlural;
        var hasCents = !cents.IsEmpty && !cents.TrimStart('0').IsEmpty;
        if (!hasCents || currency.Form is CurrencyForm.None or CurrencyForm.Old)
        {
            return Cardinal(wholeText) + " " + major;
        }

        // The minor unit: singular for exactly one, plural otherwise; the short form says "oh five" for a leading zero
        var minor = cents.TrimStart('0').SequenceEqual("1") ? currency.MinorSingular : currency.MinorPlural;
        var centsWords = currency.Form == CurrencyForm.Short && cents.Length > 1 && cents[0] == '0' ? Digits(cents, leadingZeroIsOh: true) : Cardinal(cents);
        if (wholeIsZero)
        {
            return centsWords + " " + minor;
        }

        return currency.Form == CurrencyForm.AndCents
            ? Cardinal(wholeText) + " " + major + " and " + centsWords + " " + minor
            : Cardinal(wholeText) + " " + major + " " + centsWords;
    }

    /// <summary>
    ///     Gets the name of a unit for an amount (I-11, I-31, Q21): singular for exactly one and before a noun, plural otherwise.
    /// </summary>
    /// <param name="unit">The unit.</param>
    /// <param name="amount">The amount as written (<c>1</c> is one, <c>1.0</c> and <c>5</c> are not).</param>
    /// <param name="attributive">Whether the unit modifies a noun (<c>a 10 km walk</c>), which keeps it singular.</param>
    /// <returns>The singular or plural name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="unit"/> is null.</exception>
    internal static string Unit(UnitInfo unit, ReadOnlySpan<char> amount, bool attributive = false)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return attributive || amount.TrimStart('0').SequenceEqual("1") ? unit.Singular : unit.Plural;
    }

    /// <summary>
    ///     Tells whether a word is a word of a spoken number (<c>five</c>, <c>twenty</c>, <c>hundred</c>, <c>million</c>, <c>point</c>).
    /// </summary>
    /// <param name="word">The word, in lower case.</param>
    /// <returns><see langword="true"/> for a digit, teen, tens, scale or <c>hundred</c> or <c>point</c> word.</returns>
    internal static bool IsNumberWord(string word) =>
        Array.IndexOf(Ones, word) >= 0 || Array.IndexOf(Tens, word) > 1 || Array.IndexOf(Scales, word) > 0 || word is "hundred" or "point";

    /// <summary>
    ///     Gets the letters of a token spelled by name (I-65, Q3, Q6): upper-case letters separated by single spaces, the
    ///     shape of a spelled span (A11).
    /// </summary>
    /// <param name="letters">ASCII letters, in any case.</param>
    /// <returns>For example <c>F B I</c> for <c>FBI</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="letters"/> is empty or holds anything but ASCII letters.</exception>
    internal static string Letters(ReadOnlySpan<char> letters)
    {
        if (letters.IsEmpty)
        {
            throw new ArgumentException("There are no letters to spell.", nameof(letters));
        }

        var spelled = new StringBuilder((letters.Length * 2) - 1);
        for (var i = 0; i < letters.Length; i++)
        {
            if (letters[i] is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z'))
            {
                throw new ArgumentException("Only ASCII letters are spelled.", nameof(letters));
            }

            if (i > 0)
            {
                spelled.Append(' ');
            }

            spelled.Append(char.ToUpperInvariant(letters[i]));
        }

        return spelled.ToString();
    }

    /// <summary>
    ///     Gets the spoken name of a separator inside a technical token (I-66, L-11): <c>dot</c>, <c>slash</c>, <c>dash</c>, <c>colon</c>.
    /// </summary>
    /// <param name="separator">The character.</param>
    /// <param name="dialect">The dialect that selects the name.</param>
    /// <param name="data">The word lists.</param>
    /// <returns>The name, or <see langword="null"/> when the character has none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    internal static string? Separator(char separator, SeparatorDialect dialect, NormalizationData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.TryGetSeparator(separator, dialect, out var spoken) ? spoken : null;
    }

    /// <summary>
    ///     Splits a replacement that mixes words with spelled letters (<c>Q and A</c> for <c>Q&amp;A</c>, <c>five P M</c> for <c>5pm</c>) into
    ///     the parts a backend must treat differently: each run of single capital letters becomes a spelled part over the letters of the
    ///     source, the words between them stay replacements of the source between the runs, because a letter name must never be read as a
    ///     word (the letter <c>A</c> is the article).
    /// </summary>
    /// <param name="source">The source text of the span, which has no white space.</param>
    /// <param name="spoken">The replacement.</param>
    /// <returns>The parts in order as (offset in the source, length, spoken, spelled), or <see langword="null"/> when the replacement has no such run or the runs do not align with letters of the source.</returns>
    internal static List<(int Start, int Length, string Spoken, bool Spelled)>? SplitLetterRuns(ReadOnlySpan<char> source, string spoken)
    {
        var words = spoken.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var parts = new List<(int Start, int Length, string Spoken, bool Spelled)>();
        var cursor = 0;
        var gap = new List<string>();
        var i = 0;
        while (i < words.Length)
        {
            if (!IsLetterWord(words[i]))
            {
                gap.Add(words[i++]);
                continue;
            }

            var end = i;
            while (end + 1 < words.Length && IsLetterWord(words[end + 1]))
            {
                end++;
            }

            var run = end - i + 1;
            var at = FindLetters(source, cursor, words, i, run);
            if (at < 0 || (gap.Count > 0) != (at > cursor))
            {
                return null;
            }

            if (gap.Count > 0)
            {
                parts.Add((cursor, at - cursor, string.Join(' ', gap), false));
                gap.Clear();
            }

            parts.Add((at, run, string.Join(' ', words, i, run), true));
            cursor = at + run;
            i = end + 1;
        }

        if (parts.Count == 0 || (parts.Count == 1 && gap.Count == 0) || (gap.Count > 0) != (cursor < source.Length))
        {
            return null;
        }

        if (gap.Count > 0)
        {
            parts.Add((cursor, source.Length - cursor, string.Join(' ', gap), false));
        }

        return parts;
    }

    /// <summary>Tells whether a word is one capital ASCII letter.</summary>
    private static bool IsLetterWord(string word) => word.Length == 1 && char.IsAsciiLetterUpper(word[0]);

    /// <summary>Finds the first place at or after a cursor where the source has the letters of a run of letter words, one after another.</summary>
    private static int FindLetters(ReadOnlySpan<char> source, int cursor, string[] words, int first, int count)
    {
        for (var at = cursor; at + count <= source.Length; at++)
        {
            var match = true;
            for (var k = 0; k < count && match; k++)
            {
                match = char.ToUpperInvariant(source[at + k]) == words[first + k][0];
            }

            if (match)
            {
                return at;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Gives spoken words their sentence-initial capital (I-67): the first letter in upper case, everything else unchanged.
    /// </summary>
    /// <param name="spoken">The spoken words; may start with a padding space; may be empty.</param>
    /// <returns>The words with the first letter capitalized; the same instance when there is nothing to change.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spoken"/> is null.</exception>
    internal static string CapitalizeFirst(string spoken)
    {
        ArgumentNullException.ThrowIfNull(spoken);
        var index = 0;
        while (index < spoken.Length && !char.IsLetter(spoken[index]))
        {
            index++;
        }

        if (index == spoken.Length || char.IsUpper(spoken[index]))
        {
            return spoken;
        }

        return string.Concat(spoken.AsSpan(0, index), char.ToUpperInvariant(spoken[index]).ToString(), spoken.AsSpan(index + 1));
    }

    /// <summary>
    ///     Counts the syllables of spoken number words (L-22): each digit word has one except <c>zero</c> and <c>seven</c>
    ///     (two); <c>eleven</c> has three, <c>twelve</c> one and the other teens two; every tens word has two; <c>hundred</c>
    ///     and <c>thousand</c> have two each; a number is the sum of its words.
    /// </summary>
    /// <param name="words">The spoken words separated by spaces.</param>
    /// <returns>The number of syllables.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="words"/> is null.</exception>
    internal static int Syllables(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var total = 0;
        foreach (var word in words.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            total += word switch
            {
                "zero" or "seven" or "hundred" or "thousand" or "million" or "billion" or "trillion" => 2,
                "eleven" => 3,
                "thirteen" or "fourteen" or "fifteen" or "sixteen" or "seventeen" or "eighteen" or "nineteen" => 2,
                "twenty" or "thirty" or "forty" or "fifty" or "sixty" or "seventy" or "eighty" or "ninety" => 2,
                _ => 1,
            };
        }

        return total;
    }

    /// <summary>
    ///     Gets the words of two digits as one pair: <c>05</c> is <c>oh five</c>, <c>00</c> is <c>zero zero</c>, any other pair its cardinal.
    /// </summary>
    /// <param name="two">Exactly two ASCII digits.</param>
    /// <returns>The words.</returns>
    private static string Pair(ReadOnlySpan<char> two)
    {
        if (two[0] != '0')
        {
            return Cardinal(two);
        }

        return two[1] == '0' ? "zero zero" : "oh " + Ones[two[1] - '0'];
    }

    /// <summary>
    ///     Gets the year words of exactly four digits: two numbers (<c>2639</c> is <c>twenty six thirty nine</c>, <c>1900</c>
    ///     is <c>nineteen hundred</c>, <c>1001</c> is <c>ten oh one</c>); a value below 1000, a whole thousand and a thousand
    ///     plus one to nine from 2000 up (<c>two thousand five</c>) are their cardinal.
    /// </summary>
    /// <param name="digits">Exactly four ASCII digits.</param>
    /// <returns>The words.</returns>
    private static string FourDigitYear(ReadOnlySpan<char> digits)
    {
        var value = ParseSmall(digits);
        if (value < 1000 || value % 1000 == 0 || (value >= 2000 && value % 1000 < 10))
        {
            return Cardinal(digits);
        }

        var high = UnderThousand(value / 100);
        return (value % 100) switch
        {
            0 => high + " hundred",
            < 10 => high + " oh " + Ones[value % 100],
            _ => high + " " + UnderThousand(value % 100),
        };
    }

    /// <summary>
    ///     Gets the cardinal words of a small number.
    /// </summary>
    /// <param name="value">The value, 0 to 999.</param>
    /// <returns>The words; <c>zero</c> for 0.</returns>
    private static string UnderThousand(int value)
    {
        if (value >= 100)
        {
            return Ones[value / 100] + " hundred" + (value % 100 == 0 ? string.Empty : " " + UnderThousand(value % 100));
        }

        if (value < 20)
        {
            return Ones[value];
        }

        return value % 10 == 0 ? Tens[value / 10] : Tens[value / 10] + " " + Ones[value % 10];
    }

    /// <summary>
    ///     Converts the last word of a cardinal to its ordinal form.
    /// </summary>
    /// <param name="cardinalWord">The cardinal word (<c>one</c>, <c>twenty</c>, <c>hundred</c>, ...).</param>
    /// <returns>The ordinal word (<c>first</c>, <c>twentieth</c>, <c>hundredth</c>, ...).</returns>
    private static string OrdinalWord(string cardinalWord) => cardinalWord switch
    {
        "one" => "first",
        "two" => "second",
        "three" => "third",
        "five" => "fifth",
        "eight" => "eighth",
        "nine" => "ninth",
        "twelve" => "twelfth",
        _ => cardinalWord[^1] == 'y' ? string.Concat(cardinalWord.AsSpan(0, cardinalWord.Length - 1), "ieth") : cardinalWord + "th",
    };

    /// <summary>
    ///     Parses up to four ASCII digits that were already validated.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns>The value.</returns>
    internal static int ParseSmall(ReadOnlySpan<char> digits) => int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);

    /// <summary>
    ///     Gets the words of the digits one at a time, every zero as <c>zero</c>.
    /// </summary>
    /// <param name="digits">The digits, 1 to 64.</param>
    /// <returns>For example <c>zero zero seven</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> is empty, holds another character or is longer than 64.</exception>
    private static string Spelled(ReadOnlySpan<char> digits)
    {
        RequireSpellable(digits);
        return string.Join(' ', digits.ToString().Select(c => Ones[c - '0']));
    }

    /// <summary>
    ///     Checks that digits may be read one at a time: ASCII digits only, at most 64.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <exception cref="ArgumentException">The span is empty, holds another character or is longer than 64.</exception>
    private static void RequireSpellable(ReadOnlySpan<char> digits)
    {
        RequireDigits(digits);
        if (digits.Length > MaxSpelledDigits)
        {
            throw new ArgumentException("At most 64 digits are read digit by digit.", nameof(digits));
        }
    }

    /// <summary>
    ///     Checks that a span is non-empty and made of ASCII digits only.
    /// </summary>
    /// <param name="digits">The span.</param>
    /// <exception cref="ArgumentException">The span is empty or holds another character.</exception>
    private static void RequireDigits(ReadOnlySpan<char> digits)
    {
        if (digits.IsEmpty)
        {
            throw new ArgumentException("The digits must not be empty.", nameof(digits));
        }

        foreach (var character in digits)
        {
            if (character is < '0' or > '9')
            {
                throw new ArgumentException("Only the ASCII digits 0 to 9 are read.", nameof(digits));
            }
        }
    }
}
