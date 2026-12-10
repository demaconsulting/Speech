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
`73de5a3f74e34b9373d165e4bedd603988e5d1d81bab36fb6c3ab6444f603df0` (also `gate.tsv`). If the model changes, the record
is regenerated and these headline numbers must be updated with it.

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
- `seeds.tsv`: the correct counts on every gate set of models trained with five seeds and the same settings, end to end
  as the gate scores them, with mean, minimum, maximum and `threshold_by_rule`, the value the gate's rule gives for this
  study (informational: the promised thresholds are in `gate.tsv` and do not move with it)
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
must come out right on the shipped seed (owner decision D1, 2026-11-21; see `RUN-LOG.md`). The rule-based parts
(normalization, lexicon, rendering) stay strict pass or fail in their own tests. On each set the end-to-end accuracy
with the cue priors must reach the set's threshold, compared exactly as `correct × 10,000 ≥ threshold × rows`; any set
below its threshold fails the gate. The 95 percent clustered bootstrap interval of each accuracy (10,000 resamples,
seed 7) is reported and does not decide.

| Gate set | Rows | Clusters | Correct | Accuracy | 95 % interval | Threshold | Pass |
| --- | ---: | ---: | ---: | ---: | --- | ---: | --- |
| `regression` | 641 | 641 | 625 | 97.50% | 96.26% to 98.60% | 96.01% | yes |
| `holdout-natural` | 1,167 | 266 | 1,125 | 96.40% | 94.51% to 98.14% | 95.20% | yes |
| `holdout-independent` | 1,972 | 1,972 | 1,884 | 95.54% | 94.62% to 96.40% | 94.83% | yes |
| `generalization` | 242 | 64 | 180 | 74.38% | 68.25% to 80.33% | 69.02% | yes |

