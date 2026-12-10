### ReadingPronunciations

**Purpose**: Map a reading id of the English text analysis inventory (`record.noun`, `wind.coil`) and a spelling to a
pronunciation. The dictionary has no senses and lacks a variant for about a quarter of the heteronyms, so the readings
are resolved by a frozen, reviewed table plus the morphology rules for inflected spellings, with no silent default.

**Data Model**:

*The reading table* is the embedded resource `reading-pronunciations.tsv` (the file
`data/phonemes-en/reading-pronunciations.tsv` is linked into the assembly): a header, then one row per reading id of the
inventory (398 rows) with the columns `reading_id`, `arpabet` (the headword's pronunciation) and `source`. The source is
`cmu#N` (variant N of the lemma in the dictionary), `rule:<name>` (derived from a dictionary entry by a named rule) or
`authored` (written from the dictionary and phonetic knowledge; this includes the three lemmas that the dictionary
lacks). `ReadingEntry(ReadingId, Pronunciation, Source)` is one row.

*The form overrides* are the embedded resource `form-overrides.tsv` (18 rows): `form`, `reading_id`, `arpabet` and a
note, for the spellings that the rules would get wrong (`does`, `lives`, `dove`, `wound`, `houses`, `mouths`, `axes`,
`analyses`, `diagnoses`, `overthrew`, `overthrown`, `sown`) and for the compounds of `read` (`reread`, `misread` and
`proofread`, each under `read.past` and `read.present`: `R IY2 R EH1 D` and `R IY2 R IY1 D`, `M IH0 S R EH1 D` and
`M IH0 S R IY1 D`, `P R UW1 F R EH2 D` and `P R UW1 F R IY2 D`, the headword of `read` with a prefix whose stress is
secondary or lower). They are forms of the inventory, added so that the heteronym classifier decides them with the two
readings of `read` (a listener heard `reread` in a past narration spoken in the present); the rules derive only the
regular inflections of a lemma, so the compounds are rows, as the irregular forms are. The inflections `rereads` and
`rereading` are not ambiguous and are not forms.

The lemma of a reading id is the text before its first period, and spellings are lower-case ASCII.

*The lexicon corrections* are the embedded resource `lexicon-corrections.tsv` (the file
`data/phonemes-en/lexicon-corrections.tsv`): `word`, `arpabet` and a note giving the reason, for the dictionary entries
that are transcription errors (`nobly`, which the dictionary lists with the vowel of *knobbly*, `novelly`, `animating`,
which it lists with a final `G` sound that no other *-ing* word of the dictionary has, and `mic`, which it lists as
`M IH1 K`, the name *Mick*, while the clipped word for a microphone is read like *mike*, `M AY1 K`, and `vehicle` with
its three other forms `vehicles`, `vehicle's` and `vehicles'`, which it lists with an `h` first (`V IY1 HH IH0 K AH0 L`;
the plural possessive with a wrong vowel as well, `V EH1 HH IH0 K AH0 L Z`) while American speech has no `h` in the
noun, and `zhu`, the name *Zhu*, which it lists as `ZH UW1` where the English approximation of the pinyin is `JH UW1`).
`LexiconCorrections` (a helper of this unit, with `Parse(table)`, `Default`, `TryGet(word, out pronunciation)` and
`Entries`) parses them; a word that is not lower-case letters and apostrophes, a phone that is not ARPAbet, a wrong
column count and a repeated word are a `FormatException`. The word pronouncer consults the table before the dictionary,
so a correction replaces every variant the dictionary lists, and the dictionary image and its pins stay untouched. The
word pronouncer also uses the correction when the word is the stem of a longer word that it builds (`reanimating` from
`animating`: general rule, a corrected dictionary entry is corrected wherever the word is a stem), which is how the
extra `G` of the dictionary entry reached `reanimating` (a listener heard it); the morphology rules, which add a suffix
to a stem, read the corrections and the additions as stems too (the same order as a word on its own: correction,
dictionary, addition), so a suffixed form that the dictionary lacks follows a corrected stem and is not a reviewed
addition of its own (`espied` from `espy`, `alchemists` from `alchemist`; a form that the dictionary lists is never
derived, so a listed form of a corrected stem, such as `vehicles`, is a correction of its own). The table was found by
comparing every dictionary word that is a stem plus a neutral suffix (`-ly`, `-ness`, `-ful`, `-less`, `-ment`, `-ish`)
with the entry of its stem and reading the 137 disagreements; two were errors. `animating` was found by a listener
through `reanimating`; it is the only word ending in *-ing* with a final `G` sound among the dictionary's words, which a
scan of every entry ending in `IH0 NG G` confirms. `mic` was found by a listener. It is a clipped common word that the
dictionary lists only as the name that is spelled the same (`mic` for *Mick*), and it is corrected word by word, because
nothing in the spelling tells the two apart (a narrow, reviewed fix, not a rule). The lookup ignores case, so `Mic` and
`MIC` follow the correction, while `Mick`, `Mickey` and `mike` are headwords of their own and stay unchanged. A
correction replaces only the word itself, and the forms `mics` and `mic's` follow it through the morphology; the verb
form `mic'd` (`M AY1 K T`, like *miked*) is an addition, because the morphology would give the contraction of *mic* and
*would* (`M AY1 K AH0 D`).

`vehicle` was found by a listener (the *h* of *the vehicle* was heard). The dictionary lists `vehicle` and `vehicles`
with `V IY1 HH IH0 K AH0 L` first and `V IY1 IH0 K AH0 L` second, the possessive `vehicle's` only with the `h`, and the
plural possessive `vehicles'` as `V EH1 HH IH0 K AH0 L Z`, which has a wrong vowel as well. The word pronouncer takes
the first variant and no rule can choose the second: of all the words of the dictionary with a non-initial `HH`,
`vehicle` and `vehicles` are the only ones whose variants differ exactly by that `h` (*vehement* differs in stress too),
so a rule would act on exactly two spellings. It is therefore a narrow, reviewed fix: four rows (`vehicle`, `vehicle's`,
`vehicles`, `vehicles'`), each with the dictionary's own second variant (`V IY1 IH0 K AH0 L`, with `Z` for the plural
and the possessives), because the dictionary lists the possessive and the plural possessive (a listed word is never
derived) and a correction replaces every variant, so the
possessives are rows of their own. The adjective *vehicular* (`V IY0 HH IH1 K Y AH0 L ER0`) keeps its `h`, and so do
*vehement* and the other words with a non-initial `h`. A shipped row may therefore be a pronunciation the dictionary
lists as a later variant, as long as it differs from the first, which is the one the pronouncer would take.

