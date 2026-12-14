# SpeechCli

`speech-cli` is a cross-platform .NET global tool, packaged as `DemaConsulting.Speech.Cli`, that
exposes the library's model management, audio device inspection, text-to-speech, and
speech-to-text capabilities directly from the command line - useful for scripting, CI smoke
checks, or trying a model without writing any code. It is a sibling application to the library,
not a wrapper around the demo; it is separately packaged and versioned.

## Installing SpeechCli

```bash
dotnet tool install -g DemaConsulting.Speech.Cli
```

The tool targets .NET 10 and bundles the native inference runtime for `win-x64`, `linux-x64`,
and `osx-arm64` (the current `macos-latest` architecture) only, keeping the package a reasonable
size instead of shipping every platform's native binaries.

Once installed, the `speech-cli` command is available on the `PATH`. Run `speech-cli doctor` any
time to check that the native audio backend, native inference runtime, and model store are all in
a healthy state on the current machine.

## Command Overview

| Command | Purpose |
| --- | --- |
| `list-models` | List known models, optionally filtered by role or download state |
| `model-info <modelId>` | Show full detail for one known model |
| `download <modelId> [<modelId>...]` | Download models, or update an installed one (see "Updating models") |
| `uninstall <modelId>` | Remove a downloaded model's files, keeping its catalog entry |
| `clean <modelId> [--previous]` | Remove leftover files and unused bundles; `--previous`: also the previous one |
| `list-voices` | List reference voices (id, source) for the voice-cloning model, as a table or JSON |
| `voices packs\|install [--no-emotions]\|uninstall` | List, download, or remove the optional reference-voice pack |
| `list-devices` | List capture and/or playback audio devices |
| `devices test` | Play or record a short test tone/clip on a chosen device |
| `doctor` | Report overall environment health (audio, native runtimes, model store) |
| `speak` | Synthesize text to a real playback device or a WAV file |
| `recognize` | Recognize speech from a WAV file or the microphone |
| `ask` | Speak a prompt, then listen for the reply |
| `analyze` | Show how the English text analyzer speaks a text, and with `--explain` why |

Every command's exact flags are shown by `speech-cli --help`, which always reflects the installed
version - run it locally rather than relying solely on the summary above, which is illustrative
only.

## Reference voices (Chatterbox Turbo)

The `chatterbox-turbo-onnx-en` text-to-speech model clones a *reference voice*, so it needs at
least one voice to speak. Voices come from three places, all listed by `list-voices`:

- the optional **voice pack** `voice-zero-1.0` (CC0-licensed, about 570 MiB to download; about 44 MiB
  installed for the base voices, about 572 MiB with the 13 emotion variants per voice, which are
  included by default): `speech-cli voices install voice-zero-1.0` (add `--no-emotions` for the base
  voices only; installing with emotions over a voices-only install removes and downloads the pack
  again; `voices packs` shows its sizes and state, `voices uninstall voice-zero-1.0` removes it;
  `list-voices` shows a Moods column). Installation honors `--models-dir` and
  `--mirror-*` (the mirror serves `{mirror-url}/voice-zero-1.0/voice-zero-1.0.zip`)
- the **user folder** `<models-dir>/reference-voices/user`: drop `.wav` or `.flac` files here
- any folder given with `--voices-dir <path>` (must exist)

Each voice file must be 1-30 seconds of clean speech; the file name (without extension) is the
voice id. Choose a voice with `--tts-param voice=<id>`:

```bash
speech-cli voices install voice-zero-1.0
speech-cli list-voices
speech-cli speak --tts-model chatterbox-turbo-onnx-en --tts-param voice=<id> --text "Hello"
```

Newly installed voices appear on the next invocation. Voice files in `--voices-dir` are decoded
only when a voice is used, so an undecodable file does not break other commands: `list-voices` still
runs and lists it, and synthesizing with that voice fails with an error naming the file.

> **Consent:** only clone voices you have permission to use. `list-voices`, `voices packs`,
> `voices install`, and `--help` all repeat this note.

## Analyzing text (`analyze`)

