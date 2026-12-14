### SpeechModelStore

#### Verification Approach

Verified through direct unit tests in `SpeechModelStoreTests.cs` using a unique scratch directory per test. These tests
prove root resolution, the side-by-side install (a complete bundle folder published beside the previous one and
activated by an atomic pointer replacement) on first install and upgrade, including every crash and failure point
(staging left behind, bundle published but not activated, pointer write failing), in-place resolution of 0.3.x
`current/` installs and their migration, the validation of a damaged or hostile pointer, install-state honesty
(including manifest-missing, malformed, schema-invalid, field-less, and unreadable manifests), the power-loss recovery
order (previous bundle, legacy install, newest complete bundle) with its pointer repair, stale-install detection
(recorded pins,
the legacy bundle probe, pinned bundles), retention and best-effort pruning that skips bundles in use, the internal
rollback primitive, leftover cleanup, uninstall success/no-op/failure paths, the cross-process writer lock as seen by
the store, and model-id validation. Nothing is mocked: every test uses the real file system under a scratch directory,
with no network access. Two independent `SpeechModelStore` instances over one root stand in for two processes. Failure
paths that depend on Windows file-locking or ACL semantics run only on Windows and are linked in the requirements with
the `windows@` source filter; the in-use pruning test and the lock contention tests rely on the exclusive-open behavior
both Windows (sharing modes) and .NET on Unix (`flock`) provide and run on every platform.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- Each test constructs a `SpeechModelStore` rooted at a unique
  `Path.Combine(Path.GetTempPath(), "DemaConsulting.Speech.Tests", Guid.NewGuid())` directory,
  deleted on test disposal

#### Acceptance Criteria

Tests pass when root resolution honors both the default and the override, `IsInstalled` never throws and is honest about
manifest/bundle state (including after a failed uninstall), a new bundle is published complete and activated by one
atomic pointer replacement without ever exposing partial, missing or stale content (a concurrent reader sees exactly the
old or the new active bundle on every observation), a failure or crash at any step keeps the previous bundle active, a
damaged pointer is ignored without throwing, a 0.3.x install is resolved in place without any write and left
byte-identical by an upgrade, outdated detection follows the recorded pins, retention keeps exactly the active and
previous bundles and skips one it finds in use (best effort), the operation id and staging directory are validated,
leftover `.tmp/*` directories are cleaned up, model ids are validated before the file system is touched, and uninstall
removes an installed model (every bundle) while being a no-op for one that was never installed. Windows-only scenarios
are skipped, not passed, on other platforms.

#### Test Scenarios

##### Construction: No Options Resolves Under LocalApplicationData

**Test**: `SpeechModelStore_Constructor_NoOptions_ResolvesUnderLocalApplicationData`

##### Construction: Root Path Override Used Verbatim

**Test**: `SpeechModelStore_Constructor_RootPathOverride_UsesOverrideVerbatim`

##### Install State: No Install Reports Not Installed

**Test**: `SpeechModelStore_IsInstalled_NoInstall_ReturnsFalse`

##### Install State: Current Without Manifest Reports Not Installed

**Test**: `SpeechModelStore_IsInstalled_CurrentWithoutManifest_ReturnsFalse`

##### Install: First Install Publishes a Complete Bundle and Activates It

**Test**: `SpeechModelStore_CompleteInstall_FirstInstall_CreatesCurrentAndManifest`

##### Upgrade: Second Install Activates the New Bundle and Keeps the Previous One

**Test**: `SpeechModelStore_CompleteInstall_SecondInstall_ActivatesNewContentAndKeepsPrevious`

The new content is active, the first bundle is retained as the previous bundle with its content intact, and no
`current.replaced-*` directory exists.

##### Staging: Existing Current is Untouched Until the Swap

**Test**: `SpeechModelStore_BeginStaging_ExistingCurrent_LeavesInstalledContentUntouched`

##### Cleanup: Leftover Tmp Directory is Removed

**Test**: `SpeechModelStore_CleanUpLeftovers_LeftoverTmpDirectory_IsRemoved`

##### Uninstall: Installed Model Removes Current and Manifest

**Test**: `SpeechModelStore_Uninstall_InstalledModel_RemovesCurrentAndManifest`

##### UninstallAsync and CleanUpLeftoversAsync

