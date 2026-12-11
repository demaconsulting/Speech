using System.Globalization;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="TrainCommand"/>: the command line, the files it writes, the experiment guard, the frozen prior
///     as an input and the <c>--check</c> verification of a committed model, record and prior.
/// </summary>
public sealed class TrainCommandTests
{
    /// <summary>The model file name in a model folder.</summary>
    private const string Model = TrainCommand.ModelFileName;

    /// <summary>The record file name in a model folder.</summary>
    private const string Record = TrainCommand.RecordFileName;

    /// <summary>The prior file name in a model folder.</summary>
    private const string Prior = TrainCommand.PriorFileName;

    /// <summary>Proves help prints the usage and exits with zero, and the usage names the new options and none of the removed ones.</summary>
    [Fact]
    public void TrainCommand_Run_Help_PrintsUsageAndExitsZero()
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var (exitCode, output, _) = CommandHarness.Train(fixture, "--help");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("Usage: train", output);
        Assert.Contains("--lambda-lexical", output);
        Assert.Contains("--prior", output);
        Assert.Contains("train-prior", output);
        foreach (var removed in new[] { "--seed", "--hash-bits", "--max-epochs", "--row-order", "positional" })
        {
            Assert.DoesNotContain(removed, output);
        }
    }

    /// <summary>Proves a bad command line is a usage error that names the problem; the options of the previous trainer are unknown.</summary>
    [Theory]
    [InlineData("--bogus", "unknown option")]
    [InlineData("--seed 5", "unknown option")]
    [InlineData("--hash-bits 18", "unknown option")]
    [InlineData("--max-epochs 3", "unknown option")]
    [InlineData("--row-order keyed", "unknown option")]
    [InlineData("--lambda-prior 2", "unknown option")]
    [InlineData("--model-dir", "needs a value")]
    [InlineData("--prior", "needs a value")]
    [InlineData("--prune", "needs a value")]
    [InlineData("--prune abc", "non-negative whole number")]
    [InlineData("--prune -1", "non-negative whole number")]
    [InlineData("--lambda-lexical x", "non-negative number")]
    [InlineData("--tolerance=", "needs a value")]
    public void TrainCommand_Run_BadCommandLine_ExitsTwoNamingTheProblem(string argument, string message)
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var (exitCode, _, error) = CommandHarness.Train(fixture, argument.Split(' '));

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains(message, error);
    }

    /// <summary>Proves an out-of-range override, an override without a model folder and an override combined with the check are usage errors that write nothing.</summary>
    [Theory]
    [InlineData("--model-dir {model} --scale 0", "scale")]
    [InlineData("--model-dir {model} --lambda-concept 0", "Concept")]
    [InlineData("--prune 5", "--model-dir")]
    [InlineData("lambda-lexical=0.5", "--model-dir")]
    [InlineData("--check --model-dir {model} --prune 5", "--check")]
    [InlineData("--check --model-dir {model} natural-weight=2", "--check")]
    public void TrainCommand_Run_ExperimentOptionMisuse_ExitsTwoAndWritesNothing(string arguments, string message)
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var args = arguments.Split(' ').Select(argument => argument == "{model}" ? fixture.ModelDirectory : argument).ToArray();

        // Act
        var (exitCode, _, error) = CommandHarness.Train(fixture, args);

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains(message, error);
        Assert.False(Directory.Exists(fixture.ModelDirectory));
        Assert.False(Directory.Exists(Path.Combine(fixture.BaseDirectory, "src")));
        Assert.False(Directory.Exists(Path.Combine(fixture.BaseDirectory, "tools")));
    }

    /// <summary>Proves a missing data folder is a usage error.</summary>
    [Fact]
    public void TrainCommand_Run_MissingDataFolder_ExitsTwo()
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var (exitCode, _, error) = CommandHarness.Train(fixture, "--data", Path.Combine(fixture.BaseDirectory, "nowhere"), "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("not found", error);
    }

    /// <summary>Proves training without the concept prior file is a usage error that says to run train-prior, and writes nothing.</summary>
    [Fact]
    public void TrainCommand_Run_NoPriorFile_ExitsTwoSayingToRunTrainPrior()
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var (exitCode, _, error) = CommandHarness.Train(fixture, "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("concept prior file", error);
        Assert.Contains("train-prior", error);
        Assert.False(File.Exists(Path.Combine(fixture.ModelDirectory, Model)));
    }

    /// <summary>Proves a prior file that is not valid (or was fitted with another concept catalog) stops the training with a data error.</summary>
    [Fact]
    public void TrainCommand_Run_UnusablePriorFile_ExitsTwoNamingTheProblem()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        Directory.CreateDirectory(fixture.ModelDirectory);
        var path = Path.Combine(fixture.ModelDirectory, Prior);
        File.WriteAllText(path, "not a prior\n");

        // Act
        var garbage = CommandHarness.Train(fixture, "--model-dir", fixture.ModelDirectory);
        CommandHarness.TrainPrior(fixture, "--model-dir", fixture.ModelDirectory);
        File.WriteAllText(path, File.ReadAllText(path).Replace(ConceptCatalog.Embedded.Sha256Hex, new string('0', 64), StringComparison.Ordinal));
        var otherCatalog = CommandHarness.Train(fixture, "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(2, garbage.ExitCode);
        Assert.Contains("concept prior", garbage.Error);
        Assert.Equal(2, otherCatalog.ExitCode);
        Assert.Contains("different concept catalog", otherCatalog.Error);
    }

    /// <summary>Proves training writes a loadable model and a parseable schema 4 record that names the recipe, the prior, the model format and the fit, and reports them.</summary>
    [Fact]
    public void TrainCommand_Run_Fixture_WritesLoadableModelAndRecord()
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var (exitCode, output, _) = CommandHarness.TrainWithPrior(fixture, fixture.ModelDirectory);

        // Assert
        Assert.Equal(0, exitCode);
        var model = HeteronymModel.Load(File.ReadAllBytes(Path.Combine(fixture.ModelDirectory, Model)));
        var record = TrainingRecord.Parse(File.ReadAllText(Path.Combine(fixture.ModelDirectory, Record)));
        Assert.Equal(FitSettings.Default, record.Training);
        Assert.Equal(model.WeightCount, record.Result.WeightCount);
        Assert.Equal(3u, model.TrainerVersion);
        Assert.Equal(3u, record.Inputs.TrainerVersion);
        Assert.Equal(1, record.Result.GroupCount);
        Assert.Equal(0, record.Result.UnconvergedGroups);
        Assert.Equal(ConceptCatalog.Version, record.Inputs.ConceptsVersion);
        Assert.Equal(ModelBinaryFormat.FormatVersion, record.Inputs.ModelFormatVersion);
        Assert.Equal(
            record.Inputs.ModelFormatVersion,
            System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(HeteronymModelWriter.ToUncompressedImage(File.ReadAllBytes(Path.Combine(fixture.ModelDirectory, Model))).AsSpan(4)));
        Assert.Equal(ConceptCatalog.Embedded.Sha256Hex, record.Inputs.ConceptsSha256);
        Assert.Equal(record.Prior.Sha256, record.Inputs.ConceptPriorSha256);
        Assert.Equal(record.Prior.Sha256, ConceptPrior.Load(Path.Combine(fixture.ModelDirectory, Prior), ConceptCatalog.Embedded).Sha256);
        Assert.Equal(record.Inputs.DataSha256, record.Prior.DataSha256);
        Assert.Contains("image sha256 " + record.Result.ImageSha256, output);
        Assert.Contains("1 headword groups fitted (0 not converged)", output);
        Assert.Contains("concept prior", output);
    }

    /// <summary>Proves the experiment overrides, in all three spellings, are recorded as the recipe, are read with the invariant culture whatever the culture of the machine, and the check then names the recipe as differing from the code's.</summary>
    [Fact]
    public void TrainCommand_Run_Overrides_AreRecordedWithTheInvariantCultureAndCheckNamesTheRecipe()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainPrior(fixture, "--model-dir", fixture.ModelDirectory);
        var previous = CultureInfo.CurrentCulture;

        // Act
        int exitCode;
        string output;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            (exitCode, output, _) = CommandHarness.Train(fixture, "--model-dir", fixture.ModelDirectory, "--prune", "0", "--lambda-lexical=0.75", "natural-weight=2", "--max-iterations", "1500", "tolerance=1e-5");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        var record = TrainingRecord.Parse(File.ReadAllText(Path.Combine(fixture.ModelDirectory, Record)));
        var check = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("lexical 0.75", output);
        Assert.Equal(0, record.Training.PruneThreshold);
        Assert.Equal(0.75, record.Training.Lambdas.Lexical);
        Assert.Equal(2, record.Training.NaturalWeight);
        Assert.Equal(1500, record.Training.MaxIterations);
        Assert.Equal(1e-5, record.Training.Tolerance);
        Assert.Equal(FitSettings.Default.Lambdas.Concept, record.Training.Lambdas.Concept);
        Assert.Equal(1, check.ExitCode);
        Assert.Contains("training settings differ from the recipe in the code", check.Output);
    }

    /// <summary>Proves the prior file can be named with --prior, and that the record of a model trained with it names that prior's hash.</summary>
    [Fact]
    public void TrainCommand_Run_ExplicitPriorFile_IsTheInput()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var elsewhere = Path.Combine(fixture.BaseDirectory, "elsewhere", "my-prior.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(elsewhere)!);
        var (priorCode, _, _) = CommandHarness.TrainPrior(fixture, "--model-dir", fixture.ModelDirectory, "--prior", elsewhere);

        // Act
        var (exitCode, _, _) = CommandHarness.Train(fixture, "--model-dir", fixture.ModelDirectory, "--prior", elsewhere);

        // Assert
        Assert.Equal(0, priorCode);
        Assert.Equal(0, exitCode);
        Assert.True(File.Exists(elsewhere));
        Assert.False(File.Exists(Path.Combine(fixture.ModelDirectory, Prior)));
        Assert.Equal(
            ConceptPrior.Load(elsewhere, ConceptCatalog.Embedded).Sha256,
            TrainingRecord.Parse(File.ReadAllText(Path.Combine(fixture.ModelDirectory, Record))).Inputs.ConceptPriorSha256);
    }

    /// <summary>
    ///     Proves a recipe that differs from the settings the frozen prior was fitted with (as the record's prior block says) is refused before
    ///     anything is fitted or written, naming the difference and asking for train-prior: the prune threshold (the exact case of a prior
    ///     fitted with the default recipe and then a training with --prune 0), the natural-row weight, the scale and the prior strength.
    /// </summary>
    /// <param name="priorArguments">The arguments of the train-prior run that follows the first training.</param>
    /// <param name="trainArguments">The arguments of the training that must be refused.</param>
    /// <param name="message">A text the error must contain.</param>
    [Theory]
    [InlineData("", "--prune 0", "--prune 30 (the recipe has 0)")]
    [InlineData("", "--natural-weight 3", "--natural-weight 2 (the recipe has 3)")]
    [InlineData("", "--prune 0 --natural-weight 3", "--natural-weight 2 (the recipe has 3)")]
    [InlineData("", "--scale 32", "run train-prior again")]
    [InlineData("--lambda-prior 5", "", "prior regularization 5 (the recipe has 10")]
    [InlineData("--prune 0", "", "--prune 0 (the recipe has 30)")]
    public void TrainCommand_Run_PriorFittedWithOtherSettings_ExitsTwoAndWritesNothing(string priorArguments, string trainArguments, string message)
    {
        // Arrange: a trained folder with a record, then the prior fitted again (train-prior updates the block of the record)
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var prior = CommandHarness.TrainPrior(fixture, ["--model-dir", fixture.ModelDirectory, .. priorArguments.Split(' ', StringSplitOptions.RemoveEmptyEntries)]);
        var before = new[] { Model, Record, Prior }.Select(name => File.ReadAllBytes(Path.Combine(fixture.ModelDirectory, name))).ToArray();

        // Act
        var (exitCode, output, error) = CommandHarness.Train(fixture, ["--model-dir", fixture.ModelDirectory, .. trainArguments.Split(' ', StringSplitOptions.RemoveEmptyEntries)]);

        // Assert
        Assert.Equal(0, prior.ExitCode);
        Assert.Equal(2, exitCode);
        Assert.Contains(message, error, StringComparison.Ordinal);
        Assert.Contains("train-prior", error, StringComparison.Ordinal);
        Assert.DoesNotContain("train: wrote", output, StringComparison.Ordinal);
        var after = new[] { Model, Record, Prior }.Select(name => File.ReadAllBytes(Path.Combine(fixture.ModelDirectory, name))).ToArray();
        for (var i = 0; i < before.Length; i++)
        {
            Assert.Equal(before[i], after[i]);
        }
    }

    /// <summary>Proves a training with experiment overrides works when the prior was fitted with the same overrides by train-prior, and then the record's prior block and recipe agree.</summary>
    /// <param name="arguments">The overrides given to both train-prior and train.</param>
    [Theory]
    [InlineData("--prune 0")]
    [InlineData("--natural-weight 3")]
    [InlineData("--scale 32")]
    [InlineData("--prune 0 --natural-weight 3 --scale 32")]
    public void TrainCommand_Run_PriorFittedWithTheSameOverrides_Trains(string arguments)
    {
        // Arrange: a record exists first, so the block is the one train-prior writes and not one derived by train
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        string[] overrides = [.. arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        var prior = CommandHarness.TrainPrior(fixture, ["--model-dir", fixture.ModelDirectory, .. overrides]);

        // Act
        var (exitCode, _, error) = CommandHarness.Train(fixture, ["--model-dir", fixture.ModelDirectory, .. overrides]);

        // Assert
        Assert.Equal(0, prior.ExitCode);
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error);
        var record = TrainingRecord.Parse(File.ReadAllText(Path.Combine(fixture.ModelDirectory, Record)));
        Assert.Equal(record.Training.PruneThreshold, record.Prior.PruneThreshold);
        Assert.Equal(record.Training.NaturalWeight, record.Prior.NaturalWeight);
        Assert.Equal(record.Training.Lambdas.Prior, record.Prior.Lambda);
    }

    /// <summary>Proves the helper accepts a recipe equal to the one in a prior block and names every difference.</summary>
    [Fact]
    public void TrainCommand_RequirePriorFittedWith_RecipeAndBlock_AcceptsEqualAndNamesEveryDifference()
    {
        // Arrange
        var settings = FitSettings.Default;
        var block = new PriorRecord("a", "b", 1, settings.Lambdas.Prior, settings.PruneThreshold, settings.NaturalWeight, 1, 2, 5000);

        // Act
        TrainCommand.RequirePriorFittedWith(block, settings);
        var all = Assert.Throws<InvalidDataException>(() => TrainCommand.RequirePriorFittedWith(
            block with { Lambda = 5, PruneThreshold = 0, NaturalWeight = 7 },
            settings));

        // Assert
        Assert.Contains("prior regularization 5", all.Message, StringComparison.Ordinal);
        Assert.Contains("--prune 0", all.Message, StringComparison.Ordinal);
        Assert.Contains("--natural-weight 7", all.Message, StringComparison.Ordinal);
        Assert.Contains("train-prior", all.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => TrainCommand.RequirePriorFittedWith(null!, settings));
        Assert.Throws<ArgumentNullException>(() => TrainCommand.RequirePriorFittedWith(block, null!));
    }

    /// <summary>Proves retraining writes the code's evaluation and gate settings, so a threshold changes only by a reviewed code change, and the check reports a record whose settings differ from the code's.</summary>
    [Fact]
    public void TrainCommand_Run_ExistingRecord_WritesTheCodeEvaluationSettingsAndCheckReportsDrift()
    {
        // Arrange: a record whose gate threshold was edited by hand
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var recordPath = Path.Combine(fixture.ModelDirectory, Record);
        var edited = TrainingRecord.Parse(File.ReadAllText(recordPath));
        edited = edited with { Evaluation = edited.Evaluation with { GateThresholds = [new GateThreshold("holdout-natural", 5000)] } };
        File.WriteAllText(recordPath, edited.ToJson());

        // Act
        var (checkCode, checkOutput, _) = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);
        var (exitCode, _, _) = CommandHarness.Train(fixture, "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(1, checkCode);
        Assert.Contains("evaluation and gate settings differ from the code's", checkOutput);
        Assert.Equal(0, exitCode);
        Assert.True(TrainingRecord.Parse(File.ReadAllText(recordPath)).Evaluation.SameValues(EvaluationSettings.Default));
    }

    /// <summary>Proves a model trained from the data passes the check, also when its file is the same model with an uncompressed payload: only content is compared, never the compressed bytes.</summary>
    [Fact]
    public void TrainCommand_Run_CheckRecompressedButEqualModel_ExitsZero()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var fresh = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);
        var modelPath = Path.Combine(fixture.ModelDirectory, Model);
        File.WriteAllBytes(modelPath, HeteronymModelWriter.ToUncompressedImage(File.ReadAllBytes(modelPath)));

        // Act
        var (exitCode, output, _) = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(0, fresh.ExitCode);
        Assert.Contains("OK", fresh.Output);
        Assert.Equal(0, exitCode);
        Assert.Contains("OK", output);
    }

    /// <summary>Proves train-prior after training keeps the check current when the prior is unchanged, since it rewrites only the prior block with the same values.</summary>
    [Fact]
    public void TrainCommand_Run_CheckAfterTrainPriorWithSameInputs_StaysCurrent()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var before = File.ReadAllText(Path.Combine(fixture.ModelDirectory, Record));

        // Act
        var prior = CommandHarness.TrainPrior(fixture, "--model-dir", fixture.ModelDirectory);
        var check = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(0, prior.ExitCode);
        Assert.Equal(before, File.ReadAllText(Path.Combine(fixture.ModelDirectory, Record)));
        Assert.Equal(0, check.ExitCode);
    }

    /// <summary>Proves a change to the training data, to a recorded setting or to the tagger version makes the committed model stale and the message names the cause.</summary>
    [Theory]
    [InlineData("train.tsv", "They will lead the team today.", "They will lead the crew today.", "STALE: the training data changed")]
    [InlineData("record", "\"scale\": 64", "\"scale\": 32", "training settings differ from the recipe in the code")]
    [InlineData("record", "\"naturalWeight\": 2,\n    \"lambdas\"", "\"naturalWeight\": 3,\n    \"lambdas\"", "training settings differ from the recipe in the code")]
    [InlineData("record", "{tagger}", "0.0.1", "tagger changed")]
    [InlineData("record", "{concepts}", "0000000000000000000000000000000000000000000000000000000000000000", "concept catalog changed")]
    [InlineData("record", "\"conceptsVersion\": 1,\n    \"conceptsSha256\"", "\"conceptsVersion\": 2,\n    \"conceptsSha256\"", "concept catalog changed")]
    [InlineData("record", "\"trainerVersion\": 3", "\"trainerVersion\": 2", "feature set, inventory or trainer version changed")]
    [InlineData("record", "\"modelFormatVersion\": 2", "\"modelFormatVersion\": 3", "model binary format changed")]
    [InlineData("record", "\"modelFormatVersion\": 2", "\"modelFormatVersion\": 1", "committed model file's header declares binary format version 2, but the record says 1")]
    [InlineData("record", "\"lambda\": 10,", "\"lambda\": 4,", "prior was fitted with other settings")]
    [InlineData("record", "{features}", "0000000000000000000000000000000000000000000000000000000000000000", "feature stream changed")]
    public void TrainCommand_Run_CheckAfterInputOrRecordChanged_ExitsOneNamingTheCause(string target, string original, string replacement, string message)
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var recordPath = Path.Combine(fixture.ModelDirectory, Record);
        var features = TrainingRecord.Parse(File.ReadAllText(recordPath)).Inputs.FeaturesSha256;
        var from = original
            .Replace("{tagger}", TrainingCorpus.TaggerVersion, StringComparison.Ordinal)
            .Replace("{concepts}", ConceptCatalog.Embedded.Sha256Hex, StringComparison.Ordinal)
            .Replace("{features}", features, StringComparison.Ordinal);
        if (target == "record")
        {
            var text = File.ReadAllText(recordPath);
            Assert.Contains(from, text, StringComparison.Ordinal);
            File.WriteAllText(recordPath, text.Replace(from, replacement, StringComparison.Ordinal));
        }
        else
        {
            fixture.Replace(target, from, replacement);
        }

        // Act
        var (exitCode, output, _) = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains(message, output);
    }

    /// <summary>Proves a prior file that was changed after the record was written (still a valid prior) is stale, that the message names the prior, and that an empty prior stored with another scale is stale too.</summary>
    [Fact]
    public void TrainCommand_Run_CheckAfterPriorFileChanged_ExitsOneNamingThePrior()
    {
        // Arrange: the prior of the fixture has no weight; one valid weight is appended, and separately another stored scale is written
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var path = Path.Combine(fixture.ModelDirectory, Prior);
        var original = File.ReadAllText(path);
        var concept = ConceptCatalog.Embedded.Concepts.First(candidate => !candidate.IsWordScope).Name;

        // Act
        File.WriteAllText(path, original + $"noun\t{concept}\t12\n");
        var (exitCode, output, _) = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);
        File.WriteAllText(path, original.Replace("# scale\t64", "# scale\t65", StringComparison.Ordinal));
        var otherScale = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains("concept prior changed", output);
        Assert.Contains("record's prior block describes", output);
        Assert.Equal(1, otherScale.ExitCode);
        Assert.Contains("stored with scale 65", otherScale.Output);
    }

    /// <summary>Proves a prior file that is missing, invalid or fitted with another catalog is stale (exit 1), not an error, and that the message names it.</summary>
    [Fact]
    public void TrainCommand_Run_CheckWithMissingOrUnusablePrior_ExitsOneNamingThePrior()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var path = Path.Combine(fixture.ModelDirectory, Prior);
        var original = File.ReadAllText(path);

        // Act
        File.WriteAllText(path, "garbage\n");
        var invalid = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);
        File.WriteAllText(path, original.Replace(ConceptCatalog.Embedded.Sha256Hex, new string('1', 64), StringComparison.Ordinal));
        var otherCatalog = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);
        File.Delete(path);
        var missing = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(1, invalid.ExitCode);
        Assert.Contains("concept prior is not usable", invalid.Output);
        Assert.Equal(1, otherCatalog.ExitCode);
        Assert.Contains("different concept catalog", otherCatalog.Output);
        Assert.Equal(1, missing.ExitCode);
        Assert.Contains("was not found", missing.Output);
    }

    /// <summary>Proves a committed model file that holds other weights, is corrupt or is missing is stale, not an error.</summary>
    [Fact]
    public void TrainCommand_Run_CheckAfterModelFileReplaced_ExitsOneNamingTheModelFile()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var modelPath = Path.Combine(fixture.ModelDirectory, Model);
        File.WriteAllBytes(modelPath, HeteronymModelWriter.Compile(ReadingInventory.CurrentVersion, 1f, 64f, [], []));

        // Act
        var replaced = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);
        File.WriteAllBytes(modelPath, [1, 2, 3]);
        var corrupt = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);
        File.Delete(modelPath);
        var missing = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(1, replaced.ExitCode);
        Assert.Contains("committed model file differs", replaced.Output);
        Assert.Equal(1, corrupt.ExitCode);
        Assert.Contains("not a valid model", corrupt.Output);
        Assert.Equal(1, missing.ExitCode);
        Assert.Contains("is missing", missing.Output);
    }

    /// <summary>Proves a committed model whose own header declares another binary format version is stale and says so, so the format cannot drift between the model and the record.</summary>
    [Fact]
    public void TrainCommand_Run_CheckAfterModelHeaderFormatVersionChanged_ExitsOneNamingTheFormat()
    {
        // Arrange: the format version is the little-endian 16-bit value at offset 4 of the header
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var modelPath = Path.Combine(fixture.ModelDirectory, Model);
        var bytes = File.ReadAllBytes(modelPath);
        Assert.Equal(ModelBinaryFormat.FormatVersion, bytes[4]);
        bytes[4] = (byte)(ModelBinaryFormat.FormatVersion + 1);
        File.WriteAllBytes(modelPath, bytes);

        // Act
        var (exitCode, output, _) = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains("not a valid model", output);
        Assert.Contains($"format version {ModelBinaryFormat.FormatVersion + 1}", output);
    }

    /// <summary>Proves a missing or unreadable record (and a record of the previous schema) is stale.</summary>
    [Fact]
    public void TrainCommand_Run_CheckMissingOrInvalidRecord_ExitsOne()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var recordPath = Path.Combine(fixture.ModelDirectory, Record);
        File.WriteAllText(recordPath, "{ broken");

        // Act
        var invalid = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);
        File.WriteAllText(recordPath, "{\"schema\": 2}");
        var previousSchema = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);
        File.Delete(recordPath);
        var missing = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(1, invalid.ExitCode);
        Assert.Contains("not valid", invalid.Output);
        Assert.Equal(1, previousSchema.ExitCode);
        Assert.Contains("unsupported schema", previousSchema.Output);
        Assert.Equal(1, missing.ExitCode);
        Assert.Contains("record", missing.Output);
    }

    /// <summary>Proves a record whose values are those of the current training but whose text is not the canonical text (an added property, a repeated property, CRLF, a byte order mark or other layout) is stale, not current.</summary>
    /// <param name="defect">The defect to put into the committed record's bytes.</param>
    [Theory]
    [InlineData("extra-property")]
    [InlineData("duplicate-property")]
    [InlineData("crlf")]
    [InlineData("byte-order-mark")]
    [InlineData("compact")]
    [InlineData("extra-blank-line")]
    public void TrainCommand_Run_CheckWithNotCanonicalRecord_ExitsOne(string defect)
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        var recordPath = Path.Combine(fixture.ModelDirectory, Record);
        var good = File.ReadAllText(recordPath);
        var utf8 = new System.Text.UTF8Encoding(false);
        var bytes = defect switch
        {
            "extra-property" => utf8.GetBytes(good.Replace("\"schema\": 4,\n", "\"schema\": 4,\n  \"note\": \"hand edit\",\n", StringComparison.Ordinal)),
            "duplicate-property" => utf8.GetBytes(good.Replace("\"schema\": 4,\n", "\"schema\": 4,\n  \"schema\": 4,\n", StringComparison.Ordinal)),
            "crlf" => utf8.GetBytes(good.Replace("\n", "\r\n", StringComparison.Ordinal)),
            "byte-order-mark" => [0xEF, 0xBB, 0xBF, .. utf8.GetBytes(good)],
            "compact" => utf8.GetBytes(System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonDocument.Parse(good).RootElement) + "\n"),
            _ => utf8.GetBytes(good + "\n"),
        };
        Assert.NotEqual(utf8.GetBytes(good), bytes);
        File.WriteAllBytes(recordPath, bytes);

        // Act
        var (exitCode, output, _) = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains("STALE: the training record is not", output);
    }

    /// <summary>Proves a data error while checking (a label that is not a candidate) is a usage or input error, not staleness.</summary>
    [Fact]
    public void TrainCommand_Run_CheckWithDataError_ExitsTwo()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainFixtureModel(fixture);
        fixture.Replace("train.tsv", "syn-v000\tlead\tlead.verb", "syn-v000\tlead\twind.noun");

        // Act
        var (exitCode, _, error) = CommandHarness.Train(fixture, "--check", "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("syn-v000", error);
    }

    /// <summary>Proves the size budget is one million bytes, a model of exactly that size is accepted and one byte more is refused naming both numbers.</summary>
    [Fact]
    public void TrainCommand_CheckSizeBudget_BoundaryOfTheBudget_AcceptsTheBudgetAndRefusesOneByteMore()
    {
        // Arrange
        const long budget = 1_000_000;

        // Act
        TrainCommand.CheckSizeBudget(budget);
        TrainCommand.CheckSizeBudget(0);
        var exception = Assert.Throws<InvalidDataException>(() => TrainCommand.CheckSizeBudget(budget + 1));

        // Assert
        Assert.Equal(budget, TrainCommand.ModelSizeBudgetBytes);
        Assert.Contains("1000001", exception.Message, StringComparison.Ordinal);
        Assert.Contains("1000000", exception.Message, StringComparison.Ordinal);
        Assert.Contains("nothing was written", exception.Message, StringComparison.Ordinal);
    }
}
