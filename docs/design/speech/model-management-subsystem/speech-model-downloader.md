### SpeechModelDownloader

**Purpose**: Orchestrate a single model's download end to end: fetching its declared file(s)
through an `IModelDownloadClient`, verifying each against its declared SHA-256 checksum,
and handing a fully verified result to `SpeechModelStore` to be installed as a new side-by-side bundle and switched
to - or, for a model that is already current, doing nothing at all.

**Data Model**: A private `ConcurrentDictionary<string, SemaphoreSlim>` keyed by model id,
resolving (via `GetOrAdd`) a separate per-model-id lock for each distinct model id ever
downloaded through this instance. Two concurrent `DownloadAsync` calls for the same model id
serialize against that model id's own semaphore; calls for different model ids resolve to
different semaphores and so run fully concurrently, with no pool limit. `SpeechModelDownloadOutcome`
(declared alongside it) is an enum of `Installed`, `ChecksumMismatch`, `Failed`, `NetworkBlocked`,
`HttpError`, and `IoFailure` - deliberately distinct from the model-catalog state
enum, since this type only ever describes one `DownloadAsync` call's outcome. The `NetworkBlocked`,
`HttpError`, and `IoFailure` members (appended after `Failed` to preserve numeric-ordinal usage) let a host
distinguish *why* a non-checksum download/install failure occurred - a blocked/intercepted network
path, a real HTTP error response, or a local disk/permission failure - without inspecting `Error`'s
exception type itself; `Failed` remains the final generic fallback for anything unmatched.
`SpeechModelDownloadResult` (also declared alongside it) pairs an outcome with an optional
underlying exception, populated for every non-`Installed` outcome.

**Key Methods**:

- **SpeechModelDownloader(store, client?, diagnostics?)**: The original three-parameter
  constructor, kept as a distinct overload rather than widened. Accepts the store to install
  into, an optional injected `IModelDownloadClient` (creating and owning a default
  `HttpModelDownloadClient` when none is supplied), and an optional diagnostics sink. Forwards to
  the four-parameter overload below with `options: null`, so its behavior is byte-for-byte
  identical to before `SpeechModelDownloaderOptions` existed.
