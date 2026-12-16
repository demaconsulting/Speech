using System.Globalization;
using static DemaConsulting.Speech.Text.En.NormalizationSubsystem.NumericFacts;
using static DemaConsulting.Speech.Text.En.NormalizationSubsystem.Reading;
using static DemaConsulting.Speech.Text.En.NormalizationSubsystem.WordFacts;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The decision table of the normalizer (stage 4 of the pipeline): for each piece, the one group of rules that applies to its
///     shape, and in that group the first rule whose cue test matches. This file holds only the ordered rule blocks, one method per
///     group T-00 to T-18 of <c>data/normalization-examples/IDEAS.md</c>, mirroring that catalog one to one.
/// </summary>
/// <remarks>
///     <para>
///     <b>Reading the file.</b> Each group is a method of ordered rule blocks. A rule is a comment with the id and title of the catalog
///     (<c>// T-05.6 &lt;title&gt;</c>) and an <c>if</c> on a named test that returns a <see cref="Reading"/> carrying the idea that
///     produces the words (<c>I-37</c>) and the rule (<c>T-05.6</c>). <b>The first block whose test matches wins</b>, so the order of
///     the blocks is the precedence, and <b>the last block is the group's default</b> (<c>T-05.default</c>), which always applies.
///     There is no rule engine, table of delegates or DSL: the table is plain ordered <c>if</c> statements.
///     </para>
///     <para>
///     <b>Where the rest lives.</b> A rule tests only cues the text itself contains, never how common a reading is. The tests have
///     names in <see cref="NumericFacts"/> (the numeric groups) and <see cref="WordFacts"/> (the word groups); the words of a reading
///     are built by <see cref="NumericReadings"/>, <see cref="TechnicalReadings"/>, <see cref="WordReadings"/> and
///     <see cref="DialectReadings"/> or by a verbalizer of <see cref="Verbalizers"/>. A group that is long keeps its later rules in a
///     private continuation method named in its summary (<c>DashedPair</c> for T-04.6 to T-04.9), so the method of a group stays
///     inside the cognitive-complexity limit; the continuation is called from the rule that hands over and decides the same group.
///     </para>
///     <para>
///     <b>Routing.</b> <see cref="GroupOf"/> maps the shape of a piece (and, for a glued prefix, the prefix) to its group; group T-02
///     is entered from T-01 and group T-00 from T-03, T-04 and T-05, as the catalog says. Stateless and thread-safe.
///     </para>
/// </remarks>
internal static class DecisionTable
{
    /// <summary>
    ///     Decides how the pieces from <paramref name="index"/> on are spoken.
    /// </summary>
    /// <param name="cue">The context of the pass. Must not be null.</param>
    /// <param name="index">The index of the piece to decide, 0 to <see cref="CueContext.Count"/> - 1.</param>
    /// <returns>The reading, covering at least this piece; a reading with no spans leaves the text as written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cue"/> is null.</exception>
    internal static Reading Decide(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);

        // A phone number written as several pieces, a number with a suffix glued to it, a currency code beside its amount, a number restated in brackets or digit groups no other rule knows
        // is read as a whole before the group of its piece decides
        if (TryPhoneNumber(cue, index, out var whole) || DialectReadings.TryDayTag(cue, index, out whole) || DialectReadings.TryTableMark(cue, index, out whole) || DialectReadings.TryMention(cue, index, out whole) || DialectReadings.TryTickerTag(cue, index, out whole)
            || TryModelSuffix(cue, index, out whole) || TryExportControlCode(cue, index, out whole) || TryDecadePair(cue, index, out whole) || TryGlob(cue, index, out whole) || TryGluedNumber(cue, index, out whole) || NumericReadings.TryCurrencyCode(cue, index, out whole)
            || NumericReadings.TryRestated(cue, index, out whole) || NumericReadings.TryGroups(cue, index, out whole))
        {
            return whole;
        }

        var reading = GroupOf(cue, index) switch
        {
            1 => BareDigits(cue, index),
            3 => Dotted(cue, index),
            4 => Dashed(cue, index),
            5 => Slash(cue, index),
            6 => Colon(cue, index),
            7 => TimesAndExponents(cue, index),
            8 => LetterAfterNumber(cue, index),
            9 => Roman(cue, index),
            10 => AbbreviationOrWord(cue, index),
            11 => Hyphens(cue, index),
            12 => MarksAndSymbols(cue, index),
            13 => MonthWord(cue, index),
            14 => Dialect(cue, index),
            15 => CurrencyPercentMeasure(cue, index),
            16 => ApostropheS(cue, index),
            17 => LetterDigit(cue, index),
            18 => CamelCase(cue, index),
            _ => Default(cue, index, "T-10.default"),
        };

