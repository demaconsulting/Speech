using System.Buffers.Binary;
using System.Numerics;

namespace DemaConsulting.Speech.Text.En.HeteronymSubsystem;

/// <summary>
///     An immutable, thread-safe heteronym model (<c>HETW</c> version 2): exact integer feature weights for every
///     headword group, a shared prior for the concepts of every reading role, and the identity of the feature set,
///     the inventory and the concept catalog the weights belong to, loaded from a strictly validated file.
/// </summary>
/// <remarks>
///     <para>
///     <b>What is stored.</b> Training divides the readings into <i>groups</i>: lemmas that share a written form are
///     one group (<i>wound</i> belongs to <i>wind</i> and to <i>wound</i>), and the group is the unit of training and
///     of lookup. For each group the model keeps the sorted 32-bit keys of the features that carry a weight, and for
///     each key the non-zero integer weight of each reading of the group that has one. A feature of a word that was
///     never seen in training has no key, and its weight is zero. Nothing is hashed into a table that another word
///     uses, so the weights of one word cannot change when another word is retrained. A separate <i>prior</i> holds a
///     weight for each pair of a reading role (the text after the first dot of a reading id, such as <c>noun</c>) and a
///     concept key: the grammar the concept layer shares across words.
///     </para>
///     <para>
///     <b>Payload</b> (after the header of <see cref="ModelBinaryFormat"/>, inflated): (1) the string table: for each
///     reading id in ascending ordinal order a varint length and the ASCII bytes; (2) the prior: a varint number of
///     roles, then for each role in ascending ordinal order its length and ASCII bytes, a varint number of entries,
///     the entry keys as ascending gaps (the first key, then the difference to the previous key minus one) and the
///     entry weights as little-endian int16; (3) the group table, groups ordered by the string-table ordinal of their
///     first reading: for each group a varint number of readings (1 to 16), their ascending string-table ordinals and
///     a varint number of keys; (4) the key column: the keys of every group, group after group, each group's keys as
///     ascending gaps in the same way; (5) the mask column: for every key in the same order a varint reading mask (bit
///     <c>j</c> says the group's reading <c>j</c> has a weight for the key; never zero); (6) the weight column: for every
///     key in the same order and each set mask bit in ascending order, the weight as little-endian int16 (never zero,
///     never -32768). The three columns are separate so that bytes of one kind lie together, which Deflate rewards
///     (measured: about 8 percent smaller than one group after the other). Every count in the header is also the exact
///     count found in the payload, so a corrupted count is detected, and the payload length is exactly the length of its
///     parts.
///     </para>
///     <para>
///     <b>Binding.</b> A model names readings by id, never by position, and is independent of any inventory: a classifier
///     resolves the ids it knows (<see cref="TryFindReading"/>), a reading without a weight scores zero, and a reading the
///     model does not name has no group. A weight is an integer score divided by <see cref="Scale"/>; <see cref="Temperature"/>
///     calibrates the confidence.
///     </para>
///     <para>
///     <b>Loading</b> never trusts the file. See <see cref="ModelBinaryFormat"/> for the header and the checks; the
///     loader additionally decodes the payload strictly (canonical order everywhere, no duplicates, weights in range,
///     every reading in exactly one group, exact length). Allocation is bounded by the inflated payload length, which is
///     bounded by the declared and capped length, never by an unchecked count. Every defect is an
///     <see cref="InvalidDataException"/> whose message names the defect and never the data.
///     </para>
/// </remarks>
internal sealed class HeteronymModel
{
    /// <summary>The shortest reading id: two one-character segments and a dot.</summary>
    private const int MinIdLength = 3;

    /// <summary>The reading ids in string-table order.</summary>
    private readonly string[] _readingIds;

    /// <summary>For each reading (by table ordinal), its group.</summary>
    private readonly int[] _readingGroup;

    /// <summary>For each reading (by table ordinal), its position within its group.</summary>
    private readonly byte[] _readingOrdinal;

    /// <summary>The table ordinal of each reading of each group, group after group.</summary>
    private readonly int[] _groupReadings;

    /// <summary>The first entry of each group in <see cref="_groupReadings"/>, plus the total.</summary>
    private readonly int[] _groupReadingStart;

    /// <summary>The first key of each group in <see cref="_keys"/>, plus the total.</summary>
    private readonly int[] _groupKeyStart;

