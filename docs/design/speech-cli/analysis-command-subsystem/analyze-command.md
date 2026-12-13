### AnalyzeCommand

**Purpose**: Implement the `analyze` subcommand: run the English text analyzer over a text and print how it is
spoken, optionally with the explanation of every decision (`--explain`): which idea and rule of the normalizer
produced each spoken form, and why each heteronym word has its reading. The command needs no model, no network and
no audio device.

**Data Model**: The parsed flags are held in an internal `AnalyzeOptions` record: the optional `--text` and `--file`
values, the `--explain` switch and the optional `--culture` name. The fixed `--text`, `--file`, `--explain` and
`--culture` tokens and the `(none)` text are private constants, and a private set holds the four option tokens so a
flag whose value is another option is recognized as missing its value. The explanation types the command prints
(`AnalysisExplanation`, `SpanExplanation`, `ReadingExplanation` and `MarginTerm`) belong to the Text.En
AnalysisSubsystem (see *AnalysisExplanation Design*) and are reached through `InternalsVisibleTo`; the command keeps
none of them beyond one call.

**Key Methods**:

- **Run(context)**: The `CommandDispatch` entry point. It wires `Ctrl+C` to a cancellation source through the shared
  `ConsoleCancellation.Register` helper and delegates to the overload below.
- **Run(context, cancellationToken, isInputRedirected, standardInput, analyzerFactory)**: The full command, in this
  order:
  1. Parse the flags with `ParseArguments`. An unsupported argument, or a `--text`, `--file` or `--culture` with no
     value or followed by another option of the command, is rejected. A value that equals a global flag is consumed
     as the global option before `analyze` sees it, as the system design describes.
  2. Resolve the text: exactly one of `--text`, `--file` or a redirected stdin stream supplies it. Both `--text` and
     `--file`, or none while stdin is not redirected, is rejected; a file that cannot be read is an
     `InvalidOperationException`. Whether stdin is redirected, and the reader that supplies piped text, are two
     optional parameters that default to the console, so tests run the stdin path deterministically. A text that is
     empty or white space only is rejected.
  3. Resolve `--culture` to a `CultureInfo`, or to none for the analyzer's default (the current culture). An unknown
     name is rejected. Text and culture mistakes are cheap input errors and are reported before the analyzer is built.
  4. Build the `EnglishTextAnalyzer` (through the optional `analyzerFactory`, which tests use to observe the options)
     with the culture, and call its internal `Explain(text, cancellationToken)`. The command supplies no
     pronunciation overrides: an override is not a normalization span, so the spoken text printed is the analyzer's
     normalization applied to the text.
  5. Print the spoken text. With `--explain`, also print an empty line, the `Normalizations` section (one line per
     span: `<source> -> <spoken>  [idea I-nn, rule T-nn.n, kind K]`, with `-` for an empty idea or rule) and, after
     another empty line, the `Readings` section (one block per heteronym word: the word, its offset, the chosen
     reading and the confidence, then either a note that the form has one reading or was set by an override, or the
     runner-up, the margin, the score scale and the terms that made the margin, one line each). A section with no
     entry prints `(none)`.
- **ParseArguments(args)**: The flag parser described in step 1; it returns the `AnalyzeOptions`.

**Error Handling**: A usage error (an unsupported flag, a missing flag value, conflicting, missing or empty text, an
unknown culture) is an `ArgumentException`, and an unreadable file is an `InvalidOperationException`; `Program`
renders both as a clean, non-zero-exit-code error. A canceled token is an `OperationCanceledException`, thrown before
anything is printed. A `null` context is an `ArgumentNullException`. Nothing is printed when an error is thrown,
because the explanation is built completely before the first line is written.

**Dependencies**: `Context` (the arguments and the output), `ConsoleCancellation`, and, from the Text.En library,
`EnglishTextAnalyzer`, `EnglishTextAnalyzerOptions` and the internal explanation types of `AnalysisExplanation`. The
project reference of the tool to `DemaConsulting.Speech.Text.En` and the `InternalsVisibleTo` grant of Text.En to
`DemaConsulting.Speech.Cli` (and `DemaConsulting.Speech.Cli.Tests`) are recorded in *SpeechCli System Design* and in
*SpeechTextEn System Design*. The library's public API is unchanged by the command.

**Callers**: `CommandDispatch`, through the `Run(Context)` entry point.
