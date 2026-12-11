using System.Globalization;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="FitOverrides"/>: the text form of the experiment overrides, their invariant parsing and their
///     application to the fit recipe.
/// </summary>
public sealed class FitOverridesTests
{
    /// <summary>Proves every override name is known, and the removed options of the previous trainer and the temperature are not.</summary>
    [Fact]
    public void FitOverrides_IsOverride_KnownAndRemovedNames_AreTold()
    {
        // Act / Assert
        foreach (var name in FitOverrides.Names)
        {
            Assert.True(FitOverrides.IsOverride(name), name);
        }

        Assert.Equal(10, FitOverrides.Names.Count);
        foreach (var other in new[] { "--seed", "--hash-bits", "--max-epochs", "--row-order", "--temperature", "--data", "--scale=1", "scale" })
        {
            Assert.False(FitOverrides.IsOverride(other), other);
        }
    }

    /// <summary>Proves the whole-number settings accept digits only and the real-number settings accept a non-negative decimal.</summary>
    [Theory]
    [InlineData("--scale", "64", true)]
    [InlineData("--scale", "6.4", false)]
    [InlineData("--prune", "-1", false)]
    [InlineData("--prune", "+1", false)]
    [InlineData("--natural-weight", "1,000", false)]
    [InlineData("--max-iterations", "99999999999", false)]
    [InlineData("--lambda-lexical", "0.5", true)]
    [InlineData("--lambda-lexical", "1e-1", true)]
    [InlineData("--lambda-lexical", ".5", true)]
    [InlineData("--lambda-lexical", "-0.5", false)]
    [InlineData("--lambda-lexical", "0,5", false)]
    [InlineData("--lambda-lexical", "1.5e999", false)]
    [InlineData("--lambda-lexical", "NaN", false)]
    [InlineData("--tolerance", "1E-5", true)]
    [InlineData("--tolerance", "abc", false)]
    public void FitOverrides_Check_Text_AcceptsOnlyTheFormOfTheSetting(string name, string value, bool accepted)
    {
        // Act
        var problem = FitOverrides.Check(name, value);

        // Assert
        Assert.Equal(accepted, problem is null);
        if (!accepted)
        {
            Assert.Contains(name, problem);
        }
    }

    /// <summary>Proves each override changes exactly its own setting of the recipe, and the others keep their value.</summary>
    [Fact]
    public void FitOverrides_Apply_EachOverride_ChangesOnlyItsSetting()
    {
        // Arrange
        var overrides = new Dictionary<string, string>
        {
            ["--scale"] = "32",
            ["--prune"] = "10",
            ["--natural-weight"] = "2",
            ["--max-iterations"] = "900",
            ["--tolerance"] = "0.001",
            ["--lambda-lexical"] = "0.75",
            ["--lambda-structure"] = "2",
            ["--lambda-concept"] = "0.125",
            ["--lambda-bias"] = "0.5",
            ["--lambda-prior"] = "10",
        };

        // Act
        var settings = FitOverrides.Apply(FitSettings.Default, overrides);

        // Assert
        Assert.Equal(32, settings.Scale);
        Assert.Equal(10, settings.PruneThreshold);
        Assert.Equal(2, settings.NaturalWeight);
        Assert.Equal(900, settings.MaxIterations);
        Assert.Equal(0.001, settings.Tolerance);
        Assert.Equal(new Regularization(0.75, 2, 0.125, 0.5, 10), settings.Lambdas);
        Assert.Equal(FitSettings.Default.TemperatureStep, settings.TemperatureStep);
        Assert.Equal(FitSettings.Default.TemperatureDivisor, settings.TemperatureDivisor);
        Assert.Equal(FitSettings.Default.ConceptsVersion, settings.ConceptsVersion);
        Assert.Equal(FitSettings.Default, FitOverrides.Apply(FitSettings.Default, new Dictionary<string, string>()));
    }

    /// <summary>Proves the numbers are read with the invariant culture: a culture whose decimal separator is a comma does not change a value.</summary>
    [Fact]
    public void FitOverrides_Apply_UnderAnotherCulture_UsesTheInvariantCulture()
    {
        // Arrange
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            // Act
            var settings = FitOverrides.Apply(FitSettings.Default, new Dictionary<string, string> { ["--lambda-lexical"] = "0.75", ["--tolerance"] = "1e-5" });

            // Assert
            Assert.Equal(0.75, settings.Lambdas.Lexical);
            Assert.Equal(1e-5, settings.Tolerance);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Proves an out-of-range value is rejected with the setting's name, and an unknown name and null arguments are refused.</summary>
    [Fact]
    public void FitOverrides_Apply_InvalidInput_Throws()
    {
        // Act / Assert
        var range = Assert.Throws<InvalidDataException>(() => FitOverrides.Apply(FitSettings.Default, new Dictionary<string, string> { ["--scale"] = "0" }));
        Assert.Contains("scale", range.Message);
        var lambda = Assert.Throws<InvalidDataException>(() => FitOverrides.Apply(FitSettings.Default, new Dictionary<string, string> { ["--lambda-bias"] = "0" }));
        Assert.Contains("Bias", lambda.Message);
        Assert.Throws<InvalidDataException>(() => FitOverrides.Apply(FitSettings.Default, new Dictionary<string, string> { ["--seed"] = "1" }));
        Assert.Throws<ArgumentNullException>(() => FitOverrides.Apply(null!, new Dictionary<string, string>()));
        Assert.Throws<ArgumentNullException>(() => FitOverrides.Apply(FitSettings.Default, null!));
    }
}
