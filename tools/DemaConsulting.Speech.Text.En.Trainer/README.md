# DemaConsulting.Speech.Text.En.Trainer

Developer tool for the Text.En training data in `data/text-en/` and for the heteronym model that is trained from it.
It is never packed or shipped. The `check-data` units use only the base class library; the `train` and `evaluate`
units reference the Text.En library (its internals are visible to this tool) so a model is trained with the
analyzer's own tokenization, part-of-speech tagging, feature extractor, scoring and model format, not a copy of them.
The `evaluate-external` units read the pinned external datasets only through a SHA-256 verified cache. The `corpus`
units fetch a pinned public-domain corpus and audit it against the evaluation sets with the analyzer's own tokenizer.

Commands:

- `check-data`: verify the data folder
- `train`: train the heteronym model, or verify a committed one with `--check`
- `train-prior`: fit the frozen shared concept prior (a deliberate step; `train` never changes it)
- `evaluate`: measure a model on the development and holdout sets, decide the quality gate and report the quality rule
  (margin, flips, run time)
- `evaluate-external`: measure the embedded model on external, evaluation-only datasets fetched at evaluation time
- `corpus`: fetch the pinned public-domain corpus and audit it against every evaluation set

## check-data

```text
dotnet run --project tools/DemaConsulting.Speech.Text.En.Trainer -- check-data [options]
```

Verifies the data folder and reports every violation as `check-data: <check>: <file>[:<line>]: <message>`:

- `manifest`: `MANIFEST.tsv` hashes, sizes and row counts, sorted and complete listing
- `format`: UTF-8 without BOM, LF, final newline, no empty lines, constant columns, NFC, no quoting
- `schema`: readings, mappings, forms, decisions, labeled rows with strict whole-word spans, provenance ids, counts
- `license`: open licenses only, per-source license policy, attribution, no evaluation-only material
- `leakage`: the splits stay disjoint (sentences, source documents, synthetic templates)
- `overlay`: the regression overlay (references, seen-in-training marks, no holdout contact) and the generalization
  set (novelty rules N1 to N3 against the training and development data, and its quotas once it has rows)
- `corpus`: the corpus files, offline: the schema of `cluster-sources.tsv` and `cluster-removals.tsv` and a pin and
  a public-domain basis for every used book (a `leakage` finding when a used corpus book is a development or
  natural-holdout document); skipped when the folder has neither file

Options:

- `--data <dir>`: the data folder (default: `data/text-en`, searched upward from the current directory)
- `--eval-sets <dir>`: local evaluation sets for the optional external leakage check (or set `TEXTEN_EVAL_SETS`).
  Each `*.txt` file is one set (one sentence per line); each `*.tsv` file is one set (a header row and a `sentence`
  or `text` column, no quoting). Evaluation data must never be committed.
- `--leakage-report <file>`: write the per-set, per-split counts (requires evaluation sets supplied via `--eval-sets` or
  `TEXTEN_EVAL_SETS`; outside the data folder)
- `--generalization <file>`: check a staged copy of the generalization set in place of the committed one; its novelty
  findings give a generic reason and never name a training row, so they can go back to the blind writer
- `--max-findings <n>`: findings printed per check (default 25)
- `--counts`: print the per-reading row counts

Exit codes: `0` no findings, `1` findings, `2` usage or I/O error.

## train

```text
dotnet run -c Release --project tools/DemaConsulting.Speech.Text.En.Trainer -- train [options]
dotnet run -c Release --project tools/DemaConsulting.Speech.Text.En.Trainer -- train --check [options]
```

Trains the heteronym model and writes the model file `heteronyms.bin` and the training record `training.json`. The model
has four layers: the tagger's part of speech, the named concept catalog (`concepts.tsv` and `lists.tsv`, embedded in the
package), the frozen shared concept prior (`concept-prior.tsv`) and, for every headword, an exact L2-regularized
multinomial logistic fit of its own training rows on the runtime's own feature extractor, around offsets that come from
the prior. A headword group is the set of lemmas that share a written form. Every key has its own weight (nothing is
hashed into a table that other words share) and the fit has no random element: the fit of a group is a pure function of
that group's rows (taken in canonical content order), the settings and the prior, so **editing the rows of one word
changes the stored weights of that word and of no other**. With `--check` it retrains with the settings in the record
and fails when the committed model, record or prior file is stale, naming what differs: the data, the tagger, the
concept catalog, the prior file, the feature stream, the recipe, the versions or the weights. The prior file carries its
own provenance (the recipe it was fitted with, the versions, the data hash of the rows it was fitted on and its
held-out-lemma cross-validation), written by `train-prior` together with the weights and never touched by `train`; the
`prior` block of the record is a **copy** of it, never recomputed, so the record says truthfully "the prior was fitted
on data X; the headwords were fitted on data Y" (`prior.dataSha256` and `inputs.dataSha256`) and rows added to
`train.tsv` change only the second. The check requires the block to equal the prior file's description field by field,
and recomputes the prior's cross-validation (a few seconds) only when the data and the versions are those the prior was
fitted from; after rows were added it says that the frozen prior is older than the data and verifies it by its hash (the
prior file itself is never refitted). It requires `training.json` to be exactly the text the trainer writes (a
byte-order mark, CRLF, an added, repeated or reordered property or any other formatting makes it stale).

Options:

- `--data <dir>`: the data folder (default: `data/text-en`, searched upward from the current directory). Without
  `--model-dir` it must be a repository's `data/text-en` folder, because the committed locations are derived from it
- `--model-dir <dir>`: the folder of `heteronyms.bin`, `training.json` and `concept-prior.tsv` (default: the committed
  locations)
- `--prior <file>`: the prior file (default: `concept-prior.tsv` next to the record). A prior other than the committed
  one is an experiment input and requires `--model-dir`
