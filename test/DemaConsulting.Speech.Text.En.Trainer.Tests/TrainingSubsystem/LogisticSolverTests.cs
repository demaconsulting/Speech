using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="LogisticSolver"/>: that it reaches the one optimum of the regularized objective, that it
///     reports honestly when it does not, and that its result is the same bits every time and on every platform.
/// </summary>
public sealed class LogisticSolverTests
{
    /// <summary>A tolerance tight enough that the weights of a tiny problem are the optimum to about six digits (the line search cannot tell a smaller gradient from rounding noise).</summary>
    private const double Tight = 1e-6;

    /// <summary>The tolerance of the generated problem of forty rows, which the objective's rounding noise keeps from going much below this.</summary>
    private const double GoldenTolerance = 1e-5;

    /// <summary>The bits of the weights of <see cref="GoldenProblem"/>, solved to <see cref="GoldenTolerance"/>; a tripwire for any platform whose arithmetic differs.</summary>
    private static readonly long[] GoldenBits =
    [
        4597901769942853920L,
        -4634096446677029952L,
        -4615533701358586869L,
        -4633211807483384962L,
        4598948513934934937L,
        -4621349934269636666L,
        4603282723135878626L,
        4599540485515548836L,
        4600267054636435119L,
        -4615944824027952669L,
        4589765863123064380L,
        -4624178287661103425L,
    ];

    /// <summary>Proves a one-parameter problem reaches the point where the gradient <c>-1 / (1 + e^w) + w</c> is zero.</summary>
    [Fact]
    public void LogisticSolver_Solve_SingleParameter_ReachesTheAnalyticStationaryPoint()
    {
        // Arrange: one row, the correct candidate carries the only parameter, strength 1
        LogisticRow[] rows = [new([[0], []], [0.0, 0.0], 0, 1.0)];

        // Act
        var solution = LogisticSolver.Solve(rows, [1.0], 1000, Tight);

        // Assert: the stationary condition of the objective, with the framework's own exponential
        var w = solution.Weights[0];
        Assert.True(solution.Converged, $"{solution.Stop} {solution.Iterations} {solution.MaxGradient}");
        Assert.InRange(w, 0.40, 0.41);
        Assert.Equal(0.0, (-1.0 / (1.0 + Math.Exp(w))) + w, 5);
    }

    /// <summary>Proves an offset on the candidates shifts the optimum the way the stationary condition says.</summary>
    [Fact]
    public void LogisticSolver_Solve_OffsetOnTheCorrectCandidate_ShiftsTheStationaryPoint()
    {
        // Arrange: the same problem with the correct candidate already favored by 2 (so less weight is needed)
        LogisticRow[] plain = [new([[0], []], [0.0, 0.0], 0, 1.0)];
        LogisticRow[] offset = [new([[0], []], [2.0, 0.0], 0, 1.0)];

        // Act
        var without = LogisticSolver.Solve(plain, [1.0], 1000, Tight).Weights[0];
        var with = LogisticSolver.Solve(offset, [1.0], 1000, Tight).Weights[0];

        // Assert: the gradient of the shifted problem is zero at its solution, and the shift made the weight smaller
        Assert.Equal(0.0, (-1.0 / (1.0 + Math.Exp(with + 2.0))) + with, 5);
        Assert.True(with < without);
    }

    /// <summary>Proves a parameter listed twice in a candidate counts twice, as a feature that occurs twice does at run time.</summary>
    [Fact]
    public void LogisticSolver_Solve_RepeatedParameter_CountsOncePerOccurrence()
    {
        // Arrange: the parameter appears twice in the correct candidate, so its score is 2w
        LogisticRow[] rows = [new([[0, 0], []], [0.0, 0.0], 0, 1.0)];

        // Act
        var w = LogisticSolver.Solve(rows, [1.0], 1000, Tight).Weights[0];

        // Assert: the stationary condition of f(w) = log(1 + e^(-2w)) + w^2 / 2
        Assert.Equal(0.0, (-2.0 / (1.0 + Math.Exp(2 * w))) + w, 5);
    }

