### EvaluateCommand Verification

#### Verification Approach

`EvaluateCommand` and the `Program` entry glue that dispatches to it are verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/EvaluateCommandTests.cs`. The tests train a model
from the small trainable data folder of the training fixture through the real train command and then call the evaluate
command as a function through the command harness, with string writers for the output and error streams and temporary
model and record folders. The gate tests set the fixed floors in the record to the natural holdout alone (the fixture
has no full set of gate sets), so that the decision can pass or fail on one set, keep the committed four-set floors
where a missing gate set is tested, and evaluate a model with no weights, which always takes the first candidate, as a
candidate model whose flips are reported and as the previous model of the per-headword flip report. The margin tests run
the real study over the one gate set of the fixture. The benchmark test checks the format of its lines and never a
timing. Nothing is mocked. The evaluation of the real committed model, its gate and its committed record (the margin
included) are not unit tests: they are the subsystem test
`TrainingSubsystem_Evaluate_CommittedModelAndData_PassesGate` (see *SpeechTextEn TrainingSubsystem Verification*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test builds and deletes its own temporary base folder, data folder, model folder and record folder

#### Acceptance Criteria

- **Usage errors**: `--help` prints the usage and exits 0; an unknown option (`--bogus` and `--seeds`), `--set`,
  `--refits` or `--flips-against` without a value, `--refits=9`, `--refits=21` and `--refits=ten` (message
  `--refits must be a whole number from 10 to 20`), an unknown set, `--write` together with `--check`, a missing model
  file, a previous model file that does not exist and a harvested row without a source document exit 2 with a message on
  the error stream that names the problem (the file, or the row, for the provenance) and, for the provenance, print no
  `GATE:` verdict.
- **Quality options**: `--margin` alone sets the margin flag with no number of refits; `--refits 15` sets the flag and
  the number; `--flips-against previous.bin --bench` sets the file and the bench flag and not the margin flag; no option
  sets none of them; the usage text names `--margin`, `--refits <n>`, `--flips-against <file>` and `--bench`.
- **Holdout discipline**: evaluating only the development set with both holdout files deleted exits 0, reports the
  eight development rows and never prints `HOLDOUT`; evaluating the natural holdout prints `HOLDOUT EVALUATION`, a
  model accuracy of 97.50% (39 of 40), a first-candidate baseline of 52.50%, an improvement over the
  own-part-of-speech baseline of +45.00%, a parity line with 40 compared and none mismatched or suppressed, and the
  worst reading (`lead.verb`, 20 of 21).
- **Gate exit codes**: `--gate` exits 1 with `BELOW` and `GATE: FAIL` for a floor of 99.00%; with the committed
  four-set floors and no regression overlay it exits 2 naming the missing gate set and prints no verdict; with
  `--write` it prints `GATE holdout-natural: 39/40 97.50%` and `threshold 96.00%: ok`, `GATE: PASS`, and writes the ten
  record files; with `--check` it exits 0 only when the gate passes and the record is current, and exits 1, printing
  both results, when the gate fails or the record is stale.
- **Flip report of the gate**: after a record of the trained model is written, `--gate` with a model with no weights
  exits 0 at a floor of 1 basis point and prints `evaluate: FLIP holdout-natural ...` lines with at least one `broken`
  row and the per-set counts, and leaves the record's gate rows and its empty flips file unchanged.
- **Margin study**: `--margin` exits 0, prints `margin study: 10 within-headword bootstrap refits, seed 7`, ten lines
  `margin refit <r>/10: holdout-natural <c>/40`, a line
  `MARGIN holdout-natural: floor 90.00%, 10 refits: mean ..., sd ..., mean - 2 sd ... (<n> bp), min <c>, max <c> of 40`
  and the line `MARGIN: information only`, and prints neither `set dev` nor `GATE`; `--refits 12` and `--refits=12`
  print twelve refit lines and, once the timings are removed, the same `MARGIN` and refit lines; with the committed
  four-set floors and no overlays it exits 2 naming the gate set.
- **Margin prior**: `--prior p.tsv`, `--prior=q.tsv` and no option parse to the file or to null, `--prior` without a
  value is a usage error, and the usage names `--prior <file>`; the prior is the explicit file, else the model
  folder's, else (for `--model <file>`) the one beside the file, else the committed one only for the committed model
  itself, and null for a model file elsewhere with no prior beside it; `--margin` of the trained fixture's `--model`
  file without `--model-dir` exits 0, prints `evaluate: concept prior <model folder>/concept-prior.tsv` and the hash
  of that file in the margin line (the committed location does not exist in the fixture), a margin run with `--margin`
  or `--check` of a copy of the model in a folder without a prior exits 2 with `cannot be determined` and `--prior`
  and prints no margin study line, the same copy with `--prior` of the trained prior (and `--record`, see below) exits 0
  and names that file, and a plain `--set dev` run of the copy exits 0 because it needs no prior; the margin run with
  `--model-dir` names the model folder's prior.
- **Recipe of the model (thread D)**: `--record r.json` parses (also `--record=s.json`, and `--record-dir` stays a
  different option), a missing value is a usage error and the usage names `--record <file>`; the record is the explicit
  file, else the model folder's, else (no `--model`) the committed one, else (for `--model <file>`) the one beside the
  file, else the committed one only for the committed model itself (also through a path with a `..` segment), and null
  for a model file elsewhere with no record beside it. With a committed record present and a copy of the model in
  another folder, `--margin`, `--write` and `--check` (with `--prior` and a scratch `--record-dir`) each exit 2 naming
  the training record, `--record <file>` and `--model-dir <dir>`, print no margin study line and create no record
  folder; with `--record` naming the record of that model, the margin exits 0 and prints `margin study: 10`; `--model`
  naming the committed model file uses the committed record and the committed prior and exits 0. A record that describes
  another model (a second model trained on more rows) exits 2 with `describes another model` and both image hashes, and
  a record file that does not exist with `was not found`. A prior that the record does not name (fitted with another
  recipe) exits 2 with `is not the prior the model under test was trained with` and both hashes. A model folder whose
  record was deleted exits 2 for `--margin` with `training record` and still evaluates `--set dev` with exit 0.
- **Experiment guard (`--write`)**: in a repository-layout fixture that was trained into the committed locations, plain
  `--write` writes the ten files into the committed `docs/evaluation/text-en` folder and `--check` (also with the folder
  spelled `docs/evaluation/other/../text-en`, and with `--gate`) then exits 0 with `OK`. `--write` of another model
  folder (with or without `--record-dir` naming the committed folder, also spelled through a `..` segment), and
  `--write --record-dir` naming the external evaluation record's folder or a subfolder of the evaluation records, exit 2
  with `make this run an experiment`, print no `evaluate: wrote` line and create no committed folder; the same model
  folder with a scratch `--record-dir` exits 0 and still creates no committed folder.
- **Headword flips**: `--flips-against` with the model with no weights exits 0 and prints, for `train` a line with more
  than one row, fixed rows and `1 headwords changed`, for `holdout-natural` `40 rows` and the changed headwords,
  `FLIPS-AGAINST train lead: fixed`, and `headwords changed (1): lead`; against the model under test itself it prints
  `headwords changed: none` and no headword line.
- **Bench**: `--bench` exits 0, prints no `set dev` line, and prints for `concept layer`, `feature extraction (features
  - concepts)`, `classification (extraction + scoring + cues)`, `model scoring (weight lookups)`and`analyzer over the
  sentence` a line of the form
  `bench: <path>: median <n> ns per target (fastest <n>, slowest <n>)` (per sentence for the analyzer).
- **Record write and check**: `--write` writes the ten record files and `--check` then exits 0, and exits 1 with a
  `STALE:` line for each file that was appended to or deleted; the record written with the margin has `margin.tsv` with
  its header and the row `holdout-natural\t40\t9000\t39\t9750\t10\t7\t...`, is checked as current, a check with
  `--refits 11` exits 2 with `differs from the 10 refits of the record`, and a `margin.tsv` appended to is named stale.
- **Overlay sets**: `--set regression --set generalization` exits 0 without a holdout line and prints both overlays (2
  and 3 rows), the cue-unsolvable check line and each slice with the figures with and without the cue priors (all
  correct, cue effect 0.00% with the interval [0.00%, 0.00%], no cue fired and none changed); a requested overlay whose
  file is missing exits 2 naming the file, an overlay with its header only is named and skipped with exit 0, and a
  cue-unsolvable row with a past-time word exits 2 naming the row and the cue; a record written after the overlays are
  added keeps the earlier record's summary, source, reading and confidence files as a byte-identical prefix followed by
  the `generalization` and `regression` lines, an identical gate file (the gate is on the natural holdout), the overlay
  rows file with its header and five rows, and checks as current; the record without overlays names the overlay files it
  left out.

#### Test Scenarios

##### Usage errors

**Tests**: `EvaluateCommand_Run_Help_PrintsUsageAndExitsZero`,
`EvaluateCommand_Run_BadCommandLine_ExitsTwoNamingTheProblem` (a theory over two unknown options, three options without
a value and three invalid numbers of refits), `EvaluateCommand_Run_UnknownSetOrWriteWithCheck_ExitsTwo`,
`EvaluateCommand_Run_MissingModel_ExitsTwo`, `EvaluateCommand_Run_FlipsAgainstMissingFile_ExitsTwo`,
`EvaluateCommand_Run_HarvestedRowWithoutProvenance_ExitsTwoNamingTheProblem`

Each command line is run and the exit code, the stream and the message are checked. For the provenance case one line of
the provenance table is removed after training and the evaluation of the natural holdout with `--gate` must exit 2
naming the row, with no `GATE:` line.

##### Holdout discipline

**Tests**: `EvaluateCommand_Run_DevSet_DoesNotReadHoldoutFiles`,
`EvaluateCommand_Run_HoldoutSet_AnnouncesAndPrintsTheFigures`

With the holdout files deleted the development evaluation succeeds and has no holdout line; the holdout evaluation
prints the announcement and the exact lines listed in the acceptance criteria.

##### Quality options

**Tests**: `EvaluateCommand_TryParse_QualityOptions_AreParsed`, `EvaluateCommand_Usage_DescribesTheQualityRule`

The parser is called directly with the quality options and the parsed options are compared field by field; the usage
text is searched for the four options.

##### Gate exit codes

**Tests**: `EvaluateCommand_Run_GateAccuracyBelowThreshold_ExitsOne`,
`EvaluateCommand_Gate_MissingGateSet_ExitsTwo`,
`EvaluateCommand_Run_GateWithWrite_DecidesOnTheNaturalHoldout`,
`EvaluateCommand_Run_GatePassesRecordCurrent_ExitsZero` (a theory over three cases)

The floor of the natural holdout in the record is set to 9,900 basis points for the failing case; the missing-set
case keeps the committed floors, which name the regression overlay the fixture lacks. With `--write` the decision is
taken on the natural holdout at 9,600. The theory writes the record with a floor of 9,000 (the gate passes) or
9,900 (it fails), appends to the summary file for the stale case, runs
`--gate --check` and compares the exit code and both result lines: pass with a current record exits 0, fail with a
current record and pass with a stale record exit 1.

##### Flip report of the gate

**Tests**: `EvaluateCommand_Gate_CandidateModel_PrintsFlipsAgainstCommittedRecord`

A record of the trained model is written with a natural-holdout floor of 1 basis point; a model with no weights is
then given with `--model` and `--gate`, and the flip lines, the per-set counts and the unchanged record files are
checked.

##### Margin study

**Tests**: `EvaluateCommand_Run_Margin_PrintsTheStatisticsNextToTheFloor`,
`EvaluateCommand_Run_MarginWithRefits_IsDeterministic`, `EvaluateCommand_Run_MarginWithMissingGateSet_ExitsTwo`

The floor of the natural holdout in the record of the trained fixture is set to 9,000 basis points, so the one gate set
of the fixture is scored and printed; the lines are matched by pattern, because the statistics depend on the resamples.
The two runs of the second test (`--refits 12` and `--refits=12`) are compared line by line after the timings in
parentheses are removed. The third test keeps the committed four-set floors, which name overlays the fixture lacks. That
the statistics themselves are exact is verified in the *QualityStudy* unit; the margin never changing a verdict is
verified by the margin run printing no `GATE` line and by the gate tests, which pass or fail on the shipped model alone.

##### Margin prior

**Tests**: `EvaluateCommand_TryParse_Prior_IsParsedAndDocumented`, `EvaluateCommand_ResolvePriorPath_FollowsTheModel`,
`EvaluateCommand_Run_MarginOfModelFile_UsesThePriorBesideTheModel`,
`EvaluateCommand_Run_MarginOfModelFileWithoutPrior_ExitsTwoUnlessPriorIsGiven`

The resolution rule is tested directly on temporary folders, one case per step of the order, with no data. The two
command tests use the trained fixture with its overlays (so that every gate set exists): the first runs the margin of
the model file without `--model-dir`, where the old rule would have looked for the committed prior location that the
fixture does not have, and checks the printed prior file and hash; the second copies the model alone to a folder without
a prior and a record and checks the refusal for `--margin` and `--check`, the refusal for the missing record with a
prior but no `--record`, the success with an explicit `--prior` and `--record`, and that a run that needs no prior still
works.

##### Recipe of the model

**Tests**: `EvaluateCommand_TryParse_Record_IsParsedAndDocumented`, `EvaluateCommand_ResolveRecordPath_FollowsTheModel`,
`EvaluateCommand_Run_ModelFileOfAnotherOriginWithoutItsRecord_ExitsTwoNamingTheRecord` (a theory over `--margin`,
`--write` and `--check`), `EvaluateCommand_Run_ModelFileWithRecordOrCommittedModel_UsesTheRightRecipe`,
`EvaluateCommand_Run_RecordOfAnotherModel_ExitsTwoNamingBothImages`,
`EvaluateCommand_Run_PriorTheRecordDoesNotName_ExitsTwoNamingBothHashes`,
`EvaluateCommand_Run_ModelFolderWithoutRecord_RefusesTheMarginButEvaluates`

The record rule is tested directly on temporary folders, one case per step of the order. The command tests use a fixture
laid out like a repository and trained into the committed locations (so a committed record exists that must not be taken
for the model elsewhere), with a copy of the model in a folder of its own, a second model trained on more rows (so that
its record describes other weights) and a prior fitted with another recipe; each refusal is checked for its message and
for the absence of any margin line or written folder.

##### Experiment guard

**Tests**: `EvaluateCommand_Run_WriteOfTheCommittedRun_WritesTheCommittedFolderAndCheckIsCurrent`,
`EvaluateCommand_Run_WriteOfAnExperiment_ExitsTwoAndLeavesTheCommittedFolderAlone` (a theory over five command lines)

The committed run is written and checked; each experiment is run after a model folder was trained next to the committed
files, and the committed evaluation folder is checked not to exist after it.

##### Headword flips

**Tests**: `EvaluateCommand_Run_FlipsAgainst_ListsTheChangedHeadwords`,
`EvaluateCommand_Run_FlipsAgainstMissingFile_ExitsTwo`

The model with no weights is the previous model for the first test, and the model under test itself for the second
command of it; the missing file is a path in the fixture folder that does not exist. The per-headword logic is verified
in the *FlipReport* unit.

##### Bench

**Test**: `EvaluateCommand_Run_Bench_PrintsTheCostsPerTarget`

The five lines are matched by a pattern for their format only: no number is compared and no timing is asserted, because
the figures depend on the machine. The test also shows that no data set is evaluated (`set dev` is absent). That the
timings are never recorded follows from the record being rendered from the evaluation report alone, which has no field
for them (see *EvaluationRecord Design*).

##### Record write and check

**Tests**: `EvaluateCommand_Run_WriteThenCheck_MatchesAndDetectsEditedRecord`,
`EvaluateCommand_Run_WriteThenCheck_RecordsTheMargin`

Ten files are written; the check passes; after the summary file is appended to and the gate file deleted the check
exits 1 naming both. With the floor of the natural holdout at 9,000 basis points the record's `margin.tsv` is read back
for its header and its first row, the check with another number of refits is refused and an appended `margin.tsv` is
named stale.

##### Overlay sets

**Tests**: `EvaluateCommand_Run_OverlaySets_ReportedWithAndWithoutCues`,
`EvaluateCommand_Run_OverlayMissingViolatedOrEmpty_ExitsTwoOrSkips`,
`EvaluateCommand_Run_WriteWithOverlays_AppendsAfterTheDataSets`

The fixture gets a regression overlay of two rows and a generalization set of three rows in two families, all of the
trained patterns, and the output lines listed in the acceptance criteria are checked. The second test runs the
command without a regression file, with a header-only generalization set and with a generalization set whose only row
is marked `cue_unsolvable=yes` and holds *yesterday*. The third test writes a record before and after the overlays are
written and compares the files.