    /// <summary>The feature keys, ascending within each group.</summary>
    private readonly uint[] _keys;

    /// <summary>The first entry of each key in the entry arrays, plus the total.</summary>
    private readonly int[] _rowStart;

    /// <summary>The position within the group of the reading of each weight.</summary>
    private readonly byte[] _entryOrdinal;

    /// <summary>The weights.</summary>
    private readonly short[] _entryWeight;

    /// <summary>The role names, ascending.</summary>
    private readonly string[] _roles;

    /// <summary>The first prior entry of each role, plus the total.</summary>
    private readonly int[] _roleStart;

    /// <summary>The prior keys, ascending within each role.</summary>
    private readonly uint[] _priorKeys;

    /// <summary>The prior weights.</summary>
    private readonly short[] _priorWeights;

    /// <summary>The first slot of each group's hash index in <see cref="_keySlots"/>, plus the total; a group's slot count is a power of two.</summary>
    private readonly int[] _groupSlotStart;

    /// <summary>The hash index over the keys of every group: for each slot the row (index into <see cref="_keys"/>) or -1 when empty.</summary>
    private readonly int[] _keySlots;

    /// <summary>The first slot of each role's hash index in <see cref="_priorSlots"/>, plus the total.</summary>
    private readonly int[] _roleSlotStart;

    /// <summary>The hash index over the prior keys of every role: for each slot the index into <see cref="_priorKeys"/> or -1 when empty.</summary>
    private readonly int[] _priorSlots;

    /// <summary>The table ordinal of each reading id.</summary>
    private readonly Dictionary<string, int> _ordinalById;

    /// <summary>The SHA-256 of the concept tables the model was trained with.</summary>
    private readonly byte[] _conceptsSha256;

    /// <summary>The SHA-256 of the training data manifest, or zeros.</summary>
    private readonly byte[] _dataManifestSha256;

    /// <summary>
    ///     Initializes a new instance from decoded, validated parts.
    /// </summary>
    /// <param name="header">The validated header.</param>
    /// <param name="parts">The decoded payload.</param>
    private HeteronymModel(ModelHeader header, Decoded parts)
    {
        Temperature = header.Temperature;
        Scale = header.Scale;
        InventoryVersion = header.InventoryVersion;
        FeatureSetVersion = header.FeatureSetVersion;
        ConceptsVersion = header.ConceptsVersion;
        TrainerVersion = header.TrainerVersion;
        _conceptsSha256 = header.ConceptsSha256;
        _dataManifestSha256 = header.DataManifestSha256;
        _readingIds = parts.ReadingIds;
        _readingGroup = parts.ReadingGroup;
        _readingOrdinal = parts.ReadingOrdinal;
        _groupReadings = parts.GroupReadings;
        _groupReadingStart = parts.GroupReadingStart;
        _groupKeyStart = parts.GroupKeyStart;
        _keys = parts.Keys;
        _rowStart = parts.RowStart;
        _entryOrdinal = parts.EntryOrdinal;
        _entryWeight = parts.EntryWeight;
        _roles = parts.Roles;
        _roleStart = parts.RoleStart;
        _priorKeys = parts.PriorKeys;
        _priorWeights = parts.PriorWeights;
        (_groupSlotStart, _keySlots) = BuildHashIndex(_keys, _groupKeyStart);
        (_roleSlotStart, _priorSlots) = BuildHashIndex(_priorKeys, _roleStart);
        _ordinalById = new Dictionary<string, int>(_readingIds.Length, StringComparer.Ordinal);
        for (var i = 0; i < _readingIds.Length; i++)
        {
            _ordinalById[_readingIds[i]] = i;
        }
    }

    /// <summary>Gets the calibration temperature: finite and positive.</summary>
    internal float Temperature { get; }

    /// <summary>Gets the fixed-point scale: a real score is an integer score divided by this value.</summary>
    internal float Scale { get; }

    /// <summary>Gets the revision of the reading inventory the model was trained for.</summary>
    internal int InventoryVersion { get; }

    /// <summary>Gets the feature-set version the model was trained with; at least 1, but not necessarily the version this build extracts (the classifier checks that).</summary>
    internal int FeatureSetVersion { get; }