- `--check`: verify instead of write
- `--scale`, `--prune`, `--natural-weight`, `--max-iterations`, `--tolerance`, `--lambda-lexical`,
  `--lambda-structure`, `--lambda-concept`, `--lambda-bias`: experiment overrides of the pinned recipe (below); they
  require `--model-dir` and cannot be combined with `--check`, so an experiment never overwrites the committed files.
  The temperature is pinned and has no override. The prior is fitted by `train-prior`, never by `train`, so the
  overrides that also shape the prior (`--scale`, `--prune`, `--natural-weight`) must be the ones the prior was fitted
  with: run `train-prior` with the same overrides first. When the prior file says it was fitted with another prune
  threshold, natural-row weight, prior strength or concept catalog version than the recipe, or it is stored with
  another scale, `train` stops with exit `2`, names the difference and writes nothing, with or without a record and in a
  fresh `--model-dir` as well (for example `train-prior`, then `train --prune 0` is refused; `train-prior --prune 0`,
  then `train --prune 0` works)

**Committed run or experiment.** One rule, shared by every command that writes a file (`ArtifactGuard` in the design
documents, with the audit tables below): a run that writes none of the committed artifacts (the model, the record, the
prior, the pins and the evaluation records) is free; a run that writes one must be the committed run, with no input
other than the committed one (no recipe override, no other prior, model, record or pins) and every file it writes a
committed artifact. So `--model-dir` set to the committed trainer folder, which holds the committed record and prior but
not the model, is refused instead of leaving a half-replaced state, and paths are compared as full paths with links
resolved and with the letter case of the file system that holds them (asked of the file system, never assumed from the
operating system; when it cannot be asked, spellings that may be one file count as one), so no spelling of a committed
path escapes the rule.

**Where a command may write.** One more rule, for every destination of every command (a model, record or prior file, an
evaluation or external record folder, the leakage report): a destination is allowed only when it is exactly the
committed destination of its own kind (the same file or folder, not a folder inside it, not a parent of it, not the
committed destination of another kind) or lies entirely outside the repository working tree (the folder with the `.git`
entry, a folder or a worktree's file; links are resolved, a folder that does not exist yet is judged by its nearest
existing ancestor, a scratch folder that is a link into the repository is inside it). So `--model-dir data/text-en`,
`--record-dir docs/evaluation/text-en/external` for `evaluate`,
`--record-dir src/DemaConsulting.Speech.Text.En/Resources/x` or a `--leakage-report` in the repository are refused with
exit `2` before anything is written or deleted, whatever the other inputs. A cache folder is the git-ignored
`data/text-en/external` (or a folder in it) or outside the repository.

Exit codes: `0` trained or current, `1` stale, `2` usage, I/O or data error (including a group that does not converge,
a missing or unusable prior file when training, a recipe the prior was not fitted with, a refused experiment and a label
that is not a candidate).

### The recipe

The recipe is pinned in `training.json` (`training` block, schema 5) and in `FitSettings.Default`; `train --check`
reports a difference. It was chosen on the development set by a pre-registered one-pass study (`RUN-LOG.md`, entries
"Heteronym model v2"): fixed-point scale 64; calibration temperature 19.6 (392 over 20), pinned because the classifier's
cue priors are scaled with it; pruning of stored weights of magnitude at most 30; natural rows counted twice; the
regularization strengths lexical 0.5, structure and part-of-speech 1, concept 0.3, per-word bias 0.1 and prior 10; at
most 2,000 solver iterations per group and a gradient tolerance of 1e-4; the 80-concept catalog (version 1) with the
prior on. A group whose solver does not converge is a hard error that names the groups. Nothing is selected from the
data while training: the solver runs to its tolerance, and the temperature is fixed.

### What is read and what is committed

- **Isolation.** Training and every choice made while training read only `train.tsv`, `dev.tsv`, `readings.tsv` and
  `forms.tsv` (and the concept tables and the prior file). The code that loads the training data opens exactly those
  four data files and never lists the folder, so the holdout sets cannot influence a model. The recipe was chosen on the
  development set (see `RUN-LOG.md`).
- **Inputs hash.** `training.json` records `dataSha256`, the hash of the four input files, and `featuresSha256`, the
  hash of the ordered feature stream of the training and development rows, so a drift of the tagger or the
  extractor is visible even when the data files are unchanged. The tagger package version is recorded too. Both are
  hashes of what was read, in file order: the model header and the record name the exact bytes of the input, so the same
  rows in another order are another input hash. The fitted weights do not follow the order (next item).
- **Determinism contract.** Every group is fitted by one thread on its own rows (the groups share nothing, so they are
  fitted in parallel and the result does not depend on the schedule); rows in canonical content order (id, reading,
  sentence, span, source), never file position, so the **fitted weights are row-order independent and byte-identical**
  for a reordered `train.tsv`, while the whole model image of such a file differs from the original's in the 32 header
  bytes of the data hash and nowhere else (retraining from the same bytes gives byte-identical artifacts); a fixed
  iteration order and a hand-written, platform-independent
  exponential and logarithm (`DeterministicMath`) in the solver, so the double-precision arithmetic gives the same
  numbers on every platform; weights rounded to integers at the recipe's scale; ordinal sorting everywhere;
  invariant-culture formatting (the evaluator also builds its analyzer with the invariant culture, so the reading of an
  ambiguous numeric date can never depend on the machine). The image is compared uncompressed, because the bytes of a
  Deflate stream depend on the runtime. The same inputs give the same model on every operating system.

## train-prior

```text
dotnet run -c Release --project tools/DemaConsulting.Speech.Text.En.Trainer -- train-prior [options]
```

Fits the **frozen shared concept prior**: one weight per (reading role, concept) that carries what the concepts say
about the readings of every word, so that a word with few rows still gets sensible concept weights, and writes
`concept-prior.tsv` (the file records the scale, the temperature, the concept catalog hash, the **provenance of the
fit** and the weights; file format version 2, which a version 1 file without provenance is refused for). The provenance
is the concept catalog, tagger, feature-set and trainer versions, the prior strength, prune threshold and natural-row
weight the fit used, the data hash of the rows it was fitted on and the held-out-lemma cross-validation of those rows.
It reads `train.tsv` only (never the development or a holdout set), prints the held-out-lemma cross-validation (every
fold holds out whole lemmas, so it measures what the prior gives a word it has not seen) and its difference to the value
recorded in `training.json`. When the model folder holds a valid record, the record's `prior` block (a copy of what the
file says about itself) is updated; `train` then uses the file as a fixed input, checks its SHA-256 and copies its
provenance into the record without recomputing it, and `train --check` requires the block to equal the file's
description. Rows added later change the data hash of the headwords and not the prior's, so `train-prior` is needed only
to change the file.

