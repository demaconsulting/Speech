### SpeechModelCatalog

**Purpose**: Enumerate the models a host has registered with the catalog alongside each one's
current install state, and orchestrate downloading a known model by id, composing the
storage/download machinery with the model contract.

**Data Model**: Per instance: a mutable known-model list (`List<ISpeechModel>`), which starts
empty for the public constructor - the library itself ships zero built-in models - and is
populated by the host through `AddModels(...)` or an extension method layered on it (for example
the sibling `SpeechOnnxKokoro` system's `AddKokoroModels()`, see *SpeechOnnxKokoro
ModelManagementSubsystem Design*); a `SpeechModelStore`, a
`SpeechModelDownloader`, and two in-memory `ConcurrentDictionary<string, byte>` sets tracking
model ids currently downloading and model ids whose most recent attempt failed. **Store**
(public, get-only) - the `SpeechModelStore` this catalog composes internally, exposed so a host
can compose a recognizer/synthesizer through the same catalog instance used for enumeration and
download, without constructing a second store.

**Key Methods**:

- **SpeechModelCatalog(options?, diagnostics?)**: Public constructor starting from an empty
  known-model list, a real `SpeechModelStore`, and a real `HttpModelDownloadClient`. Never throws.
- **SpeechModelCatalog(knownModels, store, client?, diagnostics?)** *(internal)*: Test-only
  constructor seeding the known-model list and injecting the store and download client for
  deterministic testing without a real network.
- **AddModels(params ISpeechModel[] models)**: Appends the given models to this catalog's
  known-model list and returns the same catalog instance, so registrations chain fluently (for
  example `new SpeechModelCatalog().AddKokoroModels()`). Throws `ArgumentNullException` for a null
  array. This is a builder-phase operation: a host must finish every `AddModels` call before
  sharing the catalog for concurrent `Enumerate`/`GetState`/`DownloadAsync` use, since the list
  itself is not synchronized against concurrent mutation.
- **Store**: Returns the `SpeechModelStore` instance this catalog was composed with. Never throws.
- **Enumerate()**: Builds one `SpeechModelDescriptor` per known model, resolving each one's state
  via `GetState` and, only for a `Downloaded` model, its update flag via `SpeechModelStore.IsOutdated` (both
  derived from one state read so the snapshot is self-consistent). Never throws. A `SpeechModelStoreException` from
  one model's reads (an active-bundle pointer that is present but stays unreadable) is caught for that model only: it
  is described as `FailedOrCorrupt` with `UnavailableReason` set to the exception message, and enumeration continues
  with the other models.
- **IsUpdateAvailable(modelId)**: `true` only for a known, installed model whose
  `SpeechModelStore.IsOutdated` reports it outdated against the model's own `DownloadDescriptor`; `false` for an
  unknown id, a model that is not installed, a pinned install or a model whose pointer stays unreadable. Reads only the
  active bundle's small manifest (and one directory listing for a legacy install); never hashes content.
  `ArgumentException` for an invalid id.
- **GetInstalledBundleNames(modelId)**: Delegates to `SpeechModelStore.GetInstalledBundleNames`; empty for a model
  whose pointer stays unreadable.
- **GetCurrentBundleNames(modelId)**: The names (file name without `.zip`) of the bundle zips in the known model's
  current `DownloadDescriptor`, in descriptor order; empty for a non-bundle descriptor; `ArgumentException` for an
  unknown id. The descriptor's bundles are the *current* (latest) ones; "pinned" is reserved for a user pin recorded
  by the store.
- **GetState(modelId)**: Returns `Downloaded` when `SpeechModelStore.IsInstalled` reports it installed (also while an
  upgrade of it is in flight, and also when its install is outdated: the old files stay active and usable); otherwise
  `Downloading` when a `DownloadAsync` call for `modelId` is currently in flight on this instance; otherwise
  `FailedOrCorrupt` when this instance's most recent attempt for it did not install the model; otherwise
  `NotDownloaded`. A `SpeechModelStoreException` (pointer present but persistently unreadable) is caught and reported as
  `FailedOrCorrupt`: the model is neither known to be installed nor never installed. `Enumerate()` additionally reports
  the reason.
