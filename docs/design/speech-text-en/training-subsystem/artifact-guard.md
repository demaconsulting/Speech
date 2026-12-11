### ArtifactGuard

**Purpose**: Decide, in one place for every command of the Text.En trainer, whether a run is the *committed run*, which
may write the committed artifacts, or an *experiment*, which must not touch them, and compare paths so that no spelling
of a committed path escapes the decision. The committed artifacts are the heteronym model, the training record, the
frozen concept prior, the pins of the external datasets and the evaluation records. They are the reviewed state of the
product: a trial that replaced one of them, or half of them, would leave a state nobody reviewed that still looks
current to the next `train --check` or `evaluate --check`. Before this unit each command patched its own case (an
override needed `--model-dir`, a record block was compared by hash), and review kept finding the next command that did
not; the rule is now stated once and tested for every combination.

**Data Model** (internal, in `ArtifactGuard.cs`):

- `CommittedArtifacts` (a sealed record, immutable): the repository root, whether the data folder is a `data/text-en`
  folder (`Layout`), and the committed paths: `Model`, `Record`, `Prior`, `Pins` (the pins file and its per-file
  sibling), `EvaluationDirectory` and `ExternalDirectory` (inside it), and the `Data` folder it was derived from.
  `Of(dataRoot)` derives them from the data folder, two levels above it, exactly as the commands always did. `Folders`
  lists the folders that hold committed files (the trainer, model, data and evaluation folders)
- `PriorUse` (an enum): whether a command reads the concept prior (`Input`: `train`, `evaluate`) or writes it
  (`Output`: `train-prior`)
- `RunScope` (a sealed class): the description of one run: the command name, the files and folders it writes
  (`Writes`), the inputs it takes that are not the committed ones (`Input(description, isCommitted)`), the prior as an
  input (`PriorInput`) or as an output (`PriorOutput`), and whether the
  command has a committed run at all (`hasCommittedRun`; false for the leakage report of `check-data`)

**The rule** (`RunScope.Authorize`). A run lists what it writes and the inputs that are not the committed ones (a recipe
override, a prior other than the committed prior, a model other than the committed model, a record other than the
committed record, other pins, a record folder that is another committed folder):

1. A run that writes none of the committed artifacts is free, whatever its inputs: it is a scratch run.
2. A run that writes a committed artifact must be the committed run: no input that is not the committed one, and every
   file it writes is a committed artifact. So a folder that holds some of the committed files (the committed trainer
   folder given as `--model-dir`, which holds the committed record and prior but not the model) cannot give a mixed
   write.
3. A command with no committed run may write no committed artifact at all.

A refusal is an `InvalidDataException` that names the inputs and the committed files, with the advice to write a scratch
folder (`--model-dir`, or `--record-dir` for an evaluation record). Every command catches it as a usage error, exit
code 2, before anything is read, fitted or written.

**The prior is an input or an output, stated once.** `--prior` means two things, and the guard keeps them apart.
Read by `train` and `evaluate` it is an *input* (`RunScope.PriorInput`): a prior other than the committed prior makes
the run an experiment, and reading the committed prior is always fine. Written by `train-prior` it is an *output*
(`RunScope.PriorOutput(path, isExplicit, scratchRun, siblings)`), and what the run is follows from its name:

- in the committed run (no `--model-dir`) an explicit prior must be the committed prior (any spelling); another file is
  an experiment, which needs `--model-dir`;
- in a scratch run (`--model-dir`) an explicit prior must be a file of its own: not a committed artifact (the
  committed prior included, since a scratch run never writes it), not a file of any folder that holds committed files
  (`CommittedArtifacts.IsCommittedOrInCommittedFolder`: the trainer folder, the model folder, the data folder with its
  data files, `README.md` and `MANIFEST.tsv`, and the evaluation record folders), and not the model or the record the
  run writes in the scratch folder (`siblings`), because `prior.Save` would replace a binary model or a record with the
  text of a prior;
- a prior that is not named is the folder's `concept-prior.tsv`, which is the committed prior exactly when the folder
  is the committed trainer folder (that run is the committed run).

The refusals are collected and thrown first by `Authorize`, whatever else the run writes.

