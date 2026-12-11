package SpeechTextEn_TrainCommand {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_ArtifactGuard::*;
    private import SpeechTextEn_CheckDataCommand::*;
    private import SpeechTextEn_ConceptCatalog::*;
    private import SpeechTextEn_ConceptPriorTrainer::*;
    private import SpeechTextEn_FitSettings::*;
    private import SpeechTextEn_ModelSelection::*;
    private import SpeechTextEn_HeteronymModel::*;
    private import SpeechTextEn_TrainingCorpus::*;
    private import SpeechTextEn_TrainingRecord::*;

    part def TrainCommand {
        doc /* Command line entry of the trainer's train command: trains the model from the training and development
             * data, the pinned fit recipe and the frozen concept prior file (a missing or unusable file is an error
             * that says to run train-prior; training never fits or rewrites the prior) and writes the model file and
             * the training record, or with --check verifies that the committed model, record, recipe, prior file hash
             * and inputs are what retraining produces, naming every difference (a recompressed model with equal content
             * is current) and that the record's evaluation settings equal the code's. It refuses a recipe that differs
             * from the settings the prior file records it was fitted with, and copies the prior's provenance into the
             * record without recomputing it. Experiments (recipe overrides, another prior file) need --model-dir so
             * the committed files cannot be overwritten, decided by the ArtifactGuard rule. Exit codes: 0 trained or
             * current, 1 stale, 2 usage or input error. The Program.cs entry point only dispatches to this unit. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/TrainCommand.cs", "tools/DemaConsulting.Speech.Text.En.Trainer/Program.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/TrainCommandTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/train-command.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/train-command.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/train-command.yaml");
        }

        // Loads the training corpus and the frozen concept prior, trains the model with the pinned recipe and writes the
        // model and training record, or verifies them; the prior block of the record is a copy of the prior file's own
        // description; the embedded concept catalog identifies the prior; ArtifactGuard decides what may be written.
        dependency TrainCommand to ArtifactGuard;
        dependency TrainCommand to CheckDataCommand;
        dependency TrainCommand to ConceptCatalog;
        dependency TrainCommand to ConceptPriorTrainer;
        dependency TrainCommand to FitSettings;
        dependency TrainCommand to ModelSelection;
        dependency TrainCommand to HeteronymModel;
        dependency TrainCommand to TrainingCorpus;
        dependency TrainCommand to TrainingRecord;
    }
}
