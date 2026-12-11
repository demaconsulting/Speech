## TrainingSubsystem Verification

### Verification Approach

The SpeechTextEn TrainingSubsystem is verified through deterministic tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests` that need no network, no hardware and no evaluation corpus. The
subsystem-level tests in `TrainingSubsystemTests.cs` run the real `train-prior`, `train` and `evaluate` commands, with
their real units, the real tagger and the real analyzer, over a small trainable data folder that the fixture
(`Fakes/TrainingFixture.cs`) writes in code into a temporary folder: a reading inventory with two readings of `lead` (a
verb listed first and a noun) and a one-candidate form `wind`, training rows that follow clear phrase patterns, eight
natural development rows, a natural holdout of forty rows (one labeled against its pattern, so the model is wrong there
by design), an independent holdout of twenty-one rows (one whose target lies inside a longer word) and the provenance
table that clusters the natural rows by document. The command harness (`Fakes/CommandHarness.cs`) calls the commands as
functions with string writers, and its `TrainWithPrior` runs `train-prior` and then `train` into one model folder, the
way a maintainer does, so the tests observe only exit codes, written files, the loaded model and the analyzer that uses
it. Each unit is verified in isolation by its own test file (see the unit verification documents); the subsystem tests
verify that the units work together as the requirements state, and the real-data tests of
`HeteronymTrainerRealDataTests` and the quality study tests verify the isolation of the headwords on the committed data.

The identity of a model across operating systems is not asserted by one local run. The test
`TrainingSubsystem_Train_FixtureImage_MatchesPinnedHash` pins the SHA-256 hash of the uncompressed fixture model, and
the build matrix of the continuous-integration pipeline runs it on every supported operating system, so a platform
dependence of the tagger, the feature extractor or the training makes it fail on that system. The compressed bytes of a
model are deliberately never compared, because they depend on the compression library. The same matrix runs the
committed-model tests below, which is the evidence that the committed files are what every supported operating system
produces.

The accuracy of the committed model is not asserted by the fixture tests, whose figures only prove the mechanics. It is
claimed only as far as the committed evaluation record (`docs/evaluation/text-en/README.md`) states it, with the limits
stated there.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline, on every operating system of the matrix
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: every test builds its own temporary data folder and model folder and deletes them afterwards; output
  is captured by string writers
- **Fixtures**: the training fixture and the command harness, defined in the test project
- **Committed files**: two tests, described under *Committed model and record*, run the commands against the committed
  repository files instead of the fixture; they find the repository root above the test binaries and are skipped only
  when it is absent

### Acceptance Criteria

- **Repeatable model** (`Training-RepeatableModel`): training the fixture exits 0 and gives a model that the runtime
  loads, with the inventory version, the feature-set version and the concept catalog identity in its header; training
  twice gives identical uncompressed images, prior files and records, and the uncompressed fixture image has the pinned
  hash; a shuffled or reversed training file gives the same groups and prior weights on the committed data; a fresh
  model passes `train --check`, and a changed training row makes it exit 1 naming the training data; the committed model
  and record are what `train --check` reproduces.
- **Command contract** (`Training-CommandContract`): the entry point dispatches `train`, `train-prior` and `evaluate`
  and reports an unknown command with exit code 2; a label that is not a candidate of its form exits 2 naming the row
  and writes no model; `train` without a prior file exits 2 saying to run `train-prior`; the size budget of the model is
  1,000,000 bytes (a model of exactly that size is accepted, one byte more is refused) and the committed model file is
  within it.
- **Isolated headword fit** (`Training-IsolatedHeadwordFit`): on the fixture and on the committed data, editing the
  training rows of two words changes the stored weights of those words' groups only; a fit that cannot reach its
  tolerance within a tiny iteration limit stops the training and names the groups; every group of the fixture
  converges.
- **Frozen shared layer** (`Training-FrozenSharedLayer`): after the rows of a word are edited the prior file keeps its
  bytes; after rows are added the prior file and the record's prior block keep their bytes and values while the
  record's data hash of the headwords changes, and the check is current after `train`; running `train-prior` against a
  record rewrites only the prior block; changing the prior file makes
  `train --check` exit 1 naming the prior; the committed prior is what the committed record pins.
- **Pinned recipe** (`Training-PinnedRecipe`): the default settings are the pinned recipe; an experiment override is
  recorded with the invariant culture and makes the check name the recipe.
- **Committed run guard** (`Training-CommittedRunGuard`): an experiment that would write the committed model, record,
  prior or evaluation record (another prior, another model folder, a record folder that is another committed folder, in
  any spelling of the paths) exits 2 and leaves the committed files as they were; a model file of another origin is
  refused for the margin study, the record and the check unless its own training record is given or found.
- **Holdout-free training** (`Training-HoldoutFreeTraining`): deleting a holdout file, filling the other with garbage
  and deleting the provenance table leaves the model and the record byte for byte unchanged, and a change of the
  development rows leaves the weights unchanged.
- **Runtime-aligned training** (`Training-RuntimeAlignedTraining`): the trained model makes the analyzer choose
  `lead.verb` and `lead.noun` for the sentences of the trained patterns; a row whose target is not a token is skipped
  and counted in the record while training still exits 0; the analyzer and the trainer decide every aligned row of the
  development and both holdout sets alike.
- **Evaluation report** (`Training-EvaluationReport`): the evaluation of the holdout sets gives the exact accuracies
  and baselines of the fixture; the gate exits 0 for a floor below the accuracy of the model and 1 for one above it;
  a written record passes `evaluate --check` and an edited record file makes it exit 1 naming that file; the committed
  model passes the gate and the committed record is what `evaluate --check` reproduces.
- **Quality rule** (`Training-QualityRule`): `evaluate --margin` prints the statistics next to each floor and records
  them in the margin file; `evaluate --flips-against` lists only the headwords whose decisions changed; the margin study
  is deterministic; the flip report of an edit of one word lists that word only.
- **Overlay report** (`Training-OverlayReport`): the overlays of the fixture are reported by slice with and without
  the cue priors; the record lists them after the data sets and checks as current; the committed record, with the
  committed overlays, is what `evaluate --check` reproduces, which requires every committed cue-unsolvable row to pass
  its verification.

### Test Scenarios

#### Train and load

**Test**: `TrainingSubsystem_Train_TinyFixture_ProducesLoadableModelThatClassifiesTrainingPatterns`

`train-prior` and `train` run with a model folder (the harness's `TrainWithPrior`) and exit 0. The runtime's own loader
loads the model, and an analyzer built over the fixture inventory and that model emits `lead.verb` for `lead` in `You
will lead the class today.` and `lead.noun` in `The lead roof was very heavy.`.

#### Repeatable training

**Tests**: `TrainingSubsystem_Train_SameInputsTwice_ProduceIdenticalUncompressedImagesAndRecords`,
`TrainingSubsystem_Train_FixtureImage_MatchesPinnedHash`

Two runs into separate folders give equal uncompressed images, equal prior files and equal record text, and the
uncompressed fixture image has the pinned SHA-256 hash, which the CI matrix checks on every operating system. The
canonical row order is verified by `HeteronymTrainer_Train_RealDataReversedTrainingFile_GivesIdenticalGroupsAndPrior`
on the committed data (identical group weights and prior weights) and by the reordered-file test of the trainer, which
also states what does not follow the order: the whole images of the original and of the reversed file differ in the
header's data hash alone, as the data hash is that of the exact file bytes.

#### Isolated headword fit

**Tests**: `HeteronymTrainer_Train_RealDataEditsOfTwoWords_ChangeOnlyTheEditedGroups`,
`HeteronymTrainer_Train_EditsOfTwoWords_ChangeOnlyThoseGroups`,
`HeteronymTrainer_Train_TooFewIterations_ThrowsAndNamesTheGroups`,
`HeteronymTrainer_Train_Fixture_FitsEveryGroupWithRowsToConvergence`

The trainer is run on the fixture and on the committed data before and after an edit of the rows of two words; the
SHA-256 identity of the stored weights of every group shows that only the groups of the edited words differ. With an
iteration limit of one the training stops and names the groups that did not converge; with the pinned limit every group
of the fixture converges. The solver itself is verified in isolation against analytic optima.

#### Frozen shared layer

**Tests**: `TrainPriorCommand_Train_AfterRowEdit_DoesNotChangeThePriorFile`,
`TrainPriorCommand_Run_WithRecord_PrintsTheDifferenceAndRecordsThePriorBlockOnly`,
`TrainCommand_Run_CheckAfterPriorFileChanged_ExitsOneNamingThePrior`,
`TrainCommand_Run_CheckAfterInputOrRecordChanged_ExitsOneNamingTheCause`,
`TrainCommand_Run_RowsAddedWhileThePriorIsFrozen_TrainSucceedsAndTheRecordStatesBothDataHashes`

After the rows of one word are edited and `train` runs, the prior file has the same bytes and the record the same prior
hash while the model differs. After rows are added the same holds, the record names the data of the prior and the data
of the headwords apart and the check is current. `train-prior` against a record rewrites only the prior block, after
which the check names the prior as the stale input; a prior file that differs from the record's hash makes the check
exit 1 naming the prior.

#### Committed run guard

**Tests**: `TrainCommand_Run_OtherPriorWithoutModelDirectory_ExitsTwoAndLeavesTheCommittedFilesAlone`,
`EvaluateCommand_Run_WriteOfAnExperiment_ExitsTwoAndLeavesTheCommittedFolderAlone`,
`EvaluateCommand_Run_ModelFileOfAnotherOriginWithoutItsRecord_ExitsTwoNamingTheRecord`

A fixture laid out like a repository is trained into its committed locations. An experiment (another prior for `train`
and `train-prior`, another model folder for `evaluate --write`) is refused with exit code 2 and the SHA-256 of the
committed files, or the absence of the committed evaluation folder, shows that nothing was written; a model file of
another origin is refused for the margin study, the record and the check, naming the record, instead of being refitted
with the committed one. The rule and its combinations are verified with the *ArtifactGuard* unit.

#### Pinned recipe

**Tests**: `FitSettings_Default_IsThePinnedRecipe`,
`TrainCommand_Run_Overrides_AreRecordedWithTheInvariantCultureAndCheckNamesTheRecipe`

The default settings equal the recipe of the committed record, and a recipe override changes only its setting, is
recorded with the invariant culture, and makes a later check name the recipe as different from the code's.

#### Holdout isolation

**Tests**: `TrainingSubsystem_Train_HoldoutFilesAbsentOrAltered_ImageUnchanged`,
`HeteronymTrainer_Train_DevelopmentRowsChange_LeavesTheWeightsUnchanged`

After a first training, one holdout file is deleted, the other replaced by text that is not a data file and the
provenance table deleted. Training again gives the same model file and the same record bytes. A change of the
development rows changes no weight. That the evaluation of the development set reads no holdout file is verified by the
unit tests of the evaluate command.

#### Unaligned and single-candidate rows

**Test**: `TrainingSubsystem_Train_UnalignedRow_SkippedAndCountedInRecord`

A training row whose target is the beginning of a longer word (`leader`) is appended. Training exits 0 and the record
counts one row skipped as not aligned, two as single-candidate, thirty-four used and thirty-seven in all.

#### Data error and entry point

**Tests**: `TrainingSubsystem_Train_LabelNotACandidate_ExitsTwoNamingTheRow`,
`TrainingSubsystem_Program_DispatchesTrainAndEvaluate`

A development row relabeled with a reading of another word makes training exit 2 naming the row and create no model
folder. The entry point runs `train --help` and `evaluate --help`, each exits 0 and prints its usage, and an unknown
command exits 2.

#### Size budget

**Tests**: `TrainingSubsystem_CommittedModel_IsWithinTheSizeBudget` (the boundary of the budget is the unit test
`TrainCommand_CheckSizeBudget_BoundaryOfTheBudget_AcceptsTheBudgetAndRefusesOneByteMore`)

The length of the committed model file in the package resources is read and must be at most the 1,000,000 bytes of
`TrainCommand.ModelSizeBudgetBytes`, the constant that `train` enforces before it writes a model.

#### Staleness check

**Test**: `TrainingSubsystem_TrainCheck_FreshModelIsCurrentAndChangesMakeItStale`

A freshly trained model passes the check; after one word of a training sentence is changed the check exits 1 and says
that the training data changed. The other causes are verified by the unit tests of the train command.

#### Parity of the trainer and the analyzer

**Test**: `TrainingSubsystem_Evaluate_TrainerAndAnalyzerPredictions_AgreeOnEveryFixtureRow`

`evaluate --set all` exits 0 and for each of the three sets one `parity:` line reports no mismatch and nothing
suppressed.

#### Evaluation figures and quality gate

**Tests**: `TrainingSubsystem_Evaluate_FixtureSets_ComputesAccuracyBaselinesAndCoverage`,
`TrainingSubsystem_Evaluate_Gate_ExitCodeFollowsThresholds`

With part-of-speech hints that never match, so the own-part-of-speech baseline is the first candidate, the natural
holdout reports forty rows, all aligned and covered, a model accuracy of 97.50% (39 of 40) and 52.50% (21 of 40) for the
own-part-of-speech and the majority baselines, and the independent holdout reports twenty-one rows of which twenty are
aligned and a model accuracy of 95.24% (20 of 21), the unaligned row counting as wrong. The record of a trained model
is edited to a natural-holdout gate floor of 95.00% and then of 98.00%, so `evaluate --gate` exits 0 and then 1.

#### Evaluation record

**Test**: `TrainingSubsystem_Evaluate_WriteThenCheck_MatchesAndDetectsEditedRecord`

`evaluate --write --record-dir` writes the record files and `evaluate --check` exits 0; after one record file is
overwritten, the check exits 1 and names that file.

#### Quality rule

**Tests**: `EvaluateCommand_Run_Margin_PrintsTheStatisticsNextToTheFloor`,
`EvaluateCommand_Run_FlipsAgainst_ListsTheChangedHeadwords`, `EvaluateCommand_Run_WriteThenCheck_RecordsTheMargin`,
`MarginStudy_Run_SmallCorpus_IsDeterministicAndBoundedByTheRows`, `FlipReport_Compute_EditOfOneWord_ListsThatWordOnly`

On the fixture, `evaluate --margin` prints for each gate set the floor, the number of refits, the mean, the standard
deviation and the mean minus two deviations, and the same refits give the same lines; `evaluate --write` records them
and `evaluate --check` finds the record current; `evaluate --flips-against` a model trained before an edit of one word
lists that word only. The margin never changes an exit code by design; no test drives the mean minus two deviations
below a floor, so that statement rests on the design and the unit verification of the evaluate command. The runtime cost
option is verified by `EvaluateCommand_Run_Bench_PrintsTheCostsPerTarget` and is informational.

#### Evaluation overlays

**Test**: `TrainingSubsystem_Evaluate_Overlays_ReportedWithAndWithoutCuesAndAppendedToRecord`

The fixture gets a regression overlay of two rows and a generalization set of two rows. `evaluate --set regression --set
generalization` exits 0 and prints the slices (for example `regression slice unseen: 1 rows` and `generalization slice
cue_unsolvable:yes: 1 rows`) with the model-only figures; `evaluate --write` then writes a record whose summary lists
the sets `dev`, `holdout-independent`, `holdout-natural`, `generalization` and `regression` in that order, whose overlay
rows file has the header and the four rows, and which `evaluate --check` finds current.

#### Committed model and record

**Tests**: `TrainingSubsystem_TrainCheck_CommittedModelAndRecord_AreCurrent`,
`TrainingSubsystem_Evaluate_CommittedModelAndData_PassesGate`

These tests run the real commands over the repository itself and are skipped only when the root is not found.
`train --check` retrains from the committed data with the recorded recipe and prior file and exits 0 only when the
committed model file, the training record, the prior file and the hashes are what retraining produces.
`evaluate --gate --check` evaluates the committed
model through the analyzer that embeds it and exits 0 only when each of the four gate sets reaches its fixed floor
(regression overlay 96.01%, natural holdout 95.20%, independent holdout 94.83%, generalization set 69.02%) and
every committed evaluation record file, the gate rows, the flip report and the margin included, is identical, byte for
byte;
the record includes the two committed overlays, so the check also proves that no committed generalization row marked
`cue_unsolvable=yes` is one a curated cue acts on. The tests verify consistency and the gate, not the correctness of the
labels, and they do not show that the result is the same on another operating system (the CI matrix does). The headline
figures are those of the committed record, with the limits stated there.

See also *SpeechTextEn System Verification* and the unit documents `training-corpus.md`, `deterministic-random.md`,
`deterministic-math.md`, `logistic-solver.md`, `fit-settings.md`, `heteronym-trainer.md`, `feature-key-audit.md`,
`concept-prior-trainer.md`, `model-selection.md`, `training-record.md`, `train-command.md`, `train-prior-command.md`,
`heteronym-evaluator.md`, `quality-study.md`, `flip-report.md`, `evaluation-record.md`, `evaluation-overlay.md`,
`evaluate-command.md` and `artifact-guard.md`.
