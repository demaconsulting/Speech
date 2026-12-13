## SpeechCli AnalysisCommandSubsystem Verification

### Verification Approach

The AnalysisCommandSubsystem is verified through deterministic in-process unit tests of its one unit, plus one
out-of-process integration test that runs the built tool. The unit tests run the **real** English text analyzer (the
command has no seam to fake: it needs no model, no network and no audio device), so the printed spoken text and the
explanation are the ones the Text.En library produces. The unit has its own verification document (see *AnalyzeCommand
Verification*); this document covers the behavior seen across the command and the tool.

The cross-unit flow, from the command line to the printed explanation, is verified by running the built tool as a child
process with `analyze --text "Dr. Smith lives here." --explain`, which exercises the dispatch table, the argument
parsing, the Text.En explain path and the output through the real entry point, against an environment with no models
installed.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Isolation**: Every unit test builds its own context and captures its own output; the file-source test uses a
  uniquely named temporary file that is deleted afterward
- **Test doubles**: None for the analyzer; the standard input and the analyzer factory are optional parameters of the
  command that the tests substitute

### Test Scenarios

#### Explain Against the Built Tool

**Tests**: `SpeechCli_AnalyzeCommand_ExplainWithText_PrintsSpokenTextAndNormalizations`,
`SpeechCli_HelpFlag_Provided_ListsAllSubcommands`

**Scenario/Expected**: The built tool is run with `analyze --text "Dr. Smith lives here." --explain`. It exits with `0`,
prints `Doctor Smith lives here.`, the `Normalizations` heading and the line `Dr. -> Doctor` with its idea and rule.
The help text lists `analyze` among the commands.

#### Dispatch of the Command

**Tests**: `CommandDispatch_Find_AnalyzeCommand_IsRegisteredWithUsageSummary`

**Scenario/Expected**: `analyze` resolves through the dispatch table as its last entry, with a usage summary that names
its flags (see *CommandDispatch Verification*).

### Acceptance Criteria

An AnalysisCommandSubsystem test run passes when the built tool prints the spoken text and the normalizations without
any model, `analyze` is registered and listed in the help text, and every acceptance criterion of *AnalyzeCommand
Verification* is met.
