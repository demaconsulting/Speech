using System.Security.Cryptography;
using DemaConsulting.Speech.ModelBundler.Tests.Fakes;
using DemaConsulting.Speech.Onnx.Kokoro.ModelManagementSubsystem;

namespace DemaConsulting.Speech.ModelBundler.Tests;

/// <summary>
///     Unit tests for <see cref="VendorFileTransforms"/>: the <c>kokoro-duration-cap</c> rewrite of a small synthetic
///     graph (placement, rewiring, appended input, output and node, byte-identical untouched fields, determinism and
///     every precondition failure), and, when the upstream file is available, the real-file reproduction.
/// </summary>
public sealed class VendorFileTransformsTests
{
    /// <summary>The SHA-256 of the upstream onnx-community <c>onnx/model_quantized.onnx</c>.</summary>
    private const string UpstreamSha256 = "fbae9257e1e05ffc727e951ef9b9c98418e6d79f1c9b6b13bd59f5c9028a1478";

    /// <summary>
    ///     The SHA-256 of the same graph edit without the metadata note, as the Python <c>onnx</c> 1.22.0 serializer wrote
    ///     it in the spike (92,361,329 bytes): proof that the wire-level rewrite equals an independent implementation.
    /// </summary>
    private const string SpikeSha256 = "24702df8fa4b67235cd16abe38380e2ba213779dd2576b883d6e42b167d54784";

    /// <summary>The environment variable that names the upstream graph file for the real-file tests.</summary>
    private const string UpstreamModelVariable = "SPEECH_KOKORO_UPSTREAM_MODEL";

    /// <summary>The graph node names of the rewritten synthetic model, in order.</summary>
    private static readonly string[] ExpectedNodeNames =
        ["/encoder/Cast", "max_duration_min", "/encoder/Gather", "/encoder/CumSum", "/decoder/Cast", "duration_out"];

    /// <summary>Validates that the Min node is inserted immediately before the gather node, which reads its output.</summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_ExpectedGraph_InsertsMinBeforeRewiredGather()
    {
        // Arrange / Act: rewrite the synthetic graph
        var nodes = ReadNodes(Rewrite(FakeOnnxGraph.Create()));

        // Assert: the node order, the new Min node and the rewired gather input
        Assert.Equal(ExpectedNodeNames, nodes.Select(node => node.Name));
        var min = nodes[1];
        Assert.Equal("Min", min.Op);
        Assert.Equal(["/encoder/Cast_output_0", "max_duration"], min.Inputs);
        Assert.Equal(["max_dur_out"], min.Outputs);
        var gather = nodes[2];
        Assert.Equal("Gather", gather.Op);
        Assert.Equal(["max_dur_out", "/encoder/bert/Constant_10_output_0"], gather.Inputs);
        Assert.Equal(["/encoder/Gather_output_0"], gather.Outputs);
    }

    /// <summary>Validates that an Identity node that exposes the gather output as <c>duration</c> is appended last.</summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_ExpectedGraph_AppendsIdentityDurationNode()
    {
        // Arrange / Act: rewrite the synthetic graph
        var nodes = ReadNodes(Rewrite(FakeOnnxGraph.Create()));

        // Assert: the last node is the Identity of the gather output
        var identity = nodes[^1];
        Assert.Equal("duration_out", identity.Name);
        Assert.Equal("Identity", identity.Op);
        Assert.Equal(["/encoder/Gather_output_0"], identity.Inputs);
        Assert.Equal(["duration"], identity.Outputs);
    }

    /// <summary>Validates that the Identity node still comes after the gather node when the gather node is the last node.</summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_GatherIsLastNode_KeepsMinGatherIdentityOrder()
    {
        // Arrange / Act: rewrite a graph that ends with the gather node
        var nodes = ReadNodes(Rewrite(FakeOnnxGraph.Create(new FakeOnnxGraph.Spec(LastNodeIsGather: true))));

        // Assert: Cast, Min, Gather, Identity
        Assert.Equal(["/encoder/Cast", "max_duration_min", "/encoder/Gather", "duration_out"], nodes.Select(node => node.Name));
    }

