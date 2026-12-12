using System.Diagnostics;
using System.Globalization;
using System.Text;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.AnalysisSubsystem;

/// <summary>
///     Opt-in micro-benchmark of the analyzer's per-sentence time over the inputs of the normalization examples
///     (<c>data/normalization-examples/examples.tsv</c>), for the design claim that the normalizer rewrite did not make
///     the analyzer materially slower.
/// </summary>
/// <remarks>
///     Runtime cost is a design property, not a requirement-linked behavior, so this is deliberately not a verification
///     test: it is skipped unless the environment variable <c>SPEECH_BENCHMARK</c> is <c>1</c>, asserts nothing but that
///     the analyzer ran, and reports the median per-sentence time to the diagnostic output and to the file
///     <c>artifacts/analyzer-benchmark.txt</c> of the repository. Run it on a quiet machine back to back before and after a
///     change with
///     <c>SPEECH_BENCHMARK=1 dotnet test test/DemaConsulting.Speech.Text.En.Tests -f net10.0 --filter-method "*EnglishTextAnalyzerBenchmark*"</c>.
/// </remarks>
public sealed class EnglishTextAnalyzerBenchmark
{
    /// <summary>The environment variable that switches the benchmark on.</summary>
    private const string SwitchName = "SPEECH_BENCHMARK";

    /// <summary>The number of timed passes over the corpus; the median is reported.</summary>
    private const int Passes = 7;

    /// <summary>The number of untimed warm-up passes.</summary>
    private const int WarmUpPasses = 3;

    /// <summary>The path of the examples file below the repository root.</summary>
    private static readonly string[] ExamplesPath = ["data", "normalization-examples", "examples.tsv"];

    /// <summary>Measures the median time per sentence of <see cref="EnglishTextAnalyzer.Analyze(string, CancellationToken)"/> over every example input.</summary>
    [Fact]
    public void EnglishTextAnalyzerBenchmark_Run_ReportsPerSentenceTime()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(SwitchName) == "1", $"Opt-in benchmark: set {SwitchName}=1 to run it.");

        // Arrange
        var root = FindRepositoryRoot();
        var inputs = LoadInputs(Path.Combine([root, .. ExamplesPath]));
        var analyzer = new EnglishTextAnalyzer();
        var sink = 0;

        // Act: warm up so the tiered JIT has compiled the hot paths, then take the median of the timed passes
        for (var i = 0; i < WarmUpPasses; i++)
        {
            sink += RunPass(analyzer, inputs);
        }

        var millisecondsPerPass = new List<double>();
        for (var pass = 0; pass < Passes; pass++)
        {
            var start = Stopwatch.GetTimestamp();
            sink += RunPass(analyzer, inputs);
            millisecondsPerPass.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        millisecondsPerPass.Sort();
        var median = millisecondsPerPass[Passes / 2];
        var report = string.Create(CultureInfo.InvariantCulture, $"analyzer: {inputs.Count} sentences, median pass {median:F1} ms, {median * 1000.0 / inputs.Count:F1} us per sentence (best {millisecondsPerPass[0]:F1} ms)");
        TestContext.Current.SendDiagnosticMessage(report);
        Directory.CreateDirectory(Path.Combine(root, "artifacts"));
        File.WriteAllText(Path.Combine(root, "artifacts", "analyzer-benchmark.txt"), report + Environment.NewLine, new UTF8Encoding(false));

        // Assert: the analyzer produced something for the corpus
        Assert.True(sink > 0);
    }

    /// <summary>Analyzes every input once.</summary>
    /// <param name="analyzer">The analyzer.</param>
    /// <param name="inputs">The input texts.</param>
    /// <returns>The total number of tokens analyzed, so the work cannot be optimized away.</returns>
    private static int RunPass(EnglishTextAnalyzer analyzer, List<string> inputs)
    {
        var total = 0;
        foreach (var input in inputs)
        {
            try
            {
                total += analyzer.Analyze(input, TestContext.Current.CancellationToken).Annotations.Count + 1;
            }
            catch (ArgumentException)
            {
                // The old normalizer rejects a few corpus inputs (issue #128); they are skipped, not timed
                total++;
            }
        }

        return total;
    }

    /// <summary>Reads the input column of the examples file, unescaping the cell escapes that matter for a text.</summary>
    /// <param name="path">The examples file.</param>
    /// <returns>The input texts.</returns>
    private static List<string> LoadInputs(string path)
    {
        var inputs = new List<string>();
        var first = true;
        foreach (var line in File.ReadLines(path, Encoding.UTF8))
        {
            if (first)
            {
                first = false;
                continue;
            }

            var columns = line.Split('\t');
            if (columns.Length > 1)
            {
                inputs.Add(columns[1].Replace("\\t", "\t", StringComparison.Ordinal).Replace("\\n", "\n", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal));
            }
        }

        return inputs;
    }

    /// <summary>Finds the repository root by walking up from the test assembly's folder to the examples file.</summary>
    /// <returns>The repository root.</returns>
    /// <exception cref="FileNotFoundException">No parent folder holds the examples file.</exception>
    private static string FindRepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine([folder.FullName, .. ExamplesPath])))
            {
                return folder.FullName;
            }
        }

        throw new FileNotFoundException("The examples file was not found above " + AppContext.BaseDirectory);
    }
}
