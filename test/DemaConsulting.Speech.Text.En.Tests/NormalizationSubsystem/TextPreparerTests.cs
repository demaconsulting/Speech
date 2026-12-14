using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="TextPreparer"/>: the character-level preparation of idea I-01. Look-alike characters are
///     folded one unit for one unit, and invisible characters become whitespace of the view with a run recorded for the span
///     the engine emits.
/// </summary>
public sealed class TextPreparerTests
{
    /// <summary>Proves a text with nothing to fold is returned as the same string with no invisible run.</summary>
    [Fact]
    public void TextPreparer_Prepare_PlainText_ReturnsTheSameStringAndNoRuns()
    {
        // Arrange
        const string text = "It costs $5.50 on 7/12/2026, ok?";

        // Act
        var prepared = TextPreparer.Prepare(text);

        // Assert
        Assert.Same(text, prepared.View);
        Assert.Empty(prepared.Runs);
    }

    /// <summary>Proves full-width ASCII, the digits of other scripts and the minus sign become plain characters, one unit for one unit (P-fold of I-01).</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The folded view.</param>
    [Theory]
    [InlineData("\uFF15\uFF10", "50")]
    [InlineData("\uFF21\uFF42", "Ab")]
    [InlineData("\u0663", "3")]
    [InlineData("\u06F7", "7")]
    [InlineData("\u0967\u0968", "12")]
    [InlineData("\u22125", "-5")]
    public void TextPreparer_Prepare_LookAlikeCharacters_AreFoldedOneUnitForOneUnit(string text, string expected)
    {
        // Act
        var prepared = TextPreparer.Prepare(text);

        // Assert
        Assert.Equal(expected, prepared.View);
        Assert.Equal(text.Length, prepared.View.Length);
        Assert.Empty(prepared.Runs);
    }

    /// <summary>Proves an en dash directly before a number is a minus sign of the view, unless a number comes before it or it is glued to the word before it (R54).</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The folded view.</param>
    [Theory]
    [InlineData("from \u2013107.4\u00B0C", "from -107.4\u00B0C")]
    [InlineData("\u20135 degrees", "-5 degrees")]
    [InlineData("to \u2013.5 now", "to -.5 now")]
    [InlineData("(\u20133) and \u201C\u20137\u201D", "(-3) and \u201C-7\u201D")]
    [InlineData("Highs of \u20135 to \u201310 \u00B0C", "Highs of -5 to -10 \u00B0C")]
    [InlineData("5 \u201310", "5 \u201310")]
    [InlineData("2020 \u20132024", "2020 \u20132024")]
    [InlineData("20\u00B0C \u201310\u00B0C", "20\u00B0C \u201310\u00B0C")]
    [InlineData("pages 5\u201310", "pages 5\u201310")]
    [InlineData("Mon\u2013Fri", "Mon\u2013Fri")]
    [InlineData("it \u2013 5", "it \u2013 5")]
    [InlineData("it \u2013x", "it \u2013x")]
    [InlineData("end \u2013", "end \u2013")]
    public void TextPreparer_Prepare_EnDashBeforeANumber_IsAMinusSignUnlessANumberPrecedesIt(string text, string expected)
    {
        // Act
        var prepared = TextPreparer.Prepare(text);

        // Assert: the view changes only the dashes that became a minus sign and keeps every offset
        Assert.Equal(expected, prepared.View);
        Assert.Equal(text.Length, prepared.View.Length);
        Assert.Equal(text.Count(c => c == '\u2013') - expected.Count(c => c == '\u2013'), text.Where((c, i) => c != prepared.View[i]).Count());
        Assert.Empty(prepared.Runs);
    }

    /// <summary>Proves an en dash before a non-ASCII decimal digit follows the same rule as before an ASCII digit, as the digit folds to ASCII (R54).</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The folded view.</param>
    [Theory]
    [InlineData("from \u2013\u0661\u0660\u0667 C", "from -107 C")]
    [InlineData("\u0661\u0660 \u2013\u0665", "10 \u20135")]
    public void TextPreparer_Prepare_EnDashBeforeAUnicodeDigit_FollowsTheAsciiDigitRule(string text, string expected)
    {
        // Act
        var prepared = TextPreparer.Prepare(text);

        // Assert: the dash and the digits fold, and every offset is kept
        Assert.Equal(expected, prepared.View);
        Assert.Equal(text.Length, prepared.View.Length);
    }

