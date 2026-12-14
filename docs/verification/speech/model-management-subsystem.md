## ModelManagementSubsystem Verification

### Verification Approach

The ModelManagementSubsystem is verified through deterministic unit tests against a fake
`IModelDownloadClient` for `SpeechModelStore`'s side-by-side install, activation and install-state logic (with
`ModelStoreLock`'s cross-instance exclusion) and
`SpeechModelDownloader`'s fetch/verification/failure-state orchestration, plus a real
end-to-end test of `HttpModelDownloadClient` against an in-process `WireMock.Net`-stubbed HTTP
server. This proves both the pure orchestration logic (fast,
deterministic, no network) and the one real network-facing implementation (genuinely downloads
over HTTP) without requiring any external network access. Two store and downloader instances over one scratch root
stand in for two processes.

### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Isolation**: Each `SpeechModelStore`/`SpeechModelDownloader` test uses a unique scratch
  directory under `Path.GetTempPath()`, deleted on test disposal
- **Stubbed HTTP**: `HttpModelDownloadClientTests` starts an in-process `WireMock.Net`
  `WireMockServer`, stubbing one fixed response per test; no real network access
- **Range-aware fake server**: resume scenarios use `Fakes/FakeRangeHttpMessageHandler.cs`, an in-memory
  `HttpMessageHandler` that serves one file honoring `Range` (`206`, `416`, or `200` when told to ignore it) and
  can drop the connection after a set number of bytes; it is plugged into a real `HttpModelDownloadClient`
- **Synthetic bundles**: bundle scenarios use `Fakes/ModelBundleTestZips.cs`, which builds small bundle zips in
  memory with `System.IO.Compression` (README.txt, LICENSE, optional NOTICE, `model.json` and two vendor files) and
  the matching `SpeechModelBundle` declarations

### Unit Verification Documents

See each unit's own verification document for its detailed test scenarios:
`speech-model-store.md`, `model-store-lock.md`, `speech-model-store-options.md`, `speech-model-store-exception.md`,
`speech-model-downloader.md`, `speech-model-downloader-options.md`, `download-mirror.md`,
`speech-model-download-file.md`,
`speech-model-download-descriptor.md`, `speech-model-download-progress.md`,
`i-model-download-client.md`, `http-model-download-client.md`,
`speech-model-descriptor-enums.md`, `speech-model-parameters.md`, `speech-model-contract.md`,
`speech-model-descriptor.md`, `speech-model-catalog.md`, `reference-voice-pack.md`,
`reference-voice-pack-installer.md`, `reference-voice-library.md`, `zip-entry-path-validator.md`,
`speech-model-bundle.md`, `speech-model-bundle-installer.md`.

### Test Scenarios

The scenarios below are subsystem-level behaviors; each is proven by the named tests, which
exercise the units together through the fake download client (no network).

#### Download, verify and install

**Stimulus**: `SpeechModelDownloader.DownloadAsync` for a descriptor served by the fake client.

**Expected**: Content is staged, verified, published as its own bundle and switched to; a checksum mismatch
installs nothing; a canceled download installs nothing.

**Tests**: `SpeechModelDownloaderTests.cs` -
`SpeechModelDownloader_DownloadAsync_ChecksumMismatch_ReportsChecksumMismatchAndInstallsNothing`,
`SpeechModelDownloader_DownloadAsync_CanceledMidDownload_ThrowsAndInstallsNothing`

#### Repeat install is a fast path

**Stimulus**: A second `DownloadAsync` for an installed model id whose pins are unchanged.

**Expected**: `Installed` is returned without fetching or staging; the prior install is intact.

**Tests**: `SpeechModelDownloader_DownloadAsync_AlreadyInstalled_ReturnsInstalledWithoutFetchingOrStaging`,
`SpeechModelDownloader_DownloadAsync_InstalledAndPinsUnchanged_StillNoOp`

#### Mirror redirection

**Stimulus**: A downloader configured with a mirror.

**Expected**: The client is asked for the mirror-resolved URI.

**Test**: `SpeechModelDownloader_DownloadAsync_MirrorConfigured_ForwardsEffectiveUri`

#### Downloads are serialized per model id and concurrent across models

**Stimulus**: Two concurrent `DownloadAsync` calls for the same model id, then for two different model ids.