The `regression` set is the regression overlay: goldens, analyzer tests, listening flags and selected data rows.
**Verdict: pass, with no flip.** The record of the new lemma `id` (listening finding `L122-23`): the three readings of
`id` were trained as rows after the 19,865th row of `train.tsv`, which the row order `positional-then-keyed` visits as a
perceptron of their own, so every weight, the selected epoch (1) and the temperature (19.6) of the earlier model are
unchanged; the flip report is empty in all four gate sets (no `fixed` and no `broken` row), and the 53 new regression
rows have no previous reading (47 are read right, six are known misses: the fresh held-out sentences of `id` that the
model reads with the wrong sense, see the trainer's `RUN-LOG.md`). The regression accuracy fell from 98.30 to 97.50
percent only because of those rows (578 of 588 before). The verdict of the entry before, kept for the record: the model
was the one of the first record of the statistical gate (its weights unchanged by the read forms; only the hash of the
data that it records changed). The flip report had one row, the natural holdout row `harvest-u00042` (*I read that
article in the Times ... and thought it was going to be a hoax*, labeled `read.past`), which the past-narrative cue now
reads right (`fixed`, no `broken` row); the `hind-1488` flip of the previous record (the postnominal adjective cue) is
now part of the committed readings. The new regression rows `reg-0549` to `reg-0557` (the read cues and the `reread`
forms) have no previous reading and are all read right, and the ungrammatical readings-golden sentence of `reg-0532` was
replaced after review under the new id `reg-0536`, because an id is never reused for another sentence.

### How the Thresholds Were Derived

Each threshold is a **promised minimum**, not a statistic of the current performance. It is derived as the recipe's
typical score minus a margin: the floor of the mean minus two sample standard deviations of the correct counts of the
recipe at the training seeds 1 to 5 (only the seed changes), as a share of the rows, in basis points, **when the
training recipe is deliberately set or changed**. A model of the recipe's quality falls below it in about 2.5 percent of
training runs (normal approximation). For five values every value lies within 1.789 standard deviations of their mean
(Samuelson's inequality), so at the moment of derivation every one of the five seeds passes, the shipped seed 1
included; the thresholds need no tuning. Later changes that are not a recipe change do not re-derive or lower a
threshold: adding overlay rows (known misses such as `reg-0548` included) or changing a cue prior moves the rule's value
in `seeds.tsv` (`threshold_by_rule`, informational only) but not the promise. A seed that would fall below the promised
minimum is simply not shippable. The rule was fixed in `RUN-LOG.md` before the seed study ran, and the study was run
once (`evaluate --seeds`, entry "Cleanup after PR B: the seed study and the gate thresholds"):

| Gate set | Seeds 1 to 5 (correct) | Mean | Sample SD | Threshold |
| --- | --- | ---: | ---: | ---: |
| `regression` (588) | 578, 569, 570, 575, 557 | 569.8 | 8.04 | 9,601 bp |
| `holdout-natural` (1,167) | 1,125, 1,115, 1,130, 1,133, 1,130 | 1,126.6 | 7.09 | 9,520 bp |
| `holdout-independent` (1,972) | 1,884, 1,913, 1,916, 1,906, 1,888 | 1,901.4 | 14.59 | 9,483 bp |
| `generalization` (242) | 180, 184, 184, 184, 173 | 181.0 | 4.80 | 6,902 bp |

The study at the current record, after the lemma `id` was added (informational, no threshold is changed; the seeds 2 to
5 train the same prefix order with a different seed and the rows after the prefix share a few hash buckets with the
earlier model, so they moved by at most 3 rows; the shipped seed 1 not at all): regression (641) 625, 618, 617, 622, 604
(the rule gives 9,377 bp, seed 5 with 604 of 641, 94.23 percent, would not pass 96.01 percent, as before),
holdout-natural 1,125, 1,115, 1,130, 1,133, 1,131 (9,531 bp), holdout-independent 1,884, 1,913, 1,913, 1,906, 1,887
(9,494 bp) and generalization 180, 184, 183, 184, 173 (7,086 bp), the counts of `seeds.tsv`.

The thresholds live in `EvaluationSettings.Default` of the trainer and in `training.json`; `train --check` fails when
the two differ. The regression overlay is not selected only for the shipped model's correct answers: it holds 8 `forced`
rows of the readings golden (the shipped model's misses) and the present fork of the ambiguous golden, which the shipped
model reads wrong. The regression counts are those after the ungrammatical `nominate.adj` sentence of `reg-0532` was
replaced (by `reg-0536`); before that the seed study gave 9,603 basis points (see `RUN-LOG.md`). The table shows the
study after the three rows `reg-0537` to `reg-0539` were added with the auxiliary cue (all five seeds read them right,
so every count rose by 3) and the four rows `reg-0540` to `reg-0543` were added with the postnominal adjective cue (all
five seeds read them right, so every count rose by 4), the four rows `reg-0544` to `reg-0547` were added with the
unit-modifier cue, and the row `reg-0548` was added separately as the known miss of `affects`, which no cue applies to
(the shipped seed 1 reads `reg-0548` wrong and the other four right; the counts of the seeds 1 to 5 rose by 4, 4, 3, 4
and 3): the rule now gave 9,570 basis points for 541 rows on the regression set and 9,487 on the independent holdout
(the postnominal cue fixed one of its rows for seed 1 only), while the recorded thresholds stay 9,601 and 9,483, because
adding rows and a cue prior are data and code changes and not a recipe change. The nine rows `reg-0549` to `reg-0557` of
the read cues and the `reread` forms were added last: the counts of the seeds 1 to 5 rose by 9, 8, 9, 8 and 8 (540, 538,
537, 538, 527; for the seeds 2, 4 and 5 a new row or a row that the cues touch is read wrong), and the natural holdout
row `harvest-u00042` is read right by seed 1 only (1,124 of 1,167), so the rule now gives 9,558 basis points for 550
rows on the regression set, 9,487 on the independent holdout and 9,523 on the natural holdout, and the recorded
thresholds are unchanged. The nine rows `reg-0558` to `reg-0566` of the material cue of the metal `lead` were added
after that, and the cue fixes three rows of the other gate sets for every seed (`gen-0147`, `hind-1172`,
`harvest-u01169`; the metal `lead` read as the guide): the counts of the seeds 1 to 5 rose by 9, 8, 9, 9 and 8 on the
regression set (549, 546, 546, 547, 535), by 1, 1, 1, 0 and 2 on the generalization set, by 1, 1, 2, 1 and 2 on the
independent holdout and by 1 on the natural holdout, so the rule now gives 9,545 basis points for 559 rows on the
regression set, 9,494 on the independent holdout, 9,532 on the natural holdout and 6,989 on the generalization set; the
recorded thresholds are unchanged. The seventeen rows `reg-0567` to `reg-0583` of the table and position cues of the
line `row` were added after that and no row of the other gate sets changes (the cues touch none of them): the counts of
the seeds 1 to 5 rose by 17, 17, 17, 16 and 14 on the regression set (566, 563, 563, 563, 549; the seeds 4 and 5 read a
new row or a row that the cues touch wrong), so the rule now gives 9,502 basis points for 576 rows on the regression
set; the other three sets and the recorded thresholds are unchanged. The twelve rows `reg-0584` to `reg-0595` of the
structural cue of the guide `lead` (the possessed, indefinite and leash uses) were added last, and the cue fixes two
rows of the generalization set (`gen-0138` and `gen-0140`, the guide read as the metal) for seed 1 and the same or one
more for the others: the counts of the seeds 1 to 5 rose by 12, 6, 7, 12 and 8 on the regression set (578, 569, 570,
575, 557; the other seeds read some of the new rows wrong) and by 2, 1, 1, 2 and 2 on the generalization set (180, 184,
184, 184, 173), and not at all on the two holdouts, so the rule now gives 9,416 basis points for 588 rows on the
regression set and 7,082 on the generalization set (the rule is a promised minimum only when a recipe is derived, and
the recorded 6,902 stays below it). **The regression threshold is above the rule's current value** (9,601 against
9,416), as since the known miss `affects`, and that is by decision: the threshold is a promised minimum, and the overlay
rows and cue priors added since the derivation do not lower it. The shipped seed 1 passes with 578 of 588 (98.30
percent); seed 5 with 557 of 588 (94.73 percent) would not pass 96.01 percent and is therefore not shippable as it
stands, so the statement "every seed passes" held when the thresholds were derived and holds now for the three other
sets only. Only a deliberate recipe change re-derives the thresholds: run `evaluate --seeds` once, log it before
anything else, and update `EvaluationSettings.Default`, `training.json` and the record together (see `RUN-LOG.md`).

### Flip Report

`gate-rows.tsv` lists every row of the four gate sets with its labeled reading and the readings of the previous and the
current model; `flips.tsv` lists the rows that changed. The previous column rotates: on a first write it equals the
current one; a rewrite with the same model image keeps it; a new model image takes the committed current readings as
the previous ones. `evaluate --gate --model <candidate>` prints a candidate's flips against this record before anything
is committed. A pull request that changes the model justifies every `broken` row of the `listening` and golden origins.

## Headline Results

| Set | Words | Model | Own tag | Majority |
| --- | ---: | ---: | ---: | ---: |
| `holdout-natural` (266 documents; a gate set) | 1,167 | 96.40% (1,125) | 90.66% (1,058) | 82.01% (957) |
| `holdout-independent` (a gate set) | 1,972 | 95.54% (1,884) | 91.23% (1,799) | 51.37% (1,013) |
| `dev` (used to choose settings; optimistic) | 3,235 | 95.30% (3,083) | 88.56% (2,865) | 65.87% (2,131) |

The columns "Own tag" and "Majority" are the own-part-of-speech and majority-reading baselines, and the percent signs
are percentages of the words of the set.

- **Improvement over the tag.** The improvement over the own-part-of-speech baseline on the natural holdout is +5.57
  points, with a 95 percent interval of +3.16 to +8.15 points (266 clusters). It is reported, not gated: the natural
  threshold (95.20 percent) is far above the tag alone (90.66 percent). The earlier gate (93.0 percent pooled on the
  natural holdout and this interval above zero) was retired with the statistical gate.
- **Adjective cue.** The classifier adds a fixed prior to an adjective reading after a degree adverb or next to a
  coordinated adjective (see *HeteronymClassifier Design*; added 2026-11-20 for the flagged *very minute and clear*).
  For the shipped model it changed no decision on the development set (it raised the confidence of 22 words, all already
  right) or on either holdout; the accuracies above are unchanged, and the record changed only in the confidence strata
  and in three seed models' independent-holdout counts (one word fewer each).
- **Noun-form, past-time and context cues.** Three more priors of the classifier (see *HeteronymClassifier Design*;
  added 2026-11-20 for the flagged *a knife wound or a deep muscle tear*). For the shipped model they changed no
  decision on the development set or on either holdout; externally `whd-eval` gained 1 row, `whd-train` 8 and `bench` 1
  (`tear.rip` and `wound.injury`), and no reading lost a row (see `RUN-LOG.md`).
- **Seeds.** Five training runs with seeds 1 to 5 and the same settings give 95.46 to 97.00 percent on the natural
  holdout (mean 96.43) and 95.49 to 97.06 percent on the independent holdout (mean 96.35). The shipped model is seed 1,
  chosen before any holdout was evaluated, not the best seed.
- **Confidence.** On the natural holdout the reading was right for 99.33 percent of the words at a confidence of 0.90 or
  more (1,036 of 1,043), for 74.76 percent between 0.60 and 0.90 (77 of 103) and for 47.62 percent below 0.60 (10 of
  21).
- **Weakest readings** (at least five words), natural holdout: `live.adj` 3 of 5, `read.past` 11 of 17,
  `analysis.plural` 4 of 6, `august.month` 4 of 6, `reading.act` 21 of 29, `row.line` 6 of 8, `use.habitual` 6 of 8.
  Independent holdout: `bass.fish` 0 of 5, `sewer.seamstress` 0 of 5, `number.noun` 1 of 5, `august.month` 2 of 5,
  `bow.weapon` 2 of 5, `frequent.verb` 2 of 5, `put.verb` 2 of 5. The complete ordered list is `per-reading.tsv`.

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
   rows, where the words need meaning rather than grammar (for `harvest-masc-llm`: 84.46 percent against 68.92 percent
   for the tag alone). Where the tag alone decides the reading, the model is sometimes worse than the tag:
   `read.past` (11 of 17, the tag alone gets 17) and `reading.act` (21 of 29, the tag alone gets 29).
4. **Small counts.** A reading has five rows in the independent holdout and few in the natural one; a per-reading
   figure is a few rows and is noisy. The pooled figures weigh the common readings most.
5. **Selection effects.** The settings (the pruning threshold, the weight of the natural rows, the number of epochs and
   the confidence calibration) were chosen on the development set, so its figures are optimistic. The selection was a
   pre-registered rule that picked its winner by one row (1,267 against 1,266 of 1,301 natural development rows); a
   neighboring setting is a little better on all development rows. The rule was applied as written.
6. **Coverage.** The model decides 398 readings of 208 words of US English, one sentence at a time. A heteronym that is
   not in the inventory gets no reading, and the model does not read beyond the sentence.
7. **The gate sets are used repeatedly.** The holdouts and the generalization set are now non-regression gate sets,
   read on every check, and their per-row readings are committed (`gate-rows.tsv`, ids only). They no longer give an
   unbiased estimate for a comparison of methods; a later comparison (learned cue features, word vectors) uses a fresh
   set under a new pre-registration.

## Evaluation Overlays

Two sets beside the data files measure what the flagged sentences and unseen words and constructions get (see the data
README, "Evaluation Overlays"): the **regression overlay** (`regression.tsv`: owner-flagged sentences, analyzer and
golden test targets and selected training and development rows, each marked as seen or unseen in training) and the
**generalization set** (`generalization.tsv`: 242 rows written blind by another model family, frozen before any model
output on it existed, and checked new against the training and development data). Both are gate sets of the statistical
gate (see "Quality Gate"). The regression overlay has 641 rows (529 since the cleanup after PR B, plus three rows of the
auxiliary cue, four of the postnominal adjective cue, four of the unit-modifier cue, the known miss of `affects`, which
no cue applies to, nine rows of the read cues and the `reread` forms, nine rows of the material cue of the metal
`lead` and seventeen rows of the table and position cues of the line `row` and twelve rows of the structural cue of the
guide `lead`, and 53 rows of the lemma `id`: three listening frames, 47 held-out analyzer-test sentences, six of them
known misses, and three readings-golden rows): the ambiguous golden *I read every night
before bed.* was forked into a present and a past sentence, and 9 formerly forced readings-golden rows were added.

Each overlay is measured twice with the same shipped model on the same path:

- **with the cue priors**: the analyzer's reading, as for the data sets;
- **model only**: the reading the model's own weights choose for the same features without the nine hand-written cue
  priors (adjective, auxiliary, postnominal, unit-modifier, noun-form, past-time, context, fronted base-form and
  past-narrative cues). This is computed by
  the evaluation with the classifier's own scoring; the classifier and the model are unchanged.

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
