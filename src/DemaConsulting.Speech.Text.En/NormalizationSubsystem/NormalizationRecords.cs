namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

// Typed rows of the normalization data tables (Resources/normalization/*.tsv). Every enumeration is the closed set of
// values one column may hold; a table spells a member in lower-case kebab-case (ExtLetters is "ext-letters"), so adding
// a word or a row is a data edit and adding a new kind of row is a code change.

/// <summary>How an acronym is spoken.</summary>
internal enum AcronymMode
{
    /// <summary>Said as the word it is written as (<c>NASA</c>); the spoken text only differs in case (<c>PIN</c> is "pin").</summary>
    Word,

    /// <summary>Spelled letter by letter (<c>FBI</c> is "F B I").</summary>
    Letters,

    /// <summary>An established respelling (<c>JSON</c> is "jay-son", <c>IEEE</c> is "I triple E", <c>OK</c> is "okay").</summary>
    Form,
}

/// <summary>Whether a form is matched in its written case only or in every case.</summary>
internal enum CaseMatch
{
    /// <summary>The written case only.</summary>
    Exact,

    /// <summary>Every case (chat words are letters in any case).</summary>
    Any,
}

/// <summary>A listed initialism or acronym word.</summary>
/// <param name="Form">The token as written.</param>
/// <param name="Spoken">What is said.</param>
/// <param name="Mode">How it is said.</param>
/// <param name="Ambiguous">Whether the form is also an ordinary word in capitals (it then stays a word inside shouted text).</param>
/// <param name="AnyCase">Whether the form is matched in every case.</param>
internal sealed record AcronymInfo(string Form, string Spoken, AcronymMode Mode, bool Ambiguous, bool AnyCase);

/// <summary>The kind of a letter compound.</summary>
internal enum LetterCompoundKind
{
    /// <summary>A slash, ampersand or semicolon compound of letters (<c>TCP/IP</c>, <c>Q&amp;A</c>, <c>TL;DR</c>).</summary>
    Compound,

    /// <summary>Text-speak with a digit (<c>gr8</c>, <c>4u</c>).</summary>
    Textspeak,

    /// <summary>An established compound of a letter and a word that keeps its hyphen (<c>T-shirt</c>, <c>X-ray</c>, <c>A-list</c>); matched in every case.</summary>
    Hyphen,

    /// <summary>A switch-state word in capitals (<c>ON</c>, <c>OFF</c>, <c>OPEN</c>, <c>CLOSED</c>) that is read as the word when every part of a slash pair is one (<c>ON/OFF</c>), never alone.</summary>
    State,
}

/// <summary>A letter compound or text-speak word.</summary>
/// <param name="Form">The token as written.</param>
/// <param name="Spoken">What is said.</param>
/// <param name="Kind">The kind.</param>
internal sealed record LetterCompoundInfo(string Form, string Spoken, LetterCompoundKind Kind);

/// <summary>How an abbreviation relates to the words around it (decides its period and the sentence break after it).</summary>
internal enum AbbreviationRole
{
    /// <summary>Precedes a name or number (<c>Dr. Smith</c>); its period never ends a sentence.</summary>
    Prefix,

    /// <summary>Follows a name or street (<c>Main St.</c>); its period may end a sentence.</summary>
    Suffix,

    /// <summary>Used either way (<c>etc.</c>).</summary>
    Free,

    /// <summary>The ordinary word followed by a real period (<c>No.</c> as in "No. I don't"); not replaced.</summary>
    Word,

    /// <summary>Part of a place name (<c>St. Louis</c>, <c>Ft. Worth</c>).</summary>
    Place,
}

/// <summary>Context conditions of an abbreviation reading, combined with <c>+</c> in the table.</summary>
[Flags]
internal enum AbbreviationGuards
{
    /// <summary>No condition (written <c>-</c>).</summary>
    None = 0,

