package SpeechTextEn_Verbalizers {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_NormalizationData::*;

    part def Verbalizers {
        doc /* Internal, stateless library of the shared ways of speaking numbers, letters and separators in English
             * words, called by every reading of the normalizer: cardinal, ordinal, year, decade and decimal words, digits
             * one at a time with the one zero rule, pairs and grouped digits, the four-digit identifier chosen by
             * syllable count, fractions, money and unit names, letter spelling, separator names by dialect, the
             * splitting of a replacement into spelled letter runs and words, the sentence-initial capital and the
             * syllable arithmetic. It reads ASCII digits only, returns lower-case words separated by single spaces,
             * is culture independent, documents its size limits and throws for a malformed argument. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/Verbalizers.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/VerbalizersTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/VerbalizersNumberWordsTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/Fakes/ReferenceNumberWords.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/verbalizers.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/verbalizers.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/verbalizers.yaml");
        }

        // Reads the named denominators and separator names, and uses the currency, unit and dialect records.
        dependency Verbalizers to NormalizationData;
    }
}
