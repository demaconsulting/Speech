## ModelManagementSubsystem Design

![ModelManagementSubsystem Structure](ModelManagementSubsystemView.svg)

### Overview

The ModelManagementSubsystem provides the storage/download machinery and the model
catalog/contract machinery for speech models. A per-user on-disk store provides
atomic install/replace semantics, and a downloader fetches, SHA-256-verifies, and
installs a model's declared files. On top of that sits a generic model catalog and
contract seam: a typed tunable-parameter descriptor set, the common `ISpeechModel`
contract with its `IRecognitionModel`/`ISynthesisModel` role markers, and `SpeechModelCatalog`
itself. The contracts also carry the model-owned extension hooks concrete models build on - an
`ISynthesisModel.ResolveSpeakerId` hook for model-owned voice/speaker selection, a recognition-only
`IRecognitionModel.NormalizeText(text, isFinal)` hook (a default pass-through, distinct from the
shared `ISpeechModel.NormalizeText(string)` used on the synthesis side) for restoring readable
prose from a model's raw output, and a two-argument, parameter-value-aware default hook on
`IRecognitionModel.CreateBackend`, bringing the recognition side to parity with the synthesis
side's `ResolveSpeakerId` seam.

`IRecognitionModel`/`ISynthesisModel` are this library's model extension point. The library itself
ships zero built-in models: `SpeechModelCatalog` starts empty and a host registers the models it
wants through `SpeechModelCatalog.AddModels(...)`. Each model's backing class constructs its own
engine-neutral `IRecognitionBackend`/`ISynthesisBackend` through its public `CreateBackend`
member, so neither this subsystem nor any other part of the library names an inference-engine
type. `CreateBackend` and the backend seams it returns are public specifically so a third-party
package can implement `IRecognitionModel`/`ISynthesisModel` to add a new recognition or synthesis
backend without needing `InternalsVisibleTo` access. The concrete ONNX Runtime-backed models
shipped in this repository live in the sibling `SpeechOnnxKokoro`, `SpeechOnnxPiper`, `SpeechOnnxNemotronStt` and
`SpeechOnnxChatterboxTurbo` systems; see their ModelManagementSubsystem designs.

It contains the following units:

- **SpeechModelStore** / **SpeechModelStoreOptions** / **SpeechModelStoreException**: the
  per-user on-disk layout, two-step `current/` replace with rollback, install-state query, uninstall, and
  best-effort cleanup, plus the storage-root override options and the exception thrown only by
  an explicit uninstall that cannot complete
- **SpeechModelDownloader** / **SpeechModelDownloaderOptions** / **DownloadMirror**: the
  fetch → SHA-256 verify → install orchestrator (serialized per model id, concurrent across models), defining
  honest
  `SpeechModelDownloadOutcome` result states (including network/HTTP/I-O failure classification),
  plus the optional configuration seam and mirror-description type that let a host redirect every
  model download through an internal, possibly-authenticated HTTP(S) mirror
- **ReferenceVoicePack** / **ReferenceVoicePackInstaller** / **ReferenceVoiceLibrary**: the model-agnostic
  reference-voice library - a descriptor for a downloadable, checksum-verified voice pack (the built-in
  voice-zero 1.0, CC0), the safe selective extractor the downloader runs on it, and the library that
  installs/removes packs, keeps a user voice folder and lists all voices merged and de-duplicated; any
  voice-cloning model (the first is ChatterboxTurbo) consumes it
- **SpeechModelDownloadFile** / **SpeechModelDownloadDescriptor**: HTTPS-only URL(s) plus
  SHA-256 checksum descriptor types describing what a downloader fetches and verifies
- **SpeechModelBundle** / **SpeechModelBundleInstaller** / **ZipEntryPathValidator**: the model-bundle
  distribution path - the public declaration of a model published as one or more SHA-256-pinned zip bundles on the
  project's `models` release (whose compiled per-file pins prove the extracted vendor files are the expected unmodified
  upstream files, or a file derived from one by a documented, pinned transformation), the
  internal engine that extracts and verifies a staged bundle, and the internal zip-slip and name-portability guard
  shared by every archive installer (the bundle installer and the reference-voice pack installer)
