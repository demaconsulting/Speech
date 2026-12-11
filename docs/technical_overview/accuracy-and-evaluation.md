# Accuracy and Evaluation

This section collects the figures that the repository records for the English front end. Every figure is taken from a
committed evaluation record, which names the exact model and data it was measured on; when the model changes, the
record is regenerated and these figures must follow it. None of the figures is a listener's judgment: they are
agreement with labels or with reference engines, and their limits are stated with them.

## Heteronym Readings

The heteronym model is measured end to end through the real analyzer: a target word for which the analyzer emits no
reading counts as wrong. The baseline is the reading that the part-of-speech tag alone gives, which a reader gets from
the tagger for free (source: the Text.En evaluation record, [REF-3]).

| Set | Words | Model | Tag alone | Majority reading |
| --- | ---: | ---: | ---: | ---: |
| Natural holdout (a gate set) | 1,167 | 97.60% | 90.66% | 82.95% |
| Independent holdout, written blind by another model family (a gate set) | 1,972 | 97.21% | 91.23% | 51.32% |
| Development set (used to choose settings; optimistic) | 3,341 | 96.35% | 87.04% | 65.34% |

- **The statistical gate passed.** Each of four scored sets must reach a fixed floor, a promised minimum that is never
  lowered; added overlay rows and cue priors do not move it. The floors were derived once, from the seed spread of an
  earlier recipe (the mean minus two standard deviations over five seeds); the present fit is deterministic. A
  bootstrap margin (the whole model refitted ten times on resamples of the training rows) shows how far above the
  floors the model sits:

  | Gate set | Rows | Model | 95 percent interval | Floor | Margin: mean minus 2 SD of the refits |
  | --- | ---: | ---: | --- | ---: | ---: |
  | Regression overlay (goldens, analyzer tests, listening flags) | 641 | 98.44% | 97.35% to 99.38% | 96.01% | 96.27% |
  | Natural holdout | 1,167 | 97.60% | 96.04% to 98.99% | 95.20% | 95.42% |
  | Independent holdout | 1,972 | 97.21% | 96.45% to 97.92% | 94.83% | 96.23% |
  | Generalization set | 242 | 77.27% | 71.31% to 82.95% | 69.02% | 73.80% |

  A flip report lists every scored row whose reading a model change fixes or breaks, per word. On the natural holdout
  the improvement over the tag alone is +6.94 points with a 95 percent interval of +4.77 to +9.23 points (266 document
  clusters); it is reported, not gated.
- **Quality rule.** Besides the floors and the margin, every change is judged by the per-word flip report (a change to
  the rows of one word must list only that word), by an isolation test (an edit of one word changes the stored weights
  of that word alone) and, for the shared concept layer, by a cross-validation that holds out whole words (92.77
  percent).
- **Confidence.** On the natural holdout the reading was right for 99.16 percent of the words at a confidence of 0.90
  or more (1,063 of 1,072), for 84.00 percent between 0.60 and 0.90 (63 of 75) and for 65.00 percent below 0.60 (13 of
  20). A reading below 0.60 is right about two times in three.

### External Datasets

Two public datasets are used for evaluation only: they are fetched at evaluation time from pinned revisions, mapped to
the reading inventory by an id-only table and never committed (source: the external evaluation record, [REF-4]). They
cover only part of the inventory and follow their own labeling, so they are informational.

| Set | Words | Model | Tag alone |
| --- | ---: | ---: | ---: |
| WikipediaHomographData, evaluation split (headline) | 1,615 | 92.51% | 90.59% |
| WikipediaHomographData, training split | 14,487 | 92.16% | 89.74% |
| heteronym-bench | 299 | 97.32% | 80.27% |

### Evaluation Overlays

Two further sets measure the flagged sentences and unseen words and constructions (source: [REF-3]). Both are gate sets,
and nothing is trained on either:

- **The regression overlay** (641 sentences: listening flags, analyzer and golden test targets, the readings-golden
  sentences the model gets wrong, and selected training and development rows) is read correctly in 631 cases with the
  cue priors. Its golden *I read every night before bed.* allowed both readings, so it was split into a present and a
  past sentence; the model reads the present one, *Nowadays I read every night before bed.*, as past.
