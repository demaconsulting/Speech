### SpeechModelStore

**Purpose**: Own the on-disk layout of downloaded models under a single per-user root directory: side-by-side
installed bundles, the pointer that names the active one, staged installs, retention of the previous bundle,
stale-install detection, and uninstall. The side-by-side layout resolves the download-while-in-use residual risk (a
recognizer or synthesizer reading an installed model while that model is updated): an installed bundle is never
modified, moved or replaced, and the update becomes visible to readers through one atomic replacement of a tiny
pointer file.

**Layout** (per model id, under `{RootPath}/{model-id}/`):

```text
{model-id}/
  active-bundle.json     the pointer (absent for a never-installed or pure 0.3.x install)
  .lock                  writer lock file (empty, never deleted)
  bundles/
    {bundle-folder}/     one COMPLETE, immutable bundle, with .bundle-manifest.json
    {bundle-folder}/     the previous bundle, kept for rollback
  current/               LEGACY 0.3.x install: left in place, never moved or modified by the library
  install-manifest.json  LEGACY manifest of current/ (read only)
  .tmp/{operation-id}/   staging (never pointed to, never read as installed content)
  .partial/              resumable download bytes
```

**Lifecycle**: an install moves a model through the states shown in the *Model Install Lifecycle* figure; the
unit-level steps are described under *Install sequence* below.

![Model install lifecycle: staged, committed, active, previous, pruned](speech/model-management-subsystem/model-install-lifecycle.mmd)

**Bundle folder name** (`GetBundleFolderName(files, variant)`, a pure function): a descriptor with exactly one
bundle-shaped zip (`SpeechModelBundle.TryGetBundleName`) uses that bundle's name (`kokoro-en-v1.0-int8-b2`); two or
more bundle zips (Chatterbox) use `set-{16 hex characters of the SHA-256 of the sorted names}` (short names keep
Windows paths short; the real names live in the manifest); a descriptor without a bundle-shaped file (reference
voice packs, third-party models) uses `files-{16 hex of the SHA-256 of the sorted "path:sha256" lines}`. An optional
internal variant is appended as `-{variant}`. The name is a function of the descriptor alone, which is what lets an
interrupted install find, and adopt, the bundle it committed.

**Data Model**: `RootPath` (the resolved storage root), `LockTimeout` and `RetainedPreviousBundles` (internal;
tests shorten the wait and vary retention). Nested `internal` records give the persisted shapes:

- `ActiveBundlePointer` (`active-bundle.json`, UTF-8 JSON, camel-case members): `schemaVersion` (`1`), `active` and
  `previous` (locations relative to the model folder, `/`-separated, either exactly `current` or
  `bundles/{single safe segment}`; `previous` may be `null`), `pinned` (do not upgrade this bundle) and
  `updatedAtUtc`. Unknown members are ignored. A schema version other than 1, malformed JSON or an invalid location
  makes the pointer count as **absent**, and a location whose bundle is missing or incomplete is **not trusted** (the
  resolution then recovers through the fallback order below); a location can never escape the
  model folder, and resolution never throws for any of these. The one exception is a pointer file that **is present**
  but stays unreadable after the bounded read retry (see *Active-bundle resolution*).
