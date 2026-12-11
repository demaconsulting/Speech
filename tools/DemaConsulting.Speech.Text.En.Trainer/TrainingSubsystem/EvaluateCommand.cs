using System.Globalization;
using System.Security.Cryptography;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.TrainingDataSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The <c>evaluate</c> command: measures a trained model on the development and holdout sets, decides the
///     quality gate, studies the margin above it and the change a model makes, and writes or verifies the evaluation record.
/// </summary>
/// <remarks>
///     <para>
///     The model under test is read from the model directory (the committed location by default) or from
///     <c>--model</c>. The recipe it was fitted with (its training record, <c>--record</c> or the record in its folder) is needed by
///     everything that refits it (<c>--margin</c>, <c>--write</c>, <c>--check</c>); the committed record is never taken for a model
///     of another origin, the record must describe the model (its image hash) and the prior the record names. <c>--write</c> puts the
///     evaluation record into the committed folder only for the committed model, record and prior; any other is an experiment and needs
///     <c>--record-dir</c> (<see cref="RunScope"/>). Sets are scored end to end through the analyzer with baselines, strata, a paired clustered
///     bootstrap interval and a parity check; <c>--gate</c> decides the statistical quality gate on its scored sets
///     (both evaluation overlays and both holdouts, each against its recorded fixed floor, with the clustered interval of
///     its accuracy reported and the flips against the committed record printed) and exits <c>0</c> for a pass,
///     <c>1</c> for a failure and <c>2</c> when a gate set has no file.
///     </para>
///     <para>
///     The quality rule has three parts. The floors are fixed and never lowered: the deterministic shipped model must meet every
///     one. <c>--margin</c> refits the whole model on within-headword bootstrap resamples of the training rows (the frozen prior
///     kept; <c>--refits</c> of them, 10 to 20) and reports, per gate set, the mean, the sample standard deviation and the mean minus
///     two deviations next to the floor; it is information, not a gate. <c>--flips-against</c> lists, per headword, the model-only
///     decisions that changed on every training, development and gate row against a previous model, so a change meant to touch one
///     word is seen to touch only that word. <c>--bench</c> measures the run-time cost of the model (informational, never recorded).
///     <c>--write</c> and <c>--check</c> produce and verify the deterministic evaluation record, which includes the margin. The
///     evaluation overlays (<c>--set regression</c>, <c>--set generalization</c>, and the record after the data sets) are reported
///     with and without the curated cue priors of the classifier, by slice.
///     </para>
///     <para>
///     Evaluating a holdout set is the one irreversible act of model development (a set that has guided a choice no
///     longer measures anything), so only the gate, the explicit holdout sets, the margin, the flip report and the record read a holdout file.
///     Exit codes: <c>0</c> success or gate passed, <c>1</c> gate failed or record stale, <c>2</c> a usage, I/O or
///     data error (a harvested row without a source document stops the evaluation). With <c>--gate</c> and
///     <c>--check</c> (or <c>--write</c>) together the exit code is the more severe of the two results, so <c>0</c>
///     needs a passing gate and a current record. The command is a pure function of its arguments, writers and directories
///     (apart from the timings <c>--bench</c> and the margin progress lines print).
///     </para>
/// </remarks>
internal static class EvaluateCommand
{
    /// <summary>The name of the command as typed on the command line.</summary>
    public const string Name = "evaluate";

    /// <summary>The number of readings listed as the worst in the console output.</summary>
    private const int WorstListLength = 15;

    /// <summary>The fewest rows a reading needs to appear in the worst list.</summary>
    private const int WorstListMinimumRows = 5;

    /// <summary>The usage text.</summary>
    public const string Usage = """
        Usage: evaluate [options]

        Measures the heteronym model on labeled sets end to end through the analyzer, with the own-part-of-speech,
        majority and first-candidate baselines, a paired document-clustered bootstrap interval of the improvement
        and a parity check of the trainer against the analyzer.

        Options:
          --data <dir>        The data folder (default: data/text-en, searched upward from the current directory).
          --model-dir <dir>   The folder of heteronyms.bin and training.json (default: the committed locations).
          --model <file>      Evaluate this model file instead of the one in the model folder. The recipe (the training
                              record) of such a model is the record beside the file, or --record, or the committed record
                              when the file is the committed model; --margin, --write and --check need it and stop
                              without one.
          --record <file>     The training record of the model under test: its fit recipe and its evaluation settings
                              (default: training.json in the model folder, beside --model <file>, or the committed one).
                              The record must describe the model under test (its image hash).
          --prior <file>      The concept prior the margin study refits on (default: concept-prior.tsv in the model
                              folder; for --model <file> the one next to that file, or the committed prior when the
                              file is the committed model; otherwise the margin study, which --write and --check run,
                              stops and asks for --prior). It must be the prior the record names.
          --set <name>        train, dev, holdout-natural, holdout-independent or all (the last three; repeatable;
                              default: dev). 'train' exists for the parity check of the training rows.
                              regression and generalization are the evaluation overlays (not part of all): they
                              are reported with and without the curated cue priors, by slice, with clustered
                              intervals, and their rows marked cue_unsolvable=yes are verified.
          --gate              Decide the statistical quality gate on its scored sets (regression, generalization,
                              holdout-natural, holdout-independent): each must reach its recorded fixed floor; prints
                              each set's accuracy and interval and the flips against the committed record; exit 0
                              pass, 1 fail, 2 when a gate set has no file. With --check or --write the exit code is 0
                              only when the gate passes and the record is current.
          --margin            Refit the model on within-headword bootstrap resamples of the training rows (the frozen
                              prior kept) and print, per gate set, the mean, the sample standard deviation and the mean
                              minus two deviations (basis points) next to the fixed floor. Information, not a gate.
          --refits <n>        The number of margin refits, 10 to 20 (default: the record's, 10); implies --margin. With
                              --write or --check it must equal the record's value.
          --flips-against <file>
                              Compare the model-only decisions of the model under test with those of a previous model
                              file on every train, dev and gate row and list the changes per headword (fixed, broken,
                              changed) per set. A change meant to touch one word must list only that word.
          --bench             Measure the run time per target of the feature extraction (with the concept layer) and of
                              the full classification, and per sentence of the analyzer, for before-and-after
                              comparisons. Timings are informational and never written to the record.
          --write             Write the evaluation record (all sets, the overlays and the margin) to --record-dir. Into the
                              committed folder only for the committed model, record and prior; any other model, record
                              or prior is an experiment and needs --record-dir <scratch folder> (exit 2 otherwise).
          --check             Verify the evaluation record in --record-dir; exit 1 when it is stale.
          --record-dir <dir>  The record folder (default: docs/evaluation/text-en of the repository).
          --help              Shows this text.

        Exit codes: 0 = done or gate passed, 1 = gate failed or record stale, 2 = usage, I/O or data error (for
        example a harvested row without a source document in harvest-provenance.tsv, or an overlay row marked
        cue_unsolvable=yes that a curated cue can affect).
        """;