**Expected**: Same-id calls run one after the other (a call canceled while waiting never reaches the
client); different-id calls run concurrently with no pool limit.

**Tests**: `SpeechModelDownloader_DownloadAsync_TwoConcurrentRequestsForSameModelId_AreSerialized`,
`SpeechModelDownloader_DownloadAsync_CanceledWhileQueued_ThrowsWithoutReachingClient`,
`SpeechModelDownloader_DownloadAsync_TwoConcurrentRequestsForDifferentModels_RunConcurrently`

#### Catalog tracks download state

**Stimulus**: Enumerate and query the catalog before and during a download.

**Expected**: `NotDownloaded` before, `Downloading` while in flight.

**Tests**: `SpeechModelCatalog_Enumerate_NeverDownloaded_ReportsNotDownloaded`,
`SpeechModelCatalog_GetState_DownloadInFlight_ReportsDownloading`

#### Uninstall leaves live staging alone

**Stimulus**: `SpeechModelStore.Uninstall` while another operation has staging in progress.

**Expected**: The install is removed, replaced directories are cleaned and live staging survives.

**Tests**: `SpeechModelStore_Uninstall_LiveStagingDirectory_IsLeftAlone`,
`SpeechModelStore_Uninstall_ReplacedDirectories_AreRemoved`

#### Failed install or upgrade preserves the prior install

**Stimulus**: `SpeechModelStore.CompleteInstall` over an existing install where publishing the staged
content, or switching the pointer, fails.

**Expected**: The prior install is still the active bundle, still reads as installed and is unmodified; there is
no state in which it is absent.

**Tests**: `SpeechModelStore_CompleteInstall_SecondInstall_ActivatesNewContentAndKeepsPrevious`,
`SpeechModelStore_CompleteInstall_MoveFails_KeepsPreviousBundleActive`,
`SpeechModelStore_CompleteInstall_PointerWriteFails_ThrowsAndKeepsPreviousActive`

#### Outdated installs are detected and upgraded side by side

**Stimulus**: An installed model (made by this library or by an earlier version) whose download descriptor now pins
different files; enumerate the catalog, then download.

**Expected**: The model enumerates as `Downloaded` with an update available; a download that fails (offline, tampered,
cancelled) leaves the old bundle active; a successful download installs the new bundle beside the old one and
switches to it, the old install is kept as the previous bundle and an earlier version's `current/` is untouched.

**Tests**: `SpeechModelStore_IsOutdated_RecordedPins_DetectsChangedAddedAndRemovedFiles`,
`SpeechModelStore_IsOutdated_LegacyInstall_UsesBundleLicenseProbe`,
`SpeechModelDownloader_DownloadAsync_InstalledButOutdated_UpgradesWithoutForceAndKeepsOldBundle`,
`SpeechModelDownloader_DownloadAsync_LegacyCurrentB1_UpgradesToB2SideBySideLegacyUntouched`,
`SpeechModelDownloader_DownloadAsync_OutdatedUpgradeOffline_ReportsNetworkBlockedAndKeepsOldActive`,
`SpeechModelCatalog_Enumerate_InstalledWithChangedPins_ReportsDownloadedWithUpdateAvailable`,
`SpeechModelCatalog_GetState_UpgradeInFlight_ReportsDownloadedAndUpdateAvailable`

#### Crashes leave a usable install

**Stimulus**: An install interrupted while staging, after publishing but before activating, or by a failing pointer
replacement.

**Expected**: The previous bundle (or no install) is what readers see; the next install sweeps abandoned staging and
adopts a published bundle without downloading again.

**Tests**: `SpeechModelStore_CompleteInstall_StagingLeftBehind_ExistingActive_StaysActiveAndUsable`,
`SpeechModelStore_CommitBundle_WithoutActivate_ActiveStillOldBundleAndNewMatchesPins`,
`SpeechModelDownloader_DownloadAsync_BundleCommittedButNotActivated_AdoptsWithoutDownloading`

#### 0.3.x installs keep working in place

**Stimulus**: A hand-built 0.3.x install (`current/` plus its manifest) queried, then upgraded.

**Expected**: Queries write nothing; the upgrade leaves the legacy files byte-identical and records them as the
previous bundle.

**Tests**: `SpeechModelStore_ResolveActive_LegacyCurrent_ResolvesWithoutWritingAnything`,
`SpeechModelStore_CompleteInstall_OverLegacy_LegacyUntouchedAndBecomesPrevious`

