### OnnxKokoroSynthesisEngine

**Purpose**: Implement the core library's `ISynthesisBackend` and `IAnnotatedSynthesisBackend` seams against
Kokoro v1.0's bare ONNX graph, run directly through ONNX Runtime with no bundled native inference engine. This
is the only type in this package that runs ONNX Runtime inference. It does
not phonemize itself: Kokoro's bare ONNX graph performs only the waveform-generation
forward pass, so the engine gets the token ids of every segment from its constructor-supplied
`KokoroPhonemePipeline` (shared English phonemizer, Kokoro symbols, Kokoro vocabulary) and runs the graph once
for every part the pipeline returns.

**Data Model**: Holds one loaded `InferenceSession`, a `KokoroPhonemePipeline`, every installed voice's raw
style-vector bytes keyed by speaker id (`IReadOnlyDictionary<int, float[]>`), and the disposal state (a disposed flag,
a count of the syntheses in progress and a lock that guards them). `SampleRate`
(`24000`) and `StyleVectorWidth` (`256`) are fixed constants confirmed from the model's own README and this
package's validation spike. `InputIdsTensorName` (`"input_ids"`), `StyleTensorName` (`"style"`), and
`SpeedTensorName` (`"speed"`) are shared `const string` fields used by both the generation and the static
`RunProbeInference` probe, so the two call sites can never name the graph's inputs differently from each other.
The end-of-utterance conditioning has its own constants: `ShortUtteranceMaxTokens` (`32`, the longest part that is
conditioned; internal so a test can state it), the analysis frame and the fade length (both 10 ms, 240 samples), the
noise thresholds (a frame is noise from a first-difference energy ratio of `0.7`, joins a burst from `0.35` with a
zero-crossing rate of `0.15`), the level floor (`-45` dB below the peak of the part), the decay margin (`6` dB) and the
shortest burst (`3` frames, with at most `1` frame inside it that is not noise, and that one not clearly voiced: ratio
under `0.2`), the silence floor (`-70` dBFS) and the short-run ceiling (`-60` dBFS).

**Key Methods**:

- **OnnxKokoroSynthesisEngine(session, pipeline, voiceStylesBySpeakerId)**: takes ownership of the supplied
  `InferenceSession` (disposed together with this engine). Throws `ArgumentNullException` for any null parameter
  and `ArgumentException` when `voiceStylesBySpeakerId` is empty. Called only from
  `OnnxKokoroEnglishSynthesisModel.CreateBackend`.
- **SampleRate**: the model's own fixed output rate (`24000` Hz); authoritative over the model's best-effort
  `PreferredAudioFormat` hint.
- **Generate(text, speed, speakerId)**: speaks `text` as written - the pipeline is called without annotations, so
  every word has its default reading and nothing is normalized (the plain path, with no analysis). Throws
  `ArgumentNullException` for a null text.
- **GenerateAnnotated(text, annotations, speed, speakerId)**: speaks `text` with the annotations the session
  produced for the segment (offsets relative to `text`): the `en.norm`, `en.spell`, `en.reading` and `en.pron`
  kinds of Text.En are used by the phonemizer and every other kind is ignored. Throws `ArgumentNullException`
  for a null text or null annotations.
- **Synthesize(text, annotations, speed, speakerId)** (private, shared by both): asks the pipeline for the token
  id parts of the text, and for each part pads the ids with `KokoroPhonemeVocabulary.PadTokenId` at both ends,
  selects the requested voice's style-vector row for that part's own token count via `SelectStyleVector`, runs
  one ONNX Runtime forward pass over the shared `InputIdsTensorName`/`StyleTensorName`/`SpeedTensorName`
  tensors, and joins the waveforms of the parts in order into one `BackendAudio`. Passes the waveform of each part
  through `ConditionPartAudio` first. Returns an empty
  `BackendAudio` without running the graph when the pipeline returns no part (empty text, or text with no sound
  in this voice). The model is the int8 (`model_quantized`) graph because the fp16 graph overflows to NaN (heard
  as silence) for roughly one in ten inputs on the CPU execution provider, whereas the int8 graph produced none
  in a 150-sentence probe.
