# System Verification Design

This document describes the system-level verification strategy for the Speech library.

## Verification Approach

The Speech system is verified through deterministic system-level integration tests that compose
`AudioDeviceFactory` with controlled fake PortAudio environments and optional diagnostics sinks,
compose model storage/download/catalog over a scratch store root and a fake download client,
compose `SpeechRecognizerFactory` over an installed test model, a substitute capture device, and a
fake recognition engine, and compose `SpeechSynthesizerFactory`/`AudioTagParser` over an installed
test model, a substitute playback device, and a fake synthesis engine. This proves the public
composition surface, fallback behavior, diagnostics reporting, the streaming-recognition pipeline,
the Natural Language Audio Tag vocabulary/parser, file-backed WAV devices and managed WAV/FLAC
decoding, and the chunked streaming-synthesis pipeline
without requiring physical audio hardware, network access, a downloaded speech model, or a native
speech-inference runtime in CI.

Automated coverage **does not** extend to actually opening a real microphone or speaker and
moving audio end to end through hardware, nor to recognizing or synthesizing real speech through
a real model. Those remain manual/local verification activities because CI runners cannot
guarantee audio hardware. The Speech library itself ships no built-in model and references no
native speech-inference runtime: real, production models are registered by a host through
`SpeechModelCatalog.AddModels`, and the production models shipped by the sibling SpeechOnnxKokoro,
SpeechOnnxPiper, SpeechOnnxNemotronStt and SpeechOnnxChatterboxTurbo packages are verified there (see
*SpeechOnnxKokoro System Verification*, *SpeechOnnxPiper System Verification*, *SpeechOnnxNemotronStt System
Verification* and *SpeechOnnxChatterboxTurbo System Verification*). Automated Speech system tests deliberately
exercise a deterministic test model and a fake recognition or synthesis engine instead of a real model, so CI never
depends on a real, multi-hundred-megabyte download or a native inference runtime.

System tests reside in `SpeechTests.cs` within the `DemaConsulting.Speech.Tests` project, with the
Natural Language Audio Tag scenarios additionally proven by `AudioTagParserTests.cs` in the same
project.

## Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Dependencies**: No external services and no guaranteed physical audio hardware
- **Isolation**: Each test method constructs its own deterministic `PortAudioEnvironment`, and
  each model-storage/download/catalog test roots its `SpeechModelStore` in a fresh temporary
  directory so no test ever reads or writes a developer's real installed-model store

### External Interface Simulation

The system simulates the PortAudio runtime through an internal fake `IPortAudioApi` exposed via
`PortAudioEnvironment`. This allows system tests to exercise the public `AudioDeviceFactory`
composition surface with controlled host-API and device catalogs while remaining deterministic
on every CI runner.

Model downloads are simulated without a network: a fake `IModelDownloadClient` serves fixed payloads (including a
synthetic model bundle zip built in memory), and the resume scenario plugs an in-memory, range-aware
`HttpMessageHandler` into the real `HttpModelDownloadClient`.

## Test Scenarios

### Integration: PortAudio Initialized Returns Real Devices

**Test**: `Speech_SystemIntegration_PortAudioInitialized_FactoryReturnsRealDevices`

Verifies that the public composition surface returns real PortAudio-backed device abstractions
when PortAudio initialization succeeds.

### Integration: Diagnostics Sink Receives Structural Events

**Test**: `Speech_SystemIntegration_DiagnosticsSink_ReceivesStructuralEvents`

Verifies that a host-supplied diagnostics sink receives structural selection events reported
during audio-device composition.

### Integration: No Diagnostics Supplied Uses the Null Sink Safely

**Test**: `Speech_SystemIntegration_NoDiagnosticsSupplied_UsesNullSpeechDiagnosticsSafely`

Verifies that omitting the diagnostics sink still composes safely through
`NullSpeechDiagnostics`.

### Integration: PortAudio Initialization Failure Returns Unavailable Devices

**Test**: `Speech_SystemIntegration_PortAudioInitializationFails_FactoryReturnsUnavailableDevices`

Verifies that PortAudio initialization failure degrades composition to the honest unavailable
fallback devices rather than throwing.

This scenario also evidences the platform requirements (`Speech-Platform-Windows`, `-Linux`, `-MacOS`,
`-Net10` and `-Net11`) only as a portability smoke test: the same test runs on every CI operating
system and target runtime, and each requirement links it through a source filter (`windows@`, `ubuntu@`,
`macos@`, `net10.0@`, `net11.0@`) so only a pass on that platform or runtime counts. It proves the
library composes and degrades without throwing on that platform; it does not exercise platform-specific
native behavior such as real PortAudio device I/O.

### Validation: No Resolvable Capture Device Throws on Start

**Test**: `Speech_SystemValidation_NoResolvableCaptureDevice_StartThrowsAudioDeviceUnavailableException`

Verifies that a capture device the factory's own default probe could not resolve (an
initialized environment whose preferred host API has no capture-capable devices) reports
`IsAvailable = false` and throws the documented exception when a caller attempts to start it -
consistent with `AudioDeviceFactory` consulting its probe before constructing a real device.

