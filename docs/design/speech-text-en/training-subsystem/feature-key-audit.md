### FeatureKeyAudit

**Purpose**: Show that the feature keys of a headword group mean what they say. A model stores a weight for each reading
and 32-bit feature key, so two different features that share a key would be one feature to the model. The unit records
the features of an extraction together with what each is (its template and arguments), refuses a group in which two
different features share a key, and tells the family of the feature that a key stands for. The unit holds
`FeatureKeyAudit`, `FeatureRecorder`, `RecordedFeature` and `FeatureIdentity`.

*Why.* A key is a 32-bit hash, so the chance that two different features of a group share one is about one in 2^32 per
pair of features; it is not expected, but "not expected" is not a guarantee. The audit turns a collision into a visible
failure with the two features named, and never into a silent change of the model. The check is per group because the
model keeps one dictionary of keys per group (no weights are shared between words).

**Data Model**:

- `FeatureIdentity` (an internal read-only record struct): what a feature is: the template number and the template's two
  arguments (`First`, `Second`); for a concept feature the template is `HeteronymFeatureExtractor.ConceptTemplate`, the
  first argument is the concept index and the second is 0
- `RecordedFeature` (an internal read-only record struct): a 32-bit key and its `FeatureIdentity`
- `FeatureRecorder` (an internal read-only record struct implementing the extractor's `IFeatureObserver`): holds a list;
  `Observe(key, template, first, second)` appends a `RecordedFeature`. The extractor calls it for every feature it
  writes, in the order it writes them, and copies the struct (the list is shared), so one instance belongs to one
  extraction and is not thread-safe
- `FeatureKeyAudit` (an internal sealed class): the name of what is audited (the group name, shown in a message) and the
  identity of every key seen so far; `KeyCount` is the number of distinct keys. One instance audits one group and is not
  thread-safe

*The kind of a key.* The family of a feature follows its template, by the table of the feature-set definition
(`HeteronymFeatureExtractor.KindOf`), and decides the regularization class of the key's weights (see *FitSettings
Design*):

| Family | Templates |
| --- | --- |
| Bias | the bias |
| Lexical | target form, words, bigrams, surround, neighbor suffixes, bag of words, previous word with target |
| Part of speech | the target's tag (alone and with context), the neighbors' tags, the tag bigram |
| Concept | the concept template (one feature per active concept) |
| Structure | every other template |

The lexical templates are the ones that name particular words: the target's own form, the word at an offset, the
previous and the next bigram, the surround, the suffixes of the neighbors (two lengths), the content-word bag and the
previous word together with the target. The structure templates are the target's suffix and shape, the neighbors'
shapes, the closed class and the class pairs, the function words, the distances to determiners, modals, `to`,
auxiliaries and negations, the sentence start, the position, the punctuation before and after, and the last word.

**Key Methods**:

- **FeatureKeyAudit(scope)**: a null scope throws `ArgumentNullException`
- **Add(feature)**: records a feature. A key not seen before is remembered with its identity. A key seen before with the
  same identity is the same feature again and is accepted. A key seen before with another identity is a collision:
  `InvalidDataException` whose message names the scope, the key (`0x` and eight hexadecimal digits) and both features by
  template and arguments, and asks to change the feature hashing before training
- **KindOf(key)**: the family of the feature the key stands for, taken from the template of its identity; a key that was
  never added throws `KeyNotFoundException`
- **KeyCount**: the number of distinct keys
- **FeatureRecorder.Observe(...)**: appends the feature to the list

**Error Handling**: a collision is an `InvalidDataException` with the message above; a missing scope is an
`ArgumentNullException`; an unknown key is a `KeyNotFoundException` (a defect of the caller). The unit does no I/O and
swallows nothing.

**Dependencies**: from the HeteronymSubsystem, `HeteronymFeatureExtractor` (the `IFeatureObserver` interface, the
template numbers and the `KindOf` table) and `FeatureKind`.

**Callers**: `HeteronymTrainer` (it extracts the features of every row again with a recorder, audits them per group
before fitting, and takes the family of each parameter's key from the audit) and the unit tests.
