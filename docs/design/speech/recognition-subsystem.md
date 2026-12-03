## RecognitionSubsystem Design

![RecognitionSubsystem Structure](RecognitionSubsystemView.svg)

### Overview

The RecognitionSubsystem turns audio captured by the AudioSubsystem into text using a model
installed by the ModelManagementSubsystem. It exposes an async Engine/Session API rather than one
synchronous recognizer contract: an engine owns one loaded model and leases exclusive use of it
to a session bound to one capture device, so a host can load a model once and run many
sequential sessions against it without reloading. An engine has at most one active session at a
time; a host that needs two simultaneous sessions loads two engines. It contains the following direct units:

- **ISpeechRecognizerEngine**: the public engine contract for one loaded, reusable recognition
  engine - `IsAvailable` plus `CreateSessionAsync`, which leases the engine to a new session
- **IRecognitionSession**: the public session contract for one streaming recognition session
  bound to one capture device - a forward-only `RecognitionSessionState` machine with
  `StartAsync`/`StopAsync`/`GetResultsAsync`, together with the **RecognitionSessionState**,
  **SessionStateChangedEventArgs**, **SpeechRecognitionResult**, and **SpeechRecognitionEvent**
  value types it uses
- **SpeechRecognizerFactory**: composition root whose `LoadAsync` overloads return a real engine
  or the honest unavailable fallback, and never throw for an ordinary machine state
- **SpeechRecognizerEngine** and **RecognitionSession**: the real engine and session
  implementations, together with the public **IRecognitionBackend** seam and its internal
  **IRecognitionBackendFactory** loading seam, its model-driven
  **DefaultRecognitionBackendFactory** implementation (which asks the model itself to construct
  its backend via `IRecognitionModel.CreateBackend`), the
  **AudioFrameResampler** that converts captured audio into the format a model requires, the
  **RecognitionResultBuffer** backpressure buffer, and the **DedicatedWorker** pump-thread helper.
  The real `IRecognitionBackend` implementation of each concrete model, such as
  `OnnxNemotronRecognitionEngine`, is not
  part of this subsystem: it lives in the sibling `SpeechOnnxNemotronStt` system - see *SpeechOnnxNemotronStt
  RecognitionSubsystem Design*
- **UnavailableSpeechRecognizerEngine**, **UnavailableRecognitionSession**, and
  **SpeechRecognizerUnavailableException**: honest fallback behavior when no model, no backend,
  or no capture device is available
- **RecognitionEngineBusyException** and **RecognitionSessionFaultedException**: the two new
  fault types introduced by the async redesign, signaling a concurrent lease attempt and a
  mid-session fault surfaced through `GetResultsAsync`, respectively

### Interfaces

The subsystem exposes `ISpeechRecognizerEngine`, `IRecognitionSession`, `RecognitionSessionState`,
`SessionStateChangedEventArgs`, `SpeechRecognitionResult`, `SpeechRecognitionEvent`,
`SpeechRecognizerFactory`, `UnavailableSpeechRecognizerEngine`, `UnavailableRecognitionSession`,
`SpeechRecognizerUnavailableException`, `RecognitionEngineBusyException`, and
`RecognitionSessionFaultedException` as its public API. It consumes `IAudioCaptureDevice` from
the AudioSubsystem for input audio, `IRecognitionModel` from the ModelManagementSubsystem for
backend construction (`CreateBackend`) and the required input format, and `ISpeechDiagnostics`
from the Diagnostics subsystem to report structural composition, lifecycle, and fault facts
without ever exposing recognized text.

No member of the subsystem's public API names an inference-engine type, per this library's
"engine backend stays swappable at the public API surface" decision. No member of the subsystem -
public or internal - names an inference-engine type at all: `IRecognitionModel`'s public
`CreateBackend` members return the engine-neutral, equally public `IRecognitionBackend` seam, and
every concrete engine backend lives in a model-supplying extension such as the sibling
`SpeechOnnxNemotronStt` system (or, by design, in any third-party package implementing
`IRecognitionModel`).

### Design

#### The five-layer vocabulary

The redesign separates "is a model loaded and usable?" from "is one device currently streaming
through it?":

- **Engine - `ISpeechRecognizerEngine`**: owns one loaded `IRecognitionBackend` for one
  recognition model. `IsAvailable` reports whether the machine can recognize at all.
  `CreateSessionAsync(IAudioCaptureDevice, CancellationToken)` leases exclusive use of the engine
  to exactly one live session at a time and returns a new `IRecognitionSession` bound to the
  supplied device.
- **Session - `IRecognitionSession`**: owns the per-device streaming pipeline - the capture
  subscription, the resampler, the pump thread, and the result buffer - for exactly one
  `StartAsync`/`StopAsync` cycle. A session is single-use: it cannot be restarted after
  `Stopped`.