**Tests**: `SpeechModelStore_UninstallAsync_InstalledModel_RemovesCurrentAndManifest`,
`SpeechModelStore_UninstallAsync_InvalidIdAndCanceledToken_AreRejected`,
`SpeechModelStore_CleanUpLeftoversAsync_LeftoverTmpDirectory_IsRemoved`

##### Uninstall: Not Installed Does Not Throw

**Test**: `SpeechModelStore_Uninstall_NotInstalled_DoesNotThrow`

##### Uninstall: Open File Handle Throws SpeechModelStoreException (Windows only)

**Test**: `SpeechModelStore_Uninstall_OpenFileHandleInCurrent_ThrowsSpeechModelStoreException`

After the exception the model must read as not installed (the manifest is removed before `current/`).
This scenario opens a file handle inside `current/` with `FileShare.Read` (which omits
`FileShare.Delete`), so that deleting the directory fails, and asserts the documented exception.
It is Windows-specific (POSIX allows deleting an open file) and calls `Assert.Skip(...)` when not
running on Windows, so CI
on other platforms records the scenario as skipped rather than failing.

##### Uninstall: Manifest Delete Failure Throws SpeechModelStoreException (Windows only)

**Test**: `SpeechModelStore_Uninstall_ManifestDeleteFails_ThrowsSpeechModelStoreException`

This scenario builds a legacy install, marks its install manifest read-only so deleting it fails, and asserts the
documented exception; it is skipped on non-Windows platforms.

##### Uninstall: Manifest Delete Failure Leaves the Model Installed (Windows only)

**Test**: `SpeechModelStore_Uninstall_ManifestDeleteFails_LeavesModelInstalled`

A read-only legacy manifest makes the delete fail before anything is removed; `IsInstalled` stays `true` and
the content in `current/` is intact.

##### UninstallAsync: Failure Is Reported Through the Task (Windows only)

**Test**: `SpeechModelStore_UninstallAsync_OpenFileHandleInCurrent_FaultsWithSpeechModelStoreException`

##### Uninstall: Live Staging Is Left Alone

**Test**: `SpeechModelStore_Uninstall_LiveStagingDirectory_IsLeftAlone`

##### Uninstall: Replaced Directories Are Removed

**Test**: `SpeechModelStore_Uninstall_ReplacedDirectories_AreRemoved`

##### Uninstall: Invalid Model Id Throws ArgumentException

**Test**: `SpeechModelStore_Uninstall_InvalidModelId_ThrowsArgumentException`

##### Install State: Malformed Manifest Reports Not Installed

**Test**: `SpeechModelStore_IsInstalled_ManifestIsMalformedJson_ReturnsFalse`

##### Install State: Field-less Manifest Reports Not Installed

**Test**: `SpeechModelStore_IsInstalled_ManifestIsEmptyJsonObject_ReturnsFalse`

##### Install State: Unreadable Manifest Reports Not Installed (Windows only)

**Test**: `SpeechModelStore_IsInstalled_ManifestReadAccessDenied_ReturnsFalse`

This scenario denies the current user read access to a valid manifest through an ACL rule and
asserts `IsInstalled` returns `false` without throwing; it is skipped on non-Windows platforms.

##### Failure: A Failed Publish Keeps the Previous Bundle Active

**Test**: `SpeechModelStore_CompleteInstall_MoveFails_KeepsPreviousBundleActive`

A staging directory that does not exist makes the publishing step fail. The test asserts the exception propagates, the
model still reads as installed, the same bundle is still the active one and its payload is unchanged.

##### Failure: A Failed Second Install Leaves the Previous Manifest Unchanged

**Test**: `SpeechModelStore_CompleteInstall_SecondInstallFails_LeavesPreviousManifestUnchanged`

##### Upgrade: A Second Install Writes Its Own Bundle Manifest

**Test**: `SpeechModelStore_CompleteInstall_SecondInstall_WritesNewBundleManifest`

##### Model Id Validation: Dot Segments and Null Are Rejected

**Test**: `SpeechModelStore_GetModelDirectory_DotSegmentModelId_ThrowsArgumentException`

**Test**: `SpeechModelStore_GetModelDirectory_NullModelId_ThrowsArgumentNullException`

##### Model Id Validation: Invalid Character Is Rejected Without Touching the File System

