### FitSettings Verification

#### Verification Approach

`FitSettings` (with `Regularization` and `FitOverrides`) is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/FitSettingsTests.cs` and `FitOverridesTests.cs`. The
unit is data and pure functions, so the tests assert values directly: the pinned recipe is compared with its committed
numbers, each range is checked at a value outside it, and each override is applied to the default recipe and the result
compared with the expected recipe. The mapping from the extractor's templates to the regularization classes is checked
against the extractor's own table of feature families. Nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: the unit is stateless; one test switches the culture of the running thread to `de-DE`, whose decimal
  separator is a comma, and restores it

#### Acceptance Criteria

- **Pinned recipe**: the default is valid, with scale 64, temperature 19.6 (as a 32-bit float), unit `64 * 19.6f`, prune
  threshold 30, natural weight 2, strengths 0.5, 1, 0.3, 0.1 and 10, 2000 iterations, tolerance `1e-4` and the version
  of the embedded catalog.
- **Regularization classes**: a custom set of strengths returns its own value for the bias, lexical, structure,
  part-of-speech and concept families (structure and part of speech the same); a family number that is not defined
  throws `ArgumentOutOfRangeException`; the extractor's word and bag-of-words templates are lexical, its class and
  target-tag templates are structure, the bias template is the bias and the concept template is the concept class.
- **Validation**: scale 0 and 1,000,001, a temperature numerator and denominator of 0, a prune threshold of -1 and
  1,001, a natural weight of 0, an iteration limit of 0, a tolerance of 0 and not a number, a concepts version of 0 and
  65,536, and a strength of 0, negative, not a number and infinite each throw `InvalidDataException` whose message
  contains the name of the setting.
- **Override names**: the ten names are overrides; `--seed`, `--hash-bits`, `--max-epochs`, `--row-order`,
  `--temperature`, `--data`, `--scale=1` and `scale` are not.
- **Override forms**: `64` is accepted for `--scale` and `6.4`, `-1`, `+1`, `1,000` and `99999999999` are refused for a
  whole-number option; `0.5`, `1e-1`, `.5`, `1E-5` are accepted and `-0.5`, `0,5`, `1.5e999`, `NaN` and `abc` are
  refused for a real-number option; every refusal names the option.
- **Application**: the ten overrides together give scale 32, prune 10, natural weight 2, 900 iterations, tolerance 0.001
  and the strengths 0.75, 2, 0.125, 0.5 and 10, with the temperature and the concepts version unchanged; no override
  gives the default recipe.
- **Invariant culture**: under `de-DE`, `0.75` and `1e-5` give the strength 0.75 and the tolerance `1e-5`.
- **Rejection**: scale 0 and a bias strength of 0 throw `InvalidDataException` naming `scale` and `Bias`; the removed
  name `--seed` throws `InvalidDataException`; a null recipe and null overrides throw `ArgumentNullException`.

#### Test Scenarios

##### Pinned recipe

**Test**: `FitSettings_Default_IsThePinnedRecipe`

##### Regularization classes

**Tests**: `Regularization_For_EveryFeatureFamily_ReturnsTheStrengthOfItsClass`,
`Regularization_For_TemplatesOfTheExtractor_FollowTheFeatureKindTable`

The first test uses distinct strengths so that a swapped class shows. The second asks the extractor for the family of a
template and checks that the default strengths follow it, so a change of the extractor's table without a decision about
the recipe fails.

##### Validation

**Tests**: `FitSettings_Validate_ScaleOutOfRange_Throws` (a theory over 0 and 1,000,001),
`FitSettings_Validate_OtherSettingsOutOfRange_ThrowAndNameTheSetting`

Each bad recipe is the default with one setting replaced, so the message that names the setting proves that setting was
the one checked.

##### Override names

**Test**: `FitOverrides_IsOverride_KnownAndRemovedNames_AreTold`

##### Override forms

**Test**: `FitOverrides_Check_Text_AcceptsOnlyTheFormOfTheSetting` (a theory over fifteen name and value pairs)

##### Override application

**Test**: `FitOverrides_Apply_EachOverride_ChangesOnlyItsSetting`

##### Invariant culture

**Test**: `FitOverrides_Apply_UnderAnotherCulture_UsesTheInvariantCulture`

##### Override rejection

**Test**: `FitOverrides_Apply_InvalidInput_Throws`
