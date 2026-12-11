using System.Globalization;
using System.Text;
using System.Text.Json;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The least accuracy the statistical quality gate accepts on one scored set.
/// </summary>
/// <param name="Set">The gate set: one of <see cref="HeteronymEvaluator.GateSets"/>.</param>
/// <param name="MinAccuracyBasisPoints">The least end-to-end accuracy, in basis points (9520 is 95.20%); the set passes when <c>correct × 10,000 ≥ threshold × rows</c>.</param>
internal sealed record GateThreshold(string Set, int MinAccuracyBasisPoints);

/// <summary>
///     The settings of the evaluation and the statistical quality gate.
/// </summary>
/// <param name="Resamples">The number of bootstrap resamples of the clustered intervals.</param>
/// <param name="ConfidencePercent">The confidence level of the bootstrap interval, in percent.</param>
/// <param name="BootstrapSeed">The seed of the bootstrap resampling of the clustered intervals.</param>
/// <param name="MarginRefits">The number of within-headword bootstrap refits of the margin study (<see cref="MarginRefitsMinimum"/> to <see cref="MarginRefitsMaximum"/>).</param>
/// <param name="MarginSeed">The seed the margin study keys its resampling streams with.</param>
/// <param name="GateThresholds">The threshold of every scored gate set, in the ordinal order of the set names.</param>
internal sealed record EvaluationSettings(
    int Resamples,
    int ConfidencePercent,
    ulong BootstrapSeed,
    int MarginRefits,
    ulong MarginSeed,
    IReadOnlyList<GateThreshold> GateThresholds)
{
    /// <summary>The fewest refits the margin study may use (and the recorded default).</summary>
    public const int MarginRefitsMinimum = 10;

    /// <summary>The most refits the margin study may use.</summary>
    public const int MarginRefitsMaximum = 20;

    /// <summary>
    ///     Gets the evaluation settings of the statistical gate.
    /// </summary>
    /// <remarks>
    ///     Each threshold is a fixed floor: a promised minimum that the deterministic shipped model must meet and that is never
    ///     lowered. The floors were derived once, as the mean minus two sample standard deviations of five seeds of an earlier
    ///     recipe (RUN-LOG entry "Cleanup after PR B: the seed study and the gate thresholds"); the fit has no seed, so they are
    ///     plain numbers, unchanged. Overlay rows and cue priors added later do not lower them. The
    ///     bootstrap margin study (<see cref="MarginRefits"/> refits keyed by <see cref="MarginSeed"/>) reports how far the model is above
    ///     them; it is information, not a gate.
    /// </remarks>
    public static EvaluationSettings Default { get; } = new(
        Resamples: 10_000,
        ConfidencePercent: 95,
        BootstrapSeed: 7,
        MarginRefits: MarginRefitsMinimum,
        MarginSeed: 7,
        GateThresholds:
        [
            new GateThreshold("generalization", 6902),
            new GateThreshold("holdout-independent", 9483),
            new GateThreshold("holdout-natural", 9520),
            new GateThreshold("regression", 9601),
        ]);

    /// <summary>
    ///     Checks that every setting is in its valid range.
    /// </summary>
    /// <exception cref="InvalidDataException">A setting is out of range; the message names it.</exception>
    public void Validate()
    {
        if (Resamples is < 100 or > 1_000_000 || ConfidencePercent is < 50 or > 99)
        {
            throw new InvalidDataException("the evaluation settings are out of range");
        }

        if (MarginRefits is < MarginRefitsMinimum or > MarginRefitsMaximum)
        {
            throw new InvalidDataException($"the margin refits must be {MarginRefitsMinimum} to {MarginRefitsMaximum}");
        }

        // At least one gate set, each known, in ordinal order without repeats, with a threshold in range
        var sets = GateThresholds.Select(static threshold => threshold.Set).ToList();
        if (sets.Count == 0
            || !sets.All(set => HeteronymEvaluator.GateSets.Contains(set, StringComparer.Ordinal))
            || !sets.SequenceEqual(sets.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal), StringComparer.Ordinal)
            || GateThresholds.Any(static threshold => threshold.MinAccuracyBasisPoints is < 1 or > 10_000))
        {
            throw new InvalidDataException("the gate thresholds must name known gate sets once each, in ordinal order, with a threshold of 1 to 10000 basis points");
        }
    }

    /// <summary>
    ///     Tells whether two settings are equal value by value, including the margin study and the thresholds.
    /// </summary>
    /// <param name="other">The other settings.</param>
    /// <returns><see langword="true"/> when every value is equal.</returns>
    public bool SameValues(EvaluationSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Resamples == other.Resamples
            && ConfidencePercent == other.ConfidencePercent
            && BootstrapSeed == other.BootstrapSeed
            && MarginRefits == other.MarginRefits
            && MarginSeed == other.MarginSeed
            && GateThresholds.SequenceEqual(other.GateThresholds);
    }
}

