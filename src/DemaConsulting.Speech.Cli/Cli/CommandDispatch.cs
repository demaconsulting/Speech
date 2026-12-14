// Copyright (c) DEMA Consulting
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

using DemaConsulting.Speech.Cli.Commands.AnalysisCommandSubsystem;
using DemaConsulting.Speech.Cli.Commands.ConversationCommandSubsystem;
using DemaConsulting.Speech.Cli.Commands.DeviceCommandsSubsystem;
using DemaConsulting.Speech.Cli.Commands.ModelCommandsSubsystem;
using DemaConsulting.Speech.Cli.Commands.RecognitionCommandSubsystem;
using DemaConsulting.Speech.Cli.Commands.SynthesisCommandSubsystem;

namespace DemaConsulting.Speech.Cli.Cli;

/// <summary>
///     Describes one subcommand recognized by the CLI's dispatch table: its canonical name,
///     a one-line summary of its expected flags for <c>--help</c> output, and the handler that
///     runs when the subcommand is invoked.
/// </summary>
/// <param name="Name">The subcommand's canonical, kebab-case name (e.g. <c>list-models</c>).</param>
/// <param name="UsageSummary">
///     A one-line summary of the subcommand's expected flags, shown by <c>--help</c>.
/// </param>
/// <param name="Handler">
///     The asynchronous function that runs when this subcommand is dispatched.
/// </param>
internal sealed record CommandDescriptor(string Name, string UsageSummary, Func<Context, Task> Handler);

/// <summary>
///     Defines the fixed set of subcommands the CLI recognizes and dispatches to.
/// </summary>
/// <remarks>
///     Every recognized subcommand name has a real implementation.
/// </remarks>
internal static class CommandDispatch
{
    /// <summary>
    ///     Gets the ordered list of recognized subcommands, in the order they should appear in
    ///     <c>--help</c> output.
    /// </summary>
    public static IReadOnlyList<CommandDescriptor> Commands { get; } =
    [
        new CommandDescriptor(
            "list-models",
            "list-models [--role tts|stt] [--state downloaded|missing] [--format table|json]",
            Sync(ListModelsCommand.Run)),
        new CommandDescriptor(
            "model-info",
            "model-info <modelId>",
            Sync(ModelInfoCommand.Run)),
        new CommandDescriptor(
            "download",
            "download <modelId> [<modelId>...] [--force]",
            DownloadCommand.RunAsync),
        new CommandDescriptor(
            "uninstall",
            "uninstall <modelId>",
            UninstallCommand.RunAsync),
        new CommandDescriptor(
            "clean",
            "clean <modelId> [--previous]",
            CleanCommand.RunAsync),
        new CommandDescriptor(
            "list-voices",
            "list-voices [--format table|json]",
            Sync(ListVoicesCommand.Run)),
        new CommandDescriptor(
            "voices",
            "voices (packs | install <packId> | uninstall <packId>)",
            VoicesCommand.RunAsync),
        new CommandDescriptor(
            "list-devices",
            "list-devices [--direction input|output]",
            Sync(ListDevicesCommand.Run)),
        new CommandDescriptor(
            "devices",
            "devices test [--device <name>] [--direction input|output]",
            Sync(DevicesTestCommand.Run)),
        new CommandDescriptor(
            "doctor",
            "doctor",
            Sync(DoctorCommand.Run)),
        new CommandDescriptor(
            "speak",
            "speak --tts-model <id> (--text <string> | --file <path> | stdin) [--output-audio <wav-path>] [--playback-device <name>] [--tts-param key=value...] [--no-tags]",
            SpeakCommand.RunAsync),
        new CommandDescriptor(
            "recognize",
            "recognize --stt-model <id> (--input <wav-path> | --mic) [--capture-device <name>] [--silence-timeout <seconds>] [--start-timeout <seconds>] [--stt-param key=value...] [--interim | --final-only] [--output-text <text-path>]",
            RecognizeCommand.RunAsync),
        new CommandDescriptor(
            "ask",
            "ask --tts-model <id> --stt-model <id> (--text <string> | --file <path> | stdin) [--playback-device <name>] [--capture-device <name>] [--tts-param key=value...] [--stt-param key=value...] [--silence-timeout <seconds>] [--start-timeout <seconds>] [--output-text <text-path>]",
            AskCommand.RunAsync),
        new CommandDescriptor(
            "analyze",
            "analyze (--text <string> | --file <path> | stdin) [--explain] [--culture <name>]",
            Sync(AnalyzeCommand.Run))
    ];

    /// <summary>
    ///     Adapts a synchronous command handler to the asynchronous handler signature.
    /// </summary>
    /// <param name="handler">The synchronous handler to adapt.</param>
    /// <returns>A handler that runs <paramref name="handler"/> and returns a completed task.</returns>
    private static Func<Context, Task> Sync(Action<Context> handler) =>
        context =>
        {
            handler(context);
            return Task.CompletedTask;
        };

    /// <summary>
    ///     Looks up the command descriptor for the given subcommand name.
    /// </summary>
    /// <param name="name">The subcommand name to look up.</param>
    /// <returns>The matching <see cref="CommandDescriptor"/>, or <see langword="null"/> if none matches.</returns>
    public static CommandDescriptor? Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return Commands.FirstOrDefault(command => string.Equals(command.Name, name, StringComparison.Ordinal));
    }
}
