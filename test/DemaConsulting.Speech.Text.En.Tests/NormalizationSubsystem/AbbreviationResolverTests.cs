using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="AbbreviationResolver"/>: the embedded lexicon, the context cues
///     that choose among the readings of <c>St.</c>, <c>Dr.</c>, <c>Sr.</c> and <c>No.</c>, the
///     neighbor guards, the default-and-count rule, the strict loader and the concurrent use of the
///     default lexicon. Tokens come from the real tokenizer through the test harness.
/// </summary>
public sealed class AbbreviationResolverTests
{
    /// <summary>Resolves the first token of <paramref name="text"/> that starts with <paramref name="word"/>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="word">The start of the candidate token.</param>
    /// <returns>Whether it resolved, and the resolution.</returns>
    private static (bool Found, AbbreviationMatch Match) Resolve(string text, string word)
    {
        var tokens = NormalizationHarness.Tokenize(text);
        var index = Array.FindIndex(tokens, token => token.In(text).StartsWith(word, StringComparison.Ordinal));
        Assert.True(index >= 0, $"no token starts with '{word}' in '{text}'");
        var found = AbbreviationResolver.Default.TryResolve(text, tokens, index, out var match);
        return (found, match);
    }

    /// <summary>Proves a representative lexicon form of each kind resolves to its spoken form in a neutral context; the other forms are rows of the golden file.</summary>
    /// <param name="text">A sentence containing the form.</param>
    /// <param name="word">The start of the form's token.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Rev. Smith left.", "Rev.", "Reverend")]
    [InlineData("Mrs Smith left.", "Mrs", "Missus")]
    [InlineData("Walk down Elm Ln. today.", "Ln", "Lane")]
    [InlineData("Acme Ltd. today.", "Ltd", "Limited")]
    [InlineData("Say it viz. now.", "viz", "namely")]
    [InlineData("Read Vol. 2 now.", "Vol", "Volume")]
    [InlineData("E.g. apples are good.", "E.g.", "For example")]
    [InlineData("Price n/a today.", "n/a", "not applicable")]
    [InlineData("The 200 sq. ft. room is big.", "sq", "square")]
    [InlineData("The 200 sq. ft. room is big.", "ft", "feet")]
    public void AbbreviationResolver_TryResolve_ListedForm_ReturnsSpokenForm(string text, string word, string spoken)
    {
        // Act
        var (found, match) = Resolve(text, word);

        // Assert
        Assert.True(found, $"'{word}' in '{text}' was not recognized");
        Assert.Equal(spoken, match.Spoken);
        Assert.False(match.UsedDefault);
    }

    /// <summary>Proves only the listed name suffixes and credentials continue a name, with or without their final period.</summary>
    /// <param name="word">The token's text.</param>
    /// <param name="expected">Whether the token continues a name.</param>
    [Theory]
    [InlineData("Jr.", true)]
    [InlineData("Ph.D", true)]
    [InlineData("Ave", false)]
    [InlineData("jr", false)]
    public void AbbreviationResolver_IsNameContinuation_ListedFormsOnly(string word, bool expected)
    {
        // Arrange: the word is the token that follows "x"
        var text = "x " + word;
        var tokens = NormalizationHarness.Tokenize(text);

        // Act / Assert
        Assert.Equal(expected, AbbreviationResolver.IsNameContinuation(text, tokens, 1));
    }

    /// <summary>Proves the neighbor cues flip the reading of the ambiguous abbreviations in both directions.</summary>
    /// <param name="text">The text.</param>
    /// <param name="word">The start of the candidate token.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Visit Elm St. today", "St", "Street")]
    [InlineData("Mount St. Elias erupted.", "St", "Saint")]
    [InlineData("Dr. Smith lives here.", "Dr", "Doctor")]
    [InlineData("Maple Dr. He likes it.", "Dr", "Drive")]
    [InlineData("Sr. Maria prayed.", "Sr", "Sister")]
    [InlineData("John Smith Sr. He left.", "Sr", "Senior")]
    public void AbbreviationResolver_TryResolve_AmbiguousForm_FollowsTheNeighborCues(string text, string word, string spoken)
    {
        // Act
        var (found, match) = Resolve(text, word);

        // Assert
        Assert.True(found);
        Assert.Equal(spoken, match.Spoken);
    }

