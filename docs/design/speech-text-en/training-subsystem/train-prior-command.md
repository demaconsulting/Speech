### TrainPriorCommand

**Purpose**: Be the command line entry of the `train-prior` command: fit the frozen shared concept prior from the
training rows, write it as `concept-prior.tsv` (the input that `train` takes) and report how well the prior generalizes
to words it was not fitted on. The prior is the one layer of the model that is shared by every headword and an input of
every headword's fit, so an edit of one headword's rows can only stay local if the prior is frozen; this command is the
only writer of the file and is run deliberately, when the concept catalog, the prior's regularization or the tagger
changes. The command is a pure function of its arguments, its two writers and the directories, so the tests run it in
memory.

**Data Model**: `TrainPriorCommand` is an internal static class with `Name` (`train-prior`), the usage text and `Run`.
It uses the option record, the file locations and the record reader of `TrainCommand` (`FitCommandOptions`,
`FileLocations`, `TryParseFit`, `Locations`, `TryReadRecord`, `Describe`). The command keeps no state between runs. The
files are `concept-prior.tsv` (see *ConceptPrior* for its layout: fifteen metadata lines, among them the provenance of
the fit, a header and one line per weight ordered by role and concept name, with the hash of the concept catalog's
tables) and the training record `training.json` (see *TrainingRecord Design*).

**Command line.** `train-prior [options]` with `--data <dir>`, `--model-dir <dir>`, `--prior <file>`, `--empty`,
`--help` and the overrides of the settings the prior's fit uses: `--lambda-prior`, `--scale`, `--prune`,
`--natural-weight`, `--max-iterations` and `--tolerance` (written `--name value`, `--name=value` or `name=value`,
numbers read with the invariant culture, as for `train`). The overrides need `--model-dir`, so an experiment cannot
replace the committed file; `--check` and the regularization strengths of the headword fits (`--lambda-lexical` and the
others) are unknown options. With `--empty` nothing is fitted: the prior is the explicit empty prior
(`ConceptPriorTrainer.Empty`, no weight), the cross-validation is that of the tie rule (`CrossValidate` with `empty`:
the accuracy of the earlier candidate on the same rows), and the file, the printed lines and the record's prior block
are otherwise as below. It is how the shared layer is switched off, a deliberate choice that may be committed (it is no
override of the recipe): the model is then fitted around offsets of zero, and `train` and `train --check` treat the
file like any other prior. The exit codes are 0 (the prior was written) and 2 (a usage, I/O or
data error, including a solver that does not converge and a refused experiment); the command has no exit code 1. Usage
errors go to the error writer as `train-prior: error: <message>`; progress and results go to the output writer as lines
that start with `train-prior:`.

**Locations.** As for `train`: with `--model-dir` the prior (and the record, when it holds a valid one) is in that
folder; without it the prior and the record are in `tools/DemaConsulting.Speech.Text.En.Trainer`, beside
`training.json`, and the data folder must be a repository's `data/text-en`; `--prior` names the prior file explicitly.

**Experiment guard.** The files `train-prior` writes are the prior and, when a valid record is there, the record (its
prior block). The one rule of `RunScope` (see *ArtifactGuard*), applied by `TrainCommand.AuthorizeFit` before anything
is fitted, decides: a recipe override makes the run an experiment (so it must not write a committed artifact), and a run
that writes a committed artifact must write all of its committed counterparts. The prior itself is an *output* here, not
an input (`RunScope.PriorOutput`): without `--model-dir` an explicit `--prior` must be the committed prior (any
spelling), so `train-prior --prior <other file>` is refused, and with `--model-dir` an explicit `--prior` must be a file
of its own: never the committed prior, the model or the record, nor any file of the data, trainer, model or evaluation
folders, so a prior can never replace the binary model, the record, a data file or an evaluation record. Any override
with the committed trainer folder as `--model-dir` is refused too, with the exit code 2 and no file written, while the
committed trainer folder as `--model-dir` without overrides is the committed run (its prior and record are the committed
ones).

**What it does.**

