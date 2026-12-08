namespace DemaConsulting.Speech.ModelBundler;

/// <summary>
///     The registry of file transformations a bundle can apply to an upstream vendor file, and the Kokoro
///     <c>kokoro-duration-cap</c> transformation (a wire-level rewrite of the pinned ONNX graph).
/// </summary>
/// <remarks>
///     <para>
///     A transformation is a pure, deterministic function of the upstream bytes (and the upstream SHA-256 it is told),
///     so anyone can re-derive the shipped file from the pinned upstream file and prove the pinned result.
///     </para>
///     <para>
///     <b>kokoro-duration-cap</b> turns the onnx-community <c>onnx/model_quantized.onnx</c> graph into a graph with
///     one more input and one more output and no other change: (1) a new graph input <c>max_duration</c> (int64,
///     <c>[1, sequence_length]</c>); (2) a <c>Min</c> node <c>max_duration_min</c> that clamps
///     <c>/encoder/Cast_output_0</c> (the predicted duration per token, in frames) by <c>max_duration</c> into
///     <c>max_dur_out</c>, inserted immediately before the node <c>/encoder/Gather</c>, whose first input becomes
///     <c>max_dur_out</c>; (3) an <c>Identity</c> node <c>duration_out</c> appended to the graph that exposes
///     <c>/encoder/Gather_output_0</c> as the new graph output <c>duration</c> (int64, <c>[sequence_length]</c>); and
///     (4) optionally a <c>metadata_props</c> entry that states the modification (Apache-2.0 section 4(b)). A
///     <c>max_duration</c> that never binds leaves every value, and so the waveform, bit-identical.
///     </para>
///     <para>
///     The rewrite copies every field it does not change byte for byte (the weights are never re-encoded) and fails
///     with a specific message when the input is not the expected graph: another number of graphs, fields out of
///     order, a missing or duplicated node, an input that has another consumer, or a name that is already taken.
///     Stateless and thread-safe.
///     </para>
/// </remarks>
internal static class VendorFileTransforms
{
    /// <summary>The id of the Kokoro duration-cap transformation.</summary>
    internal const string KokoroDurationCap = "kokoro-duration-cap";

    /// <summary>The metadata key the Kokoro transformation writes the modification statement under.</summary>
    internal const string KokoroModificationKey = "dema.speech.modification";

    /// <summary>The name of the new graph input.</summary>
    internal const string MaxDurationInput = "max_duration";

    /// <summary>The name of the new graph output.</summary>
    internal const string DurationOutput = "duration";

    /// <summary>The name of the tensor the duration predictor produces before the node the transformation precedes.</summary>
    private const string CastOutputName = "/encoder/Cast_output_0";

    /// <summary>The name of the tensor the new <c>Min</c> node produces.</summary>
    private const string MinOutputName = "max_dur_out";

    /// <summary>The name of the node the new <c>Min</c> node is inserted before.</summary>
    private const string GatherNodeName = "/encoder/Gather";

    /// <summary>The output of the <see cref="GatherNodeName"/> node, exposed as the <c>duration</c> output.</summary>
    private const string GatherOutputName = "/encoder/Gather_output_0";

    /// <summary>The name of the new <c>Min</c> node.</summary>
    private const string MinNodeName = "max_duration_min";

    /// <summary>The name of the new <c>Identity</c> node.</summary>
    private const string IdentityNodeName = "duration_out";

    /// <summary>The ONNX tensor element type <c>INT64</c>.</summary>
    private const long Int64ElementType = 7;

    /// <summary>The dimension parameter name of the token axis.</summary>
    private const string SequenceLengthDimension = "sequence_length";

    /// <summary>The <c>ModelProto</c> field numbers used (graph and metadata_props).</summary>
    private const int ModelGraph = 7;

    /// <summary>The <c>ModelProto</c> field number of <c>metadata_props</c>.</summary>
    private const int ModelMetadataProps = 14;

    /// <summary>The <c>GraphProto</c> field number of <c>node</c>.</summary>
    private const int GraphNode = 1;

    /// <summary>The <c>GraphProto</c> field number of <c>initializer</c>.</summary>
    private const int GraphInitializer = 5;

    /// <summary>The <c>GraphProto</c> field number of <c>input</c>.</summary>
    private const int GraphInput = 11;

    /// <summary>The <c>GraphProto</c> field number of <c>output</c>.</summary>
    private const int GraphOutput = 12;

    /// <summary>The <c>NodeProto</c> field number of <c>input</c>.</summary>
    private const int NodeInput = 1;

