using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="FitSettings"/> and <see cref="Regularization"/>: the regularization classes of the feature
///     families, the pinned recipe and the validation of every setting.
/// </summary>
public sealed class FitSettingsTests
{
    /// <summary>Proves every feature family maps to the strength of its class: structure and part of speech share one.</summary>
    [Fact]
    public void Regularization_For_EveryFeatureFamily_ReturnsTheStrengthOfItsClass()
    {
        // Arrange
        var lambdas = new Regularization(Lexical: 0.5, Structure: 1.5, Concept: 0.25, Bias: 0.0625, Prior: 3.0);

        // Act / Assert
        Assert.Equal(0.0625, lambdas.For(FeatureKind.Bias));
        Assert.Equal(0.5, lambdas.For(FeatureKind.Lexical));
        Assert.Equal(1.5, lambdas.For(FeatureKind.Structure));
        Assert.Equal(1.5, lambdas.For(FeatureKind.Pos));
        Assert.Equal(0.25, lambdas.For(FeatureKind.Concept));
        Assert.Throws<ArgumentOutOfRangeException>(() => lambdas.For((FeatureKind)99));
    }

    /// <summary>Proves the extractor's template table sends each template to the class the recipe names, so the classes follow the feature-set definition.</summary>
    [Fact]
    public void Regularization_For_TemplatesOfTheExtractor_FollowTheFeatureKindTable()
    {
        // Arrange
        var lambdas = Regularization.Default;

        // Act / Assert: a word template, a shape template, a tagger template, the bias and a concept
        Assert.Equal(lambdas.Lexical, lambdas.For(HeteronymFeatureExtractor.KindOf(HeteronymFeatureExtractor.TplWord)));
        Assert.Equal(lambdas.Lexical, lambdas.For(HeteronymFeatureExtractor.KindOf(HeteronymFeatureExtractor.TplBag)));
        Assert.Equal(lambdas.Structure, lambdas.For(HeteronymFeatureExtractor.KindOf(HeteronymFeatureExtractor.TplClass)));
        Assert.Equal(lambdas.Structure, lambdas.For(HeteronymFeatureExtractor.KindOf(HeteronymFeatureExtractor.TplTargetUpos)));
        Assert.Equal(lambdas.Bias, lambdas.For(HeteronymFeatureExtractor.KindOf(HeteronymFeatureExtractor.TplBias)));
        Assert.Equal(lambdas.Concept, lambdas.For(HeteronymFeatureExtractor.KindOf(HeteronymFeatureExtractor.ConceptTemplate)));
    }

    /// <summary>Proves the pinned recipe: scale 64, temperature 392 / 20 = 19.6, prune 30, natural weight 2, the strengths chosen on the development set, and the unit is the scale times the stored float temperature.</summary>
    [Fact]
    public void FitSettings_Default_IsThePinnedRecipe()
    {
        // Arrange / Act
        var settings = FitSettings.Default;

        // Assert
        settings.Validate();
        Assert.Equal(64, settings.Scale);
        Assert.Equal(19.6f, settings.Temperature);
        Assert.Equal(64.0 * 19.6f, settings.Unit);
        Assert.Equal(30, settings.PruneThreshold);
        Assert.Equal(2, settings.NaturalWeight);
        Assert.Equal(new Regularization(0.5, 1.0, 0.3, 0.1, 10.0), settings.Lambdas);
        Assert.Equal(2000, settings.MaxIterations);
        Assert.Equal(1e-4, settings.Tolerance);
        Assert.Equal(ConceptCatalog.Version, settings.ConceptsVersion);
    }

    /// <summary>Proves each out-of-range setting is rejected with a message that names it.</summary>
    [Theory]
    [InlineData(0, "scale")]
    [InlineData(1_000_001, "scale")]
    public void FitSettings_Validate_ScaleOutOfRange_Throws(int scale, string name)
    {
        // Arrange
        var settings = FitSettings.Default with { Scale = scale };

        // Act
        var error = Assert.Throws<InvalidDataException>(settings.Validate);

        // Assert
        Assert.Contains(name, error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves every other setting is range checked and named in its message.</summary>
    [Fact]
    public void FitSettings_Validate_OtherSettingsOutOfRange_ThrowAndNameTheSetting()
    {
        // Arrange
        var bad = new (FitSettings Settings, string Name)[]
        {
            (FitSettings.Default with { TemperatureStep = 0 }, "temperatureStep"),
            (FitSettings.Default with { TemperatureDivisor = 0 }, "temperatureDivisor"),
            (FitSettings.Default with { PruneThreshold = -1 }, "pruneThreshold"),
            (FitSettings.Default with { PruneThreshold = 1_001 }, "pruneThreshold"),
            (FitSettings.Default with { NaturalWeight = 0 }, "naturalWeight"),
            (FitSettings.Default with { MaxIterations = 0 }, "maxIterations"),
            (FitSettings.Default with { Tolerance = 0 }, "tolerance"),
            (FitSettings.Default with { Tolerance = double.NaN }, "tolerance"),
            (FitSettings.Default with { ConceptsVersion = 0 }, "conceptsVersion"),
            (FitSettings.Default with { ConceptsVersion = 65_536 }, "conceptsVersion"),
            (FitSettings.Default with { Lambdas = Regularization.Default with { Lexical = 0 } }, "Lexical"),
            (FitSettings.Default with { Lambdas = Regularization.Default with { Structure = -1 } }, "Structure"),
            (FitSettings.Default with { Lambdas = Regularization.Default with { Concept = double.NaN } }, "Concept"),
            (FitSettings.Default with { Lambdas = Regularization.Default with { Bias = double.PositiveInfinity } }, "Bias"),
            (FitSettings.Default with { Lambdas = Regularization.Default with { Prior = 0 } }, "Prior"),
        };

        // Act / Assert
        foreach (var (settings, name) in bad)
        {
            var error = Assert.Throws<InvalidDataException>(settings.Validate);
            Assert.Contains(name, error.Message, StringComparison.Ordinal);
        }
    }
}
