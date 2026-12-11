## TrainingSubsystem Design

![TrainingSubsystem Structure](TextEnTrainingSubsystemView.svg)

### Overview

The SpeechTextEn TrainingSubsystem is the `train-prior`, `train` and `evaluate` commands of the Text.En trainer
(`tools/DemaConsulting.Speech.Text.En.Trainer`), the same console tool that hosts the `check-data` command of the
TrainingDataSubsystem. The tool is built and tested with the repository but is neither packaged nor shipped. The
subsystem fits the frozen concept prior, trains the English heteronym model from the training and development data, the
reading inventory, the concept catalog and the prior, verifies that a committed model is what retraining produces, and
measures a model on the development and holdout sets and the evaluation overlays end to end, deciding the statistical
quality gate and giving the evidence for judging a change.
Unlike the TrainingDataSubsystem it references the Text.En library: the library grants its internals to the trainer
assembly (and to the trainer's tests) with `InternalsVisibleTo`, so the trainer reuses the analyzer's own tokenization
adapter, token description, feature extractor, concept catalog, scoring and model format instead of a copy of them. It
contains the following units:

- **TrainingCorpus**: the loader of `train.tsv`, `dev.tsv`, `readings.tsv` and `forms.tsv` only, and the preparation of
  every row with the runtime's own units (with `LabeledRow`, `PreparedRow` and `RowPreparer`)
- **DeterministicRandom**: the SplitMix64 generator with unbiased draws and a Fisher-Yates shuffle
- **DeterministicMath**: the exponential and the natural logarithm from basic arithmetic only
- **LogisticSolver**: the deterministic minimizer of the convex regularized multinomial logistic objective of one
  headword group
- **FitSettings**: the pinned recipe, its validation and the experiment overrides (with `FitOverrides`)
- **HeteronymTrainer**: the exact per-headword fit of the model weights from the training rows (with `GroupFit`)
- **FeatureKeyAudit**: the proof that two different features of a headword never share a key (with `FeatureRecorder`)
- **ConceptPriorTrainer**: the fit and the cross-validation of the frozen concept prior and the `ConceptPrior` file
- **ModelSelection**: the assembly of the model images from the fitted groups and the prior, and the development scores
- **TrainingRecord**: the recipe, the prior block, the evaluation and gate settings, the inputs and the result, and the
  `training.json` text form
- **TrainCommand**: the command line entry of `train` and `train --check`
- **TrainPriorCommand**: the command line entry of `train-prior`
- **HeteronymEvaluator**: the end-to-end evaluation with baselines, strata, the clustered bootstrap, the gate decision
  and the parity check (with its result records)
- **QualityStudy**: the bootstrap margin study of the gate sets
- **FlipReport**: the per-headword report of the decisions that differ between two models
- **EvaluationRecord**: the ten deterministic tab-separated files of the evaluation record
- **EvaluationOverlay**: the loader of the regression overlay and the generalization set as rows with strata, slices
  and bootstrap clusters (with `OverlayRow`)
- **EvaluateCommand**: the command line entry of `evaluate` (with the runtime cost measurement `RuntimeBench`)
- **ArtifactGuard**: the one rule that decides whether a run is the committed run or an experiment, and the comparison
  of paths it rests on (`CommittedArtifacts` and `RunScope`), used by every command that writes a file
The data is a tool input, not a software item (see *SpeechTextEn TrainingDataSubsystem Design*).

### Interfaces

The subsystem exposes three command line interfaces and no public API: every type is internal. `train-prior [options]`
fits the concept prior and writes its file; `train [options]` trains and writes the model file and the training record;
`train --check` verifies them; `evaluate [options]` evaluates, decides the gate, runs the quality studies and writes or
verifies the evaluation record. The options and the exit codes (0 success, 1 a stale model or record or a failed gate,
2 a usage, input or I/O error) are described with *TrainCommand Design*, *TrainPriorCommand Design* and *EvaluateCommand
Design*; progress and results go to the standard output as lines that start with `train-prior:`, `train:` or
`evaluate:`, and usage and input errors to the standard error.

The subsystem consumes the .NET base class library, the TrainingDataSubsystem (`TsvTable`, `CheckReport`,
`TextEnDataSet` and `CheckDataCommand`: the strict table reader, the data folder discovery and the row header), the
internals of the Text.En library through `InternalsVisibleTo`, and the `DemaConsulting.PartOfSpeech` assembly, whose
tagger the library's adapter wraps. The classes live in the `DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem`
namespace. The committed locations that the commands derive from the data folder are
`src/DemaConsulting.Speech.Text.En/Resources/heteronyms.bin` (the model),
`tools/DemaConsulting.Speech.Text.En.Trainer/training.json` (the training record),
`tools/DemaConsulting.Speech.Text.En.Trainer/concept-prior.tsv` (the concept prior) and `docs/evaluation/text-en/` (the
evaluation record). The model is embedded in the package, so `train --check` and `evaluate --check` verify the shipped
files; continuous integration runs both on every operating system of the build matrix.

### Design

**Training flow.** `TrainPriorCommand` fits the concept prior from the training rows (`ConceptPriorTrainer`) and writes
`concept-prior.tsv`; it is the only writer of that file. `TrainCommand` finds the data folder, loads the prior and a
`TrainingCorpus`, and has `ModelSelection` fit every headword group with `HeteronymTrainer` (each group by
`LogisticSolver`, around the offsets of the prior), assemble the compressed and the uncompressed model image with the
pinned temperature and scale, and score the development rows. `TrainCommand` writes the compressed model and the
`TrainingRecord`. `train --check` runs the same flow with the recorded recipe and compares the outcome with the record,
the prior file and the committed model.

**Evaluation flow.** `EvaluateCommand` loads the model, the settings and the corpus, and has the `HeteronymEvaluator`
score each requested set through the real analyzer, compare it with the direct classifier path, and compute the
baselines, strata and bootstrap interval. It decides the gate with `HeteronymEvaluator.DecideGate` from the fixed
floors, and has `EvaluationRecord` write or verify the record. On request it runs the margin study (`QualityStudy`,
which refits the model with `HeteronymTrainer`), the per-headword flip report against a previous model file
(`FlipReport`) and the runtime cost measurement (`RuntimeBench`); none of them changes the verdict.

**Committed run or experiment (decision).** The committed model, training record, concept prior and evaluation records
are the reviewed state of the product, so a trial must never replace them. Every command that writes a file declares its
inputs and the files it writes to `RunScope` (see *ArtifactGuard Design*), which allows a write of a committed artifact
only for the committed run (no recipe override, no other prior, model, record or pins) and only when every file written
is a committed artifact; anything else is exit code 2 before anything is read. The same unit compares paths as full
paths with links resolved, so no spelling of a committed path escapes it. The commands that refit a model (the margin
study and the evaluation record) take their recipe from the training record that describes the model under test and
the prior that record names, never from the committed record for a model of another origin. The frozen prior carries
its own provenance (see *ConceptPriorTrainer Design*): `train` refuses a recipe the prior was not fitted with and copies
the provenance into the record without recomputing it, so rows added while the prior is frozen change the data hash of
the headwords in the record and nothing about the prior. The audit of every command and option combination is in
*ArtifactGuard Design*.

**Overlay evaluation.** For the set names `regression` and `generalization` (and for the record, after the data sets),
`EvaluateCommand` loads the overlay with `EvaluationOverlay` and has `HeteronymEvaluator.EvaluateOverlay` score it end
to end like a data set, with the overlay's clusters (a generalization row resamples with its family), and also decide
every aligned row with the model alone, without the curated cue priors of the classifier. The per-row results and the
slices (with clustered intervals of both accuracies and of their paired difference) go to the console and to two record
files; the shipped evaluations are appended to the other record files after the data sets, so the earlier lines stay
byte-identical. A generalization row marked `cue_unsolvable=yes` on which a cue can act stops the evaluation as a data
error.

**Model-only decision (decision).** The decision without the cue priors is an evaluation-only computation: the trainer
scores the row's own features with the loaded model through `HeteronymClassifier.ScoreModel`, the classifier's integer
scores of the candidates without any cue bonus, and applies the runtime's tie rule. The classifier, its priors, the
model and `training.json` are unchanged, and no hook was added to the library. The library's internal cue tests
(`HasAdjectiveCue`, `HasAuxiliaryCue`, `HasPostnominalCue`, `HasUnitModifierCue`, `HasPastTimeCue`, `HasContextCue`,
`HasFrontedBaseFormCue`, `HasPastNarrativeCue`) are
called directly; the noun-form test is private to the classifier and is mirrored from the inventory facts it uses
(`CanBeNoun`, `IsNounOfItsLemma`) only to count the rows a cue acts on. A row on which no cue is detected must get the
same reading with and without the priors, and the evaluation stops otherwise, so the mirror cannot drift silently.

**Unit collaboration.** `TrainingCorpus` is the only unit that opens a training file, `ModelSelection` the only one that
builds a model image, `ConceptPriorTrainer` the only one that fits the prior, `TrainPriorCommand` the only one that
writes the prior file, `HeteronymEvaluator` the only one that opens a holdout file, and `TrainingRecord` the only one
that knows the text form of the recipe and the record. The dependency direction is `TrainCommand`, `TrainPriorCommand`
and `EvaluateCommand` to `ModelSelection`, `ConceptPriorTrainer`, `FitSettings`, `TrainingCorpus`, `TrainingRecord`,
`HeteronymEvaluator` and `EvaluationRecord`, and `EvaluateCommand` also to `EvaluationOverlay`, `QualityStudy` and
`FlipReport`; `ModelSelection` to `HeteronymTrainer`, `ConceptPrior` and `TrainingCorpus`; `HeteronymTrainer` to
`LogisticSolver`, `FitSettings`, `ConceptPrior`, `FeatureKeyAudit` and `TrainingCorpus`; `LogisticSolver` to
`DeterministicMath`; `ConceptPriorTrainer` to `LogisticSolver`, `HeteronymTrainer` (the canonical row order and the
quantization) and `TrainingCorpus`; `QualityStudy` to `HeteronymTrainer`, `HeteronymEvaluator` and
`DeterministicRandom`; `FlipReport` to `HeteronymClassifier` (the model-alone scores) and `TrainingCorpus`;
`HeteronymEvaluator` to `TrainingCorpus`, `DeterministicRandom` and `EvaluationOverlay` (the row type);
`EvaluationOverlay` to `TrainingCorpus` (the row type) and the TrainingDataSubsystem loaders; and `EvaluationRecord` to
`HeteronymEvaluator`, `QualityStudy` and `EvaluationOverlay`. `ConceptPriorTrainer` reaches `HeteronymTrainer` for two
static helpers, and `HeteronymTrainer` knows the prior only through its type, so the dependency graph has no cycle that
is not a type reference.

**Parity with the runtime (decision).** A trained model is valid only while the training sees exactly what the analyzer
sees, so no step of the preparation or the scoring is a copy:

- row preparation goes through `PartOfSpeechAdapter.Analyze`, `PartOfSpeechAdapter.DescribeSentence`,
  `HeteronymFeatureExtractor.Extract` and `ConceptCatalog.Evaluate`, the units the analyzer itself calls
  (`DescribeSentence` lives in the adapter, where the analyzer's reading pass also calls it, so the heteronym subsystem
  does not depend on the analysis subsystem)
- the features of a row are re-extracted by the trainer with an observer and compared with the prepared row's keys, so a
  drift of the extractor or the catalog since the corpus was prepared is an error; the score of a candidate is the
  classifier's integer scoring, the single definition that the runtime classifier calls too; the tie rule, the earlier
  candidate in the order of `forms.tsv`, is the runtime's
- the model is written by `HeteronymModelWriter` and read back by the strict loader
- the evaluation runs the real `EnglishTextAnalyzer` over the row's sentence with a `HeteronymModelProvider` over the
  model under test, and counts a row with no emitted reading as wrong; the direct path (the runtime classifier over the
  precomputed context) is compared with it row by row, and the **parity counts** (compared, mismatched, suppressed) are
  part of the record, so a drift between the trainer's features and the analyzer's shows as a mismatch

**Isolation of the headwords (decision).** Every headword group (the lemmas that share a written form) is fitted from
its own training rows alone, to the unique optimum of a strictly convex objective, around the fixed offsets of the
frozen prior. A group's stored weights are therefore a function of the group's rows, the recipe and the prior only:
editing the rows of one word changes that word's group and no other, and the per-headword flip report shows exactly
that. The trainer's tests prove it on fixtures and on the committed data. A group whose solver does not reach its
tolerance within the iteration limit stops the training and is named, because a fit that stopped short would not be the
same model on another machine.

**The frozen shared layer (decision).** What all words share is the concept catalog (the two embedded tables with their
version and SHA-256), the concept prior (`concept-prior.tsv`, pinned by its SHA-256 in the training record together with
its held-out-lemma cross-validation score) and the part-of-speech tagger version. `train` never changes the prior file;
only `train-prior` does, and the record then names the prior as the stale input until the model is trained again. A
change of the catalog, the prior or the tagger moves many words at once, so it is a deliberate step: bump the version or
change the table, run `train-prior`, retrain, and read the flip report against the previous model before accepting the
result.

**Isolation of the holdout sets (decision).** The training corpus opens exactly four files by their names and never
lists the folder, so a holdout set cannot influence a model: that is a property of the code, not a convention. The model
and the prior are fitted from the training rows alone; the development rows are only scored (they change no weight), and
the recipe was chosen by studies on the development set before any holdout was read. A holdout file is opened only by
the evaluator for a set name a command passes, and the command says so when it does. A set that has guided a choice no
longer measures anything, so the gate is run only after the recipe is fixed, and a change of the recipe after a holdout
number has been seen is recorded as a new gate run (see `RUN-LOG.md` of the trainer folder).

**Determinism and reproducibility (contract).** The same data, recipe and prior give the same model bytes on every
platform, and a committed model can therefore be verified by retraining. The contract is kept by construction:

- training is deterministic whatever the scheduling: the groups share nothing and are fitted in parallel, the solver is
  sequential with a fixed order of the rows and parameters and a fixed order of every double-precision sum, and an error
  is reported for the lowest group index
- the order of the rows is a function of their content (`HeteronymTrainer.CompareRows`), never of their position in the
  file, so a shuffled training file gives the same fitted weights (the same per-group weights and prior weights, byte
  for byte). The artifacts do not claim more than that: the model header and the training record carry the SHA-256 of
  the exact bytes of the input files (honest provenance, so a reformatted or reordered file is visible to the check), so
  a reordered `train.tsv` gives a model image that differs from the original's in the 32 header bytes of the data hash
  and nowhere else, and another recorded `dataSha256` (and `featuresSha256`, which hashes the feature stream in file
  order)
- every floating-point computation that influences a stored value uses `DeterministicMath`, never `Math.Exp` or
  `Math.Log`, and the quantization to 16-bit integers is the only rounding step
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
reading counted as wrong) must reach a **fixed floor**, compared exactly in integers; the 95% clustered bootstrap
interval of each accuracy is reported but does not decide. The floors are promised minimums, set once from the spread of
the recipe and never derived again from a run; overlay rows (known misses included) and cue priors added later do not
lower them. They live in `EvaluationSettings.Default`, the training record mirrors them and `train --check` reports a
difference. A flip report lists every scored row whose reading changed from the previous model (`gate-rows.tsv`,
`flips.tsv`), so a broken golden or listening row is reviewed even when the aggregate passes. There is no per-golden
rule for the classifier; the rule-based parts (normalization, lexicon, rendering) stay strict pass or fail, and the
pipeline goldens pin the committed model's readings and are regenerated when a gated model change moves them.

**The quality rule (owner decision).** Beyond the floors the owner of a change gets four pieces of evidence, none of
which decides the gate. The **bootstrap margin** (`evaluate --margin`, recorded in `margin.tsv`) refits the whole model
on within-headword resamples of the training rows and scores each refit end to end; the mean, the standard deviation and
the mean minus two deviations are read next to each floor (a refit sees about 63 percent of the distinct rows and is
pessimistic by construction, which is why it informs and does not gate). The **per-headword flip report**
(`evaluate --flips-against <model>`) lists, for the training, development and gate rows, only the headwords whose
model-alone decisions differ from a previous model's, so a data round on one word must list that word and no other. The
**isolation test** proves that property on the committed data, and the **held-out-lemma cross-validation** of the prior
(reported by `train-prior` and recorded) says how well the shared layer alone decides words it was not fitted on.
`evaluate --bench` measures the cost per target of the layers and is informational too.

**Concurrency and cancellation.** The commands run to completion and keep no state between runs. The only parallel step
is the fit of independent headword groups (and of the groups of a margin refit); it shares no mutable state, and the
evaluator caches the sets it has prepared for the duration of one run only.