#### Retention skips a bundle it finds in use (best effort)

**Stimulus**: Three generations installed with a file of the oldest bundle held open, then released.

**Expected**: Only the active and previous bundles remain, except that a bundle with an open file is skipped intact
and removed by a later cleanup. The probe is best effort: the test relies on exclusive-open semantics (Windows sharing
modes, .NET file locking on Unix) and does not claim to protect a program that holds no such handle.

**Tests**: `SpeechModelStore_PruneBundles_KeepsActiveAndPreviousOnly`,
`SpeechModelStore_PruneBundles_FileInUse_SkipsCandidateThenDeletesAfterRelease`,
`SpeechModelStore_RollBack_SwapsActiveAndPrevious_PinsAndOutdatedFalse`

#### Clean reclaims unused bundles, optionally the previous one, and stale pointer temporaries

**Stimulus**: A cleanup (plain and asking for the previous bundle too) over models with an active and a previous
bundle, a legacy previous bundle, a previous bundle in use, a committed but never activated bundle and a stray
temporary pointer file; an already-active pinned bundle activated again.

**Expected**: The plain cleanup keeps the previous bundle; the cleanup that includes it removes it (never the active
bundle, never a bundle in use); a never-activated bundle is removed while another is active; a stray pointer
temporary is removed under the lock only; activating the active pinned bundle clears the pin.

**Tests**: `SpeechModelStore_CleanUpLeftovers_IncludePrevious_RemovesPreviousKeepsActive`,
`SpeechModelStore_CleanUpLeftoversAsync_IncludePrevious_RemovesPreviousKeepsActive`,
`SpeechModelStore_CleanUpLeftovers_IncludePrevious_LegacyIsTreatedLikeAnyOtherBundle`,
`SpeechModelStore_CleanUpLeftovers_IncludePrevious_PreviousInUse_SkipsThenRemovesAfterRelease`,
`SpeechModelStore_CleanUpLeftovers_CommittedButNeverActivatedBundle_IsRemovedWhileAnotherIsActive`,
`SpeechModelStore_ActivateBundle_LeftoverPointerTemporary_IsRemovedByNextFlip`,
`SpeechModelStore_CleanUpLeftovers_LeftoverPointerTemporary_IsRemovedOnlyUnderTheLock`,
`SpeechModelStore_ActivateBundle_AlreadyActive_ClearsPinAndOtherwiseWritesNothing`

#### A present pointer is never mistaken for an absent one

**Stimulus**: The active-bundle pointer is held open exclusively for a moment, held for every retry, missing at the
first look, or genuinely absent; a reader polls while the pointer is flipped; a download is requested while the
pointer stays locked.

**Expected**: A transient lock or gap is retried and the pointer is used; a pointer that stays locked raises a clear
`SpeechModelStoreException` (never the legacy install or "not installed") and a download reports `IoFailure` without
calling the client; a genuinely absent pointer is absent after one confirming wait; a polling reader only ever sees
complete bundles.

**Tests**: `SpeechModelStore_ResolveActive_PointerTransientlyLocked_ReadsPointerAfterRetry`,
`SpeechModelStore_ResolveActive_PointerNotFoundThenAppears_ReadsPointer`,
`SpeechModelStore_ResolveActive_PointerPersistentlyLocked_ThrowsClearExceptionAndIsNeverAbsent`,
`SpeechModelStore_ResolveActive_PointerGenuinelyAbsent_IsAbsentAfterOneConfirmingWait`,
`SpeechModelStore_ActivateBundle_ConcurrentReader_NeverSeesPartialOrMissingPointer`,
`SpeechModelDownloader_DownloadAsync_PointerPersistentlyLocked_ReturnsIoFailureWithoutDownloading`

#### Writers of one model are serialized across instances

**Stimulus**: A second store or downloader instance acts on a model whose writer lock another instance holds.

**Expected**: A bounded wait ends in a clear error (`IoFailure` for a download); nothing is downloaded or removed;
readers are unaffected; two instances installing the same model download it once.

