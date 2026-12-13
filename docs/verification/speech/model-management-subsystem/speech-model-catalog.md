### SpeechModelCatalog Verification

#### Verification Approach

`SpeechModelCatalog` is verified through deterministic unit tests using the internal test
constructor to inject a fake known-model list, a real temp-directory-backed `SpeechModelStore`,
and fake `IModelDownloadClient` implementations (a fixed-payload client for a successful/
checksum-mismatched download, and a `TaskCompletionSource`-gated client to deterministically
observe the `Downloading` state while a download is in flight). A system-level end-to-end test
(`SpeechTests.cs`) additionally proves the catalog composed over a scratch-directory store and a fake download
client through the internal constructor enumerates and tracks state correctly (the public constructor's
default composition is not exercised there).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Isolation**: Each test uses a unique scratch directory under `Path.GetTempPath()`

#### Acceptance Criteria

An empty known-model list enumerates to an empty list; `AddModels` returns the same catalog
instance for chaining and every model it registers appears in `Enumerate()`; a never-downloaded known
model reports `NotDownloaded`; a download in flight reports `Downloading`; a completed
successful download reports `Downloaded`; a checksum-mismatched download reports
`FailedOrCorrupt`; requesting a download for an unknown model id throws `ArgumentException`; the
`Store` property returns the exact `SpeechModelStore` instance the catalog was composed with; a
null entry in `AddModels` is rejected; a configured mirror reaches the download client; and a
zip-archive model is installed through its own install hook.

#### Test Scenarios

##### Enumerate with an empty known-model list returns an empty list

**Test**: `SpeechModelCatalog_Enumerate_EmptyKnownModels_ReturnsEmptyList`

##### AddModels returns the same catalog instance for chaining

**Test**: `SpeechModelCatalog_AddModels_ChainedCall_ReturnsSameInstance`

##### A model registered through AddModels appears in Enumerate

**Test**: `SpeechModelCatalog_AddModels_Called_AppearsInEnumerate`

Registration of the real, production models through the model packages' catalog extension methods (for example
`AddKokoroModels()`) is verified separately by those packages; see *SpeechOnnxKokoro ModelManagementSubsystem
Verification*.

##### The Store property returns the same store instance the catalog composes internally

**Test**: `SpeechModelCatalog_Store_Always_ReturnsInternalStoreInstance`

##### A never-downloaded known model reports NotDownloaded

**Test**: `SpeechModelCatalog_Enumerate_NeverDownloaded_ReportsNotDownloaded`

##### A download in flight reports Downloading

**Test**: `SpeechModelCatalog_GetState_DownloadInFlight_ReportsDownloading`

##### A successful download reports Downloaded after completion

**Test**: `SpeechModelCatalog_DownloadAsync_ValidModel_ReportsDownloadedAfterCompletion`

##### A checksum-mismatched download reports FailedOrCorrupt

**Test**: `SpeechModelCatalog_DownloadAsync_ChecksumMismatch_ReportsFailedOrCorrupt`

##### Downloading an unknown model id throws ArgumentException

**Test**: `SpeechModelCatalog_DownloadAsync_UnknownModelId_ThrowsArgumentException`

##### AddModels rejects an array containing a null entry

**Test**: `SpeechModelCatalog_AddModels_NullEntry_ThrowsArgumentException`

##### A configured mirror is forwarded through the catalog's download path

**Tests**: `SpeechModelCatalog_DownloadAsync_MirrorConfigured_ForwardsEffectiveUriThroughCatalog`,
`SpeechModelCatalog_DownloadAsync_MirrorConfigured_ForwardsEffectiveUriThroughPublicConstructor`

Verifies that the mirror-rewritten URI reaches the download client both through the internal test
constructor and through the public constructor (against an in-process stubbed server).

##### A zip-archive model is installed through its own install hook

**Test**: `SpeechModelCatalog_DownloadAsync_ZipArchiveModel_InstallsExtractedContentAndReportsDownloaded`

Verifies that the catalog's real download path runs the model's own install hook, leaving the
extracted content (not the archive) installed and the state `Downloaded`.

##### System integration: the catalog enumerates and tracks download state end-to-end

**Test**: `Speech_SystemIntegration_ModelCatalog_EnumeratesAndTracksDownloadState`

##### An installed model with changed pins is Downloaded with an update available

**Tests**: `SpeechModelCatalog_Enumerate_InstalledWithChangedPins_ReportsDownloadedWithUpdateAvailable`,
`SpeechModelCatalog_Enumerate_InstalledUpToDate_ReportsNoUpdate`,
`SpeechModelCatalog_IsUpdateAvailable_NotInstalledOrUnknown_ReturnsFalse`

An older version is installed through a separate catalog sharing the store; the catalog under test pins the current
payload. No update is reported for an up-to-date, not-installed or unknown model, and an invalid id is rejected.

##### An upgrade keeps the model Downloaded and clears or keeps the update flag

**Tests**: `SpeechModelCatalog_GetState_UpgradeInFlight_ReportsDownloadedAndUpdateAvailable`,
`SpeechModelCatalog_DownloadAsync_Upgrade_ClearsUpdateAvailable`,
`SpeechModelCatalog_DownloadAsync_UpgradeFails_StaysDownloadedWithUpdateAvailable`

While a gated client holds the upgrade in flight the state is `Downloaded` with the update still available (never
`Downloading`); a successful upgrade clears the flag; a failed one leaves the model `Downloaded` (never
`FailedOrCorrupt`, since the old install is intact) with the update still available.

##### Installed and current bundle names

**Test**: `SpeechModelCatalog_BundleNames_InstalledAndCurrent_ReflectInstallAndDescriptor`

A hand-built 0.3.x install of bundle `b1` reports `b1` as installed while the model's descriptor names `b2` as the
current bundle (and an update is available); a non-bundle model has none; an unknown id is rejected.

##### One model's locked pointer does not fail the enumeration

**Tests**: `SpeechModelCatalog_Enumerate_OneModelPointerPersistentlyLocked_FlagsThatModelAndDescribesOthers`,
`SpeechModelCatalog_Queries_PointerPersistentlyLocked_DoNotThrow`

Two models are installed and the first one's `active-bundle.json` is held open with `FileShare.None`, read by a store
whose pointer-read retry delays are empty (so the failure is immediate and deterministic). `Enumerate` returns both
models in order: the first as `FailedOrCorrupt` with an `UnavailableReason` naming the pointer file and no update flag,
the second as `Downloaded` with no reason. `GetState` reports `FailedOrCorrupt` for the locked model and `Downloaded`
for the other, `IsUpdateAvailable` is `false`, `GetInstalledBundleNames` is empty, and none of them throws, while
`SpeechModelStore.IsInstalled` still throws `SpeechModelStoreException` for the locked model.
