# Text.En Heteronym Model: External Evaluation Record

This folder is the committed, deterministic record of the evaluation of the embedded heteronym model
(`src/DemaConsulting.Speech.Text.En/Resources/heteronyms.bin`) on two **external, evaluation-only** datasets: Google's
WikipediaHomographData (WHD) and the English read set of heteronym-bench. It is written by
`evaluate-external --fetch --write` and verified by `evaluate-external --check` of the trainer
(`tools/DemaConsulting.Speech.Text.En.Trainer`). The tables are integers (counts and basis points, where 10,000 basis
points are 100 percent), so the record is identical on every operating system. It holds **only numbers, the pinned
revisions, set and stratum names and our own reading ids**. No sentence, target word, label or other text of either
dataset is in this folder, in the repository or in the model. The model under test is the embedded model with the
uncompressed image SHA-256 `5bdd3ba8bcd85efb6600254214840c8c7b26bfbedde3528c891dd6ba3bad3d59` (`sources.tsv`); if the
model changes, the record is regenerated and the numbers below must be updated with it. The record was regenerated on
2026-12-10 for the four-layer model (named concept catalog, frozen shared concept prior, exact per-headword fit; model
format 2, feature set 2, trainer version 3). Against the record of the previous model (a candidate-restricted averaged
perceptron), `whd-eval` fell from 1,502 to 1,494 right rows of 1,615, `whd-train` rose from 13,278 to 13,349 of 14,487
and `bench` from 279 to 291 of 299 (`RUN-LOG.md`, entry "Heteronym model v2: records, runtime and what was dropped").
Nothing of the model, the data or the recipe was chosen from these numbers, and the model was frozen before the record
was produced.

The numbers here are **informational**. They never gate a build, and no setting of the model was chosen from them (see
"Discipline" below). The in-domain evidence and the quality gate are in `docs/evaluation/text-en/README.md`.

## Reproducing the Record

The datasets are fetched on demand into the git-ignored cache `data/text-en/external/` from commit-pinned archives and
verified against per-file SHA-256 pins (`tools/DemaConsulting.Speech.Text.En.Trainer/external-sources.json` and
`external-files.tsv`). Nothing is downloaded without `--fetch`, and a file that does not match its pin is never
evaluated.

```text
dotnet run -c Release --project tools/DemaConsulting.Speech.Text.En.Trainer -- evaluate-external --fetch --write
dotnet run -c Release --project tools/DemaConsulting.Speech.Text.En.Trainer -- evaluate-external --check
```

The first command needs network access once, takes about a minute and writes this folder.
The second verifies the committed files against a fresh evaluation and exits with code 1 when they differ. Neither
command runs in the build or in continuous integration.

## What Is Measured

The evaluation converts each external row to the trainer's own row format at evaluation time, maps its label to one of
our reading ids, and then evaluates exactly as the in-domain record does: the real analyzer runs on the sentence with
the embedded model, and the `en.reading` annotation on the target word is compared with the mapped reading. A word for
which the analyzer emits no reading counts as wrong.

