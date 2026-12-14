# Text.En Heteronym Model: Evaluation Record

This folder is the committed, deterministic evaluation record of the heteronym model that the
`DemaConsulting.Speech.Text.En` package embeds (`src/DemaConsulting.Speech.Text.En/Resources/heteronyms.bin`). It is
written by `evaluate --write` and verified by `evaluate --check` of the trainer
(`tools/DemaConsulting.Speech.Text.En.Trainer`), which recomputes every table from the committed model and data and
compares the bytes. The tables are integers (counts and basis points, where 10,000 basis points are 100 percent), so
the record is identical on every operating system. The protocol, the choices made on the development set and every run
of the gate are in `tools/DemaConsulting.Speech.Text.En.Trainer/RUN-LOG.md`; the settings and the model hash are in
`tools/DemaConsulting.Speech.Text.En.Trainer/training.json`.

The numbers below are for the model with the uncompressed image SHA-256
`f89d85c55ffc2c205c7b793eb2b0d655e09903d38f7091ccc05d0b22c98ea3be` (also `gate.tsv`): the four-layer model (the
tagger, the named concept catalog, the frozen shared concept prior and an exact per-headword fit; model format 2,
feature set 2, trainer version 3). If the model changes, the record is regenerated and these headline numbers must be
updated with it. The record was regenerated on 2026-12-10 for the model of the repair of `bow` and `lead` after the 16
rows that had been written after a gate read were removed from its training data (RUN-LOG entry "Heteronym model v2:
gate integrity"); the "previous" model of `gate-rows.tsv` and `flips.tsv` is the model of the record before this
regeneration (the repair model with those 16 rows, image `5bdd3ba8...`), so the flips below are the effect of removing
them. The flips of the whole change of model generation (the averaged perceptron before) are in the earlier version of
this record in the version history (commit `b89be0de`).

## What Is Measured

Each labeled sentence has one target word, a heteronym of the reading inventory, and the reading that word has there.
The evaluation runs the real analyzer on the sentence (`EnglishTextAnalyzer` with the embedded model, the same path a
host uses) and takes the `en.reading` annotation on the target word. A word for which the analyzer emits no reading
counts as wrong ("end to end"). Rows whose target is not exactly one token of the analyzer's own tokenization are
therefore counted wrong too; the holdout rows are all aligned.

Baselines:

- **Own part of speech.** The reading decided by the part of speech that the analyzer's tagger gives the word: the
  unique candidate whose part-of-speech hint contains the tag, otherwise the first candidate of the form. This is what
  a reader gets for free from the tagger, and the improvement over it is reported for every set.
- **Majority reading.** The reading that the form has most often in the training data (ties: the first candidate).
- **First candidate.** The first candidate of the form in the inventory order.

The improvement over the own-part-of-speech baseline comes with a 95 percent interval from a paired, document-clustered
bootstrap (10,000 resamples, seed 7): rows of one source document are resampled together, and each independent or
synthetic sentence is its own cluster. Every harvested sentence must name its source document; a harvested sentence
without one stops the evaluation instead of counting as its own cluster.

## Files

- `summary.tsv`: per set, the rows, accuracy, the three baselines, the improvement, its interval and the parity check
  of the trainer's own decisions against the analyzer's (0 mismatches on every set)
- `gate.tsv`: the statistical quality gate: the model image and the previous image, and per gate set the rows,
  clusters, correct rows, accuracy, 95 percent interval, threshold, fixed and broken flips and the decision, then the
  verdict (see "Quality Gate")
- `gate-rows.tsv`: every row of the four gate sets (ids only, no sentence) with its labeled reading, the reading of the
  previous model and the reading of the current one
- `flips.tsv`: the gate rows whose reading changed from the previous model, each `fixed`, `broken` or `changed`
- `by-source.tsv`: accuracy by the `source` of the rows (strata of the natural data)
- `per-reading.tsv`: accuracy by reading, lowest first
- `confidence.tsv`: accuracy by the confidence the analyzer reports
- `margin.tsv`: the bootstrap margin of the quality rule: per gate set, the rows, the fixed floor, the shipped model's
  correct count, the number of refits and the margin seed, the mean, the sample standard deviation and the mean minus
  two deviations of the refits (basis points), their fewest and most correct rows and every refit's count (see "Quality
  Gate"; information, not a gate)
- `overlay-rows.tsv`: every row of the two evaluation overlays (see below) with its labeled reading, the reading of the
  shipped model with its cue priors, the reading of the model alone and whether a cue prior acted on the row
- `curated-ablation.tsv`: per overlay slice, the accuracy with the cue priors and of the model alone, each with its
  clustered 95 percent interval, the paired cue effect with its interval, and the rows on which a cue acted and whose
  reading it changed

`summary.tsv`, `by-source.tsv`, `per-reading.tsv` and `confidence.tsv` list the overlays `generalization` and
`regression` after the three data sets, so the lines of the data sets are the same with or without the overlays; the
`source` of an overlay row is its stratum (for example `regression/listening/unseen` or
`generalization/novel-vocabulary/cue-unsolvable`).

## Quality Gate

The learned heteronym classifier is judged statistically, on four scored sets, not by a rule that every golden sentence
must come out right (owner decision D1, 2026-11-21; see `RUN-LOG.md`). The rule-based parts
(normalization, lexicon, rendering) stay strict pass or fail in their own tests. On each set the end-to-end accuracy
with the cue priors must reach the set's threshold, compared exactly as `correct × 10,000 ≥ threshold × rows`; any set
below its threshold fails the gate. The 95 percent clustered bootstrap interval of each accuracy (10,000 resamples,
seed 7) is reported and does not decide.

| Gate set | Rows | Clusters | Correct | Accuracy | 95 % interval | Threshold | Pass |
| --- | ---: | ---: | ---: | ---: | --- | ---: | --- |
| `regression` | 643 | 643 | 633 | 98.44% | 97.36% to 99.38% | 96.01% | yes |
| `holdout-natural` | 1,167 | 266 | 1,138 | 97.51% | 95.98% to 98.90% | 95.20% | yes |
| `holdout-independent` | 1,972 | 1,972 | 1,917 | 97.21% | 96.45% to 97.92% | 94.83% | yes |
| `generalization` | 242 | 64 | 187 | 77.27% | 71.31% to 82.95% | 69.02% | yes |

The `regression` set is the regression overlay: goldens, analyzer tests, listening flags and selected data rows.
**Verdict: pass.** The flip report against the previous model (the record before this one; `flips.tsv`) has, per set
(fixed / broken): `generalization` 0 / 0, `holdout-independent` 0 / 0, `holdout-natural` 0 / 1 and `regression` 0 / 0:
the one row `harvest-00483` (a natural sentence with *have him present fully the PR*, `present.verb` read as
`present.adj-noun`), the cost of the 38 rows of the seventh batch of the data (`present` and `resume`; the flip report
against the model before them lists only these two words, and its other fixes are in the training, development,
holdout-independent and regression sets). Against the committed model of the base of the branch
(the averaged perceptron) the shipped model has `generalization` 180 to 187, `holdout-independent` 1,884 to 1,917,
`holdout-natural` 1,125 to 1,139 and `regression` 625 to 633 right rows; the per-row flips of that change of generation
are in the RUN-LOG and in the earlier version of this record (commit `b89be0de`).

### How the Floors Work

Each threshold is a **fixed floor**: a promised minimum, not a statistic of the current performance, and it is **never
lowered**. The four floors were derived once, from an earlier recipe, as the floor of the mean minus two sample
standard deviations of the correct counts at five training seeds, as a share of the rows, in basis points (RUN-LOG
entry "Cleanup after PR B: the seed study and the gate thresholds"). The present fit is exact and has no seed, so
nothing is re-derived: a floor stays a plain number, mirrored in `EvaluationSettings.Default` of the trainer and in
`training.json`, and `train --check` fails when the two differ. Adding overlay rows, a cue prior or a training row does
not move a floor, and a model below a floor is not shippable. The regression overlay is not selected only for the
model's correct answers: it holds `forced` rows of the readings golden (misses of the shipped model at the time) and
the known misses of the lemma `id` and of `affects`.

The floors say what the shipped model must reach. A second question is whether the promise would also have held for a
model fitted on other draws of the same data. The **bootstrap margin** (`evaluate --margin`, `margin.tsv`) answers it:
the whole model is refitted 10 times (the number is in `training.json`; `--refits` takes 10 to 20) on resamples of the
training rows drawn with replacement inside every headword group (a deterministic stream keyed by the margin seed 7, the
refit and the group), each refit is scored end to end on the four gate sets like the shipped model, and the mean, the
sample standard deviation and the mean minus two deviations of the counts are listed next to the floor (basis points,
mean minus two deviations rounded down). A refit sees about 63 percent of the distinct training rows, so the refits are
pessimistic about the shipped model. The margin is information, not a gate; a reviewer reads it:

| Gate set | Floor | Shipped | Refit mean | SD | Mean minus 2 SD | Fewest and most correct of 10 |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| `regression` | 9,601 bp | 9,844 bp | 9,700 bp | 35 bp | 9,629 bp | 619 and 627 of 643 |
| `holdout-natural` | 9,520 bp | 9,751 bp | 9,659 bp | 64 bp | 9,531 bp | 1,115 and 1,140 of 1,167 |
| `holdout-independent` | 9,483 bp | 9,721 bp | 9,685 bp | 31 bp | 9,623 bp | 1,897 and 1,918 of 1,972 |
| `generalization` | 6,902 bp | 7,727 bp | 7,640 bp | 130 bp | 7,380 bp | 181 and 191 of 242 |

On every set the mean minus two deviations is above the floor, by 11 basis points on `holdout-natural` and 28 on
`regression` (the thin margins), by 140 on `holdout-independent` and 478 on `generalization`. The mean of the
refits is below the shipped model on every set, as expected for models that see fewer distinct rows.

Three more checks belong to the rule and are run when a change is made, not recorded here: the **per-headword flip
report** (`evaluate --flips-against <previous model>`) must list only the words the change was meant to touch, the
**isolation test** (an edit of the rows of one word changes the stored weights of that word and no other) is a unit test
of the trainer, and a change of the frozen shared layer is judged by the **held-out-lemma cross-validation** of the
concept prior (92.77 percent, 14,816 of 15,971 rows, recorded in `training.json`). The trainer's README describes the
workflow.

### Flip Report

`gate-rows.tsv` lists every row of the four gate sets with its labeled reading and the readings of the previous and the
current model; `flips.tsv` lists the rows that changed. The previous column rotates: on a first write it equals the
current one; a rewrite with the same model image keeps it; a new model image takes the committed current readings as
the previous ones. `evaluate --gate --model <candidate>` prints a candidate's flips against this record before anything
is committed. A pull request that changes the model justifies every `broken` row of the `listening` and golden origins.

## Headline Results

| Set | Words | Model | Own tag | Majority |
| --- | ---: | ---: | ---: | ---: |
| `holdout-natural` (266 documents; a gate set) | 1,167 | 97.60% (1,139) | 90.66% (1,058) | 82.95% (968) |
| `holdout-independent` (a gate set) | 1,972 | 97.21% (1,917) | 91.23% (1,799) | 51.32% (1,012) |
| `dev` (used to choose settings; optimistic) | 3,341 | 96.35% (3,219) | 87.04% (2,908) | 65.34% (2,183) |

The columns "Own tag" and "Majority" are the own-part-of-speech and majority-reading baselines, and the percent signs
are percentages of the words of the set. The `dev` set includes 198 single-candidate words and 3 words that are not
exactly one token, which the 3,140 aligned ambiguous rows of the training record leave out.

- **Improvement over the tag.** The improvement over the own-part-of-speech baseline on the natural holdout is +6.94
  points, with a 95 percent interval of +4.77 to +9.23 points (266 clusters). It is reported, not gated: the natural
  threshold (95.20 percent) is far above the tag alone (90.66 percent). The earlier gate (93.0 percent pooled on the
  natural holdout and this interval above zero) was retired with the statistical gate.
- **Cue priors.** The classifier adds nine kinds of fixed prior to the model's evidence (adjective, noun-form,
  past-time, context, auxiliary, postnominal, unit-modifier, fronted base-form and past-narrative cues; see
  *HeteronymClassifier Design*), written for sentences the owner flagged. What they change is in
  `curated-ablation.tsv`: on the generalization set they act on 19 rows and change 2 (the net effect is 0 rows), and the
  cue-unsolvable rows are untouched.
