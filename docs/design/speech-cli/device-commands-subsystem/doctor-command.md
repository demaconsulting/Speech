### DoctorCommand

**Purpose**: Implement the `doctor` subcommand: a broader environment and health check than the
CI-safe `--validate` self-tests, reported as a pass/fail checklist covering native runtimes, the
model store, audio devices and installed models.

**Data Model**: The unit is a static class with no state. Each check result prints a line tagged
`[ OK ]`, `[INFO]` or `[FAIL]`; the device and model count lines are plain informational lines without a tag.
The overall summary line reads `HEALTHY` or `UNHEALTHY`. The only value
carried between checks is the model-store writability flag, which alone decides the summary and the
exit code.

**Key Methods**:

- `Run(Context)`: the dispatch entry point; composes a real `AudioDeviceFactory`, a catalog through
  `CliModelCatalogFactory` honoring `--models-dir` and `--mirror-*`, and the resolved model-store
  root path, and calls the overload below.
- `Run(Context, IAudioCaptureDeviceProbe, IAudioPlaybackDeviceProbe, ICliModelCatalog, string)`: the
  testable overload. It prints the four sections in order and then the overall summary.
- `CheckNativeRuntimes`: reports whether PortAudio is resolvable, inferred from whether the resolved
  probes are the library's `Unavailable*` fallback types (a public proxy signal, since the library's
  own PortAudio initialization status is internal). PortAudio is the only native runtime it reports.
- `CheckModelStore`: prints the root path, probes writability and prints the available disk space.
  The probe creates the root directory when it does not exist, writes an empty temporary marker
  file and deletes it. Creating the missing directory is a deliberate side effect, because
  writability cannot be probed otherwise.
- `CheckAudioDevices`: prints the input and output device counts only; a full enumeration is the
  job of `list-devices`.
- `CheckModels`: prints installed-versus-known model counts through the `ICliModelCatalog` seam.

`[FAIL]` lines and the `UNHEALTHY` summary go to stderr through `WriteError`; every other line goes
to stdout. The summary is `HEALTHY` and the exit code zero whenever the model store is writable.

**PortAudio resolvability scope.** The library's own PortAudio initialization status is internal, so
`doctor` infers availability from the probe types the `AudioDeviceFactory` resolved: a real probe means
PortAudio loaded, and an `Unavailable*` fallback means it did not. The check does not probe any
speech-inference runtime. The ONNX Runtime used by the model packages arrives with the
`Microsoft.ML.OnnxRuntime` package they reference (see *OTS Integration Design*), and a model whose runtime cannot
load reports its own honest unavailable state when it is composed, so `doctor` has nothing model-independent to
probe there.

**Hard failure versus informational note.** Only the model store's writability affects the exit
code. The PortAudio runtime check and the audio device counts are informational
(`[INFO]`) and never cause a non-zero exit, for two reasons:

- This mirrors the library's graceful-degradation philosophy for optional hardware and native
  runtimes. Missing audio hardware or an unresolvable native library does not prevent the
  rest of the tool from working, and every command that needs one of them (`devices test`, `speak`,
  `recognize` and `ask`) already reports its own clean, specific error at the point of use, so
  reporting the same condition as a hard failure would be redundant and would make `doctor` fail on
  perfectly normal headless or CI machines.
- The model store is infrastructure the tool itself owns and needs for every model-management
  command. Its writability depends only on file-system permissions, not on optional hardware or a
  native library, so a `doctor` run that cannot even manage models is genuinely unhealthy.

**Error Handling**: A null `Context`, probe or catalog throws `ArgumentNullException`; a null or
empty model-store root path throws `ArgumentException`; and `doctor` accepts no arguments, so any
extra argument throws `ArgumentException` naming it, before anything is printed. Beyond that
`doctor` is built to keep reporting. Any file-system failure in the writability probe is collapsed
into one `[FAIL]` line and the `UNHEALTHY` summary. A disk-space query that fails prints
"(could not be determined)". A device probe that throws is reported as "(could not be determined)"
for that count, and a catalog enumeration that throws is reported as "Installed: (could not be
determined)"; neither changes the summary or the exit code.

**Dependencies**: The library's `AudioDeviceFactory`, the probe interfaces and the `Unavailable*`
probe fallbacks, `SpeechModelStore`, `SpeechModelStoreOptions`, `SpeechModelDescriptor` and
`SpeechModelState`; `ICliModelCatalog` and `CliModelCatalogFactory` from `ModelCommandsSubsystem`,
reused rather than duplicated; `PathHelpers` for the marker-file path; and the CLI's `Context`.

**Callers**: `CommandDispatch`, through its subcommand table.
