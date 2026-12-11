### TrainPriorCommand Verification

#### Verification Approach

`TrainPriorCommand` and the `Program` entry glue that dispatches to it are verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/TrainPriorCommandTests.cs`. The tests call the
command as a function, with the real units, with string writers for the standard output and error. The command-line
tests use the small trainable data folder of the training fixture (`Fakes/TrainingFixture.cs`) through the command
harness; the tests that need a prior with weights use the grouped corpus (`Fakes/GroupedCorpusFixture.cs`), a data
folder whose headwords share readings with the same role across several lemmas, because the prior only has weights for
such roles. The expected prior and cross-validation are computed in the test by calling `ConceptPriorTrainer.Fit` and
`ConceptPriorTrainer.CrossValidate` on the same corpus, so the test shows that the command writes and prints exactly
what the fit produces; the layout and the numbers of the fit are verified in the unit documents of those units. Each
test builds and deletes its own temporary folders. Nothing is mocked. The prior file and record that are committed are
verified by the subsystem test `TrainingSubsystem_TrainCheck_CommittedModelAndRecord_AreCurrent` (see *SpeechTextEn
TrainingSubsystem Verification*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test builds and deletes its own temporary base folder, data folder and model folder

#### Acceptance Criteria

- **Usage and data errors**: `--help` prints the usage, which names `--lambda-prior` and the held-out-lemma
  cross-validation and none of the headword regularization strengths, and exits 0; an unknown option (`--check`,
  `--bogus` and
  `--lambda-lexical`), `--model-dir` or `--scale` without a value, a non-numeric `--lambda-prior`, a `--lambda-prior`
  without `--model-dir` in two spellings and a zero `--lambda-prior` exit 2 with a message that names the problem and
  create neither the model folder nor the trainer folder; a missing data folder and a training row labeled with a
  reading of another word exit 2 (the second naming the row) and write no prior file.
- **Prior and cross-validation**: on the grouped corpus the command exits 0 and writes a file equal byte for byte to the
  serialization of the prior that `ConceptPriorTrainer.Fit` returns given its provenance (`ConceptPriorTrainer.Record`),
  with at least one weight, whose provenance holds the data hash of the corpus, the recipe, the versions of the build
  and the cross-validation computed in the test; it prints `fitted <n> weights` and `sha256 <hash>` of that prior, the
  data it was fitted on, one `fold` line for each of the five folds, the total as
  `held-out-lemma cross-validation <correct>/<rows>` equal to the computed one, the note that no recorded
  cross-validation is available, and that the next train copies the prior's provenance; it writes no record.
- **Deterministic**: the second run writes the same bytes and prints `the prior file is unchanged`, which the first run
  does not print.
- **Record**: after `train-prior` and `train`, a run with `--lambda-prior 5000 --prune 0` prints the recorded
  cross-validation as `recorded <correct>/<rows>`, a `difference` and `the prior file changes; the model must be
  retrained`, leaves the parsed training, inputs and result of the record equal to what they were, gives a prior block
  with another hash, the prior regularization 5000 and the prune threshold 0, and makes `train --check` exit 1 with
  `concept prior changed`. After `train-prior` and `train` the prior block equals the prior file's own description
  (hash, weight count, scale, temperature and provenance), the data hash of the corpus and the cross-validation computed
  in the test, the result names the same number of
  prior weights, the output of `train` names them and the check exits 0 with `OK`. On unchanged inputs `train-prior`
  leaves the record text byte for byte as it was and the check stays current. After rows are added, `train-prior` writes
  the new data hash into the prior file and nothing else changes.
- **Frozen prior**: after one headword's training row is changed and `train` is run again, the prior file has the same
  bytes, the model file has other bytes and the record holds the same prior hash; after rows are added and `train` is
  run again the prior file and the prior block keep their bytes and values (see *TrainCommand Verification*).
- **Experiment guard**: `train-prior --prior P` for another file `P` and no `--model-dir`, and an override with the
  committed trainer folder as `--model-dir`, exit 2 and leave the committed prior and record as they were; the committed
  trainer folder as `--model-dir` without an override is the committed run and leaves the files unchanged; a data folder
  that is not `data/text-en` without `--model-dir` exits 2 (see *TrainCommand Verification*, whose tests run both
  commands). `--prior` is an output: without `--model-dir`, naming the model, the record, a pin, a data file, the data
  `README.md`, an evaluation or external record file or a trainer source file (as written, relative, through a `..`
  segment and in another letter case) exits 2 with `is not the committed prior` and changes no file; the committed prior
  spelled relative, through `..` or in another case is the committed run; with `--model-dir`, the same files and the
  committed prior exit 2 with `committed file or lies in a folder that holds committed files`, naming the model or the
  record of the scratch folder exits 2 with `also the model or the record` and creates neither, a prior of its own
  works, and `train --prior` naming the committed prior (an input) works in a scratch folder.
- **Empty option**: after a fitted prior and a trained model, `train-prior --empty` exits 0, prints
  `the explicit empty prior (--empty), not fitted 0 weights` and the cross-validation of the tie rule computed in the
  test, writes a file that loads with 0 weights, makes `train --check` exit 1 (the prior is stale); `train` then exits 0
  and names `0 prior weights`, the record has a prior block and a result with 0 weights and the tie-rule
  cross-validation, and the check exits 0 with `OK`.
- **Dispatch**: `train-prior --help` through the program exits 0 and prints the usage of the command, and an unknown
  command exits 2 with a usage that lists `train-prior`.

#### Test Scenarios

##### Usage and data errors

**Tests**: `TrainPriorCommand_Run_Help_PrintsUsageAndExitsZero`,
`TrainPriorCommand_Run_BadCommandLine_ExitsTwoNamingTheProblemAndWritesNothing` (a theory over nine command lines),
`TrainPriorCommand_Run_MissingDataOrDataError_ExitsTwo`

Each command line is run and the exit code, the stream and the message are checked; for the misuse cases the model
folder and the trainer folder are checked not to exist. The data error is a training row of the fixture relabeled with a
reading of another word.

##### Writing the prior and the cross-validation

**Tests**: `TrainPriorCommand_Run_GroupedCorpus_WritesThePriorAndPrintsTheCrossValidation`,
`TrainPriorCommand_Run_Twice_GivesTheSameFileAndSaysUnchanged`

The expected prior and cross-validation are computed from the corpus before the command runs; the file bytes and the
printed lines are compared with them. The command is run twice into the same folder and the two files are compared.

##### Recording the prior block

**Tests**: `TrainPriorCommand_Run_WithRecord_PrintsTheDifferenceAndRecordsThePriorBlockOnly`,
`TrainPriorCommand_Run_ThenTrain_RecordsTheBlockOfThePriorFile`,
`TrainPriorCommand_Run_AfterRowsAdded_RecordsTheNewDataInThePriorOnly`

The parsed record before and after the second `train-prior` run is compared section by section, so a rewrite of anything
but the prior block fails the test; the check of the folder is run after it. The test that trains after `train-prior`
compares the block with the prior file loaded from disk and with the cross-validation computed in the test. The
no-change case is the test `TrainCommand_Run_CheckAfterTrainPriorWithSameInputs_StaysCurrent` of the *TrainCommand*
unit, which compares the record text before and after. A training row is added and `train-prior` run again: the data
hash in the prior file is the new corpus's and differs from the earlier one.

##### Experiment guard

**Tests**: `TrainCommand_Run_OtherPriorWithoutModelDirectory_ExitsTwoAndLeavesTheCommittedFilesAlone` (the
`train-prior` case of the theory), `TrainCommand_Run_TrainPriorInCommittedFolders_FollowsTheRule`,
`TrainCommand_Run_TrainPriorOutputNamesAnotherArtifactWithoutModelDirectory_ExitsTwoAndLeavesEveryFileAlone`,
`TrainCommand_Run_TrainPriorOutputNamesAnotherArtifactWithModelDirectory_ExitsTwoAndLeavesEveryFileAlone`,
`TrainCommand_Run_DataFolderThatIsNotDataTextEn_ExitsTwoSayingToUseModelDir`

These tests live with the *TrainCommand* tests because they share the repository-layout fixture; each runs `train-prior`
against committed files and compares their hashes before and after.

##### Empty option

**Test**: `TrainPriorCommand_Run_Empty_WritesAPriorWithoutWeightsAndTrainsWithIt`

The fixture is trained with a fitted prior, then `--empty` replaces the prior file; the check of the folder is stale
until the model is trained again, after which the record and the check are examined.

##### Frozen prior

**Test**: `TrainPriorCommand_Train_AfterRowEdit_DoesNotChangeThePriorFile`

One training row of the `lead` headword is replaced and the model is trained again with the same prior file; the prior
bytes and the recorded prior hash are compared with their earlier values. That only that headword's weights move is
verified in the *HeteronymTrainer* unit, which fits each group from its own rows and the prior alone.

##### Dispatch

**Test**: `TrainPriorCommand_Program_DispatchesTrainPrior`

The program entry point is called with `train-prior --help` and with an unknown command name, and the output and exit
codes are compared.
