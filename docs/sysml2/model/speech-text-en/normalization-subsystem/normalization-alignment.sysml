package SpeechTextEn_NormalizationAlignment {
    private import SoftwareItemMetadata::*;

    enum def NormalizationKind {
        enum Abbreviation;
        enum Initialism;
        enum Symbol;
        enum Apostrophe;
        enum Dropped;
        enum Number;
        enum Currency;
        enum DateTime;
        enum Unit;
        enum Override;
    }

    enum def CliticKind {
        enum None;
        enum Possessive;
        enum Is;
        enum Has;
        enum Would;
        enum Had;
        enum Will;
        enum Have;
        enum Are;
        enum Am;
        enum Not;
        enum Us;
    }

    enum def TokenDirectiveKind {
        enum Skip;
        enum Replace;
        enum Spell;
        enum Pronounce;
        enum Reading;
    }

    part def NormalizationAlignment {
        doc /* The alignment contract of the normalization: the public NormalizationKind (including the host-override
             * kind; the Apostrophe member is kept for stable values but no longer produced) and CliticKind enumerations
             * and the internal token, span, pronunciation mark, directive, builder and result types. A span records the
             * idea and the rule that produced it. The builder rejects any span or pronunciation mark that would break a
             * structural alignment invariant (overlap, wrong order, empty span, whitespace edge, surrogate cut, a
             * wrongly empty replacement, a spelled span that is not a letter sequence), validates break edits and clitic
             * marks, counts ambiguous readings, numeric fallbacks and the overrides applied and ignored, and the result
             * exposes the spans, the pronunciation marks and the reconciled sentence breaks; it also reports whether the
             * previous span directly touches a position and ends with a letter. The chunk-safety rule, the separating
             * spaces and the spoken vocabulary are guaranteed by the engine that fills the builder. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/NormalizationAlignment.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NormalizationAlignmentTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/Fakes/NormalizationHarness.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/normalization-alignment.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/normalization-alignment.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/normalization-alignment.yaml");
        }

        // Defines aligned replacement types whose offsets refer to text analysis tokens.
        dependency NormalizationAlignment to Speech_TextAnalysis::TextAnalysis;
    }
}