`analyze` shows how the English text analyzer speaks a text, without any model, network access or audio device. One of
`--text <string>`, `--file <path>` or piped stdin supplies the text, resolved the same way as for `speak`. Without
other flags it prints the spoken text. `--culture <name>` (for example `en-GB`) sets the culture whose date order reads
an ambiguous numeric date such as `07/12/2026`; without it the current culture decides.

`--explain` adds the evidence behind the spoken text:

- `Normalizations` lists every span that is spoken differently from how it is written, as
  `<source> -> <spoken>  [idea I-xx, rule T-yy.z, kind Kind]`. The idea is the entry of
  `data/normalization-examples/IDEAS.md` that produced the words; the rule is the decision-table rule (`T-yy.z`), the
  prepare-stage character rule (`P-nn`) or the user directive (`D-0`) that decided. Text that is spoken as written has
  no span and is not listed.
- `Readings` lists every heteronym word the analyzer decided: the word and its offset, the chosen reading with its
  confidence, the runner-up with the margin between the two, and the terms (kind, name and integer score) that made the
  margin, largest first, the last of them the combined remainder (`Other: all other`). A reading that needs no decision
  (a form with one reading) or that a pronunciation override fixed says so instead.

A section with no entry prints `(none)`.

```bash
speech-cli analyze --text "Dr. Smith will read the report on 12/25/2024, paid $5 for 3 kg." --explain
```

```text
Doctor Smith will read the report on December twenty fifth twenty twenty four, paid five dollars for three kilograms.

Normalizations
  Dr. -> Doctor  [idea I-46, rule T-10.6, kind Abbreviation]
  12/25/2024 -> December twenty fifth twenty twenty four  [idea I-25, rule T-00.2, kind DateTime]
  $5 -> five dollars  [idea I-29, rule T-15.2, kind Currency]
  3 -> three  [idea I-31, rule T-15.5, kind Number]
  kg -> kilograms  [idea I-31, rule T-15.5, kind Unit]

Readings
  read (offset 15) -> read.present  [confidence 0.988]
    runner-up read.past, margin 5542 (score scale 1254.4)
    Concept: after modal = +2246
    Bias: per-word bias = +1512
    Concept: three after is a preposition = -1494
    Structure: no auxiliary within 3 before = +930
    Concept: to, modal or auxiliary near = +780
    Other: all other = +1568
```

The confidences, scores and term names come from the embedded heteronym model and change with it. The explanation is a
faithful copy of the analysis, not an approximation: the spans and readings are the ones the analyzer annotates for the
same text.

## Updating models

A model's published files can change under the same model id (for example the Kokoro model moved from the
`kokoro-en-v1.0-int8-b1` bundle to `kokoro-en-v1.0-int8-b2`). `speech-cli list-models` shows an installed model that
was installed from older files as `Downloaded (update available)`; with `--format json` each model carries a boolean
`UpdateAvailable` member (the `State` value stays `Downloaded`, and `--state downloaded` still includes the model).
A model whose install state cannot be read (another program keeps its `active-bundle.json` locked) does not stop the
listing: it is shown as `Unavailable (reason)` (in JSON its `State` is `FailedOrCorrupt` and its `UnavailableReason`
member holds the reason; the member is `null` for every other model). Try again shortly.
`speech-cli model-info <modelId>` prints the `Installed Bundle` and, when an update is available, the `Current Bundle`.

Run `speech-cli download <modelId>` to upgrade such a model. No `--force` is needed: the command prints
`Updating model '<id>' (installed: <bundle>, current: <bundle>)...` and, when done,
`Model '<id>' updated successfully. The previous bundle is kept per the retention policy.`
The new bundle is installed beside the old one and only then made active, so the model that was already installed stays
installed and usable until the new bundle has been downloaded and verified: a failed or offline update reports
`failed to update`, exits non-zero, and leaves the installed model working, and a program that has the model loaded
keeps working while the update runs. Installs made by earlier versions of the library record no file pins; they are
judged by the bundle folder they contain, an install that cannot be judged is treated as up to date, and an upgrade
leaves the earlier install's files untouched.

