package SpeechTextEn_FeatureKeyAudit {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_HeteronymFeatureExtractor::*;

    part def FeatureKeyAudit {
        doc /* The audit that no two different features of one headword group share a 32-bit feature key: it records
             * each key with its feature identity (template and arguments), accepts the same feature again, refuses a
             * different feature with the same key naming the group, the key and both features, and gives the feature
             * family (bias, lexical, structure, part of speech, concept) of each key from the extractor's
             * template-to-family table, which decides the regularization class. Also holds the FeatureRecorder
             * observer that keeps the features of one extraction in order, and the RecordedFeature and
             * FeatureIdentity values. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/FeatureKeyAudit.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/FeatureKeyAuditTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/feature-key-audit.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/feature-key-audit.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/feature-key-audit.yaml");
        }

        // Implements the extractor's feature observer and takes the template numbers and the feature families from
        // the feature-set definition.
        dependency FeatureKeyAudit to HeteronymFeatureExtractor;
    }
}
