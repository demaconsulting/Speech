### LogisticSolver Verification

#### Verification Approach

`LogisticSolver` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/LogisticSolverTests.cs`. The evidence has three
kinds. Small problems have an analytic answer: for a single parameter in a correct candidate with strength 1 the optimum
is the point where `-1 / (1 + e^w) + w` is zero, and the tests check that stationary condition with the framework's own
exponential, for a plain row, a row with an offset and a row with a repeated parameter. A generated multi-class problem
(12 parameters, 40 rows of three candidates with three parameters each, offsets on the candidates, row weights 1 or 3,
built from a small integer generator so that it is the same on every platform) has its gradient recomputed by the test
independently of the solver, with the framework's `Math.Exp`, and its objective compared with the neighbors of the
solution along every coordinate. Last, the bits of the solution of that generated problem are recorded in the test as a
tripwire for any platform whose arithmetic differs. Nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline, on every operating system of the build matrix
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: the unit is a pure function; every test builds its own rows
- **Tolerances**: the small problems are solved to a gradient tolerance of `1e-6` and the generated one to `1e-5`, which
  is about what the rounding noise of the objective allows

#### Acceptance Criteria

- **Optimum**: the returned weight of the one-parameter problem lies in 0.40 to 0.41 and satisfies the stationary
  condition to 5 decimals; the generated problem converges, an independent gradient is below ten times the tolerance,
  the reported gradient is below the tolerance and the reported objective equals `Objective` to 9 decimals; and every
  step of 0.05 in either direction of any one weight gives a greater objective.
- **Offsets**: an offset of 2 on the correct candidate satisfies the shifted stationary condition and gives a smaller
  weight than without it.
- **Repeated parameters**: a parameter listed twice in the correct candidate satisfies the stationary condition of a
  score of `2w`.
- **Row weights**: a row of weight 3 gives the same weights, to 4 decimals, as three identical rows.
- **Regularization**: strengths 0.01, 1 and 100 on the same rows give strictly decreasing, positive weights.
- **Empty problem**: no rows gives zero weights, 0 iterations and `Converged`; no parameters gives an empty vector and
  `Converged`.
- **Stop reason**: an iteration limit of 1 with a tolerance of `1e-12` gives `IterationLimit`, 1 iteration, not
  converged and a gradient at or above the tolerance; a row of weight `1e15` gives `NoProgress` and not converged.
- **Bit exactness**: two solutions of the same problem built twice have equal weight bits, equal iteration counts and
  equal objective bits; the generated problem's weights equal the twelve recorded 64-bit patterns.
- **Input validation**: each of the malformed inputs listed under the scenario throws the exception type given.

#### Test Scenarios

##### Optimum

**Tests**: `LogisticSolver_Solve_SingleParameter_ReachesTheAnalyticStationaryPoint`,
`LogisticSolver_Solve_GeneratedProblem_HasVanishingGradientAtTheSolution`,
`LogisticSolver_Objective_AtTheSolution_IsNotLargerThanAtNeighbors`

The one-parameter problem has a closed-form condition. The generated problem is solved and the test computes the
gradient again from the returned weights; because the objective is convex a vanishing gradient is the minimum, and the
neighbor test confirms it for both signs of a step along every one of the 12 coordinates.

##### Offsets

**Test**: `LogisticSolver_Solve_OffsetOnTheCorrectCandidate_ShiftsTheStationaryPoint`

##### Repeated parameters

**Test**: `LogisticSolver_Solve_RepeatedParameter_CountsOncePerOccurrence`

##### Row weights

**Test**: `LogisticSolver_Solve_RowWeight_EqualsRepeatingTheRow`

A problem with a weighted row and the same problem with that row repeated three times are solved to `1e-6`.

##### Regularization

**Test**: `LogisticSolver_Solve_StrongerRegularization_ShrinksTheWeight`

##### Empty problem

**Tests**: `LogisticSolver_Solve_NoRows_ReturnsZeroWeights`,
`LogisticSolver_Solve_NoParameters_ConvergesWithAnEmptyVector`

##### Stop reason

**Tests**: `LogisticSolver_Solve_IterationLimit_ReportsNotConverged`,
`LogisticSolver_Solve_ImpossibleScale_ReportsNoProgress`

The convergence outcome is asserted by the optimum and empty-problem scenarios. The iteration limit is made to bind with
a limit of 1 and an unreachable tolerance. The no-progress outcome is produced by a row so heavy that the curvature
bound the line search may use is far too small.

##### Bit exactness

**Tests**: `LogisticSolver_Solve_SameProblemTwice_GivesIdenticalBits`,
`LogisticSolver_Solve_GoldenProblem_GivesTheRecordedBits`

The problem is built twice and solved twice with a limit of 400 steps; the bits agree. The golden test solves the
generated problem to `1e-5` and compares the bits of all twelve weights with the recorded constants. The recorded
constants are a property of the algorithm and of the exact arithmetic: a deliberate change of the solver changes them
and needs a new recording; an accidental difference on one operating system fails that system's build.

##### Input validation

**Test**: `LogisticSolver_Solve_MalformedInput_Throws`

A null rows or strengths argument throws `ArgumentNullException`; an iteration limit of 0 and a tolerance of 0 or not a
number throw `ArgumentOutOfRangeException`; a strength of 0, negative or infinite, a row without a candidate, offsets
that do not match the candidates, a gold candidate of 2 among two candidates or of -1, a weight of 0 or not a number, an
offset that is not a number, and a parameter index of 1 in a vector of one or of -1 throw `ArgumentException`.
