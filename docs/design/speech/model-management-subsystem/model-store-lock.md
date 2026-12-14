### ModelStoreLock

**Purpose**: Serialize every writer of one model - install activation, rollback, uninstall, cleanup - across threads,
store instances and processes, without a stale-lock, journal or recovery problem, and without ever making a reader
wait. It is the concurrency half of the side-by-side layout described in *SpeechModelStore*: the pointer flip makes
readers safe, and this lock keeps writers from interleaving.

**Data Model**: An instance is a **lease**: it owns the open `FileStream` that is the lock (the model's `.lock` file,
`FileMode.OpenOrCreate`, `FileAccess.ReadWrite`, `FileShare.None`). Windows enforces `FileShare.None` through the
sharing mode; on Unix .NET emulates it with `flock`. The operating system releases the lock when the handle closes,
including when the owning process dies, so a crashed installer never leaves a model locked. The lock file is empty and
**never deleted** (deleting a file another process may be about to open is a classic race). Back-off constants: 50 ms
first delay, doubling, capped at 250 ms.

**Key Methods**:

- **Acquire(lockFilePath, description, timeout, cancellationToken)** *(static)*: Creates the directory when missing and
  tries to open the lock file exclusively. A contended open (an `IOException` while the file exists: a sharing violation
  on Windows, `flock` contention on Unix) is retried with the back-off until `timeout` has elapsed, honoring the token
  between attempts (the token is checked before the file is ever touched), then throws `SpeechModelStoreException`
  saying the described model "is being installed or modified by another process or instance" and to wait and retry.
  A timeout of zero or less makes exactly one attempt.
- **AcquireAsync(...)** *(static)*: The same without blocking the thread (`Task.Delay` between attempts).
- **TryAcquire(lockFilePath, description)** *(static)*: One attempt; `null` when the lock is held. Used by cleanup,
  which must never wait.
- **Dispose()**: Closes the handle (releasing the lock) and is idempotent; the file stays.

**Error Handling**: A permanent failure to open the lock file (an `UnauthorizedAccessException`, or an `IOException`
for a file that does not exist and cannot be created) fails at once with `SpeechModelStoreException` rather than waiting
out the timeout as if it were contended. A canceled token surfaces as `OperationCanceledException`. The lease is not
re-entrant: taking the lock twice for one model contends with itself, which is why the store's public writers take it
and its internal install steps assume it is held. The default wait (30 s) is an internal setting of the store; a
network-share or container volume that does not honor file locking degrades only the writer serialization.

**Dependencies**: `SpeechModelStoreException`.

**Callers**: `SpeechModelStore` (`AcquireLock`, `AcquireLockAsync`, `Uninstall`, `RollBack`, `CleanUpLeftovers`) and,
through it, `SpeechModelDownloader` for the whole of an install.
