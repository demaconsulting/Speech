using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="CueContext"/>: bounded-window access to the pieces around a piece, and the cue-list tests over
///     the embedded word lists.
/// </summary>
public sealed class CueContextTests
{
    /// <summary>Creates a context over the pieces of a text; only the first piece starts a sentence.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The context.</returns>
    private static CueContext Create(string text)
    {
        var pieces = SpanClassifier.Classify(text, CancellationToken.None);
        var starts = new bool[pieces.Count];
        if (starts.Length > 0)
        {
            starts[0] = true;
        }

        return new CueContext(NormalizationData.Default, text, pieces, starts, DateFieldOrder.MonthFirst);
    }

    /// <summary>Proves a year cue before a number, an era word after it and a counted noun after it are found from the lists.</summary>
    [Fact]
    public void CueContext_PreviousIsAndNextIs_ListedWords_AreCues()
    {
        // Arrange
        var year = Create("in 1999");
        var era = Create("1066 AD");
        var counted = Create("1500 people");

        // Act / Assert
        Assert.True(year.PreviousIs(CueGroup.Year, 1));
        Assert.False(year.NextIs(CueGroup.Year, 0));
        Assert.True(era.NextIs(CueGroup.Year, 0));
        Assert.True(counted.NextIs(CueGroup.CountedNoun, 0));
        Assert.False(counted.PreviousIs(CueGroup.CountedNoun, 0));
    }

    /// <summary>Proves the identifier cue words are matched in every case, and a symbol such as a hash is a cue word.</summary>
    [Fact]
    public void CueContext_PreviousIs_IdentifierCueInAnyCase_IsACue()
    {
        // Arrange
        var flight = Create("Flight 1234");
        var shouted = Create("FLIGHT 1234");
        var hash = Create("# 1234");
        var none = Create("Eat 1234");

        // Act / Assert
        Assert.True(flight.PreviousIs(CueGroup.Identifier, 1));
        Assert.True(shouted.PreviousIs(CueGroup.Identifier, 1));
        Assert.True(hash.PreviousIs(CueGroup.Identifier, 1));
        Assert.False(none.PreviousIs(CueGroup.Identifier, 1));
    }

    /// <summary>Proves brackets and quotes are looked through while a comma or period ends the window.</summary>
    [Fact]
    public void CueContext_Previous_BracketsAreSkippedButOtherPunctuationEndsTheWindow()
    {
        // Arrange
        var bracket = Create("Flight (1234");
        var comma = Create("Flight, 1234");

        // Act / Assert
        Assert.Equal(0, bracket.Previous(2));
        Assert.Equal(-1, comma.Previous(2));
        Assert.True(bracket.PreviousIs(CueGroup.Identifier, 2));
        Assert.False(comma.PreviousIs(CueGroup.Identifier, 2));
    }

    /// <summary>Proves an abbreviation and its period directly before a piece count as one cue word (<c>Hwy. 101</c>, <c>Vol. 3</c>), while an ordinary word and a period still end the window.</summary>
    [Fact]
    public void CueContext_PreviousIs_AbbreviationAndPeriod_IsOneCueWord()
    {
        // Arrange
        var highway = Create("Hwy. 101");
        var volume = Create("see Vol. 3");
        var sentence = Create("Eat. 101");

        // Act / Assert
        Assert.True(highway.PreviousIs(CueGroup.Identifier, 2));
        Assert.True(volume.PreviousIs(CueGroup.Identifier, 3));
        Assert.False(sentence.PreviousIs(CueGroup.Identifier, 2));
    }

    /// <summary>Proves the window is bounded: a cue behind more than the window of brackets is not found, so a rule's cost never grows with the text.</summary>
    [Fact]
    public void CueContext_Previous_MoreSkippedPiecesThanTheWindow_FindsNothing()
    {
        // Arrange: three opening brackets between the word and the number
        var cue = Create("Flight ( ( ( 5");

        // Act / Assert
        Assert.Equal(3, CueContext.Window);
        Assert.Equal(-1, cue.Previous(4));
        Assert.Equal(-1, cue.Next(4));
    }

    /// <summary>Proves the neighbor after a piece is found, and the end of the text has none.</summary>
    [Fact]
    public void CueContext_Next_FindsTheFollowingWordAndNothingAtTheEnd()
    {
        // Arrange
        var cue = Create("5 kg");

        // Act / Assert
        Assert.Equal(1, cue.Next(0));
        Assert.Equal(-1, cue.Next(1));
        Assert.Equal(-1, cue.Previous(0));
    }

