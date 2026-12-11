package SpeechTextEn_HeteronymFeatureExtractor {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_ConceptCatalog::*;

    part def HeteronymFeatureExtractor {
        doc /* Internal, deterministic feature extraction for one heteronym occurrence (feature set 2): builds the
             * sentence context (word class, shape and part of speech code of each token) from the tagged tokens,
             * derives the fixed feature templates of the target word and its neighbors, appends one feature for every
             * concept of the concept catalog that holds for the target, and gives each feature a 32-bit key from its
             * template number and arguments with stable integer hash functions (FeatureHashing), so the same sentence
             * yields the same keys on every platform. Each template belongs to one feature family (bias, lexical,
             * structure, part of speech or concept), and an optional observer is told the identity of every key. The
             * feature set carries a version number that a model records; extraction allocates nothing on the heap per
             * occurrence and does no culture-aware comparison. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/HeteronymFeatureExtractor.cs", "src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/HeteronymContext.cs", "src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/FeatureHashing.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/HeteronymFeatureExtractorTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/TestData/heteronym-feature-vectors.tsv");
            designFiles = ("docs/design/speech-text-en/heteronym-subsystem/heteronym-feature-extractor.md");
            verificationFiles = ("docs/verification/speech-text-en/heteronym-subsystem/heteronym-feature-extractor.md");
            requirementFiles = ("docs/reqstream/speech-text-en/heteronym-subsystem/heteronym-feature-extractor.yaml");
        }

        // Asks the concept catalog which concepts hold for the target and takes their feature keys.
        dependency HeteronymFeatureExtractor to ConceptCatalog;
    }
}
