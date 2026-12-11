### ConceptCatalog

**Purpose**: Describe the context of a heteronym target word in plain, named statements ("a determiner comes right
before", "the tagger is sure the target is a noun", "water words nearby") that are defined as data and decided
deterministically. The catalog is the third layer of the heteronym model design: the sentence is tokenized and tagged
(the first two layers, unchanged), the catalog turns the tagged context into a set of named concepts, and a model can
then weigh named, reviewable concepts instead of only hashed positions. A named concept can be read, argued about,
changed in a table and explained to a person, which a hashed feature cannot. The feature extractor turns each concept
that holds into one feature of the model, and a model records the version and the fingerprint of the catalog it was
trained with, so a model and a catalog that do not belong together are recognized.

**Data Model**:

*The two tables.* Both are embedded in the assembly (`Resources/concepts.tsv` and `Resources/lists.tsv`, manifest names
`DemaConsulting.Speech.Text.En.Resources.concepts.tsv` and `.lists.tsv`), written by DEMA Consulting. A table is plain
UTF-8 text with LF line ends, a header line, no byte order mark, no carriage return, no control character, no blank
line, no comment, no padding blank around a cell, and Unicode normalization form C.

- `concepts.tsv`, header `name`, `family`, `description`, `rule`, `scope` (tab separated): the unique concept name (its
  stable identity; reordering the table changes only the bit a concept has in the active set), its family (`tagger`,
  `left context`, `right context`, `shape` or `topic`), a plain-English description, the rule, and the scope: `shared`
  (grammar knowledge that may be shared across words with the same reading role) or `word` (a topic, meaningful for one
  word only). There are at most 128 concepts, because the active set is one 128-bit value.
- `lists.tsv`, header `list`, `words` (tab separated): the list name (lower-case letters, digits and hyphens, starting
  with a letter) and its words separated by single blanks. A word is in the normalized form of a token: lower case
  (ASCII folding), the plain apostrophe (`'s`, not the typographic one), at least one letter or digit, and not only
  digits (every number token has the single form `<num>` and could never match). A word is not repeated in its list.
  Every list must be used by some rule.

*The rule language.* A rule is one or more alternatives separated by `||`; an alternative is one or more atoms separated
by `&` (all must hold); a leading `!` negates one atom. The first alternative that holds makes the concept hold. An atom
is one of:

- `tag[o]=ADJ|NOUN`: the tag of the token at offset `o` is one of the Universal Dependencies tags; `OUT` stands for no
  tag (beyond the sentence, or an untagged token)
- `class[o]=det|modal`: the closed class of the token at `o` is one of `none`, `punct`, `num`, `det`, `pron`, `modal`,
  `aux`, `to`, `neg`, `prep`, `conj`; `out` stands for a position beyond the sentence
- `word[o]=the|@list`: the token at `o` is a word whose normalized form is one of the literal words or a word of a list
- `punct[o]=,|.`: the token at `o` is exactly one of the punctuation marks (a mark has no letter and no digit)
- `target.tag=VERB`: the target's tag is one of the tags
- `target.conf>=2` or `<=`: the target's tag confidence bucket (0 to 3, see *HeteronymFeatureExtractor Design*) compares
  as written
- `target.shape=initcap`: the target's shape is one of `nonword`, `digits`, `lower`, `capital`, `allcaps`, `initcap`,
  `mixed`
- `target.suffix=ing|ed`: the target's normalized form ends in one of the suffixes of one to three letters
- `first`, `last`: no word precedes (follows) the target; punctuation does not count as a word

The offset `o` is `-8` to `+8` (written `-1`, `+2`) or a window `a..b` in which any token may match; the offset 0, the
target itself, is skipped, so a window may span it (`word[-8..8]`) and a lone offset 0 is a defect. A position beyond
the sentence has no tag and the class `out` and is never a word or a punctuation mark. Words are compared through the
same 32-bit hash as the feature extractor (`FeatureHashing`), so a token matches a word exactly when the feature
extractor would see the same normalized form.

*The shipped catalog (version 1, 80 concepts).* 10 `tagger` concepts (the target's tag, with a confidence rule for sure
verbs and nouns and an unsure rule), 27 `left context` and 19 `right context` concepts (the class or tag of the
neighbors at one, two or three words, windows of three words for to, modal, auxiliary, determiner and negation, the
copula, linking verbs and the clause marks), 9 `shape` concepts (capitalization and the endings `-s`, `-ed`, `-ing`,
`-ate`, `-e`, `-t`, `-se`) and 15 `topic` concepts (word lists within eight words, scope `word`). The catalog is a
frozen, reviewed vocabulary: a change of either table is a deliberate edit that changes the fingerprint.

*Identity.* `Version` is the constant 1 (the format and the concept set; raised on a deliberate change of the language).
`Sha256` is the SHA-256 of the UTF-8 bytes of the concepts table followed by the bytes of the lists table, exactly as
embedded; the strict format makes these bytes canonical, so the value is the same on every platform and changes with
every edit of either table. `Sha256Hex` is the same value in 64 lower-case hexadecimal digits. A model records `Version`
and `Sha256` in its header, and the classifier accepts a model only when both equal the embedded catalog's (see
*HeteronymClassifier Design*).

*The feature key.* `FeatureKey(index)` is the key under which a concept is a feature of a model:
`FeatureHashing.Feature(40, Fnv1a(name), 0)`, with the concept's name as written in the table (the template number 40,
`FeatureTemplate`, is part of the feature-set definition, see *HeteronymFeatureExtractor Design*). The key depends on
the name only, so it is the same on every platform and reordering the table changes no key (only the concept's bit
in the active set, and the fingerprint); the constructor refuses a table in which two concept names would give one key,
so a key identifies one concept.