    /// <summary>
    ///     The parsed command line.
    /// </summary>
    /// <param name="Data">The data folder, or null to discover it.</param>
    /// <param name="ModelDirectory">The model directory, or null for the committed locations.</param>
    /// <param name="Model">The model file, or null.</param>
    /// <param name="Prior">The concept prior file the margin study refits on, or null to find it from the model.</param>
    /// <param name="Sets">The requested set names.</param>
    /// <param name="Gate">Whether to decide the quality gate.</param>
    /// <param name="Margin">Whether to run the bootstrap margin study.</param>
    /// <param name="Refits">The number of margin refits, or null for the record's.</param>
    /// <param name="FlipsAgainst">The previous model file to compare decisions with, or null.</param>
    /// <param name="Bench">Whether to measure the run-time cost.</param>
    /// <param name="Write">Whether to write the record.</param>
    /// <param name="Check">Whether to verify the record.</param>
    /// <param name="RecordDirectory">The record folder, or null for the committed location.</param>
    /// <param name="Record">The training record of the model under test, or null to find it from the model.</param>
    /// <param name="ShowHelp">Whether usage was requested.</param>
    internal sealed record EvaluateOptions(
        string? Data,
        string? ModelDirectory,
        string? Model,
        string? Prior,
        IReadOnlyList<string> Sets,
        bool Gate,
        bool Margin,
        int? Refits,
        string? FlipsAgainst,
        bool Bench,
        bool Write,
        bool Check,
        string? RecordDirectory,
        string? Record,
        bool ShowHelp);

    /// <summary>
    ///     Runs the command.
    /// </summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="output">Receives results.</param>
    /// <param name="error">Receives usage and I/O errors.</param>
    /// <param name="currentDirectory">The directory relative paths are resolved against.</param>
    /// <param name="baseDirectory">The tool's own folder, the second place the data folder is searched from.</param>
    /// <returns>The exit code: 0, 1 or 2.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, string currentDirectory, string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        var options = TryParse(args, out var parseError);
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

