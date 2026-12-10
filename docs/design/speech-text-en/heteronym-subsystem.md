## HeteronymSubsystem Design

![HeteronymSubsystem Structure](TextEnHeteronymSubsystemView.svg)

### Overview

The SpeechTextEn HeteronymSubsystem chooses which pronunciation reading a written word has when the word is a
heteronym, such as the noun and the verb of `record` or the present and the past of `read`. It owns the inventory of
readings, the deterministic features that describe a word in its sentence, the format and the strict loader of the
trained weights, and the classifier that scores the candidate readings of one word and reports a calibrated
confidence. It knows nothing of annotations, sentence breaks, overrides or diagnostics: it answers one question,
"which of the candidate readings of this word is the most likely one in this sentence, and how sure is that", and the
AnalysisSubsystem turns the answer into annotations. It contains the following units:

- **ReadingInventory**: the public, immutable inventory of readings and of the written forms that can carry them,
  loaded from the two embedded tables `readings.tsv` and `forms.tsv`, with the shared grammar of a reading id and the
  headword groups (the lemmas that share a written form) in which the model is trained and looked up
- **HeteronymFeatureExtractor**: the internal feature set (version 2): the description of one token
  (`HeteronymContext`, `ContextToken`), the hash functions (`FeatureHashing`) and the extraction of the 32-bit feature
  keys of a target word from the tokens of its sentence, followed by one feature for every concept that holds
- **HeteronymModel**: the internal model: the `HETW` file format (version 2), its strict loader (with the internal
  writer that tests and the trainer use), and the immutable lookups of the exact per-headword weights and of the shared
  prior of the reading roles
- **ConceptCatalog**: the internal, frozen, versioned catalog of named concepts that describe the context of a target
  word ("a determiner comes right before", "water words nearby"), defined in two embedded data tables and decided by a
  compiled, allocation-free evaluator; a model weighs each concept that holds
- **HeteronymClassifier**: the internal candidate-restricted classifier, which also explains a decision, with the
  `HeteronymModelProvider` that supplies it lazily and once

The model itself is data, not code: this release embeds the two inventory tables, the two concept tables and the
trained weights (`heteronyms.bin`), so the classifier is effective wherever a model source exists, which the default
analyzer has (see *Heteronym Readings* in *SpeechTextEn System Design*).

### Interfaces

The subsystem exposes one public type, `ReadingInventory`, in the `DemaConsulting.Speech.Text.En.HeteronymSubsystem`
namespace: a host uses it to check a reading id, to list the readings of the inventory and to list the readings a
written form can carry. Everything else is internal: `HeteronymContext`, `ContextToken`, `HeteronymFeatureExtractor` and
`FeatureHashing` (the features), `ConceptCatalog` and `ConceptInfo` (the named concepts), `HeteronymModel`,
`HeteronymModelWriter` and `ModelBinaryFormat` (the model), and `HeteronymClassifier`, `HeteronymPrediction`,
`HeteronymExplanation`, `FeatureDescriber`, `HeteronymModelProvider` and `ModelLoadStatus` (the decision and its
explanation). The internal `ReadingIdSyntax` is the one grammar of a reading id, shared with the AnalysisSubsystem's
reading override validation and typed annotation reader.

The subsystem consumes only the framework: it names no PartOfSpeech type, no Speech type and no AnalysisSubsystem
type. The dependency between the subsystems is one way: the AnalysisSubsystem uses the HeteronymSubsystem, never the
reverse. The analyzer describes a token by calling `HeteronymContext.Create` with the token's offsets in the text,
the tag name and the tag confidence, which are plain values, so the tagger's types never cross the boundary. The
tests of this subsystem reach the tagger only through the test fixture that builds contexts like the analyzer does
(see *HeteronymSubsystem Verification*).

### Design

