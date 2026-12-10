package SpeechTextEn_HeteronymModel {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_HeteronymFeatureExtractor::*;
    private import SpeechTextEn_ReadingInventory::*;
    private import SpeechTextEn_ConceptCatalog::*;

    part def HeteronymModel {
        doc /* The immutable, thread-safe heteronym model (HETW format version 2) and its strict loader: exact integer
             * weights for every headword group (the lemmas that share a written form), looked up by reading id and
             * 32-bit feature key without hashing into a table that another word uses, a shared prior for each pair of a
             * reading role and a concept key, and the identity of what the model was trained with (feature-set version,
             * inventory version, concepts version and the SHA-256 of the concept tables). The loader reads the
             * strictly validated, optionally Deflate-compressed file (128-byte header, string table, prior, group table, key,
             * mask and weight columns) with bounded allocation, strict inflation and canonical-order checks, rejects any
             * corrupt, truncated or oversized input with a fixed-reason exception that never carries file content, and
             * hands over the versions and the hash of a well-formed file of another build so that the classifier can
             * report it as incompatible. The internal writer and the binary format primitives produce the one canonical
             * form of the same format (identical bytes whatever the order of the input), so tests can build models and
             * the trainer can write the model that the package embeds. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/HeteronymModel.cs", "src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/HeteronymModelWriter.cs", "src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/ModelBinaryFormat.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/HeteronymModelTests.cs");
            designFiles = ("docs/design/speech-text-en/heteronym-subsystem/heteronym-model.md");
            verificationFiles = ("docs/verification/speech-text-en/heteronym-subsystem/heteronym-model.md");
            requirementFiles = ("docs/reqstream/speech-text-en/heteronym-subsystem/heteronym-model.yaml");
        }

        // Shares the FNV constants of the feature hashing for the checksum and writes the feature-set version of
        // the running build into a model.
        dependency HeteronymModel to HeteronymFeatureExtractor;
        // Validates reading ids and prior roles with the one reading id grammar.
        dependency HeteronymModel to ReadingInventory;
        // Writes the version and the hash of the embedded concept catalog into a model by default.
        dependency HeteronymModel to ConceptCatalog;
    }
}