- **SpeechModelDownloadProgress**: the `IProgress<T>`-compatible download-progress payload
- **IModelDownloadClient** / **HttpModelDownloadClient**: the mockable HTTP-fetch seam and its
  real `HttpClient`-backed implementation
- **SpeechModelDescriptorEnums** (`SpeechModelRole`, `SpeechModelState`,
  `SpeechModelAudioTagSupport`): the fixed, small declaration-shape enums a model and the catalog
  are built around
- **SpeechModelParameters** (`ISpeechModelParameter`, `NumericParameter`, `ChoiceParameter`,
  `BooleanParameter`): the typed, self-describing tunable-parameter descriptor hierarchy
- **SpeechModelParameterDiagnostics**: the shared internal helper, invoked once up front by both
  composition factories' innermost `LoadAsync` overloads, that validates a supplied
  `parameterValues` bag against a model's declared `Parameters`, throwing `ArgumentException` for
  an invalid value and reporting (via an `Info` diagnostic) an unknown key rather than silently
  dropping it
- **SpeechModelContract** (`ISpeechModel`, `IRecognitionModel`, `ISynthesisModel`): the common
  per-model contract plus its two role-specific interfaces - `IRecognitionModel` exposing a
  public `AudioFormat` plus its public engine-construction members, and `ISynthesisModel` exposing
  a public best-effort `PreferredAudioFormat` plus its public synthesis hooks
- **SpeechModelDescriptor**: the immutable catalog read-model pairing one `ISpeechModel` with its
  current `SpeechModelState`
- **SpeechModelCatalog**: enumerates the host-registered known-model list alongside each model's
  install state, appends models through `AddModels(...)`, and orchestrates downloading a known
  model by id through `SpeechModelDownloader`

### Interfaces

