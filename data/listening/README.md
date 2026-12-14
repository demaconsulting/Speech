<!-- markdownlint-disable MD013 MD060 table-too-wide -->

# Listening Findings Archive

License: MIT (this repository); the archive contains no third-party text

Every pronunciation problem that a listener flagged in the Proofreader, kept as an issue record with the larger class of
problem it belongs to. The records exist so that a rule which is changed later cannot quietly bring a finding back: a replay
test runs a short example sentence for each finding through the real English front end and fails, naming the finding and its
class, when the flagged span no longer renders as recorded. The listening loop is described in
[the listening-improvement loop](../../docs/technical_overview/listening-loop.md); this folder is its memory.

## Contents

| File | What |
| --- | --- |
| [classes.tsv](classes.tsv) | one row per generalized class: the larger issue, the rule that was adopted, the counter-examples that must not change and the limits |
| [findings.tsv](findings.tsv) | one row per raw finding, with its class, its resolution, what pins it and the replay example |

Both files are UTF-8 without a byte order mark, LF line ends, tab separated, one header row, no quoting, no tab or line break
inside a field. There is no manifest: nothing here is generated or hash-pinned. The check is the replay test,
`SpeechPhonemesEn_ListeningFindings_ReplayedExample_KeepsTheExpectedPhonemes`, and the structure test
`SpeechPhonemesEn_ListeningFindings_Archive_IsWellFormed`, both in
`test/DemaConsulting.Speech.Phonemes.En.Tests/SpeechPhonemesEnTests.ListeningFindings.cs`.

## Provenance Policy: No Source Text

The texts that the owner listens to are copyrighted fiction or share-alike articles. **Nothing of them is stored here.**

- Record the reported issue, not the sentence it was found in. Keep the flagged word or the short span and describe the
  minimal context that the issue depends on in the maintainers' own words (for example "after the auxiliary had in a past
  narrative", "inside an all-caps shouted run", "sentence-final adverb").
- Never paste a source sentence or passage, and never reword one lightly. A span is a few words at most.
- The replay example is a new sentence written for this archive. It must be short (at most 120 characters), keep the context
  cue that the rule needs and say nothing else. The test refuses an example that equals a sentence of the regression overlay or
  the pipeline golden, which are the corpora that hold listening sentences.
- The Proofreader exports stay local (they are never committed; the repository ignores only the `artifacts/` folder, so keep exports there or outside the work tree). Their sentence column is never copied; their phoneme column is
  the source of the phonemes at the time.

## findings.tsv

| # | Column | Content |
| --- | --- | --- |
| 1 | `id` | `L{PR}-{NN}`: the pull request number as three digits, then the number within the batch in export order (`L106-25`). Ids never change and are never reused |
| 2 | `batch` | the pull request that fixed or recorded the batch |
| 3 | `export_date` | ISO `YYYY-MM-DD` of the export when the export survives (provenance `export`) and of the listening day for a `probe` row; for a reconstructed row `<=YYYY-MM-DD`, the latest possible export date (the day of the batch work), never an invented date. The test enforces this form |
| 4 | `provenance` | `export` (phonemes at the time from a surviving export), `reconstructed` or `probe` (see *Provenance of the Rows*) |
| 5 | `export_ref` | the original export label and row, without a path (`kokoro flags-2 #4`), the owner's item number for a `probe` row (`probe listening #12`), or `-` |
| 6 | `model` | `kokoro-onnx-v1_0-en` or `piper-onnx-libritts-r-en-us-medium`, the ids that the export file names use |
| 7 | `settings` | the voice or speaker (`voice=am_adam`, `speaker=0`) |
| 8 | `span` | the flagged word or short span |
| 9 | `listener_category` | the category the listener chose |
| 10 | `actual_category` | the category after triage; it names the component that made the wrong decision |
| 11 | `problem` | what was heard against what was expected, in the maintainers' words |
| 12 | `context` | the minimal context the issue depends on, described and not quoted |
| 13 | `phonemes_then` | the phonemes of the span at the time of the export, or `-` when the span was absent |
| 14 | `phonemes_expected` | the phonemes of the span that the listener expected, as rendered in the original context after the fix; for a voice finding the unchanged phonemes |
| 15 | `disposition` | see *Dispositions* |
| 16 | `resolution` | the pull request, the "Listening Fixes N, item k" reference in `docs/evaluation/phonemes-en/renderers.md` and a one-line description of the fix |
| 17 | `commit` | the 8-character hash of the fixing commit, several separated by semicolons, or `-` for a finding that changed nothing. For batch 106 these are commits of the branch (reachable only through its remote branch, since the pull request was squashed); for the reconstructed batches 99, 100 and 103 it is the squash commit of the pull request, because their branch commits are reachable from no branch. The squash commit of every pull request is in the git log |
| 18 | `pinned_by` | what keeps the fix from returning, as tokens separated by semicolons: `golden:jNN` (a row of `test/DemaConsulting.Speech.Onnx.Kokoro.Tests/TestData/kokoro-pipeline-golden.tsv`; the test checks that it exists), `overlay:reg-NNNN` (a row of `data/text-en/regression.tsv`; checked), `test:<TestName>`, `data:<file under data/>` or `none` |
| 19 | `class_id` | the one primary class of the finding, an id of `classes.tsv`; a second class goes in `note` |
| 20 | `replay_model` | `kokoro` or `piper`, the renderer that the replay uses, or `none` for a finding that changed no phonemes (a chunking change) |
| 21 | `replay_sentence` | the self-authored example sentence; empty when `replay_model` is `none` |
| 22 | `replay_phonemes` | exactly what the flagged span must render to today in the example; empty when `replay_model` is `none` |
| 23 | `replay_correct` | only for a `residual` finding: what the span would render to if the finding were fixed; empty otherwise |
| 24 | `note` | a second class, a discrepancy or a caution for the next reader; `-` when there is nothing to say |

