using System.Text;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="ConceptPrior"/>: the frozen shared layer, its canonical file and hash, its strict reader and the
///     sums the per-headword fit takes as offsets.
/// </summary>
public sealed class ConceptPriorTests
{
    /// <summary>The embedded catalog.</summary>
    private static readonly ConceptCatalog Catalog = ConceptCatalog.Embedded;

    /// <summary>The names of three shared-scope concepts.</summary>
    private static readonly string[] Shared = [.. Catalog.Concepts.Where(concept => !concept.IsWordScope).Take(3).Select(concept => concept.Name)];

    /// <summary>The name of a word-scope concept.</summary>
    private static readonly string WordScope = Catalog.Concepts.First(concept => concept.IsWordScope).Name;

    /// <summary>Proves a prior renders to one canonical text whatever the order of its weights, and reads back to the same prior and the same hash.</summary>
    [Fact]
    public void ConceptPrior_Serialize_AnyOrder_IsCanonicalAndRoundTrips()
    {
        // Arrange
        PriorWeight[] weights = [new("verb", Shared[1], -7), new("noun", Shared[0], 12), new("noun", Shared[2], 31), new("verb", Shared[0], 5)];
        var prior = new ConceptPrior(Catalog, 64, 19.6f, weights);
        var reordered = new ConceptPrior(Catalog, 64, 19.6f, weights.Reverse());

        // Act
        var bytes = prior.Serialize();
        var parsed = ConceptPrior.Parse(bytes, Catalog);

        // Assert
        Assert.Equal(bytes, reordered.Serialize());
        Assert.Equal(prior.Sha256, parsed.Sha256);
        Assert.Equal(prior.Weights, parsed.Weights);
        Assert.Equal(64, parsed.Scale);
        Assert.Equal(19.6f, parsed.Temperature);
        Assert.Equal(["noun", "noun", "verb", "verb"], parsed.Weights.Select(weight => weight.Role).ToArray());
        var text = Encoding.UTF8.GetString(bytes);
        Assert.StartsWith("# concept-prior\t1\n# scale\t64\n# temperature\t19.6\n# concepts-sha256\t" + Catalog.Sha256Hex + "\nrole\tconcept\tweight\n", text, StringComparison.Ordinal);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', text);
    }

