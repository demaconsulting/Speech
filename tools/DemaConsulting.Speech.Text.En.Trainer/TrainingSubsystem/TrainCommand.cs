using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.TrainingDataSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The <c>train</c> command: trains the heteronym model from the training data and the frozen concept prior, and with
///     <c>--check</c> verifies that the committed model and its record are what retraining produces.
/// </summary>
/// <remarks>
///     <para>
///     <b>Train.</b> Reads only the training and development data, the inventory and the concept prior file
///     (<c>concept-prior.tsv</c>, written by <c>train-prior</c>), fits every headword group with the pinned recipe
///     (<see cref="FitSettings.Default"/>) and writes the model file (Deflate-compressed) and the training record
///     (<c>training.json</c>). Nothing is selected from the data: the fit is exact and deterministic. Without <c>--model-dir</c>
///     the committed locations are written; the experiment inputs, the overrides of the recipe (<see cref="FitOverrides"/>) and a
///     prior file other than the committed one (<c>--prior</c>), require <c>--model-dir</c>, so an experiment can never overwrite the
///     committed files (the one rule of <see cref="RunScope"/>, shared by every trainer command). The prior carries its own provenance
///     (its recipe, its data hash and its held-out-lemma cross-validation, written by <c>train-prior</c>): <c>train</c> refuses a recipe
///     that differs from it, with or without an existing record, and copies it into the record without recomputing it, so rows added
///     after the prior was fitted change the record's <c>inputs.dataSha256</c> and not its prior block.
///     </para>
///     <para>
///     <b>Check.</b> Retrains with the recipe in the committed record and compares everything that could make the committed
///     model stale: the recipe against the code's, the inputs (data, feature stream, tagger, the feature-set, model format,
///     inventory and trainer versions, the concept catalog and the
///     prior file), the prior block of the record, the image hash and the other results recorded, the committed model file itself as
///     an uncompressed image (the compressed bytes depend on the runtime's Deflate implementation and are never compared), and the
///     record's evaluation and gate settings against the code's. Every difference is named. The prior file is verified by its hash
///     and never refitted: it is frozen; the record's prior block must equal what the prior file says about itself, and the prior's
///     cross-validation is recomputed only when the data and versions are those it was fitted from.
///     </para>
///     <para>
///     Exit codes: <c>0</c> success (or a current model), <c>1</c> a stale or missing committed model, record or prior,
///     <c>2</c> a usage or I/O error or a data error. The command is a pure function of its arguments, writers and
///     directories, so tests run it in memory.
///     </para>
/// </remarks>
internal static class TrainCommand
{
    /// <summary>The name of the command as typed on the command line.</summary>
    public const string Name = "train";

    /// <summary>The file name of the model in a model directory.</summary>
    public const string ModelFileName = "heteronyms.bin";

    /// <summary>The file name of the record in a model directory.</summary>
    public const string RecordFileName = "training.json";

    /// <summary>The file name of the frozen concept prior, a trainer input, in a model directory.</summary>
    public const string PriorFileName = "concept-prior.tsv";

    /// <summary>
    ///     The size budget of the compressed model in bytes (1,000,000): the one number the budget is stated by. It leaves room for
    ///     months of added training rows (about 15 to 30 bytes a row) over a model of about 350 KB, and for a model without the
    ///     shared concept prior (about 490 KB); inflating and parsing a model of that size takes a few milliseconds and its
    ///     image is about twice its compressed size in memory. <c>train</c> refuses to write a larger model.
    /// </summary>
    public const long ModelSizeBudgetBytes = 1_000_000;

