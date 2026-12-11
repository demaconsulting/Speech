using System.Text;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Tests of the per-headword trainer on the committed training data: the isolation of a headword's weights from edits to
///     other headwords' rows, shown with two real edits (dropping rows of one word, adding rows with swapped labels to another).
/// </summary>
public sealed class HeteronymTrainerRealDataTests
{
    /// <summary>The four files the corpus loader reads.</summary>
    private static readonly string[] InputFiles = ["train.tsv", "dev.tsv", "readings.tsv", "forms.tsv"];

    /// <summary>
    ///     Proves, on the committed data and the committed recipe, that dropping 50 rows of <c>id</c> changes the stored weights of
    ///     the group <c>id</c> only, and adding 20 rows with swapped labels to <c>lead</c> changes the group <c>lead</c> only: every
    ///     other of the 196 groups has bit-identical weights, and every training and development row of any other word has the same
    ///     integer scores, so no decision of another word flips. The prior is the frozen input of all three trainings.
    /// </summary>
    [Fact]
    public void HeteronymTrainer_Train_RealDataEditsOfTwoWords_ChangeOnlyTheEditedGroups()
    {
        // Arrange: the committed data, the frozen prior fitted once from it, and two edited copies in temporary folders
        var root = ExternalSourceFixture.FindRepositoryRoot();
        Assert.NotNull(root);
        var data = Path.Combine(root, "data", "text-en");
        var settings = FitSettings.Default;
        var baseline = TrainingCorpus.Load(data);
        var prior = ConceptPriorTrainer.Fit(baseline, settings);
        var editA = CopyData(data, lines => [.. DropFirst(lines, "id", 50)]);
        var editB = CopyData(data, lines => [.. lines, .. SwappedLeadRows(lines, 20)]);
        try
        {
            var before = new HeteronymTrainer(baseline, settings, prior).Train();
            var beforeModel = new HeteronymClassifier(baseline.Inventory, TrainedModels.Build(before, prior, settings));

            foreach (var (folder, touched) in new[] { (editA, "id"), (editB, "lead") })
            {
                var edited = TrainingCorpus.Load(folder);

                // Act
                var after = new HeteronymTrainer(edited, settings, prior).Train();
                var afterModel = new HeteronymClassifier(edited.Inventory, TrainedModels.Build(after, prior, settings));

                // Assert: the same groups, exactly the edited one differs
                Assert.Equal(before.Select(fit => fit.Name), after.Select(fit => fit.Name));
                Assert.Equal(196, before.Count);
                var changed = before.Zip(after).Where(pair => pair.First.WeightsSha256 != pair.Second.WeightsSha256).Select(pair => pair.First.Name).ToArray();
                Assert.Equal([touched], changed);

                // Assert: no row of any other word changes a score, so no decision of another word flips
                var others = baseline.Train.Concat(baseline.Dev).Where(row => baseline.Inventory.GroupName(row.Group) != touched);
                var (scored, different) = TrainedModels.CompareScores(others, beforeModel, afterModel);
                Assert.True(scored > 20_000);
                Assert.Equal(0, different);
            }
        }
        finally
        {
            Directory.Delete(editA, true);
            Directory.Delete(editB, true);
        }
    }

    /// <summary>
    ///     Proves the fitted weights on the real data are independent of the order of the training file: reversing the file gives an
    ///     identical prior and identical weights in every group (the data hash of the artifacts, which is that of the exact file bytes, differs).
    /// </summary>
    [Fact]
    public void HeteronymTrainer_Train_RealDataReversedTrainingFile_GivesIdenticalGroupsAndPrior()
    {
        // Arrange
        var root = ExternalSourceFixture.FindRepositoryRoot();
        Assert.NotNull(root);
        var data = Path.Combine(root, "data", "text-en");
        var settings = FitSettings.Default;
        var baseline = TrainingCorpus.Load(data);
        var priorBefore = ConceptPriorTrainer.Fit(baseline, settings);
        var reversed = CopyData(data, lines => [.. lines.Reverse()]);
        try
        {
            var corpus = TrainingCorpus.Load(reversed);

            // Act
            var priorAfter = ConceptPriorTrainer.Fit(corpus, settings);
            var before = new HeteronymTrainer(baseline, settings, priorBefore).Train();
            var after = new HeteronymTrainer(corpus, settings, priorAfter).Train();

            // Assert
            Assert.Equal(priorBefore.Serialize(), priorAfter.Serialize());
            Assert.Equal(before.Select(fit => fit.WeightsSha256), after.Select(fit => fit.WeightsSha256));
        }
        finally
        {
            Directory.Delete(reversed, true);
        }
    }

    /// <summary>
    ///     Copies the four input files to a new temporary folder, rewriting the rows of the training file.
    /// </summary>
    /// <param name="source">The data folder.</param>
    /// <param name="edit">Maps the rows of the training file (without the header) to the new rows.</param>
    /// <returns>The new folder.</returns>
    private static string CopyData(string source, Func<IReadOnlyList<string>, IReadOnlyList<string>> edit)
    {
        var folder = Path.Combine(Path.GetTempPath(), "texten-real-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        foreach (var name in InputFiles.Where(name => name != "train.tsv"))
        {
            File.Copy(Path.Combine(source, name), Path.Combine(folder, name));
        }

        var lines = File.ReadAllText(Path.Combine(source, "train.tsv"), Encoding.UTF8).TrimEnd('\n').Split('\n');
        var rows = edit(lines.Skip(1).ToList());
        File.WriteAllText(Path.Combine(folder, "train.tsv"), string.Join('\n', new[] { lines[0] }.Concat(rows)) + "\n", new UTF8Encoding(false));
        return folder;
    }

    /// <summary>
    ///     Drops the first rows of a lemma in file order.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="lemma">The lemma column value.</param>
    /// <param name="count">How many rows of the lemma to drop.</param>
    /// <returns>The remaining rows.</returns>
    private static IEnumerable<string> DropFirst(IReadOnlyList<string> rows, string lemma, int count)
    {
        var dropped = 0;
        foreach (var row in rows)
        {
            if (dropped < count && row.Split('\t')[1] == lemma)
            {
                dropped++;
                continue;
            }

            yield return row;
        }
    }

    /// <summary>
    ///     Copies the first rows of <c>lead</c> with their labels swapped, under new ids.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="count">How many rows to copy.</param>
    /// <returns>The new rows.</returns>
    private static IEnumerable<string> SwappedLeadRows(IReadOnlyList<string> rows, int count) =>
        rows.Where(row => row.Split('\t')[1] == "lead").Take(count).Select((row, index) =>
        {
            var cells = row.Split('\t');
            cells[0] = "edit-b-" + index.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
            cells[2] = cells[2] == "lead.guide" ? "lead.metal" : "lead.guide";
            return string.Join('\t', cells);
        });
}
