package SpeechCli_AnalysisCommandSubsystem {
    private import SoftwareItemMetadata::*;
    private import SpeechCli_AnalyzeCommand::*;

    part def AnalysisCommandSubsystem {
        doc /* The one text-analysis subcommand (analyze): runs the Text.En English text analyzer over a text and prints
             * how it is spoken, optionally with the explanation of each normalization (idea, rule, kind) and each
             * heteronym reading. Needs no model, network or audio device, so it adds no ICliModelCatalog member and no
             * device-source seam. Reaches the Text.En explain API through the library's InternalsVisibleTo grant to
             * DemaConsulting.Speech.Cli, so the tool has a project reference to DemaConsulting.Speech.Text.En and the
             * public API of the libraries is unchanged. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/speech-cli/analysis-command-subsystem.md");
            verificationFiles = ("docs/verification/speech-cli/analysis-command-subsystem.md");
            requirementFiles = ("docs/reqstream/speech-cli/analysis-command-subsystem.yaml");
        }

        part analyzeCommand : AnalyzeCommand;

        // Consumes the Text.En analysis (its internal explain API, through the library's InternalsVisibleTo grant
        // to the tool); the tool has a project reference to DemaConsulting.Speech.Text.En for it.
        dependency AnalysisCommandSubsystem to SpeechTextEn_AnalysisSubsystem::AnalysisSubsystem;
    }
}
