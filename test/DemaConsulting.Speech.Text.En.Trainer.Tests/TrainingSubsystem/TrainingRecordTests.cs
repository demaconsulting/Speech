using System.Globalization;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="TrainingRecord"/> (schema 3): the deterministic text form, its round trip, the fields of the
///     fit recipe, the prior block, the concept identity and the fit outcome, and the rejection of records that are malformed,
///     of another schema or out of range.
/// </summary>
public sealed class TrainingRecordTests
{
    /// <summary>A record with a distinct value in every field.</summary>
    private static readonly TrainingRecord Sample = new(
        new FitSettings(32, 400, 20, 25, 2, new Regularization(0.5, 1.5, 0.25, 0.0625, 3.5), 1500, 1e-5, 1),
        new EvaluationSettings(5000, 95, 9, 12, 11, [new GateThreshold("holdout-natural", 9520), new GateThreshold("regression", 9603)]),
        new PriorRecord("p1", "d2", 285, 3.5, 25, 2, 14811, 15971, 9274),
        new TrainingInputs("a1", "b2", "0.1.0-beta.5", 2, 3, 3, 1, "c0", "p1", 100, 90, 4, 6, 50, 45, 2, 3),
        new TrainingResult(20f, 40, 42, 90, 100, 112887578, 12345, 196, 285, 0, 521, "id", 99999, "c3"));

    /// <summary>Proves a record parses back to an equal record, including every setting, the prior block, the inputs and the result.</summary>
    [Fact]
    public void TrainingRecord_ToJsonThenParse_RoundTripsEveryField()
    {
        // Act
        var parsed = TrainingRecord.Parse(Sample.ToJson());

        // Assert
        Assert.Equal(Sample.Training, parsed.Training);
        Assert.Equal(12, parsed.Evaluation.MarginRefits);
        Assert.Equal(11UL, parsed.Evaluation.MarginSeed);
        Assert.True(Sample.Evaluation.SameValues(parsed.Evaluation));
        Assert.Equal(Sample.Evaluation.GateThresholds, parsed.Evaluation.GateThresholds);
        Assert.Equal(Sample.Prior, parsed.Prior);
        Assert.Equal(Sample.Inputs, parsed.Inputs);
        Assert.Equal(Sample.Result, parsed.Result);
    }

    /// <summary>Proves the layout is schema 3, and that the removed settings of the perceptron trainer and the seed study are gone from the text.</summary>
    [Fact]
    public void TrainingRecord_ToJson_IsSchema3WithoutThePerceptronSettings()
    {
        // Act
        var json = Sample.ToJson();

        // Assert
        Assert.Equal(3, TrainingRecord.SchemaVersion);
        Assert.Contains("\"schema\": 3", json);
        foreach (var removed in new[] { "\"seed\": 7", "hashBits", "maxEpochs", "rowOrder", "temperatureSteps", "selectedEpochs", "\"temperatureStep\": 422", "\"seeds\"" })
        {
            Assert.DoesNotContain(removed, json);
        }
    }

    /// <summary>Proves the evaluation block holds the bootstrap margin settings (refits and seed) between the interval settings and the gate floors.</summary>
    [Fact]
    public void TrainingRecord_ToJson_EvaluationBlockHasTheMarginSettings()
    {
        // Act
        var json = Sample.ToJson();

        // Assert
        Assert.Contains("\"bootstrapSeed\": 9,\n    \"margin\": {\n      \"refits\": 12,\n      \"seed\": 11\n    },\n    \"gate\": [", json);
        Assert.Equal(10, EvaluationSettings.Default.MarginRefits);
        Assert.Equal(7UL, EvaluationSettings.Default.MarginSeed);
    }

    /// <summary>Proves the committed gate floors are unchanged by the quality rule: the shipped model must meet these numbers and they are never lowered.</summary>
    [Fact]
    public void EvaluationSettings_Default_KeepsTheFixedFloors()
    {
        // Act
        var floors = EvaluationSettings.Default.GateThresholds.ToDictionary(static threshold => threshold.Set, static threshold => threshold.MinAccuracyBasisPoints);

        // Assert
        Assert.Equal(new Dictionary<string, int> { ["generalization"] = 6902, ["holdout-independent"] = 9483, ["holdout-natural"] = 9520, ["regression"] = 9601 }, floors);
    }