- **DownloadAsync(modelId, progress?, cancellationToken)**: Looks up `modelId` in the known-model
  list, marks it downloading, delegates to `SpeechModelDownloader.DownloadAsync` with the model's
  own declared `DownloadDescriptor`, and records a failed-attempt marker when the outcome is not
  `Installed`. Throws `ArgumentException` when `modelId` matches no known model. Because
  `SpeechModelDownloader.DownloadAsync` itself short-circuits to a safe no-op for a model id
  whose install matches the descriptor's pins (see `SpeechModelDownloader`'s design doc), calling this method for
  a current `Downloaded` model id is likewise a safe no-op that returns `Installed` without any
  network activity - a host may call it unconditionally on every launch without first checking
  `GetState`; for an outdated model the same call upgrades it side by side.

**Design Rationale (mechanisms behind the unit requirements)**: The unit requirements state only observable
behavior; the mechanisms are decided here.

- **Registration (`AddModels`)**: A public `AddModels(params ISpeechModel[])` method on the catalog is the
  registration seam. It replaces the former compiled-in `KnownModels` registry so the core library carries no
  inference-engine dependency; a host, or a model package's registration extension (such as SpeechOnnxKokoro's
  `AddKokoroModels`), populates the host-registered list through it. Returning the same catalog instance is how
  chaining is achieved.
- **Store exposure (`Store`)**: `SpeechRecognizerFactory` and `SpeechSynthesizerFactory` accept a
  `SpeechModelStore`; a second, independent store could silently diverge from the catalog's own (for example, a
  custom `SpeechModelStoreOptions` root passed to one but not the other). The catalog therefore exposes its own
  store through the get-only `Store` property, which the catalog-accepting `LoadAsync` overloads use internally.
- **Mirror composition**: The public constructor accepts `SpeechModelDownloaderOptions` (for example a
  `DownloadMirror`) and forwards them to the `SpeechModelDownloader` it composes, so catalog downloads go
  through the mirror while keeping the catalog's install-hook orchestration.
- **State tracking**: state is resolved by combining `SpeechModelStore.IsInstalled` with the two in-memory
  `ConcurrentDictionary` sets (in-flight, most-recently-failed) described under Data Model. An installed model wins
  over an in-flight download or a failed attempt: while an upgrade runs, or after a failed one, the old install is
  still complete and loadable, so a host gating on `Downloaded` must not lock the user out of it.
- **Update flag instead of a state**: an outdated model keeps the `Downloaded` state and carries
  `SpeechModelDescriptor.IsUpdateAvailable`. A fifth `SpeechModelState` value would break exhaustive switches in hosts
  and would make a host gating on `Downloaded` treat a working model as unusable; the flag is additive and orthogonal.
- **Unavailable reason instead of a state**: a model whose pointer stays unreadable is reported as the existing
  `FailedOrCorrupt` state plus the additive `SpeechModelDescriptor.UnavailableReason`, for the same reason: no fifth
  state. `NotDownloaded` would be wrong (a host would offer a multi-gigabyte download for an installed model) and
  `Downloaded` would claim a loadable model; `FailedOrCorrupt` already means "installed content is not usable as it
  is", and a host that wants the cause reads the reason. `SpeechModelStore.IsInstalled`/`GetCurrentDirectory` keep
  throwing for that one model so a loader never guesses.

**Error Handling**: `AddModels` throws `ArgumentNullException` for a null array, a programming
error. `Enumerate()` and `GetState(modelId)` never throw for an honest state query
(only `ArgumentException` for an invalid `modelId` string, matching `SpeechModelStore`'s own
validation). `DownloadAsync` throws `ArgumentException` for an unknown `modelId` - an explicit,
user-invoked action, never composition or enumeration - and propagates `OperationCanceledException`
for a canceled download without marking the model failed (cancellation is a caller request, not
a corruption signal).

**Dependencies**: `SpeechModelStore`, `SpeechModelDownloader`, `IModelDownloadClient`,
`ISpeechModel`, `SpeechModelDescriptor`, `ISpeechDiagnostics`.

**Callers**: Hosts building a model-settings page (enumerate + download/delete actions per
the demo-application scope). Model-supplying extension methods such as `SpeechOnnxKokoro`'s
`AddKokoroModels()` (via `AddModels`). `SpeechRecognizerFactory`/`SpeechSynthesizerFactory`
catalog-based `LoadAsync` overloads (via `Store`).
