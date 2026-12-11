package SpeechTextEn_ConceptPriorTrainer {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_ConceptCatalog::*;
    private import SpeechTextEn_FitSettings::*;
    private import SpeechTextEn_HeteronymModel::*;
    private import SpeechTextEn_HeteronymTrainer::*;
    private import SpeechTextEn_LogisticSolver::*;
    private import SpeechTextEn_ReadingInventory::*;
    private import SpeechTextEn_TrainingCorpus::*;
    private import SpeechTextEn_TrainingRecord::*;

    part def ConceptPriorTrainer {
        doc /* The frozen shared layer of the heteronym model. Fits, with one global logistic regression over the
             * training rows of all words, the stored integer weight that each shared-scope concept adds to the
             * readings of each role that several lemmas share (no offset and no bias, natural rows counted more,
             * rows in canonical content order), measures by five-fold held-out-lemma cross-validation how well the
             * layer alone decides words it was not fitted on (accuracy in basis points), and holds the prior itself:
             * its canonical file concept-prior.tsv (UTF-8, LF, metadata lines for the layout version, the scale, the
             * temperature, the SHA-256 of the concept catalog and the provenance of its own fit, then role, concept
             * name and weight in order), its
             * SHA-256 identity, a strict parser, the role-and-concept sums that every headword's fit takes as offsets,
             * and the entries the model writer stores. Also holds the ConceptPrior, PriorProvenance, PriorWeight and
             * PriorCrossValidation values. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/ConceptPriorTrainer.cs", "tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/ConceptPrior.cs", "tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/PriorProvenance.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/ConceptPriorTrainerTests.cs", "test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/ConceptPriorTests.cs", "test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/PriorProvenanceTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/concept-prior-trainer.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/concept-prior-trainer.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/concept-prior-trainer.yaml");
        }

        // Fits with the solver under the recipe, takes the canonical row order and the quantization of the headword
        // trainer, reads the prepared rows, the concept catalog and the roles of the inventory, writes the model's
        // prior entries and describes the prior for the training record.
        dependency ConceptPriorTrainer to ConceptCatalog;
        dependency ConceptPriorTrainer to FitSettings;
        dependency ConceptPriorTrainer to HeteronymModel;
        dependency ConceptPriorTrainer to HeteronymTrainer;
        dependency ConceptPriorTrainer to LogisticSolver;
        dependency ConceptPriorTrainer to ReadingInventory;
        dependency ConceptPriorTrainer to TrainingCorpus;
        dependency ConceptPriorTrainer to TrainingRecord;
    }
}
