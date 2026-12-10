### QualityStudy

**Purpose**: Show how far above its fixed floors the shipped model sits, by the bootstrap margin study of the quality
rule. The whole heteronym model is refitted several times on resamples of the training rows, taken inside every headword
group, and each refit is scored end to end on the gate sets exactly as the gate scores the shipped model; the counts of
the refits give, per gate set, a mean, a sample standard deviation and the mean minus two deviations, which a reviewer
reads next to the floor. The study is **information, not a gate**: the fixed floors decide whether the shipped model
passes. It answers a different question: whether the promise would also have held for a model fitted on other draws of
the same data. A refit sees only about 63 percent of the distinct rows (the share of a set of `n` rows that a sample of
`n` draws with replacement touches is `1 - (1 - 1/n)^n`, about 0.632), so the refits are pessimistic about the shipped
model.

**Data Model** (all internal; the records are immutable):

- `MarginSetResult(Set, Rows, ThresholdBasisPoints, Counts)`: the margin of one gate set: the set name, its rows
  (positive), its fixed floor in basis points and the rows each refit decides correctly end to end, in refit order (at
  least two). It computes the statistics below from the counts.
- `MarginReport(Refits, Seed, Sets)`: the number of refits, the seed of the resampling and the `MarginSetResult` of
  every gate set, in the order of the gate thresholds.
- `MarginGateSet(Set, Rows)`: a gate set to score: its name and, for an overlay set, its labeled rows (null for a set
  that is a data file).
- `MarginStudy`: an internal static class with `Multiplicities`, `RoundedSquareRootOfRatio` and `Run`.

**Resampling (decision).** Inside every headword group, the group's training rows that carry signal, in canonical
content order, are drawn with replacement as many times as the group has rows; the multiplicity of a row is how often it
was drawn, and a row drawn zero times leaves that refit. `Multiplicities(seed, refit, group, rows)`:

1. If `rows` is 0 the result is empty.
2. Let `key` be the first eight bytes, read as a little-endian unsigned 64-bit integer, of the SHA-256 of the UTF-8 text
   `margin`, a line feed, the decimal margin seed, a line feed, the decimal refit number (counted from 1), a line feed
   and the group name.
3. Start a `DeterministicRandom` (SplitMix64) with `key` as the seed and make `rows` draws, each `NextInt(rows)`: an
   unbiased value in `[0, rows)` (a 64-bit draw below `2^64 mod rows` is rejected and redrawn; otherwise the value is
   the draw modulo `rows`). The multiplicity of row `j` is the number of draws that gave `j`; the multiplicities sum to
   `rows`.

The stream of a group therefore depends on the margin seed, the refit number and the group's name, and on nothing else:
no other group, no earlier draw, no file position and no machine. **Each group is independent of any other**, so editing
the rows of one headword never changes the resample of another, and with the same seed and refit the refitted weights of
every other headword are bit-identical (verified for the fit in the tests listed in *QualityStudy Verification*). The
frozen prior is kept and every other setting of the recipe is the shipped one; a refit with every multiplicity 1 is the
ordinary fit.

**Run(corpus, fit, prior, evaluator, settings, gateSets, refits, progress).** `refits` must be
`EvaluationSettings.MarginRefitsMinimum` to `MarginRefitsMaximum` (10 to 20), else `ArgumentOutOfRangeException`.

1. Prepare every gate set once, sequentially (`HeteronymEvaluator.PrepareGateSet`), so that the scoring only reads the
   evaluator's cache; this also fixes the rows of each set.
2. For `refit` = 1 to `refits`: fit every group with `HeteronymTrainer.Train` and the multiplicities of
   `Multiplicities(settings.MarginSeed, refit, group, rows)`, compile the groups and the frozen prior to an uncompressed
   model image with the temperature and scale of the recipe, score every gate set with
   `HeteronymEvaluator.CountCorrect` (the gate sets in parallel), append the counts, and write one progress line
   `evaluate: margin refit <r>/<refits>: <set> <correct>/<rows>; ... (fit <s> s, score <s> s)` (the timings are for
   the reader and never reach a record).
