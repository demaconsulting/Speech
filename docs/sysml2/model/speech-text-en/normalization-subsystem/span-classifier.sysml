package SpeechTextEn_SpanClassifier {
    private import SoftwareItemMetadata::*;

    part def SpanClassifier {
        doc /* Internal, stateless first stages of the English normalizer. The TextPreparer folds look-alike characters
             * (full-width characters, the digits of other scripts, the minus sign) one unit for one unit and finds the
             * runs of invisible characters, which the view shows as white space. The SpanClassifier then cuts the
             * folded text into whitespace-free pieces (a core with its brackets, quotes and trailing punctuation as
             * pieces of their own) and gives each the shape its characters alone decide, with a glued sign or currency
             * sign recorded as a prefix. It never decides what a shape means. It reads the text once, uses no
             * regular expression and no data table, honors cancellation and is thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/SpanClassifier.cs", "src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/TextPreparer.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/SpanClassifierTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/TextPreparerTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/span-classifier.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/span-classifier.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/span-classifier.yaml");
        }
    }
}
