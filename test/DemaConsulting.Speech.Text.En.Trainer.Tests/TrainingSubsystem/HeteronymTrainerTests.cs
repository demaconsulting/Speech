using System.Globalization;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="HeteronymTrainer"/> on a small corpus of several headword groups: the exact per-headword fit,
///     its isolation (a word's weights depend only on that word's rows, the frozen prior and the settings), its determinism and the
///     independence of its weights of the order of the training file (the artifact headers still carry the hash of the exact file bytes).
/// </summary>
public sealed class HeteronymTrainerTests
{
    /// <summary>The recipe without pruning, so the tiny corpus keeps its weights.</summary>
    private static readonly FitSettings Settings = FitSettings.Default with { PruneThreshold = 0 };

    /// <summary>Proves every group that has training rows is fitted to convergence, and a group is the set of lemmas that share forms.</summary>
    [Fact]
    public void HeteronymTrainer_Train_Fixture_FitsEveryGroupWithRowsToConvergence()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(corpus, Settings);

        // Act
        var fits = new HeteronymTrainer(corpus, Settings, prior).Train();

        // Assert: lead, record and the shared-form group of wind and wound; bass has no row
        Assert.Equal(["lead", "record", "wind"], fits.Select(fit => fit.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.All(fits, fit =>
        {
            Assert.True(fit.Converged, fit.Name);
            Assert.True(fit.StoredWeights > 0, fit.Name);
            Assert.True(fit.Parameters >= fit.StoredWeights, fit.Name);
            Assert.NotNull(fit.Model);
        });
        Assert.Equal(32, fits.Single(fit => fit.Name == "lead").Rows);
        Assert.Equal(64, fits.Single(fit => fit.Name == "wind").Rows);
        Assert.Equal(new[] { "wind.noun", "wind.verb", "wound.noun" }, fits.Single(fit => fit.Name == "wind").Model!.ReadingIds.ToArray());
    }

    /// <summary>Proves a group without a row that carries signal gives an empty fit instead of an error.</summary>
    [Fact]
    public void HeteronymTrainer_FitGroup_GroupWithoutRows_GivesAnEmptyFit()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var trainer = new HeteronymTrainer(corpus, Settings, ConceptPrior.None(ConceptCatalog.Embedded));
        Assert.True(corpus.Inventory.TryGetReadingIndex("bass.fish", out var bass));

        // Act
        var fit = trainer.FitGroup(corpus.Inventory.GroupOf(bass));

        // Assert
        Assert.Equal("bass", fit.Name);
        Assert.Equal(0, fit.Rows);
        Assert.Equal(0, fit.StoredWeights);
        Assert.Null(fit.Model);
        Assert.True(fit.Converged);
        Assert.DoesNotContain(corpus.Inventory.GroupOf(bass), trainer.TrainedGroups);
    }

    /// <summary>Proves a model fitted this way scores the unseen development patterns of every word correctly.</summary>
    [Fact]
    public void HeteronymTrainer_Train_Fixture_DecidesTheDevelopmentPatternsOfEveryWord()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(corpus, Settings);

        // Act
        var model = ModelSelection.Train(corpus, Settings, prior);

