using DemaConsulting.Speech.ModelBundler.Tests.Fakes;

namespace DemaConsulting.Speech.ModelBundler.Tests;

/// <summary>
///     Unit tests for <see cref="OnnxProtobuf"/> and <see cref="ProtoSegments"/>: reading every supported wire type,
///     rejecting malformed data, and writing canonical varints, strings and nested fields.
/// </summary>
public sealed class OnnxProtobufTests
{
    /// <summary>A string whose UTF-8 form has two bytes per character (three e-acute characters, six bytes).</summary>
    private static readonly string AccentedText = new((char)0xE9, 3);
    /// <summary>Validates that fields of every supported wire type are located with exact offsets.</summary>
    [Fact]
    public void OnnxProtobuf_ReadFields_AllWireTypes_LocatesEveryField()
    {
        // Arrange: varint field 1, 64-bit field 2, string field 3, 32-bit field 4
        byte[] message =
        [
            .. FakeOnnxGraph.Varint(1, 300),
            0x11, 1, 2, 3, 4, 5, 6, 7, 8,
            .. FakeOnnxGraph.Text(3, "abc"),
            0x25, 9, 10, 11, 12,
        ];

        // Act: read the fields
        var fields = OnnxProtobuf.ReadFields(message);

        // Assert: numbers, wire types, offsets and payloads
        Assert.Equal([1, 2, 3, 4], fields.Select(field => field.Number));
        Assert.Equal([OnnxProtobuf.Varint, OnnxProtobuf.Fixed64, OnnxProtobuf.LengthDelimited, OnnxProtobuf.Fixed32], fields.Select(field => field.WireType));
        Assert.Equal(0, fields[0].Start);
        Assert.Equal(fields[1].Start, fields[0].End);
        Assert.Equal("abc", OnnxProtobuf.ReadString(message, fields[2]));
        Assert.Equal(3, fields[2].PayloadLength);
        Assert.Equal(message.Length, fields[3].End);
        Assert.Equal(message, fields.SelectMany(field => OnnxProtobuf.GetRaw(message, field).ToArray()));
    }

    /// <summary>Validates that an empty message has no fields.</summary>
    [Fact]
    public void OnnxProtobuf_ReadFields_EmptyMessage_ReturnsNoFields() =>
        Assert.Empty(OnnxProtobuf.ReadFields(ReadOnlyMemory<byte>.Empty));

    /// <summary>Validates that malformed messages are rejected as invalid data.</summary>
    /// <param name="hex">The message bytes as hexadecimal.</param>
    [Theory]
    [InlineData("08")] // varint value missing
    [InlineData("0A05010203")] // length 5 but 3 bytes follow
    [InlineData("0A")] // length missing
    [InlineData("8080808080808080808001")] // overlong varint tag (11 bytes)
    [InlineData("08FFFFFFFFFFFFFFFFFF02")] // varint value whose tenth byte holds more than the top bit
    [InlineData("08FFFFFFFFFFFFFFFFFF7F")] // tenth byte 0x7F: payload bits beyond 64
    [InlineData("08FFFFFFFFFFFFFFFFFF81")] // tenth byte with a continuation bit (eleven bytes or truncated)
    [InlineData("00")] // field number 0
    [InlineData("0B")] // start-group wire type
    [InlineData("0C")] // end-group wire type
    [InlineData("1101020304")] // 64-bit value truncated
    [InlineData("2501")] // 32-bit value truncated
    [InlineData("8080")] // tag varint truncated
    public void OnnxProtobuf_ReadFields_MalformedMessage_ThrowsInvalidDataException(string hex) =>
        Assert.Throws<InvalidDataException>(() => OnnxProtobuf.ReadFields(Convert.FromHexString(hex)));

    /// <summary>Validates that a ten-byte varint ending in 0x01 (the maximum 64-bit value) is accepted.</summary>
    [Fact]
    public void OnnxProtobuf_ReadFields_TenByteVarintEndingInOne_IsAccepted()
    {
        // Arrange: field 1, varint, value ulong.MaxValue
        var message = Convert.FromHexString("08FFFFFFFFFFFFFFFFFF01");

        // Act: read the fields
        var fields = OnnxProtobuf.ReadFields(message);

        // Assert: one field that spans the whole message
        var field = Assert.Single(fields);
        Assert.Equal(0, field.Start);
        Assert.Equal(message.Length, field.End);
    }

