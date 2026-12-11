package SpeechTextEn_LogisticSolver {
    private import SoftwareItemMetadata::*;
    private import SpeechTextEn_DeterministicMath::*;

    part def LogisticSolver {
        doc /* Deterministic minimizer of the L2-regularized, weighted negative log-likelihood of a
             * candidate-restricted multinomial logistic regression (candidates with parameter lists, fixed offsets,
             * a correct candidate and a row weight): accelerated gradient descent from zero with a backtracking line
             * search, momentum restart, a gradient tolerance and an iteration cap, in a fixed evaluation order with
             * only basic arithmetic and the deterministic exponential and logarithm, so that the same rows give the
             * same bits on every platform. It reports why it stopped (converged, iteration limit, no progress). Also
             * holds the LogisticRow, SolverStop and LogisticSolution values. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/LogisticSolver.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/LogisticSolverTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/logistic-solver.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/logistic-solver.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/logistic-solver.yaml");
        }

        // Evaluates the objective and its gradient with the exponential and logarithm that do not depend on the
        // platform's math library.
        dependency LogisticSolver to DeterministicMath;
    }
}