    /// <summary>The next word starts with a capital letter.</summary>
    NextCap = 1,

    /// <summary>The next token starts with a digit.</summary>
    NextDigit = 2,

    /// <summary>The previous token does not start with a digit.</summary>
    PrevNotNumber = 4,

    /// <summary>The next token starts with a digit or is a month name or abbreviation.</summary>
    NextDate = 8,

    /// <summary>The previous token starts with a digit.</summary>
    PrevNumber = 16,

    /// <summary>The next token starts with a digit or is a Roman numeral of two or more letters; a lone <c>I</c> is the pronoun (<c>No. I</c>).</summary>
    NextNumber = 32,

    /// <summary>A word stands before the form, a name or a street it follows (<c>Elm Ave</c>, not the <c>Ave</c> of <c>Ave Maria</c>).</summary>
    PrevWord = 64,
}

/// <summary>One reading of a written abbreviation; a form may have several.</summary>
/// <param name="Form">The token as written (a trailing period is part of the form).</param>
/// <param name="Spoken">What is said.</param>
/// <param name="Role">How the reading relates to its neighbors.</param>
/// <param name="IsDefault">Whether this is the reading used when the context is inconclusive (one per form).</param>
/// <param name="Guards">The context conditions that must hold for the reading.</param>
/// <param name="Note">A free-text note; may be empty.</param>
internal sealed record AbbreviationInfo(string Form, string Spoken, AbbreviationRole Role, bool IsDefault, AbbreviationGuards Guards, string Note);

/// <summary>The family of a unit.</summary>
internal enum UnitFamily
{
    /// <summary>A length.</summary>
    Length,

    /// <summary>An area.</summary>
    Area,

    /// <summary>A volume or capacity.</summary>
    Volume,

    /// <summary>A mass or weight.</summary>
    Mass,

    /// <summary>A time.</summary>
    Time,

    /// <summary>A speed or rate of travel.</summary>
    Speed,

    /// <summary>A temperature or an angle of heat.</summary>
    Temperature,

    /// <summary>A pressure.</summary>
    Pressure,

    /// <summary>An energy.</summary>
    Energy,

    /// <summary>A power.</summary>
    Power,

    /// <summary>A force.</summary>
    Force,

    /// <summary>An electrical quantity.</summary>
    Electric,

    /// <summary>A frequency.</summary>
    Frequency,

    /// <summary>A data size.</summary>
    Data,

    /// <summary>A data rate.</summary>
    DataRate,

    /// <summary>An angle.</summary>
    Angle,

    /// <summary>A ratio, share or other rate (<c>%</c>, <c>ppm</c>).</summary>
    Ratio,

    /// <summary>A count or amount of a substance, a quantity of items.</summary>
    Amount,

    /// <summary>A light, sound or radiation quantity.</summary>
    Radiation,

    /// <summary>A unit of a kind not listed above.</summary>
    Other,
}

/// <summary>One reading of a unit symbol; a letter-like symbol may have several, each selected by a cue group.</summary>
/// <param name="Symbol">The symbol as written, case-sensitive.</param>
/// <param name="Singular">The singular name.</param>
/// <param name="Plural">The plural name.</param>
/// <param name="Family">The family.</param>
/// <param name="LetterCue">The cue group that selects this reading of an ambiguous symbol, or <see langword="null"/> when the symbol needs none.</param>
internal sealed record UnitInfo(string Symbol, string Singular, string Plural, UnitFamily Family, CueGroup? LetterCue);

/// <summary>How the minor unit of a currency is spoken.</summary>
internal enum CurrencyForm
{
    /// <summary>Dollars "and" cents (<c>$5.50</c> is "five dollars and fifty cents").</summary>
    AndCents,

    /// <summary>The short form (<c>£5.50</c> is "five pounds fifty").</summary>
    Short,

    /// <summary>No minor unit (yen).</summary>
    None,

