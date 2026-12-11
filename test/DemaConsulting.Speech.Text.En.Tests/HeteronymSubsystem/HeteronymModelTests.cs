using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.HeteronymSubsystem;

/// <summary>
///     Unit tests for <see cref="HeteronymModel"/>, <see cref="HeteronymModelWriter"/> and the
///     <c>HETW</c> file rules they share through <see cref="ModelBinaryFormat"/>: round trips of the exact per-headword
///     weights and the shared prior, canonical output, strict validation of every header field and every payload
///     structure, strict Deflate handling, bounded allocation and a seeded fuzz of the loader.
/// </summary>
public sealed class HeteronymModelTests
{
    /// <summary>The header offsets of the fields the tests patch.</summary>
    private const int FormatVersionOffset = 4, FlagsOffset = 6, FeatureSetOffset = 8, InventoryOffset = 10, ConceptsVersionOffset = 12,
        ReservedLowOffset = 14, TemperatureOffset = 16, ScaleOffset = 20, TrainerOffset = 24, ReadingCountOffset = 28, GroupCountOffset = 32,
        PriorCountOffset = 36, KeyCountOffset = 40, WeightCountOffset = 44, PayloadLengthOffset = 48, StoredLengthOffset = 52,
        ChecksumOffset = 56, ReservedHighOffset = 60, ManifestOffset = 64, ConceptsHashOffset = 96;

    /// <summary>The shared prior of the standard test model: two roles, one weight at the extremes of the key range.</summary>
    private static readonly ModelPriorInput[] StandardPrior =
    [
        new("noun", 0u, 12), new("noun", uint.MaxValue, -34), new("verb", 77u, 5),
    ];

