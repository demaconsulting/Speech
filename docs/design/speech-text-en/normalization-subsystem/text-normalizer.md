### TextNormalizer

**Purpose**: Decide which spans of an English text are spoken differently from how they are written and record the
decisions as an `AlignedText`. The unit is the orchestrator of the normalizer: it runs the pipeline (prepare, classify,
decide, emit) in one left-to-right pass, applies the user directives, turns the readings of the decision table into
spans that satisfy the alignment contract, and counts what the diagnostics report. It never rewrites the text, never
consults the tagger and never reads the culture. The decisions themselves are the business of the other units: the shape
of a piece (*SpanClassifier Design*), the cues around it (*CueContext Design*), the rule that picks the reading
(*DecisionTable Design*) and the spoken words (*NumericReadings Design* and the other reading builders).

**Data Model**: `TextNormalizer` is internal and sealed. It holds the word lists (`NormalizationData`) and an optional
token-visited observer, a test seam that production leaves null; it keeps no per-request state, so one instance serves
every thread. `Default` is created once under `Lazy<T>` with `ExecutionAndPublication` over the embedded word lists.
`CancellationCheckInterval` is 256 pieces and `MaxNumericPieceLength` is 256 characters. One pass runs in a private `ref
struct` named `Pass` on the caller's stack; it holds the text, the tokens, the directives with a cursor, the builder
(`AlignedTextBuilder`), the pieces, the cue context, the invisible runs and the visited counter.

The unit also owns the types through which the readings reach the pass (`Reading.cs`):

- `ReadSpan(Start, Length, Spoken, Kind)`: one replacement a reading asks for, before the pass adds the separating
  space and the sentence capital. It covers one whitespace-free piece or half piece
- `Reading(IdeaId, RuleId, Pieces, Spans, Role, PeriodEnd, ContinuesName, Ambiguous, Fallback)`: what the decision table
  decided from one piece on. `Pieces` is how many consecutive pieces the reading consumes (at least 1); `Spans` is
  null or empty for text left as written (idea `I-08`); `Role` and `PeriodEnd` describe an abbreviation and the offset
  after its period (-1 for none); `ContinuesName` makes a name suffix behave like a prefix; `Ambiguous` and `Fallback`
  are the two counting flags. `Reading.Leave`, `Say`, `Spoken`, `Timed` and `Default` are the factories