    /// <summary>Old British money (<c>7s.</c>, <c>6d.</c>).</summary>
    Old,
}

/// <summary>A currency.</summary>
/// <param name="Sign">The written sign, or empty when the currency has none.</param>
/// <param name="Code">The three-letter code, or empty when the row is a sign only.</param>
/// <param name="MajorSingular">The singular name of the major unit.</param>
/// <param name="MajorPlural">The plural name of the major unit.</param>
/// <param name="MinorSingular">The singular name of the minor unit, or empty.</param>
/// <param name="MinorPlural">The plural name of the minor unit, or empty.</param>
/// <param name="Form">How the minor unit is spoken.</param>
internal sealed record CurrencyInfo(string Sign, string Code, string MajorSingular, string MajorPlural, string MinorSingular, string MinorPlural, CurrencyForm Form);

/// <summary>The context that selects a spoken form of a symbol.</summary>
internal enum SymbolContext
{
    /// <summary>Any context (the fallback).</summary>
    Any,

    /// <summary>Between two operands (<c>a = b</c>).</summary>
    Operand,

    /// <summary>Directly before a number (<c>~10</c>, <c>#5</c>).</summary>
    BeforeNumber,

    /// <summary>Directly after a number (<c>20#</c>).</summary>
    AfterNumber,

    /// <summary>Directly before a word (<c>#sunset</c>).</summary>
    BeforeWord,

    /// <summary>Standing alone (<c>press #</c>).</summary>
    Alone,

    /// <summary>Inside code (<c>&amp;&amp;</c>, <c>#include</c>).</summary>
    Code,

    /// <summary>Inside prose.</summary>
    Prose,
}

/// <summary>A symbol and the context that selects its spoken form.</summary>
/// <param name="Symbol">The symbol as written.</param>
/// <param name="Context">The context.</param>
/// <param name="Spoken">What is said.</param>
internal sealed record SymbolInfo(string Symbol, SymbolContext Context, string Spoken);

/// <summary>The kind of a place word.</summary>
internal enum PlaceKind
{
    /// <summary>A state (<c>OR</c>, <c>Ore.</c>).</summary>
    State,

    /// <summary>A territory or district.</summary>
    Territory,

    /// <summary>A compass letter or compound (<c>NW</c>).</summary>
    Compass,

    /// <summary>A street type (<c>Ave</c>).</summary>
    Street,

    /// <summary>An address unit word (<c>Ste</c>, <c>Apt</c>).</summary>
    UnitWord,
}

/// <summary>A place word.</summary>
/// <param name="Form">The token as written.</param>
/// <param name="Spoken">What is said.</param>
/// <param name="Kind">The kind.</param>
internal sealed record PlaceInfo(string Form, string Spoken, PlaceKind Kind);

/// <summary>The kind of a code word.</summary>
internal enum CodeWordKind
{
    /// <summary>A file extension that is spelled (<c>pdf</c> is "P D F").</summary>
    ExtLetters,

    /// <summary>A file extension that is said as a word (<c>json</c> is "jay-son").</summary>
    ExtWord,

    /// <summary>A word of code or a key name (<c>src</c> is "source", <c>Ctrl</c> is "Control").</summary>
    Word,
}

/// <summary>A file extension or code word.</summary>
/// <param name="Form">The word as written, without a leading dot, matched in every case.</param>
/// <param name="Spoken">What is said.</param>
/// <param name="Kind">The kind.</param>
internal sealed record CodeWordInfo(string Form, string Spoken, CodeWordKind Kind);

/// <summary>The groups of context words (see <c>cues.tsv</c>); a group is a code concept, its words are data.</summary>
internal enum CueGroup
{
    /// <summary>Makes a four-digit number a year (<c>in</c>, <c>since</c>); after the number an era word (<c>AD</c>).</summary>
    Year,

    /// <summary>A quantity word before a number (<c>over</c>, <c>nearly</c>): the number is a value.</summary>
    Quantity,

