### Morphology

**Purpose**: Give the pronunciation of a regular form that the dictionary does not list, from the pronunciation of its
stem and the sound of its ending: a plural or third-person `-s`, a past tense `-ed`, `-ing`, a comparative or
superlative, an `-ly` adverb, a possessive and the clitic contractions, and the stress-neutral derivational endings
(`-ness`, `-less`, `-ment`, `-able`, `-ence`, `-ance`). The sound of an English ending follows from the
last sound of the stem, so the result is derived exactly where the letter-to-sound model would only guess the whole
word.

**Data Model**:

- `SuffixKind`: the endings: `PluralS`, `PastEd`, `Ing`, `PossessiveS`, `PluralPossessive`, `ComparativeEr`,
  `SuperlativeEst`, `AdverbLy`, the stress-neutral derivational endings `NounNess`, `AdjectiveLess`, `NounMent`,
  `AdjectiveAble`, `NounEnce` and `NounAnce`, and the contractions `ContractionD`, `ContractionLl`, `ContractionVe`,
  `ContractionRe`, `ContractionM` and `ContractionNt`
- `Derivation(Stem, Kind, StemPronunciations, Pronunciations)`: the result of `TryDerive`, with one derived
  pronunciation per variant of the stem (at most four)

**Key Methods**:

- **Apply(stem, kind)**: the stem's pronunciation with the sound of the ending, chosen by the last phone of the stem.
  After a sibilant a plural, third person or possessive adds `IH0 Z` and a past tense after `T` or `D` adds `IH0 D`;
  after another voiceless consonant the ending is `S` or `T`, otherwise `Z` or `D`; `-ing` adds `IH0 NG`; `-er` adds
  `ER0`, `-est` adds `AH0 S T` (`G AH0 S T` after a stem that ends in a stressed `NG`: `strongest`, `longest`,
  `youngest`; the dictionary has the stop in every such form); `-ly` adds `L IY0` (`IY0` after a stem that ends in `L`);
  the derivational endings keep the stress of the stem and add `N AH0 S` (`-ness`), `L AH0 S` (`-less`), `M AH0 N T`
  (`-ment`) or `AH0 B AH0 L` (`-able`), while `-ence` and `-ance` replace the final `T` of a stem that ends in a reduced
  vowel, `N` and `T` by `S` (`malevolent` to `malevolence`; `Apply` throws `ArgumentException` for another stem)
- **OrderVariants(word, variants, lexicon)**: the variants of a spelling, with the comparative that has the velar stop
  first for an adjective in `ng`: the dictionary lists `stronger` with and without the `G`, and the variant without it
  is a known defect, whereas `longer` and `younger` have it. The rule is read from the dictionary: a `-er` spelling
  whose stem ends in a stressed `NG` and whose `-est` form is listed with `NG G` takes the variant that ends in
  `NG G ER0` first; the agentives (`singer`, `hanger`) and the `-ing` forms are not touched, and a derived comparative
  gets no stop, because the agentives far outnumber the adjectives in the dictionary
- **AppendClitic(host, clitic)**: attaches `'s`, `'d`, `'ll`, `'ve`, `'re`, `'m` to the pronunciation of the host word:
  the possessive `'s` as a plural ending, the others as `AH0` plus the consonant after a consonant and as the consonant
  alone after a vowel (`they'll` is `DH EY1 L`, `it'll` is `IH1 T AH0 L`)
- **TryDerive(word, lexicon, out derivation, allowDerivedStems)** and **TryDerive(word, stemLookup, out derivation,
  allowDerivedStems)**: finds the stem by spelling. For the word it tries, in this order of ending, the candidates `s`,
  `es` and `ies`; `ed`, `d`, `ied` and the doubled-consonant `ed`; `ing`, `+e`, the doubled consonant and `ying` for
  `ie`; `est`; `er`; `ly` and `ily`; then the derivational endings `ness`, `less`, `ment`, `able` (the stem with a
  silent `e`, doubled, or `y` for `i`), `ence` (a stem in `ent`) and `ance` (a stem in `ant`), each with a stem of at
  least three letters and `y` for `i` tried first (`happiness`); and the possessive and contraction spellings (`cat's`,
  `cats'`, `they'll`, `isn't`). The first candidate whose stem the lexicon lists gives the derivation; a
  consonant-vowel-consonant ending prefers the silent-e stem (`hoped` from `hope`, `making` from `make`) over a rare
  name (`mak`); a plural is not tried on a word that ends in `ss`, `us` or `is`. The overload with a lexicon reads the
  dictionary alone (the measurement of the tools project and the tests use it); the overload with a stem lookup (a
  function from a lower-case stem to its pronunciations) reads the stems through the caller's lookup. The word
  pronouncer passes the lookup of a word on its own, the reviewed correction, else the dictionary, else the reviewed
  addition, so a form that the dictionary lacks follows a corrected or an added stem (`espied` is `IH0 S P AY1 D` from
  the corrected `espy`, `alchemists` ends `K AH0 M IH0 S T S`, `obelisks`, `servitors`) and is not a reviewed row of its
  own. Which words can change is bounded by the caller's order: it looks a word up first, so a word that a table or the
  dictionary lists is never derived, and only a word that no table lists can take a new pronunciation
