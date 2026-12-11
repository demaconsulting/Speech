package SpeechTextEn_TrainPriorCommand {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_ArtifactGuard::*;
    private import SpeechTextEn_CheckDataCommand::*;
    private import SpeechTextEn_ConceptPriorTrainer::*;
    private import SpeechTextEn_FitSettings::*;
    private import SpeechTextEn_TrainCommand::*;
    private import SpeechTextEn_TrainingCorpus::*;
    private import SpeechTextEn_TrainingRecord::*;

    part def TrainPriorCommand {
        doc /* Command line entry of the trainer's train-prior command: fits the frozen shared concept prior from the
             * training rows with the pinned recipe, writes it deterministically as concept-prior.tsv together with the
             * provenance of the fit (recipe, versions, the data hash of the rows and their cross-validation; the only
             * writer of the file, train never changes it), prints the held-out-lemma cross-validation by fold and in
             * total with its difference to the value in the training record, says whether the file is unchanged, and
             * when the record holds a valid one rewrites its prior block only (a copy of the file's description), so
             * that train --check names the prior as stale until the model is trained again. Recipe overrides, and a
             * prior file other than the committed one, need --model-dir (the ArtifactGuard rule). Exit codes: 0
             * written, 2 usage, input or data error. The Program.cs entry point only dispatches to this unit. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/TrainPriorCommand.cs", "tools/DemaConsulting.Speech.Text.En.Trainer/Program.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/TrainPriorCommandTests.cs", "test/DemaConsulting.Speech.Text.En.Trainer.Tests/Fakes/GroupedCorpusFixture.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/train-prior-command.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/train-prior-command.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/train-prior-command.yaml");
        }

        // Loads the training corpus, fits the prior and its cross-validation, writes the prior file and updates the prior
        // block of the training record; shares the option parser, the locations and the record reader of the train command.
        dependency TrainPriorCommand to ArtifactGuard;
        dependency TrainPriorCommand to CheckDataCommand;
        dependency TrainPriorCommand to ConceptPriorTrainer;
        dependency TrainPriorCommand to FitSettings;
        dependency TrainPriorCommand to TrainCommand;
        dependency TrainPriorCommand to TrainingCorpus;
        dependency TrainPriorCommand to TrainingRecord;
    }
}