**Tests**: `ModelStoreLock_Acquire_HeldByOtherLease_TimesOutWithSpeechModelStoreException`,
`SpeechModelStore_Uninstall_LockHeldByOtherStore_ThrowsClearErrorWhileReadersStillWork`,
`SpeechModelDownloader_DownloadAsync_LockHeldByOtherStore_ReturnsIoFailureWithClearMessage`,
`SpeechModelDownloader_DownloadAsync_TwoStoreInstancesSameModel_SecondWaitsThenFindsInstalled`

#### Reference voice pack install, upgrade and uninstall

**Stimulus**: `ReferenceVoiceLibrary.InstallPackAsync` for a synthetic archive, then an upgrade from
voices-only to emotions, then `UninstallPackAsync`, including while an install is in flight.

**Expected**: Only allow-listed entries are installed; a failed or canceled upgrade keeps the previous
install; a pack whose active-bundle pointer stays locked makes the install return `IoFailure` instead of throwing;
uninstall keeps the user folder and, while an install is in flight, waits for it and then removes
the pack (or throws `OperationCanceledException` if canceled while waiting).

**Tests**: `ReferenceVoiceLibrary_InstallPack_Success_InstallsVoicesAndUpdatesState`,
`ReferenceVoiceLibrary_InstallPack_UpgradeFromVoicesOnly_AddsEmotions`,
`ReferenceVoiceLibrary_InstallPack_FailedUpgrade_KeepsPreviousInstall`,
`ReferenceVoiceLibrary_InstallPack_PointerPersistentlyLocked_ReturnsIoFailure`,
`ReferenceVoiceLibrary_UninstallPackAsync_RemovesPackKeepsUserFolder`,
`ReferenceVoiceLibrary_UninstallPackAsync_WhileInstalling_WaitsThenRemoves`,
`ReferenceVoiceLibrary_UninstallPackAsync_CanceledWhileWaiting_LeavesInstallIntact`,
`ReferenceVoiceLibrary_UninstallPackAsync_AlreadyCanceled_DoesNothingAndReleasesLock`

#### Reference voice merge

**Stimulus**: `ReferenceVoiceLibrary.EnumerateVoices` with caller, user and pack voices.

**Expected**: Voices appear in precedence order and the first id wins.

**Test**: `ReferenceVoiceLibrary_EnumerateVoices_MergesInPrecedenceOrderFirstIdWins`

#### Real HTTP download

**Stimulus**: `HttpModelDownloadClient` against the in-process WireMock.Net server.

**Expected**: Exact bytes with monotonically increasing progress; non-2xx throws
`HttpRequestException`.

**Tests**: `HttpModelDownloadClient_DownloadAsync_StubbedServer_DownloadsExactBytesWithProgress`,
`HttpModelDownloadClient_DownloadAsync_NonSuccessResponse_ThrowsHttpRequestException`. Further
scenarios are listed in `http-model-download-client.md`.

#### Failure classification

**Stimulus**: A download through the fake client that fails with an HTTP error, a network-level
failure, a local I/O failure or an unexpected exception.

**Expected**: The result is classified as `HttpError`, `NetworkBlocked`, `IoFailure` or the generic
`Failed` fallback; a checksum mismatch is `ChecksumMismatch`; cancellation propagates unchanged.

**Tests**: `SpeechModelDownloader_DownloadAsync_HttpRequestExceptionWithStatusCode_ReportsHttpError`,
`SpeechModelDownloader_DownloadAsync_HttpRequestExceptionWrappingSocketException_ReportsNetworkBlocked`,
`SpeechModelDownloader_DownloadAsync_IoException_ReportsIoFailure`,
`SpeechModelDownloader_DownloadAsync_ChecksumMismatch_ReportsChecksumMismatchAndInstallsNothing`

#### Parameter diagnostics

**Stimulus**: A `parameterValues` bag containing an invalid value, or an unknown key, is validated
against a model's declared parameters.

**Expected**: An invalid value throws `ArgumentException`; an unknown key is reported through an
`Info` diagnostic and otherwise ignored.

**Tests**: `SpeechModelParameterDiagnostics_ValidateAndReport_NumericParameterOutOfRange_Throws`,
`SpeechModelParameterDiagnostics_ValidateAndReport_UnrecognizedParameterId_ReportsInfoAndDoesNotThrow`,
and, for null arguments, the four
`SpeechModelParameterDiagnostics_ValidateAndReport_Null{ModelId,DeclaredParameters,Diagnostics,Category}_ThrowsArgumentNullException`
tests (`Speech-Models-TunableParameterArgumentValidation`)