**Paths.** `CommittedArtifacts.SamePath(a, b)` compares full paths after every link is resolved
(`LeakageChecker.ResolveRealPath`), component by component (`LeakageChecker.IsSamePath`, `PathCase`). Components that
differ only in letter case are the same place only when the file system of the folder that holds them says so; the
operating system is never asked, because case sensitivity belongs to the file system (a macOS volume is
case-insensitive by default, a Linux mount can be, a Windows folder can be case-sensitive). The file system is asked in
this order: when exactly one of the two spellings exists they are two entries; when both exist they are two entries only
if the folder lists both names exactly; when neither exists a probe file with a unique mixed-case name is created in
the nearest existing ancestor folder and looked up under its upper-case spelling (the answer is cached per folder, and
the probe file is deleted). When the file system cannot be asked (the folder is not writable or cannot be listed) the
spellings are treated as the same place: a guard that refuses writes to committed files takes the safer direction, so a
spelling that may be a committed file is refused rather than written. `Contains(path)` is true for the model, the
record, the prior, the pins and for everything inside the evaluation record folder (the external record folder
included), and for nothing else (a folder that merely begins like the evaluation folder's name is not inside it). A
relative path, a `..` segment, a link or a trailing separator is therefore the committed path.
`RequireLayout(command, alternative)` refuses, naming the
command and the option that names the location instead, committed locations derived from a data folder that is not
`<repository>/data/text-en`: they would be the folders around it. It is called whenever a default location is used.

**Key Methods**: `CommittedArtifacts.Of`, `SamePath`, `Contains`, `IsCommittedOrInCommittedFolder`, `RequireLayout`, and
`RunScope.Writes`, `Input`, `PriorInput`, `PriorOutput`, `Authorize` and the `IsExperiment` and `ExperimentInputs`
properties.

**Error Handling**: null arguments throw `ArgumentNullException`; a refusal throws `InvalidDataException`; a link cycle
while resolving a path is an `IOException` from `LeakageChecker.ResolveRealPath`; both are caught by the commands.

**Dependencies**: `LeakageChecker` (the real-path resolution and the file-system-aware path comparison), `TrainCommand`
(the file names).

**Callers**: `TrainCommand.AuthorizeFit` (for `train` and `train-prior`), `EvaluateCommand`, `EvaluateExternalCommand`
and `CheckDataCommand` (the leakage report), and the unit tests.

**Audit of the commands.** Every command and option combination of the trainer that writes or checks a committed
artifact or record, what it may write, what it validates, and how it fails when misused. *Committed* means the committed
run (no input other than the committed one); *experiment* means an input that is not the committed one; *scratch* means
it writes only outside the committed artifacts.

<!-- markdownlint-disable table-too-wide -->

| Command and options | Class | May write | Validates | Misuse, exit code |
| --- | --- | --- | --- | --- |
| `train` | committed | model, record | prior file (strict, provenance), its settings against the recipe, data, size budget | missing or invalid prior, other recipe than the prior's, data error: 2 |
| `train --model-dir D` | scratch | `D/heteronyms.bin`, `D/training.json` | as above; `D` must not hold some of the committed files | D is the committed trainer or model folder: 2 |
| `train` with a recipe override | experiment | `--model-dir` only | override text and range; the prior's settings | no `--model-dir`, or with `--check`: 2 |
| `train --prior P` | committed if `P` is the committed prior (any spelling), else experiment | model, record | as above | other `P` without `--model-dir`: 2 |
| `train --check` | none | nothing | model, record and prior against a retraining; the record block against the prior file; prior evidence when the data is the one it was fitted on | stale: 1; overrides: 2 |
| `train --data X` | committed if `X` is a `data/text-en` folder | as `train` | the committed locations can be derived | `X` is another folder without `--model-dir`: 2 |
| `train-prior` | committed | prior, record's `prior` block | data, recipe, solver convergence | data error: 2 |
| `train-prior --empty` | committed (a deliberate switch-off, not a recipe override) | prior, record's `prior` block | as above | as above |
| `train-prior` with an override | experiment | `--model-dir` only | override text and range | no `--model-dir`, or the committed trainer folder as `--model-dir`: 2 |
| `train-prior --prior P` | committed if `P` is the committed prior (any spelling); else refused | `P`, record's `prior` block when a valid record is there | `P` is an output: with `--model-dir` a file of its own (no committed file, no file of a committed folder, not the run's model or record) | other `P` without `--model-dir`; any committed file or committed-folder file with `--model-dir`: 2 |
| `train-prior --model-dir D` | scratch; committed if `D` is the committed trainer folder | `D/concept-prior.tsv`, `D/training.json` block | as above | as above |
| `evaluate`, `--set`, `--gate`, `--bench` | none | nothing | model file, record settings, data files | missing model, harvested row without a source: 2; failed gate: 1 |
| `evaluate --margin`, `--refits` | none | nothing | record of the model under test, its image hash, the prior it names, the prior's settings | no record, another model's record, another prior: 2 |
| `evaluate --flips-against F` | none | nothing | `F` is read as a model (any model; the report says what changed) | `F` missing or not a model: 2 |
| `evaluate --write` | committed if model, record and prior are the committed ones | evaluation record folder | as `--margin` | any other input without a scratch `--record-dir`, or a `--record-dir` that is another committed folder: 2 |
| `evaluate --check` | none | nothing | as `--margin`; refits equal the record's; the record folder holds only the record, its README and `external` | stale or an unexpected file: 1; as `--margin`: 2 |
| `evaluate --model F`, `--record R`, `--prior P`, `--model-dir D` | experiment inputs | nothing by themselves | the record is `R`, else beside `F` or in `D`, else the committed one only for the committed model | recipe needed and not found: 2 |
| `evaluate-external` | none | nothing | model file, pins and cache (outside the repository or in the ignored folder) | missing model or pins, hash mismatch, cache in the repository: 2 |
| `evaluate-external --write` | committed if model, record and pins are the committed ones | external evaluation record folder | as above | any other input without a scratch `--record-dir`, or another committed `--record-dir`: 2 |
| `evaluate-external --check` | none | nothing | as above; the record folder holds only the record and its README | stale or an unexpected file: 1 |
| `evaluate-external --model F` | experiment input | nothing by itself | evaluation settings come from the record beside `F`, else the code's | none |
| `check-data` | none | nothing | the data files, manifest, licenses, leakage | findings: 1; usage: 2 |
| `check-data --leakage-report F` | scratch | `F` | `F` is outside the data folder and is not a committed artifact | `F` inside the data folder or a committed artifact: 2 |
| `corpus --fetch`, `--audit` | none | the cache (outside the repository or in the ignored folder); with `--write-pins` or `--write`, the pins and removals of the data folder | the pins and the cache location | stale: 1; usage: 2 |

<!-- markdownlint-enable table-too-wide -->