    /// <summary>Proves the recipe, the prior block, the concept identity and the fit outcome are all written under the names the plan fixes.</summary>
    [Fact]
    public void TrainingRecord_ToJson_NamesEveryFieldOfTheRecipePriorAndFit()
    {
        // Act
        var json = Sample.ToJson();

        // Assert
        string[] names =
        [
            "\"scale\": 32", "\"temperatureStep\": 400", "\"temperatureDivisor\": 20", "\"pruneThreshold\": 25", "\"naturalWeight\": 2",
            "\"lambdas\"", "\"lexical\": 0.5", "\"structure\": 1.5", "\"concept\": 0.25", "\"bias\": 0.0625", "\"prior\": 3.5",
            "\"maxIterations\": 1500", "\"tolerance\": 1E-05", "\"conceptsVersion\": 1",
            "\"lemmaCvBp\": 9274", "\"lemmaCvCorrect\": 14811", "\"lemmaCvRows\": 15971", "\"lambda\": 3.5",
            "\"conceptsSha256\": \"c0\"", "\"conceptPriorSha256\": \"p1\"", "\"trainerVersion\": 3", "\"featureSetVersion\": 2",
            "\"groupCount\": 196", "\"priorWeightCount\": 285", "\"unconvergedGroups\": 0", "\"maxGroupIterations\": 521", "\"slowestGroup\": \"id\"",
        ];
        foreach (var name in names)
        {
            Assert.Contains(name, json);
        }
    }

    /// <summary>Proves the text form is deterministic: the same record renders to the same text, with line feeds only and a final newline.</summary>
    [Fact]
    public void TrainingRecord_ToJson_IsDeterministicWithLineFeedsAndFinalNewline()
    {
        // Act
        var first = Sample.ToJson();
        var second = Sample.ToJson();

        // Assert
        Assert.Equal(first, second);
        Assert.DoesNotContain('\r', first);
        Assert.EndsWith("}\n", first, StringComparison.Ordinal);
    }

    /// <summary>Proves rendering and parsing do not depend on the current culture, including the real-valued settings.</summary>
    [Fact]
    public void TrainingRecord_ToJson_UnderAnotherCulture_IsUnchanged()
    {
        // Arrange
        var previous = CultureInfo.CurrentCulture;
        var expected = Sample.ToJson();
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            // Act
            var actual = Sample.ToJson();
            var parsed = TrainingRecord.Parse(actual);

            // Assert
            Assert.Equal(expected, actual);
            Assert.Equal(Sample.Result.Temperature, parsed.Result.Temperature);
            Assert.Equal(Sample.Training, parsed.Training);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Proves text that is not a valid record, or is a record of another schema (such as the previous one), is rejected with an InvalidDataException.</summary>
    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"schema\": 3}")]
    [InlineData("{\"schema\": 2}")]
    public void TrainingRecord_Parse_MalformedOrOtherSchema_ThrowsInvalidDataException(string json)
    {
        // Act / Assert
        Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(json));
    }

    /// <summary>Proves a record with a missing property is rejected and the message names the property.</summary>
    [Theory]
    [InlineData("\"imageSha256\"", "imageSha256")]
    [InlineData("\"lemmaCvBp\"", "lemmaCvBp")]
    [InlineData("\"conceptPriorSha256\"", "conceptPriorSha256")]
    [InlineData("\"lambdas\"", "lambdas")]
    public void TrainingRecord_Parse_MissingProperty_ThrowsNamingTheProperty(string key, string name)
    {
        // Arrange
        var json = Sample.ToJson().Replace(key, "\"missing\"", StringComparison.Ordinal);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(json));

        // Assert
        Assert.Contains(name, exception.Message);
    }

    /// <summary>Proves a setting outside its range is rejected when the record is parsed.</summary>
    [Theory]
    [InlineData("\"scale\": 32", "\"scale\": 0")]
    [InlineData("\"pruneThreshold\": 25", "\"pruneThreshold\": 5000")]
    [InlineData("\"maxIterations\": 1500", "\"maxIterations\": 0")]
    [InlineData("\"lexical\": 0.5", "\"lexical\": 0")]
    [InlineData("\"confidencePercent\": 95", "\"confidencePercent\": 5")]
    [InlineData("\"resamples\": 5000", "\"resamples\": 1")]
    [InlineData("\"minAccuracyBasisPoints\": 9520", "\"minAccuracyBasisPoints\": 0")]
    [InlineData("\"minAccuracyBasisPoints\": 9603", "\"minAccuracyBasisPoints\": 10001")]
    [InlineData("\"set\": \"regression\"", "\"set\": \"dev\"")]
    [InlineData("\"set\": \"regression\"", "\"set\": \"holdout-natural\"")]
    [InlineData("\"schema\": 3", "\"schema\": 1")]
    [InlineData("\"refits\": 12", "\"refits\": 9")]
    [InlineData("\"refits\": 12", "\"refits\": 21")]
    [InlineData("\"margin\"", "\"seeds\"")]
    [InlineData("\"refits\"", "\"count\"")]
    public void TrainingRecord_Parse_SettingOutOfRange_ThrowsInvalidDataException(string valid, string invalid)
    {
        // Arrange: a case whose text is not in the record is a test defect, not a pass
        var json = Sample.ToJson().Replace(valid, invalid, StringComparison.Ordinal);
        Assert.NotEqual(Sample.ToJson(), json);

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(json));
    }
}
