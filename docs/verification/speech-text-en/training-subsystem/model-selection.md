### ModelSelection Verification

#### Verification Approach

`ModelSelection` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/ModelSelectionTests.cs`. The tests train with the
real trainer, solver and model writer on two small corpora: the training fixture (one headword, `lead`, with 36 training
rows and 8 natural development rows) and the grouped corpus fixture (several headword groups, from which a prior is
fitted). They read the result, the fit report, the inputs and the two model images the unit returns, and load the images
with the runtime's own model loader to check what the file holds. The recipe is the committed one without pruning and
with a natural weight of 1, so the tiny corpora keep their weights. Nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test builds and deletes its own temporary data folder; the tests that remove or replace
  development rows edit that copy

#### Acceptance Criteria

- **Pinned temperature**: the result and the loaded compressed image hold the temperature 19.6 (the recipe's step 392
  over 20) and the scale 64.
- **Development accuracy**: the fixture's 8 natural development rows, all of its development rows, are scored and
  decided correctly, the counts are reported, and the calibration loss is greater than zero; with a development file
  reduced to its header every count and the loss are 0 and the temperature is still 19.6.
- **Calibration loss**: with no natural development row and two synthetic ones the natural count is 0, the total is 2
  and the loss is greater than zero (taken over all development rows).
- **Images**: two trainings of the same corpus, prior and settings give equal uncompressed images and equal results; the
  uncompressed image equals the decompression of the compressed one; the loaded model reports the trainer version and
  the weight count of the result; the result's image hash is the SHA-256 of the uncompressed image.
- **Fit report**: the sum of the stored weights of the groups equals the result's weight count, no group failed to
  converge, the fixture has one group, whose iteration count is above 0, the result reports the same group count, 0
  unconverged groups, the same most iterations and the slowest group `lead`.
- **Model identity**: the trainer version is 3 in the constant, the inputs and the model header; the inputs hold the
  version and the hash of the embedded concept catalog and the hash of the prior.
- **Prior stored**: the loaded image holds as many prior weights as the prior and the fit report counts them; training
  with the scale 32 against a prior stored with the scale 64 throws `InvalidDataException`.
- **Inputs record**: the data hash, the feature-set version, the training rows and the training rows used equal the
  corpus's; a null corpus or prior throws `ArgumentNullException`.
- **Settings validation**: a natural weight of 0 and a scale of 0 throw `InvalidDataException`; a null corpus, settings
  and prior throw `ArgumentNullException`.

#### Test Scenarios

##### Pinned temperature

**Test**: `ModelSelection_Train_Fixture_StoresThePinnedTemperatureAndScale`

##### Development accuracy

**Tests**: `ModelSelection_Train_Fixture_ReportsTheDevelopmentAccuracy`,
`ModelSelection_Train_NoDevRows_ReportsZeroCounts`

The clear patterns of the fixture are separated by the fit, so every development row is decided correctly. The test
shows that the accuracy is reported and counted; the value of the loss is not checked beyond being positive.

##### Calibration loss

**Tests**: `ModelSelection_Train_Fixture_ReportsTheDevelopmentAccuracy`,
`ModelSelection_Train_NoNaturalDevRows_CalibratesOnAllDevRows`, `ModelSelection_Train_NoDevRows_ReportsZeroCounts`

With the development file replaced by two synthetic rows there is no natural row and the loss is still reported, over
all rows; with no row it is 0. The test does not recompute the loss independently of the unit.

##### Images

**Test**: `ModelSelection_Train_SameInputsTwice_GivesIdenticalImages`

##### Fit report

**Test**: `ModelSelection_Train_SameInputsTwice_GivesIdenticalImages`

The same test checks the fit report and the result's group counts against each other.

##### Model identity

**Test**: `ModelSelection_Train_Fixture_RecordsTrainerVersion3AndTheConceptIdentity`

##### Prior stored

**Test**: `ModelSelection_Train_WithPrior_StoresThePriorInTheImage`

A prior is fitted from the grouped corpus and its weight count is found again in the loaded image.

##### Inputs record

**Test**: `ModelSelection_BuildInputs_Fixture_CountsTheRows`

##### Settings validation

**Test**: `ModelSelection_Train_InvalidArguments_Throws`
