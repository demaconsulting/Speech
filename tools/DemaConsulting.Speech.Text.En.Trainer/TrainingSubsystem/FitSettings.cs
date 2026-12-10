using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The L2 regularization strength of each class of feature, and of the shared concept prior.
/// </summary>
/// <remarks>
///     <para>
///     The classes follow <see cref="FeatureKind"/>: evidence from particular words (lexical) is regularized on its own,
///     because it is the class that can memorize a training sentence; the shape of the context and the tagger's parts of
///     speech (structure and part of speech) share one strength; the concepts of the catalog have their own; the per-word bias is
///     almost free. A larger strength shrinks the weights of the class more. Every strength must be greater than zero,
///     which is what makes the fitted objective strictly convex and its optimum unique.
///     </para>
///     <para>
///     Immutable and thread-safe.
///     </para>
/// </remarks>
/// <param name="Lexical">The strength for the words around the target and the target's own form.</param>
/// <param name="Structure">The strength for the shape of the context and for the part-of-speech features.</param>
/// <param name="Concept">The strength for the concept features of a word's own fit.</param>
/// <param name="Bias">The strength for the per-word bias of a reading.</param>
/// <param name="Prior">The strength for the weights of the shared concept prior.</param>
internal sealed record Regularization(double Lexical, double Structure, double Concept, double Bias, double Prior)
{
    /// <summary>
    ///     Gets the strengths of the recipe: lexical 0.5, structure and part of speech 1, concept 0.3, bias 0.1 and prior 10,
    ///     chosen on the development set by the pre-registered study of RUN-LOG.md (heteronym model v2).
    /// </summary>
    public static Regularization Default { get; } = new(0.5, 1.0, 0.3, 0.1, 10.0);

    /// <summary>
    ///     Gets the strength of the class a feature family belongs to.
    /// </summary>
    /// <param name="kind">The family of the feature.</param>
    /// <returns>
    ///     <see cref="Bias"/> for the bias, <see cref="Lexical"/> for the lexical family, <see cref="Concept"/> for a concept,
    ///     and <see cref="Structure"/> for the structure and the part-of-speech families.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined family.</exception>
    public double For(FeatureKind kind) => kind switch
    {
        FeatureKind.Bias => Bias,
        FeatureKind.Lexical => Lexical,
        FeatureKind.Structure or FeatureKind.Pos => Structure,
        FeatureKind.Concept => Concept,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "unknown feature family"),
    };

    /// <summary>
    ///     Checks that every strength is finite and greater than zero.
    /// </summary>
    /// <exception cref="InvalidDataException">A strength is zero, negative or not finite; the message names it.</exception>
    public void Validate()
    {
        Require(Lexical, nameof(Lexical));
        Require(Structure, nameof(Structure));
        Require(Concept, nameof(Concept));
        Require(Bias, nameof(Bias));
        Require(Prior, nameof(Prior));
    }

    /// <summary>
    ///     Throws when a strength is not usable.
    /// </summary>
    /// <param name="value">The strength.</param>
    /// <param name="name">The name shown in the message.</param>
    private static void Require(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0 || value > 1_000_000)
        {
            throw new InvalidDataException($"the {name} regularization must be greater than 0 and at most 1000000");
        }
    }
}