A field that has nothing to say holds `-`; only the replay columns may be empty.

### Vocabularies

- **Categories** (`listener_category`, `actual_category`): `wrong-heteronym`, `mispronounced-word`, `normalization`,
  `missing-or-extra-word`, `prosody-or-pause`, `voice-glitch` and `other`, the keys of the Proofreader. The triage often
  changes the category: a word flagged as mispronounced can be a normalization error, and a flagged pause can be the voice.
- **Models**: `kokoro-onnx-v1_0-en` and `piper-onnx-libritts-r-en-us-medium`.
- **Provenance**: `export`, `reconstructed`, `probe`.
- **Replay models**: `kokoro`, `piper`, `none`.

### Dispositions

| Disposition | Meaning |
| --- | --- |
| `fixed` | a rule, a data row or a prior was changed and the replay pins the result |
| `owner-decision` | the owner chose between several valid readings (the word *dash* between digit groups, year style for an identifier, a pronunciation of a name); pinned like a fixed finding |
| `voice` | the phonemes are right and the sound is the voice's own behavior; nothing was changed and the replay pins the unchanged phonemes |
| `declined` | an optional change was considered and rejected, with the reason in the record; the replay pins the phonemes as they are |
| `residual` | a known miss that was not fixed; see *Known Misses* |
| `control` | a correct counterpart flagged or kept as a reference; replayed to pin the correct output (for example `L099-13`, the good-prosody half of the `L099-12` voice pair, and `L103-16`, the correct AIC plural) |

## classes.tsv

A finding is one instance; a class is the larger issue it belongs to. The class is what makes a later rule change checkable
against the whole family and not only against the sentence that was heard.

| Column | Content |
| --- | --- |
| `class_id` | a kebab-case slug, the key that `findings.tsv` uses |
| `name` | a short name |
| `component` | the component that owns the rule, one or more (separated by semicolons) of `Text.En normalization`, `Text.En heteronym`, `Phonemes.En lexicon`, `Phonemes.En morphology`, `Phonemes.En phonemizer`, `Phonemes.En renderer`, `model chunking`, `voice` |
| `larger_issue` | the family of problems that the findings are instances of |
| `rule_adopted` | the rule, data row or prior that was adopted, or the statement that none was and why |
| `counter_examples` | the words and constructions that must not change, as far as they are asserted by tests |
| `limits` | what the rule deliberately does not cover and the known costs |

A class may be merged or split when its source material says so, but every finding keeps exactly one primary class. The
replay failure message prints the class name, its rule and its counter-examples, so that whoever broke a finding sees at
once what the rule was meant to do and what else it must leave alone.

## The Replay

The replay test is one theory over `findings.tsv`: a case for every finding whose `replay_model` is not `none`, so the id is
in the name of the case. It runs `replay_sentence` through the real `EnglishTextAnalyzer`, the phonemizer and the renderer of
the model (the Kokoro renderer with the weak forms of the Kokoro package, or the Piper renderer), and looks for
`replay_phonemes` in the rendered string. The match is a whole run: it must start the text or follow a space or an opening
mark, and end the text or precede a space, a clause mark, a closing mark or a dash, so that a short span is not found inside a
longer one. The capability profile of a model package, which only joins and splits segments, is not part of the replay; a
finding that is a chunking change has `replay_model` `none` and is pinned by the tests of the model package.

