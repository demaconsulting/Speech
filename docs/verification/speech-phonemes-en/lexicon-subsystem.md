## LexiconSubsystem Verification

### Verification Approach

The SpeechPhonemesEn LexiconSubsystem is verified by deterministic tests in
`test/DemaConsulting.Speech.Phonemes.En.Tests/LexiconSubsystemTests.cs`, `LexiconSubsystemTests.Morphology.cs`,
`LexiconSubsystemTests.Readings.cs` and `LexiconSubsystemTests.Images.cs` (one partial test class), with the real
embedded lexicon, the real reading tables and the real reading inventory of SpeechTextEn; nothing is mocked. The
subsystem-level tests (`LexiconSubsystem_*`) check what only the combination can show: that the lexicon returns every
entry it enumerates, that the reading table and the rules resolve every pair of the inventory, and that the morphology
rules agree with the lexicon's own inflected entries. The units are verified by their own `CmuLexicon_*`,
`Pronunciation_*`, `Morphology_*` and `ReadingPronunciations_*` tests in the same files (see the unit verification
documents).

The pinned content of the dictionary (that the embedded image is the pinned CMUdict filtered as documented) is verified
by the tools command `build-lexicon --check`, which needs the pinned download, and not by a test of the package; the
tests prove that the image is internally consistent and that what is derived from it behaves as designed.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK, on every target framework of the library
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Phonemes.En.Tests`
- **Files**: the committed form table of the reading inventory (`forms.tsv`) and the gap list (`reading-gaps.tsv`),
  copied next to the test assembly; the morphology audit of the tools project is compiled into the test assembly
- **Isolation**: no network, no model; the shared lexicon and tables are immutable

### Acceptance Criteria

The subsystem tests pass when: every entry the lexicon enumerates (more than 120,000 words, strictly sorted and unique)
is found again by lookup with identical variants; the reading table has a row for exactly the 398 reading ids of the
inventory and each `cmu#N` row equals that variant of the lexicon; all 863 spelling and reading pairs resolve to a
non-empty pronunciation, the embedded form table equals the committed one and the committed gap list is empty; and for
the plural, past, `-ing` and possessive endings, with more than 1,000 comparable dictionary entries each, the class
agreement of the derived ending with the dictionary's is at least 98 percent.

### Test Scenarios

#### Every dictionary entry is found again

**Test**: `LexiconSubsystem_Entries_EveryEntryIsFoundByLookup`

The lexicon enumerates its words in ordinal order; for each, `Lookup` returns exactly the enumerated variants; the count
equals `WordCount`.

#### Reading table covers the inventory

**Tests**: `LexiconSubsystem_Readings_Table_CoversTheInventoryAndMatchesTheLexicon`,
`LexiconSubsystem_Readings_Resolve_EveryInventoryPair_ResolvesWithNoSilentGap`

The set of reading ids of the table equals the set of the inventory (398); every row whose source is `cmu#N` is the Nth
variant of its lemma in the lexicon; the 863 pairs of the form table resolve through the table, the rules and the
overrides, none is unlisted or stale in the gap list, and the gap list is empty. The compounds of `read` (`reread`,
`misread` and `proofread`, under both readings) resolve through their form overrides to the stress of the compound on
the head, a pair of the compound under a reading of another lemma is a gap, and the headword and its inflections resolve
as before (`ReadingPronunciations_TryResolve_CompoundsOfRead_ResolveFromTheFormOverrides`).

#### Morphology agrees with the dictionary

**Tests**: `LexiconSubsystem_Morphology_Audit_RegularEndings_AgreeWithLexiconAtLeast98Percent`,
`LexiconSubsystem_Morphology_Audit_DerivationalEndings_AgreeWithLexiconAboveTheirFloors`

The audit derives every dictionary entry that is a known stem plus a regular ending from the stem and compares the
result with the entry; the gate is a class agreement of at least 98 percent for each of the four endings. For the
derivational endings the gate is a floor of exact agreement and of the number of comparable entries for each ending
(`-ness` 83.2 percent of 351, `-less` 86.8 of 159, `-ment` 95.8 of 189, `-able` 98.3 of 236, `-ence` 100 of 96 and
`-ance` 100 of 46 are the measured values; the floors are 80, 85, 93, 97, 99 and 99 percent), and the endings that were
measured and rejected (`-ful`, `-ible`) give no derivation.