        // A number reading takes in the percent sign, currency or unit after it, a time reading the meridiem after it
        return NumericReadings.CompleteQuantity(cue, index, reading);
    }

    /// <summary>
    ///     Routes a piece to the group of the decision table that applies to its shape.
    /// </summary>
    /// <param name="cue">The context of the pass. Must not be null.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns>
    ///     The group number 1 or 3 to 18 (group T-02 is entered from T-01, T-00 from T-03 to T-05), or -1 for a piece no group
    ///     claims (plain punctuation), which is left as written.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="cue"/> is null.</exception>
    internal static int GroupOf(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var piece = cue[index];

        // The shapes of groups T-07, T-13 and T-15 that the piece shape and the glued prefix alone do not tell
        var special = SpecialGroupOf(cue, index);
        if (special > 0)
        {
            return special;
        }

        // A glued currency sign belongs to T-15; a glued hash or approximation sign to the symbol table of T-12
        if (piece.PrefixLength > 0)
        {
            var prefix = cue.Text[piece.Start];
            if (prefix is '$' or '\u00A3' or '\u20AC' or '\u00A5' or '\u20B9')
            {
                return 15;
            }

            if (prefix is '#' or '~' or '\u2248' or '\u00B1' or '<' or '>' or '\u2265' or '\u2264')
            {
                return 12;
            }
        }

        return piece.Shape switch
        {
            PieceShape.Digits => piece.PrefixLength == 0 && piece.Length >= 3 ? 1 : 15,
            PieceShape.Number or PieceShape.NumericMixed or PieceShape.Ordinal or PieceShape.Percent => 15,
            PieceShape.Dotted => 3,
            PieceShape.Dashed => 4,
            PieceShape.Slash => 5,
            PieceShape.Colon => 6,
            PieceShape.Times or PieceShape.Power or PieceShape.Scientific => 7,
            PieceShape.DigitsLetters => 8,
            PieceShape.Roman => 9,
            PieceShape.Word => IsMonthBesideDay(cue, index) ? 13 : 10,
            PieceShape.Capitals or PieceShape.DottedLetters or PieceShape.Compound => 10,
            PieceShape.Hyphenated => 11,
            PieceShape.Symbol => cue.SpanOf(index).IndexOfAnyExcept('-', '\u2013') < 0 ? 11 : 12,
            PieceShape.Emoticon or PieceShape.Hash => 12,
            PieceShape.Punct => (cue.SpanOf(index)[0] is '(' or '[' or ']') ? 12 : -1,
            PieceShape.ApostropheS => 16,
            PieceShape.LetterDigit => 17,
            PieceShape.Camel => 18,
            PieceShape.Hex or PieceShape.Url or PieceShape.Email or PieceShape.Domain or PieceShape.Path
                or PieceShape.Flag or PieceShape.Tag or PieceShape.Entity or PieceShape.Mixed => 14,
            _ => -1,
        };
    }

    /// <summary>
    ///     Pre-routing rule T-04.3 and T-08.4 for a phone number written as several pieces (<c>+1 234 567 8901</c>, <c>(234) 567 8901</c>, <c>(234)-567-8901</c>), which starts at a digit piece of any group, at a mixed piece or at the opening bracket before it.
    /// </summary>
    private static bool TryPhoneNumber(CueContext cue, int index, out Reading reading)
    {
        var shape = cue[index].Shape;
        var opening = shape == PieceShape.Punct && cue.Word(index) == "(";
        reading = default;
        if ((shape == PieceShape.Digits || opening) && TechnicalReadings.TryPhone(cue, index, out reading))
        {
            return true;
        }

        return (shape == PieceShape.Mixed || opening) && TechnicalReadings.TryBracketedPhone(cue, index, out reading);
    }

    /// <summary>
    ///     Pre-routing rule T-04.10 for a leading-dash number in a list of model designations (<c>A319-115, -132, and -133</c>, <c>-251N</c>): the model suffix says "dash" and reads its digits as a designation, never "minus" or a unit.
    /// </summary>
    private static bool TryModelSuffix(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var piece = cue[index];
        if (piece.PrefixLength != 1 || piece.Shape is not (PieceShape.Digits or PieceShape.DigitsLetters) || cue.Text[piece.Start] != '-')
        {
            return false;
        }

        var body = cue.SpanOf(index)[1..];
        var digits = 0;
        while (digits < body.Length && char.IsAsciiDigit(body[digits]))
        {
            digits++;
        }

        var letters = body[digits..].ToString();
        if (digits != 3 || letters.Length > 3 || letters.Any(c => !char.IsAsciiLetterUpper(c)) || !IsAfterModelDesignation(cue, index))
        {
            return false;
        }

        var words = "dash " + TechnicalReadings.DesignationDigits(body[..digits]).Words + (letters.Length > 0 ? " " + string.Join(' ', letters.ToCharArray()) : string.Empty);
        reading = Say("I-22", "T-04.10", NormalizationKind.Number, piece.Start, piece.Length, words);
        return true;
    }

    /// <summary>
    ///     Tells whether a piece continues a list of model designations: only commas, <c>and</c>, <c>or</c> and other leading-dash suffixes lie between it and a designation such as <c>A319-115</c> or <c>737-800</c>.
    /// </summary>
    private static bool IsAfterModelDesignation(CueContext cue, int index)
    {
        for (var j = index - 1; j >= 0 && j >= index - 14; j--)
        {
            var word = cue.Word(j);
            if (word is "," || word.Equals("and", StringComparison.OrdinalIgnoreCase) || word.Equals("or", StringComparison.OrdinalIgnoreCase) || (word.Length > 1 && word[0] == '-' && char.IsAsciiDigit(word[1])))
            {
                continue;
            }

            return IsModelDesignation(word);
        }

        return false;
    }

    /// <summary>Tells whether a word is a model designation: optional letters, three or four digits, a hyphen, three digits and optional capitals (<c>A320-214</c>, <c>777-200ER</c>).</summary>
    private static bool IsModelDesignation(string word)
    {
        var i = 0;
        while (i < word.Length && i < 3 && char.IsAsciiLetter(word[i]))
        {
            i++;
        }

        var head = i;
        while (i < word.Length && char.IsAsciiDigit(word[i]))
        {
            i++;
        }

        if (i - head is < 3 or > 4 || i >= word.Length || word[i] != '-')
        {
            return false;
        }

        var tail = ++i;
        while (i < word.Length && char.IsAsciiDigit(word[i]))
        {
            i++;
        }

        return i - tail == 3 && word.Length - i <= 3 && word[i..].All(char.IsAsciiLetterUpper);
    }

    /// <summary>
    ///     Pre-routing rule T-14.3 for a file glob (<c>*.rs</c>, <c>'*.toml'</c>, <c>"!*.log"</c>): the star is spoken, never dropped as an emphasis mark, then the dot and the extension in the code dialect.
    /// </summary>
    private static bool TryGlob(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var piece = cue[index];
        var text = cue.Word(index);
        var star = text.IndexOf("*.", StringComparison.Ordinal);
        if (star < 0 || text.IndexOf('*', star + 1) >= 0 || text[..star].Any(c => c is not ('\'' or '"' or '`' or '(' or '!' or '[' or '\u2018' or '\u201C')))
        {
            return false;
        }

        var end = star + 2;
        while (end < text.Length && char.IsAsciiLetterOrDigit(text[end]))
        {
            end++;
        }

        if (end == star + 2 || end - star - 2 > 8 || text[end..].Any(c => c is not ('\'' or '"' or '`' or ')' or ']' or ',' or ';' or '.' or '\u2019' or '\u201D')))
        {
            return false;
        }

        reading = Say("I-17", "T-14.3", NormalizationKind.Symbol, piece.Start + star, end - star, DialectReadings.CodeWords(cue.Data, text[star..end], SeparatorDialect.Code));
        return true;
    }

    /// <summary>
    ///     Pre-routing rule T-08.6 for two decades joined by a slash (<c>20s/30s</c>, <c>1920s/30s</c>): each decade is read alone and "slash" joins them.
    /// </summary>
    private static bool TryDecadePair(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var piece = cue[index];
        var text = cue.Word(index);
        var slash = text.IndexOf('/', StringComparison.Ordinal);
        if (piece.PrefixLength != 0 || slash < 3 || text.Length - slash - 1 < 3 || text.IndexOf('/', slash + 1) >= 0)
        {
            return false;
        }

        var parts = new[] { text[..slash], text[(slash + 1)..] };
        var spoken = new string[2];
        for (var k = 0; k < 2; k++)
        {
            var part = parts[k];
            var digits = part.Length > 1 && part[^1] == 's' ? part[..^1] : string.Empty;
            if (!IsDecadeDigits(digits))
            {
                return false;
            }

            spoken[k] = Verbalizers.Decade(digits);
        }

        reading = Say("I-55", "T-08.6", NormalizationKind.Number, piece.Start, piece.Length, spoken[0] + " slash " + spoken[1]);
        return true;
    }

    /// <summary>Tells whether digits name a decade: two digits ending in zero with no leading zero (<c>20</c>), or four digits ending in zero that start 1 or 2 (<c>1920</c>).</summary>
    private static bool IsDecadeDigits(string digits)
    {
        if (digits.Length is not (2 or 4) || digits[^1] != '0' || !digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        return digits.Length == 2 ? digits[0] != '0' : digits[0] is '1' or '2' && digits[..2] != "00";
    }

    /// <summary>
    ///     Pre-routing rule T-17.2 for an export control classification number written like scientific notation (<c>3E005</c>, <c>6E001</c>): after the head word of such a list, or another such code, the letter is a letter and the digits are spelled.
    /// </summary>
    private static bool TryExportControlCode(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var piece = cue[index];
        var text = cue.SpanOf(index);
        if (piece.Shape != PieceShape.Scientific || piece.PrefixLength != 0 || text.Length != 5 || !char.IsAsciiDigit(text[0]) || text[1] != 'E' || text[2..].ToString().Any(c => !char.IsAsciiDigit(c)))
        {
            return false;
        }

        var context = false;
        for (var j = index - 1; j >= 0 && j >= index - 20 && !context && !cue.StartsSentence(j + 1); j--)
        {
            var word = cue.Word(j);
            context = IsExportControlHead(word) || IsExportControlCode(word);
        }

        if (!context)
        {
            return false;
        }

        reading = Say("I-23", "T-17.2", NormalizationKind.Initialism, piece.Start, piece.Length, TechnicalReadings.SpellDigits(text[..1]) + " E " + TechnicalReadings.SpellDigits(text[2..]));
        return true;
    }

    /// <summary>Tells whether a word is the head word of an export control list (the acronym of the classification number, with an optional plural).</summary>
    private static bool IsExportControlHead(string word) =>
        word.Length >= 4 && word.StartsWith("ECC", StringComparison.OrdinalIgnoreCase) && word[3] is 'N' or 'n';

    /// <summary>Tells whether a word starts with an export control code: a digit, a letter A to E and three digits (<c>3A004</c>, <c>6A004.a.5</c>).</summary>
    private static bool IsExportControlCode(string word) =>
        word.Length >= 5 && char.IsAsciiDigit(word[0]) && word[1] is >= 'A' and <= 'E' && word[2..5].All(char.IsAsciiDigit);

    /// <summary>
    ///     Pre-routing rules T-07.7, T-15.4, T-17.default and T-08.8 for a number with a suffix glued to it that the group of its piece does not know: a power (<c>x²</c>, <c>10^-3</c>), per mille, degree, minute and second marks, a foot and inch height, counted units (<c>1h30m</c>),
    ///     a range or a times sign with no number shape (<c>5–.5</c>, <c>1.2×10^6</c>), underscore groups, an ordinal range, an inch or foot mark, old money (<c>7s. 6d.</c>), an abbreviated year (<c>'77</c>), a range with a unit (<c>10-20kg</c>, <c>5kg-10kg</c>),
    ///     a fraction with a plural suffix (<c>3/4s</c>), a sign and a unit (<c>~14,000km</c>) or a vanity number (<c>800-FLOWERS</c>).
    /// </summary>
    private static bool TryGluedNumber(CueContext cue, int index, out Reading reading)
    {
        var piece = cue[index];
        reading = default;
        if (piece.Shape is not (PieceShape.Mixed or PieceShape.DigitsLetters or PieceShape.LetterDigit))
        {
            return false;
        }

        var text = cue.Word(index);
        if (piece.Shape is PieceShape.Mixed or PieceShape.DigitsLetters && NumericReadings.PowerGlyph(text) is { } power)
        {
            reading = Say("I-44", "T-07.7", NormalizationKind.Number, piece.Start, piece.Length, power);
        }
        else if (piece.Shape == PieceShape.Mixed && NumericReadings.PerMille(text) is { } mille)
        {
            reading = Say("I-30", "T-15.4", NormalizationKind.Number, piece.Start, piece.Length, mille);
        }
        else if (piece.Shape == PieceShape.LetterDigit && NumericReadings.AbbreviatedYear(text) is { } abbreviated)
        {
            reading = Say("I-28", "T-17.default", NormalizationKind.DateTime, piece.Start, piece.Length, abbreviated);
        }
        else if (piece.Shape == PieceShape.Mixed)
        {
            return NumericReadings.TryMixed(cue, index, out reading) || TechnicalReadings.TryVanity(cue, index, out reading);
        }
        else if (piece.Shape == PieceShape.DigitsLetters && piece.PrefixLength == 0)
        {
            return NumericReadings.TryOrdinalRange(cue, index, out reading) || NumericReadings.TryOldMoney(cue, index, out reading) || NumericReadings.TryRangeUnit(cue, index, out reading) || NumericReadings.TryFractionSuffix(cue, index, out reading);
        }
        else if (piece.Shape == PieceShape.DigitsLetters)
        {
            return NumericReadings.TryPrefixedUnit(cue, index, out reading);
        }

        return reading.Changes;
    }

    /// <summary>
    ///     T-00 Numeric date test (R3): decides whether three digit groups joined by one separator are a date and in which order,
    ///     for T-03.6, T-04.1 and T-05.2, so dotted, slashed and dashed dates follow one rule.
    /// </summary>
    /// <remarks>
    ///     A dotted group whose first number has four digits (<c>2026.12.07</c>) never reaches this test (it is a version by
    ///     T-03.6); called with one, or with a piece that has a prefix (a leading minus) or is not three groups, the test says
    ///     "not a date" (rule T-00.4, a reading that changes nothing) so the caller reads the numbers as written. The primary
    ///     order is day first for <c>.</c> and the culture's order (<see cref="CueContext.DateOrder"/>, month first by default)
    ///     for <c>/</c> and <c>-</c> (Q32).
    /// </remarks>
    /// <param name="cue">The context of the pass. Must not be null.</param>
    /// <param name="index">The index of the piece, a <see cref="PieceShape.Dotted"/>, <see cref="PieceShape.Dashed"/> or <see cref="PieceShape.Slash"/> piece.</param>
    /// <returns>
    ///     A date (idea <c>I-25</c>, rules T-00.1 to T-00.3), the numbers with their separators spoken (T-00.5, idea <c>I-66</c>)
    ///     or, for T-00.4, a reading that changes nothing.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="cue"/> is null.</exception>
    internal static Reading NumericDate(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var piece = cue[index];

        // T-00.4 A leading minus before the groups, a dotted year-first shape (a version), a 4-digit year that starts with 0 (0999) unless the groups are slashed
        // (a version or identifier otherwise; slashed, a date whose year is read digit by digit) or a shape that is not three groups is no date: the numbers are read as written
        if (piece.PrefixLength > 0 || !TrySplitGroups(cue.SpanOf(index), out var first, out var second, out var third, out var separator))
        {
            return Leave("I-25", "T-00.4");
        }

        var yearGroup = first.Length == 4 ? first : third;
        if ((yearGroup.Length == 4 && yearGroup[0] == '0' && separator != '/') || (first.Length == 4 && separator == '.'))
        {
            return Leave("I-25", "T-00.4");
        }

        // T-00.1 A year-first shape yyyy-mm-dd or yyyy/mm/dd with month 1 to 12 and day 1 to 31 is a date, month day year
        if (first.Length == 4)
        {
            return TryOrder(second, third, dayFirst: false, out var month, out var day)
                ? NumericReadings.Date(cue, piece, "T-00.1", month, day, first, dayFirst: false)
                : NumericReadings.Literal(cue, piece, "T-00.5", first, second, third, separator);
        }

        // T-00.2 Three groups with the year last (4 digits, or 2 digits when every group is zero-padded or the separator is a
        // slash): the primary order first, even for a day that does not exist (2/30/2026)
        var yearLast = third.Length == 4 || (third.Length == 2 && NumericFacts.IsShortYearDate(first, second, separator));
        if (yearLast)
        {
            var primaryDayFirst = separator == '.' || cue.DateOrder == DateFieldOrder.DayFirst;
            if (TryOrder(first, second, primaryDayFirst, out var month, out var day))
            {
                // Counted ambiguous: a slashed or dashed date that is valid in both orders with different numbers is read in the order of the culture (R3, Q32); a dotted date is always day first
                var both = separator != '.' && TryOrder(first, second, !primaryDayFirst, out var otherMonth, out var otherDay) && (otherMonth != month || otherDay != day);
                return NumericReadings.Date(cue, piece, "T-00.2", month, day, third, primaryDayFirst) with { Ambiguous = both };
            }

            // T-00.3 Otherwise the other order, if it is valid (12.25.2024, 25/12/2024)
            if (TryOrder(first, second, !primaryDayFirst, out month, out day))
            {
                return NumericReadings.Date(cue, piece, "T-00.3", month, day, third, !primaryDayFirst);
            }
        }

        // T-00.5 Default: no valid order (13/13/2024, 2024-13-01) reads the numbers with the separator spoken
        return NumericReadings.Literal(cue, piece, "T-00.5", first, second, third, separator);
    }

    /// <summary>
    ///     T-01 Bare digit group of 3 or more digits: identifier (T-02), "N hundred", military time, year, value or digits (I-09, I-10, I-26, I-59 to I-62).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Digits"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading BareDigits(CueContext cue, int index)
    {
        var piece = cue[index];
        var digits = cue.SpanOf(index);
        var counted = IsCountedAfter(cue, index);
        var round = IsRoundHundred(digits);

        // T-04.1 (compact form) Eight digits yyyymmdd right after a date cue are a date (R4); without one they are read by the rules below
        if (IsCompactDate(cue, index, digits, out var month, out var day))
        {
            return NumericReadings.Date(cue, piece, "T-04.1", month, day, digits[..4], dayFirst: false);
        }

        // T-01.8 Three to six digits after ending in, ends in or last four: the ending of a card or account number, digit by digit (R71)
        if (IsEndingDigits(cue, index, digits))
        {
            return Spoken(piece, "I-60", "T-01.8", TechnicalReadings.SpellDigits(digits));
        }

        // T-01.7 Three to six digits after PR, issue or pull request: an issue or pull request number, read in pairs like #3617 (R64)
        if (IsIssueReference(cue, index, digits))
        {
            return Spoken(piece, "I-60", "T-01.7", TechnicalReadings.PairedDigits(digits));
        }

        // T-01.1 An identifier cue (a head word, a call cue, a street, a letter code, an aircraft model after "the"): the identifier reading of T-02, unless a counted noun follows a head word
        if (IsIdentifierCue(cue, index))
        {
            return TechnicalReadings.IdentifierReading(cue, index);
        }

        // T-01.2 A round hundred from 1100 to 9900 before a counted noun or a unit: "N hundred" (I-61)
        if (round && counted)
        {
            return Spoken(piece, "I-61", "T-01.2", Verbalizers.Grouped(digits));
        }

        // T-01.3 A time cue and four digits that make a valid hour and minute: military time (I-26); a cue before needs a round hour
        // with a leading zero (the labels read "at 2024" as a number)
        if (IsMilitaryTimeCue(cue, index, digits))
        {
            return Say("I-26", "T-01.3", NormalizationKind.DateTime, piece.Start, piece.Length, NumericReadings.MilitaryTime(digits));
        }

        // T-01.3 (compact clock) Three or four digits right before a meridiem are an hour and minutes with no colon (500 PM, 1050 AM): the hour, and the minutes unless they are 00 (I-26)
        if (IsCompactClock(cue, index, digits))
        {
            return Say("I-26", "T-01.3", NormalizationKind.DateTime, piece.Start, piece.Length, NumericReadings.CompactClock(digits));
        }

        // T-01.4 A year cue: a year (I-62); a counted noun, unit or magnitude word right after cancels it
        if (IsYearCue(cue, index, digits, counted))
        {
            return Spoken(piece, "I-62", "T-01.4", Verbalizers.Year(digits));
        }

        // T-01.5 A quantity word before, or a counted noun, unit, percent or magnitude word after: a number (I-59)
        if (counted || cue.PreviousIs(CueGroup.Quantity, index))
        {
            return Spoken(piece, "I-59", "T-01.5", NumericReadings.Value(digits));
        }

        // T-01.6 No other cue: a round hundred from 1100 to 9900 is "N hundred" (I-61, R32); any other number of up to 15 digits with no
        // leading zero is a cardinal (I-59, R16). Deviation: IDEAS writes 3 to 5 digits, the labels read 6 to 15 digits as a cardinal too
        if (round)
        {
            return Spoken(piece, "I-61", "T-01.6", Verbalizers.Grouped(digits));
        }

        if (digits.Length <= Verbalizers.MaxCardinalDigits && digits[0] != '0')
        {
            // Counted ambiguous: a number a year cue would read as a year (1999) that no cue reads as one; the cardinal is the default (R16)
            var plausibleYear = digits is ['1', _, _, _] or ['2', '0', _, _] && Verbalizers.Year(digits) != Verbalizers.Cardinal(digits);
            return Spoken(piece, "I-59", "T-01.6", Verbalizers.Cardinal(digits)) with { Ambiguous = plausibleYear };
        }

        // T-01.default Digit by digit: a leading zero or more than 15 digits (I-60); a number of more than 15 digits is counted as a numeric fallback
        return Spoken(piece, "I-60", "T-01.default", TechnicalReadings.SpellDigits(digits)) with { Fallback = digits.Length > Verbalizers.MaxCardinalDigits };
    }

    /// <summary>
    ///     T-03 Dotted digit groups (<c>.</c>): version, section number, identifier, phone, time, date, IP address, decimal (I-19 to I-21, I-25, I-26, I-39, I-43, I-64).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Dotted"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading Dotted(CueContext cue, int index)
    {
        var piece = cue[index];
        if (!NumericPiece.TryRead(cue, index, signOnly: false, out var numeric))
        {
            return Default(cue, index, "T-03.default");
        }

        var prefix = numeric.Prefix;
        var groups = numeric.Body.Split('.');
        var sign = numeric.Sign;
        var versionPrefix = prefix is 'v' or 'V';

        // T-03.1 A version cue before (a leading v, a version word, a product name on L-18): a version, even if the shape is a date or an address (I-19)
        if (HasVersionCue(cue, index, prefix))
        {
            return Spoken(piece, "I-19", "T-03.1", (versionPrefix ? "version " : string.Empty) + TechnicalReadings.Version(groups, " point "));
        }

        // T-03.2 Sec., Section, a section sign or a citation (a letter code before two groups): a section number read with "point" (I-39)
        if (IsSectionNumber(cue, index, groups))
        {
            return Spoken(piece, "I-39", "T-03.2", sign + TechnicalReadings.Version(groups, " point "));
        }

        // T-03.3 A # before: an identifier with "dot" between the groups (I-22)
        if (IsHashBefore(cue, index))
        {
            return Spoken(piece, "I-22", "T-03.3", sign + TechnicalReadings.Version(groups, " dot "));
        }

        // T-03.4 A phone shape (T-04.3), two groups only after a call cue: a phone number (I-21)
        if (IsPhoneNumberShape(cue, index, groups, prefix))
        {
            return Spoken(piece, "I-21", "T-03.4", TechnicalReadings.Phone(groups, prefix == '+', cue.Data));
        }

        // T-03.5 h.mm before a meridiem, or after at: a clock time (I-26)
        if (IsClockTime(cue, index, groups, prefix))
        {
            return Say("I-26", "T-03.5", NormalizationKind.DateTime, piece.Start, piece.Length, NumericReadings.ClockTime(groups[0], groups[1]));
        }

        // T-03.6 Three groups: a date by the test T-00 (day first, then month first; no valid order says "dot"), a number with thousands
        // separators before a counted noun (the form of T-03.8), any other a version, a year-first shape included (I-19)
        if (groups.Length == 3)
        {
            return DottedTriple(cue, index, groups, sign);
        }

        // T-03.7 Four groups: an IP address with "dot"; an octet above 255 is read the same way (I-20)
        if (groups.Length == 4)
        {
            return Spoken(piece, "I-20", "T-03.7", sign + TechnicalReadings.IpAddress(groups));
        }

        // T-03.8 A euro sign before and groups of exactly three digits after the first: a number with thousands separators (I-43)
        if (IsEuroThousands(cue, index, groups))
        {
            return Spoken(piece, "I-43", "T-03.8", Verbalizers.Cardinal(string.Concat(groups)));
        }

        // T-03.9 Two groups: a version before "or later"; a batting average with a batting cue; otherwise a decimal (I-64)
        if (groups.Length == 2 && IsLaterAfter(cue, index))
        {
            return Spoken(piece, "I-19", "T-03.9", TechnicalReadings.Version(groups, " point "));
        }

        if (IsBattingAverage(cue, index, groups))
        {
            return Spoken(piece, "I-64", "T-03.9", Verbalizers.BattingAverage(groups[1]));
        }

        // T-03.9 (price) A price word before an amount of two groups with two cents digits and no unit after it: dollars and cents as a pair (I-29)
        if (IsBarePrice(cue, index, groups, prefix))
        {
            return Spoken(piece, "I-29", "T-03.9", NumericReadings.BarePrice(groups[0], groups[1]));
        }

        if (groups.Length == 2)
        {
            return Spoken(piece, "I-64", "T-03.9", sign + NumericReadings.Decimal(groups[0], groups[1]));
        }

        // T-03.default Five or more groups: a version (I-19)
        return Spoken(piece, "I-19", "T-03.default", sign + TechnicalReadings.Version(groups, " point "));
    }

    /// <summary>
    ///     T-03.6 and T-03.8 for a piece of three dotted groups: thousands separators before a counted noun, a date by the test T-00, or a version.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="groups">The three digit groups.</param>
    /// <param name="sign">The sign word of a leading sign, or empty.</param>
    /// <returns>The reading.</returns>
    private static Reading DottedTriple(CueContext cue, int index, string[] groups, string sign)
    {
        var piece = cue[index];

        // T-03.8 Three groups of exactly three digits after the first before a counted noun: a number with thousands separators (I-43)
        if (IsThousandsGroups(groups) && IsCountedAfter(cue, index))
        {
            return Spoken(piece, "I-43", "T-03.8", Verbalizers.Cardinal(string.Concat(groups)));
        }

        // T-03.6 A date shape with no readable date (a year group that starts with 0) is read as numbers by T-00.4, so it falls through to a version
        var date = DateOf(cue, index);
        return date.Changes ? date : Spoken(piece, "I-19", "T-03.6", sign + TechnicalReadings.Version(groups, " point "));
    }

    /// <summary>
    ///     Reads three digit groups as a date by the test T-00 when the piece has the shape of a date.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the dotted or dashed piece.</param>
    /// <returns>The reading of T-00, or one that changes nothing when the piece is no date shape.</returns>
    private static Reading DateOf(CueContext cue, int index) => IsDateShaped(cue, index) ? NumericDate(cue, index) : default;

    /// <summary>
    ///     T-04 Dashed digit groups (<c>-</c>, en dash): date, identifier, phone, SSN and ISBN, list, score, range, minus (I-21, I-22, I-25, I-34, I-36, I-44).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Dashed"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading Dashed(CueContext cue, int index)
    {
        var piece = cue[index];
        if (!NumericPiece.TryRead(cue, index, signOnly: true, out var numeric))
        {
            return Default(cue, index, "T-04.default");
        }

        var prefix = numeric.Prefix;
        var groups = numeric.Body.Split(DashSeparators);
        var shape = TechnicalReadings.ShapeOf(groups);
        var date = DateOf(cue, index);
        var contiguous = cue.PreviousIs(CueGroup.Contiguous, index);

        // T-04.1 Three groups that pass the date test T-00 (yyyy-mm-dd, mm-dd-yyyy, dd-mm-yyyy): a date (I-25). Deviation: a shape with no
        // valid order falls through to the phone, SSN and identifier rules instead of saying "dash"; only the default says it
        if (date.Changes && date.RuleId != "T-00.5")
        {
            return date;
        }

        // T-04.2 A # or a singular identifier head before: an identifier with "dash" (I-22); a plural set noun before (pages) is a range; the familiar shapes of T-04.4 (SSN, card, ISBN) keep their pauses
        if (IsIdentifierDashed(cue, index, prefix, contiguous) && !IsPausedGroupShape(prefix, shape, groups))
        {
            return Spoken(piece, "I-22", "T-04.2", TechnicalReadings.DashedGroups(groups));
        }

        // T-04.3 A listed service code, idiom or aircraft form (1-800, 10-4, 737-800), or a phone shape (3-4, 3-3-4, 1-3-3-4, +cc): a phone number (I-21)
        if (prefix == '\0' && cue.Data.TryGetIdiom(string.Join('-', groups), out var idiom))
        {
            return Spoken(piece, "I-21", "T-04.3", idiom.Spoken);
        }

        if (!contiguous && TechnicalReadings.IsPhoneShape(groups, prefix))
        {
            return Spoken(piece, "I-21", "T-04.3", TechnicalReadings.Phone(groups, prefix == '+', cue.Data));
        }

        // T-04.4 SSN 3-2-4, card 4-4-4-4 and ISBN groups: pauses and no dash; a ZIP+4 (5 digits, dash, 4): the zero rule and "dash" (I-22)
        if (IsPausedGroupShape(prefix, shape, groups))
        {
            return Spoken(piece, "I-22", "T-04.4", TechnicalReadings.PausedGroups(groups));
        }

        if (prefix == '\0' && shape == "54")
        {
            return Spoken(piece, "I-22", "T-04.4", TechnicalReadings.SpellDigits(groups[0]) + " dash " + TechnicalReadings.SpellDigits(groups[1]));
        }

        // T-04.5 Three or more single digits joined by dashes (1-2-3-4): a list (I-34)
        if (prefix == '\0' && groups.Length >= 3 && Array.TrueForAll(groups, group => group.Length == 1))
        {
            return Spoken(piece, "I-34", "T-04.5", NumericReadings.NumberList(groups));
        }

        // T-04.6 to T-04.9 Two groups: score, range, minus or an endpoint range
        if (groups.Length == 2)
        {
            var pair = DashedPair(cue, index, groups, numeric.Sign, contiguous);
            if (pair.Changes)
            {
                return pair;
            }
        }

        // T-04.default Any other pair or group count: "dash" between the groups (I-22); a date-shaped group with no valid order keeps its year readings (T-00.5)
        if (date.Changes && IsDateLiteralShape(groups))
        {
            return date;
        }

        return Spoken(piece, "I-22", "T-04.default", numeric.Sign + TechnicalReadings.DashedGroups(groups));
    }

    /// <summary>
    ///     T-04.6 to T-04.9 for two dashed groups: a score, a range after a range cue, "minus" after a calculation verb, a range by its endpoints.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="groups">The two digit groups.</param>
    /// <param name="sign">The sign word of a leading minus, or empty.</param>
    /// <param name="contiguous">Whether a contiguous-set noun (pages) stands before the piece.</param>
    /// <returns>The reading, or one that changes nothing when none of the four rules matches.</returns>
    private static Reading DashedPair(CueContext cue, int index, string[] groups, string sign, bool contiguous)
    {
        var piece = cue[index];
        var (left, right) = (groups[0], groups[1]);

        // T-04.6 A score cue before or after: a score "to", a record or a tie too (I-36, R42)
        if (cue.PreviousIs(CueGroup.Score, index) || cue.NextIs(CueGroup.Score, index))
        {
            return Spoken(piece, "I-36", "T-04.6", sign + NumericReadings.NumberPair(left, right, "to", contiguous: false));
        }

        // T-04.7 A month before: the days of the month, ordinals joined by "through"; a plural noun or "between" before, or a counted noun,
        // unit or meridiem after: a range, "through" for a contiguous set, "and" after between (I-34, Q12, R13)
        if (IsDayRange(cue, index, left, right))
        {
            return Spoken(piece, "I-34", "T-04.7", Verbalizers.Ordinal(left) + " through " + Verbalizers.Ordinal(right));
        }

        if (HasRangeCue(cue, index, contiguous))
        {
            return Spoken(piece, "I-34", "T-04.7", sign + NumericReadings.NumberPair(left, right, NumericReadings.RangeConnector(cue, index, contiguous), contiguous));
        }

        // T-04.8 A calculation verb before: "minus" (I-44)
        if (CueBefore(cue, index, CueGroup.Calculation))
        {
            return Spoken(piece, "I-44", "T-04.8", NumericReadings.NumberPair(left, right, "minus", contiguous: false));
        }

        // T-04.9 No cue: a range "to" when the endpoints allow it, a descending pair (9-5) and a shorthand year end (1995-97) included (I-34, R35)
        if (NumericReadings.IsRange(left, right))
        {
            return Spoken(piece, "I-34", "T-04.9", sign + NumericReadings.NumberPair(left, right, "to", contiguous: false));
        }

        return Leave("I-22", "T-04.default");
    }

    /// <summary>
    ///     T-05 Slash between numbers (<c>/</c>): idiom, date, old money, fraction, out of, ratio, score, counter, blood pressure (I-25, I-29, I-33, I-35 to I-37).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Slash"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading Slash(CueContext cue, int index)
    {
        var piece = cue[index];
        var text = cue.Word(index);
        if (!NumericPiece.TryRead(cue, index, signOnly: true, out var numeric))
        {
            return Default(cue, index, "T-05.default");
        }

        var sign = numeric.Sign;
        var groups = numeric.Body.Split('/');
        if (groups.Any(group => group.Length > 15))
        {
            return Leave("I-37", "T-05.default") with { Fallback = true };
        }

        // T-05.1 An idiom of L-17 (24/7, 50/50, 24/7/365): the numbers, no connector (I-37)
        if (piece.PrefixLength == 0 && cue.Data.TryGetIdiom(text, out var idiom) && idiom.Kind == IdiomKind.Idiom)
        {
            return Spoken(piece, "I-37", "T-05.1", idiom.Spoken);
        }

        // T-05.2 Three groups: the date test T-00 (month first, then day first; also Feb 30); no valid order says "slash" (I-66)
        if (groups.Length > 2)
        {
            return IsDateShaped(cue, index)
                ? NumericDate(cue, index)
                : Spoken(piece, "I-66", "T-05.2", sign + string.Join(" slash ", groups.Select(group => NumericReadings.GroupWords(group))));
        }

        // A fraction that follows a whole number is a mixed number: 1 1/2 is "one and a half" (I-33)
        if (IsMixedNumberFraction(cue, index, sign, groups))
        {
            return Spoken(piece, "I-33", "T-05.default", "and " + NumericReadings.Fraction(groups[0], groups[1], cue.Data, mixed: true));
        }

        return SlashPair(cue, index, groups[0], groups[1], sign);
    }

    /// <summary>
    ///     T-05.3 to T-05.default for a pair of numbers joined by a slash: date, old money, counter, fraction, out of, ratio and score, blood pressure.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="left">The first number as written (digits, commas, a decimal point).</param>
    /// <param name="right">The second number as written.</param>
    /// <param name="sign">The sign word of a leading sign, or empty.</param>
    /// <returns>The reading.</returns>
    private static Reading SlashPair(CueContext cue, int index, string left, string right, string sign)
    {
        var piece = cue[index];
        var digits = left.All(char.IsAsciiDigit) && right.All(char.IsAsciiDigit);
        var plain = sign.Length == 0 && digits;
        var pair = sign + NumericReadings.Amount(left) + " slash " + NumericReadings.Amount(right);

        // T-05.3 A date cue before (a weekday, a joining word, a list of dates, a clock time after): a date when the month and day are valid, otherwise the numbers with "slash" (I-25, I-66)
        if (plain && HasDateCue(cue, index))
        {
            return TryOrder(left, right, dayFirst: false, out var month, out var day)
                ? Say("I-25", "T-05.3", NormalizationKind.DateTime, piece.Start, piece.Length, cue.Data.GetMonthName(month) + " " + Verbalizers.Ordinal(day.ToString(CultureInfo.InvariantCulture)))
                : Spoken(piece, "I-66", "T-05.3", pair);
        }

        // T-05.4 A price cue (but not "for") and a sixpence shape (2/6): old money (I-29)
        if (plain && IsOldMoney(cue, index, left, right))
        {
            return Spoken(piece, "I-29", "T-05.4", NumericReadings.Shillings(left));
        }

        // T-05.5 A counter or identifier head before, a counter noun after (Slide 3/10): "of" (I-37). Deviation: before the fraction test, so Part 2/3 of the series is "two of three"
        if (plain && HasCounterCue(cue, index))
        {
            return Spoken(piece, "I-37", "T-05.5", NumericReadings.Amount(left) + " of " + NumericReadings.Amount(right));
        }

        // T-05.6 A rating, test or score word within three words before (she passed 0/5 of the tests): "out of" (I-37). Deviation: before the fraction test
        if (sign.Length == 0 && (HasRatingCue(cue, index) || (plain && IsScaledRating(cue, index, left, right))))
        {
            return Spoken(piece, "I-37", "T-05.6", NumericReadings.Amount(left) + " out of " + NumericReadings.Amount(right));
        }

        // T-05.7 A blood pressure cue (BP, pressure, mmHg): "over", each number as an identifier reading (I-37)
        if (plain && HasBloodPressureCue(cue, index))
        {
            return Spoken(piece, "I-37", "T-05.7", TechnicalReadings.DashedGroups([left, right], " over "));
        }

        // T-05.8 `of` after the pair, or a container or unit after it: a fraction (I-33)
        if (digits && IsFractionContext(cue, index))
        {
            return Spoken(piece, "I-33", "T-05.8", sign + NumericReadings.Fraction(left, right, cue.Data));
        }

        // T-05.9 An event idiom of L-17 (9/11) after the cue tests: the numbers, no connector (I-37)
        if (plain && cue.Data.TryGetIdiom(left + "/" + right, out var eventIdiom) && eventIdiom.Kind == IdiomKind.Event)
        {
            return Spoken(piece, "I-37", "T-05.9", eventIdiom.Spoken);
        }

        // T-05.10 Two numbers of two digits that make a hundred (70/30): the numbers, no connector. Deviation: the corpus reads such a split as two numbers (I-37)
        if (plain && IsSplitOfHundred(left, right))
        {
            return Spoken(piece, "I-37", "T-05.10", NumericReadings.Amount(left) + " " + NumericReadings.Amount(right));
        }

        // T-05.11 A quantity word before, a counted noun after, or a pair with a decimal or comma: "out of" (I-37)
        if (sign.Length == 0 && (!digits || HasQuantityCue(cue, index)))
        {
            return Spoken(piece, "I-37", "T-05.11", NumericReadings.Amount(left) + " out of " + NumericReadings.Amount(right));
        }

        // T-05.12 A ratio, odds or scale cue, odds written "to win", or a score cue: "to" (I-35, I-36)
        if (sign.Length == 0 && HasRatioCue(cue, index))
        {
            return Spoken(piece, "I-35", "T-05.12", NumericReadings.Amount(left) + " to " + NumericReadings.Amount(right));
        }

        // T-05.13 Two numbers like a blood pressure reading (140/90): "over" (I-37)
        if (plain && IsPressureLike(left, right))
        {
            return Spoken(piece, "I-37", "T-05.13", TechnicalReadings.DashedGroups([left, right], " over "));
        }

        // T-05.default A fraction, named when the denominator is on L-14 (I-33); counted ambiguous when the pair is also a valid month and day in either order (3/4)
        return digits
            ? Spoken(piece, "I-33", "T-05.default", sign + NumericReadings.Fraction(left, right, cue.Data)) with
            {
                Ambiguous = plain && (TryOrder(left, right, dayFirst: false, out _, out _) || TryOrder(left, right, dayFirst: true, out _, out _)),
            }
            : Spoken(piece, "I-66", "T-05.default", pair);
    }

    /// <summary>
    ///     T-06 Colon between numbers (<c>:</c>): duration, ratio, score, citation, clock time (I-26, I-27, I-35, I-36, I-39, I-66).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Colon"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading Colon(CueContext cue, int index)
    {
        var piece = cue[index];
        var text = cue.Word(index);
        if (!NumericPiece.TryRead(cue, index, signOnly: true, out var numeric))
        {
            return Default(cue, index, "T-06.default");
        }

        var sign = numeric.Sign;
        var groups = numeric.Body.Split(':');
        if (groups.Any(group => group.Length > 15))
        {
            return Leave("I-66", "T-06.default") with { Fallback = true };
        }

        var clock = TryClock(groups, out var clockWords);

        // T-06.1 A duration cue and three groups: counted hours, minutes and seconds (I-27, R26)
        if (groups.Length == 3 && sign.Length == 0 && HasDurationCue(cue, index))
        {
            return Timed(piece, "I-27", "T-06.1", NumericReadings.Duration(groups[0], groups[1], groups[2]));
        }

        // T-06.2 A ratio, scale, mix or odds noun: "to"; an aspect noun or a known screen shape: "by"; a score cue: "to" (I-35, I-36)
        if (groups.Length >= 2 && sign.Length == 0 && ColonConnector(cue, index, text, clock) is { } connector)
        {
            return Spoken(piece, connector.Idea, "T-06.2", string.Join(" " + connector.Word + " ", groups.Select(group => NumericReadings.Amount(group))));
        }

        // T-06.3 A book name before two numbers: a citation, each number as written (I-39, Q15)
        if (groups.Length == 2 && sign.Length == 0 && cue.PreviousIs(CueGroup.Book, index))
        {
            return Spoken(piece, "I-39", "T-06.3", TechnicalReadings.DashedGroups(groups, " "));
        }

        // T-06.4 Hour 0 to 24 and a two-digit minute 0 to 59: a clock time; a time of day with seconds reads "and ss seconds" (I-26, R26)
        if (clock)
        {
            var noon = cue.Is(CueGroup.Noon, index + 1) && groups[1] == "00" && groups.Length == 2;
            return Timed(piece, "I-26", "T-06.4", sign + (noon ? Verbalizers.Cardinal(groups[0]) : clockWords));
        }

        // T-06.default Numbers with "colon" (I-66)
        return Spoken(piece, "I-66", "T-06.default", sign + string.Join(" colon ", groups.Select(group => NumericReadings.GroupWords(group))));
    }

    /// <summary>
    ///     T-07 <c>x</c>, <c>×</c>, <c>^</c> and exponents: times, variable, by, idiom, squared (I-35, I-37, I-44, I-45).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a times sign between numbers, or of a <see cref="PieceShape.Times"/>, <see cref="PieceShape.Power"/>, <see cref="PieceShape.Scientific"/> or number-and-<c>x</c> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading TimesAndExponents(CueContext cue, int index)
    {
        var piece = cue[index];

        // T-07.1 x or × before a power of ten (3 × 10^8) - read by Multiply: ReadsAsTimes sees the power after the sign and says "times" (T-07.6)
        // T-07.2 A digit glued to x in an equation (2x + 3, y = 2x) - not implemented: the glued x reads "times" by T-07.5, a known deviation (ex-006775)
        // T-07.3 x between two numbers of a spaced calculation with a = after it (3 x 4 = 12) - read by Multiply: ReadsAsTimes sees the operator after the pair (T-07.6)
        if (piece.Shape is PieceShape.Word or PieceShape.Symbol)
        {
            return Multiply(cue, index);
        }

        if (!NumericPiece.TryRead(cue, index, signOnly: true, out var numeric) || numeric.Body.Length > 40)
        {
            return Default(cue, index, "T-07.default");
        }

        var sign = numeric.Sign;
        var body = numeric.Body;

        // T-07.7 `^` is an exponent, a digit, `e` and a digit "times ten to the" (I-44, R18, R30)
        if (piece.Shape == PieceShape.Power && body.Split('^') is [var value, var exponent] && exponent.Length <= 15 && IsSignedDigits(exponent))
        {
            return Spoken(piece, "I-44", "T-07.7", sign + NumericReadings.Power(value, exponent));
        }

        if (piece.Shape == PieceShape.Scientific && body.Split(ExponentMarkers) is [var mantissa, var power] && power.Length <= 16 && mantissa.Length <= 40 && IsSignedDigits(power))
        {
            return Spoken(piece, "I-44", "T-07.7", sign + NumericReadings.Scientific(mantissa, power));
        }

        if (piece.Shape is PieceShape.Power or PieceShape.Scientific)
        {
            return Default(cue, index, "T-07.default");
        }

        // T-07.5 and T-07.6 Nx: before a role noun the x stays a letter ("ten x engineer"), otherwise "times" (I-45); a time like 5:30x is read by T-08
        if (piece.Shape == PieceShape.DigitsLetters)
        {
            var timesWord = cue.NextIs(CueGroup.RoleNoun, index) ? " x" : " times";
            return IsPlainAmount(body[..^1])
                ? Spoken(piece, "I-45", "T-07.5", sign + NumericReadings.Amount(body.AsSpan(0, body.Length - 1)) + timesWord)
                : LetterAfterNumber(cue, index);
        }

        // T-07.4 A unit, size noun or dimension after the pair: "by", which beats the idiom list (I-35)
        var sides = body.Split(TimesSeparators);
        var sized = HasSizeCue(cue, index);

        // T-07.5 A fixed idiom: its spoken form (I-37)
        if (!sized && cue.Data.TryGetIdiom(body, out var idiom))
        {
            return Spoken(piece, "I-37", "T-07.5", idiom.Spoken);
        }

        // T-07.6 An `=` after the pair: "times" (I-45); T-07.8 default: "by" (I-35)
        var times = index + 1 < cue.Count && cue.Word(index + 1) == "=";
        return Spoken(piece, times ? "I-45" : "I-35", times ? "T-07.6" : "T-07.8", sign + string.Join(times ? " times " : " by ", sides.Select(side => NumericReadings.Side(side))));
    }

    /// <summary>
    ///     T-07.6 and T-07.8 for a spaced <c>x</c> or <c>×</c> between numbers: "times" before a power of ten, after money, with an <c>=</c> after the pair, with a counted noun
    ///     before or nothing after (<c>3 x 4 = 12</c>), otherwise "by" (<c>5 m x 5 m</c>, <c>2 x 4</c>) (I-35, I-44, I-45).
    /// </summary>
    private static Reading Multiply(CueContext cue, int index)
    {
        var piece = cue[index];
        var times = ReadsAsTimes(cue, index);
        return Say(times ? "I-45" : "I-35", times ? "T-07.6" : "T-07.8", NormalizationKind.Symbol, piece.Start, piece.Length, times ? "times" : "by");
    }

    /// <summary>
    ///     T-08 A letter or short word after a number, or in an address: duration, identifier letter, K name, ordinal, time, magnitude, seconds, label, unit (I-23, I-27, I-31, I-32, I-40, I-55).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.DigitsLetters"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading LetterAfterNumber(CueContext cue, int index)
    {
        var piece = cue[index];
        if (!NumericPiece.TryRead(cue, index, signOnly: true, out var numeric))
        {
            return Default(cue, index, "T-08.default");
        }

        var sign = numeric.Sign;
        var body = numeric.Body;
        var split = NumberEnd(body, 0, clock: true);
        var number = body[..split];
        var suffix = body[split..];
        var digits = number.Replace(",", string.Empty, StringComparison.Ordinal);
        var whole = digits.Length > 0 && digits.All(char.IsAsciiDigit) && digits.Length <= Verbalizers.MaxCardinalDigits;
        var plain = IsPlainAmount(number);
        var letters = suffix.Length > 0 && suffix.All(char.IsAsciiLetter);

        // T-08.0 Counted units in a row (5h 30m 15s): a duration (I-27, Q35)
        if (sign.Length == 0 && NumericReadings.TryDuration(cue, index, out var duration))
        {
            return duration;
        }

        // T-08.1 An identifier head before, or a street word after (221B Baker Street): the letter stays a letter (I-23, R60)
        if (IsLetteredIdentifier(sign, number, suffix) && (HasLetterHeadBefore(cue, index) || IsStreetNumber(cue, index)))
        {
            return Spoken(piece, "I-23", "T-08.1", TechnicalReadings.DesignationComponent(number) + " " + Verbalizers.Letters(suffix));
        }

        // T-08.2 A listed name (3D, 4K, 401k) or a K that names a race or a display: the letter stays (I-23, I-32)
        if (sign.Length == 0 && cue.Data.TryGetNameToken(body, out var token) && token.Kind == NameTokenKind.LetterDigit)
        {
            return Spoken(piece, "I-23", "T-08.2", token.Spoken);
        }

        if (sign.Length == 0 && cue.Data.TryGetIdiom(body, out var named) && named.Kind is IdiomKind.Name or IdiomKind.Team)
        {
            return Spoken(piece, "I-23", "T-08.2", named.Spoken);
        }

        if (suffix is "K" or "k" && plain && (KNameAfter(cue, index) || RunBefore(cue, index)))
        {
            return Spoken(piece, "I-32", "T-08.2", sign + NumericReadings.Amount(number) + " K");
        }

        // T-08.3 An ordinal suffix after a number with separators (1,000th): an ordinal (I-40)
        if (whole && suffix.Length == 2 && cue.Data.IsCue(CueGroup.OrdinalSuffix, suffix, CuePosition.Either))
        {
            return Spoken(piece, "I-40", "T-08.3", sign + Verbalizers.Ordinal(digits));
        }

        // T-08.4 A meridiem, Z or zone after an hour or a clock time: a time of day (I-26)
        if (sign.Length == 0 && NumericReadings.TryTimeSuffix(cue, number, suffix, out var time, out var consumed))
        {
            return Say("I-26", "T-08.4", NormalizationKind.DateTime, piece.Start, number.Length + (consumed ? suffix.Length : 0), time);
        }

        // T-08.5 m, M, B, K and the other magnitude letters: thousand, million or billion unless the context makes the letter a unit (I-32, R1, R2)
        var magnitude = NumericReadings.MagnitudeWord(suffix);
        if (magnitude is not null && IsMagnitudeContext(cue, index, number, suffix))
        {
            NumericReadings.SplitAmount(number, european: false, out var wholeDigits, out var fraction);
            return Spoken(piece, "I-32", "T-08.5", sign + NumericReadings.Magnitude(wholeDigits, fraction, magnitude));
        }

        // T-08.6 s after a number (R29): seconds after a time cue or a decimal, otherwise the plural of the number (I-31, I-55)
        if (suffix == "s" && plain)
        {
            if (CueBefore(cue, index, CueGroup.Elapsed) || number.Contains('.', StringComparison.Ordinal))
            {
                return Say("I-31", "T-08.6", NormalizationKind.Unit, piece.Start, piece.Length, sign + NumericReadings.Amount(number) + (number == "1" ? " second" : " seconds"));
            }

            return Spoken(piece, "I-55", "T-08.6", sign + NumericReadings.PluralNumber(digits));
        }

        // T-08.7 (resolution) Three or four digits and a p or an i (720p, 1080p, 1080i): the digits as an identifier and the letter as written (I-23)
        if (whole && sign.Length == 0 && IsVideoResolution(number, suffix))
        {
            return Spoken(piece, "I-23", "T-08.7", TechnicalReadings.DashedComponent(number) + " " + suffix);
        }

        // T-08.7 A unit letter before a noun it cannot measure is a label (3d printer); g beside a force word is G (I-23)
        if (whole && suffix.Length == 1 && letters && IsLabelUnit(cue, index, suffix))
        {
            return Spoken(piece, "I-23", "T-08.7", sign + NumericReadings.Amount(number) + " " + Verbalizers.Letters(suffix));
        }

        // T-08.8 A listed unit symbol (I-31); d with no duration cue is the ordinal suffix of 22d (I-40). A degree sign takes the letter after it (32° F.) and leaves the
        // word to the second number of a range (5° to 10°)
        if (plain && FindUnit(cue, index, index, suffix) is { } unit)
        {
            var amount = sign + NumericReadings.Amount(number);
            if (unit.Family == UnitFamily.Angle && NumericReadings.TryDegreeLetter(cue, index, amount, number, out var degrees))
            {
                return degrees;
            }

            var name = unit.Family == UnitFamily.Angle && IsRangeStart(cue, index) ? string.Empty : " " + Verbalizers.Unit(unit, number, NounFollows(cue, index, index));
            return NumericReadings.TakePeriod(cue, index, Say("I-31", "T-08.8", NormalizationKind.Unit, piece.Start, piece.Length, amount + name));
        }

        if (whole && suffix == "d")
        {
            return Spoken(piece, "I-40", "T-08.8", sign + Verbalizers.Ordinal(digits));
        }

        // T-08.9 All-capital US and the other ambiguous capital words (L-15) - read by group T-10 (T-10.1 inside a shouted run, T-10.7 and T-10.8 on the acronym list): a word piece never reaches this group

        // T-08.default A decimal number and one letter (.0018c, 0.5c) that is no unit: the number, a leading point read as "point", and the letter as written (I-23)
        if (plain && number.Contains('.', StringComparison.Ordinal) && suffix.Length == 1 && letters)
        {
            var decimalWords = number[0] == '.' ? "point " + TechnicalReadings.SpellDigits(number.AsSpan(1)) : NumericReadings.Amount(number);
            return Spoken(piece, "I-23", "T-08.default", sign + decimalWords + " " + Verbalizers.Letters(suffix));
        }

        // T-08.default A whole number and one to three capital letters is an identifier and its letters (12B); anything else stays as written (I-23)
        if (IsLetteredIdentifier(sign, number, suffix) && (suffix.Length == 1 || suffix.All(char.IsAsciiLetterUpper)))
        {
            return Spoken(piece, "I-23", "T-08.default", TechnicalReadings.DesignationComponent(number) + " " + Verbalizers.Letters(suffix));
        }

        return Default(cue, index, "T-08.default");
    }

    /// <summary>
    ///     Tells whether a piece follows a name suffix (<c>Jr.</c>, <c>Sr.</c>) and its touching period and a lower-case word comes after it, so a lone <c>I</c> there is the pronoun that opens the next sentence.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a piece between a suffix with its period and a lower-case word.</returns>
    private static bool IsPronounAfterSuffix(CueContext cue, int index) =>
        index >= 2 && cue[index - 1].Shape == PieceShape.Punct && cue.Text[cue[index - 1].Start] == '.' && cue.TouchesNext(index - 2) && cue.IsExact(CueGroup.NameSuffix, index - 2)
        && index + 1 < cue.Count && cue[index + 1].Shape == PieceShape.Word && char.IsLower(cue.Text[cue[index + 1].Start]);

    /// <summary>
    ///     Tells whether a piece follows a head word written in lower case (<c>act</c>, <c>chapter</c>), which is no clear Roman context for a lone <c>I</c>: the pronoun is more likely.
    ///     The events that take every numeral (<c>world war I</c>) are not heads in this sense.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="context">The Roman context the piece stands in.</param>
    /// <returns><see langword="true"/> for a piece after a lower-case head word.</returns>
    private static bool IsPronounAfterLowerCaseHead(CueContext cue, int index, RomanContextKind? context)
    {
        var previous = cue.Previous(index);
        return context == RomanContextKind.Head && previous >= 0 && !cue.IsExact(CueGroup.EventHead, previous) && char.IsLower(cue.Text[cue[previous].Start]);
    }

    /// <summary>
    ///     T-09 Roman numerals: size, regnal, head word, code, era, <c>WWI</c>, letters (I-41, I-42, I-49, I-65).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Roman"/> piece (capital Roman numeral letters).</param>
    /// <returns>The reading.</returns>
    internal static Reading Roman(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var piece = cue[index];
        var letters = cue.SpanOf(index);
        var valid = WordReadings.TryRoman(letters, out var value);
        var context = WordReadings.RomanContext(cue, index);
        var lone = letters.Length == 1;
        var loneLetter = lone && letters[0] is 'C' or 'D' or 'L' or 'M';
        var previous = cue.Previous(index);

        // T-09.1 A garment or product size (size XL, XL shirt), or a name whose letter stays a letter (Malcolm X, Vitamin C): letters
        if (KeepsRomanLetters(cue, index, context, lone))
        {
            return lone
                ? Leave("I-41", "T-09.1")
                : Say("I-65", "T-09.1", NormalizationKind.Initialism, piece.Start, piece.Length, Verbalizers.Letters(letters));
        }

        // T-09.8 A lone I after a name suffix and its period with a lower-case word after it is the pronoun that opens the next sentence (Joe Smith Sr. I agree), no regnal numeral;
        // after a lower-case head word it is the pronoun too, since only a clear context reads a numeral (R7): "the second act I should" is no Act one
        if (lone && letters[0] == 'I' && (IsPronounAfterSuffix(cue, index) || IsPronounAfterLowerCaseHead(cue, index, context)))
        {
            return AbbreviationOrWord(cue, index);
        }

        // T-09.2 A ruler's name before the numeral: a regnal ordinal, except before a capitalized word, where the letter is an initial
        if (valid && context == RomanContextKind.Regnal && !loneLetter && !WordReadings.IsInitial(cue, index) && !IsInitialBeforeName(cue, index))
        {
            return Say("I-42", "T-09.2", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(value, regnal: true));
        }

        // T-09.3 A head word or series name before a valid numeral: a cardinal; a lone C, D, L or M stays a letter, except after Super Bowl and World War (R33)
        var world = cue.IsExact(CueGroup.EventHead, previous);
        if (valid && context is RomanContextKind.Head or RomanContextKind.Series && (!loneLetter || world))
        {
            // World War Two is a proper name: its number is capitalized
            var number = WordReadings.RomanWords(value, regnal: false);
            return Say("I-41", "T-09.3", NormalizationKind.Number, piece.Start, piece.Length, cue.IsExact(CueGroup.ProperNumber, previous) ? Verbalizers.CapitalizeFirst(number) : number);
        }

        // T-09.4 After a letter-digit code the numeral is read by the hyphen rules of T-11 (SCP-045-IV), never here

        // T-09.5 "the", a numeral and an era noun: an ordinal; an elided numeral after "and" follows the numeral before it (World War I and II)
        if (valid && cue.Is(CueGroup.Article, previous) && cue.NextIs(CueGroup.EraNoun, index))
        {
            return Say("I-41", "T-09.5", NormalizationKind.Number, piece.Start, piece.Length, Verbalizers.Ordinal(value.ToString(CultureInfo.InvariantCulture)));
        }

        if (valid && !loneLetter && cue.Is(CueGroup.And, previous) && IsHeadNumeralBefore(cue, previous))
        {
            return Say("I-41", "T-09.5", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(value, regnal: false));
        }

        // T-12.1 An outline label at the start of a line or after prose (II. Methods): a number; the period stays. Deviation: IDEAS lists it
        // in T-12, but a Roman numeral reaches T-09 by its shape
        if (valid && IsOutlineLabel(cue, index))
        {
            return Say("I-07", "T-12.1", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(value, regnal: false));
        }

        // T-09.6 After a year cue or inside from ... to; "in Roman numerals" - read by T-09.7 below (a valid plain numeral is a number, any other stays letters by T-09.8)

        // T-09.7 A valid numeral that no context decided and that is no word or initialism (II, XIV, MMXXVI) is a number; 1900 to 2099 is a year
        if (valid && WordReadings.IsPlainNumeral(cue, letters))
        {
            var plain = value is >= 1900 and <= 2099 ? Verbalizers.Year(value.ToString(CultureInfo.InvariantCulture)) : WordReadings.RomanWords(value, regnal: false);
            return Say("I-41", "T-09.7", NormalizationKind.Number, piece.Start, piece.Length, plain);
        }

        // T-09.8 Default: letters (I-65), or left alone; a Roman-shaped capital word that is no numeral (MD, XL, CD, MIX) is an
        // abbreviation, an initialism or a word, which group T-10 decides
        return AbbreviationOrWord(cue, index);
    }

    /// <summary>
    ///     T-10 Abbreviation, initialism or word: chat, text-speak, Latin, unit, place, title, acronym, initialism (I-08, I-13, I-46 to I-49, I-52, I-58).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word, capitals, dotted letters, compound or Roman piece.</param>
    /// <returns>The reading.</returns>
    internal static Reading AbbreviationOrWord(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var piece = cue[index];
        var word = cue.Word(index);
        var allCaps = word.Length >= 2 && WordReadings.IsUpperLetters(word);
        var shouted = allCaps && WordReadings.IsShouted(cue, index);
        var reading = default(Reading);

        // T-10.10 A lower-case Roman numeral between parentheses that is a subparagraph marker, (iv) or the (i) of a chain: a cardinal (R74)
        if (IsSubparagraphNumeral(cue, index, word, out var marker))
        {
            return Say("I-41", "T-10.10", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(marker, regnal: false));
        }

        // T-09.3 A lower-case numeral after a head word reaches this group by its shape (class iv)
        if (TryHeadNumeral(cue, index, word, out var numeral))
        {
            return Say("I-41", "T-09.3", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(numeral, regnal: false));
        }

        // T-10.1 Inside a shouted run an ambiguous word (L-15) stays a word, unless "the" or a number precedes it (R46); an unambiguous
        // listed initialism is still spelled
        if (IsShoutedAmbiguity(cue, index, word, shouted))
        {
            return Leave("I-58", "T-10.1");
        }

        // T-10.1 (continued) A conjunction in capitals between two words (tea OR coffee) is the word, not a state code or letters
        if (IsCapitalConjunction(cue, index, word))
        {
            return Leave("I-58", "T-10.1");
        }

        // T-10.2 On the chat list: letters in every case (I-48)
        if (IsChatLetters(cue, word, out var chat))
        {
            return Say("I-48", "T-10.2", NormalizationKind.Initialism, piece.Start, piece.Length, chat.Spoken);
        }

        // T-10.3 On the text-speak list: the expansion, except after an identifier head (Room 4U)
        if (IsTextSpeak(cue, index, word, out var speak))
        {
            return Say("I-48", "T-10.3", NormalizationKind.Abbreviation, piece.Start, piece.Length, speak.Spoken);
        }

        // T-10.4 On the Latin and reference list (L-20): the expansion, before the slash rules and the symbol table
        if (WordReadings.TryLatin(cue, index, out reading))
        {
            return reading;
        }

        // T-10.5 A number before a unit abbreviation (5 Ft.) is a unit: the number's own reading (T-15) consumes the unit word

        // T-10.6 A listed title, street type or place word, a month or weekday with a period, a state code or a compass letter
        if (WordReadings.TryAbbreviation(cue, index, shouted, out reading) || WordReadings.TryCalendar(cue, index, out reading) || WordReadings.TryPlace(cue, index, out reading) || WordReadings.TryMagnitude(cue, index, out reading))
        {
            return reading;
        }

        // T-10.5 (continued) A unit symbol with no number (kg on the sign) is the plural name of the unit, the singular after per or an article (per kg)
        if (IsBareUnit(cue, index, word, out var unitName))
        {
            return Say("I-31", "T-10.5", NormalizationKind.Unit, piece.Start, piece.Length, unitName);
        }

        // T-10.7 On the established-form list (L-01) or the compound list (L-03): that form; a dotted form (O.K.) is letters
        if (piece.Shape == PieceShape.Compound && WordReadings.TryCompound(cue, index, out reading))
        {
            return reading;
        }

        if (cue.Data.TryGetAcronym(word, out var listed))
        {
            if (listed.Mode == AcronymMode.Word)
            {
                return Leave("I-49", "T-10.7");
            }

            var form = listed.Mode == AcronymMode.Form;
            return Say("I-49", form ? "T-10.7" : "T-10.8", form ? NormalizationKind.Abbreviation : NormalizationKind.Initialism, piece.Start, piece.Length, listed.Spoken);
        }

        // T-18.1 A mixed-case name of the list that the classifier saw as a plain word (NVMe) is spoken as listed
        if (word.Length <= 12 && cue.Data.TryGetMixedCase(word, out var mixed))
        {
            return mixed == word
                ? Leave("I-49", "T-18.1")
                : Say("I-49", "T-18.1", NormalizationKind.Initialism, piece.Start, piece.Length, mixed);
        }

        // T-10.8 Dotted capitals (U.S., R.N.), a plural of an initialism (CEOs, R31) and a middle initial (J. Smith) are letters
        if ((piece.Shape == PieceShape.DottedLetters && WordReadings.TryDottedLetters(cue, index, out reading))
            || (piece.Length == 1 && WordReadings.TryInitial(cue, index, out reading)))
        {
            return reading;
        }

        // T-10.8 (continued) A lone capital A that labels a noun (Lid A, Plan A, the answer is A) is the letter and not the article: the text stays and the letter is spelled
        if (piece.Length == 1 && WordReadings.TryLetterLabel(cue, index, out reading))
        {
            return reading;
        }

        if (word.Length >= 3 && WordReadings.PluralLetters(cue.Data, word) is { } plural)
        {
            return Say("I-55", "T-10.8", NormalizationKind.Initialism, piece.Start, piece.Length, plural);
        }

        // T-10.11 An ordinary word of the shout list in capitals, in a sentence that also has lower-case words (GO BIRDS), is the word and not letters (R75); a listed acronym is never one
        if (allCaps && piece.Shape is PieceShape.Capitals or PieceShape.Roman or PieceShape.Word && cue.Is(CueGroup.ShoutWord, index) && !cue.Data.TryGetAcronym(word, out _) && WordReadings.HasLowerCaseWord(cue, index))
        {
            return Leave("I-58", "T-10.11");
        }

        // T-10.9 An unknown capital token: the fallback test of I-49 (two letters, no vowel or a run of three consonants is spelled); a function word in capitals (IN) is no initialism
        if (allCaps && piece.Shape is PieceShape.Capitals or PieceShape.Roman or PieceShape.Word && WordReadings.IsSpelledByFallback(word, shouted) && !IsCapitalFunctionWord(cue, word))
        {
            return Say("I-49", "T-10.9", NormalizationKind.Initialism, piece.Start, piece.Length, Verbalizers.Letters(word));
        }

        // T-12.9 A lone letter outside ASCII (a Greek letter, µ) that the symbol table names: its name (I-53)
        if (IsNamedLetterSymbol(cue, word, out var letterName))
        {
            return Say("I-53", "T-12.9", NormalizationKind.Symbol, piece.Start, piece.Length, letterName);
        }

        // T-10.12 Default: left as written (I-08)
        return Default(cue, index, "T-10.default");
    }

    /// <summary>
    ///     T-11 Hyphens: between digit groups, inside a URL or flag, standalone <c>--</c> (spoken in code, a pause in prose), prefix and kebab hyphens (I-16, I-17, I-22, I-57).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Hyphenated"/> piece or a run of hyphens.</param>
    /// <returns>The reading.</returns>
    internal static Reading Hyphens(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var piece = cue[index];
        if (piece.Shape == PieceShape.Hyphenated)
        {
            // T-11.1 to T-11.5 A hyphen between digit groups says "dash"; a prefix, letter-digit, letter-letter, kebab-id or dangling hyphen is silent
            return DialectReadings.Hyphenated(cue, index);
        }

        // T-11.2 Inside a URL, path, file name or flag - read by T-14.2 and T-14.3 (Dialect): such a piece never reaches this group
        // T-11.3 A spaced -- between two words of prose is a typed em dash, a pause; any other standalone -- (in a command or code context, in brackets) is "dash dash" (---: three) (R14)
        if (piece.Length >= 2)
        {
            var spoken = WordFacts.IsProseDash(cue, index) ? "\u2014" : string.Join(' ', Enumerable.Repeat("dash", piece.Length));
            return Say("I-57", "T-11.3", NormalizationKind.Symbol, piece.Start, piece.Length, spoken);
        }

        // T-11.4 A doubled hyphen inside a code - not implemented: pre--SCP keeps both hyphens, a known deviation (ex-002738, ex-002898)

        // T-12.1 A lone hyphen at the start of a line is a bullet and silent (R39); between two numbers it says "minus" (I-44)
        if (StartsLine(cue, index))
        {
            return new Reading("I-07", "T-12.1", 1, [new ReadSpan(piece.Start, 1, string.Empty, NormalizationKind.Dropped)]);
        }

        var before = cue.Previous(index);
        var after = cue.Next(index);
        // T-11.6 A spaced dash after a magnitude (M 7.4 - 295 km) is a dash that stays, no minus
        if (IsMagnitudeBefore(cue, before))
        {
            return Default(cue, index, "T-11.default");
        }

        // T-04.7 A spaced dash between two days after a month (January 1st – 14th): "through" and the second day as an ordinal (Q12)
        if (NumericReadings.TryDayRangeSpaced(cue, index, before, after, out var days))
        {
            return days;
        }

        if (IsBetweenDigits(cue, before, after))
        {
            return Say("I-44", "T-12.7", NormalizationKind.Symbol, piece.Start, 1, NumericReadings.SpacedDashWord(cue, index, before, after));
        }

        // T-11.6 Default: unchanged
        return Default(cue, index, "T-11.default");
    }

    /// <summary>
    ///     T-12 Marks, brackets and symbols: list labels, legends, emoticons, <c>(?)</c>, bracketed numbers, footnote stars, operators, symbol table (I-02, I-04, I-05, I-07, I-44, I-50, I-53, I-54).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a symbol, emoticon, hash or approximation piece, or of an opening bracket.</param>
    /// <returns>The reading.</returns>
    internal static Reading MarksAndSymbols(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var piece = cue[index];
        var text = cue.Word(index);
        var data = cue.Data;

        // T-12.1 A line-start bullet or heading marker (#, *, a bullet) is silent, also before a number (R49, R39); #5 glued to a number is "number five" (I-54)
        if (StartsLine(cue, index) && piece.PrefixLength == 0 && IsBulletMarker(text))
        {
            return new Reading("I-02", "T-12.1", 1, [new ReadSpan(piece.Start, piece.Length, string.Empty, NormalizationKind.Dropped)]);
        }

        if (piece.PrefixLength > 0)
        {
            var glued = DialectReadings.PrefixedNumber(cue, index) ?? DialectReadings.NumberedHashtag(cue, index);
            if (glued is null)
            {
                return Default(cue, index, "T-12.default");
            }

            var hash = text[0] == '#';
            return Say(hash ? "I-54" : "I-53", hash ? "T-12.1" : "T-12.default", NormalizationKind.Symbol, piece.Start, piece.Length, glued);
        }

        // T-12.2 A mark that is itself named in the sentence (a legend, "the $ sign") - read by OperatorContext, which picks the full-name row of the symbol table when a naming noun follows
        // T-12.3 An emoticon on L-21 is its word; one that is not listed is left; an emoji is silent (I-05)
        if (piece.Shape == PieceShape.Emoticon)
        {
            return data.TryGetEmoticon(text, out var face) && face.Length > 0
                ? Say("I-05", "T-12.3", NormalizationKind.Symbol, piece.Start, piece.Length, face)
                : Default(cue, index, "T-12.default");
        }

        // T-12.4 (?) and (!) are spoken (I-04): the brackets stay and each mark is named
        if (piece.Shape == PieceShape.Punct)
        {
            return OpeningBracket(cue, index);
        }

        // T-12.1 #sunset, #include, #ff8800: hashtag, pound, pound and the characters (R21)
        if (piece.Shape == PieceShape.Hash)
        {
            return DialectReadings.HashReading(cue, index, text);
        }

        // T-12.1 A lone # before a number or after an identifier head is "number"; otherwise "pound"
        if (text == "#")
        {
            var context = HashContext(cue, index);
            return Say("I-54", "T-12.1", NormalizationKind.Symbol, piece.Start, piece.Length, data.TryGetSymbol("#", context, out var pound) ? pound : "pound");
        }

        // T-12.7 An operator between operands is read by the operand row of the symbol table (I-44); T-12.9 every other symbol by its row (I-53)
        var symbolContext = OperatorContext(cue, index, text);
        var between = cue.Previous(index) >= 0 && cue.Next(index) >= 0;
        if (text.Length > 1)
        {
            symbolContext = SymbolContext.Code;
        }

        string? spoken = null;
        if (data.TryGetSymbol(text, symbolContext, out var row))
        {
            spoken = row;
        }
        else if (text.Length == 1)
        {
            spoken = Verbalizers.Separator(text[0], SeparatorDialect.Code, data);
        }
        else
        {
            spoken = DialectReadings.MarkNames(data, text);
        }

        if (spoken is not null)
        {
            return Say("I-53", between ? "T-12.7" : "T-12.default", NormalizationKind.Symbol, piece.Start, piece.Length, spoken);
        }

        // T-12.3 An emoji or other pictograph that no list names is silent (Q33)
        if (IsPictograph(text))
        {
            return new Reading("I-04", "T-12.3", 1, [new ReadSpan(piece.Start, piece.Length, string.Empty, NormalizationKind.Dropped)]);
        }

        // T-12.9 Default: left as written
        return Default(cue, index, "T-12.default");
    }

    /// <summary>
    ///     T-12.4 to T-12.6 for an opening or closing bracket: <c>(?)</c>, <c>(!)</c> and <c>(?!)</c> (each mark named, the brackets stay), <c>[12]</c> after a reference word ("reference twelve") and the silent brackets of a citation key.
    /// </summary>
    private static Reading OpeningBracket(CueContext cue, int index)
    {
        var piece = cue[index];
        var open = cue.Text[piece.Start];
        var marks = new List<ReadSpan>();
        var i = index + 1;
        while (open == '(' && i < cue.Count && cue.TouchesNext(i - 1) && cue[i].Length == 1 && cue.Text[cue[i].Start] is '?' or '!')
        {
            marks.Add(new ReadSpan(cue[i].Start, 1, cue.Text[cue[i].Start] == '?' ? "question mark" : "exclamation mark", NormalizationKind.Symbol));
            i++;
        }

        // T-12.4 (?) (!) (?!) the brackets stay and each mark is named (I-04)
        if (marks.Count > 0 && i < cue.Count && cue.TouchesNext(i - 1) && cue.Text[cue[i].Start] == ')')
        {
            return new Reading("I-04", "T-12.4", i + 1 - index, [.. marks]);
        }

        // T-12.5 A bracketed number that is the object of the sentence (See [12]) is a reference number
        if (open == '[' && i + 1 < cue.Count && cue.TouchesNext(index) && cue[i].Shape == PieceShape.Digits && cue.Text[cue[i + 1].Start] == ']' && cue.TouchesNext(i) && cue.PreviousIs(CueGroup.Reference, index))
        {
            ReadSpan[] spans =
            [
                new(piece.Start, 1, "reference", NormalizationKind.Symbol),
                new(cue[i].Start, cue[i].Length, NumericReadings.Value(cue.SpanOf(i)), NormalizationKind.Number),
                new(cue[i + 1].Start, 1, string.Empty, NormalizationKind.Dropped),
            ];
            return new Reading("I-04", "T-12.5", i + 2 - index, spans);
        }

        // T-12.6 The brackets of a citation key or a bracketed word ([RFC8446], [at]) are silent and the key is read by the normal rules (R28)
        if (open is '[' or ']' && IsKeyBracket(cue.Text, piece.Start))
        {
            return new Reading("I-04", "T-12.6", 1, [new ReadSpan(piece.Start, 1, string.Empty, NormalizationKind.Dropped)]);
        }

        return Default(cue, index, "T-12.default");
    }

    /// <summary>
    ///     T-13 A month word that may be a plain word: counted noun, sentence boundary, <c>Month d</c>, <c>d Month</c> (I-13, I-25, R5).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a month word with a day number after it, or of a day number before a month word.</param>
    /// <returns>The reading.</returns>
    private static Reading MonthWord(CueContext cue, int index)
    {
        var piece = cue[index];
        if (piece.Shape is PieceShape.Digits or PieceShape.Ordinal)
        {
            return NumericReadings.DayFirstDate(cue, index);
        }

        // T-13.4 Mar., Sun. or May after "the", "not" or a pronoun, or a period-less month with no day or year, is the word - read here and by GroupOf: the month word only reads as a date
        // with a day number after it (and a touching period of an abbreviation between them), any other month word is spoken by T-10
        var day = DayAfterMonth(cue, index);
        if (day < 0 || !(IsDayNumber(cue, day) || IsMonthBeforeNumber(cue, index, day)))
        {
            return Default(cue, index, "T-13.default");
        }

        // T-13.2 A sentence boundary between the month word and the number: no date, the number starts the next sentence
        // (the period of a listed abbreviation, Jan. 5, is no boundary; the labels read May. 5 as one, May has no abbreviation form)
        if (IsSentenceBoundaryAfterMonth(cue, index, day))
        {
            return Leave("I-13", "T-13.2");
        }

        var name = NumericReadings.MonthName(cue, index);
        var period = day > index + 1;
        var length = (period ? cue[index + 1].End : piece.End) - piece.Start;
        var role = period ? AbbreviationRole.Prefix : (AbbreviationRole?)null;
        var periodEnd = period ? cue[index + 1].End : -1;
        var dayValue = DayOf(cue, day);

        // T-13.3 (named) A month abbreviation before a number that is no day of the month (Dec 2026, Dec '26, Dec 11-12, Dec 32): the month is named and the number reads by its own rule (I-25)
        if (IsMonthBeforeNumber(cue, index, day))
        {
            return new Reading("I-25", "T-13.3", day - index, [new ReadSpan(piece.Start, length, name, NormalizationKind.DateTime)], role, periodEnd);
        }

        // T-13.1 A counted noun right after the day number: no date, the month word expands and the number is a cardinal (R5)
        if (cue[day].Shape == PieceShape.Digits && IsCountedAfter(cue, day))
        {
            return new Reading("I-13", "T-13.1", day - index, [new ReadSpan(piece.Start, length, name + ",", NormalizationKind.DateTime)], role, periodEnd);
        }

        // T-13.3 Month d with a valid day, in any case: a date (I-25)
        if (dayValue is >= 1 and <= 31)
        {
            var spans = new[]
            {
                new ReadSpan(piece.Start, length, name, NormalizationKind.DateTime),
                new ReadSpan(cue[day].Start, cue[day].Length, Verbalizers.Ordinal(DayDigits(cue, day)), NormalizationKind.DateTime),
            };
            return new Reading("I-25", "T-13.3", day - index + 1, spans, role, periodEnd);
        }

        // T-13.default The word
        return Default(cue, index, "T-13.default");
    }

    /// <summary>
    ///     T-14 Dialects: URL, code, markup, prose (I-03, I-16, I-17, I-50, I-53).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a hex, URL, e-mail, domain, path, flag, tag, entity or mixed piece.</param>
    /// <returns>The reading.</returns>
    internal static Reading Dialect(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var piece = cue[index];
        var data = cue.Data;
        var text = cue.Word(index);

        // T-14.1 A placeholder (<package-id>, <n>, <0-903>): its brackets are silent, a numeric range inside it is a range "to" (I-03)
        if (piece.Shape == PieceShape.Tag)
        {
            return Say("I-03", "T-14.1", NormalizationKind.Symbol, piece.Start, piece.Length, DialectReadings.TagWords(data, text[1..^1]));
        }

        // T-14.4 An entity is decoded and spoken by its own symbol; markdown emphasis and backticks around a word are silent (I-02, I-03)
        if (piece.Shape == PieceShape.Entity)
        {
            var symbol = DialectReadings.EntitySymbol(text);
            return symbol is not null && data.TryGetSymbol(symbol, SymbolContext.Any, out var entity)
                ? Say("I-03", "T-14.4", NormalizationKind.Symbol, piece.Start, piece.Length, entity)
                : Default(cue, index, "T-14.default");
        }

        var (lead, trail) = DialectReadings.Marks(text);
        var inner = text[lead..^trail];

        // T-14.6 A leading period and a weekday abbreviation in capitals (.SAT...SW) is the weekday name in capitals; T-14.5 letters glued to a decimal (PM2.5, M6.0, net10.0, X3.4)
        // are the letters as a word or a listed acronym, then the decimal with "point" (I-64)
        if (DialectReadings.NamedToken(data, inner) is { } named)
        {
            return DialectReadings.MarkSpans(piece, lead, trail, named.Words, named.Idea, named.Rule);
        }

        // T-14.default A dot run or a leading dot before capitals (...said, .TONIGHT...Clear) is punctuation, not "dot": left as written
        if (IsDottedProse(piece.Shape, data, inner))
        {
            return Default(cue, index, "T-14.default");
        }

        // T-14.6 A weekday range whose last weekday keeps its period (Mon.-Fri.): the two days, the period is part of the abbreviation
        if (lead + trail == 0 && WordReadings.TryWeekdayRange(cue, index, out var range))
        {
            return range;
        }

        // T-14.2 A title abbreviation glued to a name (Mr.Smith, St.Louis) is no domain name: the title and the name
        if (piece.Shape == PieceShape.Domain && lead + trail == 0 && DialectReadings.GluedTitle(data, text) is { } title)
        {
            return Say("I-46", "T-14.2", NormalizationKind.Abbreviation, piece.Start, piece.Length, title);
        }

        string? words = null;
        var rule = "T-14.3";
        var idea = "I-17";

        // T-14.2 Inside a URL, an e-mail address or a domain name: the URL dialect (I-16); brackets around an address are silent
        if (piece.Shape is PieceShape.Url or PieceShape.Email or PieceShape.Domain)
        {
            // T-14.10 A bare web address (scheme or www) is read as its domain and path (R69)
            if (piece.Shape == PieceShape.Url && lead + trail == 0 && inner == text && DialectReadings.UrlDomainReading(data, piece, text) is { } domain)
            {
                // The closing bracket of an address written with an open one (a Wikipedia title) is dropped with it
                var closing = text.Count(c => c == '(') > text.Count(c => c == ')') && cue.TouchesNext(index) && cue.Text[cue[index + 1].Start] == ')';
                return closing ? domain with { Pieces = 2, Spans = [.. domain.Spans!, new ReadSpan(cue[index + 1].Start, 1, string.Empty, NormalizationKind.Dropped)] } : domain;
            }

            inner = inner.Trim('<', '>');
            words = DialectReadings.CodeWords(data, inner, piece.Shape == PieceShape.Domain ? SeparatorDialect.Code : SeparatorDialect.Url);
            rule = "T-14.2";
            idea = "I-16";
        }
        else if (piece.Shape == PieceShape.Hex)
        {
            // T-14.3 Hex: 0x is "hex", then each digit run by the zero rule and each letter spelled (I-18)
            words = DialectReadings.HexWords(inner);
            idea = "I-18";
        }
        else if (piece.Shape is PieceShape.Path or PieceShape.Flag || (lead + trail > 0 && IsFlagText(inner)))
        {
            // T-14.3 Inside a path or a flag: the code dialect, every separator by its name (Q2, Q27)
            words = DialectReadings.CodeWords(data, inner, SeparatorDialect.Code);
        }
        else if (IsNumberHyphenWord(inner))
        {
            // T-14.5 A number and a hyphenated word (11-hour, 2.5-inch): the hyphen is silent (R38)
            var compound = DialectReadings.Hyphenated(cue, index);
            if (compound.Changes)
            {
                return compound with { IdeaId = "I-57", RuleId = "T-14.5" };
            }
        }
        else
        {
            words = DialectReadings.MixedWords(cue, inner, ref rule, ref idea);
        }

        // A word inside backticks is code: a listed word or an unpronounceable run is read by the code dialect (`dotnet`, `ls`)
        words ??= DialectReadings.BacktickWord(data, text, inner);

        // T-14.default Prose, left as written; marks around the word are dropped either way
        if ((words is null || words == inner) && lead + trail == 0)
        {
            return Default(cue, index, "T-14.default");
        }

        var marked = DialectReadings.MarkSpans(piece, lead, trail, words == inner ? null : words, idea, rule);

        // A call or a citation group written foo() or 804(2) reaches the table as foo( and a piece ): the closing bracket is dropped with it
        var call = inner.Count(c => c == '(') > inner.Count(c => c == ')') && cue.TouchesNext(index) && cue.Text[cue[index + 1].Start] == ')';
        return call ? marked with { Pieces = 2, Spans = [.. marked.Spans!, new ReadSpan(cue[index + 1].Start, 1, string.Empty, NormalizationKind.Dropped)] } : marked;
    }

    /// <summary>
    ///     T-15 Currency, percent, measure: currency, modulo, percent, unit, magnitude, plain number and ordinal (I-29 to I-32, I-40, I-43, I-44).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a number, a currency-signed number, a percent piece or a currency sign standing before a number.</param>
    /// <returns>The reading.</returns>
    private static Reading CurrencyPercentMeasure(CueContext cue, int index)
    {
        var piece = cue[index];
        var text = cue.Word(index);

        // T-15.1 A $n shell argument - not implemented: the glued dollar sign reads as currency, a known deviation (ex-006817, ex-008865, ex-008866)
        // T-15.default A vulgar fraction glyph or fraction slash, alone or after a whole number: the fraction (I-33); a glyph before a cup or spoon says "of a" (the labels)
        if (piece.Shape is PieceShape.Symbol or PieceShape.Mixed)
        {
            var afterWhole = index > 0 && cue[index - 1].Shape == PieceShape.Digits && cue[index - 1].PrefixLength == 0 && cue[index - 1].Length <= 3;
            if (NumericReadings.Vulgar(text, cue.Data, afterWhole) is { } vulgar)
            {
                var spoon = !afterWhole && (!char.IsAsciiDigit(text[0]) || text.Contains('\u2044', StringComparison.Ordinal)) && cue.IsExact(CueGroup.KitchenMeasure, index + 1);
                return Spoken(piece, "I-33", "T-15.default", spoon ? vulgar + " of a" : vulgar);
            }
        }

        // T-15.2 A currency sign standing alone before a number (£ 4) or glued behind the digits (5$): currency (I-29)
        if (piece.Shape == PieceShape.Symbol)
        {
            return NumericReadings.SignBeforeNumber(cue, index);
        }

        if (piece.Shape == PieceShape.Mixed)
        {
            if (NumericReadings.CurrencyRange(cue, index, text) is { } range)
            {
                return range;
            }

            var dollar = text.IndexOf('$') + 1;
            return IsCodedDollar(cue, index)
                ? NumericReadings.CurrencyAmount(cue, index, text[..dollar], string.Empty, text[dollar..])
                : NumericReadings.CurrencyAmount(cue, index, text[^1].ToString(), string.Empty, text[..^1]);
        }

        var prefix = piece.PrefixLength;
        var signChar = '\0';
        var currencyChar = '\0';
        foreach (var mark in text.AsSpan(0, prefix))
        {
            if (IsCurrencySign(mark))
            {
                currencyChar = mark;
            }
            else if (mark is '-' or '+')
            {
                signChar = mark;
            }
        }

        var version = prefix == 1 && text[0] is 'v' or 'V';
        if (prefix > 0 && signChar == '\0' && currencyChar == '\0' && !version)
        {
            return Default(cue, index, "T-15.default");
        }

        var body = text[prefix..];
        var sign = new NumericPiece(signChar, body).Sign;

        // T-15.2 A currency sign before the number: currency, with a magnitude letter or word, or a range (I-29, I-32, Q34)
        if (currencyChar != '\0')
        {
            return NumericReadings.CurrencyAmount(cue, index, currencyChar.ToString(), sign, body);
        }

        // T-15.4 A percent sign glued to the number (I-30)
        if (piece.Shape == PieceShape.Percent)
        {
            return NumericReadings.PercentReading(cue, index, sign, body[..^1]);
        }

        if (piece.Shape == PieceShape.NumericMixed)
        {
            return MixedNumber(cue, index, sign, body);
        }

        // T-15.default A number with no other cue: an ordinal for a number and a suffix, otherwise the number as written (I-40, I-43)
        if (piece.Shape == PieceShape.Ordinal)
        {
            var ordinal = body.Replace(",", string.Empty, StringComparison.Ordinal);
            var digits = ordinal[..^2];
            return digits.TrimStart('0').Length > Verbalizers.MaxWrittenDigits
                ? Leave("I-40", "T-15.default") with { Fallback = true }
                : Spoken(piece, "I-40", "T-15.default", sign + Verbalizers.Ordinal(digits, Verbalizers.MaxWrittenDigits));
        }

        // T-15.default A digit from 1 to 3 before a capitalized book name (2 Kings, 1 Cor.): an ordinal (I-40)
        if (IsBookNumber(cue, index))
        {
            return Spoken(piece, "I-40", "T-15.default", Verbalizers.Ordinal(body));
        }

        return Spoken(piece, "I-43", "T-15.default", sign + (version ? "version " : string.Empty) + NumericReadings.Amount(body));
    }

    /// <summary>
    ///     T-15.default for a number with more than one kind of separator (I-33, I-37, I-39, I-20, I-26, Q19): a pair with a slash, an address with a mask,
    ///     a clock range or verse range, a mixed number, a comma decimal.
    /// </summary>
    private static Reading MixedNumber(CueContext cue, int index, string sign, string body)
    {
        var piece = cue[index];
        var slash = body.IndexOf('/', StringComparison.Ordinal);
        var dash = body.IndexOfAny(DashSeparators);
        if (TechnicalReadings.TryAddressWithPort(body, out var addressWords))
        {
            return Spoken(piece, "I-20", "T-15.default", sign + addressWords);
        }

        if (slash > 0 && body.IndexOf('/', slash + 1) < 0 && dash < 0)
        {
            var (left, right) = (body[..slash], body[(slash + 1)..]);
            if (left.Count(c => c == '.') == 3 && right.All(char.IsAsciiDigit))
            {
                return Spoken(piece, "I-20", "T-15.default", sign + TechnicalReadings.IpAddress(left.Split('.')) + " slash " + NumericReadings.Amount(right));
            }

            if (IsPlainAmount(left) && IsPlainAmount(right))
            {
                return SlashPair(cue, index, left, right, sign);
            }
        }

        if (dash > 0)
        {
            var (left, right) = (body[..dash], body[(dash + 1)..]);
            var startsClock = TryClock(left.Split(':'), out var startWords);
            var endsClock = TryClock(right.Split(':'), out var endWords);

            // 9:00-17:00 is a clock range, "A to B"; 1:1-3 is a verse range, "through" (I-26, I-39, Q12)
            if (startsClock && endsClock)
            {
                return Timed(piece, "I-26", "T-15.default", sign + startWords + " to " + endWords);
            }

            var verse = left.Split(':');
            if (verse.Length == 2 && right.All(char.IsAsciiDigit) && right.Length > 0 && verse.All(group => group.Length is >= 1 and <= 3 && group.All(char.IsAsciiDigit)))
            {
                return Spoken(piece, "I-39", "T-15.default", TechnicalReadings.DashedGroups(verse, " ") + " through " + TechnicalReadings.DashedComponent(right));
            }

            if (left.All(char.IsAsciiDigit) && right.Contains('/', StringComparison.Ordinal) && right.Split('/') is [var numerator, var denominator] && IsFractionBelowOne(numerator, denominator))
            {
                return Spoken(piece, "I-33", "T-15.default", sign + Verbalizers.Cardinal(left) + " and " + NumericReadings.Fraction(numerator, denominator, cue.Data, mixed: true));
            }

            // A range of amounts with separators (1,000-2,000, 5.5-6.5): "to", "and" after between (I-34, R13)
            if (IsPlainAmount(left) && IsPlainAmount(right))
            {
                var before = cue.Previous(index);
                var connector = cue.Is(CueGroup.Between, before) ? " and " : " to ";
                return Spoken(piece, "I-34", "T-15.default", sign + NumericReadings.RangeEndWords(left) + connector + NumericReadings.RangeEndWords(right));
            }
        }

        // A comma after a decimal point (1.234,5, 1,234.5,6): the number before the comma as written, the digits after it one by one (I-64)
        if (IsDecimalThenComma(body))
        {
            return Spoken(piece, "I-64", "T-15.default", sign + NumericReadings.DecimalThenComma(body));
        }

        return body.Count(c => c == ',') == 1 && body.All(c => char.IsAsciiDigit(c) || c == ',') && body[0] != ',' && body[^1] != ','
            ? Spoken(piece, "I-64", "T-15.default", sign + NumericReadings.MixedNumberWords(body))
            : Leave("I-43", "T-15.default") with { Fallback = true };
    }

    /// <summary>
    ///     T-16 Apostrophe s after a letter or number: decade plural, year possessive, cardinal possessive, possessive, plural (I-55, I-56, I-59, I-62).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.ApostropheS"/> piece.</param>
    /// <returns>The reading.</returns>
    internal static Reading ApostropheS(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var piece = cue[index];
        var text = cue.Word(index);
        if (piece.PrefixLength > 0 || text.Length < 3)
        {
            return Default(cue, index, "T-16.default");
        }

        var stem = text[..^2];
        var suffix = text[^2..];
        var next = cue.Next(index);
        var nounFollows = next >= 0 && cue[next].Shape == PieceShape.Word && char.IsLower(cue.Text[cue[next].Start]);
        if (stem.All(char.IsAsciiDigit))
        {
            var yearLike = IsYearStem(stem);

            // T-16.1 A decade (1990's, the 90's) is a plural; at the start of a sentence before its noun the year is possessive
            if (IsDecadeStem(stem, yearLike) && (!cue.StartsSentence(index) || !nounFollows))
            {
                return Say("I-55", "T-16.1", NormalizationKind.Number, piece.Start, piece.Length, Verbalizers.Decade(stem));
            }

            // T-16.2 A 4-digit number from 1000 to 2099 is a year with the possessive, also with no noun after it (R48)
            if (yearLike)
            {
                return Say("I-56", "T-16.2", NormalizationKind.Number, piece.Start, piece.Length, Verbalizers.Year(stem) + suffix);
            }

            // T-16.3 Another number of 4 or more digits, or a listed 3-digit name (the 747's): its reading with the possessive
            if (IsPossessiveCardinal(stem))
            {
                return Say("I-56", "T-16.3", NormalizationKind.Number, piece.Start, piece.Length, Verbalizers.Cardinal(stem) + suffix);
            }

            if (cue.Data.TryGetIdiom(stem, out var idiom))
            {
                return Say("I-56", "T-16.3", NormalizationKind.Number, piece.Start, piece.Length, idiom.Spoken + suffix);
            }

            // T-16.default A number of up to three digits that no list names is a plural (3's is threes), a possessive before a noun (No. 1's house)
            var ending = nounFollows && !cue.IsCue(CueGroup.FunctionWord, next, CuePosition.Either) ? suffix : "s";
            return WordReadings.SmallCount(stem, ending) is { } small
                ? Say("I-55", "T-16.default", NormalizationKind.Number, piece.Start, piece.Length, small)
                : Default(cue, index, "T-16.default");
        }

        // T-16.4 A noun or a contraction follows (CEO's office, NASA's, Henry VIII's): the possessive form
        if (WordReadings.TryRoman(stem, out var value) && WordReadings.RomanContext(cue, index) is { } context && context != RomanContextKind.StaysLetters)
        {
            return Say("I-56", "T-16.4", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(value, context == RomanContextKind.Regnal) + suffix);
        }

        var spelled = stem.Length > 1 && WordReadings.IsUpperLetters(stem) ? WordReadings.SpellRun(cue.Data, stem) : null;
        if (spelled is null)
        {
            return Default(cue, index, "T-16.default");
        }

        // T-16.5 Default: a plural (CD's, R31); a word, a name or a number that follows makes it the possessive (NIST's Internet Time Service)
        var plural = !nounFollows && !IsPossessedNoun(cue, next);
        return Say(plural ? "I-55" : "I-56", plural ? "T-16.default" : "T-16.4", NormalizationKind.Initialism, piece.Start, piece.Length, plural ? Verbalizers.Letters(stem) + "s" : spelled + suffix);
    }

    /// <summary>
    ///     T-17 Letter-digit token: formula or identifier (I-23, I-24).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.LetterDigit"/> piece.</param>
    /// <returns>The reading.</returns>
    internal static Reading LetterDigit(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var piece = cue[index];
        var data = cue.Data;
        var token = cue.Word(index);

        // T-16.1 A decade written with an apostrophe in front ('90s, '60's) reaches this group by its shape
        if (IsApostropheDecade(token))
        {
            var tens = token[2] == '0' && token[1] != '0';
            return Say("I-55", tens ? "T-16.1" : "T-16.default", NormalizationKind.Number, piece.Start, piece.Length, tens ? Verbalizers.Decade(token.AsSpan(1, 2)) : Verbalizers.Cardinal(token.AsSpan(1, 2)) + "s");
        }

        // T-10.3 and T-10.7 A text-speak word (gr8), a listed name (MP3, 3D, A320, Y2K) or established form (WW2): its listed reading
        if (IsTextSpeak(cue, index, token, out var speak))
        {
            return Say("I-48", "T-10.3", NormalizationKind.Abbreviation, piece.Start, piece.Length, speak.Spoken);
        }

        if (data.TryGetAcronym(token, out var listed) && listed.Mode == AcronymMode.Form)
        {
            return Say("I-49", "T-10.7", NormalizationKind.Abbreviation, piece.Start, piece.Length, listed.Spoken);
        }

        var known = data.TryGetNameToken(token, out var name) && name.Kind == NameTokenKind.LetterDigit ? name.Spoken : null;
        if (known is null && data.TryGetIdiom(token, out var idiom))
        {
            known = idiom.Spoken;
        }

        if (known is not null)
        {
            return Say("I-23", "T-17.default", NormalizationKind.Initialism, piece.Start, piece.Length, known);
        }

        // T-17.1 Every capital group is a chemical element symbol (L-23) and a digit follows one (H2O, CO2, NaHCO3): a formula (I-24); a listed acronym before the digits (FIPS140) or a year word before a year (FY2027) is no formula
        var digitAt = token.AsSpan().IndexOfAnyInRange('0', '9');
        var formula = (digitAt >= 3 && data.TryGetAcronym(token[..digitAt], out _)) || IsYearCode(cue, token) ? null : DialectReadings.Formula(data, token);
        if (formula is not null)
        {
            return Say("I-24", "T-17.1", NormalizationKind.Initialism, piece.Start, piece.Length, formula);
        }

        // T-17.3 Default: letter-digit identifier (I-23): capitals spelled, digit runs by the identifier reading
        var words = WordReadings.LetterDigitWords(data, token);
        return words is null
            ? Default(cue, index, "T-17.default")
            : Say("I-23", "T-17.default", NormalizationKind.Initialism, piece.Start, piece.Length, words);
    }

    /// <summary>
    ///     T-18 Camel and Pascal case words (R27): established name, split, known word, proper-name piece, spelled piece (I-65).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Camel"/> piece.</param>
    /// <returns>The reading.</returns>
    internal static Reading CamelCase(CueContext cue, int index)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var piece = cue[index];

        // T-18.1 An established name as listed; T-18.2 otherwise the word is split before every capital that follows a lowercase letter or digit - read by CamelWords, whose pieces
        // carry T-18.3 (a known word or a listed form), T-18.4 (a proper-name piece) or T-18.5 (any other piece spelled letter by letter)
        if (DialectReadings.CamelWords(cue.Data, cue.Word(index)) is { } camel)
        {
            return Say("I-49", camel.Rule, NormalizationKind.Initialism, piece.Start, piece.Length, camel.Spoken);
        }

        return Default(cue, index, "T-18.default");
    }
}
