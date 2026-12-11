using System.Diagnostics;
using System.Globalization;
using DemaConsulting.Speech.Text.En.Trainer.TrainingDataSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The <c>train-prior</c> command: fits the frozen shared concept prior from the training rows, writes
///     <c>concept-prior.tsv</c>, and reports how well the prior generalizes to words it was not fitted on.
/// </summary>
/// <remarks>
///     <para>
///     The prior is the one shared layer of the model and an input of every headword's fit; it is frozen so that an edit of one
///     headword's rows can never move another headword's weights. This command is the only writer of the file, and it is run
///     deliberately: when the concept catalog, the prior's regularization or the tagger changes. It always prints the held-out-lemma
///     cross-validation (<see cref="ConceptPriorTrainer.CrossValidate"/>) and its difference to the value recorded in
///     <c>training.json</c>, so a change of the shared layer is judged on words it has not seen.
///     </para>
///     <para>
///     The prior file is a trainer input that is not shipped: the model carries the weights inside <c>heteronyms.bin</c>. The
///     default location is <c>concept-prior.tsv</c> next to <c>training.json</c> in the trainer's folder. The file carries its own
///     provenance (the recipe, the versions, the data hash of the rows it was fitted on and their cross-validation), written here
///     together with the weights and never touched by <c>train</c>. When a valid training record is present, its prior block (a copy of
///     that provenance) is rewritten and the rest of the record is left as it is, so <c>train --check</c> then names the stale model
///     until <c>train</c> is run; without one, the next <c>train</c> copies the block.
///     </para>
///     <para>
///     <b>Committed run or experiment.</b> Without <c>--model-dir</c> and without overrides the committed prior (and the record's
///     prior block) is written; overrides, and a <c>--prior</c> file other than the committed prior, require <c>--model-dir</c>
///     (<see cref="RunScope"/>: an experiment never writes a committed artifact, and a run never writes only some of them). Here
///     <c>--prior</c> is an output: with <c>--model-dir</c> it must be a file of its own, never the committed prior, the model or the
///     record, the data, evaluation or trainer files, nor any file of the committed folders (<see cref="RunScope.PriorOutput"/>).
///     <c>--empty</c> is the deliberate switch-off of the shared layer and may be committed.
///     </para>
///     <para>
///     Exit codes: <c>0</c> written, <c>2</c> a usage, I/O or data error (including a solver that does not converge and a refused
///     experiment).
///     </para>
/// </remarks>
internal static class TrainPriorCommand
{
    /// <summary>The name of the command as typed on the command line.</summary>
    public const string Name = "train-prior";

    /// <summary>The usage text.</summary>
    public const string Usage = """
        Usage: train-prior [options]

        Fits the frozen shared concept prior from train.tsv (the development and holdout sets are never fitted), writes
        concept-prior.tsv and prints the held-out-lemma cross-validation and its difference to the recorded value.

        Options:
          --data <dir>            The data folder (default: data/text-en, searched upward from the current directory).
          --model-dir <dir>       Write concept-prior.tsv (and update training.json there when it holds a valid record)
                                  in this folder instead of the committed trainer folder.
          --prior <file>          The prior file to write (default: concept-prior.tsv next to the record). Without
                                  --model-dir it must be the committed prior; with --model-dir it must be a file of its
                                  own (never a committed file, the model, the record, or a file of the data, trainer,
                                  model or evaluation folders).
          --empty                 Write the explicit empty prior (no weight; the shared layer is switched off) instead
                                  of fitting one; the cross-validation is then that of the tie rule (the earlier candidate).
          --help                  Shows this text.

        Experiment overrides of the fit recipe (each as '--name value', '--name=value' or 'name=value'; the numbers are
        use the invariant culture; they require --model-dir):
          --lambda-prior <x>      The regularization of the prior's weights.
          --scale <n>             The fixed-point scale of the stored weights.
          --prune <n>             Drop stored weights of magnitude at most n.
          --natural-weight <n>    Count each natural row n times in the fit.
          --max-iterations <n>    The most solver iterations.
          --tolerance <x>         The gradient tolerance of the solver.

        Exit codes: 0 = written, 2 = usage, I/O or data error.
        """;

    /// <summary>
    ///     Runs the command.
    /// </summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="output">Receives progress and results.</param>
    /// <param name="error">Receives usage and I/O errors.</param>
    /// <param name="currentDirectory">The directory relative paths are resolved against.</param>
    /// <param name="baseDirectory">The tool's own folder, the second place the data folder is searched from.</param>
    /// <returns>The exit code: 0 or 2.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, string currentDirectory, string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        var empty = args.Contains("--empty", StringComparer.Ordinal);
        var options = TrainCommand.TryParseFit([.. args.Where(static argument => argument != "--empty")], Name, allowCheck: false, static name => name is "--lambda-prior" or "--scale" or "--prune" or "--natural-weight" or "--max-iterations" or "--tolerance", out var parseError);
        if (options is null)
        {
            return UsageError(error, parseError!);
        }

        if (options.ShowHelp)
        {
            output.WriteLine(Usage);
            return 0;
        }