    /// <summary>Validates that a string accessor rejects a field that is not length-delimited.</summary>
    [Fact]
    public void OnnxProtobuf_ReadString_VarintField_ThrowsInvalidDataException()
    {
        // Arrange: a varint field
        var message = FakeOnnxGraph.Varint(1, 5);
        var field = OnnxProtobuf.ReadFields(message)[0];

        // Act / Assert: neither accessor accepts it
        Assert.Throws<InvalidDataException>(() => OnnxProtobuf.ReadString(message, field));
        Assert.Throws<InvalidDataException>(() => OnnxProtobuf.GetPayload(message, field));
    }

    /// <summary>Validates the canonical (shortest) varint encoding at its boundaries.</summary>
    /// <param name="value">The value.</param>
    /// <param name="hex">The expected encoding as hexadecimal.</param>
    [Theory]
    [InlineData(0UL, "00")]
    [InlineData(1UL, "01")]
    [InlineData(127UL, "7F")]
    [InlineData(128UL, "8001")]
    [InlineData(300UL, "AC02")]
    [InlineData(16384UL, "808001")]
    [InlineData(ulong.MaxValue, "FFFFFFFFFFFFFFFFFF01")]
    public void OnnxProtobuf_EncodeVarint_Value_IsCanonical(ulong value, string hex) =>
        Assert.Equal(hex, Convert.ToHexString(OnnxProtobuf.EncodeVarint(value)));

    /// <summary>Validates that the writers produce what the reader reads back.</summary>
    [Fact]
    public void OnnxProtobuf_Encoders_RoundTripThroughReadFields()
    {
        // Arrange: one field of each writer
        byte[] message =
        [
            .. OnnxProtobuf.EncodeVarintField(1, 7),
            .. OnnxProtobuf.EncodeString(2, AccentedText),
            .. OnnxProtobuf.EncodeBytes(3, [1, 2, 3]),
            .. OnnxProtobuf.EncodeVarintField(4, -1),
        ];

        // Act: read them back
        var fields = OnnxProtobuf.ReadFields(message);

        // Assert: the values survive, a negative value takes ten bytes like int64 fields
        Assert.Equal([1, 2, 3, 4], fields.Select(field => field.Number));
        Assert.Equal(AccentedText, OnnxProtobuf.ReadString(message, fields[1]));
        Assert.Equal([1, 2, 3], OnnxProtobuf.GetPayload(message, fields[2]).ToArray());
        Assert.Equal(10, fields[3].PayloadLength);
        Assert.Equal(FakeOnnxGraph.Text(2, AccentedText), OnnxProtobuf.EncodeString(2, AccentedText));
    }

    /// <summary>Validates that a nested field is written with its tag, the payload length and the payload slices unchanged.</summary>
    [Fact]
    public void ProtoSegments_Field_NestedPayload_WritesTagLengthAndSlices()
    {
        // Arrange: a payload made of a copied slice and a new field
        byte[] source = [9, 9, 1, 2, 3, 9, 9];
        var payload = new ProtoSegments().Add(source.AsMemory(2, 3)).Add(OnnxProtobuf.EncodeString(5, "x"));

        // Act: wrap it as field 7
        var field = ProtoSegments.Field(7, payload);

        // Assert: tag (7 << 3 | 2), length 6, slice, then the string field
        Assert.Equal(payload.Length + 2, field.Length);
        Assert.Equal([0x3A, 6, 1, 2, 3, 0x2A, 1, (byte)'x'], field.ToArray());
    }

    /// <summary>Validates that empty slices are ignored and the sequence concatenates in order.</summary>
    [Fact]
    public void ProtoSegments_Add_SequenceAndEmptySlice_ConcatenatesInOrder()
    {
        // Arrange / Act: build from slices, an empty slice and another sequence
        var other = new ProtoSegments().Add(new byte[] { 3, 4 });
        var segments = new ProtoSegments().Add(new byte[] { 1, 2 }).Add(ReadOnlyMemory<byte>.Empty).Add(other);

        // Assert: concatenated bytes and length
        Assert.Equal(4, segments.Length);
        Assert.Equal([1, 2, 3, 4], segments.ToArray());
    }
}
