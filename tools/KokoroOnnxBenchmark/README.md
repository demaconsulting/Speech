# Kokoro ONNX Benchmark

A throwaway, repository-only measurement tool (never packed or shipped, not part of `Speech.slnx` and not a software
item) that compares the CPU and the DirectML execution providers for the Kokoro ONNX synthesis engine. It prints the
session load time and, for a few fixed sentences, the audio length, wall time and real-time factor (RTF).

It links the real Kokoro and ONNX source files instead of referencing the packages, so that each run can use exactly one
of the `Microsoft.ML.OnnxRuntime` (CPU) and `Microsoft.ML.OnnxRuntime.DirectML` native packages; referencing both in one
application is unsupported.

## Usage

The tool reads a quantized Kokoro model and a voice from a `KokoroSpike/models` folder (`onnx/model_quantized.onnx` and
`voices/af_heart.bin`) four folders above the build output, and stops with exit code 1 when they are missing. Run from
the repository root:

```pwsh
# CPU (default)
dotnet run --project tools/KokoroOnnxBenchmark -c Release

# DirectML: select the native package at build time and ask for the provider at run time
dotnet run --project tools/KokoroOnnxBenchmark -c Release -p:OrtProvider=DirectML -- dml
```

Run `dotnet clean` once when switching `-p:OrtProvider`, because NuGet restore caches the previously selected package
set.