#### Catalog registration

**Stimulus**: Models are registered through `SpeechModelCatalog.AddModels` and the catalog is
enumerated.

**Expected**: The registered models appear in the enumeration, and `AddModels` returns the same
catalog instance.

**Tests**: `SpeechModelCatalog_AddModels_Called_AppearsInEnumerate`,
`SpeechModelCatalog_AddModels_ChainedCall_ReturnsSameInstance`

#### Store reports installed only with a complete active bundle

**Stimulus**: `SpeechModelStore.IsInstalled` for no install, a bundle folder or `current/` without its completeness
record, a malformed, empty or unreadable manifest, and a damaged or hostile pointer.

**Expected**: `false` (or the 0.3.x install when there is one) in every case, never an exception.

**Tests**: `SpeechModelStore_IsInstalled_NoInstall_ReturnsFalse`,
`SpeechModelStore_IsInstalled_CurrentWithoutManifest_ReturnsFalse`,
`SpeechModelStore_IsInstalled_ManifestIsMalformedJson_ReturnsFalse`,
`SpeechModelStore_ResolveActive_PointerNamesBundleWithoutMarker_ReadsAsNotInstalled`,
`SpeechModelStore_ResolveActive_TamperedOrUnknownPointer_FallsBackToLegacyOrNotInstalled`

#### Storage root is configurable

**Stimulus**: Construct a store with no options, and with a root path override.

**Expected**: The default root is under `LocalApplicationData`; an override is used verbatim; a null,
empty or whitespace-only override means "no override" and the default root is used.

**Tests**: `SpeechModelStore_Constructor_NoOptions_ResolvesUnderLocalApplicationData`,
`SpeechModelStore_Constructor_RootPathOverride_UsesOverrideVerbatim`,
`SpeechModelStore_Constructor_NullOrEmptyRootPathOverride_UsesDefaultRoot`

#### Failed uninstall is signaled and never reads as installed

**Stimulus**: Uninstall while a file handle is open in `current/` or in either bundle of a side-by-side install, with an
undeletable manifest, or with the previous bundle's manifest undeletable.

**Expected**: `SpeechModelStoreException` is thrown; after a failed uninstall that removed the markers the model reads
as not installed and resolves no remaining (older) bundle (Windows-only open-handle scenarios); when the previous
bundle's manifest cannot be deleted nothing that outranks it was removed, so the model still resolves to the same active
install, and a repeated uninstall finishes the removal.

**Tests**: `SpeechModelStore_Uninstall_OpenFileHandleInCurrent_ThrowsSpeechModelStoreException`,
`SpeechModelStore_Uninstall_ManifestDeleteFails_ThrowsSpeechModelStoreException`,
`SpeechModelStore_Uninstall_SideBySideBundleFileInUse_ReadsNotInstalledAndRepeatFinishes`,
`SpeechModelStore_Uninstall_PreviousBundleMarkerLocked_KeepsActiveInstallResolvable`

#### Download descriptors validate themselves

**Stimulus**: Build download files and descriptors with an HTTP URI, a bad checksum, an escaping
install path, an empty list or duplicate install paths.

**Expected**: `ArgumentException` (or `ArgumentNullException`) at construction.

**Tests**: `SpeechModelDownloadFile_Constructor_HttpUri_ThrowsArgumentException`,
`SpeechModelDownloadFile_Constructor_InvalidChecksum_ThrowsArgumentException`,
`SpeechModelDownloadDescriptor_Constructor_EmptyFileList_ThrowsArgumentException`,
`SpeechModelDownloadDescriptor_Constructor_DuplicateInstallPaths_ThrowsArgumentException`

#### Progress is reported

**Stimulus**: A download through the fake client with an `IProgress` sink; progress fractions with a
known, unknown and zero total.

**Expected**: Increasing progress is reported; the fraction is computed, `null` or one respectively.

**Tests**: `SpeechModelDownloader_DownloadAsync_ValidPayload_InstallsModelAndReportsProgress`,
`SpeechModelDownloadProgress_FractionComplete_KnownTotal_ComputesFraction`,
`SpeechModelDownloadProgress_FractionComplete_UnknownTotal_ReturnsNull`,
`SpeechModelDownloadProgress_FractionComplete_ZeroTotalBytes_ReturnsOne`

