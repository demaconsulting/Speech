### CueContext Verification

#### Verification Approach

`CueContext` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/CueContextTests.cs`. The unit is internal and reached
through `InternalsVisibleTo`. The tests build a context over the pieces of the real `SpanClassifier` for a short
text, with the embedded word lists (`NormalizationData.Default`) and only the first piece flagged as sentence start, so
the cue lists are the real ones and no mock or fake exists. The texts are chosen so that each expectation is a fact of a
list row (`in` is a year cue, `people` a counted noun, `Flight`, `Hwy` identifier cues, `Of` a connective, `Jr` a name
suffix).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files

#### Acceptance Criteria

- **Window**: the neighbor before or after a piece is found within three pieces, brackets and quotes are looked through,
  a comma or period ends the window, a cue behind more brackets than the window is not found, the end of the text has no
  neighbor, and adjacency without white space is reported
- **Caching**: the string of a piece is created once and shared, and the characters are available without a copy
- **Cue lists**: a listed word is a cue at its position, in any case, an abbreviation with its period is one cue word,
  an unlisted word, a punctuation piece and a negative index are never cues, and the exact-case test counts the case
- **Supplied facts**: the sentence-start flags and the date order are those given to the constructor
- **Contract**: null arguments and a flag list of the wrong length are rejected

#### Test Scenarios

##### Cue words from the lists

**Tests**: `CueContext_PreviousIsAndNextIs_ListedWords_AreCues`,
`CueContext_PreviousIs_IdentifierCueInAnyCase_IsACue`, `CueContext_PreviousIs_AbbreviationAndPeriod_IsOneCueWord`,
`CueContext_IsCue_NoNeighborPunctuationOrUnlistedWord_IsNotACue`,
`CueContext_IsAndIsExact_ListedWord_CaseCountsOnlyForExact`

`in` before `1999` is a year cue (and not after it), `AD` after `1066` is a year cue, `people` after `1500` is a counted
noun and not a cue before it. `Flight 1234`, `FLIGHT 1234` and `# 1234` have an identifier cue before the number and
`Eat 1234` has none. `Hwy. 101` and `see Vol. 3` have the abbreviation and its period as one identifier cue, `Eat. 101`
does not. In `in , in` a negative neighbor and the comma are never cues, the first `in` is a year cue only before
a piece, and the second `in` is no counted noun. `Of` and `of` are both connectives in every case, an index outside the
text is no cue, and `Jr` is an exact name suffix while `jr` and `ph.d` are not and `Ph.D` is.

##### Bounded window

**Tests**: `CueContext_Previous_BracketsAreSkippedButOtherPunctuationEndsTheWindow`,
`CueContext_Previous_MoreSkippedPiecesThanTheWindow_FindsNothing`,
`CueContext_Next_FindsTheFollowingWordAndNothingAtTheEnd`, `CueContext_TouchesNext_ReportsAdjacencyWithoutWhitespace`,
`CueContext_Word_IsCachedPerPiece`

In `Flight (1234` the word before the number is `Flight` through the bracket, and in `Flight, 1234` the comma ends the
window. In `Flight ( ( ( 5` three brackets exhaust the window of three, so neither neighbor of the number is found. In
`5 kg` the neighbor after the number is the unit, the unit has none after it and the number has none before. In
`Dr. Smith` the word touches its period and the period does not touch the next word. `Word` returns the same string
instance twice, and the span, the count and the shape of a piece are those of the classifier.

##### Supplied facts and contract

**Tests**: `CueContext_StartsSentenceAndDateOrder_AreTheOnesSupplied`, `CueContext_Constructor_InvalidArguments_Throw`

A context over `One two. Three` with the flags true, false, false, true reports them, `DayFirst` and the same
word-list instance. A null word list, text, piece list or flag list throws `ArgumentNullException`, and one flag for two
pieces throws `ArgumentException`.