- **Margin.** Ten refits of the whole model on resamples of the training rows give a mean minus two deviations above
  every floor (`margin.tsv`; see "How the Floors Work"). The shipped model is the exact fit of all the rows; there is
  no seed to choose from. The recipe was chosen on the development set before any gate set was read, but the rows of
  the repair of `bow` and `lead` were not (see the limits below).
- **Confidence.** On the natural holdout the reading was right for 99.16 percent of the words at a confidence of 0.90 or
  more (1,063 of 1,072), for 84.00 percent between 0.60 and 0.90 (63 of 75) and for 65.00 percent below 0.60 (13 of
  20).
- **Weakest readings** (at least five words), natural holdout: `live.adj` 3 of 5, `august.month` 4 of 6,
  `mobile.movable` 4 of 6, `read.past` 14 of 17, `analysis.plural` 5 of 6, `reading.act` 25 of 29. Independent holdout:
  `august.name`, `bass.fish`, `number.noun`, `put.verb` and `sewer.seamstress` 2 of 5 each, `bow.weapon` 1 of 5,
  `concert.verb` and `read.present` 3 of 5. The complete ordered list is `per-reading.tsv`.

## Limits of This Evidence

State these with every figure from this record:

1. **The labels are not human-verified.** The reading of each natural sentence was chosen by a rule from the part of
   speech (rows whose `label_method` is `upos`) or by a language model (`llm`), and the model-written and model-labeled
   rows were audited blind by a second model. No human reviewed them. The accuracy is agreement with these labels.