#### Mirror authentication is sent only to the mirror

**Stimulus**: `HttpModelDownloadClient` with a bearer or credential mirror, against the WireMock.Net server.

**Expected**: The matching `Authorization` header is sent to the mirror, none outside it, and none on a
redirected request.

**Tests**: `HttpModelDownloadClient_DownloadAsync_BearerTokenMirror_SendsBearerAuthorizationHeader`,
`HttpModelDownloadClient_DownloadAsync_CredentialsMirror_SendsBasicAuthorizationHeader`,
`HttpModelDownloadClient_DownloadAsync_NonMirrorUriWithMirrorConfigured_SendsNoAuthorizationHeader`,
`HttpModelDownloadClient_DownloadAsync_MirrorRedirect_StripsAuthorizationHeaderOnRedirectedRequest`

#### Timeouts are classified as network-blocked

**Stimulus**: The built-in client's own timeout, and a non-timeout cancellation from an injected client.

**Expected**: `NetworkBlocked` for the internal timeout; `Failed` for an unrelated cancellation exception.

**Tests**: `SpeechModelDownloader_DownloadAsync_HttpModelDownloadClientInternalTimeout_ReportsNetworkBlocked`,
`SpeechModelDownloader_DownloadAsync_HttpModelDownloadClientNonTimeoutCancellation_ReportsFailed`

#### Catalog states and store exposure

**Stimulus**: A catalog download that succeeds, one that fails its checksum, and a read of `Store`.

**Expected**: `Downloaded` after success; `FailedOrCorrupt` after a failure; `Store` is the catalog's own store,
so a host resolves an installed model's directory and composes a recognizer or synthesizer through the same
catalog instance (`Speech-Models-CatalogStoreComposition`); a mirror passed to the catalog constructor is used.

**Tests**: `SpeechModelCatalog_DownloadAsync_ValidModel_ReportsDownloadedAfterCompletion`,
`SpeechModelCatalog_DownloadAsync_ChecksumMismatch_ReportsFailedOrCorrupt`,
`SpeechModelCatalog_Store_Always_ReturnsInternalStoreInstance`,
`SpeechModelCatalog_DownloadAsync_MirrorConfigured_ForwardsEffectiveUriThroughPublicConstructor`

#### Model contract declarations and hooks

**Stimulus**: Fake recognition and synthesis models declaring parameters, audio formats and defaults.

**Expected**: Declarations are exposed through the contract; default hooks leave staging and text unchanged.

**Tests**: `ISpeechModel_Parameters_DeclaresEveryDescriptorKind`,
`ISpeechModel_AudioTagSupportAndDownloadDescriptor_AreExposed`,
`IRecognitionModel_AudioFormat_DeclaredByModel_IsExposed`,
`ISynthesisModel_PreferredAudioFormat_DeclaredByModel_IsExposed`,
`ISpeechModel_InstallAsync_DefaultImplementation_CompletesWithoutModifyingStagingDirectory`,
`ISpeechModel_NormalizeText_DefaultImplementation_ReturnsInputUnchanged`

#### Bundled model installs its verified vendor files

**Stimulus**: `SpeechModelDownloader.DownloadAsync` for a bundle descriptor served by the fake client, with
`SpeechModelBundle.InstallAsync` as the install hook; and a bundle entry name that escapes the directory.

**Expected**: The vendor files are installed at their install paths with the bundle's license folder and no zip;
the mirror path of a bundle is `{mirror}/{model-id}/{bundle}.zip`; an unsafe entry name fails before anything is
written.

**Tests**: `SpeechModelDownloader_DownloadAsync_ValidBundle_InstallsVendorFilesAndLicenses`,
`SpeechModelDownloader_ResolveEffectiveUri_Bundle_UsesModelIdAndZipName`,
`SpeechModelBundleInstaller_InstallAsync_EntryEscapingDirectory_ThrowsInvalidDataException`

#### Unverified bundles install nothing

**Stimulus**: A bundle zip whose bytes differ from its pin; a correctly pinned zip holding a tampered vendor file,
both for a fresh model and over earlier content; a self-consistent zip whose vendor file differs from the compiled
pin.

**Expected**: `ChecksumMismatch` for the zip (the install hook never runs); `Failed` with `InvalidDataException` for
the tampered contents, with no `current/` for a fresh model and the earlier content unchanged otherwise.

