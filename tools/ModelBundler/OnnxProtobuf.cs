using System.Text;

namespace DemaConsulting.Speech.ModelBundler;

/// <summary>
///     One field of a protobuf message, located by byte offsets inside the buffer that was read.
/// </summary>
/// <param name="Number">The field number.</param>
/// <param name="WireType">The wire type (<c>0</c> varint, <c>1</c> 64-bit, <c>2</c> length-delimited, <c>5</c> 32-bit).</param>
/// <param name="Start">The offset of the field's tag, so <c>[Start, End)</c> is the complete field exactly as stored.</param>
/// <param name="End">The offset just after the field's last byte.</param>
/// <param name="PayloadStart">The offset of the field's value (for a length-delimited field, of its content).</param>
internal readonly record struct ProtoField(int Number, int WireType, int Start, int End, int PayloadStart)
{
    /// <summary>Gets the number of bytes of the field's value (the content of a length-delimited field).</summary>
    public int PayloadLength => End - PayloadStart;
}

/// <summary>
///     A protobuf byte sequence assembled from slices of existing buffers, so a large message can be rewritten without
///     copying its untouched parts (the 92 MB Kokoro graph keeps its initializers as the original bytes).
/// </summary>
/// <remarks>
///     Slices are referenced, not copied: the buffers they point into must stay unchanged until the sequence is
///     written. Not thread-safe.
/// </remarks>
internal sealed class ProtoSegments
{
    /// <summary>The slices, in order.</summary>
    private readonly List<ReadOnlyMemory<byte>> _parts = [];

    /// <summary>Gets the total length of all slices in bytes.</summary>
    public long Length { get; private set; }

    /// <summary>Appends a slice (not copied).</summary>
    /// <param name="bytes">The bytes to append.</param>
    /// <returns>This instance.</returns>
    public ProtoSegments Add(ReadOnlyMemory<byte> bytes)
    {
        if (!bytes.IsEmpty)
        {
            _parts.Add(bytes);
            Length += bytes.Length;
        }

        return this;
    }

    /// <summary>Appends every slice of another sequence (not copied).</summary>
    /// <param name="other">The sequence to append.</param>
    /// <returns>This instance.</returns>
    public ProtoSegments Add(ProtoSegments other)
    {
        ArgumentNullException.ThrowIfNull(other);
        foreach (var part in other._parts)
        {
            Add(part);
        }

        return this;
    }

    /// <summary>Creates a length-delimited field whose payload is a sequence.</summary>
    /// <param name="number">The field number.</param>
    /// <param name="payload">The field's content.</param>
    /// <returns>A new sequence: tag, length and the content slices.</returns>
    /// <exception cref="InvalidDataException">Thrown when the content is longer than a protobuf message can be.</exception>
    public static ProtoSegments Field(int number, ProtoSegments payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Length > int.MaxValue)
        {
            throw new InvalidDataException($"A protobuf field of {payload.Length:N0} bytes is larger than a message can be.");
        }

        return new ProtoSegments()
            .Add(OnnxProtobuf.EncodeTag(number, OnnxProtobuf.LengthDelimited))
            .Add(OnnxProtobuf.EncodeVarint((ulong)payload.Length))
            .Add(payload);
    }

    /// <summary>Writes every slice to a stream, in order.</summary>
    /// <param name="stream">The destination.</param>
    public void WriteTo(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        foreach (var part in _parts)
        {
            stream.Write(part.Span);
        }
    }

    /// <summary>Copies the sequence into one array (for small messages and tests).</summary>
    /// <returns>The bytes.</returns>
    public byte[] ToArray()
    {
        using var buffer = new MemoryStream();
        WriteTo(buffer);
        return buffer.ToArray();
    }
}

/// <summary>
///     A minimal protobuf wire-format reader and writer, just enough to rewrite an ONNX <c>ModelProto</c> field by
///     field while copying every field it does not change byte for byte.
/// </summary>
/// <remarks>
///     Supported: varint, 64-bit, length-delimited and 32-bit fields. The deprecated group wire types are rejected, as
///     is any truncated or overlong value, so a damaged file fails with a clear message instead of a wrong rewrite.
///     The writer emits the canonical (shortest) varint form, the form every mainstream protobuf serializer writes.
///     Stateless and thread-safe.
/// </remarks>
internal static class OnnxProtobuf
{
    /// <summary>The varint wire type.</summary>
    internal const int Varint = 0;

