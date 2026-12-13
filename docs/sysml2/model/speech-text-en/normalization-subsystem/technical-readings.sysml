package SpeechTextEn_TechnicalReadings {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_SpanClassifier::*;
    private import SpeechTextEn_CueContext::*;
    private import SpeechTextEn_NormalizationData::*;
    private import SpeechTextEn_NormalizationAlignment::*;
    private import SpeechTextEn_Verbalizers::*;

    part def TechnicalReadings {
        doc /* Internal, stateless builders of the readings of technical digit groups that the decision table picks:
             * digit by digit in bounded chunks, the identifier reading of three or more digits, dashed and paused
             * groups, the ISBN and phone shapes, versions, IP addresses (also with a port), and phone numbers,
             * including a number written as several pieces (one span for each whitespace-free chunk, with the pauses
             * at the chunk ends), a bracketed area code and a vanity number. Each reading takes digit groups or the
             * pieces of a number and returns the words or the spans; whether a piece is such a token is decided by
             * the rules, never here. Thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/TechnicalReadings.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/TechnicalReadingsTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NumericGroupsTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/technical-readings.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/technical-readings.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/technical-readings.yaml");
        }

        // Reads the pieces of a phone number and the cue words before it.
        dependency TechnicalReadings to SpanClassifier;
        dependency TechnicalReadings to CueContext;
        // Reads the listed service codes.
        dependency TechnicalReadings to NormalizationData;
        // Names what produced a span.
        dependency TechnicalReadings to NormalizationAlignment;
        // Speaks digits, cardinals, years and grouped digits.
        dependency TechnicalReadings to Verbalizers;
    }
}
