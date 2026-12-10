using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="AcronymRecognizer"/>: case sensitivity, the shouting guard, the
///     vowel-less rule, dotted and ampersand forms, the strict loader and the default lexicon.
/// </summary>
public sealed class AcronymRecognizerTests
{
    /// <summary>The header line of a lexicon, used to build small custom tables.</summary>
    private const string Header = "form\tspoken\tambiguous\n";

    /// <summary>Recognizes a token with the default lexicon.</summary>
    /// <param name="token">The token.</param>
    /// <param name="shouting">Whether the sentence is all capitals.</param>
    /// <returns>Whether it was recognized, and the match.</returns>
    private static (bool Found, AcronymMatch Match) Recognize(string token, bool shouting = false)
    {
        var found = AcronymRecognizer.Default.TryRecognize(token, shouting, out var match);
        return (found, match);
    }

    /// <summary>
    ///     Proves the listed initialisms are recognized only in their exact case. The lower-case and capitalized forms of <c>CLI</c>
    ///     are not recognized here: they are rows of the abbreviation table (see <c>AbbreviationResolver</c>), so the recognizer's
    ///     case policy is the same for every listed form.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="recognized">Whether it must be recognized.</param>
    [Theory]
    [InlineData("US", true)]
    [InlineData("us", false)]
    [InlineData("Us", false)]
    [InlineData("FBI", true)]
    [InlineData("It", false)]
    [InlineData("CLI", true)]
    [InlineData("cli", false)]
    [InlineData("Cli", false)]
    public void AcronymRecognizer_TryRecognize_CaseVariants_AreCaseSensitive(string token, bool recognized)
    {
        // Act
        var (found, _) = Recognize(token);

        // Assert
        Assert.Equal(recognized, found);
    }

    /// <summary>Proves a recognized initialism is spoken as its capital letters separated by spaces.</summary>
    /// <param name="token">The token.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("FBI", "F B I")]
    [InlineData("ASAP", "A S A P")]
    [InlineData("NYC", "N Y C")]
    [InlineData("KIA", "K I A")]
    [InlineData("MIA", "M I A")]
    [InlineData("POW", "P O W")]
    [InlineData("ETA", "E T A")]
    [InlineData("WWI", "W W I")]
    [InlineData("WWII", "W W I I")]
    [InlineData("CLI", "C L I")]
    public void AcronymRecognizer_TryRecognize_Initialism_IsSpokenLetterByLetter(string token, string spoken)
    {
        // Act
        var (found, match) = Recognize(token);

        // Assert
        Assert.True(found);
        Assert.Equal(spoken, match.Spoken);
        Assert.False(match.TokenEndsWithPeriod);
    }

    /// <summary>Proves the shape tests behind the shouted-run guard: only the listed ambiguous words are ambiguous, and a word is shaped like an initialism when it is listed, vowel-less or Roman-numeral-shaped.</summary>
    /// <param name="token">The token.</param>
    /// <param name="ambiguous">Whether the token is a listed ambiguous word.</param>
    /// <param name="initialismShape">Whether the token has the shape of an initialism.</param>
    [Theory]
    [InlineData("AM", true, true)]
    [InlineData("US", true, true)]
    [InlineData("IT", true, true)]
    [InlineData("POW", true, true)]
    [InlineData("FBI", false, true)]
    [InlineData("CLI", false, true)]
    [InlineData("HTTP", false, true)]
    [InlineData("MIX", false, true)]
    [InlineData("FOR", false, false)]
    [InlineData("CHARLES", false, false)]
    [InlineData("NASA", false, false)]
    [InlineData("LE", false, false)]
    [InlineData("am", false, false)]
    [InlineData("I", false, false)]
    [InlineData("BY", false, false)]
    [InlineData("MY", false, false)]
    [InlineData("WHY", false, false)]
    [InlineData("SKY", false, false)]
    [InlineData("PSYCH", false, false)]
    [InlineData("NYC", false, true)]
    [InlineData("TV", false, true)]
    public void AcronymRecognizer_Shapes_AmbiguousAndInitialismForms_AreDistinguished(string token, bool ambiguous, bool initialismShape)
    {
        // Act / Assert
        Assert.Equal(ambiguous, AcronymRecognizer.Default.IsAmbiguous(token));
        Assert.Equal(initialismShape, AcronymRecognizer.Default.HasInitialismShape(token));
    }