1. Applies the overrides to `FitSettings.Default` (`FitOverrides.Apply`, which validates the result), authorizes the run
   (see *Experiment guard*), finds the data
   folder and loads the corpus (`TrainingCorpus.Load`; only the training and development files and the inventory are
   read, and the development rows are never fitted). It prints the data folder, the number of training rows and the
   recipe.
2. Fits the prior (`ConceptPriorTrainer.Fit`) and computes the held-out-lemma cross-validation
   (`ConceptPriorTrainer.CrossValidate`: the lemmas are assigned alphabetically to five folds, a prior is fitted on the
   rows of the other four folds and the rows of the held-out lemmas, training and development, are scored by the prior
   alone, for the lemmas all of whose readings have a shared role). It gives the prior its provenance
   (`ConceptPriorTrainer.Record`: the recipe, the versions of this build, the data hash of the corpus it fitted and this
   cross-validation). It prints the number of weights and the SHA-256 of the file bytes, the data hash it was fitted on,
   one line per fold (`fold <n>: <correct>/<rows>`) and the total as
   `held-out-lemma cross-validation <correct>/<rows> (<percent with two decimals>%)`, where the percent is the accuracy
   in basis points rounded half up.
3. Compares with the record. When the record file holds a valid record of schema 5 (`TryReadRecord`), it prints the
   recorded cross-validation and the difference as `recorded <correct>/<rows> (<percent>%); difference <±bp> bp (<±n>
   correct, <±n> scored)`; otherwise it prints that there is no recorded cross-validation to compare with.
4. When the prior file exists it says whether the new bytes are equal (`the prior file is unchanged`) or not (`the prior
   file changes; the model must be retrained`). It creates the folder when needed and writes the file
   (`ConceptPrior.Save`, UTF-8 without a byte order mark, LF line ends), and prints `wrote <path>`.
5. With a valid record, rewrites only its prior block, `ConceptPrior.ToRecord()`: a copy of the file's hash, weight
   count, scale, temperature and provenance. The recipe, the inputs
   and the result of the record are left as they were, so `train --check` then names the concept prior as the stale
   input until `train` is run, and says so. Without a valid record it writes none and says that the next `train` copies
   the prior's provenance into the record.

**Determinism.** The fit and the cross-validation are exact and deterministic (rows are processed in canonical content
order, never by file position), and the file text is canonical, so the same data and recipe always give the same bytes
and the second run says the file is unchanged. Rows added since the last run change the data hash in the file (and so
the file), and nothing else.

**Frozen shared layer (decision).** `train` only reads the file. Training with changed or added rows leaves the
prior file, its recorded hash and its provenance alone, so the weights of every other headword do not move and the
record keeps saying which data the prior was fitted on. A change of the shared layer
is therefore a visible step with its own evidence: the cross-validation difference printed here, the changed hash in the
record, and the flip report of `evaluate --flips-against` after the retraining.

**Key Methods**: **Run(args, output, error, currentDirectory, baseDirectory)** (the entry: parse with
`TrainCommand.TryParseFit`, answer `--help`, find the data folder, fit and write; the exceptions listed below become
exit code 2) and the private fit-and-write step with its percent and signed-difference formatting.

**Error Handling**: `IOException`, `UnauthorizedAccessException`, `InvalidDataException` (a data error such as a label
that is not a candidate, an override out of range, a solver that does not converge), `ArgumentException` and
`NotSupportedException` are caught by `Run` and reported as a usage error with exit code 2. A record that is missing or
not valid is not an error: the command continues without comparing. Nothing else is caught.

**Dependencies**: `TrainCommand` (the option parser, the locations, the authorization of a fit run, the record reader
and the recipe description), `ConceptPriorTrainer` and `ConceptPrior`, `FitSettings` and `FitOverrides`,
`TrainingCorpus`, `TrainingRecord`, `CommittedArtifacts` and `RunScope` (via `TrainCommand`) and `CheckDataCommand` (the
data folder discovery, from the TrainingDataSubsystem).

**Callers**: `Program.cs` (the dispatch of the `train-prior` command, which also lists it in the usage) and the unit
tests.
