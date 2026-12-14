using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The word lists of the English normalizer: abbreviations, acronyms, units, currencies, cue words and the other
///     tables embedded as <c>Resources/normalization/*.tsv</c>, validated once and indexed for fast lookup.
/// </summary>
/// <remarks>
///     The lists are data, not code: a new acronym, abbreviation, unit or cue word is a row in a table and needs no
///     code change. Loading is strict (see <see cref="DataTable"/>): a table that does not match its schema, a duplicate
///     key, an unknown enumeration value or a spoken form that breaks the grammar fails the load with
///     <c>file:line: reason</c>, so a defective edit is found by the first test that loads the data. An instance is
///     immutable and thread-safe; <see cref="Default"/> is loaded once and shared, and <see cref="FromTables"/> builds
///     an instance over in-memory tables for tests. The lookups never allocate on a miss.
/// </remarks>
internal sealed class NormalizationData
{
    /// <summary>The manifest name prefix of the embedded tables.</summary>
    private const string ResourcePrefix = "DemaConsulting.Speech.Text.En.Resources.normalization.";

    /// <summary>The lazily loaded default data; loading is deterministic and a failure is cached.</summary>
    private static readonly Lazy<NormalizationData> LazyDefault = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The column lists of the tables, in the order of <see cref="TableNames"/>; an optional column may be empty.</summary>
    private static readonly string[] AcronymColumns = ["form", "spoken", "mode", "ambiguous", "case"];

    /// <summary>The columns of <c>abbreviations.tsv</c>.</summary>
    private static readonly string[] AbbreviationColumns = ["form", "spoken", "class", "default", "guard", "note"];

    /// <summary>The columns of <c>units.tsv</c>.</summary>
    private static readonly string[] UnitColumns = ["symbol", "singular", "plural", "family", "letter-cue"];

    /// <summary>The columns of <c>currencies.tsv</c>.</summary>
    private static readonly string[] CurrencyColumns =
        ["sign", "code", "major-singular", "major-plural", "minor-singular", "minor-plural", "form"];

    /// <summary>The columns of <c>symbols.tsv</c>.</summary>
    private static readonly string[] SymbolColumns = ["symbol", "context", "spoken"];

    /// <summary>The columns of <c>places.tsv</c>, <c>code-words.tsv</c>, <c>zones.tsv</c>, <c>idioms.tsv</c> and <c>name-tokens.tsv</c>.</summary>
    private static readonly string[] FormSpokenKindColumns = ["form", "spoken", "kind"];

    /// <summary>The columns of <c>cues.tsv</c>.</summary>
    private static readonly string[] CueColumns = ["group", "word", "position"];

    /// <summary>The columns of <c>separators.tsv</c>.</summary>
    private static readonly string[] SeparatorColumns = ["char", "spoken", "dialect"];

    /// <summary>The columns of <c>calendar.tsv</c>.</summary>
    private static readonly string[] CalendarColumns = ["form", "canonical", "kind", "number"];

    /// <summary>The columns of <c>denominators.tsv</c>.</summary>
    private static readonly string[] DenominatorColumns = ["denominator", "singular", "plural"];

    /// <summary>The columns of <c>roman-contexts.tsv</c>.</summary>
    private static readonly string[] RomanColumns = ["name", "kind"];

    /// <summary>The columns of <c>mixed-case-names.tsv</c>, <c>latin-abbreviations.tsv</c> and <c>emoticons.tsv</c>.</summary>
    private static readonly string[] FormSpokenColumns = ["form", "spoken"];

    /// <summary>The columns of <c>clitics.tsv</c>.</summary>
    private static readonly string[] CliticColumns = ["word", "role"];

    /// <summary>The column of <c>elements.tsv</c>.</summary>
    private static readonly string[] ElementColumns = ["symbol"];

    /// <summary>The column of <c>word-parts.tsv</c>.</summary>
    private static readonly string[] WordPartColumns = ["word"];

    /// <summary>The acronyms with an exact-case match, by form.</summary>
    private readonly FrozenDictionary<string, AcronymInfo> _acronyms;

    /// <summary>The acronyms that match in every case, by form.</summary>
    private readonly FrozenDictionary<string, AcronymInfo> _acronymsAnyCase;

    /// <summary>The letter compounds by form.</summary>
    private readonly FrozenDictionary<string, LetterCompoundInfo> _compounds;

    /// <summary>The established letter-and-word compounds that keep their hyphen, matched in every case.</summary>
    private readonly FrozenSet<string> _hyphenCompounds;

    /// <summary>The abbreviation readings by form.</summary>
    private readonly FrozenDictionary<string, AbbreviationInfo[]> _abbreviations;

    /// <summary>The unit readings by symbol.</summary>
    private readonly FrozenDictionary<string, UnitInfo[]> _units;

    /// <summary>The currencies by sign and by code.</summary>
    private readonly FrozenDictionary<string, CurrencyInfo> _currencies;

    /// <summary>The spoken symbol by symbol and context.</summary>
    private readonly FrozenDictionary<(string Symbol, SymbolContext Context), string> _symbols;

    /// <summary>The place words by form.</summary>
    private readonly FrozenDictionary<string, PlaceInfo[]> _places;

    /// <summary>The extensions and code words by form.</summary>
    private readonly FrozenDictionary<string, CodeWordInfo> _codeWords;

    /// <summary>The cue words of each group, indexed by the group's value.</summary>
    private readonly FrozenDictionary<string, CuePosition>[] _cues;

    /// <summary>The cue words as listed, for the lists whose rule counts the case.</summary>
    private readonly FrozenSet<(CueGroup Group, string Word)> _cueForms;

    /// <summary>The spoken separator by character and dialect.</summary>
    private readonly FrozenDictionary<(char Separator, SeparatorDialect Dialect), string> _separators;

    /// <summary>The zones by form.</summary>
    private readonly FrozenDictionary<string, ZoneInfo> _zones;

    /// <summary>The month and weekday spellings by form.</summary>
    private readonly FrozenDictionary<string, CalendarInfo> _calendar;