The expectations are written by hand from what the listener wanted and are never regenerated. If a rule change makes a
replay fail, the rule is fixed, not the record. A retrained heteronym model that flips an example is reviewed like a golden
flip: add a second example for the weak cue and do not edit the expectation silently.

### Known Misses

A finding that is not fixed (`residual`) pins the current wrong output in `replay_phonemes` and carries the correct target in
`replay_correct`. The replay fails in both directions: when the span renders to something else (the known miss changed) and
when it renders to `replay_correct` (the finding is now correct: change the disposition to `fixed`, move the target into
`replay_phonemes`, empty `replay_correct` and add the commit and the pin). A skip would hide both. The same convention keeps
the regression overlay row of the text analysis, which holds the correct label and is counted as a disclosed miss.

## Provenance of the Rows

- `export`: the phonemes at the time come from the Proofreader export that was made for the listening round.
- `reconstructed`: the original export was overwritten or lost. The phonemes at the time, the problem and the resolution come
  from the maintainers' session summaries of that round, cross-checked against the *Listening Fixes* sections of
  `docs/evaluation/phonemes-en/renderers.md` and the pipeline goldens. Where the summary and the repository disagree, the
  repository wins and the difference is in `note`.
- Batches 99 and 100 are reconstructed: their exports were overwritten when the same file names were reused, and no copy
  survives. The date is `<=` the date of the squash commit of the pull request, the `commit` column is that squash commit (the
  branch commits were squashed and are not reachable from any branch of the repository), the export label is the label and
  row number that the *Listening Fixes* sections use, and the phonemes at the time come from the session summaries. A row
  whose summary kept only the tail of a span says so in `note`.
- Batch 103 is reconstructed too: its exports (`flags-5` to `flags-7`) no longer exist, and the file names `flags-1` to `flags-4`
  were reused by batch 106. The date is `<=2026-12-05`, the date of the squash commit (`6a4162e4`), which is the `commit` of
  every changed finding; the export label is the file and row that the *Listening Fixes 11* section uses, and the phonemes at
  the time come from the session summaries. The one known miss of the archive, `L103-09` (`residual`), and a control,
  `L103-16`, are in this batch.
- `probe`: the owner listened to sentences that were generated from a word probe (community dictionaries and issue reports
  of other projects, used only as a source of candidate words) and marked items wrong or fine; there is no Proofreader export.
  The `export_date` is the exact day of the listening, the `export_ref` is the owner's item number (`-` for a fine item
  whose number was not kept), the phonemes at the time are the output of the front end of the repository before the fixes
  of the batch, and the problem as heard and the context come from the owner's report in the maintainers' words. Batch 115
  is the only `probe` batch.

- Batch 113 has no export file: `L113-01` was heard live in `speech-cli` and is recorded from that session, and `L113-02` to
  `L113-04` are observations of a probe of the same sentence frame, not heard. All four are `reconstructed` (the only value for
  a row without an export) with the export reference `-`, and the date is `<=2026-12-07`, the day of the batch work. The pull
  request number 113 is the planned number: if the pull request gets another number, rename the batch and the ids before it is
  merged.

## Archived Batches

