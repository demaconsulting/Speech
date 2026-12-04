### RecognitionSession

#### Verification Approach

The streaming session is verified against its collaborators' test doubles. The Layer 3 engine,
recognition-backend seam, result buffer, dedicated worker, and audio-format converter each have
their own verification document; the session's whole purpose is to move audio from the converter
into the backend on the right thread, so it is exercised here with those units in place.

The backend seam is replaced by a deterministic fake that records the mono samples it was fed and
yields a scripted sequence of results, so no downloaded model and no platform-specific native
speech-inference binary is ever needed. The capture device is an NSubstitute
`IAudioCaptureDevice` whose `FrameCaptured` event the test raises directly, standing in for a
real audio callback. Diagnostics are an NSubstitute sink, so fault containment is verified by
observing what was reported rather than by asserting an absence of exceptions alone.

Threading is verified without timing-dependent assertions. `StopAsync` completes its internal queue
and awaits its pump task, so a test raises a frame, calls `StopAsync`, and then asserts on the
fully drained result - no test asserts on elapsed time or relies on a sleep or delay for ordinary
behavior. Bounded waits (`WaitAsync` with a 30-second limit, and a signaled wait on the fake engine's call
counter with a 30-second limit that waits for the backend to have received an expected number of
blocks) appear only as watchdogs that fail a hung test instead of hanging the run; they never decide a result.
Waiting for
the pump to be inside a blocked backend call uses a signal on the fake engine
(`AcceptSamplesEntered`), waiting for state transitions uses `StateChanged`, and "must not have
happened yet" assertions (lease not released, backend not reset, device not stopped) are made
against a backend gated by the test, with the lease-release ordering captured by a witness. The
cooperative-cancel-then-abandon policy is the one place a bounded wait is genuinely under test,
and it is verified deterministically with an injectable abandon-timeout override rather than the
real multi-second default. The slow-drain test needs no delay at all: it waits on a test seam
(`RecognitionSession.PumpStallDecisionHook`) that fires at the point teardown has decided whether to cancel
the pump, so the check is made at the decision itself rather than inferred from elapsed time.

The real, native-backed `IRecognitionBackend` implementation, `OnnxNemotronRecognitionEngine`, is
not part of the Speech library: it ships in the sibling SpeechOnnxNemotronStt library, where its
endpointing, silence handling, session-boundary `Reset()` and `TryFlush()` trailing-audio recovery and real-speech
transcription accuracy are verified against the real, installed model and the real native runtime (see
*SpeechOnnxNemotronStt RecognitionSubsystem Verification* and *SpeechOnnxNemotronStt System Verification*). The seam is
what keeps that native surface out of this
library entirely - all policy above it is covered here against the fake backend.

#### Trailing-Audio Flush Pipeline Evidence

`RecognitionSession_StopAsync_FlushesTrailingResultsBeforeCompleting`
(`RecognitionSessionTests`, against the fake backend) verifies the pipeline
wiring: `StopAsync()` buffers the backend's flushed result for `GetResultsAsync` before resetting
the backend, and
`RecognitionSession_StopAsync_BackendResetFails_CompletesAndReportsFault` verifies a
faulting reset is contained the same way a faulting flush already is - reported, not thrown,
with teardown and the subsequent engine reset both still completing.

#### Finite-Source Backpressure Evidence

`RecognitionSession_WavFileSource_SlowBackend_DeliversEverySample` feeds a 200-block WAV file
(over the 64-block file-source queue capacity) to a backend held blocked, then releases it, and verifies
every sample is accepted - nothing is dropped from the start of the file.
`RecognitionSession_WavFileSource_StopAsync_SlowDrain_DeliversFlushedResult` verifies that
`StopAsync` for a file source does not apply the 2-second abandon deadline to a slow backend,
so the flushed trailing result is still delivered. With the worker's abandon timeout injected as
1 ms, the test keeps the backend blocked and waits, with no sleep, for the session's internal
`PumpStallDecisionHook` test seam, which teardown invokes with the pump's cancellation token right
after deciding whether to cancel it (for a file source the stall watch is skipped; for a live
source it would have canceled the stalled pump by then). It asserts that the token was not
canceled at that point and that the stop was still waiting, only then releases the backend, and
as a secondary check asserts that no *pump-abandon* diagnostic (the worker reporting a call that
did not honor a cooperative cancellation request) was reported. The check is deterministic
because the decision is awaited rather than assumed after a delay: a regression that cancels a
finite source's pump is caught on every run, however loaded the scheduler. The stop path's own
unsubscribe and in-flight-callback waits reuse the same injected interval and may report their
own abandon warnings when the scheduler is loaded, so those warnings are unrelated to the drain
and do not count as the signal.
`RecognitionSession_WavFileSource_BackendFaults_StartAsyncStillCompletes` feeds a 200-block file
to a backend that faults on its first block and verifies `StartAsync` still completes (the
pending queue is completed on a pump fault, releasing the blocked file source) with the session
faulted.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Dependencies**: No external services, no downloaded model, no native speech-inference runtime,
  and no physical audio hardware for `RecognitionSessionTests`
