using System.Security.Cryptography;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     What the per-headword fit did, for the record and for checks: the groups and their solver outcomes.
/// </summary>
/// <param name="Groups">The fit of every trained headword group, in group order.</param>
/// <param name="PriorWeightCount">The number of weights of the shared prior stored in the model.</param>
internal sealed record FitReport(IReadOnlyList<GroupFit> Groups, int PriorWeightCount)
{
    /// <summary>Gets the number of trained headword groups.</summary>
    public int GroupCount => Groups.Count;

    /// <summary>Gets the number of groups whose solver did not reach the tolerance; a successful training has none.</summary>
    public int FailedGroups => Groups.Count(static group => !group.Converged);

    /// <summary>Gets the most iterations any group's solver took.</summary>
    public int MaxIterations => Groups.Count == 0 ? 0 : Groups.Max(static group => group.Iterations);
}

/// <summary>
///     One trained model: its identity, how it scores the development rows, and its images.
/// </summary>
/// <param name="Inputs">What the training read.</param>
/// <param name="Result">What the training produced.</param>
/// <param name="UncompressedImage">The model file with an uncompressed payload, the representation that is hashed and compared.</param>
/// <param name="CompressedImage">The model file with a Deflate payload, the representation that is committed.</param>
/// <param name="Fit">The per-group outcome of the fit.</param>
internal sealed record TrainedModel(
    TrainingInputs Inputs,
    TrainingResult Result,
    byte[] UncompressedImage,
    byte[] CompressedImage,
    FitReport Fit);

/// <summary>
///     Trains a model from a corpus and a frozen prior with the pinned recipe, builds its images and reports how it does on the
///     development rows.
/// </summary>
/// <remarks>
///     <para>
///     <b>Nothing is selected from the data.</b> The calibration temperature is the pinned value of the recipe
///     (<see cref="FitSettings.Temperature"/>), the regularization and the pruning are settings, and the fit is exact and
///     deterministic, so there is no epoch count to choose and no temperature grid to search. The development rows are
///     only scored (the accuracy and the calibration loss at the pinned temperature are recorded); they are never an input of
///     the weights, so reading them cannot make a gate set or a holdout leak into the model. No holdout set is read here.
///     </para>
///     <para>
///     Stateless and thread-safe.
///     </para>
/// </remarks>
internal static class ModelSelection
{
    /// <summary>The version of the trainer, recorded in the model header.</summary>
    public const uint TrainerVersion = 3;

    /// <summary>
    ///     Trains a model and scores it on the development rows.
    /// </summary>
    /// <param name="corpus">The corpus. Must not be null.</param>
    /// <param name="settings">The settings. Must not be null and valid.</param>
    /// <param name="prior">The frozen shared prior, stored in the model and used as the offset of every fit. Must not be null.</param>
    /// <returns>The trained model.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidDataException">The settings are out of range or do not match the prior, two features of a group share a key, or a group did not converge.</exception>
    public static TrainedModel Train(TrainingCorpus corpus, FitSettings settings, ConceptPrior prior)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(prior);

        // Fit every headword group, then lay the stored weights out as the model writer takes them.
        var fits = new HeteronymTrainer(corpus, settings, prior).Train();
        var groups = fits.Where(static fit => fit.Model is not null).Select(static fit => fit.Model!).ToList();
        var weightCount = fits.Sum(static fit => fit.StoredWeights);
        var priorInput = prior.ToModelInput();
        var temperature = settings.Temperature;

        // The header carries the SHA-256 of the exact bytes of train.tsv (corpus.DataSha256Bytes): honest provenance of the input. The
        // weights below do not depend on the row order, but the header does, so a reordered file gives the same weights under another
        // image (the 32 header bytes differ) and another recorded data hash.
        var uncompressed = HeteronymModelWriter.Compile(ReadingInventory.CurrentVersion, temperature, settings.Scale, groups, priorInput, compress: false, TrainerVersion, corpus.DataSha256Bytes);
        var compressed = HeteronymModelWriter.Compile(ReadingInventory.CurrentVersion, temperature, settings.Scale, groups, priorInput, compress: true, TrainerVersion, corpus.DataSha256Bytes);

