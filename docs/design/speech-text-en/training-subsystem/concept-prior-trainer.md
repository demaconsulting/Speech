### ConceptPriorTrainer

**Purpose**: Fit, store and apply the frozen shared layer of the heteronym model: the weight that each shared-scope
concept adds to the readings of each role that several lemmas have (such as `noun` or `verb`), learned once from all
headwords together and then held fixed while every headword is fitted. The unit holds `ConceptPriorTrainer` (the global
fit, the shared roles and the held-out-lemma cross-validation), `ConceptPrior` (the prior, its canonical file and its
sums) and the small values `PriorWeight`, `PriorProvenance` and `PriorCrossValidation`.

*Why it is frozen.* Every headword's fit takes the prior's score as a fixed offset, and the runtime adds the same score
to every candidate. If the prior were refitted with the rows, an edit to one word would move the prior and so every
word's weights. Because it is an input file instead, a headword's weights depend on that headword's rows, on this file
and on the settings, and on nothing else. Only the `train-prior` command writes the file, as a deliberate step; the
training record pins its SHA-256 and `train` never changes it.

**Data Model**:

- `PriorWeight` (an internal read-only record struct): the role (the text after the first dot of a reading id), the
  concept name and the stored integer weight, on the scale of the model's weights; never 0 and never -32768
- `ConceptPrior` (an internal sealed class, immutable and thread-safe): the concept catalog its weights refer to, the
  scale and the temperature the weights are stored with (always usable, a scale of at least 1 and a finite temperature
  above 0, also without a weight; 0 only for the in-memory `None` prior that is never stored), the
  weights in canonical order (role, then concept name, both ordinal), the weight of each concept index by role, and the
  `Sha256` of the file bytes as lower-case hex, the identity the trained model records, and its provenance
  (`PriorProvenance`, null only for a prior that exists in memory and has no file). `Count` is the number of weights
- `PriorCrossValidation` (an internal sealed record): the held-out rows decided correctly and the rows scored, over all
  folds and in each fold; `BasisPoints` is the accuracy in basis points (9290 is 92.90%), rounded half up with exact
  integer arithmetic, `(2 * correct * 10,000 + rows) / (2 * rows)`, and 0 when no row was scored
- `ConceptPriorTrainer` (an internal static class, stateless and thread-safe): `Folds` is 5 and
  `MinimumLemmasOfSharedRole` is 2

*Shared roles.* The lemma of a reading is the text of its id before the first dot (`lead.noun` is `lead`); its role is
the text after it. A role is shared when readings of at least two lemmas of the inventory have it. Whether a concept is
of word scope or shared scope is a property of the catalog's concept table (`scope`); a word-scope concept (a topic that
means something for one word only) has no shared weight.

*The fit.* A training row takes part when it is aligned, has more than one candidate, its labeled reading has a shared
role and at least one other candidate has a shared role. The problem handed to `LogisticSolver` is one global
multinomial logistic regression over all taking rows:

- the candidates of a row are its readings that have a shared role; there is no offset and there is no bias
- the features of a candidate are the shared-scope concepts that hold for the target (the row's concept bits without the
  word-scope bits), and the parameter of a feature is the pair of the candidate's role and the concept, so the weights
  are what each concept says about a role across every word
- a natural row counts `NaturalWeight` times and every other row once; the penalty of every parameter is
  `Lambdas.Prior`; the rows are taken in the canonical order of `HeteronymTrainer.CompareRows` and the parameters are
  sorted by role and concept name (ordinal), so the fitted weights depend on the set of rows only and not on the file
  order or the catalog order
- the development rows are not used
- the solution is quantized and pruned like the weights of a headword (`HeteronymTrainer.Quantize` with the settings'
  unit and prune threshold), and the weights that are not zero make the prior, stored with the settings' scale and
  temperature. A fit with no taking row gives a prior without weights

*Held-out-lemma cross-validation.* `CrossValidate` takes the sorted list of all lemmas of the inventory, assigns lemma
`i` to fold `i mod 5`, and for each fold fits a prior on the training rows whose labeled lemma is not in the fold, then
scores every aligned, ambiguous training and development row of a lemma of the fold by the prior alone: the candidate
with the greatest sum of the prior's weights for its role over the row's active concepts wins, and an exact tie keeps
the earlier candidate, the runtime's rule. Only lemmas all of whose readings have a shared role are scored (the prior
has nothing to say about the others), so each such row is scored exactly once. The number answers whether a change of
the concept catalog, of the prior's strength or of the tagger helps the layer that new words rely on, without a word
being in its own fit.

*The file `concept-prior.tsv`.* UTF-8 without a byte order mark, LF line ends and a final LF; every cell separated by
one tab; no blank line and no comment. Lines 1 to 15 are metadata, `name TAB value`, each once and in this order:

| Line | Name | Value |
| --- | --- | --- |
| 1 | `# concept-prior` | the file layout version, `2` |
| 2 | `# scale` | the scale the weights are stored with: digits only |
| 3 | `# temperature` | the temperature the weights are stored with: the round-trip text of the 32-bit float |
| 4 | `# concepts-sha256` | the SHA-256 (64 lower-case hex digits) of the embedded concept catalog tables |
| 5 | `# concepts-version` | the version of the concept catalog the prior was fitted with |
| 6 | `# tagger-version` | the version of the part-of-speech package: letters, digits and `.-+_`, up to 64 characters |
| 7 | `# feature-set-version` | the feature-set version of the extractor |
| 8 | `# trainer-version` | the version of the trainer |
| 9 | `# lambda-prior` | the prior regularization of the fit, in the round-trip form of the double (`10`) |
| 10 | `# prune-threshold` | the prune threshold of the fit |
| 11 | `# natural-weight` | the natural-row weight of the fit |
| 12 | `# data-sha256` | the data hash of the corpus the prior was fitted on (64 lower-case hex digits) |
| 13 | `# lemma-cv-correct` | the held-out-lemma rows the prior decided correctly |
| 14 | `# lemma-cv-rows` | the held-out-lemma rows scored |
| 15 | `# lemma-cv-bp` | the accuracy of lines 13 and 14 in basis points, rounded half up (checked) |

