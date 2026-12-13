using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="SentenceBreakPolicy"/>: the break edits and the period decision that follow from the role of an
///     abbreviation reading (the contract "Why reconciliation exists" of <c>docs/design/speech-text-en.md</c>). The tokens are
///     written by hand so the tests do not depend on the tokenizer's opinion.
/// </summary>
public sealed class SentenceBreakPolicyTests
{
    /// <summary>Proves a suffix that ends a sentence keeps its period outside the span and makes no break edit.</summary>
    [Fact]
    public void SentenceBreakPolicy_Apply_SuffixBeforeTokenizerBreak_KeepsThePeriod()
    {
        // Arrange: "I live on Main St. It is nice." with the tokenizer's break before "It"
        const string text = "I live on Main St. It is nice.";
        NormalizationToken[] tokens =
        [
            new(0, 1, true), new(2, 4, false), new(7, 2, false), new(10, 4, false), new(15, 2, false), new(17, 1, false),
            new(19, 2, true), new(22, 2, false), new(25, 4, false), new(29, 1, false),
        ];
        var builder = new AlignedTextBuilder(text);

        // Act
        var keep = SentenceBreakPolicy.Apply(text, tokens, 18, AbbreviationRole.Suffix, false, builder);
        var aligned = builder.Build();

        // Assert
        Assert.True(keep);
        Assert.Empty(aligned.ForcedBreaks);
        Assert.Empty(aligned.SuppressedBreaks);
    }

    /// <summary>Proves a suffix forces a break before a capitalized next word that the tokenizer joined, and never before a lower-case word.</summary>
    [Fact]
    public void SentenceBreakPolicy_Apply_SuffixBeforeNextWord_ForcesABreakOnlyBeforeACapital()
    {
        // Arrange
        const string capital = "Maple Dr. He likes it.";
        NormalizationToken[] capitalTokens = [new(0, 5, true), new(6, 2, false), new(8, 1, false), new(10, 2, false), new(13, 5, false), new(19, 2, false), new(21, 1, false)];
        const string lower = "Maple Dr. is nice.";
        NormalizationToken[] lowerTokens = [new(0, 5, true), new(6, 2, false), new(8, 1, false), new(10, 2, false), new(13, 4, false), new(17, 1, false)];
        var capitalBuilder = new AlignedTextBuilder(capital);
        var lowerBuilder = new AlignedTextBuilder(lower);

        // Act
        var forced = SentenceBreakPolicy.Apply(capital, capitalTokens, 9, AbbreviationRole.Suffix, false, capitalBuilder);
        var consumed = SentenceBreakPolicy.Apply(lower, lowerTokens, 9, AbbreviationRole.Suffix, false, lowerBuilder);

        // Assert
        Assert.True(forced);
        Assert.Equal([10], capitalBuilder.Build().ForcedBreaks);
        Assert.False(consumed);
        Assert.Empty(lowerBuilder.Build().ForcedBreaks);
    }

    /// <summary>Proves a prefix never ends a sentence: its period is consumed and the tokenizer's break after it is suppressed.</summary>
    [Fact]
    public void SentenceBreakPolicy_Apply_Prefix_ConsumesThePeriodAndSuppressesTheTokenizerBreak()
    {
        // Arrange: the tokenizer splits "Sen" "." and breaks before "Smith"
        const string text = "Sen. Smith spoke.";
        NormalizationToken[] tokens = [new(0, 3, true), new(3, 1, false), new(5, 5, true), new(11, 5, false), new(16, 1, false)];
        var builder = new AlignedTextBuilder(text);

        // Act
        var keep = SentenceBreakPolicy.Apply(text, tokens, 4, AbbreviationRole.Prefix, false, builder);
        var aligned = builder.Build();

        // Assert
        Assert.False(keep);
        Assert.Equal([5], aligned.SuppressedBreaks);
        Assert.Empty(aligned.ReconcileBreaks([5]));
    }

    /// <summary>Proves a name suffix that directly continues into a credential behaves like a prefix (Jr. Ph.D.).</summary>
    [Fact]
    public void SentenceBreakPolicy_Apply_SuffixContinuingTheName_BehavesLikeAPrefix()
    {
        // Arrange
        const string text = "Jr. Ph.D. spoke.";
        NormalizationToken[] tokens = [new(0, 2, true), new(2, 1, false), new(4, 2, true), new(6, 1, false), new(7, 1, false), new(8, 1, false), new(10, 5, false), new(15, 1, false)];
        var continued = new AlignedTextBuilder(text);
        var alone = new AlignedTextBuilder(text);

        // Act
        var keepContinued = SentenceBreakPolicy.Apply(text, tokens, 3, AbbreviationRole.Suffix, true, continued);
        var keepAlone = SentenceBreakPolicy.Apply(text, tokens, 3, AbbreviationRole.Suffix, false, alone);

        // Assert
        Assert.False(keepContinued);
        Assert.Equal([4], continued.Build().SuppressedBreaks);
        Assert.True(keepAlone);
        Assert.Empty(alone.Build().SuppressedBreaks);
    }