    /// <summary>
    ///     Proves the closed list of vowel-less English words (no <c>A E I O U</c>) is matched whole and in any letter case, and
    ///     that a vowel-less token that is not a word of the list (an initialism such as <c>NYC</c> or <c>TV</c>), a word with a
    ///     vowel, a plural, a longer word and an empty token are not on it; the vowel-less rule still spells such a word outside a
    ///     shouted run.
    ///     Origin: Proofreader listening, kokoro-onnx-v1_0-en, voice=am_adam, issue 119 additional items (<c>NOTE BY TEST</c>).
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="expected">Whether the token is a vowel-less word of the list.</param>
    [Theory]
    [InlineData("BY", true)]
    [InlineData("by", true)]
    [InlineData("By", true)]
    [InlineData("MY", true)]
    [InlineData("WHY", true)]
    [InlineData("TRY", true)]
    [InlineData("SKY", true)]
    [InlineData("GYM", true)]
    [InlineData("HYMN", true)]
    [InlineData("MYTH", true)]
    [InlineData("SYNC", true)]
    [InlineData("CRYPT", true)]
    [InlineData("PSYCH", true)]
    [InlineData("HMM", true)]
    [InlineData("SHH", true)]
    [InlineData("NYC", false)]
    [InlineData("TV", false)]
    [InlineData("FBI", false)]
    [InlineData("US", false)]
    [InlineData("BYE", false)]
    [InlineData("MYTHS", false)]
    [InlineData("RHYTHM", false)]
    [InlineData("A", false)]
    [InlineData("", false)]
    public void AcronymRecognizer_IsVowellessWord_MatchesTheClosedListWholeAndInAnyCase(string token, bool expected)
    {
        // Act / Assert
        Assert.Equal(expected, AcronymRecognizer.IsVowellessWord(token));
        if (expected && token.All(char.IsUpper))
        {
            // A word of the list is evidence of shouting, never shaped like an initialism
            Assert.False(AcronymRecognizer.Default.HasInitialismShape(token));
        }
    }

    /// <summary>Proves a vowel-less word of the list is still spelled by the rule for unlisted capitals outside a shouted run and left alone in a shouted sentence, as any other vowel-less token.</summary>
    [Fact]
    public void AcronymRecognizer_TryRecognize_VowellessWord_IsSpelledUnlessTheSentenceIsShouted()
    {
        // Act / Assert
        var (found, match) = Recognize("BY");
        Assert.True(found);
        Assert.Equal("B Y", match.Spoken);
        Assert.False(Recognize("BY", shouting: true).Found);
        Assert.False(Recognize("by").Found);
        Assert.False(Recognize("By").Found);
    }

    /// <summary>Proves in an all-capital sentence an ambiguous form is left alone but an unambiguous listed form and a dotted form are still spoken, and the vowel-less rule is suspended.</summary>
    [Fact]
    public void AcronymRecognizer_TryRecognize_ShoutingSentence_LeavesAmbiguousAndRuleSpelledForms()
    {
        // Act / Assert
        Assert.False(Recognize("US", shouting: true).Found);
        Assert.False(Recognize("IT", shouting: true).Found);
        Assert.False(Recognize("AM", shouting: true).Found);
        Assert.False(Recognize("NYC", shouting: true).Found);
        Assert.True(Recognize("FBI", shouting: true).Found);
        Assert.True(Recognize("U.S.", shouting: true).Found);
        Assert.True(Recognize("US", shouting: false).Found);
    }