    /// <summary>Proves the second abbreviation of <c>St. Patrick's St.</c> reads as Street (a possessive before it is skipped).</summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_PossessiveBeforeAbbreviation_IsSkippedForContext()
    {
        // Arrange
        const string text = "St. Patrick's St. is closed.";
        var tokens = NormalizationHarness.Tokenize(text);
        var second = Array.FindLastIndex(tokens, token => token.In(text).StartsWith("St", StringComparison.Ordinal));

        // Act
        var found = AbbreviationResolver.Default.TryResolve(text, tokens, second, out var match);

        // Assert
        Assert.True(found);
        Assert.Equal("Street", match.Spoken);
        Assert.Equal(AbbreviationClass.Suffix, match.Class);
    }

    /// <summary>Proves <c>No.</c> is the number before a digit and the plain word otherwise.</summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_No_IsNumberBeforeDigitAndWordOtherwise()
    {
        // Act
        var (_, beforeDigit) = Resolve("No. 5 is here.", "No");
        var (_, beforeWord) = Resolve("No. I don't know.", "No");

        // Assert
        Assert.Equal("Number", beforeDigit.Spoken);
        Assert.Equal(AbbreviationClass.Prefix, beforeDigit.Class);
        Assert.Equal(AbbreviationClass.Word, beforeWord.Class);
        Assert.False(beforeDigit.UsedDefault || beforeWord.UsedDefault);
    }

    /// <summary>Proves the neighbor guards switch rows on and off.</summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_Guards_RestrictReadingsToTheirContext()
    {
        // Act / Assert: Ft. needs a capitalized next word and no number before it
        Assert.True(Resolve("Ft. Worth is big.", "Ft").Found);
        Assert.False(Resolve("It is 5 Ft. Smith nearby.", "Ft").Found);
        Assert.False(Resolve("Ft. lower is big.", "Ft").Found);

        // Fig. and Vol. need a digit next
        Assert.True(Resolve("See Fig. 3 now.", "Fig").Found);
        Assert.False(Resolve("Fig. leaves fall.", "Fig").Found);
        Assert.False(Resolve("Vol. alone fell.", "Vol").Found);

        // titles written without a period need a capitalized next word
        Assert.True(Resolve("Mr Smith left.", "Mr").Found);
        Assert.False(Resolve("Mr alone left.", "Mr").Found);
        Assert.False(Resolve("Ms is fine.", "Ms").Found);
    }

    /// <summary>Proves the date guards restrict the month and weekday readings: a prefix reading needs a date next, <c>Mar.</c> and <c>Sun.</c> need a number before them, and only ASCII digits count.</summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_DateGuards_RestrictMonthAndWeekdayReadings()
    {
        // Assert: a date next makes the prefix reading
        var (marchFound, march) = Resolve("Mar. 5 is late.", "Mar");
        Assert.True(marchFound);
        Assert.Equal("March", march.Spoken);
        Assert.Equal(AbbreviationClass.Prefix, march.Class);
        var (sundayFound, sunday) = Resolve("Sun. Mar. 5 is late.", "Sun");
        Assert.True(sundayFound);
        Assert.Equal(AbbreviationClass.Prefix, sunday.Class);

        // Assert: Mar. and Sun. have no unguarded reading: bare, they are left alone (the verb, the star)
        Assert.False(Resolve("Mar.", "Mar").Found);
        Assert.False(Resolve("Do not Mar. the floor.", "Mar").Found);
        Assert.False(Resolve("Sun.", "Sun").Found);
        Assert.False(Resolve("The Sun. rose.", "Sun").Found);

        // Assert: a number before them makes the suffix reading
        var (afterNumber, suffixMarch) = Resolve("5 Mar.", "Mar");
        Assert.True(afterNumber);
        Assert.Equal(AbbreviationClass.Suffix, suffixMarch.Class);
        var (sunAfter, suffixSun) = Resolve("5 Sun.", "Sun");
        Assert.True(sunAfter);
        Assert.Equal(AbbreviationClass.Suffix, suffixSun.Class);

        // Assert: the other months and weekdays take the suffix reading when no date follows, the prefix reading when one does
        Assert.Equal(AbbreviationClass.Suffix, Resolve("in Dec. She left.", "Dec").Match.Class);
        Assert.Equal(AbbreviationClass.Prefix, Resolve("Dec. 25 is near.", "Dec").Match.Class);
        Assert.Equal(AbbreviationClass.Suffix, Resolve("He left Mon. He came.", "Mon").Match.Class);
        Assert.Equal(AbbreviationClass.Prefix, Resolve("Mon. 5 Jan is near.", "Mon").Match.Class);
        Assert.Equal(AbbreviationClass.Prefix, Resolve("Sat. Jan. 5 is near.", "Sat").Match.Class);

        // Assert: only ASCII digits make a date (an Arabic-Indic digit does not), for both guards
        Assert.Equal(AbbreviationClass.Suffix, Resolve("Dec. \u0665 is odd.", "Dec").Match.Class);
        Assert.False(Resolve("\u0665 Mar.", "Mar").Found);
        Assert.False(Resolve("\uFF15 Sun.", "Sun").Found);

        // Assert: the loader accepts the new guard names, alone and joined, and still rejects an unknown one
        var resolver = AbbreviationResolver.FromTsv(new StringReader(
            Header + "Zz.\tZed\tprefix\tno\tnext-date+prev-number\tn\nZz.\tZed\tsuffix\tyes\t-\tn\n"));
        Assert.Equal(2, resolver.Count);
        Assert.Throws<InvalidDataException>(() => AbbreviationResolver.FromTsv(new StringReader(Header + "Zz.\tZed\tprefix\tyes\tnext-time\tn\n")));
    }

