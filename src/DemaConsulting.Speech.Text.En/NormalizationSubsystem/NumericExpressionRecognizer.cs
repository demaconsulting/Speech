using System.Globalization;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The order of the day and the month in a numeric date whose first part is not a four-digit year
///     (<c>07/12/2026</c>, <c>7/12/26</c>, <c>07-12-2026</c>).
/// </summary>
/// <remarks>
///     Only a date that is valid in both orders (both parts 1 to 12) depends on the order; a date with a
///     part above 12 is read in the only valid order, and a year-first date (<c>2026-12-07</c>) is always
///     year, month, day.
/// </remarks>
internal enum DateFieldOrder
{
    /// <summary>The first part is the month (<c>07/12/2026</c> is July twelfth).</summary>
    MonthFirst = 0,

    /// <summary>The first part is the day (<c>07/12/2026</c> is the seventh of December).</summary>
    DayFirst = 1,
}

/// <summary>
///     One replacement a numeric match asks for: the exact source characters it covers and how
///     they are spoken.
/// </summary>
/// <param name="Start">The UTF-16 offset of the first covered character.</param>
/// <param name="Length">The number of covered UTF-16 code units; positive.</param>
/// <param name="Spoken">The spoken words: lowercase letters and single spaces (capitals only in month names, the separate spelled meridiem span <c>P M</c> or <c>A M</c>, the spelled pre-release tag <c>R C</c>, <c>Celsius</c> and <c>Fahrenheit</c>), an apostrophe only in <c>o'clock</c>, never a digit.</param>
/// <param name="Kind">One of <see cref="NormalizationKind.Number"/>, <see cref="NormalizationKind.Currency"/>, <see cref="NormalizationKind.DateTime"/> or <see cref="NormalizationKind.Unit"/>; the one spelled capital letter glued to a number (<c>10K</c>) or joined by a hyphen (<c>033-D</c>, whose span covers the hyphen and the letter) is <see cref="NormalizationKind.Initialism"/>, and so is the spelled pre-release tag <c>-rc</c> of a version. The word <i>version</i> over a glued marker (<c>v1.2.3</c>) and the hyphen and word of any other pre-release tag (<c>-beta</c>) are <see cref="NormalizationKind.Symbol"/>. A <c>DateTime</c> span whose spoken text is a letter sequence (the meridiem letters) is the spelled span; a glued meridiem is always its own span, never part of the words of the number.</param>
internal readonly record struct NumericSpan(int Start, int Length, string Spoken, NormalizationKind Kind);

