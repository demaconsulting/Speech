## AnalysisSubsystem Design

![AnalysisSubsystem Structure](TextEnAnalysisSubsystemView.svg)

### Overview

The SpeechTextEn AnalysisSubsystem turns the text of one speech request into the language-neutral analysis the Speech
library carries to a synthesis backend: part-of-speech annotations on the words, normalization annotations that name how
abbreviations, symbols, apostrophes and initialisms are spoken (letter sequences are annotated as spell-out annotations
instead), host-supplied pronunciation overrides applied to individual words, and authoritative sentence boundaries
reconciled with that normalization, and the heteronym reading of the words that have one (chosen by the
HeteronymSubsystem's classifier where a model exists, or fixed by a host override). It contains the following units:

- **EnglishTextAnalyzer**: the public `ITextAnalyzer` implementation, together with the
  `EnglishTextAnalysis`, `AnalyzedToken` and `AnalyzedNormalization` result types of its detailed analysis
- **EnglishTextAnalyzerOptions**: the public options record, with the `TextEnAnnotationSelection` flags
  enumeration
- **TextEnAnnotations**: the public annotation kind constants and the typed part-of-speech, normalization,
  spell-out, pronunciation, replacement, reading and reading-confidence readers
- **PronunciationOverrides**: the public immutable dictionary of host-supplied pronunciation overrides, with
  its `PronunciationOverrideEntry` record, the `OverrideAction` and `PronunciationScheme` enumerations, the
  tab-separated loader and the token lookup, and the internal `OverrideSyntax` grammars
- **PartOfSpeechAdapter**: the internal seam that isolates the `DemaConsulting.PartOfSpeech` package
- **AnalysisDiagnostics**: the internal reporter of the counts-only events of a request
- **AnalysisExplanation**: the internal explanation of one analysis (the spans with their idea and rule, the readings
  with the evidence of each choice) and the collector that gathers it, which `EnglishTextAnalyzer.Explain` returns for
  `speech-cli analyze --explain`
The text normalization itself is not part of this subsystem: the analyzer calls the NormalizationSubsystem
(see *SpeechTextEn NormalizationSubsystem Design*), which is one-way, and the analyzer is what turns its
decisions into annotations and breaks. The same holds for overrides: this subsystem owns the dictionary and
finds which tokens it matches, hands the matches to the normalizer as token directives, and the normalizer
decides how they combine with the built-in rules. The heteronym classification is not part of this subsystem
either: the analyzer calls the HeteronymSubsystem (see *SpeechTextEn HeteronymSubsystem Design*), which is one-way,
and the analyzer is what turns its answer into annotations.

### Interfaces

The subsystem exposes `EnglishTextAnalyzer`, `EnglishTextAnalysis`, `AnalyzedToken`, `AnalyzedNormalization`,
`EnglishTextAnalyzerOptions`, `TextEnAnnotationSelection`, `TextEnAnnotations`, `PronunciationOverrides`,
`PronunciationOverrideEntry`, `OverrideAction` and `PronunciationScheme` as its public API; `PartOfSpeechAdapter`,
`AnalysisDiagnostics`, `OverrideSyntax`, `AnalysisExplanation` (with `SpanExplanation`, `ReadingExplanation`,
`ReadingOrigin` and `ExplanationCollector`) and `EnglishTextAnalyzer.Explain` are internal. The library grants
`InternalsVisibleTo` to `DemaConsulting.Speech.Cli` and `DemaConsulting.Speech.Cli.Tests` (besides its own tests and
trainer), so the command-line tool reaches the explain API without a widened public API; the public API of the
subsystem is unchanged. It consumes the Speech library's `ITextAnalyzer`,
`TextAnalysisResult`, `SegmentAnnotation`, `TextAnalysisConventions` and `ISpeechDiagnostics` (see *Speech
SynthesisSubsystem Design* and *Speech Diagnostics Design*), the NormalizationSubsystem's `TextNormalizer`,
`AlignedText` and public `NormalizationKind` and `CliticKind` enumerations (and its internal `TokenDirective` hand-over
values), the HeteronymSubsystem's public `ReadingInventory` and its internal `HeteronymContext`, `HeteronymClassifier`
and `HeteronymModelProvider` (for the reading id grammar, the reading override validation and the classification),
and, only inside `PartOfSpeechAdapter`, the tokenizer and tagger of `DemaConsulting.PartOfSpeech` (see
*PartOfSpeech Design*). The public classes live in the `DemaConsulting.Speech.Text.En.AnalysisSubsystem` namespace,
following the convention of the Speech library's subsystem namespaces.

### Design

`EnglishTextAnalyzer` is the composition point. Its constructors take the options (the parameterless
constructor uses the defaults, which select part of speech, normalization and readings) and snapshot what they need:
whether part-of-speech annotation is selected, whether normalization is selected, whether the reading family is
selected and, together with a cheap, non-loading check that a heteronym model source exists, whether it is effective,
the low-confidence threshold, the pronunciation
dictionary (kept only when it is non-empty; a non-empty dictionary without normalization is rejected with an
`ArgumentException`), an `AnalysisDiagnostics`
over the options' sink, the adapter (the process-wide shared adapter in production, a test-supplied one
through an internal constructor), the heteronym model provider (the shared embedded one in production, a
test-supplied one through an internal constructor) and, for tests only, an optional `TextNormalizer` (null means the
shared default, resolved on first normalization so constructing an analyzer loads no lexicon).

