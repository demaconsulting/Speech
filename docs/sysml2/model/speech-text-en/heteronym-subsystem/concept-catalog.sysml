package SpeechTextEn_ConceptCatalog {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_HeteronymFeatureExtractor::*;

    part def ConceptCatalog {
        doc /* The internal, frozen and versioned catalog of named concepts that describe the context of a heteronym
             * target word in plain grammatical and topical terms (a determiner right before, a sure noun tag, water
             * words nearby). The concepts are defined as data in two embedded tables (concepts.tsv and lists.tsv) that
             * a strict parser validates (every defect is a defective build naming the table, line and concept), carry
             * a catalog version and a SHA-256 fingerprint of the exact table bytes that a model records, give each
             * concept a feature key that depends on its name only, and are decided by a compiled, allocation-free
             * evaluator that precomputes per-offset tag, class, word-list and punctuation bit masks from the token
             * description of the feature extractor and returns the active concepts as a 128-bit set. The feature
             * extractor appends one feature per active concept, the trainer and the classifier use the catalog's
             * identity to bind a model to it. The unit is immutable and thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/ConceptCatalog.cs", "src/DemaConsulting.Speech.Text.En/Resources/concepts.tsv", "src/DemaConsulting.Speech.Text.En/Resources/lists.tsv");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/ConceptCatalogTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/ConceptCatalogBenchmark.cs", "test/DemaConsulting.Speech.Text.En.Tests/Fakes/AnnotatedSentence.cs", "test/DemaConsulting.Speech.Text.En.Tests/Fakes/ReferenceConceptInterpreter.cs", "test/DemaConsulting.Speech.Text.En.Tests/TestData/concept-examples.tsv", "test/DemaConsulting.Speech.Text.En.Tests/TestData/concept-activations.tsv");
            designFiles = ("docs/design/speech-text-en/heteronym-subsystem/concept-catalog.md");
            verificationFiles = ("docs/verification/speech-text-en/heteronym-subsystem/concept-catalog.md");
            requirementFiles = ("docs/reqstream/speech-text-en/heteronym-subsystem/concept-catalog.yaml");
        }

        // Reads the token description (class, shape, tag, confidence and hashes) and shares the hash functions of the
        // feature set, so a word matches a list exactly when the feature extractor sees the same normalized form.
        dependency ConceptCatalog to HeteronymFeatureExtractor;
    }
}