    /// <summary>
    ///     Proves every month and weekday abbreviation of an independent expected table resolves to its full name: before a date as a
    ///     prefix reading, after a number as a suffix reading, with the documented guards for a bare <c>Mar.</c> and <c>Sun.</c>,
    ///     the period-less months before a digit, and the words that are never abbreviations.
    /// </summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_MonthAndWeekdayAbbreviations_ResolveToFullNamesInDateAndNonDateContexts()
    {
        // Arrange: the expected table is written out here, independent of the lexicon and of the numeric recognizer
        (string Abbreviation, string FullName)[] months =
        [
            ("Jan", "January"), ("Feb", "February"), ("Mar", "March"), ("Apr", "April"), ("Jun", "June"), ("Jul", "July"),
            ("Aug", "August"), ("Sep", "September"), ("Sept", "September"), ("Oct", "October"), ("Nov", "November"), ("Dec", "December"),
        ];
        (string Abbreviation, string FullName)[] weekdays =
        [
            ("Mon", "Monday"), ("Tue", "Tuesday"), ("Tues", "Tuesday"), ("Wed", "Wednesday"), ("Thu", "Thursday"),
            ("Thur", "Thursday"), ("Thurs", "Thursday"), ("Fri", "Friday"), ("Sat", "Saturday"), ("Sun", "Sunday"),
        ];

        foreach (var (abbreviation, fullName) in months.Concat(weekdays))
        {
            // Act
            var (datedFound, dated) = Resolve($"It was {abbreviation}. 5 then.", abbreviation);
            var (numberedFound, numbered) = Resolve($"It was 5 {abbreviation}.", abbreviation);

            // Assert: in a date context the abbreviation is read as the prefix of the date; after a number it is read as a suffix
            Assert.True(datedFound, abbreviation);
            Assert.Equal(fullName, dated.Spoken);
            Assert.Equal(AbbreviationClass.Prefix, dated.Class);
            Assert.True(numberedFound, abbreviation);
            Assert.Equal(fullName, numbered.Spoken);
            Assert.Equal(AbbreviationClass.Suffix, numbered.Class);
        }

        // Assert: a clause-final month or weekday takes the suffix reading, and a period-less month before a digit the prefix reading
        var (clauseEnd, january) = Resolve("It was Jan.", "Jan");
        Assert.True(clauseEnd);
        Assert.Equal(("January", AbbreviationClass.Suffix), (january.Spoken, january.Class));
        var (fridayFound, friday) = Resolve("He left Fri.", "Fri");
        Assert.True(fridayFound);
        Assert.Equal(("Friday", AbbreviationClass.Suffix), (friday.Spoken, friday.Class));
        var (bareFound, bare) = Resolve("Sept 11 was sad.", "Sept");
        Assert.True(bareFound);
        Assert.Equal(("September", AbbreviationClass.Prefix), (bare.Spoken, bare.Class));

        // Assert: outside a date context a bare Mar. and Sun. stay as written, May is a word, and lowercase or period-less
        // weekdays and months without a date are left alone
        Assert.False(Resolve("They Mar. it.", "Mar").Found);
        Assert.False(Resolve("The Sun. It rose.", "Sun").Found);
        Assert.False(Resolve("May 5 is near.", "May").Found);
        Assert.False(Resolve("jan. 5 is near.", "jan").Found);
        Assert.False(Resolve("Mon 5 is near.", "Mon").Found);
        Assert.False(Resolve("Jan is near.", "Jan").Found);
    }