- **Test doubles**: Fake `IRecognitionBackend`/`IRecognitionBackendFactory` implementations plus
  NSubstitute capture devices and diagnostics sinks

#### Acceptance Criteria

The unit is considered verified when captured audio reaches the backend downmixed and resampled to the model's declared
`AudioFormat`, with above-target-Nyquist energy attenuated before any downsampling decimation; every decoded result is
delivered through `GetResultsAsync` in order with its provisional/final flag intact;
`StartAsync`/`StopAsync`/`DisposeAsync` are single-use to start and idempotent to stop and dispose, draining queued
audio before returning; the session's state machine only ever makes forward-only, documented transitions; backend and
handler faults are reported without escaping uncontrolled and surface to an active `GetResultsAsync` consumer as
`RecognitionSessionFaultedException`; a capture-start or mid-session device failure surfaces the documented exception;
and a non-cooperative native call is abandoned after its configured timeout with a `Warning` diagnostic. Live captured
audio is never dropped while the recognizer is behind, except beyond the reported safety cap. `StopAsync`/`DisposeAsync`
decode every queued block and flush the backend's trailing audio - recovering, as one last final result, even the tail
of an utterance a streaming backend could not otherwise decode without audio it will now never receive (for example a
push-to-talk release with no trailing silence) - before resetting the backend and completing, so no accepted audio is
silently lost; only a canceled stop discards queued audio, and it skips the flush; a fault in either that flush or the
subsequent reset during `StopAsync`/`DisposeAsync` is reported without escaping and teardown still completes, in which
case the trailing flush and/or the backend's clean state cannot be guaranteed, and in rare cases restart (via a new
session from the same engine) may not fully recover the ability to decode. Acceptance criteria for the real ONNX
backend's transcription accuracy, `Reset()`, and `TryFlush()` behavior are defined in *SpeechOnnxNemotronStt
RecognitionSubsystem Verification* and *SpeechOnnxNemotronStt System Verification*.

#### Test Scenarios

##### Session Lifecycle: State Machine Transitions

**Tests**: `RecognitionSession_StartAsync_FromCreated_TransitionsToRunning`,
`RecognitionSession_StartAsync_FromStopped_ThrowsInvalidOperationException`,
`RecognitionSession_StateChanged_EmitsEveryTransitionInOrder`,
`RecognitionSession_StateChanged_StoppingAlwaysPrecedesStoppedAcrossManyIterations`,
`RecognitionSession_DeviceLostMidSession_TransitionsToFaulted`

Transitions are forward-only and raised in order; a stopped session cannot restart.

##### Session Lifecycle: Stop, Dispose, and Draining

**Tests**: `RecognitionSession_StopAsync_FlushesTrailingResultsBeforeCompleting`,
`RecognitionSession_StopAsync_CalledConcurrentlyTwice_BothCompleteOnceStopped`,
`RecognitionSession_StopAsync_BackendResetFails_CompletesAndReportsFault`

Trailing audio is flushed before completion, concurrent stops converge, and a reset fault is
reported without escaping. `RecognitionSession_StopAsync_MoreResultsThanPerBlockLimit_DeliversAllFinalResults`
verifies that results held by the backend beyond the per-block drain limit are still delivered at
stop.

##### Session Lifecycle: Concurrent Start/Stop/Dispose Convergence