    /// <summary>Gets the version of the concept catalog the model was trained with; at least 1, but not necessarily the version this build embeds (the classifier checks that).</summary>
    internal int ConceptsVersion { get; }

    /// <summary>Gets the informational version of the trainer that wrote the file; 0 when unknown.</summary>
    internal uint TrainerVersion { get; }

    /// <summary>Gets the SHA-256 of the concept tables the model was trained with (32 bytes).</summary>
    internal ReadOnlySpan<byte> ConceptsSha256 => _conceptsSha256;

    /// <summary>Gets the SHA-256 of the training data manifest, or 32 zero bytes when unknown.</summary>
    internal ReadOnlySpan<byte> DataManifestSha256 => _dataManifestSha256;

    /// <summary>Gets the number of reading ids the model names.</summary>
    internal int ReadingCount => _readingIds.Length;

    /// <summary>Gets the number of headword groups.</summary>
    internal int GroupCount => _groupKeyStart.Length - 1;

    /// <summary>Gets the number of feature keys over all groups.</summary>
    internal int KeyCount => _keys.Length;

    /// <summary>Gets the number of stored (non-zero) weights over all groups, the shared prior excluded.</summary>
    internal int WeightCount => _entryWeight.Length;

    /// <summary>Gets the number of stored weights of the shared prior.</summary>
    internal int PriorCount => _priorWeights.Length;

    /// <summary>Gets the number of reading roles that have a prior.</summary>
    internal int RoleCount => _roles.Length;

    /// <summary>
    ///     Loads a model from a stream.
    /// </summary>
    /// <param name="stream">The stream, read to its end. Must not be null; neither disposed nor retained.</param>
    /// <returns>The model.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="InvalidDataException">The data is not a valid heteronym model; see <see cref="Load(byte[])"/>.</exception>
    /// <remarks>At most <see cref="ModelBinaryFormat.MaxFileLength"/> bytes are read, so an endless stream is rejected.</remarks>
    internal static HeteronymModel Load(Stream stream) => Load(ModelBinaryFormat.ReadAll(stream));

    /// <summary>
    ///     Loads a model from the bytes of a file.
    /// </summary>
    /// <param name="image">The whole file. Must not be null; not retained.</param>
    /// <returns>The model.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     The file has the wrong magic, format version, flags, feature-set version (zero), inventory version
    ///     (zero), concepts version (zero), reserved bytes, temperature, scale, counts or lengths; is truncated or has
    ///     trailing bytes; fails its checksum; has a Deflate stream that is invalid, cut off, trailing or of the
    ///     wrong size; or has a payload that is not exactly the declared, canonical structure. A well-formed file of
    ///     another feature-set, inventory or concepts version loads; compatibility is decided by the classifier.
    /// </exception>
    internal static HeteronymModel Load(byte[] image)
    {
        ArgumentNullException.ThrowIfNull(image);

        // Header, then the strictly inflated payload (checksum verified first), then the structural decode.
        var header = ModelBinaryFormat.ParseHeader(image);
        var payload = ModelBinaryFormat.ReadPayload(image, header);
        return new HeteronymModel(header, Decode(header, payload));
    }

    /// <summary>
    ///     Gets the id of a reading of the string table.
    /// </summary>
    /// <param name="ordinal">The string-table ordinal, from 0 to <see cref="ReadingCount"/> minus 1.</param>
    /// <returns>The reading id; the ids are in ascending ordinal order.</returns>
    internal string ReadingIdAt(int ordinal) => _readingIds[ordinal];

    /// <summary>
    ///     Finds the group and the position within the group of a reading id.
    /// </summary>
    /// <param name="readingId">The reading id, compared exactly.</param>
    /// <param name="group">The group when this method returns <see langword="true"/>.</param>
    /// <param name="ordinal">The position of the reading within the group when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the model names the reading.</returns>
    internal bool TryFindReading(string readingId, out int group, out int ordinal)
    {
        if (_ordinalById.TryGetValue(readingId, out var table))
        {
            group = _readingGroup[table];
            ordinal = _readingOrdinal[table];
            return true;
        }

        group = -1;
        ordinal = -1;
        return false;
    }

    /// <summary>
    ///     Gets the number of readings of a group.
    /// </summary>
    /// <param name="group">The group, from 0 to <see cref="GroupCount"/> minus 1.</param>
    /// <returns>The number of readings, 1 to 16.</returns>
    internal int GroupReadingCount(int group) => _groupReadingStart[group + 1] - _groupReadingStart[group];

