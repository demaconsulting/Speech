## RenderingSubsystem Design

![RenderingSubsystem Structure](PhonemesEnRenderingSubsystemView.svg)

### Overview

The SpeechPhonemesEn RenderingSubsystem turns a `PhonemizedText` into the phoneme string that a voice model reads. The
two supported voices were trained on text from different phonemizers, so the same phones are written differently: the
Piper voice reads the espeak-style IPA of the espeak-ng `en-us` voice, and Kokoro reads the symbol set of the misaki
phonemizer. The subsystem knows the sound conventions of each and nothing of text, annotations or inference. It contains
the following units:

- **EspeakIpaRenderer**: the public renderer for the Piper voice, with its profile enumeration `EspeakIpaProfile`, the
  ARPAbet to IPA table and the word-sound rules (`EspeakWordRules`)
- **MisakiRenderer**: the public renderer for Kokoro, with `MisakiProfile`, the ARPAbet to misaki table and its
  word-sound rules (`MisakiWordRules`)
- **WeakForms**: the table of the small function words that are unstressed in running speech, with their reduced forms
- **PhonemeStream**: the layout both renderers share, the splitter that cuts a long text into parts of a bounded size,
  the word-shape helpers (`WordShape`) that the sound rules of both renderers use, and the translation and validation of
  host IPA overrides against the two voices' symbol tables (`IpaSymbols`)

### Interfaces

The subsystem exposes four public types in the `DemaConsulting.Speech.Phonemes.En.RenderingSubsystem` namespace:
`EspeakIpaRenderer(EspeakIpaProfile profile = EnUs, bool useWeakForms = true)` and
`MisakiRenderer(MisakiProfile profile = Us, bool useWeakForms = false)`, each with `Render(PhonemizedText)` and
`RenderParts(PhonemizedText, maxSymbols)`, and the two profile enumerations, which each have the one value `EnUs` or
`Us` and exist as a seam for a later British profile. The renderers are immutable and thread-safe. Everything else is
internal; the item-level rendering (`RenderItems`), the per-pronunciation rendering used by the coverage tests and the
tables are visible only to the tools and tests through `InternalsVisibleTo`.

The subsystem consumes the result types of the PhonemizerSubsystem and the phone types of the LexiconSubsystem.

### Design

**Symbol sets.** The Piper voice's `phoneme_id_map` has 159 symbols and Kokoro's vocabulary 115; a symbol outside them
is dropped or fails at inference. Both tables are authored from phonetics and from the symbol inventories, and the
coverage tests prove that no pronunciation of the dictionary, no phone in any neighborhood of two phones, no conversion
of the letter-to-sound model and no weak form renders to a symbol outside the voice's table. The two inventories used by
the tests are the real ones: a trimmed copy of the voice's configuration (CC BY 4.0, attributed in the file) and
Kokoro's own tokenizer file.

