# The Listening-Improvement Loop

## Fast path for listening flags

A batch of flags is corpus rows plus a data or rule tweak, a corpus run and the targeted tests: minutes, not hours.
Work in the checkout you are in; the commands use its own files. Use net10.0 only and run one build or test at a time.

```pwsh
pwsh ./scripts/corpus.ps1 -Explain "the flagged sentence"  # ~10 s: rule id, code line, IDEAS.md section, data rows
                                                           # (one sentence per call, so loop a file of sentences with -NoBuild after the first; a
                                                           # smart quote cannot be typed in a pwsh string, read the sentence from a UTF-8 file)
                                                           # (shows no phonemes: for a phoneme flag run `scripts/review.ps1 -File words.txt -All` and read the `word` rows, source and phones; on a build error it prints the error once per sentence)
pwsh ./scripts/corpus.ps1                                  # ~15 s: the whole corpus; prints only the rows that moved
pwsh ./scripts/corpus.ps1 -Tests normalizer                # ~90 s: the corpus, then the tests of a normalizer change
pwsh ./scripts/corpus.ps1 -Tests g2p                       # ~35 s: the tests of a Phonemes.En change (no corpus)
```

1. **Find it.** `-Explain` prints what `speech-cli analyze --explain` prints and a "Where" section: for each rule id the
   lines of the code and the heading of `IDEAS.md` that hold it, and the data rows that name a word of the sentence.
2. **Add rows first** to `data/normalization-examples/examples.tsv`: the flagged sentence with its ideal and two or
   three counter-examples (see "A New Normalization Case"). A new id is the highest plus one.
3. **Fix** in the place the symptom names (below), then run `scripts/corpus.ps1`. It refreshes the `current` column and
   prints new deviations, new matches, changed outputs, new rows, and the counts (match, holdout, unlisted, stale).
   Done when: no new deviation, no unlisted deviation, no stale known-deviation, and every changed output is intended.
4. **Run the tests** of the change (below), then `pwsh ./fix.ps1 -Changed` and
   `pwsh ./lint.ps1 -Changed -Base <the branch this one is stacked on>`. `-All` of `build.ps1` and `lint.ps1` is for the
   pull request, once, not per flag. The lint run is long and prints the spelling errors early, so never cut its output
   to the last lines: run it to a file or `Select-String 'error|FAILED'` and check the exit code (a word such as a
   respelled sound is "unknown" to the spelling check: write phonemes, `IY1`, instead; never add the word to
   `.textlint.yaml`).

**Symptom to location** (the flag category of the export, then the file):

- A word said wrongly by the dictionary or the letter-to-sound model (`mispronounced-word`):
  `data/phonemes-en/lexicon-additions.tsv` (a word CMUdict lacks), `lexicon-corrections.tsv` (a wrong dictionary entry,
  also a word CMUdict has with the wrong vowel: `instantaneous`; `-Tests g2p` fails a row in the additions that the
  dictionary lists), `form-overrides.tsv` (an inflected form the morphology cannot derive). The plural and `-ed` forms
  follow the stem. A change of the rule for a prefix or a compound moves pinned sentences: the Kokoro and Piper goldens
  (`TestData/*-pipeline-golden.tsv`, with token ids) and `data/listening/findings.tsv` replays; `-Tests g2p` names them.