    /// <summary>
    ///     Gets the id of a reading of a group.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <param name="ordinal">The position of the reading within the group.</param>
    /// <returns>The reading id; the readings of a group are in ascending ordinal order of their ids.</returns>
    internal string GroupReadingId(int group, int ordinal) => _readingIds[_groupReadings[_groupReadingStart[group] + ordinal]];

    /// <summary>
    ///     Gets the keys of a group.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <returns>The feature keys that carry a weight, ascending.</returns>
    internal ReadOnlySpan<uint> GroupKeys(int group) => _keys.AsSpan(_groupKeyStart[group], _groupKeyStart[group + 1] - _groupKeyStart[group]);

    /// <summary>
    ///     Finds the row of a feature key within a group.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <param name="key">The feature key.</param>
    /// <returns>The row, an index to pass to <see cref="RowOrdinals"/> and <see cref="RowWeights"/>; -1 when the group has no weight for the key.</returns>
    /// <remarks>
    ///     Allocation-free and thread-safe: one probe sequence of a hash index built when the model is loaded. The keys are
    ///     already well-mixed 32-bit hashes, so the low bits of a key are its slot. This returns exactly the row a binary
    ///     search over <see cref="GroupKeys"/> would, only faster (a lookup of a key the group lacks is usually one probe).
    /// </remarks>
    internal int FindKey(int group, uint key)
    {
        var slotStart = _groupSlotStart[group];
        var mask = _groupSlotStart[group + 1] - slotStart - 1;
        var slot = (int)(key & (uint)mask);
        while (true)
        {
            var row = _keySlots[slotStart + slot];
            if (row < 0 || _keys[row] == key)
            {
                return row;
            }

            slot = (slot + 1) & mask;
        }
    }

    /// <summary>
    ///     Gets the readings that have a weight in a row.
    /// </summary>
    /// <param name="row">A row from <see cref="FindKey"/>.</param>
    /// <returns>The positions within the group, ascending, parallel to <see cref="RowWeights"/>.</returns>
    internal ReadOnlySpan<byte> RowOrdinals(int row) => _entryOrdinal.AsSpan(_rowStart[row], _rowStart[row + 1] - _rowStart[row]);

    /// <summary>
    ///     Gets the weights of a row.
    /// </summary>
    /// <param name="row">A row from <see cref="FindKey"/>.</param>
    /// <returns>The non-zero integer weights, parallel to <see cref="RowOrdinals"/>.</returns>
    internal ReadOnlySpan<short> RowWeights(int row) => _entryWeight.AsSpan(_rowStart[row], _rowStart[row + 1] - _rowStart[row]);

    /// <summary>
    ///     Gets the weight of one reading for one feature key.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <param name="ordinal">The position of the reading within the group.</param>
    /// <param name="key">The feature key.</param>
    /// <returns>The integer weight; 0 when the group has no weight for the key or the reading has none in its row.</returns>
    /// <remarks>Allocation-free and thread-safe.</remarks>
    internal int GetWeight(int group, int ordinal, uint key)
    {
        var row = FindKey(group, key);
        if (row < 0)
        {
            return 0;
        }

        var ordinals = RowOrdinals(row);
        for (var i = 0; i < ordinals.Length; i++)
        {
            if (ordinals[i] == ordinal)
            {
                return RowWeights(row)[i];
            }
        }

        return 0;
    }

    /// <summary>
    ///     Finds the shared prior of a reading role.
    /// </summary>
    /// <param name="role">The role, compared exactly.</param>
    /// <returns>The role index to pass to <see cref="GetPriorWeight"/>; -1 when the prior has no weight for the role.</returns>
    internal int FindRole(string role) => Array.BinarySearch(_roles, role, StringComparer.Ordinal) is var index and >= 0 ? index : -1;