    /// <summary>The usage text.</summary>
    public const string Usage = """
        Usage: train [options]
               train --check [options]

        Trains the heteronym model from train.tsv, dev.tsv and the frozen concept prior (the holdout sets are never read),
        or with --check verifies that the committed model and training record are what retraining produces.

        Options:
          --data <dir>            The data folder (default: data/text-en, searched upward from the current directory).
          --model-dir <dir>       The folder of heteronyms.bin, training.json and concept-prior.tsv (default: the
                                  committed locations; the prior is in tools/DemaConsulting.Speech.Text.En.Trainer).
          --prior <file>          The concept prior file (default: concept-prior.tsv next to the record). A prior other than
                                  the committed one is an experiment input and requires --model-dir.
          --check                 Verify instead of write; exit 1 when the model, record or prior is stale.
          --help                  Shows this text.

        Experiment overrides of the fit recipe (each as '--name value', '--name=value' or 'name=value'; the numbers are
        use the invariant culture):
          --scale <n>             The fixed-point scale of the stored weights.
          --prune <n>             Drop stored weights of magnitude at most n.
          --natural-weight <n>    Count each natural row n times in the fit.
          --max-iterations <n>    The most solver iterations per headword group.
          --tolerance <x>         The gradient tolerance of the solver.
          --lambda-lexical <x>    The regularization of the lexical features.
          --lambda-structure <x>  The regularization of the structure and part-of-speech features.
          --lambda-concept <x>    The regularization of the concept features of a headword.
          --lambda-bias <x>       The regularization of the per-word bias.

        Experiment overrides require --model-dir and cannot be combined with --check. The prior is fitted by
        'train-prior' (see 'train-prior --help'); --scale, --prune and --natural-weight must be the ones it was fitted
        with (its file records them), so run 'train-prior' with them first; the temperature is pinned and has no override.
        A run that would write some of the committed files and not all of them (for example --model-dir set to the committed
        trainer folder) is refused.
        Exit codes: 0 = trained or current, 1 = stale, 2 = usage, I/O or data error (also a refused experiment).
        """;

    /// <summary>
    ///     Runs the command.
    /// </summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="output">Receives progress and results.</param>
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