    /// <summary>Proves the hash is the SHA-256 of the file and changes with a single weight.</summary>
    [Fact]
    public void ConceptPrior_Sha256_ChangesWithAnyWeight()
    {
        // Arrange
        var one = new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12)]);
        var other = new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 13)]);

        // Act / Assert
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(one.Serialize())).ToLowerInvariant(), one.Sha256);
        Assert.NotEqual(one.Sha256, other.Sha256);
        Assert.Equal(64, one.Sha256.Length);
    }

    /// <summary>Proves the file round trips through the file system.</summary>
    [Fact]
    public void ConceptPrior_SaveAndLoad_RoundTrips()
    {
        // Arrange
        var path = Path.Combine(Path.GetTempPath(), "concept-prior-" + Guid.NewGuid().ToString("N") + ".tsv");
        var prior = new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12), new PriorWeight("verb", Shared[1], -40)]);
        try
        {
            // Act
            prior.Save(path);
            var loaded = ConceptPrior.Load(path, Catalog);

            // Assert
            Assert.Equal(prior.Serialize(), File.ReadAllBytes(path));
            Assert.Equal(prior.Weights, loaded.Weights);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Proves a missing file is a data error, not an IO error.</summary>
    [Fact]
    public void ConceptPrior_Load_MissingFile_ThrowsInvalidDataException() =>
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Load(Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N")), Catalog));

    /// <summary>Proves the empty prior has no weight, scores zero everywhere and writes a valid empty file.</summary>
    [Fact]
    public void ConceptPrior_None_HasNoWeights()
    {
        // Arrange
        var none = ConceptPrior.None(Catalog);

        // Act / Assert
        Assert.Equal(0, none.Count);
        Assert.Empty(none.ToModelInput());
        Assert.Equal(0, none.Sum("noun", UInt128.MaxValue));
        Assert.Equal(0, ConceptPrior.Parse(none.Serialize(), Catalog).Count);
    }

    /// <summary>Proves the sum adds the weights of the active concepts of a role only, in integer units.</summary>
    [Fact]
    public void ConceptPrior_Sum_ActiveConcepts_AddsTheRoleWeightsOnly()
    {
        // Arrange
        var prior = new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12), new PriorWeight("noun", Shared[2], 31), new PriorWeight("verb", Shared[0], -5)]);
        var index = Catalog.Concepts.ToList().FindIndex(concept => concept.Name == Shared[0]);
        var other = Catalog.Concepts.ToList().FindIndex(concept => concept.Name == Shared[2]);
        var high = Catalog.Count - 1;

        // Act / Assert
        Assert.Equal(12, prior.Sum("noun", UInt128.One << index));
        Assert.Equal(43, prior.Sum("noun", (UInt128.One << index) | (UInt128.One << other)));
        Assert.Equal(12, prior.Sum("noun", (UInt128.One << index) | (UInt128.One << high)));
        Assert.Equal(-5, prior.Sum("verb", UInt128.One << index));
        Assert.Equal(0, prior.Sum("adj", UInt128.One << index));
        Assert.Equal(0, prior.Sum("noun", UInt128.Zero));
        Assert.Throws<ArgumentNullException>(() => prior.Sum(null!, UInt128.Zero));
    }

    /// <summary>Proves the model input names each weight by the concept's feature key, in file order.</summary>
    [Fact]
    public void ConceptPrior_ToModelInput_UsesTheCatalogFeatureKeys()
    {
        // Arrange
        var prior = new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("verb", Shared[1], -7), new PriorWeight("noun", Shared[0], 12)]);
        var first = Catalog.Concepts.ToList().FindIndex(concept => concept.Name == Shared[0]);
        var second = Catalog.Concepts.ToList().FindIndex(concept => concept.Name == Shared[1]);

        // Act
        var input = prior.ToModelInput();

        // Assert
        Assert.Equal([new ModelPriorInput("noun", Catalog.FeatureKey(first), 12), new ModelPriorInput("verb", Catalog.FeatureKey(second), -7)], input.ToArray());
    }

    /// <summary>Proves the prior checks that it was stored with the scale and temperature of the settings that use it.</summary>
    [Fact]
    public void ConceptPrior_RequireStoredWith_OtherScaleOrTemperature_Throws()
    {
        // Arrange
        var prior = new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12)]);

        // Act / Assert
        prior.RequireStoredWith(FitSettings.Default);
        Assert.Throws<InvalidDataException>(() => prior.RequireStoredWith(FitSettings.Default with { Scale = 32 }));
        Assert.Throws<InvalidDataException>(() => prior.RequireStoredWith(FitSettings.Default with { TemperatureStep = 100 }));
        ConceptPrior.None(Catalog).RequireStoredWith(FitSettings.Default with { Scale = 32 });
        Assert.Throws<ArgumentNullException>(() => prior.RequireStoredWith(null!));
    }

    /// <summary>Proves the constructor rejects every weight the model could not use.</summary>
    [Fact]
    public void ConceptPrior_Constructor_InvalidWeights_ThrowsInvalidDataException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => new ConceptPrior(null!, 64, 19.6f, []));
        Assert.Throws<ArgumentNullException>(() => new ConceptPrior(Catalog, 64, 19.6f, null!));
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", "no such concept", 3)]));
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", WordScope, 3)]));
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 0)]));
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], short.MinValue)]));
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("", Shared[0], 3)]));
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("no\tun", Shared[0], 3)]));
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 3), new PriorWeight("noun", Shared[0], 4)]));
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 0, 19.6f, [new PriorWeight("noun", Shared[0], 3)]));
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 0f, [new PriorWeight("noun", Shared[0], 3)]));
    }

    /// <summary>Proves the constructor refuses every role the reading-id grammar forbids, so the model writer is never the first to reject it.</summary>
    /// <param name="role">The malformed role.</param>
    [Theory]
    [InlineData("")]
    [InlineData("Noun")]
    [InlineData("NOUN")]
    [InlineData("no un")]
    [InlineData(" noun")]
    [InlineData("noun ")]
    [InlineData("-noun")]
    [InlineData("noun-")]
    [InlineData(".noun")]
    [InlineData("noun.")]
    [InlineData("noun..past")]
    [InlineData("a.b.c")]
    [InlineData("no_un")]
    [InlineData("n\u00F6un")]
    [InlineData("n\u043E")]
    [InlineData("noun\n")]
    [InlineData("no\u0000un")]
    public void ConceptPrior_Constructor_MalformedRole_ThrowsInvalidDataException(string role) =>
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight(role, Shared[0], 3)]));

    /// <summary>Proves a role longer than the longest reading id is refused and the longest accepted role is kept.</summary>
    [Fact]
    public void ConceptPrior_Constructor_RoleLength_RefusesOnlyWhatTheGrammarRefuses()
    {
        // Arrange: a reading id is at most 64 characters and the prior role is the text after "a."
        var longest = new string('a', ReadingIdSyntax.MaxLength - 2);
        var tooLong = new string('a', ReadingIdSyntax.MaxLength - 1);

        // Act
        var prior = new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight(longest, Shared[0], 3)]);

        // Assert
        Assert.Equal(longest, prior.Weights[0].Role);
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight(tooLong, Shared[0], 3)]));
    }

    /// <summary>Proves the roles the grammar allows are accepted, and that they are exactly the roles the model writer takes.</summary>
    /// <param name="role">The well-formed role.</param>
    [Theory]
    [InlineData("noun")]
    [InlineData("verb-past")]
    [InlineData("a1")]
    [InlineData("0")]
    [InlineData("noun.proper")]
    public void ConceptPrior_Constructor_WellFormedRole_IsAcceptedAndWritable(string role)
    {
        // Arrange
        var prior = new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight(role, Shared[0], 3)]);

        // Act / Assert: the model writer accepts the same input
        Assert.Equal(role, prior.Weights[0].Role);
        Assert.Single(prior.ToModelInput());
        Assert.True(ReadingIdSyntax.IsValid("a." + role));
    }

    /// <summary>Proves the reader refuses a file whose role is outside the grammar, naming it at parse time.</summary>
    /// <param name="role">The malformed role written in the file.</param>
    [Theory]
    [InlineData("Noun")]
    [InlineData("no un")]
    [InlineData("-noun")]
    [InlineData("noun-")]
    [InlineData("n\u00F6un")]
    [InlineData("a.b.c")]
    public void ConceptPrior_Parse_MalformedRole_ThrowsInvalidDataException(string role)
    {
        // Arrange
        var good = Encoding.UTF8.GetString(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12), new PriorWeight("noun", Shared[1], 13)]).Serialize());
        var bytes = Encoding.UTF8.GetBytes(good.Replace("\nnoun\t", "\n" + role + "\t", StringComparison.Ordinal));

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(bytes, Catalog));
    }

    /// <summary>Proves the reader refuses a file that is not exactly the canonical text, and names the line.</summary>
    [Theory]
    [InlineData("bom")]
    [InlineData("crlf")]
    [InlineData("no-final-newline")]
    [InlineData("empty")]
    [InlineData("short-header")]
    [InlineData("wrong-version")]
    [InlineData("wrong-scale-line")]
    [InlineData("scale-not-integer")]
    [InlineData("temperature-not-canonical")]
    [InlineData("other-catalog")]
    [InlineData("wrong-table-header")]
    [InlineData("two-cells")]
    [InlineData("weight-plus-sign")]
    [InlineData("weight-zero")]
    [InlineData("weight-too-large")]
    [InlineData("unordered")]
    [InlineData("repeated")]
    [InlineData("unknown-concept")]
    [InlineData("word-scope-concept")]
    [InlineData("invalid-utf8")]
    public void ConceptPrior_Parse_NonCanonicalFile_ThrowsInvalidDataException(string defect)
    {
        // Arrange
        var good = Encoding.UTF8.GetString(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12), new PriorWeight("noun", Shared[1], 13)]).Serialize());
        var lines = good[..^1].Split('\n').ToList();
        byte[] bytes = defect switch
        {
            "bom" => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(good)],
            "crlf" => Encoding.UTF8.GetBytes(good.Replace("\n", "\r\n", StringComparison.Ordinal)),
            "no-final-newline" => Encoding.UTF8.GetBytes(good[..^1]),
            "empty" => [],
            "short-header" => Encoding.UTF8.GetBytes(string.Join('\n', lines.Take(3)) + "\n"),
            "wrong-version" => Encoding.UTF8.GetBytes(good.Replace("# concept-prior\t1", "# concept-prior\t2", StringComparison.Ordinal)),
            "wrong-scale-line" => Encoding.UTF8.GetBytes(good.Replace("# scale", "# size", StringComparison.Ordinal)),
            "scale-not-integer" => Encoding.UTF8.GetBytes(good.Replace("# scale\t64", "# scale\t6.4", StringComparison.Ordinal)),
            "temperature-not-canonical" => Encoding.UTF8.GetBytes(good.Replace("19.6", "19.60", StringComparison.Ordinal)),
            "other-catalog" => Encoding.UTF8.GetBytes(good.Replace(Catalog.Sha256Hex, new string('0', 64), StringComparison.Ordinal)),
            "wrong-table-header" => Encoding.UTF8.GetBytes(good.Replace("role\tconcept\tweight", "role\tconcept\tvalue", StringComparison.Ordinal)),
            "two-cells" => Encoding.UTF8.GetBytes(good + "noun\tx\n"),
            "weight-plus-sign" => Encoding.UTF8.GetBytes(good.Replace("\t12\n", "\t+12\n", StringComparison.Ordinal)),
            "weight-zero" => Encoding.UTF8.GetBytes(good.Replace("\t12\n", "\t0\n", StringComparison.Ordinal)),
            "weight-too-large" => Encoding.UTF8.GetBytes(good.Replace("\t12\n", "\t40000\n", StringComparison.Ordinal)),
            "unordered" => Encoding.UTF8.GetBytes(string.Join('\n', [.. lines.Take(5), lines[6], lines[5]]) + "\n"),
            "repeated" => Encoding.UTF8.GetBytes(good + lines[6] + "\n"),
            "unknown-concept" => Encoding.UTF8.GetBytes(good.Replace(Shared[0], "zzz not a concept", StringComparison.Ordinal)),
            "word-scope-concept" => Encoding.UTF8.GetBytes(good.Replace(Shared[0], WordScope, StringComparison.Ordinal)),
            _ => [0xFF, 0xFE, 0xFD],
        };

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(bytes, Catalog));
    }

    /// <summary>Proves the reader rejects null arguments.</summary>
    [Fact]
    public void ConceptPrior_Parse_NullArguments_Throws()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => ConceptPrior.Parse(null!, Catalog));
        Assert.Throws<ArgumentNullException>(() => ConceptPrior.Parse([], null!));
        Assert.Throws<ArgumentNullException>(() => ConceptPrior.Load(null!, Catalog));
        Assert.Throws<ArgumentNullException>(() => new ConceptPrior(Catalog, 1, 1f, []).Save(null!));
    }
}