Options: `--data <dir>`, `--model-dir <dir>` (write the file and update the record there instead of in the committed
trainer folder), `--prior <file>` (the file to write, an output: without `--model-dir` it must be the committed prior,
with `--model-dir` a file of its own, never a committed file, the model or the record of the run, or a file of the
trainer, model, data or evaluation folders), `--empty` (write the explicit empty prior, with no weight, instead of
fitting one, stored with the recipe's scale and temperature like a fitted prior; the shared layer is then switched off
and the cross-validation printed is that of the tie rule, the earlier candidate; a deliberate choice, not an experiment
override, so it may be committed), and the experiment overrides `--lambda-prior`, `--scale`, `--prune`,
`--natural-weight`, `--max-iterations` and `--tolerance` (they require `--model-dir`, and the committed trainer folder
as `--model-dir` does not make them committed). Exit codes: `0` written, `2` usage, I/O or data error (including a
refused experiment).

## evaluate

```text
dotnet run -c Release --project tools/DemaConsulting.Speech.Text.En.Trainer -- evaluate [options]
```

Measures a model on labeled sets end to end through the real analyzer (a row for which the analyzer emits no reading
counts as wrong), with the own-part-of-speech, majority-reading and first-candidate baselines, a paired
document-clustered bootstrap interval of the improvement over the own-part-of-speech baseline, strata by source and
by reading, accuracy by confidence, and a parity check of the trainer's own predictions against the analyzer's.

Options:

- `--data <dir>`, `--model-dir <dir>`: as for `train`
- `--model <file>`: evaluate this model file instead of the one in the model folder
- `--record <file>`: the training record of the model under test, from which its fit recipe and evaluation settings are
  taken. By default it is the `training.json` in the model folder (`--model-dir`), for `--model <file>` the one next to
  that file, and the committed record only for the committed model itself (so a model file elsewhere never gets the
  committed recipe). Everything that refits the model (`--margin`, `--refits`, `--write`, `--check`) needs it and stops
  with an error that names `--record` and `--model-dir` when there is none; the record must describe the model under
  test (its image hash) and name the prior in use, otherwise the run stops
- `--prior <file>`: the frozen concept prior the margin study refits on. By default it is the prior the model under test
  was built with: the `concept-prior.tsv` in the model folder (`--model-dir`), for `--model <file>` the one next to that
  file, and the committed prior only for the committed model itself. A `--model` file elsewhere with no prior beside it
  has no prior that can be told, so the margin study (and so `--write` and `--check`) stops with an error that asks for
  `--prior`; the committed prior is never guessed for an experimental model. The prior file used is printed
- `--set <name>`: `train`, `dev`, `holdout-natural`, `holdout-independent` or `all` (the last three; repeatable;
  default `dev`; `train` exists for the parity check of the training rows); `regression` and `generalization` evaluate
  the evaluation overlays (not part of `all`) with and without the curated cue priors
- `--gate`: decide the statistical quality gate on its four scored sets (`regression`, `generalization`,
  `holdout-natural`, `holdout-independent`): each must reach its recorded fixed floor; prints each set's accuracy with
  its 95% clustered interval and floor, and the flips of the model under test against the committed record
  (`evaluate: FLIP <set> <id> <gold> <previous>-><current> <change>`); exit `0` for a pass, `1` for a failure and `2`
  when a gate set has no file. Together with `--check` (or `--write`) the exit code is `0` only when the gate passes and
  the record is current. `evaluate --gate --model <candidate>` shows a later change's flips before anything is written
- `--margin`: refit the whole model on within-headword bootstrap resamples of the training rows (the frozen prior kept)
  and print, per gate set, the mean, the sample standard deviation and the mean minus two deviations of the refits in
  basis points next to the floor. Information, not a gate
