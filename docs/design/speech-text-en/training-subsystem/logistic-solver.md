### LogisticSolver

**Purpose**: Minimize, deterministically, the L2-regularized and weighted negative log-likelihood of a
candidate-restricted multinomial logistic regression. The unit is the numerical core of the trainer: `HeteronymTrainer`
solves one problem for every headword group and `ConceptPriorTrainer` solves one for the shared prior. The objective is
strictly convex (every penalty strength is greater than zero), so it has exactly one minimum; a solver that reaches it
gives weights that do not depend on the order the rows were visited or on a random seed (there is none), and a fixed
algorithm that reaches it to a stated tolerance gives the same bits on every machine.

**Data Model**:

- `LogisticRow` (an internal sealed record): one training example: `Params`, one array of parameter indexes for each
  candidate (a parameter listed twice counts twice); `Offsets`, one fixed finite score for each candidate; `Gold`, the
  position of the correct candidate; and `Weight`, how much the row counts (finite and greater than zero). The arrays
  belong to the caller and must not change while a solver reads them
- `SolverStop` (an internal enumeration): `Converged` (the largest absolute gradient component of the returned weights
  is below the tolerance), `IterationLimit` (the limit was reached with the gradient still at or above the tolerance)
  and `NoProgress` (no step length gave a decrease, so the iteration cannot move; the weights are the last accepted
  point)
- `LogisticSolution` (an internal sealed record): the weights (the point whose gradient is reported), the `SolverStop`,
  the number of accepted steps, the largest absolute gradient component and the objective at the weights; `Converged` is
  true for the stop reason `Converged`
- `LogisticSolver` (an internal static class, stateless and thread-safe): each call allocates its own work arrays

*Objective.* For the weight vector `w` (one entry per parameter), the strength `lambda[j]` of each parameter and the
rows `r` with candidates `c`:

- the score of candidate `c` of row `r` is `s[r][c] = Offsets[c] + sum of w[p]` over the entries `p` of `Params[c]`
  (a repeated entry is added once for each occurrence)
- the loss of the row is `Weight * (-log softmax(s[r])[Gold])`, evaluated as `top + log(sum over c of exp(s[c] - top)) -
  s[Gold]` with `top` the largest score, which stays accurate when the scores are far apart
- the objective is the sum of the row losses plus the penalty `0.5 * lambda[j] * w[j]^2` summed over the parameters

*Gradient.* For every row and candidate the term `d = Weight * (softmax(s)[c] - (1 if c is Gold else 0))` is added to
the gradient of each parameter in `Params[c]` (once per occurrence), and `lambda[j] * w[j]` is added to the gradient of
every parameter. One routine computes the objective and, when asked, the gradient, so that the objective is the same
bits whether or not the gradient was requested.

*Algorithm.* Accelerated gradient descent with momentum, from the zero vector, with a backtracking line search and a
momentum restart:

1. Start with the extrapolated point `y` and the accepted point `x` both zero, the momentum counter `t = 1`, the
   curvature bound `L = 1` and the previous objective infinite.
2. Evaluate the objective and the gradient `g` at `y`. When the largest absolute component of `g` is below the
   tolerance, stop as `Converged` and return `y`, the point that the gradient certifies.
3. Try the step `next = y - g / L`. It is accepted when `f(next) <= f(y) - |g|^2 / (2 L) + slack`, where the slack is
   `4e-15 * (1 + |f(y)|)` (a few units in the last place of the objective, so that the rounding of two evaluations of
   nearly equal objectives cannot reject a good step). Otherwise `L` is doubled and the step tried again; when `L`
   exceeds `1e12` the solver stops as `NoProgress` and returns `y`.
4. Update the momentum: `t' = (1 + sqrt(1 + 4 t^2)) / 2` and `beta = (t - 1) / t'`. When `f(next)` is greater than the
   objective of the previous accepted point (the objective rose), restart: `beta = 0` and `t' = 1`. The new `y` is
   `next + beta * (next - x)`; then `x = next`, `t = t'`, and `L` is relaxed to `max(0.7 L, 0.001)`.
5. Repeat while fewer than the maximum number of steps were accepted. When the limit is reached the last accepted point
   `x` is measured once more: it is returned as `Converged` when its gradient is below the tolerance, and as
   `IterationLimit` otherwise.

*Determinism.* Only addition, subtraction, multiplication, division, `Math.Sqrt`, `Math.Abs`, `Math.Max` and
`DeterministicMath.Exp` and `DeterministicMath.Log` are used, all on `double`, and the evaluation order is fixed: rows
in the order given, candidates in order, the parameters of a candidate in the order listed, and the penalty in parameter
order. There is no multithreading and no explicit fused multiply-add, and there is no random number. The caller passes
the rows and the parameters in a canonical order of its own (the trainer sorts both by content), which is what makes a
solved problem a function of the set of rows.

*Tolerance.* The largest absolute gradient component that is accepted as converged; the recipe uses `1e-4`. The line
search cannot tell a gradient much smaller than the rounding noise of the objective from zero (about `1e-7` for a
problem of a few rows and `1e-5` for thousands of rows), which bounds what a tolerance can ask for.

**Key Methods**:

- **Solve(rows, lambdas, maxIterations, tolerance)**: validates the input, runs the algorithm above and returns the
  `LogisticSolution`; a problem without rows has the zero vector as its optimum and converges with 0 iterations; a
  problem without parameters converges with an empty vector. The caller decides whether a solution that did not
  converge is acceptable
- **Objective(rows, weights, lambdas)**: the regularized objective at a given weight vector, with the same evaluation as
  the solver; used by the tests to check that the returned weights are a minimum

**Error Handling**: `ArgumentNullException` for a null rows or strengths argument; `ArgumentOutOfRangeException` for an
iteration limit below 1 or a tolerance that is not finite and greater than zero; `ArgumentException` for a strength that
is not finite and greater than zero, a null row, a row without a candidate, offsets that do not match the candidates or
are not finite, a gold candidate outside the candidates, a weight that is not finite and greater than zero, a parameter
index outside the vector, or strengths and weights of different lengths (`Objective`). `InvalidOperationException` when
the objective becomes infinite or not a number, which is a defect in the input scale and never a data condition. A
solver that stops without reaching the tolerance is not an error here: it is reported in the `SolverStop`.

**Dependencies**: `DeterministicMath` (the exponential and the natural logarithm).

**Callers**: `HeteronymTrainer` (one problem for every headword group, also for each bootstrap refit),
`ConceptPriorTrainer` (the global problem of the shared prior) and the unit tests.
