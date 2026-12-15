## PhonemizerSubsystem Design

![PhonemizerSubsystem Structure](PhonemesEnPhonemizerSubsystemView.svg)

### Overview

The SpeechPhonemesEn PhonemizerSubsystem turns the text of one speech segment, with or without the annotations of the
English text analysis, into a stream of items: words with ARPAbet pronunciations and their provenance, punctuation, and
tokens it cannot pronounce. It is the public face of the package. It knows nothing of voices; the RenderingSubsystem
turns its result into a phoneme string. It contains the following units:

- **EnglishPhonemizer**: the public entry point, with the public result types `PhonemizedText`, `PhonemizedItem`,
  `PhonemizedItemKind` and `PronunciationSource`; it drives the other units
- **WordTokenizer**: the spoken text (the text with its replacements applied, `SpokenText`), the index of the reading,
  pronunciation and part-of-speech annotations (`AnnotationIndex`) and the tokenizer that cuts the spoken text into
  tokens
- **WordPronouncer**: the pronunciation of one word by the priority list, with the rules for compounds, diacritics and
  prefixes

### Interfaces

The subsystem exposes five public types in the `DemaConsulting.Speech.Phonemes.En.PhonemizerSubsystem` namespace:
`EnglishPhonemizer` with a public parameterless constructor, `Phonemize(text)` and `Phonemize(text, annotations)`;
`PhonemizedText` (`Items`, `OovWords`, `UnsupportedTokens`); `PhonemizedItem` (`Kind`, `Text`, `Phones`, `Arpabet`,
`Source`, `FromReading`, `Oov`, `ReadingId`, `IpaOverride`); and the two enumerations `PhonemizedItemKind` (`Word`,
`Punctuation`, `Unsupported`) and `PronunciationSource` (`None`, `Override`, `Reading`, `Lexicon`, `Morphology`,
`Spelled`, `Digits`, `LetterToSound`; the order of the first five and the last is the priority). Everything else (the
tokenizer, the spoken text, the annotation index, the pronouncer and the internal phone-based members of the items) is
internal.

It consumes `SegmentAnnotation` of the Speech library and `TextEnAnnotations` of SpeechTextEn (the typed readers of the
`en.reading` and `en.pron` values), the `CmuLexicon`, `ReadingPronunciations` and `Morphology` of the LexiconSubsystem
and `LetterToSound` of the LetterToSoundSubsystem.

### Design

