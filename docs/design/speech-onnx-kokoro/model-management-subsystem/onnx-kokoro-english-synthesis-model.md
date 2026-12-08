### OnnxKokoroEnglishSynthesisModel

**Purpose**: Be this package's one real, concrete `ISynthesisModel`, backing the bare ONNX export
`onnx-community/Kokoro-82M-v1.0-ONNX` (Kokoro-82M v1.0, upstream `hexgrad/Kokoro-82M` lineage), run
directly through ONNX Runtime with no bundled native inference engine. Text-to-phoneme conversion is
owned by this package, because this v1.0 ONNX export performs only the final waveform-generation forward pass:
this class supplies the shared English text analysis (`TextAnalyzer`) and constructs the engine with the
`KokoroPhonemePipeline` that phonemizes with the Phonemes.En library.

**Data Model**: No persistent instance state beyond a constructor-supplied, optional ordered list
of preferred execution provider names (`_preferredExecutionProviderNames`), forwarded unchanged to
`OnnxExecutionProviderSelector.Create`. `ModelId = "kokoro-onnx-v1_0-en"`. `VoiceParameterId =
"voice"`. `SharedAnalyzer` is one lazily created Text.En `EnglishTextAnalyzer` (annotations: normalization
and reading) shared by all instances. `BundleContents` (internal) declares the 30 vendor files: the `int8` ONNX
graph variant
(`onnx/model_quantized.onnx`) and 29 voice style-vector `.bin` files (one per
declared English voice, each an exact `(510, 256)` float32 array - 522,240 bytes - except the
bundled default blend voice `af`, which is `(512, 256)` - 524,288 bytes), each with its original
`resolve/main` Hugging Face address and an
independently-computed SHA-256 checksum recorded directly in this class's own source, fetched
through a locally configured download mirror because the development sandbox could not reach
Hugging Face directly. The graph entry is a **derived file**: the upstream onnx-community graph
(`UpstreamModelFile`, internal, 92,361,116 bytes, SHA-256 `fbae9257...1478`, kept as provenance and as the
input of the derivation) with the optional `int64` input `max_duration` (`[1, sequence_length]`), the `Min` node
that clamps the predicted token durations by it and the `int64` output `duration`
(`[sequence_length]`) added by the model bundler's `kokoro-duration-cap` transformation, plus a `metadata_props`
note stating the modification; the entry carries the same original address and its own pin
`DerivedModelSha256` (92,361,631 bytes). The weights and every other node are the upstream bytes. The bundler
re-derives the file from the pinned upstream file and proves the pin (`verify`). `BundleName =
"kokoro-en-v1.0-int8-b2"`. The public static `Bundles` holds
one `SpeechModelBundle`: `{SpeechModelBundle.ModelsReleaseBaseUri}kokoro-en-v1.0-int8-b2.zip`
pinned by its zip SHA-256 (107,544,941 bytes), with `BundleContents` as its contents. The mirror path is
`{mirror}/kokoro-onnx-v1_0-en/kokoro-en-v1.0-int8-b2.zip`; `ModelRelativeInstallPath` (and so the install layout) is
unchanged from b1, so a forced download replaces the graph in place.

**Key Methods**:

- **Id / DisplayName / Role / Parameters / AudioTagSupport**: `Role = Synthesis`, one tunable
  `ChoiceParameter` named `voice` (29 options spanning this model's American/British English
  voices only, default `af_heart`), `AudioTagSupport = None` (Kokoro has no native inline Natural
  Language Audio Tag concept; the capability profile, below, strips unsupported tags and renders
  pauses as real silence through the default profile).
- **CapabilityProfile** *(explicit interface member)*: the shared `KokoroCapabilityProfile` (internal helper of this
  unit, below).
- **LicenseName / LicenseUrl**: `LicenseName = "Apache-2.0"` and `LicenseUrl` pointing at the
  canonical `https://www.apache.org/licenses/LICENSE-2.0` full text, the license of the upstream
  `hexgrad/Kokoro-82M` model lineage.
- **DownloadDescriptor**: `SpeechModelBundle.CreateDescriptor(Bundles)` - the one zip of the bundle,
  installed at its file name in the staging directory; `ModelRelativeInstallPath =
  "onnx/model_quantized.onnx"`.
