### HeteronymTrainer

**Purpose**: Fit the weights of the heteronym model: for every headword group, an exact L2-regularized multinomial
logistic regression over that group's training rows, quantized to 16-bit integers and pruned. The unit makes no choice
from the development set and uses no random number; the weights of a group are a function of the group's own rows, the
frozen concept prior and the fit settings, and of nothing else. That isolation is the design constraint the unit serves:
a data round on one word cannot move the decisions of another.

**Data Model**:

- `HeteronymTrainer` (an internal sealed class): the corpus, the validated `FitSettings`, the `ConceptPrior`, the
  concept catalog (the embedded one unless a test passes another), the role of every reading, the readings of every
  group in ordinal order of their reading ids, and the training rows that carry signal grouped by headword group, each
  group's rows in the canonical order. The state is read-only after construction, so one instance fits any group any
  number of times and is thread-safe
- `GroupFit` (an internal sealed record): the result for one group: the group index and name (its smallest lemma), the
  number of rows fitted, the number of parameters, the number of stored (non-zero) weights, the solver's `SolverStop`,
  its iteration count and largest gradient component, the **weights hash** (the SHA-256, lower-case hex, of the stored
  weights in canonical order: for each weight the UTF-8 bytes of its reading id, the 32-bit key and the 16-bit weight,
  both little-endian) and the `ModelGroupInput` the model writer takes (`null` when no weight is stored). `Converged` is
  true when the stop reason is `Converged`. The weights hash is the identity the isolation checks compare

*Group.* A group is the set of lemmas whose readings share a written form (the inventory takes the union over the forms
table and names the group by its smallest lemma). Every candidate of a form lies in one group, so every row belongs to
exactly one. Only rows that are aligned and have more than one candidate carry signal and are fitted; the other rows
change nothing.

*Canonical order.* The fit is a function of the set of rows. The rows of a group are sorted by content with ordinal
comparison of the row id, the labeled reading id, the sentence, the span start, the span end and the source (equal rows
have equal features and weight, so their order cannot matter). The parameters are sorted by (reading rank, key), where a
reading's rank is its position among the group's reading ids in ordinal order, and the parameters of one candidate are
listed in increasing index. A shuffled or reversed `train.tsv` therefore gives the same fitted weights (every group's
stored weights, byte for byte, and the prior weights). The model header and the record carry the SHA-256 of the exact
bytes of the input files, so the whole image of such a model differs from the original's in the 32 header bytes of the
data hash and nowhere else; the claim is the weights, not the hash of the input.

*Model.* The parameters of a group are one weight for each pair of a candidate reading and a feature key that some row
can use. The features of a row are those of the extractor (feature set 2: the per-word templates, each conjoined with
the candidate reading, plus one feature per active concept), extracted again with an observer so that each feature keeps
its template and arguments. The score of a candidate is the sum of the weights of the row's features (a feature that
occurs twice counts twice, as at run time) plus a fixed offset: the frozen prior's weight sum for the candidate's role
over the concepts that hold, divided by the unit (the scale times the temperature) to give log-odds; the prior being
empty gives offset 0. The labeled reading is the gold candidate. A row counts `NaturalWeight` times when its source
starts with `harvest-` and once otherwise, and in a bootstrap refit it counts that weight times its multiplicity. The
penalty of a parameter is half the strength of its feature family times its square (see *FitSettings Design*): the
family is taken from the template (`HeteronymFeatureExtractor.KindOf`). The objective, its gradient and the algorithm
that minimizes it are those of *LogisticSolver Design*; it is strictly convex, so its optimum is unique.

*Quantization.* A fitted weight `w` is stored as `round(w * unit)` with halves away from zero, clamped to -32767..32767
(the format cannot store -32768), and set to zero, and so not stored, when its magnitude is at most the prune threshold.
A weight that is NaN or an infinity is never quantized, and neither is a weight whose product with the unit is not
finite or exceeds `MaxScaledMagnitude` (the 32-bit range, 2,147,483,647) although both factors are finite: that is a
diverged fit, not a saturated weight, and it must not be clamped to the largest stored weight (see *Error Handling*). A
scaled value inside that bound but beyond 32767 is a plausible saturated weight and is clamped as above.

