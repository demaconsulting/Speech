using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="CliticClassifier"/>: the lexical classification of the grammatical role of <c>'s</c>,
///     <c>n't</c>, <c>'ll</c> and the other clitics, ported from the cases of the old normalizer.
/// </summary>
public sealed class CliticClassifierTests
{
    /// <summary>Classifies the clitics of a text over the real tokenizer's tokens.</summary>
    /// <param name="text">The text.</param>
    /// <param name="directives">The user directives, or null for none.</param>
    /// <returns>The clitic marks, in order.</returns>
    private static IReadOnlyList<CliticMark> Mark(string text, TokenDirective[]? directives = null)
    {
        var builder = new AlignedTextBuilder(text);
        CliticClassifier.Mark(NormalizationData.Default, text, NormalizationHarness.Tokenize(text), directives, builder);
        return builder.Build().Clitics;
    }

    /// <summary>Proves clitics are classified from the neighboring words only, in every apostrophe style.</summary>
    /// <param name="text">The text.</param>
    /// <param name="clitic">The apostrophe-bearing token.</param>
    /// <param name="expected">The expected role.</param>
    [Theory]
    [InlineData("I don't know", "n't", CliticKind.Not)]
    [InlineData("we're here", "'re", CliticKind.Are)]
    [InlineData("we've gone", "'ve", CliticKind.Have)]
    [InlineData("we'll go", "'ll", CliticKind.Will)]
    [InlineData("I'm here", "'m", CliticKind.Am)]
    [InlineData("I'd go", "'d", CliticKind.Would)]
    [InlineData("I'd better go", "'d", CliticKind.Had)]
    [InlineData("It's cold", "'s", CliticKind.Is)]
    [InlineData("It's been cold", "'s", CliticKind.Has)]
    [InlineData("He's never been", "'s", CliticKind.Has)]
    [InlineData("Let's go", "'s", CliticKind.Us)]
    [InlineData("John's book", "'s", CliticKind.Possessive)]
    [InlineData("John's going home", "'s", CliticKind.Is)]
    [InlineData("It\u2019s cold", "\u2019s", CliticKind.Is)]
    public void CliticClassifier_Mark_CliticToken_IsClassifiedFromContext(string text, string clitic, CliticKind expected)
    {
        // Arrange
        var tokens = NormalizationHarness.Tokenize(text);

        // Act
        var marks = Mark(text);

        // Assert: exactly one clitic is marked, it is the expected token and its role is the expected one
        var mark = Assert.Single(marks);
        Assert.Equal(clitic, text.Substring(mark.Start, mark.Length));
        Assert.Equal(expected, mark.Kind);
        Assert.Contains(tokens, token => token.Start == mark.Start && token.Length == mark.Length);
    }

    /// <summary>Proves a text without a clitic has no mark, and several clitics are marked in order.</summary>
    [Fact]
    public void CliticClassifier_Mark_SeveralOrNoClitics_AreMarkedInOrder()
    {
        // Act
        var none = Mark("Nothing to see here.");
        var several = Mark("It's cold and I don't mind");

        // Assert
        Assert.Empty(none);
        Assert.Equal([CliticKind.Is, CliticKind.Not], several.Select(mark => mark.Kind));
        Assert.True(several[0].Start < several[1].Start);
    }

    /// <summary>Proves a token that a user directive names is not classified, because a directive wins over every rule.</summary>
    [Fact]
    public void CliticClassifier_Mark_DirectiveOnTheClitic_IsNotClassified()
    {
        // Arrange
        const string text = "I don't know";
        var tokens = NormalizationHarness.Tokenize(text);
        var index = Array.FindIndex(tokens, token => token.In(text).SequenceEqual("n't"));
        Assert.True(index >= 0);
        TokenDirective[] directives = [new(index, TokenDirectiveKind.Skip, null)];

        // Act
        var marks = Mark(text, directives);

        // Assert
        Assert.Empty(marks);
    }

    /// <summary>Proves the spelling of a clitic gives its fixed role, or the provisional one an apostrophe-s or apostrophe-d needs context for.</summary>
    /// <param name="token">The token.</param>
    /// <param name="expected">The role the spelling gives, or None for no clitic.</param>
    [Theory]
    [InlineData("n't", CliticKind.Not)]
    [InlineData("N\u2019T", CliticKind.Not)]
    [InlineData("'re", CliticKind.Are)]
    [InlineData("'ve", CliticKind.Have)]
    [InlineData("'ll", CliticKind.Will)]
    [InlineData("'m", CliticKind.Am)]
    [InlineData("'s", CliticKind.Is)]
    [InlineData("\u2019S", CliticKind.Is)]
    [InlineData("'d", CliticKind.Would)]
    [InlineData("'x", CliticKind.None)]
    [InlineData("s", CliticKind.None)]
    [InlineData("don't", CliticKind.None)]
    [InlineData("''s", CliticKind.None)]
    public void CliticClassifier_TryGetClitic_RecognizesTheSpellingOfAClitic(string token, CliticKind expected)
    {
        // Act
        var found = CliticClassifier.TryGetClitic(token, out var kind);

        // Assert
        Assert.Equal(expected != CliticKind.None, found);
        Assert.Equal(expected, kind);
    }

    /// <summary>Proves every apostrophe style is recognized and an ordinary character is not.</summary>
    [Fact]
    public void CliticClassifier_IsApostrophe_RecognizesEveryApostropheStyle()
    {
        // Arrange
        string[] styles = ["'", "\u2018", "\u2019", "\u201B", "\u02BC"];

        // Act / Assert
        Assert.All(styles, style => Assert.True(CliticClassifier.IsApostrophe(style[0])));
        Assert.False(CliticClassifier.IsApostrophe('"'));
        Assert.False(CliticClassifier.IsApostrophe('s'));
    }

    /// <summary>Proves a null data, text or builder is rejected.</summary>
    [Fact]
    public void CliticClassifier_Mark_NullArguments_Throw()
    {
        // Arrange
        var builder = new AlignedTextBuilder("a");

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => CliticClassifier.Mark(null!, "a", [], [], builder));
        Assert.Throws<ArgumentNullException>(() => CliticClassifier.Mark(NormalizationData.Default, null!, [], [], builder));
        Assert.Throws<ArgumentNullException>(() => CliticClassifier.Mark(NormalizationData.Default, "a", [], [], null!));
    }
}