The subsystem exposes `SpeechModelStore`, `SpeechModelStoreOptions`, `SpeechModelStoreException`,
`SpeechModelDownloader`, `SpeechModelDownloaderOptions`, `DownloadMirror`,
`SpeechModelDownloadOutcome`, `SpeechModelDownloadResult`,
`SpeechModelDownloadFile`, `SpeechModelDownloadDescriptor`, `SpeechModelDownloadProgress`,
`IModelDownloadClient`, `HttpModelDownloadClient`, `SpeechModelRole`, `SpeechModelState`,
`SpeechModelAudioTagSupport`, `ISpeechModelParameter`, `NumericParameter`, `ChoiceParameter`,
`ChoiceParameterOption`, `BooleanParameter`, `ISpeechModel`, `IRecognitionModel`,
`ISynthesisModel`, `SpeechModelDescriptor`, `SpeechModelCatalog`, `ReferenceVoicePack`,
`ReferenceVoiceLibrary` (which also exposes the shared `ConsentNotice` text hosts show when listing voices),
`ReferenceVoiceInfo`, `ReferenceVoiceSource` and `SpeechModelBundle` as its public API
(`SpeechModelParameterDiagnostics`, `ReferenceVoicePackInstaller`, `SpeechModelBundleInstaller` and
`ZipEntryPathValidator` are internal; the reference-voice installer
extracts a downloaded pack archive and is driven by `ReferenceVoiceLibrary`, which obtains the archive
through `SpeechModelDownloader` into the shared `SpeechModelStore` layout, and the bundle installer is driven by
`SpeechModelBundle.InstallAsync` from a bundled model's install hook). Value types it returns are owned by these
units: `SpeechModelDownloadResult` by `SpeechModelDownloader`,
`ChoiceParameterOption` by `ChoiceParameter` (in SpeechModelParameters), and
`ReferenceVoiceInfo`/`ReferenceVoiceSource` by
`ReferenceVoicePack`. It consumes `ISpeechDiagnostics` from the
Diagnostics subsystem to report structural download-failure facts without ever exposing raw
model bytes. It also consumes `AudioFormat` from the AudioSubsystem as a narrow plain-data
dependency for public model format declarations.

### Design

`SpeechModelStore` owns the on-disk layout that resolves the download-while-in-use concern. For
each model id, it manages `{root}/{model-id}/current/` (the
stable, installed content, replaced only after a verified replacement is fully staged),
`{root}/{model-id}/install-manifest.json` (a sidecar written only after a successful replace so
`IsInstalled` can report cheaply without re-hashing gigabytes on every query), and
`{root}/{model-id}/.tmp/{operation-id}/` (scratch space for an in-progress
download/install, never read as installed content). `current/` is never touched while a
download is being fetched and verified, so an in-use recognizer/synthesizer continues reading
unaffected content until the replacement is switched in. Because Windows cannot atomically
swap a non-empty directory over another, the switch is a two-step replace with rollback: the prior
`current/` is moved aside, the staged directory is moved into place, and the moved-aside copy is
deleted only afterwards; if the second step fails the prior `current/` is restored. The contract is
therefore that an installed model is never observed partially replaced, a failed or interrupted
replacement leaves the prior install usable or reported as not installed, and a momentary
not-installed state while the switch happens is permitted (this is the realization of
`Speech-Models-AtomicInstall`, whose ID is kept for stability).

`SpeechModelDownloader` is the only caller of `SpeechModelStore`'s internal staging/replace
members. It serializes downloads of the same model id with a per-model-id lock (a second request for that id waits,
honoring
its cancellation token) while downloads of different model ids run fully concurrently, fetches each
declared file through the injected `IModelDownloadClient`, verifies its SHA-256 checksum, and -
when its `ISpeechModel`-aware `DownloadAsync` overload is used - invokes the model's own
`InstallAsync` hook to unpack the staged files in place (a no-op by default), before only then
handing the fully verified (and, if applicable, unpacked) staging directory to `SpeechModelStore`
for the replace. A checksum mismatch, transport failure, install-hook failure, or
cancellation discards the staging directory and leaves any prior successful install of the same
model completely untouched - `SpeechModelDownloadOutcome` never reports `Installed` for a
corrupted, partial, checksum-mismatched, or install-hook-failed download. An optional
`SpeechModelDownloaderOptions.Mirror` (a `DownloadMirror`, defaulted to `null`, supplied once at
construction) lets a host redirect every file's effective request URI beneath a single internal
mirror - resolved by an internal `ResolveEffectiveUri` helper - and have the mirror's preemptive
HTTP Basic credentials or bearer token applied, by the constructed `HttpModelDownloadClient`
instance, to every request it issues for its entire lifetime; this is the one uniform seam
through which an IT-restricted network's blocked public model hosts (for example a
TLS-interception policy breaking `huggingface.co`) can be worked around without any per-model
code change. A true NTLM challenge/response handshake is not supported, since negotiating one
would require a dedicated `HttpClientHandler` that bypasses whatever `HttpClient` a host has
already configured; preemptive Basic (sent on the first request, no round trip) covers the
mirror scenario this library targets instead. A non-`Installed`, non-`ChecksumMismatch`
outcome is further classified by a dedicated
`ClassifyFailure` helper into `HttpError` (a real non-success HTTP response), `NetworkBlocked` (a
TLS/certificate failure, a DNS/connection failure, or `HttpClient`'s own internal timeout - as
distinct from the caller's own cancellation, which always propagates unchanged as
`OperationCanceledException`), `IoFailure` (a local disk/permission failure), or the final
generic `Failed` fallback - so a host can react to *why* a download failed, not just that it did.

When the client is the built-in `HttpModelDownloadClient`, each file is fetched in a resumable way: the bytes arrive
in a `{root}/{model-id}/.partial/{sha256}.part` file that survives a failed or canceled attempt (and the leftover
cleanup that precedes every attempt), the next attempt continues it with an HTTP `Range` request through the
client's internal `DownloadFromOffsetAsync` (falling back to one full download when the server ignores or refuses
the range), and the completed file is moved into staging before the usual SHA-256 verification. A partial file
that fails verification is discarded with the staging directory, and `.partial/` is removed once the model
installs or is uninstalled. Resume works across calls; there is no automatic retry within one call. The public
`IModelDownloadClient` signature is unchanged, so a host-supplied client keeps whole-file downloads.

#### Model bundles

