## TrainingSubsystem Design

![TrainingSubsystem Structure](TextEnTrainingSubsystemView.svg)

### Overview

The SpeechTextEn TrainingSubsystem is the `train` and `evaluate` commands of the Text.En trainer
(`tools/DemaConsulting.Speech.Text.En.Trainer`), the same console tool that hosts the `check-data` command of the
TrainingDataSubsystem. The tool is built and tested with the repository but is neither packaged nor shipped. The
subsystem trains the English heteronym model from the training and development data, verifies that a committed model is
what retraining produces, and measures a model on the development and holdout sets and the evaluation overlays end to
end, deciding the statistical quality gate.
Unlike the TrainingDataSubsystem it references the Text.En library: the library grants its internals to the trainer
assembly (and to the trainer's tests) with `InternalsVisibleTo`, so the trainer reuses the analyzer's own tokenization
adapter, token description, feature extractor, scoring and model format instead of a copy of them. It contains the
following units:

- **TrainingCorpus**: the loader of `train.tsv`, `dev.tsv`, `readings.tsv` and `forms.tsv` only, and the preparation of
  every row with the runtime's own units (with `LabeledRow`, `PreparedRow` and `RowPreparer`)
- **DeterministicRandom**: the SplitMix64 generator with unbiased draws and a Fisher-Yates shuffle
- **DeterministicMath**: the exponential and the natural logarithm from basic arithmetic only
- **AveragedPerceptronTrainer**: the candidate-restricted averaged perceptron in integer arithmetic (with
  `ShortWeights`)
- **ModelSelection**: the epoch and temperature choices on the development set, and the model images
- **TrainingRecord**: the training and evaluation settings, the inputs and the result, and the `training.json` text form
- **TrainCommand**: the command line entry of `train` and `train --check`
- **HeteronymEvaluator**: the end-to-end evaluation with baselines, strata, the clustered bootstrap, the gate decision
  and the parity check (with its result records)
- **EvaluationRecord**: the eight deterministic tab-separated files of the evaluation record
- **EvaluationOverlay**: the loader of the regression overlay and the generalization set as rows with strata, slices
  and bootstrap clusters (with `OverlayRow`)
- **EvaluateCommand**: the command line entry of `evaluate`

The data is a tool input, not a software item (see *SpeechTextEn TrainingDataSubsystem Design*).

### Interfaces

The subsystem exposes two command line interfaces and no public API: every type is internal. `train [options]` trains
and writes the model file and the training record; `train --check` verifies them; `evaluate [options]` evaluates,
decides the gate and writes or verifies the evaluation record. The options and the exit codes (0 success, 1 a stale
model or record or a failed gate, 2 a usage, input or I/O error) are described with *TrainCommand Design* and
*EvaluateCommand Design*; progress and results go to the standard output as lines that start with `train:` or
`evaluate:`, and usage and input errors to the standard error.

The subsystem consumes the .NET base class library, the TrainingDataSubsystem (`TsvTable`, `CheckReport`,
`TextEnDataSet` and `CheckDataCommand`: the strict table reader, the data folder discovery and the row header), the
internals of the Text.En library through `InternalsVisibleTo`, and the `DemaConsulting.PartOfSpeech` assembly, whose
tagger the library's adapter wraps. The classes live in the `DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem`
namespace. The committed locations that the commands derive from the data folder are
`src/DemaConsulting.Speech.Text.En/Resources/heteronyms.bin` (the model),
`tools/DemaConsulting.Speech.Text.En.Trainer/training.json` (the training record) and `docs/evaluation/text-en/` (the
evaluation record). The model is embedded in the package, so `train --check` and `evaluate --check` verify the shipped
files; continuous integration runs both on every operating system of the build matrix.

### Design

**Training flow.** `TrainCommand` finds the data folder and loads a `TrainingCorpus`. `ModelSelection` trains with
`AveragedPerceptronTrainer`, which reports the deployable weights after each epoch; `ModelSelection` scores each epoch
on the development rows, keeps the best, chooses the temperature and builds the compressed and the uncompressed model
image and the `TrainingResult`. `TrainCommand` writes the compressed model and the `TrainingRecord`. `train --check`
runs the same flow with the recorded settings and compares the outcome with the record and the committed model.

**Evaluation flow.** `EvaluateCommand` loads the model, the settings and the corpus, and has the `HeteronymEvaluator`
score each requested set through the real analyzer, compare it with the direct classifier path, and compute the
baselines, strata and bootstrap interval. It decides the gate with `HeteronymEvaluator.DecideGate`, runs the multi-seed
study with `ModelSelection`, and has `EvaluationRecord` write or verify the record.

**Overlay evaluation.** For the set names `regression` and `generalization` (and for the record, after the data sets),
`EvaluateCommand` loads the overlay with `EvaluationOverlay` and has `HeteronymEvaluator.EvaluateOverlay` score it end
to end like a data set, with the overlay's clusters (a generalization row resamples with its family), and also decide
every aligned row with the model alone, without the curated cue priors of the classifier. The per-row results and the
slices (with clustered intervals of both accuracies and of their paired difference) go to the console and to two record
files; the shipped evaluations are appended to the other record files after the data sets, so the earlier lines stay
byte-identical. A generalization row marked `cue_unsolvable=yes` on which a cue can act stops the evaluation as a data
error.

**Model-only decision (decision).** The decision without the cue priors is an evaluation-only computation: the trainer
scores the row's own features with the loaded weights through `AveragedPerceptronTrainer.Decide`, which calls
`HeteronymClassifier.ScoreCandidate` and applies the runtime's tie rule, and adds no prior. The classifier, its priors,
the model and `training.json` are unchanged, and no hook was added to the library. The library's internal cue tests
(`HasAdjectiveCue`, `HasAuxiliaryCue`, `HasPostnominalCue`, `HasUnitModifierCue`, `HasPastTimeCue`, `HasContextCue`,
`HasFrontedBaseFormCue`, `HasPastNarrativeCue`) are
called directly; the noun-form test is private to the classifier and is mirrored from the inventory facts it uses
(`CanBeNoun`, `IsNounOfItsLemma`) only to count the rows a cue acts on. A row on which no cue is detected must get the
same reading with and without the priors, and the evaluation stops otherwise, so the mirror cannot drift silently.

**Unit collaboration.** `TrainingCorpus` is the only unit that opens a training file, `ModelSelection` the only one that
makes a development-set choice and builds a model, `HeteronymEvaluator` the only one that opens a holdout file, and
`TrainingRecord` the only one that knows the text form of the settings and the record. The dependency direction is
`TrainCommand` and `EvaluateCommand` to `ModelSelection`, `TrainingCorpus`, `TrainingRecord`, `HeteronymEvaluator` and
`EvaluationRecord`, and `EvaluateCommand` also to `EvaluationOverlay`; `ModelSelection` to `AveragedPerceptronTrainer`,
`DeterministicMath` and `TrainingCorpus`; `AveragedPerceptronTrainer` to `DeterministicRandom` and `TrainingCorpus`;
`HeteronymEvaluator` to `TrainingCorpus`, `DeterministicRandom`, `AveragedPerceptronTrainer` (the integer decision) and
`EvaluationOverlay` (the row type); `EvaluationOverlay` to `TrainingCorpus` (the row type) and the TrainingDataSubsystem
loaders; and `EvaluationRecord` to `HeteronymEvaluator` and `EvaluationOverlay`. There are no cycles.

**Parity with the runtime (decision).** A trained model is valid only while the training sees exactly what the analyzer
sees, so no step of the preparation or the scoring is a copy:

- row preparation goes through `PartOfSpeechAdapter.Analyze`, `PartOfSpeechAdapter.DescribeSentence` and
  `HeteronymFeatureExtractor.Extract`, the units the analyzer itself calls (`DescribeSentence` lives in the adapter,
  where the analyzer's reading pass also calls it, so the heteronym subsystem does not depend on the analysis subsystem)
- the bucket of a feature for a reading is `FeatureHashing.Bucket` and the score of a candidate is
  `HeteronymClassifier.ScoreCandidate`, each the single definition that the runtime classifier calls too; the tie rule,
  the earlier candidate in the order of `forms.tsv`, is the runtime's
- the model is written by `SparsePerceptronModelWriter` and read back by the strict loader
- the evaluation runs the real `EnglishTextAnalyzer` over the row's sentence with a `HeteronymModelProvider` over the
  model under test, and counts a row with no emitted reading as wrong; the direct path (the runtime classifier over the
  precomputed context) is compared with it row by row, and the **parity counts** (compared, mismatched, suppressed) are
  part of the record, so a drift between the trainer's features and the analyzer's shows as a mismatch

**Isolation of the holdout sets (decision).** The training corpus opens exactly four files by their names and never
lists the folder, so a holdout set cannot influence a model: that is a property of the code, not a convention. Every
choice (the epoch count, the temperature, and the pruning threshold and natural-row weight of the default settings) is
made on the development set. A holdout file is opened only by the evaluator for a set name a command passes, and the
command says so when it does. A set that has guided a choice no longer measures anything, so the gate is run only after
the configuration is fixed, and a change of the configuration after a holdout number has been seen is recorded as a new
gate run (see `RUN-LOG.md` of the trainer folder).

**Determinism and reproducibility (contract).** The same data, settings and seed give the same model bytes on every
platform, and a committed model can therefore be verified by retraining. The contract is kept by construction:

- training is single threaded, in integer arithmetic only, with exact averaging in 64-bit integers
- the order of the rows comes from `DeterministicRandom` (SplitMix64), never from the framework's generator
- the only floating-point computation that influences a choice, the calibration loss, uses `DeterministicMath`, never
  `Math.Exp` or `Math.Log`
- every sort is ordinal, every number is formatted with the invariant culture, and every file has LF line ends and no
  byte order mark
- the model that is hashed and compared is the **uncompressed** image, because the bytes of a Deflate stream depend on
  the runtime's compression implementation; the compressed file is the one that is committed, and `train --check`
  converts it back to compare it
- the training record keeps a hash of the feature stream (`featuresSha256`) next to the data hash, so a drift of the
  tagger or the extractor can be told apart from a change of the data when the check reports a stale model

The records hold no time stamp, host name or duration; durations are printed to the console only.

**The statistical quality gate (owner decision).** The learned classifier is judged on four scored sets: the regression
overlay (goldens, analyzer tests and listening flags), the natural holdout, the independent holdout and the
generalization set. On each, the end-to-end accuracy through the analyzer with the cue priors (a row with no emitted
reading counted as wrong) must reach a recorded threshold, compared exactly in integers; the 95% clustered bootstrap
interval of each accuracy is reported but does not decide. Each threshold is a promised minimum: it is the floor of the
mean minus two sample standard deviations of the recipe's correct counts at the evaluation seeds 1 to 5, derived when
the training recipe is deliberately set or changed, so a model clearly worse than the recipe fails while every seed of
the recipe passes at derivation time (Samuelson's inequality). Overlay rows (known misses included) and cue priors
added later do not lower a threshold, and a seed that would fall below it is not shippable; the derivation and the seed
study are in the trainer's `RUN-LOG.md`. The thresholds live in `EvaluationSettings.Default`, the training record
mirrors them and
`train --check` reports a difference. A flip report lists every scored row whose reading changed from the previous model
(`gate-rows.tsv`, `flips.tsv`), so a broken golden or listening row is reviewed even when the aggregate passes. There is
no per-golden rule for the classifier; the rule-based parts (normalization, lexicon, rendering) stay strict pass or
fail, and the pipeline goldens pin the committed model's readings and are regenerated when a gated model change moves
them.

**Concurrency and cancellation.** None: both commands are single threaded, run to completion, and keep no state between
runs; the evaluator caches the sets it has prepared for the duration of one run only.