    /// <summary>Proves a zero-width space, a soft hyphen and a byte order mark are whitespace of the view and spoken as nothing.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expectedView">The folded view.</param>
    /// <param name="start">The start of the only run.</param>
    [Theory]
    [InlineData("a\u200Bb", "a b", 1)]
    [InlineData("co\u00ADoperate", "co operate", 2)]
    [InlineData("\uFEFFHello", " Hello", 0)]
    [InlineData("\u202Ahello", " hello", 0)]
    public void TextPreparer_Prepare_InvisibleCharacters_AreWhitespaceOfTheViewAndSpokenAsNothing(string text, string expectedView, int start)
    {
        // Act
        var prepared = TextPreparer.Prepare(text);

        // Assert
        Assert.Equal(expectedView, prepared.View);
        var run = Assert.Single(prepared.Runs);
        Assert.Equal(new InvisibleRun(start, 1, false), run);
    }

    /// <summary>Proves consecutive invisible characters of one kind are one run, and a different kind or a visible character separates runs.</summary>
    [Fact]
    public void TextPreparer_Prepare_ConsecutiveInvisibleCharacters_FormOneRunPerKind()
    {
        // Act
        var merged = TextPreparer.Prepare("a\u200B\u200B\u200Bb");
        var separate = TextPreparer.Prepare("a\u200Bb\u00ADc");

        // Assert
        Assert.Equal([new InvisibleRun(1, 3, false)], merged.Runs);
        Assert.Equal([new InvisibleRun(1, 1, false), new InvisibleRun(3, 1, false)], separate.Runs);
    }

    /// <summary>Proves a joiner between two letters or digits is spoken as one space, and a joiner anywhere else is left alone (it glues emoji).</summary>
    [Fact]
    public void TextPreparer_Prepare_JoinerBetweenLetters_IsSpokenAsOneSpace()
    {
        // Act
        var between = TextPreparer.Prepare("a\u200Db");
        var nonJoiner = TextPreparer.Prepare("a\u200Cb");
        var atStart = TextPreparer.Prepare("\u200Da");
        var besideSpace = TextPreparer.Prepare("a \u200Db");

        // Assert
        Assert.Equal("a b", between.View);
        Assert.Equal([new InvisibleRun(1, 1, true)], between.Runs);
        Assert.Equal([new InvisibleRun(1, 1, true)], nonJoiner.Runs);
        Assert.Equal("\u200Da", atStart.View);
        Assert.Empty(atStart.Runs);
        Assert.Equal("a \u200Db", besideSpace.View);
        Assert.Empty(besideSpace.Runs);
    }

    /// <summary>Proves a combining mark directly after a digit is dropped, and one after a letter is kept.</summary>
    [Fact]
    public void TextPreparer_Prepare_CombiningMark_IsDroppedOnlyAfterADigit()
    {
        // Act
        var afterDigit = TextPreparer.Prepare("5\u0301 x");
        var afterLetter = TextPreparer.Prepare("e\u0301 x");

        // Assert
        Assert.Equal("5  x", afterDigit.View);
        Assert.Equal([new InvisibleRun(1, 1, false)], afterDigit.Runs);
        Assert.Equal("e\u0301 x", afterLetter.View);
        Assert.Empty(afterLetter.Runs);
    }

    /// <summary>Proves the characters spoken as nothing are exactly the format characters of the list.</summary>
    /// <param name="character">The character.</param>
    /// <param name="expected">Whether it is spoken as nothing.</param>
    [Theory]
    [InlineData('\u00AD', true)]
    [InlineData('\u200B', true)]
    [InlineData('\u2060', true)]
    [InlineData('\uFEFF', true)]
    [InlineData('\u200E', true)]
    [InlineData('\u202C', true)]
    [InlineData('\u2067', true)]
    [InlineData('\u200D', false)]
    [InlineData('a', false)]
    [InlineData(' ', false)]
    public void TextPreparer_IsDroppedCharacter_ListsTheFormatCharacters(char character, bool expected)
    {
        // Act / Assert
        Assert.Equal(expected, TextPreparer.IsDroppedCharacter(character));
    }

    /// <summary>Proves a null text is rejected.</summary>
    [Fact]
    public void TextPreparer_Prepare_NullText_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => TextPreparer.Prepare(null!));
    }
}
