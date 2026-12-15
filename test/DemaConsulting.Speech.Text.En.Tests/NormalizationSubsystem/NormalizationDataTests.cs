using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="NormalizationData"/> and the strict table reader behind it: every embedded table loads clean
///     and has a loader, every validation rule rejects a defective table with a <c>file:line: reason</c> message, a data edit
///     (a new acronym, abbreviation, unit or cue word) is found with no code change, and the lookups of the typed lists work.
/// </summary>
public sealed class NormalizationDataTests
{
    /// <summary>The header line of <c>acronyms.tsv</c>.</summary>
    private const string AcronymHeader = "form\tspoken\tmode\tambiguous\tcase";

    /// <summary>The header line of <c>abbreviations.tsv</c>.</summary>
    private const string AbbreviationHeader = "form\tspoken\tclass\tdefault\tguard\tnote";

    /// <summary>The header line of <c>cues.tsv</c>.</summary>
    private const string CueHeader = "group\tword\tposition";

    /// <summary>The header line of <c>currencies.tsv</c>.</summary>
    private const string CurrencyHeader = "sign\tcode\tmajor-singular\tmajor-plural\tminor-singular\tminor-plural\tform";

    /// <summary>The header line of <c>calendar.tsv</c>.</summary>
    private const string CalendarHeader = "form\tcanonical\tkind\tnumber";

    /// <summary>
    ///     Supplies the file name of every table, for the theories that run once per table.
    /// </summary>
    /// <returns>The theory data.</returns>
    public static TheoryData<string> TableFiles()
    {
        var files = new TheoryData<string>();
        foreach (var name in NormalizationData.TableNames)
        {
            files.Add(name);
        }

        return files;
    }

    /// <summary>
    ///     Replaces one table of the embedded data and tries to load the result.
    /// </summary>
    /// <param name="file">The table file name.</param>
    /// <param name="text">The new text of the table.</param>
    /// <returns>The exception the load throws.</returns>
    private static InvalidDataException LoadFails(string file, string text)
    {
        var tables = NormalizationData.ReadEmbeddedTables();
        tables[file] = text;
        return Assert.Throws<InvalidDataException>(() => NormalizationData.FromTables(tables));
    }

    /// <summary>
    ///     Appends rows to one table of the embedded data and loads the result.
    /// </summary>
    /// <param name="file">The table file name.</param>
    /// <param name="rows">The rows to append, each ending in a line feed.</param>
    /// <returns>The data with the extra rows.</returns>
    private static NormalizationData LoadWithExtraRows(string file, string rows)
    {
        var tables = NormalizationData.ReadEmbeddedTables();
        tables[file] += rows;
        return NormalizationData.FromTables(tables);
    }