This mirrors the library's existing "composition is expensive, per-use is cheap" pattern (loading
a model via `SpeechRecognizerFactory.LoadAsync` is the expensive step; creating and running a
session is comparatively cheap), but now makes the two steps independently awaitable, async, and
separately testable, and makes the engine's exclusivity an explicit, observable contract
(`RecognitionEngineBusyException`) rather than an implicit assumption a host had to honor by
convention.

#### Session state machine

`RecognitionSessionState` is a forward-only state machine; no transition other than those shown
below is valid, and `StateChanged` is raised for every transition:

```mermaid
stateDiagram-v2
    [*] --> Created
    Created --> Starting
    Starting --> Running
    Starting --> Faulted
    Running --> Stopping
    Running --> Faulted
    Stopping --> Stopped
    Stopping --> Faulted
    Stopped --> Disposing
    Faulted --> Disposing
    Disposing --> Disposed
    Disposed --> [*]
```

`Faulted` is reachable from `Starting`, `Running`, or `Stopping` - any point where a capture
device can fail or go unavailable mid-session - and is terminal for the ordinary start/stop
cycle: a faulted session is still disposed through the same `Disposing`/`Disposed` path, but
never returns to `Starting` or `Running`. A fault surfaces to a consumer of `GetResultsAsync` as a
`RecognitionSessionFaultedException` thrown from the active enumeration, never silently.

#### Engine exclusivity and lease behavior

`ISpeechRecognizerEngine.CreateSessionAsync` leases the engine's single `IRecognitionBackend` to
exactly one live session. The real engine implements this
with a `SemaphoreSlim(1, 1)` acquired with a zero timeout: a second `CreateSessionAsync` call
while a session is still live fails fast with `RecognitionEngineBusyException` rather than
queueing or blocking the caller, since a recognition backend genuinely cannot usefully decode two
concurrent streams and silently queueing would hide that fact behind an unbounded wait. The lease
is released when the session created from it is disposed, so a host that always disposes its
sessions (directly or via `await using`) can safely call `CreateSessionAsync` again as soon as the
previous session's `DisposeAsync` completes.

#### Cancellation and abandon policy

Both the pump thread inside `RecognitionSession` and the model-load step inside `SpeechRecognizerFactory` run on a
`DedicatedWorker`: a dedicated, long-running (`TaskCreationOptions.LongRunning`) thread rather than a pooled thread,
because both can block inside native interop for an unbounded time. `DedicatedWorker` applies a
**cooperative-cancel-then-abandon** policy: on cancellation it signals the delegate's own `CancellationToken` first,
then waits up to a bounded timeout (`DefaultAbandonTimeout`, 2 seconds) for the delegate to observe it and return; if
the delegate has not returned by then, the worker *abandons* it - the returned `Task` completes as canceled (an awaiting
caller observes `OperationCanceledException`) without waiting for the native call to return, and the abandonment itself
is reported through `ISpeechDiagnostics` at `Warning` level so a host can see that a native call did not cooperate. This
bounds how long `StopAsync`/`DisposeAsync` can ever block a caller on a stuck backend, at the cost of leaving an
abandoned native thread to finish on its own; it never blocks indefinitely on a stuck backend.

A graceful `StopAsync` does not start that deadline when the stop begins: it waits for as long as the pump keeps
making progress (a counter advanced after every decoded block and the flush) and requests cancellation only after a
whole abandon interval with no progress. A slow but working recognizer therefore always finishes draining queued
audio and flushing the final result, while a truly stuck native call is still abandoned. The same abandon interval
bounds the stop's wait for a capture callback or device unsubscribe that does not return. A canceled `StopAsync`
requests cancellation immediately and switches the pump to discarding (see *RecognitionSession*), which is the one
deliberate way to discard captured audio; otherwise audio is lost only through an abandonment of something stuck,
which is always reported as a warning diagnostic.

#### Backpressure policy

`RecognitionSession` isolates a possibly-slow recognizer and a possibly-slow `GetResultsAsync`
consumer from the audio callback with two independent buffers:

- Captured-but-not-yet-converted live audio queues losslessly in an unbounded `Channel<float[]>`
  written without blocking, so a recognizer that falls behind builds a backlog instead of losing
  words. A safety cap (`DefaultMaxPendingLiveAudio`, one minute of device audio) keeps memory
  bounded for a recognizer persistently slower than real time; a block beyond the cap is
  discarded and reported as a warning diagnostic, never silently. A finite file source instead
  uses a small bounded queue that blocks its own reader thread (backpressure).
- Converted results queue in a `RecognitionResultBuffer`: one overwritable "latest provisional"
  slot (an unconsumed provisional is superseded by the next one, never queued) plus a FIFO of final
  results. Provisional results may therefore be coalesced when the consumer is slow, but a final
  result is never dropped: finals are small and arrive at utterance boundaries, so retaining all
  of them is bounded by the length of the session.

