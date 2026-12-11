using System.Text.RegularExpressions;
using DemaConsulting.Speech.Text.En.Trainer.ExternalEvaluationSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.ExternalEvaluationSubsystem;

/// <summary>
///     Unit tests for <see cref="EvaluateExternalCommand"/>: the command line, the cache guard, the fetch option, the
///     fail-closed behavior, the printed report and the write and check of the external record, run in
///     memory on a trained fixture model and fake archives.
/// </summary>
public sealed class EvaluateExternalCommandTests
{
    /// <summary>The names of the six record files in ordinal order.</summary>
    private static readonly string[] RecordFiles =
    [
        "by-source.tsv", "confidence.tsv", "conversion.tsv", "per-reading.tsv", "sources.tsv", "summary.tsv",
    ];

    /// <summary>Proves help prints the usage and exits with zero.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_Help_PrintsUsageAndExitsZero()
    {
        // Arrange
        using var training = new TrainingFixture();

        // Act
        var (exitCode, output, _) = CommandHarness.EvaluateExternal(training, null, "--help");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("Usage: evaluate-external", output, StringComparison.Ordinal);
        Assert.Contains("--fetch", output, StringComparison.Ordinal);
    }

    /// <summary>Proves a bad command line is a usage error that names the problem.</summary>
    [Theory]
    [InlineData("--bogus", "unknown option")]
    [InlineData("--set", "needs a value")]
    [InlineData("--pins=", "needs a value")]
    public void EvaluateExternalCommand_Run_BadCommandLine_ExitsTwoNamingTheProblem(string argument, string message)
    {
        // Arrange
        using var training = new TrainingFixture();

        // Act
        var (exitCode, output, error) = CommandHarness.EvaluateExternal(training, null, argument);

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains(message, error, StringComparison.Ordinal);
        Assert.Equal(string.Empty, output);
    }

    /// <summary>Proves an unknown set name and the combination of write and check are usage errors.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_UnknownSetOrWriteWithCheck_ExitsTwo()
    {
        // Arrange
        using var training = new TrainingFixture();

        // Act
        var unknown = CommandHarness.EvaluateExternal(training, null, "--set", "whd-secret");
        var both = CommandHarness.EvaluateExternal(training, null, "--write", "--check");

        // Assert
        Assert.Equal(2, unknown.ExitCode);
        Assert.Contains("unknown set", unknown.Error, StringComparison.Ordinal);
        Assert.Equal(2, both.ExitCode);
        Assert.Contains("cannot be combined", both.Error, StringComparison.Ordinal);
    }

    /// <summary>Proves a missing model, missing pins and a missing data folder are input errors that name the problem.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_MissingPinsOrModel_ExitsTwo()
    {
        // Arrange: one run without a trained model, one with a model but pins that do not exist, one without any pins option, one with a data folder that does not exist
        using var rig = new ExternalEvaluationRig();
        using var untrained = new TrainingFixture();
        var missingPins = Path.Combine(rig.External.Folder, "missing.json");

        // Act
        var noModel = CommandHarness.EvaluateExternal(untrained, null, "--model-dir", untrained.ModelDirectory, "--pins", missingPins);
        var noPins = CommandHarness.EvaluateExternal(rig.Training, rig.External.Fetcher(), "--model-dir", rig.ModelDirectory, "--pins", missingPins, "--cache", rig.CacheDirectory);
        var defaultPins = CommandHarness.EvaluateExternal(rig.Training, rig.External.Fetcher(), "--model-dir", rig.ModelDirectory, "--cache", rig.CacheDirectory);
        var noData = CommandHarness.EvaluateExternal(rig.Training, null, "--data", Path.Combine(rig.External.Folder, "no-data"));

        // Assert
        Assert.Equal(2, noModel.ExitCode);
        Assert.Contains("heteronyms.bin", noModel.Error, StringComparison.Ordinal);
        Assert.Equal(2, noPins.ExitCode);
        Assert.Contains("pins file", noPins.Error, StringComparison.Ordinal);
        Assert.Equal(2, defaultPins.ExitCode);
        Assert.Contains("pins file", defaultPins.Error, StringComparison.Ordinal);
        Assert.Equal(2, noData.ExitCode);
        Assert.Contains("data folder", noData.Error, StringComparison.Ordinal);
        Assert.All(new[] { noModel, noPins, defaultPins, noData }, result => Assert.Equal(string.Empty, result.Output));
        Assert.Equal(0, rig.External.FetchCount);
    }

