### OnnxKokoroSynthesisEngine Verification

#### Verification Approach

`OnnxKokoroSynthesisEngine` is verified by automated unit tests in
`test/DemaConsulting.Speech.Onnx.Kokoro.Tests/SynthesisSubsystem/OnnxKokoroSynthesisEngineTests.cs`,
proving its constructor argument validation, the zero-token short-circuit of `ISynthesisBackend.Generate` and the
disposed-engine guard, the annotated generation, the generation in parts, the style-row selection, and
`RunProbeInference`'s successful-probe path - all against a tiny, hand-built ONNX test fixture
(`TestData/fake-kokoro-model.onnx`) whose single node forwards its `style` input straight through as the output,
never the real ~88 MiB production model. The engine takes its token ids from the real `KokoroPhonemePipeline`
(verified by its own tests), and the fixture returns the style row the engine selected - the row is indexed by the
number of phoneme tokens - so a test can read from the audio samples how many sounds were spoken and which row (and
so which voice) was used. Tests whose subject is this behavior of the engine together with the pipeline carry the
prefix `SynthesisSubsystem_` (they are also the subsystem-level tests). `OnnxKokoroEnglishSynthesisModelTests` proves
`Generate`'s voice-style-vector selection and tensor-wiring end-to-end (via `CreateBackend`), so this class focuses on
behavior specific to this engine class itself, reachable only through its own internal constructor.

The duration cap is verified without the real model by `FakeKokoroGraph` (in the same folder), a helper that builds
the bytes of a tiny ONNX model at test time (a hand-written protocol buffers serialization of a graph with the inputs
`input_ids`, `style`, `speed` and, for the variant that models the modified graph, `max_duration`; no binary is
checked in). In the `max_duration` variant the waveform is `Cast(max_duration)`, so the audio the engine returns is
exactly the ceiling vector it fed (index 0 is the leading pad), and the tests read the placement of the cap, the gate
and the independence of the parts directly from the samples. The variant without the input models the graph of
bundle `b1`; ONNX Runtime refuses a run with an undeclared input, so a successful run proves that nothing extra was
fed. Three more tests run a real graph that has the `max_duration` input (see below), with and without the cap
through the internal constructor parameter `finalSonorantCapFrames`, and assert only thresholds.