**Key Methods**:

- **HeteronymTrainer(corpus, settings, prior, catalog)**: null arguments throw `ArgumentNullException`; the settings are
  validated (`InvalidDataException` naming the setting) and the prior must have been stored with the settings' scale and
  temperature (`ConceptPrior.RequireStoredWith`, `InvalidDataException`; an empty prior is held to them too, only the
  in-memory `ConceptPrior.None` has none). Computes the roles, the readings of every group and the rows by group in
  canonical order
- **TrainedGroups**: the groups with at least one row that carries signal, in group order
- **CompareRows(a, b)** (static): the canonical row order above; null rows throw `ArgumentNullException`. The prior
  trainer sorts its rows with it too
- **Quantize(weight, unit, pruneThreshold)** (static): the stored integer of a fitted weight as described above; a
  weight or unit that is NaN or an infinity, or a product `weight * unit` that is not finite or larger than
  `MaxScaledMagnitude` in magnitude, throws `ArgumentOutOfRangeException`; the
  prior trainer quantizes its weights with it too
- **FitGroup(group, multiplicity)**: fits one group from its own rows. A group without rows gives an empty fit that has
  converged, with no weight. For a bootstrap refit `multiplicity(name, rowCount)` returns for each row, in canonical
  order, how often it counts; a row with 0 leaves the fit, and a group left without a row gives the empty fit; a result
  that is not one non-negative number per row is an `ArgumentException`. Then the features of every row are extracted
  again with a `FeatureRecorder`, checked against the prepared row's keys (a difference is an
  `InvalidOperationException`: the extractor or the catalog changed since the corpus was prepared) and audited for key
  collisions with a `FeatureKeyAudit` (two different features with one key are an `InvalidDataException`); the
  parameters and logistic rows are built, `LogisticSolver.Solve` runs, and the solution is quantized and pruned into the
  stored weights in canonical order. A solver that stopped short of the tolerance is reported in the result and not
  thrown, so a caller can examine it
- **Train(multiplicity)**: fits every trained group (in parallel, since the groups share nothing) and returns the fits
  in group order. An exception of a group is reported as the one of the lowest group index, so the error never depends
  on scheduling; afterwards a group that did not converge is an `InvalidDataException` that gives the number of such
  groups and names up to five with their stop reason and gradient, the tolerance and the iteration limit

**Error Handling**: null arguments throw `ArgumentNullException`; settings out of range, a prior stored with another
scale or temperature, a key collision and an unconverged group throw `InvalidDataException`; a non-finite weight or
unit, or a scaled weight that overflows or is beyond the 32-bit range, given to `Quantize` throws
`ArgumentOutOfRangeException`; a row without a classifier context, features that differ from the prepared row's, or a
label that is not a candidate throw `InvalidOperationException` (a defect or a stale corpus, never a data condition);
invalid multiplicities throw `ArgumentException`. Nothing is swallowed and the unit does no I/O.

**Dependencies**: `TrainingCorpus` (the prepared rows and the inventory), `FitSettings` and `Regularization`,
`ConceptPrior`, `LogisticSolver`, `FeatureKeyAudit` and `FeatureRecorder`, and from the HeteronymSubsystem
`HeteronymFeatureExtractor` (the extraction and the feature family of a template), `ConceptCatalog`, `ReadingInventory`
and the model writer's input records (`ModelGroupInput`, `ModelWeightInput`).

**Callers**: `ModelSelection` (the fit of every group), `QualityStudy` (the bootstrap refits, with multiplicities),
`ConceptPriorTrainer` (the canonical row order and the quantization) and the unit tests.