- A heteronym with the wrong reading (`wrong-heteronym`): `data/text-en/train.tsv` and a retrain, see "Triage by
  Category"; this is the one fix that needs the trainer's data and model checks. Rows first, in their own commit:
  `train.tsv` (next id `syn4-n`), `synthetic-provenance.tsv`, a `regression.tsv` row for the flag, an analyzer test it
  points to, `gaps-v4.tsv` counts and the `MANIFEST.tsv` hashes (`trainer check-data` prints the expected values; edit
  them in; the data README is pinned there too, and its row counts and the RUN-LOG entry are written by hand). Put the
  new analyzer test at the END of `EnglishTextAnalyzerReadingTests.cs`: the `ref` column of `regression.tsv` names test
  line numbers, and a test inserted above them moves every one. Write a few rows of the contrasting reading as well
  (a present row that repeats the flagged words turned the flag worse), then read `evaluate --flips-against`: a broken
  row of the word in another set is a tie to judge, and a Kokoro or Piper golden (`-Tests normalizer` names it) that
  pinned the old reading is edited by hand, symbols and token ids (a symbol's id is read from any other golden row).
  Then, in a mechanical commit, `train`, `evaluate --flips-against <the old heteronyms.bin>` (only the word
  may flip), `evaluate --gate`, `train --check`, `evaluate --write`, `evaluate --check --gate`: about five minutes
  (README of the trainer).
- An acronym or initialism read as a word, or spelled wrongly: `Resources/normalization/acronyms.tsv` (`EEG`, `ALS`).
- A name, code, product, place or established form: `name-tokens.tsv` (letter-digit names and pre-release tags such as
  `alpha`), `mixed-case-names.tsv`, `letter-compounds.tsv`, `places.tsv` (also state codes), `zones.tsv`, `idioms.tsv`,
  `code-words.tsv`, `word-parts.tsv` (camel-case parts).
- An abbreviation, unit, currency, symbol, month or weekday: `abbreviations.tsv`, `latin-abbreviations.tsv`,
  `units.tsv`, `currencies.tsv`, `symbols.tsv`, `calendar.tsv`.
- Context decides the reading (a year or a count, a unit before a noun, a Roman numeral, `may`): the cue words of
  `cues.tsv` (grouped by the cue lists of ideas I-09 to I-15) or `roman-contexts.tsv`; the decision itself is a rule.
- A number, date, time or identifier shape read wrongly (a rule): `NormalizationSubsystem/DecisionTable.cs` holds the
  ordered rule blocks (`// T-nn.m`, the first match wins). The tests of a block are the facts in `NumericFacts.cs`
  (groups T-00 to T-08, T-13, T-15) or `WordFacts.cs` (T-09 to T-12, T-14, T-16 to T-18); the words come from the
  readings in `NumericReadings.cs`, `TechnicalReadings.cs` (versions, IP, phone), `WordReadings.cs` (Roman numerals,
  abbreviations, places, plurals) and `DialectReadings.cs` (hyphenated, camel-case, formulas, URLs, paths, hex).
  Markup, invisible characters and the prepare-stage rules (`P-nn`) are in `TextPreparer.cs`.
- Stress, rhythm or pauses (`prosody-or-pause`), and `voice-glitch`: not the normalizer; see "Triage by Category".

**Tests to run**, by kind of change (all net10.0):

- **A normalizer data file or code** (`Resources/normalization/*.tsv`, `NormalizationSubsystem/`): the corpus run, then
  `scripts/corpus.ps1 -Tests normalizer`: Text.En.Tests, Phonemes.En.Tests, Kokoro.Tests without the real-model tests
  (`Generate_Real*`, about 50 s that no front-end change can affect) and Piper.Tests. Kokoro and Piper pin 100 sentences
  each, 32 of them with digits or symbols that the corpus does not hold, so they stay in the set (about 15 s together).
- **A Phonemes.En lexicon table or rule** (`data/phonemes-en/*.tsv`, the phonemizer): `scripts/corpus.ps1 -Tests g2p`;
  the corpus is not involved.
- **Text.En heteronym code, the tokenizer, the analysis subsystem or `data/text-en/`**: the above, plus the trainer's
  data and model checks (the Text.En data and model checks of `lint.ps1`; the trainer is a repository-only
  tool with no tests of its own). They score heteronym sentences, so a normalizer or lexicon change leaves them alone:
  skip them locally and leave them to CI, whose `lint.ps1` also re-checks the model and the training data. The last
  batch of seven normalizer and lexicon commits moved no golden, model, record or manifest.
- **Kokoro model package code** (not the front end): the Kokoro tests in full, including `Generate_Real*`.

**Documentation rule.** Owner decisions and examples are recorded in `data/normalization-examples/CONVENTIONS.md` (a
`### Rn:` block; the next free number is `R62`; the corpus test reads the defined ids from that file, so no test edit is
needed) and in the corpus rows. A new decision-table rule id must also be in the `IDEAS.md` catalog, which
`SpecConsistencyTests` enforces. Requirements, design and verification documents are per software item (a unit or a
file), never per rule: touch them only when the responsibility or interface of an item changes. Do not write a plan
document for a flag batch.

Measurements against reference engines and held-out data say how often the front end agrees with a label, but only a
listener hears what a voice actually says. The quality of the spoken output is therefore improved in a loop that starts
and ends with listening. Every step of the loop exists in the repository today, and every step after the export is done
by a developer by hand.

**Scope.** The loop improves the DEMA English front end, `DemaConsulting.Speech.Text.En` and
`DemaConsulting.Speech.Phonemes.En`. It therefore applies only to the models that speak through that front end, which
today are the direct ONNX Piper and Kokoro models. Other synthesis models do not use the front end, and speech-to-text
has no text front end at all, so a fix made in this loop does not change them.

The figure below shows the six steps. Follow the arrows from listening to shipping; the dashed arrow back to the start
is the point of the loop: a shipped fix is listened to again, with new text.

![The listening-improvement loop: listen in the Proofreader, flag and export a TSV row with the category, the readings
with their confidence and the phonemes, triage by category, fix the Text.En heteronym classifier with training data or a
cue prior, the Text.En normalization rules, the Phonemes.En lexicon additions and corrections tables or the Phonemes.En
rendering rules, lock the flagged sentence in the regression overlay or a golden test and record the finding with its
class in the listening findings archive, run the quality gate, golden
tests, regression overlay and check commands, ship, and listen again with new
text](technical-overview-listening-loop.svg)

## Machine review

Before anyone listens, an agent can read the front end's output for a whole story. The review tool
(`tools/DemaConsulting.Speech.TextReview`) splits the text into the sentences the Proofreader plays, runs each through
the front end as the voices do, and prints only the risky rows as TSV: seconds for a 10,000-word story.

```pwsh
pwsh ./scripts/review.ps1 -File story.md -Out artifacts/story-review.tsv   # -Threshold 0.95 or -AllHeteronyms looks harder
```

The `kind` of a row says what to check: `normalized` (a number, symbol, abbreviation, hyphenation or capitals read
another way: `source_text`, `reading`, `rule`), `guessed-pronunciation` (a word outside the lexicon, corrections and
additions: `phonemes`, `phoneme_source`) and `heteronym` (the chosen sense, its runner-up and `confidence`). The columns
are in the tool's README; `sentence_index` is the Proofreader's sentence number.

**Judging the rows.** The normalizer works sentence by sentence and perfection is not the goal. For each row ask what a
careful reader of that sentence alone would say:

- **Sentence-local:** the right reading is knowable from the sentence itself (`St.` after `221B Baker` is Street, a
  `1,250` before `pounds` is a count). A wrong reading is flagged and then fixed on the fast path.
- **Context-dependent:** the right reading is knowable only from other lines of the story (an abbreviation or code
  defined earlier, a name spelled out in another paragraph). It is logged, with the defining line quoted, and is NOT
  fixed: no special-case rule is added for it.

**Writing the flags.** Write the sentence-local findings to `artifacts/<story>-text-review-flags-<yyyyMMdd-HHmmss>.tsv`
in the Proofreader's export format (columns `id sentence span word category note model settings readings phonemes
sentence_index`, see the Proofreader README, "TSV export"): copy `sentence`, `span` (`start-end`), `readings`
(`word=reading(confidence)`), `phonemes` and `sentence_index` from the review row; `word` is the source text; `category`
is `normalization` for a `normalized` row, `mispronounced-word` for a `guessed-pronunciation` row and
`wrong-heteronym` for a `heteronym` row; `model` is `text-review`; `settings` is empty; `note` says what is wrong and
what the right reading is. Number the flags from 1. The fast path above takes the file from there, with the sentences
and categories as the Proofreader would give them. Write the context-dependent findings to
`artifacts/<story>-text-review-context.tsv` (columns `sentence_index sentence word reading note defining_line`); they
are for the owner to read and are not flags.

**Clean-room cases.** Any source may be read, copyrighted or not, but its wording is never committed. Each finding
becomes original cases for the corpus and the tests: a minimal sentence that isolates the problem, two or three
variants with another number, case or punctuation, and a near-miss that must not change. Mark the provenance of such
rows `machine-review-<yyyyMMdd>; clean-room`.

## Listen

The listening tool is `tools/DemaConsulting.Speech.Proofreader`, a desktop application for developers. It is never
packed or shipped, it works offline, and it lists only the models that are already installed. It splits a pasted text,
a `.txt` file or a simple Markdown file into sentences with the library's own English sentence analysis, so the
sentences match what the models speak, and plays them one by one. The next two sentences are synthesized ahead, and
every sentence is cached per model and settings, so a replay or a comparison is instant. In A/B mode each sentence
plays through two models, or one model with two settings, one after the other.

Two tabs follow the current sentence and separate front-end errors from voice errors:

- **Analysis** shows the Text.En analysis: each normalization (the written and the spoken form), each heteronym reading
  with its confidence (low-confidence readings are marked), the pronunciation overrides and the part of speech of each
  token.
- **Phonemes** shows, for Piper and Kokoro, the phoneme string of every text that the backend received, and for each
  word where its pronunciation came from: the lexicon, a heteronym reading, spelling, or the letter-to-sound model.

## Flag and Export

When a sentence sounds wrong, the listener presses `F`, optionally after selecting the offending word, picks a category
and adds a note. A flag records what was actually heard: the model, its settings, and a snapshot of the readings and
the phonemes of that sentence, captured when its audio was played. The categories are `wrong-heteronym`,
`mispronounced-word`, `normalization`, `missing-or-extra-word`, `prosody-or-pause`, `voice-glitch` and `other`.

A session is saved as JSON, and the flags are exported as a tab-separated file with one row per flag. The columns are
the flag number, the sentence, the span and the word that was selected, the category, the note, the model and its
settings, the readings (`word=reading(confidence)` for each heteronym in the span or sentence), the phonemes that the
model consumed and the sentence number. The readings and phonemes columns are what make triage possible without
synthesizing the sentence again.

## Triage by Category

The category says which component made the wrong decision, and so where the fix belongs. The readings and phonemes of
the row confirm it: if the phonemes are right but the audio is wrong, the front end is not at fault.

- **`wrong-heteronym`**: a heteronym read with the wrong reading (`read` as the present instead of the past). It is
  fixed in the Text.En heteronym classifier, with new reviewed rows in its training data in `data/text-en/` and
  retraining, or with a hand-written cue prior. The trainer fits every word from its own rows only, so the step is:
  add rows for that word to `train.tsv`, run `train`, and check with `evaluate --flips-against <previous model>` that
  only that word changed. A retrained model is accepted by the statistical gate: the goldens follow it, and the flip
  report shows every golden or flagged sentence whose reading it changes. A word
  that has a dictionary pronunciation for only one of the senses that text uses (the lowercase *id*, which AI text
  writes for the identifier and for *I'd* without its apostrophe, and which the dictionary has only as the Freudian id)
  is made a new lemma of the inventory with a reading per sense, whose pronunciations are table rows that need not be in
  the dictionary, and the classifier learns the senses from new own-written training rows; because the new lemma is its
  own group, it changes no earlier reading and the flip report lists only it. Rows written knowing the failing sentence
  are recorded as such: they repair the model, but they are not independent evidence.
- **`normalization`**: a number, unit, date, symbol or abbreviation expanded wrongly. It is fixed in the normalization
  rules of Text.En and their abbreviation and initialism tables.
- **`mispronounced-word`**: one word pronounced wrongly. It is fixed in the Phonemes.En lexicon tables in
  `data/phonemes-en/`: the corrections table for a wrong dictionary entry, the additions table for a word the
  dictionary lacks. A wrong reading pronunciation or morphology rule is fixed in its own table or rule.
- **`prosody-or-pause`**: wrong stress, rhythm or pausing. It is fixed in the rendering rules of Phonemes.En (stress,
  weak forms and punctuation); a pause caused by where the text is split into utterances belongs to the chunking
  profile of the model package.

The other categories (`missing-or-extra-word`, `voice-glitch` and `other`) are investigated one by one. Past cases were
fixed in the model package (for example the way the Piper engine framed the start of an utterance) or found to be the
behavior of the voice itself: a flagged `live` whose phonemes were right was traced to the voice's own sampling, not to
the front end, and the settings were kept. A short Kokoro line heard as "nine-t" was first recorded as the voice's own
behavior and was later fixed in the model package, before the decoder: the duration of the final sound of a short line
is capped through an optional input of the model graph (*Listening Fixes 15*, class `kokoro-short-utterance-tail`). The
first version capped every short line that ends in a vowel or nasal, and the owner heard the end of *twenty* clipped
to "twe": the long final span exists in many words without the noise, and shortening it changed the whole word. The fix
that followed runs the line as the model predicts it and caps the final sound in a second run only when the audio ends
in the noise burst (*Listening Fixes 16*). An
audio-side detector that was built first was rejected after listening as a harsh cut-off, so the lesson is that a fix
for a defect of the voice is accepted by the listener, not by a metric, and that a cap that is not triggered by the
defect itself will act on the lines that did not have it.

## Fix and Lock It In

A fix is made in the component that the triage named, and the flagged sentence is then added to the evidence so that
the error cannot return unnoticed:

- **A heteronym sentence** becomes a row of the regression overlay, `data/text-en/regression.tsv`, with the origin
  `listening` and a reference to where the flag was recorded. The overlay holds the sentences that the model has to keep
  getting right; it is never trained on, and `check-data` verifies every reference and recomputes whether the sentence
  was seen in training. The data manifest is updated after the edit.
- **Any other sentence** becomes a row of a golden test, such as the sentence golden of Phonemes.En or the pipeline
  goldens of the Piper and Kokoro packages, with its reviewed expected phonemes, or a unit test of the rule that was
  changed. A changed golden line is a behavior change and is reviewed line by line; wrong output of a rule is fixed in
  the code, never in the golden. For a heteronym the goldens pin the committed model's reading, right or wrong: a model
  change that passes the gate regenerates them, and each changed reading is reviewed against the flip report. A golden
  sentence that allows two readings is split into one unambiguous sentence per reading, and a golden or listening
  sentence may never become a training row.

A flag fix is corpus rows plus a rule or data tweak, a corpus run and the targeted tests. Owner decisions and examples
are recorded in `data/normalization-examples/CONVENTIONS.md` and the corpus rows. A new decision-table rule id must also
be in the `IDEAS.md` catalog, which `SpecConsistencyTests` enforces. Requirements, design and verification documents are
per software item, never per rule: they are touched only when the responsibility or the interface of an item changes.

## Record the Finding

Every flag, whether it was fixed, declined or traced to the voice, is also recorded in the listening findings archive,
`data/listening/`. The archive keeps the issue and not the text: a record holds the flagged word or short span, the
minimal context that the issue depends on in the maintainers' own words, the phonemes at the time of the export, the
phonemes that the listener expected, what was done and what pins it. The sentence that was listened to is never stored,
because the texts are copyrighted or share-alike and the exports stay local. Each record belongs to one class
(`classes.tsv`) that names the larger issue, the rule that was adopted and the counter-examples that must not change, so
that a later change can be checked against the whole family of problems and not only against one sentence.

The archive is guarded by a replay test. For every finding that changed phonemes it renders a short example sentence,
written for the archive, through the real English front end and the renderer of the model, and expects the flagged span
to render as recorded. A rule change that brings a fixed finding back makes the test fail, and the failure names the
finding and its class and prints the rule and the counter-examples of the class. The expectations are written by hand
and are never regenerated: if the replay fails, the rule is fixed and not the record. A finding that is a known miss
pins the wrong output and the correct target, so it fails when it is fixed and has to be promoted.

The steps for a new batch, from the export to the replay example, are in "Adding a Batch" in `data/listening/README.md`.
The export name carries the date and time, so earlier exports are never overwritten.

## A New Normalization Case

The normalizer will keep meeting text nobody has seen, so a new case follows one short path, and the corpus in
`data/normalization-examples/` makes it safe: its rows are the specification, and one test names every row that a
change moved. Take the case through these steps:

1. **Record the finding** in the listening archive (see "Record the Finding").
2. **Add example rows** to `data/normalization-examples/examples.tsv`: the sentence and its `ideal` reading, two or
   three counter-examples that must stay unchanged, and the `ideas` and `basis` columns. A new id is the highest plus
   one and is never reused; leave `current` empty.
3. **Classify the fix**:
   - **(a) A data edit** in a list, `Resources/normalization/*.tsv`: no code change. An unlisted capital token of three
     to five letters with a vowel (`USDA`) is read as a word. The row
     `USDA<TAB>U S D A<TAB>letters<TAB>no<TAB>exact`, written like the `EPA` row of `acronyms.tsv`, spells it.
   - **(b) A new owner convention** in `data/normalization-examples/CONVENTIONS.md`, a `Qn` or `Rn` decision that
     changes labels. `R49` is one: a leading `#` and a space at the start of a line is a silent heading marker
     (`# 5 Results` is `Five Results`). It is a block with a **Decision** and **Examples**, the rows it relabels get
     `convention:R49` in `basis`, and the next free number is `R62`.
   - **(c) A new decision-table rule**: a named predicate in `NumericFacts` or `WordFacts`, a reading in the
     `*Readings` files and a rule block in `DecisionTable.cs`, documented in `data/normalization-examples/IDEAS.md`
     with its precedence. Rule `T-01.2` reads a round hundred before a counted noun as "N hundred" (`1500 people` is
     `fifteen hundred people`). Its predicate is `NumericFacts.IsRoundHundred`, with `IsCountedAfter`; its words come
     from `Verbalizers.Grouped`; its block in `DecisionTable.BareDigits` is a `// T-01.2` comment and an `if` on the
     two tests that returns `Spoken(piece, "I-61", "T-01.2", ...)`. The first block that matches wins, so it stands
     before `T-01.3`. The rule ids of the code and of `IDEAS.md` must be equal: `SpecConsistencyTests` fails when
     they differ.
4. **Run the corpus test**, which names the rows that changed or still deviate:
   `dotnet test test/DemaConsulting.Speech.Text.En.Tests -f net10.0 --filter-method "*NormalizationExamples*"`.
5. **Park a row only for a reason.** A row that cannot be matched without a one-off hack goes to
   `data/normalization-examples/known-deviations.tsv` with a one-line reason; the test fails on a stale entry.
6. **Explain, then refresh.** `speech-cli analyze --explain --text "..."` shows which idea and rule produced each
   spoken form and why a heteronym got its reading. At the end set `SPEECH_UPDATE_EXAMPLES=1`, rerun the corpus
   test to refresh the `current` column, and review the diff.

## Run the Gates

Before a change is accepted, the gates must pass:

- **The quality gate**: `evaluate --gate` of the Text.En trainer: the regression overlay, both holdouts and the
  generalization set must each reach their threshold, and the flip report lists every scored sentence that changed (see
  the English front end).
- **The golden tests**: the readings golden (one sentence per reading id, end to end), the sentence, renderer and
  letter-to-sound goldens of Phonemes.En and the pipeline goldens of the Piper and Kokoro packages, run by `build.ps1`
  with the rest of the test suite.
- **The regression overlay**: `evaluate --set regression` reports the overlay with and without the cue priors, and the
  committed evaluation record holds every overlay row, so a changed reading on a flagged sentence changes the record.
- **Reproducibility**: `check-data`, `train --check` and `evaluate --check` verify the data folder, retrain the
  heteronym model and recompute the evaluation record byte for byte; CI runs them on Windows, Linux and macOS. The
  Phonemes.En tools have their own `--check` modes (`build-lexicon`, `train-lts` and `propose-readings`), run by the
  developer after a change to their inputs.

## Ship and Listen Again

The fixed front end reaches users with the next release of the Piper and Kokoro packages, which depend on it. The
loop then starts again with new text, because the regression overlay and the goldens guard only the sentences that
were already heard; new errors are found only by listening to sentences that nobody has heard yet.
