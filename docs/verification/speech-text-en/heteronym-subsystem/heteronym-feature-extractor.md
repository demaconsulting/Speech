### HeteronymFeatureExtractor Verification

#### Verification Approach

`HeteronymFeatureExtractor`, `HeteronymContext` and `FeatureHashing` are verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/HeteronymFeatureExtractorTests.cs`. The central evidence is
the golden vector file `TestData/heteronym-feature-vectors.tsv`: each row holds a sentence as `text:TAG:confidence`
items, the index of the target and the exact keys (the features of the sentence, then the concepts that hold) in
lower-case hexadecimal, so any change of a template, a code, a word list, a concept, the concept tables or a hash
changes a row and fails the test, which is the point: a trained model is valid only while the features are unchanged,
and a change needs a new feature-set version (or concepts version) and new vectors, reviewed on purpose. The hash
functions are checked against published and independently computed reference values. The token description is checked
with hand-written texts that probe every decision (culture, scalar, range). The concept features are extracted with the
embedded catalog and compared with what the catalog itself reports. The tokenization-parity test uses the real
tokenizer of the part-of-speech package (a test-only dependency) on equivalent spellings. The observer is a small
recording class of the test. No fake of the unit is needed.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK, on every target framework of the library
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Files**: the golden vector file, copied next to the test assembly under `TestData`
- **Isolation**: the culture tests set the current culture and restore it in a `finally` block; no test needs network
  access. The golden file is regenerated only by an opt-in test that does nothing unless the environment variable
  `SPEECH_REGENERATE_GOLDEN` names the file to write

#### Acceptance Criteria

- **Deterministic features**: the golden vectors are reproduced exactly under `tr-TR` and `ar-SA`, and the file covers
  the documented edge cases; the FNV-1a values equal the published known answers, the folded hash folds ASCII only and
  the combiner and the feature hash equal reference values; extraction does not depend on where the sentence sits in
  the text; a target at a sentence edge sees the start and end markers
- **Concept features**: the feature-set version is 2; the concepts that hold follow the features of the sentence, in
  concept order and under the catalog's keys; the count of the features of the sentence is reported apart; a maximal
  context stays inside the advertised buffer size
- **Feature identity**: an observer is told every feature in order with the identity its key was built from, the keys
  are the same with and without an observer, every template belongs to the documented family, and extraction allocates
  nothing
- **Token description**: the description is culture-independent (the Turkish dotted I is not folded, curly
  apostrophes normalize, digit-only tokens share one form), shape, class, tag and confidence codes follow their
  documented tables per Unicode scalar, and equivalent spellings that the tokenizer splits differently give the same
  token texts and the same features for the target
- **Range safety**: a buffer that is too small, a null catalog, a target outside the sentence and an invalid token
  range are rejected with the documented exception without overflow, and a range that ends exactly at the end of the
  text is accepted

#### Test Scenarios

##### Deterministic features

**Tests**: `HeteronymFeatureExtractor_Extract_GoldenVectors_MatchFileUnderEveryCulture` (a theory over `tr-TR` and
`ar-SA`), `HeteronymFeatureExtractor_Extract_GoldenVectors_CoverTheDocumentedCases`,
`FeatureHashing_MixAndFeature_ReferenceValues`,
`HeteronymFeatureExtractor_Extract_SentenceOffsetsInText_DoNotChangeFeatures`,
`HeteronymFeatureExtractor_Extract_SentenceEdges_UseMarkerWords`

Every row of the file is rebuilt into context tokens, extracted with the embedded concept catalog, and compared with the
file's keys, under each culture. The coverage test requires the rows `basic-verb`, `basic-noun`, `sentence-initial`,
`sentence-final-untagged`, `clitic-split`, `curly-apostrophe`, `numbers`, `capitalized`, `all-caps`,
`non-ascii-neighbor`, `supplementary-letter`, `punctuation-neighbors`, `untagged`, `long-bag` and `closed-classes`, in
that order, so the vectors keep covering the edges when rows are edited. The FNV-1a hash of the empty text, `a`,
`foobar` and `<S>` equals the published values; the folded hash of `FooBAR` equals the plain hash of `foobar`, the
dotted capital I does not fold to `i`, an accented capital is unchanged and the Kelvin sign is not folded. The
combiner and three feature hashes (`Feature(0, 0, 0)`, `Feature(1, 5, 9)` and the word feature at offset -1 with the
start marker) equal values computed by an independent reference implementation. The same tokens placed at offset 0 and
at offset 5,000 of a text give equal keys, so the context is the sentence only. For a target at the first token the
word feature at offset -1 (template 4, argument 7) is the hash of the start marker `<S>`, and the word feature at
offset +1 beyond the end of a two-token sentence is the end marker `</S>`.

##### Concept features and bounds

**Test**: `HeteronymFeatureExtractor_Extract_MaximalContext_StaysWithinBufferAndAppendsConcepts`

A sentence of 21 long content words around the target gives 70 to 96 features of the sentence (the documented maximum is
78), a total inside the advertised buffer size, and the feature-set version 2. The keys after the features of the
sentence equal, in order, the catalog keys of the concepts that the catalog reports as holding for the target (and there
is at least one).

##### Feature identity

**Tests**: `HeteronymFeatureExtractor_Extract_Observer_SeesEveryFeatureIdentity`,
`HeteronymFeatureExtractor_KindOf_Template_IsTheDocumentedFamily`, `HeteronymFeatureExtractor_Extract_IsAllocationFree`

An extraction with a recording observer gives the same keys and counts as one without, and the observer saw one
identity per key, in the order written. For every feature of the sentence the key equals the feature hash of the
observed template and arguments, the first is the bias (template 0), and every concept is observed as template 40 with
the concept index, whose catalog key equals the key. The kind theory (15 rows) maps the bias, the lexical templates
(for example 1, 4, 7, 9, 26 and 31), the structure templates (2, 3, 8, 11 and 15), the tagger templates (27 and 30) and
template 40 to their families. One hundred extractions after a warm-up allocate no byte.

##### Token description

**Tests**: `HeteronymContext_Create_TurkishDottedI_IsNotFoldedToAscii`,
`HeteronymContext_Create_CurlyApostrophes_NormalizeToPlain`,
`HeteronymContext_Create_DigitOnlyTokens_ShareTheNumberForm`,
`HeteronymContext_Create_Shape_IsDecidedPerScalar`, `HeteronymContext_Create_Class_UsesTheClosedWordLists`,
`HeteronymContext_Create_TagNames_MapToAlphabeticalCodes`,
`HeteronymContext_Create_Confidence_FallsInDocumentedBucket`,
`HeteronymContext_Create_TokenizationParity_EquivalentSpellingsGiveTheSameFeatures`

Under `tr-TR` the capital `I` and `i` have equal lower-case hashes and the dotted capital I does not. Tokens `n't`,
`n’t` and `n‘t` give equal descriptions and the negation class. The tokens `1999`, `42`, `$5` and an Arabic-Indic digit
share the hash of `<num>`, length 5 and class number, while `3rd` does not. The shape theory covers a lower-case word,
an initial capital, digits, a supplementary-plane capital pair (shape 5) and a lone surrogate (not a word). The class
theory covers a determiner, a pronoun, a modal (also `'ll`), an auxiliary, `to`, a negation, a preposition, a
conjunction, a word longer than twelve units that is not a function word and a number, case-insensitively. The 17 tag
names map to codes 1 to 17 and `null` and an unknown name to 0. Confidences 0.99, 0.9, 0.7, 0.69 and NaN fall in the
documented buckets 3, 2, 1, 0 and 0. For `I can't read it.` and `I ca n't read it.`, quoted and spaced quotes, and
`The U.S. record stands.` with and without a space before the period, the real tokenizer gives the same token texts
and the described tokens of the target give the same keys. The comparison over the whole training corpus is made by
the trainer's evaluation (see the TrainingSubsystem verification).

##### Range safety

**Tests**: `HeteronymFeatureExtractor_Extract_BufferTooSmallOrNullCatalog_Throws`,
`HeteronymFeatureExtractor_Extract_TargetOutsideSentence_ThrowsArgumentOutOfRangeException`,
`HeteronymContext_Create_InvalidRange_ThrowsArgumentOutOfRangeException`,
`HeteronymContext_Create_NullTextAndExactEnd_AreHandled`

A buffer of 4 keys throws `InvalidOperationException`, and so does a buffer that holds the features of the sentence
but one key fewer than the concepts need; a null catalog throws `ArgumentNullException`. A target of -1, 2 or
`int.MaxValue` for a two-token sentence throws `ArgumentOutOfRangeException`. Negative, empty, past-the-end and
overflow-prone token ranges (`start = int.MaxValue`, `length = int.MaxValue`) throw `ArgumentOutOfRangeException`
without arithmetic that could overflow; a null text throws `ArgumentNullException`; a range that ends exactly at the end
of the text is accepted and keeps its start and length.
