package Speech_SpeechModelStore {
    private import SoftwareItemMetadata::*;
    private import Speech_ModelStoreLock::*;
    private import Speech_SpeechModelStoreException::*;
    private import Speech_SpeechModelStoreOptions::*;

    part def SpeechModelStore {
        doc /* Per-user speech model storage under a resolved root directory: every installed bundle lives complete in
             * its own bundles/{folder}, an active-bundle.json pointer (replaced atomically) names the active bundle and
             * the previous one, earlier-version current/ installs are resolved in place and never modified, installs
             * are staged in .tmp/{guid} and published before the pointer flips, stale installs are detected from the
             * pins recorded in each bundle manifest, the previous bundle is retained and older ones are pruned best
             * effort, skipping a bundle found in use (cleanup can also remove the previous bundle on request), a pointer naming a
             * missing or incomplete bundle recovers to the previous bundle, the earlier-version install or the newest
             * complete bundle and is repaired by the next writer, a bundle counts as complete only with a well-formed
             * manifest, a locked pointer is
             * retried briefly and then reported rather than read as absent, writers take the cross-process model lock,
             * and uninstall removes every bundle, completeness markers first (superseded bundles, then the previous and
             * the active one) and the pointer last, so a failure never leaves a surprise older install
             * (with awaitable UninstallAsync/CleanUpLeftoversAsync forms). A .partial directory per model keeps
             * interrupted-download bytes between attempts; cleanup keeps it, and uninstall and a completed install
             * remove it. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech/ModelManagementSubsystem/SpeechModelStore.cs");
            testFiles = ("test/DemaConsulting.Speech.Tests/ModelManagementSubsystem/SpeechModelStoreTests.cs");
            designFiles = ("docs/design/speech/model-management-subsystem/speech-model-store.md");
            verificationFiles = ("docs/verification/speech/model-management-subsystem/speech-model-store.md");
            requirementFiles = ("docs/reqstream/speech/model-management-subsystem/speech-model-store.yaml");
        }

        // Applies the store options for its root location and raises store exceptions on failure.
        dependency SpeechModelStore to SpeechModelStoreException;
        dependency SpeechModelStore to SpeechModelStoreOptions;

        // Serializes writers of one model across instances and processes.
        dependency SpeechModelStore to ModelStoreLock;
    }
}
