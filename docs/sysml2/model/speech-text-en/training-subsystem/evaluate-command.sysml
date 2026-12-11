package SpeechTextEn_EvaluateCommand {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_ArtifactGuard::*;
    private import SpeechTextEn_CheckDataCommand::*;
    private import SpeechTextEn_EvaluationOverlay::*;
    private import SpeechTextEn_EvaluationRecord::*;
    private import SpeechTextEn_FlipReport::*;
    private import SpeechTextEn_HeteronymEvaluator::*;
    private import SpeechTextEn_QualityStudy::*;
    private import SpeechTextEn_HeteronymModel::*;
    private import SpeechTextEn_TrainCommand::*;
    private import SpeechTextEn_TrainingCorpus::*;
    private import SpeechTextEn_TrainingRecord::*;

    part def EvaluateCommand {
        doc /* Command line entry of the trainer's evaluate command: evaluates the model on the development and
             * holdout sets and the evaluation overlays, decides the statistical quality gate over the regression
             * overlay, both holdouts and the generalization set against the fixed floors of the record, prints the
             * flips of the model under test against the committed record, and runs on request the bootstrap margin study
             * (--margin, --refits: information only, never a verdict), the per-headword flip report against a previous
             * model (--flips-against) and the run-time bench of the heteronym path (--bench, informational, never
             * recorded; RuntimeBench is part of this unit). It writes or verifies the evaluation record, whose margin
             * file always holds the margin study; everything that refits the model uses the training record of the
             * model under test (--record, or beside the model) and the prior it names, and --write goes into the
             * committed folder only for the committed run (the ArtifactGuard rule). A holdout file is read only when
             * the gate, an explicit holdout set,
             * the margin study, the flip report or the record asks for it. Exit codes: 0 done or gate passed, 1 gate
             * failed or record stale, 2 usage or input error or a missing gate set. The Program.cs entry point only
             * dispatches to this unit. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/EvaluateCommand.cs", "tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/RuntimeBench.cs", "tools/DemaConsulting.Speech.Text.En.Trainer/Program.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/EvaluateCommandTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/evaluate-command.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/evaluate-command.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/evaluate-command.yaml");
        }

        // Loads the model and corpus, evaluates them with overlays, applies the fixed-floor quality gate, runs the
        // margin study, the flip report and the bench on request, and writes the evaluation record.
        dependency EvaluateCommand to ArtifactGuard;
        dependency EvaluateCommand to CheckDataCommand;
        dependency EvaluateCommand to EvaluationOverlay;
        dependency EvaluateCommand to EvaluationRecord;
        dependency EvaluateCommand to FlipReport;
        dependency EvaluateCommand to HeteronymEvaluator;
        dependency EvaluateCommand to QualityStudy;
        dependency EvaluateCommand to HeteronymModel;
        dependency EvaluateCommand to TrainCommand;
        dependency EvaluateCommand to TrainingCorpus;
        dependency EvaluateCommand to TrainingRecord;
    }
}
