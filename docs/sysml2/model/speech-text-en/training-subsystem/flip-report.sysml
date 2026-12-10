package SpeechTextEn_FlipReport {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_HeteronymEvaluator::*;
    private import SpeechTextEn_HeteronymClassifier::*;
    private import SpeechTextEn_HeteronymModel::*;
    private import SpeechTextEn_QualityStudy::*;

    part def FlipReport {
        doc /* The per-headword flip report of the quality rule: the model-only decisions (the highest integer score of
             * the model's own weights, a tie to the earlier candidate, no curated cue prior) that differ between a
             * previous and a current model on every aligned training, development and gate row with more than one
             * candidate, classified as fixed, broken or changed and tallied per headword and set. Only headwords with a
             * changed decision are listed, in ordinal order, with the totals per set, so a change meant to touch one
             * word is seen to touch only that word. Informational: the report never fails. Holds the FlipRow,
             * HeadwordFlips and SetFlips records and the FlipReport class. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/FlipReport.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/FlipReportTests.cs", "test/DemaConsulting.Speech.Text.En.Trainer.Tests/Fakes/GroupedCorpusFixture.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/flip-report.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/flip-report.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/flip-report.yaml");
        }

        // Classifies each flip with the evaluator, takes the prepared gate rows from it and the gate sets from the
        // quality study, and decides the rows with the classifier of the library over the two loaded models.
        dependency FlipReport to HeteronymEvaluator;
        dependency FlipReport to HeteronymClassifier;
        dependency FlipReport to HeteronymModel;
        dependency FlipReport to QualityStudy;
    }
}
