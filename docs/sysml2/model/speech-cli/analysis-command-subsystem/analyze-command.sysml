package SpeechCli_AnalyzeCommand {
    private import SoftwareItemMetadata::*;
    private import SpeechCli_ConsoleCancellation::*;
    private import SpeechCli_Context::*;

    part def AnalyzeCommand {
        doc /* Implements analyze: resolves text from --text, --file or piped stdin (mutually exclusive), resolves
             * --culture to the day/month order of an ambiguous numeric date, runs the Text.En EnglishTextAnalyzer's
             * internal Explain over the text and prints the spoken text; with --explain also prints the Normalizations
             * (source, spoken form, idea, rule, kind) and the Readings (reading, confidence, runner-up, margin and the
             * terms that made it) of each heteronym word. Supplies no pronunciation overrides. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Cli/Commands/AnalysisCommandSubsystem/AnalyzeCommand.cs");
            testFiles = ("test/DemaConsulting.Speech.Cli.Tests/Commands/AnalysisCommandSubsystem/AnalyzeCommandTests.cs");
            designFiles = ("docs/design/speech-cli/analysis-command-subsystem/analyze-command.md");
            verificationFiles = ("docs/verification/speech-cli/analysis-command-subsystem/analyze-command.md");
            requirementFiles = ("docs/reqstream/speech-cli/analysis-command-subsystem/analyze-command.yaml");
        }

        // Explains an analysis of the text by the Text.En analyzer (through the library's InternalsVisibleTo
        // grant to the tool) and prints it.
        dependency AnalyzeCommand to ConsoleCancellation;
        dependency AnalyzeCommand to Context;
        dependency AnalyzeCommand to SpeechTextEn_EnglishTextAnalyzer::EnglishTextAnalyzer;
        dependency AnalyzeCommand to SpeechTextEn_AnalysisExplanation::AnalysisExplanation;
    }
}
