using System.Text;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.AnalysisSubsystem;

/// <summary>
///     How the reading of a heteronym word was decided.
/// </summary>
internal enum ReadingOrigin
{
    /// <summary>The trained model chose among several candidate readings.</summary>
    Classified = 0,

    /// <summary>The form has exactly one reading, so no decision was needed (confidence 1).</summary>
    SingleCandidate = 1,

    /// <summary>A host-supplied <see cref="OverrideAction.Reading"/> override fixed the reading (confidence 1).</summary>
    Override = 2,
}

/// <summary>
///     One normalization span of an analysis: which source characters are spoken as what, and which idea and rule decided.
/// </summary>
/// <param name="Start">The UTF-16 offset of the first covered character of the analyzed text.</param>
/// <param name="Length">The number of covered UTF-16 code units.</param>
/// <param name="Source">The covered source characters, as written.</param>
/// <param name="Spoken">The spoken replacement; empty for a dropped span.</param>
/// <param name="Kind">What produced the replacement.</param>
/// <param name="Spelled">Whether the replacement is a letter sequence spoken by letter name.</param>
/// <param name="IdeaId">The idea of <c>data/normalization-examples/IDEAS.md</c> that produced the words; empty when none was recorded.</param>
/// <param name="RuleId">The decision-table rule (<c>T-08.7</c>), prepare-stage character rule (<c>P-01</c>) or user directive (<c>D-0</c>) that decided; empty when none was recorded.</param>
internal sealed record SpanExplanation(
    int Start,
    int Length,
    string Source,
    string Spoken,
    NormalizationKind Kind,
    bool Spelled,
    string IdeaId,
    string RuleId);

/// <summary>
///     The reading of one heteronym word of an analysis and why it was chosen.
/// </summary>
/// <param name="Start">The UTF-16 offset of the word in the analyzed text.</param>
/// <param name="Length">The length of the word.</param>
/// <param name="Token">The word, as written.</param>
/// <param name="ReadingId">The id of the chosen reading; the value of the word's <c>en.reading</c> annotation.</param>
/// <param name="Confidence">The confidence of the choice, from 0 to 1; the value of the word's <c>en.reading.confidence</c> annotation.</param>
/// <param name="Origin">How the reading was decided.</param>
/// <param name="RunnerUpId">The id of the runner-up reading, or <see langword="null"/> when the reading was not a choice among several.</param>
/// <param name="Margin">The winner's integer score minus the runner-up's; 0 when there is no runner-up.</param>
/// <param name="ScoreScale">The integer score that is one unit of log-odds; 0 when the reading was not classified.</param>
/// <param name="Terms">The terms that made the margin, largest first, at most <see cref="ExplanationCollector.TopTerms"/> named ones and a combined remainder; empty when there is no runner-up.</param>
internal sealed record ReadingExplanation(
    int Start,
    int Length,
    string Token,
    string ReadingId,
    double Confidence,
    ReadingOrigin Origin,
    string? RunnerUpId,
    int Margin,
    double ScoreScale,
    IReadOnlyList<MarginTerm> Terms);

/// <summary>
///     Why an analysis produced the spoken form and the heteronym readings it did, for diagnosis (<c>speech-cli analyze --explain</c>).
/// </summary>
/// <remarks>
///     An instance is immutable. The explanation is a faithful copy of one analysis: its spans are the analyzer's
///     normalization spans and its readings are the readings the analyzer annotated, with the evidence of each decision.
///     A pronunciation override is not a span and is not applied to <see cref="SpokenText"/>.
/// </remarks>
/// <param name="Text">The analyzed text.</param>
/// <param name="SpokenText">The analyzed text with every normalization span replaced by its spoken form.</param>
/// <param name="Sentences">The sentences the analyzer found, in order, trimmed.</param>
/// <param name="Spans">Every normalization span, in text order.</param>
/// <param name="Readings">The reading of every heteronym word the analyzer decided, in text order.</param>
internal sealed record AnalysisExplanation(
    string Text,
    string SpokenText,
    IReadOnlyList<string> Sentences,
    IReadOnlyList<SpanExplanation> Spans,
    IReadOnlyList<ReadingExplanation> Readings);

