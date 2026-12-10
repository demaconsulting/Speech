using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for the bootstrap margin study of the quality rule (<see cref="MarginSetResult"/> and <see cref="MarginStudy"/>):
///     the exact integer arithmetic of the margin statistics, the deterministic within-headword resampling and its independence
///     between headwords, and the refits of a small corpus.
/// </summary>
public sealed class QualityStudyTests
{
    /// <summary>The recipe without pruning, so the tiny corpus keeps its weights.</summary>
    private static readonly FitSettings Settings = FitSettings.Default with { PruneThreshold = 0 };

    /// <summary>Proves known counts give the known mean, sample standard deviation and mean minus two deviations in basis points.</summary>
    [Fact]
    public void MarginSetResult_KnownCounts_GiveKnownStatistics()
    {
        // Arrange: ten refits of 200 rows; the mean is 100, the sample deviation sqrt(8/9) = 0.9428
        var result = new MarginSetResult("regression", 200, 4800, [98, 100, 100, 100, 100, 100, 100, 100, 100, 102]);

        // Act / Assert: 5000 bp; 10,000 x 0.9428 / 200 = 47.14; 10,000 x (100 - 1.8856) / 200 = 4905.7
        Assert.Equal(10, result.Refits);
        Assert.Equal(98, result.MinimumCorrect);
        Assert.Equal(102, result.MaximumCorrect);
        Assert.Equal(5000, result.MeanBasisPoints);
        Assert.Equal(47, result.StandardDeviationBasisPoints);
        Assert.Equal(4905, result.MeanMinusTwoDeviationsBasisPoints);
    }

    /// <summary>Proves the arithmetic of the former seed rule is unchanged: the five-seed counts of the old gate give its recorded floors.</summary>
    [Theory]
    [InlineData(1167, 9520, new[] { 1123, 1114, 1129, 1132, 1129 })]
    [InlineData(1972, 9483, new[] { 1882, 1912, 1914, 1905, 1886 })]
    [InlineData(100, 5000, new[] { 50, 50, 50, 50, 50 })]
    [InlineData(100, 0, new[] { 0, 0, 0, 0, 100 })]
    public void MarginSetResult_MeanMinusTwoDeviations_IsTheFloorOfTheRule(int rows, int expected, int[] counts)
    {
        // Act
        var result = new MarginSetResult("set", rows, 1, counts);

        // Assert
        Assert.Equal(expected, result.MeanMinusTwoDeviationsBasisPoints);
    }

    /// <summary>Proves counts that do not vary have a deviation of zero and a margin equal to their mean.</summary>
    [Fact]
    public void MarginSetResult_EqualCounts_HaveNoDeviation()
    {
        // Act
        var result = new MarginSetResult("set", 641, 9601, [628, 628, 628, 628, 628, 628, 628, 628, 628, 628]);

        // Assert: 628 of 641 = 97.97%
        Assert.Equal(9797, result.MeanBasisPoints);
        Assert.Equal(0, result.StandardDeviationBasisPoints);
        Assert.Equal(9797, result.MeanMinusTwoDeviationsBasisPoints);
    }

    /// <summary>Proves the mean minus two deviations never claims more than the counts show: it is the floor, and it is zero when the spread is wider than the mean.</summary>
    [Fact]
    public void MarginSetResult_MeanMinusTwoDeviations_RoundsDownAndIsNeverNegative()
    {
        // Arrange: mean 50 of 100, sample deviation 50.0 or more
        var spread = new MarginSetResult("set", 100, 1, [0, 0, 0, 0, 0, 100, 100, 100, 100, 100]);

        // Act / Assert
        Assert.Equal(5000, spread.MeanBasisPoints);
        Assert.Equal(0, spread.MeanMinusTwoDeviationsBasisPoints);
    }

    /// <summary>Proves the rounded square root of a ratio rounds halves up and is exact at squares.</summary>
    [Theory]
    [InlineData(0, 5, 0)]
    [InlineData(1, 4, 1)]
    [InlineData(2, 1, 1)]
    [InlineData(9, 4, 2)]
    [InlineData(100, 1, 10)]
    [InlineData(99, 1, 10)]
    [InlineData(1, 100, 0)]
    public void MarginStudy_RoundedSquareRootOfRatio_RoundsHalvesUp(int numerator, int denominator, int expected)
    {
        // Act / Assert
        Assert.Equal(expected, (int)MarginStudy.RoundedSquareRootOfRatio(numerator, denominator));
    }