2. **The tagger saw part of the natural holdout.** The rows labeled by rule come from sentences of the corpora on which
   the part-of-speech tagger itself was trained, so the tagger is nearly perfect on them and the features that depend on
   the tag are better there than on new text. The natural holdout therefore flatters the tag-based features. The
   independent holdout (raw sentences written blind by a different model family, never seen by the tagger) agrees
   within about one point, but it is synthetic text, not natural text.
3. **The improvement comes from the hard rows.** On the rule-labeled rows the baseline is near perfect by construction
   (the label is a function of the tag), so the whole improvement over the tag comes from the language-model-labeled
   rows, where the words need meaning rather than grammar (for `harvest-masc-llm`: 90.54 percent against 68.92 percent
   for the tag alone). Where the tag alone decides the reading, the model is sometimes worse than the tag:
   `read.past` (14 of 17, the tag alone gets 17) and `reading.act` (25 of 29, the tag alone gets 29).
4. **Small counts.** A reading has five rows in the independent holdout and few in the natural one; a per-reading
   figure is a few rows and is noisy. The pooled figures weigh the common readings most.
5. **Selection effects.** The settings (the regularization strengths, the pruning threshold, the weight of the natural
   rows and the catalog) were chosen on the development set by a pre-registered one-pass study with tie rules (see
   `RUN-LOG.md`, entry "Heteronym model v2: development study"), so its figures are optimistic; the temperature and the
   scale are pinned.
