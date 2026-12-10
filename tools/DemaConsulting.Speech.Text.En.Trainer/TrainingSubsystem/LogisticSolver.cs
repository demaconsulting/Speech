namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     One training example of a candidate-restricted multinomial logistic regression: a set of candidates, the
///     parameters each candidate's score is built from, and which candidate is correct.
/// </summary>
/// <remarks>
///     The score of candidate <c>c</c> is <c>Offsets[c]</c> plus the sum of <c>w[p]</c> over the entries <c>p</c> of
///     <c>Params[c]</c>; a parameter listed twice is counted twice, which is how a feature that occurs twice in a sentence
///     counts twice at run time. The row's contribution to the loss is its weight times the negative log of the softmax
///     probability of the correct candidate. A record whose arrays are owned by the caller and must not be changed while a
///     solver reads them.
/// </remarks>
/// <param name="Params">The parameter indexes of each candidate, one array per candidate; repeats count once per occurrence.</param>
/// <param name="Offsets">A fixed score added to each candidate (such as the frozen prior); one per candidate, finite.</param>
/// <param name="Gold">The position of the correct candidate.</param>
/// <param name="Weight">How much the row counts; finite and greater than zero.</param>
internal sealed record LogisticRow(int[][] Params, double[] Offsets, int Gold, double Weight);

/// <summary>
///     Why the solver stopped.
/// </summary>
internal enum SolverStop
{
    /// <summary>The largest absolute gradient component of the returned weights is below the tolerance: the optimum is reached to that tolerance.</summary>
    Converged,

    /// <summary>The iteration limit was reached with the gradient still at or above the tolerance.</summary>
    IterationLimit,

    /// <summary>
    ///     No step length gave a decrease (the line search needed a curvature bound beyond any usable value), so the
    ///     iteration cannot move; the returned weights are the last accepted point.
    /// </summary>
    NoProgress,
}

/// <summary>
///     The outcome of one solver run.
/// </summary>
/// <param name="Weights">The weights; the point whose gradient <paramref name="MaxGradient"/> measures.</param>
/// <param name="Stop">Why the solver stopped.</param>
/// <param name="Iterations">The number of accepted steps taken.</param>
/// <param name="MaxGradient">The largest absolute gradient component of the regularized objective at <paramref name="Weights"/>.</param>
/// <param name="Objective">The regularized objective (weighted negative log-likelihood plus the L2 penalty) at <paramref name="Weights"/>.</param>
internal sealed record LogisticSolution(double[] Weights, SolverStop Stop, int Iterations, double MaxGradient, double Objective)
{
    /// <summary>Gets a value indicating whether the weights meet the tolerance the solver was asked for.</summary>
    public bool Converged => Stop == SolverStop.Converged;
}

/// <summary>
///     Minimizes the L2-regularized, weighted negative log-likelihood of a candidate-restricted multinomial logistic
///     regression, deterministically.
/// </summary>
/// <remarks>
///     <para>
///     <b>Why this exists.</b> The per-headword trainer must give the same weights for the same rows on every machine and
///     must make a headword's weights depend on nothing but that headword's rows. A convex objective with a strictly
///     positive penalty has exactly one minimum, so a solver that reaches it is independent of the order the rows were
///     visited and of any random seed; there is no seed here at all. The minimum is reached to a documented tolerance by a
///     fixed algorithm, so the same input gives the same bits.
///     </para>
///     <para>
///     <b>Algorithm.</b> Accelerated gradient descent (Nesterov momentum) from the zero vector. Each iteration evaluates the
///     objective and its gradient at the extrapolated point <c>y</c>, then tries the step <c>y - g / L</c>; the curvature bound
///     <c>L</c> starts at 1, is doubled until the step satisfies the sufficient-decrease condition
///     <c>f(x') &lt;= f(y) - |g|^2 / (2 L) + slack</c>, and is relaxed by 0.7 (never below 0.001) after each accepted step. The
///     momentum restarts (no extrapolation, momentum counter back to 1) whenever the objective rose. The solver stops when the
///     largest absolute gradient component at <c>y</c> is below the tolerance (and returns <c>y</c>, the point the
///     certificate is about), when the iteration limit is reached, or when the line search needs <c>L</c> above 1e12.
///     </para>
///     <para>
///     <b>Determinism.</b> Only addition, subtraction, multiplication, division, <see cref="Math.Sqrt(double)"/>,
///     <see cref="Math.Abs(double)"/>, <see cref="Math.Max(double, double)"/> and <see cref="DeterministicMath"/> are
///     used, all on <see cref="double"/>, in a fixed order: rows in the given order, candidates in order, parameters in the
///     order listed, the penalty in parameter order. There is no multithreading and no explicit fused multiply-add. The
///     objective and its gradient come from one shared routine, so the objective the line search compares is
///     bit-identical whichever call computed it. Callers must pass the rows and the parameters in a canonical
///     order of their own (the trainer sorts both by content).
///     </para>
///     <para>
///     Stateless and thread-safe; each call allocates its own work arrays.
///     </para>
/// </remarks>
internal static class LogisticSolver
{
    /// <summary>The curvature bound above which the line search gives up.</summary>
    private const double MaxCurvature = 1e12;

