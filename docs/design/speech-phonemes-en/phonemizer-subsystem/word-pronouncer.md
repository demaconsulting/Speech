### WordPronouncer

**Purpose**: Pronounce one word by the priority list of the package and report which source gave the answer. It is the
only place that knows the order of reading, dictionary, morphology, prefix and letter-to-sound model.

**Data Model**:

- `WordPronouncer`: immutable, holding the `CmuLexicon`, the `ReadingPronunciations`, the two `LexiconCorrections`
  tables (the corrections and the additions) and the `LetterToSound` converter it was built with; thread-safe
- `PronouncedWord(Pronunciation, Source, ElementStarts, Apart)`: the answer; `ElementStarts` lists, for a hyphenated
  compound that was pronounced part by part, the index of the first phone of every element after the first
  (`state-of-the-art` is `[4, 6, 8]`), otherwise it is `null`. The derived `CompoundBreak` is the first of them (the
  start of the second element), or -1 for a word that is not such a compound. A renderer reads the element starts to
  keep a sound rule inside one element (the vowel-before-`r` rules, the stress of a compound) and does not apply it
  across a hyphen
- Tables: the productive prefixes with their sounds (`counter`, `under`, `super`, `inter`, `multi`, `semi`, `anti`,
  `over`, `non`, `out`, `sub`, `dis`, `mis`, `pre`, `un`, `re`), the small function words that are unstressed in a later
  part of a compound, the reduced forms of `to` and `of` inside a compound, and the British-spelling rules (pattern and
  replacement on the lower-case word: `oeu` to `eu`; `ae` to `e` between consonants in a word of at least seven letters;
  a word-initial `oe` and the `oe` of `rhoea` to `e`; `-our` to `-or` after a consonant before the end, `-s`, `-ed`,
  `-ing`, `-ite`, `-ful`, `-able`, `-ably`, `-less`, `-ism` and `-ist`; `-tre`, `-bre`, `-vre` to `-ter`, `-ber`, `-ver`
  with their `-s`, `-d` and `-ring` forms; `-ise` and `-yse` to `-ize` and `-yze` with their endings; the doubled `l` of
  `-elled`, `-alled` and the like; `-fence` and `-cence` to `-fense` and `-cense`; `-ogue` to `-og`; `-amme` to `-am`),
  each rule restricted to a few letters of context so it applies where the letters are the convention, not the root;
  and the combining forms with their sound as a first element, the stressed vowel secondary (`aero`, `astro`, `auto`,
  `bio`, `cardio`, `electro`, `geo`, `hydro`, `hyper`, `hypo`, `immuno`, `infra`, `macro`, `mega`, `micro`, `mono`,
  `multi`, `nano`, `neo`, `neuro`, `paleo`, `photo`, `poly`, `proto`, `pseudo`, `psycho`, `retro`, `socio`, `techno`,
  `thermo`, `ultra`)

**Key Methods**:

