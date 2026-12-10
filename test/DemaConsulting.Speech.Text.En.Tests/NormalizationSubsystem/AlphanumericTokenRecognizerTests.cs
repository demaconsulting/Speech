using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="AlphanumericTokenRecognizer"/>: identifiers of capital letters and digits (letters
///     spelled, digits read) and names joined to a number by a hyphen (only the number read).
/// </summary>
public sealed class AlphanumericTokenRecognizerTests
{
    /// <summary>Joins the spoken texts of the spans with a vertical bar, so a whole reading is one comparable string.</summary>
    /// <param name="spans">The spans, or null.</param>
    /// <returns>The joined spoken texts, or null when there are no spans.</returns>
    private static string? Spoken(IReadOnlyList<NumericSpan>? spans) =>
        spans is null ? null : string.Join('|', spans.Select(span => span.Spoken));

    /// <summary>Proves an identifier is read as one span per run: letters spelled, digits as a cardinal (up to three digits, no leading zero) or digit by digit.</summary>
    /// <param name="token">The token.</param>
    /// <param name="spoken">The expected spoken texts of the spans, joined by a bar.</param>
    [Theory]
    [InlineData("A4", "A|four")]
    [InlineData("B12", "B|twelve")]
    [InlineData("H2O", "H|two|O")]
    [InlineData("R2D2", "R|two|D|two")]
    [InlineData("MP3", "M P|three")]
    [InlineData("A100", "A|one hundred")]
    [InlineData("A007", "A|zero zero seven")]
    [InlineData("RTX4090", "R T X|forty ninety")]
    [InlineData("M1911", "M|nineteen eleven")]
    [InlineData("A2000", "A|two thousand")]
    [InlineData("B3008", "B|three thousand eight")]
    [InlineData("C2639", "C|twenty six thirty nine")]
    [InlineData("D1001", "D|ten oh one")]
    [InlineData("E1900", "E|nineteen hundred")]
    [InlineData("F0123", "F|zero one two three")]
    [InlineData("G579", "G|five hundred seventy nine")]
    public void AlphanumericTokenRecognizer_RecognizeIdentifier_SpellsLettersAndReadsDigits(string token, string spoken)
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizeIdentifier(token, 0);

        // Assert
        Assert.Equal(spoken, Spoken(spans));
        Assert.NotNull(spans);
        Assert.All(spans, span => Assert.Equal(span.Kind == NormalizationKind.Initialism, char.IsAsciiLetterUpper(token[span.Start])));
        Assert.Equal(token.Length, spans.Sum(span => span.Length));
    }

    /// <summary>Proves the spans of an identifier are adjacent, cover the whole token and index the text through the token offset.</summary>
    [Fact]
    public void AlphanumericTokenRecognizer_RecognizeIdentifier_SpansCoverTheTokenAtItsOffset()
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizeIdentifier("MP3", 7);

        // Assert
        Assert.NotNull(spans);
        Assert.Equal(2, spans.Count);
        Assert.Equal((7, 2, NormalizationKind.Initialism), (spans[0].Start, spans[0].Length, spans[0].Kind));
        Assert.Equal((9, 1, NormalizationKind.Number), (spans[1].Start, spans[1].Length, spans[1].Kind));
    }

    /// <summary>Proves tokens that are not identifiers of the documented shape are left alone: a long capital word before digits, too many digits, lower case, no digits, a single letter, a leading digit, and over-long tokens.</summary>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData("COVID19")]
    [InlineData("A12345")]
    [InlineData("a4")]
    [InlineData("A4b")]
    [InlineData("4A")]
    [InlineData("AB")]
    [InlineData("A")]
    [InlineData("A4-B")]
    [InlineData("A1B2C3D4E5F6G7")]
    [InlineData("")]
    public void AlphanumericTokenRecognizer_RecognizeIdentifier_OtherShapes_ReturnNull(string token)
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizeIdentifier(token, 0);

        // Assert
        Assert.Null(spans);
    }

    /// <summary>
    ///     Proves a name joined to a number by a hyphen gets one span over the hyphen and the digits, read as a number, so
    ///     the name and the number are two words; a name that is not one to three capitals is left as written.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="spoken">The expected words of the digits.</param>
    /// <param name="hyphen">The offset of the hyphen in the token.</param>
    [Theory]
    [InlineData("COVID-19", "nineteen", 5)]
    [InlineData("Catch-22", "twenty two", 5)]
    [InlineData("Boeing-737", "seven hundred thirty seven", 6)]
    [InlineData("Scp-184", "one hundred eighty four", 3)]
    public void AlphanumericTokenRecognizer_RecognizeHyphenatedNumber_Name_ReadsTheNumberInPlaceOfTheHyphen(string token, string spoken, int hyphen)
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizeHyphenatedNumber(token, 5);

        // Assert
        Assert.NotNull(spans);
        var span = Assert.Single(spans);
        Assert.Equal(spoken, span.Spoken);
        Assert.Equal(NormalizationKind.Number, span.Kind);
        Assert.Equal(5 + hyphen, span.Start);
        Assert.Equal(token.Length - hyphen, span.Length);
    }

    /// <summary>
    ///     Proves one to three capitals joined to a number by a hyphen are spelled letter by letter, and the number is read
    ///     in place of the hyphen by the identifier convention: a cardinal for up to three digits without a leading zero,
    ///     digit by digit for a leading zero or four digits.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="letters">The expected spelled letters.</param>
    /// <param name="number">The expected words of the digits.</param>
    [Theory]
    [InlineData("SCP-184", "S C P", "one hundred eighty four")]
    [InlineData("F-16", "F", "sixteen")]
    [InlineData("B-52", "B", "fifty two")]
    [InlineData("A-1", "A", "one")]
    [InlineData("SCP-049", "S C P", "zero four nine")]
    [InlineData("SCP-1234", "S C P", "twelve thirty four")]
    [InlineData("SCP-2000", "S C P", "two thousand")]
    [InlineData("SCP-3008", "S C P", "three thousand eight")]
    [InlineData("SCP-2639", "S C P", "twenty six thirty nine")]
    [InlineData("SCP-4715", "S C P", "forty seven fifteen")]
    [InlineData("SCP-1001", "S C P", "ten oh one")]
    [InlineData("SCP-1900", "S C P", "nineteen hundred")]
    [InlineData("SCP-1000", "S C P", "one thousand")]
    [InlineData("SCP-9999", "S C P", "ninety nine ninety nine")]
    [InlineData("SCP-0123", "S C P", "zero one two three")]
    [InlineData("SCP-579", "S C P", "five hundred seventy nine")]
    [InlineData("SCP-999", "S C P", "nine hundred ninety nine")]
    public void AlphanumericTokenRecognizer_RecognizeHyphenatedNumber_Capitals_AreSpelledThenTheNumber(string token, string letters, string number)
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizeHyphenatedNumber(token, 5);

        // Assert
        Assert.NotNull(spans);
        Assert.Equal(2, spans.Count);
        var hyphen = token.IndexOf('-', StringComparison.Ordinal);
        Assert.Equal((5, hyphen, letters, NormalizationKind.Initialism), (spans[0].Start, spans[0].Length, spans[0].Spoken, spans[0].Kind));
        Assert.Equal((5 + hyphen, token.Length - hyphen, number, NormalizationKind.Number), (spans[1].Start, spans[1].Length, spans[1].Spoken, spans[1].Kind));
    }

    /// <summary>
    ///     Proves a possessive on an identifier is left as written after the last spoken word, and that the later groups of
    ///     an identifier after spelled capitals are spoken group by group, each taking the hyphen before it, so no hyphen is
    ///     left between a letter and a spoken group; the hyphen between two digits is the separate word <i>dash</i>,
    ///     also after the last digit of a name that is itself an identifier of letters and digits (<c>O5-2</c> is
    ///     <i>O five dash two</i>, <c>MK12-3-4</c>) when every later group is digits.
    ///     Origin of <c>O5-2</c>: Proofreader listening flags, kokoro-onnx-v1_0-en, voice=am_adam, flags-7 row 1.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="spoken">The expected spoken spans, joined by a bar.</param>
    /// <param name="covered">The expected covered source characters, joined by a bar.</param>
    [Theory]
    [InlineData("SCP-093's", "S C P|zero nine three", "SCP|-093")]
    [InlineData("F-16\u2019s", "F|sixteen", "F|-16")]
    [InlineData("SCP-093-T2", "S C P|zero nine three|T|two", "SCP|-093|-T|2")]
    [InlineData("SCP-093-EX", "S C P|zero nine three|E X", "SCP|-093|-EX")]
    [InlineData("SCP-093-7", "S C P|zero nine three|dash|seven", "SCP|-093|-|7")]
    [InlineData("SCP-093-T2's", "S C P|zero nine three|T|two", "SCP|-093|-T|2")]
    [InlineData("SCP-049-2", "S C P|zero four nine|dash|two", "SCP|-049|-|2")]
    [InlineData("MK-12-3", "M K|twelve|dash|three", "MK|-12|-|3")]
    [InlineData("ID-123-45", "I D|one hundred twenty three|dash|forty five", "ID|-123|-|45")]
    [InlineData("SCP-049-2-A", "S C P|zero four nine|dash|two|A", "SCP|-049|-|2|-A")]
    [InlineData("SCP-035-04-1", "S C P|zero three five|dash|zero four|dash|one", "SCP|-035|-|04|-|1")]
    [InlineData("SCP-093-T2-5", "S C P|zero nine three|T|two|dash|five", "SCP|-093|-T|2|-|5")]
    [InlineData("SCP-049-2's", "S C P|zero four nine|dash|two", "SCP|-049|-|2")]
    [InlineData("O5-2", "O|five|dash|two", "O|5|-|2")]
    [InlineData("SCP-049-2000", "S C P|zero four nine|dash|two thousand", "SCP|-049|-|2000")]
    [InlineData("O5-2639", "O|five|dash|twenty six thirty nine", "O|5|-|2639")]
    [InlineData("O5-10", "O|five|dash|ten", "O|5|-|10")]
    [InlineData("B12-3", "B|twelve|dash|three", "B|12|-|3")]
    [InlineData("MK12-3-4", "M K|twelve|dash|three|dash|four", "MK|12|-|3|-|4")]
    [InlineData("O5-007", "O|five|dash|zero zero seven", "O|5|-|007")]
    [InlineData("O5-2's", "O|five|dash|two", "O|5|-|2")]
    [InlineData("O5-2\u2019s", "O|five|dash|two", "O|5|-|2")]
    [InlineData("A1B2-3", "A|one|B|two|dash|three", "A|1|B|2|-|3")]
    [InlineData("SCP-045-IV", "S C P|zero four five|dash|four", "SCP|-045|-|IV")]
    [InlineData("SCP-045-XXXIX", "S C P|zero four five|dash|thirty nine", "SCP|-045|-|XXXIX")]
    [InlineData("SCP-045-IV's", "S C P|zero four five|dash|four", "SCP|-045|-|IV")]
    [InlineData("ID-123-IX", "I D|one hundred twenty three|dash|nine", "ID|-123|-|IX")]
    [InlineData("MK-12-3-IV", "M K|twelve|dash|three|dash|four", "MK|-12|-|3|-|IV")]
    [InlineData("O5-2-IV", "O|five|dash|two|dash|four", "O|5|-|2|-|IV")]
    [InlineData("SCP-045-XL", "S C P|zero four five|X L", "SCP|-045|-XL")]
    [InlineData("SCP-045-I", "S C P|zero four five|I", "SCP|-045|-I")]
    [InlineData("SCP-045-V", "S C P|zero four five|V", "SCP|-045|-V")]
    public void AlphanumericTokenRecognizer_RecognizeHyphenatedNumber_PossessiveAndLaterGroups_AreSpokenWithoutAJoint(string token, string spoken, string covered)
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizeHyphenatedNumber(token, 0);

        // Assert
        Assert.NotNull(spans);
        Assert.Equal(spoken, string.Join('|', spans.Select(span => span.Spoken)));
        Assert.Equal(covered, string.Join('|', spans.Select(span => token.Substring(span.Start, span.Length))));
    }

    /// <summary>Proves a possessive on a letter-and-digit identifier is left as written after its last spoken word.</summary>
    [Fact]
    public void AlphanumericTokenRecognizer_RecognizeIdentifier_Possessive_IsLeftAfterTheLastWord()
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizeIdentifier("B12's", 0);

        // Assert
        Assert.NotNull(spans);
        Assert.Equal("B|twelve", string.Join('|', spans.Select(span => span.Spoken)));
        Assert.Equal(3, spans[^1].Start + spans[^1].Length);
    }

    /// <summary>
    ///     Proves other hyphenated shapes are left alone: four digits, no digits, letters mixed into the digits, a leading
    ///     hyphen, digits before the hyphen and ordinary compounds; and, for a name that is an identifier of letters and
    ///     digits, a later group of letters or an identifier (<c>R2-D2</c>, <c>A4-sized</c>, <c>MP3-player</c>), an empty
    ///     or longer digit group, a lower-case name, and the digit groups with no letters before them (a range, a year
    ///     range, a telephone number, <c>12-year-old</c>).
    /// </summary>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData("COVID-1234")]
    [InlineData("SCP-12345")]
    [InlineData("COVID-")]
    [InlineData("COVID-1a")]
    [InlineData("-19")]
    [InlineData("co2-19")]
    [InlineData("well-known")]
    [InlineData("a-b-12")]
    [InlineData("mid-1990s")]
    [InlineData("COVID-19-related")]
    [InlineData("COVID-19-T2")]
    [InlineData("SCP-T2")]
    [InlineData("SCP-093-t2")]
    [InlineData("SCP-093--7")]
    [InlineData("R2-D2")]
    [InlineData("A1-B2")]
    [InlineData("A1-B")]
    [InlineData("O5-2-A")]
    [InlineData("O5-")]
    [InlineData("O5-12345")]
    [InlineData("MP3-player")]
    [InlineData("A4-sized")]
    [InlineData("5-10")]
    [InlineData("1990-1995")]
    [InlineData("555-1234")]
    [InlineData("12-year-old")]
    [InlineData("o5-2")]
    [InlineData("O5a-2")]
    [InlineData("SCP-045-IIII")]
    [InlineData("SCP-IV")]
    [InlineData("SCP-045-iv")]
    [InlineData("SCP-045-IV-")]
    public void AlphanumericTokenRecognizer_RecognizeHyphenatedNumber_OtherShapes_ReturnNull(string token)
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizeHyphenatedNumber(token, 0);

        // Assert
        Assert.Null(spans);
    }

    /// <summary>
    ///     Proves a lower-case prefix before an identifier or a hyphenated number of spelled capitals stays as written and is
    ///     a word of its own: the first spoken span of the tail takes the hyphen, so no hyphen is left between the prefix
    ///     and the spelled letters.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice=am_adam, flag K7.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="spoken">The expected spoken spans, joined by a bar.</param>
    /// <param name="covered">The expected covered source characters, joined by a bar.</param>
    [Theory]
    [InlineData("pre-SCP-035", "S C P|zero three five", "-SCP|-035")]
    [InlineData("Pre-SCP-035", "S C P|zero three five", "-SCP|-035")]
    [InlineData("anti-SCP-4715", "S C P|forty seven fifteen", "-SCP|-4715")]
    [InlineData("post-SCP-1234", "S C P|twelve thirty four", "-SCP|-1234")]
    [InlineData("pre-SCP-093-EX", "S C P|zero nine three|E X", "-SCP|-093|-EX")]
    [InlineData("pre-SCP-035-D", "S C P|zero three five|D", "-SCP|-035|-D")]
    [InlineData("pre-SCP-035's", "S C P|zero three five", "-SCP|-035")]
    [InlineData("pre-WW2", "W W|two", "-WW|2")]
    [InlineData("post-MP3", "M P|three", "-MP|3")]
    [InlineData("non-A-1", "A|one", "-A|-1")]
    [InlineData("iPhone-X2", "X|two", "-X|2")]
    public void AlphanumericTokenRecognizer_RecognizePrefixed_PrefixBeforeSpelledCapitals_IsItsOwnWord(string token, string spoken, string covered)
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizePrefixed(token, 0);

        // Assert
        Assert.NotNull(spans);
        Assert.Equal(spoken, string.Join('|', spans.Select(span => span.Spoken)));
        Assert.Equal(covered, string.Join('|', spans.Select(span => token.Substring(span.Start, span.Length))));
        Assert.True(spans[0].Start > 0);
    }

    /// <summary>Proves the prefix and the spans index the text from the token's start offset.</summary>
    [Fact]
    public void AlphanumericTokenRecognizer_RecognizePrefixed_TokenStart_OffsetsTheSpans()
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizePrefixed("pre-SCP-035", 20);

        // Assert
        Assert.NotNull(spans);
        Assert.Equal((23, 4), (spans[0].Start, spans[0].Length));
        Assert.Equal((27, 4), (spans[1].Start, spans[1].Length));
    }

    /// <summary>Proves other shapes are not a prefixed identifier: an all-capital or over-long prefix, a name that is not spelled capitals, a lower-case or missing tail and the shapes the other recognizers own.</summary>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData("pre-COVID-19")]
    [InlineData("pre-Catch-22")]
    [InlineData("PRE-SCP-035")]
    [InlineData("T-SQL")]
    [InlineData("pre-scp-035")]
    [InlineData("-SCP-035")]
    [InlineData("pre-")]
    [InlineData("pre--SCP-035")]
    [InlineData("interstate-SCP-035")]
    [InlineData("pre2-SCP-035")]
    [InlineData("pre-SCP-")]
    [InlineData("pre-SCP")]
    [InlineData("pre-SCP-12345")]
    [InlineData("pre-1990")]
    [InlineData("SCP-035")]
    [InlineData("MP3")]
    public void AlphanumericTokenRecognizer_RecognizePrefixed_OtherShapes_ReturnNull(string token)
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizePrefixed(token, 0);

        // Assert
        Assert.Null(spans);
    }

    /// <summary>Proves the numerals from 1 to 39 are read in their canonical form, each value from the independent subtractive table.</summary>
    [Fact]
    public void AlphanumericTokenRecognizer_TryReadRomanNumeral_CanonicalNumerals_GiveTheirValue()
    {
        // Act / Assert
        for (var value = 1; value <= 39; value++)
        {
            Assert.True(AlphanumericTokenRecognizer.TryReadRomanNumeral(RomanReference(value), out var read), RomanReference(value));
            Assert.Equal(value, read);
        }
    }

    /// <summary>
    ///     Proves nothing but a canonical numeral from 1 to 39 is read: over every string of one to five numeral letters (19,607
    ///     strings), exactly the 39 canonical numerals are accepted, so a word that only has numeral letters (<c>MIX</c>,
    ///     <c>DID</c>, <c>MI</c>, <c>DC</c>, <c>CD</c>, <c>MD</c>, <c>CV</c>, <c>LCD</c>, <c>XL</c>) never is.
    /// </summary>
    [Fact]
    public void AlphanumericTokenRecognizer_TryReadRomanNumeral_EveryNumeralLetterString_IsReadExactlyWhenCanonicalFrom1To39()
    {
        // Arrange
        var canonical = Enumerable.Range(1, 39).Select(RomanReference).ToHashSet();
        var current = new List<string> { string.Empty };
        var accepted = 0;
        var total = 0;

        // Act
        for (var length = 1; length <= 5; length++)
        {
            current = [.. current.SelectMany(prefix => new[] { "I", "V", "X", "L", "C", "D", "M" }.Select(letter => prefix + letter))];
            foreach (var token in current)
            {
                total++;
                var read = AlphanumericTokenRecognizer.TryReadRomanNumeral(token, out _);
                Assert.Equal(canonical.Contains(token), read);
                accepted += read ? 1 : 0;
            }
        }

        // Assert
        Assert.Equal(7 + 49 + 343 + 2401 + 16807, total);
        Assert.Equal(canonical.Count(numeral => numeral.Length <= 5), accepted);
    }

    /// <summary>
    ///     Proves the reader with a maximum accepts exactly the canonical numerals up to that maximum: over every string of one to
    ///     five numeral letters, a maximum of 99 reads exactly the 99 canonical numerals (<c>XL</c>, <c>LVIII</c>, <c>XCIX</c>),
    ///     a maximum of 39 reads what the default reader reads, and a maximum below a value refuses it.
    /// </summary>
    [Fact]
    public void AlphanumericTokenRecognizer_TryReadRomanNumeral_WithAMaximum_ReadsExactlyTheCanonicalNumeralsUpToIt()
    {
        // Arrange
        var canonical = Enumerable.Range(1, 99).ToDictionary(RomanReference);
        var current = new List<string> { string.Empty };

        // Act / Assert
        for (var length = 1; length <= 5; length++)
        {
            current = [.. current.SelectMany(prefix => new[] { "I", "V", "X", "L", "C", "D", "M" }.Select(letter => prefix + letter))];
            foreach (var token in current)
            {
                var read = AlphanumericTokenRecognizer.TryReadRomanNumeral(token, AlphanumericTokenRecognizer.MaxSeriesRomanValue, out var value);
                Assert.Equal(canonical.ContainsKey(token), read);
                Assert.Equal(read ? canonical[token] : 0, value);
                Assert.Equal(AlphanumericTokenRecognizer.TryReadRomanNumeral(token, out _), AlphanumericTokenRecognizer.TryReadRomanNumeral(token, 39, out _));
            }
        }

        Assert.False(AlphanumericTokenRecognizer.TryReadRomanNumeral("LVIII", 39, out _));
        Assert.False(AlphanumericTokenRecognizer.TryReadRomanNumeral("XL", 39, out _));
        Assert.False(AlphanumericTokenRecognizer.TryReadRomanNumeral("XIV", 13, out _));
        Assert.True(AlphanumericTokenRecognizer.TryReadRomanNumeral("XIV", 14, out var fourteen));
        Assert.Equal(14, fourteen);
    }

    /// <summary>Proves the tokens that are not numerals in capitals are not read: lower and mixed case, digits, other letters, spaces, and the empty token.</summary>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData("")]
    [InlineData("i")]
    [InlineData("iv")]
    [InlineData("Iv")]
    [InlineData("iV")]
    [InlineData("XIv")]
    [InlineData("IV ")]
    [InlineData(" IV")]
    [InlineData("I V")]
    [InlineData("IV.")]
    [InlineData("4")]
    [InlineData("\u2163")]
    [InlineData("MIX")]
    [InlineData("CIVIL")]
    [InlineData("LIVID")]
    [InlineData("DID")]
    [InlineData("XL")]
    [InlineData("LVII")]
    [InlineData("XXXX")]
    [InlineData("IIII")]
    [InlineData("VX")]
    public void AlphanumericTokenRecognizer_TryReadRomanNumeral_OtherTokens_AreNotRead(string token)
    {
        // Act / Assert
        Assert.False(AlphanumericTokenRecognizer.TryReadRomanNumeral(token, out var value));
        Assert.Equal(0, value);
    }

    /// <summary>Proves the ruler's given names are matched as capitalized words of a closed list, in any case after the first letter, and nothing else is one: not a surname, a sequel, a lower-case word or a plural.</summary>
    /// <param name="word">The word.</param>
    /// <param name="expected">Whether the word is a listed given name.</param>
    [Theory]
    [InlineData("Henry", true)]
    [InlineData("Elizabeth", true)]
    [InlineData("Louis", true)]
    [InlineData("Pius", true)]
    [InlineData("Ramesses", true)]
    [InlineData("HENRY", true)]
    [InlineData("henry", false)]
    [InlineData("Henrys", false)]
    [InlineData("Malcolm", false)]
    [InlineData("Rocky", false)]
    [InlineData("Apollo", false)]
    [InlineData("Ford", false)]
    [InlineData("King", false)]
    [InlineData("", false)]
    public void AlphanumericTokenRecognizer_IsRegnalName_MatchesTheClosedListOfCapitalizedNames(string word, bool expected)
    {
        // Act / Assert
        Assert.Equal(expected, AlphanumericTokenRecognizer.IsRegnalName(word));
    }

    /// <summary>Proves the ruler's titles are matched as capitalized words of a closed list and nothing else is one.</summary>
    /// <param name="word">The word.</param>
    /// <param name="expected">Whether the word is a listed title.</param>
    [Theory]
    [InlineData("King", true)]
    [InlineData("Queen", true)]
    [InlineData("Pope", true)]
    [InlineData("Emperor", true)]
    [InlineData("Pharaoh", true)]
    [InlineData("KING", true)]
    [InlineData("king", false)]
    [InlineData("Kings", false)]
    [InlineData("Prince", false)]
    [InlineData("Henry", false)]
    [InlineData("", false)]
    public void AlphanumericTokenRecognizer_IsRegnalTitle_MatchesTheClosedListOfCapitalizedTitles(string word, bool expected)
    {
        // Act / Assert
        Assert.Equal(expected, AlphanumericTokenRecognizer.IsRegnalTitle(word));
    }

    /// <summary>Proves the designator nouns are matched in any letter case, whole, and nothing else is a designator.</summary>
    /// <param name="word">The word.</param>
    /// <param name="expected">Whether the word is a designator.</param>
    [Theory]
    [InlineData("class", true)]
    [InlineData("Class", true)]
    [InlineData("CLASS", true)]
    [InlineData("Type", true)]
    [InlineData("chapter", true)]
    [InlineData("Appendix", true)]
    [InlineData("Mark", true)]
    [InlineData("Title", true)]
    [InlineData("TITLE", true)]
    [InlineData("Classes", false)]
    [InlineData("Class's", false)]
    [InlineData("Subclass", false)]
    [InlineData("the", false)]
    [InlineData("Henry", false)]
    [InlineData("World", false)]
    [InlineData("", false)]
    public void AlphanumericTokenRecognizer_IsRomanDesignator_MatchesTheClosedClassOfSingularNouns(string word, bool expected)
    {
        // Act / Assert
        Assert.Equal(expected, AlphanumericTokenRecognizer.IsRomanDesignator(word));
    }

    /// <summary>
    ///     Proves the largest numeral after a designator depends on its kind: 99 after a noun that numbers the divisions of a
    ///     written work or of a body of law, 39 after a technical designator, 0 for any other word, in any letter case.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <param name="expected">The expected maximum.</param>
    [Theory]
    [InlineData("Chapter", 99)]
    [InlineData("part", 99)]
    [InlineData("VOLUME", 99)]
    [InlineData("Act", 99)]
    [InlineData("Scene", 99)]
    [InlineData("Book", 99)]
    [InlineData("Section", 99)]
    [InlineData("Appendix", 99)]
    [InlineData("Article", 99)]
    [InlineData("Title", 99)]
    [InlineData("Class", 39)]
    [InlineData("level", 39)]
    [InlineData("Type", 39)]
    [InlineData("Phase", 39)]
    [InlineData("Stage", 39)]
    [InlineData("Tier", 39)]
    [InlineData("Grade", 39)]
    [InlineData("Category", 39)]
    [InlineData("Mark", 39)]
    [InlineData("Size", 0)]
    [InlineData("Titles", 0)]
    [InlineData("Henry", 0)]
    [InlineData("", 0)]
    public void AlphanumericTokenRecognizer_RomanDesignatorMaximum_IsTheLargestNumeralOfTheKind(string word, int expected)
    {
        // Act / Assert
        Assert.Equal(expected, AlphanumericTokenRecognizer.RomanDesignatorMaximum(word));
    }

    /// <summary>Proves a short name and a numeral joined by a hyphen are the spelled letters and the cardinal, the second span starting at the hyphen.</summary>
    /// <param name="token">The token.</param>
    /// <param name="spoken">The expected spoken texts of the spans, joined by a bar.</param>
    [Theory]
    [InlineData("AR-II", "A R|two")]
    [InlineData("MK-IV", "M K|four")]
    [InlineData("SU-XXVII", "S U|twenty seven")]
    [InlineData("F-IV", "F|four")]
    [InlineData("ABC-XXXIX", "A B C|thirty nine")]
    [InlineData("AR-II's", "A R|two")]
    public void AlphanumericTokenRecognizer_RecognizeHyphenatedRoman_NameAndNumeral_AreLettersAndCardinal(string token, string spoken)
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizeHyphenatedRoman(token, 7);

        // Assert
        Assert.Equal(spoken, Spoken(spans));
        Assert.NotNull(spans);
        var hyphen = token.IndexOf('-');
        Assert.Equal((7, hyphen, NormalizationKind.Initialism), (spans[0].Start, spans[0].Length, spans[0].Kind));
        Assert.Equal(7 + hyphen, spans[1].Start);
        Assert.Equal(NormalizationKind.Number, spans[1].Kind);
        Assert.Equal(token.Length - hyphen - (token.EndsWith("'s", StringComparison.Ordinal) ? 2 : 0), spans[1].Length);
    }

    /// <summary>Proves the shapes that are not a name and a numeral are left: a name of numeral letters only, a single-letter or large numeral, a non-canonical one, lower case, and other shapes.</summary>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData("CD-II")]
    [InlineData("X-II")]
    [InlineData("XM-VII")]
    [InlineData("ID-III")]
    [InlineData("AR-I")]
    [InlineData("AR-V")]
    [InlineData("AR-X")]
    [InlineData("AR-XL")]
    [InlineData("AR-LVII")]
    [InlineData("AR-IIII")]
    [InlineData("AR-ii")]
    [InlineData("Ar-II")]
    [InlineData("ar-II")]
    [InlineData("ABCD-II")]
    [InlineData("AR-II-B")]
    [InlineData("AR-II-III")]
    [InlineData("A1-II")]
    [InlineData("AR-")]
    [InlineData("-II")]
    [InlineData("AR--II")]
    [InlineData("AR-II2")]
    [InlineData("T-SQL")]
    [InlineData("CD-ROM")]
    [InlineData("AC-DC")]
    [InlineData("WI-FI")]
    [InlineData("SCP-035")]
    [InlineData("pre-SCP")]
    [InlineData("II")]
    [InlineData("")]
    public void AlphanumericTokenRecognizer_RecognizeHyphenatedRoman_OtherShapes_ReturnNull(string token)
    {
        // Act
        var spans = AlphanumericTokenRecognizer.RecognizeHyphenatedRoman(token, 0);

        // Assert
        Assert.Null(spans);
    }

    /// <summary>Writes a value from 1 to 99 as a Roman numeral, by an independent method (the subtractive table).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The numeral.</returns>
    private static string RomanReference(int value)
    {
        var table = new (int Value, string Numeral)[] { (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") };
        var result = new System.Text.StringBuilder();
        foreach (var (unit, numeral) in table)
        {
            while (value >= unit)
            {
                result.Append(numeral);
                value -= unit;
            }
        }

        return result.ToString();
    }
}
