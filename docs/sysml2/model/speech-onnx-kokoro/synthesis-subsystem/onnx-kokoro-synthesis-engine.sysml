package SpeechOnnxKokoro_OnnxKokoroSynthesisEngine {
    private import SoftwareItemMetadata::*;
    private import SpeechOnnxKokoro_KokoroPhonemePipeline::*;
    private import SpeechOnnxKokoro_KokoroPhonemeVocabulary::*;

    part def OnnxKokoroSynthesisEngine {
        doc /* Real ISynthesisBackend and IAnnotatedSynthesisBackend implementation running Kokoro v1.0's bare ONNX
             * graph directly through ONNX Runtime, confining every synthesis inference interop call behind Speech's
             * public mockable seam. It gets its phoneme token ids from the KokoroPhonemePipeline unit (the plain
             * Generate call speaks default readings without normalization; GenerateAnnotated uses the annotations of
             * the English text analysis), runs the graph once per part of a long segment with the style row of each
             * part, and joins the audio. When the graph has the optional max_duration input (bundle b2) it runs each
             * part first with a non-binding ceiling and, only for a part of at most 32 tokens that ends in a sonorant
             * and whose audio ends in a noise burst (HasTailNoiseBurst), runs it again with the duration of the final
             * spoken sonorant token capped at 4 frames, so that the voices do not add a noise burst after a short line
             * (heard as a final t) while a line without a burst, such as the end of twenty, is untouched; a graph
             * without the input is fed the three old inputs. Constructed by OnnxKokoroEnglishSynthesisModel.CreateBackend. Also exposes a
             * static RunProbeInference method, sharing the engine's own input tensor name constants and a
             * vocabulary-verified in-vocabulary token id, used as OnnxExecutionProviderSelector's validateSession
             * probe to reject an accelerated execution provider that loads but cannot actually run this model's
             * graph. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech.Onnx.Kokoro/SynthesisSubsystem/OnnxKokoroSynthesisEngine.cs");
            testFiles = ("test/DemaConsulting.Speech.Onnx.Kokoro.Tests/SynthesisSubsystem/OnnxKokoroSynthesisEngineTests.cs");
            designFiles = ("docs/design/speech-onnx-kokoro/synthesis-subsystem/onnx-kokoro-synthesis-engine.md");
            verificationFiles = ("docs/verification/speech-onnx-kokoro/synthesis-subsystem/onnx-kokoro-synthesis-engine.md");
            requirementFiles = ("docs/reqstream/speech-onnx-kokoro/synthesis-subsystem/onnx-kokoro-synthesis-engine.yaml");
        }

        // Converts text to tokens with the phoneme pipeline and runs Kokoro in ONNX Runtime for backend
        // audio.
        dependency OnnxKokoroSynthesisEngine to KokoroPhonemePipeline;
        dependency OnnxKokoroSynthesisEngine to KokoroPhonemeVocabulary;
        dependency OnnxKokoroSynthesisEngine to Speech_BackendAudio::BackendAudio;
        dependency OnnxKokoroSynthesisEngine to Speech_SynthesisBackend::SynthesisBackend;
        dependency OnnxKokoroSynthesisEngine to Speech_TextAnalysis::TextAnalysis;
        dependency OnnxKokoroSynthesisEngine to OtsDependencies::MicrosoftMlOnnxRuntime;
    }
}