        // Assert
        Assert.Equal(model.Result.DevAllRows, model.Result.DevAllCorrect);
        Assert.Equal(20, model.Result.DevAllRows);
    }

    /// <summary>Proves two trainings from separately loaded corpora give identical stored weights and identical images.</summary>
    [Fact]
    public void HeteronymTrainer_Train_TwiceFromSeparateLoads_GivesIdenticalWeights()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var first = TrainingCorpus.Load(fixture.Root);
        var second = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(first, Settings);

        // Act
        var one = ModelSelection.Train(first, Settings, prior);
        var two = ModelSelection.Train(second, Settings, prior);

        // Assert
        Assert.Equal(one.UncompressedImage, two.UncompressedImage);
        Assert.Equal(one.Fit.Groups.Select(group => group.WeightsSha256), two.Fit.Groups.Select(group => group.WeightsSha256));
    }

    /// <summary>Proves the fit does not depend on the culture of the running thread.</summary>
    [Fact]
    public void HeteronymTrainer_Train_UnderAnotherCulture_GivesIdenticalWeights()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(corpus, Settings);
        var expected = ModelSelection.Train(corpus, Settings, prior).UncompressedImage;
        var saved = CultureInfo.CurrentCulture;

        // Act
        byte[] actual;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            actual = ModelSelection.Train(corpus, Settings, prior).UncompressedImage;
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }

        // Assert
        Assert.Equal(expected, actual);
    }

    /// <summary>
    ///     Proves exactly what a training file with its rows in another order changes and what it does not. The fitted weights are
    ///     row-order independent: every group's weights and the prior are identical. The artifacts carry the SHA-256 of the exact bytes
    ///     of <c>train.tsv</c> (honest provenance of the input), so the data hash, the model image hash and the recorded inputs differ, and the
    ///     two whole images differ in the 32 bytes of the header's data hash and nowhere else: the rest of the header and the whole payload
    ///     (the group tables and the prior weights) are byte for byte equal, compressed or not. Retraining from the very same bytes gives
    ///     whole artifacts that are byte-identical.
    /// </summary>
    [Fact]
    public void HeteronymTrainer_Train_ReorderedTrainingFile_GivesTheSameWeightsUnderAnotherDataHash()
    {
        // Arrange: the original file, the same bytes loaded again, and the file with its rows reversed
        const int dataHashOffset = 64;
        using var fixture = new GroupedCorpusFixture();
        var original = TrainingCorpus.Load(fixture.Root);
        var sameBytes = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(original, Settings);
        var expected = new HeteronymTrainer(original, Settings, prior).Train();
        var originalModel = ModelSelection.Train(original, Settings, prior);
        var sameBytesModel = ModelSelection.Train(sameBytes, Settings, prior);
        fixture.SaveTrainReversed();
        var reordered = TrainingCorpus.Load(fixture.Root);

        // Act
        var actual = new HeteronymTrainer(reordered, Settings, prior).Train();
        var reorderedModel = ModelSelection.Train(reordered, Settings, prior);

        // Assert: the same bytes retrain to byte-identical whole artifacts
        Assert.Equal(originalModel.UncompressedImage, sameBytesModel.UncompressedImage);
        Assert.Equal(originalModel.CompressedImage, sameBytesModel.CompressedImage);
        Assert.Equal(originalModel.Result.ImageSha256, sameBytesModel.Result.ImageSha256);
        Assert.Equal(originalModel.Inputs.DataSha256, sameBytesModel.Inputs.DataSha256);

        // Assert: the weights do not depend on the row order, and neither does the prior fitted from the rows
        Assert.Equal(expected.Select(fit => fit.WeightsSha256), actual.Select(fit => fit.WeightsSha256));
        Assert.Equal(prior.Serialize(), ConceptPriorTrainer.Fit(reordered, Settings).Serialize());

        // Assert: the data hash is that of the exact file bytes, so it differs, and so do the recorded inputs and the image hash
        Assert.NotEqual(original.DataSha256, reordered.DataSha256);
        Assert.NotEqual(originalModel.Inputs.DataSha256, reorderedModel.Inputs.DataSha256);
        Assert.NotEqual(originalModel.Result.ImageSha256, reorderedModel.Result.ImageSha256);
        Assert.NotEqual(originalModel.UncompressedImage, reorderedModel.UncompressedImage);

        // Assert: the images differ in the header's data hash alone; the payload with every group table and the prior weights is identical
        foreach (var (before, after) in new[]
        {
            (originalModel.UncompressedImage, reorderedModel.UncompressedImage),
            (originalModel.CompressedImage, reorderedModel.CompressedImage),
        })
        {
            Assert.Equal(before.Length, after.Length);
            Assert.Equal(original.DataSha256Bytes, before[dataHashOffset..(dataHashOffset + ModelBinaryFormat.ManifestLength)]);
            Assert.Equal(reordered.DataSha256Bytes, after[dataHashOffset..(dataHashOffset + ModelBinaryFormat.ManifestLength)]);
            Assert.Equal(before[..dataHashOffset], after[..dataHashOffset]);
            Assert.Equal(before[(dataHashOffset + ModelBinaryFormat.ManifestLength)..ModelBinaryFormat.HeaderLength], after[(dataHashOffset + ModelBinaryFormat.ManifestLength)..ModelBinaryFormat.HeaderLength]);
            Assert.Equal(before[ModelBinaryFormat.HeaderLength..], after[ModelBinaryFormat.HeaderLength..]);
        }
    }

    /// <summary>
    ///     Proves isolation: removing rows of one word and adding rows to another changes the stored weights of those two groups
    ///     only; every other group's weights, and the integer scores of all its rows, are bit-identical.
    /// </summary>
    [Fact]
    public void HeteronymTrainer_Train_EditsOfTwoWords_ChangeOnlyThoseGroups()
    {
        // Arrange: the baseline, and a corpus without 8 record rows and with 4 more lead verb rows (one natural)
        using var fixture = new GroupedCorpusFixture();
        var baseline = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(baseline, Settings);
        var before = new HeteronymTrainer(baseline, Settings, prior).Train();
        fixture.TrainRows.RemoveAll(row => row[0].StartsWith("record-v0", StringComparison.Ordinal));
        fixture.TrainRows.Add(GroupedCorpusFixture.Row("lead-x1", "lead.verb", "Soon they will lead the club.", "lead"));
        fixture.TrainRows.Add(GroupedCorpusFixture.Row("lead-x2", "lead.verb", "Maybe I lead the choir.", "lead"));
        fixture.TrainRows.Add(GroupedCorpusFixture.Row("lead-x3", "lead.noun", "A heavy lead ring fell.", "lead"));
        fixture.TrainRows.Add(GroupedCorpusFixture.Row("lead-x4", "lead.verb", "Can you lead the band?", "lead", "harvest-masc", "train"));
        fixture.Save();
        var edited = TrainingCorpus.Load(fixture.Root);

        // Act
        var after = new HeteronymTrainer(edited, Settings, prior).Train();

        // Assert: the edited groups differ, the other group is bit-identical
        Assert.Equal(before.Select(fit => fit.Name), after.Select(fit => fit.Name));
        foreach (var (was, now) in before.Zip(after))
        {
            Assert.Equal(was.Name is "wind", was.WeightsSha256 == now.WeightsSha256);
            if (was.Name == "wind")
            {
                Assert.Equal(was.Model!.Weights, now.Model!.Weights);
            }
        }

        // Assert: the integer scores of every row of the untouched group are identical, and so are its decisions
        var oldClassifier = new HeteronymClassifier(baseline.Inventory, TrainedModels.Build(before, prior, Settings));
        var newClassifier = new HeteronymClassifier(edited.Inventory, TrainedModels.Build(after, prior, Settings));
        var (scored, different) = TrainedModels.CompareScores(
            baseline.Train.Concat(baseline.Dev).Where(row => baseline.Inventory.GroupName(row.Group) == "wind"),
            oldClassifier,
            newClassifier);
        Assert.True(scored > 60);
        Assert.Equal(0, different);
    }

    /// <summary>Proves the lemmas that share a form are one group: editing the <c>wound</c> rows changes the weights of the whole group <c>wind</c> and no other.</summary>
    [Fact]
    public void HeteronymTrainer_Train_EditOfASharedFormLemma_ChangesTheWholeGroupOnly()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var baseline = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(baseline, Settings);
        var before = new HeteronymTrainer(baseline, Settings, prior).Train();
        fixture.TrainRows.RemoveAll(row => row[0].StartsWith("wound-n00", StringComparison.Ordinal));
        fixture.Save();

        // Act
        var after = new HeteronymTrainer(TrainingCorpus.Load(fixture.Root), Settings, prior).Train();

        // Assert
        Assert.True(baseline.Inventory.TryGetReadingIndex("wind.noun", out var wind));
        Assert.True(baseline.Inventory.TryGetReadingIndex("wound.noun", out var wound));
        Assert.Equal(baseline.Inventory.GroupOf(wind), baseline.Inventory.GroupOf(wound));
        foreach (var (was, now) in before.Zip(after))
        {
            Assert.Equal(was.Name != "wind", was.WeightsSha256 == now.WeightsSha256);
        }
    }

    /// <summary>Proves the development rows are not an input of the weights.</summary>
    [Fact]
    public void HeteronymTrainer_Train_DevelopmentRowsChange_LeavesTheWeightsUnchanged()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var baseline = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(baseline, Settings);
        var before = new HeteronymTrainer(baseline, Settings, prior).Train();
        fixture.DevRows.Clear();
        fixture.DevRows.Add(GroupedCorpusFixture.Row("dev-only", "lead.noun", "A lead cap broke.", "lead", "harvest-masc", "dev"));
        fixture.Save();

        // Act
        var corpus = TrainingCorpus.Load(fixture.Root);
        var after = new HeteronymTrainer(corpus, Settings, prior).Train();

        // Assert
        Assert.Equal(before.Select(fit => fit.WeightsSha256), after.Select(fit => fit.WeightsSha256));
        Assert.Equal(prior.Serialize(), ConceptPriorTrainer.Fit(corpus, Settings).Serialize());
    }

    /// <summary>Proves the frozen prior is an input of the fit: with it the groups of the roles it covers are fitted around its offsets.</summary>
    [Fact]
    public void HeteronymTrainer_Train_WithPrior_FitsAroundTheOffsets()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPriorTrainer.Fit(corpus, Settings);
        Assert.True(prior.Count > 0);

        // Act
        var without = new HeteronymTrainer(corpus, Settings, ConceptPrior.None(ConceptCatalog.Embedded)).Train();
        var with = new HeteronymTrainer(corpus, Settings, prior).Train();

        // Assert: the shared layer carries part of the evidence, so the per-word weights differ
        Assert.NotEqual(without.Select(fit => fit.WeightsSha256), with.Select(fit => fit.WeightsSha256));
    }

    /// <summary>Proves a solver that does not converge within the limit is a hard error that names the groups, while a single group fit reports it without throwing.</summary>
    [Fact]
    public void HeteronymTrainer_Train_TooFewIterations_ThrowsAndNamesTheGroups()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var trainer = new HeteronymTrainer(corpus, Settings with { MaxIterations = 1 }, ConceptPrior.None(ConceptCatalog.Embedded));

        // Act
        var error = Assert.Throws<InvalidDataException>(() => trainer.Train());
        var single = trainer.FitGroup(trainer.TrainedGroups[0]);

        // Assert
        Assert.Contains("did not reach the gradient tolerance", error.Message, StringComparison.Ordinal);
        Assert.Contains("lead", error.Message, StringComparison.Ordinal);
        Assert.Equal(SolverStop.IterationLimit, single.Stop);
        Assert.False(single.Converged);
    }

    /// <summary>Proves the stored integer is the rounded scaled weight: halves away from zero, clamped without -32768, pruned at the threshold.</summary>
    [Theory]
    [InlineData(1.0, 1000.0, 0, 1000)]
    [InlineData(0.0015, 1000.0, 0, 2)]
    [InlineData(-0.0015, 1000.0, 0, -2)]
    [InlineData(0.0004, 1000.0, 0, 0)]
    [InlineData(0.03, 1000.0, 30, 0)]
    [InlineData(0.031, 1000.0, 30, 31)]
    [InlineData(-0.031, 1000.0, 30, -31)]
    [InlineData(-0.03, 1000.0, 30, 0)]
    [InlineData(100.0, 1254.4, 30, 32767)]
    [InlineData(-100.0, 1254.4, 30, -32767)]
    [InlineData(1e6, 1000.0, 30, 32767)]
    [InlineData(-1e6, 1000.0, 30, -32767)]
    [InlineData(2147483.0, 1000.0, 30, 32767)]
    public void HeteronymTrainer_Quantize_Cases_GiveTheStoredInteger(double weight, double unit, int prune, int expected) =>
        Assert.Equal(expected, HeteronymTrainer.Quantize(weight, unit, prune));

    /// <summary>
    ///     Proves finite operands whose product overflows to an infinity, or is far beyond the stored range, are rejected with a
    ///     clear exception and are not silently clamped to the largest stored weight.
    /// </summary>
    [Theory]
    [InlineData(double.MaxValue, 64.0)]
    [InlineData(-double.MaxValue, 64.0)]
    [InlineData(1e300, 1e300)]
    [InlineData(1e300, -1e300)]
    [InlineData(64.0, double.MaxValue)]
    [InlineData(1e300, 1000.0)]
    [InlineData(-1e300, 1000.0)]
    [InlineData(1e9, 1000.0)]
    [InlineData(2147484.0, 1000.0)]
    public void HeteronymTrainer_Quantize_FiniteOperandsWithAnOverflowingProduct_Throws(double weight, double unit)
    {
        // Act
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => HeteronymTrainer.Quantize(weight, unit, 30));

        // Assert
        Assert.Equal("weight", error.ParamName);
        Assert.Contains("scaled weight", error.Message, StringComparison.Ordinal);
        Assert.True(double.IsFinite(weight) && double.IsFinite(unit));
    }

    /// <summary>Proves a NaN or an infinite weight (or unit) is rejected with a clear exception instead of being clamped or stored.</summary>
    [Theory]
    [InlineData(double.NaN, 1000.0, "weight")]
    [InlineData(double.PositiveInfinity, 1000.0, "weight")]
    [InlineData(double.NegativeInfinity, 1000.0, "weight")]
    [InlineData(1.0, double.NaN, "unit")]
    [InlineData(1.0, double.PositiveInfinity, "unit")]
    public void HeteronymTrainer_Quantize_NonFiniteInput_Throws(double weight, double unit, string parameter)
    {
        // Act
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => HeteronymTrainer.Quantize(weight, unit, 30));

        // Assert
        Assert.Equal(parameter, error.ParamName);
        Assert.Contains("must be finite", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves the canonical row order is by content: id first, then reading, sentence, span and source; and it does not depend on where a row stood.</summary>
    [Fact]
    public void HeteronymTrainer_CompareRows_ByContent_IgnoresFilePosition()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var rows = corpus.Train.Where(row => row.IsAligned).ToList();
        var forward = rows.ToList();
        var backward = Enumerable.Reverse(rows).ToList();

        // Act
        forward.Sort(HeteronymTrainer.CompareRows);
        backward.Sort(HeteronymTrainer.CompareRows);

        // Assert
        Assert.Equal(forward.Select(row => row.Row.Id), backward.Select(row => row.Row.Id));
        Assert.Equal(forward.Select(row => row.Row.Id).Order(StringComparer.Ordinal), forward.Select(row => row.Row.Id));
        Assert.Equal(0, HeteronymTrainer.CompareRows(rows[0], rows[0]));
        Assert.Throws<ArgumentNullException>(() => HeteronymTrainer.CompareRows(null!, rows[0]));
    }

    /// <summary>Proves rows equal in id differ by reading, sentence, span and source, in that order.</summary>
    [Fact]
    public void HeteronymTrainer_CompareRows_EqualIds_FallsBackToTheOtherContent()
    {
        // Arrange
        PreparedRow Make(string reading, string sentence, string word, string source) =>
            RowPreparer.Prepare(new LabeledRow("same", reading, sentence, sentence.IndexOf(word, StringComparison.Ordinal), sentence.IndexOf(word, StringComparison.Ordinal) + word.Length, source), ReadingInventory.Default, PartOfSpeechAdapter.Shared, keepContext: false);
        var byReading = (Make("lead.guide", "We lead the team.", "lead", "synthetic"), Make("lead.metal", "We lead the team.", "lead", "synthetic"));
        var bySentence = (Make("lead.guide", "We lead the team.", "lead", "synthetic"), Make("lead.guide", "We lead the club.", "lead", "synthetic"));
        var bySource = (Make("lead.guide", "We lead the team.", "lead", "synthetic"), Make("lead.guide", "We lead the team.", "lead", "synthetic-v2"));

        // Act / Assert
        Assert.True(HeteronymTrainer.CompareRows(byReading.Item1, byReading.Item2) < 0);
        Assert.True(HeteronymTrainer.CompareRows(bySentence.Item2, bySentence.Item1) < 0);
        Assert.True(HeteronymTrainer.CompareRows(bySource.Item1, bySource.Item2) < 0);
    }

    /// <summary>Proves the trainer rejects a missing argument, settings out of range, and a prior stored with another scale.</summary>
    [Fact]
    public void HeteronymTrainer_Constructor_InvalidArguments_Throws()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var none = ConceptPrior.None(ConceptCatalog.Embedded);
        var concept = ConceptCatalog.Embedded.Concepts.First(item => !item.IsWordScope).Name;
        var stored = new ConceptPrior(ConceptCatalog.Embedded, 32, 19.6f, [new PriorWeight("noun", concept, 7)]);

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => new HeteronymTrainer(null!, Settings, none));
        Assert.Throws<ArgumentNullException>(() => new HeteronymTrainer(corpus, null!, none));
        Assert.Throws<ArgumentNullException>(() => new HeteronymTrainer(corpus, Settings, null!));
        Assert.Throws<InvalidDataException>(() => new HeteronymTrainer(corpus, Settings with { NaturalWeight = 0 }, none));
        Assert.Contains("scale 32", Assert.Throws<InvalidDataException>(() => new HeteronymTrainer(corpus, Settings, stored)).Message, StringComparison.Ordinal);
    }
}
