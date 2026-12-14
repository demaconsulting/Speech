package Speech_ModelStoreLock {
    private import SoftwareItemMetadata::*;
    private import Speech_SpeechModelStoreException::*;

    part def ModelStoreLock {
        doc /* Internal cross-process writer lock of one model: an exclusive open of the model's .lock file that the
             * operating system releases when its holder ends, with a bounded wait, cancellation and a clear
             * SpeechModelStoreException when another process or instance keeps the lock. Readers never take it. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech/ModelManagementSubsystem/ModelStoreLock.cs");
            testFiles = ("test/DemaConsulting.Speech.Tests/ModelManagementSubsystem/ModelStoreLockTests.cs");
            designFiles = ("docs/design/speech/model-management-subsystem/model-store-lock.md");
            verificationFiles = ("docs/verification/speech/model-management-subsystem/model-store-lock.md");
            requirementFiles = ("docs/reqstream/speech/model-management-subsystem/model-store-lock.yaml");
        }

        // Reports a busy or unusable lock as a store exception.
        dependency ModelStoreLock to SpeechModelStoreException;
    }
}
