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
///     proves that the engine fed nothing extra. A third variant, <see cref="BuildBurstUnlessCapped"/>, models a word
///     whose final span ends in a noise burst: its waveform is noise unless a ceiling of the fed <c>max_duration</c> is
///     binding, so the end-to-end flow of the two passes can be proven without the real model.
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

        return Model(graph);
    }

    /// <summary>
    ///     The length, in samples, of the waveform of the burst variant: 200 ms at 24 kHz, longer than the 150 ms window
    ///     that the tail detector measures.
    /// </summary>
    public const int BurstGraphSamples = 4800;

    /// <summary>
    ///     The smallest ceiling, in frames, that the burst variant treats as non-binding: a ceiling vector with a value
    ///     below it makes the waveform quiet.
    /// </summary>
    public const int BurstGraphBindingBelow = 100;

    /// <summary>
    ///     Builds the model bytes of a graph that behaves like the real modified graph on a word with a noise burst: it
    ///     has the <c>max_duration</c> input and the <c>duration</c> output, and its <c>waveform</c> is a burst of noise
    ///     (the samples alternate between +0.3 and -0.3) unless some value of <c>max_duration</c> is below
    ///     <see cref="BurstGraphBindingBelow"/>, when it is a quiet low tone (0.3 times a sine of 200 Hz); both are
    ///     <see cref="BurstGraphSamples"/> long.
    /// </summary>
    /// <returns>The serialized <c>ModelProto</c>, ready for <c>new InferenceSession(bytes)</c>.</returns>
    public static byte[] BuildBurstUnlessCapped()
    {
        var noise = new float[BurstGraphSamples];
        var quiet = new float[BurstGraphSamples];
        for (var i = 0; i < BurstGraphSamples; i++)
        {
            noise[i] = i % 2 == 0 ? 0.3f : -0.3f;
            quiet[i] = 0.3f * (float)Math.Sin(2 * Math.PI * 200 * i / 24000);
        }

        var graph = new List<byte>();

        // waveform = Where(Less(ReduceMin(Cast(max_duration)), threshold), quiet, noise)
        Append(graph, 1, Node("Cast", ["max_duration"], "max_duration_float", Attribute("to", FloatType)));
        Append(graph, 1, Node("ReduceMin", ["max_duration_float"], "smallest_ceiling", Attribute("keepdims", 0)));
        Append(graph, 1, Node("Less", ["smallest_ceiling", "binding_below"], "binds"));
        Append(graph, 1, Node("Where", ["binds", "quiet", "noise"], "waveform"));
        Append(graph, 1, Node("Identity", ["max_duration"], "duration"));
        Append(graph, 2, Text("fake_kokoro_burst"));

        // GraphProto.initializer (field 5)
        Append(graph, 5, FloatTensor("binding_below", [BurstGraphBindingBelow]));
        Append(graph, 5, FloatTensor("quiet", quiet, BurstGraphSamples));
        Append(graph, 5, FloatTensor("noise", noise, BurstGraphSamples));
        Append(graph, 11, ValueInfo("input_ids", Int64Type, 1, "sequence_length"));
        Append(graph, 11, ValueInfo("style", FloatType, 1, 256));
        Append(graph, 11, ValueInfo("speed", FloatType, 1));
        Append(graph, 11, ValueInfo("max_duration", Int64Type, 1, "sequence_length"));
        Append(graph, 12, ValueInfo("waveform", FloatType, BurstGraphSamples));
        Append(graph, 12, ValueInfo("duration", Int64Type, 1, "sequence_length"));
        return Model(graph);
    }

    /// <summary>Serializes a <c>ModelProto</c> (IR version 8, operator set 13) around a serialized graph.</summary>
    private static byte[] Model(List<byte> graph)
    {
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
    private static byte[] Node(string opType, string input, string output, params byte[][] attributes) =>
        Node(opType, [input], output, attributes);

    /// <summary>Serializes a <c>NodeProto</c> with several inputs, one output and optional attributes.</summary>
    private static byte[] Node(string opType, string[] inputs, string output, params byte[][] attributes)
    {
        var node = new List<byte>();
        foreach (var input in inputs)
        {
            Append(node, 1, Text(input));
        }

        Append(node, 2, Text(output));
        Append(node, 3, Text($"{opType}_{output}"));
        Append(node, 4, Text(opType));
        foreach (var attribute in attributes)
        {
            Append(node, 5, attribute);
        }

        return node.ToArray();
    }

    /// <summary>
    ///     Serializes a <c>TensorProto</c> of type float: a scalar when <paramref name="dimension"/> is not given, else
    ///     one-dimensional.
    /// </summary>
    private static byte[] FloatTensor(string name, float[] values, int? dimension = null)
    {
        var tensor = new List<byte>();

        // dims (field 1), data_type (field 2), float_data (field 4, packed), name (field 8)
        if (dimension is { } size)
        {
            tensor.AddRange(Varint((1 << 3) | 0));
            tensor.AddRange(Varint(size));
        }

        tensor.AddRange(Varint((2 << 3) | 0));
        tensor.AddRange(Varint(FloatType));
        Append(tensor, 4, values.SelectMany(value => BitConverter.GetBytes(value)).ToArray());
        Append(tensor, 8, Text(name));
        return tensor.ToArray();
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