/// <summary>
///     The outcome of recognizing a numeric expression at one token: its replacement spans (one or
///     two in nearly every case; one per digit group for a phone number or identifier),
///     the number of tokens the expression consumed, and the counts it asks the pass to record.
/// </summary>
/// <remarks>
///     A plain value (no heap data besides the spoken strings) for up to two spans: the recognizer
///     never allocates a list per token. Only the hyphen-separated digit groups of a phone number
///     or identifier, which need one span per group, carry an array. A match with no spans and
///     <see cref="Fallback"/> set means the token looks numeric but is left as written because it
///     is outside the documented limits or shapes.
/// </remarks>
internal readonly struct NumericMatch
{
    /// <summary>The first span.</summary>
    private readonly NumericSpan _first;

    /// <summary>The second span, when <see cref="SpanCount"/> is 2.</summary>
    private readonly NumericSpan _second;

    /// <summary>All spans, when <see cref="SpanCount"/> is more than 2; otherwise <see langword="null"/>.</summary>
    private readonly NumericSpan[]? _all;

    /// <summary>
    ///     Initializes a new match.
    /// </summary>
    /// <param name="first">The first span (ignored when <paramref name="spanCount"/> is 0).</param>
    /// <param name="second">The second span (ignored unless <paramref name="spanCount"/> is at least 2).</param>
    /// <param name="all">Every span when <paramref name="spanCount"/> is more than 2; otherwise <see langword="null"/>.</param>
    /// <param name="spanCount">The number of spans.</param>
    /// <param name="tokensConsumed">The number of tokens the expression covers from the starting token, at least 1.</param>
    /// <param name="ambiguous">Whether the reading chose a documented default among competing readings.</param>
    /// <param name="fallback">Whether the expression hit a documented limit or an unsupported numeric shape.</param>
    /// <param name="periodUnit">Whether the last span is a unit token that may carry an abbreviation period.</param>
    internal NumericMatch(NumericSpan first, NumericSpan second, NumericSpan[]? all, int spanCount, int tokensConsumed, bool ambiguous, bool fallback, bool periodUnit)
    {
        _first = first;
        _second = second;
        _all = all;
        SpanCount = spanCount;
        TokensConsumed = tokensConsumed;
        Ambiguous = ambiguous;
        Fallback = fallback;
        PeriodUnit = periodUnit;
    }

    /// <summary>Gets the number of spans: 0 (only a fallback), 1 or 2.</summary>
    internal int SpanCount { get; }

    /// <summary>Gets the number of tokens the expression consumed, counted from the starting token; at least 1.</summary>
    internal int TokensConsumed { get; }

    /// <summary>Gets a value that indicates whether the reading is to be counted as ambiguous (at most one count per match).</summary>
    internal bool Ambiguous { get; }

    /// <summary>Gets a value that indicates whether the expression is to be counted as a numeric fallback.</summary>
    internal bool Fallback { get; }

    /// <summary>
    ///     Gets a value that indicates whether the last span covers a unit token that may be
    ///     followed by, or may itself end with, an abbreviation period (<c>ft.</c>, <c>lbs</c> and
    ///     <c>.</c>), so the normalizer applies its period and sentence rules to it.
    /// </summary>
    internal bool PeriodUnit { get; }

    /// <summary>
    ///     Gets one span.
    /// </summary>
    /// <param name="index">The span's index, below <see cref="SpanCount"/>.</param>
    /// <returns>The span.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not below <see cref="SpanCount"/>.</exception>
    internal NumericSpan this[int index]
    {
        get
        {
            if ((uint)index >= (uint)SpanCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            if (_all is not null)
            {
                return _all[index];
            }

            return index == 0 ? _first : _second;
        }
    }
}

/// <summary>
///     Recognizes the numeric expressions of English text - numbers, ordinals, decimals,
///     fractions, years and decades, currency, percent, units, times, dates, digit groups - at a
///     token, and says how each token of the expression is spoken.
/// </summary>
/// <remarks>
///     <para>
///     Every scanner is hand written, reads each token's characters at most a constant number
///     of times, and never backtracks; there is no regular expression anywhere. A token longer
///     than <see cref="MaxTokenLength"/> characters is never scanned (a numeric-looking one is a
///     fallback), a number has at most <see cref="MaxGroups"/> separator-delimited digit groups,
///     and the digit-count limits of <see cref="NumberVerbalizer"/> apply (a cardinal up to 15
///     digits, 16 to 64 digits read digit by digit and counted as a fallback, more left as
///     written). Look-behind and look-ahead are bounded to three tokens, and a date context
///     never crosses a sentence boundary the normalizer keeps (only the period of a month
///     abbreviation such as <c>Jan.</c> continues a date; the period after a full month name
///     or <c>May</c> ends the sentence).
///     </para>
///     <para>
///     The recognizer follows the per-token decomposition rule: it never produces a span that
///     contains whitespace, never a <c>;</c>, and a <c>,</c> or <c>:</c> only between two ASCII
///     digits. A construct of several tokens becomes several spans in source order - one per
///     token, or one for a currency symbol (or an apostrophe) with the adjacent number token -
///     never reordered and never merged across a gap. Only the ASCII digits <c>0-9</c> make a
///     number. All rules are en-US (<c>,</c> thousands, <c>.</c> decimal); the one exception is the day/month order of an
///     ambiguous numeric date (<c>07/12/2026</c>), which is month before day unless the caller passes a
///     <see cref="DateFieldOrder"/>.
///     The class is stateless and thread-safe; all tables are read-only.
///     </para>
/// </remarks>
internal static class NumericExpressionRecognizer
{
    /// <summary>The longest token that is scanned; a longer numeric-looking token is a fallback.</summary>
    internal const int MaxTokenLength = 128;

    /// <summary>The largest number of digit groups (digits separated by one punctuation character) in one number.</summary>
    internal const int MaxGroups = 8;

    /// <summary>The most digits of a country code after the plus sign of an international telephone number.</summary>
    private const int MaxCountryCodeDigits = 3;

    /// <summary>The fewest digits, country code included, of an international telephone number.</summary>
    private const int MinInternationalDigits = 8;

    /// <summary>The most digits, country code included, of an international telephone number (the limit of E.164).</summary>
    private const int MaxInternationalDigits = 15;

    /// <summary>The most tokens that one telephone number covers: a group, its brackets and its separators.</summary>
    private const int MaxPhoneTokens = 3 * MaxGroups;

    /// <summary>The longest neighbor token that is examined as a word (unit, month, cue word).</summary>
    private const int MaxWordLength = 16;

    /// <summary>The full month names, January first.</summary>
    private static readonly string[] MonthNameTable =
    [
        "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December",
    ];

    /// <summary>The month abbreviations, written without a period.</summary>
    private static readonly string[] MonthAbbreviationTable =
    [
        "Jan", "Feb", "Mar", "Apr", "Jun", "Jul", "Aug", "Sep", "Sept", "Oct", "Nov", "Dec",
    ];

    /// <summary>The words directly before a four-digit number that make it a year.</summary>
    private static readonly string[] YearCues =
    [
        "in", "since", "until", "till", "by", "during", "circa", "before", "after", "year",
    ];

    /// <summary>
    ///     The words directly before a four-group dotted number that make it a version and not an address (<c>build
    ///     1.10.2.3</c>). A closed list of the words that introduce a version number.
    /// </summary>
    private static readonly string[] VersionCues =
    [
        "version", "release", "build", "revision", "ver", "rev",
    ];

    /// <summary>
    ///     The pre-release tags that may follow a version after a hyphen (<c>1.2.3-beta</c>), compared in any case. A closed
    ///     list of the pre-release identifiers of a semantic version that are words; a tag with a number or a further group
    ///     (<c>-rc1</c>, <c>-alpha.2</c>) is not on it.
    /// </summary>
    private static readonly string[] PreReleaseTags =
    [
        "alpha", "beta", "rc", "preview", "dev", "snapshot", "nightly", "final", "stable",
    ];

    /// <summary>
    ///     The words directly before a four-digit number that make it a quantity. An approximator (<c>about</c>,
    ///     <c>around</c>, <c>approximately</c>, <c>roughly</c>) is not one: it approximates a date as readily as a count
    ///     (<c>around 1989</c>, <c>around 1989 people</c>), so what follows the number decides.
    /// </summary>
    private static readonly string[] QuantityCues =
    [
        "over", "under", "nearly", "exactly", "only", "just",
        "almost", "than", "all", "some", "another", "these", "those", "many", "few", "total",
    ];

    /// <summary>The nouns directly after a four-digit number that make it a quantity.</summary>
    private static readonly string[] QuantityNouns =
    [
        "people", "persons", "users", "items", "words", "steps", "times", "days", "hours", "minutes", "seconds",
        "dollars", "euros", "pounds", "miles", "feet", "meters", "kilometers", "units", "pieces", "copies",
        "cases", "points", "votes", "members", "students", "employees", "customers", "participants",
        "visitors", "calories", "years",
    ];

    /// <summary>The eras that, directly after a number, make it a year.</summary>
    private static readonly string[] EraWords = ["AD", "A.D.", "BC", "B.C.", "BCE", "CE"];

    /// <summary>The magnitude words that follow a number (<c>5 million</c>).</summary>
    private static readonly string[] MagnitudeWords = ["thousand", "million", "billion", "trillion"];

    /// <summary>
    ///     The units that may follow a number; matching is case-sensitive. Each written form here is not an English word
    ///     after a number, so it is read wherever it follows one; the single letters and <c>in</c> are in
    ///     <see cref="StrictUnitTable"/>.
    /// </summary>
    private static readonly UnitEntry[] UnitTable =
    [
        new("nm", "nanometer", "nanometers", false),
        new("\u00B5m", "micrometer", "micrometers", false),
        new("\u03BCm", "micrometer", "micrometers", false),
        new("mm", "millimeter", "millimeters", false),
        new("cm", "centimeter", "centimeters", false),
        new("km", "kilometer", "kilometers", false),
        new("m/s", "meter per second", "meters per second", false),
        new("km/s", "kilometer per second", "kilometers per second", false),
        new("kph", "kilometer per hour", "kilometers per hour", false),
        new("rpm", "revolution per minute", "revolutions per minute", false),
        new("\u00B5g", "microgram", "micrograms", false),
        new("\u03BCg", "microgram", "micrograms", false),
        new("mL", "milliliter", "milliliters", false),
        new("cL", "centiliter", "centiliters", false),
        new("dL", "deciliter", "deciliters", false),
        new("Pa", "pascal", "pascals", false),
        new("hPa", "hectopascal", "hectopascals", false),
        new("kPa", "kilopascal", "kilopascals", false),
        new("MPa", "megapascal", "megapascals", false),
        new("GPa", "gigapascal", "gigapascals", false),
        new("psi", "pound per square inch", "pounds per square inch", false),
        new("mW", "milliwatt", "milliwatts", false),
        new("kW", "kilowatt", "kilowatts", false),
        new("MW", "megawatt", "megawatts", false),
        new("GW", "gigawatt", "gigawatts", false),
        new("Wh", "watt hour", "watt hours", false),
        new("kWh", "kilowatt hour", "kilowatt hours", false),
        new("MWh", "megawatt hour", "megawatt hours", false),
        new("GWh", "gigawatt hour", "gigawatt hours", false),
        new("mV", "millivolt", "millivolts", false),
        new("kV", "kilovolt", "kilovolts", false),
        new("mA", "milliampere", "milliamperes", false),
        new("kJ", "kilojoule", "kilojoules", false),
        new("MJ", "megajoule", "megajoules", false),
        new("kN", "kilonewton", "kilonewtons", false),
        new("kcal", "kilocalorie", "kilocalories", false),
        new("dB", "decibel", "decibels", false),
        new("\u00B5s", "microsecond", "microseconds", false),
        new("\u03BCs", "microsecond", "microseconds", false),
        new("ns", "nanosecond", "nanoseconds", false),
        new("sec", "second", "seconds", true),
        new("secs", "second", "seconds", true),
        new("kB", "kilobyte", "kilobytes", false),
        new("PB", "petabyte", "petabytes", false),
        new("Mbps", "megabit per second", "megabits per second", false),
        new("Gbps", "gigabit per second", "gigabits per second", false),
        new("ft", "foot", "feet", true),
        new("Ft", "foot", "feet", true),
        new("yd", "yard", "yards", true),
        new("mi", "mile", "miles", true),
        new("mph", "mile per hour", "miles per hour", false),
        new("km/h", "kilometer per hour", "kilometers per hour", false),
        new("mg", "milligram", "milligrams", false),
        new("kg", "kilogram", "kilograms", false),
        new("lb", "pound", "pounds", true),
        new("lbs", "pound", "pounds", true),
        new("oz", "ounce", "ounces", true),
        new("ml", "milliliter", "milliliters", false),
        new("KB", "kilobyte", "kilobytes", false),
        new("MB", "megabyte", "megabytes", false),
        new("GB", "gigabyte", "gigabytes", false),
        new("TB", "terabyte", "terabytes", false),
        new("Hz", "hertz", "hertz", false),
        new("kHz", "kilohertz", "kilohertz", false),
        new("MHz", "megahertz", "megahertz", false),
        new("GHz", "gigahertz", "gigahertz", false),
        new("ms", "millisecond", "milliseconds", false),
        new("hr", "hour", "hours", true),
        new("hrs", "hour", "hours", true),
        new("min", "minute", "minutes", true),
        new("\u00B0", "degree", "degrees", false),
        new("\u00B0C", "degree Celsius", "degrees Celsius", false),
        new("\u00B0F", "degree Fahrenheit", "degrees Fahrenheit", false),
    ];

    /// <summary>The inch, written <c>in</c> like the preposition.</summary>
    private static readonly UnitEntry Inch = new("in", "inch", "inches", true);

    /// <summary>
    ///     The meter, written <c>m</c> like the letter. The only strict unit that is also read before a noun that follows a
    ///     determiner-led number (<c>the 100 m race</c>, <c>a 10 m drop</c>; see <see cref="IsAttributive"/>).
    /// </summary>
    private static readonly UnitEntry Meter = new("m", "meter", "meters", true);

    /// <summary>
    ///     The units written like a word or a letter (<c>in</c>, <c>m</c>, <c>g</c>, <c>s</c>, <c>l</c>, <c>L</c>, <c>V</c>,
    ///     <c>J</c>), so they are not in <see cref="UnitTable"/>: each is read only where <see cref="TryGetStrictUnitAt"/> finds
    ///     that nothing but a unit can stand there (<c>4 in tall</c>, <c>300 m (</c>, <c>5 m x 5 m</c>, <c>10 s.</c>).
    /// </summary>
    /// <remarks>
    ///     <c>A</c> (the article and the grade), <c>K</c> (the thousand of <c>50K</c>), <c>N</c> and <c>W</c> (the compass
    ///     points of <c>40 N, 74 W</c>) are deliberately not units at all: the letter is spelled.
    /// </remarks>
    private static readonly UnitEntry[] StrictUnitTable =
    [
        Inch,
        Meter,
        new("g", "gram", "grams", true),
        new("s", "second", "seconds", true),
        new("l", "liter", "liters", true),
        new("L", "liter", "liters", true),
        new("V", "volt", "volts", true),
        new("J", "joule", "joules", true),
    ];

    /// <summary>
    ///     The words of a dimension or a rate that make a preceding word-like unit after a number the unit
    ///     (<c>4 in tall</c>, <c>5 m away</c>, <c>3 m per second</c>).
    /// </summary>
    private static readonly string[] DimensionWords = ["tall", "wide", "long", "high", "deep", "thick", "across", "away", "apart", "per"];

    /// <summary>
    ///     The words after a number and the meter (<c>300 m from the station</c>, <c>4 m upstream</c>, <c>5 m of rope</c>)
    ///     that make the <c>m</c> the unit: a closed list of the prepositions and adverbs of a distance, a direction or a
    ///     position, and the compass points. The letter <c>m</c> is not a plausible object before any of them. Keyed by the
    ///     written form, so another letter unit can be added with one line; only <c>m</c> has a list today.
    /// </summary>
    private static readonly Dictionary<string, string[]> ContinuationWords = new(StringComparer.Ordinal)
    {
        ["m"] =
        [
            "from", "to", "of", "above", "below", "beyond", "behind", "ahead", "before", "past", "off", "up", "down", "out",
            "under", "over", "north", "south", "east", "west", "upstream", "downstream", "inland", "offshore",
        ],
    };

    /// <summary>
    ///     The determiners and possessives that, directly before a number, open the attributive frame of a number and a
    ///     unit (<c>a 5 km walk</c>, <c>the 100 m race</c>, <c>her 12 kg bag</c>). <c>each</c> and <c>every</c> are not here:
    ///     <i>every 10 min</i> and <i>each 5 km</i> are the distributive plural far more often than a modifier. A possessive
    ///     <c>'s</c> also opens the frame (<see cref="IsDeterminerAt"/>). A closed grammar-word class, inherent to the rule.
    /// </summary>
    private static readonly string[] AttributiveDeterminers =
    [
        "a", "an", "the", "this", "that", "another", "my", "your", "his", "her", "its", "our", "their", "whose",
    ];

    /// <summary>
    ///     The one word that may stand between the determiner and the number of the attributive frame (<c>the first 100 m
    ///     race</c>, <c>a new 5 kg bag</c>). A closed list of the ordinals and the few modifiers of a number; a modifier
    ///     outside it (<c>a challenging 10 km walk</c>) leaves the unit plural.
    /// </summary>
    private static readonly string[] AttributiveModifiers =
    [
        "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth",
        "next", "last", "final", "new", "same", "other", "whole", "entire", "full", "extra", "additional",
    ];

    /// <summary>
    ///     The words before a possessive <c>'s</c> that make it the contracted <i>is</i> or <i>has</i> (<c>it's 5 km
    ///     uphill</c>, <c>that's 10 m</c>), not a possessive: the <c>'s</c> after one of them does not open the attributive
    ///     frame. A closed grammar-word class.
    /// </summary>
    private static readonly string[] ContractionHosts =
    [
        "it", "he", "she", "that", "this", "there", "here", "what", "who", "where", "when", "why", "how", "let", "one",
    ];

    /// <summary>
    ///     The function words that never head the noun of the attributive frame: the word after the unit is one of them
    ///     when the number and unit is a measure standing alone (<c>300 m of rope</c>, <c>10 km away</c>, <c>5 kg per
    ///     bag</c>, <c>10 km and</c>, <c>the 5 km that</c>). Prepositions, conjunctions, determiners, pronouns, wh-words
    ///     and the adverbs of time, place and degree. A closed grammar-word class, inherent to the rule: no other class
    ///     of word is listed, so every other word (a noun, an adjective, an <c>-ed</c> or <c>-ing</c> form) is taken to
    ///     modify.
    /// </summary>
    private static readonly string[] MeasureFunctionWords =
    [
        // Prepositions, particles and conjunctions
        "of", "in", "on", "at", "by", "for", "from", "to", "with", "without", "into", "onto", "over", "under", "above",
        "below", "through", "across", "along", "around", "about", "against", "among", "between", "behind", "beyond",
        "near", "off", "out", "past", "per", "since", "than", "till", "until", "up", "upon", "within", "via", "as",
        "and", "or", "but", "nor", "so", "yet", "if", "because", "while", "whereas", "although", "though", "unless",
        "whether", "plus", "minus", "versus", "vs", "x", "after", "before", "like", "during", "toward", "towards",
        "inside", "outside", "down", "uphill", "downhill",

        // Determiners, quantifiers, pronouns and wh-words
        "the", "a", "an", "this", "that", "these", "those", "some", "any", "no", "all", "both", "each", "every",
        "either", "neither", "much", "many", "more", "most", "few", "less", "least", "i", "you", "he", "she", "it", "we",
        "they", "me", "him", "her", "us", "them", "my", "your", "his", "its", "our", "their", "there", "here", "which",
        "who", "whom", "whose", "what", "why", "how", "when", "where", "someone", "something", "somebody", "anyone",
        "anything", "everyone", "everything", "nothing", "nobody", "none",

        // Adverbs of time, place and degree
        "then", "also", "not", "just", "only", "even", "still", "already", "again", "too", "very", "quite", "almost",
        "nearly", "soon", "now", "once", "twice", "ago", "later", "earlier", "away", "apart", "ahead", "back", "forward",
        "home", "yesterday", "today", "tomorrow", "tonight", "always", "never", "often", "sometimes", "usually",
        "afterward", "afterwards", "nowadays", "together", "alone", "further", "farther",
    ];

    /// <summary>
    ///     The auxiliary, modal and copula verbs, in every form: the number and unit is then the subject of a clause
    ///     (<c>the 10 km is</c>, <c>a 5 kg can</c>, <c>her 3 m had</c>), not a modifier of a noun. A closed grammar-word
    ///     class, inherent to the rule; the negated contractions (<c>isn't</c>) and the clitic forms are recognized by
    ///     their apostrophe in <see cref="IsNounLike"/>.
    /// </summary>
    private static readonly string[] MeasureAuxiliaries =
    [
        "is", "are", "was", "were", "be", "been", "being", "am", "has", "have", "had", "having", "do", "does", "did",
        "will", "would", "shall", "should", "can", "could", "may", "might", "must", "ought", "seem",
    ];

    /// <summary>
    ///     The finite verbs that take a measure as their subject, in the past and in the third person singular present
    ///     (<c>the 10 km took an hour</c>, <c>the 5 kg costs more</c>). A noun that modifies can never be one of these
    ///     words after a measure, and nothing else tells the verb from the noun without a tagger, which normalization does
    ///     not have (the part of speech of <i>walk</i> in <i>a 5 km walk</i> and of <i>took</i> in <i>the 10 km took</i> is
    ///     the same tag). A closed list, inherent to the rule and extended by one word where a miss is heard: a verb that is
    ///     not listed (<c>the 5 km glimmered</c>) reads the unit singular.
    /// </summary>
    private static readonly string[] MeasureVerbs =
    [
        "took", "ran", "went", "came", "got", "made", "cost", "became", "fell", "rose", "stood", "lay", "left", "kept",
        "held", "saw", "gave", "felt", "grew", "passed", "ended", "began", "started", "followed", "proved", "turned",
        "seemed", "stretched", "extended", "remained", "lasted", "covered", "weighed", "measured", "sat",
        "takes", "costs", "weighs", "measures", "covers", "runs", "lasts", "remains", "seems", "becomes", "means",
        "goes", "comes", "gets", "makes", "stands", "lies", "keeps", "holds", "gives", "grows", "falls", "rises",
        "ends", "begins", "starts", "follows", "proves", "turns", "stretches", "extends", "sits", "feels", "equals",
        "exceeds", "separates",
    ];

    /// <summary>
    ///     The endings after an apostrophe that make a word the clitic form of an auxiliary, a modal or a pronoun
    ///     (<c>isn't</c>, <c>they'll</c>, <c>we've</c>, <c>you're</c>, <c>I'd</c>, <c>I'm</c>): such a word after a measure is
    ///     a clause, never the noun the measure modifies. A closed grammar-word class.
    /// </summary>
    private static readonly string[] CliticEndings = ["t", "ll", "re", "ve", "d", "m"];

    /// <summary>
    ///     The adjectives of a dimension that, directly after the unit, are themselves followed by the noun that the
    ///     measure modifies (<c>a 10 m long pole</c>, <c>a 6 ft tall man</c>): the word after one of them must satisfy the
    ///     same test, so <c>10 m tall</c> with no noun after it stays plural.
    /// </summary>
    private static readonly string[] DimensionAdjectives = ["tall", "wide", "long", "high", "deep", "thick"];

    /// <summary>The currencies, by symbol and code.</summary>
    private static readonly CurrencyEntry[] CurrencyTable =
    [
        new('$', "USD", "dollar", "dollars", "cent", "cents"),
        new('\u20AC', "EUR", "euro", "euros", "cent", "cents"),
        new('\u00A3', "GBP", "pound", "pounds", "penny", "pence"),
        new('\u00A5', "JPY", "yen", "yen", null, null),
    ];

    /// <summary>The denominators a slash form may have to be read as a fraction.</summary>
    private static readonly int[] FractionDenominators = [2, 3, 4, 5, 6, 7, 8, 9, 10, 16, 32, 64, 100];

    /// <summary>The kinds of separator-delimited digit-group shapes of a numeric token.</summary>
    private enum Shape
    {
        /// <summary>An integer, a decimal, or a number with en-US thousands separators.</summary>
        Plain,

        /// <summary>Three or more groups separated by periods (<c>192.168.0.1</c>).</summary>
        Dotted,

        /// <summary>Two groups separated by a colon (<c>5:30</c>).</summary>
        Time,

        /// <summary>Groups separated by slashes (a fraction or a date).</summary>
        Slash,

        /// <summary>Groups separated by hyphens (a range, a phone number, an identifier or a date).</summary>
        Hyphen,

        /// <summary>Only commas and periods, but not a valid en-US number (<c>1,23</c>, <c>1.234,5</c>).</summary>
        Bad,

        /// <summary>Any other mixture of separators; left alone.</summary>
        Other,
    }

    /// <summary>One row of the unit table.</summary>
    /// <param name="Written">The written form, case-sensitive.</param>
    /// <param name="Singular">The spoken singular, used for exactly one.</param>
    /// <param name="Plural">The spoken plural.</param>
    /// <param name="AllowsPeriod">Whether the written form may carry an abbreviation period.</param>
    private readonly record struct UnitEntry(string Written, string Singular, string Plural, bool AllowsPeriod);

    /// <summary>One row of the currency table.</summary>
    /// <param name="Symbol">The currency symbol.</param>
    /// <param name="Code">The three-letter code.</param>
    /// <param name="Singular">The spoken singular of the major unit.</param>
    /// <param name="Plural">The spoken plural of the major unit.</param>
    /// <param name="MinorSingular">The spoken singular of the minor unit, or <see langword="null"/> when the currency has none in use.</param>
    /// <param name="MinorPlural">The spoken plural of the minor unit, or <see langword="null"/>.</param>
    private readonly record struct CurrencyEntry(char Symbol, string Code, string Singular, string Plural, string? MinorSingular, string? MinorPlural);

    /// <summary>
    ///     The scanned state of one numeric token: its optional prefix, its digit groups and the
    ///     text after the digits.
    /// </summary>
    private ref struct Ctx
    {
        /// <summary>The text.</summary>
        internal string Text;

        /// <summary>The tokens of the text.</summary>
        internal ReadOnlySpan<NormalizationToken> Tokens;

        /// <summary>The index of the scanned token.</summary>
        internal int Index;

        /// <summary>The scanned token.</summary>
        internal NormalizationToken Token;

        /// <summary>The token's characters.</summary>
        internal ReadOnlySpan<char> Span;

        /// <summary>The start and length of each digit group, two integers per group, as offsets into <see cref="Span"/>.</summary>
        internal Span<int> Groups;

        /// <summary>Working memory for the digits of an integer part with separators removed.</summary>
        internal Span<char> Scratch;

        /// <summary>The sign: <c>'-'</c>, <c>'+'</c> or <c>'\0'</c> for none (the minus sign U+2212 is normalized to <c>'-'</c>).</summary>
        internal char Sign;

        /// <summary>The currency symbol written before the digits, or <c>'\0'</c>.</summary>
        internal char Symbol;

        /// <summary>The day/month order of an ambiguous numeric date (<c>07/12/2026</c>).</summary>
        internal DateFieldOrder DateOrder;

        /// <summary>Whether a <c>#</c> precedes the digits.</summary>
        internal bool Hash;

        /// <summary>The number of digit groups (an empty group before a leading period counts).</summary>
        internal int GroupCount;

        /// <summary>The offset in <see cref="Span"/> where the text after the digits starts.</summary>
        internal int RestStart;

        /// <summary>Whether the token has more than <see cref="MaxGroups"/> groups.</summary>
        internal bool TooMany;

        /// <summary>Gets the text after the digits.</summary>
        internal readonly ReadOnlySpan<char> Rest => Span[RestStart..];

        /// <summary>Gets one digit group.</summary>
        /// <param name="group">The group's index, below <see cref="GroupCount"/>.</param>
        /// <returns>The group's digits.</returns>
        internal readonly ReadOnlySpan<char> Group(int group) => Span.Slice(Groups[2 * group], Groups[(2 * group) + 1]);

        /// <summary>Gets the separator before a group.</summary>
        /// <param name="group">The group's index, at least 1.</param>
        /// <returns>The separator character.</returns>
        internal readonly char Separator(int group) => Span[Groups[2 * group] - 1];
    }

    /// <summary>The collector of the spans of one match.</summary>
    private struct Builder
    {
        /// <summary>The first span.</summary>
        private NumericSpan _first;

        /// <summary>The second span.</summary>
        private NumericSpan _second;

        /// <summary>Every span after the second, for the one-span-per-group reading of a phone number; <see langword="null"/> until needed.</summary>
        private List<NumericSpan>? _rest;

        /// <summary>The number of spans added.</summary>
        private int _count;

        /// <summary>The number of tokens consumed; set by the caller, at least 1.</summary>
        internal int Consumed;

        /// <summary>Whether the match is ambiguous.</summary>
        internal bool Ambiguous;

        /// <summary>Whether the match is a fallback.</summary>
        internal bool Fallback;

        /// <summary>Whether the last span is a unit token that may carry a period.</summary>
        internal bool PeriodUnit;

        /// <summary>
        ///     Adds a span.
        /// </summary>
        /// <param name="start">The span's start.</param>
        /// <param name="length">The span's length.</param>
        /// <param name="spoken">The spoken words.</param>
        /// <param name="kind">The span's kind.</param>
        internal void Add(int start, int length, string spoken, NormalizationKind kind)
        {
            var span = new NumericSpan(start, length, spoken, kind);
            if (_count == 0)
            {
                _first = span;
            }
            else if (_count == 1)
            {
                _second = span;
            }
            else
            {
                (_rest ??= []).Add(span);
            }

            _count++;
        }

        /// <summary>
        ///     Produces the finished match.
        /// </summary>
        /// <returns>The match.</returns>
        internal readonly NumericMatch ToMatch() => new(_first, _second, _rest is null ? null : [_first, _second, .. _rest], _count, Consumed < 1 ? 1 : Consumed, Ambiguous, Fallback, PeriodUnit);
    }

    /// <summary>
    ///     Tells whether a token is one number with a unit glued to it that the numeric rules read as a measure
    ///     (<c>10m</c>, <c>5kg</c>, <c>3ft</c>, <c>2.5cm</c>): the same reading as for the token on its own, so the unit tables
    ///     stay the single source. A spelled capital after a number (<c>5K</c>) and a letter that is not a unit are not a
    ///     measure.
    /// </summary>
    /// <param name="token">The token's characters.</param>
    /// <returns><see langword="true"/> when the token starts with a digit and is read as a number and a unit.</returns>
    internal static bool IsGluedMeasure(ReadOnlySpan<char> token)
    {
        if (token.Length < 2 || token.Length > MaxTokenLength || !IsDigit(token[0]) || IsDigit(token[^1]))
        {
            return false;
        }

        var text = token.ToString();
        return TryRecognize(text, [new NormalizationToken(0, text.Length, false)], 0, DateFieldOrder.MonthFirst, out var match)
            && match.TokensConsumed == 1
            && match.SpanCount > 0
            && match[match.SpanCount - 1].Kind == NormalizationKind.Unit;
    }

    /// <summary>
    ///     Tells whether a word is the written form of a unit, of either table, with or without its period.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns><see langword="true"/> for <c>m</c>, <c>cm</c>, <c>ft.</c>, <c>kPa</c> and the other units.</returns>
    internal static bool IsUnitWord(ReadOnlySpan<char> word)
    {
        if (TryGetUnit(word, out _, out _))
        {
            return true;
        }

        var core = word.Length > 1 && word[^1] == '.' ? word[..^1] : word;
        foreach (var entry in StrictUnitTable)
        {
            if (core.SequenceEqual(entry.Written))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a token is a month: a Title Case full name, or a Title Case abbreviation
    ///     with or without one trailing period.
    /// </summary>
    /// <param name="token">The token's characters.</param>
    /// <returns><see langword="true"/> for <c>January</c>, <c>Jan</c> and <c>Jan.</c>; <see langword="false"/> for <c>jan</c>, <c>MAY</c> and any other word.</returns>
    internal static bool IsMonthToken(ReadOnlySpan<char> token)
    {
        // Reject long tokens first so the table comparison is constant time.
        if (token.Length is 0 or > 10)
        {
            return false;
        }

        var word = token[^1] == '.' ? token[..^1] : token;
        return IsOneOf(word, MonthNameTable) || IsOneOf(word, MonthAbbreviationTable);
    }

    /// <summary>
    ///     Gets the day/month order of a culture's numeric dates from its short date pattern.
    /// </summary>
    /// <param name="culture">The culture. Must not be null.</param>
    /// <returns>
    ///     <see cref="DateFieldOrder.DayFirst"/> when the first <c>d</c> of the culture's
    ///     <see cref="DateTimeFormatInfo.ShortDatePattern"/> comes before its first <c>M</c> (<c>dd/MM/yyyy</c>,
    ///     <c>d.M.yyyy</c>, <c>yyyy-dd-MM</c>); otherwise <see cref="DateFieldOrder.MonthFirst"/> (<c>M/d/yyyy</c>,
    ///     <c>yyyy/MM/dd</c>, and a pattern with no <c>d</c> or no <c>M</c>). Quoted literals (<c>'de'</c>, <c>"d"</c>) and
    ///     backslash-escaped characters are skipped, and the letters are matched case-sensitively (<c>m</c> is minutes). The
    ///     position of the year does not matter: a year-first pattern is decided by the order of its day and month.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is null.</exception>
    internal static DateFieldOrder DateFieldOrderOf(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        var pattern = culture.DateTimeFormat.ShortDatePattern;
        var firstDay = -1;
        var firstMonth = -1;
        var position = 0;
        while (position < pattern.Length)
        {
            var character = pattern[position];
            if (character is '\'' or '"')
            {
                // A quoted literal runs to the closing quote of the same kind (or to the end of an unterminated one).
                var close = pattern.IndexOf(character, position + 1);
                position = close < 0 ? pattern.Length : close + 1;
                continue;
            }

            if (character == '\\')
            {
                // A backslash escapes the next character.
                position += 2;
                continue;
            }

            if (character == 'd' && firstDay < 0)
            {
                firstDay = position;
            }
            else if (character == 'M' && firstMonth < 0)
            {
                firstMonth = position;
            }

            position++;
        }

        return firstDay >= 0 && firstMonth >= 0 && firstDay < firstMonth ? DateFieldOrder.DayFirst : DateFieldOrder.MonthFirst;
    }

    /// <summary>
    ///     Decides whether the token at <paramref name="index"/> starts a numeric expression and,
    ///     if so, how each token of it is spoken.
    /// </summary>
    /// <param name="text">The text the tokens index. Must not be null.</param>
    /// <param name="tokens">The tokens of the text in order.</param>
    /// <param name="index">The index of the candidate token.</param>
    /// <param name="match">The expression when this method returns <see langword="true"/>.</param>
    /// <returns>
    ///     <see langword="true"/> when the token starts a numeric expression (spans, a fallback, or
    ///     both); <see langword="false"/> for any token that is not numeric, in which case no
    ///     fallback is counted.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of <paramref name="tokens"/>.</exception>
    /// <exception cref="ArgumentException">A token that is read is empty or outside the text.</exception>
    internal static bool TryRecognize(string text, ReadOnlySpan<NormalizationToken> tokens, int index, out NumericMatch match) =>
        TryRecognize(text, tokens, index, DateFieldOrder.MonthFirst, out match);

    /// <summary>
    ///     Decides whether the token at <paramref name="index"/> starts a numeric expression and,
    ///     if so, how each token of it is spoken, with an explicit day/month order for the
    ///     ambiguous numeric dates (<c>07/12/2026</c>).
    /// </summary>
    /// <param name="text">The text the tokens index. Must not be null.</param>
    /// <param name="tokens">The tokens of the text in order.</param>
    /// <param name="index">The index of the candidate token.</param>
    /// <param name="dateOrder">
    ///     The order of the day and the month of a numeric date whose first part is not a four-digit
    ///     year; a date that is valid in one order only is read in that order whatever this value is.
    ///     Nothing else depends on it.
    /// </param>
    /// <param name="match">The expression when this method returns <see langword="true"/>.</param>
    /// <returns>
    ///     <see langword="true"/> when the token starts a numeric expression (spans, a fallback, or
    ///     both); <see langword="false"/> for any token that is not numeric, in which case no
    ///     fallback is counted.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of <paramref name="tokens"/>.</exception>
    /// <exception cref="ArgumentException">A token that is read is empty or outside the text.</exception>
    internal static bool TryRecognize(string text, ReadOnlySpan<NormalizationToken> tokens, int index, DateFieldOrder dateOrder, out NumericMatch match)
    {
        ArgumentNullException.ThrowIfNull(text);
        if ((uint)index >= (uint)tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        match = default;
        var token = ValidToken(text, tokens, index);
        var span = text.AsSpan(token.Start, token.Length);
        var first = span[0];

        // A tilde before a number (~1000, ~ 5): "approximately", then the number read without it. The sign of
        // approximate equality between two numbers (3 ≈ 6) is the symbol rule's "approximately equal to".
        if (first == '~')
        {
            return TryApproximately(text, tokens, index, dateOrder, out match);
        }

        // Brackets glued to the end of a numeric token (the tokenizer's "12th(" of "12th(?)"): the number is read without
        // them, and they stay as written after it.
        if (token.Length > 1 && IsBracket(span[^1]) && ParsePrefix(span, true, out _, out _, out _) >= 0)
        {
            return TryWithoutTrailingBrackets(text, tokens, index, dateOrder, out match);
        }

        // A telephone number, in one token or several (the opening bracket of an area code and the groups of an
        // international number are tokens of their own), is its own class and is read before the numeric shapes.
        if (token.Length <= MaxTokenLength && TryPhone(text, tokens, index, out match))
        {
            return true;
        }

        // Single-character tokens that start an expression of their own.
        if (token.Length == 1)
        {
            if (IsCurrencySymbol(first))
            {
                return TryCurrencyPair(text, tokens, index, out match);
            }

            if (first is '\'' or '\u2019' or '\u2018')
            {
                return TryApostropheDecade(text, tokens, index, out match);
            }

            if (first == '\u2013')
            {
                return TryRangeDash(text, tokens, index, dateOrder, out match);
            }

            if (TryVulgarFraction(first, out var vulgarNumerator, out var vulgarDenominator))
            {
                var builder = new Builder { Consumed = 1 };
                builder.Add(token.Start, 1, NumberVerbalizer.Fraction(vulgarNumerator, vulgarDenominator), NormalizationKind.Number);
                match = builder.ToMatch();
                return true;
            }
        }

        // The cheap first-character test: only tokens that can start a number are scanned.
        if (ParsePrefix(span, true, out _, out _, out _) < 0)
        {
            // A version marker glued to its number (v1.2.3): "version", then the number read as a version.
            if (first is 'v' or 'V' && token.Length is >= 4 and <= MaxTokenLength && IsDigit(span[1]))
            {
                return TryVersionPrefixed(text, tokens, index, dateOrder, out match);
            }

            return false;
        }

        // A numeric-looking token beyond the cap is not scanned at all.
        if (token.Length > MaxTokenLength)
        {
            match = FallbackMatch();
            return true;
        }

        Span<char> scratch = stackalloc char[MaxTokenLength];
        Span<int> groups = stackalloc int[2 * MaxGroups];
        var context = new Ctx { Text = text, Tokens = tokens, Index = index, Token = token, Span = span, Groups = groups, Scratch = scratch, DateOrder = dateOrder };
        Scan(ref context, true);
        return Dispatch(ref context, out match);
    }

    /// <summary>
    ///     Reads an approximation sign before a number: a lone sign joined to a number token (<c>~ 5</c>) is
    ///     <i>approximately</i>; a sign glued to the number (<c>~1000 ft</c>) is <i>approximately</i> over the sign and the
    ///     number (with its follow-up tokens) read as if the sign were not there.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The index of the token that starts with the sign.</param>
    /// <param name="dateOrder">The day/month order of an ambiguous numeric date.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when a number follows the sign.</returns>
    private static bool TryApproximately(string text, ReadOnlySpan<NormalizationToken> tokens, int index, DateFieldOrder dateOrder, out NumericMatch match)
    {
        match = default;
        var token = tokens[index];
        if (token.Length == 1)
        {
            var nextIndex = NextJoined(text, tokens, index);
            if (nextIndex < 0 || ParsePrefix(text.AsSpan(tokens[nextIndex].Start, tokens[nextIndex].Length), true, out _, out _, out _) < 0)
            {
                return false;
            }

            var lone = new Builder { Consumed = 1 };
            lone.Add(token.Start, 1, "approximately", NormalizationKind.Number);
            match = lone.ToMatch();
            return true;
        }

        // The number without the sign, with the tokens around it for its context
        var shifted = new NormalizationToken(token.Start + 1, token.Length - 1, token.StartsSentence);
        if (ParsePrefix(text.AsSpan(shifted.Start, shifted.Length), true, out _, out _, out _) < 0)
        {
            return false;
        }

        var window = Window(tokens, index, shifted, keepFollowing: true, out var windowIndex);
        if (!TryRecognize(text, window, windowIndex, dateOrder, out var number) || number.SpanCount == 0)
        {
            return false;
        }

        var builder = new Builder { Consumed = number.TokensConsumed, Ambiguous = number.Ambiguous, Fallback = number.Fallback, PeriodUnit = number.PeriodUnit };
        builder.Add(token.Start, 1, "approximately", NormalizationKind.Number);
        for (var s = 0; s < number.SpanCount; s++)
        {
            var span = number[s];
            builder.Add(span.Start, span.Length, span.Spoken, span.Kind);
        }

        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads a numeric token that ends with glued brackets (<c>12th(</c>, <c>5)</c>) as the token without them; the
    ///     brackets are not covered and stay as written.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The index of the token.</param>
    /// <param name="dateOrder">The day/month order of an ambiguous numeric date.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the token without its brackets is a numeric expression.</returns>
    private static bool TryWithoutTrailingBrackets(string text, ReadOnlySpan<NormalizationToken> tokens, int index, DateFieldOrder dateOrder, out NumericMatch match)
    {
        var token = tokens[index];
        var length = token.Length;
        while (length > 0 && IsBracket(text[token.Start + length - 1]))
        {
            length--;
        }

        match = default;
        if (length == 0)
        {
            return false;
        }

        // Nothing after a bracket is joined to the number, so the following tokens are left out
        var window = Window(tokens, index, new NormalizationToken(token.Start, length, token.StartsSentence), keepFollowing: false, out var windowIndex);
        return TryRecognize(text, window, windowIndex, dateOrder, out match);
    }

    /// <summary>
    ///     Copies the tokens around one token, with that token replaced, for reading it in the same context (the bounded
    ///     look-behind and look-ahead of the readers).
    /// </summary>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The index of the replaced token.</param>
    /// <param name="replacement">The token in its place.</param>
    /// <param name="keepFollowing">Whether the tokens after it are kept.</param>
    /// <param name="windowIndex">The index of the replacement in the window.</param>
    /// <returns>The window.</returns>
    private static NormalizationToken[] Window(ReadOnlySpan<NormalizationToken> tokens, int index, NormalizationToken replacement, bool keepFollowing, out int windowIndex)
    {
        const int Context = 3;
        var start = Math.Max(0, index - Context);
        var end = keepFollowing ? Math.Min(tokens.Length, index + Context + 1) : index + 1;
        var window = tokens[start..end].ToArray();
        windowIndex = index - start;
        window[windowIndex] = replacement;
        return window;
    }

    /// <summary>
    ///     Tells whether a character is a round, square or curly bracket.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for <c>( ) [ ] { }</c>.</returns>
    private static bool IsBracket(char character) => character is '(' or ')' or '[' or ']' or '{' or '}';

    /// <summary>
    ///     Routes a scanned token to the reader of its shape.
    /// </summary>
    /// <param name="c">The scanned token.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the token is a numeric expression or a fallback.</returns>
    private static bool Dispatch(ref Ctx c, out NumericMatch match)
    {
        match = default;
        if (c.TooMany)
        {
            match = FallbackMatch();
            return true;
        }

        switch (Classify(ref c))
        {
            case Shape.Plain:
                return TryPlain(ref c, out match);
            case Shape.Bad:
                // Pure digits with commas and periods that are not en-US: left as written and counted.
                if (c.Sign == '\0' && c.Symbol == '\0' && !c.Hash && c.Rest.Length == 0)
                {
                    match = FallbackMatch();
                    return true;
                }

                return false;
            case Shape.Dotted:
                return TryDotted(ref c, out match);
            case Shape.Time:
                return TryTime(ref c, out match);
            case Shape.Slash:
                return TrySlash(ref c, out match);
            case Shape.Hyphen:
                return TryHyphen(ref c, out match);
            default:
                return false;
        }
    }

    /// <summary>
    ///     Creates the match of a numeric-looking token that is left as written.
    /// </summary>
    /// <returns>A match with no span and the fallback flag set.</returns>
    private static NumericMatch FallbackMatch() => new(default, default, null, 0, 1, false, true, false);

    /// <summary>
    ///     Reads an optional sign, currency symbol or hash and finds where the digits start.
    /// </summary>
    /// <param name="token">The token's characters.</param>
    /// <param name="allowSymbolAndHash">Whether a currency symbol or <c>#</c> may precede the digits.</param>
    /// <param name="sign">The sign, or <c>'\0'</c>.</param>
    /// <param name="symbol">The currency symbol, or <c>'\0'</c>.</param>
    /// <param name="hash">Whether a <c>#</c> was read.</param>
    /// <returns>The offset of the first digit (or of the period before a leading-period decimal), or -1 when the token does not start like a number.</returns>
    private static int ParsePrefix(ReadOnlySpan<char> token, bool allowSymbolAndHash, out char sign, out char symbol, out bool hash)
    {
        sign = '\0';
        symbol = '\0';
        hash = false;
        var position = 0;
        if (token.Length > 1 && token[0] is '-' or '+' or '\u2212')
        {
            sign = token[0] == '\u2212' ? '-' : token[0];
            position = 1;
        }

        if (allowSymbolAndHash)
        {
            if (position < token.Length && IsCurrencySymbol(token[position]))
            {
                symbol = token[position];
                position++;

                // "$-5": a sign may follow the symbol when none came before it.
                if (sign == '\0' && position + 1 < token.Length && token[position] is '-' or '+' or '\u2212')
                {
                    sign = token[position] == '\u2212' ? '-' : token[position];
                    position++;
                }
            }
            else if (sign == '\0' && position < token.Length && token[position] == '#')
            {
                hash = true;
                position++;
            }
        }

        if (position >= token.Length)
        {
            return -1;
        }

        if (IsDigit(token[position]) || (token[position] == '.' && position + 1 < token.Length && IsDigit(token[position + 1])))
        {
            return position;
        }

        return -1;
    }

    /// <summary>
    ///     Scans the prefix, the digit groups and the start of the rest of a token, once, left to
    ///     right.
    /// </summary>
    /// <param name="c">The context to fill; its token must already start like a number.</param>
    /// <param name="allowSymbolAndHash">Whether a currency symbol or <c>#</c> may precede the digits.</param>
    private static void Scan(ref Ctx c, bool allowSymbolAndHash)
    {
        var token = c.Span;
        var position = ParsePrefix(token, allowSymbolAndHash, out var sign, out var symbol, out var hash);
        c.Sign = sign;
        c.Symbol = symbol;
        c.Hash = hash;
        c.GroupCount = 0;
        c.TooMany = false;

        // A leading period starts an empty integer group (".5").
        var groupCount = 0;
        if (token[position] == '.')
        {
            c.Groups[0] = position;
            c.Groups[1] = 0;
            groupCount = 1;
            position++;
        }

        // One digit group per iteration; a separator continues the number only when a digit
        // follows it, so a trailing "," or "." stays in the rest and makes the token non-numeric.
        while (true)
        {
            var start = position;
            while (position < token.Length && IsDigit(token[position]))
            {
                position++;
            }

            if (groupCount >= MaxGroups)
            {
                c.TooMany = true;
                break;
            }

            c.Groups[2 * groupCount] = start;
            c.Groups[(2 * groupCount) + 1] = position - start;
            groupCount++;
            if (position + 1 < token.Length && token[position] is ',' or '.' or ':' or '/' or '-' && IsDigit(token[position + 1]))
            {
                position++;
                continue;
            }

            break;
        }

        c.GroupCount = groupCount;
        c.RestStart = position;
    }

    /// <summary>
    ///     Classifies the separators between the digit groups of a scanned token.
    /// </summary>
    /// <param name="c">The scanned token.</param>
    /// <returns>The shape.</returns>
    private static Shape Classify(ref Ctx c)
    {
        var count = c.GroupCount;
        if (count == 1)
        {
            return Shape.Plain;
        }

        int commas = 0, dots = 0, colons = 0, slashes = 0, hyphens = 0;
        for (var group = 1; group < count; group++)
        {
            switch (c.Separator(group))
            {
                case ',':
                    commas++;
                    break;
                case '.':
                    dots++;
                    break;
                case ':':
                    colons++;
                    break;
                case '/':
                    slashes++;
                    break;
                default:
                    hyphens++;
                    break;
            }
        }

        // A colon, slash or hyphen shape must use that one separator only.
        var others = (colons > 0 ? 1 : 0) + (slashes > 0 ? 1 : 0) + (hyphens > 0 ? 1 : 0);
        if (others > 0)
        {
            if (others > 1 || commas + dots > 0)
            {
                return Shape.Other;
            }

            if (colons > 0)
            {
                return Shape.Time;
            }

            return slashes > 0 ? Shape.Slash : Shape.Hyphen;
        }

        // Periods only: a decimal, or three or more dotted groups.
        if (commas == 0)
        {
            return count == 2 ? Shape.Plain : Shape.Dotted;
        }

        return IsValidThousands(ref c) ? Shape.Plain : Shape.Bad;
    }

    /// <summary>
    ///     Checks the en-US thousands grouping of a token that has commas: one to three digits
    ///     (not starting with zero), then groups of exactly three, then optionally one period and
    ///     the fraction.
    /// </summary>
    /// <param name="c">The scanned token.</param>
    /// <returns><see langword="true"/> for a valid grouping.</returns>
    private static bool IsValidThousands(ref Ctx c)
    {
        var count = c.GroupCount;
        var hasDecimal = c.Separator(count - 1) == '.';
        var integerGroups = hasDecimal ? count - 1 : count;
        for (var group = 1; group < count; group++)
        {
            var expected = hasDecimal && group == count - 1 ? '.' : ',';
            if (c.Separator(group) != expected)
            {
                return false;
            }
        }

        var firstGroup = c.Group(0);
        if (firstGroup.Length is < 1 or > 3 || firstGroup[0] == '0')
        {
            return false;
        }

        for (var group = 1; group < integerGroups; group++)
        {
            if (c.Group(group).Length != 3)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Copies the integer digits of a plain number (thousands separators removed) into the
    ///     scratch memory and locates its fraction.
    /// </summary>
    /// <param name="c">The scanned token, of shape <see cref="Shape.Plain"/>.</param>
    /// <param name="fractionStart">The offset of the fraction digits in the token.</param>
    /// <param name="fractionLength">The number of fraction digits; 0 for an integer.</param>
    /// <param name="hasThousands">Whether the integer part had separators.</param>
    /// <returns>The number of integer digits copied to the scratch memory (0 for <c>.5</c>).</returns>
    private static int ExtractPlain(ref Ctx c, out int fractionStart, out int fractionLength, out bool hasThousands)
    {
        var count = c.GroupCount;
        var hasDecimal = count >= 2 && c.Separator(count - 1) == '.';
        var integerGroups = hasDecimal ? count - 1 : count;
        fractionStart = hasDecimal ? c.Groups[2 * (count - 1)] : 0;
        fractionLength = hasDecimal ? c.Groups[(2 * (count - 1)) + 1] : 0;
        hasThousands = integerGroups > 1;
        var length = 0;
        for (var group = 0; group < integerGroups; group++)
        {
            var digits = c.Group(group);
            digits.CopyTo(c.Scratch[length..]);
            length += digits.Length;
        }

        return length;
    }

    /// <summary>
    ///     Reads a plain number: a hash number, a currency amount written in one token, a number
    ///     with a suffix (ordinal, decade, meridiem, unit, currency), or a bare number with its
    ///     follow-up tokens.
    /// </summary>
    /// <param name="c">The scanned token, of shape <see cref="Shape.Plain"/>.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the token is a recognized expression or a fallback.</returns>
    private static bool TryPlain(ref Ctx c, out NumericMatch match)
    {
        match = default;
        if (c.Hash)
        {
            return TryHashNumber(ref c, out match);
        }

        if (c.Symbol != '\0')
        {
            return TryCurrencyAmount(ref c, c.Symbol, c.Token.Start, 1, out match);
        }

        return c.Rest.Length > 0 ? TrySuffixedNumber(ref c, out match) : TryBareNumber(ref c, out match);
    }

    /// <summary>
    ///     Reads <c>#5</c> as <c>number five</c>.
    /// </summary>
    /// <param name="c">The scanned token with a hash prefix.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the token is a hash number.</returns>
    private static bool TryHashNumber(ref Ctx c, out NumericMatch match)
    {
        match = default;
        if (c.GroupCount != 1 || c.Rest.Length > 0)
        {
            return false;
        }

        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        writer.Append("number");
        var fallback = false;
        if (!TryAppendInteger(ref writer, c.Group(0), ref fallback))
        {
            match = FallbackMatch();
            return true;
        }

        var builder = new Builder { Consumed = 1, Fallback = fallback };
        builder.Add(c.Token.Start, c.Token.Length, writer.ToString(), NormalizationKind.Number);
        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads a number that has text after its digits: an ordinal (<c>1st</c>), a decade
    ///     (<c>1990s</c>), a meridiem time (<c>5pm</c>), a number with a vulgar fraction
    ///     (<c>5&#189;</c>), a number glued to a unit (<c>5kg</c>) or to a currency (<c>5USD</c>).
    /// </summary>
    /// <param name="c">The scanned token with a non-empty rest and no currency prefix.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the rest is one of the documented suffixes.</returns>
    private static bool TrySuffixedNumber(ref Ctx c, out NumericMatch match)
    {
        match = default;
        var length = ExtractPlain(ref c, out var fractionStart, out var fractionLength, out var hasThousands);
        var integerDigits = c.Scratch[..length];
        var fraction = fractionLength > 0 ? c.Span.Slice(fractionStart, fractionLength) : default;
        var rest = c.Rest;
        var unsignedInteger = fractionLength == 0 && c.Sign == '\0';

        // Ordinal: 1st, 22nd, 1,000th; the suffix must be the right one for the number.
        if (unsignedInteger && rest.Length == 2 && IsLetter(rest[0]) && IsLetter(rest[1]) && IsOrdinalSuffixWord(rest))
        {
            return TryOrdinal(ref c, integerDigits, rest, out match);
        }

        // Decade: 1990s, 90s, 1990's.
        if (unsignedInteger && !hasThousands && IsDecadeSuffix(rest) && IsDecadeDigits(integerDigits))
        {
            var builder = new Builder { Consumed = 1 };
            builder.Add(c.Token.Start, c.Token.Length, NumberVerbalizer.Decade(integerDigits), NormalizationKind.Number);
            match = builder.ToMatch();
            return true;
        }

        // Meridiem glued to the hour: 5pm, 5PM. Two adjacent spans inside the one token: the hour
        // (words) and the meridiem letters (spelled), so no consumer infers spelling from a value.
        if (unsignedInteger && !hasThousands && c.GroupCount == 1 && IsMeridiem(rest, uppercaseAllowed: true) && IsHour12(integerDigits))
        {
            var builder = new Builder { Consumed = 1 };
            builder.Add(c.Token.Start, c.RestStart, NumberVerbalizer.Cardinal(integerDigits), NormalizationKind.DateTime);
            builder.Add(c.Token.Start + c.RestStart, rest.Length, MeridiemWords(rest), NormalizationKind.DateTime);
            match = builder.ToMatch();
            return true;
        }

        // A mixed number written in one token: 5 and a vulgar fraction.
        if (unsignedInteger && c.GroupCount == 1 && rest.Length == 1 && TryVulgarFraction(rest[0], out var numerator, out var denominator))
        {
            var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
            var fallback = false;
            if (!TryAppendInteger(ref writer, integerDigits, ref fallback))
            {
                match = FallbackMatch();
                return true;
            }

            writer.Append("and");
            NumberVerbalizer.AppendFraction(ref writer, numerator, denominator);
            var builder = new Builder { Consumed = 1, Fallback = fallback };
            builder.Add(c.Token.Start, c.Token.Length, writer.ToString(), NormalizationKind.Number);
            match = builder.ToMatch();
            return true;
        }

        // A unit or a currency glued to the number: 5kg, 72°F, 5USD, 5$; inches by the rule of the separate form (4in tall).
        // The other word-like units are not read glued: 5s is the plural of five, 5g is as often 5G, and a glued l, L, V or J is
        // a number and a spelled letter (the m is read below, as the meter or, before a counted noun, as million). A unit
        // that modifies the noun after it is singular (a 10kg bag, a 5km walk); see IsAttributive.
        if (TryGetUnit(rest, out var unit, out var gluedPeriod))
        {
            return TryGluedWord(ref c, integerDigits, fraction, unit.Singular, IsAttributive(ref c, c.Index, unit.AllowsPeriod && !gluedPeriod) ? unit.Singular : unit.Plural, unit.AllowsPeriod, NormalizationKind.Unit, out match);
        }

        if (TryGetStrictUnitAt(c.Text, c.Tokens, c.Index, rest, out var strictUnit) && strictUnit == Inch)
        {
            return TryGluedWord(ref c, integerDigits, fraction, Inch.Singular, IsAttributive(ref c, c.Index, Inch.AllowsPeriod && rest.Length == Inch.Written.Length) ? Inch.Singular : Inch.Plural, Inch.AllowsPeriod, NormalizationKind.Unit, out match);
        }

        // A number glued to the letter m (10m, 2.5m, 1,000m): a glued unit is a deliberate spelling, so it is read. With
        // a counted noun after it (10m people, 3m users) the letter is the magnitude, million (a capital M too, which is
        // otherwise a spelled letter); with no such noun a lower-case m is the meter, a documented default that is
        // counted as ambiguous (10m for ten minutes is not supported; 10min is), singular where it modifies the noun after
        // it (a 10m drop). A currency sign or code before the number is read by the currency rule instead ($10m is ten
        // million dollars).
        if (rest.Length == 1 && rest[0] is 'm' or 'M')
        {
            var nextWord = NextWord(ref c, out var nextPresent);
            if (nextPresent && IsOneOf(nextWord, QuantityNouns, ignoreCase: true))
            {
                return TryGluedWord(ref c, integerDigits, fraction, "million", "million", false, NormalizationKind.Number, out match);
            }

            if (rest[0] == 'm')
            {
                return TryGluedWord(ref c, integerDigits, fraction, Meter.Singular, IsAttributive(ref c, c.Index, Meter.AllowsPeriod) ? Meter.Singular : Meter.Plural, true, NormalizationKind.Unit, out match, ambiguous: true);
            }
        }

        // Two numbers joined by a dimension sign (5x5, 1920x1080, 10×20): each number, and the sign read "by". A first
        // number that is a lone zero is the prefix of a hexadecimal number (0x1F) and is left alone.
        if (unsignedInteger && !hasThousands && c.GroupCount == 1 && rest.Length > 1 && rest[0] is 'x' or '\u00D7'
            && !(integerDigits.Length == 1 && integerDigits[0] == '0') && AllDigits(rest[1..]) && rest.Length - 1 <= NumberVerbalizer.MaxCardinalDigits)
        {
            return TryDimensions(ref c, integerDigits, rest[1..], out match);
        }

        // A possessive on a number (3's, the 747's wings): the number is read and the 's is left to the word it ends. A plain
        // four-digit integer in the year range that is not a decade gets the year-or-cardinal decision of the bare number
        // (1989's biggest hit is nineteen eighty nine's, 1989's votes a cardinal).
        if (unsignedInteger && c.GroupCount == 1 && rest.Length == 2 && rest[1] == 's' && rest[0] is '\'' or '\u2019')
        {
            var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
            var fallback = false;
            var builder = new Builder { Consumed = 1 };
            var kind = NormalizationKind.Number;
            if (!hasThousands && integerDigits.Length == 4 && integerDigits[0] != '0' && IsYearRange(integerDigits))
            {
                var decision = DecideYear(ref c, YearValue(integerDigits));
                AppendYearOrCardinal(ref writer, integerDigits, decision);
                kind = decision.AsYear && decision.FromDate ? NormalizationKind.DateTime : NormalizationKind.Number;
                builder.Ambiguous = decision.Ambiguous && NumberVerbalizer.IsYearReadingDifferent(YearValue(integerDigits));
            }
            else if (!TryAppendInteger(ref writer, integerDigits, ref fallback))
            {
                match = FallbackMatch();
                return true;
            }

            builder.Fallback = fallback;
            builder.Add(c.Token.Start, c.RestStart, writer.ToString(), kind);
            match = builder.ToMatch();
            return true;
        }

        if (TryGetCurrencySuffix(rest, out var currency))
        {
            return TryGluedWord(ref c, integerDigits, fraction, currency.Singular, currency.Plural, false, NormalizationKind.Currency, out match);
        }

        // A number joined to a word by a hyphen (12-year-old, 24-hour, 2.5-inch): the number is read and the
        // hyphenated word is left as it is, so the phonemizer sees "twelve-year-old", one compound. A single capital
        // letter after the hyphen (033-D, 12-C, 3-D) is spelled like the glued letter below.
        if (c.Sign == '\0' && rest.Length > 1 && rest[0] == '-' && IsLetter(rest[1]))
        {
            return TryHyphenatedPrefix(ref c, integerDigits, fraction, hasThousands, out match);
        }

        // A number with one capital letter glued to it (10K, 5G, 3D, 12B): the number is read and the letter is spelled,
        // which is how the written form is read aloud whatever the letter stands for (thousand, generation, dimensions).
        if (unsignedInteger && !hasThousands && c.GroupCount == 1 && rest.Length == 1 && (rest[0] is >= 'A' and <= 'Z' or 'k'))
        {
            var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
            var fallback = false;
            if (!TryAppendInteger(ref writer, integerDigits, ref fallback))
            {
                match = FallbackMatch();
                return true;
            }

            var builder = new Builder { Consumed = 1, Fallback = fallback };
            builder.Add(c.Token.Start, c.RestStart, writer.ToString(), NormalizationKind.Number);
            builder.Add(c.Token.Start + c.RestStart, 1, char.ToUpperInvariant(rest[0]).ToString(), NormalizationKind.Initialism);
            match = builder.ToMatch();
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Reads the number at the start of a hyphenated compound such as <c>12-year-old</c>: one span over the
    ///     digits, nothing over the hyphen and the word after it, except that a plain integer followed by exactly a hyphen
    ///     and one capital letter (<c>033-D</c>, <c>12-C</c>, <c>3-D</c>) is the number and a second span over the hyphen
    ///     and the letter, spelled by its name like the glued form (<c>3D</c>). A plain number, a hyphen and exactly a
    ///     written unit of <see cref="UnitTable"/> or the meter (<c>10-km</c>, <c>5-kg</c>, <c>3-ft</c>, <c>5-m</c>) is the
    ///     number and a second span over the hyphen and the unit, read as the singular unit (<i>ten kilometer</i>).
    /// </summary>
    /// <param name="c">The scanned token, whose rest starts with a hyphen and a letter.</param>
    /// <param name="integerDigits">The integer digits.</param>
    /// <param name="fraction">The fraction digits, or empty.</param>
    /// <param name="hasThousands">Whether the integer part had separators.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the number is read or is a fallback.</returns>
    /// <remarks>
    ///     A four-digit integer in the year range is read like a year (<c>1500-word</c> is <i>fifteen hundred</i>,
    ///     <c>2000-seat</c> is <i>two thousand</i>), which is also how such a quantity is usually said; any other number
    ///     is read as a cardinal or decimal. The hyphen and the letter are consumed together, so the phonemizer does not
    ///     rebuild the compound <i>three-D</i> from the spoken number and the left-over letter, whose unstressed letter
    ///     was heard as <i>three-di</i> and <i>three-uh</i> (SCP-033-D, SCP-033-A). Only a capital letter that ends the
    ///     token is spelled: <c>033-Safe</c>, <c>3-D-printed</c>, <c>3-D's</c> and a lower case letter that is not a unit
    ///     (<c>9-a-side</c>) keep the compound reading, as does a unit inside a longer compound (<c>5-km-long</c>); the
    ///     single letters other than the meter (<c>5-g</c>, <c>5-s</c>, <c>5-l</c>) and <c>in</c> are not read after a hyphen
    ///     either, because they are too often not a unit.
    /// </remarks>
    private static bool TryHyphenatedPrefix(ref Ctx c, ReadOnlySpan<char> integerDigits, ReadOnlySpan<char> fraction, bool hasThousands, out NumericMatch match)
    {
        match = default;
        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        var fallback = false;
        var rest = c.Rest;

        // A number, a hyphen and exactly a written unit (10-km, 5-kg, 3-ft, 5-m): a hyphenated modifier is attributive by
        // construction, so the number is read as a cardinal and the hyphen and the unit are read as the singular unit
        // (ten kilometer). The unit must be the whole rest of the token, so a longer compound (5-km-long, 10-minutes) and a
        // letter that is not a unit (3-D, 5-a-side) keep their own readings.
        if (TryGetHyphenatedUnit(rest[1..], out var hyphenUnit))
        {
            if (!TryAppendNumber(ref writer, c.Sign, integerDigits, fraction, ref fallback))
            {
                match = FallbackMatch();
                return true;
            }

            var unitBuilder = new Builder { Consumed = 1, Fallback = fallback };
            unitBuilder.Add(c.Token.Start, c.RestStart, writer.ToString(), NormalizationKind.Number);
            unitBuilder.Add(c.Token.Start + c.RestStart, rest.Length, hyphenUnit.Singular, NormalizationKind.Unit);
            match = unitBuilder.ToMatch();
            return true;
        }

        var letter = fraction.IsEmpty && !hasThousands && c.GroupCount == 1 && rest.Length == 2 && rest[1] is >= 'A' and <= 'Z';
        if (letter)
        {
            if (!TryAppendInteger(ref writer, integerDigits, ref fallback))
            {
                match = FallbackMatch();
                return true;
            }
        }
        else if (fraction.IsEmpty && !hasThousands && integerDigits.Length == 4 && integerDigits[0] != '0' && IsYearRange(integerDigits))
        {
            NumberVerbalizer.AppendYear(ref writer, integerDigits);
        }
        else if (!TryAppendNumber(ref writer, c.Sign, integerDigits, fraction, ref fallback))
        {
            match = FallbackMatch();
            return true;
        }

        var builder = new Builder { Consumed = 1, Fallback = fallback };
        builder.Add(c.Token.Start, c.RestStart, writer.ToString(), NormalizationKind.Number);
        if (letter)
        {
            builder.Add(c.Token.Start + c.RestStart, 2, rest[1].ToString(), NormalizationKind.Initialism);
        }

        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads a number written in one token with a unit or currency word glued to it.
    /// </summary>
    /// <param name="c">The scanned token.</param>
    /// <param name="integerDigits">The integer digits.</param>
    /// <param name="fraction">The fraction digits, or empty.</param>
    /// <param name="singular">The singular word, used for exactly one.</param>
    /// <param name="plural">The plural word.</param>
    /// <param name="periodUnit">Whether the word may carry an abbreviation period.</param>
    /// <param name="kind">The kind of the span.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <param name="ambiguous">Whether the reading is a default chosen between two readings, which is counted.</param>
    /// <returns><see langword="true"/> when the number can be read.</returns>
    private static bool TryGluedWord(ref Ctx c, ReadOnlySpan<char> integerDigits, ReadOnlySpan<char> fraction, string singular, string plural, bool periodUnit, NormalizationKind kind, out NumericMatch match, bool ambiguous = false)
    {
        match = default;
        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        var fallback = false;
        if (!TryAppendNumber(ref writer, c.Sign, integerDigits, fraction, ref fallback))
        {
            match = FallbackMatch();
            return true;
        }

        writer.Append(IsExactlyOne(integerDigits, fraction) ? singular : plural);
        var builder = new Builder { Consumed = 1, Fallback = fallback, PeriodUnit = periodUnit, Ambiguous = ambiguous };
        builder.Add(c.Token.Start, c.Token.Length, writer.ToString(), kind);
        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads two numbers joined by a dimension sign in one token (<c>5x5</c>, <c>1920x1080</c>, <c>10×20</c>): three
    ///     spans, the first number, <i>by</i> over the sign and the second number.
    /// </summary>
    /// <param name="c">The scanned token, a plain integer whose rest is the sign and digits.</param>
    /// <param name="integerDigits">The digits of the first number.</param>
    /// <param name="second">The digits of the second number.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> always (a number beyond the limits is a fallback).</returns>
    private static bool TryDimensions(ref Ctx c, ReadOnlySpan<char> integerDigits, ReadOnlySpan<char> second, out NumericMatch match)
    {
        match = default;
        var firstWriter = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        var secondWriter = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        var fallback = false;
        if (!TryAppendInteger(ref firstWriter, integerDigits, ref fallback) || !TryAppendInteger(ref secondWriter, second, ref fallback))
        {
            match = FallbackMatch();
            return true;
        }

        var builder = new Builder { Consumed = 1, Fallback = fallback };
        builder.Add(c.Token.Start, c.RestStart, firstWriter.ToString(), NormalizationKind.Number);
        builder.Add(c.Token.Start + c.RestStart, 1, "by", NormalizationKind.Symbol);
        builder.Add(c.Token.Start + c.RestStart + 1, second.Length, secondWriter.ToString(), NormalizationKind.Number);
        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads an ordinal number such as <c>21st</c> or <c>1,000th</c>.
    /// </summary>
    /// <param name="c">The scanned token.</param>
    /// <param name="integerDigits">The integer digits.</param>
    /// <param name="suffix">The two suffix letters.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the suffix matches the number (or the number is beyond the limit, a fallback).</returns>
    private static bool TryOrdinal(ref Ctx c, ReadOnlySpan<char> integerDigits, ReadOnlySpan<char> suffix, out NumericMatch match)
    {
        match = default;

        // A leading zero makes the number an identifier, never an ordinal.
        if (integerDigits.Length > 1 && integerDigits[0] == '0')
        {
            return false;
        }

        var last = integerDigits[^1] - '0';
        var lastTwo = integerDigits.Length > 1 ? ((integerDigits[^2] - '0') * 10) + last : last;
        var expected = lastTwo is >= 11 and <= 13 ? "th" : last switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        if (!suffix.Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (integerDigits.Length > NumberVerbalizer.MaxCardinalDigits)
        {
            match = FallbackMatch();
            return true;
        }

        // A day of the month (1 to 31, plain digits) next to a month name is part of a date, like a bare day.
        var isDay = c.GroupCount == 1 && integerDigits.Length is 1 or 2 && IsDayValue(integerDigits)
            && ((EndsWithMonth(ref c, c.Index - 1) && !IsRetainedBreakBefore(ref c, c.Index)) || NextIsMonth(ref c));
        var spoken = NumberVerbalizer.Ordinal(integerDigits);
        if (isDay && IsDayFirstDate(ref c))
        {
            spoken = DayFirstSpoken(ref c, spoken);
        }

        var builder = new Builder { Consumed = 1 };
        builder.Add(c.Token.Start, c.Token.Length, spoken, isDay ? NormalizationKind.DateTime : NormalizationKind.Number);
        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads a number that stands alone in its token: a day or a year in a date, a year or a
    ///     cardinal, a decimal; then looks at the next token for a percent sign, a mixed-number
    ///     fraction, a meridiem, a unit or a currency. A day is a number right after a month (or
    ///     the period of a month abbreviation) without a retained sentence boundary between them,
    ///     or right before a month.
    /// </summary>
    /// <param name="c">The scanned token with an empty rest.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the number is recognized or is a fallback.</returns>
    private static bool TryBareNumber(ref Ctx c, out NumericMatch match)
    {
        match = default;
        var length = ExtractPlain(ref c, out var fractionStart, out var fractionLength, out _);
        var integerDigits = c.Scratch[..length];
        var fraction = fractionLength > 0 ? c.Span.Slice(fractionStart, fractionLength) : default;
        var token = c.Token;
        var isPlainInteger = c.GroupCount == 1 && c.Sign == '\0';
        var builder = new Builder { Consumed = 1 };

        // A day of the month: next to a month name.
        if (isPlainInteger && length is 1 or 2 && integerDigits[0] != '0' && IsDayValue(integerDigits) && ((EndsWithMonth(ref c, c.Index - 1) && !IsRetainedBreakBefore(ref c, c.Index)) || NextIsMonth(ref c)))
        {
            var dayText = NumberVerbalizer.Ordinal(integerDigits);
            builder.Add(token.Start, token.Length, IsDayFirstDate(ref c) ? DayFirstSpoken(ref c, dayText) : dayText, NormalizationKind.DateTime);
            match = builder.ToMatch();
            return true;
        }

        // The number itself: a four-digit integer is a year or a cardinal by the documented policy.
        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        var fallback = false;
        var kind = NormalizationKind.Number;
        if (isPlainInteger && length == 4 && integerDigits[0] != '0' && IsYearRange(integerDigits))
        {
            var decision = DecideYear(ref c, YearValue(integerDigits));
            AppendYearOrCardinal(ref writer, integerDigits, decision);
            kind = decision.AsYear && decision.FromDate ? NormalizationKind.DateTime : NormalizationKind.Number;
            builder.Ambiguous = decision.Ambiguous && NumberVerbalizer.IsYearReadingDifferent(YearValue(integerDigits));
        }
        else if (isPlainInteger && length == 4 && integerDigits[0] == '2' && integerDigits[1] != '0' && IsCuedYearAboveRange(ref c))
        {
            // 2100 to 2999 is a year only on a strong year cue (in 2134), in the year style of the verbalizer
            NumberVerbalizer.AppendYearStyle(ref writer, integerDigits);
        }
        else if (!TryAppendNumber(ref writer, c.Sign, integerDigits, fraction, ref fallback))
        {
            match = FallbackMatch();
            return true;
        }

        builder.Fallback = fallback;
        builder.Add(token.Start, token.Length, writer.ToString(), kind);
        AddFollowUp(ref c, ref builder, integerDigits, fraction, isPlainInteger);
        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Looks at the tokens after a bare number and adds the span of the one that completes it.
    /// </summary>
    /// <param name="c">The scanned number token.</param>
    /// <param name="builder">The builder holding the number's own span.</param>
    /// <param name="integerDigits">The integer digits of the number.</param>
    /// <param name="fraction">The fraction digits, or empty.</param>
    /// <param name="isPlainInteger">Whether the number is an unsigned integer without separators.</param>
    private static void AddFollowUp(ref Ctx c, ref Builder builder, ReadOnlySpan<char> integerDigits, ReadOnlySpan<char> fraction, bool isPlainInteger)
    {
        var nextIndex = NextJoined(c.Text, c.Tokens, c.Index);
        if (nextIndex < 0)
        {
            return;
        }

        var next = ValidToken(c.Text, c.Tokens, nextIndex);
        if (next.Length > MaxWordLength)
        {
            return;
        }

        var word = c.Text.AsSpan(next.Start, next.Length);
        var one = IsExactlyOne(integerDigits, fraction);

        // Percent: 50 % and the like.
        if (word.Length == 1 && word[0] == '%')
        {
            builder.Add(next.Start, next.Length, "percent", NormalizationKind.Number);
            builder.Consumed = 2;
            return;
        }

        // A fraction after a whole number: 3 1/2 and 3 half.
        if (isPlainInteger)
        {
            if (TrySimpleFraction(word, out var numerator, out var denominator) || (word.Length == 1 && TryVulgarFraction(word[0], out numerator, out denominator)))
            {
                var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
                writer.Append("and");
                NumberVerbalizer.AppendFraction(ref writer, numerator, denominator);
                builder.Add(next.Start, next.Length, writer.ToString(), NormalizationKind.Number);
                builder.Consumed = 2;
                return;
            }

            // A lowercase meridiem after an hour: 5 pm.
            if (integerDigits.Length is 1 or 2 && IsHour12(integerDigits) && IsMeridiem(word, uppercaseAllowed: false))
            {
                builder.Add(next.Start, next.Length, MeridiemWords(word), NormalizationKind.DateTime);
                builder.Consumed = 2;
                return;
            }
        }

        // A unit: 5 kg, 6 ft., 72 °F. Singular where it modifies the noun after it (a 5 km walk): see IsAttributive.
        if (TryGetUnit(word, out var unit, out var unitPeriod))
        {
            var singular = one || IsAttributive(ref c, nextIndex, unit.AllowsPeriod && !unitPeriod);
            builder.Add(next.Start, next.Length, singular ? unit.Singular : unit.Plural, NormalizationKind.Unit);
            builder.Consumed = 2;
            builder.PeriodUnit = unit.AllowsPeriod;
            return;
        }

        // A unit written like a word or a letter: only where nothing else can stand (4 in), 4 in tall, 300 m (, 5 m x 5 m.
        // The meter is also the unit in the attributive frame (the 100 m race), which no other letter is.
        var strictFound = TryGetStrictUnitAt(c.Text, c.Tokens, nextIndex, word, out var strict);
        var strictAttributive = false;
        if (!strictFound && word.SequenceEqual(Meter.Written) && IsAttributive(ref c, nextIndex, Meter.AllowsPeriod))
        {
            strict = Meter;
            strictFound = true;
            strictAttributive = true;
        }

        if (strictFound)
        {
            var singular = one || strictAttributive || IsAttributive(ref c, nextIndex, strict.AllowsPeriod && word.Length == strict.Written.Length);
            builder.Add(next.Start, next.Length, singular ? strict.Singular : strict.Plural, NormalizationKind.Unit);
            builder.Consumed = 2;
            builder.PeriodUnit = strict.AllowsPeriod;
            return;
        }

        // A currency code or symbol after the amount: 5 USD, 5.50 EUR, 5 €.
        if (TryGetCurrencySuffix(word, out var currency))
        {
            builder.Add(next.Start, next.Length, one ? currency.Singular : currency.Plural, NormalizationKind.Currency);
            builder.Consumed = 2;
            return;
        }

        // A magnitude word may sit between the amount and the code: 5 million USD.
        if (IsOneOf(word, MagnitudeWords))
        {
            var afterIndex = NextJoined(c.Text, c.Tokens, nextIndex);
            if (afterIndex >= 0)
            {
                var after = ValidToken(c.Text, c.Tokens, afterIndex);
                if (after.Length <= MaxWordLength && TryGetCurrencySuffix(c.Text.AsSpan(after.Start, after.Length), out var afterCurrency))
                {
                    builder.Add(after.Start, after.Length, afterCurrency.Plural, NormalizationKind.Currency);
                    builder.Consumed = 3;
                }
            }
        }
    }

    /// <summary>
    ///     The outcome of the year-or-cardinal decision for a four-digit integer.
    /// </summary>
    /// <param name="AsYear">Whether the number is read as a year.</param>
    /// <param name="Ambiguous">Whether the decision fell back to the default (no cue either way).</param>
    /// <param name="FromDate">Whether a date context supplied the reading.</param>
    private readonly record struct YearDecision(bool AsYear, bool Ambiguous, bool FromDate);

    /// <summary>
    ///     Appends the words of a four-digit integer in 1000 to 2099 as a year or as a cardinal, by a decision of
    ///     <see cref="DecideYear"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="integerDigits">Exactly four digits, first not zero, in the year range.</param>
    /// <param name="decision">The decision for the number.</param>
    private static void AppendYearOrCardinal(ref SpokenWriter writer, ReadOnlySpan<char> integerDigits, YearDecision decision)
    {
        if (decision.AsYear)
        {
            NumberVerbalizer.AppendYear(ref writer, integerDigits);
        }
        else
        {
            NumberVerbalizer.AppendCardinal(ref writer, integerDigits);
        }
    }

    /// <summary>
    ///     Gets the value of four digits.
    /// </summary>
    /// <param name="digits">Exactly four ASCII digits.</param>
    /// <returns>The value, 0 to 9999.</returns>
    private static int YearValue(ReadOnlySpan<char> digits) =>
        ((digits[0] - '0') * 1000) + ((digits[1] - '0') * 100) + ((digits[2] - '0') * 10) + (digits[3] - '0');

    /// <summary>
    ///     Decides whether a four-digit integer in 1000 to 2099 is a year or a quantity, from the
    ///     tokens before and after it.
    /// </summary>
    /// <param name="c">The scanned number token.</param>
    /// <param name="value">The value, 1000 to 2099.</param>
    /// <returns>The decision.</returns>
    private static YearDecision DecideYear(ref Ctx c, int value)
    {
        // Year cues win: a date context, a year-introducing word before, an era word after.
        var previousIndex = c.Index - 1;
        if (IsDateYearContext(ref c))
        {
            return new YearDecision(true, false, true);
        }

        var next = NextWord(ref c, out var nextIsPresent);
        if (previousIndex >= 0)
        {
            var previous = ValidToken(c.Text, c.Tokens, previousIndex);
            if (previous.Length <= MaxWordLength && IsOneOf(c.Text.AsSpan(previous.Start, previous.Length), YearCues, ignoreCase: true))
            {
                return new YearDecision(true, false, false);
            }
        }

        if (nextIsPresent && IsOneOf(next, EraWords))
        {
            return new YearDecision(true, false, false);
        }

        // Quantity cues: a quantifier before, or a unit, a percent sign, a currency, a magnitude
        // word or a counted noun after.
        if (previousIndex >= 0)
        {
            var previous = ValidToken(c.Text, c.Tokens, previousIndex);
            if (previous.Length <= MaxWordLength && IsOneOf(c.Text.AsSpan(previous.Start, previous.Length), QuantityCues, ignoreCase: true))
            {
                return new YearDecision(false, false, false);
            }
        }

        if (nextIsPresent && IsQuantityFollower(next))
        {
            return new YearDecision(false, false, false);
        }

        // No cue: 1100 to 2099 is a year, 1000 to 1099 a cardinal, and the guess is counted.
        return new YearDecision(value >= 1100, true, false);
    }

    /// <summary>
    ///     Tells whether the token after a four-digit number makes it a quantity: a percent sign, a unit, a currency
    ///     code or symbol, a magnitude word or a counted noun.
    /// </summary>
    /// <param name="next">The next token's characters.</param>
    /// <returns><see langword="true"/> for a token that follows a quantity.</returns>
    private static bool IsQuantityFollower(ReadOnlySpan<char> next) =>
        (next.Length == 1 && next[0] == '%')
        || TryGetUnit(next, out _, out _)
        || TryGetCurrencySuffix(next, out _)
        || IsOneOf(next, MagnitudeWords)
        || IsOneOf(next, QuantityNouns, ignoreCase: true);

    /// <summary>
    ///     Tells whether a four-digit integer above the year range (2100 to 2999) is a year because a strong year cue
    ///     asks for it: a year cue word directly before it with no quantity after it (<c>in 2134</c>, <c>by 2500</c>,
    ///     but <c>in 2500 words</c> is a count), or an era after it. Nothing else makes such a number a year, so with no
    ///     cue it stays a cardinal and is never counted as a guess.
    /// </summary>
    /// <param name="c">The scanned number token.</param>
    /// <returns><see langword="true"/> when the number is read in year style.</returns>
    private static bool IsCuedYearAboveRange(ref Ctx c)
    {
        var next = NextWord(ref c, out var nextIsPresent);
        if (nextIsPresent && IsOneOf(next, EraWords))
        {
            return true;
        }

        var previousIndex = c.Index - 1;
        if (previousIndex < 0)
        {
            return false;
        }

        var previous = ValidToken(c.Text, c.Tokens, previousIndex);
        return previous.Length <= MaxWordLength
            && IsOneOf(c.Text.AsSpan(previous.Start, previous.Length), YearCues, ignoreCase: true)
            && !(nextIsPresent && IsQuantityFollower(next));
    }

    /// <summary>
    ///     Gets the characters of the token after a number when it is joined to it.
    /// </summary>
    /// <param name="c">The scanned number token.</param>
    /// <param name="present">Whether a joined, short next token exists.</param>
    /// <returns>The next token's characters, or empty.</returns>
    private static ReadOnlySpan<char> NextWord(ref Ctx c, out bool present)
    {
        present = false;
        var nextIndex = NextJoined(c.Text, c.Tokens, c.Index);
        if (nextIndex < 0)
        {
            return default;
        }

        var next = ValidToken(c.Text, c.Tokens, nextIndex);
        if (next.Length > MaxWordLength)
        {
            return default;
        }

        present = true;
        return c.Text.AsSpan(next.Start, next.Length);
    }

    /// <summary>
    ///     Tells whether the token before a number puts it in a date as a year: right after a
    ///     month, after a day that follows a month, or after the comma that follows such a day.
    ///     The chain never crosses a retained sentence boundary (see
    ///     <see cref="IsRetainedBreakBefore"/>): every link is checked, so a break anywhere
    ///     between the month and the year ends the date.
    /// </summary>
    /// <param name="c">The scanned number token.</param>
    /// <returns><see langword="true"/> for a year inside a date.</returns>
    private static bool IsDateYearContext(ref Ctx c)
    {
        var previous = c.Index - 1;

        // EndsWithMonth runs first, so index 0 (no previous token) never reaches the break test.
        if (EndsWithMonth(ref c, previous))
        {
            return !IsRetainedBreakBefore(ref c, c.Index);
        }

        if (previous >= 0 && IsDayToken(ref c, previous) && EndsWithMonth(ref c, previous - 1))
        {
            return !IsRetainedBreakBefore(ref c, c.Index) && !IsRetainedBreakBefore(ref c, previous);
        }

        return previous >= 1
            && TokenIs(ref c, previous, ",")
            && IsDayToken(ref c, previous - 1)
            && EndsWithMonth(ref c, previous - 2)
            && !IsRetainedBreakBefore(ref c, c.Index)
            && !IsRetainedBreakBefore(ref c, previous)
            && !IsRetainedBreakBefore(ref c, previous - 1);
    }

    /// <summary>
    ///     Tells whether the token at an index is a month that can continue a date: a Title Case
    ///     full name or abbreviation without a period, or the period of a month abbreviation
    ///     (the only period the abbreviation lexicon consumes, so the only one that does not end
    ///     the sentence). A period after a full month name or <c>May</c> is a sentence end.
    /// </summary>
    /// <param name="c">The scanned token, for the text and the tokens.</param>
    /// <param name="index">The token index to test; may be out of range (then <see langword="false"/>).</param>
    /// <returns><see langword="true"/> for a month token or the period of a month abbreviation.</returns>
    private static bool EndsWithMonth(ref Ctx c, int index)
    {
        if (index < 0 || index >= c.Tokens.Length)
        {
            return false;
        }

        var token = ValidToken(c.Text, c.Tokens, index);
        if (token.Length > 10)
        {
            return false;
        }

        var word = c.Text.AsSpan(token.Start, token.Length);
        return word[^1] == '.' ? IsMonthAbbreviationPeriod(ref c, index) : IsMonthToken(word);
    }

    /// <summary>
    ///     Tells whether the token at an index is a period that belongs to a month abbreviation:
    ///     a <c>.</c> token directly after a Title Case abbreviation without a period, or one
    ///     token that is such an abbreviation with its period (hand-built tokens).
    /// </summary>
    /// <param name="c">The scanned token, for the text and the tokens.</param>
    /// <param name="index">The token index to test; may be out of range (then <see langword="false"/>).</param>
    /// <returns><see langword="true"/> for the period of <c>Jan</c>, <c>Sept</c> and the like; <see langword="false"/> after a full month name or <c>May</c>.</returns>
    private static bool IsMonthAbbreviationPeriod(ref Ctx c, int index)
    {
        if (index < 0 || index >= c.Tokens.Length)
        {
            return false;
        }

        var token = ValidToken(c.Text, c.Tokens, index);
        if (token.Length > 10)
        {
            return false;
        }

        var word = c.Text.AsSpan(token.Start, token.Length);
        if (word.Length > 1 && word[^1] == '.')
        {
            return IsOneOf(word[..^1], MonthAbbreviationTable);
        }

        if (word.Length == 1 && word[0] == '.' && index >= 1)
        {
            var before = ValidToken(c.Text, c.Tokens, index - 1);
            return before.End == token.Start && before.Length <= 10 && IsOneOf(c.Text.AsSpan(before.Start, before.Length), MonthAbbreviationTable);
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a sentence boundary that the normalizer keeps sits before a token: the
    ///     token starts a sentence and the token before it is not the period of a month
    ///     abbreviation (the one break the lexicon suppresses).
    /// </summary>
    /// <param name="c">The scanned token, for the text and the tokens.</param>
    /// <param name="index">The token index; at least 1 and below the token count.</param>
    /// <returns><see langword="true"/> when the boundary stays, so a date does not continue across it.</returns>
    private static bool IsRetainedBreakBefore(ref Ctx c, int index) =>
        c.Tokens[index].StartsSentence && !IsMonthAbbreviationPeriod(ref c, index - 1);

    /// <summary>
    ///     Tells whether the token that follows a number (joined to it) is a month.
    /// </summary>
    /// <param name="c">The scanned number token.</param>
    /// <returns><see langword="true"/> when a month name or abbreviation follows.</returns>
    private static bool NextIsMonth(ref Ctx c)
    {
        var word = NextWord(ref c, out var present);
        return present && IsMonthToken(word);
    }

    /// <summary>
    ///     Tells whether a day token is the first part of a day-first written date (<c>15 March
    ///     2027</c>): a month follows it, and it does not itself continue a month-first date
    ///     (<c>Jan 5 Feb 3</c>: the <c>5</c> belongs to <c>Jan</c>). The month must continue the
    ///     sentence: a month that starts a retained sentence (<c>It was 5. May I go?</c>) is not
    ///     a date month, so the day keeps its plain ordinal reading.
    /// </summary>
    /// <param name="c">The scanned day token.</param>
    /// <returns><see langword="true"/> for the day of a day-first written date.</returns>
    private static bool IsDayFirstDate(ref Ctx c)
    {
        if (!NextIsMonth(ref c))
        {
            return false;
        }

        // A month that starts a retained sentence is a new sentence, not the month of this day.
        var nextIndex = NextJoined(c.Text, c.Tokens, c.Index);
        if (c.Tokens[nextIndex].StartsSentence)
        {
            return false;
        }

        // Month-first wins: a day directly after a month (no retained break) is that month's day.
        return !(EndsWithMonth(ref c, c.Index - 1) && !IsRetainedBreakBefore(ref c, c.Index));
    }

    /// <summary>
    ///     Builds the spoken text of the day of a day-first written date: <c>the fifteenth of</c>,
    ///     or <c>fifteenth of</c> when the previous token already is <c>the</c>. The month and the
    ///     year keep their own readings, and no comma is inserted.
    /// </summary>
    /// <param name="c">The scanned day token.</param>
    /// <param name="ordinal">The spoken ordinal of the day (<c>fifteenth</c>).</param>
    /// <returns>The spoken text of the day span.</returns>
    private static string DayFirstSpoken(ref Ctx c, string ordinal)
    {
        var after = ordinal + " of";
        if (c.Index >= 1)
        {
            var previous = ValidToken(c.Text, c.Tokens, c.Index - 1);
            if (previous.Length == 3 && c.Text.AsSpan(previous.Start, previous.Length).Equals("the", StringComparison.OrdinalIgnoreCase))
            {
                return after;
            }
        }

        return "the " + after;
    }

    /// <summary>
    ///     Tells whether the token at an index is a day of the month: one or two digits (1 to 31),
    ///     optionally with an ordinal suffix.
    /// </summary>
    /// <param name="c">The scanned token, for the text and the tokens.</param>
    /// <param name="index">The token index; may be out of range.</param>
    /// <returns><see langword="true"/> for a day token.</returns>
    private static bool IsDayToken(ref Ctx c, int index)
    {
        if (index < 0 || index >= c.Tokens.Length)
        {
            return false;
        }

        var token = ValidToken(c.Text, c.Tokens, index);
        if (token.Length > 4)
        {
            return false;
        }

        var word = c.Text.AsSpan(token.Start, token.Length);
        var digits = 0;
        while (digits < word.Length && IsDigit(word[digits]))
        {
            digits++;
        }

        if (digits is < 1 or > 2 || !IsDayValue(word[..digits]))
        {
            return false;
        }

        return digits == word.Length || (word.Length - digits == 2 && IsOrdinalSuffixWord(word[digits..]));
    }

    /// <summary>
    ///     Tells whether the token at an index is exactly the given text.
    /// </summary>
    /// <param name="c">The scanned token, for the text and the tokens.</param>
    /// <param name="index">The token index; may be out of range.</param>
    /// <param name="value">The text to compare with.</param>
    /// <returns><see langword="true"/> on an exact (ordinal) match.</returns>
    private static bool TokenIs(ref Ctx c, int index, string value)
    {
        if (index < 0 || index >= c.Tokens.Length)
        {
            return false;
        }

        var token = ValidToken(c.Text, c.Tokens, index);
        return token.Length == value.Length && c.Text.AsSpan(token.Start, token.Length).SequenceEqual(value);
    }

    /// <summary>
    ///     Reads a currency symbol followed by an adjacent amount token (<c>$</c> and <c>5.50</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The index of the symbol token.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the next token, directly adjacent, is an amount.</returns>
    private static bool TryCurrencyPair(string text, ReadOnlySpan<NormalizationToken> tokens, int index, out NumericMatch match)
    {
        match = default;
        if (index + 1 >= tokens.Length)
        {
            return false;
        }

        var symbolToken = ValidToken(text, tokens, index);
        var amountToken = ValidToken(text, tokens, index + 1);
        if (amountToken.Start != symbolToken.End || amountToken.Length > MaxTokenLength)
        {
            return false;
        }

        var amount = text.AsSpan(amountToken.Start, amountToken.Length);
        if (ParsePrefix(amount, false, out _, out _, out _) < 0)
        {
            return false;
        }

        Span<char> scratch = stackalloc char[MaxTokenLength];
        Span<int> groups = stackalloc int[2 * MaxGroups];
        var context = new Ctx { Text = text, Tokens = tokens, Index = index + 1, Token = amountToken, Span = amount, Groups = groups, Scratch = scratch };
        Scan(ref context, false);
        if (context.TooMany || Classify(ref context) != Shape.Plain)
        {
            return false;
        }

        return TryCurrencyAmount(ref context, text[symbolToken.Start], symbolToken.Start, 2, out match);
    }

    /// <summary>
    ///     Reads a currency amount (the scanned token) for a given symbol: a plain amount, a
    ///     letter magnitude (<c>5M</c>), or an amount followed by a magnitude word.
    /// </summary>
    /// <param name="c">The scanned amount token (no currency prefix of its own when the symbol is a separate token).</param>
    /// <param name="symbol">The currency symbol.</param>
    /// <param name="spanStart">The offset where the first span starts (the symbol).</param>
    /// <param name="baseConsumed">The number of tokens consumed by the symbol and the amount (1 or 2).</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the amount is recognized or is a fallback.</returns>
    private static bool TryCurrencyAmount(ref Ctx c, char symbol, int spanStart, int baseConsumed, out NumericMatch match)
    {
        match = default;
        var rest = c.Rest;
        var magnitudeLetter = '\0';
        if (rest.Length == 1 && rest[0] is 'K' or 'k' or 'M' or 'm' or 'B' or 'b')
        {
            magnitudeLetter = rest[0];
        }
        else if (rest.Length != 0)
        {
            return false;
        }

        var currency = CurrencyBySymbol(symbol);
        var length = ExtractPlain(ref c, out var fractionStart, out var fractionLength, out _);
        var integerDigits = c.Scratch[..length];
        var fraction = fractionLength > 0 ? c.Span.Slice(fractionStart, fractionLength) : default;
        var builder = new Builder { Consumed = baseConsumed };
        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        var fallback = false;

        // A magnitude word after the amount splits the reading: "$5" is "five" and "million"
        // becomes "million dollars".
        var magnitudeIndex = -1;
        if (magnitudeLetter == '\0')
        {
            var nextIndex = NextJoined(c.Text, c.Tokens, c.Index);
            if (nextIndex >= 0)
            {
                var next = ValidToken(c.Text, c.Tokens, nextIndex);
                if (next.Length <= MaxWordLength && IsOneOf(c.Text.AsSpan(next.Start, next.Length), MagnitudeWords))
                {
                    magnitudeIndex = nextIndex;
                }
            }
        }

        bool ok;
        if (magnitudeLetter != '\0')
        {
            ok = TryAppendNumber(ref writer, c.Sign, integerDigits, fraction, ref fallback);
            if (ok)
            {
                writer.Append(MagnitudeLetterWord(magnitudeLetter));
                writer.Append(currency.Plural);
            }
        }
        else if (magnitudeIndex >= 0)
        {
            ok = TryAppendNumber(ref writer, c.Sign, integerDigits, fraction, ref fallback);
        }
        else
        {
            ok = TryAppendMoney(ref writer, currency, c.Sign, integerDigits, fraction, ref fallback);
        }

        if (!ok)
        {
            match = FallbackMatch();
            return true;
        }

        builder.Fallback = fallback;
        builder.Add(spanStart, c.Token.End - spanStart, writer.ToString(), NormalizationKind.Currency);
        if (magnitudeIndex >= 0)
        {
            var word = ValidToken(c.Text, c.Tokens, magnitudeIndex);
            builder.Add(word.Start, word.Length, c.Text.AsSpan(word.Start, word.Length).ToString() + " " + currency.Plural, NormalizationKind.Currency);
            builder.Consumed = baseConsumed + 1;
        }

        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Appends the words of a monetary amount: whole units and minor units for a two-digit
    ///     fraction (<c>five dollars and fifty cents</c>), otherwise the decimal number and the
    ///     plural unit.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="currency">The currency.</param>
    /// <param name="sign">The sign, or <c>'\0'</c>.</param>
    /// <param name="integerDigits">The integer digits; may be empty.</param>
    /// <param name="fraction">The fraction digits; may be empty.</param>
    /// <param name="fallback">Set to <see langword="true"/> when the integer part was read digit by digit because of its size.</param>
    /// <returns><see langword="false"/> when the amount is beyond the limits and must be left as written.</returns>
    private static bool TryAppendMoney(ref SpokenWriter writer, CurrencyEntry currency, char sign, ReadOnlySpan<char> integerDigits, ReadOnlySpan<char> fraction, ref bool fallback)
    {
        // Minor units only for exactly two fraction digits, and only where the currency has them.
        if (fraction.Length != 2 || currency.MinorPlural is null || currency.MinorSingular is null)
        {
            if (!TryAppendNumber(ref writer, sign, integerDigits, fraction, ref fallback))
            {
                return false;
            }

            writer.Append(IsExactlyOne(integerDigits, fraction) ? currency.Singular : currency.Plural);
            return true;
        }

        AppendSign(ref writer, sign);
        var minor = ((fraction[0] - '0') * 10) + (fraction[1] - '0');
        var wholeIsZero = integerDigits.TrimStart('0').Length == 0 && integerDigits.Length <= 1;

        // Only minor units: "$.99" and "$0.99".
        if (wholeIsZero && minor != 0)
        {
            NumberVerbalizer.AppendCardinal(ref writer, fraction);
            writer.Append(minor == 1 ? currency.MinorSingular : currency.MinorPlural);
            return true;
        }

        if (integerDigits.Length == 0)
        {
            writer.Append("zero");
        }
        else if (!TryAppendInteger(ref writer, integerDigits, ref fallback))
        {
            return false;
        }

        var whole = integerDigits.Length == 1 && integerDigits[0] == '1';
        writer.Append(whole ? currency.Singular : currency.Plural);
        if (minor != 0)
        {
            writer.Append("and");
            NumberVerbalizer.AppendCardinal(ref writer, fraction);
            writer.Append(minor == 1 ? currency.MinorSingular : currency.MinorPlural);
        }

        return true;
    }

    /// <summary>
    ///     Reads an apostrophe directly before a two-digit decade token (<c>'90s</c>) as one span.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The index of the apostrophe token.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the apostrophe opens an abbreviated decade.</returns>
    private static bool TryApostropheDecade(string text, ReadOnlySpan<NormalizationToken> tokens, int index, out NumericMatch match)
    {
        match = default;
        if (index + 1 >= tokens.Length)
        {
            return false;
        }

        var apostrophe = ValidToken(text, tokens, index);
        var decade = ValidToken(text, tokens, index + 1);
        if (decade.Start != apostrophe.End || decade.Length != 3)
        {
            return false;
        }

        // The apostrophe must open a word: a letter or digit before it (rock'90s) is not a decade.
        if (apostrophe.Start > 0 && System.Text.Rune.IsLetterOrDigit(LastRuneBefore(text, apostrophe.Start)))
        {
            return false;
        }

        var digits = text.AsSpan(decade.Start, 2);
        if (!IsDigit(digits[0]) || digits[0] == '0' || digits[1] != '0' || text[decade.Start + 2] != 's')
        {
            return false;
        }

        var builder = new Builder { Consumed = 2 };
        builder.Add(apostrophe.Start, decade.End - apostrophe.Start, NumberVerbalizer.Decade(digits), NormalizationKind.Number);
        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads an en dash directly between two number tokens as <c>to</c> (<c>5&#8211;10</c>).
    ///     Both neighbors must themselves be read as numbers (see <see cref="IsRangeEndpoint"/>);
    ///     otherwise the dash stays as written and each neighbor follows its own rule
    ///     (<c>1&#8211;2D</c>, <c>1,23&#8211;5</c>, <c>5&#8211;25:99</c> and <c>5&#8211;10x</c> keep the dash).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The index of the dash token.</param>
    /// <param name="dateOrder">The day/month order of an ambiguous numeric date endpoint.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the dash touches a number on both sides and both numbers are read.</returns>
    private static bool TryRangeDash(string text, ReadOnlySpan<NormalizationToken> tokens, int index, DateFieldOrder dateOrder, out NumericMatch match)
    {
        match = default;
        if (index < 1 || index + 1 >= tokens.Length)
        {
            return false;
        }

        var dash = ValidToken(text, tokens, index);
        var before = ValidToken(text, tokens, index - 1);
        var after = ValidToken(text, tokens, index + 1);
        if (before.End != dash.Start || after.Start != dash.End || before.Length > MaxTokenLength || after.Length > MaxTokenLength)
        {
            return false;
        }

        if (!IsDigit(text[before.Start]) || !IsDigit(text[before.End - 1]) || !IsDigit(text[after.Start]))
        {
            return false;
        }

        // Both endpoints must be complete numbers. A neighbor starts and ends with a digit, so it
        // is never a dash token: the recognition below is exactly one level deep, and this method
        // returned from the dash branch before TryRecognize allocated any buffer of its own.
        if (!IsRangeEndpoint(text, tokens, index - 1, dateOrder) || !IsRangeEndpoint(text, tokens, index + 1, dateOrder))
        {
            return false;
        }

        var builder = new Builder { Consumed = 1 };
        builder.Add(dash.Start, dash.Length, "to", NormalizationKind.Number);
        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Tells whether the token at an index is read as a number by itself: it is recognized and
    ///     produces at least one spoken span (a counted fallback that leaves the token as written,
    ///     such as <c>1,23</c>, and an unrecognized token such as <c>25:99</c> are not). A number with
    ///     a capital letter glued to it (<c>2D</c>) is read, but it is not a complete number, so it is
    ///     not an endpoint of a range.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The token index, already validated by the caller.</param>
    /// <param name="dateOrder">The day/month order of an ambiguous numeric date endpoint.</param>
    /// <returns><see langword="true"/> when the token is read as a number.</returns>
    private static bool IsRangeEndpoint(string text, ReadOnlySpan<NormalizationToken> tokens, int index, DateFieldOrder dateOrder) =>
        TryRecognize(text, tokens, index, dateOrder, out var endpoint) && endpoint.SpanCount > 0 && !(endpoint.SpanCount == 2 && endpoint[1].Kind == NormalizationKind.Initialism);

    /// <summary>
    ///     Reads a time written <c>h:mm</c>, with an optional glued meridiem or a following
    ///     lowercase <c>am</c> or <c>pm</c> token.
    /// </summary>
    /// <param name="c">The scanned token, of shape <see cref="Shape.Time"/>.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a valid time.</returns>
    private static bool TryTime(ref Ctx c, out NumericMatch match)
    {
        match = default;
        if (c.GroupCount != 2 || c.Sign != '\0' || c.Symbol != '\0' || c.Hash)
        {
            return false;
        }

        var hour = c.Group(0);
        var minute = c.Group(1);
        if (hour.Length is < 1 or > 2 || minute.Length != 2)
        {
            return false;
        }

        var hourValue = ParseTwo(hour);
        if (hourValue > 23 || ParseTwo(minute) > 59)
        {
            return false;
        }

        var rest = c.Rest;
        var builder = new Builder { Consumed = 1 };
        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        if (rest.Length > 0)
        {
            // A glued meridiem needs a 12-hour clock.
            if (!IsMeridiem(rest, uppercaseAllowed: true) || hourValue is < 1 or > 12)
            {
                return false;
            }

            // Two adjacent spans inside the one token: the time (words) and the meridiem letters
            // (spelled), so no consumer infers spelling from a value.
            NumberVerbalizer.AppendClock(ref writer, hour, minute, omitZeroMinute: true);
            builder.Add(c.Token.Start, c.RestStart, writer.ToString(), NormalizationKind.DateTime);
            builder.Add(c.Token.Start + c.RestStart, rest.Length, MeridiemWords(rest), NormalizationKind.DateTime);
            match = builder.ToMatch();
            return true;
        }

        // A separate lowercase meridiem token after the time.
        var follower = NextWord(ref c, out var present);
        var nextIndex = NextJoined(c.Text, c.Tokens, c.Index);
        var meridiem = present && hourValue is >= 1 and <= 12 && IsMeridiem(follower, uppercaseAllowed: false);
        NumberVerbalizer.AppendClock(ref writer, hour, minute, omitZeroMinute: meridiem);
        builder.Add(c.Token.Start, c.Token.Length, writer.ToString(), NormalizationKind.DateTime);
        if (meridiem)
        {
            var next = ValidToken(c.Text, c.Tokens, nextIndex);
            builder.Add(next.Start, next.Length, MeridiemWords(follower), NormalizationKind.DateTime);
            builder.Consumed = 2;
        }

        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads three or more period-separated digit groups: a dotted numeric date (exactly three groups, a day, a month
    ///     and a four-digit year: <c>07.12.2026</c>), otherwise an address or a version, whose groups are joined by the word
    ///     <i>dot</i> (a decimal, exactly two groups, keeps <i>point</i>). A pre-release tag of the closed list after a hyphen
    ///     (<c>1.2.3-beta</c>) is part of the version.
    /// </summary>
    /// <param name="c">The scanned token, of shape <see cref="Shape.Dotted"/>.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a dotted date or a valid dotted number.</returns>
    /// <remarks>
    ///     <para>
    ///     Four groups of one to three digits each at most 255 are an address and every group is read digit by digit
    ///     (<c>192.168.1.1</c> is <i>one nine two dot one six eight dot one dot one</i>); every other dotted number is a
    ///     version, where a group of one to three digits without a leading zero is a cardinal and any other group is read
    ///     digit by digit (<c>1.10.2</c> is <i>one dot ten dot two</i>, <c>10.0.19045</c> is <i>ten dot zero dot one nine
    ///     zero four five</i>). A four-group form whose parts are all at most 255 is an address by shape, so a four-part
    ///     version (<c>1.10.2.3</c>) is read digit by digit unless the word before it is a version cue
    ///     (<see cref="VersionCues"/>): a known limit, as is the date reading of a version such as <c>2.1.1234</c>.
    ///     </para>
    /// </remarks>
    private static bool TryDotted(ref Ctx c, out NumericMatch match)
    {
        match = default;
        if (c.Sign != '\0' || c.Symbol != '\0' || c.Hash)
        {
            return false;
        }

        var tagWords = string.Empty;
        var tagKind = NormalizationKind.Symbol;
        var tagged = c.Rest.Length > 0;
        if (tagged && !TryPreReleaseTag(c.Rest, out tagWords, out tagKind))
        {
            return false;
        }

        // Three parts that fit a day, a month and a year are a date (the year range is the slash date's, so a version
        // such as 2.1.1234 is read as one: a known limit); a pre-release tag makes it a version; every other dotted form
        // is a number.
        if (!tagged && c.GroupCount == 3 && TryDate(ref c, allowTwoDigitYear: false, dotted: true, out var dateWords, out var ambiguous))
        {
            var dateBuilder = new Builder { Consumed = 1, Ambiguous = ambiguous };
            dateBuilder.Add(c.Token.Start, c.Token.Length, dateWords, NormalizationKind.DateTime);
            match = dateBuilder.ToMatch();
            return true;
        }

        var address = IsAddressShape(ref c) && !PreviousWordIsOneOf(ref c, VersionCues);
        return TryAppendDotted(ref c, address, tagged, tagWords, tagKind, out match);
    }

    /// <summary>
    ///     Speaks the groups of a dotted number, joined by <i>dot</i>, as one span over the digits and, for a pre-release
    ///     tag, a second span over the hyphen and the tag.
    /// </summary>
    /// <param name="c">The scanned token of three or more period-separated groups (or two, after a version marker).</param>
    /// <param name="address">Whether every group is read digit by digit.</param>
    /// <param name="tagged">Whether the rest of the token is a pre-release tag.</param>
    /// <param name="tagWords">The spoken tag.</param>
    /// <param name="tagKind">The kind of the tag span.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a number or a fallback; <see langword="false"/> for an empty group.</returns>
    private static bool TryAppendDotted(ref Ctx c, bool address, bool tagged, string tagWords, NormalizationKind tagKind, out NumericMatch match)
    {
        match = default;
        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        var total = 0;
        for (var group = 0; group < c.GroupCount; group++)
        {
            var digits = c.Group(group);
            if (digits.Length == 0)
            {
                return false;
            }

            total += digits.Length;
            if (total > NumberVerbalizer.MaxSpelledDigits)
            {
                match = FallbackMatch();
                return true;
            }

            if (group > 0)
            {
                writer.Append("dot");
            }

            // In a version a short group without a leading zero is a cardinal; any other group, and every group of an
            // address, is read digit by digit.
            if (!address && digits.Length <= 3 && (digits.Length == 1 || digits[0] != '0'))
            {
                NumberVerbalizer.AppendCardinal(ref writer, digits);
            }
            else
            {
                NumberVerbalizer.AppendDigits(ref writer, digits);
            }
        }

        var builder = new Builder { Consumed = 1 };
        builder.Add(c.Token.Start, c.RestStart, writer.ToString(), NormalizationKind.Number);
        if (tagged)
        {
            builder.Add(c.Token.Start + c.RestStart, c.Rest.Length, tagWords, tagKind);
        }

        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Tells whether a dotted token is the shape of an address: exactly four groups of one to three digits, each at most
    ///     255.
    /// </summary>
    /// <param name="c">The scanned token.</param>
    /// <returns><see langword="true"/> for an address shape.</returns>
    private static bool IsAddressShape(ref Ctx c)
    {
        if (c.GroupCount != 4)
        {
            return false;
        }

        for (var group = 0; group < 4; group++)
        {
            var digits = c.Group(group);
            if (digits.Length is < 1 or > 3 || (digits.Length == 3 && (digits[0] > '2' || (digits[0] == '2' && (digits[1] > '5' || (digits[1] == '5' && digits[2] > '5'))))))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Tells whether the token directly before the scanned token, one space or none away, is one of a closed list of
    ///     words (ignoring case).
    /// </summary>
    /// <param name="c">The scanned token.</param>
    /// <param name="words">The words.</param>
    /// <returns><see langword="true"/> when the previous token is one of them.</returns>
    private static bool PreviousWordIsOneOf(ref Ctx c, string[] words)
    {
        var previousIndex = c.Index - 1;
        if (previousIndex < 0)
        {
            return false;
        }

        var previous = ValidToken(c.Text, c.Tokens, previousIndex);
        var gap = c.Token.Start - previous.End;
        return (gap == 1 && IsGapCharacter(c.Text[previous.End]))
            && previous.Length <= MaxWordLength
            && IsOneOf(c.Text.AsSpan(previous.Start, previous.Length), words, ignoreCase: true);
    }

    /// <summary>
    ///     Reads a pre-release tag after a version: a hyphen and one word of the closed list of the pre-release identifiers
    ///     of a semantic version, in any case.
    /// </summary>
    /// <param name="rest">The text after the digits of the token.</param>
    /// <param name="words">The spoken tag.</param>
    /// <param name="kind">The kind of the span: <see cref="NormalizationKind.Initialism"/> for the spelled <c>rc</c>, otherwise <see cref="NormalizationKind.Symbol"/>.</param>
    /// <returns><see langword="true"/> when the rest is a hyphen and a listed tag.</returns>
    private static bool TryPreReleaseTag(ReadOnlySpan<char> rest, out string words, out NormalizationKind kind)
    {
        words = string.Empty;
        kind = NormalizationKind.Symbol;
        if (rest.Length < 3 || rest[0] != '-')
        {
            return false;
        }

        var tag = rest[1..];
        foreach (var candidate in PreReleaseTags)
        {
            if (tag.Equals(candidate, StringComparison.OrdinalIgnoreCase))
            {
                if (candidate == "rc")
                {
                    words = "R C";
                    kind = NormalizationKind.Initialism;
                }
                else
                {
                    words = candidate;
                }

                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Reads a version written with a marker glued to its number (<c>v1.2.3</c>, <c>V2.0</c>, <c>v1.2.3-beta</c>): the
    ///     word <i>version</i> over the marker, then the number read as a version, its groups joined by <i>dot</i>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The index of the token that starts with <c>v</c> or <c>V</c> and a digit.</param>
    /// <param name="dateOrder">The day/month order of an ambiguous numeric date.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the token is a marker and two or more period-separated groups.</returns>
    /// <remarks>
    ///     With an explicit marker two groups are a version (<c>v2.0</c> is <i>version two dot zero</i>), where the same
    ///     two groups without a marker are a decimal. A marker before a single number (<c>v2</c>), before a group of another
    ///     separator or before groups with text after them that is not a listed tag is not read.
    /// </remarks>
    private static bool TryVersionPrefixed(string text, ReadOnlySpan<NormalizationToken> tokens, int index, DateFieldOrder dateOrder, out NumericMatch match)
    {
        match = default;
        var token = ValidToken(text, tokens, index);
        var number = new NormalizationToken(token.Start + 1, token.Length - 1, token.StartsSentence);
        Span<char> scratch = stackalloc char[MaxTokenLength];
        Span<int> groups = stackalloc int[2 * MaxGroups];
        var c = new Ctx { Text = text, Tokens = tokens, Index = index, Token = number, Span = text.AsSpan(number.Start, number.Length), Groups = groups, Scratch = scratch, DateOrder = dateOrder };
        Scan(ref c, false);
        if (c.TooMany || c.GroupCount < 2 || c.Sign != '\0' || c.Symbol != '\0' || c.Hash)
        {
            return false;
        }

        for (var group = 1; group < c.GroupCount; group++)
        {
            if (c.Separator(group) != '.')
            {
                return false;
            }
        }

        var tagWords = string.Empty;
        var tagKind = NormalizationKind.Symbol;
        var tagged = c.Rest.Length > 0;
        if (tagged && !TryPreReleaseTag(c.Rest, out tagWords, out tagKind))
        {
            return false;
        }

        if (!TryAppendDotted(ref c, address: false, tagged, tagWords, tagKind, out var dotted))
        {
            return false;
        }

        if (dotted.SpanCount == 0)
        {
            match = dotted;
            return true;
        }

        var builder = new Builder { Consumed = 1 };
        builder.Add(token.Start, 1, "version", NormalizationKind.Symbol);
        for (var s = 0; s < dotted.SpanCount; s++)
        {
            var span = dotted[s];
            builder.Add(span.Start, span.Length, span.Spoken, span.Kind);
        }

        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads a slash form: a simple fraction (two groups) or a date (three groups).
    /// </summary>
    /// <param name="c">The scanned token, of shape <see cref="Shape.Slash"/>.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a fraction or a valid date.</returns>
    private static bool TrySlash(ref Ctx c, out NumericMatch match)
    {
        match = default;
        if (c.Sign != '\0' || c.Symbol != '\0' || c.Hash || c.Rest.Length > 0)
        {
            return false;
        }

        var builder = new Builder { Consumed = 1 };
        if (c.GroupCount == 2)
        {
            if (!TrySimpleFraction(c.Span, out var numerator, out var denominator))
            {
                return false;
            }

            // A fraction such as 3/4 could be a month and day, so the choice is counted.
            builder.Ambiguous = numerator <= 12 && denominator <= 31;
            builder.Add(c.Token.Start, c.Token.Length, NumberVerbalizer.Fraction(numerator, denominator), NormalizationKind.Number);
            match = builder.ToMatch();
            return true;
        }

        if (c.GroupCount != 3 || !TryDate(ref c, allowTwoDigitYear: true, dotted: false, out var spoken, out var ambiguous))
        {
            return false;
        }

        builder.Ambiguous = ambiguous;
        builder.Add(c.Token.Start, c.Token.Length, spoken, NormalizationKind.DateTime);
        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads a hyphen form: a range, a date, or an identifier (digit by digit, the hyphens spoken as <i>dash</i>). A
    ///     <c>#</c> glued before the groups (<c>#217-6</c>) is an identifier label: it is the word <i>number</i> and the
    ///     groups are always read as an identifier, never as a range, a score or a date.
    /// </summary>
    /// <param name="c">The scanned token, of shape <see cref="Shape.Hyphen"/>.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a recognized form or a fallback.</returns>
    private static bool TryHyphen(ref Ctx c, out NumericMatch match)
    {
        match = default;
        if (c.Sign != '\0' || c.Symbol != '\0' || c.Rest.Length > 0)
        {
            return false;
        }

        // Every group must hold digits ("1--2" never reaches here, but a leading period would).
        var total = 0;
        for (var group = 0; group < c.GroupCount; group++)
        {
            var length = c.Group(group).Length;
            if (length == 0)
            {
                return false;
            }

            total += length;
        }

        var builder = new Builder { Consumed = 1 };
        var kind = NormalizationKind.Number;
        var ambiguous = false;
        string spoken;
        if (!c.Hash && c.GroupCount == 3 && TryDate(ref c, allowTwoDigitYear: false, dotted: false, out var dateWords, out ambiguous))
        {
            spoken = dateWords;
            kind = NormalizationKind.DateTime;
        }
        else if (!c.Hash && c.GroupCount == 2 && TryRange(ref c, out var rangeWords))
        {
            spoken = rangeWords;
        }
        else
        {
            // An identifier (a telephone number is read before this reader): every digit on its own, one span per
            // group, and the hyphen between two groups is the word dash in a span of its own (049-2 is "zero four
            // nine dash two"), so it is neither a pause nor lost; a hash label before the groups is the word number
            if (total > NumberVerbalizer.MaxSpelledDigits)
            {
                match = FallbackMatch();
                return true;
            }

            if (c.Hash)
            {
                builder.Add(c.Token.Start, 1, "number", NormalizationKind.Symbol);
            }
            for (var group = 0; group < c.GroupCount; group++)
            {
                if (group > 0)
                {
                    builder.Add(c.Token.Start + c.Groups[2 * group] - 1, 1, "dash", NormalizationKind.Symbol);
                }

                var digits = c.Group(group);
                builder.Add(c.Token.Start + c.Groups[2 * group], digits.Length, NumberVerbalizer.Digits(digits), NormalizationKind.Number);
            }

            match = builder.ToMatch();
            return true;
        }

        builder.Ambiguous = ambiguous;
        builder.Add(c.Token.Start, c.Token.Length, spoken, kind);
        match = builder.ToMatch();
        return true;
    }

    /// <summary>
    ///     Reads two hyphen-separated groups as a range (<c>5-10</c>, <c>1990-2000</c>) when the pair is a plausible
    ///     range, and declines otherwise so the token is read as an identifier (a part number such as <c>5495-22</c>).
    /// </summary>
    /// <param name="c">The scanned token with two groups.</param>
    /// <param name="spoken">The spoken range when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the token is a range.</returns>
    /// <remarks>
    ///     A pair is declined when it has the length of a local phone number (<c>555-1234</c>), when a group has a
    ///     leading zero or more than nine digits, or when the left group has more than four digits (<c>10029-116</c>).
    ///     Otherwise it is a range only in one of three shapes: the right number is larger than the left
    ///     (<c>5-10</c>, <c>1990-1995</c>); both groups have at most three digits, as in a score or countdown
    ///     (<c>4-2</c>, <c>10-10</c>); or a year span in shorthand, a left year from 1100 to 2099 and a right number
    ///     of two digits above the last two digits of the year (<c>1995-97</c>, read as the year then the number).
    /// </remarks>
    private static bool TryRange(ref Ctx c, out string spoken)
    {
        spoken = string.Empty;
        var low = c.Group(0);
        var high = c.Group(1);
        if ((low.Length == 3 && high.Length == 4)
            || low.Length > 4 || high.Length > 9
            || (low.Length > 1 && low[0] == '0') || (high.Length > 1 && high[0] == '0'))
        {
            return false;
        }

        // Neither group has a leading zero, so a longer group is the larger number
        var ascending = high.Length != low.Length ? high.Length > low.Length : high.SequenceCompareTo(low) > 0;
        var score = low.Length <= 3 && high.Length <= 3;
        var yearSpan = IsYearSpanShorthand(low, high);
        if (!(ascending || score || yearSpan))
        {
            return false;
        }

        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);

        // A year span in shorthand: the year, then the two digits as a number (1995-97)
        if (yearSpan)
        {
            NumberVerbalizer.AppendYear(ref writer, low);
            writer.Append("to");
            NumberVerbalizer.AppendCardinal(ref writer, high);
        }

        // Two four-digit years in order are read as years.
        else if (low.Length == 4 && high.Length == 4 && IsYearRange(low) && IsYearRange(high) && low.SequenceCompareTo(high) <= 0)
        {
            NumberVerbalizer.AppendYear(ref writer, low);
            writer.Append("to");
            NumberVerbalizer.AppendYear(ref writer, high);
        }
        else
        {
            NumberVerbalizer.AppendCardinal(ref writer, low);
            writer.Append("to");
            NumberVerbalizer.AppendCardinal(ref writer, high);
        }

        spoken = writer.ToString();
        return true;
    }

    /// <summary>
    ///     Reads a telephone number: digit groups in one of the fixed layouts below, over one token or several. Each group
    ///     is read digit by digit as a span of its own; the hyphens, brackets and spaces between the groups are left as
    ///     written, so a later stage can pause where a speaker pauses (a hyphen between two spans, a bracket).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The index of the first token of the candidate: a digit, <c>+</c> or <c>(</c>.</param>
    /// <param name="match">The match when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the tokens from <paramref name="index"/> start a telephone number.</returns>
    /// <remarks>
    ///     <para>
    ///     The layouts (see <see cref="IsPhoneShape"/>) are a local number <c>567-8901</c>; a ten-digit number as 3, 3, 4
    ///     groups with all hyphens or all periods (<c>234-567-8901</c>, <c>234.567.8901</c>) and an optional country
    ///     prefix <c>1</c> (<c>1-234-567-8901</c>); the same with the area code in brackets, joined to the rest by a hyphen,
    ///     a space or nothing (<c>(234) 567-8901</c>, <c>(234)-567-8901</c>, <c>1-(234)-567-8901</c>); and an international
    ///     number, a plus sign and a country code of one to three digits followed by at least two groups of digits
    ///     separated by spaces, hyphens or periods (<c>+44 20 7946 0958</c>), 8 to 15 digits in all, where <c>+1</c> is
    ///     the North American plan and needs its 3, 3, 4 groups. Everything else that looks like digit groups (a date, a
    ///     range, a score, a number with a different grouping) is left to the readers of those shapes.
    ///     </para>
    ///     <para>
    ///     The scan reads the groups as far as the layout characters continue, then takes the longest run of them that is a
    ///     layout and ends at the end of a token (or only closing brackets before the end of one), so a number that is
    ///     followed by another number (<c>567-8901 5 times</c>) is not extended by it. It reads each character a constant
    ///     number of times and looks at no more than <see cref="MaxPhoneTokens"/> tokens.
    ///     </para>
    /// </remarks>
    private static bool TryPhone(string text, ReadOnlySpan<NormalizationToken> tokens, int index, out NumericMatch match)
    {
        match = default;
        var token = ValidToken(text, tokens, index);
        var first = text[token.Start];
        if (!(IsDigit(first) || first is '+' or '('))
        {
            return false;
        }

        // The number starts a word: nothing but a space, an opening bracket or a quote before it ($555-1234, A234-567-8901)
        if (token.Start > 0 && !(char.IsWhiteSpace(text[token.Start - 1]) || text[token.Start - 1] is '(' or '[' or '{' or '"' or '\'' or '\u201C' or '\u2018'))
        {
            return false;
        }

        Span<int> groups = stackalloc int[2 * MaxGroups];
        Span<char> separators = stackalloc char[MaxGroups + 1];
        var groupCount = ScanPhoneGroups(text, token.Start, groups, separators, out var plus, out var bracketed);
        for (var count = groupCount; count >= 2; count--)
        {
            var bracket = bracketed < count ? bracketed : -1;
            if (!IsPhoneShape(text, groups, separators, count, plus, bracket))
            {
                continue;
            }

            // The run must end at the end of a token, or before closing brackets that end one
            var end = groups[2 * (count - 1)] + groups[(2 * (count - 1)) + 1];
            var last = index;
            var limit = Math.Min(tokens.Length, index + MaxPhoneTokens);
            while (last < limit && ValidToken(text, tokens, last).End < end)
            {
                last++;
            }

            if (last >= limit)
            {
                continue;
            }

            var lastEnd = ValidToken(text, tokens, last).End;
            if (lastEnd != end && !AllBrackets(text.AsSpan(end, lastEnd - end)))
            {
                continue;
            }

            var builder = new Builder { Consumed = last - index + 1 };
            AddPhoneSpans(ref builder, text, groups, separators, count, plus, bracket);
            match = builder.ToMatch();
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Scans the digit groups of a telephone number candidate: an optional plus sign, then groups of digits, each
    ///     optionally in brackets, separated by one hyphen, period or space (or by nothing after a closing bracket).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The offset of the first character.</param>
    /// <param name="groups">Receives the start and length of the digits of each group, two integers per group.</param>
    /// <param name="separators">Receives the separator before each group (<c>'\0'</c> before the first, and where there is none).</param>
    /// <param name="plus">Whether the candidate starts with a plus sign.</param>
    /// <param name="bracketed">The index of the group that is in brackets, or -1; a second bracketed group ends the scan before it.</param>
    /// <returns>The number of groups scanned, at most <see cref="MaxGroups"/>.</returns>
    private static int ScanPhoneGroups(string text, int start, Span<int> groups, Span<char> separators, out bool plus, out int bracketed)
    {
        plus = text[start] == '+';
        bracketed = -1;
        var position = plus ? start + 1 : start;
        var count = 0;
        separators[0] = '\0';
        while (count < MaxGroups)
        {
            var opens = position < text.Length && text[position] == '(';
            var digitsStart = opens ? position + 1 : position;
            var digitsEnd = digitsStart;
            while (digitsEnd < text.Length && IsDigit(text[digitsEnd]))
            {
                digitsEnd++;
            }

            if (digitsEnd == digitsStart || (opens && (bracketed >= 0 || digitsEnd >= text.Length || text[digitsEnd] != ')')))
            {
                break;
            }

            groups[2 * count] = digitsStart;
            groups[(2 * count) + 1] = digitsEnd - digitsStart;
            if (opens)
            {
                bracketed = count;
            }

            count++;
            position = opens ? digitsEnd + 1 : digitsEnd;

            // The separator before the next group: a hyphen, period or space with a digit or bracket after it, or nothing after a bracket
            if (position + 1 < text.Length && (text[position] is '-' or '.' || IsGapCharacter(text[position])) && (IsDigit(text[position + 1]) || text[position + 1] == '('))
            {
                separators[count] = text[position];
                position++;
            }
            else if (opens && position < text.Length && IsDigit(text[position]))
            {
                separators[count] = '\0';
            }
            else
            {
                break;
            }
        }

        return count;
    }

    /// <summary>
    ///     Tells whether the first digit groups of a scan are one of the layouts of a telephone number.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="groups">The start and length of the digits of each group, two integers per group.</param>
    /// <param name="separators">The separator before each group.</param>
    /// <param name="count">The number of groups to judge.</param>
    /// <param name="plus">Whether the number starts with a plus sign.</param>
    /// <param name="bracketed">The index of the group in brackets, or -1.</param>
    /// <returns><see langword="true"/> when the groups are a layout of <see cref="TryPhone"/>.</returns>
    private static bool IsPhoneShape(string text, ReadOnlySpan<int> groups, ReadOnlySpan<char> separators, int count, bool plus, int bracketed)
    {
        // A country prefix of exactly "1" in the first group
        var firstIsOne = groups[1] == 1 && text[groups[0]] == '1';

        if (plus)
        {
            // A country code of one to three digits without a leading zero, then at least two more groups (an area code
            // may be in brackets), 8 to 15 digits in all; +1 is the North American plan, ten digits as 3, 3, 4
            if (bracketed is 0 or > 1 || count < 3 || groups[1] > MaxCountryCodeDigits || text[groups[0]] == '0')
            {
                return false;
            }

            var total = 0;
            for (var group = 0; group < count; group++)
            {
                total += groups[(2 * group) + 1];
            }

            if (total is < MinInternationalDigits or > MaxInternationalDigits)
            {
                return false;
            }

            return !firstIsOne || (count == 4 && groups[3] == 3 && groups[5] == 3 && groups[7] == 4);
        }

        if (count == 2)
        {
            // The local number 567-8901
            return bracketed < 0 && groups[1] == 3 && groups[3] == 4 && separators[1] == '-';
        }

        if (count is not (3 or 4))
        {
            return false;
        }

        // The area code, the exchange and the line (3, 3, 4 digits) after an optional country prefix 1
        var area = count - 3;
        if (groups[(2 * area) + 1] != 3 || groups[(2 * area) + 3] != 3 || groups[(2 * area) + 5] != 4 || (count == 4 && !firstIsOne))
        {
            return false;
        }

        if (bracketed >= 0)
        {
            // Brackets around the area code only; joined to the exchange by a space, a hyphen or nothing; a hyphen,
            // space or period before the line (a period is no pause, so a bracketed area code needs no more)
            return bracketed == area
                && separators[area + 1] is '\0' or ' ' or '-'
                && separators[area + 2] is '-' or ' ' or '.'
                && (count == 3 || separators[1] is '-' or ' ');
        }

        // All hyphens or all periods; the country prefix may also be followed by a space (1 800-555-0147)
        var separator = separators[area + 1];
        return separator is '-' or '.' && separators[area + 2] == separator
            && (count == 3 || separators[1] == separator || separators[1] == ' ');
    }

    /// <summary>
    ///     Adds the spans of a telephone number: one per digit group, digit by digit; the plus sign of an international
    ///     number is spoken <i>plus</i> in the span of the country code. Groups joined by a period are one span, since a
    ///     bare period between two spans would be read as the end of a sentence.
    /// </summary>
    /// <param name="builder">The collector of the spans.</param>
    /// <param name="text">The text.</param>
    /// <param name="groups">The start and length of the digits of each group, two integers per group.</param>
    /// <param name="separators">The separator before each group.</param>
    /// <param name="count">The number of groups.</param>
    /// <param name="plus">Whether the number starts with a plus sign.</param>
    /// <param name="bracketed">The index of the group in brackets, or -1; a group in brackets never joins another.</param>
    private static void AddPhoneSpans(ref Builder builder, string text, ReadOnlySpan<int> groups, ReadOnlySpan<char> separators, int count, bool plus, int bracketed)
    {
        var group = 0;
        while (group < count)
        {
            var start = groups[2 * group];
            var end = start + groups[(2 * group) + 1];
            var spoken = new System.Text.StringBuilder();
            if (plus && group == 0)
            {
                spoken.Append("plus ");
                start--;
            }

            spoken.Append(NumberVerbalizer.Digits(text.AsSpan(groups[2 * group], groups[(2 * group) + 1])));
            while (group + 1 < count && separators[group + 1] == '.' && group != bracketed && group + 1 != bracketed)
            {
                group++;
                end = groups[2 * group] + groups[(2 * group) + 1];
                spoken.Append(' ').Append(NumberVerbalizer.Digits(text.AsSpan(groups[2 * group], groups[(2 * group) + 1])));
            }

            builder.Add(start, end - start, spoken.ToString(), NormalizationKind.Number);
            group++;
        }
    }

    /// <summary>
    ///     Tells whether every character of a text is a round, square or curly bracket.
    /// </summary>
    /// <param name="characters">The characters; may be empty.</param>
    /// <returns><see langword="true"/> for brackets only (and for no characters).</returns>
    private static bool AllBrackets(ReadOnlySpan<char> characters)
    {
        foreach (var character in characters)
        {
            if (!IsBracket(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Reads three digit groups as a calendar date: year first (always year, month, day), or with the day and the
    ///     month in the order of <see cref="Ctx.DateOrder"/> when both parts could be either (a dotted date is always
    ///     day first in that case, whatever the culture).
    /// </summary>
    /// <param name="c">The scanned token with three groups.</param>
    /// <param name="allowTwoDigitYear">Whether the year of a non-ISO date may have two digits (slash dates only).</param>
    /// <param name="dotted">Whether the groups are separated by periods: day first when both parts could be either.</param>
    /// <param name="spoken">The spoken date when this method returns <see langword="true"/>.</param>
    /// <param name="ambiguous">Whether month and day could be read either way.</param>
    /// <returns><see langword="true"/> for a valid date.</returns>
    private static bool TryDate(ref Ctx c, bool allowTwoDigitYear, bool dotted, out string spoken, out bool ambiguous)
    {
        spoken = string.Empty;
        ambiguous = false;
        var dayFirst = false;
        var first = c.Group(0);
        var second = c.Group(1);
        var third = c.Group(2);
        int month, day;
        ReadOnlySpan<char> year;

        if (first.Length == 4)
        {
            // Year first (ISO): 2024-12-25, 2024/12/25. A dotted date is day, month, year only: 2026.12.07 and the
            // calendar version 2024.1.15 keep their reading as a number.
            if (dotted || second.Length is < 1 or > 2 || third.Length is < 1 or > 2 || first[0] == '0')
            {
                return false;
            }

            year = first;
            month = ParseTwo(second);
            day = ParseTwo(third);
        }
        else
        {
            // Not year first: the day and the month in the order of the culture when both could be either (07/12/2026),
            // otherwise the only valid order (12/25/2024 and 25/12/2024).
            if (first.Length is < 1 or > 2 || second.Length is < 1 or > 2 || (third.Length != 4 && !(allowTwoDigitYear && third.Length == 2)))
            {
                return false;
            }

            if (third.Length == 4 && third[0] == '0')
            {
                return false;
            }

            if (third.Length == 2 && third[0] == '0' && third[1] == '0')
            {
                return false;
            }

            year = third;
            var a = ParseTwo(first);
            var b = ParseTwo(second);
            if (a is >= 1 and <= 12 && b is >= 1 and <= 12)
            {
                // Valid in both orders: the culture's order decides which part is the day, and the date is then
                // spoken in that order's form ("July twelfth" or "the twelfth of July").
                dayFirst = dotted || c.DateOrder == DateFieldOrder.DayFirst;
                month = dayFirst ? b : a;
                day = dayFirst ? a : b;
                ambiguous = a != b;
            }
            else if (a is >= 1 and <= 12 && b is >= 13 and <= 31)
            {
                // Only month first is valid (12/25/2026), whatever the culture.
                month = a;
                day = b;
            }
            else if (a is >= 13 and <= 31 && b is >= 1 and <= 12)
            {
                // Only day first is valid (25/12/2026), whatever the culture.
                month = b;
                day = a;
            }
            else
            {
                return false;
            }
        }

        if (month is < 1 or > 12 || day is < 1 or > 31)
        {
            return false;
        }

        var writer = new SpokenWriter(stackalloc char[NumberVerbalizer.MaxSpokenLength]);
        NumberVerbalizer.AppendDate(ref writer, month, day, year, dayFirst);
        spoken = writer.ToString();
        return true;
    }

    /// <summary>
    ///     Reads a slash form <c>a/b</c> as a simple fraction.
    /// </summary>
    /// <param name="token">The token's characters.</param>
    /// <param name="numerator">The numerator when this method returns <see langword="true"/>.</param>
    /// <param name="denominator">The denominator when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when both parts are digits without leading zeros, the numerator is at least 1 and below the denominator, and the denominator is one of 2 to 10, 16, 32, 64 or 100.</returns>
    private static bool TrySimpleFraction(ReadOnlySpan<char> token, out int numerator, out int denominator)
    {
        numerator = 0;
        denominator = 0;
        if (token.Length is < 3 or > 7)
        {
            return false;
        }

        var position = token.IndexOf('/');
        if (position < 1 || position > 3 || token.Length - position - 1 is < 1 or > 3)
        {
            return false;
        }

        var top = token[..position];
        var bottom = token[(position + 1)..];
        if (!AllDigits(top) || !AllDigits(bottom) || top[0] == '0' || bottom[0] == '0')
        {
            return false;
        }

        numerator = ParseTwo(top);
        denominator = ParseTwo(bottom);
        return numerator >= 1 && numerator < denominator && Array.IndexOf(FractionDenominators, denominator) >= 0;
    }

    /// <summary>
    ///     Gets the value of a vulgar fraction character.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <param name="numerator">The numerator when this method returns <see langword="true"/>.</param>
    /// <param name="denominator">The denominator when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for the characters one half to seven eighths that are handled.</returns>
    private static bool TryVulgarFraction(char character, out int numerator, out int denominator)
    {
        (numerator, denominator) = character switch
        {
            '\u00BD' => (1, 2),
            '\u2153' => (1, 3),
            '\u2154' => (2, 3),
            '\u00BC' => (1, 4),
            '\u00BE' => (3, 4),
            '\u215B' => (1, 8),
            '\u215C' => (3, 8),
            '\u215D' => (5, 8),
            '\u215E' => (7, 8),
            _ => (0, 0),
        };
        return numerator != 0;
    }

    /// <summary>
    ///     Appends the words of an optionally signed number: an integer part, and a fraction read
    ///     digit by digit.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="sign">The sign, or <c>'\0'</c>.</param>
    /// <param name="integerDigits">The integer digits; may be empty.</param>
    /// <param name="fraction">The fraction digits; may be empty.</param>
    /// <param name="fallback">Set to <see langword="true"/> when the integer part was read digit by digit because of its size.</param>
    /// <returns><see langword="false"/> when the number is beyond the limits and must be left as written.</returns>
    private static bool TryAppendNumber(ref SpokenWriter writer, char sign, ReadOnlySpan<char> integerDigits, ReadOnlySpan<char> fraction, ref bool fallback)
    {
        if (fraction.Length > NumberVerbalizer.MaxFractionDigits)
        {
            return false;
        }

        AppendSign(ref writer, sign);
        if (integerDigits.Length > 0 && !TryAppendInteger(ref writer, integerDigits, ref fallback))
        {
            return false;
        }

        if (fraction.Length > 0)
        {
            writer.Append("point");
            NumberVerbalizer.AppendDigits(ref writer, fraction);
        }

        return true;
    }

    /// <summary>
    ///     Appends an integer by the size policy: a cardinal up to 15 digits, digit by digit up to
    ///     64 digits (counted as a fallback) or when it starts with a zero, otherwise refused.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="digits">The integer digits; not empty.</param>
    /// <param name="fallback">Set to <see langword="true"/> when the digits were spelled because of their size.</param>
    /// <returns><see langword="false"/> when the integer must be left as written.</returns>
    private static bool TryAppendInteger(ref SpokenWriter writer, ReadOnlySpan<char> digits, ref bool fallback)
    {
        // A leading zero (with more than one digit) makes an identifier: digit by digit, not a fallback.
        if (digits.Length > 1 && digits[0] == '0')
        {
            if (digits.Length > NumberVerbalizer.MaxSpelledDigits)
            {
                return false;
            }

            NumberVerbalizer.AppendDigits(ref writer, digits);
            return true;
        }

        if (digits.Length <= NumberVerbalizer.MaxCardinalDigits)
        {
            NumberVerbalizer.AppendCardinal(ref writer, digits);
            return true;
        }

        if (digits.Length > NumberVerbalizer.MaxSpelledDigits)
        {
            return false;
        }

        NumberVerbalizer.AppendDigits(ref writer, digits);
        fallback = true;
        return true;
    }

    /// <summary>
    ///     Appends <c>minus</c> or <c>plus</c> for a sign.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="sign">The sign, or <c>'\0'</c> for none.</param>
    private static void AppendSign(ref SpokenWriter writer, char sign)
    {
        if (sign == '-')
        {
            writer.Append("minus");
        }
        else if (sign == '+')
        {
            writer.Append("plus");
        }
    }

    /// <summary>
    ///     Gets the word of a magnitude letter written after a currency amount.
    /// </summary>
    /// <param name="letter"><c>K</c>, <c>M</c> or <c>B</c> in either case.</param>
    /// <returns><c>thousand</c>, <c>million</c> or <c>billion</c>.</returns>
    private static string MagnitudeLetterWord(char letter)
    {
        if (letter is 'K' or 'k')
        {
            return "thousand";
        }

        return letter is 'M' or 'm' ? "million" : "billion";
    }

    /// <summary>
    ///     Tells whether a number is exactly one (so a unit is singular): the digit 1 alone, no
    ///     leading zero and no fraction.
    /// </summary>
    /// <param name="integerDigits">The integer digits.</param>
    /// <param name="fraction">The fraction digits.</param>
    /// <returns><see langword="true"/> for exactly 1.</returns>
    private static bool IsExactlyOne(ReadOnlySpan<char> integerDigits, ReadOnlySpan<char> fraction) =>
        fraction.Length == 0 && integerDigits.Length == 1 && integerDigits[0] == '1';

    /// <summary>
    ///     Finds the token after <paramref name="index"/> when it is joined to it: adjacent, or
    ///     separated by exactly one space (U+0020, U+00A0 or U+202F).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The token's index.</param>
    /// <returns>The index of the next token, or -1.</returns>
    private static int NextJoined(string text, ReadOnlySpan<NormalizationToken> tokens, int index)
    {
        var next = index + 1;
        if (next >= tokens.Length)
        {
            return -1;
        }

        var current = ValidToken(text, tokens, index);
        var following = ValidToken(text, tokens, next);
        var gap = following.Start - current.End;
        if (gap == 0 || (gap == 1 && IsGapCharacter(text[current.End])))
        {
            return next;
        }

        return -1;
    }

    /// <summary>
    ///     Tells whether a character may be the single space between two joined tokens.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for U+0020, U+00A0 and U+202F.</returns>
    private static bool IsGapCharacter(char character) => character is ' ' or '\u00A0' or '\u202F';

    /// <summary>
    ///     Returns a token after checking that it lies inside the text, without computing
    ///     <c>Start + Length</c> before the check (which could overflow for a hostile token).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The token's index.</param>
    /// <returns>The token.</returns>
    /// <exception cref="ArgumentException">The token is empty or outside the text.</exception>
    private static NormalizationToken ValidToken(string text, ReadOnlySpan<NormalizationToken> tokens, int index)
    {
        var token = tokens[index];
        if (token.Length <= 0 || token.Start < 0 || token.Start > text.Length || token.Length > text.Length - token.Start)
        {
            throw new ArgumentException("A token is empty or outside the text.", nameof(tokens));
        }

        return token;
    }

    /// <summary>
    ///     Reads the Unicode scalar that ends right before an index.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index; at least 1 and at most the text length.</param>
    /// <returns>The scalar, or the replacement character for a malformed sequence.</returns>
    private static System.Text.Rune LastRuneBefore(string text, int index)
    {
        System.Text.Rune.DecodeLastFromUtf16(text.AsSpan(0, index), out var rune, out _);
        return rune;
    }

    /// <summary>
    ///     Tells whether a word right after a number is a unit written like a word or a letter (<c>in</c>, <c>m</c>,
    ///     <c>s</c> ...) rather than the word or the letter.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="index">The index of the token that ends with <paramref name="word"/> (the unit token, or the number it is glued to).</param>
    /// <param name="word">The written form, with or without an abbreviation period.</param>
    /// <param name="unit">The unit when this method returns <see langword="true"/>.</param>
    /// <returns>
    ///     <see langword="true"/> for a form of <see cref="StrictUnitTable"/> written with its period (<c>in.</c>, <c>m.</c>),
    ///     or at the end of the text, or followed by a bracket, a sentence or clause mark, a dimension or rate word
    ///     (<c>tall</c>, <c>wide</c>, <c>long</c>, <c>high</c>, <c>deep</c>, <c>thick</c>, <c>across</c>, <c>away</c>,
    ///     <c>apart</c>, <c>per</c>), <c>in diameter</c>, a dimension sign and a number (<c>5 m x 5 m</c>), or, for the
    ///     meter only, a word of <see cref="ContinuationWords"/> (<c>300 m from</c>, <c>5 m of rope</c>) or <c>by</c> and a
    ///     number (<c>2 m by 3 m</c>); <see langword="false"/> otherwise.
    /// </returns>
    /// <remarks>
    ///     The preposition after a number always has its object after it (<i>4 in 10 cases</i>, <i>4 in the morning</i>,
    ///     <i>2 in a row</i>, <i>3 in total</i>), and a letter after a number goes on with the words it belongs to
    ///     (<i>5 m tall</i> is the unit, <i>part 5 s of the list</i> is not), so a form with nothing after it, or only a
    ///     bracket, a mark, a dimension or another measure, is the unit. The meter alone also goes on with a closed list of
    ///     prepositions and adverbs of a distance or direction (<i>300 m from the station</i>, <i>5 m of rope</i>): the letter
    ///     <c>m</c> has no plausible object there, unlike the letters <c>g</c>, <c>l</c> and <c>s</c>, which keep the rule
    ///     above. A line break after it is not the end of the text: a
    ///     wrapped line may go on with the object.
    /// </remarks>
    private static bool TryGetStrictUnitAt(string text, ReadOnlySpan<NormalizationToken> tokens, int index, ReadOnlySpan<char> word, out UnitEntry unit)
    {
        unit = default;
        var core = word.Length > 1 && word[^1] == '.' ? word[..^1] : word;
        var found = false;
        foreach (var entry in StrictUnitTable)
        {
            if (core.SequenceEqual(entry.Written))
            {
                unit = entry;
                found = true;
                break;
            }
        }

        if (!found)
        {
            return false;
        }

        // The abbreviation period, or the period of the sentence: nothing follows the unit in its clause
        if (core.Length != word.Length)
        {
            return true;
        }

        // Nothing after it: the end of the text
        var after = index + 1;
        if (after >= tokens.Length)
        {
            return true;
        }

        var current = ValidToken(text, tokens, index);
        var following = ValidToken(text, tokens, after);
        if (text.AsSpan(current.End, following.Start - current.End).ContainsAny('\n', '\r'))
        {
            return false;
        }

        // A bracket, a mark or a dimension after it
        var followingWord = text.AsSpan(following.Start, following.Length);
        if (followingWord[0] is '(' or ')' or '[' or ']' or '{' or '}' or '.' or ',' or ';' or ':' or '!' or '?' || IsOneOf(followingWord, DimensionWords, ignoreCase: true))
        {
            return true;
        }

        // A word of a distance or a direction after the meter: 300 m from the station, 4 m upstream, 5 m of rope
        if (ContinuationWords.TryGetValue(unit.Written, out var continuations) && IsOneOf(followingWord, continuations, ignoreCase: true))
        {
            return true;
        }

        // 2 m by 3 m: a number after by
        if (unit.Written == "m" && followingWord.Equals("by", StringComparison.OrdinalIgnoreCase) && after + 1 < tokens.Length)
        {
            var byOperand = ValidToken(text, tokens, after + 1);
            if (IsDigit(text[byOperand.Start]) && !text.AsSpan(following.End, byOperand.Start - following.End).ContainsAny('\n', '\r'))
            {
                return true;
            }
        }

        // Another measure after a dimension sign: 5 m x 5 m
        if (after + 1 < tokens.Length && followingWord.Length == 1 && followingWord[0] is 'x' or '\u00D7')
        {
            var measure = ValidToken(text, tokens, after + 1);
            return IsDigit(text[measure.Start]);
        }

        // in diameter
        if (!followingWord.Equals("in", StringComparison.OrdinalIgnoreCase) || after + 1 >= tokens.Length)
        {
            return false;
        }

        var third = ValidToken(text, tokens, after + 1);
        return text.AsSpan(third.Start, third.Length).Equals("diameter", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Tells whether the number and the unit at hand modify the noun right after them (<i>a 5 km walk</i>, <i>the 100 m
    ///     race</i>, <i>a 10m drop</i>), so the unit is read singular, as a modifier is (<i>a five kilometer walk</i>).
    /// </summary>
    /// <param name="c">The scanned number token; its index is the number the unit follows.</param>
    /// <param name="unitIndex">The index of the token that holds the unit (the number's own token for a unit glued to it).</param>
    /// <param name="allowsPeriod">Whether a separate adjacent period token after the unit token is the abbreviation period of the unit (it is then skipped), which is the case for a unit that may carry a period and does not carry it inside its token.</param>
    /// <returns><see langword="true"/> when the frame holds; <see langword="false"/> keeps the plural.</returns>
    /// <remarks>
    ///     <para>
    ///     The rule is lexical because normalization has no tagger (it gives one spoken text whatever annotation families
    ///     are selected), and a tag could not separate the frame anyway: <i>walk</i> in <i>a 5 km walk</i> and <i>took</i>
    ///     in <i>the 10 km took an hour</i> are both tagged as a verb after a noun. The frame is a determiner or a
    ///     possessive directly before a plain number (<see cref="AttributiveDeterminers"/>, a possessive <c>'s</c>, with one
    ///     word of <see cref="AttributiveModifiers"/> allowed between: <i>the first 100 m race</i>), and a word that can head
    ///     a modified noun directly after the unit (<see cref="IsNounLike"/>); a dimension adjective after the unit
    ///     (<i>a 10 m long pole</i>) needs the noun after it. A number with a sign, a currency or a hash, a number that
    ///     starts its sentence, and a unit with nothing after it, or only a clause mark or a sentence boundary, are never
    ///     the frame, so <i>10 m tall</i>, <i>it dropped 10 m.</i>, <i>she ran 10 km yesterday</i> and <i>300 m of rope</i>
    ///     stay plural.
    ///     </para>
    ///     <para>
    ///     The word lists are closed lists of grammar words (determiners, prepositions, auxiliaries, pronouns, adverbs) and
    ///     of the finite verbs that take a measure as their subject: they are inherent to a rule that has no tagger, and a
    ///     verb that is not listed reads the unit singular (the cost is one wrong grammatical number, never a dropped word).
    ///     </para>
    /// </remarks>
    private static bool IsAttributive(ref Ctx c, int unitIndex, bool allowsPeriod)
    {
        // The number: unsigned, not a currency amount, not a hash number, and inside its sentence after a word.
        if (c.Sign != '\0' || c.Symbol != '\0' || c.Hash || c.Index < 1 || c.Tokens[c.Index].StartsSentence)
        {
            return false;
        }

        // A determiner or a possessive directly before the number, with at most one closed-list modifier between.
        var before = c.Index - 1;
        if (!IsJoinedToNext(ref c, before))
        {
            return false;
        }

        if (!IsDeterminerAt(ref c, before)
            && (before < 1 || c.Tokens[before].StartsSentence || !IsJoinedToNext(ref c, before - 1) || !IsModifierAt(ref c, before) || !IsDeterminerAt(ref c, before - 1)))
        {
            return false;
        }

        // The word after the unit: past the abbreviation period of the unit when that is a token of its own.
        var after = NextJoined(c.Text, c.Tokens, unitIndex);
        if (after >= 0 && allowsPeriod && c.Tokens[after].Length == 1 && c.Text[c.Tokens[after].Start] == '.' && c.Tokens[after].Start == ValidToken(c.Text, c.Tokens, unitIndex).End)
        {
            after = NextJoined(c.Text, c.Tokens, after);
        }

        if (after < 0 || !IsNounLike(ref c, after))
        {
            return false;
        }

        // A dimension adjective only describes the measure (a 10 m long pole, a 6 ft tall man): the noun follows it.
        var adjective = ValidToken(c.Text, c.Tokens, after);
        if (!IsOneOf(c.Text.AsSpan(adjective.Start, adjective.Length), DimensionAdjectives, ignoreCase: true))
        {
            return true;
        }

        var noun = NextJoined(c.Text, c.Tokens, after);
        return noun >= 0 && IsNounLike(ref c, noun)
            && !IsOneOf(c.Text.AsSpan(c.Tokens[noun].Start, c.Tokens[noun].Length), DimensionAdjectives, ignoreCase: true);
    }

    /// <summary>
    ///     Tells whether a token is followed, without a gap other than one space, by the token after it.
    /// </summary>
    /// <param name="c">The scanned token, for the text and the tokens.</param>
    /// <param name="index">The index of the first token; below the last token.</param>
    /// <returns><see langword="true"/> when the next token is joined to this one (<see cref="NextJoined"/>) and the two are in one sentence.</returns>
    private static bool IsJoinedToNext(ref Ctx c, int index) =>
        NextJoined(c.Text, c.Tokens, index) == index + 1 && !c.Tokens[index + 1].StartsSentence;

    /// <summary>
    ///     Tells whether the token at an index is a determiner or a possessive that opens the attributive frame.
    /// </summary>
    /// <param name="c">The scanned token, for the text and the tokens.</param>
    /// <param name="index">The token index.</param>
    /// <returns>
    ///     <see langword="true"/> for a word of <see cref="AttributiveDeterminers"/>, or a possessive <c>'s</c> (a word ending in
    ///     <c>'s</c> or a token <c>'s</c> after its host) whose host is not one of <see cref="ContractionHosts"/>, where the
    ///     <c>'s</c> is the contracted <i>is</i> (<i>it's 5 km uphill</i>).
    /// </returns>
    private static bool IsDeterminerAt(ref Ctx c, int index)
    {
        var token = ValidToken(c.Text, c.Tokens, index);
        if (token.Length > MaxWordLength)
        {
            return false;
        }

        var word = c.Text.AsSpan(token.Start, token.Length);
        if (IsOneOf(word, AttributiveDeterminers, ignoreCase: true))
        {
            return true;
        }

        // A possessive: Tom's, the dog's, or a separate 's token right after its host.
        if (word.Length < 2 || word[^1] != 's' || word[^2] is not ('\'' or '\u2019'))
        {
            return false;
        }

        ReadOnlySpan<char> host;
        if (word.Length == 2)
        {
            if (index < 1)
            {
                return false;
            }

            var hostToken = ValidToken(c.Text, c.Tokens, index - 1);
            if (hostToken.End != token.Start || hostToken.Length > MaxWordLength || c.Tokens[index].StartsSentence)
            {
                return false;
            }

            host = c.Text.AsSpan(hostToken.Start, hostToken.Length);
        }
        else
        {
            host = word[..^2];
        }

        return !IsOneOf(host, ContractionHosts, ignoreCase: true);
    }

    /// <summary>
    ///     Tells whether the token at an index is the one modifier that may stand between a determiner and the number.
    /// </summary>
    /// <param name="c">The scanned token, for the text and the tokens.</param>
    /// <param name="index">The token index.</param>
    /// <returns><see langword="true"/> for a word of <see cref="AttributiveModifiers"/>.</returns>
    private static bool IsModifierAt(ref Ctx c, int index)
    {
        var token = ValidToken(c.Text, c.Tokens, index);
        return token.Length <= MaxWordLength && IsOneOf(c.Text.AsSpan(token.Start, token.Length), AttributiveModifiers, ignoreCase: true);
    }

    /// <summary>
    ///     Tells whether the token at an index can head the noun that a number and a unit modify: a word that starts with a
    ///     letter, does not start a retained sentence, and is not one of the grammar words and finite verbs that follow a
    ///     measure standing on its own.
    /// </summary>
    /// <param name="c">The scanned token, for the text and the tokens.</param>
    /// <param name="index">The token index.</param>
    /// <returns>
    ///     <see langword="false"/> for a digit, a mark, a bracket, a single letter, a token that starts a sentence, a word of
    ///     <see cref="MeasureFunctionWords"/>, <see cref="MeasureAuxiliaries"/> or <see cref="MeasureVerbs"/>, and a clitic
    ///     form of an auxiliary (<c>isn't</c>, <c>it'll</c>, <c>they've</c>); <see langword="true"/> for any other word,
    ///     including a plural noun and an <c>-ed</c> or <c>-ing</c> form.
    /// </returns>
    private static bool IsNounLike(ref Ctx c, int index)
    {
        var token = ValidToken(c.Text, c.Tokens, index);
        if (c.Tokens[index].StartsSentence || token.Length > MaxWordLength)
        {
            return false;
        }

        var word = c.Text.AsSpan(token.Start, token.Length);

        // A single letter is a label, a list marker or the sign of a dimension (a 2 yd. b 2 mi.; a 5 km x 3 km), not a noun.
        if (word.Length == 1 || !char.IsLetter(word[0]))
        {
            return false;
        }

        // A clitic form of an auxiliary or a pronoun: isn't, wouldn't, they'll, we've, you're, I'd, I'm. A possessive 's is a noun.
        var apostrophe = word.IndexOfAny('\'', '\u2019');
        if (apostrophe >= 0 && IsOneOf(word[(apostrophe + 1)..], CliticEndings, ignoreCase: true))
        {
            return false;
        }

        var core = apostrophe >= 0 ? word[..apostrophe] : word;
        return !IsOneOf(core, MeasureFunctionWords, ignoreCase: true)
            && !IsOneOf(core, MeasureAuxiliaries, ignoreCase: true)
            && !IsOneOf(core, MeasureVerbs, ignoreCase: true);
    }

    /// <summary>
    ///     Finds the unit that a hyphenated number names: exactly a written unit of <see cref="UnitTable"/> without its
    ///     period, or the meter.
    /// </summary>
    /// <param name="word">The text after the hyphen.</param>
    /// <param name="unit">The unit when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the whole word is the written form of the unit.</returns>
    /// <remarks>
    ///     The other single letters of <see cref="StrictUnitTable"/> and <c>in</c> are not units after a hyphen: <c>3-D</c>,
    ///     <c>5-a-side</c>, <c>2-in-1</c> and <c>12-V</c> are not about a measure often enough to read them.
    /// </remarks>
    private static bool TryGetHyphenatedUnit(ReadOnlySpan<char> word, out UnitEntry unit)
    {
        if (word.SequenceEqual(Meter.Written))
        {
            unit = Meter;
            return true;
        }

        return TryGetUnit(word, out unit, out var hasPeriod) && !hasPeriod;
    }

    /// <summary>
    ///     Finds the unit a written form names.
    /// </summary>
    /// <param name="word">The written form, with an optional trailing period for the units that allow one.</param>
    /// <param name="unit">The unit when this method returns <see langword="true"/>.</param>
    /// <param name="hasPeriod">Whether the written form ended with the period.</param>
    /// <returns><see langword="true"/> for a unit in the (case-sensitive) table.</returns>
    private static bool TryGetUnit(ReadOnlySpan<char> word, out UnitEntry unit, out bool hasPeriod)
    {
        unit = default;
        hasPeriod = false;

        // No unit is longer than four characters (five with a period).
        if (word.Length is 0 or > 5)
        {
            return false;
        }

        var core = word;
        if (word.Length > 1 && word[^1] == '.')
        {
            core = word[..^1];
            hasPeriod = true;
        }

        foreach (var entry in UnitTable)
        {
            if (core.SequenceEqual(entry.Written) && (!hasPeriod || entry.AllowsPeriod))
            {
                unit = entry;
                return true;
            }
        }

        hasPeriod = false;
        return false;
    }

    /// <summary>
    ///     Finds the currency a code or a symbol after a number names.
    /// </summary>
    /// <param name="word">A three-letter code or a single symbol.</param>
    /// <param name="currency">The currency when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for <c>USD</c>, <c>EUR</c>, <c>GBP</c>, <c>JPY</c> or a currency symbol.</returns>
    private static bool TryGetCurrencySuffix(ReadOnlySpan<char> word, out CurrencyEntry currency)
    {
        currency = default;
        if (word.Length == 1 && IsCurrencySymbol(word[0]))
        {
            currency = CurrencyBySymbol(word[0]);
            return true;
        }

        if (word.Length != 3)
        {
            return false;
        }

        foreach (var entry in CurrencyTable)
        {
            if (word.SequenceEqual(entry.Code))
            {
                currency = entry;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Gets the currency of a symbol.
    /// </summary>
    /// <param name="symbol">A symbol for which <see cref="IsCurrencySymbol"/> is true.</param>
    /// <returns>The currency.</returns>
    private static CurrencyEntry CurrencyBySymbol(char symbol)
    {
        foreach (var entry in CurrencyTable)
        {
            if (entry.Symbol == symbol)
            {
                return entry;
            }
        }

        return CurrencyTable[0];
    }

    /// <summary>
    ///     Tells whether a character is one of the handled currency symbols.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for the dollar, euro, pound and yen signs.</returns>
    private static bool IsCurrencySymbol(char character) => character is '$' or '\u20AC' or '\u00A3' or '\u00A5';

    /// <summary>
    ///     Tells whether a word is one of the listed words, comparing without regard to ASCII case
    ///     (invariant, never culture sensitive) unless asked otherwise.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <param name="candidates">The listed words.</param>
    /// <param name="ignoreCase">Whether ASCII case is ignored (invariant); otherwise the comparison is exact.</param>
    /// <returns><see langword="true"/> when the word equals one of the candidates.</returns>
    private static bool IsOneOf(ReadOnlySpan<char> word, string[] candidates, bool ignoreCase = false)
    {
        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var candidate in candidates)
        {
            if (word.Equals(candidate, comparison))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a character is an ASCII digit (never <c>char.IsDigit</c>, which accepts other scripts).
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for <c>0</c> to <c>9</c>.</returns>
    private static bool IsDigit(char character) => character is >= '0' and <= '9';

    /// <summary>
    ///     Tells whether a character is an ASCII letter.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for <c>A</c> to <c>Z</c> and <c>a</c> to <c>z</c>.</returns>
    private static bool IsLetter(char character) => character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');

    /// <summary>
    ///     Tells whether every character is an ASCII digit.
    /// </summary>
    /// <param name="span">The characters; not empty.</param>
    /// <returns><see langword="true"/> when all characters are digits.</returns>
    private static bool AllDigits(ReadOnlySpan<char> span)
    {
        foreach (var character in span)
        {
            if (!IsDigit(character))
            {
                return false;
            }
        }

        return span.Length > 0;
    }

    /// <summary>
    ///     Parses at most three ASCII digits that were already validated.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns>The value.</returns>
    private static int ParseTwo(ReadOnlySpan<char> digits)
    {
        var value = 0;
        foreach (var digit in digits)
        {
            value = (value * 10) + (digit - '0');
        }

        return value;
    }

    /// <summary>
    ///     Tells whether two letters spell an ordinal suffix (<c>st</c>, <c>nd</c>, <c>rd</c>, <c>th</c>), in any case.
    /// </summary>
    /// <param name="suffix">The two characters.</param>
    /// <returns><see langword="true"/> for an ordinal suffix of either case.</returns>
    private static bool IsOrdinalSuffixWord(ReadOnlySpan<char> suffix) =>
        suffix.Length == 2
        && (suffix.Equals("st", StringComparison.OrdinalIgnoreCase)
            || suffix.Equals("nd", StringComparison.OrdinalIgnoreCase)
            || suffix.Equals("rd", StringComparison.OrdinalIgnoreCase)
            || suffix.Equals("th", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///     Tells whether the text after digits is a decade suffix: <c>s</c>, <c>'s</c> or the
    ///     typographic <c>&#8217;s</c>.
    /// </summary>
    /// <param name="rest">The text after the digits.</param>
    /// <returns><see langword="true"/> for a decade suffix.</returns>
    private static bool IsDecadeSuffix(ReadOnlySpan<char> rest) =>
        (rest.Length == 1 && rest[0] == 's') || (rest.Length == 2 && rest[0] is '\'' or '\u2019' && rest[1] == 's');

    /// <summary>
    ///     Tells whether digits form a decade: two digits (first not zero) or four digits (1000 to
    ///     2099), ending in zero.
    /// </summary>
    /// <param name="digits">The integer digits.</param>
    /// <returns><see langword="true"/> for a decade.</returns>
    private static bool IsDecadeDigits(ReadOnlySpan<char> digits)
    {
        if (digits.Length == 2)
        {
            return digits[0] != '0' && digits[1] == '0';
        }

        return digits.Length == 4 && digits[3] == '0' && digits[0] != '0' && IsYearRange(digits);
    }

    /// <summary>
    ///     Tells whether four digits are a value from 1000 to 2099.
    /// </summary>
    /// <param name="digits">The digits; exactly four.</param>
    /// <returns><see langword="true"/> for 1000 to 2099.</returns>
    private static bool IsYearRange(ReadOnlySpan<char> digits) =>
        digits.Length == 4 && (digits[0] == '1' || (digits[0] == '2' && digits[1] == '0'));

    /// <summary>
    ///     Tells whether two groups are a year span in shorthand: a four-digit year from 1100 to 2099 and a right group
    ///     of two digits, without a leading zero, above the last two digits of the year (<c>1995-97</c>, <c>2020-21</c>).
    /// </summary>
    /// <param name="year">The left group.</param>
    /// <param name="shortEnd">The right group.</param>
    /// <returns><see langword="true"/> for a shorthand year span.</returns>
    private static bool IsYearSpanShorthand(ReadOnlySpan<char> year, ReadOnlySpan<char> shortEnd)
    {
        if (year.Length != 4 || shortEnd.Length != 2 || shortEnd[0] == '0')
        {
            return false;
        }

        // The year is 1100 to 2099
        var inRange = (year[0] == '1' && year[1] != '0') || (year[0] == '2' && year[1] == '0');
        var yearEnd = ((year[2] - '0') * 10) + (year[3] - '0');
        var end = ((shortEnd[0] - '0') * 10) + (shortEnd[1] - '0');
        return inRange && end > yearEnd;
    }

    /// <summary>
    ///     Tells whether one or two digits are a day of the month (1 to 31).
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns><see langword="true"/> for 1 to 31.</returns>
    private static bool IsDayValue(ReadOnlySpan<char> digits)
    {
        if (digits.Length is 0 or > 2)
        {
            return false;
        }

        var value = ParseTwo(digits);
        return value is >= 1 and <= 31;
    }

    /// <summary>
    ///     Tells whether one or two digits are an hour of the 12-hour clock (1 to 12).
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns><see langword="true"/> for 1 to 12.</returns>
    private static bool IsHour12(ReadOnlySpan<char> digits)
    {
        if (digits.Length is 0 or > 2)
        {
            return false;
        }

        var value = ParseTwo(digits);
        return value is >= 1 and <= 12;
    }

    /// <summary>
    ///     Tells whether a word is <c>am</c> or <c>pm</c>.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <param name="uppercaseAllowed">Whether <c>AM</c> and <c>PM</c> count too.</param>
    /// <returns><see langword="true"/> for a meridiem.</returns>
    private static bool IsMeridiem(ReadOnlySpan<char> word, bool uppercaseAllowed) =>
        word.Length == 2
        && (word.SequenceEqual("am") || word.SequenceEqual("pm")
            || (uppercaseAllowed && (word.SequenceEqual("AM") || word.SequenceEqual("PM"))));

    /// <summary>
    ///     Gets the words of a meridiem.
    /// </summary>
    /// <param name="word">A word for which <see cref="IsMeridiem"/> is true.</param>
    /// <returns><c>A M</c> or <c>P M</c>.</returns>
    private static string MeridiemWords(ReadOnlySpan<char> word) => word[0] is 'a' or 'A' ? "A M" : "P M";
}