Analyzing a text is a fixed sequence (see *EnglishTextAnalyzer Design* for the algorithm):

1. Reject a null text and an already-canceled token before any work.
2. Neutralize placeholders: every `U+FFFC` becomes a space of the same length, so the tokenizer treats it
   as a separator and no offset moves.
3. Ask the adapter to split (and, when part of speech is selected or the reading family is effective, tag) the
   neutralized text. Splitting alone needs no
   tagger; the adapter obtains the shared tagger lazily, once, only when a sentence is actually tagged.
   Tagging runs on the raw tokens, never on normalized text.
4. When normalization is selected, flatten the sentences into one token-offset array. When a non-empty
   dictionary is configured, ask it to resolve the neutral text and the tokens into token directives
   (`PronunciationOverrides.Resolve`); then call the NormalizationSubsystem's `TextNormalizer` with the
   neutralized text, the directives and the date order. The date order is the one decision that depends on a culture:
   the day/month order of a numeric date whose two leading parts are both at most 12, taken from the culture in the
   options (fixed at construction) or, when there is none, from `CultureInfo.CurrentCulture` of the calling thread on
   each call. This needs no tagger and does not read the tags. Clitic roles are requested only for `AnalyzeDetailed`.
5. Build the annotations in one walk in text order: one `en.upos` per token that is not tagged `PUNCT` or
   `SYM` and has a letter or digit, immediately followed by the reading pair (`en.reading` and
   `en.reading-confidence`) of the token when it has a heteronym reading, and by the replacement annotations of the
   spans that start inside that token (`en.spell` for a spelled span, `en.norm` otherwise) and by the `en.pron`
   annotation of a pronunciation mark on that token, so at
   an equal start the part of speech comes first and a part of speech may overlap a reading, a replacement or a
   pronunciation. The reading of a token is decided just before its annotations are added, by a per-request reading
   pass: a token that a replacement or a pronunciation covers, or that carries an override other than a `Reading`
   override, gets none; a `Reading` override fixes the reading with confidence `1.000`; otherwise, when the family is
   effective and the whole token is an inventory form, the pass checks the cancellation token, obtains the classifier
   from the provider (once per request; the model is loaded at most once per process) and either assigns the single
   candidate of an unambiguous form or classifies the word in the context of its sentence. Build
   the sentence breaks (the first token of every sentence after the first), reconciled with the
   normalization's break edits when normalization is selected, all from the original text; only
   `AnalyzeDetailed` also materializes each token and each normalization.
6. Check the token one last time, report one counts-only event through `AnalysisDiagnostics` (and the heteronym
   event and, once per analyzer, the model warning when they apply), then return the result.