| Batch | Pull request | Date | Model | Findings | Provenance |
| --- | --- | --- | --- | --- | --- |
| 99 | #99, *Listening Fixes 7* to *9* | <=2026-12-03 | Piper LibriTTS-R, `speaker=0` (8 findings), and Kokoro v1.0, `am_adam` (7) | 15 (`L099-01` to `L099-15`) | reconstructed |
| 100 | #100, *Listening Fixes 10* | <=2026-12-04 | Kokoro v1.0, `am_adam` | 13 (`L100-01` to `L100-13`) | reconstructed |
| 103 | #103, *Listening Fixes 11* | <=2026-12-05 | Kokoro v1.0, `am_adam` | 17 (`L103-01` to `L103-17`) | reconstructed |
| 106 | #106, *Listening Fixes 12* | 2026-12-05 | Kokoro v1.0, `am_adam` | 25 (`L106-01` to `L106-25`) | export |
| 113 | #113 (planned number), *Listening Fixes 13* | <=2026-12-07 | Kokoro v1.0, `am_adam` (3 findings), and Piper LibriTTS-R, `speaker=0` (1) | 4 (`L113-01` to `L113-04`) | reconstructed |
| 115 | #115 (provisional number), *Listening Fixes 14* | 2026-12-07 | Kokoro v1.0, `am_adam` | 25 (`L115-01` to `L115-25`): 17 findings and 8 controls | probe |
| 117 | #117 (planned number), *Listening Fixes 16* | <=2026-12-08 | Kokoro v1.0, `am_adam` | 1 (`L117-01`) | reconstructed |
| 118 | #118 (planned number), *Listening Fixes 17* | <=2026-12-08 | Kokoro v1.0, `am_adam` | 3 (`L118-01` to `L118-03`) | reconstructed |
| 122 | #122 (planned number), *Listening Fixes 18* | <=2026-12-09 | Kokoro v1.0, `am_adam` | 23 (`L122-01` to `L122-23`): 21 findings, 1 voice finding and 1 control | reconstructed |
| 135 | #135 (planned number) | 2026-12-13 | Kokoro v1.0, `am_adam` | 14 (`L135-01` to `L135-14`): 12 fixed, 1 residual and 1 voice finding | export |

Batch 135 notes. The Proofreader flags of 2026-12-13 (Kokoro v1.0, `am_adam`): one export of one flag (`L135-01`) and one
export of 13 flags (`L135-02` to `L135-14`, in export order); the exports stay local and their sentences are not stored, so each
row has the issue, a described context and a self-authored replay example, and the phonemes at the time are the export's. The
planned pull request number 135 may change: rename the ids, the batch column and the test registry before it is merged. The
`commit` column holds the hashes of the branch commits, which change if the branch is rebased. Classes: `L135-01`
`switch-state-slash-pair` (R53); `L135-02` `code-number-reading`, a **residual**: the digits of the series designation are
read digit by digit and the fix (the scorer of convention R55) is a separate change that needs the owner's approval of the
labels it moves, so the row pins the wrong output and the target and has to be promoted when it is fixed; `L135-03` and
`L135-13` `re-prefix-full-vowel`; `L135-04`, `L135-05`, `L135-06` and `L135-14` `hyphen-letter-part` (R52); `L135-07` and
`L135-12` `heteronym-noun-neighbor-training` (training rows written knowing the failing sentences, so not independent
evidence); `L135-08` `initialism-plural-possessive` (R53, the plural with es); `L135-09` `kokoro-ing-compound-apart` (R52);
`L135-11` `en-dash-minus` (R54). `L135-10` is a **voice finding** (class `kokoro-weak-final-syllable`): the last word of an
unterminated heading of 37 phoneme tokens fades almost silently, the phonemes are right, the tail cap of the short-utterance fix
does not apply (it needs a noise burst and at most 32 tokens), and the cause is not clear; the measurements and the lead (the
style vector row of that token count) are in the row and the class, and nothing was changed.

