using System.Globalization;
using DemaConsulting.Speech.Text.En.Trainer.ExternalEvaluationSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.ExternalEvaluationSubsystem;

/// <summary>
///     Unit tests for <see cref="ExternalEvaluationRecord"/>: the deterministic rendering of the external evaluation
///     record from hand-built evaluation figures, and writing and comparing it.
/// </summary>
public sealed class ExternalEvaluationRecordTests
{
    /// <summary>The names of the three sets in report order.</summary>
    private static readonly string[] SetNames = ["whd-eval", "whd-train", "bench"];

    /// <summary>The names of the six record files in ordinal order.</summary>
    private static readonly string[] FileNames =
    [
        "by-source.tsv", "confidence.tsv", "conversion.tsv", "per-reading.tsv", "sources.tsv", "summary.tsv",
    ];

    /// <summary>Proves rendering twice gives the same files, with the fixed set of files, LF line endings, a final newline and no byte order mark.</summary>
    [Fact]
    public void ExternalEvaluationRecord_Render_IsDeterministicWithFixedFilesAndLineFeeds()
    {
        // Arrange
        using var training = new TrainingFixture();
        using var external = new ExternalSourceFixture(training);

        // Act
        var first = ExternalEvaluationRecord.Render(Report(external.Pins));
        var second = ExternalEvaluationRecord.Render(Report(external.Pins));
        var directory = external.NewFolder("record");
        ExternalEvaluationRecord.Write(Report(external.Pins), directory);

        // Assert
        Assert.Equal(FileNames, first.Keys);
        Assert.Equal(first.Values, second.Values);
        Assert.All(first, pair =>
        {
            Assert.DoesNotContain("\r", pair.Value, StringComparison.Ordinal);
            Assert.EndsWith("\n", pair.Value, StringComparison.Ordinal);
            Assert.False(pair.Value.StartsWith('\uFEFF'));
            var bytes = File.ReadAllBytes(Path.Combine(directory, pair.Key));
            Assert.Equal(System.Text.Encoding.UTF8.GetBytes(pair.Value), bytes);
            Assert.NotEqual(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3));
        });
    }

    /// <summary>Proves the sources file lists the model, the settings and the pins of each source, and the conversion and summary files list the counts and figures of each set.</summary>
    [Fact]
    public void ExternalEvaluationRecord_Render_SourcesAndConversion_ListPinsAndCounts()
    {
        // Arrange
        using var training = new TrainingFixture();
        using var external = new ExternalSourceFixture(training);
        var report = Report(external.Pins);

        // Act
        var files = ExternalEvaluationRecord.Render(report);

        // Assert: the sources file, with the sources in id order
        var sources = Lines(files["sources.tsv"]);
        Assert.Contains($"image_sha256\t{report.ImageSha256}", sources);
        Assert.Contains("resamples\t10000", sources);
        Assert.Contains("confidence_percent\t95", sources);
        Assert.Contains("bootstrap_seed\t7", sources);
        Assert.DoesNotContain(sources, static line => line.StartsWith("seeds\t", StringComparison.Ordinal));
        foreach (var pin in external.Pins.Sources)
        {
            Assert.Contains($"{pin.Id}.repository\t{pin.Repository}", sources);
            Assert.Contains($"{pin.Id}.commit\t{pin.Commit}", sources);
            Assert.Contains($"{pin.Id}.files\t{pin.Files.Count}", sources);
            Assert.Contains($"{pin.Id}.bytes\t{pin.TotalBytes.ToString(CultureInfo.InvariantCulture)}", sources);
            Assert.Contains($"{pin.Id}.files_sha256\t{pin.FilesSha256}", sources);
            Assert.Contains($"{pin.Id}.license\t{pin.License}", sources);
        }

        Assert.True(sources.IndexOf($"bench.commit\t{ExternalContent.BenchCommit}") < sources.IndexOf($"whd.commit\t{ExternalContent.WhdCommit}"));

        // Assert: one conversion row and one summary row per set
        var conversion = Lines(files["conversion.tsv"]);
        var summary = Lines(files["summary.tsv"]);
        Assert.Equal(4, conversion.Count);
        Assert.Equal(4, summary.Count);
        foreach (var name in SetNames)
        {
            Assert.Contains($"{name}\t210\t200\t3\t0\t2\t4\t1\t12\t9\t0\t7\t198\t3\t199", conversion);
            Assert.Contains($"{name}\t200\t190\t9500\t9450\t9540\t180\t9000\t182\t9100\t170\t8500\t500\t300\t700\tyes\t40\t198\t0\t0", summary);
        }
    }

    /// <summary>Proves the rendered files hold no sentence, no external label and no word of the fake sources: only counts, our ids, set names and pins.</summary>
    [Fact]
    public void ExternalEvaluationRecord_Render_HoldsNoDatasetText()
    {
        // Arrange
        var content = ExternalContent.Standard();
        using var training = new TrainingFixture();
        using var external = new ExternalSourceFixture(training, content);

        // Act
        var files = ExternalEvaluationRecord.Render(Report(external.Pins));

        // Assert
        var all = string.Concat(files.Values);
        Assert.NotEmpty(content.Sentences);
        Assert.NotEmpty(content.Labels);
        Assert.All(content.Sentences, sentence => Assert.DoesNotContain(sentence, all, StringComparison.Ordinal));
        Assert.All(content.Labels, label => Assert.DoesNotContain(label, all, StringComparison.Ordinal));
        Assert.All(files.Values.SelectMany(Lines), line => Assert.Matches("^[^\t]+(\t[^\t]*)+$", line));
    }

    /// <summary>Proves the external record has no seed study file and no margin file: the numbers are single deterministic results.</summary>
    [Fact]
    public void ExternalEvaluationRecord_Render_HasNoSeedStudy()
    {
        // Arrange
        using var training = new TrainingFixture();
        using var external = new ExternalSourceFixture(training);

        // Act
        var files = ExternalEvaluationRecord.Render(Report(external.Pins));

        // Assert
        Assert.DoesNotContain("seeds.tsv", files.Keys);
        Assert.DoesNotContain("margin.tsv", files.Keys);
    }

    /// <summary>Proves a written record compares as current, and an edited file and a missing file are named as stale in file name order.</summary>
    [Fact]
    public void ExternalEvaluationRecord_WriteThenCompare_DetectsEditedAndMissingFiles()
    {
        // Arrange
        using var training = new TrainingFixture();
        using var external = new ExternalSourceFixture(training);
        var directory = external.NewFolder("record");
        var report = Report(external.Pins);
        ExternalEvaluationRecord.Write(report, directory);

        // Act
        var current = ExternalEvaluationRecord.Compare(report, directory);
        File.AppendAllText(Path.Combine(directory, "summary.tsv"), "tampered\n");
        File.Delete(Path.Combine(directory, "conversion.tsv"));
        var stale = ExternalEvaluationRecord.Compare(report, directory);
        var absent = ExternalEvaluationRecord.Compare(report, external.NewFolder("nothing"));

        // Assert
        Assert.Empty(current);
        Assert.Equal(["conversion.tsv", "summary.tsv"], stale);
        Assert.Equal(FileNames, absent);
    }

    /// <summary>Proves the declared file set of the external record is exactly what is rendered, and the earlier layout's seeds.tsv is not part of it.</summary>
    [Fact]
    public void ExternalEvaluationRecord_RecordFiles_AreExactlyTheRenderedFiles()
    {
        // Arrange
        using var training = new TrainingFixture();
        using var external = new ExternalSourceFixture(training);

        // Act
        var rendered = ExternalEvaluationRecord.Render(Report(external.Pins)).Keys.ToArray();

        // Assert
        Assert.Equal(rendered, ExternalEvaluationRecord.RecordFiles.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(["seeds.tsv"], ExternalEvaluationRecord.ObsoleteFiles);
    }

    /// <summary>
    ///     Proves the external record folder holds exactly the record files and a README: a seeds.tsv left behind by the earlier layout is
    ///     reported while the record files alone compare as current (the defect), <c>Write</c> deletes it and says so, any other file or any
    ///     folder is reported and never deleted, and a clean folder with its README is current.
    /// </summary>
    [Fact]
    public void ExternalEvaluationRecord_UnexpectedAndWrite_SeedsFileIsDeletedOthersAreReported()
    {
        // Arrange
        using var training = new TrainingFixture();
        using var external = new ExternalSourceFixture(training);
        var directory = external.NewFolder("record");
        var report = Report(external.Pins);
        ExternalEvaluationRecord.Write(report, directory);
        File.WriteAllText(Path.Combine(directory, "README.md"), "# External\n");
        var clean = ExternalEvaluationRecord.Unexpected(directory);
        File.WriteAllText(Path.Combine(directory, "seeds.tsv"), "old\n");
        File.WriteAllText(Path.Combine(directory, "cache-pointer.txt"), "somewhere\n");
        Directory.CreateDirectory(Path.Combine(directory, "external"));

        // Act
        var staleRecord = ExternalEvaluationRecord.Compare(report, directory);
        var reported = ExternalEvaluationRecord.Unexpected(directory);
        var removed = ExternalEvaluationRecord.Write(report, directory);
        var after = ExternalEvaluationRecord.Unexpected(directory);

        // Assert
        Assert.Empty(clean);
        Assert.Empty(staleRecord);
        Assert.Equal(["cache-pointer.txt", "external", "seeds.tsv"], reported);
        Assert.Equal(["seeds.tsv"], removed);
        Assert.Equal(["cache-pointer.txt", "external"], after);
        Assert.False(File.Exists(Path.Combine(directory, "seeds.tsv")));
        Assert.True(File.Exists(Path.Combine(directory, "README.md")));
        Assert.Empty(ExternalEvaluationRecord.Unexpected(external.NewFolder("nothing-here")));
    }

    /// <summary>
    ///     Builds a report of three sets with fixed figures.
    /// </summary>
    /// <param name="pins">The pins.</param>
    /// <returns>The report.</returns>
    private static ExternalEvaluationReport Report(ExternalSourcePins pins)
    {
        var skipped = new Dictionary<string, int>
        {
            [SkipReasons.BadOffsets] = 3,
            [SkipReasons.DuplicateOfWhd] = 0,
            [SkipReasons.ReadingNotCandidate] = 2,
            [SkipReasons.UnknownForm] = 4,
            [SkipReasons.UnmappedLabel] = 1,
        };
        var sets = SetNames
            .Select(name => new ExternalSetResult(Evaluation(name), new ConversionCounts(210, 200, skipped, 12, 9, 0, 7)))
            .ToList();
        return new ExternalEvaluationReport(
            new string('a', 64),
            EvaluationSettings.Default,
            pins,
            sets);
    }

    /// <summary>
    ///     Builds the end-to-end evaluation of a set with fixed figures: 190 of 200 correct.
    /// </summary>
    /// <param name="name">The set name.</param>
    /// <returns>The evaluation.</returns>
    private static SetEvaluation Evaluation(string name) =>
        new(
            name,
            200,
            198,
            3,
            199,
            190,
            180,
            182,
            170,
            [new GroupTally("source-a", 120, 115, 108), new GroupTally("source-b", 80, 75, 72)],
            [new GroupTally("lead.noun", 10, 8, 7), new GroupTally("lead.verb", 190, 182, 173)],
            [new GroupTally("<0.600", 5, 2, 0), new GroupTally("0.600-0.899", 15, 12, 0), new GroupTally(">=0.900", 179, 175, 0), new GroupTally("none", 1, 1, 0)],
            new BootstrapInterval(40, 500, 300, 700, true),
            new ParityCounts(198, 0, 0),
            new BootstrapInterval(40, 9500, 9450, 9540, true));

    /// <summary>
    ///     Gets all the lines of a file text, the header first.
    /// </summary>
    /// <param name="text">The text, which ends with a line feed.</param>
    /// <returns>The lines.</returns>
    private static List<string> Lines(string text) => [.. text.TrimEnd('\n').Split('\n')];
}