**Tests**: `SpeechModelDownloader_DownloadAsync_BundleZipChecksumMismatch_ReportsChecksumMismatch`,
`SpeechModelDownloader_DownloadAsync_BundleExtractionFails_LeavesNoCurrentAndKeepsPriorInstall`,
`SpeechModelBundleInstaller_InstallAsync_FileHashDiffersFromPinnedContents_ThrowsInvalidDataException`

#### Interrupted downloads resume

**Stimulus**: The built-in client over the range-aware fake server, whose first response drops after 100 bytes;
then a retry. Separately, a server that ignores `Range`.

**Expected**: The first attempt installs nothing and keeps 100 bytes; the retry sends `Range: bytes=100-`, reports
an `Info` resume diagnostic and installs the exact file; a server ignoring `Range` gets a full download that still
installs.

**Tests**: `SpeechModelDownloader_DownloadAsync_InterruptedTransfer_ResumesFromPartialOnRetry`,
`SpeechModelDownloader_DownloadAsync_ServerIgnoresRange_RestartsAndInstalls`

#### Partial downloads are retained and cleaned up

**Stimulus**: A transfer canceled part-way; a stale partial file that makes the resumed file fail its checksum; a
successful install with a stale partial file present; leftover cleanup and uninstall with a partial file present.

**Expected**: The canceled transfer's bytes are kept; the failing partial is discarded; a successful install and an
uninstall remove `.partial/`; leftover cleanup keeps it.

**Tests**: `SpeechModelDownloader_DownloadAsync_CanceledMidTransfer_KeepsPartial`,
`SpeechModelDownloader_DownloadAsync_ResumedFileFailsChecksum_DiscardsPartial`,
`SpeechModelDownloader_DownloadAsync_SuccessfulInstall_RemovesPartials`,
`SpeechModelStore_Uninstall_RemovesPartials`, `SpeechModelStore_CleanUpLeftovers_KeepsPartials`

### Requirement Coverage Summary

Each subsystem requirement is verified at its own level by the tests named in
`docs/reqstream/speech/model-management-subsystem.yaml`; the list maps requirement groups to the
scenarios above, and every unit requirement is covered by the unit verification documents.

- `Speech-Models-AtomicInstall`, `-AtomicInstallFailureSafety`, `-InstallStateQuery`, `-Uninstall`, `-LeftoverCleanup`:
  Download, verify and install; Failed install or upgrade preserves the prior install; Crashes leave a usable install;
  Store reports installed only with a complete active bundle; Failed uninstall is signaled; Uninstall leaves live
  staging alone
- `Speech-Models-LegacyInstallCompatibility`: 0.3.x installs keep working in place
- `Speech-Models-BundleRetention`: Retention skips a bundle it finds in use (best effort); Clean reclaims unused
  bundles, optionally the previous one, and stale pointer temporaries
- `Speech-Models-PointerReadRobustness`: A present pointer is never mistaken for an absent one
- `Speech-Models-CrossProcessWriterSerialization`: Writers of one model are serialized across instances
- `Speech-Models-OutdatedInstallUpgrade`: Outdated installs are detected and upgraded side by side
- `Speech-Models-ConfigurableRoot`: Storage root is configurable
- `Speech-Models-DownloadOrchestration`, `-PerModelDownloadSerialization`, `-CrossModelDownloadConcurrency`,
  `-HonestFailureStates`, `-PriorInstallProtected`: Download, verify and install; Repeat install is a fast path;
  Downloads are serialized per model id and concurrent across models
- `Speech-Models-RicherFailureClassification`, `-FailureErrorPopulated`, `-CallerCancellationNotAFailure`,
  `-DownloadFailureDiagnostics`: Failure classification; Timeouts are classified as network-blocked
- `Speech-Models-DownloadDescriptors`, `-DownloadProgress`, `-MockableHttpSeam`: Download descriptors validate
  themselves; Progress is reported; Real HTTP download
- `Speech-Models-MirrorRedirect`, `-MirrorAuthentication`, `-MirrorAuthenticationRedirectStripping`,
  `-MirrorAuthenticationTransportPolicy`: Mirror redirection; Mirror authentication is sent only to the mirror
