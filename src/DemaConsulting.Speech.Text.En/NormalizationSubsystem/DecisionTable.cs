using System.Globalization;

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
        return GroupOf(cue, index) switch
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
            PieceShape.Punct => (cue.SpanOf(index)[0] is '(' or '[') ? 12 : -1,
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

    /// <summary>
    ///     T-05 Slash between numbers (<c>/</c>): idiom, date, old money, fraction, out of, ratio, score, counter, blood pressure (I-25, I-29, I-33, I-35 to I-37).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Slash"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading Slash(CueContext cue, int index)
    {
        // T-05.1 Idiom on L-17 is written in the next stage

        // T-05.2 Three groups: the date test T-00 (month first, then day first; also Feb 30); no valid order says "slash"
        if (IsDateShaped(cue, index))
        {
            return NumericDate(cue, index);
        }

        // T-05.3 to T-05.9 are written in the next stage
        return Default(cue, index, "T-05.default");
    }

    /// <summary>
    ///     T-06 Colon between numbers (<c>:</c>): duration, ratio, score, citation, clock time (I-26, I-27, I-35, I-36, I-39, I-66).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Colon"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading Colon(CueContext cue, int index)
    {
        // T-06.1 to T-06.5 are written in the next stage
        return Default(cue, index, "T-06.default");
    }

    /// <summary>
    ///     T-07 <c>x</c>, <c>×</c>, <c>^</c> and exponents: times, variable, by, idiom, squared (I-35, I-37, I-44, I-45).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Times"/>, <see cref="PieceShape.Power"/> or <see cref="PieceShape.Scientific"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading TimesAndExponents(CueContext cue, int index)
    {
        // T-07.1 to T-07.8 are written in the next stage
        return Default(cue, index, "T-07.default");
    }

    /// <summary>
    ///     T-08 A letter or short word after a number, or in an address: letter label, K name, inches, meters, seconds, decade, unit, state, direction (I-15, I-23, I-27, I-29, I-31, I-32, I-49, I-51, I-55).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.DigitsLetters"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading LetterAfterNumber(CueContext cue, int index)
    {
        // T-08.1 to T-08.10 are written in the next stage
        return Default(cue, index, "T-08.default");
    }

    /// <summary>
    ///     T-09 Roman numerals: size, regnal, head word, code, era, <c>WWI</c>, letters (I-41, I-42, I-49, I-65).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Roman"/> piece (capital Roman numeral letters).</param>
    /// <returns>The reading.</returns>
    private static Reading Roman(CueContext cue, int index)
    {
        // T-09.1 to T-09.7 are written in the next stage

        // T-09.8 Default: letters (I-65), or left alone; a Roman-shaped capital word that is no numeral (MD, XL, CD, MIX)
        // is an abbreviation, an initialism or a word, which group T-10 decides
        return AbbreviationOrWord(cue, index);
    }

    /// <summary>
    ///     T-10 Abbreviation, initialism or word: chat, text-speak, Latin, unit, place, title, acronym, initialism (I-08, I-13, I-46 to I-49, I-52, I-58).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word, capitals, dotted letters or compound piece.</param>
    /// <returns>The reading.</returns>
    private static Reading AbbreviationOrWord(CueContext cue, int index)
    {
        // T-10.1 to T-10.9 are written in the next stage (the abbreviation readings set Reading.Role and PeriodEnd, which the
        // sentence-break policy of the engine turns into break edits)

        // T-10.10 Default: left as written (I-08)
        return Default(cue, index, "T-10.default");
    }

    /// <summary>
    ///     T-11 Hyphens: between digit groups, inside a URL or flag, standalone <c>--</c>, prefix and kebab hyphens (I-16, I-17, I-22, I-57).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Hyphenated"/> piece or a run of hyphens.</param>
    /// <returns>The reading.</returns>
    private static Reading Hyphens(CueContext cue, int index)
    {
        // T-11.1 to T-11.5 are written in the next stage

        // T-11.6 Default: unchanged (a compound word)
        return Default(cue, index, "T-11.default");
    }

    /// <summary>
    ///     T-12 Marks, brackets and symbols: list labels, legends, emoticons, <c>(?)</c>, bracketed numbers, footnote stars, operators, symbol table (I-02, I-04, I-05, I-07, I-44, I-50, I-53, I-54).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a symbol, emoticon, hash or approximation piece, or of an opening bracket.</param>
    /// <returns>The reading.</returns>
    private static Reading MarksAndSymbols(CueContext cue, int index)
    {
        // T-12.1 to T-12.7 are written in the next stage

        // T-12.8 Default: every other symbol by the symbol table (I-53)
        return Default(cue, index, "T-12.default");
    }

    /// <summary>
    ///     T-13 A month word that may be a plain word: counted noun, sentence boundary, <c>Month d</c>, <c>the Mar.</c> (I-13, I-25).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a month word with a day number beside it.</param>
    /// <returns>The reading.</returns>
    private static Reading MonthWord(CueContext cue, int index)
    {
        // T-13.1 to T-13.4 are written in the next stage

        // T-13.5 Default: the word
        return Default(cue, index, "T-13.default");
    }

    /// <summary>
    ///     T-14 Dialects: URL, code, markup, prose (I-03, I-16, I-17, I-50, I-53).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a hex, URL, e-mail, domain, path, flag, tag, entity or mixed piece.</param>
    /// <returns>The reading.</returns>
    private static Reading Dialect(CueContext cue, int index)
    {
        // T-14.1 to T-14.4 (placeholder, URL, code, markup) are written in the next stage

        // T-14.5 Default: prose
        return Default(cue, index, "T-14.default");
    }

    /// <summary>
    ///     T-15 Currency, percent, measure: currency, modulo, percent, unit, magnitude, plain number (I-29 to I-32, I-43, I-44).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a number, a currency-prefixed number or a percent piece.</param>
    /// <returns>The reading.</returns>
    private static Reading CurrencyPercentMeasure(CueContext cue, int index)
    {
        // T-15.1 to T-15.6 are written in the next stage

        // T-15.7 Default: plain number (I-43)
        return Default(cue, index, "T-15.default");
    }

    /// <summary>
    ///     T-16 Apostrophe s after a letter or number: decade plural, year possessive, cardinal possessive, possessive, plural (I-55, I-56, I-59, I-62).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.ApostropheS"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading ApostropheS(CueContext cue, int index)
    {
        // T-16.1 to T-16.4 are written in the next stage

        // T-16.5 Default: plural (I-55)
        return Default(cue, index, "T-16.default");
    }

    /// <summary>
    ///     T-17 Letter-digit token: formula or identifier (I-23, I-24).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.LetterDigit"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading LetterDigit(CueContext cue, int index)
    {
        // T-17.1 Every capital group is a chemical element symbol and a digit follows one (H2O): formula (I-24), written in the next stage

        // T-17.2 Default: letter-digit identifier (I-23)
        return Default(cue, index, "T-17.default");
    }

    /// <summary>
    ///     T-18 Camel and Pascal case words (R27): established name, split, known word, proper-name piece, spelled piece (I-65).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Camel"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading CamelCase(CueContext cue, int index)
    {
        // T-18.1 to T-18.4 are written in the next stage

        // T-18.5 Default: any other piece is spelled letter by letter
        return Default(cue, index, "T-18.default");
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
        (IsDayNumber(cue, cue.Next(index)) || IsDayNumber(cue, cue.Previous(index)))
        && cue.Data.TryGetCalendar(cue.Word(index), out var entry)
        && entry.Kind == CalendarKind.Month;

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