- **TryDeriveVowelFinalPlural(word, lexicon, out derivation)** and the overload with a stem lookup: the plural that the
  guard above refuses, a separate path so that the audited rule and its gate do not change. A lower-case word that ends
  in `is` or `us` whose stem (the word without its `s`, so a word that ends in `i` or `u`) is a word the dictionary
  lists is the plural of that stem: the stem with `Apply(stem, PluralS)` (`tsunamis` is `T S UW0 N AA1 M IY0 Z`,
  `yetis`, `yogis`, `delis`, `origamis`, `emus`, `tofus`, `gnus`). The dictionary lists the stem but rarely the plural,
  so the letter-to-sound model guessed `tsunamis` as `T S UW1 N AH0 M IH0 S`. Through the lexicon overload only the
  dictionary's own entries are stems (no derived, corrected or added one; the pronouncer's lookup adds the reviewed
  tables), and the caller decides which spellings it applies to: the word pronouncer applies it to a lower-case and to a
  capitalized word (a sentence may start with `Tsunamis`), not to a word written as an initialism (`HSUS`). Not applied
  to `analysis`, `virus`, `glass`, `status` or `campus` (no listed stem), or to a word the dictionary lists (`taxis`,
  `Willis`, `Paris`, `bonus`: listed words never reach a derivation). Measured over the dictionary's own words that end
  in `is` or `us` and have a listed stem that ends in `i` or `u`: the rule reproduces 64 of 179 `-is` words (`taxis`,
  `skis`, `safaris`, `salamis`, `wikis`, `nazis`, `uzis`) and 12 of 40 `-us` words (`gurus`, `haikus`, `menus`, `flus`),
  and the others are names (`Willis`, `Alexis`), which are listed and so never derived, plus a few common words whose
  dictionary entry has its own variants (`basis`, `his`, `this`); an unlisted real plural found today is `tsunamis`,
  `yetis`, `yogis`, `delis`, `origamis`, `emus`, `gnus`, `tutus` or `tofus`. Measured over the 48,746 distinct spellings
  of the repository's text corpora with the case kept (`data/text-en`, the test data and the data folder of this
  package): of the 21 capitalized spellings that end in `is` or `us` and have a listed stem that ends in `i` or `u`,
  twenty are listed words (`Willis`, `Alexis`, `Davis`, `Lewis`, `His`, `This`, `Nazis`, `Skis` ...) and never reach the
  rule, one is unlisted and a plural (`Tsunamis`) and one is an initialism (`HSUS`, which the rule would have read as
  `SH UW1 Z`, so the pronouncer leaves it to the letter names)

**Measured agreement.** The audit compiled into the test assembly from the tools project (`measure-morphology` runs it
too) compares, for every dictionary entry that is a listed stem plus a regular ending, the derived pronunciation with
the dictionary's own. The class agreement (the s/z/iz and t/d/id decision, ignoring the IH0/AH0 spelling of the syllabic
ending, which the dictionary itself mixes) is above 98 percent for the plural, past, `-ing` and possessive endings, and
the test gate keeps it so; the numbers and the dominant disagreements are recorded in
`docs/evaluation/phonemes-en/summary.md`. The derivational endings are measured the same way, with the exact agreement
of the derived and the listed pronunciation (`-ness` 83.2 percent, `-less` 86.8, `-ment` 95.8, `-able` 98.3, `-ence` and
`-ance` 100) and are pinned by floors in the test; the comparison with the letter-to-sound model on held-out words,
which decides which endings are derived, is in the *LexiconSubsystem Design*.

**Error Handling**: `TryDerive` returns `false` and no derivation when no stem and ending explain the word (the caller
then falls back to the letter-to-sound model); `Apply` and `AppendClitic` throw `ArgumentNullException` for a null
pronunciation and have no other failure.

**Dependencies**: `CmuLexicon` (stem lookup, or a caller's lookup function) and `Phone`/`Pronunciation`.

**Callers**: `WordPronouncer` (derived and prefixed words), `EnglishPhonemizer` (a clitic after a word or a spelled
replacement), `ReadingPronunciations` (the pronunciation of an inflected spelling of a reading) and the tools.
