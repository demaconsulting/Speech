using System.Globalization;
using System.Text;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The decision table of the normalizer (stage 4 of the pipeline): for each piece, the one group of rules that applies
///     to its shape, and in that group the first rule whose cue test matches. One file, one method per group T-00 to T-18
///     of <c>data/normalization-examples/IDEAS.md</c>, mirroring that catalog one to one.
/// </summary>
/// <remarks>
///     <para>
///     <b>Reading the code.</b> Each group is a <c>private static</c> method; each rule is a short block under a comment
///     <c>// T-03.6 &lt;title&gt;</c> that returns a <see cref="Reading"/> carrying the idea that produces the words
///     (<c>I-19</c>) and the rule (<c>T-03.6</c>); the first block whose test matches decides, and the method ends in the
///     group's default (<c>T-03.default</c>). A rule tests only cues the text itself contains (a shape, a value range, a
///     cue word from <see cref="CueContext"/>), never how common a reading is, and calls an executor (a verbalizer of
///     <see cref="Verbalizers"/> or a reading helper) for the words. There is no rule engine: the order of the blocks is
///     the precedence.
///     </para>
///     <para>
///     <b>Routing.</b> <see cref="GroupOf"/> maps the shape of a piece (and, for a glued prefix, the prefix) to its group;
///     group T-02 is entered from T-01 and group T-00 from T-03, T-04 and T-05, as the catalog says. A group whose rules are
///     not written yet ends in its default, which leaves the text as written (idea <c>I-08</c>). Stateless and
///     thread-safe.
///     </para>
/// </remarks>
internal static class DecisionTable
{
    /// <summary>The characters that join dashed digit groups: a hyphen and an en dash.</summary>
    private static readonly char[] DashSeparators = ['-', '\u2013'];

    /// <summary>The cue groups whose words are ordinary words, never a letter code (<c>OF 500</c>, <c>NOT 250</c>).</summary>
    private static readonly CueGroup[] WordCueGroups =
        [CueGroup.Year, CueGroup.Quantity, CueGroup.Approximator, CueGroup.InitialismLead, CueGroup.FunctionWord, CueGroup.Pronoun];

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

