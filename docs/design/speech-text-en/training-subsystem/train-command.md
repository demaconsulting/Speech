### TrainCommand

**Purpose**: Be the command line entry of the `train` command: train the heteronym model from the training data, the
development data and the frozen concept prior and write the model file and the training record, or, with `--check`,
verify that the committed model, record and prior file are what retraining produces. The command is a pure function of
its arguments, its two writers and the directories, so the tests run it in memory.

**Data Model**: `TrainCommand` is an internal static class. `Name` is `train`, `ModelFileName` is `heteronyms.bin`,
`RecordFileName` is `training.json`, `PriorFileName` is `concept-prior.tsv` and `ModelSizeBudgetBytes` is the size
budget of the compressed model, 1,000,000 bytes (see *Size budget*). `FitCommandOptions` is the parsed
command line that `train` and `train-prior` share: the data folder (or null to discover it), the model directory (or
null for the committed locations), the prior file (or null for the default), whether to verify, the recipe overrides (a
dictionary from option name to the text of its value) and whether usage was requested; `TrainOptions` wraps it for
`train`. `FileLocations` is the model, record and prior paths a command reads and writes. The command keeps no state
between runs.

**Command line.** `train [options]` and `train --check [options]`, with the options `--data <dir>`, `--model-dir <dir>`,
`--prior <file>`, `--check`, `--help` and the recipe overrides of *FitOverrides* (see *FitSettings*): `--scale`,
`--prune`, `--natural-weight`, `--max-iterations`, `--tolerance`, `--lambda-lexical`, `--lambda-structure`,
`--lambda-concept` and `--lambda-bias` (the prior's own `--lambda-prior` belongs to `train-prior`, and the temperature
is pinned and has no override). A value is written `--name value`, `--name=value` or `name=value`; its text is checked
by `FitOverrides.Check` (a non-negative whole number for the integer settings, a non-negative decimal number for the
others) and the number is read with the invariant culture, so the machine's culture changes nothing. The exit codes are
0 (trained, or the committed model is current), 1 (the committed model, record or prior is stale or missing) and 2 (a
usage, input or I/O error, including a data or setting error, a missing or unusable prior file when training, and a
label that is not a candidate). Usage errors go to the error writer as `train: error: <message>`; progress and results
go to the output writer as lines that start with `train:`.

**Locations.** The data folder is the one given or the first `data/text-en` found by searching upward from the current
directory and then from the tool's own folder (the discovery of `CheckDataCommand`). The committed locations are derived
from the data folder's repository, two levels above it, by `CommittedArtifacts.Of` (see *ArtifactGuard*): the model at
`src/DemaConsulting.Speech.Text.En/Resources/heteronyms.bin`, and the record and the prior file at
`tools/DemaConsulting.Speech.Text.En.Trainer/training.json` and `concept-prior.tsv`. With `--model-dir` all three are
read and written in that folder instead; `--prior` names the prior file explicitly in either case. Without
`--model-dir` the data folder must be a repository's `data/text-en` (`CommittedArtifacts.RequireLayout`): for another
folder the committed locations would be the folders around it, so the command asks for `--model-dir`.

**Experiment guard.** An experiment is a run with an input that is not the committed one: a recipe override, or a prior
file other than the committed prior. A recipe override is accepted only together with `--model-dir` and never with
`--check`, otherwise the command line is a usage error (the parser). Everything else is decided by the one rule of
`RunScope` (see *ArtifactGuard*), which `AuthorizeFit` applies before anything is read or fitted: the files `train`
writes are the model and the record; an experiment (an override, or a prior whose full path is not the committed
prior's, however it is spelled, so another file with the same bytes counts as another prior) must not write a committed
artifact, and a run that writes a committed artifact must write all of its committed counterparts, so `--model-dir` set
to the committed trainer folder (a stray model next to the committed record) or to the model folder (the committed model
next to a stray record) is refused, with the exit code 2 and no file written. The committed recipe is always
`FitSettings.Default`. The overrides are applied with `FitOverrides.Apply`, which validates the result.

**The prior as an input.** Training reads the prior file with `ConceptPrior.Load` against the embedded catalog
(`LoadPrior`). A missing file is an `InvalidDataException` whose message says to run `train-prior`; a file that is not a
valid prior (including one of the previous file version, which has no provenance), or was fitted with another catalog,
is an `InvalidDataException` that names the problem. Nothing is written in either case. `train` never fits or rewrites
the prior: it is frozen and only `train-prior` writes it.

**The prior's own recipe.** The prior file carries what it was fitted with (`PriorProvenance`: the prior strength, the
prune threshold, the natural-row weight and the concept catalog version are the settings a headword fit shares with it).
Because `train` never refits the prior, it requires (`PriorProvenance.RequireFittedWith`) that they equal the recipe it
trains with (`FitSettings.Default` plus the overrides); otherwise it is an `InvalidDataException` that names each
difference (`--prune 30 (the recipe has 0)`, and for the prior strength a note that `train` has no `--lambda-prior`) and
asks for `train-prior` with the same settings, raised before the corpus is loaded and so before anything is fitted or
written. The check needs no record: a fresh model folder, or one whose record was deleted, is refused the same way, so a
record can never claim that the prior was fitted with settings it was not. The scale and the temperature are checked
against the prior file itself by `ConceptPrior.RequireStoredWith` (with or without weights) when the headwords are
fitted, so a `--scale` override over a prior fitted with another scale is refused with the same request. This is the
rule `train --check` applies to a record (the prior's settings must equal the record's recipe), enforced before the
record is written instead of after.