    /// <summary>Proves unlisted capitals with a vowel, Roman-numeral-shaped capitals, over-long or one-letter tokens, malformed dotted or ampersand shapes, the plural of an acronym read as a word, of a Roman-numeral-shaped or mixed-case form, a single letter or an over-long stem, and a prefix before an acronym read as a word, a mixed-case name, an all-capital, missing or over-long prefix, or a longer hyphenated chain are not initialisms.</summary>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData("NASA")]
    [InlineData("CDXL")]
    [InlineData("MIX")]
    [InlineData("CIVIL")]
    [InlineData("DID")]
    [InlineData("MILD")]
    [InlineData("MMMM")]
    [InlineData("A")]
    [InlineData("BCDFGH")]
    [InlineData("BCDFGHJ")]
    [InlineData("Nyc")]
    [InlineData("U..S")]
    [InlineData("U,S.")]
    [InlineData("a&b")]
    [InlineData("ABCDE&F")]
    [InlineData("NASAs")]
    [InlineData("NATOs")]
    [InlineData("UFOs")]
    [InlineData("IQs")]
    [InlineData("GIs")]
    [InlineData("MCs")]
    [InlineData("VMs")]
    [InlineData("PhDs")]
    [InlineData("Ms")]
    [InlineData("As")]
    [InlineData("BCDFGHJs")]
    [InlineData("anti-NATO")]
    [InlineData("post-NASA")]
    [InlineData("non-ASCII")]
    [InlineData("pre-COVID")]
    [InlineData("Wi-Fi")]
    [InlineData("X-Men")]
    [InlineData("e-mail")]
    [InlineData("T-SQL")]
    [InlineData("PRE-SCP")]
    [InlineData("-SCP")]
    [InlineData("pre-")]
    [InlineData("pre--SCP")]
    [InlineData("pre-SCP-035")]
    [InlineData("pre-SCP-related")]
    [InlineData("interstate-SCP")]
    [InlineData("pre2-SCP")]
    public void AcronymRecognizer_TryRecognize_TokensThatAreNotInitialisms_AreNotRecognized(string token)
    {
        // Act
        var (found, _) = Recognize(token);

        // Assert
        Assert.False(found);
    }

    /// <summary>Proves dotted letter forms are spoken upper-cased and spaced, and report whether the token itself carries the final period.</summary>
    /// <param name="token">The token.</param>
    /// <param name="spoken">The expected spoken form.</param>
    /// <param name="endsWithPeriod">Whether the token ends with the period.</param>
    [Theory]
    [InlineData("U.S.", "U S", true)]
    [InlineData("p.m.", "P M", true)]
    [InlineData("U.S", "U S", false)]
    public void AcronymRecognizer_TryRecognize_DottedLetters_AreSpelled(string token, string spoken, bool endsWithPeriod)
    {
        // Act
        var (found, match) = Recognize(token);

        // Assert
        Assert.True(found);
        Assert.Equal(spoken, match.Spoken);
        Assert.Equal(endsWithPeriod, match.TokenEndsWithPeriod);
    }

    /// <summary>Proves ampersand initialisms are spoken group by group with <c>and</c>, keeping a possessive tail.</summary>
    /// <param name="token">The token.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("AT&T", "A T and T")]
    [InlineData("AT&T\u2019s", "A T and T's")]
    [InlineData("A&B&C", "A and B and C")]
    public void AcronymRecognizer_TryRecognize_AmpersandForms_AreSpelledWithAnd(string token, string spoken)
    {
        // Act
        var (found, match) = Recognize(token);

        // Assert
        Assert.True(found);
        Assert.Equal(spoken, match.Spoken);
    }

    /// <summary>Proves the plural of a listed or vowel-less initialism is recognized with the stem spoken and the plural flag set.</summary>
    /// <param name="token">The token.</param>
    /// <param name="spoken">The expected spoken stem.</param>
    [Theory]
    [InlineData("SCPs", "S C P")]
    [InlineData("CDs", "C D")]
    [InlineData("URLs", "U R L")]
    [InlineData("MPs", "M P")]
    [InlineData("IDs", "I D")]
    [InlineData("ATMs", "A T M")]
    [InlineData("DVDs", "D V D")]
    [InlineData("ETAs", "E T A")]
    [InlineData("KIAs", "K I A")]
    [InlineData("USAs", "U S A")]
    public void AcronymRecognizer_TryRecognize_PluralInitialism_IsSpelledWithPluralFlag(string token, string spoken)
    {
        // Act
        var (found, match) = Recognize(token);

        // Assert
        Assert.True(found);
        Assert.Equal(spoken, match.Spoken);
        Assert.True(match.Plural);
        Assert.False(match.TokenEndsWithPeriod);
    }

    /// <summary>Proves the lower-case plural <c>s</c> shows the sentence is not shouted, so an ambiguous listed stem is still a plural initialism, and a plain token is not a plural.</summary>
    [Fact]
    public void AcronymRecognizer_TryRecognize_PluralInShoutingSentence_IsStillRecognized()
    {
        // Act
        var (found, match) = Recognize("USs", shouting: true);
        var (plainFound, plain) = Recognize("SCP");

        // Assert
        Assert.True(found);
        Assert.True(match.Plural);
        Assert.True(plainFound);
        Assert.False(plain.Plural);
    }

