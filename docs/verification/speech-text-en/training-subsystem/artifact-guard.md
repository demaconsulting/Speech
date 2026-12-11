### ArtifactGuard Verification

#### Verification Approach

`CommittedArtifacts` and `RunScope` are verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/ArtifactGuardTests.cs` and
`.../WriteDestinationTests.cs`. The unit has no file input beyond path resolution, so the tests derive the committed
locations from a data folder that need not exist, call the methods directly and, for the link case, create a real
directory link in a temporary folder through the test helper `Fakes/DirectoryLink.cs`. The decision table of the rule is
one theory over every combination of what a run writes (nothing, scratch files, all the committed files, some of them,
committed and scratch files, the evaluation folder and the external folder inside it, the committed folder of the other
kind, a subfolder of the committed folder, a place inside the repository that is none of them), whether an input is not
the committed one and whether the command has a committed run. The destination rule has a theory over every kind of
write and every kind of place (`CommittedArtifacts_MayWrite_EveryKindAndPlace_FollowsTheOneRule`), and
`WriteDestinationTests` runs it through every command that writes (`train`, `train-prior`, `train-prior --prior`,
`evaluate`, `evaluate-external`, `check-data`) over about twenty places inside the repository, in each spelling, with a
snapshot of every file and folder of the repository folder and its scratch folder before and after. A table in that
class lists the commands and the kinds of destination (the test fails when a kind has no row) and the write calls of the
trainer's sources (it reads the sources, and fails when a file has more or fewer calls than audited). The commands that
use the rule are also verified with their own units (*TrainCommand*, *TrainPriorCommand*, *EvaluateCommand*,
*EvaluateExternalCommand* and *CheckDataCommand* verification), each with the repository-layout fixture and the
before-and-after hashes of the committed files. Nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test derives its own paths; the link test builds and deletes its own temporary folders; the
  fixtures keep their scratch folders beside the repository folder, never inside it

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
  the committed destination) is the same path exactly when the file system says so: the test creates a real file and
  takes the expectation from `File.Exists` of the other spelling, which does not use the code under test, so it asserts
  "same" on a case-insensitive file system (Windows, macOS by default) and "different" on a case-sensitive one (Linux by
  default) and is never skipped. The file-system probe (`PathCase.ProbeFolder`) agrees with the same `File.Exists`
  answer, leaves no file behind and declines to answer (`null`, which the guard reads as "may be the same") for a folder
  that is not there. A link to the trainer folder makes the record and the prior of the link the committed ones and a
  file of the link that is not committed stays not committed; a scratch folder that links into the repository is inside
  it, one that links outside is not (skipped, with the helper's reason, where no link can be created). The committed
  destination of a kind is exactly the model, the record, the prior, the evaluation record folder or the external record
  folder of that kind in any spelling, and a file or folder inside it, a parent of it, the destination of another kind,
  a folder whose name only begins like it and a data folder that is not `data/text-en` are not; the leakage report has
  none.
- **Write destination**: the working tree root is the nearest folder with a `.git` entry (a folder, or the file of a
  worktree), from a start that need not exist, through links; with none above a `data/text-en` layout the repository
  folder is the tree, with none above another data folder there is none and the four committed folders still count as
  inside. A path is in the repository when it is inside the tree or holds it, also when the folder does not exist yet
  and when it is spelled with `..`, and a folder beside the repository whose name only begins like it is not. The
  theory over six kinds and twelve places allows exactly the committed destination of the kind and a place entirely
  outside the repository, and refuses a subfolder of the committed destination, a parent of it, the destination of the
  other kind, the data folder, a subfolder of the model folder, a new folder and the repository root. A cache folder
  may be the ignored external folder (or a folder in it) or outside, and is refused with `cache folder must be` for the
  data folder, a folder in it, another folder of the repository, the repository and its parent. Through the commands,
  every place of `WriteDestinationTests` (a data folder in four spellings, a subfolder of the model folder, a new
  folder, `docs`, `docs/evaluation`, subfolders of the evaluation record and of the external record, a subfolder of the
  trainer folder, the repository root, the committed folder of the other kinds, the parent of the repository for the
  record folders, and a scratch folder that is a link into the repository) is refused with exit code 2 and
  `is inside the repository` (or, for the leakage report inside the data folder, the older `outside the data folder`),
  and the snapshot of the repository folder and its scratch folder is unchanged, so nothing was written, created or
  deleted; an obsolete `seeds.tsv` in a refused folder is still there. A model folder, a prior file and a record
  folder outside the repository work in the absolute, relative, `..` and trailing-separator spellings, and the
  committed files do not change. The enumeration tests fail for a kind of destination without a command row and for a
  trainer source with another number of write calls than the audited table.
- **Rule**: for all combinations the outcome is as stated: nothing committed written is allowed whatever the
  inputs; all the committed files written with no input other than the committed one is allowed; with such an input the
  refusal contains `make this run an experiment`; a committed file written together with a scratch file with no such
  input is refused with `never a mixture`; a command without a committed run is refused with `never writes one` for
  every committed write; a destination inside the repository that is not the committed one is refused with
  `is inside the repository` whatever the inputs and whether the command has a committed run; each refusal is an
  `InvalidDataException` that starts with the command name, `IsExperiment` and
  `ExperimentInputs` report the inputs. The refusal names only the inputs that are not committed (not the committed
  ones), the committed folder and the advice to use a scratch folder; an alias of a committed path is refused like the
  path; a null command or committed set throws `ArgumentNullException`.
- **Prior classification**: `PriorInput` makes the run an experiment exactly when the prior is not the committed one (an
  alias of the committed prior is committed; a prior that cannot be told is not). `PriorOutput` over twenty-one
  combinations: in the committed run the committed prior (also an alias, also not named) is allowed and the model,
  record, a data file or an evaluation record file, and a scratch file, are refused with `is not the committed prior`
  and the advice for `--model-dir`; in a scratch run the committed prior (also an alias) is refused with
  `is the committed prior`, the model, the record, a data file, an evaluation record file and a file of a new folder of
  the repository are refused with `is inside the repository`, a file of its own outside the repository is allowed (named
  or not), and the model or the record of the run (also through a `..` segment) is refused with
  `also the model or the record`.

#### Test Scenarios

##### Committed locations

**Tests**: `CommittedArtifacts_Of_DataFolder_DerivesTheCommittedLocations`,
`CommittedArtifacts_RequireLayout_OtherFolder_ThrowsNamingTheCommandAndTheOption`

##### Path comparison

**Tests**: `CommittedArtifacts_SamePath_AnySpellingOfOnePath_IsTheSame`,
`CommittedArtifacts_SamePath_OtherCase_IsTheSameExactlyWhenTheFileSystemSaysSo`,
`CommittedArtifacts_IsCommittedDestination_LinkToCommittedFolder_IsCommitted`,
`CommittedArtifacts_IsCommittedDestination_ExactlyTheDestinationOfTheKind_OnlyThat`; the file-system probe itself is
verified by `LeakageChecker_IsInside_OtherCase_FollowsTheFileSystemOfTheFolder` (see *LeakageChecker* verification)

##### Write destination

**Tests**: `CommittedArtifacts_FindRepositoryRoot_NearestGitEntry_IsTheWorkingTree`,
`CommittedArtifacts_IsInRepository_WorkingTreeAndItsParents_AreInsideAndOtherPlacesAreNot`,
`CommittedArtifacts_IsInRepository_NoWorkingTree_TheCommittedFoldersAreStillInside`,
`CommittedArtifacts_MayWrite_EveryKindAndPlace_FollowsTheOneRule`,
`CommittedArtifacts_RequireCacheFolder_IgnoredFolderOrOutside_OnlyThose`,
`WriteDestination_EveryKindOfDestination_IsTakenByACommandOfTheTable`,
`WriteDestination_WriteCallsInTheTrainerSources_AreTheAuditedOnes`,
`WriteDestination_InsideTheRepositoryAndNotCommitted_IsRefusedAndNothingIsWritten` (a theory over the six commands),
`WriteDestination_CommittedDestinationOfAnotherKind_IsRefusedAndNothingIsWritten`,
`WriteDestination_OutsideTheRepository_ModelFolderAndPriorAreWritten` (a theory over four spellings),
`WriteDestination_OutsideTheRepository_EvaluationRecordIsWritten`,
`WriteDestination_RefusedFolderWithObsoleteFile_IsNotCleanedUp`

##### Rule

**Tests**: `RunScope_Authorize_EveryCombination_FollowsTheRule` (a theory over the combinations),
`RunScope_Authorize_Experiment_NamesTheInputsAndTheCommittedFiles`,
`RunScope_Authorize_AliasOfACommittedPath_IsRefusedForAnExperiment`

The theory builds the scope for each combination and compares the outcome and the message with the expected one; the
second test gives three inputs, one of them committed, and checks that the refusal names the two that are not.

##### Prior classification

**Tests**: `RunScope_PriorInput_OtherThanTheCommittedPrior_IsAnExperimentInput`,
`RunScope_PriorOutput_EveryCombination_FollowsTheRule` (a theory over twenty-one combinations); the commands are
verified end to end in *TrainPriorCommand* verification.