**The prior block is a copy.** The `prior` block of the record is `ConceptPrior.ToRecord`: the file's hash, its weight
count, its scale and temperature and its provenance, copied and never recomputed. After rows were added to the training
data the data hash of the headwords (`inputs.dataSha256`) is the new one and the block still says that the prior was
fitted on the old data, so the record states both truthfully (`train` prints "the prior was fitted on data X; the
headwords are fitted on data Y"). A change of the block needs a change of the prior file, and so `train-prior`.

**Size budget.** `ModelSizeBudgetBytes` (1,000,000) is the one place that states the size budget of the compressed
model, and `CheckSizeBudget(compressedBytes)` (internal) throws an `InvalidDataException` that names the size and the
budget when a model is larger (exactly the budget is accepted). `train` calls it after the fit and before anything is
written, so a model over the budget is exit code 2 and no file changes; the subsystem test also holds the committed
model file to it. The number is the owner's decision, not a property of the algorithm. It was 350,000 bytes while the
model had to be small for the first study and is 1,000,000 now, because accuracy and completeness matter more than
bytes: it leaves headroom for months of added rows (about 15 to 30 bytes a row) over a model of about 350 KB and for the
model without the shared concept prior (about 490 KB), the package carries the model once, inflating and parsing a model
of that size takes a few milliseconds (measured: the Deflate stream of the 350 KB model inflates in about 2 ms, that of
the 490 KB model in about 2.3 ms on a loaded machine), and the image in memory is about twice the compressed size.

**Key Methods**:

- **Run(args, output, error, currentDirectory, baseDirectory)**: parses the options, answers `--help`, finds the data
  folder, resolves the three locations and runs the training or the check; the exceptions listed below become exit code
  2
- **TryParse(args, out parseError)** and **TryParseFit(args, command, allowCheck, allowsOverride, out parseError)**
  (internal): the option parsers; an unknown option, a missing
  value, a value that is not of the form its setting needs, or an override without `--model-dir` or with `--check` gives
  no options and a message
- **Locations(options, dataRoot, currentDirectory, command)** (internal): the model, record and prior paths; refuses,
  naming the command, a data folder that is not `data/text-en` when no `--model-dir` is given
- **AuthorizeFit(command, options, dataRoot, locations, prior, writes)** (internal): builds the `RunScope` of a
  fit command (the files it writes, the recipe overrides as an input that may make it an experiment, and the prior
  classified by `PriorUse`: an input for `train`, an output for `train-prior`) and
  authorizes it; shared with `train-prior`
- **LoadPrior(path)** and **TryReadRecord(path)** (internal): the prior as above; the record when the file holds a valid
  record of this schema, else null
- **Describe(settings)** (internal): the one-line description of a recipe (scale, temperature, prune threshold, natural
  weight, the five regularization strengths, the iteration limit and the tolerance) that the commands print
- **Train and write** (private): applies the overrides to `FitSettings.Default`, authorizes the run (see *Experiment
  guard*), takes the evaluation and gate settings of the code (`EvaluationSettings.Default`, whatever an existing record
  holds), loads the prior, requires that the prior's provenance agrees with the recipe (see *The prior's own recipe*)
  and loads the corpus (`TrainingCorpus.Load`), trains (`ModelSelection.Train`), checks the compressed model against the
  size budget (`CheckSizeBudget`) and writes the compressed model and the record (`TrainingRecord.ToJson`, UTF-8 without
  a byte order mark), creating the folders. The prior block of the record is a copy of the prior file's description
  (`ConceptPrior.ToRecord`, see *The prior block is a copy*). It prints the data folder, the number of training and
  development rows, the prior's weight count and hash, the data hash of the prior and of the headwords, the recipe, the
  development accuracy (natural and all rows), the number of groups fitted and not converged with the slowest group and
  its iteration count, the temperature, the weight count with the compressed and uncompressed sizes, the image hash and,
  for information only, the time taken (never written to a file). It returns 0