- **The generalization set** (242 sentences written blind by another model family around cue words and constructions
  that the training data does not contain) is read correctly in 187 cases, 77.27 percent, against 64.88 percent for the
  tag alone. New cue words and constructions are where the model is weakest, far below its 97.60 percent on the natural
  holdout.
- **Word classes were tried and not adopted.** Context features from word classes of a public-domain corpus gave no
  gain on the generalization set (−2.89 points against the same model without them, 95 percent interval −6.61 to +0.79),
  so they failed the criterion recorded before they were trained and were removed.

### Limits of This Evidence

- **The labels are not human-verified.** The reading of each natural sentence was chosen by a rule from the part of
  speech or by a language model, and model-written rows were audited blind by a second model. The accuracy is agreement
  with these labels.
- **The tagger saw part of the natural holdout.** Rule-labeled rows come from the corpora that the part-of-speech
  tagger was trained on, which flatters the tag-based features; the independent holdout agrees within about one point,
  but it is synthetic text.
- **Small counts.** A reading has few holdout rows, so a per-reading figure is noisy; the pooled figures weigh the
  common readings most.
- **Coverage.** The model decides 398 readings of 208 words of US English, one sentence at a time.
- **Repeated use.** The gate sets are read on every check, so they guard against regressions; only a fresh set gives an
  unbiased estimate for comparing methods. The rows added to repair two words (`bow`, `lead`) were written after failing
  sentences were known, so the gate counts are not independent of that repair.

## Pronunciation and Rendering

The phonemizer is measured against reference engines that a developer installs outside the repository: espeak-ng for
the Piper renderer and misaki for the Kokoro renderer. They are measurement oracles only; none of their output or data
is stored in the repository. Agreement with them is not the same as correctness, and the owner's listening verdict on
the blinded listening packs is still pending (source: the Phonemes.En gate summary, [REF-5]).

| Gate | Target | Measured | Result |
| --- | --- | --- | --- |
| Reading ids with a pronunciation | 100% | 863 of 863 | Pass |
| Piper and Kokoro symbols in the voice's table | 100% | 100% | Pass |
| Piper word match, sentences | 85% or more | 86.12% (held out 89.31%) | Pass |
| Piper word match, isolated words | 85% or more | 78.70% (held out 75.37%) | Below |
| Piper phoneme error rate | 8% or less | 3.01% (held out 2.47%) | Pass |
| Piper primary stress agreement | 90% or more | 95.90% (held out 98.10%) | Pass |
| Kokoro phoneme error rate | 6% or less | 2.00% weak forms, 4.88% full forms | Pass |

- **Isolated words.** The Piper isolated-word figure is below its target because the unstressed vowel that espeak-ng
  writes depends on the spelling, which the phones alone do not show; the sentence gate is met.
- **Deliberate departures.** Some listening fixes moved the Piper figures away from espeak-ng on purpose, for example a
  secondary stress on a weak function word that starts an utterance, which espeak-ng does not write, because the voice
  swallowed that word without it.
- **Morphology.** The suffix rules agree with the lexicon's own inflected entries for 97.38 to 99.59 percent of the
  words, depending on the ending. The derived forms (`-ness`, `-less`, `-ment`, `-able`, `-ence`, `-ance`) agree exactly
  with the lexicon's own words for 83 to 100 percent of the entries and beat the held-out letter-to-sound model on the
  same words (for example 20 of 22 `-able` words against 11); `-ful` and `-ible` gain too little and are not derived.
- **Unknown words.** The trained letter-to-sound model has a phoneme error rate of 11.59 percent on held-out
  dictionary words, against 25.53 percent for a rules baseline.
- **Readings golden.** The real analyzer chooses the intended reading in 393 of the 398 sentences of the readings
  golden; the 5 misses are pinned as forced readings rather than hidden.

## Speech Recognition: Short Isolated Answers

**Known limitation.** The streaming Nemotron recognition model, the ONNX Nemotron 3.5 model, may return no text for a
very short, one-word answer spoken on its own, such as "yes", "no"
or "okay". The project's evaluation of the model found this is a limitation of the model itself: it remained
with a complete end-of-speech flush, extra leading or trailing silence and a lossless capture pipeline, and the
560 ms chunk of the ONNX model is fixed by its export. The workarounds are to prompt for longer answers ("yes please")
or to confirm the choice through the user interface. A better solution is planned; the user guide's
speech-recognition chapter describes the limitation for application developers.