    /// <summary>Proves two pieces touch when no whitespace separates them, as a word and its period do.</summary>
    [Fact]
    public void CueContext_TouchesNext_ReportsAdjacencyWithoutWhitespace()
    {
        // Arrange
        var cue = Create("Dr. Smith");

        // Act / Assert
        Assert.True(cue.TouchesNext(0));
        Assert.False(cue.TouchesNext(1));
        Assert.False(cue.TouchesNext(2));
    }

    /// <summary>Proves the text of a piece is created once and shared, and the span has no copy of the characters.</summary>
    [Fact]
    public void CueContext_Word_IsCachedPerPiece()
    {
        // Arrange
        var cue = Create("hello world");

        // Act / Assert
        Assert.Same(cue.Word(1), cue.Word(1));
        Assert.Equal("world", cue.Word(1));
        Assert.True(cue.SpanOf(0).SequenceEqual("hello"));
        Assert.Equal(2, cue.Count);
        Assert.Equal(PieceShape.Word, cue[0].Shape);
    }

    /// <summary>Proves the sentence-start flags and the date order are those the pass supplied.</summary>
    [Fact]
    public void CueContext_StartsSentenceAndDateOrder_AreTheOnesSupplied()
    {
        // Arrange
        var pieces = SpanClassifier.Classify("One two. Three", CancellationToken.None);
        var cue = new CueContext(NormalizationData.Default, "One two. Three", pieces, [true, false, false, true], DateFieldOrder.DayFirst);

        // Act / Assert
        Assert.True(cue.StartsSentence(0));
        Assert.False(cue.StartsSentence(1));
        Assert.True(cue.StartsSentence(3));
        Assert.Equal(DateFieldOrder.DayFirst, cue.DateOrder);
        Assert.Same(NormalizationData.Default, cue.Data);
    }

    /// <summary>Proves a negative neighbor, a punctuation piece and an unlisted word are never cues.</summary>
    [Fact]
    public void CueContext_IsCue_NoNeighborPunctuationOrUnlistedWord_IsNotACue()
    {
        // Arrange
        var cue = Create("in , in");

        // Act / Assert
        Assert.False(cue.IsCue(CueGroup.Year, -1, CuePosition.Before));
        Assert.False(cue.IsCue(CueGroup.Year, 1, CuePosition.Before));
        Assert.True(cue.IsCue(CueGroup.Year, 0, CuePosition.Before));
        Assert.False(cue.IsCue(CueGroup.Year, 0, CuePosition.After));
        Assert.False(cue.IsCue(CueGroup.CountedNoun, 2, CuePosition.Before));
    }

    /// <summary>Proves the in-any-case and exact-case word tests: an index outside the text is no piece, and only the exact test counts the case.</summary>
    [Fact]
    public void CueContext_IsAndIsExact_ListedWord_CaseCountsOnlyForExact()
    {
        // Arrange
        var cue = Create("Of of Jr jr");

        // Act / Assert
        Assert.True(cue.Is(CueGroup.Of, 0));
        Assert.True(cue.Is(CueGroup.Of, 1));
        Assert.False(cue.Is(CueGroup.Of, -1));
        Assert.False(cue.Is(CueGroup.Of, cue.Count));
        Assert.True(cue.IsExact(CueGroup.NameSuffix, 2));
        Assert.False(cue.IsExact(CueGroup.NameSuffix, 3));
        Assert.False(cue.IsExact(CueGroup.NameSuffix, -1));
        Assert.True(cue.Data.IsExact(CueGroup.NameSuffix, "Ph.D"));
        Assert.False(cue.Data.IsExact(CueGroup.NameSuffix, "ph.d"));
    }

    /// <summary>Proves the constructor rejects null arguments and a sentence-start list of the wrong length.</summary>
    [Fact]
    public void CueContext_Constructor_InvalidArguments_Throw()
    {
        // Arrange
        var pieces = SpanClassifier.Classify("a b", CancellationToken.None);
        var data = NormalizationData.Default;

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => new CueContext(null!, "a b", pieces, [true, false], DateFieldOrder.MonthFirst));
        Assert.Throws<ArgumentNullException>(() => new CueContext(data, null!, pieces, [true, false], DateFieldOrder.MonthFirst));
        Assert.Throws<ArgumentNullException>(() => new CueContext(data, "a b", null!, [true, false], DateFieldOrder.MonthFirst));
        Assert.Throws<ArgumentNullException>(() => new CueContext(data, "a b", pieces, null!, DateFieldOrder.MonthFirst));
        Assert.Throws<ArgumentException>(() => new CueContext(data, "a b", pieces, [true], DateFieldOrder.MonthFirst));
    }
}
