# Phonemes.En Renderers: Piper IPA and Kokoro Symbols

This is the committed record of how `DemaConsulting.Speech.Phonemes.En` turns the ARPAbet pronunciations of its
`PhonemizedText` into the phoneme strings the two voice models expect, and how close those strings are to the reference
engines the models were trained on. The numbers are in `renderers.tsv`; this document explains them. Only aggregate
numbers and phonetic class descriptions are recorded here: the output of the reference engines (espeak-ng and misaki)
is used on a developer machine to measure and is never committed, and neither engine's data or code was used to write
the mapping tables.

## Summary

- **Two renderers, both authored from phonetics.** `EspeakIpaRenderer` (profile `EspeakIpaProfile.EnUs`) writes the
  espeak-style IPA the Piper `en_US` voice reads: stress marks before the vowel, `ɜː`, `ɚ`, `ɑːɹ`, diphthongs as symbol
  pairs, the flap `ɾ`, the lax `ᵻ`, words separated by a space, clause punctuation passed through. `MisakiRenderer`
  (profile `MisakiProfile.Us`) writes Kokoro's misaki-style symbols: `A I O W Y` for the diphthongs, `ʧ ʤ`, `ɜɹ`/`əɹ`,
  `ᵊ`, `ɾ`, `ᵻ`, `ˈ ˌ` before the vowel. Out-of-the-box Piper uses the weak forms of about sixty function words
  (decision D11); Kokoro uses the full dictionary forms (an opt-in `useWeakForms` exists, see below).
- **100 percent vocabulary coverage.** Every one of the 133,971 dictionary pronunciations, every conversion of the
  out-of-vocabulary model for a sample of dictionary spellings and the golden words, every phone in every neighborhood
  of two other phones (69 x 69 x 69 sequences), and every weak form render to symbols inside the Piper
  `phoneme_id_map` (159 symbols) and Kokoro's vocabulary (115 symbols): `RenderingSubsystemTests` proves it on every
  target framework.
- **D5 gates (provisional, report then ratchet).** Piper against espeak-ng en-us on the 450-sentence tuning corpus:
  **word match 86.1 percent (gate 85), phoneme error rate 2.9 percent excluding stress (gate 8), primary stress
  agreement 95.4 percent (gate 90)**. Kokoro against misaki US: **phoneme error rate 4.9 percent with full forms (gate
  6)**, 2.0 percent with the opt-in weak forms. On text nobody tuned the rules on (60 fresh sentences, 3,000 further
  frequent words) the figures hold: Piper 89.5 percent word match, 2.4 percent PER, 98.1 percent primary stress
  agreement on the sentences, and 4.4 percent PER on isolated words; Kokoro 4.5 percent PER on the sentences and 2.8
  percent on the words. The one figure below its provisional gate is the **word match of isolated words** (78.9 percent
  tuned, 75.5 percent held out): it is not the gate's corpus (sentences) and its residual is the engine's
  spelling-driven vowel choice (see "Residual classes").
- **The gates are ratcheted, never loosened:** the figures above are the new floor (the first authored mapping scored
  61.6 percent word match and 9.7 percent PER for Piper, 6.6 percent PER for Kokoro; see "What the measurement
  changed"). The refinement pass after the first end-to-end audio (hyphenated compounds, a few function-word details)
  raised Piper from 88.1 to 89.4 percent word match on the tuned sentences (90.1 to 91.8 held out), lowered its PER from
  3.14 to 3.01 (2.58 to 2.47) and raised its primary stress agreement from 94.3 to 96.0 (97.1 to 98.1); Kokoro's
  held-out figures did not move, and its tuned-sentence PER moved by +0.01 point (4.88 to 4.89 with full forms, 1.99 to
  2.00 with weak forms) because three sentences of the corpus now reach the misaki engine as different spoken text (a
  URL, `10K`, `A1`). The later listening fixes (see "Listening Fixes") brought the Piper figures to 89.4 word match and
  95.9 primary stress, and the Kokoro full-form PER back to 4.88. The second round of listening fixes (see "Listening
  Fixes 2") lowered the Piper sentence word match to 86.1 (89.3 held out) by design, because the first word of every
  utterance now carries a secondary stress that espeak-ng does not write; the error rate, the primary stress agreement
  and every other figure are unchanged or slightly better. The third round (see "Listening Fixes 3") lowered the Piper
  error rate to 2.9 (2.4 held out) and, by design, the primary stress agreement on the tuning sentences to 95.4, because
  a hyphenated compound now has one primary stress where espeak-ng writes two.

## What Is Rendered

Both renderers work on the ARPAbet phones of each item. A word with an IPA override is translated into the voice's
symbols (the diphthongs and affricates of the espeak-style IPA become Kokoro's single letters, `ɝ` becomes `ɜː` for
Piper and `ɜɹ` for Kokoro) and checked against the voice's symbol table; an override with a symbol the voice does not
have is not approximated, the word's normal pronunciation is rendered instead. An ARPAbet override renders exactly like
the dictionary word with the same phones. An unsupported token renders to nothing, and a punctuation item is rendered as
the model's own symbol or dropped.

**Piper (`EspeakIpaRenderer`).** The basic table is the textbook correspondence between ARPAbet and General American IPA
(`tʃ dʒ θ ð ʃ ʒ ŋ ɹ`, `oʊ aɪ aʊ eɪ ɔɪ`, `ɑː ɔː ɜː iː uː`, `ɛ ɪ ʊ ʌ æ`, `ɚ` for unstressed `ER`). The rules on top, each
a statement about phone classes and positions:

- The stress mark (`ˈ`, `ˌ`) stands directly before the vowel.
- A secondary stress next to the primary one is not realized (stress clash); a secondary stress on a final `-y` is not
  realized; only the seven numbers thirteen to nineteen, as cardinal, ordinal, plural and possessive, are stressed on
  the first syllable with the full vowel (`fˈɪftiːn`, `fˈɪftiːnθ`; `-teen` has no stress, a secondary one in
  `seventeen`), as the espeak-ng en-us voice writes them (words that merely end in the sounds of `-teen`, such as
  `routine` and `canteen`, keep the stress of their dictionary pronunciation; *Listening Fixes 13*).
- A `t` between a vowel (or the `r` after it) and an unstressed vowel is a flap `ɾ`, except before an unstressed vowel
  and `n` (`tightening`, `button`, `written`: *Listening Fixes 8*) and before an unreduced vowel that the dictionary
  writes as unstressed (`orangutan`, `cortex`, `futon`: *Listening Fixes 10*); `n` before `k` or `g` is `ŋ`.
- An `r`-colored vowel before another vowel gets a linking `ɹ` (also across a word boundary: `ɚ` or `ɜː` before a
  vowel-initial word); `ʊɹ` before a vowel is doubled.
- The unstressed short vowels: the lax `ᵻ` for the endings `-ed` and `-es`, the open `ɐ` for a word-initial `AH0`, the
  `ɛ` of `ex-`/`en-`, `ɪ` for `-ing`, `-ic`, `-age` and after the stress before some consonants, `ə` otherwise.
- `ɔ` (short) before `ŋ f θ s`.
- Weak forms (see below).

**Kokoro (`MisakiRenderer`).** The same textbook table with Kokoro's symbols, and the rules the misaki output shows: the
flap, the lax `ᵻ` of `-ed`/`-es`, the superscript schwa `ᵊ` for a syllabic `l` at the end of a word after a consonant
and for a syllabic `n` after `t d s z p f`, a plain schwa for a reduced `i` except before `ŋ` and in
`-ic`/`-ive`/`-age`/`-ish`, a schwa for an unstressed prefix `IY0` before a consonant (re-, de-, be-, as the first vowel
of a word or after `R`, `D` or `B`; every other unstressed `IY` before the stress is the tense `i`, *Listening Fixes
12*; but the tense `i` before another vowel and in an initial pre-, *Listening Fixes 10*; an unstressed `IH` before
another vowel is the lax `ɪ`, *Listening Fixes 11*), and no secondary stress right before the primary stress. The seven
numbers thirteen to nineteen, as cardinal, ordinal, plural and possessive, have the first vowel full with a secondary
stress and `-teen` with the primary stress (`fˌɪftˈin`, `nˌIntˈinθ`), as the misaki gold lexicon writes all 14 cardinals
and ordinals (14 of 14; *Listening Fixes 13*).

**Layout.** One space between words; a closing mark (`, ; : . ! ?`, `)`) attaches to the word before it; Kokoro's
opening marks (`“`, `(`) attach to the word after them and its dash stands between spaces. Piper has no symbol for
brackets and dashes and pauses with a comma instead (never two pause marks in a row); quotation marks have no
sound and are left out. An ellipsis is
three dots for Piper and `…` for Kokoro.

**Weak forms (D11).** About sixty function words are rendered as running speech says them. The authored table has three
classes, which the measurement below decided: (a) the articles and the particle `to` (reduced vowel: `ðə`, `ɐ`, `tə`,
and `ðɪ`/`tʊ` before a vowel); (b) most conjunctions, prepositions, auxiliaries and pronouns, which keep their full
vowel but lose the stress mark (`ænd`, `ʌv`, `wʌz`, `hiː`); (c) a short list of words that keep their dictionary form
with a secondary instead of a primary stress (`but`, `not`, `how`, `so`, `up`, `us`, `them`, `over`, ...). A few short
function words followed by the article form one group without a space (`of the`, `in the`, `with the`, `for the`,
`was a`). Piper's profile adds a few details of its own training text (see "Refinement After the First End-to-End
Audio"): the flap of `it` and `at` before a vowel, `on the` without a mark, and a secondary stress for `made`, `put`,
`which`, `what`, `between` and a few more. A function word whose weak form has a reduced vowel where the dictionary
form has a full one (`to`, `has`, `than`) keeps its full form, with its stress, when it is stranded before a clause
mark, a dash, a closing mark or the end of the text (`didn't even try to.`; *Listening Fixes 11*, item 1).

Kokoro's default is the full dictionary form (owner decision). The measurement shows that the reference text of Kokoro
treats function words exactly like the Piper text does (unstressed or demoted), so
`MisakiRenderer(profile, useWeakForms: true)` applies the same table converted to misaki symbols; it is off by default
and is the recommended setting if the listening test prefers it (see the figures).

## Method

**Clean room.** The mapping tables were authored from phonetics, from the Piper voice's own `phoneme_id_map` and from
the character vocabulary of Kokoro's `tokenizer.json`. The two reference engines were installed on the developer machine
outside the repository only after the first tables existed, purely as measurement oracles. A rule was changed only when
the measurement showed a class of disagreement, and each rule is stated as a phonetic generality (see "What the
measurement changed"); no rule or table entry maps one word to the engine's string for that word, except the
function-word table, which is per word by nature and whose three classes were decided by the class statistics.

**Corpora.** Three corpora, all own-written or drawn from the repository's own data, deterministic:

- *Sentences, tuned:* the 150 reviewed sentences of `sentences-golden.tsv` (numbers, dates, abbreviations, heteronyms,
  unknown words) and 300 more own-written sentences (`data/phonemes-en/renderer-corpus.tsv`, CC0), 450 sentences and
  4,300 words, each run through the real text analysis and the phonemizer. The reference engines were given the spoken
  text of each sentence (the words after the normalization), so number and abbreviation handling does not count against
  a renderer.
- *Words, tuned:* the 3,000 most frequent dictionary words of the text-analysis training sentences (`measure-oracle`).
- *Held out:* 60 further own-written sentences (`data/phonemes-en/renderer-validation.tsv`) and the next 3,000 words of
  the frequency list. They were written and run once after the rules were frozen; no rule was changed after looking at
  them.

**Metrics** (`measure-oracle` of the tools project exports our renderings to the git-ignored `data/phonemes-en/work/`;
the comparison script lives outside the repository and is run with the local oracle virtual environment):

- *Word match:* the word strings are identical, stress marks included. Words are aligned by dynamic programming on their
  edit distance (the engines merge some word pairs, which then count as a mismatch of the second word).
- *Phoneme error rate excluding stress:* character-level edit distance (insertions, deletions, substitutions) between
  our word and the engine's word with the stress marks removed, summed over all aligned words and divided by the
  engine's length. The models read one symbol per character, so a character is the right unit.
- *Stress:* the stress marks are scored separately. A word's primary stress position is the index of the vowel group the
  primary mark stands before; *primary stress agreement* is the share of words with a primary stress in either string
  whose positions are equal; *signature agreement* compares all marks of all words; *secondary agreement* compares the
  secondary marks of the words that have one in either string.
- The reference engine for Piper was espeak-ng en-us (through its Python binding, language-switch flags removed,
  punctuation preserved) and for Kokoro misaki's US English G2P without its fallback.

## Results

All numbers are percent. The first pass of each pair is the corpus the rules were tuned on, the second the held-out one.
`Piper` words are rendered without the weak-form table (isolated words have no sentence stress).

| System and corpus | Words | Match | No stress | PER | Primary | Signature | Secondary |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Piper, 450 sentences | 4,279 | 86.07 | 91.35 | 2.93 | 95.39 | 93.18 | 53.08 |
| Piper, 60 held-out sentences | 636 | 89.47 | 92.77 | 2.40 | 98.10 | 95.60 | 55.74 |
| Piper, 3,000 words | 3,000 | 78.93 | 81.50 | 4.40 | 95.39 | 93.80 | 62.56 |
| Piper, 3,000 held-out words | 3,000 | 75.53 | 77.67 | 4.35 | 96.76 | 94.00 | 68.28 |
| Kokoro full, 450 sentences | 4,357 | 62.73 | 82.19 | 4.88 | 71.45 | 75.10 | 23.54 |
| Kokoro full, 60 held-out sentences | 659 | 64.80 | 83.16 | 4.50 | 72.17 | 76.33 | 21.62 |
| Kokoro full, 3,000 words | 2,990 | 81.34 | 86.09 | 2.91 | 94.81 | 91.27 | 48.47 |
| Kokoro full, 3,000 held-out words | 2,955 | 80.68 | 83.82 | 2.80 | 97.39 | 93.81 | 69.02 |
| Kokoro weak, 450 sentences | 4,357 | 86.21 | 93.09 | 2.00 | 94.14 | 91.53 | 45.34 |
| Kokoro weak, 60 held-out sentences | 659 | 89.23 | 94.84 | 1.43 | 96.59 | 93.47 | 48.19 |

Columns: words compared, word match (stress marks included), word match ignoring stress, phoneme error rate (PER)
excluding stress, primary stress agreement, stress signature agreement, secondary stress agreement.

**Gates.** Piper word match 86.1 (gate 85), PER 2.9 (gate 8), primary stress 95.4 (gate 90): met on the tuned corpus and
on the held-out sentences (89.5, 2.4, 98.1). Kokoro PER 4.9 with full forms and 2.0 with weak forms (gate 6): met. Not
met: Piper word match on isolated words (78.9 and 75.5 against 85); that metric is not the gate's corpus and is
dominated by the class "unstressed short vowel chosen by spelling" below. The stress agreement of Kokoro with full forms
(71 percent) is low only because of function words: with the weak forms it is 94 percent. The Piper word match on
sentences fell from 89.4 to 86.1 and its stress signature and secondary stress agreement fell with it, on purpose: see
"Listening Fixes 2". The third round (see "Listening Fixes 3") moved the Piper figures by less than a point: word match
86.12 to 86.07 on the tuned sentences (89.31 to 89.47 held out), PER 3.01 to 2.93 (2.47 to 2.40), primary stress 95.90
to 95.39 (98.10 held out, unchanged); Kokoro's figures did not move.

## What the Measurement Changed

The first authored tables (textbook mapping, stress mark before the vowel, flap after a stressed vowel, reduced vowels
`ə`/`ɪ`, a first sixty-word weak-form table with reduced vowels) scored: Piper 61.6 percent word match, 9.7 percent PER,
89.0 percent primary stress agreement on the sentences and 62.8 percent / 7.5 percent / 95.1 percent on the words;
Kokoro 6.6 percent PER and 71.4 percent stress agreement on the sentences, 5.7 percent PER on the words. The class
statistics then showed, in order of size, and each of these became a general rule:

1. **Unstressed short vowels** were the largest class for both engines. Piper's engine distinguishes `ɪ`, the lax `ᵻ`,
   `ə` and the open `ɐ` by environment: `ᵻ` in the endings `-ed` (after `t`/`d`) and `-es` (after a sibilant), `ɪ`
   before a final `ŋ` or `k`, `ɐ` at the start of a word, `ɛ` for `ex-`/`en-`. Kokoro's engine writes a schwa where the
   textbook has `ɪ` (prefixes, most unstressed positions) and keeps `ɪ` before `ŋ`, final `k`, `v`, `ʤ`, `ʃ`.
2. **The syllabic consonant mark `ᵊ`** (Kokoro): a quarter of the edits of the word pass. A rule for a final syllabic
   `l` after a consonant and for `n` after `t d s z p f` captures most of the class.
3. **Function words** (Piper, sentences): the engine's training text leaves most function words unstressed and keeps
   their full vowel; the first table reduced too many vowels. The three classes above came from this.
4. **Flapping** extends to a `t` after an unstressed vowel and after `r` (the first rule required a stressed vowel
   before).
5. **Secondary stress** is dropped next to the primary stress and on a final `-y` for Piper; Kokoro drops it only right
   before the primary stress.
6. **Linking `ɹ`** between an `r`-colored vowel and a following vowel-initial word (Piper).
7. **Smaller classes:** the shortened `ɔ` before `ŋ f θ s`; `ɚ` followed by a vowel; stress of the numbers thirteen to
   nineteen (Piper; all forms and a full first vowel since *Listening Fixes 13*, Kokoro too); `ʊɹ` doubling before a
   vowel; `un-` as `ʌ`; word groups such as `of the`.

## Refinement After the First End-to-End Audio

After real audio existed (the owner's listening packs and a speech-recognition round trip, see the summary), a second
measurement pass looked at the whole phoneme string of sentences against espeak-ng, not only word by word: separators,
punctuation, stress marks and compounds. On a pack of 133 own-written sentences the punctuation passes through at the
same positions in all 133 and the word separators agree in 130 (the three others are the groups below), so no
systematic problem of framing, pauses or word boundaries was found; 38 of the 133 whole strings were identical before
this pass and 42 are after it. The classes it did find were:

1. **Hyphenated compounds (Piper).** All 40 of 40 sentences of a forty-compound probe differed from espeak-ng, and the
   cause was general: the engine gives every content part of a compound its own primary stress, where the phonemizer
   demoted the later parts to secondary stress, and it used the dictionary's closed spelling (for example the entry for
   full-time, whose stress pattern is that of one word) when one was listed. A compound is now pronounced part by part,
   each part with its own stress; a closed dictionary spelling is used only when a part is not a word of its own
   (`wi-fi`, where `wi` and `fi` are not words); the small function words inside a compound are unstressed (`of` keeps
   its full vowel without a mark, `to` is reduced). 26 of the 40 probe sentences now agree exactly, the rest differ only
   in the spelling-driven vowels. The text-analysis item records where the second part starts, and the Kokoro renderer,
   whose reference stresses the first part of a compound, demotes the primary stresses after that point (as before).
2. **Function-word details (Piper only).** The espeak-style text flaps the final `t` of `it` and `at` before a vowel
   (3 of 3 each), leaves `on` unstressed in `on the` (14 of 14) and says `for the` as one group with
   the reduced vowel (7 of 7), and gives a secondary stress to `made`, `make`, `put`, `which`, `what`,
   `between`, `behind`, `beside`, `beneath`, `any` and `already` in all or nearly all of their occurrences in the
   corpus. These entries apply
   to the Piper renderer only; the misaki-based profile does not use them (misaki keeps the primary stress and the `t`).

Two candidate rules were measured and rejected because they made the figures worse: a reduced vowel for `for` before any
consonant (the engine keeps the full vowel of `for` there except in `for the`), and a medial `ɪ` for an unstressed `IY`
before a consonant (the engine writes `ɪ` in `everyone` but `i` in `twenty-one`).

The numbers above are after this pass: Piper word match 88.05 to 89.44, PER 3.14 to 3.01, primary stress agreement
94.34 to 95.98 on the 450 tuning sentences; 90.09 to 91.82, 2.58 to 2.47 and 97.05 to 98.10 on the 60 held-out ones.

### Listening Fixes

The owner's blinded listening led to four rule changes. They are general rules, not per-word entries, and they moved the
tuning-sentence figures only slightly (the held-out and word passes did not move):

1. **Full form after a voicing-alternating word.** A function word with a reduced form keeps its full dictionary form
   right after a word whose readings or dictionary variants differ only by the voicing of the final consonant (`close
   to`, `a house to`, `the use of`). The set of such words (about 50 spellings, among them `close`, `use`, `house`,
   `excuse`, `abuse`, `diffuse`) is derived at first use from the reading table and the lexicon, with the function
   words themselves left out. The rule fires in 9 of the 450 tuning sentences and changes the rendering in three of them
   (`use it`, `house on`, `house is`), where espeak-ng keeps the weak form, so Piper moved from 89.44 to 89.39 percent
   word match and from 95.98 to 95.90 percent primary stress agreement (three words of 4,279). This is the intended cost
   of the rule.
2. **A bare full vowel in a Kokoro weak form gets a secondary stress mark.** `I` is one symbol in the Kokoro
   vocabulary, and the model swallows the lone unmarked symbol after a pause (`Honestly, I couldn't`). Misaki writes
   it with a secondary stress mark, and so does the renderer now: Kokoro weak-form secondary stress agreement rose from
   41.73 to 45.34 percent and word match from 85.72 to 86.21 percent.
3. **Dictionary preference for the comparatives of `long`, `strong` and `young`.** The dictionary lists `stronger`
   twice, first without the `g` of the velar stop. The variant with it now comes first when the dictionary's own `-est`
   form of the same stem has it; derived superlatives after a stressed `ng` get the `g` too. Kokoro full-form error rate
   4.89 to 4.88 percent against misaki.
4. **A hyphen between two replaced digit groups is a pause.** The text analysis reads the groups of `555-0147` one by
   one and the phonemizer keeps the hyphen between them as a pause (a comma for Piper, a dash for Kokoro) instead of a
   compound joint. Espeak-ng has no pause there, so one tuning sentence of 450 has a different word count (same word
   count 94.89 to 94.67 percent of the sentences) with no change in the error rate. Later, this became the rule for
   telephone numbers only: the hyphen between the digit groups of any other identifier (`049-2`, `035-04`,
   `SCP-049-2`) is the spoken word *dash* (see the Text.En numeric design), not a pause.

### Listening Fixes 2

The second round of owner listening (Piper pack, sentences 14 to 30) found that the new path had fixed the old failures
and reported four more: `He` almost silent at the start of `He whispered, "We should leave ...`, `coffee` with a clipped
last vowel in `tea, coffee, or something stronger`, `recommends` with its first sound missing in `The committee's
report, released on Tuesday, recommends sweeping changes`, and in general the words right after a comma. A speech
recognizer (a weak streaming model of the time, since removed, so every number below counts as errors of a proxy,
not as listening) was run over
many renderings of each variant, because the voice draws noise and one rendering proves nothing. All sets use several
speakers and three draws per speaker; the words and counts are of the proxy's output.

**What the strings are.** For all three sentences the phoneme strings equal espeak-ng's for the same words
(`hiː wˈɪspɚd,`, `kˈɑːfi,` against `kˈɔfi,`, `ɹˌɛkəmˈɛndz` in both), so the cause is not a wrong phoneme but how the
voice speaks the start of an utterance. The session speaks every segment as its own text and the core chunker makes one
segment per clause, so the first word of each clause piece is the first word of an utterance; the phonemizer sees each
segment as a text start.

1. **The first word of an utterance (Piper).** Over 90 sentences that start with 50 different words (1,080 renderings, 4
   speakers) the proxy recognized the first word in 73.1 percent of the renderings with the weak forms as they were. An
   unmarked full-vowel weak form is often swallowed or heard as another word: `should` and `could` were recognized in
   none of 24 renderings each and `my` in none, `these` in 4, `can` in 9, `if` in 12, `it` in 15, `was` in 15, `will`
   in 17. The rule now: the first word of the rendered text (and of each part of a long text) keeps its full-vowel weak
   form but with a secondary stress mark before the vowel (`hˌiː`, `ʃˌʊd`, `ˌaɪ`; `AtTextStart`), the reduced forms
   (`ðə`, `ɐ`, `tə`), forms that have a mark already and `the` are unchanged, and a word after a comma inside the text
   is not first. With it the first word was recognized in 86.1 percent (`should` 21 of 24, `my` 17, `could` 14, `these`
   16, `if` 21, `was` 24, `will` 24) and the first word was lost (the transcript starts at the second word) in 39
   renderings instead of 56. One exception was measured and kept: `for` with any stress mark is heard as `war` or `or`
   (21 of 24 unmarked, 7 of 24 with `ˌ`; in a second set 31 of 48 unmarked against 6, 11 and 14 of 48 for `fˌɔːɹ`,
   `fˈɔːɹ` and `fɚ`), so it keeps `fɔːɹ`. The Kokoro model does not have the problem: over the same 90 sentences with
   three voices the first word was recognized in 97.8, 87.8 and 98.9 percent without the mark and in 98.9, 87.8 and 100
   percent with a secondary stress on it, so Kokoro's rendering is unchanged (its earlier `ˌI` rule stays; for the
   pronoun `I` it gives the same result as the new rule gives Piper). The words that start a text and have no stress
   mark at all in the Piper rendering are exactly the weak-form table's, so no other class is left unmarked. Cost
   against espeak-ng (which writes no mark there): 59 of the 150 golden sentences and about 140 of the 4,279 word pairs
   of the tuning sentences have a differing first word, so the word match fell from 89.39 to 86.12 percent (91.82 to
   89.31 held out), the stress signature agreement from 96.75 to 93.48 and the secondary stress agreement from 76.29 to
   54.49; the error rate excluding stress (3.01), the match excluding stress (91.14) and the primary stress agreement
   (95.90) did not move. The gate of 85 percent word match is still met, and the loss is the intended price of a first
   word that is heard.
2. **Final vowels and `coffee`.** The final unstressed vowel of the words in the two 3,000-word passes whose final vowel
   is `i` or `iː` agreed with espeak-ng in 93.1 percent of 175 words (95.4 percent of 194 held out) before this round
   and 95.3 percent of 171 (95.9 percent of 193) after it. The convention is espeak's own: `i` after the spellings `-y`,
   `-ey` and `-ie` (1,205 of 1,380, 405 of 439 and 143 of 157 words of a 2,932-word sample of the dictionary's `IY0`
   endings) and `iː` after most `-ee` (46 of the 49 whose final vowel is unstressed) but `kəmˈɪɾi` for `committee` and
   `kˈɔfi` for `coffee`; for Kokoro the misaki final `i` agrees in 1,099 of 1,120 comparable words. The differences that
   remained in the frequent words were the flap of `-ty` after an unstressed vowel (`ability`, `identity`, `reality`:
   the dictionary stresses the final `-y` secondarily, which the renderer already drops, but the flap test did not know
   it; now `ɐbˈɪlᵻɾi`, 12 of 175 to 8 of 171 and 9 of 194 to 8 of 193 differences, Kokoro likewise) and the weekday
   names (espeak-ng and misaki end them in `eɪ`, the dictionary lists that variant second: not changed, listed as a
   residual). `kˈɑːfi` against espeak's `kˈɔfi`: in a rendering of the clause piece `coffee,` on its own the proxy
   recognized our `kˈɑːfi` 23 of 24 times and espeak's string 0 of 24 (it lost the first sound), and `kˈɑːfiː`
   6 of 24; inside the sentence all variants were recognized 24 of 24. So the final vowel was not the cause and its
   convention was not changed; the cause was a one-word utterance (item 4).
3. **`recommends` and `released`.** The strings are espeak's. As clause pieces the proxy heard `recommends` as
   `a commends`, `I commence` or `at the men` in 11 of 15 renderings (and `released` as `the least`), inside the
   sentence in 2 of 15: the voice loses the first consonant of an utterance when the first syllable is unstressed or
   carries a secondary stress (34 words that start with a consonant and a secondary stress, 6 renderings each: 77.9
   percent recognized as written, 61.3 percent without the mark and 87.3 percent with a primary mark in its place). The
   primary mark is not espeak's convention and was not adopted; the cure is not to make such a word start an utterance
   (item 4).
4. **Clause pieces as utterances (the pattern).** Controlled experiment: 63 sentences with commas (60 of the renderer
   corpus plus the three listening sentences), 5 speakers, 3 draws, so 945 renderings and 11,475 words per variant; (a)
   the current chunking, each clause piece its own utterance, and (b) one utterance per sentence, the clause pieces
   joined, the comma passed through as a symbol (how the voice was trained). With the final renderer: word error rate of
   the proxy 6.78 percent for (a) and 6.63 for (b) (no significant difference: the paired difference over sentences is
   18 errors with a 95 percent bootstrap interval of -91 to +129); the first word of a clause after a comma was
   recognized in 90.6 percent of the renderings for (a) and 97.5 percent for (b) (87 fewer misses in (b), interval 39 to
   146), in every one of the five speakers (88.5 to 92.9 against 94.4 to 99.6); the first word of the sentence in 89.6
   and 86.9 percent (26 more misses in (b), interval -80 to +25, not significant: it is the cost of a longer utterance,
   mostly `the` and `a`). The clause pieces that variant (a) lost are the short ones and those that start with a
   consonant or a weak word: `clocks` (0 of 15 recognized against 15), `strawberries` (3 against 15), `small` (5 against
   15), `recommends` (4 against 13), `grilled` (4 against 12), `a` (54 of 75 against 74). Before the first-word rule the
   figures were 7.15 and 6.75 percent errors and 88.9 and 98.1 percent for the first word of a clause.

   **Decision: implemented for Piper.** The owner's three complaints are all in the class (b) fixes, the effect on the
   clause-initial word is large and significant in every speaker, and the effect on the total error rate is neutral to
   slightly positive, with a small possible cost for the first word of long sentences. The seam needed no change of the
   core: the model's `CapabilityProfile` (a public member of `ISynthesisModel`) wraps the library's default profile and
   joins the clause pieces (`PiperCapabilityProfile`, see *SpeechOnnxPiper Design*), within the core chunker's own
   200-character budget and with the engine's 256-symbol limit still cutting what is longer. The change is one line (the
   profile property) to revert. Kokoro's chunking was unchanged in this experiment; *Listening Fixes 8* later gave
   Kokoro the same joining.

Evidence is in the experiment sets kept outside the repository; none of the recognizer output or audio is committed. The
Phonemes.En goldens changed in 59 lines of the Piper golden (the first word of the sentence, in every case); the Piper
pipeline golden changed in 23 rows (the same first-word marks, and the sentences with commas now one utterance each).
The Kokoro goldens did not change.

### Listening Fixes 3

The third round of owner listening (the Gettysburg Address, Piper LibriTTS-R, speaker 0) flagged four sentences:
*battle-field* heard as *battle ... field*, *for those who here gave* heard as *who he gave*, *so nobly advanced* heard
as *so knobbly*, and *the last full measure of ... devotion* with a pause. The causes were general, and each was found
in the code and not in the voice:

1. **A compound with two primary stresses.** Every part of a hyphenated compound was given its own primary stress
   (`bˈæɾəlfˈiːld`; espeak-ng writes the same two marks), and the voice reads two primary stresses in one written word
   as two stressed words with a break between them. A compound now has one primary stress, on its first part, and a
   secondary stress on each later part where it had a primary one (`bˈæɾəlfˌiːld`, `wˈɛlnˌoʊn`, `sˈɛlfˌɛvədənt`,
   `twˈɛntiwˌʌn`, `fˈʊltˌaɪm`), also when the later part stands right next to the primary stress (the stress-clash rule
   of a single word would drop it). The dictionary's own stress pattern is taken when it lists the closed spelling with
   exactly the same sounds, wherever its primary stress falls (`battlefield` is `B AE1 T AH0 L F IY2 L D`; `cooperate`
   is `K OW0 AA1 P ER0 EY2 T` and `nonfiction` keeps `F IH1`), except when the first element is a single letter
   (`e-mail` is spoken `ee-mail`). A productive prefix keeps the primary stress on its root and has the sound and the
   weak stress of a prefix (`re-enter`, `pre-war`, `anti-war`, `ex-wife`, `non-stop`): the dictionary puts the primary
   stress on the root for 99 percent of the words with `un-`, 96 of `dis-`, 95 of `mis-`, 92 of `re-`, 87 of `ex-`, 85
   of `de-`, 83 of `pre-`, 81 of `semi-`, 77 of `non-`, 76 of `anti-` and 73 of `inter-`, and for only about half of
   those with `co-`, `sub-`, `post-`, `multi-`, `super-` and `pro-` or on the first element for `over-`, `under-`,
   `out-` and `self-`, which are therefore compounds like any other (checked over every word of the dictionary that is a
   prefix plus a listed root). The pronunciation records where each element starts, and the vowel-before-`r` rules of
   item 2 look only inside the element of the vowel (`free-range`, `tea-room` and `blue-ribbon` keep their long vowels).
   Numbers are not compounds of this kind: the text analysis writes them as separate words (`twenty one`), each with its
   own stress, as espeak-ng speaks the digits (`twˈɛnti wˈʌn`). Kokoro already demoted the later parts and did not
   change. Cost against espeak-ng, which writes two primary stresses: the primary stress agreement of the 450 tuning
   sentences fell from 95.90 to 95.39 percent (the held-out sentences did not move), by design.
2. **`ear`, `here` and every other NEAR word.** The dictionary writes the vowel of *here* as `IY1 R`, and the renderer
   wrote the long `iː` before the `r` (`hˈiːɹ`); espeak-ng writes the lax `ɪ` (`hˈɪɹ`), and the voice heard `hˈiːɹ` as
   *he*. The whole dictionary (124,926 words) was compared with espeak-ng en-us class by class (the vowel before `r`, by
   stress and by what follows the `r`) and the systematic differences were fixed: `IY` before `r` is `ɪ` (words ending
   in `IY1 R` agreed in 0 of 25 before and 56 percent now; before a consonant 0 of 53 and 62 percent; before a vowel 3
   and 30 percent); `AY` and `AW` before `r` are followed by a schwa that carries the `r` (`aɪɚ`: `inspire`, `retire`,
   `admire`; `aʊɚ`), with the `r` kept before a high front vowel (`aɪɚɹɪŋ`: `firing`) and a plain `ɹ` before any other
   vowel (`kˈaɪɹoʊ`: `cairo`, `cyrus`, `environment`): 0 of 42 agreed before, 71 percent now (50 words ending in `AY2 R`
   0 and 56 percent; before a vowel 31 and 42 percent); `UW` before `r` is the vowel of *cure* (`pˈʊɹ`, `pˈʊɹɹɚ`: 0 of
   24 and 29 percent; 9 and 28 percent before a vowel); `EY` before `r` and a consonant or the end of the word is the
   vowel of *square* (`ʃˈɛɹ`: 0 of 9 and 44 percent). The other conventions agree already: SQUARE `ɛɹ`, CURE `ʊɹ`, NORTH
   and FORCE `ɔːɹ`, START `ɑːɹ`, NURSE `ɜː` and lettER `ɚ` (the remaining differences in those classes are the engine's
   spelling-driven choices, e.g. `ɔɹ` of *orange* against `ɔːɹ` of *horrible*, and the proper names of the dictionary).
   Over the whole dictionary the stress-free word match rose from 54.46 to 54.70 percent (68,035 to 68,331 words; most
   of the rest are names the engine guesses from the spelling).
3. **`nobly`.** The word was pronounced exactly as the dictionary lists it: CMUdict (the pinned file) has
   `nobly N AA1 B L IY0`, the vowel of *knobbly*, not that of *noble* (`N OW1 B AH0 L`). It is a transcription error of
   the dictionary, not a precedence problem. Nothing was overriding a direct entry: every one of the 124,926 words of
   the dictionary, phonemized alone, was compared with its dictionary entry (the first variant, the velar comparative
   first for the adjectives in `ng`), and 15 words were wrong before the fix, all of them tokenizer artifacts: the
   dictionary's 41 dropped-g headwords (the ones that end in an apostrophe after `n`) lost their trailing apostrophe to
   the quote rule, so each was looked up as the headword without it (a different word, or none) or guessed by the
   letter-to-sound model, and 15 of them came out different from the dictionary's entry; a trailing apostrophe that
   makes a headword of the lexicon is now part of the word. Zero are wrong now except
   the two reviewed corrections (`nobly` and `novelly`, found by comparing the 137 words that are a stem plus `-ly`,
   `-ness`, `-ful`, `-less`, `-ment` or `-ish` with the entry of their stem), which live in
   `data/phonemes-en/lexicon-corrections.tsv` and are consulted before the dictionary; the phonemizer's test over every
   word of the dictionary keeps it that way. The dictionary also lacks the `n` of `government` (`G AH1 V ER0 M AH0 N T`
   against espeak-ng's `ɡˈʌvɚnmənt`); it was not flagged by listening and is not changed here.
4. **A pause inside `the last full measure of devotion`.** The cause is not Piper's symbol limit but the core chunker's
   whitespace fallback: a clause longer than 200 characters that has no comma (the clause before the first comma of the
   sentence is 301 characters long and holds three dashes) was cut at the last space that fits,
   `...the last full measure of | devotion --`. The chunker now cuts such a clause where a speaker pauses (after a dash
   or before an opening bracket, when the piece holds a quarter of the budget), else before a conjunction or relative
   word (two fifths), else after a word that is not a function word (half), and never between a function word and the
   word after it when another boundary fits; the engine's own splitter (`RenderParts`) uses the same order with the
   words of the weak-form table. The recognizer proxy (the repository's Nemotron recognizer, a proxy and not listening)
   punctuated *measure of. devotion* in 5 of 8 renderings of the final sentence (four speakers, two draws each) before
   the fix and in none after it.

**The cap.** The Piper utterance budget was 200 characters (the core chunker's budget, up to which the profile joined
clause pieces) and 256 phoneme symbols (the engine's limit). The same eight renderings of the final sentence (656 words
per configuration) were recognized with these results:

| Configuration | Word errors | Rate | Silences of 0.3 s or more | Break at *of devotion* |
| --- | --- | --- | --- | --- |
| Before: 200 characters, 256 symbols, whitespace cut | 44 | 6.71 percent | 9 | 5 of 8 |
| Phrase-boundary cut, 200 and 256 | 45 | 6.86 percent | 3 | 0 of 8 |
| Phrase-boundary cut, 300 and 384 (core budget too) | 31 | 4.73 percent | 5 | 0 of 8 |
| Phrase-boundary cut, 450 and 600 (core budget too) | 24 | 3.66 percent | 16 | 0 of 8 |
| **Implemented**: pieces of 200, joined to 300, 384 symbols | 32 | 4.88 percent | 4 | 0 of 8 |

The voice is not hurt by longer utterances; it makes fewer word errors the longer they are (the pieces of the 200-character
budget end at dashes, so they are short: 81, 126 and 92 characters, and the voice does worse with short utterances, see
*Listening Fixes 2*). The 450-character setting is the most accurate but speaks the whole sentence as one utterance with
16 silences of 0.3 s or more (against 3 to 5), and the evidence is one sentence and a proxy, so the budget was raised to
300 characters and 384 symbols (a 300-character segment is about 390 symbols, so the splitter rarely has to cut it), not
further. The profile now also joins the pieces the core chunker cut at a dash or inside a long clause (they end in a
dash or a letter), so the final sentence is two utterances of 208 and 239 characters. The core chunker's own budget
(200) is unchanged.

**Measured effect on the gates** (Piper against espeak-ng en-us; the numbers of "Results" are the new ones):

| Corpus | Word match | PER | Primary stress |
| --- | --- | --- | --- |
| 450 tuning sentences | 86.12 to 86.07 | 3.01 to 2.93 | 95.90 to 95.39 |
| 60 held-out sentences | 89.31 to 89.47 | 2.47 to 2.40 | 98.10 to 98.10 |
| 3,000 words | 78.70 to 78.93 | 4.47 to 4.40 | 95.39 to 95.39 |
| 3,000 held-out words | 75.37 to 75.53 | 4.38 to 4.35 | 96.76 to 96.76 |

Kokoro's figures did not change. The Phonemes.En goldens changed in 10 lines of the sentence golden (the secondary
stress of the later part of a compound) and 14 of the Piper golden (compounds, `here`, `euros`, `tireless`); one row of
the Piper pipeline golden changed (`12-year-old`); the Kokoro goldens did not. The Gettysburg golden pins five
sentences, among them the four of this round.

**Other anomalies in the flagged phoneme strings** (compared with espeak-ng, word by word): none that the listening
could have heard. Differences are the unstressed `ɪ` of *dedicate* where espeak-ng writes the lax `ᵻ`, the missing `n`
of *government* (dictionary), the merged *to be* and *not have* of the engine's running speech, and stress marks on
function words at the start of an utterance (the first-word rule of *Listening Fixes 2*).

### Listening Fixes 4

The fourth round of owner listening (Piper LibriTTS-R, speaker 0) flagged a long pause between *semi* and *circle* in
*the semicircle above the balcony*. The phoneme string had no space and no mark inside the word (`sˌɛmisˈɜːkəl`): the
pause came from the vowel at the end of the prefix. The dictionary's unstressed `IY0` was rendered as the tense `i` of
*happy* wherever it was not before a vowel, and in the espeak-style text the voice was trained on that vowel ends a
word. Before a consonant and the stressed syllable the voice reads it as the end of a word, lengthens it and pauses
after it. Rendered with the voice at zero noise inside *the ... above*, the word with the tense `i` was longer than the
same two elements written as two words with a space between them:

| Word | Before | Milliseconds | After | Milliseconds | Two words |
| --- | --- | --- | --- | --- | --- |
| semicircle | `sˌɛmisˈɜːkəl` | 1196 | `sˌɛmɪsˈɜːkəl` | 1057 | 1091 |
| multicolored | `mˌʌltikˈʌlɚd` | 1405 | `mˌʌltɪkˈʌlɚd` | 1022 | 1057 |
| anticlimax | `ˌæntiklˈaɪmæks` | 1486 | `ˌæntɪklˈaɪmæks` | 1161 | 1115 |
| multimedia | `mˌʌltimˈiːdɪə` | 1254 | `mˌʌltɪmˈiːdɪə` | 1045 | 1068 |
| anymore | `ˌɛnimˈɔːɹ` | 1126 | `ˌɛnɪmˈɔːɹ` | 848 | 859 |

The whole flagged sentence, rendered the same way, took 5.40 s before and 4.85 s after, with nothing changed but that
one vowel (with the voice's default noise, 5.52 s and 4.97 s on average over six draws).

The rule is now that an unstressed `IY0` after a consonant and before a consonant and the primary stress (the end of a
prefix or of the first element of a compound) is lax: `ᵻ` after `r` as before, `ɪ` otherwise. espeak-ng writes the same
lax vowel there (`sˌɛmɪkˈoʊlən`, `mˌʌltɪkˈʌlɚd`, `ˌæntɪklˈaɪmæks`). After the primary stress (*happiness*, *everybody*,
*everywhere*), at the end of a word, at the start of a word (*email*) and for a secondary stress lost to a stress clash
(the letter names of *http*) the tense `i` stays. This is narrower than the rejected medial-`ɪ` candidate above, which
also changed the vowel after the stress (*twenty-one*). Over the whole dictionary 727 words change, nearly all of them
names; 2 of them agreed with espeak-ng word for word (without stress) before and 137 after. The measurement corpora
barely move: the 450 tuning sentences and the 3,000 tuning words do not change, and 3 of the 3,000 held-out words
(*anymore*, *semiconductor*, *antibiotics*) now agree with espeak-ng. The figures were compared with a local comparison
of the `measure-oracle` export before and after the change, so the recorded figures and gates stand. The other prefixes
and compounds of the audit (*antisocial*, *overpriced*, *underground*, *nonstop*, *rebuild*, *preheat*, *subcommittee*,
*interstate*, *superstar*, *everywhere*, *everybody*, *sunlight*, *bookshelf*) already rendered as one word with no
lengthened vowel at the joint and did not change. Kokoro writes a schwa there (`sˌɛməsˈɜɹkᵊl`) and did not change. The
Phonemes.En goldens changed in one line of the compound golden (`anti-war`).

### Listening Fixes 5

The fifth round (Piper LibriTTS-R, speaker 0) flagged eight sentences. Durations below are of the voice with the noise
off (`noise_scale` and `noise_w` 0), so they are deterministic; a phrase is rendered alone, a sentence as the engine
splits it.

1. **A pause before *a* in *the wall of a gallery*.** The weak forms joined *of a* into `ʌvɐ`: the open `ɐ` is the
   espeak-style vowel of a word-initial reduced syllable, and joined after a full vowel it reads as the start of a new
   word. Over five phrases `ʌvɐ` was the longest of five spellings every time (`ʌvɐ`, `ʌv ɐ`, `ʌvə`, `əvə`, `ʌv ə`):
   *the wall of a gallery high overhead* 1,660 ms against 1,498 to 1,533 ms for the others. espeak-ng writes the group
   `əvə`, so the group now has those forms (`WeakForms.InGroup`); *was a* keeps the engine's `wʌzɐ`, which the voice
   does not lengthen. The flagged sentence: 7.06 s to 6.85 s.
2. ***Rhinemouth* as *Rhine ... mouth*.** The letter-to-sound model gave `R AY1 N M AW2 TH`, and the unstressed full
   diphthong after the primary stress made the voice say two words: `ɹˈaɪnmaʊθ` in *of the ... were* is 1,324 ms against
   1,033 ms with a space between the two words. English place names reduce `-mouth` (the dictionary lists `Dartmouth`,
   `Falmouth`, `Monmouth`, `Plymouth`, `Portsmouth` and `Weymouth` with `M AH0 TH`, and espeak-ng says `ɹˈaɪnməθ`), so a
   capitalized word the dictionary lacks that ends in `-mouth` is now its first element plus `M AH0 TH`: `ɹˈaɪnməθ`, 929
   ms. Lower-case *cottonmouth* and *frogmouth* keep the full vowel in the dictionary, so the rule is for capitalized
   words only.
3. ***my will* said like the auxiliary.** The weak-form table reduced every *will* (`wɪl`). The text analysis tags the
   noun `NOUN`; the tag now reaches the renderers (the models' analyzers select the part-of-speech annotations too) and
   a word of the table tagged `NOUN` or `PROPN`, or *will* and *can* tagged `VERB`, keeps its dictionary form:
   `maɪ wˈɪl`. The same applies to *the can*, *a must* and *Will* as a name; the auxiliaries are untouched
   (`hˌiː wɪl ɡˈoʊ`).
4. ***aquiver* and *agave*.** Neither is in the dictionary; the letter-to-sound model said `ɐkwˈaɪvɚ` and `ɐɡˈeɪv`.
   A rule for the predicative `a-` plus a dictionary word was measured over the dictionary's own words of that shape
   and rejected: it gives the listed pronunciation for 195 of 507 (38.5 percent; *above*, *acorn* and *agave* itself
   are not `a` plus a word). Both words are now reviewed additions (`data/phonemes-en/lexicon-additions.tsv`):
   `ɐkwˈɪvɚ` and `ɐɡˈɑːvi`.
5. ***vine-clad* as `vˈaɪŋklˌæd`.** The `n` before a velar stop became `ŋ` across the joint of the compound. espeak-ng
   assimilates there too (`vˈaɪŋklˈæd`, `sˈʌŋɡlæsᵻz`), but the first element then no longer sounds like its word
   (*vying-clad*); the rule now applies inside one element only: `vˈaɪnklˌæd`. Hyphenated compounds are not in the
   measurement corpora, so the figures do not move.
6. ***Piccola* as *Pi ... cola*.** The unstressed `IY0` before the stress was the tense `i` of *Listening Fixes 4*;
   that change already gives `pɪkˈoʊlə` (the flagged sentence 10.68 s at the flagged phonemes, 10.23 s now). The stress
   on the second syllable is the dictionary's (`P IY0 K OW1 L AH0`; Italian stresses the first) and is not changed:
   foreign words are not special-cased.
7. ***manoeuvring* (not flagged, same sentence as *Rhinemouth*).** The dictionary is American, so the letter-to-sound
   model read the British spelling letter by letter (`mˈænoʊˌuːvɹɪŋ`). A word not written with a capital that the
   dictionary lacks is now respelled by the systematic British to American correspondences, alone and up to three
   together, and taken when the respelling is a dictionary word: `mənˈuːvɹɪŋ` (*maneuvering*), as espeak-ng says it.
   On the lower-case words of the repository's text corpora that the dictionary lacks, the rules rewrite 23 word types,
   22 of them right (*analyse* 112 times, *calibre*, *civilisation*, *labours*, *quarrelling*, *unrivalled* ...; the
   wrong one is the French *lettres*); over the dictionary's own pairs, the wrong respellings are names (*Kraemer*,
   *Oehler*), which is why a capitalized word is not respelled. *Capri* (`kˈæpɹi`, the dictionary's first variant;
   espeak-ng says `kɐpɹˈiː`) is noted and not changed.

**Measured effect on the gates** (Piper against espeak-ng, the local comparison of *Listening Fixes 4* on the
`measure-oracle` export before and after these changes): the 450 tuning sentences 90.86 to 90.89 percent stress-free
word match and 2.70 to 2.69 percent PER; the 60 held-out sentences 92.33 to 92.49 and 2.22 to 2.15; the tuning and
held-out word passes do not change. The only changed items are the one occurrence of *of a* in each sentence set (`ʌv ɐ`
to `əv ə`). Kokoro's renderings of the corpora do not change. No gated figure gets worse. The Piper golden did not
change; the Kokoro golden did not change.

### Listening Fixes 6

Three more rounds (Piper LibriTTS-R, speaker 0) flagged words that the phonemizer and the Piper engine read wrong.
Durations and energies are of the voice with the noise off.

1. ***Top of shaft* heard as *Op*, and *Testing* without its first t.** The phonemes were right (`tˈɑːp`), and the WAV
   written by the library already lacked most of the burst of the first `t`, so playback was not the cause. The Piper
   engine framed its input as the begin symbol and then each symbol followed by a pad; Piper's own `phonemes_to_ids`
   writes a pad after the begin symbol too, so the first sound of every utterance followed the begin symbol directly, an
   input the voice never saw in training. With Piper's framing the energy before the first vowel (the burst and the
   aspiration, relative to the loudest 5 ms) is about three times larger: *Top of shaft.* 0.46 to 1.41, *Testing has
   shown that it works.* 0.33 to 0.97, *Pat sat.* 0.62 to 0.87, *Kate ran.* 0.55 to 0.63, while *The top of the shaft.*
   (no stop at the start) does not change. The engine now writes the pad (see *PiperPhonemePipeline Design*); every
   utterance, so every sentence start, is affected. Kokoro already pads both ends. The whole-string comparison of
   *Refinement After the First End-to-End Audio* compared the phoneme strings, not the model input, so it could not see
   this.
2. ***presumed KIA* as the car brand.** An all-capital word the dictionary lists is read from it, and the dictionary has
   `Kia`. The text analysis now lists the initialisms with a vowel that the dictionary has as words or names (KIA, MIA,
   WIA, POW, DOA, AKA, GED, IRA, ETA, ICU, IED, EOD; see *AcronymRecognizer Design* of the text analysis). An unknown
   word of two to five capitals with a vowel (not only Roman-numeral letters) is now spelled by its letter names instead
   of the letter-to-sound guess (`USGS` `ˈʌsɡz` to `jˈuːˈɛsdʒˈiːˈɛs`). On the repository's text corpora 739 tokens (478
   types) take that path; 679 (91.9 percent) are initialisms that the letter names read right and 60 are acronyms read
   as words, of which the common ones are now reviewed additions (`covid`, `hvac`, `iso`, `jpeg`, `lidar`, `uefa`).
   `NASA`, `NATO`, `SCUBA` and `LASER` are dictionary words and do not change. Initialisms the dictionary has as words
   and the list lacks (`SIP`, `SOP`) are still read as words.
3. ***bio-mechanical* with the stress on *bio*.** The first element was the word `bio` (`B AY2 OW1`), whose primary
   stress then won. A combining form (31 of them, `bio-` to `ultra-`) as the first element now has its own sound, with
   the secondary stress before a root of three or more syllables or a root stressed after its first syllable (the
   dictionary agrees in 92 to 94 percent of such words) and the primary stress before any other root (the dictionary
   agrees in 98.6 percent of the one-syllable roots). Audit, Piper before and after:

| Word | Before | After |
| --- | --- | --- |
| bio-mechanical | `bˌaɪˈoʊmɪkˌænɪkəl` | `bˌaɪoʊməkˈænɪkəl` |
| neuro-imaging | `nˈʊɹɹˌoʊˌɪmɪdʒɪŋ` | `nˌʊɹɹoʊˈɪmɪdʒɪŋ` |
| bio-weapon | `bˌaɪˈoʊwˌɛpən` | `bˈaɪoʊwˌɛpən` |
| biomechanical, electromagnetic, microorganism | unchanged | root stressed |
| hydroelectric, thermodynamic, geopolitical | unchanged | root stressed |
| photosynthesis, ultraviolet, pseudoscience | unchanged | root stressed |
| socioeconomic, megastructure, autoimmune | unchanged | root stressed |
| neuroscience | `njˈʊɹɹoʊsˌaɪəns` | unchanged (first element, as listed) |
| psychosocial | `sˈaɪkoʊsˌoʊʃəl` | unchanged (first element, as listed) |
| bookshelf, sunlight, everywhere | `bˈʊkʃɛlf`, `sˈʌnlaɪt`, `ˈɛvɹiwˌɛɹ` | unchanged |

**Measured effect on the gates** (the local comparison of *Listening Fixes 4*): no word of the 450 tuning sentences,
the 60 held-out sentences or the two word passes changes (90.89 and 92.49 percent stress-free word match, 2.69 and 2.15
percent PER, before and after); the measurement corpora have no unknown all-capital word and no hyphenated combining
form. The Piper and Kokoro goldens did not change.

### Listening Fixes 7

The seventh round (Piper LibriTTS-R, speaker 0, an SCP-033 article) flagged eight rows. The proofreader's phoneme column
was reproduced exactly with the library's own analyzer options and renderer before anything was changed, and the voice
was run directly through ONNX Runtime with Piper's own framing to measure durations and silent gaps (10 ms frames; a gap
is a frame more than about 30 dB below the 95th-percentile frame; 16 to 20 draws averaged with the voice's noise on, or
the noise off for a deterministic figure).

