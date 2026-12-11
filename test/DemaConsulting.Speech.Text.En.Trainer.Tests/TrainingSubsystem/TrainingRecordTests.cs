using System.Globalization;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="TrainingRecord"/> (schema 5): the deterministic text form, its round trip, the fields of the
///     fit recipe, the prior block (a copy of the provenance the prior file carries), the concept identity and the fit outcome, and the
///     rejection of records that are malformed, of another schema or out of range.
/// </summary>
public sealed class TrainingRecordTests
{
    /// <summary>The SHA-256 of the sample prior file.</summary>
    private static readonly string PriorHash = new('1', 64);

    /// <summary>The data hash the sample prior was fitted on.</summary>
    private static readonly string PriorDataHash = new('2', 64);

    /// <summary>A record with a distinct value in every field.</summary>
    private static readonly TrainingRecord Sample = new(
        new FitSettings(32, 400, 20, 25, 2, new Regularization(0.5, 1.5, 0.25, 0.0625, 3.5), 1500, 1e-5, 1),
        new EvaluationSettings(5000, 95, 9, 12, 11, [new GateThreshold("holdout-natural", 9520), new GateThreshold("regression", 9603)]),
        new PriorRecord(PriorHash, 285, 32, 20f, new PriorProvenance(1, "0.1.0-beta.5", 2, 3, 3.5, 25, 2, PriorDataHash, 14811, 15971, 9274)),
        new TrainingInputs("a1", "b2", "0.1.0-beta.5", 2, 7, 3, 3, 1, "c0", "p1", 100, 90, 4, 6, 50, 45, 2, 3),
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

    /// <summary>Proves the layout is schema 5 (the prior block is a copy of the prior file's provenance, with its scale and temperature), and that the removed settings of the perceptron trainer and the seed study are gone from the text.</summary>
    [Fact]
    public void TrainingRecord_ToJson_IsSchema5WithoutThePerceptronSettings()
    {
        // Act
        var json = Sample.ToJson();

        // Assert
        Assert.Equal(5, TrainingRecord.SchemaVersion);
        Assert.Contains("\"schema\": 5", json);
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
            $"\"sha256\": \"{PriorHash}\"", $"\"dataSha256\": \"{PriorDataHash}\"", "\"weightCount\": 285", "\"taggerVersion\": \"0.1.0-beta.5\"",
            "\"conceptsSha256\": \"c0\"", "\"conceptPriorSha256\": \"p1\"", "\"trainerVersion\": 3", "\"featureSetVersion\": 2", "\"modelFormatVersion\": 7",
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
    [InlineData("{\"schema\": 5}")]
    [InlineData("{\"schema\": 4}")]
    [InlineData("{\"schema\": 3}")]
    [InlineData("{\"schema\": 2}")]
    public void TrainingRecord_Parse_MalformedOrOtherSchema_ThrowsInvalidDataException(string json)
    {
        // Act / Assert
        Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(json));
    }

    /// <summary>Proves a record of the previous schema (4: the prior block carried a data hash recomputed from the data at hand) is refused as another schema, not read.</summary>
    [Fact]
    public void TrainingRecord_Parse_PreviousSchema_ThrowsUnsupportedSchema()
    {
        // Arrange
        var json = Sample.ToJson().Replace("\"schema\": 5", "\"schema\": 4", StringComparison.Ordinal);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(json));

        // Assert
        Assert.Contains("unsupported schema", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a record with a missing property is rejected and the message names the property.</summary>
    [Theory]
    [InlineData("\"imageSha256\"", "imageSha256")]
    [InlineData("\"lemmaCvBp\"", "lemmaCvBp")]
    [InlineData("\"conceptPriorSha256\"", "conceptPriorSha256")]
    [InlineData("\"modelFormatVersion\"", "modelFormatVersion")]
    [InlineData("\"lambdas\"", "lambdas")]
    [InlineData("\"weightCount\"", "weightCount")]
    public void TrainingRecord_Parse_MissingProperty_ThrowsNamingTheProperty(string key, string name)
    {
        // Arrange
        var json = Sample.ToJson().Replace(key, "\"missing\"", StringComparison.Ordinal);
        Assert.NotEqual(Sample.ToJson(), json);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(json));

        // Assert
        Assert.Contains(name, exception.Message);
    }

    /// <summary>
    ///     Proves a record whose values are valid but whose text is not exactly the canonical rendering is rejected: an unknown
    ///     property, a repeated property, a reordered property, other white space, other line ends, other number formatting and a
    ///     string escape each fail, and the message names the first differing line and says the text is not canonical.
    /// </summary>
    /// <param name="defect">The defect to put into the text.</param>
    [Theory]
    [InlineData("unknown-root-property")]
    [InlineData("unknown-nested-property")]
    [InlineData("unknown-gate-property")]
    [InlineData("duplicate-property")]
    [InlineData("duplicate-property-other-value")]
    [InlineData("reordered-nested-properties")]
    [InlineData("reordered-prior-properties")]
    [InlineData("extra-spaces")]
    [InlineData("tab-indent")]
    [InlineData("trailing-spaces")]
    [InlineData("compact")]
    [InlineData("crlf")]
    [InlineData("no-final-newline")]
    [InlineData("extra-final-newline")]
    [InlineData("leading-space")]
    [InlineData("byte-order-mark")]
    [InlineData("number-trailing-zero")]
    [InlineData("number-exponent-case")]
    [InlineData("temperature-spelling")]
    [InlineData("string-escape")]
    public void TrainingRecord_Parse_NotCanonicalText_ThrowsInvalidDataException(string defect)
    {
        // Arrange
        var good = Sample.ToJson();
        var json = defect switch
        {
            "unknown-root-property" => good.Replace("{\n  \"schema\": 5,\n", "{\n  \"schema\": 5,\n  \"extra\": 1,\n", StringComparison.Ordinal),
            "unknown-nested-property" => good.Replace("\"imageBytes\": 99999,", "\"imageBytes\": 99999,\n    \"note\": \"added by hand\",", StringComparison.Ordinal),
            "unknown-gate-property" => good.Replace("\"minAccuracyBasisPoints\": 9520", "\"minAccuracyBasisPoints\": 9520,\n        \"comment\": \"x\"", StringComparison.Ordinal),
            "duplicate-property" => good.Replace("\"schema\": 5,", "\"schema\": 5,\n  \"schema\": 5,", StringComparison.Ordinal),
            "duplicate-property-other-value" => good.Replace("\"scale\": 32,", "\"scale\": 64,\n    \"scale\": 32,", StringComparison.Ordinal),
            "reordered-nested-properties" => good.Replace("\"refits\": 12,\n      \"seed\": 11", "\"seed\": 11,\n      \"refits\": 12", StringComparison.Ordinal),
            "reordered-prior-properties" => good.Replace($"\"sha256\": \"{PriorHash}\",\n    \"weightCount\": 285", $"\"weightCount\": 285,\n    \"sha256\": \"{PriorHash}\"", StringComparison.Ordinal),
            "extra-spaces" => good.Replace("\"schema\": 5", "\"schema\":  5", StringComparison.Ordinal),
            "tab-indent" => good.Replace("\n  \"training\"", "\n\t\"training\"", StringComparison.Ordinal),
            "trailing-spaces" => good.Replace("\"schema\": 5,\n", "\"schema\": 5, \n", StringComparison.Ordinal),
            "compact" => System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonDocument.Parse(good).RootElement) + "\n",
            "crlf" => good.Replace("\n", "\r\n", StringComparison.Ordinal),
            "no-final-newline" => good[..^1],
            "extra-final-newline" => good + "\n",
            "leading-space" => " " + good,
            "byte-order-mark" => "\uFEFF" + good,
            "number-trailing-zero" => good.Replace("\"lexical\": 0.5", "\"lexical\": 0.50", StringComparison.Ordinal),
            "number-exponent-case" => good.Replace("1E-05", "1e-05", StringComparison.Ordinal),
            "temperature-spelling" => good.Replace("\"temperature\": \"20\"", "\"temperature\": \"20.0\"", StringComparison.Ordinal),
            _ => good.Replace("\"slowestGroup\": \"id\"", "\"slowestGroup\": \"\\u0069d\"", StringComparison.Ordinal),
        };
        Assert.NotEqual(good, json);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(json));

