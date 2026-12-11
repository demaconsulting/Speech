using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="EvaluateCommand"/>: the command line, which sets are read, the quality gate exit
///     codes, the bootstrap margin, the flip report, the benchmark and the write and check of the evaluation record.
/// </summary>
public sealed class EvaluateCommandTests
{
    /// <summary>Proves help prints the usage and exits with zero.</summary>
    [Fact]
    public void EvaluateCommand_Run_Help_PrintsUsageAndExitsZero()
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var (exitCode, output, _) = CommandHarness.Evaluate(fixture, "--help");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("Usage: evaluate", output);
    }

    /// <summary>Proves a bad command line is a usage error that names the problem.</summary>
    [Theory]
    [InlineData("--bogus", "unknown option")]
    [InlineData("--set", "needs a value")]
    [InlineData("--seeds", "unknown option")]
    [InlineData("--refits", "needs a value")]
    [InlineData("--flips-against", "needs a value")]
    [InlineData("--refits=9", "--refits must be a whole number from 10 to 20")]
    [InlineData("--refits=21", "--refits must be a whole number from 10 to 20")]
    [InlineData("--refits=ten", "--refits must be a whole number from 10 to 20")]
    public void EvaluateCommand_Run_BadCommandLine_ExitsTwoNamingTheProblem(string argument, string message)
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var (exitCode, _, error) = CommandHarness.Evaluate(fixture, argument);

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains(message, error);
    }

    /// <summary>Proves the quality-rule options parse: --margin, --refits (which implies --margin), --flips-against and --bench, and the removed --seeds is unknown.</summary>
    [Fact]
    public void EvaluateCommand_TryParse_QualityOptions_AreParsed()
    {
        // Act
        var none = EvaluateCommand.TryParse([], out _);
        var margin = EvaluateCommand.TryParse(["--margin"], out _);
        var refits = EvaluateCommand.TryParse(["--refits", "15"], out _);
        var flips = EvaluateCommand.TryParse(["--flips-against", "previous.bin", "--bench"], out _);
        var seeds = EvaluateCommand.TryParse(["--seeds"], out var seedsError);

        // Assert
        Assert.False(none!.Margin);
        Assert.Null(none.Refits);
        Assert.Null(none.FlipsAgainst);
        Assert.False(none.Bench);
        Assert.True(margin!.Margin);
        Assert.Null(margin.Refits);
        Assert.True(refits!.Margin);
        Assert.Equal(15, refits.Refits);
        Assert.Equal("previous.bin", flips!.FlipsAgainst);
        Assert.True(flips.Bench);
        Assert.False(flips.Margin);
        Assert.Null(seeds);
        Assert.Contains("unknown option '--seeds'", seedsError, StringComparison.Ordinal);
    }

    /// <summary>Proves the usage text describes the quality-rule options and no longer mentions the seed study.</summary>
    [Fact]
    public void EvaluateCommand_Usage_DescribesTheQualityRule()
    {
        // Act
        var usage = EvaluateCommand.Usage;

        // Assert
        foreach (var option in new[] { "--margin", "--refits <n>", "--flips-against <file>", "--bench" })
        {
            Assert.Contains(option, usage, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("--seeds", usage, StringComparison.Ordinal);
    }

    /// <summary>Proves an unknown set name and the combination of write and check are usage errors.</summary>
    [Fact]
    public void EvaluateCommand_Run_UnknownSetOrWriteWithCheck_ExitsTwo()
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var unknown = CommandHarness.Evaluate(fixture, "--set", "holdout-secret");
        var both = CommandHarness.Evaluate(fixture, "--write", "--check");

        // Assert
        Assert.Equal(2, unknown.ExitCode);
        Assert.Contains("unknown set", unknown.Error);
        Assert.Equal(2, both.ExitCode);
        Assert.Contains("cannot be combined", both.Error);
    }

    /// <summary>Proves a missing model file is an input error that names the file.</summary>
    [Fact]
    public void EvaluateCommand_Run_MissingModel_ExitsTwo()
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var (exitCode, _, error) = CommandHarness.Evaluate(fixture, "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("heteronyms.bin", error);
    }

    /// <summary>Proves evaluating the development set never reads a holdout file and does not say it did.</summary>
    [Fact]
    public void EvaluateCommand_Run_DevSet_DoesNotReadHoldoutFiles()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        File.Delete(fixture.PathOf("holdout-natural.tsv"));
        File.Delete(fixture.PathOf("holdout-independent.tsv"));

        // Act
        var (exitCode, output, _) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("set dev: 8 rows", output);
        Assert.DoesNotContain("HOLDOUT", output);
    }

    /// <summary>Proves evaluating a holdout set announces that a holdout is read, and prints accuracy, baselines, the interval and parity.</summary>
    [Fact]
    public void EvaluateCommand_Run_HoldoutSet_AnnouncesAndPrintsTheFigures()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);

        // Act
        var (exitCode, output, _) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--set", "holdout-natural");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("HOLDOUT EVALUATION", output);
        Assert.Contains("model accuracy        97.50% (39/40)", output);
        Assert.Contains("first-candidate       52.50% (21/40)", output);
        Assert.Contains("improvement over own-UPOS +45.00%", output);
        Assert.Contains("parity: 40 compared, 0 mismatched, 0 suppressed", output);
        Assert.Contains("worst reading lead.verb: 20/21", output);
    }

    /// <summary>Proves the gate exits one when a gate set is below its threshold.</summary>
    [Fact]
    public void EvaluateCommand_Run_GateAccuracyBelowThreshold_ExitsOne()
    {
        // Arrange: the threshold is above the 97.5% the model reaches
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9900));

        // Act
        var (exitCode, output, _) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--gate");

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains("BELOW", output);
        Assert.Contains("GATE: FAIL", output);
    }

    /// <summary>Proves a gate set without its file is a data error: the gate exits two and names the set.</summary>
    [Fact]
    public void EvaluateCommand_Gate_MissingGateSet_ExitsTwo()
    {
        // Arrange: the committed thresholds name all four gate sets, and the fixture has no regression overlay
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);

        // Act
        var (exitCode, output, error) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--gate");

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("the gate set", error);
        Assert.DoesNotContain("GATE:", output);
    }

    /// <summary>Proves the gate run on a candidate model prints its flips against the committed record's current readings.</summary>
    [Fact]
    public void EvaluateCommand_Gate_CandidateModel_PrintsFlipsAgainstCommittedRecord()
    {
        // Arrange: a record of the trained model, then a model with no weights that always takes the first candidate
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 1));
        var recordDirectory = Path.Combine(fixture.ScratchDirectory, "record");
        CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--write", "--record-dir", recordDirectory);
        var empty = Path.Combine(fixture.BaseDirectory, "empty.bin");
        File.WriteAllBytes(empty, HeteronymModelWriter.Compile(ReadingInventory.CurrentVersion, 1f, 64f, [], []));

        // Act
        var (exitCode, output, _) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--model", empty, "--gate", "--record-dir", recordDirectory);

        // Assert: the record is unchanged, and the flips name the set, the row and the change
        Assert.Equal(0, exitCode);
        Assert.Contains("evaluate: FLIP holdout-natural ", output);
        Assert.Contains(" broken", output);
        Assert.Matches(@"FLIPS holdout-natural: fixed \d+, broken [1-9]\d*", output);
        Assert.Contains("holdout-natural\t", File.ReadAllText(Path.Combine(recordDirectory, EvaluationRecord.GateRowsFile)));
        Assert.Equal("set\tid\tgold\tprevious\tcurrent\tchange\n", File.ReadAllText(Path.Combine(recordDirectory, EvaluationRecord.FlipsFile)));
    }
    /// <summary>Proves the gate decision is made on the natural holdout even when the whole record is written in the same run.</summary>
    [Fact]
    public void EvaluateCommand_Run_GateWithWrite_DecidesOnTheNaturalHoldout()
    {
        // Arrange: a threshold the natural holdout (97.5%) meets but a lower-scoring set would not
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9600));
        var recordDirectory = Path.Combine(fixture.ScratchDirectory, "record");

        // Act
        var (exitCode, output, _) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--gate", "--write", "--record-dir", recordDirectory);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("GATE holdout-natural: 39/40 97.50%", output);
        Assert.Contains("threshold 96.00%: ok", output);
        Assert.Contains("GATE: PASS", output);
        Assert.Equal(10, Directory.GetFiles(recordDirectory).Length);
    }

    /// <summary>Proves the gate and the check together exit zero only when the gate passes and the record is current, and print both results.</summary>
    [Theory]
    [InlineData(9000, false, 0, "GATE: PASS", "--check: OK (the evaluation record is current)")]
    [InlineData(9900, false, 1, "GATE: FAIL", "--check: OK (the evaluation record is current)")]
    [InlineData(9000, true, 1, "GATE: PASS", "STALE: summary.tsv")]
    public void EvaluateCommand_Run_GatePassesRecordCurrent_ExitsZero(int threshold, bool tamper, int expectedExit, string gate, string record)
    {
        // Arrange: the record is written with the threshold under test, so it is current unless it is edited afterwards
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", threshold));
        var recordDirectory = Path.Combine(fixture.ScratchDirectory, "record");
        CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--write", "--record-dir", recordDirectory);
        if (tamper)
        {
            File.AppendAllText(Path.Combine(recordDirectory, EvaluationRecord.SummaryFile), "tampered\n");
        }

        // Act
        var (exitCode, output, _) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--gate", "--check", "--record-dir", recordDirectory);

        // Assert
        Assert.Equal(expectedExit, exitCode);
        Assert.Contains(gate, output);
        Assert.Contains(record, output);
    }

    /// <summary>Proves a harvested row without a source document stops the evaluation with a data error that names the row, and no gate verdict is printed.</summary>
    [Fact]
    public void EvaluateCommand_Run_HarvestedRowWithoutProvenance_ExitsTwoNamingTheProblem()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9000));
        var kept = fixture.Read("harvest-provenance.tsv").Split('\n').Where(line => !line.StartsWith("harvest-h00\t", StringComparison.Ordinal));
        fixture.Write("harvest-provenance.tsv", string.Join('\n', kept));

        // Act
        var (exitCode, output, error) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--gate", "--set", "holdout-natural");

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("harvest-h00", error);
        Assert.DoesNotContain("GATE:", output);
    }


    /// <summary>Proves the margin study refits the model on within-headword resamples and prints, per gate set, the statistics next to the floor, as information only.</summary>
    [Fact]
    public void EvaluateCommand_Run_Margin_PrintsTheStatisticsNextToTheFloor()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9000));

        // Act
        var (exitCode, output, _) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--margin");

        // Assert: ten refits by default, one line each, then the statistics of the one gate set; no set of the data was evaluated
        Assert.Equal(0, exitCode);
        Assert.Contains("margin study: 10 within-headword bootstrap refits, seed 7", output);
        Assert.Equal(10, System.Text.RegularExpressions.Regex.Matches(output, @"margin refit \d+/10: holdout-natural \d+/40").Count);
        Assert.Matches(@"MARGIN holdout-natural: floor 90\.00%, 10 refits: mean \d+\.\d\d%, sd \d+\.\d\d%, mean - 2 sd \d+\.\d\d% \(\d+ bp\), min \d+, max \d+ of 40", output);
        Assert.Contains("MARGIN: information only", output);
        Assert.Contains($"evaluate: concept prior {Path.Combine(modelDirectory, TrainCommand.PriorFileName)}", output);
        Assert.DoesNotContain("set dev", output);
        Assert.DoesNotContain("GATE", output);
    }

    /// <summary>Proves --refits sets the number of refits and implies --margin, and the margin statistics are the same on every run.</summary>
    [Fact]
    public void EvaluateCommand_Run_MarginWithRefits_IsDeterministic()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9000));

        // Act
        var first = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--refits", "12");
        var second = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--refits=12");

        // Assert
        Assert.Equal(0, first.ExitCode);
        Assert.Equal(0, second.ExitCode);
        Assert.Contains("margin refit 12/12", first.Output);
        static string[] Statistics(string output) => [.. output.Split('\n').Where(static line => line.StartsWith("evaluate: MARGIN ", StringComparison.Ordinal) || line.Contains("margin refit", StringComparison.Ordinal)).Select(static line => System.Text.RegularExpressions.Regex.Replace(line, @" \(fit [^)]*\)", string.Empty))];
        Assert.Equal(Statistics(first.Output), Statistics(second.Output));
    }

    /// <summary>Proves the margin study needs every gate set it names: a gate set without its file is a data error, not a skipped set.</summary>
    [Fact]
    public void EvaluateCommand_Run_MarginWithMissingGateSet_ExitsTwo()
    {
        // Arrange: the committed thresholds name four sets and the fixture has no overlay
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);

        // Act
        var (exitCode, _, error) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--margin");

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("the gate set", error);
    }

    /// <summary>Proves --prior is parsed, and that the quality-rule usage text names it.</summary>
    [Fact]
    public void EvaluateCommand_TryParse_Prior_IsParsedAndDocumented()
    {
        // Act
        var none = EvaluateCommand.TryParse([], out _);
        var prior = EvaluateCommand.TryParse(["--prior", "p.tsv"], out _);
        var inline = EvaluateCommand.TryParse(["--prior=q.tsv"], out _);
        var missing = EvaluateCommand.TryParse(["--prior"], out var error);

        // Assert
        Assert.Null(none!.Prior);
        Assert.Equal("p.tsv", prior!.Prior);
        Assert.Equal("q.tsv", inline!.Prior);
        Assert.Null(missing);
        Assert.Contains("needs a value", error, StringComparison.Ordinal);
        Assert.Contains("--prior <file>", EvaluateCommand.Usage, StringComparison.Ordinal);
    }

    /// <summary>Proves the prior of a margin run is found where the model lives: explicit file, model folder, the folder of a --model file, else the committed one only for the committed model.</summary>
    [Fact]
    public void EvaluateCommand_ResolvePriorPath_FollowsTheModel()
    {
        // Arrange
        var repository = Path.Combine(Path.GetTempPath(), "repo-" + Guid.NewGuid().ToString("N"));
        var trainer = Path.Combine(repository, "tools", "DemaConsulting.Speech.Text.En.Trainer");
        var committedPrior = Path.Combine(trainer, TrainCommand.PriorFileName);
        var committedModel = Path.Combine(repository, "src", "DemaConsulting.Speech.Text.En", "Resources", TrainCommand.ModelFileName);
        var folder = Path.Combine(Path.GetTempPath(), "model-" + Guid.NewGuid().ToString("N"));
        var elsewhere = Path.Combine(Path.GetTempPath(), "other-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(elsewhere);
        try
        {
            var current = Path.GetTempPath();
            var modelFile = Path.Combine(folder, "candidate.bin");
            static EvaluateCommand.EvaluateOptions Options(params string[] args) => EvaluateCommand.TryParse(args, out _)!;

            // Act / Assert: nothing given is the committed prior
            Assert.Equal(committedPrior, EvaluateCommand.ResolvePriorPath(Options(), null, committedModel, repository, current));

            // a model folder holds its own prior
            Assert.Equal(Path.Combine(folder, TrainCommand.PriorFileName), EvaluateCommand.ResolvePriorPath(Options("--model-dir", folder), folder, Path.Combine(folder, TrainCommand.ModelFileName), repository, current));

            // a --model file without a prior beside it has none to tell, whatever the committed one is
            Assert.Null(EvaluateCommand.ResolvePriorPath(Options("--model", modelFile), null, modelFile, repository, current));

            // a prior beside the --model file is the one
            File.WriteAllText(Path.Combine(folder, TrainCommand.PriorFileName), "x");
            Assert.Equal(Path.Combine(folder, TrainCommand.PriorFileName), EvaluateCommand.ResolvePriorPath(Options("--model", modelFile), null, modelFile, repository, current));

            // an explicit prior wins over all of them
            var explicitPrior = Path.Combine(elsewhere, "mine.tsv");
            Assert.Equal(explicitPrior, EvaluateCommand.ResolvePriorPath(Options("--model", modelFile, "--prior", explicitPrior), null, modelFile, repository, current));
            Assert.Equal(explicitPrior, EvaluateCommand.ResolvePriorPath(Options("--model-dir", folder, "--prior", explicitPrior), folder, Path.Combine(folder, TrainCommand.ModelFileName), repository, current));

            // the committed model named with --model keeps the committed prior
            Assert.Equal(committedPrior, EvaluateCommand.ResolvePriorPath(Options("--model", committedModel), null, committedModel, repository, current));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
            Directory.Delete(elsewhere, recursive: true);
        }
    }

    /// <summary>Proves a margin run of --model takes the prior from the model's own folder, and says which file it used.</summary>
    [Fact]
    public void EvaluateCommand_Run_MarginOfModelFile_UsesThePriorBesideTheModel()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        WriteOverlays(fixture);
        var priorFile = Path.Combine(modelDirectory, TrainCommand.PriorFileName);

        // Act: no --model-dir, so the committed prior location (which the fixture lacks) must not be what is read
        var (exitCode, output, error) = CommandHarness.Evaluate(fixture, "--model", Path.Combine(modelDirectory, TrainCommand.ModelFileName), "--margin");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.Contains($"evaluate: concept prior {priorFile}", output, StringComparison.Ordinal);
        Assert.Contains($"prior {ConceptPrior.Load(priorFile, ConceptCatalog.Embedded).Sha256}", output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves a margin run (and so --write and --check) of a model whose prior cannot be told is refused, naming --prior, unless --prior
    ///     names the file; and that the model's recipe (its training record) is then required too and never guessed: without --record the
    ///     run is refused naming --record and --model-dir (thread D: the committed record is not the recipe of a model elsewhere).
    /// </summary>
    [Fact]
    public void EvaluateCommand_Run_MarginOfModelFileWithoutPrior_ExitsTwoUnlessPriorIsGiven()
    {
        // Arrange: the model alone, copied to a folder that holds no prior and no record
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        WriteOverlays(fixture);
        var lonely = Path.Combine(fixture.BaseDirectory, "lonely");
        Directory.CreateDirectory(lonely);
        var model = Path.Combine(lonely, TrainCommand.ModelFileName);
        File.Copy(Path.Combine(modelDirectory, TrainCommand.ModelFileName), model);
        var priorFile = Path.Combine(modelDirectory, TrainCommand.PriorFileName);
        var recordFile = Path.Combine(modelDirectory, TrainCommand.RecordFileName);

        // Act
        var margin = CommandHarness.Evaluate(fixture, "--model", model, "--margin");
        var check = CommandHarness.Evaluate(fixture, "--model", model, "--check", "--record-dir", fixture.BaseDirectory);
        var noRecord = CommandHarness.Evaluate(fixture, "--model", model, "--margin", "--prior", priorFile);
        var given = CommandHarness.Evaluate(fixture, "--model", model, "--margin", "--prior", priorFile, "--record", recordFile);
        var noMargin = CommandHarness.Evaluate(fixture, "--model", model, "--set", "dev");

        // Assert
        Assert.Equal(2, margin.ExitCode);
        Assert.Contains("cannot be determined", margin.Error, StringComparison.Ordinal);
        Assert.Contains("--prior", margin.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("margin study:", margin.Output, StringComparison.Ordinal);
        Assert.Equal(2, check.ExitCode);
        Assert.Contains("cannot be determined", check.Error, StringComparison.Ordinal);
        Assert.Equal(2, noRecord.ExitCode);
        Assert.Contains("training record", noRecord.Error, StringComparison.Ordinal);
        Assert.Contains("--record <file>", noRecord.Error, StringComparison.Ordinal);
        Assert.Contains("--model-dir <dir>", noRecord.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("margin study:", noRecord.Output, StringComparison.Ordinal);
        Assert.Equal(0, given.ExitCode);
        Assert.Contains($"evaluate: concept prior {priorFile}", given.Output, StringComparison.Ordinal);
        Assert.Equal(0, noMargin.ExitCode);
    }

    /// <summary>Proves the margin is part of the deterministic record: written, checked as current, and a different number of refits is refused.</summary>
    [Fact]
    public void EvaluateCommand_Run_WriteThenCheck_RecordsTheMargin()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9000));
        var recordDirectory = Path.Combine(fixture.ScratchDirectory, "record");

        // Act
        var write = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--write", "--record-dir", recordDirectory);
        var check = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--check", "--record-dir", recordDirectory);
        var other = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--check", "--refits", "11", "--record-dir", recordDirectory);
        File.AppendAllText(Path.Combine(recordDirectory, EvaluationRecord.MarginFile), "tampered\n");
        var stale = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--check", "--record-dir", recordDirectory);

        // Assert
        Assert.Equal(0, write.ExitCode);
        Assert.Equal(0, check.ExitCode);
        Assert.Equal(2, other.ExitCode);
        Assert.Contains("differs from the 10 refits of the record", other.Error);
        Assert.Equal(1, stale.ExitCode);
        Assert.Contains("STALE: margin.tsv", stale.Output);
        var lines = File.ReadAllLines(Path.Combine(recordDirectory, EvaluationRecord.MarginFile));
        Assert.StartsWith("set\trows\tfloor_bp\tshipped_correct", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("holdout-natural\t40\t9000\t39\t9750\t10\t7\t", lines[1], StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves the record folder holds exactly the record: an obsolete seeds.tsv or any other unexpected file makes --check exit one and
    ///     name it (the record files alone are current), the README and the external folder are allowed, and --write deletes the obsolete
    ///     file, says so, and leaves the other file alone (which --check then still names).
    /// </summary>
    [Fact]
    public void EvaluateCommand_Run_UnexpectedFilesInTheRecordFolder_CheckNamesThemAndWriteDeletesTheObsoleteOnes()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9000));
        var recordDirectory = Path.Combine(fixture.ScratchDirectory, "record");
        Assert.Equal(0, CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--write", "--record-dir", recordDirectory).ExitCode);
        File.WriteAllText(Path.Combine(recordDirectory, "README.md"), "# Record\n");
        Directory.CreateDirectory(Path.Combine(recordDirectory, "external"));
        var clean = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--check", "--record-dir", recordDirectory);
        File.WriteAllText(Path.Combine(recordDirectory, "seeds.tsv"), "old\n");
        File.WriteAllText(Path.Combine(recordDirectory, "notes.txt"), "mine\n");

        // Act
        var stale = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--check", "--record-dir", recordDirectory);
        var write = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--write", "--record-dir", recordDirectory);
        var after = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--check", "--record-dir", recordDirectory);

        // Assert
        Assert.Equal(0, clean.ExitCode);
        Assert.Equal(1, stale.ExitCode);
        Assert.Contains("STALE: seeds.tsv is not part of the evaluation record (a file of an earlier layout", stale.Output, StringComparison.Ordinal);
        Assert.Contains("STALE: notes.txt is not part of the evaluation record", stale.Output, StringComparison.Ordinal);
        Assert.Contains("FAILED (2 files)", stale.Output, StringComparison.Ordinal);
        Assert.Equal(0, write.ExitCode);
        Assert.Contains("removed seeds.tsv", write.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(recordDirectory, "seeds.tsv")));
        Assert.True(File.Exists(Path.Combine(recordDirectory, "notes.txt")));
        Assert.Equal(1, after.ExitCode);
        Assert.Contains("FAILED (1 files)", after.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("seeds.tsv", after.Output, StringComparison.Ordinal);
    }

    /// <summary>Proves the flip report against a previous model lists the headwords whose decisions changed, per set, and no headword for the same model.</summary>
    [Fact]
    public void EvaluateCommand_Run_FlipsAgainst_ListsTheChangedHeadwords()
    {
        // Arrange: a previous model without weights, which always takes the first candidate
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9000));
        var empty = Path.Combine(fixture.BaseDirectory, "empty.bin");
        File.WriteAllBytes(empty, HeteronymModelWriter.Compile(ReadingInventory.CurrentVersion, 1f, 64f, [], []));
        var same = Path.Combine(modelDirectory, TrainCommand.ModelFileName);

        // Act
        var changed = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--flips-against", empty);
        var unchanged = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--flips-against", same);

        // Assert: the trained model fixes rows of lead against the weightless one; against itself nothing changes
        Assert.Equal(0, changed.ExitCode);
        Assert.Matches(@"FLIPS-AGAINST train: \d+ rows, fixed [1-9]\d*, broken \d+, changed \d+, 1 headwords changed", changed.Output);
        Assert.Matches(@"FLIPS-AGAINST holdout-natural: 40 rows, fixed \d+, broken \d+, changed \d+, \d headwords changed", changed.Output);
        Assert.Contains("FLIPS-AGAINST train lead: fixed", changed.Output);
        Assert.Contains("FLIPS-AGAINST headwords changed (1): lead", changed.Output);
        Assert.Equal(0, unchanged.ExitCode);
        Assert.Contains("FLIPS-AGAINST headwords changed: none", unchanged.Output);
        Assert.DoesNotContain("FLIPS-AGAINST train lead", unchanged.Output);
    }

    /// <summary>Proves a previous model that does not exist is a usage or data error.</summary>
    [Fact]
    public void EvaluateCommand_Run_FlipsAgainstMissingFile_ExitsTwo()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9000));

        // Act
        var (exitCode, _, error) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--flips-against", Path.Combine(fixture.BaseDirectory, "nothing.bin"));

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("nothing.bin", error);
    }

    /// <summary>Proves the benchmark prints a median per target for the concept layer, the extraction, the classification and the analyzer, without asserting any timing.</summary>
    [Fact]
    public void EvaluateCommand_Run_Bench_PrintsTheCostsPerTarget()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);

        // Act
        var (exitCode, output, _) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--bench");

        // Assert: the format only; the numbers depend on the machine
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("set dev", output);
        foreach (var path in new[] { "concept layer", @"feature extraction \(features \+ concepts\)", @"classification \(extraction \+ scoring \+ cues\)", @"model scoring \(weight lookups\)", "analyzer over the sentence" })
        {
            Assert.Matches($@"bench: {path}: median \d+ ns per (target|sentence) \(fastest \d+, slowest \d+\)", output);
        }
    }

    /// <summary>Proves the evaluation record can be written, then checks as current, and an edited or missing file is reported as stale.</summary>
    [Fact]
    public void EvaluateCommand_Run_WriteThenCheck_MatchesAndDetectsEditedRecord()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        var recordDirectory = Path.Combine(fixture.ScratchDirectory, "record");

        // Act
        var write = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--write", "--record-dir", recordDirectory);
        var written = Directory.GetFiles(recordDirectory).Length;
        var fresh = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--check", "--record-dir", recordDirectory);
        File.AppendAllText(Path.Combine(recordDirectory, EvaluationRecord.SummaryFile), "tampered\n");
        File.Delete(Path.Combine(recordDirectory, EvaluationRecord.GateFile));
        var stale = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--check", "--record-dir", recordDirectory);

        // Assert
        Assert.Equal(0, write.ExitCode);
        Assert.Equal(10, written);
        Assert.Equal(0, fresh.ExitCode);
        Assert.Contains("OK", fresh.Output);
        Assert.Equal(1, stale.ExitCode);
        Assert.Contains("STALE: summary.tsv", stale.Output);
        Assert.Contains("STALE: gate.tsv", stale.Output);
    }

    /// <summary>Proves the overlays are evaluated on request with and without the cue priors, by slice, with the cue-unsolvable rows verified, and read no holdout.</summary>
    [Fact]
    public void EvaluateCommand_Run_OverlaySets_ReportedWithAndWithoutCues()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        WriteOverlays(fixture);

        // Act
        var (exitCode, output, _) = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--set", "regression", "--set", "generalization");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("HOLDOUT", output);
        Assert.Contains("set regression: 2 rows", output);
        Assert.Contains("set generalization: 3 rows", output);
        Assert.Contains("regression slice all: 2 rows, 2 clusters; with cues 2/2 100.00%", output);
        Assert.Contains("model only 2/2 100.00%", output);
        Assert.Contains("generalization slice all: 3 rows, 2 clusters; with cues 3/3 100.00%", output);
        Assert.Contains("cue effect 0.00% [0.00%, 0.00%]; cue fired 0, changed 0", output);
        Assert.Contains("cue-unsolvable check: 1 rows", output);
        Assert.Contains("generalization slice kind:novel-vocabulary", output);
    }

    /// <summary>Proves a missing overlay file asked for by name and a row marked cue_unsolvable=yes that a cue test fires on are data errors, and an overlay without rows is skipped.</summary>
    [Fact]
    public void EvaluateCommand_Run_OverlayMissingViolatedOrEmpty_ExitsTwoOrSkips()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        var missing = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--set", "regression");
        fixture.WriteGeneralization();
        var empty = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--set", "generalization");
        fixture.WriteGeneralization(("gen-0001", "lead.verb", "Yesterday we lead the team.", "novel-construction", "lead:past", "yes"));

        // Act
        var violated = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--set", "generalization");

        // Assert
        Assert.Equal(2, missing.ExitCode);
        Assert.Contains("regression.tsv", missing.Error);
        Assert.Equal(0, empty.ExitCode);
        Assert.Contains("overlay generalization: the file has no rows; not evaluated", empty.Output);
        Assert.Equal(2, violated.ExitCode);
        Assert.Contains("gen-0001 (past-time cue)", violated.Error);
    }

    /// <summary>Proves the record appends the overlays after the data sets, so every earlier line stays byte-identical, and the record with overlays checks as current.</summary>
    [Fact]
    public void EvaluateCommand_Run_WriteWithOverlays_AppendsAfterTheDataSets()
    {
        // Arrange: a record without overlays, then one with them, gated on the natural holdout only
        using var fixture = new TrainingFixture("ADV", "ADV");
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9000));
        var before = Path.Combine(fixture.ScratchDirectory, "before");
        var after = Path.Combine(fixture.ScratchDirectory, "after");
        var plain = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--write", "--record-dir", before);
        WriteOverlays(fixture);

        // Act
        var write = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--write", "--record-dir", after);
        var check = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--check", "--record-dir", after);

        // Assert
        Assert.Equal(0, plain.ExitCode);
        Assert.Contains("overlay regression: regression.tsv is not in the data folder; not evaluated", plain.Output);
        Assert.Equal(0, write.ExitCode);
        Assert.Equal(0, check.ExitCode);
        foreach (var name in new[] { EvaluationRecord.SummaryFile, EvaluationRecord.BySourceFile, EvaluationRecord.ByReadingFile, EvaluationRecord.ConfidenceFile })
        {
            var old = File.ReadAllText(Path.Combine(before, name));
            var appended = File.ReadAllText(Path.Combine(after, name));
            Assert.StartsWith(old, appended, StringComparison.Ordinal);
            Assert.StartsWith("generalization\t", appended[old.Length..], StringComparison.Ordinal);
            Assert.Contains("\nregression\t", appended[old.Length..], StringComparison.Ordinal);
        }

        Assert.Equal(File.ReadAllText(Path.Combine(before, EvaluationRecord.GateFile)), File.ReadAllText(Path.Combine(after, EvaluationRecord.GateFile)));
        Assert.Equal(6, File.ReadAllLines(Path.Combine(after, EvaluationRecord.OverlayRowsFile)).Length);
        Assert.Contains("regression\tall\t2\t2\t2\t10000", File.ReadAllText(Path.Combine(after, EvaluationRecord.CuratedAblationFile)));
    }

    /// <summary>
    ///     Trains the fixture into its committed locations, as the maintainer's committed run does, and gates it on the natural holdout only
    ///     (the fixture has no overlays), so the committed evaluation, margin and record can run on it.
    /// </summary>
    /// <param name="fixture">The fixture, made with the part-of-speech hints that give the baseline no help.</param>
    private static void TrainCommittedGatedOnTheNaturalHoldout(TrainingFixture fixture)
    {
        CommandHarness.TrainCommitted(fixture);
        CommandHarness.SetGateThresholds(fixture.TrainerDirectory, ("holdout-natural", 9000));
    }

    /// <summary>Proves the committed run (the committed model, record and prior, no --model-dir) writes the evaluation record into the committed folder, also when the folder is spelled with a .. segment, and the check of it is current.</summary>
    [Fact]
    public void EvaluateCommand_Run_WriteOfTheCommittedRun_WritesTheCommittedFolderAndCheckIsCurrent()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        TrainCommittedGatedOnTheNaturalHoldout(fixture);

        // Act
        var write = CommandHarness.Evaluate(fixture, "--write");
        var written = Directory.GetFiles(fixture.CommittedEvaluationDirectory).Length;
        var check = CommandHarness.Evaluate(fixture, "--check");
        var alias = CommandHarness.Evaluate(fixture, "--check", "--record-dir", "docs/evaluation/other/../text-en");
        var gate = CommandHarness.Evaluate(fixture, "--gate", "--check");

        // Assert
        Assert.Equal(0, write.ExitCode);
        Assert.Equal(10, written);
        Assert.Equal(0, check.ExitCode);
        Assert.Equal(0, alias.ExitCode);
        Assert.Equal(0, gate.ExitCode);
        Assert.Contains("OK", check.Output);
    }

    /// <summary>
    ///     Proves an evaluation record is written into the committed folder only by the committed run: another model folder (with its own
    ///     record and prior), the same folder named through a path that spells the committed record folder differently, and a record folder that
    ///     is inside the committed evaluation records but is not the evaluation record's own are experiments that are refused with exit 2 before
    ///     anything is read, and the committed folder stays as it was (here: absent). A scratch record folder works.
    /// </summary>
    /// <param name="arguments">The arguments: <c>{model}</c> stands for the trained fixture model folder.</param>
    /// <param name="message">A text the refusal contains: an experiment input, or the destination rule for a record folder that is not the committed one.</param>
    [Theory]
    [InlineData("--model-dir {model} --write", "make this run an experiment")]
    [InlineData("--model-dir {model} --write --record-dir docs/evaluation/text-en", "make this run an experiment")]
    [InlineData("--model-dir {model} --write --record-dir docs/evaluation/other/../text-en", "make this run an experiment")]
    [InlineData("--write --record-dir docs/evaluation/text-en/external", "is inside the repository")]
    [InlineData("--write --record-dir docs/evaluation/text-en/sub", "is inside the repository")]
    public void EvaluateCommand_Run_WriteOfAnExperiment_ExitsTwoAndLeavesTheCommittedFolderAlone(string arguments, string message)
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        TrainCommittedGatedOnTheNaturalHoldout(fixture);
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9000));
        var args = arguments.Split(' ').Select(argument => argument == "{model}" ? modelDirectory : argument).ToArray();

        // Act
        var (exitCode, output, error) = CommandHarness.Evaluate(fixture, args);
        var scratch = CommandHarness.Evaluate(fixture, "--model-dir", modelDirectory, "--write", "--record-dir", Path.Combine(fixture.ScratchDirectory, "scratch"));

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains(message, error, StringComparison.Ordinal);
        Assert.DoesNotContain("evaluate: wrote", output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(fixture.CommittedEvaluationDirectory));
        Assert.Equal(0, scratch.ExitCode);
        Assert.False(Directory.Exists(fixture.CommittedEvaluationDirectory));
    }

    /// <summary>Proves the margin study, the record and the check of a model file of another origin use that model's own record: the committed record is never taken for it (thread D), with --margin, --write and --check, and the message names --record and --model-dir.</summary>
    /// <param name="mode">The mode: --margin, --write or --check.</param>
    [Theory]
    [InlineData("--margin")]
    [InlineData("--write")]
    [InlineData("--check")]
    public void EvaluateCommand_Run_ModelFileOfAnotherOriginWithoutItsRecord_ExitsTwoNamingTheRecord(string mode)
    {
        // Arrange: a committed record exists, and a model file elsewhere that has no record beside it
        using var fixture = new TrainingFixture("ADV", "ADV");
        TrainCommittedGatedOnTheNaturalHoldout(fixture);
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        var lonely = Path.Combine(fixture.BaseDirectory, "lonely");
        Directory.CreateDirectory(lonely);
        var model = Path.Combine(lonely, TrainCommand.ModelFileName);
        File.Copy(Path.Combine(modelDirectory, TrainCommand.ModelFileName), model);
        var prior = Path.Combine(modelDirectory, TrainCommand.PriorFileName);

        // Act
        var (exitCode, output, error) = CommandHarness.Evaluate(fixture, "--model", model, "--prior", prior, mode, "--record-dir", Path.Combine(fixture.ScratchDirectory, "scratch"));

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("training record", error, StringComparison.Ordinal);
        Assert.Contains("--record <file>", error, StringComparison.Ordinal);
        Assert.Contains("--model-dir <dir>", error, StringComparison.Ordinal);
        Assert.DoesNotContain("margin study:", output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(fixture.ScratchDirectory, "scratch")));
    }

    /// <summary>Proves a model file with its record named by --record is refit with that record's recipe, and the committed model file named by --model uses the committed record.</summary>
    [Fact]
    public void EvaluateCommand_Run_ModelFileWithRecordOrCommittedModel_UsesTheRightRecipe()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        TrainCommittedGatedOnTheNaturalHoldout(fixture);
        var modelDirectory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(modelDirectory, ("holdout-natural", 9000));
        var lonely = Path.Combine(fixture.BaseDirectory, "lonely");
        Directory.CreateDirectory(lonely);
        var model = Path.Combine(lonely, TrainCommand.ModelFileName);
        File.Copy(Path.Combine(modelDirectory, TrainCommand.ModelFileName), model);

        // Act
        var withRecord = CommandHarness.Evaluate(fixture, "--model", model, "--prior", Path.Combine(modelDirectory, TrainCommand.PriorFileName), "--record", Path.Combine(modelDirectory, TrainCommand.RecordFileName), "--margin");
        var committed = CommandHarness.Evaluate(fixture, "--model", fixture.CommittedModel, "--margin");

        // Assert
        Assert.Equal(0, withRecord.ExitCode);
        Assert.Contains("margin study: 10", withRecord.Output, StringComparison.Ordinal);
        Assert.Equal(0, committed.ExitCode);
        Assert.Contains($"evaluate: concept prior {fixture.CommittedPrior}", committed.Output, StringComparison.Ordinal);
    }

    /// <summary>Proves a record that describes another model than the one under test (another image hash) is refused for the margin study, the record and the check, naming both hashes, and a record file that does not exist is refused.</summary>
    [Fact]
    public void EvaluateCommand_Run_RecordOfAnotherModel_ExitsTwoNamingBothImages()
    {
        // Arrange: a second model trained on more rows, so its record describes other weights
        using var fixture = new TrainingFixture("ADV", "ADV");
        var first = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(first, ("holdout-natural", 9000));
        fixture.AppendRow("train.tsv", "syn-v900", "lead.verb", "We shall lead the way again.", "lead", "synthetic");
        fixture.AppendRow("train.tsv", "syn-n900", "lead.noun", "A lead cup stood there.", "lead", "synthetic");
        var second = Path.Combine(fixture.ScratchDirectory, "model2");
        Assert.Equal(0, CommandHarness.TrainWithPrior(fixture, second).ExitCode);
        var secondRecord = TrainingRecord.Parse(File.ReadAllText(Path.Combine(second, TrainCommand.RecordFileName)));
        var firstRecord = TrainingRecord.Parse(File.ReadAllText(Path.Combine(first, TrainCommand.RecordFileName)));
        Assert.NotEqual(firstRecord.Result.ImageSha256, secondRecord.Result.ImageSha256);

        // Act
        var margin = CommandHarness.Evaluate(fixture, "--model-dir", first, "--record", Path.Combine(second, TrainCommand.RecordFileName), "--margin");
        var missing = CommandHarness.Evaluate(fixture, "--model-dir", first, "--record", Path.Combine(second, "nowhere.json"), "--margin");

        // Assert
        Assert.Equal(2, margin.ExitCode);
        Assert.Contains("describes another model", margin.Error, StringComparison.Ordinal);
        Assert.Contains(secondRecord.Result.ImageSha256, margin.Error, StringComparison.Ordinal);
        Assert.Contains(firstRecord.Result.ImageSha256, margin.Error, StringComparison.Ordinal);
        Assert.Equal(2, missing.ExitCode);
        Assert.Contains("was not found", missing.Error, StringComparison.Ordinal);
    }

    /// <summary>Proves a prior that the record of the model under test does not name (another file hash) is refused for the margin study, naming both hashes.</summary>
    [Fact]
    public void EvaluateCommand_Run_PriorTheRecordDoesNotName_ExitsTwoNamingBothHashes()
    {
        // Arrange: a prior fitted with another recipe
        using var fixture = new TrainingFixture("ADV", "ADV");
        var directory = CommandHarness.TrainFixtureModel(fixture);
        CommandHarness.SetGateThresholds(directory, ("holdout-natural", 9000));
        var other = Path.Combine(fixture.ScratchDirectory, "other-prior.tsv");
        Assert.Equal(0, CommandHarness.TrainPrior(fixture, "--model-dir", Path.Combine(fixture.ScratchDirectory, "scratch"), "--prior", other, "--prune", "0").ExitCode);
        var recorded = TrainingRecord.Parse(File.ReadAllText(Path.Combine(directory, TrainCommand.RecordFileName))).Inputs.ConceptPriorSha256;

        // Act
        var (exitCode, output, error) = CommandHarness.Evaluate(fixture, "--model-dir", directory, "--prior", other, "--margin");

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("is not the prior the model under test was trained with", error, StringComparison.Ordinal);
        Assert.Contains(recorded, error, StringComparison.Ordinal);
        Assert.Contains(ConceptPrior.Load(other, ConceptCatalog.Embedded).Sha256, error, StringComparison.Ordinal);
        Assert.DoesNotContain("margin study:", output, StringComparison.Ordinal);
    }

    /// <summary>Proves a model folder without a record is refused for the margin study (it has no recipe) while a plain evaluation of it still runs.</summary>
    [Fact]
    public void EvaluateCommand_Run_ModelFolderWithoutRecord_RefusesTheMarginButEvaluates()
    {
        // Arrange
        using var fixture = new TrainingFixture("ADV", "ADV");
        var directory = CommandHarness.TrainFixtureModel(fixture);
        File.Delete(Path.Combine(directory, TrainCommand.RecordFileName));

        // Act
        var margin = CommandHarness.Evaluate(fixture, "--model-dir", directory, "--margin");
        var plain = CommandHarness.Evaluate(fixture, "--model-dir", directory, "--set", "dev");

        // Assert
        Assert.Equal(2, margin.ExitCode);
        Assert.Contains("training record", margin.Error, StringComparison.Ordinal);
        Assert.Equal(0, plain.ExitCode);
    }

    /// <summary>Proves the record of a model is found where the model lives: explicit file, model folder, the committed one with no --model, beside a --model file, the committed one only for the committed model file, else none.</summary>
    [Fact]
    public void EvaluateCommand_ResolveRecordPath_FollowsTheModel()
    {
        // Arrange
        var repository = Path.Combine(Path.GetTempPath(), "repo-" + Guid.NewGuid().ToString("N"));
        var committed = CommittedArtifacts.Of(Path.Combine(repository, "data", "text-en"));
        var folder = Path.Combine(Path.GetTempPath(), "model-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var current = Path.GetTempPath();
            var modelFile = Path.Combine(folder, "candidate.bin");
            static EvaluateCommand.EvaluateOptions Options(params string[] args) => EvaluateCommand.TryParse(args, out _)!;

            // Act / Assert: nothing given is the committed record
            Assert.Equal(committed.Record, EvaluateCommand.ResolveRecordPath(Options(), null, committed.Model, committed, current));

            // a model folder holds its own record
            Assert.Equal(Path.Combine(folder, TrainCommand.RecordFileName), EvaluateCommand.ResolveRecordPath(Options("--model-dir", folder), folder, Path.Combine(folder, TrainCommand.ModelFileName), committed, current));

            // a --model file without a record beside it has none to tell, whatever the committed one is
            Assert.Null(EvaluateCommand.ResolveRecordPath(Options("--model", modelFile), null, modelFile, committed, current));

            // a record beside the --model file is the one
            File.WriteAllText(Path.Combine(folder, TrainCommand.RecordFileName), "x");
            Assert.Equal(Path.Combine(folder, TrainCommand.RecordFileName), EvaluateCommand.ResolveRecordPath(Options("--model", modelFile), null, modelFile, committed, current));

            // an explicit record wins over all of them
            var explicitRecord = Path.Combine(folder, "mine.json");
            Assert.Equal(explicitRecord, EvaluateCommand.ResolveRecordPath(Options("--model", modelFile, "--record", explicitRecord), null, modelFile, committed, current));
            Assert.Equal(explicitRecord, EvaluateCommand.ResolveRecordPath(Options("--model-dir", folder, "--record", explicitRecord), folder, Path.Combine(folder, TrainCommand.ModelFileName), committed, current));

            // the committed model named with --model, also through a path with a .. segment, keeps the committed record
            Assert.Equal(committed.Record, EvaluateCommand.ResolveRecordPath(Options("--model", committed.Model), null, committed.Model, committed, current));
            var alias = Path.Combine(Path.GetDirectoryName(committed.Model)!, "..", "Resources", TrainCommand.ModelFileName);
            Assert.Equal(committed.Record, EvaluateCommand.ResolveRecordPath(Options("--model", alias), null, alias, committed, current));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Proves --record is parsed and documented.</summary>
    [Fact]
    public void EvaluateCommand_TryParse_Record_IsParsedAndDocumented()
    {
        // Act
        var none = EvaluateCommand.TryParse([], out _);
        var record = EvaluateCommand.TryParse(["--record", "r.json", "--record-dir", "d"], out _);
        var inline = EvaluateCommand.TryParse(["--record=s.json"], out _);
        var missing = EvaluateCommand.TryParse(["--record"], out var error);

        // Assert
        Assert.Null(none!.Record);
        Assert.Equal("r.json", record!.Record);
        Assert.Equal("d", record.RecordDirectory);
        Assert.Equal("s.json", inline!.Record);
        Assert.Null(missing);
        Assert.Contains("needs a value", error, StringComparison.Ordinal);
        Assert.Contains("--record <file>", EvaluateCommand.Usage, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Writes a regression overlay of two rows and a generalization set of three rows in two families, all of the
    ///     fixture's clear patterns.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    private static void WriteOverlays(TrainingFixture fixture)
    {
        fixture.WriteRegression(
            ("reg-0001", "lead.verb", "They will lead the team today.", "listening", "yes"),
            ("reg-0002", "lead.noun", "The lead box was very heavy.", "data-row", "no"));
        fixture.WriteGeneralization(
            ("gen-0001", "lead.verb", "Please lead the hike now.", "novel-construction", "lead:request", "yes"),
            ("gen-0002", "lead.verb", "Please lead the tour now.", "novel-construction", "lead:request", "no"),
            ("gen-0003", "lead.noun", "A lead ball fell down.", "novel-vocabulary", "lead:metal", "no"));
    }
}
