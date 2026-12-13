package SpeechTextEn_TextNormalizer {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_DecisionTable::*;
    private import SpeechTextEn_CueContext::*;
    private import SpeechTextEn_DialectReadings::*;
    private import SpeechTextEn_NormalizationAlignment::*;
    private import SpeechTextEn_NormalizationData::*;
    private import SpeechTextEn_SentenceBreakPolicy::*;
    private import SpeechTextEn_SpanClassifier::*;
    private import SpeechTextEn_Verbalizers::*;

    part def TextNormalizer {
        doc /* Internal, stateless orchestrator of the English normalizer. It prepares the text, classifies it into
             * pieces, and makes one linear pass in which a user directive (applied first, before every built-in
             * reading) or the reading that the decision table picks for each piece is turned into aligned spans:
             * disjoint spans of the exact source characters, each recording its idea and rule, with the sentence
             * capital, the separating spaces, the letter-run splitting and the chunk-safety rule applied. It makes the
             * sentence-break edits of abbreviation readings, classifies clitics when asked, counts ambiguous readings,
             * numeric fallbacks and directives applied or ignored, honors cancellation and never reads the culture:
             * the day and month order of an ambiguous numeric date is supplied (DateFieldOrders reads it from a
             * culture). The unit also owns the Reading and ReadSpan types that the readings are returned in. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/TextNormalizer.cs", "src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/Reading.cs", "src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/ChunkSafety.cs", "src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/DateFieldOrder.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/TextNormalizerTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NormalizationSubsystemTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/AnalysisSubsystem/EnglishTextAnalyzerTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/Fakes/NormalizationHarness.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/text-normalizer.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/text-normalizer.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/text-normalizer.yaml");
        }

        // Prepares and classifies the text, builds the cue context over the pieces and asks the decision table
        // for the reading of each piece.
        dependency TextNormalizer to SpanClassifier;
        dependency TextNormalizer to CueContext;
        dependency TextNormalizer to DecisionTable;
        // Splits a reading at the chunk barriers of a code-like token.
        dependency TextNormalizer to DialectReadings;
        // Spells letters, splits letter runs, capitalizes and applies the size limits.
        dependency TextNormalizer to Verbalizers;
        // Makes the sentence-break edits of an abbreviation and classifies clitics.
        dependency TextNormalizer to SentenceBreakPolicy;
        // Collects the spans through the alignment builder and reads the word lists.
        dependency TextNormalizer to NormalizationAlignment;
        dependency TextNormalizer to NormalizationData;
    }
}