    /// <summary>The 64-bit fixed wire type.</summary>
    internal const int Fixed64 = 1;

    /// <summary>The length-delimited wire type (strings, bytes and nested messages).</summary>
    internal const int LengthDelimited = 2;

    /// <summary>The 32-bit fixed wire type.</summary>
    internal const int Fixed32 = 5;

    /// <summary>The longest varint (ten bytes, for a 64-bit value).</summary>
    private const int MaxVarintBytes = 10;

    /// <summary>
    ///     Reads every field of a message, in stored order, without interpreting nested messages.
    /// </summary>
    /// <param name="message">The message bytes (the payload of the enclosing field, or the whole file).</param>
    /// <returns>The fields; offsets are relative to <paramref name="message"/>.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the bytes are not a well-formed message: a truncated tag or value, a field number of zero, an
    ///     overlong varint, a length beyond the buffer or an unsupported wire type.
    /// </exception>
    public static IReadOnlyList<ProtoField> ReadFields(ReadOnlyMemory<byte> message)
    {
        var span = message.Span;
        var fields = new List<ProtoField>();
        var offset = 0;
        while (offset < span.Length)
        {
            var start = offset;
            var tag = ReadVarint(span, ref offset);
            var number = tag >> 3;
            var wireType = (int)(tag & 7);
            if (number is 0 or > int.MaxValue)
            {
                throw new InvalidDataException($"Invalid protobuf field number {number} at offset {start:N0}.");
            }

            var payloadStart = offset;
            switch (wireType)
            {
                case Varint:
                    _ = ReadVarint(span, ref offset);
                    break;
                case Fixed64:
                    offset = Skip(span, offset, 8, start);
                    break;
                case Fixed32:
                    offset = Skip(span, offset, 4, start);
                    break;
                case LengthDelimited:
                    var length = ReadVarint(span, ref offset);
                    payloadStart = offset;
                    offset = Skip(span, offset, length, start);
                    break;
                default:
                    throw new InvalidDataException($"Unsupported protobuf wire type {wireType} at offset {start:N0}.");
            }

            fields.Add(new ProtoField((int)number, wireType, start, offset, payloadStart));
        }

        return fields;
    }

    /// <summary>Reads the content of a length-delimited field as a UTF-8 string.</summary>
    /// <param name="message">The buffer the field was read from.</param>
    /// <param name="field">The field, which must be length-delimited.</param>
    /// <returns>The decoded string.</returns>
    /// <exception cref="InvalidDataException">Thrown when the field is not length-delimited.</exception>
    public static string ReadString(ReadOnlyMemory<byte> message, ProtoField field)
    {
        if (field.WireType != LengthDelimited)
        {
            throw new InvalidDataException($"Protobuf field {field.Number} at offset {field.Start:N0} is not length-delimited.");
        }

        return Encoding.UTF8.GetString(message.Span[field.PayloadStart..field.End]);
    }

    /// <summary>Gets the content of a length-delimited field as a slice of the buffer it was read from.</summary>
    /// <param name="message">The buffer the field was read from.</param>
    /// <param name="field">The field, which must be length-delimited.</param>
    /// <returns>The content slice (not copied).</returns>
    /// <exception cref="InvalidDataException">Thrown when the field is not length-delimited.</exception>
    public static ReadOnlyMemory<byte> GetPayload(ReadOnlyMemory<byte> message, ProtoField field)
    {
        if (field.WireType != LengthDelimited)
        {
            throw new InvalidDataException($"Protobuf field {field.Number} at offset {field.Start:N0} is not length-delimited.");
        }

        return message[field.PayloadStart..field.End];
    }