One test, `Generate_RealInstalledModel_ProducesNonEmptyAudio`, additionally exercises the real
production model end-to-end - through `OnnxKokoroEnglishSynthesisModel.CreateBackend` and
`Generate` together - synthesizing non-empty, real 24000 Hz audio for known English text. It is
guarded by `Assert.Skip` and skips (rather than fails) when the real model is not installed in
this environment: it checks that every one of the 30 vendor files of the model's bundle exists under
the default installed-model directory, not merely that the directory itself is non-empty, so a
partial/interrupted real install still skips rather than failing with a misleading error. This
test is intentionally **not** linked in
`docs/reqstream/speech-onnx-kokoro/synthesis-subsystem/onnx-kokoro-synthesis-engine.yaml`, per
`requirements-principles.md`'s "Tests MAY exist without a requirement" rule. The CI model-download bootstrap
(`tools/ModelDownloader`) provisions this package's model from its bundle on the project's `models` release, so
the test runs in CI on every operating system, and it runs whenever a developer has the real model installed locally.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Onnx.Kokoro.Tests`
- **Isolation**: every fixture-based test uses the same small, read-only `.onnx` fixture file
  checked into the test project; no network access or physical audio hardware is required
- **Real-model dependency**: `Generate_RealInstalledModel_ProducesNonEmptyAudio` additionally
  depends on the real Kokoro model being installed under this user's default installed-model
  directory (`%LOCALAPPDATA%\DemaConsulting.Speech\Models\kokoro-onnx-v1_0-en\current` on
  Windows), self-skipping when it is not
- **Real-graph dependency**: the three `Generate_RealDurationGraph_*` tests need a real Kokoro graph that has the
  `max_duration` input and the installed voices. They use the graph named by the environment variable
  `SPEECH_KOKORO_DURATION_MODEL` when it is set (a developer can point it at a modified graph without touching the
  installed model), else the installed model when its graph has the input (the bundle `b2`), and skip otherwise.
  They run on the CPU execution provider, so the audio is deterministic on one machine

#### Acceptance Criteria

The constructor throws `ArgumentNullException` for each individually-null required parameter
(session, phoneme pipeline, voice-styles dictionary) and `ArgumentException` for an empty
voice-styles dictionary; `SampleRate` always reports 24000 Hz; `Generate` returns an empty
`BackendAudio` at 24000 Hz, without failing, for text with no sound in this voice (empty text, an emoji);
a word absent from the dictionary is spoken; `GenerateAnnotated` speaks a replacement annotation instead of
the written text and the reading the annotations of the model's analysis chose; a text longer than the model
accepts is spoken in several runs of the graph; `Generate` throws
`ArgumentNullException` for null text and `ObjectDisposedException` once the engine has been
disposed; a second `Dispose` call is a harmless no-op, concurrent calls release the session once, and a disposal that
overlaps a running synthesis waits for it; `RunProbeInference` runs its representative
inference successfully, without throwing, against a session that can actually run the graph; and,
when the real production model is installed in this environment, `CreateBackend` plus `Generate`
together synthesize non-empty audio at 24000 Hz for a real English sentence. With a graph that has the
`max_duration` input the engine caps the final spoken sonorant token of a part of at most 32 tokens at 4 frames (past
the closing punctuation and quotes; the position is index of the sonorant plus one for the leading pad) and feeds a
non-binding ceiling (`1 << 20`) for every other token, for a line that ends in an obstruent, for a part of 33 tokens or
more, for a part without a spoken symbol, and for every token when the cap seam is 0; every part of a long text has its
own ceilings; a graph without the input is fed exactly the three old inputs and the probe inference runs on both
graphs; and, with a real graph that has the input (when available), the last 150 ms of the audible speech of `Nine.`,
`Morning.` and `“Morning.”` in `am_adam` have a first-difference ratio below 0.3 with the cap and above 0.6 without it,
the same holds below 0.3 for lines in three more voices, and `Eight.`, `Catch.`, `Yes.` and a long sentence are
bit-identical with and without the cap.

#### Test Scenarios

##### The constructor throws ArgumentNullException for a null session

**Test**: `Constructor_NullSession_ThrowsArgumentNullException`

##### The constructor throws ArgumentNullException for a null phoneme pipeline

**Test**: `Constructor_NullPipeline_ThrowsArgumentNullException`

##### The constructor throws ArgumentNullException for a null voice-styles dictionary

**Test**: `Constructor_NullVoiceStyles_ThrowsArgumentNullException`

##### The constructor throws ArgumentException for an empty voice-styles dictionary

**Test**: `Constructor_EmptyVoiceStyles_ThrowsArgumentException`

##### SampleRate is always 24000 Hz

**Test**: `SampleRate_IsAlways24000`

##### Generate returns empty audio for text without sounds

**Test**: `SynthesisSubsystem_TextWithoutSounds_ReturnsEmptyAudio` (a `[Theory]` covering empty text and
an emoji)

##### Generate speaks a word that is absent from the dictionary

**Test**: `SynthesisSubsystem_UnknownWord_IsStillSpoken`

A made-up 22-letter word through the plain `Generate` produces audio.

##### GenerateAnnotated speaks the replacement and the chosen reading

**Tests**: `SynthesisSubsystem_AnnotatedReplacement_IsSpokenAsReplaced`,
`SynthesisSubsystem_AnnotatedHeteronym_IsSpokenWithTheChosenReading`

With a voice whose rows are filled with their own row index, the first sample is the number of phoneme tokens of the
utterance. A replacement annotation (`twenty twenty-six` for `2026`) gives more tokens than the plain call; the
annotations of the model's analysis of `A separate room.` give fewer tokens than the plain call, which speaks the
default reading.

##### A long segment is spoken in parts, one run of the graph each

**Test**: `SynthesisSubsystem_TextBeyondTokenLimit_IsSpokenInSeveralParts`

The fixture returns one 256-sample style row per run, so forty copies of a sentence (about 1,000 tokens) give a
length that is a multiple of 256 and at least three rows long.

##### A multi-row voice selects its style row by token count

**Scenario**: a voice style file with more rows than the utterance's phoneme-token count is used
to synthesize an utterance.

**Expected**: the row indexed by the token count is passed to the model.

**Test**: `Generate_MultiRowVoice_SelectsRowByTokenCount`

##### A short voice clamps to its last style row

**Scenario**: an utterance's phoneme-token count is not smaller than the voice's row count.

**Expected**: the voice's last row is passed to the model.

**Test**: `Generate_ShortVoice_ClampsToLastRow`

##### An unrecognized speaker id falls back to the first voice

**Test**: `Generate_UnknownSpeakerId_FallsBackToFirstVoice`

##### Disposing the engine releases the session

**Tests**: `Dispose_ReleasesSession`, `Dispose_WhileSynthesisRuns_WaitsForTheRunAndReleasesTheSessionOnce`

The first test passes a `DisposalTrackingInferenceSession` to the engine and checks that disposing the engine
disposes it; it never runs a disposed native session.

The second test holds one synthesis inside the engine (through an annotation list, a public input of the engine that
blocks until released), starts two disposals, waits until a new synthesis is refused (which shows the disposal has
begun), and checks that the session has not been disposed yet, that the held synthesis still returns audio once
released, and that the session was disposed exactly once (counted through
`DisposalTrackingInferenceSession.DisposeCount`).

##### Generate throws ArgumentNullException for null text

**Test**: `Generate_NullText_ThrowsArgumentNullException`

##### Generate throws ObjectDisposedException after disposal

**Tests**: `Generate_AfterDispose_ThrowsObjectDisposedException`,
`Generate_ConcurrentWithDispose_CompletesOrThrowsObjectDisposed`

The race test runs eight workers of 25 syntheses against one disposal and checks that every outcome is audio or
`ObjectDisposedException`.

##### Disposing twice does not throw

**Tests**: `Dispose_CalledTwice_DoesNotThrow`, `Dispose_ConcurrentCallers_ReleaseTheSessionOnce`

##### RunProbeInference runs successfully against a runnable session

**Test**: `RunProbeInference_RunnableSession_DoesNotThrow`

##### The real, installed production model synthesizes non-empty audio (skipped if not installed)

**Test**: `Generate_RealInstalledModel_ProducesNonEmptyAudio`

Skipped via `Assert.Skip` unless every one of the real model's 30 declared download files is
found installed under this environment's default installed-model directory. When installed,
constructs the real `OnnxKokoroEnglishSynthesisModel`'s backend and calls `Generate` with "The
quick brown fox jumps over the lazy dog.", asserting the returned audio is non-empty at 24000 Hz.

##### The final spoken sonorant of a short part is capped, past closing punctuation and quotes

**Test**: `Generate_ModifiedGraphShortSonorantFinalLine_CapsTheFinalSonorantToken` (a `[Theory]` over `Nine.`,
`Morning.` and `“Morning.”`)

On the fake graph with the `max_duration` input the audio is the ceiling vector: its length is the token count plus
two, the value 4 stands at the index of the final sonorant (the token before the closing symbols) plus one, and every
other value is 1048576 (`1 << 20`).

##### Only a short, sonorant-final part is capped

**Tests**: `Generate_ModifiedGraphObstruentFinalLine_FeedsOnlyUnboundedCeilings` (a `[Theory]` over `Eight.`,
`Catch.` and `Yes.`), `Generate_ModifiedGraphPunctuationOnlyPart_FeedsOnlyUnboundedCeilings`,
`Generate_ModifiedGraphLongSonorantFinalPart_FeedsOnlyUnboundedCeilings`,
`Generate_ModifiedGraphPartAtTheTokenLimit_IsCappedUpToThirtyTwoTokens`

A line that ends in an obstruent, a part with nothing spoken and a sonorant-final sentence of more than 32 tokens get
only non-binding ceilings; a part of exactly 32 tokens is capped at its last token and a part of 33 is not.

##### Every part of a long text gets its own ceilings

**Test**: `Generate_ModifiedGraphSeveralParts_EachPartGetsItsOwnCeilings`

Seventy-three copies of a short sentence and `Nine.` give five parts; the four long parts have no cap and the short
last part has its cap at its final sonorant.

##### The cap seam sets the cap

**Test**: `Generate_ModifiedGraphWithCapSeam_FeedsTheGivenCap` (a `[Theory]` over 6 and 0)

A cap of 6 is fed as 6; a cap of 0 feeds a non-binding ceiling everywhere (the graph's own behavior).

##### A graph without max_duration is fed the three old inputs

**Test**: `Generate_GraphWithoutMaxDuration_FeedsOnlyTheThreeInputs`

On the fake graph without the input (which forwards the style row), `Generate` succeeds and returns the style row.
ONNX Runtime refuses a feed of an input that the graph does not declare, so success proves nothing extra was fed.

##### The probe inference feeds max_duration when the graph declares it

**Tests**: `RunProbeInference_ModifiedGraph_FeedsMaxDuration`, `RunProbeInference_GraphWithoutMaxDuration_DoesNotThrow`

ONNX Runtime refuses a run that lacks a declared input, so the first test fails when the probe does not feed it.

##### A real graph with max_duration has no tail burst with the cap (skipped if there is none)

**Tests**: `Generate_RealDurationGraph_ShortSonorantLines_HaveNoTailBurstOnlyWithTheCap`,
`Generate_RealDurationGraph_ShortSonorantLinesInOtherVoices_HaveNoTailBurst`

The metric is the first-difference ratio of the last 150 ms before the audible end of the audio (the share of the
energy that a first difference keeps: about 0.02 for a voiced sound, 1 to 2 for noise), after an assertion that more
than 1,000 samples are audible. Measured on the dev machine (CPU, the spike graph): `am_adam` `Nine.` 0.05 with the
cap and 1.02 without, `Morning.` 0.14 and 1.16, `“Morning.”` 0.13 and 1.24; over 16 lines and four voices the
capped ratio is at most 0.18. The tests assert below 0.3 with the cap, above 0.6 without it (so the test is shown to
discriminate) and that the capped audio is shorter; the other voices only below 0.3.

##### The lines the cap must not touch are bit-identical (skipped if there is no real graph)

**Test**: `Generate_RealDurationGraph_ObstruentFinalAndLongLines_AreIdenticalWithAndWithoutTheCap`

`Eight.`, `Catch.`, `Yes.` and a long sentence in `am_adam` give exactly the same samples with the cap and with the
cap seam at 0.