    /// <summary>Proves the word reading of a form such as No. behaves like a suffix: the period is kept before a sentence end and a capital forces a break.</summary>
    [Fact]
    public void SentenceBreakPolicy_Apply_WordRole_ForcesABreakBeforeACapital()
    {
        // Arrange: "No. I don't know." the tokenizer joined the two sentences
        const string text = "No. I don't know.";
        NormalizationToken[] tokens = [new(0, 2, true), new(2, 1, false), new(4, 1, false), new(6, 2, false), new(8, 3, false), new(12, 4, false), new(16, 1, false)];
        var builder = new AlignedTextBuilder(text);

        // Act
        var keep = SentenceBreakPolicy.Apply(text, tokens, 3, AbbreviationRole.Word, false, builder);

        // Assert
        Assert.True(keep);
        Assert.Equal([4], builder.Build().ForcedBreaks);
    }

    /// <summary>Proves a closing bracket after the period is skipped when the next token is looked for.</summary>
    [Fact]
    public void SentenceBreakPolicy_Apply_ClosingBracketAfterThePeriod_IsSkipped()
    {
        // Arrange: "(See Main St.) It is." with the tokenizer's break before "It"
        const string text = "(See Main St.) It is.";
        NormalizationToken[] tokens = [new(0, 1, true), new(1, 3, false), new(5, 4, false), new(10, 2, false), new(12, 1, false), new(13, 1, false), new(15, 2, true), new(18, 2, false), new(20, 1, false)];
        var builder = new AlignedTextBuilder(text);

        // Act
        var keep = SentenceBreakPolicy.Apply(text, tokens, 13, AbbreviationRole.Suffix, false, builder);

        // Assert
        Assert.True(keep);
        Assert.Empty(builder.Build().ForcedBreaks);
    }

    /// <summary>Proves a free or place abbreviation takes the tokenizer's opinion, and the last token of the text ends the sentence.</summary>
    [Fact]
    public void SentenceBreakPolicy_Apply_FreeAndPlaceRoles_FollowTheTokenizerAndTheTextEnd()
    {
        // Arrange
        const string joined = "etc. then";
        NormalizationToken[] joinedTokens = [new(0, 3, true), new(3, 1, false), new(5, 4, false)];
        const string split = "etc. Then";
        NormalizationToken[] splitTokens = [new(0, 3, true), new(3, 1, false), new(5, 4, true)];
        const string last = "and so on etc.";
        NormalizationToken[] lastTokens = [new(0, 3, true), new(4, 2, false), new(7, 2, false), new(10, 3, false), new(13, 1, false)];

        // Act / Assert
        Assert.False(SentenceBreakPolicy.Apply(joined, joinedTokens, 4, AbbreviationRole.Free, false, new AlignedTextBuilder(joined)));
        Assert.True(SentenceBreakPolicy.Apply(split, splitTokens, 4, AbbreviationRole.Free, false, new AlignedTextBuilder(split)));
        Assert.True(SentenceBreakPolicy.Apply(last, lastTokens, last.Length, AbbreviationRole.Place, false, new AlignedTextBuilder(last)));
        Assert.False(SentenceBreakPolicy.Apply(last, lastTokens, last.Length, AbbreviationRole.Prefix, false, new AlignedTextBuilder(last)));
    }

    /// <summary>Proves a number after the period belongs to the abbreviation's sentence (Hwy. 101), except after a word reading (May. 5 people).</summary>
    [Fact]
    public void SentenceBreakPolicy_Apply_NumberAfterThePeriod_ConsumesThePeriodUnlessTheRoleIsAWord()
    {
        // Arrange: the tokenizer breaks before "101"
        const string text = "Hwy. 101 was closed.";
        NormalizationToken[] tokens = [new(0, 3, true), new(3, 1, false), new(5, 3, true), new(9, 3, false), new(13, 6, false), new(19, 1, false)];
        var suffix = new AlignedTextBuilder(text);
        var word = new AlignedTextBuilder(text);

        // Act
        var keepSuffix = SentenceBreakPolicy.Apply(text, tokens, 4, AbbreviationRole.Suffix, false, suffix);
        var keepWord = SentenceBreakPolicy.Apply(text, tokens, 4, AbbreviationRole.Word, false, word);

        // Assert
        Assert.False(keepSuffix);
        Assert.Equal([5], suffix.Build().SuppressedBreaks);
        Assert.True(keepWord);
        Assert.Empty(word.Build().SuppressedBreaks);
    }

    /// <summary>Proves the token search finds the first token that starts at or after an offset.</summary>
    /// <param name="offset">The offset.</param>
    /// <param name="expected">The index of the first token at or after it.</param>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(6, 2)]
    [InlineData(7, 3)]
    [InlineData(100, 3)]
    public void SentenceBreakPolicy_FirstTokenAtOrAfter_FindsTheFirstTokenFromTheOffset(int offset, int expected)
    {
        // Arrange
        NormalizationToken[] tokens = [new(0, 2, true), new(3, 2, false), new(6, 2, false)];

        // Act
        var index = SentenceBreakPolicy.FirstTokenAtOrAfter(tokens, offset);

        // Assert
        Assert.Equal(expected, index);
        Assert.Equal(0, SentenceBreakPolicy.FirstTokenAtOrAfter([], offset));
    }

    /// <summary>Proves a null text or builder is rejected.</summary>
    [Fact]
    public void SentenceBreakPolicy_Apply_NullArguments_Throw()
    {
        // Arrange
        var builder = new AlignedTextBuilder("a.");

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => SentenceBreakPolicy.Apply(null!, [], 0, AbbreviationRole.Free, false, builder));
        Assert.Throws<ArgumentNullException>(() => SentenceBreakPolicy.Apply("a.", [], 0, AbbreviationRole.Free, false, null!));
    }
}
