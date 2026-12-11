### HeteronymTrainer Verification

#### Verification Approach

`HeteronymTrainer` is verified by automated unit tests in two files under
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/`. `HeteronymTrainerTests.cs` trains on a small
corpus of several headword groups that a test can edit one word at a time (the grouped corpus fixture): `lead` and
`record` (a verb and a noun each), the lemmas `wind` and `wound` that share the form `wound` and so form one group of
three readings, and `bass`, a lemma without a training row; the rows follow clear phrase patterns and the fixture holds
20 development rows. `HeteronymTrainerRealDataTests.cs` trains on the committed data folder
(`data/text-en`, found by walking up from the test assembly to the repository root) with the committed recipe and a
prior fitted from that data. The tests use the real tokenizer, tagger, feature extractor, solver and model writer;
nothing is mocked. Isolation is shown the way it matters: two trainings of the same data and recipe are compared group
by group by the weights hash, and the integer scores that the runtime classifier gives to the rows of the untouched
words are compared between the two models. The quantization is verified as a pure function over a table of cases.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test builds its own temporary data folder (the fixture, or an edited copy of the four input files
  of the committed data) and deletes it afterwards; the committed data is never modified
- **Culture**: one test switches the culture of the running thread to `ar-SA` and restores it
- **Settings**: the small-corpus tests use the committed recipe without pruning, so the small corpus keeps its weights;
  the real-data tests use the committed recipe

#### Acceptance Criteria

- **Group fit**: the fixture trains exactly the groups `lead`, `record` and `wind` (the group of `wind` and `wound`,
  with the readings `wind.noun`, `wind.verb` and `wound.noun`), each converged with stored weights, with 32 rows for
  `lead` and 64 for `wind`; the group of `bass` gives an empty fit that has converged and is not among the trained
  groups.
- **Decisions**: the model built from the fit of the fixture decides all 20 development rows correctly.
- **Isolation**: removing eight `record` rows and adding four `lead` rows changes the weights hash of the groups
  `record` and `lead` and leaves the group `wind` bit-identical, with the same integer scores and decisions for all of
  its rows; removing the `wound` noun rows changes the group `wind` and no other; on the committed data, dropping 50
  `id` rows changes exactly the group `id`, and adding 20 `lead` rows with swapped labels changes exactly the group
  `lead`, among 196 groups, with the same integer scores for more than 20,000 training and development rows of other
  words.
- **Training rows only**: replacing all development rows leaves every group's weights hash, and the prior, unchanged.
- **Canonical row order**: a training file with its rows reversed gives the same weights hashes and the same prior bytes
  on the small corpus and on the committed data, although the data hash differs (it is the hash of the exact file
  bytes). On the small corpus the model images of the original and of the reversed file have the same length and differ
  in the 32 bytes of the header's data hash alone, compressed and uncompressed: the rest of the header and the whole
  payload (every group table and the prior weights) are equal, the image hashes and the recorded inputs differ, and the
  original's data hash is in the one header and the reversed file's in the other. Retraining from the same bytes gives
  byte-identical whole images, compressed and uncompressed, and the same image hash. The canonical order sorts by id,
  then reading, sentence, span and source and gives the same list for a forward and a reversed input.
- **Determinism**: two corpora loaded separately (the same bytes) give identical uncompressed model images and weights
  hashes, and so does a training under the culture `ar-SA`.
- **Prior offsets**: with a fitted prior (which has weights) the weights hashes differ from those fitted without.
- **Convergence**: an iteration limit of 1 makes `Train` throw `InvalidDataException` whose message contains `did not
  reach the gradient tolerance` and `lead`, while `FitGroup` returns a result with the stop reason `IterationLimit` that
  is not converged.
- **Quantization**: the table of cases gives the stored integer (1.0 at 1000 units per unit gives 1000; 0.0015 gives 2
  and -0.0015 gives -2; 0.0004 gives 0; with a prune threshold of 30, 0.03 and -0.03 give 0 and 0.031 and -0.031 give 31
  and -31; 100 and -100 at 1254.4 units per unit give 32767 and -32767).
- **Input validation**: a null corpus, settings or prior throw `ArgumentNullException`; a natural weight of 0 throws
  `InvalidDataException`; a prior stored with scale 32 throws `InvalidDataException` naming `scale 32`.

#### Test Scenarios

##### Group fit

**Tests**: `HeteronymTrainer_Train_Fixture_FitsEveryGroupWithRowsToConvergence`,
`HeteronymTrainer_FitGroup_GroupWithoutRows_GivesAnEmptyFit`

The fixture is trained with the prior fitted from it. Three fits come back in group order, all converged, each with
stored weights no more numerous than its parameters and a model group; the shared-form group lists its three readings.
For `bass`, the fit has no rows, no weights and no model group and is not among the trained groups.

##### Decisions

**Test**: `HeteronymTrainer_Train_Fixture_DecidesTheDevelopmentPatternsOfEveryWord`

The model is built from the fit and scores the development rows of every word with the runtime's scoring; all 20 are
correct.

##### Isolated headword fit

**Tests**: `HeteronymTrainer_Train_EditsOfTwoWords_ChangeOnlyThoseGroups`,
`HeteronymTrainer_Train_EditOfASharedFormLemma_ChangesTheWholeGroupOnly`,
`HeteronymTrainer_Train_RealDataEditsOfTwoWords_ChangeOnlyTheEditedGroups`

The baseline fit is kept, the rows of the data are edited, and the fit is repeated with the same prior. The weights
hashes are compared group by group, and for the groups that must not change, the integer score of every training and
development row of those words under the two models is compared. The edits are: dropping and adding rows of two words
(one added row natural), dropping the rows of the lemma `wound` that shares a form with `wind`, and, on the committed
data, dropping 50 rows of `id` and adding 20 rows of `lead` with swapped labels.

##### Training rows only

**Test**: `HeteronymTrainer_Train_DevelopmentRowsChange_LeavesTheWeightsUnchanged`

The development file is replaced by a single row and the corpus is loaded again; every weights hash and the prior bytes
are unchanged.

##### Canonical row order

**Tests**: `HeteronymTrainer_Train_ReorderedTrainingFile_GivesTheSameWeightsUnderAnotherDataHash`,
`HeteronymTrainer_Train_RealDataReversedTrainingFile_GivesIdenticalGroupsAndPrior`,
`HeteronymTrainer_CompareRows_ByContent_IgnoresFilePosition`,
`HeteronymTrainer_CompareRows_EqualIds_FallsBackToTheOtherContent`

The training file is written reversed. The data hash differs (it is that of the exact bytes of the file), the weights
hashes and the prior bytes do not. On the small corpus the whole images of the two files are compared byte by byte: they
differ in the 32 bytes of the header's data hash and nowhere else, and the same bytes retrained give identical whole
images. The comparer sorts a forward and a reversed list of the aligned rows into the same ordinal order of ids, and for
rows of equal id decides by reading, then sentence, then source; comparing a row with itself gives 0 and a null row
throws `ArgumentNullException`.

##### Determinism

**Tests**: `HeteronymTrainer_Train_TwiceFromSeparateLoads_GivesIdenticalWeights`,
`HeteronymTrainer_Train_UnderAnotherCulture_GivesIdenticalWeights`

Two trainings from two loads of the same folder and one training under another culture give equal uncompressed images
and equal weights hashes.

##### Prior offsets

**Test**: `HeteronymTrainer_Train_WithPrior_FitsAroundTheOffsets`

The same corpus is fitted once with the empty prior and once with the prior fitted from it; the weights hashes differ.
The test shows that the prior is an input of the fit; it does not check the size of the offsets.

##### Convergence

**Test**: `HeteronymTrainer_Train_TooFewIterations_ThrowsAndNamesTheGroups`

With an iteration limit of 1, `Train` throws and its message names the groups; the fit of one group returns the stop
reason without throwing.

##### Quantization

**Test**: `HeteronymTrainer_Quantize_Cases_GiveTheStoredInteger` (a theory with thirteen cases)

Rounding of halves away from zero, the clamp that excludes -32768 and the prune threshold, with both signs, and the
saturation of large but plausible weights (up to a scaled value just under 2,147,483,647).

**Test**: `HeteronymTrainer_Quantize_NonFiniteInput_Throws` (a theory with five cases)

A NaN, a positive or a negative infinity as the weight, and a NaN or an infinity as the unit, throw
`ArgumentOutOfRangeException` that names the parameter and says it must be finite.

**Test**: `HeteronymTrainer_Quantize_FiniteOperandsWithAnOverflowingProduct_Throws` (a theory with nine cases)

Finite operands whose product overflows to an infinity (`double.MaxValue` times 64, `1e300` times `1e300`, 64 times
`double.MaxValue`, both signs) or exceeds the 32-bit range (`1e300`, `1e9` and `2147484` times 1000) throw
`ArgumentOutOfRangeException` that names the weight and the scaled weight; nothing is clamped and stored.

##### Input validation

**Test**: `HeteronymTrainer_Constructor_InvalidArguments_Throws`

Each missing argument, a natural weight of 0 and a prior stored with another scale are rejected before any fit.