- **WHD.** The `train` and `eval` files of the pinned revision. The offsets in these files are UTF-8 byte offsets and
  the fields are quoted; both are handled (the converter checks that every converted span is the row's homograph). The
  label of a row is its WHD word id, mapped by the committed id-to-id file `data/text-en/whd-mapping.tsv`.
  **`whd-eval` is the headline set** (1,615 rows). `whd-train` (14,487 rows) is a second, larger sample of the same
  distribution: it is the training split of WHD, but the model never saw it, so it is evaluation data here too.
- **heteronym-bench.** The English read set of the pinned revision (566 items). The 267 items that the benchmark copied
  from WHD are skipped as `duplicate-of-whd` (they are WHD sentences and are already in the WHD sets), leaving the
  299 items written for the benchmark (`bench-v1` and `bench-claude_v2` strata). The benchmark labels its readings with
  its own keys; `data/text-en/bench-mapping.tsv` maps each key of its 30 words to one of our reading ids.
- **Clusters.** WHD rows of one sentence resample together in the bootstrap (WHD has no article id). Each bench item is
  its own cluster.
- **Baselines.** The own-part-of-speech, majority-reading and first-candidate ("always default") baselines are those
  of the in-domain record. The majority baseline is computed from our training file, not from WHD.
- **Intervals.** 95 percent intervals from the same bootstrap (10,000 resamples, seed 7): one for the accuracy itself
  and one for the improvement over the own-part-of-speech baseline.
- **Determinism.** The model is one deterministic fit of the training data (no seed, no sampling), so the record holds
  one result per set and no seed study; the number of rows right is the number the shipped model gets. External rows
  are never read by the training.

## Files

- `sources.tsv`: the model image, the bootstrap settings and, per source, the repository, the pinned commit, the number
  and size of the pinned files, the listing hash and the license statement
- `conversion.tsv`: per set, the rows read and used, the rows skipped by reason, the non-ASCII rows, the converted and
  repaired offsets, the rows whose sentence equals a training or development sentence (kept), and the aligned and
  covered counts
- `summary.tsv`: per set, the accuracy with its interval, the three baselines, the improvement over the
  own-part-of-speech baseline with its interval, and the parity of the trainer's own decisions against the analyzer's
- `by-source.tsv`, `per-reading.tsv`, `confidence.tsv`: accuracy by stratum, by reading (lowest first; our reading ids)
  and by the confidence the analyzer reports

## Headline Results

| Set | Rows | Model (95% interval) | Own tag | Majority | Always default |
| --- | ---: | ---: | ---: | ---: | ---: |
| `whd-eval` (headline) | 1,615 | 92.51% (91.21 to 93.75), 1,494 right | 90.59% | 69.66% | 66.75% |
| `whd-train` | 14,487 | 92.14% (91.70 to 92.58), 13,349 right | 89.74% | 70.00% | 68.04% |
| `bench` (299 items) | 299 | 97.32% (95.32 to 99.00), 291 right | 80.27% | 36.12% | 43.81% |

- **WHD eval.** The embedded model reads 92.51 percent of the 1,615 rows as the mapped reading, 1.92 points more than
  the own-part-of-speech baseline (95 percent interval +0.56 to +3.34 points; the lower bound is above zero) and 22.85
  points more than always choosing the majority reading. The model is lower than on our in-domain holdouts (97.60
  percent natural, 97.31 percent independent): this is the cost of a change of domain and of label conventions (see
  the limits), and it is the number to quote for text that does not look like our training data. It is 8 rows (0.49
  points) lower than for the previous model (93.00 percent), inside the interval of either figure; `whd-train` is 71
  rows (0.49 points) higher and `bench` 12 items higher, so the change of model generation is not a loss on this domain
  as a whole, but `whd-eval`, the headline set, did not improve.
- **Determinism.** The record holds one result per set; there is no seed and no spread. The width of the intervals is
  the only measure of the sampling of the rows.
- **Rows with no reading.** 25 of the 1,615 WHD eval rows (1.5 percent; 314 of 14,487 on `whd-train`) are not exactly
  one token of the analyzer's own tokenization, so no reading is emitted and they count as wrong. On the 1,590 aligned
  rows the accuracy is 94.0 percent. The parity check has 0 mismatches and 0 suppressed rows on every set.
- **Confidence.** On `whd-eval` the reading is right for 97.38 percent of the rows at a confidence of 0.90 or more
  (1,377 of 1,414), for 68.87 percent between 0.60 and 0.90 (104 of 151) and for 52.00 percent below 0.60 (13 of 25);
  the 25 rows with no reading are the stratum `none`. The same picture holds on `whd-train` and `bench`
  (`confidence.tsv`); it is the evidence for the provisional low-confidence threshold of 0.60, which this change does
  not alter.
- **Weakest readings** on `whd-eval` (at least five rows): `minute.time` 2 of 9 (the tag baseline gets all 9),
  `axe.tool` 2 of 6 (the tag baseline gets all 6), `tear.rip` 3 of 9, `upset.noun` 3 of 7, `read.present` 3 of 6,
  `wind.coil` 3 of 5, `pasty.noun` 4 of 7, `rodeo.event` 5 of 10 and `conjugate.adj-noun` 5 of 9. The complete ordered
  list is `per-reading.tsv`. Several of these (`minute.time`, `axe.tool`) are words where the own-part-of-speech
  baseline is better than the model; the in-domain record shows the same for `read.past`.
- **Skipped rows.** The committed mappings cover every row: 0 rows skipped for an unmapped label, an unknown form, a
  reading that is not a candidate of the form or bad offsets, in every set. The only skips are the 267 benchmark items
  that duplicate WHD. The skip machinery exists to catch drift of the upstream files or of the mappings, which a
  `--check` would then report.
- **Overlap with training.** 0 evaluated sentences equal a training or development sentence after normalization
  (`conversion.tsv`).

## Limits of This Evidence

State these with every figure from this record:

1. **WHD is Wikipedia text.** The sentences are Wikipedia prose; our training and development text is MASC, other open
   sentence corpora, synthetic and language-model-written sentences. The figures measure a shift of domain, and the
   model was not tuned for it. They do not say how the model performs on speech-style, conversational or
   domain-specific text.
2. **The mapping is ours.** WHD labels are human-annotated word ids; the mapping to our reading ids is ours. It maps
   326 WHD ids to 318 readings (8 pairs of ids share a reading), so the accuracy is accuracy at the granularity of our
   readings, not of WHD's word ids. A different split of the readings would give different figures.
3. **Coverage.** WHD covers 162 homographs and heteronym-bench 30 words; our inventory has 207 words. The external
   figures say nothing about the 45 extension words that neither dataset has, and `bench` contains 59 of the readings.
4. **Label quality differs.** WHD labels are human-annotated. The 299 evaluated bench items were written by a language
   model and their labels were not human-verified, and the benchmark is recent and small: its interval is wide.
5. **Intervals are by sentence.** WHD has no article id, so the bootstrap resamples whole sentences rather than
   articles. Sentences of one article are correlated, so the WHD intervals may be a little too narrow.
6. **WHD train and eval are not independent samples of the model's performance.** Both come from one source and one
   annotation process; `whd-train` mostly serves as a larger sample with a tighter interval.
7. **The tagger is a dependency.** The part-of-speech tagger the analyzer uses was trained on its own corpora, which are
   not WHD; its provenance is outside this evaluation.
8. **No dataset is in the repository.** The sentences are CC BY-SA licensed text; the record is a set of numbers
   derived from them and quotes none. The two mapping files are our own ids (CC0).

## Discipline

External numbers are never used to choose a setting, a training row, a threshold or a model. This record was produced
once, after the model was frozen (run date and command in `tools/DemaConsulting.Speech.Text.En.Trainer/RUN-LOG.md`).
If a later change is motivated by these figures, the external sets are no longer independent for that model, and the
record must say so.
