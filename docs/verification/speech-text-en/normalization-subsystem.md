## NormalizationSubsystem Verification

### Verification Approach

The SpeechTextEn NormalizationSubsystem is verified through deterministic tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem` that need no network and no hardware. The
subsystem-level tests in `NormalizationSubsystemTests.cs` exercise the units together (the preparation and the
classifier, the cue context, the decision table, the reading builders, the verbalizers, the sentence-break policy and
the alignment model, with the real embedded word lists) exactly as the analyzer drives them, but without the analyzer,
the tagger or the diagnostics reporter. Two further test classes hold the subsystem to its specification:
`NormalizationExamplesTests.cs` to the labeled corpus, and `SpecConsistencyTests.cs` to the catalog of ideas.

**Test-only dependency on the real tokenizer.** The production normalization code takes plain token offsets and has no
dependency on the `DemaConsulting.PartOfSpeech` package. To feed it the tokens it would receive in production, the
tests use the helper `Fakes/NormalizationHarness.cs`, which calls the real `Tokenizer.Tokenize` of the OTS item (no
tagger is involved) and converts its sentences to the normalizer's token array, marking the first token of each
tokenizer sentence. This is a deliberate choice: the sentence-break rules are written against the tokenizer's real
conventions (which of `Dr.`, `Ave.` and `Sen.` stay whole, where the tokenizer breaks after a title), and a hand-built
token list would test only the author's belief about them. That the conventions hold is itself verified as an OTS item
(see *PartOfSpeech Verification*). The harness also supplies what must not share code with the production alignment
model: an **independent annotation applier** that sorts the replacement annotations by start, copies the gaps and
inserts each value, following the documented consumer algorithm without using `AlignedText`; the segment and
spoken-text helpers over a result (extension methods, not production members); the readers of the golden files with
their escape decoding; and `NormalizeWithOverrides`, which resolves the sample dictionary over the real tokenizer's
tokens exactly as the analyzer does.

**Golden file.** `TestData/normalization-cases.tsv` has the columns `id`, `input`, `spoken`, `sentences`, `ambiguous`
and `note` (the escapes `\t \n \r \uXXXX \\` are supported, and the sentences of the reconciled breaks are joined by the
broken bar). A row states the input, the exact text after the annotations are applied, the reconciled sentences and the
number of ambiguous resolutions (and no numeric fallback). The golden file and the examples corpus together must contain
at least 65 percent of the forms of the abbreviation table, so that the table stays exercised by owner-labeled examples;
the rest are data rows (rare book names, place names) that the data tests load and validate.

**Examples corpus.** `NormalizationExamplesTests.cs` normalizes the input of every row of
`data/normalization-examples/examples.tsv` (the real tokenizer, then the spans applied) and compares the result with the
`ideal` column, with runs of plain spaces counting as one, except for the rows of the committed `known-deviations.tsv`
(an `id` and a one-line reason each). The test asserts exactly that set: every row that is not listed matches its ideal,
and every listed row still deviates, so a stale entry fails the test and says to remove it. The exact-match rate (the
target is 97 percent) is reported in the failure message and never decides the result by itself. A second test, opt-in
through an environment variable, writes a report of every row for the developers. The `current` column of the corpus,
refreshed by an explicit update request, records what the normalizer speaks, so a change of the normalizer is reviewed
as a diff.

**Specification consistency.** `SpecConsistencyTests.cs` reads `data/normalization-examples/IDEAS.md` and the sources of
the decision table, and fails when a rule of the catalog does not exist in the code, a rule id in the code is not a rule
of the catalog, or an idea id of the code or of the `ideas` column of the corpus is not an idea of the catalog.

**Independent reference and property tests.** `Fakes/ReferenceNumberWords.cs` implements cardinals, ordinals, year pairs
and day ordinals by a different algorithm from the verbalizers and supplies the closed spoken vocabulary used by the
property tests. The alignment invariants are checked on seeded random text, so a failure is reproducible. Time is
deliberately not asserted: large and adversarial inputs are checked by their exact output, and cancellation by the
exception it raises, never by an elapsed time, a polling cadence or a visit count (those are design choices recorded in
the normalization subsystem design).

**Override sample dictionary.** `TestData/overrides-dictionary.tsv` is the sample pronunciation dictionary and
`TestData/overrides-cases.tsv` holds the golden rows that run against it (they are owned by the `PronunciationOverrides`
unit tests, see *PronunciationOverrides Verification*). The subsystem tests use the dictionary for random text and reuse
the rows for culture invariance. Only the behavior of the normalizer with directives is verified here.

The units are verified in isolation by their own test files (see the unit verification documents); the subsystem tests
cover what only the combination can show: the alignment contract on arbitrary text, the chunk safety of the spans, the
agreement with the corpus and the catalog, and the behavior on very large input.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK, on every target framework of the test project
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Files**: the golden file `TestData/normalization-cases.tsv`, the override sample dictionary
  `TestData/overrides-dictionary.tsv` and the override golden file `TestData/overrides-cases.tsv`, copied to the output
  folder; the embedded word lists of the library; and the specification and corpus files of
  `data/normalization-examples` (`IDEAS.md`, `examples.tsv`, `known-deviations.tsv`), read from the repository, not
  copied
- **Dependencies**: the real tokenizer of `DemaConsulting.PartOfSpeech` through `Fakes/NormalizationHarness.cs`; no
  network, no tagger, no audio hardware
- **Isolation**: every test builds its own inputs and results; the shared default word lists are immutable; the culture
  tests restore the current cultures in a `finally` block; the large-input tests carry a ten-minute cancellation that
  only ends a test which would never finish

### Acceptance Criteria

**Span contract** (`SpanContract`). Every row of the golden file produces the expected spoken text, reconciled sentences
and ambiguity count (a failure message names the row id). For seeded random hostile texts and random numeric text every
alignment invariant holds (ordered, disjoint, in-bounds, non-empty spans with whitespace-free edges, no placeholder, no
cut surrogate pair, empty values only for dropped characters, separating spaces exactly where a letter or digit touches,
segments that tile the text, text outside the spans unchanged, an independent applier that agrees with the result, valid
break edits, no break inside a span); the spoken value of every numeric span has no digit and stays in the closed
vocabulary; surrogate pairs, supplementary-plane digits and combining marks next to rules and numbers are never cut or
read.

**Chunk safety** (`ChunkSafety`). The real `SentenceChunker` keeps every replacement and pronunciation annotation of
random numeric and override text in exactly one chunk, for several chunk budgets, and no span holds white space, a
semicolon or a comma or colon that is not between two digits. The rule itself and the barrier-safe cut of a web address
are tested directly in the `TextNormalizer` and `DialectReadings` unit tests (see *TextNormalizer Verification* and
*DialectReadings Verification*).

**One decision table and traceability** (`OneDecisionTable`, `IdeaTraceability`). Every rule of the catalog exists in
the code, every rule id of the code is a rule of the catalog (the preparation rules `P-` and the directive rule `D-0`
are the documented exceptions) and every idea id named by the code or by the corpus is an idea of the catalog.

**Word lists** (`DataDrivenLists`, `StrictListValidation`). A new acronym, abbreviation, unit or cue-word row added to
an in-memory table is found with no code change; every embedded table loads clean with rows in every list; a table with
a wrong header, a duplicate key, an unknown enumeration value or a spoken form that breaks the grammar fails the load
with the file, the line and the reason; the golden file and the corpus contain at least 65 percent of the forms of the
abbreviation table.

**Shared verbalizers** (`SharedVerbalizers`). The number words of a value equal those of the independent reference for
every value of the tested ranges, the spoken text of numeric spans stays in the closed vocabulary, and a single zero
among other digits is spoken `oh` and no other zero is.

**Readings** (`NumberReading`, `CurrencyReading`, `TimeReading`, `AbbreviationResolution`,
`AddressAndIdentifierReading`, `RomanNumerals`, `SymbolsAndMarks`, `AcronymHandling`). Every golden row passes, the
corpus rows of the families are spoken as labeled except for the known deviations, the sentence breaks of numbers and
dates fall only where the sentence ends (not inside `3.5`, `$1.25` or `Jan. 5, 2024`, but after `We finished in May.`),
single huge numeric tokens are left as written and counted, and at least 65 percent of the forms of the abbreviation
list appear in a golden or corpus input.

**Sentence boundaries and clitics** (`SentenceBoundaries`, `CliticRoles`). A sentence-final abbreviation ends its
sentence and keeps its period, a title before a name does not end one, and a directive never moves a break; clitics are
classified from their context only when asked, in order, and a token that a directive handles is not classified.

**Token directives** (`TokenDirectives`). For seeded random hostile texts resolved against the sample dictionary every
directive is counted exactly once as applied or ignored, replacements and pronunciation marks form one ascending,
disjoint sequence with whitespace-free edges, spelled spans are letter sequences, and an independent consumer agrees
with the production application; the real chunker keeps every annotation in exactly one chunk; a directive on any word
never changes the reconciled sentence breaks; and a dictionary that matches nothing gives a result equal in every
respect to that of no dictionary.

**Long input, linear time and cancellation** (`LongInputAndCancellation`, `LinearTime`). One megabyte of realistic,
repetitive and numeric text normalizes, away from its two ends, exactly as the same repetitions do in a short text;
one-megabyte single tokens give one span per separator on its exact character, and a numeric one is left as written and
counted; concurrent and repeated normalization of one text gives identical results; and a cancellation during
normalization ends the analysis with `OperationCanceledException` and no diagnostics.

**Culture independence** (`CultureIndependence`). The golden and override rows give the same results under the Turkish,
Azeri, Arabic, German, Thai and Persian cultures.

**Examples corpus** (`ExamplesCorpus`). Every row that is not a known deviation is spoken as its ideal and every known
deviation still deviates; the report test writes its file only when asked.

### Test Scenarios

#### Golden file

**Tests**: `NormalizationSubsystem_GoldenFile_EveryRow_MatchesExpectedSpokenTextSentencesAndAmbiguity`,
`NormalizationSubsystem_GoldenFile_Coverage_ContainsEveryLexiconForm`

Every golden row is normalized through the real tokenizer, the annotations are applied by the independent applier and
the spoken text, the reconciled sentences, the ambiguity count and the absence of a numeric fallback are compared; the
coverage test checks that the golden inputs and the corpus inputs together contain at least 65 percent of the forms of
the abbreviation table.

#### Alignment contract on arbitrary text

**Tests**: `NormalizationSubsystem_AlignmentContract_RandomHostileText_SatisfiesAllInvariants`,
`NormalizationSubsystem_AlignmentContract_RandomNumericText_SatisfiesAllInvariants`,
`NormalizationSubsystem_AlignmentContract_RandomTextWithOverrides_SatisfiesAllInvariants`,
`NormalizationSubsystem_Numbers_NoDigitsInSpokenText_AndOnlyClosedVocabulary`

Seeded random texts assembled from hostile pieces, from numeric shapes (including the examples corpus inputs) and from
the sample dictionary are normalized, and every invariant of the alignment contract is asserted on each result.

#### Characters at span edges

**Tests**: `NormalizationSubsystem_Normalize_SurrogatePairsNextToRules_AreNeverCut`,
`NormalizationSubsystem_Normalize_CombiningMarksAroundAbbreviations_KeepSpansOnTokenEdges`,
`NormalizationSubsystem_Normalize_NumericSurrogatesAndCombiningMarks_AreNeverCutOrRecognized`

Supplementary-plane characters, combining marks and surrogate pairs next to abbreviations, symbols and numbers never end
up inside a cut span, and a supplementary-plane digit is not read as a digit.

#### Chunk safety with the real chunker

**Tests**: `NormalizationSubsystem_NumericSpans_RealChunker_KeepsEveryAnnotationInExactlyOneChunk`

The replacement and pronunciation annotations of random numeric and override text are applied to the Speech library's
real `SentenceChunker.ChunkAligned` for several budgets, and each annotation lies wholly inside one chunk.

#### Sentence breaks

**Tests**: `NormalizationSubsystem_SentenceBreaks_NumbersAndDates_BreakOnlyWhereTheSentenceEnds`,
`NormalizationSubsystem_Normalize_DirectiveAnywhere_NeverChangesSentenceBreaks`

Sentences with numbers, dates and abbreviations break only where the sentence ends, and a seeded differential test shows
that a directive on any token leaves the reconciled breaks unchanged.

#### Directives

**Tests**: `NormalizationSubsystem_Normalize_DictionaryWithoutHits_EqualsNoDictionary`

A dictionary whose entries match nothing in the text gives a result equal in every respect to that of no dictionary.

#### Long input, repetition and concurrency

**Tests**: `NormalizationSubsystem_Normalize_LargeRepetitiveTexts_NormalizeEveryRepetitionAlike`,
`NormalizationSubsystem_Normalize_OneHugeToken_NormalizesEverySeparatorAsInAShortToken`,
`NormalizationSubsystem_Normalize_OneHugeNumericToken_IsLeftAsWrittenAndCounted`,
`NormalizationSubsystem_Normalize_ConcurrentRequests_ReturnIdenticalResults`

A one-megabyte text built from repeated units normalizes as the units do in a short text; huge single tokens give one
span per separator or are left as written and counted; many tasks normalizing the same texts get identical results.

#### Culture independence

**Tests**: `NormalizationSubsystem_Normalize_UnderForeignCultures_GivesIdenticalResults`

The golden and override rows are normalized under the Turkish, Azeri, Arabic, German, Thai and Persian cultures and the
results compared with the expected rows.

#### Specification consistency

**Tests**: `SpecConsistency_DecisionTable_EveryRuleOfIdeasExistsInTheCode`,
`SpecConsistency_DecisionTable_EveryRuleIdOfTheCodeIsARuleOfIdeas`,
`SpecConsistency_Ideas_EveryIdeaIdOfTheCodeAndTheCorpusIsAnIdeaOfIdeas`

The rule ids and idea ids found in `IDEAS.md`, in the decision-table sources and in the corpus are compared as sets.

#### Examples corpus

**Tests**: `NormalizationExamples_Normalize_EveryRow_SpeaksItsIdealExceptTheKnownDeviations`,
`NormalizationExamples_Report_EveryRow_IsWrittenOnlyWhenRequested`

Every example is normalized and compared with its ideal; the known deviations are asserted as an exact set; the match
rate is reported against the 97 percent target; the report file is written only when requested.

#### Word lists, verbalizers and clitics (verified at the units)

**Tests**: `NormalizationData_FromTables_NewAcronymRow_IsFoundWithNoCodeChange`,
`NormalizationData_FromTables_NewAbbreviationRow_IsFoundWithNoCodeChange`,
`NormalizationData_FromTables_NewUnitRow_IsFoundWithNoCodeChange`,
`NormalizationData_FromTables_NewCueWordRow_IsFoundWithNoCodeChange`,
`NormalizationData_Load_EmbeddedTables_LoadsCleanWithRowsInEveryList`,
`NormalizationData_FromTables_HeaderMismatch_FailsWithFileAndLine`, `NormalizationData_FromTables_DuplicateKey_Fails`,
`NormalizationData_FromTables_UnknownEnumValue_Fails`, `NormalizationData_FromTables_SpokenGrammarViolation_Fails`,
`NumberVerbalizer_Cardinal_EveryValueFrom0To9999_MatchesReference`,
`Verbalizers_Digits_ZeroRule_SpeaksOhOnlyForASingleInnerZero`,
`CliticClassifier_Mark_CliticToken_IsClassifiedFromContext`,
`CliticClassifier_Mark_SeveralOrNoClitics_AreMarkedInOrder`,
`NormalizationEngine_Normalize_Clitics_AreClassifiedOnlyWhenRequested`,
`NumericGroups_Normalize_CorpusRows_AreSpokenAsLabeled`,
`NumericGroups_Decide_DecimalBeforeCurrencyCode_SplitsTheMoneyWordsAroundTheName`

These behaviors belong to units and are proven in depth by their own tests (see *NormalizationData Verification*,
*Verbalizers Verification*, *SentenceBreakPolicy Verification* and *DecisionTable Verification*); the subsystem
requirements that name them link these tests as evidence at the point of use.