    /// <summary>
    ///     Gets the shared prior weight of a role for a concept.
    /// </summary>
    /// <param name="role">A role index from <see cref="FindRole"/>.</param>
    /// <param name="key">The concept's feature key.</param>
    /// <returns>The integer weight; 0 when the prior has none.</returns>
    /// <remarks>Allocation-free and thread-safe; the same probe sequence as <see cref="FindKey"/> over the role's prior keys.</remarks>
    internal int GetPriorWeight(int role, uint key)
    {
        var slotStart = _roleSlotStart[role];
        var mask = _roleSlotStart[role + 1] - slotStart - 1;
        var slot = (int)(key & (uint)mask);
        while (true)
        {
            var index = _priorSlots[slotStart + slot];
            if (index < 0)
            {
                return 0;
            }

            if (_priorKeys[index] == key)
            {
                return _priorWeights[index];
            }

            slot = (slot + 1) & mask;
        }
    }

    /// <summary>
    ///     Gets the role names of the shared prior.
    /// </summary>
    /// <param name="role">A role index.</param>
    /// <returns>The role name.</returns>
    internal string RoleAt(int role) => _roles[role];

    /// <summary>
    ///     Gets the concept keys of the shared prior of a role.
    /// </summary>
    /// <param name="role">A role index.</param>
    /// <returns>The keys, ascending; the weights are <see cref="PriorWeights"/>.</returns>
    internal ReadOnlySpan<uint> PriorKeys(int role) => _priorKeys.AsSpan(_roleStart[role], _roleStart[role + 1] - _roleStart[role]);

    /// <summary>
    ///     Gets the weights of the shared prior of a role.
    /// </summary>
    /// <param name="role">A role index.</param>
    /// <returns>The weights, parallel to <see cref="PriorKeys"/>.</returns>
    internal ReadOnlySpan<short> PriorWeights(int role) => _priorWeights.AsSpan(_roleStart[role], _roleStart[role + 1] - _roleStart[role]);

    /// <summary>
    ///     Builds the open-addressing hash index over ranges of ascending keys (the keys of each group, or of each role).
    /// </summary>
    /// <param name="keys">The keys, each range ascending and so free of duplicates.</param>
    /// <param name="rangeStart">The first key of each range plus the total number of keys.</param>
    /// <returns>
    ///     The first slot of each range plus the total number of slots, and the slots: the index into <paramref name="keys"/>
    ///     of the key that lives in the slot, or -1 for an empty slot.
    /// </returns>
    /// <remarks>
    ///     A range gets the smallest power of two of at least twice its keys (and at least two) slots, so a probe sequence is
    ///     short and the slot of a key is its low bits; the feature keys are Murmur3-finalized hashes, which spread them evenly.
    ///     The index is derived data: it is not stored in the file and does not change what a lookup returns.
    /// </remarks>
    private static (int[] SlotStart, int[] Slots) BuildHashIndex(uint[] keys, int[] rangeStart)
    {
        var ranges = rangeStart.Length - 1;
        var slotStart = new int[ranges + 1];
        for (var r = 0; r < ranges; r++)
        {
            var count = rangeStart[r + 1] - rangeStart[r];
            slotStart[r + 1] = slotStart[r] + (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(2, 2 * count));
        }

        var slots = new int[slotStart[ranges]];
        Array.Fill(slots, -1);
        for (var r = 0; r < ranges; r++)
        {
            var mask = slotStart[r + 1] - slotStart[r] - 1;
            for (var index = rangeStart[r]; index < rangeStart[r + 1]; index++)
            {
                var slot = (int)(keys[index] & (uint)mask);
                while (slots[slotStart[r] + slot] >= 0)
                {
                    slot = (slot + 1) & mask;
                }

                slots[slotStart[r] + slot] = index;
            }
        }

        return (slotStart, slots);
    }