    /// <summary>Proves a row of weight three is the same as three identical rows.</summary>
    [Fact]
    public void LogisticSolver_Solve_RowWeight_EqualsRepeatingTheRow()
    {
        // Arrange
        int[][] candidates = [[0, 1], [1, 2], [2]];
        LogisticRow[] weighted = [new(candidates, [0.0, 0.0, 0.0], 1, 3.0), new([[0], [2], []], [0.0, 0.0, 0.0], 2, 1.0)];
        LogisticRow[] repeated = [.. Enumerable.Repeat(new LogisticRow(candidates, [0.0, 0.0, 0.0], 1, 1.0), 3), new([[0], [2], []], [0.0, 0.0, 0.0], 2, 1.0)];

        // Act
        var one = LogisticSolver.Solve(weighted, [0.5, 1.0, 0.3], 2000, Tight).Weights;
        var many = LogisticSolver.Solve(repeated, [0.5, 1.0, 0.3], 2000, Tight).Weights;

        // Assert
        for (var j = 0; j < one.Length; j++)
        {
            Assert.Equal(one[j], many[j], 4);
        }
    }

    /// <summary>Proves that on a generated multi-class problem the returned weights have a vanishing gradient, computed independently.</summary>
    [Fact]
    public void LogisticSolver_Solve_GeneratedProblem_HasVanishingGradientAtTheSolution()
    {
        // Arrange
        var (rows, lambdas) = GoldenProblem();

        // Act
        var solution = LogisticSolver.Solve(rows, lambdas, 5000, GoldenTolerance);

        // Assert: an independent gradient, with the framework's exponential and logarithm
        Assert.True(solution.Converged, $"{solution.Stop} {solution.Iterations} {solution.MaxGradient}");
        var gradient = ReferenceGradient(rows, lambdas, solution.Weights);
        Assert.True(gradient.Max(Math.Abs) < 10 * GoldenTolerance, $"largest gradient {gradient.Max(Math.Abs)}");
        Assert.True(solution.MaxGradient < GoldenTolerance);
        Assert.Equal(solution.Objective, LogisticSolver.Objective(rows, solution.Weights, lambdas), 9);
    }

    /// <summary>Proves the optimum is a minimum: no small change of any weight lowers the objective.</summary>
    [Fact]
    public void LogisticSolver_Objective_AtTheSolution_IsNotLargerThanAtNeighbors()
    {
        // Arrange
        var (rows, lambdas) = GoldenProblem();
        var best = LogisticSolver.Solve(rows, lambdas, 5000, GoldenTolerance).Weights;
        var at = LogisticSolver.Objective(rows, best, lambdas);

        // Act / Assert: both signs of a step along every coordinate
        for (var j = 0; j < best.Length; j++)
        {
            foreach (var step in new[] { -0.05, 0.05 })
            {
                var moved = (double[])best.Clone();
                moved[j] += step;
                Assert.True(LogisticSolver.Objective(rows, moved, lambdas) > at, $"parameter {j}, step {step}");
            }
        }
    }

    /// <summary>Proves a stronger penalty shrinks a weight and a weaker one lets it grow.</summary>
    [Fact]
    public void LogisticSolver_Solve_StrongerRegularization_ShrinksTheWeight()
    {
        // Arrange
        LogisticRow[] rows = [new([[0], []], [0.0, 0.0], 0, 1.0), new([[0], []], [0.0, 0.0], 0, 1.0)];

        // Act
        var loose = LogisticSolver.Solve(rows, [0.01], 2000, Tight).Weights[0];
        var middle = LogisticSolver.Solve(rows, [1.0], 2000, Tight).Weights[0];
        var strict = LogisticSolver.Solve(rows, [100.0], 2000, Tight).Weights[0];

        // Assert
        Assert.True(loose > middle);
        Assert.True(middle > strict);
        Assert.True(strict > 0);
    }

    /// <summary>Proves a problem without rows has the zero vector as its optimum and converges at once.</summary>
    [Fact]
    public void LogisticSolver_Solve_NoRows_ReturnsZeroWeights()
    {
        // Arrange / Act
        var solution = LogisticSolver.Solve([], [0.5, 2.0, 1.0], 10, 1e-4);

        // Assert
        Assert.True(solution.Converged, $"{solution.Stop} {solution.Iterations} {solution.MaxGradient}");
        Assert.Equal(0, solution.Iterations);
        Assert.All(solution.Weights, weight => Assert.Equal(0.0, weight));
    }

