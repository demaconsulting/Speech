# SpeechCli

`speech-cli` is a cross-platform .NET global tool that exposes the
[DemaConsulting.Speech][link-speech-nuget] library's model management, audio device inspection,
text-to-speech, and speech-to-text capabilities directly from the command line - useful for
scripting, CI smoke checks, or trying a model without writing any code.

## Installation

```bash
dotnet tool install -g DemaConsulting.Speech.Cli
```

The tool targets .NET 10 and bundles the native inference runtime for `win-x64`, `linux-x64`,
and `osx-arm64` (the current `macos-latest` architecture) only, keeping the package a
reasonable size instead of shipping every platform's native binaries. Other platforms/
architectures are not currently supported by this package.

Once installed, run `speech-cli doctor` to check that the native audio backend, native inference
runtime, and local model store are all in a healthy state on the current machine, and
`speech-cli --help` to see every global option and subcommand, exactly as installed.

## Commands

| Command | Purpose |
| --- | --- |
| `list-models` | List known models (filter with `--role`, `--state`, `--format`) |
| `model-info <modelId>` | Show full detail for one known model |
| `download <modelId> [<modelId>...]` | Download models, or update an installed one (`--force` re-downloads) |
| `uninstall <modelId>` | Remove a downloaded model's files, keeping its catalog entry |
| `clean <modelId> [--previous]` | Remove leftover files and unused bundles; `--previous`: also the previous one |
| `list-voices` | List reference voices (id, source) for the voice-cloning model, as a table or JSON |
| `voices packs\|install [--no-emotions]\|uninstall` | List, download, or remove the optional reference-voice pack |
| `list-devices` | List capture and/or playback audio devices (`--direction input\|output`) |
| `devices test` | Play or record a short test tone/clip (`--device <name>`, `--direction input\|output`) |
| `doctor` | Report overall environment health |
| `speak --tts-model <id>` | Synthesize text to a device or WAV file - see [Flags](#speak-flags) below |
| `recognize --stt-model <id>` | Recognize speech from a WAV file or the microphone - see [Flags](#recognize-flags) |
| `ask --tts-model <id> --stt-model <id>` | Speak a prompt, then listen for the reply - see [Flags](#ask-flags) |
| `analyze` | Show how the English text analyzer speaks a text, and with `--explain` why - see [Flags](#analyze-flags) |

`download` upgrades an installed model automatically when the model's published bundle has changed since it was
installed (for example a Kokoro installation made from the earlier bundle `kokoro-en-v1.0-int8-b1`, which lacks the
tail fix for very short lines, is moved to `kokoro-en-v1.0-int8-b2`): `speech-cli list-models` shows such a model as
`Downloaded (update available)` (and `"UpdateAvailable": true` in JSON), `speech-cli model-info` shows its installed
and current bundle, and `speech-cli download kokoro-onnx-v1_0-en` upgrades it without `--force`. The new bundle is
installed beside the old one and only then made active, so the old bundle stays usable until the new one has been
downloaded and verified: a failed or offline upgrade leaves the model working. The store keeps the previous bundle
afterwards (so a model can need up to about twice its size on disk); `speech-cli clean <modelId>` reclaims bundles
older than the previous one, `speech-cli clean <modelId> --previous` also removes the previous bundle (leaving only
the active one, so the update can then no longer be reversed without downloading again), and `uninstall` removes all
of them. `--force` is only needed to repair a damaged installation: it removes the
installed model (including the retained previous bundle) and downloads it again even when it is current.

If another program (for example a virus scanner) keeps one model's `active-bundle.json` locked, `list-models` still
lists every model and shows that one as `Unavailable (reason)` (and in JSON with `State` `FailedOrCorrupt` and the
reason in `UnavailableReason`, which is `null` for every other model); try again shortly.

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

Newly installed voices appear on the next invocation. An undecodable file in `--voices-dir` makes
every command fail until it is removed, because that folder is read when the catalog is built.

> **Consent:** only clone voices you have permission to use. `list-voices`, `voices packs`,
> `voices install`, and `--help` all repeat this note.

Global options (`--models-dir`, `--voices-dir <path>`, `--mirror-url <url>`, `--mirror-user <user>`,
`--mirror-password <pass>`, `--mirror-bearer-token <token>`, `--verbose`/`--diagnostics`,
`--silent`, `--log <file>`, `--results <file>`, `--depth <#>`, `-v`/`--version`, `-h`/`-?`/`--help`,
`--validate`) are recognized regardless of where they appear on the command line relative to the
subcommand.

### Downloading from an internal mirror

If a model's public download host (for example `github.com`, which serves the `models` release) is blocked by network
policy, `--mirror-url <url>` redirects every model download to an internal mirror instead, serving the exact files from
`{mirror-url}/{modelId}/{relativeInstallPath}`. A model installed from a bundle on the project's `models` release
declares the bundle zip as its file, so the mirror serves the zip itself at `{mirror-url}/{modelId}/{bundle}.zip` (for
example `{mirror-url}/kokoro-onnx-v1_0-en/kokoro-en-v1.0-int8-b2.zip`); copy the zips from the release into the mirror.
A mirror that still serves only the earlier Kokoro bundle `kokoro-en-v1.0-int8-b1.zip` must also host
`kokoro-en-v1.0-int8-b2.zip`, which is the zip this version downloads. `--mirror-user`/ `--mirror-password` add HTTP
Basic authentication (both required together); `--mirror-bearer-token` adds bearer-token authentication instead
(mutually exclusive with the Basic credential pair). A credentialed mirror must use `https://`, unless its host is
loopback (`localhost` or a loopback IP literal). Any of `--mirror-user`, `--mirror-password`, or `--mirror-bearer-token`
supplied without `--mirror-url` is rejected as a configuration error rather than silently ignored.

The mirror can also be configured through the environment variables `DEMASPEECH_MIRROR_URL`,
`DEMASPEECH_MIRROR_USER`, `DEMASPEECH_MIRROR_PASSWORD` and `DEMASPEECH_MIRROR_BEARER_TOKEN`, which keeps
secrets off the command line (where other local users can see them in process listings and shell
history). An explicit option always takes precedence: `--mirror-url` overrides `DEMASPEECH_MIRROR_URL`, and
supplying any of `--mirror-user`, `--mirror-password` or `--mirror-bearer-token` makes the tool ignore all
credential environment variables, so the two sources are never mixed. Empty variables are treated as unset,
and an environment credential without a mirror URL is rejected like its option counterpart. Secret values and
rejected URL values are never printed in help or error messages. Still prefer a short-lived bearer token over
a long-lived user and password.

### Flag values

A flag that takes a value (for example `--text`, `--file`, `--tts-model`, `--playback-device`,
`--capture-device`, `--device`, `--start-timeout`) rejects the next argument when it is another
option token, and reports the flag as missing its value, rather than silently using the option as the
value. The `--start-timeout` and `--silence-timeout` values must be finite numbers; `NaN` and
infinity are rejected.

### `speak` flags

One of `--text <string>`, `--file <path>`, or piped stdin supplies the text to synthesize; add
`--output-audio <wav-path>` to write a WAV file instead of playing to a device, `--playback-device <name>` to
pick a specific playback device, `--tts-param key=value` (repeatable) to set model-specific synthesis
parameters, and `--no-tags` to strip inline emphasis/pause tags before synthesis.

### `recognize` flags

One of `--input <wav-path>` or `--mic` supplies the audio to recognize; add `--capture-device <name>` to
pick a specific capture device. In `--mic` mode, `--silence-timeout <seconds>` sets the idle period
(default 5 seconds) after which capture stops, and `--start-timeout <seconds>` sets a separate
grace period (default 8 seconds) allowed before the first result arrives; both flags apply
independently and always take effect in `--mic` mode, even when omitted, so mic mode can never
listen forever with no words uttered. `--stt-param key=value` (repeatable) sets model-specific
recognition parameters, `--interim`/`--final-only` control whether interim (in-progress) results
are printed, and `--output-text <text-path>` writes the final recognized text to a file. Pressing
`Ctrl+C` in `--mic` mode stops listening gracefully: the last utterance is still recognized and
printed before the command exits.

### `ask` flags

`ask` speaks a prompt (from `--text <string>`, `--file <path>`, or piped stdin, resolved the same
way as `speak`) through `--tts-model <id>` on `--playback-device <name>` (or the system default),
then immediately listens on `--capture-device <name>` (or the system default) through
`--stt-model <id>`, stopping on the first final recognition result, a
`--silence-timeout <seconds>`/`--start-timeout <seconds>` timeout (same semantics and 5s/8s
defaults as `recognize --mic`), or
`Ctrl+C`. Both `--tts-model` and `--stt-model` are required. `--tts-param key=value` and
`--stt-param key=value` (each repeatable) set model-specific synthesis/recognition parameters,
and `--output-text <path>` writes the recognized reply to a file instead of stdout. `ask` has no
`--output-audio`, `--input`, `--interim`, `--final-only`, or `--no-tags` equivalent - it always
uses a real playback device and a real capture device to hold one conversational turn.

### `analyze` flags

`analyze` runs the English text analyzer over a text (from `--text <string>`, `--file <path>`, or piped
stdin, resolved the same way as `speak`) and prints the spoken text: the text with every abbreviation, number,
symbol and date replaced by the words that are said. It needs no model, no network and no audio device.
`--explain` adds a `Normalizations` section (one line per replaced span with the idea of the normalizer
and the decision-table rule that produced it) and a `Readings` section (for each heteronym word, such as
`record`, the chosen reading, its confidence, the runner-up and the terms that made the margin); a section with no
entry prints `(none)`. `--culture <name>` (for example `en-GB`) sets the culture whose date order reads an ambiguous
numeric date such as `07/12/2026`; without it the current culture decides.

```bash
speech-cli analyze --text "Dr. Smith will record the record on 07/12/2026." --explain
```

## Examples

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

Recognize speech live from the microphone, stopping automatically after five seconds of silence
(and giving up to ten seconds to start speaking):

```bash
speech-cli recognize --stt-model nemotron-3.5-asr-streaming-0.6b-onnx-int4 --mic --silence-timeout 5 --start-timeout 10
```

### Voice Conversation Example

An AI agent can use `speak` and `ask` together to hold a two-way voice conversation with a
person through this CLI: `speak` for a one-way statement, `ask` when a reply is expected.

```bash
# Make a statement
speech-cli speak --tts-model piper-onnx-libritts-r-en-us-medium --text "Backup finished successfully."

# Ask a question and read the reply, allowing up to 20 seconds to start speaking and
# ending the turn after 1.5 seconds of silence
speech-cli ask --tts-model piper-onnx-libritts-r-en-us-medium --stt-model nemotron-3.5-asr-streaming-0.6b-onnx-int4 \
  --text "Do you want me to continue?" --start-timeout 20 --silence-timeout 1.5
```

This `speak`/`ask` pairing is the intended integration pattern for an AI agent holding a two-way
voice conversation with a person through this CLI.

**Known limitation: short isolated answers.** The streaming Nemotron recognition model may return
no text for a very short, one-word answer such as "yes", "no" or "okay"; the project's evaluation
found this is a limitation of the model, not of the tool. Phrase questions so that a longer answer
("yes please", "no thank you") is natural, or confirm the choice another way. A better solution is
planned.

See the [full user guide][link-user-guide] and [repository][link-repository] for the underlying
library's API, model catalog, and Natural Language Audio Tag vocabulary.

## License

Copyright (c) DEMA Consulting. Licensed under the MIT License. See
[LICENSE][link-license] for details.

<!-- Link References -->
[link-speech-nuget]: https://www.nuget.org/packages/DemaConsulting.Speech
[link-user-guide]: https://github.com/demaconsulting/Speech/blob/main/docs/user_guide/introduction.md
[link-repository]: https://github.com/demaconsulting/Speech
[link-license]: https://github.com/demaconsulting/Speech/blob/main/LICENSE
