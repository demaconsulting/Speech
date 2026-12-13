package SpeechTextEn_NormalizationData {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_NormalizationAlignment::*;

    part def NormalizationData {
        doc /* Internal, immutable word lists of the English normalizer: the 22 tab-separated tables (abbreviations,
             * acronyms, calendar, clitics, code words, cue words, currencies, denominators, elements, emoticons, idioms,
             * Latin abbreviations, letter compounds, mixed-case names, name tokens, places, Roman contexts, separators,
             * symbols, units, word parts and zones) embedded in the assembly, read by a strict reader (exact header, no
             * surrounding white space, no BOM, LF only), validated per table (unique keys, closed enumerations, the
             * spoken-text grammar, one default reading per abbreviation, guards, currency, calendar and other rules)
             * and indexed once for typed lookups. Every defect fails with file, line and reason, nothing is repaired.
             * The lists are data: a new acronym, abbreviation, unit or cue word is a row with no code change. The
             * default instance is loaded once and shared; FromTables builds an instance over in-memory tables for tests. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/NormalizationData.cs", "src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/DataTable.cs", "src/DemaConsulting.Speech.Text.En/NormalizationSubsystem/NormalizationRecords.cs", "src/DemaConsulting.Speech.Text.En/Resources/normalization/abbreviations.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/acronyms.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/calendar.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/clitics.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/code-words.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/cues.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/currencies.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/denominators.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/elements.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/emoticons.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/idioms.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/latin-abbreviations.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/letter-compounds.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/mixed-case-names.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/name-tokens.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/places.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/roman-contexts.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/separators.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/symbols.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/units.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/word-parts.tsv", "src/DemaConsulting.Speech.Text.En/Resources/normalization/zones.tsv");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NormalizationDataTests.cs");
            designFiles = ("docs/design/speech-text-en/normalization-subsystem/normalization-data.md");
            verificationFiles = ("docs/verification/speech-text-en/normalization-subsystem/normalization-data.md");
            requirementFiles = ("docs/reqstream/speech-text-en/normalization-subsystem/normalization-data.yaml");
        }

        // Checks the letters and ext-letters rows against the shared spelled-letter grammar.
        dependency NormalizationData to NormalizationAlignment;
    }
}