    /// <summary>The factor the curvature bound shrinks by after an accepted step, so the next search starts optimistic.</summary>
    private const double CurvatureDecay = 0.7;

    /// <summary>The smallest curvature bound the relaxation reaches.</summary>
    private const double MinCurvature = 1e-3;

    /// <summary>
    ///     The relative slack of the sufficient-decrease test: a few units in the last place of the objective, so that the
    ///     rounding of two evaluations of nearly equal objectives cannot reject a good step. It bounds how small a gradient the
    ///     line search can tell from noise (about 1e-7 for a problem of a few rows, 1e-5 for thousands).
    /// </summary>
    private const double DecreaseSlack = 4e-15;

    /// <summary>
    ///     Finds the weights that minimize the regularized objective.
    /// </summary>
    /// <param name="rows">The training rows. Must not be null; may be empty (every weight is then zero).</param>
    /// <param name="lambdas">The L2 strength of each parameter; its length is the number of parameters; every strength finite and greater than zero.</param>
    /// <param name="maxIterations">The most accepted steps, at least 1.</param>
    /// <param name="tolerance">The largest absolute gradient component accepted as converged; finite and greater than zero.</param>
    /// <returns>The solution, with the reason the solver stopped; the caller decides whether a solution that did not converge is acceptable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> or <paramref name="lambdas"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxIterations"/> or <paramref name="tolerance"/> is out of range.</exception>
    /// <exception cref="ArgumentException">A strength is not positive and finite, or a row is malformed (no candidate, a gold outside the candidates, mismatched offsets, a parameter outside the vector, a weight that is not positive and finite, an offset that is not finite).</exception>
    /// <exception cref="InvalidOperationException">The objective became infinite or not a number (a defect in the input scale, never a data condition).</exception>
    public static LogisticSolution Solve(IReadOnlyList<LogisticRow> rows, double[] lambdas, int maxIterations, double tolerance)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(lambdas);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxIterations, 1);
        if (!double.IsFinite(tolerance) || tolerance <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be finite and greater than zero.");
        }

        // Validate once, then work on an array so the inner loops do no interface calls.
        var data = Validate(rows, lambdas, out var widest);
        var count = lambdas.Length;
        var work = new Work(widest);
        var x = new double[count];
        var y = new double[count];
        var next = new double[count];
        var gradient = new double[count];

        // The accelerated iteration, from zero.
        var momentum = 1.0;
        var curvature = 1.0;
        var previous = double.PositiveInfinity;
        for (var iteration = 0; iteration < maxIterations; iteration++)
        {
            var atY = Evaluate(data, y, lambdas, gradient, work);
            var largest = LargestAbsolute(gradient, out var squares);
            if (largest < tolerance)
            {
                return new LogisticSolution(y, SolverStop.Converged, iteration, largest, atY);
            }

            // Backtracking line search: double the curvature bound until the step decreases the objective enough.
            var slack = DecreaseSlack * (1.0 + Math.Abs(atY));
            double atNext;
            while (true)
            {
                for (var j = 0; j < count; j++)
                {
                    next[j] = y[j] - (gradient[j] / curvature);
                }

                atNext = Evaluate(data, next, lambdas, null, work);
                if (atNext <= atY - (squares / (2 * curvature)) + slack)
                {
                    break;
                }

                curvature *= 2;
                if (curvature > MaxCurvature)
                {
                    return new LogisticSolution(y, SolverStop.NoProgress, iteration, largest, atY);
                }
            }

            // Momentum, restarted when the objective rose over the previous accepted point.
            var momentumNext = (1 + Math.Sqrt(1 + (4 * momentum * momentum))) / 2;
            var rose = atNext > previous;
            var beta = rose ? 0.0 : (momentum - 1) / momentumNext;
            momentumNext = rose ? 1.0 : momentumNext;
            for (var j = 0; j < count; j++)
            {
                y[j] = next[j] + (beta * (next[j] - x[j]));
            }

            Array.Copy(next, x, count);
            previous = atNext;
            momentum = momentumNext;
            curvature = Math.Max(curvature * CurvatureDecay, MinCurvature);
        }

        // The limit was reached: the last accepted point may still meet the tolerance, so measure it.
        var final = Evaluate(data, x, lambdas, gradient, work);
        var finalLargest = LargestAbsolute(gradient, out _);
        return new LogisticSolution(x, finalLargest < tolerance ? SolverStop.Converged : SolverStop.IterationLimit, maxIterations, finalLargest, final);
    }

    /// <summary>
    ///     Computes the regularized objective at a weight vector.
    /// </summary>
    /// <param name="rows">The rows. Must not be null.</param>
    /// <param name="weights">The weight vector; its length is the number of parameters.</param>
    /// <param name="lambdas">The L2 strength of each parameter, as long as <paramref name="weights"/>.</param>
    /// <returns>The weighted negative log-likelihood plus <c>0.5 * lambda * w^2</c> summed over the parameters.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The rows or strengths are malformed (see <see cref="Solve"/>) or the lengths differ.</exception>
    public static double Objective(IReadOnlyList<LogisticRow> rows, double[] weights, double[] lambdas)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentNullException.ThrowIfNull(lambdas);
        if (weights.Length != lambdas.Length)
        {
            throw new ArgumentException("There must be one strength per weight.", nameof(lambdas));
        }

        var data = Validate(rows, lambdas, out var widest);
        return Evaluate(data, weights, lambdas, null, new Work(widest));
    }

    /// <summary>
    ///     Validates the rows and strengths and copies the rows to an array.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="lambdas">The strengths.</param>
    /// <param name="widest">Receives the largest number of candidates of a row.</param>
    /// <returns>The rows as an array, in the given order.</returns>
    /// <exception cref="ArgumentException">A row or a strength is malformed.</exception>
    private static LogisticRow[] Validate(IReadOnlyList<LogisticRow> rows, double[] lambdas, out int widest)
    {
        if (lambdas.Any(static lambda => !double.IsFinite(lambda) || lambda <= 0))
        {
            throw new ArgumentException("Every regularization strength must be finite and greater than zero.", nameof(lambdas));
        }

        widest = 1;
        var data = new LogisticRow[rows.Count];
        for (var r = 0; r < data.Length; r++)
        {
            var row = rows[r] ?? throw new ArgumentException("A row is null.", nameof(rows));
            var candidates = row.Params.Length;
            if (candidates < 1
                || row.Offsets.Length != candidates
                || (uint)row.Gold >= (uint)candidates
                || !double.IsFinite(row.Weight)
                || row.Weight <= 0)
            {
                throw new ArgumentException($"Row {r} is malformed: it needs at least one candidate, one offset per candidate, a gold candidate inside the list and a weight greater than zero.", nameof(rows));
            }

            for (var c = 0; c < candidates; c++)
            {
                if (!double.IsFinite(row.Offsets[c]))
                {
                    throw new ArgumentException($"Row {r} has an offset that is not finite.", nameof(rows));
                }

                foreach (var p in row.Params[c])
                {
                    if ((uint)p >= (uint)lambdas.Length)
                    {
                        throw new ArgumentException($"Row {r} names a parameter outside the {lambdas.Length} parameters.", nameof(rows));
                    }
                }
            }

            widest = Math.Max(widest, candidates);
            data[r] = row;
        }

        return data;
    }

    /// <summary>
    ///     Computes the objective and, when asked, its gradient.
    /// </summary>
    /// <remarks>
    ///     One routine serves both so that the objective is the same bits whether or not the gradient was requested, which
    ///     the line search relies on. The loss of a row is <c>top + log(sum exp(s - top)) - s[gold]</c>, which stays accurate
    ///     when the scores are far apart.
    /// </remarks>
    /// <param name="rows">The validated rows.</param>
    /// <param name="w">The weights.</param>
    /// <param name="lambdas">The strengths.</param>
    /// <param name="gradient">Receives the gradient when not null; overwritten.</param>
    /// <param name="work">The scratch arrays.</param>
    /// <returns>The objective.</returns>
    /// <exception cref="InvalidOperationException">The objective is not finite.</exception>
    private static double Evaluate(LogisticRow[] rows, double[] w, double[] lambdas, double[]? gradient, Work work)
    {
        if (gradient is not null)
        {
            Array.Clear(gradient);
        }

        var scores = work.Scores;
        var weights = work.Terms;
        var loss = 0.0;
        foreach (var row in rows)
        {
            // The score of every candidate and the largest one.
            var candidates = row.Params.Length;
            var top = double.NegativeInfinity;
            for (var c = 0; c < candidates; c++)
            {
                var score = row.Offsets[c];
                foreach (var p in row.Params[c])
                {
                    score += w[p];
                }

                scores[c] = score;
                top = Math.Max(top, score);
            }

            // The softmax normalizer, relative to the top score.
            var normalizer = 0.0;
            for (var c = 0; c < candidates; c++)
            {
                var e = DeterministicMath.Exp(scores[c] - top);
                weights[c] = e;
                normalizer += e;
            }

            loss += row.Weight * (top + DeterministicMath.Log(normalizer) - scores[row.Gold]);
            if (gradient is null)
            {
                continue;
            }

            // The gradient of the row: the predicted probability minus the target, on every parameter of a candidate.
            for (var c = 0; c < candidates; c++)
            {
                var d = row.Weight * ((weights[c] / normalizer) - (c == row.Gold ? 1.0 : 0.0));
                foreach (var p in row.Params[c])
                {
                    gradient[p] += d;
                }
            }
        }

        // The L2 penalty, in parameter order.
        for (var j = 0; j < w.Length; j++)
        {
            loss += 0.5 * lambdas[j] * w[j] * w[j];
            if (gradient is not null)
            {
                gradient[j] += lambdas[j] * w[j];
            }
        }

        if (!double.IsFinite(loss))
        {
            throw new InvalidOperationException("The logistic objective is not finite.");
        }

        return loss;
    }

    /// <summary>
    ///     Finds the largest absolute component of a vector and the sum of its squares.
    /// </summary>
    /// <param name="vector">The vector.</param>
    /// <param name="squares">Receives the sum of squares, accumulated in index order.</param>
    /// <returns>The largest absolute component; 0 for an empty vector.</returns>
    private static double LargestAbsolute(double[] vector, out double squares)
    {
        var largest = 0.0;
        squares = 0.0;
        foreach (var g in vector)
        {
            largest = Math.Max(largest, Math.Abs(g));
            squares += g * g;
        }

        return largest;
    }

    /// <summary>The scratch arrays of one objective evaluation.</summary>
    private sealed class Work
    {
        /// <summary>
        ///     Initializes the arrays.
        /// </summary>
        /// <param name="candidates">The most candidates of any row.</param>
        public Work(int candidates)
        {
            Scores = new double[candidates];
            Terms = new double[candidates];
        }

        /// <summary>Gets the candidate scores of the current row.</summary>
        public double[] Scores { get; }

        /// <summary>Gets the softmax numerators of the current row: the score of each candidate relative to the top score, exponentiated.</summary>
        public double[] Terms { get; }
    }
}