    /// <summary>Gets a field exactly as stored (tag, length and content), as a slice of the buffer it was read from.</summary>
    /// <param name="message">The buffer the field was read from.</param>
    /// <param name="field">The field.</param>
    /// <returns>The field's bytes (not copied).</returns>
    public static ReadOnlyMemory<byte> GetRaw(ReadOnlyMemory<byte> message, ProtoField field) => message[field.Start..field.End];

    /// <summary>Encodes a varint in its shortest form.</summary>
    /// <param name="value">The value.</param>
    /// <returns>One to ten bytes.</returns>
    public static byte[] EncodeVarint(ulong value)
    {
        var bytes = new List<byte>(MaxVarintBytes);
        while (value >= 0x80)
        {
            bytes.Add((byte)(value | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);
        return [.. bytes];
    }

    /// <summary>Encodes a field tag.</summary>
    /// <param name="number">The field number.</param>
    /// <param name="wireType">The wire type.</param>
    /// <returns>The tag as a varint.</returns>
    public static byte[] EncodeTag(int number, int wireType) => EncodeVarint(((ulong)number << 3) | (uint)wireType);

    /// <summary>Encodes a length-delimited field holding raw bytes.</summary>
    /// <param name="number">The field number.</param>
    /// <param name="payload">The content.</param>
    /// <returns>The complete field.</returns>
    public static byte[] EncodeBytes(int number, ReadOnlySpan<byte> payload) =>
        [.. EncodeTag(number, LengthDelimited), .. EncodeVarint((ulong)payload.Length), .. payload];

    /// <summary>Encodes a length-delimited field holding a UTF-8 string.</summary>
    /// <param name="number">The field number.</param>
    /// <param name="value">The string.</param>
    /// <returns>The complete field.</returns>
    public static byte[] EncodeString(int number, string value) => EncodeBytes(number, Encoding.UTF8.GetBytes(value));

    /// <summary>Encodes a varint field.</summary>
    /// <param name="number">The field number.</param>
    /// <param name="value">The value (a negative value is written as its 64-bit two's complement, like int64 fields).</param>
    /// <returns>The complete field.</returns>
    public static byte[] EncodeVarintField(int number, long value) =>
        [.. EncodeTag(number, Varint), .. EncodeVarint(unchecked((ulong)value))];

    /// <summary>Reads one varint and advances the offset.</summary>
    /// <param name="span">The buffer.</param>
    /// <param name="offset">The offset to read at; advanced past the varint.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the varint is truncated, longer than ten bytes, or does not fit in 64 bits (the tenth byte may
    ///     only be 0 or 1: it holds the single top bit of the value and has no continuation bit).
    /// </exception>
    private static ulong ReadVarint(ReadOnlySpan<byte> span, ref int offset)
    {
        var start = offset;
        ulong result = 0;
        for (var index = 0; index < MaxVarintBytes; index++)
        {
            if (offset >= span.Length)
            {
                throw new InvalidDataException($"A protobuf varint at offset {start:N0} is truncated.");
            }

            var current = span[offset++];
            if (index == MaxVarintBytes - 1 && current > 1)
            {
                throw new InvalidDataException($"A protobuf varint at offset {start:N0} does not fit in 64 bits.");
            }

            result |= (ulong)(current & 0x7F) << (7 * index);
            if ((current & 0x80) == 0)
            {
                return result;
            }
        }

        throw new InvalidDataException($"A protobuf varint at offset {start:N0} is longer than {MaxVarintBytes} bytes.");
    }

    /// <summary>Checks that a value of a given length fits and returns the offset after it.</summary>
    /// <param name="span">The buffer.</param>
    /// <param name="offset">The offset of the value.</param>
    /// <param name="length">The value's length.</param>
    /// <param name="fieldStart">The offset of the field's tag, for the error message.</param>
    /// <returns>The offset after the value.</returns>
    /// <exception cref="InvalidDataException">Thrown when the value would run past the end of the buffer.</exception>
    private static int Skip(ReadOnlySpan<byte> span, int offset, ulong length, int fieldStart)
    {
        if (length > (ulong)(span.Length - offset))
        {
            throw new InvalidDataException($"The protobuf field at offset {fieldStart:N0} runs past the end of the data.");
        }

        return offset + (int)length;
    }
}
