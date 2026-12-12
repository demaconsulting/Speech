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
    ///     T-01 Bare digit group of 3 or more digits (I-09, I-10, I-26, I-59 to I-62); T-02 (identifier digits) is entered from here.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Digits"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading BareDigits(CueContext cue, int index)
    {
        // T-01.1 to T-01.7 (identifier cue, value, military time, year cue, quantity, bare number, digit by digit) are written in
        // the next stage; T-01.1 will hand the identifier case to T-02, which is consulted for every group until then
        var identifier = IdentifierDigits(cue, index);
        return identifier.Changes ? identifier : Default(cue, index, "T-01.default");
    }

    /// <summary>
    ///     T-02 Identifier reading of 3 or more digits (I-60, I-61): digit by digit, a digit and a pair, N hundred, pairs.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece an identifier cue decided.</param>
    /// <returns>The reading.</returns>
    private static Reading IdentifierDigits(CueContext cue, int index)
    {
        // T-02.1 to T-02.5 are written in the next stage; the readings they call are Verbalizers.Digits, Grouped and FourDigitIdentifier
        return Default(cue, index, "T-02.default");
    }

    /// <summary>
    ///     T-03 Dotted digit groups (<c>.</c>): version, section number, identifier, phone, time, date, IP address, decimal (I-19 to I-21, I-25, I-26, I-39, I-43, I-64).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Dotted"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading Dotted(CueContext cue, int index)
    {
        // T-03.1 to T-03.5 (version cue, section, hash, phone shape, clock time) are written in the next stage

        // T-03.6 Three groups with a 4-digit year last, or three zero-padded 2-digit groups: the date test T-00 (a year-first
        // dotted shape is a version, so it is not date-shaped)
        if (IsDateShaped(cue, index))
        {
            return NumericDate(cue, index);
        }

        // T-03.7 to T-03.10 (IP address, euro thousands, two groups, version default) are written in the next stage
        return Default(cue, index, "T-03.default");
    }

    /// <summary>
    ///     T-04 Dashed digit groups (<c>-</c>, en dash): date, identifier, phone, SSN and ISBN, list, score, range, minus (I-21, I-22, I-25, I-34, I-36, I-44).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <see cref="PieceShape.Dashed"/> piece.</param>
    /// <returns>The reading.</returns>
    private static Reading Dashed(CueContext cue, int index)
    {
        // T-04.1 Three groups that pass the date test T-00 (yyyy-mm-dd, mm-dd-yyyy, dd-mm-yyyy): a date; no valid order says
        // "dash" between the groups
        if (IsDateShaped(cue, index))
        {
            return NumericDate(cue, index);
        }

        // T-04.2 to T-04.10 are written in the next stage
        return Default(cue, index, "T-04.default");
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
}