**Disk usage.** After an update the store keeps the previous bundle next to the active one, so a model can occupy up to
about twice its size (the Chatterbox Turbo model is several gigabytes). `speech-cli clean <modelId>` reclaims every
bundle that is neither the active nor the previous one (a bundle the store finds in use is skipped on a best-effort
basis and removed by a later `clean`; on Linux and macOS an open file does not prevent deletion), including a bundle
that an interrupted update had downloaded but never switched to - such a bundle is simply downloaded again by the next
update - and leftover scratch files. To reclaim the previous bundle as well, run
`speech-cli clean <modelId> --previous`: it removes the previous bundle too (an earlier-version install that the model
was updated from counts as one) and leaves only the active bundle, which `clean` never removes. Without the previous
bundle the update cannot be reversed without downloading again, so use `--previous` only when you do not need that; it
prints `Cleaned up leftover files and the previous bundle for model '<id>' (if any were present).` A bundle that a
running program has open is skipped by `--previous` too (best effort, as above), and removed by a later
`clean --previous`. `speech-cli uninstall <modelId>` removes every bundle of the model. `--force` is only for repairing
a damaged installation: it uninstalls the model (including the retained previous bundle) and downloads it again even
when it is current. Rolling back to the previous bundle is not exposed by the CLI.

## Worked Examples

Download a recognition model, then recognize speech from a WAV file:

```bash
speech-cli download nemotron-3.5-asr-streaming-0.6b-onnx-int4
speech-cli recognize --stt-model nemotron-3.5-asr-streaming-0.6b-onnx-int4 --input meeting.wav
```

Speak text to a WAV file, without needing a playback device:

```bash
speech-cli download piper-onnx-libritts-r-en-us-medium
speech-cli speak --tts-model piper-onnx-libritts-r-en-us-medium --text "Hello there." --output-audio hello.wav
```

Speak text through a real playback device, selecting a specific device by name (see
`list-devices` for the exact names available on the current machine):

```bash
speech-cli speak --tts-model piper-onnx-libritts-r-en-us-medium --text "Hello there." --playback-device "Speakers (Realtek)"
```

The two ONNX Runtime English voices speak numbers, dates, web addresses and heteronyms from the text analysis
described in "Kokoro and Piper" above. Choose a Kokoro voice with `--tts-param voice=<name>` and one of the 904 Piper
speakers with `--tts-param speaker=<0-903>`:

```bash
speech-cli download kokoro-onnx-v1_0-en piper-onnx-libritts-r-en-us-medium
speech-cli speak --tts-model kokoro-onnx-v1_0-en --tts-param voice=af_heart --text "I will record the record." --output-audio kokoro.wav
speech-cli speak --tts-model piper-onnx-libritts-r-en-us-medium --tts-param speaker=5 --text "Write to help@example.com." --output-audio piper.wav
```

Run `speech-cli list-models` to see every model the tool knows.

Recognize speech live from the microphone, stopping automatically after five seconds of silence
(and giving up to ten seconds to start speaking):

```bash
speech-cli recognize --stt-model nemotron-3.5-asr-streaming-0.6b-onnx-int4 --mic --silence-timeout 5 --start-timeout 10
```

`--silence-timeout` and `--start-timeout` apply only to `--mic`; when combined with `--input <wav-path>` they are
accepted and ignored, because a file ends on its own. Both must be finite numbers; `NaN` and infinity are rejected.

A flag that takes a value (such as `--text`, `--file`, `--tts-model`, `--playback-device`, `--capture-device` or
`--start-timeout`) rejects an option token in the value position and reports the flag as missing its value, for
`ask`, `devices test`, `list-devices`, `speak` and `recognize` alike.

Speak a prompt and listen for the reply in one invocation, giving up to 20 seconds to start
speaking and ending capture after 1.5 seconds of silence - the intended pattern for an AI agent
holding a two-way voice conversation with a person through this CLI. `ask` pre-warms (constructs
and loads) its STT recognizer concurrently with speaking the prompt, rather than only afterward,
so the reply can be heard with minimal added latency; see "Hot TTS/STT: Reusing an Instance
Across Turns" above for the same low-latency create-once/reuse-many pattern applied inside a
long-lived host process:

```bash
speech-cli ask --tts-model piper-onnx-libritts-r-en-us-medium --stt-model nemotron-3.5-asr-streaming-0.6b-onnx-int4 \
  --text "Do you want me to continue?" --start-timeout 20 --silence-timeout 1.5
```
