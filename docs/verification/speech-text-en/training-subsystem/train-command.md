### TrainCommand Verification

#### Verification Approach

`TrainCommand` and the `Program` entry glue that dispatches to it are verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/TrainCommandTests.cs`. The tests call the command as
a function through the command harness, with the real units, over the small trainable data folder of the training
fixture, with string writers for the standard output and error and a temporary model folder, so that no test depends on
the real data folder, the working directory of the test process or the committed locations. The frozen prior comes from
the real `train-prior` command, which the harness runs into the model folder before training. Each staleness case
changes exactly one thing in a trained model folder (a training row, one recorded value, the tagger version in the
record, the prior file, the model file, the record) and checks the exit code and the line that names the cause. Nothing
is mocked. The check of the real committed model, record and prior is not a unit test: it is the subsystem test
`TrainingSubsystem_TrainCheck_CommittedModelAndRecord_AreCurrent` (see *SpeechTextEn TrainingSubsystem Verification*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test builds and deletes its own temporary base folder, data folder and model folder

#### Acceptance Criteria

- **Usage and data errors**: `--help` prints the usage (which names the recipe overrides, `--prior` and `train-prior`)
  and exits 0; an unknown option (a name that is no setting of the recipe, and the prior's own `--lambda-prior`),
  `--model-dir`, `--prior` or an override without a value, a value that is not a number or is negative, an out-of-range
  value, a data folder that does not exist, an override without `--model-dir` and one combined with `--check` exit 2
  with a message on the error stream that names the problem and write nothing (not the model folder, not the committed
  locations); a label that is not a candidate exits 2 naming the row when checking.
- **Prior file as input**: training without a prior file exits 2 with a message that names the concept prior file and
  says `train-prior`, and writes no model; a file that is not a prior exits 2 naming the concept prior, and a prior that
  names another concept catalog exits 2 with `different concept catalog`; with `--prior` naming a file elsewhere, that
  file is the input and no prior file appears in the model folder, and the record holds its hash.
- **Recipe overrides**: with the culture set to German, `--prune 0`, `--lambda-lexical=0.75`, `natural-weight=2`,
  `--max-iterations 1500` and `tolerance=1e-5` exit 0, print `lexical 0.75`, are all recorded as the recipe (the
  settings not overridden keep the code's values), and the check of that folder exits 1 with `training settings differ
  from the recipe in the code`.
- **Prior fitted with the recipe**: in a trained folder whose prior was fitted again with `train-prior`, a training with
  `--prune 0` (the exact case: the prior says 30), `--natural-weight 3`, `--prune 0 --natural-weight 3` or `--scale 32`,
  and a plain training after `train-prior --lambda-prior 5` or `train-prior --prune 0`, each exit 2 with an error that
  contains the difference (`--prune 30 (the recipe has 0)`, `--natural-weight 2 (the recipe has 3)`, `run train-prior
  again`, `prior regularization 5 (the recipe has 10`, `--prune 0 (the recipe has 30)`) and `train-prior`, print no
  `train: wrote` line, and leave the model, the record and the prior file byte for byte as they were; the same refusal
  holds in a fresh model folder that has only the prior (no record to compare with) and in one whose record and model
  were deleted; after `train-prior` with `--prune 0`, `--natural-weight 3`, `--scale 32` or all three, the training with
  the same overrides exits 0 with no error, and the written record's prior block equals the prior file's own
  description and has the same prune threshold, natural weight and prior strength as its recipe.
- **Experiment guard (committed run or experiment)**: after a committed run (`train-prior` then `train` without
  `--model-dir`) the committed model, record and prior exist and `train --check` is current; `--prior` naming the
  committed prior through a path with a `..` segment is still the committed run (exit 0). `train --prior P` and
  `train-prior --prior P` with a prior `P` made elsewhere with another recipe and no `--model-dir` exit 2 with
  `--model-dir` in the message and leave the committed model, record and prior byte for byte as they were, while the
  same commands with `--model-dir` exit 0; a copy of the committed prior under another name is another prior and is
  refused (`--prior <path>` named in the message). `train --model-dir` naming the committed trainer folder (also as
  `tools/x/../...` or with `./` and a trailing separator) exits 2 with `never a mixture`, and naming the model folder
  (also with a `..` segment) exits 2 with `make this run an experiment`, writing nothing, not even a stray file in
  either folder. `train-prior --model-dir` naming the trainer folder is the committed run (exit 0, files unchanged) and
  with `--prune 0` or `--lambda-prior 5` exits 2 with `make this run an experiment`. A data folder that is not a
  `data/text-en` folder, for `train`, `train --check` and `train-prior` without `--model-dir`, exits 2 naming
  `data/text-en` and `--model-dir`, and neither `src` nor `tools` is created.
- **Writes model and record**: training the fixture exits 0 and writes a model the runtime loads and a record that
  parses to the code's recipe, with the same weight count as the model, trainer version 3, one group and no group not
  converged, the concept version and hash of the embedded catalog, the hash of the prior file and a prior block equal to
  the prior file's description (the data hash of the prior and of the headwords are the same here, and the output says
  so); with a record whose
  gate thresholds were edited by hand, the check exits 1 with `evaluation and gate settings differ from the code's`, and
  training again writes the code's evaluation and gate settings.
- **Report**: the output holds `image sha256` followed by the image hash of the record, `1 headword groups fitted (0 not
  converged)`, the line about the concept prior and the line that names the data of the prior and of the headwords.
- **Size budget**: a compressed size equal to 1,000,000 bytes (the constant `TrainCommand.ModelSizeBudgetBytes`) is
  accepted, one byte more throws an `InvalidDataException` naming both numbers and saying nothing was written (which
  `Run` reports as exit code 2), and the committed model file is within the budget.
- **Check**: a fresh model passes the check with `OK`, and so does a model file that holds the same model with an
  uncompressed payload; a changed training row exits 1 with `STALE: the training data changed`, and in the record a
  changed scale or natural weight with `training settings differ from the recipe in the code`, another tagger version
  with `tagger changed`, another concept hash or version with `concept catalog changed`, another trainer version with
  `feature set, inventory or trainer version changed`, another model format version with `model binary format changed`
  (and, because the model header is compared with the record, `committed model file's header declares binary format
  version 2, but the record says 1`), another prior regularization with
  `prior block differs from the concept prior file in lambda` and another feature stream hash with
  `feature stream changed`; a model file
  with other weights exits 1 with `committed model file differs`, a corrupt one with `not a valid model` and a missing
  one with `is missing`; a record that is not valid exits 1 with `not valid`, a record of schema 2 with
  `unsupported schema` and a missing record exits 1 naming the record; a record with an added property, a repeated
  property, CRLF line ends, a byte order mark, compact layout or an extra blank line exits 1 with `STALE: the training
  record is not`.
- **Prior file in the check**: a prior file edited after the record was written exits 1 with `concept prior changed` and
  `record's prior block differs from the concept prior file in sha256, weightCount`; each field of the prior block of a
  trained folder edited alone exits 1 naming the field (`differs from the concept prior file in sha256`, `weightCount`,
  `scale`, `temperature`, `conceptsVersion`, `taggerVersion`, `featureSetVersion`, `trainerVersion`, `lambda`,
  `pruneThreshold`, `naturalWeight`, `dataSha256`, `lemmaCvCorrect, lemmaCvBp` and `lemmaCvRows, lemmaCvBp` with the
  basis points kept consistent), and an edit that makes the block inconsistent with itself (`lemmaCvBp` alone,
  `lemmaCvCorrect` alone or above the rows) makes the record not valid; a garbage prior file exits 1 with
  `concept prior is not usable`, one of another catalog with `different concept catalog`, one of the previous file
  version (no provenance) with `file version '1', not 2` and a missing one with `was not found`, always exit 1 and not 2
  (training with the old file exits 2 with the same text and `train-prior`); running `train-prior` again on unchanged
  data leaves the record byte for byte as it was and the check passes.
- **Rows added while the prior is frozen (the normal maintenance case)**: after rows are appended to `train.tsv` the
  check exits 1 with `the training data changed` and does not name the prior block; training exits 0 and leaves the
  prior file's bytes and the record's prior block exactly as they were (the block still says the prior was fitted on the
  old data), the record's `inputs.dataSha256` is the new data and differs from the prior's, the output says
  `the prior was fitted on data X; the headwords are fitted on data Y`, and the check is then current and says the
  frozen prior was fitted on other data and its evidence is not recomputed. A record whose prior block was edited to
  claim the current data (`dataSha256` relabeled) exits 1 with `differs from the concept prior file in dataSha256`. When
  the data and the versions are those the prior was fitted from, the check recomputes the cross-validation: a prior file
  and a record that both carry a consistently edited cross-validation exit 1 with
  `held-out-lemma cross-validation differs from the recomputed one` and without `differs from the concept prior file`.

#### Test Scenarios

##### Usage and data errors

**Tests**: `TrainCommand_Run_Help_PrintsUsageAndExitsZero`, `TrainCommand_Run_BadCommandLine_ExitsTwoNamingTheProblem`
(a theory over an unknown option, names that are no setting of the recipe, the prior's regularization, options without a
value, a non-numeric and a negative value), `TrainCommand_Run_ExperimentOptionMisuse_ExitsTwoAndWritesNothing` (a theory
over out-of-range values, an override without a model folder in two spellings and each combined with the check),
`TrainCommand_Run_MissingDataFolder_ExitsTwo`, `TrainCommand_Run_CheckWithDataError_ExitsTwo`

Each command line is run and the exit code, the stream and the message are checked; for the misuse cases the model
folder and the folders of the committed locations are checked not to exist. A training row is relabeled with a reading
of another word after a model was trained, and the check exits 2 with the row identifier on the error stream; training
with such a row is verified by the subsystem test `TrainingSubsystem_Train_LabelNotACandidate_ExitsTwoNamingTheRow`.

##### Prior file as input

**Tests**: `TrainCommand_Run_NoPriorFile_ExitsTwoSayingToRunTrainPrior`,
`TrainCommand_Run_UnusablePriorFile_ExitsTwoNamingTheProblem`, `TrainCommand_Run_ExplicitPriorFile_IsTheInput`

The training runs against a fixture model folder without a prior file, with a file of text that is not a prior, and
with a real prior whose catalog hash was replaced by zeros. The explicit-file test has `train-prior` write the file to
another folder and trains with `--prior` naming it.

##### Recipe overrides

**Test**: `TrainCommand_Run_Overrides_AreRecordedWithTheInvariantCultureAndCheckNamesTheRecipe`

The current culture is set to `de-DE` (and restored in a `finally` block) while the five overrides are given in three
spellings (the prune threshold is first given to `train-prior`, so the prior was fitted with it); the record is parsed
and compared field by field, and the check of the folder is run.

##### Prior fitted with the recipe

**Tests**: `TrainCommand_Run_PriorFittedWithOtherSettings_ExitsTwoAndWritesNothing` (a theory over six cases),
`TrainCommand_Run_FreshModelFolderWithOtherRecipeThanThePrior_ExitsTwoAndWritesNothing` (a theory over four cases: a
folder with only the prior, and one whose record and model were deleted, each with `--prune 0` and
`--natural-weight 3`), `TrainCommand_Run_PriorFittedWithTheSameOverrides_Trains` (a theory over four cases); the unit
rule that names the differences is verified with `PriorProvenance` (see *ConceptPriorTrainer Verification*)

The fixture is trained (so a record exists), then `train-prior` runs again with the arguments of the case, which updates
the block of the record, and the training under test runs; for the refusals the three files are read before and after
and compared. The fixture is the one the other train tests use, whose prior has no weight, so the cases prove that the
recipe fields of the prior's provenance are compared (a prior without weights is held to the scale like any other). In
the fresh-folder cases no record exists, so only the prior file can attest the recipe.

##### Experiment guard

**Tests**: `TrainCommand_Run_CommittedRun_WritesTheCommittedFilesAndCheckIsCurrent`,
`TrainCommand_Run_OtherPriorWithoutModelDirectory_ExitsTwoAndLeavesTheCommittedFilesAlone` (a theory over `train` and
`train-prior`), `TrainCommand_Run_PriorNamedByAnotherPathWithTheSameBytes_IsAnExperimentInput`,
`TrainCommand_Run_ModelDirectoryIsACommittedFolder_ExitsTwoAndWritesNothing` (a theory over five spellings of the two
committed folders), `TrainCommand_Run_TrainPriorInCommittedFolders_FollowsTheRule`,
`TrainCommand_Run_DataFolderThatIsNotDataTextEn_ExitsTwoSayingToUseModelDir`

The fixture is laid out like a repository (`data/text-en` under a base folder), so the committed locations exist inside
the base folder. A committed run writes them; each refused run is made after it and the SHA-256 of the committed model,
record and prior is compared before and after, and the listings of the trainer and model folders are compared to show
that no stray file was written. The other prior is made by `train-prior --model-dir` with `--prune 0`.

##### Rows added while the prior is frozen

**Tests**: `TrainCommand_Run_RowsAddedWhileThePriorIsFrozen_TrainSucceedsAndTheRecordStatesBothDataHashes`,
`TrainPriorCommand_Train_AfterRowsAdded_KeepsThePriorAndItsProvenanceAndRecordsBothDataHashes`,
`TrainCommand_Run_CheckRecordRelabelingThePriorAsFittedOnTheNewData_ExitsOne`,
`TrainPriorCommand_Check_PriorFileEvidenceEditedOnTheSameData_ExitsOneNamingTheCrossValidation`,
`TrainPriorCommand_Run_AfterRowsAdded_RecordsTheNewDataInThePriorOnly`

Two rows are appended to the training file of a trained folder (the committed locations of the fixture, and the grouped
fixture); the check, the training and the check again are run and the prior file's bytes, the prior block and the two
data hashes are compared. The record's prior block is then edited to name the current data and the check is run. The
evidence test writes a prior file and a record that agree with each other and carry another cross-validation than the
data gives, so only the recomputation can find it. The last test runs `train-prior` again after the rows were added and
shows the new data hash in the prior file, which is the one way a prior's provenance changes.

##### Old prior format

**Test**: `TrainCommand_Run_PriorFileOfTheOldFormat_IsRefusedAskingForTrainPrior`

The prior file of a trained folder is rewritten in the layout of file version 1 (four metadata lines); training exits 2
and the check exits 1, both naming the version and `train-prior`.

##### Writing the model and the record

**Tests**: `TrainCommand_Run_Fixture_WritesLoadableModelAndRecord`,
`TrainCommand_Run_ExistingRecord_WritesTheCodeEvaluationSettingsAndCheckReportsDrift`

The written model is loaded by the runtime's loader and the record parsed; their counts agree and the output reports
the image hash, the groups fitted and the prior. The gate thresholds of the record are replaced by one threshold of
5,000 basis points; the check exits 1 naming the difference, and after training again the parsed record equals the
code's settings.

##### Check

**Tests**: `TrainCommand_Run_CheckRecompressedButEqualModel_ExitsZero`,
`TrainCommand_Run_CheckAfterInputOrRecordChanged_ExitsOneNamingTheCause` (a theory over a training row and ten values
of the record: the scale, the natural weight, the tagger version, the concept hash, the concept version, the trainer
version, the model format version twice, the prior's regularization and the feature stream hash),
`TrainCommand_Run_CheckAfterModelFileReplaced_ExitsOneNamingTheModelFile`,
`TrainCommand_Run_CheckMissingOrInvalidRecord_ExitsOne`,
`TrainCommand_Run_CheckWithNotCanonicalRecord_ExitsOne` (a theory over six defects of the committed record's bytes),
`TrainCommand_Run_CheckAfterModelHeaderFormatVersionChanged_ExitsOneNamingTheFormat` (the version byte in the model
header is changed, which the model reader refuses as an unsupported format version)

A freshly trained model passes, and so does a model file replaced by the uncompressed image of the same model. Each
cause is introduced into a trained model folder and the check is run; the exit code is 1 and the output contains the
line listed in the acceptance criteria. The tagger version and the other values are changed in the record, not in the
tagger or the catalog, so the tests show that the check compares the recorded value with the running one. The model file
is replaced by an empty model, then by three bytes, then deleted. The record is replaced by broken text, by a record of
the previous schema and then deleted, and the bytes of a valid record are changed without changing its values.

##### Size budget

**Tests**: `TrainCommand_CheckSizeBudget_BoundaryOfTheBudget_AcceptsTheBudgetAndRefusesOneByteMore` (and, for the
committed file, the subsystem test `TrainingSubsystem_CommittedModel_IsWithinTheSizeBudget`)

The check is called with 0, with the budget and with the budget plus one; the first two return and the last throws an
`InvalidDataException` whose message holds both numbers and `nothing was written`. A model over the budget cannot be
trained from the small fixture, so the refusal in `train` is the call of this method before the files are written.

##### Prior file in the check

**Tests**: `TrainCommand_Run_CheckAfterPriorFileChanged_ExitsOneNamingThePrior`,
`TrainCommand_Run_CheckWithMissingOrUnusablePrior_ExitsOneNamingThePrior`,
`TrainCommand_Run_CheckAfterTrainPriorWithSameInputs_StaysCurrent`,
`TrainPriorCommand_Check_PriorBlockFieldEdited_ExitsOneNamingTheField` (a theory over seventeen edits of the prior block
of the grouped fixture, which scores rows in the cross-validation)

The prior file of a trained folder is changed by appending a valid weight, and its scale metadata line is changed
separately to 65 (valid for the file format, but another scale than the recipe's: stale with `stored with scale 65`),
replaced by garbage, by
a file with another catalog hash and deleted. The next test runs `train-prior` on the unchanged fixture and compares the
record text before and after, then the check. Each field of the prior block is edited alone in a current record (the
hash, the weight count, the scale, the temperature, each of the eleven fields of the provenance, each cross-validation
count with the basis points kept consistent, and three inconsistent edits) and the check is run.