    /// <summary>
    ///     Decodes and validates the payload.
    /// </summary>
    /// <param name="header">The validated header.</param>
    /// <param name="payload">The inflated payload, exactly the declared length.</param>
    /// <returns>The decoded parts.</returns>
    /// <exception cref="InvalidDataException">The payload is not exactly the canonical structure the header declares.</exception>
    private static Decoded Decode(ModelHeader header, byte[] payload)
    {
        var position = 0;
        var end = payload.Length;
        var readingIds = DecodeStringTable(header, payload, ref position, end);
        var (roles, roleStart, priorKeys, priorWeights) = DecodePrior(header, payload, ref position, end);

        // The groups. Every array is sized from the header, whose counts the header check bounded by the payload length.
        var groupCount = header.GroupCount;
        var readingGroup = new int[readingIds.Length];
        Array.Fill(readingGroup, -1);
        var readingOrdinal = new byte[readingIds.Length];
        var groupReadings = new int[readingIds.Length];
        var groupReadingStart = new int[groupCount + 1];
        var groupKeyStart = new int[groupCount + 1];
        var keys = new uint[header.KeyCount];
        var rowStart = new int[header.KeyCount + 1];
        var entryOrdinal = new byte[header.WeightCount];
        var entryWeight = new short[header.WeightCount];
        var readingTotal = 0;
        var keyTotal = 0;
        var previousFirst = -1;
        for (var group = 0; group < groupCount; group++)
        {
            groupReadingStart[group] = readingTotal;
            groupKeyStart[group] = keyTotal;
            var readingsInGroup = ModelBinaryFormat.ReadVarint(payload, ref position, end);
            if (readingsInGroup is < 1 or > ModelBinaryFormat.MaxGroupReadings || readingTotal + readingsInGroup > readingIds.Length)
            {
                throw new InvalidDataException("The model payload has a group with no readings, too many readings or more readings than the string table has.");
            }

            var previousOrdinal = -1;
            for (var j = 0; j < readingsInGroup; j++)
            {
                var ordinal = ModelBinaryFormat.ReadVarint(payload, ref position, end);
                if (ordinal <= previousOrdinal || ordinal >= readingIds.Length)
                {
                    throw new InvalidDataException("The model payload has a group reading that is out of order or outside the string table.");
                }

                if (readingGroup[ordinal] >= 0)
                {
                    throw new InvalidDataException("The model payload names a reading in more than one group.");
                }

                if (j == 0)
                {
                    if (ordinal <= previousFirst)
                    {
                        throw new InvalidDataException("The model payload has groups that are not ordered by their first reading.");
                    }

                    previousFirst = ordinal;
                }

                readingGroup[ordinal] = group;
                readingOrdinal[ordinal] = (byte)j;
                groupReadings[readingTotal + j] = ordinal;
                previousOrdinal = ordinal;
            }

            readingTotal += readingsInGroup;
            var keysInGroup = ModelBinaryFormat.ReadVarint(payload, ref position, end);
            if (keysInGroup > header.KeyCount - keyTotal)
            {
                throw new InvalidDataException("The model payload has more keys than the header declares.");
            }

            keyTotal += keysInGroup;
        }

        groupReadingStart[groupCount] = readingTotal;
        groupKeyStart[groupCount] = keyTotal;
        if (readingTotal != readingIds.Length || keyTotal != header.KeyCount)
        {
            throw new InvalidDataException("The model payload does not hold the readings and keys its header declares.");
        }

        // The key column: every group's keys, one group after the other, so the bytes of one kind are together for the compression.
        for (var group = 0; group < groupCount; group++)
        {
            ReadAscendingKeys(payload, ref position, end, keys.AsSpan(groupKeyStart[group], groupKeyStart[group + 1] - groupKeyStart[group]));
        }

        // The mask column: which readings of the group have a weight for each key; the number of set bits is the weight count.
        var masks = new int[keyTotal];
        var weightTotal = 0;
        for (var group = 0; group < groupCount; group++)
        {
            var maskLimit = (1 << (groupReadingStart[group + 1] - groupReadingStart[group])) - 1;
            for (var k = groupKeyStart[group]; k < groupKeyStart[group + 1]; k++)
            {
                var mask = ModelBinaryFormat.ReadVarint(payload, ref position, end);
                if (mask < 1 || mask > maskLimit)
                {
                    throw new InvalidDataException("The model payload has a reading mask that is zero or names a reading the group does not have.");
                }

                rowStart[k] = weightTotal;
                weightTotal += BitOperations.PopCount((uint)mask);
                if (weightTotal > header.WeightCount)
                {
                    throw new InvalidDataException("The model payload has more weights than the header declares.");
                }

                masks[k] = mask;
            }
        }

        rowStart[keyTotal] = weightTotal;
        if (weightTotal != header.WeightCount)
        {
            throw new InvalidDataException("The model payload does not hold the weights its header declares.");
        }

        // The weight column: for each key in order, the weight of each reading of its mask in ascending order.
        if ((long)position + (2L * weightTotal) > end)
        {
            throw new InvalidDataException("The model payload is truncated inside the weights.");
        }

        var weightIndex = 0;
        for (var k = 0; k < keyTotal; k++)
        {
            var mask = masks[k];
            for (var bit = 0; mask != 0; bit++, mask >>= 1)
            {
                if ((mask & 1) == 0)
                {
                    continue;
                }

                var weight = BinaryPrimitives.ReadInt16LittleEndian(payload.AsSpan(position));
                position += 2;
                if (weight is 0 or short.MinValue)
                {
                    throw new InvalidDataException("The model payload has a weight that is zero or -32768.");
                }

                entryOrdinal[weightIndex] = (byte)bit;
                entryWeight[weightIndex] = weight;
                weightIndex++;
            }
        }

        if (position != end)
        {
            throw new InvalidDataException("The model payload length does not match its structure.");
        }

        return new Decoded(readingIds, readingGroup, readingOrdinal, groupReadings, groupReadingStart, groupKeyStart, keys, rowStart, entryOrdinal, entryWeight, roles, roleStart, priorKeys, priorWeights);
    }