    /// <summary>Validates the new graph input (int64 <c>[1, sequence_length]</c>) and output (int64 <c>[sequence_length]</c>).</summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_ExpectedGraph_AppendsInt64InputAndOutput()
    {
        // Arrange: the expected encoding of both value infos (INT64 = 7, symbolic dimension 'sequence_length')
        var sequenceLength = FakeOnnxGraph.Message(1, FakeOnnxGraph.Text(2, "sequence_length"));
        var inputShape = FakeOnnxGraph.Message(2, [.. FakeOnnxGraph.Message(1, FakeOnnxGraph.Varint(1, 1)), .. sequenceLength]);
        var expectedInput = FakeOnnxGraph.Message(
            11,
            [.. FakeOnnxGraph.Text(1, "max_duration"), .. FakeOnnxGraph.Message(2, FakeOnnxGraph.Message(1, [.. FakeOnnxGraph.Varint(1, 7), .. inputShape]))]);
        var outputShape = FakeOnnxGraph.Message(2, sequenceLength);
        var expectedOutput = FakeOnnxGraph.Message(
            12,
            [.. FakeOnnxGraph.Text(1, "duration"), .. FakeOnnxGraph.Message(2, FakeOnnxGraph.Message(1, [.. FakeOnnxGraph.Varint(1, 7), .. outputShape]))]);

        // Act: rewrite the synthetic graph and read its graph fields
        var graph = ReadGraph(Rewrite(FakeOnnxGraph.Create()));
        var inputs = graph.Fields.Where(field => field.Number == 11).Select(field => OnnxProtobuf.GetRaw(graph.Bytes, field).ToArray()).ToList();
        var outputs = graph.Fields.Where(field => field.Number == 12).Select(field => OnnxProtobuf.GetRaw(graph.Bytes, field).ToArray()).ToList();

        // Assert: the new input and output follow the existing ones, with exactly the expected encoding
        Assert.Equal(2, inputs.Count);
        Assert.Equal(expectedInput, inputs[1]);
        Assert.Equal(2, outputs.Count);
        Assert.Equal(expectedOutput, outputs[1]);
    }

    /// <summary>
    ///     Validates that every field the transformation does not change (the weights, the other nodes, the name, the
    ///     value infos and the model's own fields) is copied byte for byte and in order.
    /// </summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_ExpectedGraph_CopiesUntouchedFieldsByteForByte()
    {
        // Arrange / Act: rewrite the synthetic graph
        var original = FakeOnnxGraph.Create();
        var rewritten = Rewrite(original);
        var before = ReadGraph(original);
        var after = ReadGraph(rewritten);

        // Assert: name (2), initializers (5) and value infos (13) are identical; the weights are in the output
        foreach (var number in new[] { 2, 5, 13 })
        {
            Assert.Equal(RawFields(before, number), RawFields(after, number));
        }

        Assert.Contains(RawFields(after, 5), field => field.AsSpan().IndexOf(FakeOnnxGraph.WeightBytes) >= 0);

        // Assert: the nodes other than the rewired gather node are identical, and so is the first input of nothing else
        var untouched = new[] { "/encoder/Cast", "/encoder/CumSum", "/decoder/Cast" };
        var beforeNodes = NodeFields(before);
        var afterNodes = NodeFields(after);
        foreach (var name in untouched)
        {
            Assert.Equal(beforeNodes[name], afterNodes[name]);
        }

        // Assert: the model's other fields (ir_version, producer, operator set import) are identical
        var beforeTop = OnnxProtobuf.ReadFields(original).Where(field => field.Number != 7).Select(field => OnnxProtobuf.GetRaw(original, field).ToArray());
        var afterTop = OnnxProtobuf.ReadFields(rewritten).Where(field => field.Number != 7).Select(field => OnnxProtobuf.GetRaw(rewritten, field).ToArray());
        Assert.Equal(beforeTop, afterTop);
    }

    /// <summary>Validates that the gather node differs from the original only in its first input.</summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_ExpectedGraph_ChangesOnlyTheGatherFirstInput()
    {
        // Arrange: the original gather node and the expected node with its first input replaced
        var original = FakeOnnxGraph.Create();
        var expected = FakeOnnxGraph.Node(
            "/encoder/Gather",
            "Gather",
            ["max_dur_out", "/encoder/bert/Constant_10_output_0"],
            ["/encoder/Gather_output_0"],
            axis: 1);

        // Act: rewrite and read the gather node field
        var afterNodes = NodeFields(ReadGraph(Rewrite(original)));

        // Assert: the rewired node has exactly the expected bytes (attribute kept)
        Assert.Equal(expected, afterNodes["/encoder/Gather"]);
    }

