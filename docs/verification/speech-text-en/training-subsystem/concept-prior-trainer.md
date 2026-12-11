### ConceptPriorTrainer Verification

#### Verification Approach

`ConceptPriorTrainer` (with `ConceptPrior`, `PriorWeight` and `PriorCrossValidation`) is verified by automated unit
tests in two files under `test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/`. `ConceptPriorTests.cs`
builds priors from named weights of the embedded concept catalog and checks the file, the hash, the strict reader and
the sums directly. `ConceptPriorTrainerTests.cs` fits and cross-validates on the small corpus of the grouped corpus
fixture: the lemmas `bass` (roles that no other lemma has), `lead`, `record`, `wind` and `wound` with the roles `noun`
and `verb` shared by several lemmas, and training rows that follow clear phrase patterns, so that the shared roles and
the eligible lemmas are known in advance. The tests use the real tokenizer, tagger, feature extractor and solver;
nothing is mocked. The strict reader is tested with a theory in which one defect at a time is introduced into the text
of a valid file.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each fixture test builds and deletes its own temporary data folder; the file test writes to a unique
  temporary file and deletes it
- **Settings**: the fit tests use the committed recipe without pruning, so the small corpus keeps its weights

#### Acceptance Criteria

- **Shared roles**: the shared roles of the fixture are exactly `noun` and `verb`; the lemma of `lead.noun` is `lead`
  and of `a.b.c` is `a`; a null inventory throws `ArgumentNullException`.
- **Shared fit**: the fit has weights, stored with scale 64 and temperature 19.6; every weight is a non-zero integer of
  the role `noun` or `verb` and of a concept that is not of word scope.
- **Training rows only**: the same prior bytes come from the reversed training file and from a corpus without
  development rows, and other bytes from a corpus with some training rows removed.