`zhu` was a decision of the owner after a listener flagged *Zhu* (`ʒˈu`, a voiced fricative, from the dictionary's
`ZH UW1`). The standard English approximation of the Mandarin pinyin *zh* is `JH` (the BBC pronunciation guides render
*Zhou* as *Joe*), so the correction is `JH UW1` (`dʒˈu`). It is a narrow, reviewed fix for one name, not a pinyin rule:
no general rule can choose between `ZH`, `JH` and `Z` for a Chinese name, and the other dictionary names with the pinyin
*zh* (*Zhou*, *Zhao*, *Zhang*) are left as they are until a listener flags them. The table has lower-case words only, so
it cannot hold the name alone: the correction also applies to the lower-case word and to any case of it, which is
harmless because `zhu` is only a name. The possessive `zhu's` follows the correction through the morphology, and the
plural `zhus` is an addition (the plural rule refuses a word that ends in `us`, which only the lower-case rule for a
stem in `u` undoes, and a capitalized plural is guessed by the letter-to-sound model).

*The lexicon additions* are the embedded resource `lexicon-additions.tsv` (the file
`data/phonemes-en/lexicon-additions.tsv`), in the same format and read by the same parser
(`LexiconCorrections.Additions`; `Parse(table, tableName)` names the file in its errors): words the dictionary does not
list whose letter-to-sound guess a listener flagged as wrong, written from phonetic knowledge and, where there is one,
the dictionary's entry of the stem (`agave` as `AH0 G AA1 V IY0`, a-GAH-vee; `aquiver` as `AH0 K W IH1 V ER0`, with the
dictionary's `quiver`). The word pronouncer consults it after the dictionary, so an addition never shadows a dictionary
word; every row is a word the dictionary lacks. Decision: a general rule for the predicative `a-` (`a` plus a dictionary
word) was measured and rejected: over the dictionary's own words of that shape it gives the listed pronunciation for
only 195 of 507 (38.5 percent; `above`, `acorn`, `agave` itself and many names are not `a` plus a word), so the few such
words a listener flags are added one by one. `papyrus` (`P AH0 P AY1 R AH0 S`, pa-PY-rus; the model said PAY-per-us) is
added the same way, with a row of its own for `papyri`, which no rule gives, while `papyruses` and `papyrus's` are
derived from the added stem by the morphology, which reads the additions as stems (the derived forms are what the
earlier rows were, `P AH0 P AY1 R AH0 S IH0 Z`).