    /// <summary>Proves a lower-case prefix before a listed or vowel-less initialism (or its plural) is recognized with the tail spoken and the prefix length set.</summary>
    /// <param name="token">The token.</param>
    /// <param name="spoken">The expected spoken tail.</param>
    /// <param name="prefixLength">The expected number of characters left as written before the hyphen.</param>
    /// <param name="plural">Whether the tail is a plural.</param>
    [Theory]
    [InlineData("anti-SCP", "S C P", 4, false)]
    [InlineData("pre-SCPs", "S C P", 3, true)]
    [InlineData("ex-FBI", "F B I", 2, false)]
    [InlineData("non-US", "U S", 3, false)]
    [InlineData("post-NSA", "N S A", 4, false)]
    [InlineData("co-CEO", "C E O", 2, false)]
    [InlineData("Pro-EU", "E U", 3, false)]
    [InlineData("pre-WWII", "W W I I", 3, false)]
    [InlineData("post-WWI", "W W I", 4, false)]
    public void AcronymRecognizer_TryRecognize_PrefixedInitialism_IsTheTailSpokenAfterTheWord(string token, string spoken, int prefixLength, bool plural)
    {
        // Act
        var (found, match) = Recognize(token);

        // Assert
        Assert.True(found);
        Assert.Equal(spoken, match.Spoken);
        Assert.Equal(prefixLength, match.PrefixLength);
        Assert.Equal(plural, match.Plural);
    }

    /// <summary>Proves the prefixed initialism is recognized in a shouted sentence, because the lower-case prefix shows it is not shouted.</summary>
    [Fact]
    public void AcronymRecognizer_TryRecognize_PrefixedInitialismInShoutingSentence_IsStillRecognized()
    {
        // Act
        var (found, match) = Recognize("non-US", shouting: true);

        // Assert
        Assert.True(found);
        Assert.Equal(3, match.PrefixLength);
    }

    /// <summary>Proves the loader builds a custom lexicon and the recognizer then uses exactly it.</summary>
    [Fact]
    public void AcronymRecognizer_FromTsv_CustomLexicon_IsUsed()
    {
        // Arrange
        var recognizer = AcronymRecognizer.FromTsv(new StringReader("# c\r\n\r\n" + Header + "NASA\tN A S A\tno\r\nXY\tX Y\tyes\r\n"));

        // Act
        var nasa = recognizer.TryRecognize("NASA", false, out var match);
        var shouted = recognizer.TryRecognize("XY", true, out _);

        // Assert
        Assert.True(nasa);
        Assert.Equal("N A S A", match.Spoken);
        Assert.False(shouted);
    }

    /// <summary>Proves malformed rows are rejected with an error that names the one-based line number.</summary>
    /// <param name="body">The rows after the header.</param>
    [Theory]
    [InlineData("US\tU S\n")]
    [InlineData("us\tU S\tno\n")]
    [InlineData("\tU S\tno\n")]
    [InlineData("US\t\tno\n")]
    [InlineData("US\t U S\tno\n")]
    [InlineData("US\tU S\tmaybe\n")]
    [InlineData("US\tU S\tno\nUS\tU S\tno\n")]
    public void AcronymRecognizer_FromTsv_MalformedRow_ThrowsInvalidDataExceptionNamingTheLine(string body)
    {
        // Arrange: the header is line 1 and the first data row line 2 (the duplicate is reported on line 3)
        var content = Header + body;
        var expected = body.Contains("US\tU S\tno\nUS", StringComparison.Ordinal) ? "Line 3" : "Line 2";

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => AcronymRecognizer.FromTsv(new StringReader(content)));

        // Assert
        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a null reader is rejected and the default lexicon gives the documented recognitions when many threads use it for the first time at once.</summary>
    [Fact]
    public async Task AcronymRecognizer_FromTsvAndDefault_NullReaderAndConcurrentFirstUse_BehaveAsDocumented()
    {
        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => Task.Run(
            () =>
            {
                var us = Recognize("US");
                var lower = Recognize("us");
                return (us.Found, us.Match.Spoken, lower.Found);
            },
            TestContext.Current.CancellationToken)));

        // Assert
        Assert.Throws<ArgumentNullException>(() => AcronymRecognizer.FromTsv(null!));
        Assert.All(results, result => Assert.Equal((true, "U S", false), result));
    }
}
