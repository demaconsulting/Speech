## SpeechCli AnalysisCommandSubsystem Design

![AnalysisCommandSubsystem Structure](AnalysisCommandSubsystemView.svg)

### Overview

The AnalysisCommandSubsystem implements the one text-analysis subcommand dispatched to by `CommandDispatch`:
`analyze`. It contains one unit, documented in its own file:

- **AnalyzeCommand**: implements `analyze [--text <string> | --file <path>] [--explain] [--culture <name>]`, with
  the text taken from piped standard input when neither source is given - see *AnalyzeCommand*

Unlike the other command subsystems, it needs no model, no network and no audio device, so it has no `ICliModelCatalog`
member and no device-source seam of its own.

### Interfaces

**Exposed**: `AnalyzeCommand.Run(Context)` (the `CommandDispatch` entry point). Operator mistakes are reported as
`ArgumentException` or `InvalidOperationException`, which `Program` renders as a clean, non-zero-exit-code error.

**Consumed**: the Text.En library's `EnglishTextAnalyzer` and `EnglishTextAnalyzerOptions` (public) and its internal
`Explain` method and explanation types (`AnalysisExplanation`, `SpanExplanation`, `ReadingExplanation`, `MarginTerm`),
which the tool reaches through the `InternalsVisibleTo` grant of the library to `DemaConsulting.Speech.Cli`. The tool
therefore has a project reference to `DemaConsulting.Speech.Text.En` (it already referenced the Speech library and the
model packages). The public API of the libraries is not widened for the command.

### Design

`AnalyzeCommand` is the subsystem's only entry point. It resolves the text (from `--text`, `--file` or piped stdin),
resolves `--culture` into the day/month order the analyzer needs for an ambiguous numeric date, builds the analyzer
and asks it for an explanation, which is a separate path of the Text.En analyzer: the analyzer's `Analyze` and
`AnalyzeDetailed` calls that a speech request makes pass no collector and so are unchanged, apart from null-checked
collector calls on the hot path (see *AnalysisExplanation Design*). The command always prints the spoken text, and with
`--explain` the two sections that the explanation holds. Everything the command prints is computed before the first
line is written, so a failure never leaves a partial result.

The command supplies no pronunciation overrides. An override is applied by the analyzer as an annotation and not as a
normalization span, so the printed spoken text is the normalization of the text, which is what a maintainer who
diagnoses the front end wants to see.

### Interactions with Other Units

`AnalyzeCommand` depends on `Context` for the arguments and output, on `ConsoleCancellation` for `Ctrl+C`, and on the
Text.En `EnglishTextAnalyzer` for the analysis. `CommandDispatch` calls it. It shares no unit with the other command
subsystems.