    /// <summary>The full month names, January first.</summary>
    private readonly string[] _monthNames;

    /// <summary>The named denominators by value.</summary>
    private readonly FrozenDictionary<int, DenominatorInfo> _denominators;

    /// <summary>The Roman numeral contexts by name.</summary>
    private readonly FrozenDictionary<string, RomanContextInfo> _romanContexts;

    /// <summary>The idioms by form.</summary>
    private readonly FrozenDictionary<string, IdiomInfo> _idioms;

    /// <summary>The letter-digit names by form.</summary>
    private readonly FrozenDictionary<string, NameTokenInfo> _nameTokens;

    /// <summary>The mixed-case names by form.</summary>
    private readonly FrozenDictionary<string, string> _mixedCase;

    /// <summary>The Latin and reference abbreviations by form.</summary>
    private readonly FrozenDictionary<string, string> _latin;

    /// <summary>The emoticons by form; the spoken text is empty for a silent one.</summary>
    private readonly FrozenDictionary<string, string> _emoticons;

    /// <summary>The clitic context words of each role, indexed by the role's value.</summary>
    private readonly FrozenSet<string>[] _cliticWords;

    /// <summary>The chemical element symbols.</summary>
    private readonly FrozenSet<string> _elements;

    /// <summary>The known word parts of camel-case words.</summary>
    private readonly FrozenSet<string> _wordParts;

    /// <summary>
    ///     Initializes a new instance over a set of tables.
    /// </summary>
    /// <param name="tables">The table text by file name; every table must be present.</param>
    /// <exception cref="InvalidDataException">A table is missing, unknown or defective.</exception>
    private NormalizationData(IReadOnlyDictionary<string, string> tables)
    {
        // Reject a missing or unknown table first, so a typo in a table name is not silently ignored
        var missing = TableNames.FirstOrDefault(n => !tables.ContainsKey(n));
        if (missing is not null)
        {
            throw new InvalidDataException($"{missing}: the table is missing");
        }

        var unknown = tables.Keys.FirstOrDefault(n => !TableNames.Contains(n));
        if (unknown is not null)
        {
            throw new InvalidDataException($"{unknown}: there is no table of this name");
        }

        // Parse and validate every list, then index it
        Acronyms = ParseAcronyms(tables);
        _acronyms = Acronyms.ToFrozenDictionary(a => a.Form, StringComparer.Ordinal);
        _acronymsAnyCase = Acronyms.Where(a => a.AnyCase).ToFrozenDictionary(a => a.Form, StringComparer.OrdinalIgnoreCase);
        var compounds = ParseFormSpokenKind(tables, "letter-compounds.tsv", (row, spoken) =>
            new LetterCompoundInfo(row[0], spoken, row.Value<LetterCompoundKind>(2)), r => r.Form, StringComparer.Ordinal);
        _compounds = compounds.ToFrozenDictionary(c => c.Form, StringComparer.Ordinal);
        _hyphenCompounds = compounds.Where(c => c.Kind == LetterCompoundKind.Hyphen).Select(c => c.Form).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        Abbreviations = ParseAbbreviations(tables);
        _abbreviations = Group(Abbreviations, a => a.Form, StringComparer.Ordinal);
        Units = ParseUnits(tables);
        _units = Group(Units, u => u.Symbol, StringComparer.Ordinal);
        var currencies = ParseCurrencies(tables);
        _currencies = currencies.Where(c => c.Sign.Length > 0).Select(c => (Key: c.Sign, Info: c))
            .Concat(currencies.Where(c => c.Code.Length > 0).Select(c => (Key: c.Code, Info: c)))
            .ToFrozenDictionary(p => p.Key, p => p.Info, StringComparer.Ordinal);
        _symbols = ParseSymbols(tables).ToFrozenDictionary(s => (s.Symbol, s.Context), s => s.Spoken);
        _places = Group(
            ParseFormSpokenKind(tables, "places.tsv", (row, spoken) => new PlaceInfo(row[0], spoken, row.Value<PlaceKind>(2)), r => r.Form + "|" + r.Kind, StringComparer.Ordinal),
            p => p.Form,
            StringComparer.Ordinal);
        _codeWords = ParseCodeWords(tables).ToFrozenDictionary(c => c.Form, StringComparer.OrdinalIgnoreCase);
        Cues = ParseCues(tables);
        _cues = BuildCues(Cues);
        _cueForms = Cues.Select(c => (c.Group, c.Word)).ToFrozenSet();
        _separators = ParseSeparators(tables);
        _zones = ParseFormSpokenKind(tables, "zones.tsv", (row, spoken) => new ZoneInfo(row[0], spoken, row.Value<ZoneKind>(2)), r => r.Form, StringComparer.OrdinalIgnoreCase)
            .ToFrozenDictionary(z => z.Form, StringComparer.OrdinalIgnoreCase);
        var calendar = ParseCalendar(tables);
        _calendar = calendar.ToFrozenDictionary(c => c.Form, StringComparer.OrdinalIgnoreCase);
        _monthNames = CanonicalNames(calendar, CalendarKind.Month, 12);

        // Only the month names are kept; the call refuses a calendar table in which a weekday has no spelling
        _ = CanonicalNames(calendar, CalendarKind.Weekday, 7);
        _denominators = ParseDenominators(tables).ToFrozenDictionary(d => d.Denominator);
        _romanContexts = ParseRomanContexts(tables).ToFrozenDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);
        _idioms = ParseFormSpokenKind(tables, "idioms.tsv", (row, spoken) => new IdiomInfo(row[0], spoken, row.Value<IdiomKind>(2)), r => r.Form, StringComparer.Ordinal)
            .ToFrozenDictionary(i => i.Form, StringComparer.Ordinal);
        _nameTokens = ParseFormSpokenKind(tables, "name-tokens.tsv", (row, spoken) => new NameTokenInfo(row[0], spoken, row.Value<NameTokenKind>(2)), r => r.Form, StringComparer.Ordinal)
            .ToFrozenDictionary(n => n.Form, StringComparer.Ordinal);
        _mixedCase = ParseFormSpoken(tables, "mixed-case-names.tsv", false, StringComparer.Ordinal);
        _latin = ParseFormSpoken(tables, "latin-abbreviations.tsv", false, StringComparer.Ordinal);
        _emoticons = ParseFormSpoken(tables, "emoticons.tsv", true, StringComparer.Ordinal);
        _cliticWords = ParseClitics(tables);
        _elements = ParseSingleColumn(tables, "elements.tsv", ElementColumns, "symbol", IsElementSymbol, "a chemical element symbol (a capital and an optional lower-case letter)", StringComparer.Ordinal);
        _wordParts = ParseSingleColumn(tables, "word-parts.tsv", WordPartColumns, "word", IsWordPartText, "a lower-case word of two or more ASCII letters", StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Gets the data loaded from the embedded tables, loaded once on first use.
    /// </summary>
    /// <exception cref="InvalidDataException">An embedded table is defective (a defective build).</exception>
    internal static NormalizationData Default => LazyDefault.Value;

    /// <summary>
    ///     Gets the file names of the tables, one per list; the embedded resources are exactly these.
    /// </summary>
    internal static IReadOnlyList<string> TableNames { get; } =
    [
        "abbreviations.tsv", "acronyms.tsv", "calendar.tsv", "clitics.tsv", "code-words.tsv", "cues.tsv", "currencies.tsv",
        "denominators.tsv", "elements.tsv", "emoticons.tsv", "idioms.tsv", "latin-abbreviations.tsv",
        "letter-compounds.tsv", "mixed-case-names.tsv", "name-tokens.tsv", "places.tsv", "roman-contexts.tsv",
        "separators.tsv", "symbols.tsv", "units.tsv", "word-parts.tsv", "zones.tsv",
    ];

    /// <summary>Gets every acronym row, in file order.</summary>
    internal IReadOnlyList<AcronymInfo> Acronyms { get; }

    /// <summary>Gets every abbreviation reading, in file order.</summary>
    internal IReadOnlyList<AbbreviationInfo> Abbreviations { get; }

    /// <summary>Gets every unit reading, in file order.</summary>
    internal IReadOnlyList<UnitInfo> Units { get; }

    /// <summary>Gets every cue word, in file order.</summary>
    internal IReadOnlyList<CueInfo> Cues { get; }

    /// <summary>
    ///     Loads the data from the embedded tables.
    /// </summary>
    /// <returns>The data.</returns>
    /// <exception cref="InvalidDataException">An embedded table is missing or defective.</exception>
    internal static NormalizationData Load() => FromTables(ReadEmbeddedTables());

    /// <summary>
    ///     Builds the data from in-memory tables (the text of each file), for tests that change one row.
    /// </summary>
    /// <param name="tables">The text of every table by file name (see <see cref="TableNames"/>).</param>
    /// <returns>The data.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tables"/> is null.</exception>
    /// <exception cref="InvalidDataException">A table is missing, unknown or defective.</exception>
    internal static NormalizationData FromTables(IReadOnlyDictionary<string, string> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        return new NormalizationData(tables);
    }

    /// <summary>
    ///     Reads the text of every embedded table.
    /// </summary>
    /// <returns>The text by file name; a copy the caller may change.</returns>
    /// <exception cref="InvalidDataException">A table is missing from the assembly or is not valid UTF-8.</exception>
    internal static Dictionary<string, string> ReadEmbeddedTables()
    {
        var assembly = typeof(NormalizationData).Assembly;
        var tables = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in TableNames)
        {
            using var stream = assembly.GetManifestResourceStream(ResourcePrefix + name)
                ?? throw new InvalidDataException($"The embedded resource '{ResourcePrefix}{name}' is missing.");

            // Strict UTF-8 with no byte order mark detection, so a BOM reaches the reader and is reported
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
            try
            {
                tables[name] = reader.ReadToEnd();
            }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException($"{name}: the file is not valid UTF-8", ex);
            }
        }

