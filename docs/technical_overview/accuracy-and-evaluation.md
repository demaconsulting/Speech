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
| Natural holdout (a gate set) | 1,167 | 96.40% | 90.66% | 82.01% |
| Independent holdout, written blind by another model family (a gate set) | 1,972 | 95.54% | 91.23% | 51.37% |
| Development set (used to choose settings; optimistic) | 3,235 | 95.30% | 88.56% | 65.87% |

- **The statistical gate passed.** Each of four scored sets must reach a promised minimum. The thresholds were derived
  from the seed spread of the recipe when it was deliberately set (the mean minus two standard deviations over seeds 1
  to 5); added overlay rows and cue priors do not lower them, and a seed below a promised minimum is not shippable:

  | Gate set | Rows | Model | 95 percent interval | Threshold |
  | --- | ---: | ---: | --- | ---: |
  | Regression overlay (goldens, analyzer tests, listening flags) | 576 | 98.26% | 97.05% to 99.31% | 96.01% |
  | Natural holdout | 1,167 | 96.40% | 94.51% to 98.14% | 95.20% |
  | Independent holdout | 1,972 | 95.54% | 94.62% to 96.40% | 94.83% |
  | Generalization set | 242 | 73.55% | 67.40% to 79.52% | 69.02% |

  A flip report lists every scored row whose reading a model change fixes or breaks. On the natural holdout the
  improvement over the tag alone is +5.66 points with a 95 percent interval of +3.25 to +8.22 points (266 document
  clusters); it is reported, not gated.
- **Seeds.** Five training runs with seeds 1 to 5 give 95.46 to 97.00 percent on the natural holdout (mean 96.45). The
  shipped model is seed 1, chosen before any holdout was read, not the best seed.
- **Confidence.** On the natural holdout the reading was right for 99.33 percent of the words at a confidence of 0.90
  or more (1,037 of 1,044), for 75.49 percent between 0.60 and 0.90 (77 of 102) and for 47.62 percent below 0.60 (10 of
  21). A reading below 0.60 is right only about half the time.

### External Datasets

Two public datasets are used for evaluation only: they are fetched at evaluation time from pinned revisions, mapped to
the reading inventory by an id-only table and never committed (source: the external evaluation record, [REF-4]). They
cover only part of the inventory and follow their own labeling, so they are informational.

| Set | Words | Model | Tag alone |
| --- | ---: | ---: | ---: |
| WikipediaHomographData, evaluation split (headline) | 1,615 | 93.00% | 90.59% |
| WikipediaHomographData, training split | 14,487 | 91.65% | 89.74% |
| heteronym-bench | 299 | 93.31% | 80.27% |

### Evaluation Overlays

Two further sets measure the flagged sentences and unseen words and constructions (source: [REF-3]). Both are gate sets,
and nothing is trained on either:

- **The regression overlay** (576 sentences: listening flags, analyzer and golden test targets, the readings-golden
  sentences the model gets wrong, and selected training and development rows) is read correctly in 566 cases with the
  cue priors. Its golden *I read every night before bed.* allowed both readings, so it was split into a present and a
  past sentence; the model reads the present one, *Nowadays I read every night before bed.*, as past.
- **The generalization set** (242 sentences written blind by another model family around cue words and constructions
  that the training data does not contain) is read correctly in 178 cases, 73.55 percent, against 64.88 percent for the
  tag alone. New cue words and constructions are where the model is weakest, far below its 96.40 percent on the natural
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
- **Coverage.** The model decides 395 readings of 207 words of US English, one sentence at a time.
- **Repeated use.** The gate sets are read on every check, so they guard against regressions; only a fresh set gives an
  unbiased estimate for comparing methods.

## Pronunciation and Rendering

The phonemizer is measured against reference engines that a developer installs outside the repository: espeak-ng for
the Piper renderer and misaki for the Kokoro renderer. They are measurement oracles only; none of their output or data
is stored in the repository. Agreement with them is not the same as correctness, and the owner's listening verdict on
the blinded listening packs is still pending (source: the Phonemes.En gate summary, [REF-5]).

| Gate | Target | Measured | Result |
| --- | --- | --- | --- |
| Reading ids with a pronunciation | 100% | 859 of 859 | Pass |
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
- **Readings golden.** The real analyzer chooses the intended reading in 386 of the 395 sentences of the readings
  golden; the 9 misses are pinned as forced readings rather than hidden.

## Speech Recognition: Short Isolated Answers

**Known limitation.** The streaming Nemotron recognition model, the ONNX Nemotron 3.5 model, may return no text for a
very short, one-word answer spoken on its own, such as "yes", "no"
or "okay". The project's evaluation of the model found this is a limitation of the model itself: it remained
with a complete end-of-speech flush, extra leading or trailing silence and a lossless capture pipeline, and the
560 ms chunk of the ONNX model is fixed by its export. The workarounds are to prompt for longer answers ("yes please")
or to confirm the choice through the user interface. A better solution is planned; the user guide's
speech-recognition chapter describes the limitation for application developers.
