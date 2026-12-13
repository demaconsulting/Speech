package SpeechTextEn_CueContext {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_NormalizationData::*;
    private import SpeechTextEn_SpanClassifier::*;

    part def CueContext {
        doc /* Internal, per-pass access to the pieces around the piece being decided and to the cue word lists. It finds
             * the nearest word-like neighbor before or after a piece within a window of three pieces (looking through
             * brackets and quotes, stopped by other punctuation), tests whether a neighbor is a cue word of a group at a
             * position, in every case or exactly as listed, counts an abbreviation and its period as one cue word,
             * and carries the sentence-start flags and the day and month order that the normalizer supplies. The text of a
             * piece is created once and only on demand. One instance serves one single-threaded pass. (The DateFieldOrder
             * it carries belongs to the TextNormalizer unit, which creates the context.) */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/CueContext.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/CueContextTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/cue-context.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/cue-context.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/cue-context.yaml");
        }

        // Reads the pieces and their shapes that the classifier produced.
        dependency CueContext to SpanClassifier;
        // Asks the cue word lists whether a neighbor is a cue word of a group.
        dependency CueContext to NormalizationData;
    }
}
