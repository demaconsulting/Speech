### SpeechModelDownloader

#### Verification Approach

Verified through direct unit tests in `SpeechModelDownloaderTests.cs` against a fake
`IModelDownloadClient` (`FakeModelDownloadClient`, `BarrierModelDownloadClient`,
`OrderTrackingModelDownloadClient`, and `ThrowingModelDownloadClient`), so every scenario -
concurrency, checksum verification, installation, the already-installed fast path, mirror URI
resolution/forwarding, and honest failure classification - runs deterministically with no real
network access. `ThrowingModelDownloadClient` throws an exact, caller-chosen exception shape
(including a wrapped `AuthenticationException`/`SocketException`, a bare `TaskCanceledException`,
an `IOException`, an `UnauthorizedAccessException`, and an unmatched `InvalidOperationException`)
so each `ClassifyFailure` branch is exercised through the real `DownloadAsync` catch chain rather
than by calling a private method directly. `FakeModelDownloadClient` additionally records each
call's source `Uri` (in a `Calls` list) so mirror-configured and no-mirror scenarios can assert
exactly which effective URI `SpeechModelDownloader` forwarded to the download client; mirror
*authentication* coverage (the `Authorization` header applied only to a request within the
configured mirror's base URI) is instead verified against the real `HttpModelDownloadClient` in
`HttpModelDownloadClientTests`, since `IModelDownloadClient` itself carries no auth parameter for
a generic fake to observe. `ResolveEffectiveUri`
itself is exercised directly (it is `internal`, reachable via this project's
`InternalsVisibleTo` grant from the core project) across trailing-slash, subdirectory, and
URL-unsafe-character edge cases. Cross-model concurrency and same-model-id serialization are both
proven with deterministic synchronization primitives (a `TaskCompletionSource`-based arrival
barrier and an explicit release gate, respectively) rather than timing-based waits for the
positive outcome; the only bounded delay is the same-model negative assertion (the second call
has not reached the client and has not completed), which can only let a regression pass, never
fail a correct implementation. A
regression back to a global single-flight lock fails the cross-model test with a bounded timeout instead
of passing by coincidence or hanging indefinitely. Progress is observed via a hand-written
synchronous `IProgress<T>` test double rather than `System.Progress<T>`, since `Progress<T>`
posts each report independently (via a captured `SynchronizationContext` or the thread pool) with
no ordering guarantee across successive reports - `SynchronousProgress<T>` forwards
deterministically in the exact order reports are raised, which these tests' monotonicity
assertions depend on. The `ISpeechModel`-aware `DownloadAsync(model, ...)` overload is verified
both against small, in-test `ISpeechModel` stubs (`RecordingInstallHookModel`,
`ThrowingInstallHookModel`) that isolate exactly when/how `InstallAsync` is invoked, and end to
end via `FakeRecognitionModel(useZipArchivePayload: true)` through the store's real `current/`
directory. `SpeechModelCatalogTests.cs` additionally proves the catalog's own `DownloadAsync` call
path (not just the downloader in isolation) genuinely runs a zip-archive model's install hook.
The already-installed fast path is proven both directly (a `Substitute.For<IModelDownloadClient>`
that must never be invoked) and indirectly (a second `DownloadAsync` call, with the same pins, for an
already-installed model id, supplying a model whose `InstallAsync` hook would throw, confirming the fast path
short-circuits before it would ever run). A call whose pins differ is an upgrade: the upgrade scenarios build an
installed older version through a first downloader (or a hand-built 0.3.x install), then run a second downloader over
the same store with a fake client that serves, tampers with, refuses (offline), cancels or crashes the new download,
and assert that the old bundle stays active and usable in every failure case. Crash recovery is simulated by running
only the first install steps through the store's internal primitives. Lock contention uses a second store instance with
a short wait.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- Each test constructs a `SpeechModelStore` rooted at a unique scratch directory

#### Acceptance Criteria

Tests pass when a valid payload installs the model and reports monotonically increasing, correctly-indexed progress; a
checksum mismatch installs nothing, reports `ChecksumMismatch`, and populates `Error` with a descriptive exception; a
second `DownloadAsync` call for a model id that is already installed from the same pins returns `Installed` immediately
without ever invoking the download client, reporting an `Info` diagnostic, regardless of the model (including one whose
`InstallAsync` hook would throw), leaving the prior successful install completely untouched; a call whose pins differ
installs the new files beside the old ones and switches to them, runs the install hook, reports an `Info` diagnostic,
and after any failure (checksum mismatch, offline, hook failure, pointer failure, cancellation, a reused bundle name)
leaves the old bundle active; a bundle published but not yet activated is adopted without downloading; a pinned install
is never upgraded; a writer whose lock stays busy reports `IoFailure` with a clear message and downloads nothing, and
two instances installing the same model download it once; cancellation mid-download throws `OperationCanceledException`
and installs nothing (leaving no staging files behind); disposing the downloader while a download using a
caller-supplied client is in flight does not fail that download (a downloader-owned client is released by dispose and
gives no such guarantee; hosts cancel and await outstanding downloads first); a credentialed mirror combined with a
caller-supplied client is rejected at construction, while a credentialed loopback mirror with the downloader's own
client sends the mirror's `Authorization` header and installs the model; two concurrent download requests for different
model ids both complete successfully having genuinely run concurrently; two concurrent download requests for the same,
not-yet-installed model id serialize (the second never reaches the client until the first completes), with the second
then observing the already-installed fast path once it acquires the lock in turn; the `ISpeechModel`-aware overload
invokes `InstallAsync` on the verified staged files before `current/` exists; a zip-archive model's `current/` directory
ends up containing the archive's extracted entry rather than the archive itself, whether reached through the downloader
directly or through `SpeechModelCatalog.DownloadAsync`; and an `InstallAsync` failure of a listed or unlisted exception
type on a fresh (not-yet-installed) model reports `Failed` with `Error` populated and installs nothing; an install-hook
delegate that throws `InvalidDataException` reports `Failed`, one that throws `IOException` reports `IoFailure`, and
caller cancellation inside the hook propagates, each installing nothing; a multi-file descriptor reports each file's own
`FileIndex` and the shared `FileCount`. With no mirror configured, `ResolveEffectiveUri` returns a file's own declared
`Uri` unchanged (including across trailing-slash and URL-unsafe-character variations in the no-mirror case, where those
values are simply never consulted) and `DownloadAsync` forwards the original URI unchanged to the download client; with
a mirror configured, `ResolveEffectiveUri` resolves exactly one separating slash regardless of `BaseUri`'s own trailing
slash, preserves every subdirectory segment of a multi-segment `RelativeInstallPath`, and percent-escapes URL-unsafe
characters in both `modelId` and path segments, and `DownloadAsync` forwards the resolved effective URI to the download
client (`IModelDownloadClient` has no authentication parameter, so the mirror's own credential, if any, is never
forwarded through this seam - see `speech-model-downloader-options.md`). Each new failure classification path is
exercised and reports its documented, distinct outcome: `HttpRequestException` with a `StatusCode` reports `HttpError`;
`HttpRequestException` wrapping an `AuthenticationException` or a `SocketException` reports `NetworkBlocked`; a
`TaskCanceledException` not caused by the caller's own token reports `NetworkBlocked` only when thrown by the concrete
`HttpModelDownloadClient` with an `InnerException` of `TimeoutException` (the documented `HttpClient.Timeout` signal) -
the same-shaped exception from a host-injected `IModelDownloadClient`, or from `HttpModelDownloadClient` without that
inner-exception marker (for example a caller-supplied `HttpClient` whose own handler cancels for an unrelated reason),
reports the generic `Failed` fallback instead; `IOException` and `UnauthorizedAccessException` both report `IoFailure`;
and an unmatched exception type still reports `Failed` - while a genuinely caller-canceled token still propagates as
`OperationCanceledException` completely unchanged, never reclassified as `NetworkBlocked`.

#### Test Scenarios

##### Download: Valid Payload Installs Model and Reports Progress

**Test**: `SpeechModelDownloader_DownloadAsync_ValidPayload_InstallsModelAndReportsProgress`

**Scenario**: A payload served in small chunks is downloaded, its checksum verifies, the model installs, and progress
reports are monotonically increasing.

##### Download: Checksum Mismatch Reports Mismatch, Populates Error, and Installs Nothing

**Test**: `SpeechModelDownloader_DownloadAsync_ChecksumMismatch_ReportsChecksumMismatchAndInstallsNothing`

**Scenario**: The client serves bytes that do not match the declared checksum; the outcome is `ChecksumMismatch`,
`Error` names the model and file, and the model is not installed.

##### Download: Already Installed Returns Installed Without Fetching or Staging

**Test**: `SpeechModelDownloader_DownloadAsync_AlreadyInstalled_ReturnsInstalledWithoutFetchingOrStaging`

**Scenario**: A model is installed once, then a second downloader with a client that must never be called is asked to
download it; the outcome is `Installed`, the client is not invoked, an `Info` diagnostic is reported, and no `.tmp`
staging directory is created.

##### Download: Already Installed Cleans Up Leftover Staging Directory

**Test**: `SpeechModelDownloader_DownloadAsync_AlreadyInstalledWithLeftoverStaging_CleansUpLeftover`

**Scenario**: A model is installed and a leftover staging directory exists; a second call returns `Installed` and
removes the leftover.

##### Download: Second Call With Unchanged Pins Takes the Fast Path

**Test**: `SpeechModelDownloader_DownloadAsync_InstalledAndPinsUnchanged_StillNoOp`

**Scenario**: A second call with an equal descriptor and a client that must never be invoked returns `Installed`,
and the first install's bytes are unchanged. (A second call whose pins *differ* is an upgrade; see below.)

##### Download: Canceled Mid-Download Throws and Installs Nothing

**Test**: `SpeechModelDownloader_DownloadAsync_CanceledMidDownload_ThrowsAndInstallsNothing`

**Scenario**: The client cancels the caller's token after two chunks; `OperationCanceledException` propagates,
the model is not installed, and no files remain under the store root except the writer's empty `.lock` file.

##### Download: Two Concurrent Requests For Different Models Run Concurrently

**Test**: `SpeechModelDownloader_DownloadAsync_TwoConcurrentRequestsForDifferentModels_RunConcurrently`

##### Download: Two Concurrent Requests For The Same Model Id Are Serialized

**Test**: `SpeechModelDownloader_DownloadAsync_TwoConcurrentRequestsForSameModelId_AreSerialized`

##### Download: Canceled While Queued Never Reaches the Client

**Test**: `SpeechModelDownloader_DownloadAsync_CanceledWhileQueued_ThrowsWithoutReachingClient`

##### Download: After Dispose Throws ObjectDisposedException

**Test**: `SpeechModelDownloader_DownloadAsync_AfterDispose_ThrowsObjectDisposed`

**Scenario**: After disposing twice (idempotent), the string, delegate-hook and `ISpeechModel` overloads of
`DownloadAsync` all throw `ObjectDisposedException`.

##### Download: Disposed While In Flight Still Completes

**Test**: `SpeechModelDownloader_DownloadAsync_DisposedWhileInFlight_StillCompletes`

**Scenario**: The downloader (using a caller-supplied client) is disposed while a download is held open in the
client; once released, the download still reports `Installed` (the lock release swallows the
`ObjectDisposedException`).

##### Download: Null Descriptor or Model Throws ArgumentNullException

**Test**: `SpeechModelDownloader_DownloadAsync_NullDescriptorOrModel_ThrowsArgumentNullException`

**Scenario**: Each of the string, delegate-hook and `ISpeechModel` overloads is called with a null descriptor
or model and throws `ArgumentNullException`; nothing is installed.

##### Download: Invalid Model Id Throws ArgumentException

**Test**: `SpeechModelDownloader_DownloadAsync_InvalidModelId_ThrowsArgumentException`

**Scenario**: Each overload is called with a null, empty or dot-segment model id and throws `ArgumentException`
before any download is attempted.

##### Download: Install-Hook Delegate Overload Runs the Hook Before the Swap

**Test**: `SpeechModelDownloader_DownloadAsync_WithInstallHookDelegate_RunsHookBeforeSwapAndInstallsItsOutput`

**Scenario**: A caller-supplied install hook runs on the verified staging directory before the model is
installed, and the content it leaves behind is what gets installed.

##### Download: Throwing Install-Hook Delegate Reports Failure and Installs Nothing

**Test**: `SpeechModelDownloader_DownloadAsync_WithThrowingInstallHookDelegate_ReportsFailureAndInstallsNothing`

##### Download: Install-Hook IOException Reports IoFailure

**Test**: `SpeechModelDownloader_DownloadAsync_InstallHookThrowsIOException_ReportsIoFailure`

**Scenario**: An install hook throws `IOException`; the outcome is `IoFailure` and nothing is installed.

##### Download: Install-Hook Cancellation Propagates and Installs Nothing

**Test**: `SpeechModelDownloader_DownloadAsync_InstallHookCanceled_ThrowsAndInstallsNothing`

##### Download: Multiple Files Report FileIndex and FileCount

**Test**: `SpeechModelDownloader_DownloadAsync_MultipleFiles_ReportsFileIndexAndFileCount`

##### Download: Foreign Path Separator in RelativeInstallPath Stages Under a Nested Subdirectory

**Arrange**: A descriptor whose `RelativeInstallPath` uses the other platform's directory separator.

**Expected**: The file is staged under the corresponding nested subdirectory and installs normally.

**Test**: `SpeechModelDownloader_DownloadAsync_RelativeInstallPathWithForeignSeparator_StagesUnderNestedSubdirectory`

##### Download: Model-Aware Overload Invokes InstallAsync Before CompleteInstall

**Test**: `SpeechModelDownloader_DownloadAsync_WithModel_InvokesInstallAsyncBeforeCompleteInstall`

##### Download: Zip-Archive Model's Current Directory Contains Extracted Files, Not the Archive

**Test**: `SpeechModelDownloader_DownloadAsync_WithZipArchiveModel_CurrentContainsExtractedFilesNotTheArchive`

##### Download: Model-Aware Overload's InstallAsync Failure Reports Failed for an Unlisted Exception Type

**Test**: `SpeechModelDownloader_DownloadAsync_WithModel_InstallAsyncThrowsUnlistedExceptionType_ReportsFailed`

##### Download: Model-Aware Overload's Second Call With Unchanged Pins Takes Fast Path and Never Invokes InstallAsync

**Test**:
`SpeechModelDownloader_DownloadAsync_WithModel_SecondCallWithUnchangedPins_TakesFastPathAndNeverInvokesInstallHook`

##### Catalog: Zip-Archive Model Installs Extracted Content and Reports Downloaded

**Test**: `SpeechModelCatalog_DownloadAsync_ZipArchiveModel_InstallsExtractedContentAndReportsDownloaded`

##### ResolveEffectiveUri: No Mirror Returns Original Uri Unchanged

**Test**: `SpeechModelDownloader_ResolveEffectiveUri_NoMirror_ReturnsOriginalUriUnchanged`

##### ResolveEffectiveUri: Trailing Slash Variations Resolve Identically

**Test**: `SpeechModelDownloader_ResolveEffectiveUri_TrailingSlashVariations_ResolveIdentically`

##### ResolveEffectiveUri: Subdirectory Relative Path Preserves All Segments

**Test**: `SpeechModelDownloader_ResolveEffectiveUri_SubdirectoryRelativePath_PreservesAllSegments`

##### ResolveEffectiveUri: Model Id With Unsafe Characters Is Escaped

**Test**: `SpeechModelDownloader_ResolveEffectiveUri_ModelIdWithUnsafeCharacters_IsEscaped`

##### ResolveEffectiveUri: Path Segment With Unsafe Characters Is Escaped Per Segment

**Test**: `SpeechModelDownloader_ResolveEffectiveUri_PathSegmentWithUnsafeCharacters_IsEscapedPerSegment`

##### Download: No Mirror Configured Forwards Original URI Unchanged

**Test**: `SpeechModelDownloader_DownloadAsync_NoMirrorConfigured_ForwardsOriginalUriUnchanged`

##### Download: Mirror Configured Forwards Effective URI

**Test**: `SpeechModelDownloader_DownloadAsync_MirrorConfigured_ForwardsEffectiveUri`

##### Constructor: Credentialed Mirror With Caller-Supplied Client Throws ArgumentException

**Test**: `SpeechModelDownloader_Constructor_CredentialedMirrorWithCallerSuppliedClient_ThrowsArgumentException`

##### Download: Credentialed Loopback Mirror With Owned Client Sends Authorization and Installs

**Test**: `SpeechModelDownloader_DownloadAsync_CredentialedLoopbackMirrorWithOwnedClient_SendsAuthorizationAndInstalls`

**Scenario**: A bearer-token mirror whose base location is a loopback WireMock.Net server is configured with no
caller-supplied client, so the downloader creates and owns its HTTP client. The server serves the payload at the
mirror-relative path; the model installs and the single recorded request carries the bearer `Authorization`
header. This is the end-to-end evidence that the supported credentialed-mirror form actually authenticates.

##### Download: HttpRequestException With Status Code Reports HttpError

**Test**: `SpeechModelDownloader_DownloadAsync_HttpRequestExceptionWithStatusCode_ReportsHttpError`

**Scenario**: The client throws an `HttpRequestException` carrying a status code; the outcome is `HttpError`, and
an `Error` diagnostic naming the model id is reported.

##### Download: HttpRequestException Wrapping AuthenticationException Reports NetworkBlocked

**Test**:
`SpeechModelDownloader_DownloadAsync_HttpRequestExceptionWrappingAuthenticationException_ReportsNetworkBlocked`

**Scenario**: The client throws an `HttpRequestException` wrapping an `AuthenticationException`; the outcome is
`NetworkBlocked` and nothing is installed.

##### Download: HttpRequestException Wrapping SocketException Reports NetworkBlocked

**Test**: `SpeechModelDownloader_DownloadAsync_HttpRequestExceptionWrappingSocketException_ReportsNetworkBlocked`

**Scenario**: The client throws an `HttpRequestException` wrapping a `SocketException`; the outcome is
`NetworkBlocked` and nothing is installed.

##### Download: TaskCanceledException From Injected Client Reports Failed

**Test**: `SpeechModelDownloader_DownloadAsync_TaskCanceledExceptionFromInjectedClient_ReportsFailed`

##### Download: HttpModelDownloadClient Internal Timeout Reports NetworkBlocked

**Test**: `SpeechModelDownloader_DownloadAsync_HttpModelDownloadClientInternalTimeout_ReportsNetworkBlocked`

**Scenario**: The concrete `HttpModelDownloadClient` hits its own internal request timeout while the caller's
token is not canceled; the outcome is `NetworkBlocked` and nothing is installed.

##### Download: HttpModelDownloadClient Non-Timeout Cancellation Reports Failed

**Test**: `SpeechModelDownloader_DownloadAsync_HttpModelDownloadClientNonTimeoutCancellation_ReportsFailed`

##### Download: IOException Reports IoFailure

**Test**: `SpeechModelDownloader_DownloadAsync_IoException_ReportsIoFailure`

**Scenario**: The client throws `IOException`; the outcome is `IoFailure` with the exception in `Error`, and nothing
is installed.

##### Download: UnauthorizedAccessException Reports IoFailure

**Test**: `SpeechModelDownloader_DownloadAsync_UnauthorizedAccessException_ReportsIoFailure`

**Scenario**: The client throws `UnauthorizedAccessException`; the outcome is `IoFailure` with the exception in
`Error`, and nothing is installed.

##### Download: Staging Creation Failure Reports IoFailure

**Test**: `SpeechModelDownloader_DownloadAsync_StagingCreationFails_ReportsIoFailure`

**Scenario**: A file occupies the model's `.tmp` path so the staging directory cannot be created; the outcome is
`IoFailure`, an `Error` diagnostic is reported, and the download client is never invoked.

##### Download: Unmatched Exception Type Reports Failed

**Test**: `SpeechModelDownloader_DownloadAsync_UnmatchedExceptionType_ReportsFailed`

##### Bundle: Valid Bundle Installs Vendor Files And Licenses

**Test**: `SpeechModelDownloader_DownloadAsync_ValidBundle_InstallsVendorFilesAndLicenses`

A synthetic bundle zip (from `Fakes/ModelBundleTestZips.cs`) served by the fake client and installed through the
internal install-hook overload with `SpeechModelBundle.InstallAsync` leaves exactly the two vendor files and the
four files of `licenses/test-model-v1.0-int8-b1/` in `current/`, with no zip.

##### Bundle: Tampered Zip Reports ChecksumMismatch

**Test**: `SpeechModelDownloader_DownloadAsync_BundleZipChecksumMismatch_ReportsChecksumMismatch`

A zip with one changed byte fails its pin: the outcome is `ChecksumMismatch` and the install hook never runs.

##### Bundle: Extraction Failure Installs Nothing And Keeps Earlier Content

**Test**: `SpeechModelDownloader_DownloadAsync_BundleExtractionFails_LeavesNothingInstalledAndKeepsPriorInstall`

A correctly pinned zip holding a tampered vendor file reports `Failed` with `InvalidDataException`; for a fresh
model nothing is installed and no `bundles/` folder or staging is left behind; for an install whose recorded pins
differ, the earlier bundle is still active and holds exactly the earlier file.

##### Bundle: Mirror Path Is Model Id And Zip Name

**Test**: `SpeechModelDownloader_ResolveEffectiveUri_Bundle_UsesModelIdAndZipName`

A bundle's download file resolves to `{mirror}/{model-id}/{bundle}.zip`.

##### Resume: Interrupted Transfer Resumes From The Partial File On Retry

**Test**: `SpeechModelDownloader_DownloadAsync_InterruptedTransfer_ResumesFromPartialOnRetry`

With a real `HttpModelDownloadClient` over the in-memory `FakeRangeHttpMessageHandler`, a first response that drops
after 100 bytes leaves a 100-byte `.partial/{sha256}.part`; the retry sends `Range: bytes=100-`, reports exactly
one `Info` diagnostic naming the file and the 100-byte offset, installs the exact file, and removes `.partial/`.

##### Resume: Canceled Transfer Keeps The Partial File

**Test**: `SpeechModelDownloader_DownloadAsync_CanceledMidTransfer_KeepsPartial`

A response body that cancels the caller's token after 50 bytes propagates `OperationCanceledException` and leaves a
50-byte partial file.

##### Resume: Server Ignoring Range Restarts And Installs

**Test**: `SpeechModelDownloader_DownloadAsync_ServerIgnoresRange_RestartsAndInstalls`

With a 120-byte partial file present and a server that ignores `Range`, the single request carries
`Range: bytes=120-`, the full `200` body replaces the partial bytes, and the model installs intact.

##### Resume: Partial File Failing Its Checksum Is Discarded

**Test**: `SpeechModelDownloader_DownloadAsync_ResumedFileFailsChecksum_DiscardsPartial`

A partial file of wrong bytes is resumed, the completed file fails verification (`ChecksumMismatch`) and the
partial file is gone; the next call downloads the whole file without `Range` and installs.

##### Resume: Partial File For Another Checksum Is Not Resumed

**Test**: `SpeechModelDownloader_DownloadAsync_PartialFileForOtherChecksum_IsNotResumed`

A 120-byte partial file named for a different checksum (an older pin) is present; the download sends a single
request without `Range`, reports no `Info` resume diagnostic, and installs the exact file.

##### Resume: Successful Install Removes Partials

**Test**: `SpeechModelDownloader_DownloadAsync_SuccessfulInstall_RemovesPartials`

A stale partial file of another pin is removed together with `.partial/` once the model installs.

##### Resume: Host-Supplied Client Creates No Partials

**Test**: `SpeechModelDownloader_DownloadAsync_HostSuppliedClient_CreatesNoPartials`

A failing host-supplied `IModelDownloadClient` reports `IoFailure` and no `.partial/` directory is created.

##### Upgrade: Outdated Install Is Upgraded Side By Side Without Force

**Test**: `SpeechModelDownloader_DownloadAsync_InstalledButOutdated_UpgradesWithoutForceAndKeepsOldBundle`

A first version is installed; a descriptor pinning a different checksum at the same path makes the client be called
once, the new bytes become active, the old bundle keeps its old bytes as the previous bundle, and the install is no
longer outdated.

##### Upgrade: A 0.3.x Bundle b1 Install Upgrades to b2 Beside It

**Test**: `SpeechModelDownloader_DownloadAsync_LegacyCurrentB1_UpgradesToB2SideBySideLegacyUntouched`

A hand-built legacy install (a `current/` folder with `licenses/...-b1` and a manifest without pins) is detected as
outdated against a b2 bundle; a plain download installs b2 into `bundles/...-b2`, the installed bundle names become
`b2`, the legacy folder and manifest are byte-identical afterwards, and the legacy install is recorded as previous.

##### Upgrade: Diagnostics and the Install Hook

**Tests**: `SpeechModelDownloader_DownloadAsync_OutdatedUpgrade_ReportsInfoDiagnostic`,
`SpeechModelDownloader_DownloadAsync_OutdatedUpgradeRunsInstallHook`

##### Upgrade Failures Keep the Old Bundle Active

**Tests**: `SpeechModelDownloader_DownloadAsync_OutdatedUpgradeChecksumMismatch_KeepsOldActive`,
`SpeechModelDownloader_DownloadAsync_OutdatedUpgradeOffline_ReportsNetworkBlockedAndKeepsOldActive`,
`SpeechModelDownloader_DownloadAsync_OutdatedUpgradeInstallHookFails_KeepsOldBundleAndManifest`,
`SpeechModelDownloader_DownloadAsync_OutdatedUpgradeCanceled_ThrowsAndKeepsOldActive`,
`SpeechModelDownloader_DownloadAsync_PointerFlipFails_OldInstallStillActiveAndReportsIoFailure`,
`SpeechModelDownloader_DownloadAsync_BundleNameReusedWithDifferentPins_FailsAndKeepsInstalled`

Each failure (a tampered download, a blocked network, a failing install step, a cancellation, a pointer that cannot be
replaced, a published bundle name reused for different bytes) is reported or propagated as documented, and the old
bundle is still installed, active, readable and (except for the reused-name case) still outdated, with no bundle folder
for the new pins and no staging directory left behind.

##### Crash Recovery: A Committed But Inactive Bundle Is Adopted

**Tests**: `SpeechModelDownloader_DownloadAsync_BundleCommittedButNotActivated_AdoptsWithoutDownloading`,
`SpeechModelDownloader_DownloadAsync_StagingLeftBehind_IsSweptAndInstallSucceeds`

The first simulates a crash after the bundle was moved into place and before the pointer flipped (the old bundle is
still active); a downloader whose client throws if called then makes the new bundle active without downloading, with
the old bundle recorded as previous. The second shows an abandoned staging directory is swept by the next install.

##### Pinning: A Pinned Install Is Never Upgraded

**Test**: `SpeechModelDownloader_DownloadAsync_WhilePinned_IsNoOpAndKeepsPinnedBundle`

##### Variants: A Forced Variant Installs Beside the Plain Install

**Test**: `SpeechModelDownloader_DownloadAsync_VariantWithForceNewBundle_InstallsSideBySide`

Without force a variant request over a current install is a no-op; with force the variant installs as a second bundle,
becomes active and records the plain bundle as previous (the mechanism the reference-voice emotions upgrade uses).

##### Locking: Busy Lock Reports IoFailure; Two Instances Download Once

**Tests**: `SpeechModelDownloader_DownloadAsync_LockHeldByOtherStore_ReturnsIoFailureWithClearMessage`,
`SpeechModelDownloader_DownloadAsync_TwoStoreInstancesSameModel_SecondWaitsThenFindsInstalled`

With another store instance holding the model's lock and a short wait, the call returns `IoFailure` carrying a
`SpeechModelStoreException` that names another process, the client is never called and the model is not installed. Two
`DownloadAsync` calls on two independent downloader instances over independent stores installing the same model
concurrently both report `Installed` and the clients together are called once.

##### Locked Pointer Reports IoFailure

**Test**: `SpeechModelDownloader_DownloadAsync_PointerPersistentlyLocked_ReturnsIoFailureWithoutDownloading`

A model is installed, its `active-bundle.json` is then held open exclusively and a downloader over a store with no
read retries is asked to download it again: the result is `IoFailure` carrying the store's
`SpeechModelStoreException` (not an escaping exception, and not "not installed"), and the client is never called.
