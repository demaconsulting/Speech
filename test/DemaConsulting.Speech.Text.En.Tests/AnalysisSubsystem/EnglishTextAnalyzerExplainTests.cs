using System.Globalization;
using DemaConsulting.Speech.SynthesisSubsystem;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.AnalysisSubsystem;

/// <summary>
///     Unit tests for <see cref="EnglishTextAnalyzer.Explain"/>: the spans with the idea and rule that produced them, the
///     spoken text, the sentences and the evidence of every heteronym reading, all of them a faithful copy of the analysis
///     <see cref="EnglishTextAnalyzer.Analyze"/> and <see cref="EnglishTextAnalyzer.AnalyzeDetailed"/> perform.
/// </summary>
public sealed class EnglishTextAnalyzerExplainTests
{
    /// <summary>The pattern of a rule id: a decision-table rule (<c>T-08.7</c>), a prepare-stage rule (<c>P-01</c>) or a directive (<c>D-0</c>).</summary>
    private const string RulePattern = @"^(T-\d{2}\.\S+|P-\d{2}|D-0)$";

    /// <summary>Proves every span of an abbreviation, currency and date sentence carries its idea and rule, equals the detailed normalization, and the spoken text applies exactly the spans.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Explain_AbbreviationCurrencyAndDate_SpansCarryIdeaAndRule()
    {
        // Arrange
        const string text = "Dr. Smith paid $5 on 12/25/2024.";
        var analyzer = new EnglishTextAnalyzer();

        // Act
        var explanation = analyzer.Explain(text, TestContext.Current.CancellationToken);
        var detailed = analyzer.AnalyzeDetailed(text, TestContext.Current.CancellationToken);

        // Assert: the spans are the detailed normalizations, each with an idea and a rule of a known shape
        Assert.Equal(text, explanation.Text);
        Assert.Equal(
            detailed.Normalizations.Select(normalization => (normalization.Start, normalization.Length, normalization.SpokenText, normalization.Kind, normalization.IsSpelled)),
            explanation.Spans.Select(span => (span.Start, span.Length, span.Spoken, span.Kind, span.Spelled)));
        Assert.True(explanation.Spans.Count >= 3, "The abbreviation, the amount and the date are three spans at least.");
        Assert.All(explanation.Spans, span =>
        {
            Assert.Equal(text.Substring(span.Start, span.Length), span.Source);
            Assert.StartsWith("I-", span.IdeaId, StringComparison.Ordinal);
            Assert.Matches(RulePattern, span.RuleId);
        });

        // Assert: the spoken text is the text with exactly those spans replaced, and the words it should hold are there
        Assert.Equal(ApplySpans(text, explanation.Spans), explanation.SpokenText);
        Assert.Contains("Doctor Smith", explanation.SpokenText, StringComparison.Ordinal);
        Assert.Contains("December twenty fifth twenty twenty four", explanation.SpokenText, StringComparison.Ordinal);
        Assert.DoesNotContain("$", explanation.SpokenText, StringComparison.Ordinal);
    }