**Test**: `SpeechModelStore_GetModelDirectory_InvalidCharacterModelId_ThrowsAndCreatesNothing`

A model id containing a NUL character is rejected by `GetModelDirectory`, `BeginStaging` and `Uninstall`,
and the scratch root stays empty.

##### Failure: A Pointer That Cannot Be Replaced Keeps the Previous Bundle Active

**Test**: `SpeechModelStore_CompleteInstall_PointerWriteFails_ThrowsAndKeepsPreviousActive`

A legacy install is active and a directory occupies the pointer path, so the pointer replacement fails after the new
bundle was published. The install throws `SpeechModelStoreException`, the legacy install is still the active one and
usable, no temporary pointer file is left behind, and the published bundle is complete but inactive.

##### Install: Unsafe Operation Id or Foreign Staging Directory Is Rejected

**Test**: `SpeechModelStore_CompleteInstall_UnsafeOperationIdOrForeignStaging_ThrowsArgumentException`

Path-traversal operation ids and a staging directory outside the store are rejected with `ArgumentException`
and the installed content is unchanged.

##### Install: Another Operation's Staging Directory Is Rejected

**Test**: `SpeechModelStore_CompleteInstall_OtherOperationStaging_ThrowsArgumentExceptionAndTouchesNothing`

**Test**: `SpeechModelStore_CompleteInstall_NestedStagingDescendant_ThrowsArgumentException`

