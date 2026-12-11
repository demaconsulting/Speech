### QualityStudy Verification

#### Verification Approach

`QualityStudy` (`MarginSetResult`, `MarginReport`, `MarginGateSet` and `MarginStudy`) is verified by automated unit
tests in `test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/QualityStudyTests.cs`. Four kinds of
evidence are combined.

- *The statistics, by hand.* `MarginSetResult` is built from counts whose mean, deviation and mean minus two deviations
  are worked out in the test comment, so the expected figures are stated independently of the unit. The same arithmetic
  is checked on five counts of a gate set of 1,167 rows (1,123, 1,114, 1,129, 1,132 and 1,129) and of one of 1,972 rows
  (1,882, 1,912, 1,914, 1,905 and 1,886), whose results were worked out once by hand, and on counts at the
  edges (equal counts, a spread wider than the mean). The rounded square root is checked on exact squares, on halves and
  on cases that round down.
- *The resampling, as a pure function.* `Multiplicities` is called for the same and for different seed, refit and group,
  and in an order that interleaves other groups of other sizes, so the independence of a group from every other is shown
  by equality of the draws, not assumed.
- *The refit, on a small corpus.* The grouped corpus (`Fakes/GroupedCorpusFixture.cs`, several headwords with shared
  roles) is fitted with the recipe without pruning, so the tiny corpus keeps its weights. A fit with every multiplicity
  1 must equal the ordinary fit by the hash of each group's weights; a bootstrap refit and a second one must differ from
  the ordinary fit in every group; and with the same seed and refit number a corpus with eight `record` rows removed and
  two `lead` rows added must leave the refit of `wind` bit-identical and change those of `lead` and `record`.
- *The study, end to end.* `Run` is called with the real evaluator over the small trainable data folder of the training
  fixture and ten refits twice, and compared with itself.

Nothing is mocked. The floors, the printing and the record of the margin are verified in the *EvaluateCommand* and
*EvaluationRecord* units, and the committed margin record by the subsystem test
`TrainingSubsystem_Evaluate_CommittedModelAndData_PassesGate`, which checks the committed record, `margin.tsv` included.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test that needs data builds and deletes its own temporary data folder; the statistics and the
  resampling tests are pure functions

#### Acceptance Criteria

- **Resampling**: the multiplicities of the group `lead` for seed 7, refit 1 and 64 rows sum to 64, are equal on a
  second call, differ from those of the group `wind`, of refit 2 and of seed 8, contain a row that was not drawn (and,
  together with those of `wind`, a row that was drawn twice), and are empty for 0 rows; the draw of `lead` for seed 7,
  refit 3 and 32 rows is the same whether it is made after a group of 10 rows and before one of 100 rows or alone.
- **Refits**: the fit with every multiplicity 1 has the weights hash of the ordinary fit in every group, and
  multiplicities with a wrong length or a negative number are refused with an `ArgumentException`; every group of a
  bootstrap refit converges and has other weights than the ordinary fit and than the refit with another number; after
  the edit of the rows of `record` and `lead` only the group `wind` keeps its weights.
- **Statistics**: ten refits of 200 rows with the counts 98, eight times 100 and 102 give 10 refits, a minimum of 98, a
  maximum of 102, a mean of 5,000, a deviation of 47 and a mean minus two deviations of 4,905 basis points; the five
  counts of 1,167 rows give 9,520, those of 1,972 rows give 9,483, five counts of 50 of 100 give 5,000 and four zeros
  and a 100 give 0; ten counts of 628 of 641 give a mean of 9,797, a deviation of 0 and a mean minus two deviations of
  9,797; five zeros and five hundreds give a mean of 5,000 and a mean minus two deviations of 0; the rounded square root
  of the ratios 0/5, 1/4, 2/1, 9/4, 100/1, 99/1 and 1/100 is 0, 1, 1, 2, 10, 10 and 0.
- **Run**: on the fixture's independent and natural holdouts (21 and 40 rows) with floors of 9,000 and 9,500, ten refits
  give a report of 10 refits and seed 7 for the two sets in that order, with the rows and the floors, ten counts in the
  range of 0 to the rows for each set, counts equal on a second run, one progress line for each of 11 refits when 11 are
  asked for, and an `ArgumentOutOfRangeException` for 9 and for 21 refits.

#### Test Scenarios

##### Resampling

**Tests**: `MarginStudy_Multiplicities_AreDeterministicAndKeyedByGroupRefitAndSeed`,
`MarginStudy_Multiplicities_OfAGroupDoNotDependOnAnyOtherGroup`

The draws are compared for equality and inequality as listed in the acceptance criteria. The inequality of two streams
is a statement about 64 draws of a 64-row group: the chance that two independent streams agree is negligible, and the
streams are fixed, so the test is deterministic.

##### Refits

**Tests**: `HeteronymTrainer_Train_WithEveryMultiplicityOne_EqualsTheOrdinaryFit`,
`HeteronymTrainer_Train_BootstrapRefit_ChangesTheWeightsOfEveryGroup`,
`HeteronymTrainer_Train_BootstrapRefit_EditOfOneWordChangesOnlyThatGroup`

The fits of the grouped corpus are compared group by group by the hash of the weights. The edit test removes the rows
whose id starts with `record-v0`, adds two `lead` rows and trains again with the same multiplicity function.

##### Statistics

**Tests**: `MarginSetResult_KnownCounts_GiveKnownStatistics`,
`MarginSetResult_MeanMinusTwoDeviations_IsTheFloorOfTheRule` (a theory over four count sets),
`MarginSetResult_EqualCounts_HaveNoDeviation`, `MarginSetResult_MeanMinusTwoDeviations_RoundsDownAndIsNeverNegative`,
`MarginStudy_RoundedSquareRootOfRatio_RoundsHalvesUp` (a theory over seven ratios)

The expected figures are in the comments of the tests: for the first, the deviation is the square root of 8/9, 0.9428,
which is 47.14 basis points of 200 rows, and the mean minus two deviations is 98.1144 of 200, 4,905.7 basis points,
rounded down.

##### Run

**Test**: `MarginStudy_Run_SmallCorpus_IsDeterministicAndBoundedByTheRows`

The evaluator has 200 bootstrap resamples and the gate sets are the two holdouts of the fixture, so the run is fast; the
counts of two runs are equal as sequences, the progress writer receives one line for each refit, and the range check of
the number of refits is tried at both ends.
