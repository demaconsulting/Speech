package SpeechTextEn_NumericReadings {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_SpanClassifier::*;
    private import SpeechTextEn_CueContext::*;
    private import SpeechTextEn_NormalizationData::*;
    private import SpeechTextEn_NormalizationAlignment::*;
    private import SpeechTextEn_Verbalizers::*;
    private import SpeechTextEn_TechnicalReadings::*;
    private import SpeechTextEn_WordReadings::*;

    part def NumericReadings {
        doc /* Internal, stateless builders of the numeric readings that the decision table picks: military, clock and
             * glued times, durations, whole numbers, decimals, ranges, pairs and lists; fractions, money in every
             * currency form, percent and per mille, magnitudes, powers, scientific notation, degrees and feet and
             * inches, plural numbers, amounts and units; and the span readings that take the sign, currency, unit or
             * meridiem after a number into the same reading. Each reading takes the digit groups or the pieces of a
             * number and returns the words or the spans; whether a piece is such a number is decided by the rules,
             * never here. A shape beyond a size limit is left as written and marked as a fallback. Thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/NumericReadings.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NumericReadingsTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NumericGroupsTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/numeric-readings.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/numeric-readings.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/numeric-readings.yaml");
        }

        // Reads the pieces around a number and the cue words.
        dependency NumericReadings to SpanClassifier;
        dependency NumericReadings to CueContext;
        // Reads money, denominators, units, magnitudes, months, zones and symbols.
        dependency NumericReadings to NormalizationData;
        // Names what produced a span.
        dependency NumericReadings to NormalizationAlignment;
        // Speaks the numbers.
        dependency NumericReadings to Verbalizers;
        // Reads identifier digits for a contiguous set or a phone group.
        dependency NumericReadings to TechnicalReadings;
        // Gives the role of the period of a meridiem.
        dependency NumericReadings to WordReadings;
    }
}
