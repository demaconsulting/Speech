package SpeechTextEn_AcronymRecognizer {
    private import SoftwareItemMetadata::*;

    part def AcronymRecognizer {
        doc /* Internal recognizer of acronyms and initialisms: loads the embedded, self-authored acronyms lexicon
             * with strict validation and decides, case-sensitively, whether a token is spoken letter by letter
             * (listed forms, dotted forms, ampersand forms and short all-capital tokens without a vowel, the
             * plural of a listed or vowel-less initialism such as SCPs, and either after a lower-case prefix such as
             * pre-SCP), guarding
             * against all-capital shouting, of a whole sentence or of a run of capital words, by reporting whether a
             * listed form is ambiguous or is an ordinary vowel-less word and whether a capital word has the shape of an initialism. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/AcronymRecognizer.cs", "src/DemaConsulting.Speech.Text.En/Resources/acronyms.tsv");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/AcronymRecognizerTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/acronym-recognizer.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/acronym-recognizer.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/acronym-recognizer.yaml");
        }
    }
}