- **Empty prior**: a corpus whose only row is a `bass` row (roles that are not shared) gives a prior with 0 weights; the
  in-memory prior without a recipe (`None`) has no model input, a sum of 0 for every role and concept set, and bytes
  that the reader refuses (a file always carries the recipe's scale and temperature); the empty prior made with the
  default recipe reads back with 0 weights, scale 64, temperature 19.6 and the same hash, and is accepted by the default
  recipe; a null corpus and null settings throw `ArgumentNullException`.
- **Explicit empty prior**: `Empty(settings)` has 0 weights, the settings' scale and the embedded catalog's hash, the
  same bytes on every call, and throws for null and invalid settings; the cross-validation with `empty` scores the same
  rows per fold as the fitted one and counts the rows whose label is the first candidate as correct.
- **Fit failure**: a scale of 0 throws `InvalidDataException`; an iteration limit of 1 throws `InvalidDataException`
  whose message contains `did not reach the gradient tolerance`.
- **Canonical file**: four weights given in forward and reversed order give the same bytes; the bytes read back to the
  same weights, scale, temperature and hash; the text starts with the metadata lines `# concept-prior`, `# scale`,
  `# temperature` and `# concepts-sha256` and the header `role`, `concept`, `weight`, ends with a line feed and holds no
  carriage return; the hash is the SHA-256 of the bytes, has 64 hexadecimal digits and differs for a weight of 12 and
  13; the file round trips through the file system byte for byte.
- **Strict parse**: each of the twenty defects of the theory (a byte order mark, carriage returns, no final line feed,
  an empty file, a short header, another file version, a renamed scale line, a scale that is not an integer, a
  temperature that is not canonical, another catalog hash, another table header, a two-cell line, a plus sign, a zero, a
  weight of 40,000, unordered lines, a repeated line, an unknown concept, a word-scope concept and invalid UTF-8) throws
  `InvalidDataException`; a missing file throws `InvalidDataException`; null bytes, catalog, path or save path throw
  `ArgumentNullException`.
- **Weight validation**: an unknown concept, a word-scope concept, a weight of 0 or -32768, a repeated pair, a scale of
  0 and a temperature of 0 each throw `InvalidDataException`; so does an empty prior (no weight) with a scale of 0 or -1
  and with a temperature of 0, -19.6, not-a-number, positive infinity or negative infinity, both from the constructor
  and as a file (the file cases also include a scale and temperature of 0 together); an empty prior file with the right
  metadata reads, and with file version 2 or another catalog hash throws; so does every malformed role of the theory
  (empty, upper case, a space, leading or trailing space, leading or trailing hyphen, leading, trailing or doubled dot,
  three dot-separated segments, an underscore, non-ASCII letters, a line feed and a control character) and a role of 63
  characters (one over the grammar's limit), while a role of 62 characters and the well-formed roles `noun`,
  `verb-past`, `a1`, `0` and `noun.proper` are accepted and writable; the reader refuses a file whose role is upper
  case, has a space, starts or ends with a hyphen, is non-ASCII or has three segments; a null catalog or weights throw
  `ArgumentNullException`.
- **Sum**: with the weights noun 12 and 31 for two concepts and verb -5, the sums are 12, 43 (two concepts), 12 (a
  concept without a weight added), -5 for the verb, 0 for a role without a weight and 0 for no active concept; a null
  role throws.
- **Model input**: the entries are the role, the catalog's feature key of the concept and the weight, in file order.
- **Stored with**: a prior stored with scale 64 and temperature 19.6 accepts the default recipe and refuses scale 32 and
  a temperature numerator of 100; the prior without a weight made for scale 64 refuses scale 32 and a temperature
  numerator of 100 too, and one made for scale 32 refuses the default recipe and accepts scale 32; only the in-memory
  `None` prior accepts any scale; a null recipe throws `ArgumentNullException`.
- **Cross-validation**: the rows scored equal the aligned, ambiguous training and development rows of `lead`, `record`,
  `wind` and `wound` (the eligible lemmas) and not those of `bass`; the first fold, which holds `bass`, scores 0 rows
  and each other fold scores rows; the fold counts add up to the totals; the correct count lies between 0 and the rows;
  basis points equal the rounded accuracy; a second run gives the same counts.
- **Basis points**: 0 of 0 gives 0, 2 of 3 gives 6667, 5 of 5 gives 10,000, 1 of 2 gives 5000 and 1 of 20,000 gives 1.

#### Test Scenarios

##### Shared roles

**Tests**: `ConceptPriorTrainer_SharedRoles_Fixture_AreTheRolesOfSeveralLemmas`,
`ConceptPriorTrainer_LemmaOf_ReadingId_IsTheTextBeforeTheFirstDot` (a theory over two ids)

`noun` and `verb` belong to several lemmas of the fixture, `fish` and `music` to one.

##### Shared fit

**Test**: `ConceptPriorTrainer_Fit_Fixture_FitsSharedRolesAndSharedConceptsOnly`

##### Training rows only

**Test**: `ConceptPriorTrainer_Fit_Fixture_DependsOnTheTrainingRowsOnly`

The prior of the fixture is serialized, then again after the training file is written reversed, then again with the
development file emptied, then again with some `lead` noun rows removed.

##### Empty prior

**Tests**: `ConceptPriorTrainer_Fit_NoRowTakesPart_GivesAnEmptyPrior`, `ConceptPrior_None_HasNoWeights`,
`ConceptPrior_Parse_ExplicitEmptyPrior_ReadsBackAndIsAcceptedByItsRecipe`

##### Explicit empty prior

**Tests**: `ConceptPriorTrainer_Empty_Settings_GivesAPriorWithoutWeights`,
`ConceptPriorTrainer_CrossValidate_EmptyPrior_ScoresTheSameRowsByTheTieRule`

The empty prior has 0 weights, the settings' scale and the catalog hash in its file, is the same bytes every time and
rejects null and invalid settings. The cross-validation with `empty` has the same rows in every fold as that of a fitted
prior and counts as correct exactly the scored rows whose label is the first candidate, counted in the test from the
corpus.

##### Fit failure

**Tests**: `ConceptPriorTrainer_Fit_InvalidSettings_ThrowsInvalidDataException`,
`ConceptPriorTrainer_Fit_TooFewIterations_ThrowsInvalidDataException`

##### Canonical file

**Tests**: `ConceptPrior_Serialize_AnyOrder_IsCanonicalAndRoundTrips`, `ConceptPrior_Sha256_ChangesWithAnyWeight`,
`ConceptPrior_SaveAndLoad_RoundTrips`

##### Strict parse

**Tests**: `ConceptPrior_Parse_NonCanonicalFile_ThrowsInvalidDataException` (a theory over twenty defects),
`ConceptPrior_Load_MissingFile_ThrowsInvalidDataException`, `ConceptPrior_Parse_NullArguments_Throws`

Each defect is made in the text of a valid file with two weights and the reader must refuse it. The theory shows that
the reader refuses the defect; it does not check which message is given.

##### Weight validation

**Tests**: `ConceptPrior_Constructor_InvalidWeights_ThrowsInvalidDataException`,
`ConceptPrior_Constructor_MalformedRole_ThrowsInvalidDataException`,
`ConceptPrior_Constructor_RoleLength_RefusesOnlyWhatTheGrammarRefuses`,
`ConceptPrior_Constructor_WellFormedRole_IsAcceptedAndWritable`,
`ConceptPrior_Constructor_EmptyPriorWithUnusableSettings_ThrowsInvalidDataException`,
`ConceptPrior_Parse_MalformedRole_ThrowsInvalidDataException`,
`ConceptPrior_Parse_EmptyPriorWithUnusableSettings_ThrowsInvalidDataException`,
`ConceptPrior_Parse_EmptyPriorMetadata_ChecksVersionAndCatalogHash`

##### Sum

**Test**: `ConceptPrior_Sum_ActiveConcepts_AddsTheRoleWeightsOnly`

##### Model input

**Test**: `ConceptPrior_ToModelInput_UsesTheCatalogFeatureKeys`

##### Stored with

**Tests**: `ConceptPrior_RequireStoredWith_OtherScaleOrTemperature_Throws`,
`ConceptPrior_RequireStoredWith_EmptyPriorOfAnotherRecipe_Throws`

##### Held-out-lemma cross-validation

**Test**: `ConceptPriorTrainer_CrossValidate_Fixture_ScoresTheRowsOfEligibleLemmasOnce`

The five lemmas of the fixture fall into the five folds in alphabetical order, `bass` into the first; the test counts
the rows an independent filter selects and compares the total, the folds and the repeatability.

##### Accuracy in basis points

**Test**: `PriorCrossValidation_BasisPoints_RoundsHalfUp`

The `Describe` method that copies the prior's identity and the cross-validation into the training record is exercised
through the `train-prior` command tests of the TrainPriorCommand unit.
