using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="DecisionTable"/>: the routing of a piece shape to its group of rules, the numeric date test T-00
///     (the one group written in full at this stage) and the default of every group, which leaves the text as written.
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

    /// <summary>Proves the date test is reached from the dotted, dashed and slashed groups, a dotted year-first shape is a version that the date test never reads, and a short dotted triple is not a date.</summary>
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
        Assert.Equal("T-03.default", version.RuleId);
        Assert.Equal("T-03.default", shortTriple.RuleId);
        Assert.False(version.Changes);
        Assert.False(shortTriple.Changes);
    }

    /// <summary>Proves a group whose rules are not written yet ends in its default, which leaves the text as written (idea I-08).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="rule">The expected default rule id.</param>
    [Theory]
    [InlineData("in 1066", 1, "T-01.default")]
    [InlineData("9-5", 0, "T-04.default")]
    [InlineData("3/4", 0, "T-05.default")]
    [InlineData("5:30", 0, "T-06.default")]
    [InlineData("4x4", 0, "T-07.default")]
    [InlineData("5kg", 0, "T-08.default")]
    [InlineData("IV", 0, "T-10.default")]
    [InlineData("Dr", 0, "T-10.default")]
    [InlineData("well-known", 0, "T-11.default")]
    [InlineData("&&", 0, "T-12.default")]
    [InlineData("May 5", 0, "T-13.default")]
    [InlineData("parse_input", 0, "T-14.default")]
    [InlineData("12", 0, "T-15.default")]
    [InlineData("CEO's", 0, "T-16.default")]
    [InlineData("H2O", 0, "T-17.default")]
    [InlineData("getUserId", 0, "T-18.default")]
    [InlineData("5,", 1, "T-10.default")]
    public void DecisionTable_Decide_GroupWithoutRulesYet_LeavesTheTextAsWritten(string text, int index, string rule)
    {
        // Act
        var reading = DecisionTable.Decide(Create(text), index);

        // Assert
        Assert.False(reading.Changes);
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal("I-08", reading.IdeaId);
        Assert.Equal(1, reading.Pieces);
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
}