### Integration: Streaming Recognition Produces Results from Captured Audio

**Test**: `Speech_SystemIntegration_StreamingRecognition_CapturedAudioProducesRecognitionResults`

Verifies the full public streaming-recognition surface end to end, deterministically: composing a
recognizer for an installed model and an available capture device, streaming one captured block
through audio-format conversion into the recognition engine, and consuming the stream in a fixed
order. The scripted engine decodes a provisional result ("hello") for the block and a final
result ("hello world") only when the session is stopped, so the test reads the provisional result
first, then stops the session and reads the final result, and finally observes the stream
completing. Because the consumer drains the provisional result before the final one can exist,
the outcome never depends on thread scheduling. The recognition engine is a deterministic test
double, so this scenario proves the composed pipeline rather than speech-recognition accuracy.

### Integration: Push-to-Talk Keeps the Speech Onset and the Final Answer

**Test**: `Speech_SystemIntegration_PushToTalk_PreRollAndGracefulStop_DeliverWholeUtterance`

Verifies push-to-talk end to end through the public API: one `PreRollAudioCaptureDevice` wraps a
substitute microphone and serves two sessions from one engine. After a first press and release,
audio "captured" before the second press reaches the recognizer first, followed by the live audio
of the second press, and the recognizer's flushed final answer is buffered by the time the second
session's stop completes. The recognizer is a deterministic test double, so this proves the
pipeline (no lost onset, no lost tail), not recognition accuracy for short words, which is a known
model limitation documented in the user guide.

### Integration: Model Download Verifies and Installs the Model Side by Side

**Test**: `Speech_SystemIntegration_ModelDownload_VerifiesAndAtomicallyInstallsModel`

Verifies `SpeechModelDownloader` end to end over a scratch store root and a fake download client
serving a known payload: a declared file is fetched, its SHA-256 checksum is verified, and it is
installed as a complete bundle, activated and reported installed rather than left partial or corrupted.

### Integration: Model Catalog Enumerates and Tracks Download State

**Test**: `Speech_SystemIntegration_ModelCatalog_EnumeratesAndTracksDownloadState`

Verifies `SpeechModelCatalog` end to end over a scratch store root, one known fake model, and a
fake download client: `Enumerate()` reports the model's install state, and the state transitions
to `SpeechModelState.Downloaded` once `DownloadAsync` verifies and installs the model.

### Integration: Outdated Model Stays Loadable and Upgrades Side by Side

**Test**: `Speech_SystemIntegration_OutdatedModel_StaysLoadableAndUpgradesSideBySideOnDownload`

Verifies `Speech-Models-OutdatedModelUpgrade` over a scratch store root, a model installed from an older payload
and a catalog whose model pins a newer one. Enumeration reports the model `Downloaded` with an update available (so it
stays loadable); a download that cannot obtain the pinned bytes fails and leaves the old files active; a download that
succeeds makes the new payload active in a new bundle beside the old one (the old files stay on disk as the previous
bundle) and the update is no longer reported. Crash recovery, 0.3.x migration, retention and cross-process locking are
verified at unit and subsystem level.

### Integration: Bundled Model Installs Its Verified Vendor Files

**Test**: `Speech_DownloadBundledModel_InstallsVerifiedFiles`

Verifies `Speech-Models-BundleInstall` through `SpeechModelCatalog` over a scratch store root, a fake model whose
download descriptor and install hook are those of one synthetic `SpeechModelBundle`, and a fake download client
serving the bundle zip (built in memory). The zip is fetched and checked against its pin, the install hook extracts
and verifies every vendor file against the bundle's `model.json` and the compiled pins, and the installed model
holds exactly the vendor files with their exact bytes plus the bundle's `licenses/{name}/` folder, with no zip. The
rejection paths (tampered zip, tampered or unpinned file, unsafe entry name) are verified at subsystem and unit
level.

### Integration: Interrupted Model Download Resumes on Retry

**Test**: `Speech_DownloadInterruptedModel_ResumesOnRetry`

Verifies `Speech-Models-DownloadResume` with the real `HttpModelDownloadClient` over an in-memory HTTP handler that
honors `Range` and drops the first response after 256 bytes (no network). The interrupted download installs
nothing; the retry requests only `bytes=256-` and installs the exact, verified file.

### Integration: Streaming Synthesis Produces Played Audio from Text

**Test**: `Speech_SystemIntegration_StreamingSynthesis_TextProducesPlayedAudio`

Verifies the full public streaming-synthesis surface end to end: composing a synthesizer for an
installed model and an available playback device, speaking one utterance with a Natural Language
Audio Tag (`[fast] hello world`), and confirming the playback device is started, receives at
least one written block of audio, and is stopped, and that the backend received the tag-free text
with a speed override above 1.0 (the Layer 2 rendering). The synthesis engine is a deterministic
test double, so this scenario proves the composed chunked pipeline rather than speech-synthesis
audio quality.

### Integration: File-Backed Devices Round-Trip Synthesized Speech Through a WAV File

