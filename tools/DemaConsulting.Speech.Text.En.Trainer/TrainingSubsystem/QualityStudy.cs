using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.TrainingDataSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The bootstrap margin of one gate set: the correct counts of the refits and the statistics of the counts.
/// </summary>
/// <param name="Set">The gate set.</param>
/// <param name="Rows">The rows of the set; positive.</param>
/// <param name="ThresholdBasisPoints">The fixed floor of the set, in basis points.</param>
/// <param name="Counts">The rows each refit decides correctly end to end, in refit order; at least two.</param>
/// <remarks>
///     <para>
///     Every statistic is exact integer arithmetic, so the margin file is identical on every platform: with <c>n</c> counts,
///     <c>S₁ = Σc</c> and <c>S₂ = Σc²</c>, the mean is <c>S₁ / n</c>, the sample standard deviation (divisor <c>n − 1</c>) is
///     <c>s = √((n·S₂ − S₁²) / (n·(n − 1)))</c>, and each is reported in basis points of the rows (<c>10,000 · x / rows</c>).
///     The mean and the deviation are rounded half away from zero; the mean minus two deviations is rounded down, so it never
///     claims more than the counts show.
///     </para>
///     <para>
///     It is a margin metric, not a gate: a refit sees only about 63 percent of the distinct rows, so it is pessimistic about
///     the shipped model, which the fixed floor alone decides.
///     </para>
/// </remarks>
internal sealed record MarginSetResult(string Set, int Rows, int ThresholdBasisPoints, IReadOnlyList<int> Counts)
{
    /// <summary>Gets the number of refits.</summary>
    public int Refits => Counts.Count;

    /// <summary>Gets the fewest correct rows of any refit.</summary>
    public int MinimumCorrect => Counts.Min();

    /// <summary>Gets the most correct rows of any refit.</summary>
    public int MaximumCorrect => Counts.Max();

    /// <summary>Gets the mean accuracy of the refits in basis points, rounded half away from zero.</summary>
    public int MeanBasisPoints => HeteronymEvaluator.RoundBasisPoints(Counts.Sum(static count => (long)count), (long)Counts.Count * Rows);

    /// <summary>Gets the sample standard deviation of the accuracy of the refits in basis points, rounded half away from zero.</summary>
    public int StandardDeviationBasisPoints
    {
        get
        {
            Int128 n = Counts.Count;
            var (s1, s2) = Sums();
            var spread = n * s2 - s1 * s1;
            return (int)MarginStudy.RoundedSquareRootOfRatio(100_000_000 * spread, n * (n - 1) * Rows * Rows);
        }
    }

    /// <summary>
    ///     Gets the mean minus two sample standard deviations of the accuracy of the refits in basis points, rounded down; 0 when
    ///     even 0 is above it.
    /// </summary>
    /// <remarks>
    ///     The largest integer <c>t ≥ 0</c> with <c>t ≤ 10,000 × (m − 2s) / rows</c>. With <c>D = 10,000·S₁ − n·t·rows</c> the condition is
    ///     <c>D ≥ 0</c> and <c>(n − 1)·D² ≥ 4·10⁸·n·(n·S₂ − S₁²)</c>.
    /// </remarks>
    public int MeanMinusTwoDeviationsBasisPoints
    {
        get
        {
            Int128 n = Counts.Count;
            var (s1, s2) = Sums();
            var spread = 400_000_000 * n * ((n * s2) - (s1 * s1));
            bool Holds(Int128 t)
            {
                var d = (10_000 * s1) - (n * t * Rows);
                return d >= 0 && (n - 1) * d * d >= spread;
            }

            // Start at the floor of the mean and walk down to the largest t that holds.
            var t = (10_000 * s1) / (n * Rows);
            while (t > 0 && !Holds(t))
            {
                t--;
            }

            return Holds(t) ? (int)t : 0;
        }
    }