**Four layers.** A decision rests on four layers. The first two are the tagged sentence: the tokens of the sentence and
the tagger's part of speech and confidence for each (described by `HeteronymContext`, unchanged by the model). The third
is the `ConceptCatalog`: named, deterministic statements about the context of the target ("a determiner comes right
before"). The fourth is the trained model: for every headword group, exact integer weights per reading for the features
of the sentence and for the concepts, and a prior, shared by the readings of a role, for the concepts. The model is
exact per headword: the weights of one group are fitted from the training rows of that group only, and nothing is hashed
into a table that other words share, so a word can be retrained or reviewed alone.

**Question and answer.** For a word that is a form of the inventory, the analyzer asks the classifier for a reading
with the tokens of the word's sentence, the index of the word in it and the index of its form. The classifier looks up
the candidates of the form. A form with one candidate is not ambiguous and is answered with confidence 1 without
touching the model. For a form with several candidates the extractor produces the feature keys of the word in its
sentence once (the features of the sentence, then one for every concept that holds), the classifier scores each
candidate by adding the weights that the model's group of the word holds for the candidate and those keys, and the
prior weights of the candidate's role for the concepts, then adds the curated cues, picks the highest integer score
(a tie goes to the first candidate in the order of `forms.tsv`) and converts the scores to a confidence with the model's
temperature. The result is the reading's index in the inventory and a confidence from 0 to 1.

**Unit collaboration.** `ReadingInventory` is the only unit that knows the data tables: it answers whether a token is
a form, which candidates it has, which headword group and which role each reading has, and what the readings' ids are.
`HeteronymFeatureExtractor` is the only unit that knows the templates; it depends on nothing else of the subsystem
except the hash functions, the token description and the concept catalog, which decides the concepts. `HeteronymModel`
is the only unit that knows the bytes of a model file and the only one that decodes them; it knows nothing of words or
features, only of reading ids, 32-bit keys and weights. `HeteronymClassifier` is the only unit that combines them: it
binds the model's groups and roles to the inventory's readings once, looks up the weights of each key in the
candidate's group and reads the prior of its role. `HeteronymModelProvider` is the only unit that opens a model and
decides whether it is usable, and it reports the result as a status value, never as an exception.

**Feature parity (decision).** A trained model is valid only while the features the runtime extracts are exactly the
features the trainer extracted. The two must therefore call the same code rather than two copies of it: the feature
extractor, `HeteronymContext.Create`, `FeatureHashing` and the concept catalog are the single implementation, and the
trainer reaches them through `InternalsVisibleTo`, which the library's project file grants to the trainer assembly and
to the trainer's test assembly. The same holds for the integer score of a candidate (`HeteronymClassifier.ScoreModel`),
defined once and called by the classifier, by the explanation and by the trainer's evaluation. The alternatives were
rejected for stated reasons: a source-linked copy compiled into the trainer drifts and doubles the review, and a public
extractor freezes the feature set under semantic versioning although the feature set is meant to change with a
feature-set version. The grant adds nothing to the public surface of the package. Two guards keep
the parity checkable: golden feature vectors, which lock the exact keys of a set of
sentences under several cultures, and a tokenization-parity test, which proves that equivalent spellings that the
tokenizer splits differently (`can't` and `ca n't`, `John's` and `John 's`, quotes, brackets, abbreviations) give the
same token texts and the same features for the target. A feature-set version in every model file makes a mismatch an
incompatible model instead of silent wrong weights (see *HeteronymFeatureExtractor Design*). A third guard runs over the
trainer's data and is described with the trainer (*TrainingSubsystem Design*): the evaluation compares the analyzer's
readings with the trainer's direct classification and reports any mismatch.

**Compatibility policy (decision).** A model is valid only for what it was trained with, and the file records it: the
feature-set version, the inventory revision, the concepts version and the SHA-256 of the concept tables. The inventory
carries an integer revision that is a constant of the code; the revision grows when readings are added. A model binds
its weights to reading ids, never to table positions, so it is accepted when its revision is the same as or lower than
the inventory's revision (a newer inventory only adds readings the model never scored, which score zero) and rejected
when it is higher (the model may score readings this build does not know). A model of another feature set, or one
trained with another concept catalog (another version or another hash of the tables), is rejected too, because its keys
and its concept prior mean something else. The loader accepts a well-formed file whatever it records, and the
classifier, which needs both the model and the inventory, makes the decision and the provider reports it as the status
`Incompatible`, a status value and never an exception on the speech path (see *HeteronymClassifier Design*).

**Concept layer (decision).** The context of a target word can be described in named, human-readable concepts (the
`ConceptCatalog`) before any weight is learned: the tagged sentence is the first two layers, the catalog the third, and
the model weighs the concepts that hold, one feature per concept under a key derived from the concept's name. The
concepts are data, two embedded tables with a strict format, so that the
vocabulary is reviewed as text, a change of it is a deliberate edit with a new fingerprint, and a model records which
catalog it was trained against; they are decided by a compiled evaluator that reads only the token description the
feature extractor already defines, so the trainer and the runtime reach the same concepts for the same sentence. The
unit depends on `ContextToken`, `HeteronymContext` and `FeatureHashing`, and the feature extractor calls it. The
alternatives were rejected for stated reasons: concepts written as code would hide
the vocabulary in methods and make a change a release, and an interpreter over the rule text for every target would cost
about ten times the feature extraction (see *ConceptCatalog Design*).

**Embedded data and the model.** The inventory tables are the repository's data files, embedded by link under fixed
manifest names, so the data has one source of truth. The model is the committed file `Resources/heteronyms.bin` that the
trainer writes, embedded under the manifest name `DemaConsulting.Speech.Text.En.Resources.heteronyms.bin`, so
`HeteronymModelProvider.Embedded` is configured and loads it on first use. A provider with no source
(`HeteronymModelProvider.None`) is not configured: the analyzer sees that without loading anything and emits no
classified readings. The two concept tables (`Resources/concepts.tsv` and `Resources/lists.tsv`) are embedded the same
way, under the manifest names `DemaConsulting.Speech.Text.En.Resources.concepts.tsv` and `.lists.tsv`, and
`ConceptCatalog.Embedded` parses them on first use.

**Concurrency.** Every unit is immutable after construction or stateless. The default inventory and each provider's
result are created under `Lazy<T>` with `ExecutionAndPublication`, so concurrent first use loads each exactly once. The
provider caches a failure as a status value and never as a cached exception, so a corrupt model is opened once and
reported consistently. A defective embedded inventory table is a broken build with nothing to degrade to; it throws
`InvalidDataException` and is not retried. The classifier and the model are read-only after loading, so one classifier
serves any number of concurrent requests; the feature buffers of a classification are on the stack, so a
classification allocates nothing.

**Cancellation.** Nothing in this subsystem checks a cancellation token: a classification is a few hundred integer
additions, and a model load is a single bounded operation. The analyzer checks its token before each candidate word and
so never starts a classification for a canceled request.