`besmirch` (`B IH0 S M ER1 CH`, be-SMIRCH; the model stresses the prefix, `B EH1 S M ER0 CH`) is added the same way with
its three other forms (`besmirched`, `besmirches`, `besmirching`, derived from the added stem). It is the same kind of
error as many unlisted words in `be-` before a consonant (`bedim`, `bestir`, `betroth`, `benumb`, `bewail`...), where
the letter-to-sound model stresses the prefix, or garbles it, and the dictionary's own `be-` words stress the root.
Decision: a productive `be-` rule (the prefix unstressed before a dictionary word of at least four letters) was measured
on the dictionary's own `be-` words and agrees with the listed pronunciation for only 82 of 154 (53 percent; many are
names, and many remainders are not the same word, as in `behave` and `have`), so it is not adopted, as for `a-`. The
other unlisted words are not added speculatively: only a word a listener flags is reviewed and added, and the family is
recorded in the renderer evaluation as a candidate for a later round.

`vtol` (`V IY1 T AA2 L`, VEE-tol) and `evtol` (`IY2 V IY1 T AA2 L`) are added as acronyms read as words (the same class
as `covid`, `hvac`, `iso`, `jpeg`, `lidar` and `uefa`: an unlisted word written in capitals with a vowel is otherwise
spelled by the letter names, and `eVTOL`, in mixed case, was guessed by the letter-to-sound model). A listener heard
`VTOL` spelled. This is a narrow, reviewed fix: `STOL` and `VSTOL` are left out (no listener evidence; a speculative
list is what an earlier round refused), and `STOL` is listed by the dictionary anyway. The plural and the possessive of
`VTOL` come from the initialism rule and, as the forms of `evtol` do (`evtols` and `evtol's`), from the morphology,
which reads the added stem.

`succubi` (`S AH1 K Y AH0 B AY2`, SUCK-yuh-by) and `incubi` (`IH1 N K Y AH0 B AY2`) are added as Latin plurals. Neither
the plural nor the singular `succubus` is in the dictionary; the letter-to-sound model reads `succubus` right
(`S AH1 K Y AH0 B AH0 S`) but guessed the plural as `S UW0 K UW1 B IY0` (stress on the second syllable, and *incubi* as
`IH2 NG K UW1 B IY0`), which a listener heard as wrong at the start of the word. The final `AY2` is the dictionary's own
spelling of the Latin `-i` plural (*stimuli*, *nuclei*). A derivation rule `-us` to `-i` was measured and rejected: of
the 940 `-us` words of the dictionary only 57 have a listed `-i` word, and those are mostly names (`campus`/`campi`,
`marcus`/`marci`; only *fungi*, *cacti*, *alumni*, *stimuli*, *nuclei* and *magi* are Latin
plurals), so the English `-i` plural is not productive; `papyri` stays an addition for the same reason. The stress of
the singular `incubus` is observed but not changed: the model guesses it on the second syllable
(`IH2 N K Y UW1 B AH0 S`, where the standard is the first syllable), and no listener flagged it.

