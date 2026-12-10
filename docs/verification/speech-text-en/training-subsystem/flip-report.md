### FlipReport Verification

#### Verification Approach

`FlipReport` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/FlipReportTests.cs`. The tally and the printed form
are verified on hand-built decisions (`FlipRow`) whose correct result is known without running a model: the expected
counts and the expected lines are written into the test. The comparison is verified on two real models trained from the
grouped corpus (`Fakes/GroupedCorpusFixture.cs`, which has several headwords with readings of shared roles) by the real
trainer, without a prior and without pruning so that the tiny corpus keeps its weights: the second model is trained from
a corpus without any `lead` verb row, so that the decisions of `lead` change and nothing else is edited. Nothing is
mocked. The report of the committed models is not a unit test; it is run by the owner with `evaluate --flips-against`
and its use is described in *EvaluateCommand Design*.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: the tally and print tests are pure functions; the comparison test builds and deletes its own temporary
  data folder

#### Acceptance Criteria

- **Tally**: of six crafted decisions, `lead` has one row fixed and one broken (and one unchanged), `record` has one row
  changed from one wrong reading to another, and `wind` and `bass` have no change; the set has 6 rows and lists exactly
  `lead` (1, 1, 0) and `record` (0, 0, 1) in that order, with totals of 1 fixed, 1 broken and 1 changed; decisions that
  are all equal list no headword and still count their rows, and a report built from them has no changed headword.
- **Print**: for the sets `train` (a `wind` row fixed and a `lead` row broken) and `regression` (a `lead` row fixed) the
  changed headwords are `lead` and `wind` in that order and the output is exactly the seven lines of the design: the
  header with the two file names, the totals and the headword lines of `train`, those of `regression`, and
  `headwords changed (2): lead, wind`.
- **Compare**: for the baseline model against the one without `lead` verb rows, the sets are `train` and `dev`, the
  changed headwords of the report are `lead` only, the training set lists `lead` alone with more than zero rows broken,
  none fixed and more than 100 rows compared, the development set lists `lead` alone, and the baseline compared with
  itself lists no changed headword and the same number of training rows.

#### Test Scenarios

##### Tally

**Tests**: `FlipReport_Tally_CraftedDecisions_ListsOnlyChangedHeadwords`,
`FlipReport_Tally_IdenticalDecisions_ListsNothing`

The crafted decisions are tallied and the result is compared record by record, then two equal decisions are tallied.

##### Print

**Test**: `FlipReport_Print_ListsTotalsPerSetAndTheChangedHeadwords`

The report of two tallied sets is printed to a string writer, split into lines and compared with the expected seven
lines.

##### Compare

**Test**: `FlipReport_Compute_EditOfOneWord_ListsThatWordOnly`

Two models are trained as described above and compared with no gate sets, so the sets are `train` and `dev`; the same
model against itself shows that nothing is listed. That a gate set's prepared rows enter the report is the same code
path as for the training and development rows (the prepared rows are decided by the same function); the gate-set path is
exercised by the command test `EvaluateCommand_Run_FlipsAgainst_ListsTheChangedHeadwords`, whose output names
`holdout-natural`.
