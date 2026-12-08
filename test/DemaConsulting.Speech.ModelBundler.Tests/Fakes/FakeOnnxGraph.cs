using System.Text;

namespace DemaConsulting.Speech.ModelBundler.Tests.Fakes;

/// <summary>
///     Builds small serialized ONNX <c>ModelProto</c> messages for the transformation tests, with the shape of the
///     Kokoro graph the <c>kokoro-duration-cap</c> transformation expects (a cast feeding a <c>Gather</c> named
///     <c>/encoder/Gather</c>, whose output feeds a <c>CumSum</c>), and variants that break one precondition each.
/// </summary>
/// <remarks>
///     Deliberately a separate, minimal writer (a few byte-level helpers), independent of the production
///     <see cref="OnnxProtobuf"/> writer, so a mistake in one does not hide a mistake in the other.
/// </remarks>
internal static class FakeOnnxGraph
{
    /// <summary>The raw initializer bytes, a recognizable pattern whose copy the tests compare byte for byte.</summary>
    public static readonly byte[] WeightBytes = [.. Enumerable.Range(0, 300).Select(index => (byte)(index * 13 % 251))];

    /// <summary>A variation of the expected graph; the default is the exact expected shape.</summary>
    /// <param name="GatherName">The name of the gather node.</param>
    /// <param name="GatherOp">The op type of the gather node.</param>
    /// <param name="GatherFirstInput">The first input of the gather node.</param>
    /// <param name="ExtraCastConsumer">Whether another node also reads the cast output.</param>
    /// <param name="CastIsGraphOutput">Whether the cast output is also a graph output.</param>
    /// <param name="SecondGather">Whether a second node has the gather name.</param>
    /// <param name="ExistingName">A name already used by a graph input (for the name-collision test), or <see langword="null"/>.</param>
    /// <param name="GraphCount">The number of graph fields in the model.</param>
    /// <param name="OutOfOrder">Whether the model's fields are not in ascending order (graph before the producer name).</param>
    /// <param name="LastNodeIsGather">Whether the gather node is the last node of the graph (nothing follows it).</param>
    /// <param name="ExtraModelField">A model field number to append (for example <c>15</c>), or <c>0</c> for none.</param>
    /// <param name="ExistingNotice">Whether the model already holds the modification metadata entry.</param>
    public sealed record Spec(
        string GatherName = "/encoder/Gather",
        string GatherOp = "Gather",
        string GatherFirstInput = "/encoder/Cast_output_0",
        bool ExtraCastConsumer = false,
        bool CastIsGraphOutput = false,
        bool SecondGather = false,
        string? ExistingName = null,
        int GraphCount = 1,
        bool OutOfOrder = false,
        bool LastNodeIsGather = false,
        int ExtraModelField = 0,
        bool ExistingNotice = false);

    /// <summary>Creates a model of the expected shape (or a variation of it).</summary>
    /// <param name="spec">The variation; <see langword="null"/> for the expected shape.</param>
    /// <returns>The serialized model.</returns>
    public static byte[] Create(Spec? spec = null)
    {
        spec ??= new Spec();
        var graph = CreateGraph(spec);
        var producer = Text(2, "fake-exporter");
        var operatorSet = Message(8, Varint(2, 20));
        var model = new List<byte>();
        if (spec.OutOfOrder)
        {
            model.AddRange(Message(7, graph));
            model.AddRange(Varint(1, 9));
            model.AddRange(producer);
        }
        else
        {
            model.AddRange(Varint(1, 9));
            model.AddRange(producer);
            for (var count = 0; count < spec.GraphCount; count++)
            {
                model.AddRange(Message(7, graph));
            }
        }

        model.AddRange(operatorSet);
        if (spec.ExistingNotice)
        {
            model.AddRange(Message(14, [.. Text(1, VendorFileTransforms.KokoroModificationKey), .. Text(2, "earlier")]));
        }

        if (spec.ExtraModelField != 0)
        {
            model.AddRange(Varint(spec.ExtraModelField, 1));
        }

        return [.. model];
    }

    /// <summary>Encodes a node message from its parts.</summary>
    /// <param name="name">The node name.</param>
    /// <param name="op">The op type.</param>
    /// <param name="inputs">The input names.</param>
    /// <param name="outputs">The output names.</param>
    /// <param name="axis">An <c>axis</c> attribute value, or <see langword="null"/> for none.</param>
    /// <returns>The node as a graph <c>node</c> field.</returns>
    public static byte[] Node(string name, string op, string[] inputs, string[] outputs, long? axis = null)
    {
        var node = new List<byte>();
        foreach (var input in inputs)
        {
            node.AddRange(Text(1, input));
        }

        foreach (var output in outputs)
        {
            node.AddRange(Text(2, output));
        }

        node.AddRange(Text(3, name));
        node.AddRange(Text(4, op));
        if (axis is not null)
        {
            // AttributeProto { name = 1, i = 3, type = 20 (INT = 2) }
            node.AddRange(Message(5, [.. Text(1, "axis"), .. Varint(3, axis.Value), .. Varint(20, 2)]));
        }

        return Message(1, [.. node]);
    }