- **InstallAsync(stagedFilesDirectory, cancellationToken)** *(public)*: delegates to
  `SpeechModelBundle.InstallAsync(Bundles, ...)`, which rejects unsafe entry names, extra or missing
  entries and any file whose SHA-256 differs from its `BundleContents` pin (throwing
  `InvalidDataException`), extracts the vendor files to their install paths, copies the bundle's
  `LICENSE`, `NOTICE`, `README.txt` and `model.json` to `licenses/kokoro-en-v1.0-int8-b2/` and deletes
  the zip. A failure leaves no partial install, because the downloader abandons the staging directory.
- **ISynthesisModel.CreateBackend(installedModelDirectory)** *(public)*: builds the ONNX Runtime
  session via `OnnxExecutionProviderSelector.Create(modelPath, _preferredExecutionProviderNames,
  OnnxKokoroSynthesisEngine.RunProbeInference)`, so every accelerated candidate the selector tries
  is also probed with a representative inference before being accepted - catching a provider that
  constructs successfully but fails on the actual graph at `Run()` time (observed with DirectML
  and the `ConvTranspose` operator), which construction alone cannot detect - then reads every
  declared voice's `.bin` file into a flattened `float[]` keyed by its index in `VoiceOrder` (the
  engine-specific integer speaker id), and constructs and returns a loaded
  `OnnxKokoroSynthesisEngine` from the session, a `KokoroPhonemePipeline` over a fresh
  `KokoroPhonemeVocabulary`, and the loaded voice styles. This model's phoneme vocabulary is not
  downloaded at all - it is embedded directly in this package, since it is small, fixed, and
  versioned together with this class's own token-id handling code.
- **ISynthesisModel.PreferredAudioFormat** *(public)*: mono `24000` Hz, matching
  `OnnxKokoroSynthesisEngine.SampleRate`, this model's own fixed output sample rate confirmed from
  the upstream README and this package's own validation spike.
- **ISynthesisModel.ResolveSpeakerId(parameterValues)** *(public, explicit interface member)*:
  reads the selected `voice` parameter value (falling back to `DefaultVoice = "af_heart"` for a
  null bag, a missing key, or a non-string value), and resolves it to its ordinal index within
  `VoiceOrder` - the engine-specific integer speaker id - falling back to the default voice's
  index for an unrecognized value. Never throws.

**Error Handling**: `CreateBackend` throws `ArgumentException` for a null or empty installed-model
directory (`ArgumentException.ThrowIfNullOrEmpty`). A missing or unreadable voice `.bin` file, an
accelerated-provider load failure, or a probe failure (an accelerated candidate that loads but
cannot actually run this model) inside `OnnxExecutionProviderSelector.Create`, propagates
unchanged to the caller - handled identically to a download/install failure by Speech's
`SpeechSynthesizerFactory`, which degrades it to the honest unavailable synthesizer. CPU is
always the final, unprobed fallback, so `CreateBackend` only fails this way for a genuinely
malformed or unreadable model file. The ONNX session itself is created before any voice-style
file is read, so this method holds the session in a local variable across that later work and
disposes it itself (in a `catch` block, before rethrowing) if reading a voice file or
constructing the vocabulary/pipeline fails - the only way to avoid leaking the native session
handle, since the `OnnxKokoroSynthesisEngine` that would otherwise own its lifetime is never
constructed on that failure path.

**Voice Subset**: this release ships 54 named voices across multiple languages; this
class declares only its 29 American/British English voices, because this package's phonemization only
converts English text to phonemes - feeding the model's Japanese or
Mandarin voices through an English-only phonemizer would mispronounce their own language's text.
**Caveat for the British voices** (`bf_*`, `bm_*`): the phonemes are always General American, so a British voice
speaks American pronunciations in its own voice quality (for example the `r` in `car` is pronounced). Their
listening quality has not been evaluated separately; British English phonemes are deferred. The same caveat is
in the type remarks of the class and in the package README.
Adding a further English voice later is purely additive: download and verify its `.bin` file, add
one `VoiceOrder`/`VoiceLabels` entry and one `BundleContents` file entry, and publish a new bundle revision
(the next `-bN`) whose zip pin replaces the one in `Bundles`; no other code in this class needs to change.

