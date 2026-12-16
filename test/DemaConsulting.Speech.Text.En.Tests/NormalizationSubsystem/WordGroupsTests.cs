using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for the word groups of the decision table: Roman numerals (T-09), abbreviation, initialism or word (T-10),
///     hyphens (T-11), marks and symbols (T-12), dialects (T-14), apostrophe s (T-16), letter-digit tokens (T-17) and camel case
///     words (T-18). The tests call the <c>*Rules</c> methods of the groups directly, so they need no routing through
///     <see cref="DecisionTable.Decide"/>; the spoken words of a reading are its spans' words joined with <c>|</c>.
/// </summary>
public sealed class WordGroupsTests
{
    /// <summary>Creates a context over the pieces of a text, the first piece starting a sentence.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The context.</returns>
    private static CueContext Create(string text)
    {
        var pieces = SpanClassifier.Classify(text, CancellationToken.None);
        var starts = new bool[pieces.Count];
        starts[0] = true;
        return new CueContext(NormalizationData.Default, text, pieces, starts, DateFieldOrder.MonthFirst);
    }

    /// <summary>Gets the spoken words of a reading: the words of its spans joined with <c>|</c>, empty for none.</summary>
    /// <param name="reading">The reading.</param>
    /// <returns>The words.</returns>
    private static string Spoken(Reading reading) => string.Join('|', (reading.Spans ?? []).Select(span => span.Spoken));