    /// <summary>Validates that the metadata note is appended as the last model field, and omitted when not requested.</summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_Notice_IsAppendedAsLastMetadataEntry()
    {
        // Arrange / Act: rewrite with and without a notice
        var original = FakeOnnxGraph.Create();
        var without = Rewrite(original);
        var with = Rewrite(original, "A modification note.");

        // Assert: no metadata field without a notice
        Assert.DoesNotContain(OnnxProtobuf.ReadFields(without), field => field.Number == 14);

        // Assert: with a notice the last model field is metadata_props { key, value }
        var last = OnnxProtobuf.ReadFields(with)[^1];
        Assert.Equal(14, last.Number);
        Assert.Equal(
            [.. FakeOnnxGraph.Text(1, "dema.speech.modification"), .. FakeOnnxGraph.Text(2, "A modification note.")],
            OnnxProtobuf.GetPayload(with, last).ToArray());

        // Assert: apart from that last field the two results are identical
        Assert.Equal(without, with[..without.Length]);
    }

    /// <summary>Validates that the rewrite is deterministic.</summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_SameInputTwice_ProducesIdenticalBytes()
    {
        // Arrange / Act: rewrite the same input twice
        var original = FakeOnnxGraph.Create();

        // Assert: identical bytes
        Assert.Equal(Rewrite(original, "Note."), Rewrite(original, "Note."));
    }

