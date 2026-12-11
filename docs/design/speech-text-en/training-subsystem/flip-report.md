### FlipReport

**Purpose**: Make the churn of a change of the model reviewable per headword. A model is the sum of independent
per-headword fits over one frozen shared layer, so a change meant to touch one word (rows of that word edited, the rest
of the recipe, the prior and the catalog unchanged) must change the decisions of that word's group only: every other
group's weights are bit-identical, and so are its decisions. The flip report is the evidence for that claim, and the way
to see the effect of a deliberate change of the shared layer (a new prior, a new concept catalog, a new tagger), which
does touch many words: the model-only decisions that differ between a previous and a current model on every training,
development and gate row, listed per headword. It is informational and never fails.

**Data Model** (all internal; immutable after construction):

- `FlipRow(Headword, Gold, Previous, Current)`: the decision of one row under the two models: the headword group (the
  group name, the smallest lemma that shares the written form), the labeled reading id and the reading id each model
  chooses.
- `HeadwordFlips(Headword, Fixed, Broken, Changed)`: the rows that became right, that became wrong and that went from
  one wrong reading to another wrong reading, for one headword in one set.
- `SetFlips(Set, Rows, Headwords)`: the set name, the number of rows compared and the `HeadwordFlips` of the headwords
  that have at least one changed decision, in ordinal order of the name; the totals `Fixed`, `Broken` and `Changed` are
  the sums over the headwords.
- `FlipReport`: the `SetFlips` of every set in report order, and `ChangedHeadwords`, the distinct headwords with a
  changed decision in any set, in ordinal order.

**The decision.** Both models are loaded (`HeteronymModel.Load`) and wrapped in a `HeteronymClassifier` over the corpus
inventory. For an aligned row that has more than one candidate (`IsAligned` and `IsAmbiguous` of the prepared row) the
decision of a model is the candidate with the highest integer score of the row's own features over the model's weights
(`HeteronymClassifier.ScoreModel`, the scoring the classifier itself uses, with no curated cue prior), a tie going to
the earlier candidate in the candidate order. The model alone is compared, not the analyzer's end-to-end readings, so a
cue or a replacement can neither hide nor add a flip; the gate's own `FLIP` lines (against the committed record) show
the end-to-end change of the gate rows. The rows' features are those of the current extractor and catalog, so both
models must have been trained for the current feature set.

**Classification.** `Tally(set, rows)` classifies each row with
`HeteronymEvaluator.ClassifyFlip(gold, previous, current)`: `fixed` (the previous reading was wrong and the current is
the labeled one), `broken` (the previous was right and the current is not), `changed` (both wrong and different); a row
whose two decisions are equal is not a flip. The counts are added per headword in a sorted dictionary of the headword
names (ordinal), and only headwords with at least one flip are kept. `SetFlips.Rows` is the number of rows compared,
flipped or not.

**Compute(corpus, evaluator, gateSets, previous, current).** Returns the report for the sets `train` and `dev` of the
corpus, then each gate set in the given order, whose prepared rows come from `HeteronymEvaluator.PreparedRows` (a data
file or the labeled rows of an overlay set). A model that does not load or does not fit the build is an
`InvalidDataException`.

**Print(previousPath, currentPath, output).** Writes lines that start with `evaluate: FLIPS-AGAINST`:

1. `model-only decisions of <current> against <previous>, per headword`
2. for each set: `<set>: <rows> rows, fixed <f>, broken <b>, changed <c>, <k> headwords changed`, followed by one line
   `<set> <headword>: fixed <f>, broken <b>, changed <c>` for each changed headword in ordinal order
3. `headwords changed (<k>): <names separated by comma and blank>` for all sets together, or `headwords changed: none`.

**Error Handling**: null arguments throw `ArgumentNullException`; the `InvalidDataException`s of the model loader and of
the evaluator's set reading propagate to the command, which reports them as an input error. The report itself never
fails on a difference: a flip is information.

**Dependencies**: `HeteronymEvaluator` (`ClassifyFlip`, `PreparedRows`), `QualityStudy` (the `MarginGateSet` that names
a gate set and its rows), `TrainingCorpus` (the rows and the inventory), `HeteronymClassifier` and `HeteronymModel` of
the library.

**Callers**: `EvaluateCommand` (`--flips-against`) and the unit tests.
