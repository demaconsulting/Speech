### TextNormalizer Verification

#### Verification Approach

`TextNormalizer` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/TextNormalizerTests.cs`. The unit and its collaborators
are internal and are reached through `InternalsVisibleTo`; no mock or fake of a collaborator is used, so every test runs
the real preparation, classification, decision table, reading builders and alignment builder over the embedded word
lists. The test helper `NormalizationHarness` (`Fakes/NormalizationHarness.cs`) feeds the normalizer exactly as the
analyzer does: it neutralizes tag placeholders, splits the text with the real tokenizer and flags the first token of
each sentence, so no tagger is involved. Tests that need an exact token layout (directives on a multi-piece token or in
a gap, malformed token lists) write the tokens by hand. A helper in the test class checks the structural alignment
contract on every span (ascending, disjoint, no white space, no semicolon, idea and rule recorded), and
`ApplySpokenForms` renders the spoken text. The cancellation test uses the observer seam of the constructor to cancel
at an exact piece. The unit is also exercised at subsystem level, where a deterministic generator of hostile text is
checked by an applier that is independent of the production alignment code, the real speech chunker is run over the
spans, directives are placed on every eligible word, and the golden rows are run under foreign cultures; and at analyzer
level for the culture that decides the day/month order.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files; the tests that change the current culture restore it, and the
  day/month order tests build their cultures from explicit short date patterns so that no globalization data is needed

#### Acceptance Criteria

- **Spans**: a numeric date is one span with its idea and rule and the spoken form of the supplied order; a span that
  starts a complete sentence or a heading is capitalized and one that is a fragment, a sign or keeps its case is not;
  several dates are read in one pass, each with its own rule; a full-width date is read and indexes the original
  characters; invisible characters become `Dropped` spans and a joiner between letters one space; hostile random text
  and the real chunker never see a span that breaks the contract or a chunk-unsafe span
- **No overlap**: the sentence of issue #128 yields disjoint spans, and a directive on a token of several pieces claims
  them all
- **Directives**: skip and reading leave the token as written, replace gives one override span, spell spells ASCII
  letters only, pronounce adds a mark and no span; a directive wins over the built-in reading, a defective one or one
  that names no piece is ignored and counted, indices out of order, duplicated, negative or out of range are rejected,
  and a directive anywhere never changes a sentence break
- **Counts**: a date valid in both orders is the only ambiguous one of a text, a number beyond the size limits is left
  as written and counted as a fallback, an empty text counts nothing
- **Date order**: the supplied order decides an ambiguous numeric date, the culture is reduced to an order by its
  short date pattern, and nothing else changes with the culture
- **Chunk safety**: a barrier character, a safe span and a speakable value are told apart exactly as the rule A5'
  states, and the real chunker never splits a span
- **Contract**: null and malformed arguments are rejected, an overflowing or outside token is rejected, an empty text
  gives nothing, cancellation is honored before and during the pass, results are identical when repeated and under
  concurrency, and clitics are classified only when asked

#### Test Scenarios

##### Numeric date and sentence capital

**Tests**: `NormalizationEngine_Normalize_NumericDate_IsSpokenWithItsIdeaAndRule`,
`NormalizationEngine_Normalize_SpanAtTheStartOfASentence_IsCapitalized`,
`NormalizationEngine_Normalize_StartOfText_IsCapitalizedOnlyInACompleteSentence`,
`NormalizationEngine_Normalize_SeveralDates_AreReadInOnePassWithTheirOwnRules`

`Due 07/12/2026.` gives one `DateTime` span at offset 4 of length 10 with idea `I-25` and rule `T-00.2`, spoken
`July twelfth twenty twenty six` month first and `the seventh of December twenty twenty six` day first. A date that
starts a sentence is capitalized and is not spelled. The theory capitalizes `25 people came.`, a `1.1 Scope` heading,
`Hwy. 101` and `4th.` after an opening quote, and leaves `25 people came` without a mark, `macOS` (`mac O S`) and
`@alice` (`at alice`) uncapitalized. A text of six dates records the rules `T-00.2`, `T-00.1`, `T-00.5`,
`T-00.3`, `T-00.3` and `T-00.2` in order and counts exactly one ambiguous reading, the one valid in both orders.

##### Alignment of spans

**Tests**: `NormalizationEngine_Normalize_FullWidthDigits_AreReadAtTheOffsetsOfTheOriginal`,
`NormalizationEngine_Normalize_InvisibleCharacters_BecomeDroppedAndSpaceSpans`,
`NormalizationSubsystem_AlignmentContract_RandomHostileText_SatisfiesAllInvariants`,
`NormalizationSubsystem_NumericSpans_RealChunker_KeepsEveryAnnotationInExactlyOneChunk`

A full-width `07/12/2026` after `Due ` is read as one span at offset 4 of length 10. A zero-width space between letters
is a `Dropped` span with rule `P-01`, a joiner a one-space `Symbol` span with rule `P-02`, and a byte-order mark before
a date, a zero-width space after it and a combining mark after a digit are `Dropped` spans in order around the date.
At subsystem level a deterministic generator over a hostile alphabet is normalized and every span is checked for the
alignment invariants, including the chunk-safety rule A5', by an applier independent of the production code; and the
real speech chunker is run over numeric constructs joined by clause punctuation, so every annotation stays in exactly
one chunk.

##### No overlap (issue #128)

**Tests**: `NormalizationEngine_Normalize_Issue128Sentence_DoesNotThrowAndKeepsSpansDisjoint`,
`NormalizationEngine_Normalize_DirectiveOnATokenOfSeveralPieces_ClaimsThemAll`

`The crack (~1400km), with ~10m of average slip. Due 07/12/2026.` once threw; it now gives exactly three disjoint spans,
`about fourteen hundred kilometers`, `about ten meters` and the date with idea `I-25` and rule `T-00.2`. A replace
directive on the token `(y)`, which is three pieces, gives `x why z` with one override applied and none ignored.

##### Directives

**Tests**: `NormalizationEngine_Normalize_SkipOrReadingDirective_EmitsNothingAndCountsApplied`,
`NormalizationEngine_Normalize_ReplaceDirective_EmitsOneOverrideSpan`,
`NormalizationEngine_Normalize_SpellDirective_SpellsAsciiLettersOnly`,
`NormalizationEngine_Normalize_PronounceDirective_AddsMarkWithoutSpan`,
`NormalizationEngine_Normalize_DirectiveOnAToken_BeatsTheBuiltInReading`,
`NormalizationEngine_Normalize_DirectiveThatNamesNoPiece_IsIgnoredAndCounted`,
`NormalizationEngine_Normalize_InvalidDirectiveIndices_ThrowArgumentException`,
`NormalizationSubsystem_Normalize_DirectiveAnywhere_NeverChangesSentenceBreaks`

A skip or reading directive on `US` leaves no span and counts one applied. A replace directive on `Nginx` is the single
span `engine ex`, kind `Override`, idea and rule `D-0`, not spelled. A spell directive on `gif` is `G I F`, spelled,
and one on `café` leaves the text and counts one ignored. A pronounce directive on `Polish` adds the mark
`ipa:abc` over the token and no span. A replace directive on a date token wins over the date reading and a replace
without a value is ignored and counted. A directive on a token inside white space or after the last piece is ignored
and counted. The index pairs (1, 0), (1, 1), (-1, 0), (0, 2) and (0, `int.MaxValue`) are rejected. At subsystem level a
directive on one word, and on every eligible word at once, gives exactly the breaks of the text without it, counts
each directive once and keeps the spans ascending and disjoint.

##### Counts

**Tests**: `NormalizationEngine_Normalize_NumberBeyondTheLimits_IsCountedAsAFallback`,
`NormalizationEngine_Normalize_EmptyTextAndTokens_ProducesNothing`,
`NormalizationSubsystem_Normalize_OneHugeNumericToken_IsLeftAsWrittenAndCounted`

`See 12345678901234567/1/2024 now` has no span and a fallback count of one. An empty text with no tokens gives no span,
no clitic and no ambiguous reading. At subsystem level one token of a million characters (digits, digits with
separators, a currency sign and digits, a digit and letters) is rejected by the length cap, left as written and counted
as exactly one fallback.

##### Date order and culture

**Tests**: `NormalizationEngine_Normalize_NumericDate_IsSpokenWithItsIdeaAndRule`,
`DateFieldOrders_Of_ShortDatePattern_IsDayFirstOnlyWhenTheDayComesBeforeTheMonth`,
`DateFieldOrders_Of_NullCulture_ThrowsArgumentNullException`,
`NormalizationSubsystem_Normalize_UnderForeignCultures_GivesIdenticalResults`,
`EnglishTextAnalyzer_AnalyzeDetailed_Culture_DecidesAmbiguousNumericDateOrder`,
`EnglishTextAnalyzer_AnalyzeDetailed_NullCulture_FollowsCurrentCultureOnEachCall`

The same `07/12/2026` is month first and day first by the supplied order only. `DateFieldOrders.Of` reads the order of a
culture built with `NormalizationHarness.CultureWithShortDatePattern`: `dd/MM/yyyy`, `d.M.yyyy`, `yyyy-dd-MM` and
`'M' dd/MM/yyyy` (a quoted literal is skipped) are day first, and `M/d/yyyy`, `yyyy/MM/dd`, `MM/yyyy` (no day) and
`dd.yyyy` (no month) are month first; a null culture is an `ArgumentNullException`. Every golden row passes unchanged
under Turkish, Azeri, Arabic, German, Thai and Persian cultures, because the normalizer never reads the culture. Through
the analyzer, short date patterns `M/d/yyyy`, `dd/MM/yyyy`, `yyyy-MM-dd` and `yyyy-dd-MM` and the invariant culture give
the order of their day and month, the ambiguity count is unchanged, a null culture follows the current culture on each
call, and an explicit culture is a snapshot taken at construction.

##### Chunk safety

**Tests**: `ChunkSafety_IsBarrier_Character_IsABarrierUnlessALetterOrAMarkBetweenDigits`,
`ChunkSafety_IsSafe_Span_IsSafeOnlyWithoutABarrierInsideIt`,
`ChunkSafety_IsSpeakable_SpokenValue_IsSpeakableOnlyWithWordCharacters`,
`NormalizationSubsystem_NumericSpans_RealChunker_KeepsEveryAnnotationInExactlyOneChunk`

White space, a semicolon, a comma not between digits (`a,b`, `1,` and `,1`) and the colon of `https://x` are barriers;
the comma of `1,234`, the colon of `5:30` and a letter are not. A span is safe when it holds no barrier: `1,234.50`
is safe and `1,` (the digit after the comma is outside the span) is not, `https://example.com` is not and
`//example.com` is. A spoken value of letters, spaces, apostrophes (also the typographic one), commas and hyphens is
speakable, and one with a digit (`5 percent`) or a symbol (`A & B`) is not. The real chunker run of the alignment
scenario proves the rule end to end.

