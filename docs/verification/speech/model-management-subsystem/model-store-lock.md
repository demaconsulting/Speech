### ModelStoreLock

#### Verification Approach

Verified through direct unit tests in `ModelStoreLockTests.cs`. Nothing is mocked: the lock is the operating system's
exclusive file open, so every test uses the real file system under a unique scratch directory. A second lease in the
same test, and a second `SpeechModelStore` over the same root, stand in for another store instance or process: the
exclusive open conflicts with any other handle on every platform (Windows sharing modes; .NET's `flock` emulation on
Unix). Contention tests use a short bounded wait (100 ms) so they finish quickly; no assertion depends on how long a
wait took. Cancellation tests use an already canceled token or a linked source canceled while waiting.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- Each test uses a unique `Path.Combine(Path.GetTempPath(), "DemaConsulting.Speech.Tests", Guid.NewGuid())` directory,
  deleted on test disposal

#### Acceptance Criteria

Tests pass when a held lock cannot be taken by a second holder and the bounded wait ends with a
`SpeechModelStoreException` that names the model and says another process is using it, disposal (once or twice) releases
the lock and leaves the empty lock file in place, a waiting asynchronous acquire is granted when the holder releases,
cancellation stops a wait (and never touches the file for an already canceled caller), a lock file that cannot be
created fails at once, and locks of different models do not interact.

#### Test Scenarios

##### Contention: Bounded Wait and Clear Error

**Tests**: `ModelStoreLock_Acquire_HeldByOtherLease_TimesOutWithSpeechModelStoreException`,
`ModelStoreLock_AcquireAsync_HeldByOtherLease_TimesOutWithSpeechModelStoreException`

##### Single Attempt: TryAcquire and Zero Wait

**Test**: `ModelStoreLock_TryAcquireAndZeroWait_MakeSingleAttempt`

##### Release: Dispose Frees the Lock; File Is Kept Empty

**Tests**: `ModelStoreLock_Dispose_ReleasesLockForNextAcquire`,
`ModelStoreLock_Acquire_NoFileYet_CreatesEmptyLockFileAndKeepsItAfterRelease`,
`ModelStoreLock_AcquireAsync_ReleasedWhileWaiting_IsGranted`

##### Cancellation

**Tests**: `ModelStoreLock_Acquire_CanceledToken_ThrowsOperationCanceledExceptionWithoutTouchingFile`,
`ModelStoreLock_AcquireAsync_CanceledWhileWaiting_ThrowsOperationCanceledException`

##### Permanent Failure Fails Fast

**Test**: `ModelStoreLock_Acquire_LockPathIsDirectory_FailsFastWithSpeechModelStoreException`

##### Per-Model Independence and Lock-Free Readers

**Test**: `ModelStoreLock_TwoStoreInstances_ContendPerModelAndReadersNeedNoLock`

Two stores over one root contend for one model's lock, take different models' locks independently, and answer
`IsInstalled` and `GetCurrentDirectory` while the lock is held.
