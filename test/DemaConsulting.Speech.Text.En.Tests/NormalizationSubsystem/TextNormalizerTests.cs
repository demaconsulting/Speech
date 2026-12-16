using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="TextNormalizer"/>, the new normalizer, at its boundary: argument validation, cancellation,
///     user directives, clitics, invisible characters, the issue #128 regression and the alignment contract of the spans it
///     produces. At this stage the decision table reads the numbers (groups T-00 to T-04), so the spoken forms asserted here are those.
/// </summary>
public sealed class TextNormalizerTests
{
    /// <summary>Normalizes a text with the default engine over the real tokenizer's tokens.</summary>
    /// <param name="text">The text.</param>
    /// <param name="dateOrder">The day/month order.</param>
    /// <returns>The aligned result.</returns>
    private static AlignedText Normalize(string text, DateFieldOrder dateOrder = DateFieldOrder.MonthFirst) =>
        NormalizationHarness.NormalizeWith(TextNormalizer.Default, text, dateOrder: dateOrder);

    /// <summary>Asserts the structural part of the alignment contract on every span: ascending, disjoint, whitespace-free, with its idea and rule recorded.</summary>
    /// <param name="aligned">The result.</param>
    private static void AssertContract(AlignedText aligned)
    {
        var end = 0;
        foreach (var span in aligned.Spans)
        {
            Assert.True(span.Start >= end, $"span at {span.Start} overlaps the previous one");
            Assert.DoesNotContain(aligned.Source.Substring(span.Start, span.Length), character => char.IsWhiteSpace(character));
            Assert.DoesNotContain(';', span.Spoken);
            Assert.False(string.IsNullOrEmpty(span.IdeaId), $"span at {span.Start} has no idea");
            Assert.False(string.IsNullOrEmpty(span.RuleId), $"span at {span.Start} has no rule");
            end = span.End;
        }
    }

    /// <summary>Proves a numeric date is spoken in the culture's order and carries its idea and rule.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_NumericDate_IsSpokenWithItsIdeaAndRule()
    {
        // Act
        var monthFirst = Normalize("Due 07/12/2026.");
        var dayFirst = Normalize("Due 07/12/2026.", DateFieldOrder.DayFirst);

        // Assert
        var span = Assert.Single(monthFirst.Spans);
        Assert.Equal(new NormalizedSpan(4, 10, "July twelfth twenty twenty six", NormalizationKind.DateTime) { IdeaId = "I-25", RuleId = "T-00.2" }, span);
        Assert.Equal("Due July twelfth twenty twenty six.", monthFirst.ApplySpokenForms());
        Assert.Equal("Due the seventh of December twenty twenty six.", dayFirst.ApplySpokenForms());
        AssertContract(monthFirst);
    }

    /// <summary>Proves a span that starts a sentence gets the sentence-initial capital (I-67).</summary>
    [Fact]
    public void NormalizationEngine_Normalize_SpanAtTheStartOfASentence_IsCapitalized()
    {
        // Act
        var aligned = Normalize("07/12/2026 is the day.", DateFieldOrder.DayFirst);

        // Assert
        Assert.Equal("The seventh of December twenty twenty six is the day.", aligned.ApplySpokenForms());
        Assert.False(Assert.Single(aligned.Spans).Spelled);
    }

    /// <summary>Proves the sentence-initial capital (I-67) goes to a complete sentence or a heading that starts with a number, and not to a fragment, a written sign or a word that keeps the case of its first letter.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The spoken text.</param>
    [Theory]
    [InlineData("25 people came.", "Twenty five people came.")]
    [InlineData("25 people came", "twenty five people came")]
    [InlineData("1.1 Scope of the Agreement", "One point one Scope of the Agreement")]
    [InlineData("macOS runs on this laptop.", "mac O S runs on this laptop.")]
    [InlineData("@alice thanks for the fix!", "at alice thanks for the fix!")]
    [InlineData("Hwy. 101 was closed.", "Highway one oh one was closed.")]
    [InlineData("\u201C4th. Hudson came.", "\u201CFourth. Hudson came.")]
    public void NormalizationEngine_Normalize_StartOfText_IsCapitalizedOnlyInACompleteSentence(string text, string expected)
    {
        // Act
        var aligned = Normalize(text);

        // Assert
        Assert.Equal(expected, aligned.ApplySpokenForms());
    }

