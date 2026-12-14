# Synthesizing Speech

`SpeechSynthesizerFactory.LoadAsync(...)` composes an `ISpeechSynthesizerEngine` over an
installed `ISynthesisModel`, mirroring `SpeechRecognizerFactory`'s nothing-throws-at-composition
contract: it never throws for an ordinary machine state, and instead returns an engine reporting
`IsAvailable == false` for a model that is not installed, a machine with no speakers, or a
missing speech-engine native runtime. A playback device is bound later, per session (or per
one-shot call), not at `LoadAsync` time.

```csharp
using DemaConsulting.Speech.AudioSubsystem;
using DemaConsulting.Speech.ModelManagementSubsystem;
using DemaConsulting.Speech.ModelManagementSubsystem;
using DemaConsulting.Speech.Onnx.Kokoro;
using DemaConsulting.Speech.SynthesisSubsystem;

// 1. The catalog is the library's only "what models exist" entry point - nothing below names a
//    concrete model class, so new models added in a future release show up automatically.
using var catalog = new SpeechModelCatalog().AddKokoroModels();

// 2. Pick a synthesis model. Any model with the synthesis role will do - this is the idiomatic
//    pattern for an app that just wants "a" text-to-speech model:
var descriptor = catalog.Enumerate().First(d => d.Role == SpeechModelRole.Synthesis);
// To pick a *specific* model when more than one of the same role is registered, match on its
// id instead: catalog.Enumerate().First(d => d.Id == "kokoro-onnx-v1_0-en");
var model = (ISynthesisModel)descriptor.Model;

// 3. Ensure the chosen model is downloaded before first use. Safe to call unconditionally on
//    every launch - it's a cheap no-op once installed.
await catalog.DownloadAsync(model.Id);

// 4. Create a playback device matching the model's own preferred audio format hint.
var playbackDevice = new AudioDeviceFactory().CreatePlaybackDevice(
    AudioDeviceSelection.SystemDefault,
    model.PreferredAudioFormat);

// 5. Load the engine and speak a one-shot phrase through the engine-level convenience overload,
//    which internally creates a session, speaks, and disposes the session again.
await using var engine = await SpeechSynthesizerFactory.LoadAsync(model, catalog);

if (engine.IsAvailable)
{
    await engine.SpeakAsync(playbackDevice, "Welcome. [short pause] Let's get started!");
}
```

