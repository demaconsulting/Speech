using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="SpanClassifier"/>: the cutting of a text into pieces and the shape of each piece. The
///     classifier states shape only, so the expectations never mention a reading.
/// </summary>
public sealed class SpanClassifierTests
{
    /// <summary>Renders the pieces of a text as <c>text/Shape</c> pairs separated by spaces.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The rendering.</returns>
    private static string Render(string text) =>
        string.Join(" ", SpanClassifier.Classify(text, CancellationToken.None).Select(piece => $"{text.Substring(piece.Start, piece.Length)}/{piece.Shape}"));

    /// <summary>Proves a chunk loses its brackets and trailing punctuation as one-character pieces and keeps the core as one piece.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The rendered pieces.</param>
    [Theory]
    [InlineData("hello world", "hello/Word world/Word")]
    [InlineData("Dr. Smith", "Dr/Word ./Punct Smith/Word")]
    [InlineData("word,", "word/Word ,/Punct")]
    [InlineData("(a)", "(/Punct a/Word )/Punct")]
    [InlineData("(?)", "(/Punct ?/Punct )/Punct")]
    [InlineData("e.g.,", "e.g/DottedLetters ./Punct ,/Punct")]
    [InlineData("U.S.", "U.S/DottedLetters ./Punct")]
    [InlineData("\"quoted\"", "\"/Punct quoted/Word \"/Punct")]
    [InlineData("(~1400km), with ~10m of", "(/Punct ~1400km/DigitsLetters )/Punct ,/Punct with/Word ~10m/DigitsLetters of/Word")]
    [InlineData("May 5, 2024", "May/Word 5/Digits ,/Punct 2024/Digits")]
    [InlineData("WINDS...30 MPH", "WINDS/Capitals .../Symbol 30/Digits MPH/Capitals")]
    [InlineData(".TONIGHT...Clear.", ".TONIGHT/Mixed .../Symbol Clear/Word ./Punct")]
    [InlineData("'St. Louis", "'/Punct St/Word ./Punct Louis/Word")]
    [InlineData("\u2018Mr. Jones", "\u2018/Punct Mr/Word ./Punct Jones/Word")]
    [InlineData("a\u00A0b\tc\nd", "a/Word b/Word c/Word d/Word")]
    public void SpanClassifier_Classify_ChunkPunctuation_IsSplitIntoPieces(string text, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, Render(text));
    }

    /// <summary>Proves the shape of a number: digit groups by their separator, thousands, decimals, ordinals, units, percent, hex and exponents.</summary>
    /// <param name="text">The text, one piece.</param>
    /// <param name="expected">The rendered piece.</param>
    [Theory]
    [InlineData("1066", "1066/Digits")]
    [InlineData("1,234", "1,234/Number")]
    [InlineData("1,234.50", "1,234.50/Number")]
    [InlineData("3,14", "3,14/NumericMixed")]
    [InlineData("1.234,5", "1.234,5/NumericMixed")]
    [InlineData("3.14", "3.14/Dotted")]
    [InlineData(".5", ".5/Dotted")]
    [InlineData("192.168.0.1", "192.168.0.1/Dotted")]
    [InlineData("07/12/2026", "07/12/2026/Slash")]
    [InlineData("3/4", "3/4/Slash")]
    [InlineData("2026-12-07", "2026-12-07/Dashed")]
    [InlineData("9\u20135", "9\u20135/Dashed")]
    [InlineData("5:30", "5:30/Colon")]
    [InlineData("1920x1080", "1920x1080/Times")]
    [InlineData("10^100", "10^100/Power")]
    [InlineData("3e-4", "3e-4/Scientific")]
    [InlineData("1e5", "1e5/Scientific")]
    [InlineData("1,200/1,248", "1,200/1,248/NumericMixed")]
    [InlineData("1st", "1st/Ordinal")]
    [InlineData("22ND", "22ND/Ordinal")]
    [InlineData("5kg", "5kg/DigitsLetters")]
    [InlineData("10K", "10K/DigitsLetters")]
    [InlineData("5:30pm", "5:30pm/DigitsLetters")]
    [InlineData("100km/h", "100km/h/DigitsLetters")]
    [InlineData("50%", "50%/Percent")]
    [InlineData("1989's", "1989's/ApostropheS")]
    [InlineData("0xFF", "0xFF/Hex")]
    [InlineData("a1b2c3d4e5", "a1b2c3d4e5/Hex")]
    public void SpanClassifier_Classify_Numbers_HaveTheShapeOfTheirGroups(string text, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, Render(text));
    }

    /// <summary>Proves a glued sign, currency sign, hash, approximation sign or version v is the prefix of the number piece, which keeps the shape of the rest.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expectedShape">The name of the shape of the piece.</param>
    /// <param name="expectedPrefix">The prefix length.</param>
    [Theory]
    [InlineData("$5.50", "Dotted", 1)]
    [InlineData("-5", "Digits", 1)]
    [InlineData("~10m", "DigitsLetters", 1)]
    [InlineData("#5", "Digits", 1)]
    [InlineData("v1.2.3", "Dotted", 1)]
    [InlineData("\u20AC1.200,50", "NumericMixed", 1)]
    [InlineData("5", "Digits", 0)]
    public void SpanClassifier_Classify_PrefixedNumber_RecordsThePrefixLength(string text, string expectedShape, int expectedPrefix)
    {
        // Act
        var piece = Assert.Single(SpanClassifier.Classify(text, CancellationToken.None));

        // Assert
        Assert.Equal(expectedShape, piece.Shape.ToString());
        Assert.Equal(expectedPrefix, piece.PrefixLength);
        Assert.Equal(text.Length, piece.Length);
    }

    /// <summary>Proves the shape of a word-like core: case, Roman letters, camel case, letters with digits, compounds, hyphens, dotted names, addresses, paths, flags, hashes, tags and entities.</summary>
    /// <param name="text">The text, one piece.</param>
    /// <param name="expected">The rendered piece.</param>
    [Theory]
    [InlineData("word", "word/Word")]
    [InlineData("don't", "don't/Word")]
    [InlineData("A", "A/Word")]
    [InlineData("FBI", "FBI/Capitals")]
    [InlineData("NASA", "NASA/Capitals")]
    [InlineData("IV", "IV/Roman")]
    [InlineData("I", "I/Roman")]
    [InlineData("MD", "MD/Roman")]
    [InlineData("getUserId", "getUserId/Camel")]
    [InlineData("iPhone", "iPhone/Camel")]
    [InlineData("McDonald's", "McDonald's/Camel")]
    [InlineData("H2O", "H2O/LetterDigit")]
    [InlineData("A4", "A4/LetterDigit")]
    [InlineData("CEO's", "CEO's/ApostropheS")]
    [InlineData("he/she", "he/she/Compound")]
    [InlineData("TCP/IP", "TCP/IP/Compound")]
    [InlineData("AT&T", "AT&T/Compound")]
    [InlineData("TL;DR", "TL;DR/Compound")]
    [InlineData("well-known", "well-known/Hyphenated")]
    [InlineData("COVID-19", "COVID-19/Hyphenated")]
    [InlineData("example.com", "example.com/Domain")]
    [InlineData("settings.json", "settings.json/Domain")]
    [InlineData("my-site.dev", "my-site.dev/Domain")]
    [InlineData("about.--It", "about.--It/Mixed")]
    [InlineData("https://example.com/a", "https://example.com/a/Url")]
    [InlineData("www.example.com", "www.example.com/Url")]
    [InlineData("name@example.com", "name@example.com/Email")]
    [InlineData("src/Foo/Bar.cs", "src/Foo/Bar.cs/Path")]
    [InlineData("--no-restore", "--no-restore/Flag")]
    [InlineData("-v", "-v/Flag")]
    [InlineData("#sunset", "#sunset/Hash")]
    [InlineData("#ff8800", "#ff8800/Hash")]
    [InlineData("<b>", "<b>/Tag")]
    [InlineData("<package-id>", "<package-id>/Tag")]
    [InlineData("<0-903>", "<0-903>/Tag")]
    [InlineData("&amp;", "&amp;/Entity")]
    [InlineData("<3", "<3/Emoticon")]
    [InlineData(":)", ":)/Emoticon")]
    [InlineData(";-)", ";-)/Emoticon")]
    [InlineData("parse_input", "parse_input/Mixed")]
    [InlineData("C#", "C#/Mixed")]
    [InlineData("&&", "&&/Symbol")]
    [InlineData("--", "--/Symbol")]
    [InlineData("\u2603", "\u2603/Symbol")]
    public void SpanClassifier_Classify_WordLikeCores_HaveTheShapeOfTheirCharacters(string text, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, Render(text));
    }

    /// <summary>Proves an empty text and a text of whitespace have no pieces.</summary>
    [Fact]
    public void SpanClassifier_Classify_EmptyOrWhitespaceText_HasNoPieces()
    {
        // Act / Assert
        Assert.Empty(SpanClassifier.Classify(string.Empty, CancellationToken.None));
        Assert.Empty(SpanClassifier.Classify(" \t\n\u00A0 ", CancellationToken.None));
    }

    /// <summary>Proves pieces of any text are ascending, disjoint, inside the text and free of whitespace, and that only whitespace lies between them.</summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("The crack (~1400km), with ~10m of average slip. Due 07/12/2026!")]
    [InlineData("...  ((( ))) --- ,,, ::: ;;; !!! ??? \"\"\" ''' &&& @@@")]
    [InlineData("a\u200Bb \uD83D\uDE00 \uD83D\uDC68\u200D\uD83D\uDC69 5\u0301 \u00A0\u00A0x")]
    [InlineData("1,2,3,4 1.2.3.4.5 1-2-3 1/2/3 1:2:3 1x2x3 1e5e5 .... -.- +.+ $$$5 ##5 ~~~~1")]
    public void SpanClassifier_Classify_AnyText_PiecesAreDisjointWhitespaceFreeAndOrdered(string text)
    {
        // Act
        var pieces = SpanClassifier.Classify(text, CancellationToken.None);

        // Assert
        var end = 0;
        foreach (var piece in pieces)
        {
            Assert.True(piece.Length > 0);
            Assert.True(piece.Start >= end, $"piece at {piece.Start} overlaps the previous one");
            Assert.True(piece.End <= text.Length);
            Assert.DoesNotContain(text.Substring(piece.Start, piece.Length), character => char.IsWhiteSpace(character));
            Assert.All(text[end..piece.Start], character => Assert.True(char.IsWhiteSpace(character), $"'{character}' between pieces"));
            end = piece.End;
        }

        Assert.All(text[end..], character => Assert.True(char.IsWhiteSpace(character)));
    }

    /// <summary>Proves a canceled token stops the classification of a long text.</summary>
    [Fact]
    public void SpanClassifier_Classify_CanceledToken_ThrowsOperationCanceledException()
    {
        // Arrange: more chunks than the cancellation interval
        var text = string.Concat(Enumerable.Repeat("a ", SpanClassifier.CancellationCheckInterval * 2));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => SpanClassifier.Classify(text, cancellation.Token));
    }

    /// <summary>Proves the cancellation token is checked at entry, even for a short text, and while scanning one very long chunk.</summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("a")]
    [InlineData("long")]
    public void SpanClassifier_Classify_CanceledTokenAtEntryOrInALongChunk_ThrowsOperationCanceledException(string text)
    {
        // Arrange: a one-character text, and one chunk of 200,000 characters with no white space
        var view = text == "long" ? new string('x', 200_000) : text;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => SpanClassifier.Classify(view, cancellation.Token));
    }

    /// <summary>Proves a long chunk of ellipses (a...a...a...) is split in linear time, each ellipsis a piece of its own, and that a web address keeps its ellipsis.</summary>
    [Fact]
    public void SpanClassifier_Classify_LongChunkOfEllipses_IsLinearAndSplitsEachEllipsis()
    {
        // Arrange
        const int count = 100_000;
        var text = string.Concat(Enumerable.Repeat("a...", count)) + "a";
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        // Act
        var pieces = SpanClassifier.Classify(text, CancellationToken.None);
        stopwatch.Stop();

        // Assert: count words and count ellipses; a quadratic scan again of the rest of the chunk would take minutes
        Assert.Equal((2 * count) + 1, pieces.Count);
        Assert.Equal(count, pieces.Count(piece => piece.Shape == PieceShape.Symbol));
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"took {stopwatch.Elapsed}");
        Assert.DoesNotContain(SpanClassifier.Classify("www.example...com/x", CancellationToken.None), piece => piece.Shape == PieceShape.Symbol);
        Assert.DoesNotContain(SpanClassifier.Classify("a...b www.x...y", CancellationToken.None).Skip(3), piece => piece.Shape == PieceShape.Symbol);
    }

    /// <summary>Proves a null text is rejected.</summary>
    [Fact]
    public void SpanClassifier_Classify_NullText_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => SpanClassifier.Classify(null!, CancellationToken.None));
    }
}