**Test**: `Speech_SystemIntegration_FileBackedDevices_SynthesizedSpeechRoundTripsThroughWavFile`

Verifies the file-backed devices end to end without audio hardware: speech synthesized by a real
session over a deterministic test engine is written to a WAV file by `WavFileAudioPlaybackDevice`,
and the same file then streams back through `WavFileAudioCaptureDevice` as captured frames in the
written format.

### Integration: Managed Audio File Decoding Reads WAV and FLAC by Content

**Test**: `Speech_SystemIntegration_ManagedAudioFileDecoding_FlacAndWavReadIdenticallyByContent`

Verifies, through the public `AudioFileReader` alone, that a FLAC fixture and its WAV twin decode
to identical samples, that the container is detected by content rather than file extension, and
that `ReadMono` yields one sample per frame at the source rate.

### Integration: Audio Tag Vocabulary Parses Known Tags and Passes Unknown Brackets Through

**Test**: `Speech_SystemIntegration_AudioTagVocabulary_KnownTagParsedAndUnknownBracketPassesThrough`

Verifies through the public `AudioTagParser` that a bracketed alias from the closed Natural
Language Audio Tag vocabulary becomes a tag span while a bracketed word outside the vocabulary
remains in the plain narration text rather than being dropped or rejected, proving the "never
worse than plain narration" guarantee. Exhaustive per-alias coverage is proven at unit level by
`AudioTagParserTests.cs`.

### Integration: Text Analysis Annotations Reach an Annotated Backend Through the Factory

**Test**: `Speech_SystemIntegration_TextAnalysis_AnnotationsReachAnnotatedBackendThroughFactory`

Verifies the text-analysis path end to end through the public API: a synthesis model that declares
a text analyzer and constructs an annotation-aware backend is composed through
`SpeechSynthesizerFactory.LoadAsync` over a file-backed or substituted playback device, and a
speech request containing an audio tag is synthesized. The analyzer is called once with the whole
text, and the backend receives `GenerateAnnotated` calls whose annotations, re-based to each chunk,
mark the analyzed words. The backend is a deterministic test double, so this scenario proves the
composed analysis-to-backend path rather than speech quality.

### Integration: Without an Analyzer the Backend Receives Plain Chunks

**Test**: `Speech_SystemIntegration_TextAnalysis_NoAnalyzer_BackendReceivesPlainChunks`

Verifies that a model with no text analyzer, synthesizing through an annotation-aware backend,
produces plain `Generate` calls with the same chunk texts as before text analysis existed and no
`GenerateAnnotated` call, so existing models and backends are unaffected.

### Integration: An External Profile Reuses the Default Rendering and Chunking

**Test**: `Speech_SystemIntegration_ReusableRenderingBlocks_ExternalProfileWrapsDefaultProfile`

Verifies that, from outside the library's internals, a test-local `IModelCapabilityProfile` can
delegate to `DefaultModelCapabilityProfile.Instance.Render` and post-process the resulting
`SpeechPlan`, and can call the public `SentenceChunker.ChunkAligned`,
`DefaultModelCapabilityProfile.RenderText`, and the public pause constants, proving a model package
can build its own tag-rendering strategy without copying the default one.

## Requirements Verified at Unit or Subsystem Level

Several system requirements have no dedicated `SpeechTests.cs` scenario because the behavior is
fully observable below the system boundary and its evidence is the unit or subsystem test set
linked from the requirement (or its child requirements): the reference-voice library
(`Speech-Models-ReferenceVoiceLibrary`, `-ReferenceVoiceMergedListing`), the download mirror
(`Speech-Models-DownloadMirror`), explicit uninstall, corrupt-download rejection and failure
reporting, the configurable storage root, per-model Layer 2 tag rendering, chunked and low-latency
playback, and the honest-composition fallbacks for recognition and synthesis. The detailed
behavior beneath the three text-analysis system scenarios above - the once-per-request analyzer
call, annotation re-basing across tags and chunks, analyzer sentence boundaries, delivery to an
annotated versus a legacy backend, unchanged behavior with no analyzer, analyzer fault containment
and cancellation, and the public rendering and chunking blocks - has no further system scenario;
its evidence is the unit and subsystem test sets linked from the child requirements
(`Speech-Synthesis-TextAnalysisOnce`, `-AnnotationRebasing`, `-AnalyzerSentenceBoundaries`,
`-AnnotatedBackendDelivery`, `-LegacyBackendReceivesPlainText`, `-NoAnalyzerBehaviorUnchanged`,
`-TextAnalysisFaultContainment`, `-PublicDefaultRendering`, `-PublicSentenceChunking`, and
`Speech-Models-SynthesisTextAnalyzerDeclaration`). Promoting any of
these to a composed system scenario is deferred; until then the system-level claim for them rests
on the linked lower-level tests.

## Acceptance Criteria

A system-level test run passes when all scenarios above pass without unexpected exceptions and
when the automated verification boundary remains honest: only deterministic seam-driven behavior
is claimed as automated coverage, while physical device I/O is explicitly left to manual/local
verification.
