namespace DemaConsulting.Speech.Text.En.AnalysisSubsystem;

/// <summary>
///     English text analysis for DemaConsulting.Speech: an <c>ITextAnalyzer</c> that tags the
///     words of a speech request with their Universal Dependencies part of speech and supplies
///     authoritative sentence boundaries.
/// </summary>
/// <remarks>
///     <see cref="EnglishTextAnalyzer"/> is the entry point; a model package returns an instance
///     from <c>ISynthesisModel.TextAnalyzer</c>. <see cref="EnglishTextAnalyzerOptions"/> selects
///     which annotations are produced, optionally supplies a counts-only diagnostics sink and
///     optionally a <see cref="PronunciationOverrides"/> dictionary of host-supplied pronunciation
///     overrides (built with <see cref="PronunciationOverrides.Create"/> or
///     <see cref="PronunciationOverrides.FromTsv"/>) and optionally a <see cref="System.Globalization.CultureInfo"/>
///     whose short date pattern decides the day/month order of an ambiguous numeric date.
///     <see cref="TextEnAnnotations"/> names the annotation kinds this package defines and reads
///     them back for a backend. <see cref="EnglishTextAnalysis"/> is the richer, local-only
///     result of <see cref="EnglishTextAnalyzer.AnalyzeDetailed"/>.
/// </remarks>
internal static class NamespaceDoc
{
}
