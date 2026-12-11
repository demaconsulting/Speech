using System.Diagnostics;
using System.Globalization;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     Measures the run-time cost per target of the heteronym path on the development rows, for the before-and-after comparison a
///     change of the feature set, the concept layer or the model recorded in the review.
/// </summary>
/// <remarks>
///     <para>
///     Five costs are timed, each over every aligned development row that has more than one candidate: the concept layer alone
///     (<see cref="ConceptCatalog.Evaluate"/>), the whole feature extraction (the features of the sentence plus the concepts), the
///     classification of a target (feature extraction, scoring and cue priors, through <see cref="HeteronymClassifier.Classify"/>),
///     the model scoring alone (<see cref="HeteronymClassifier.ScoreModel(ReadOnlySpan{int}, ReadOnlySpan{uint}, int, Span{int})"/>
///     on features prepared beforehand) and the analyzer over the row's whole sentence. Warm-up passes that are not timed come first, for at least
///     <see cref="WarmUpMilliseconds"/> (so that the runtime's tiered compilation has optimized the measured code), then
///     <see cref="Passes"/> timed passes run;
///     the median pass is reported in nanoseconds per target (per sentence for the analyzer) with the fastest and slowest pass.
///     </para>
///     <para>
///     Timings depend on the machine and its load, so they are printed for a human and never written to the evaluation record,
///     checked by a requirement test or asserted on; compare two runs on the same machine, one after the other. Not thread-safe.
///     </para>
/// </remarks>
internal static class RuntimeBench
{
    /// <summary>The number of timed passes over the rows.</summary>
    public const int Passes = 5;

    /// <summary>The least time, in milliseconds, spent in warm-up passes that are not timed, before each measurement (at least one pass runs).</summary>
    public const int WarmUpMilliseconds = 500;

    /// <summary>
    ///     Runs the benchmark and prints its results.
    /// </summary>
    /// <param name="corpus">The corpus whose development rows are timed.</param>
    /// <param name="evaluator">The evaluator, whose analyzer construction the sentence timing reuses.</param>
    /// <param name="image">The model file bytes.</param>
    /// <param name="output">The output writer.</param>
    /// <exception cref="InvalidDataException">The model does not load or does not fit this build.</exception>
    public static void Run(TrainingCorpus corpus, HeteronymEvaluator evaluator, byte[] image, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);

        var rows = corpus.Dev.Where(static row => row.IsAligned && row.IsAmbiguous && row.Context is not null).ToArray();
        if (rows.Length == 0)
        {
            throw new InvalidDataException("the development set has no aligned ambiguous row to time");
        }

        var catalog = ConceptCatalog.Embedded;
        var classifier = new HeteronymClassifier(corpus.Inventory, HeteronymModel.Load(image));
        var analyzer = evaluator.CreateAnalyzerFor(image);
        output.WriteLine($"evaluate: bench: {rows.Length} development targets, {Passes} timed passes after at least {WarmUpMilliseconds} ms of warm-up passes; informational, never recorded");

        var sink = 0L;
        Report("concept layer", rows.Length, "target", Measure(() =>
        {
            foreach (var row in rows)
            {
                sink += (long)(ulong)catalog.Evaluate(row.Context!, row.Target);
            }
        }), output);

        var features = new uint[HeteronymFeatureExtractor.MaxFeatures];
        Report("feature extraction (features + concepts)", rows.Length, "target", Measure(() =>
        {
            foreach (var row in rows)
            {
                HeteronymFeatureExtractor.Extract(row.Context!, row.Target, catalog, features, out _, out var count);
                sink += count;
            }
        }), output);

        Report("classification (extraction + scoring + cues)", rows.Length, "target", Measure(() =>
        {
            foreach (var row in rows)
            {
                sink += classifier.Classify(row.Context!, row.Target, row.FormIndex).ReadingIndex;
            }
        }), output);

        // The model scoring alone, on the features and candidates prepared outside the timed pass
        var prepared = rows.Select(row =>
        {
            var keys = new uint[HeteronymFeatureExtractor.MaxFeatures];
            HeteronymFeatureExtractor.Extract(row.Context!, row.Target, catalog, keys, out var legacy, out var count);
            return (Keys: keys, Legacy: legacy, Count: count, Candidates: corpus.Inventory.GetCandidates(row.FormIndex).ToArray());
        }).ToArray();
        var modelScores = new int[prepared.Max(static p => p.Candidates.Length)];
        Report("model scoring (weight lookups)", rows.Length, "target", Measure(() =>
        {
            foreach (var p in prepared)
            {
                classifier.ScoreModel(p.Candidates, p.Keys.AsSpan(0, p.Count), p.Legacy, modelScores.AsSpan(0, p.Candidates.Length));
                sink += modelScores[0];
            }
        }), output);

        Report("analyzer over the sentence", rows.Length, "sentence", Measure(() =>
        {
            foreach (var row in rows)
            {
                sink += analyzer.Analyze(row.Row.Sentence, CancellationToken.None).Annotations.Count;
            }
        }), output);

        // The sink keeps the timed work observable so that nothing is optimized away.
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"evaluate: bench: checksum {sink}"));
    }

    /// <summary>
    ///     Times a pass after warm-up passes.
    /// </summary>
    /// <param name="pass">The work of one pass.</param>
    /// <returns>The elapsed ticks of each timed pass, in order.</returns>
    private static long[] Measure(Action pass)
    {
        // Warm up until the runtime has promoted the measured methods to optimized code: tiered compilation starts a method
        // unoptimized, waits for it to be called often and for no new method to start for 100 ms, then recompiles it in the
        // background, so a single pass measures mostly the unoptimized code (about twice as slow for the classification).
        var warmUp = Stopwatch.StartNew();
        do
        {
            pass();
        }
        while (warmUp.ElapsedMilliseconds < WarmUpMilliseconds);

        var ticks = new long[Passes];
        for (var i = 0; i < Passes; i++)
        {
            var start = Stopwatch.GetTimestamp();
            pass();
            ticks[i] = Stopwatch.GetTimestamp() - start;
        }

        return ticks;
    }

    /// <summary>
    ///     Prints the median, fastest and slowest pass as nanoseconds per unit.
    /// </summary>
    /// <param name="name">The measured path.</param>
    /// <param name="units">The targets or sentences per pass.</param>
    /// <param name="unit">The unit's name.</param>
    /// <param name="ticks">The elapsed ticks of each pass.</param>
    /// <param name="output">The output writer.</param>
    private static void Report(string name, int units, string unit, long[] ticks, TextWriter output)
    {
        var sorted = ticks.Order().ToArray();
        double PerUnit(long t) => t * 1e9 / Stopwatch.Frequency / units;
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"evaluate: bench: {name}: median {PerUnit(sorted[sorted.Length / 2]):F0} ns per {unit} (fastest {PerUnit(sorted[0]):F0}, slowest {PerUnit(sorted[^1]):F0})"));
    }
}
