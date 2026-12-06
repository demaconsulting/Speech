# Installation

Prerequisites: a .NET SDK that targets .NET 8, 9, 10, or 11 (the packages multi-target all four), and
for live audio a machine with a capture or playback device. Without a device or runtime, the
library still composes and reports the affected capability as unavailable.

Install the core library and a model package using the .NET CLI. This example adds the Piper voice, which brings
the core library with it (the model packages are published only in pre-release versions):

```bash
dotnet add package DemaConsulting.Speech.Onnx.Piper --prerelease
```

If the newest version on NuGet does not contain these packages yet, build from a clone of this repository instead:
reference `src/DemaConsulting.Speech.Onnx.Piper/DemaConsulting.Speech.Onnx.Piper.csproj` from your project, and run
the `speech-cli` tool with `dotnet run --project src/DemaConsulting.Speech.Cli --` followed by its arguments.

`DemaConsulting.Speech` is the engine-neutral core library: it ships zero built-in models and no
dependency on any speech-engine package. The model packages are separate, sibling packages that
each supply one model family on ONNX Runtime; calling the package's `Add...Models()` extension method
on a `SpeechModelCatalog` registers its models (see "Managing speech models" below). A host that only
needs the catalog/contract seam - for example to ship its own `IRecognitionModel`/
`ISynthesisModel` implementation - can depend on the core package alone.

Four packages add the models, all running on Microsoft's ONNX Runtime:

- `DemaConsulting.Speech.Onnx.Kokoro` adds the Kokoro v1.0 synthesis model via `.AddKokoroModels()`.
- `DemaConsulting.Speech.Onnx.Piper` adds the Piper LibriTTS-R English (US, 904 speakers) synthesis
  model via `.AddPiperModels()`.
- `DemaConsulting.Speech.Onnx.NemotronStt` adds the streaming NVIDIA Nemotron 3.5 ASR recognition
  model via `.AddNemotronSttModels()`.
- `DemaConsulting.Speech.Onnx.ChatterboxTurbo` adds the Chatterbox Turbo voice-cloning synthesis
  model via `.AddChatterboxTurboModels(options)`.

Together, the four packages supply four models (see "Managing speech models" below).

One further optional package is a preview and ships no speech model: `DemaConsulting.Speech.Text.En` supplies an English
text analyzer (part of speech, normalization, sentence boundaries and heteronym readings) that a model package can
return from `ISynthesisModel.TextAnalyzer`; see "English Text Analysis". The package is a pre-release and is published
only in pre-release versions (for example `1.0.0-beta.1`, never a stable `1.0.0`): it depends on the pre-release
`DemaConsulting.PartOfSpeech` tagger, and NuGet does not allow a stable package to depend on a pre-release one. Install
it with a pre-release version, for example `dotnet add package DemaConsulting.Speech.Text.En --prerelease`. Stable
versions of the packages that do not depend on a preview package are unaffected. This changes once the tagger ships a
stable release.

`DemaConsulting.Speech.Phonemes.En` is a second preview package that ships no speech model: it turns English text (with
the annotations of `DemaConsulting.Speech.Text.En`) into the phoneme input of a voice, from the embedded CMU
Pronouncing Dictionary, a trained letter-to-sound model for unknown words, and renderers for the Piper and Kokoro
phoneme symbols. The Kokoro and Piper packages depend on it and on `DemaConsulting.Speech.Text.En`, so referencing
either of them restores both; a host does not install them separately. Like `DemaConsulting.Speech.Text.En` it is
published only in pre-release versions, and so are the Kokoro and Piper packages that depend on it.

The core package references `PortAudioSharp2`, whose transitive native runtime packages cover
`win-x64`, `linux-x64`, `linux-aarch64`, `osx-x64`, and `osx-arm64`. No `win-arm64`
PortAudio runtime package is available through that dependency chain.

## ONNX Runtime

The four model packages use Microsoft's `Microsoft.ML.OnnxRuntime`. The managed API and the native
runtime both come from that one package, and the version is not pinned to any other native runtime, so an
application can reference a newer `Microsoft.ML.OnnxRuntime` directly and the packages run against it. An
application that wants an accelerated provider (for example DirectML or CUDA) references the matching
`Microsoft.ML.OnnxRuntime.*` package itself instead of the CPU one.

## Migrating from DemaConsulting.Speech.Sherpa

The Sherpa model provider, the published NuGet package `DemaConsulting.Speech.Sherpa`, was removed after the bridge
release that shipped both the Sherpa models and the ONNX Runtime based packages. The last published version stays
available on NuGet. It was removed because it pinned an old ONNX Runtime whose native library conflicted with the
native runtime of newer ONNX Runtime releases, and because of licensing concerns. The bridge release already moved
users to the ONNX Runtime based packages.

Replace the Sherpa models and the package reference as follows:

- Kokoro v0.19 (`kokoro-int8-en-v0_19`) becomes package `DemaConsulting.Speech.Onnx.Kokoro` with model
  `kokoro-onnx-v1_0-en` (Kokoro v1.0).
- The VITS LibriTTS voice (`vits-piper-en_US-libritts_r-medium`) becomes package `DemaConsulting.Speech.Onnx.Piper`
  with model `piper-onnx-libritts-r-en-us-medium`.
- The Nemotron streaming model (`nemotron-speech-streaming-en-0.6b-560ms-int8-2026-04-25`) becomes package
  `DemaConsulting.Speech.Onnx.NemotronStt` with model `nemotron-3.5-asr-streaming-0.6b-onnx-int4`.
- The Zipformer model (`streaming-zipformer-en-2023-06-26`) has no replacement.

The Piper replacement is the LibriTTS-R voice. The Nemotron replacement selects its language through the model's
`language` parameter, which defaults to `en-US`. The Nemotron model is now the one speech-to-text model.

In code, replace the single catalog call (and add the `using` directives of the new packages):

```csharp
// Before
var catalog = new SpeechModelCatalog().AddSherpaModels();

// After
var catalog = new SpeechModelCatalog().AddKokoroModels().AddPiperModels().AddNemotronSttModels();
```

Replace the package reference to `DemaConsulting.Speech.Sherpa` with references to the packages above, and change the
model ids used in `speech-cli` commands and in any stored settings to the new ids.