/// <summary>
///     What the frozen concept prior is, as <c>train-prior</c> recorded it in the prior file itself and as the training record copies
///     it: the file's hash and size, the settings it is stored with, and its provenance (what it was fitted with and from).
/// </summary>
/// <remarks>
///     <para>
///     The block is a copy, never a derivation: <c>train</c> copies it from the prior file it trains with, and <c>train --check</c>
///     requires it to equal what the prior file says (the hash is of the file bytes, so a file whose provenance was edited has
///     another hash). Rows added after the prior was fitted change the training data hash of <see cref="TrainingInputs"/> and not
///     this block: the record then says "the prior was fitted on data X with recipe R; the headwords were fitted on data Y".
///     <c>train --check</c> recomputes the cross-validation only when the current data and versions are those the prior was fitted
///     from (<see cref="PriorProvenance.IsReproducibleFrom"/>); it never refits the prior file itself, which is frozen. A block that
///     is not consistent with itself (see <see cref="Validate"/>) is not a valid record.
///     </para>
/// </remarks>
/// <param name="Sha256">The SHA-256 (hex) of the <c>concept-prior.tsv</c> bytes.</param>
/// <param name="WeightCount">The number of weights of the prior.</param>
/// <param name="Scale">The fixed-point scale the prior's weights are stored on.</param>
/// <param name="Temperature">The calibration temperature the prior's weights are stored with.</param>
/// <param name="Provenance">What the prior was fitted with and from.</param>
internal sealed record PriorRecord(
    string Sha256,
    int WeightCount,
    int Scale,
    float Temperature,
    PriorProvenance Provenance)
{
    /// <summary>
    ///     Checks that the block is consistent with itself: the hash is a lower-case SHA-256, the counts are not negative, the scale
    ///     and the temperature are usable, and the provenance is valid (<see cref="PriorProvenance.Validate"/>).
    /// </summary>
    /// <exception cref="InvalidDataException">The block is not consistent; the message names the fields.</exception>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Provenance);
        if (!PriorProvenance.IsSha256(Sha256))
        {
            throw new InvalidDataException("the prior block's sha256 is not a lower-case SHA-256");
        }

        if (WeightCount < 0)
        {
            throw new InvalidDataException("the prior block's weightCount is out of range");
        }

        if (Scale < 1 || !float.IsFinite(Temperature) || Temperature <= 0)
        {
            throw new InvalidDataException("the prior block needs a scale of at least 1 and a finite temperature greater than zero");
        }

        Provenance.Validate();
    }
}