    /// <summary>Proves the multiplicities of a group sum to its number of rows, are a pure function of the seed, the refit and the group name, and differ when any of them differs.</summary>
    [Fact]
    public void MarginStudy_Multiplicities_AreDeterministicAndKeyedByGroupRefitAndSeed()
    {
        // Act
        var first = MarginStudy.Multiplicities(7, 1, "lead", 64);
        var again = MarginStudy.Multiplicities(7, 1, "lead", 64);
        var otherGroup = MarginStudy.Multiplicities(7, 1, "wind", 64);
        var otherRefit = MarginStudy.Multiplicities(7, 2, "lead", 64);
        var otherSeed = MarginStudy.Multiplicities(8, 1, "lead", 64);

        // Assert
        Assert.Equal(64, first.Sum());
        Assert.Equal(first, again);
        Assert.NotEqual(first, otherGroup);
        Assert.NotEqual(first, otherRefit);
        Assert.NotEqual(first, otherSeed);
        Assert.Contains(0, first);
        Assert.Contains(2, first.Concat(otherGroup));
        Assert.Empty(MarginStudy.Multiplicities(7, 1, "lead", 0));
    }

    /// <summary>Proves the resample of a group does not depend on the other groups: its multiplicities are the same however many rows another group has.</summary>
    [Fact]
    public void MarginStudy_Multiplicities_OfAGroupDoNotDependOnAnyOtherGroup()
    {
        // Act: the draws for "lead" are made between the draws of two other groups of different sizes
        _ = MarginStudy.Multiplicities(7, 3, "record", 10);
        var between = MarginStudy.Multiplicities(7, 3, "lead", 32);
        _ = MarginStudy.Multiplicities(7, 3, "wind", 100);
        var alone = MarginStudy.Multiplicities(7, 3, "lead", 32);

        // Assert
        Assert.Equal(alone, between);
    }

    /// <summary>Proves a refit with every row counted once is the ordinary fit, and the argument checks of the multiplicities.</summary>
    [Fact]
    public void HeteronymTrainer_Train_WithEveryMultiplicityOne_EqualsTheOrdinaryFit()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(corpus, Settings);
        var trainer = new HeteronymTrainer(corpus, Settings, prior);

        // Act
        var ordinary = trainer.Train();
        var ones = trainer.Train(static (_, rows) => [.. Enumerable.Repeat(1, rows)]);

