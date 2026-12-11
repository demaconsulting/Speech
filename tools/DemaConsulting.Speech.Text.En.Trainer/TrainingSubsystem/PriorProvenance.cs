using System.Globalization;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     What a frozen concept prior was fitted with and from, and how well it generalizes: the provenance the prior file carries
///     in its own metadata lines (the scale, the temperature and the concept catalog hash are the file's other metadata).
/// </summary>
/// <remarks>
///     <para>
///     <b>The prior is frozen, so its evidence is frozen with it.</b> The data hash and the held-out-lemma cross-validation are
///     those of the rows the prior <i>was</i> fitted on. Rows added to <c>train.tsv</c> afterwards do not change the file and so
///     do not change this statement; only <c>train-prior</c> writes it, together with the weights. <c>train</c> and
///     <c>train --check</c> copy it into the training record and never recompute or relabel it.
///     </para>
///     <para>
///     <b>Enforced and informational fields.</b> The prior strength, the prune threshold and the natural-row weight are the
///     settings a headword fit shares with the prior fit, so <c>train</c> refuses a recipe that differs from them
///     (<see cref="RequireFittedWith"/>), whether or not a record exists. The data hash, the cross-validation and the versions of the
///     tagger, the feature set and the trainer are evidence: they say what the weights were fitted from and with.
///     </para>
///     <para>
///     Immutable and thread-safe.
///     </para>
/// </remarks>
/// <param name="ConceptsVersion">The version of the concept catalog the prior was fitted with.</param>
/// <param name="TaggerVersion">The version of the part-of-speech package whose tags are features.</param>
/// <param name="FeatureSetVersion">The feature-set version of the extractor.</param>
/// <param name="TrainerVersion">The version of the trainer.</param>
/// <param name="Lambda">The prior regularization the prior was fitted with.</param>
/// <param name="PruneThreshold">The prune threshold the prior was fitted with.</param>
/// <param name="NaturalWeight">The natural-row weight the prior was fitted with.</param>
/// <param name="DataSha256">The data hash of the corpus the prior was fitted from (lower-case hex).</param>
/// <param name="LemmaCvCorrect">The held-out-lemma rows the prior decided correctly.</param>
/// <param name="LemmaCvRows">The held-out-lemma rows scored.</param>
/// <param name="LemmaCvBasisPoints">The held-out-lemma accuracy in basis points.</param>
internal sealed record PriorProvenance(
    int ConceptsVersion,
    string TaggerVersion,
    int FeatureSetVersion,
    uint TrainerVersion,
    double Lambda,
    int PruneThreshold,
    int NaturalWeight,
    string DataSha256,
    int LemmaCvCorrect,
    int LemmaCvRows,
    int LemmaCvBasisPoints)
{
    /// <summary>The longest tagger version text, which keeps the metadata line a sensible size.</summary>
    public const int MaximumTaggerVersionLength = 64;

    /// <summary>
    ///     Tells whether a text is a lower-case hexadecimal SHA-256.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when the text is 64 characters of <c>0-9a-f</c>.</returns>
    public static bool IsSha256(string? text) =>
        text is { Length: 64 } && text.All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    /// <summary>
    ///     Checks that the provenance is in range and consistent with itself.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     A version is out of range, the tagger version is empty, too long or not made of letters, digits and <c>.-+_</c>, the
    ///     strength is not finite and greater than zero, the prune threshold or the natural weight is out of the recipe's range,
    ///     the data hash is not a lower-case SHA-256, a count is negative, the correct rows exceed the rows scored or the basis
    ///     points are not the accuracy of those counts (<see cref="PriorCrossValidation.BasisPointsOf"/>).
    /// </exception>
    public void Validate()
    {
        if (ConceptsVersion is < 1 or > 65_535 || FeatureSetVersion < 0)
        {
            throw new InvalidDataException("the prior provenance has a concepts version or a feature-set version out of range");
        }

        if (string.IsNullOrEmpty(TaggerVersion)
            || TaggerVersion.Length > MaximumTaggerVersionLength
            || !TaggerVersion.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+' or '_'))
        {
            throw new InvalidDataException("the prior provenance has an empty or ill-formed tagger version (letters, digits and . - + _ only)");
        }

        if (!double.IsFinite(Lambda) || Lambda is <= 0 or > 1_000_000)
        {
            throw new InvalidDataException("the prior provenance has a regularization that is not greater than 0 and at most 1000000");
        }

        if (PruneThreshold is < 0 or > 1_000 || NaturalWeight is < 1 or > 100)
        {
            throw new InvalidDataException("the prior provenance has a prune threshold or a natural weight out of the recipe's range");
        }

        if (!IsSha256(DataSha256))
        {
            throw new InvalidDataException("the prior provenance has a data hash that is not a lower-case SHA-256");
        }

        if (LemmaCvCorrect < 0 || LemmaCvRows < 0 || LemmaCvCorrect > LemmaCvRows)
        {
            throw new InvalidDataException("the prior provenance has held-out-lemma counts out of range (the correct rows must be 0 to the rows scored)");
        }

        if (LemmaCvBasisPoints != PriorCrossValidation.BasisPointsOf(LemmaCvCorrect, LemmaCvRows))
        {
            throw new InvalidDataException("the prior provenance has a held-out-lemma accuracy that is not the accuracy of its correct and scored rows");
        }
    }

    /// <summary>
    ///     Builds the provenance of a prior fitted now: from this corpus, with this recipe and with the versions of this build.
    /// </summary>
    /// <param name="corpus">The corpus the prior was fitted from. Must not be null.</param>
    /// <param name="settings">The recipe the prior was fitted with. Must not be null.</param>
    /// <param name="validation">The held-out-lemma cross-validation of that fit. Must not be null.</param>
    /// <returns>The provenance.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static PriorProvenance Of(TrainingCorpus corpus, FitSettings settings, PriorCrossValidation validation)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(validation);
        return new PriorProvenance(
            settings.ConceptsVersion,
            TrainingCorpus.TaggerVersion,
            HeteronymFeatureExtractor.FeatureSetVersion,
            ModelSelection.TrainerVersion,
            settings.Lambdas.Prior,
            settings.PruneThreshold,
            settings.NaturalWeight,
            corpus.DataSha256,
            validation.Correct,
            validation.Rows,
            validation.BasisPoints);
    }

    /// <summary>
    ///     Tells whether the fit that produced a prior can be repeated here: the same data, concept catalog version, tagger, feature
    ///     set and trainer.
    /// </summary>
    /// <param name="corpus">The corpus at hand. Must not be null.</param>
    /// <returns>
    ///     <see langword="true"/> when the corpus is the one the prior was fitted from and this build has its versions, so a
    ///     recomputed cross-validation must equal the recorded one; <see langword="false"/> after rows were added or a version
    ///     changed, when the frozen prior's evidence can no longer be recomputed from the data at hand.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="corpus"/> is null.</exception>
    public bool IsReproducibleFrom(TrainingCorpus corpus)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        return string.Equals(DataSha256, corpus.DataSha256, StringComparison.Ordinal)
            && ConceptsVersion == ConceptCatalog.Version
            && string.Equals(TaggerVersion, TrainingCorpus.TaggerVersion, StringComparison.Ordinal)
            && FeatureSetVersion == HeteronymFeatureExtractor.FeatureSetVersion
            && TrainerVersion == ModelSelection.TrainerVersion;
    }

    /// <summary>
    ///     Checks that a recipe is the one the prior was fitted with, in every setting a headword fit shares with the prior fit.
    /// </summary>
    /// <param name="settings">The recipe of a training.</param>
    /// <exception cref="InvalidDataException">
    ///     The prior strength, the prune threshold, the natural-row weight or the concept catalog version differs from the
    ///     recipe's; the message names each difference and asks for <c>train-prior</c> with the same settings. The scale and the
    ///     temperature are checked against the prior file itself by <see cref="ConceptPrior.RequireStoredWith"/>.
    /// </exception>
    public void RequireFittedWith(FitSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var differences = new List<string>();
        if (BitConverter.DoubleToInt64Bits(Lambda) != BitConverter.DoubleToInt64Bits(settings.Lambdas.Prior))
        {
            differences.Add(
                $"prior regularization {Lambda.ToString("R", CultureInfo.InvariantCulture)} (the recipe has {settings.Lambdas.Prior.ToString("R", CultureInfo.InvariantCulture)}; "
                + "train has no --lambda-prior, so fit the prior without it)");
        }

        if (PruneThreshold != settings.PruneThreshold)
        {
            differences.Add($"--prune {PruneThreshold} (the recipe has {settings.PruneThreshold})");
        }

        if (NaturalWeight != settings.NaturalWeight)
        {
            differences.Add($"--natural-weight {NaturalWeight} (the recipe has {settings.NaturalWeight})");
        }

        if (ConceptsVersion != settings.ConceptsVersion)
        {
            differences.Add($"concept catalog version {ConceptsVersion} (the recipe has {settings.ConceptsVersion})");
        }

        if (differences.Count > 0)
        {
            throw new InvalidDataException(
                $"the concept prior was fitted with other settings than this recipe: {string.Join("; ", differences)}; "
                + "train never refits the prior, so run train-prior with the same settings first (or train without the override)");
        }
    }
}