6. **Coverage.** The model decides 398 readings of 208 words of US English, one sentence at a time. A heteronym that is
   not in the inventory gets no reading, and the model does not read beyond the sentence.
7. **The gate sets are used repeatedly.** The holdouts and the generalization set are now non-regression gate sets,
   read on every check, and their per-row readings are committed (`gate-rows.tsv`, ids only). They no longer give an
   unbiased estimate for a comparison of methods; a later comparison (learned cue features, word vectors) uses a fresh
   set under a new pre-registration.
8. **The repair rows were written knowing failures.** The 44 rows of the fifth batch (`lead`, `mobile`) and the 87 rows
   of the sixth (`bow`, `lead`) were written after failing sentences were known: the 87 after the first read of the
   model v2 had shown rows of the same classes broken (`reg-0111`, `reg-0162`, `reg-0564`, `gen-0118`, `gen-0119`,
   `gen-0122`), and the gate sets were read three more times while the repair of `bow` and `lead` was chosen (the choice
   itself was made by development accuracy and the size budget, see `RUN-LOG.md`). Sixteen further rows, written after
   one of those reads had shown `gen-0118`, `gen-0122`, `gen-0145` and `hind-1175` still wrong, were removed again, and
   the model was retrained and read once more; the numbers above are for that model. The gate counts of the shipped
   model are still not independent of the repair, which is one more reason why the gate sets cannot give an unbiased
   estimate for a later comparison.