    /// <summary>A plural noun the number counts (<c>people</c>, <c>rooms</c>); also cancels a year or date reading.</summary>
    CountedNoun,

    /// <summary>A magnitude word after a number (<c>million</c>).</summary>
    Magnitude,

    /// <summary>An approximator before a number (<c>about</c>, <c>around</c>); what follows decides.</summary>
    Approximator,

    /// <summary>A word before a number that makes it an identifier (<c>Flight</c>, <c>Room</c>, <c>#</c>).</summary>
    Identifier,

    /// <summary>A singular document-label noun before a pair of dashed numbers that makes the pair an identifier read with "dash" (<c>Addendum 176-1</c>, <c>Exhibit 2-3</c>), where a single number after it keeps its own reading (<c>Test 2024</c>).</summary>
    PairLabel,

    /// <summary>A word before a number that makes it a phone number (<c>Call</c>, <c>Dial</c>).</summary>
    Phone,

    /// <summary>A word before a dashed pair that makes it a range (<c>pages</c>, <c>between</c>).</summary>
    Range,

    /// <summary>A score or record word (<c>won</c>, <c>lost</c>, <c>record</c>).</summary>
    Score,

    /// <summary>A word before a dotted number that makes it a version (<c>version</c>, <c>release</c>); after it <c>later</c>.</summary>
    Version,

    /// <summary>A word before a numeric group that makes it a date (<c>on</c>, <c>due</c>, <c>birthday</c>).</summary>
    Date,

    /// <summary>A time cue (<c>at</c>, <c>wake</c> before; <c>hours</c>, <c>UTC</c> after).</summary>
    Time,

    /// <summary>A duration cue (<c>took</c>, <c>lasted</c>, <c>runtime</c>).</summary>
    Duration,

    /// <summary>A word before a short span of time (<c>after</c>, <c>within</c>, <c>every</c>, <c>wait</c>): <c>m</c> and <c>s</c> are minutes and seconds.</summary>
    Elapsed,

    /// <summary>A ratio, odds or scale cue (<c>ratio</c>, <c>mix</c>, <c>odds</c>).</summary>
    Ratio,

    /// <summary>A rating or test cue (<c>rated</c>, <c>quiz</c>, <c>passed</c>).</summary>
    Rating,

    /// <summary>A counter noun before a pair (<c>page</c>, <c>step</c>, <c>slide</c>).</summary>
    Counter,

    /// <summary>A price verb (<c>paid</c>, <c>cost</c>).</summary>
    PriceVerb,

    /// <summary>A distance word (<c>gap</c>, <c>from</c>, <c>long</c>): <c>M</c> and <c>m</c> are meters.</summary>
    Distance,

    /// <summary>A calculation verb (<c>Evaluate</c>, <c>Compute</c>): a glued dash is "minus".</summary>
    Calculation,

    /// <summary>A blood-pressure word (<c>BP</c>, <c>pressure</c>, <c>mmHg</c>).</summary>
    BloodPressure,

    /// <summary>A role noun after <c>Nx</c> (<c>engineer</c>).</summary>
    RoleNoun,

    /// <summary>A head before a letter that keeps it a letter (<c>Runway</c>, <c>Room</c>, <c>Type</c>).</summary>
    LetterHead,

    /// <summary>A dimension word after a unit (<c>tall</c>, <c>wide</c>); makes <c>in</c> inches.</summary>
    Dimension,

    /// <summary>A size noun after a pair that makes <c>x</c> "by" (<c>grid</c>, <c>pixels</c>).</summary>
    DimensionNoun,

    /// <summary>A noun a unit letter cannot measure, so the letter is a label (<c>printer</c>, <c>train</c>, <c>shirt</c>).</summary>
    LabelNoun,

    /// <summary>A time or event noun after <c>the</c> and a numeral (<c>century</c>, <c>Games</c>).</summary>
    EraNoun,

