### TrainingCorpus

**Purpose**: Read the training and development data and turn every labeled row into what the model sees: the features
and the concepts of the target word, prepared with the analyzer's own tokenizer, tagger, token description, feature
extractor and concept catalog, together with the headword group of the row and the context needed to extract its
features again. The unit is the only place of the trainer that opens a data file for training, and it opens exactly
four.

**Data Model**:

- `LabeledRow` (an internal sealed record): `Id`, `ReadingId`, `Sentence`, `Start` and `End` (UTF-16 offsets of the
  target, end exclusive) and `Source`. `IsNatural` is true when the source starts with `harvest-` (natural text, as
  opposed to generated or independently written text)
- `PreparedRow` (an internal sealed class, immutable): the labeled row, the inventory index of its form (`FormIndex`),
  the inventory index of the labeled reading (`LabelIndex`), the candidate reading indexes of the form in table order
  (`Candidates`), the **headword group** of the form (`Group`: the group every candidate lies in, since the inventory
  derives a group from the lemmas that share a form), the tagger's part of speech of the target (`Upos`), the **feature
  keys** of the target (`Features`: the features of the sentence, then one feature per active concept, with
  `LegacyCount` the number of leading keys that are features of the sentence), the **concept bits** (`ConceptBits`: one
  bit per concept of the embedded catalog that holds for the target), and the **classifier context** (`Context`, the
  described tokens of the sentence, and `Target`, the target's index in it) that the trainer needs to extract the
  identity of every feature again. A row is **aligned** when its target span is exactly one token of the runtime
  tokenization; only an aligned row has a tag, features, concepts and a context (`IsAligned`). A row is **ambiguous**
  when its form has more than one candidate (`IsAmbiguous`); a one-candidate form carries no signal
- `TrainingCorpus` (an internal sealed class, immutable after loading): the `ReadingInventory`, the part-of-speech
  hints of every reading (the `|`-separated `pos_hint` column of `readings.tsv`, split, by reading index), the prepared
  training rows and development rows in the order of their files, the **data hash** (of the exact bytes of the four
  files, so a reordered file has another one) and the **features hash** (of the feature stream in file order), and the
  version of the part-of-speech package (`TaggerVersion`). The order of the rows is the order of the files; no later
  step depends on it except those two hashes (the fit takes the rows in a canonical order of their content)
- `RowPreparer` (an internal static class): the reader of one labeled data file and the preparer of one row

*Isolation (a structural property).* `Load` opens exactly four files of the data folder: `train.tsv`, `dev.tsv`,
`readings.tsv` and `forms.tsv`, each by a name held in this unit. It never lists the folder and never names a holdout
file, so the holdout sets cannot influence a model by construction, not by convention. The evaluator opens a holdout
file only through its own, explicit set names (see *HeteronymEvaluator Design*).

*The data hash* is the SHA-256 of the canonical listing `name TAB sha256 LF` of the four input files in ordinal name
order (`dev.tsv`, `forms.tsv`, `readings.tsv`, `train.tsv`), with each file hashed over its raw bytes. A change of any
training or selection input changes it and an edit of any other file of the folder does not. It is stored in every
model header and in the training record.

*The features hash* is the SHA-256 of the ordered feature stream of the prepared rows (training rows, then development
rows): for each row its id and its label, each followed by a zero byte, a flag for alignment and, for an aligned row,
the number of features of the sentence, the number of keys and the keys (the features of the sentence followed by the
concept features), as little-endian 32-bit values. A drift of the tagger, the extractor or the concept catalog therefore
shows even when the data files are unchanged; the training record keeps it for diagnosing exactly that.

**Key Methods**:

- **RowPreparer.ReadRows(path, name)**: reads a labeled file strictly through `TsvTable` (the header must be the data
  set's row header) and parses the offsets. A table finding, a non-numeric offset, an empty span or a span outside the
  sentence is an `InvalidDataException` that names the file (and the line for a span)
- **RowPreparer.Prepare(row, inventory, adapter, keepContext)**: the runtime parity path. It looks the target up as a
  form of the inventory (the label must be a candidate of that form whatever the tokenization says), neutralizes the tag
  placeholders the way the analyzer does (`EnglishTextAnalyzer.NeutralizePlaceholders`), splits and tags the sentence
  with `PartOfSpeechAdapter.Analyze`, finds the token that is exactly the target span, describes the sentence with
  `PartOfSpeechAdapter.DescribeSentence`, extracts the feature keys with `HeteronymFeatureExtractor.Extract` and the
  concept bits with `ConceptCatalog.Evaluate`, and takes the group of the first candidate. Every step is the runtime's
  own unit (internals visible to the tool), so the features cannot differ from what the analyzer computes. The
  classifier context is kept when `keepContext` is set (the corpus always sets it). When no token has exactly the
  target's span the row is returned not aligned, with no features, no concepts and no context. A target that is not a
  form, or a label that is not a candidate of it, is an `InvalidDataException`
- **TrainingCorpus.Load(dataRoot)** and **Load(dataRoot, adapter)**: read the four files (a missing file or invalid
  UTF-8 is an `InvalidDataException`; the offsets of a row must be non-negative integers in their canonical text, no
  leading zero or sign, `TsvTable.TryParseCanonicalInt32`), compute the data hash from the file bytes as loaded, parse
  the inventory from the two tables with the current inventory version, read the part-of-speech hints, prepare every row
  of `train.tsv` and then of `dev.tsv` while feeding the features hash, and return the corpus. The overload with an
  adapter lets tests supply one
- **TrainingCorpus.TaggerVersion**: the informational version of the part-of-speech assembly without build metadata,
  read once

**Error Handling**: every defect of the input is an `InvalidDataException` with a message that names the file, the
line or the row id; null arguments throw `ArgumentNullException`. The commands turn the exception into the usage error
exit code. No exception is swallowed.

**Dependencies**: from the TrainingDataSubsystem, `TsvTable`, `CheckReport` (only as the collector of the table's
findings) and the row header of `TextEnDataSet`; from the HeteronymSubsystem, `ReadingInventory`,
`HeteronymFeatureExtractor`, `ConceptCatalog` and `HeteronymContext` (through `ContextToken`); from the
AnalysisSubsystem, `PartOfSpeechAdapter` and `EnglishTextAnalyzer.NeutralizePlaceholders`; the OTS item
`DemaConsulting.PartOfSpeech` for its version only; and the framework (hashing, UTF-8).

**Callers**: `HeteronymTrainer` (the rows by group), `ConceptPriorTrainer`, `ModelSelection`, `HeteronymEvaluator`,
`TrainCommand`, `TrainPriorCommand`, `EvaluateCommand`, `EvaluateExternalCommand` and the unit tests.
