package Speech_SpeechModelDescriptor {
    private import SoftwareItemMetadata::*;
    private import Speech_SpeechModelContract::*;
    private import Speech_SpeechModelDescriptorEnums::*;
    private import ScalarValues::*;

    part def SpeechModelDescriptor {
        doc /* Immutable catalog read-model pairing one ISpeechModel with its current SpeechModelState, whether an
             * update is available for an installed model and, when the install state could not be read, the reason,
             * plus Id/DisplayName/Role passthrough properties. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.Speech/ModelManagementSubsystem/SpeechModelDescriptor.cs");
            testFiles = ("test/DemaConsulting.Speech.Tests/ModelManagementSubsystem/SpeechModelDescriptorTests.cs");
            designFiles = ("docs/design/speech/model-management-subsystem/speech-model-descriptor.md");
            verificationFiles = ("docs/verification/speech/model-management-subsystem/speech-model-descriptor.md");
            requirementFiles = ("docs/reqstream/speech/model-management-subsystem/speech-model-descriptor.yaml");
        }

        attribute 'state' : Speech_SpeechModelDescriptorEnums::SpeechModelState;
        attribute isUpdateAvailable : Boolean;
        attribute unavailableReason : String [0..1];
        attribute id : String;
        attribute displayName : String;
        attribute role : Speech_SpeechModelDescriptorEnums::SpeechModelRole;
        attribute licenseName : String;
        attribute licenseUrl : String [0..1];

        // Pairs a model contract with its role and state enumerations.
        dependency SpeechModelDescriptor to SpeechModelContract;
        dependency SpeechModelDescriptor to SpeechModelDescriptorEnums;
    }
}