    /// <summary>Proves a Roman numeral is read by its context: head word, regnal name, size, era noun, label, or letters (T-09).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the numeral.</param>
    /// <param name="rule">The expected rule.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("Chapter XIV.", 1, "T-09.3", "fourteen")]
    [InlineData("Henry VIII ruled.", 1, "T-09.2", "the eighth")]
    [InlineData("John Smith III signed.", 2, "T-09.2", "the third")]
    [InlineData("Super Bowl L was fun.", 2, "T-09.3", "fifty")]
    [InlineData("World War II ended.", 2, "T-09.3", "Two")]
    [InlineData("Vitamin C helps.", 1, "T-09.1", "")]
    [InlineData("Wear size XL today.", 2, "T-09.1", "X L")]
    [InlineData("In the XIV century.", 2, "T-09.5", "fourteenth")]
    [InlineData("II. Methods and materials", 0, "T-12.1", "two")]
    [InlineData("Henry V. Smith owns it.", 1, "T-10.8", "V")]
    [InlineData("He had an IV drip.", 3, "T-10.9", "I V")]
    [InlineData("The Classes III apply.", 2, "T-09.3", "three")]
    [InlineData("Vol. II is missing.", 2, "T-09.3", "two")]
    [InlineData("Ohalo III is new.", 1, "T-09.7", "three")]
    [InlineData("Copyright MMXXVI by us.", 1, "T-09.7", "twenty twenty six")]
    [InlineData("John Smith Jr. III signed.", 4, "T-09.2", "the third")]
    [InlineData("Henry V Smith signed the deed.", 1, "T-10.default", "")]
    [InlineData("Francis X Bushman acted.", 1, "T-10.default", "")]
    [InlineData("Henry V was a king.", 1, "T-09.2", "the fifth")]
    public void WordGroups_RomanRules_Numeral_IsReadByItsContext(string text, int index, string rule, string spoken)
    {
        // Act
        var reading = DecisionTable.Roman(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(spoken, Spoken(reading));
    }

    /// <summary>Proves titles, streets, states, Latin forms, chat words and initialisms are expanded or spelled (T-10).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the word.</param>
    /// <param name="rule">The expected rule.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("Dr. Smith lives here.", 0, "T-10.6", "Doctor")]
    [InlineData("Mr Smith and Ms Lee agreed.", 0, "T-10.6", "Mister")]
    [InlineData("He arrived in Dec. She left.", 3, "T-10.6", "December")]
    [InlineData("We drove down Market St. to St. Louis, MO.", 4, "T-10.6", "Street")]
    [InlineData("We drove down Market St. to St. Louis, MO.", 7, "T-10.6", "Saint")]
    [InlineData("We drove down Market St. to St. Louis, MO.", 11, "T-10.6", "Missouri")]
    [InlineData("Take Hwy. 99 N now.", 4, "T-10.6", "north")]
    [InlineData("Please show your ID at the desk.", 3, "T-10.8", "I D")]
    [InlineData("The US economy grew.", 1, "T-10.8", "U S")]
    [InlineData("I AM FINE, THANK YOU.", 1, "T-10.1", "")]
    [InlineData("e.g. this", 0, "T-10.4", "for example")]
    [InlineData("The CEOs left.", 1, "T-10.8", "C E Os")]
    [InlineData("The OSes ran.", 1, "T-10.8", "O Esses")]
    [InlineData("Six PBXes shipped.", 1, "T-10.8", "P B Exes")]
    [InlineData("Two PCs shipped.", 1, "T-10.8", "P Cs")]
    [InlineData("The BIOSes ran.", 1, "T-10.default", "")]
    [InlineData("Press ON/OFF now.", 1, "T-14.5", "ON slash OFF")]
    [InlineData("Press OFF/ON now.", 1, "T-14.5", "OFF slash ON")]
    [InlineData("Mark YES/NO or IN/OUT.", 1, "T-14.5", "YES slash NO")]
    [InlineData("Mark YES/NO or IN/OUT.", 3, "T-14.5", "IN slash OUT")]
    [InlineData("It is imo true.", 2, "T-10.2", "I M O")]
    [InlineData("J. Smith left.", 0, "T-10.8", "J")]
    [InlineData("A MIX tape.", 1, "T-10.7", "")]
    [InlineData("KYBXQ rules.", 0, "T-10.9", "K Y B X Q")]
    [InlineData("The Dr. said hello.", 1, "T-10.6", "Doctor")]
    [InlineData("Ring Dr. A. Patel now.", 1, "T-10.6", "Doctor")]
    [InlineData("They Dr. said so.", 1, "T-10.6", "Doctor")]
    [InlineData("Ms alone is fine.", 0, "T-10.6", "Miz")]
    [InlineData("He lives at 14 St. Louis Ave. now.", 4, "T-10.6", "Saint")]
    [InlineData("He lives in Austin TX, too.", 4, "T-10.6", "Texas")]
    [InlineData("Winds NW 10 to 15 mph.", 1, "T-10.6", "northwest")]
    [InlineData("Flights to SE Asia resume.", 2, "T-10.6", "Southeast")]
    [InlineData("The fbi raided it.", 1, "T-10.2", "F B I")]
    [InlineData("It is Cork and/or Kerry.", 3, "T-10.7", "and or")]
    [InlineData("The GLORP rules.", 1, "T-10.default", "")]
    [InlineData("Take Hwy 99 now.", 1, "T-10.6", "Highway")]
    [InlineData("Mr alone is fine.", 0, "T-10.6", "Mister")]
    [InlineData("It was Fri Dec 11 then.", 2, "T-10.6", "Friday")]
    [InlineData("See Vol. IV now.", 1, "T-10.6", "Volume")]
    [InlineData("Mr. W. had left.", 2, "T-10.8", "W")]
    [InlineData("The mean \u00B5 is 5.", 2, "T-12.9", "mu")]
    [InlineData("Serve HTTP/2 now.", 1, "T-10.7", "H T T P two")]
    [InlineData("No. I don't know.", 0, "T-10.6", "")]
    [InlineData("No. 5 is here.", 0, "T-10.6", "number")]
    [InlineData("Pour Oil No. II around.", 2, "T-10.6", "number")]
    [InlineData("Open page vi now.", 2, "T-09.3", "six")]
    [InlineData("Item iv is done.", 1, "T-09.3", "four")]
    [InlineData("See p. xxiv now.", 1, "T-10.6", "page")]
    [InlineData("See p. xxiv now.", 3, "T-09.3", "twenty four")]
    [InlineData("DR. JONES WILL SEE YOU.", 0, "T-10.6", "DOCTOR")]
    [InlineData("WE ARRIVED AT NINE AM SHARP.", 4, "T-10.8", "A M")]
    [InlineData("The fire is 12 mi N of the highway.", 5, "T-10.6", "north")]
    [InlineData("A wind from the S at 5 mph.", 4, "T-10.6", "south")]
    [InlineData("She lives in the N.W. corner.", 4, "T-10.6", "northwest")]
    [InlineData("Mr. N.W. Ayer wrote.", 2, "T-10.8", "N W")]
    [InlineData("M 6.4 - Fiji region", 0, "T-10.6", "Magnitude")]
    [InlineData("Run dotnet test now.", 1, "T-10.7", "dot net")]
    [InlineData("Wrote www on the board.", 1, "T-10.8", "W W W")]
    [InlineData("Lat. 9 N, long. 113 W.", 0, "T-10.6", "Latitude")]
    [InlineData("Ch. IV and Pt. II are due.", 4, "T-10.6", "Part")]
    [InlineData("GAITHERSBURG, Md. says so.", 2, "T-10.6", "Maryland")]
    [InlineData("Prices are quoted per kg today.", 4, "T-10.5", "kilogram")]
    [InlineData("Weights are listed in kg today.", 4, "T-10.5", "kilograms")]
    [InlineData("The kg and the lb differ.", 1, "T-10.5", "kilogram")]
    [InlineData("The kg and the lb differ.", 4, "T-10.5", "pound")]
    [InlineData("Choose A OR B today.", 2, "T-10.1", "")]
    [InlineData("Choose tea OR coffee today.", 2, "T-10.1", "")]
    [InlineData("It was born IN May.", 3, "T-10.default", "")]
    [InlineData(".SATURDAY NIGHT...Partly cloudy.", 1, "T-10.11", "")]
    [InlineData("Thanks, hon. See you.", 2, "T-10.default", "")]
    [InlineData("The hon. member spoke.", 1, "T-10.6", "honorable")]
    [InlineData("Convert the JPEGs now.", 2, "T-10.8", "jay-pegs")]
    [InlineData("The DIM switch lowers the lights.", 1, "T-10.7", "")]
    [InlineData("The VIX jumped on Monday.", 1, "T-10.7", "")]
    public void WordGroups_AbbreviationOrWordRules_Word_IsExpandedSpelledOrLeft(string text, int index, string rule, string spoken)
    {
        // Act
        var reading = DecisionTable.AbbreviationOrWord(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(spoken, Spoken(reading));
    }

    /// <summary>Proves an abbreviation absorbs its period and carries the role that decides the sentence break (T-10, R37).</summary>
    /// <param name="text">The text.</param>
    /// <param name="role">The expected role.</param>
    /// <param name="pieces">The expected number of pieces the reading covers.</param>
    [Theory]
    [InlineData("Dr. Smith lives here.", "Prefix", 2)]
    [InlineData("Main St. is long.", "Suffix", 2)]
    [InlineData("It is etc. here.", "Free", 2)]
    [InlineData("Maple Dr. He likes it.", "Suffix", 2)]
    public void WordGroups_AbbreviationOrWordRules_AbbreviationWithPeriod_CarriesRoleAndPeriodEnd(string text, string role, int pieces)
    {
        // Arrange: the abbreviation is the word before the period
        var cue = Create(text);
        var index = Enumerable.Range(0, cue.Count).First(i => cue[i].End < text.Length && text[cue[i].End] == '.');

        // Act
        var reading = DecisionTable.AbbreviationOrWord(cue, index);

        // Assert
        Assert.Equal(Enum.Parse<AbbreviationRole>(role), reading.Role);
        Assert.Equal(pieces, reading.Pieces);
        Assert.Equal(cue[index + 1].End, reading.PeriodEnd);
    }

    /// <summary>
    ///     Proves a capital letter beside a word, or after an unlisted capital run, is spoken as the letter apart with a silent hyphen (T-11.5, R52).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("Her Division-P team.", 1, "P")]
    [InlineData("The recorded S-wave timings.", 2, "S")]
    [InlineData("A Class-A regimen.", 1, "A")]
    [InlineData("Both of DRM-Q's trials failed.", 2, "D R M Q's")]
    [InlineData("Both of DRM-Q agreed it was fit.", 2, "D R M Q")]
    [InlineData("Switch to Plan-B now.", 2, "B")]
    public void WordGroups_HyphensRules_LetterNextToAWord_IsSpelledApartAsAnInitialism(string text, int index, string spoken)
    {
        // Act
        var reading = DecisionTable.Hyphens(Create(text), index);

        // Assert: the letters are spoken as spelled spans and the hyphen is silent
        Assert.Equal("T-11.5", reading.RuleId);
        Assert.Equal(spoken, Spoken(reading));
        Assert.All(reading.Spans!, span => Assert.Equal(NormalizationKind.Initialism, span.Kind));
    }

    /// <summary>Proves hyphens are silent next to a changed part, say "dash" between digit groups and stay in a compound word (T-11).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="rule">The expected rule.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("See pre-SCP-035 now.", 1, "T-11.5", "S C P zero three five")]
    [InlineData("See SCP-049-2 now.", 1, "T-11.1", "S C P zero four nine dash two")]
    [InlineData("The pre-COVID-19 era.", 1, "T-11.5", "nineteen")]
    [InlineData("The AR-II rifle.", 1, "T-11.5", "A R two")]
    [InlineData("The T-SQL part.", 1, "T-11.5", "T S Q L")]
    [InlineData("The prefix COVID- is common.", 2, "T-11.5", "")]
    [InlineData("A well-known fact.", 1, "T-11.6", "")]
    [InlineData("He wore a T-shirt today.", 3, "T-11.6", "")]
    [InlineData("The X-rays were clear.", 1, "T-11.6", "")]
    [InlineData("The Piper LibriTTS-R voice.", 2, "T-11.6", "")]
    [InlineData("Sort the A-Z list.", 2, "T-11.5", "A to Z")]
    [InlineData("Wait -- stop.", 1, "T-11.3", "\u2014")]
    [InlineData("Run git checkout -- file.txt now.", 3, "T-11.3", "dash dash")]
    [InlineData("Use `git diff -- src` now.", 3, "T-11.3", "dash dash")]
    [InlineData("Type (--) for it.", 2, "T-11.3", "dash dash")]
    [InlineData("It rose in mid-1990s.", 3, "T-11.5", "nineteen nineties")]
    [InlineData("Ships win-x64 builds.", 1, "T-11.5", "X sixty four")]
    [InlineData("Open Mon-Fri only.", 1, "T-11.5", "Monday through Friday")]
    [InlineData("Note the AR-II's range.", 2, "T-11.5", "A R two's")]
    [InlineData("Pass speech-cli now.", 1, "T-11.5", "C L I")]
    [InlineData("It was pre-WW2 era.", 2, "T-11.5", "World War Two")]
    [InlineData("Use Epi-X today.", 1, "T-11.6", "")]
    [InlineData("See UTC-5 now.", 1, "T-11.5", "U T C minus five")]
    [InlineData("M 7.4 - 295 km ESE of Attu", 2, "T-11.default", "")]
    [InlineData("It was a WI-FI hub.", 3, "T-11.5", "WI-FI")]
    [InlineData("A POST-TROPICAL storm.", 1, "T-11.6", "")]
    [InlineData("Use state-of-the-art tools.", 1, "T-11.6", "")]
    [InlineData("My i7-12700K runs hot.", 1, "T-11.1", "i seven dash one two seven zero zero K")]
    [InlineData("Item o5-2 shipped.", 1, "T-11.1", "O five dash two")]
    public void WordGroups_HyphensRules_Hyphen_IsSilentDashedOrKept(string text, int index, string rule, string spoken)
    {
        // Act
        var reading = DecisionTable.Hyphens(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(spoken, Spoken(reading));
    }

    /// <summary>Proves symbols, hash signs, emoticons, bracketed marks and heading markers are spoken or dropped (T-12).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="rule">The expected rule.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("Tom & Jerry.", 1, "T-12.7", "and")]
    [InlineData("Item #5 ships.", 1, "T-12.1", "number five")]
    [InlineData("About ~10 minutes.", 1, "T-12.default", "about ten")]
    [InlineData("Follow #sunset today.", 1, "T-12.1", "hashtag sunset")]
    [InlineData("Add #include now.", 1, "T-12.1", "pound include")]
    [InlineData("That was fun :) soon.", 3, "T-12.3", "smiley")]
    [InlineData("Really (?!) yes.", 1, "T-12.4", "question mark|exclamation mark")]
    [InlineData("See [12] for details.", 1, "T-12.5", "reference|twelve|")]
    [InlineData("Force \u221D mass.", 1, "T-12.7", "is proportional to")]
    [InlineData("Tag #2024-goals today.", 1, "T-12.1", "hashtag twenty twenty four goals")]
    [InlineData("# Getting started", 0, "T-12.1", "")]
    [InlineData("Press the $ key now.", 2, "T-12.7", "dollar sign")]
    [InlineData("The $ sign is here.", 1, "T-12.7", "dollar")]
    [InlineData("See \u00A7\u00A7 5 now.", 1, "T-12.7", "sections")]
    [InlineData("The \u00A7 key is here.", 1, "T-12.7", "section sign")]
    [InlineData("Item \u2116 5 ships.", 1, "T-12.7", "Number")]
    [InlineData("In JS a === b now.", 3, "T-12.7", "equals equals equals")]
    public void WordGroups_MarksAndSymbolsRules_Mark_IsSpokenOrDropped(string text, int index, string rule, string spoken)
    {
        // Act
        var reading = DecisionTable.MarksAndSymbols(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(spoken, Spoken(reading));
    }

    /// <summary>Proves web addresses, paths, flags, code, tags, entities and markdown are read by their dialect (T-14).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="rule">The expected rule.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("Visit example.com.", 1, "T-14.2", "example dot com")]
    [InlineData("Write to a@b.co soon.", 2, "T-14.2", "a at b dot co")]
    [InlineData("Fetch https://example.com:8080/x now.", 1, "T-14.10", "|example dot com||slash x")]
    [InlineData("Fetch https://example.com/docs/ now.", 1, "T-14.10", "|example dot com slash docs|")]
    [InlineData("Edit src/Foo/Bar.cs now.", 1, "T-14.3", "source slash Foo slash Bar dot C S")]
    [InlineData("Pass --force only.", 1, "T-14.3", "dash dash force")]
    [InlineData("Write 0x10 now.", 1, "T-14.3", "hex one zero")]
    [InlineData("Edit the .env file.", 2, "T-14.3", "dot env")]
    [InlineData("Call foo_bar() now.", 1, "T-14.3", "foo underscore bar|")]
    [InlineData("Wrap <b> tags.", 1, "T-14.1", "B")]
    [InlineData("Tom &amp; Jerry.", 1, "T-14.4", "and")]
    [InlineData("Run `make` first.", 1, "T-14.4", "|")]
    [InlineData("He said C# rocks.", 2, "T-14.5", "C sharp")]
    [InlineData("Follow @NASA now.", 1, "T-14.5", "at NASA")]
    [InlineData("It is 6'2\" tall.", 2, "T-14.5", "six foot two")]
    [InlineData("A 5-km-long trail.", 1, "T-14.5", "five kilometer long")]
    [InlineData("A 12-year-old girl won.", 1, "T-14.5", "twelve year old")]
    [InlineData("Wait about.--It ends.", 1, "T-14.default", "")]
    [InlineData("The .TONIGHT...Clear sky.", 1, "T-14.default", "")]
    [InlineData("The .SAT...SW winds.", 1, "T-14.6", ".SATURDAY")]
    [InlineData("Use PM2.5 data.", 1, "T-14.5", "P M two point five")]
    [InlineData("The M6.0 quake.", 1, "T-14.5", "magnitude six point zero")]
    [InlineData("Run net10.0 now.", 1, "T-14.5", "net ten point zero")]
    [InlineData("Note that \u221A9 = 3.", 2, "T-14.5", "the square root of nine")]
    [InlineData("Solve x = \u00B1\u221A2 first.", 3, "T-14.5", "plus or minus square root of two")]
    [InlineData("Let \u2206t = 5 s.", 1, "T-14.5", "delta t")]
    [InlineData("The \u00A712 clause.", 1, "T-14.5", "section twelve")]
    [InlineData("Open Mon\u2013Fri only.", 1, "T-14.5", "Monday through Friday")]
    [InlineData("Ping http://127.0.0.1/ now.", 1, "T-14.10", "|one two seven dot zero dot zero dot one|")]
    [InlineData("Mail INFO@EXAMPLE.COM now.", 1, "T-14.2", "INFO at EXAMPLE dot COM")]
    [InlineData("Mail a..b@example.com now.", 1, "T-14.2", "a dot dot b at example dot com")]
    [InlineData("Use .NET 8 now.", 1, "T-14.3", "dot net")]
    [InlineData("Brand\u2122 rocks.", 0, "T-14.5", "Brand trademark")]
    [InlineData("Read 804(2) now.", 1, "T-14.3", "eight oh four two|")]
    [InlineData("Try 1.2.3-rc1 now.", 1, "T-14.5", "one point two point three R C one")]
    [InlineData("Use `--force` sparingly.", 1, "T-14.3", "|dash dash force|")]
    [InlineData("A 3-D-printed part.", 1, "T-14.5", "three D printed")]
    [InlineData("Open Mon.-Fri. after six.", 1, "T-14.6", "Monday through Friday")]
    [InlineData("Mr.Smith arrived.", 0, "T-14.2", "Mister Smith")]
    [InlineData("Use UTC(NIST) time.", 1, "T-14.3", "U T C (N I S T)|")]
    [InlineData("She flew from St.Louis to Denver.", 3, "T-14.2", "Saint Louis")]
    public void WordGroups_DialectRules_Piece_IsReadByItsDialect(string text, int index, string rule, string spoken)
    {
        // Act
        var reading = DecisionTable.Dialect(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(spoken, Spoken(reading));
    }

    /// <summary>Proves an apostrophe s is a decade plural, a year or number possessive, an initialism possessive or a plural (T-16).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="rule">The expected rule.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("The CEO's office.", 1, "T-16.4", "C E O's")]
    [InlineData("A 1989's hit.", 1, "T-16.2", "nineteen eighty nine's")]
    [InlineData("In the 90's it was.", 2, "T-16.1", "nineties")]
    [InlineData("The 747's wings.", 1, "T-16.3", "seven forty seven's")]
    [InlineData("See NASA's plan.", 1, "T-16.default", "")]
    [InlineData("See Henry VIII's wives.", 2, "T-16.4", "the eighth's")]
    [InlineData("We burned two CD's.", 3, "T-16.default", "C Ds")]
    [InlineData("Roll two 3's in a row.", 2, "T-16.default", "threes")]
    [InlineData("See No. 1's house.", 3, "T-16.default", "one's")]
    [InlineData("From NIST's Internet Time Service.", 1, "T-16.4", "N I S T's")]
    [InlineData("In EPA's 2016 finding.", 1, "T-16.4", "E P A's")]
    public void WordGroups_ApostropheSRules_Piece_IsPluralOrPossessive(string text, int index, string rule, string spoken)
    {
        // Act
        var reading = DecisionTable.ApostropheS(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(spoken, Spoken(reading));
    }

    /// <summary>Proves a letter-digit token is a formula, a listed name or an identifier with its parts read (T-17).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the token.</param>
    /// <param name="rule">The expected rule.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("Water is H2O.", 2, "T-17.1", "H two O")]
    [InlineData("Print on A4 paper.", 2, "T-17.default", "A four")]
    [InlineData("He bought an RTX4090 card.", 3, "T-17.default", "R T X forty ninety")]
    [InlineData("An MP3 file.", 1, "T-17.default", "M P three")]
    [InlineData("The WW2 veterans.", 1, "T-10.7", "World War Two")]
    [InlineData("In the '90s it was.", 2, "T-16.1", "nineties")]
    [InlineData("The B12's label.", 1, "T-17.default", "B twelve's")]
    [InlineData("The WWw2 veterans.", 1, "T-17.default", "W W W two")]
    [InlineData("Mp3 files are small.", 0, "T-17.default", "M P three")]
    [InlineData("It ships as fp16 today.", 3, "T-17.default", "F P sixteen")]
    [InlineData("I H8 meetings.", 1, "T-10.3", "hate")]
    [InlineData("He writes l33t online.", 2, "T-10.3", "leet")]
    public void WordGroups_LetterDigitRules_Token_IsFormulaNameOrIdentifier(string text, int index, string rule, string spoken)
    {
        // Act
        var reading = DecisionTable.LetterDigit(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(spoken, Spoken(reading));
    }

    /// <summary>Proves a camel or Pascal case word is a listed name or split into known words, acronyms and spelled pieces (T-18).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the word.</param>
    /// <param name="rule">The expected rule.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("Call getUserId now.", 1, "T-18.3", "get User I D")]
    [InlineData("Use StreamReader now.", 1, "T-18.3", "Stream Reader")]
    [InlineData("Use McEnery now.", 1, "T-18.default", "")]
    [InlineData("Use iPhones now.", 1, "T-18.default", "")]
    [InlineData("Use macOS here.", 1, "T-18.1", "mac O S")]
    [InlineData("The msADV flag.", 1, "T-18.default", "M S A D V")]
    [InlineData("Use iPhone now.", 1, "T-18.default", "")]
    public void WordGroups_CamelCaseRules_Word_IsSplitOrListed(string text, int index, string rule, string spoken)
    {
        // Act
        var reading = DecisionTable.CamelCase(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(spoken, Spoken(reading));
    }

    /// <summary>Proves the Roman numeral parser accepts only the canonical form of a numeral from 1 to 3999.</summary>
    /// <param name="letters">The letters.</param>
    /// <param name="value">The expected value, or 0 for no numeral.</param>
    [Theory]
    [InlineData("XIV", 14)]
    [InlineData("xlii", 42)]
    [InlineData("CDXL", 440)]
    [InlineData("MMXXIV", 2024)]
    [InlineData("IIII", 0)]
    [InlineData("VX", 0)]
    [InlineData("IC", 0)]
    [InlineData("MMMM", 0)]
    [InlineData("ABC", 0)]
    public void WordGroups_TryRoman_Letters_AcceptsOnlyTheCanonicalNumeral(string letters, int value)
    {
        // Act
        var valid = WordReadings.TryRoman(letters, out var parsed);

        // Assert
        Assert.Equal(value > 0, valid);
        Assert.Equal(value, parsed);
    }

    /// <summary>Proves the span of a web address with a port is cut at the colon of the port (the colon of the scheme is part of the address): the part before it and the part after it become spans of their own with their own words, and the colon stays outside every span.</summary>
    [Fact]
    public void DialectReadings_SplitAtBarriers_WebAddress_IsCutAtTheColon()
    {
        // Arrange
        const string address = "https://example.com:8080/x";
        var view = $"See {address} now.";
        var data = NormalizationData.Default;
        var span = new ReadSpan(4, address.Length, DialectReadings.CodeWords(data, address, SeparatorDialect.Url), NormalizationKind.Symbol);

        // Act
        var parts = DialectReadings.SplitAtBarriers(data, view, span);

        // Assert
        Assert.NotNull(parts);
        Assert.Equal(2, parts.Count);
        Assert.Equal((4, 19, "H T T P S colon slash slash example dot com"), (parts[0].Start, parts[0].Length, parts[0].Spoken));
        Assert.Equal((24, 6, "eighty eighty slash x"), (parts[1].Start, parts[1].Length, parts[1].Spoken));
    }

    /// <summary>Proves a code-like span that holds no barrier comes back as one span with the words it had.</summary>
    [Fact]
    public void DialectReadings_SplitAtBarriers_SpanWithoutABarrier_IsReturnedWhole()
    {
        // Arrange
        const string address = "example.com";
        var data = NormalizationData.Default;
        var span = new ReadSpan(0, address.Length, DialectReadings.CodeWords(data, address, SeparatorDialect.Url), NormalizationKind.Symbol);

        // Act
        var parts = DialectReadings.SplitAtBarriers(data, address, span);

        // Assert
        Assert.NotNull(parts);
        Assert.Equal(new[] { span }, parts);
    }

    /// <summary>Proves a span whose words are not those of a code-like token cannot be cut, so the result is <see langword="null"/>.</summary>
    [Fact]
    public void DialectReadings_SplitAtBarriers_WordsOfAnotherReading_ReturnsNull()
    {
        // Arrange
        var span = new ReadSpan(0, 11, "something else", NormalizationKind.Symbol);

        // Act
        var parts = DialectReadings.SplitAtBarriers(NormalizationData.Default, "example.com", span);

        // Assert
        Assert.Null(parts);
    }

    /// <summary>Proves a slash pair of switch-state words in capitals is read as the words, and the same words alone, the conjunction and the state codes keep their reading (R53).</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The spoken text.</param>
    [Theory]
    [InlineData("1 lever labeled ON/OFF.", "One lever labeled ON slash OFF.")]
    [InlineData("Set the valve to OPEN/CLOSED, then HIGH/LOW.", "Set the valve to OPEN slash CLOSED, then HIGH slash LOW.")]
    [InlineData("Press START/STOP, then UP/DOWN.", "Press START slash STOP, then UP slash DOWN.")]
    [InlineData("Mark it ON.", "Mark it ON.")]
    [InlineData("Press ON/EXIT now.", "Press O N slash EXIT now.")]
    [InlineData("Choose tea OR coffee, then walk IN or OUT.", "Choose tea OR coffee, then walk IN or OUT.")]
    [InlineData("We visited Portland, OR; Indianapolis, IN and Toronto, ON.", "We visited Portland, Oregon; Indianapolis, Indiana and Toronto, Ontario.")]
    [InlineData("Flip the on/off switch and tick Yes/No.", "Flip the on or off switch and tick Yes or No.")]
    public void WordGroups_Normalize_SwitchStatePair_IsReadAsWordsAndNeverSpelled(string text, string expected)
    {
        // Act
        var spoken = NormalizationHarness.NormalizeWith(TextNormalizer.Default, text).ApplySpokenForms();
        var spokenWithTrailingSpace = NormalizationHarness.NormalizeWith(TextNormalizer.Default, text + " ").ApplySpokenForms();

        // Assert
        Assert.Equal(expected, spoken);
        Assert.Equal(expected, spokenWithTrailingSpace.TrimEnd());
    }

    /// <summary>Proves the plural of an initialism that ends in S or X takes es as the plural of the letter name, and the plain s plural and a word acronym are unchanged (R53, R31).</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The spoken text.</param>
    [Theory]
    [InlineData("Remove one OS from the OSes.", "Remove one O S from the O Esses.")]
    [InlineData("Six PBXes and two PCs.", "Six P B Exes and two P Cs.")]
    [InlineData("The BIOSes and the NASAs ran.", "The BIOSes and the NASAs ran.")]
    [InlineData("The Oses ran.", "The Oses ran.")]
    public void WordGroups_Normalize_PluralInitialismWithEs_IsTheLettersAndTheLetterNamePlural(string text, string expected)
    {
        // Act
        var spoken = NormalizationHarness.NormalizeWith(TextNormalizer.Default, " " + text).ApplySpokenForms();

        // Assert
        Assert.Equal(" " + expected, spoken);
    }

    /// <summary>Proves a state code after a capitalized place name and a comma is the state whatever follows it, and ordinary or and OK are not (T-10.6, owner listening finding L131-01).</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The spoken text.</param>
    [Theory]
    [InlineData("Ms. Lee lives on St. Mary St. in Portland, OR; Henry VIII wrote Chapter XIV.", "Miz Lee lives on Saint Mary Street in Portland, Oregon; Henry the eighth wrote Chapter fourteen.")]
    [InlineData("He moved to Portland, OR; she stayed in Salem.", "He moved to Portland, Oregon; she stayed in Salem.")]
    [InlineData("He moved to Portland, OR.", "He moved to Portland, Oregon.")]
    [InlineData("Portland, OR, and Seattle, WA, were hit.", "Portland, Oregon, and Seattle, Washington, were hit.")]
    [InlineData("The trip (Portland, OR) was long.", "The trip (Portland, Oregon) was long.")]
    [InlineData("They arrived from Portland, OR in 2019.", "They arrived from Portland, Oregon in twenty nineteen.")]
    [InlineData("Portland, OR in 2019 was wet.", "Portland, Oregon in twenty nineteen was wet.")]
    [InlineData("Do you want tea or coffee?", "Do you want tea or coffee?")]
    [InlineData("We left Portland, or maybe Salem.", "We left Portland, or maybe Salem.")]
    [InlineData("Tea or coffee; Henry VIII wrote it.", "Tea or coffee; Henry the eighth wrote it.")]
    [InlineData("Sure, OK, let us go.", "Sure, okay, let us go.")]
    public void WordGroups_Normalize_StateCodeAfterACityAndComma_IsTheStateWhateverFollows(string text, string expected)
    {
        // Act
        var spoken = NormalizationHarness.NormalizeWith(TextNormalizer.Default, text).ApplySpokenForms();

        // Assert
        Assert.Equal(expected, spoken);
    }
}