## Evaluation Overlays

Two sets beside the data files measure what the flagged sentences and unseen words and constructions get (see the data
README, "Evaluation Overlays"): the **regression overlay** (`regression.tsv`: owner-flagged sentences, analyzer and
golden test targets and selected training and development rows, each marked as seen or unseen in training) and the
**generalization set** (`generalization.tsv`: 242 rows written blind by another model family, frozen before any model
output on it existed, and checked new against the training and development data). Both are gate sets of the statistical
gate (see "Quality Gate"). The regression overlay has 643 rows (529 since the cleanup after PR B, plus three rows of the
auxiliary cue, four of the postnominal adjective cue, four of the unit-modifier cue, the known miss of `affects`, which
no cue applies to, nine rows of the read cues and the `reread` forms, nine rows of the material cue of the metal `lead`
and seventeen rows of the table and position cues of the line `row` and twelve rows of the structural cue of the guide
`lead`, and 53 rows of the lemma `id`: three listening frames, 47 held-out analyzer-test sentences, three of them known
misses of the model, and three readings-golden rows, and two listening flags of `present` and `resume`): the ambiguous
golden *I read every night before bed.* was forked into a present and a past sentence, and 9 formerly forced
readings-golden rows were added.

Each overlay is measured twice with the same shipped model on the same path:

- **with the cue priors**: the analyzer's reading, as for the data sets;
- **model only**: the reading the model's own weights choose for the same features without the nine hand-written cue
  priors (adjective, auxiliary, postnominal, unit-modifier, noun-form, past-time, context, fronted base-form and
  past-narrative cues). This is computed by the evaluation with the classifier's own scoring; the classifier and the
  model are unchanged.

Intervals are 95 percent percentile intervals of the clustered bootstrap (10,000 resamples, seed 7). A generalization
row resamples with its family (the cue or template family it was written from), a regression row alone. The cue effect
is the paired difference of the two accuracies. Every generalization row marked `cue_unsolvable=yes` is verified: none
of the adjective, auxiliary, postnominal, unit-modifier, past-time, fronted base-form, past-narrative or context cue
tests may fire on it, the noun-form prior may not be added to any of its candidates (whether or not it changes the
reading), and both readings must agree; otherwise the evaluation stops with a data error.

### Baseline of the Shipped Model (PR A)

Measured on 2026-11-21 with the shipped model (image SHA-256 `73de5a3f...3df0`, no word clusters) by
`evaluate --set regression --set generalization`, once, after the generalization set was frozen and its one defect fix
(the flag of `gen-0060`) was made; the figures were the ones of `curated-ablation.tsv` at that time (the regression
overlay then had 519 rows; the current figures are in `curated-ablation.tsv`). This was the PR A baseline of the
pre-registered criterion below. Percentages with their 95 percent intervals in brackets; the cue effect is the shipped
accuracy minus the model-only accuracy, in points.

**Generalization set** (242 rows; intervals clustered by family):

| Slice | Rows | Families | Correct | With cues | Model only | Cue effect | Cues |
| --- | ---: | ---: | ---: | --- | --- | --- | ---: |
| all | 242 | 64 | 177 / 178 | 73.14 [67.05, 79.10] | 73.55 [67.51, 79.34] | -0.41 [-1.29, 0.00] | 13, 1 |
| `novel-vocabulary` | 135 | 51 | 100 / 100 | 74.07 [65.22, 82.17] | 74.07 [65.22, 82.17] | 0.00 [0.00, 0.00] | 8, 0 |
| `novel-construction` | 107 | 39 | 77 / 78 | 71.96 [63.71, 80.00] | 72.90 [64.56, 81.00] | -0.93 [-3.30, 0.00] | 5, 1 |
| cue-unsolvable | 80 | 51 | 65 / 65 | 81.25 [71.79, 89.87] | 81.25 [71.79, 89.87] | 0.00 [0.00, 0.00] | 0, 0 |
| cue-solvable | 162 | 64 | 112 / 113 | 69.14 [61.44, 76.47] | 69.75 [62.33, 76.82] | -0.62 [-2.01, 0.00] | 13, 1 |