    /// <summary>Validates that a model that is not the expected graph is rejected with a message naming the problem.</summary>
    /// <param name="variation">The name of the variation (for the test report).</param>
    /// <param name="expectedMessage">A fragment of the expected error message.</param>
    [Theory]
    [InlineData("NoGather", "exactly one node named")]
    [InlineData("TwoGathers", "found 2")]
    [InlineData("WrongOp", "must be a Gather")]
    [InlineData("WrongFirstInput", "must be a Gather")]
    [InlineData("ExtraConsumer", "exactly one consumer")]
    [InlineData("CastIsOutput", "not be a graph output")]
    [InlineData("ExistingMaxDuration", "'max_duration' already exists")]
    [InlineData("ExistingDuration", "'duration' already exists")]
    [InlineData("ExistingMinOutput", "'max_dur_out' already exists")]
    [InlineData("NoGraph", "exactly one graph")]
    [InlineData("TwoGraphs", "exactly one graph")]
    [InlineData("OutOfOrder", "ascending")]
    [InlineData("UnknownTopField", "above 14")]
    public void VendorFileTransforms_RewriteKokoroDurationCap_UnexpectedGraph_ThrowsInvalidDataException(string variation, string expectedMessage)
    {
        // Arrange: a model that breaks exactly one precondition
        var model = FakeOnnxGraph.Create(variation switch
        {
            "NoGather" => new FakeOnnxGraph.Spec(GatherName: "/encoder/Other"),
            "TwoGathers" => new FakeOnnxGraph.Spec(SecondGather: true),
            "WrongOp" => new FakeOnnxGraph.Spec(GatherOp: "Squeeze"),
            "WrongFirstInput" => new FakeOnnxGraph.Spec(GatherFirstInput: "input_ids"),
            "ExtraConsumer" => new FakeOnnxGraph.Spec(ExtraCastConsumer: true),
            "CastIsOutput" => new FakeOnnxGraph.Spec(CastIsGraphOutput: true),
            "ExistingMaxDuration" => new FakeOnnxGraph.Spec(ExistingName: "max_duration"),
            "ExistingDuration" => new FakeOnnxGraph.Spec(ExistingName: "duration"),
            "ExistingMinOutput" => new FakeOnnxGraph.Spec(ExistingName: "max_dur_out"),
            "NoGraph" => new FakeOnnxGraph.Spec(GraphCount: 0),
            "TwoGraphs" => new FakeOnnxGraph.Spec(GraphCount: 2),
            "OutOfOrder" => new FakeOnnxGraph.Spec(OutOfOrder: true),
            "UnknownTopField" => new FakeOnnxGraph.Spec(ExtraModelField: 15),
            _ => throw new ArgumentOutOfRangeException(nameof(variation)),
        });

        // Act / Assert: the rewrite fails with a specific message
        var exception = Assert.Throws<InvalidDataException>(() => Rewrite(model));
        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);
        Assert.Contains("kokoro-duration-cap", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Validates that a model that already carries the modification note is rejected when a note is requested.</summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_ExistingNotice_ThrowsOnlyWhenNoticeRequested()
    {
        // Arrange: a model that already has the metadata entry
        var model = FakeOnnxGraph.Create(new FakeOnnxGraph.Spec(ExistingNotice: true));

        // Act / Assert: requesting the note fails, not requesting it succeeds
        var exception = Assert.Throws<InvalidDataException>(() => Rewrite(model, "Note."));
        Assert.Contains("already has the metadata entry", exception.Message, StringComparison.Ordinal);
        Assert.NotEmpty(Rewrite(model));
    }

    /// <summary>Validates that damaged bytes are rejected as invalid data rather than rewritten.</summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_TruncatedModel_ThrowsInvalidDataException()
    {
        // Arrange: a model cut in the middle of the graph
        var model = FakeOnnxGraph.Create();

        // Act / Assert: the length of the graph runs past the data
        Assert.Throws<InvalidDataException>(() => Rewrite(model[..^40]));
    }

    /// <summary>Validates that the registry knows the Kokoro transformation and nothing else.</summary>
    [Fact]
    public void VendorFileTransforms_IsKnown_KokoroDurationCap_ReturnsTrueOnlyForRegisteredIds()
    {
        // Act / Assert: the registered id is known; an unknown id is not
        Assert.True(VendorFileTransforms.IsKnown("kokoro-duration-cap"));
        Assert.False(VendorFileTransforms.IsKnown("unknown"));
    }

    /// <summary>Validates that the registry applies the transformation to files, naming the upstream SHA-256 in the note.</summary>
    [Fact]
    public void VendorFileTransforms_Apply_KokoroDurationCap_WritesDerivedFileWithNotice()
    {
        // Arrange: an upstream file on disk
        using var directory = new TemporaryDirectory();
        var input = directory.Combine("upstream.onnx");
        var output = directory.Combine("derived.onnx");
        var model = FakeOnnxGraph.Create();
        File.WriteAllBytes(input, model);

        // Act: apply by id
        VendorFileTransforms.Apply("kokoro-duration-cap", input, output, UpstreamSha256);

        // Assert: the file equals the in-memory rewrite with the notice that names the upstream SHA-256
        var notice = VendorFileTransforms.CreateKokoroModificationNotice(UpstreamSha256);
        Assert.Equal(Rewrite(model, notice), File.ReadAllBytes(output));
        Assert.Contains(UpstreamSha256, notice, StringComparison.Ordinal);
        Assert.Contains("weights unchanged", notice, StringComparison.Ordinal);
        Assert.Contains("Kokoro-82M-v1.0-ONNX", notice, StringComparison.Ordinal);
    }

    /// <summary>Validates that an unknown transformation id is rejected.</summary>
    [Fact]
    public void VendorFileTransforms_Apply_UnknownId_ThrowsArgumentException()
    {
        // Arrange / Act / Assert: no such transformation
        Assert.Throws<ArgumentException>(() => VendorFileTransforms.Apply("unknown", "in", "out", UpstreamSha256));
    }

    /// <summary>
    ///     Validates, against the real upstream graph when it is available, that the wire-level rewrite without the
    ///     metadata note is byte-identical to the Python <c>onnx</c> 1.22.0 result of the spike.
    /// </summary>
    [Fact]
    public void VendorFileTransforms_RewriteKokoroDurationCap_RealUpstreamWithoutNotice_ReproducesTheSpikeGraph()
    {
        // Arrange: the pinned upstream graph, or skip
        var upstream = FindUpstreamModel();
        var input = File.ReadAllBytes(upstream);

        // Act: rewrite without the notice into memory-backed segments and hash them
        var rewritten = VendorFileTransforms.RewriteKokoroDurationCap(input, modificationNotice: null).ToArray();

        // Assert: the same bytes the independent Python implementation wrote
        Assert.Equal(92_361_329, rewritten.Length);
        Assert.Equal(SpikeSha256, Convert.ToHexStringLower(SHA256.HashData(rewritten)));
    }

    /// <summary>
    ///     Validates, against the real upstream graph when it is available, that the shipped derivation (with the note)
    ///     equals the derived pin the Kokoro package compiles in.
    /// </summary>
    [Fact]
    public void VendorFileTransforms_Apply_RealUpstream_ProducesTheCompiledDerivedPin()
    {
        // Arrange: the pinned upstream graph, or skip
        var upstream = FindUpstreamModel();
        using var directory = new TemporaryDirectory();
        var output = directory.Combine("model_quantized.onnx");

        // Act: derive it
        VendorFileTransforms.Apply("kokoro-duration-cap", upstream, output, UpstreamSha256);

        // Assert: the compiled derived pin
        var derivedPin = Assert.Single(OnnxKokoroEnglishSynthesisModel.Bundles).Contents.Files
            .Single(file => file.RelativeInstallPath == "onnx/model_quantized.onnx").Sha256Checksum;
        using var stream = File.OpenRead(output);
        Assert.Equal(derivedPin, Convert.ToHexStringLower(SHA256.HashData(stream)));
    }

    /// <summary>Rewrites a model into one array.</summary>
    /// <param name="model">The model bytes.</param>
    /// <param name="notice">The modification note, or <see langword="null"/>.</param>
    /// <returns>The rewritten model.</returns>
    private static byte[] Rewrite(byte[] model, string? notice = null) =>
        VendorFileTransforms.RewriteKokoroDurationCap(model, notice).ToArray();

    /// <summary>Finds the pinned upstream graph, or skips the test.</summary>
    /// <returns>The path of a file whose SHA-256 is the upstream pin.</returns>
    private static string FindUpstreamModel()
    {
        // The environment variable first, then the installed model (which is the upstream file for a b1 installation)
        var candidates = new[]
        {
            Environment.GetEnvironmentVariable(UpstreamModelVariable),
            Path.Join(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DemaConsulting.Speech",
                "Models",
                OnnxKokoroEnglishSynthesisModel.ModelId,
                "current",
                "onnx",
                "model_quantized.onnx"),
        };
        foreach (var candidate in candidates.Where(path => !string.IsNullOrEmpty(path) && File.Exists(path)))
        {
            using var stream = File.OpenRead(candidate!);
            if (Convert.ToHexStringLower(SHA256.HashData(stream)) == UpstreamSha256)
            {
                return candidate!;
            }
        }

        Assert.Skip($"The upstream Kokoro graph (SHA-256 {UpstreamSha256}) is not available; set {UpstreamModelVariable} or install a b1 model.");
        return string.Empty;
    }

    /// <summary>One decoded node.</summary>
    /// <param name="Name">The node name.</param>
    /// <param name="Op">The op type.</param>
    /// <param name="Inputs">The input names.</param>
    /// <param name="Outputs">The output names.</param>
    private sealed record NodeInfo(string Name, string Op, string[] Inputs, string[] Outputs);

    /// <summary>A graph's bytes and fields.</summary>
    /// <param name="Bytes">The graph message bytes.</param>
    /// <param name="Fields">The graph's fields.</param>
    private sealed record GraphInfo(byte[] Bytes, IReadOnlyList<ProtoField> Fields);

    /// <summary>Reads the graph of a model.</summary>
    /// <param name="model">The model bytes.</param>
    /// <returns>The graph's bytes and fields.</returns>
    private static GraphInfo ReadGraph(byte[] model)
    {
        var graphField = OnnxProtobuf.ReadFields(model).Single(field => field.Number == 7);
        var bytes = OnnxProtobuf.GetPayload(model, graphField).ToArray();
        return new GraphInfo(bytes, OnnxProtobuf.ReadFields(bytes));
    }

    /// <summary>Gets the raw bytes of every graph field with a number, in order.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="number">The field number.</param>
    /// <returns>The complete fields as stored.</returns>
    private static List<byte[]> RawFields(GraphInfo graph, int number) =>
        [.. graph.Fields.Where(field => field.Number == number).Select(field => OnnxProtobuf.GetRaw(graph.Bytes, field).ToArray())];

    /// <summary>Gets the raw bytes of every node field by node name.</summary>
    /// <param name="graph">The graph.</param>
    /// <returns>The complete <c>node</c> fields as stored, by node name.</returns>
    private static Dictionary<string, byte[]> NodeFields(GraphInfo graph) =>
        graph.Fields.Where(field => field.Number == 1).ToDictionary(
            field => Decode(graph.Bytes, field).Name,
            field => OnnxProtobuf.GetRaw(graph.Bytes, field).ToArray());

    /// <summary>Decodes every node of a model, in order.</summary>
    /// <param name="model">The model bytes.</param>
    /// <returns>The nodes.</returns>
    private static List<NodeInfo> ReadNodes(byte[] model)
    {
        var graph = ReadGraph(model);
        return [.. graph.Fields.Where(field => field.Number == 1).Select(field => Decode(graph.Bytes, field))];
    }

    /// <summary>Decodes one node field.</summary>
    /// <param name="graph">The graph bytes.</param>
    /// <param name="field">The node field.</param>
    /// <returns>The decoded node.</returns>
    private static NodeInfo Decode(byte[] graph, ProtoField field)
    {
        var node = OnnxProtobuf.GetPayload(graph, field);
        var parts = OnnxProtobuf.ReadFields(node);
        string Text(int number) => OnnxProtobuf.ReadString(node, parts.First(part => part.Number == number));
        string[] Texts(int number) => [.. parts.Where(part => part.Number == number).Select(part => OnnxProtobuf.ReadString(node, part))];
        return new NodeInfo(Text(3), Text(4), Texts(1), Texts(2));
    }
}
