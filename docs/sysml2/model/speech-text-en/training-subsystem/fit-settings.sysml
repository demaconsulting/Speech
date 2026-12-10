package SpeechTextEn_FitSettings {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_ConceptCatalog::*;
    private import SpeechTextEn_HeteronymFeatureExtractor::*;

    part def FitSettings {
        doc /* The pinned recipe of the per-headword fit and the only way to change it for an experiment: the scale 64,
             * the calibration temperature 392 over 20 (19.6), the prune threshold, the weight of natural rows, the
             * L2 regularization strength of each feature family class (lexical, structure and part of speech,
             * concept, bias) and of the shared prior, the solver's iteration cap and gradient tolerance and the
             * concept catalog version, with the range validation of every setting; and the text form of the ten
             * experiment overrides of the train and train-prior commands, checked and parsed with the invariant
             * culture. Holds the FitSettings and Regularization records and the FitOverrides class. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/FitSettings.cs", "tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/FitOverrides.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/FitSettingsTests.cs", "test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/FitOverridesTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/fit-settings.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/fit-settings.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/fit-settings.yaml");
        }

        // Takes the feature families of the extractor as the regularization classes and the version of the embedded
        // concept catalog as the default concepts version.
        dependency FitSettings to HeteronymFeatureExtractor;
        dependency FitSettings to ConceptCatalog;
    }
}