    /// <summary>
    ///     Decodes the string table of reading ids.
    /// </summary>
    /// <param name="header">The validated header.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="position">The position of the table; advanced past it.</param>
    /// <param name="end">The end of the payload.</param>
    /// <returns>The reading ids, in ascending ordinal order.</returns>
    /// <exception cref="InvalidDataException">An id is ill-formed, a duplicate or out of order, or the table is cut off.</exception>
    private static string[] DecodeStringTable(ModelHeader header, byte[] payload, ref int position, int end)
    {
        var readingIds = new string[header.ReadingCount];
        Span<char> chars = stackalloc char[ReadingIdSyntax.MaxLength];
        for (var i = 0; i < readingIds.Length; i++)
        {
            var length = ModelBinaryFormat.ReadVarint(payload, ref position, end);
            if (length is < MinIdLength or > ReadingIdSyntax.MaxLength || position + length > end)
            {
                throw new InvalidDataException("The model payload has a reading id of an invalid length or a string table that is cut off.");
            }

            // The ASCII bytes map to the same code units; any other byte is a code unit the grammar rejects.
            for (var c = 0; c < length; c++)
            {
                chars[c] = (char)payload[position + c];
            }

            position += length;
            if (!ReadingIdSyntax.IsValid(chars[..length]))
            {
                throw new InvalidDataException("The model payload has a reading id that is not well-formed.");
            }

            readingIds[i] = new string(chars[..length]);
            if (i > 0 && string.CompareOrdinal(readingIds[i - 1], readingIds[i]) >= 0)
            {
                throw new InvalidDataException("The model payload has reading ids that are not strictly ascending.");
            }
        }

        return readingIds;
    }