**Tests**: `RecognitionSession_StartAsync_SlowDeviceStart_DoesNotBlockCaller`,
`RecognitionSession_StopAsync_ConcurrentWithStartAsync_DeviceEndsGenuinelyStopped`,
`RecognitionSession_DisposeAsync_CalledConcurrentlyTwice_BothCompleteAfterSingleTeardown`,
`RecognitionSession_StateChangedHandlerBlocksOnStopAsync_DoesNotDeadlock`

Slow device start does not block the caller; racing start/stop and concurrent dispose converge on
a single teardown; a blocking `StateChanged` handler cannot deadlock the session.

##### Session Lifecycle: Stop Before Start and Canceled Callers

**Tests**: `RecognitionSession_StopAsync_BeforeStartAsync_CompletesResultBuffer`,
`RecognitionSession_StopAsync_CallerTokenCanceled_ReturnsEarlyWithoutAbortingSharedTeardown`,
`RecognitionSession_StopAsync_PreCanceledToken_ThrowsButTeardownStillConverges`

Stopping before starting completes the result buffer; a canceled caller's wait ends promptly
while the shared teardown still converges for every other caller.

##### Live-Source Lossless Queue

**Tests**: `RecognitionSession_LiveSource_SlowBackend_DeliversEverySample`,
`RecognitionSession_LiveSource_BacklogExceedsCap_DiscardsBlockAndReportsWarning`

With the backend held blocked, 300 live blocks (far more than the previous 64-block drop-oldest
queue) are all accepted once it is released. With an injected 1-second cap, the block that would
exceed the cap is the only one discarded, and the discard is reported as a `Warning` diagnostic.

##### Graceful Stop Drains, Flushes, and Then Resets

**Tests**: `RecognitionSession_StopAsync_QueuedLiveAudio_DecodesAndFlushesBeforeCompleting`,
`RecognitionSession_StopAsync_CallbackInFlightWhenStopAccepted_BlockStillRecognized`,
`RecognitionSession_StopAsync_ThenNextSessionOnSameBackend_StartsFromResetBackend`

With 100 live blocks queued behind a blocked backend, `StopAsync` has not completed while the
backend is blocked; once released, the fake backend's ordered call log at the moment `StopAsync`
completes is every block, then the flush, then the reset, and the flushed final result is already
buffered. A capture callback held inside the session (its availability check blocks) when the stop
is requested keeps the stop from completing, and its block is recognized once released. A second
session over the same backend feeds its first block only after the first
session's flush and reset, so it starts a clean utterance.

##### Canceled Stop Discards

**Tests**: `RecognitionSession_StopAsync_PreCanceledToken_DiscardsQueuedAudioWithoutFlush`,
`RecognitionSession_StopAsync_CanceledDuringDrain_DiscardsRemainingAudio`

With ten blocks queued behind a blocked backend, a stop whose token is canceled before the call or
while waiting leaves only the block already inside the backend decoded, performs no flush, and
delivers no flushed result; the session still reaches `Stopped`.
`RecognitionSession_WavFileSource_CanceledStop_StuckBackend_StillConverges` shows that a canceled
stop of a file source whose backend call never returns is still abandoned (with the `Warning`
diagnostic) and converges on `Stopped`, because the cancellation itself starts the abandon
deadline.

##### Stop Never Hangs on Stuck Capture

**Tests**: `RecognitionSession_StopAsync_CallbackStuckPastAbandonInterval_CompletesAndReportsWarning`,
`RecognitionSession_StopAsync_DeviceUnsubscribeBlocks_StillConvergesAndReportsWarning`,
`RecognitionSession_StopAsync_CanceledWhileDeviceStartNeverReturns_StillConverges`

A capture callback blocked inside the session past the abandon interval does not hang the stop:
the session reaches `Stopped` and a `Warning` names the still-running callback. A device whose
unsubscribe blocks (a fake standing in for a decorator dispatching to a stuck handler) does not
hang the stop either: the unsubscribe is abandoned with a `Warning`, the block captured before the
stop is still recognized, and the device is stopped. That test issues the stop only once the pump
is inside the backend call (`AcceptSamplesEntered`), so the stop's stall detector cannot race a
pump thread that has not yet run, and it waits on a signal from the fake device for the device stop
(a watchdog-bounded wait, since a starved pump the stall detector abandons defers that stop until it
exits) before asserting it happened exactly once. A canceled stop
while the device's `Start()` never returns reaches `Stopped` and can be disposed with a `Warning`;
the device is stopped only after its start is released.