"Correct" is with cues / model only; "Cues" is the rows a cue prior acts on, then the rows whose reading it changes.
The own-part-of-speech baseline gets 157 of 242 (64.88 percent); the shipped model's improvement over it is +8.26
points [0.00, +16.53] over 64 families. Parity: 242 compared, none mismatched.
The one row whose reading a cue prior changes is `gen-0060` (*Beneath the pulley, the cord wound.*): the noun-form
cue turns the model's right `wind.coil` into `wound.injury`. The weakest readings are `tear.rip` (0 of 9), `bass.fish`
and `bass.music` (4 of 9 each) and `bow.weapon` and `content.satisfied` (5 of 9 each); the full list is
`per-reading.tsv`. The pre-registered guard of PR B is this shipped figure: 177 of 242 (73.14 percent).

**Regression overlay** (519 rows; each row its own cluster):

| Slice | Rows | Correct | With cues | Model only | Cue effect | Cues |
| --- | ---: | ---: | --- | --- | --- | ---: |
| all | 519 | 519 / 515 | 100.00 [100.00, 100.00] | 99.23 [98.46, 99.81] | +0.77 [+0.19, +1.54] | 37, 4 |
| seen in training | 25 | 25 / 24 | 100.00 [100.00, 100.00] | 96.00 [88.00, 100.00] | +4.00 [0.00, +12.00] | 18, 1 |
| unseen | 494 | 494 / 491 | 100.00 [100.00, 100.00] | 99.39 [98.58, 100.00] | +0.61 [0.00, +1.42] | 19, 3 |
| `listening` | 7 | 7 / 4 | 100.00 [100.00, 100.00] | 57.14 [14.29, 85.71] | +42.86 [+14.29, +85.71] | 6, 3 |
| `data-row` | 21 | 21 / 20 | 100.00 [100.00, 100.00] | 95.24 [85.71, 100.00] | +4.76 [0.00, +14.29] | 20, 1 |
| `analyzer-test` | 11 | 11 / 11 | 100.00 [100.00, 100.00] | 100.00 [100.00, 100.00] | 0.00 [0.00, 0.00] | 2, 0 |
| `golden-pipeline` | 37 | 37 / 37 | 100.00 [100.00, 100.00] | 100.00 [100.00, 100.00] | 0.00 [0.00, 0.00] | 2, 0 |
| `golden-readings` | 382 | 382 / 382 | 100.00 [100.00, 100.00] | 100.00 [100.00, 100.00] | 0.00 [0.00, 0.00] | 4, 0 |
| `golden-sentences` | 61 | 61 / 61 | 100.00 [100.00, 100.00] | 100.00 [100.00, 100.00] | 0.00 [0.00, 0.00] | 3, 0 |

The own-part-of-speech baseline gets 471 of 519 (90.75 percent; improvement +9.25 [+6.74, +11.75]); parity 519
compared, none mismatched. The four rows the cue priors change are three owner-flagged listening sentences
(`minute.tiny`, `wound.injury` and `tear.rip`, the sentences the priors were written for) and one `read.past` data row;
the model alone gets each of them wrong.

**Reading the baseline.** The cue priors were written for the flagged sentences and fix exactly those; on the blind
generalization set they act on 13 rows and change one, for the worse. The rows the curated cues cannot solve score
higher (81.25 percent) than the others (69.14 percent), so that subset is not harder for the model alone. The
generalization accuracy of the shipped model (73.14 percent) is far below its holdout accuracy (96.32 percent): new cue
words and constructions are where the model is weak, which is what the word-cluster features of PR B were meant to
address.

## Word Clusters (PR B): Negative Result

