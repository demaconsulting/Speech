package ModelBundler_VendorFileTransforms {
    private import SoftwareItemMetadata::*;

    part def VendorFileTransforms {
        doc /* Holds the registry of file transformations a bundle can apply to an upstream vendor file and the one
             * transformation it knows, kokoro-duration-cap: a wire-level rewrite of the pinned onnx-community Kokoro
             * int8 graph (the minimal protobuf reader and writer in OnnxProtobuf copies every field it does not change
             * byte for byte) that adds the int64 graph input max_duration, a Min node that clamps the predicted token
             * durations before the node /encoder/Gather, the int64 graph output duration (an Identity of the gather
             * output) and a metadata note stating the modification. The weights and every other node stay the
             * upstream bytes. The rewrite fails with a specific message unless the input has exactly the expected
             * shape (one graph, ascending fields, the gather node with its input and output, no other consumer of
             * the clamped tensor, no taken names), and is deterministic, so a bundle re-derives the shipped file from
             * the pinned upstream file and proves the derived pin. Without the note it reproduces, byte for byte,
             * the graph an independent Python onnx implementation wrote. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/ModelBundler/VendorFileTransforms.cs", "tools/ModelBundler/OnnxProtobuf.cs");
            testFiles = (
                "test/DemaConsulting.Speech.ModelBundler.Tests/VendorFileTransformsTests.cs",
                "test/DemaConsulting.Speech.ModelBundler.Tests/OnnxProtobufTests.cs"
            );
        }
    }
}