For a model that declares a `ChoiceParameter` or `NumericParameter` for voice/speaker selection
(such as `OnnxKokoroEnglishSynthesisModel`'s `voice` parameter, or
`OnnxPiperLibriTtsEnSynthesisModel`'s numeric `speaker` parameter), pass a
`parameterValues` bag keyed by each declared parameter's `Id` to `LoadAsync(...)` to select a
non-default value:

```csharp
await using var engine = await SpeechSynthesizerFactory.LoadAsync(
    model,
    catalog,
    parameterValues: new Dictionary<string, object> { ["voice"] = "bm_george" });
```

A `null` (or omitted) `parameterValues` bag resolves to every declared
parameter's own default value, including whichever speaker/voice a model's `ResolveSpeakerId`
hook treats as its default. A supplied key naming a parameter the model does not declare is
silently ignored (composition still succeeds, with only an `Info`-level diagnostic reported if a
sink is wired up) so one settings dictionary stays reusable across different models, but a
supplied value for a parameter the model *does* declare that fails that parameter's own
validation (wrong CLR type, out of range, a fractional value for a whole-number-only parameter,
or a string matching no declared `ChoiceParameterOption`) throws `ArgumentException` synchronously
from `LoadAsync(...)` naming the parameter, the model, and the reason the value is invalid -
`SpeechRecognizerFactory.LoadAsync`'s `parameterValues` argument follows the same rule.
`model.PreferredAudioFormat` is likewise only a best-effort playback
hint: after the engine loads, every session created from it always treats the loaded engine's
actual `SampleRate` as authoritative and resamples whenever needed. This is a session-level choice: it is
independent of, and does not disturb, the existing per-segment Natural Language Audio Tag
speed/volume overrides described
above, which continue to apply per rendered segment regardless of which voice is selected. The
demo's Text-to-Speech panel exposes this same choice as a combo box in its embedded Model
Settings panel for any model that declares a `ChoiceParameter`.

Under the hood, `SpeakAsync` runs the text through the same normalize/tag-parse steps as above,
then a Layer 2 rendering step decides, tag by tag, how to realize each `TaggedTextSpan` against
the selected model's own declared audio-tag support (`IModelCapabilityProfile`):

- **Native** support passes a tag through unchanged as its canonical bracket text, letting a
  model that understands the vocabulary directly consume it as a control token.
- **Parameter-mapped** support approximates a pace or delivery/volume tag as a numeric parameter
  override on the surrounding narration (for example, `[fast]` maps to a speed multiplier), and
  silently strips a tag with no such convention.
- **None** strips every tag except pauses to plain narration, so speech is never worse than
  reading the underlying text aloud.
- A pause tag (`[short pause]`/`[long pause]`) always renders as a real timed silence segment
  regardless of a model's declared support, since honoring a pause requires no model cooperation.

**The ONNX Kokoro and Piper models declare `None`**
(`OnnxKokoroEnglishSynthesisModel` and `OnnxPiperLibriTtsEnSynthesisModel`), so every non-pause tag is stripped to plain
narration for them - the plain words are always spoken regardless, per the "never worse than plain narration" guarantee
above. **`OnnxChatterboxTurboEnglishSynthesisModel` declares `Native`**: its capability profile maps the callers' tags
(for example `[laughs]`, `[clears throat]` and `[gasp]`) to the model's internal native tokens - `[laugh]`,
`[clear throat]` and `[gasp]` are those internal tokens, not tags you type - and handles the mood tags described under
the "Mood tags" subsection of the Chatterbox Turbo section below. `ParameterMapped` is fully implemented and exercised
by tests, ready for a future or host-supplied model to declare, but no shipped model currently uses it.

For a host implementing its own `ISynthesisModel` that declares `ParameterMapped`, only seven
tags have a built-in conservative mapping - every other non-pause tag (all emotion and non-verbal
tags, the mood tags, `[emphasis]`, and `[breathy]`) has no built-in convention and is always silently stripped
even under `ParameterMapped`; pause tags are never affected by this stripping and always render
as timed silence, per the pause-handling rule above. A model author whose engine needs
sentence-level context can also supply an optional text analyzer and receive annotations in its
backend; see "Text analysis for model authors" in the usage guide, and "English Text Analysis" for the English analyzer.

| Tag | Mapped parameter convention | Shift |
| --- | --- | --- |
| `[fast]` | pace parameter (id contains `tempo`, `rate`, or `speed`) | `+15%` of declared range |
| `[very fast]` | same | `+30%` of declared range |
| `[slow]` | same | `-15%` of declared range |
| `[very slow]` | same | `-30%` of declared range |
| `[loud]`/`[shouting]`/`[screams]`/`[shout]` | volume (id: `volume`, `loudness`, `gain`) | `+20%` of declared range |
| `[soft]` | same | `-20%` of declared range |
| `[whispers]`/`[whispering]` | same | `-35%` of declared range |

Each shift is applied once, to the model's own declared default value for that parameter, clamped
to the parameter's `Minimum`/`Maximum`. The override is not scoped to a single sentence: it applies
to every `SpeechSegment` produced from the text accumulated since the previous flush point (a
`[short pause]`/`[long pause]` tag, or the end of the input), including text already buffered before the
tag - and a later tag mapped to the same parameter before the next flush overwrites the earlier
value rather than combining with it. A model with no `NumericParameter` matching one of these id
conventions simply never receives the override for that tag, and the tag is silently stripped
instead - consistent with the "never worse than plain narration" guarantee.

The rendered result is an ordered `SpeechPlan` of `SpeechSegment`s, which a sentence/clause-sized
chunker further splits so that synthesis and playback can pipeline: an earlier chunk plays on the
playback device while a later chunk is still being synthesized, rather than waiting for an entire
utterance's inference to finish before any sound is heard. Calling `StopAsync()` cancels an
in-flight `SpeakAsync` call deterministically (for example, in response to a user interruption)
and is a safe no-op when nothing is speaking. A synthesis-engine fault or a playback device that
drops mid-utterance fails the awaited `SpeakAsync` task honestly rather than hanging or crashing
the process.

The library provides three production synthesis models (each also reports its license
programmatically via `ISpeechModel.LicenseName`/`LicenseUrl`, without requiring you to parse
this prose or `DisplayName`), all running directly on ONNX Runtime. None of them bundles its model bytes with this
library; `SpeechModelCatalog.DownloadAsync` fetches each one only when you explicitly request it.

The `DemaConsulting.Speech.Onnx.Kokoro` package adds the Kokoro model
through `AddKokoroModels()`: **`OnnxKokoroEnglishSynthesisModel`** (`kokoro-onnx-v1_0-en`,
Kokoro v1.0 running directly on ONNX Runtime, 24,000 Hz, licensed **Apache-2.0**). It declares a
29-value English `voice` `ChoiceParameter` (default `af_heart`) whose voices are distinct in accent, gender and
vocal character, and declares no audio-tag support. Kokoro has no discrete emotion parameter (no happy/sad/excited
control); expressiveness is limited to voice choice plus the existing speed/length-scale and Natural Language Audio
Tag mechanisms described above. The `DemaConsulting.Speech.Onnx.Piper` package adds a second model
through `AddPiperModels()`: **`OnnxPiperLibriTtsEnSynthesisModel`**
(`piper-onnx-libritts-r-en-us-medium`, the Piper LibriTTS-R English (US) medium voice running directly on ONNX
Runtime, 904 speakers, 22,050 Hz, licensed **CC BY 4.0**, no audio-tag support); all 904 speakers are selectable by
plain numeric index (`0`-`903`) through its declared `NumericParameter` named `speaker`, because LibriTTS-R has no
published human-readable speaker names. Both are described in "Kokoro and Piper" below. The third synthesis model,
the Chatterbox Turbo voice-cloning model, is
described in the "Chatterbox Turbo" subsection below and in the CLI subsection "Reference voices
(Chatterbox Turbo)".

## Kokoro and Piper

The two ONNX Runtime English voices, Kokoro v1.0 (`kokoro-onnx-v1_0-en`) and Piper LibriTTS-R
(`piper-onnx-libritts-r-en-us-medium`), run a voice graph that takes phonemes, not text, so these packages do the
whole text-to-speech pipeline themselves and no speech-engine native library or espeak-ng is involved. Both build on
the same two packages of this repository, which flow in transitively: `DemaConsulting.Speech.Text.En`
(see "English Text Analysis") and `DemaConsulting.Speech.Phonemes.En`.

```bash
speech-cli download kokoro-onnx-v1_0-en
speech-cli speak --tts-model kokoro-onnx-v1_0-en --tts-param voice=af_heart --text "I will record the record." \
  --output-audio kokoro.wav

speech-cli download piper-onnx-libritts-r-en-us-medium
speech-cli speak --tts-model piper-onnx-libritts-r-en-us-medium --tts-param speaker=5 \
  --text "Call 555-0100 or write to help@example.com." --output-audio piper.wav
```

In code, register the package and select the voice with a parameter exactly as for the other models:

```csharp
using DemaConsulting.Speech.ModelManagementSubsystem;
using DemaConsulting.Speech.Onnx.Piper;
using DemaConsulting.Speech.Onnx.Piper.ModelManagementSubsystem;
using DemaConsulting.Speech.SynthesisSubsystem;

using var catalog = new SpeechModelCatalog().AddPiperModels();
await catalog.DownloadAsync(OnnxPiperLibriTtsEnSynthesisModel.ModelId);
var model = (ISynthesisModel)catalog.Enumerate().First(d => d.Model.Id == OnnxPiperLibriTtsEnSynthesisModel.ModelId).Model;
await using var engine = await SpeechSynthesizerFactory.LoadAsync(
    model, catalog, parameterValues: new Dictionary<string, object> { ["speaker"] = 5 });
```

**How the text is spoken.** A session analyzes each request before it is synthesized, so these behaviors apply to
everything spoken through `SpeakAsync`, `SynthesizeAsync` and the CLI:

- Numbers, currency, dates, times, units, abbreviations and acronyms are written out as words (`$1,250.50`,
  `March 14th`, `Dr.`, `FBI`), URLs and e-mail addresses are read piece by piece (`john.smith@example.com` is `john dot
  smith at example dot com`) and identifiers such as `A4` or `MP3` are spelled; see "English Text Analysis" for the
  full list and its limits.
- Heteronyms are read by meaning: in `I will record the record` the verb and the noun get different stress, as do
  `present`, `lead`, `read` (in clear cases), `wind` and the other 207 words of the inventory. The reading model
  decides one sentence at a time and can be wrong; see "Accuracy" in the text analysis chapter.
- Words are pronounced from the CMU Pronouncing Dictionary and the sound rules for inflections. A word that no
  dictionary knows (a name, a product, a typo) is spoken by a small trained letter-to-sound model rather than skipped,
  so unusual words are spoken but not always as a person would say them. A product name written with a capital letter in
  the middle (`DocPilot`, `PowerShell`, `OneDrive`, `ChatGPT`, `macOS`) that the dictionary lacks is spoken as the
  separate words it is made of when each part is a known word, a letter name for a single lower-case first letter or a
  closing run of capitals (`mac O S`, `Chat G P T`); a name that is known as a whole (`GitHub`, `YouTube`, `McDonald`)
  and a name with a part that is not a word (`TikTok`, `DeShawn`) are spoken as before. A host can correct a word with a
  pronunciation override dictionary (see "Pronunciation Overrides").
- A long text is split between words, preferably at a comma, a colon or the end of a sentence, into parts that fit the
  voice graph (Kokoro takes at most 510 phoneme tokens; a Piper part holds at most 384 phoneme symbols), and the audio
  of the parts is joined; text is never truncated.
- Kokoro reduces the common function words (`the`, `of`, `to`, `and`, ...) the way its training data does, and Piper
  reduces a table of function words as well.

A host that calls a model's backend directly, outside a synthesis session, with plain `Generate(text, ...)` gets the
default reading of every word and no text normalization (digits are read digit by digit); only the session path
analyzes the text.

**Kokoro.** The `voice` parameter chooses one of 29 English voices (default `af_heart`). The British voices (`bf_*`,
`bm_*`) are given American phonemes, so expect an American pronunciation spoken in a British voice. Kokoro has no
audio-tag support.

**Piper.** The `speaker` parameter chooses one of 904 speakers by number, `0` to `903` (default `0`); LibriTTS-R
publishes no speaker names and the speakers differ in quality. Speaking speed has no parameter of its own: the voice's
length scale is divided by the library's speed argument (1.0 unless a caller asks otherwise). The voice produces
22,050 Hz mono audio. The speaking style is this repository's rule-based approximation of the espeak-ng phoneme style
the voice was trained with, not espeak-ng itself, so some words, stress and reductions differ from the original Piper
output.

**Downloads.** Neither voice is bundled. `SpeechModelCatalog.DownloadAsync` (or `speech-cli download <id>`) fetches
Kokoro as one bundle, `kokoro-en-v1.0-int8-b2.zip` (about 108 MB), from the project's `models` release on GitHub: the
voice files of the `onnx-community/Kokoro-82M-v1.0-ONNX` repository unchanged and its model graph in a documented,
pinned derivation (one added optional input and output, same weights; see "Model downloads, mirrors and firewalled
environments" in Usage), with the Apache-2.0 license, a notice and a `README.txt`. An existing Kokoro installation from
the earlier bundle `kokoro-en-v1.0-int8-b1` keeps working with its old graph; the library recognizes that the model now
pins the newer bundle (`SpeechModelDescriptor.IsUpdateAvailable`), and a plain download - `DownloadAsync` or
`speech-cli download kokoro-onnx-v1_0-en`, no `--force` needed - installs the current bundle beside the old one and
switches to it (it carries the fix for the noise burst at the end of very short lines), keeping the old bundle until a
later cleanup; see "Model updates, retention and the on-disk layout" in Usage. The Piper voice is fetched the same way,
as `piper-en-us-libritts-r-medium-20261122-fp32-b1.zip` (about 79 MB): the voice's three unchanged files from
`rhasspy/piper-voices` (the graph, its configuration and its model card) with the CC BY 4.0 license, a notice with the
full attribution and a `README.txt`. Each download is verified by SHA-256, and every file extracted from a bundle is
verified against its own pin. A download mirror serves the bundles at
`<mirror>/kokoro-onnx-v1_0-en/kokoro-en-v1.0-int8-b2.zip` and
`<mirror>/piper-onnx-libritts-r-en-us-medium/piper-en-us-libritts-r-medium-20261122-fp32-b1.zip` (see "Model downloads,
mirrors and firewalled environments" in Usage). A Piper voice installed by an earlier version, from its earlier
packaging, keeps working; because it lacks the bundle's metadata the library reports an update for it, and downloading
it again installs the bundle beside it and switches to it.

**Licenses and attribution.** Kokoro is Apache-2.0. The Piper voice is **CC BY 4.0**, as its model card declares, an
attribution license: credit the LibriTTS-R corpus (Koizumi et al., 2023; CC BY 4.0; OpenSLR resource 141,
<https://www.openslr.org/141/>) and the Piper project (Rhasspy) when you redistribute the voice or audio generated by
it. **Lineage:** the model card also states that the voice was fine-tuned from the English Lessac medium voice, which
was trained on the Blizzard Challenge 2013 Lessac data; that data is licensed for non-commercial research use only.
Review the upstream terms and decide whether the voice fits your use. The suggested credit is in the Piper package's
`THIRD-PARTY-NOTICES.md`, and the bundle's `NOTICE` is installed with the voice under `licenses/`. The pronunciation
data of both packages is derived from the CMU Pronouncing Dictionary only (a BSD-style license; the notice is in the
`DemaConsulting.Speech.Phonemes.En` package), and the letter-to-sound model is trained on that dictionary by this
repository.

## Chatterbox Turbo

The optional `DemaConsulting.Speech.Onnx.ChatterboxTurbo` package adds a voice-cloning synthesis
model through `AddChatterboxTurboModels(options)`: `OnnxChatterboxTurboEnglishSynthesisModel`
(`chatterbox-turbo-onnx-en`, 24,000 Hz, licensed **MIT**). It has no built-in voices; you supply short
reference clips (1 to 30 seconds, WAV or FLAC of any sample rate and channel count, or in-memory
samples) and the model speaks in that voice:

```csharp
using DemaConsulting.Speech.ModelManagementSubsystem;
using DemaConsulting.Speech.Onnx.ChatterboxTurbo;
using DemaConsulting.Speech.Onnx.ChatterboxTurbo.ModelManagementSubsystem;

var options = new ChatterboxTurboModelOptions
{
    ReferenceVoices = [ChatterboxTurboReferenceVoice.FromFile("narrator", "narrator.wav")],
    // Or: ReferenceVoiceDirectory = "voices",   // every .wav and .flac file becomes a voice
};

var catalog = new SpeechModelCatalog().AddChatterboxTurboModels(options);
```

### Reference voice packs

The package bundles no voice audio, but the core package can download an optional **reference-voice
pack** and keeps a folder for your own clips, and the model lists all of them as voices
automatically when registered through `AddChatterboxTurboModels(options)` (set `IncludeStoreVoices = false`
to opt out). The built-in pack is **voice-zero 1.0** by OwenTyme (154 clips, **CC0 1.0 Universal**,
[source](https://github.com/OwenTyme/voice-zero)). Install it with `ReferenceVoiceLibrary`:

```csharp
using var voices = new ReferenceVoiceLibrary(catalog.Store);
// ~570 MiB download, ~572 MiB installed with emotions
await voices.InstallPackAsync(ReferenceVoicePack.VoiceZero10.Id);
// Base voices only (about 44 MiB installed): InstallPackAsync(id, includeEmotions: false)
// Your own .wav/.flac clips go in voices.UserDirectory (voices.EnsureUserDirectory() creates it).
```

The download is the whole upstream archive, verified against its published SHA-256 and fetched through the same
mirror-aware downloader as models (with a mirror configured the path is `{mirror}/voice-zero-1.0/voice-zero-1.0.zip`);
only the voice clips, the license files and (by default) the emotion clips are kept: about 44 MiB for the 154 base
voices, plus about 528 MiB for the emotion variants (13 moods per voice: anger, calm, confused, enthused, excited,
frustrated, happy, neutral, sad, shout, surprised, tired, worried). Pass `includeEmotions: false` to skip them;
installing again with emotions over a voices-only install downloads the pack again and installs it beside the
voices-only one, switching to the new install once it is complete (the voices already in use stay in place, and a failed
or canceled re-download leaves them active; the old folder is kept as the previous version until a later cleanup).
Concurrent installs of the same pack run one after another. `ReferenceVoiceLibrary.UninstallPackAsync` waits for an
in-flight install or uninstall of that pack (honoring its `CancellationToken`) and then removes the pack, so it never
races the install. Each pack voice's `ReferenceVoiceInfo.MoodClips` maps the lower-case mood name to that speaker's
emotion clip (or is `null`; look a mood up with `TryGetMoodClip`, which ignores case and surrounding whitespace); the
moods are variants of the voice, not extra voices. Voices are stored under `<models root>/reference-voices/`: the pack
in `voice-zero-1.0/bundles/<bundle>/voices/` (the folder named by the pack's `active-bundle.json`; use
`ReferenceVoiceLibrary.GetPackDirectory` rather than building the path) and your own clips in `user/`. The voice list
merges explicit `ReferenceVoices`, then `ReferenceVoiceDirectory`, then `user/`, then the pack, and the first voice with
a given id wins, so your own clip overrides a pack voice of the same name. The voice list is read when the catalog is
built, so rebuild it after installing a pack. Cloning a real person's voice requires that person's consent
(`ReferenceVoiceLibrary.ConsentNotice`).

### Model files and generation

The first voice is the default and the `voice` choice parameter selects another. The default download is the fp16
language model with q4 helper graphs (eight files, roughly 1.1 GB), fetched as two bundles from the project's `models`
release on GitHub (`chatterbox-turbo-lm-20261014-fp16-b1.zip` and `chatterbox-turbo-aux-20261014-int4-b1.zip`, the
unchanged MIT-licensed files (Copyright (c) 2025 Resemble AI) with their license, a notice and a `README.txt`); a
download mirror serves both zips from `<mirror>/chatterbox-turbo-onnx-en/`. These are the only graphs the model uses:
other precisions are not offered (they are larger or slower on the CPU without a quality benefit). Earlier pre-release
versions offered them as five further model ids (`chatterbox-turbo-onnx-en-lm-…-aux-…`, with the `LanguageModelVariant`
and `AuxiliaryModelVariant` options); those ids and options were removed, and a store folder left by one of them can be
deleted. It runs on the CPU only. It renders the laugh, clear-throat and gasp tags natively (via the internal `[laugh]`,
`[clear throat]` and `[gasp]` tokens, which are not tags you type), renders sighs and pauses as silence and omits every
other tag except the mood tags below; `EndOfSentenceTagPolicy` controls whether a native tag that would end a sentence
is moved before the final word (default), suffixed, or stripped. Generation is bounded (`MaxNewTokens`,
`MaxAudioTokensPerTextToken`), so a failure to stop produces truncated audio rather than a hang, and
`MaxConsecutiveSpeechTokenRepeats` (default 12, 0 disables) stops the model from locking onto one speech token and
producing a sustained tone. You are responsible for having the right to clone any voice you use.

### Mood tags

For a voice with emotion clips (`MoodClips`), the mood tags `[excited]`, `[enthused]`,
`[happy]`, `[sad]`, `[angry]`, `[loud]`/`[shout]`, `[calm]`, `[surprised]`, `[bored]`/`[tired]`,
`[worried]`/`[panicked]`, `[confused]`, `[frustrated]` and `[neutral]`/`[serious]` switch to that
mood's reference clip for the text that follows, until the next mood tag. A voice without that mood
(including every user-folder voice) speaks with its base clip, so the tag is harmless. `[whispers]`,
`[sarcastic]`, `[soft]` and `[breathy]` are omitted. `MoodJoinSilenceMilliseconds` (default 150,
0 to 1000) inserts a short silence where the mood changes. Honest limits: each mood segment is
synthesized separately and pays its own prefill cost, prosody resets at every join, and the tags work
best at sentence boundaries. Mood clips are not loudness-normalized, so levels can differ between
moods. Models that declare no tag support (Kokoro, Piper) strip these tags and speak the plain
words rather than reading an unrecognized `[angry]` aloud as literal text.