    /// <summary>Proves the sentence of issue #128 (approximation signs before measurements) is explained without error and every span names its idea and rule.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Explain_Issue128Sentence_ExplainsWithoutError()
    {
        // Arrange
        const string text = "The crack (~1400km), with ~10m of average slip.";
        var analyzer = new EnglishTextAnalyzer();

        // Act
        var explanation = analyzer.Explain(text, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(text, explanation.Text);
        Assert.Equal([text], explanation.Sentences);
        Assert.NotEmpty(explanation.Spans);
        Assert.All(explanation.Spans, span =>
        {
            Assert.NotEmpty(span.IdeaId);
            Assert.Matches(RulePattern, span.RuleId);
        });
        Assert.DoesNotContain("~", explanation.SpokenText, StringComparison.Ordinal);
        Assert.Equal(ApplySpans(text, explanation.Spans), explanation.SpokenText);
    }

    /// <summary>Proves the sentences are the analyzer's reconciled ones: an abbreviation period does not end a sentence.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Explain_AbbreviationThenTwoSentences_SplitsAtTheReconciledBreak()
    {
        // Arrange
        const string text = "Dr. Smith lives here. He sleeps.";
        var analyzer = new EnglishTextAnalyzer();

        // Act
        var explanation = analyzer.Explain(text, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Dr. Smith lives here.", "He sleeps."], explanation.Sentences);
    }

    /// <summary>Proves the readings of a heteronym sentence are the readings the analyzer annotates, with the same confidence, and that each is a classified decision with a runner-up and margin terms adding up to the margin.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Explain_HeteronymSentence_ReadingsMatchTheAnnotations()
    {
        // Arrange
        const string text = "I want to record a record.";
        var analyzer = new EnglishTextAnalyzer();

        // Act
        var explanation = analyzer.Explain(text, TestContext.Current.CancellationToken);
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: one explained reading per annotated reading, on the same span, with the same id and confidence
        var annotated = result.Annotations
            .Where(annotation => annotation.Kind == TextEnAnnotations.Reading)
            .Select(annotation => (annotation.Start, annotation.Length, annotation.Value, Confidence: ConfidenceOf(result.Annotations, annotation)))
            .ToList();
        Assert.Equal(2, annotated.Count);
        Assert.Equal(
            annotated,
            explanation.Readings.Select(reading => (reading.Start, reading.Length, reading.ReadingId, reading.Confidence.ToString("0.000", CultureInfo.InvariantCulture))));
        Assert.All(explanation.Readings, reading =>
        {
            Assert.Equal("record", reading.Token);
            Assert.Equal(ReadingOrigin.Classified, reading.Origin);
            Assert.NotNull(reading.RunnerUpId);
            Assert.NotEqual(reading.ReadingId, reading.RunnerUpId);
            Assert.InRange(reading.Confidence, 0.0, 1.0);
            Assert.True(reading.ScoreScale > 0.0);
            Assert.True(reading.Margin >= 0);
            Assert.True(reading.Terms.Count <= ExplanationCollector.TopTerms + 1);
            Assert.Equal(reading.Margin, reading.Terms.Sum(term => term.Score));
        });
    }

    /// <summary>Proves a reading override is explained as a fixed reading with confidence 1 and no runner-up, and is not a normalization span.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Explain_ReadingOverride_ReportsOverrideOrigin()
    {
        // Arrange
        const string text = "A record.";
        var overrides = PronunciationOverrides.Create([PronunciationOverrideEntry.Reading("record", "record.noun")]);
        var analyzer = new EnglishTextAnalyzer(new EnglishTextAnalyzerOptions { Overrides = overrides });

        // Act
        var explanation = analyzer.Explain(text, TestContext.Current.CancellationToken);

        // Assert
        var reading = Assert.Single(explanation.Readings);
        Assert.Equal("record.noun", reading.ReadingId);
        Assert.Equal(ReadingOrigin.Override, reading.Origin);
        Assert.Equal(1.0, reading.Confidence);
        Assert.Null(reading.RunnerUpId);
        Assert.Empty(reading.Terms);
        Assert.Empty(explanation.Spans);
    }

    /// <summary>Proves a text without a heteronym word has no readings.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Explain_TextWithoutHeteronym_HasNoReadings()
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();

        // Act
        var explanation = analyzer.Explain("The cat sat on the mat.", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(explanation.Readings);
        Assert.Empty(explanation.Spans);
        Assert.Equal("The cat sat on the mat.", explanation.SpokenText);
    }

    /// <summary>Proves an empty text gives an empty explanation.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Explain_EmptyText_ReturnsEmptyExplanation()
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();

        // Act
        var explanation = analyzer.Explain(string.Empty, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(string.Empty, explanation.Text);
        Assert.Equal(string.Empty, explanation.SpokenText);
        Assert.Empty(explanation.Sentences);
        Assert.Empty(explanation.Spans);
        Assert.Empty(explanation.Readings);
    }

    /// <summary>Proves that without the normalization family the spoken text is the text as written and no span is listed.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Explain_WithoutNormalization_ListsNoSpans()
    {
        // Arrange
        const string text = "Dr. Smith paid $5.";
        var analyzer = new EnglishTextAnalyzer(new EnglishTextAnalyzerOptions { Annotations = TextEnAnnotationSelection.PartOfSpeech });

        // Act
        var explanation = analyzer.Explain(text, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(explanation.Spans);
        Assert.Equal(text, explanation.SpokenText);
    }

    /// <summary>Proves a canceled token cancels the explanation.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Explain_CanceledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => analyzer.Explain("A record.", new CancellationToken(canceled: true)));
    }

    /// <summary>Proves a null text is rejected.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Explain_NullText_ThrowsArgumentNullException()
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => analyzer.Explain(null!, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Applies the spans to the text the way a reader would: each span's source is replaced by its spoken form.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spans">The spans, ascending and disjoint.</param>
    /// <returns>The spoken text.</returns>
    private static string ApplySpans(string text, IReadOnlyList<SpanExplanation> spans)
    {
        var spoken = text;
        foreach (var span in spans.Reverse())
        {
            spoken = string.Concat(spoken.AsSpan(0, span.Start).ToString(), span.Spoken, spoken[(span.Start + span.Length)..]);
        }

        return spoken;
    }

    /// <summary>
    ///     Gets the text of the confidence annotation that accompanies a reading annotation.
    /// </summary>
    /// <param name="annotations">The annotations of the result.</param>
    /// <param name="reading">The reading annotation.</param>
    /// <returns>The confidence text, for example <c>0.931</c>.</returns>
    private static string ConfidenceOf(IReadOnlyList<SegmentAnnotation> annotations, SegmentAnnotation reading) =>
        Assert.Single(annotations, annotation => annotation.Kind == TextEnAnnotations.ReadingConfidence && annotation.Start == reading.Start && annotation.Length == reading.Length).Value;
}