- **SpeechModelDownloader(store, client?, diagnostics?, options?)**: A distinct, additive
  overload (not an appended optional fourth parameter on the constructor above) that also accepts
  `SpeechModelDownloaderOptions?`. Declared as a separate overload rather than a widened original
  constructor because an appended optional parameter would still be *binary*-incompatible: an
  existing compiled caller's call site to the three-argument constructor is bound to that exact
  constructor's metadata token, which would no longer exist if a fourth parameter were added to
  it directly. None of this overload's four parameters carry a default value, so a one-, two-,
  or three-argument call can only ever resolve to the original overload above, never this one -
  keeping both source- and binary-compatible for every pre-existing call shape. A `null` `options`
  or a `null` `options.Mirror` (both the default) preserve this type's exact pre-mirror behavior;
  a non-null `Mirror` is retained and consulted by `ResolveEffectiveUri`, and is also passed
  through to the internally-created default `HttpModelDownloadClient` (when `client` is not
  supplied) so every request it issues carries that mirror's authentication. A mirror that
  carries credentials combined with a caller-supplied `IModelDownloadClient` is rejected with an
  `ArgumentException` by the constructor, because the downloader cannot attach credentials to a
  client it does not own; the supported credentialed-mirror form therefore keeps the internally owned
  `HttpModelDownloadClient` (verified end to end against a loopback server, where the owned client
  sends the mirror's `Authorization` header to the mirror URI). An auth-free mirror may be combined
  with a caller-supplied client.
- **ResolveEffectiveUri(originalUri, mirror, modelId, relativeInstallPath)** *(internal, directly unit-testable)*:
  Computes the actual request URI passed to `IModelDownloadClient.DownloadAsync` for one declared file. With no mirror
  configured, returns `originalUri` completely unchanged - byte-for-byte identical to this type's behavior before the
  mirror feature existed. With a mirror configured, returns
  `{mirror.BaseUri.AbsoluteUri}/{modelId}/{relativeInstallPath}`, combined via `Uri`-segment construction that
  normalizes exactly one separating slash (exactly one trailing slash of `mirror.BaseUri` is trimmed, never more), and
  percent-escapes `modelId` and each `RelativeInstallPath` segment individually (so a subdirectory such as
  `tokens/vocab.txt` still resolves as two escaped segments, not one single escaped string containing a literal slash).
- **DownloadAsync(modelId, descriptor, progress?, cancellationToken)**: Acquires this model id's own in-process lock
  (queueing only behind another in-flight download of the *same* model id in this instance - a download of a different
  model id proceeds immediately in parallel), then runs the shared sequence below against the descriptor with no install
  hook. This overload never invokes any model's `InstallAsync` hook (it has no `ISpeechModel` reference to call it on) -
  its signature and behavior are completely unchanged by the addition of the overload below.

  **Shared sequence** (private `DownloadWhileLockedAsync`, in order):

  1. **Lock-free fast path** (`TryFastPathAsync`): when the model is installed (`SpeechModelStore.IsInstalled`), is
     *not* outdated against the descriptor's pins (`SpeechModelStore.IsOutdated`, which is `false` for a pinned bundle)
     and no new bundle is being forced, the call opportunistically runs the store's non-blocking
     `CleanUpLeftoversAsync(modelId, cancellationToken)` (skipped when another process holds the model's lock; no
     network or hashing), reports an `Info` diagnostic ("Model '{id}' is already installed; DownloadAsync is a no-op.")
     and returns `Installed` immediately. This keeps `DownloadAsync` a true no-op that is safe to call unconditionally
     on every launch, and it never waits for, or disturbs, another process.
  2. **Cross-process lock**: otherwise the call acquires the model's `ModelStoreLock` through
     `SpeechModelStore.AcquireLockAsync` (bounded wait, 30 s by default). A lock that stays busy, or a lock file that
     cannot be used, is reported as an `IoFailure` result carrying the store's `SpeechModelStoreException` ("... is
     being installed or modified by another process or instance ...") with an `Error` diagnostic, without downloading
     anything or touching the model. The fast path is checked again under the lock: another process may have finished
     the same install while this call waited. A `SpeechModelStoreException` escaping any step of the sequence (including
     an active-bundle pointer that stays locked by another program after the store's bounded read retry, which must
     never be mistaken for "not installed" and re-downloaded) is turned into the same `IoFailure` result by the
     private `DownloadWhileLockedAsync` wrapper around `DownloadWhileLockedCoreAsync`.
  3. **Sweep and adopt** (`InstallLockedAsync`): when the model is installed (it is outdated, or a variant is being
     added) an `Info` diagnostic says it "is out of date or being extended; installing the new bundle beside the current
     one". `SweepStaging` removes abandoned `.tmp/*` directories (the lock holder is the only writer). The bundle folder
     the descriptor maps to (`SpeechModelStore.GetBundleFolderName(descriptor.Files, variant)`) is inspected: a
     **complete bundle with the same pins** (a crash after the move and before the pointer flip, a retained previous
     bundle, or a lost pointer) is simply activated, pruned and reported `Installed` with no download; a complete bundle
     of that name with **different pins** (a published bundle name reused for different bytes, which the append-only
     release policy forbids) is reported as a `Failed` result carrying an `InvalidOperationException` and the installed
     bundle stays active.
  4. **Stage, fetch, verify**: otherwise the call begins staging via `SpeechModelStore.BeginStaging`. A local
     file-system failure creating the staging directory (`IOException` or `UnauthorizedAccessException`) is reported as
     an `IoFailure` result with an `Error` diagnostic, like every other disk failure. The downloader resolves each
     file's staged path through `SpeechModelDownloadFile.ResolveStagedPath` (the same helper an install hook uses, so
     both agree on the path regardless of the separator the declared `RelativeInstallPath` used), fetches each declared
     file in order (rewriting each file's progress reports with its true `FileIndex`/`FileCount` via an internal,
     order-preserving `RelayProgress` adapter), verifies its SHA-256 checksum, and - only once every file verifies -
     runs the install hook (if any) and hands the staging directory to `SpeechModelStore.CompleteInstall` together with
     the descriptor's files and the variant, which commits the bundle, flips the pointer and prunes. A checksum
     mismatch, transport failure, install-hook failure or cancellation abandons the staging directory via
     `SpeechModelStore.AbandonStaging`; because nothing the previous bundle depends on was touched before the flip, the
     old bundle stays active and usable after **any** failure, including being offline. `.partial/` is removed after a
     successful install. The lock is released when the call ends.