*The result.* `Evaluate` returns a `UInt128` in which bit `i` is set when the concept at index `i` of `Concepts` holds.
`Concepts` lists, in table order, each concept's name, family, description, rule text and scope for explanations.

**Key Methods**:

- **Parse(conceptsTable, listsTable)**: validates both tables in full and compiles them. A table is checked line by line
  against the rules of the data model; the first defect throws `InvalidDataException` with a message of the form
  `concepts.tsv line 7 ('after to'): unknown tag 'NOUNS' in 'tag[+1]=NOUNS'.`. The compile step also checks the facts
  that need the whole catalog: a list a rule names exists and every list is used, at most 64 distinct word sets (each
  list and each group of literal words of an atom is one set), at most 64 distinct punctuation marks, at most 256
  distinct windows, and no two different words (or marks) share a hash (a collision would let a token match a word it is
  not).
- **Embedded**: the catalog of the embedded tables, parsed once under `Lazy<T>` with `ExecutionAndPublication`, so
  concurrent first use parses it once; a defective embedded table is a broken build and throws `InvalidDataException`.
- **FeatureKey(index)**: the model feature key of a concept (above).
- **Evaluate(sentence, target)**: the compiled evaluator (below). A target outside the sentence throws
  `ArgumentOutOfRangeException`.

*Compiled evaluation.* The rules are compiled once, at parse time, into flat arrays, because the evaluator runs for
every classified target and an interpreter that tests every token of the context against every concept costs about ten
times as much as the whole feature extraction (measured in the experiments that led to this design: 4 to 6 microseconds
per target interpreted, against about 0.5 microseconds for the extraction). The design:

1. *Per-token bits.* A tag atom is a mask over `1 << tag code`, a class atom a mask over `1 << class code` (the class
   outside the sentence is bit 11), a word atom a mask over the *word sets* it names (a list is one set; the literal
   words of one atom are one more set, shared by identical groups; at most 64 sets, so a mask is one `ulong`), and a
   punctuation atom a mask over the marks it names (at most 64). One frozen dictionary maps the hash of every list word
   to the bits of the sets it belongs to; a second maps the hash of every named mark to its bit.
2. *One pass over the neighbors.* For each offset from -8 to +8 that some window reads, the token is read once and the
   tag, class, word-set and punctuation bits of that offset are computed: at most 16 dictionary lookups per target (a
   token that is not a word, or whose length no list word has, is not looked up), instead of one hash-set test per topic
   and token.
3. *One value per distinct window.* The bits of the offsets of a window are combined with OR once per distinct window
   (the shipped catalog has 17 windows; every topic shares the window -8..8), so an atom is then one AND against its
   mask.
4. *Flat rules.* Each concept is a span of alternatives and each alternative a span of atoms in three arrays; evaluation
   short-circuits, and the active set is accumulated in two `ulong`s.
5. *No heap allocation.* The working bits live on the stack (`stackalloc`, sized by the compiled window count, which is
   capped at 256), the dictionaries and arrays are read-only, and no closure, enumerator or string is created.

*Performance (design property, not a requirement).* The unit is meant to cost about one microsecond or less per target
and to allocate nothing. The opt-in benchmark (see *ConceptCatalog Verification*) measures it against the existing
feature extraction on 4,000 training targets with the real tagger, in one process, interleaved, median of seven passes
after a warm-up that lets the tiered JIT promote the loops. Recorded on the development machine (13th Gen Intel Core
i7-13850HX, Windows, .NET 10, Release): feature extraction 0.26 to 0.27 microseconds per target and concept evaluation
0.52 to 0.55 microseconds per target in the steady runs (up to 0.8 microseconds in a run disturbed by other load), 0
bytes allocated; the compiled catalog has 17 distinct windows, 93 atoms and 85 alternatives. Run before the warm-up was
made long enough, the same loops measured 1.8 microseconds for both, which is the cost of unoptimized (tier 0) code and
not of the design; the figure to compare is the ratio of about two to the extraction. The numbers are informational and
are never a gate.

**Error Handling**: `Parse` throws `ArgumentNullException` for a null table and `InvalidDataException` for any defect of
the data, with a message that names the table, the line and the concept and never holds more than the offending rule
text. `Embedded` fails the same way for a defective embedded table or a missing resource, which is a broken build and is
not retried. `Evaluate` throws `ArgumentOutOfRangeException` for a target outside the sentence and cannot fail for any
other input: every tag code, class code, shape code and confidence bucket a token can carry is handled, and a code no
table names matches nothing. No exception carries sentence text.

**Dependencies**: `ContextToken` and `HeteronymContext` (the token description and its class, shape and tag codes) and
`FeatureHashing` (the hashes the tokens and the tables share, and the key of a concept), both documented with the
HeteronymFeatureExtractor unit, and the framework (`System.Collections.Frozen`, `System.Security.Cryptography`,
`System.Text`). The unit does not depend on the classifier, the model or the analyzer; the feature extractor in turn
calls this unit, so the two are reviewed together.

**Callers**: `HeteronymFeatureExtractor` (one feature per active concept, under the concept's feature key),
`HeteronymClassifier` (the embedded catalog, its version and fingerprint, the concept names of an explanation and
which concepts are word-scoped), `HeteronymModelWriter` (the version and fingerprint written into a model by default),
the trainer (the concepts of every training row and the prior over the shared concepts), and the tests.
