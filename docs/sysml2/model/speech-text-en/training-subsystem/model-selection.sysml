package SpeechTextEn_ModelSelection {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_ConceptCatalog::*;
    private import SpeechTextEn_ConceptPriorTrainer::*;
    private import SpeechTextEn_DeterministicMath::*;
    private import SpeechTextEn_FitSettings::*;
    private import SpeechTextEn_HeteronymClassifier::*;
    private import SpeechTextEn_HeteronymFeatureExtractor::*;
    private import SpeechTextEn_HeteronymModel::*;
    private import SpeechTextEn_HeteronymTrainer::*;
    private import SpeechTextEn_ReadingInventory::*;
    private import SpeechTextEn_TrainingCorpus::*;
    private import SpeechTextEn_TrainingRecord::*;

    part def ModelSelection {
        doc /* Builds the model from the per-headword fit and the frozen concept prior with the pinned recipe, and
             * reports how it does: fits every group, compiles the compressed and the uncompressed model image whose
             * header carries the inventory version, the pinned temperature and scale, trainer version 3 and the data
             * hash, scores the aligned, ambiguous development rows with the model alone (natural and all rows
             * correct) and the calibration loss at the pinned temperature by the deterministic negative
             * log-likelihood, and gathers the training inputs (data and feature hashes, versions, the concept
             * catalog's version and hash, the prior's hash, row counts). Nothing is selected from the data. Also
             * holds the TrainedModel and FitReport values. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/ModelSelection.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/ModelSelectionTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/model-selection.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/model-selection.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/model-selection.yaml");
        }

        // Fits the groups with the headword trainer under the recipe and the frozen prior, scores the development
        // rows with the runtime's model scoring, computes the loss with the deterministic math, and writes the
        // model with the model writer.
        dependency ModelSelection to ConceptCatalog;
        dependency ModelSelection to ConceptPriorTrainer;
        dependency ModelSelection to DeterministicMath;
        dependency ModelSelection to FitSettings;
        dependency ModelSelection to HeteronymClassifier;
        dependency ModelSelection to HeteronymFeatureExtractor;
        dependency ModelSelection to HeteronymModel;
        dependency ModelSelection to HeteronymTrainer;
        dependency ModelSelection to ReadingInventory;
        dependency ModelSelection to TrainingCorpus;
        dependency ModelSelection to TrainingRecord;
    }
}
