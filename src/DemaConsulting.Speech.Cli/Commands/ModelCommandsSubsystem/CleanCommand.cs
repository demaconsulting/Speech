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

using DemaConsulting.Speech.Cli.Cli;
using DemaConsulting.Speech.ModelManagementSubsystem;

namespace DemaConsulting.Speech.Cli.Commands.ModelCommandsSubsystem;

/// <summary>
///     Implements the <c>clean</c> subcommand: best-effort removes any leftover partial-install
///     or staging directories left behind by a prior interrupted download/install for one model,
///     and reclaims superseded bundles (never the active or the previous one); with
///     <c>--previous</c> it also removes the previous bundle, leaving only the active one.
/// </summary>
/// <remarks>
///     Per <see cref="SpeechModelStore.CleanUpLeftoversAsync(string, bool, CancellationToken)"/>'s own documented behavior, this never
///     throws for a deletion that still fails (for example an open file handle); the leftover
///     directory is simply left in place for a future call to retry. It is always safe to call,
///     including for a model with nothing left to clean up.
/// </remarks>
internal static class CleanCommand
{
    /// <summary>
    ///     Runs the <c>clean</c> subcommand against a real, composed
    ///     <see cref="SpeechModelCatalogAdapter"/>.
    /// </summary>
    /// <param name="context">The invocation context. Must not be null.</param>
    /// <returns>A task that completes once the cleanup pass has finished.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when no <c>&lt;modelId&gt;</c> argument (or more than one) is given.</exception>
    public static async Task RunAsync(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);

        using var catalog = CliModelCatalogFactory.Create(context);
        using var cancellationSource = new CancellationTokenSource();

        using var cancelRegistration = ConsoleCancellation.Register(cancellationSource);
        await RunAsync(context, catalog, cancellationSource.Token).ConfigureAwait(false);
    }

    /// <summary>
    ///     Runs the <c>clean</c> subcommand against an injected catalog seam, for unit testing
    ///     without a real <see cref="SpeechModelCatalog"/>.
    /// </summary>
    /// <param name="context">The invocation context. Must not be null.</param>
    /// <param name="catalog">The catalog seam to clean up through. Must not be null.</param>
    /// <param name="cancellationToken">A token observed before the cleanup starts.</param>
    /// <returns>A task that completes once the cleanup pass has finished.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> or <paramref name="catalog"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when no <c>&lt;modelId&gt;</c> argument (or more than one) is given.</exception>
    internal static async Task RunAsync(Context context, ICliModelCatalog catalog, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(catalog);

        var modelId = ParseArguments(context.CommandArgs, out var includePrevious);
        try
        {
            await catalog.CleanUpLeftoversAsync(modelId, includePrevious, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Ctrl+C before the cleanup started: report it cleanly instead of crashing
            context.WriteError($"Cleaning up model '{modelId}' was canceled.");
            return;
        }

        context.WriteLine(includePrevious
            ? $"Cleaned up leftover files and the previous bundle for model '{modelId}' (if any were present)."
            : $"Cleaned up leftover files for model '{modelId}' (if any were present).");
    }

    /// <summary>
    ///     Parses <c>clean</c>'s own arguments: one positional <c>&lt;modelId&gt;</c> and the optional
    ///     <c>--previous</c> flag, in any order.
    /// </summary>
    /// <param name="args">The subcommand arguments following <c>clean</c>.</param>
    /// <param name="includePrevious">Whether <c>--previous</c> was given.</param>
    /// <returns>The model id.</returns>
    /// <exception cref="ArgumentException">Thrown when no model id is given, or an unsupported argument is given.</exception>
    private static string ParseArguments(IReadOnlyList<string> args, out bool includePrevious)
    {
        string? modelId = null;
        includePrevious = false;

        foreach (var arg in args)
        {
            if (arg == "--previous")
            {
                includePrevious = true;
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal) || modelId is not null)
            {
                throw new ArgumentException($"Unsupported argument '{arg}' for 'clean'.");
            }
            else
            {
                modelId = arg;
            }
        }

        return modelId ?? throw new ArgumentException("clean requires a <modelId> argument.");
    }
}
