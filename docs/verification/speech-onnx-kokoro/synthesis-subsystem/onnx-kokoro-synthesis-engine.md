### OnnxKokoroSynthesisEngine Verification

#### Verification Approach

`OnnxKokoroSynthesisEngine` is verified by automated unit tests in
`test/DemaConsulting.Speech.Onnx.Kokoro.Tests/SynthesisSubsystem/OnnxKokoroSynthesisEngineTests.cs`,
proving its constructor argument validation, the zero-token short-circuit of `ISynthesisBackend.Generate` and the
disposed-engine guard, the annotated generation, the generation in parts, the style-row selection, the removal of the
noise burst after the voiced end of a short utterance (`SuppressTailNoise` on synthetic waveforms and the gate
`ConditionPartAudio` with token ids of the real pipeline), and
`RunProbeInference`'s successful-probe path - all against a tiny, hand-built ONNX test fixture
(`TestData/fake-kokoro-model.onnx`) whose single node forwards its `style` input straight through as the output,
never the real ~88 MiB production model. The engine takes its token ids from the real `KokoroPhonemePipeline`
(verified by its own tests), and the fixture returns the style row the engine selected - the row is indexed by the
number of phoneme tokens - so a test can read from the audio samples how many sounds were spoken and which row (and
so which voice) was used. Tests whose subject is this behavior of the engine together with the pipeline carry the
prefix `SynthesisSubsystem_` (they are also the subsystem-level tests). `OnnxKokoroEnglishSynthesisModelTests` proves
`Generate`'s voice-style-vector selection and tensor-wiring end-to-end (via `CreateBackend`), so this class focuses on
behavior specific to this engine class itself, reachable only through its own internal constructor.