Lines 5 to 15 are the *provenance* (`PriorProvenance`, see below). Every number is in its canonical decimal form (digits
only, no sign, no leading zero), and the reader refuses a value that is not in it. Line 16 is the table header
`role TAB concept TAB weight`. Each following line is one weight: the role, the concept name
and the stored integer in its canonical decimal form (an optional minus sign, no plus sign, no leading zero, within
16-bit range). The lines are ordered by role and then by concept name with ordinal comparison, without a repeated pair.
The concepts are named, never numbered, so reordering the catalog changes nothing in the file; the catalog hash must
match the embedded catalog's, so a prior is never applied to a catalog it was not fitted with. The weights are the
stored integers, so the file is the exact artifact the model image takes, with no rounding in between. An empty prior is
the sixteen header lines, with the scale and the temperature of the recipe it was made for (`train-prior --empty` writes
the settings' own, `64` and `19.6` for the default recipe); the reader checks them as strictly as it does those of a
prior with weights, so `0`, a negative scale, a zero, negative, infinite or not-a-number temperature never reads as an
empty prior. The file's SHA-256 is the hash of its bytes, which is the identity `training.json` pins and the model
records. File version 1 (four metadata lines, no provenance) is refused with a message that names the version and asks
for `train-prior`; the weights of a version 1 file and of the version 2 file made from the same fit are the same.

*Provenance.* `PriorProvenance` is what the frozen prior says about its own fit: the catalog, tagger, feature-set and
trainer versions of the build that fitted it, the prior strength, prune threshold and natural weight, the data hash of
the corpus it was fitted on and the held-out-lemma cross-validation of those rows. It is written by `train-prior`
together with the weights and by nothing else, so it cannot be relabeled by adding rows to the training data or by
training: the data hash is that of the rows the prior *was* fitted on, and the record copies it. `Validate` requires
ranges (versions, strength greater than 0 and at most 1,000,000, prune threshold 0 to 1,000, natural weight 1 to 100), a
well-formed tagger version, a lower-case SHA-256 and a cross-validation that is consistent with itself (correct rows not
above the rows scored, basis points equal to `PriorCrossValidation.BasisPointsOf`). `Of(corpus, settings, validation)`
builds it for a fit with the versions of the build; `RequireFittedWith(settings)` is the check `train` makes: the
strength, the prune threshold, the natural weight and the concept catalog version are the settings a headword fit shares
with the prior fit, and a recipe that differs is an `InvalidDataException` that names each difference and asks for
`train-prior` with the same settings (the scale and temperature are checked by `RequireStoredWith`);
`IsReproducibleFrom(corpus)` tells whether the evidence can be recomputed from the data at hand (the same data hash and
the same versions), which `train --check` uses to decide whether to recompute the cross-validation. The versions, the
data hash and the cross-validation are evidence; the four settings above are enforced. A prior that was just fitted has
no provenance until `ConceptPriorTrainer.Record` gives it one (`WithProvenance`); such a prior exists only in memory,
cannot be saved, and has no file form (its `Serialize` text omits the provenance lines, so its `Sha256` can never equal
the hash of a file).

**Key Methods**:

- **ConceptPrior(catalog, scale, temperature, weights, provenance)**: orders the weights canonically and validates
  them: the scale
  is at least 1 and the temperature finite and greater than 0, with or without a weight; the provenance, when there is
  one, is valid; each weight names a concept of
  the catalog that is not of word scope, has a role that is not empty and satisfies the reading-id grammar
  (`ReadingIdSyntax.IsValid("a." + role)`, the check the model writer and the runtime loader apply: lower-case ASCII
  letters, digits and hyphens in one or two dot-separated segments, no segment starting or ending with a hyphen, at most
  64 characters with the `a.` prefix), is neither 0 nor -32768, and no pair of role and concept repeats; the strict
  reader applies the same check to the role of each line, so a malformed role fails at parse time and never later in the
  model writer. Defects are `InvalidDataException`; null
  arguments are `ArgumentNullException`
- **ConceptPrior.None(catalog)**: the in-memory prior without weights and without a recipe (scale and temperature 0),
  for code that fits with the layer switched off and never stores it; it accepts any settings, and its bytes are not a
  valid prior file, so the reader refuses them
- **WithProvenance(provenance)** and **ToRecord()**: the same prior with a provenance (validated; the `None` prior
  refuses one); and the `PriorRecord` of the training record, a copy of the file's hash, weight count, scale,
  temperature and provenance (an `InvalidOperationException` for a prior without provenance)
- **ConceptPriorTrainer.Empty(settings, catalog)**: the explicit empty prior (the shared layer switched off): no weight,
  stored with the validated settings' scale and temperature and the catalog's hash, so its file has the settings' scale
  and temperature in the metadata lines and no weight line; nothing is fitted
- **Sum(role, active)**: the sum of the stored weights of the role over the concepts whose bit is set in the 128-bit set
  `active`, in integer units; 0 for a role that has no weight
- **RequireStoredWith(settings)**: a stored prior, with or without weights, must have the settings' scale and the bit
  pattern of the settings' temperature, otherwise an `InvalidDataException` names both and asks for `train-prior` again;
  only the in-memory `None` prior has nothing to check
- **ToModelInput()**: one `ModelPriorInput` per weight in file order: the role, the concept's 32-bit feature key
  (`ConceptCatalog.FeatureKey`) and the weight
- **Serialize()**, **Parse(bytes, catalog)**, **Load(path, catalog)**, **Save(path)**: the canonical file bytes; the
  strict reader, which refuses invalid UTF-8, a byte order mark, a carriage return, a missing final line feed, another
  file version (checked first, so an old file is told from a damaged one), fewer than the sixteen header lines, a
  metadata line that is not `name TAB value` in its place (an unknown, missing, repeated or reordered line included), a
  scale that is not digits in their canonical text (a leading zero, a plus sign, a fraction, an exponent or white space
  is another text of the same value, read through `TsvTable.TryParseCanonicalInt32`) or a temperature that is not in the
  canonical form, another catalog hash, a provenance value that is not in its canonical form or fails `Validate`, a
  table header that is not the documented one, a weight line that is not three cells with a canonical 16-bit integer,
  weights out of canonical order or repeated, and every defect the constructor refuses (the message names the line and a
  fixed reason; nothing is repaired). Last, the reader renders the prior it read with `Serialize` and requires the
  result to equal the bytes it was given, byte for byte, so no edit that keeps every value can pass (the message names
  the first line that differs); a prior read from a file keeps those bytes and its `Sha256` is the hash of the bytes as
  loaded, which for an accepted file are also the bytes of `Serialize`. `Load` also refuses a missing file as an
  `InvalidDataException`; `Save` replaces the file, the folder must exist (an `IOException` otherwise) and a prior
  without provenance is an `InvalidOperationException`
- **ConceptPriorTrainer.SharedRoles(inventory)** and **LemmaOf(readingId)**: the shared roles and the lemma of a reading
  id
- **ConceptPriorTrainer.Fit(corpus, settings, catalog)**: validates the settings and fits as described; an unconverged
  solver is an `InvalidDataException` with the stop reason and gradient; the prior has no provenance yet
- **ConceptPriorTrainer.CrossValidate(corpus, settings, catalog, empty)**: the five-fold held-out-lemma measure; with
  `empty` no prior is fitted and every fold scores with the empty prior, so every row goes to the earlier candidate (the
  tie rule) and the number is the accuracy of a model without a shared layer on the same rows
- **ConceptPriorTrainer.Record(prior, corpus, settings, validation)**: the prior with its provenance
  (`PriorProvenance.Of`): the recipe, the versions of the build, the data hash of the corpus and the cross-validation

**Error Handling**: null arguments throw `ArgumentNullException`; settings out of range, a solver that did not converge
and every defect of a prior, of its provenance or of its file throw `InvalidDataException`; nothing is repaired or
swallowed. The unit does file I/O only in `Load` and `Save`.

**Dependencies**: `FitSettings` (the recipe and its validation), `LogisticSolver`, `HeteronymTrainer` (the canonical row
order and the quantization), `TrainingCorpus` (the prepared rows, the inventory, the data hash and the tagger version),
`ModelSelection` (the trainer version), `TrainingRecord` (the `PriorRecord`), and from the HeteronymSubsystem
`ConceptCatalog` (the concept names, scopes, feature keys, version and hash), `HeteronymFeatureExtractor` (the
feature-set version), `ReadingInventory` (the roles) and the model writer's `ModelPriorInput`.

**Callers**: `HeteronymTrainer` (the offsets of every fit), `ModelSelection` (the prior stored in the model),
`TrainCommand` (loads the prior, refuses a stale one or a recipe it was not fitted with, copies its description into the
record), `TrainPriorCommand` (fits, cross-validates, records the provenance and writes the file), `EvaluateCommand`
(loads the prior of the margin study and checks it against the record), `QualityStudy` (the prior kept in every refit)
and the unit tests.