- **DownloadAsync(model, progress?, cancellationToken)**: An additive overload taking an
  `ISpeechModel` instead of a bare `modelId`/`descriptor` pair. Acquires the same per-model-id
  lock (keyed by `model.Id`) as the overload above, then runs the identical fetch/verify sequence
  against `model.DownloadDescriptor`, then - after every file is verified and before
  `SpeechModelStore.CompleteInstall` runs - invokes `model.InstallAsync(stagingDirectory,
  cancellationToken)`, letting the model unpack an archive or otherwise process its own staged
  files in place. The installed size recorded in the manifest is then recomputed by summing the
  staging directory's actual post-install file tree, so `TotalSizeBytes` reflects what was
  genuinely installed even when a model expands or shrinks during unpacking. `SpeechModelCatalog`
  uses this overload exclusively, so every catalog-driven download genuinely runs the model's
  install hook.
- **DownloadAsync(modelId, descriptor, installHook, progress?, cancellationToken, variant?, forceNewBundle?)**
  (internal): The model-agnostic form of the overload above. Both overloads share one private core that takes an
  optional `Func<string, CancellationToken, Task>` hook; the `ISpeechModel` overload passes `model.InstallAsync`. It
  exists so a payload that is not an `ISpeechModel` - the reference-voice pack - gets the identical verified,
  mirror-aware, side-by-side download plus its own extraction step. A hook failure is classified exactly as a model hook
  failure is (`InvalidDataException` is `Failed`, `IOException` is `IoFailure`) and installs nothing. `variant` names a
  variant of the same files that installs into its own bundle folder, and `forceNewBundle` skips the no-op fast path so
  a variant of an installed download (the emotions variant of an installed voices-only pack) is added beside it; the
  previously active bundle stays usable until the pointer flips.

- **Dispose()**: Marks the downloader disposed (later `DownloadAsync` calls throw
  `ObjectDisposedException`), disposes every per-model-id lock, and disposes the download client only
  when this instance created it. It is idempotent. **Disposal race**: `Dispose` is not synchronized with
  in-flight downloads. A download that started earlier may still be running when the semaphores are
  disposed, and its `finally` block then releases a disposed semaphore; that release swallows the
  `ObjectDisposedException` (`ReleaseQuietly`), so the in-flight download is not turned into a failure by
  the disposal itself. A caller still waiting for the lock fails with `ObjectDisposedException`, and an
  in-flight transfer can fail when the owned client is disposed under it, so hosts should cancel and
  await outstanding downloads before disposing. The "disposal does not fail an in-flight download"
  guarantee therefore applies to a downloader using a caller-supplied client (whose lifetime the
  caller owns); with a downloader-owned client, disposal releases that client and an in-flight transfer
  may fail, which is a documented limitation rather than a defect.
