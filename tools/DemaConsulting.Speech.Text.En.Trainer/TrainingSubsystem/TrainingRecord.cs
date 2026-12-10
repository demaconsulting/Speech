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
/// <param name="Seeds">The seeds the multi-seed study trains with; includes the committed seed.</param>
/// <param name="Resamples">The number of bootstrap resamples.</param>
/// <param name="ConfidencePercent">The confidence level of the bootstrap interval, in percent.</param>
/// <param name="BootstrapSeed">The seed of the bootstrap resampling.</param>
/// <param name="GateThresholds">The threshold of every scored gate set, in the ordinal order of the set names.</param>
internal sealed record EvaluationSettings(
    IReadOnlyList<ulong> Seeds,
    int Resamples,
    int ConfidencePercent,
    ulong BootstrapSeed,
    IReadOnlyList<GateThreshold> GateThresholds)
{
    /// <summary>
    ///     Gets the evaluation settings of the statistical gate.
    /// </summary>
    /// <remarks>
    ///     Each threshold is a promised minimum: the floor of the mean minus two sample standard deviations of the
    ///     correct counts of the recipe at the seeds 1 to 5 (<see cref="HeteronymEvaluator.DeriveGateThreshold"/>),
    ///     derived when the training recipe is deliberately set or changed (every seed passes at that moment) and
    ///     recorded by the trainer's <c>RUN-LOG.md</c> entry "Cleanup after PR B: the seed study and the gate
    ///     thresholds". Overlay rows and cue priors added later do not lower it. The seeds no longer change the trained model
    ///     (the fit is deterministic); the study that uses them is replaced by the bootstrap margin rule.
    /// </remarks>
    public static EvaluationSettings Default { get; } = new(
        Seeds: [1UL, 2UL, 3UL, 4UL, 5UL],
        Resamples: 10_000,
        ConfidencePercent: 95,
        BootstrapSeed: 7,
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
        if (Seeds.Count is < 1 or > 100 || Resamples is < 100 or > 1_000_000 || ConfidencePercent is < 50 or > 99)
        {
            throw new InvalidDataException("the evaluation settings are out of range");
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
    ///     Tells whether two settings are equal value by value, including the seeds and the thresholds.
    /// </summary>
    /// <param name="other">The other settings.</param>
    /// <returns><see langword="true"/> when every value is equal.</returns>
    public bool SameValues(EvaluationSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Seeds.SequenceEqual(other.Seeds)
            && Resamples == other.Resamples
            && ConfidencePercent == other.ConfidencePercent
            && BootstrapSeed == other.BootstrapSeed
            && GateThresholds.SequenceEqual(other.GateThresholds);
    }
}

/// <summary>
///     What the frozen concept prior was fitted from and how well it generalizes, as <c>train-prior</c> recorded it.
/// </summary>
/// <remarks>
///     <c>train --check</c> verifies the <see cref="Sha256"/> against the file and the fit settings against the recipe; it never
///     refits the prior (it is frozen), so the data hash and the cross-validation here are the reviewed evidence of how the file
///     was made.
/// </remarks>
/// <param name="Sha256">The SHA-256 (hex) of the <c>concept-prior.tsv</c> bytes.</param>
/// <param name="DataSha256">The data hash of the corpus the prior was fitted from.</param>
/// <param name="WeightCount">The number of weights of the prior.</param>
/// <param name="Lambda">The prior regularization the prior was fitted with.</param>
/// <param name="PruneThreshold">The prune threshold the prior was fitted with.</param>
/// <param name="NaturalWeight">The natural-row weight the prior was fitted with.</param>
/// <param name="LemmaCvCorrect">The held-out-lemma rows the prior decided correctly.</param>
/// <param name="LemmaCvRows">The held-out-lemma rows scored.</param>
/// <param name="LemmaCvBasisPoints">The held-out-lemma accuracy in basis points.</param>
internal sealed record PriorRecord(
    string Sha256,
    string DataSha256,
    int WeightCount,
    double Lambda,
    int PruneThreshold,
    int NaturalWeight,
    int LemmaCvCorrect,
    int LemmaCvRows,
    int LemmaCvBasisPoints);

/// <summary>
///     What the training read: hashes of the inputs and the row counts the trainer saw.
/// </summary>
/// <param name="DataSha256">The SHA-256 (hex) of the canonical listing of the four input files and their hashes.</param>
/// <param name="FeaturesSha256">The SHA-256 (hex) of the ordered feature stream of the training and development rows, concept features included.</param>
/// <param name="TaggerVersion">The version of the part-of-speech package whose tags are features.</param>
/// <param name="FeatureSetVersion">The feature-set version of the extractor.</param>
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
    /// <summary>The version of the record layout; 3 holds the per-headword fit recipe, the prior block and the concept identity.</summary>
    public const int SchemaVersion = 3;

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
            writer.WriteStartArray("seeds");
            foreach (var seed in Evaluation.Seeds)
            {
                writer.WriteNumberValue(seed);
            }

            writer.WriteEndArray();
            writer.WriteNumber("resamples", Evaluation.Resamples);
            writer.WriteNumber("confidencePercent", Evaluation.ConfidencePercent);
            writer.WriteNumber("bootstrapSeed", Evaluation.BootstrapSeed);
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
            writer.WriteString("dataSha256", Prior.DataSha256);
            writer.WriteNumber("weightCount", Prior.WeightCount);
            writer.WriteNumber("lambda", Prior.Lambda);
            writer.WriteNumber("pruneThreshold", Prior.PruneThreshold);
            writer.WriteNumber("naturalWeight", Prior.NaturalWeight);
            writer.WriteNumber("lemmaCvCorrect", Prior.LemmaCvCorrect);
            writer.WriteNumber("lemmaCvRows", Prior.LemmaCvRows);
            writer.WriteNumber("lemmaCvBp", Prior.LemmaCvBasisPoints);
            writer.WriteEndObject();

            writer.WriteStartObject("inputs");
            writer.WriteString("dataSha256", Inputs.DataSha256);
            writer.WriteString("featuresSha256", Inputs.FeaturesSha256);
            writer.WriteString("taggerVersion", Inputs.TaggerVersion);
            writer.WriteNumber("featureSetVersion", Inputs.FeatureSetVersion);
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
    ///     Parses the text form of a record.
    /// </summary>
    /// <param name="json">The JSON text. Must not be null.</param>
    /// <returns>The record.</returns>
    /// <exception cref="InvalidDataException">The text is not a valid record of this schema, or a setting is out of range.</exception>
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

            var seeds = Section(evaluation, "seeds").EnumerateArray().Select(static e => e.GetUInt64()).ToList();
            var thresholds = Section(evaluation, "gate").EnumerateArray()
                .Select(static e => new GateThreshold(Section(e, "set").GetString() ?? string.Empty, Section(e, "minAccuracyBasisPoints").GetInt32()))
                .ToList();
            var evaluationSettings = new EvaluationSettings(
                seeds,
                Section(evaluation, "resamples").GetInt32(),
                Section(evaluation, "confidencePercent").GetInt32(),
                Section(evaluation, "bootstrapSeed").GetUInt64(),
                thresholds);
            evaluationSettings.Validate();

            var recordedPrior = new PriorRecord(
                Section(prior, "sha256").GetString() ?? string.Empty,
                Section(prior, "dataSha256").GetString() ?? string.Empty,
                Section(prior, "weightCount").GetInt32(),
                Section(prior, "lambda").GetDouble(),
                Section(prior, "pruneThreshold").GetInt32(),
                Section(prior, "naturalWeight").GetInt32(),
                Section(prior, "lemmaCvCorrect").GetInt32(),
                Section(prior, "lemmaCvRows").GetInt32(),
                Section(prior, "lemmaCvBp").GetInt32());

            var recordedInputs = new TrainingInputs(
                Section(inputs, "dataSha256").GetString() ?? string.Empty,
                Section(inputs, "featuresSha256").GetString() ?? string.Empty,
                Section(inputs, "taggerVersion").GetString() ?? string.Empty,
                Section(inputs, "featureSetVersion").GetInt32(),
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

            return new TrainingRecord(settings, evaluationSettings, recordedPrior, recordedInputs, recordedResult);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            throw new InvalidDataException("the training record is not valid: " + exception.Message, exception);
        }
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