Batch 122 notes. The owner listened live with `speech-cli` (Kokoro v1.0, `am_adam`) built at main `9773f545` and reported the
items in issue #119 (the numbering of the issue is in the `note` column where it matters): there is no export file, so every row is
`reconstructed` with the export reference `-`, the date is `<=2026-12-09`, the day of the batch work, and the phonemes at the time are
what the front end of `9773f545` gave for the same frame (a throwaway probe). The ids follow the items of the batch plan:
`L122-01` and `L122-02` are the dotted address and version numbers read with dot (class `dotted-number-dot`); `L122-03` is the
verb `lead` before *the*, re-checked in this batch and still voice behavior (class `heteronym-lead-verb`, second class
`voice-behavior`); `L122-04` to `L122-06` are the guide `lead` after a possessive or an article (the leash of a dog, the example, the clue;
class `heteronym-guide-context`) and `L122-07` is the control `lead-based` (class `heteronym-material-context`); `L122-08` to
`L122-11` are the words `doorknob`, `dodecahedron`, `wendigo` and `readme` (class `lexicon-single-entry`); `L122-12` is the
initialism `CLI` (class `abbreviation-table-gap`); `L122-13` is the noun `row` for a place in a table or a seating plan, read as
the quarrel (class `heteronym-row-line-context`); `L122-14` and `L122-15` are the Roman numeral after the designator Title and the
one after a digit group of an identifier (class `roman-numeral`); `L122-16` is the hash label before dash-separated digit groups
(class `digit-group-dash`); `L122-17` is the dimension sign between glued measures (class `dimension-sign`); `L122-18` is the
ordinary word BY inside a shouted run (class `shouted-run`) and `L122-19` is the label letter A after a noun (class `letter-label`).
`L122-20` is the word *router*, which the dictionary lists first with the British vowel of *too* (class `lexicon-single-entry`).
`L122-21` is the word *copilot*, which the dictionary lists with the second element unstressed, so the voice ran the two words together (class `co-prefix-compound`: the same fault in *costar*, and a prefix rule for an unlisted *co* compound).
`L122-22` is the product name *DocPilot*, written with a capital in the middle and read as one run-together word (class `mixed-case-compound`: the phonemizer reads such a word of known parts as separate words).
`L122-23` is the lowercase word *id*, which AI text writes for the identifier and, without its apostrophe, for *I'd*, and which was said only as the Freudian id (class `heteronym-new-lemma-id`: a new lemma of the heteronym inventory with three readings decided by the learned classifier, not by a normalizer rule; its replay pins the identifier, and the other two senses are pinned by the overlay, the goldens and the analyzer tests).
The owner listened to items 1 to 13 of the batch on the build of the branch (CLI 0.0.0+2310de4c, Kokoro model bundle b2, `am_adam`) and they passed. *readme* (`L122-11`) is accepted with a residual (not perfect, but better than before), and the voice residual of the verb *lead* before *the* (`L122-03`) is confirmed: no change. `L122-20` to `L122-22` were heard live on the same build and fixed afterwards; they are listed with their `commit` hashes. The owner re-listened to `L122-20` to `L122-23` on the build of commit `f192681e` (Kokoro model bundle b2, `am_adam`) and all passed: the router, *copilot* and *GitHub Copilot*, *DocPilot* with the other mixed-case names and the brand counter-examples, and the three senses of *id* with the uppercase and look-alike counter-examples.
The `commit` column of a row holds the 8-character hash of the branch commit of its fix (a commit cannot contain its own hash, so
a bookkeeping commit recorded them; they change if the branch is rebased before it is merged), and `-` for the voice finding and the
control. The pull request number 122 is the planned number: if the pull request gets another number, rename the ids, the batch
column and the test registry before it is merged.

Batch 118 notes. The owner listened live with `speech-cli` (Kokoro v1.0, `am_adam`) built at main `abd2b757`, as for batches 113 and
117: there is no export file, so every row is `reconstructed` with the export reference `-`, the date is `<=2026-12-08`, the day
of the batch work, and the phonemes at the time are what the front end gave before the fix for the same frame. The batch is
entered one finding at a time as its commit is made (the test registry `ArchivedBatches` carries the count that is entered; this
table says how many are planned in the pull request when the last one is in). `L118-01` is the plural unit before a noun
(class `attributive-unit-singular`). `L118-02` is the dotted numeric date read as numbers with points (class `dotted-date`): the owner
decided the rule (three numeric parts, day first by default, month first when day first is impossible, the year range of the slash
date reused), and the version-number collision of that range is a recorded limit of the class. `L118-03` is the metal noun `lead`
read as the verb or guide where the metal was meant, as a bare noun or a modifier (class `heteronym-material-context`): it is the
open residual of batch 115, fixed by a context cue prior with a closed material vocabulary (its limits, including the
opposite uses that are not fixed, are in the class record) and no training rows. The `commit` column holds the 8-character hash of the branch commit of each fix (a commit cannot contain
its own hash, so a bookkeeping commit recorded them); the hashes change if the branch is rebased before it is merged. The pull request number 118 is the planned number: if the pull request gets another number,
rename the ids, the batch column and the test registry before it is merged. The owner listened to all three fixes one at a time on a
build of `6ce5d735` on 2026-12-08 and accepted them, with the controls (stand-alone measures, a version number and an address, the
lead singer) unchanged.

Batch 117 notes. One finding, heard live by the owner with the build of PR #116 (`speech-cli`, Kokoro v1.0, `am_adam`, model
bundle b2): the end of a number word at the end of a short sentence was clipped (heard as *twe*). It is a regression of the fix of
`L103-03` and `L103-11`, not a front-end finding, so the phonemes are unchanged and the replay pins them; the fix is the
burst-triggered cap in the Kokoro engine. Like batch 113 there is no export file, so the row is `reconstructed` with the export
reference `-`, and the date is `<=2026-12-08`, the day of the batch work. The pull request number 117 is the planned number: if
the pull request gets another number, rename the batch and the id before it is merged. The `commit` column holds the hash of the
branch commit with the code, which changes if the branch is rebased before it is merged.