1. ***papyrus* read as "paper-us" (flags 1 and 3).** The word is not in the dictionary; the letter-to-sound model said
   `pˈeɪpjɚɹəs`. The related forms were wrong too (*papyri*, *papyrus's*). An addition is looked up by its exact word
   before the morphology, and the morphology derives only from dictionary words, so one row does not cover the other
   forms. Four reviewed additions (`data/phonemes-en/lexicon-additions.tsv`): *papyrus* `pəpˈaɪɹəs`, *papyri*
   `pəpˈaɪɹaɪ`, *papyruses* and *papyrus's* `pəpˈaɪɹɪsᵻz`, which is also what espeak-ng says. No lexicon image or
   heteronym data depends on the additions table, so no gate moves.
2. ***check-out* with a pause (flag 2): the voice's own behavior, kept.** The phonemes are as designed: the compound
   `tʃˈɛkˌaʊt` takes its secondary stress from the closed word `checkout`. Measured in a carrier sentence (20 draws,
   noise on):

   | `check-out` as | Voiced span | Gaps of 60 ms or more per draw |
   | --- | --- | --- |
   | `tʃˈɛkˌaʊt` (current) | 2.226 s | 0.65 |
   | `tʃˈɛkˈaʊt` | 2.054 s | 0.10 |
   | `tʃˈɛkaʊt` (no mark) | 1.968 s | 0.05 |

   A second carrier (16 draws) gave 2.103 s and 0.81 gaps with the mark against 1.858 s and 0.19 without it; with the
   noise off the mark adds 0.20 s (2.043 s against 1.846 s) and the longest gap is 90 ms against 40 ms. The effect is
   the voice's response to a secondary stress before `aʊt`, not a front-end error: of 11 other hyphenated `-out`
   compounds the form with the mark is 0.09 to 0.20 s longer in seven (*work-out* +0.17 s, *knock-out* +0.12 s,
   *lock-out* +0.12 s, *take-out* +0.19 s, *walk-out* +0.20 s with a 90 ms gap, *break-out* +0.13 s, *hand-out* +0.09
   s), but not in *drop-out*, *print-out* or *time-out*, and the `-up` and `-in` compounds barely move (*check-up* +0.08
   s, *back-up* +0.13 s, *log-in* 0). The two compounds that must not change (`wˈɛlnˌoʊn`, `bˈæɾəlfˌiːld`) show no gap
   and a lengthening of 0.04 and 0.05 s. A rule that dropped the mark would be a guess on mixed evidence that changes
   other compounds, and there is no word-level hook (the corrections table replaces dictionary words, but *check-out*
   is composed and `CompoundStress` would demote a corrected digit again). Decision: recorded as the voice's behavior,
   as for *live*. The narrow option, if the owner wants it anyway, is no secondary stress on a final `aʊt` element after
   a stop; it changes every such compound and needs its own rows.
3. ***033-D* and *033-A* with the letter lost or read as "ah" (flags 4 to 6).** The numeric rule read only the digits of
   a number joined to a word by a hyphen and left `-D` as written, so the phonemizer rebuilt the dictionary compound
   *three-D* from the spoken number and the letter: `θɹˈiːdi` (a short unstressed `i`, glued) and, for `A`, the article
   schwa `θɹˈiːə`. The glued form (`3D`, `10K`, `12B`) already read number plus letter name, so the hyphenated form was
   the missing sibling. A plain unsigned integer followed by exactly a hyphen and one capital letter is now the number
   plus a second span over the hyphen and the letter, spelled: `θɹˈiː dˈiː`, `θɹˈiː ˈeɪ`. This reverses a documented
   behavior (*3-D* was *three-D*; it is now *three D*, as *3D* already was). Lower case letters and longer words or
   compounds (`033-a`, `033-Safe`, *3-D-printed*, *9-a-side*, *A-list*) keep the compound reading. The generic cause
   (any compound that ends in a single capital letter renders the letter weak: *Plan-B* `plˈænbi`, *Type-A*
   `tˈaɪpə`, *vitamin-D*) is not changed; offered as a follow-up decision.
4. ***eight point five (8.5)* read twice (flags 7 and 8).** The restatement rule dropped a bracketed number only for a
   whole number of one digit token against one cardinal in words. It now compares exact values (a reduced fraction) and
   reads decimals (*8.5*, *0.25*, *10.0* against `point` and digit words), thousands separators (*3,000*) and slash
   fractions (*1/2* against a closed list of fraction words). The matched run must be the whole number: a bracket that
   repeats only the end of a longer number (*twenty five (5)*, *eight point five (5)*) is no longer taken for a
   restatement, and the bracket may now hold up to five tokens (`zero point two five` is four). The dropped words leave
   the extra spaces of every dropped token, as before.
5. **Doubled pause marks, `,,` and `,.` (flags 4 and 7).** The Piper renderer turned a bracket or dash into a comma
   unless the previous mark already paused, but a clause mark right after such a comma was passed through, so `),`
   became `,,` and `).` became `,.`. This contradicted the stated rule (never two pause marks in a row). It is audibly
   harmless in this voice (20 draws): a sentence end `wˈʌn,.` 4.192 s against `wˈʌn.` 4.180 s; mid-sentence `,,`
   5.229 s, `,` 5.333 s, no mark 5.097 s; at the end of a part 2.435 s, 2.590 s and 2.687 s. It was fixed for
   consistency: a clause mark replaces the comma made from the bracket or dash, and the replaced piece is blank, so a
   long text is not split between the two. Kokoro keeps its own marks.
6. **Correction: quotation marks are silent in Piper.** The renderer documentation said quotation marks become a comma
   like brackets and dashes. The code and its test never did that (`PauseMarks` has no quotation mark, and
   `"Yes," she said.` renders `jˈɛs, ʃiː sˈɛd.`); the prose and the code were written together in the first commit of
   the project and never reconciled. The behavior is the right one (a pause at every scare quote would cut `to "leap"
   from` into three phrases) and is pinned by the test, so the documentation was corrected, in the design, verification
   and requirement text of the rendering subsystem, in the layout paragraph above and in the test's summary.

Report-only findings: an opening bracket at the very start of a text renders a leading `, `. The sentence splitter
cuts a multi-sentence quotation after its inner period (`Fred said "Hey you.` and `Pick up the wrench."`); a lowercase
`she` after a closing quote correctly stays in the sentence, and the quotation marks are silent, so the audio does not
change.

**Measured effect on the gates.** No Phonemes.En, Piper or Kokoro golden changed. The Text.En trainer gates pass
unchanged: the heteronym features do not use the normalization, and the evaluation record is current with no flips.

### Listening Fixes 8

The eighth round (Kokoro v1.0, voice `am_adam`, three rows) was measured through the library's own path
(`SpeechSynthesizerFactory`, the session's analyzer and chunker, the model's capability profile, the engine) on the
real model. Kokoro is deterministic, so one run per sentence is exact; gaps are 10 ms frames more than 30 dB below the
95th-percentile frame.

1. **K1: a comma pause that is too long.** The `|` of the phoneme column separates backend calls, so the sentence
   *In 6 years, he had heard it 11 times.* reached the engine as two segments. The cause is not the 510-token limit
   (the sentence is about 40 tokens): the core chunker splits every sentence at each `,` `;` and `:`, and Kokoro had
   declared no capability profile, so each clause was its own utterance. The library inserts no silence between them.
   The gap is the voice's own padding of every call: about 0.27 to 0.32 s of leading and 0.51 to 0.74 s of trailing
   silence, so two utterances back to back leave 0.8 to 1.0 s. Measured:

   | Sentence | Clause = utterance | One utterance |
   | --- | --- | --- |
   | In 6 years, he had heard it 11 times. | 4.125 s, gap 880 ms | 3.275 s, comma gap 140 ms |
   | A prickle at the back of the neck, a tightening in the gut. | 4.275 s, gap 880 ms | 3.625 s, gap 270 ms |
   | Well, I think so. | 2.750 s, gap 700 ms | 1.850 s, no gap of 60 ms |
   | However, the results were clear. | 3.375 s, gap 790 ms | 2.400 s, no gap |
   | Please close the door, because ... | 4.800 s, gap 890 ms | 3.900 s, none |
   | First, we mix the flour; then, we add ... one at a time. | 9.900 s, five gaps of 650 to 880 ms | 5.575 s, 390 ms |
   | A 183-character clause run (four segments) | 12.925 s, gaps 850 to 1000 ms | 10.875 s, comma pauses 270 to 510 ms |

   The reference pipeline of the model never cuts at a comma either (it cuts at 510 phoneme characters and prefers the
   sentence marks), so the voice was trained on whole sentences with the comma as a symbol. The fix is the Piper
   solution (*Listening Fixes 2*): `KokoroCapabilityProfile`, an internal helper of the model with the same logic as
   `PiperCapabilityProfile` and the same 300-character budget, joins the clause pieces of a sentence. Sentence ends,
   ellipses, tags, pauses, analyzer sentence breaks and different overrides stay boundaries, and the engine still
   splits what phonemizes to more than 510 tokens. Fifteen rows of the Kokoro pipeline golden became one part each;
   the new phoneme string and token ids are the old parts joined by a space (id 16) in every row, so no sound
   changed (a lost text-start mark on the former clause starts was expected and did not happen). The Piper pause in
   its flag 4 is a different cause: that sentence has 331 characters, over the join budget, so the profile cuts it.
   Decisions: the 300-character budget is the one tuning knob (no recognizer evidence separates 300 from 500); the
   join logic is copied, not shared, because sharing needs a public type in the core library, which is the owner's
   decision.
2. **K2: *300 m from the station* read "three hundred em".** The meter is a strict unit (a letter-like written form
   that is read only where nothing but a unit can stand: before a mark or a bracket, a dimension word, a rate word and
   the like); *from* was not such a word. It now goes on with a closed list for the meter alone (*from*, *to*, *of*,
   *above*, *below*, *beyond*, *behind*, *ahead*, *before*, *past*, *off*, *up*, *down*, *out*, *under*, *over*, the
   compass points, *upstream*, *downstream*, *inland*, *offshore*) and with *by* and a number (*2 m by 3 m*), kept in a
   per-unit table. This reverses the documented exclusion *5 m of rope*, which is now *five meters of rope*. In the
   repository's corpora the two spaced `digit m` forms are both meters. Glued *5m*, the other letters (*5 g of it*,
   *5 l is*, *5 s and*), *5 M*, *5 m is* and a line break after the `m` are unchanged.
