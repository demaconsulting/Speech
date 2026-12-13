# The English Front End

A voice graph of the direct ONNX Runtime models takes a sequence of phoneme symbols, not text. The English front end
produces that sequence in two stages: `DemaConsulting.Speech.Text.En` decides what is said, and
`DemaConsulting.Speech.Phonemes.En` decides how each word sounds and how the voice writes it.

In a synthesis session the library runs the model's text analyzer once over the whole request, before the text is cut
into chunks, so every decision sees the full sentence. Each chunk then reaches the model's backend with the annotations
that cover it, and the backend phonemizes the chunk with them. The text itself is never rewritten: the analysis
produces annotations over spans of the original text, and the phonemizer applies them. A host that calls a backend's
plain `Generate(text, ...)` directly, outside a session, bypasses the analysis and gets the default reading of each word
and no normalization.

## Text Normalization

The normalization of `DemaConsulting.Speech.Text.En` annotates only what is spoken differently from how it is written.
Each annotation names a span of the text and the words to say instead (`en.norm`) or the letters to spell (`en.spell`).
It follows a short pipeline with one decision point:

1. **Prepare**: look-alike characters (full-width digits, other scripts' digits) are folded to plain ones and invisible
   characters are found, without moving any offset.
2. **Classify**: the text is cut into pieces and each piece gets a shape from its characters alone (a digit group,
   dotted, dashed or slashed numbers, a capitalized word, an address, a path), never a meaning.
3. **Cues**: the words around a piece (a year cue, a counted noun, an identifier cue, a unit) are read from a small
   window of neighbors and from curated word lists.
4. **Decide**: one ordered decision table picks the reading; the first rule that matches wins and the last rule of each
   group is the default. Every spoken replacement records the idea and the rule that produced it.
5. **Speak**: shared verbalizers build the words (cardinals, the one zero rule for digits, years, ordinals, decimals,
   fractions, money, units, letters, separators), and the spans are emitted so that no span crosses white space or a
   clause mark, which keeps each annotation inside one chunk.

The families it reads include:

- **Abbreviations and symbols**: `Dr.` is `Doctor`, `St.` is `Saint` or `Street` from the words around it, `&` is `and`.
- **Initialisms**: `FBI` is spelled `F B I`, from a reviewed list of initialisms; acronyms that are said as words
  (`NASA`) are left as written.
- **Numbers in US English**: cardinals, decimals, ordinals, percentages, fractions, years and decades, currency
  (`$5.50`), a list of units (`5 kg`, `72°F`), clock times, dates, ranges and scores.
- **Technical text**: web addresses, e-mail addresses, paths, versions, IP addresses, phone numbers and identifiers are
  spoken with their separators as words.
- **Roman numerals**: after a head word (`Class III`, `World War II`) a cardinal, and a regnal number after the name of
  a ruler (`Henry VIII` is `Henry the eighth`); with no clear context a numeral is left as letters.
- **Identifiers**: letter and digit identifiers (`A4`, `MP3`) and names joined to a number (`COVID-19`).
- **Host overrides**: a host can supply a pronunciation override dictionary for words the built-in rules get wrong; an
  override is rule 0 and wins over every other rule.

The specification of the readings is a catalog of ideas and decisions kept in the repository
(`data/normalization-examples/IDEAS.md` and `CONVENTIONS.md`), and the labeled corpus next to it is the acceptance test.
The word lists (acronyms, abbreviations, units, currencies, cue words and others) are embedded data tables, so a new
entry is a data edit and needs no code change. Normalization uses the tokens alone; it does not need the part-of-speech
tagger. The complete list, with the limitations, is in the text analysis chapter of the user guide.

## The Heteronym Classifier

A heteronym is a word with more than one pronunciation for one spelling: `record` the noun and the verb, `read` in the
present and the past, `wound` the injury and the past of `wind`. The analyzer tags each word with its Universal part of
speech (through the separate `DemaConsulting.PartOfSpeech` tagger) and then lets an embedded model choose the reading of
every heteronym in its sentence. The choice is an annotation (`en.reading`, for example `record.noun`) with a confidence
(`en.reading-confidence`, from 0 to 1).

The model has four layers. The first is the tagger's part of speech. The second is a catalog of 80 named concepts (the
target's tag with its confidence, the words around it, closed classes, topic word lists and similar tests) that are
written in two small tables, so each can be read and argued about. The third is a frozen shared prior that says what
each concept means for each kind of reading across all words. The fourth is a separate, exactly fitted logistic model
for each heteronym word, which learns the word's own context features around the shared prior. The model scores only
the readings that the inventory allows for the written form. The weights are integers, and a fixed temperature turns
the scores into calibrated confidences. Nine hand-written cue priors
(adjective, auxiliary, postnominal, unit-modifier, noun-form, past-time, context, fronted base-form and past-narrative
cues) add a fixed bonus to a reading
in constructions that listening found the model getting wrong. The inventory holds 398 readings of 208 words; a
heteronym outside it gets no reading, and the model sees one sentence at a time.

Training is deterministic: each word is fitted from its own rows only, with fixed-order arithmetic and a hand-written
exponential and logarithm, so the same data gives the same model on every platform. Adding or editing the rows of one
word therefore changes that word and no other, which the flip report of the trainer
(`tools/DemaConsulting.Speech.Text.En.Trainer`) shows. The trainer reads only the training, development, inventory and
form files (and the concept tables and prior), so the holdout sets cannot influence a model, and `train --check`
retrains from the committed data and fails if the embedded model differs by a single byte of its uncompressed content.

### The Quality Gate

A model is accepted only if it passes a statistical quality gate. The classifier is right most of the time, not
always, so it is judged on scored sets rather than by a rule that every golden sentence must be right; the rule-based
parts (normalization, lexicon, rendering) stay strict pass or fail. The gate is evaluated end to end through the real
analyzer on four sets that are never used for training or selection:

- the regression overlay: the golden and analyzer-test sentences and the owner's listening flags;
- the natural holdout: 1,167 labeled words from 266 source documents;
- the independent holdout: 1,972 sentences written blind by another model family;
- the generalization set: 242 sentences with cue words and constructions the training data does not contain.

Each set must reach a fixed floor, a promised minimum that is never lowered (the floors were derived once, from the
score spread of five training runs of an earlier recipe; the present fit has no seed). The 95 percent interval of each
accuracy is reported, and a flip report lists every scored sentence whose reading a change fixes or breaks, grouped by
word, so a reviewer sees what the aggregate hides and sees that a change meant for one word touches only that word. A
bootstrap margin (the whole model refitted on resamples of the training rows) shows how far above the floors the model
sits, and a held-out-word cross-validation judges the shared concept prior. The command is
`evaluate --gate` of the trainer. The current figures are in the section on accuracy and evaluation.

## The Pronunciation Lexicon

`DemaConsulting.Speech.Phonemes.En` gives each word a pronunciation in ARPAbet phones with stress digits. It tries
these sources in order and uses the first that answers:

1. **The chosen reading.** For a heteronym, the reviewed pronunciation of the reading that the analysis chose (one row
   per reading id; inflected forms add the sound of their ending).
2. **Lexicon corrections.** A small reviewed table of CMU Pronouncing Dictionary entries that are transcription errors.
3. **The dictionary.** The first variant of the word in the embedded lexicon, which is derived from the CMU Pronouncing
   Dictionary: 124,926 words and 133,971 pronunciations.
4. **Lexicon additions.** A small reviewed table of words the dictionary lacks whose automatic pronunciation a listener
   flagged. An addition never shadows a dictionary word.
5. **Morphology.** Rules that derive a word from a known one: inflections (`-s`, `-ed`, `-ing`, `-er`, `-est`, `-ly`),
   stress-neutral derived forms (`-ness`, `-less`, `-ment`, `-able`, `-ence`, `-ance`), the forms of a corrected or
   added productive prefixes (`un-`, `re-`, `over-`), the archaic compounds of `here`, `there` and `where` with a
   preposition (`whereon`) and hyphenated compounds with one primary stress (a single letter as the first element is its
   letter name: `A-list` starts with the letter A, not the article; a French `X-à-Y` phrase such as `tête-à-tête` has
   its primary stress on the last element).
6. **Letter-to-sound.** A trained model for any word that nothing above knows.

A host pronunciation override comes before all of these, because it replaces the word entirely. The corrections and
additions tables are the place where a mispronounced word is fixed without touching the dictionary image or its pins.

## The Letter-To-Sound Model

The letter-to-sound model pronounces words that the dictionary and the morphology rules do not know, so an unknown name
or a new word is spoken instead of skipped. It holds three small neural networks, one for the phones and one each for
the primary and the secondary stress, quantized to integers and trained from the pinned dictionary alone. The training
is deterministic, so `train-lts --check` of the Phonemes.En tools retrains the model and compares it with the embedded
one.

## The Renderers

The last stage writes the pronounced words in the symbol set of the voice:

- **Piper** takes espeak-style IPA. Its renderer is a rule-based approximation of the style that the voice was trained
  with; it is not espeak-ng and uses no espeak-ng data.
- **Kokoro** takes the symbol set of its own vocabulary. Its renderer speaks function words in their weak forms by
  default. The British Kokoro voices receive General American phonemes, so they speak with an American pronunciation.

The renderers own the decisions that a listener hears as stress and rhythm: where a primary and a secondary stress
fall, which function words are reduced, how punctuation is passed to the voice as pause symbols, and where a long text
is split between words into parts that fit the voice graph. Every symbol that a renderer can emit is proved to be in
the voice's symbol table by tests.