        try
        {
            var root = options.Data is not null
                ? Path.GetFullPath(options.Data, currentDirectory)
                : CheckDataCommand.FindDataRoot(currentDirectory) ?? CheckDataCommand.FindDataRoot(baseDirectory);
            if (root is null || !Directory.Exists(root))
            {
                return UsageError(error, $"data folder '{root ?? "data/text-en"}' was not found; use --data <dir>");
            }

            return FitAndWrite(options, empty, root, TrainCommand.Locations(options, root, currentDirectory, Name), output);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return UsageError(error, exception.Message);
        }
    }

    /// <summary>
    ///     Fits, cross-validates and writes the prior.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="empty">Whether to write the explicit empty prior (no weight) instead of fitting one.</param>
    /// <param name="root">The data folder.</param>
    /// <param name="locations">The files.</param>
    /// <param name="output">The output writer.</param>
    /// <returns>The exit code, 0.</returns>
    private static int FitAndWrite(TrainCommand.FitCommandOptions options, bool empty, string root, TrainCommand.FileLocations locations, TextWriter output)
    {
        var settings = FitOverrides.Apply(FitSettings.Default, options.Overrides);

        // The record is rewritten (its prior block only) when a valid one is there, so it is one of the files this run writes. One rule
        // for every command (RunScope): an experiment (an override) never writes a committed artifact, and a run that writes one
        // writes all of its committed counterparts; refused before anything is fitted or written.
        var record = TrainCommand.TryReadRecord(locations.Record);
        if (record is null)
        {
            TrainCommand.AuthorizeFit(Name, options, root, locations, PriorUse.Output);
        }
        else
        {
            TrainCommand.AuthorizeFit(Name, options, root, locations, PriorUse.Output, Destination.Record);
        }

        var stopwatch = Stopwatch.StartNew();
        var corpus = TrainingCorpus.Load(root);
        output.WriteLine($"train-prior: data folder {root}");
        output.WriteLine($"train-prior: {corpus.Train.Count} training rows prepared in {stopwatch.Elapsed.TotalSeconds:F1} s; recipe {TrainCommand.Describe(settings)}");

        stopwatch.Restart();
        var fitted = empty ? ConceptPriorTrainer.Empty(settings) : ConceptPriorTrainer.Fit(corpus, settings);
        var validation = ConceptPriorTrainer.CrossValidate(corpus, settings, empty: empty);

        // The prior is saved with what it was fitted with and from: the recipe, the data hash and this cross-validation.
        var prior = ConceptPriorTrainer.Record(fitted, corpus, settings, validation);
        output.WriteLine($"train-prior: {(empty ? "the explicit empty prior (--empty), not fitted" : "fitted")} {prior.Count} weights in {stopwatch.Elapsed.TotalSeconds:F1} s, sha256 {prior.Sha256}");
        output.WriteLine($"train-prior: fitted on data {corpus.DataSha256}");
        for (var fold = 0; fold < validation.FoldRows.Count; fold++)
        {
            output.WriteLine($"train-prior: fold {fold + 1}: {validation.FoldCorrect[fold]}/{validation.FoldRows[fold]}");
        }

        output.WriteLine($"train-prior: held-out-lemma cross-validation {validation.Correct}/{validation.Rows} ({FormatPercent(validation.BasisPoints)})");

        // The difference to the value the record holds, when there is a valid record of this schema.
        if (record is null)
        {
            output.WriteLine($"train-prior: no recorded cross-validation to compare with (no valid training record at {locations.Record})");
        }
        else
        {
            var recorded = record.Prior.Provenance;
            output.WriteLine(
                $"train-prior: recorded {recorded.LemmaCvCorrect}/{recorded.LemmaCvRows} ({FormatPercent(recorded.LemmaCvBasisPoints)}); "
                + $"difference {FormatSigned(validation.BasisPoints - recorded.LemmaCvBasisPoints)} bp ({FormatSigned(validation.Correct - recorded.LemmaCvCorrect)} correct, {FormatSigned(validation.Rows - recorded.LemmaCvRows)} scored)");
        }

        // Say whether the file changes, then write it.
        if (File.Exists(locations.Prior))
        {
            var unchanged = File.ReadAllBytes(locations.Prior).AsSpan().SequenceEqual(prior.Serialize());
            output.WriteLine(unchanged ? "train-prior: the prior file is unchanged" : "train-prior: the prior file changes; the model must be retrained");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(locations.Prior)!);
        prior.Save(locations.Prior);
        output.WriteLine($"train-prior: wrote {locations.Prior}");

        if (record is null)
        {
            output.WriteLine("train-prior: the next train copies the prior's provenance into the training record");
        }
        else
        {
            File.WriteAllText(
                locations.Record,
                (record with { Prior = prior.ToRecord() }).ToJson(),
                new System.Text.UTF8Encoding(false));
            output.WriteLine($"train-prior: copied the prior's provenance into the prior block of {locations.Record}; run train to retrain the model with the new prior");
        }

        return 0;
    }

    /// <summary>
    ///     Formats basis points as a percentage.
    /// </summary>
    /// <param name="basisPoints">The accuracy in basis points.</param>
    /// <returns>The percentage with two decimals, such as <c>92.74%</c>.</returns>
    private static string FormatPercent(int basisPoints) =>
        (basisPoints / 100.0).ToString("F2", CultureInfo.InvariantCulture) + "%";

    /// <summary>
    ///     Formats a difference with its sign.
    /// </summary>
    /// <param name="value">The difference.</param>
    /// <returns>The number with a <c>+</c> or <c>-</c>, or <c>0</c>.</returns>
    private static string FormatSigned(int value) => value.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    /// <summary>
    ///     Writes a usage error.
    /// </summary>
    /// <param name="error">The error writer.</param>
    /// <param name="message">The message.</param>
    /// <returns>The usage-error exit code, 2.</returns>
    private static int UsageError(TextWriter error, string message)
    {
        error.WriteLine($"train-prior: error: {message}");
        error.WriteLine("Run 'train-prior --help' for usage.");
        return 2;
    }
}