With two operations in progress for the same model, completing operation A with operation B's staging directory
(or with a directory nested inside A's own staging directory) throws `ArgumentException` for `stagingDirectory`;
both staging directories and the installed content are unchanged.

##### Staging: Concurrent Begin Creates Unique Empty Directories

**Test**: `SpeechModelStore_BeginStaging_ConcurrentCalls_CreateUniqueEmptyDirectories`

Sixteen parallel calls each create a distinct, empty staging directory under `.tmp`. The bounded retry for a
racing empty-`.tmp` cleanup is exercised by this contention but cannot be forced deterministically.

##### Staging: Abandon Deletes Staging and Keeps Current

**Test**: `SpeechModelStore_AbandonStaging_StagingDirectory_IsDeletedAndCurrentKept`

##### Cleanup: Locked Leftover Does Not Throw (Windows only)

**Test**: `SpeechModelStore_CleanUpLeftovers_LockedLeftoverDirectory_DoesNotThrow`

##### Construction: Whitespace, Null, or Empty Root Override Uses the Default

**Test**: `SpeechModelStore_Constructor_WhitespaceRootPathOverride_UsesDefaultRoot`

**Test**: `SpeechModelStore_Constructor_NullOrEmptyRootPathOverride_UsesDefaultRoot`

**Test**: `SpeechModelStore_Constructor_PaddedRootPathOverride_UsesOverrideVerbatim` (boundary: not whitespace-only)

##### Empty .tmp Cleanup After Install

**Test**: `SpeechModelStore_CompleteInstall_RemovesEmptyStagingRoot`

**Test**: `SpeechModelStore_CompleteInstall_OtherOperationStaging_KeepsStagingRoot`

These scenarios install a model and assert that the empty `.tmp` folder is gone, and that it is kept
while another operation's staging directory is still present.

##### Existing Install Stays Untouched During Staging; Replaced Directories Are Cleaned Up

**Test**: `SpeechModelStore_BeginInstall_ExistingInstall_LeavesCurrentUntouchedDuringStaging`

**Test**: `SpeechModelStore_CleanUpLeftovers_ReplacedDirectory_IsRemovedAndCurrentKept`

The first scenario stages while a model is installed and asserts `current/` is untouched; the second
leaves a `current.replaced-*` directory behind and asserts cleanup removes it while keeping `current/`.

##### CleanUpLeftoversAsync: Canceled Token Is Honored

**Test**: `SpeechModelStore_CleanUpLeftoversAsync_CanceledToken_ThrowsWithoutDeleting`

A canceled token throws `OperationCanceledException` before the cleanup starts and the leftover
staging directory is left in place.

##### Partial Directory: Location, Kept By Cleanup, Removed By Uninstall

**Test**: `SpeechModelStore_GetPartialDirectory_ReturnsPartialUnderModelDirectory`

**Test**: `SpeechModelStore_CleanUpLeftovers_KeepsPartials`

**Test**: `SpeechModelStore_Uninstall_RemovesPartials`

**Test**: `SpeechModelStore_DeletePartialDirectory_RemovesPartialsAndToleratesAbsence`

The partial directory is `.partial` directly under the model directory and is not created by the query; leftover
cleanup removes a staging directory but keeps a partial file; uninstall removes `.partial/`; deleting it twice
does not throw.

##### Pointer: Atomic Flip Under a Concurrent Reader

**Test**: `SpeechModelStore_ActivateBundle_ConcurrentReader_NeverSeesPartialOrMissingPointer`

Two complete bundles are installed; one task flips the active bundle between them 300 times while another reads
`GetCurrentDirectory` and `IsInstalled` in a loop. Every observation must be installed and name exactly one of the two
bundle directories.

##### Pointer: Documented File Format

**Test**: `SpeechModelStore_ActivateBundle_WritesDocumentedPointerFormat`

##### Pointer: Damaged, Unknown or Hostile Pointers Are Ignored

**Test**: `SpeechModelStore_ResolveActive_TamperedOrUnknownPointer_FallsBackToLegacyOrNotInstalled`
(theory over malformed JSON, `null`, an unknown schema version, `../` and `bundles/../..` traversal, nested and
backslash segments, an absolute path, a missing bundle, a null or mistyped `active`)

For a model with no legacy install the answer is "not installed"; with a legacy install it is the legacy `current/`;
nothing throws and nothing outside the model folder is ever resolved.

**Test**: `SpeechModelStore_ResolveActive_PointerNamesBundleWithoutMarker_ReadsAsNotInstalled`

(With only that one bundle, whose marker is gone, nothing complete exists, so the model reads as not installed.)

##### Recovery: A Pointer Naming a Missing or Incomplete Bundle Falls Back to the Previous Bundle

**Test**: `SpeechModelStore_ResolveActive_PointerNamesMissingOrIncompleteBundle_FallsBackToPrevious` (theory: bundle
folder missing, as after a power loss that did not persist its rename; bundle folder present without its manifest)

After two installs the newest bundle is destroyed. The resolution names the older (previous) bundle, unpinned and
flagged for repair; `IsInstalled`, `GetCurrentDirectory`, `GetInstalledBundleNames` and `IsOutdated` (false for the
older bundle's pins, true for the newer's) all agree on it, and the pointer file is byte-identical afterwards (readers
write nothing).

##### Recovery: A Complete Legacy Install Comes Before the Newest Bundle

**Test**: `SpeechModelStore_ResolveActive_PointerBundlesUnusable_FallsBackToLegacyAheadOfNewestBundle`

With the pointer's active and previous bundles unusable, a complete legacy `current/` is resolved in place even though
a newer complete bundle exists, and the model folder is byte-identical afterwards.

##### Recovery: The Newest Complete Bundle Is the Last Resort

**Test**: `SpeechModelStore_ResolveActive_NoPointerPreviousOrLegacy_UsesNewestCompleteBundle` (theory: pointer naming a
missing bundle; no pointer at all)

Of four bundles (an old one, two with an equal newest install time, one still newer with a manifest of an unknown schema
version) the newest *valid* one wins, and the lowest folder name decides the tie.

##### Recovery: No Complete Bundle Means Not Installed

**Test**: `SpeechModelStore_ResolveActive_NoCompleteBundleAnywhere_ReadsAsNotInstalled`

A pointer naming a missing bundle, a previous bundle with no manifest and a bundle with a malformed manifest: the model
reads as not installed, `GetCurrentDirectory` is the legacy path, and `IsOutdated` and `GetInstalledBundleNames` give
the empty answers.

##### Recovery: Retention Keeps the Resolved Bundle

**Tests**: `SpeechModelStore_PruneBundles_FallbackBundle_IsKeptAndOthersPruned`,
`SpeechModelStore_CleanUpLeftovers_PointerNamesMissingBundle_RepairsPointerToResolvedBundle`

Pruning without a repair keeps the fallback bundle and removes the other complete bundles. A cleanup first rewrites the
pointer to name the resolved bundle (unpinned, no previous), then prunes everything else; the resolution is unchanged
and no longer needs repair.

##### Recovery: A Pin Is Preserved Until Its Bundle Is Lost

**Test**: `SpeechModelStore_CleanUpLeftovers_PinnedPointer_PinKeptWhileBundleCompleteAndNotCarriedToFallback`

A cleanup leaves a healthy pinned pointer byte-identical (the pin survives and the model is not outdated). When the
pinned bundle is lost, the fallback bundle is not pinned (the model reads as outdated) and the repaired pointer is
unpinned.

##### Recovery: Activating the Fallback Bundle Repairs the Pointer

**Test**: `SpeechModelStore_ActivateBundle_FallbackBundle_RewritesPointerAndBecomesPrevious`

A rollback finds no previous bundle while the pointer is stale. Activating the bundle the resolution fell back to
rewrites the pointer to name it, and the next install records it as the previous bundle.

##### Manifest Validation: A Malformed Manifest Is Incomplete

**Test**: `SpeechModelStore_ResolveActive_MalformedBundleManifest_IsIncompleteAndSkipped` (theory over not-JSON, `[]`,
`null`, `{}`, a missing, zero or wrong schema version, missing or null `bundles` or `files`, a null or mistyped bundle
or file entry, a missing, short or non-hexadecimal checksum, a null, empty, `..`, absolute, empty-segment, `.`,
backslash or drive-letter path, a negative total size, a default install time, a duplicate path and a bundle name
without its zip)

Each manifest, written beside an older valid bundle, makes its bundle read as incomplete: alone the model is not
installed, `InspectBundle` reports `Incomplete`, activating it throws, and the older valid bundle is resolved instead.

**Test**: `SpeechModelStore_ResolveActive_ValidBundleManifest_IsAccepted` (theory over a plain manifest, an upper-case
checksum, no files, a zero size, and a bundle name with its zip plus a nested path)

Each well-formed manifest is accepted as complete and the pointer naming it needs no repair.

##### Crash Safety: Staging Left Behind

**Tests**: `SpeechModelStore_CompleteInstall_StagingLeftBehind_FirstInstall_ReadsNotInstalledThenInstalls`,
`SpeechModelStore_CompleteInstall_StagingLeftBehind_ExistingActive_StaysActiveAndUsable`

##### Crash Safety: Bundle Published But Not Activated

**Tests**: `SpeechModelStore_CommitBundle_WithoutActivate_ActiveStillOldBundleAndNewMatchesPins`,
`SpeechModelStore_CommitBundle_FirstInstallWithoutActivate_ResolvesCompleteBundleUntilActivated`,
`SpeechModelStore_PruneBundles_NotInstalled_LeavesCommittedBundle`

Only the first two install steps run (the simulated crash). The old bundle is still active; the published bundle is
reported as matching the descriptor's pins (and as differing for other pins, and absent for another name), so the next
install can adopt it; a first-ever committed bundle is complete, so it reads as installed through the newest-complete
step of the recovery order (no pointer is written by the reader) and activating it writes the pointer;
pruning never removes the committed bundle of a model that has no other bundle.

##### Publishing: Duplicate, Reserved and Garbage Folders

**Tests**: `SpeechModelStore_CommitBundle_DuplicateFolderOrReservedName_Throws`,
`SpeechModelStore_CommitBundle_FolderWithoutMarkerOfSameName_IsReplaced`

##### Bundle Folder Naming

**Test**: `SpeechModelStore_GetBundleFolderName_BundlesNonBundlesAndVariants_FollowTheNamingRule`

One bundle zip names its folder, several give an order-independent `set-{16 hex}`, none gives `files-{16 hex}` that
changes with any pin, and a variant is appended; an invalid variant and a null list are rejected.

##### Migration: A 0.3.x Install Is Resolved In Place and Left Untouched

**Tests**: `SpeechModelStore_ResolveActive_LegacyCurrent_ResolvesWithoutWritingAnything`,
`SpeechModelStore_CompleteInstall_OverLegacy_LegacyUntouchedAndBecomesPrevious`

The first snapshots every entry (path, length, last write time and hash) of the model folder, calls every query a host
or the downloader makes, and asserts the snapshot is identical; the second installs a bundle over the legacy install
and asserts the legacy folder is byte-identical, the pointer names the new bundle and records `current` as previous.

##### Detection: Recorded Pins

**Tests**: `SpeechModelStore_IsOutdated_RecordedPins_DetectsChangedAddedAndRemovedFiles`,
`SpeechModelStore_IsOutdated_ChecksumCaseDiffers_IsNotOutdated`,
`SpeechModelStore_IsOutdated_NotInstalledOrBadArguments_ReturnsFalseOrThrows`,
`SpeechModelStore_IsOutdated_HandEditedManifestWithNulls_IsIncompleteAndNeverThrows`

(The last writes a manifest with null members: the bundle is incomplete, so the model reads as not installed, is not
outdated and has no bundle names, and nothing throws.)

##### Detection: Legacy Install Without Pins

**Test**: `SpeechModelStore_IsOutdated_LegacyInstall_UsesBundleLicenseProbe`

##### Installed Bundle Names

**Test**: `SpeechModelStore_GetInstalledBundleNames_RecordedBundles_AreSortedAndEmptyWhenNotInstalled`

##### Retention: Active and Previous Only

**Tests**: `SpeechModelStore_PruneBundles_KeepsActiveAndPreviousOnly`,
`SpeechModelStore_CompleteInstall_ThreeGenerations_RemovesLegacyOnlyAfterSecondUpgrade`,
`SpeechModelStore_PruneBundles_RetentionZero_KeepsOnlyActive`

##### Retention: A Bundle In Use Is Skipped, Then Removed After Release

**Test**: `SpeechModelStore_PruneBundles_FileInUse_SkipsCandidateThenDeletesAfterRelease`

A file of the oldest bundle is held open with `FileShare.Read`; the install that would prune it leaves every file and
its completeness marker in place; after the handle is released a cleanup removes it. The exclusive-open probe fails
against that handle on Windows and, through .NET's file locking, on Unix, so the scenario runs on every platform. The
probe is best effort and is not a guarantee: a program that holds no .NET-visible handle (or opens a file between the
probe and the delete) is not protected, which is acceptable because only bundles that readers never resolve are
candidates.

##### Retention: Marker-less Garbage Is Removed

**Test**: `SpeechModelStore_CleanUpLeftovers_BundleFolderWithoutMarker_IsRemoved`

##### Rollback (Internal)

**Tests**: `SpeechModelStore_RollBack_SwapsActiveAndPrevious_PinsAndOutdatedFalse`,
`SpeechModelStore_RollBack_NoCompletePrevious_Throws`

##### Uninstall: Every Bundle Is Removed

**Test**: `SpeechModelStore_Uninstall_RemovesAllBundlesLegacyAndPointer`

##### Uninstall: A Bundle In Use (Windows only)

**Tests**: `SpeechModelStore_Uninstall_BundleFileInUse_ReadsNotInstalledAndRepeatFinishes`,
`SpeechModelStore_Uninstall_SideBySideBundleFileInUse_ReadsNotInstalledAndRepeatFinishes` (a theory: the open file is in
the active bundle, then in the previous one of a side-by-side install)

The uninstall throws because a bundle file is open, yet the model already reads as not installed (every completeness
marker is removed before any folder, so no remaining bundle, in particular the older one, is resolved as a fallback);
repeating it after the handle is released removes the folders.

##### Uninstall: A Marker That Cannot Be Removed Leaves The Active Install Resolvable

**Test**: `SpeechModelStore_Uninstall_PreviousBundleMarkerLocked_KeepsActiveInstallResolvable`

The previous bundle's manifest is made undeletable (read-only file on Windows, read-only folder elsewhere; skipped for a
privileged Unix process). The uninstall throws before it removes anything that outranks that bundle, so the model still
resolves to the same active directory with its files intact; after the obstacle is removed a repeated uninstall removes
everything. This is the cross-platform counterpart of the Windows-only open-file scenarios.

