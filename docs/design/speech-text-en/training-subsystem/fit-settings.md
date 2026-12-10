### FitSettings

**Purpose**: Hold the recipe of the fit in one place: the numbers that, with the data and the frozen concept prior,
determine every weight of the model, and the one way an experiment may change them. The unit holds `FitSettings` and
`Regularization` (the recipe and its strengths) and `FitOverrides` (the text form of the experiment overrides of the
`train` and `train-prior` commands). The shipped model is trained with `FitSettings.Default`; the training record pins
the recipe it was trained with, and `train --check` compares it with the committed model.

**Data Model**:

- `Regularization` (an internal sealed record, immutable): the L2 strength of each class of feature and of the shared
  prior: `Lexical`, `Structure`, `Concept`, `Bias` and `Prior`. Every strength must be finite, greater than 0 and at
  most 1,000,000: greater than zero is what makes the fitted objective strictly convex and its optimum unique. The
  default is `Lexical` 0.5, `Structure` 1, `Concept` 0.3, `Bias` 0.1 and `Prior` 10
- `FitSettings` (an internal sealed record, immutable): `Scale`, `TemperatureStep`, `TemperatureDivisor`,
  `PruneThreshold`, `NaturalWeight`, `Lambdas` (the `Regularization`), `MaxIterations`, `Tolerance` and
  `ConceptsVersion`. The derived `Temperature` is `TemperatureStep / TemperatureDivisor` as a 32-bit float, and `Unit`
  is `Scale * Temperature` as a double, computed exactly as the classifier converts a log-odds bonus into an integer
  score
- `FitOverrides` (an internal static class, stateless and thread-safe): the option names, the checks of the text of a
  value and the application of the overrides to a recipe

*The pinned recipe (`FitSettings.Default`).* The values were chosen on the development set by the pre-registered study
recorded in `RUN-LOG.md` (heteronym model v2); none of them is chosen from the data by the trainer.

| Setting | Value | Meaning |
| --- | --- | --- |
| `Scale` | 64 | stored units per unit of log-odds, before the temperature |
| `Temperature` | 392 / 20 | the calibration temperature 19.6, pinned (the cue bonuses scale with it) |
| `PruneThreshold` | 30 | a stored weight of magnitude 30 or less is dropped |
| `NaturalWeight` | 2 | a natural (harvested) row counts twice in the fit |
| `Lambdas.Lexical` | 0.5 | the words around the target and its form (they can memorize a sentence) |
| `Lambdas.Structure` | 1 | the context shape and the parts of speech (one shared strength) |
| `Lambdas.Concept` | 0.3 | the concept features of a word's own fit |
| `Lambdas.Bias` | 0.1 | the per-word bias of a reading (almost free) |
| `Lambdas.Prior` | 10 | the weights of the shared concept prior (strong shrinkage) |
| `MaxIterations` | 2000 | the solver's cap per headword group and for the prior (see below) |
| `Tolerance` | 1e-4 | the largest absolute gradient component accepted as converged |
| `ConceptsVersion` | current | the catalog the recipe is for; `train --check` compares it |

The temperature is the step 392 over the divisor 20, a 32-bit float. The stored integer of a fitted weight is
`round(w * Unit)`; with the defaults the unit is `64 * 19.6f`, 1254.4 stored
units per unit of log-odds. The prior's offsets divide by the same unit, so the prior and the weights are on one scale.
The iteration cap is about four times what the slowest group of the committed data needs (about 520 iterations to reach
the tolerance), so a data edit does not make a group fail to converge while a defect still does.

*Regularization classes.* `Regularization.For(kind)` maps the family of a feature (`FeatureKind`, from the extractor's
`KindOf(template)`) to its strength: `Bias` to `Bias`, `Lexical` to `Lexical`, `Concept` to `Concept`, and both
`Structure` and `Pos` to `Structure`. The lexical class is the words around the target, their bigrams, neighbor endings,
the bag of words and the previous word with the target; the part-of-speech class is the tagger's tags of the target and
its neighbors; every other template is structure.

*Overrides.* The ten override names, in the order the usage text lists them, are `--scale`, `--prune`,
`--natural-weight` and `--max-iterations` (whole numbers) and `--tolerance`, `--lambda-lexical`, `--lambda-structure`,
`--lambda-concept`, `--lambda-bias` and `--lambda-prior` (real numbers). The temperature and the concepts version have
no override, and names that are no setting of the recipe (for example `--seed`, `--hash-bits`, `--max-epochs`,
`--row-order`) are not
names. The commands write an override as `--name value`, `--name=value` or `name=value` and hand this unit the name with
its dashes and the value as text. A whole number is digits only (`NumberStyles.None`) that fit a 32-bit integer; a real
number is digits with an optional decimal point and an optional exponent, no sign and no separator, finite; both are
read with the invariant culture, so an experiment never depends on the culture of the machine.

**Key Methods**:

- **Regularization.For(kind)**: the strength of a family; an undefined family throws `ArgumentOutOfRangeException`
- **Regularization.Validate()** and **FitSettings.Validate()**: check every range (scale 1 to 1,000,000, temperature
  numerator 1 to 100,000, divisor 1 to 1,000,000, prune threshold 0 to 1,000, natural weight 1 to 100, iteration limit 1
  to 1,000,000, tolerance greater than 0 and at most 1 and finite, concepts version 1 to 65,535, each strength as above)
  and throw `InvalidDataException` with a message that names the setting
- **FitOverrides.IsOverride(name)**: true for exactly the ten names
- **FitOverrides.Check(name, value)**: null when the text has the form its setting needs, otherwise a problem text that
  names the option
- **FitOverrides.Apply(settings, overrides)**: applies each override to the setting it names, leaves every other setting
  as it was, validates the result and returns it; no overrides return the recipe unchanged. A name that is no setting is
  an `InvalidDataException` naming it; a value outside its range is the `InvalidDataException` of `Validate`; a null
  argument throws `ArgumentNullException`. The value of each override must have passed `Check`

**Error Handling**: as above. A range error is an `InvalidDataException` and the commands turn it into the usage error
exit code. Nothing is swallowed and the unit does no I/O.

**Dependencies**: from the HeteronymSubsystem, `FeatureKind` and `ConceptCatalog.Version` (the default concepts
version); the framework (number parsing with the invariant culture).

**Callers**: `HeteronymTrainer`, `ConceptPriorTrainer`, `ConceptPrior` (the check that a prior was stored with the
recipe's scale and temperature), `ModelSelection`, `TrainingRecord` (which pins the recipe), `TrainCommand` and
`TrainPriorCommand` (the overrides), `QualityStudy` and the unit tests.