    /// <summary>Proves a problem without any parameter converges with an empty vector.</summary>
    [Fact]
    public void LogisticSolver_Solve_NoParameters_ConvergesWithAnEmptyVector()
    {
        // Arrange: candidates without parameters, only offsets
        LogisticRow[] rows = [new([[], []], [1.0, 0.0], 0, 1.0)];

        // Act
        var solution = LogisticSolver.Solve(rows, [], 10, 1e-4);

        // Assert
        Assert.True(solution.Converged, $"{solution.Stop} {solution.Iterations} {solution.MaxGradient}");
        Assert.Empty(solution.Weights);
    }

    /// <summary>Proves that reaching the iteration limit before the tolerance is reported, not hidden.</summary>
    [Fact]
    public void LogisticSolver_Solve_IterationLimit_ReportsNotConverged()
    {
        // Arrange
        var (rows, lambdas) = GoldenProblem();

        // Act
        var solution = LogisticSolver.Solve(rows, lambdas, 1, 1e-12);

        // Assert
        Assert.False(solution.Converged);
        Assert.Equal(SolverStop.IterationLimit, solution.Stop);
        Assert.Equal(1, solution.Iterations);
        Assert.True(solution.MaxGradient >= 1e-12);
    }

    /// <summary>Proves that a problem on a scale where no step length decreases the objective stops with no progress instead of looping.</summary>
    [Fact]
    public void LogisticSolver_Solve_ImpossibleScale_ReportsNoProgress()
    {
        // Arrange: a row so heavy that the curvature bound the line search may use is far too small
        LogisticRow[] rows = [new([[0], []], [0.0, 0.0], 0, 1e15)];

        // Act
        var solution = LogisticSolver.Solve(rows, [1.0], 1000, 1e-4);

        // Assert
        Assert.False(solution.Converged);
        Assert.Equal(SolverStop.NoProgress, solution.Stop);
    }

    /// <summary>Proves the same problem solved twice gives the same bits, and so does a rebuilt copy of the rows.</summary>
    [Fact]
    public void LogisticSolver_Solve_SameProblemTwice_GivesIdenticalBits()
    {
        // Arrange
        var (rows, lambdas) = GoldenProblem();
        var (copy, copyLambdas) = GoldenProblem();

        // Act
        var first = LogisticSolver.Solve(rows, lambdas, 400, 1e-4);
        var second = LogisticSolver.Solve(copy, copyLambdas, 400, 1e-4);

        // Assert
        Assert.Equal(Bits(first.Weights), Bits(second.Weights));
        Assert.Equal(first.Iterations, second.Iterations);
        Assert.Equal(BitConverter.DoubleToInt64Bits(first.Objective), BitConverter.DoubleToInt64Bits(second.Objective));
    }

    /// <summary>
    ///     Proves the solution of a fixed problem has exactly the recorded bits: a tripwire that shows at once, in the
    ///     continuous integration matrix, if an operating system or processor computes the solver differently.
    /// </summary>
    [Fact]
    public void LogisticSolver_Solve_GoldenProblem_GivesTheRecordedBits()
    {
        // Arrange
        var (rows, lambdas) = GoldenProblem();

        // Act
        var solution = LogisticSolver.Solve(rows, lambdas, 5000, GoldenTolerance);

        // Assert
        Assert.True(solution.Converged, $"{solution.Stop} {solution.Iterations} {solution.MaxGradient}");
        Assert.Equal(GoldenBits, Bits(solution.Weights));
    }

