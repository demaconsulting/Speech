package SpeechTextEn_HeteronymSubsystem {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_ConceptCatalog::*;
    private import SpeechTextEn_HeteronymClassifier::*;
    private import SpeechTextEn_HeteronymFeatureExtractor::*;
    private import SpeechTextEn_ReadingInventory::*;
    private import SpeechTextEn_HeteronymModel::*;

    part def HeteronymSubsystem {
        doc /* The English heteronym reading support: the reading inventory (which readings a word such as record can
             * have, with the public ReadingInventory, and the headword groups of lemmas that share a written form), the
             * deterministic feature extraction that turns a tagged sentence into 32-bit feature keys, the catalog of
             * named, data-defined context concepts (one feature of the model per concept that holds), the heteronym
             * model format (HETW version 2: exact per-headword weights, a shared prior for the reading roles, and the
             * identity of the feature set, inventory and concept catalog) with its strict loader, and the classifier
             * that picks one of a word's candidate readings with a calibrated confidence and can explain the decision.
             * Only ReadingInventory is public; everything else is internal. The inventory tables, the concept tables
             * and the trained model (heteronyms.bin) are embedded in the package, so the classifier is effective for the
             * default analyzer and only where an analyzer has a model source. Production code of this subsystem is
             * independent of the Analysis subsystem, the DemaConsulting.PartOfSpeech package and the diagnostics sink;
             * the Analysis subsystem depends on it, never the reverse. */

        metadata info : SoftwareInfo {
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/HeteronymSubsystemTests.cs");
            designFiles = ("docs/design/speech-text-en/heteronym-subsystem.md");
            verificationFiles = ("docs/verification/speech-text-en/heteronym-subsystem.md");
            requirementFiles = ("docs/reqstream/speech-text-en/heteronym-subsystem.yaml");
        }

        part readingInventory : ReadingInventory;
        part heteronymFeatureExtractor : HeteronymFeatureExtractor;
        part conceptCatalog : ConceptCatalog;
        part heteronymModel : HeteronymModel;
        part heteronymClassifier : HeteronymClassifier;
    }
}
