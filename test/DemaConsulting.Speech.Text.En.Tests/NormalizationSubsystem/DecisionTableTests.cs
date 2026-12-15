using System.Globalization;
using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="DecisionTable"/>: the routing of a piece shape to its group of rules, the numeric date test T-00,
///     the digit-group rules T-01 to T-04 (with the identifier reading T-02) and the default of every group not written yet, which
///     leaves the text as written.
/// </summary>
public sealed class DecisionTableTests
{
    /// <summary>Creates a context over the pieces of a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="dayFirst">Whether the culture's date order is day first.</param>
    /// <returns>The context.</returns>
    private static CueContext Create(string text, bool dayFirst = false)
    {
        var pieces = SpanClassifier.Classify(text, CancellationToken.None);
        var starts = new bool[pieces.Count];
        if (starts.Length > 0)
        {
            starts[0] = true;
        }

        return new CueContext(NormalizationData.Default, text, pieces, starts, dayFirst ? DateFieldOrder.DayFirst : DateFieldOrder.MonthFirst);
    }

    /// <summary>Proves each shape of piece is routed to the group of the decision table that applies to it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="expected">The group number, or -1 for a piece no group claims.</param>
    [Theory]
    [InlineData("in 1066", 1, 1)]
    [InlineData("12", 0, 15)]
    [InlineData("-1234", 0, 15)]
    [InlineData("$5", 0, 15)]
    [InlineData("50%", 0, 15)]
    [InlineData("1,234", 0, 15)]
    [InlineData("1st", 0, 15)]
    [InlineData("3.14", 0, 3)]
    [InlineData("9-5", 0, 4)]
    [InlineData("3/4", 0, 5)]
    [InlineData("5:30", 0, 6)]
    [InlineData("4x4", 0, 7)]
    [InlineData("3e-4", 0, 7)]
    [InlineData("10^100", 0, 7)]
    [InlineData("5kg", 0, 8)]
    [InlineData("IV", 0, 9)]
    [InlineData("Dr", 0, 10)]
    [InlineData("FBI", 0, 10)]
    [InlineData("e.g", 0, 10)]
    [InlineData("he/she", 0, 10)]
    [InlineData("well-known", 0, 11)]
    [InlineData("--", 0, 11)]
    [InlineData("&&", 0, 12)]
    [InlineData(":)", 0, 12)]
    [InlineData("#sunset", 0, 12)]
    [InlineData("#5", 0, 12)]
    [InlineData("~10", 0, 12)]
    [InlineData("(5)", 0, 12)]
    [InlineData("May 5", 0, 13)]
    [InlineData("apples 5", 0, 10)]
    [InlineData("https://a.example", 0, 14)]
    [InlineData("parse_input", 0, 14)]
    [InlineData("CEO's", 0, 16)]
    [InlineData("1989's", 0, 16)]
    [InlineData("H2O", 0, 17)]
    [InlineData("getUserId", 0, 18)]
    [InlineData("5,", 1, -1)]
    public void DecisionTable_GroupOf_PieceShape_IsRoutedToItsGroup(string text, int index, int expected)
    {
        // Arrange
        var cue = Create(text);

        // Act
        var group = DecisionTable.GroupOf(cue, index);

        // Assert
        Assert.Equal(expected, group);
    }

    /// <summary>Proves the numeric date test: the order, the rule that decided, the idea and the spoken words (T-00, R3, R4, Q32).</summary>
    /// <param name="text">The three digit groups.</param>
    /// <param name="dayFirst">Whether the culture's order is day first.</param>
    /// <param name="rule">The expected rule id.</param>
    /// <param name="idea">The expected idea id.</param>
    /// <param name="spoken">The expected words; empty when the test says "not a date".</param>
    [Theory]
    [InlineData("07/12/2026", false, "T-00.2", "I-25", "July twelfth twenty twenty six")]
    [InlineData("07/12/2026", true, "T-00.2", "I-25", "the seventh of December twenty twenty six")]
    [InlineData("12-25-2024", false, "T-00.2", "I-25", "December twenty fifth twenty twenty four")]
    [InlineData("2026-12-07", false, "T-00.1", "I-25", "December seventh twenty twenty six")]
    [InlineData("2026/12/07", true, "T-00.1", "I-25", "December seventh twenty twenty six")]
    [InlineData("12.25.2024", false, "T-00.3", "I-25", "December twenty fifth twenty twenty four")]
    [InlineData("25/12/2024", false, "T-00.3", "I-25", "the twenty fifth of December twenty twenty four")]
    [InlineData("2/30/2026", false, "T-00.2", "I-25", "February thirtieth twenty twenty six")]
    [InlineData("07.12.2026", false, "T-00.2", "I-25", "the seventh of December twenty twenty six")]
    [InlineData("07.12.26", false, "T-00.2", "I-25", "the seventh of December twenty six")]
    [InlineData("7/12/26", false, "T-00.2", "I-25", "July twelfth twenty six")]
    [InlineData("13/13/2024", false, "T-00.5", "I-66", "thirteen slash thirteen slash twenty twenty four")]
    [InlineData("2024-13-01", false, "T-00.5", "I-66", "twenty twenty four dash thirteen dash zero one")]
    [InlineData("2026.12.07", false, "T-00.4", "I-25", "")]
    [InlineData("0999-01-01", false, "T-00.4", "I-25", "")]
    [InlineData("-12/25/2024", false, "T-00.4", "I-25", "")]
    [InlineData("5/6", false, "T-00.4", "I-25", "")]
    public void DecisionTable_NumericDate_ThreeGroups_FollowTheOrderRule(string text, bool dayFirst, string rule, string idea, string spoken)
    {
        // Arrange
        var cue = Create(text, dayFirst);

        // Act
        var reading = DecisionTable.NumericDate(cue, 0);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(idea, reading.IdeaId);
        if (spoken.Length == 0)
        {
            Assert.False(reading.Changes);
            return;
        }

        var span = Assert.Single(reading.Spans!);
        Assert.Equal(spoken, span.Spoken);
        Assert.Equal(0, span.Start);
        Assert.Equal(text.Length, span.Length);
        Assert.Equal(rule == "T-00.5" ? "Number" : "DateTime", span.Kind.ToString());
    }