            var locations = Locations(options.Common, root, currentDirectory);
            return options.Common.Verify
                ? Check(root, locations, output)
                : TrainAndWrite(options, root, locations, output);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return UsageError(error, exception.Message);
        }
    }

    /// <summary>
    ///     The files a command reads and writes.
    /// </summary>
    /// <param name="Model">The model file.</param>
    /// <param name="Record">The record file.</param>
    /// <param name="Prior">The concept prior file.</param>
    internal sealed record FileLocations(string Model, string Record, string Prior);

    /// <summary>
    ///     The options the fit commands share.
    /// </summary>
    /// <param name="Data">The data folder, or null to discover it.</param>
    /// <param name="ModelDirectory">The model directory, or null for the committed locations.</param>
    /// <param name="Prior">The concept prior file, or null for the default location.</param>
    /// <param name="Verify">Whether to verify instead of write.</param>
    /// <param name="Overrides">The experiment overrides of the recipe by option name, as text; empty for none.</param>
    /// <param name="ShowHelp">Whether usage was requested.</param>
    internal sealed record FitCommandOptions(string? Data, string? ModelDirectory, string? Prior, bool Verify, IReadOnlyDictionary<string, string> Overrides, bool ShowHelp);

    /// <summary>
    ///     The parsed command line of <c>train</c>.
    /// </summary>
    /// <param name="Common">The shared options.</param>
    internal sealed record TrainOptions(FitCommandOptions Common)
    {
        /// <summary>Gets the data folder, or null to discover it.</summary>
        public string? Data => Common.Data;

        /// <summary>Gets a value indicating whether usage was requested.</summary>
        public bool ShowHelp => Common.ShowHelp;
    }

    /// <summary>
    ///     Parses the arguments of <c>train</c>.
    /// </summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="parseError">The problem when parsing failed.</param>
    /// <returns>The options, or null when the arguments are invalid.</returns>
    internal static TrainOptions? TryParse(IReadOnlyList<string> args, out string? parseError)
    {
        var common = TryParseFit(args, "train", allowCheck: true, static name => name != "--lambda-prior", out parseError);
        return common is null ? null : new TrainOptions(common);
    }

    /// <summary>
    ///     Parses the options the fit commands share: the data folder, the model folder, the prior file, the check flag, help and the
    ///     recipe overrides.
    /// </summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="command">The command name, for messages.</param>
    /// <param name="allowCheck">Whether <c>--check</c> is accepted.</param>
    /// <param name="allowsOverride">Tells whether the command accepts an override by its option name.</param>
    /// <param name="parseError">The problem when parsing failed.</param>
    /// <returns>The options, or null when the arguments are invalid.</returns>
    internal static FitCommandOptions? TryParseFit(IReadOnlyList<string> args, string command, bool allowCheck, Func<string, bool> allowsOverride, out string? parseError)
    {
        parseError = null;
        string? data = null;
        string? modelDirectory = null;
        string? prior = null;
        var check = false;
        var help = false;
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal);

        var position = 0;
        while (position < args.Count)
        {
            var token = args[position++];

            // '--name=value' and the bare 'name=value' are split here; '--name value' takes the next argument below.
            var dashed = token.StartsWith("--", StringComparison.Ordinal);
            var separator = token.IndexOf('=');
            var name = token;
            string? inline = null;
            if (separator > 0 && (dashed || !token.StartsWith('-')))
            {
                name = (dashed ? string.Empty : "--") + token[..separator];
                inline = token[(separator + 1)..];
            }

            switch (name)
            {
                case "--help" or "-h" or "-?":
                    help = true;
                    break;
                case "--check" when allowCheck:
                    check = true;
                    break;
                case "--data" or "--model-dir" or "--prior":
                    var path = inline ?? (position < args.Count ? args[position++] : null);
                    if (string.IsNullOrEmpty(path))
                    {
                        parseError = $"option {name} needs a value";
                        return null;
                    }

                    if (name == "--data")
                    {
                        data = path;
                    }
                    else if (name == "--model-dir")
                    {
                        modelDirectory = path;
                    }
                    else
                    {
                        prior = path;
                    }

                    break;
                default:
                    if (!FitOverrides.IsOverride(name) || !allowsOverride(name))
                    {
                        parseError = $"unknown option '{token}'";
                        return null;
                    }

                    var value = inline ?? (position < args.Count ? args[position++] : null);
                    if (string.IsNullOrEmpty(value))
                    {
                        parseError = $"option {name} needs a value";
                        return null;
                    }

                    if (FitOverrides.Check(name, value) is { } problem)
                    {
                        parseError = problem;
                        return null;
                    }

                    overrides[name] = value;
                    break;
            }
        }

        if (!help && overrides.Count > 0 && (modelDirectory is null || check))
        {
            parseError = "experiment options need --model-dir and cannot be combined with --check";
            return null;
        }

        return new FitCommandOptions(data, modelDirectory, prior, check, overrides, help);
    }

    /// <summary>
    ///     Resolves the model, record and prior paths.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="dataRoot">The data folder.</param>
    /// <param name="currentDirectory">The current directory.</param>
    /// <param name="command">The command name for the message of a refusal.</param>
    /// <returns>The model file path, the record file path and the prior file path.</returns>
    /// <exception cref="InvalidDataException">There is no <c>--model-dir</c> and the data folder is not a repository's <c>data/text-en</c>, so there are no committed locations to derive.</exception>
    internal static FileLocations Locations(FitCommandOptions options, string dataRoot, string currentDirectory, string command = Name)
    {
        ArgumentNullException.ThrowIfNull(options);
        var explicitPrior = options.Prior is null ? null : Path.GetFullPath(options.Prior, currentDirectory);
        if (options.ModelDirectory is not null)
        {
            var directory = Path.GetFullPath(options.ModelDirectory, currentDirectory);
            return new FileLocations(
                Path.Combine(directory, ModelFileName),
                Path.Combine(directory, RecordFileName),
                explicitPrior ?? Path.Combine(directory, PriorFileName));
        }

        // The committed locations, relative to the repository that holds data/text-en.
        var committed = CommittedArtifacts.Of(dataRoot);
        committed.RequireLayout(command, "--model-dir <dir>");
        return new FileLocations(committed.Model, committed.Record, explicitPrior ?? committed.Prior);
    }

    /// <summary>
    ///     Loads the concept prior a fit takes as its input.
    /// </summary>
    /// <param name="path">The prior file.</param>
    /// <returns>The prior, fitted with the embedded concept catalog, with its provenance.</returns>
    /// <exception cref="InvalidDataException">The file is missing (the message says to run <c>train-prior</c>) or is not a prior of the embedded catalog.</exception>
    internal static ConceptPrior LoadPrior(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"the concept prior file {path} was not found; run 'train-prior' to fit it");
        }

        return ConceptPrior.Load(path, ConceptCatalog.Embedded);
    }

    /// <summary>
    ///     Decides whether a fit command may write what it is about to write, with the one rule every trainer command shares
    ///     (<see cref="RunScope"/>).
    /// </summary>
    /// <param name="command">The command name.</param>
    /// <param name="options">The options.</param>
    /// <param name="dataRoot">The data folder.</param>
    /// <param name="locations">The files the command reads and writes.</param>
    /// <param name="prior">Whether the prior file is an input of the command (<c>train</c>: an experiment input when it is not the committed prior) or an output (<c>train-prior</c>: the file the run writes, which must not alias another artifact).</param>
    /// <param name="writes">The kinds of the other files the command writes, whose paths are taken from <paramref name="locations"/> (the prior of <c>train-prior</c> is added from <paramref name="locations"/>).</param>
    /// <exception cref="InvalidDataException">The run is an experiment that would write a committed artifact, or would write some of them only, or names a destination the destination rule refuses (inside the repository and not the committed one), or names a prior output that is another artifact.</exception>
    internal static void AuthorizeFit(string command, FitCommandOptions options, string dataRoot, FileLocations locations, PriorUse prior, params Destination[] writes)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(locations);
        var committed = CommittedArtifacts.Of(dataRoot);
        var scope = new RunScope(command, committed);
        foreach (var kind in writes)
        {
            scope.Writes(kind, kind == Destination.Model ? locations.Model : locations.Record);
        }

        scope.Input($"the recipe override {string.Join(" ", options.Overrides.Keys.Order(StringComparer.Ordinal))}", options.Overrides.Count == 0);
        if (prior == PriorUse.Input)
        {
            scope.PriorInput($"--prior {locations.Prior}", locations.Prior);
        }
        else
        {
            scope.PriorOutput(locations.Prior, options.Prior is not null, options.ModelDirectory is not null, locations.Model, locations.Record);
        }

        scope.Authorize();
    }

    /// <summary>
    ///     Checks that a compressed model is within <see cref="ModelSizeBudgetBytes"/>.
    /// </summary>
    /// <param name="compressedBytes">The size of the compressed model in bytes.</param>
    /// <exception cref="InvalidDataException">The model is larger than the budget.</exception>
    internal static void CheckSizeBudget(long compressedBytes)
    {
        if (compressedBytes > ModelSizeBudgetBytes)
        {
            throw new InvalidDataException($"the compressed model is {compressedBytes} bytes, over the size budget of {ModelSizeBudgetBytes} bytes; nothing was written");
        }
    }

    /// <summary>
    ///     Reads a training record if the file holds a valid one of this schema.
    /// </summary>
    /// <param name="path">The record file.</param>
    /// <returns>The record, or null when the file is missing or not a valid record.</returns>
    internal static TrainingRecord? TryReadRecord(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return TrainingRecord.Load(path);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Trains and writes the model and record.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="root">The data folder.</param>
    /// <param name="locations">The files.</param>
    /// <param name="output">The output writer.</param>
    /// <returns>The exit code, 0.</returns>
    private static int TrainAndWrite(TrainOptions options, string root, FileLocations locations, TextWriter output)
    {
        var settings = FitOverrides.Apply(FitSettings.Default, options.Common.Overrides);

        // One rule for every command: an experiment (an override, another prior) never writes a committed artifact, and a run that
        // writes one writes all of its committed counterparts; refused before anything is read or fitted.
        AuthorizeFit(Name, options.Common, root, locations, PriorUse.Input, Destination.Model, Destination.Record);

        // The evaluation and gate settings are the code's; a threshold changes only by a reviewed change of the code,
        // and the check reports a record whose settings differ from them.
        var evaluation = EvaluationSettings.Default;
        var prior = LoadPrior(locations.Prior);

        // The prior says what it was fitted with. Train never refits it, so a recipe that differs from that would give headwords
        // that were fitted with other settings than the prior they sit on (and a record that claimed otherwise): refuse before
        // anything is fitted or written, with or without an existing record, in a fresh model folder as well.
        prior.Provenance!.RequireFittedWith(settings);

        var stopwatch = Stopwatch.StartNew();
        var corpus = TrainingCorpus.Load(root);
        var loaded = stopwatch.Elapsed;
        output.WriteLine($"train: data folder {root}");
        output.WriteLine($"train: {corpus.Train.Count} training rows, {corpus.Dev.Count} development rows prepared in {loaded.TotalSeconds:F1} s");
        output.WriteLine($"train: concept prior {locations.Prior}: {prior.Count} weights, sha256 {prior.Sha256}");
        output.WriteLine($"train: the prior was fitted on data {prior.Provenance.DataSha256}; the headwords are fitted on data {corpus.DataSha256}");
        output.WriteLine($"train: recipe {Describe(settings)}");

        stopwatch.Restart();
        var trained = ModelSelection.Train(corpus, settings, prior);
        var elapsed = stopwatch.Elapsed;

        // A model over the size budget is a data or recipe problem to fix, not a file to write.
        CheckSizeBudget(trained.CompressedImage.Length);

        // The prior block is a copy of what the prior file says about itself: it is never recomputed here, so a change of the data
        // changes the headwords' data hash (inputs.dataSha256) and leaves the statement about the frozen prior as it was.
        var record = new TrainingRecord(settings, evaluation, prior.ToRecord(), trained.Inputs, trained.Result);
        Directory.CreateDirectory(Path.GetDirectoryName(locations.Model)!);
        Directory.CreateDirectory(Path.GetDirectoryName(locations.Record)!);
        File.WriteAllBytes(locations.Model, trained.CompressedImage);
        File.WriteAllText(locations.Record, record.ToJson(), new System.Text.UTF8Encoding(false));

        var result = trained.Result;
        output.WriteLine($"train: dev natural {result.DevNaturalCorrect}/{result.DevNaturalRows}, dev all {result.DevAllCorrect}/{result.DevAllRows}");
        output.WriteLine($"train: {result.GroupCount} headword groups fitted ({result.UnconvergedGroups} not converged), slowest {result.SlowestGroup} with {result.MaxGroupIterations} iterations, {result.PriorWeightCount} prior weights");
        output.WriteLine($"train: temperature {result.Temperature.ToString("R", CultureInfo.InvariantCulture)} (step {settings.TemperatureStep}, divisor {settings.TemperatureDivisor})");
        output.WriteLine($"train: {result.WeightCount} weights, model {trained.CompressedImage.Length} bytes compressed, {result.ImageBytes} bytes uncompressed");
        output.WriteLine($"train: image sha256 {result.ImageSha256}");
        output.WriteLine($"train: training took {elapsed.TotalSeconds:F1} s");
        output.WriteLine($"train: wrote {locations.Model} and {locations.Record}");
        return 0;
    }

    /// <summary>
    ///     Retrains and compares with the committed model, record and prior.
    /// </summary>
    /// <param name="root">The data folder.</param>
    /// <param name="locations">The committed files.</param>
    /// <param name="output">The output writer.</param>
    /// <returns>The exit code: 0 when current, 1 when stale.</returns>
    private static int Check(string root, FileLocations locations, TextWriter output)
    {
        var stale = new List<string>();
        if (!File.Exists(locations.Record))
        {
            output.WriteLine($"train: --check: STALE: the training record {locations.Record} is missing");
            return 1;
        }

        TrainingRecord record;
        try
        {
            record = TrainingRecord.Load(locations.Record);
        }
        catch (InvalidDataException exception)
        {
            output.WriteLine($"train: --check: STALE: {exception.Message}");
            return 1;
        }

        // Without a usable prior nothing can be retrained: the prior is an input of every fit.
        ConceptPrior prior;
        try
        {
            prior = LoadPrior(locations.Prior);
        }
        catch (InvalidDataException exception)
        {
            output.WriteLine($"train: --check: STALE: the concept prior is not usable: {exception.Message}");
            output.WriteLine("train: --check: FAILED (1 differences)");
            return 1;
        }

        // The recipe in the record must be the code's; the retraining uses the record's, so a difference shows up in the weights too.
        if (record.Training != FitSettings.Default)
        {
            stale.Add("the record's training settings differ from the recipe in the code (retrain to rewrite the record)");
        }

        // The headwords and the prior they sit on are one recipe: the prior's own provenance must agree with the record's recipe.
        try
        {
            prior.Provenance!.RequireFittedWith(record.Training);
        }
        catch (InvalidDataException exception)
        {
            stale.Add(exception.Message);
        }

        // Retrain with the committed settings and compare every input and every result.
        var corpus = TrainingCorpus.Load(root);
        TrainedModel fresh;
        try
        {
            fresh = ModelSelection.Train(corpus, record.Training, prior);
        }
        catch (InvalidDataException exception)
        {
            // The recorded recipe cannot be applied to the prior or the data (for example another scale than the prior was stored with).
            stale.Add($"the record's recipe cannot be retrained with the current prior and data: {exception.Message}");
            foreach (var reason in stale)
            {
                output.WriteLine($"train: --check: STALE: {reason}");
            }

            output.WriteLine($"train: --check: FAILED ({stale.Count} differences)");
            return 1;
        }

        CompareInputs(record.Inputs, fresh.Inputs, stale);
        ComparePrior(record, prior, corpus, stale, output);
        CompareResult(record.Result, fresh.Result, stale);
        if (!record.Evaluation.SameValues(EvaluationSettings.Default))
        {
            stale.Add("the record's evaluation and gate settings differ from the code's (retrain to rewrite the record)");
        }

        // The committed model, as an uncompressed image, must equal the retrained one.
        if (!File.Exists(locations.Model))
        {
            stale.Add($"the model file {locations.Model} is missing");
        }
        else
        {
            try
            {
                var committed = HeteronymModelWriter.ToUncompressedImage(File.ReadAllBytes(locations.Model));

                // The format version in the model's own header (little-endian 16 bits at offset 4) must be the recorded one too, so
                // a model and a record that name different formats are stale even before the weights are compared.
                var headerFormat = BinaryPrimitives.ReadUInt16LittleEndian(committed.AsSpan(4));
                if (headerFormat != record.Inputs.ModelFormatVersion)
                {
                    stale.Add($"the committed model file's header declares binary format version {headerFormat}, but the record says {record.Inputs.ModelFormatVersion}");
                }
                if (!committed.AsSpan().SequenceEqual(fresh.UncompressedImage))
                {
                    stale.Add("the committed model file differs from the retrained model (weights differ)");
                }
            }
            catch (InvalidDataException exception)
            {
                stale.Add($"the committed model file is not a valid model: {exception.Message}");
            }
        }

        foreach (var reason in stale)
        {
            output.WriteLine($"train: --check: STALE: {reason}");
        }

        output.WriteLine(stale.Count == 0
            ? "train: --check: OK (the committed model and record are what retraining produces)"
            : $"train: --check: FAILED ({stale.Count} differences)");
        return stale.Count == 0 ? 0 : 1;
    }

    /// <summary>
    ///     Names every difference between the recorded inputs and the current ones.
    /// </summary>
    /// <param name="recorded">The recorded inputs.</param>
    /// <param name="current">The current inputs.</param>
    /// <param name="stale">Receives a message per difference.</param>
    private static void CompareInputs(TrainingInputs recorded, TrainingInputs current, List<string> stale)
    {
        if (recorded.DataSha256 != current.DataSha256)
        {
            stale.Add("the training data changed (dataSha256 differs)");
        }

        if (recorded.TaggerVersion != current.TaggerVersion)
        {
            stale.Add($"the part-of-speech tagger changed (recorded {recorded.TaggerVersion}, now {current.TaggerVersion})");
        }

        if (recorded.ConceptsVersion != current.ConceptsVersion || !string.Equals(recorded.ConceptsSha256, current.ConceptsSha256, StringComparison.Ordinal))
        {
            stale.Add("the concept catalog changed (conceptsVersion or conceptsSha256 differs from the embedded tables)");
        }

        if (!string.Equals(recorded.ConceptPriorSha256, current.ConceptPriorSha256, StringComparison.Ordinal))
        {
            stale.Add("the concept prior changed (conceptPriorSha256 differs from the file)");
        }

        if (recorded.FeatureSetVersion != current.FeatureSetVersion || recorded.InventoryVersion != current.InventoryVersion || recorded.TrainerVersion != current.TrainerVersion)
        {
            stale.Add("the feature set, inventory or trainer version changed");
        }

        if (recorded.ModelFormatVersion != current.ModelFormatVersion)
        {
            stale.Add($"the model binary format changed (recorded version {recorded.ModelFormatVersion}, this build writes {current.ModelFormatVersion}; retrain to rewrite the model and the record)");
        }

        if (recorded.FeaturesSha256 != current.FeaturesSha256)
        {
            stale.Add("the feature stream changed (featuresSha256 differs: the tagger, the concepts or the feature extractor drifted)");
        }

        var recordedCounts = (recorded.TrainRows, recorded.TrainUsed, recorded.TrainSkippedUnaligned, recorded.TrainSkippedSingleCandidate, recorded.DevRows, recorded.DevUsed, recorded.DevSkippedUnaligned, recorded.DevSkippedSingleCandidate);
        var currentCounts = (current.TrainRows, current.TrainUsed, current.TrainSkippedUnaligned, current.TrainSkippedSingleCandidate, current.DevRows, current.DevUsed, current.DevSkippedUnaligned, current.DevSkippedSingleCandidate);
        if (recordedCounts != currentCounts)
        {
            stale.Add("the recorded row counts differ from the current ones");
        }
    }

    /// <summary>
    ///     Names every difference between the record's prior block and the prior file.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="prior">The prior file as loaded.</param>
    /// <param name="corpus">The corpus the check retrains from.</param>
    /// <param name="stale">Receives a message per difference.</param>
    /// <param name="output">Receives the note that the prior's evidence is not recomputed, when it cannot be.</param>
    /// <remarks>
    ///     The prior file is frozen: it is verified by its hash and never refitted, and the record's prior block must be exactly what
    ///     the file says about itself (<see cref="ConceptPrior.ToRecord"/>), field by field: nothing in it is recomputed from the
    ///     current data or relabeled by <c>train</c>. The prior's cross-validation is evidence about the data it was fitted on; it is
    ///     recomputed and compared only when the current data and versions are those the prior was fitted from
    ///     (<see cref="PriorProvenance.IsReproducibleFrom"/>, five folds, a few seconds). After rows were added the prior is simply
    ///     older than the data, which is the normal state: the check says so and does not call it stale.
    /// </remarks>
    private static void ComparePrior(TrainingRecord record, ConceptPrior prior, TrainingCorpus corpus, List<string> stale, TextWriter output)
    {
        var expected = prior.ToRecord();
        var recorded = record.Prior;
        var differences = new List<string>();
        if (!string.Equals(recorded.Sha256, expected.Sha256, StringComparison.Ordinal))
        {
            differences.Add("sha256");
        }

        if (recorded.WeightCount != expected.WeightCount)
        {
            differences.Add("weightCount");
        }

        if (recorded.Scale != expected.Scale)
        {
            differences.Add("scale");
        }

        if (BitConverter.SingleToInt32Bits(recorded.Temperature) != BitConverter.SingleToInt32Bits(expected.Temperature))
        {
            differences.Add("temperature");
        }

        var (have, want) = (recorded.Provenance, expected.Provenance);
        AddDifference(differences, "conceptsVersion", have.ConceptsVersion != want.ConceptsVersion);
        AddDifference(differences, "taggerVersion", !string.Equals(have.TaggerVersion, want.TaggerVersion, StringComparison.Ordinal));
        AddDifference(differences, "featureSetVersion", have.FeatureSetVersion != want.FeatureSetVersion);
        AddDifference(differences, "trainerVersion", have.TrainerVersion != want.TrainerVersion);
        AddDifference(differences, "lambda", BitConverter.DoubleToInt64Bits(have.Lambda) != BitConverter.DoubleToInt64Bits(want.Lambda));
        AddDifference(differences, "pruneThreshold", have.PruneThreshold != want.PruneThreshold);
        AddDifference(differences, "naturalWeight", have.NaturalWeight != want.NaturalWeight);
        AddDifference(differences, "dataSha256", !string.Equals(have.DataSha256, want.DataSha256, StringComparison.Ordinal));
        AddDifference(differences, "lemmaCvCorrect", have.LemmaCvCorrect != want.LemmaCvCorrect);
        AddDifference(differences, "lemmaCvRows", have.LemmaCvRows != want.LemmaCvRows);
        AddDifference(differences, "lemmaCvBp", have.LemmaCvBasisPoints != want.LemmaCvBasisPoints);
        if (differences.Count > 0)
        {
            stale.Add(
                $"the record's prior block differs from the concept prior file in {string.Join(", ", differences)}: the block is a copy of what the prior file says about itself "
                + "(run train to copy it, or train-prior to fit the prior again)");
        }

        // The evidence of the prior can be recomputed only from the data it was fitted on.
        var provenance = prior.Provenance!;
        if (!provenance.IsReproducibleFrom(corpus))
        {
            output.WriteLine(
                $"train: --check: note: the frozen prior was fitted on data {provenance.DataSha256}, the data now is {corpus.DataSha256} (or a version changed); "
                + "the prior is verified by its hash, and its recorded evidence is not recomputed");
            return;
        }

        // The cross-validation is a deterministic function of the data, the recipe and whether the layer is empty.
        PriorCrossValidation validation;
        try
        {
            validation = ConceptPriorTrainer.CrossValidate(corpus, record.Training, empty: prior.Count == 0);
        }
        catch (InvalidDataException exception)
        {
            stale.Add($"the prior's held-out-lemma cross-validation cannot be recomputed with the record's recipe: {exception.Message}");
            return;
        }

        if (provenance.LemmaCvCorrect != validation.Correct || provenance.LemmaCvRows != validation.Rows || provenance.LemmaCvBasisPoints != validation.BasisPoints)
        {
            stale.Add(
                $"the prior's held-out-lemma cross-validation differs from the recomputed one (recorded {provenance.LemmaCvCorrect}/{provenance.LemmaCvRows} = {provenance.LemmaCvBasisPoints} bp "
                + $"in lemma-cv-correct, lemma-cv-rows and lemma-cv-bp; now {validation.Correct}/{validation.Rows} = {validation.BasisPoints} bp; run train-prior)");
        }
    }

    /// <summary>
    ///     Adds a field name to a list of differences when it differs.
    /// </summary>
    /// <param name="differences">The names so far.</param>
    /// <param name="name">The field name.</param>
    /// <param name="differs">Whether the field differs.</param>
    private static void AddDifference(List<string> differences, string name, bool differs)
    {
        if (differs)
        {
            differences.Add(name);
        }
    }

    /// <summary>
    ///     Names every difference between the recorded result and the retrained one.
    /// </summary>
    /// <param name="recorded">The recorded result.</param>
    /// <param name="current">The retrained result.</param>
    /// <param name="stale">Receives a message per difference.</param>
    private static void CompareResult(TrainingResult recorded, TrainingResult current, List<string> stale)
    {
        if (!string.Equals(recorded.ImageSha256, current.ImageSha256, StringComparison.Ordinal))
        {
            stale.Add("the recorded image hash differs from the retrained model (weights differ)");
        }
        else if (recorded != current)
        {
            stale.Add("the recorded result differs from the retrained one");
        }
    }

    /// <summary>
    ///     Describes a recipe on one line.
    /// </summary>
    /// <param name="settings">The recipe.</param>
    /// <returns>The scale, temperature, pruning, natural weight, regularization and solver limits.</returns>
    internal static string Describe(FitSettings settings)
    {
        var c = CultureInfo.InvariantCulture;
        var lambdas = settings.Lambdas;
        return $"scale {settings.Scale}, temperature {settings.Temperature.ToString("R", c)}, prune {settings.PruneThreshold}, natural weight {settings.NaturalWeight}, "
            + $"lambdas lexical {lambdas.Lexical.ToString("R", c)} structure {lambdas.Structure.ToString("R", c)} concept {lambdas.Concept.ToString("R", c)} bias {lambdas.Bias.ToString("R", c)} prior {lambdas.Prior.ToString("R", c)}, "
            + $"at most {settings.MaxIterations} iterations to tolerance {settings.Tolerance.ToString("R", c)}";
    }

    /// <summary>
    ///     Writes a usage error.
    /// </summary>
    /// <param name="error">The error writer.</param>
    /// <param name="message">The message.</param>
    /// <returns>The usage-error exit code, 2.</returns>
    private static int UsageError(TextWriter error, string message)
    {
        error.WriteLine($"train: error: {message}");
        error.WriteLine("Run 'train --help' for usage.");
        return 2;
    }
}