Word classes from Brown clustering of a pinned public-domain corpus were tried as context features (PR B) and **not
adopted**: they failed the criterion below, which was recorded before any model with word clusters was trained. The
clustering code, the cluster table and its record were removed (owner decision D3, 2026-11-21). The corpus downloader,
the per-book pins (`cluster-sources.tsv`), the leakage audit and the evaluation-set tooling are kept for later features
(the trainer's `corpus` command). The procedure, the read and the diagnosis are in `RUN-LOG.md` (entries "PR B: ...").

**Read 1** (the only read; generalization set, 242 rows, end to end; A is clusters on, B clusters off, both with the
curated cue priors, seed 1):

| Measure | Value | Required | Met |
| --- | --- | --- | --- |
| A | 179 of 242 (73.97%) | | |
| B | 186 of 242 (76.86%) | | |
| Difference A minus B | **−289 basis points** (−7 rows) | at least +300 | **no** |
| 95% family-clustered interval (64 families) | **−661 to +79 basis points** | lower bound above 0 | **no** |
| Mean difference over seeds 1 to 5 | +91 basis points (−289, +331, +248, +289, −124) | above 0 | yes |
| Generalization of A | 179 of 242 | at least 177 | yes |

The guards also failed: model A got four guarded regression rows wrong (`reg-0013`, `reg-0014`, `reg-0050`,
`reg-0166`). No second read was taken, because no candidate met the bar on the development set and the regression
overlay. The generalization set has been read once for this comparison; by owner decision D1 it is now a gate
(non-regression) set, and a later comparison uses a fresh set.

**The criterion as recorded** (2026-11-20; the same text, with the protocol of the generalization set, is in
`RUN-LOG.md`):

- **Models.** A is PR B's final pipeline with the committed 512-class word table. B is the identical pipeline (same
  data, settings, curated-feature configuration and training seed 1) with an empty table. Both are evaluated end to end
  through the analyzer on `generalization.tsv`.
- **Primary endpoint.** The difference of accuracy, A minus B, in basis points, with a 95 percent interval from the
  paired percentile bootstrap that resamples whole families (the `family` column, the cue and template family of a row;
  10,000 resamples, seed 7).
- **Pass** if and only if the difference is at least +300 basis points (3.0 points) and the lower bound of the interval
  is above zero; the mean difference over training seeds 1 to 5 must also be above zero.
- **Reported, not gating.** The difference on the `novel-vocabulary`, `novel-construction` and cue-unsolvable subsets,
  and a 2 by 2 ablation (clusters off or on, by the curated cue features off or on) on the generalization set, the
  regression overlay (seen and unseen rows) and the development set, with the main effect of the clusters and their
  interaction with the curated cues.
- **Guards.** The legacy natural holdout stays at or above 1,123 of 1,167; every golden test passes, including the 385
  end-to-end rows of `readings-golden.tsv`; the final model's generalization accuracy is at least the PR A baseline of
  the shipped model.
- **Discipline.** The generalization set is read once for the comparison, with all four models in one run. A data or
  setting change after that read voids the result. More than 512 clusters need a development-set benefit measured
  before the read. A procedural amendment logged in `RUN-LOG.md` on 2026-11-21, before any PR B training, makes this
  concrete without changing the criterion: during PR B development, candidate models live at scratch paths and are
  evaluated only on the development set and the regression overlay
  (`evaluate --model <file> --set dev --set regression`), never on the generalization set or the natural holdout and
  never with `evaluate --write` or `--check`.
  No candidate model is committed before the read is logged, because CI's `evaluate --check` evaluates the committed
  model on every set. The read is one run of the four ablation models and seeds 1 to 5; the final commit's
  `evaluate --write` must reproduce its figures, and an accidental early read is logged and disclosed.

## Planned Fresh Natural Audit Set

The natural holdout above was seen by the upstream part-of-speech tagger, and earlier gate runs informed decisions. A
fresh audit set is planned (not built yet): about 1,200 natural rows stratified by lemma, drawn with a recorded seed
from public-domain documents published in 1929 or earlier that are in neither the tagger's corpora nor the
word-cluster corpus, labeled blind by two language-model families with adjudication, frozen before its first use and
read once. The existing natural holdout stays a gate set of the statistical gate (threshold 95.20 percent).