        return tables;
    }

    /// <summary>Finds an acronym: an exact-case row first, then a row that matches in every case.</summary>
    /// <param name="form">The token as written.</param>
    /// <param name="info">The row.</param>
    /// <returns><see langword="true"/> when the form is listed.</returns>
    internal bool TryGetAcronym(string form, [MaybeNullWhen(false)] out AcronymInfo info) =>
        _acronyms.TryGetValue(form, out info) || _acronymsAnyCase.TryGetValue(form, out info);

    /// <summary>Finds a letter compound or text-speak word (case-sensitive).</summary>
    /// <param name="form">The token as written.</param>
    /// <param name="info">The row.</param>
    /// <returns><see langword="true"/> when the form is listed.</returns>
    internal bool TryGetLetterCompound(string form, [MaybeNullWhen(false)] out LetterCompoundInfo info) =>
        _compounds.TryGetValue(form, out info);

    /// <summary>Tells whether a token is a switch-state word of the compound list (<c>ON</c>, <c>OFF</c>, <c>OPEN</c>), written in capitals as listed; the lower-case and capitalized words are no state words here.</summary>
    /// <param name="form">The token as written.</param>
    /// <returns><see langword="true"/> when the form is a row of kind <c>state</c>.</returns>
    internal bool IsStateWord(string form) =>
        _compounds.TryGetValue(form, out var info) && info.Kind == LetterCompoundKind.State;

    /// <summary>Tells whether a hyphenated token is an established compound of a letter and a word that keeps its hyphen (<c>T-shirt</c>, <c>X-rays</c>); the case and a plural or possessive ending do not matter.</summary>
    /// <param name="form">The token as written.</param>
    /// <returns><see langword="true"/> when the form, or the form without a final <c>s</c> or <c>'s</c>, is a row of kind <c>hyphen</c>.</returns>
    internal bool IsHyphenCompound(string form)
    {
        var lookup = _hyphenCompounds.GetAlternateLookup<ReadOnlySpan<char>>();
        var span = form.AsSpan();
        if (lookup.Contains(span))
        {
            return true;
        }

        var stem = span;
        if (span.EndsWith("'s", StringComparison.OrdinalIgnoreCase) || span.EndsWith("\u2019s", StringComparison.OrdinalIgnoreCase))
        {
            stem = span[..^2];
        }
        else if (span.EndsWith("s", StringComparison.OrdinalIgnoreCase))
        {
            stem = span[..^1];
        }

        return stem.Length < span.Length && lookup.Contains(stem);
    }

    /// <summary>Gets the readings of an abbreviation (case-sensitive, a trailing period is part of the form).</summary>
    /// <param name="form">The token as written.</param>
    /// <returns>The readings, empty when the form is not listed; exactly one has <see cref="AbbreviationInfo.IsDefault"/>.</returns>
    internal IReadOnlyList<AbbreviationInfo> GetAbbreviations(string form) =>
        _abbreviations.TryGetValue(form, out var readings) ? readings : Array.Empty<AbbreviationInfo>();

    /// <summary>Gets the readings of a unit symbol (case-sensitive).</summary>
    /// <param name="symbol">The symbol as written.</param>
    /// <returns>The readings, empty when the symbol is not listed; a reading with a letter cue applies only where its cue group matches.</returns>
    internal IReadOnlyList<UnitInfo> GetUnits(string symbol) =>
        _units.TryGetValue(symbol, out var readings) ? readings : Array.Empty<UnitInfo>();

    /// <summary>Finds the reading of a unit symbol that needs no cue (case-sensitive).</summary>
    /// <param name="symbol">The symbol as written.</param>
    /// <param name="unit">The reading.</param>
    /// <returns><see langword="true"/> when the symbol has a reading with no letter cue.</returns>
    internal bool TryGetUnit(string symbol, [MaybeNullWhen(false)] out UnitInfo unit)
    {
        unit = GetUnits(symbol).FirstOrDefault(u => u.LetterCue is null);
        return unit is not null;
    }

    /// <summary>Finds a currency by its sign or its code (case-sensitive).</summary>
    /// <param name="signOrCode">The sign (<c>$</c>) or code (<c>USD</c>) as written.</param>
    /// <param name="currency">The currency.</param>
    /// <returns><see langword="true"/> when the sign or code is listed.</returns>
    internal bool TryGetCurrency(string signOrCode, [MaybeNullWhen(false)] out CurrencyInfo currency) =>
        _currencies.TryGetValue(signOrCode, out currency);

    /// <summary>Finds the spoken form of a symbol in a context; the <see cref="SymbolContext.Any"/> row is the fallback.</summary>
    /// <param name="symbol">The symbol as written.</param>
    /// <param name="context">The context.</param>
    /// <param name="spoken">What is said.</param>
    /// <returns><see langword="true"/> when the symbol has a row for the context or for every context.</returns>
    internal bool TryGetSymbol(string symbol, SymbolContext context, [MaybeNullWhen(false)] out string spoken) =>
        _symbols.TryGetValue((symbol, context), out spoken) || _symbols.TryGetValue((symbol, SymbolContext.Any), out spoken);

    /// <summary>Gets the place words of a form (case-sensitive); a form may be both a state code and something else.</summary>
    /// <param name="form">The token as written.</param>
    /// <returns>The rows, empty when the form is not listed.</returns>
    internal IReadOnlyList<PlaceInfo> GetPlaces(string form) =>
        _places.TryGetValue(form, out var places) ? places : Array.Empty<PlaceInfo>();

    /// <summary>Finds a file extension or code word, in every case; an extension is written without its dot.</summary>
    /// <param name="form">The word as written.</param>
    /// <param name="word">The row.</param>
    /// <returns><see langword="true"/> when the word is listed.</returns>
    internal bool TryGetCodeWord(string form, [MaybeNullWhen(false)] out CodeWordInfo word) =>
        _codeWords.TryGetValue(form, out word);

    /// <summary>Tells whether a word is a cue word of a group, in every case.</summary>
    /// <param name="group">The group.</param>
    /// <param name="word">The word, a single token.</param>
    /// <param name="position">Where the word stands; a row listed as <see cref="CuePosition.Either"/> matches both, and <see cref="CuePosition.Either"/> here matches any row.</param>
    /// <returns><see langword="true"/> when the group lists the word at that position.</returns>
    internal bool IsCue(CueGroup group, string word, CuePosition position = CuePosition.Before) =>
        _cues[(int)group].TryGetValue(word, out var listed)
        && (listed == CuePosition.Either || position == CuePosition.Either || listed == position);

    /// <summary>Tells whether a word is listed for a group exactly as written, for a rule that counts the case (<c>Jr</c> is a name suffix, <c>jr</c> is not).</summary>
    /// <param name="group">The group.</param>
    /// <param name="word">The word, a single token.</param>
    /// <returns><see langword="true"/> when the group lists the word at any position, in this case.</returns>
    internal bool IsExact(CueGroup group, string word) => _cueForms.Contains((group, word));

    /// <summary>Finds the spoken name of a separator character; a row of the dialect wins over the <see cref="SeparatorDialect.Any"/> row.</summary>
    /// <param name="separator">The character.</param>
    /// <param name="dialect">The dialect.</param>
    /// <param name="spoken">What is said.</param>
    /// <returns><see langword="true"/> when the character has a spoken name.</returns>
    internal bool TryGetSeparator(char separator, SeparatorDialect dialect, [MaybeNullWhen(false)] out string spoken) =>
        _separators.TryGetValue((separator, dialect), out spoken) || _separators.TryGetValue((separator, SeparatorDialect.Any), out spoken);

    /// <summary>Finds a time zone, meridiem or special time word of one kind, in every case.</summary>
    /// <param name="form">The form as written.</param>
    /// <param name="kind">The kind the row must have (a form listed with another kind is not found).</param>
    /// <param name="zone">The row.</param>
    /// <returns><see langword="true"/> when the form is listed with that kind.</returns>
    internal bool TryGetZone(string form, ZoneKind kind, [MaybeNullWhen(false)] out ZoneInfo zone) => _zones.TryGetValue(form, out zone) && zone.Kind == kind;

    /// <summary>Finds a spelling of a month or weekday, in every case (<c>Sept.</c>, <c>tues</c>).</summary>
    /// <param name="form">The spelling as written, with its period.</param>
    /// <param name="entry">The row.</param>
    /// <returns><see langword="true"/> when the spelling is listed.</returns>
    internal bool TryGetCalendar(string form, [MaybeNullWhen(false)] out CalendarInfo entry) => _calendar.TryGetValue(form, out entry);

    /// <summary>Gets the full name of a month.</summary>
    /// <param name="month">The month, 1 for January to 12.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="month"/> is not 1 to 12.</exception>
    internal string GetMonthName(int month) =>
        month is >= 1 and <= 12 ? _monthNames[month - 1] : throw new ArgumentOutOfRangeException(nameof(month), month, "The month must be 1 to 12.");

    /// <summary>Finds a named fraction denominator.</summary>
    /// <param name="denominator">The denominator.</param>
    /// <param name="info">The row.</param>
    /// <returns><see langword="true"/> when the denominator has a name.</returns>
    internal bool TryGetDenominator(int denominator, [MaybeNullWhen(false)] out DenominatorInfo info) =>
        _denominators.TryGetValue(denominator, out info);

    /// <summary>Finds a word or name that decides how a following Roman numeral is read, in every case.</summary>
    /// <param name="name">The word or name (several words separated by single spaces).</param>
    /// <param name="context">The row.</param>
    /// <returns><see langword="true"/> when the name is listed.</returns>
    internal bool TryGetRomanContext(string name, [MaybeNullWhen(false)] out RomanContextInfo context) =>
        _romanContexts.TryGetValue(name, out context);

    /// <summary>Finds a fixed idiom (case-sensitive).</summary>
    /// <param name="form">The form as written.</param>
    /// <param name="idiom">The row.</param>
    /// <returns><see langword="true"/> when the form is listed.</returns>
    internal bool TryGetIdiom(string form, [MaybeNullWhen(false)] out IdiomInfo idiom) => _idioms.TryGetValue(form, out idiom);

    /// <summary>Finds a letter-digit name, K name, product or pre-release tag (case-sensitive).</summary>
    /// <param name="form">The form as written.</param>
    /// <param name="token">The row.</param>
    /// <returns><see langword="true"/> when the form is listed.</returns>
    internal bool TryGetNameToken(string form, [MaybeNullWhen(false)] out NameTokenInfo token) => _nameTokens.TryGetValue(form, out token);

    /// <summary>Finds an established mixed-case name (case-sensitive).</summary>
    /// <param name="form">The name as written.</param>
    /// <param name="spoken">What is said.</param>
    /// <returns><see langword="true"/> when the name is listed.</returns>
    internal bool TryGetMixedCase(string form, [MaybeNullWhen(false)] out string spoken) => _mixedCase.TryGetValue(form, out spoken);

    /// <summary>Finds a Latin or reference abbreviation (case-sensitive; a capitalized form is its own row).</summary>
    /// <param name="form">The abbreviation as written.</param>
    /// <param name="spoken">What is said.</param>
    /// <returns><see langword="true"/> when the abbreviation is listed.</returns>
    internal bool TryGetLatinAbbreviation(string form, [MaybeNullWhen(false)] out string spoken) => _latin.TryGetValue(form, out spoken);

    /// <summary>Finds a text emoticon (case-sensitive).</summary>
    /// <param name="form">The emoticon as written.</param>
    /// <param name="spoken">What is said; empty for an emoticon that is dropped.</param>
    /// <returns><see langword="true"/> when the emoticon is listed.</returns>
    internal bool TryGetEmoticon(string form, [MaybeNullWhen(false)] out string spoken) => _emoticons.TryGetValue(form, out spoken);

    /// <summary>Tells whether a word is a clitic context word of a role, in every case.</summary>
    /// <param name="role">The role.</param>
    /// <param name="word">The word.</param>
    /// <returns><see langword="true"/> when the role lists the word.</returns>
    internal bool IsCliticWord(CliticRole role, string word) => _cliticWords[(int)role].Contains(word);

    /// <summary>Tells whether a token is a chemical element symbol (case-sensitive).</summary>
    /// <param name="symbol">The token.</param>
    /// <returns><see langword="true"/> for <c>H</c>, <c>He</c>, <c>Na</c> and the other symbols.</returns>
    internal bool IsElement(string symbol) => _elements.Contains(symbol);

    /// <summary>Tells whether a piece of a camel-case word is a known word, in every case.</summary>
    /// <param name="piece">The piece.</param>
    /// <returns><see langword="true"/> for <c>get</c>, <c>Set</c> and the other listed words.</returns>
    internal bool IsWordPart(string piece) => _wordParts.Contains(piece);

    /// <summary>Groups rows by a key into arrays, for the lists in which a key has several rows.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="rows">The rows.</param>
    /// <param name="key">The key of a row.</param>
    /// <param name="comparer">The key comparer.</param>
    /// <returns>The rows of each key, in file order.</returns>
    private static FrozenDictionary<string, T[]> Group<T>(IEnumerable<T> rows, Func<T, string> key, StringComparer comparer) =>
        rows.GroupBy(key, comparer).ToFrozenDictionary(g => g.Key, g => g.ToArray(), comparer);

    /// <summary>Reads one table of the set.</summary>
    /// <param name="tables">The tables by file name.</param>
    /// <param name="file">The file name.</param>
    /// <param name="columns">The expected columns.</param>
    /// <param name="optional">The columns whose cell may be empty.</param>
    /// <returns>The rows.</returns>
    private static IReadOnlyList<DataRow> Read(IReadOnlyDictionary<string, string> tables, string file, string[] columns, params string[] optional) =>
        DataTable.Read(tables[file], file, columns, optional);

    /// <summary>Parses <c>acronyms.tsv</c>.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The rows.</returns>
    private static List<AcronymInfo> ParseAcronyms(IReadOnlyDictionary<string, string> tables)
    {
        var result = new List<AcronymInfo>();
        var exact = new Dictionary<string, AcronymInfo>(StringComparer.Ordinal);
        var anyCase = new Dictionary<string, AcronymInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Read(tables, "acronyms.tsv", AcronymColumns))
        {
            // A letters row is a letter sequence; any other row is spoken as words
            var mode = row.Value<AcronymMode>(2);
            var spoken = mode == AcronymMode.Letters ? row.Letters(1) : row.Words(1);
            if (mode == AcronymMode.Word && !string.Equals(spoken, row[0], StringComparison.OrdinalIgnoreCase))
            {
                throw row.Error($"a word acronym is spoken as the word it is written as (only the case may differ), not '{spoken}'; use mode 'form' for a respelling");
            }

            var info = new AcronymInfo(row[0], spoken, mode, row.YesNo(3), row.Value<CaseMatch>(4) == CaseMatch.Any);
            DataTable.AddUnique(exact, row, info.Form, info);
            if (info.AnyCase)
            {
                DataTable.AddUnique(anyCase, row, info.Form, info);
            }

            result.Add(info);
        }

        return result;
    }

    /// <summary>Parses <c>abbreviations.tsv</c> and checks that every form has exactly one default reading.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The rows.</returns>
    private static List<AbbreviationInfo> ParseAbbreviations(IReadOnlyDictionary<string, string> tables)
    {
        var result = new List<AbbreviationInfo>();
        var readings = new Dictionary<string, AbbreviationInfo>(StringComparer.Ordinal);
        var defaults = new Dictionary<string, (DataRow First, int Count)>(StringComparer.Ordinal);
        foreach (var row in Read(tables, "abbreviations.tsv", AbbreviationColumns, "note"))
        {
            var info = new AbbreviationInfo(row[0], row.Words(1), row.Value<AbbreviationRole>(2), row.YesNo(3), ParseGuards(row), row[5]);
            DataTable.AddUnique(readings, row, $"{info.Form}\t{info.Spoken}\t{row[2]}", info);
            var (first, count) = defaults.TryGetValue(info.Form, out var seen) ? seen : (row, 0);
            defaults[info.Form] = (first, count + (info.IsDefault ? 1 : 0));
            result.Add(info);
        }

        // Exactly one reading of each form is the default
        var wrong = defaults.FirstOrDefault(d => d.Value.Count != 1);
        if (wrong.Key is not null)
        {
            throw wrong.Value.First.Error($"the form '{wrong.Key}' has {wrong.Value.Count} default readings (exactly one is required)");
        }

        return result;
    }

    /// <summary>Parses the guard column of an abbreviation row: <c>-</c> or conditions joined with <c>+</c>.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The conditions.</returns>
    private static AbbreviationGuards ParseGuards(DataRow row)
    {
        var guards = AbbreviationGuards.None;
        if (row[4] == "-")
        {
            return guards;
        }

        // Each condition is the kebab-case name of a flag
        foreach (var name in row[4].Split('+'))
        {
            var flag = Enum.GetValues<AbbreviationGuards>()
                .FirstOrDefault(g => g != AbbreviationGuards.None && DataRow.ToKebabCase(g.ToString()) == name);
            if (flag == AbbreviationGuards.None)
            {
                throw row.Error($"unknown guard '{name}' in column 'guard' (use '-' or conditions joined with '+')");
            }

            guards |= flag;
        }

        return guards;
    }

    /// <summary>Parses <c>units.tsv</c>.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The rows.</returns>
    private static List<UnitInfo> ParseUnits(IReadOnlyDictionary<string, string> tables)
    {
        var result = new List<UnitInfo>();
        var keys = new Dictionary<string, UnitInfo>(StringComparer.Ordinal);
        foreach (var row in Read(tables, "units.tsv", UnitColumns))
        {
            RequireSingleToken(row, 0);
            CueGroup? cue = row[4] == "-" ? null : row.Value<CueGroup>(4);
            var info = new UnitInfo(row[0], row.Words(1), row.Words(2), row.Value<UnitFamily>(3), cue);
            DataTable.AddUnique(keys, row, info.Symbol + "\t" + row[4], info);
            result.Add(info);
        }

        return result;
    }

    /// <summary>Parses <c>currencies.tsv</c>.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The rows.</returns>
    private static List<CurrencyInfo> ParseCurrencies(IReadOnlyDictionary<string, string> tables)
    {
        var result = new List<CurrencyInfo>();
        var keys = new Dictionary<string, CurrencyInfo>(StringComparer.Ordinal);
        foreach (var row in Read(tables, "currencies.tsv", CurrencyColumns, "sign", "code", "minor-singular", "minor-plural"))
        {
            var form = row.Value<CurrencyForm>(6);
            var info = new CurrencyInfo(row[0], row[1], row.Words(2), row.Words(3), row.Words(4, true), row.Words(5, true), form);

            // A row needs a way to be found, and a minor unit unless the currency has none
            if (info.Sign.Length == 0 && info.Code.Length == 0)
            {
                throw row.Error("a currency needs a sign or a code");
            }

            if (info.Code.Length > 0 && !(info.Code.Length == 3 && info.Code.All(char.IsAsciiLetterUpper)))
            {
                throw row.Error($"the code must be three capital ASCII letters but is '{info.Code}'");
            }

            if (form is CurrencyForm.AndCents or CurrencyForm.Short && (info.MinorSingular.Length == 0 || info.MinorPlural.Length == 0))
            {
                throw row.Error($"the form '{row[6]}' needs a minor unit (use form 'none' or 'old' for a currency without one)");
            }

            if (info.Sign.Length > 0)
            {
                DataTable.AddUnique(keys, row, info.Sign, info);
            }

            if (info.Code.Length > 0)
            {
                DataTable.AddUnique(keys, row, info.Code, info);
            }

            result.Add(info);
        }

        return result;
    }

    /// <summary>Parses <c>symbols.tsv</c>.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The rows.</returns>
    private static List<SymbolInfo> ParseSymbols(IReadOnlyDictionary<string, string> tables)
    {
        var result = new List<SymbolInfo>();
        var keys = new Dictionary<string, SymbolInfo>(StringComparer.Ordinal);
        foreach (var row in Read(tables, "symbols.tsv", SymbolColumns))
        {
            RequireSingleToken(row, 0);
            var info = new SymbolInfo(row[0], row.Value<SymbolContext>(1), row.Words(2));
            DataTable.AddUnique(keys, row, info.Symbol + "\t" + info.Context, info);
            result.Add(info);
        }

        return result;
    }

    /// <summary>Parses <c>code-words.tsv</c>: an extension that is spelled has a letter-sequence spoken form.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The rows.</returns>
    private static List<CodeWordInfo> ParseCodeWords(IReadOnlyDictionary<string, string> tables)
    {
        var result = new List<CodeWordInfo>();
        var keys = new Dictionary<string, CodeWordInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Read(tables, "code-words.tsv", FormSpokenKindColumns))
        {
            RequireSingleToken(row, 0);
            var kind = row.Value<CodeWordKind>(2);
            var info = new CodeWordInfo(row[0], kind == CodeWordKind.ExtLetters ? row.Letters(1) : row.Words(1), kind);
            DataTable.AddUnique(keys, row, info.Form, info);
            result.Add(info);
        }

        return result;
    }

    /// <summary>Parses <c>cues.tsv</c>.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The rows.</returns>
    private static List<CueInfo> ParseCues(IReadOnlyDictionary<string, string> tables)
    {
        var result = new List<CueInfo>();
        var keys = new Dictionary<string, CueInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Read(tables, "cues.tsv", CueColumns))
        {
            // A cue is one token; a multi-word cue is its distinguishing word
            RequireSingleToken(row, 1);
            var info = new CueInfo(row.Value<CueGroup>(0), row[1], row.Value<CuePosition>(2));
            DataTable.AddUnique(keys, row, row[0] + "\t" + info.Word, info);
            result.Add(info);
        }

        return result;
    }

    /// <summary>Indexes the cue words by group.</summary>
    /// <param name="cues">The cue rows.</param>
    /// <returns>One dictionary per group, at the index of the group's value.</returns>
    private static FrozenDictionary<string, CuePosition>[] BuildCues(IReadOnlyList<CueInfo> cues)
    {
        var groups = Enum.GetValues<CueGroup>();
        var result = new FrozenDictionary<string, CuePosition>[groups.Length];
        foreach (var group in groups)
        {
            result[(int)group] = cues.Where(c => c.Group == group).ToFrozenDictionary(c => c.Word, c => c.Position, StringComparer.OrdinalIgnoreCase);
        }

        return result;
    }

    /// <summary>Parses <c>separators.tsv</c>.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The spoken name by character and dialect.</returns>
    private static FrozenDictionary<(char Separator, SeparatorDialect Dialect), string> ParseSeparators(IReadOnlyDictionary<string, string> tables)
    {
        var result = new Dictionary<(char, SeparatorDialect), string>();
        foreach (var row in Read(tables, "separators.tsv", SeparatorColumns))
        {
            if (row[0].Length != 1)
            {
                throw row.Error($"column 'char' must be one character but is '{row[0]}'");
            }

            var dialect = row.Value<SeparatorDialect>(2);
            if (!result.TryAdd((row[0][0], dialect), row.Words(1)))
            {
                throw row.Error($"duplicate key '{row[0]}' for the dialect '{row[2]}'");
            }
        }

        return result.ToFrozenDictionary();
    }

    /// <summary>Parses <c>calendar.tsv</c>.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The rows.</returns>
    private static List<CalendarInfo> ParseCalendar(IReadOnlyDictionary<string, string> tables)
    {
        var result = new List<CalendarInfo>();
        var keys = new Dictionary<string, CalendarInfo>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<(CalendarKind, int), string>();
        foreach (var row in Read(tables, "calendar.tsv", CalendarColumns))
        {
            var kind = row.Value<CalendarKind>(2);
            var max = kind == CalendarKind.Month ? 12 : 7;
            if (!int.TryParse(row[3], NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1 || number > max)
            {
                throw row.Error($"column 'number' must be 1 to {max} for a {row[2]} but is '{row[3]}'");
            }

            // Every spelling of one month or weekday names it the same way
            var info = new CalendarInfo(row[0], row.Words(1), kind, number);
            if (names.TryGetValue((kind, number), out var canonical) && canonical != info.Canonical)
            {
                throw row.Error($"the {row[2]} {number} is named '{canonical}' elsewhere but '{info.Canonical}' here");
            }

            names[(kind, number)] = info.Canonical;
            DataTable.AddUnique(keys, row, info.Form, info);
            result.Add(info);
        }

        return result;
    }

    /// <summary>Collects the full names of the months or weekdays from the calendar rows.</summary>
    /// <param name="calendar">The rows.</param>
    /// <param name="kind">Months or weekdays.</param>
    /// <param name="count">The number of names required.</param>
    /// <returns>The names, number 1 first.</returns>
    /// <exception cref="InvalidDataException">A number has no spelling.</exception>
    private static string[] CanonicalNames(IEnumerable<CalendarInfo> calendar, CalendarKind kind, int count)
    {
        var names = new string[count];
        foreach (var entry in calendar.Where(c => c.Kind == kind))
        {
            names[entry.Number - 1] = entry.Canonical;
        }

        var missing = Array.FindIndex(names, n => n is null);
        return missing < 0 ? names : throw new InvalidDataException($"calendar.tsv: the {DataRow.ToKebabCase(kind.ToString())} {missing + 1} has no spelling");
    }

    /// <summary>Parses <c>denominators.tsv</c>.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The rows.</returns>
    private static List<DenominatorInfo> ParseDenominators(IReadOnlyDictionary<string, string> tables)
    {
        var result = new List<DenominatorInfo>();
        var keys = new Dictionary<string, DenominatorInfo>(StringComparer.Ordinal);
        foreach (var row in Read(tables, "denominators.tsv", DenominatorColumns))
        {
            if (!int.TryParse(row[0], NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 2)
            {
                throw row.Error($"column 'denominator' must be a whole number of 2 or more but is '{row[0]}'");
            }

            var info = new DenominatorInfo(value, row.Words(1), row.Words(2));
            DataTable.AddUnique(keys, row, value.ToString(CultureInfo.InvariantCulture), info);
            result.Add(info);
        }

        return result;
    }

    /// <summary>Parses <c>roman-contexts.tsv</c>.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The rows.</returns>
    private static List<RomanContextInfo> ParseRomanContexts(IReadOnlyDictionary<string, string> tables)
    {
        var result = new List<RomanContextInfo>();
        var keys = new Dictionary<string, RomanContextInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Read(tables, "roman-contexts.tsv", RomanColumns))
        {
            // A name is words (it may be several); it has no digits or punctuation
            var info = new RomanContextInfo(row.Words(0), row.Value<RomanContextKind>(1));
            DataTable.AddUnique(keys, row, info.Name, info);
            result.Add(info);
        }

        return result;
    }

    /// <summary>
    ///     Parses a table of <c>form, spoken, kind</c> rows into typed rows; the spoken text must follow the spoken-text grammar.
    /// </summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="tables">The tables.</param>
    /// <param name="file">The file name.</param>
    /// <param name="create">Creates the typed row from the data row and its validated spoken text.</param>
    /// <param name="key">The unique key of a typed row.</param>
    /// <param name="comparer">The comparer of the keys (the duplicate test uses it).</param>
    /// <returns>The rows.</returns>
    private static List<T> ParseFormSpokenKind<T>(
        IReadOnlyDictionary<string, string> tables,
        string file,
        Func<DataRow, string, T> create,
        Func<T, string> key,
        StringComparer comparer)
    {
        var result = new List<T>();
        var keys = new Dictionary<string, T>(comparer);
        foreach (var row in Read(tables, file, FormSpokenKindColumns))
        {
            var info = create(row, row.Words(1));
            DataTable.AddUnique(keys, row, key(info), info);
            result.Add(info);
        }

        return result;
    }

    /// <summary>Parses a table of <c>form, spoken</c> rows.</summary>
    /// <param name="tables">The tables.</param>
    /// <param name="file">The file name.</param>
    /// <param name="allowSilent">Whether the spoken text may be empty.</param>
    /// <param name="comparer">The comparer of the forms.</param>
    /// <returns>The spoken text by form.</returns>
    private static FrozenDictionary<string, string> ParseFormSpoken(IReadOnlyDictionary<string, string> tables, string file, bool allowSilent, StringComparer comparer)
    {
        var result = new Dictionary<string, string>(comparer);
        string[] optional = allowSilent ? ["spoken"] : [];
        foreach (var row in Read(tables, file, FormSpokenColumns, optional))
        {
            DataTable.AddUnique(result, row, row[0], row.Words(1, allowSilent));
        }

        return result.ToFrozenDictionary(comparer);
    }

    /// <summary>Parses <c>clitics.tsv</c>.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>One word set per role, at the index of the role's value.</returns>
    private static FrozenSet<string>[] ParseClitics(IReadOnlyDictionary<string, string> tables)
    {
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var words = Enum.GetValues<CliticRole>().Select(_ => new List<string>()).ToArray();
        foreach (var row in Read(tables, "clitics.tsv", CliticColumns))
        {
            RequireSingleToken(row, 0);
            DataTable.AddUnique(keys, row, row[1] + "\t" + row[0], row[0]);
            words[(int)row.Value<CliticRole>(1)].Add(row[0]);
        }

        return words.Select(w => w.ToFrozenSet(StringComparer.OrdinalIgnoreCase)).ToArray();
    }

    /// <summary>Parses a one-column table into a set.</summary>
    /// <param name="tables">The tables.</param>
    /// <param name="file">The file name.</param>
    /// <param name="columns">The expected columns.</param>
    /// <param name="column">The column name, for the message.</param>
    /// <param name="isValid">Tests a cell.</param>
    /// <param name="expected">What a valid cell is, for the message.</param>
    /// <param name="comparer">The comparer of the values.</param>
    /// <returns>The set.</returns>
    private static FrozenSet<string> ParseSingleColumn(
        IReadOnlyDictionary<string, string> tables,
        string file,
        string[] columns,
        string column,
        Func<string, bool> isValid,
        string expected,
        StringComparer comparer)
    {
        var result = new Dictionary<string, string>(comparer);
        foreach (var row in Read(tables, file, columns))
        {
            if (!isValid(row[0]))
            {
                throw row.Error($"column '{column}' must be {expected} but is '{row[0]}'");
            }

            DataTable.AddUnique(result, row, row[0], row[0]);
        }

        return result.Keys.ToFrozenSet(comparer);
    }

    /// <summary>Refuses a cell that holds white space inside, for lists whose entries are single tokens.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column index.</param>
    private static void RequireSingleToken(DataRow row, int column)
    {
        if (row[column].Any(char.IsWhiteSpace))
        {
            throw row.Error($"'{row[column]}' must be a single token (no white space)");
        }
    }

    /// <summary>Tells whether a text is a chemical element symbol: a capital letter and an optional lower-case letter.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for <c>H</c> and <c>He</c>.</returns>
    private static bool IsElementSymbol(string text) =>
        text.Length is 1 or 2 && char.IsAsciiLetterUpper(text[0]) && (text.Length == 1 || char.IsAsciiLetterLower(text[1]));

    /// <summary>Tells whether a text is a lower-case ASCII word of at least two letters.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for <c>get</c>.</returns>
    private static bool IsWordPartText(string text) => text.Length >= 2 && text.All(char.IsAsciiLetterLower);
}