        // Score the development rows with the runtime's own scoring: accuracy, and the calibration loss at the pinned temperature.
        var dev = corpus.Dev.Where(static row => row.IsAligned && row.IsAmbiguous).ToList();
        var hasNatural = dev.Any(static row => row.Row.IsNatural);
        var classifier = new HeteronymClassifier(corpus.Inventory, HeteronymModel.Load(uncompressed));
        var natural = 0;
        var all = 0;
        var loss = 0.0;
        var divisor = settings.Unit;
        Span<int> scores = stackalloc int[ReadingInventory.MaxCandidates];
        foreach (var row in dev)
        {
            var candidates = row.Candidates.ToArray();
            var rowScores = scores[..candidates.Length];
            classifier.ScoreModel(candidates, row.Features, row.LegacyCount, rowScores);
            var decided = Array.IndexOf(candidates, row.LabelIndex);
            var best = 0;
            for (var c = 1; c < rowScores.Length; c++)
            {
                if (rowScores[c] > rowScores[best])
                {
                    best = c;
                }
            }

            if (best == decided)
            {
                all++;
                natural += row.Row.IsNatural ? 1 : 0;
            }

            if (!hasNatural || row.Row.IsNatural)
            {
                loss += RowLoss(rowScores, decided, divisor);
            }
        }

        var devNatural = dev.Count(static row => row.Row.IsNatural);
        var report = new FitReport(fits, prior.Count);
        var slowest = fits.OrderByDescending(static fit => fit.Iterations).FirstOrDefault();
        var result = new TrainingResult(
            temperature,
            natural,
            devNatural,
            all,
            dev.Count,
            (long)Math.Round(loss * 1_000_000.0, MidpointRounding.AwayFromZero),
            weightCount,
            report.GroupCount,
            report.PriorWeightCount,
            report.FailedGroups,
            report.MaxIterations,
            slowest?.Name ?? "-",
            uncompressed.Length,
            Convert.ToHexString(SHA256.HashData(uncompressed)).ToLowerInvariant());
        return new TrainedModel(BuildInputs(corpus, prior), result, uncompressed, compressed, report);
    }

    /// <summary>
    ///     Summarizes what a corpus and a prior hold.
    /// </summary>
    /// <param name="corpus">The corpus. Must not be null.</param>
    /// <param name="prior">The frozen prior the fit uses. Must not be null.</param>
    /// <returns>The inputs record: the data and feature hashes, the versions, the embedded concept catalog's identity and the prior's hash.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static TrainingInputs BuildInputs(TrainingCorpus corpus, ConceptPrior prior)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(prior);
        return new TrainingInputs(
            corpus.DataSha256,
            corpus.FeaturesSha256,
            TrainingCorpus.TaggerVersion,
            HeteronymFeatureExtractor.FeatureSetVersion,
            ModelBinaryFormat.FormatVersion,
            ReadingInventory.CurrentVersion,
            TrainerVersion,
            ConceptCatalog.Version,
            ConceptCatalog.Embedded.Sha256Hex,
            prior.Sha256,
            corpus.Train.Count,
            corpus.Train.Count(static row => row.IsAligned && row.IsAmbiguous),
            corpus.Train.Count(static row => !row.IsAligned),
            corpus.Train.Count(static row => row.IsAligned && !row.IsAmbiguous),
            corpus.Dev.Count,
            corpus.Dev.Count(static row => row.IsAligned && row.IsAmbiguous),
            corpus.Dev.Count(static row => !row.IsAligned),
            corpus.Dev.Count(static row => row.IsAligned && !row.IsAmbiguous));
    }

    /// <summary>
    ///     Computes the negative log-likelihood of the labeled candidate of one row at a temperature divisor.
    /// </summary>
    /// <param name="scores">The integer scores of the candidates.</param>
    /// <param name="gold">The position of the labeled candidate.</param>
    /// <param name="divisor">The scale times the temperature.</param>
    /// <returns>The loss, with the trainer's own <see cref="DeterministicMath"/>.</returns>
    private static double RowLoss(ReadOnlySpan<int> scores, int gold, double divisor)
    {
        var top = scores[0];
        foreach (var score in scores)
        {
            top = Math.Max(top, score);
        }

        var sum = 0.0;
        foreach (var score in scores)
        {
            sum += DeterministicMath.Exp((score - top) / divisor);
        }

        return DeterministicMath.Log(sum) - ((scores[gold] - top) / divisor);
    }
}