    /// <summary>The <c>NodeProto</c> field number of <c>output</c>.</summary>
    private const int NodeOutput = 2;

    /// <summary>The <c>NodeProto</c> field number of <c>name</c>.</summary>
    private const int NodeName = 3;

    /// <summary>The <c>NodeProto</c> field number of <c>op_type</c>.</summary>
    private const int NodeOpType = 4;

    /// <summary>The <c>TensorProto</c> field number of <c>name</c> (an initializer's name).</summary>
    private const int TensorName = 8;

    /// <summary>The <c>ValueInfoProto</c> field number of <c>name</c> (a graph input's or output's name).</summary>
    private const int ValueInfoName = 1;

    /// <summary>The largest <c>ModelProto</c> field number a rewritten model may already hold (<c>metadata_props</c>).</summary>
    private const int LastKnownModelField = ModelMetadataProps;

    /// <summary>The transformations by id.</summary>
    private static readonly IReadOnlyDictionary<string, Action<string, string, string>> Registry =
        new Dictionary<string, Action<string, string, string>>(StringComparer.Ordinal)
        {
            [KokoroDurationCap] = (input, output, upstreamSha256) =>
                ApplyKokoroDurationCap(input, output, CreateKokoroModificationNotice(upstreamSha256)),
        };

    /// <summary>Gets whether a transformation id is known.</summary>
    /// <param name="id">The transformation id.</param>
    /// <returns><see langword="true"/> when the registry holds the id.</returns>
    public static bool IsKnown(string id) => Registry.ContainsKey(id);

    /// <summary>
    ///     Applies a transformation: reads the upstream file and writes the derived file.
    /// </summary>
    /// <param name="id">The transformation id (must be known).</param>
    /// <param name="inputPath">The verified upstream file.</param>
    /// <param name="outputPath">The derived file to write (replaced when it exists).</param>
    /// <param name="upstreamSha256">The lowercase SHA-256 of the upstream file, which the file's modification notice names.</param>
    /// <exception cref="ArgumentException">Thrown when the id is unknown.</exception>
    /// <exception cref="InvalidDataException">Thrown when the upstream file is not the graph the transformation expects.</exception>
    public static void Apply(string id, string inputPath, string outputPath, string upstreamSha256)
    {
        ArgumentException.ThrowIfNullOrEmpty(inputPath);
        ArgumentException.ThrowIfNullOrEmpty(outputPath);
        ArgumentException.ThrowIfNullOrEmpty(upstreamSha256);
        if (!Registry.TryGetValue(id, out var transform))
        {
            throw new ArgumentException($"The file transformation '{id}' is not known.", nameof(id));
        }

        transform(inputPath, outputPath, upstreamSha256);
    }

    /// <summary>
    ///     Creates the modification statement the Kokoro transformation stores in the graph's <c>metadata_props</c>.
    /// </summary>
    /// <param name="upstreamSha256">The lowercase SHA-256 of the upstream graph.</param>
    /// <returns>The one-line statement.</returns>
    public static string CreateKokoroModificationNotice(string upstreamSha256) =>
        "Modified by DEMA Consulting for DemaConsulting.Speech: derived from onnx-community/Kokoro-82M-v1.0-ONNX "
        + $"onnx/model_quantized.onnx (SHA-256 {upstreamSha256}): added input {MaxDurationInput} and output {DurationOutput}; "
        + "weights unchanged.";

