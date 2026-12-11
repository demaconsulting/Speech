### EvaluateCommand

**Purpose**: Be the command line entry of the `evaluate` command: measure a trained model on the development and holdout
sets, decide the quality gate against its fixed floors, study the margin above the floors and the per-headword change
against a previous model, measure the run-time cost, and write or verify the evaluation record. Evaluating a holdout
set is the one irreversible act of model development (a set that has guided a choice no longer measures anything), so
the command reads a holdout file only when the gate, an explicit holdout set, the margin study, the flip report or the
record asks for it, and says so in its output. The command is a pure function of its arguments, its two writers and the
directories (apart from the timings of `--bench` and the progress lines of the margin study).

**Data Model**: `EvaluateCommand` is an internal static class with `Name` (`evaluate`). `EvaluateOptions` is the parsed
command line: the data folder, the model directory, the model file, the prior file (or null to find it from the model),
the requested sets, the flags for the gate, the margin study, the bench, writing the record, verifying the record and
usage, the number of refits (or null for the record's), the previous model file (or null), the record folder and the
training record file of the model under test (or null to find it from the model). The
command keeps no state between runs.

**Command line.** `evaluate [options]` with `--data <dir>`, `--model-dir <dir>`, `--model <file>`, `--record <file>`,
`--prior <file>`,
`--set <name>`
(`train`, `dev`, `holdout-natural`, `holdout-independent` or `all`, which is the last three; repeatable; `dev` by
default; `train` exists for the parity check of the training rows; `regression` and `generalization` are the evaluation
overlays, which `all` does not include), `--gate`, `--margin`, `--refits <n>`, `--flips-against <file>`, `--bench`,
`--write`, `--check`, `--record-dir <dir>` and `--help`. A value is written `--name value` or `--name=value`. `--refits`
takes a whole number from 10 to 20 (`EvaluationSettings.MarginRefitsMinimum` and `MarginRefitsMaximum`) and implies
`--margin`; no other option implies a study. The exit codes are 0 (done, or the gate passed), 1 (the gate failed, or the
evaluation record is stale) and 2 (a usage, input, I/O or data error, including a refused experiment). With `--gate` and
`--check` (or `--write`)
together the exit code is the more severe of the two results, so 0 needs a passing gate and a current record. `--write`
and `--check` cannot be combined; an unknown option or set name, a missing value, a number of refits that is not a whole
number from 10 to 20, and a model file that does not exist are usage or input errors.

**Locations.** The data folder is found as for `train`. The committed locations come from `CommittedArtifacts.Of` (see
*ArtifactGuard*). The model under test is `--model`, or else `heteronyms.bin` in `--model-dir`, or else the committed
location `src/DemaConsulting.Speech.Text.En/Resources/heteronyms.bin`. The training record of the model under test, from
which the recipe and the evaluation settings (the fixed floors, the margin refits and seed) are taken, is found by
`ResolveRecordPath` in this order: the file of `--record`; else the `training.json` of `--model-dir`; else with no
`--model` the committed record; else, for a `--model <file>`, the `training.json` in the folder of that file, or else
the committed record only when the file is the committed model itself (compared as a full path with links resolved, so
another spelling of it counts). The committed record is never taken for a model of another origin: its recipe is not
that model's. A plain evaluation (sets, gate, flips, bench) takes the evaluation settings from the record when there is
one and the code's defaults otherwise; everything that refits the model (`--margin`, `--refits`, `--write`, `--check`)
needs the record, and `RequireRecipeInputs` refuses with an `InvalidDataException` that names `--record` and
`--model-dir`, before any data is read or any model is fitted, when there is none, when the record describes another
model (its `result.imageSha256` is not the image hash of the model under test; both are named), when the file of
`--record` does not exist, and, after the prior is found, when the prior is not the one the record names
(`inputs.conceptPriorSha256`; both hashes are named) or was fitted with other settings than the record's recipe
(`PriorProvenance.RequireFittedWith`). The frozen concept prior for the margin study is the one the model under test was
built with, found by `ResolvePriorPath` in this order: the file of `--prior`; else the `concept-prior.tsv` of
`--model-dir` (where `train --model-dir` writes it next to `heteronyms.bin`); else, for a `--model <file>`, the
`concept-prior.tsv` in the folder of that file; else the committed prior, which is used for a `--model` only when the
file is the committed model itself and for no `--model` at all. A `--model` file elsewhere with no prior beside it and
no `--prior` has no prior that can be told, and the committed one is not guessed for it: the margin study is then an
`InvalidDataException` that names `--prior` and `--model-dir`; runs that do not refit never need a prior or a record and
are not affected. The prior file used is printed (`evaluate: concept prior <path>`). The evaluation record folder is
`--record-dir` or else `docs/evaluation/text-en` of the repository.

**Experiment guard.** `--write` is the only act of this command that writes a file. It is authorized by the one rule of
`RunScope` (see *ArtifactGuard*) before anything is read: the evaluation record folder is the file written; the model
under test, the training record and the prior are the inputs, and each is the committed one only when its full path is
the committed path. A run whose inputs are all committed (no `--model-dir`, no `--model`, no `--record`, no `--prior`
other than the committed files) may write the committed folder `docs/evaluation/text-en` (also when `--record-dir` names
it in another spelling); any other run is an experiment, which is refused with the exit code 2 unless `--record-dir`
names a scratch folder entirely outside the repository. Every `--record-dir` is also judged by the destination rule of
`RunScope` (kind `EvaluationRecord`): exactly `docs/evaluation/text-en` or entirely outside the repository, so a folder
of the repository that is not that one (a subfolder, the folder of the external evaluation record, a data folder, a new
folder, the repository itself) is refused for every run, committed inputs included. When `--record-dir` is
not given the data folder must be a repository's `data/text-en`. `--check` writes nothing and is not restricted.

**The quality rule.** Three parts, each of which is a separate step of the command:

- *The floors* are fixed numbers of the evaluation settings, the minimum the deterministic shipped model must reach on
  each gate set (`generalization`, `holdout-independent`, `holdout-natural`, `regression`). `--gate` compares the
  shipped model's correct count with each floor by `HeteronymEvaluator.DecideGate` and decides the verdict and the exit
  code. The floors are never lowered; a change of one is a reviewed change of the code.
- *The margin* (`--margin`, `--refits`, and always when the record is written or checked) refits the whole model on
  within-headword bootstrap resamples (see *QualityStudy Design*) and prints, per gate set, the statistics next to the
  floor. It is information: it never changes the verdict or the exit code.
- *The flips* (`--flips-against`) list, per headword, the model-only decisions that changed against a previous model
  (see *FlipReport Design*); the isolation of one word's edit is read from it. `--gate` also prints the end-to-end flips
  of the gate rows against the committed record.

`--bench` is a fourth, separate measurement (see *RuntimeBench* below).

**What it does.**

1. Resolves the locations and settings (including the record of the model under test), reads the model file and computes
   the SHA-256 of its uncompressed image (a compressed or an uncompressed file gives the same hash). When the margin
   study runs, checks the recipe inputs (`RequireRecipeInputs`, see *Locations*) and, for `--write`, authorizes the run
   (see *Experiment guard*), all before anything else is read.
2. Chooses the sets: all three, in ordinal order, followed by the overlays whose files exist (`generalization`, then
   `regression`; an absent file is named and left out, except that it is an `InvalidDataException` for a gate set with
   `--gate`), when the record is written or checked; the gate sets of the record's thresholds for `--gate`, each of
   which must have its file; otherwise the requested sets, `dev` by default; none at all when only the margin, the
   flips or the bench are asked for (a study alone reads no data set). A gate set is evaluated with the interval of its
   accuracy.
3. Loads the corpus and creates the evaluator. When a holdout set is among the sets it prints a line that says a holdout
   set is being read.
4. Evaluates each set end to end through the analyzer (see *HeteronymEvaluator Design*) and prints the accuracy, the
   three baselines, the improvement and its interval, the parity counts, the strata and the worst readings of at least
   five rows. An overlay is loaded with `EvaluationOverlay` (an overlay without rows is named and skipped) and evaluated
   with `HeteronymEvaluator.EvaluateOverlay` (with `--gate`, a gate overlay without rows is an `InvalidDataException`):
   the same figures for the shipped classifier, then a line confirming the
   verified cue-unsolvable rows and one line per slice with the accuracy with and without the curated cue priors, both
   intervals, the cue effect and its interval, and the rows on which a cue acts and whose reading it changes.
5. With `--margin` or `--refits`, or when the record is written or checked, runs the margin study (`MarginStudy.Run`)
   with the recipe of the record, the frozen prior loaded from the prior file found as described under *Locations*
   (`TrainCommand.LoadPrior`; a missing or
   unusable file is an error that says to run `train-prior`), the margin seed of the evaluation settings and the number
   of refits (`--refits`, else the record's). It first prints `concept prior <path>` and then
   `margin study: <n> within-headword bootstrap refits, seed <s>, prior <hash>`, then one line per refit, then for each
   gate set
   `MARGIN <set>: floor <p>%, <n> refits: mean <p>%, sd <p>%, mean - 2 sd <p>% (<bp> bp), min <c>, max <c> of <rows>`
   (percentages with two decimals from basis points, `EvaluationRecord.FormatPercent`) and
   `MARGIN: information only; the fixed floors alone decide the gate (...)`. The gate sets are those of the record's
   thresholds, each of which must have its file and rows (an error otherwise); when the record is written or checked
   without `--gate` an overlay whose file is absent or empty is left out instead, as the record leaves it out. With
   `--write` or `--check` and `--refits`, the number must equal the record's, else it is an `InvalidDataException`
   (`--refits <n> differs from the <m> refits of the record`).
6. With `--gate`, prints per gate set the accuracy, its interval, the floor and whether it is met, from
   `HeteronymEvaluator.DecideGate`; then, when the record folder has committed gate rows
   (`EvaluationRecord.ReadCommitted`), every row whose reading under the model being evaluated differs from the
   committed current reading (`evaluate: FLIP <set> <id> <gold> <previous>-><current> <change>`) and the fixed and
   broken counts per set; then the verdict. It returns 0 for a pass and 1 for a fail. The margin does not enter the
   verdict.
7. With `--flips-against <file>`, loads the previous model file (a file that does not exist is an `InvalidDataException`
   naming it), computes `FlipReport.Compute` over the corpus, the evaluator and the gate sets (each must have its file
   and rows) and prints it (`FlipReport.Print`): the model-only decisions of the model under test against the previous
   model on every training, development and gate row, per headword. It is information and returns nothing but 0.
8. With `--bench`, runs `RuntimeBench.Run` (see below).
9. With `--write`, writes the evaluation record (`EvaluationRecord.Write`), the overlays appended after the data sets
   and `margin.tsv` from the margin of step 5, and deletes the files of an earlier layout that the folder still holds
   (`seeds.tsv`), saying so; with `--check`, compares it (`EvaluationRecord.Compare`), names every file that is missing
   or differs and every file or folder that is not part of the record (`EvaluationRecord.Unexpected`; `README.md` and
   the `external` folder are allowed) and returns 1 when any is. The check never lowers a result: the exit code is the
   larger of the gate result of step 6 and the check result, so a failed gate stays 1 when the record is current, and a
   stale record gives 1 when the gate passed.

**RuntimeBench.** `RuntimeBench.Run(corpus, evaluator, image, output)` measures the run-time cost per target of the
heteronym path on the aligned development rows that have more than one candidate and a context (at least one such row is
required, else an `InvalidDataException`), for the before-and-after comparison a change of the feature set, the concept
layer or the model records in the review. Five costs are timed: the concept layer alone (`ConceptCatalog.Evaluate`), the
whole feature extraction (`HeteronymFeatureExtractor.Extract`: the features of the sentence plus the concepts), the
classification of a target (`HeteronymClassifier.Classify`: extraction, scoring and cue priors), the model scoring alone
(`HeteronymClassifier.ScoreModel` on features and candidates prepared outside the timed pass) and the analyzer over
the row's whole sentence (`EnglishTextAnalyzer.Analyze`, built by `HeteronymEvaluator.CreateAnalyzerFor`). Each is run
without timing for at least `RuntimeBench.WarmUpMilliseconds` (500) as a warm-up, so that the runtime's tiered
compilation has replaced the unoptimized code of the measured methods (a single warm-up pass measured the classification
at about twice its optimized cost), and then `RuntimeBench.Passes` (5) timed passes over all rows; the median pass is
reported in
nanoseconds per target (per sentence for the analyzer), `t * 10^9 / Stopwatch.Frequency / rows` with `t` the ticks of
the pass, with the fastest and the slowest pass:
`bench: <path>: median <n> ns per <target|sentence> (fastest <n>, slowest <n>)`, after a line that names the number of
targets and passes and says the timings are informational and never recorded, and followed by a checksum line
(`bench: checksum <n>`) that sums the timed work so that it cannot be removed. The timings depend on the machine and its
load: they are never written to the evaluation record, never asserted by a requirement test (the test checks the format
only) and never decide an exit code; two runs are compared on one machine, one after the other.

**Error Handling**: `IOException`, `UnauthorizedAccessException`, `InvalidDataException` (data, settings, record and
model errors, a harvested row that has no source document in `harvest-provenance.tsv`, reported before any gate verdict
is printed, a missing or malformed overlay file asked for by name, a gate set without a file or rows for the margin
study or the flip report, a previous model file that does not exist, a prior file that is missing or unusable for the
margin study, a prior that cannot be told for a model file elsewhere, a number of refits that differs from the record's
with `--write` or `--check`, and a generalization row marked `cue_unsolvable=yes` on which a curated cue acts, reported
before any figure of that overlay is printed), `ArgumentException` and `NotSupportedException` are caught by `Run` and
reported on the error writer as `evaluate: error: <message>` with exit code 2; a failed gate and a stale record are
results (exit code 1), not errors. Nothing else is caught.

**Dependencies**: `HeteronymEvaluator`, `EvaluationRecord` and `EvaluationOverlay`, `QualityStudy` (the margin study and
the gate sets), `FlipReport`, `RuntimeBench` (documented above, in the same source folder), `TrainingCorpus`,
`ConceptPrior` (through `TrainCommand.LoadPrior`), `PriorProvenance`, `TrainingRecord` and its settings, `FitSettings`,
`TrainCommand` (the
file-name constants and the prior loader), `CommittedArtifacts` and `RunScope` (the one rule of *ArtifactGuard*),
`CheckDataCommand` (the data folder discovery, from the
TrainingDataSubsystem) and `HeteronymModelWriter` (the uncompressed image used for the hash).

**Callers**: `Program.cs` (the dispatch of the `evaluate` command), `EvaluateExternalCommand` (which reuses the
resolution of the model file and of its record) and the unit tests.