A model whose files are hosted on the project's `models` release declares one `SpeechModelBundle` per zip it
needs (usually one; a model split into components, such as a language model and auxiliary networks, declares one
per component). Its `DownloadDescriptor` is `SpeechModelBundle.CreateDescriptor(bundles)` - one pinned download
file per zip, staged under the bundle file name, which also makes a mirror serve it at
`{mirror}/{model-id}/{bundle}.zip` - and its `InstallAsync` hook is `SpeechModelBundle.InstallAsync(bundles,
staged, ct)`. The downloader therefore fetches, resumes and verifies the zip like any other file (a tampered zip is
`ChecksumMismatch`), then the hook runs `SpeechModelBundleInstaller` on each zip. The installer validates every
entry name through `ZipEntryPathValidator` before writing anything, requires the entries to be exactly the
`model.json` files plus the license material, copies each vendor file with a size cap while hashing it, and
compares the hash with both `model.json` and the compiled per-file pin in `SpeechModelBundle.Contents`; the
license, notice, readme and `model.json` go to `licenses/{bundle}/` and the zip is deleted. Any failure propagates
to the downloader, which classifies it (`Failed` for invalid data) and discards the staging directory, so nothing
reaches `current/` and a prior install stays intact. The installed vendor layout is the same one a per-file download
produces, so existing installs keep working.

`IModelDownloadClient` follows the library's seam pattern (as `IPortAudioApi`/`IPortAudioStream` do): a
small library-owned interface with one real implementation (`HttpModelDownloadClient`, backed by
`System.Net.Http.HttpClient`) and hand-written fakes used in tests for fast, deterministic
coverage of `SpeechModelDownloader`'s orchestration logic without any real network access.
`HttpModelDownloadClient` itself is additionally verified against an in-process `WireMock.Net`
stubbed HTTP server to prove it truly performs an HTTP download with progress reporting, including
the preemptive `Authorization` header a credentials- or bearer-token-bearing `DownloadMirror`
causes it to send on every request. `IModelDownloadClient.DownloadAsync`'s signature carries no
per-call mirror-authentication parameter and is never widened to add one, so a host's own
implementation stays source-compatible across releases - the interface and every implementation
remain completely unaware of `ISpeechModel`/model id/catalog concepts; a configured
`DownloadMirror`'s authentication is instead supplied once, at construction, to
`HttpModelDownloadClient` (the only implementation that needs it), while `SpeechModelDownloader`'s
own, separate contribution toward mirror support is resolving each file's effective request URI
before calling `DownloadAsync`.

`ISpeechModel` is the common contract every model's backing class implements (through either
`IRecognitionModel` or `ISynthesisModel`, never directly): identity (`Id`/`DisplayName`), `Role`,
its declared `Parameters` (`ISpeechModelParameter` instances - `NumericParameter`,
`ChoiceParameter`, or `BooleanParameter`, each self-validating an internally consistent range/
option-set/default at construction), its declared `AudioTagSupport` (a declaration only - the
Layer 2 rendering logic is implemented per model), its `DownloadDescriptor`, its `InstallAsync` hook (a no-op
default, overridable to unpack an archive payload), its `NormalizeText` hook (an identity
default, overridable for model-specific text normalization), and its `LicenseName`/`LicenseUrl`
default-hook members (`"Unknown"`/`null` by default, overridable to declare a model's real
license name and an optional canonical URL to its full text). `IRecognitionModel` exposes a
public plain-data `AudioFormat` declaration alongside its public
`CreateBackend(installedModelDirectory)`, which returns the equally public `IRecognitionBackend`
seam; this lets hosts compose capture devices around a model's required format while a
third-party model implementation constructs and returns its own backend with no special assembly
access. `ISynthesisModel` similarly exposes a public best-effort `PreferredAudioFormat` hint
alongside its public `CreateBackend`, `CapabilityProfile`, and
`ResolveSpeakerId(parameterValues)` members. The hint is intentionally non-authoritative: the real
synthesis output rate is still the loaded engine's `ISynthesisBackend.SampleRate`.

