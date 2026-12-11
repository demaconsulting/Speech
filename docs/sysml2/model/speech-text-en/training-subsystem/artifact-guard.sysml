package SpeechTextEn_ArtifactGuard {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_LeakageChecker::*;

    part def ArtifactGuard {
        doc /* The one rule that decides, for every command of the Text.En trainer, whether a run is the committed run,
             * which may write the committed artifacts (the model, the training record, the concept prior, the pins and
             * the evaluation records), or an experiment, which may not: a run that writes nothing committed is free, a
             * run that writes a committed artifact has no input other than the committed one and writes committed
             * artifacts only, and a command without a committed run writes none; and every write destination of every
             * command is exactly the committed destination of its kind or entirely outside the repository working tree.
             * Holds CommittedArtifacts (the committed locations derived from the data folder, the layout check, the
             * working tree root and the comparison of paths as full paths with links resolved) and RunScope (the writes
             * and inputs of one run and the authorization). */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/ArtifactGuard.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/ArtifactGuardTests.cs", "test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/WriteDestinationTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/artifact-guard.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/artifact-guard.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/artifact-guard.yaml");
        }

        // Resolves every link of a path with the real-path helper of the leakage checker.
        dependency ArtifactGuard to LeakageChecker;
    }
}