        // Assert: a defect that parses as a value reports the canonical-text rule; the others fail as invalid records
        if (defect is not "compact" and not "byte-order-mark")
        {
            Assert.Contains("canonical text form", exception.Message, StringComparison.Ordinal);
            Assert.Contains("at line", exception.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>Proves a whole number of the record in another spelling of the same value (a leading zero, a plus sign, a fraction, an exponent) is refused wherever it stands, in the recipe, the prior block and the inputs, so an edit that keeps every value is still not the record the tool wrote.</summary>
    /// <param name="spelling">The other spelling of the value 32 in the recipe's scale, and of 285 in the prior block's weight count.</param>
    [Theory]
    [InlineData("032")]
    [InlineData("+32")]
    [InlineData("32.0")]
    [InlineData("3.2e1")]
    [InlineData("3.2E1")]
    [InlineData("32e0")]
    [InlineData("0x20")]
    [InlineData("\"32\"")]
    public void TrainingRecord_Parse_NonCanonicalWholeNumber_ThrowsInvalidDataException(string spelling)
    {
        // Arrange
        var good = Sample.ToJson();
        var inTraining = good.Replace("\"scale\": 32,\n    \"temperatureStep\"", $"\"scale\": {spelling},\n    \"temperatureStep\"", StringComparison.Ordinal);
        var inPrior = good.Replace("\"weightCount\": 285,\n    \"scale\"", $"\"weightCount\": {spelling.Replace("32", "285", StringComparison.Ordinal)},\n    \"scale\"", StringComparison.Ordinal);
        Assert.NotEqual(good, inTraining);
        Assert.NotEqual(good, inPrior);

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(inTraining));
        Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(inPrior));
    }