**Flow.** `Phonemize` builds the `SpokenText` and the `AnnotationIndex`, tokenizes the spoken text, and turns each token
into items in order: punctuation and unsupported runs become items without sound, a digit run becomes one item per digit
(spoken as the dictionary's digit word), a spelled letter becomes its letter name (`Spelled`), a clitic is joined to the
word before it when that word ends where the clitic starts (`I` + `'s` of a spelled `FBI's`), and a word token is
pronounced as described below. The result lists each out-of-vocabulary word once and each unsupported token once.

**Annotations are anchored to original text.** The text analysis never rewrites text: `en.norm` and `en.spell` give the
spoken replacement of a span, and `en.reading` and `en.pron` annotate a word of the original. `SpokenText` therefore
builds the spoken string itself and remembers, for every spoken character, where it came from in the original (or that a
replacement introduced it) and whether it belongs to a spelled replacement. It also remembers the end of the original
span each character stands for. A reading or pronunciation annotation applies to a word token that starts with unchanged
original text, and covers either the whole original span of the token or only its unchanged headword (the `record` of
`record's`, also when the text analysis normalized the typographic apostrophe of `record’s`, which makes the apostrophe
replacement text); the ending that follows the headword must be a bare plural-possessive apostrophe or a clitic, which
`Morphology` attaches (for an IPA override the same sound rules in IPA), otherwise the annotation does not describe the
token. A token that starts with replacement text is pronounced as plain text, and an override beats a reading of the
same headword. Overlapping replacements cannot both apply (the earlier wins), and an annotation that is out of range,
empty of value or malformed is not indexed and the text is spoken as usual.

**Tokens.** At each position the tokenizer tries, in order: skip whitespace and the audio-tag placeholder (U+FFFC); a
letter of a spelled replacement is a token of its own; a run of ASCII digits; a run of Latin letters (ASCII, the Latin-1
and Latin Extended blocks and the presentation ligatures `ﬀ` to `ﬆ`, so `ﬁre` is one word), which may contain inner
apostrophes and hyphens and may take a trailing apostrophe after `s` (the plural possessive `dogs'`) or when the lexicon
lists the word with one (the dropped-g headwords, which end in `in'`), except that a hyphen whose neighbors on both
sides are replacement text (the hyphen between the digit groups of `555-0147`, each read by the text analysis on its
own) ends the word and is a punctuation token, a pause between the groups; a leading apostrophe belongs to a word only
when the lexicon lists it so (`'tis`, `'cause`) and otherwise is a quote mark; a contraction ending directly after a
word that a replacement boundary cut off is a clitic; the marks `. , ; : ! ? … — – - ( ) [ ] { } " “ ” ‘ ’ ' « »` are
punctuation, a run of one mark being one token; anything else (an emoji, a character of another script, `#`) is an
unsupported run.

**Mixed-case words.** A word token whose own pronunciation is the letter-to-sound guess (so not a dictionary word, not
derived, not overridden and not read by a reading) and that is written in mixed case, with a lower-case letter directly
before a capital (`DocPilot`, `PowerShell`, `OneDrive`, `ChatGPT`, `macOS`, `eBooks`), is cut at those boundaries by
`WordPronouncer.SplitMixedCase` and becomes one item per part: the words as dictionary words (each with its own stress,
so `Doc` and `Pilot`, not one run-together word), the letter name of a single lower-case first letter and the letter
names of a closing run of capitals (`Chat G P T`). A possessive or contraction ending goes on the last part. The text
analysis leaves a mixed-case word as it is (only its abbreviation and initialism tables act on a token), so the
dictionary decides here; a word that is known as a whole (`GitHub`, `YouTube`, `iPhone`, `McDonald`), a particle of a
name (`DeShawn`, `LeBron`), the prefix `Mac` and a word with a part the model would guess (`TikTok`) are not split.
Items of a split word carry no part of speech.

**Pronouncing a word.** `WordPronouncer` folds the word (lower case, straight apostrophes, diacritics removed, a
typographic ligature spelled out by the compatibility decomposition (`ﬁ` as `fi`) and a Latin letter without a
decomposition transliterated: `æ` `ae`, `œ` `oe`, `ø` `o`, `ł` `l`, `đ` and `ð` `d`, `þ` `th`, `ı` `i`, `ħ` `h`, `ŧ`
`t`, `ŋ` `ng`, `ß` `ss`; a character that cannot be folded to the Latin alphabet makes the word unpronounceable) and
tries the sources in priority order: the reading, when the reading table resolves the spelling under the requested id;
the reviewed correction of a wrong dictionary entry; the first variant of the dictionary entry (for the comparative of
an adjective in `ng` the variant with the velar stop first, since the dictionary lists `stronger` also without it); the
morphology derivation from a known stem; a productive prefix
(`counter under super inter multi semi anti over non out sub dis mis pre un re`) with a known or derivable remainder of
at least four letters, so that a real word that merely begins like a prefix is never split; and the letter-to-sound
model, which marks the item out of vocabulary. A host override is handled by the phonemizer before the pronouncer is
asked, because it replaces the word entirely: an ARPAbet override is parsed (a text without a stress digit gives its
first vowel primary stress, so the word is not spoken flat) and an IPA override is carried on the item together with the
word's normal pronunciation, which a renderer speaks when its voice cannot represent the IPA. An override that cannot be
parsed falls back to the plain word.

**Hyphenated compounds.** The closed spelling of the dictionary is used only when a part is not a word of its own
(`wi-fi` is `wifi`); otherwise the sounds are those of the parts and the stress is that of one compound word: the first
primary stress is kept and a later primary stress becomes a secondary one (`well-known` is `W EH1 L N OW2 N`,
`battle-field` is `B AE1 T AH0 L F IY2 L D`; a voice that reads two primary stresses in one written word pauses between
them, which is how *battle-field* was heard as *battle ... field*). When the dictionary lists the closed spelling with
exactly the same sounds, its stress pattern is the word's, wherever its primary stress falls (`cooperate`, `nonfiction`;
not when the first element is a single letter: `e-mail`). A single letter as the first element is spoken by its letter
name, so `A-list` is `EY1 L IH2 S T` and not the article's `AH0 L IH1 S T` (only `a` changes; `B-movie`, `T-shirt` and
`X-ray` are as they were; the archaic `a-hunting`, `a-ha` and the French `à-la-carte` keep the article). A French phrase
written `X-à-Y` with the accented `à` (`tête-à-tête`, `vis-à-vis`, `pied-à-terre`) is stressed on its last element
(`T EH2 T AH0 T EH1 T`), as French phrases are; the written accent decides, so `up-a-tree` and `tete-a-tete` keep the
stress on the first element. A productive prefix (`re pre un dis mis non anti semi inter ex de`, those whose root keeps
the primary stress in the dictionary) has the sound and the weak stress of a prefix and the root keeps its primary
stress (`re-enter`, `ex-wife`). A small function word in a later part (`of the in to for and or on at by as a an`) is
unstressed, `to` as `T AH0` and `of` as `AH2 V`. The item records where each element after the first starts, so that the
Piper renderer writes a secondary stress of a compound even next to the primary one, which a single word's stress-clash
rule would drop, and applies its vowel-before-`r` rules inside one element only (`free-range`, `tea-room` and
`blue-ribbon` keep their long vowels).

