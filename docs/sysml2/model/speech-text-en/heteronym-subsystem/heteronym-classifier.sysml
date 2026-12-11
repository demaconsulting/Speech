package SpeechTextEn_HeteronymClassifier {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_HeteronymFeatureExtractor::*;
    private import SpeechTextEn_ReadingInventory::*;
    private import SpeechTextEn_ConceptCatalog::*;
    private import SpeechTextEn_HeteronymModel::*;

    enum def ModelLoadStatus {
        enum NotShipped;
        enum Loaded;
        enum Invalid;
        enum Incompatible;
    }

    part def HeteronymClassifier {
        doc /* The internal classifier that chooses which reading of an inventory form a word occurrence has: scores
             * only the form's candidate readings with the per-word heteronym model and the shared concept prior (so a
             * reading that is not a
             * candidate can never win), breaks exact ties by inventory row order, and reports a
             * temperature-calibrated confidence; a form with one candidate is returned with confidence 1 without
             * touching the model. The decision uses integers only. It also explains a decision as an exact sum of named
             * terms (concepts, shared concepts, part-of-speech, structure and lexical features, the per-word bias and
             * the curated cues, with the runner-up and the margin) through the same scoring code with a sink that
             * records the terms, and it checks that a model fits the build (feature set, inventory version and concept
             * catalog hash). Nine fixed, hand-written priors (adjective,
             * auxiliary, postnominal, unit-modifier, noun-form, past-time, context, fronted base-form and past-narrative
             * cues) add a bonus to a reading in constructions that listening
             * found the model getting wrong; the auxiliary cue adds it to a reading whose part-of-speech hint includes
             * AUX when the tagger tags the word AUX after a subject (a proper noun, a noun or a non-possessive
             * pronoun), the postnominal cue adds it to an adjective reading whose lemma is the form when the word
             * follows a singular indefinite pronoun (everyone present), the unit-modifier cue adds it to an
             * adjective reading of a capitalized word that has a proper-name reading when the word stands before a
             * capitalized formation noun (Mobile Task Force), the fronted base-form cue adds it to every reading that
             * is not a past tense for a verb that starts a concessive clause (read as I might), and the past-narrative
             * cue adds a small one to the zero-marked past tense of a bare verb after its subject in a sentence with a
             * past auxiliary. The context cue adds its prior to a reading with a cue word within three words: the rip
             * of tear (a body or material word) and, with a stronger prior and no effect when the tagger tags the word VERB
             * or AUX, the metal of lead (a closed vocabulary of the material domain: the lead pipe), and the line of row (a closed
             * vocabulary of tables and seating, a word of position before it, in a row: each row of the table) unless a quarrel
             * preposition follows, and the guide of lead (a possessive determiner, an indefinite article or the possessive of a
             * dog before it, no noun after it: follow my lead, a promising lead) unless a word of the material vocabulary is
             * near. It also holds the lazy, once-only model provider
             * that opens and loads the model on first use and records a missing, invalid or incompatible model as a
             * cached status instead of throwing. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/HeteronymClassifier.cs", "src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/HeteronymExplanation.cs", "src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/FeatureDescriber.cs", "src/DemaConsulting.Speech.Text.En/HeteronymSubsystem/HeteronymModelProvider.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/HeteronymClassifierTests.cs", "test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/FeatureDescriberTests.cs");
            designFiles = ("docs/design/speech-text-en/heteronym-subsystem/heteronym-classifier.md");
            verificationFiles = ("docs/verification/speech-text-en/heteronym-subsystem/heteronym-classifier.md");
            requirementFiles = ("docs/reqstream/speech-text-en/heteronym-subsystem/heteronym-classifier.yaml");
        }

        // Scores a form's inventory candidates with the heteronym model over the extracted context
        // features and the concepts of the embedded catalog, and names the features of an explanation.
        dependency HeteronymClassifier to HeteronymFeatureExtractor;
        dependency HeteronymClassifier to ReadingInventory;
        dependency HeteronymClassifier to ConceptCatalog;
        dependency HeteronymClassifier to HeteronymModel;
    }
}
