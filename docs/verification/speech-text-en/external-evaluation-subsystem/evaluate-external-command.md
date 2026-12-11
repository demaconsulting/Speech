### EvaluateExternalCommand Verification

#### Verification Approach

`EvaluateExternalCommand` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/ExternalEvaluationSubsystem/EvaluateExternalCommandTests.cs`. The
tests call the command as a function through the command harness (`Fakes/CommandHarness.cs`) with string writers for the
output and error streams, over the evaluation rig (`Fakes/ExternalEvaluationRig.cs`): a training fixture with a trained
model, hand-written fake external sources with their pins and mapping files, and a cache folder outside the fixture's
repository folder. The real units run; only the network is replaced by an archive fetcher delegate that serves the fake
archives and counts its calls. The tests observe only the exit code, the printed lines, the files of the cache and of
the record, and the number of fetches. The fake datasets contain no real dataset text.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK, invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test builds its own training fixture, model folder, cache and record folder in temporary folders
  and deletes them afterwards
- **Not used**: the network and any real dataset

#### Acceptance Criteria

**Usage errors.** `--help` prints the usage and exits 0; an unknown option, an option without a value, an unknown set,
`--write` together with `--check`, a missing pins file, a missing model and a cache folder inside the repository other
than the ignored external folder each exit 2 with a message that names the problem, before any figure; the default
cache and a folder outside the repository are accepted.

**Fetch option.** A run of one set fetches and evaluates only the source that set needs, and a malformed data file exits
2 with no figure.

**Report.** The report prints, for each set, the rows read, used and skipped by reason, the accuracy with its interval,
the three baselines, the improvement with its interval and the parity, and contains no sentence, target word or label of
the fake datasets.

**Single result.** `--seeds` is an unknown option (exit 2), and a run prints no line that mentions a seed and the usage
does not name the option; two runs over fake datasets with different contents print the same model hash and different
accuracy lines.

**Write and check.** `--write` twice gives identical files; `--check` of a current record exits 0 and of a stale or
missing record exits 1 naming the file.

**Experiment guard.** `--write` with another model folder or other pins and no `--record-dir`, or with a `--record-dir`
that leads (through a `..` segment) to the committed external record folder, exits 2 with `make this run an experiment`
naming the model and the pins, prints nothing, fetches nothing and leaves the committed folder absent, and a scratch
`--record-dir` writes the six files; in a repository-layout fixture trained into the committed locations, with the fake
pins at the committed place, the committed run writes the committed external folder and the check of it exits 0, while
`--record-dir` naming the evaluation record's folder is refused. A model file named with `--model` elsewhere evaluates
with the code's evaluation settings and the committed record is not read for it.

#### Test Scenarios

##### Usage errors

**Tests**: `EvaluateExternalCommand_Run_Help_PrintsUsageAndExitsZero`,
`EvaluateExternalCommand_Run_BadCommandLine_ExitsTwoNamingTheProblem` (a theory),
`EvaluateExternalCommand_Run_UnknownSetOrWriteWithCheck_ExitsTwo`,
`EvaluateExternalCommand_Run_MissingPinsOrModel_ExitsTwo`,
`EvaluateExternalCommand_Run_CacheInRepositoryOutsideIgnoredFolder_ExitsTwo`,
`EvaluateExternalCommand_Run_DefaultAndOutsideCache_AreAccepted`,
`EvaluateExternalCommand_Run_CacheLinkedIntoRepository_ExitsTwo`

The exit code and the text of the output or error stream are checked for each case; a refused cache folder is neither
created nor fetched into. The linked-cache test creates a real directory link outside the repository that points at a
tracked folder in it, through the test helper `Fakes/DirectoryLink.cs` (a symbolic link, or a junction on Windows where
the account has no link privilege); the link and a folder below it are refused and a plain outside folder is accepted.
Where no link can be created the test is skipped with the helper's reason, so a skip is not evidence.

##### Fetch option

**Tests**: `EvaluateExternalCommand_Run_SetSelection_FetchesAndEvaluatesOnlyNeededSources`,
`EvaluateExternalCommand_Run_MalformedData_ExitsTwoWithNoFigures`,
`EvaluateExternalCommand_Run_MalformedBenchPosition_ExitsTwoWithNoFigures` (a theory over four malformed positions)

Selecting one dataset leaves the other source out of the fetches, the cache and the output. A pinned file that is not in
the expected format exits 2, names the file and prints no figure; a benchmark item whose position is not a pair of
numbers exits 2 naming the item and prints nothing. The refusal of tampered caches and bad archives is
verified in the `ExternalSourceCache` unit and at subsystem level.

##### Report

**Test**: `EvaluateExternalCommand_Run_Report_PrintsCountsBaselinesAndIntervalsWithoutDatasetText`

The printed lines are checked for the counts and figures of the fixture, and none of the sentences or labels of the fake
datasets occurs in the output.

##### Single result

**Tests**: `EvaluateExternalCommand_Run_SeedsOption_IsRemovedAndNoSeedLinesArePrinted`,
`EvaluateExternalCommand_Run_ExternalContent_ChangesOnlyTheFigures`

The removed option is given and the command exits 2 naming it as an unknown option; a normal run prints no line that
mentions a seed. The same command is run over two rigs whose fake external datasets have other sentences and the
opposite labels: the model hash printed is the same and the accuracy lines differ. The model under test is the one
trained from the fixture data, which the external content never reaches; the test shows that the printed model identity
does not move with the external content, not that no code path could read it (the corpus loader opens only the training,
development and inventory files).

##### Write and check

**Tests**: `EvaluateExternalCommand_Run_WriteTwice_ProducesIdenticalFiles`,
`EvaluateExternalCommand_Run_CheckStaleOrMissingRecord_ExitsOneNamingFile`

Two writes give identical bytes and exactly the six record files; the check of the written record exits 0; after a
record file is edited or removed the check exits 1 and names that file, and a missing record names all six files.

##### Experiment guard

**Tests**: `EvaluateExternalCommand_Run_WriteOfAnExperiment_ExitsTwoAndLeavesTheCommittedFolderAlone`,
`EvaluateExternalCommand_Run_CommittedRun_WritesTheCommittedExternalFolder`,
`EvaluateExternalCommand_Run_ModelFileOfAnotherOrigin_EvaluatesWithTheCodeSettings`

The first test runs the rig (a model folder and fake pins that are not the committed ones) with `--write` and no record
folder, with a record folder spelled through a `..` segment to the committed one and with a scratch record folder. The
second trains a fixture into its committed locations, copies the fake pins to the committed place and runs the committed
`--write` and `--check`, and the refused parent folder. The third copies the model to a folder of its own and
evaluates it.
