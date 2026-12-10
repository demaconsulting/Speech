using System.Buffers.Binary;

namespace DemaConsulting.Speech.Text.En.HeteronymSubsystem;

/// <summary>
///     One headword group of a model to write: its readings and the weights of their features.
/// </summary>
/// <param name="ReadingIds">The reading ids of the group, one to 16, distinct; in any order (the writer stores them sorted).</param>
/// <param name="Weights">The weights in any order; a weight of zero is dropped.</param>
internal sealed record ModelGroupInput(IReadOnlyList<string> ReadingIds, IEnumerable<ModelWeightInput> Weights);

/// <summary>
///     The weight of one reading for one feature key.
/// </summary>
/// <param name="Key">The 32-bit feature key.</param>
/// <param name="Reading">The index of the reading in <see cref="ModelGroupInput.ReadingIds"/>.</param>
/// <param name="Weight">The integer weight; -32768 cannot be stored.</param>
internal readonly record struct ModelWeightInput(uint Key, int Reading, short Weight);

/// <summary>
///     One weight of the shared prior: how much a concept adds to every reading of a role.
/// </summary>
/// <param name="Role">The role: the text after the first dot of a reading id, such as <c>noun</c>.</param>
/// <param name="Key">The 32-bit feature key of the concept (<see cref="ConceptCatalog.FeatureKey"/>).</param>
/// <param name="Weight">The integer weight; -32768 cannot be stored.</param>
internal readonly record struct ModelPriorInput(string Role, uint Key, short Weight);

/// <summary>
///     Builds heteronym model files (<c>HETW</c> version 2) from groups of weights: the writer
///     counterpart of <see cref="HeteronymModel.Load(byte[])"/>.
/// </summary>
/// <remarks>
///     Internal because the only writers are tests (which build hand-made models through the
///     real format) and the offline trainer tool. The writer refuses anything the loader would refuse, so a model it
///     produces always loads, and it writes the one canonical order (reading ids, groups, keys and roles ascending), so
///     the same weights always give the same bytes whatever the order of the input. It is stateless and thread-safe.
/// </remarks>
internal static class HeteronymModelWriter
{
    /// <summary>
    ///     Compiles groups of weights and a shared prior into the bytes of a model file.
    /// </summary>
    /// <param name="inventoryVersion">The inventory revision the weights were trained for, 1 to 65535.</param>
    /// <param name="temperature">The calibration temperature: finite, greater than zero and at most 1e6.</param>
    /// <param name="scale">The fixed-point scale: finite, greater than zero and at most 1e6.</param>
    /// <param name="groups">The groups. Must not be null; a reading may appear in one group only.</param>
    /// <param name="prior">The shared prior weights. Must not be null; a (role, key) pair may appear once.</param>
    /// <param name="compress">Whether to store the payload as raw Deflate (the default) or uncompressed.</param>
    /// <param name="trainerVersion">The informational trainer version; 0 for none.</param>
    /// <param name="dataManifestSha256">The informational 32-byte manifest hash, or null for all zeros.</param>
    /// <param name="conceptsVersion">The concept catalog version the weights were trained with, 1 to 65535; the embedded catalog's by default.</param>
    /// <param name="conceptsSha256">The 32-byte hash of the concept tables the weights were trained with, or null for the embedded catalog's.</param>
    /// <returns>The file bytes.</returns>
    /// <exception cref="ArgumentNullException">An argument that must not be null is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A header field is outside its range, or a weight names a reading its group does not have.</exception>
    /// <exception cref="ArgumentException">
    ///     A group has no reading or more than 16, a reading id is ill-formed or in two groups, a (key, reading) or
    ///     (role, key) pair appears twice, a weight is -32768, a hash is not 32 bytes, or the model would be larger than a file may be.
    /// </exception>
    internal static byte[] Compile(
        int inventoryVersion,
        float temperature,
        float scale,
        IEnumerable<ModelGroupInput> groups,
        IEnumerable<ModelPriorInput> prior,
        bool compress = true,
        uint trainerVersion = 0,
        byte[]? dataManifestSha256 = null,
        int conceptsVersion = ConceptCatalog.Version,
        byte[]? conceptsSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(prior);

        // Validate the header fields with the same limits the loader enforces.
        if (inventoryVersion is < 1 or > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(inventoryVersion), inventoryVersion, "The inventory version is outside 1 to 65535.");
        }