**Piper (espeak-style) rules.** The textbook ARPAbet to IPA mapping, with the stress mark before the vowel it belongs
to, one symbol per sound (`tʃ`, `oʊ`, `ɜː`), the flap `ɾ` for a `t` between a vowel or `r` and a reduced unstressed
vowel (a final `-y` that the dictionary stresses secondarily counts as unstressed: *ability*, *identity*; a `t` before
an unstressed `AH` or `IH` and an `n`, a syllabic `n`, stays a plain `t`: *tightening*, *button*, *written*, because a
flap and a schwa before the `n` is heard as an extra syllable (*tightening* as *tighter* plus a suffix) and both
reference engines write a glottal stop or a plain `t`; a `t` before an unstressed full vowel, `AA`, `AE`, `AO`, `AW`,
`AY`, `EH`, `OY` or `UH`, also stays a plain `t`: the dictionary writes the secondary stress of such a syllable as
unstressed, as in *orangutan* (`AO0 R AE1 NG AH0 T AE0 N`, which a flap made sound like it had a `d`), *cortex*,
*vortex*, *portent* and *futon*, and both reference engines write a plain `t` there; the flap stays before `AH`, `IH`,
`ER`, `IY`, `OW`, `UW` and `EY`: *butter*, *city*, *Saturday*, *auto*, *quality*, *party*), `ŋ` before `k` or `g` of the
same compound element (`vine-clad` keeps its `n`), a linking `ɹ` after a word-final `ɚ` or `ɜː` before a vowel-initial
word, the unstressed `AH0`, `IH0` and `IY0` by environment (`ᵻ` for `-ed` after `t` or `d` and `-es` after a sibilant,
`ɐ` word-initially, `ɛ` for `ex-` and `en-`, `ɪ` for `-ing`, `-ic`, `-age`; an `IY0` after a consonant and before a
consonant and the primary stress, the end of a prefix or of the first element of a compound, is lax, `ᵻ` after `r` and
`ɪ` otherwise: `sˌɛmɪsˈɜːkəl`, `mˌʌltɪkˈʌlɚd`, because the voice reads the tense `i` as the end of a word and pauses
after it inside one), `ɔ` before `ŋ f θ s`, the secondary stress dropped next to the primary and on a final `-y`, and
the numbers thirteen to nineteen (and only those; see below) stressed on the first syllable. Brackets and dashes become
a comma (a pause) because the voice has no symbol for them, quotation marks have no sound and are left out (a pause at
every scare quote would cut `to "leap" from` into `to, leap, from`), an ellipsis stays three dots, and the clause marks
`, ; : . ! ?` pass through; a clause mark right after a comma made from a bracket or dash replaces it, so two pause
marks never follow each other (`(033-D), requiring` gives `dˈiː, ɹᵻkwˈaɪɚɹɪŋ`, not `dˈiː,, ...`, and `(hereafter X1).`
ends in `.`, not `,.`), and the replaced piece is blank, so a long text is not split between the two. The vowels before
`r` follow the training engine (`IY` before `r` is the lax `ɪ`: `hˈɪɹ`; `AY` and `AW` before `r` take a schwa that
carries the `r`: `aɪɚ`, `aʊɚ`; `UW` before `r` is the short vowel of *cure*). A hyphenated compound has one primary
stress, on its first part, and a secondary stress on each later part, written even next to the primary one (`wˈɛlnˌoʊn`,
`bˈæɾəlfˌiːld`).