    /// <summary>Proves a compressed model round-trips with every header field, every weight and the prior preserved exactly.</summary>
    [Fact]
    public void HeteronymModel_Load_RoundTrip_PreservesHeaderWeightsAndPrior()
    {
        // Arrange
        var manifest = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var concepts = Enumerable.Range(100, 32).Select(i => (byte)i).ToArray();
        var image = HeteronymModelWriter.Compile(2, 1.5f, 64f, StandardGroups(), StandardPrior, compress: true, trainerVersion: 77, dataManifestSha256: manifest, conceptsVersion: 9, conceptsSha256: concepts);

        // Act
        var model = HeteronymModel.Load(image);

        // Assert: the header
        Assert.Equal(1.5f, model.Temperature);
        Assert.Equal(64f, model.Scale);
        Assert.Equal(2, model.InventoryVersion);
        Assert.Equal(HeteronymFeatureExtractor.FeatureSetVersion, model.FeatureSetVersion);
        Assert.Equal(2, model.FeatureSetVersion);
        Assert.Equal(9, model.ConceptsVersion);
        Assert.Equal(77u, model.TrainerVersion);
        Assert.Equal(manifest, model.DataManifestSha256.ToArray());
        Assert.Equal(concepts, model.ConceptsSha256.ToArray());
        Assert.Equal(2, BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(FormatVersionOffset)));
        Assert.Equal(77u, BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(TrainerOffset)));
        Assert.Equal(manifest, image.AsSpan(ManifestOffset, 32).ToArray());
        Assert.Equal(concepts, image.AsSpan(ConceptsHashOffset, 32).ToArray());
        Assert.True((image[FlagsOffset] & 1) == 1);

        // Assert: the counts
        Assert.Equal(8, model.ReadingCount);
        Assert.Equal(4, model.GroupCount);
        Assert.Equal(8, model.KeyCount);
        Assert.Equal(10, model.WeightCount);
        Assert.Equal(3, model.PriorCount);
        Assert.Equal(2, model.RoleCount);

        // Assert: every weight
        Assert.Equal(5, Weight(model, "record.verb", 0u));
        Assert.Equal(-7, Weight(model, "record.noun", 0u));
        Assert.Equal(64, Weight(model, "record.noun", 1u));
        Assert.Equal(100, Weight(model, "record.verb", 0x80000000u));
        Assert.Equal(32_767, Weight(model, "record.noun", uint.MaxValue));
        Assert.Equal(-32_767, Weight(model, "record.verb", 1_000u));
        Assert.Equal(3, Weight(model, "wound.injury", 1u));
        Assert.Equal(9, Weight(model, "wind.coil", 1u));
        Assert.Equal(-1, Weight(model, "wind.coil", 4_000_000_000u));
        Assert.Equal(1, Weight(model, "lead.guide", 7u));

        // Assert: the prior
        var noun = model.FindRole("noun");
        var verb = model.FindRole("verb");
        Assert.Equal(12, model.GetPriorWeight(noun, 0u));
        Assert.Equal(-34, model.GetPriorWeight(noun, uint.MaxValue));
        Assert.Equal(5, model.GetPriorWeight(verb, 77u));
        Assert.Equal(0, model.GetPriorWeight(verb, 78u));
        Assert.Equal(-1, model.FindRole("adj"));
    }

    /// <summary>Proves the readings of a model are found by id, in canonical order: ids ascending, groups ordered by their first reading, readings of a group ascending.</summary>
    [Fact]
    public void HeteronymModel_TryFindReading_ReadingsAndGroups_AreInCanonicalOrder()
    {
        // Act
        var model = HeteronymModel.Load(Standard(compress: true));

        // Assert
        Assert.Equal(["bass.fish", "bass.music", "lead.guide", "record.noun", "record.verb", "wind.air", "wind.coil", "wound.injury"], Enumerable.Range(0, model.ReadingCount).Select(model.ReadingIdAt));
        Assert.True(model.TryFindReading("record.verb", out var group, out var ordinal));
        Assert.Equal((2, 1), (group, ordinal));
        Assert.Equal(2, model.GroupReadingCount(2));
        Assert.Equal("record.noun", model.GroupReadingId(2, 0));
        Assert.True(model.TryFindReading("wound.injury", out group, out ordinal));
        Assert.Equal((3, 2), (group, ordinal));
        Assert.Equal(3, model.GroupReadingCount(3));
        Assert.True(model.TryFindReading("bass.fish", out group, out _));
        Assert.Equal(0, group);
        Assert.False(model.TryFindReading("record.adj", out group, out ordinal));
        Assert.Equal((-1, -1), (group, ordinal));
        Assert.Equal([0u, 1u, 1_000u, 0x80000000u, uint.MaxValue], model.GroupKeys(2).ToArray());
        Assert.Equal(0, model.GroupKeys(0).Length);
    }

    /// <summary>Proves a key with no stored weight, a key another reading of the group has, a key of another group and a role without a prior all read as zero or absent.</summary>
    [Fact]
    public void HeteronymModel_GetWeight_AbsentKeyOrReading_IsZero()
    {
        // Arrange
        var model = HeteronymModel.Load(Standard(compress: false));
        Assert.True(model.TryFindReading("record.noun", out var recordGroup, out _));

        // Act / Assert: a key nobody has, a key of another group, and a key only the other reading of the group has
        Assert.Equal(-1, model.FindKey(recordGroup, 2u));
        Assert.Equal(0, Weight(model, "record.noun", 2u));
        Assert.Equal(0, Weight(model, "record.noun", 4_000_000_000u));
        Assert.Equal(0, Weight(model, "record.noun", 1_000u));
        Assert.Equal(0, Weight(model, "wind.air", 1u));
        Assert.Equal(0, Weight(model, "wind.air", 4_000_000_000u));

        // Assert: a present key lists only the readings that have a weight, in ascending order
        var row = model.FindKey(recordGroup, 0u);
        Assert.True(row >= 0);
        Assert.Equal(new[] { 0, 1 }, model.RowOrdinals(row).ToArray().Select(i => (int)i));
        Assert.Equal(new[] { -7, 5 }, model.RowWeights(row).ToArray().Select(w => (int)w));
        Assert.Equal(1, model.RowOrdinals(model.FindKey(recordGroup, 1u)).Length);
    }

    /// <summary>
    ///     Proves the hash index of the lookups returns exactly what a binary search over the sorted keys does: for every key of
    ///     every group and every role, for neighbors of the keys, for keys that share their low bits (the colliding slots of the
    ///     index) and for seeded pseudo-random keys, including the ends of the key range, empty groups and a group of one key.
    /// </summary>
    [Fact]
    public void HeteronymModel_FindKeyAndGetPriorWeight_EqualBinarySearchOverTheSortedKeys()
    {
        // Arrange: a group whose keys all collide in their low 12 bits, a dense group, a one-key group, an empty group and the extremes
        var collide = Enumerable.Range(0, 300).Select(i => (uint)((i << 12) | 0x2A5)).Append(0u).Append(uint.MaxValue).Distinct().ToArray();
        var groups = new List<ModelGroupInput>
        {
            new(["a.x", "a.y"], collide.Select((key, i) => new ModelWeightInput(key, i % 2, (short)(1 + (i % 50)))).ToList()),
            new(["b.x"], Enumerable.Range(0, 2_000).Select(i => new ModelWeightInput((uint)i, 0, (short)(1 + (i % 9)))).ToList()),
            new(["c.x", "c.y"], [new ModelWeightInput(5u, 1, 3)]),
            new(["d.x"], []),
        };
        var prior = new List<ModelPriorInput> { new("noun", 0u, 1), new("noun", uint.MaxValue, -2), new("verb", 1u, 3) };
        prior.AddRange(collide.Select((key, i) => new ModelPriorInput("noun", key, (short)(1 + (i % 20)))).Where(p => p.Key is not (0u or uint.MaxValue)));
        var model = HeteronymModel.Load(HeteronymModelWriter.Compile(1, 1f, 64f, groups, prior, compress: false));
        var state = 12345u;
        var random = Enumerable.Range(0, 3_000).Select(_ => state = unchecked((state * 1664525u) + 1013904223u)).ToArray();

        // Act / Assert: the group lookup against the binary search
        var mismatches = 0;
        var probes = 0;
        var start = 0;
        for (var group = 0; group < model.GroupCount; group++)
        {
            var keys = model.GroupKeys(group).ToArray();
            foreach (var key in keys.SelectMany(k => new[] { k, k - 1, k + 1, k ^ 1u, k ^ 0x1000u, k ^ 0x80000000u }).Concat(random).Append(0u).Append(uint.MaxValue))
            {
                var index = Array.BinarySearch(keys, key);
                var expected = index >= 0 ? start + index : -1;
                mismatches += model.FindKey(group, key) == expected ? 0 : 1;
                probes++;
            }

            start += keys.Length;
        }

        // Assert: the prior lookup against the binary search
        for (var role = 0; role < model.RoleCount; role++)
        {
            var keys = model.PriorKeys(role).ToArray();
            var weights = model.PriorWeights(role).ToArray();
            foreach (var key in keys.SelectMany(k => new[] { k, k - 1, k + 1, k ^ 0x1000u }).Concat(random).Append(0u).Append(uint.MaxValue))
            {
                var index = Array.BinarySearch(keys, key);
                var expected = index >= 0 ? weights[index] : 0;
                mismatches += model.GetPriorWeight(role, key) == expected ? 0 : 1;
                probes++;
            }
        }

        Assert.Equal(0, mismatches);
        Assert.True(probes > 20_000);
        Assert.Equal(4, model.GroupCount);
        Assert.Equal(0, model.GroupKeys(3).Length);
        Assert.Equal(-1, model.FindKey(3, 0u));
        Assert.Equal(-1, model.FindKey(2, 4u));
        Assert.True(model.FindKey(2, 5u) >= 0);
    }

    /// <summary>Proves the writer is canonical: the order of the groups, readings, weights and prior entries given never changes the bytes, and a weight of zero is the same as no weight.</summary>
    [Fact]
    public void HeteronymModelWriter_Compile_InputOrderAndZeroWeights_DoNotChangeBytes()
    {
        // Arrange: the same model with everything reversed, the readings of each group reordered with the weights renumbered, and zeros added
        var reversed = Enumerable.Reverse(StandardGroups()).Select(group =>
        {
            var ids = group.ReadingIds.Reverse().ToArray();
            var map = group.ReadingIds.Select((id, index) => (id, index)).ToDictionary(pair => pair.id, pair => Array.IndexOf(ids, pair.id));
            var weights = group.Weights
                .Select(weight => new ModelWeightInput(weight.Key, map[group.ReadingIds[weight.Reading]], weight.Weight))
                .Reverse()
                .Append(new ModelWeightInput(123_456u, 0, 0))
                .ToList();
            return new ModelGroupInput(ids, weights);
        });

        // Act
        var first = HeteronymModelWriter.Compile(2, 1f, 64f, StandardGroups(), StandardPrior, compress: false);
        var second = HeteronymModelWriter.Compile(2, 1f, 64f, reversed, Enumerable.Reverse(StandardPrior).Append(new ModelPriorInput("adj", 5, 0)), compress: false);

        // Assert
        Assert.Equal(first, second);
    }

    /// <summary>Proves the compressed and the raw form of one model rewrite to byte-identical uncompressed images.</summary>
    [Fact]
    public void HeteronymModelWriter_ToUncompressedImage_CompressedAndRaw_AreIdentical()
    {
        // Arrange
        var compressed = Standard(compress: true);
        var raw = Standard(compress: false);

        // Act
        var fromCompressed = HeteronymModelWriter.ToUncompressedImage(compressed);
        var fromRaw = HeteronymModelWriter.ToUncompressedImage(raw);

        // Assert
        Assert.Equal(raw, fromRaw);
        Assert.Equal(raw, fromCompressed);
        Assert.NotEqual(compressed.Length, raw.Length);
    }

    /// <summary>Proves loading from a stream gives the same model as loading from bytes, and does not dispose the stream.</summary>
    [Fact]
    public void HeteronymModel_Load_Stream_EqualsLoadBytes()
    {
        // Arrange
        using var stream = new MemoryStream(Standard(compress: true));

        // Act
        var model = HeteronymModel.Load(stream);

        // Assert
        Assert.True(stream.CanRead);
        Assert.Equal(5, Weight(model, "record.verb", 0u));
    }

    /// <summary>Proves a model with no groups, and a model whose groups have no weights, are valid and score nothing.</summary>
    [Fact]
    public void HeteronymModel_Load_NoGroupsOrNoWeights_IsValid()
    {
        // Act
        var empty = HeteronymModel.Load(HeteronymModelWriter.Compile(1, 1f, 64f, [], [], compress: true));
        var hollow = HeteronymModel.Load(HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput(["a.b", "a.c"], [new ModelWeightInput(1u, 0, 0)])], []));

        // Assert
        Assert.Equal((0, 0, 0, 0), (empty.GroupCount, empty.ReadingCount, empty.KeyCount, empty.WeightCount));
        Assert.False(empty.TryFindReading("a.b", out _, out _));
        Assert.Equal((1, 2, 0, 0), (hollow.GroupCount, hollow.ReadingCount, hollow.KeyCount, hollow.WeightCount));
        Assert.Equal(0, Weight(hollow, "a.b", 1u));
        Assert.Equal(0, hollow.PriorCount);
    }

    /// <summary>Proves null arguments are rejected.</summary>
    [Fact]
    public void HeteronymModel_Load_NullArgument_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => HeteronymModel.Load((byte[])null!));
        Assert.Throws<ArgumentNullException>(() => HeteronymModel.Load((Stream)null!));
        Assert.Throws<ArgumentNullException>(() => HeteronymModelWriter.ToUncompressedImage(null!));
    }

    /// <summary>Proves a stream larger than the largest accepted file is rejected without being read to its end.</summary>
    [Fact]
    public void HeteronymModel_Load_EndlessStream_IsRejected()
    {
        // Arrange
        using var endless = new EndlessStream();

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => HeteronymModel.Load(endless));

        // Assert
        Assert.Contains("larger than the maximum", exception.Message, StringComparison.Ordinal);
        Assert.InRange(endless.BytesServed, 1, ModelBinaryFormat.MaxFileLength + 100_000);
    }

    /// <summary>Proves the magic is checked first, so a foreign or tiny file is reported as not a model.</summary>
    /// <param name="length">The length of the file.</param>
    [Theory]
    [InlineData(2)]
    [InlineData(200)]
    public void HeteronymModel_Load_WrongMagic_IsRejectedAsForeignFile(int length)
    {
        // Arrange
        var foreign = Enumerable.Repeat((byte)'X', length).ToArray();

        // Act / Assert
        AssertInvalid(foreign, "the magic 'HETW' is missing");
    }

    /// <summary>Proves a file with the right magic but fewer bytes than the header is reported as truncated.</summary>
    [Fact]
    public void HeteronymModel_Load_ShortHeader_IsRejectedAsTruncated()
    {
        // Arrange
        var image = Standard(compress: false)[..(ModelBinaryFormat.HeaderLength - 1)];

        // Act / Assert
        AssertInvalid(image, "truncated: the header needs 128 bytes");
    }

    /// <summary>Proves the format version of the previous generation (1) and any other is rejected with a message that names it.</summary>
    /// <param name="version">The version to patch in.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void HeteronymModel_Load_OtherFormatVersion_IsRejected(int version)
    {
        // Arrange
        var image = Standard(compress: false);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(FormatVersionOffset), (ushort)version);

        // Act / Assert
        AssertInvalid(image, $"Unsupported heteronym model format version {version}; this build reads version 2");
    }

    /// <summary>Proves each invalid header field is rejected with a message that names it.</summary>
    /// <param name="offset">The byte offset of the field.</param>
    /// <param name="bytes">The little-endian bytes to write there.</param>
    /// <param name="expected">The text the message must contain.</param>
    [Theory]
    [InlineData(FlagsOffset, new byte[] { 2, 0 }, "unknown flag bits 0x0002")]
    [InlineData(FeatureSetOffset, new byte[] { 0, 0 }, "the feature-set version must be at least 1")]
    [InlineData(InventoryOffset, new byte[] { 0, 0 }, "the inventory version must be at least 1")]
    [InlineData(ConceptsVersionOffset, new byte[] { 0, 0 }, "the concepts version must be at least 1")]
    [InlineData(ReservedLowOffset, new byte[] { 1, 0 }, "a reserved field is not zero")]
    [InlineData(ReservedHighOffset, new byte[] { 0, 0, 0, 1 }, "a reserved field is not zero")]
    public void HeteronymModel_Load_InvalidHeaderField_IsRejected(int offset, byte[] bytes, string expected)
    {
        // Arrange
        var image = Standard(compress: false);
        bytes.CopyTo(image, offset);

        // Act / Assert
        AssertInvalid(image, expected);
    }

    /// <summary>Proves a well-formed file that records another feature-set version, inventory version, concepts version or concepts hash still loads, with the values preserved, so the caller can report it as incompatible rather than invalid.</summary>
    [Fact]
    public void HeteronymModel_Load_OtherVersionsOrConceptsHash_LoadAndArePreserved()
    {
        // Arrange: the header is not covered by the checksum, so patching the fields keeps the file well-formed
        var image = Standard(compress: true);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(FeatureSetOffset), 7);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(InventoryOffset), 40_000);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(ConceptsVersionOffset), 5);
        image[ConceptsHashOffset] ^= 0xFF;

        // Act
        var model = HeteronymModel.Load(image);

        // Assert
        Assert.Equal(7, model.FeatureSetVersion);
        Assert.Equal(40_000, model.InventoryVersion);
        Assert.Equal(5, model.ConceptsVersion);
        Assert.Equal(image[ConceptsHashOffset], model.ConceptsSha256[0]);
        Assert.Equal(5, Weight(model, "record.verb", 0u));
    }

    /// <summary>Proves a temperature or scale that is NaN, infinite, zero, negative or above the maximum is rejected.</summary>
    /// <param name="offset">16 for the temperature, 20 for the scale.</param>
    /// <param name="value">The invalid value.</param>
    [Theory]
    [InlineData(TemperatureOffset, float.NaN)]
    [InlineData(TemperatureOffset, 0f)]
    [InlineData(TemperatureOffset, 1.0000001e6f)]
    [InlineData(ScaleOffset, -64f)]
    [InlineData(ScaleOffset, 2e6f)]
    public void HeteronymModel_Load_InvalidTemperatureOrScale_IsRejected(int offset, float value)
    {
        // Arrange
        var image = Standard(compress: false);
        BinaryPrimitives.WriteSingleLittleEndian(image.AsSpan(offset), value);

        // Act / Assert
        AssertInvalid(image, offset == TemperatureOffset ? "the temperature must be finite and greater than zero" : "the scale must be finite and greater than zero");
    }

    /// <summary>Proves the boundary values of temperature and scale (1e6, tiny positive) are accepted.</summary>
    [Fact]
    public void HeteronymModel_Load_BoundaryTemperatureAndScale_AreAccepted()
    {
        // Act
        var model = HeteronymModel.Load(HeteronymModelWriter.Compile(1, 1e6f, float.Epsilon, StandardGroups(), []));

        // Assert
        Assert.Equal(1e6f, model.Temperature);
        Assert.Equal(float.Epsilon, model.Scale);
    }

    /// <summary>Proves counts that cannot be true (too many readings, more groups than readings, groups without readings, weights without keys or more weights per key than a group can have) are rejected.</summary>
    /// <param name="offset">The offset of the count.</param>
    /// <param name="value">The count to patch in.</param>
    /// <param name="expected">The text the message must contain.</param>
    [Theory]
    [InlineData(ReadingCountOffset, 65_536u, "the reading count or the group count is out of range")]
    [InlineData(GroupCountOffset, 9u, "the reading count or the group count is out of range")]
    [InlineData(GroupCountOffset, 0u, "the reading count or the group count is out of range")]
    [InlineData(WeightCountOffset, 7u, "the key count or the weight count is out of range")]
    [InlineData(WeightCountOffset, 129u, "the key count or the weight count is out of range")]
    [InlineData(KeyCountOffset, 11u, "the key count or the weight count is out of range")]
    public void HeteronymModel_Load_ImpossibleCounts_AreRejected(int offset, uint value, string expected)
    {
        // Arrange
        var image = Standard(compress: false);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(offset), value);

        // Act / Assert
        AssertInvalid(image, expected);
    }

    /// <summary>Proves counts that the payload is too short to hold are rejected before anything is allocated for them.</summary>
    [Fact]
    public void HeteronymModel_Load_CountsLargerThanThePayload_AreRejectedWithoutAllocatingForThem()
    {
        // Arrange: claim the most readings, a million keys and half a million prior weights from a payload of a few hundred bytes
        var image = Standard(compress: false);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(ReadingCountOffset), ModelBinaryFormat.MaxReadings);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(GroupCountOffset), ModelBinaryFormat.MaxReadings);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(KeyCountOffset), 1_000_000);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(WeightCountOffset), 2_000_000);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(PriorCountOffset), 500_000);

        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();
        var exception = Assert.Throws<InvalidDataException>(() => HeteronymModel.Load(image));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert: nothing close to the 20 MiB the claimed counts would need was allocated
        Assert.Contains("the payload length does not fit the counts", exception.Message, StringComparison.Ordinal);
        Assert.True(allocated < 256 * 1024, $"{allocated} bytes were allocated before the counts were rejected");
    }

    /// <summary>Proves a payload length above the cap is rejected before any inflation is attempted.</summary>
    [Fact]
    public void HeteronymModel_Load_PayloadLengthAboveCap_IsRejected()
    {
        // Arrange
        var image = Standard(compress: true);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(PayloadLengthOffset), (uint)ModelBinaryFormat.MaxPayloadLength + 1);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => HeteronymModel.Load(image));

        // Assert
        Assert.Contains("is larger than the maximum", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a payload length that is too small for the declared counts is rejected.</summary>
    [Fact]
    public void HeteronymModel_Load_PayloadLengthNotFittingCounts_IsRejected()
    {
        // Arrange
        var image = Standard(compress: false);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(PayloadLengthOffset), 20);

        // Act / Assert
        AssertInvalid(image, "the payload length does not fit the counts");
    }

    /// <summary>Proves a stored length shorter than the bytes after the header reports trailing bytes, a longer one reports truncation, and an uncompressed payload must have equal stored and payload lengths.</summary>
    [Fact]
    public void HeteronymModel_Load_StoredLengthMismatch_IsRejected()
    {
        // Arrange
        var shorter = Standard(compress: false);
        var longer = Standard(compress: false);
        var unequal = Standard(compress: false);
        var stored = BinaryPrimitives.ReadUInt32LittleEndian(shorter.AsSpan(StoredLengthOffset));
        BinaryPrimitives.WriteUInt32LittleEndian(shorter.AsSpan(StoredLengthOffset), stored - 1);
        BinaryPrimitives.WriteUInt32LittleEndian(longer.AsSpan(StoredLengthOffset), stored + 1);
        var payload = BinaryPrimitives.ReadUInt32LittleEndian(unequal.AsSpan(PayloadLengthOffset));
        BinaryPrimitives.WriteUInt32LittleEndian(unequal.AsSpan(PayloadLengthOffset), payload + 1);

        // Act / Assert
        AssertInvalid(shorter, "1 unexpected trailing bytes");
        AssertInvalid(longer, "truncated");
        AssertInvalid(unequal, "an uncompressed payload must have equal stored and payload lengths");
    }

    /// <summary>Proves a changed stored byte or a changed checksum field fails the checksum, which is verified before inflation, in both representations.</summary>
    [Fact]
    public void HeteronymModel_Load_ChangedStoredByte_FailsChecksum()
    {
        foreach (var compress in new[] { true, false })
        {
            // Arrange
            var changedByte = Standard(compress);
            changedByte[^1] ^= 0x01;
            var changedField = Standard(compress);
            changedField[ChecksumOffset] ^= 0xFF;

            // Act / Assert
            AssertInvalid(changedByte, "the checksum does not match");
            AssertInvalid(changedField, "the checksum does not match");
        }
    }

    /// <summary>Proves every defect of the payload structure is rejected with a message that names it, even when the header and the checksum are consistent.</summary>
    /// <param name="name">The name of the case in <see cref="MalformedPayloads"/>.</param>
    [Theory]
    [MemberData(nameof(MalformedPayloadNames))]
    public void HeteronymModel_Load_MalformedPayload_IsRejected(string name)
    {
        // Arrange
        var malformed = MalformedPayloads[name];
        var image = Craft(malformed.Payload, malformed.Readings, malformed.Groups, malformed.Priors, malformed.Keys, malformed.Weights);

        // Act / Assert
        AssertInvalid(image, malformed.Expected);
    }

    /// <summary>Proves the reference payload the malformed cases are derived from loads, so a case fails for its defect and nothing else.</summary>
    [Fact]
    public void HeteronymModel_Load_ReferencePayload_Loads()
    {
        // Act
        var model = HeteronymModel.Load(Craft(ValidPayload().ToArray(), 2, 1, 0, 1, 1));

        // Assert
        Assert.Equal(7, Weight(model, "a.b", 5u));
        Assert.Equal(0, Weight(model, "a.c", 5u));
    }

    /// <summary>Proves a varint longer than five bytes or with bits above 32 is rejected, and so is one that is cut off.</summary>
    [Fact]
    public void HeteronymModel_Load_BadVarints_AreRejected()
    {
        // Arrange: the first value of the string table is a reading id length
        var padding = Enumerable.Repeat((byte)0, 24);

        // Act / Assert
        AssertInvalid(Craft([0xFF, 0xFF, 0xFF, 0xFF, 0x1F, .. padding], 1, 1, 0, 0, 0), "an overlong varint");
        AssertInvalid(Craft([0x80, 0x80, 0x80, 0x80, 0x80, .. padding], 1, 1, 0, 0, 0), "an overlong varint");
        AssertInvalid(Craft([0xFF, 0xFF, 0xFF, 0xFF, 0x0F, .. padding], 1, 1, 0, 0, 0), "a varint larger than 2147483647");
        AssertInvalid(Craft([3, 97, 46, 98, 0, 1, 0, 0x81], 1, 1, 0, 0, 0), "truncated inside a varint");
    }

    /// <summary>Proves a Deflate stream that is cut off is rejected even when the stored length and checksum are forged to match.</summary>
    /// <param name="removed">How many trailing bytes of the Deflate stream are removed.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void HeteronymModel_Load_CutOffDeflateWithForgedLengthAndChecksum_IsRejected(int removed)
    {
        // Arrange
        var image = Standard(compress: true);
        var stored = image.AsSpan(ModelBinaryFormat.HeaderLength)[..^removed].ToArray();

        // Act / Assert
        AssertInvalid(Forge(image, stored));
    }

    /// <summary>Proves bytes after the end of the Deflate stream, inside the stored region, are rejected even when the lengths and checksum are forged to match, and so is a Deflate payload that inflates to fewer bytes than declared, or more.</summary>
    [Fact]
    public void HeteronymModel_Load_TrailingBytesInsideDeflateRegion_IsRejected()
    {
        // Arrange: the declared payload length is also one more, then one less, than the stream really holds
        var image = Standard(compress: true);
        var stored = image.AsSpan(ModelBinaryFormat.HeaderLength).ToArray().Concat(new byte[] { 0, 0, 0, 0 }).ToArray();
        var longer = Standard(compress: true);
        var shorter = Standard(compress: true);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(longer.AsSpan(PayloadLengthOffset));
        BinaryPrimitives.WriteUInt32LittleEndian(longer.AsSpan(PayloadLengthOffset), length + 1);
        BinaryPrimitives.WriteUInt32LittleEndian(shorter.AsSpan(PayloadLengthOffset), length - 1);

        // Act / Assert: fewer bytes than declared is reported either as a short stream or a stream without its end
        AssertInvalid(Forge(image, stored));
        AssertInvalid(longer);
        AssertInvalid(shorter, "longer than declared");
    }

    /// <summary>Proves a declared payload length that the stored bytes cannot inflate to (a hostile length) is rejected without inflating, and an inflation bomb (a stream that inflates to far more than declared) is rejected.</summary>
    [Fact]
    public void HeteronymModel_Load_InflationBomb_IsRejected()
    {
        // Arrange: claim 600,000 payload bytes from a tiny stored region
        var hostile = Standard(compress: true);
        BinaryPrimitives.WriteUInt32LittleEndian(hostile.AsSpan(PayloadLengthOffset), 600_000);

        // Arrange: 64 MiB of zeros compress to a small stream; the header declares only 300,000 payload bytes
        var bomb = DeflateZeros(64 * 1024 * 1024);
        var image = Standard(compress: true);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(PayloadLengthOffset), 300_000);
        var forged = Forge(image, bomb);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => HeteronymModel.Load(forged));

        // Assert
        AssertInvalid(hostile, "larger than the stored bytes can inflate to");
        Assert.Contains("longer than declared", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a stream that is valid Deflate but not a valid payload (all zero bytes at the largest allowed size) is rejected as bad data after a bounded inflation.</summary>
    [Fact]
    public void HeteronymModel_Load_LargestAllowedPayloadOfZeros_IsRejectedAsBadData()
    {
        // Arrange: 32 MiB of zeros and counts the payload could hold
        var stored = DeflateZeros(ModelBinaryFormat.MaxPayloadLength);
        var header = Standard(compress: true).AsSpan(0, ModelBinaryFormat.HeaderLength).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(PayloadLengthOffset), (uint)ModelBinaryFormat.MaxPayloadLength);
        var image = Forge([.. header, .. stored], stored);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => HeteronymModel.Load(image));

        // Assert: the payload is inflated and then rejected for its first reading id of length zero
        Assert.Contains("invalid length", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves arbitrary, seeded mutations of valid files (byte flips, truncation, extension, header-field changes with and without a repaired checksum, in both representations) only ever load or throw <see cref="InvalidDataException"/>.</summary>
    [Fact]
    public void HeteronymModel_Load_SeededFuzz_OnlyLoadsOrThrowsInvalidDataException()
    {
        // Arrange: valid images of both representations and a deterministic generator
        var images = new[] { Standard(compress: true), Standard(compress: false), LargerModel(compress: true), LargerModel(compress: false) };
        var random = new XorShift(0x5EED_CAFE_1234_5678UL);
        var loaded = 0;
        var rejected = 0;

        // Act
        for (var attempt = 0; attempt < 6_000; attempt++)
        {
            var source = images[attempt % images.Length];
            var mutated = Mutate(source, random, attempt);
            try
            {
                HeteronymModel.Load(mutated);
                loaded++;
            }
            catch (InvalidDataException)
            {
                rejected++;
            }
        }

        // Assert: any other exception type would have failed the test; most mutations are caught, some are harmless
        Assert.Equal(6_000, loaded + rejected);
        Assert.True(rejected > 3_000, $"only {rejected} of 6000 mutations were rejected");
    }

    /// <summary>Proves a lookup allocates nothing and the model reports its size: the number of weights and the stored size of a larger model are within the budget the format promises (about four bytes per weight before compression).</summary>
    [Fact]
    public void HeteronymModel_FindKeyAndGetWeight_AreAllocationFreeAndCompact()
    {
        // Arrange: 20 groups of 3,000 keys, each key with weights for two of three readings
        var groups = Enumerable.Range(0, 20).Select(g => new ModelGroupInput(
            [$"w{g:D2}.a", $"w{g:D2}.b", $"w{g:D2}.c"],
            Enumerable.Range(0, 3_000).SelectMany(i => new[]
            {
                new ModelWeightInput((uint)((i * 1_000_003) + g), i % 3, (short)(1 + (i % 100))),
                new ModelWeightInput((uint)((i * 1_000_003) + g), (i + 1) % 3, (short)(1 + ((i + 7) % 100))),
            }).ToList())).ToList();
        var image = HeteronymModelWriter.Compile(1, 1f, 64f, groups, [], compress: false);
        var model = HeteronymModel.Load(image);
        Assert.True(model.TryFindReading("w07.b", out var group, out var ordinal));
        _ = model.GetWeight(group, ordinal, 1u);

        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();
        long sum = 0;
        for (var i = 0; i < 3_000; i++)
        {
            sum += model.GetWeight(group, ordinal, (uint)((i * 1_000_003) + 7));
            sum += model.GetWeight(group, ordinal, (uint)i);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert
        Assert.Equal(0, allocated);
        Assert.NotEqual(0, sum);
        Assert.Equal(120_000, model.WeightCount);
        Assert.InRange(image.Length, 1, 6 * model.WeightCount);
    }

    /// <summary>Proves the writer refuses input the loader would refuse.</summary>
    [Fact]
    public void HeteronymModelWriter_Compile_InvalidInput_Throws()
    {
        // Arrange
        var one = new[] { new ModelGroupInput(["a.b"], [new ModelWeightInput(1u, 0, 1)]) };

        // Act / Assert: arguments
        Assert.Throws<ArgumentNullException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, null!, []));
        Assert.Throws<ArgumentNullException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, one, null!));
        Assert.Throws<ArgumentNullException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [null!], []));

        // Act / Assert: header fields
        Assert.Throws<ArgumentOutOfRangeException>(() => HeteronymModelWriter.Compile(0, 1f, 64f, one, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeteronymModelWriter.Compile(65_536, 1f, 64f, one, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeteronymModelWriter.Compile(1, float.NaN, 64f, one, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeteronymModelWriter.Compile(1, 0f, 64f, one, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeteronymModelWriter.Compile(1, 1f, -1f, one, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, one, [], conceptsVersion: 0));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, one, [], dataManifestSha256: new byte[31]));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, one, [], conceptsSha256: new byte[33]));

        // Act / Assert: groups and weights
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput([], [])], []));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput([.. Enumerable.Range(0, 17).Select(i => $"a.{(char)('a' + i)}")], [])], []));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput(["A.b"], [])], []));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput(["a.b", "a.b"], [])], []));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput(["a.b"], []), new ModelGroupInput(["a.b"], [])], []));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput(["a.b"], [new ModelWeightInput(5u, 0, 1), new ModelWeightInput(5u, 0, 2)])], []));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput(["a.b"], [new ModelWeightInput(5u, 0, 1), new ModelWeightInput(5u, 0, 0)])], []));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput(["a.b"], [new ModelWeightInput(5u, 0, short.MinValue)])], []));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput(["a.b"], [new ModelWeightInput(5u, 1, 1)])], []));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, [new ModelGroupInput(["a.b"], [new ModelWeightInput(5u, -1, 1)])], []));

        // Act / Assert: the prior
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, one, [new ModelPriorInput("Noun", 1u, 1)]));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, one, [new ModelPriorInput("noun", 1u, 1), new ModelPriorInput("noun", 1u, 2)]));
        Assert.Throws<ArgumentException>(() => HeteronymModelWriter.Compile(1, 1f, 64f, one, [new ModelPriorInput("noun", 1u, short.MinValue)]));
    }

    /// <summary>Proves the model loads the same under a culture with unusual number formatting (floats are binary, never parsed from text).</summary>
    [Fact]
    public void HeteronymModel_Load_UnderArabicCulture_LoadsSameModel()
    {
        // Arrange
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");

            // Act
            var model = HeteronymModel.Load(HeteronymModelWriter.Compile(1, 1.25f, 64f, StandardGroups(), StandardPrior));

            // Assert
            Assert.Equal(1.25f, model.Temperature);
            Assert.Equal(5, Weight(model, "record.verb", 0u));
            Assert.Equal(12, model.GetPriorWeight(model.FindRole("noun"), 0u));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    ///     Gets the names of the malformed payload cases, for the theory.
    /// </summary>
    public static TheoryData<string> MalformedPayloadNames => [.. MalformedPayloads.Keys];

    /// <summary>
    ///     Gets the malformed payload cases: each is the reference payload with one defect and the counts a consistent header declares.
    /// </summary>
    private static Dictionary<string, MalformedCase> MalformedPayloads { get; } = BuildMalformedPayloads();

    /// <summary>
    ///     Gets the groups of the standard test model: four groups of three, two, one and two readings (the last without weights), keys at the extremes of the 32-bit range.
    /// </summary>
    /// <returns>The groups, in an order that is not the canonical one.</returns>
    private static List<ModelGroupInput> StandardGroups() =>
    [
        new(
            ["record.verb", "record.noun"],
            [
                new(0u, 0, 5), new(0u, 1, -7), new(1u, 1, 64), new(0x80000000u, 0, 100), new(uint.MaxValue, 1, 32_767), new(1_000u, 0, -32_767),
            ]),
        new(["wind.coil", "wind.air", "wound.injury"], [new(1u, 2, 3), new(4_000_000_000u, 0, -1), new(1u, 0, 9)]),
        new(["lead.guide"], [new(7u, 0, 1)]),
        new(["bass.fish", "bass.music"], []),
    ];

    /// <summary>
    ///     Gets the weight of a reading of a loaded model for a key.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="readingId">The reading id.</param>
    /// <param name="key">The key.</param>
    /// <returns>The weight.</returns>
    private static int Weight(HeteronymModel model, string readingId, uint key)
    {
        Assert.True(model.TryFindReading(readingId, out var group, out var ordinal));
        return model.GetWeight(group, ordinal, key);
    }

    /// <summary>
    ///     Builds the standard test model.
    /// </summary>
    /// <param name="compress">Whether to store the payload as Deflate.</param>
    /// <returns>The file bytes.</returns>
    private static byte[] Standard(bool compress) =>
        HeteronymModelWriter.Compile(2, 1f, 64f, StandardGroups(), StandardPrior, compress, trainerVersion: 3);

    /// <summary>
    ///     Builds a model with a few thousand weights, so mutations hit varied payload structure.
    /// </summary>
    /// <param name="compress">Whether to store the payload as Deflate.</param>
    /// <returns>The file bytes.</returns>
    private static byte[] LargerModel(bool compress)
    {
        var groups = Enumerable.Range(0, 5).Select(g => new ModelGroupInput(
            [$"w{g}.a", $"w{g}.b"],
            Enumerable.Range(0, 400).Select(i => new ModelWeightInput((uint)((i * 21_474_836) + g), i % 2, (short)(((i % 200) - 99) == 0 ? 1 : (i % 200) - 99))).ToList()));
        return HeteronymModelWriter.Compile(2, 2f, 64f, groups, StandardPrior, compress);
    }

    /// <summary>
    ///     Builds the reference payload: two readings, one group of both, no prior, one key (5) with one weight (7) for the first reading.
    /// </summary>
    /// <returns>The payload builder.</returns>
    private static PayloadBuilder ValidPayload() => new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(2).Varint(0).Varint(1).Varint(1).Varint(5).Varint(1).Int16(7);

    /// <summary>
    ///     Builds the malformed payload cases.
    /// </summary>
    /// <returns>The cases by name.</returns>
    private static Dictionary<string, MalformedCase> BuildMalformedPayloads()
    {
        var cases = new Dictionary<string, MalformedCase>
        {
            ["ids out of order"] = new(new PayloadBuilder().Id("a.c").Id("a.b").Varint(0).Varint(2).Varint(0).Varint(1).Varint(0).ToArray(), 2, 1, 0, 0, 0, "not strictly ascending"),
            ["duplicate ids"] = new(new PayloadBuilder().Id("a.b").Id("a.b").Varint(0).Varint(2).Varint(0).Varint(1).Varint(0).ToArray(), 2, 1, 0, 0, 0, "not strictly ascending"),
            ["uppercase id"] = new(new PayloadBuilder().Id("A.b").Id("a.c").Varint(0).Varint(2).Varint(0).Varint(1).Varint(0).ToArray(), 2, 1, 0, 0, 0, "reading id that is not well-formed"),
            ["id of two characters"] = new(new PayloadBuilder().Varint(2).Raw(97, 46).Raw(0, 0, 0, 0, 0, 0, 0, 0, 0, 0).ToArray(), 1, 1, 0, 0, 0, "invalid length"),
            ["id longer than the payload"] = new(new PayloadBuilder().Varint(60).Raw(97, 46, 98).Raw(0, 0, 0, 0, 0, 0).ToArray(), 1, 1, 0, 0, 0, "cut off"),
            ["group without readings"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(0).Varint(0).Varint(0).Raw(0, 0, 0, 0, 0, 0).ToArray(), 2, 1, 0, 0, 0, "no readings, too many readings"),
            ["group reading out of order"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(2).Varint(1).Varint(0).Varint(0).ToArray(), 2, 1, 0, 0, 0, "out of order"),
            ["group reading outside the table"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(2).Varint(0).Varint(5).Varint(0).ToArray(), 2, 1, 0, 0, 0, "outside the string table"),
            ["reading in two groups"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Id("a.d").Varint(0).Varint(2).Varint(0).Varint(1).Varint(0).Varint(1).Varint(0).Varint(0).ToArray(), 3, 2, 0, 0, 0, "more than one group"),
            ["groups out of order"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(1).Varint(1).Varint(0).Varint(1).Varint(0).Varint(0).ToArray(), 2, 2, 0, 0, 0, "not ordered by their first reading"),
            ["reading not in any group"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Id("a.d").Varint(0).Varint(2).Varint(0).Varint(1).Varint(0).Raw(0, 0, 0, 0, 0).ToArray(), 3, 1, 0, 0, 0, "does not hold the readings and keys"),
            ["more readings than the table"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(3).Varint(0).Varint(1).Varint(2).Varint(0).Varint(0).ToArray(), 2, 1, 0, 0, 0, "more readings than the string table"),
            ["seventeen readings"] = new(SeventeenReadingsPayload(), 17, 1, 0, 0, 0, "too many readings"),
            ["more keys than declared"] = new(ValidPayload().ToArray(), 2, 1, 0, 0, 0, "more keys than the header declares"),
            ["fewer keys than declared"] = new([.. ValidPayload().ToArray(), 0, 0, 0, 0], 2, 1, 0, 2, 2, "does not hold the readings and keys"),
            ["mask zero"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(2).Varint(0).Varint(1).Varint(1).Varint(5).Varint(0).Int16(7).ToArray(), 2, 1, 0, 1, 1, "mask that is zero"),
            ["mask names a missing reading"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(2).Varint(0).Varint(1).Varint(1).Varint(5).Varint(4).Int16(7).ToArray(), 2, 1, 0, 1, 1, "mask that is zero or names a reading"),
            ["more weights than declared"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(2).Varint(0).Varint(1).Varint(1).Varint(5).Varint(3).Int16(7).Int16(8).ToArray(), 2, 1, 0, 1, 1, "more weights than the header declares"),
            ["weight zero"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(2).Varint(0).Varint(1).Varint(1).Varint(5).Varint(1).Int16(0).ToArray(), 2, 1, 0, 1, 1, "a weight that is zero or -32768"),
            ["weight minimum"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(2).Varint(0).Varint(1).Varint(1).Varint(5).Varint(1).Int16(short.MinValue).ToArray(), 2, 1, 0, 1, 1, "a weight that is zero or -32768"),
            ["key above the 32-bit range"] = new(new PayloadBuilder().Id("a.b").Id("a.c").Varint(0).Varint(2).Varint(0).Varint(1).Varint(2).Varint(uint.MaxValue).Varint(0).Varint(1).Varint(1).Int16(7).Int16(8).ToArray(), 2, 1, 0, 2, 2, "a key above 4294967295"),
            ["trailing byte"] = new([.. ValidPayload().ToArray(), 0], 2, 1, 0, 1, 1, "length does not match its structure"),
            ["role not well-formed"] = new(new PayloadBuilder().Id("a.b").Varint(1).Varint(2).Raw((byte)'N', (byte)'o').Varint(1).Varint(5).Int16(3).Varint(1).Varint(0).Varint(0).ToArray(), 1, 1, 1, 0, 0, "role name that is not well-formed"),
            ["roles out of order"] = new(new PayloadBuilder().Id("a.b").Varint(2).Varint(1).Raw((byte)'b').Varint(1).Varint(5).Int16(3).Varint(1).Raw((byte)'a').Varint(1).Varint(5).Int16(3).Varint(1).Varint(0).Varint(0).ToArray(), 1, 1, 2, 0, 0, "not strictly ascending"),
            ["role without entries"] = new(new PayloadBuilder().Id("a.b").Varint(1).Varint(1).Raw((byte)'n').Varint(0).Varint(1).Varint(0).Varint(0).ToArray(), 1, 1, 1, 0, 0, "role without prior weights"),
            ["more roles than prior weights"] = new(new PayloadBuilder().Id("a.b").Varint(2).Raw(0, 0, 0, 0, 0, 0, 0).ToArray(), 1, 1, 1, 0, 0, "more prior roles than prior weights"),
            ["prior weight zero"] = new(new PayloadBuilder().Id("a.b").Varint(1).Varint(1).Raw((byte)'n').Varint(1).Varint(5).Int16(0).Varint(1).Varint(0).Varint(0).ToArray(), 1, 1, 1, 0, 0, "prior weight that is zero or -32768"),
            ["prior weight minimum"] = new(new PayloadBuilder().Id("a.b").Varint(1).Varint(1).Raw((byte)'n').Varint(1).Varint(5).Int16(short.MinValue).Varint(1).Varint(0).Varint(0).ToArray(), 1, 1, 1, 0, 0, "prior weight that is zero or -32768"),
            ["prior key above the 32-bit range"] = new(new PayloadBuilder().Id("a.b").Varint(1).Varint(1).Raw((byte)'n').Varint(2).Varint(uint.MaxValue).Varint(0).Int16(3).Int16(4).Varint(1).Varint(0).Varint(0).ToArray(), 1, 1, 2, 0, 0, "a key above 4294967295"),
            ["fewer prior weights than declared"] = new(new PayloadBuilder().Id("a.b").Varint(1).Varint(1).Raw((byte)'n').Varint(1).Varint(5).Int16(3).Varint(1).Varint(0).Varint(0).Raw(0, 0, 0).ToArray(), 1, 1, 2, 0, 0, "does not hold the prior weights"),
        };
        return cases;
    }

    /// <summary>
    ///     Builds the payload of a group that claims 17 readings, one more than a group may have.
    /// </summary>
    /// <returns>The payload.</returns>
    private static byte[] SeventeenReadingsPayload()
    {
        var payload = new PayloadBuilder();
        for (var i = 0; i < 17; i++)
        {
            payload.Id($"a.{(char)('a' + i)}");
        }

        payload.Varint(0).Varint(17);
        for (var i = 0; i < 17; i++)
        {
            payload.Varint((uint)i);
        }

        return payload.Varint(0).ToArray();
    }

    /// <summary>
    ///     Builds a raw (uncompressed) file around an arbitrary payload, with a consistent header.
    /// </summary>
    /// <param name="payload">The payload bytes.</param>
    /// <param name="readings">The reading count to declare.</param>
    /// <param name="groups">The group count to declare.</param>
    /// <param name="priors">The prior weight count to declare.</param>
    /// <param name="keys">The key count to declare.</param>
    /// <param name="weights">The weight count to declare.</param>
    /// <returns>The file bytes.</returns>
    private static byte[] Craft(byte[] payload, int readings, int groups, int priors, int keys, int weights)
    {
        var header = new ModelHeader(0, 2, 2, 1, 1f, 64f, 0, readings, groups, priors, keys, weights, payload.Length, 0, 0, new byte[32], new byte[32]);
        return ModelBinaryFormat.WriteImage(header, payload, compress: false);
    }

    /// <summary>
    ///     Replaces the stored bytes of a file and repairs the stored length and checksum so the file is consistent except for the stored content.
    /// </summary>
    /// <param name="image">The file whose header is reused.</param>
    /// <param name="stored">The new stored bytes.</param>
    /// <returns>The forged file.</returns>
    private static byte[] Forge(byte[] image, byte[] stored)
    {
        var forged = new byte[ModelBinaryFormat.HeaderLength + stored.Length];
        image.AsSpan(0, ModelBinaryFormat.HeaderLength).CopyTo(forged);
        stored.CopyTo(forged, ModelBinaryFormat.HeaderLength);
        BinaryPrimitives.WriteUInt32LittleEndian(forged.AsSpan(StoredLengthOffset), (uint)stored.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(forged.AsSpan(ChecksumOffset), ModelBinaryFormat.Fnv1a(stored));
        return forged;
    }

    /// <summary>
    ///     Compresses a run of zero bytes into a raw Deflate stream without holding the whole run in memory.
    /// </summary>
    /// <param name="count">The number of zero bytes.</param>
    /// <returns>The Deflate stream.</returns>
    private static byte[] DeflateZeros(long count)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            var chunk = new byte[1 << 20];
            for (long written = 0; written < count; written += chunk.Length)
            {
                deflate.Write(chunk, 0, (int)Math.Min(chunk.Length, count - written));
            }
        }

        return output.ToArray();
    }

    /// <summary>
    ///     Asserts that loading throws <see cref="InvalidDataException"/> whose message contains a text.
    /// </summary>
    /// <param name="image">The file bytes.</param>
    /// <param name="expected">The expected message fragment; empty to require only the exception type.</param>
    private static void AssertInvalid(byte[] image, string expected = "")
    {
        var exception = Assert.Throws<InvalidDataException>(() => HeteronymModel.Load(image));
        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Produces one seeded mutation of a valid file.
    /// </summary>
    /// <param name="source">The valid file.</param>
    /// <param name="random">The deterministic generator.</param>
    /// <param name="attempt">The attempt number, which selects the mutation family.</param>
    /// <returns>The mutated file.</returns>
    private static byte[] Mutate(byte[] source, XorShift random, int attempt)
    {
        var image = (byte[])source.Clone();
        switch (attempt % 6)
        {
            case 0:
                // Flip one to four random bits anywhere.
                for (var i = 0; i <= (int)(random.Next() % 4); i++)
                {
                    image[random.Next() % (ulong)image.Length] ^= (byte)(1 << (int)(random.Next() % 8));
                }

                return image;
            case 1:
                // Truncate at a random length.
                return image[..(int)(random.Next() % (ulong)image.Length)];
            case 2:
                // Append random bytes.
                return [.. image, .. Enumerable.Range(0, 1 + (int)(random.Next() % 16)).Select(_ => (byte)random.Next())];
            case 3:
                // Overwrite a random header byte.
                image[random.Next() % (ulong)ModelBinaryFormat.HeaderLength] = (byte)random.Next();
                return image;
            case 4:
                // Change a stored byte and repair the checksum, so the mutation reaches the inflater and the payload decoder.
                if (image.Length > ModelBinaryFormat.HeaderLength)
                {
                    image[ModelBinaryFormat.HeaderLength + (int)(random.Next() % (ulong)(image.Length - ModelBinaryFormat.HeaderLength))] ^= (byte)(1 + (random.Next() % 255));
                    BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(ChecksumOffset), ModelBinaryFormat.Fnv1a(image.AsSpan(ModelBinaryFormat.HeaderLength)));
                }

                return image;
            default:
                // Overwrite one of the 32-bit count and length fields (readings, groups, prior, keys, weights, payload, stored) with a random value.
                BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(ReadingCountOffset + (4 * (int)(random.Next() % 7))), (uint)random.Next());
                return image;
        }
    }

    /// <summary>
    ///     One malformed payload and the counts of a consistent header around it.
    /// </summary>
    /// <param name="Payload">The payload bytes.</param>
    /// <param name="Readings">The declared reading count.</param>
    /// <param name="Groups">The declared group count.</param>
    /// <param name="Priors">The declared prior weight count.</param>
    /// <param name="Keys">The declared key count.</param>
    /// <param name="Weights">The declared weight count.</param>
    /// <param name="Expected">The text the message must contain.</param>
    private sealed record MalformedCase(byte[] Payload, int Readings, int Groups, int Priors, int Keys, int Weights, string Expected);

    /// <summary>
    ///     Builds payload bytes: varints, reading ids, int16 weights and raw bytes.
    /// </summary>
    private sealed class PayloadBuilder
    {
        /// <summary>The bytes so far.</summary>
        private readonly List<byte> _bytes = [];

        /// <summary>
        ///     Appends an unsigned LEB128 varint.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>This builder.</returns>
        internal PayloadBuilder Varint(uint value)
        {
            while (value >= 0x80)
            {
                _bytes.Add((byte)(value | 0x80));
                value >>= 7;
            }

            _bytes.Add((byte)value);
            return this;
        }

        /// <summary>
        ///     Appends a length-prefixed ASCII string.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>This builder.</returns>
        internal PayloadBuilder Id(string text)
        {
            Varint((uint)text.Length);
            _bytes.AddRange(text.Select(c => (byte)c));
            return this;
        }

        /// <summary>
        ///     Appends a little-endian int16.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>This builder.</returns>
        internal PayloadBuilder Int16(short value)
        {
            _bytes.Add((byte)(value & 0xFF));
            _bytes.Add((byte)((value >> 8) & 0xFF));
            return this;
        }

        /// <summary>
        ///     Appends raw bytes.
        /// </summary>
        /// <param name="bytes">The bytes.</param>
        /// <returns>This builder.</returns>
        internal PayloadBuilder Raw(params byte[] bytes)
        {
            _bytes.AddRange(bytes);
            return this;
        }

        /// <summary>
        ///     Gets the bytes.
        /// </summary>
        /// <returns>A copy of the bytes.</returns>
        internal byte[] ToArray() => [.. _bytes];
    }

    /// <summary>
    ///     A small deterministic pseudo-random generator, independent of the runtime's <see cref="Random"/> implementation.
    /// </summary>
    private sealed class XorShift
    {
        /// <summary>The generator state; never zero.</summary>
        private ulong _state;

        /// <summary>
        ///     Initializes a new instance.
        /// </summary>
        /// <param name="seed">The nonzero seed.</param>
        internal XorShift(ulong seed)
        {
            _state = seed;
        }

        /// <summary>
        ///     Gets the next 64-bit value.
        /// </summary>
        /// <returns>The value.</returns>
        internal ulong Next()
        {
            _state ^= _state >> 12;
            _state ^= _state << 25;
            _state ^= _state >> 27;
            return _state * 0x2545F4914F6CDD1DUL;
        }
    }

    /// <summary>
    ///     A readable stream that never ends, counting how much it served.
    /// </summary>
    private sealed class EndlessStream : Stream
    {
        /// <summary>Gets the number of bytes served so far.</summary>
        internal long BytesServed { get; private set; }

        /// <inheritdoc/>
        public override bool CanRead => true;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => false;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            BytesServed += count;
            return count;
        }

        /// <inheritdoc/>
        public override void Flush()
        {
        }

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
