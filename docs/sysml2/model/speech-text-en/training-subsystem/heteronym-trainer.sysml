package SpeechTextEn_HeteronymTrainer {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_DeterministicRandom::*;
    private import SpeechTextEn_HeteronymClassifier::*;
    private import SpeechTextEn_HeteronymFeatureExtractor::*;
    private import SpeechTextEn_ReadingInventory::*;
    private import SpeechTextEn_TrainingCorpus::*;
    private import SpeechTextEn_TrainingRecord::*;

    part def HeteronymTrainer {
        doc /* Candidate-restricted averaged perceptron over the hashed features in integer arithmetic:
             * per-feature-occurrence updates scored with the runtime's own scoring, a seeded shuffle with natural
             * rows repeated, exact averaging in 64-bit integers, and scaling, rounding, clamping and pruning into
             * deployable 16-bit weights after each epoch. Also holds the EpochWeights and ShortWeights values. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/HeteronymTrainer.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/HeteronymTrainerTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/heteronym-trainer.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/heteronym-trainer.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/heteronym-trainer.yaml");
        }

        // Trains on corpus rows with runtime features and classifier scoring, using seeded randomness for
        // determinism.
        dependency HeteronymTrainer to DeterministicRandom;
        dependency HeteronymTrainer to HeteronymClassifier;
        dependency HeteronymTrainer to HeteronymFeatureExtractor;
        dependency HeteronymTrainer to ReadingInventory;
        dependency HeteronymTrainer to TrainingCorpus;
        dependency HeteronymTrainer to TrainingRecord;
    }
}