    /// <summary>A force word near <c>g</c> (<c>pulled</c>, <c>turn</c>): the G force.</summary>
    Force,

    /// <summary>A temperature word near <c>K</c> (<c>boils</c>, <c>cools</c>): kelvins.</summary>
    Temperature,

    /// <summary>A pressure word near <c>mb</c> or <c>MB</c> (<c>pressure</c>, <c>barometer</c>): millibars.</summary>
    Pressure,

    /// <summary>A molar word near <c>M</c> (<c>solution</c>, <c>concentration</c>): molar.</summary>
    Molar,

    /// <summary>A data noun near <c>M</c> or <c>B</c> (<c>log</c>, <c>file</c>, <c>disk</c>): megabytes and bytes.</summary>
    DataNoun,

    /// <summary>A wind noun after a compass letter (<c>wind</c>, <c>gusts</c>).</summary>
    Wind,

    /// <summary>A place noun after a two-letter code (<c>county</c>, <c>coast</c>).</summary>
    PlaceNoun,

    /// <summary>A word before an ambiguous capital word that makes it an initialism (<c>the</c>, <c>of</c>, <c>in</c>).</summary>
    InitialismLead,

    /// <summary>A word before a month or weekday word that makes it an ordinary word (<c>the</c>, <c>not</c>, <c>she</c>).</summary>
    Pronoun,

    /// <summary>A book name before a chapter and verse (<c>John</c>, <c>Psalm</c>).</summary>
    Book,

    /// <summary>A section marker before a dotted number (<c>Section</c>, <c>§</c>).</summary>
    Section,

    /// <summary>A head before a number whose reading a fixed format, a secret or an established name decides, so the thousand reading of a designation (R55) never applies to it (<c>pin</c>, <c>code</c>, <c>port</c>, <c>ext</c>, <c>line</c>, <c>Office</c>, <c>Boeing</c>).</summary>
    FixedNumber,

    /// <summary>A noun a year dates (<c>dollars</c> in <c>1995 dollars</c>).</summary>
    DatedNoun,

    /// <summary>A container or adjective after a fraction (<c>cup</c>, <c>full</c>).</summary>
    Container,

    /// <summary>A word before a decade plural (<c>the</c>, <c>early</c>, <c>mid</c>).</summary>
    DecadeLead,

    /// <summary>A word before a bracketed number that makes it the object of the sentence (<c>See</c>, <c>says</c>).</summary>
    Reference,

    /// <summary>A determiner before a number that opens a modifier frame (<c>a</c>, <c>the</c>, <c>my</c>).</summary>
    Determiner,

    /// <summary>An ordinal or modifier between a determiner and a number (<c>first</c>, <c>new</c>).</summary>
    Modifier,

    /// <summary>A function word after a measure that shows the measure stands alone, so the unit is plural (<c>of</c>, <c>and</c>, <c>away</c>).</summary>
    FunctionWord,

    /// <summary>An auxiliary or modal verb after a measure that shows the measure is a subject (<c>is</c>, <c>can</c>).</summary>
    Auxiliary,

    /// <summary>A finite verb after a measure that shows the measure is a subject (<c>took</c>, <c>costs</c>).</summary>
    MeasureVerb,

    /// <summary>A plural noun before a dashed pair that names a contiguous set, spoken with "through" (<c>pages</c>, <c>pp.</c>, <c>grades</c>).</summary>
    Contiguous,

    /// <summary>A word before an approximator that makes the following four-digit number a year (<c>built</c>, <c>fell</c>, <c>happened</c>).</summary>
    Event,

    /// <summary>A word near a leading-point three-digit number that makes it a batting average (<c>hit</c>, <c>hitter</c>, <c>batting</c>).</summary>
    Batting,

    /// <summary>A capitalized word that opens a sentence or clause and is no name (<c>The</c>, <c>But</c>); matched in exact case.</summary>
    Starter,

