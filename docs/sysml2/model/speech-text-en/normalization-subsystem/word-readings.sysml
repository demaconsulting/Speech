package SpeechTextEn_WordReadings {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_SpanClassifier::*;
    private import SpeechTextEn_CueContext::*;
    private import SpeechTextEn_NormalizationData::*;
    private import SpeechTextEn_NormalizationAlignment::*;
    private import SpeechTextEn_Verbalizers::*;
    private import SpeechTextEn_TechnicalReadings::*;

    part def WordReadings {
        doc /* Internal, stateless builders of the readings of words that the decision table picks: the canonical Roman
             * numeral parser and its context (cardinal, regnal ordinal, letters), listed abbreviations and titles chosen
             * by their context guards and the words around them, calendar words, places, Latin forms and compounds,
             * with the role and the end of the period that decide the sentence break; acronyms and initialisms (listed
             * mode, fallback test, shouted text, plurals and dotted capitals) and letter-digit tokens. Each reading
             * takes the pieces around a word and returns the words or the spans; whether a piece is such a word is
             * decided by the rules, never here. Every word list is data. Thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/WordReadings.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/WordGroupsTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/word-readings.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/word-readings.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/word-readings.yaml");
        }

        // Reads the pieces around a word and the cue words.
        dependency WordReadings to SpanClassifier;
        dependency WordReadings to CueContext;
        // Reads abbreviations, acronyms, calendar words, places, Latin forms and Roman contexts.
        dependency WordReadings to NormalizationData;
        // Names what produced a span.
        dependency WordReadings to NormalizationAlignment;
        // Spells letters and speaks cardinals and ordinals.
        dependency WordReadings to Verbalizers;
        // Reads the digit parts of a letter-digit token.
        dependency WordReadings to TechnicalReadings;
    }
}
