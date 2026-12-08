### OnnxKokoroSynthesisEngine

**Purpose**: Implement the core library's `ISynthesisBackend` and `IAnnotatedSynthesisBackend` seams against
Kokoro v1.0's bare ONNX graph, run directly through ONNX Runtime with no bundled native inference engine. This
is the only type in this package that runs ONNX Runtime inference. It does
not phonemize itself: Kokoro's bare ONNX graph performs only the waveform-generation
forward pass, so the engine gets the token ids of every segment from its constructor-supplied
`KokoroPhonemePipeline` (shared English phonemizer, Kokoro symbols, Kokoro vocabulary) and runs the graph once
for every part the pipeline returns.

**Data Model**: Holds one loaded `InferenceSession`, a `KokoroPhonemePipeline`, every installed voice's raw style-vector
bytes keyed by speaker id (`IReadOnlyDictionary<int, float[]>`), and the disposal state (a disposed flag, a count of the
syntheses in progress and a lock that guards them). `SampleRate` (`24000`) and `StyleVectorWidth` (`256`) are fixed
constants confirmed from the model's own README and this package's validation spike. `InputIdsTensorName`
(`"input_ids"`), `StyleTensorName` (`"style"`), and `SpeedTensorName` (`"speed"`) are shared `const string` fields used
by both the generation and the static `RunProbeInference` probe, so the two call sites can never name the graph's inputs
differently from each other. The duration cap adds `MaxDurationTensorName` (`"max_duration"`), `ShortUtteranceMaxTokens`
(`32`), `DefaultFinalSonorantCapFrames` (`4`) and `UnboundedDuration` (`1 << 20`) as code constants, and the constants
of the burst detector: `TailFrameMilliseconds` (`10`), `TailWindowMilliseconds` (`150`), `AudibleFloorLevel` (`-70`, in
dBFS) and `TailBurstThreshold` (`0.25`) (nothing is read from the environment), a `_hasMaxDuration` flag read once from
`session.InputMetadata`, the cap in frames (`_finalSonorantCapFrames`) and the decision of the second pass
(`_tailBurstDetector`, `HasTailNoiseBurst` unless a test supplied another).

