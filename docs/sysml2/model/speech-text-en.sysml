package SpeechTextEn {
    private import SoftwareItemMetadata::*;
    private import OtsDependencies::*;
    private import SpeechTextEn_AnalysisSubsystem::*;
    private import SpeechTextEn_HeteronymSubsystem::*;
    private import SpeechTextEn_NormalizationSubsystem::*;

    doc
    /*
     * SpeechTextEn is the DemaConsulting.Speech.Text.En library that supplies an English implementation of the Speech
     * library's ITextAnalyzer seam: part-of-speech annotation of the words of a speech request, normalization of
     * abbreviations, symbols, apostrophes and initialisms into aligned spoken forms, host-supplied pronunciation
     * overrides, letter sequences marked to be spelled, heteronym reading ids with a confidence (from a host reading
     * override, or from the trained model that the package embeds), and authoritative sentence boundaries, delivered
     * to an annotation-aware synthesis backend as language-neutral annotations. The Analysis subsystem depends on the
     * Normalization subsystem and the Heteronym subsystem, never the reverse. Speech must never
     * depend on it. It depends on the Speech library's public API and on the DemaConsulting.PartOfSpeech package (an
     * OTS item), and on no inference runtime. The repository-only trainer tool (tools/DemaConsulting.Speech.Text.En.Trainer)
     * is not a software item and is not modeled here: it trains the embedded heteronym model with the library's own
     * internal feature extractor, scoring and model format (through InternalsVisibleTo), and the speech-cli tool's analyze
     * command reaches the analyzer's internal explain API in the same way (the library grants InternalsVisibleTo to
     * DemaConsulting.Speech.Cli and its tests, the tool has a project reference to the library, and the public API is
     * unchanged).
     */

    part def SpeechTextEnSystem {
        doc /* The SpeechTextEn library as a whole. */

        metadata info : SoftwareInfo {
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/SpeechTextEnTests.cs");
            designFiles = ("docs/design/speech-text-en.md");
            verificationFiles = ("docs/verification/speech-text-en.md");
            requirementFiles = ("docs/reqstream/speech-text-en.yaml");
        }

        part analysisSubsystem : AnalysisSubsystem;
        part normalizationSubsystem : NormalizationSubsystem;
        part heteronymSubsystem : HeteronymSubsystem;
        part partOfSpeech : PartOfSpeech;
    }
}
