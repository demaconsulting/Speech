package SpeechTextEn_HeteronymTrainer {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_ConceptCatalog::*;
    private import SpeechTextEn_FeatureKeyAudit::*;
    private import SpeechTextEn_FitSettings::*;
    private import SpeechTextEn_HeteronymFeatureExtractor::*;
    private import SpeechTextEn_HeteronymModel::*;
    private import SpeechTextEn_LogisticSolver::*;
    private import SpeechTextEn_ReadingInventory::*;
    private import SpeechTextEn_TrainingCorpus::*;

    part def HeteronymTrainer {
        doc /* Per-headword exact fit of the heteronym model: for every headword group (the lemmas that share a
             * written form) an L2-regularized multinomial logistic regression over that group's own training rows,
             * fitted around the offsets of the frozen concept prior with rows taken in a canonical order of their
             * content, solved by the logistic solver to a gradient tolerance (a group that does not converge is a
             * hard error naming the groups), audited for 32-bit feature key collisions, and quantized to 16-bit
             * stored weights and pruned. A group's weights depend only on that group's rows, the prior and the
             * settings. Also holds the GroupFit result. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/HeteronymTrainer.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/HeteronymTrainerTests.cs", "test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/HeteronymTrainerRealDataTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/heteronym-trainer.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/heteronym-trainer.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/heteronym-trainer.yaml");
        }

        // Fits each group from the prepared rows of the corpus with the solver, the settings and the frozen prior,
        // re-extracts the features of a row with the extractor and audits their keys, and writes the model's group
        // input records. The prior trainer also uses this unit (the row order and the quantization), so the
        // reference to its prior is qualified and not imported.
        dependency HeteronymTrainer to ConceptCatalog;
        dependency HeteronymTrainer to SpeechTextEn_ConceptPriorTrainer::ConceptPriorTrainer;
        dependency HeteronymTrainer to FeatureKeyAudit;
        dependency HeteronymTrainer to FitSettings;
        dependency HeteronymTrainer to HeteronymFeatureExtractor;
        dependency HeteronymTrainer to HeteronymModel;
        dependency HeteronymTrainer to LogisticSolver;
        dependency HeteronymTrainer to ReadingInventory;
        dependency HeteronymTrainer to TrainingCorpus;
    }
}