/// <summary>
///     What the training read: hashes of the inputs and the row counts the trainer saw.
/// </summary>
/// <param name="DataSha256">The SHA-256 (hex) of the canonical listing of the four input files and their hashes.</param>
/// <param name="FeaturesSha256">The SHA-256 (hex) of the ordered feature stream of the training and development rows, concept features included.</param>
/// <param name="TaggerVersion">The version of the part-of-speech package whose tags are features.</param>
/// <param name="FeatureSetVersion">The feature-set version of the extractor.</param>
/// <param name="ModelFormatVersion">The binary format version of the model file (<c>ModelBinaryFormat.FormatVersion</c>), which is also written in the model header.</param>
/// <param name="InventoryVersion">The reading-inventory revision the model is trained for.</param>
/// <param name="TrainerVersion">The version of the trainer.</param>
/// <param name="ConceptsVersion">The version of the embedded concept catalog.</param>
/// <param name="ConceptsSha256">The SHA-256 (hex) of the embedded concept catalog's tables.</param>
/// <param name="ConceptPriorSha256">The SHA-256 (hex) of the concept prior file the fit used.</param>
/// <param name="TrainRows">The rows of <c>train.tsv</c>.</param>
/// <param name="TrainUsed">The training rows used (the target is a runtime token and the form is ambiguous).</param>
/// <param name="TrainSkippedUnaligned">The training rows skipped because their target is not exactly one runtime token.</param>
/// <param name="TrainSkippedSingleCandidate">The training rows skipped because their form has one candidate reading.</param>
/// <param name="DevRows">The rows of <c>dev.tsv</c>.</param>
/// <param name="DevUsed">The development rows scored.</param>
/// <param name="DevSkippedUnaligned">The development rows skipped because their target is not exactly one runtime token.</param>
/// <param name="DevSkippedSingleCandidate">The development rows skipped because their form has one candidate reading.</param>
internal sealed record TrainingInputs(
    string DataSha256,
    string FeaturesSha256,
    string TaggerVersion,
    int FeatureSetVersion,
    int ModelFormatVersion,
    int InventoryVersion,
    uint TrainerVersion,
    int ConceptsVersion,
    string ConceptsSha256,
    string ConceptPriorSha256,
    int TrainRows,
    int TrainUsed,
    int TrainSkippedUnaligned,
    int TrainSkippedSingleCandidate,
    int DevRows,
    int DevUsed,
    int DevSkippedUnaligned,
    int DevSkippedSingleCandidate);

/// <summary>
///     What training produced: how the model scores the development rows, how the fit went and the identity of the model.
/// </summary>
/// <param name="Temperature">The calibration temperature as stored in the model (the recipe's pinned value).</param>
/// <param name="DevNaturalCorrect">The natural development rows the model decides correctly.</param>
/// <param name="DevNaturalRows">The natural development rows scored.</param>
/// <param name="DevAllCorrect">All development rows the model decides correctly.</param>
/// <param name="DevAllRows">All development rows scored.</param>
/// <param name="DevNaturalNllMicro">The calibration loss on the natural development rows, in millionths, at the temperature.</param>
/// <param name="WeightCount">The number of stored weights of the headword groups.</param>
/// <param name="GroupCount">The number of fitted headword groups.</param>
/// <param name="PriorWeightCount">The number of weights of the shared prior stored in the model.</param>
/// <param name="UnconvergedGroups">The groups whose solver did not reach the tolerance; a recorded model has none.</param>
/// <param name="MaxGroupIterations">The most iterations the solver of any group took.</param>
/// <param name="SlowestGroup">The name of the first group that took <paramref name="MaxGroupIterations"/>; <c>-</c> when nothing was fitted.</param>
/// <param name="ImageBytes">The size of the uncompressed model image.</param>
/// <param name="ImageSha256">The SHA-256 (hex) of the uncompressed model image.</param>
internal sealed record TrainingResult(
    float Temperature,
    int DevNaturalCorrect,
    int DevNaturalRows,
    int DevAllCorrect,
    int DevAllRows,
    long DevNaturalNllMicro,
    int WeightCount,
    int GroupCount,
    int PriorWeightCount,
    int UnconvergedGroups,
    int MaxGroupIterations,
    string SlowestGroup,
    int ImageBytes,
    string ImageSha256);