    /// <summary>Proves a resolution that fell back to the default, or chose with both cues present, is flagged for counting; clear ones are not.</summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_InconclusiveContext_UsesDefaultAndIsCounted()
    {
        // Act
        var (_, neither) = Resolve("They St. said so.", "St");
        var (_, both) = Resolve("Go see Jones St. Smith", "St");
        var (_, clear) = Resolve("Dr. Smith lives here.", "Dr");
        var (_, drNeither) = Resolve("They Dr. said so.", "Dr");

        // Assert
        Assert.Equal("Street", neither.Spoken);
        Assert.True(neither.UsedDefault);
        Assert.Equal("Saint", both.Spoken);
        Assert.True(both.UsedDefault);
        Assert.False(clear.UsedDefault);
        Assert.Equal("Doctor", drNeither.Spoken);
        Assert.True(drNeither.UsedDefault);
    }

    /// <summary>Proves the word-plus-period token shape is reported, and a whole-token form is not.</summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_PeriodShapes_AreReported()
    {
        // Act
        var (_, separate) = Resolve("Walk down Elm Ave. today.", "Ave");
        var (_, whole) = Resolve("Mr. Smith left.", "Mr.");

        // Assert
        Assert.True(separate.IncludesPeriodToken);
        Assert.False(whole.IncludesPeriodToken);
    }

    /// <summary>Proves a single-letter initial before a name or another initial is the letter, and before a sentence-starting word it is not.</summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_Initials_ResolveOnlyBeforeNames()
    {
        // Act
        var (foundName, name) = Resolve("J. Smith left.", "J.");
        var (foundInitial, initial) = Resolve("A. B. Jones left.", "A.");
        var (foundStarter, _) = Resolve("Add vitamin C. The end.", "C.");

        // Assert
        Assert.True(foundName);
        Assert.Equal("J", name.Spoken);
        Assert.Equal(AbbreviationClass.Prefix, name.Class);
        Assert.True(foundInitial);
        Assert.Equal("A", initial.Spoken);
        Assert.False(foundStarter);
    }

