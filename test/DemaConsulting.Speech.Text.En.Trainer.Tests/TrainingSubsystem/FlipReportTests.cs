using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="FlipReport"/>: the tally of fixed, broken and changed decisions per headword, the changed headwords
///     of a report, its printed form, and the comparison of two models on a small corpus, where a change of one word's rows must
///     list that word only.
/// </summary>
public sealed class FlipReportTests
{
    /// <summary>The recipe without pruning, so the tiny corpus keeps its weights.</summary>
    private static readonly FitSettings Settings = FitSettings.Default with { PruneThreshold = 0 };

    /// <summary>Proves the tally counts fixed, broken and changed rows per headword, lists only headwords that changed, in ordinal order, and totals them.</summary>
    [Fact]
    public void FlipReport_Tally_CraftedDecisions_ListsOnlyChangedHeadwords()
    {
        // Arrange: lead has one fixed and one broken row, record one row changed from a wrong to another wrong reading, wind and bass none
        FlipRow[] rows =
        [
            new("lead", "lead.verb", "lead.noun", "lead.verb"),
            new("lead", "lead.noun", "lead.noun", "lead.verb"),
            new("lead", "lead.noun", "lead.noun", "lead.noun"),
            new("record", "record.verb", "record.noun", "record.other"),
            new("wind", "wind.verb", "wind.verb", "wind.verb"),
            new("bass", "bass.fish", "bass.music", "bass.music"),
        ];

        // Act
        var set = FlipReport.Tally("train", rows);

        // Assert
        Assert.Equal("train", set.Set);
        Assert.Equal(6, set.Rows);
        Assert.Equal([new HeadwordFlips("lead", 1, 1, 0), new HeadwordFlips("record", 0, 0, 1)], set.Headwords);
        Assert.Equal(1, set.Fixed);
        Assert.Equal(1, set.Broken);
        Assert.Equal(1, set.Changed);
    }

    /// <summary>Proves two identical decisions give a report with no changed headword.</summary>
    [Fact]
    public void FlipReport_Tally_IdenticalDecisions_ListsNothing()
    {
        // Act
        var set = FlipReport.Tally("dev", [new("lead", "lead.verb", "lead.verb", "lead.verb"), new("lead", "lead.noun", "lead.verb", "lead.verb")]);
        var report = new FlipReport([set]);

        // Assert
        Assert.Empty(set.Headwords);
        Assert.Equal(2, set.Rows);
        Assert.Empty(report.ChangedHeadwords);
    }

    /// <summary>Proves the changed headwords of a report are the distinct headwords of every set, in ordinal order, and the printed form lists the totals, each headword and the changed headwords.</summary>
    [Fact]
    public void FlipReport_Print_ListsTotalsPerSetAndTheChangedHeadwords()
    {
        // Arrange
        var train = FlipReport.Tally("train", [new("wind", "wind.verb", "wind.noun", "wind.verb"), new("lead", "lead.verb", "lead.verb", "lead.noun")]);
        var gate = FlipReport.Tally("regression", [new("lead", "lead.verb", "lead.noun", "lead.verb")]);
        var report = new FlipReport([train, gate]);
        var output = new StringWriter();

        // Act
        report.Print("old.bin", "new.bin", output);

        // Assert
        Assert.Equal(["lead", "wind"], report.ChangedHeadwords);
        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(
            [
                "evaluate: FLIPS-AGAINST model-only decisions of new.bin against old.bin, per headword",
                "evaluate: FLIPS-AGAINST train: 2 rows, fixed 1, broken 1, changed 0, 2 headwords changed",
                "evaluate: FLIPS-AGAINST train lead: fixed 0, broken 1, changed 0",
                "evaluate: FLIPS-AGAINST train wind: fixed 1, broken 0, changed 0",
                "evaluate: FLIPS-AGAINST regression: 1 rows, fixed 1, broken 0, changed 0, 1 headwords changed",
                "evaluate: FLIPS-AGAINST regression lead: fixed 1, broken 0, changed 0",
                "evaluate: FLIPS-AGAINST headwords changed (2): lead, wind",
            ],
            lines);
    }

    /// <summary>
    ///     Proves the report on a crafted pair of real models: a change of the rows of one word lists that word only, in the training
    ///     and in the development rows, and the same model against itself lists nothing.
    /// </summary>
    [Fact]
    public void FlipReport_Compute_EditOfOneWord_ListsThatWordOnly()
    {
        // Arrange: the baseline model, and a model without any lead verb row, so the lead verbs are decided as the first candidate, the noun
        // (no prior, so that the decisions come from the per-word weights alone)
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPrior.None(ConceptCatalog.Embedded);
        var before = ModelSelection.Train(corpus, Settings, prior).UncompressedImage;
        fixture.TrainRows.RemoveAll(row => row[0].StartsWith("lead-v", StringComparison.Ordinal));
        fixture.Save();
        var edited = ModelSelection.Train(TrainingCorpus.Load(fixture.Root), Settings, prior).UncompressedImage;
        var evaluator = new HeteronymEvaluator(corpus, fixture.Root, EvaluationSettings.Default);

        // Act
        var changed = FlipReport.Compute(corpus, evaluator, [], before, edited);
        var same = FlipReport.Compute(corpus, evaluator, [], before, before);

        // Assert: the sets are train and dev; every change is a lead verb that is now decided another way, and no other word is listed
        Assert.Equal(["train", "dev"], changed.Sets.Select(static set => set.Set));
        Assert.Equal(["lead"], changed.ChangedHeadwords);
        var train = changed.Sets[0];
        Assert.Equal(["lead"], train.Headwords.Select(static headword => headword.Headword));
        Assert.True(train.Broken > 0);
        Assert.Equal(0, train.Fixed);
        Assert.True(train.Rows > 100);
        Assert.Equal(["lead"], changed.Sets[1].Headwords.Select(static headword => headword.Headword));
        Assert.Empty(same.ChangedHeadwords);
        Assert.Equal(train.Rows, same.Sets[0].Rows);
    }
}
