### SpeechModelStoreException

**Purpose**: Signal that an explicit, user-invoked `SpeechModelStore` operation - an uninstall, or a writer that could
not take the model's lock or switch the active-bundle pointer - could not complete.

**Data Model**: No additional fields beyond the standard `Exception` base members.

**Key Methods**: Standard three-constructor exception pattern (default message, custom message,
message with inner exception).

**Error Handling**: This type is itself the error-handling mechanism. Per this library's
"nothing throws at composition" decision, it is never thrown by construction, install-state
queries, or catalog enumeration - only by an explicit `Uninstall` call whose bundle folders
cannot be removed (most commonly because another process still holds an open file handle into one, seen on
Windows), by a writer that waited the bounded time for another process or instance that is installing or modifying
the same model, or by a pointer that could not be replaced. `SpeechModelDownloader` reports the latter two as
`SpeechModelDownloadOutcome.IoFailure` instead of throwing.

**Dependencies**: `Exception`.

**Callers**: `SpeechModelStore` (`Uninstall`, `RollBack`, the pointer write and the writer lock), `ModelStoreLock`.