        // A phone number written as several pieces, or a number with a suffix glued to it, is read as a whole before the group of its piece decides
        if (TryPhoneNumber(cue, index, out var whole) || TryGluedNumber(cue, index, out whole))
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
        return CompleteQuantity(cue, index, reading);
    }

    /// <summary>
    ///     Reads a phone number written as several pieces (<c>+1 234 567 8901</c>, <c>(234) 567 8901</c>, <c>(234)-567-8901</c>), which starts at a digit piece of any group, at a mixed piece or at the opening bracket before it.
    /// </summary>
    private static bool TryPhoneNumber(CueContext cue, int index, out Reading reading)
    {
        var shape = cue[index].Shape;
        var opening = shape == PieceShape.Punct && cue.Word(index) == "(";
        reading = default;
        return ((shape == PieceShape.Digits || opening) && TechnicalReadings.TryPhone(cue, index, out reading))
            || ((shape == PieceShape.Mixed || opening) && TechnicalReadings.TryBracketedPhone(cue, index, out reading));
    }

    /// <summary>
    ///     Reads a number with a suffix glued to it that the group of its piece does not know: a power (<c>x²</c>, <c>10^-3</c>), per mille, an inch or foot mark, an abbreviated year (<c>'77</c>) or a range with a unit (<c>10-20kg</c>).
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
        if (piece.Shape is PieceShape.Mixed or PieceShape.DigitsLetters && NumericReadings.Power(text) is { } power)
        {
            reading = Reading.Say("I-44", "T-07.7", NormalizationKind.Number, piece.Start, piece.Length, power);
        }
        else if (piece.Shape == PieceShape.Mixed && NumericReadings.PerMille(text) is { } mille)
        {
            reading = Reading.Say("I-30", "T-15.4", NormalizationKind.Number, piece.Start, piece.Length, mille);
        }
        else if (piece.Shape == PieceShape.LetterDigit && NumericReadings.AbbreviatedYear(text) is { } abbreviated)
        {
            reading = Reading.Say("I-28", "T-17.default", NormalizationKind.DateTime, piece.Start, piece.Length, abbreviated);
        }
        else if (piece.Shape == PieceShape.Mixed)
        {
            return TryLengthMark(cue, index, out reading);
        }
        else if (piece.Shape == PieceShape.DigitsLetters && piece.PrefixLength == 0)
        {
            return TryRangeUnit(cue, index, out reading);
        }

        return reading.Changes;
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
            PieceShape.Symbol => cue.SpanOf(index).IndexOfAnyExcept('-') < 0 ? 11 : 12,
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

        // T-00.4 A leading minus before the groups, a 4-digit year group that starts with 0 (0999), a dotted year-first shape
        // (a version) or a shape that is not three groups is no date: the numbers are read as written
        if (piece.PrefixLength > 0 || !TrySplitGroups(cue.SpanOf(index), out var first, out var second, out var third, out var separator))
        {
            return Reading.Leave("I-25", "T-00.4");
        }

        var yearGroup = first.Length == 4 ? first : third;
        if ((yearGroup.Length == 4 && yearGroup[0] == '0') || (first.Length == 4 && separator == '.'))
        {
            return Reading.Leave("I-25", "T-00.4");
        }

        // T-00.1 A year-first shape yyyy-mm-dd or yyyy/mm/dd with month 1 to 12 and day 1 to 31 is a date, month day year
        if (first.Length == 4)
        {
            return TryOrder(second, third, dayFirst: false, out var month, out var day)
                ? Date(cue, piece, "T-00.1", month, day, first, dayFirst: false)
                : Literal(cue, piece, "T-00.5", first, second, third, separator);
        }

        // T-00.2 Three groups with the year last (4 digits, or 2 digits when every group is zero-padded or the separator is a
        // slash): the primary order first, even for a day that does not exist (2/30/2026)
        var yearLast = third.Length == 4 || (third.Length == 2 && ((first.Length == 2 && second.Length == 2) || separator == '/'));
        if (yearLast)
        {
            var primaryDayFirst = separator == '.' || cue.DateOrder == DateFieldOrder.DayFirst;
            if (TryOrder(first, second, primaryDayFirst, out var month, out var day))
            {
                return Date(cue, piece, "T-00.2", month, day, third, primaryDayFirst);
            }

            // T-00.3 Otherwise the other order, if it is valid (12.25.2024, 25/12/2024)
            if (TryOrder(first, second, !primaryDayFirst, out month, out day))
            {
                return Date(cue, piece, "T-00.3", month, day, third, !primaryDayFirst);
            }
        }

        // T-00.5 Default: no valid order (13/13/2024, 2024-13-01) reads the numbers with the separator spoken
        return Literal(cue, piece, "T-00.5", first, second, third, separator);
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
        if (digits.Length == 8 && digits[0] != '0' && cue.PreviousIs(CueGroup.Date, index) && TryOrder(digits[4..6], digits[6..], dayFirst: false, out var month, out var day))
        {
            return Date(cue, piece, "T-04.1", month, day, digits[..4], dayFirst: false);
        }

        // T-01.1 An identifier cue (a head word, a call cue, a street, a letter code): the identifier reading of T-02. Deviation: an
        // aircraft model alone is no cue (the labels read "the 737" as a number)
        if (IsIdentifierCue(cue, index))
        {
            return IdentifierReading(cue, index);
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
            return Reading.Say("I-26", "T-01.3", NormalizationKind.DateTime, piece.Start, piece.Length, NumericReadings.MilitaryTime(digits));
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

        if (digits.Length <= NumberVerbalizer.MaxCardinalDigits && digits[0] != '0')
        {
            return Spoken(piece, "I-59", "T-01.6", Verbalizers.Cardinal(digits));
        }

        // T-01.default Digit by digit: a leading zero or more than 15 digits (I-60)
        return Spoken(piece, "I-60", "T-01.default", TechnicalReadings.SpellDigits(digits));
    }

    /// <summary>
    ///     T-02 Identifier reading of 3 or more digits (I-60, I-61): after a letter code digit by digit, a digit and a pair, N hundred or N thousand, pairs, digit by digit.
    /// </summary>
    /// <param name="digits">Three or more ASCII digits.</param>
    /// <param name="afterLetterCode">Whether a letter code directly precedes the digits (<c>SCP-2000</c>); only the hyphenated pieces know, so no rule of T-01 to T-04 passes true.</param>
    /// <returns>The words, and the rule that decided (T-02.1 to T-02.4 or <c>T-02.default</c>).</returns>
    internal static (string Words, string Rule) IdentifierDigits(ReadOnlySpan<char> digits, bool afterLetterCode)
    {
        // T-02.1 After a letter code and 4 or more digits: digit by digit (I-60)
        if (afterLetterCode && digits.Length >= 4)
        {
            return (TechnicalReadings.SpellDigits(digits), "T-02.1");
        }

        // T-02.2 Exactly 3 digits, not a round hundred: a digit and a pair; a round hundred is its cardinal (I-61). A leading zero reads digit by digit (T-02.default)
        if (digits.Length == 3 && digits[0] != '0')
        {
            return (Verbalizers.Grouped(digits), "T-02.2");
        }

        // T-02.3 Exactly 4 digits that are a round hundred "N hundred" or an exact thousand "N thousand" (I-61)
        if (digits.Length == 4 && digits[0] != '0' && digits[2..].SequenceEqual("00"))
        {
            return (Verbalizers.Grouped(digits), "T-02.3");
        }

        // T-02.4 Exactly 4 digits: pairs when neither starts with 0 and they say no more syllables than the digits (I-61); otherwise digit by digit
        if (digits.Length == 4)
        {
            var spoken = Verbalizers.FourDigitIdentifier(digits);
            return (spoken, spoken == Verbalizers.Digits(digits) ? "T-02.default" : "T-02.4");
        }

        // T-02.default Digit by digit with the zero rule (I-60)
        return (TechnicalReadings.SpellDigits(digits), "T-02.default");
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
        if (piece.PrefixLength > 1)
        {
            return Default(cue, index, "T-03.default");
        }

        var prefix = piece.PrefixLength == 1 ? cue.Text[piece.Start] : '\0';
        var groups = cue.SpanOf(index)[piece.PrefixLength..].ToString().Split('.');
        var previous = cue.Previous(index);
        var sign = SignWord(prefix);
        var versionPrefix = prefix is 'v' or 'V';

        // T-03.1 A version cue before (a leading v, a version word, a product name on L-18): a version, even if the shape is a date or an address (I-19)
        if (versionPrefix || cue.PreviousIs(CueGroup.Version, index) || IsProductBefore(cue, previous))
        {
            return Spoken(piece, "I-19", "T-03.1", (versionPrefix ? "version " : string.Empty) + TechnicalReadings.Version(groups, " point "));
        }

        // T-03.2 Sec., Section, a section sign or a citation (a letter code before two groups): a section number read with "point" (I-39)
        if (cue.PreviousIs(CueGroup.Section, index) || (groups.Length == 2 && IsLetterCode(cue, previous)))
        {
            return Spoken(piece, "I-39", "T-03.2", sign + TechnicalReadings.Version(groups, " point "));
        }

        // T-03.3 A # before: an identifier with "dot" between the groups (I-22)
        if (previous >= 0 && cue.Word(previous) == "#")
        {
            return Spoken(piece, "I-22", "T-03.3", sign + TechnicalReadings.Version(groups, " dot "));
        }

        // T-03.4 A phone shape (T-04.3), two groups only after a call cue: a phone number (I-21)
        if ((groups.Length >= 3 || cue.PreviousIs(CueGroup.Phone, index)) && TechnicalReadings.IsPhoneShape(groups, prefix))
        {
            return Spoken(piece, "I-21", "T-03.4", TechnicalReadings.Phone(groups, prefix == '+', cue.Data));
        }

        // T-03.5 h.mm before a meridiem, or after at: a clock time (I-26)
        if (IsClockTime(cue, index, groups, prefix))
        {
            return Reading.Say("I-26", "T-03.5", NormalizationKind.DateTime, piece.Start, piece.Length, NumericReadings.ClockTime(groups[0], groups[1]));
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
        if (IsThousandsGroups(groups) && previous >= 0 && cue.Word(previous) == "\u20AC")
        {
            return Spoken(piece, "I-43", "T-03.8", Verbalizers.Cardinal(string.Concat(groups)));
        }

        // T-03.9 Two groups: a version before "or later"; a batting average with a batting cue; otherwise a decimal (I-64)
        if (groups.Length == 2 && IsLaterAfter(cue, index))
        {
            return Spoken(piece, "I-19", "T-03.9", TechnicalReadings.Version(groups, " point "));
        }

        if (groups.Length == 2 && groups[0].Length == 0 && groups[1].Length == 3 && (cue.PreviousIs(CueGroup.Batting, index) || cue.NextIs(CueGroup.Batting, index)))
        {
            return Spoken(piece, "I-64", "T-03.9", Verbalizers.BattingAverage(groups[1]));
        }

        if (groups.Length == 2)
        {
            return Spoken(piece, "I-64", "T-03.9", sign + NumericReadings.Decimal(groups[0], groups[1]));
        }

        // T-03.default Five or more groups: a version (I-19)
        return Spoken(piece, "I-19", "T-03.default", sign + TechnicalReadings.Version(groups, " point "));
    }

    /// <summary>
    ///     T-04 Dashed digit groups (<c>-</c>, en dash): date, identifier, phone, SSN and ISBN, list, score, range, minus (I-21, I-22, I-25, I-34, I-36, I-44).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Dashed"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading Dashed(CueContext cue, int index)
    {
        var piece = cue[index];
        if (piece.PrefixLength > 1 || (piece.PrefixLength == 1 && cue.Text[piece.Start] is not ('-' or '+')))
        {
            return Default(cue, index, "T-04.default");
        }

        var prefix = piece.PrefixLength == 1 ? cue.Text[piece.Start] : '\0';
        var groups = cue.SpanOf(index)[piece.PrefixLength..].ToString().Split(DashSeparators);
        var shape = TechnicalReadings.ShapeOf(groups);
        var date = IsDateShaped(cue, index) ? NumericDate(cue, index) : default;
        var contiguous = cue.PreviousIs(CueGroup.Contiguous, index);

        // T-04.1 Three groups that pass the date test T-00 (yyyy-mm-dd, mm-dd-yyyy, dd-mm-yyyy): a date (I-25). Deviation: a shape with no
        // valid order falls through to the phone, SSN and identifier rules instead of saying "dash"; only the default says it
        if (date.Changes && date.RuleId != "T-00.5")
        {
            return date;
        }

        // T-04.2 A # or a singular identifier head before: an identifier with "dash" (I-22); a plural set noun before (pages) is a range
        if (prefix == '\0' && !contiguous && cue.PreviousIs(CueGroup.Identifier, index))
        {
            return Spoken(piece, "I-22", "T-04.2", TechnicalReadings.DashedGroups(groups));
        }

        // T-04.3 A listed service code, idiom or aircraft form (1-800, 10-4, 737-800), or a phone shape (3-4, 3-3-4, 1-3-3-4, +cc): a phone number (I-21)
        if (prefix == '\0' && cue.Data.TryGetIdiom(string.Join('-', groups), out var idiom))
        {
            return Spoken(piece, "I-21", "T-04.3", idiom.Spoken);
        }

        if (TechnicalReadings.IsPhoneShape(groups, prefix))
        {
            return Spoken(piece, "I-21", "T-04.3", TechnicalReadings.Phone(groups, prefix == '+', cue.Data));
        }

        // T-04.4 SSN 3-2-4, card 4-4-4-4 and ISBN groups: pauses and no dash; a ZIP+4 (5 digits, dash, 4): the zero rule and "dash" (I-22)
        if (prefix == '\0' && (shape is "324" or "4444" || TechnicalReadings.IsIsbn(groups)))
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
            var pair = DashedPair(cue, index, groups, SignWord(prefix), contiguous);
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

        return Spoken(piece, "I-22", "T-04.default", SignWord(prefix) + TechnicalReadings.DashedGroups(groups));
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

        // T-04.7 A month before: the days of the month, ordinals joined by "to"; a plural noun or "between" before, or a counted noun,
        // unit or meridiem after: a range, "through" for a contiguous set, "and" after between (I-34, Q12, R13)
        if (IsMonthBefore(cue, index) && left.Length <= 2 && right.Length <= 2)
        {
            return Spoken(piece, "I-34", "T-04.7", Verbalizers.Ordinal(left) + " to " + Verbalizers.Ordinal(right));
        }

        if (contiguous || cue.PreviousIs(CueGroup.Range, index) || IsCountedAfter(cue, index) || MeridiemAfter(cue, index))
        {
            return Spoken(piece, "I-34", "T-04.7", sign + NumericReadings.NumberPair(left, right, RangeConnector(cue, index, contiguous), contiguous));
        }

        // T-04.8 A calculation verb before: "minus" (I-44)
        if (cue.PreviousIs(CueGroup.Calculation, index))
        {
            return Spoken(piece, "I-44", "T-04.8", NumericReadings.NumberPair(left, right, "minus", contiguous: false));
        }

        // T-04.9 No cue: a range "to" when the endpoints allow it, a descending pair (9-5) and a shorthand year end (1995-97) included (I-34, R35)
        if (NumericReadings.IsRange(left, right))
        {
            return Spoken(piece, "I-34", "T-04.9", sign + NumericReadings.NumberPair(left, right, "to", contiguous: false));
        }

        return Reading.Leave("I-22", "T-04.default");
    }

    /// <summary>The characters that join the sides of a times sign: <c>x</c>, <c>X</c> and <c>×</c>.</summary>
    private static readonly char[] TimesSeparators = ['x', 'X', '\u00D7'];

    /// <summary>The exponent markers of scientific notation: <c>e</c> and <c>E</c>.</summary>
    private static readonly char[] ExponentMarkers = ['e', 'E'];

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
        if (piece.PrefixLength > 1 || (piece.PrefixLength == 1 && text[0] is not ('-' or '+')))
        {
            return Default(cue, index, "T-05.default");
        }

        var sign = SignWord(piece.PrefixLength == 1 ? text[0] : '\0');
        var groups = text[piece.PrefixLength..].Split('/');
        if (groups.Any(group => group.Length > 15))
        {
            return Reading.Leave("I-37", "T-05.default") with { Fallback = true };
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
                : Spoken(piece, "I-66", "T-05.2", sign + string.Join(" slash ", groups.Select(group => GroupWords(group))));
        }

        // A fraction that follows a whole number is a mixed number: 1 1/2 is "one and a half" (I-33)
        if (index > 0 && cue[index - 1].Shape == PieceShape.Digits && sign.Length == 0 && !cue.TouchesNext(index - 1) && IsFractionBelowOne(groups[0], groups[1]))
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
                ? Reading.Say("I-25", "T-05.3", NormalizationKind.DateTime, piece.Start, piece.Length, cue.Data.GetMonthName(month) + " " + Verbalizers.Ordinal(day.ToString(CultureInfo.InvariantCulture)))
                : Spoken(piece, "I-66", "T-05.3", pair);
        }

        // T-05.4 A price cue (but not "for") and a sixpence shape (2/6): old money (I-29)
        var before = cue.Previous(index);
        if (plain && right == "6" && left.Length <= 3 && CueBefore(cue, index, CueGroup.PriceVerb) && !(before >= 0 && cue.Word(before).Equals("for", StringComparison.OrdinalIgnoreCase)) && !NextWordIs(cue, index, "of"))
        {
            return Spoken(piece, "I-29", "T-05.4", Shillings(left));
        }

        // T-05.5 A counter or identifier head before, a counter noun after (Slide 3/10): "of" (I-37). Deviation: before the fraction test, so Part 2/3 of the series is "two of three"
        if (plain && (cue.PreviousIs(CueGroup.Counter, index) || cue.PreviousIs(CueGroup.Identifier, index) || cue.NextIs(CueGroup.Counter, index)))
        {
            return Spoken(piece, "I-37", "T-05.5", NumericReadings.Amount(left) + " of " + NumericReadings.Amount(right));
        }

        // T-05.6 A rating, test or score word within three words before (she passed 0/5 of the tests): "out of" (I-37). Deviation: before the fraction test
        if (sign.Length == 0 && (WithinBefore(cue, index, CueGroup.Rating) || ScoreNounBefore(cue, index)))
        {
            return Spoken(piece, "I-37", "T-05.6", NumericReadings.Amount(left) + " out of " + NumericReadings.Amount(right));
        }

        // T-05.7 A blood pressure cue (BP, pressure, mmHg): "over", each number as an identifier reading (I-37)
        if (plain && (cue.NextIs(CueGroup.BloodPressure, index) || CueBefore(cue, index, CueGroup.BloodPressure)))
        {
            return Spoken(piece, "I-37", "T-05.7", TechnicalReadings.DashedComponent(left) + " over " + TechnicalReadings.DashedComponent(right));
        }

        // T-05.8 `of` after the pair, or a container or unit after it: a fraction (I-33)
        if (digits && (NextWordIs(cue, index, "of") || cue.NextIs(CueGroup.Container, index) || (index + 1 < cue.Count && FindUnit(cue, index, index + 1, cue.Word(index + 1)) is not null)))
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
        if (sign.Length == 0 && (!digits || cue.PreviousIs(CueGroup.Quantity, index) || PluralNounAfter(cue, index)))
        {
            return Spoken(piece, "I-37", "T-05.11", NumericReadings.Amount(left) + " out of " + NumericReadings.Amount(right));
        }

        // T-05.12 A ratio, odds or scale cue, odds written "to win", or a score cue: "to" (I-35, I-36)
        if (sign.Length == 0 && (CueBefore(cue, index, CueGroup.Ratio) || cue.NextIs(CueGroup.Ratio, index) || WithinBefore(cue, index, CueGroup.Score) || (NextWordIs(cue, index, "to") && index + 2 < cue.Count && cue.Word(index + 2) == "win")))
        {
            return Spoken(piece, "I-35", "T-05.12", NumericReadings.Amount(left) + " to " + NumericReadings.Amount(right));
        }

        // T-05.13 Two numbers like a blood pressure reading (140/90): "over" (I-37)
        if (plain && IsPressureLike(left, right))
        {
            return Spoken(piece, "I-37", "T-05.13", TechnicalReadings.DashedComponent(left) + " over " + TechnicalReadings.DashedComponent(right));
        }

        // T-05.default A fraction, named when the denominator is on L-14 (I-33)
        return digits
            ? Spoken(piece, "I-33", "T-05.default", sign + NumericReadings.Fraction(left, right, cue.Data))
            : Spoken(piece, "I-66", "T-05.default", pair);
    }

    /// <summary>
    ///     Tells whether a date cue stands before a numeric pair: a date word (also through a joining word or a copula), a weekday or month,
    ///     a clock time after, or an earlier date of a list (<c>on 1/2, 2/3 and 3/4</c>).
    /// </summary>
    private static bool HasDateCue(CueContext cue, int index)
    {
        var at = index;
        for (var hop = 0; hop < 4 && at >= 0; hop++)
        {
            var before = SkipBefore(cue, at, 1);
            if (CueBefore(cue, at, CueGroup.Date)
                || (before >= 0 && cue.Data.TryGetCalendar(cue.Word(before), out _))
                || (at + 2 < cue.Count && cue.Word(at + 1) is "at" or "@" && cue[at + 2].Shape == PieceShape.Colon))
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
    private static int PreviousSlashItem(CueContext cue, int index)
    {
        var before = index - 1;
        if (before >= 0 && cue.Word(before) is "and" or "or")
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
    ///     Tells whether a cue word stands before a piece directly, after a copula (<c>the odds were 2/1</c>) or after a joining word (<c>moved to 12/11</c>).
    /// </summary>
    private static bool CueBefore(CueContext cue, int index, CueGroup group)
    {
        var previous = cue.Previous(index);
        return cue.PreviousIs(group, index)
            || IsCopulaCue(cue, index, group)
            || (previous >= 0 && cue.IsCue(CueGroup.FunctionWord, previous, CuePosition.Either) && cue.PreviousIs(group, previous));
    }

    /// <summary>
    ///     Tells whether a cue word stands within the three words before a piece.
    /// </summary>
    private static bool WithinBefore(CueContext cue, int index, CueGroup group)
    {
        var at = index;
        for (var hop = 0; hop < 3 && at >= 0; hop++)
        {
            if (cue.PreviousIs(group, at))
            {
                return true;
            }

            at = cue.Previous(at);
        }

        return false;
    }

    /// <summary>
    ///     Tells whether the word after a piece is a given word, in any case.
    /// </summary>
    private static bool NextWordIs(CueContext cue, int index, string word) =>
        index + 1 < cue.Count && cue.Word(index + 1).Equals(word, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Tells whether a plural noun that is no container or unit follows a piece (<c>3/4 jobs</c>).
    /// </summary>
    private static bool PluralNounAfter(CueContext cue, int index)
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
    ///     Tells whether two numbers look like a blood pressure reading: the first from 70 to 260, the second from 40 to 140 and smaller.
    /// </summary>
    private static bool IsPressureLike(string left, string right) =>
        left.Length is 2 or 3 && right.Length is 2 or 3
        && int.Parse(left, CultureInfo.InvariantCulture) is >= 70 and <= 260
        && int.Parse(right, CultureInfo.InvariantCulture) is >= 40 and <= 140
        && int.Parse(left, CultureInfo.InvariantCulture) > int.Parse(right, CultureInfo.InvariantCulture);

    /// <summary>
    ///     Tells whether two plain numbers are a fraction smaller than one (<c>1/2</c>, <c>3/4</c>).
    /// </summary>
    private static bool IsFractionBelowOne(string numerator, string denominator) =>
        numerator.Length is >= 1 and <= 9 && denominator.Length is >= 1 and <= 9 && numerator.All(char.IsAsciiDigit) && denominator.All(char.IsAsciiDigit)
        && long.Parse(numerator, CultureInfo.InvariantCulture) < long.Parse(denominator, CultureInfo.InvariantCulture);

    /// <summary>
    ///     Reads old British money written <c>s/6</c> (I-29, Q25): <c>12/6</c> is "twelve shillings and sixpence".
    /// </summary>
    private static string Shillings(string shillings) =>
        Verbalizers.Cardinal(shillings) + (shillings.TrimStart('0') == "1" ? " shilling" : " shillings") + " and sixpence";

    /// <summary>
    ///     Tells whether two plain numbers of two digits make a hundred (<c>70/30</c>).
    /// </summary>
    private static bool IsSplitOfHundred(string left, string right) =>
        left.Length == 2 && right.Length == 2 && int.Parse(left, CultureInfo.InvariantCulture) + int.Parse(right, CultureInfo.InvariantCulture) == 100;

    /// <summary>
    ///     Tells whether the word score, scored or scores stands within three words before a piece (<c>Scored 6/8</c>): a rating, not a game score.
    /// </summary>
    private static bool ScoreNounBefore(CueContext cue, int index)
    {
        var at = cue.Previous(index);
        for (var hop = 0; hop < 3 && at >= 0; hop++)
        {
            if (cue.Word(at).StartsWith("score", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            at = cue.Previous(at);
        }

        return false;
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
        if (piece.PrefixLength > 1 || (piece.PrefixLength == 1 && text[0] is not ('-' or '+')))
        {
            return Default(cue, index, "T-06.default");
        }

        var sign = SignWord(piece.PrefixLength == 1 ? text[0] : '\0');
        var groups = text[piece.PrefixLength..].Split(':');
        if (groups.Any(group => group.Length > 15))
        {
            return Reading.Leave("I-66", "T-06.default") with { Fallback = true };
        }

        var clock = TryClock(groups, out var clockWords);

        // T-06.1 A duration cue and three groups: counted hours, minutes and seconds (I-27, R26)
        if (groups.Length == 3 && sign.Length == 0 && (CueBefore(cue, index, CueGroup.Duration) || cue.NextIs(CueGroup.Duration, index)))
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
            return Spoken(piece, "I-39", "T-06.3", TechnicalReadings.DashedComponent(groups[0]) + " " + TechnicalReadings.DashedComponent(groups[1]));
        }

        // T-06.4 Hour 0 to 24 and a two-digit minute 0 to 59: a clock time; a time of day with seconds reads "and ss seconds" (I-26, R26)
        if (clock)
        {
            var noon = NextWordIs(cue, index, "noon") && groups[1] == "00" && groups.Length == 2;
            return Timed(piece, "I-26", "T-06.4", sign + (noon ? Verbalizers.Cardinal(groups[0]) : clockWords));
        }

        // T-06.default Numbers with "colon" (I-66)
        return Spoken(piece, "I-66", "T-06.default", sign + string.Join(" colon ", groups.Select(group => GroupWords(group))));
    }

    /// <summary>
    ///     Finds the word a ratio, aspect or score cue puts between the numbers of a colon pair, and the idea that says it.
    /// </summary>
    /// <returns><c>by</c> or <c>to</c>, or <see langword="null"/> when the pair is no ratio or score.</returns>
    private static (string Word, string Idea)? ColonConnector(CueContext cue, int index, string text, bool clock)
    {
        if (NextWordIs(cue, index, "aspect"))
        {
            return ("by", "I-35");
        }

        if (CueBefore(cue, index, CueGroup.Ratio) || cue.NextIs(CueGroup.Ratio, index))
        {
            return ("to", "I-35");
        }

        // A clock-shaped pair is a score only right after a score word; any other pair is one within three words
        if (cue.PreviousIs(CueGroup.Score, index) || (!clock && WithinBefore(cue, index, CueGroup.Score)))
        {
            return ("to", "I-36");
        }

        return text is "16:9" or "4:3" or "21:9" ? ("by", "I-35") : null;
    }

    /// <summary>
    ///     Tells whether colon groups are a time of day and reads it.
    /// </summary>
    /// <param name="groups">The two or three groups.</param>
    /// <param name="words">The words of the time; empty when the groups are no time.</param>
    /// <returns><see langword="true"/> for an hour of 1 or 2 digits up to 24 and minutes and seconds of two digits up to 59.</returns>
    private static bool TryClock(string[] groups, out string words)
    {
        words = string.Empty;
        var valid = groups.Length is 2 or 3 && groups.All(group => group.Length > 0 && group.All(char.IsAsciiDigit))
            && groups[0].Length <= 2 && int.Parse(groups[0], CultureInfo.InvariantCulture) <= 24
            && groups.Skip(1).All(group => group.Length == 2 && group[0] <= '5');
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
    ///     T-07 <c>x</c>, <c>×</c>, <c>^</c> and exponents: times, variable, by, idiom, squared (I-35, I-37, I-44, I-45).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a times sign between numbers, or of a <see cref="PieceShape.Times"/>, <see cref="PieceShape.Power"/>, <see cref="PieceShape.Scientific"/> or number-and-<c>x</c> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading TimesAndExponents(CueContext cue, int index)
    {
        var piece = cue[index];
        var text = cue.Word(index);
        if (piece.Shape is PieceShape.Word or PieceShape.Symbol)
        {
            return Multiply(cue, index);
        }

        if (piece.PrefixLength > 1 || (piece.PrefixLength == 1 && text[0] is not ('-' or '+')) || text.Length - piece.PrefixLength > 40)
        {
            return Default(cue, index, "T-07.default");
        }

        var sign = SignWord(piece.PrefixLength == 1 ? text[0] : '\0');
        var body = text[piece.PrefixLength..];

        // T-07.7 `^` is an exponent, a digit, `e` and a digit "times ten to the" (I-44, R18, R30)
        if (piece.Shape == PieceShape.Power && body.Split('^') is [var value, var exponent] && exponent.Length <= 15)
        {
            return Spoken(piece, "I-44", "T-07.7", sign + NumericReadings.Power(value, exponent));
        }

        if (piece.Shape == PieceShape.Scientific && body.Split(ExponentMarkers) is [var mantissa, var power] && power.Length <= 16 && mantissa.Length <= 40)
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
        var sized = cue.NextIs(CueGroup.DimensionNoun, index) || cue.NextIs(CueGroup.Dimension, index) || (index + 1 < cue.Count && FindUnit(cue, index, index + 1, cue.Word(index + 1)) is not null);

        // T-07.5 A fixed idiom: its spoken form (I-37)
        if (!sized && cue.Data.TryGetIdiom(body, out var idiom))
        {
            return Spoken(piece, "I-37", "T-07.5", idiom.Spoken);
        }

        // T-07.6 An `=` after the pair: "times" (I-45); T-07.8 default: "by" (I-35)
        var times = NextWordIs(cue, index, "=");
        return Spoken(piece, times ? "I-45" : "I-35", times ? "T-07.6" : "T-07.8", sign + string.Join(times ? " times " : " by ", sides.Select(side => NumericReadings.Side(side))));
    }

    /// <summary>
    ///     T-07 for a spaced <c>x</c> or <c>×</c> between numbers: "times" before a power of ten, after money, with an <c>=</c> after the pair, with a counted noun
    ///     before or nothing after (<c>3 x 4 = 12</c>), otherwise "by" (<c>5 m x 5 m</c>, <c>2 x 4</c>) (I-35, I-44, I-45).
    /// </summary>
    private static Reading Multiply(CueContext cue, int index)
    {
        var piece = cue[index];
        var before = index - 1;
        var after = index + 1;
        var times = after >= cue.Count || cue[after].Shape == PieceShape.Punct
            || cue[after].Shape == PieceShape.Power
            || cue[before].PrefixLength > 0 || cue[after].PrefixLength > 0
            || EqualsAfter(cue, index)
            || (cue[before].Shape == PieceShape.Word && cue.Data.GetUnits(cue.Word(before)).Count == 0);
        return Reading.Say(times ? "I-45" : "I-35", times ? "T-07.6" : "T-07.8", NormalizationKind.Symbol, piece.Start, piece.Length, times ? "times" : "by");
    }

    /// <summary>
    ///     Tells whether an equals sign follows the pair a times sign joins (<c>3 x 4 = 12</c>).
    /// </summary>
    private static bool EqualsAfter(CueContext cue, int index)
    {
        for (var at = index + 2; at <= index + 5 && at < cue.Count && cue[at].Shape != PieceShape.Punct; at++)
        {
            if (cue.Word(at) == "=")
            {
                return true;
            }
        }

        return false;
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
        var text = cue.Word(index);
        if (piece.PrefixLength > 1 || (piece.PrefixLength == 1 && text[0] is not ('-' or '+')))
        {
            return Default(cue, index, "T-08.default");
        }

        var sign = SignWord(piece.PrefixLength == 1 ? text[0] : '\0');
        var body = text[piece.PrefixLength..];
        var split = 0;
        while (split < body.Length && (char.IsAsciiDigit(body[split]) || (body[split] is '.' or ',' or ':' && split + 1 < body.Length && char.IsAsciiDigit(body[split + 1]))))
        {
            split++;
        }

        var number = body[..split];
        var suffix = body[split..];
        var digits = number.Replace(",", string.Empty, StringComparison.Ordinal);
        var whole = digits.Length > 0 && digits.All(char.IsAsciiDigit) && digits.Length <= NumberVerbalizer.MaxCardinalDigits;
        var plain = IsPlainAmount(number);
        var letters = suffix.Length > 0 && suffix.All(char.IsAsciiLetter);

        // T-08.0 Counted units in a row (5h 30m 15s): a duration (I-27, Q35)
        if (sign.Length == 0 && TryDuration(cue, index, out var duration))
        {
            return duration;
        }

        // T-08.1 An identifier head before: the letter stays a letter (I-23)
        if (sign.Length == 0 && whole && digits == number && letters && suffix.Length <= 3 && (cue.PreviousIs(CueGroup.LetterHead, index) || cue.PreviousIs(CueGroup.Identifier, index)))
        {
            return Spoken(piece, "I-23", "T-08.1", TechnicalReadings.DashedComponent(number) + " " + Verbalizers.Letters(suffix));
        }

        // T-08.2 A listed name (3D, 4K, 401k) or a K that names a race or a display: the letter stays (I-23, I-32)
        if (sign.Length == 0 && cue.Data.TryGetNameToken(body, out var token) && token.Kind == NameTokenKind.LetterDigit)
        {
            return Spoken(piece, "I-23", "T-08.2", token.Spoken);
        }

        if (sign.Length == 0 && cue.Data.TryGetIdiom(body, out var named) && named.Kind == IdiomKind.Name)
        {
            return Spoken(piece, "I-23", "T-08.2", named.Spoken);
        }

        if (suffix is "K" or "k" && plain && (KNameAfter(cue, index) || RunBefore(cue, index)))
        {
            return Spoken(piece, "I-32", "T-08.2", sign + NumericReadings.Amount(number) + " K");
        }

        // T-08.3 An ordinal suffix after a number with separators (1,000th): an ordinal (I-40)
        if (whole && suffix.Length == 2 && IsOrdinalSuffix(suffix))
        {
            return Spoken(piece, "I-40", "T-08.3", sign + Verbalizers.Ordinal(digits));
        }

        // T-08.4 A meridiem, Z or zone after an hour or a clock time: a time of day (I-26)
        if (sign.Length == 0 && TryTimeSuffix(cue, number, suffix, out var time, out var consumed))
        {
            return Reading.Say("I-26", "T-08.4", NormalizationKind.DateTime, piece.Start, number.Length + (consumed ? suffix.Length : 0), time);
        }

        // T-08.5 m, M, B, K and the other magnitude letters: thousand, million or billion unless the context makes the letter a unit (I-32, R1, R2)
        var magnitude = MagnitudeWord(suffix);
        if (magnitude is not null && plain && (FindUnit(cue, index, index, suffix)?.LetterCue is null) && (suffix != "m" || IsCountedAfter(cue, index)))
        {
            NumericReadings.SplitAmount(number, european: false, out var wholeDigits, out var fraction);
            return Spoken(piece, "I-32", "T-08.5", sign + NumericReadings.Magnitude(wholeDigits, fraction, magnitude));
        }

        // T-08.6 s after a number (R29): seconds after a time cue or a decimal, otherwise the plural of the number (I-31, I-55)
        if (suffix == "s" && plain)
        {
            if (CueBefore(cue, index, CueGroup.Elapsed) || number.Contains('.', StringComparison.Ordinal))
            {
                return Reading.Say("I-31", "T-08.6", NormalizationKind.Unit, piece.Start, piece.Length, sign + NumericReadings.Amount(number) + (number == "1" ? " second" : " seconds"));
            }

            return Spoken(piece, "I-55", "T-08.6", sign + NumericReadings.PluralNumber(digits));
        }

        // T-08.7 A unit letter before a noun it cannot measure is a label (3d printer); g beside a force word is G (I-23)
        if (whole && suffix.Length == 1 && letters && (cue.NextIs(CueGroup.LabelNoun, index) || (suffix == "g" && (cue.PreviousIs(CueGroup.Force, index) || cue.NextIs(CueGroup.Force, index)))))
        {
            return Spoken(piece, "I-23", "T-08.7", sign + NumericReadings.Amount(number) + " " + Verbalizers.Letters(suffix));
        }

        // T-08.8 A listed unit symbol (I-31); d with no duration cue is the ordinal suffix of 22d (I-40)
        if (plain && FindUnit(cue, index, index, suffix) is { } unit)
        {
            var name = Verbalizers.Unit(unit, number, NounFollows(cue, index, index));
            return Reading.Say("I-31", "T-08.8", NormalizationKind.Unit, piece.Start, piece.Length, sign + NumericReadings.Amount(number) + " " + name);
        }

        if (whole && suffix == "d")
        {
            return Spoken(piece, "I-40", "T-08.8", sign + Verbalizers.Ordinal(digits));
        }

        // T-08.default A whole number and one to three capital letters is an identifier and its letters (12B); anything else stays as written (I-23)
        if (sign.Length == 0 && whole && digits == number && letters && suffix.Length <= 3 && (suffix.Length == 1 || suffix.All(char.IsAsciiLetterUpper)))
        {
            return Spoken(piece, "I-23", "T-08.default", TechnicalReadings.DashedComponent(number) + " " + Verbalizers.Letters(suffix));
        }

        return Default(cue, index, "T-08.default");
    }

    /// <summary>
    ///     Reads counted units written one after the other (<c>1d 4h 2m</c>): "one day, four hours and two minutes" (I-27, Q35).
    /// </summary>
    private static bool TryDuration(CueContext cue, int index, out Reading reading)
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
    ///     Reads a time of day glued to its meridiem, <c>Z</c> or zone (<c>5pm</c>, <c>5:30PM</c>, <c>18:03Z</c>, <c>9:30ET</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="number">The hour or clock time before the suffix.</param>
    /// <param name="suffix">The letters after it.</param>
    /// <param name="words">The words of the time and the suffix, or of the time alone when the suffix stays as written.</param>
    /// <param name="consumed">Whether the words include the suffix.</param>
    /// <returns><see langword="true"/> for an hour with a meridiem or a clock time with any suffix.</returns>
    private static bool TryTimeSuffix(CueContext cue, string number, string suffix, out string words, out bool consumed)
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

        if (time is null)
        {
            return false;
        }

        if (cue.Data.TryGetZone(suffix, out var zone) && zone.Kind == ZoneKind.Meridiem)
        {
            words = time + " " + zone.Spoken;
        }
        else if (suffix == "Z")
        {
            words = time + " Zulu";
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
    ///     Tells whether a K stands before a noun that keeps the letter (<c>5K race</c>, <c>4K display</c>).
    /// </summary>
    private static bool KNameAfter(CueContext cue, int index)
    {
        var next = cue.Next(index);
        return next >= 0 && cue.Data.TryGetNameToken(cue.Word(next), out var token) && token.Kind == NameTokenKind.KName;
    }

    /// <summary>
    ///     Tells whether a running word stands within three words before a piece (<c>ran the 10K</c>, <c>the race is 10K long</c>).
    /// </summary>
    private static bool RunBefore(CueContext cue, int index)
    {
        var at = cue.Previous(index);
        for (var hop = 0; hop < 3 && at >= 0; hop++)
        {
            if (cue.Word(at) is "ran" or "run" or "running" or "race" or "marathon")
            {
                return true;
            }

            at = cue.Previous(at);
        }

        return false;
    }

    /// <summary>
    ///     Gets the magnitude word a letter suffix stands for.
    /// </summary>
    /// <returns><c>thousand</c>, <c>million</c> or <c>billion</c>, or <see langword="null"/> for any other suffix.</returns>
    private static string? MagnitudeWord(string suffix) => suffix switch
    {
        "k" or "K" => "thousand",
        "m" or "M" or "mn" or "MM" => "million",
        "b" or "B" or "bn" => "billion",
        _ => null,
    };

    /// <summary>
    ///     Tells whether letters are an ordinal suffix (<c>st</c>, <c>nd</c>, <c>rd</c>, <c>th</c>), in any case.
    /// </summary>
    private static bool IsOrdinalSuffix(string suffix) =>
        suffix.Equals("st", StringComparison.OrdinalIgnoreCase) || suffix.Equals("nd", StringComparison.OrdinalIgnoreCase)
        || suffix.Equals("rd", StringComparison.OrdinalIgnoreCase) || suffix.Equals("th", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Tells whether text is a number with comma thousands separators and at most one decimal point, which <see cref="NumericReadings.Amount"/> reads.
    /// </summary>
    private static bool IsPlainAmount(string text) =>
        text.Length > 0 && text.Count(c => c == '.') <= 1 && text.All(c => char.IsAsciiDigit(c) || c is '.' or ',')
        && char.IsAsciiDigit(text[^1]) && text.Any(char.IsAsciiDigit) && !text.Contains(",,", StringComparison.Ordinal);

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
            return DayFirstDate(cue, index);
        }

        // The month word only reads as a date with a day number after it (and a touching period of an abbreviation between them)
        var day = DayAfterMonth(cue, index);
        if (day < 0 || !IsDayNumber(cue, day))
        {
            return Default(cue, index, "T-13.default");
        }

        // T-13.2 A sentence boundary between the month word and the number: no date, the number starts the next sentence
        // (the period of a listed abbreviation, Jan. 5, is no boundary; the labels read May. 5 as one, May has no abbreviation form)
        if (cue.StartsSentence(day) && !(day > index + 1 && cue.Data.TryGetCalendar(cue.Word(index) + ".", out _)))
        {
            return Reading.Leave("I-13", "T-13.2");
        }

        var name = MonthName(cue, index);
        var period = day > index + 1;
        var length = (period ? cue[index + 1].End : piece.End) - piece.Start;
        var role = period ? AbbreviationRole.Prefix : (AbbreviationRole?)null;
        var periodEnd = period ? cue[index + 1].End : -1;
        var dayValue = DayOf(cue, day);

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

        // T-13.5 Default: the word
        return Default(cue, index, "T-13.default");
    }

    /// <summary>
    ///     T-13.3 for a day number before a month word (<c>5 Jan.</c>, <c>15th March</c>): "the fifth of January" (I-25, Q4).
    /// </summary>
    private static Reading DayFirstDate(CueContext cue, int index)
    {
        var piece = cue[index];
        var month = index + 1;
        var abbreviation = cue.TouchesNext(month) && month + 1 < cue.Count && cue[month + 1].Shape == PieceShape.Punct && cue.Word(month + 1) == "."
            && cue.Data.TryGetCalendar(cue.Word(month) + ".", out _);
        var end = abbreviation ? cue[month + 1].End : cue[month].End;
        var the = index > 0 && cue.Word(index - 1).Equals("the", StringComparison.OrdinalIgnoreCase) ? string.Empty : "the ";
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
    private static string MonthName(CueContext cue, int index)
    {
        var name = cue.Data.TryGetCalendar(cue.Word(index), out var entry) ? cue.Data.GetMonthName(entry.Number) : cue.Word(index);
        return cue[index].Shape == PieceShape.Capitals && index > 0 && cue[index - 1].Shape == PieceShape.Capitals ? name.ToUpperInvariant() : name;
    }

    /// <summary>
    ///     Finds the piece after a month word, looking through the period of an abbreviation that touches it.
    /// </summary>
    /// <returns>The index of the piece, or -1 when the text ends.</returns>
    private static int DayAfterMonth(CueContext cue, int index)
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
    private static bool IsDayBeforeMonth(CueContext cue, int index)
    {
        var next = index + 1;
        var day = DayOf(cue, index);
        return cue[index].PrefixLength == 0 && day is >= 1 and <= 31 && next < cue.Count && cue[next].Shape is PieceShape.Word or PieceShape.Capitals
            && !cue.StartsSentence(next) && cue.Data.TryGetCalendar(cue.Word(next), out var entry) && entry.Kind == CalendarKind.Month;
    }

    /// <summary>
    ///     Gets the leading digits of a day number piece (<c>5</c> of <c>5th</c>).
    /// </summary>
    private static ReadOnlySpan<char> DayDigits(CueContext cue, int index)
    {
        var span = cue.SpanOf(index);
        var length = 0;
        while (length < span.Length && char.IsAsciiDigit(span[length]))
        {
            length++;
        }

        return span[..length];
    }

    /// <summary>
    ///     Gets the day number of a piece that starts with one or two digits.
    /// </summary>
    /// <returns>The day, or 0 when the piece does not start with one or two digits.</returns>
    private static int DayOf(CueContext cue, int index)
    {
        var digits = DayDigits(cue, index);
        return digits.Length is 1 or 2 && cue[index].Shape is PieceShape.Digits or PieceShape.Ordinal ? int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture) : 0;
    }

    /// <summary>
    ///     Routes the numeric pieces whose group the shape and the glued prefix alone do not tell: a sign and a currency sign, a day before a month,
    ///     a month in capitals, a times sign between numbers, a number glued to <c>x</c>, a currency sign next to a number.
    /// </summary>
    /// <returns>The group 7, 13 or 15, or 0 when the shape decides.</returns>
    private static int SpecialGroupOf(CueContext cue, int index)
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
            case PieceShape.DigitsLetters when cue.SpanOf(index)[^1] is 'x' or 'X' or '\u00D7' && char.IsAsciiDigit(cue.SpanOf(index)[^2]):
                return 7;
            default:
                return piece.PrefixLength == 2 && cue.SpanOf(index)[0] is '-' or '+' && IsCurrencySign(cue.SpanOf(index)[1]) ? 15 : 0;
        }
    }

    /// <summary>
    ///     Tells whether a spaced <c>x</c> or <c>×</c> stands between two quantities: a number, or a unit or noun after a number, before it and a number after it.
    /// </summary>
    private static bool IsMultiplyBetween(CueContext cue, int index)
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
    private static bool IsQuantityPiece(CueContext cue, int index) =>
        cue[index].Shape is PieceShape.Digits or PieceShape.Number or PieceShape.Dotted or PieceShape.Slash or PieceShape.NumericMixed or PieceShape.DigitsLetters or PieceShape.Power;

    /// <summary>
    ///     Tells whether a character is the sign of a currency the data lists with a single character.
    /// </summary>
    private static bool IsCurrencySign(char c) => c is '$' or '\u00A3' or '\u20AC' or '\u00A5' or '\u20B9';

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

        // T-15.default A vulgar fraction glyph or fraction slash, alone or after a whole number: the fraction (I-33); a glyph before a cup or spoon says "of a" (the labels)
        if (piece.Shape is PieceShape.Symbol or PieceShape.Mixed)
        {
            var afterWhole = index > 0 && cue[index - 1].Shape == PieceShape.Digits && cue[index - 1].PrefixLength == 0 && cue[index - 1].Length <= 3;
            if (NumericReadings.Vulgar(text, cue.Data, afterWhole) is { } vulgar)
            {
                var spoon = !afterWhole && index + 1 < cue.Count && cue.Word(index + 1) is "cup" or "teaspoon" or "tablespoon";
                return Spoken(piece, "I-33", "T-15.default", spoon ? vulgar + " of a" : vulgar);
            }
        }

        // T-15.2 A currency sign standing alone before a number (£ 4) or glued behind the digits (5$): currency (I-29)
        if (piece.Shape == PieceShape.Symbol)
        {
            return SignBeforeNumber(cue, index);
        }

        if (piece.Shape == PieceShape.Mixed)
        {
            return CurrencyAmount(cue, index, text[^1], string.Empty, text[..^1]);
        }

        var prefix = piece.PrefixLength;
        var signChar = prefix > 0 && text[0] is '-' or '+' ? text[0] : '\0';
        var currencyChar = prefix > 0 && IsCurrencySign(text[prefix - 1]) ? text[prefix - 1] : '\0';
        var version = prefix == 1 && text[0] is 'v' or 'V';
        if (prefix > 0 && signChar == '\0' && currencyChar == '\0' && !version)
        {
            return Default(cue, index, "T-15.default");
        }

        var sign = SignWord(signChar);
        var body = text[prefix..];

        // T-15.2 A currency sign before the number: currency, with a magnitude letter or word, or a range (I-29, I-32, Q34)
        if (currencyChar != '\0')
        {
            return CurrencyAmount(cue, index, currencyChar, sign, body);
        }

        // T-15.4 A percent sign glued to the number (I-30)
        if (piece.Shape == PieceShape.Percent)
        {
            return PercentReading(cue, index, sign, body[..^1]);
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
            return digits.TrimStart('0').Length > NumberVerbalizer.MaxCardinalDigits
                ? Reading.Leave("I-40", "T-15.default") with { Fallback = true }
                : Spoken(piece, "I-40", "T-15.default", sign + Verbalizers.Ordinal(digits));
        }

        return Spoken(piece, "I-43", "T-15.default", sign + (version ? "version " : string.Empty) + NumericReadings.Amount(body));
    }

    /// <summary>
    ///     Reads a percent piece (I-30): the number or range or fraction before the sign, then "percent"; a range <c>A% to B%</c> says it once at the end unless <c>from</c> is before it.
    /// </summary>
    private static Reading PercentReading(CueContext cue, int index, string sign, string number)
    {
        var piece = cue[index];
        var dash = number.IndexOfAny(DashSeparators);
        var slash = number.IndexOf('/', StringComparison.Ordinal);
        var parts = number.Split(DashSeparators);
        string? words = null;
        if (dash > 0 && parts.Length == 2 && parts.All(IsPlainAmount))
        {
            words = NumericReadings.Amount(parts[0]) + " to " + NumericReadings.Amount(parts[1]);
        }
        else if (slash > 0 && number[..slash].All(char.IsAsciiDigit) && number[(slash + 1)..].All(char.IsAsciiDigit))
        {
            words = NumericReadings.Fraction(number.AsSpan(0, slash), number.AsSpan(slash + 1), cue.Data);
        }
        else if (IsPlainAmount(number))
        {
            words = NumericReadings.Amount(number);
        }

        if (words is null)
        {
            return Reading.Leave("I-30", "T-15.4") with { Fallback = true };
        }

        // The percent sign of the first of two percentages is left to the second (97% to 99% is "ninety seven to ninety nine percent")
        var before = cue.Previous(index);
        var fromBefore = before >= 0 && cue.Word(before) is "from" or "between" or "From" or "Between";
        var range = index + 2 < cue.Count && cue.Word(index + 1) == "to" && cue[index + 2].Shape == PieceShape.Percent && !fromBefore;
        return Spoken(piece, "I-30", "T-15.4", sign + words + (range ? string.Empty : " percent"));
    }

    /// <summary>
    ///     Reads a currency amount glued to its sign (I-29, I-32, Q25, Q34, R17): <c>$5.50</c>, <c>€1.200,50</c>, <c>$5M</c>, <c>$5 million</c>, <c>$5-10</c>.
    /// </summary>
    private static Reading CurrencyAmount(CueContext cue, int index, char signChar, string sign, string body)
    {
        var piece = cue[index];
        if (!cue.Data.TryGetCurrency(signChar.ToString(), out var currency) || body.Length == 0 || body.Length > 60)
        {
            return Default(cue, index, "T-15.default");
        }

        // A range after the sign says the currency once at the end: $5-10 is "five to ten dollars" (Q34)
        var dash = body.IndexOfAny(DashSeparators);
        if (piece.Shape == PieceShape.Dashed && dash > 0 && IsPlainAmount(body[..dash]) && IsPlainAmount(body[(dash + 1)..]))
        {
            return AmountRange(cue, index, currency, sign + NumericReadings.Amount(body.AsSpan(0, dash)) + " to " + NumericReadings.Amount(body.AsSpan(dash + 1)));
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
            return Reading.Leave("I-29", "T-15.2") with { Fallback = true };
        }

        NumericReadings.SplitAmount(number, european, out var whole, out var fraction);
        if (whole.Length > NumberVerbalizer.MaxCardinalDigits)
        {
            return Reading.Leave("I-29", "T-15.2") with { Fallback = true };
        }

        // A comma that is no thousands separator is read as written: $1,23 is "one comma two three dollars" (Q19)
        if (piece.Shape == PieceShape.NumericMixed && !european)
        {
            return Reading.Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, sign + MixedNumberWords(number) + " " + currency.MajorPlural);
        }

        var magnitude = MagnitudeWord(letters);
        if (magnitude is not null)
        {
            return Reading.Say("I-32", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, sign + NumericReadings.Magnitude(whole, fraction, magnitude) + " " + currency.MajorPlural);
        }

        // A unit after a slash is "per" and its name ($25/hr is "twenty five dollars per hour"); other letters after the amount stay as written: $5X is "five dollars X"
        if (letters.Length > 0)
        {
            var per = PerUnit(cue, letters);
            return Reading.Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, per.Length == 0 ? piece.PrefixLength + number.Length : piece.Length, sign + NumericReadings.Money(currency, whole, fraction) + per);
        }

        // A magnitude word after the number: the currency name follows it ($5 million is "five million dollars")
        var next = index + 1;
        if (next < cue.Count && cue[next].Shape == PieceShape.Word && cue.IsCue(CueGroup.Magnitude, next, CuePosition.After))
        {
            var spans = new[]
            {
                new ReadSpan(piece.Start, piece.Length, sign + NumericReadings.Amount(number), NormalizationKind.Number),
                new ReadSpan(cue[next].Start, cue[next].Length, (MagnitudeWord(cue.Word(next)) ?? cue.Word(next).ToLowerInvariant()) + " " + currency.MajorPlural, NormalizationKind.Currency),
            };
            return new Reading("I-32", "T-15.6", 2, spans);
        }

        // A whole amount before a noun names the currency in the singular ($500 application fee)
        var wholeOrZero = whole.Length == 0 ? "0" : whole;
        if (fraction.Length == 0 && AmountBeforeWord(cue, index, currency, signChar, sign, wholeOrZero) is { } companion)
        {
            return companion;
        }

        var words = fraction.Length == 0 && NounFollows(cue, index, index)
            ? Verbalizers.Cardinal(wholeOrZero) + " " + currency.MajorSingular
            : NumericReadings.Money(currency, whole, fraction);
        return Reading.Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, sign + words);
    }

    /// <summary>
    ///     Reads the unit after a slash behind an amount: <c>/hr</c> is " per hour".
    /// </summary>
    /// <returns>The words with their leading space; empty when the letters are no slash and name.</returns>
    private static string PerUnit(CueContext cue, string letters) =>
        letters.Length > 1 && letters[0] == '/' && letters.Skip(1).All(char.IsAsciiLetter)
            ? " per " + (cue.Data.GetUnits(letters[1..]).FirstOrDefault()?.Singular ?? letters[1..])
            : string.Empty;

    /// <summary>
    ///     Reads a range of two amounts after a currency sign: the currency name once at its end, or behind the magnitude word that follows it (<c>$5-10 billion</c> is "five to ten billion dollars", Q34).
    /// </summary>
    private static Reading AmountRange(CueContext cue, int index, CurrencyInfo currency, string range)
    {
        var piece = cue[index];
        var next = index + 1;
        if (next >= cue.Count || cue[next].Shape != PieceShape.Word || !cue.IsCue(CueGroup.Magnitude, next, CuePosition.After))
        {
            return Reading.Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, range + " " + currency.MajorPlural);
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
    private static Reading? AmountBeforeWord(CueContext cue, int index, CurrencyInfo currency, char signChar, string sign, string whole)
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

        var between = index > 0 && cue.Word(index - 1).Equals("between", StringComparison.OrdinalIgnoreCase);
        var second = next + 1 < cue.Count && cue[next + 1].PrefixLength > 0 && cue.Text[cue[next + 1].Start] == signChar;
        if (second && (word == "to" || (word == "and" && between)))
        {
            return Reading.Say("I-29", "T-15.2", NormalizationKind.Currency, piece.Start, piece.Length, sign + Verbalizers.Cardinal(whole));
        }

        return null;
    }

    /// <summary>
    ///     Reads a currency sign standing before the number it belongs to (<c>£ 4</c>): the sign is dropped and the number says the money.
    /// </summary>
    private static Reading SignBeforeNumber(CueContext cue, int index)
    {
        var sign = cue.SpanOf(index)[0];
        var next = cue[index + 1];
        var body = cue.Word(index + 1);
        if (!cue.Data.TryGetCurrency(sign.ToString(), out var currency) || !IsPlainAmount(body))
        {
            return Default(cue, index, "T-15.default");
        }

        NumericReadings.SplitAmount(body, european: false, out var whole, out var fraction);
        if (whole.Length > NumberVerbalizer.MaxCardinalDigits)
        {
            return Reading.Leave("I-29", "T-15.2") with { Fallback = true };
        }

        var spans = new[]
        {
            new ReadSpan(cue[index].Start, cue[index].Length, string.Empty, NormalizationKind.Dropped),
            new ReadSpan(next.Start, next.Length, NumericReadings.Money(currency, whole, fraction), NormalizationKind.Currency),
        };
        return new Reading("I-29", "T-15.2", 2, spans);
    }

    /// <summary>
    ///     Tells whether an amount after a euro sign uses European separators: a comma and two decimals, or only dots in groups of three.
    /// </summary>
    private static bool IsEuropean(string number)
    {
        var comma = number.LastIndexOf(',');
        return (comma >= 0 && number.Length - comma - 1 == 2) || (comma < 0 && number.Contains('.', StringComparison.Ordinal) && IsThousandsGroups(number.Split('.')));
    }

    /// <summary>
    ///     Reads numbers with more than one kind of separator (I-33, I-37, I-39, I-20, I-26, Q19): a pair with a slash, an address with a mask,
    ///     a clock range or verse range, a mixed number, a comma decimal.
    /// </summary>
    private static Reading MixedNumber(CueContext cue, int index, string sign, string body)
    {
        var piece = cue[index];
        var slash = body.IndexOf('/', StringComparison.Ordinal);
        var dash = body.IndexOfAny(DashSeparators);
        if (TryAddressWithPort(body, out var addressWords))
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
                return Spoken(piece, "I-39", "T-15.default", TechnicalReadings.DashedComponent(verse[0]) + " " + TechnicalReadings.DashedComponent(verse[1]) + " through " + TechnicalReadings.DashedComponent(right));
            }

            if (left.All(char.IsAsciiDigit) && right.Contains('/', StringComparison.Ordinal) && right.Split('/') is [var numerator, var denominator] && IsFractionBelowOne(numerator, denominator))
            {
                return Spoken(piece, "I-33", "T-15.default", sign + Verbalizers.Cardinal(left) + " and " + NumericReadings.Fraction(numerator, denominator, cue.Data, mixed: true));
            }

            // A range of amounts with separators (1,000-2,000, 5.5-6.5): "to", "and" after between (I-34, R13)
            if (IsPlainAmount(left) && IsPlainAmount(right))
            {
                var before = cue.Previous(index);
                var connector = before >= 0 && cue.Word(before).Equals("between", StringComparison.OrdinalIgnoreCase) ? " and " : " to ";
                return Spoken(piece, "I-34", "T-15.default", sign + RangeEndWords(left) + connector + RangeEndWords(right));
            }
        }

        return body.Count(c => c == ',') == 1 && body.All(c => char.IsAsciiDigit(c) || c == ',') && body[0] != ',' && body[^1] != ','
            ? Spoken(piece, "I-64", "T-15.default", sign + MixedNumberWords(body))
            : Reading.Leave("I-43", "T-15.default") with { Fallback = true };
    }

    /// <summary>
    ///     Reads an inch or foot mark glued behind a number (<c>3"</c>, <c>0.5"</c>, <c>6'</c>): the number and the unit, singular before a noun and for exactly one (I-31, Q21).
    /// </summary>
    private static bool TryLengthMark(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Word(index);
        var symbol = text[^1] switch { '"' => "in", '\'' => "ft", _ => string.Empty };
        var number = text[..^1];
        if (symbol.Length == 0 || cue[index].PrefixLength > 0 || !IsPlainAmount(number) || cue.Data.GetUnits(symbol).FirstOrDefault() is not { } unit)
        {
            return false;
        }

        reading = Spoken(cue[index], "I-31", "T-08.8", NumericReadings.Amount(number) + " " + Verbalizers.Unit(unit, number, NounFollows(cue, index, index)));
        return true;
    }

    /// <summary>
    ///     Reads an IP address with a port (<c>192.168.1.10:8080</c>): the address with "dot", then "colon" and the port as an identifier (I-20).
    /// </summary>
    private static bool TryAddressWithPort(string body, out string words)
    {
        words = string.Empty;
        var colon = body.IndexOf(':');
        var address = colon > 0 ? body[..colon].Split('.') : Array.Empty<string>();
        var port = colon > 0 ? body[(colon + 1)..] : string.Empty;
        if (address.Length != 4 || port.Length is < 2 or > 5 || !port.All(char.IsAsciiDigit) || !address.All(group => group.Length is >= 1 and <= 3 && group.All(char.IsAsciiDigit)))
        {
            return false;
        }

        words = TechnicalReadings.IpAddress(address) + " colon " + IdentifierDigits(port, afterLetterCode: false).Words;
        return true;
    }

    /// <summary>
    ///     Reads one end of a range of amounts: a number with thousands commas or a decimal point, or digits whose comma is no thousands separator (<c>1,23</c> is "one comma two three").
    /// </summary>
    private static string RangeEndWords(string text) =>
        text.Contains(',', StringComparison.Ordinal) && !IsThousandsGroups(text.Split('.')[0].Split(',')) ? MixedNumberWords(text) : NumericReadings.Amount(text);

    /// <summary>
    ///     Reads a range with a unit or a times sign glued behind its end (<c>10-20kg</c>, <c>5–10x</c>, <c>1.5-2x</c>): "ten to twenty kilograms", "five to ten times" (I-34, I-31).
    /// </summary>
    private static bool TryRangeUnit(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Word(index);
        var dash = text.IndexOfAny(DashSeparators);
        var end = dash + 1;
        while (dash > 0 && end < text.Length && (char.IsAsciiDigit(text[end]) || (text[end] is '.' or ',' && end + 1 < text.Length && char.IsAsciiDigit(text[end + 1]))))
        {
            end++;
        }

        if (dash <= 0 || end == dash + 1 || end == text.Length || !IsPlainAmount(text[..dash]) || !IsPlainAmount(text[(dash + 1)..end]))
        {
            return false;
        }

        var (first, second, symbol) = (text[..dash], text[(dash + 1)..end], text[end..]);
        string? name = (symbol is "x" or "X" or "\u00D7") ? "times" : null;
        if (name is null && FindUnit(cue, index, index, symbol) is { } unit)
        {
            name = Verbalizers.Unit(unit, second, NounFollows(cue, index, index));
        }

        if (name is null)
        {
            return false;
        }

        reading = Spoken(cue[index], "I-34", "T-08.8", RangeEndWords(first) + " to " + RangeEndWords(second) + " " + name);
        return true;
    }

    /// <summary>
    ///     Reads a number with a comma that is no thousands separator as written (<c>3,14</c> is "three comma one four", Q19).
    /// </summary>
    private static string MixedNumberWords(string number)
    {
        var comma = number.IndexOf(',');
        return comma > 0 && number.Count(c => c == ',') == 1 && number[(comma + 1)..].Length is >= 1 and <= 32 && number[(comma + 1)..].All(char.IsAsciiDigit) && number[..comma].Length <= NumberVerbalizer.MaxCardinalDigits && number[..comma].All(char.IsAsciiDigit)
            ? Verbalizers.Decimal(number.AsSpan(0, comma), number.AsSpan(comma + 1), "comma")
            : NumericReadings.Amount(number);
    }

    /// <summary>
    ///     Creates the reading of a time or date piece.
    /// </summary>
    private static Reading Timed(Piece piece, string ideaId, string ruleId, string words) =>
        Reading.Say(ideaId, ruleId, NormalizationKind.DateTime, piece.Start, piece.Length, words);

    /// <summary>
    ///     Takes the piece after a number reading into the reading when it completes the quantity: a percent sign, a currency sign or code, a unit symbol,
    ///     or the meridiem of a time (I-30, I-29, I-31, I-26).
    /// </summary>
    private static Reading CompleteQuantity(CueContext cue, int index, Reading reading)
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

        return reading.IdeaId is "I-33" or "I-34" or "I-37" or "I-43" or "I-59" or "I-61" or "I-64" ? AttachMeasure(cue, index, reading) : reading;
    }

    /// <summary>
    ///     Takes the meridiem after a time into the reading: <c>pm</c>, <c>p.m.</c> or <c>P. M.</c> is "P M" and its period is part of the abbreviation (R37).
    /// </summary>
    private static Reading AttachMeridiem(CueContext cue, int index, Reading reading)
    {
        var next = index + 1;
        var word = cue.Word(next);
        var first = reading.Spans![0];
        if (cue.Data.TryGetZone(word, out var zone) && zone.Kind == ZoneKind.Meridiem && cue[next].Shape is PieceShape.Word or PieceShape.Capitals or PieceShape.Roman or PieceShape.DottedLetters)
        {
            var end = next + (IsPeriodAfter(cue, next) ? 1 : 0);
            var span = new ReadSpan(cue[next].Start, cue[end].End - cue[next].Start, zone.Spoken, NormalizationKind.DateTime);
            return reading with { Pieces = end - index + 1, Spans = [first, span], Role = end > next ? WordReadings.MeridiemRole(cue, end, AbbreviationRole.Suffix) : null, PeriodEnd = end > next ? cue[end].End : -1 };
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
    ///     Tells whether a period touches the end of a piece.
    /// </summary>
    private static bool IsPeriodAfter(CueContext cue, int index) =>
        index + 1 < cue.Count && cue.TouchesNext(index) && cue[index + 1].Shape == PieceShape.Punct && cue.Word(index + 1) == ".";

    /// <summary>
    ///     Takes the piece after a number reading into it: a percent sign (modulo before another number), a currency sign or code, or a unit symbol (I-30, I-29, I-31, I-44).
    /// </summary>
    private static Reading AttachMeasure(CueContext cue, int index, Reading reading)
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
            var span = new ReadSpan(piece.Start, piece.Length, modulo ? "modulo" : "percent", NormalizationKind.Number);
            return reading with { IdeaId = modulo ? "I-44" : "I-30", RuleId = modulo ? "T-15.3" : "T-15.4", Pieces = 2, Spans = [number, span] };
        }

        var amount = cue.Word(index);
        var currencyWord = (word.Length == 3 && word.All(char.IsAsciiLetterUpper)) || (word.Length == 1 && IsCurrencySign(word[0]));
        if (currencyWord && cue.Data.TryGetCurrency(word, out var currency))
        {
            return WithCurrency(cue, index, reading, currency);
        }

        // T-15.5 A listed unit symbol after the number (I-31)
        if (FindUnit(cue, index, next, word) is not { } unit)
        {
            return reading;
        }

        var bare = amount.TrimStart('-', '+', '\u00B1');
        var below = !number.Spoken.StartsWith("and ", StringComparison.Ordinal)
            && ((amount.Contains('/', StringComparison.Ordinal) && amount.Split('/') is [var top, var bottom] && IsFractionBelowOne(top, bottom)) || (bare.Length == 1 && NumericReadings.IsVulgar(bare[0])));
        var name = Verbalizers.Unit(unit, below ? "1" : amount, NounFollows(cue, next, index) && !IsWrittenPlural(cue, word, IsPeriodAfter(cue, next)));
        var end = piece.End;
        var pieces = 2;
        if (IsPeriodAfter(cue, next))
        {
            end = cue[next + 1].End;
            pieces = 3;
        }

        var spans = new[] { number with { Spoken = (unit.Family == UnitFamily.Time && FollowsDuration(cue, index) ? "and " : string.Empty) + number.Spoken }, new ReadSpan(piece.Start, end - piece.Start, name, NormalizationKind.Unit) };
        return reading with { IdeaId = "I-31", RuleId = "T-15.5", Pieces = pieces, Spans = spans, Role = pieces == 3 ? AbbreviationRole.Suffix : null, PeriodEnd = pieces == 3 ? end : -1 };
    }

    /// <summary>
    ///     Tells whether a number follows another counted time unit directly (<c>2 h 15 min</c>), which makes it the "and" part of a duration.
    /// </summary>
    private static bool FollowsDuration(CueContext cue, int index) =>
        index >= 2 && cue[index - 1].Shape == PieceShape.Word && cue[index - 2].Shape == PieceShape.Digits
        && cue.Data.GetUnits(cue.Word(index - 1)).Any(unit => unit.Family == UnitFamily.Time);

    /// <summary>
    ///     Takes the currency sign or code after a number into the reading (<c>5 USD</c>, <c>5.50 EUR</c>): the number, then the currency name with any minor unit (I-29, Q25).
    /// </summary>
    private static Reading WithCurrency(CueContext cue, int index, Reading reading, CurrencyInfo currency)
    {
        var next = index + 1;
        var text = cue.Word(index);
        var piece = cue[next];
        if (cue[index].PrefixLength > 0 || !IsPlainAmount(text))
        {
            return reading;
        }

        NumericReadings.SplitAmount(text, european: false, out var whole, out var fraction);
        if (whole.Length == 0 || whole.Length > NumberVerbalizer.MaxCardinalDigits)
        {
            return reading;
        }

        // A whole amount keeps its words and the currency name follows; a decimal splits the money words around the name: "five" and "euros fifty"
        var first = reading.Spans![0];
        var name = whole.TrimStart('0') == "1" ? currency.MajorSingular : currency.MajorPlural;
        if (fraction.Length > 0)
        {
            var money = NumericReadings.Money(currency, whole, fraction);
            var lead = Verbalizers.Cardinal(whole);
            if (money.StartsWith(lead + " ", StringComparison.Ordinal))
            {
                first = new ReadSpan(cue[index].Start, cue[index].Length, lead, NormalizationKind.Number);
                name = money[(lead.Length + 1)..];
            }
        }

        var spans = new[] { first, new ReadSpan(piece.Start, piece.Length, name, NormalizationKind.Currency) };
        return reading with { IdeaId = "I-29", RuleId = "T-15.2", Pieces = 2, Spans = spans };
    }

    /// <summary>
    ///     Finds the unit a symbol after (or glued to) a number stands for: the reading that needs no cue, or the one whose cue group stands around the number.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="numberIndex">The index of the number piece.</param>
    /// <param name="unitIndex">The index of the unit piece (the number piece when they are glued).</param>
    /// <param name="symbol">The unit symbol as written.</param>
    /// <returns>The unit, or <see langword="null"/> when the symbol is no unit here.</returns>
    private static UnitInfo? FindUnit(CueContext cue, int numberIndex, int unitIndex, string symbol)
    {
        UnitInfo? plain = null;
        foreach (var unit in cue.Data.GetUnits(symbol))
        {
            if (unit.LetterCue is not { } group)
            {
                plain = unit;
            }
            else if (cue.PreviousIs(group, numberIndex) || cue.NextIs(group, unitIndex) || (symbol == "in" && cue.PreviousIs(CueGroup.Determiner, numberIndex) && NounFollows(cue, unitIndex, numberIndex)))
            {
                return unit;
            }
        }

        return plain;
    }

    /// <summary>
    ///     Tells whether a unit symbol is written in the plural (<c>lbs</c>, <c>hrs</c>, <c>oz</c>), which stays plural before a noun: the labels read <c>5 lbs. lean beef</c> and <c>2 oz. flour</c> as plurals.
    /// </summary>
    private static bool IsWrittenPlural(CueContext cue, string symbol, bool period) =>
        symbol is "oz" or "tbsp" or "tsp" && period
        || (symbol.Length > 2 && symbol[^1] == 's' && cue.Data.GetUnits(symbol).Any(unit => cue.Data.GetUnits(symbol[..^1]).Any(single => single.Singular == unit.Singular)));

    /// <summary>
    ///     Tells whether a noun follows a quantity, which makes its unit singular (<c>a 10 km walk</c>): a content word that is no function word, auxiliary
    ///     or verb of a measure; a dimension word (<c>a 10 m long room</c>) only after a determiner.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="lastIndex">The index of the last piece of the quantity.</param>
    /// <param name="numberIndex">The index of the number piece.</param>
    private static bool NounFollows(CueContext cue, int lastIndex, int numberIndex)
    {
        var follow = lastIndex + 1 + (IsPeriodAfter(cue, lastIndex) ? 1 : 0);
        if (follow >= cue.Count || cue.StartsSentence(follow) || cue[follow].Shape is not (PieceShape.Word or PieceShape.Hyphenated)
            || cue.IsCue(CueGroup.FunctionWord, follow, CuePosition.Either) || cue.IsCue(CueGroup.Auxiliary, follow, CuePosition.Either)
            || cue.IsCue(CueGroup.MeasureVerb, follow, CuePosition.Either))
        {
            return false;
        }

        return !cue.IsCue(CueGroup.Dimension, follow, CuePosition.After) || cue.PreviousIs(CueGroup.Determiner, numberIndex) || cue.PreviousIs(CueGroup.Modifier, numberIndex);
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
        var previousWord = previous >= 0 ? cue.Word(previous) : string.Empty;

        // T-09.1 A garment or product size (size XL, XL shirt), or a name whose letter stays a letter (Malcolm X, Vitamin C): letters
        if (context == RomanContextKind.StaysLetters || (!lone && cue.NextIs(CueGroup.LabelNoun, index)) || (letters.SequenceEqual("XL") && previousWord is "Class" or "Grade"))
        {
            return lone
                ? Reading.Leave("I-41", "T-09.1")
                : Reading.Say("I-65", "T-09.1", NormalizationKind.Initialism, piece.Start, piece.Length, Verbalizers.Letters(letters));
        }

        // T-09.2 A ruler's name before the numeral: a regnal ordinal, except before a capitalized word, where the letter is an initial
        if (valid && context == RomanContextKind.Regnal && !loneLetter && !WordReadings.IsInitial(cue, index))
        {
            return Reading.Say("I-42", "T-09.2", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(value, regnal: true));
        }

        // T-09.3 A head word or series name before a valid numeral: a cardinal; a lone C, D, L or M stays a letter, except after Super Bowl and World War (R33)
        var world = previousWord is "Bowl" or "War";
        if (valid && context is RomanContextKind.Head or RomanContextKind.Series && (!loneLetter || world))
        {
            // World War Two is a proper name: its number is capitalized
            var number = WordReadings.RomanWords(value, regnal: false);
            return Reading.Say("I-41", "T-09.3", NormalizationKind.Number, piece.Start, piece.Length, previousWord == "War" ? Verbalizers.CapitalizeFirst(number) : number);
        }

        // T-09.4 After a letter-digit code the numeral is read by the hyphen rules of T-11 (SCP-045-IV), never here

        // T-09.5 "the", a numeral and an era noun: an ordinal; an elided numeral after "and" follows the numeral before it (World War I and II)
        if (valid && previousWord.Equals("the", StringComparison.OrdinalIgnoreCase) && cue.NextIs(CueGroup.EraNoun, index))
        {
            return Reading.Say("I-41", "T-09.5", NormalizationKind.Number, piece.Start, piece.Length, Verbalizers.Ordinal(value.ToString(CultureInfo.InvariantCulture)));
        }

        if (valid && !loneLetter && previousWord.Equals("and", StringComparison.OrdinalIgnoreCase) && IsHeadNumeralBefore(cue, previous))
        {
            return Reading.Say("I-41", "T-09.5", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(value, regnal: false));
        }

        // T-12.1 An outline label at the start of a line or after prose (II. Methods): a number; the period stays. Deviation: IDEAS lists it
        // in T-12, but a Roman numeral reaches T-09 by its shape
        var next = WordReadings.WordAfter(cue, index + 2);
        var nextInitial = next >= 0 && cue[next].Length == 1 && WordReadings.PeriodEnd(cue, next) >= 0;
        if (valid && WordReadings.PeriodEnd(cue, index) >= 0 && next >= 0 && char.IsUpper(cue.Text[cue[next].Start]) && !nextInitial
            && (previous < 0 || !char.IsUpper(cue.Text[cue[previous].Start])))
        {
            return Reading.Say("I-07", "T-12.1", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(value, regnal: false));
        }

        // T-09.7 A valid numeral that no context decided and that is no word or initialism (II, XIV, MMXXVI) is a number; 1900 to 2099 is a year
        if (valid && WordReadings.IsPlainNumeral(cue, letters))
        {
            var plain = value is >= 1900 and <= 2099 ? Verbalizers.Year(value.ToString(CultureInfo.InvariantCulture)) : WordReadings.RomanWords(value, regnal: false);
            return Reading.Say("I-41", "T-09.7", NormalizationKind.Number, piece.Start, piece.Length, plain);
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

        // T-09.3 A lower-case numeral after a head word reaches this group by its shape (class iv)
        if (piece.Shape == PieceShape.Word && word.Length <= 8 && WordReadings.IsRomanLetters(word) && WordReadings.TryRoman(word, out var numeral)
            && (word.Length > 1 || !"cdlmCDLM".Contains(word[0], StringComparison.Ordinal)) && WordReadings.RomanContext(cue, index) is RomanContextKind.Head or RomanContextKind.Series)
        {
            return Reading.Say("I-41", "T-09.3", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(numeral, regnal: false));
        }

        // T-10.1 Inside a shouted run an ambiguous word (L-15) stays a word, unless "the" or a number precedes it (R46); an unambiguous
        // listed initialism is still spelled
        if (shouted && cue.Data.TryGetAcronym(word, out var ambiguous) && ambiguous is { Ambiguous: true, Mode: AcronymMode.Letters } && !IsLeadBefore(cue, index))
        {
            return Reading.Leave("I-58", "T-10.1");
        }

        // T-10.2 On the chat list: letters in every case (I-48)
        if (word.Length <= 8 && cue.Data.TryGetAcronym(word, out var chat) && chat is { AnyCase: true, Mode: AcronymMode.Letters })
        {
            return Reading.Say("I-48", "T-10.2", NormalizationKind.Initialism, piece.Start, piece.Length, chat.Spoken);
        }

        // T-10.3 On the text-speak list: the expansion, except after an identifier head (Room 4U)
        if (cue.Data.TryGetLetterCompound(word, out var speak) && speak.Kind == LetterCompoundKind.Textspeak && !cue.PreviousIs(CueGroup.LetterHead, index))
        {
            return Reading.Say("I-48", "T-10.3", NormalizationKind.Abbreviation, piece.Start, piece.Length, speak.Spoken);
        }

        // T-10.4 On the Latin and reference list (L-20): the expansion, before the slash rules and the symbol table
        if (WordReadings.TryLatin(cue, index, out reading))
        {
            return reading;
        }

        // T-10.5 A number before a unit abbreviation (5 Ft.) is a unit: the number's own reading (T-15) consumes the unit word

        // T-10.6 A listed title, street type or place word, a month or weekday with a period, a state code or a compass letter
        if (WordReadings.TryAbbreviation(cue, index, shouted, out reading) || WordReadings.TryCalendar(cue, index, out reading) || WordReadings.TryPlace(cue, index, out reading))
        {
            return reading;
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
                return Reading.Leave("I-49", "T-10.7");
            }

            var form = listed.Mode == AcronymMode.Form;
            return Reading.Say("I-49", form ? "T-10.7" : "T-10.8", form ? NormalizationKind.Abbreviation : NormalizationKind.Initialism, piece.Start, piece.Length, listed.Spoken);
        }

        // T-18.1 A mixed-case name of the list that the classifier saw as a plain word (NVMe) is spoken as listed
        if (word.Length <= 12 && cue.Data.TryGetMixedCase(word, out var mixed))
        {
            return mixed == word
                ? Reading.Leave("I-49", "T-18.1")
                : Reading.Say("I-49", "T-18.1", NormalizationKind.Initialism, piece.Start, piece.Length, mixed);
        }

        // T-10.8 Dotted capitals (U.S., R.N.), a plural of an initialism (CEOs, R31) and a middle initial (J. Smith) are letters
        if ((piece.Shape == PieceShape.DottedLetters && WordReadings.TryDottedLetters(cue, index, out reading))
            || (piece.Length == 1 && WordReadings.TryInitial(cue, index, out reading)))
        {
            return reading;
        }

        if (word.Length >= 3 && WordReadings.PluralLetters(cue.Data, word) is { } plural)
        {
            return Reading.Say("I-55", "T-10.8", NormalizationKind.Initialism, piece.Start, piece.Length, plural);
        }

        // T-10.9 An unknown capital token: the fallback test of I-49 (two letters, no vowel or a run of three consonants is spelled)
        if (allCaps && piece.Shape is PieceShape.Capitals or PieceShape.Roman or PieceShape.Word && WordReadings.IsSpelledByFallback(word, shouted))
        {
            return Reading.Say("I-49", "T-10.9", NormalizationKind.Initialism, piece.Start, piece.Length, Verbalizers.Letters(word));
        }

        // T-10.10 Default: left as written (I-08)
        return Default(cue, index, "T-10.default");
    }

    /// <summary>
    ///     T-11 Hyphens: between digit groups, inside a URL or flag, standalone <c>--</c>, prefix and kebab hyphens (I-16, I-17, I-22, I-57).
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

        // T-11.3 A standalone -- is "dash dash" (---: three)
        if (piece.Length >= 2)
        {
            return Reading.Say("I-57", "T-11.3", NormalizationKind.Symbol, piece.Start, piece.Length, string.Join(' ', Enumerable.Repeat("dash", piece.Length)));
        }

        // T-12.1 A lone hyphen at the start of a line is a bullet and silent (R39); between two numbers it says "minus" (I-44)
        if (piece.Start == 0 || cue.Text[piece.Start - 1] == '\n')
        {
            return new Reading("I-07", "T-12.1", 1, [new ReadSpan(piece.Start, 1, string.Empty, NormalizationKind.Dropped)]);
        }

        var before = cue.Previous(index);
        var after = cue.Next(index);
        if (before >= 0 && after >= 0 && char.IsAsciiDigit(cue.Text[cue[before].End - 1]) && char.IsAsciiDigit(cue.Text[cue[after].Start]))
        {
            return Reading.Say("I-44", "T-12.7", NormalizationKind.Symbol, piece.Start, 1, SpacedDashWord(cue, index, before, after));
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
        var lineStart = piece.Start == 0 || cue.Text[piece.Start - 1] == '\n';
        var data = cue.Data;

        // T-12.1 A line-start bullet or heading marker (#, *, a bullet) is silent, also before a number (R49, R39); #5 glued to a number is "number five" (I-54)
        if (lineStart && piece.PrefixLength == 0 && (text.All(c => c == '#') || text is "*" or "\u2022"))
        {
            return new Reading("I-02", "T-12.1", 1, [new ReadSpan(piece.Start, piece.Length, string.Empty, NormalizationKind.Dropped)]);
        }

        if (piece.PrefixLength > 0)
        {
            var glued = DialectReadings.PrefixedNumber(cue, index);
            if (glued is null)
            {
                return Default(cue, index, "T-12.default");
            }

            var hash = text[0] == '#';
            return Reading.Say(hash ? "I-54" : "I-53", hash ? "T-12.1" : "T-12.default", NormalizationKind.Symbol, piece.Start, piece.Length, glued);
        }

        // T-12.3 An emoticon on L-21 is its word; one that is not listed is left; an emoji is silent (I-05)
        if (piece.Shape == PieceShape.Emoticon)
        {
            return data.TryGetEmoticon(text, out var face) && face.Length > 0
                ? Reading.Say("I-05", "T-12.3", NormalizationKind.Symbol, piece.Start, piece.Length, face)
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
            return HashReading(cue, index, text);
        }

        // T-12.1 A lone # before a number or after an identifier head is "number"; otherwise "pound"
        if (text == "#")
        {
            var following = cue.Next(index);
            var before = cue.Previous(index);
            var afterNumber = before >= 0 && char.IsAsciiDigit(cue.Text[cue[before].End - 1]);
            var number = !afterNumber && ((following >= 0 && char.IsAsciiDigit(cue.Text[cue[following].Start])) || cue.PreviousIs(CueGroup.Identifier, index) || NextWordIs(cue, index, "of"));
            var context = number ? SymbolContext.BeforeNumber : SymbolContext.Alone;
            if (afterNumber)
            {
                context = SymbolContext.AfterNumber;
            }

            return Reading.Say("I-54", "T-12.1", NormalizationKind.Symbol, piece.Start, piece.Length, data.TryGetSymbol("#", context, out var pound) ? pound : "pound");
        }

        // T-12.7 An operator between operands is read by the operand row of the symbol table (I-44); T-12.8 every other symbol by its row (I-53)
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

        if (spoken is not null)
        {
            return Reading.Say("I-53", between ? "T-12.7" : "T-12.default", NormalizationKind.Symbol, piece.Start, piece.Length, spoken);
        }

        // T-12.3 An emoji or other pictograph that no list names is silent (Q33)
        if (text.EnumerateRunes().All(rune => rune.Value > 0xFF && Rune.GetUnicodeCategory(rune) is UnicodeCategory.OtherSymbol or UnicodeCategory.ModifierSymbol))
        {
            return new Reading("I-04", "T-12.3", 1, [new ReadSpan(piece.Start, piece.Length, string.Empty, NormalizationKind.Dropped)]);
        }

        // T-12.8 Default: left as written
        return Default(cue, index, "T-12.default");
    }

    /// <summary>
    ///     Tells which row of the symbol table a spaced symbol uses: the operand row between numbers or single letters (and after a name before <c>≈</c>), the
    ///     before-number row before a number, the any row between words (<c>SELECT * FROM</c>), the alone row otherwise.
    /// </summary>
    private static SymbolContext OperatorContext(CueContext cue, int index, string text)
    {
        var before = cue.Previous(index);
        var after = cue.Next(index);
        var operands = IsOperand(cue, before) && IsOperand(cue, after);
        var approximately = text == "\u2248" && before >= 0 && after >= 0 && !char.IsAsciiDigit(cue.Text[cue[before].Start]) && !(cue[before].Length > 1 && char.IsLower(cue.Text[cue[before].Start]));
        if (operands || approximately)
        {
            return SymbolContext.Operand;
        }

        if (after >= 0 && char.IsAsciiDigit(cue.Text[cue[after].Start]))
        {
            return SymbolContext.BeforeNumber;
        }

        return before >= 0 && after >= 0 ? SymbolContext.Any : SymbolContext.Alone;
    }

    /// <summary>Tells whether a piece is a number (also with a glued sign) or a single letter, an operand of an operator.</summary>
    private static bool IsOperand(CueContext cue, int index) =>
        index >= 0 && (cue[index].PrefixLength > 0 || char.IsAsciiDigit(cue.Text[cue[index].Start]) || (cue[index].Length == 1 && char.IsLetter(cue.Text[cue[index].Start])));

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
            return Reading.Say("I-03", "T-14.1", NormalizationKind.Symbol, piece.Start, piece.Length, DialectReadings.TagWords(data, text[1..^1]));
        }

        // T-14.4 An entity is decoded and spoken by its own symbol; markdown emphasis and backticks around a word are silent (I-02, I-03)
        if (piece.Shape == PieceShape.Entity)
        {
            var symbol = EntitySymbol(text);
            return symbol is not null && data.TryGetSymbol(symbol, SymbolContext.Any, out var entity)
                ? Reading.Say("I-03", "T-14.4", NormalizationKind.Symbol, piece.Start, piece.Length, entity)
                : Default(cue, index, "T-14.default");
        }

        var (lead, trail) = Marks(text);
        var inner = text[lead..^trail];

        // T-14.6 A dot run or a leading dot before capitals (...said, .TONIGHT...Clear) is punctuation, not "dot": left as written
        if (IsDottedProse(piece.Shape, data, inner))
        {
            return Default(cue, index, "T-14.default");
        }

        string? words = null;
        var rule = "T-14.3";
        var idea = "I-17";

        // T-14.2 Inside a URL, an e-mail address or a domain name: the URL dialect (I-16); brackets around an address are silent
        if (piece.Shape is PieceShape.Url or PieceShape.Email or PieceShape.Domain)
        {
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
        else if (piece.Shape is PieceShape.Path or PieceShape.Flag)
        {
            // T-14.3 Inside a path or a flag: the code dialect, every separator by its name (Q2, Q27)
            words = DialectReadings.CodeWords(data, inner, SeparatorDialect.Code);
        }
        else if ((char.IsAsciiDigit(inner[0]) || NumericReadings.IsVulgar(inner[0])) && inner.Contains('-', StringComparison.Ordinal))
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
            words = MixedWords(cue, inner, ref rule, ref idea);
        }

        // A word inside backticks is code: a listed word or an unpronounceable run is read by the code dialect (`dotnet`, `ls`)
        words ??= BacktickWord(data, text, inner);

        // T-14.5 Default: prose, left as written; marks around the word are dropped either way
        if ((words is null || words == inner) && lead + trail == 0)
        {
            return Default(cue, index, "T-14.default");
        }

        var marked = MarkSpans(piece, lead, trail, words == inner ? null : words, idea, rule);

        // A call written foo() reaches the table as foo( and a piece ): the closing bracket is dropped with it
        var call = inner.EndsWith('(') && cue.TouchesNext(index) && cue.Text[cue[index + 1].Start] == ')';
        return call ? marked with { Pieces = 2, Spans = [.. marked.Spans!, new ReadSpan(cue[index + 1].Start, 1, string.Empty, NormalizationKind.Dropped)] } : marked;
    }

    /// <summary>Reads a word of letters inside backticks by the code dialect (<c>dotnet</c> is "dot net", <c>ls</c> "L S"); <see langword="null"/> for any other piece.</summary>
    private static string? BacktickWord(NormalizationData data, string text, string inner) =>
        text.Contains('`', StringComparison.Ordinal) && inner.Length > 0 && inner.All(char.IsAsciiLetter) ? DialectReadings.CodeWords(data, inner, SeparatorDialect.Code) : null;

    /// <summary>
    ///     Tells whether a mixed token is letters and periods with a run of periods in it or a leading period before capitals that are no listed code word (<c>.AVIATION</c>, <c>...said</c>; <c>.NET</c> is "dot net").
    /// </summary>
    private static bool IsDottedProse(PieceShape shape, NormalizationData data, string text)
    {
        if (shape != PieceShape.Mixed || text.Length < 2 || !text.All(c => c == '.' || char.IsAsciiLetter(c)))
        {
            return false;
        }

        if (text.Contains("..", StringComparison.Ordinal))
        {
            return true;
        }

        return text[0] == '.' && WordReadings.IsUpperLetters(text.AsSpan(1)) && !data.TryGetCodeWord(text[1..], out _);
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
            var number = int.TryParse(stem, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            var yearLike = stem.Length == 4 && number is >= 1000 and <= 2099;

            // T-16.1 A decade (1990's, the 90's) is a plural; at the start of a sentence before its noun the year is possessive
            if (stem[^1] == '0' && ((stem.Length == 2 && stem[0] != '0') || yearLike) && (!cue.StartsSentence(index) || !nounFollows))
            {
                return Reading.Say("I-55", "T-16.1", NormalizationKind.Number, piece.Start, piece.Length, Verbalizers.Decade(stem));
            }

            // T-16.2 A 4-digit number from 1000 to 2099 is a year with the possessive, also with no noun after it (R48)
            if (yearLike)
            {
                return Reading.Say("I-56", "T-16.2", NormalizationKind.Number, piece.Start, piece.Length, Verbalizers.Year(stem) + suffix);
            }

            // T-16.3 Another number of 4 or more digits, or a listed 3-digit name (the 747's): its reading with the possessive
            if (stem.Length >= 4 && stem.Length <= NumberVerbalizer.MaxCardinalDigits && stem[0] != '0')
            {
                return Reading.Say("I-56", "T-16.3", NormalizationKind.Number, piece.Start, piece.Length, Verbalizers.Cardinal(stem) + suffix);
            }

            return cue.Data.TryGetIdiom(stem, out var idiom)
                ? Reading.Say("I-56", "T-16.3", NormalizationKind.Number, piece.Start, piece.Length, idiom.Spoken + suffix)
                : Default(cue, index, "T-16.default");
        }

        // T-16.4 A noun or a contraction follows (CEO's office, NASA's, Henry VIII's): the possessive form
        if (WordReadings.TryRoman(stem, out var value) && WordReadings.RomanContext(cue, index) is { } context && context != RomanContextKind.StaysLetters)
        {
            return Reading.Say("I-56", "T-16.4", NormalizationKind.Number, piece.Start, piece.Length, WordReadings.RomanWords(value, context == RomanContextKind.Regnal) + suffix);
        }

        var spelled = stem.Length > 1 && WordReadings.IsUpperLetters(stem) ? WordReadings.SpellRun(cue.Data, stem) : null;
        if (spelled is null)
        {
            return Default(cue, index, "T-16.default");
        }

        // T-16.5 Default: a plural (CD's, R31)
        var plural = !nounFollows;
        return Reading.Say(plural ? "I-55" : "I-56", plural ? "T-16.default" : "T-16.4", NormalizationKind.Initialism, piece.Start, piece.Length, plural ? Verbalizers.Letters(stem) + "s" : spelled + suffix);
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
        if (token.Length >= 4 && token[0] is '\'' or '\u2019' or '\u2018' && char.IsAsciiDigit(token[1]) && char.IsAsciiDigit(token[2])
            && token[3..] is "s" or "S" or "'s" or "\u2019s")
        {
            var tens = token[2] == '0' && token[1] != '0';
            return Reading.Say("I-55", tens ? "T-16.1" : "T-16.default", NormalizationKind.Number, piece.Start, piece.Length, tens ? Verbalizers.Decade(token.AsSpan(1, 2)) : Verbalizers.Cardinal(token.AsSpan(1, 2)) + "s");
        }

        // T-10.3 and T-10.7 A text-speak word (gr8), a listed name (MP3, 3D, A320, Y2K) or established form (WW2): its listed reading
        if (data.TryGetLetterCompound(token, out var speak) && speak.Kind == LetterCompoundKind.Textspeak && !cue.PreviousIs(CueGroup.LetterHead, index))
        {
            return Reading.Say("I-48", "T-10.3", NormalizationKind.Abbreviation, piece.Start, piece.Length, speak.Spoken);
        }

        if (data.TryGetAcronym(token, out var listed) && listed.Mode == AcronymMode.Form)
        {
            return Reading.Say("I-49", "T-10.7", NormalizationKind.Abbreviation, piece.Start, piece.Length, listed.Spoken);
        }

        var known = data.TryGetNameToken(token, out var name) && name.Kind == NameTokenKind.LetterDigit ? name.Spoken : null;
        if (known is null && data.TryGetIdiom(token, out var idiom))
        {
            known = idiom.Spoken;
        }

        if (known is not null)
        {
            return Reading.Say("I-23", "T-17.default", NormalizationKind.Initialism, piece.Start, piece.Length, known);
        }

        // T-17.1 Every capital group is a chemical element symbol (L-23) and a digit follows one (H2O, CO2, NaHCO3): a formula (I-24); a listed acronym before the digits (FIPS140) is no formula
        var digitAt = token.AsSpan().IndexOfAnyInRange('0', '9');
        var formula = digitAt >= 3 && data.TryGetAcronym(token[..digitAt], out _) ? null : DialectReadings.Formula(data, token);
        if (formula is not null)
        {
            return Reading.Say("I-24", "T-17.1", NormalizationKind.Initialism, piece.Start, piece.Length, formula);
        }

        // T-17.2 Default: letter-digit identifier (I-23): capitals spelled, digit runs by the identifier reading
        var words = WordReadings.LetterDigitWords(data, token);
        return words is null
            ? Default(cue, index, "T-17.default")
            : Reading.Say("I-23", "T-17.default", NormalizationKind.Initialism, piece.Start, piece.Length, words);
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

        // T-18.1 to T-18.4 An established name as listed; otherwise the pieces split at the capitals: a known word, an acronym of the
        // lists or a proper-name piece; T-18.5 any other piece is spelled letter by letter
        if (DialectReadings.CamelWords(cue.Data, cue.Word(index)) is { } camel)
        {
            return Reading.Say("I-49", camel.Rule, NormalizationKind.Initialism, piece.Start, piece.Length, camel.Spoken);
        }

        return Default(cue, index, "T-18.default");
    }

    /// <summary>Tells whether "the" or a number stands before an ambiguous capital word, which makes it an initialism even in shouted text (R46).</summary>
    private static bool IsLeadBefore(CueContext cue, int index)
    {
        var previous = cue.Previous(index);
        return previous >= 0 && (cue.Word(previous).Equals("the", StringComparison.OrdinalIgnoreCase) || char.IsAsciiDigit(cue.Text[cue[previous].Start]));
    }

    /// <summary>Tells whether the word before a numeral is a head word or series name whose numeral is a cardinal.</summary>
    private static bool IsHeadNumeralBefore(CueContext cue, int index)
    {
        var before = index < 0 ? -1 : cue.Previous(index);
        return before >= 0 && cue[before].Shape == PieceShape.Roman && WordReadings.RomanContext(cue, before) is RomanContextKind.Head or RomanContextKind.Series;
    }

    /// <summary>Reads <c>(?)</c>, <c>(!)</c> and <c>(?!)</c> (each mark named, the brackets stay) and <c>[12]</c> after a reference word ("reference twelve").</summary>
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

    /// <summary>Tells whether the square bracket at an offset is one of a pair around one or two chunks with a letter and no link address after (<c>[RFC8446]</c>, <c>[ISO/ISC 10646]</c>), not a prose aside or a footnote number.</summary>
    private static bool IsKeyBracket(string text, int offset)
    {
        var opening = text[offset] == '[';
        var open = opening ? offset : text.LastIndexOf('[', offset);
        var close = opening ? text.IndexOf(']', offset + 1) : offset;
        if (open < 0 || close < 0 || close - open > 60 || (close + 1 < text.Length && text[close + 1] == '('))
        {
            return false;
        }

        var inner = text.Substring(open + 1, close - open - 1);
        return inner.Length > 0 && inner.Any(char.IsLetter) && inner.Count(c => c == ' ') <= 1 && inner.IndexOfAny(['[', ']', '\n']) < 0 && !char.IsWhiteSpace(inner[0]) && !char.IsWhiteSpace(inner[^1]);
    }

    /// <summary>Reads a hash glued to a word: a hex colour or a directive is "pound", any other word a hashtag (R21).</summary>
    private static Reading HashReading(CueContext cue, int index, string text)
    {
        var piece = cue[index];
        var rest = text[1..];
        var colour = rest.Length is 3 or 6 && rest.All(char.IsAsciiHexDigit) && (rest.Any(char.IsAsciiDigit) || rest.Distinct().Count() == 1);
        var directive = rest is "include" or "define" or "ifdef" or "ifndef" or "endif" or "pragma" or "if" or "else" or "elif" or "undef" or "error" or "region" or "endregion";
        string spoken;
        if (colour || directive)
        {
            spoken = "pound " + (colour ? DialectReadings.HexWords(rest) : rest);
        }
        else
        {
            spoken = (cue.Data.TryGetSymbol("#", SymbolContext.BeforeWord, out var tag) ? tag : "hashtag") + " " + DialectReadings.CodeWords(cue.Data, rest, SeparatorDialect.Code);
        }

        return Reading.Say("I-54", "T-12.1", NormalizationKind.Symbol, piece.Start, piece.Length, spoken);
    }

    /// <summary>Gets the symbol an HTML entity stands for, or <see langword="null"/> for an entity that is left.</summary>
    private static string? EntitySymbol(string entity) => entity[1..^1] switch
    {
        "amp" => "&",
        "lt" => "<",
        "gt" => ">",
        "copy" => "\u00A9",
        "reg" => "\u00AE",
        "trade" => "\u2122",
        _ => null,
    };

    /// <summary>Counts the markdown marks to drop around a word: backticks, a doubled emphasis mark, or a pair of single marks.</summary>
    private static (int Lead, int Trail) Marks(string text)
    {
        var lead = 0;
        while (lead < text.Length - 1 && text[lead] is '*' or '_' or '~' or '`')
        {
            lead++;
        }

        var trail = 0;
        while (trail < text.Length - lead - 1 && text[text.Length - 1 - trail] is '*' or '_' or '~' or '`')
        {
            trail++;
        }

        var paired = lead > 0 && trail > 0;
        var dropLead = lead > 0 && (text[0] == '`' || lead >= 2 || paired);
        var dropTrail = trail > 0 && (text[^1] == '`' || trail >= 2 || paired);
        return (dropLead ? lead : 0, dropTrail ? trail : 0);
    }

    /// <summary>Builds the reading of a piece whose marks are dropped and whose inner text, when <paramref name="words"/> is not null, is read.</summary>
    private static Reading MarkSpans(Piece piece, int lead, int trail, string? words, string idea, string rule)
    {
        var spans = new List<ReadSpan>();
        if (lead > 0)
        {
            spans.Add(new ReadSpan(piece.Start, lead, string.Empty, NormalizationKind.Dropped));
        }

        if (words is not null)
        {
            spans.Add(new ReadSpan(piece.Start + lead, piece.Length - lead - trail, words, NormalizationKind.Symbol));
        }

        if (trail > 0)
        {
            spans.Add(new ReadSpan(piece.End - trail, trail, string.Empty, NormalizationKind.Dropped));
        }

        return new Reading(lead + trail > 0 ? "I-02" : idea, lead + trail > 0 && words is null ? "T-14.4" : rule, 1, [.. spans]);
    }

    /// <summary>
    ///     Reads a mixed piece of letters and symbols (<c>C#</c>, <c>@NASA</c>, <c>6'2"</c>, <c>parse_input</c>, <c>Ctrl+C</c>); <see langword="null"/> when it stays; sets the idea and rule.
    /// </summary>
    private static string? MixedWords(CueContext cue, string text, ref string rule, ref string idea)
    {
        var data = cue.Data;
        rule = "T-14.5";
        idea = "I-53";

        // A symbol-table name (C#, C++, ^C), a mention (@NASA), a generic (List<int>), a height (6'2")
        if (data.TryGetSymbol(text, SymbolContext.Any, out var named))
        {
            return named;
        }

        if (text.Length > 1 && text[0] == '@' && text.Skip(1).All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            return "at " + DialectReadings.CodeWords(data, text[1..], SeparatorDialect.Code);
        }

        var open = text.IndexOf('<', StringComparison.Ordinal);
        if (open > 0 && text[^1] == '>' && text[..open].All(char.IsAsciiLetterOrDigit) && text[(open + 1)..^1].All(char.IsAsciiLetterOrDigit))
        {
            rule = "T-14.3";
            idea = "I-17";
            return DialectReadings.CodeWords(data, text[..open], SeparatorDialect.Code) + " of " + DialectReadings.CodeWords(data, text[(open + 1)..^1], SeparatorDialect.Code);
        }

        var quote = text.IndexOf('\'', StringComparison.Ordinal);
        if (quote > 0 && text[^1] == '"' && text[..quote].All(char.IsAsciiDigit) && text[(quote + 1)..^1].All(char.IsAsciiDigit) && quote + 2 < text.Length)
        {
            return NumericReadings.Value(text.AsSpan(0, quote)) + " foot " + NumericReadings.Value(text.AsSpan(quote + 1, text.Length - quote - 2));
        }

        // A key chord (Ctrl+Shift+P): the plus is silent (R19)
        var keys = text.Split('+');
        if (keys.Length >= 2 && Array.TrueForAll(keys, key => key.Length > 0 && key.All(char.IsAsciiLetterOrDigit)) && data.TryGetCodeWord(keys[0], out var modifier) && modifier.Kind == CodeWordKind.Word)
        {
            rule = "T-14.3";
            idea = "I-17";
            return string.Join(' ', keys.Select(key => DialectReadings.CodeWords(data, key, SeparatorDialect.Code)));
        }

        // Code: an underscore, a call, a scope, a variable, an at sign or a path escape
        var code = text[0] == '.' || text.IndexOfAny(['_', '(', ')', '$', '{', '}', '=', ':', '[', ']', '<', '>', '|', '+', '%', '~', '@']) >= 0;
        if (!code)
        {
            return null;
        }

        rule = "T-14.3";
        idea = "I-17";
        var dialect = text.Contains('#', StringComparison.Ordinal) && text.Contains('.', StringComparison.Ordinal) ? SeparatorDialect.Url : SeparatorDialect.Code;
        return DialectReadings.CodeWords(data, text, dialect);
    }

    /// <summary>
    ///     Creates the reading of a group's default in a group whose rules are not written yet: the text is left as written.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece decided; must be a piece of the context.</param>
    /// <param name="ruleId">The rule id, <c>T-xx.default</c>.</param>
    /// <returns>A reading that changes nothing (idea <c>I-08</c>).</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a piece of the context.</exception>
    private static Reading Default(CueContext cue, int index, string ruleId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, cue.Count);
        return Reading.Leave("I-08", ruleId);
    }

    /// <summary>
    ///     Tells whether a number piece is three digit groups that the date test T-00 decides: the year (four digits) comes
    ///     first or last, or the last group has two digits and every group is zero-padded or the separator is a slash.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a shape T-03.6, T-04.1 and T-05.2 hand to T-00; a dotted year-first shape is a version, not a date.</returns>
    private static bool IsDateShaped(CueContext cue, int index)
    {
        if (cue[index].PrefixLength > 0 || !TrySplitGroups(cue.SpanOf(index), out var first, out var second, out var third, out var separator))
        {
            return false;
        }

        if (first.Length == 4)
        {
            return separator != '.';
        }

        return third.Length == 4 || (third.Length == 2 && ((first.Length == 2 && second.Length == 2) || separator == '/'));
    }

    /// <summary>
    ///     Tells whether a word is a month name with a day number directly before or after it, the shape group T-13 decides.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word piece.</param>
    /// <returns><see langword="true"/> for <c>May 5</c>, <c>5 Mar</c> and <c>Dec 25th</c>.</returns>
    private static bool IsMonthBesideDay(CueContext cue, int index) =>
        cue.Data.TryGetCalendar(cue.Word(index), out var entry)
        && entry.Kind == CalendarKind.Month
        && (IsDayNumber(cue, DayAfterMonth(cue, index)) || IsDayNumber(cue, cue.Previous(index)));

    /// <summary>
    ///     Tells whether a piece is a number that can be a day of the month: one or two digits, or an ordinal.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece; negative for none.</param>
    /// <returns><see langword="true"/> for a short plain number or an ordinal.</returns>
    private static bool IsDayNumber(CueContext cue, int neighbor) =>
        neighbor >= 0
        && (cue[neighbor].Shape == PieceShape.Ordinal
            || (cue[neighbor].Shape == PieceShape.Digits && cue[neighbor].Length <= 2 && cue[neighbor].PrefixLength == 0));

    /// <summary>
    ///     Splits characters into exactly three groups of digits joined by one kind of separator.
    /// </summary>
    /// <param name="text">The characters, digits and separators only.</param>
    /// <param name="first">The first group.</param>
    /// <param name="second">The second group.</param>
    /// <param name="third">The third group.</param>
    /// <param name="separator">The separator; an en dash is reported as a hyphen.</param>
    /// <returns><see langword="true"/> for three non-empty groups with two equal separators.</returns>
    private static bool TrySplitGroups(ReadOnlySpan<char> text, out ReadOnlySpan<char> first, out ReadOnlySpan<char> second, out ReadOnlySpan<char> third, out char separator)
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
    private static int IndexOfNonDigit(ReadOnlySpan<char> text, int from)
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
    private static bool TryOrder(ReadOnlySpan<char> first, ReadOnlySpan<char> second, bool dayFirst, out int month, out int day)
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
    private static Reading Date(CueContext cue, Piece piece, string ruleId, int month, int day, ReadOnlySpan<char> year, bool dayFirst)
    {
        var dayWords = Verbalizers.Ordinal(day.ToString(CultureInfo.InvariantCulture));
        var monthName = cue.Data.GetMonthName(month);
        var yearWords = Verbalizers.Year(year);
        var spoken = dayFirst ? $"the {dayWords} of {monthName} {yearWords}" : $"{monthName} {dayWords} {yearWords}";
        return Reading.Say("I-25", ruleId, NormalizationKind.DateTime, piece.Start, piece.Length, spoken);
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
    private static Reading Literal(CueContext cue, Piece piece, string ruleId, ReadOnlySpan<char> first, ReadOnlySpan<char> second, ReadOnlySpan<char> third, char separator)
    {
        if (first.Length > 15 || second.Length > 15 || third.Length > 15)
        {
            return Reading.Leave("I-66", ruleId) with { Fallback = true };
        }

        var word = Verbalizers.Separator(separator, SeparatorDialect.Any, cue.Data) ?? separator switch
        {
            '.' => "dot",
            '/' => "slash",
            _ => "dash",
        };
        var spoken = $"{GroupWords(first)} {word} {GroupWords(second)} {word} {GroupWords(third)}";
        return Reading.Say("I-66", ruleId, NormalizationKind.Number, piece.Start, piece.Length, spoken);
    }

    /// <summary>
    ///     Gets the words of one digit group of a literal reading: a group with a leading zero is read digit by digit, a four-digit
    ///     group is a year (a date context is a year cue, R16), any other a cardinal.
    /// </summary>
    /// <param name="digits">The group, 1 to 15 digits.</param>
    /// <returns>The words.</returns>
    private static string GroupWords(ReadOnlySpan<char> digits)
    {
        if (digits.Length > 1 && digits[0] == '0')
        {
            return Verbalizers.Digits(digits);
        }

        return digits.Length == 4 ? Verbalizers.Year(digits) : Verbalizers.Cardinal(digits);
    }

    /// <summary>
    ///     Creates a reading of one piece that is a number.
    /// </summary>
    /// <param name="piece">The piece the reading covers.</param>
    /// <param name="ideaId">The idea that produces the words.</param>
    /// <param name="ruleId">The rule that decided.</param>
    /// <param name="words">The spoken words.</param>
    /// <returns>The reading with one span over the piece.</returns>
    private static Reading Spoken(Piece piece, string ideaId, string ruleId, string words) =>
        Reading.Say(ideaId, ruleId, NormalizationKind.Number, piece.Start, piece.Length, words);

    /// <summary>
    ///     Reads a piece of three dotted groups: thousands separators before a counted noun, a date by the test T-00, or a version (T-03.6).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="groups">The three digit groups.</param>
    /// <param name="sign">The sign word of a leading sign, or empty.</param>
    /// <returns>The reading.</returns>
    private static Reading DottedTriple(CueContext cue, int index, string[] groups, string sign)
    {
        var piece = cue[index];
        if (IsThousandsGroups(groups) && IsCountedAfter(cue, index))
        {
            return Spoken(piece, "I-43", "T-03.8", Verbalizers.Cardinal(string.Concat(groups)));
        }

        // A date shape with no readable date (a year group that starts with 0) is read as numbers by T-00.4, so it falls through to a version
        var date = IsDateShaped(cue, index) ? NumericDate(cue, index) : default;
        return date.Changes ? date : Spoken(piece, "I-19", "T-03.6", sign + TechnicalReadings.Version(groups, " point "));
    }

    /// <summary>
    ///     Gets the word of a sign glued before a number.
    /// </summary>
    /// <param name="prefix">The sign, or <c>'\0'</c>.</param>
    /// <returns><c>minus </c> or <c>plus </c> with its space, otherwise empty.</returns>
    private static string SignWord(char prefix) => prefix switch
    {
        '-' => "minus ",
        '+' => "plus ",
        _ => string.Empty,
    };

    /// <summary>
    ///     Tells whether a piece directly before is a product name that is a version cue (<c>Python</c>, <c>iOS</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece before; negative for none.</param>
    /// <returns><see langword="true"/> for a name listed as a product.</returns>
    private static bool IsProductBefore(CueContext cue, int neighbor) =>
        neighbor >= 0 && cue.Data.TryGetNameToken(cue.Word(neighbor), out var token) && token.Kind == NameTokenKind.Product;

    /// <summary>
    ///     Tells whether dotted groups are one to three digits followed by groups of exactly three (<c>1.234.567</c>), the shape of thousands separators.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns><see langword="true"/> for two to five such groups.</returns>
    private static bool IsThousandsGroups(string[] groups) =>
        groups.Length is >= 2 and <= 5 && groups[0].Length is >= 1 and <= 3 && groups.Skip(1).All(group => group.Length == 3);

    /// <summary>
    ///     Tells whether a version cue follows a number, directly (<c>1.2 or later</c> through a joining word).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for <c>later</c> or <c>or later</c> after the piece.</returns>
    private static bool IsLaterAfter(CueContext cue, int index)
    {
        var next = cue.Next(index);
        return cue.NextIs(CueGroup.Version, index) || (next >= 0 && cue.IsCue(CueGroup.FunctionWord, next, CuePosition.Either) && cue.NextIs(CueGroup.Version, next));
    }

    /// <summary>
    ///     Tells whether two dotted groups are a clock time <c>h.mm</c>: a meridiem after, or a time cue before with an hour from 1 to 12 that no counted noun follows.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="groups">The digit groups.</param>
    /// <param name="prefix">The sign glued before the first group, or <c>'\0'</c>.</param>
    /// <returns><see langword="true"/> for a clock time.</returns>
    private static bool IsClockTime(CueContext cue, int index, string[] groups, char prefix)
    {
        if (groups.Length != 2 || prefix != '\0' || groups[0].Length is not (1 or 2) || groups[1].Length != 2 || groups[1][0] > '5')
        {
            return false;
        }

        var hour = int.Parse(groups[0], NumberStyles.None, CultureInfo.InvariantCulture);
        return hour <= 24 && (MeridiemAfter(cue, index) || (cue.PreviousIs(CueGroup.Time, index) && hour is >= 1 and <= 12 && !IsCountedAfter(cue, index)));
    }

    /// <summary>
    ///     Tells whether a meridiem follows a piece: <c>pm</c>, <c>p.m.</c> or a letter A or P, a period and M (<c>P. M.</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a listed meridiem or the spaced form.</returns>
    private static bool MeridiemAfter(CueContext cue, int index)
    {
        var next = cue.Next(index);
        if (next < 0)
        {
            return false;
        }

        var word = cue.Word(next);
        if (cue.Data.TryGetZone(word, out var zone) && zone.Kind == ZoneKind.Meridiem)
        {
            return true;
        }

        return word.Length == 1 && (char.ToLowerInvariant(word[0]) is 'a' or 'p') && next + 2 < cue.Count
            && cue.Text[cue[next + 1].Start] == '.' && cue.Word(next + 2).Equals("m", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Gets the word of a hyphen spaced between two numbers (<c>5 - 10</c>): "minus" after a calculation verb, before an equals sign or between anything but plain numbers, otherwise a range, "through" for a contiguous set (T-04.7 to T-04.9).
    /// </summary>
    private static string SpacedDashWord(CueContext cue, int index, int before, int after)
    {
        var plain = cue[before].Shape == PieceShape.Digits && cue[after].Shape == PieceShape.Digits && cue[before].PrefixLength == 0 && cue[after].PrefixLength == 0;
        if (!plain || cue.PreviousIs(CueGroup.Calculation, before) || EqualsAfter(cue, index) || !NumericReadings.IsRange(cue.Word(before), cue.Word(after)))
        {
            return "minus";
        }

        return cue.PreviousIs(CueGroup.Contiguous, before) ? "through" : "to";
    }

    /// <summary>
    ///     Gets the word between the two numbers of a range.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="contiguous">Whether a contiguous-set noun stands before the piece.</param>
    /// <returns><c>through</c> for a contiguous set, <c>and</c> after <c>between</c>, otherwise <c>to</c>.</returns>
    private static string RangeConnector(CueContext cue, int index, bool contiguous)
    {
        if (contiguous)
        {
            return "through";
        }

        var previous = cue.Previous(index);
        return previous >= 0 && cue.Word(previous).Equals("between", StringComparison.OrdinalIgnoreCase) ? "and" : "to";
    }

    /// <summary>
    ///     Tells whether a month name stands directly before a piece, a period of an abbreviation looked through (<c>Jan. 1-3</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a month before the piece.</returns>
    private static bool IsMonthBefore(CueContext cue, int index) => IsMonth(cue, SkipBefore(cue, index, 1));

    /// <summary>
    ///     Tells whether three dashed groups look like a date: two groups of at most two digits and the others of two or four.
    /// </summary>
    /// <param name="groups">The three digit groups.</param>
    /// <returns><see langword="true"/> for the shapes <c>2024-13-01</c> and <c>13-13-2024</c>, not for a phone or SSN shape.</returns>
    private static bool IsDateLiteralShape(string[] groups) =>
        groups.Length == 3 && groups[1].Length <= 2 && groups[0].Length is <= 2 or 4 && groups[2].Length is <= 2 or 4;

    /// <summary>
    ///     Tells whether a piece of digits is counted: a counted noun, magnitude word, unit, currency or percent follows it.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> when the word after the piece makes it a quantity.</returns>
    private static bool IsCountedAfter(CueContext cue, int index)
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
    ///     Tells whether four digits are a round hundred from 1100 to 9900: not a thousand, not starting with 0.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns><see langword="true"/> for <c>1500</c>, not for <c>2000</c> or <c>0100</c>.</returns>
    private static bool IsRoundHundred(ReadOnlySpan<char> digits) =>
        digits.Length == 4 && digits[0] != '0' && digits[1] != '0' && digits[2..].SequenceEqual("00");

    /// <summary>
    ///     Reads a bare digit group an identifier cue decided (T-01.1): a listed service code after a call cue as listed, otherwise by T-02.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns>The reading.</returns>
    private static Reading IdentifierReading(CueContext cue, int index)
    {
        var piece = cue[index];
        if (cue.PreviousIs(CueGroup.Phone, index) && cue.Data.TryGetIdiom(cue.Word(index), out var service) && service.Kind == IdiomKind.Service)
        {
            return Spoken(piece, "I-09", "T-01.1", service.Spoken);
        }

        var (words, rule) = IdentifierDigits(cue.SpanOf(index), afterLetterCode: false);
        var idea = rule is "T-02.1" or "T-02.default" ? "I-60" : "I-61";
        return Spoken(piece, idea, rule, words);
    }

    /// <summary>
    ///     Tells whether a cue makes a bare digit group an identifier: a head word, a call cue, a street, a letter code or such a word after a copula.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for an identifier cue.</returns>
    private static bool IsIdentifierCue(CueContext cue, int index)
    {
        var previous = cue.Previous(index);
        return cue.PreviousIs(CueGroup.Identifier, index) || cue.PreviousIs(CueGroup.Phone, index) || IsStreetNumber(cue, index)
            || IsStreetWord(cue, previous) || IsLetterCode(cue, previous) || IsCopulaCue(cue, index, CueGroup.Identifier);
    }

    /// <summary>
    ///     Tells whether a street type follows a number, directly or after one or two capitalized name words (<c>110 Broad St.</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the number.</param>
    /// <returns><see langword="true"/> for a street number.</returns>
    private static bool IsStreetNumber(CueContext cue, int index)
    {
        var first = cue.Next(index);
        var second = first >= 0 && IsCapitalized(cue, first) ? cue.Next(first) : -1;
        return IsStreetWord(cue, first)
            || (second >= 0 && (IsStreetWord(cue, second) || (IsCapitalized(cue, second) && IsStreetWord(cue, cue.Next(second)))));
    }

    /// <summary>
    ///     Tells whether a piece is a street type (<c>St</c>, <c>Ave</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece; negative for none.</param>
    /// <returns><see langword="true"/> for a word listed as a street type.</returns>
    private static bool IsStreetWord(CueContext cue, int neighbor) =>
        neighbor >= 0 && cue[neighbor].Shape == PieceShape.Word && cue.Data.GetPlaces(cue.Word(neighbor)).Any(place => place.Kind == PlaceKind.Street);

    /// <summary>
    ///     Tells whether a piece is a word that starts with a capital letter.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece.</param>
    /// <returns><see langword="true"/> for a capitalized word.</returns>
    private static bool IsCapitalized(CueContext cue, int neighbor) => cue[neighbor].Shape == PieceShape.Word && char.IsUpper(cue.Text[cue[neighbor].Start]);

    /// <summary>
    ///     Tells whether a piece is a letter code (<c>NGC</c>, <c>GTX</c>, <c>HD</c>): two or more capitals that are no ordinary word or month.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece; negative for none.</param>
    /// <returns><see langword="true"/> for a letter code.</returns>
    private static bool IsLetterCode(CueContext cue, int neighbor) =>
        neighbor >= 0
        && (cue[neighbor].Shape is PieceShape.Capitals or PieceShape.Roman)
        && cue[neighbor].Length >= 2
        && !IsMonth(cue, neighbor)
        && !Array.Exists(WordCueGroups, group => cue.IsCue(group, neighbor, CuePosition.Before));

    /// <summary>
    ///     Tells whether a cue group has a word before a copula that stands before the piece (<c>The code is 2134</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="group">The cue group.</param>
    /// <returns><see langword="true"/> for a cue word, a verb of the auxiliary list, then the piece.</returns>
    private static bool IsCopulaCue(CueContext cue, int index, CueGroup group)
    {
        var verb = cue.Previous(index);
        return verb >= 0 && cue.IsCue(CueGroup.Auxiliary, verb, CuePosition.Either) && cue.PreviousIs(group, verb);
    }

    /// <summary>
    ///     Tells whether four digits are a military time by their cue: a time word after (not after a duration or quantity word), or a time word before and a round hour with a leading zero.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="digits">The digits.</param>
    /// <returns><see langword="true"/> for a military time.</returns>
    private static bool IsMilitaryTimeCue(CueContext cue, int index, ReadOnlySpan<char> digits) =>
        NumericReadings.IsMilitaryTime(digits)
        && ((cue.NextIs(CueGroup.Time, index) && !cue.PreviousIs(CueGroup.Duration, index) && !cue.PreviousIs(CueGroup.Quantity, index))
            || (cue.PreviousIs(CueGroup.Time, index) && digits[0] == '0' && digits[2..].SequenceEqual("00")));

    /// <summary>
    ///     Tells whether a year cue makes a bare digit group a year (T-01.4): three digits only with an era word after, four digits by any year cue.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="digits">The digits.</param>
    /// <param name="counted">Whether a counted noun, unit or magnitude word follows, which cancels the cue unless the number dates the noun (<c>1995 dollars</c>).</param>
    /// <returns><see langword="true"/> for a year.</returns>
    private static bool IsYearCue(CueContext cue, int index, ReadOnlySpan<char> digits, bool counted)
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
    private static bool HasYearCue(CueContext cue, int index) =>
        cue.PreviousIs(CueGroup.Year, index) || cue.NextIs(CueGroup.Year, index) || cue.PreviousIs(CueGroup.Determiner, index)
        || IsDateContextBefore(cue, index) || IsEventYear(cue, index) || IsCopulaCue(cue, index, CueGroup.Year) || IsYearList(cue, index)
        || IsTitleBefore(cue, index) || IsYearAfterComma(cue, index) || IsLabelBefore(cue, index)
        || (cue.NextIs(CueGroup.Auxiliary, index) && cue.StartsSentence(index));

    /// <summary>
    ///     Tells whether a number is a value although a year cue stands before it: a quantity noun and "of" (<c>population of 1812</c>) or a joining word after a number that is no year (<c>1 to 1999</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a value context.</returns>
    private static bool IsValueContext(CueContext cue, int index)
    {
        var joiner = cue.Previous(index);
        var earlier = cue.Previous(joiner);
        if (joiner < 0 || earlier < 0 || !cue.IsCue(CueGroup.FunctionWord, joiner, CuePosition.Either))
        {
            return false;
        }

        var ofQuantity = cue.Word(joiner).Equals("of", StringComparison.OrdinalIgnoreCase) && cue.IsCue(CueGroup.Quantity, earlier, CuePosition.Before);
        return ofQuantity || (cue[earlier].Shape is PieceShape.Digits or PieceShape.Number && cue[earlier].Length != 4);
    }

    /// <summary>
    ///     Tells whether a month, or a day after a month, stands before a piece, commas and periods looked through (<c>Dec 25, 2024</c>, <c>Mar. 2024</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a date context.</returns>
    private static bool IsDateContextBefore(CueContext cue, int index)
    {
        var before = SkipBefore(cue, index, 2);
        if (before < 0)
        {
            return false;
        }

        var isDay = cue[before].Shape == PieceShape.Ordinal || (cue[before].Shape == PieceShape.Digits && cue[before].Length <= 2);
        return IsMonth(cue, before) || (isDay && IsMonth(cue, SkipBefore(cue, before, 1)));
    }

    /// <summary>
    ///     Gets the piece before an index, looking through up to a number of comma and period pieces.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="hops">The most punctuation pieces to look through.</param>
    /// <returns>The index of the piece, or -1 when the text starts.</returns>
    private static int SkipBefore(CueContext cue, int index, int hops)
    {
        var before = index - 1;
        for (var hop = 0; hop < hops && before >= 0 && cue[before].Shape == PieceShape.Punct && (cue.Text[cue[before].Start] is ',' or '.'); hop++)
        {
            before--;
        }

        return before;
    }

    /// <summary>
    ///     Tells whether a piece is a month name or abbreviation in any case.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="neighbor">The index of the piece; negative for none.</param>
    /// <returns><see langword="true"/> for a month.</returns>
    private static bool IsMonth(CueContext cue, int neighbor) =>
        neighbor >= 0 && cue.Data.TryGetCalendar(cue.Word(neighbor), out var entry) && entry.Kind == CalendarKind.Month;

    /// <summary>
    ///     Tells whether an approximator before a number follows an event word (<c>built about 1999</c>, <c>fell around 1066</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for an approximate date of an event.</returns>
    private static bool IsEventYear(CueContext cue, int index)
    {
        var approximator = cue.Previous(index);
        if (!cue.IsCue(CueGroup.Approximator, approximator, CuePosition.Before))
        {
            return false;
        }

        var second = cue.Previous(approximator);
        return cue.IsCue(CueGroup.Event, second, CuePosition.Before) || cue.IsCue(CueGroup.Event, cue.Previous(second), CuePosition.Before);
    }

    /// <summary>
    ///     Tells whether a joining word follows a year that a cue explains (<c>between 1984 and 1993</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for the second year of a list.</returns>
    private static bool IsYearList(CueContext cue, int index)
    {
        var joiner = cue.Previous(index);
        var earlier = cue.Previous(joiner);
        return joiner >= 0 && earlier >= 0 && cue.IsCue(CueGroup.FunctionWord, joiner, CuePosition.Either)
            && cue[earlier].Shape == PieceShape.Digits && cue[earlier].Length == 4 && (cue.PreviousIs(CueGroup.Year, earlier) || IsDateContextBefore(cue, earlier));
    }

    /// <summary>
    ///     Tells whether a capitalized word that starts no sentence stands before a number (<c>Windows Server 2022</c>, <c>Paris 2024</c>), the title of a work or event.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a title before.</returns>
    private static bool IsTitleBefore(CueContext cue, int index)
    {
        var previous = cue.Previous(index);
        return previous >= 0 && IsCapitalized(cue, previous) && !cue.StartsSentence(previous);
    }

    /// <summary>
    ///     Tells whether a comma stands before a number after a name, an abbreviation, a year or a year word (<c>Smith et al., 1996</c>, <c>Montana, 2023</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a title comma or a year list.</returns>
    private static bool IsYearAfterComma(CueContext cue, int index)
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
    ///     Tells whether a year word and a colon stand before a number (<c>Year: 2026</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns><see langword="true"/> for a labeled year.</returns>
    private static bool IsLabelBefore(CueContext cue, int index) =>
        index >= 2 && cue[index - 1].Shape == PieceShape.Punct && cue.Text[cue[index - 1].Start] == ':' && cue.IsCue(CueGroup.Year, index - 2, CuePosition.Before);
}