/// <summary>
///     Collects what <see cref="EnglishTextAnalyzer"/> decides during one analysis so it can be explained; passed to the
///     shared analysis core only when an explanation is asked for, so the speech path never pays for it.
/// </summary>
/// <remarks>
///     One instance serves one analysis on one thread; it is not thread-safe.
/// </remarks>
internal sealed class ExplanationCollector
{
    /// <summary>The number of named margin terms kept for each reading.</summary>
    internal const int TopTerms = 5;

    /// <summary>The readings collected so far, in text order.</summary>
    private readonly List<ReadingExplanation> _readings = [];

    /// <summary>The normalization result of the analysis, or <see langword="null"/> when normalization was not selected.</summary>
    private AlignedText? _aligned;

    /// <summary>The analyzed text with placeholders neutralized; the tokens index it.</summary>
    private string _analysisText = string.Empty;

    /// <summary>
    ///     Records the normalization result of the analysis, once it is known.
    /// </summary>
    /// <param name="analysisText">The analyzed text with placeholders neutralized.</param>
    /// <param name="aligned">The normalization result, or <see langword="null"/> when normalization was not selected.</param>
    internal void Begin(string analysisText, AlignedText? aligned)
    {
        _analysisText = analysisText;
        _aligned = aligned;
    }

    /// <summary>
    ///     Records a reading that needed no model decision.
    /// </summary>
    /// <param name="token">The word's token.</param>
    /// <param name="readingId">The reading id.</param>
    /// <param name="origin">How the reading was fixed.</param>
    internal void AddFixed(AdaptedToken token, string readingId, ReadingOrigin origin) =>
        _readings.Add(new ReadingExplanation(token.Start, token.Length, _analysisText.Substring(token.Start, token.Length), readingId, 1.0, origin, null, 0, 0.0, []));

    /// <summary>
    ///     Records a reading the model decided among several candidates.
    /// </summary>
    /// <param name="token">The word's token.</param>
    /// <param name="explanation">The classifier's explanation of the decision.</param>
    internal void AddClassified(AdaptedToken token, HeteronymExplanation explanation) =>
        _readings.Add(new ReadingExplanation(
            token.Start,
            token.Length,
            _analysisText.Substring(token.Start, token.Length),
            explanation.ReadingId,
            explanation.Confidence,
            ReadingOrigin.Classified,
            explanation.RunnerUp?.ReadingId,
            explanation.Margin,
            explanation.ScoreScale,
            explanation.GetMarginTerms(TopTerms)));

    /// <summary>
    ///     Builds the immutable explanation of the analysis.
    /// </summary>
    /// <param name="text">The analyzed text, exactly as supplied.</param>
    /// <param name="sentenceBreaks">The analyzer's sentence breaks, ascending.</param>
    /// <returns>The explanation.</returns>
    internal AnalysisExplanation Build(string text, IReadOnlyList<int> sentenceBreaks)
    {
        var spans = new List<SpanExplanation>();
        var spoken = new StringBuilder(text.Length);
        var position = 0;
        IReadOnlyList<NormalizedSpan> alignedSpans = _aligned?.Spans ?? [];
        foreach (var span in alignedSpans)
        {
            spans.Add(new SpanExplanation(span.Start, span.Length, text.Substring(span.Start, span.Length), span.Spoken, span.Kind, span.Spelled, span.IdeaId, span.RuleId));
            spoken.Append(text, position, span.Start - position).Append(span.Spoken);
            position = span.End;
        }

        spoken.Append(text, position, text.Length - position);
        return new AnalysisExplanation(text, spoken.ToString(), SplitSentences(text, sentenceBreaks), spans.AsReadOnly(), _readings.AsReadOnly());
    }

    /// <summary>
    ///     Cuts the text at the sentence breaks into trimmed, non-empty sentences.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="sentenceBreaks">The ascending break offsets, each the start of a sentence after the first.</param>
    /// <returns>The sentences in order.</returns>
    private static IReadOnlyList<string> SplitSentences(string text, IReadOnlyList<int> sentenceBreaks)
    {
        var sentences = new List<string>(sentenceBreaks.Count + 1);
        var start = 0;
        for (var i = 0; i <= sentenceBreaks.Count; i++)
        {
            var end = i < sentenceBreaks.Count ? sentenceBreaks[i] : text.Length;
            var sentence = text.AsSpan(start, end - start).Trim();
            if (sentence.Length > 0)
            {
                sentences.Add(sentence.ToString());
            }

            start = end;
        }

        return sentences.AsReadOnly();
    }
}
