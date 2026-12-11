package SpeechTextEn_TrainingSubsystem {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_ArtifactGuard::*;
    private import SpeechTextEn_ConceptPriorTrainer::*;
    private import SpeechTextEn_DeterministicMath::*;
    private import SpeechTextEn_DeterministicRandom::*;
    private import SpeechTextEn_EvaluateCommand::*;
    private import SpeechTextEn_EvaluationOverlay::*;
    private import SpeechTextEn_EvaluationRecord::*;
    private import SpeechTextEn_FeatureKeyAudit::*;
    private import SpeechTextEn_FitSettings::*;
    private import SpeechTextEn_FlipReport::*;
    private import SpeechTextEn_HeteronymEvaluator::*;
    private import SpeechTextEn_HeteronymTrainer::*;
    private import SpeechTextEn_LogisticSolver::*;
    private import SpeechTextEn_ModelSelection::*;
    private import SpeechTextEn_QualityStudy::*;
    private import SpeechTextEn_TrainCommand::*;
    private import SpeechTextEn_TrainPriorCommand::*;
    private import SpeechTextEn_TrainingCorpus::*;
    private import SpeechTextEn_TrainingRecord::*;

    part def TrainingSubsystem {
        doc /* The train-prior, train and evaluate commands of the non-shipped Text.En trainer: the corpus loader
             * that opens only the training, development and inventory files (TrainingCorpus), the deterministic
             * random generator and math (DeterministicRandom, DeterministicMath), the deterministic convex solver
             * (LogisticSolver), the pinned recipe and its overrides (FitSettings), the exact per-headword fit
             * (HeteronymTrainer), the feature key audit (FeatureKeyAudit), the frozen concept prior and its
             * held-out-lemma cross-validation (ConceptPriorTrainer), the model images (ModelSelection), the training
             * record (TrainingRecord) and the train and train-prior commands (TrainCommand, TrainPriorCommand), and
             * the end-to-end evaluator with baselines, strata, clustered bootstrap, a statistical quality gate over
             * four scored sets with fixed floors, flip classification and parity check (HeteronymEvaluator), the
             * bootstrap margin study and the per-headword flip report of the quality rule (QualityStudy, FlipReport),
             * the evaluation record with its gate rows, flip report and margin (EvaluationRecord) and its command
             * (EvaluateCommand), and the one rule that keeps an experiment from the committed files (ArtifactGuard).
             * It reuses the Text.En library's internal tokenization adapter, feature extractor,
             * concept catalog, scoring and model format through InternalsVisibleTo, so the trained model matches
             * what the analyzer computes. */

        metadata info : SoftwareInfo {
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystemTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem.yaml");
        }

        part trainingCorpus : TrainingCorpus;
        part deterministicRandom : DeterministicRandom;
        part deterministicMath : DeterministicMath;
        part logisticSolver : LogisticSolver;
        part fitSettings : FitSettings;
        part heteronymTrainer : HeteronymTrainer;
        part featureKeyAudit : FeatureKeyAudit;
        part conceptPriorTrainer : ConceptPriorTrainer;
        part modelSelection : ModelSelection;
        part trainingRecord : TrainingRecord;
        part trainCommand : TrainCommand;
        part trainPriorCommand : TrainPriorCommand;
        part heteronymEvaluator : HeteronymEvaluator;
        part qualityStudy : QualityStudy;
        part flipReport : FlipReport;
        part evaluationRecord : EvaluationRecord;
        part evaluateCommand : EvaluateCommand;
        part evaluationOverlay : EvaluationOverlay;
        part artifactGuard : ArtifactGuard;
    }
}
