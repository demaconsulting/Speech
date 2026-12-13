package SpeechTextEn_DialectReadings {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_SpanClassifier::*;
    private import SpeechTextEn_CueContext::*;
    private import SpeechTextEn_NormalizationData::*;
    private import SpeechTextEn_NormalizationAlignment::*;
    private import SpeechTextEn_Verbalizers::*;
    private import SpeechTextEn_NumericReadings::*;
    private import SpeechTextEn_TechnicalReadings::*;
    private import SpeechTextEn_WordReadings::*;

    part def DialectReadings {
        doc /* Internal, stateless builders of the readings of code-like and technical words that the decision table
             * picks: web addresses, e-mail addresses, paths, flags, hex literals, tags, entities, markdown and code
             * markup, with the separators named from the word lists by the dialect of the token, and the barrier-safe
             * cut of such a token at the characters no span may cover; hyphenated tokens read part by part; marks,
             * symbols, hash signs and glued symbols; camel and Pascal case words and chemical formulas. Each reading
             * takes the text of a token or the pieces around it and returns the words or the spans; whether a piece
             * is such a token is decided by the rules, never here. Thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/DialectReadings.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/WordGroupsTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NormalizationSubsystemTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/dialect-readings.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/dialect-readings.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/dialect-readings.yaml");
        }

        // Reads the pieces of a token and the cue words.
        dependency DialectReadings to SpanClassifier;
        dependency DialectReadings to CueContext;
        // Reads separators, code words, symbols, elements, mixed-case names, acronyms and weekdays.
        dependency DialectReadings to NormalizationData;
        // Names what produced a span and checks a spelled span against the letter-sequence grammar.
        dependency DialectReadings to NormalizationAlignment;
        // Spells letters and speaks digits, separators and years.
        dependency DialectReadings to Verbalizers;
        // Reads the numbers, versions, addresses and acronyms inside a token.
        dependency DialectReadings to NumericReadings;
        dependency DialectReadings to TechnicalReadings;
        dependency DialectReadings to WordReadings;
    }
}