**Kokoro (misaki) rules.** The same textbook table in the misaki symbols (`A I O W Y ʧ ʤ ɜɹ əɹ`), the flap (the same
test as for Piper, so not before a syllabic `n` or an unreduced vowel), `ᵻ`, `ᵊ` for a final syllabic `l` after a
consonant or `m` and `n` after `t d s z p f`, an unstressed `IH0` as a schwa except before another vowel (the hiatus of
*beyond*, below) and in `-ing`, `-ic`, `-ive`, `-age` and `-ish`, an unstressed prefix `IY0` before the stress as a
schwa (a prefix: the first vowel of the word or after `R`, `D` or `B`, below) except before another vowel and in the
`P R IY0` that starts a word (below), no secondary stress right before the primary and none on a final `-y`, and the
numbers thirteen to nineteen with a full first vowel, a secondary stress on it and the primary stress on `-teen`
(below). Kokoro keeps its own quotation marks, brackets and ellipsis (`“ ” ( ) …`), writes a dash between spaces, and
keeps the stress only on the first part of a hyphenated compound or on the root after a prefix (the pronunciation
already carries one primary stress and secondary stresses on the other elements, so the renderer changes nothing; the
item's element starts say where each later element starts). A hyphen between two replaced digit groups (`555-0147`) is a
pause item: a dash for Kokoro, a comma for Piper, so the speaker pauses after the group as a person reading a phone
number does.

**The numbers thirteen to nineteen.** The dictionary writes these seven names inconsistently (*fifteen* and *sixteen*
have an unstressed first vowel `IH0`, *eighteen* an `EY0` or `EY1`, *fourteen* and *nineteen* two primary stresses, the
possessive and some plurals a secondary stress on `-teen`), and both voices read that as a defect: Kokoro reduced the
unstressed `IH0` to a schwa (*fifteenth* `fəftˈinθ`, heard as "fufteenth") and wrote two primary stresses; Piper reduced
it to `ᵻ` and left the ordinals and plurals on the dictionary stress (*fifteenth* `fᵻftˈiːnθ`). The renderers therefore
share one detector (`WordShape.IsTeenNumber`): one of the seven stems (the sounds before `-teen`, as base symbols and
whatever stress digit: `TH ER`, `F AO R`, `F IH F`, `S IH K S`, `S EH V AH N`, `EY`, `N AY N`) followed by `T`, a
stressed `IY` (the dictionary has `IY2` in
*seventeens* and *thirteen's*) and `N`, and then the end of the word (the cardinal), `TH` (the ordinal), `Z` (the plural
and the possessive) or `TH S` (the plural ordinal). The set of seven stems is closed because it is inherent in the names
of the numbers, and the ending decides the rest: *routine*, *canteen*, *fortini* and *fortino* are not matched, and
neither are *fifteener*, *fifteenfold*, *nineties* and the other tens. The shipped lexicon has exactly 25 matching
spellings (a test enumerates them). One pattern covers all forms in both renderers, and the vowel of the first syllable
is always the full vowel:

- **Kokoro** writes the first vowel full with a secondary stress and the vowel of `-teen` with the primary stress
  (*fifteen* `fˌɪftˈin`, *nineteen* `nˌIntˈin`, *eighteenth* `ˌAtˈinθ`, *fifteens* `fˌɪftˈinz`). The reference lexicon
  of misaki (the `us_gold` dictionary, measured locally, not committed) writes all seven cardinals and all seven
  ordinals this way, 14 of 14 entries; its plurals are not listed, and its *eighteenth* has a doubled `t`, which is not
  adopted. The `ˌ` right before the `ˈ` is deliberate here and is the one exception to the dropped secondary stress.
- **Piper** writes the primary stress on the first syllable with the full vowel, no stress on `-teen` (a secondary
  stress in *seventeen*, which has three syllables), in the cardinal and in the ordinal, plural and possessive alike
  (*fifteen* `fˈɪftiːn`, *fifteenth* `fˈɪftiːnθ`, *seventeenth* `sˈɛvəntˌiːnθ`, *sixteenths* `sˈɪkstiːnθs`). This is
  what the espeak-ng en-us voice writes, measured on a developer machine (espeak-ng is not installed in the build and no
  output is committed); the stem vowel of *fifteen* is treated as stressed when the vowel is chosen, so the unstressed
  `IH0` is the full `ɪ` and not `ᵻ`.

Out of scope: the attributive stress shift (*fifteen people*), and a hyphenated compound such as *fifteen-year-old*,
which is one item whose phones end in another element (Kokoro passes no element starts to its rules, so its first
element keeps the reduced vowel, a known limit). The shared detector replaced the Piper-only one; the Kokoro and Piper
renderings of the other words did not change (measured by rendering every dictionary pronunciation before and after:
only the 25 matched spellings are affected: all 25 change in Kokoro and 19 of them in Piper, where six already had the
target form).

**The unstressed `IY0` in Kokoro.** An unstressed `IY0` before the primary stress was always a schwa (*re-*, *de-*). It
is now the tense `i` in two places: before another vowel (the hiatus of *create* `kɹiˈAt`, *react*, *physiology*
`fˌɪziˈɑləʤi`, *radiation*, *geography*, *reanimating*, *reorientation*, *deodorant*, *curiosity*, *piano*), and in the
`P R IY0` that starts a word before a consonant (*preheat*, *prepare*, *pretend*, *present* as a verb, *pre-digestion*
`pɹidIʤˈɛsʧən`). In the lexicon of the reference engine (misaki, measured locally, not committed) an unstressed `IY0`
directly before a vowel is the tense `i` in 107 of the 114 words that have one before the stress, and the initial `pre-`
before a consonant in 51 of 60; before a consonant in *re-*, *de-* and *be-* the lexicon is mixed (192 `i` and 121
schwa, 26 and 12, 0 and 7), so those keep the schwa (*relate*, *rebuild*, *deny*, *begin*). Over the 36,329 dictionary
words that the lexicon lists the first rule agrees with it for 226 more words and for none fewer, both together for 273
more and 8 fewer (*precarious*, *precession*, *preclinical*, *preservative*, *preserver*, *pretender*, *pretoria*,
*praetorian*); widening the second rule to every initial `IY0` gained 99 words net but made 134 worse, so it was not
adopted. The Piper renderer is unchanged: it writes the lax `ɪ` there, never a schwa, which is what espeak-ng itself
writes (*physiology* `fˌɪzɪˈɑːlɪdʒi`).

**The unstressed `IY0` that is not a prefix, in Kokoro.** The schwa for an unstressed `IY0` before the primary stress is
only right for a prefix (*re-*, *de-*, *be-*), which is the first vowel of its word or has `R`, `D` or `B` in front of
it. The `i` at the end of a later syllable (*anymore* `EH1 N IY0 M AO2 R`, *antibiotic*, *minicomputer*) was a schwa as
well and heard as another vowel (`ˌɛnəmˈɔɹ`). It is now the tense `i` (`ˌɛnimˈɔɹ`): the rule is the schwa
when the `IY0` is the word's first vowel or follows `R`, `D` or `B`, else `i`. Rendering every dictionary pronunciation
before and after changes 289 words in Kokoro (26 *anti-*, 51 combining forms, 212 names and others; every change a
schwa that became an `i`) and none in Piper or ARPAbet; words with the prefix in the second position keep the schwa
(*unrestricted*, *unrefined*, *predetermined*, *prerecord*, *comprehend*). A first, wider rule (the previous vowel
unstressed and the onset `R`, `D` or `B`) changed those words and was rejected. The initialism *BBC* keeps its schwa (a
known residual: its second letter reads as the prefix *be-*). Details and the measurement are in the evaluation record
(*Listening Fixes 12*, item 6).
**The unstressed `IH0` before a vowel in Kokoro.** An unstressed `IH0` was a schwa except in `-ing`, `-ic`, `-ive`,
`-age` and `-ish`, which is wrong directly before another vowel: *beyond* (`B IH0 AA1 N D`) was `bəˈɑnd`, a schwa
followed by the vowel of *bond*, which a listener heard as "bond". It is now the full lax `ɪ` there (`bɪˈɑnd`), the same
statement as for the unstressed `IY0` above. The dictionary writes the hiatus vowel as `IY0` almost everywhere, so the
rule reaches only seven words of the dictionary (eight pronunciations): *beyond*, *vitiate*, *snappiest*,
*semiautomatic* and three names (*Apia* and two more), measured by rendering every dictionary pronunciation before
and after the rule (no other word differs, and the Piper rendering, which wrote the lax `ɪ` already, is unchanged:
`bɪˈɑːnd`). The lax `ɪ` is the symbol the rest of the table uses for the unstressed `IH` (*-ing*, *-ic*); the tense
`i` of the `IY0` rule was not taken, because the vowel is the dictionary's `IH`. The reference lexicon of misaki is not
installed on every machine and the symbol was not compared with it.

**Weak forms.** In running speech the small function words are unstressed and often reduced, and the Piper voice was
trained on text where they are. About sixty words have a weak form in one of three classes: a reduced vowel (`the` is
`ðə`, before a vowel `ðɪ`), the full vowel without the stress mark (`and` is `ænd`) or the full form with a secondary
stress (`but`, `not`). A function word and the article after it are one group written without a space (`of the` is
`ʌvðə`; `of a` is the reduced `əvə`, because the word-initial `ɐ` joined after a full vowel makes the voice pause inside
the group). A word of the table that the text analysis tags as a noun or a proper noun (`my will`, `the can`), or `will`
and `can` tagged as a main verb, is a content word and keeps its dictionary form and stress in both renderers; the tag
reaches the renderers on the phonemized item. The Piper renderer applies the table by default and a caller can switch it
off; the espeak-style details (the flap of `it` and `at` before a vowel, `on the` with an unmarked `on`, `for the` as
`fɚðə`, the secondary stress of `made`, `make`, `which`, `what` and a few more) apply to Piper only. The Kokoro renderer
renders full forms by default (the renderer's own default), and a caller can ask for the weak forms, which agree better
with the reference phonemizer for function words; the Kokoro model package asks for them (see *SpeechOnnxKokoro
KokoroPhonemePipeline Design*, where the pipeline's `UseWeakForms` constant is `true`, so the weak-forms-off default
described here is the renderer's, not the one Kokoro speech uses). A word with a reduced form keeps its full dictionary
form right after a word whose readings differ only by the voicing of the final consonant (`close to`, `a house to`,
`the use of`; the set is derived from the reading table and the lexicon, see *WeakForms*), because the reduced vowel
blurs the `s` or `z` that tells the readings apart. A stranded `to`, `has` or `than` (a clause mark, a dash or a closing
mark follows, or the text ends) is spoken in its full dictionary form with its stress in both renderers
(`didn't even try to.` is `tɹˈI tˈu.`, not the reduced `tɹˈI tə.`, which the voice reads as "tuh"): the reduced vowel
alone is heard as another word. The rule acts on exactly these three words, the only ones of the table whose weak form
has a reduced vowel where the dictionary form has a full one and that can end a phrase (the articles and `an` need a
noun); the other words of the table (`of`, `at`, `for`, `from`, `can`, `was`, pronouns and auxiliaries) keep a full
vowel in the weak form and differ from the dictionary form only by the missing stress mark, so a stranded one is not
misheard and is left as it was, because stressing every stranded pronoun or auxiliary would move the prosody of the
whole text. In the Kokoro rendering a weak form that is a single bare full vowel (`I`) carries a secondary stress mark
(`ˌI`, as misaki writes it), because the model drops a lone unmarked diphthong symbol after a pause. In the Piper
rendering the first word of the rendered text, which is the first word of an utterance of the voice (the session speaks
every segment as its own text, and a part of a long text is another), keeps an unmarked full-vowel weak form but with a
secondary stress mark before its vowel (`He whispered` is `hˌiː wˈɪspɚd`), because the voice swallows an unmarked weak
form at the start of an utterance (`should`, `could`, `my` were recognized in none of 24 renderings and in 24, 19 and 16
with the mark); a reduced form, `the` and `for` are unchanged, and a word after a comma inside the text is not first.
The Kokoro model does not have this problem (its first words were recognized as often with and without the mark), so its
rendering is unchanged.

**Layout and parts.** Both renderers join the rendered pieces of the items with one space between words, a closing mark
attached to the word before and an opening mark attached to the word after (`PhonemeStream.Join`). `RenderParts` renders
each item on its own, splits the sequence between items so that every part fits `maxSymbols` Unicode scalar values (a
reserve of ten symbols is kept free for the edge effects of rendering a run, so a part never exceeds the limit), ends a
part at the best phrase boundary within the budget (after the last clause mark when the part holds a fifth of it, else
before a conjunction, else after a word that is not a function word, so a part is never cut between *of* and the word
after it), and
renders every part exactly as `Render` would render that stretch. The minimum limit is 16.

**Measured fidelity.** The agreement with the espeak-ng `en-us` voice and with misaki is measured on a developer machine
only, by the tools command `measure-oracle`, and recorded as aggregate numbers in
`docs/evaluation/phonemes-en/renderers.md`; no engine output is committed. The committed regression baselines are the
two golden corpora, the renderings of the 150 reviewed sentences with the model token ids.

**Error handling.** A null text throws `ArgumentNullException`, a part limit below 16 `ArgumentOutOfRangeException`, and
a profile that is not defined `ArgumentOutOfRangeException` at construction. A word that the host pronounced with an IPA
override is translated into the symbols of the voice (`IpaSymbols`) and, when the voice's table lacks one of its
symbols, replaced by the word's normal pronunciation rather than approximated, and an unsupported token renders to
nothing without an extra space.