- `ChunkSafety` (the chunk-safety rule A5' of the alignment contract): `IsBarrier(text, index)` is true for white space,
  a semicolon, and a comma or colon that is not directly between two ASCII digits and not the colon of a web address
  scheme or a drive (`IsAddressColon`); `IsSafe(text, start, length)` is the
  same test over a span, where both digits must lie inside the span too; `IsSpeakable(spoken)` is true for a value
  of letters, spaces, apostrophes, commas and hyphens only
- `DateFieldOrder` (`MonthFirst` is the default, `DayFirst`) and `DateFieldOrders.Of(culture)`, which reads the order
  from the culture's short date pattern: `DayFirst` when the first `d` comes before the first `M`, skipping quoted
  literals and backslash escapes and matching case-sensitively; anything else, also a pattern without `d` or `M`, is
  `MonthFirst`. The position of the year does not matter

**Key Methods**:

- **Normalize(text, tokens, classifyClitics, cancellationToken, directives, dateOrder)**: the whole pass; the offsets
  of the result index `text`, which has every tag placeholder replaced by a space already. The steps are:
  - *Validate* before any work: a null text, a token that is empty, out of order or outside the text (checked without
    adding start and length, so a hostile token cannot overflow), and directives that are not strictly ascending or
    name a token that does not exist are rejected; a canceled token throws at once
  - *Prepare and classify*: `TextPreparer.Prepare` folds look-alikes (idea `I-01`), `SpanClassifier.Classify` cuts the
    folded view into pieces, and a `CueContext` is built over them with the sentence-start flags (the first piece and
    each piece where a token that starts a tokenizer sentence begins) and the supplied `dateOrder`
  - *Decide*: for each piece in turn, a directive that names the piece's token wins (rule `D-0`); a piece that starts
    with a digit and is longer than 256 characters, holds more than 64 digits in a row or more than 32 digits after a
    decimal point is left as written (idea `I-43`, rule `T-15.default`) and counted as a fallback; every other piece is
    decided by `DecisionTable.Decide`. The next piece decided is the one after the pieces the reading consumed
  - *Emit* the spans of the reading through the builder, and finally the invisible runs and the clitic marks
  - *Count*: `Ambiguous` and `Fallback` of a reading are counted once per reading even when it leaves the text as
    written (definitions in the class remarks: ambiguous is a default taken while another reading was possible, fallback
    is a numeric shape left as written or read digit by digit for its size); a reading with a span of kind number,
    currency, date or unit whose spoken value is longer than 1,024 characters is left as written and counted as a
    fallback
- **Directives (rule 0)**: *Skip* and *Reading* emit nothing, so the token is spoken as written, and count as applied;
  *Replace* with a non-empty value is one `Override` span, *Spell* of a token of ASCII letters only is one spelled
  `Override` span, *Pronounce* with a value adds a `PronunciationMark` and no span; anything else (no value, or a
  spell-out of a token that is not ASCII letters) is defective, leaves the token as written and counts as ignored.
  Every directive claims its token, so the pieces of a multi-piece token (`(y)`) are all skipped and no later
  span can overlap it. A directive whose token starts before a piece that is decided (it was consumed by an earlier
  multi-piece reading) or that no piece starts in (white space, past the last piece) is ignored and counted. A directive
  never changes where a sentence ends: the break edits of the reading the token would have had are still made
- **Abbreviation periods and breaks**: when a reading has a `Role` and a period, `SentenceBreakPolicy.Apply` makes the
  break edits and tells whether the period ends the sentence; then the last span gives up its final character, which
  stays as written, so a sentence terminator is never absorbed (see *SentenceBreakPolicy Design*)
- **Chunk safety (A5')**: the speech chunker cuts at white space and unconditionally at `,` `;` `:`, so a span must hold
  none of them (a comma or colon only between two digits, or the colon of a scheme or a drive). A reading whose span
  would cover one is cut at the barriers when its words are those of a code-like token
  (`DialectReadings.SplitAtBarriers`: `a:b/c` is the words before the colon, the colon as written, then the rest) and
  the part that is safe is kept; otherwise the span is left out. A span spoken as nothing that is not a `Dropped` span,
  and a non-override span whose words are not speakable, are left out as well
- **Emission of a span**: invisible runs that end before it are emitted first (a `Dropped` span, or a one-space
  `Symbol` span for a joiner between letters, ideas `I-01`, rules `P-01` and `P-02`). A spoken value that is not
  spelled is split into spelled letter runs and words (`Verbalizers.SplitLetterRuns`); the first letter is capitalized
  when the span starts a sentence (`I-67`): the sentence is complete (the text ends with a sentence mark that is not
  the period of a unit, month or weekday abbreviation, another sentence follows, or a capitalized word follows as in a
  heading), the written text is no sign (`+5`, `@bob`) and does not keep the case of its first letter (`macOS`), and no
  break is suppressed there. A letter-initial value gets a separating space where a letter or digit touches it or the
  previous value ends with a letter and touches it, and a letter-final value gets one where a letter or digit follows,
  unless the next span touches it and supplies the space itself (A6); neighbors are read as whole Unicode scalars and a
  `Dropped` span is never padded. The span records the idea and the rule of its reading (`I-01` and `P-01` or `P-02` for
  invisible runs, `D-0` for a directive)
- **Clitics**: only when `classifyClitics` is true the pass calls `CliticClassifier.Mark` after the spans
- **DateFieldOrders.Of(culture)**: the day/month order of the culture, resolved by the caller (the analyzer reduces an
  explicit culture once at construction and reads the current culture on each call otherwise) so that the normalizer
  itself never reads the ambient culture. A null culture throws `ArgumentNullException`

**Error Handling**: invalid arguments throw `ArgumentNullException` (null text, null word lists) or `ArgumentException`
(malformed tokens or directives) before any work, and cancellation throws `OperationCanceledException`, checked first
and at every 256th visited piece (the pieces a multi-piece reading consumes count as visited). A text that no rule
understands is not an error: its pieces are left as written. A defective directive, an oversized number or a span that
cannot be made chunk-safe degrades to text left as written and is counted. The builder rejects any span that breaks the
alignment contract, so a defective rule fails loudly instead of producing annotations a backend would misapply.

**Dependencies**: `SpanClassifier` (preparation and pieces), `CueContext`, `DecisionTable` (the reading of each piece),
`SentenceBreakPolicy` (break edits and clitic roles), `NormalizationAlignment` (builder, tokens, directives, kinds,
spelled grammar), `NormalizationData` (word lists), `Verbalizers` (letter spelling, letter-run splitting, the capital,
the size limits) and `DialectReadings` (`SplitAtBarriers`). The decision table and the reading builders in turn use the
`Reading` and `ReadSpan` types and `ChunkSafety` of this unit, and `CueContext` takes the `DateFieldOrder` of this unit;
the dominant direction of dependency is the one listed here.

**Callers**: `EnglishTextAnalyzer` (`Normalize` for every analysis, with the directives resolved from the pronunciation
dictionary, and `DateFieldOrders.Of` for the culture), the decision table and the reading builders (the `Reading` and
`ReadSpan` types), `DialectReadings` (`ChunkSafety`) and the tests.