    /// <summary>Proves a cache folder inside the repository but outside the ignored external folder is refused before anything is fetched.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_CacheInRepositoryOutsideIgnoredFolder_ExitsTwo()
    {
        // Arrange
        using var rig = new ExternalEvaluationRig();
        var insideRepository = Path.Combine(rig.Training.BaseDirectory, "cache");
        var insideData = Path.Combine(rig.Training.Root, "other");

        // Act
        var first = rig.Run("--fetch", "--cache", insideRepository);
        var second = rig.Run("--fetch", "--cache", insideData);
        var third = rig.Run("--fetch", "--cache", rig.Training.Root);

        // Assert
        Assert.All(new[] { first, second, third }, result =>
        {
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("cache folder must be", result.Error, StringComparison.Ordinal);
            Assert.Equal(string.Empty, result.Output);
        });
        Assert.Equal(0, rig.External.FetchCount);
        Assert.False(Directory.Exists(insideRepository));
        Assert.False(Directory.Exists(insideData));
    }

    /// <summary>Proves an outside cache folder that links into the repository is refused before anything is fetched, and a plain outside folder is accepted.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_CacheLinkedIntoRepository_ExitsTwo()
    {
        // Arrange: a link outside the repository that points at a tracked folder inside it
        using var rig = new ExternalEvaluationRig();
        var tracked = Path.Combine(rig.Training.BaseDirectory, "tracked");
        Directory.CreateDirectory(tracked);
        var link = rig.External.NewFolder("linked-cache");
        Assert.SkipUnless(DirectoryLink.TryCreate(link, tracked), DirectoryLink.SkipReason);
        (int ExitCode, string Output, string Error) linked, below, plain;
        try
        {
            // Act
            linked = rig.Run("--fetch", "--cache", link);
            below = rig.Run("--fetch", "--cache", Path.Combine(link, "sub"));
            plain = rig.Run("--fetch", "--set", "bench");
        }
        finally
        {
            // Remove the link itself first so the fixture's recursive delete never meets it
            Directory.Delete(link, false);
        }

        // Assert
        Assert.All(new[] { linked, below }, result =>
        {
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("cache folder must be", result.Error, StringComparison.Ordinal);
            Assert.Equal(string.Empty, result.Output);
        });
        Assert.Empty(Directory.EnumerateFileSystemEntries(tracked));
        Assert.Equal(0, plain.ExitCode);
    }