3. For each gate set return a `MarginSetResult` with the set's rows, its floor from `settings.GateThresholds` (0 when
   the settings name none) and the counts, and the `MarginReport` with `refits` and `settings.MarginSeed`.

A refit whose solver does not converge, or a gate set that cannot be scored, is an `InvalidDataException`.

**Statistics (exact formulas).** For a set with `N` rows and `n` counts `c_i` (`n >= 2`), let `S1 = sum(c_i)`,
`S2 = sum(c_i^2)` and `Q = n * S2 - S1^2` (all in `Int128`). Every statistic is in basis points of the rows (10,000
times a fraction of `N`):

- **Mean**: `10,000 * S1 / (n * N)`, rounded half away from zero (`HeteronymEvaluator.RoundBasisPoints(S1, n * N)`).
- **Sample standard deviation** (divisor `n - 1`): the exact value is `s_bp = 10,000 * s / N` with
  `s^2 = Q / (n * (n - 1))`, that is `s_bp^2 = 10^8 * Q / (n * (n - 1) * N^2)`. It is rounded to the nearest integer
  with halves up: the largest integer `x >= 0` with `(2x - 1)^2 * den <= 4 * num` for `num = 10^8 * Q` and
  `den = n * (n - 1) * N^2` (`RoundedSquareRootOfRatio`, which starts from a floating-point estimate and then corrects
  it with exact integer comparisons in both directions, so the floating-point value never decides the result).
- **Mean minus two deviations**: the largest integer `t >= 0` with `t <= 10,000 * (m - 2 s) / N`, where `m = S1 / n`.
  With `D = 10,000 * S1 - n * t * N` the condition is `D >= 0` and `(n - 1) * D^2 >= 4 * 10^8 * n * Q`; the search
  starts at the floor of the mean, `floor(10,000 * S1 / (n * N))`, walks down to the first `t` that holds and gives 0
  when none does. It is therefore rounded **down** and never negative, so it never claims more than the counts show.
- The fewest and the most correct rows, and the number of refits.

For counts that do not vary `Q = 0`, so the deviation is 0 and the mean minus two deviations is the floor of the exact
mean (the mean itself is rounded to the nearest basis point).

**Floor comparison.** The report carries the fixed floor beside the statistics (`ThresholdBasisPoints`); the comparison
is the reviewer's: a mean minus two deviations at or above the floor says the promise held with room under resampling,
one below the floor says a model fitted on other draws of the same rows could have missed it. No field or exit code is
derived from the comparison. `EvaluateCommand` prints the floor with the statistics and `EvaluationRecord` writes it
into `margin.tsv`.

**Error Handling**: null arguments throw `ArgumentNullException`; a refit count out of range throws
`ArgumentOutOfRangeException`; a negative number of rows for `Multiplicities` throws `ArgumentOutOfRangeException`; the
`InvalidDataException`s of the trainer (a group that does not converge, two features sharing a key) and of the evaluator
(an unknown set, a malformed file) propagate to the command, which reports them as an input error. Not thread-safe (the
evaluator caches prepared sets); the scoring inside one refit runs the gate sets in parallel after they were prepared.

**Dependencies**: `HeteronymTrainer` (`Train` with a multiplicity function), `HeteronymEvaluator` (`PrepareGateSet`,
`CountCorrect`, `RoundBasisPoints`), `DeterministicRandom`, `ConceptPrior` (the frozen prior), `FitSettings`,
`EvaluationSettings` (from `TrainingRecord`), `TrainingCorpus`, `ModelSelection` (the trainer version stored in the
model) and `HeteronymModelWriter` (the model image), and the `LabeledRow` of the overlay rows.

**Callers**: `EvaluateCommand` (`Run`), `FlipReport` (`MarginGateSet`), `EvaluationRecord` (`MarginReport` and
`MarginSetResult`) and the unit tests.