    /// <summary>Proves the medical initialisms of the curated list are spelled, EEG included (it is a dictionary word, so the shape rule would leave it as a word), with its plural and possessive, and that the neighboring initialisms keep their readings (EKG and ECG are left as written here and spelled by the phonemizer, as before).</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The spoken text.</param>
    [Theory]
    [InlineData("The patient's pulse and EEG are tracked during the trial.", "The patient's pulse and E E G are tracked during the trial.")]
    [InlineData("Two EEGs were normal.", "Two E E Gs were normal.")]
    [InlineData("The EEG's trace was flat.", "The E E G's trace was flat.")]
    [InlineData("The EKG, the ECG, the MRI of the CSF were normal.", "The EKG, the ECG, the M R I of the C S F were normal.")]
    public void NormalizationEngine_Normalize_EegAndItsNeighbors_AreSpelled(string text, string expected)
    {
        // Act
        var aligned = Normalize(text);

        // Assert
        AssertContract(aligned);
        Assert.Equal(expected, aligned.ApplySpokenForms());
    }

    /// <summary>Proves several dates in one text are read in one pass, each with its own rule, and the text between them is untouched.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_SeveralDates_AreReadInOnePassWithTheirOwnRules()
    {
        // Arrange
        const string text = "07/12/2026 and 2026-12-07 and 13/13/2024 and 12.25.2024 and 25/12/2024 and 2/30/2026";

        // Act
        var aligned = Normalize(text);

        // Assert
        Assert.Equal(
            "July twelfth twenty twenty six and December seventh twenty twenty six and thirteen slash thirteen slash twenty twenty four and December twenty fifth twenty twenty four and the twenty fifth of December twenty twenty four and February thirtieth twenty twenty six",
            aligned.ApplySpokenForms());
        Assert.Equal(["T-00.2", "T-00.1", "T-00.5", "T-00.3", "T-00.3", "T-00.2"], aligned.Spans.Select(span => span.RuleId));
        Assert.Equal(1, aligned.AmbiguousCount); // R3/Q32: only 07/12/2026 is valid in both orders (decided by the culture's order); every other date has one valid order or a fixed one
        AssertContract(aligned);
    }

    /// <summary>Proves the spans of the text of issue #128 cannot overlap: the sentence once threw an ArgumentException.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_Issue128Sentence_DoesNotThrowAndKeepsSpansDisjoint()
    {
        // Arrange
        const string text = "The crack (~1400km), with ~10m of average slip. Due 07/12/2026.";

        // Act
        var aligned = Normalize(text);

        // Assert
        AssertContract(aligned);
        Assert.Equal(3, aligned.Spans.Count);
        Assert.Equal("about fourteen hundred kilometers", aligned.Spans[0].Spoken);
        Assert.Equal("about ten meters", aligned.Spans[1].Spoken);
        Assert.Equal("I-25", aligned.Spans[2].IdeaId);
        Assert.Equal("T-00.2", aligned.Spans[2].RuleId);
    }

    /// <summary>Proves look-alike characters are folded one unit for one unit: a full-width date is read and its span indexes the original characters.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_FullWidthDigits_AreReadAtTheOffsetsOfTheOriginal()
    {
        // Arrange: Due, a full-width 07/12/2026
        const string text = "Due \uFF10\uFF17/\uFF11\uFF12/\uFF12\uFF10\uFF12\uFF16.";

        // Act
        var aligned = Normalize(text);

        // Assert
        var span = Assert.Single(aligned.Spans);
        Assert.Equal(4, span.Start);
        Assert.Equal(10, span.Length);
        Assert.Equal("July twelfth twenty twenty six", span.Spoken);
    }