/// <summary>
///     The training record (<c>training.json</c>): the recipe a model was fitted with, the prior it used, what the training read
///     and what it produced, in a deterministic text form the tool can verify.
/// </summary>
/// <param name="Training">The fit recipe.</param>
/// <param name="Evaluation">The evaluation and gate settings.</param>
/// <param name="Prior">How the frozen concept prior was made.</param>
/// <param name="Inputs">What the training read.</param>
/// <param name="Result">What the training produced.</param>
/// <remarks>
///     The text form has a fixed key order, two-space indentation, LF line endings and invariant-culture numbers,
///     so the same record always renders to the same bytes. It holds no time stamp, host name or duration.
/// </remarks>
internal sealed record TrainingRecord(
    FitSettings Training,
    EvaluationSettings Evaluation,
    PriorRecord Prior,
    TrainingInputs Inputs,
    TrainingResult Result)
{
    /// <summary>The version of the record layout; 5 makes the prior block a copy of the provenance the prior file carries (its recipe, versions, data hash and cross-validation) and adds <c>prior.scale</c> and <c>prior.temperature</c> to schema 4 (which added <c>inputs.modelFormatVersion</c>).</summary>
    public const int SchemaVersion = 5;

    /// <summary>The strict UTF-8 decoder: invalid bytes throw, and a byte order mark is kept in the text so the reader refuses it.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>
    ///     Renders the record as text.
    /// </summary>
    /// <returns>The JSON text, ending with a line feed.</returns>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n", IndentSize = 2 }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", SchemaVersion);

            writer.WriteStartObject("training");
            writer.WriteNumber("scale", Training.Scale);
            writer.WriteNumber("temperatureStep", Training.TemperatureStep);
            writer.WriteNumber("temperatureDivisor", Training.TemperatureDivisor);
            writer.WriteNumber("pruneThreshold", Training.PruneThreshold);
            writer.WriteNumber("naturalWeight", Training.NaturalWeight);
            writer.WriteStartObject("lambdas");
            writer.WriteNumber("lexical", Training.Lambdas.Lexical);
            writer.WriteNumber("structure", Training.Lambdas.Structure);
            writer.WriteNumber("concept", Training.Lambdas.Concept);
            writer.WriteNumber("bias", Training.Lambdas.Bias);
            writer.WriteNumber("prior", Training.Lambdas.Prior);
            writer.WriteEndObject();
            writer.WriteNumber("maxIterations", Training.MaxIterations);
            writer.WriteNumber("tolerance", Training.Tolerance);
            writer.WriteNumber("conceptsVersion", Training.ConceptsVersion);
            writer.WriteEndObject();

            writer.WriteStartObject("evaluation");
            writer.WriteNumber("resamples", Evaluation.Resamples);
            writer.WriteNumber("confidencePercent", Evaluation.ConfidencePercent);
            writer.WriteNumber("bootstrapSeed", Evaluation.BootstrapSeed);
            writer.WriteStartObject("margin");
            writer.WriteNumber("refits", Evaluation.MarginRefits);
            writer.WriteNumber("seed", Evaluation.MarginSeed);
            writer.WriteEndObject();
            writer.WriteStartArray("gate");
            foreach (var threshold in Evaluation.GateThresholds)
            {
                writer.WriteStartObject();
                writer.WriteString("set", threshold.Set);
                writer.WriteNumber("minAccuracyBasisPoints", threshold.MinAccuracyBasisPoints);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();

            writer.WriteStartObject("prior");
            writer.WriteString("sha256", Prior.Sha256);
            writer.WriteNumber("weightCount", Prior.WeightCount);
            writer.WriteNumber("scale", Prior.Scale);
            writer.WriteString("temperature", Prior.Temperature.ToString("R", CultureInfo.InvariantCulture));
            writer.WriteNumber("conceptsVersion", Prior.Provenance.ConceptsVersion);
            writer.WriteString("taggerVersion", Prior.Provenance.TaggerVersion);
            writer.WriteNumber("featureSetVersion", Prior.Provenance.FeatureSetVersion);
            writer.WriteNumber("trainerVersion", Prior.Provenance.TrainerVersion);
            writer.WriteNumber("lambda", Prior.Provenance.Lambda);
            writer.WriteNumber("pruneThreshold", Prior.Provenance.PruneThreshold);
            writer.WriteNumber("naturalWeight", Prior.Provenance.NaturalWeight);
            writer.WriteString("dataSha256", Prior.Provenance.DataSha256);
            writer.WriteNumber("lemmaCvCorrect", Prior.Provenance.LemmaCvCorrect);
            writer.WriteNumber("lemmaCvRows", Prior.Provenance.LemmaCvRows);
            writer.WriteNumber("lemmaCvBp", Prior.Provenance.LemmaCvBasisPoints);
            writer.WriteEndObject();

            writer.WriteStartObject("inputs");
            writer.WriteString("dataSha256", Inputs.DataSha256);
            writer.WriteString("featuresSha256", Inputs.FeaturesSha256);
            writer.WriteString("taggerVersion", Inputs.TaggerVersion);
            writer.WriteNumber("featureSetVersion", Inputs.FeatureSetVersion);
            writer.WriteNumber("modelFormatVersion", Inputs.ModelFormatVersion);
            writer.WriteNumber("inventoryVersion", Inputs.InventoryVersion);
            writer.WriteNumber("trainerVersion", Inputs.TrainerVersion);
            writer.WriteNumber("conceptsVersion", Inputs.ConceptsVersion);
            writer.WriteString("conceptsSha256", Inputs.ConceptsSha256);
            writer.WriteString("conceptPriorSha256", Inputs.ConceptPriorSha256);
            writer.WriteNumber("trainRows", Inputs.TrainRows);
            writer.WriteNumber("trainUsed", Inputs.TrainUsed);
            writer.WriteNumber("trainSkippedUnaligned", Inputs.TrainSkippedUnaligned);
            writer.WriteNumber("trainSkippedSingleCandidate", Inputs.TrainSkippedSingleCandidate);
            writer.WriteNumber("devRows", Inputs.DevRows);
            writer.WriteNumber("devUsed", Inputs.DevUsed);
            writer.WriteNumber("devSkippedUnaligned", Inputs.DevSkippedUnaligned);
            writer.WriteNumber("devSkippedSingleCandidate", Inputs.DevSkippedSingleCandidate);
            writer.WriteEndObject();

            writer.WriteStartObject("result");
            writer.WriteString("temperature", Result.Temperature.ToString("R", CultureInfo.InvariantCulture));
            writer.WriteNumber("devNaturalCorrect", Result.DevNaturalCorrect);
            writer.WriteNumber("devNaturalRows", Result.DevNaturalRows);
            writer.WriteNumber("devAllCorrect", Result.DevAllCorrect);
            writer.WriteNumber("devAllRows", Result.DevAllRows);
            writer.WriteNumber("devNaturalNllMicro", Result.DevNaturalNllMicro);
            writer.WriteNumber("weightCount", Result.WeightCount);
            writer.WriteNumber("groupCount", Result.GroupCount);
            writer.WriteNumber("priorWeightCount", Result.PriorWeightCount);
            writer.WriteNumber("unconvergedGroups", Result.UnconvergedGroups);
            writer.WriteNumber("maxGroupIterations", Result.MaxGroupIterations);
            writer.WriteString("slowestGroup", Result.SlowestGroup);
            writer.WriteNumber("imageBytes", Result.ImageBytes);
            writer.WriteString("imageSha256", Result.ImageSha256);
            writer.WriteEndObject();

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>
    ///     Reads a record file strictly.
    /// </summary>
    /// <param name="path">The record file. Must not be null.</param>
    /// <returns>The record.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="InvalidDataException">The bytes are not valid UTF-8, or the text is not a canonical record (see <see cref="Parse"/>).</exception>
    /// <remarks>
    ///     The bytes are decoded without dropping a byte order mark (the text readers of the framework do), so a file that starts
    ///     with one is not the canonical text and is refused.
    /// </remarks>
    public static TrainingRecord Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string text;
        try
        {
            text = StrictUtf8.GetString(File.ReadAllBytes(path));
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException("the training record is not valid UTF-8");
        }

        return Parse(text);
    }

    /// <summary>
    ///     Parses the text form of a record.
    /// </summary>
    /// <param name="json">The JSON text. Must not be null.</param>
    /// <returns>The record.</returns>
    /// <exception cref="InvalidDataException">
    ///     The text is not a valid record of this schema, a setting is out of range, or the text is not exactly the canonical
    ///     rendering (<see cref="ToJson"/>) of the values it holds: an unknown, repeated or reordered property, other white
    ///     space, line ends or number formatting, a byte order mark or a missing final line feed.
    /// </exception>
    /// <remarks>
    ///     A record is a committed, hashed artifact that the tool alone writes, so there is exactly one accepted text per record:
    ///     after the values are read, the record renders itself and the rendering must equal the input character by character.
    ///     That one comparison makes the reader reject everything the typed reads would otherwise ignore (an added or repeated
    ///     property, a different order or layout).
    /// </remarks>
    public static TrainingRecord Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (Section(root, "schema").GetInt32() != SchemaVersion)
            {
                throw new InvalidDataException("the training record has an unsupported schema version");
            }

            var training = Section(root, "training");
            var evaluation = Section(root, "evaluation");
            var prior = Section(root, "prior");
            var inputs = Section(root, "inputs");
            var result = Section(root, "result");

            var lambdas = Section(training, "lambdas");
            var settings = new FitSettings(
                Section(training, "scale").GetInt32(),
                Section(training, "temperatureStep").GetInt32(),
                Section(training, "temperatureDivisor").GetInt32(),
                Section(training, "pruneThreshold").GetInt32(),
                Section(training, "naturalWeight").GetInt32(),
                new Regularization(
                    Section(lambdas, "lexical").GetDouble(),
                    Section(lambdas, "structure").GetDouble(),
                    Section(lambdas, "concept").GetDouble(),
                    Section(lambdas, "bias").GetDouble(),
                    Section(lambdas, "prior").GetDouble()),
                Section(training, "maxIterations").GetInt32(),
                Section(training, "tolerance").GetDouble(),
                Section(training, "conceptsVersion").GetInt32());
            settings.Validate();

            var margin = Section(evaluation, "margin");
            var thresholds = Section(evaluation, "gate").EnumerateArray()
                .Select(static e => new GateThreshold(Section(e, "set").GetString() ?? string.Empty, Section(e, "minAccuracyBasisPoints").GetInt32()))
                .ToList();
            var evaluationSettings = new EvaluationSettings(
                Section(evaluation, "resamples").GetInt32(),
                Section(evaluation, "confidencePercent").GetInt32(),
                Section(evaluation, "bootstrapSeed").GetUInt64(),
                Section(margin, "refits").GetInt32(),
                Section(margin, "seed").GetUInt64(),
                thresholds);
            evaluationSettings.Validate();

            var recordedPrior = new PriorRecord(
                Section(prior, "sha256").GetString() ?? string.Empty,
                Section(prior, "weightCount").GetInt32(),
                Section(prior, "scale").GetInt32(),
                float.Parse(Section(prior, "temperature").GetString() ?? string.Empty, NumberStyles.Float, CultureInfo.InvariantCulture),
                new PriorProvenance(
                    Section(prior, "conceptsVersion").GetInt32(),
                    Section(prior, "taggerVersion").GetString() ?? string.Empty,
                    Section(prior, "featureSetVersion").GetInt32(),
                    Section(prior, "trainerVersion").GetUInt32(),
                    Section(prior, "lambda").GetDouble(),
                    Section(prior, "pruneThreshold").GetInt32(),
                    Section(prior, "naturalWeight").GetInt32(),
                    Section(prior, "dataSha256").GetString() ?? string.Empty,
                    Section(prior, "lemmaCvCorrect").GetInt32(),
                    Section(prior, "lemmaCvRows").GetInt32(),
                    Section(prior, "lemmaCvBp").GetInt32()));
            recordedPrior.Validate();

            var recordedInputs = new TrainingInputs(
                Section(inputs, "dataSha256").GetString() ?? string.Empty,
                Section(inputs, "featuresSha256").GetString() ?? string.Empty,
                Section(inputs, "taggerVersion").GetString() ?? string.Empty,
                Section(inputs, "featureSetVersion").GetInt32(),
                Section(inputs, "modelFormatVersion").GetInt32(),
                Section(inputs, "inventoryVersion").GetInt32(),
                Section(inputs, "trainerVersion").GetUInt32(),
                Section(inputs, "conceptsVersion").GetInt32(),
                Section(inputs, "conceptsSha256").GetString() ?? string.Empty,
                Section(inputs, "conceptPriorSha256").GetString() ?? string.Empty,
                Section(inputs, "trainRows").GetInt32(),
                Section(inputs, "trainUsed").GetInt32(),
                Section(inputs, "trainSkippedUnaligned").GetInt32(),
                Section(inputs, "trainSkippedSingleCandidate").GetInt32(),
                Section(inputs, "devRows").GetInt32(),
                Section(inputs, "devUsed").GetInt32(),
                Section(inputs, "devSkippedUnaligned").GetInt32(),
                Section(inputs, "devSkippedSingleCandidate").GetInt32());

            var recordedResult = new TrainingResult(
                float.Parse(Section(result, "temperature").GetString() ?? string.Empty, NumberStyles.Float, CultureInfo.InvariantCulture),
                Section(result, "devNaturalCorrect").GetInt32(),
                Section(result, "devNaturalRows").GetInt32(),
                Section(result, "devAllCorrect").GetInt32(),
                Section(result, "devAllRows").GetInt32(),
                Section(result, "devNaturalNllMicro").GetInt64(),
                Section(result, "weightCount").GetInt32(),
                Section(result, "groupCount").GetInt32(),
                Section(result, "priorWeightCount").GetInt32(),
                Section(result, "unconvergedGroups").GetInt32(),
                Section(result, "maxGroupIterations").GetInt32(),
                Section(result, "slowestGroup").GetString() ?? string.Empty,
                Section(result, "imageBytes").GetInt32(),
                Section(result, "imageSha256").GetString() ?? string.Empty);

            var parsed = new TrainingRecord(settings, evaluationSettings, recordedPrior, recordedInputs, recordedResult);
            RequireCanonical(json, parsed.ToJson());
            return parsed;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException or KeyNotFoundException or OverflowException or ArgumentException)
        {
            throw new InvalidDataException("the training record is not valid: " + exception.Message, exception);
        }
    }

    /// <summary>
    ///     Requires that a text is exactly the canonical rendering of the record it was read as.
    /// </summary>
    /// <param name="actual">The text that was read.</param>
    /// <param name="canonical">The canonical rendering of the values that were read from it.</param>
    /// <exception cref="InvalidDataException">The texts differ; the message names the first line that differs (the text itself is not echoed).</exception>
    private static void RequireCanonical(string actual, string canonical)
    {
        if (string.Equals(actual, canonical, StringComparison.Ordinal))
        {
            return;
        }

        // Name the first differing line so a maintainer can find an added property or a reformatted value.
        var actualLines = actual.Split('\n');
        var canonicalLines = canonical.Split('\n');
        var line = 0;
        while (line < actualLines.Length && line < canonicalLines.Length && string.Equals(actualLines[line], canonicalLines[line], StringComparison.Ordinal))
        {
            line++;
        }

        throw new InvalidDataException(
            $"the training record is not in its canonical text form (it differs from the rendering of its own values at line {line + 1}: "
            + "an unknown, repeated or reordered property, other white space, line ends or number formatting, or a byte order mark); "
            + "only the trainer writes the record, so retrain instead of editing it");
    }

    /// <summary>
    ///     Gets a required property of an object.
    /// </summary>
    /// <param name="parent">The object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The property value.</returns>
    /// <exception cref="KeyNotFoundException">The property is missing.</exception>
    private static JsonElement Section(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value)
            ? value
            : throw new KeyNotFoundException($"the property '{name}' is missing");
}