- **Helpers**: `ComputeDirectorySizeBytes(directory)` sums the file sizes of the staging tree after the
  install hook (used for the manifest's `TotalSizeBytes`), and `VerifyChecksumAsync(path, expected)` hashes
  the staged file with SHA-256 and compares it to the declared checksum case-insensitively (the hash is
  rendered as lower-case hex and the comparison ignores case, so an upper-case declared checksum matches).
- **FetchFileAsync / FetchResumableAsync** *(private)*: Fetch one declared file to its staged path. When the client
  is the concrete `HttpModelDownloadClient` (the default, and the same `_client is HttpModelDownloadClient`
  precedent the timeout classification below uses), the file is fetched in a resumable way:
  1. Open `{model}/.partial/{sha256-lower}.part` (`SpeechModelStore.GetPartialDirectory`) with
     `FileMode.OpenOrCreate` and `FileShare.None`, and seek to its end. Naming the file by the expected checksum
     means a changed pin never resumes stale bytes.
  2. When the partial file is not empty, report an `Info` diagnostic, `Resuming '{file}' of model '{id}' at N
     bytes.`
  3. Call `HttpModelDownloadClient.DownloadFromOffsetAsync` with that offset (a `Range` request; see its design).
  4. `File.Move` the completed file into the staged path (a same-volume rename, both being under the model's
     directory), after which the existing SHA-256 verification runs. A file that fails verification is discarded
     with the staging directory, so the next attempt starts clean.
  5. On a transport failure or cancellation the partial file stays, which is what lets the next call resume.

  Resume works across calls only; there is no automatic retry within one call. Any other (host-supplied)
  `IModelDownloadClient` keeps the original behavior: the file is written straight to the staged path with
  `FileMode.Create`, and an interrupted transfer starts over. After `CompleteInstall` succeeds the downloader
  calls `SpeechModelStore.DeletePartialDirectory`, removing every partial file of the model (including any left
  by an older pin).
- **Bundled models**: no bundle-specific code exists here. A model distributed as a `SpeechModelBundle` declares
  the bundle archives as its download files (one per bundle, staged under the bundle file name), so each archive is
  fetched, resumed, mirror-resolved (`{mirror}/{model-id}/{bundle}.zip`) and SHA-256-verified exactly like any
  other file, and the model's install hook (`SpeechModelBundle.InstallAsync`) extracts and verifies the contents.
  A tampered archive is therefore `ChecksumMismatch`, and an extraction failure is the install-hook `Failed`
  classification with nothing installed.

**Error Handling**: Every `DownloadAsync` overload throws `ArgumentNullException` for a null descriptor or model,
`ArgumentException` for a null, empty or invalid model id (validated through `SpeechModelStore.GetModelDirectory` before
the call is queued, so it fails fast without touching the network or the disk), and `ObjectDisposedException` once the
downloader has been disposed. A checksum mismatch returns `SpeechModelDownloadOutcome.ChecksumMismatch` with `Error`
populated with a descriptive `InvalidOperationException` naming the model id and the offending file's relative install
path. Any other exception - raised either by the transport fetch or by a model's own `InstallAsync` hook - is first
checked by a guarded `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)` clause that
rethrows a genuine *caller* cancellation completely unchanged, never folding it into a result; only once that guard has
ruled out caller cancellation is every other exception passed to a dedicated private `ClassifyFailure(exception)` helper
(exercised through `DownloadAsync`), which maps it to the most specific outcome it recognizes: `HttpError` for an
`HttpRequestException` with a non-null `StatusCode` (a real HTTP response was received, e.g. 404/403/5xx);
`NetworkBlocked` for an `HttpRequestException` wrapping an `AuthenticationException` (a TLS/certificate failure - the
shape produced by TLS-interception middleboxes) or a `SocketException` (DNS failure, connection refused, host
unreachable), or for a private `HttpFetchTimeoutException` (an internal HTTP request timeout - see below); `IoFailure`
for an `IOException`, `UnauthorizedAccessException` or `SpeechModelStoreException` (disk full, permission denied, path
too long, the model's writer lock staying busy, the pointer that could not be replaced); and `Failed` as the final
generic fallback for anything else, with the original exception always attached. Classification itself never throws - an
unrecognized exception type simply falls through to `Failed`.

`FetchFileAsync` wraps a `TaskCanceledException` thrown by the download client's `DownloadAsync` (or, on the
resumable path, `DownloadFromOffsetAsync`)
call in a private `HttpFetchTimeoutException` only when all three guard conditions hold: the
client is the concrete `HttpModelDownloadClient`, `cancellationToken` itself was not canceled, and
the exception's `InnerException` is a `TimeoutException` - the documented shape .NET's `HttpClient`
produces specifically when its own `Timeout` elapses. Together these guards prove the exception can
only be `HttpClient`'s own internal request timeout, never a genuine caller cancellation (which is
always rethrown unchanged by the guard above). This wrapper exists purely so `ClassifyFailure`'s
match narrowly recognizes only this specific, HTTP-fetch-originated shape as `NetworkBlocked`,
without also misclassifying an unrelated `TaskCanceledException` thrown by
`ISpeechModel.InstallAsync`, by a host-injected `IModelDownloadClient`, or even by a
caller-supplied `HttpClient` whose own custom handler cancels a request for some other,
non-timeout reason; any such `TaskCanceledException` that does not satisfy every guard falls
through unwrapped to `ClassifyFailure`'s generic `Failed` fallback instead. The wrapper type itself
is never thrown or caught outside this class, and is always already unwrapped (as
`ClassifyFailure` never re-exposes it) before a result reaches a caller.

