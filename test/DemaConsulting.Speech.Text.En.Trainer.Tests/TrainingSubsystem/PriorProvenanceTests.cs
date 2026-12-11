using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="PriorProvenance"/>: the evidence a frozen prior carries about what it was fitted with and from, its
///     validation, how it is built for a fit, when it can be recomputed and which recipes it accepts.
/// </summary>
public sealed class PriorProvenanceTests
{
    /// <summary>A valid provenance of the default recipe.</summary>
    private static readonly PriorProvenance Valid = new(
        FitSettings.Default.ConceptsVersion, "0.1.0", 2, 3, FitSettings.Default.Lambdas.Prior, FitSettings.Default.PruneThreshold, FitSettings.Default.NaturalWeight, new string('a', 64), 1, 2, 5000);

    /// <summary>Proves a valid provenance passes, including the empty-prior evidence (no row scored, zero basis points) and the longest tagger version.</summary>
    [Fact]
    public void PriorProvenance_Validate_ValidProvenance_Passes()
    {
        // Act / Assert
        Valid.Validate();
        (Valid with { LemmaCvCorrect = 0, LemmaCvRows = 0, LemmaCvBasisPoints = 0 }).Validate();
        (Valid with { TaggerVersion = new string('a', PriorProvenance.MaximumTaggerVersionLength) }).Validate();
        (Valid with { TaggerVersion = "0.1.0-beta.5+build_7" }).Validate();
    }

    /// <summary>Proves every field of the provenance is range checked, so no value that cannot be a fit's evidence is accepted.</summary>
    /// <param name="field">The field to damage.</param>
    [Theory]
    [InlineData("concepts-version-zero")]
    [InlineData("concepts-version-too-large")]
    [InlineData("feature-set-negative")]
    [InlineData("tagger-empty")]
    [InlineData("tagger-null")]
    [InlineData("tagger-space")]
    [InlineData("tagger-tab")]
    [InlineData("tagger-too-long")]
    [InlineData("lambda-zero")]
    [InlineData("lambda-nan")]
    [InlineData("lambda-infinite")]
    [InlineData("lambda-too-large")]
    [InlineData("prune-negative")]
    [InlineData("prune-too-large")]
    [InlineData("natural-zero")]
    [InlineData("natural-too-large")]
    [InlineData("data-short")]
    [InlineData("data-upper-case")]
    [InlineData("data-null")]
    [InlineData("correct-negative")]
    [InlineData("rows-negative")]
    [InlineData("correct-above-rows")]
    [InlineData("basis-points-wrong")]
    public void PriorProvenance_Validate_FieldOutOfRange_Throws(string field)
    {
        // Arrange
        var damaged = field switch
        {
            "concepts-version-zero" => Valid with { ConceptsVersion = 0 },
            "concepts-version-too-large" => Valid with { ConceptsVersion = 65_536 },
            "feature-set-negative" => Valid with { FeatureSetVersion = -1 },
            "tagger-empty" => Valid with { TaggerVersion = string.Empty },
            "tagger-null" => Valid with { TaggerVersion = null! },
            "tagger-space" => Valid with { TaggerVersion = "0.1 0" },
            "tagger-tab" => Valid with { TaggerVersion = "0.1\t0" },
            "tagger-too-long" => Valid with { TaggerVersion = new string('a', PriorProvenance.MaximumTaggerVersionLength + 1) },
            "lambda-zero" => Valid with { Lambda = 0 },
            "lambda-nan" => Valid with { Lambda = double.NaN },
            "lambda-infinite" => Valid with { Lambda = double.PositiveInfinity },
            "lambda-too-large" => Valid with { Lambda = 1_000_001 },
            "prune-negative" => Valid with { PruneThreshold = -1 },
            "prune-too-large" => Valid with { PruneThreshold = 1001 },
            "natural-zero" => Valid with { NaturalWeight = 0 },
            "natural-too-large" => Valid with { NaturalWeight = 101 },
            "data-short" => Valid with { DataSha256 = new string('a', 63) },
            "data-upper-case" => Valid with { DataSha256 = new string('A', 64) },
            "data-null" => Valid with { DataSha256 = null! },
            "correct-negative" => Valid with { LemmaCvCorrect = -1 },
            "rows-negative" => Valid with { LemmaCvRows = -1 },
            "correct-above-rows" => Valid with { LemmaCvCorrect = 3, LemmaCvBasisPoints = 10_000 },
            _ => Valid with { LemmaCvBasisPoints = 5001 },
        };

        // Act / Assert
        Assert.Throws<InvalidDataException>(damaged.Validate);
    }

