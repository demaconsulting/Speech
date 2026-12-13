### AnalyzeCommand Verification

#### Verification Approach

The command is verified with in-process unit tests that run the real English text analyzer and capture the output of a
`Context`; the standard input and the analyzer factory are the optional parameters of the full `Run` overload, so the
stdin and culture paths run deterministically on any host. Flag parsing is verified directly on `ParseArguments`. The
analyzer is not faked, because the command is a thin presentation over the Text.En explanation and the value of the
test is that the printed text and sections are the real ones; the explanation itself is verified in
*AnalysisExplanation Verification*. One out-of-process test of the built tool is in `IntegrationTests.cs` (outside this
unit's review set) and is described in *SpeechCli AnalysisCommandSubsystem Verification*.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Isolation**: Every test builds its own context; the file-source test uses a uniquely named temporary file that is
  deleted afterward; the culture-order test skips itself when the runtime's globalization data lacks the en-GB and en-US
  date patterns

#### Acceptance Criteria

The command is verified when each text source prints the spoken text of the same sentence, each usage mistake
(conflicting, missing or empty text, an unreadable file, an unsupported flag, a flag without its value, an unknown
culture) is an exception with a clear message, `--explain` adds exactly the two sections in order and prints `(none)`
under an empty one, a culture decides the date order, and a canceled token stops the command.

#### Test Scenarios

##### Parsing

**Tests**: `AnalyzeCommand_ParseArguments_TextFlag_ParsesText`,
`AnalyzeCommand_ParseArguments_FileExplainAndCulture_ParsesEach`

**Scenario/Expected**: `--text` parses to the text; `--file`, `--explain` and `--culture` parse to the path, the
switch and the culture name.

##### Text sources

**Tests**: `AnalyzeCommand_Run_TextSource_PrintsSpokenText`, `AnalyzeCommand_Run_PublicOverload_PrintsSpokenText`,
`AnalyzeCommand_Run_FileSource_PrintsSpokenText`, `AnalyzeCommand_Run_PipedStdin_PrintsSpokenText`

**Scenario/Expected**: `Dr. Smith lives here.` is given by `--text`, by a file, and as redirected stdin, and through the
public entry point that wires `Ctrl+C` itself. Each prints `Doctor Smith lives here.`.

##### Text source errors

**Tests**: `AnalyzeCommand_Run_TextAndFile_ThrowsArgumentException`,
`AnalyzeCommand_Run_NoTextSourceAndNoPipedInput_ThrowsArgumentException`,
`AnalyzeCommand_Run_EmptyPipedInput_ThrowsArgumentException`,
`AnalyzeCommand_Run_MissingFile_ThrowsInvalidOperationException`

**Scenario/Expected**: Both `--text` and `--file`, no source with a console that is not redirected (the message names
the accepted sources), empty piped input, and a missing file. The first three are an `ArgumentException`, the last an
`InvalidOperationException`.

##### Flag errors

**Tests**: `AnalyzeCommand_ParseArguments_UnsupportedArgument_ThrowsArgumentException`,
`AnalyzeCommand_ParseArguments_ValueFlagAtEndOfArgs_ThrowsArgumentException`,
`AnalyzeCommand_ParseArguments_ValueFlagFollowedByRecognizedOption_ThrowsArgumentException`,
`AnalyzeCommand_Run_UnknownOption_ThrowsArgumentException`, `AnalyzeCommand_Run_UnknownCulture_ThrowsArgumentException`

**Scenario/Expected**: An unsupported argument names it and the command; `--text`, `--file` and `--culture` at the end
of the arguments, or followed by another option, report a missing value; an unknown option through `Run` and a culture
name that is not a culture (`not a culture!`) are an `ArgumentException` that names the culture.

##### Explanation output

**Tests**: `AnalyzeCommand_Run_WithoutExplain_PrintsNoSections`,
`AnalyzeCommand_Run_Explain_PrintsSpokenTextNormalizationsAndReadings`,
`AnalyzeCommand_Run_ExplainWithoutSpansOrHeteronyms_PrintsNoneUnderBothSections`

**Scenario/Expected**: Without `--explain` neither heading is printed. With it, `Dr. Smith lives here. I want to
record a record.` prints the spoken text first, then `Normalizations` before `Readings`, the span line
`Dr. -> Doctor` with its idea, rule and kind, and for each of the two `record` words a reading line with its
confidence and a runner-up line with the margin and score scale. `The cat sat on the mat.` has nothing to normalize and
no heteronym, so each section prints `(none)`.

##### Culture

**Tests**: `AnalyzeCommand_Run_CultureFlag_PassesTheCultureToTheAnalyzer`,
`AnalyzeCommand_Run_CultureFlag_DecidesTheDateOrder`

**Scenario/Expected**: Through the analyzer factory, `--culture` with the invariant culture arrives as an explicit
culture and its absence leaves the culture unset. For `Pay by 07/12/2026.`, `en-GB` speaks the seventh of December and
`en-US` July twelfth.

##### Cancellation

**Tests**: `AnalyzeCommand_Run_CanceledToken_ThrowsOperationCanceledException`

**Scenario/Expected**: A token that is already canceled stops the command with an `OperationCanceledException`.

##### Null context

**Tests**: `AnalyzeCommand_Run_NullContext_ThrowsArgumentNullException`

**Scenario/Expected**: A `null` context is an `ArgumentNullException`. This is a null guard and carries no requirement.