    /// <summary>Proves a group of more than 15 digits is left as written and counted as a fallback instead of throwing.</summary>
    [Fact]
    public void DecisionTable_NumericDate_GroupBeyondTheCardinalLimit_IsAFallback()
    {
        // Arrange
        var cue = Create("12345678901234567/1/2024");

        // Act
        var reading = DecisionTable.NumericDate(cue, 0);

        // Assert
        Assert.False(reading.Changes);
        Assert.True(reading.Fallback);
        Assert.Equal("T-00.5", reading.RuleId);
    }

    /// <summary>Proves the date test is reached from the dotted, dashed and slashed groups, and that a dotted year-first shape or a short dotted triple is a version that the date test never reads (T-03.6).</summary>
    [Fact]
    public void DecisionTable_Decide_DateShapedGroups_ReachTheDateTest()
    {
        // Act
        var slash = DecisionTable.Decide(Create("07/12/2026"), 0);
        var dashed = DecisionTable.Decide(Create("2026-12-07"), 0);
        var dotted = DecisionTable.Decide(Create("07.12.2026"), 0);
        var version = DecisionTable.Decide(Create("2026.12.07"), 0);
        var shortTriple = DecisionTable.Decide(Create("1.2.30"), 0);

        // Assert
        Assert.Equal(["T-00.2", "T-00.1", "T-00.2"], new[] { slash.RuleId, dashed.RuleId, dotted.RuleId });
        Assert.All(new[] { slash, dashed, dotted }, reading => Assert.True(reading.Changes));
        Assert.Equal("T-03.6", version.RuleId);
        Assert.Equal("T-03.6", shortTriple.RuleId);
        Assert.Equal("twenty twenty six point twelve point zero seven", Assert.Single(version.Spans!).Spoken);
        Assert.Equal("one point two point thirty", Assert.Single(shortTriple.Spans!).Spoken);
    }

    /// <summary>Proves a piece no group claims (plain punctuation) is left as written (idea I-08).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="rule">The expected default rule id.</param>
    [Theory]
    [InlineData("5,", 1, "T-10.default")]
    public void DecisionTable_Decide_PlainPunctuation_LeavesTheTextAsWritten(string text, int index, string rule)
    {
        // Act
        var reading = DecisionTable.Decide(Create(text), index);

        // Assert
        Assert.False(reading.Changes);
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal("I-08", reading.IdeaId);
        Assert.Equal(1, reading.Pieces);
    }

    /// <summary>Speaks a text through the new engine over the real tokenizer's tokens.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with every span replaced by its spoken words.</returns>
    private static string Speak(string text) => NormalizationHarness.NormalizeWith(TextNormalizer.Default, text).ApplySpokenForms();