##### Argument validation, cancellation and concurrency

**Tests**: `NormalizationEngine_NormalizeAndConstructor_InvalidArguments_Throw`,
`NormalizationEngine_Normalize_TokenRangeOverflowingOrOutsideText_ThrowsArgumentException`,
`NormalizationEngine_Normalize_PreCanceledToken_ThrowsOperationCanceledException`,
`NormalizationEngine_Normalize_CanceledMidPass_ThrowsOperationCanceledException`,
`NormalizationEngine_Normalize_RepeatedAndConcurrent_IsDeterministic`,
`NormalizationEngine_Normalize_Clitics_AreClassifiedOnlyWhenRequested`,
`NormalizationSubsystem_Normalize_ConcurrentRequests_ReturnIdenticalResults`

A null text and a null word list throw `ArgumentNullException`; an empty token, overlapping tokens and a token beyond
the text throw `ArgumentException`, as do tokens that start at `int.MaxValue`, start past the text or before zero. A
pre-canceled token throws before any work, and cancellation requested while a thousand-token text is normalized ends
with `OperationCanceledException`. Sixty-four parallel runs of one text equal the first run, and repeated and concurrent
requests through the shared default engine give identical results. `It's cold and I don't mind` has the clitic roles
`Is` and `Not` only when classification is requested.