##### Locking: Another Store Instance Holds the Writer Lock

**Tests**: `SpeechModelStore_Uninstall_LockHeldByOtherStore_ThrowsClearErrorWhileReadersStillWork`,
`SpeechModelStore_CleanUpLeftovers_LockHeldByOtherStore_SkipsThenRunsAfterRelease`

A second store (short wait) over the same root cannot uninstall while the first holds the model's lock: it throws a
`SpeechModelStoreException` naming the model and "another process", removes nothing, and readers
(`IsInstalled`, `GetCurrentDirectory`) are unaffected. Cleanup skips its pass instead of deleting what may be the
holder's live staging directory, and runs after release.

##### Clean: The Previous Bundle Is Removed On Request

**Tests**: `SpeechModelStore_CleanUpLeftovers_IncludePrevious_RemovesPreviousKeepsActive`,
`SpeechModelStore_CleanUpLeftoversAsync_IncludePrevious_RemovesPreviousKeepsActive`,
`SpeechModelStore_CleanUpLeftovers_IncludePrevious_LegacyIsTreatedLikeAnyOtherBundle`,
`SpeechModelStore_CleanUpLeftovers_IncludePrevious_PreviousInUse_SkipsThenRemovesAfterRelease`

After two installs the plain cleanup keeps both bundles; the cleanup with `includePrevious` removes the previous one,
the active bundle stays active and loadable, the resolved previous location is gone and `RollBack` throws. A legacy
`current/` that is the previous bundle is removed with its manifest, while a legacy install that is the active bundle
is never removed. A previous bundle with a file held open is skipped whole (still complete, still the rollback target)
and removed by the next cleanup after the handle is released.