        // Assert
        Assert.Equal(ordinary.Select(static fit => fit.WeightsSha256), ones.Select(static fit => fit.WeightsSha256));
        Assert.Throws<ArgumentException>(() => trainer.Train(static (_, rows) => new int[rows + 1]));
        Assert.Throws<ArgumentException>(() => trainer.Train(static (_, rows) => [.. Enumerable.Repeat(-1, rows)]));
    }

    /// <summary>Proves a bootstrap refit differs from the ordinary fit in the weights of every group, and two refits differ from each other.</summary>
    [Fact]
    public void HeteronymTrainer_Train_BootstrapRefit_ChangesTheWeightsOfEveryGroup()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(corpus, Settings);
        var trainer = new HeteronymTrainer(corpus, Settings, prior);

        // Act
        var ordinary = trainer.Train();
        var one = trainer.Train((group, rows) => MarginStudy.Multiplicities(7, 1, group, rows));
        var two = trainer.Train((group, rows) => MarginStudy.Multiplicities(7, 2, group, rows));

        // Assert
        Assert.All(one.Zip(ordinary, two), triple =>
        {
            Assert.True(triple.First.Converged, triple.First.Name);
            Assert.NotEqual(triple.Second.WeightsSha256, triple.First.WeightsSha256);
            Assert.NotEqual(triple.Third.WeightsSha256, triple.First.WeightsSha256);
        });
    }

    /// <summary>
    ///     Proves per-group independence of a refit: with the same seed and refit, editing the rows of one word changes the refitted
    ///     weights of that word's group only; every other group's refit is bit-identical.
    /// </summary>
    [Fact]
    public void HeteronymTrainer_Train_BootstrapRefit_EditOfOneWordChangesOnlyThatGroup()
    {
        // Arrange: the refit of the baseline, then of a corpus without 8 record rows and with 2 more lead rows
        using var fixture = new GroupedCorpusFixture();
        var baseline = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(baseline, Settings);
        static int[] Draw(string group, int rows) => MarginStudy.Multiplicities(7, 4, group, rows);
        var before = new HeteronymTrainer(baseline, Settings, prior).Train(Draw);
        fixture.TrainRows.RemoveAll(row => row[0].StartsWith("record-v0", StringComparison.Ordinal));
        fixture.TrainRows.Add(GroupedCorpusFixture.Row("lead-x1", "lead.verb", "Soon they will lead the club.", "lead"));
        fixture.TrainRows.Add(GroupedCorpusFixture.Row("lead-x3", "lead.noun", "A heavy lead ring fell.", "lead"));
        fixture.Save();

        // Act
        var after = new HeteronymTrainer(TrainingCorpus.Load(fixture.Root), Settings, prior).Train(Draw);

        // Assert: the wind group (with the shared form wound) is bit-identical, lead and record differ
        Assert.Equal(before.Select(static fit => fit.Name), after.Select(static fit => fit.Name));
        foreach (var (was, now) in before.Zip(after))
        {
            Assert.Equal(was.Name == "wind", was.WeightsSha256 == now.WeightsSha256);
        }
    }

    /// <summary>
    ///     Proves the study end to end on a small corpus: ten refits are scored on the gate sets, counts are within the rows, the
    ///     result is the same on every run, and a number of refits outside 10 to 20 is refused.
    /// </summary>
    [Fact]
    public void MarginStudy_Run_SmallCorpus_IsDeterministicAndBoundedByTheRows()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var corpus = TrainingCorpus.Load(fixture.Root);
        var settings = EvaluationSettings.Default with { Resamples = 200, GateThresholds = [new GateThreshold("holdout-independent", 9000), new GateThreshold("holdout-natural", 9500)] };
        var evaluator = new HeteronymEvaluator(corpus, fixture.Root, settings);
        var prior = ConceptPrior.None(ConceptCatalog.Embedded);
        MarginGateSet[] gateSets = [new("holdout-independent", null), new("holdout-natural", null)];

        // Act
        var first = MarginStudy.Run(corpus, FitSettings.Default, prior, evaluator, settings, gateSets, 10, TextWriter.Null);
        var second = MarginStudy.Run(corpus, FitSettings.Default, prior, evaluator, settings, gateSets, 10, TextWriter.Null);
        var progress = new StringWriter();
        MarginStudy.Run(corpus, FitSettings.Default, prior, evaluator, settings, gateSets, 11, progress);

        // Assert
        Assert.Equal(10, first.Refits);
        Assert.Equal(7UL, first.Seed);
        Assert.Equal(["holdout-independent", "holdout-natural"], first.Sets.Select(static set => set.Set));
        Assert.Equal([21, 40], first.Sets.Select(static set => set.Rows));
        Assert.Equal([9000, 9500], first.Sets.Select(static set => set.ThresholdBasisPoints));
        Assert.All(first.Sets, set =>
        {
            Assert.Equal(10, set.Counts.Count);
            Assert.All(set.Counts, count => Assert.InRange(count, 0, set.Rows));
        });
        Assert.Equal(first.Sets.Select(static set => set.Counts), second.Sets.Select(static set => set.Counts));
        Assert.Equal(11, progress.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => MarginStudy.Run(corpus, FitSettings.Default, prior, evaluator, settings, gateSets, 9, TextWriter.Null));
        Assert.Throws<ArgumentOutOfRangeException>(() => MarginStudy.Run(corpus, FitSettings.Default, prior, evaluator, settings, gateSets, 21, TextWriter.Null));
    }

    /// <summary>Proves the count of correct rows the study scores equals the evaluator's own end-to-end count for the same model.</summary>
    [Fact]
    public void HeteronymEvaluator_CountCorrect_EqualsTheEndToEndEvaluation()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var corpus = TrainingCorpus.Load(fixture.Root);
        var image = ModelSelection.Train(corpus, FitSettings.Default, ConceptPrior.None(ConceptCatalog.Embedded)).CompressedImage;
        var evaluator = new HeteronymEvaluator(corpus, fixture.Root, EvaluationSettings.Default with { Resamples = 200 });

        // Act
        var counted = evaluator.CountCorrect("holdout-natural", null, image);
        var evaluated = evaluator.Evaluate("holdout-natural", image);

        // Assert
        Assert.Equal(evaluated.Correct, counted);
        Assert.InRange(counted, 30, 40);
    }
}
