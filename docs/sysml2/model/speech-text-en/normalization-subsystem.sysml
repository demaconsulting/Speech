package SpeechTextEn_NormalizationSubsystem {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_CueContext::*;
    private import SpeechTextEn_DecisionTable::*;
    private import SpeechTextEn_DialectReadings::*;
    private import SpeechTextEn_NormalizationAlignment::*;
    private import SpeechTextEn_NormalizationData::*;
    private import SpeechTextEn_NumericReadings::*;
    private import SpeechTextEn_SentenceBreakPolicy::*;
    private import SpeechTextEn_SpanClassifier::*;
    private import SpeechTextEn_TechnicalReadings::*;
    private import SpeechTextEn_TextNormalizer::*;
    private import SpeechTextEn_Verbalizers::*;
    private import SpeechTextEn_WordReadings::*;

    part def NormalizationSubsystem {
        doc /* The English text normalization, a pipeline of small stages around one ordered decision table whose
             * specification is the catalog data/normalization-examples/IDEAS.md: the alignment contract (the public
             * NormalizationKind and CliticKind enumerations and the internal builder and result that enforce span
             * invariants, carry the idea and rule of each span and reconcile sentence breaks), the TextNormalizer
             * that runs the pass (applying the host's token directives first) and emits spans with exact source
             * offsets (the text itself is never rewritten), the SpanClassifier that prepares the text and cuts it
             * into pieces of a stated shape, the CueContext that reads the cues around a piece from a bounded window,
             * the DecisionTable of rule groups T-00 to T-18 (first match wins, the last rule of a group is its
             * default), the reading builders for numbers, technical digit groups, words and code-like text, the
             * shared Verbalizers that speak numbers, letters and separators, the NormalizationData that loads the
             * embedded word lists as strictly validated tables (a new list entry is a data edit, not a code change),
             * and the SentenceBreakPolicy with the clitic classifier. Production code of this subsystem is
             * independent of the DemaConsulting.PartOfSpeech package and of the Analysis subsystem; the Analysis
             * subsystem depends on it, never the reverse. */

        metadata info : SoftwareInfo {
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NormalizationSubsystemTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NormalizationExamplesTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/SpecConsistencyTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem.yaml");
        }

        part normalizationAlignment : NormalizationAlignment;
        part textNormalizer : TextNormalizer;
        part spanClassifier : SpanClassifier;
        part cueContext : CueContext;
        part decisionTable : DecisionTable;
        part numericReadings : NumericReadings;
        part technicalReadings : TechnicalReadings;
        part wordReadings : WordReadings;
        part dialectReadings : DialectReadings;
        part verbalizers : Verbalizers;
        part normalizationData : NormalizationData;
        part sentenceBreakPolicy : SentenceBreakPolicy;
    }
}
