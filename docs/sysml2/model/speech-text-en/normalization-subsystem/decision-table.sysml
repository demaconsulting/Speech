package SpeechTextEn_DecisionTable {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_SpanClassifier::*;
    private import SpeechTextEn_CueContext::*;
    private import SpeechTextEn_NormalizationData::*;
    private import SpeechTextEn_NormalizationAlignment::*;
    private import SpeechTextEn_Verbalizers::*;
    private import SpeechTextEn_NumericReadings::*;
    private import SpeechTextEn_TechnicalReadings::*;
    private import SpeechTextEn_WordReadings::*;
    private import SpeechTextEn_DialectReadings::*;

    part def DecisionTable {
        doc /* Internal, stateless decision table of the English normalizer, mirroring the ordered rule groups T-00 to
             * T-18 of data/normalization-examples/IDEAS.md one to one. For each piece it picks the one group that
             * its shape (and its neighbors and glued prefix) route it to, and in that group the first rule whose cue
             * test matches, the last rule of a group being its default. The facts the rules test (NumericFacts,
             * WordFacts, NumericPiece) are pure, named tests over the cue context. A rule returns a reading that
             * records its idea id and rule id; the words come from the reading builders and the verbalizers. Plain
             * punctuation is left as written. It has no state and is thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/DecisionTable.cs", "src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/NumericFacts.cs", "src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/WordFacts.cs", "src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/NumericPiece.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/DecisionTableTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NumericGroupsTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/WordGroupsTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/SpecConsistencyTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/decision-table.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/decision-table.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/decision-table.yaml");
        }

        // Routes by the piece shape and tests the cues through the cue context.
        dependency DecisionTable to SpanClassifier;
        dependency DecisionTable to CueContext;
        // The facts read the word lists through the context and use their record types.
        dependency DecisionTable to NormalizationData;
        // Names what produced a span.
        dependency DecisionTable to NormalizationAlignment;
        // Speaks numbers and letters directly in some rules.
        dependency DecisionTable to Verbalizers;
        // Build the words of a rule.
        dependency DecisionTable to NumericReadings;
        dependency DecisionTable to TechnicalReadings;
        dependency DecisionTable to WordReadings;
        dependency DecisionTable to DialectReadings;
    }
}
