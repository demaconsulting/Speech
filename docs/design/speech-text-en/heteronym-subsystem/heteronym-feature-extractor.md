### HeteronymFeatureExtractor

**Purpose**: Turn one tagged sentence and a target word into the 32-bit feature keys that the heteronym model weighs,
deterministically, culture-independently and without allocating. The unit is the single definition of the feature set:
the runtime and the trainer must extract exactly the same features, so both call this code (see *Feature parity* in
*HeteronymSubsystem Design*). It comprises `HeteronymContext` (the description of one token), `FeatureHashing` (the hash
functions and the derivation of a key) and `HeteronymFeatureExtractor` (the templates and the concept features).

**Data Model**:

*Feature-set version.* `FeatureSetVersion` is 2. Every model file records it and the classifier reports a model of any
other value as incompatible, so a change of a template, a template number, a word list, a code or a hash must raise the
version, which makes every older model impossible to use instead of silently wrong.

*The token description* (`ContextToken`, an internal read-only record struct): `Start` and `Length` (the token's span in
the analyzed text), `Upos` (the part-of-speech code), `ConfidenceBucket`, `Class`, `Shape`, `IsWord`, `LowerHash` and
`LowerLength` (the hash and the length of the normalized lower-case form), `Suffix1Hash`, `Suffix2Hash` and
`Suffix3Hash` (the hashes of the last one, two and three code units of the normalized form; 0 when the form is
shorter), and `SurfaceHash` (the hash of the exact text, only for punctuation; otherwise 0). All of it is computed once
by `HeteronymContext.Create(text, start, length, tag, confidence)`, so extraction never touches the text again and the
trainer and the analyzer cannot describe a token differently. Every test of a character is made per Unicode scalar with
culture-free `Rune` tests (a lone surrogate counts as U+FFFD, which is not a letter); the current culture is never
consulted.

- **Part of speech code**: the 17 Universal Dependencies tag names in alphabetical order are 1 (`ADJ`) to 17 (`X`); a
  null, differently cased or unknown name is 0
- **Confidence bucket**: 3 for a tag confidence of at least 0.99, 2 for at least 0.9, 1 for at least 0.7, otherwise 0
  (also for a NaN)
- **Normalized lower-case form**: the token's UTF-16 code units with ASCII capitals folded to lower case and the two
  typographic single quotes (U+2018 and U+2019) written as the plain apostrophe; every token that has a digit and no
  letter (`1999`, `$5`, an Arabic-Indic digit) has the single form `<num>`. No other character changes, so the Turkish
  dotted capital I is not an `i` and the Kelvin sign is not a `k`
- **Class**: 0 an ordinary word, 1 punctuation (no letter and no digit), 2 a number, 3 determiner, 4 pronoun, 5 modal,
  6 auxiliary, 7 `to`, 8 negation, 9 preposition, 10 conjunction, and 255 for a position outside the sentence. The
  function-word classes come from closed word lists compared with a `switch` over the span (no dictionary and no
  allocation); a normalized form longer than 12 code units is never a function word. The lists are part of the
  feature-set definition
- **Shape**: 0 outside the sentence, 1 no letter or digit, 2 only digits, 3 no capital, 4 one capital letter alone, 5
  only capitals (two or more), 6 an initial capital only, 7 mixed