##### Clean: A Committed But Never Activated Bundle Is Removed

**Test**: `SpeechModelStore_CleanUpLeftovers_CommittedButNeverActivatedBundle_IsRemovedWhileAnotherIsActive`

With bundle A active, a committed bundle B (complete, matching its pins, never activated) is removed by a cleanup;
this documents the accepted behavior (the next install downloads B again). The complementary
`SpeechModelStore_PruneBundles_NotInstalled_LeavesCommittedBundle` shows nothing is pruned when the committed bundle is
the only one (it is then the resolved bundle).

##### Pointer Temporaries Are Swept Under The Lock

**Tests**: `SpeechModelStore_ActivateBundle_LeftoverPointerTemporary_IsRemovedByNextFlip`,
`SpeechModelStore_CleanUpLeftovers_LeftoverPointerTemporary_IsRemovedOnlyUnderTheLock`

A hand-written `active-bundle.json.tmp-*` file is removed by the next `ActivateBundle`; a cleanup that cannot take the
lock (another store holds it) leaves the file alone, and a cleanup after the release removes it without disturbing the
pointer.

##### Activation Clears A Pin Even For The Active Bundle

**Test**: `SpeechModelStore_ActivateBundle_AlreadyActive_ClearsPinAndOtherwiseWritesNothing`

