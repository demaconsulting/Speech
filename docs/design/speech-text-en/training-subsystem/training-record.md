### TrainingRecord

**Purpose**: Hold the settings that determine a trained model, the frozen prior it used, what the training read and what
it produced, and render and parse them as the training record, `training.json`, in a deterministic text form the tool
can verify byte for byte. The recipe and the gate floors are fixed before training starts; this unit is where both are
written down.

**Data Model** (all internal sealed records, immutable):

- The recipe, `FitSettings` with its `Regularization` (see *FitSettings Design*; documented there, rendered and parsed
  here): `Scale` (the fixed-point scale of the integer weights), `TemperatureStep` and `TemperatureDivisor` (the
  calibration temperature `step / divisor`, pinned), `PruneThreshold` (stored weights of at most this magnitude are
  dropped), `NaturalWeight` (how often a natural row counts in the fit), the five regularization strengths `Lexical`,
  `Structure`, `Concept`, `Bias` and `Prior`, `MaxIterations` and `Tolerance` of the solver, and `ConceptsVersion`. The
  defaults are scale 64, temperature 392 / 20 = 19.6, prune threshold 30, natural weight 2, strengths 0.5, 1, 0.3, 0.1
  and 10, at most 2,000 iterations to a tolerance of 1e-4 and the version of the embedded catalog.
- `EvaluationSettings`: `Resamples` (10,000), `ConfidencePercent` (95) and `BootstrapSeed` (7) of the clustered
  intervals, `MarginRefits` (10; 10 to 20 is valid, constants `MarginRefitsMinimum` and `MarginRefitsMaximum`) and
  `MarginSeed` (7) of the bootstrap margin study (see *QualityStudy Design*), and `GateThresholds`, one `GateThreshold`
  (a gate set and its least accuracy in basis points) per gate set in ordinal order. The thresholds are **fixed
  floors**, plain numbers in `EvaluationSettings.Default`: generalization 6,902, holdout-independent 9,483,
  holdout-natural 9,520 and regression 9,601. A floor is the minimum the deterministic shipped model must reach on that
  set; it is never lowered by retraining, by new rows or by cue priors, and the record only mirrors it. `Validate`
  requires 100 to 1,000,000 resamples, a confidence of 50 to 99 percent, 10 to 20 margin refits, and at least one
  threshold, known gate sets once each in ordinal order and thresholds of 1 to 10,000; `SameValues` compares two
  settings value by value, which the training check uses
- `PriorRecord`: what the frozen concept prior is, as the prior file says about itself and `train` copies it: the
  SHA-256 of the file, its weight count, the scale and temperature its weights are stored with, and its provenance
  (`PriorProvenance`, see *ConceptPriorTrainer Design*): the concept catalog, tagger, feature-set and trainer versions
  of the fit, the prior strength, prune threshold and natural weight it was fitted with, the data hash of the rows it
  was fitted on, and the held-out-lemma cross-validation as the rows correct, the rows scored and the accuracy in basis
  points. `Validate` requires a lower-case SHA-256, counts that are not negative, a usable scale and temperature, a
  valid provenance (ranges, a lower-case data hash, correct rows that do not exceed the rows scored and basis points
  that are the accuracy of those counts, `PriorCrossValidation.BasisPointsOf`, rounded half up); `Parse` applies it, so
  an inconsistent block is not a valid record. The block is never derived from the data at hand: `train --check`
  requires it to equal the prior file's own description field by field (see *TrainCommand Design*), and
  `inputs.dataSha256`, the data of the headword fit, is recorded apart from `prior.dataSha256`, the data of the prior
- `TrainingInputs`: what the training read: the data hash, the feature stream hash, the tagger version, the feature-set
  version, the model binary format version (`ModelBinaryFormat.FormatVersion`, also written in the model header), the
  inventory version, the trainer version, the concept catalog version and hash, the hash of the concept
  prior file, and for the training and the development file the number of rows, of rows used, of rows skipped because
  the target is not exactly one runtime token and of rows skipped because the form has one candidate
- `TrainingResult`: what the training produced: the calibration temperature as stored, the natural and all development
  rows decided correctly with the number of rows of each, the calibration loss in millionths, the number of stored
  weights, the number of fitted headword groups, the number of weights of the shared prior stored in the model, the
  groups whose solver did not converge (a recorded model has none), the most iterations of any group and the name of the
  first group that took them (`-` when nothing was fitted), the size of the uncompressed image and its SHA-256
- `TrainingRecord`: the five parts above (`Training`, `Evaluation`, `Prior`, `Inputs`, `Result`), with the layout
  version `SchemaVersion` (5); a record of another schema is rejected

**The record layout.** `training.json` is one JSON object with a fixed key order and the members `schema`, `training`,
`evaluation`, `prior`, `inputs` and `result`, in the order of the records above:

- `training`: `scale`, `temperatureStep`, `temperatureDivisor`, `pruneThreshold`, `naturalWeight`, `lambdas` (an object
  with `lexical`, `structure`, `concept`, `bias` and `prior`), `maxIterations`, `tolerance`, `conceptsVersion`
- `evaluation`: `resamples`, `confidencePercent`, `bootstrapSeed`, `margin` (an object with `refits` and `seed`) and
  `gate` (an array of objects with `set` and `minAccuracyBasisPoints`)
- `prior`: `sha256`, `weightCount`, `scale`, `temperature`, `conceptsVersion`, `taggerVersion`, `featureSetVersion`,
  `trainerVersion`, `lambda`, `pruneThreshold`, `naturalWeight`, `dataSha256`, `lemmaCvCorrect`, `lemmaCvRows`,
  `lemmaCvBp`
- `inputs`: `dataSha256`, `featuresSha256`, `taggerVersion`, `featureSetVersion`, `modelFormatVersion`,
  `inventoryVersion`, `trainerVersion`,
  `conceptsVersion`, `conceptsSha256`, `conceptPriorSha256`, then `trainRows`, `trainUsed`, `trainSkippedUnaligned`,
  `trainSkippedSingleCandidate` and the four `dev` counterparts
- `result`: `temperature`, `devNaturalCorrect`, `devNaturalRows`, `devAllCorrect`, `devAllRows`, `devNaturalNllMicro`,
  `weightCount`, `groupCount`, `priorWeightCount`, `unconvergedGroups`, `maxGroupIterations`, `slowestGroup`,
  `imageBytes`, `imageSha256`

It is written with two-space indentation (`Utf8JsonWriter`, indented), LF line ends and no byte order mark, and ends
with a line feed. Counts are integers; the real-valued settings (the regularization strengths, the tolerance and the
prior's `lambda`) are JSON numbers written with the shortest round-trip form and the invariant culture; the temperature
of the result is written as a string with the round-trip format and the invariant culture. It holds no time stamp, host
name or duration, so the same record always renders to the same bytes and a committed record is comparable. The hashes
are lower-case hexadecimal. The record is data of the repository, but is not a hand-edited file: `train` writes it,
`train-prior` rewrites its `prior` block and `train --check` verifies it. Schema 5 differs from schema 4 in the `prior`
block only: the block is now a copy of the provenance that the prior file carries (it gains `scale`, `temperature`,
`conceptsVersion`, `taggerVersion`, `featureSetVersion` and `trainerVersion`, and its `dataSha256` is the data the prior
was fitted on, no longer the data at hand when the record was written). Schema 4 added `inputs.modelFormatVersion`,
which records the binary format version of the model file so that the record, the code
(`ModelBinaryFormat.FormatVersion`) and the model header can be compared; a record of schema 4 or 3 is refused and is
rewritten by `train`.

**Key Methods**:

- **FitSettings.Validate()** and **EvaluationSettings.Validate()**: check every value against its range (see
  *FitSettings Design* for the recipe; for the evaluation settings the ranges above); a value out of range is an
  `InvalidDataException` that names the setting
- **TrainingRecord.ToJson()**: renders the record as above
- **TrainingRecord.Parse(json)**: parses and validates a record: every member of the layout is required, the recipe and
  the evaluation settings are validated after reading. A null text throws `ArgumentNullException`. Malformed JSON, a
  missing or mistyped member (the message names the property), an unsupported schema version or a setting out of range
  is an `InvalidDataException` with a message that names the problem. The text must also be **canonical**: once the
  values are read, the record renders itself with `ToJson()` and the rendering must equal the input character by
  character, so an unknown, repeated or reordered property, other white space or indentation, CRLF or another line end,
  a missing or extra final line feed, another number format (`0.50`, `1e-05`, and `32.0`, `3.2e1`, `032` or `+32` for a
  whole number) or a string escape, and a byte order mark
  are all refused; the message names the first line that differs and does not echo the text
- **TrainingRecord.Load(path)**: reads a record file: the bytes are decoded as strict UTF-8 without dropping a byte
  order mark (the framework's text readers drop it, which would hide one), and the text is handed to `Parse`; invalid
  UTF-8 is an `InvalidDataException`. The commands read the record with `Load`

**Error Handling**: every defect of a record is an `InvalidDataException`; the JSON, format and lookup exceptions of
the parser are translated into it, with the original as the inner exception. Nothing else is caught. The commands treat
the exception as an input error (or, for `train --check`, as a stale record).

**Dependencies**: the framework only (`System.Text.Json`, invariant-culture formatting), and within the trainer
`FitSettings` (the recipe) and `HeteronymEvaluator.GateSets` (the known gate sets).

**Callers**: `ModelSelection` (the inputs and result it builds), `ConceptPrior` (`ToRecord`, the prior block),
`HeteronymEvaluator`, `QualityStudy` and `EvaluationRecord` (the evaluation settings), `TrainCommand`,
`TrainPriorCommand` and `EvaluateCommand` (writing, reading and verifying the record) and the unit tests.