    /// <summary>
    ///     Reads an upstream Kokoro graph file and writes the duration-cap graph file.
    /// </summary>
    /// <param name="inputPath">The upstream graph file.</param>
    /// <param name="outputPath">The file to write.</param>
    /// <param name="modificationNotice">The <c>metadata_props</c> statement, or <see langword="null"/> for none.</param>
    /// <exception cref="InvalidDataException">Thrown when the input is not the expected graph.</exception>
    internal static void ApplyKokoroDurationCap(string inputPath, string outputPath, string? modificationNotice)
    {
        var input = File.ReadAllBytes(inputPath);
        var rewritten = RewriteKokoroDurationCap(input, modificationNotice);
        using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024);
        rewritten.WriteTo(output);
    }

    /// <summary>
    ///     Rewrites a serialized ONNX <c>ModelProto</c> with the duration-cap changes (see the type remarks).
    /// </summary>
    /// <param name="model">The upstream model bytes; must stay unchanged until the result is written.</param>
    /// <param name="modificationNotice">The <c>metadata_props</c> statement to append, or <see langword="null"/> for none.</param>
    /// <returns>The rewritten model, referencing <paramref name="model"/> for every untouched field.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the model is not the expected graph: it does not hold exactly one graph, fields are not in
    ///     ascending order, the <c>/encoder/Gather</c> node or its inputs and output are not exactly as expected,
    ///     <c>/encoder/Cast_output_0</c> has another consumer, or a name the transformation adds already exists.
    /// </exception>
    internal static ProtoSegments RewriteKokoroDurationCap(ReadOnlyMemory<byte> model, string? modificationNotice)
    {
        // The model: one graph, fields in ascending order, so that appending metadata_props keeps the canonical order
        var top = OnnxProtobuf.ReadFields(model);
        RequireAscending(top, "the model");
        var graphFields = top.Where(field => field.Number == ModelGraph).ToList();
        if (graphFields.Count != 1 || graphFields[0].WireType != OnnxProtobuf.LengthDelimited)
        {
            throw new InvalidDataException($"{KokoroDurationCap}: the model must hold exactly one graph (field {ModelGraph}), found {graphFields.Count}.");
        }

        if (top.Any(field => field.Number > LastKnownModelField))
        {
            throw new InvalidDataException(
                $"{KokoroDurationCap}: the model has a field above {LastKnownModelField} (metadata_props), which this transformation does not know.");
        }

        if (modificationNotice is not null)
        {
            RequireNoExistingNotice(model, top);
        }

        // The graph: ascending fields, with the node, input and output groups present
        var graphField = graphFields[0];
        var graph = OnnxProtobuf.GetPayload(model, graphField);
        var fields = OnnxProtobuf.ReadFields(graph);
        RequireAscending(fields, "the graph");
        var nodeFields = fields.Where(field => field.Number == GraphNode).ToList();
        var lastInput = fields.LastOrDefault(field => field.Number == GraphInput);
        var lastOutput = fields.LastOrDefault(field => field.Number == GraphOutput);
        if (nodeFields.Count == 0 || lastInput.Number == 0 || lastOutput.Number == 0)
        {
            throw new InvalidDataException($"{KokoroDurationCap}: the graph must hold nodes, inputs and outputs.");
        }

        // Find the node to precede and prove the names the transformation relies on or adds
        var gatherField = FindGatherNode(graph, fields, nodeFields);
        var gather = OnnxProtobuf.GetPayload(graph, gatherField);
        var firstInput = OnnxProtobuf.ReadFields(gather).First(field => field.Number == NodeInput);

        // Assemble the new graph, copying every other field as stored
        var newGraph = new ProtoSegments();
        var lastNode = nodeFields[^1];
        foreach (var field in fields)
        {
            if (field == gatherField)
            {
                newGraph.Add(ProtoSegments.Field(GraphNode, new ProtoSegments().Add(CreateMinNode())));
                newGraph.Add(ProtoSegments.Field(
                    GraphNode,
                    new ProtoSegments()
                        .Add(gather[..(firstInput.Start)])
                        .Add(OnnxProtobuf.EncodeString(NodeInput, MinOutputName))
                        .Add(gather[firstInput.End..])));
            }
            else
            {
                newGraph.Add(OnnxProtobuf.GetRaw(graph, field));
            }

            if (field == lastNode)
            {
                newGraph.Add(ProtoSegments.Field(GraphNode, new ProtoSegments().Add(CreateIdentityNode())));
            }

            if (field == lastInput)
            {
                newGraph.Add(ProtoSegments.Field(
                    GraphInput,
                    new ProtoSegments().Add(CreateValueInfo(MaxDurationInput, CreateDimValue(1), CreateDimParam(SequenceLengthDimension)))));
            }

            if (field == lastOutput)
            {
                newGraph.Add(ProtoSegments.Field(
                    GraphOutput,
                    new ProtoSegments().Add(CreateValueInfo(DurationOutput, CreateDimParam(SequenceLengthDimension)))));
            }
        }

        // The model: every field as stored, the graph replaced, the optional notice last
        var result = new ProtoSegments();
        foreach (var field in top)
        {
            result.Add(field == graphField ? ProtoSegments.Field(ModelGraph, newGraph) : new ProtoSegments().Add(OnnxProtobuf.GetRaw(model, field)));
        }

        if (modificationNotice is not null)
        {
            var entry = new ProtoSegments()
                .Add(OnnxProtobuf.EncodeString(1, KokoroModificationKey))
                .Add(OnnxProtobuf.EncodeString(2, modificationNotice));
            result.Add(ProtoSegments.Field(ModelMetadataProps, entry));
        }

        return result;
    }

    /// <summary>Requires the fields of a message to be in ascending field-number order (the canonical serialization).</summary>
    /// <param name="fields">The fields, in stored order.</param>
    /// <param name="owner">The message, for the error message.</param>
    /// <exception cref="InvalidDataException">Thrown when a field number is lower than the one before it.</exception>
    private static void RequireAscending(IReadOnlyList<ProtoField> fields, string owner)
    {
        for (var index = 1; index < fields.Count; index++)
        {
            if (fields[index].Number < fields[index - 1].Number)
            {
                throw new InvalidDataException(
                    $"{KokoroDurationCap}: the fields of {owner} are not in ascending order (field {fields[index].Number} follows {fields[index - 1].Number}).");
            }
        }
    }

    /// <summary>Requires that the model has no <c>metadata_props</c> entry under the modification key already.</summary>
    /// <param name="model">The model bytes.</param>
    /// <param name="top">The model's fields.</param>
    /// <exception cref="InvalidDataException">Thrown when the key already exists.</exception>
    private static void RequireNoExistingNotice(ReadOnlyMemory<byte> model, IReadOnlyList<ProtoField> top)
    {
        foreach (var field in top.Where(field => field.Number == ModelMetadataProps && field.WireType == OnnxProtobuf.LengthDelimited))
        {
            var entry = OnnxProtobuf.GetPayload(model, field);
            var key = OnnxProtobuf.ReadFields(entry).FirstOrDefault(candidate => candidate.Number == 1);
            if (key.Number != 0 && OnnxProtobuf.ReadString(entry, key) == KokoroModificationKey)
            {
                throw new InvalidDataException($"{KokoroDurationCap}: the model already has the metadata entry '{KokoroModificationKey}'.");
            }
        }
    }

    /// <summary>
    ///     Finds the <c>/encoder/Gather</c> node and proves the preconditions: its op, first input and output, that
    ///     nothing else reads the first input, and that none of the names the transformation adds exists yet.
    /// </summary>
    /// <param name="graph">The graph bytes.</param>
    /// <param name="fields">The graph's fields.</param>
    /// <param name="nodeFields">The graph's node fields.</param>
    /// <returns>The node's field.</returns>
    /// <exception cref="InvalidDataException">Thrown when a precondition fails.</exception>
    private static ProtoField FindGatherNode(ReadOnlyMemory<byte> graph, IReadOnlyList<ProtoField> fields, IReadOnlyList<ProtoField> nodeFields)
    {
        // Read every node's identity, inputs and outputs (initializer data is skipped, never parsed)
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var castConsumers = new List<string>();
        var candidates = new List<ProtoField>();
        foreach (var nodeField in nodeFields)
        {
            var node = OnnxProtobuf.GetPayload(graph, nodeField);
            var nodeParts = OnnxProtobuf.ReadFields(node);
            var name = ReadOptionalString(node, nodeParts, NodeName);
            taken.Add(name);
            taken.UnionWith(nodeParts.Where(part => part.Number == NodeOutput).Select(part => OnnxProtobuf.ReadString(node, part)));
            if (nodeParts.Any(part => part.Number == NodeInput && OnnxProtobuf.ReadString(node, part) == CastOutputName))
            {
                castConsumers.Add(name);
            }

            if (name == GatherNodeName)
            {
                candidates.Add(nodeField);
            }
        }

        var graphOutputNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in fields.Where(field => field.Number is GraphInput or GraphOutput or GraphInitializer))
        {
            var nameNumber = field.Number == GraphInitializer ? TensorName : ValueInfoName;
            var payload = OnnxProtobuf.GetPayload(graph, field);
            var fieldName = ReadOptionalString(payload, OnnxProtobuf.ReadFields(payload), nameNumber);
            taken.Add(fieldName);
            if (field.Number == GraphOutput)
            {
                graphOutputNames.Add(fieldName);
            }
        }

        // Exactly one Gather node with the expected op, first input and output
        if (candidates.Count != 1)
        {
            throw new InvalidDataException($"{KokoroDurationCap}: expected exactly one node named '{GatherNodeName}', found {candidates.Count}.");
        }

        var gather = OnnxProtobuf.GetPayload(graph, candidates[0]);
        var gatherParts = OnnxProtobuf.ReadFields(gather);
        var op = ReadOptionalString(gather, gatherParts, NodeOpType);
        var firstInput = gatherParts.FirstOrDefault(part => part.Number == NodeInput);
        var firstOutput = gatherParts.FirstOrDefault(part => part.Number == NodeOutput);
        if (op != "Gather"
            || firstInput.Number == 0
            || OnnxProtobuf.ReadString(gather, firstInput) != CastOutputName
            || firstOutput.Number == 0
            || OnnxProtobuf.ReadString(gather, firstOutput) != GatherOutputName)
        {
            throw new InvalidDataException(
                $"{KokoroDurationCap}: the node '{GatherNodeName}' must be a Gather of '{CastOutputName}' producing '{GatherOutputName}'.");
        }

        // The cast output must feed only this node (and no graph output), or clamping it would change another consumer
        if (castConsumers.Count != 1 || graphOutputNames.Contains(CastOutputName))
        {
            throw new InvalidDataException(
                $"{KokoroDurationCap}: '{CastOutputName}' must have exactly one consumer ('{GatherNodeName}') and not be a graph output, found {castConsumers.Count} consumer(s).");
        }

        // The names the transformation adds must be free
        var clash = new[] { MaxDurationInput, MinOutputName, DurationOutput, MinNodeName, IdentityNodeName }.FirstOrDefault(taken.Contains);
        if (clash is not null)
        {
            throw new InvalidDataException($"{KokoroDurationCap}: the name '{clash}' already exists in the graph.");
        }

        return candidates[0];
    }

    /// <summary>Reads the first string field with a number, or an empty string when absent.</summary>
    /// <param name="message">The message bytes.</param>
    /// <param name="fields">The message's fields.</param>
    /// <param name="number">The field number.</param>
    /// <returns>The string.</returns>
    private static string ReadOptionalString(ReadOnlyMemory<byte> message, IReadOnlyList<ProtoField> fields, int number)
    {
        var field = fields.FirstOrDefault(candidate => candidate.Number == number);
        return field.Number == 0 ? string.Empty : OnnxProtobuf.ReadString(message, field);
    }

    /// <summary>Encodes the new <c>Min</c> node: inputs, output, name and op type, in field order.</summary>
    /// <returns>The node's message bytes.</returns>
    private static byte[] CreateMinNode() =>
    [
        .. OnnxProtobuf.EncodeString(NodeInput, CastOutputName),
        .. OnnxProtobuf.EncodeString(NodeInput, MaxDurationInput),
        .. OnnxProtobuf.EncodeString(NodeOutput, MinOutputName),
        .. OnnxProtobuf.EncodeString(NodeName, MinNodeName),
        .. OnnxProtobuf.EncodeString(NodeOpType, "Min"),
    ];

    /// <summary>Encodes the new <c>Identity</c> node that exposes the gather output as <c>duration</c>.</summary>
    /// <returns>The node's message bytes.</returns>
    private static byte[] CreateIdentityNode() =>
    [
        .. OnnxProtobuf.EncodeString(NodeInput, GatherOutputName),
        .. OnnxProtobuf.EncodeString(NodeOutput, DurationOutput),
        .. OnnxProtobuf.EncodeString(NodeName, IdentityNodeName),
        .. OnnxProtobuf.EncodeString(NodeOpType, "Identity"),
    ];

    /// <summary>Encodes a fixed tensor dimension (<c>TensorShapeProto.Dimension.dim_value</c>).</summary>
    /// <param name="value">The size.</param>
    /// <returns>The complete <c>dim</c> field.</returns>
    private static byte[] CreateDimValue(long value) =>
        OnnxProtobuf.EncodeBytes(1, OnnxProtobuf.EncodeVarintField(1, value));

    /// <summary>Encodes a symbolic tensor dimension (<c>TensorShapeProto.Dimension.dim_param</c>).</summary>
    /// <param name="parameter">The dimension parameter name.</param>
    /// <returns>The complete <c>dim</c> field.</returns>
    private static byte[] CreateDimParam(string parameter) =>
        OnnxProtobuf.EncodeBytes(1, OnnxProtobuf.EncodeString(2, parameter));

    /// <summary>Encodes an int64 tensor <c>ValueInfoProto</c> with its dimensions.</summary>
    /// <param name="name">The input or output name.</param>
    /// <param name="dimensions">The encoded <c>dim</c> fields, in order.</param>
    /// <returns>The value info's message bytes.</returns>
    private static byte[] CreateValueInfo(string name, params byte[][] dimensions)
    {
        // TypeProto.tensor_type (1) = Tensor { elem_type (1), shape (2) = TensorShapeProto { dim (1)... } }
        var shape = OnnxProtobuf.EncodeBytes(2, [.. dimensions.SelectMany(dimension => dimension)]);
        var tensor = OnnxProtobuf.EncodeBytes(1, [.. OnnxProtobuf.EncodeVarintField(1, Int64ElementType), .. shape]);
        return [.. OnnxProtobuf.EncodeString(ValueInfoName, name), .. OnnxProtobuf.EncodeBytes(2, tensor)];
    }
}
