package SpeechTextEn_AnalysisExplanation {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_HeteronymClassifier::*;
    private import SpeechTextEn_NormalizationAlignment::*;
    private import SpeechTextEn_PartOfSpeechAdapter::*;
    part def AnalysisExplanation {
        doc /* Internal explanation of one analysis for diagnosis (speech-cli analyze --explain), with its span and
             * reading records (SpanExplanation, ReadingExplanation, ReadingOrigin) and the ExplanationCollector that
             * gathers it: the text as spoken, the sentences, every normalization span with its idea and rule, and every
             * heteronym reading with its confidence, how it was fixed and the evidence of the choice (runner-up, margin
             * and margin terms). A copy of what EnglishTextAnalyzer decided, made by the same shared core through
             * EnglishTextAnalyzer.Explain, which Analyze and AnalyzeDetailed do not use (null-checked collector calls
             * only on their path). Reached by the command-line tool through InternalsVisibleTo; the public API is
             * unchanged. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/AnalysisSubsystem/AnalysisExplanation.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/AnalysisSubsystem/EnglishTextAnalyzerExplainTests.cs");
            designFiles = ("docs/design/speech-text-en/analysis-subsystem/analysis-explanation.md");
            verificationFiles = ("docs/verification/speech-text-en/analysis-subsystem/analysis-explanation.md");
            requirementFiles = ("docs/reqstream/speech-text-en/analysis-subsystem/analysis-explanation.yaml");
        }

        // Copies the normalization result and the reading evidence of one analysis into an immutable explanation.
        dependency AnalysisExplanation to NormalizationAlignment;
        dependency AnalysisExplanation to HeteronymClassifier;
        dependency AnalysisExplanation to PartOfSpeechAdapter;
    }
}