Eighteen further rows are **narrow, single-entry fixes** found by listening rounds, each reviewed on its own and none of
them a rule (the eighth correction, `tsunami`, and the word-probe rows `segue`, `matisse`, `matisse's`, `duvet`,
`qwerty` and `bas` are described in the phonemizer design). In the corrections table, seven dictionary entries are wrong
in a way that no general rule can find: `legit` and `alchemist` list the wrong variant first (`L EH1 JH IH0 T`, the
name, before the slang word `L AH0 JH IH1 T`; `AE1 L CH AH0 M IH0 S T` before the `K` form, which is the dictionary's
own second variant and is the row), `espy` is listed only as the name (`EH1 S P IY0`; the verb is `IH0 S P AY1`),
`evacuate` is the only entry without the glide that its own forms `evacuated`, `evacuating`, `evacuation` and `evacuee`
have (and has an `AH0` before `EY2` where `evaluate` has `UW0`; across the dictionary only 15 words have `AH0` directly
before a vowel, most of them legitimately, as `extraordinary`), `figuratively` stresses `IH0 G Y UH1 R` where its stem
`figurative` and every other form stress the first syllable (of the 41 `-ly` words whose stress disagrees with a listed
stem, all others are real shifts of the secondary stress, as `necessarily` and `primarily`), `gravest` has the short
vowel `AE1` where the stem `grave` has `EY1` (of the 14 silent-e superlatives that disagree with the stem plus
`AH0 S T`, the others differ only in a reduced vowel or a dropped syllable, as `ablest`, `noblest` and `truest`), and
`immeasurable` has `AE2 B` where its sibling `measurable` has `AH0 B AH0 L` (of 562 `-able` and `-ible` words, 31 do not
end in `AH0 B AH0 L`, and only this one is a clear error among the four `-able` words with a stressed or a wrong vowel).
In the additions table, `erasure` (`IH0 R EY1 SH ER0`, the US /ɪˈreɪʃɚ/ of Cambridge US and Merriam-Webster with SH,
where the UK form has ZH; the model said `EH1 R AH0 S UH0 R`), `servitor` (`S ER1 V AH0 T ER0`, as `servitude`; the
model stressed the second syllable), `gibbous` (`G IH1 B AH0 S`, as `gibbon`) and `obelisk` (`AA1 B AH0 L IH2 S K`; the
model said `OW1 B AH0 L IH0 S K`, with the long vowel of *oboe*) are words the dictionary lacks and no suffix or prefix
rule gives. These rows are listed together here so that a reader does not mistake them for patterns; the forms of these
words (`espied`, `alchemists`, `obelisks`, `servitors`) are not rows, they follow the stems through the morphology.
**Key Methods**:

- **Parse(readings, overrides)**: builds the tables from text; throws `FormatException` naming the file and line for a
  wrong column count, a source that is none of the three kinds, a phone that is not ARPAbet, a repeated reading id, an
  override for an id with no row or a repeated override key
- **Default**: the tables embedded in the assembly, loaded once on first use under `Lazy<T>`
- **TryResolve(form, readingId, out pronunciation)**: an override for exactly this form and id first; the headword's
  pronunciation when the form is the lemma; the headword's pronunciation plus the ending when `TryInflect` says the form
  is a regular inflection of the lemma; otherwise `false` and a null pronunciation (a gap)
- **TryInflect(lemma, form, lemmaPronunciation)**: recognizes `-s`, `-es`, `-ies`, `-ed`, `-d`, `-ied` (with a doubled
  final consonant), `-ing` (silent `e` dropped, consonant doubled, `-ie` to `-ying`), `-er`, `-r`, `-est`, `-st` and
  `'s`, and appends the sound of the ending with `Morphology`
- **TryGetEntry**, **LemmaOf**, **Entries**, **OverrideCount**: access for the phonemizer, the tests and the tools

**Review of the table.** The first authoring pass changed 93 of the 395 mechanically proposed rows; an independent
second pass read all 859 resolved spelling and reading pairs against the reading descriptions and changed 2 rows. The
tools command `propose-readings --check` verifies the table against the inventory, every `cmu#N` row against the lexicon
and the gap list against the committed one, which is empty.

**Error Handling**: a malformed embedded table is a defective build (`FormatException` through the loader, cached by the
`Lazy<T>`); `TryResolve` returns `false` for any pair it cannot explain and throws only `ArgumentNullException` for a
null argument.

**Dependencies**: `Morphology` (endings), `Phone`/`Pronunciation`, and the framework.

**Callers**: `WordPronouncer` (a reading annotation), the tests and the tools.