- **Check** (private): the verification. A missing or unreadable record is stale (the record is read with
  `TrainingRecord.Load`, which refuses invalid UTF-8, a byte order mark and any text that is not the canonical rendering
  of its own values, so an added or repeated property, CRLF or other layout makes the record stale). A prior file that
  is missing, not valid, of another catalog or of the previous file version is stale ("the concept prior is not usable",
  exit 1, not 2) and nothing is retrained. Otherwise it retrains with the recipe in the record and the prior file and
  compares, naming every difference: the recipe in the record against `FitSettings.Default`; the prior's provenance
  against the record's recipe (`RequireFittedWith`); the data hash, the tagger version, the concept
  catalog version and hash, the hash of the prior file, the feature-set, model format, inventory and trainer versions,
  the feature stream hash and the recorded row counts (the inputs); the prior block of the record, which must equal
  `ConceptPrior.ToRecord` of the file field by field (the hash, the weight count, the scale, the temperature and every
  field of the provenance, each named when it differs); the prior's held-out-lemma cross-validation, which is recomputed
  with `ConceptPriorTrainer.CrossValidate` (five folds and a few seconds) and compared with the file's counts only when
  the data and the versions are those the prior was fitted from (`PriorProvenance.IsReproducibleFrom`); after rows
  were added, or a version changed, the frozen prior is simply older than the data, which is the normal state: the
  check prints a note that the prior is verified by its hash and its evidence is not recomputed, and does not call it
  stale (the headwords' data hash in the inputs is what names the change). The prior file itself is never refitted. The
  check then compares the image hash and the other recorded results; the committed model file, which is turned into an
  uncompressed image (`HeteronymModelWriter.ToUncompressedImage`) and compared byte for byte with the retrained
  uncompressed image; and the
  evaluation and gate settings of the record against `EvaluationSettings.Default` (`SameValues`), so a threshold edited
  in only one of the two places is found. A recipe in the record that cannot be retrained with the prior and the data is
  stale. The compressed bytes are never compared, because they depend on the runtime's Deflate implementation, so a
  recompressed model with equal content is current. A missing model file or one that is not a valid model is stale. The
  format version in the committed model's own header (the 16-bit value at offset 4) is compared with the record's
  `inputs.modelFormatVersion`, and the record's value with `ModelBinaryFormat.FormatVersion`. It prints `train:
  --check: OK (...)` and returns 0, or one `STALE` line per difference and a `FAILED` line and returns 1

**Error Handling**: `IOException`, `UnauthorizedAccessException`, `InvalidDataException` (data, setting, record and
prior errors, a solver that does not converge), `ArgumentException` and `NotSupportedException` are caught by `Run` and
reported as a usage error with exit code 2; `train --check` reports a damaged record, prior or model as stale (exit
code 1) rather than as an error, because that is the condition the check exists to find, while a data error (a label
that is not a candidate reading) is still exit code 2. Nothing else is caught, so a defect surfaces as a crash and not
as a wrong model.

**Dependencies**: `ModelSelection`, `TrainingCorpus`, `ConceptPrior`, `PriorProvenance` and `ConceptPriorTrainer` (the
prior, its provenance and the cross-validation), `FitSettings` and `FitOverrides`, `TrainingRecord` and its settings,
`CommittedArtifacts` and `RunScope` (the one rule of *ArtifactGuard*), `CheckDataCommand` (the data folder discovery,
from the TrainingDataSubsystem), `ConceptCatalog` (the embedded catalog) and `HeteronymModelWriter` (the uncompressed
image of the committed file).

**Callers**: `Program.cs` (the dispatch of the `train` command), `TrainPriorCommand` (the option parser, the locations,
the record reader and the recipe description), `EvaluateCommand` (the file-name constants and the prior loader) and the
unit tests.
