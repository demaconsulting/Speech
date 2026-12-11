using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;

/// <summary>
///     Builds a loaded model from the fits of a trainer the way <see cref="ModelSelection"/> does, so a test can score rows
///     with the runtime's scoring without writing a data folder.
/// </summary>
internal static class TrainedModels
{
    /// <summary>
    ///     Builds and loads a model from fitted groups and a prior.
    /// </summary>
    /// <param name="fits">The group fits. Must not be null.</param>
    /// <param name="prior">The prior. Must not be null.</param>
    /// <param name="settings">The settings the groups were fitted with. Must not be null.</param>
    /// <returns>The loaded model.</returns>
    public static HeteronymModel Build(IReadOnlyList<GroupFit> fits, ConceptPrior prior, FitSettings settings) =>
        HeteronymModel.Load(HeteronymModelWriter.Compile(
            ReadingInventory.CurrentVersion,
            settings.Temperature,
            settings.Scale,
            fits.Where(fit => fit.Model is not null).Select(fit => fit.Model!),
            prior.ToModelInput(),
            compress: false));

    /// <summary>
    ///     Scores every aligned, ambiguous row of a set with two classifiers and counts the rows whose integer scores differ.
    /// </summary>
    /// <param name="rows">The rows to score; their features are those of the corpus they came from.</param>
    /// <param name="left">The first classifier.</param>
    /// <param name="right">The second classifier.</param>
    /// <returns>The number of rows scored and the number whose score arrays differ.</returns>
    public static (int Scored, int Different) CompareScores(IEnumerable<PreparedRow> rows, HeteronymClassifier left, HeteronymClassifier right)
    {
        var scored = 0;
        var different = 0;
        foreach (var row in rows.Where(static row => row.IsAligned && row.IsAmbiguous))
        {
            var candidates = row.Candidates.ToArray();
            var one = new int[candidates.Length];
            var two = new int[candidates.Length];
            left.ScoreModel(candidates, row.Features, row.LegacyCount, one);
            right.ScoreModel(candidates, row.Features, row.LegacyCount, two);
            scored++;
            different += one.AsSpan().SequenceEqual(two) ? 0 : 1;
        }

        return (scored, different);
    }
}