`SpeechModelDownloadResult.Error` is therefore
always populated for any non-`Installed` outcome, never left `null` for a caller to have to
special-case. Nothing is ever marked `Installed` for a corrupted, partial, checksum-mismatched, or
install-hook-failed download; an install-hook failure is classified through this same
`ClassifyFailure` logic exactly like a transport failure - the staging directory is discarded via
`SpeechModelStore.AbandonStaging` and any prior successful install of the same model stays active and
completely untouched (an upgrade never modifies the old bundle). Staging-directory cleanup on these failure paths
(`AbandonStaging`/leftover-directory removal via `SweepStaging`) is best-effort: a process
crash or forced termination between a failed fetch and cleanup running can still leave an orphaned
staging directory behind; the next install sweeps it under the model's lock, so this is harmless rather than a defect.
A crash after the bundle was moved into place but before the pointer flipped leaves the old bundle active and the new
one complete; the next call adopts it without downloading.

**Dependencies**: `SpeechModelStore` (staging, commit/activate/prune, lock, bundle inspection),
`ModelStoreLock` (through the store), `IModelDownloadClient`, `HttpModelDownloadClient` (default),
`SpeechModelDownloadDescriptor`, `SpeechModelDownloadProgress`, `ISpeechDiagnostics`,
`ISpeechModel` (only for the `DownloadAsync(model, ...)` overload), `SpeechModelDownloaderOptions`,
`DownloadMirror`.

**Callers**: Hosts that need to download and install a model; `SpeechModelCatalog` (via the
`ISpeechModel`-aware overload).

**Requirement mapping**: the unit requirements state the observable behavior only (validation,
serialization, verification and all-or-nothing install, mirror addressing and credentials, outcome
classification, install-step handling, disposal, bundle installs, resume and partial-file retention); the two
constructor overloads, the three `DownloadAsync` overloads, the internal `ResolveEffectiveUri`/`RelayProgress`/
`ClassifyFailure` helpers, the SHA-256 algorithm choice, the `HttpFetchTimeoutException` wrapper, the partial-file
naming and the `SpeechModelStore` staging/`CompleteInstall`/partial-directory collaboration are design detail
documented above.
`SpeechModelDownloaderOptions` (a record with a single optional `Mirror`, default `null`) and
`SpeechModelDownloadProgress` (a record of `FileIndex`, `FileCount`, `BytesTransferred`, `TotalBytes`
with a computed `FractionComplete`) are declared alongside this unit and described in their own
design documents.