/// <summary>
///     The settings that determine the weights the per-headword trainer fits: the scale of the stored integers, the
///     calibration temperature, the pruning, the weight of natural rows, the regularization and the solver's limits.
/// </summary>
/// <remarks>
///     <para>
///     <b>Pinned.</b> The temperature is not chosen from the data: it is the fixed grid value
///     <see cref="TemperatureStep"/> divided by <see cref="TemperatureDivisor"/> (392 / 20 = 19.6, the committed
///     calibration), because the curated cue bonuses of the classifier scale with it and so a different temperature
///     changes what the cues are worth. A stored weight is <c>round(w * Scale * Temperature)</c> of the fitted
///     log-odds weight <c>w</c>.
///     </para>
///     <para>
///     The weights of one headword depend on these settings, the frozen prior and that headword's rows, and on nothing else.
///     Immutable and thread-safe.
///     </para>
/// </remarks>
/// <param name="Scale">The fixed-point scale of the stored weights; a positive integer.</param>
/// <param name="TemperatureStep">The numerator of the calibration temperature.</param>
/// <param name="TemperatureDivisor">The denominator of the calibration temperature.</param>
/// <param name="PruneThreshold">Stored weights whose magnitude is at most this value are dropped; 0 drops only zeros.</param>
/// <param name="NaturalWeight">How many times a natural (harvested) row counts in the fit; at least 1.</param>
/// <param name="Lambdas">The regularization strengths.</param>
/// <param name="MaxIterations">The most solver iterations per headword (and for the prior).</param>
/// <param name="Tolerance">The largest absolute gradient component at which the solver accepts a solution.</param>
/// <param name="ConceptsVersion">The version of the concept catalog the recipe is for; recorded, and compared with the embedded catalog by <c>train --check</c>.</param>
internal sealed record FitSettings(
    int Scale,
    int TemperatureStep,
    int TemperatureDivisor,
    int PruneThreshold,
    int NaturalWeight,
    Regularization Lambdas,
    int MaxIterations,
    double Tolerance,
    int ConceptsVersion)
{
    /// <summary>
    ///     Gets the settings of the recipe; the production recipe was chosen on the development set (see RUN-LOG.md): natural rows count
    ///     twice, stored weights of magnitude 30 or less are pruned, and the strengths are those of <see cref="Regularization.Default"/>. The iteration
    ///     limit is about four times what the slowest headword of the committed data needs (about 520 iterations to reach the
    ///     tolerance), so a data edit does not make a group fail to converge, while a defect still does.
    /// </summary>
    public static FitSettings Default { get; } = new(
        Scale: 64,
        TemperatureStep: 392,
        TemperatureDivisor: 20,
        PruneThreshold: 30,
        NaturalWeight: 2,
        Lambdas: Regularization.Default,
        MaxIterations: 2000,
        Tolerance: 1e-4,
        ConceptsVersion: ConceptCatalog.Version);

    /// <summary>Gets the calibration temperature stored in the model: the step over the divisor, as the 32-bit float the model file holds.</summary>
    public float Temperature => (float)TemperatureStep / TemperatureDivisor;

    /// <summary>
    ///     Gets the number of stored integer units per unit of log-odds: the scale times the temperature, computed exactly as
    ///     the classifier converts a log-odds bonus into an integer score.
    /// </summary>
    public double Unit => (double)Scale * Temperature;

    /// <summary>
    ///     Checks that every setting is in its valid range.
    /// </summary>
    /// <exception cref="InvalidDataException">A setting is out of range; the message names it.</exception>
    public void Validate()
    {
        Require(Scale is >= 1 and <= 1_000_000, "scale must be 1 to 1000000");
        Require(TemperatureStep is >= 1 and <= 100_000, "temperatureStep must be 1 to 100000");
        Require(TemperatureDivisor is >= 1 and <= 1_000_000, "temperatureDivisor must be 1 to 1000000");
        Require(PruneThreshold is >= 0 and <= 1_000, "pruneThreshold must be 0 to 1000");
        Require(NaturalWeight is >= 1 and <= 100, "naturalWeight must be 1 to 100");
        Require(MaxIterations is >= 1 and <= 1_000_000, "maxIterations must be 1 to 1000000");
        Require(double.IsFinite(Tolerance) && Tolerance is > 0 and <= 1, "tolerance must be greater than 0 and at most 1");
        Require(ConceptsVersion is >= 1 and <= 65_535, "conceptsVersion must be 1 to 65535");
        ArgumentNullException.ThrowIfNull(Lambdas);
        Lambdas.Validate();
    }

    /// <summary>
    ///     Throws when a condition is false.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="message">The message.</param>
    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidDataException(message);
        }
    }
}
