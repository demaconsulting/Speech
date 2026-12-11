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
    /// <summary>The 1-based number of the table header line of a file.</summary>
    private const int HeaderLine = 16;

    /// <summary>The embedded catalog.</summary>
    private static readonly ConceptCatalog Catalog = ConceptCatalog.Embedded;

    /// <summary>The names of three shared-scope concepts.</summary>
    private static readonly string[] Shared = [.. Catalog.Concepts.Where(concept => !concept.IsWordScope).Take(3).Select(concept => concept.Name)];

    /// <summary>The name of a word-scope concept.</summary>
    private static readonly string WordScope = Catalog.Concepts.First(concept => concept.IsWordScope).Name;

    /// <summary>The provenance the tests give a prior: a fit of the default recipe on data with the hash of 64 twos.</summary>
    private static readonly PriorProvenance Provenance = new(1, "0.1.0", 2, 3, 10, 30, 2, new string('2', 64), 14816, 15971, 9277);

    /// <summary>The fifteen metadata lines of a file of <see cref="Provenance"/> up to the table header, as a prior of scale 64 and temperature 19.6 renders them.</summary>
    private static readonly string[] MetadataLines =
    [
        "# concept-prior\t2",
        "# scale\t64",
        "# temperature\t19.6",
        "# concepts-sha256\t" + Catalog.Sha256Hex,
        "# concepts-version\t1",
        "# tagger-version\t0.1.0",
        "# feature-set-version\t2",
        "# trainer-version\t3",
        "# lambda-prior\t10",
        "# prune-threshold\t30",
        "# natural-weight\t2",
        "# data-sha256\t" + new string('2', 64),
        "# lemma-cv-correct\t14816",
        "# lemma-cv-rows\t15971",
        "# lemma-cv-bp\t9277",
    ];

    /// <summary>
    ///     Gives a prior the provenance of <see cref="Provenance"/>, so it has a file form.
    /// </summary>
    /// <param name="prior">The prior.</param>
    /// <returns>The prior with provenance.</returns>
    private static ConceptPrior Recorded(ConceptPrior prior) => prior.WithProvenance(Provenance);

    /// <summary>Proves a prior renders to one canonical text whatever the order of its weights, and reads back to the same prior, the same provenance and the same hash.</summary>
    [Fact]
    public void ConceptPrior_Serialize_AnyOrder_IsCanonicalAndRoundTrips()
    {
        // Arrange
        PriorWeight[] weights = [new("verb", Shared[1], -7), new("noun", Shared[0], 12), new("noun", Shared[2], 31), new("verb", Shared[0], 5)];
        var prior = Recorded(new ConceptPrior(Catalog, 64, 19.6f, weights));
        var reordered = Recorded(new ConceptPrior(Catalog, 64, 19.6f, weights.Reverse()));

        // Act
        var bytes = prior.Serialize();
        var parsed = ConceptPrior.Parse(bytes, Catalog);

        // Assert
        Assert.Equal(bytes, reordered.Serialize());
        Assert.Equal(prior.Sha256, parsed.Sha256);
        Assert.Equal(prior.Weights, parsed.Weights);
        Assert.Equal(Provenance, parsed.Provenance);
        Assert.Equal(64, parsed.Scale);
        Assert.Equal(19.6f, parsed.Temperature);
        Assert.Equal(["noun", "noun", "verb", "verb"], parsed.Weights.Select(weight => weight.Role).ToArray());
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Equal(2, ConceptPrior.FileVersion);
        Assert.Equal(ConceptPrior.MetadataLineCount, MetadataLines.Length);
        Assert.StartsWith(string.Join('\n', MetadataLines) + "\nrole\tconcept\tweight\n", text, StringComparison.Ordinal);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', text);
    }

    /// <summary>Proves the hash is the SHA-256 of the file and changes with a single weight and with the provenance.</summary>
    [Fact]
    public void ConceptPrior_Sha256_ChangesWithAnyWeightAndTheProvenance()
    {
        // Arrange
        var one = Recorded(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12)]));
        var other = Recorded(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 13)]));
        var elsewhere = one.WithProvenance(Provenance with { DataSha256 = new string('3', 64) });

        // Act / Assert
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(one.Serialize())).ToLowerInvariant(), one.Sha256);
        Assert.NotEqual(one.Sha256, other.Sha256);
        Assert.NotEqual(one.Sha256, elsewhere.Sha256);
        Assert.Equal(64, one.Sha256.Length);
    }

    /// <summary>Proves the file round trips through the file system.</summary>
    [Fact]
    public void ConceptPrior_SaveAndLoad_RoundTrips()
    {
        // Arrange
        var path = Path.Combine(Path.GetTempPath(), "concept-prior-" + Guid.NewGuid().ToString("N") + ".tsv");
        var prior = Recorded(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12), new PriorWeight("verb", Shared[1], -40)]));
        try
        {
            // Act
            prior.Save(path);
            var loaded = ConceptPrior.Load(path, Catalog);

            // Assert
            Assert.Equal(prior.Serialize(), File.ReadAllBytes(path));
            Assert.Equal(prior.Weights, loaded.Weights);
            Assert.Equal(prior.Provenance, loaded.Provenance);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Proves a prior without provenance exists only in memory: it cannot be saved, described for the record or given to a record block, and its text is not a valid file.</summary>
    [Fact]
    public void ConceptPrior_WithoutProvenance_HasNoFileForm()
    {
        // Arrange
        var path = Path.Combine(Path.GetTempPath(), "concept-prior-" + Guid.NewGuid().ToString("N") + ".tsv");
        var unrecorded = new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12)]);

        // Act / Assert
        Assert.Null(unrecorded.Provenance);
        Assert.Throws<InvalidOperationException>(() => unrecorded.Save(path));
        Assert.False(File.Exists(path));
        Assert.Throws<InvalidOperationException>(() => unrecorded.ToRecord());
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(unrecorded.Serialize(), Catalog));
        Assert.NotEqual(Recorded(unrecorded).Sha256, unrecorded.Sha256);
    }

    /// <summary>Proves the record block of a prior copies its hash, size, scale, temperature and provenance.</summary>
    [Fact]
    public void ConceptPrior_ToRecord_CopiesTheFileAndItsProvenance()
    {
        // Arrange
        var prior = Recorded(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12), new PriorWeight("verb", Shared[1], -40)]));

        // Act
        var record = prior.ToRecord();

        // Assert
        Assert.Equal(new PriorRecord(prior.Sha256, 2, 64, 19.6f, Provenance), record);
        record.Validate();
    }

    /// <summary>Proves a provenance that is not valid, or one given to the never-fitted prior, is refused when it is attached.</summary>
    [Fact]
    public void ConceptPrior_WithProvenance_InvalidOrOnNone_Throws()
    {
        // Arrange
        var prior = new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12)]);

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => prior.WithProvenance(null!));
        Assert.Throws<InvalidDataException>(() => prior.WithProvenance(Provenance with { LemmaCvBasisPoints = 1 }));
        Assert.Throws<InvalidDataException>(() => ConceptPrior.None(Catalog).WithProvenance(Provenance));
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, 64, 19.6f, [], Provenance with { DataSha256 = "abc" }));
    }

    /// <summary>Proves a missing file is a data error, not an IO error.</summary>
    [Fact]
    public void ConceptPrior_Load_MissingFile_ThrowsInvalidDataException() =>
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Load(Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N")), Catalog));

    /// <summary>
    ///     Proves the in-memory prior without a recipe has no weight and scores zero everywhere, and that its bytes are not a
    ///     valid prior file (a file always carries the scale and temperature of the recipe, with or without a weight).
    /// </summary>
    [Fact]
    public void ConceptPrior_None_HasNoWeights()
    {
        // Arrange
        var none = ConceptPrior.None(Catalog);

        // Act / Assert
        Assert.Equal(0, none.Count);
        Assert.Empty(none.ToModelInput());
        Assert.Equal(0, none.Sum("noun", UInt128.MaxValue));
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(none.Serialize(), Catalog));
    }

    /// <summary>Proves the empty prior that train-prior writes is stored with the recipe, reads back and is accepted by the recipe that wrote it.</summary>
    [Fact]
    public void ConceptPrior_Parse_ExplicitEmptyPrior_ReadsBackAndIsAcceptedByItsRecipe()
    {
        // Arrange
        var empty = Recorded(ConceptPriorTrainer.Empty(FitSettings.Default));

        // Act
        var parsed = ConceptPrior.Parse(empty.Serialize(), Catalog);

        // Assert
        Assert.Equal(0, parsed.Count);
        Assert.Equal(FitSettings.Default.Scale, parsed.Scale);
        Assert.Equal(FitSettings.Default.Temperature, parsed.Temperature);
        Assert.Equal(empty.Sha256, parsed.Sha256);
        Assert.Equal(Provenance, parsed.Provenance);
        parsed.RequireStoredWith(FitSettings.Default);
    }

    /// <summary>Proves a prior without weights is stored with the recipe's scale and temperature and refuses another recipe, like a fitted one.</summary>
    [Fact]
    public void ConceptPrior_RequireStoredWith_EmptyPriorOfAnotherRecipe_Throws()
    {
        // Arrange
        var empty = ConceptPriorTrainer.Empty(FitSettings.Default);
        var other = ConceptPrior.Parse(Recorded(ConceptPriorTrainer.Empty(FitSettings.Default with { Scale = 32 })).Serialize(), Catalog);

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => empty.RequireStoredWith(FitSettings.Default with { Scale = 32 }));
        Assert.Throws<InvalidDataException>(() => empty.RequireStoredWith(FitSettings.Default with { TemperatureStep = 100 }));
        Assert.Throws<InvalidDataException>(() => other.RequireStoredWith(FitSettings.Default));
        other.RequireStoredWith(FitSettings.Default with { Scale = 32 });
    }

    /// <summary>Proves the constructor refuses a prior without weights whose scale or temperature is unusable.</summary>
    /// <param name="scale">The scale.</param>
    /// <param name="temperature">The temperature.</param>
    [Theory]
    [InlineData(0, 19.6f)]
    [InlineData(-1, 19.6f)]
    [InlineData(64, 0f)]
    [InlineData(64, -19.6f)]
    [InlineData(64, float.NaN)]
    [InlineData(64, float.PositiveInfinity)]
    [InlineData(64, float.NegativeInfinity)]
    public void ConceptPrior_Constructor_EmptyPriorWithUnusableSettings_ThrowsInvalidDataException(int scale, float temperature)
    {
        // Act / Assert
        Assert.Throws<InvalidDataException>(() => new ConceptPrior(Catalog, scale, temperature, []));
    }

    /// <summary>Proves the reader refuses an empty prior file whose scale or temperature is unusable, as it does one with weights.</summary>
    /// <param name="scale">The scale text of the file.</param>
    /// <param name="temperature">The temperature text of the file.</param>
    [Theory]
    [InlineData("0", "19.6")]
    [InlineData("-1", "19.6")]
    [InlineData("64", "0")]
    [InlineData("64", "-19.6")]
    [InlineData("64", "NaN")]
    [InlineData("64", "Infinity")]
    [InlineData("64", "-Infinity")]
    [InlineData("0", "0")]
    public void ConceptPrior_Parse_EmptyPriorWithUnusableSettings_ThrowsInvalidDataException(string scale, string temperature)
    {
        // Arrange
        var bytes = EmptyFile("2", scale, temperature, Catalog.Sha256Hex);

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(bytes, Catalog));
    }

    /// <summary>Proves the reader refuses an empty prior file of another layout version or another catalog, and accepts the same file with valid metadata.</summary>
    [Fact]
    public void ConceptPrior_Parse_EmptyPriorMetadata_ChecksVersionAndCatalogHash()
    {
        // Act / Assert
        Assert.Equal(0, ConceptPrior.Parse(EmptyFile("2", "64", "19.6", Catalog.Sha256Hex), Catalog).Count);
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(EmptyFile("1", "64", "19.6", Catalog.Sha256Hex), Catalog));
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(EmptyFile("3", "64", "19.6", Catalog.Sha256Hex), Catalog));
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(EmptyFile("2", "64", "19.6", new string('0', 64)), Catalog));
    }

    /// <summary>Proves a file of the previous format (version 1, which has no provenance) is refused naming the version and asking for train-prior, whether it has weights or not.</summary>
    [Fact]
    public void ConceptPrior_Parse_VersionOneFile_IsRefusedAsAnOldFormat()
    {
        // Arrange: the layout of version 1: four metadata lines, the header, the weights
        var version1 = Encoding.UTF8.GetBytes($"# concept-prior\t1\n# scale\t64\n# temperature\t19.6\n# concepts-sha256\t{Catalog.Sha256Hex}\nrole\tconcept\tweight\nnoun\t{Shared[0]}\t12\n");

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(version1, Catalog));

        // Assert
        Assert.Contains("file version '1', not 2", exception.Message, StringComparison.Ordinal);
        Assert.Contains("train-prior", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Renders the bytes of a prior file without weights with the given metadata text and the provenance of <see cref="Provenance"/>.
    /// </summary>
    /// <param name="version">The file version text.</param>
    /// <param name="scale">The scale text.</param>
    /// <param name="temperature">The temperature text.</param>
    /// <param name="catalogHash">The catalog hash text.</param>
    /// <returns>The file bytes.</returns>
    private static byte[] EmptyFile(string version, string scale, string temperature, string catalogHash) =>
        Encoding.UTF8.GetBytes(
            $"# concept-prior\t{version}\n# scale\t{scale}\n# temperature\t{temperature}\n# concepts-sha256\t{catalogHash}\n"
            + string.Join('\n', MetadataLines.Skip(4)) + "\nrole\tconcept\tweight\n");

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
        var good = Encoding.UTF8.GetString(Recorded(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12), new PriorWeight("noun", Shared[1], 13)])).Serialize());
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
        var good = Encoding.UTF8.GetString(Recorded(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12), new PriorWeight("noun", Shared[1], 13)])).Serialize());
        var lines = good[..^1].Split('\n').ToList();
        byte[] bytes = defect switch
        {
            "bom" => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(good)],
            "crlf" => Encoding.UTF8.GetBytes(good.Replace("\n", "\r\n", StringComparison.Ordinal)),
            "no-final-newline" => Encoding.UTF8.GetBytes(good[..^1]),
            "empty" => [],
            "short-header" => Encoding.UTF8.GetBytes(string.Join('\n', lines.Take(3)) + "\n"),
            "wrong-version" => Encoding.UTF8.GetBytes(good.Replace("# concept-prior\t2", "# concept-prior\t1", StringComparison.Ordinal)),
            "wrong-scale-line" => Encoding.UTF8.GetBytes(good.Replace("# scale", "# size", StringComparison.Ordinal)),
            "scale-not-integer" => Encoding.UTF8.GetBytes(good.Replace("# scale\t64", "# scale\t6.4", StringComparison.Ordinal)),
            "temperature-not-canonical" => Encoding.UTF8.GetBytes(good.Replace("19.6", "19.60", StringComparison.Ordinal)),
            "other-catalog" => Encoding.UTF8.GetBytes(good.Replace(Catalog.Sha256Hex, new string('0', 64), StringComparison.Ordinal)),
            "wrong-table-header" => Encoding.UTF8.GetBytes(good.Replace("role\tconcept\tweight", "role\tconcept\tvalue", StringComparison.Ordinal)),
            "two-cells" => Encoding.UTF8.GetBytes(good + "noun\tx\n"),
            "weight-plus-sign" => Encoding.UTF8.GetBytes(good.Replace("\t12\n", "\t+12\n", StringComparison.Ordinal)),
            "weight-zero" => Encoding.UTF8.GetBytes(good.Replace("\t12\n", "\t0\n", StringComparison.Ordinal)),
            "weight-too-large" => Encoding.UTF8.GetBytes(good.Replace("\t12\n", "\t40000\n", StringComparison.Ordinal)),
            "unordered" => Encoding.UTF8.GetBytes(string.Join('\n', [.. lines.Take(HeaderLine), lines[HeaderLine + 1], lines[HeaderLine]]) + "\n"),
            "repeated" => Encoding.UTF8.GetBytes(good + lines[HeaderLine] + "\n"),
            "unknown-concept" => Encoding.UTF8.GetBytes(good.Replace(Shared[0], "zzz not a concept", StringComparison.Ordinal)),
            "word-scope-concept" => Encoding.UTF8.GetBytes(good.Replace(Shared[0], WordScope, StringComparison.Ordinal)),
            _ => [0xFF, 0xFE, 0xFD],
        };

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(bytes, Catalog));
    }

    /// <summary>
    ///     Proves the provenance lines are read as strictly as the other metadata: every line of the provenance, when it is damaged
    ///     alone (a value that is not in its canonical text, out of range or inconsistent, a name that is unknown, a line that is
    ///     missing, repeated, reordered, added or empty), makes the file invalid, so no field of the provenance can be edited without
    ///     the reader naming it.
    /// </summary>
    /// <param name="defect">The line (by its name) and the damage, as <c>name:damage</c>.</param>
    [Theory]
    [InlineData("concepts-version:leading-zero")]
    [InlineData("concepts-version:zero")]
    [InlineData("concepts-version:plus-sign")]
    [InlineData("concepts-version:not-a-number")]
    [InlineData("tagger-version:empty")]
    [InlineData("tagger-version:space")]
    [InlineData("tagger-version:too-long")]
    [InlineData("feature-set-version:leading-zero")]
    [InlineData("feature-set-version:negative")]
    [InlineData("trainer-version:leading-zero")]
    [InlineData("trainer-version:negative")]
    [InlineData("lambda-prior:trailing-zero")]
    [InlineData("lambda-prior:zero")]
    [InlineData("lambda-prior:not-a-number")]
    [InlineData("lambda-prior:infinity")]
    [InlineData("prune-threshold:leading-zero")]
    [InlineData("prune-threshold:too-large")]
    [InlineData("natural-weight:zero")]
    [InlineData("natural-weight:too-large")]
    [InlineData("data-sha256:short")]
    [InlineData("data-sha256:upper-case")]
    [InlineData("data-sha256:not-hex")]
    [InlineData("lemma-cv-correct:above-rows")]
    [InlineData("lemma-cv-correct:negative")]
    [InlineData("lemma-cv-correct:leading-zero")]
    [InlineData("lemma-cv-rows:below-correct")]
    [InlineData("lemma-cv-bp:inconsistent")]
    [InlineData("lemma-cv-bp:leading-zero")]
    [InlineData("lemma-cv-bp:too-large")]
    [InlineData("any:missing-line")]
    [InlineData("any:repeated-line")]
    [InlineData("any:reordered-lines")]
    [InlineData("any:unknown-line")]
    [InlineData("any:unknown-line-after-provenance")]
    [InlineData("any:renamed-line")]
    [InlineData("any:no-value")]
    [InlineData("any:two-values")]
    [InlineData("any:no-tab")]
    public void ConceptPrior_Parse_DamagedProvenance_ThrowsInvalidDataException(string defect)
    {
        // Arrange
        var (name, damage) = (defect[..defect.IndexOf(':', StringComparison.Ordinal)], defect[(defect.IndexOf(':', StringComparison.Ordinal) + 1)..]);
        var good = Encoding.UTF8.GetString(Recorded(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12)])).Serialize());
        var lines = good[..^1].Split('\n').ToList();
        var index = name == "any" ? 8 : lines.FindIndex(line => line.StartsWith("# " + name + "\t", StringComparison.Ordinal));
        Assert.True(index >= 4, $"the line {name} must be in the file");
        var value = lines[index][(lines[index].IndexOf('\t', StringComparison.Ordinal) + 1)..];
        var damaged = lines.ToList();
        var replacement = damage switch
        {
            "leading-zero" => "0" + value,
            "zero" => "0",
            "plus-sign" => "+" + value,
            "not-a-number" => "abc",
            "negative" => "-1",
            "empty" => string.Empty,
            "space" => "0.1 0",
            "too-long" => new string('a', PriorProvenance.MaximumTaggerVersionLength + 1),
            "trailing-zero" => value + ".0",
            "infinity" => "Infinity",
            "too-large" => "100000",
            "short" => value[1..],
            "upper-case" => new string('A', 64),
            "not-hex" => new string('g', 64),
            "above-rows" => "15972",
            "below-correct" => "14815",
            "inconsistent" => "9278",
            _ => null,
        };
        if (replacement is not null)
        {
            damaged[index] = "# " + name + "\t" + replacement;
        }
        else
        {
            switch (damage)
            {
                case "missing-line":
                    damaged.RemoveAt(index);
                    break;
                case "repeated-line":
                    damaged.Insert(index, lines[index]);
                    break;
                case "reordered-lines":
                    (damaged[index], damaged[index + 1]) = (damaged[index + 1], damaged[index]);
                    break;
                case "unknown-line":
                    damaged.Insert(index, "# note\thand edit");
                    break;
                case "unknown-line-after-provenance":
                    damaged.Insert(ConceptPrior.MetadataLineCount, "# note\thand edit");
                    break;
                case "renamed-line":
                    damaged[index] = lines[index].Replace("# ", "# x-", StringComparison.Ordinal);
                    break;
                case "no-value":
                    damaged[index] = lines[index][..lines[index].IndexOf('\t', StringComparison.Ordinal)];
                    break;
                case "two-values":
                    damaged[index] += "\textra";
                    break;
                default:
                    damaged[index] = lines[index].Replace('\t', ' ');
                    break;
            }
        }

        Assert.NotEqual(lines, damaged);
        var bytes = Encoding.UTF8.GetBytes(string.Join('\n', damaged) + "\n");

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(bytes, Catalog));
    }

    /// <summary>
    ///     Proves a number of the file in another spelling of the same value (a leading zero, a plus sign, a fraction, an exponent, white
    ///     space) is refused, so a file edited to a spelling that parses to the same value cannot pass as the artifact it was edited from.
    /// </summary>
    /// <param name="field">The number: scale, temperature or weight.</param>
    /// <param name="spelling">The other spelling of the value (64, 19.6 and 12).</param>
    [Theory]
    [InlineData("scale", "064")]
    [InlineData("scale", "+64")]
    [InlineData("scale", "6.4e1")]
    [InlineData("scale", "6.4E1")]
    [InlineData("scale", "64.0")]
    [InlineData("scale", "64 ")]
    [InlineData("scale", " 64")]
    [InlineData("scale", "0064")]
    [InlineData("temperature", "019.6")]
    [InlineData("temperature", "+19.6")]
    [InlineData("temperature", "1.96e1")]
    [InlineData("temperature", "19.60")]
    [InlineData("temperature", "19.6 ")]
    [InlineData("weight", "012")]
    [InlineData("weight", "+12")]
    [InlineData("weight", "12.0")]
    [InlineData("weight", "1.2e1")]
    [InlineData("weight", "12 ")]
    public void ConceptPrior_Parse_NumberInAnotherSpellingOfTheSameValue_IsRefused(string field, string spelling)
    {
        // Arrange
        var good = Encoding.UTF8.GetString(Recorded(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12)])).Serialize());
        var edited = field switch
        {
            "scale" => good.Replace("# scale\t64\n", $"# scale\t{spelling}\n", StringComparison.Ordinal),
            "temperature" => good.Replace("# temperature\t19.6\n", $"# temperature\t{spelling}\n", StringComparison.Ordinal),
            _ => good.Replace("\t12\n", $"\t{spelling}\n", StringComparison.Ordinal),
        };
        Assert.NotEqual(good, edited);
        var bytes = Encoding.UTF8.GetBytes(edited);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => ConceptPrior.Parse(bytes, Catalog));

        // Assert: the number is named as not canonical (scale, temperature) or as not an integer weight (weight)
        Assert.True(
            exception.Message.Contains("canonical", StringComparison.Ordinal) || exception.Message.Contains("integer weight", StringComparison.Ordinal),
            exception.Message);
    }

    /// <summary>
    ///     Proves no line of the file can be changed to another text that parses to the same values: for every line (metadata and weights) a
    ///     trailing blank, a trailing tab, a leading blank and a doubled line feed are refused, and the one text that is accepted renders back to
    ///     exactly the bytes that were read.
    /// </summary>
    [Fact]
    public void ConceptPrior_Parse_EveryLineEditedToTheSameValues_IsRefusedAndTheAcceptedTextRendersBackToItself()
    {
        // Arrange
        var prior = Recorded(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12), new PriorWeight("noun", Shared[1], 13)]));
        var good = Encoding.UTF8.GetString(prior.Serialize());
        var lines = good[..^1].Split('\n');
        var failures = new List<string>();

        // Act
        for (var index = 0; index < lines.Length; index++)
        {
            foreach (var (name, edit) in new (string, Func<string, string>)[]
            {
                ("trailing blank", static line => line + " "),
                ("trailing tab", static line => line + "\t"),
                ("leading blank", static line => " " + line),
                ("doubled line feed", static line => line + "\n"),
            })
            {
                var edited = lines.ToArray();
                edited[index] = edit(edited[index]);
                var bytes = Encoding.UTF8.GetBytes(string.Join('\n', edited) + "\n");
                if (Record.Exception(() => ConceptPrior.Parse(bytes, Catalog)) is not InvalidDataException)
                {
                    failures.Add($"line {index + 1} with a {name} was accepted");
                }
            }
        }

        var accepted = ConceptPrior.Parse(Encoding.UTF8.GetBytes(good), Catalog);

        // Assert
        Assert.Empty(failures);
        Assert.Equal(Encoding.UTF8.GetBytes(good), accepted.Serialize());
    }

    /// <summary>
    ///     Proves the identity of a prior read from a file is the SHA-256 of the bytes that were loaded (the same for <c>Parse</c> and for
    ///     <c>Load</c>), of a prior saved and read back, and of the committed prior file of this repository, and that a prior that was not read
    ///     from a file is identified by its rendering.
    /// </summary>
    [Fact]
    public void ConceptPrior_Sha256_LoadedFile_IsTheHashOfTheFileBytes()
    {
        // Arrange
        var prior = Recorded(new ConceptPrior(Catalog, 64, 19.6f, [new PriorWeight("noun", Shared[0], 12)]));
        var path = Path.Combine(Path.GetTempPath(), "prior-hash-" + Guid.NewGuid().ToString("N") + ".tsv");
        try
        {
            // Act
            prior.Save(path);
            var bytes = File.ReadAllBytes(path);
            var loaded = ConceptPrior.Load(path, Catalog);
            var parsed = ConceptPrior.Parse(bytes, Catalog);

            // Assert
            var expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
            Assert.Equal(expected, loaded.Sha256);
            Assert.Equal(expected, parsed.Sha256);
            Assert.Equal(prior.Sha256, loaded.Sha256);
        }
        finally
        {
            File.Delete(path);
        }

        // The committed prior of the repository, when the sources are beside the test binaries
        var committed = FindCommittedPrior();
        Assert.SkipWhen(committed is null, "The committed prior file is not beside the test binaries.");
        var committedBytes = File.ReadAllBytes(committed);
        var committedPrior = ConceptPrior.Load(committed, Catalog);
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(committedBytes)).ToLowerInvariant(), committedPrior.Sha256);
        Assert.Equal(committedBytes, committedPrior.Serialize());
    }

    /// <summary>Finds the committed <c>concept-prior.tsv</c> by walking up from the test binaries to the folder that holds <c>Speech.slnx</c>.</summary>
    /// <returns>The file path, or null when it is not found.</returns>
    private static string? FindCommittedPrior()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Speech.slnx")))
            {
                var file = Path.Combine(directory.FullName, "tools", "DemaConsulting.Speech.Text.En.Trainer", "concept-prior.tsv");
                return File.Exists(file) ? file : null;
            }
        }

        return null;
    }

    /// <summary>Proves the reader rejects null arguments.</summary>
    [Fact]
    public void ConceptPrior_Parse_NullArguments_Throws()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => ConceptPrior.Parse(null!, Catalog));
        Assert.Throws<ArgumentNullException>(() => ConceptPrior.Parse([], null!));
        Assert.Throws<ArgumentNullException>(() => ConceptPrior.Load(null!, Catalog));
        Assert.Throws<ArgumentNullException>(() => Recorded(new ConceptPrior(Catalog, 1, 1f, [])).Save(null!));
    }
}
