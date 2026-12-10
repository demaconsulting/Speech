### ConceptCatalog Verification

#### Verification Approach

`ConceptCatalog` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/ConceptCatalogTests.cs`, with no network access and no fake
of the unit itself: the catalog parses the real embedded tables, and the rule language is also exercised on small
catalogs that a test builds from text, which is how every defect class of the strict parser is reached without damaging
the shipped tables. Four kinds of evidence are combined.

- *The language, atom by atom.* A theory builds a catalog whose second concept is the rule under test and decides it on
  a hand-annotated sentence (`text/TAG` tokens, the target in brackets, `?c0` to `?c3` for the tag confidence bucket;
  the notation is read by `Fakes/AnnotatedSentence.cs`), so each atom, each edge (the start and end of the sentence, a
  window at its limit, a position beyond the sentence, a typographic apostrophe, upper case) and each combinator has a
  stated expected result.
- *Named examples.* `TestData/concept-examples.tsv` holds, for every one of the 80 concepts, at least one positive and
  one negative sentence (`concept`, `expect` as `positive` or `negative`, and the annotated sentence). A completeness
  test fails for a concept without both kinds and for an example that names no concept; a second test decides every
  example.
- *An independent oracle.* `Fakes/ReferenceConceptInterpreter.cs` is a naive interpreter of the rule text that shares no
  code with the compiled evaluator (it re-reads the text for every question and tests tokens one by one with hash sets).
  The compiled evaluator must agree with it for all 80 concepts on every example sentence and on 5,000 random sentences
  from a fixed seed, built from the words of the lists, function words, clitics, punctuation, numbers, capitalized and
  upper-case forms and random endings, with random tags (including none) and confidence buckets; the test also requires
  that every concept both holds and fails somewhere in the random sentences, so no rule is checked only on one outcome.
- *Golden activations through the real tagger.* `TestData/concept-activations.tsv` lists 200 fixed sentences (a
  heteronym in brackets) and the names of the concepts that hold for it. The test tokenizes and tags each sentence with
  the real tagger of the package (through `PartOfSpeechAdapter`) and compares. The file is generated, reviewed and
  committed: a change of the tagger package or of a table changes some lines, which is a visible, deliberate update of
  the file.

**Test-only dependency on the AnalysisSubsystem.** The golden test and the subsystem test reach the real tagger through
`PartOfSpeechAdapter`, a type of the AnalysisSubsystem, exactly as the feature extractor tests do (see
*HeteronymSubsystem Verification*); `ConceptCatalog` itself has no such dependency.

**Opt-in benchmark.** Runtime cost is a design property and is deliberately not asserted by a requirement-linked test.
`ConceptCatalogBenchmark.cs` (skipped unless the environment variable `SPEECH_BENCHMARK` is `1`) tags 4,000 evenly
spaced rows of `data/text-en/train.tsv`, warms the loops until the tiered JIT has promoted them, then reports the median
of seven interleaved passes of the existing feature extraction and of the concept evaluation per target and the bytes
the evaluation allocated (which it asserts to be 0). It writes the line to the diagnostic output and to
`concept-catalog-benchmark.txt` next to the test assembly. Run it with
`SPEECH_BENCHMARK=1 dotnet test test/DemaConsulting.Speech.Text.En.Tests -c Release -f net10.0 --filter-class "*ConceptCatalogBenchmark"`.
The recorded figures are in *ConceptCatalog Design*.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK, on every target framework of the library
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Files**: `TestData/concept-examples.tsv` and `TestData/concept-activations.tsv`, copied next to the test assembly;
  the embedded tables are read from the library assembly; the benchmark alone also reads `data/text-en/train.tsv` from
  the repository
- **Isolation**: the culture tests set the current culture and restore it in a `finally` block; the concurrency test
  uses its own parallel loop; no test needs network access and no test changes shared state

#### Acceptance Criteria

- **Strict tables**: every defect in the rejection theory (a wrong header, a missing final line feed, a carriage return,
  a byte order mark, text not in normalization form C, a blank line, padding blanks, an empty cell, a control character,
  a wrong column count, a duplicate concept or list, a bad scope, an unknown atom, tag, class, shape or list, an empty
  or repeated value, an offset beyond 8, an offset that is not a number, a reversed window, a rule on the target itself,
  a bad confidence atom, a suffix over three letters, punctuation holding a letter, an empty alternative or conjunct, an
  unnormalized or digit-only or punctuation-only word, a duplicate word, an unused list, two words with one hash, and
  the limits of 128 concepts, 64 word sets, 64 punctuation marks and 256 windows) throws `InvalidDataException` with the
  expected fragment; the message of a defect on line 3 starts with `concepts.tsv line 3 ('second'): `; a null table
  throws `ArgumentNullException`; exactly 128 concepts parse and the first and the last bits of the active set are
  usable; the embedded catalog has the 80 concepts in the five documented families with only the topics word-scoped
- **Detectors**: every row of the atom theory has its stated result; a target before the start, at the end or beyond the
  sentence (also in an empty sentence) throws `ArgumentOutOfRangeException`; the compiled evaluator and the reference
  interpreter agree for every concept on every example and on all 5,000 random sentences
- **Named examples**: every concept has a positive and a negative example, no example names an unknown concept, every
  example is decided as written, and the 200 golden lines equal the concepts the real tagger produces
- **Deterministic**: the tables parse to the same fingerprint and every example activates the same concepts under
  `tr-TR`, `ar-SA` and `de-DE`; 4,000 concurrent evaluations equal the sequential results
- **Version and hash**: the version is 1; the fingerprint equals the SHA-256 of the raw bytes of the two embedded tables
  and its hex form agrees; a change of either table changes it and the same tables give the same value; the embedded
  catalog is one shared instance
- **Feature keys**: the key of every concept is the feature hash of the concept's name under the concept template (40),
  the 80 keys are different, and the same concepts in another table order keep their keys

#### Test Scenarios

##### Strict tables

**Tests**: `ConceptCatalog_Parse_DefectiveTable_ThrowsInvalidDataException` (a theory with one row per defect above),
`ConceptCatalog_Parse_DefectMessage_NamesTableLineAndConcept`,
`ConceptCatalog_Parse_NullTable_ThrowsArgumentNullException`,
`ConceptCatalog_Parse_ExactlyTheCap_IsAcceptedAndEveryBitIsUsable`, `ConceptCatalog_Embedded_HoldsTheShippedConceptSet`

Each theory row starts from a valid pair of one-list, one-concept tables, applies one defect and expects a fragment of
the documented message; the limit rows generate their tables (129 concepts, 65 lists, 65 punctuation marks, one rule of
257 windows) and the hash rows use two words that the test finds by counting through five-letter words until a 32-bit
FNV-1a hash repeats. The cap
test builds 128 concepts (127 that hold for the first word of a two-word sentence and one for the last) and checks that
bits 0 to 126 are set at the first word and only bit 127 at the last.

##### Detectors

**Tests**: `ConceptCatalog_Evaluate_Atom_HasTheDocumentedMeaning` (a theory),
`ConceptCatalog_Evaluate_TargetOutsideSentence_ThrowsArgumentOutOfRangeException`,
`ConceptCatalog_Evaluate_ExampleSentences_MatchTheReferenceInterpreter`,
`ConceptCatalog_Evaluate_RandomSentences_MatchTheReferenceInterpreter`

The theory covers the target tag, negation, both confidence comparisons, every shape, suffixes of one to three letters
(and a token shorter than the suffix), `first` and `last` with and without leading punctuation, single offsets and
windows, `OUT` and `out` at both sentence edges (and an untagged token as `OUT`), the word atom with a list, literal
words, upper case, a typographic apostrophe, a number token, a window at its limit of eight and one just beyond it, the
target itself excluded from its window, punctuation atoms, and conjunction, alternatives and their combination with
negation.

##### Named examples

**Tests**: `ConceptCatalog_Examples_EveryConceptHasAPositiveAndANegativeExample`,
`ConceptCatalog_Examples_AreDecidedAsWritten`, `ConceptCatalog_Evaluate_GoldenActivations_MatchTheRealTaggerAndTheFile`

The examples include the distinctions a reader would expect to be checked: a modal before an adverb, `three` against `3`
(a word and a number), a quotation mark against the clause marks, a window that reaches exactly eight words and one that
reaches nine, a target that is itself a topic word (not counted), and a sure against an unsure verb. The golden test
also requires exactly 200 lines. Known limitation: the confidence of the tagger decides the concepts `tagger: unsure`
and the two `(sure)` concepts, so a platform on which the tagger's floating-point results differ in the last digits
could move a sentence across a bucket boundary; the same limitation already applies to the other tests that run the real
tagger, and a difference would be reported as a failing golden line, never absorbed.

##### Deterministic

**Tests**: `ConceptCatalog_Evaluate_UnderEveryCulture_GivesTheSameActiveSets` (a theory over `tr-TR`, `ar-SA` and
`de-DE`), `ConceptCatalog_Evaluate_ConcurrentCalls_GiveTheSameAnswers`

Under each culture the embedded tables are parsed again and the fingerprint and the active set of every example are
compared with those of the invariant culture; the concurrency test evaluates the examples 4,000 times in a parallel loop
and counts differences from the sequential results.

##### Version and hash

**Tests**: `ConceptCatalog_Version_IsOne`, `ConceptCatalog_Sha256_IsTheHashOfTheEmbeddedTableBytes`,
`ConceptCatalog_Sha256_ChangesWithEitherTable`, `ConceptCatalog_Embedded_IsLoadedOnce`

The fingerprint is compared with the SHA-256 computed in the test over the raw bytes of the two embedded resources;
small tables that differ in one description or in one word give three different fingerprints, and parsing the same text
twice gives one.

##### Feature keys

**Tests**: `ConceptCatalog_FeatureKey_IsTheFeatureHashOfTheNameAndUnique`,
`ConceptCatalog_FeatureKey_TableOrder_DoesNotChangeTheKeys`

The key of each of the 80 shipped concepts is compared with `FeatureHashing.Feature(40, Fnv1a(name), 0)` computed in
the test, and the keys are counted as distinct. Two concepts parsed in both orders keep their keys (the key at index 0
of one catalog is the key at index 1 of the other) while the fingerprints of the two catalogs differ.