- **ConditionPartAudio(ids, audio)** *(internal)*: the gate of the tail conditioning. Applies `SuppressTailNoise` to
  the audio of a part only when the part has at most `ShortUtteranceMaxTokens` tokens and
  `KokoroPhonemePipeline.EndsWithSonorant(ids)` is true, and returns every other part's audio as it is. Both
  conditions are safeguards: the burst was measured only on short utterances (present up to 27 tokens, absent from
  39), and after a final plosive, fricative or affricate a noise at the end (the *t* of `Eight.`, the *s* of `Yes.`,
  the release of `Catch.`) is the word's own and looks the same in the audio, so the phoneme class of the end of
  the word decides, not the audio.
- **SuppressTailNoise(samples)** *(internal static)*: finds the trailing noise burst in a waveform and silences it; it
  does not know the phonemes. The waveform is cut into 10 ms frames and every frame gets its level (dB below the peak of
  the part), the share of its energy that a first difference of the signal keeps (about 0.02 for a voiced sound and 1 to
  2 for noise, a proxy of the share above 3 kHz that needs no Fourier transform) and its zero-crossing rate. The burst
  is the last run of frames that starts at the last strong noise frame (ratio at least `0.7`, level above `-45` dB),
  extends backwards over frames of ratio at least `0.35` and crossing rate at least `0.15` (one frame that is neither
  may lie inside, unless it is clearly voiced - ratio under `0.2` and above `-70` dBFS - which ends the burst before
  it), and lasts at least three frames (30 ms), with at least one voiced frame before it (a frame at or above `-70`
  dBFS with a first-difference ratio under `0.35`, the classification used after the burst; leading silence, leading
  noise-like sound or a burst at the start of the audio is the opening sound of the part, not a tail, and is rejected).
  Audio that is shorter than
  four frames, silent, or holds a NaN or an infinity comes back unchanged. The frames
  from the end of the burst to the end of the part (the last may be a partial one, which is judged with its own length,
  so that every sample that the clearing removes has been judged) are classified by one rule, in this order, the first
  that applies deciding: (1) louder than `6` dB below the burst: not a tail, the candidate is rejected; (2) an
  **absolute** level under `-70` dBFS (the mean power of the frame against a full-scale sample of 1.0): silence;
  (3) a first-difference ratio of at least `0.35` (noise-like): more of the noise; (4) otherwise a voiced frame above
  the silence floor, however quiet, which is part of a decaying tail only if all of the following hold, and the
  candidate is rejected otherwise: at most 14 voiced frames (140 ms); none more than `6` dB above the quietest voiced
  frame before it (no new onset); none in the last 3 frames (30 ms) of the part; and a decay: from 3 voiced frames
  (30 ms) on, the mean level of the second half at least `2` dB below that of the first half (a steady sound is speech,
  not the dying away of the voice), and with one or two voiced frames (a run too short to show a trend) every frame at
  or under `-60` dBFS (the short-run ceiling, 10 dB above the silence floor) and, with two, the second at least `2` dB
  below the first. A steady 10 or 20 ms sound, a rising one and one above `-60` dBFS therefore stay; the one steady
  sound that is cleared is a single 10 ms frame at or under `-60` dBFS, which cannot show a decay (a documented limit).
  There is no other level threshold (in particular none relative to the burst except the
  6 dB margin): audio above the silence floor is either more noise or such a tail, or the noise was a sound of the
  utterance (a fricative inside a word followed by a louder, steady, longer, restarting or end-running voiced sound)
  and is not touched. **Known limit (accepted by the owner, no further detector change):** an inner noise run (a
  fricative) followed by a weak voiced segment that decays naturally (within the tail rule above) and then padding is
  acoustically indistinguishable from a burst followed by the decoder's hum with the waveform-only int8 model (no
  per-token durations), so the detector may clear it. The exposure is limited by the gates: a part of at most 32
  tokens, whose last spoken phoneme is a sonorant, with a voiced frame before the noise. Documented
  limits: audio under the silence floor is silence however it looks; a noise-like frame after the burst is judged by the
  first-difference ratio alone (without the zero-crossing rate, which two of the 247 real noise-like frames after a
  burst, one in a fixed case, do not reach), so a quiet tonal sound of more than 2 kHz is taken as noise; and the voiced
  sound before the burst loses the loudness of its last 10 ms to the fade. The silence
  floor was measured on 603 real renderings (29 voices): the padding of the decoder lies at -103 dBFS (median) and
  under, the hiss plateau at -80 to -91 dBFS, and 99.9 % of the leading and 97 % of the trailing padding frames lie
  under -70 dBFS; the burst itself is at -17 to -48 dBFS. The short-run ceiling was measured on the 52 conditioned real
  tails of three or more voiced frames, whose last voiced frame lies at -69.9 to -52 dBFS (49 of 52 at or under -60);
  in the 603 renderings the only bursts with one or two voiced frames (15 of 249, 8 with one and 7 with two) are all of
  words that end in an obstruent (`Yes.`, `Catch.`, `Damage.`), which the gate never conditions: none ends in a sonorant.
  When a burst is found, the
  result is a copy in which the 10 ms before the burst fade out with a raised cosine and everything from the burst to
  the end is zero (not only the burst itself: the quiet noise and the decaying hum that follow it are part of the same
  artifact and would be left as an isolated ghost after a gap; measured in *Listening Fixes 15*). The number of samples
  never changes (so the pause the engine already adds after the speech is neither longer nor shorter), the start of the
  audio is never touched (a fixed trim of the start was reported to remove onset energy of words) and audio without a
  burst is returned as the same array. Throws `ArgumentNullException` for a null array. The thresholds were fitted to
  the measurements in `docs/evaluation/phonemes-en/renderers.md` (*Listening Fixes 15*).
