using System.Text;

namespace DemaConsulting.Speech.Onnx.Kokoro.Tests.SynthesisSubsystem;

/// <summary>
///     Builds, at test time, the bytes of a tiny ONNX model that has the input and output names of the Kokoro graph, so
///     that the tests of the duration cap can see exactly which duration ceilings the engine fed - without a checked-in
///     binary and without the real ~88 MiB model.
/// </summary>
/// <remarks>
///     The graph (ONNX IR version 8, operator set 13) is serialized by hand as protocol buffers: the three inputs the
///     engine always feeds (<c>input_ids</c>, <c>style</c>, <c>speed</c>) and, only for the variant that models the
///     modified graph, the optional <c>max_duration</c> input. The variant with the input outputs <c>waveform</c> =
///     <c>Cast(max_duration)</c> (float), so the audio the engine returns is the ceiling vector it fed, and
///     <c>duration</c> = <c>Identity(max_duration)</c> (int64), the extra output of the modified graph. The variant
///     without the input models the graph of the bundle <c>b1</c>: <c>waveform</c> = <c>Identity(style)</c> and
///     nothing else - feeding it a <c>max_duration</c> would make ONNX Runtime refuse the run, so a successful run
///     proves that the engine fed nothing extra.
/// </remarks>
internal static class FakeKokoroGraph
{
    private const int FloatType = 1;
    private const int Int64Type = 7;

    /// <summary>Builds the model bytes.</summary>
    /// <param name="withMaxDuration">
    ///     <see langword="true"/> for the modified graph with the <c>max_duration</c> input and the <c>duration</c>
    ///     output; <see langword="false"/> for the graph without them.
    /// </param>
    /// <returns>The serialized <c>ModelProto</c>, ready for <c>new InferenceSession(bytes)</c>.</returns>
    public static byte[] Build(bool withMaxDuration)
    {
        var graph = new List<byte>();

        // GraphProto.node (field 1)
        if (withMaxDuration)
        {
            Append(graph, 1, Node("Cast", "max_duration", "waveform", Attribute("to", FloatType)));
            Append(graph, 1, Node("Identity", "max_duration", "duration"));
        }
        else
        {
            Append(graph, 1, Node("Identity", "style", "waveform"));
        }

        // GraphProto.name (field 2)
        Append(graph, 2, Text("fake_kokoro"));

        // GraphProto.input (field 11)
        Append(graph, 11, ValueInfo("input_ids", Int64Type, 1, "sequence_length"));
        Append(graph, 11, ValueInfo("style", FloatType, 1, 256));
        Append(graph, 11, ValueInfo("speed", FloatType, 1));
        if (withMaxDuration)
        {
            Append(graph, 11, ValueInfo("max_duration", Int64Type, 1, "sequence_length"));
        }

        // GraphProto.output (field 12)
        Append(graph, 12, withMaxDuration
            ? ValueInfo("waveform", FloatType, 1, "sequence_length")
            : ValueInfo("waveform", FloatType, 1, 256));
        if (withMaxDuration)
        {
            Append(graph, 12, ValueInfo("duration", Int64Type, 1, "sequence_length"));
        }

        var model = new List<byte>();

        // ModelProto.ir_version (field 1) = 8
        model.AddRange(Varint(1 << 3));
        model.AddRange(Varint(8));

        // ModelProto.operator set import (field 8): the default domain at version 13
        var operatorSet = new List<byte> { 2 << 3 };
        operatorSet.AddRange(Varint(13));
        Append(model, 8, operatorSet.ToArray());

        // ModelProto.graph (field 7)
        Append(model, 7, graph.ToArray());
        return model.ToArray();
    }

    /// <summary>Serializes a <c>NodeProto</c> with one input, one output and optional attributes.</summary>
    private static byte[] Node(string opType, string input, string output, params byte[][] attributes)
    {
        var node = new List<byte>();
        Append(node, 1, Text(input));
        Append(node, 2, Text(output));
        Append(node, 3, Text($"{opType}_{output}"));
        Append(node, 4, Text(opType));
        foreach (var attribute in attributes)
        {
            Append(node, 5, attribute);
        }

        return node.ToArray();
    }

    /// <summary>Serializes an <c>AttributeProto</c> of type INT.</summary>
    private static byte[] Attribute(string name, int value)
    {
        var attribute = new List<byte>();
        Append(attribute, 1, Text(name));
        attribute.AddRange(Varint((3 << 3) | 0));
        attribute.AddRange(Varint(value));
        attribute.AddRange(Varint((20 << 3) | 0));
        attribute.AddRange(Varint(2));
        return attribute.ToArray();
    }

    /// <summary>
    ///     Serializes a <c>ValueInfoProto</c> for a tensor; every dimension is a <see cref="int"/> (fixed size) or a
    ///     <see cref="string"/> (a named dynamic dimension).
    /// </summary>
    private static byte[] ValueInfo(string name, int elementType, params object[] dimensions)
    {
        var shape = new List<byte>();
        foreach (var dimension in dimensions)
        {
            var dim = new List<byte>();
            if (dimension is int size)
            {
                dim.AddRange(Varint((1 << 3) | 0));
                dim.AddRange(Varint(size));
            }
            else
            {
                Append(dim, 2, Text((string)dimension));
            }

            Append(shape, 1, dim.ToArray());
        }

        var tensor = new List<byte>();
        tensor.AddRange(Varint((1 << 3) | 0));
        tensor.AddRange(Varint(elementType));
        Append(tensor, 2, shape.ToArray());

        var type = new List<byte>();
        Append(type, 1, tensor.ToArray());

        var info = new List<byte>();
        Append(info, 1, Text(name));
        Append(info, 2, type.ToArray());
        return info.ToArray();
    }

    /// <summary>Appends a length-delimited field.</summary>
    private static void Append(List<byte> target, int field, byte[] content)
    {
        target.AddRange(Varint((field << 3) | 2));
        target.AddRange(Varint(content.Length));
        target.AddRange(content);
    }

    private static byte[] Text(string value) => Encoding.UTF8.GetBytes(value);

    /// <summary>Encodes a non-negative number as a protocol buffers varint.</summary>
    private static byte[] Varint(int value)
    {
        var bytes = new List<byte>();
        var remaining = (uint)value;
        while (remaining >= 0x80)
        {
            bytes.Add((byte)(remaining | 0x80));
            remaining >>= 7;
        }

        bytes.Add((byte)remaining);
        return bytes.ToArray();
    }
}