    /// <summary>
    ///     Decodes the shared prior.
    /// </summary>
    /// <param name="header">The validated header.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="position">The position of the prior; advanced past it.</param>
    /// <param name="end">The end of the payload.</param>
    /// <returns>The roles, the first prior entry of each role plus the total, the keys and the weights.</returns>
    /// <exception cref="InvalidDataException">The prior is not the canonical structure the header declares.</exception>
    private static (string[] Roles, int[] RoleStart, uint[] Keys, short[] Weights) DecodePrior(ModelHeader header, byte[] payload, ref int position, int end)
    {
        var roleCount = ModelBinaryFormat.ReadVarint(payload, ref position, end);

        // A role has at least one entry, so the number of roles can never exceed the number of prior weights.
        if (roleCount > header.PriorCount)
        {
            throw new InvalidDataException("The model payload has more prior roles than prior weights.");
        }

        var roles = new string[roleCount];
        var roleStart = new int[roleCount + 1];
        var keys = new uint[header.PriorCount];
        var weights = new short[header.PriorCount];
        var total = 0;
        Span<char> chars = stackalloc char[ReadingIdSyntax.MaxLength];
        for (var role = 0; role < roleCount; role++)
        {
            roleStart[role] = total;
            var length = ModelBinaryFormat.ReadVarint(payload, ref position, end);
            if (length < 1 || length > ReadingIdSyntax.MaxLength - 2 || position + length > end)
            {
                throw new InvalidDataException("The model payload has a role name of an invalid length or a prior that is cut off.");
            }

            // A role is the part of a reading id after its first dot, so it is valid when a one-letter lemma plus it is a reading id.
            chars[0] = 'a';
            chars[1] = '.';
            for (var c = 0; c < length; c++)
            {
                chars[2 + c] = (char)payload[position + c];
            }

            position += length;
            if (!ReadingIdSyntax.IsValid(chars[..(2 + length)]))
            {
                throw new InvalidDataException("The model payload has a role name that is not well-formed.");
            }

            roles[role] = new string(chars[2..(2 + length)]);
            if (role > 0 && string.CompareOrdinal(roles[role - 1], roles[role]) >= 0)
            {
                throw new InvalidDataException("The model payload has role names that are not strictly ascending.");
            }

            var entries = ModelBinaryFormat.ReadVarint(payload, ref position, end);
            if (entries < 1 || entries > header.PriorCount - total)
            {
                throw new InvalidDataException("The model payload has a role without prior weights or more prior weights than the header declares.");
            }

            ReadAscendingKeys(payload, ref position, end, keys.AsSpan(total, entries));
            if (position + (2 * entries) > end)
            {
                throw new InvalidDataException("The model payload is truncated inside the prior weights.");
            }

            for (var e = 0; e < entries; e++)
            {
                var weight = BinaryPrimitives.ReadInt16LittleEndian(payload.AsSpan(position));
                position += 2;
                if (weight is 0 or short.MinValue)
                {
                    throw new InvalidDataException("The model payload has a prior weight that is zero or -32768.");
                }

                weights[total + e] = weight;
            }

            total += entries;
        }

        roleStart[roleCount] = total;
        if (total != header.PriorCount)
        {
            throw new InvalidDataException("The model payload does not hold the prior weights its header declares.");
        }

        return (roles, roleStart, keys, weights);
    }

    /// <summary>
    ///     Reads strictly ascending 32-bit keys stored as the first key followed by the differences minus one.
    /// </summary>
    /// <param name="payload">The payload.</param>
    /// <param name="position">The position of the first value; advanced past the last.</param>
    /// <param name="end">The end of the payload.</param>
    /// <param name="keys">Receives the keys.</param>
    /// <exception cref="InvalidDataException">A varint is bad or a key would be above 4,294,967,295.</exception>
    private static void ReadAscendingKeys(byte[] payload, ref int position, int end, Span<uint> keys)
    {
        long previous = -1;
        for (var i = 0; i < keys.Length; i++)
        {
            var step = ModelBinaryFormat.ReadVarintUInt32(payload, ref position, end);
            var key = i == 0 ? step : previous + step + 1;
            if (key > uint.MaxValue)
            {
                throw new InvalidDataException("The model payload has a key above 4294967295.");
            }

            keys[i] = (uint)key;
            previous = key;
        }
    }

    /// <summary>
    ///     The decoded parts of a payload.
    /// </summary>
    /// <param name="ReadingIds">The reading ids in table order.</param>
    /// <param name="ReadingGroup">The group of each reading.</param>
    /// <param name="ReadingOrdinal">The position of each reading within its group.</param>
    /// <param name="GroupReadings">The table ordinals of the readings of each group.</param>
    /// <param name="GroupReadingStart">The first reading entry of each group, plus the total.</param>
    /// <param name="GroupKeyStart">The first key of each group, plus the total.</param>
    /// <param name="Keys">The feature keys.</param>
    /// <param name="RowStart">The first weight of each key, plus the total.</param>
    /// <param name="EntryOrdinal">The position within the group of the reading of each weight.</param>
    /// <param name="EntryWeight">The weights.</param>
    /// <param name="Roles">The prior role names.</param>
    /// <param name="RoleStart">The first prior entry of each role, plus the total.</param>
    /// <param name="PriorKeys">The prior keys.</param>
    /// <param name="PriorWeights">The prior weights.</param>
    private sealed record Decoded(
        string[] ReadingIds,
        int[] ReadingGroup,
        byte[] ReadingOrdinal,
        int[] GroupReadings,
        int[] GroupReadingStart,
        int[] GroupKeyStart,
        uint[] Keys,
        int[] RowStart,
        byte[] EntryOrdinal,
        short[] EntryWeight,
        string[] Roles,
        int[] RoleStart,
        uint[] PriorKeys,
        short[] PriorWeights);
}
