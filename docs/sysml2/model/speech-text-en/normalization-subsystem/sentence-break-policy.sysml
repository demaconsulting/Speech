package SpeechTextEn_SentenceBreakPolicy {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_NormalizationAlignment::*;
    private import SpeechTextEn_NormalizationData::*;

    part def SentenceBreakPolicy {
        doc /* Internal, stateless token-level policies of the English normalizer, in two classes. The
             * SentenceBreakPolicy turns the role of an abbreviation reading (prefix, suffix, free, word or place) into
             * the period decision (absorbed into the span or kept as the sentence terminator) and the break edits
             * (suppress the tokenizer's break after a title, a continued name suffix or before a number; force a break
             * before a capitalized word) that it records in the aligned-text builder. The CliticClassifier recognizes
             * clitic tokens by spelling and decides the role of 's and 'd from the host and the following word, using the
             * clitic word lists; it never changes the spoken text and skips tokens that a directive names. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/SentenceBreakPolicy.cs", "src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/CliticClassifier.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/SentenceBreakPolicyTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/CliticClassifierTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/sentence-break-policy.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/sentence-break-policy.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/sentence-break-policy.yaml");
        }

        // Records forced and suppressed breaks and clitic marks in the builder, and reads tokens and directives.
        dependency SentenceBreakPolicy to NormalizationAlignment;
        // Reads the abbreviation roles and the clitic context word lists.
        dependency SentenceBreakPolicy to NormalizationData;
    }
}
