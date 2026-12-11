using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Proves, on the committed model and every training and development row of the committed data, that the classifier's
///     indexed scoring gives exactly the integer scores of the plain definition of the model: a binary search over each group's
///     sorted keys and over each role's sorted prior keys. No holdout or generalization row is read.
/// </summary>
public sealed class HeteronymScoringReferenceTests
{
    /// <summary>
    ///     Proves <see cref="HeteronymClassifier.ScoreModel(ReadOnlySpan{int}, ReadOnlySpan{uint}, int, Span{int})"/> equals the
    ///     reference scorer for every candidate of every aligned, ambiguous training and development row, and that the decision
    ///     and the explanation of the classifier that uses it agree with those scores.
    /// </summary>
    [Fact]
    public void HeteronymClassifier_ScoreModel_TrainAndDevRows_EqualsTheReferenceScorer()
    {
        // Arrange: the committed model and data
        var root = ExternalSourceFixture.FindRepositoryRoot();
        Assert.NotNull(root);
        var corpus = TrainingCorpus.Load(Path.Combine(root, "data", "text-en"));
        var model = HeteronymModel.Load(File.ReadAllBytes(Path.Combine(root, "src", "DemaConsulting.Speech.Text.En", "Resources", TrainCommand.ModelFileName)));
        var classifier = new HeteronymClassifier(corpus.Inventory, model);
        var rows = corpus.Train.Concat(corpus.Dev).Where(static row => row.IsAligned && row.IsAmbiguous).ToArray();
        var groupStart = new int[model.GroupCount + 1];
        for (var group = 0; group < model.GroupCount; group++)
        {
            groupStart[group + 1] = groupStart[group] + model.GroupKeys(group).Length;
        }

        // Act: score every row both ways
        var different = 0;
        var nonZero = 0;
        foreach (var row in rows)
        {
            var candidates = row.Candidates.ToArray();
            var scores = new int[candidates.Length];
            classifier.ScoreModel(candidates, row.Features, row.LegacyCount, scores);
            var expected = ReferenceScores(corpus.Inventory, model, groupStart, candidates, row.Features, row.LegacyCount);
            different += scores.AsSpan().SequenceEqual(expected) ? 0 : 1;
            nonZero += scores.Any(static score => score != 0) ? 1 : 0;

            // The decision and the explanation use the same scoring: the explanation's terms add up exactly (it throws when they do not)
            var prediction = classifier.Classify(row.Context!, row.Target, row.FormIndex);
            var explanation = classifier.Explain(row.Context!, row.Target, row.FormIndex);
            Assert.Equal(prediction.ReadingIndex, explanation.ReadingIndex);
        }

        // Assert
        Assert.True(rows.Length > 20_000);
        Assert.True(nonZero > rows.Length / 2);
        Assert.Equal(0, different);
    }

    /// <summary>
    ///     Scores the candidates the plain way: for every feature a binary search of the sorted keys of the candidate's group and a
    ///     scan of the row for the candidate's reading, and for every concept a binary search of the role's sorted prior keys.
    /// </summary>
    /// <param name="inventory">The inventory.</param>
    /// <param name="model">The model.</param>
    /// <param name="groupStart">The first row of each group, plus the total.</param>
    /// <param name="candidates">The candidate reading indexes.</param>
    /// <param name="features">The feature keys: the features of the sentence, then the concepts.</param>
    /// <param name="legacyCount">The number of leading keys that are features of the sentence.</param>
    /// <returns>The integer score of each candidate.</returns>
    private static int[] ReferenceScores(ReadingInventory inventory, HeteronymModel model, int[] groupStart, int[] candidates, uint[] features, int legacyCount)
    {
        var scores = new int[candidates.Length];
        for (var c = 0; c < candidates.Length; c++)
        {
            var bound = model.TryFindReading(inventory.ReadingIdAt(candidates[c]), out var group, out var ordinal);
            var role = model.FindRole(inventory.RoleOf(candidates[c]));
            for (var f = 0; f < features.Length; f++)
            {
                // Every key, the concepts included, may have a weight of its own in the group
                var index = bound ? model.GroupKeys(group).BinarySearch(features[f]) : -1;
                if (index >= 0)
                {
                    var row = groupStart[group] + index;
                    var ordinals = model.RowOrdinals(row);
                    for (var i = 0; i < ordinals.Length; i++)
                    {
                        if (ordinals[i] == ordinal)
                        {
                            scores[c] += model.RowWeights(row)[i];
                        }
                    }
                }

                // Every concept also has the shared weight of the candidate's role
                if (f >= legacyCount && role >= 0)
                {
                    var priorIndex = model.PriorKeys(role).BinarySearch(features[f]);
                    scores[c] += priorIndex >= 0 ? model.PriorWeights(role)[priorIndex] : 0;
                }
            }
        }

        return scores;
    }
}