    /// <summary>Proves invisible characters become spans in order: nothing for a zero-width space, a soft hyphen, a byte order mark and a combining mark after a digit, one space for a joiner between letters.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_InvisibleCharacters_BecomeDroppedAndSpaceSpans()
    {
        // Act
        var zeroWidth = Normalize("a\u200Bb");
        var joiner = Normalize("a\u200Db");
        var mark = Normalize("\uFEFF07/12/2026\u200B");
        var combining = Normalize("5\u0301 kg");

        // Assert
        var dropped = Assert.Single(zeroWidth.Spans);
        Assert.Equal(new NormalizedSpan(1, 1, string.Empty, NormalizationKind.Dropped) { IdeaId = "I-01", RuleId = "P-01" }, dropped);
        Assert.Equal("ab", zeroWidth.ApplySpokenForms());
        var space = Assert.Single(joiner.Spans);
        Assert.Equal(new NormalizedSpan(1, 1, " ", NormalizationKind.Symbol) { IdeaId = "I-01", RuleId = "P-02" }, space);
        Assert.Equal("a b", joiner.ApplySpokenForms());
        Assert.Equal([NormalizationKind.Dropped, NormalizationKind.DateTime, NormalizationKind.Dropped], mark.Spans.Select(span => span.Kind));
        Assert.Equal("July twelfth twenty twenty six", mark.ApplySpokenForms());
        Assert.Contains(new NormalizedSpan(1, 1, string.Empty, NormalizationKind.Dropped) { IdeaId = "I-01", RuleId = "P-01" }, combining.Spans);
        AssertContract(mark);
    }

    /// <summary>Proves paired underscore emphasis markers are dropped by rule P-03 (R60) and that identifiers keep their underscores.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_UnderscoreEmphasis_IsDroppedAndIdentifiersAreKept()
    {
        // Act
        var plain = Normalize("You have _carte blanche_.");
        var hyphens = Normalize("to-_night_ and _too_-too");
        var punctuation = Normalize("‘_My_, how sweet!’ Wrong._");
        var identifiers = Normalize("Set snake_case, __init__ and _private.");

        // Assert
        Assert.Equal("You have carte blanche.", plain.ApplySpokenForms());
        Assert.All(plain.Spans, span => Assert.Equal(new NormalizedSpan(span.Start, 1, string.Empty, NormalizationKind.Dropped) { IdeaId = "I-02", RuleId = "P-03" }, span));
        Assert.Equal("to-night and too-too", hyphens.ApplySpokenForms());
        Assert.Equal("‘My, how sweet!’ Wrong.", punctuation.ApplySpokenForms());
        Assert.Equal("Set snake underscore case, underscore underscore init underscore underscore and underscore private.", identifiers.ApplySpokenForms());
        AssertContract(hyphens);
    }

    /// <summary>Proves a detached n't after an auxiliary is joined to it by rule P-04 (R61), also across a line break, and that other words keep it.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_DetachedNegation_IsJoinedToItsAuxiliary()
    {
        // Act
        var wrapped = Normalize("I did\n      n’t like it, and we would n't go.");
        var capital = Normalize("Did n’t she? You ca n’t and we wo n't.");
        var other = Normalize("A cat n’t come, and the dog n't go.");

        // Assert
        Assert.Equal("I didn’t like it, and we wouldn't go.", Collapse(wrapped.ApplySpokenForms()));
        Assert.Equal(4, wrapped.Spans.Count);
        Assert.All(wrapped.Spans, span => Assert.Equal("P-04", span.RuleId));
        Assert.Equal([NormalizationKind.Dropped, NormalizationKind.Symbol, NormalizationKind.Dropped, NormalizationKind.Symbol], wrapped.Spans.Select(span => span.Kind));
        Assert.Equal("Didn’t she? You can’t and we won't.", Collapse(capital.ApplySpokenForms()));
        Assert.Empty(other.Spans);
        AssertContract(wrapped);
    }

