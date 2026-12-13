### AnalysisExplanation Verification

#### Verification Approach

`AnalysisExplanation` and the `EnglishTextAnalyzer.Explain` path that feeds it are verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/AnalysisSubsystem/EnglishTextAnalyzerExplainTests.cs`. The unit and its
collaborators are internal and are reached through `InternalsVisibleTo`; no mock or fake is used, so every test runs the
real tokenizer, tagger, normalizer and heteronym classifier over the embedded word lists and the embedded model, and the
explanation is compared with what the same analyzer returns for the same text from `AnalyzeDetailed` and `Analyze` (the
detailed normalizations and the `en.reading` and `en.reading.confidence` annotations). That the speech path is
unchanged is verified by the existing `EnglishTextAnalyzer` tests, which exercise `Analyze` and `AnalyzeDetailed` with
no collector.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: every test builds its own analyzer; no test needs network access or files

#### Acceptance Criteria

- **Spans**: every span of a sentence with an abbreviation, a currency amount and a date carries an idea and a rule of
  the documented forms, equals the detailed normalization of the same text, and applying exactly the spans to the text
  gives the spoken text; a sentence that once failed (issue #128) is explained without error
- **Sentences**: an abbreviation period does not end a sentence, and the sentences are the analyzer's reconciled ones
- **Readings**: the readings of a heteronym sentence are the readings and confidences the analyzer annotates, each
  classified with a runner-up and margin terms that add up to the margin; a reading override is a fixed reading with
  confidence 1, no runner-up, and is not a normalization span; a text without a heteronym word has no readings
- **Selection and contract**: without the normalization family the spoken text is the text as written and no span is
  listed; an empty text gives an empty explanation; a null text and a canceled token are rejected with the documented
  exceptions

#### Test Scenarios

##### Spans, spoken text and sentences

**Tests**: `EnglishTextAnalyzer_Explain_AbbreviationCurrencyAndDate_SpansCarryIdeaAndRule`,
`EnglishTextAnalyzer_Explain_Issue128Sentence_ExplainsWithoutError`,
`EnglishTextAnalyzer_Explain_AbbreviationThenTwoSentences_SplitsAtTheReconciledBreak`,
`EnglishTextAnalyzer_Explain_WithoutNormalization_ListsNoSpans`

A sentence with an abbreviation, a currency amount and a date (`Dr. Smith paid $5 on 12/25/2024.`) gives at least three
spans whose idea starts with `I-` and whose rule is a decision-table, prepare-stage or directive rule, whose positions
and spoken forms equal the detailed normalizations, and whose application to the text gives the spoken text, which holds
`Doctor Smith` and `December twenty fifth twenty twenty four` and no dollar sign. The sentence of issue #128
(approximation signs before measurements) is explained as one sentence with every span naming its idea and rule and no
`~` left. `Dr. Smith lives here. He sleeps.` is split into two sentences, not at the abbreviation period. With only the
reading family selected the spoken text is the text and there are no spans.

##### Readings

**Tests**: `EnglishTextAnalyzer_Explain_HeteronymSentence_ReadingsMatchTheAnnotations`,
`EnglishTextAnalyzer_Explain_ReadingOverride_ReportsOverrideOrigin`,
`EnglishTextAnalyzer_Explain_TextWithoutHeteronym_HasNoReadings`

The readings of `I want to record a record.` are the readings the analyzer annotates, with the same confidence; each
is a
classified decision with a runner-up and margin terms (the named ones and the remainder) whose scores add up to the
margin. A reading override on `record` gives the fixed reading with confidence 1, the `Override` origin and no
runner-up, and is not listed among the spans. A sentence of ordinary words has no readings.

##### Contract

**Tests**: `EnglishTextAnalyzer_Explain_EmptyText_ReturnsEmptyExplanation`,
`EnglishTextAnalyzer_Explain_CanceledToken_ThrowsOperationCanceledException`,
`EnglishTextAnalyzer_Explain_NullText_ThrowsArgumentNullException`

An empty text gives an explanation with no spans, no sentences and no readings and the empty spoken text. A canceled
token
throws `OperationCanceledException` and a null text `ArgumentNullException`.