    /// <summary>Proves the default cache is the external folder of the data folder, a folder inside it and a folder outside the repository are accepted.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_DefaultAndOutsideCache_AreAccepted()
    {
        // Arrange
        using var rig = new ExternalEvaluationRig();
        var defaultCache = Path.Combine(rig.Training.Root, "external");

        // Act
        var byDefault = CommandHarness.EvaluateExternal(rig.Training, rig.External.Fetcher(), "--model-dir", rig.ModelDirectory, "--pins", rig.External.PinsPath, "--fetch", "--set", "bench");
        var inside = rig.Run("--fetch", "--set", "bench", "--cache", Path.Combine(defaultCache, "sub"));
        var outside = rig.Run("--fetch", "--set", "bench");

        // Assert
        Assert.Equal(0, byDefault.ExitCode);
        Assert.Contains($"cache {defaultCache}", byDefault.Output, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path.Combine(defaultCache, "bench", ExternalContent.BenchCommit)));
        Assert.Equal(0, inside.ExitCode);
        Assert.True(Directory.Exists(Path.Combine(defaultCache, "sub", "bench", ExternalContent.BenchCommit)));
        Assert.Equal(0, outside.ExitCode);
        Assert.True(Directory.Exists(Path.Combine(rig.CacheDirectory, "bench", ExternalContent.BenchCommit)));
    }

    /// <summary>Proves selecting sets fetches and evaluates only the sources those sets need.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_SetSelection_FetchesAndEvaluatesOnlyNeededSources()
    {
        // Arrange
        using var rig = new ExternalEvaluationRig();
        var otherCache = rig.External.NewFolder("other-cache");

        // Act
        var bench = rig.Run("--fetch", "--set", "bench");
        var benchFetches = rig.External.FetchedUris.ToList();
        var whd = rig.Run("--fetch", "--set", "whd-eval", "--cache", otherCache);

        // Assert
        Assert.Equal(0, bench.ExitCode);
        Assert.Equal([rig.External.Pins.Find("bench").Archive], benchFetches);
        Assert.Contains("set bench", bench.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("set whd", bench.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("source whd", bench.Output, StringComparison.Ordinal);
        Assert.All(ExternalSourceFixture.FilesBelow(rig.CacheDirectory), path => Assert.StartsWith("bench/", path, StringComparison.Ordinal));
        Assert.Equal(0, whd.ExitCode);
        Assert.Equal([rig.External.Pins.Find("bench").Archive, rig.External.Pins.Find("whd").Archive], rig.External.FetchedUris);
        Assert.Contains("set whd-eval", whd.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("set whd-train", whd.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("set bench", whd.Output, StringComparison.Ordinal);
    }

    /// <summary>Proves a pinned file that is not in the expected format stops the command with an error that names the file and no figures.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_MalformedData_ExitsTwoWithNoFigures()
    {
        // Arrange: the pins describe the malformed file exactly, so only the format is wrong
        var content = ExternalContent.Standard();
        content.WhdFiles["data/eval/lead.tsv"] = "not the expected header\n";
        using var rig = new ExternalEvaluationRig(content);

        // Act
        var (exitCode, output, error) = rig.Run("--fetch");

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("data/eval/lead.tsv", error, StringComparison.Ordinal);
        Assert.Equal(string.Empty, output);
    }

    /// <summary>Proves a pinned benchmark whose item has a non-numeric or wrong-length position stops the command with data-error exit code 2 and no figures.</summary>
    [Theory]
    [InlineData("""["0",4]""")]
    [InlineData("""[null,4]""")]
    [InlineData("""[true,4]""")]
    [InlineData("""[0]""")]
    public void EvaluateExternalCommand_Run_MalformedBenchPosition_ExitsTwoWithNoFigures(string position)
    {
        // Arrange: the pins describe the malformed file exactly, so only the item is wrong
        var content = ExternalContent.Standard();
        content.BenchDocument =
            """{"lang":"en","items":{"item-1":{"text":"lead","word":"lead","pos":POSITION,"answer":"a","src":"v1"}}}"""
                .Replace("POSITION", position, StringComparison.Ordinal);
        using var rig = new ExternalEvaluationRig(content);

        // Act
        var (exitCode, output, error) = rig.Run("--fetch");

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("item 'item-1' has no usable 'pos'", error, StringComparison.Ordinal);
        Assert.Equal(string.Empty, output);
    }

    /// <summary>Proves the report prints, for each set, the row counts, the skips by reason, the accuracy with its interval, the three baselines, the improvement and parity, and never a sentence or an external label.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_Report_PrintsCountsBaselinesAndIntervalsWithoutDatasetText()
    {
        // Arrange
        using var rig = new ExternalEvaluationRig();

        // Act
        var (exitCode, output, error) = rig.Run("--fetch");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.Contains("set whd-eval: 5 rows read, 5 used; skipped: bad-offsets 0, duplicate-of-whd 0, reading-not-candidate 0, unknown-form 0, unmapped-label 0", output, StringComparison.Ordinal);
        Assert.Contains("set whd-train: 3 rows read, 3 used; skipped: bad-offsets 0, duplicate-of-whd 0, reading-not-candidate 0, unknown-form 0, unmapped-label 0", output, StringComparison.Ordinal);
        Assert.Contains("set bench: 6 rows read, 4 used; skipped: bad-offsets 0, duplicate-of-whd 2, reading-not-candidate 0, unknown-form 0, unmapped-label 0", output, StringComparison.Ordinal);
        Assert.Matches(@"model accuracy\s+\d+\.\d\d% \(\d+/5\), interval \[\d+\.\d\d%, \d+\.\d\d%\] over \d+ clusters", output);
        Assert.Matches(@"own-UPOS baseline\s+\d+\.\d\d% \(\d+/5\)", output);
        Assert.Matches(@"majority baseline\s+\d+\.\d\d% \(\d+/5\)", output);
        Assert.Matches(@"always-default \(first-candidate\) \d+\.\d\d% \(\d+/5\)", output);
        Assert.Matches(@"improvement over own-UPOS [+-]?\d+\.\d\d%, interval \[[+-]?\d+\.\d\d%, [+-]?\d+\.\d\d%\]", output);
        Assert.Matches(@"parity: \d+ compared, 0 mismatched, 0 suppressed", output);
        Assert.Contains("evaluate-external:   confidence ", output, StringComparison.Ordinal);
        AssertNoDatasetText(rig.External.Content, output + error);
    }

    /// <summary>Proves the removed seed study is gone: --seeds is an unknown option, and a run prints no seed line and retrains nothing.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_SeedsOption_IsRemovedAndNoSeedLinesArePrinted()
    {
        // Arrange
        using var rig = new ExternalEvaluationRig();

        // Act
        var removed = rig.Run("--fetch", "--seeds");
        var run = rig.Run("--fetch");

        // Assert
        Assert.Equal(2, removed.ExitCode);
        Assert.Contains("unknown option '--seeds'", removed.Error, StringComparison.Ordinal);
        Assert.Equal(0, run.ExitCode);
        Assert.DoesNotContain("seed", run.Output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("--seeds", EvaluateExternalCommand.Usage, StringComparison.Ordinal);
    }

    /// <summary>Proves the external content cannot influence the model: the model under test is the same whatever the external content is, and only the figures on the external rows differ.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_ExternalContent_ChangesOnlyTheFigures()
    {
        // Arrange: a second external source with other sentences and the opposite labels
        var other = ExternalContent.Standard();
        other.WhdMapping.Clear();
        other.WhdMapping.AddRange([["lead_guide", "lead.noun"], ["lead_metal", "lead.verb"], ["wind_air", "wind.noun"]]);
        other.AddWhdRow("eval", "extra", "lead", "lead_guide", "Nobody wanted to lead the others.");
        other.AddWhdRow("train", "extra", "lead", "lead_metal", "A lead sheet covered the window.");
        using var first = new ExternalEvaluationRig();
        using var second = new ExternalEvaluationRig(other);

        // Act
        var firstRun = first.Run("--fetch");
        var secondRun = second.Run("--fetch");

        // Assert
        Assert.Equal(0, firstRun.ExitCode);
        Assert.Equal(0, secondRun.ExitCode);
        Assert.Equal(ModelHash(firstRun.Output), ModelHash(secondRun.Output));
        Assert.NotEqual(AccuracyLines(firstRun.Output), AccuracyLines(secondRun.Output));
    }

    /// <summary>Proves writing the record twice gives byte-identical files, and the files are the six expected ones.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_WriteTwice_ProducesIdenticalFiles()
    {
        // Arrange
        using var rig = new ExternalEvaluationRig();
        var first = rig.External.NewFolder("record-1");
        var second = rig.External.NewFolder("record-2");

        // Act
        var one = rig.Run("--fetch", "--write", "--record-dir", first);
        var two = rig.Run("--write", "--record-dir", second);

        // Assert
        Assert.Equal(0, one.ExitCode);
        Assert.Equal(0, two.ExitCode);
        Assert.Equal(RecordFiles, ExternalSourceFixture.FilesBelow(first));
        Assert.Equal(RecordFiles, ExternalSourceFixture.FilesBelow(second));
        Assert.All(RecordFiles, name => Assert.Equal(File.ReadAllBytes(Path.Combine(first, name)), File.ReadAllBytes(Path.Combine(second, name))));
    }

    /// <summary>Proves the external record folder holds exactly the record: an obsolete seeds.tsv or another unexpected file makes --check exit one and name it while the record files alone are current, a README is allowed, and --write deletes the obsolete file and says so.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_UnexpectedFilesInTheRecordFolder_CheckNamesThemAndWriteDeletesTheObsoleteOnes()
    {
        // Arrange
        using var rig = new ExternalEvaluationRig();
        rig.Run("--fetch", "--write", "--record-dir", rig.RecordDirectory);
        File.WriteAllText(Path.Combine(rig.RecordDirectory, "README.md"), "# External\n");
        var clean = rig.Run("--check", "--record-dir", rig.RecordDirectory);
        File.WriteAllText(Path.Combine(rig.RecordDirectory, "seeds.tsv"), "old\n");
        File.WriteAllText(Path.Combine(rig.RecordDirectory, "cache-pointer.txt"), "somewhere\n");

        // Act
        var stale = rig.Run("--check", "--record-dir", rig.RecordDirectory);
        var write = rig.Run("--write", "--record-dir", rig.RecordDirectory);
        var after = rig.Run("--check", "--record-dir", rig.RecordDirectory);

        // Assert
        Assert.Equal(0, clean.ExitCode);
        Assert.Equal(1, stale.ExitCode);
        Assert.Contains("STALE: seeds.tsv is not part of the external evaluation record (a file of an earlier layout", stale.Output, StringComparison.Ordinal);
        Assert.Contains("STALE: cache-pointer.txt is not part of the external evaluation record", stale.Output, StringComparison.Ordinal);
        Assert.Contains("FAILED (2 files)", stale.Output, StringComparison.Ordinal);
        Assert.Equal(0, write.ExitCode);
        Assert.Contains("removed seeds.tsv", write.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(rig.RecordDirectory, "seeds.tsv")));
        Assert.True(File.Exists(Path.Combine(rig.RecordDirectory, "cache-pointer.txt")));
        Assert.Equal(1, after.ExitCode);
        Assert.Contains("FAILED (1 files)", after.Output, StringComparison.Ordinal);
    }

    /// <summary>Proves checking a current record exits zero, and checking an edited record, a record with a missing file and a missing record exits one and names the files.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_CheckStaleOrMissingRecord_ExitsOneNamingFile()
    {
        // Arrange
        using var rig = new ExternalEvaluationRig();
        rig.Run("--fetch", "--write", "--record-dir", rig.RecordDirectory);
        var current = rig.Run("--check", "--record-dir", rig.RecordDirectory);
        File.AppendAllText(Path.Combine(rig.RecordDirectory, "summary.tsv"), "tampered\n");
        File.Delete(Path.Combine(rig.RecordDirectory, "conversion.tsv"));

        // Act
        var stale = rig.Run("--check", "--record-dir", rig.RecordDirectory);
        var missing = rig.Run("--check", "--record-dir", rig.External.NewFolder("no-record"));

        // Assert
        Assert.Equal(0, current.ExitCode);
        Assert.Contains("--check: OK", current.Output, StringComparison.Ordinal);
        Assert.Equal(1, stale.ExitCode);
        Assert.Contains("STALE: summary.tsv", stale.Output, StringComparison.Ordinal);
        Assert.Contains("STALE: conversion.tsv", stale.Output, StringComparison.Ordinal);
        Assert.Contains("FAILED (2 files)", stale.Output, StringComparison.Ordinal);
        Assert.Equal(1, missing.ExitCode);
        Assert.All(RecordFiles, name => Assert.Contains($"STALE: {name}", missing.Output, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Proves the external evaluation record is written into the committed folder only by the committed run: another model folder or other
    ///     pins is an experiment (exit 2 with nothing fetched or written), and so is a record folder spelled through a path that leads to the
    ///     committed folder; a scratch record folder works.
    /// </summary>
    [Fact]
    public void EvaluateExternalCommand_Run_WriteOfAnExperiment_ExitsTwoAndLeavesTheCommittedFolderAlone()
    {
        // Arrange: the rig's model folder and fake pins are not the committed model and pins
        using var rig = new ExternalEvaluationRig();

        // Act
        var plain = rig.Run("--fetch", "--write");
        var alias = rig.Run("--fetch", "--write", "--record-dir", "docs/evaluation/other/../text-en/external");
        var scratch = rig.Run("--fetch", "--write", "--record-dir", rig.RecordDirectory);

        // Assert
        Assert.Equal(2, plain.ExitCode);
        Assert.Equal(2, alias.ExitCode);
        Assert.All(new[] { plain, alias }, result =>
        {
            Assert.Contains("make this run an experiment", result.Error, StringComparison.Ordinal);
            Assert.Contains("the model", result.Error, StringComparison.Ordinal);
            Assert.Contains("--pins", result.Error, StringComparison.Ordinal);
            Assert.Equal(string.Empty, result.Output);
        });
        Assert.False(Directory.Exists(rig.Training.CommittedEvaluationDirectory));
        Assert.Equal(0, scratch.ExitCode);
        Assert.Equal(RecordFiles, ExternalSourceFixture.FilesBelow(rig.RecordDirectory));
        Assert.False(Directory.Exists(rig.Training.CommittedEvaluationDirectory));
    }

    /// <summary>
    ///     Proves the committed run (the committed model, record and pins; no --model-dir) writes the committed external folder and checks as
    ///     current, and that a record folder that is the evaluation record's folder rather than the external one's own is refused.
    /// </summary>
    [Fact]
    public void EvaluateExternalCommand_Run_CommittedRun_WritesTheCommittedExternalFolder()
    {
        // Arrange: the committed model, record and prior, and the fake pins at the committed place of the pins
        using var training = new TrainingFixture();
        CommandHarness.TrainCommitted(training);
        using var external = new ExternalSourceFixture(training, null);
        File.Copy(external.PinsPath, Path.Combine(training.TrainerDirectory, "external-sources.json"));
        File.Copy(Path.Combine(Path.GetDirectoryName(external.PinsPath)!, "external-files.tsv"), Path.Combine(training.TrainerDirectory, "external-files.tsv"));
        var cache = external.NewFolder("cache");

        // Act
        var parent = CommandHarness.EvaluateExternal(training, external.Fetcher(), "--cache", cache, "--fetch", "--write", "--record-dir", "docs/evaluation/text-en");
        var write = CommandHarness.EvaluateExternal(training, external.Fetcher(), "--cache", cache, "--fetch", "--write");
        var check = CommandHarness.EvaluateExternal(training, external.Fetcher(), "--cache", cache, "--check");

        // Assert
        Assert.Equal(2, parent.ExitCode);
        Assert.Contains("make this run an experiment", parent.Error, StringComparison.Ordinal);
        Assert.Equal(0, write.ExitCode);
        Assert.Equal(RecordFiles, ExternalSourceFixture.FilesBelow(training.CommittedExternalDirectory));
        Assert.Equal(0, check.ExitCode);
        Assert.Contains("--check: OK", check.Output, StringComparison.Ordinal);
    }

    /// <summary>Proves the model file named with --model has no committed record taken for it: without a record beside it the evaluation settings are the code's, and its run still evaluates.</summary>
    [Fact]
    public void EvaluateExternalCommand_Run_ModelFileOfAnotherOrigin_EvaluatesWithTheCodeSettings()
    {
        // Arrange
        using var rig = new ExternalEvaluationRig();
        var lonely = rig.External.NewFolder("lonely");
        Directory.CreateDirectory(lonely);
        var model = Path.Combine(lonely, "heteronyms.bin");
        File.Copy(Path.Combine(rig.ModelDirectory, "heteronyms.bin"), model);

        // Act
        var (exitCode, output, _) = CommandHarness.EvaluateExternal(rig.Training, rig.External.Fetcher(), "--model", model, "--pins", rig.External.PinsPath, "--cache", rig.CacheDirectory, "--fetch");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains($"model {model}", output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Asserts that a text holds no sentence and no external label of the fake content.
    /// </summary>
    /// <param name="content">The fake content.</param>
    /// <param name="text">The text.</param>
    private static void AssertNoDatasetText(ExternalContent content, string text)
    {
        Assert.NotEmpty(content.Sentences);
        Assert.All(content.Sentences, sentence => Assert.DoesNotContain(sentence, text, StringComparison.Ordinal));
        Assert.All(content.Labels, label => Assert.DoesNotContain(label, text, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Gets the hash of the model under test from the first line of the output.
    /// </summary>
    /// <param name="output">The output.</param>
    /// <returns>The hash.</returns>
    private static string ModelHash(string output) =>
        Regex.Match(output, @"\(image sha256 ([0-9a-f]{64})\)").Groups[1].Value;

    /// <summary>
    ///     Gets the accuracy lines of the output.
    /// </summary>
    /// <param name="output">The output.</param>
    /// <returns>The lines.</returns>
    private static List<string> AccuracyLines(string output) =>
        [.. Regex.Matches(output, @"model accuracy[^\n]*").Select(static match => match.Value)];
}