**Duration cap for short utterances (burst-triggered, two passes)**: the duration predictor of Kokoro gives the final
sonorant token of a very short line ("Nine.", "Morning.") a span of 13 to 15 frames (325 to 375 ms; a frame is 600
samples, 25 ms) and, for some words and voices, the decoder fills the unvoiced remainder of that span with a noise burst
that is heard as a final t ("nine-t") although the phonemes are right. The span is just as long for many words that have
no burst (`twenty`, `happy`, `tomorrow`, in all four voices measured), and capping the token there is harmful: the
decoder is context sensitive, so the shorter final token changes how the earlier part of the word is rendered (the end
of `twenty` was clipped to "twe"). The cap therefore acts only where a burst is found. The unmodified graph cannot be
told to shorten one token, so the engine uses a modified copy of the graph (bundle `b2`, derived from the pinned
upstream int8 graph) that has an optional input `max_duration` (`int64`, shape `[1, N]`, one ceiling in frames for each
padded input token, index 0 the leading pad) that limits the predicted frames of each token, and an extra `duration`
output (the frames per token; the engine does not read it). The engine feeds the input only when the loaded session
declares it. **Pass 1** runs every part with a non-binding ceiling (`UnboundedDuration`) for every token, which gives
exactly the audio of the unmodified graph. **Pass 2** runs only when the part has at most 32 tokens (the gate; the burst
was measured only on short utterances), its last spoken symbol is a sonorant (found by
`KokoroPhonemePipeline.LastSpokenSonorantIndex`, after the closing punctuation, quote marks, spaces and prosody marks
are skipped, plus one for the leading pad) and `HasTailNoiseBurst` finds the burst in the audio of pass 1: the same
ceilings with that token capped at 4 frames (100 ms), enough for the natural decay of the vowel or nasal and too short
for the burst. The audio of pass 2 replaces that of pass 1. A line that ends in a plosive, fricative or affricate is not
eligible (the final consonant may carry the word's own release), a part that is not short is not eligible, and a part
without a burst keeps the audio of pass 1, bit-identical to the unmodified graph. The cap acts on the frames after the
speed division, so at a speed above 1 it binds less often. Because the capped token has a shorter trailing span, a part
that is capped ends about 250 ms earlier than before; this is accepted and is not padded back. The extra inference costs
one more run of the graph for the parts that have a burst only. When the graph has no `max_duration` input (the graph of
bundle `b1`, still installed on machines that have not downloaded `b2` again) nothing is fed, one pass runs and the
three inputs are exactly the old ones, so the audio is unchanged.

**Burst detector**: `HasTailNoiseBurst(samples)` (`internal static`) takes the audio of pass 1. The audible end is the
end of the last whole 10 ms frame (frames counted from the start of the audio) whose RMS level is above -70 dBFS; audio
with no audible end, or an audible end before 150 ms, is not a burst. Over the last 150 ms (3,600 samples) before the
audible end it computes the ratio of the energy of the second difference `x[i] - 2 x[i-1] + x[i-2]` to the energy of the
signal (a high-frequency-weighted measure of noise) and answers yes at 0.25 or more. A sample that is not a finite
number inside the window gives no. The ratio was 0.00 to 0.16 for every end of a word without a burst and 0.29 to 4.7
for every burst measured (four voices, 16 short lines, int8 graph), so 0.25 separates them; a burst below 0.25 is not
detected. The tail burst is deliberately not removed from the audio: an energy-based remover was built and was heard as
a harsh cut-off (see the Listening Fixes 15 and 16 evaluation). The style-vector row index is unchanged (the row for the
token count).

**Key Methods**:

- **OnnxKokoroSynthesisEngine(session, pipeline, voiceStylesBySpeakerId)**: takes ownership of the supplied
  `InferenceSession` (disposed together with this engine). Throws `ArgumentNullException` for any null parameter
  and `ArgumentException` when `voiceStylesBySpeakerId` is empty. Called only from
  `OnnxKokoroEnglishSynthesisModel.CreateBackend`. An `internal` overload with an extra `finalSonorantCapFrames`
  (default 4; 0 or less never binds and runs one pass) and an optional `tailBurstDetector` (`Func<float[], bool>`,
  default `HasTailNoiseBurst`) is the seam the tests use to compare the audio with and without the cap on the same graph
  and to force or refuse the second pass.
- **SampleRate**: the model's own fixed output rate (`24000` Hz); authoritative over the model's best-effort
  `PreferredAudioFormat` hint.
- **Generate(text, speed, speakerId)**: speaks `text` as written - the pipeline is called without annotations, so
  every word has its default reading and nothing is normalized (the plain path, with no analysis). Throws
  `ArgumentNullException` for a null text.
- **GenerateAnnotated(text, annotations, speed, speakerId)**: speaks `text` with the annotations the session
  produced for the segment (offsets relative to `text`): the `en.norm`, `en.spell`, `en.reading` and `en.pron`
  kinds of Text.En are used by the phonemizer and every other kind is ignored. Throws `ArgumentNullException`
  for a null text or null annotations.
- **Synthesize(text, annotations, speed, speakerId)** (private, shared by both): asks the pipeline for the token id
  parts of the text, and for each part pads the ids with `KokoroPhonemeVocabulary.PadTokenId` at both ends, selects the
  requested voice's style-vector row for that part's own token count via `SelectStyleVector`, runs the part with
  `RunPart` (one ONNX Runtime forward pass over the shared `InputIdsTensorName`/`StyleTensorName`/`SpeedTensorName`
  tensors, plus `max_duration` when the graph has it, and a second pass only for a burst, see above), and joins the
  waveforms of the parts in order into one
  `BackendAudio`. Returns an empty `BackendAudio` without running the graph when the pipeline returns no part (empty
  text, or text with no sound in this voice). The model is the int8 (`model_quantized`) graph because the fp16 graph
  overflows to NaN (heard as silence) for roughly one in ten inputs on the CPU execution provider, whereas the int8
  graph produced none in a 150-sentence probe.
- **RunPart(paddedIds, ids, style, speed)** (private): pass 1 with `BuildUnboundedCeilings` (`null` when the graph has
  no `max_duration` input, else `paddedIds.Length` values of `UnboundedDuration`); when the graph has the input,
  `FinalSonorantCapIndex(ids)` names a token and the detector says burst, the cap is written at that index and the part
  is run again; the audio of the last pass is returned.
- **FinalSonorantCapIndex(ids)** (private): `last + 1` (`last` from `KokoroPhonemePipeline.LastSpokenSonorantIndex`, the
  final spoken sonorant token of a part of at most 32 tokens; one more for the leading pad), or `-1` when the cap is 0
  or less, the part is longer or its last spoken symbol is not a sonorant.
- **HasTailNoiseBurst(samples)** *(internal static)*: the burst detector described above; throws
  `ArgumentNullException` for a null array and never throws for any content.
- **SelectStyleVector(speakerId, tokenCount)** (private): selects the 256-element style-vector row for
  `speakerId` at the row index matching `tokenCount`, clamped to the voice's own row count - exactly mirroring
  the proven Python reference pipeline's own `voices[len(ids)]` lookup. Falls back to the first available voice
  for an unrecognized `speakerId` rather than throwing, as a defensive measure beyond
  `ISynthesisModel.ResolveSpeakerId`'s own guarantee.
- **RunProbeInference(session)** *(internal static)*: runs one representative, roughly
  sentence-length inference (40 phoneme tokens, padded) directly against a caller-supplied
  session that has not yet been wrapped by this class, over the same shared tensor names
  `Generate` uses (and a non-binding `max_duration` when the session declares it, since ONNX Runtime refuses a run
  that lacks a declared input), letting `OnnxExecutionProviderSelector.Create` detect a candidate execution
  provider that constructs successfully but fails on the actual graph at `Run()` time (observed
  with DirectML and the `ConvTranspose` operator) before accepting that candidate. The probe token
  id is obtained at call time from a fresh `KokoroPhonemeVocabulary.ToTokenIds("a")` rather than a
  hard-coded numeric literal, so the probe is guaranteed to use a genuinely in-vocabulary token
  (verified against the real vocabulary, not merely asserted in a comment); it throws
  `InvalidOperationException` if `"a"` is somehow not in the embedded vocabulary, which would
  indicate a corrupt or incompatible embedded `tokenizer.json` resource, a condition this probe is
  not designed to recover from. The probe's own content is otherwise irrelevant - only whether the
  execution provider can run the graph at all matters. Propagates `OnnxRuntimeException` for a
  provider that cannot run this model, matching `OnnxExecutionProviderSelector.Create`'s expected
  "try the next candidate" signal.
- **Dispose()**: stops new runs (they throw `ObjectDisposedException`), waits for the runs in progress to finish, then
  releases the loaded `InferenceSession` exactly once. Safe to call more than once and from several threads at once;
  each call returns after the session is released. Every synthesis holds a lease (a counter under a lock) on the
  session for its whole duration, which is what the disposal waits for. It must not be called from inside a run on the
  same thread, which would wait for itself.

**Error Handling**: Construction loads the model into ONNX Runtime and therefore throws when the
requested execution provider is unavailable or the model file is unusable; that exception
propagates out of the model's `CreateBackend` and the core library's
`DefaultSynthesisBackendFactory` to `SpeechSynthesizerFactory`, which converts it into the honest
unavailable fallback. `Generate` and `GenerateAnnotated` throw `ArgumentNullException` for null arguments, and
operational members throw `ObjectDisposedException` after disposal. A word that the pronunciation dictionary
does not have is never an error and never dropped (the pipeline pronounces it from its spelling). `RunProbeInference`
propagates
`OnnxRuntimeException` for an unusable candidate session (the signal
`OnnxExecutionProviderSelector.Create` expects to try the next candidate) and
`InvalidOperationException` for the (not expected to occur) case where the embedded vocabulary
does not recognize its own probe character.

**Accepted Residual Risk (NaN output)**: the generation does not detect or retry a NaN waveform; the
engine runs the model exactly once per part. The int8 graph produced no NaN output in a 150-sentence
probe, so the earlier detect-and-retry logic (needed for the fp16 graph) was removed. A rare NaN
result, if it ever occurs, would be heard as silence for that utterance. This risk is accepted
for the benefit of simpler, deterministic synthesis.

**Dependencies**: `Microsoft.ML.OnnxRuntime` (`InferenceSession`, `DenseTensor<T>`,
`NamedOnnxValue`); `KokoroPhonemePipeline` (same subsystem) and `KokoroPhonemeVocabulary`
(ModelManagementSubsystem, used by the probe and for the pad token); the core library's `ISynthesisBackend`,
`IAnnotatedSynthesisBackend`, `SegmentAnnotation` and `BackendAudio` from the *Speech SynthesisSubsystem
Design*.

**Callers**: `OnnxKokoroEnglishSynthesisModel` constructs the engine from its `CreateBackend`
implementation; the core library's `SpeechSynthesizerEngine` owns the engine and passes it to
each `SynthesisSession` it creates, which calls `GenerateAnnotated` for a segment with annotations and
`Generate` for one without. `RunProbeInference` is additionally called directly (as a
method group, with no engine instance) by `OnnxKokoroEnglishSynthesisModel.CreateBackend` and by
the `tools/KokoroOnnxBenchmark` development tool, both passing it to
`OnnxExecutionProviderSelector.Create` as the `validateSession` probe.