The capture queue keeps every captured sample within a bounded memory budget when the native
backend cannot keep up, and the single provisional slot bounds memory when a consumer cannot keep
up.

#### Composition

`SpeechRecognizerFactory` is the subsystem's composition root. Its `LoadAsync` overloads check,
in order, whether the requested model's files exist on disk and whether the model declares the
recognition role; any failure returns `UnavailableSpeechRecognizerEngine.Instance` with a
structural diagnostic explaining which condition failed. Only then does it ask an
`IRecognitionBackendFactory` to load the model, and a failure there - the missing-native-runtime
case - degrades exactly the same honest way rather than throwing. Loading runs on a
`DedicatedWorker` thread and is awaited by the returned `Task`, so the expensive native-backend
construction never blocks the calling thread. A capture device is bound later, per session, via
`ISpeechRecognizerEngine.CreateSessionAsync` - not here - so one loaded engine can be reused
across many devices or many sequential sessions over its life.

The running pipeline in `RecognitionSession` still spans two threads by design. The
capture device raises frames on a high-priority audio callback thread, so the session's frame
handler does nothing but copy the block into the lossless, capped queue and return; all
conversion, inference, and result buffering happens on the `DedicatedWorker` pump thread.
A graceful `StopAsync` stops capture, drains the queue, flushes the backend, buffers every final
result, and resets the backend, in that order, before it returns, so every result derived from
audio captured before the stop request is delivered by the time the call returns and the next
session starts a clean utterance.

**Push-to-talk.** Sessions stay single-use; a push-to-talk host "pauses" by stopping a session
and "resumes" by creating the next one from the same engine. Speech that begins just before the
press is kept by binding every session to one `PreRollAudioCaptureDevice` from the
AudioSubsystem, which keeps the microphone capturing between sessions and delivers the most
recent 300 ms (by default) as the next session's first block. The pre-roll lives in the capture
device rather than the session because only the device outlives a press.

`AudioFrameResampler` performs the format conversion, downmixing to mono and using simple linear
interpolation for rate conversion except on the downsampling path, where a small windowed-sinc
FIR lowpass filter runs immediately before decimation to attenuate above-target-Nyquist energy.
The public `IRecognitionBackend` seam, loaded through the internal
`IRecognitionBackendFactory` seam, keeps every native inference
call out of this subsystem entirely: `DefaultRecognitionBackendFactory` simply forwards to the
model's own `IRecognitionModel.CreateBackend`, and the real ONNX Runtime backend
(`OnnxNemotronRecognitionEngine`) lives in the sibling `SpeechOnnxNemotronStt` system (see *SpeechOnnxNemotronStt
RecognitionSubsystem Design*). That seam is the
reason the whole pipeline is verifiable in CI: the session's threading, conversion, fault
containment, and result ordering are all exercised through pure managed fakes with no model file
and no native inference binary present. It mirrors the `IPortAudioApi` seam used for audio
interop and the `IModelDownloadClient` seam used for downloads.

#### Design Constraints

**Recognition results are never reported through diagnostics.** Every diagnostic this subsystem
emits is a structural fact - composed, started, stopped, or a named fault - and never includes
recognized text, honoring the `ISpeechDiagnostics` contract that makes it safe for a host to wire
a diagnostics sink to a visible developer log.

**Core ships zero built-in recognition models.** `SpeechModelCatalog` starts with an empty
known-model list, and this subsystem names no concrete model or engine backend: a host populates
the catalog through `SpeechModelCatalog.AddModels` (or an extension method such as the sibling
`SpeechOnnxNemotronStt` system's `AddNemotronSttModels`). Within this repository the session is therefore proven
end to end against fake models and fake backends; real-model, real-native-runtime recognition
evidence lives with the concrete backend in *SpeechOnnxNemotronStt RecognitionSubsystem Design* and its
companion verification.

#### Unit Design Documents

The session coordinates several units, each documented in its own file under
`recognition-subsystem/`: *SpeechRecognizerEngine* (the engine that leases the backend and
creates sessions), *RecognitionBackend* (`IRecognitionBackend`, `IRecognitionBackendFactory`,
`DefaultRecognitionBackendFactory`), *RecognitionResultBuffer*, *DedicatedWorker*,
*AudioFrameResampler*, *UnavailableSpeechRecognizerEngine* and *UnavailableRecognitionSession* (the
always-obtainable honest fallbacks), and the exception types *SpeechRecognizerUnavailableException*,
*RecognitionEngineBusyException*, and *RecognitionSessionFaultedException* (the fault type surfaced
through `GetResultsAsync`). The session's whole job is to move audio from the converter into the
backend on the right thread and buffer the results back out; see *RecognitionSession*.