    /// <summary>A name suffix or credential that continues a name (<c>Jr</c>, <c>Ph.D</c>); matched in exact case.</summary>
    NameSuffix,

    /// <summary>A Roman-shaped capital word that is no numeral (<c>MIX</c>, <c>LIV</c>); matched in exact case.</summary>
    NonNumeral,

    /// <summary>The tens (before) and the units (after) of a written compound number (<c>twenty-five</c>).</summary>
    NumberWord,

    /// <summary>The letters of an ordinal suffix (<c>st</c>, <c>nd</c>, <c>rd</c>, <c>th</c>).</summary>
    OrdinalSuffix,

    /// <summary>A garment or product size written like a Roman numeral (<c>XL</c>).</summary>
    Size,

    /// <summary>A head word before a size, so the size stays letters (<c>Class</c>, <c>Grade</c>); matched in exact case.</summary>
    SizeHead,

    /// <summary>The last word of an event name that takes every valid Roman numeral (<c>Bowl</c>, <c>War</c>); matched in exact case.</summary>
    EventHead,

    /// <summary>The event word whose numeral is a proper name and is capitalized (<c>War</c>: World War Two); matched in exact case.</summary>
    ProperNumber,

    /// <summary>The word that makes a pair a fraction (<c>of</c>).</summary>
    Of,

    /// <summary>The joining word of a range or odds (<c>to</c>).</summary>
    To,

    /// <summary>The joining word after <c>between</c> and in a list (<c>and</c>).</summary>
    And,

    /// <summary>A conjunction that joins the items of a list (<c>and</c>, <c>or</c>); matched in exact case.</summary>
    Conjunction,

    /// <summary>The word that makes a range two-sided (<c>between</c>).</summary>
    Between,

    /// <summary>A word that opens a range of two percentages or amounts (<c>from</c>, <c>between</c>).</summary>
    RangeOpener,

    /// <summary>The word that is no price cue (<c>for</c>).</summary>
    For,

    /// <summary>The definite article (<c>the</c>).</summary>
    Article,

    /// <summary>The word that ends odds written "to win" (<c>win</c>); matched in exact case.</summary>
    Win,

    /// <summary>The word after a clock time that says it is noon (<c>noon</c>).</summary>
    Noon,

    /// <summary>The word after a colon pair that makes it an aspect ratio (<c>aspect</c>).</summary>
    Aspect,

    /// <summary>A colon pair that is an aspect ratio by itself (<c>16:9</c>); matched in exact case.</summary>
    AspectRatio,

    /// <summary>A running word near a <c>10K</c> (<c>ran</c>, <c>marathon</c>); matched in exact case.</summary>
    Running,

    /// <summary>A kitchen vessel after a fraction glyph (<c>cup</c>, <c>teaspoon</c>); matched in exact case.</summary>
    KitchenMeasure,

    /// <summary>A preprocessor directive after a hash (<c>include</c>, <c>define</c>); matched in exact case.</summary>
    Directive,

    /// <summary>The word or sign that joins a day and a clock time (<c>at</c>, <c>@</c>); matched in exact case.</summary>
    AtMark,

    /// <summary>A preposition after a compass code that shows the code is a direction (<c>of</c>, <c>to</c>); matched in exact case.</summary>
    Preposition,

    /// <summary>A unit symbol that is written in the plural before a noun (<c>oz</c>, <c>tbsp</c>); matched in exact case.</summary>
    WrittenPlural,

    /// <summary>The unit symbol that is also a preposition, so a determiner before the number makes it inches (<c>in</c>); matched in exact case.</summary>
    InchSymbol,

    /// <summary>The two words of "per cent", the percent sign written out: <c>per</c> before and <c>cent</c> after (<c>5 per cent</c>); matched in every case.</summary>
    PercentWord,

    /// <summary>A word before a bare unit symbol that makes it the one unit (<c>per kg</c>, <c>the kg</c>); matched in every case.</summary>
    SingularUnit,

