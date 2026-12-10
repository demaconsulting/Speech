## LexiconSubsystem Design

![LexiconSubsystem Structure](PhonemesEnLexiconSubsystemView.svg)

### Overview

The SpeechPhonemesEn LexiconSubsystem holds everything the package knows about the pronunciation of words as data, and
the laws that extend that data: what a word sounds like when it is in the dictionary, what a regular inflection of a
known word sounds like, and what every reading of a heteronym sounds like. It knows nothing of text, tokens,
annotations, renderers or voices. It contains the following units:

- **CmuLexicon**: the embedded CMU Pronouncing Dictionary as a compact, searchable image, with its lookup, enumeration
  and loader (and the documented binary format, `LexiconImageFormat`)
- **Phone**: the one-byte `Phone` and the immutable `Pronunciation` that all the other units are written in terms of,
  with the CMUdict text form, and the `LetterNames` table that gives each letter its name as a pronunciation
- **Morphology**: the sound rules for the endings of regular inflected forms, possessives and contractions, and the
  derivation of a form from a stem that the lexicon knows (`Derivation`, `SuffixKind`)
- **ReadingPronunciations**: the reviewed table that maps every reading id of the English text analysis inventory to the
  pronunciation of its headword, the listed spellings the rules cannot give, and the resolution of a spelling under a
  reading; with it, `LexiconCorrections`, the reviewed table of the few dictionary entries that are transcription errors
  (`nobly`), which also reads the reviewed additions of the few words the dictionary lacks that the letter-to-sound
  model gets wrong (`agave`)

### Interfaces

Every type of the subsystem is internal; the public face of the package exposes only ARPAbet symbol strings, so the
phone and pronunciation types can change freely. The tools and tests assemblies see them through `InternalsVisibleTo`.

- `CmuLexicon.Default` (the shared lazy instance), `FromGZipStream`, `FromImage`, `Lookup(word)` (all variants in
  dictionary order, empty when the word is absent), `Contains`, `Entries()` and `WordCount`
- `Pronunciation.Parse` and `ToString` (the text form), `Append`, `DropLast`, `StartsWith`, value equality;
  `Phone.Create`, `TryParse`, `Stress`, `BaseSymbol`, `IsVowel`, `WithStress`
- `Morphology.Apply(stem, kind)`, `AppendClitic(host, kind)` and `TryDerive(word, lexicon, out derivation)`
- `ReadingPronunciations.Default`, `Parse(readings, overrides)`, `TryGetEntry`, `TryResolve(form, readingId, out
  pronunciation)`, `LemmaOf` and `TryInflect`

The subsystem consumes only the framework and, for the reading ids it must cover, the reading inventory of SpeechTextEn
in its tests; the tables themselves contain ids as plain text. LetterToSoundSubsystem, PhonemizerSubsystem and
RenderingSubsystem use it; it uses none of them.

### Design

**One pronunciation type.** A `Phone` is one byte: consonants 1 to 24 and each vowel in each of its three stress classes
(0, 1, 2) after them, 69 codes in all, so a pronunciation is a short byte array and the lexicon stores one byte per
phone. `Pronunciation` is an immutable sequence of phones with value equality, the CMUdict text form (`R EH1 K ER0 D`)
as its parse and print format, and the few operations the rules need (append, drop the last phone, prefix test).

**The lexicon image.** `CmuLexicon` keeps the decompressed image as a byte array (about 1.7 MB in memory) and never
builds a dictionary of strings. The image is a header, then the words in ordinal order, front-coded in blocks of 32
words (each entry stores how many leading characters it shares with the previous word, its suffix and its variants); a
lookup binary-searches the block heads and decodes at most one block. Words are lower-case `a` to `z` and apostrophes;
the variants of a word are in dictionary order, and the first is the default. Lookup folds case and the typographic
apostrophe and returns an empty list for anything that cannot be a headword, never an exception.

**Morphology.** A regular ending is chosen by the last phone of the stem: after a sibilant `IH0 Z` (plural, third
person, possessive) or `IH0 D` after `T` or `D` (past tense); after another voiceless consonant `S` or `T`, otherwise
`Z` or `D`; `-ing` adds `IH0 NG`; `-er` adds `ER0`, `-est` `AH0 S T`, `-ly` `L IY0` (`IY0` after a stem that ends in
`L`); the contractions `'ll 've 'd 'm 're` reduce to `AH0` plus the consonant after a consonant and are the consonant
alone after a vowel. The conventions follow the majority of the dictionary's own entries. `TryDerive` finds the stem by
spelling: the first candidate the lexicon knows among the `s`, `es`, `ies`, `ed`, `d`, `ied`, undoubled, `ing`, `+e`,
`ying`, `est`, `er`, `ly` and `ily` candidates of the word, preferring the silent-e stem for a consonant-vowel-consonant
ending (`hoped` from `hope`, not from a rare name `hop`) and not trying a plural on a word that ends in `ss`, `us` or
`is`; it returns one derivation per variant of the stem (at most four). The rules are measured against the dictionary by
an audit that is compiled into the test assembly from the tools project (the class agreement of the s/z/iz and t/d/id
decision is at least 98 percent for every regular ending) so the measurement is also a regression gate.