Batch 115 notes. The owner listened on 2026-12-07 with the CLI run from the main tree (`dotnet run` of `speak` with the Kokoro
model and `am_adam`, from a file of 32 lines and then a 4-line replay file), built at main `bba10eb8` or later. The lead item
(`L115-02`, recorded as `voice`) was first recorded as `declined` (not reproduced) after being re-tested through that path with the whole text on `bba10eb8` and on
this branch: the sentence is its own segment, the reading is the verb (confidence 0.994) with and without a number-word prefix
and in the 4-line and the 32-line files, and its audio is identical to the sentence alone. The owner then re-listened with the
current build and the phonemes (the verb reading) are right, but the voice says the metal (heard as *laid*) for the verb in the middle of
a sentence directly followed by *the* (`They lead the team.`, `She will lead the team.`), while `Lead the team.`,
`She will lead.`, `She will guide the team.` and `She will read the book.` are fine; so the finding is voice behavior
(class `heteronym-lead-verb`, second class `voice-behavior`), with no front-end workaround. A separate defect was open and
not fixed in that batch: the metal noun `lead` as a bare noun or modifier (`The lead pipe leaked.`, `Lead is toxic.`) read the
verb form at 0.65 to 0.92; it is fixed in batch 118 (`L118-03`, class `heteronym-material-context`, a context cue prior with
a closed vocabulary), and the remark that the idiom `took the lead` read the metal is not reproduced on that build. The batch
number is the number that the pull request is expected to get and is provisional; the ids never change once the pull
request is opened, so confirm the number when it is opened and, if it differs, rename the ids, the batch column and the
test registry before the merge. The `commit` column holds the hashes of the branch commits, which
change if the branch is rebased before it is merged. The owner marked 17 items wrong and 13 fine; the 13 fine items have no
record of their own except the eight words with a row here (`L115-18` to `L115-25`, controls). Five others are controls
that other rows already pin: `papyrus` (`L099-01`, `L099-03`), `besmirch` (`L100-09`) and the heteronyms `wound`, `resume`
and `read` (the regression overlay and the readings golden). Items that were not marked wrong have no row.

The first rounds of listening to the Piper voice (*Listening Fixes* 1 to 6) predate the exports and are not archived.

## Adding a Batch

1. Export the flags in the Proofreader and keep the file local. The export name carries the date and time, so earlier exports
   are never overwritten.
2. Triage every row as the listening loop describes. Fix what belongs to the front end in its component; a row that turns out
   to be the voice, or that is declined, still gets a record.
3. For each row append a line to `findings.tsv` with the next ids of the batch: the issue and the minimal context in your own
   words (never the sentence), the phonemes at the time from the export, the expected phonemes, the disposition, the
   resolution, the commit and what pins it.
4. Choose the class. Reuse a class of `classes.tsv` when the finding is another instance of it, and add the finding's counter
   examples to the class when the new fix adds one. Add a new class (with the larger issue, the rule adopted, the counter
   examples and the limits) only for a larger issue that no class covers.
5. Write the replay example: a new short sentence with the context cue of the rule. Run it through the front end (a throwaway
   probe or the Proofreader) and confirm that the span renders to the expected phonemes. If it does not, the example does not
   reproduce the context: change the sentence, never the expectation.
6. Add the batch and its count to `ArchivedBatches` in the test file, and to the table above.
7. Run the Phonemes.En tests (`pwsh ./build.ps1 -Project Phonemes.En`).

## Observations Without a Finding Record

Some items in the *Listening Fixes* sections were found while triaging a flag and are not findings of their own:

- doubled pause marks (a comma followed by a comma or a period) in the Piper phoneme string, found while triaging two Piper
  flags (*Listening Fixes 7*, item 5);
- the hyphen between two digit groups that a flagged sentence also contained, left as it was in *Listening Fixes 9*, item 4
  and changed later by the owner decision recorded as the class `digit-group-dash`;
- the siblings of flagged words that nobody flagged (the adverb of a corrected adjective, a possessive) that the class limits
  name for a later round.

## Known Gaps

The text analysis overlay (`data/text-en/regression.tsv`) and the pipeline goldens, which exist since before this archive,
still hold some verbatim listening sentences. This policy does not apply to them retroactively; replacing them is a
separate decision of the owner.