- `BundleManifest` (`bundles/{folder}/.bundle-manifest.json`): `schemaVersion`, `bundles` (the bundle names), `files`
  (the descriptor's pins: normalized `/` path and lower-case SHA-256, ordered by path), `totalSizeBytes`,
  `installedAtUtc`. It is the bundle's **completeness marker**: it is written into staging as the last staging step,
  so the single directory move that publishes the bundle publishes it complete. A bundle folder without a **valid**
  manifest never reads as installed. Valid means: it parses, `schemaVersion` is 1, `installedAtUtc` is a real time,
  `bundles` and `files` are present arrays without null entries, `totalSizeBytes` is not negative, every file has a
  non-empty `/`-separated relative `path` confined to the bundle folder (no root, no `.` or `..` or empty segment, no
  `\`, no invalid file-name character; no two paths equal or one the parent of another, compared without regard to
  case) and a 64-digit hexadecimal `sha256`, and every recorded bundle name has its `{name}.zip` among the file
  paths. Anything else is **incomplete**, so a bundle with a truncated, hand-edited or foreign-schema manifest is
  skipped exactly like a bundle with no manifest. Per-file sizes are not recorded, so none is validated.
- `InstallManifest` (`install-manifest.json`, legacy, read only): `TotalSizeBytes` and `InstalledAtUtc`; it vouches for
  `current/`.
- `ActiveBundle` (the resolved result: location, directory, manifest or `null` for legacy, previous location, pinned
  flag, and `NeedsRepair`, set when the resolution fell back and the pointer does not name the bundle) and
  `BundleSlotState` (`Absent`, `Incomplete`, `MatchesPins`, `DiffersFromPins`).

**Active-bundle resolution** (`ResolveActive`, the single rule behind every query): a valid pointer whose active
bundle is complete wins (its `previous` is kept only while that bundle is complete too). Otherwise (no pointer, an
unusable pointer, or a pointer naming a missing or incomplete bundle) the **recovery order** is: (1) the pointer's
complete `previous` bundle; (2) a complete legacy `current/` (with a valid legacy manifest), resolved in place;
(3) the **newest complete bundle** under `bundles/` (latest manifest `installedAtUtc`; the lowest folder name,
ordinally, among equal times); else the model is not installed. A model is therefore never reported missing while a
complete bundle exists. A fallback bundle is never pinned: a pin names one bundle, and carrying it to another would
keep a model on a bundle nobody pinned. It reads only the pointer and manifest files, writes nothing and takes no
lock, so every query (`IsInstalled`, `GetCurrentDirectory`, `IsOutdated`, `GetInstalledBundleNames`) and the
write-side decisions (activation, rollback, prune) agree on one effective bundle. **Robust pointer
read**: the pointer is opened with full sharing (including delete) and a transient I/O, sharing or access error is
retried with a bounded back-off of 1, 2, 5, 10, 20, 40, 80, 160 and 180 ms (about 500 ms in total; the waits and the
sleep are injectable through the internal constructor so tests run instantly), so a reader rides out a writer's
replace or a scanner's handle. A pointer that **is present but still cannot be read** after the retries is never
treated as absent: that would silently resolve the legacy `current/` (an older bundle) or "not installed", so it
raises a `SpeechModelStoreException` naming the pointer file. A file that is not found is looked at once more after the
first wait (an atomic replace can show a momentary gap) and is then genuinely absent; a model folder that does not
exist at all, and a directory occupying the pointer path, are absent at once. Malformed content is not retried: it
counts as no pointer, as above.

**Pointer repair** (`RepairPointer`, internal): readers never write. A writer holding the lock rewrites a pointer that
does not name the resolved bundle (`NeedsRepair`) to `active = resolved`, `previous = null`, `pinned = false`:
`CleanUpLeftovers` does it before pruning (so the downloader's fast path repairs too), and `ActivateBundle` does it
when asked to activate the very bundle the resolution fell back to (an install or adoption then records it as the
previous bundle of the next one). A legacy install with no pointer at all is **not** repaired (a pure 0.3.x install
stays write-free); a pointer that exists and has lost its bundle is repaired to `current`. A failed repair write is
swallowed and retried by the next write path. An intact pointer, pinned or not, is never rewritten by a repair, so a
pin on a complete active bundle is preserved; only when the pinned bundle itself is lost does the fallback (unpinned)
replace it.

**Active bundle directory is not stable**: `GetCurrentDirectory` returns the directory of the **active bundle**, which
is a different `bundles/{folder}` after every upgrade (and can also change through the recovery above). One previous
bundle is retained, so a path a host cached stays valid across **one** upgrade (until a second upgrade prunes it); hosts
should re-query after an upgrade (or before each load) and must not cache the directory across more than one upgrade.
The recognizer and synthesizer factories take the directory per `LoadAsync`, so a loaded engine keeps working on the
bundle it opened.

**Key Methods**:

- **SpeechModelStore(SpeechModelStoreOptions?)**: Resolves `RootPath` under
  `Environment.SpecialFolder.LocalApplicationData` by default (also when the override is null, empty or
  whitespace-only), or from `SpeechModelStoreOptions.RootPathOverride` verbatim. Never throws. An internal overload
  adds the lock timeout (default 30 s), the retention (default 1) and the pointer-read waits and sleep (tests).
- **GetModelDirectory(modelId)**: Returns `{RootPath}/{modelId}`. Throws `ArgumentException` (`ArgumentNullException`
  for null) for an empty or invalid-name model id.
- **GetCurrentDirectory(modelId)**: Returns the **active bundle's** directory as resolved above (the legacy `current/`
  of a 0.3.x install; with no install, the legacy path, which then does not exist). The name is historical: callers
  must not assume `{id}/current`, and the directory **changes with each upgrade** (see *Active bundle directory is not
  stable*): re-query after an upgrade; a path cached by a host survives only one upgrade.
- **IsInstalled(modelId)**: `ResolveActive(modelId) is not null`; never throws for storage state (a pointer that is
  present but stays locked raises `SpeechModelStoreException`, as does every query that resolves the active bundle).
- **IsOutdated(modelId, descriptor)**: `false` when not installed or when the pointer is pinned; for a bundle written
  by this library the recorded `files` set differs from the descriptor's (path exact, SHA-256 compared without regard
  to case; added, removed and changed all count); for a legacy install, which recorded no pins, outdated only when the
  descriptor names a bundle zip whose `current/licenses/{name}/` folder is missing (a descriptor without any
  bundle-shaped file gives no evidence, so is current). Never re-hashes content and never throws for storage state; a
  bundle whose manifest is malformed is incomplete, so the model resolves to another complete bundle or reads as not
  installed (and so is not outdated).
- **GetInstalledBundleNames(modelId)**: The bundle names recorded in the active bundle's manifest, or for a legacy
  install the directory names under `current/licenses/`; sorted ordinally; empty when not installed.
- **BeginStaging(modelId)** *(internal)*: Creates a fresh, empty `.tmp/{operationId}/` directory, never touching an
  installed bundle or the pointer. A concurrent install's empty-`.tmp` cleanup can delete the parent between its
  creation and the child's, so creation is retried 5 times with a short back-off.
- **CommitBundle(modelId, operationId, stagingDirectory, folderName, files, totalSizeBytes)** *(internal)*: Validates
  the ids and that the staging directory is exactly that operation's (`ArgumentException` before anything is touched),
  writes `.bundle-manifest.json` into staging (a staged file of that name fails with `InvalidDataException`), clears a
  marker-less leftover folder of the target name, refuses (`IOException`) a complete one, creates `bundles/` and moves
  the staging directory to `bundles/{folderName}` (retried on transient sharing errors), then removes the empty `.tmp`
  root. The staging directory was never opened by a reader, so renaming it is safe: no folder that may hold open files
  is ever renamed.
- **ActivateBundle(modelId, folderName)** *(internal)*: Requires the bundle to be complete (else
  `SpeechModelStoreException`), reads the current active location, and atomically replaces the pointer with
  `active = bundles/{folderName}`, `previous = old active`, `pinned = false` (an upgrade clears a pin); the "old active"
  is the resolved bundle, which after a power loss may be a fallback bundle. Activating
  the bundle that is already active keeps `active` and `previous` as they are: it still **clears a pin** (one
  pointer write that keeps the previous bundle), **repairs** a pointer that did not name it (the resolution had fallen
  back to it), and writes nothing at all when the bundle is not pinned and the pointer already names it. **Pointer
  write**: first sweep stray `active-bundle.json.tmp-*` files (the caller holds the lock, so any such file is a crashed
  flip's litter), then serialize to
  `active-bundle.json.tmp-{guid}`, flush to disk, then `File.Move(temp, pointer, overwrite: true)` (one atomic rename
  on every platform), retried up to 20 times with short back-off on a sharing error; the temp file is deleted and a
  `SpeechModelStoreException` thrown when the replacement finally fails, with the old pointer intact.
- **CompleteInstall(modelId, operationId, stagingDirectory, totalSizeBytes, files?, variant?)** *(internal)*:
  `CommitBundle` + `ActivateBundle` + `PruneBundles`, returning the bundle folder name (without `files` the folder is
  named after the operation and no pins are recorded, which is how hand-built test installs are made). The caller must
  hold the writer lock.
- **InspectBundle(modelId, folderName, files)** *(internal)*: `Absent`, `Incomplete`, `MatchesPins` or
  `DiffersFromPins`, so the downloader can adopt a committed bundle without downloading, or refuse a reused name.
- **RollBack(modelId)** *(internal)*: Under the writer lock, swaps `active` and `previous` and sets `pinned = true`;
  `SpeechModelStoreException` when there is no complete previous bundle. A tested primitive; there is no public
  rollback API yet.
- **PruneBundles(modelId, includePrevious = false)** *(internal)*: See *Retention*.
- **AbandonStaging(stagingDirectory)** *(internal, static)*: Deletes a failed/canceled operation's staging directory.
- **AcquireLock / AcquireLockAsync** *(internal)*: Take `ModelStoreLock` for the model with the store's timeout.
- **Uninstall(modelId)** / **UninstallAsync(modelId, ct)**: A no-op for a model with no folder (no lock file is
  created). Otherwise, under the writer lock, it first reads the pointer (a pointer that stays unreadable fails the call
  with `SpeechModelStoreException` before anything is touched), then removes in this order: the completeness markers
  (each bundle's `.bundle-manifest.json` and the legacy `install-manifest.json`) ranked **lowest first** (superseded
  locations, then the previous one, then the active one last), every folder under `bundles/` and `current/` in the same
  order, the pointer **last**, leftover `current.replaced-*` directories (best-effort) and `.partial/` (best-effort).
  The order keeps a failure consistent. A marker that cannot be deleted stops the call before anything that outranks it
  is touched, so resolution still returns the **same** active install (never a surprise older one). Once every marker is
  gone the model reads as not installed even when a bundle folder cannot be deleted because a file is in use; that
  failure is reported as `SpeechModelStoreException` after every other folder was attempted, and repeating the call
  finishes the job. It removes the retained previous bundle too (so `speech-cli download --force`, which is uninstall
  plus install, also drops the rollback bundle). `.tmp/*` is left to `CleanUpLeftovers`. The async form validates the id
  at the call site, observes the token only before the removal starts and runs on the thread pool.
- **CleanUpLeftovers(modelId)** / **CleanUpLeftoversAsync(modelId, ct)**: Takes the lock **without waiting**; when
  another writer holds it the pass is skipped. Otherwise sweeps abandoned `.tmp/*` and legacy `current.replaced-*`
  directories and stray `active-bundle.json.tmp-*` pointer files, repairs a pointer that does not name the resolved
  bundle (see *Pointer repair*), and prunes superseded bundles (everything but the
  active and the previous bundle). Keeps `.partial/` (the downloader runs this before every attempt and the
  interrupted-download bytes there are what that attempt resumes from). Never throws, including when the pointer
  stays unreadable (the pass is then skipped).
- **CleanUpLeftovers(modelId, includePrevious)** / **CleanUpLeftoversAsync(modelId, includePrevious, ct)**: The same
  pass; with `includePrevious = true` the previous bundle is a prune candidate too, so only the active bundle remains
  (a legacy `current/` that is the previous bundle goes the same way, with its manifest). It is the additive public
  surface behind `speech-cli clean --previous`; it adds no rollback or pin API. The active bundle is never removed, a
  bundle with a file in use is skipped (best effort, see *Retention*), and a model that is not installed is left alone.
- **SweepStaging(modelId)** / **CleanUpLeftoversCore(modelId, includePrevious)** *(internal)*: The same work for a
  caller that already holds the lock; the downloader sweeps staging (and stray pointer temporaries) before it looks for
  a bundle to adopt, and does **not** prune before the adoption step (a committed bundle is neither active nor
  previous yet).
- **GetPartialDirectory / DeletePartialDirectory** *(internal)*: The `.partial/` directory and its best-effort,
  never-throwing removal after a successful install.
- **TryReadManifest(modelId)** *(internal)*: The parsed legacy manifest or `null` (missing, unreadable, malformed or
  field-less `{}`).

**Install sequence** (driven by `SpeechModelDownloader` under the writer lock): download and verify into staging;
run the model's install hook; write the manifest and move the folder into `bundles/` (**commit**); flip the pointer
(**activate**); prune. A failure at any step before the flip leaves the pointer (or the legacy install) untouched, so
the old bundle stays active and usable: an incomplete staging directory is never pointed to and is swept by the next
install; a bundle committed but not yet activated is complete, inactive and adopted by the next install without
downloading again; a failed pointer replacement keeps the old pointer and removes its temporary file.

**Migration** (0.3.x `current/` + `install-manifest.json`): **in place, no move**. Legacy `current/` is resolved as
the bundle location `current` whenever no valid pointer exists, so migration performs no write at all, and a user who
never upgrades a model never has anything written for it. The first upgrade writes the first pointer
(`active = bundles/{new}`, `previous = current`). The legacy folder is never renamed, moved, rewritten or deleted by
migration: moving it is exactly the rename of a folder that may hold open files (a running 0.3.x process, or an engine
in this process, holds mapped model files in it), which is what this design avoids. It is removed only by the
retention policy after **two** further upgrades. Downgrade note: an older library never sees new-layout bundles and
keeps working on `current/`; if it downloads into `current/` while a pointer exists, the pointer still wins for the
new library.

**Retention** (`PruneBundles`): keep the active bundle and at most the previous one; every other folder under
`bundles/`, plus a legacy `current/` (and its manifest) that is neither active nor previous, is a candidate. Nothing is
pruned for a model that is not installed (an inactive committed bundle may still be adopted). The "active" and
"previous" here are the **resolved** ones: when the resolution fell back (see *Active-bundle resolution*), the bundle it
fell back to is kept and everything else is a candidate, so retention never removes the bundle readers are using or
the one the repaired pointer will name. For each candidate every
file is probed with `FileMode.Open, FileAccess.Read, FileShare.None`: Windows fails the open when any other handle
(including a loaded ONNX model) exists, and .NET's Unix emulation fails it against any other .NET handle (and unlinking
a mapped file is harmless there). A probe failure skips the whole candidate, leaving it intact and complete, for a later
cleanup. When every probe passes, the candidate's completeness marker (`.bundle-manifest.json` or
`install-manifest.json`) is deleted **first**, then the folder, swallowing sharing and I/O errors, so a partly deleted
folder never reads as a complete bundle or a rollback target; marker-less folders under `bundles/` that are not
active or previous are garbage retried on every later cleanup. Pruning runs after every successful activation, in
`CleanUpLeftovers` and on the downloader's fast path, and never throws. **The in-use probe is best effort, not a
guarantee**: on Unix an open file does not prevent deletion (and a program that does not use .NET file sharing is not
seen), and a reader could open files between the probe and the delete. The exposure is narrow because a candidate is,
by construction, neither the active bundle nor the fallback the resolution would pick, so readers never resolve it;
only a caller holding a directory it cached from two or more upgrades ago is exposed. Accepted race: a reader that
resolved bundle B1 and has opened none of its files yet could find B1 removed if two further upgrades complete in the
meantime; keeping the previous bundle plus the probe makes that a two-upgrade window. Retention of exactly one
previous bundle is an
internal constant; a public option is a documented proposal (see *Future Work*).

**Deeper clean** (`includePrevious`): `CleanUpLeftovers(modelId, includePrevious: true)` runs the same pruning with the
previous bundle removed from the keep set, so only the active bundle remains. The same rules apply: the active bundle
is never a candidate, a candidate with any file in use is skipped whole (the probe), the marker goes first, and a
legacy `current/` that is the previous bundle is treated like any other bundle (it is only ever pruned when it is not
active). The pointer is **not** rewritten: its `previous` location now names a bundle that is no longer complete, and
`ResolveActive` already drops a previous location whose bundle is missing or incomplete, so the model reads as having
no rollback target (`RollBack` throws `SpeechModelStoreException`). This gives an operator a way to reclaim the space
of the rollback bundle (gigabytes for Chatterbox Turbo) without a public rollback or pin API.

**Never-activated bundles**: a bundle that was committed but never activated (a crash between the commit and the pointer
flip) while **another bundle is active** is neither active nor previous, so a cleanup (or the downloader's fast-path
cleanup from a process that still sees the old pins) removes it, and the next install downloads it again. This is
accepted: the bundle is a cache of work in progress, not an installed bundle, and keeping it would make every cleanup
unable to reclaim space after a crash. When **no other bundle is usable** (a first install interrupted before its
flip) the complete bundle is itself the resolved bundle (the newest-complete step of the recovery order), so the model
reads as installed, nothing is pruned, and the next cleanup or install writes the pointer. It is tested
(`CleanUpLeftovers_CommittedButNeverActivatedBundle_...`, `CommitBundle_FirstInstallWithoutActivate_...`).

**Pointer temporaries**: a crash between writing `active-bundle.json.tmp-{guid}` and renaming it leaves that file
behind. It is never read, but it is litter, so it is swept best-effort (never throwing) by the next pointer write and
by `SweepStaging`/`CleanUpLeftovers`. Both run under the writer lock, whose holder is the only writer of pointer
temporaries, so under the lock every such file is stale; a cleanup that cannot take the lock does not touch them.

**Durability**: the pointer's bytes are flushed to disk before its atomic rename, but neither that rename nor the
`Directory.Move` that publishes a bundle is followed by a directory fsync (.NET has no portable directory flush, and the
library does not P/Invoke one). After a power loss the persisted pointer may therefore name a bundle whose move was not
persisted, or the pointer itself may be missing: that bundle reads as missing or incomplete and the resolution
**recovers** in the order *previous bundle, legacy `current/`, newest complete bundle* (see *Active-bundle resolution*),
never to a partial bundle and never to "not installed" while a complete bundle exists. The next write, cleanup or
download repairs the pointer to name the bundle in use, and the next install adopts or repeats the interrupted work.

**Error Handling**: Queries (`IsInstalled`, `IsOutdated`, `GetInstalledBundleNames`, `GetCurrentDirectory`) and
cleanup never throw for ordinary storage state (missing model, missing, malformed or field-less manifest, damaged
pointer, leftover that cannot yet be deleted); they degrade to an honest answer or a best-effort no-op. The one
exception for queries is a pointer file that is present but stays unreadable after the bounded retry (another program
holds it locked): it raises `SpeechModelStoreException` rather than being mistaken for absent; the downloader reports it
as an `IoFailure` result and cleanup skips its pass. Members that
accept a model id throw `ArgumentException` for a null, empty, whitespace-only, invalid-file-name, `.` or `..` id. The
install steps propagate I/O failures (the downloader classifies them); `ActivateBundle` and `RollBack` report a
missing bundle, a missing previous bundle or a pointer that cannot be replaced as `SpeechModelStoreException`.
`Uninstall` reports a failure to remove a marker or bundle folder, or a lock that stays busy, as
`SpeechModelStoreException`.

**Concurrency**: Writers (install steps via the downloader, `RollBack`, `Uninstall`, `CleanUpLeftovers`) hold the
model's `ModelStoreLock` (see *ModelStoreLock*), so they serialize across store instances and processes; the internal
install steps assume the caller holds it. Readers take no lock. Concurrent `BeginStaging` calls are supported. A
network-share or container volume that does not honor file locking weakens only the writer serialization, never the
pointer's atomicity for readers.

**Root Path**: `RootPath` is documented as an absolute path; an override is used verbatim and is not validated or
normalized, so a host is responsible for supplying an absolute path.

**Future Work** (report-only proposals, not implemented): public `RollBack(modelId)` returning the now-active bundle
name, `ClearPin`/`Unpin`, read-only `GetPreviousBundleNames`/`IsPinned`, a `SpeechModelStoreOptions` setting for the
number of retained previous bundles (0 disables rollback retention), and `speech-cli rollback`/`download --unpin`.
Pinning to an arbitrary named bundle is not proposed: only the current declaration and the one retained previous
bundle ever exist locally.

**Dependencies**: `ModelStoreLock`, `SpeechModelBundle` (bundle names and path normalization),
`SpeechModelDownloadFile`/`SpeechModelDownloadDescriptor` (the pins compared), `SpeechModelStoreOptions`,
`SpeechModelStoreException`, `System.Text.Json`, `System.Security.Cryptography`.

**Callers**: `SpeechModelDownloader` (staging, commit, activate, prune, lock); `SpeechModelCatalog` (state, update
flag, bundle names); `ReferenceVoiceLibrary` (its own store rooted at `reference-voices/`); the recognizer and
synthesizer factories, hosts and `ModelBundler` (active directory, install-state query, uninstall, cleanup).