    /// <summary>A noun after a symbol that names the symbol itself (<c>sign</c>, <c>mark</c>), so the symbol is not spoken with "sign" again (<c>the $ sign</c> is "the dollar sign").</summary>
    SymbolNoun,

    /// <summary>The name of a command-line program that a <c>--</c> after it ends the options of (<c>git</c>, <c>npm</c>, <c>dotnet</c>); matched in every case.</summary>
    Command,

    /// <summary>An ordinary English word that the fallback test would spell when it is written in capitals (<c>go</c>, <c>birds</c>, <c>world</c>); in a sentence that also has lower-case words it is read as the word (R75); matched in every case.</summary>
    ShoutWord,
}

/// <summary>Where a cue word stands relative to the token it explains.</summary>
internal enum CuePosition
{
    /// <summary>Before the token.</summary>
    Before,

    /// <summary>After the token.</summary>
    After,

    /// <summary>Either side.</summary>
    Either,
}

/// <summary>One cue word of a group.</summary>
/// <param name="Group">The group.</param>
/// <param name="Word">The word, matched in every case, a single token.</param>
/// <param name="Position">Where the word stands.</param>
internal sealed record CueInfo(CueGroup Group, string Word, CuePosition Position);

/// <summary>The dialect in which a separator has its spoken name.</summary>
internal enum SeparatorDialect
{
    /// <summary>Every dialect.</summary>
    Any,

    /// <summary>A web address or e-mail address.</summary>
    Url,

    /// <summary>Code, a path or a command.</summary>
    Code,
}

/// <summary>The kind of a zone row.</summary>
internal enum ZoneKind
{
    /// <summary>A time zone code, spelled (<c>EST</c> is "E S T").</summary>
    Zone,

    /// <summary>A meridiem (<c>a.m.</c> is "A M").</summary>
    Meridiem,

    /// <summary>A special word (<c>Z</c> is "Zulu", <c>noon</c>, <c>midnight</c>).</summary>
    Special,
}

/// <summary>A time zone, meridiem or special time word.</summary>
/// <param name="Form">The form as written, matched in every case.</param>
/// <param name="Spoken">What is said.</param>
/// <param name="Kind">The kind.</param>
internal sealed record ZoneInfo(string Form, string Spoken, ZoneKind Kind);

/// <summary>Whether a calendar row is a month or a weekday.</summary>
internal enum CalendarKind
{
    /// <summary>A month.</summary>
    Month,

    /// <summary>A weekday.</summary>
    Weekday,
}

/// <summary>One written spelling of a month or weekday.</summary>
/// <param name="Form">The spelling as written (a period is part of the form), matched in every case.</param>
/// <param name="Canonical">The full name.</param>
/// <param name="Kind">Month or weekday.</param>
/// <param name="Number">The month number 1 to 12 (January is 1) or the weekday number 1 to 7 (Monday is 1).</param>
internal sealed record CalendarInfo(string Form, string Canonical, CalendarKind Kind, int Number);

/// <summary>A named fraction denominator.</summary>
/// <param name="Denominator">The denominator, 2 or more.</param>
/// <param name="Singular">The singular name (<c>third</c>).</param>
/// <param name="Plural">The plural name (<c>thirds</c>).</param>
internal sealed record DenominatorInfo(int Denominator, string Singular, string Plural);

/// <summary>The role of a word before a Roman numeral.</summary>
internal enum RomanContextKind
{
    /// <summary>A ruler's name: the numeral is an ordinal with "the" (<c>Henry VIII</c>).</summary>
    Regnal,

    /// <summary>A ruler's title: a numeral after the name that follows it is regnal (<c>King Zog II</c>).</summary>
    RegnalTitle,

    /// <summary>A series name: the numeral is a cardinal (<c>Rocky II</c>).</summary>
    Series,

