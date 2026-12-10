using System.Diagnostics;
using System.Globalization;
using System.Text;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.HeteronymSubsystem;

/// <summary>
///     Opt-in micro-benchmark of <see cref="ConceptCatalog"/> against the existing feature extraction, for the design claim that
///     the compiled evaluator costs about one microsecond per target and allocates nothing.
/// </summary>
/// <remarks>
///     Runtime cost is a design property, not a requirement-linked behavior, so this is deliberately not a verification test:
///     it is skipped unless the environment variable <c>SPEECH_BENCHMARK</c> is <c>1</c>, it asserts only the
///     structural claim (no allocation), and it reports its measurements to the diagnostic output and to the file
///     <c>concept-catalog-benchmark.txt</c> next to the test assembly. Run it on a quiet machine with
///     <c>SPEECH_BENCHMARK=1 dotnet test test/DemaConsulting.Speech.Text.En.Tests -c Release -f net10.0 --filter-method "*ConceptCatalogBenchmark*"</c>.
/// </remarks>
public sealed class ConceptCatalogBenchmark
{
    /// <summary>The environment variable that switches the benchmark on.</summary>
    private const string SwitchName = "SPEECH_BENCHMARK";

    /// <summary>The number of targets measured.</summary>
    private const int TargetCount = 4000;

    /// <summary>The number of timed passes; the median is reported.</summary>
    private const int Passes = 7;

    /// <summary>Measures the per-target cost of the baseline feature extraction and of the concept catalog, interleaved, and checks that evaluation allocates nothing.</summary>
    [Fact]
    public async Task ConceptCatalogBenchmark_Run_ReportsPerTargetCostAndAllocatesNothing()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(SwitchName) == "1", $"Opt-in benchmark: set {SwitchName}=1 to run it.");

        // Arrange: tag 4,000 evenly spaced training sentences once, so only extraction and evaluation are timed
        var contexts = LoadContexts();
        var catalog = ConceptCatalog.Embedded;
        var conjoined = new uint[HeteronymFeatureExtractor.MaxConjoined];
        var shared = new uint[HeteronymFeatureExtractor.MaxShared];
        var sink = 0UL;

        // Act: warm up until the tiered JIT has promoted both loops (it starts counting calls only after a quiet 100 ms and
        // compiles in the background, so the warm-up sleeps twice), then take the median of interleaved passes
        for (var i = 0; i < 40; i++)
        {
            sink += RunExtraction(contexts, conjoined, shared);
            sink += RunConcepts(contexts, catalog);
            if (i is 4 or 24)
            {
                await Task.Delay(300, TestContext.Current.CancellationToken);
            }
        }

        var extraction = new List<double>();
        var concepts = new List<double>();
        for (var pass = 0; pass < Passes; pass++)
        {
            var start = Stopwatch.GetTimestamp();
            sink += RunExtraction(contexts, conjoined, shared);
            var middle = Stopwatch.GetTimestamp();
            sink += RunConcepts(contexts, catalog);
            var end = Stopwatch.GetTimestamp();
            extraction.Add(Microseconds(middle - start) / contexts.Count);
            concepts.Add(Microseconds(end - middle) / contexts.Count);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        sink += RunConcepts(contexts, catalog);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert: the structural claim, and a report
        var report = string.Create(
            CultureInfo.InvariantCulture,
            $"targets {contexts.Count}, concepts {catalog.Count}: feature extraction {Median(extraction):F2} us per target, concept evaluation {Median(concepts):F2} us per target, allocated {allocated} bytes (sink {sink})");
        TestContext.Current.SendDiagnosticMessage(report);
        await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "concept-catalog-benchmark.txt"), report + Environment.NewLine, new UTF8Encoding(false), TestContext.Current.CancellationToken);
        Assert.Equal(0, allocated);
    }

    /// <summary>
    ///     Evaluates the catalog for every target once.
    /// </summary>
    /// <param name="contexts">The tagged sentences and targets.</param>
    /// <param name="catalog">The catalog.</param>
    /// <returns>A value derived from every result, so the work cannot be optimized away.</returns>
    private static ulong RunConcepts(List<(ContextToken[] Tokens, int Target)> contexts, ConceptCatalog catalog)
    {
        var sink = 0UL;
        foreach (var (tokens, target) in contexts)
        {
            sink ^= (ulong)(catalog.Evaluate(tokens, target) & ulong.MaxValue);
        }

        return sink;
    }

    /// <summary>
    ///     Extracts the hashed features of every target once (the cost the catalog is compared with).
    /// </summary>
    /// <param name="contexts">The tagged sentences and targets.</param>
    /// <param name="conjoined">The conjoined feature buffer.</param>
    /// <param name="shared">The shared feature buffer.</param>
    /// <returns>A value derived from every result.</returns>
    private static ulong RunExtraction(List<(ContextToken[] Tokens, int Target)> contexts, uint[] conjoined, uint[] shared)
    {
        var sink = 0UL;
        foreach (var (tokens, target) in contexts)
        {
            HeteronymFeatureExtractor.Extract(tokens, target, conjoined, shared, out var conjoinedCount, out var sharedCount);
            sink += (ulong)(conjoinedCount + sharedCount);
        }

        return sink;
    }

    /// <summary>
    ///     Converts stopwatch ticks to microseconds.
    /// </summary>
    /// <param name="ticks">The ticks.</param>
    /// <returns>The microseconds.</returns>
    private static double Microseconds(long ticks) => ticks * 1_000_000.0 / Stopwatch.Frequency;

    /// <summary>
    ///     Computes the median of the timed passes.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <returns>The median.</returns>
    private static double Median(List<double> values) => values.OrderBy(static v => v).ElementAt(values.Count / 2);

    /// <summary>
    ///     Reads evenly spaced rows of the training data and tags them with the real tagger.
    /// </summary>
    /// <returns>The described sentences and the target of each row.</returns>
    private static List<(ContextToken[] Tokens, int Target)> LoadContexts()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "data", "text-en", "train.tsv")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var rows = File.ReadAllLines(Path.Combine(directory.FullName, "data", "text-en", "train.tsv")).Skip(1).Where(static l => l.Length > 0).ToList();
        var step = Math.Max(1, rows.Count / TargetCount);
        var result = new List<(ContextToken[] Tokens, int Target)>();
        for (var i = 0; i < rows.Count && result.Count < TargetCount; i += step)
        {
            var columns = rows[i].Split('\t');
            var sentence = columns[3];
            var start = int.Parse(columns[4], CultureInfo.InvariantCulture);
            var sentences = PartOfSpeechAdapter.Shared.Analyze(sentence, tag: true, TestContext.Current.CancellationToken);
            foreach (var adapted in sentences)
            {
                var index = -1;
                for (var t = 0; t < adapted.Count && index < 0; t++)
                {
                    index = adapted[t].Start == start ? t : -1;
                }

                if (index >= 0)
                {
                    result.Add((PartOfSpeechAdapter.DescribeSentence(sentence, adapted, null)[..adapted.Count], index));
                    break;
                }
            }
        }

        return result;
    }
}