    /// <summary>
    ///     Proves the title and noun rows added for the word-probe findings resolve in a neutral context, with the guards of the
    ///     title forms that collide with a word: <c>Rep. of Ireland</c> and a lower-case word after <c>Hon.</c>, <c>Fr.</c>, <c>Del.</c>
    ///     and <c>Sec.</c> do not resolve, and <c>Sec.</c> after a number is the unit, not a title.
    /// </summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_TitleAndNounRows_ResolveWithTheirGuards()
    {
        // Assert: the title family and the nouns, each read in full
        (string Text, string Word, string Spoken)[] rows =
        [
            ("Rep. Smith voted.", "Rep", "Representative"), ("The Reps. Smith and Jones voted.", "Reps", "Representatives"),
            ("Hon. Brown presided.", "Hon", "Honorable"), ("Brig. Hart spoke.", "Brig", "Brigadier"), ("Det. Jones spoke.", "Det", "Detective"),
            ("Pvt. Lee spoke.", "Pvt", "Private"), ("Cdr. Ray spoke.", "Cdr", "Commander"), ("Insp. Gadget spoke.", "Insp", "Inspector"),
            ("Atty. Gray spoke.", "Atty", "Attorney"), ("Msgr. Kelly spoke.", "Msgr", "Monsignor"), ("Fr. Tuck spoke.", "Fr", "Father"),
            ("Amb. Rice spoke.", "Amb", "Ambassador"), ("Del. Wu spoke.", "Del", "Delegate"), ("Sec. Clark spoke.", "Sec", "Secretary"),
            ("The Govt. spoke.", "Govt", "Government"), ("The govt. spoke.", "govt", "government"), ("The Univ. spoke.", "Univ", "University"),
            ("The Avg. rose.", "Avg", "Average"), ("The avg. rose.", "avg", "average"), ("The Incl. rose.", "Incl", "Including"),
            ("The incl. rose.", "incl", "including"), ("Qty. 5 only.", "Qty", "Quantity"), ("Qty 5 only.", "Qty", "Quantity"),
            ("QTY 5 only.", "QTY", "Quantity"), ("A qty. of 5.", "qty", "quantity"),
        ];
        foreach (var (text, word, spoken) in rows)
        {
            var (found, match) = Resolve(text, word);
            Assert.True(found, text);
            Assert.Equal(spoken, match.Spoken);
            Assert.False(match.UsedDefault, text);
        }

        // Assert: the guards keep the titles off ordinary words and units
        Assert.False(Resolve("The Rep. of Ireland won.", "Rep").Found);
        Assert.False(Resolve("The Hon. lady spoke.", "Hon").Found);
        Assert.False(Resolve("The Fr. is lower.", "Fr").Found);
        Assert.False(Resolve("The Del. is lower.", "Del").Found);
        Assert.False(Resolve("The Sec. of state.", "Sec").Found);
        Assert.False(Resolve("In 5 Sec. Clark came.", "Sec").Found);
    }

    /// <summary>
    ///     Proves the world war initialisms of the table resolve to words in their letter and digit forms, with no ambiguity, and
    ///     that a form without a row (<c>WWE</c>, <c>WWIV</c>, <c>WW4</c>) does not resolve.
    /// </summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_WorldWarForms_ResolveToWords()
    {
        // Assert: each listed form, in a neutral context
        (string Word, string Spoken)[] rows =
        [
            ("WWI", "World War one"), ("WWII", "World War two"), ("WWIII", "World War three"),
            ("WW1", "World War one"), ("WW2", "World War two"), ("WW3", "World War three"),
        ];
        foreach (var (word, spoken) in rows)
        {
            var (found, match) = Resolve($"The {word} veterans left.", word);
            Assert.True(found, word);
            Assert.Equal(spoken, match.Spoken);
            Assert.False(match.UsedDefault, word);
        }

        // Assert: forms with no row are left to the other rules
        foreach (var word in new[] { "WWE", "WWIV", "WW4", "WWw2" })
        {
            Assert.False(Resolve($"The {word} veterans left.", word).Found, word);
        }
    }

    /// <summary>
    ///     Proves the lower-case chat abbreviations of the table resolve, though they have neither a period nor a slash: each of the
    ///     nine forms in its lower-case, capitalized and shouted spelling is spoken in full (<c>omg</c> as its letters), the form
    ///     also resolves before a comma, a period or the end of the text, and is never counted as ambiguous.
    ///     Origin: Word-probe listening 2026-12-07, kokoro-onnx-v1_0-en, voice=am_adam, item 20 (<c>fwiw</c> read as a word); the
    ///     sentences here are authored for the test.
    /// </summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_ChatAbbreviations_ResolveInEveryCaseForm()
    {
        // Arrange: (lower-case form, spoken in lower case)
        (string Form, string Spoken)[] forms =
        [
            ("fwiw", "for what it's worth"), ("imo", "in my opinion"), ("imho", "in my humble opinion"), ("tbh", "to be honest"),
            ("btw", "by the way"), ("afaik", "as far as I know"), ("afaict", "as far as I can tell"), ("iirc", "if I recall correctly"),
            ("omg", "O M G"),
        ];

        // Act / Assert
        foreach (var (form, spoken) in forms)
        {
            var capitalized = char.ToUpperInvariant(form[0]) + form[1..];
            var expectedCapitalized = form == "omg" ? spoken : char.ToUpperInvariant(spoken[0]) + spoken[1..];
            foreach (var (written, expected) in new[] { (form, spoken), (capitalized, expectedCapitalized), (form.ToUpperInvariant(), expectedCapitalized) })
            {
                foreach (var text in new[] { $"Well {written} it is.", $"Well {written}, it is.", $"It is so {written}.", $"It is so {written}" })
                {
                    var (found, match) = Resolve(text, written);
                    Assert.True(found, text);
                    Assert.Equal(expected, match.Spoken);
                    Assert.False(match.UsedDefault, text);
                    Assert.Equal(AbbreviationClass.Free, match.Class);
                }
            }
        }
    }

