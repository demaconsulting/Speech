### ArtifactGuard Verification

#### Verification Approach

`CommittedArtifacts` and `RunScope` are verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/ArtifactGuardTests.cs`. The unit has no file input
beyond path resolution, so the tests derive the committed locations from a data folder that need not exist, call the
methods directly and, for the link case, create a real directory link in a temporary folder through the test helper
`Fakes/DirectoryLink.cs`. The decision table of the rule is one theory over every combination of what a run writes
(nothing, scratch files, all the committed files, some of them, committed and scratch files, the evaluation folder and
the external folder inside it), whether an input is not the committed one and whether the command has a committed run.
The commands that use the rule are verified with their own units (*TrainCommand*, *TrainPriorCommand*,
*EvaluateCommand*, *EvaluateExternalCommand* and *CheckDataCommand* verification), each with the repository-layout
fixture and the before-and-after hashes of the committed files. Nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test derives its own paths; the link test builds and deletes its own temporary folders

#### Acceptance Criteria

- **Committed locations**: the model, record, prior, the two pin files, the evaluation folder and the external folder
  inside it are derived from `<repository>/data/text-en`; the layout flag is true for that name and false for another
  folder, for `data/other` and for `x/text-en`; a null data folder throws `ArgumentNullException`; `RequireLayout`
  accepts the layout and refuses another folder with a message that names the command, `data/text-en` and the option to
  use.
- **Path comparison**: the same path, a path with a `..` segment, a path through another folder and back, a relative
  path, a trailing separator and a `.` segment are the same path; a different file, the folder of a file, a file below a
  file and a file name with a suffix are not; null arguments throw. Another letter case of a path (of the file name, of
  a folder in the path, of a file or folder that does not exist yet, of the whole path, and of the evaluation folder for
  `Contains`) is the same path exactly when the file system says so: the test creates a real file and takes the
  expectation from `File.Exists` of the other spelling, which does not use the code under test, so it asserts "same" on
  a case-insensitive file system (Windows, macOS by default) and "different" on a case-sensitive one (Linux by default)
  and is never skipped. The file-system probe (`PathCase.ProbeFolder`) agrees with the same `File.Exists` answer, leaves
  no file behind and declines to answer (`null`, which the guard reads as "may be the same") for a folder that is not
  there. A link to the trainer folder makes the record and the prior of the link the committed ones and a file of the
  link that is not committed stays not committed (skipped, with the helper's reason, where no link can be created).
  `Contains` is true for the model, record, prior, both pins, the evaluation folder, a file in it, the external folder
  and a file in it (also through a `..` segment), and false for another file of the trainer folder, the trainer folder
  itself, a data file, a folder whose name only begins like the evaluation folder's, a sibling of it and a scratch path.
- **Rule**: for all eighteen combinations the outcome is as stated: nothing committed written is allowed whatever the
  inputs; all the committed files written with no input other than the committed one is allowed; with such an input the
  refusal contains `make this run an experiment`; a committed file written together with a scratch file with no such
  input is refused with `never a mixture`; a command without a committed run is refused with `never writes one` for
  every committed write; each refusal is an `InvalidDataException` that starts with the command name, `IsExperiment` and
  `ExperimentInputs` report the inputs. The refusal names only the inputs that are not committed (not the committed
  ones), the committed folder and the advice to use a scratch folder; an alias of a committed path is refused like the
  path; a null command or committed set throws `ArgumentNullException`.
- **Prior classification**: `IsCommittedOrInCommittedFolder` is true for the committed artifacts and for the trainer
  source, an other file of the model folder, a data file, `README.md`, `MANIFEST.tsv` and a file of the external record
  folder, and false for a scratch path and a folder whose name only begins like the data folder's; there are four
  committed folders. `PriorInput` makes the run an experiment exactly when the prior is not the committed one (an alias
  of the committed prior is committed; a prior that cannot be told is not). `PriorOutput` over eighteen combinations: in
  the committed run the committed prior (also an alias, also not named) is allowed and the model, record, a data file or
  an evaluation record file, and a scratch file, are refused with `is not the committed prior` and the advice for
  `--model-dir`; in a scratch run the committed prior (also an alias), the model, the record, a data file and an
  evaluation record file are refused with `committed file or lies in a folder`, a file of its own is allowed (named or
  not), and the model or the record of the run (also through a `..` segment) is refused with
  `also the model or the record`.

#### Test Scenarios

##### Committed locations

**Tests**: `CommittedArtifacts_Of_DataFolder_DerivesTheCommittedLocations`,
`CommittedArtifacts_RequireLayout_OtherFolder_ThrowsNamingTheCommandAndTheOption`

##### Path comparison

**Tests**: `CommittedArtifacts_SamePath_AnySpellingOfOnePath_IsTheSame`,
`CommittedArtifacts_SamePath_OtherCase_IsTheSameExactlyWhenTheFileSystemSaysSo`,
`CommittedArtifacts_Contains_LinkToCommittedFolder_IsCommitted`,
`CommittedArtifacts_Contains_CommittedFilesAndTheEvaluationTree_OnlyThose`; the file-system probe itself is verified
by `LeakageChecker_IsInside_OtherCase_FollowsTheFileSystemOfTheFolder` (see *LeakageChecker* verification)

##### Rule

**Tests**: `RunScope_Authorize_EveryCombination_FollowsTheRule` (a theory over eighteen combinations),
`RunScope_Authorize_Experiment_NamesTheInputsAndTheCommittedFiles`,
`RunScope_Authorize_AliasOfACommittedPath_IsRefusedForAnExperiment`

The theory builds the scope for each combination and compares the outcome and the message with the expected one; the
second test gives three inputs, one of them committed, and checks that the refusal names the two that are not.

##### Prior classification

**Tests**: `CommittedArtifacts_IsCommittedOrInCommittedFolder_FilesOfTheCommittedFolders_OnlyThose`,
`RunScope_PriorInput_OtherThanTheCommittedPrior_IsAnExperimentInput`,
`RunScope_PriorOutput_EveryCombination_FollowsTheRule` (a theory over eighteen combinations); the commands are
verified end to end in *TrainPriorCommand* verification.