    /// <summary>Proves the hash test accepts exactly 64 lower-case hexadecimal characters.</summary>
    [Fact]
    public void PriorProvenance_IsSha256_AcceptsOnlyLowerCaseHexOfTheRightLength()
    {
        // Act / Assert
        Assert.True(PriorProvenance.IsSha256(new string('0', 64)));
        Assert.True(PriorProvenance.IsSha256("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"));
        Assert.False(PriorProvenance.IsSha256(null));
        Assert.False(PriorProvenance.IsSha256(string.Empty));
        Assert.False(PriorProvenance.IsSha256(new string('a', 65)));
        Assert.False(PriorProvenance.IsSha256(new string('A', 64)));
        Assert.False(PriorProvenance.IsSha256(new string('g', 64)));
    }

    /// <summary>Proves the provenance of a fit takes the recipe, the data hash, the cross-validation and the versions of this build.</summary>
    [Fact]
    public void PriorProvenance_Of_AFit_TakesTheRecipeTheDataAndTheVersions()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var settings = FitSettings.Default with { PruneThreshold = 7, NaturalWeight = 3 };
        var validation = ConceptPriorTrainer.CrossValidate(corpus, settings);

        // Act
        var provenance = PriorProvenance.Of(corpus, settings, validation);

        // Assert
        Assert.Equal(
            new PriorProvenance(
                ConceptCatalog.Version,
                TrainingCorpus.TaggerVersion,
                HeteronymFeatureExtractor.FeatureSetVersion,
                ModelSelection.TrainerVersion,
                settings.Lambdas.Prior,
                7,
                3,
                corpus.DataSha256,
                validation.Correct,
                validation.Rows,
                validation.BasisPoints),
            provenance);
        provenance.Validate();
        Assert.Throws<ArgumentNullException>(() => PriorProvenance.Of(null!, settings, validation));
        Assert.Throws<ArgumentNullException>(() => PriorProvenance.Of(corpus, null!, validation));
        Assert.Throws<ArgumentNullException>(() => PriorProvenance.Of(corpus, settings, null!));
    }

    /// <summary>Proves the evidence of a prior can be recomputed only from the data and versions it was fitted with, and not after rows were added or any version changed.</summary>
    [Fact]
    public void PriorProvenance_IsReproducibleFrom_OnlyTheSameDataAndVersions()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var provenance = PriorProvenance.Of(corpus, FitSettings.Default, ConceptPriorTrainer.CrossValidate(corpus, FitSettings.Default));
        fixture.AppendRow("train.tsv", "syn-v900", "lead.verb", "We shall lead the way again.", "lead", "synthetic");
        var more = TrainingCorpus.Load(fixture.Root);

        // Act / Assert
        Assert.True(provenance.IsReproducibleFrom(corpus));
        Assert.False(provenance.IsReproducibleFrom(more));
        Assert.False((provenance with { DataSha256 = new string('0', 64) }).IsReproducibleFrom(corpus));
        Assert.False((provenance with { ConceptsVersion = provenance.ConceptsVersion + 1 }).IsReproducibleFrom(corpus));
        Assert.False((provenance with { TaggerVersion = "9.9.9" }).IsReproducibleFrom(corpus));
        Assert.False((provenance with { FeatureSetVersion = provenance.FeatureSetVersion + 1 }).IsReproducibleFrom(corpus));
        Assert.False((provenance with { TrainerVersion = provenance.TrainerVersion + 1 }).IsReproducibleFrom(corpus));
        Assert.Throws<ArgumentNullException>(() => provenance.IsReproducibleFrom(null!));
    }

    /// <summary>Proves the provenance accepts the recipe it was fitted with and names every difference, including the concept catalog version.</summary>
    [Fact]
    public void PriorProvenance_RequireFittedWith_Recipe_AcceptsEqualAndNamesEveryDifference()
    {
        // Arrange
        var settings = FitSettings.Default;

        // Act
        Valid.RequireFittedWith(settings);
        var all = Assert.Throws<InvalidDataException>(() => (Valid with { Lambda = 5, PruneThreshold = 0, NaturalWeight = 7, ConceptsVersion = 9 }).RequireFittedWith(settings));
        var one = Assert.Throws<InvalidDataException>(() => (Valid with { PruneThreshold = 0 }).RequireFittedWith(settings));

        // Assert
        Assert.Contains("prior regularization 5", all.Message, StringComparison.Ordinal);
        Assert.Contains("--prune 0", all.Message, StringComparison.Ordinal);
        Assert.Contains("--natural-weight 7", all.Message, StringComparison.Ordinal);
        Assert.Contains("concept catalog version 9", all.Message, StringComparison.Ordinal);
        Assert.Contains("train-prior", all.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("--natural-weight", one.Message, StringComparison.Ordinal);
        Assert.Contains("--prune 0 (the recipe has 30)", one.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => Valid.RequireFittedWith(null!));
    }
}