    /// <summary>
    ///     Proves the lower-case and capitalized forms of <c>cli</c> resolve to the letters (spoken as <c>C L I</c>, free class, never the
    ///     default fallback), before a comma, a period and the end of the text, that the all-capitals <c>CLI</c> is a row of the initialism
    ///     table and not of this one, and that words that merely start like it (<c>client</c>, <c>click</c>, <c>clip</c>, <c>Clio</c>) are not resolved.
    ///     Origin: owner listening of issue #119 (<c>CLI</c> read as a word); the sentences here are authored for the test.
    /// </summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_CliAbbreviation_ResolvesInLowerCaseAndCapitalizedForm()
    {
        // Act / Assert: the two forms of the table resolve in every position
        foreach (var written in new[] { "cli", "Cli" })
        {
            foreach (var text in new[] { $"Well {written} it is.", $"Well {written}, it is.", $"It is the {written}.", $"It is the {written}" })
            {
                var (found, match) = Resolve(text, written);
                Assert.True(found, text);
                Assert.Equal("C L I", match.Spoken);
                Assert.False(match.UsedDefault, text);
                Assert.Equal(AbbreviationClass.Free, match.Class);
            }
        }

        // Assert: the shouted form belongs to the initialism table, and look-alike words are not resolved
        Assert.False(Resolve("Well CLI it is.", "CLI").Found);
        foreach (var word in new[] { "client", "click", "clip", "Clio", "clips" })
        {
            Assert.False(Resolve($"Well {word} it is.", word).Found, word);
        }
    }

    /// <summary>
    ///     Proves a plain lower-case word is not resolved: ordinary words, words that start with the letter of a chat abbreviation or
    ///     have its length, and near-misses of the forms do not resolve.
    /// </summary>
    [Fact]
    public void AbbreviationResolver_TryResolve_PlainLowerCaseWords_AreNotResolved()
    {
        // Arrange: words with the first letters (a b f i o t) and lengths (3 to 6) of the bare forms, and near-misses
        string[] words = ["the", "it", "in", "bat", "tab", "oat", "bit", "fit", "imp", "fwi", "fwiwx", "btwn", "tbhs", "afai", "afaikk", "irc", "omgs", "bye", "ten", "ant"];
        var text = string.Join(' ', words);
        var tokens = NormalizationHarness.Tokenize(text);
        var resolver = AbbreviationResolver.Default;

        // Act / Assert: none resolves
        for (var index = 0; index < tokens.Length; index++)
        {
            Assert.False(resolver.TryResolve(text, tokens, index, out _), words[index]);
        }
    }

    /// <summary>
    ///     Proves ordinary words, lower-case words and words that merely start like a form are not abbreviations, among them the
    ///     forms without their period or in lower case of the title and noun rows (<c>reps</c>, <c>rep</c>, <c>sec</c>, <c>Avg</c>, <c>Govt</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="word">The start of the token.</param>
    [Theory]
    [InlineData("A mister came.", "mister")]
    [InlineData("Doctors work.", "Doctors")]
    [InlineData("a very long unlisted expression here.", "expression")]
    [InlineData("Do ten reps today.", "reps")]
    [InlineData("The rep said so.", "rep")]
    [InlineData("A hon came.", "hon")]
    [InlineData("The sec hand moved.", "sec")]
    [InlineData("Avg price rose.", "Avg")]
    [InlineData("Govt policy changed.", "Govt")]
    public void AbbreviationResolver_TryResolve_OrdinaryWords_AreNotAbbreviations(string text, string word)
    {
        // Act
        var (found, _) = Resolve(text, word);

        // Assert
        Assert.False(found);
    }