    /// <summary>Proves a bare group of three or more digits is read by the rules of T-01 and T-02: identifier, value, military time, year (rows of the labeled corpus).</summary>
    /// <param name="text">The input.</param>
    /// <param name="expected">The labeled spoken text.</param>
    [Theory]
    [InlineData("I saw 1500 in the notes.", "I saw fifteen hundred in the notes.")]
    [InlineData("He pointed at 2024 again.", "He pointed at two thousand twenty four again.")]
    [InlineData("The box was labeled 1000 on the side.", "The box was labeled one thousand on the side.")]
    [InlineData("The label says 12345 near the door.", "The label says twelve thousand three hundred forty five near the door.")]
    [InlineData("He pointed at 0123 again.", "He pointed at zero one two three again.")]
    [InlineData("He pointed at 1234567890123456 again.", "He pointed at one two three four five six seven eight nine oh one two three four five six again.")]
    [InlineData("We moved here in 1999.", "We moved here in nineteen ninety nine.")]
    [InlineData("The house was built about 1999.", "The house was built about nineteen ninety nine.")]
    [InlineData("It was approximately 1850.", "It was approximately one thousand eight hundred fifty.")]
    [InlineData("About 1500 people came.", "About fifteen hundred people came.")]
    [InlineData("Over 1999 voters showed up.", "Over one thousand nine hundred ninety nine voters showed up.")]
    [InlineData("2134 apples were sold last week.", "Two thousand one hundred thirty four apples were sold last week.")]
    [InlineData("The code is 2134.", "The code is two one three four.")]
    [InlineData("Room 1100 is at the end of the hall.", "Room eleven hundred is at the end of the hall.")]
    [InlineData("Call 911 right now.", "Call nine one one right now.")]
    [InlineData("Highway 101 follows the coast for miles.", "Highway one oh one follows the coast for miles.")]
    [InlineData("Form 1040 is due in April and Form 1099 in January.", "Form ten forty is due in April and Form ten ninety nine in January.")]
    [InlineData("The server runs Windows Server 2022 and Office 2019.", "The server runs Windows Server twenty twenty two and Office twenty nineteen.")]
    [InlineData("The meeting begins at 0800 hours at the main gate.", "The meeting begins at zero eight hundred hours at the main gate.")]
    [InlineData("Lunch is at 1530 hours, no later.", "Lunch is at fifteen thirty hours, no later.")]
    [InlineData("Stamped 20261211 on the label.", "Stamped December eleventh twenty twenty six on the label.")]
    [InlineData("The label says 2024-12-25 near the door.", "The label says December twenty fifth twenty twenty four near the door.")]
    [InlineData("The label says 2024-13-01 near the door.", "The label says twenty twenty four dash thirteen dash zero one near the door.")]
    [InlineData("Part number 2024-2020 is on back-order.", "Part number two oh two four dash twenty twenty is on back-order.")]
    [InlineData("Invoice 5495-22 is overdue.", "Invoice five four nine five dash twenty two is overdue.")]
    [InlineData("The label says 049-2 near the door.", "The label says zero four nine dash two near the door.")]
    [InlineData("Dial 555-123-4567 to reach the office.", "Dial five five five, one two three, four five six seven to reach the office.")]
    [InlineData("She wrote 555-0147 on the sign.", "She wrote five five five, oh one four seven on the sign.")]
    [InlineData("I saw 1-800-555-1234 in the notes.", "I saw one eight hundred, five five five, one two three four in the notes.")]
    [InlineData("She wrote 123-45-6789 on the sign.", "She wrote one two three, four five, six seven eight nine on the sign.")]
    [InlineData("The label says 62704-1234 near the door.", "The label says six two seven oh four dash one two three four near the door.")]
    [InlineData("Do steps 1\u20132\u20133 in order.", "Do steps one, two, three in order.")]
    [InlineData("She won 4-2.", "She won four to two.")]
    [InlineData("Read pages 5-10 today.", "Read pages five through ten today.")]
    [InlineData("He pointed at 5-10 again.", "He pointed at five to ten again.")]
    [InlineData("She wrote 102-98 on the sign.", "She wrote one hundred two to ninety eight on the sign.")]
    [InlineData("The label says 1995-97 near the door.", "The label says nineteen ninety five to ninety seven near the door.")]
    [InlineData("She wrote 1990\u20132000 on the sign.", "She wrote nineteen ninety to two thousand on the sign.")]
    [InlineData("Between 1914-1917 it ended.", "Between nineteen fourteen and nineteen seventeen it ended.")]
    [InlineData("The festival is June 5-7 downtown.", "The festival is June fifth through seventh downtown.")]
    [InlineData("January 1st – 14th, 2012: x", "January first through fourteenth, twenty twelve: x")]
    [InlineData("It was December 26-29th, 2011.", "It was December twenty sixth through twenty ninth, twenty eleven.")]
    [InlineData("The label says 1999-00 near the door.", "The label says one nine nine nine dash zero zero near the door.")]
    [InlineData("I saw -3.5 in the notes.", "I saw minus three point five in the notes.")]
    [InlineData("She wrote .5 on the sign.", "She wrote zero point five on the sign.")]
    [InlineData("The label says 3.14159 near the door.", "The label says three point one four one five nine near the door.")]
    [InlineData("The value was 00.5 on the log.", "The value was zero zero point five on the log.")]
    [InlineData("Pi is 3.14. Then 2.71 follows.", "Pi is three point one four. Then two point seven one follows.")]
    [InlineData("Version 1.2.3 and 1.2.30 and 1.2.10", "Version one point two point three and one point two point thirty and one point two point ten")]
    [InlineData("Install v1.2.3 or V2.0 now.", "Install version one point two point three or version two point zero now.")]
    [InlineData("The tag 1.2.3.1900 was reused.", "The tag one point two point three point nineteen hundred was reused.")]
    [InlineData("Section 3.1.2 covers the retry rules.", "Section three point one point two covers the retry rules.")]
    [InlineData("The tool needs 1.10 or later.", "The tool needs one point ten or later.")]
    [InlineData("He pointed at 192.168.0.1 again.", "He pointed at one nine two dot one six eight dot zero dot one again.")]
    [InlineData("The value 300.2.1.1 is out of range.", "The value three hundred dot two dot one dot one is out of range.")]
    [InlineData("Connect to the 1.10.2.3 host.", "Connect to the one dot ten dot two dot three host.")]
    [InlineData("Call 234.567.8901 now.", "Call two three four, five six seven, eight nine oh one now.")]
    [InlineData("Call +1.234.567.8901 now.", "Call plus one, two three four, five six seven, eight nine oh one now.")]
    [InlineData("On 07.12.26 or 7.8.25", "On the seventh of December twenty six or seven point eight point twenty five")]
    [InlineData("Code 07.12.2026.5 is reserved.", "Code zero seven dot twelve dot twenty twenty six dot five is reserved.")]
    [InlineData("Code 13.13.2026 is reserved.", "Code thirteen dot thirteen dot twenty twenty six is reserved.")]
    [InlineData("The ledger totals 1.234.567 entries in the European style.", "The ledger totals one million two hundred thirty four thousand five hundred sixty seven entries in the European style.")]
    [InlineData("He hit .300 for the season and led the team.", "He hit point three hundred for the season and led the team.")]
    [InlineData("The stadium seats 1 234 fans.", "The stadium seats one thousand two hundred thirty four fans.")]
    [InlineData("Her card number is 4111 1111 1111 1111.", "Her card number is four one one one, one one one one, one one one one, one one one one.")]
    [InlineData("The limit is 1_000_000 items.", "The limit is one million items.")]
    [InlineData("The log says 1/1/0999 in error.", "The log says January first zero nine nine nine in error.")]
    [InlineData("The field was blank, shown as 00/00/0000.", "The field was blank, shown as zero zero slash zero zero slash zero zero zero zero.")]
    [InlineData("The ratio was 0,123 in the table.", "The ratio was zero comma one two three in the table.")]
    [InlineData("The meter read 1.234,56 at noon.", "The meter read one point two three four comma five six at noon.")]
    [InlineData("She paid 8.45 for the ticket.", "She paid eight forty five for the ticket.")]
    [InlineData("The cutoff is 1730Z on Thursday.", "The cutoff is seventeen thirty Zulu on Thursday.")]
    [InlineData("Cook it for 1h30m, then let it rest.", "Cook it for one hour and thirty minutes, then let it rest.")]
    [InlineData("The sample contained 1.2\u00D710^6 cells.", "The sample contained one point two times ten to the sixth cells.")]
    [InlineData("Use 8.5x11 paper for the flyers.", "Use eight point five by eleven paper for the flyers.")]
    [InlineData("Set the bearing to 23\u00B030' and hold.", "Set the bearing to twenty three degrees thirty minutes and hold.")]
    [InlineData("The model is 5\u203210\u2033 tall.", "The model is five foot ten tall.")]
    [InlineData("Tolls run $5-$10 on that road.", "Tolls run five to ten dollars on that road.")]
    [InlineData("Pack 5kg-10kg per box.", "Pack five to ten kilograms per box.")]
    [InlineData("Mix sand and cement 3:1 by volume.", "Mix sand and cement three to one by volume.")]
    [InlineData("The archive for Dec 2026 is now online.", "The archive for December twenty twenty six is now online.")]
    [InlineData("It dropped to -5 C overnight and will reach 20 C by noon.", "It dropped to minus five degrees Celsius overnight and will reach twenty degrees Celsius by noon.")]
    [InlineData("Open file 033-D now.", "Open file zero three three D now.")]
    [InlineData("Order at 800-FLOWERS today.", "Order at eight hundred flowers today.")]
    [InlineData("It moves at .0018c now.", "It moves at point zero zero one eight C now.")]
    [InlineData("It moves at 0.5c and .5c now.", "It moves at zero point five C and point five C now.")]
    public void DecisionTable_Normalize_BareDigitGroup_FollowsTheT01Rules(string text, string expected)
    {
        // Act
        var spoken = Speak(text);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves the rule that decided and the idea that produced the words are recorded for a bare digit group (T-01, T-02).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="rule">The expected rule id.</param>
    /// <param name="idea">The expected idea id.</param>
    [Theory]
    [InlineData("I saw 1500 in the notes.", 2, "T-01.6", "I-61")]
    [InlineData("The label says 12345 near the door.", 3, "T-01.6", "I-59")]
    [InlineData("about 1500 people", 1, "T-01.2", "I-61")]
    [InlineData("Over 1999 voters showed up.", 1, "T-01.5", "I-59")]
    [InlineData("We moved here in 1999.", 4, "T-01.4", "I-62")]
    [InlineData("The meeting begins at 0800 hours at the main gate.", 4, "T-01.3", "I-26")]
    [InlineData("He pointed at 0123 again.", 3, "T-01.default", "I-60")]
    [InlineData("Call 911 right now.", 1, "T-01.1", "I-09")]
    [InlineData("Highway 101 follows the coast.", 1, "T-02.2", "I-61")]
    [InlineData("Room 1100 is at the end.", 1, "T-02.3", "I-61")]
    [InlineData("Flight 1234 landed.", 1, "T-02.4", "I-61")]
    [InlineData("He checked into room 1204 late.", 4, "T-02.default", "I-60")]
    [InlineData("Stamped 20261211 on the label.", 1, "T-04.1", "I-25")]
    public void DecisionTable_Decide_BareDigitGroup_RecordsTheRuleAndTheIdea(string text, int index, string rule, string idea)
    {
        // Act
        var reading = DecisionTable.Decide(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(idea, reading.IdeaId);
        Assert.True(reading.Changes);
        Assert.Equal(1, reading.Pieces);
    }

    /// <summary>Proves the identifier reading of T-02 for each of its rules, including T-02.1 that only a hyphenated piece reaches.</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="afterLetterCode">Whether a letter code precedes the digits.</param>
    /// <param name="expected">The expected words.</param>
    /// <param name="rule">The expected rule.</param>
    [Theory]
    [InlineData("128", false, "one twenty eight", "T-02.2")]
    [InlineData("305", false, "three oh five", "T-02.2")]
    [InlineData("200", false, "two hundred", "T-02.2")]
    [InlineData("007", false, "zero zero seven", "T-02.default")]
    [InlineData("1500", false, "fifteen hundred", "T-02.3")]
    [InlineData("3000", false, "three thousand", "T-02.3")]
    [InlineData("4090", false, "forty ninety", "T-02.4")]
    [InlineData("8446", false, "eight four four six", "T-02.default")]
    [InlineData("3007", false, "three zero zero seven", "T-02.default")]
    [InlineData("0100", false, "zero one zero zero", "T-02.default")]
    [InlineData("90210", false, "nine oh two one oh", "T-02.default")]
    [InlineData("2000", true, "two zero zero zero", "T-02.1")]
    [InlineData("111", true, "one eleven", "T-02.2")]
    public void DecisionTable_IdentifierDigits_ThreeOrMoreDigits_FollowsTheT02Rules(string digits, bool afterLetterCode, string expected, string rule)
    {
        // Act
        var (words, decidedBy) = TechnicalReadings.IdentifierDigits(digits, afterLetterCode);

        // Assert
        Assert.Equal(expected, words);
        Assert.Equal(rule, decidedBy);
    }

    /// <summary>Proves the number of a designation (R55): four digits with no leading zero and zeros in the hundreds and tens places are the cardinal (T-02.5), and every other number keeps the identifier reading.</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="expected">The expected words.</param>
    /// <param name="rule">The expected rule.</param>
    [Theory]
    [InlineData("5001", "five thousand one", "T-02.5")]
    [InlineData("3008", "three thousand eight", "T-02.5")]
    [InlineData("9001", "nine thousand one", "T-02.5")]
    [InlineData("1001", "one thousand one", "T-02.5")]
    [InlineData("9009", "nine thousand nine", "T-02.5")]
    [InlineData("2000", "two thousand", "T-02.3")]
    [InlineData("5010", "fifty ten", "T-02.4")]
    [InlineData("5100", "fifty one hundred", "T-02.3")]
    [InlineData("9999", "nine nine nine nine", "T-02.default")]
    [InlineData("0123", "zero one two three", "T-02.default")]
    [InlineData("1005", "one thousand five", "T-02.5")]
    [InlineData("1050", "ten fifty", "T-02.4")]
    [InlineData("128", "one twenty eight", "T-02.2")]
    [InlineData("173", "one seventy three", "T-02.2")]
    [InlineData("305", "three oh five", "T-02.2")]
    [InlineData("049", "zero four nine", "T-02.default")]
    [InlineData("007", "zero zero seven", "T-02.default")]
    [InlineData("50012", "five zero zero one two", "T-02.default")]
    public void DecisionTable_DesignationDigits_FourDigitsWithZeroHundredsAndTens_AreTheCardinal(string digits, string expected, string rule)
    {
        // Act
        var (words, decidedBy) = TechnicalReadings.DesignationDigits(digits);

        // Assert
        Assert.Equal(expected, words);
        Assert.Equal(rule, decidedBy);
    }

    /// <summary>Proves the cardinal of a designation follows a designation head and not a head of a fixed format: a PIN, a code, a port, an extension, a line, a page, a phone cue or a street number keep the identifier rules (R55).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <param name="spoken">The expected words.</param>
    /// <param name="rule">The expected rule.</param>
    [Theory]
    [InlineData("Ship Model 3007 today.", 2, "three thousand seven", "T-02.5")]
    [InlineData("The Room 305 is on the left.", 2, "three oh five", "T-02.2")]
    [InlineData("Take Route 128 around Boston.", 2, "one twenty eight", "T-02.2")]
    [InlineData("The gate code 1001 opens.", 3, "one zero zero one", "T-02.default")]
    [InlineData("Enter PIN 1001 now.", 2, "one zero zero one", "T-02.default")]
    [InlineData("Allow traffic on port 8001 only.", 4, "eight zero zero one", "T-02.default")]
    [InlineData("Dial extension 4001 and ask.", 2, "four zero zero one", "T-02.default")]
    [InlineData("See line 1001 now.", 2, "one zero zero one", "T-02.default")]
    [InlineData("See page 1001 now.", 2, "one zero zero one", "T-02.default")]
    [InlineData("Fly the Boeing 747 today.", 3, "seven forty seven", "T-02.2")]
    [InlineData("Call 555 now.", 1, "five fifty five", "T-02.2")]
    public void DecisionTable_Decide_ADesignationCue_ReadsThousandsAndAFixedFormatIsNot(string text, int index, string spoken, string rule)
    {
        // Act
        var reading = DecisionTable.Decide(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(spoken, Assert.Single(reading.Spans!).Spoken);
    }

    /// <summary>Proves the rule and idea recorded for a dotted group, including the clock time that a meridiem or an at makes (T-03.5).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the dotted piece.</param>
    /// <param name="rule">The expected rule id.</param>
    /// <param name="idea">The expected idea id.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("Version 1.2.3", 1, "T-03.1", "I-19", "one point two point three")]
    [InlineData("Section 3.2.1", 1, "T-03.2", "I-39", "three point two point one")]
    [InlineData("Call 234.567.8901", 1, "T-03.4", "I-21", "two three four, five six seven, eight nine oh one")]
    [InlineData("at 7.45", 1, "T-03.5", "I-26", "seven forty five")]
    [InlineData("at 2.52 million", 1, "T-03.9", "I-64", "two point five two")]
    [InlineData("2026.12.07", 0, "T-03.6", "I-19", "twenty twenty six point twelve point zero seven")]
    [InlineData("1.2.3.4", 0, "T-03.7", "I-20", "one dot two dot three dot four")]
    [InlineData("1.2.3.4.5", 0, "T-03.default", "I-19", "one point two point three point four point five")]
    [InlineData("3.14", 0, "T-03.9", "I-64", "three point one four")]
    [InlineData("Room 01-02", 1, "T-04.2", "I-22", "zero one dash zero two")]
    [InlineData("Call 555-1234", 1, "T-04.3", "I-21", "five five five, one two three four")]
    [InlineData("SSN 123-45-6789", 1, "T-04.4", "I-22", "one two three, four five, six seven eight nine")]
    [InlineData("steps 1-2-3-4", 1, "T-04.5", "I-34", "one, two, three, four")]
    [InlineData("won 4-2", 1, "T-04.6", "I-36", "four to two")]
    [InlineData("pages 5-10", 1, "T-04.7", "I-34", "five through ten")]
    [InlineData("Evaluate 9-5", 1, "T-04.8", "I-44", "nine minus five")]
    [InlineData("-5-3", 0, "T-04.9", "I-34", "minus five to three")]
    [InlineData("12-3456", 0, "T-04.default", "I-22", "twelve dash three four five six")]
    public void DecisionTable_Decide_DottedGroups_RecordTheRuleAndTheIdea(string text, int index, string rule, string idea, string spoken)
    {
        // Act
        var reading = DecisionTable.Decide(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(idea, reading.IdeaId);
        Assert.Equal(spoken, Assert.Single(reading.Spans!).Spoken);
    }

    /// <summary>Proves a prefix that no rule of T-03 or T-04 reads (a currency sign and a minus, a hash) leaves the text as written.</summary>
    /// <param name="text">The text.</param>
    /// <param name="rule">The expected default rule.</param>
    [Theory]
    [InlineData("-+0.99", "T-03.default")]
    [InlineData("+-5-10", "T-04.default")]
    public void DecisionTable_Decide_LongPrefix_LeavesTheTextAsWritten(string text, string rule)
    {
        // Act
        var reading = DecisionTable.Decide(Create(text), 0);

        // Assert
        Assert.False(reading.Changes);
        Assert.Equal(rule, reading.RuleId);
    }

    /// <summary>Proves a null context is rejected.</summary>
    [Fact]
    public void DecisionTable_Decide_NullContext_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => DecisionTable.Decide(null!, 0));
        Assert.Throws<ArgumentNullException>(() => DecisionTable.GroupOf(null!, 0));
        Assert.Throws<ArgumentNullException>(() => DecisionTable.NumericDate(null!, 0));
    }

    /// <summary>The number classes of the code matrix with the words of the number part, written by hand (R55 for 5001, the zero rule for 045, the pair rule for 173, the number for 12).</summary>
    private static readonly (string Number, string Head)[] CodeNumbers =
    [
        ("3966", "three nine six six"),
        ("5001", "five thousand one"),
        ("045", "zero four five"),
        ("173", "one seventy three"),
        ("12", "twelve"),
    ];

    /// <summary>The code suffixes of the code matrix with the words they are read as, written by hand: the dash follows Q1 (spoken only between a digit and a number).</summary>
    private static readonly (string Suffix, string Tail)[] CodeSuffixes =
    [
        ("A", "A"),
        ("a", "A"),
        ("Alpha", "Alpha"),
        ("alpha", "alpha"),
        ("ALPHA", "alpha"),
        ("Beta", "Beta"),
        ("B2", "B two"),
        ("3B", "dash three B"),
        ("IV", "dash four"),
        ("Omega-1", "Omega one"),
    ];

    /// <summary>The sentences that carry a token: after a period, a comma, a possessive and in the middle of a sentence. The same template spells the input and the expected words.</summary>
    private static readonly string[] CodeContexts =
    [
        "We read {0}.",
        "In {0}, we read.",
        "We read {0} twice.",
        "We read {0}'s notes.",
    ];

    /// <summary>Gets the rows of the code matrix: every number class with every suffix.</summary>
    /// <returns>The rows.</returns>
    public static TheoryData<string, string, string, string> CodeMatrixRows()
    {
        var rows = new TheoryData<string, string, string, string>();
        foreach (var (number, head) in CodeNumbers)
        {
            foreach (var (suffix, tail) in CodeSuffixes)
            {
                rows.Add(number, head, suffix, tail);
            }
        }

        return rows;
    }

    /// <summary>
    ///     Proves a number joined by a hyphen to a code part is read as an identifier by ONE rule (R56): every number class (3966, the
    ///     D00D 5001, the leading zero 045, three digits 173, two digits 12) with every code suffix (a letter in either case, Greek words in
    ///     any case, an alphanumeric, a Roman numeral, a number and a letter, a Greek word and a number) reads the same number part, and
    ///     the same words, with and without the SCP- prefix and in each context: after a period, a comma, a possessive and in the middle of a sentence.
    ///     The dash is spoken only between a part that ends in a digit and a part that starts a number (Q1).
    /// </summary>
    /// <param name="number">The number as written.</param>
    /// <param name="head">The words of the number as a designation.</param>
    /// <param name="suffix">The code suffix as written.</param>
    /// <param name="tail">The words of the code suffix, with the dash when the suffix starts a number.</param>
    [Theory]
    [MemberData(nameof(CodeMatrixRows))]
    public void DecisionTable_Normalize_NumberJoinedToACode_IsReadTheSameWithAndWithoutAPrefix(string number, string head, string suffix, string tail)
    {
        // Arrange
        var token = number + "-" + suffix;
        var spoken = head + " " + tail;

        // Act / Assert
        foreach (var template in CodeContexts)
        {
            var bare = Speak(Fill(template, token));
            var prefixed = Speak(Fill(template, "SCP-" + token));

            Assert.True(Fill(template, spoken) == bare, $"{Fill(template, token)}: expected '{Fill(template, spoken)}' but read '{bare}'");
            Assert.True(
                Fill(template, "S C P " + spoken) == prefixed,
                $"{Fill(template, "SCP-" + token)}: expected '{Fill(template, "S C P " + spoken)}' but read '{prefixed}'");

            // The prefix adds only its own words
            Assert.Equal(bare, prefixed.Replace("S C P ", string.Empty, StringComparison.Ordinal));
        }
    }

    /// <summary>Puts a token into a sentence template.</summary>
    /// <param name="template">The template with the token at <c>{0}</c>.</param>
    /// <param name="token">The token.</param>
    /// <returns>The sentence.</returns>
    private static string Fill(string template, string token) => string.Format(CultureInfo.InvariantCulture, template, token);

    /// <summary>
    ///     Proves what R56 must not change (ranges, dates, numbers with units and meridiems, a count before an ordinary word, an en dash
    ///     range, vanity numbers, a version tag and the letter-first identifiers COVID-19 and F-16 keep their readings) and the other
    ///     codes it changes: the owner's examples, a number and a letter, a Roman numeral, an alphanumeric and a unit letter after the
    ///     number are one identifier, and the only change to a typed range with a capital letter is the hyphen form (an en dash keeps its range).
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="expected">The spoken text.</param>
    [Theory]
    [InlineData("We saw pages 3-5 today.", "We saw pages three through five today.")]
    [InlineData("We saw Read 10-20 today.", "We saw Read ten to twenty today.")]
    [InlineData("In 1990-1995 we saw it.", "In nineteen ninety to nineteen ninety five we saw it.")]
    [InlineData("In 1990-95 we saw it.", "In nineteen ninety to ninety five we saw it.")]
    [InlineData("Due 2026-12-14 today.", "Due December fourteenth twenty twenty six today.")]
    [InlineData("Due 12-12-2026 today.", "Due December twelfth twenty twenty six today.")]
    [InlineData("We saw 10-12pm today.", "We saw ten to twelve P M today.")]
    [InlineData("We saw 10-12PM today.", "We saw ten to twelve P M today.")]
    [InlineData("We saw 10-20kg today.", "We saw ten to twenty kilograms today.")]
    [InlineData("We saw 5-10x today.", "We saw five to ten times today.")]
    [InlineData("We saw 5\u201310D today.", "We saw five to ten D today.")]
    [InlineData("We saw 1\u20132D today.", "We saw one to two D today.")]
    [InlineData("We saw 5D-10D today.", "We saw five to ten D today.")]
    [InlineData("We saw a 2000-seat hall.", "We saw a two thousand seat hall.")]
    [InlineData("We saw a 3966-year-old man.", "We saw a three thousand nine hundred sixty six year old man.")]
    [InlineData("We saw a 12-Gauge gun.", "We saw a twelve Gauge gun.")]
    [InlineData("We saw a 100-Year flood.", "We saw a one hundred Year flood.")]
    [InlineData("We saw a 10-Day trip.", "We saw a ten Day trip.")]
    [InlineData("We saw a 5-Star hotel.", "We saw a five Star hotel.")]
    [InlineData("We saw a 7-Eleven today.", "We saw a seven Eleven today.")]
    [InlineData("We saw a 50-Hz hum.", "We saw a fifty hertz hum.")]
    [InlineData("We saw a 3966-kilo bag.", "We saw a three thousand nine hundred sixty six kilo bag.")]
    [InlineData("We saw a 150-kilo bag.", "We saw a one hundred fifty kilo bag.")]
    [InlineData("We saw a 3966-Foundation today.", "We saw a three thousand nine hundred sixty six Foundation today.")]
    [InlineData("We saw 3-bedroom homes today.", "We saw three bedroom homes today.")]
    [InlineData("We saw COVID-19 today.", "We saw COVID nineteen today.")]
    [InlineData("We saw F-16 today.", "We saw F sixteen today.")]
    [InlineData("We saw A-3966 today.", "We saw A three nine six six today.")]
    [InlineData("We saw 3-D today.", "We saw three D today.")]
    [InlineData("We saw 4-H today.", "We saw four H today.")]
    [InlineData("We saw 12-C today.", "We saw twelve C today.")]
    [InlineData("We saw 2000-A today.", "We saw two thousand A today.")]
    [InlineData("We saw 5-D1 today.", "We saw five D one today.")]
    [InlineData("We saw 033-D today.", "We saw zero three three D today.")]
    [InlineData("We saw 033-Safe today.", "We saw zero three three Safe today.")]
    [InlineData("We saw 800-FLOWERS today.", "We saw eight hundred flowers today.")]
    [InlineData("We saw 1-800-GOT-JUNK today.", "We saw one eight hundred got junk today.")]
    [InlineData("We saw 1.2.3-beta today.", "We saw one point two point three beta today.")]
    [InlineData("We saw 10000-m today.", "We saw ten thousand M today.")]
    [InlineData("We saw SCP-045-IV today.", "We saw S C P zero four five dash four today.")]
    [InlineData("Experiment 3966-3B", "Experiment three nine six six dash three B")]
    [InlineData("Research 3966-Alpha", "Research three nine six six Alpha")]
    [InlineData("Research 3966-Beta", "Research three nine six six Beta")]
    [InlineData("We saw SP 800-63B today.", "We saw S P eight hundred dash sixty three B today.")]
    [InlineData("We saw 12-3B today.", "We saw twelve dash three B today.")]
    [InlineData("We saw 5001-A today.", "We saw five thousand one A today.")]
    [InlineData("We saw 173-IV today.", "We saw one seventy three dash four today.")]
    [InlineData("We saw 3966-W today.", "We saw three nine six six W today.")]
    [InlineData("We saw 5-10D today.", "We saw five dash ten D today.")]
    [InlineData("We saw 1234-AB56 today.", "We saw twelve thirty four A B fifty six today.")]
    [InlineData("We saw 1040-ES today.", "We saw ten forty E S today.")]
    [InlineData("We saw 48213-BLK-M today.", "We saw four eight two one three B L K M today.")]
    public void DecisionTable_Normalize_NumberHyphenCodeOrCount_IsReadAsPinned(string text, string expected)
    {
        // Act
        var spoken = Speak(text);

        // Assert
        Assert.Equal(expected, spoken);
        Assert.DoesNotContain(spoken, char.IsAsciiDigit);
    }
}