3. **K3: *tightening* heard as if it had *tighter* inside (`tˈIɾənɪŋ`).** `WordShape.IsFlap`, shared by both renderers,
   flapped a
   `t` before any unstressed vowel, so the dictionary phones `T AH0 N` gave a flap, a schwa and an `n`. Piper had the
   same defect (`tˈaɪɾənɪŋ`); it was only not flagged there. The reference engines agree on what to write:
   - espeak-ng (the Piper voice's training text) writes a glottal stop, never a flap: `tˈaɪʔn̩ɪŋ`, `bˈʌʔn̩`, `ɹˈɪʔn̩`,
     `kˈɪʔn̩`, and a plain `t` in the others (*important*, *Newton*, *Britain*, *whitening*, *mutiny*, *botany*). In 40
     words it never flaps a `t` before an unstressed vowel and `n`, and it keeps the flap in *city*, *butter*,
     *water*, *bottle*, *little* and *tighter*.
   - misaki (the reference of Kokoro) writes `tˈIʔnɪŋ`, `bˈʌʔn` and a plain `t` in `lˈItənɪŋ` (*lightening*); its
     last step rewrites `ʔ` to `t`, so the model sees `tˈItnɪŋ`, a plain `t`. Of 101 corpus words that misaki's
     gold and silver lists contain with such a flap here, 96 have a glottal stop (45) or a plain `t` (51) and five
     have a flap; all 15 whose `n` starts the next syllable (*mutiny*, *botany*, *scrutiny*) have a plain `t`.
   - A scan of the 22,581 distinct words of the Text.En corpora found 132 words (546 tokens) whose rendering had a flap
     before `ən`, `ᵊn` or `ɪn`; the most frequent are *important* (83), *certain* (63), *written* (45), *Latin*
     (26), *button* (18) and *certainly* (17).

   `IsFlap` now returns false before an unstressed `AH` or `IH` followed by `N`; the `t` is then the plain consonant in
   both renderers (`tˈItənɪŋ` for Kokoro, `tˈaɪtənɪŋ` for Piper). The flap stays before the other unstressed vowels
   (*butter*, *city*, *water*, *bottle*, *little*, *tighter*, *ability*). The glottal stop of the `-ten` set is
   lexical (it is plain `t` in *important*), so it is not a rule. The recognizer proxy could not judge this flag: it
   heard *tightening* correctly with the old phonemes for two voices, so listening is the acceptance test. No golden
   contained a flap before an `n`; the only changed expectation is the Piper test row `written` (`ɹˈɪɾən` to
   `ɹˈɪtən`). The `measure-oracle` figures were not recomputed (its reference output is not in the repository).

Follow-ups that are reported and not changed: the glued *300m* reads digit by digit ("three zero zero em"), which is
wrong under either reading; the other strict letters (*100 g of sugar*, *3 l of water*, *10 s later*) read as letters,
and the per-unit table takes each with one line; the voice's own 0.3 s and 0.6 s padding still leaves about 0.9 s
between **sentences** (trimming the boundary silence belongs in the engine and needs its own measurement); the
reference pipeline writes a flap as `T` where `MisakiRenderer` writes `ɾ` (both are in Kokoro's vocabulary), which
touches every flap word and many goldens; and a glottal stop for the `-ten` set in Piper is a lexical decision for a
listening round.

### Listening Fixes 9

The ninth round (Kokoro v1.0, voice `am_adam`, four rows) concerned `SCP-035` in two sentences, *SCPs* and
*pre-SCP-035*.

1. **K4 and K5: a pause between `three` and `five` of `SCP-035` in one sentence but not in the other.** The phonemes
   of the two rows are identical (`ˈɛs sˈi pˈi zˈɪɹO θɹˈi fˈIv`), so there is no front-end change to make. The
   difference was the chunking: the first sentence was cut at its five commas into six utterances and `SCP-035` was
   spoken at the start of a 63-character fragment (the K1 mechanism), the second has no comma. Measured:

   | Rendering | Silence before `five` | Dip below -20 dB | After `SCP-035` |
   | --- | --- | --- | --- |
   | Sentence 1 as shipped (the sixth fragment) | 50 ms | about 130 ms | 410 ms pause, then *automatically* |
   | Sentence 1 as one utterance | 70 ms | about 130 ms | 60 ms, no pause |
   | Sentence 2 (the flag) | 60 ms | about 140 ms | sentence end |

   In eight further carrier sentences with `SCP-035` at the end the silence before `five` was 50 to 70 ms in every
   one, 0.60 to 0.68 s before the end of the speech, split or joined. The gap is the voice's own rendering of
   `θɹˈi fˈIv`, invariant to the chunking; it is the same class as *live* and *check-out*. What the chunking did
   change is the rhythm around the identifier (a clipped, fast `SCP-035` and a 410 ms pause), and the join of
   *Listening Fixes 8* removes that: the 161-character sentence is one segment now. Decision: no setting changed; the
   two sentences are pinned as rows of the pipeline goldens (identical `SCP-035` phonemes), and the proofreader
   should listen again after the join.
2. **K6: *SCPs* read as one made-up word.** The initialism rule accepts only tokens of all capitals, so `SCPs` was not
   one and
   the letter-to-sound model guessed (`ssˈipiˌɛs`); the possessive `SCP's` already worked, because the tokenizer splits
   it into `SCP` and `'s`. The plural of an initialism is now recognized exactly where the singular is (a listed
   initialism or a vowel-less one of at most five capitals): two to six capitals and a lower-case `s`, with the
   letters spelled and the `s` a separate `'s` span, so the spoken text is that of the possessive (`ˈɛs sˈi pˈiz`) and
   Phonemes.En needs no change. The lower-case `s` shows the sentence is not shouted, so the shouting guard does not
   apply. The plurals of acronyms read as words (*NASAs*), of Roman-numeral shapes and of mixed-case forms (*PhDs*)
   stay as written. This reverses a documented limit of the text analysis (no built-in rule for plural initialisms).
   The plurals of the listed initialisms (*CDs*, *PCs*, *TVs*, *DVDs*, *IDs*, *URLs*) now sound like the possessive and
   the singular (`sˈi dˈiz`, not `sidˈiz`); no golden contained one. The same plural `s` after an identifier or a
   hyphenated number (*MP3s*, *SCP-035s*) is still read as the letter `S` and is a possible follow-up.
3. **K7: *pre-SCP-035* read as a made-up word with a dash.** The whole token was one hyphenated compound:
   Phonemes.En ran `pre-SCP` together and spoke the hyphen before the digits as a dash. A prefix of one to eight
   letters with a lower-case letter is now a word of its own when it precedes an identifier or a hyphenated number
   (*pre-SCP-035*, *pre-WW2*) or an initialism the rule above recognizes (*anti-SCP*, *ex-FBI*, *non-US*); the first
   span of the tail covers the hyphen, so the result is `pɹˈi ˈɛs sˈi pˈi zˈɪɹO θɹˈi fˈIv` with no dash. Acronyms read
   as words (*anti-NATO*, *post-NASA*), mixed-case names and all-capital prefixes (*T-SQL*) are unchanged. `WWI` and
   `WWII` are listed initialisms now, so that *pre-WWII* keeps both W letters.
4. **`035-04` with a dash (also in the flag): left.** The text analysis reads each digit group and Phonemes.En treats
   a hyphen between two replaced groups as the boundary of a phone number: a dash for Kokoro and a comma for Piper.
   This was documented behavior (*Listening Fixes*, item 4) and not related to K6 or K7. Later it was changed: a hyphen
   between two digit groups that are not a telephone number is the spoken word *dash* (`035-04` is `zero three five
   dash zero four`), so the two pipeline rows that contained `035-04` and `035-09` were regenerated.

Four rows (`f01` to `f04`) of the Kokoro and the Piper pipeline goldens pin the four sentences. No existing golden row
changed; the Text.En trainer gates pass unchanged.

### Listening Fixes 10

The tenth round (Kokoro v1.0, voice `am_adam`, an SCP-049 article) flagged 13 rows in two files, ten in the first and
three in the second. The flag files are git-ignored and not part of the repository. Every row was first reproduced
exactly (the phoneme column equals what the library's own analyzer options and the Kokoro renderer give) and the
cause was verified in code and data before anything was changed; each fix is its own commit with its own tests,
goldens, requirement, design and verification text. Reference engines were used as local oracles only (misaki's gold
lexicon, 36,329 words of the dictionary that it lists, and espeak-ng); no output of them is committed. Nothing in
this round was judged by the recognizer proxy: the fixes are checked against the code, the data and the oracles, and
the listener's next pass is the acceptance test.

| Flag | Text | Cause | Change |
| --- | --- | --- | --- |
| 1 | `Class III` | no Roman numeral reading | item 5 |
| 2 | `does have` after a name | heteronym model | item 7 |
| 3 | `physiology` | hiatus schwa (Kokoro) | item 3 |
| 4 | `SCP-049-2` | no boundary between digit groups | item 8 |
| 5 | `049-2` | accidental pause only | item 8 |
| 6 | `orangutan` | flap before a full vowel | item 2 |
| 7 | `reanimating` | hiatus schwa and a dictionary error | items 1 and 3 |
| 8 | `reorientation` | hiatus schwa (Kokoro) | item 3 |
| 9 | `besmirch` | letter-to-sound guess | item 4 |
| 10 | `mic` | dictionary lists the name | item 4 |
| 11 | `AR-II` | no Roman numeral reading | item 5 |
| 12 | `missing/KIA` | slash pair never reached the initialism rule | item 6 |
| 13 | `pre-digestion` | prefix schwa (Kokoro) | item 3 |

1. **A corrected dictionary entry is corrected wherever the word is a stem (flag 7).** The dictionary lists
   *animating* as `AE2 N AH0 M EY1 T IH0 NG G`, the only word of the whole dictionary that ends in `IH0 NG G` (a
   transcription error). *reanimating* is not listed, so the pronouncer builds it from the productive prefix and the
   dictionary entry of the rest, and that stem lookup bypassed the reviewed corrections table, which only a word read
   on its own consulted. General rule: a corrected entry is corrected everywhere the word is used as a stem that the
   pronouncer builds a longer word from. One correction row (*animating*) and one helper (`ListedOrCorrected`) that the
   prefix path, the combining-form path, the British respelling and the closed spelling of a compound all use. Limit:
   the morphology rules that add a suffix read the dictionary alone and are unchanged, so a suffixed form of a
   corrected word is an addition (as for *mic* below). Locked in by tests on the corrected stem under several
   prefixes (an uncorrected pronouncer still has the `g`, which proves the path), counters (a stem that really ends in
   `NG G` keeps it, *nobly* stays corrected, the test that every dictionary word is pronounced as listed except the
   corrections picks the row up) and the Kokoro and Piper pipeline goldens.
2. **A `t` is flapped only before a reduced unstressed vowel (flag 6).** The dictionary writes the secondary stress of
   the last syllable of *orangutan* as unstressed (`AO0 R AE1 NG AH0 T AE0 N`), and the shared flap rule flapped a
   `t` before every unstressed vowel, full vowels included, so Kokoro said `ɔɹˈæŋəɾæn` (a *d*). An unstressed `AA`,
   `AE`, `AO`, `AW`, `AY`, `EH`, `OY` or `UH` is a full vowel, in the dictionary almost always a secondary stress
   written as 0, and keeps a plain `t`; `AH`, `IH`, `ER`, `IY`, `OW`, `UW` and `EY` are unchanged (*auto*, *potato*
   still flap). The oracles agree: espeak-ng writes a plain `t` in *orangutan* and misaki's lexicon has no flap in
   *vortex*, *cortex*, *futon*, *photon* or *latex*. Of the words of misaki's lexicon exactly 13 change, each only in
   the `t` and each in agreement with the oracles: *orangutan*, *cortex*, *vortex*, *portent*, *postmortem*, *futon*,
   *latexes*, *antimatter*, *sparta*, *retardation*, *mouton*, *conservatory* and *catanzaro*. Over the 2,034
   sentences of the repository's corpora (all goldens, renderer corpora and normalization cases) no row changes. The
   rule is in the shared renderer, so Piper changes for the same 13 words; the flap before an unstressed vowel and
   `n` (*Listening Fixes 8*) and every flap listed there (*butter*, *city*, *water*, *bottle*, *little*) are
   unchanged and pinned as counters. A narrow alternative, a correction row for *orangutan* alone, was rejected: the
   class is audible and the rule is evidence-backed.
3. **Kokoro keeps the tense `i` of an unstressed `IY` before a vowel and in an initial *pre-* (flags 3, 7, 8, 13).** The
   Kokoro renderer turned every unstressed `IY` before the primary stress into a schwa, whatever followed. Before
   another vowel (`IY0 AA1` in *physiology*, `IY0 AE2` in *reanimating*, `IY0 AO2` and `IY0 EH0` in *reorientation*) the
   schwa runs into the next vowel and the syllable is lost; the initial *pre-* (`P R IY0`) loses its vowel the same way.
   Two rules: (a) an unstressed `IY` directly before a vowel is `i`; (b) the `IY0` of a word-initial `P R` is `i`.
   Before a consonant the `IY` of *re-*, *de-* and *be-* keeps the schwa, because the reference lexicon is mixed there
   (as measured, 192 `i` against 121 schwa for *re-*, 26 against 12 for *de-* and 0 against 7 for *be-*). Measured
   against misaki's lexicon: an unstressed `IY` before a vowel is `i` in 107 of 114 words with the stress later in the
   word, and the initial *pre-* before a consonant in 51 of 60. Over the 36,329 words the stress-free agreement goes
   from 74.62 to 75.25 percent with rule (a) (226 words better, none worse) and to 75.35 percent with (a) and (b) (273
   better, 8 worse: *praetorian*, *precarious*, *precession*, *preclinical*, *preservative*, *preserver*, *pretender*,
   *pretoria*). Widening (b) to every initial `IY` gained 99 net words but made 134 worse and was rejected. Results in
   Kokoro: `fˌɪziˈɑləʤi`, `ɹiˌænəmˈAɾɪŋ`, `ɹiˌɔɹiɛntˈAʃən` and `pɹidIʤˈɛsʧən` for *physiology*, *reanimating*,
   *reorientation* and *pre-digestion*; the verb *present* also changes (`pɹəzˈɛnt` to `pɹizˈɛnt`, as misaki writes
   *presented*), the one row of the reviewed Kokoro golden of Phonemes.En that moved (`s083`). **The curly quotes of
   flag 13 are not a factor**: the output is identical with straight quotes, with none and bare, and a test pins that.
   Known limits and follow-ups: Piper is unchanged, because its renderer already writes the lax `ɪ` for a hiatus `IY0`
   (`fˌɪzɪˈɑːlədʒi`, which is espeak-ng's own output), never a schwa; but Piper's *pre-* stays lax (`ᵻ`) where espeak-ng
   writes a tense `iː` (*pre-digestion*), which no listener has flagged and is a possible follow-up; and the 8 *pre-*
   words above agree less with misaki than before, a measured cost of rule (b). Locked in by positive tests
   (*physiology*, *create*, *react*, *radiation*, *geography*, *reanimating*, *reorientation*, *preheat*, *prepare*,
   *pretend*, *pre-digestion*), counters that keep the schwa (*relate*, *rebuild*, *deny*, *decide*, *begin*, *delete*,
   *believe*, *prevent*, *predict*) and unchanged words (*reality*, *happy*), the unchanged Piper text, and the golden
   rows.
4. **Two narrow data fixes: *mic* (flag 10) and *besmirch* (flag 9).** Both are reviewed data rows, not rules,
   because nothing in the spelling separates them from their neighbors.
   - *mic*: the dictionary lists it only as the name *Mick* (`M IH1 K`). The corrections table gets `M AY1 K` (a
     wrong dictionary entry, as for *nobly*); the forms that the morphology cannot derive from a correction, *mics*,
     *mic's* and *mic'd*, are additions, because the morphology reads the dictionary only. The lookup ignores case, so
     *Mic* and *MIC* follow; *Mick*, *Mickey* and *mike* are headwords of their own and are unchanged (and pinned).
   - *besmirch*: not in the dictionary, so the letter-to-sound model put the primary stress on *be-*
     (`bˈɛsməɹʧ`). Reviewed additions for the word and its three other forms (*besmirched*, *besmirches*,
     *besmirching*, which an addition does not derive): `bəsmˈɜɹʧ`, which is misaki's own entry. **Systematic
     finding, not fixed**: the letter-to-sound model also stresses *be-* (or garbles it) in most of the 22 unlisted
     *be-* words that were probed (*bedew*, *bedim*, *begrime*, *benumb*, *bestir*, *bestrew*, *betroth*, *besmear*,
     *bejewel*, *bewail*), where the dictionary's own *be-* words stress the root. A productive *be-* prefix rule
     matched the listed pronunciation for only 82 of 154 dictionary words (53 percent; many are names or not the same
     word, as *behave* and *have*), after the *a-* prefix rule had been rejected at 38.5 percent, so no rule is
     adopted and no speculative list is added. Candidates for a later round, once a listener flags them or after
     review: *bewail*, *bestir*, *betroth*, *betrothed*, *benumb*, *bedim*, *befog* and *begrime*. Neither lexicon image
     nor heteronym data depends on these tables, so no gate moves. Locked in by tests of the forms, counters (the
     dictionary's own *beseech*, *bespoke*, *bedraggled*, *bestow*, *betray*, *bemoan*; *microphone*, *microwave*) and
     the pipeline goldens.
5. **Roman numerals after a designator noun, in *World War* and after capitals and a hyphen (flags 1 and 11).** The
   text analysis had no Roman numeral reading at all (documented as deferred), so *III* went to the letter-to-sound
   model (`iˈii`), and *AR-II* was one hyphenated compound that no rule matched (`ˈɑɹˌii`). A numeral is read as its
   cardinal only where it cannot be a word: a token of two or more capitals that is a strictly canonical numeral of
   value 2 to 39 (so *MIX*, *CIVIL*, *DID*, *LIVID*, *MI*, *DC*, *CD*, *MD*, *XL* and *LCD* never match), when the word
   one space before it is a singular designator noun of a closed list (*class*, *level*, *type*, *phase*, *chapter*,
   *part*, *volume*, *act*, *scene*, *stage*, *tier*, *grade*, *category*, *section*, *book*, *appendix*, *article*,
   *mark*; any letter case) or the words *World War* (the only place a single *I* counts); and after one to three
   capitals and a hyphen when at least one of the capitals is not a numeral letter (*AR-II*, *MK-IV*): the letters
   are spelled and the cardinal follows, no hyphen is left. Kokoro: `klˈæs θɹˈi` and `ˈA ˈɑɹ tˈu`. This reverses a
   documented deferral (the *Known Gaps* of the summary, the user guide, two identity rows of the number golden,
   which now read *World War two* and *Chapter four*). Deliberately **unchanged** (each pinned as a counter): single
   letters (*Vitamin C*, *Type D*, *Level V*, *Chapter I*, *Malcolm X*), regnal and name numerals (*Henry VIII*,
   *Elizabeth II*, *Pope John Paul II*, *Rocky II*, *Super Bowl LVII*, *Jr. III*, which still reads as `iˈii`), a
   context-free *IV*, values above 39, lower and mixed case, a plural designator (*Classes III*), and names such as
   *CD-ROM*, *AC-DC*, *WI-FI*, *X-ray* and *CD-II*. Reading the regnal forms needs a name list (*Rocky II* is
   "two", *Elizabeth II* is "the second"), so they are a follow-up decision, as are the designators that the closed
   list leaves out (*Title IX*, *Step II*, *Group III*, *Schedule II*) and the abbreviated *Vol. II* and *Ch. IV*.
   Two deviations from the plan, both pinned: a numeral at the end of a sentence (*Class III.*) is read, and
   *XM-VII* is not (a name made only of numeral letters is no name). An exhaustive test checks every string of one to
   four numeral letters (nothing changes without a designator) and the reader against all 19,607 strings of one to
   five numeral letters (exactly the 39 canonical numerals are accepted).
6. **An initialism on either side of a slash pair is spelled (flag 12).** *KIA* is in the initialism table and a lone
   *KIA* is spelled, but the tokenizer keeps *missing/KIA* as one token and the only rule for a slash pair emitted
   the slash alone, so neither side reached the initialism rule: the dictionary word *KIA* was read `kˈiəɹ` (the
   trailing `ɹ` is the dictionary's own `K IY1 ER0`). Each side of a slash pair of two or more letters is now decided
   by the initialism rule exactly as a token of its own (listed, or two to five capitals without a vowel; the
   shouting guard of the sentence; the plural `s`) and is emitted as its own spelled span, the slash keeping its own
   span: `slˈæʃ kˈA ˈI ˈA`. It also reaches *KIA/MIA*, *KIA/WIA*, *DOA/POW*, *CEO/CFO* and *TV/PC*. No table was
   added (Text.En has no pronunciation lexicon, so the initialism table stays the one source). Unchanged and pinned:
   *he/she*, *and/or*, *either/or*, *km/h*, *A/V*, *I/O*, *NASA/ESA*, *1/2* and a shouted *US/IT* sentence.
   **Not done**: the hyphen pair (*POW-MIA*, *KIA-MIA*) still reads as before (`kˈiəɹmˌiə`). A hyphen between two
   capital groups is also *CD-ROM*, *AC-DC* and *WI-FI*, and it interacts with the prefix rule (*pre-SCP*), so it
   needs its own decision.
7. **An auxiliary after a subject is the auxiliary reading (flag 2).** In a sentence with a name as the subject of *does
   have* after a comma adverbial the word *does* was read as the plural of *doe* (0.71), as `dˈOz`. The tagger said
   *auxiliary* (correct); the model did not follow, because the training data has 394 rows of *do* as a verb against 39
   of *doe* as a plural, almost all *does not* or *doesn't*, and none with a name as the subject of *does have*: after a
   comma adverbial any name gave 0.61 to 0.73 for the noun, while the same sentences without the adverbial, and pronoun
   subjects, were right. General rule: a word that the tagger tags `AUX` directly after a subject (a proper noun, a noun
   or a non-possessive pronoun) gets the context prior (ln 9, the fifth cue prior of the classifier) on every reading
   whose part-of-speech hint includes `AUX`. It is blocked after a determiner, number, adjective, preposition,
   conjunction or possessive and at the start of a sentence, where the word is a noun (*the does*, *two does*, *of
   does*, *their does*). It is expressed through the hint, not the word, but today only *do* as a verb has the hint, so
   the cue acts on one word by construction. The model, the training data and the training record are unchanged
   (`train --check` stays green); the sentence is never a training row. It is regression overlay row `reg-0537` (origin
   `listening`), with an analyzer-test positive (`reg-0538`) and counter (`reg-0539`); in the model-only column the
   first two are the plural, so the cue is what makes them right. Gates: regression 523 of 532 (98.31 percent), 0 fixed
   and 0 broken on all four gate sets, dev unchanged at 3,083 of 3,235, one right natural holdout reading moved to the
   highest confidence band. **Known residuals, not fixed and not claimed**: *Two does grazed near the fence.* (read as
   the verb at 0.60; the tagger says `AUX` after a number) and *Wild does and fawns graze at dawn.* (the verb at 0.61,
   after an adjective); the cue is blocked there on purpose, and fixing them is a model or training decision. **Decision
   for the owner**: the seed study of the recipe now gives 9,604 basis points for the 532 regression rows (all five
   seeds read the three new rows right), while the recorded threshold stays 9,601, because adding rows is a data change
   and not a recipe change (three basis points more lenient than the rule). Moving it means changing the trainer's
   default, `training.json` and the record together.
8. **Telephone numbers are a class; the hyphen between other digit groups is the word *dash* (flags 4 and 5, and
   an owner decision).** The investigation of `SCP-049-2` and `049-2` found two readers that gave the same digit-group
   boundary different results: the numeric reader left the hyphen of `049-2` between two spans, and Phonemes.En turned
   a hyphen between two replacements into a pause mark (a dash for Kokoro, a comma for Piper); the letters-and-digits
   reader gave each later group of `SCP-049-2` a span that started at its hyphen, so no boundary was left and the
   groups ran together. It was a text analysis inconsistency, not a rendering one (both voices behave alike). The
   owner wanted the spoken word *dash* in both (*zero four nine dash two*, with no dash between the letters and the
   first number), which **reverses the documented behavior** that a hyphen between replaced digit groups is a pause
   (*Listening Fixes*, item 4, and *Listening Fixes 9*, item 4). Two changes, in this order:
   - A **telephone number is its own class**, recognized first, in closed layouts checked by length and grouping: the
     local `567-8901`; ten digits as 3, 3 and 4 with all hyphens or all periods and an optional country prefix 1; the
     same with the area code in brackets; and an international number (a plus sign, a country code of one to three
     digits without a leading zero, at least two more groups separated by spaces, hyphens or periods, 8 to 15 digits
     in all; `+1` needs exactly 3, 3 and 4). Each group is read digit by digit in a span of its own and the plus sign
     is spoken *plus*; the hyphens, brackets and spaces between the spans stay as written, so Phonemes.En pauses at a
     hyphen between two replaced groups and at a bracket, as before. The old reader of an area code by look-behind is
     removed.
   - A hyphen with a digit on both sides that is not part of a telephone number, a date or a range is the word
     *dash*, in a span of its own, and each group is its own number span: `049-2`, `035-04`, `123-45-6789`, `1-2-3-4`
     and, after letters, `SCP-049-2`, `MK-12-3`, `SCP-035-04-1`. Kokoro: `... zˈɪɹO fˈɔɹ nˈIn dˈæʃ tˈu`. The hyphen
     between the letters and the first number (`SCP-049`) and before a letter group (`SCP-093-T2`, `SCP-049-2-A`) is
     still not spoken. Unchanged and pinned: ranges (`5-10`), year ranges (`1990-1995`), scores (`3-2`), the
     range-looking `12-3456` (still read as a range, a follow-up decision), dates, `12-year-old`, `033-D`, `SCP-184`.

   Known limits (each is tested): spaces and periods are **not pauses inside a phone number**. The only pause sources
   are a hyphen between two replaced groups and a bracket, because a bare period between two spans would end the
   sentence and a pause mark in a spoken text would break the documented convention that it holds letters and spaces
   only, so `+44 20 7946 0958` and `234.567.8901` run on (this only partly matches a request for short pauses at
   spaces). A dotted number of exactly 3, 3 and 4 digits is a phone number, so a version number of that shape
   (`123.456.7890`) is read as one; other dotted shapes keep the version and address reading. An international number
   other than `+1` takes any grouping of 8 to 15 digits, and a following digit group after a space is absorbed
   (`+44 20 7946 0958 5`); `+1` is exact, so a number after it is not. A number must start a word (`$555-1234` is not
   a phone number and reads as digit groups with a *dash*), and `(234)567-8901` inserts nothing after the bracket
   (both renderers pause there). Other short digit-group shapes also get the *dash* (`5-3-1`). Two earlier notes of
   this document were amended to point here.

**Measured effect on the goldens and gates.** The Kokoro and Piper pipeline goldens grew from 45 to 57 sentences (12 new
rows: the flagged sentences `g01` to `g11` and one phone-number row `h01`; the `g` rows are sorted), and exactly two
existing rows per file were regenerated, `f03` and `f04` (`035-04` and `035-09`, where only the hyphen pause became
*dash*). The Phonemes.En goldens changed in one Kokoro row (`s083`, item 3); its sentence, readings, Piper and compound
goldens are unchanged. The number and normalization golden rows gained the cases above and changed in six (the two
Roman numeral identity rows and four rows where the hyphen became *dash*). The Text.En trainer gates pass (`check-data`,
`train --check`, `evaluate --check --gate`) with the flips and the threshold decision of item 7. The `does` sentence is
an overlay row, not a pipeline row (it pins the model's reading, not the phonemes). Not measured by listening: the
owner's pass over these 13 rows is the acceptance test.

### Listening Fixes 11

The eleventh round (Kokoro v1.0, voice `am_adam`, three more files of SCP articles: 17 rows) was triaged by actual
cause. This section records the fixes made in Phonemes.En (the rendering rules and the lexicon tables), the flags that
turned out to be behavior of the voice (item 9), the decision on the identifier digits (item 10) and where the fixes of
Text.En are recorded (item 11). Every row was first reproduced exactly (the phoneme column equals what
the library's own analyzer options and the Kokoro renderer give) and each fix is its own commit with its own tests,
goldens, requirement, design and verification text. The reference engines (espeak-ng and misaki's lexicon) are not
installed on every machine; where a rule below says it was checked against them it was a local oracle comparison only
and nothing of their output is committed. The listener's next pass is the acceptance test.

| Flag (file, row) | Text | Cause | Change |
| --- | --- | --- | --- |
| 5-1 | `try to.` | reduced `to` stranded before the final mark | item 1 |
| 5-4 | `beyond` | unstressed `IH` before a vowel is a schwa (Kokoro) | item 2 |
| 5-2 | `tsunamis` | plural of a listed word ending in a vowel letter blocked by the `is` guard | item 3 |
| 5-5 | `vehicle` | CMUdict lists the `h` first | item 5 |
| 7-4 | `VTOL` | an acronym read as a word was spelled | item 6 |
| 7-3 | `Zhu` | the dictionary lists the pinyin *zh* as `ZH` | item 8 |
| 7-8 | `succubi` | Latin plural the dictionary lacks, guessed with the stress on the second syllable | item 7 |
| 7-6 | `AICs` | plural of an initialism guessed as a word | item 4 |
| 7-7 | `AIC` | correct (spelled); locked in with 7-6 | item 4 |
| 5-3, 7-2 | `Nine.`, `“Morning.”` | a tail artifact of the voice `am_adam` on a one-word line | item 9 |
| 5-6 | `SCP-2000` | four digits of an identifier read digit by digit (Text.En) | item 10 |
| 7-1, 7-5, 5-7, 5-8, 6-1 | `O5-2` and four more | Text.En | item 11 |

1. **A stranded `to`, `has` or `than` keeps its full form (flags-5 row 1).** A sentence that ends in a stranded `to` was
   spoken with the reduced `tə` before the final period in Kokoro and in Piper: the shared weak-form table decides from
   the next word only and has no notion of a word at the end of its phrase, so the reduced `tə` stood alone before the
   final period and was heard as "tuh". General rule: a function word of the table whose weak form has a reduced vowel
   where the dictionary form has a full one is spoken in its dictionary form, with its stress, when it is stranded (a
   clause mark, a dash or a closing mark follows, or the text ends). Over the whole table the words whose weak form
   differs from the dictionary form in vowel quality are `to`, `has`, `than`, `an`, `a`, `the`, `your` and `because`;
   only `to`, `has` and `than` can end a phrase (`she has.`, `taller than.`), so the rule acts on exactly those three.
   All other words of the table keep a full vowel in the weak form and differ from the dictionary form only by the
   missing stress mark, so a stranded one is not misheard as another vowel; stressing every stranded pronoun or
   auxiliary would move the prosody (an object pronoun at the end of a clause is normally unaccented) and change many
   goldens for no flagged evidence, so they are deliberately left alone. A straight quote and an opening mark do not
   strand the word (`to (go)` keeps `tə`). Checked against a local espeak-ng (not committed): it writes a stranded `to`
   with its full vowel (`tuː`, without a stress mark) and a stranded `has` as `hˈæz`, but keeps the reduced `ðɐn` for a
   stranded `than`; the rule gives the dictionary stress to all three in both voices, a deliberate simplification (one
   rule, no listener evidence for a difference, and a stranded `than` is rare). Locked in by unit tests of both
   renderers (the flagged class, `has` and `than`, `to` before `!`, `…`, `?`, `]`, `}` and a closing quote; counters:
   `to go`, `to eat`, `going to the store`, `to (go)`, and stranded `of`, `at`, `for`, `from`, `can`, `was`, `it`,
   `him`, `the`) and by row `i01` of the Kokoro and Piper pipeline goldens. No existing golden row changed.

2. **An unstressed `IH` before another vowel is the lax `ɪ` in Kokoro (flags-5 row 4).** The dictionary has `beyond` as
   `B IH0 AA1 N D`; the Kokoro rule reduced every unstressed `IH` that is not before `NG`, a final `K`, `V`, `JH` or
   `SH`, an inflection ending or a word-initial `K`, `G`, `N` to a schwa, so `beyond` was `bəˈɑnd` and the voice said
   "bond". The same fault of the unstressed `IY` was fixed earlier (*Listening Fixes 10*, item 3); the lax `IH` was not
   covered. Rule: an unstressed `IH` directly before another vowel (hiatus) is the full lax `ɪ`: `bɪˈɑnd`. The
   dictionary writes the hiatus vowel as `IY0` almost everywhere, so the rule is tiny: rendering every dictionary
   pronunciation before and after (133,971 of them) differs in exactly eight pronunciations of seven words (*beyond*,
   *vitiate*, *snappiest*, *semiautomatic*, and three names such as *Apia*), only in Kokoro. The Piper
   rendering already wrote the lax `ɪ` (`bɪˈɑːnd`) and is unchanged; a local espeak-ng writes *beyond* with a glide
   (`bᵻjˈɔnd`), which is not adopted. The symbol is the lax `ɪ` the rest of the table uses (the tense `i` was not chosen
   because the vowel is the dictionary's `IH`); the misaki lexicon was not available to compare the symbol. Locked in by
   a unit test of those words with counters (*create*, *react*, *geometry*, *physiology*, *idea*, *quiet*, *exit*,
   *damaged*, *English*, *magic*, *active*, *reanimating*) and row `i03` of the Kokoro and Piper pipeline goldens. No
   existing golden row changed (the Phonemes.En sentence, renderer and compound goldens are unchanged).

3. **The plural of a listed word that ends in a vowel letter is derived (flags-5 row 2).** The dictionary lists
   `tsunami` (`T S UW0 N AA1 M IY0` and a variant) but not `tsunamis`; the plural guard of `Morphology.TryDerive` (no
   plural on a word that ends in `ss`, `us` or `is`, for *glass*, *virus*, *analysis*) refused it, so the
   letter-to-sound model guessed `T S UW1 N AH0 M IH0 S`, the vowel of *sun* in the second syllable. The guard is
   audited by `measure-morphology` and its test gate and stays; a separate path, `TryDeriveVowelFinalPlural`, takes a
   lower-case word that ends in `is` or `us` whose stem (the word without its `s`) is a listed word: it is the stem with
   the plural ending (`tsunamis`, `yetis`, `yogis`, `delis`, `origamis`, `emus`, `tofus`, `gnus`; the apostrophe form
   `tsunami's` was derived already). Measured over the dictionary's own words that end in `is` or `us` and have a listed
   stem ending in `i` or `u`: the rule reproduces 64 of 179 `-is` words and 12 of 40 `-us` words (`taxis`, `skis`,
   `safaris`, `wikis`, `gurus`, `haikus`, `menus`), and the others are mostly names (*Willis*, *Alexis*) that are listed
   and so never derived, plus a few common words with their own entries (*basis*, *this*), so the rule is applied only
   to a word that the dictionary and the additions lack and that is not written with a capital. A capitalized plural at
   the start of a sentence stays on the letter-to-sound path (the pronouncer cannot tell it from a name; this limit was
   lifted in the word probe round: the rule now also applies to a capitalized word, and not to a word written as an
   initialism, after a measurement over the 48,746 distinct spellings of the text corpora in which only `Tsunamis`
   changed, and `tsunami` itself lost its audible *t*). `-us` words are part of the same rule; restricting it to `-is`,
   the flagged class, remains possible if a later measurement shows a regression. `measure-morphology` is unchanged.
   Locked in by unit tests of the derivation and of the pronouncer (the plurals, the listed words that must not change:
   *taxis*, *menus*, *Willis*, *Paris*, *Alexis*, *bonus*, *status*, *gurus*, *basis*, *analysis*, *virus*, *campus*,
   *glass*, and the capitalized form), renderings of both voices, and row `i02` of the Kokoro and Piper pipeline
   goldens. No existing golden row changed.

4. **The plural and the possessive of an initialism are spoken like the stem (flags-7 rows 6 and 7).** `AIC` is not
   listed and has a vowel, so the pronouncer spells it by the letter names (row 7, correct). `AICs`, `AIC's` and `AICs'`
   are not all capitals, so they fell through to the letter-to-sound model (`EY1 IH0 K S`, `EY1 K S`): a nonsense word
   in a sentence with *most AICs* before a verb. The same fault hit `GIFs` (`G IH1 F S` while `GIF` is spelled), `UAVs`
   (`Y UW1 AE0 V Z`) and `USGS's`. Text.En cannot decide it (it handles only vowel-less or listed stems), so it is
   decided in the phonemizer: a word of two to five capitals with a vowel (the existing initialism shape, not only
   Roman numeral letters) followed by a lower-case `s`, `'s`, `’s` or `s'` is the pronunciation of the stem, taken by
   the same priority list (a reviewed word, else the letter names), plus the ending by `Morphology.Apply` (`Z` after
   `C`, `IH0 Z` after `S`), with the stem's source. The branch comes after the morphology, prefix, British spelling and
   place-name steps (so a stem that is a word keeps its morphology: `NASAs`, `LEGOs`, `UFOs`, `OKs`, `ABCs`, `CEOs`) and
   before the initialism and letter-to-sound steps; the stem's decision is reused, not re-implemented, so a later
   reviewed word (an acronym read as a word) carries its plural by construction. Measured by rendering the probe
   words before and after: only `AICs`, `AIC's`, `AIC’s`, `AICs'`, `GIFs`, `UAVs`, `USGS's` and `USGSs` changed; one
   capital (`Is`, `As`, `Its`), no vowel or Roman numeral letters only (`PCs`, `CDs`, `IDs`), other case patterns
   (`PhDs`, `iOS`), the shouted `AICS` and the lower-case `aics` are identical. Locked in by a pronouncer test (the
   plural equals the stem and the ending, the controls keep their source), renderings of both voices and rows `i08`
   and `i09` (flags-7 rows 6 and 7) of the Kokoro and Piper pipeline goldens. No existing golden row changed.

5. **`vehicle` has no `h` (flags-5 row 5).** CMUdict lists `vehicle` and `vehicles` as `V IY1 HH IH0 K AH0 L` first and
   `V IY1 IH0 K AH0 L` second, `vehicle's` only with the `h`, and `vehicles'` as `V EH1 HH IH0 K AH0 L Z` (a wrong vowel
   as well); the pronouncer takes the first variant, so the listener heard *vee-hi-cle*. No principled preference rule
   exists: of all the words of the dictionary with a non-initial `HH`, `vehicle` and `vehicles` are the only ones whose
   variants differ exactly by that `h` (*vehement* differs in stress too), so a rule would act on exactly two spellings.
   **A narrow, reviewed correction, not a rule:** four rows of `lexicon-corrections.tsv` (`vehicle`, `vehicle's`,
   `vehicles`, `vehicles'`) with the dictionary's own second variant (American speech drops the `h`; the adjective
   *vehicular* keeps it). A correction replaces every variant and the morphology reads the dictionary alone, hence the
   two possessive rows. The shipped-table test now requires that a row differs from the first variant the dictionary
   lists (the one the pronouncer would take) instead of from every variant, because the correction of `vehicle` is the
   dictionary's second variant. Counters (unchanged): *vehicular*, *vehement*, *vehemently*, *behemoth*, *prohibit*, and
   the test over every dictionary word, which lists the four rows among the words that are not pronounced as listed.
   Locked in by a pronouncer test, renderings of both voices (Kokoro `vˈiəkᵊl`) and row `i04` of the Kokoro and Piper
   pipeline goldens. No existing golden row changed.

6. **`VTOL` is read as a word (flags-7 row 4).** `VTOL` has a vowel, so the text analysis leaves it, and the pronouncer
   spelled it (*V T O L*) because the initialism shape rule applies to an unlisted word written in capitals and no
   reviewed word reading existed. The mechanism for an acronym read as a word is the additions table (`covid`, `hvac`,
   `iso`, `jpeg`, `lidar`, `uefa`), so `vtol` (`V IY1 T AA2 L`, VEE-tol; Kokoro `vˈitˌɑl`) and `evtol`
   (`IY2 V IY1 T AA2 L`, with `evtols` and `evtol's`, because the morphology reads the dictionary alone and the
   mixed-case form is not an initialism shape) are added. **A narrow, reviewed fix:** the plural and the possessive of
   `VTOL` come free from item 4 (the stem's own decision plus the ending), which is why item 4 precedes this one; `STOL`
   is listed by the dictionary already and `VSTOL` is left out (no listener evidence; a speculative list is what an
   earlier round refused). Locked in by a pronouncer test (the forms, a pronouncer without the additions that still
   spells `VTOL` and guesses `eVTOL`, counters `VSTOL`, `USGS` spelled and `STOL`, `TOL` listed), renderings of both
   voices and row `i06` of the Kokoro and Piper pipeline goldens. No existing golden row changed.

7. **`succubi` and `incubi` are reviewed additions (flags-7 row 8).** Neither `succubus` nor `succubi` is in CMUdict
   (the hypothesis that `succubus` is listed was wrong). The letter-to-sound model reads the singular right
   (`S AH1 K Y AH0 B AH0 S`) but guessed the plural as `S UW0 K UW1 B IY0`, with the stress on the second syllable, and
   `incubi` as `IH2 NG K UW1 B IY0`; the listener expected the start of the word to sound like *succubus*. **A narrow,
   reviewed fix:** `succubi` (`S AH1 K Y AH0 B AY2`; Kokoro `sˈʌkjəbˌI`) and `incubi` (`IH1 N K Y AH0 B AY2`), with the
   final `AY2` that the dictionary writes in *stimuli* and *nuclei*. A derivation rule `-us` to `-i` was measured in the
   planning of this round and rejected: of the 940 `-us` words of the dictionary only 57 have a listed `-i` word, and
   those are mostly names (`campus`/`campi`, `marcus`/`marci`; only *fungi*, *cacti*, *alumni*,
   *stimuli*, *nuclei* and *magi* are Latin plurals), so the English `-i` plural is not productive; *papyri*
   stays an addition for the same reason. The stress of the singular `incubus` (the model guesses it on the second
   syllable, `IH2 N K Y UW1 B AH0 S`, where the standard is the first) is observed but not changed: no listener flagged
   it. Locked in by a pronouncer test (the two plurals in any case, the model's guess without the additions, the
   singulars and the dictionary's own Latin plurals unchanged), renderings of both voices and row `i10` of the Kokoro
   and Piper pipeline goldens. No existing golden row changed.

8. **`Zhu` is read with `JH` (flags-7 row 3, an owner decision).** CMUdict lists the name as `ZH UW1`, a single variant
   from its name list (Kokoro `ʒˈu`); the triage first recorded it as report-only, because a rule cannot choose between
   `ZH` (the dictionary's value for the pinyin), `JH` and `Z` for a Chinese name. The owner then decided on the standard
   English approximation of the Mandarin pinyin *zh*, which is `JH` (the BBC pronunciation guides render *Zhou* as
   *Joe*): `zhu` is corrected to `JH UW1` (Kokoro `ʤˈu`). **A narrow, reviewed fix, not a pinyin rule:** the other
   dictionary names with the pinyin *zh* (*Zhou*, *Zhao*, *Zhang*) are unchanged until a listener flags them. The table
   has lower-case words only and cannot hold the capitalized name alone, so the lower-case word and every case of the
   letters follow (`zhu` is only a name); this limitation is accepted and recorded. The possessive `zhu's` and the
   plural `zhus` are additions (the morphology reads the dictionary alone; a capitalized plural that ends in `us` is
   guessed by the letter-to-sound model). Locked in by a pronouncer test (any case, the forms, a pronouncer without the
   table that keeps `ZH`, the other `zh` names unchanged), renderings of both voices and row `i11` of the Kokoro and
   Piper pipeline goldens. No existing golden row changed.

9. **A one-word line has a tail artifact in `am_adam`: voice behavior, nothing changed (flags-5 row 3, flags-7 row 2).**
   `Nine.` was heard as "nine-t" and `“Morning.”` as "morning-t". The phonemes are right (`nˈIn.` and `“mˈɔɹnɪŋ.”`), so
   the front end is not at fault, and an engine run of the real Kokoro graph (the int8 model, with the production style
   row, which is the token count; a scratch program outside the repository, not committed) found where the sound comes
   from. For `Nine.`, `Morning.`, `Mine.`, `Running.` and `Eight.` the waveform of `am_adam` ends, after the voiced
   part, with a noise-like high-frequency burst of 60 to 90 ms, 25 to 30 dB below the speech peak, which is a plausible
   *t*. The burst is absent for `Seven.`, `Ten.`, `Fine.` and `Yes.` and for every longer sentence tried
   (`The answer is nine.`, `I counted nine.`, `Nine times nine is eighty-one.`). Four findings exclude a front-end or
   engine cause: (a) the last sample is exactly zero and about half a second of silence follows the call, so there is no
   abrupt cut and no missing end padding; (b) the burst is present without the final period (`Nine`, `Nine!`, `Nine,`),
   so it is not the `.` token; (c) it belongs to the voice: the same graph with `am_michael` and `af_heart` has no burst
   on `Nine.`, `Morning.`, `Mine.` and `Running.` (only the legitimate *t* of `Eight.`), while `bf_emma` has a different
   noisy tail; (d) forcing a longer style row (15, 30, 60 and 120 instead of the token count) moves the burst but does
   not remove it, so the style lookup mirrored from the reference pipeline is not the cause. **Decision: no change.** An
   end trim or a fade would be a hack for one voice and unaudited; the engine stays as it is. For the listener: a line
   of one short word in `am_adam` carries a tail artifact, the other voices do not. An envelope and spectral analysis is
   evidence, not hearing: the Proofreader could not confirm the artifact perceptually, and the owner's next pass is the
   acceptance test. Follow-up: the item was reopened and fixed in *Listening Fixes 15* (the burst is not exclusive to
   `am_adam`, and a cap of the duration of the final sound removes it).

10. **The four digits of an identifier are read in year style (flags-5 row 6, a Text.En change on an owner decision).**
    `SCP-2000` was read digit by digit, because `AlphanumericTokenRecognizer` reads a run of one to three digits without
    a leading zero as a cardinal and every other run digit by digit (`SCP-579` is *five hundred seventy nine*, `SCP-049`
    is *zero four nine*, and `SCP-2000`, `SCP-2639` and `SCP-9999` were all digit by digit). The triage put four options
    to the owner: keep it (an identifier is a designation), the cardinal for any four digits
    (`twenty-six hundred thirty-nine` is awkward), year-style pairs, or a hybrid. The owner decided that a person says
    `SCP-2639` as *twenty six thirty nine* and `SCP-2000` as *two thousand*, so the outcome is **year style for every
    four-digit group of an identifier that has no leading zero**: `SCP-2639` is *twenty six thirty nine*, `SCP-4715`
    *forty seven fifteen*, `SCP-1900` *nineteen hundred*, `SCP-1001` *ten oh one*, `SCP-9999` *ninety nine ninety nine*;
    the shared year verbalizer's convention for a thousand plus one to nine from 2000 up, and for a whole thousand, is
    the cardinal (`SCP-2000` is *two thousand*, `SCP-3008` *three thousand eight*, `SCP-1000` *one thousand*). It
    applies to every identifier digit run, not only `SCP` (`RTX4090` is *R T X forty ninety*, `M1911` *M nineteen
    eleven*). Unchanged: a run of three digits (a cardinal), a leading zero (`SCP-049`, `SCP-0123`: digit by digit), a
    group of five or more digits (not an identifier group: the token is left as written), and the digit-only hyphen
    groups (`049-2`). The effect on the goldens is one changed row of the Kokoro and Piper pipeline goldens (`f03`,
    `SCP-4715`, reviewed with a word diff), plus the new row `i12` (the flagged sentence, Kokoro
    `ˈɛs sˈi pˈi tˈu θˈWzᵊnd`). The design and the tests are in the Text.En components (`alphanumeric-token-recognizer`,
    `number-verbalizer`).

11. **The other flags are Text.En changes, recorded with their own components.** `O5-2` (flags-7 row 1) was left as
    written because the name before the hyphen has a digit; an identifier name before a hyphen and digit groups now says
    *dash* (`O five dash two`; row `i05`). `around 1989,` (flags-7 row 5) was a cardinal because *around* was a quantity
    cue; an approximator no longer decides year or quantity, the possessive of a year is a year, and a year cue makes a
    four-digit number from 2100 to 2999 a year (a policy extension, its own commit; row `i07`). `everyone present`
    (flags-5 row 7) and `Mobile Task Force` (flags-5 row 8) are wrong heteronym readings fixed by two cue priors of the
    heteronym classifier (the postnominal adjective cue, and a deliberately narrow unit-modifier cue), recorded with
    their evidence, flips and gates in the trainer's `RUN-LOG.md` and the `heteronym-classifier` design. `affects`
    (flags-6 row
    1) is **not fixed**: the part-of-speech tagger tags the verb of an object-gap relative clause as a plural noun and
    the model trusts the tag at 1.00, which no cue prior can overcome; it is recorded as a known residual in the run log
    and as a failing row of the regression overlay.

**Measured effect on the goldens and gates (this round).** The Kokoro and Piper pipeline goldens grew from 57 to 69
sentences (rows `i01` to `i12`; one existing row, `f03`, changed because of item 10) and the Phonemes.En sentence,
readings, renderer, letter-to-sound and compound goldens pass unchanged. The Text.En
evaluation record changed for the two heteronym cues (regression overlay 531 of 541 with the known miss, independent
holdout 1,883 of 1,972 with one fixed row, no broken row); the thresholds of the statistical gate are unchanged.

### Listening Fixes 12

The twelfth round (Kokoro v1.0, voice `am_adam`, four more flag files: 25 rows) was triaged by actual
cause, every row first reproduced exactly (the phoneme column equals what the library's own analyzer options and the
Kokoro renderer give, with the source of each word). This section records the fixes made in Phonemes.En (the first
pass of the round); the heteronym and normalization flags of the round are Text.En changes recorded with their own
components. Each fix is its own commit with its own tests, goldens, requirement, design and verification text; the
pipeline goldens got the rows `j01` onward. The listener's next pass is the acceptance test.

| Flag (file, row) | Text | Cause | Change |
| --- | --- | --- | --- |
| 1-1 | `legit` | the dictionary lists the name first | item 1 (narrow) |
| 1-2 | `figuratively` | the dictionary stresses the second syllable | item 1 (narrow) |
| 1-4 | `evacuate` | the dictionary lacks the glide its own forms have | item 1 (narrow) |
| 2-2 | `gravest` | the dictionary has the short vowel of the stem | item 1 (narrow) |
| 2-6 | `alchemist` | the dictionary lists the `CH` form first | item 1 (narrow) |
| 3-5 | `immeasurable` | the dictionary has `AE2 B` for `-able` | item 1 (narrow) |
| 1-5 | `erasure` | not in the dictionary | item 1 (narrow) |
| 2-1 | `servitor` | not in the dictionary | item 1 (narrow) |
| 3-4, 3-6 | `gibbous` | not in the dictionary | item 1 (narrow) |
| 2-3 | `alchemists` | the plural was derived from the dictionary's stem, not the corrected one | item 2 |
| 3-3 | `espied` | derived from the dictionary's `espy`, which lists only the name | item 1, item 2 |
| 3-7 | `obelisks` | `obelisk` is not in the dictionary | item 1, item 2 |
| 2-8 | `malevolence` | not in the dictionary; `malevolent` is | item 3 |
| 3-1 | `endurable` | not in the dictionary; `endure` is | item 3 |
| 3-2 | `hideousness` | not in the dictionary; `hideous` is | item 3 |
| 2-7 | `whereon` | not in the dictionary; fourteen siblings are | item 4 |
| 4-2 | `manœuvring` | the letter `œ` has no decomposition: the word was unsupported and skipped | item 5 |
| 1-6 | `anymore` | the Kokoro renderer wrote a schwa for the unstressed `IY` of `any` | item 6 |
| 1-7 | `fish sticks` | a long pause between the two words: the voice's own | item 6 (pinned, not changed) |

1. **Eleven narrow, single-entry fixes (a decision, not a rule).** Seven dictionary entries are corrected (`legit`,
   `figuratively`, `evacuate`, `gravest`, `alchemist`, `espy`, `immeasurable`) and four words added (`erasure`,
   `servitor`, `gibbous`, `obelisk`). Each was checked against the dictionary's own forms to show that it is isolated
   and no productive rule explains it: of the 41 `-ly` words whose stress disagrees with a listed stem all but
   `figuratively` are real shifts of the secondary stress (`necessarily`, `primarily`); of the 14 silent-e superlatives
   that disagree with stem plus `AH0 S T` the others differ only in a reduced vowel or a dropped syllable and `gravest`
   is the only one whose stem vowel disagrees; `evacuate` is the only entry without the glide that `evacuated`,
   `evacuating`, `evacuation` and `evacuee` have (only 15 dictionary words have `AH0` directly before a vowel, most of
   them legitimately); of 562 `-able` and `-ible` words 31 do not end in `AH0 B AH0 L` and only `immeasurable` is a
   clear error among the four `-able` words with a stressed or wrong vowel; and no suffix or prefix gives `obelisk`,
   `servitor`, `gibbous` or `erasure`. The same defect is in the listed `immeasurably` (`AE2 B`) and the listed `espy's`
   (the name); neither was flagged, so neither is changed (candidates for a later round).

2. **The morphology and the prefix rule read the reviewed corrections and additions as stems.** `alchemists` and
   `espied` were derived from the dictionary's own `alchemist` and `espy`, so a correction of the stem did not reach its
   forms; the forms of `mic`, `vehicle` and `zhu` were reviewed rows for the same reason. The stem lookup of the
   derivation is now the lookup of a word on its own (correction, dictionary, addition); a word that a table or the
   dictionary lists is never derived. Measured by pronouncing every distinct spelling of the repository's text corpora
   (29,388 spellings of `data/text-en`, the test data and the renderer corpora, case kept) before and after: one
   differs, `Alchemists`; the phonemizer's test over all 124,926 dictionary words still passes. Of the ten rows of the
   earlier rounds that this makes redundant (`mics`, `mic's`, `besmirched`, `besmirches`, `besmirching`, `evtols`,
   `evtol's`, `papyruses`, `papyrus's`, `zhu's`) the derived pronunciation equals the row's, so the rows are removed;
   `mic'd` (the derivation would be the contraction `M AY1 K AH0 D`) and `zhus` (the plural rule refuses a capitalized
   word that ends in `us`) stay as rows.

3. **Stress-neutral derived forms for unlisted words (a rule, measured ending by ending).** `malevolence`, `endurable`
   and `hideousness` are not in the dictionary but their stems are, and the letter-to-sound model guessed them
   (`hideousness` with the vowel of *how*); `detestable`, `unutterable` and `fearlessness` are the same class. The
   morphology now derives `-ness`, `-less`, `-ment`, `-able` and the nouns in `-ence` and `-ance` (of a stem in `-ent`
   and `-ant`) from the stem, with its stress. Each ending was measured twice. Against the dictionary itself
   (`measure-morphology`, exact agreement of the derived and the listed pronunciation): `-ness` 292 of 351 (83.2
   percent), `-less` 138 of 159 (86.8), `-ment` 181 of 189 (95.8), `-able` 232 of 236 (98.3), `-ence` 96 of 96 and
   `-ance` 46 of 46. Against the letter-to-sound model on its held-out words (the stem-family test split of
   `benchmark-lts`, the model trained on the training part only, a derivation or a guess counted right when it equals a
   listed variant): `-ness` 31 of 39 against 20, `-less` 8 of 11 against 6, `-ment` 18 of 18 against 10, `-able` 20 of
   22 against 11, `-ence` 6 of 10 against 3 and `-ance` 6 of 6 against 1 (the inflections of the same split: plural
   1,288 of 1,407 against 874, past 397 of 435 against 278, `-ing` 399 of 434 against 312). Adopted: all six, which
   clear the model by 18 to 83 points. Not adopted: `-ful` (8 of 10 against 7 of 10 on the held-out words, so a rule
   gains one word and adds the risk of the words whose stem changes, `beautiful`, `merciful`) and `-ible` (61 percent
   derived against 81 percent for the model on its training words in the planning measurement, one word right only by
   the rule and seven only by the model). An inflection always wins (the endings come after the inflections), a stem
   needs three letters (`unless`, `bless`), the `y` stem is tried before an `i` stem (72 of the 82 dictionary words that
   end in `ness` after an `i` have only a `y` stem, and a stem in `i` is mostly a name) and a listed word is never
   derived (`business`, `witness`, `harness`, `table`, `cable`, `unable`, `honest`, `interest`, `forest`, `harvest` and
   the others are the dictionary's). Corpus effect, before and after over 29,388 distinct spellings of the repository's
   text corpora: 44 differ, 29 only in the source (the pronunciation is the model's, now by the rule) and 15 in the
   pronunciation, twelve of them right where the model was wrong (`malevolence`, `findable`, `loveable`, `moveable`,
   `merriment`, `dutifulness`, ...) and three differences of a reduced vowel or of the stress of a dictionary stem
   (`overridable`, `unworthiness`, the double `L` of a compound that ends in a word in `l` plus `less`). The flagged
   `endurable` takes the first variant of `endure`, which has the *y* glide (`ɛndjˈʊɹəbᵊl`), a standard American
   variant.

4. **Archaic compounds of `here`, `there` and `where` (a closed class).** `whereon` is not in the dictionary, which
   lists fourteen compounds of this class (`hereby`, `herein`, `thereafter`, `thereon`, `whereupon`, ...) and lacks many
   more (`whereof`, `hereon`, `hereof`, `whereto`, `thereat`, `therefrom`, `therewith`, `hereunto`, ...); the
   letter-to-sound model guessed `whereon` as `W IH1 R IY0 AH0 N`. The adverb (reduced: `HH IH0 R`, `DH EH0 R`,
   `W EH0 R`) plus one of the prepositions `after at by for from in into of on to unto upon with under` with its primary
   stress reproduces the sounds of all fourteen listed compounds, the primary stress on the preposition in thirteen and
   the whole pronunciation in seven (the others differ in the stress digit of the adverb vowel or in `AO`/`AA`,
   `TH`/`DH`); `whereon` is now `W EH0 R AA1 N` (`wɛɹˈɑn`). It comes after the dictionary, the morphology and the
   prefixes, so a listed word is never touched; it is not a compound splitter (`therefore`, `whereas`, `wherever`,
   `hereditary`, `heretic`, `therapy` and `hereford` are untouched), and it applies to a word with a capital as well,
   since no name has the shape and a sentence may start with it. Over the 29,388 spellings of the text corpora four
   change (`hereto`, `hereunder`, `therefor`, `thereunder`) and over the 124,926 dictionary words none.

5. **Typographic ligatures and Latin letters without a decomposition are folded, not dropped (a general rule).** The
   flag `manœuvring` (missing-or-extra-word: *this entire word was skipped*) was not a tokenizer fault: `œ` is in the
   Latin Extended-A block, which the tokenizer accepts, but the pronouncer folded a word by canonical decomposition and
   mark removal, which cannot fold `œ` (it has no decomposition), so the word was unsupported, reported in
   `UnsupportedTokens` and left out of the speech. The same class silently dropped `Œdipus`, `cœur`, `Æ`, `Ø`, `ł`, `ð`,
   `þ` words, and `ﬁre` (the ligature is outside the tokenizer's letter ranges, so it was an unsupported run and the
   word `re`). The fold is now the compatibility decomposition (which spells out `ﬁ`, `ﬂ`, `ﬃ`, `ſ`, `ĳ`) plus a small
   table of the conventional transliterations of the letters that no decomposition reaches (`æ` `ae`, `œ` `oe`, `ø` `o`,
   `ł` `l`, `đ` and `ð` `d`, `þ` `th`, `ı` `i`, `ħ` `h`, `ŧ` `t`, `ŋ` `ng`, `ß` `ss`), and the tokenizer takes the
   presentation ligatures U+FB00 to U+FB06 as letters. `manœuvring` is `manoeuvring`, which the British spelling rule
   already reads (`mənˈuvəɹɪŋ`). A letter outside the Latin alphabet (Greek, Cyrillic) is still unsupported and
   reported, so the only text that is left out of the speech is text of another script. Over the 29,388 spellings of the
   text corpora and a list of Latin words with such letters, every word that was unsupported is now pronounced (95
   words, among them phoneme strings of the test data that contain `æ`, `ð` or `ŋ`, which a text would not normally
   hold) and no other pronunciation changes; over the 124,926 dictionary words none changes.

6. **The unstressed `IY` before the stress is a schwa only in a prefix (flag 1-6, a rule narrowed).** `anymore` is
   `EH1 N IY0 M AO2 R`; the Kokoro renderer turned every unstressed `IY` before the primary stress into a schwa except
   before a vowel and in an initial *pre-* (*Listening Fixes 10*), so it wrote `ˌɛnəmˈɔɹ`, which the listener heard as
   the vowel of *a* in the middle. The schwa is right for the prefixes *re-*, *de-* and *be-* and wrong for the `i` at
   the end of a first or later syllable of a word. The rule is now: a schwa when the `IY` is the first vowel of the word
   or when the consonant in front of it is `R`, `D` or `B` (the onsets of *re-*, *de-* and *be-*); every other
   unstressed `IY` before the stress is the tense `i` (`ˌɛnimˈɔɹ`). Measured by rendering every dictionary word before
   and after (124,926 words, Piper and ARPAbet output unchanged): 289 words change, every one only a schwa to `i` at one
   position: 26 *anti-* words (*antibiotic*, *anticlimactic*), 51 words of the combining forms *mini-*, *multi-*,
   *poly-* and their kin (*minicomputer*, *multicultural*, *polyvinyl*), and 212 names and other words (*anymore*,
   *transylvania*). Words that the dictionary does not list follow the same rule
   (*semicircle* is now `sˌɛmisˈɜɹkᵊl`). A first, wider attempt (previous vowel unstressed and onset `R`, `D` or `B`)
   was rejected because it changed *comprehend*, *prerecord* and *unrefined*; the first-vowel condition keeps the schwa
   of *unrestricted*, *predetermined*, *unbeknownst*, *comprehend*, *prerecord* and *unrefined*. A known residual: the
   initialism *bbc* (and *bbc's*) stays a schwa, because its second letter reads as the prefix *be-*. The reference
   lexicon is mixed for *re-*, *de-* and *be-* (see item 3 of *Listening Fixes 10*), so those still keep the schwa.
   Locked in by a test with 33 rows (positive: *anymore*, *antibiotic*, *minicomputer*, *semicircle*, *anybody*, ...;
   counters: the six words above, *relate*, *deny*, *begin*, *receive*, *deliver*), the unchanged Piper text, and the
   rows `j19` onward of the pipeline goldens (the existing rows did not change).

   **The other flags of the round that are not Phonemes.En changes.** `fish sticks` (flag 1-7, a pause between *fish*
   and *sticks* that the listener finds too long) renders as two plain words with no boundary mark (`fˈɪʃ stˈɪks`); the
   pause is the voice's own, so nothing was changed and the sentence is pinned as row `j20`. *I'd* with a stressed
   contraction (flag 1-3) is voice-only for the same reason and is not changed. The shouted-run and the heteronym flags
   (*read*, *reread*) are Text.En changes of the second pass of the round, recorded with their own components.

### Listening Fixes 13

The thirteenth round is one finding heard live through `speech-cli` (Kokoro v1.0, voice `am_adam`, 2026-12-07, no
Proofreader export): the ordinal day of a written date, *March 15, 2027*, was heard as "fufteenth". The same word is
spoken in `15 March 2027` (*the fifteenth of March*) and `15 Mar`, so it is one word-level defect and needs no Text.En
change. The cause was reproduced exactly (`fifteenth` is `F IH0 F T IY1 N TH` in the dictionary and the Kokoro rule for
the unstressed `IH0` wrote the schwa: `fəftˈinθ`), and the investigation showed that the class is the seven numbers
thirteen to nineteen in all their forms, in both voices, so the fix is one rule over the class.

1. **The seven numbers thirteen to nineteen, with their ordinals, plurals and possessives, have one pattern per renderer
   with a full first vowel (a rule over a closed set).** The dictionary writes these words inconsistently: the first
   vowel of `fifteen` and `sixteen` is the unstressed `IH0` (`sixteen's` has `IH2`, `sixteens` `IH1`), that of
   `eighteen` an `EY0`, `fourteen` and `nineteen` carry two primary stresses, and `seventeens` and `thirteen's` have
   `IY2` on `-teen`. A shared detector (`WordShape.IsTeenNumber`: one of the seven stems, which is a closed set because
   it is inherent in the names of the numbers, then `T`, a stressed `IY`, `N` and then nothing, `TH`, `Z` or `TH S`)
   replaced the Piper-only one. The shipped lexicon has exactly 25 matching spellings (a test enumerates the lexicon:
   `thirteen`, `thirteen's`, `thirteenth`, `thirteenths`, `fourteen`, `fourteens`, `fourteenth`, `fifteen`, `fifteen's`,
   `fifteens`, `fifteenth`, `sixteen`, `sixteen's`, `sixteens`, `sixteenth`, `sixteenths`, `seventeen`, `seventeens`,
   `seventeenth`, `eighteen`, `eighteen's`, `eighteens`, `eighteenth`, `nineteen`, `nineteenth`) and `routine`,
   `canteen`, `fortini` and `fortino` are not among them.
   - **Kokoro** (reference: the `us_gold` lexicon of misaki, measured locally and not committed): all 14 cardinals and
     ordinals are written as the first syllable with a secondary stress and the full vowel, and `-teen` with the primary
     stress, 14 of 14 entries. The renderer now writes exactly that for all forms: `fˌɪftˈin`, `sˌɪkstˈin`, `θˌɜɹtˈin`,
     `fˌɔɹtˈin`, `sˌɛvəntˈin`, `ˌAtˈin`, `nˌIntˈin`, the ordinals with `θ` and the plurals with `z`. Misaki lists no
     plural (it stems them) and writes `eighteenth` with a doubled `t` (`ˌAttˈinθ`), which is not adopted: the renderer
     writes `ˌAtˈinθ`. The `ˌ` right before the `ˈ` is deliberate for these words, where the general rule drops it.
   - **Piper** (reference: the espeak-ng en-us voice, measured on a developer machine with a throwaway Python
     environment outside the repository, nothing committed): espeak writes the same pattern for the cardinals, ordinals
     and plurals, the primary stress on the first syllable with the full vowel, no mark on `-teen`, except `seventeen*`,
     where `-teen` has a secondary stress (`fifteen` `fˈɪftiːn`, `fifteenth` `fˈɪftiːnθ`, `sixteens` `sˈɪkstiːnz`,
     `sixteenths` `sˈɪkstiːnθs`, `seventeenth` `sˈɛvəntˌiːnθ`, `eighteenth` `ˈeɪtiːnθ`; the same in isolation and in
     `the X people` and `March X, two`; after `the` the word `eighteen` is `ðɪ`, which is the weak-form behavior of the
     article and not this rule). The Piper renderer applied the rule to the cardinal only and chose the vowel of the
     stem from the dictionary's stress digit, so `fifteen` was `fˈᵻftiːn` (a reduced vowel under the primary mark) and
     `fifteenth` `fᵻftˈiːnθ`; now the stem vowel and the `-teen` vowel are treated as stressed when the vowel is chosen
     and the existing mark logic (primary on the first vowel, secondary on the last only in a word of more than two
     vowels) covers every form.
   - **Not changed** (pinned by a theory per renderer, expected values equal to the renderings before the change):
     `twenty`, `thirty`, `fifty`, `sixty`, `fifth`, `fiftieth`, `fifty-fifth`, `infinite`, `routine`, `canteen`,
     `fifteener`, `fifteenfold`, `nineties`, and the compound `fifteen-year-old` (a known limit: a hyphenated compound
     is one item whose phones end in another element; Piper receives the element starts, Kokoro does not, and the number
     inside it is not detected by either).

   Before and after, the 14 cardinals and ordinals (Kokoro: misaki gold in the last column):

   | Word | Kokoro before | Kokoro after (= misaki) | Piper before | Piper after (= espeak-ng) |
   | --- | --- | --- | --- | --- |
   | thirteen | `θˈɜɹtˈin` | `θˌɜɹtˈin` | `θˈɜːtiːn` | `θˈɜːtiːn` |
   | fourteen | `fˈɔɹtˈin` | `fˌɔɹtˈin` | `fˈɔːɹtiːn` | `fˈɔːɹtiːn` |
   | fifteen | `fəftˈin` | `fˌɪftˈin` | `fˈᵻftiːn` | `fˈɪftiːn` |
   | sixteen | `səkstˈin` | `sˌɪkstˈin` | `sˈɪkstiːn` | `sˈɪkstiːn` |
   | seventeen | `sˈɛvəntˈin` | `sˌɛvəntˈin` | `sˈɛvəntˌiːn` | `sˈɛvəntˌiːn` |
   | eighteen | `Atˈin` | `ˌAtˈin` | `ˈeɪtiːn` | `ˈeɪtiːn` |
   | nineteen | `nˈIntˈin` | `nˌIntˈin` | `nˈaɪntiːn` | `nˈaɪntiːn` |
   | thirteenth | `θˈɜɹtˈinθ` | `θˌɜɹtˈinθ` | `θˈɜːtˈiːnθ` | `θˈɜːtiːnθ` |
   | fourteenth | `fˈɔɹtˈinθ` | `fˌɔɹtˈinθ` | `fˈɔːɹtˈiːnθ` | `fˈɔːɹtiːnθ` |
   | fifteenth | `fəftˈinθ` | `fˌɪftˈinθ` | `fᵻftˈiːnθ` | `fˈɪftiːnθ` |
   | sixteenth | `səkstˈinθ` | `sˌɪkstˈinθ` | `sɪkstˈiːnθ` | `sˈɪkstiːnθ` |
   | seventeenth | `sˈɛvəntˈinθ` | `sˌɛvəntˈinθ` | `sˈɛvəntˈiːnθ` | `sˈɛvəntˌiːnθ` |
   | eighteenth | `Atˈinθ` | `ˌAtˈinθ` (misaki: `ˌAttˈinθ`) | `eɪtˈiːnθ` | `ˈeɪtiːnθ` |
   | nineteenth | `nˈIntˈinθ` | `nˌIntˈinθ` | `nˈaɪntˈiːnθ` | `nˈaɪntiːnθ` |

   Measured by rendering every one of the 124,926 dictionary spellings before and after (a throwaway script outside the
   repository): the 25 spellings above are the matched forms, and no other spelling is affected. In the Kokoro rendering
   all 25 change. In the Piper rendering only 19 of the 25 change: the six cardinals `thirteen`, `fourteen`, `sixteen`,
   `seventeen`, `eighteen` and `nineteen` were matched but already had the target form. Plurals and possessives, for
   example `fifteens` `fəftˈinz` to `fˌɪftˈinz` (Kokoro) and `fᵻftˈiːnz` to `fˈɪftiːnz` (Piper), follow the same
   pattern. The goldens that changed were regenerated only to obtain candidates and then reviewed line by line, the
   change being exactly the teen word: the renderer goldens `s006`, `s013` and `s022` (Kokoro) and `s013` and `s022`
   (Piper), the Kokoro pipeline goldens `s14`, `s17`, `f03` and `i07` and the Piper pipeline goldens `s14` and `f03`,
   and one new self-authored row `k01` in each pipeline golden (a written date with three teen numbers). The replay of
   the archived finding `L103-14` (`around 1989`, the year reading, which this row pins) changed by the stress of
   *nineteen* by design and was updated by hand. The aggregate oracle figures of this record (`renderers.tsv`) were not
   re-measured: they need a local espeak-ng and misaki, and the change touches 25 words.

   Out of scope and recorded as limits: the attributive stress shift of the numbers (*fifteen people*), the first
   element of a hyphenated compound in Kokoro (`fifteen-year-old` still reads `fəftˈin...`; passing the element starts
   to the Kokoro rules and applying the detector to the first element is a small change for a later round), misaki's
   doubled `t` of `eighteenth`, and the year readings (*nineteen ninety nine*), where the first syllable of the number
   now has the secondary stress of the rule instead of a primary one. The listener's next pass over dates and years is
   the acceptance test.

### Listening Fixes 14

The fourteenth round was a listening pass over generated sentences built from a word probe (words from public
dictionaries and from issue reports of other projects), not over a book: Kokoro v1.0, voice `am_adam`, on 2026-12-07,
with the CLI run from the main tree (`speak` from a file, built at main `bba10eb8` or later, before the fixes below).
The owner marked 17 items wrong and 13 fine. Every wrong item but one (item 6) was reproduced on the front end of this
branch before it was changed and recorded as `L115-01` to `L115-17` in the listening findings archive; the fine words
that the probe had suspected are its controls `L115-18` to `L115-25` (the batch number is provisional until the pull
request is opened). The sentences of the round are not stored. The item numbers below are the owner's.

- Item 5, `segue`: the first dictionary variant lacks the second syllable; a narrow correction to its second variant.
- Item 6, `lead` (verb): the phonemes are right (`lˈid`) and the sound is the voice's own behavior; nothing changed,
  recorded as `voice` (first recorded as declined, not reproduced, also through the whole multi-line file the owner
  used, where the audio of the sentence equals the sentence alone). The owner re-listened with the current build
  (`am_adam`) and heard the metal (*laid*) only for the verb in the middle of a sentence directly followed by *the*
  (`They lead the team.`, `She will lead the team.`); `Lead the team.` (sentence-initial), `She will lead.`
  (phrase-final) and the controls `She will guide the team.` and `She will read the book.` are fine. No front-end
  workaround was added (a respelling would move other words); listen again after a voice or model change.
- Item 12, `Tsunamis`: the vowel-final plural rule skipped a capitalized word, and the owner wants no audible t; the
  rule now applies to a capitalized word, and `tsunami` is a narrow correction.
- Items 13 and 14, `Henry VIII` and `Elizabeth II`: a regnal numeral had no reading; a closed list of ruler names and
  titles gives the and the ordinal.
- Item 15, `10m`: a glued strict letter unit was read digit by digit; it is meters by default and million before a
  counted noun.
- Item 16, `WWII`: spelled by an earlier decision; now World War two (abbreviation rows).
- Items 17 to 19, `Rep.`, `Govt.` and `Qty`: the abbreviation table lacked them; title and noun rows with guards.
- Item 20, `fwiw`: the lookup rejected lower-case forms; a closed list of chat abbreviations.
- Item 21, `A-list`: the first element went through the dictionary word a; a single letter first element is its letter
  name.
- Item 25, `tête-à-tête`: English compound stress on a French phrase; the last element is primary for a written à.
- Item 26, `Matisse`: wrong vowel and stress in the dictionary entry; a narrow correction.
- Items 28 to 30, `QWERTY`, `duvet` and `bas-relief`: not in the dictionary, or read as the plural of `ba`; narrow
  additions.

The fine items (`colonel`, `epitome`, `Worcester`, `Houston`, `wound`, `resume`, `read`, `papyrus`, `besmirch`,
`licentious`, `Volkswagen`, `Lesotho`, `midair`) were checked unchanged. The word probe had called `licentious`,
`Volkswagen`, `Lesotho` and `midair` defects; the owner overruled it, so nothing was changed for them. One defect found
while checking item 6 was not fixed in that batch: the metal noun *lead* used bare or as a modifier was read as the verb
with a low confidence (fixed in *Listening Fixes 17*, item 3, finding `L118-03`, class `heteronym-material-context`);
the remark that the idiom *took the lead* is read as the metal is not reproduced on the later build.

### Listening Fixes 15

A follow-up to item 9 of *Listening Fixes 11* (flags-5 row 3 and flags-7 row 2, findings `L103-03` and `L103-11`),
which had measured the tail artifact of a one-word Kokoro line and left the engine unchanged. No new flag was
reported: the item is reopened because the owner asked for a fix inside the Kokoro package and one that acts before the
decoder turned out to be measurable. The measurements were made with scratch programs outside the repository (not
committed) that run the real int8 graph on the CPU execution provider with the production style row (the voice row of
the token count) and the real pipeline, from the engine and from Python with the same token ids. Every figure below is
from those runs.

1. **The tail burst of a short Kokoro utterance is prevented by capping the duration of the final sonorant before the
   decoder (follow-up of item 9; `L103-03`, `L103-11`).**

   **Root cause.** Kokoro predicts, for every input token, a number of frames (a frame is 600 samples, 25 ms at 24 kHz)
   and the decoder renders that span. For the final sonorant token of a very short line the predictor gives 13 to 15
   frames (325 to 375 ms), far more than the voiced end of the sound needs, and the decoder fills the unvoiced remainder
   of the span with high-frequency noise: in `am_adam` `Nine.` ends with the voiced `n` decaying to about -33 dB below
   the speech peak and then about 80 ms of noise at -22 to -35 dB, with 0.73 to 0.99 of the energy above 3 kHz (a
   voiced frame has a small share). That noise is the "nine-t": the phonemes are right. It is present for `Nine.`,
   `One.`, `Morning.`, `“Morning.”` and `Good morning.` in `am_adam` (50 to 80 ms), for `One.` and `“Morning.”` in
   `af_heart` (40 to 60 ms) and, weaker and more gradual, for `Nine.`, `Morning.` and `“Morning.”` in `bm_george` (60 to
   90 ms), so the statement of item 9 that the other voices do not have it was too strong. It was measured up to 27
   tokens and not from 39 (every sentence of 39 to 80 tokens and three long controls were free of it).

   **Measurement before the fix** (the raw model output). Each cell is the share of the energy above 3 kHz in the last
   150 ms before the audible end of the audio (the last sample above 1 percent of the peak), the first-difference ratio
   of the same span (the share of the energy that a first difference keeps: about 0.02 for a voiced sound, 1 to 2 for
   noise), and the length of the audio:

   | Input (`am_adam`) | share above 3 kHz | first-difference ratio | length |
   | --- | --- | --- | --- |
   | `Nine.` | 0.78 | 1.02 | 31,200 samples |
   | `Morning.` | 0.66 | 1.16 | 32,400 |
   | `“Morning.”` | 0.71 | 1.24 | 34,200 |
   | `One.` | 0.49 | 0.32 | 27,600 |
   | control `Eight.` | 0.87 | 1.68 | 24,000 |
   | control `Catch.` | 0.79 | 1.24 | 29,400 |
   | control `Yes.` | 0.81 | 1.55 | 30,000 |

   A legitimate final obstruent has the same signature as the burst: the *t* of `Eight.`, the *s* of `Yes.` and the
   release of `Catch.` are as noise-like, as loud and as long as the "nine-t", so neither the level nor the spectrum nor
   the length of the noise can tell a burst from a consonant. A remedy that looks at the audio alone would cut the *t*
   of *eight*; the phoneme class of the end of the word has to decide. Also visible in the same measurement is the
   opposite artifact, which is a different problem: some voices give a final plosive or affricate no release at all in a
   one-word line (`bm_george`: `At.`, `Eight.`, `Catch.`, `Change.`, `Damage.`, `Yes.` all with 0.01 to 0.02 of their
   energy above 3 kHz), the missing final release reported upstream for words ending in *ge* and *ch* (hexgrad/kokoro
   issue 380, whose workaround is a trailing space and period). It was not flagged by the listener, is not the "t" of
   this item and is not addressed here.

   **Options that were tried and rejected.** All were run on the five lines that carry the burst in the three voices
   plus `Eight.` and `Yes.`:

   - (a) change the text: a trailing space token (the burst stayed in 5 of 10 pairs, a new 150 ms burst appeared in
     `Yes.`), a space and a period (the upstream workaround; stayed in 4 of 10, a new burst in `Good morning.`) or a
     second period (stayed in 2 of 10, a new burst in `Morning.`). They change the token sequence, so also the style row
     (the row is the token count) and the length, they only move the burst, and they can create one where there was
     none.
   - (b) one or three extra pad tokens at the end: stayed in 3 of 10 pairs and created new bursts in `Morning.` and
     `“Morning.”`, with the length changing by up to 125 ms.
   - (c) an energy detector in the audio (closed pull request 114): find the last run of noise-like frames after the
     voiced end, gate it by the phoneme (a part of at most 32 tokens that ends in a sonorant) and silence it with a
     release of the voiced end. It was built and measured to work (the burst was gone in every affected pair and every
     control was unchanged), but it needs a large detector with its own guards (a burst needs a voiced frame before it,
     a decaying tail may follow, a partial final frame, ...) and, after the owner listened to the pairs, the endings were
     heard as a harsh cut-off (first the 10 ms fade of the first version, and the owner judged the approach, with its
     longer release, a harsh cut-off as well). It was rejected by the owner and that pull request was closed.

   **The change (chosen).** The cause is the span that the duration predictor gives the token, so it is limited at its
   source instead of cleaned in the audio. The ONNX graph is extended (the derivation is part of bundle `b2`, see below)
   with an optional per-token input `max_duration` (`int64`, shape
   `[1, N]`, in frames, index 0 the leading pad) that limits the predicted frames of each token (a minimum with the
   prediction), and an extra output `duration` (the frames per token, a diagnostic); the weights are unchanged and, when
   every ceiling is non-binding, the waveform is bit-identical to the original graph's. `OnnxKokoroSynthesisEngine`
   feeds the input only when the loaded graph declares it, with a non-binding ceiling (about 1 million frames) for every
   token except the final spoken sonorant of a part of at most 32 tokens (the burst was found up to 27 and never from
   39), which is capped at 4 frames (100 ms). The index of that token comes from the new
   `KokoroPhonemeVocabulary.LastSpokenSonorantIndex` (through `KokoroPhonemePipeline.LastSpokenSonorantIndex`), which
   looks past the closing punctuation, quote marks, spaces and prosody marks and answers only when the last spoken
   symbol is a vowel, nasal, liquid or glide (the flaps stay out; a final obstruent keeps its release); a test
   classifies every symbol of the vocabulary in exactly one category so that a vocabulary change forces a decision. A
   graph without the input (the b1 graph, still installed on machines that have not downloaded the model again) is fed
   exactly the three old inputs and speaks as before.

   **Cap sweep** (4 voices, 5 lines each, 20 pairs; the share of the energy above 3 kHz in the last 150 ms before the
   audible end (the level under -70 dBFS), the decay time from -30 to -60 dBFS, and how much earlier the audible end
   comes than without the cap):

   | Cap | largest share above 3 kHz | decay min / median / max | audible end earlier (median, range) |
   | --- | --- | --- | --- |
   | none | 0.97 (median 0.13) | 70 / 103 / 200 ms | none |
   | 2 frames | 0.01 | 40 / 58 / 120 ms | 155 ms (80 to 220) |
   | 3 frames | 0.02 | 45 / 70 / 140 ms | 140 ms (70 to 200) |
   | **4 frames** | **0.01** | **35 / 70 / 125 ms** | **130 ms (70 to 190)** |
   | 5 frames | 0.02 | 50 / 70 / 135 ms | 120 ms (60 to 170) |
   | 6 frames | 0.03 | 50 / 85 / 145 ms | 110 ms (50 to 160) |
   | 8 frames | 0.17 | 50 / 78 / 175 ms | 80 ms (40 to 130) |

   The burst is gone from 2 to 4 frames, returns in places at 6 and clearly at 8 (`bm_george` `“Morning.”` 0.17,
   `af_heart` `One.` 0.14). The natural endings of the voices decay from -30 to -60 dBFS in a median of 82 ms (lower
   quartile 70) in an earlier measurement, so the 4-frame endings (median 70 ms) are in the natural range, where 2
   frames are shorter than most natural endings; 4 was chosen, 6 frames (150 ms, a decay closer to natural, the burst
   almost gone) was the alternative that the owner could listen to. The controls `Eight.`, `Catch.`, `Yes.` and a
   136-token sentence are bit-identical to the unmodified graph's audio, because the gate does not cap them.

   **Side effect (accepted, not padded back).** The capped part is shorter: the audible end comes 70 to 190 ms earlier
   and, because the trailing span of the capped token is shorter, the whole audio of the part is 225 to 300 ms shorter
   (for example `am_adam` `Nine.` 31,200 samples without and 24,600 with the cap). The owner accepted the shorter ending
   after listening; nothing pads it back, because the extra length was the burst. The cap acts on the frames after the
   speed division, so at a speed above 1 it binds less often.

   **Owner listening.** The owner listened to the pairs before, with the energy detector, and with the duration cap
   (2026-12-08) and preferred the duration cap: the energy versions were heard as a harsh cut-off, the duration cap was
   accepted, including the shorter ending described above.

   **Style-row note.** The upstream reference selects the style row with `len(ids) - 1`; this engine uses the row of the
   token count `len(ids)`. Both were listened to for `am_adam` `Nine.` and
   `“Morning.”` with and without the cap and the difference was neither audible nor measurable on the burst, and
   aligning the row would change the audio of every utterance (which the phoneme-level goldens do not cover), so the
   row is not changed.

   **Bundle b2: how the graph is derived.** The input is the pinned upstream file, onnx-community
   `onnx/model_quantized.onnx` (SHA-256 `fbae9257e1e05ffc727e951ef9b9c98418e6d79f1c9b6b13bd59f5c9028a1478`, 92,361,116
   bytes). The model bundler (`tools/ModelBundler`, transformation `kokoro-duration-cap`, C# without any ONNX library)
   rewrites the serialized `ModelProto` field by field and copies every field it does not change byte for byte, so the
   775 initializers (the weights) are the upstream bytes. It adds (1) the graph input `max_duration` (`int64`,
   `[1, sequence_length]`); (2) a `Min` node `max_duration_min` that takes `/encoder/Cast_output_0` (the predicted
   duration per token in frames, which only the gather node read) and `max_duration` and writes `max_dur_out`, placed
   immediately before the node `/encoder/Gather` (zero-based node 1,744 of 3,615 in the result; the gather node follows
   it), whose first input is now `max_dur_out`; (3) an `Identity` node `duration_out` appended last that exposes
   `/encoder/Gather_output_0` as the graph output `duration` (`int64`, `[sequence_length]`); and (4) one
   `metadata_props` entry (`dema.speech.modification`) that states the modification, as Apache-2.0 section 4(b) asks.
   The rewrite fails with a specific message unless the input has exactly this shape. Without the metadata entry the C#
   result is 92,361,329 bytes with SHA-256 `24702df8fa4b67235cd16abe38380e2ba213779dd2576b883d6e42b167d54784`, byte for
   byte the file the Python `onnx` 1.22.0 serializer wrote for the same edit in the spike (a test reproduces this hash
   from the real upstream file when it is available), which is the determinism proof from two independent
   implementations. The shipped graph with the entry is 92,361,631 bytes with SHA-256
   `b78235830c1c4b0b3e61ff4f6610f81012bbd39e9235d5eb567a40c7ab4c6bdd`, and the bundle `kokoro-en-v1.0-int8-b2.zip` is
   107,544,941 bytes with SHA-256 `ee3c2fbf27414fd22879cea596751197b2ad021930d7972dce9aad824e2cf361` (the 29 voices are
   the unmodified upstream files). Checks on the shipped graph with ONNX Runtime (CPU): it loads, it has the inputs
   `input_ids`, `style`, `speed` and `max_duration` and the outputs `waveform` and `duration`, and for 10 lines (the
   `Nine.` family, `Eight.`, `Catch.`, `Yes.`, `Damage.`, a long sentence) in three voices (`am_adam`, `af_heart`,
   `bm_george`) at the speeds 1.0 and 1.3 (60 cases) the waveform with a non-binding `max_duration` is bit-identical to
   the unmodified graph's, the `duration` vector has one entry per input token, and the sum of the durations times 600
   is the number of samples. The b1 bundle stays on the release (the tool at commit `7e12700d` builds it again); an
   existing b1
   installation keeps working with the old graph.

   **Limits and risks.** (1) The graph is modified: the engine's fix needs bundle `b2` (a derived, pinned copy of the
   unmodified upstream int8 graph with the `max_duration` input and the `duration` output) and a machine that keeps the
   b1 graph keeps the burst until the model is downloaded again. (2) The cap of 4 frames was tuned on four voices
   (`am_adam`, `af_heart`, `bm_george`, `am_puck`) and the int8 graph; listen again after a voice or model change, and a
   unusually long final vowel in a short line is shortened to 100 ms. (3) The shorter ending changes the pacing of
   one-word lines by about a quarter of a second. (4) The missing release of a final plosive or affricate (the opposite
   artifact, hexgrad/kokoro issue 380) is not addressed. (5) Other execution providers than the CPU one were not
   measured; the probe inference feeds the new input, so a provider that cannot run the graph is rejected like for any
   other graph failure. The tests: a fake graph that returns the ceilings it was fed proves the placement, the gate and
   the compatibility in every build, and three tests on a real graph that has the input (skipped when there is none; the
   environment variable `SPEECH_KOKORO_DURATION_MODEL` names one) check the first-difference ratio of the last 150 ms
   (below 0.3 with the cap, where it measured at most 0.18, and above 0.6 without it, where it measured 1.0 to 1.2 in
   `am_adam`) and that the controls are bit-identical.

   Two related upstream issues were read for the design: hexgrad/kokoro issue 228 (a fixed trim of the start of the
   audio removes the onset energy of words such as *Apple*, so the start is never touched) and issue 365 (gate a
   trailing span only when its content is noise; the gate here is the phoneme and the length of the part, not the
   audio).

   **Update (Listening Fixes 16).** The cap described here acted on every short sonorant-final line and, in the owner's
   listening, clipped the end of *twenty*; it is now applied only when the audio ends in the burst (the second pass of
   *Listening Fixes 16*). The measurements of this item (the burst, the cap sweep, the side effect) are unchanged and
   describe the lines that have a burst; for a line without one the part now ends where the model puts it.

### Listening Fixes 16

A regression of item 1 of *Listening Fixes 15* (findings `L103-03` and `L103-11`), reported by the owner after listening
to the build of PR #116 with the b2 model: `Read pages ten to twenty.` (and the written form `Read pages 10-20.`) ended
"ten to twe" in `am_adam`, the end of *twenty* clipped. One finding, `L117-01`. The measurements were made with scratch
programs outside the repository (not committed) that run the real int8 b2 graph on the CPU execution provider with the
production style row, from Python and from a C# harness that loads the real `OnnxKokoroSynthesisEngine`; every figure
below is from those runs.

1. **The duration cap is applied only to lines that have the noise burst (`L117-01`).**

   **Root cause.** The phoneme gate of *Listening Fixes 15* (a part of at most 32 tokens whose last spoken symbol is a
   sonorant) selects every such line, but the noise burst occurs only for some words. The duration predictor gives the
   final token a long span (13 to 19 frames) in many words that have no burst: for `am_adam` the final `i` of
   `Read pages ten to twenty.` (28 tokens) is predicted at 19 frames, and `It costs twenty.`, `She is happy.`,
   `Call me tomorrow.`, `He went to the city.`, `We saw a bison.`, `Seven.`, `Ten.` and `Hello.` have 13 to 19 frames
   and no burst in any of the four voices. For these the cap does nothing useful and it is harmful, because the decoder
   is context sensitive: shortening the last token changes how the earlier part of the word is rendered. For
   `Read pages ten to twenty.` the capped audio is 0.6 dB quieter over the first 1,600 ms (1.4 dB over 1,000 to 1,600 ms
   and 5 dB over the last 100 ms of that), the audible end moves from 1,850 to 1,640 ms, and the span of the last
   sounds, 1,600 to 1,850 ms, falls from -25 dBFS (RMS) to -64 dBFS, so the `n t i` of *twenty* is nearly silent and the
   word is heard as "twe". The audio of the same line with a non-binding ceiling is bit-identical to the audio of the
   original b1 graph (21 of 21 inputs compared), so the unmodified behavior is sound; only the cap was at fault.

   **Measurement.** For 4 voices (`am_adam`, `af_heart`, `bm_george`, `am_puck`) and the 16 inputs of the 21 tried that
   are short and end in a sonorant (64 cases), the tail metric of the uncapped audio: `dr2` is the ratio of the energy
   of the second difference `x[i] - 2 x[i-1] + x[i-2]` to the energy of the signal over the last 150 ms before the
   audible end (the end of the last 10 ms frame whose RMS is above -70 dBFS), a measure that weights the high
   frequencies of a noise heavily:

   | Class of case | Cases | `dr2` of the uncapped audio | Audible end moved by the cap of PR #116 |
   | --- | --- | --- | --- |
   | with a burst (heard as "nine-t") | 17 | 0.29 to 4.68 | 110 to 190 ms earlier |
   | without a burst | 47 | 0.00 to 0.16 | 70 to 250 ms earlier, with no benefit |

   The 17 cases with a burst (`dr2` uncapped; the cap brings every one to 0.21 or less):

   | Voice | Cases with a burst |
   | --- | --- |
   | `am_adam` | `Nine.` 4.16, `Morning.` 3.75, `“Morning.”` 3.82, `One.` 2.07, `A little bottle.` 0.61 |
   | `af_heart` | `“Morning.”` 4.68, `One.` 1.20 |
   | `bm_george` | `Nine.` 1.24, `Morning.` 1.56, `“Morning.”` 1.47, `One.` 0.30, `A little bottle.` 0.34 |
   | `bm_george` (more) | `Open the door.` 1.78 |
   | `am_puck` | `Nine.` 3.14, `Morning.` 0.29, `“Morning.”` 1.21, `One.` 0.65 |

   The cases without a burst have `dr2` 0.00 to 0.09 for the sentences of the regression (`am_adam`
   `Read pages ten to twenty.` 0.03, `It costs twenty.` 0.01, `She is happy.` 0.01, `Call me tomorrow.` 0.01,
   `He went to the city.` 0.02) and at most 0.16 for every other (`af_heart` `Ten.` is the largest, then `af_heart`
   `Nine.` 0.09 and `Twenty.` 0.02). The least burst, 0.29 (`am_puck` `Morning.`), is 0.04 above the threshold of 0.25
   and the largest end without a burst, 0.16, is 0.09 below it. The first difference that the tests of *Listening Fixes
   15* use does not separate as well: `af_heart` `Ten.`, which has no burst, has a first-difference ratio of 0.21, above
   that of two bursts (`bm_george` `One.` 0.14 and `A little bottle.` 0.16).

   **Options considered.**

   - (a) Decide by the predicted duration of the final token (cap only when it is long). It cannot separate: `Ten.`
     (`n` 13 frames) and `Twenty.` (`i` 15) have no burst while `Nine.` (`n` 15) and `One.` (`n` 13) have one, and the
     final `i` of the regression sentence is 19 frames.
   - (b) A larger cap (8 frames). It leaves the burst in other voices (the cap sweep of *Listening Fixes 15*: the
     share above 3 kHz is 0.17 at 8 frames) and still binds for a span of 19 frames, so it does not stop the context effect.
   - (c) Redistribute the removed frames to the preceding tokens, to keep the length and the body. Not tried: it
     changes the timing of words that were fine, and the question is not the length but the lines that must not be
     touched.
   - (d) Cap only after a check of the audio (chosen): the part is first run without any cap, which is the unmodified
     graph's own audio and so exactly right for every line without a burst, and the cap is a repair for the lines where
     the audio has the burst.

   **The change (chosen).** A two-pass, burst-triggered re-render in `OnnxKokoroSynthesisEngine`. When the graph
   declares `max_duration`, every part is run first with a non-binding ceiling for every token (pass 1). For a part of
   at most 32 tokens whose last spoken symbol is a sonorant (the same gate as before) the engine calls
   `OnnxKokoroSynthesisEngine.HasTailNoiseBurst` on the audio of pass 1; only when it answers yes is the part run again
   with the final spoken sonorant token capped at 4 frames (pass 2), and the audio of pass 2 is used. Every other part
   and every part without a burst is spoken from pass 1, bit-identical to the original graph (`twenty`, `happy`,
   `tomorrow`, `city` included). A graph without the input (bundle b1) is run once with the three inputs, as before. The
   detector takes the audible end of the audio (the end of the last whole 10 ms frame above -70 dBFS; no audible end, or
   one before 150 ms, gives no), the ratio `dr2` over the last 150 ms before it, and answers yes at 0.25 or more; a
   sample that is not a finite number in that window gives no. The constants are in code (cap 4 frames, 32 tokens, 0.25,
   150 ms, -70 dBFS, 10 ms frames), and the tests have two internal seams: the cap in frames and the detector (a
   `Func<float[], bool>`), so that the placement tests can force the second pass and a spy can show that pass 1 is
   non-binding. The audio is still never edited. The cost is one more run of the graph for a part that has a burst.

   **Verification.** The tests: the placement tests of *Listening Fixes 15* keep working with the second pass forced; a
   spy shows that pass 1 feeds only non-binding ceilings and that the second pass runs only when the detector says so
   and never for a part that is not eligible (a final consonant, a part of more than 32 tokens, a part with nothing
   spoken, a cap of 0, a graph without the input); a second fake graph (built at test time like the first) whose
   waveform is a noise burst unless a ceiling of the fed `max_duration` binds proves the flow end to end (a burst part
   gets the second pass and comes out quiet; a part that is not eligible keeps its burst); the detector has unit tests
   on synthetic waveforms (noise, a voiced decay, leading and trailing silence, quiet, short, empty, not-a-number, and a
   tone on each side of the threshold: 2,500 Hz gives 0.17 and 3,000 Hz gives 0.34); and four tests on a real b2 graph
   (skipped when there is none; the environment variable `SPEECH_KOKORO_DURATION_MODEL` names one): the burst of
   `Nine.`, `Morning.` and `“Morning.”` in `am_adam` is removed (the detector finds it before and not after), the other
   three voices too, `Eight.`, `Catch.`, `Yes.` and a long sentence are unchanged, and `Read pages ten to twenty.`,
   `It costs twenty.`, `She is happy.` and `Call me tomorrow.` in `am_adam` (and the first of them in three more voices)
   are bit-identical to the uncapped audio, with an audible end that is not shortened.

   **Limits and risks.** (1) A burst whose `dr2` is below 0.25 is not removed (the least burst measured was 0.29, so the
   margin to the largest end without a burst, 0.16, is larger than to the least burst). (2) The trigger was tuned on
   four voices, the int8 graph and the CPU execution provider; other providers were not measured and may differ in the
   last digits, which the margins (0.04 and 0.09) must absorb; listen again after a voice or model change. (3) A line
   with a burst is still capped (it ends 110 to 190 ms earlier and, as in *Listening Fixes 15*, the part is about 250 ms
   shorter) and its body is rendered with the shorter final token. (4) The extra run costs one more run of the graph for
   that part only. (5) The missing release of a final plosive or affricate is still not addressed.

   **Owner listening.** The regression was heard by the owner (`Read pages ten to twenty.` and `Read pages 10-20.` ended
   "ten to twe" with the b2 model of PR #116). The files for the re-listen after the fix are in the session folder
   `kokoro-tail/regress`: `twenty_b1.wav` (original), `twenty_uncapped.wav` (the same, non-binding ceiling),
   `twenty_capped.wav` (PR #116) and `twenty_fixed.wav` (after this change, byte-identical to the uncapped file), the
   burst lines (`Nine.`, `Morning.`, `“Morning.”`, `One.` in `am_adam`, `Nine.` in `am_puck` and `bm_george`, `One.` in
   `af_heart`), the controls (`Eight.`, `Catch.`, `Yes.`) and the sentences like *twenty* (`It costs twenty.`, `She is
   happy.`, `Call me tomorrow.`, `He went to the city.`, `We saw a bison.`). The owner listened to them one at a time
   on 2026-12-08 and accepted all that were played: `twenty_fixed` (the word is complete), `Nine.` and `Morning.` in
   `am_adam` (clean, no t), `Nine.` in `am_puck` (clean), and `She is happy.` and `Call me tomorrow.` in `am_adam`
   (complete and natural). The other fixed files (`“Morning.”` and `One.` in `am_adam`, `One.` in `af_heart`, `Nine.` in
   `bm_george`, the controls and the remaining twenty-like sentences) were not listened to again; they are covered by
   the measurements above.

### Listening Fixes 17

Findings of batch 118, heard live by the owner with `speech-cli` (Kokoro v1.0, `am_adam`) built at main `abd2b757`; the
batch is planned as PR #118. This section covers the three findings, `L118-01` (item 1), `L118-02` (item 2) and
`L118-03` (item 3). There is no export file, so the rows are `reconstructed`. The "before" figures below are from a
probe of the real `EnglishTextAnalyzer` made while planning the batch (a scratch program outside the repository, not
committed) that read the spoken form of the unit span, and, for item 2, from a throwaway probe of the real front end and
the Kokoro renderer run on the build before the change (deleted), and, for item 3, from a throwaway probe test of the
real analyzer (deleted); the "after" figures are the committed tests.

1. **A number and a unit that modify the noun after them take the singular unit (`L118-01`).**

   **Root cause.** A sentence with a glued meter before a noun (a measure of a drop) was read with the plural, "ten
   meters drop"; the owner expected "ten meter drop", the form of a modifier. The cause is not the glued meter alone:
   every unit of the table is read plural after any number but exactly one, whether the number and unit stand alone
   (`300 m of rope`) or modify a noun (`a 5 km walk` read "five kilometers walk"). Three related gaps were found by
   probing the same frame: a hyphenated number and abbreviation (`a 10-km run`, `a 5-kg bag`, `a 3-ft wall`) was not
   read at all, the digits being read and the hyphen and the letters left as written; the spaced meter
   (`the 100 m race`, `a 3 m pole`) was not read at all, because a spaced `m` is read only before the closed
   continuation list; and `a 5 min. read` read "five minutes read". Words such as `5-mile`, `2-liter` and `30-minute`
   were already singular words.

   **Rule (the general rule, not the sentence).** The unit is singular when the number and the unit modify the noun
   right after them. The decision is made by one helper, `IsAttributive`, from the tokens alone: a determiner or a
   possessive (`a`, `an`, `the`, `this`, `that`, `another`, `my`, `your`, `his`, `her`, `its`, `our`, `their`, `whose`,
   a possessive `'s`) directly before a plain unsigned number, with at most one ordinal-like modifier between
   (`the first 100 m race`), and a word that can head a noun directly after the unit (past the abbreviation period of
   the unit): not a single letter, not a sentence start, and not a function word, an auxiliary, a clitic form or a
   finite verb that takes a measure as its subject. A dimension adjective after the unit needs a noun after it
   (`a 10 m long pole`). The rule applies to every unit of the table (including the temperature units, `a 72 °F day`),
   the glued forms, the inch and a decimal number; the spaced meter, and no other single letter, is read in the frame;
   and a number, a hyphen and exactly a written unit (`10-km`, `5-m`) is the number and the singular unit, without a
   determiner.

   **Options considered.** (a) *Use the part-of-speech tags* (the owner's suggestion). Rejected: normalization is
   tag-free by design (one spoken text whatever annotation families are selected; a normalization-only request does not
   run the tagger), and the tags could not decide the frame in any case: the tagger gives `A 5 km walk` and
   `The 10 km took an hour` the same tags, noun and then verb. (b) *Singular for every unit before any word.* Rejected:
   `300 m of rope`, `ran 10 km yesterday` and `10 km away` are plural. (c) *A lexical frame with closed word lists*
   (chosen). The closed lists of function words, auxiliaries and finite verbs after a measure are inherent to a rule
   without a tagger and are tables, so a missed verb is added with one word; a verb that is not listed
   (`the 5 km glimmered`) reads the unit singular, the cost being one wrong grammatical number and never a dropped word.
   `every` and `each` before a number are not a frame: `every 10 min` and `each 5 km` are the distributive plural far
   more often than a modifier (the plan listed them; this is a deliberate narrowing toward the existing reading).

   **Measurement (before the change, spoken form of the unit span).** `The 10m ...` (a glued meter before a noun)
   `ten meters`; `A 5 km walk` `five kilometers`; `a 12 kg bag`, `a 5 lb bag`, `a 3 mm gap`, `an 8 oz cup`,
   `a 90 min drive` plural; `A 72 °F day` `seventy two degrees Fahrenheit`; `A 10-km run`, `a 3-ft wall`, `a 5-kg bag`
   the digits only; `the 100 m race`, `a 3 m pole`, `a 10 m drop` the `m` unread. The cases that were right and must not
   change: `The 10 km took an hour`, `The 300 m of rope was heavy`, `She ran 10 km yesterday`, `It is 10 m tall`,
   `It dropped 10 m`, all plural. After the change the first group is singular and the second is unchanged. Phonemes of
   the span in the Kokoro renderer for the replay example of `L118-01` (a sentence of the archive): `tˈɛn mˈiɾəɹz`
   before and `tˈɛn mˈiɾəɹ` after.

   **Counter-examples (asserted).** The measures that stand alone and must keep the plural (`300 m of rope`,
   `ran 10 km yesterday`, `10 km away`, `it dropped 10 m.`, `about 5 kg`, `The 10 km took an hour`, `The 5 kg is heavy`,
   `The 5 kg isn't heavy`, `10 m tall`, `The tree is a 10 m tall.`, `Every 10 min ...`, `two 5 kg bags`,
   `It's 5 km uphill`, `a -5 °C day`, `a challenging 10 km walk`, sentence-final and mark-final units, `a 10 km.` and a
   unit before a new sentence); the letters and the preposition that must keep their reading in the frame
   (`the 2 L train`, `a 4 in nail`, `the 4 in the box`, `a 5 g sample`, `a 12 V battery`, `the 5 s pause`,
   `the 5 M gap`, `the 100 m is a sprint`); and the compounds that must keep the compound reading after a hyphen
   (`5-km-long`, `5-g`, `5-s`, `5-in`, `3-D`, `9-a-side`, `10-minutes`). They are the
   `NumericExpressionRecognizer_Units_NotAttributive_StayPlural`,
   `NumericExpressionRecognizer_Units_LettersAfterANumber_AreNotReadByTheFrame` and
   `NumericExpressionRecognizer_HyphenatedCompound_ReadsOnlyTheNumber` theories, with the `unit-plural-*` rows of
   `number-cases.tsv`; the singular side is `NumericExpressionRecognizer_Units_AttributiveBeforeANoun_AreSingular`
   (units, nouns and frames other than the one heard), the hyphen theory
   `NumericExpressionRecognizer_HyphenatedUnitAbbreviation_IsSingularUnit` and the system test
   `SpeechTextEn_Analyze_AttributiveUnit_IsSingularWhateverTheSelection` (the same text with the full annotation
   selection and with normalization only).

   **Golden and test effects (reviewed line by line).** No pipeline golden changed: the Kokoro and Piper pipeline
   goldens, `kokoro-misaki-golden`, `piper-ipa-golden`, `sentences-golden` and `readings-golden` pass unchanged. Four
   expectations that pinned the old plural were changed, each by the rule and each intended: `number-cases.tsv`
   `unit-min-mid` (`a 5 min. read`, "five minutes read" to "five minute read"), `unit-m-glued-drop` (a glued meter
   before a noun, "ten meters drop" to "ten meter drop"), the `a 10m drop` covered-span assertion of the glued-meter
   test (it gains the spoken text `ten meter`), and the replay of `L115-06` (its example is the glued meter before a
   noun, so it now pins `tˈɛn mˈiɾəɹ`; the finding itself, the letters read as digits and a letter, stays fixed, and its
   record carries the note). The `5-m` row of the compound theory moved to the unit theory (`5-m` is now the number and
   the singular unit); a row that listed single letters as artificial list markers (`a 2 yd. b 2 mi. ...`) kept the
   plural because a single letter after a unit is not a noun.

   **Limits.** (1) A finite verb or an adverb that is not in the closed lists reads the unit singular (`the 5 km glimmered`).
   (2) A modifier before the number that is not in the closed list (`a challenging 10 km walk`) keeps the plural, and so does
   a number before the number (`two 5 kg bags`). (3) `the 100 m is a sprint` and `the 100 m in ten seconds` still leave the
   meter unread (before a verb or a preposition), and `a 5 m x 5 m room` keeps a plural first unit. (4) A noun that follows a
   unit by accident (`the 10 km Tom ran`) reads singular. (5) A hyphenated `5-g`, `5-l`, `12-V` and `5-in` are not read
   (too often not a unit), and `1500-m` is a cardinal, not a year. (6) `every` and `each` before a number are not a frame.
   The limits are recorded in the class `attributive-unit-singular`.

2. **A date written with periods is a date, read day first (`L118-02`).**

   **Root cause.** The owner heard a date written `07.12.2026` read as numbers with points ("zero seven point twelve
   point two zero two six"). A token of three or more period-separated groups was always a dotted number (a version or
   an address), read group by group with the word *point*; only slash, hyphen and ISO dates were dates, so the common
   European way to write a date was read as a version. The same held for every such date (`7.1.2026`, `31.12.1999`,
   `12.25.2024`).

   **Rule (the general rule, not the sentence).** Exactly three period-separated numeric parts, a one or two digit
   day, a one or two digit month and a four-digit year, with a valid day (1 to 31) and month (1 to 12), are a date. The
   change reuses the validity and the year range of the slash date (`TryDate` with a dotted flag, so the year is four
   digits, not starting with zero, 1000 to 9999, and there is no per-month day check). The order is day first by
   default and does not depend on the culture; where day first is impossible and month first is valid (`12.25.2026`)
   the date is read month first, and the words are those of the slash date (`the seventh of December twenty twenty six`
   for `07.12.2026`, counted as an ambiguous choice because the parts could be exchanged; `December twenty fifth twenty
   twenty six` for `12.25.2026` and `25.12.2026`, not counted). A two-digit year stays a number (`07.12.26`).

   **Owner decisions.** (a) The year range is the slash date's, as the owner asked ("reuse the year range the
   slash-date recognizer uses"). The planning report proposed the narrower 1000 to 2099, because the dotted shape is
   shared with versions and build numbers and the slash shape is not; the owner's decision overrides it, and the cost
   is recorded as a limit (see below). (b) Day first, independent of the culture, with the month-first fallback.
   (c) No culture option: a scan of the 79 specific cultures of the platform whose short date pattern has a period found
   none that writes a dotted date month first with the year last (the only month-before-day dotted patterns are year
   first: `hu-HU`, `ko-KR`, `ko-KP`, `mn-MN`), so an override would be dead code. (d) A two-digit year stays a number:
   `7.12.26` is as often a version or a score, and a two-digit year cannot be told from a day.

   **Measurement (before the change, the front end and the Kokoro renderer; after: the committed tests).** `07.12.2026`
   in a sentence rendered `zˈɪɹO sˈɛvən pˈYnt twˈɛlv pˈYnt tˈu zˈɪɹO tˈu sˈɪks` before and
   `ðə sˈɛvənθ ʌv dəsˈɛmbəɹ twˈɛnti twˈɛnti sˈɪks` after. The replay example of `L118-02` is a self-authored sentence
   with another day and month, `05.11.2025`, which rendered `zˈɪɹO fˈIv pˈYnt əlˈɛvən pˈYnt tˈu zˈɪɹO tˈu fˈIv` before
   and `ðə fˈɪfθ ʌv nOvˈɛmbəɹ twˈɛnti twˈɛnti fˈIv` after (the fifth of November twenty twenty five). `12.25.2026` read
   `twˈɛlv pˈYnt twˈɛnti fˈIv pˈYnt tˈu zˈɪɹO tˈu sˈɪks` before and `dəsˈɛmbəɹ twˈɛnti fˈɪfθ twˈɛnti twˈɛnti sˈɪks`
   after. The forms that must not change were probed too: `1.2.3`, `192.168.1.1` and `07.12.26` render as before.

   **Counter-examples (asserted).** `NumericExpressionRecognizer_DottedDates_NotDates_AreUnchanged` compares twenty-one
   forms with the digits-and-points reading they had (`1.2.3`, `1.2.30`, `1.2.10`, `192.168.1.1`, `3.14.15.92`,
   `10.0.2026` with month 0, `0.5.2026`, `00.12.2026`, `13.13.2026`, `32.12.2026`, `07.32.2026`, `07.12.0999`,
   `07.12.20266`, `007.12.2026`, the four-group `07.12.2026.5`, the year-first `2026.12.07`, `2024.1.15` and
   `2026.12.31`, and the two-digit years `07.12.26`, `7.12.26`,
   `31.12.99`), the decimals `3.14` and `14.30`, and leaves `-07.12.2026`, `$07.12.2026`, `07.12.2026th`, `v2.0.2026`,
   `v07.12.2026` and a dotted range as identity. The date side is
   `NumericExpressionRecognizer_DottedDates_ThreePartsDayFirst_AreDates` (eleven dates other than the heard one: one
   and two digit parts, a day above 12, month first, equal parts, years from 1850 to 2031, in a sentence and before the
   sentence period `on 7.12.2026.`), `..._IgnoreTheCultureOrder` and the system test
   `SpeechTextEn_Analyze_DottedDate_IsADayFirstDateWhateverTheSelection`, with the `date-dotted*` rows of
   `number-cases.tsv`. The slash, hyphen and ISO date tests pass untouched.

   **Golden and test effects (reviewed).** Expectations that pinned the old behavior were changed, each intended: the
   `date-dotted` row of `number-cases.tsv` (`12.25.2024` was "twelve point twenty five point two zero two four", "dots
   are never a date"; it is now a date, month first because day first is impossible), the `12.25.2024` assertion of
   `NumericExpressionRecognizer_DottedGroups_VersionAndAddress`, and the `07.12.2026` member of the "reads the same
   under both orders" list of `NumericExpressionRecognizer_NumericDates_FollowTheDateFieldOrder` (a dotted date still
   reads the same under both orders, as a date; the list now holds `07.12.26`, a number). The analyzer culture test
   keeps its text and gains the date reading under both cultures. The pipeline goldens are run unchanged (see the batch
   record); none contains a dotted date.

   **Limits.** (1) A version number or a build number whose first two parts are a valid day and month and whose last
   part has four digits (`2.1.1234`) has the shape of a date and is read as one ("the second of January twelve thirty
   four"): the shared year range is the owner's choice, and
   `NumericExpressionRecognizer_DottedDates_YearRangeIsTheSlashDatesRange` pins what the range produces without
   asserting that a version is a date (narrowing it to 1000 to 2099 would be one constant but is not done). (2) A
   two-digit year is never read as a dotted date. (3) The day is not checked against the month (`31.04.2026` is read, as
   `31/04/2026` is). (4) There is no culture override. The limits are recorded in the class `dotted-date`.

3. **The metal `lead` as a bare noun or a modifier is read as the metal, from a material context (`L118-03`).**

   **Root cause.** The owner heard the metal noun read with the verb and guide sound (`lˈid`) where the metal
   (`lˈɛd`) was meant, confirmed twice, for the metal used as a modifier before a product made of it and at the start of
   a sentence. It is the open residual of batch 115 (`L115-02`, class `heteronym-lead-verb`). The heteronym model reads
   the guide reading `lead.guide` for these uses at 0.62 to 0.92 (the capitalized sentence-initial forms are the most
   confident wrong ones) while the metal after a verb or a preposition is right. The data has 51 train rows of the metal
   against 78 of the guide; the use is a closed domain that the single-epoch model does not learn, as for `tear`.

   **Rule (the general rule, not the sentence).** A context cue prior for `lead.metal`, in the table of context cues of
   `HeteronymClassifier` beside `tear.rip`: a word of a closed material vocabulary within three words of *lead* gives
   the metal reading a prior of ln 20 = 3.0 (`LeadMetalCueLogOdds`), unless the tagger tags *lead* `VERB` or `AUX`. The
   vocabulary has four groups: the products and parts made of the metal (*pipe*, *paint*, *weight*, *apron*, *shot*,
   *bullet*, *plate*, *crystal*, *solder*, *sinker*, 29 words), the mined and chemical forms (*ore*, *mines*, *smelter*,
   *acetate*, *oxide*, *isotope*, 12), contamination and poisoning (*poison*, *poisoning*, *toxic*, *contamination*,
   *exposure*, 7) and the other named metals (*tin*, *zinc*, *copper*, *mercury*, *arsenic*, *cadmium*, *aluminum*, 7).
   **The vocabulary is closed, as every cue prior is**: a metal noun with no word of the list near it gets no help (it
   is read as before). The general words of the domain that stand near the guide as well are left out on purpose
   (*metal*, *heavy*, *soft*, *iron*, *gold*, *sheet* for the music, *mine* the pronoun), and so are *flashing* and
   *ingot*, which a first version had: two generalization rows marked `cue_unsolvable=yes` name them, and the evaluation
   refuses a cue that fires on such a row (exit 2), so the frozen set stays a measure of the model alone. The cue needs
   no training row, so `heteronyms.bin` and `training.json` are unchanged and `train --check` stays green.

   **Options considered.** (a) *Reviewed training rows and a retrain.* Not chosen: the heteronym flags so far were fixed
   by cue priors, retraining re-rolls other readings (the entries of 2026-12-04 and 2026-12-05 of the trainer's
   `RUN-LOG.md`) and changes the model, the goldens and the whole evaluation record. (b) *The shared ln 9 prior.*
   Measured and not enough (below). (c) *A cue prior with the per-entry strength ln 20* (chosen); the cue table now
   carries its strength and a block-for-verbs flag per entry, and `tear.rip` keeps ln 9 and no block.

   **Measurement (the order of the plan: the probe, then the overlays, then the gate flip report).** A 66-sentence probe
   written for the purpose, read through the real analyzer with the embedded model: of 21 material frames the metal is
   read in 1 with the cue off, in 17 with ln 9 (*Lead pipes leak.*, *Lead shot was banned.*, *Lead crystal glasses are
   heavy.* stay the guide at 0.51 to 0.56) and in 20 with ln 20 (the one left is a cue word four words away). The guide
   counter-examples read as without the cue at both strengths. The gates did not separate the strengths on the data
   before the new rows; with the nine new overlay rows (written after the probe) ln 9 reads one wrong and ln 20 none.
   The screen over the 215 `lead` rows of all sets: a cue word in the window of 33 of 78 metal rows and of **0 of 137
   guide rows**. `evaluate --gate`: three flips, all `lead.guide -> lead.metal` and `fixed` (`gen-0147`, `hind-1172`,
   `harvest-u01169`), none broken, none in the regression overlay; the regression overlay reads 549 of 559 with the cues
   and 531 without; the three goldens that contain *lead* keep their reading. Phonemes of the replay example of
   `L118-03` (a sentence of the archive, not the listened one): `lˈid` before and `lˈɛd` after.

   **Counter-examples (asserted).** `HeteronymClassifier_Classify_LeadNoCueWord_KeepsTheModel` (*the lead singer*,
   *role*, *actor*, *guitarist*, *investigator*, *time*, *took the lead*, *a lead of ten points*, *a heavy metal lead
   guitarist*, *the lead iron workers*, *the lead role is mine*, *the lead sheet*, and a poisoning word four words
   away), `HeteronymClassifier_Classify_LeadMaterialCue_BlockedForAVerbTag` (the verb with a material word in its
   object, tagged `VERB` or `AUX`) and the end-to-end theory
   `EnglishTextAnalyzer_Analyze_LeadInAMaterialContext_IsTheMetalAndTheGuideKeepsItsReading`, which also holds the metal
   that was already right (*They melted lead*, *He put lead in the paint*). The metal side is
   `HeteronymClassifier_Classify_LeadMaterialCue_DecidesTheMetal` and the overlay rows `reg-0558` to `reg-0566` (five
   metal frames and four `lead.guide` controls).

   **Golden and test effects (reviewed).** No golden changed: the Kokoro and Piper pipeline goldens,
   `kokoro-misaki-golden`, `piper-ipa-golden`, `sentences-golden`, `readings-golden` and the replay of `L115-02` pass
   unchanged, because the goldens that contain *lead* already read the metal or the verb. The evaluation record gains
   the nine rows and the three flips.

   **Limits.** (1) A material word within three words of a guide use pushes it to the metal (*the lead pipe fitter*
   meaning the head fitter, *took the lead in the mines race*, a verb *paint* next to a *lead* tagged as a noun, *the
   lead investigator studied poisoning*: three words away). (2) A metal with no word of the list near it, or a cue word
   four or more words away (*Lead is heavier than aluminum.*), is read as before. (3) The opposite uses are **not
   fixed**: *the dog's lead* and *follow my lead* (the leash and the example) read the metal, a *lead* meaning a clue is
   read the metal in one frame, and the hyphenated *lead-based* is one token with no reading. (4) *A heavy metal lead
   guitarist* reads the metal, as before this change. The limits are recorded in the class `heteronym-material-context`.

### Listening Fixes 18

Findings of batch 122, heard live by the owner with `speech-cli` (Kokoro v1.0, `am_adam`) built at main `9773f545` and
reported in issue #119; the batch is planned as PR #122. There is no export file, so the rows are `reconstructed`. The
items keep the numbers of the batch plan (the issue lists them in another order), and each is a general rule, with its
unflagged siblings and its counter-examples, and never the heard sentence alone. The "before" figures are from a
throwaway probe test of the real front end and the Kokoro renderer run on the build before the change (never
committed); the "after" figures are the committed tests.

**Owner listening of the branch build** (CLI `0.0.0+2310de4c`, Kokoro model bundle b2, `am_adam`). Items 1 to 13 of the
batch passed. The word `readme` (`L122-11`) is accepted with a residual (not perfect, but better than before), and the
verb `lead` before `the` (`L122-03`, item 10) is confirmed as the voice's behavior with no front-end change. The same
session found three new items, recorded below as items 11 to 13 (`L122-20` to `L122-22`). A fourth, the lowercase `id`
(item 14, `L122-23`), was added from the owner's request on the same issue.

1. **Addresses and versions say `dot` (`L122-01`, `L122-02`, class `dotted-number-dot`).**

   **Root cause.** `NumericExpressionRecognizer.TryDotted` read any three or more period-separated digit groups that are
   not a date (the date rule of batch 118 comes first) with the word `point` between the groups, a group of one to three
   digits without a leading zero as a cardinal and any other group digit by digit: `192.168.1.1` was
   `one hundred ninety two point one hundred sixty eight point one point one`. A version with a marker glued before it
   (`v1.2.3`) did not start like a number, so it fell through to the letter rules (Kokoro `vˈi wˈʌn. tˈu. θɹˈi`: the
   letter v and the digits with pauses), and a version with a pre-release tag (`1.2.3-beta`) has a rest after the
   digits, which the dotted reader refused (`θɹˈi — bˈAɾə`: a long pause before the tag).

   **Rule (the shape, not the example).** Three or more period groups are joined by **`dot`** (a decimal, exactly two
   groups, keeps `point`). **Exactly four groups of one to three digits, each 0 to 255, are an address and every group
   is read digit by digit** (`192.168.1.1` is `one nine two dot one six eight dot one dot one`). Every other dotted
   number is a version: a group of one to three digits without a leading zero is a cardinal and any other group is digit
   by digit (`1.10.2` is `one dot ten dot two`, `4.12.7` is Kokoro `fˈɔɹ dˈɑt twˈɛlv dˈɑt sˈɛvən`, `10.0.19045` is
   `ten dot zero dot one nine zero four five`). A marker `v` or `V` glued to two or more groups is the word `version`
   over the marker and then the version (`v2.0` is `version two dot zero`: with an explicit marker two groups are a
   version), and a pre-release tag of a closed list (`alpha`, `beta`, `rc` spelled `R C`, `preview`, `dev`, `snapshot`,
   `nightly`, `final`, `stable`, in any case) after a hyphen is a span of its own over the hyphen and the tag, so
   nothing is left unspoken, and a date-shaped form with a tag is a version (`2.1.1234-beta`). A version word directly
   before a four-group number (`version`, `release`, `build`, `revision`, `ver`, `rev`) makes it a version and not an
   address.

   **Options considered.** (a) *Digit by digit for every dotted number.* Rejected: the cardinal groups of a version
   (`1.10.2`, `4.12.7`) are how it is said, and both readings give the owner's own `one dot two dot three`. (b) *`point`
   for a version.* Rejected by the owner: `dot` for every separator of three or more groups. (c) *Tags or a vocabulary
   of host words.* Not needed: the shape (four groups of at most 255) is the address and a version word is a cue. (d)
   *Any word after the hyphen as a tag.* Rejected: the tags are a closed set of the pre-release identifiers of a
   semantic version, and an unknown word (`-gamma`) or an identifier with a number (`-rc1`, `-alpha.2`) is left as it
   was.

   **Counter-examples (asserted).** `3.14`, `14.30` and `2.1` (decimals), `$5.50`, `1,234.5`, `5:30`, every dotted date
   of batch 118 (`07.12.2026`, `12.25.2026`, and `2.1.1234`, the known limit of the date rule), `234.567.8901` and
   `+1.234.567.8901` (phone numbers), `1.2.3.4.5.6.7.8` (eight groups) and nine groups (fallback), `.1.2.3`, `-1.2.3`,
   `1.2.3x`, `1.2..3`, and a marker before a single number (`v2`).

   **Limits.** A four-part version whose parts are all at most 255 (`1.10.2.3`) is an address by shape, read digit by
   digit, unless a version word is directly before it. A section number such as `2.1.1` is the same shape and is read as
   a version (`two dot one dot one`). A tag with a number or a further group (`1.2.3-rc1`, `1.2.3-alpha.2`) and `v2`
   without a dot stay as they were. `version 2.1` reads `two point one` (two groups are a decimal without a marker).

2. **Words: `doorknob`, `dodecahedron`, `wendigo`, `readme`, and the initialism `CLI` (`L122-08` to `L122-12`, classes
   `lexicon-single-entry` and `abbreviation-table-gap`).**

   **Root cause.** The four words are four different faults of the dictionary, and none is a rule. `doorknob` and
   `doorknobs` are listed with the vowel of *do* (`D UW1 R N AA0 B`), while every other word of the dictionary that
   begins with *door* has the vowel of *door* (`D AO1 R`), except two names of other languages (*Doordarshan*,
   *Doorenbos*): a transcription slip in two entries. `dodecahedron` is absent: the dictionary lists *tetrahedron*,
   *octahedron* and *polyhedron* but not the other Platonic solids, and the letter-to-sound model guessed a short *e*
   in the ending (Kokoro `dˌɑdəkəhˈɛdɹən`); its siblings *icosahedron* and *hexahedron* were guessed the same way.
   `wendigo` is absent and was stressed on the second syllable (`wɛndˈiɡO`). `readme` is absent and was guessed as the
   past tense of *read* (`ɹˈɛdmi`).

   **Rule.** Reviewed rows, a narrow decision each: the corrections `doorknob` and `doorknobs` (`D AO1 R N AA2 B`, the
   vowel of *door* and the secondary stress of *doormat*), and the additions `dodecahedron`, `icosahedron` and
   `hexahedron` (the hedron ending of *octahedron*: the five Platonic solids are a closed set, so the family is added
   and a rule for the ending would match no other word), `wendigo` (`W EH1 N D IH0 G OW2`) and `readme`
   (`R IY1 D M IY2`, the imperative *read me*; the table is case-insensitive, so `README` and `Readme` follow, and a
   word with a vowel written in capitals is a word and not letters). The plurals (`dodecahedrons`, `readmes`) are
   derived from the stems by the morphology. After: Kokoro `dˈɔɹnˌɑb` (*doorknob*), `dˌOdˌɛkəhˈidɹən`, `wˈɛndəɡˌO` and
   `ɹˈidmi`.

   **Options considered.** A general splitter for unlisted closed compounds (*readme* as *read* plus *me*) was
   considered and **not adopted**: none of the four words needs one (*doorknob* is listed, the others are not compounds
   of correct parts), a part-by-part reading takes the first dictionary variant of each part (the past tense of *read*,
   which is wrong here) and a splitter would split rare words falsely. The audit of the door words is asserted by a
   test, so a later dictionary change that adds a wrong *door* word is caught.

   **Counter-examples (asserted).** `WordPronouncer_Pronounce_Batch122Words_AreReadAsReviewedAndNeighborsAreUnchanged`:
   `door`, `doors`, `doorbell`, `doormat`, `doorstep`, `doorway`, the two names, `knob`, `octahedron`, `polyhedron`,
   `tetrahedron`, `readily`, `reading` and `readmit` are the dictionary's own, with and without the tables.

   **Limits.** *Windigo* (a variant spelling) and the Latin plural *dodecahedra* were not flagged and are not rows. A
   compound that is not listed is read part by part. A probe sentence in which the word *read* comes before the
   all-capitals `README` read the verb in the past tense (the heteronym model; not changed, unflagged).

   **`CLI` (`L122-12`).** *Root cause:* `CLI` was read as a word (Kokoro `klˈI`). `AcronymRecognizer` spells an unlisted
   all-capital token only when it has no vowel and is not Roman-numeral-shaped (the guard that protects `MIX`, `CIVIL`
   and `DID`); `CLI` has a vowel and its letters are `C`, `L` and `I`, so it fell through to the letter-to-sound model.
   A listed form is checked before that guard. *Rule:* `CLI` is a row of `acronyms.tsv`, and `cli` and `Cli` are rows of
   `abbreviations.tsv`, spelled out like `omg` (the acronym recognizer is exact-case; no common English word is spelled
   `cli`, so the lower-case and capitalized forms are the initialism by owner policy); the plural `CLIs` follows through
   the initialism rule (`C L I's`). After: `sˈi ˈɛl ˈI`. *Counter-examples (asserted):* `MIX`, `CIVIL`, `DID` and `MILD`
   stay words, and so do `client`, `click`, `clip`, `Clio`, `Clive` and `clinic`. *Limits:* any other initialism with a
   vowel made only of Roman-numeral letters needs a row; the hyphenated `speech-cli` and `cli-tool` are one token and
   are left as written; the lower-case and capitalized forms are a closed pair of rows.

3. **A hash before dash-separated digit groups (`#217-6`) is the word number and an identifier (`L122-16`, class
   `digit-group-dash`).**

   **Root cause.** `TryHyphen` declined any token with a hash, so `#217-6` was left to the symbol rule: the hash and the
   hyphen were lost or only a pause (Kokoro `tˈu wˈʌn sˈɛvən — sˈɪks`). Had it been allowed, the two-group reader would
   have taken `217-6` for a score (`two hundred seventeen to six`).

   **Rule.** A `#` glued before hyphen-separated digit groups is an identifier label: the word `number` over the hash
   (kind `Symbol`, as for `#5`), then every group digit by digit with the word `dash` over each hyphen (the identifier
   rule of batch 103): `#217-6` is Kokoro `nˈʌmbəɹ tˈu wˈʌn sˈɛvən dˈæʃ sˈɪks`. A hash label is **never a range, a
   score, a date or a phone number**, whatever the groups: `#1-3` is `number one dash three` and `#555-1234` is
   `number five five five dash one two three four`.

   **Counter-examples (asserted).** The same groups without a hash keep their readings (`555-1234` phone, `5-10` range,
   `3-2` score, `1990-1995` year range, `217-6` score, `049-2` identifier), and `#5`, a hash with a letter suffix
   (`#217-6x`), a hashtag (`#2024-goals`, `#hashtag`), a doubled hash, a hash with a trailing or leading hyphen and the
   en dash form (`#217–6`) are not read by this rule.

   **Limits.** The en dash form and a spaced hash (`# 217-6`: the hash is its own token, read as before) are not
   covered.

4. **The dimension sign between glued measures is `by` (`L122-17`, class `dimension-sign`).**

   **Root cause.** `TextNormalizer.IsDimensionSign` (batch 115) reads a lone `x` or `×` with a space on each side as
   `by`, but only when the token before it ends in a digit or is a unit word that follows a number token. A **glued**
   measure (`10m`, `5kg`, `3ft`) is one token that ends in a letter, so `10m x 10m x 10m` fell through and the `x` was
   spelled (Kokoro `mˈiɾəɹz ˈɛks fˈIv mˈiɾəɹz ˈɛks tˈu`). `1920x1080` and `2 x 4` were already `by`.

   **Rule.** The token before the sign may be a number with a glued unit: `NumericExpressionRecognizer.IsGluedMeasure`
   asks the numeric rules whether the token on its own is read as a number and a unit (the unit tables stay the single
   source, so every unit of the tables works, with separators and decimals). The sign must still have a space on each
   side and a digit directly after it, so a variable stays a letter. After: Kokoro `mˈiɾəɹz bI fˈIv mˈiɾəɹz bI tˈu`;
   `times` before an arithmetic operator is unchanged.

   **Options considered.** Accepting any token that ends in a letter after a digit (`5K`, `5s`, `0x1F`) was rejected: a
   spelled capital, a letter that is not a unit and a hexadecimal number are not measures; asking the unit tables
   through the numeric reader is the same decision the rest of the normalizer makes.

   **Counter-examples (asserted).** `Xbox`, `x-ray`, `0x1F`, `let x = 5`, `5K x 3`, `10 apples x 3`, `x 5`, `2 x`,
   `5s x 4`, `x2`, `10mx10m` and `10m ×10m` keep the letter; `1920x1080`, `2 x 4` and `5 m x 5 m` are unchanged.

   **Limits.** A glued measure before a noun keeps the plural unit (`a 10m x 10m room` is
   `a ten meters by ten meters room`): the attributive-unit rule needs a noun-like word directly after the unit. A sign
   with no space on a side is not read.

5. **Roman numerals are converted only in clear contexts (`L122-14`, `L122-15`, class `roman-numeral`).**

   **Root cause.** The numeral reading of batch 100 is a closed context rule, and two contexts were missing. `Title`
   was not a designator noun, so `Title IX` was guessed by the letter-to-sound model (Kokoro `tˈIɾᵊl ˈɪks`), and the
   reading stopped at 39 for every designator, so `Chapter XLII` was guessed too (`zlˈii`). A group of capitals after a
   digit group of a hyphenated name (`SCP-045-IV`) was spelled as letters with the hyphen unspoken (Kokoro
   `ˈɛs sˈi pˈi zˈɪɹO fˈɔɹ fˈIv ˈI vˈi`), unlike the digit groups of `SCP-049-2` (`dash`) and unlike `AR-II`.

   **Rule (owner decision: convert only where the context says it is a number).** A canonical numeral in capitals of two
   or more letters is its cardinal after a designator noun: `Title` joins the closed list, and the nouns that number the
   divisions of a written work or of a body of law (`chapter`, `part`, `volume`, `act`, `scene`, `book`, `section`,
   `appendix`, `article`, `title`) read up to 99 (`Chapter XLII` is `Chapter forty two`), because a book has more than
   39 chapters and `XL` to `XCIX` are not otherwise ambiguous after such a noun; the technical designators (`class`,
   `level`, `type`, `phase`, `stage`, `tier`, `grade`, `category`, `mark`) keep 39, where `XL` and `LI` collide with
   sizes and codes (`Size XL`). `Super Bowl LVIII` and `World War II` already worked (asserted for every value). A
   numeral of two or more letters with a value of 2 to 39 after a digit group of a hyphenated name is the word `dash`
   over the hyphen and the cardinal: `SCP-045-IV` is Kokoro `ˈɛs sˈi pˈi zˈɪɹO fˈɔɹ fˈIv dˈæʃ fˈɔɹ`, consistent with the
   digit groups (`SCP-049-2`) and with `AR-II`. After: `Title IX applies here.` is `tˈIɾᵊl nˈIn əplˈIz hˈiɹ`.

   **Options considered.** (a) *Read every capital numeral.* Rejected by the owner: `an IV drip`, `MIX`, `CIVIL`,
   `DID` and a sequel number (`Rocky II`) are not numbers. (b) *A single maximum of 99 for every designator.* Rejected:
   `XL` and `LI` after `Class`, `Level` or `Grade` collide with sizes and codes, so the technical designators keep 39.
   (c) *Quote-based suppression* (the owner's question about a double quote): not needed, because a numeral without a
   designator is never read, so there is nothing to suppress. (d) *Reading `-XL` after digits.* Rejected: a value above
   39 and a single letter (`SCP-045-I`) keep the spelled letters. Regnal numerals (batch 115) are unchanged.

   **Counter-examples (asserted).** `an IV drip`, `MIX`, `CIVIL`, `DID`, `LCD`, `Rocky II`, `Title I`, `Title V`,
   `Section L`, `Chapter I`, `Chapter C`, `Chapter CI`, `Chapter IIII`, `Titles IX`, `title ix`, `Size XL`, `Class XL`,
   `Level LI`, `Mark XLII`, `SCP-045-XL`, `SCP-045-I`, `SCP-045-V`, `SCP-045-IIII`, `SCP-045-iv`, `SCP-093-EX`.

   **Limits.** The designator lists are closed by necessity (a numeral after any other word, such as `Step II` or
   `Group III`, is not read), and neither is a numeral after an abbreviation (`Vol. II`, `Ch. IV`).

6. **An ordinary vowel-less word in a shouted run is a word (`L122-18`, class `shouted-run`).**

   **Root cause.** The shouted-run guard of batch 106 is consulted only for the listed ambiguous words
   (`TextNormalizer.IsShoutedAmbiguousWord` starts with `AcronymRecognizer.IsAmbiguous`, true for `US`, `IT`, `AM`,
   `POW`). `BY` is not listed: `AcronymRecognizer.TryRecognizePlain` spells any unlisted capital token of at most five
   letters that has no `A E I O U` (the vowel-less rule), and in a mixed sentence the whole-sentence guard does not
   fire, so `Read the sign: NOTE BY TEST SUBJECT.` read the shouted word as the letters (Kokoro `nˈOt bˈi wˈI tˈɛst`).

   **Rule.** An ordinary English word with no vowel letter, from a closed list (`BY`, `MY`, `THY`, `WHY`, `TRY`, `CRY`,
   `DRY`, `FLY`, `FRY`, `PLY`, `PRY`, `SHY`, `SKY`, `SLY`, `SPY`, `STY`, `WRY`, `SPRY`, `GYM`, `HYMN`, `MYTH`, `LYNX`,
   `SYNC`, `SYNTH`, `CYST`, `TRYST`, `CRYPT`, `GLYPH`, `NYMPH`, `LYMPH`, `PSYCH`, `MYRRH`, `GYPSY`, `PYGMY`, `SLYLY`,
   `DRYLY`, `SHYLY`, `WRYLY`, `HMM`, `SHH`, `BRR`, `PSST`: `AcronymRecognizer.IsVowellessWord`), is left as a word in a
   shouted run of capitals in a mixed sentence when the run has at least **two** other words of two or more letters that
   cannot be initialisms, and it counts as such a word for its neighbors. The listed ambiguous words keep the threshold
   of **three** (`FOR I AM ...`, `I AM HERE` are pinned), because they are real initialisms; a vowel-less word is not
   listed as one. After: Kokoro `nˈOt bI tˈɛst`. The list is closed by nature of the rule: Text.En has no dictionary,
   and the English words that contain none of the five vowel letters are a finite set (the words with `Y` as their only
   vowel, and a few interjections).

   **Options considered.** (a) *Make `BY` and the others unconditional words in capitals.* Rejected: `MY`, `TRY` and
   `SKY` are also codes (a currency, a country, a ticker), and a list of initialisms must keep its letters
   (`BY CIA FBI NSA`). (b) *Lower the threshold of the listed ambiguous words to 2.* Rejected: `US NASA ESA` and
   `I AM HERE` are pinned at three, and `US` and `IT` are initialisms. (c) *Ask the lexicon for the word.* Text.En has
   no dictionary and the Phonemes.En lexicon is not visible to it.

   **Counter-examples (asserted).** `BY 2026` (a number ends the run), `the US BY the book`, `Said, BY the way`,
   `TRY AGAIN please` and `NOTE BY please` (one other word), `Filed BY CIA FBI NSA today` (initialisms are no evidence),
   `NOTE NYC TEST SUBJECT` (`NYC` is not on the list), the listed words (`He yelled I AM HERE to us all.`, `the US NASA
   ESA`), `the US`, `IT department` and a whole shouted sentence (already words).

   **Limits.** A currency list of three codes that each carry a vowel (`EUR AUD TRY`) is enough evidence to read `TRY`
   as the word. A short shout of two other words or fewer is not detected, as before.

7. **A lone capital `A` that labels a noun is the letter name (`L122-19`, class `letter-label`).**

   **Root cause.** The one-letter words `b` to `z` of the lexicon have the letter-name phones, but `a` is the article,
   so a bare `A` after a noun was pronounced as the article (the weak vowel `ɐ`): `Lid A fits over tank B.` was Kokoro
   `lˈɪd ɐ fˈɪts ˌOvəɹ tˈæŋk bˈi`, heard as *lid-uh*. Normalization had no rule for a lone capital `A`.

   **Rule (grammar plus a closed list, an owner decision for a heuristic).** The article is a lower-case word in running
   text, so a capital `A` is a label when the words around it say so (`TextNormalizer.TryApplyLetterLabel`, emitting a
   spelled one-letter span so the phonemizer says the letter name). It is the letter (1) directly after an article or a
   determiner (`an A`, `the A team`, `my A`: an article never follows one), or (2) after any other word of two or more
   letters that is not shouted, when no capitalized word follows it (`Lid A`, `Plan A`, `Vitamin A`, `Grade A beef`,
   `Option A`, `the answer is A`, `Choose A, B or C`, `in A major`). After: Kokoro `lˈɪd ˈA fˈɪts` and Piper
   `lˈɪd ˈeɪ fˈɪts`. A capitalized word after it (a title: `Make A Wish`, `Return Of A King`), a capitalized grammar
   word before it in the middle of a sentence (`Have A Nice Day`, `Alice Has A Cat`; a closed list of prepositions,
   conjunctions, auxiliaries, wh-words, adverbs and common title verbs), a sentence start, a shouted sentence and a
   one-letter word before it keep the article. The other letters needed no rule (`Exhibit B`, `Plan C`, `Type O` and
   `Appendix D` already read as letter names).

   **Options considered.** (a) *Every capital `A` after a word.* Rejected: a title-case phrase (`Make A Wish`) would
   read the letter. (b) *Only after designator nouns (`Plan`, `Exhibit`, `Appendix`).* Rejected as a closed list that
   misses `Lid A`, `Building A` and every other noun; the grammar rule covers the class. (c) *A tagger.* Not available
   at this stage of the text analysis. (d) *Block every grammar word, capitalized or not.* Rejected: it stopped
   `the answer is A` and `Choose A, B or C`, where the lower-case verb or the first word of a sentence shows a label.

   **Counter-examples (asserted).** The lower-case article (`a lid`), a sentence-initial `A`, `I`, `A-list`, `A-team`,
   `Make A Wish`, `WHAT A DAY`, `Have A Nice Day`, `Alice Has A Cat`, `Return Of A King`, `In A Nutshell`, `Get A Grip`,
   `Sing Row A Boat`, `THE LID A FITS HERE`, `Mark A Smith` and the other letters are unchanged.

   **Limits.** The grammar list is closed by necessity. A title with a lower-case continuation (`Make A wish`) reads the
   letter; a name that ends a title or an initial before a capitalized word (`Lid A Smith`, `Mark A Smith`) reads the
   article; a capital `A` before a capitalized sentence (`Lid A. The next one fits.`) is an initial of the tokenizer and
   not a label; a capital `A` after a lower-case word in text that is not title case (`and A man came`) reads the
   letter.

8. **`row` as a place in a table, a grid or a seating plan is the line, not the quarrel (`L122-13`, class
   `heteronym-row-line-context`).**

   **Root cause.** The inventory has `row.line` (rhymes with *go*: a row of seats, the rows of a table, rowing a boat)
   and `row.argument` (rhymes with *cow*: a quarrel). The training data has 63 line rows against 41 quarrel rows, and
   the quarrel frames are loud: a bare noun with no preceding word of its own is read as the quarrel, so
   `Each row of the table has a column.` was Kokoro `ˈiʧ ɹˈW ʌv ðə tˈAbᵊl hɐz ɐ kˈɑləm` (the model gave `row.argument`
   at 0.71) and `Every row in the grid is numbered.` was read as the quarrel at 0.985. Retraining re-rolls other
   readings, so the fix is a cue prior (class `heteronym-row-line-context`, next to `heteronym-material-context`), not
   new data.

   **Rule (grammar and a closed vocabulary, the shared ln 9 prior each; no training row).** `row.line` gets the prior of
   `ContextCueLogOdds` from (a) a word of a closed vocabulary of tables and seating within three words (`column`,
   `seat`, `aisle`, `grid`, `spreadsheet`, `matrix`, `database`, `header`, `cell` and their plurals; closed, as every
   cue prior is; `table` is left out on purpose because a quarrel can be at the dinner table), not for a verb tag,
   and (b) the structure: a word of position directly before `row` (`each`, `every`, `first`, `last`, `top`, `bottom`,
   `front`, `back`, `middle`, `entire`, `next`, `previous`), unless a possessive stands before it
   (`their first row as a couple`), or the idiom `in a row`. The two add up (`every row in the grid`). A preposition of
   the quarrel directly after `row` (`about`, `over`, `with`, `between`) blocks both, so `a row about the seating plan`
   and `a row with the neighbors` stay the quarrel. After: `Each row of the table has a column.` is Kokoro
   `ˈiʧ ɹˈO ʌv ðə tˈAbᵊl hɐz ɐ kˈɑləm`.

   **Options considered.** (a) *A cue for `row of` (`a row of candles`).* Tried and dropped: it solves a frozen
   generalization row marked `cue_unsolvable=yes` (`A regimented row of flasks filled the rack.`), which the evaluation
   refuses, and the model already reads that use. (b) *Ln 20 as for `lead`.* Measured on a 97-sentence probe: the
   readings equal ln 9 except one counter-example (`Their row in the column was heard by everyone.` read as the line),
   so the shared ln 9 is used. (c) *More words (`table`, `row` followed by a number).* Rejected: `table` stands near
   quarrels and `a row three days ago` has a number after the quarrel.

   **Counter-examples (asserted).** `They had a row about money.`, `They had a row with the neighbors.`,
   `They had a noisy row.`, `They are in a row over the hedge.`, `A row broke out between the two sisters.`,
   `Her first row with him was awful.`, `Their last row was about money.`, `They had another row last night.`,
   `The row about the spreadsheet cost him his job.`, `We had a row over the seats.` stay the quarrel, and the boat verb
   (`She will row the boat to the island.`, `I can row a boat.`) stays the line. Over all data a cue is in none of the
   68 quarrel rows and in 37 of the 107 line rows; the gate sets did not move (flip report empty).

   **Limits and costs.** A quarrel next to a table word is read as the line (`They had a row in the aisle.`), and so is
   a quarrel after a plain `the first row` (`It was the first row of the marriage.`). Not fixed:
   `Each row contains a name and a price.` (the model is at 0.97 for the quarrel and one cue is not enough), a
   sentence-initial `Row three is full.`, a street name ending in `Row`, the series `a row of ...` where the
   model alone is right, and `She was in a row with her boss.` (the quarrel preposition blocks the idiom cue and the
   model alone reads the line). The verb `row` across a lake (`We row across the lake every morning.`) is read as the
   quarrel by the model alone, as before.

9. **The guide `lead` after a possessive or an article is not the metal (`L122-04` to `L122-07`, classes
   `heteronym-guide-context` and `heteronym-material-context`).**

   **Root cause.** Batch 118 gave the metal `lead` a cue prior; the opposite direction stayed open: the committed model
   reads the noun `lead` after a possessive or an indefinite article as the metal (the commonest noun use of the form;
   51 metal against 78 guide train rows), so the leash, the example and the clue were said as the metal:
   `The puppy's lead was too short.` was Kokoro `ðə pˈʌpiz lˈɛd wʌz tˈu ʃˈɔɹt`, `I will follow your lead.` was
   `ˌI wɪl fˈɑlO jʊɹ lˈɛd` and `He followed up on a new lead.` was `hi fˈɑlOd ˌʌp ˌɔn ɐ nˈu lˈɛd` (the metal at 0.74 to
   0.89). The hyphenated `lead-based` is one token with no reading and the compound rule pronounces it part by part with
   the first variant of `lead`, the metal, so it was already right (`L122-07`, a control).

   **Rule (grammar, no word list for the cue).** `lead.guide` gets a prior of ln 20 (`LeadGuideCueLogOdds`) when the
   token directly before `lead` is a possessive determiner (`my`, `your`, `his`, `her`, `its`, `our`, `their`), `a`,
   `an` or `another` (also with one adjective and an optional degree adverb between: `a promising lead`,
   `a very good lead`), or the possessive clitic of `dog`, `dogs`, `puppy` or `puppies`, and no noun, proper noun or
   adjective follows `lead`; the cue is blocked when a word of the material vocabulary of the metal is within three
   words. The metal is a mass noun that takes no indefinite article, and a possessive names the owner of one lead.
   After: `ðə pˈʌpiz lˈid wʌz tˈu ʃˈɔɹt`, `ˌI wɪl fˈɑlO jʊɹ lˈid` and `hi fˈɑlOd ˌʌp ˌɔn ɐ nˈu lˈid`.

   **Options considered.** (a) *The possessive clitic of any noun.* Rejected: the structure of `the guide's lead` and
   `the team's lead` is the same, and the frozen generalization row `gen-0137` (*The guide's lead brought scouts toward
   the cairn.*) is marked `cue_unsolvable=yes`, so the evaluation refuses a cue that fires on it; only the possessive of
   a dog or a puppy (a closed list) is a cue. (b) *A leash vocabulary (`dog`, `leash`, `collar` within the window).*
   Rejected: the same words stand near the metal (*Dog toys contain lead.*). (c) *The shared ln 9.* Measured on a probe
   of 122 sentences: the same 33 frames are fixed, but several sit at 0.51 to 0.55, too close to the metal, so ln 20
   (the value of the metal cue) is used. (d) *New training rows.* Rejected as for the metal: retraining re-rolls other
   readings.

   **Counter-examples (asserted).** The metal and the modifier keep their reading: `A lead pipe ran under the kitchen.`,
   `My lead pencil broke.`, `The dog's lead pipe was bent.`, `The pipe's lead lining was removed.`,
   `There is no lead in the paint.` and `The dog ate lead paint.`, and the guide uses (`The lead singer quit.`,
   `He took the lead in the race.`, the verb) are unchanged. Over all data the cue fires on none of the `lead.metal`
   rows; the gate flips are two fixed generalization rows and no broken row.

   **Limits.** The possessive of any other noun (`the team's lead`, `the chief's lead`, `Jane's lead`), `the lead` after
   a plain `the` (`He held the lead tight.`, `Take your dog off the lead.`), `no lead` and `any lead`, and
   `dogs' lead ropes` stay as the model reads them (some are the metal). The compound rule also gives the metal vowel to
   `lead-in`, `lead-off`, `lead-up` and `lead-time`, where the guide vowel is right: unflagged and not part of this
   item.

10. **The verb `lead` before `the` is said as the metal by the voice (`L122-03`, class `heteronym-lead-verb`, second
    class `voice-behavior`): re-checked, no front-end change.**

    **Re-check.** The front end is right: `She will lead the team.` is Kokoro `ʃi wɪl lˈid ðə tˈim`, the reading is
    `lead.guide` (0.99, the verb after a modal), and `She will read the book.` is `ʃi wɪl ɹˈid ðə bˈʊk`, the same shape
    to the first consonant. The owner hears the verb in the middle of a sentence directly before `the` as the metal
    (*laid*), while `Lead the team.`, `She will lead.`, `She will guide the team.` and `She will read the book.` are
    fine. The whole-file and prefix effects were excluded in `L115-02` (sample-identical audio, alone and in a file).

    **Why no renderer-level mitigation.** `read the` (fine) and `lead the` (heard *laid*) both end in `d` before the
    same weak `ðə`, so a d + th hiatus or linking explanation does not separate them; a boundary rule (a pause mark, a
    vowel epenthesis, a full form of *the*) would change `read the` and every other word that ends in `d` before `the`,
    which is the change `L115-02` refused ("any other change of the phonemes to steer the voice would move other
    words"); and a rule for the lexical item `lead` is a hack for one word. No Kokoro renderer rule (`MisakiRenderer`,
    `WeakForms`) depends on the lexical item. **Decision: leave it as voice behavior and record it again** (the optional
    listening test of the synthesized vowel was not run; adopt nothing unless the owner hears it fixed and no other word
    moves, which a boundary rule cannot promise).

    **Record.** `L122-03` (`voice`, replay `The pilot will lead the group north.` pins `lˈid`, pinned by
    `overlay:reg-0345`), and the `limits` of the class `heteronym-lead-verb`. Listen again after a voice or model
    change.

11. **`router` is read ROW-ter, with the vowel of *cow* (`L122-20`, class `lexicon-single-entry`).**

    **Root cause.** CMUdict lists `router` twice: `R UW1 T ER0` (ROO-ter, the British reading of the network device)
    first and `R AW1 T ER0` (ROW-ter) second, and the plural `routers` the same way. The pronouncer takes the first
    variant, so the owner's `The router is at 192.168.1.1.` said Kokoro `ɹˈuɾəɹ`. The dictionary's own form `routing`
    lists the vowel of *cow* first (`R AW1 T IH0 NG`), so the dictionary disagrees with itself, and the American
    reading of the device and of the woodworking tool is the second variant.

    **Rule (a narrow, reviewed row, not a class).** The corrections `router` (`R AW1 T ER0`) and `routers`
    (`R AW1 T ER0 Z`), the dictionary's own second variant; the possessive `router's`, the plural possessive and the
    router inside a hyphenated compound follow the corrected stem. A pair of variants that differ in the dialect
    is not a rule: the same dictionary lists `route` and `routes` with the vowel of *too* first, which is the American
    reading of the verb and of the noun *route*. After: `ɹˈWɾəɹ` (Kokoro) and `ɹˈaʊɾɚ` (Piper).

    **Options considered.** (a) *A rule on every word in `-out-`.* Rejected: `route`, `routed`, `routes`, `routine`
    and `reroute` are right as the dictionary lists them, `rout` and `routing` already have the vowel of *cow*, and the
    class is one word. (b) *Leaving it to the dictionary's variant order.* That order is the fault. (c) *A British
    switch.* Out of scope: the table is American.

    **Counter-examples (asserted).** `route`, `routed`, `routes`, `routine`, `routines`, `routinely`, `reroute`,
    `rerouted`, `rout`, `routing` and `outer` are the dictionary's own, with and without the table, and the dictionary's
    own pair of variants of `router` is asserted.

    **Limits.** The British reading is not offered; the other dialect pairs of the dictionary were not audited.

    **Record.** `L122-20` (`fixed`, class `lexicon-single-entry`, replay `The router sat on the shelf.` pins `ɹˈWɾəɹ`).

12. **`copilot` is two words with a stressed `pilot`, and an unlisted `co` compound is `co` plus the word (`L122-21`,
    class `co-prefix-compound`).**

    **Root cause.** Two faults of one family. (1) The dictionary lists `copilot` as `K OW1 P AY0 L AH0 T`: the vowel of
    *pilot*, which is `AY1` in `pilot` itself, has no stress, so Kokoro had `kˈOpIlət` and the owner heard one short
    word (cop-ih-lot). An audit of every dictionary word that is `co` plus a listed word of four or more letters, with
    the sounds of the word, shows that a primary stress of the second element is lost only in `copilot` and `costar`
    (with their plurals) among the real compounds (`coworker` is `K OW1 W ER1 K ER0`, `cofounder`, `copayment` and
    `coauthor` keep it; `cohost` and `copartner` have a secondary one); the six other words that lose it (`coburn`,
    `cochin`, `coding`, `coking`, `coping`, `covert`) are not compounds of `co` and a word. (2) A `co` compound that the
    dictionary lacks was guessed by the letter-to-sound model with the vowel of *cod* or *cop*: `codriver` `kˈɑdɹəvəɹ`,
    `cowriter` `kˈWɹˌIɾəɹ` (*cow-writer*), `cosigner` `kˈɑsəɡnəɹ`, `coanchor`, `coparent`, `cocreator`.

    **Rule.** (1) Reviewed corrections `copilot`, `copilots`, `costar` and `costars` with the secondary stress on the
    second element (`K OW1 P AY2 L AH0 T`, `K OW1 S T AA2 R`); the possessive and the `-ing` form follow the stem.
    After: Kokoro `kˈOpˌIlət`. (2) A prefix rule in the word pronouncer (`WordPronouncer.TryCoCompound`) for a word that
    nothing else knows (not listed, corrected, added, derived, prefixed or a British spelling) and is not written with a
    capital letter: `co` plus a remainder of four or more letters that is listed, corrected or added (never derived), is
    `K OW` and the remainder. A root that keeps its stress (three or more syllables, or a primary stress that is not on
    the first syllable) keeps its primary stress and the prefix is secondary (`cocreator` `K OW2 K R IY0 EY1 T ER0`);
    any other root gives the primary stress to the prefix and its own becomes secondary, as in a compound (`codriver`
    `K OW1 D R AY2 V ER0`, Kokoro `kˈOdɹˌIvəɹ`; `cowriter` `kˈOɹˌIɾəɹ`; `cosigner` `kˈOsˌInəɹ`). The rule class is "a
    stressed prefix and a known word", the same shape as the existing prefix rule, and it reuses its stress test; it is
    not a splitter for any compound.

    **Options considered.** (a) *Only the narrow rows.* Rejected for the unlisted words: the guesses are wrong for the
    whole family. (b) *Add `co` to the productive prefixes.* Rejected: those are tried before the dictionary's compounds
    and the dictionary's stress for `co` is a toss-up (in its matching entries the prefix is primary in 27 and weaker in
    18 of the short roots), so the stress test of the combining forms is reused instead. (c) *Accept a derived
    remainder.* Tried first and refused twice: a derivational ending accepted the name `Cozumel` through a rare stem,
    and even the inflections let a plural of a rare name end a word (`cognates` is not `co` and `nates`, the plural of
    *Nate*), so the remainder must be listed. (d) *Apply it to a capitalized word.* Rejected: names that begin with `Co`
    and a word (`Cowell`, `Coburn`) must keep the model's or the dictionary's reading, and the repository corpora
    contain no sentence-initial unlisted compound to justify it. (e) *Before the British spellings.* Rejected: `colour`
    and `coloured` would become *co-lour*.

    **Counter-examples (asserted).** Every dictionary word that begins with `co` (an audit of all of them) is pronounced
    as listed; `copper`, `coffee`, `copy`, `cope`, `cobalt`, `coat`, `cog`, `cost`, `cold`, `collar`, `comb`, `cord`,
    `corn`, `couple`, `cotton`, `cogent`, `coward`, `coupon`, `colander`, `coolant`, `cocoon`, `coworker`, `coauthor`,
    `cooperate`, `coincidence`, `coastline`, `cobbler` in lower case and capitalized; `colour`, `coloured` keep the
    American reading; `coolest` is derived; `Codriver` and `CODRIVER`, `cozwxyq` (an unknown remainder), `cozip` and
    `cowl` (fewer than four letters) are not split, and `cognates` (the remainder `nates` is only a derived plural) is
    left to the model. Over the repository's text corpora the rule fires on intended compounds (`codefined`, `cosine`,
    `cooperators`) and on `codons`, which it reads right by chance.

    **Limits.** The remainder may be a name that the dictionary lists (`cozumel`, `co` and `zumel`); a word whose
    remainder is only derived and a compound at the start of a sentence (a capital letter) stay with the model; the
    hyphenated `co-creator` has the root secondary where `cocreator` has it primary (the dictionary's own toss-up).
    Unflagged and not changed: the dictionary's `co` words that are not compounds are untouched, and `coplanner` is read
    as the name `Coplan` with `-ner` by the morphology, which comes first.

    **Record.** `L122-21` (`fixed`, class `co-prefix-compound`, replay `The copilot checked the gauges.` pins
    `kˈOpˌIlət`).

13. **A mixed-case word of known parts is read as separate words (`L122-22`, class `mixed-case-compound`).**

    **Root cause.** The text analysis passes a token such as `DocPilot` through unchanged (checked on `GitHub`,
    `YouTube`, `iPhone`, `PowerShell`, `JavaScript`, `iOS`, `macOS`, `McDonald`, `NuGet`, `PhD`, `DevOps`, `npm`,
    `DocPilot`, `ChatGPT`, `eBay`, `LinkedIn`, `OpenAI`, `WiFi`, `PhDs`, `MySQL` and `eBooks`, alone and in sentences:
    no normalization or spelling annotation was made for any of them, since the abbreviation and initialism tables act
    only on listed forms and the acronym rule on capitals alone), so the phonemizer received one word. The dictionary
    lists many of them (`GitHub`, `YouTube`, `iPhone`, `JavaScript`, `iOS`, `eBay`, `WiFi`, `LinkedIn`, `McDonald`,
    `PhD`, `PlayStation`, `PayPal` ...) and the rest went to the letter-to-sound model as one unknown word: `DocPilot`
    as `D AA1 K P IH0 L AH0 T` (Kokoro `dˈɑkpələt`, the `p` run into the `k`, one stress), `OneDrive` with the vowel of
    *on* (`ˈɑnədɹɪv`), `ChatGPT` as `chatpt` (`ʧˈætpt`), `OpenAI` as *open-eye*, `macOS` with `os` as a word, `eBooks`
    as `əbˈʊks`, `AirPods`, `SharePoint`, `TypeScript` and `PowerShell` as one stress each.

    **Rule (the written shape and the knowledge of the parts, not a list of names).** In the phonemizer, where the
    dictionary is: a word whose own pronunciation is the letter-to-sound guess and that is letters only is cut at every
    boundary from a lower-case to an upper-case letter. When each part is acceptable the parts are separate items with a
    stress each: a word of three or more letters (or one of the closed list of short function words
    `my go no to in on up do be we me so by of or at as is it if an he`) that the dictionary, the reviewed tables or the
    morphology pronounce, a single lower-case first letter as its letter name and a closing run of two to five capitals
    as the letter names. The ending of a possessive goes on the last part; an override or a reading of the whole word
    wins. After: `DocPilot` `dˈɑk pˈIlət`, `OneDrive` `wˈʌn dɹˈIv`, `ChatGPT` `ʧˈæt ʤˈi pˈi tˈi`, `OpenAI`
    `ˈOpᵊn ˈA ˈI`, `macOS` `mˈæk ˈO ˈɛs`, `eBooks` `ˈi bˈʊks`, `iMac` `ˈI mˈæk`, `PowerShell` `pˈWəɹ ʃˈɛl`, `MySQL`
    `mI ˈɛs kjˈu ˈɛl`.

    **Options considered.** (a) *In the Text.En normalizer* (insert a space in the normalized text). Rejected: Text.En
    has no dictionary, so it cannot tell `DocPilot` from `McDonald` or `GitHub`, which are read right as whole words,
    and any rule there would split them; the phonemizer asks the dictionary and only a word that would be guessed
    reaches the rule. (b) *Split every mixed-case word.* Rejected for the same reason and measured: `GitHub`, `YouTube`,
    `iPhone`, `McDonald`, `LinkedIn` and `BlackBerry` are right as listed. (c) *Parts of two letters.* Rejected as a
    rule: the particles of names (`De`, `Le`, `Di`, `La`, `Mc`) would split `DeShawn` into *dee Shawn* and `LeBron` into
    *lee Bron*; a closed list of English function words (`My`, `No`, `To`, `Go`) is accepted so that `MySQL` and `NoSQL`
    work, and it is a closed list by necessity. (d) *Parts that the model would guess.* Refused: one such part (`Tik` of
    `TikTok`, `Postgre` of `PostgreSQL`, `Mongo` of `MongoDB`) leaves the whole word to the model, which guesses it no
    worse than the parts. (e) *The surname prefix `Mac`.* Guarded as the first part before a capitalized part
    (`MacBlossom` stays one word), while a lower-case first part (`macOS`) is split. (f) *Reading the whole run of
    capitals at the end as a word.* Not decided by the shape: `GPT`, `SQL`, `OS` and `AI` are spelled, so `IfSAR` and
    `SkyTEM`, which are said as words, are spelled too.

    **Counter-examples (asserted).** The words that are known as a whole stay one item with the dictionary's
    pronunciation: `GitHub`, `YouTube`, `iPhone`, `iPad`, `iCloud`, `McDonald`, `MacDonald`, `McKinsey`, `LinkedIn`,
    `BlackBerry`, `JavaScript`, `WordPress`, `PhotoShop`, `PlayStation`, `PhD`, `iOS`, `eBay`, `WiFi`, `FedEx`,
    `SpaceX`, `LeBron`, `DiCaprio`, `JoAnn`, `LaToya`, `MacTavish`, `McFly`; an unknown word with a part that is not a
    word (`TikTok`, `PostgreSQL`, `MongoDB`, `DemaConsulting`), a name particle (`DeShawn`, `NuGet`), a single capital
    at the end (`iPhoneX`, `pH`, `kWh`), no boundary (`NASA`, `Nasa`, `nasa`, `SQLite`, `GPTChat`), an identifier with a
    two-letter part that is not a function word (`getElementById`), a hyphenated word and a word of one case
    (`Docpilot`) are left as they were; every dictionary word is a single item (the audit of the dictionary is
    unchanged) and the goldens of the Phonemes.En, Kokoro and Piper packages do not change. Over the 165 distinct
    mixed-case tokens of the repository's text and test corpora 42 are split (`BitTorrent`, `KitKat`, `OnDemand`,
    `TweetDeck`, `ShakeAlert`, `camelCase` and the names above), 123 are not.

    **Limits.** A closing run of capitals that is said as a word (`IfSAR`, `SkyTEM`, `GeoMAC`) is spelled; an acronym
    that is followed by a word (`SQLite`, `HTMLParser`, `GPTChat`) and a run of capitals in the middle are not covered;
    a word with a digit or a hyphen is not (`Doc-Pilot`); a code identifier in camel case is split when its parts
    qualify; a name with a prefix of three or more letters (`Van`, `Von`, `Fitz`) is split into its words (`Van Gogh`,
    right for this one); a brand whose parts are all words but is not said as separate words would be split. Items of a
    split word carry no part of speech, so a renderer treats a part such as `My` as it treats a word without a tag.

    **Record.** `L122-22` (`fixed`, class `mixed-case-compound`, replay `Open the DocPilot app today.` pins
    `dˈɑk pˈIlət`).

14. **A lowercase `id` is the identifier, the contraction *I'd* or the Freudian id, decided by the learned model
    (`L122-23`, class `heteronym-new-lemma-id`).**

    **Root cause.** CMUdict lists one pronunciation of the lowercase word, the Freudian id (`IH1 D`), so `id` was said
    `ˈɪd` in every sentence: AI text writes the identifier in lowercase (*a user id*, *the id field*) and, without its
    apostrophe, the contraction (*id like to*, *Id love that*). The capitals `ID` and `IDs` were already spelled by the
    normalizer, so only the lowercase word and its capitalized form at the start of a sentence were wrong. The right
    sound depends on the sentence, so no lexicon row can decide it.

    **Rule (learned, not coded).** `id` is a new lemma of the heteronym inventory with three readings, decided by the
    same classifier as every other heteronym, and there is no normalizer rule and no word list. `id.identifier` is said
    as the letters I and D (`AY1 D IY1`, Kokoro `ˈIdˈi`), `id.contraction` as *I'd* (`AY1 D`, `ˈId`) and `id.psyche` as
    the dictionary's own word (`IH1 D`, `ˈɪd`); `forms.tsv` lists the identifier first, so it is the default when
    nothing decides, and the plural `ids` is the identifier only (`ˈIdˈiz`). The inventory matches forms with case
    folding, so the capitalized `Id` is the same form. The identifier and the contraction pronunciations are ARPAbet
    rows that CMUdict does not list as such (it has `I'd` and the plural `ids`); a reading's pronunciation need not be a
    dictionary variant. The senses are learned from 374 own-written training rows and 106 development rows.

    **Why the trainer changed.** Retraining on the new rows with the positional shuffle moved every other word of the
    model (the selected epoch, the temperature and 16 regression rows, seven of them the guide `lead` of earlier
    listening fixes, and three archived findings failed their replay), so the trainer has a third row order that keeps
    the earlier model exactly and trains the new rows beside it; the gate has no flip at all (see the trainer's
    `RUN-LOG.md`, entry "New heteronym `id`"). Since 2026-12-10 the trainer has no row order at all: it fits every word
    from its own rows only, so adding the rows of one word changes that word alone (see item 15).

    **Counter-examples (asserted).** `ID` and `IDs` stay spelled (`ˈI dˈi`, `ˈI dˈiz`), `Idaho`, `idea`, `idle` and
    `I'd` with its apostrophe are not forms and are unchanged, the Freudian id keeps `ˈɪd` next to *ego*, *superego* and
    *Freud*, and every earlier heteronym reading and every golden is unchanged.

    **Limits.** The model reads about 88 percent of fresh sentences right (identifier 18 of 20, contraction 14 of 15,
    Freudian id 12 of 15); its weak spot is the Freudian id with no word of its field around it, and a bare `id` alone
    reads as the contraction. The identifier is one word with two stresses (`ˈIdˈi`, as the dictionary's plural
    `ids` already was), where the spelled capitals have a space (`ˈI dˈi`); whether the voice says them alike is for the
    owner to hear.

    **Record.** `L122-23` (`fixed`, class `heteronym-new-lemma-id`, replay `Paste the ticket id into the form.` pins
    `ˈIdˈi`; the contraction and the Freudian id are pinned by the overlay rows `reg-0597` and `reg-0598`, the analyzer
    tests and the readings golden).

15. **The heteronym model was replaced (2026-12-10).** The learned classifier is now the four-layer model (tagger,
    named concept catalog, frozen shared concept prior and an exact per-headword fit; see the trainer's `RUN-LOG.md`,
    entry "Heteronym model v2: records, runtime and what was dropped"). No renderer, lexicon or rule changed. What the
    renderers measure moved only where a reading moved: the replay of the 125 archived listening examples is 125 of 125;
    the readings golden changed in four lines, each `forced` to `e2e` because the analyzer now reads the labeled reading
    itself (`associate.verb`, `moderate.adj-noun`, `reading.town`, `recount.narrate`), so 5 forced rows remain
    (`axe.tool`, `bass.music`, `confine.verb`, `life.plural`, `sewer.seamstress`) and the classifier hit rate of the
    golden is 393 of 398; the sentences golden, every phoneme column of the readings golden and the Piper and Kokoro
    pipeline goldens did not change. The first model of the generation read *took a bow* as the weapon (`bow.bend`
    as `bow.weapon`: the sentence `s098`, two renderer goldens and the Piper `s098` failed with `B OW1` for `B AW1`);
    the cause was a data gap, not a renderer fault, and 103 training rows of `bow` and `lead` repaired it (README of
    `data/text-en`, sixth batch). The goldens were not edited to follow the model.

## Residual Classes

The largest disagreements that remain are idiosyncrasies of the two engines, not renderer faults, and no phone-only rule
reaches them (shares are of all character edits of the pass):

- **Unstressed lax vowel chosen by spelling (Piper, 20 to 30 percent of the edits).** The engine writes `ɪ`, `ᵻ` or `ə`
  for an unstressed dictionary `AH0`/`IH0` according to the vowel letter (e, i against a, o, u), which a phone sequence
  does not carry: `ɪ` where the table has `ə` (9 to 10 percent), `ᵻ` where it has `ɪ` (6 percent), `ə` where it has `ɪ`
  (4 to 5 percent), and the reverse pairs. The environments that are determined by phones are already rules.
- **`-ate` endings (Piper, 3 to 4 percent):** the engine realizes a verb-like `-ate` as `eɪ` with a secondary stress;
  the dictionary lists the noun or adjective form (`AH0 T`) first.
- **Lexical vowel sets (Piper, 2 to 4 percent):** `ɑ` against `ɔ` (cost, want), a stressed against a reduced
  `con-`/`com-` prefix, `ɜː` against `ɚ` before a consonant in `per-`/`sur-` prefixes.
- **Hiatus vowels (Piper, 2 to 4 percent):** `i` against `ɪ` before a vowel (`-ia`, `-io`), and the `iː`/`ɪ` of
  `re-`/`de-`.
- **Secondary stress placement (both):** the engines assign a secondary stress on rhythm and word-class grounds that the
  dictionary's stress digits do not give (letter-name sequences, compounds, closed final syllables). It is the main part
  of the stress disagreement of the word pass.
- **Joined word pairs (Piper, sentences):** the engine joins some short word pairs (`there are`, `did not`) into one
  unit beyond the groups the renderer knows.
- **Final `-y` details (both):** the weekday names end in `eɪ` in espeak-ng and misaki (`tˈuːzdeɪ`; the dictionary lists
  that variant second, so the renderers say `tˈuːzdi`), a final `-ty` after `l` is flapped in some words (`loyalty`,
  `penalty`) and not in others, and espeak-ng says `ɔ` for 26 of the 187 dictionary words with `AA` before `f` (among
  them `coffee` and `cough`) where the dictionary vowel gives `ɑː`.
- **Syllabic mark `ᵊ` (Kokoro, 17 to 23 percent of the edits of the word pass):** the reference dictionary writes `ᵊ`
  after some consonants and `ə` after others with no phone-determined pattern; the rule covers roughly three quarters of
  the syllabic `l`/`n` cases, the rest swap in both directions.
- **Function words with full forms (Kokoro, sentences):** the reference weakens articles, prepositions and auxiliaries;
  this is the whole gap between the full-form and weak-form rows above.
- **Vowel sets of `ɑ`/`ɔ` and `ɐ`/`ə`/`æ` in a few unstressed positions (Kokoro, 6 to 12 percent).**
- **The numbers thirteen to nineteen inside a compound or with an attributive stress shift (both):** the rule covers the
  word on its own in all its forms; `fifteen-year-old` is one item that ends in another element (Kokoro still reduces
  the first vowel) and the shift of *fifteen people* is not modeled (*Listening Fixes 13*).

These classes are ratcheted: the floor is the table above; a later change must not make any gated figure worse.

## Coverage Evidence

`RenderingSubsystemTests` (all target frameworks) renders every dictionary pronunciation (133,971), 328,509 three-phone
sequences, about 18,000 conversions of the out-of-vocabulary model and every weak form, and asserts that no character is
outside the Piper `phoneme_id_map` or Kokoro's vocabulary; the golden corpora `piper-ipa-golden.tsv` and
`kokoro-misaki-golden.tsv` pin the renderings of the 150 reviewed sentences with the model token id of every character.
These golden files are regression baselines regenerated by `regenerate-goldens --renderers` and reviewed line by line,
not oracles.

## Reproducing the Measurement

1. `dotnet run --project tools/DemaConsulting.Speech.Phonemes.En.Tools -- measure-oracle` writes `ours.jsonl` (the
   tuning corpora; with `--word-offset 3000` the held-out passes to `ours-validation.jsonl`) to a folder in the
   temporary directory, outside the repository. It refuses any output folder inside the repository other than the
   git-ignored `work` folder and never runs an engine.
2. A comparison script kept outside the repository runs the reference engines on the same spoken text, aligns the words,
   computes the metrics above and writes the aggregates and the class lists next to the export. It needs a local Python
   environment with espeak-ng and misaki installed outside the repository; neither is a dependency of any project.
3. Only the aggregates (`renderers.tsv`) and the phonetic class descriptions of this document are committed.

## Licenses and Provenance

The Piper `phoneme_id_map` used by the tests is a trimmed copy of the symbol table of the `en_US` `libritts_r` medium
voice (CC BY 4.0, trained on LibriTTS-R, OpenSLR resource 141, voice from the Piper project); it is attributed in the
file. Kokoro's vocabulary is the package's own `tokenizer.json`. No espeak-ng or misaki data, code or output is in the
repository; the own-written sentences are released under the repository's license (CC0 for the data).