    /// <summary>Proves the canonical text still parses, so the strict reader accepts exactly what the writer writes (checked for the sample and for a record of the default recipe).</summary>
    [Fact]
    public void TrainingRecord_Parse_CanonicalText_IsAcceptedAndRendersToTheSameText()
    {
        // Arrange
        var defaults = new TrainingRecord(FitSettings.Default, EvaluationSettings.Default, Sample.Prior, Sample.Inputs, Sample.Result);

        // Act / Assert
        Assert.Equal(Sample.ToJson(), TrainingRecord.Parse(Sample.ToJson()).ToJson());
        Assert.Equal(defaults.ToJson(), TrainingRecord.Parse(defaults.ToJson()).ToJson());
    }

    /// <summary>Proves the file reader keeps a byte order mark visible (the framework's text readers drop it) and refuses carriage returns and invalid UTF-8.</summary>
    /// <param name="defect">The defect of the file bytes.</param>
    [Theory]
    [InlineData("byte-order-mark")]
    [InlineData("crlf")]
    [InlineData("invalid-utf8")]
    public void TrainingRecord_Load_NotCanonicalFile_ThrowsInvalidDataException(string defect)
    {
        // Arrange
        var path = Path.Combine(Path.GetTempPath(), "training-record-" + Guid.NewGuid().ToString("N") + ".json");
        var good = Sample.ToJson();
        byte[] bytes = defect switch
        {
            "byte-order-mark" => [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(good)],
            "crlf" => System.Text.Encoding.UTF8.GetBytes(good.Replace("\n", "\r\n", StringComparison.Ordinal)),
            _ => [0xFF, 0xFE, 0xFD],
        };
        File.WriteAllBytes(path, bytes);
        try
        {
            // Act / Assert
            Assert.Throws<InvalidDataException>(() => TrainingRecord.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Proves the file reader reads the canonical file and rejects a null path.</summary>
    [Fact]
    public void TrainingRecord_Load_CanonicalFile_RoundTrips()
    {
        // Arrange
        var path = Path.Combine(Path.GetTempPath(), "training-record-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllBytes(path, new System.Text.UTF8Encoding(false).GetBytes(Sample.ToJson()));
        try
        {
            // Act
            var loaded = TrainingRecord.Load(path);

            // Assert
            Assert.Equal(Sample.Inputs, loaded.Inputs);
            Assert.Equal(Sample.ToJson(), loaded.ToJson());
            Assert.Throws<ArgumentNullException>(() => TrainingRecord.Load(null!));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Proves a prior block that is not consistent with itself is rejected when the record is parsed: a basis-point value that is not the accuracy of the counts, counts out of range, a negative weight count and a provenance field that is not valid.</summary>
    /// <param name="valid">The text of the sample's prior block to damage.</param>
    /// <param name="invalid">The damaged text.</param>
    [Theory]
    [InlineData("\"lemmaCvBp\": 9274", "\"lemmaCvBp\": 9275")]
    [InlineData("\"lemmaCvBp\": 9274", "\"lemmaCvBp\": 0")]
    [InlineData("\"lemmaCvCorrect\": 14811", "\"lemmaCvCorrect\": 14810")]
    [InlineData("\"lemmaCvCorrect\": 14811", "\"lemmaCvCorrect\": 15972")]
    [InlineData("\"lemmaCvCorrect\": 14811", "\"lemmaCvCorrect\": -1")]
    [InlineData("\"lemmaCvRows\": 15971", "\"lemmaCvRows\": 15972")]
    [InlineData("\"weightCount\": 285,\n    \"scale\"", "\"weightCount\": -1,\n    \"scale\"")]
    [InlineData("\"sha256\": \"1111111111111111111111111111111111111111111111111111111111111111\"", "\"sha256\": \"p1\"")]
    [InlineData("\"dataSha256\": \"2222222222222222222222222222222222222222222222222222222222222222\"", "\"dataSha256\": \"D2\"")]
    [InlineData("\"taggerVersion\": \"0.1.0-beta.5\",\n    \"featureSetVersion\"", "\"taggerVersion\": \"\",\n    \"featureSetVersion\"")]
    [InlineData("\"taggerVersion\": \"0.1.0-beta.5\",\n    \"featureSetVersion\"", "\"taggerVersion\": \"0 1\",\n    \"featureSetVersion\"")]
    [InlineData("\"lambda\": 3.5,\n    \"pruneThreshold\": 25", "\"lambda\": 0,\n    \"pruneThreshold\": 25")]
    [InlineData("\"lambda\": 3.5,\n    \"pruneThreshold\": 25,\n    \"naturalWeight\": 2", "\"lambda\": 3.5,\n    \"pruneThreshold\": 25,\n    \"naturalWeight\": 0")]
    [InlineData("\"conceptsVersion\": 1,\n    \"taggerVersion\"", "\"conceptsVersion\": 0,\n    \"taggerVersion\"")]
    public void TrainingRecord_Parse_InconsistentPriorBlock_ThrowsInvalidDataException(string valid, string invalid)
    {
        // Arrange
        var json = Sample.ToJson().Replace(valid, invalid, StringComparison.Ordinal);
        Assert.NotEqual(Sample.ToJson(), json);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(json));

        // Assert
        Assert.Contains("prior", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a prior block needs a usable scale and temperature (the settings its weights are stored with).</summary>
    /// <param name="valid">The text of the sample's prior block to damage.</param>
    /// <param name="invalid">The damaged text.</param>
    [Theory]
    [InlineData("\"scale\": 32,\n    \"temperature\": \"20\",\n    \"conceptsVersion\"", "\"scale\": 0,\n    \"temperature\": \"20\",\n    \"conceptsVersion\"")]
    [InlineData("\"scale\": 32,\n    \"temperature\": \"20\",\n    \"conceptsVersion\"", "\"scale\": 32,\n    \"temperature\": \"0\",\n    \"conceptsVersion\"")]
    public void TrainingRecord_Parse_PriorBlockWithoutUsableScaleOrTemperature_ThrowsInvalidDataException(string valid, string invalid)
    {
        // Arrange
        var json = Sample.ToJson().Replace(valid, invalid, StringComparison.Ordinal);
        Assert.NotEqual(Sample.ToJson(), json);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => TrainingRecord.Parse(json));

        // Assert
        Assert.Contains("scale", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves the accuracy of a prior block is computed in basis points, rounded half up, and 0 when no row was scored (an empty prior records no rows).</summary>
    [Fact]
    public void PriorRecord_Validate_EmptyAndExactCounts_AreConsistent()
    {
        // Arrange
        PriorRecord Block(int weights, int correct, int rows, int basisPoints) =>
            new(PriorHash, weights, 64, 19.6f, new PriorProvenance(1, "0.1.0", 2, 3, 10, 30, 2, PriorDataHash, correct, rows, basisPoints));

        // Act / Assert
        Block(0, 0, 0, 0).Validate();
        Block(3, 1, 2, 5000).Validate();
        Block(3, 2, 3, 6667).Validate();
        Assert.Equal(6667, PriorCrossValidation.BasisPointsOf(2, 3));
        Assert.Equal(0, PriorCrossValidation.BasisPointsOf(0, 0));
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
    [InlineData("\"schema\": 5", "\"schema\": 1")]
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
