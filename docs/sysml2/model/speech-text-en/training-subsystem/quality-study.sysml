package SpeechTextEn_QualityStudy {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_FitSettings::*;
    private import SpeechTextEn_HeteronymEvaluator::*;
    private import SpeechTextEn_HeteronymModel::*;
    private import SpeechTextEn_HeteronymTrainer::*;
    private import SpeechTextEn_DeterministicRandom::*;
    private import SpeechTextEn_TrainingRecord::*;

    part def QualityStudy {
        doc /* The bootstrap margin study of the quality rule: refits the whole heteronym model 10 to 20 times on
             * within-headword resamples of the training rows (multiplicities drawn with SplitMix64 keyed by the margin
             * seed, the refit number and the group name, so each group is independent of any other and an edit of one
             * word changes only its group), keeps the frozen prior, scores every refit end to end on each gate set like
             * the gate, and reports per set the rows, the fixed floor and the correct count of each refit with the
             * exact integer statistics mean, sample standard deviation and mean minus two deviations in basis points
             * (the mean rounded half away from zero, the deviation half up, the last one down). It is information, not
             * a gate. Holds the MarginSetResult,
             * MarginGateSet and MarginReport records and the MarginStudy class. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/QualityStudy.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/QualityStudyTests.cs", "test/DemaConsulting.Speech.Text.En.Trainer.Tests/Fakes/GroupedCorpusFixture.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/quality-study.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/quality-study.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/quality-study.yaml");
        }

        // Refits the groups with resampled multiplicities through the trainer, scores the refit models with the
        // evaluator, draws the resamples with the deterministic generator, and takes the floors and the margin seed
        // from the evaluation settings.
        dependency QualityStudy to FitSettings;
        dependency QualityStudy to HeteronymEvaluator;
        dependency QualityStudy to HeteronymModel;
        dependency QualityStudy to HeteronymTrainer;
        dependency QualityStudy to DeterministicRandom;
        dependency QualityStudy to TrainingRecord;
    }
}