            return Evaluate(options, root, currentDirectory, output);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return UsageError(error, exception.Message);
        }
    }

    /// <summary>
    ///     Parses the arguments.
    /// </summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="parseError">The problem when parsing failed.</param>
    /// <returns>The options, or null when the arguments are invalid.</returns>
    internal static EvaluateOptions? TryParse(IReadOnlyList<string> args, out string? parseError)
    {
        parseError = null;
        string? data = null;
        string? modelDirectory = null;
        string? model = null;
        string? prior = null;
        string? record = null;
        string? recordDirectory = null;
        string? flipsAgainst = null;
        int? refits = null;
        var sets = new List<string>();
        bool gate = false, margin = false, bench = false, write = false, check = false, help = false;

        var position = 0;
        while (position < args.Count)
        {
            var token = args[position++];
            var separator = token.StartsWith("--", StringComparison.Ordinal) ? token.IndexOf('=') : -1;
            var name = separator > 0 ? token[..separator] : token;
            string? inline = separator > 0 ? token[(separator + 1)..] : null;

            switch (name)
            {
                case "--help" or "-h" or "-?":
                    help = true;
                    break;
                case "--gate":
                    gate = true;
                    break;
                case "--margin":
                    margin = true;
                    break;
                case "--bench":
                    bench = true;
                    break;
                case "--write":
                    write = true;
                    break;
                case "--check":
                    check = true;
                    break;
                case "--data" or "--model-dir" or "--model" or "--prior" or "--set" or "--record" or "--record-dir" or "--refits" or "--flips-against":
                    var value = inline ?? (position < args.Count ? args[position++] : null);
                    if (string.IsNullOrEmpty(value))
                    {
                        parseError = $"option {name} needs a value";
                        return null;
                    }

                    switch (name)
                    {
                        case "--data":
                            data = value;
                            break;
                        case "--model-dir":
                            modelDirectory = value;
                            break;
                        case "--model":
                            model = value;
                            break;
                        case "--prior":
                            prior = value;
                            break;
                        case "--record":
                            record = value;
                            break;
                        case "--record-dir":
                            recordDirectory = value;
                            break;
                        case "--flips-against":
                            flipsAgainst = value;
                            break;
                        case "--refits":
                            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
                                || count is < EvaluationSettings.MarginRefitsMinimum or > EvaluationSettings.MarginRefitsMaximum)
                            {
                                parseError = $"--refits must be a whole number from {EvaluationSettings.MarginRefitsMinimum} to {EvaluationSettings.MarginRefitsMaximum}, not '{value}'";
                                return null;
                            }

                            refits = count;
                            margin = true;
                            break;
                        default:
                            if (value == "all")
                            {
                                sets.AddRange(HeteronymEvaluator.ReportSets);
                            }
                            else if (HeteronymEvaluator.SetFiles.ContainsKey(value) || EvaluationOverlay.IsOverlay(value))
                            {
                                sets.Add(value);
                            }
                            else
                            {
                                parseError = $"unknown set '{value}'; use train, dev, holdout-natural, holdout-independent, all, regression or generalization";
                                return null;
                            }

                            break;
                    }

                    break;
                default:
                    parseError = $"unknown option '{token}'";
                    return null;
            }
        }

        if (write && check)
        {
            parseError = "--write and --check cannot be combined";
            return null;
        }

        return new EvaluateOptions(data, modelDirectory, model, prior, sets, gate, margin, refits, flipsAgainst, bench, write, check, recordDirectory, record, help);
    }

    /// <summary>
    ///     Runs the evaluation and prints the results.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="root">The data folder.</param>
    /// <param name="currentDirectory">The current directory.</param>
    /// <param name="output">The output writer.</param>
    /// <returns>The exit code.</returns>
    private static int Evaluate(EvaluateOptions options, string root, string currentDirectory, TextWriter output)
    {
        // Resolve the model, the record folder and the settings.
        var committed = CommittedArtifacts.Of(root);
        var repository = committed.Repository;
        var modelDirectory = options.ModelDirectory is null ? null : Path.GetFullPath(options.ModelDirectory, currentDirectory);
        var modelPath = ResolveModelPath(options, modelDirectory, repository, currentDirectory);
        var recordPath = ResolveRecordPath(options, modelDirectory, modelPath, committed, currentDirectory);
        var recordDirectory = options.RecordDirectory is null
            ? committed.EvaluationDirectory
            : Path.GetFullPath(options.RecordDirectory, currentDirectory);

        if (!File.Exists(modelPath))
        {
            throw new InvalidDataException($"the model file {modelPath} was not found");
        }

        // The sets to evaluate: the record needs all of them, the gate needs its scored sets; a study alone (margin, flips, bench) needs none.
        var wantRecord = options.Write || options.Check;
        var margin = options.Margin || wantRecord;

        TrainingRecord? trained = null;
        if (recordPath is not null && File.Exists(recordPath))
        {
            trained = TrainingRecord.Load(recordPath);
        }
        else if (options.Record is not null)
        {
            throw new InvalidDataException($"the training record {recordPath} was not found");
        }

        var trainingSettings = trained?.Training ?? FitSettings.Default;
        var evaluationSettings = trained?.Evaluation ?? EvaluationSettings.Default;

        var priorPath = ResolvePriorPath(options, modelDirectory, modelPath, repository, currentDirectory);

        var image = File.ReadAllBytes(modelPath);
        var imageSha = Convert.ToHexString(SHA256.HashData(HeteronymModelWriter.ToUncompressedImage(image))).ToLowerInvariant();

        // The margin study and the record refit the model with the recipe of its own training record and on the prior it was trained
        // with, so a model whose record is not known, a record that describes another model and a prior the record does not name are
        // refused before anything is read or fitted: the committed record or the code's defaults are never guessed for a model of
        // another origin (the recipe of an external model file would be the wrong one).
        ConceptPrior? marginPrior = null;
        if (margin)
        {
            marginPrior = RequireRecipeInputs(trained, recordPath, modelPath, imageSha, priorPath);
        }

        // One rule for every command (RunScope): an evaluation record is written into the committed folder only by the committed run,
        // and anything else (another model, record or prior) is an experiment that writes to a scratch folder.
        if (options.Write)
        {
            var scope = new RunScope(Name, committed).Writes(recordDirectory);
            scope
                .Input($"the model {modelPath}", CommittedArtifacts.SamePath(modelPath, committed.Model))
                .Input($"the training record {recordPath}", recordPath is not null && CommittedArtifacts.SamePath(recordPath, committed.Record))
                .PriorInput($"the concept prior {priorPath}", priorPath)
                .Input(
                    $"--record-dir {recordDirectory} (a committed folder that is not the evaluation record's)",
                    CommittedArtifacts.SamePath(recordDirectory, committed.EvaluationDirectory) || !committed.Contains(recordDirectory));
            if (options.RecordDirectory is null)
            {
                committed.RequireLayout(Name, "--record-dir <dir>");
            }

            scope.Authorize();
        }

        var studyOnly = (options.Margin || options.FlipsAgainst is not null || options.Bench) && !options.Gate && !wantRecord && options.Sets.Count == 0;
        if (options.Refits is { } requested && wantRecord && requested != evaluationSettings.MarginRefits)
        {
            throw new InvalidDataException($"--refits {requested} differs from the {evaluationSettings.MarginRefits} refits of the record; the record is written and checked with the recorded number");
        }

        var sets = studyOnly ? [] : SelectSets(options, wantRecord, root, evaluationSettings, output);

        var corpus = TrainingCorpus.Load(root);
        var evaluator = new HeteronymEvaluator(corpus, root, evaluationSettings);
        output.WriteLine($"evaluate: model {modelPath} (image sha256 {imageSha})");
        if (sets.Contains("holdout-natural", StringComparer.Ordinal) || sets.Contains("holdout-independent", StringComparer.Ordinal))
        {
            output.WriteLine("evaluate: HOLDOUT EVALUATION: a holdout set is being read");
        }

        var evaluations = new List<SetEvaluation>();
        var overlays = new List<OverlayEvaluation>();
        foreach (var set in sets)
        {
            if (EvaluationOverlay.IsOverlay(set))
            {
                var rows = EvaluationOverlay.Load(root, set);
                if (rows.Count == 0)
                {
                    if (options.Gate && IsGated(evaluationSettings, set))
                    {
                        throw new InvalidDataException($"the gate set {set} has no rows in {EvaluationOverlay.FileOf(set)}");
                    }

                    output.WriteLine($"evaluate: overlay {set}: the file has no rows; not evaluated");
                    continue;
                }

                var overlay = evaluator.EvaluateOverlay(set, rows, image);
                overlays.Add(overlay);
                evaluations.Add(overlay.Shipped);
                Print(overlay.Shipped, output);
                PrintOverlay(overlay, output);
                continue;
            }

            var evaluation = evaluator.Evaluate(set, image, withAccuracyInterval: HeteronymEvaluator.GateSets.Contains(set, StringComparer.Ordinal));
            evaluations.Add(evaluation);
            Print(evaluation, output);
        }

        MarginReport? marginReport = null;
        if (margin)
        {
            var gateSets = GateSetsOf(evaluationSettings, root, lenient: wantRecord && !options.Gate);
            output.WriteLine($"evaluate: concept prior {priorPath}");
            marginReport = RunMargin(corpus, evaluator, trainingSettings, marginPrior!, evaluationSettings, options.Refits ?? evaluationSettings.MarginRefits, gateSets, output);
            PrintMargin(marginReport, output);
        }

        var report = new EvaluationReport(imageSha, evaluationSettings, evaluations, overlays, marginReport);
        var exit = 0;
        if (options.Gate)
        {
            exit = PrintGate(report, EvaluationRecord.ReadCommitted(recordDirectory), output);
        }

        if (options.FlipsAgainst is not null)
        {
            var previousPath = Path.GetFullPath(options.FlipsAgainst, currentDirectory);
            if (!File.Exists(previousPath))
            {
                throw new InvalidDataException($"the previous model file {previousPath} was not found");
            }

            var flips = FlipReport.Compute(corpus, evaluator, GateSetsOf(evaluationSettings, root, lenient: false), File.ReadAllBytes(previousPath), image);
            flips.Print(previousPath, modelPath, output);
        }

        if (options.Bench)
        {
            RuntimeBench.Run(corpus, evaluator, image, output);
        }

        if (options.Write)
        {
            var removed = EvaluationRecord.Write(report, recordDirectory);
            output.WriteLine($"evaluate: wrote the evaluation record to {recordDirectory}");
            foreach (var file in removed)
            {
                output.WriteLine($"evaluate: removed {file}, a file of an earlier layout of the record");
            }
        }
        else if (options.Check)
        {
            var stale = EvaluationRecord.Compare(report, recordDirectory);
            foreach (var file in stale)
            {
                output.WriteLine($"evaluate: --check: STALE: {file} is missing or differs");
            }

            var unexpected = EvaluationRecord.Unexpected(recordDirectory);
            foreach (var file in unexpected)
            {
                output.WriteLine($"evaluate: --check: STALE: {file} is not part of the evaluation record ({(EvaluationRecord.ObsoleteFiles.Contains(file, StringComparer.Ordinal) ? "a file of an earlier layout; evaluate --write deletes it" : "delete it, or move it out of the record folder")})");
            }

            var count = stale.Count + unexpected.Count;
            output.WriteLine(count == 0 ? "evaluate: --check: OK (the evaluation record is current)" : $"evaluate: --check: FAILED ({count} files)");
            exit = Math.Max(exit, count == 0 ? 0 : 1);
        }

        return exit;
    }

    /// <summary>
    ///     Tells whether a set has a threshold in the gate settings.
    /// </summary>
    /// <param name="settings">The evaluation settings.</param>
    /// <param name="set">The set name.</param>
    /// <returns><see langword="true"/> when the gate decides on the set.</returns>
    private static bool IsGated(EvaluationSettings settings, string set) =>
        settings.GateThresholds.Any(threshold => string.Equals(threshold.Set, set, StringComparison.Ordinal));

    /// <summary>
    ///     Names the gate sets with rows, in the order of the thresholds, with the labeled rows of an overlay.
    /// </summary>
    /// <param name="settings">The evaluation settings, whose thresholds name the gate sets.</param>
    /// <param name="root">The data folder.</param>
    /// <param name="lenient">Whether a gate set whose file is absent or has no rows is left out (as the record leaves out an overlay) instead of being an error.</param>
    /// <returns>The gate sets.</returns>
    /// <exception cref="InvalidDataException">A gate set has no file or no rows and <paramref name="lenient"/> is false.</exception>
    private static List<MarginGateSet> GateSetsOf(EvaluationSettings settings, string root, bool lenient)
    {
        var sets = new List<MarginGateSet>();
        foreach (var set in settings.GateThresholds.Select(static threshold => threshold.Set))
        {
            var file = EvaluationOverlay.IsOverlay(set) ? EvaluationOverlay.FileOf(set) : HeteronymEvaluator.SetFiles[set];
            if (!File.Exists(Path.Combine(root, file)))
            {
                if (lenient && EvaluationOverlay.IsOverlay(set))
                {
                    continue;
                }

                throw new InvalidDataException($"the gate set {set} has no file {file} in the data folder");
            }

            if (!EvaluationOverlay.IsOverlay(set))
            {
                sets.Add(new MarginGateSet(set, null));
                continue;
            }

            var rows = EvaluationOverlay.Load(root, set);
            if (rows.Count == 0)
            {
                if (lenient)
                {
                    continue;
                }

                throw new InvalidDataException($"the gate set {set} has no rows in {file}");
            }

            sets.Add(new MarginGateSet(set, rows.Select(static row => row.Row).ToList()));
        }

        return sets;
    }

    /// <summary>
    ///     Runs the bootstrap margin study of the record's recipe and prior over the gate sets.
    /// </summary>
    /// <param name="corpus">The training corpus.</param>
    /// <param name="evaluator">The evaluator.</param>
    /// <param name="trainingSettings">The fit recipe of the record.</param>
    /// <param name="prior">The frozen prior the fit uses.</param>
    /// <param name="evaluationSettings">The evaluation settings with the margin seed and the thresholds.</param>
    /// <param name="refits">The number of refits.</param>
    /// <param name="gateSets">The gate sets to score.</param>
    /// <param name="output">The output writer.</param>
    /// <returns>The margin of every gate set.</returns>
    private static MarginReport RunMargin(
        TrainingCorpus corpus,
        HeteronymEvaluator evaluator,
        FitSettings trainingSettings,
        ConceptPrior prior,
        EvaluationSettings evaluationSettings,
        int refits,
        IReadOnlyList<MarginGateSet> gateSets,
        TextWriter output)
    {
        output.WriteLine($"evaluate: margin study: {refits} within-headword bootstrap refits, seed {evaluationSettings.MarginSeed}, prior {prior.Sha256}");
        return MarginStudy.Run(corpus, trainingSettings, prior, evaluator, evaluationSettings, gateSets, refits, output);
    }

    /// <summary>
    ///     Prints the margin of every gate set next to its fixed floor.
    /// </summary>
    /// <param name="margin">The margin.</param>
    /// <param name="output">The output writer.</param>
    private static void PrintMargin(MarginReport margin, TextWriter output)
    {
        foreach (var set in margin.Sets)
        {
            output.WriteLine(
                $"evaluate: MARGIN {set.Set}: floor {EvaluationRecord.FormatPercent(set.ThresholdBasisPoints)}, {set.Refits} refits: mean {EvaluationRecord.FormatPercent(set.MeanBasisPoints)}, "
                + $"sd {EvaluationRecord.FormatPercent(set.StandardDeviationBasisPoints)}, mean - 2 sd {EvaluationRecord.FormatPercent(set.MeanMinusTwoDeviationsBasisPoints)} ({set.MeanMinusTwoDeviationsBasisPoints} bp), "
                + $"min {set.MinimumCorrect}, max {set.MaximumCorrect} of {set.Rows}");
        }

        output.WriteLine("evaluate: MARGIN: information only; the fixed floors alone decide the gate (a refit sees about 63 percent of the distinct rows, so it is pessimistic)");
    }

    /// <summary>
    ///     Resolves the path of the model file under test.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="modelDirectory">The full model directory, or null.</param>
    /// <param name="repository">The repository root.</param>
    /// <param name="currentDirectory">The current directory.</param>
    /// <returns>The model file path.</returns>
    internal static string ResolveModelPath(EvaluateOptions options, string? modelDirectory, string repository, string currentDirectory)
    {
        if (options.Model is not null)
        {
            return Path.GetFullPath(options.Model, currentDirectory);
        }

        return modelDirectory is not null
            ? Path.Combine(modelDirectory, TrainCommand.ModelFileName)
            : Path.Combine(repository, "src", "DemaConsulting.Speech.Text.En", "Resources", TrainCommand.ModelFileName);
    }

    /// <summary>
    ///     Finds the training record of the model under test: the recipe its margin study and its evaluation record refit with, and the
    ///     evaluation settings it was gated with.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="modelDirectory">The model directory, or null for the committed locations.</param>
    /// <param name="modelPath">The model file the evaluation measures.</param>
    /// <param name="committed">The committed artifacts of the repository that holds the data folder.</param>
    /// <param name="currentDirectory">The directory relative paths are resolved against.</param>
    /// <returns>The record file path (it may not exist), or null when a model of another origin has no record that can be told.</returns>
    /// <remarks>
    ///     <para>
    ///     The rule is the one for the prior (<see cref="ResolvePriorPath"/>) applied to the record: <c>--record</c> names the file; else the
    ///     model folder's <c>training.json</c> (<c>--model-dir</c>); else with no <c>--model</c> the committed record; else for
    ///     <c>--model &lt;file&gt;</c> the <c>training.json</c> in the folder of that file when there is one, else the committed record when
    ///     the file is the committed model itself. The committed record is never taken for a model of another origin: its recipe would be
    ///     the wrong one for the margin study and the record, so such a model without a record gives null and the caller stops.
    ///     </para>
    /// </remarks>
    internal static string? ResolveRecordPath(EvaluateOptions options, string? modelDirectory, string modelPath, CommittedArtifacts committed, string currentDirectory)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(committed);
        if (options.Record is not null)
        {
            return Path.GetFullPath(options.Record, currentDirectory);
        }

        if (modelDirectory is not null)
        {
            return Path.Combine(modelDirectory, TrainCommand.RecordFileName);
        }

        if (options.Model is null)
        {
            return committed.Record;
        }

        var beside = Path.Combine(Path.GetDirectoryName(modelPath) ?? currentDirectory, TrainCommand.RecordFileName);
        if (File.Exists(beside))
        {
            return beside;
        }

        return CommittedArtifacts.SamePath(modelPath, committed.Model) ? committed.Record : null;
    }

    /// <summary>
    ///     Requires what a margin study and an evaluation record refit with: the record of the model under test, that the record describes
    ///     this very model, and the prior the record names.
    /// </summary>
    /// <param name="record">The training record of the model under test, or null when there is none.</param>
    /// <param name="recordPath">The record file path, or null.</param>
    /// <param name="modelPath">The model file under test.</param>
    /// <param name="imageSha">The SHA-256 of the uncompressed image of the model under test.</param>
    /// <param name="priorPath">The prior file, or null when it cannot be told.</param>
    /// <returns>The prior the study refits on.</returns>
    /// <exception cref="InvalidDataException">
    ///     The prior cannot be told, the record is missing, describes another model or names another prior, or the prior was fitted
    ///     with other settings than the record's recipe.
    /// </exception>
    internal static ConceptPrior RequireRecipeInputs(TrainingRecord? record, string? recordPath, string modelPath, string imageSha, string? priorPath)
    {
        // The margin study refits on the frozen prior the model under test was built with, so a margin run needs that prior known
        // before anything is read or fitted; it is never guessed from the committed one for a model of another origin.
        if (priorPath is null)
        {
            throw new InvalidDataException(
                $"the concept prior of the model {modelPath} cannot be determined for the margin study: there is no {TrainCommand.PriorFileName} next to the model file; "
                + "use --prior <file> for the prior the model was trained with, or --model-dir <dir> for a folder that holds it");
        }

        if (record is null)
        {
            throw new InvalidDataException(
                $"the margin study, --write and --check refit the model with the recipe of its training record, and there is none for the model {modelPath}"
                + (recordPath is null ? $" (no {TrainCommand.RecordFileName} beside it and it is not the committed model)" : $" ({recordPath} was not found)")
                + "; use --model-dir <dir> for a folder that holds the model with its record and prior, or --record <file> for the record");
        }

        if (!string.Equals(record.Result.ImageSha256, imageSha, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"the training record {recordPath} describes another model (its image sha256 is {record.Result.ImageSha256}, the model under test {modelPath} has {imageSha}); "
                + "give the record that was written with this model (--model-dir <dir> or --record <file>)");
        }

        var prior = TrainCommand.LoadPrior(priorPath);
        if (!string.Equals(prior.Sha256, record.Inputs.ConceptPriorSha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"the concept prior {priorPath} (sha256 {prior.Sha256}) is not the prior the model under test was trained with (the record {recordPath} names {record.Inputs.ConceptPriorSha256}); "
                + "use --prior <file> for that prior or --model-dir <dir> for a folder that holds it");
        }

        prior.Provenance!.RequireFittedWith(record.Training);
        return prior;
    }

    /// <summary>
    ///     Finds the frozen concept prior the model under test was built with, which the margin study refits on.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="modelDirectory">The model directory, or null for the committed locations.</param>
    /// <param name="modelPath">The model file the evaluation measures.</param>
    /// <param name="repository">The repository that holds the data folder.</param>
    /// <param name="currentDirectory">The directory relative paths are resolved against.</param>
    /// <returns>The prior file, or null when a model of another origin has no prior that can be told.</returns>
    /// <remarks>
    ///     <para>
    ///     The rule is the one <c>train</c> and <c>train-prior</c> use, applied to the place the model lives: <c>--prior</c> names the
    ///     file; else the model folder's <c>concept-prior.tsv</c> (<c>--model-dir</c>, as <c>train --model-dir</c> writes it); else for
    ///     <c>--model &lt;file&gt;</c> the <c>concept-prior.tsv</c> in the folder of that file; else the committed prior. The committed
    ///     prior is chosen for <c>--model</c> only when the file is the committed model itself, because the margin study of a model
    ///     fitted on another prior would measure the wrong thing, so a model elsewhere without a prior beside it gives null and the
    ///     caller reports it.
    ///     </para>
    /// </remarks>
    internal static string? ResolvePriorPath(EvaluateOptions options, string? modelDirectory, string modelPath, string repository, string currentDirectory)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Prior is not null)
        {
            return Path.GetFullPath(options.Prior, currentDirectory);
        }

        if (modelDirectory is not null)
        {
            return Path.Combine(modelDirectory, TrainCommand.PriorFileName);
        }

        var trainer = Path.Combine(repository, "tools", "DemaConsulting.Speech.Text.En.Trainer");
        if (options.Model is null)
        {
            return Path.Combine(trainer, TrainCommand.PriorFileName);
        }

        var beside = Path.Combine(Path.GetDirectoryName(modelPath) ?? currentDirectory, TrainCommand.PriorFileName);
        if (File.Exists(beside))
        {
            return beside;
        }

        var committedModel = Path.Combine(repository, "src", "DemaConsulting.Speech.Text.En", "Resources", TrainCommand.ModelFileName);
        return CommittedArtifacts.SamePath(modelPath, committedModel)
            ? Path.Combine(trainer, TrainCommand.PriorFileName)
            : null;
    }

    /// <summary>
    ///     Chooses the sets to evaluate.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="wantRecord">Whether the evaluation record is written or checked.</param>
    /// <param name="root">The data folder, where the record looks for the overlay files.</param>
    /// <param name="settings">The evaluation settings, whose thresholds name the gate sets.</param>
    /// <param name="output">The output writer, told about an overlay file the record leaves out.</param>
    /// <returns>The set names in evaluation order.</returns>
    /// <remarks>
    ///     The record takes the data sets first and the overlays after them, so the lines of the data sets in the record
    ///     files keep their place whether or not the overlays exist; an overlay whose file is absent is left out.
    /// </remarks>
    private static List<string> SelectSets(EvaluateOptions options, bool wantRecord, string root, EvaluationSettings settings, TextWriter output)
    {
        if (wantRecord)
        {
            var record = new List<string>(HeteronymEvaluator.ReportSets);
            foreach (var overlay in EvaluationOverlay.Sets)
            {
                if (File.Exists(Path.Combine(root, EvaluationOverlay.FileOf(overlay))))
                {
                    record.Add(overlay);
                }
                else if (options.Gate && IsGated(settings, overlay))
                {
                    throw new InvalidDataException($"the gate set {overlay} has no file {EvaluationOverlay.FileOf(overlay)} in the data folder");
                }
                else
                {
                    output.WriteLine($"evaluate: overlay {overlay}: {EvaluationOverlay.FileOf(overlay)} is not in the data folder; not evaluated");
                }
            }

            return record;
        }

        if (options.Gate)
        {
            // The gate's scored sets, holdouts and overlays alike, each of which must have its file
            foreach (var set in settings.GateThresholds.Select(static threshold => threshold.Set))
            {
                var file = EvaluationOverlay.IsOverlay(set) ? EvaluationOverlay.FileOf(set) : HeteronymEvaluator.SetFiles[set];
                if (!File.Exists(Path.Combine(root, file)))
                {
                    throw new InvalidDataException($"the gate set {set} has no file {file} in the data folder");
                }
            }

            return settings.GateThresholds.Select(static threshold => threshold.Set).ToList();
        }

        return options.Sets.Count > 0 ? options.Sets.Distinct().ToList() : ["dev"];
    }

    /// <summary>
    ///     Prints the evaluation of one set.
    /// </summary>
    /// <param name="set">The evaluation.</param>
    /// <param name="output">The output writer.</param>
    private static void Print(SetEvaluation set, TextWriter output)
    {
        string Percent(int correct) => EvaluationRecord.FormatPercent(HeteronymEvaluator.RoundBasisPoints(correct, set.Rows));
        output.WriteLine($"evaluate: set {set.Set}: {set.Rows} rows, {set.Aligned} aligned, {set.SingleCandidate} single-candidate, {set.Covered} covered");
        output.WriteLine($"evaluate:   model accuracy        {Percent(set.Correct)} ({set.Correct}/{set.Rows})");
        output.WriteLine($"evaluate:   own-UPOS baseline     {Percent(set.UposBaselineCorrect)} ({set.UposBaselineCorrect}/{set.Rows})");
        output.WriteLine($"evaluate:   majority baseline     {Percent(set.MajorityBaselineCorrect)} ({set.MajorityBaselineCorrect}/{set.Rows})");
        output.WriteLine($"evaluate:   first-candidate       {Percent(set.FirstBaselineCorrect)} ({set.FirstBaselineCorrect}/{set.Rows})");
        var interval = set.Interval;
        output.WriteLine($"evaluate:   improvement over own-UPOS {EvaluationRecord.FormatPercent(interval.DifferenceBasisPoints, signed: true)}, interval [{EvaluationRecord.FormatPercent(interval.LowerBasisPoints, signed: true)}, {EvaluationRecord.FormatPercent(interval.UpperBasisPoints, signed: true)}] over {interval.Clusters} clusters (lower bound above zero: {(interval.LowerIsPositive ? "yes" : "no")})");
        output.WriteLine($"evaluate:   parity: {set.Parity.Compared} compared, {set.Parity.Mismatched} mismatched, {set.Parity.Suppressed} suppressed");
        foreach (var source in set.BySource)
        {
            output.WriteLine($"evaluate:   source {source.Name}: {source.Correct}/{source.Rows} ({EvaluationRecord.FormatPercent(HeteronymEvaluator.RoundBasisPoints(source.Correct, source.Rows))}), own-UPOS {source.BaselineCorrect}");
        }

        foreach (var reading in set.ByReading.Where(static r => r.Rows >= WorstListMinimumRows).Take(WorstListLength))
        {
            output.WriteLine($"evaluate:   worst reading {reading.Name}: {reading.Correct}/{reading.Rows} ({EvaluationRecord.FormatPercent(HeteronymEvaluator.RoundBasisPoints(reading.Correct, reading.Rows))}), own-UPOS {reading.BaselineCorrect}");
        }

        foreach (var bucket in set.ByConfidence)
        {
            output.WriteLine($"evaluate:   confidence {bucket.Name}: {bucket.Correct}/{bucket.Rows}");
        }
    }

    /// <summary>
    ///     Prints the slices of an overlay with and without the curated cue priors, and the verified cue-unsolvable rows.
    /// </summary>
    /// <param name="overlay">The overlay evaluation.</param>
    /// <param name="output">The output writer.</param>
    private static void PrintOverlay(OverlayEvaluation overlay, TextWriter output)
    {
        static string Interval(BootstrapInterval interval, bool signed) =>
            $"[{EvaluationRecord.FormatPercent(interval.LowerBasisPoints, signed)}, {EvaluationRecord.FormatPercent(interval.UpperBasisPoints, signed)}]";

        var set = overlay.Shipped.Set;
        if (overlay.CueUnsolvableRows > 0)
        {
            output.WriteLine($"evaluate:   cue-unsolvable check: {overlay.CueUnsolvableRows} rows; on every one no curated cue test fires and the shipped reading equals the model-only reading");
        }

        foreach (var slice in overlay.Slices)
        {
            output.WriteLine(
                $"evaluate:   {set} slice {slice.Name}: {slice.Rows} rows, {slice.ShippedAccuracy.Clusters} clusters; "
                + $"with cues {slice.ShippedCorrect}/{slice.Rows} {EvaluationRecord.FormatPercent(slice.ShippedAccuracy.DifferenceBasisPoints)} {Interval(slice.ShippedAccuracy, false)}; "
                + $"model only {slice.ModelOnlyCorrect}/{slice.Rows} {EvaluationRecord.FormatPercent(slice.ModelOnlyAccuracy.DifferenceBasisPoints)} {Interval(slice.ModelOnlyAccuracy, false)}; "
                + $"cue effect {EvaluationRecord.FormatPercent(slice.CueEffect.DifferenceBasisPoints, signed: true)} {Interval(slice.CueEffect, true)}; "
                + $"cue fired {slice.CueFired}, changed {slice.Changed}");
        }
    }

    /// <summary>
    ///     Prints the statistical gate decision per scored set and the flip report of the model under test against the
    ///     committed record's current readings.
    /// </summary>
    /// <param name="report">The evaluation with the gate sets.</param>
    /// <param name="committed">The committed gate state of the record folder, or null when there is none.</param>
    /// <param name="output">The output writer.</param>
    /// <returns>0 when the gate passes, otherwise 1.</returns>
    /// <exception cref="InvalidDataException">A gate set was not evaluated.</exception>
    private static int PrintGate(EvaluationReport report, CommittedGate? committed, TextWriter output)
    {
        var settings = report.Evaluation;
        var verdict = HeteronymEvaluator.DecideGate(report.Sets, settings);
        foreach (var set in verdict.Sets)
        {
            output.WriteLine(
                $"evaluate: GATE {set.Set}: {set.Correct}/{set.Rows} {EvaluationRecord.FormatPercent(HeteronymEvaluator.RoundBasisPoints(set.Correct, set.Rows))}, "
                + $"{settings.ConfidencePercent}% interval [{EvaluationRecord.FormatPercent(set.Accuracy.LowerBasisPoints)}, {EvaluationRecord.FormatPercent(set.Accuracy.UpperBasisPoints)}] over {set.Accuracy.Clusters} clusters; "
                + $"threshold {EvaluationRecord.FormatPercent(set.ThresholdBasisPoints)}: {(set.Passed ? "ok" : "BELOW")}");
        }

        // The flips of the model under test against the committed current readings
        if (committed is null)
        {
            output.WriteLine("evaluate: FLIPS: no committed gate rows to compare with");
        }
        else
        {
            foreach (var set in verdict.Sets.Select(static set => set.Set))
            {
                var evaluation = report.Sets.First(evaluation => evaluation.Set == set);
                var fixedCount = 0;
                var brokenCount = 0;
                foreach (var row in (evaluation.RowReadings ?? []).OrderBy(static row => row.Id, StringComparer.Ordinal))
                {
                    var previous = committed.Rows.TryGetValue((set, row.Id), out var old) ? old.Current : "-";
                    var change = HeteronymEvaluator.ClassifyFlip(row.Gold, previous, row.Emitted);
                    if (change is null)
                    {
                        continue;
                    }

                    fixedCount += change == "fixed" ? 1 : 0;
                    brokenCount += change == "broken" ? 1 : 0;
                    output.WriteLine($"evaluate: FLIP {set} {row.Id} {row.Gold} {previous}->{row.Emitted} {change}");
                }

                output.WriteLine($"evaluate: FLIPS {set}: fixed {fixedCount}, broken {brokenCount}");
            }
        }

        output.WriteLine($"evaluate: GATE: {(verdict.Passed ? "PASS" : "FAIL")}");
        return verdict.Passed ? 0 : 1;
    }

    /// <summary>
    ///     Writes a usage error.
    /// </summary>
    /// <param name="error">The error writer.</param>
    /// <param name="message">The message.</param>
    /// <returns>The usage-error exit code, 2.</returns>
    private static int UsageError(TextWriter error, string message)
    {
        error.WriteLine($"evaluate: error: {message}");
        error.WriteLine("Run 'evaluate --help' for usage.");
        return 2;
    }
}