    /// <summary>
    ///     Computes the sum and the sum of squares of the counts.
    /// </summary>
    /// <returns>The two sums.</returns>
    private (Int128 S1, Int128 S2) Sums()
    {
        Int128 s1 = 0;
        Int128 s2 = 0;
        foreach (var count in Counts)
        {
            s1 += count;
            s2 += (Int128)count * count;
        }

        return (s1, s2);
    }
}

/// <summary>
///     The bootstrap margin of the gate sets.
/// </summary>
/// <param name="Refits">The number of refits.</param>
/// <param name="Seed">The seed of the resampling streams.</param>
/// <param name="Sets">The margin of every gate set, in the order of the gate thresholds.</param>
internal sealed record MarginReport(int Refits, ulong Seed, IReadOnlyList<MarginSetResult> Sets);

/// <summary>
///     A gate set the margin study scores.
/// </summary>
/// <param name="Set">The gate set name.</param>
/// <param name="Rows">The labeled rows of an overlay set; null for a set that is a data file.</param>
internal sealed record MarginGateSet(string Set, IReadOnlyList<LabeledRow>? Rows);

/// <summary>
///     The bootstrap margin study of the quality rule: refits the whole model several times on within-headword resamples of the
///     training rows and scores the gate sets, to show how far above its fixed floors the shipped model sits.
/// </summary>
/// <remarks>
///     <para>
///     <b>Resampling.</b> Inside every headword group the group's training rows (those that carry signal, in canonical order) are
///     drawn with replacement as many times as the group has rows; a row's multiplicity is how often it was drawn, and a row drawn
///     zero times leaves that refit. The stream of draws is a SplitMix64 generator keyed by (margin seed, refit number, group name),
///     so the resample of a group depends on nothing else: editing the rows of one headword never changes the resample of another
///     word, and the study is deterministic on every platform. The frozen prior is kept and every other setting of the recipe is
///     the shipped one.
///     </para>
///     <para>
///     <b>Scoring.</b> Each refit's model is scored end to end through the analyzer, like the gate, on every gate set; the counts are
///     summarized by <see cref="MarginSetResult"/>. Not thread-safe (the evaluator caches prepared sets).
///     </para>
/// </remarks>
internal static class MarginStudy
{
    /// <summary>
    ///     Draws the multiplicities of the rows of one group in one refit.
    /// </summary>
    /// <param name="seed">The margin seed.</param>
    /// <param name="refit">The refit number, counted from 1.</param>
    /// <param name="group">The group name.</param>
    /// <param name="rows">The number of rows of the group; not negative.</param>
    /// <returns>For every row, how often it was drawn; they sum to <paramref name="rows"/>.</returns>
    public static int[] Multiplicities(ulong seed, int refit, string group, int rows)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        var counts = new int[rows];
        if (rows == 0)
        {
            return counts;
        }

        // The stream's key: a hash of the three names, so that no other group, refit or seed shares it.
        var key = SHA256.HashData(Encoding.UTF8.GetBytes($"margin\n{seed}\n{refit}\n{group}"));
        var random = new DeterministicRandom(BinaryPrimitives.ReadUInt64LittleEndian(key));
        for (var draw = 0; draw < rows; draw++)
        {
            counts[random.NextInt(rows)]++;
        }