    /// <summary>Collapses every run of white space to one space.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with single spaces.</returns>
    private static string Collapse(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();

    /// <summary>Proves a numeric shape beyond the size limits is left as written and counted as a fallback, not thrown on.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_NumberBeyondTheLimits_IsCountedAsAFallback()
    {
        // Act
        var aligned = Normalize("See 12345678901234567/1/2024 now");

        // Assert
        Assert.Empty(aligned.Spans);
        Assert.Equal(1, aligned.FallbackCount);
    }

    /// <summary>Proves clitics are classified only when asked.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_Clitics_AreClassifiedOnlyWhenRequested()
    {
        // Act
        var requested = NormalizationHarness.NormalizeWith(TextNormalizer.Default, "It's cold and I don't mind", classifyClitics: true);
        var notRequested = NormalizationHarness.NormalizeWith(TextNormalizer.Default, "It's cold and I don't mind", classifyClitics: false);

        // Assert
        Assert.Equal([CliticKind.Is, CliticKind.Not], requested.Clitics.Select(mark => mark.Kind));
        Assert.Empty(notRequested.Clitics);
    }

    /// <summary>Proves a skip or reading directive leaves the token as written and is counted as applied.</summary>
    /// <param name="kindName">The name of the directive kind.</param>
    [Theory]
    [InlineData("Skip")]
    [InlineData("Reading")]
    public void NormalizationEngine_Normalize_SkipOrReadingDirective_EmitsNothingAndCountsApplied(string kindName)
    {
        // Arrange
        const string text = "US troops";
        var kind = Enum.Parse<TokenDirectiveKind>(kindName);

        // Act
        var aligned = NormalizationHarness.NormalizeWith(TextNormalizer.Default, text, directives: [new TokenDirective(0, kind, null)]);

        // Assert
        Assert.Empty(aligned.Spans);
        Assert.Empty(aligned.Pronunciations);
        Assert.Equal(1, aligned.OverridesApplied);
        Assert.Equal(0, aligned.OverridesIgnored);
    }

    /// <summary>Proves a replace directive is one override span with the value, never spelled, recorded as rule D-0.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_ReplaceDirective_EmitsOneOverrideSpan()
    {
        // Arrange
        const string text = "use Nginx now";
        var tokens = NormalizationHarness.Tokenize(text);
        var index = Array.FindIndex(tokens, token => token.In(text).SequenceEqual("Nginx"));

        // Act
        var aligned = NormalizationHarness.NormalizeWith(TextNormalizer.Default, text, directives: [new TokenDirective(index, TokenDirectiveKind.Replace, "engine ex")]);

        // Assert
        var span = Assert.Single(aligned.Spans);
        Assert.Equal(new NormalizedSpan(4, 5, "engine ex", NormalizationKind.Override) { IdeaId = "D-0", RuleId = "D-0" }, span);
        Assert.False(span.Spelled);
        Assert.Equal(1, aligned.OverridesApplied);
    }

    /// <summary>Proves a spell directive spells the token's ASCII letters, and a token that is not ASCII letters is left as written and counted as ignored.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_SpellDirective_SpellsAsciiLettersOnly()
    {
        // Arrange
        const string spelledText = "a gif b";
        const string otherText = "a caf\u00E9 b";

        // Act
        var spelled = NormalizationHarness.NormalizeWith(TextNormalizer.Default, spelledText, directives: [new TokenDirective(1, TokenDirectiveKind.Spell, null)]);
        var notLetters = NormalizationHarness.NormalizeWith(TextNormalizer.Default, otherText, directives: [new TokenDirective(1, TokenDirectiveKind.Spell, null)]);

        // Assert
        Assert.Equal(new NormalizedSpan(2, 3, "G I F", NormalizationKind.Override, true) { IdeaId = "D-0", RuleId = "D-0" }, Assert.Single(spelled.Spans));
        Assert.Equal(1, spelled.OverridesApplied);
        Assert.Empty(notLetters.Spans);
        Assert.Equal(0, notLetters.OverridesApplied);
        Assert.Equal(1, notLetters.OverridesIgnored);
    }

    /// <summary>Proves a pronounce directive attaches a pronunciation mark to the token and leaves the spoken text unchanged.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_PronounceDirective_AddsMarkWithoutSpan()
    {
        // Act
        var aligned = NormalizationHarness.NormalizeWith(TextNormalizer.Default, "food Polish food", directives: [new TokenDirective(1, TokenDirectiveKind.Pronounce, "ipa:abc")]);

        // Assert
        Assert.Empty(aligned.Spans);
        Assert.Equal(new PronunciationMark(5, 6, "ipa:abc"), Assert.Single(aligned.Pronunciations));
        Assert.Equal(1, aligned.OverridesApplied);
    }

    /// <summary>Proves a directive wins over the reading the decision table would have made for its token, and a defective one is left as written.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_DirectiveOnAToken_BeatsTheBuiltInReading()
    {
        // Arrange: the date is one token
        const string text = "Due 07/12/2026.";
        NormalizationToken[] tokens = [new(0, 3, true), new(4, 10, false), new(14, 1, false)];

        // Act
        var replaced = TextNormalizer.Default.Normalize(text, tokens, false, CancellationToken.None, [new TokenDirective(1, TokenDirectiveKind.Replace, "the day")]);
        var defective = TextNormalizer.Default.Normalize(text, tokens, false, CancellationToken.None, [new TokenDirective(1, TokenDirectiveKind.Replace, null)]);

        // Assert
        var span = Assert.Single(replaced.Spans);
        Assert.Equal(NormalizationKind.Override, span.Kind);
        Assert.Equal("Due the day.", replaced.ApplySpokenForms());
        Assert.Empty(defective.Spans);
        Assert.Equal(1, defective.OverridesIgnored);
    }

    /// <summary>Proves a directive whose token spans several pieces claims all of them, so no later span can overlap it.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_DirectiveOnATokenOfSeveralPieces_ClaimsThemAll()
    {
        // Arrange: the token "(y)" is the three pieces "(", "y" and ")"
        const string text = "x (y) z";
        NormalizationToken[] tokens = [new(0, 1, true), new(2, 3, false), new(6, 1, false)];

        // Act
        var aligned = TextNormalizer.Default.Normalize(text, tokens, false, CancellationToken.None, [new TokenDirective(1, TokenDirectiveKind.Replace, "why")]);

        // Assert
        Assert.Equal("x why z", aligned.ApplySpokenForms());
        Assert.Equal(1, aligned.OverridesApplied);
        Assert.Equal(0, aligned.OverridesIgnored);
    }

    /// <summary>Proves a directive whose token lies in whitespace, or after the last piece, names no piece and is ignored and counted.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_DirectiveThatNamesNoPiece_IsIgnoredAndCounted()
    {
        // Arrange
        NormalizationToken[] inGap = [new(0, 2, true), new(2, 2, false), new(4, 2, false)];
        NormalizationToken[] atEnd = [new(0, 2, true), new(2, 1, false)];

        // Act
        var gap = TextNormalizer.Default.Normalize("ab  cd", inGap, false, CancellationToken.None, [new TokenDirective(1, TokenDirectiveKind.Skip, null)]);
        var end = TextNormalizer.Default.Normalize("ab ", atEnd, false, CancellationToken.None, [new TokenDirective(1, TokenDirectiveKind.Skip, null)]);

        // Assert
        Assert.Equal(0, gap.OverridesApplied);
        Assert.Equal(1, gap.OverridesIgnored);
        Assert.Equal(0, end.OverridesApplied);
        Assert.Equal(1, end.OverridesIgnored);
    }

    /// <summary>Proves directives that are out of order, duplicated, negative or name a token that does not exist are rejected with an ArgumentException.</summary>
    /// <param name="first">The first directive's token index.</param>
    /// <param name="second">The second directive's token index.</param>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    [InlineData(-1, 0)]
    [InlineData(0, 2)]
    [InlineData(0, int.MaxValue)]
    public void NormalizationEngine_Normalize_InvalidDirectiveIndices_ThrowArgumentException(int first, int second)
    {
        // Arrange: a text of exactly two tokens
        const string text = "ab cd";
        var tokens = NormalizationHarness.Tokenize(text);
        Assert.Equal(2, tokens.Length);
        TokenDirective[] directives = [new(first, TokenDirectiveKind.Skip, null), new(second, TokenDirectiveKind.Skip, null)];

        // Act / Assert
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, tokens, false, CancellationToken.None, directives));
    }

    /// <summary>Proves bad arguments are rejected: a null text, a null word list and malformed token lists.</summary>
    [Fact]
    public void NormalizationEngine_NormalizeAndConstructor_InvalidArguments_Throw()
    {
        // Arrange
        const string text = "abc def";

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => new TextNormalizer(null!));
        Assert.Throws<ArgumentNullException>(() => TextNormalizer.Default.Normalize(null!, [], false, CancellationToken.None));
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, [new NormalizationToken(0, 0, true)], false, CancellationToken.None));
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, [new NormalizationToken(0, 5, true), new NormalizationToken(3, 2, false)], false, CancellationToken.None));
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, [new NormalizationToken(5, 5, true)], false, CancellationToken.None));
    }

    /// <summary>Proves a token whose end would overflow, that starts past the text or before zero is rejected with the documented ArgumentException.</summary>
    /// <param name="start">The token's start.</param>
    /// <param name="length">The token's length.</param>
    [Theory]
    [InlineData(int.MaxValue, 1)]
    [InlineData(7, 1)]
    [InlineData(-1, 2)]
    public void NormalizationEngine_Normalize_TokenRangeOverflowingOrOutsideText_ThrowsArgumentException(int start, int length)
    {
        // Arrange: a seven-character text and one malformed token
        const string text = "abc def";
        NormalizationToken[] tokens = [new(start, length, true)];

        // Act / Assert
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, tokens, false, CancellationToken.None));
    }

    /// <summary>Proves an empty text and an empty token list normalize to nothing.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_EmptyTextAndTokens_ProducesNothing()
    {
        // Act
        var aligned = TextNormalizer.Default.Normalize(string.Empty, [], true, CancellationToken.None);

        // Assert
        Assert.Empty(aligned.Spans);
        Assert.Empty(aligned.Clitics);
        Assert.Equal(0, aligned.AmbiguousCount);
    }

    /// <summary>Proves a pre-canceled token throws before any work.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_PreCanceledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        const string text = "Dr. Smith";
        var tokens = NormalizationHarness.Tokenize(text);

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => TextNormalizer.Default.Normalize(text, tokens, false, cancellation.Token));
    }

    /// <summary>Proves cancellation requested while a long text is being normalized ends the request with OperationCanceledException instead of a result.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_CanceledMidPass_ThrowsOperationCanceledException()
    {
        // Arrange: 1,000 one-letter tokens; the observer cancels while an early piece is visited
        var text = string.Concat(Enumerable.Repeat("a ", 1000));
        var tokens = Enumerable.Range(0, 1000).Select(i => new NormalizationToken(i * 2, 1, i == 0)).ToArray();
        using var cancellation = new CancellationTokenSource();
        var engine = new TextNormalizer(
            NormalizationData.Default,
            index =>
            {
                if (index == 10)
                {
                    cancellation.Cancel();
                }
            });

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => engine.Normalize(text, tokens, false, cancellation.Token));
    }

    /// <summary>Proves repeated and concurrent normalization of one text gives identical results, as the shared default engine keeps no per-request state.</summary>
    [Fact]
    public void NormalizationEngine_Normalize_RepeatedAndConcurrent_IsDeterministic()
    {
        // Arrange
        const string text = "Due 07/12/2026 and 13/13/2024, then \uFF10\uFF17/\uFF11\uFF12/\uFF12\uFF10\uFF12\uFF16 a\u200Bb.";
        var expected = Normalize(text).ApplySpokenForms();
        var results = new string[64];

        // Act
        Parallel.For(0, results.Length, i => results[i] = Normalize(text).ApplySpokenForms());

        // Assert
        Assert.All(results, result => Assert.Equal(expected, result));
        Assert.Equal(expected, Normalize(text).ApplySpokenForms());
    }

    /// <summary>Proves a character is a chunk barrier (A5') when it is white space, a semicolon, or a comma or colon that is not directly between two ASCII digits and not the colon of a scheme (<c>https://</c>) or a drive (<c>C:\</c>).</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the character.</param>
    /// <param name="expected">Whether the character is a barrier.</param>
    [Theory]
    [InlineData("a b", 1, true)]
    [InlineData("a;b", 1, true)]
    [InlineData("a,b", 1, true)]
    [InlineData("https://x", 5, false)]
    [InlineData("ab:cd", 2, true)]
    [InlineData("http:x", 4, true)]
    [InlineData("C:\\x", 1, false)]
    [InlineData("ab C:/x", 4, false)]
    [InlineData("AB:\\x", 2, true)]
    [InlineData("1,", 1, true)]
    [InlineData(",1", 0, true)]
    [InlineData("1,234", 1, false)]
    [InlineData("5:30", 1, false)]
    [InlineData("1a2", 1, false)]
    public void ChunkSafety_IsBarrier_Character_IsABarrierUnlessALetterOrAMarkBetweenDigits(string text, int index, bool expected)
    {
        // Act
        var barrier = ChunkSafety.IsBarrier(text, index);

        // Assert
        Assert.Equal(expected, barrier);
    }

    /// <summary>Proves a span is chunk-safe only when it holds no barrier, a comma or colon counting as inside digits only when both digits are inside the span too.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The start of the span.</param>
    /// <param name="length">The length of the span.</param>
    /// <param name="expected">Whether the span is safe.</param>
    [Theory]
    [InlineData("Pay 1,234.50 now", 4, 8, true)]
    [InlineData("Pay 1,234.50 now", 4, 2, false)]
    [InlineData("Pay 1,234.50 now", 3, 3, false)]
    [InlineData("a;b", 0, 3, false)]
    [InlineData("https://example.com", 0, 19, true)]
    [InlineData("https://example.com", 6, 13, true)]
    [InlineData("ab:cd", 0, 5, false)]
    [InlineData("Open C:\\Users now", 5, 8, true)]
    [InlineData("Open C:\\ now", 5, 3, true)]
    [InlineData("Open D:/", 5, 3, true)]
    [InlineData("abc", 1, 0, true)]
    public void ChunkSafety_IsSafe_Span_IsSafeOnlyWithoutABarrierInsideIt(string text, int start, int length, bool expected)
    {
        // Act
        var safe = ChunkSafety.IsSafe(text, start, length);

        // Assert
        Assert.Equal(expected, safe);
    }

    /// <summary>Proves a spoken value is speakable when it is made of letters, spaces, apostrophes, commas and hyphens only, so a digit or a symbol is not.</summary>
    /// <param name="spoken">The spoken value.</param>
    /// <param name="expected">Whether the value is speakable.</param>
    [Theory]
    [InlineData("five hundred", true)]
    [InlineData("don't stop", true)]
    [InlineData("it\u2019s", true)]
    [InlineData("well-known, yes", true)]
    [InlineData("", true)]
    [InlineData("5 percent", false)]
    [InlineData("A & B", false)]
    public void ChunkSafety_IsSpeakable_SpokenValue_IsSpeakableOnlyWithWordCharacters(string spoken, bool expected)
    {
        // Act
        var speakable = ChunkSafety.IsSpeakable(spoken);

        // Assert
        Assert.Equal(expected, speakable);
    }

    /// <summary>Proves the day/month order is read from the first <c>d</c> and the first <c>M</c> of the short date pattern, whatever the place of the year, skipping quoted literals.</summary>
    /// <param name="shortDatePattern">The short date pattern.</param>
    /// <param name="expectedDayFirst">Whether the order is day first.</param>
    [Theory]
    [InlineData("dd/MM/yyyy", true)]
    [InlineData("d.M.yyyy", true)]
    [InlineData("yyyy-dd-MM", true)]
    [InlineData("'M' dd/MM/yyyy", true)]
    [InlineData("M/d/yyyy", false)]
    [InlineData("yyyy/MM/dd", false)]
    [InlineData("MM/yyyy", false)]
    [InlineData("dd.yyyy", false)]
    [InlineData("ddd, M/d/yyyy", false)]
    [InlineData("dddd d/M/yyyy", true)]
    [InlineData("'d\\'d' M/d/yyyy", false)]
    public void DateFieldOrders_Of_ShortDatePattern_IsDayFirstOnlyWhenTheDayComesBeforeTheMonth(string shortDatePattern, bool expectedDayFirst)
    {
        // Arrange
        var culture = NormalizationHarness.CultureWithShortDatePattern(shortDatePattern);

        // Act
        var order = DateFieldOrders.Of(culture);

        // Assert
        Assert.Equal(expectedDayFirst ? DateFieldOrder.DayFirst : DateFieldOrder.MonthFirst, order);
    }

    /// <summary>Proves reading the date order of a null culture is an <see cref="ArgumentNullException"/>.</summary>
    [Fact]
    public void DateFieldOrders_Of_NullCulture_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => DateFieldOrders.Of(null!));
    }

    /// <summary>Proves a sentence that opens with a quote starts at the word after it, so a label letter is spelled (the quote is split off its token).</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The spoken text.</param>
    [Theory]
    [InlineData("\"Choose A, B or C\"", "\"Choose A, B or C\"")]
    [InlineData("(Choose A, B or C)", "(Choose A, B or C)")]
    public void TextNormalizer_Normalize_SentenceOpeningWithAQuoteOrBracket_StartsAtTheNextWord(string text, string expected)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert: the letter A is spelled exactly as in the same sentence without the opening mark
        Assert.Equal(expected, aligned.ApplySpokenForms());
        var spelled = aligned.Spans.Where(span => span.Spelled).ToList();
        Assert.Single(spelled);
        Assert.Equal(text.IndexOf('A'), spelled[0].Start);
    }
}