**Reviewed corrections.** The dictionary is the only source of pronunciations, so a wrong entry is spoken wrong for
good: it lists *nobly* as `N AA1 B L IY0` (the vowel of *knobbly*), *animating* with a final G sound and *mic* as the
name *Mick* (`M IH1 K`), *vehicle* with an `h` first (`V IY1 HH IH0 K AH0 L`) and the name *Zhu* with a voiced fricative
(`ZH UW1`) and *tsunami* with the audible *t* first (`T S UW0 N AA1 M IY0`, where the owner prefers the *s* form that
American speech usually says, the dictionary's own second variant). Eleven more are narrow, single-entry corrections
that no rule explains, each an isolated error found by a listener's flag and then checked against the dictionary's own
forms: *legit* and *alchemist* list the wrong variant first (the name `L EH1 JH IH0 T`, the `CH` of `AE1 L CH AH0 ...`),
*segue* lists `S EH1 G` first (the first syllable only, which the voice said as "seg"; the second variant
`S EH1 G W EY0` is the word, and *segues*, *segued* and *segueing* follow the stem), *Matisse* and its possessive are
`M AE1 T IY0 S` where the French painter's name is ma-TEES (`M AA0 T IY1 S`), *espy* is listed as the name
(`EH1 S P IY0`; the verb is `IH0 S P AY1`), *evacuate* lacks the glide that *evacuated*, *evacuating*, *evacuation* and
*evacuee* have, *figuratively* stresses its second syllable unlike *figurative*, *gravest* has the short vowel of a stem
that has the long one (it is the only silent-e superlative of the dictionary whose stem vowel disagrees), and
*immeasurable* has `AE2 B` where *measurable* has `AH0 B AH0 L`. `data/phonemes-en/lexicon-corrections.tsv` holds the
few reviewed corrections (a lower-case word, the pronunciation, the reason), embedded by link and consulted by the word
pronouncer before the dictionary; the dictionary image and its pins stay untouched. The phonemizer's test over every
word of the dictionary proves that these rows are the only words that are not pronounced as the dictionary lists them.
`data/phonemes-en/lexicon-additions.tsv` holds, in the same format, the few reviewed additions of words the dictionary
lacks (`agave`, `aquiver`, `papyrus` and `besmirch`, the verb form `mic'd`, the acronyms read as words `vtol` and
`evtol`, the Latin plurals `papyri`, `succubi` and `incubi`, and the plural of the name `zhu`; and the seven narrow,
single-word additions `erasure`, `servitor`, `gibbous`, `obelisk`, `duvet` (the US doo-VAY; the model said doo-VET),
`qwerty` (KWER-tee; the model dropped the w sound) and `bas` (the French word of *bas-relief* without its s: without a
row the morphology read it as the plural of *ba*, the letter names), which no suffix or prefix rule gives), consulted
after the dictionary. Batch 122 adds four corrections, `doorknob` and `doorknobs` (the dictionary lists the vowel of
*do*; every other word that begins with *door* has the vowel of *door*, except two names of other languages) and
`router` and `routers` (the dictionary lists the British vowel of *too* first and the American vowel of *cow* second, as
its own *routing* does; the second variant is taken, a dialect pair of one word and not a rule) and `copilot`,
`copilots`, `costar` and `costars` (the dictionary lists no stress on the vowel of the second element, so the voice ran
the two elements together; an audit of its `co` compounds found only these two; the secondary stress is added), and the
additions `dodecahedron`, `icosahedron` and `hexahedron` (the Platonic solids that the dictionary lacks beside its
tetrahedron and octahedron: a closed family), `wendigo` and `readme` (the imperative *read me*, whose present tense a
part-by-part reading would not give), and the six words of the proofreader flags of 2026-12-14 (`cerebrospinal`,
`cerebrum`, `choroid`, `cognitohazard`, `genomic` and `krylon`, each a narrow, single-entry row whose letter-to-sound
guess was heard wrong); a general splitter for unlisted compounds was considered and not adopted, because
none of these words needs one. The other forms of a corrected or added word are not rows: the morphology and the prefix
rule read the corrections and the additions as stems, in the order of a word on its own, so `espied`, `alchemists`,
`obelisks`, `servitors`, `mics`, `besmirched`, `segues` and `duvets` follow their stems (see *Morphology Design*), while
a listed word is never derived.

**Words the dictionary lacks.** Before the letter-to-sound model, a word not written with a capital is tried as a
British spelling of a dictionary word (`manoeuvring` as `maneuvering`), then as the prefix `co` and a known word of four
or more letters (`codriver`, `cowriter`, `cosigner`: `K OW` and the word, the prefix secondary before a root that keeps
its stress and primary before a short stressed root), and a word written with a capital that ends in `-mouth` as an
English place name with the reduced `M AH0 TH` (`Rhinemouth`); see *WordPronouncer Design*.

**Part of speech.** The phonemizer keeps the tag the text analysis gave each word (`en.upos`, on the word's exact
original span) on its item (`PhonemizedItem.PartOfSpeech`, internal), so a renderer can tell the noun *will* from the
auxiliary and keep it stressed (see *WeakForms Design*). A word that was replaced or carries a clitic has no tag.

**Error handling.** A null text throws `ArgumentNullException`; no other input throws. A reading that cannot be applied
to its word is not an error: the word keeps its default pronunciation and the item records the requested id with
`FromReading` false.