##### File Source: Graceful Stop During Start Keeps the Whole File

**Test**: `RecognitionSession_WavFileSource_StopDuringStart_GracefulStopRecognizesWholeFile`

A graceful stop issued while a 200-block file is still being delivered from inside the device's
start (the backend held blocked) completes only after every sample of the file has reached the
backend.

##### Slow-But-Progressing Drain

N/A as a test - deterministic proof would require timing assertions, which this verification
approach excludes. The progress-based abandon check is covered by design review (see
*RecognitionSession* design, `StopAsync`), and its abandon branch by the
cooperative-cancel-then-abandon scenarios below, which stall the pump completely.

##### Session Lifecycle: Fault Containment and Device Loss

**Tests**: `RecognitionSession_BackendThrowsFromAcceptSamples_FaultsSessionAndCompletesResultBuffer`,
`RecognitionSession_StopAsync_AfterFault_DoesNotThrowFaultedException`,
`RecognitionSession_DeviceLostMidSession_DisposeAsyncStillTearsDownBackendAndDevice`

A backend fault is terminal by design: it faults the session and completes the result buffer.
Stopping the faulted session does not throw the session-faulted exception, and disposal after
device loss still tears down the backend and device.

##### Session Pipeline: Capture Format Conversion and Text Normalization

**Tests**: `RecognitionSession_FrameCaptured_StereoAtModelRate_FeedsDownmixedMonoToBackend`,
`RecognitionSession_FrameCaptured_MonoAtHigherRate_FeedsResampledMonoToBackend`,
`RecognitionSession_FrameCaptured_FinalResult_AppliesModelNormalizeTextWithIsFinalTrue`

Captured audio is downmixed and resampled to the model format, and final text is normalized.

##### Session Pipeline: Synchronous Burst Not Dropped

**Test**: `RecognitionSession_StartAsync_DeviceEmitsManyBlocksSynchronouslyFromStart_NoneAreDropped`

Blocks raised synchronously from inside the device start are all delivered.

##### Session Pipeline: Result Delivery and Backpressure

**Tests**: `RecognitionSession_GetResultsAsync_CalledConcurrently_ThrowsInvalidOperationException`,
`RecognitionSession_GetResultsAsync_CanceledToken_EndsEnumerationWithoutStoppingSession`,
`RecognitionSession_GetResultsAsync_SessionFaulted_ThrowsRecognitionSessionFaultedException`,
`RecognitionSession_GetResultsAsync_SlowConsumer_CoalescesProvisionalResults`,
`RecognitionSession_GetResultsAsync_SlowConsumer_NeverDropsFinalResults`

Single consumer, cancellation ends only the enumeration, faults surface, provisionals coalesce,
and finals are never dropped.

##### Finite-Source Backpressure

**Tests**: `RecognitionSession_WavFileSource_SlowBackend_DeliversEverySample`,
`RecognitionSession_WavFileSource_StopAsync_SlowDrain_DeliversFlushedResult`,
`RecognitionSession_WavFileSource_BackendFaults_StartAsyncStillCompletes`

A finite file source is never dropped or timed out by a slow backend, and a backend fault still
lets `StartAsync` complete.

##### Cooperative-Cancel-Then-Abandon: Lease and Reset Ordering

**Tests**: `RecognitionSession_NativeCallExceedsAbandonTimeout_TaskCompletesAndDiagnosticsReportsWarning`,
`RecognitionSession_StartAsync_CanceledWhileDeviceStarting_AbandonsWithinTimeout`,
`RecognitionSession_DisposeAsync_AbandonedPumpWorker_DoesNotReleaseLeaseUntilWorkerExits`,
`RecognitionSession_AbandonedPumpWorker_DoesNotResetBackendUntilWorkerExits`

A non-cooperative call is abandoned after the timeout with a `Warning`; the lease is not
released and the backend is not reset until the abandoned worker exits.

See also the RecognitionSubsystem-level scenarios of the same names for the fuller descriptions.