    /// <summary>Proves a lexicon with several readings but no prefix/suffix pair is decided by its default.</summary>
    [Fact]
    public void AbbreviationResolver_FromTsv_NonPairAlternatives_UseDefaultWithoutCounting()
    {
        // Arrange: Fr. is a free reading or a word reading; no prefix/suffix pair to weigh
        var resolver = AbbreviationResolver.FromTsv(new StringReader(Header + "Fr.\tFriar\tfree\tyes\t-\tn\nFr.\tFr\tword\tno\t-\tn\n"));
        const string text = "See Fr. Tuck.";
        var tokens = NormalizationHarness.Tokenize(text);

        // Act
        var found = resolver.TryResolve(text, tokens, 1, out var match);

        // Assert
        Assert.True(found);
        Assert.Equal("Friar", match.Spoken);
        Assert.False(match.UsedDefault);
    }

    /// <summary>Proves the loader accepts comments, blank lines, CRLF endings and a custom table.</summary>
    [Fact]
    public void AbbreviationResolver_FromTsv_CommentsBlankLinesAndCrLf_AreAccepted()
    {
        // Arrange
        var content = "# comment\r\n\r\n" + Header.Replace("\n", "\r\n") + "Zz.\tZed\tprefix\tyes\t-\tnote\r\n";

        // Act
        var resolver = AbbreviationResolver.FromTsv(new StringReader(content));

        // Assert
        Assert.Equal(1, resolver.Count);
    }

    /// <summary>Proves malformed rows are rejected with an error that names the one-based line number.</summary>
    /// <param name="body">The rows after the header.</param>
    /// <param name="expectedLine">The line number the message must name.</param>
    [Theory]
    [InlineData("A.\tAy\tprefix\tyes\t-\n", 5)]
    [InlineData("\tAy\tprefix\tyes\t-\tn\n", 5)]
    [InlineData("A.\t\tprefix\tyes\t-\tn\n", 5)]
    [InlineData("A.\tAy\tsideways\tyes\t-\tn\n", 5)]
    [InlineData("A.\tAy\tprefix\tmaybe\t-\tn\n", 5)]
    [InlineData("B.\tBee\tprefix\tyes\t-\tn\nA.\tAy\tprefix\tyes\t-\tn\nA.\tAy\tprefix\tyes\t-\tn\n", 7)]
    [InlineData("A.\tAy\tprefix\tyes\t-\tn\nA.\tAyy\tsuffix\tyes\t-\tn\n", 5)]
    [InlineData("A.\tAy\tprefix\tno\t-\tn\n", 5)]
    public void AbbreviationResolver_FromTsv_MalformedRow_ThrowsInvalidDataExceptionNamingTheLine(string body, int expectedLine)
    {
        // Arrange: comment lines are lines 1-3, the header is line 4 and the first data row is line 5
        var content = "# one\n# two\n# three\n" + Header + body;

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => AbbreviationResolver.FromTsv(new StringReader(content)));

        // Assert
        Assert.Contains($"Line {expectedLine}", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a null reader is rejected.</summary>
    [Fact]
    public void AbbreviationResolver_FromTsv_NullReader_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => AbbreviationResolver.FromTsv(null!));
    }

    /// <summary>Proves many threads racing on the first lookups all get the documented resolutions, the same as a sequential lookup.</summary>
    [Fact]
    public async Task AbbreviationResolver_TryResolve_ConcurrentFirstLookups_ReturnDocumentedResolutions()
    {
        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => Task.Run(
            () =>
            {
                var title = Resolve("Dr. Smith lives here.", "Dr");
                var street = Resolve("They live on Maple Dr. He likes it.", "Dr");
                var month = Resolve("Jan. 5 is cold.", "Jan");
                return (title.Found, title.Match.Spoken, title.Match.Class, street.Match.Spoken, street.Match.Class, month.Match.Spoken);
            },
            TestContext.Current.CancellationToken)));

        // Assert
        Assert.All(results, result => Assert.Equal((true, "Doctor", AbbreviationClass.Prefix, "Drive", AbbreviationClass.Suffix, "January"), result));
    }

    /// <summary>The header line of a lexicon, used to build small custom tables.</summary>
    private const string Header = "form\tspoken\tclass\tdefault\tguard\tnote\n";
}