- `--refits <n>`: the number of margin refits, 10 to 20 (default the record's, 10); implies `--margin`. With `--write`
  or `--check` it must equal the record's value
- `--flips-against <file>`: compare the model-only decisions of the model under test with those of a previous model
  file (for example the `heteronyms.bin` of the last commit) on every training, development and gate row, and list the
  changes per headword (fixed, broken, changed) for each set. A change that is meant to touch one word must list only
  that word
- `--bench`: measure the run time per target of the feature extraction with the concept layer, of the model scoring and
  of the full classification, and per sentence of the analyzer, for before-and-after comparisons (each measurement warms
  up for at least half a second so that the runtime's optimizing compiler has run; informational; never written to the
  record)
- `--write`, `--check`, `--record-dir <dir>`: write or verify the deterministic evaluation record (default folder
  `docs/evaluation/text-en`); the record includes the overlays whose files exist, after the data sets, and the margin
  (`margin.tsv`). `--write` puts the record into the committed folder only for the committed model, record and prior;
  any other model, record or prior is an experiment and needs a scratch `--record-dir` outside the repository (exit `2`
  otherwise), and a `--record-dir` that is not exactly `docs/evaluation/text-en` and not outside the repository (the
  external record's folder, a subfolder, a data folder, any other folder of the repository) is refused for every
  run. The record folder holds exactly the ten record files, its `README.md` and the `external` folder:
  `--check` names every other file or folder as stale (so a `seeds.tsv` left by the earlier layout no longer passes as a
  current record), and `--write` deletes the files of the earlier layout (`seeds.tsv`) and no other file

Exit codes: `0` done or gate passed, `1` gate failed or record stale, `2` usage, I/O or data error.

### The quality rule

The learned classifier is judged on four scored sets, not per golden sentence. A set passes when
`correct × 10,000 ≥ floor × rows`; the gate passes when every set passes. The floors are in `EvaluationSettings.Default`
(`TrainingRecord.cs`) and mirrored in `training.json`; `train --check` reports a difference. The rule has these parts:

1. **Fixed floors, never lowered.** Each floor is a promised minimum, not a statistic of current performance. The four
   floors were derived once, from the five-seed study of an earlier recipe (the mean minus two sample standard
   deviations, `RUN-LOG.md`, entry "Cleanup after PR B: the seed study and the gate thresholds"); the present fit is
   deterministic, so they are plain numbers. A change of the data, of the catalog, of the prior, of a cue prior or of
   the recipe never lowers one, and a model below a floor is not shippable.
2. **Bootstrap margin.** `evaluate --margin` (10 to 20 refits, recorded in `training.json` as `margin.refits`, with the
   resampling seed `margin.seed`) refits the whole model on resamples of the training rows, drawn with replacement
   inside every headword group by a deterministic stream keyed by (seed, refit, group), and scores each refit end to end
   on the gate sets. It reports the mean, the sample standard deviation and the **mean minus two deviations** (rounded
   down) of the counts, per set, next to the floor, and the record writes them to `margin.tsv`. A mean minus two
   deviations at or above the floor says the promise held with room under other draws of the same data; one below it
   says a model fitted on other draws could have missed it. A refit sees about 63 percent of the distinct rows, so the
   margin is pessimistic about the shipped model. It is information that the reviewer reads; no exit code depends on
   it.
3. **Per-change flip report.** `evaluate --flips-against <previous heteronyms.bin>` lists, per set, every row whose
   model-only decision changed, grouped by headword and marked fixed, broken or changed. The report must list only the
   words that the change was meant to touch; every `broken` row of a `listening` or golden origin is justified in the
   pull request.
4. **Isolation test.** An edit of the rows of one word must change the stored weights of that word and of no other; the
   trainer's unit tests prove it for the fit and for the margin resampling, and the flip report proves it for a real
   change.
5. **Held-out-lemma cross-validation.** The concept prior is judged by five-fold cross-validation over whole lemmas
   (`train-prior` prints it; `training.json` records it: 14,816 of 15,971 rows, 92.77 percent), because it is the layer
   that decides a word the model has no rows for.

| Gate set | Rows | Floor | Shipped model |
| --- | ---: | ---: | ---: |
| `generalization` | 242 | 69.02% | 77.27% |
| `holdout-independent` | 1,972 | 94.83% | 97.21% |
| `holdout-natural` | 1,167 | 95.20% | 97.60% |
| `regression` | 641 | 96.01% | 98.44% |

The record's `gate-rows.tsv` and `flips.tsv` hold every gate row's labeled, previous and current reading and the rows
that changed (ids only); `margin.tsv` holds the margin of the four sets. Timings (`--bench`) are never recorded.

Every harvested row needs an entry in `harvest-provenance.tsv`, because the bootstrap resamples the rows of one source
document together. Run `check-data` first: `evaluate` does not validate the data folder, but it stops with exit code `2`
instead of guessing when a harvested row has no source document.

Reading a holdout set is the one irreversible act of model development: a set that has guided a choice no longer
measures anything. The tool says so when it reads one. The holdouts are now repeated-use gate sets (non-regression), so
only fresh sets give unbiased estimates for a later comparison.

**Overlays.** An overlay (`regression.tsv` or `generalization.tsv`) is reported like a set and then by slice (all
rows; seen and unseen rows and each origin of the regression overlay; each kind, cue-solvable class and family of the
generalization set) with the accuracy with the cue priors and of the model alone, each with a clustered 95% interval
(a generalization row resamples with its family), the paired cue effect and the rows on which a cue acts. The
model-only reading is computed by the evaluation with the classifier's own scoring and no prior; the classifier and the
model are not changed. A generalization row marked `cue_unsolvable=yes` on which a cue test (adjective, auxiliary,
postnominal, unit-modifier, past-time, fronted base-form, past-narrative or context) fires, or whose reading the priors
change, is a data error (exit `2`) that names the row and the cue.

## evaluate-external

```text
dotnet run -c Release --project tools/DemaConsulting.Speech.Text.En.Trainer -- evaluate-external [options]
```

Measures the embedded model on two external, evaluation-only datasets: Google's WikipediaHomographData (WHD; the `eval`
split is the headline set `whd-eval`, the `train` split is `whd-train`) and the English read set of heteronym-bench
(`bench`). The datasets are fetched on demand from commit-pinned archives into the git-ignored cache
`data/text-en/external/`, each file verified against its SHA-256 pin; nothing of them is committed, embedded or used for
training or for any choice, and no setting may ever be chosen from these numbers. Rows are converted at evaluation time
(WHD byte offsets become character offsets, bench offset defects are repaired), mapped to our reading ids by the id-only
files `data/text-en/whd-mapping.tsv` and `data/text-en/bench-mapping.tsv`, and evaluated with the same end-to-end
evaluator as `evaluate`. Rows that cannot be used are skipped and reported by reason (`bad-offsets`, `duplicate-of-whd`,
`reading-not-candidate`, `unknown-form`, `unmapped-label`); the 267 bench items copied from WHD are skipped as
`duplicate-of-whd`. The report has, per set, accuracy with a clustered bootstrap interval, the always-default, majority
and own-part-of-speech baselines, the improvement with its interval, and accuracy by reading and by confidence. The
model is one deterministic fit, so the record holds one result per set. The console output and the record hold only
counts, our own ids, set names and pins, never a sentence, target word or external label.

Options:

- `--fetch`: download the pinned archives that are missing or fail verification (HTTPS; published into the cache only
  when every pinned file matches), then evaluate. Without it the network is never used and a missing or modified cache
  stops the command with exit code `2`
- `--set <name>`: `whd-eval`, `whd-train`, `bench` or `all` (repeatable; default `all`)
- `--cache <dir>`: the cache folder (default `<data>/external`); it must be that folder or outside the repository
- `--pins <file>`: the pins (default `external-sources.json` in this folder, with the sibling `external-files.tsv`)
- `--data <dir>`, `--model-dir <dir>`, `--model <file>`: as for `evaluate`
- `--write`, `--check`, `--record-dir <dir>`: write or verify the deterministic external evaluation record (default
  folder `docs/evaluation/text-en/external`). `--write` puts the record into the committed folder only for the committed
  model and pins; another model, training record or pins is an experiment and needs a scratch `--record-dir` outside the
  repository (exit `2` otherwise), and a `--record-dir` that is not exactly `docs/evaluation/text-en/external` and not
  outside the repository (the evaluation record's folder, a subfolder, any other folder of the repository) is refused
  for every run. A `--model <file>` elsewhere takes its evaluation settings from the record beside it, or the code's,
  never from the committed record. The external record folder holds exactly its six files and a `README.md` (no cache
  pointer, no folder): `--check` names every other entry as stale, and `--write` deletes the files of the earlier layout
  (`seeds.tsv`)

Exit codes: `0` done or record current, `1` record stale, `2` usage, I/O, pin, hash or data error (no figures are
printed).

To reproduce the committed record: `evaluate-external --fetch --write` (network once, about a minute), then
`evaluate-external --check`. The command is never run by `build.ps1`, `lint.ps1` or a workflow: it needs the network and
third-party data, so it is a manual, local procedure; there is deliberately no `workflow_dispatch` workflow for it.

### How the pins were made

`external-sources.json` names each source (repository, commit, archive URL, license statement, file count, byte total
and the SHA-256 of the listing of its files). `external-files.tsv` lists every pinned file as `source`, `path`,
`sha256`, `bytes`, sorted by source and path in ordinal order. They were generated once with a throwaway script that
downloaded the archive of each commit (`https://codeload.github.com/<repository>/tar.gz/<commit>`), took the pinned
files (WHD: `LICENSE`, `data/eval/*.tsv`, `data/train/*.tsv`; heteronym-bench: `LICENSE`, `LICENSE-DATA` and the English
read set file of the benchmark) and hashed them. The listing hash is the SHA-256 of the lines `path TAB sha256 LF` in
ordinal path order. Changing a pin is a reviewed change: a different commit means a different evaluation.

### License note

WHD is Apache-2.0 code with Wikipedia text (CC BY-SA 3.0); the heteronym-bench data is CC BY-SA 4.0. Neither is
committed, embedded or used to train. The record and the two mapping files contain no text of either dataset, only
numbers, the pins and our own ids.

## corpus

```text
dotnet run -c Release --project tools/DemaConsulting.Speech.Text.En.Trainer -- corpus <mode> [options]
```

Fetches the US public-domain books listed in `data/text-en/cluster-sources.tsv` and audits them against every
evaluation set. It changes no model, and no model uses the corpus. Give exactly one mode:

- `--fetch [--write-pins]`: fetch the plain text and metadata of every `used` book that is missing from the cache or
  fails its pin, only over HTTPS from an official mirror (`gutenberg.pglaf.org`; `aleph.gutenberg.org` with
  `--mirror`), never from the main web site and never through a redirect (a redirect fails that book), one request at a
  time with `--delay-ms` (default 2,000, at least 1,000) between requests, at most three retries after 5, 15 and 45
  seconds, and a stop on HTTP 403 or 429. The body (the text between the start and end markers, without credits, license
  text or any paragraph naming the archive) is pinned by size and SHA-256; `--write-pins` fills the pins of rows that
  have none and never changes a pin. Exit `1` when a book failed
- `--audit [--write]`: compare every corpus sentence with every sentence of `dev.tsv`, `holdout-natural.tsv`,
  `holdout-independent.tsv`, `regression.tsv` and `generalization.tsv` (rules `exact`, `near`, `contains`) and print the
  removals per file and rule; `--write` writes `cluster-removals.tsv` (ids and hashes only), otherwise exit `1` when it
  is missing or differs

Options: `--threads <n>` (default the processor count; the output does not depend on it); `--delay-ms <n>`;
`--mirror <host>`; `--cache <dir>` (default `data/text-en/external/cluster-corpus`, git-ignored; it must be inside
`data/text-en/external` or outside the repository); `--data <dir>`.

Exit codes: `0` done or current, `1` stale removals or a book failed, `2` usage, I/O or data error.

**Determinism.** Books are tokenized and audited in parallel into separate slots and merged in ordinal source-id order,
and every attribution and sort uses integer and ordinal comparisons only, so the removals are byte-identical for any
`--threads` and on every operating system. Each stage prints its time.

**Drift and re-pinning.** The pins of `cluster-sources.tsv` are the identity of the corpus; there is no snapshot
archive (owner decision). `--fetch` into an empty
cache reproduces it bit for bit; a book whose mirror text no longer matches its pin fails (`failed: the mirror's text
differs from the pin`, exit `1`) and its pin is never overwritten. To keep such a book after review, write `-` in its
`body_sha256` and `body_bytes` and run `corpus --fetch --write-pins` (both edits are committed together, because
`check-data` rejects a used book without a pin); to drop it, set its status to `rejected-content` with no pin. Then run
`corpus --audit`, review the removals, run `corpus --audit --write`, regenerate `MANIFEST.tsv`, run `check-data` and
record the re-pin in `RUN-LOG.md`.

**Adding or removing a book.** Edit its row in `cluster-sources.tsv` (a domain book is used only with its publication
year and the evidence for it read from the book itself), run `corpus --fetch --write-pins`, then
`corpus --audit --write`, and record the run in `RUN-LOG.md`.

The command is never run by `build.ps1`, `lint.ps1` or a workflow; only its tests run in CI, offline, on generated
books. CI instead runs the cheap offline gate of `check-data` (check `corpus`): the source list and the removals must
be well formed, and every used book needs a pin. Whether the removals are still current needs the corpus cache, so
`check-data` cannot tell; `corpus --audit` compares them byte for byte and is re-run before the corpus is next used.

## Which commands may touch committed files

The committed artifacts are the model (`heteronyms.bin`), `training.json`, `concept-prior.tsv`, the external pins and
the evaluation records. One rule decides for every command (`ArtifactGuard`): a run that writes none of them is free; a
run that writes one must be the **committed run**, with no input other than the committed one (a recipe override, a
prior, model, record or pins other than the committed ones make it an **experiment**) and every file it writes a
committed artifact. A refused run exits `2` before anything is read or written. Paths are compared as full paths with
links resolved. This table lists every command and option combination that writes or checks a committed artifact or
record:

<!-- markdownlint-disable table-too-wide -->

| Command and options | Class | May write | Validates | Misuse, exit code |
| --- | --- | --- | --- | --- |
| `train` | committed | model, record | prior file (strict, provenance), its settings against the recipe, data, size budget | missing or invalid prior, other recipe than the prior's, data error: 2 |
| `train --model-dir D` | scratch | `D/heteronyms.bin`, `D/training.json` | as above; both files are entirely outside the repository | D inside the repository, the committed trainer or model folder included: 2 |
| `train` with a recipe override | experiment | `--model-dir` only | override text and range; the prior's settings | no `--model-dir`, or with `--check`: 2 |
| `train --prior P` | committed if `P` is the committed prior (any spelling), else experiment | model, record | as above | other `P` without `--model-dir`: 2 |
| `train --check` | none | nothing | model, record and prior against a retraining; the record block against the prior file; the prior's evidence when the data is the one it was fitted on | stale: 1; overrides: 2 |
| `train --data X` | committed if `X` is a `data/text-en` folder | as `train` | the committed locations can be derived | `X` is another folder without `--model-dir`: 2 |
| `train-prior` | committed | prior, record's `prior` block | data, recipe, solver convergence | data error: 2 |
| `train-prior --empty` | committed (a deliberate switch-off, not a recipe override) | prior, record's `prior` block | as above | as above |
| `train-prior` with an override | experiment | `--model-dir` only | override text and range | no `--model-dir`, or the committed trainer folder as `--model-dir`: 2 |
| `train-prior --prior P` | committed if `P` is the committed prior (any spelling); else refused | `P`, record's `prior` block when a valid record is there | `P` is an output: with `--model-dir` a file of its own (not the committed prior, outside the repository, not the run's model or record) | other `P` without `--model-dir`; the committed prior or any file inside the repository with `--model-dir`: 2 |
| `train-prior --model-dir D` | scratch; committed if `D` is the committed trainer folder | `D/concept-prior.tsv`, `D/training.json` block | as above; the files are the committed ones or entirely outside the repository | `D` inside the repository and not the committed trainer folder: 2 |
| `evaluate`, `--set`, `--gate`, `--bench` | none | nothing | model file, record settings, data files | missing model, harvested row without a source: 2; failed gate: 1 |
| `evaluate --margin`, `--refits` | none | nothing | record of the model under test, its image hash, the prior it names, the prior's settings | no record, another model's record, another prior: 2 |
| `evaluate --flips-against F` | none | nothing | `F` is read as a model (any model; the report says what changed) | `F` missing or not a model: 2 |
| `evaluate --write` | committed if model, record and prior are the committed ones | evaluation record folder | as `--margin` | any other input without a scratch `--record-dir`; a `--record-dir` that is not exactly `docs/evaluation/text-en` and not outside the repository: 2 |
| `evaluate --check` | none | nothing | as `--margin`; refits equal the record's; the record folder holds only the record, its README and `external` | stale or an unexpected file: 1; as `--margin`: 2 |
| `evaluate --model F`, `--record R`, `--prior P`, `--model-dir D` | experiment inputs | nothing by themselves | the record is `R`, else beside `F` or in `D`, else the committed one only for the committed model | recipe needed and not found: 2 |
| `evaluate-external` | none | nothing | model file, pins and cache (outside the repository or in the ignored folder) | missing model or pins, hash mismatch, cache in the repository: 2 |
| `evaluate-external --write` | committed if model, record and pins are the committed ones | external evaluation record folder | as above | any other input without a scratch `--record-dir`; a `--record-dir` that is not exactly `docs/evaluation/text-en/external` and not outside the repository: 2 |
| `evaluate-external --check` | none | nothing | as above; the record folder holds only the record and its README | stale or an unexpected file: 1 |
| `evaluate-external --model F` | experiment input | nothing by itself | evaluation settings come from the record beside `F`, else the code's | none |
| `check-data` | none | nothing | the data files, manifest, licenses, leakage | findings: 1; usage: 2 |
| `check-data --leakage-report F` | scratch | `F` | `F` is outside the data folder and entirely outside the repository (the report has no committed destination) | `F` inside the data folder or anywhere in the repository: 2 |
| `corpus --fetch`, `--audit` | none | the cache (the ignored folder or entirely outside the repository); with `--write-pins` or `--write`, the pins and removals of the data folder (fixed names) | the pins and the cache location | stale: 1; usage: 2 |

<!-- markdownlint-enable table-too-wide -->

Every place where a trainer command writes or deletes a file or a folder, and the rule that decides it (the same table
is in the design of `ArtifactGuard`; the test `WriteDestination_WriteCallsInTheTrainerSources_AreTheAuditedOnes` fails
when a write call is added to the sources without an audit):

<!-- markdownlint-disable table-too-wide -->

| Command | Destination (option) | Kind | Allowed when |
| --- | --- | --- | --- |
| `train` | model file, record file (`--model-dir D`, or the committed ones) | `Model`, `Record` | the committed model and record (no `--model-dir`), or both entirely outside the repository |
| `train-prior` | prior file (`--prior P`, `--model-dir D`, or the committed one); the record of the model folder when a valid one is there | `Prior`, `Record` | the committed one, or entirely outside the repository (and the prior not the run's model or record) |
| `evaluate --write` | the record folder (`--record-dir D`) and its obsolete `seeds.tsv` | `EvaluationRecord` | exactly `docs/evaluation/text-en`, or entirely outside the repository |
| `evaluate-external --write` | the record folder (`--record-dir D`) and its obsolete files | `ExternalEvaluationRecord` | exactly `docs/evaluation/text-en/external`, or entirely outside the repository |
| `check-data` | the leakage report (`--leakage-report F`) | `LeakageReport` | entirely outside the repository (and outside the data folder) |
| `evaluate-external`, `corpus --fetch` | the download cache (`--cache D`) | cache folder | the git-ignored `data/text-en/external` (or inside it), or entirely outside the repository |
| `corpus --fetch --write-pins`, `corpus --audit --write` | `cluster-sources.tsv`, `cluster-removals.tsv` of the data folder | fixed names | always the data folder's file (the command's purpose; no destination option) |
| every path comparison | a unique `CaseProbe-*` file, created and deleted at once in the nearest existing folder | transient | never an artifact; skipped when the folder is not writable |
| `evaluate --margin`, `--bench`, `--flips-against` | none (printed only) | none | there is no output file |

<!-- markdownlint-enable table-too-wide -->

## How committed text artifacts are read

The identity of a committed artifact is its file bytes, so every strict reader of a text artifact the trainer reads
accepts exactly one text for the values it holds, and hashes the bytes as loaded. A reader that took `064`, `+64`,
`6.4e1` or `64.0` for `64`, or ignored white space, a byte order mark, a carriage return or a missing final line feed,
would let an edited file pass as the file it was edited from. Two mechanisms, applied to every reader below: **round
trip** (the reader renders what it read with the writer of the same artifact and requires the rendering to equal the
bytes), and for artifacts that have no writer in the tool, the **canonical number reader**
(`TsvTable.TryParseCanonicalInt32` and `TryParseCanonicalInt64`: digits only, no leading zero, plus sign, white space,
fraction or exponent) together with the strict file-format rules of `TsvTable` (valid UTF-8, no byte order mark, no
carriage return, a final line feed, no empty line).

<!-- markdownlint-disable table-too-wide -->

| Artifact | Reader | Rule |
| --- | --- | --- |
| `concept-prior.tsv` | `ConceptPrior.Parse`/`Load` | round trip against `Serialize`; the scale through the canonical number reader; `Sha256` is the hash of the loaded bytes |
| `training.json` (and the `prior` block, the provenance) | `TrainingRecord.Parse`/`Load` | round trip against `ToJson` (whole numbers, reals, layout, line ends, byte order mark) |
| `gate.tsv`, `gate-rows.tsv` of the evaluation record | `EvaluationRecord.ReadCommitted` | strict text; the rows file round-trips against `RenderGateRows`; another text is an error, not an ignored line |
| the other files of the evaluation records | `Compare` | byte comparison with the rendering |
| `MANIFEST.tsv` | `DataManifest.Load` | `TsvTable` format rules; byte and row counts through the canonical number reader |
| the data files (`train.tsv`, `dev.tsv`, the holdouts, the overlays) | `TsvTable`, `TextEnDataSet`, `TrainingCorpus.ReadRows` | `TsvTable` format rules; offsets through the canonical number reader; the data hash is over the raw bytes |
| `cluster-sources.tsv` | `CorpusSourceList.Load` | `TsvTable` format rules; year and pin size through the canonical number reader; the list hash is over the loaded bytes |
| `cluster-removals.tsv` | `CorpusLeakageAudit.Parse` | round trip against `Write` |
| `external-files.tsv` | `ExternalSourcePins.Load` | round trip against the rendering of the rows read; sizes through the canonical number reader |
| `external-sources.json` | `ExternalSourcePins.Load` | JSON numbers are canonical by grammar and read as exact integers; the file has no writer in the tool, and its consistency with `external-files.tsv` (counts, sizes, listing hash) is checked |
| `whd-mapping.tsv`, `bench-mapping.tsv` | `ReadingIdMap.Load` | round trip against the rendering of the rows read |
| `concepts.tsv`, `lists.tsv` (product) | `ConceptCatalog` | already byte-canonical by its own strict rule (LF, no byte order mark, no control characters); the catalog hash is over the text as loaded; not changed here |
| `heteronyms.bin` | `HeteronymModelWriter.ToUncompressedImage` | binary; compared byte for byte with the retrained image |

<!-- markdownlint-enable table-too-wide -->

## Maintainer workflows

### Adding rows for a heteronym word (the normal change)

`train.tsv` is a normal editable file: rows may be added, changed or removed at any position, because the fit sorts the
rows by content and fits every headword from its own rows only. To add rows for a word:

1. Keep the model that is committed: `Copy-Item src/DemaConsulting.Speech.Text.En/Resources/heteronyms.bin
   $env:TEMP/heteronyms.previous.bin`.
2. Add the rows for that word to `data/text-en/train.tsv` (unique ids; a `synthetic-v<n>` source needs its rows in
   `synthetic-provenance.tsv`; see the data README), regenerate `MANIFEST.tsv` and run `check-data`.
3. Run `train`. The prior file, the catalog and every other word's rows are unchanged, so only that word's group is
   refitted to a different result. The prior stays frozen: `train` copies the prior's own provenance into the record, so
   `training.json` then says that the prior was fitted on its old data (`prior.dataSha256`) and the headwords on the new
   (`inputs.dataSha256`), and `train --check` passes (with a note that the frozen prior's evidence is not recomputed on
   the new data). Do not run `train-prior` for a data change.
4. Run `evaluate --flips-against $env:TEMP/heteronyms.previous.bin`. **Only that word may be listed.** A flip of another
   word means the shared layer or other data changed: stop and find out why. Review every `broken` row of the word.
5. Run `evaluate --gate`; the floors must hold. Run `train --check`, `evaluate --write` (the record regenerates; its
   previous readings rotate) and `evaluate --check --gate`, then the tests.
6. Commit the rows, the provenance, the manifest, the model, `training.json`, the record and a `RUN-LOG.md` entry
   together. When the rows were written knowing failing sentences, say so in the data README and the RUN-LOG: such rows
   are not independent evidence.

The compressed model is 349,283 bytes and the size budget is 1,000,000 bytes (`TrainCommand.ModelSizeBudgetBytes`,
which `train` enforces; it was 350,000 during the first study), so there is room for a long time of added rows at about
15 to 30 bytes a row. A new lemma also needs its readings and
forms in the inventory (`readings.tsv`, `forms.tsv` and the embedded copy), and a reading that is added or removed
raises the inventory version.

### Changing the shared layer (a deliberate step)

The shared layer is what every word depends on: the concept catalog (`concepts.tsv`, `lists.tsv`), the concept prior
(`concept-prior.tsv`), the tagger and the feature templates. Changing one of them moves many words at once, so it is
never a side effect of a data change:

- **Catalog.** Edit `concepts.tsv` or `lists.tsv`; the catalog's SHA-256 changes, so the committed model is
  `Incompatible` with the new catalog until it is retrained; raise `ConceptCatalog.Version` when the meaning of the set
  changes; update the golden concept examples and activations of the Text.En tests. Then `train-prior`, `train`.
- **Prior.** `train-prior` rewrites `concept-prior.tsv` (with the provenance of this fit: the recipe, the data hash of
  the rows it fitted and their cross-validation) and the `prior` block of `training.json`; then `train`, which
  never fits or rewrites the prior, refuses a recipe the prior was not fitted with, and fails with a message that names
  `train-prior` when the file does not match the
  catalog. `train-prior --empty` writes the explicit empty prior (no weight; the shared layer switched off), still
  stored with the recipe's scale and temperature: `train` refuses a prior file, empty or not, whose scale or temperature
  is unusable or differs from the settings it trains with, and tells you to run `train-prior` again. The prior is on: a
  development-only re-decision found that switching it off costs 8 of 3,140 development rows (3,010 against 3,018) and,
  when tried, lowered three of the four gate sets (the fourth stayed equal) and broke pinned readings (`RUN-LOG.md`,
  "size budget and the prior re-decision" and "read 7"). The pre-registered rule would have switched it off (it earned 8
  rows, under the 10 of rule S8); the owner decided on 2026-12-10 to keep it on, as a deliberate override of that rule,
  because the held-out-lemma cross-validation is worth 92.77 percent against 60.25 percent without it and the shared
  layer is the purpose of the design (`RUN-LOG.md`, "Owner decisions of 2026-12-10").
- **Tagger or feature templates.** A new tagger package version changes `featuresSha256`; a change to a template, a
  number or a hash raises `FeatureSetVersion`; both need a retrain.
- **Evidence.** Pre-register the study and choose on `dev.tsv` only (see the protocol of `RUN-LOG.md`), then report the
  **full flip report** (`evaluate --flips-against <previous model>`, all words), the **churn** (rows fixed, broken and
  changed per set and per word), the held-out-lemma cross-validation of the new prior against the recorded 92.77
  percent, the gate with the margin, and the size. Every floor still holds, and none is lowered.

### The quality rule in practice

Never lower a floor. Look at the margin (`evaluate --margin`, 10 to 20 refits) of every deliberate change and report
whether the mean minus two deviations still clears each floor; a thin margin (the `regression` and `holdout-natural`
sets are about 20 and 30 basis points) is a reason to look closer, not a gate. Run the flip report for every change, the
isolation check (only the intended word changes) and, for the shared layer, the held-out-lemma cross-validation.

### Versions and where they are recorded

| Version | Value | Defined in |
| --- | ---: | --- |
| Feature set | 2 | `HeteronymFeatureExtractor.FeatureSetVersion` |
| Model format | 2 | `ModelBinaryFormat.FormatVersion` |
| Trainer | 3 | `ModelSelection.TrainerVersion` |
| Training record schema | 5 | `TrainingRecord.SchemaVersion` |
| Concept prior file format | 2 | `ConceptPrior.FileVersion` |
| Concept catalog | 1 | `ConceptCatalog.Version` |
| Concept catalog fingerprint | SHA-256 of both tables | `ConceptCatalog.Sha256` |
| Reading inventory | 3 (unchanged) | `ReadingInventory.CurrentVersion` |
| Tagger package | 0.1.0 (unchanged) | the pinned `PartOfSpeech` package |
| Concept prior | SHA-256 of the file | `concept-prior.tsv`, written by `train-prior` |

The model header records the feature set, the format, the trainer, the concept catalog version and fingerprint and the
inventory version; `training.json` records them all and the others (`schema`, `inputs.featureSetVersion`,
`inputs.modelFormatVersion`, `trainerVersion`, `conceptsVersion`, `conceptsSha256`, `inventoryVersion`, `taggerVersion`
and `conceptPriorSha256`, plus the `prior` block), and `train --check` compares them (the model format version is
compared with `ModelBinaryFormat.FormatVersion` and with the version in the committed model's own header). Schema 5
differs from schema 4 in the `prior` block: it is a copy of the provenance the prior file carries (it gains `scale`,
`temperature`, `conceptsVersion`, `taggerVersion`, `featureSetVersion` and `trainerVersion`, and its `dataSha256` is the
data the prior was fitted on, no longer the data at hand); schema 4 added `inputs.modelFormatVersion` to schema 3. A
record of schema 4 or 3 is refused and is rewritten by `train`; a prior file of format 1 (without provenance) is refused
and is rewritten by `train-prior`. At run
time the classifier rejects a model of another feature set, a newer inventory version or another catalog (version or
fingerprint) as `Incompatible`, and the loader rejects another model format.

## Files

- `training.json`: the committed training record of the shipped model: the pinned recipe, the evaluation settings
  (floors, margin refits and seed), the prior block (a copy of the provenance the prior file carries), the hash of the
  inputs and of the feature stream, the tagger,
  catalog, feature-set, inventory, format and trainer versions and the results (development counts, weight and group
  counts, the convergence summary, sizes and the SHA-256 of the uncompressed model image). `train --check`
  verifies it, with `src/DemaConsulting.Speech.Text.En/Resources/heteronyms.bin` (the model the package embeds), by
  retraining. A model or a record is only ever written by `train` (and the prior block by `train-prior`); do not edit
  either by hand.
- `concept-prior.tsv`: the frozen shared concept prior with the provenance of its own fit (the recipe, the versions, the
  data hash of the rows it was fitted on and their cross-validation), written only by `train-prior` and pinned by its
  SHA-256 in `training.json`
- `RUN-LOG.md`: the protocol, the development-set exploration, and every run of the gate with its numbers, the
  public-domain corpus and its audit, and the word-class attempt (PR B) and its negative result
- `docs/evaluation/text-en/` (in the repository root): the committed evaluation record that `evaluate --write` writes
  and `evaluate --check` verifies, with the headline results and the limits of the evidence in its `README.md`
- `external-sources.json`, `external-files.tsv`: the pins of the external evaluation datasets (see `evaluate-external`)
- `docs/evaluation/text-en/external/` (in the repository root): the committed external evaluation record that
  `evaluate-external --write` writes and `evaluate-external --check` verifies, with its results and caveats in its
  `README.md`

## Licensing of the model

The model file contains weights, not text: the per-word weights and the shared concept-prior weights (role and concept
names with numbers, learned from the same data). Its training rows come from three license classes: sentences adapted
from MASC (CC BY 3.0 US), public-domain sentences and CC0 sentences; the labels generated or chosen by language models
are dedicated to the public domain under CC0 1.0. Because the weights were trained in part on data adapted from MASC,
the package that embeds them provides them under the terms of that license and carries the attribution (see
`src/DemaConsulting.Speech.Text.En/PACKAGE-LICENSE.md` and `THIRD-PARTY-NOTICES.md`, and `data/text-en/ATTRIBUTION.md`).
