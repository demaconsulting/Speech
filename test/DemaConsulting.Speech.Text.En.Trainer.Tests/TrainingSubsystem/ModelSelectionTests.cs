using System.Security.Cryptography;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="ModelSelection"/>: the model images built from the per-headword fit, the pinned calibration
///     temperature, and the development accuracy the training reports.
/// </summary>
public sealed class ModelSelectionTests
{
    /// <summary>The recipe without pruning, so the tiny corpus keeps its weights.</summary>
    private static readonly FitSettings Small = FitSettings.Default with { PruneThreshold = 0, NaturalWeight = 1 };

    /// <summary>Proves the calibration temperature is the pinned value of the recipe, stored in the image, whatever the data say.</summary>
    [Fact]
    public void ModelSelection_Train_Fixture_StoresThePinnedTemperatureAndScale()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act
        var model = ModelSelection.Train(corpus, Small, ConceptPrior.None(ConceptCatalog.Embedded));

        // Assert
        var loaded = HeteronymModel.Load(model.CompressedImage);
        Assert.Equal(19.6f, model.Result.Temperature);
        Assert.Equal(392, model.Result.TemperatureStep);
        Assert.Equal(19.6f, loaded.Temperature);
        Assert.Equal(64f, loaded.Scale);
        Assert.Equal(1, model.Result.SelectedEpochs);
    }

    /// <summary>Proves the model separates the clear patterns of the fixture: every development row is decided correctly, and the counts are reported.</summary>
    [Fact]
    public void ModelSelection_Train_Fixture_ReportsTheDevelopmentAccuracy()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act
        var model = ModelSelection.Train(corpus, Small, ConceptPrior.None(ConceptCatalog.Embedded));

        // Assert
        Assert.Equal(8, model.Result.DevNaturalRows);
        Assert.Equal(8, model.Result.DevAllRows);
        Assert.Equal(8, model.Result.DevAllCorrect);
        Assert.Equal(8, model.Result.DevNaturalCorrect);
        Assert.Equal([new EpochScore(1, 8, 8)], model.Epochs.ToArray());
        Assert.True(model.Result.DevNaturalNllMicro > 0);
    }

    /// <summary>Proves the same corpus and settings give byte-identical uncompressed images, and that both images of a model hold the same weights, the versions and the hash of the image.</summary>
    [Fact]
    public void ModelSelection_Train_SameInputsTwice_GivesIdenticalImages()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var prior = ConceptPrior.None(ConceptCatalog.Embedded);

        // Act
        var first = ModelSelection.Train(corpus, Small, prior);
        var second = ModelSelection.Train(corpus, Small, prior);
        var loaded = HeteronymModel.Load(first.CompressedImage);

        // Assert
        Assert.Equal(first.UncompressedImage, second.UncompressedImage);
        Assert.Equal(first.Result, second.Result);
        Assert.Equal(first.UncompressedImage, HeteronymModelWriter.ToUncompressedImage(first.CompressedImage));
        Assert.Equal(first.Result.WeightCount, loaded.WeightCount);
        Assert.Equal(ModelSelection.TrainerVersion, loaded.TrainerVersion);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(first.UncompressedImage)).ToLowerInvariant(), first.Result.ImageSha256);
        Assert.Equal(first.Fit.Groups.Sum(group => group.StoredWeights), first.Result.WeightCount);
        Assert.Equal(0, first.Fit.FailedGroups);
        Assert.Equal(1, first.Fit.GroupCount);
        Assert.True(first.Fit.MaxIterations > 0);
    }

    /// <summary>Proves the interim bridge for the previous settings trains the pinned recipe with no prior.</summary>
    [Fact]
    public void ModelSelection_Train_PreviousSettings_TrainsThePinnedRecipeWithoutPrior()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act
        var bridged = ModelSelection.Train(corpus, TrainingSettings.Default);
        var direct = ModelSelection.Train(corpus, FitSettings.Default, ConceptPrior.None(ConceptCatalog.Embedded));

        // Assert
        Assert.Equal(direct.UncompressedImage, bridged.UncompressedImage);
        Assert.Equal(0, HeteronymModel.Load(bridged.CompressedImage).PriorCount);
    }

    /// <summary>Proves the prior is stored in the image, and that a prior stored with other settings is refused.</summary>
    [Fact]
    public void ModelSelection_Train_WithPrior_StoresThePriorInTheImage()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var settings = Small with { PruneThreshold = 0 };
        var prior = ConceptPriorTrainer.Fit(corpus, settings);
        Assert.True(prior.Count > 0);

        // Act
        var model = ModelSelection.Train(corpus, settings, prior);
        var loaded = HeteronymModel.Load(model.UncompressedImage);

        // Assert
        Assert.Equal(prior.Count, loaded.PriorCount);
        Assert.Equal(prior.Count, model.Fit.PriorWeightCount);
        Assert.Throws<InvalidDataException>(() => ModelSelection.Train(corpus, settings with { Scale = 32 }, prior));
    }

    /// <summary>Proves that without development rows the counts are zero and the loss is zero.</summary>
    [Fact]
    public void ModelSelection_Train_NoDevRows_ReportsZeroCounts()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        fixture.Write("dev.tsv", string.Join('\n', fixture.Read("dev.tsv").Split('\n').Take(1)) + "\n");
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act
        var model = ModelSelection.Train(corpus, Small, ConceptPrior.None(ConceptCatalog.Embedded));

        // Assert
        Assert.Equal(0, model.Result.DevAllRows);
        Assert.Equal(0, model.Result.DevNaturalRows);
        Assert.Equal(0, model.Result.DevNaturalNllMicro);
        Assert.Equal(19.6f, model.Result.Temperature);
    }

    /// <summary>Proves without natural development rows the loss is taken over all development rows.</summary>
    [Fact]
    public void ModelSelection_Train_NoNaturalDevRows_CalibratesOnAllDevRows()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        fixture.Write("dev.tsv", string.Join('\n', fixture.Read("dev.tsv").Split('\n').Take(1)) + "\n");
        fixture.AppendRow("dev.tsv", "syn-d1", "lead.verb", "We lead the team again.", "lead", "synthetic");
        fixture.AppendRow("dev.tsv", "syn-d2", "lead.noun", "That lead pipe is old.", "lead", "synthetic");
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act
        var model = ModelSelection.Train(corpus, Small, ConceptPrior.None(ConceptCatalog.Embedded));

        // Assert
        Assert.Equal(0, model.Result.DevNaturalRows);
        Assert.Equal(2, model.Result.DevAllRows);
        Assert.True(model.Result.DevNaturalNllMicro > 0);
    }

    /// <summary>Proves the inputs record counts the rows the corpus holds.</summary>
    [Fact]
    public void ModelSelection_BuildInputs_Fixture_CountsTheRows()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act
        var inputs = ModelSelection.BuildInputs(corpus);

        // Assert
        Assert.Equal(corpus.DataSha256, inputs.DataSha256);
        Assert.Equal(HeteronymFeatureExtractor.FeatureSetVersion, inputs.FeatureSetVersion);
        Assert.Equal(corpus.Train.Count, inputs.TrainRows);
        Assert.Equal(corpus.Train.Count(row => row.IsAligned && row.IsAmbiguous), inputs.TrainUsed);
        Assert.Throws<ArgumentNullException>(() => ModelSelection.BuildInputs(null!));
    }

    /// <summary>Proves invalid settings and missing arguments are rejected.</summary>
    [Fact]
    public void ModelSelection_Train_InvalidArguments_Throws()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var none = ConceptPrior.None(ConceptCatalog.Embedded);

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => ModelSelection.Train(corpus, Small with { NaturalWeight = 0 }, none));
        Assert.Throws<InvalidDataException>(() => ModelSelection.Train(corpus, TrainingSettings.Default with { Scale = 0 }));
        Assert.Throws<ArgumentNullException>(() => ModelSelection.Train(null!, Small, none));
        Assert.Throws<ArgumentNullException>(() => ModelSelection.Train(corpus, (FitSettings)null!, none));
        Assert.Throws<ArgumentNullException>(() => ModelSelection.Train(corpus, Small, null!));
        Assert.Throws<ArgumentNullException>(() => ModelSelection.Train(null!, TrainingSettings.Default));
        Assert.Throws<ArgumentNullException>(() => ModelSelection.Train(corpus, (TrainingSettings)null!));
    }
}
