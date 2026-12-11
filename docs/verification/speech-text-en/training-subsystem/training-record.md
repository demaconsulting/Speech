### TrainingRecord Verification

#### Verification Approach

`TrainingRecord` (with the recipe `FitSettings`, `EvaluationSettings`, `PriorRecord`, `TrainingInputs` and
`TrainingResult`) is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/TrainingRecordTests.cs`.
The tests build a record with a distinct value in every field, write it to text and read it back, and damage the text in
one place at a time (a removed property, a setting out of range). The culture test sets the current culture to `de-DE`
and restores it in a `finally` block. Nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: the unit is a pure function of the record; the culture test restores the culture

#### Acceptance Criteria

- **Round trip**: a record parsed from its own text has equal recipe, evaluation settings (including the margin refits
  and seed and the gate floors), prior block, inputs and result, including the temperature; the text of the same record
  is equal on every rendering, has no carriage return and ends with a closing brace and a line feed; under `de-DE` the
  text is the same and the temperature and the real-valued settings read back unchanged.
- **Layout**: the text holds `"schema": 5`, the recipe under the names listed in the design (`scale`, `temperatureStep`,
  `temperatureDivisor`, `pruneThreshold`, `naturalWeight`, `lambdas` with its five strengths, `maxIterations`,
  `tolerance`, `conceptsVersion`), the prior block (its hash, weight count, scale, temperature, versions, `lambda`,
  `lemmaCvBp`, `lemmaCvCorrect`, `lemmaCvRows`, the data hash of the prior and the tagger version), the concept
  and prior hashes of the inputs, the feature set, model format (`"modelFormatVersion": 7` on the sample) and trainer
  versions, and the fit outcome (`groupCount`,
  `priorWeightCount`, `unconvergedGroups`, `maxGroupIterations`, `slowestGroup`); none of eight names of settings that
  schema 5 does not have occurs; the evaluation
  block reads `"bootstrapSeed": 9,` then `"margin": { "refits": 12, "seed": 11 }` then `"gate": [` on the sample.
- **Fixed floors**: the default evaluation settings have exactly the floors 6,902, 9,483, 9,520 and 9,601 basis points
  for the generalization set, the independent holdout, the natural holdout and the regression set, 10 margin refits and
  the margin seed 7.
- **Validation**: `not json`, `[]`, a record of schema 5 without its sections, records of schemas 4, 3 and 2 (the
  previous one with the message `unsupported schema`) throw
  `InvalidDataException`; a record without the `imageSha256`, `lemmaCvBp`, `conceptPriorSha256`, `modelFormatVersion`,
  `weightCount` or
  `lambdas` property throws with a message that names it; a scale of 0, a prune threshold of 5,000, 0 iterations, a
  lexical strength of 0, a confidence of 5 percent, 1 resample, a gate threshold of 0 or 10,001 basis points, the gate
  set `dev`, a repeated gate set, schema 1, 9 or 21 margin refits, a missing `margin` section and a missing `refits`
  property each throw `InvalidDataException`; a prior block with basis points that are not the accuracy of the counts
  (three edits), counts above the rows or negative, a negative weight count, a hash that is not a lower-case SHA-256, a
  data hash that is not one, an empty or ill-formed tagger version, a strength of 0, a natural weight of 0, a concept
  version of 0, or a scale or temperature that is not usable throws `InvalidDataException` naming the prior, and blocks
  with 0 rows, 1 of 2 and 2 of 3 rows are consistent.
- **Canonical text**: each of the twenty defects of the theory (an unknown property at the root, nested and in a gate
  entry; a repeated property with the same and with another value; reordered margin and prior properties; two spaces,
  a tab indent, trailing spaces, compact text, CRLF, a missing and an extra final line feed, a leading space, a byte
  order mark; `0.50` for `0.5`, `1e-05` for `1E-05`, `"20.0"` for the temperature `"20"`; and the escape `\u0069d` for
  `id`) throws `InvalidDataException`, and each defect that still parses as values reports the canonical-text rule with
  the first differing line; the canonical text of the sample and of a record of the default recipe is accepted and
  renders to itself; a file with a byte order mark, with carriage returns or with invalid UTF-8 is refused by `Load`,
  and the canonical file loads.

#### Test Scenarios

##### Round trip and deterministic text

**Tests**: `TrainingRecord_ToJsonThenParse_RoundTripsEveryField`,
`TrainingRecord_ToJson_IsDeterministicWithLineFeedsAndFinalNewline`,
`TrainingRecord_ToJson_UnderAnotherCulture_IsUnchanged`

Every field of the sample record survives writing and reading. Two renderings are equal and have line feeds only and a
final newline; a rendering under another culture is equal, and its temperature and recipe parse back.

##### Layout and fixed floors

**Tests**: `TrainingRecord_ToJson_IsSchema5WithoutThePerceptronSettings`,
`TrainingRecord_ToJson_EvaluationBlockHasTheMarginSettings`,
`TrainingRecord_ToJson_NamesEveryFieldOfTheRecipePriorAndFit`, `EvaluationSettings_Default_KeepsTheFixedFloors`

The text of the sample record is searched for each name and value of the layout, and for the absence of the names of
settings that do not exist in schema 5; the margin object is compared with its exact text between the bootstrap seed
and the gate array. The default evaluation settings are compared with the four floors.

##### Validation

**Tests**: `TrainingRecord_Parse_MalformedOrOtherSchema_ThrowsInvalidDataException` (a theory over five texts),
`TrainingRecord_Parse_PreviousSchema_ThrowsUnsupportedSchema`,
`TrainingRecord_Parse_MissingProperty_ThrowsNamingTheProperty` (a theory over six properties),
`TrainingRecord_Parse_SettingOutOfRange_ThrowsInvalidDataException` (a theory over fifteen damaged texts, each checked
to differ from the valid one), `TrainingRecord_Parse_InconsistentPriorBlock_ThrowsInvalidDataException` (a theory over
fourteen damaged texts), `TrainingRecord_Parse_PriorBlockWithoutUsableScaleOrTemperature_ThrowsInvalidDataException`,
`PriorRecord_Validate_EmptyAndExactCounts_AreConsistent`

Each damaged text throws `InvalidDataException`; the message for a missing property names the property.

##### Canonical text

**Tests**: `TrainingRecord_Parse_NotCanonicalText_ThrowsInvalidDataException` (a theory over twenty damaged texts, each
checked to differ from the valid one), `TrainingRecord_Parse_CanonicalText_IsAcceptedAndRendersToTheSameText`,
`TrainingRecord_Load_NotCanonicalFile_ThrowsInvalidDataException` (a theory over three damaged files),
`TrainingRecord_Load_CanonicalFile_RoundTrips`,
`TrainingRecord_Parse_NonCanonicalWholeNumber_ThrowsInvalidDataException` (a theory over eight spellings of a whole
number of the recipe and of the prior block: a leading zero, a plus sign, a fraction, an exponent in both cases, a
hexadecimal number and a string)

Values that read fine but are not laid out as the writer lays them out are refused, and the first differing line is
named. The file reader keeps a byte order mark visible, which the framework's text readers would drop.