*The features.* A feature is identified by a template number and two arguments, and its key is
`FeatureHashing.Feature(template, first, second)`. The extractor writes one list of keys: first the **features of the
sentence** (templates 0 to 31, in the order of the table), then one **concept feature** for each concept that holds
(template 40). Which reading a feature speaks for is not part of the key: the model keeps, for each headword group, a
weight per reading and key, so the same key means the same evidence for every reading of the word, and the weight row
of the key holds each reading's weight (see *HeteronymModel Design*). Positions are relative to the target (offsets). A
word at an offset outside the sentence is the marker `<S>` before it or `</S>` after it, a class there is 255, a shape
0 and a tag code 0. A key may appear twice in the list (two equal words in the bag of content words); the classifier
then counts its weight twice, once per occurrence. The table is normative; its *Family* column is the result of
`KindOf` (`Bias`, `Lexical` for evidence from particular words, `Structure` for the shape of the context, `Pos` for the
tagger's tags and `Concept`):

| No. | Name | Family | Arguments | Emitted |
| ---: | --- | --- | --- | --- |
| 0 | Bias | Bias | none | always |
| 1 | Target | Lexical | target form hash | always |
| 2 | TargetSuffix | Structure | k, suffix hash | k = 1 to 3, when the form has k units |
| 3 | TargetShape | Structure | target shape | always |
| 4 | Word | Lexical | offset, form hash | offsets -3 to +3 except 0 |
| 5 | PrevBigram | Lexical | words at -2 and -1 | always |
| 6 | NextBigram | Lexical | words at +1 and +2 | always |
| 7 | Surround | Lexical | words at -1 and +1 | always |
| 8 | NeighborShape | Structure | offset, shape | offsets -2, -1, +1, +2 |
| 9 | NeighborSuffix2 | Lexical | offset, suffix2 | neighbor is a word, form over 2 units |
| 10 | NeighborSuffix3 | Lexical | offset, suffix3 | neighbor is a word, form over 3 units |
| 11 | Class | Structure | offset, class | offsets -3 to +3 except 0 |
| 12 | ClassPairLR | Structure | classes at -1 and +1 | always |
| 13 | ClassPairLL | Structure | classes at -2 and -1 | always |
| 14 | ClassPairRR | Structure | classes at +1 and +2 | always |
| 15 | FuncWord | Structure | offset, form hash | offsets -2, -1, +1, +2, class 3 or more |
| 16 | DetDist | Structure | distance, 0 | always; 1 to 3, or 0 for none |
| 17 | ModalDist | Structure | distance, 0 | as template 16, for modals |
| 18 | ToDist | Structure | distance, 0 | as template 16, for `to` |
| 19 | AuxDist | Structure | distance, 0 | as template 16, for auxiliaries |
| 20 | NegDist | Structure | distance, 0 | as template 16, for negations |
| 21 | Initial | Structure | 1 when no word precedes | always |
| 22 | PosIdx | Structure | words before, at most 3 | always |
| 23 | PunctPrev | Structure | punctuation feature | always |
| 24 | PunctNext | Structure | punctuation feature | always |
| 25 | LastWord | Structure | 1 when no word follows | always |
| 26 | Bag | Lexical | form hash | each content word within 8 tokens |
| 27 | TargetUpos | Pos | tag code, bucket | always |
| 28 | TargetUposOnly | Pos | tag code | always |
| 29 | NeighborUpos | Pos | offset, tag code | offsets -2, -1, +1, +2 |
| 30 | UposBigram | Pos | tag pair, with a pair number | five pairs: -1/0, 0/+1, -1/+1, -2/-1, +1/+2 |
| 31 | PrevWordTarget | Lexical | word at -1, target form hash | always |
| 40 | Concept | Concept | (see below) | each concept that holds, in concept order |

**Template notes:**

- **Distance** (templates 16 to 20): the distance to the nearest token of the class among the three tokens to the left
  of the target, 1 to 3, or 0 when there is none or the sentence edge is met first
- **Punctuation feature** (templates 23 and 24): 1 at the sentence edge, 2 plus the hash of the mark for punctuation,
  otherwise 0
- **Content word** (template 26): a token that is a word, has class 0 and a form of more than two code units, at an
  offset from -8 to +8 except 0
- **Position** (templates 21, 22 and 25): a word is a token that has a letter or a digit
- **Pair number** (template 30): the first argument of the five pairs is the tag code of the first position OR-ed with
  0x100, 0x200, 0x300, 0x400 and 0x500 in the order of the table; the second argument is the tag code of the second
  position
- **Offsets** inside a hash argument are the offset plus 8, so the argument is never negative
- **Concept** (template 40): for each concept that `ConceptCatalog.Evaluate` reports as holding for the target, in
  concept order (bit 0 to bit 127 of the active set), the key `ConceptCatalog.FeatureKey(index)`, which is
  `Feature(40, Fnv1a(name), 0)` for the concept's name, so reordering the catalog's table changes no key. The identity
  reported to an observer is template 40, the concept index and 0

*Bounds.* A target yields at most 78 features of the sentence and at most 128 concept features (the catalog's cap), so
`MaxFeatures` (96 for the sentence plus 128, 224) is always enough, and the count of the features of the sentence is
reported apart (`legacyCount`) so a caller can tell the two parts apart.

*Context scope.* The context is the target's own sentence, because training rows are single sentences. No homograph
hash is mixed into a feature: the model's groups are per headword, so the key of a feature is looked up in the
dictionary of the word it belongs to.

*Hashing* (`FeatureHashing`, static): no function calls `string.GetHashCode`, a culture-aware comparison or a
case-mapping API.

- **Fnv1a(text)**: the 32-bit FNV-1a hash over the UTF-16 code units (each code unit's 16 bits are XOR-ed in whole),
  from the offset basis 2166136261 and the prime 16777619. **Fnv1aFolded** folds ASCII capitals first. **FoldAscii**
  maps `A` to `Z` to `a` to `z` and nothing else. **Update** feeds one code unit to a running hash
- **Mix(hash, value)**: the Murmur3 combine (the key mix, one round and the finalizer), a good spread of every input bit
- **Feature(template, first, second)**: `Mix(Mix(Mix(0x5EED, template), first), second)`, the key of a feature. It is
  the **single definition** of the key: the extractor, the concept catalog, the classifier, the trainer and the
  explanations all call it, so a model trained offline looks up exactly the keys the analyzer extracts. Nothing is
  reduced to a table size: a key is the full 32 bits, and two different features of one word that share a key (about
  one pair in 2^32) are found by the trainer's audit, which refuses to train when it happens

**Key Methods**:

- **HeteronymContext.Create(text, start, length, tag, confidence)**: validates the span without computing
  `start + length`, so extreme values cannot overflow (`start` must not exceed the text length and `length` must be
  positive and not exceed what remains after `start`; otherwise `ArgumentOutOfRangeException`), then computes every
  field of the token description. A null text throws `ArgumentNullException`. The suffix hashes are computed over the
  normalized characters, so a typographic apostrophe in a suffix is the plain one, and a number token has the suffixes
  of `<num>`. `PartOfSpeechAdapter.DescribeSentence` calls `Create` once per token (see *PartOfSpeechAdapter Design*)
- **HeteronymFeatureExtractor.Extract(sentence, target, catalog, features, out legacyCount, out count)**: writes the
  keys of the target token into the caller-supplied buffer in the fixed order (the sentence features in the order of
  the table, then the concepts) and reports how many of them are features of the sentence and how many it wrote in
  all. A target outside the sentence throws `ArgumentOutOfRangeException`, a null catalog `ArgumentNullException`. A
  buffer that is too small throws `InvalidOperationException`, a defect of the caller that is reported and never
  overruns the buffer. Allocation-free and thread-safe
- **Extract(sentence, target, catalog, features, observer, out legacyCount, out count)**: the same, and it calls an
  `IFeatureObserver` once per feature, in the order the keys are written, with the key, the template and the two
  arguments. The overload without an observer uses a struct observer that does nothing, and the call is specialized so
  the observation costs nothing. The classifier's explanation uses the observer to name the features that carried a
  score, and the trainer's key audit uses it to find two features of one word that share a key
- **KindOf(template)**: the `FeatureKind` (`Bias`, `Lexical`, `Structure`, `Pos`, `Concept`) of a template, the table
  above. The trainer regularizes each kind on its own and an explanation groups its terms by it, so the table is part
  of the feature-set definition

**Golden vectors and the parity policy.** The file `TestData/heteronym-feature-vectors.tsv` of the test project locks
the extraction. Its header is `id`, `tokens`, `target` and `features` (tab-separated, LF); a `tokens` cell is the
sentence as space-separated `text:TAG:confidence` items, the `target` is the index of the target token and `features`
is every key of the extraction (the sentence features, then the concepts) in lower-case hexadecimal, comma-separated,
in the order written. The 15 rows cover each documented feature case (the sentence edges, a clitic split, curly
apostrophes, numbers, capitals, all capitals, a non-ASCII neighbor, a supplementary-plane letter, punctuation
neighbors, untagged tokens, a long sentence and the closed classes), and the test reproduces every row under the
`tr-TR` and `ar-SA` cultures. A change of any hash, template or concept is a change of the feature set and needs a
new feature-set version (or a new concepts version) and new golden vectors, a deliberate, reviewed act; an opt-in
test tool, enabled by the environment variable `SPEECH_REGENERATE_GOLDEN`, rewrites the keys of the file and keeps
its cases, so the diff shows exactly what a change did. The golden vectors and the tokenization-parity test are the
parity policy between the analyzer and the trainer; the trainer's evaluation adds the parity counts of the analyzer
against the trainer's direct classification of the same rows (see *TrainingSubsystem Design*).

**Error Handling**: `Create` throws `ArgumentNullException` for a null text and `ArgumentOutOfRangeException` for an
empty or out-of-range span; `Extract` throws `ArgumentNullException` for a null catalog,
`ArgumentOutOfRangeException` for a target outside the sentence and `InvalidOperationException` for a buffer that is
too small. No other input can fail: any text, any tag name, any confidence (including a NaN) and any sentence length
are described and extracted. No exception carries text.

**Dependencies**: the framework (`Rune`, spans) and `ConceptCatalog` (which decides the concept features; the catalog
reads the token description and the hash functions of this unit, so the two units are documented and reviewed
together). The inventory, the model and the classifier depend on this unit (the hash functions and the feature-set
version), not the other way round.

**Callers**: `HeteronymClassifier` (extraction), `ReadingInventory` (the folded hash of a form), `ConceptCatalog` (the
token description and the hash functions), `HeteronymModel` and `HeteronymModelWriter` (the FNV constants and the
feature-set version), `FeatureDescriber` (the template numbers and the kinds), `EnglishTextAnalyzer` (describing the
tokens of a sentence, through `PartOfSpeechAdapter.DescribeSentence`, with `Create`), the trainer (its row preparation
calls `Extract` and its key audit uses the observer) and the tests.