**KokoroCapabilityProfile (internal helper of this unit).** The model's `IModelCapabilityProfile`, the same logic as the
Piper model's profile: the library's `DefaultModelCapabilityProfile` renders the plan (tags, pauses, parameter
overrides, ellipsis pauses, annotations), after the spans were cut into one group per analyzer-declared sentence (a
break inside a plain-text span, or next to a tag), each group rendered on its own, then `JoinClauses` joins every
segment that ends in a clause mark (`,`, `;` or `:`, where the core chunker split a sentence), a dash or a word (a long
clause the core chunker cut) to the segment after it within the same group, with one space between them and the
annotations of the second shifted to their place, so the voice speaks a sentence as one utterance with its commas in
place, as it was trained to. Two segments stay apart when anything sets them apart: a segment without text (a pause),
silence after the first or before the second, different parameter overrides, a first segment that ends a sentence (`.`,
`!`, `?` or an ellipsis), a sentence boundary the analyzer declared, or a joined text longer than `MaxJoinedLength` (300
characters, the Piper budget; the engine still cuts what phonemizes to more than 510 symbols at the best phrase
boundary, so no text is lost). Why: every Kokoro call pads its audio with about 0.3 s of silence before and 0.5 to 0.7 s
after the speech, so each clause as its own utterance leaves a gap of 0.8 to 1.0 s at every comma (flagged by a listener
at `In 6 years, he had heard it 11 times.`); in one utterance the comma is the voice's own pause of 0.14 to 0.5 s, and
the reference pipeline of the model never cuts a text at a comma either. The silence at the start and end of every call,
which also sits between two sentences, is not touched. It needs nothing of the core library but its public chunking and
plan types.

**Style Vectors Indexed by Utterance Length**: each voice's `.bin` file is a flattened `(rows,
256)` float32 array, and the row selected for one utterance depends on that utterance's own
phoneme-token count - see `OnnxKokoroSynthesisEngine`'s row-selection logic (one row per part of a long
segment), which
mirrors the proven Python reference pipeline exactly.

**Why the int8 Graph**: the `int8` (`model_quantized`) variant (92,361,116 bytes, about 88 MiB)
was chosen over the `fp16` variant (163,234,740 bytes) because the fp16 graph overflows to NaN
(heard as silence) for roughly one in ten inputs on the CPU execution provider, whereas the int8
graph produced none in a 150-sentence probe, runs at the same speed (real-time factor about 0.27
on CPU), and downloads about 71 MB less.

**Dependencies**: `ISynthesisModel`, `SpeechModelBundle`, `SpeechModelDownloadDescriptor`, `SpeechModelDownloadFile`,
`ChoiceParameter`, `ChoiceParameterOption`, `OnnxExecutionProviderSelector` (the sibling SpeechOnnx system's shared
helper), `OnnxKokoroSynthesisEngine`, `KokoroPhonemePipeline`, `KokoroPhonemeVocabulary`, `EnglishTextAnalyzer` and
`TextEnAnnotationSelection` (Text.En), `ISynthesisBackend`, Microsoft.ML.OnnxRuntime's `InferenceSession`; for the
capability profile `IModelCapabilityProfile` with `DefaultModelCapabilityProfile`, `SpeechPlan` and `SpeechSegment`.

**Callers**: `SpeechModelCatalogKokoroExtensions.AddKokoroModels` (registers this instance through
`SpeechModelCatalog.AddModels`); `SpeechModelDownloader` (fetches and checksum-verifies the
bundle zip, then calls `InstallAsync`); the non-shipped `ModelBundler` tool (reads `BundleName` and
`BundleContents` through `InternalsVisibleTo` to build the bundle); the Speech library's
`DefaultSynthesisBackendFactory` (invokes the public `CreateBackend` member); `SynthesisSession`
(consumes the public `ResolveSpeakerId` member once per synthesized segment); and hosts or
composition code that read `PreferredAudioFormat` before engine construction.