    /// <summary>Encodes a graph input or output value info with an int64 tensor type.</summary>
    /// <param name="fieldNumber">The graph field: 11 for an input, 12 for an output.</param>
    /// <param name="name">The name.</param>
    /// <returns>The value info as a graph field.</returns>
    public static byte[] ValueInfo(int fieldNumber, string name)
    {
        var tensor = Message(1, [.. Varint(1, 7), .. Message(2, Message(1, Varint(1, 4)))]);
        return Message(fieldNumber, [.. Text(1, name), .. Message(2, tensor)]);
    }

    /// <summary>Encodes a length-delimited field.</summary>
    /// <param name="number">The field number.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The field.</returns>
    public static byte[] Message(int number, byte[] payload) => [.. Tag(number, 2), .. Length(payload.Length), .. payload];

    /// <summary>Encodes a string field.</summary>
    /// <param name="number">The field number.</param>
    /// <param name="value">The value.</param>
    /// <returns>The field.</returns>
    public static byte[] Text(int number, string value) => Message(number, Encoding.UTF8.GetBytes(value));

    /// <summary>Encodes a varint field.</summary>
    /// <param name="number">The field number.</param>
    /// <param name="value">The value (non-negative).</param>
    /// <returns>The field.</returns>
    public static byte[] Varint(int number, long value) => [.. Tag(number, 0), .. Length(value)];

    /// <summary>Creates the graph message of a model.</summary>
    /// <param name="spec">The variation.</param>
    /// <returns>The graph's bytes.</returns>
    private static byte[] CreateGraph(Spec spec)
    {
        var graph = new List<byte>();
        graph.AddRange(Node("/encoder/Cast", "Cast", ["input_ids"], ["/encoder/Cast_output_0"]));
        graph.AddRange(Node(spec.GatherName, spec.GatherOp, [spec.GatherFirstInput, "/encoder/bert/Constant_10_output_0"], ["/encoder/Gather_output_0"], axis: 1));
        if (spec.SecondGather)
        {
            graph.AddRange(Node(spec.GatherName, spec.GatherOp, ["input_ids", "/encoder/bert/Constant_10_output_0"], ["other_output"], axis: 1));
        }

        if (!spec.LastNodeIsGather)
        {
            graph.AddRange(Node("/encoder/CumSum", "CumSum", ["/encoder/Gather_output_0", "/encoder/Constant_7_output_0"], ["/encoder/CumSum_output_0"]));
            graph.AddRange(Node("/decoder/Cast", "Cast", ["/encoder/CumSum_output_0"], ["waveform"]));
        }

        if (spec.ExtraCastConsumer)
        {
            graph.AddRange(Node("/encoder/Other", "Neg", ["/encoder/Cast_output_0"], ["/encoder/Other_output_0"]));
        }

        graph.AddRange(Text(2, "fake_graph"));

        // Two initializers: TensorProto { dims = 1, data_type = 2, name = 8, raw_data = 9 }
        foreach (var name in new[] { "/encoder/bert/Constant_10_output_0", "/encoder/Constant_7_output_0" })
        {
            graph.AddRange(Message(5, [.. Varint(1, WeightBytes.Length), .. Varint(2, 3), .. Text(8, name), .. Message(9, WeightBytes)]));
        }

        graph.AddRange(ValueInfo(11, "input_ids"));
        if (spec.ExistingName is not null)
        {
            graph.AddRange(ValueInfo(11, spec.ExistingName));
        }

        graph.AddRange(ValueInfo(12, "waveform"));
        if (spec.CastIsGraphOutput)
        {
            graph.AddRange(ValueInfo(12, "/encoder/Cast_output_0"));
        }

        graph.AddRange(ValueInfo(13, "/encoder/Cast_output_0"));
        return [.. graph];
    }

    /// <summary>Encodes a field tag.</summary>
    /// <param name="number">The field number.</param>
    /// <param name="wireType">The wire type.</param>
    /// <returns>The tag bytes.</returns>
    private static byte[] Tag(int number, int wireType) => Length(((long)number << 3) | (uint)wireType);

    /// <summary>Encodes a non-negative value as a varint.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The varint bytes.</returns>
    private static byte[] Length(long value)
    {
        var bytes = new List<byte>();
        while (value >= 0x80)
        {
            bytes.Add((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);
        return [.. bytes];
    }
}