One test, `Generate_RealInstalledModel_ProducesNonEmptyAudio`, additionally exercises the real production model
end-to-end - through `OnnxKokoroEnglishSynthesisModel.CreateBackend` and `Generate` together - synthesizing non-empty,
real 24000 Hz audio for known English text. It is guarded by `Assert.Skip` and skips (rather than fails) when the real
model is not installed in this environment: it checks that every one of the 30 vendor files of the model's bundle exists
under the default installed-model directory, not merely that the directory itself is non-empty, so a partial/interrupted
real install still skips rather than failing with a misleading error. This test is intentionally **not** linked in
`docs/reqstream/speech-onnx-kokoro/synthesis-subsystem/onnx-kokoro-synthesis-engine.yaml`, per
`requirements-principles.md`'s "Tests MAY exist without a requirement" rule. The CI model-download bootstrap
(`tools/ModelDownloader`) provisions this package's model from its bundle on the project's `models` release, so the test
runs in CI on every operating system, and it runs whenever a developer has the real model installed locally. Two more
tests with the same guard and the same convention, `Generate_RealInstalledModel_ShortSonorantWords_HaveNoTailBurst` and
`Generate_RealInstalledModel_ShortObstruentWords_KeepTheirRelease`, pin the measured behavior of the voices (threshold
assertions only; see the scenarios).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Onnx.Kokoro.Tests`
- **Isolation**: every fixture-based test uses the same small, read-only `.onnx` fixture file
  checked into the test project; no network access or physical audio hardware is required
- **Real-model dependency**: `Generate_RealInstalledModel_ProducesNonEmptyAudio` and the two real-model tail tests
  (`..._ShortSonorantWords_HaveNoTailBurst`, `..._ShortObstruentWords_KeepTheirRelease`) additionally
  depends on the real Kokoro model being installed under this user's default installed-model
  directory (`%LOCALAPPDATA%\DemaConsulting.Speech\Models\kokoro-onnx-v1_0-en\current` on
  Windows), self-skipping when it is not

#### Acceptance Criteria

The constructor throws `ArgumentNullException` for each individually-null required parameter (session, phoneme pipeline,
voice-styles dictionary) and `ArgumentException` for an empty voice-styles dictionary; `SampleRate` always reports 24000
Hz; `Generate` returns an empty `BackendAudio` at 24000 Hz, without failing, for text with no sound in this voice (empty
text, an emoji); a word absent from the dictionary is spoken; `GenerateAnnotated` speaks a replacement annotation
instead of the written text and the reading the annotations of the model's analysis chose; a text longer than the model
accepts is spoken in several runs of the graph; the audio of a part is returned with its noise burst after the voiced
end silenced and its length unchanged when the part is short and ends in a sonorant, and as the same array when there is
no such burst (also when speech, however quiet, follows the noise), when the part ends in a consonant or when it is
longer than 32 tokens; `Generate` throws `ArgumentNullException` for null text and `ObjectDisposedException` once the
engine has been disposed; a second `Dispose` call is a harmless no-op, concurrent calls release the session once, and a
disposal that overlaps a running synthesis waits for it; `RunProbeInference` runs its representative inference
successfully, without throwing, against a session that can actually run the graph; and, when the real production model
is installed in this environment, `CreateBackend` plus `Generate` together synthesize non-empty audio at 24000 Hz for a
real English sentence.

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

##### A noise burst after the voiced end is silenced and the length is kept

**Tests**: `SuppressTailNoise_TrailingBurst_IsSilencedAndKeepsLength`,
`SuppressTailNoise_TrailingBurst_KeepsTheVoicedPartAndFadesItsEnd`

A synthetic utterance at 24000 Hz (0.3 s of silence, 0.4 s of a decaying 180 Hz voiced sound, an 80 ms burst of
uniform noise about 25 dB below the peak, silence to 1 s) comes back with the same number of samples, every sample
from the start of the burst equal to zero, every sample before the last 10 ms of the voiced part identical to the
input (so the start of the audio is untouched), and no sample of the 10 ms fade-out raised. The same burst after a
leading voiced sound (60 ms of 0.2 or of 0.001 amplitude, -63 dBFS, or a single voiced frame of 10 ms) is removed too
(the 3 other rows of `SuppressTailNoise_BurstAfterLeadingSilence_IsRemovedOnlyWhenVoicedAudioPrecedesIt`), because a
voiced frame precedes it.

##### Audio that is not a tail burst is returned unchanged

**Tests**: `SuppressTailNoise_NoBurst_ReturnsTheSameArray`,
`SuppressTailNoise_NoiseFollowedByLouderVoice_ReturnsTheSameArray`,
`SuppressTailNoise_NoiseFollowedByQuieterVoice_ReturnsTheSameArray` (a `[Theory]`),
`SuppressTailNoise_NoiseFollowedByVoiceThatGetsLouder_ReturnsTheSameArray`,
`SuppressTailNoise_BurstFollowedBySteadyVoice_ReturnsTheSameArray`,
`SuppressTailNoise_VoiceAfterBurst_IsRemovedOnlyWhenItDecays` (a `[Theory]`, the rows that stay),
`SuppressTailNoise_BurstShorterThanThirtyMilliseconds_ReturnsTheSameArray`,
`SuppressTailNoise_BurstBelowTheFloor_ReturnsTheSameArray`,
`SuppressTailNoise_EmptyShortOrSilentAudio_ReturnsTheSameArray` (a `[Theory]` of 0, 1, 256 and 24,000 samples),
`SuppressTailNoise_NoiseThatStartsAtTheFirstFrame_ReturnsTheSameArray` (a `[Theory]` of 7 rows),
`SuppressTailNoise_BurstAfterLeadingSilence_IsRemovedOnlyWhenVoicedAudioPrecedesIt` (a `[Theory]` of 7 rows, the 4 rows
that stay),
`SuppressTailNoise_NonFiniteSample_ReturnsTheSameArray` (a `[Theory]` of 7 rows),
`SuppressTailNoise_NullSamples_ThrowsArgumentNullException`

Each returns the very same array (not a copy): a voiced sound with no noise, a noise followed by a louder voiced sound
(a fricative inside a word), a noise followed by a quieter voiced sound (amplitude 0.015 or 0.008 against 0.05 of the
noise, which is 9 to 15 dB below it, so the margin of 6 dB alone would pass it) that is steady and lasts 150 ms, 100 ms,
80 ms or 60 ms, with silence after it or running to the end of the part, a quiet voiced sound of 30 ms that gets louder
for another 30 ms, a burst of 20 ms, a burst 64 dB below the peak, empty, very short and silent audio, noise of 1 to 960
samples or of a whole second that starts at the first frame, a burst of 80 ms after leading silence only, after a
leading noise (60 ms of amplitude 0.05 or 0.005, so noise-like only) or after a leading voiced sound under the silence
floor (60 ms of amplitude 0.0003, -73 dBFS), which have no voiced frame before the burst, and audio with a NaN or an
infinity in the voiced sound, the burst or the silence after it. A null array throws `ArgumentNullException`. A steady
voiced sound after the burst (the reviewer's case: 60 ms of a constant 0.015 amplitude at 180 Hz, then 100 ms of
silence) is kept, as is one that falls by less than 2 dB (0.015 to 0.0135 over 60 ms) or is steady for 10, 20, 40 or 80
ms (a steady 20 ms sound, two voiced frames, is kept because two frames must show a decay of 2 dB).

##### Every audible frame after the burst is noise, a decaying tail or speech: the silence floor is absolute

**Tests**: `SuppressTailNoise_AudioAfterBurst_IsClassifiedByTheAbsoluteFloor` (a `[Theory]` of 31 rows),
`SuppressTailNoise_NoiseAfterBurst_IsPartOfTheBurst` (a `[Theory]` of 6 rows),
`SuppressTailNoise_DecayingTailWithARise_IsRemovedOnlyWhenTheRiseIsSmall` (a `[Theory]` of 4 rows),
`SuppressTailNoise_VoiceInFinalPartialFrame_IsJudgedByTheAbsoluteFloor` (a `[Theory]` of 11 rows),
`SuppressTailNoise_VoicedFrameBetweenNoises_EndsTheBurstBeforeIt` (a `[Theory]` of 4 rows)

The burst is uniform noise of amplitude 0.05 (-31 dBFS); the voiced sound is a 180 Hz sine, amplitude 0.0006 is -67
dBFS (3 dB above the silence floor of -70 dBFS), 0.0003 is -73 dBFS (3 dB below it). The burst and everything after it
are silenced (every sample from the burst on is zero) only for: silence and padding; a steady or decaying voiced sound
entirely under the floor, of any length; a decaying voiced tail above the floor (0.012 to 0.0006, 0.003 to 0.0006 or
0.003 to 0.0001) of up to 140 ms with silence after it, also when it ends below the floor; a short run of one or two
voiced frames that satisfies the explicit rule (every frame at or under -60 dBFS and, with two, the second at least 2
dB below the first: 20 ms from 0.001 to 0.0005 and from 0.002 to 0.0001, and a single 10 ms frame of 0.0006 or 0.001,
the one steady sound that is cleared, a documented limit); more noise after the burst at any level, above or below the
floor; and, for a part whose
length is not a multiple of 10 ms, a final partial frame of 1, 100 or 239 samples under the floor. The whole array is
returned unchanged (kept) for a voiced sound above the floor that is steady (0.001, 0.003 or 0.0006 for 60 or 80 ms,
12 to 25 dB below the old relative window, and just above the floor; also 10 ms of 0.002 and 20 ms of 0.001 or 0.003),
rising (from above or from below the floor, or loud, also 20 ms from 0.0005 to 0.001), a short decay above the ceiling
(20 ms from 0.012 to 0.003), falls by less than 2 dB, decays for more than 140 ms (150 ms and 200 ms), runs to the end
of the part, or sits
in the final partial frame (1, 100 or 239 samples of 0.001 and 100 samples of 0.0006, besides 0.015 and 0.05). A
decaying tail with a 20 ms rise of at most 2.5 dB (0.0015 to 0.002) is silenced, one with a rise of 12 dB (0.006 or
0.012) is kept. Of a noise, a clearly voiced frame of 10 ms (0.0006 or 0.2) and a second noise, the burst starts after
the voiced frame and the first noise and the frame stay (except the fade); with silence or a frame of 0.0003 instead of
the voiced frame the whole run is removed. The rows were mutation-checked: with the absolute floor replaced by a
window relative to the burst, 16 tests fail; with no silence floor, 27 fail; with noise-like frames treated as voiced,
3 fail; with the rise and count limits removed, 4 fail; with the short-run ceiling off, 3 fail; with the two-frame decay
off, 2 fail (the 20 ms steady row among them); with the gap guard off, 2 fail, and without its floor, 2 fail.

##### The dying away of the voice after the burst is silenced with it; a quieter voiced sound before the burst stays

**Tests**: `SuppressTailNoise_BurstFollowedByDecayingVoice_IsSilenced`,
`SuppressTailNoise_VoiceAfterBurst_IsRemovedOnlyWhenItDecays` (the rows that are silenced),
`SuppressTailNoise_DecayingVowelAfterInnerNoise_IsKnownLimitCleared`,
`SuppressTailNoise_SilenceInFinalPartialFrame_StillSilencesTheBurst`,
`SuppressTailNoise_QuieterVoiceBeforeTheFinalBurst_KeepsTheVoice`

A burst followed by 60 ms of a voiced sound that decays from 0.012 to 0.0003 is silenced from the start of the burst
with the length unchanged; so is one that decays from 0.015 to 0.008 over 60 ms, from 0.018 to 0.008 or to 0.003 over 80
ms. A steady voiced sound of only 20 ms is not silenced (two voiced frames show no trend), and neither is a sound that
starts less than 6 dB under the burst (0.026 falling to 0.008). **Known limit** (accepted by the owner, no further
detector change): an inner noise run (a fricative) followed by a weak voiced segment that decays naturally and then
padding is acoustically indistinguishable from a burst followed by the decoder's hum with the waveform-only int8 model
(no per-token durations), so it is silenced too; `SuppressTailNoise_DecayingVowelAfterInnerNoise_IsKnownLimitCleared`
pins this (80 ms from 0.018 to 0.003 after the noise). The exposure is limited by the gates of the engine (a part of at
most 32 tokens whose last spoken phoneme is a sonorant) and by the voiced frame that must precede the noise. A burst of
a part with a final partial frame of silence is silenced as well (the classification table above lists the quiet
levels). A fricative-like noise, a quieter voiced sound of 150 ms and then the final burst lose only the final burst
(and the 10 ms fade before it): everything up to the fade is identical to the input.

##### Only a short part that ends in a sonorant is conditioned

**Tests**: `ConditionPartAudio_ShortPartEndingInSonorant_RemovesTheBurst` (a `[Theory]` over `Nine.` and
`“Morning.”`), `ConditionPartAudio_ShortPartEndingInObstruent_KeepsTheAudio` (a `[Theory]` over `Eight.`, `Yes.` and
`Catch.`), `ConditionPartAudio_LongPartEndingInSonorant_KeepsTheAudio`

The token ids come from the real pipeline and the audio is the same synthetic burst as above. A short part that
ends in a sonorant has its burst removed through the engine's gate; the same audio for a part that ends in a
plosive, fricative or affricate, and for a part of more than `ShortUtteranceMaxTokens` (32) tokens that ends in a
sonorant, comes back as the same array.

##### The real model's short sonorant-final words end without a burst, the final consonants keep their release (skipped if not installed)

**Tests**: `Generate_RealInstalledModel_ShortSonorantWords_HaveNoTailBurst`,
`Generate_RealInstalledModel_ShortObstruentWords_KeepTheirRelease`

Skipped via `Assert.Skip` under the same condition as the test above, and, like it, not linked in the requirements
file. With the real model, `Nine.`, `Morning.`, `“Morning.”` and `One.` in `am_adam`, `Nine.` in `bm_george` and
`am_puck` and `One.` in `af_heart` must end in a
voiced decay (the share of the energy that a first difference keeps, over the last 150 ms of the speech, is below
0.3; it measured 0.01 to 0.07 with the patch and 0.3 to 1.2 without), while `Eight.` in `am_adam` and `Yes.` and
`Catch.` in `af_heart` keep a noise-like end (above 0.5; measured 1.6 to 3.2). Each rendering must hold an audible
sample (above 0.01) before the ratio is computed, because the ratio of an all-silent array is 0. Only thresholds are
asserted, never exact samples, because the execution provider that runs the model may differ between machines.
