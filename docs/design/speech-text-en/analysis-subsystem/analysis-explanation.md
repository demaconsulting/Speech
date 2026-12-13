### AnalysisExplanation

**Purpose**: Explain one analysis for diagnosis (`speech-cli analyze --explain`): the text as it is spoken, the
sentences, every normalization span with the idea and the rule that produced it, and, for every heteronym word the
analyzer decided, the reading with the evidence of the choice. It is a copy of what the analyzer decided, not a second
analysis, so the explanation and the annotations of the same text can never disagree. The unit is internal; the public
API of the library is unchanged, and the command-line tool reaches it through `InternalsVisibleTo`.

**Data Model**: All the result types are immutable and internal, declared in `AnalysisExplanation.cs`.

- `SpanExplanation` is a sealed record of `Start`, `Length`, `Source` (the covered characters as written), `Spoken`
  (empty for a dropped span), `Kind` (a `NormalizationKind`), `Spelled`, `IdeaId` (the idea of
  `data/normalization-examples/IDEAS.md`, empty when none was recorded) and `RuleId` (a decision-table rule such as
  `T-08.7`, a prepare-stage rule such as `P-01`, or a directive `D-0`, empty when none was recorded)
- `ReadingOrigin` is an enumeration of how a reading was fixed: `Classified` (the model chose among several candidates),
  `SingleCandidate` (the form has one reading) and `Override` (a host `Reading` override)
- `ReadingExplanation` is a sealed record of `Start`, `Length`, `Token`, `ReadingId` (the value of the `en.reading`
  annotation), `Confidence` (the value of `en.reading.confidence`), `Origin`, `RunnerUpId` (null when there was no
  choice), `Margin` (the winner's integer score minus the runner-up's), `ScoreScale` (the integer score that is one
  unit of log-odds) and `Terms` (the `MarginTerm` values that made the margin, largest first: at most five named ones
  and a combined remainder; empty without a runner-up). A fixed reading has confidence 1, no runner-up, margin 0
- `AnalysisExplanation` is a sealed record of `Text`, `SpokenText` (the text with every span replaced by its spoken
  form), `Sentences` (trimmed, non-empty, in order), `Spans` and `Readings`, each in text order
- `ExplanationCollector` is an internal sealed class that gathers one analysis on one thread (it is not thread-safe):
  a list of readings, the normalization result (`AlignedText`, or none when normalization was not selected) and the
  analysis text with its placeholders neutralized, which the token offsets index

**Key Methods**:

- **Begin(analysisText, aligned)**: records the neutralized analysis text and the normalization result once the
  analyzer has them
- **AddFixed(token, readingId, origin)**: records a reading that needed no model decision (an override or a form with
  one candidate) with confidence 1, no runner-up and no terms
- **AddClassified(token, explanation)**: records a reading the classifier decided, from the classifier's
  `HeteronymExplanation` of the same decision: the reading, the confidence, the runner-up, the margin, the score scale
  and the top margin terms
- **Build(text, sentenceBreaks)**: builds the immutable `AnalysisExplanation`. The spans are copied from the aligned
  result in order with their source slices of the original text, the spoken text is the original text with every span
  replaced by its spoken form (a pronunciation override is not a span and is not applied), and the sentences are the
  text cut at the analyzer's reconciled sentence breaks, trimmed, empty pieces omitted

**Error Handling**: The unit throws nothing of its own for any text: `Build` indexes only offsets the analyzer produced,
and a missing normalization result gives no spans and the text as written as the spoken text. A canceled request never
reaches `Build`, because the analyzer throws first (see *EnglishTextAnalyzer Design*); a null text is rejected by
`EnglishTextAnalyzer.Explain` before a collector exists.

**Dependencies**: The NormalizationSubsystem's `AlignedText`, `NormalizedSpan` and `NormalizationKind`, the
HeteronymSubsystem's `HeteronymExplanation` and `MarginTerm`, and the analysis subsystem's `AdaptedToken`.

**Callers**: `EnglishTextAnalyzer` (`Explain` creates a collector, the shared core feeds it and `Build` returns the
result), and, through `EnglishTextAnalyzer.Explain`, the command-line tool's `AnalyzeCommand`. The shared core and the
reading pass hold the collector as a nullable reference, so a speech request, which passes none, makes only
null-checked calls.