After a rollback pins the first bundle, activating that same bundle clears the pin (the model reads as outdated again)
and keeps the previous bundle; activating it once more leaves the pointer file byte-identical.

##### Pointer Read: Transient Failures Are Retried

**Tests**: `SpeechModelStore_ResolveActive_PointerTransientlyLocked_ReadsPointerAfterRetry`,
`SpeechModelStore_ResolveActive_PointerNotFoundThenAppears_ReadsPointer`,
`SpeechModelStore_ActivateBundle_ConcurrentReader_NeverSeesPartialOrMissingPointer`

The store is built with injected zero-length waits and a sleep hook, so no test sleeps. In the first test the pointer is
held with an exclusive handle and the hook releases it on the second wait: the pointer is then read. In the second the
pointer file is missing at the first look and the hook puts it back. The concurrent-reader test flips the pointer until
a fixed number of reader observations has been made (so a loaded machine that starts the reader late cannot make it
vacuous) and asserts every observation is one of the two bundles.

##### Pointer Read: A Present Pointer Is Never Mistaken For Absent

**Tests**: `SpeechModelStore_ResolveActive_PointerPersistentlyLocked_ThrowsClearExceptionAndIsNeverAbsent`,
`SpeechModelStore_ResolveActive_PointerGenuinelyAbsent_IsAbsentAfterOneConfirmingWait`

With the pointer held for every retry and a legacy install to fall back to, `IsInstalled` and `GetCurrentDirectory`
throw a `SpeechModelStoreException` naming `active-bundle.json` (inner exception kept) after every wait was used, the
best-effort cleanup neither throws nor prunes, and after the handle is released the pointer's bundle (not the legacy
folder) is active. A model with no pointer resolves its legacy install after exactly one confirming wait, and a model
with no folder at all after none.