**Derivational endings.** Five endings that keep the stress of their stem are derived for a word that no table lists:
`-ness` (`N AH0 S`), `-less` (`L AH0 S`), `-ment` (`M AH0 N T`), `-able` (`AH0 B AH0 L`), and the nouns in `-ence` and
`-ance` of a stem in `-ent` and `-ant` (the final `T` of the stem, after a reduced vowel and `N`, becomes `S`:
`malevolent`, `malevolence`). The spelling changes are those of the English endings: `y` to `i` (`happiness`,
`penniless`, `merriment`, `reliable` from `rely`; the `y` stem is tried first, because of the 82 dictionary words that
end in `ness` after an `i`, 72 have only a stem in `y`, none only a stem in `i`, and a stem in `i` is mostly a name:
`pettiness` has both `petty` and a name), the silent `e` dropped before `-able` (`endurable` from `endure`) and the
doubled consonant (`regrettable` from `regret`); the stem needs three letters (`unless` and `bless` are never split) and
an inflection always wins, because the endings come after the inflections. The stems of `-ence` and `-ance` are filtered
to those whose variant ends in a reduced vowel and `N T`, so the verb variant of `present` does not give `presence`.
`-ful` and `-ible` are not derived: see the evidence below. A word that a table or the dictionary lists is never
derived, so `business`, `witness`, `harness`, `table`, `cable`, `unable`, `honest`, `interest`, `forest`, `harvest`,
`comment`, `augment`, `violence`, `silence`, `excellence`, `reliable`, `preferable`, `admirable`, `desirable`, `ablest`
and `noblest` are the dictionary's. The risk that remains is the coincidental stem of an unlisted word (a stem listed
only as a name): the minimum length is a guard, not a proof, and the measured misses are words whose stress shifts
(`admirable`, `preferable`, `desirable`), which the dictionary lists and so never reach the rule.

*Evidence.* Two measurements decide each ending. (1) The tools audit (`measure-morphology`, which also pins the floors
in the test assembly) compares, for every dictionary entry that is a listed stem plus the ending, the derived
pronunciation with the entry; the exact agreement is 83.2 percent for `-ness` (292 of 351; the reduced vowel `AH0`
against `IH0` after the `N` is 42 of the misses, which the dictionary uses interchangeably), 86.8 percent for `-less`
(138 of 159), 95.8 percent for `-ment` (181 of 189), 98.3 percent for `-able` (232 of 236) and 100 percent for
`-ence` (96) and `-ance` (46). (2) The same words on the held-out test part of the stem-family split of the
letter-to-sound benchmark, against the held-out letter-to-sound model (trained on the training part only; derived and
model pronunciation each compared exactly with the entry, any variant): `-ness` 31 of 39 against 20, `-less` 8 of 11
against 6, `-ment` 18 of 18 against 10, `-able` 20 of 22 against 11, `-ence` 6 of 10 against 3, `-ance` 6 of 6 against 1
(for the inflections of the same split: plural 1,288 of 1,407 against 874). An ending is adopted when it clears the
model on both measurements: all six do, by 18 points (`-less`, a held-out population of 11, which the audit's 159
entries back up) to 83 points (`-ance`), and the others by 28 to 44. `-ful` does not: 8 of 10 against 7 of 10 on the
held-out words (the audit says 93.4 percent on 106 entries, but the model is nearly as good on this ending, and seven of
its entries are words whose stem changes: `beautiful`, `merciful`, `plentiful`), so a rule would add risk for a gain of
one word; `-ible` was rejected on the planning measurement (derived 61 percent against 81 percent for the model on its
training words, one word right only by the rule and seven only by the model). The measured corpus effect is in the
verification text.

**Reading pronunciations.** The dictionary has no senses and lacks a variant for about a quarter of the heteronyms, so a
reading id such as `record.noun` is mapped by a frozen, reviewed table (`reading-pronunciations.tsv`, one row per id of
the inventory, 398 rows) to the pronunciation of its headword; each row says where it came from: `cmu#N` (variant N of
the lemma in the lexicon), `rule:<name>` (a named derivation from a lexicon entry) or `authored`. The pronunciation of
an inflected spelling that the text analysis can label with a reading (`records`, `recorded`, `abusing`) is the
headword's pronunciation plus the sound of the ending, by the morphology rules; the few spellings the rules would get
wrong (`does`, `lives`, `dove`, `wound`, eighteen in `form-overrides.tsv`, among them the compounds of `read`) are
listed and win over the rules. A pair that nothing resolves is a gap, never a silent default; the gap list is committed
(`reading-gaps.tsv`) and empty.

**Error handling.** A malformed embedded resource is a defective build: the loaders throw `InvalidDataException` or
`FormatException` naming the problem, and the `Lazy<T>` caches the failure. Lookup and resolution never throw for any
text.