        return counts;
    }

    /// <summary>
    ///     Rounds the square root of a ratio to the nearest integer, halves up, with exact integer arithmetic.
    /// </summary>
    /// <param name="numerator">The numerator; not negative.</param>
    /// <param name="denominator">The denominator; positive.</param>
    /// <returns>The largest <c>x</c> with <c>(2x − 1)² · denominator ≤ 4 · numerator</c>, or 0.</returns>
    public static Int128 RoundedSquareRootOfRatio(Int128 numerator, Int128 denominator)
    {
        var x = (Int128)Math.Round(Math.Sqrt((double)numerator / (double)denominator));
        while (x > 0 && ((2 * x) - 1) * ((2 * x) - 1) * denominator > 4 * numerator)
        {
            x--;
        }

        while (((2 * x) + 1) * ((2 * x) + 1) * denominator <= 4 * numerator)
        {
            x++;
        }

        return x;
    }

    /// <summary>
    ///     Runs the study.
    /// </summary>
    /// <param name="corpus">The training corpus.</param>
    /// <param name="fit">The recipe of the fit.</param>
    /// <param name="prior">The frozen prior.</param>
    /// <param name="evaluator">The evaluator that scores the gate sets.</param>
    /// <param name="settings">The evaluation settings: the thresholds and the margin seed.</param>
    /// <param name="gateSets">The gate sets to score, in the order of the thresholds.</param>
    /// <param name="refits">The number of refits, <see cref="EvaluationSettings.MarginRefitsMinimum"/> to <see cref="EvaluationSettings.MarginRefitsMaximum"/>.</param>
    /// <param name="progress">Receives one line per refit.</param>
    /// <returns>The margin of every gate set.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number of refits is out of range.</exception>
    /// <exception cref="InvalidDataException">A refit did not converge, or a gate set cannot be scored.</exception>
    public static MarginReport Run(
        TrainingCorpus corpus,
        FitSettings fit,
        ConceptPrior prior,
        HeteronymEvaluator evaluator,
        EvaluationSettings settings,
        IReadOnlyList<MarginGateSet> gateSets,
        int refits,
        TextWriter progress)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(prior);
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(gateSets);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentOutOfRangeException.ThrowIfLessThan(refits, EvaluationSettings.MarginRefitsMinimum);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(refits, EvaluationSettings.MarginRefitsMaximum);

        // Prepare every gate set once, sequentially, so that the scoring below only reads.
        var rowCounts = gateSets.Select(set => evaluator.PrepareGateSet(set.Set, set.Rows)).ToList();
        var trainer = new HeteronymTrainer(corpus, fit, prior);
        var priorInput = prior.ToModelInput();
        var counts = gateSets.Select(static _ => new List<int>(EvaluationSettings.MarginRefitsMaximum)).ToList();
        for (var refit = 1; refit <= refits; refit++)
        {
            var clock = Stopwatch.StartNew();
            var number = refit;
            var fits = trainer.Train((group, rows) => Multiplicities(settings.MarginSeed, number, group, rows));
            var groups = fits.Where(static groupFit => groupFit.Model is not null).Select(static groupFit => groupFit.Model!).ToList();
            var image = HeteronymModelWriter.Compile(ReadingInventory.CurrentVersion, fit.Temperature, fit.Scale, groups, priorInput, compress: false, ModelSelection.TrainerVersion, corpus.DataSha256Bytes);
            var fitted = clock.Elapsed;

            var correct = new int[gateSets.Count];
            Parallel.For(0, gateSets.Count, index => correct[index] = evaluator.CountCorrect(gateSets[index].Set, gateSets[index].Rows, image));
            for (var index = 0; index < correct.Length; index++)
            {
                counts[index].Add(correct[index]);
            }

            progress.WriteLine(
                $"evaluate: margin refit {refit}/{refits}: {string.Join("; ", gateSets.Select((set, index) => $"{set.Set} {correct[index]}/{rowCounts[index]}"))} (fit {fitted.TotalSeconds:F1} s, score {(clock.Elapsed - fitted).TotalSeconds:F1} s)");
        }

        var sets = new List<MarginSetResult>(gateSets.Count);
        for (var index = 0; index < gateSets.Count; index++)
        {
            var threshold = settings.GateThresholds.FirstOrDefault(t => string.Equals(t.Set, gateSets[index].Set, StringComparison.Ordinal))?.MinAccuracyBasisPoints ?? 0;
            sets.Add(new MarginSetResult(gateSets[index].Set, rowCounts[index], threshold, counts[index]));
        }

        return new MarginReport(refits, settings.MarginSeed, sets);
    }
}
