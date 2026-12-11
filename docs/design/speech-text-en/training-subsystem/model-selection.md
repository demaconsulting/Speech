### ModelSelection

**Purpose**: Turn the per-headword fit into a model: fit every group with `HeteronymTrainer` around the frozen concept
prior, lay the stored weights out for the model writer, build the two model files (compressed and uncompressed) with the
pinned temperature and scale, and report how the model does on the development rows. Nothing is selected from the data:
the temperature is the recipe's pinned value, the regularization and pruning are settings, and the fit is exact and
deterministic. The development rows are only scored; they are never an input of the weights. No holdout set is read
here: the corpus does not contain one. The unit is the place where training becomes a model.

**Data Model**:

- `TrainedModel` (an internal sealed record): the `TrainingInputs`, the `TrainingResult`, the **uncompressed image**
  (the representation that is hashed and compared), the **compressed image** (the representation that is committed) and
  the `FitReport`
- `FitReport` (an internal sealed record): the `GroupFit` of every trained group in group order and the number of
  weights of the prior stored in the model; derived: the number of groups, the number of groups that did not converge (a
  successful training has none) and the most iterations of any group
- `ModelSelection` (an internal static class, stateless and thread-safe): `TrainerVersion` is the constant 3. It grows
  whenever the training algorithm changes the weights it learns; version 3 is the per-headword exact logistic fit around
  the frozen concept prior. It is recorded in every model header and in the training record

*The model.* The stored weights of every group that has at least one are the group inputs of
`HeteronymModelWriter.Compile`; the prior's entries come from `ConceptPrior.ToModelInput`. The model is compiled twice
with the inventory version, the settings' temperature (as the 32-bit float), the settings' scale, the group inputs, the
prior entries, the trainer version and the data hash (the SHA-256 of the exact bytes of the input files, written in the
32 header bytes at offset 64): once with a Deflate payload (the file that is committed) and once
without. The **uncompressed image** is hashed (`ImageSha256`) and compared, because the bytes of a Deflate stream depend
on the runtime's compression implementation and could differ between operating systems for the same weights; the weights
themselves never do. The weights do not depend on the row order of the training file, but the data hash does, so the
image of a reordered file differs from the original's in those 32 header bytes alone (the payload is equal); retraining
from the same bytes gives the same image.

*The development score.* The development rows that are aligned and have more than one candidate are scored with the
runtime's own model scoring (`HeteronymClassifier.ScoreModel`, which adds the group's weights and the prior's weights
and no curated cue bonus) on the loaded uncompressed image. The best candidate is the one with the greatest integer
score, a tie keeping the earlier candidate; the row is correct when that is the labeled reading. The result counts the
natural rows decided correctly and the natural rows scored (a row is natural when its source starts with `harvest-`) and
the same for all rows. The calibration loss is the sum over the natural development rows (all development rows when
there is no natural one; none when there is no row) of the negative log-likelihood of the labeled candidate at the
pinned temperature, from the integer scores:
`log(sum over candidates of exp((score - top) / divisor)) - (gold score - top) / divisor`, with `top` the greatest score
and the divisor the settings' unit (the scale times the temperature). It is computed with `DeterministicMath.Exp` and
`DeterministicMath.Log`, never `Math.Exp` or `Math.Log`, and recorded in millionths rounded half away from zero. It is a
measurement and not an input of anything.

*The result.* `TrainingResult` holds the temperature, the natural and all development rows correct and scored, the
calibration loss in millionths, the number of stored weights of the groups, the number of fitted groups, the number of
prior weights, the number of groups that did not converge, the most iterations of any group, the name of the first group
that took them (`-` when nothing was fitted), and the size and the SHA-256 (lower-case hex) of the uncompressed image.

**Key Methods**:

- **Train(corpus, settings, prior)**: null arguments throw `ArgumentNullException`; trains the groups (a setting out of
  range, a prior stored with another scale or temperature, a key collision or a group that did not converge is an
  `InvalidDataException` of the trainer), builds both images, scores the development rows and returns the `TrainedModel`
  with the inputs of `BuildInputs`
- **BuildInputs(corpus, prior)**: the `TrainingInputs` of a corpus and a prior: the data hash and the features hash, the
  tagger version, the feature-set version, the inventory version and the trainer version, the version and the SHA-256 of
  the embedded concept catalog, the SHA-256 of the prior file, and for the training and for the development file the
  rows, the rows used (aligned and ambiguous), the rows skipped because they are not aligned and the rows skipped
  because the form has one candidate reading. Null arguments throw `ArgumentNullException`
- **RowLoss** (private): the loss of one row as above

**Error Handling**: argument and settings errors as above. A writer or model-format failure is an `InvalidDataException`
of `HeteronymModelWriter` and propagates. The unit does no I/O.

**Dependencies**: `HeteronymTrainer` (and its `GroupFit`), `ConceptPrior`, `FitSettings`, `TrainingCorpus`,
`TrainingRecord` (`TrainingInputs` and `TrainingResult`), `DeterministicMath`, and from the HeteronymSubsystem
`HeteronymModel` (the writer and the loader), `HeteronymClassifier` (the model scoring), `ReadingInventory`,
`ConceptCatalog` and `HeteronymFeatureExtractor` (the feature-set version).

**Callers**: `TrainCommand` (the model to write and the model to compare), `QualityStudy` (the trainer version of the
refit images) and the unit tests.