    /// <summary>
    ///     Proves the embedded tables are exactly the tables that have a loader: a new table file without a loader, or a loader
    ///     without its file, fails this test.
    /// </summary>
    [Fact]
    public void NormalizationData_TableNames_MatchEmbeddedResources()
    {
        // Arrange: the manifest names of the normalization folder, without their common prefix
        const string prefix = "DemaConsulting.Speech.Text.En.Resources.normalization.";
        var embedded = typeof(NormalizationData).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal))
            .Select(n => n[prefix.Length..])
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        // Act
        var loaders = NormalizationData.TableNames.OrderBy(n => n, StringComparer.Ordinal).ToArray();

        // Assert
        Assert.Equal(loaders, embedded);
        Assert.Equal(22, loaders.Length);
    }

    /// <summary>Proves every embedded table follows the file rules: UTF-8 without a BOM, LF, a final line feed, no trailing white space.</summary>
    /// <param name="file">The table file name.</param>
    [Theory]
    [MemberData(nameof(TableFiles))]
    public void NormalizationData_ReadEmbeddedTables_EachTable_FollowsTheFileRules(string file)
    {
        // Arrange
        var tables = NormalizationData.ReadEmbeddedTables();

        // Act
        var text = tables[file];

        // Assert
        Assert.NotEmpty(text);
        Assert.DoesNotContain("\r", text);
        Assert.False(text.StartsWith('\uFEFF'), "the table starts with a byte order mark");
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain(text.Split('\n'), line => line.EndsWith(' ') || line.EndsWith('\t'));
    }

    /// <summary>Proves the embedded tables load clean and every list has rows.</summary>
    [Fact]
    public void NormalizationData_Load_EmbeddedTables_LoadsCleanWithRowsInEveryList()
    {
        // Act
        var data = NormalizationData.Load();

        // Assert
        Assert.Multiple(
            () => Assert.NotEmpty(data.Acronyms),
            () => Assert.NotEmpty(data.Abbreviations),
            () => Assert.NotEmpty(data.Units),
            () => Assert.NotEmpty(data.Cues),
            () => Assert.True(data.TryGetCurrency("$", out _)),
            () => Assert.True(data.TryGetSymbol("&", SymbolContext.Any, out _)),
            () => Assert.NotEmpty(data.GetPlaces("OR")),
            () => Assert.True(data.TryGetCodeWord("pdf", out _)),
            () => Assert.True(data.TryGetSeparator('.', SeparatorDialect.Any, out _)),
            () => Assert.True(data.TryGetZone("UTC", ZoneKind.Zone, out _)),
            () => Assert.True(data.TryGetCalendar("Jan.", out _)),
            () => Assert.True(data.TryGetDenominator(2, out _)),
            () => Assert.True(data.TryGetRomanContext("Henry", out _)),
            () => Assert.True(data.TryGetIdiom("24/7", out _)),
            () => Assert.True(data.TryGetNameToken("3D", out _)),
            () => Assert.True(data.TryGetMixedCase("iOS", out _)),
            () => Assert.True(data.TryGetLatinAbbreviation("e.g.", out _)),
            () => Assert.True(data.TryGetEmoticon("<3", out _)),
            () => Assert.True(data.TryGetLetterCompound("TCP/IP", out _)),
            () => Assert.True(data.IsElement("He")),
            () => Assert.True(data.IsWordPart("get")));
    }

    /// <summary>Proves the default data is loaded once and shared.</summary>
    [Fact]
    public void NormalizationData_Default_IsLoadedOnceAndShared()
    {
        // Act
        var first = NormalizationData.Default;
        var second = NormalizationData.Default;

        // Assert
        Assert.Same(first, second);
    }

    /// <summary>Proves a header that differs from the expected column list fails with the file and the line of the header.</summary>
    [Fact]
    public void NormalizationData_FromTables_HeaderMismatch_FailsWithFileAndLine()
    {
        // Act
        var error = LoadFails("acronyms.tsv", "# comment\n\nform\tspoken\n");

        // Assert: the header is on line 3 (comments and blank lines are counted)
        Assert.StartsWith("acronyms.tsv:3: the header must be", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a table without any header line is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_NoHeader_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", "# only a comment\n");

        // Assert
        Assert.Contains("no header line", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a row with the wrong number of cells is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_WrongCellCount_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", AcronymHeader + "\nABC\tA B C\tletters\n");

        // Assert
        Assert.StartsWith("acronyms.tsv:2: expected 5 cells but found 3", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves an empty cell of a required column is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_EmptyRequiredCell_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", AcronymHeader + "\nABC\t\tletters\tno\texact\n");

        // Assert
        Assert.StartsWith("acronyms.tsv:2: column 'spoken' is empty", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves an empty cell of an optional column is accepted.</summary>
    [Fact]
    public void NormalizationData_FromTables_EmptyOptionalCell_Loads()
    {
        // Act: the note column of an abbreviation is optional
        var data = LoadWithExtraRows("abbreviations.tsv", "Zz.\tZizzy\tprefix\tyes\t-\t\n");

        // Assert
        Assert.Single(data.GetAbbreviations("Zz."));
    }

    /// <summary>Proves a cell with leading or trailing white space is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_CellWithSurroundingWhitespace_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", AcronymHeader + "\nABC \tA B C\tletters\tno\texact\n");

        // Assert
        Assert.StartsWith("acronyms.tsv:2: column 'form' has leading or trailing whitespace", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a byte order mark is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_ByteOrderMark_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", "\uFEFF" + AcronymHeader + "\nABC\tA B C\tletters\tno\texact\n");

        // Assert
        Assert.StartsWith("acronyms.tsv:1: byte order mark", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a carriage return is rejected, so a file saved with CRLF line ends fails.</summary>
    [Fact]
    public void NormalizationData_FromTables_CarriageReturn_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", AcronymHeader + "\r\nABC\tA B C\tletters\tno\texact\r\n");

        // Assert
        Assert.StartsWith("acronyms.tsv:1: carriage return", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a control character is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_ControlCharacter_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", AcronymHeader + "\nA\u0001C\tA B C\tletters\tno\texact\n");

        // Assert
        Assert.StartsWith("acronyms.tsv:2: control character U+0001", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a duplicate key is rejected and named with its line.</summary>
    [Fact]
    public void NormalizationData_FromTables_DuplicateKey_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", AcronymHeader + "\nABC\tA B C\tletters\tno\texact\nABC\tA B C\tletters\tno\texact\n");

        // Assert
        Assert.StartsWith("acronyms.tsv:3: duplicate key 'ABC'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves two cue words that differ only in case are one key.</summary>
    [Fact]
    public void NormalizationData_FromTables_DuplicateCueIgnoringCase_Fails()
    {
        // Act
        var error = LoadFails("cues.tsv", CueHeader + "\nyear\tin\tbefore\nyear\tIN\tafter\n");

        // Assert
        Assert.StartsWith("cues.tsv:3: duplicate key", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves an unknown enumeration value is rejected and the expected values are listed.</summary>
    [Fact]
    public void NormalizationData_FromTables_UnknownEnumValue_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", AcronymHeader + "\nABC\tA B C\tshouted\tno\texact\n");

        // Assert
        Assert.StartsWith("acronyms.tsv:2: unknown value 'shouted' in column 'mode' (expected one of: word, letters, form)", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a cue group that is not a member of the closed set is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_UnknownCueGroup_Fails()
    {
        // Act
        var error = LoadFails("cues.tsv", CueHeader + "\nnonsense\tfoo\tbefore\n");

        // Assert
        Assert.StartsWith("cues.tsv:2: unknown value 'nonsense' in column 'group'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a cue word is one token.</summary>
    [Fact]
    public void NormalizationData_FromTables_CueWordWithSpace_Fails()
    {
        // Act
        var error = LoadFails("cues.tsv", CueHeader + "\nyear\tfoo bar\tbefore\n");

        // Assert
        Assert.Contains("must be a single token", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a yes or no column accepts nothing else.</summary>
    [Fact]
    public void NormalizationData_FromTables_YesNoColumnWithOtherText_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", AcronymHeader + "\nABC\tA B C\tletters\tmaybe\texact\n");

        // Assert
        Assert.StartsWith("acronyms.tsv:2: column 'ambiguous' must be 'yes' or 'no'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a letters-mode spoken form must be single capitals separated by single spaces.</summary>
    /// <param name="spoken">The defective spoken form.</param>
    [Theory]
    [InlineData("AB C")]
    [InlineData("A  B C")]
    [InlineData("a b c")]
    [InlineData("A B C ")]
    public void NormalizationData_FromTables_LettersGrammarViolation_Fails(string spoken)
    {
        // Act: a trailing space is already refused by the cell rule, the other texts by the letter-sequence grammar
        var error = LoadFails("acronyms.tsv", AcronymHeader + "\nABC\t" + spoken + "\tletters\tno\texact\n");

        // Assert
        Assert.StartsWith("acronyms.tsv:2:", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a spoken form with a digit, punctuation or a doubled space is refused.</summary>
    /// <param name="spoken">The defective spoken form.</param>
    [Theory]
    [InlineData("two 2")]
    [InlineData("a,b")]
    [InlineData("a  b")]
    [InlineData("a_b")]
    public void NormalizationData_FromTables_SpokenGrammarViolation_Fails(string spoken)
    {
        // Act
        var error = LoadFails("latin-abbreviations.tsv", "form\tspoken\nzz.\t" + spoken + "\n");

        // Assert
        Assert.StartsWith("latin-abbreviations.tsv:2: column 'spoken' is not a spoken form", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a word acronym may only differ from its form in case; a respelling is a form row.</summary>
    [Fact]
    public void NormalizationData_FromTables_WordAcronymWithRespelling_Fails()
    {
        // Act
        var error = LoadFails("acronyms.tsv", AcronymHeader + "\nNASA\tspace agency\tword\tno\texact\n");

        // Assert
        Assert.Contains("spoken as the word it is written as", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves an abbreviation form with no default reading is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_AbbreviationWithoutDefault_Fails()
    {
        // Act
        var error = LoadFails("abbreviations.tsv", AbbreviationHeader + "\nZz.\tZizzy\tprefix\tno\t-\tnote\n");

        // Assert
        Assert.StartsWith("abbreviations.tsv:2: the form 'Zz.' has 0 default readings", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves an abbreviation form with two default readings is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_AbbreviationWithTwoDefaults_Fails()
    {
        // Act
        var error = LoadFails(
            "abbreviations.tsv",
            AbbreviationHeader + "\nZz.\tZizzy\tprefix\tyes\t-\tone\nZz.\tZazzy\tsuffix\tyes\t-\ttwo\n");

        // Assert
        Assert.StartsWith("abbreviations.tsv:2: the form 'Zz.' has 2 default readings", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves an unknown guard condition is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_UnknownGuard_Fails()
    {
        // Act
        var error = LoadFails("abbreviations.tsv", AbbreviationHeader + "\nZz.\tZizzy\tprefix\tyes\tnext-cap+next-foo\tnote\n");

        // Assert
        Assert.StartsWith("abbreviations.tsv:2: unknown guard 'next-foo'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves the guards of an abbreviation are read as conditions.</summary>
    [Fact]
    public void NormalizationData_GetAbbreviations_GuardedReading_CarriesItsConditions()
    {
        // Act
        var readings = NormalizationData.Default.GetAbbreviations("Sec.");

        // Assert
        Assert.Contains(readings, reading => reading.Guards == AbbreviationGuards.PrevNotNumber && !reading.IsDefault);
    }

    /// <summary>Proves a currency needs a sign or a code.</summary>
    [Fact]
    public void NormalizationData_FromTables_CurrencyWithoutSignOrCode_Fails()
    {
        // Act
        var error = LoadFails("currencies.tsv", CurrencyHeader + "\n\t\tdollar\tdollars\tcent\tcents\tshort\n");

        // Assert
        Assert.StartsWith("currencies.tsv:2: a currency needs a sign or a code", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves the short and and-cents forms need a minor unit.</summary>
    [Fact]
    public void NormalizationData_FromTables_CurrencyFormWithoutMinorUnit_Fails()
    {
        // Act
        var error = LoadFails("currencies.tsv", CurrencyHeader + "\n$\tUSD\tdollar\tdollars\t\t\tand-cents\n");

        // Assert
        Assert.Contains("needs a minor unit", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a currency code is three capital letters.</summary>
    [Fact]
    public void NormalizationData_FromTables_CurrencyCodeNotThreeCapitals_Fails()
    {
        // Act
        var error = LoadFails("currencies.tsv", CurrencyHeader + "\n$\tUs\tdollar\tdollars\tcent\tcents\tshort\n");

        // Assert
        Assert.Contains("three capital ASCII letters", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a month or weekday number outside its range is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_CalendarNumberOutOfRange_Fails()
    {
        // Act
        var error = LoadFails("calendar.tsv", CalendarHeader + "\nMon\tMonday\tweekday\t8\n");

        // Assert
        Assert.StartsWith("calendar.tsv:2: column 'number' must be 1 to 7", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves two spellings of one month must be named the same.</summary>
    [Fact]
    public void NormalizationData_FromTables_CalendarInconsistentName_Fails()
    {
        // Act
        var error = LoadFails("calendar.tsv", CalendarHeader + "\nJan\tJanuary\tmonth\t1\nJanu\tJanuarium\tmonth\t1\n");

        // Assert
        Assert.StartsWith("calendar.tsv:3: the month 1 is named 'January' elsewhere but 'Januarium' here", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a calendar that does not cover every month and weekday is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_CalendarMissingWeekday_Fails()
    {
        // Arrange: all twelve months and the weekdays 1 to 6
        var months = new[] { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };
        var weekdays = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
        var text = CalendarHeader + "\n"
            + string.Concat(months.Select((m, i) => $"{m}\t{m}\tmonth\t{i + 1}\n"))
            + string.Concat(weekdays.Select((d, i) => $"{d}\t{d}\tweekday\t{i + 1}\n"));

        // Act
        var error = LoadFails("calendar.tsv", text);

        // Assert
        Assert.Equal("calendar.tsv: the weekday 7 has no spelling", error.Message);
    }

    /// <summary>Proves a separator is exactly one character.</summary>
    [Fact]
    public void NormalizationData_FromTables_SeparatorWithTwoCharacters_Fails()
    {
        // Act
        var error = LoadFails("separators.tsv", "char\tspoken\tdialect\nab\tfoo\tany\n");

        // Assert
        Assert.StartsWith("separators.tsv:2: column 'char' must be one character", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a denominator below 2 is rejected.</summary>
    [Fact]
    public void NormalizationData_FromTables_DenominatorBelowTwo_Fails()
    {
        // Act
        var error = LoadFails("denominators.tsv", "denominator\tsingular\tplural\n1\twhole\twholes\n");

        // Assert
        Assert.StartsWith("denominators.tsv:2: column 'denominator' must be a whole number of 2 or more", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a chemical element symbol is a capital and an optional lower-case letter.</summary>
    [Fact]
    public void NormalizationData_FromTables_ElementSymbolWithThreeLetters_Fails()
    {
        // Act
        var error = LoadFails("elements.tsv", "symbol\nHello\n");

        // Assert
        Assert.StartsWith("elements.tsv:2: column 'symbol' must be a chemical element symbol", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a word part is a lower-case word of two or more letters.</summary>
    [Fact]
    public void NormalizationData_FromTables_WordPartInCapitals_Fails()
    {
        // Act
        var error = LoadFails("word-parts.tsv", "word\nGet\n");

        // Assert
        Assert.StartsWith("word-parts.tsv:2: column 'word' must be a lower-case word", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a table that is missing from the set is reported by name.</summary>
    [Fact]
    public void NormalizationData_FromTables_MissingTable_Fails()
    {
        // Arrange
        var tables = NormalizationData.ReadEmbeddedTables();
        tables.Remove("cues.tsv");

        // Act
        var error = Assert.Throws<InvalidDataException>(() => NormalizationData.FromTables(tables));

        // Assert
        Assert.Equal("cues.tsv: the table is missing", error.Message);
    }

    /// <summary>Proves a table that has no loader is reported by name.</summary>
    [Fact]
    public void NormalizationData_FromTables_UnknownTable_Fails()
    {
        // Arrange
        var tables = NormalizationData.ReadEmbeddedTables();
        tables["extra.tsv"] = "word\n";

        // Act
        var error = Assert.Throws<InvalidDataException>(() => NormalizationData.FromTables(tables));

        // Assert
        Assert.Equal("extra.tsv: there is no table of this name", error.Message);
    }

    /// <summary>Proves a null table set is refused.</summary>
    [Fact]
    public void NormalizationData_FromTables_Null_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => NormalizationData.FromTables(null!));
    }

    /// <summary>Proves comment lines and blank lines are ignored, and a row may start with a hash symbol.</summary>
    [Fact]
    public void NormalizationData_FromTables_CommentsAndBlankLines_AreIgnored()
    {
        // Act
        var data = LoadWithExtraRows("elements.tsv", "# a comment\n\n#\nQq\n");

        // Assert: the extra symbol after the comments is data; the default data holds the hash symbol of symbols.tsv as a row
        Assert.True(data.IsElement("Qq"));
        Assert.True(NormalizationData.Default.TryGetSymbol("#", SymbolContext.BeforeNumber, out var spoken));
        Assert.Equal("number", spoken);
    }

    /// <summary>Proves a new acronym is found after a data edit alone, and the shared default data is unchanged.</summary>
    [Fact]
    public void NormalizationData_FromTables_NewAcronymRow_IsFoundWithNoCodeChange()
    {
        // Act
        var data = LoadWithExtraRows("acronyms.tsv", "ZORP\tZ O R P\tletters\tno\texact\n");

        // Assert
        Assert.True(data.TryGetAcronym("ZORP", out var info));
        Assert.NotNull(info);
        Assert.Equal("Z O R P", info.Spoken);
        Assert.Equal(AcronymMode.Letters, info.Mode);
        Assert.False(NormalizationData.Default.TryGetAcronym("ZORP", out _));
    }

    /// <summary>Proves a new abbreviation is found after a data edit alone.</summary>
    [Fact]
    public void NormalizationData_FromTables_NewAbbreviationRow_IsFoundWithNoCodeChange()
    {
        // Act
        var data = LoadWithExtraRows("abbreviations.tsv", "Zz.\tZizzy\tprefix\tyes\tnext-cap\tinvented\n");

        // Assert
        var reading = Assert.Single(data.GetAbbreviations("Zz."));
        Assert.Equal("Zizzy", reading.Spoken);
        Assert.Equal(AbbreviationRole.Prefix, reading.Role);
        Assert.Equal(AbbreviationGuards.NextCap, reading.Guards);
        Assert.Empty(NormalizationData.Default.GetAbbreviations("Zz."));
    }

    /// <summary>Proves a new unit is found after a data edit alone.</summary>
    [Fact]
    public void NormalizationData_FromTables_NewUnitRow_IsFoundWithNoCodeChange()
    {
        // Act
        var data = LoadWithExtraRows("units.tsv", "zorb\tzorb\tzorbs\tother\t-\n");

        // Assert
        Assert.True(data.TryGetUnit("zorb", out var unit));
        Assert.NotNull(unit);
        Assert.Equal("zorbs", unit.Plural);
        Assert.False(NormalizationData.Default.TryGetUnit("zorb", out _));
    }

    /// <summary>Proves a new cue word is found after a data edit alone.</summary>
    [Fact]
    public void NormalizationData_FromTables_NewCueWordRow_IsFoundWithNoCodeChange()
    {
        // Act
        var data = LoadWithExtraRows("cues.tsv", "year\tlustrum\tbefore\n");

        // Assert
        Assert.True(data.IsCue(CueGroup.Year, "lustrum"));
        Assert.False(NormalizationData.Default.IsCue(CueGroup.Year, "lustrum"));
    }

    /// <summary>Proves every cue group of the closed set has words in the default data.</summary>
    [Fact]
    public void NormalizationData_Cues_EveryGroupHasWords()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert: a group without a word is dead code, a group missing from the enumeration fails the load
        foreach (var group in Enum.GetValues<CueGroup>())
        {
            Assert.Contains(data.Cues, cue => cue.Group == group);
        }
    }

    /// <summary>Proves a cue word is matched in every case and at the position it is listed for.</summary>
    /// <param name="word">The word as it is written in the text.</param>
    /// <param name="position">The position of the word (a <c>CuePosition</c> member name).</param>
    /// <param name="expected">Whether the word is a year cue there.</param>
    [Theory]
    [InlineData("in", "Before", true)]
    [InlineData("IN", "Before", true)]
    [InlineData("in", "After", false)]
    [InlineData("AD", "After", true)]
    [InlineData("AD", "Before", false)]
    [InlineData("AD", "Either", true)]
    [InlineData("banana", "Before", false)]
    public void NormalizationData_IsCue_YearGroup_MatchesWordAndPosition(string word, string position, bool expected)
    {
        // Act
        var actual = NormalizationData.Default.IsCue(CueGroup.Year, word, Enum.Parse<CuePosition>(position));

        // Assert
        Assert.Equal(expected, actual);
    }

    /// <summary>Proves a word that is listed for either side matches both positions.</summary>
    [Fact]
    public void NormalizationData_IsCue_EitherSideWord_MatchesBothPositions()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert
        Assert.True(data.IsCue(CueGroup.Score, "record", CuePosition.Before));
        Assert.True(data.IsCue(CueGroup.Score, "record", CuePosition.After));
    }

    /// <summary>Proves every abbreviation form has exactly one default reading.</summary>
    [Fact]
    public void NormalizationData_Abbreviations_EveryFormHasExactlyOneDefault()
    {
        // Act
        var defaultsByForm = NormalizationData.Default.Abbreviations
            .GroupBy(a => a.Form, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(a => a.IsDefault), StringComparer.Ordinal);

        // Assert
        Assert.NotEmpty(defaultsByForm);
        Assert.All(defaultsByForm, pair => Assert.Equal(1, pair.Value));
    }

    /// <summary>Proves the spoken forms of the default data follow their grammar: letters are spaced capitals, words are words.</summary>
    [Fact]
    public void NormalizationData_Default_SpokenFormsFollowTheGrammar()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert: letters rows are letter sequences that agree with their form; word rows differ from it only in case
        foreach (var acronym in data.Acronyms)
        {
            switch (acronym.Mode)
            {
                case AcronymMode.Letters:
                    Assert.True(SpelledGrammar.IsLetterSequence(acronym.Spoken), $"{acronym.Form}: '{acronym.Spoken}' is not a letter sequence");
                    if (acronym.Form.All(char.IsAsciiLetter))
                    {
                        Assert.Equal(acronym.Form, acronym.Spoken.Replace(" ", string.Empty), ignoreCase: true);
                    }

                    break;
                case AcronymMode.Word:
                    Assert.Equal(acronym.Form, acronym.Spoken, ignoreCase: true);
                    break;
                default:
                    Assert.True(DataRow.IsWords(acronym.Spoken), $"{acronym.Form}: '{acronym.Spoken}' is not a spoken form");
                    break;
            }
        }

        Assert.All(data.Abbreviations, a => Assert.True(DataRow.IsWords(a.Spoken), $"{a.Form}: '{a.Spoken}'"));
        Assert.All(data.Units, u => Assert.True(DataRow.IsWords(u.Singular) && DataRow.IsWords(u.Plural), $"{u.Symbol}"));
    }

    /// <summary>Proves a spoken form is recognized by the grammar.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">Whether it is a spoken form.</param>
    [Theory]
    [InlineData("jay-son", true)]
    [InlineData("o'clock", true)]
    [InlineData("I triple E", true)]
    [InlineData("", false)]
    [InlineData(" a", false)]
    [InlineData("a ", false)]
    [InlineData("a  b", false)]
    [InlineData("a1", false)]
    [InlineData("a.b", false)]
    public void DataRow_IsWords_Text_FollowsTheSpokenGrammar(string text, bool expected)
    {
        // Act
        var actual = DataRow.IsWords(text);

        // Assert
        Assert.Equal(expected, actual);
    }

    /// <summary>Proves the kebab-case spelling of an enumeration member.</summary>
    /// <param name="name">The member name.</param>
    /// <param name="expected">The table spelling.</param>
    [Theory]
    [InlineData("Word", "word")]
    [InlineData("ExtLetters", "ext-letters")]
    [InlineData("KName", "k-name")]
    [InlineData("PrevNotNumber", "prev-not-number")]
    public void DataRow_ToKebabCase_MemberName_IsLowerCaseWithHyphens(string name, string expected)
    {
        // Act
        var actual = DataRow.ToKebabCase(name);

        // Assert
        Assert.Equal(expected, actual);
    }

    /// <summary>Proves an acronym is found by its written case, and a chat word in every case.</summary>
    /// <param name="form">The token.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("FBI", "F B I")]
    [InlineData("EEG", "E E G")]
    [InlineData("NASA", "NASA")]
    [InlineData("JSON", "jay-son")]
    [InlineData("OK", "okay")]
    [InlineData("imo", "I M O")]
    [InlineData("IMO", "I M O")]
    [InlineData("Imo", "I M O")]
    [InlineData("Fbi", "F B I")]
    public void NormalizationData_TryGetAcronym_ListedForm_ReturnsTheSpokenForm(string form, string spoken)
    {
        // Act
        var found = NormalizationData.Default.TryGetAcronym(form, out var info);

        // Assert
        Assert.True(found);
        Assert.NotNull(info);
        Assert.Equal(spoken, info.Spoken);
    }

    /// <summary>Proves an exact-case acronym is not found in another case.</summary>
    [Fact]
    public void NormalizationData_TryGetAcronym_WrongCaseOfExactRow_IsNotFound()
    {
        // Act / Assert
        Assert.False(NormalizationData.Default.TryGetAcronym("nasa", out _));
        Assert.False(NormalizationData.Default.TryGetAcronym("Cia", out _));
    }

    /// <summary>Proves the ambiguous words are marked, so they stay words inside shouted text.</summary>
    [Fact]
    public void NormalizationData_TryGetAcronym_AmbiguousWords_AreMarkedAmbiguous()
    {
        // Act / Assert
        foreach (var form in new[] { "US", "IT", "AM", "OR", "WHO", "ID", "BY", "MY" })
        {
            Assert.True(NormalizationData.Default.TryGetAcronym(form, out var info), form);
            Assert.True(info.Ambiguous, form);
        }

        Assert.True(NormalizationData.Default.TryGetAcronym("FBI", out var unambiguous));
        Assert.False(unambiguous.Ambiguous);
    }

    /// <summary>Proves a unit with several readings has one row per reading and only the cue-free one is the plain unit.</summary>
    [Fact]
    public void NormalizationData_GetUnits_LetterSymbol_HasOneReadingPerCue()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act
        var readings = data.GetUnits("m");

        // Assert
        Assert.Contains(readings, u => u.Singular == "meter" && u.LetterCue is null);
        Assert.Contains(readings, u => u.Singular == "minute" && u.LetterCue == CueGroup.Elapsed);
        Assert.True(data.TryGetUnit("m", out var plain));
        Assert.Equal("meter", plain.Singular);
        Assert.False(data.TryGetUnit("nothing", out _));
        Assert.Empty(data.GetUnits("nothing"));
    }

    /// <summary>Proves the unit names agree with the labeled examples.</summary>
    /// <param name="symbol">The symbol.</param>
    /// <param name="singular">The singular name.</param>
    /// <param name="plural">The plural name.</param>
    [Theory]
    [InlineData("kg", "kilogram", "kilograms")]
    [InlineData("km/h", "kilometer per hour", "kilometers per hour")]
    [InlineData("m²", "square meter", "square meters")]
    [InlineData("°C", "degree Celsius", "degrees Celsius")]
    [InlineData("GiB", "gibibyte", "gibibytes")]
    [InlineData("kt", "knot", "knots")]
    public void NormalizationData_TryGetUnit_ListedSymbol_ReturnsItsNames(string symbol, string singular, string plural)
    {
        // Act
        var found = NormalizationData.Default.TryGetUnit(symbol, out var unit);

        // Assert
        Assert.True(found);
        Assert.NotNull(unit);
        Assert.Equal(singular, unit.Singular);
        Assert.Equal(plural, unit.Plural);
    }

    /// <summary>Proves currencies are found by sign and by code, with their minor-unit form.</summary>
    [Fact]
    public void NormalizationData_TryGetCurrency_SignAndCode_FindTheSameCurrency()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act
        var bySign = data.TryGetCurrency("$", out var dollar);
        var byCode = data.TryGetCurrency("USD", out var sameDollar);

        // Assert
        Assert.True(bySign);
        Assert.True(byCode);
        Assert.Same(dollar, sameDollar);
        Assert.Equal(CurrencyForm.AndCents, dollar!.Form);
        Assert.True(data.TryGetCurrency("£", out var pound));
        Assert.Equal(CurrencyForm.Short, pound.Form);
        Assert.True(data.TryGetCurrency("¥", out var yen));
        Assert.Equal(CurrencyForm.None, yen.Form);
        Assert.False(data.TryGetCurrency("QQQ", out _));
    }

    /// <summary>Proves a symbol has a spoken form per context and the any-context row is the fallback.</summary>
    [Fact]
    public void NormalizationData_TryGetSymbol_ContextRow_WinsOverTheFallback()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert
        Assert.True(data.TryGetSymbol("#", SymbolContext.BeforeNumber, out var number));
        Assert.Equal("number", number);
        Assert.True(data.TryGetSymbol("#", SymbolContext.BeforeWord, out var hashtag));
        Assert.Equal("hashtag", hashtag);
        Assert.True(data.TryGetSymbol("#", SymbolContext.Prose, out var fallback));
        Assert.Equal("pound", fallback);
        Assert.False(data.TryGetSymbol("§§§", SymbolContext.Any, out _));
    }

    /// <summary>Proves a separator has a spoken name per dialect and the any-dialect row is the fallback.</summary>
    [Fact]
    public void NormalizationData_TryGetSeparator_DialectRow_WinsOverTheFallback()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert
        Assert.True(data.TryGetSeparator('&', SeparatorDialect.Url, out var url));
        Assert.Equal("and", url);
        Assert.True(data.TryGetSeparator('&', SeparatorDialect.Code, out var code));
        Assert.Equal("ampersand", code);
        Assert.True(data.TryGetSeparator('.', SeparatorDialect.Url, out var dot));
        Assert.Equal("dot", dot);
        Assert.False(data.TryGetSeparator('é', SeparatorDialect.Any, out _));
    }

    /// <summary>Proves months and weekdays are found in every case and with or without a period.</summary>
    /// <param name="form">The spelling.</param>
    /// <param name="kind">The expected kind (a <c>CalendarKind</c> member name).</param>
    /// <param name="number">The expected number.</param>
    [Theory]
    [InlineData("Jan.", "Month", 1)]
    [InlineData("SEPT.", "Month", 9)]
    [InlineData("may", "Month", 5)]
    [InlineData("Dec", "Month", 12)]
    [InlineData("tues", "Weekday", 2)]
    [InlineData("Sunday", "Weekday", 7)]
    public void NormalizationData_TryGetCalendar_Spelling_ReturnsKindAndNumber(string form, string kind, int number)
    {
        // Act
        var found = NormalizationData.Default.TryGetCalendar(form, out var entry);

        // Assert
        Assert.True(found);
        Assert.NotNull(entry);
        Assert.Equal(Enum.Parse<CalendarKind>(kind), entry.Kind);
        Assert.Equal(number, entry.Number);
    }

    /// <summary>Proves the full names of months are available by number, and a number outside the range is refused.</summary>
    [Fact]
    public void NormalizationData_GetMonthName_ReturnsFullNames()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert
        Assert.Equal("January", data.GetMonthName(1));
        Assert.Equal("December", data.GetMonthName(12));
        Assert.Throws<ArgumentOutOfRangeException>(() => data.GetMonthName(0));
    }

    /// <summary>Proves the named denominators, with 100 and 1000 included (decision R18).</summary>
    /// <param name="denominator">The denominator.</param>
    /// <param name="singular">The singular name.</param>
    /// <param name="plural">The plural name.</param>
    [Theory]
    [InlineData(2, "half", "halves")]
    [InlineData(4, "quarter", "quarters")]
    [InlineData(16, "sixteenth", "sixteenths")]
    [InlineData(64, "sixty fourth", "sixty fourths")]
    [InlineData(100, "hundredth", "hundredths")]
    [InlineData(1000, "thousandth", "thousandths")]
    public void NormalizationData_TryGetDenominator_NamedDenominator_ReturnsItsNames(int denominator, string singular, string plural)
    {
        // Act
        var found = NormalizationData.Default.TryGetDenominator(denominator, out var info);

        // Assert
        Assert.True(found);
        Assert.NotNull(info);
        Assert.Equal(singular, info.Singular);
        Assert.Equal(plural, info.Plural);
        Assert.False(NormalizationData.Default.TryGetDenominator(7000, out _));
    }

    /// <summary>Proves Roman numeral contexts are found in every case with their role.</summary>
    /// <param name="name">The name.</param>
    /// <param name="kind">The expected role (a <c>RomanContextKind</c> member name).</param>
    [Theory]
    [InlineData("Henry", "Regnal")]
    [InlineData("KING", "RegnalTitle")]
    [InlineData("rocky", "Series")]
    [InlineData("Super Bowl", "Head")]
    [InlineData("size", "StaysLetters")]
    [InlineData("Jr", "Regnal")]
    [InlineData("Classes", "Head")]
    [InlineData("Vol", "Head")]
    public void NormalizationData_TryGetRomanContext_Name_ReturnsItsRole(string name, string kind)
    {
        // Act
        var found = NormalizationData.Default.TryGetRomanContext(name, out var context);

        // Assert
        Assert.True(found);
        Assert.NotNull(context);
        Assert.Equal(Enum.Parse<RomanContextKind>(kind), context.Kind);
    }

    /// <summary>Proves places can have several kinds for one form, and a state is found by its code.</summary>
    [Fact]
    public void NormalizationData_GetPlaces_StateCodeAndStreetType_AreFoundByKind()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act
        var oregon = data.GetPlaces("OR");
        var drive = data.GetPlaces("Dr");

        // Assert
        Assert.Contains(oregon, p => p.Kind == PlaceKind.State && p.Spoken == "Oregon");
        Assert.Contains(drive, p => p.Kind == PlaceKind.Street && p.Spoken == "Drive");
        Assert.Empty(data.GetPlaces("Nowhere"));
    }

    /// <summary>Proves idioms, name tokens, mixed-case names, Latin forms, emoticons, zones and code words are found with their spoken form.</summary>
    [Fact]
    public void NormalizationData_SmallLists_ReturnTheListedSpokenForms()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert
        Assert.True(data.TryGetIdiom("24/7", out var idiom));
        Assert.Equal("twenty four seven", idiom.Spoken);
        Assert.True(data.TryGetNameToken("5K", out var name));
        Assert.Equal("five K", name.Spoken);
        Assert.True(data.TryGetMixedCase("macOS", out var mixed));
        Assert.Equal("mac O S", mixed);
        Assert.True(data.TryGetLatinAbbreviation("e.g.", out var latin));
        Assert.Equal("for example", latin);
        Assert.True(data.TryGetEmoticon(";)", out var emoticon));
        Assert.Equal("winking face", emoticon);
        Assert.True(data.TryGetZone("p.m.", ZoneKind.Meridiem, out var meridiem));
        Assert.Equal("P M", meridiem.Spoken);
        Assert.True(data.TryGetZone("Z", ZoneKind.Special, out var zulu));
        Assert.Equal("Zulu", zulu.Spoken);
        Assert.True(data.TryGetCodeWord("JSON", out var json));
        Assert.Equal("jay-son", json.Spoken);
        Assert.True(data.TryGetLetterCompound("N/A", out var compound));
        Assert.Equal("not applicable", compound.Spoken);
    }

    /// <summary>
    ///     Proves the Greek-letter names and the NATO words are listed in lower case, each said as written: a Greek-letter name is a code part in any case, a NATO
    ///     word only capitalized or in capitals (<c>150-hotel</c> is a count), a pre-release tag (<c>final</c>) is no code part, and the one fact of R56 tells a code
    ///     part from an ordinary word or a unit.
    /// </summary>
    [Fact]
    public void NormalizationData_TryGetNameToken_GreekAndNatoWords_AreCodesBySpelling()
    {
        // Arrange
        var data = NormalizationData.Default;
        var greek = new[]
        {
            "alpha", "beta", "gamma", "delta", "epsilon", "zeta", "eta", "theta", "iota", "kappa", "lambda", "mu", "nu", "xi", "omicron", "pi", "rho", "sigma", "tau",
            "upsilon", "phi", "chi", "psi", "omega",
        };
        var nato = new[]
        {
            "alfa", "bravo", "charlie", "echo", "foxtrot", "golf", "hotel", "india", "juliet", "lima", "mike", "november",
            "oscar", "papa", "quebec", "romeo", "sierra", "tango", "uniform", "victor", "whiskey", "yankee", "zulu",
        };

        // Act / Assert: a Greek-letter name is a code part in any case and with a possessive
        foreach (var word in greek)
        {
            Assert.True(data.TryGetNameToken(word, out var token), word);
            Assert.Equal(NameTokenKind.Greek, token.Kind);
            Assert.Equal(word, token.Spoken);
            Assert.True(NumericFacts.IsCodePart(data, word), word);
            Assert.True(NumericFacts.IsCodePart(data, char.ToUpperInvariant(word[0]) + word[1..]), word);
            Assert.True(NumericFacts.IsCodePart(data, word.ToUpperInvariant()), word);
            Assert.True(NumericFacts.IsCodePart(data, word + "'s"), word);
        }

        // Assert: a NATO word is a code part only capitalized or in capitals
        foreach (var word in nato)
        {
            Assert.True(data.TryGetNameToken(word, out var token), word);
            Assert.Equal(NameTokenKind.Nato, token.Kind);
            Assert.Equal(word, token.Spoken);
            Assert.False(NumericFacts.IsCodePart(data, word), word);
            Assert.True(NumericFacts.IsCodePart(data, char.ToUpperInvariant(word[0]) + word[1..]), word);
            Assert.True(NumericFacts.IsCodePart(data, word.ToUpperInvariant()), word);
        }

        // Assert: a code part is a letter that no unit names, capitals, a part with a digit; an ordinary word, a unit and a lower-case unit letter are not
        foreach (var code in new[] { "A", "a", "B2", "3B", "IV", "ES", "BLK", "Omega" })
        {
            Assert.True(NumericFacts.IsCodePart(data, code), code);
        }

        foreach (var other in new[] { "seat", "year", "Gauge", "Star", "Eleven", "Safe", "Foundation", "kilo", "final", "stable", "dev", "Hz", "kg", "m", "s", "h", "g", string.Empty })
        {
            Assert.False(NumericFacts.IsCodePart(data, other), other);
        }
    }

    /// <summary>Proves the established hyphen compounds are matched in every case, also with a plural or possessive s, and that an unlisted compound is not matched.</summary>
    [Fact]
    public void NormalizationData_IsHyphenCompound_ListedForm_MatchesInEveryCaseAndWithAPlural()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert: the listed form in any case, with a plural and with a possessive; a compound that is not listed, and a slash compound, are not matched
        Assert.True(data.IsHyphenCompound("T-shirt"));
        Assert.True(data.IsHyphenCompound("t-SHIRT"));
        Assert.True(data.IsHyphenCompound("X-rays"));
        Assert.True(data.IsHyphenCompound("A-list's"));
        Assert.True(data.IsHyphenCompound("X-RAYS"));
        Assert.True(data.IsHyphenCompound("A-LIST'S"));
        Assert.True(data.IsHyphenCompound("A-LIST\u2019S"));
        Assert.False(data.IsHyphenCompound("S-wave"));
        Assert.False(data.IsHyphenCompound("Class-A"));
        Assert.False(data.IsHyphenCompound("TCP/IP"));
    }

    /// <summary>Proves the switch-state words are matched in capitals only and that a word that is not listed, a hyphen compound and a slash compound are not state words.</summary>
    [Fact]
    public void NormalizationData_IsStateWord_ListedCapitals_AreMatchedInCapitalsOnly()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert: the listed words in capitals; the same words in other case, other words and other kinds of the list are not
        Assert.True(data.IsStateWord("ON"));
        Assert.True(data.IsStateWord("OFF"));
        Assert.True(data.IsStateWord("CLOSED"));
        Assert.True(data.IsStateWord("NO"));
        Assert.False(data.IsStateWord("On"));
        Assert.False(data.IsStateWord("on"));
        Assert.False(data.IsStateWord("OR"));
        Assert.False(data.IsStateWord("AUTO"));
        Assert.False(data.IsStateWord("T-shirt"));
        Assert.False(data.IsStateWord("N/A"));
    }

    /// <summary>Proves the element symbols and the word parts are matched with their case rules.</summary>
    [Fact]
    public void NormalizationData_IsElement_AndIsWordPart_FollowTheirCaseRules()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert: element symbols are case-sensitive, word parts are matched in every case
        Assert.True(data.IsElement("Na"));
        Assert.False(data.IsElement("na"));
        Assert.False(data.IsElement("Xx"));
        Assert.True(data.IsWordPart("Get"));
        Assert.True(data.IsWordPart("user"));
        Assert.False(data.IsWordPart("zzzz"));
    }

    /// <summary>Proves the clitic words are matched in every case per role, and a bad role, a duplicate or a multi-word row fails the load.</summary>
    [Fact]
    public void NormalizationData_IsCliticWord_MatchesPerRoleInEveryCase_AndRejectsDefects()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert: "been" has three roles, "it" one
        Assert.True(data.IsCliticWord(CliticRole.ContractionHost, "It"));
        Assert.False(data.IsCliticWord(CliticRole.HasFollower, "it"));
        Assert.True(data.IsCliticWord(CliticRole.HasFollower, "BEEN"));
        Assert.True(data.IsCliticWord(CliticRole.PossessiveNext, "been"));
        Assert.True(data.IsCliticWord(CliticRole.HadFollower, "been"));
        Assert.True(data.IsCliticWord(CliticRole.SkipAfterS, "really"));
        Assert.False(data.IsCliticWord(CliticRole.SkipAfterD, "really"));
        Assert.Contains("clitics.tsv:", LoadFails("clitics.tsv", "word\trole\nit\tnoun\n").Message, StringComparison.Ordinal);
        Assert.Contains("duplicate key", LoadFails("clitics.tsv", "word\trole\nit\tcontraction-host\nIT\tcontraction-host\n").Message, StringComparison.Ordinal);
        Assert.Contains("single token", LoadFails("clitics.tsv", "word\trole\nit is\tcontraction-host\n").Message, StringComparison.Ordinal);
    }
}
