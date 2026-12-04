// Runtime off-the-shelf (OTS) items shipped with the systems of this repository, one part def per item,
// matching docs/design/ots/{ots-name}.md. OTS items have no local integration code, so they
// carry design, verification and requirements locations only. The OTS tools that build, test and
// document the repository are in tools.sysml.
package OtsDependencies {
    private import SoftwareItemMetadata::*;

    doc /* Runtime off-the-shelf (OTS) dependencies shipped with the Speech repository's systems. */

    part def PortAudioSharp2 {
        doc /* Managed PortAudio binding and carrier for the supported transitive native runtime packages consumed by
             * the Speech PortAudio child subsystem. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/ots/port-audio-sharp2.md");
            verificationFiles = ("docs/verification/ots/port-audio-sharp2.md");
            requirementFiles = ("docs/reqstream/ots/port-audio-sharp2.yaml");
        }
    }

    part def SystemNumericsTensors {
        doc /* Maintained vectorized numeric primitives (TensorPrimitives) used by the Speech AudioSubsystem and
             * SynthesisSubsystem for bulk sample math. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/ots/system-numerics-tensors.md");
            verificationFiles = ("docs/verification/ots/system-numerics-tensors.md");
            requirementFiles = ("docs/reqstream/ots/system-numerics-tensors.yaml");
        }
    }

    part def MicrosoftMlOnnxRuntime {
        doc /* Managed ONNX Runtime inference API consumed by the SpeechOnnx, SpeechOnnxKokoro, SpeechOnnxNemotronStt,
             * and SpeechOnnxChatterboxTurbo libraries. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/ots/microsoft-ml-onnxruntime.md");
            verificationFiles = ("docs/verification/ots/microsoft-ml-onnxruntime.md");
            requirementFiles = ("docs/reqstream/ots/microsoft-ml-onnxruntime.yaml");
        }
    }

    part def TestResults {
        doc /* Maintained TRX and JUnit serializer (DemaConsulting.TestResults) used by the SpeechCli Validation unit
             * to write self-validation results. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/ots/test-results.md");
            verificationFiles = ("docs/verification/ots/test-results.md");
            requirementFiles = ("docs/reqstream/ots/test-results.yaml");
        }
    }

    part def PartOfSpeech {
        doc /* Managed English tokenizer and Universal Dependencies part-of-speech tagger
             * (DemaConsulting.PartOfSpeech, a pre-release package with its own embedded model and lexicon) consumed
             * only by the SpeechTextEn PartOfSpeechAdapter unit. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/ots/part-of-speech.md");
            verificationFiles = ("docs/verification/ots/part-of-speech.md");
            requirementFiles = ("docs/reqstream/ots/part-of-speech.yaml");
        }
    }

    part def Avalonia {
        doc /* Cross-platform XAML desktop UI framework providing the application host, styling, and view layer for
             * the SpeechDemo application. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/ots/avalonia.md");
            verificationFiles = ("docs/verification/ots/avalonia.md");
            requirementFiles = ("docs/reqstream/ots/avalonia.yaml");
        }
    }

    part def CommunityToolkitMvvm {
        doc /* MVVM source generators supplying the observable-property change notification and the bindable
             * synchronous/asynchronous commands used by the SpeechDemo view models. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/ots/community-toolkit-mvvm.md");
            verificationFiles = ("docs/verification/ots/community-toolkit-mvvm.md");
            requirementFiles = ("docs/reqstream/ots/community-toolkit-mvvm.yaml");
        }
    }
}