- **SelectStyleVector(speakerId, tokenCount)** (private): selects the 256-element style-vector row for
  `speakerId` at the row index matching `tokenCount`, clamped to the voice's own row count - exactly mirroring
  the proven Python reference pipeline's own `voices[len(ids)]` lookup. Falls back to the first available voice
  for an unrecognized `speakerId` rather than throwing, as a defensive measure beyond
  `ISynthesisModel.ResolveSpeakerId`'s own guarantee.
- **RunProbeInference(session)** *(internal static)*: runs one representative, roughly
  sentence-length inference (40 phoneme tokens, padded) directly against a caller-supplied
  session that has not yet been wrapped by this class, over the same shared tensor names
  `Generate` uses, letting `OnnxExecutionProviderSelector.Create` detect a candidate execution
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

**Dependencies**: `Microsoft.ML.OnnxRuntime` (`InferenceSession`, `DenseTensor<T>`, `NamedOnnxValue`);
`KokoroPhonemePipeline` (same subsystem, token ids and the `EndsWithSonorant` test of the end of a part) and
`KokoroPhonemeVocabulary` (ModelManagementSubsystem, used by the probe and for the pad token); the core library's
`ISynthesisBackend`, `IAnnotatedSynthesisBackend`, `SegmentAnnotation` and `BackendAudio` from the *Speech
SynthesisSubsystem Design*.

**Callers**: `OnnxKokoroEnglishSynthesisModel` constructs the engine from its `CreateBackend`
implementation; the core library's `SpeechSynthesizerEngine` owns the engine and passes it to
each `SynthesisSession` it creates, which calls `GenerateAnnotated` for a segment with annotations and
`Generate` for one without. `RunProbeInference` is additionally called directly (as a
method group, with no engine instance) by `OnnxKokoroEnglishSynthesisModel.CreateBackend` and by
the `tools/KokoroOnnxBenchmark` development tool, both passing it to
`OnnxExecutionProviderSelector.Create` as the `validateSession` probe.