    /// <summary>Proves malformed input is rejected before any work.</summary>
    [Fact]
    public void LogisticSolver_Solve_MalformedInput_Throws()
    {
        // Arrange
        LogisticRow Good() => new([[0], []], [0.0, 0.0], 0, 1.0);

        // Act / Assert: arguments
        Assert.Throws<ArgumentNullException>(() => LogisticSolver.Solve(null!, [1.0], 10, 1e-4));
        Assert.Throws<ArgumentNullException>(() => LogisticSolver.Solve([Good()], null!, 10, 1e-4));
        Assert.Throws<ArgumentOutOfRangeException>(() => LogisticSolver.Solve([Good()], [1.0], 0, 1e-4));
        Assert.Throws<ArgumentOutOfRangeException>(() => LogisticSolver.Solve([Good()], [1.0], 10, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => LogisticSolver.Solve([Good()], [1.0], 10, double.NaN));

        // Act / Assert: strengths
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([Good()], [0.0], 10, 1e-4));
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([Good()], [-1.0], 10, 1e-4));
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([Good()], [double.PositiveInfinity], 10, 1e-4));

        // Act / Assert: rows
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([new([], [], 0, 1.0)], [1.0], 10, 1e-4));
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([new([[0], []], [0.0], 0, 1.0)], [1.0], 10, 1e-4));
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([new([[0], []], [0.0, 0.0], 2, 1.0)], [1.0], 10, 1e-4));
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([new([[0], []], [0.0, 0.0], -1, 1.0)], [1.0], 10, 1e-4));
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([new([[0], []], [0.0, 0.0], 0, 0.0)], [1.0], 10, 1e-4));
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([new([[0], []], [0.0, 0.0], 0, double.NaN)], [1.0], 10, 1e-4));
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([new([[0], []], [double.NaN, 0.0], 0, 1.0)], [1.0], 10, 1e-4));
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([new([[1], []], [0.0, 0.0], 0, 1.0)], [1.0], 10, 1e-4));
        Assert.Throws<ArgumentException>(() => LogisticSolver.Solve([new([[-1], []], [0.0, 0.0], 0, 1.0)], [1.0], 10, 1e-4));
    }

    /// <summary>
    ///     Builds a fixed multi-class problem from an integer generator, so its rows are the same on every platform: 12
    ///     parameters, 40 rows of three candidates with three parameters each, offsets on the first candidate, and row
    ///     weights of 1 or 3.
    /// </summary>
    /// <returns>The rows and the strengths of the parameters.</returns>
    private static (LogisticRow[] Rows, double[] Lambdas) GoldenProblem()
    {
        // A small integer generator keeps the problem free of any library random source
        var state = 12345u;
        int Next(int bound)
        {
            state = unchecked((state * 1664525u) + 1013904223u);
            return (int)((state >> 8) % (uint)bound);
        }

        const int Parameters = 12;
        var strengths = new[] { 0.5, 1.0, 0.3 };
        var lambdas = Enumerable.Range(0, Parameters).Select(j => strengths[j % 3]).ToArray();
        var rows = new LogisticRow[40];
        for (var r = 0; r < rows.Length; r++)
        {
            var candidates = new int[3][];
            for (var c = 0; c < 3; c++)
            {
                // Each candidate has three parameters, one of them biased towards the candidate's own slice
                candidates[c] = [(c * 4) + Next(4), Next(Parameters), Next(Parameters)];
            }

            rows[r] = new LogisticRow(candidates, [0.25, 0.0, -0.25], Next(3), Next(4) == 0 ? 3.0 : 1.0);
        }

        return (rows, lambdas);
    }

    /// <summary>
    ///     Computes the gradient of the regularized objective independently of the solver, with the framework's math.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="lambdas">The strengths.</param>
    /// <param name="w">The weights.</param>
    /// <returns>The gradient.</returns>
    private static double[] ReferenceGradient(LogisticRow[] rows, double[] lambdas, double[] w)
    {
        var gradient = new double[w.Length];
        foreach (var row in rows)
        {
            var scores = row.Params.Select((parameters, c) => row.Offsets[c] + parameters.Sum(p => w[p])).ToArray();
            var sum = scores.Sum(Math.Exp);
            for (var c = 0; c < scores.Length; c++)
            {
                var d = row.Weight * ((Math.Exp(scores[c]) / sum) - (c == row.Gold ? 1.0 : 0.0));
                foreach (var p in row.Params[c])
                {
                    gradient[p] += d;
                }
            }
        }

        for (var j = 0; j < w.Length; j++)
        {
            gradient[j] += lambdas[j] * w[j];
        }

        return gradient;
    }

    /// <summary>
    ///     Gets the IEEE bit patterns of a weight vector.
    /// </summary>
    /// <param name="weights">The weights.</param>
    /// <returns>The bits of each weight.</returns>
    private static long[] Bits(double[] weights) => [.. weights.Select(BitConverter.DoubleToInt64Bits)];
}