- `Speech-Models-ContractDeclaration`, `-ContractParameterDeclaration`, `-ContractAudioTagAndDownloadDeclaration`,
  `-ContractLicenseDeclaration`, `-ContractHooks`, `-ContractRoleMembers`: Model contract declarations and hooks
- `Speech-Models-TunableParameters`, `-TunableParameterDescriptorValidation`, `-TunableParameterValueValidation`,
  `-TunableParameterArgumentValidation`, `-TunableParameterUnrecognizedIdTolerance`: Parameter diagnostics
- `Speech-Models-CatalogEnumeration`, `-CatalogStateReporting`, `-CatalogStoreComposition`: Catalog registration;
  Catalog tracks download state; Catalog states and store exposure
- `Speech-Models-ReferenceVoice*`: Reference voice pack install, upgrade and uninstall; Reference voice merge
- `Speech-Models-BundleExtraction`, `-BundleVerification`: Bundled model installs its verified vendor files;
  Unverified bundles install nothing
- `Speech-Models-ResumableDownload`, `-PartialDownloadRetention`: Interrupted downloads resume; Partial downloads
  are retained and cleaned up

### Acceptance Criteria

A ModelManagementSubsystem test run passes when all of the following hold:

- `SpeechModelStore` never reports a model installed unless its active bundle is complete (a valid pointer naming a
  bundle with its completeness record, or an intact 0.3.x install), a failed or interrupted install or upgrade leaves
  the prior install active and usable, and a 0.3.x install is never moved, rewritten or deleted by an upgrade.
- A second `DownloadAsync` call for an already-installed model id with unchanged pins returns `Installed` immediately
  without any network or staging activity, leaving a prior successful install completely untouched; a call with
  changed pins installs the new files beside the old and switches to them, and keeps the old install active after any
  failure.
- A canceled download discards its staging directory and propagates `OperationCanceledException`
  completely unchanged, never reclassified as a failure outcome.
- A download/install failure is classified into `HttpError`, `NetworkBlocked`, `IoFailure`, or the
  generic `Failed` fallback exactly as documented in `speech-model-downloader.md`.
- With no `DownloadMirror` configured every file resolves and fetches from its own declared URI
  completely unchanged; with one configured every file resolves beneath the mirror, with its
  configured authentication applied - by the `HttpModelDownloadClient` instance constructed with
  it - to every request that instance issues.
- `HttpModelDownloadClient` genuinely downloads exact bytes with monotonically increasing progress
  from a WireMock.Net-stubbed server, throws `HttpRequestException` for a non-2xx response, and
  sends a preemptive `Authorization` header (Basic or Bearer) only when a mirror is supplied at
  construction.
- Every tunable-parameter descriptor rejects an internally inconsistent range/option-set/default at
  construction.
- `SpeechModelParameterDiagnostics` throws `ArgumentException` for a value invalid for a parameter
  a model declares, and for a supplied key naming a parameter the model does not declare it ignores
  the key but reports it through an `Info` diagnostic.
- `SpeechModelCatalog` correctly reports `NotDownloaded`, `Downloading`, `Downloaded`, and
  `FailedOrCorrupt` for an injected fake model as a download is requested, in progress, completes,
  or fails, and models registered through `AddModels` appear in its enumeration.
- The reference-voice units install only the allow-listed pack entries safely, keep a failed or
  canceled upgrade's previous install, make an uninstall that arrives during an in-flight install
  wait for it and then remove the pack, never touch the user voice folder, and list voices merged in
  the documented precedence with emotion clips exposed as mood variants of a voice rather than as
  extra voices.
- A bundled model installs only when its zip matches its pin and every vendor file matches both the bundle's
  `model.json` and the compiled pin; any unsafe entry name, unexpected or missing entry, or mismatch installs
  nothing and leaves earlier content untouched.
- With the built-in HTTP client an interrupted file download resumes from its kept bytes on the next call,
  falls back to a full download when the server ignores or refuses the range, discards kept bytes that fail
  verification, and leaves no partial files after a successful install or an uninstall.

The concrete
`IRecognitionModel`/`ISynthesisModel` implementations shipped by this repository are not part of
this subsystem; they are verified by the sibling SpeechOnnxKokoro, SpeechOnnxPiper, SpeechOnnxNemotronStt and
SpeechOnnxChatterboxTurbo libraries (see their ModelManagementSubsystem verification documents).
