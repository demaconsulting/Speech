# Model Downloader

A repository-only developer tool (never packed or shipped, and not a software item) that downloads known speech models
into the shared per-user model store. CI uses it to provision the real models that the real-model tests read, and
developers use it to install the same models locally.

## Usage

Run from the repository root, naming one or more model ids:

```pwsh
dotnet run --project tools/ModelDownloader -c Release -- <modelId> [<modelId>...]
```

For example, `nemotron-3.5-asr-streaming-0.6b-onnx-int4` installs the ONNX Nemotron speech-recognition model. The ids
are those of the model packages' catalogs (Kokoro and Nemotron).

- A model that is already installed is skipped.
- Every requested model is tried even when an earlier one fails.
- Downloads use a 15 minute transfer timeout, because the model archives are large.
- Exit code: `0` when every model is installed or was already installed, `1` when any model failed or no id was given.

The tool uses the library's own `SpeechModelDownloader` and `SpeechModelStore`, so what it installs is exactly what a
host application would install.