- **Pronounce(word, readingId)**: folds the word (lower case, straight apostrophes, diacritics removed, a typographic
  ligature spelled out (`ﬁ` as `fi`), a Latin letter without a decomposition transliterated (`æ` `ae`, `œ` `oe`, `ø`
  `o`, `ł` `l`, `đ` and `ð` `d`, `þ` `th`, `ı` `i`, `ħ` `h`, `ŧ` `t`, `ŋ` `ng`) and `ß` as `ss`; any other character
  makes the result `null`); a word with a hyphen is a compound; otherwise the sources in order: the reading, when
  `ReadingPronunciations.TryResolve` resolves the spelling under the id (source `Reading`); the reviewed correction of a
  wrong dictionary entry, when the word has one (`nobly`, `mic`, `legit`, `gravest`, `tsunami`, `segue`, `matisse`,
  `doorknob`, `router`, `copilot`, `costar`; source `Lexicon`); the dictionary's first variant (`Lexicon`), the velar
  comparative first for an adjective in `ng` (see *Morphology*, `OrderVariants`); the reviewed addition of a word the
  dictionary lacks (`agave`, `aquiver`, `papyrus`, `besmirch`, `obelisk`, `duvet`, `qwerty`, `bas`, `mic'd`,
  `dodecahedron`, `wendigo`, `readme`, `cerebrum`, `choroid`, `krylon`; `Lexicon`); `Morphology.TryDerive`, whose stems
  are looked up the way a word is on its own (the correction, else the dictionary, else the addition, so `espied` is
  built from the corrected `espy`, `alchemists` from the corrected `alchemist`, `segues` from the corrected `segue`,
  `duvets` from the added `duvet` and `obelisks` from the added `obelisk`; an addition comes before the morphology, so
  the added `bas` is never derived as the plural of `ba`; `Morphology`); a prefix and a remainder of at least four
  letters that this lookup lists or the morphology derives (`Morphology`; the remainder is the reviewed correction of a
  wrong dictionary entry when it has one, so `reanimating` is built from the corrected `animating`, and the same holds
  for the closed spelling of a compound and for the respelling of a British spelling; the prefix `re` has its full vowel
  `R IY2` before a remainder that begins with a consonant, so `recontainment` and `refiring` are *ree*-words and not
  *ruh*-words: the list of such prefixes, `FullVowelPrefixes`, is separate from the prefix table, which also feeds the
  hyphenated forms, so `rebuild`, `re-firing` and the vowel-first `reanimating` are as before); for a word that is
  `here`, `there` or `where` followed by one of the prepositions
  `after at by for from in into of on to unto upon with under` (`whereon`, `hereof`, `therewith`; `TryArchaicCompound`),
  the adverb with a reduced vowel (`HH IH0 R`, `DH EH0 R`, `W EH0 R`) and the preposition with its primary stress (its
  variant that has one, else its first variant with its first vowel stressed: `whereon` is `W EH0 R AA1 N`;
  `Morphology`), whatever the case of the first letter, since no name has the shape and a sentence may start with it;
  for a word not written with a capital, a British spelling respelled by the rules above, alone and up to three together
  (fewest first), into a word the dictionary lists (`manoeuvring` is `maneuvering`, `analyse` is `analyze`;
  `Morphology`); for a word not written with a capital, the prefix `co` and a remainder of at least four letters that is
  listed, corrected or added (`TryCoCompound`: `codriver` is `K OW1 D R AY2 V ER0`, `cocreator` is
  `K OW2 K R IY0 EY1 T ER0`; the prefix has the secondary stress before a root that keeps its stress, three or more
  syllables or a primary stress that is not on the first, and the primary stress before any other root, whose own
  primary stress becomes secondary; after the British spellings, so `colour` is not *co-lour*; `Morphology`); for a word
  written with a capital, an English place name in `-mouth` after at least two letters, whose first element is
  pronounced as a word of its own and whose `-mouth` is `M AH0 TH` (`Rhinemouth`; `Morphology`); for a word that is not
  written as an initialism (a lower-case or a capitalized word: a sentence may start with `Tsunamis`), the plural of a
  listed word that ends in `i` or `u`, which the plural guard of the morphology refuses (`tsunamis`, `Tsunamis`,
  `yetis`, `emus`: the stem and the plural ending, by `Morphology.TryDeriveVowelFinalPlural`, the stem read as a word on
  its own so that the reviewed `tsunami`, the sound without the audible t, gives `tsunamis` the same sound:
  `S UW0 N AA1 M IY0 Z`; a name the dictionary lists never reaches it and an initialism such as `HSUS` keeps its letter
  names; `Morphology`); for a word written as two to five capitals with a vowel and not only letters of Roman numerals,
  its letters by their names, each with its primary stress (`USGS` is `Y UW1 EH1 S JH IY1 EH1 S`; `Spelled`); for the
  plural, the possessive and the plural possessive of such a word, written with a lower-case `s`, `'s`, `’s` or `s'`
  (`AICs`, `AIC's`, `GIFs`, `UAVs`), the stem as it is spoken by this same list (a reviewed word, else the letter names)
  and the ending by `Morphology.Apply` (`Z` after a vowel or a voiced sound, `S` after a voiceless one, `IH0 Z` after a
  sibilant: `AICs` is `EY1 AY1 S IY1 Z`, `USGS's` ends in `EH1 S IH0 Z`), with the stem's source, so a stem that is a
  reviewed word keeps that word in the plural; a word with one capital (`Is`, `As`, `Its`), without a vowel or of Roman
  numeral letters only (`PCs`, `CDs`, `IDs`: the text analysis's), in another case pattern (`PhDs`, `iOS`) or with a
  dictionary stem (`NASAs`, `LEGOs`, `UFOs`, `OKs`, `ABCs`: the morphology comes first) does not reach this step; the
  letter-to-sound converter (`LetterToSound`). An unknown word written that way is far more often an initialism than a
  word: of the 739 such tokens (478 types) of the repository's text corpora that the dictionary and the additions lack,
  679 (91.9 percent) are initialisms the letter names read right, against a letter-to-sound guess such as `ʌsɡz` for
  `USGS`; the wrong 60 are acronyms read as words (`HVAC`, `UEFA`, `SCADA`, `HAARP`), of which the common ones are
  reviewed additions (`covid`, `hvac`, `iso`, `jpeg`, `lidar`, `uefa`, `vtol`, `evtol`). A word with no vowel never gets
  here (the text analysis spells it), a dictionary word written in capitals (`NASA`, `NATO`, `SCUBA`, `LASER`) is read
  from the dictionary, and a capital word the dictionary has as another word (`KIA`) is the text analysis's reviewed
  list. A word written with a capital may be a name, whose letters are not a spelling convention, so it is not respelled
  (the rules' wrong respellings of dictionary words are names: `Kraemer` is not `Kremer`); and the dictionary lists
  every English place name in `-mouth` it has with the reduced `M AH0 TH` (`Dartmouth`, `Falmouth`, `Monmouth`,
  `Plymouth`, `Portsmouth`, `Weymouth`) and its common nouns with the full vowel (`cottonmouth`, `frogmouth`), while the
  letter-to-sound model gives an unknown place name the full `AW` that the voice reads as two words. The measurements
  behind both rules are in `docs/evaluation/phonemes-en/renderers.md`
- **SplitMixedCase(word)**: for a word of ASCII letters whose own answer from `Pronounce` is the letter-to-sound guess
  (`LetterToSound`), cuts it at every boundary from a lower-case to an upper-case letter and returns the text and the
  pronunciation of each part, or `null`. A part is a capitalized word (the first part may be lower case) of at least
  three letters, or one of the short function words `my go no to in on up do be we me so by of or at as is it if an he`,
  that the lexicon, the reviewed tables or the morphology pronounce (source `Lexicon` or `Morphology`); a single
  lower-case first letter is its letter name and a closing run of two to five capitals is spelled by the letter names
  (source `Spelled`). The surname prefix `Mac` as a first part, a part of two letters that is not a function word (`De`,
  `Le`, `Di`, `Mc`), a part that the model would guess, a single capital at the end and a word with no lower-to-upper
  boundary give `null`, and so does a word that is known as a whole, which `Pronounce` answers from the lexicon, the
  tables or the morphology (`GitHub`, `YouTube`, `iPhone`, `McDonald`: they never reach the rule). `EnglishPhonemizer`
  calls it for a word token whose item came from the letter-to-sound model and cuts a possessive or contraction ending
  off first
- **PronounceCompound**: the closed spelling of the dictionary when a part is not a word of its own (`wi-fi`); otherwise
  each part by the simple rules (a function word in a later part unstressed, the source the highest of the parts; a
  productive prefix (`re pre un dis mis non anti semi inter ex de`) with the sound and the weak stress it has as a
  prefix: `re-enter` is `R IY0 EH1 N T ER0`, not *ray-enter*), and then the stress of one compound word
  (`CompoundStress`). When the dictionary lists the closed spelling with exactly the same sounds its stress pattern is
  the word's, wherever its primary stress falls (`cooperate` is `K OW0 AA1 P ER0 EY2 T`, `nonfiction` keeps `F IH1`),
  except when the first element is a single letter (`e-mail` is spoken `ee-mail`). A single letter as the first element
  is spoken by its **letter name** (`LetterNames`), not by the dictionary word of that letter, whose first variant for
  `a` is the article (`AH0`): `A-list`, `A-lister`, `A-frame`, `A-team`, `A-bomb`, `A-OK`, `A-game`, `A-side`, `A-Z` and
  `A-shaped` start with `EY1` and have the stress of a compound (`EY1 L IH2 S T`), as `B-movie`, `T-shirt`, `X-ray`,
  `U-turn`, `C-section` and `Y-axis` always did (for the letters `b` to `z` the dictionary word and the letter name are
  the same phones, so only `a` changes). Two closed classes keep the article, and so does the accented French `à`
  (`à-la-carte`, `à-la-mode`): the archaic prefix of a lower-case `a` before an `-ing` form (`a-hunting`, `a-going`) and
  the interjection `a-ha`; a closed dictionary spelling is no evidence (it lists `aline` as `AH0 L AY1 N`, which
  `A-line` is not). A **French phrase** written `X-à-Y` with the accented `à` in the middle (three elements:
  `tête-à-tête`, `vis-à-vis`, `pied-à-terre`, `face-à-face`, their plurals, any case, a precomposed or a combining
  accent; decided by `IsFrenchPhrase` on the word as written, since `Normalize` folds the accent away) is stressed on
  its **last** element, as French phrases are: `FrenchPhraseStress` makes every primary stress before the last element
  secondary and gives the last element the one primary stress it has as a word (its first secondary or first vowel when
  it has none), so `tête-à-tête` is `T EH2 T AH0 T EH1 T` and `pied-à-terre` is `P AY2 D AH0 T EH1 R AH0`; the middle
  `à` stays unstressed. The unaccented `tete-a-tete`, `up-a-tree`, `mother-in-law`, `cul-de-sac` and `coup-de-grâce`
  keep the stress on the first element. The accent fold itself is unchanged (`café`, `naïve`, `résumé` are dictionary
  hits). Otherwise the stress is that of the parts with one primary stress: the first is kept and a later one becomes
  secondary, so a true compound has its main stress on its first element (`battle-field` is `B AE1 T AH0 L F IY2 L D`,
  `well-known` is `W EH1 L N OW2 N`) and a word with a prefix keeps the primary stress on its root. A voice that reads
  two primary stresses in one written word speaks two words with a break between them. The prefixes are those whose root
  keeps the primary stress in the dictionary (99 percent of the words with `un-`, 96 of `dis-`, 95 of `mis-`, 92 of
  `re-`, 87 of `ex-`, 85 of `de-`, 83 of `pre-`, 81 of `semi-`, 77 of `non-`, 76 of `anti-`, 73 of `inter-`); for `co-`,
  `sub-`, `post-`, `multi-`, `super-` and `pro-` it is a toss-up, and for `over-`, `under-`, `out-`, `self-` and the
  like it is on the first element, so those are compounds like any other. A combining form as the first element
  (`bio-mechanical`, `neuro-imaging`) has the sound of the form, not of the word (`bio` the word is `B AY2 OW1`), with
  the secondary stress before a root of three or more syllables or one whose primary stress is not on its first
  syllable, so the root keeps the primary stress (`B AY2 OW0 M AH0 K AE1 N IH0 K AH0 L`), and the primary stress before
  any other root, which is then secondary like the later element of any compound (`bio-weapon` is
  `B AY1 OW0 W EH2 P AH0 N`). In the dictionary the root has the primary stress in 92 percent of the 188 words of an
  `-o` combining form and a root of three or more syllables (90 percent of 60 for `mega-`, `ultra-` and the like), in 94
  percent where the root's own primary stress is not on its first syllable, and in 1.4 percent of the 145 with a root of
  one syllable (`biomass`, `microchip`). A word the dictionary lacks that is a combining form and a dictionary word
  keeping its stress by the same test is pronounced the same way (`biomechanical`; `Morphology`).
  `PronouncedWord.ElementStarts` lists where each element after the first starts, so that a renderer can keep a sound
  rule inside one element. **Separate words**: an unlisted compound (the dictionary has no closed spelling) whose every
  element is a word of three or more letters that the dictionary or the morphology knows (no prefix, combining form,
  letter, function word or letter-to-sound guess) and whose last element is an `-ing` participle of five or more letters
  (`IsParticiple`: the stem, the stem with a final `e` or the stem with a doubled consonant undone is a lexicon word, so
  `bending`, `manipulating` and `running` are participles and `thing` and `spring` are not) also carries
  `PronouncedWord.Apart`, the phones of all elements as they are before the compound stress demotes a later primary
  stress (`reality-bending`: `R IY2 AE1 L AH0 T IY2 B EH1 N D IH0 NG`). The pronunciation itself is unchanged (it keeps
  the stress of one word, which Piper renders), and a renderer for a voice that speaks the elements as words uses
  `Apart` and `ElementStarts`; the narrow predicate keeps every other compound (`long-term`, `well-known`, `ice-cream`,
  `A-list`) as it was
- **Letter(c)**, **Digit(c)**: a letter by its name (source `Spelled`) and a digit by the dictionary word for it (source
  `Digits`)

**Error Handling**: `Pronounce` returns `null` for a word with a character that cannot be folded to the Latin alphabet,
and the caller reports it as unsupported; it never throws for any string. A word with letters always gets a
pronunciation because the last source never fails.

**Dependencies**: `CmuLexicon`, `ReadingPronunciations`, `LexiconCorrections` (corrections and additions), `Morphology`,
`LetterToSound`, `LetterNames` and `Phone`.

**Callers**: `EnglishPhonemizer` and the tests.