`Analyze` returns the language-neutral `TextAnalysisResult` through the shared core without creating any per-token
object or text copy; `AnalyzeDetailed` runs the same core and returns the same analysis with every token's text, tag,
confidence, known-word flag and clitic role, and every normalization with its source text, spoken text, kind and spelled
flag, which only the caller sees. The sentence breaks are always non-null so the Speech library treats the analyzer's
opinion as authoritative. Selecting `PartOfSpeech` or nothing leaves the tokenizer's breaks unchanged; selecting
`Normalization` reconciles them, and the part-of-speech selection never changes them. Overrides never change a break:
the reconciled breaks are identical with and without the dictionary, because the normalizer still makes the abbreviation
rules' break edits for an overridden word (see *Pronunciation Overrides* in the system design).

**Explanation.** `EnglishTextAnalyzer.Explain` is a separate path for diagnosis, never taken by a speech request. It
runs the same shared core as `Analyze` with one extra argument, an `ExplanationCollector`; `Analyze` and
`AnalyzeDetailed` pass none, so a speech request pays only for null-checked collector calls in the core (the call that
hands over the normalization result and the three calls of the reading pass, each skipped when the collector is null).
With a collector, the reading pass also records, for every heteronym word it decides, the reading and how it was
fixed (an override, a form with one candidate, or a classification, for which the classifier's own explanation of the
same decision is recorded: the runner-up, the margin and the terms that made it). `Build` then copies the normalization
spans, the sentence breaks and the readings into the immutable `AnalysisExplanation`. The public API of the subsystem
and every annotation and break an analysis returns are unchanged. See *AnalysisExplanation Design*.

**Unit collaboration.** `EnglishTextAnalyzerOptions` configures the analyzer (including the dictionary);
`TextEnAnnotations` supplies the kind strings the analyzer stamps on each annotation and the readers a backend
uses to read them back; `PronunciationOverrides` is the only unit that knows the dictionary and its matching
rules, and shares `OverrideSyntax` with the readers so that what the dictionary accepts and what a reader
accepts cannot drift apart (the reading id grammar of the HeteronymSubsystem is shared the same way);
`PartOfSpeechAdapter` is the only unit that names a PartOfSpeech type; `AnalysisDiagnostics` is the only
unit that talks to the diagnostics sink; the NormalizationSubsystem is the only code that decides how text
is spoken and how an override combines with the built-in rules; the HeteronymSubsystem is the only code that decides
which reading a word has. This separation lets another increment add behavior by adding units beside these, and lets
the tagging package be replaced by changing one unit.

**Concurrency.** Every unit is immutable after construction. The only shared mutable state is the adapter's
tagger field, created under a lock with a null check (not `Lazy<T>`, which would cache a failed creation
for the process lifetime; see *PartOfSpeechAdapter Design*), so concurrent first requests create it exactly
once, a failed attempt is retried by a later request, and tagging itself is documented by the package as
safe for concurrent use. The shared default normalizer and its two lexicons are immutable after a one-time,
thread-safe load (see *SpeechTextEn NormalizationSubsystem Design*), and so are the reading inventory and the
heteronym model provider (see *SpeechTextEn HeteronymSubsystem Design*); the only per-request reading state, the
`ReadingPass`, is a private nested object that lives on the caller's thread for one request and is never shared. The
one mutable field of an analyzer is the flag that makes the model warning once per analyzer, changed only with an
atomic exchange.

**Cancellation.** The analyzer, the adapter, the override lookup and the normalizer check the token before any
work, after the tagger is obtained, after each sentence is tagged, every 256 visited tokens
while the overrides are looked up
and while the text is normalized (a token consumed by a numeric expression still counts as visited), and while
the result is built; the analyzer also checks it before each heteronym candidate word is handled and one last time
before reporting. A canceled request therefore throws `OperationCanceledException` at the next check, never returns a
result and never reports diagnostics, wherever the cancellation arrives.

**Dependency boundary.** The adapter's constructor takes a tagger factory so tests can count tagger
creation without disturbing the process-wide tagger; the shared adapter's factory is the package's own
shared default tagger. In the same way an internal analyzer constructor takes the heteronym model provider, so tests
can supply a hand-built model and count its loads; the public constructors use the process-wide embedded provider.