`SpeechModelCatalog` composes a mutable known-model list - empty for the public constructor, since
the library ships zero built-in models, and populated by the host through `AddModels(...)`, which
returns the same catalog instance so registrations chain fluently (for example the sibling
`SpeechOnnxKokoro` system's `AddKokoroModels()` extension method) - with a `SpeechModelStore` and a
`SpeechModelDownloader`. A distinct, all-required-parameter three-argument public constructor
overload (`options, downloaderOptions, diagnostics`) additionally accepts
`SpeechModelDownloaderOptions` (for example a `DownloadMirror`), forwarded to the internally
created `SpeechModelDownloader` - exposing the catalog's normal composition path (with the model install-hook
orchestration) to a mirror.
Registration is a builder-phase step:
every `AddModels` call must complete before the catalog is shared for concurrent enumeration or
download. `Enumerate()`
builds one immutable `SpeechModelDescriptor` snapshot per known model, resolving each model's
`SpeechModelState` by combining `SpeechModelStore.IsInstalled` (`Downloaded`/`NotDownloaded`) with
in-memory tracking of which model ids currently have a `DownloadAsync` call in flight
(`Downloading`) and which model ids' most recent attempt did not result in an installed model
(`FailedOrCorrupt`) - tracking scoped to one catalog instance's lifetime, since a bare on-disk
store has no durable concept of "currently downloading" or "last attempt failed". `DownloadAsync(
modelId, ...)` looks up the named model and delegates to `SpeechModelDownloader.DownloadAsync(
model, ...)` - the `ISpeechModel`-aware overload, so the model's own `InstallAsync` hook always
runs - and throws only when `modelId` matches no known model. Downloading is an explicit,
user-invoked action; composition and enumeration never trigger it.

#### Reference-voice collaboration

`ReferenceVoiceLibrary` is constructed from the catalog's `SpeechModelStore` (typically
`catalog.Store`) and owns a second `SpeechModelStore` rooted at a `reference-voices` folder beside
the model folders, so packs reuse the same two-step-replace layout. It obtains a pack archive through a
lazily created `SpeechModelDownloader` (hash-verified and mirror-aware) with
`ReferenceVoicePackInstaller` as the install hook. `EnumerateVoices` merges voices with a fixed
precedence: caller-named directories first, then the user folder, then installed packs; the first
voice id wins and later duplicates are dropped with an `Info` diagnostic. Installs and uninstalls of
one pack are serialized by a per-pack lock: an uninstall that arrives during an install waits for
it (honoring its cancellation token) and then removes the pack, and the two never interleave. See
the `ReferenceVoiceLibrary` unit design for details.

#### Requirement realization notes

The subsystem requirements state observable behavior only; the mechanisms that realize them are:
`SpeechModelCatalog.Store` exposes the catalog's own `SpeechModelStore` so a host resolves model
directories through the same instance used for enumeration and download
(`Speech-Models-CatalogStoreComposition`); `SpeechModelCatalog.AddModels(params ISpeechModel[])`
registers models and returns the catalog for chaining (`Speech-Models-CatalogEnumeration`);
`SpeechModelDownloadProgress` is an `IProgress<T>`-compatible payload with a computed
`FractionComplete` (`Speech-Models-DownloadProgress`); `IModelDownloadClient` is the mockable fetch
seam that lets `SpeechModelDownloader` be unit tested with no network
(`Speech-Models-MockableHttpSeam`); the model-contract hooks (`InstallAsync`, `NormalizeText`) are
default interface members (`Speech-Models-ContractHooks`); a mirror's credentials are applied by the
`HttpModelDownloadClient` instance the downloader constructs for itself, which is why a downloader
configured with a credentialed mirror refuses an injected client
(`Speech-Models-MirrorAuthentication`); the failure categories are produced by the downloader's
`ClassifyFailure` helper (`Speech-Models-RicherFailureClassification`); bundle extraction and verification are
`SpeechModelBundle`, `SpeechModelBundleInstaller` and `ZipEntryPathValidator` run as the model's install hook
(`Speech-Models-BundleExtraction`, `Speech-Models-BundleVerification`); and resume is the downloader's
`.partial/` file plus `HttpModelDownloadClient`'s internal ranged request (`Speech-Models-ResumableDownload`,
`Speech-Models-PartialDownloadRetention`).

#### Error handling

Expected failures are reported as values, not exceptions (the downloader also reports structural failure facts, never
raw model bytes, through `ISpeechDiagnostics`): a download returns a
`SpeechModelDownloadResult` whose outcome is `Installed`, `ChecksumMismatch`, `HttpError`,
`NetworkBlocked`, `IoFailure`, or `Failed`, with any staging directory discarded and a prior
install untouched. Cancellation always propagates unchanged as `OperationCanceledException`.
Programming errors (null or invalid arguments, an invalid parameter value, an unknown model id on
an explicit download, use after dispose) throw `ArgumentException`-family or
`ObjectDisposedException` exceptions, and only an explicit uninstall that cannot complete throws
`SpeechModelStoreException`.