    /// <summary>A head word: the numeral is a cardinal (<c>Chapter IV</c>).</summary>
    Head,

    /// <summary>A name or head whose letter stays a letter (<c>Malcolm X</c>, <c>size XL</c>).</summary>
    StaysLetters,
}

/// <summary>A word or name that decides how a following Roman numeral is read.</summary>
/// <param name="Name">One or more words as written, matched in every case.</param>
/// <param name="Kind">The role.</param>
internal sealed record RomanContextInfo(string Name, RomanContextKind Kind);

/// <summary>The kind of a fixed idiom.</summary>
internal enum IdiomKind
{
    /// <summary>A number idiom (<c>24/7</c>, <c>50/50</c>, <c>4x4</c>, <c>Catch-22</c>).</summary>
    Idiom,

    /// <summary>A service code (<c>911</c>, <c>1-800</c>).</summary>
    Service,

    /// <summary>An aircraft model (<c>747</c>).</summary>
    Aircraft,

    /// <summary>A team name (<c>76ers</c>).</summary>
    Team,

    /// <summary>An event name (<c>9/11</c>).</summary>
    Event,

    /// <summary>Any other name (<c>Y2K</c>, <c>401k</c>).</summary>
    Name,
}

/// <summary>A reading that rules cannot derive.</summary>
/// <param name="Form">The form as written, case-sensitive; may be several tokens.</param>
/// <param name="Spoken">What is said.</param>
/// <param name="Kind">The kind.</param>
internal sealed record IdiomInfo(string Form, string Spoken, IdiomKind Kind);

/// <summary>The kind of a letter-digit name.</summary>
internal enum NameTokenKind
{
    /// <summary>Letters glued to digits that are a name, tag or unit (<c>3D</c>, <c>5G</c>, <c>MP3</c>).</summary>
    LetterDigit,

    /// <summary>A noun after a K number that keeps the letter K (<c>race</c>, <c>display</c>).</summary>
    KName,

    /// <summary>A product or license name that is a version cue (<c>iOS</c>, <c>Python</c>).</summary>
    Product,

    /// <summary>A pre-release or stage tag of a version (<c>rc</c>, <c>final</c>).</summary>
    Prerelease,

    /// <summary>A Greek-letter name (<c>beta</c>, <c>omega</c>): also a pre-release tag, and a code when a number is joined to it by a hyphen in any case (<c>3966-Alpha</c>).</summary>
    Greek,

    /// <summary>A NATO word (<c>hotel</c>): a code when a number is joined to it by a hyphen only when it is capitalized or all capitals (<c>3966-Hotel</c>).</summary>
    Nato,
}

/// <summary>A letter-digit name, K name, product or pre-release tag.</summary>
/// <param name="Form">The form as written, case-sensitive.</param>
/// <param name="Spoken">What is said.</param>
/// <param name="Kind">The kind.</param>
internal sealed record NameTokenInfo(string Form, string Spoken, NameTokenKind Kind);

/// <summary>The role of a context word of the clitic classifier; the value indexes the word sets.</summary>
internal enum CliticRole
{
    /// <summary>A word after which an <c>'s</c> is a contraction rather than a possessive (<c>it's</c>).</summary>
    ContractionHost,

    /// <summary>A word that makes a preceding <c>'s</c> mean <c>has</c> (<c>it's been</c>).</summary>
    HasFollower,

    /// <summary>A word that, after a noun or name, makes a following <c>'s</c> a contraction (<c>John's not here</c>).</summary>
    PossessiveNext,

    /// <summary>An adverb skipped when looking for the word after an <c>'s</c>.</summary>
    SkipAfterS,

    /// <summary>An adverb skipped when looking for the word after a <c>'d</c>.</summary>
    SkipAfterD,

    /// <summary>A word that makes a preceding <c>'d</c> mean <c>had</c> (<c>I'd better</c>).</summary>
    HadFollower,
}