        if (conceptsVersion is < 1 or > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(conceptsVersion), conceptsVersion, "The concepts version is outside 1 to 65535.");
        }

        if (!ModelBinaryFormat.IsValidFloatField(temperature))
        {
            throw new ArgumentOutOfRangeException(nameof(temperature), temperature, "The temperature must be finite, greater than zero and at most 1e6.");
        }

        if (!ModelBinaryFormat.IsValidFloatField(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be finite, greater than zero and at most 1e6.");
        }

        if (dataManifestSha256 is { Length: not ModelBinaryFormat.ManifestLength })
        {
            throw new ArgumentException("The data manifest hash must be 32 bytes.", nameof(dataManifestSha256));
        }

        if (conceptsSha256 is { Length: not ModelBinaryFormat.ManifestLength })
        {
            throw new ArgumentException("The concepts hash must be 32 bytes.", nameof(conceptsSha256));
        }

        var built = BuildGroups(groups);
        var priorRoles = BuildPrior(prior);

        // The string table is every reading id in ascending order; a group is named by the ordinals of its readings.
        var ids = built.SelectMany(group => group.Ids).Order(StringComparer.Ordinal).ToArray();
        var ordinalOf = new Dictionary<string, int>(ids.Length, StringComparer.Ordinal);
        for (var i = 0; i < ids.Length; i++)
        {
            if (!ordinalOf.TryAdd(ids[i], i))
            {
                throw new ArgumentException("A reading appears in more than one group.", nameof(groups));
            }
        }

        if (ids.Length > ModelBinaryFormat.MaxReadings)
        {
            throw new ArgumentException("There are more readings than a model file may name.", nameof(groups));
        }

        built.Sort((a, b) => ordinalOf[a.Ids[0]].CompareTo(ordinalOf[b.Ids[0]]));

        using var payload = new MemoryStream();
        foreach (var id in ids)
        {
            ModelBinaryFormat.WriteVarint(payload, (uint)id.Length);
            foreach (var unit in id)
            {
                payload.WriteByte((byte)unit);
            }
        }

        // The prior.
        ModelBinaryFormat.WriteVarint(payload, (uint)priorRoles.Count);
        var priorCount = 0;
        foreach (var (role, entries) in priorRoles)
        {
            ModelBinaryFormat.WriteVarint(payload, (uint)role.Length);
            foreach (var unit in role)
            {
                payload.WriteByte((byte)unit);
            }

            ModelBinaryFormat.WriteVarint(payload, (uint)entries.Count);
            WriteAscendingKeys(payload, entries.Select(entry => entry.Key));
            foreach (var (_, weight) in entries)
            {
                WriteInt16(payload, weight);
            }

            priorCount += entries.Count;
        }

        // The groups: first the table of readings and key counts, then the key column, the mask column and the weight column.
        var keyCount = 0;
        var weightCount = 0;
        var keysOfGroup = built.Select(group => group.Rows.Keys.Order().ToArray()).ToList();
        foreach (var group in built)
        {
            ModelBinaryFormat.WriteVarint(payload, (uint)group.Ids.Length);
            foreach (var id in group.Ids)
            {
                ModelBinaryFormat.WriteVarint(payload, (uint)ordinalOf[id]);
            }

            ModelBinaryFormat.WriteVarint(payload, (uint)group.Rows.Count);
        }

        foreach (var keys in keysOfGroup)
        {
            WriteAscendingKeys(payload, keys);
            keyCount += keys.Length;
        }

        for (var g = 0; g < built.Count; g++)
        {
            foreach (var key in keysOfGroup[g])
            {
                ModelBinaryFormat.WriteVarint(payload, (uint)built[g].Rows[key].Mask);
            }
        }

        for (var g = 0; g < built.Count; g++)
        {
            foreach (var key in keysOfGroup[g])
            {
                var row = built[g].Rows[key];
                for (var j = 0; j < built[g].Ids.Length; j++)
                {
                    if ((row.Mask & (1 << j)) != 0)
                    {
                        WriteInt16(payload, row.Weights[j]);
                        weightCount++;
                    }
                }
            }

            if (payload.Length > ModelBinaryFormat.MaxPayloadLength)
            {
                throw new ArgumentException("The model would be larger than a model file may be.", nameof(groups));
            }
        }

        if (payload.Length > ModelBinaryFormat.MaxPayloadLength)
        {
            throw new ArgumentException("The model would be larger than a model file may be.", nameof(groups));
        }

        var header = new ModelHeader(
            compress ? ModelBinaryFormat.FlagDeflate : 0,
            HeteronymFeatureExtractor.FeatureSetVersion,
            inventoryVersion,
            conceptsVersion,
            temperature,
            scale,
            trainerVersion,
            ids.Length,
            built.Count,
            priorCount,
            keyCount,
            weightCount,
            (int)payload.Length,
            0,
            0,
            dataManifestSha256 is null ? new byte[ModelBinaryFormat.ManifestLength] : (byte[])dataManifestSha256.Clone(),
            conceptsSha256 is null ? ConceptCatalog.Embedded.Sha256.ToArray() : (byte[])conceptsSha256.Clone());
        return ModelBinaryFormat.WriteImage(header, payload.ToArray(), compress);
    }

    /// <summary>
    ///     Rewrites a valid model file with an uncompressed payload and every other field unchanged.
    /// </summary>
    /// <param name="image">The bytes of a valid model file, compressed or not. Must not be null.</param>
    /// <returns>The equivalent file with the Deflate flag cleared and the checksum recomputed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is null.</exception>
    /// <exception cref="InvalidDataException"><paramref name="image"/> is not a valid model file.</exception>
    /// <remarks>
    ///     Gives a representation that does not depend on the Deflate implementation of a runtime, so a
    ///     later staleness check can compare two models byte for byte. The compressed and the raw form
    ///     of one model always rewrite to identical bytes.
    /// </remarks>
    internal static byte[] ToUncompressedImage(byte[] image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var header = ModelBinaryFormat.ParseHeader(image);
        var payload = ModelBinaryFormat.ReadPayload(image, header);
        return ModelBinaryFormat.WriteImage(header, payload, compress: false);
    }

    /// <summary>
    ///     Validates the groups and arranges each into its canonical form.
    /// </summary>
    /// <param name="groups">The groups.</param>
    /// <returns>The groups with sorted reading ids and one row per key.</returns>
    /// <exception cref="ArgumentException">A group or a weight is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A weight names a reading its group does not have.</exception>
    private static List<BuiltGroup> BuildGroups(IEnumerable<ModelGroupInput> groups)
    {
        var built = new List<BuiltGroup>();
        foreach (var group in groups)
        {
            ArgumentNullException.ThrowIfNull(group);
            ArgumentNullException.ThrowIfNull(group.ReadingIds);
            ArgumentNullException.ThrowIfNull(group.Weights);
            var count = group.ReadingIds.Count;
            if (count < 1 || count > ModelBinaryFormat.MaxGroupReadings)
            {
                throw new ArgumentException("A group must have 1 to 16 readings.", nameof(groups));
            }

            if (group.ReadingIds.Any(id => id is null || !ReadingIdSyntax.IsValid(id)))
            {
                throw new ArgumentException("A reading id is not well-formed.", nameof(groups));
            }

            // The canonical position of each of the caller's readings.
            var sorted = group.ReadingIds.Order(StringComparer.Ordinal).ToArray();
            for (var i = 1; i < sorted.Length; i++)
            {
                if (string.Equals(sorted[i - 1], sorted[i], StringComparison.Ordinal))
                {
                    throw new ArgumentException("A reading appears twice in one group.", nameof(groups));
                }
            }

            var position = new int[count];
            for (var i = 0; i < count; i++)
            {
                position[i] = Array.BinarySearch(sorted, group.ReadingIds[i], StringComparer.Ordinal);
            }

            // One row per key; the same (key, reading) pair twice is a defect even when one weight is zero.
            var rows = new Dictionary<uint, Row>();
            foreach (var weight in group.Weights)
            {
                if ((uint)weight.Reading >= (uint)count)
                {
                    throw new ArgumentOutOfRangeException(nameof(groups), "A weight names a reading its group does not have.");
                }

                if (weight.Weight == short.MinValue)
                {
                    throw new ArgumentException("A weight of -32768 cannot be stored.", nameof(groups));
                }

                if (!rows.TryGetValue(weight.Key, out var row))
                {
                    row = new Row(new short[count]);
                    rows[weight.Key] = row;
                }

                var canonical = position[weight.Reading];
                if ((row.Seen & (1 << canonical)) != 0)
                {
                    throw new ArgumentException("A key appears twice for one reading.", nameof(groups));
                }

                row.Seen |= 1 << canonical;
                if (weight.Weight != 0)
                {
                    row.Mask |= 1 << canonical;
                    row.Weights[canonical] = weight.Weight;
                }
            }

            // A key whose every weight is zero is not stored.
            foreach (var key in rows.Where(pair => pair.Value.Mask == 0).Select(pair => pair.Key).ToList())
            {
                rows.Remove(key);
            }

            built.Add(new BuiltGroup(sorted, rows));
        }

        return built;
    }

    /// <summary>
    ///     Validates the prior and arranges it by role and key.
    /// </summary>
    /// <param name="prior">The prior weights.</param>
    /// <returns>The roles in ascending order, each with its non-zero entries in ascending key order.</returns>
    /// <exception cref="ArgumentException">A role is ill-formed, a pair appears twice or a weight is -32768.</exception>
    private static List<(string Role, List<(uint Key, short Weight)> Entries)> BuildPrior(IEnumerable<ModelPriorInput> prior)
    {
        var byRole = new Dictionary<string, Dictionary<uint, short>>(StringComparer.Ordinal);
        foreach (var entry in prior)
        {
            if (entry.Role is null || !ReadingIdSyntax.IsValid("a." + entry.Role))
            {
                throw new ArgumentException("A prior role is not well-formed.", nameof(prior));
            }

            if (entry.Weight == short.MinValue)
            {
                throw new ArgumentException("A weight of -32768 cannot be stored.", nameof(prior));
            }

            if (!byRole.TryGetValue(entry.Role, out var keys))
            {
                keys = [];
                byRole[entry.Role] = keys;
            }

            if (!keys.TryAdd(entry.Key, entry.Weight))
            {
                throw new ArgumentException("A prior key appears twice for one role.", nameof(prior));
            }
        }

        return [.. byRole
            .Select(pair => (pair.Key, Entries: pair.Value.Where(entry => entry.Value != 0).OrderBy(entry => entry.Key).Select(entry => (entry.Key, entry.Value)).ToList()))
            .Where(role => role.Entries.Count > 0)
            .OrderBy(role => role.Key, StringComparer.Ordinal)];
    }

    /// <summary>
    ///     Writes strictly ascending keys as the first key followed by the differences minus one, as varints.
    /// </summary>
    /// <param name="output">The stream.</param>
    /// <param name="keys">The keys, strictly ascending.</param>
    private static void WriteAscendingKeys(Stream output, IEnumerable<uint> keys)
    {
        long previous = -1;
        foreach (var key in keys)
        {
            ModelBinaryFormat.WriteVarint(output, previous < 0 ? key : (uint)(key - previous - 1));
            previous = key;
        }
    }

    /// <summary>
    ///     Writes a little-endian int16.
    /// </summary>
    /// <param name="output">The stream.</param>
    /// <param name="value">The value.</param>
    private static void WriteInt16(Stream output, short value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteInt16LittleEndian(bytes, value);
        output.Write(bytes);
    }

    /// <summary>
    ///     One key of a group: which readings have a weight and what it is.
    /// </summary>
    private sealed class Row
    {
        /// <summary>
        ///     Initializes a new instance.
        /// </summary>
        /// <param name="weights">The weights by canonical reading position.</param>
        internal Row(short[] weights)
        {
            Weights = weights;
        }

        /// <summary>Gets the weights by canonical reading position; zero where a reading has none.</summary>
        internal short[] Weights { get; }

        /// <summary>Gets or sets the readings that have a non-zero weight (bit per canonical position).</summary>
        internal int Mask { get; set; }

        /// <summary>Gets or sets the readings whose weight was given, zero or not (bit per canonical position).</summary>
        internal int Seen { get; set; }
    }

    /// <summary>
    ///     A group in canonical form.
    /// </summary>
    /// <param name="Ids">The reading ids in ascending ordinal order.</param>
    /// <param name="Rows">The rows by key.</param>
    private sealed record BuiltGroup(string[] Ids, Dictionary<uint, Row> Rows);
}
