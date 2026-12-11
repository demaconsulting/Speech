using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="ConceptPriorTrainer"/>: the shared roles, the global fit of the frozen prior and the
///     held-out-lemma cross-validation.
/// </summary>
public sealed class ConceptPriorTrainerTests
{
    /// <summary>The recipe without pruning, so the tiny corpus keeps its weights.</summary>
    private static readonly FitSettings Settings = FitSettings.Default with { PruneThreshold = 0 };

    /// <summary>Proves a role is shared exactly when several lemmas have it.</summary>
    [Fact]
    public void ConceptPriorTrainer_SharedRoles_Fixture_AreTheRolesOfSeveralLemmas()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act
        var shared = ConceptPriorTrainer.SharedRoles(corpus.Inventory);

        // Assert: noun (five lemma readings) and verb (three) are shared; fish and music belong to one lemma
        Assert.Equal(["noun", "verb"], shared.Order(StringComparer.Ordinal).ToArray());
        Assert.Throws<ArgumentNullException>(() => ConceptPriorTrainer.SharedRoles(null!));
    }

    /// <summary>Proves the lemma is the text before the first dot of a reading id.</summary>
    [Theory]
    [InlineData("lead.noun", "lead")]
    [InlineData("a.b.c", "a")]
    public void ConceptPriorTrainer_LemmaOf_ReadingId_IsTheTextBeforeTheFirstDot(string id, string expected) =>
        Assert.Equal(expected, ConceptPriorTrainer.LemmaOf(id));

    /// <summary>Proves the fit gives weights only for shared roles and shared-scope concepts, with stored integers, on the settings' scale.</summary>
    [Fact]
    public void ConceptPriorTrainer_Fit_Fixture_FitsSharedRolesAndSharedConceptsOnly()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act
        var prior = ConceptPriorTrainer.Fit(corpus, Settings);

        // Assert
        Assert.True(prior.Count > 0);
        Assert.Equal(64, prior.Scale);
        Assert.Equal(19.6f, prior.Temperature);
        Assert.All(prior.Weights, weight =>
        {
            Assert.Contains(weight.Role, new[] { "noun", "verb" });
            Assert.NotEqual(0, weight.Weight);
            Assert.False(ConceptCatalog.Embedded.Concepts.First(concept => concept.Name == weight.Concept).IsWordScope);
        });
    }

    /// <summary>Proves the fitted prior weights depend on the set of training rows only: the same weights from a shuffled file (the provenance a prior file records, which holds the hash of the exact file bytes, does differ) and when the development rows change, and different weights when a training row changes.</summary>
    [Fact]
    public void ConceptPriorTrainer_Fit_Fixture_DependsOnTheTrainingRowsOnly()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var expected = ConceptPriorTrainer.Fit(TrainingCorpus.Load(fixture.Root), Settings).Serialize();

        // Act
        fixture.SaveTrainReversed();
        var shuffled = ConceptPriorTrainer.Fit(TrainingCorpus.Load(fixture.Root), Settings).Serialize();
        fixture.DevRows.Clear();
        fixture.Save();
        var withoutDev = ConceptPriorTrainer.Fit(TrainingCorpus.Load(fixture.Root), Settings).Serialize();
        fixture.TrainRows.RemoveAll(row => row[0].StartsWith("lead-n0", StringComparison.Ordinal));
        fixture.Save();
        var fewer = ConceptPriorTrainer.Fit(TrainingCorpus.Load(fixture.Root), Settings).Serialize();

        // Assert
        Assert.Equal(expected, shuffled);
        Assert.Equal(expected, withoutDev);
        Assert.NotEqual(expected, fewer);
    }

    /// <summary>Proves a corpus without any row that can take part gives an empty prior stored with the settings.</summary>
    [Fact]
    public void ConceptPriorTrainer_Fit_NoRowTakesPart_GivesAnEmptyPrior()
    {
        // Arrange: only rows of a word whose roles are not shared
        using var fixture = new GroupedCorpusFixture();
        fixture.TrainRows.Clear();
        fixture.TrainRows.Add(GroupedCorpusFixture.Row("bass-1", "bass.fish", "We caught a bass today.", "bass"));
        fixture.Save();
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act
        var prior = ConceptPriorTrainer.Fit(corpus, Settings);

        // Assert
        Assert.Equal(0, prior.Count);
        Assert.Throws<ArgumentNullException>(() => ConceptPriorTrainer.Fit(null!, Settings));
        Assert.Throws<ArgumentNullException>(() => ConceptPriorTrainer.Fit(corpus, null!));
    }

    /// <summary>Proves the explicit empty prior has no weight, is stored with the settings' scale and temperature and the embedded catalog, and rejects invalid settings.</summary>
    [Fact]
    public void ConceptPriorTrainer_Empty_Settings_GivesAPriorWithoutWeights()
    {
        // Arrange / Act
        var prior = ConceptPriorTrainer.Empty(Settings);

        // Assert
        Assert.Equal(0, prior.Count);
        Assert.Equal(Settings.Scale, prior.Scale);
        Assert.Contains(ConceptCatalog.Embedded.Sha256Hex, System.Text.Encoding.UTF8.GetString(prior.Serialize().ToArray()), StringComparison.Ordinal);
        Assert.Equal(prior.Serialize(), ConceptPriorTrainer.Empty(Settings).Serialize());
        Assert.Throws<ArgumentNullException>(() => ConceptPriorTrainer.Empty(null!));
        Assert.Throws<InvalidDataException>(() => ConceptPriorTrainer.Empty(Settings with { Scale = 0 }));
    }

    /// <summary>Proves the cross-validation of the empty prior scores the same rows as that of a fitted one and counts the rows whose label is the earlier candidate.</summary>
    [Fact]
    public void ConceptPriorTrainer_CrossValidate_EmptyPrior_ScoresTheSameRowsByTheTieRule()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var fitted = ConceptPriorTrainer.CrossValidate(corpus, Settings);
        var eligible = new[] { "lead", "record", "wind", "wound" };
        var firstCandidate = corpus.Train.Concat(corpus.Dev)
            .Count(row => row.IsAligned && row.IsAmbiguous && eligible.Contains(ConceptPriorTrainer.LemmaOf(corpus.Inventory.ReadingIdAt(row.LabelIndex))) && row.Candidates[0] == row.LabelIndex);

        // Act
        var empty = ConceptPriorTrainer.CrossValidate(corpus, Settings, empty: true);

        // Assert
        Assert.Equal(fitted.FoldRows, empty.FoldRows);
        Assert.Equal(firstCandidate, empty.Correct);
    }

    /// <summary>Proves invalid settings are rejected by the fit.</summary>
    [Fact]
    public void ConceptPriorTrainer_Fit_InvalidSettings_ThrowsInvalidDataException()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => ConceptPriorTrainer.Fit(corpus, Settings with { Scale = 0 }));
    }

    /// <summary>Proves a solver limit that is too small is an error, not a silently unfinished prior.</summary>
    [Fact]
    public void ConceptPriorTrainer_Fit_TooFewIterations_ThrowsInvalidDataException()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);

        // Act
        var error = Assert.Throws<InvalidDataException>(() => ConceptPriorTrainer.Fit(corpus, Settings with { MaxIterations = 1 }));

        // Assert
        Assert.Contains("did not reach the gradient tolerance", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves the cross-validation scores exactly the training and development rows of the lemmas whose readings all have a
    ///     shared role, once each, in five folds of alphabetically assigned lemmas.
    /// </summary>
    [Fact]
    public void ConceptPriorTrainer_CrossValidate_Fixture_ScoresTheRowsOfEligibleLemmasOnce()
    {
        // Arrange: lemmas alphabetically bass, lead, record, wind, wound land in folds 0 to 4; bass has non-shared roles
        using var fixture = new GroupedCorpusFixture();
        var corpus = TrainingCorpus.Load(fixture.Root);
        var eligible = new[] { "lead", "record", "wind", "wound" };
        var expectedRows = corpus.Train.Concat(corpus.Dev)
            .Count(row => row.IsAligned && row.IsAmbiguous && eligible.Contains(ConceptPriorTrainer.LemmaOf(corpus.Inventory.ReadingIdAt(row.LabelIndex))));

        // Act
        var result = ConceptPriorTrainer.CrossValidate(corpus, Settings);

        // Assert
        Assert.Equal(expectedRows, result.Rows);
        Assert.Equal(5, result.FoldRows.Count);
        Assert.Equal(0, result.FoldRows[0]);
        Assert.All(result.FoldRows.Skip(1), rows => Assert.True(rows > 0));
        Assert.Equal(result.Rows, result.FoldRows.Sum());
        Assert.Equal(result.Correct, result.FoldCorrect.Sum());
        Assert.InRange(result.Correct, 0, result.Rows);
        Assert.Equal((int)Math.Round(result.Correct * 10_000.0 / result.Rows, MidpointRounding.AwayFromZero), result.BasisPoints);
        var again = ConceptPriorTrainer.CrossValidate(corpus, Settings);
        Assert.Equal(result.FoldCorrect, again.FoldCorrect);
        Assert.Equal(result.FoldRows, again.FoldRows);
    }

    /// <summary>Proves the accuracy in basis points rounds half up and is zero without rows.</summary>
    [Fact]
    public void PriorCrossValidation_BasisPoints_RoundsHalfUp()
    {
        // Arrange / Act / Assert
        Assert.Equal(0, new PriorCrossValidation(0, 0, [], []).BasisPoints);
        Assert.Equal(6667, new PriorCrossValidation(2, 3, [2], [3]).BasisPoints);
        Assert.Equal(10_000, new PriorCrossValidation(5, 5, [5], [5]).BasisPoints);
        Assert.Equal(5000, new PriorCrossValidation(1, 2, [1], [2]).BasisPoints);
        Assert.Equal(1, new PriorCrossValidation(1, 20_000, [1], [20_000]).BasisPoints);
    }
}
