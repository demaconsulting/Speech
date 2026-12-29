# OTS Integration Design

This document describes the overall Off-The-Shelf (OTS) integration strategy for the Speech.

## Overview

DemaConsulting.Speech has two runtime NuGet dependencies: `PortAudioSharp2`, which provides the
managed PortAudio binding and brings its supported native runtime packages transitively, and
`System.Numerics.Tensors`, which provides the vectorized `TensorPrimitives` used by the audio
pipeline. The library's own source code otherwise depends primarily on the .NET Base Class
Library; real audio I/O flows through the first OTS dependency.

The SpeechOnnx family of libraries (`DemaConsulting.Speech.Onnx`, `.Onnx.Kokoro`, `.Onnx.Piper`,
`.Onnx.NemotronStt`, and `.Onnx.ChatterboxTurbo`) each reference `Microsoft.ML.OnnxRuntime`, the
ONNX Runtime package (managed API and native runtime) through which their raw ONNX models run. The Speech library does
not reference it.

The SpeechDemo application adds two runtime NuGet dependencies of its own, `Avalonia` and
`CommunityToolkit.Mvvm`, which supply its user interface and its MVVM plumbing respectively.
Neither is referenced by the Speech library, and the library's project file fails the build if an
`Avalonia*` package reference ever appears in it.

The SpeechCli tool adds one runtime NuGet dependency of its own, `DemaConsulting.TestResults`,
which serializes the results of its built-in self-validation as TRX or JUnit XML. It is not
referenced by the Speech library.

The SpeechTextEn library (`DemaConsulting.Speech.Text.En`) adds one runtime NuGet dependency of its own,
`DemaConsulting.PartOfSpeech`, a package that tokenizes and tags English text and embeds its own model. It is referenced
at one stable version (a plain `PackageReference`, which Dependabot can update) and used only through the internal
`PartOfSpeechAdapter` unit. It is not referenced by the Speech library.

The remaining OTS items are **OTS tools**: they build, test, document, and check the repository but
never ship. Each one provides a stage of the documentation, requirements-traceability, testing,
linting, and quality-reporting pipeline invoked by `build.ps1`, `lint.ps1`, `fix.ps1`, and the
`.github/workflows/build.yaml` CI workflow. They are the parts of the `Toolchain` in
`docs/sysml2/model/tools.sysml`:

![OTS Tools](ToolchainView.svg)

## Requirements Structure

OTS requirements are linked into the requirements tree by who uses the OTS item:

- Build, analysis, review, test, and documentation tools are children of the repository
  quality requirements in `docs/reqstream/quality.yaml` (IDs `Speech-Quality-*`). Each quality
  requirement states a repository or process outcome, such as peer review or requirements
  traceability, and never names the tool, so the outcome survives a tool change.
- Runtime OTS items (PortAudioSharp2, System.Numerics.Tensors, Microsoft.ML.OnnxRuntime,
  Avalonia, CommunityToolkit.Mvvm, DemaConsulting.TestResults, and
  DemaConsulting.PartOfSpeech) are
  children of the system, subsystem, or unit requirement of the software item that uses them, so
  each is traceable to the behavior it supports.

## Runtime OTS Items

| OTS Item | Purpose |
| --- | --- |
| PortAudioSharp2 | Managed PortAudio binding and carrier for supported native runtime packages |
| System.Numerics.Tensors | Vectorized `TensorPrimitives` for the Speech audio pipeline |
| Microsoft.ML.OnnxRuntime | ONNX Runtime package (managed API and native runtime) for the SpeechOnnx libraries |
| Avalonia | Cross-platform desktop UI framework hosting the SpeechDemo application |
| CommunityToolkit.Mvvm | MVVM change-notification and command source generators for SpeechDemo |
| DemaConsulting.TestResults | TRX and JUnit XML serializer for SpeechCli self-validation results |
| DemaConsulting.PartOfSpeech | English tokenizer and part-of-speech tagger for SpeechTextEn |

Each runtime item's individual design document records its Purpose, Features Used, and Integration
Pattern. Each runtime item's requirements and verification evidence are recorded in
`docs/reqstream/ots/{ots-name}.yaml` and `docs/verification/ots/{ots-name}.md` respectively.

## OTS Tools

| OTS Tool | Purpose |
| --- | --- |
| BuildMark | Generates build-notes documentation from GitHub Actions metadata |
| CanvasNet | Draws the README hero image from its SVG source and checks that the committed image is current |
| FileAssert | Validates generated documents against acceptance criteria |
| LintMark | Lints and auto-fixes Markdown files |
| PrintMark | Compiles the Markdown documentation collections to PDF |
| ReqStream | Enforces requirements-to-test traceability |
| ReviewMark | Enforces file review coverage and currency |
| SarifMark | Converts CodeQL SARIF results into a markdown report |
| SbomMark | Embeds, verifies, and checks the SBOMs of the packages |
| SonarMark | Generates a SonarCloud quality report |
| SonarScanner | Submits the static analysis and coverage of the build to SonarCloud |
| SysML2Tools | Validates the SysML2 architecture model and renders its views to SVG |
| TextLint | Spell-checks documentation, configuration, and source files |
| VersionMark | Captures and publishes tool-version information |
| xUnit | Discovers and executes unit and integration tests |
| YamlLint | Lints and auto-fixes YAML files |

Each tool's individual design document (`docs/design/ots/tools/{tool-name}.md`) records its
Purpose, Features Used, and Integration Pattern. Each tool's requirements and verification evidence
are recorded in `docs/reqstream/ots/tools/{tool-name}.yaml` and
`docs/verification/ots/tools/{tool-name}.md` respectively.
