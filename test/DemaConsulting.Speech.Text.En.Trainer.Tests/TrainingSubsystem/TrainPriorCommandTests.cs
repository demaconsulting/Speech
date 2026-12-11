using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="TrainPriorCommand"/>: the command line, the prior file and the record it writes, the
///     held-out-lemma cross-validation it prints with its difference to the recorded value, and the interplay with <c>train</c>.
/// </summary>
public sealed class TrainPriorCommandTests
{
    /// <summary>Runs <c>train-prior</c> on a grouped corpus (which has roles shared by several lemmas, so the prior has weights).</summary>
    /// <param name="fixture">The corpus.</param>
    /// <param name="args">The arguments after the data folder.</param>
    /// <returns>The exit code, standard output and standard error.</returns>
    private static (int ExitCode, string Output, string Error) Prior(GroupedCorpusFixture fixture, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = TrainPriorCommand.Run(["--data", fixture.Root, .. args], output, error, fixture.Root, fixture.Root);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Runs <c>train</c> or <c>train --check</c> on a grouped corpus.</summary>
    /// <param name="fixture">The corpus.</param>
    /// <param name="args">The arguments after the data folder.</param>
    /// <returns>The exit code, standard output and standard error.</returns>
    private static (int ExitCode, string Output, string Error) Train(GroupedCorpusFixture fixture, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = TrainCommand.Run(["--data", fixture.Root, .. args], output, error, fixture.Root, fixture.Root);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Proves help prints the usage with the overrides the prior fit takes and none the prior does not use, and exits zero.</summary>
    [Fact]
    public void TrainPriorCommand_Run_Help_PrintsUsageAndExitsZero()
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var (exitCode, output, _) = CommandHarness.TrainPrior(fixture, "--help");

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("Usage: train-prior", output);
        Assert.Contains("--lambda-prior", output);
        Assert.Contains("--empty", output);
        Assert.Contains("held-out-lemma", output);
        Assert.DoesNotContain("--lambda-lexical", output);
        Assert.DoesNotContain("--seed", output);
    }

    /// <summary>Proves a bad command line is a usage error that names the problem and writes nothing.</summary>
    [Theory]
    [InlineData("--check", "unknown option")]
    [InlineData("--bogus", "unknown option")]
    [InlineData("--lambda-lexical 1 --model-dir {model}", "unknown option")]
    [InlineData("--model-dir", "needs a value")]
    [InlineData("--scale", "needs a value")]
    [InlineData("--lambda-prior abc --model-dir {model}", "non-negative number")]
    [InlineData("--lambda-prior 5", "--model-dir")]
    [InlineData("lambda-prior=5", "--model-dir")]
    [InlineData("--model-dir {model} --lambda-prior 0", "Prior")]
    public void TrainPriorCommand_Run_BadCommandLine_ExitsTwoNamingTheProblemAndWritesNothing(string arguments, string message)
    {
        // Arrange
        using var fixture = new TrainingFixture();
        var args = arguments.Split(' ').Select(argument => argument == "{model}" ? fixture.ModelDirectory : argument).ToArray();

        // Act
        var (exitCode, _, error) = CommandHarness.TrainPrior(fixture, args);

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains(message, error);
        Assert.False(Directory.Exists(fixture.ModelDirectory));
        Assert.False(Directory.Exists(Path.Combine(fixture.BaseDirectory, "tools")));
    }

    /// <summary>Proves a missing data folder and a data error are usage errors that write no prior.</summary>
    [Fact]
    public void TrainPriorCommand_Run_MissingDataOrDataError_ExitsTwo()
    {
        // Arrange
        using var fixture = new TrainingFixture();

        // Act
        var missing = CommandHarness.TrainPrior(fixture, "--data", Path.Combine(fixture.BaseDirectory, "nowhere"), "--model-dir", fixture.ModelDirectory);
        fixture.Replace("train.tsv", "syn-v000\tlead\tlead.verb", "syn-v000\tlead\twind.noun");
        var dataError = CommandHarness.TrainPrior(fixture, "--model-dir", fixture.ModelDirectory);

        // Assert
        Assert.Equal(2, missing.ExitCode);
        Assert.Contains("not found", missing.Error);
        Assert.Equal(2, dataError.ExitCode);
        Assert.Contains("syn-v000", dataError.Error);
        Assert.False(File.Exists(Path.Combine(fixture.ModelDirectory, TrainCommand.PriorFileName)));
    }

    /// <summary>Proves train-prior writes the prior the fit produces, prints the weights, the folds and the held-out-lemma accuracy, and notes that nothing is recorded yet to compare with.</summary>
    [Fact]
    public void TrainPriorCommand_Run_GroupedCorpus_WritesThePriorAndPrintsTheCrossValidation()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var directory = Path.Combine(fixture.ScratchDirectory, "model");
        var corpus = TrainingCorpus.Load(fixture.Root);
        var expected = ConceptPriorTrainer.Fit(corpus, FitSettings.Default);
        var validation = ConceptPriorTrainer.CrossValidate(corpus, FitSettings.Default);

        // Act
        var (exitCode, output, _) = Prior(fixture, "--model-dir", directory);

        // Assert
        Assert.Equal(0, exitCode);
        var path = Path.Combine(directory, TrainCommand.PriorFileName);
        var loaded = ConceptPrior.Load(path, ConceptCatalog.Embedded);
        Assert.Equal(ConceptPriorTrainer.Record(expected, corpus, FitSettings.Default, validation).Serialize(), File.ReadAllBytes(path));
        Assert.True(loaded.Count > 0);
        Assert.Equal(corpus.DataSha256, loaded.Provenance!.DataSha256);
        Assert.Equal((validation.Correct, validation.Rows, validation.BasisPoints), (loaded.Provenance.LemmaCvCorrect, loaded.Provenance.LemmaCvRows, loaded.Provenance.LemmaCvBasisPoints));
        Assert.Equal((FitSettings.Default.PruneThreshold, FitSettings.Default.NaturalWeight, FitSettings.Default.Lambdas.Prior), (loaded.Provenance.PruneThreshold, loaded.Provenance.NaturalWeight, loaded.Provenance.Lambda));
        Assert.Equal((TrainingCorpus.TaggerVersion, HeteronymFeatureExtractor.FeatureSetVersion, ModelSelection.TrainerVersion, ConceptCatalog.Version), (loaded.Provenance.TaggerVersion, loaded.Provenance.FeatureSetVersion, loaded.Provenance.TrainerVersion, loaded.Provenance.ConceptsVersion));
        Assert.Contains($"fitted {loaded.Count} weights", output);
        Assert.Contains($"sha256 {loaded.Sha256}", output);
        Assert.Contains($"fitted on data {corpus.DataSha256}", output);
        Assert.Contains($"held-out-lemma cross-validation {validation.Correct}/{validation.Rows}", output);
        Assert.Equal(ConceptPriorTrainer.Folds, output.Split('\n').Count(static line => line.Contains("train-prior: fold ", StringComparison.Ordinal)));
        Assert.Contains("no recorded cross-validation to compare with", output);
        Assert.Contains("the next train copies the prior's provenance", output);
        Assert.False(File.Exists(Path.Combine(directory, TrainCommand.RecordFileName)));
    }

    /// <summary>Proves train-prior is deterministic: a second run writes the same bytes and says the file is unchanged.</summary>
    [Fact]
    public void TrainPriorCommand_Run_Twice_GivesTheSameFileAndSaysUnchanged()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var directory = Path.Combine(fixture.ScratchDirectory, "model");
        var path = Path.Combine(directory, TrainCommand.PriorFileName);
        var first = Prior(fixture, "--model-dir", directory);
        var firstBytes = File.ReadAllBytes(path);

        // Act
        var second = Prior(fixture, "--model-dir", directory);

        // Assert
        Assert.Equal(0, first.ExitCode);
        Assert.DoesNotContain("unchanged", first.Output);
        Assert.Equal(0, second.ExitCode);
        Assert.Equal(firstBytes, File.ReadAllBytes(path));
        Assert.Contains("the prior file is unchanged", second.Output);
    }

    /// <summary>
    ///     Proves that with a valid record present train-prior prints the recorded cross-validation and the difference to it,
    ///     rewrites only the prior block (the inputs and result stay), so the check then names the prior as stale until train runs.
    /// </summary>
    [Fact]
    public void TrainPriorCommand_Run_WithRecord_PrintsTheDifferenceAndRecordsThePriorBlockOnly()
    {
        // Arrange: train once with the default prior fit, then refit the prior with a much stronger penalty
        using var fixture = new GroupedCorpusFixture();
        var directory = Path.Combine(fixture.ScratchDirectory, "model");
        Assert.Equal(0, Prior(fixture, "--model-dir", directory).ExitCode);
        Assert.Equal(0, Train(fixture, "--model-dir", directory).ExitCode);
        var recordPath = Path.Combine(directory, TrainCommand.RecordFileName);
        var before = TrainingRecord.Parse(File.ReadAllText(recordPath));

        // Act
        var (exitCode, output, _) = Prior(fixture, "--model-dir", directory, "--lambda-prior", "5000", "--prune", "0");
        var after = TrainingRecord.Parse(File.ReadAllText(recordPath));
        var check = Train(fixture, "--check", "--model-dir", directory);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains($"recorded {before.Prior.Provenance.LemmaCvCorrect}/{before.Prior.Provenance.LemmaCvRows}", output);
        Assert.Contains("difference", output);
        Assert.Contains("the prior file changes; the model must be retrained", output);
        Assert.Equal(before.Inputs, after.Inputs);
        Assert.Equal(before.Result, after.Result);
        Assert.Equal(before.Training, after.Training);
        Assert.NotEqual(before.Prior.Sha256, after.Prior.Sha256);
        Assert.Equal(5000.0, after.Prior.Provenance.Lambda);
        Assert.Equal(0, after.Prior.Provenance.PruneThreshold);
        Assert.Equal(1, check.ExitCode);
        Assert.Contains("concept prior changed", check.Output);
    }

    /// <summary>Proves the prior block of the record is the copy of what the prior file says about itself: its hash, its size, its settings and its provenance (the recipe, the data hash and the cross-validation the command printed); train keeps it as the file has it.</summary>
    [Fact]
    public void TrainPriorCommand_Run_ThenTrain_RecordsTheBlockOfThePriorFile()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var directory = Path.Combine(fixture.ScratchDirectory, "model");
        var corpus = TrainingCorpus.Load(fixture.Root);
        var validation = ConceptPriorTrainer.CrossValidate(corpus, FitSettings.Default);

        // Act
        Assert.Equal(0, Prior(fixture, "--model-dir", directory).ExitCode);
        var (exitCode, output, _) = Train(fixture, "--model-dir", directory);
        var record = TrainingRecord.Parse(File.ReadAllText(Path.Combine(directory, TrainCommand.RecordFileName)));
        var prior = ConceptPrior.Load(Path.Combine(directory, TrainCommand.PriorFileName), ConceptCatalog.Embedded);
        var check = Train(fixture, "--check", "--model-dir", directory);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal(prior.Sha256, record.Prior.Sha256);
        Assert.Equal(prior.Count, record.Prior.WeightCount);
        Assert.Equal(prior.Count, record.Result.PriorWeightCount);
        Assert.Equal(prior.ToRecord(), record.Prior);
        Assert.Equal(corpus.DataSha256, record.Prior.Provenance.DataSha256);
        Assert.Equal(validation.Correct, record.Prior.Provenance.LemmaCvCorrect);
        Assert.Equal(validation.Rows, record.Prior.Provenance.LemmaCvRows);
        Assert.Equal(validation.BasisPoints, record.Prior.Provenance.LemmaCvBasisPoints);
        Assert.Contains($"{prior.Count} prior weights", output);
        Assert.Equal(0, check.ExitCode);
        Assert.Contains("OK", check.Output);
    }

    /// <summary>Proves the explicit empty prior (--empty) writes a file without a weight, records the cross-validation of the tie rule, trains and checks like any other prior, and replaces a fitted prior as a stale input.</summary>
    [Fact]
    public void TrainPriorCommand_Run_Empty_WritesAPriorWithoutWeightsAndTrainsWithIt()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var directory = Path.Combine(fixture.ScratchDirectory, "model");
        var corpus = TrainingCorpus.Load(fixture.Root);
        var tieRule = ConceptPriorTrainer.CrossValidate(corpus, FitSettings.Default, empty: true);
        Assert.Equal(0, Prior(fixture, "--model-dir", directory).ExitCode);
        Assert.Equal(0, Train(fixture, "--model-dir", directory).ExitCode);

        // Act: the fitted prior is replaced by the empty one, which makes the model stale until it is retrained
        var (priorExit, priorOutput, _) = Prior(fixture, "--model-dir", directory, "--empty");
        var path = Path.Combine(directory, TrainCommand.PriorFileName);
        var stale = Train(fixture, "--check", "--model-dir", directory);
        var retrained = Train(fixture, "--model-dir", directory);
        var check = Train(fixture, "--check", "--model-dir", directory);
        var record = TrainingRecord.Parse(File.ReadAllText(Path.Combine(directory, TrainCommand.RecordFileName)));

        // Assert
        Assert.Equal(0, priorExit);
        Assert.Contains("the explicit empty prior (--empty), not fitted 0 weights", priorOutput);
        Assert.Contains($"held-out-lemma cross-validation {tieRule.Correct}/{tieRule.Rows}", priorOutput);
        Assert.Equal(0, ConceptPrior.Load(path, ConceptCatalog.Embedded).Count);
        Assert.Equal(1, stale.ExitCode);
        Assert.Equal(0, retrained.ExitCode);
        Assert.Contains("0 prior weights", retrained.Output);
        Assert.Equal(0, record.Prior.WeightCount);
        Assert.Equal(0, record.Result.PriorWeightCount);
        Assert.Equal(tieRule.Correct, record.Prior.Provenance.LemmaCvCorrect);
        Assert.Equal(tieRule.Rows, record.Prior.Provenance.LemmaCvRows);
        Assert.Equal(0, check.ExitCode);
        Assert.Contains("OK", check.Output);
    }

    /// <summary>Proves the prior is frozen: editing the rows of one headword and retraining leaves the prior file and its recorded hash alone.</summary>
    [Fact]
    public void TrainPriorCommand_Train_AfterRowEdit_DoesNotChangeThePriorFile()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var directory = Path.Combine(fixture.ScratchDirectory, "model");
        Assert.Equal(0, Prior(fixture, "--model-dir", directory).ExitCode);
        Assert.Equal(0, Train(fixture, "--model-dir", directory).ExitCode);
        var path = Path.Combine(directory, TrainCommand.PriorFileName);
        var priorBefore = File.ReadAllBytes(path);
        var modelBefore = File.ReadAllBytes(Path.Combine(directory, TrainCommand.ModelFileName));

        // Act: change a training row of one word, then retrain with the same prior file
        var index = fixture.TrainRows.FindIndex(static row => row[0] == "lead-n00a");
        fixture.TrainRows[index] = GroupedCorpusFixture.Row("lead-n00a", "lead.noun", "The lead pole was very heavy.", "lead");
        fixture.Save();
        var (exitCode, _, _) = Train(fixture, "--model-dir", directory);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal(priorBefore, File.ReadAllBytes(path));
        Assert.NotEqual(modelBefore, File.ReadAllBytes(Path.Combine(directory, TrainCommand.ModelFileName)));
        Assert.Equal(
            ConceptPrior.Load(path, ConceptCatalog.Embedded).Sha256,
            TrainingRecord.Parse(File.ReadAllText(Path.Combine(directory, TrainCommand.RecordFileName))).Prior.Sha256);
    }

    /// <summary>
    ///     Proves every field of the record's prior block is verified by the check: editing any one of them, alone, makes the check
    ///     exit 1 and name the field (the file hash, the weight count, the scale, the temperature and each field of the provenance the
    ///     prior file carries), and a block that is not consistent with itself is not a valid record, so none of them is unverified
    ///     evidence: the block is a copy of the prior file and is never recomputed from the data at hand.
    /// </summary>
    /// <param name="field">The field of the prior block to edit.</param>
    /// <param name="message">The text the check output must contain.</param>
    [Theory]
    [InlineData("sha256", "differs from the concept prior file in sha256")]
    [InlineData("weightCount", "differs from the concept prior file in weightCount")]
    [InlineData("scale", "differs from the concept prior file in scale")]
    [InlineData("temperature", "differs from the concept prior file in temperature")]
    [InlineData("conceptsVersion", "differs from the concept prior file in conceptsVersion")]
    [InlineData("taggerVersion", "differs from the concept prior file in taggerVersion")]
    [InlineData("featureSetVersion", "differs from the concept prior file in featureSetVersion")]
    [InlineData("trainerVersion", "differs from the concept prior file in trainerVersion")]
    [InlineData("lambda", "differs from the concept prior file in lambda")]
    [InlineData("pruneThreshold", "differs from the concept prior file in pruneThreshold")]
    [InlineData("naturalWeight", "differs from the concept prior file in naturalWeight")]
    [InlineData("dataSha256", "differs from the concept prior file in dataSha256")]
    [InlineData("lemmaCvCorrect-consistent", "differs from the concept prior file in lemmaCvCorrect, lemmaCvBp")]
    [InlineData("lemmaCvRows-consistent", "differs from the concept prior file in lemmaCvRows, lemmaCvBp")]
    [InlineData("lemmaCvBp-only", "not the accuracy of its correct and scored rows")]
    [InlineData("lemmaCvCorrect-only", "not the accuracy of its correct and scored rows")]
    [InlineData("lemmaCvCorrect-above-rows", "out of range")]
    public void TrainPriorCommand_Check_PriorBlockFieldEdited_ExitsOneNamingTheField(string field, string message)
    {
        // Arrange: a current record whose prior block has one field edited
        using var fixture = new GroupedCorpusFixture();
        var directory = Path.Combine(fixture.ScratchDirectory, "model");
        Assert.Equal(0, Prior(fixture, "--model-dir", directory).ExitCode);
        Assert.Equal(0, Train(fixture, "--model-dir", directory).ExitCode);
        Assert.Equal(0, Train(fixture, "--check", "--model-dir", directory).ExitCode);
        var recordPath = Path.Combine(directory, TrainCommand.RecordFileName);
        var record = TrainingRecord.Parse(File.ReadAllText(recordPath));
        var block = record.Prior;
        var provenance = block.Provenance;
        Assert.True(provenance.LemmaCvRows > 1, "the fixture must score rows for the cross-validation edits to mean something");
        var correct = provenance.LemmaCvCorrect == provenance.LemmaCvRows ? provenance.LemmaCvCorrect - 1 : provenance.LemmaCvCorrect + 1;
        var edited = field switch
        {
            "sha256" => block with { Sha256 = new string('0', 64) },
            "weightCount" => block with { WeightCount = block.WeightCount + 1 },
            "scale" => block with { Scale = block.Scale + 1 },
            "temperature" => block with { Temperature = block.Temperature + 1f },
            "conceptsVersion" => block with { Provenance = provenance with { ConceptsVersion = provenance.ConceptsVersion + 1 } },
            "taggerVersion" => block with { Provenance = provenance with { TaggerVersion = "9.9.9" } },
            "featureSetVersion" => block with { Provenance = provenance with { FeatureSetVersion = provenance.FeatureSetVersion + 1 } },
            "trainerVersion" => block with { Provenance = provenance with { TrainerVersion = provenance.TrainerVersion + 1 } },
            "lambda" => block with { Provenance = provenance with { Lambda = provenance.Lambda + 1 } },
            "pruneThreshold" => block with { Provenance = provenance with { PruneThreshold = provenance.PruneThreshold + 1 } },
            "naturalWeight" => block with { Provenance = provenance with { NaturalWeight = provenance.NaturalWeight + 1 } },
            "dataSha256" => block with { Provenance = provenance with { DataSha256 = new string('0', 64) } },
            "lemmaCvCorrect-consistent" => block with { Provenance = provenance with { LemmaCvCorrect = correct, LemmaCvBasisPoints = PriorCrossValidation.BasisPointsOf(correct, provenance.LemmaCvRows) } },
            "lemmaCvRows-consistent" => block with { Provenance = provenance with { LemmaCvRows = provenance.LemmaCvRows + 1, LemmaCvBasisPoints = PriorCrossValidation.BasisPointsOf(provenance.LemmaCvCorrect, provenance.LemmaCvRows + 1) } },
            "lemmaCvBp-only" => block with { Provenance = provenance with { LemmaCvBasisPoints = provenance.LemmaCvBasisPoints + 1 } },
            "lemmaCvCorrect-only" => block with { Provenance = provenance with { LemmaCvCorrect = correct } },
            _ => block with { Provenance = provenance with { LemmaCvCorrect = provenance.LemmaCvRows + 1 } },
        };
        Assert.NotEqual(block, edited);
        File.WriteAllText(recordPath, (record with { Prior = edited }).ToJson());

        // Act
        var (exitCode, output, _) = Train(fixture, "--check", "--model-dir", directory);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains(message, output);
    }

    /// <summary>
    ///     Proves the normal maintenance case: rows are added to the training data while the prior stays frozen. The check names the
    ///     headwords' data as changed (and not the prior); train then succeeds, leaves the prior file and the prior block of the record exactly as they
    ///     were (the block says the prior was fitted on the old data) and records the new data hash for the headwords; the check is then
    ///     current and says the prior's evidence is not recomputed. Nothing relabels the frozen prior as fitted from the new rows.
    /// </summary>
    [Fact]
    public void TrainPriorCommand_Train_AfterRowsAdded_KeepsThePriorAndItsProvenanceAndRecordsBothDataHashes()
    {
        // Arrange: a trained folder, then rows are added to the training data
        using var fixture = new GroupedCorpusFixture();
        var directory = Path.Combine(fixture.ScratchDirectory, "model");
        Assert.Equal(0, Prior(fixture, "--model-dir", directory).ExitCode);
        Assert.Equal(0, Train(fixture, "--model-dir", directory).ExitCode);
        var recordPath = Path.Combine(directory, TrainCommand.RecordFileName);
        var priorPath = Path.Combine(directory, TrainCommand.PriorFileName);
        var priorBytes = File.ReadAllBytes(priorPath);
        var before = TrainingRecord.Parse(File.ReadAllText(recordPath));
        fixture.TrainRows.Add(GroupedCorpusFixture.Row("lead-n99a", "lead.noun", "The lead pole was very heavy.", "lead"));
        fixture.TrainRows.Add(GroupedCorpusFixture.Row("record-v99a", "record.verb", "Please record the tour now.", "record"));
        fixture.Save();
        var stale = Train(fixture, "--check", "--model-dir", directory);

        // Act
        var (exitCode, output, _) = Train(fixture, "--model-dir", directory);
        var check = Train(fixture, "--check", "--model-dir", directory);
        var after = TrainingRecord.Parse(File.ReadAllText(recordPath));

        // Assert: the headwords' data changed and the prior's did not
        Assert.Equal(1, stale.ExitCode);
        Assert.Contains("the training data changed", stale.Output);
        Assert.DoesNotContain("prior block", stale.Output);
        Assert.DoesNotContain("cross-validation", stale.Output);
        Assert.Equal(0, exitCode);
        Assert.Equal(0, check.ExitCode);
        Assert.Equal(priorBytes, File.ReadAllBytes(priorPath));
        Assert.Equal(before.Prior, after.Prior);
        Assert.Equal(before.Inputs.DataSha256, after.Prior.Provenance.DataSha256);
        Assert.NotEqual(before.Inputs.DataSha256, after.Inputs.DataSha256);
        Assert.Contains($"the prior was fitted on data {before.Inputs.DataSha256}; the headwords are fitted on data {after.Inputs.DataSha256}", output);
        Assert.Contains($"the frozen prior was fitted on data {before.Inputs.DataSha256}, the data now is {after.Inputs.DataSha256}", check.Output);
        Assert.Contains("OK", check.Output);
    }

    /// <summary>Proves the check recomputes the prior's evidence when the data and versions are those the prior was fitted from: a prior file whose cross-validation was edited (consistently, so it still parses) is stale, named by the recomputation.</summary>
    [Fact]
    public void TrainPriorCommand_Check_PriorFileEvidenceEditedOnTheSameData_ExitsOneNamingTheCrossValidation()
    {
        // Arrange: the file and the record both carry the edited evidence, so only the recomputation can tell
        using var fixture = new GroupedCorpusFixture();
        var directory = Path.Combine(fixture.ScratchDirectory, "model");
        Assert.Equal(0, Prior(fixture, "--model-dir", directory).ExitCode);
        Assert.Equal(0, Train(fixture, "--model-dir", directory).ExitCode);
        var priorPath = Path.Combine(directory, TrainCommand.PriorFileName);
        var recordPath = Path.Combine(directory, TrainCommand.RecordFileName);
        var prior = ConceptPrior.Load(priorPath, ConceptCatalog.Embedded);
        var provenance = prior.Provenance!;
        var correct = provenance.LemmaCvCorrect - 1;
        var edited = prior.WithProvenance(provenance with { LemmaCvCorrect = correct, LemmaCvBasisPoints = PriorCrossValidation.BasisPointsOf(correct, provenance.LemmaCvRows) });
        edited.Save(priorPath);
        var record = TrainingRecord.Parse(File.ReadAllText(recordPath));
        File.WriteAllText(recordPath, (record with { Prior = edited.ToRecord(), Inputs = record.Inputs with { ConceptPriorSha256 = edited.Sha256 } }).ToJson());

        // Act
        var (exitCode, output, _) = Train(fixture, "--check", "--model-dir", directory);

        // Assert
        Assert.Equal(1, exitCode);
        Assert.Contains("held-out-lemma cross-validation differs from the recomputed one", output);
        Assert.DoesNotContain("differs from the concept prior file", output);
    }

    /// <summary>Proves train-prior writes the provenance of the data it fitted, so a later train on more rows does not change it, and that train-prior run again on the new rows does (the one way a prior's provenance changes).</summary>
    [Fact]
    public void TrainPriorCommand_Run_AfterRowsAdded_RecordsTheNewDataInThePriorOnly()
    {
        // Arrange
        using var fixture = new GroupedCorpusFixture();
        var directory = Path.Combine(fixture.ScratchDirectory, "model");
        Assert.Equal(0, Prior(fixture, "--model-dir", directory).ExitCode);
        var priorPath = Path.Combine(directory, TrainCommand.PriorFileName);
        var before = ConceptPrior.Load(priorPath, ConceptCatalog.Embedded);
        fixture.TrainRows.Add(GroupedCorpusFixture.Row("lead-n99a", "lead.noun", "The lead pole was very heavy.", "lead"));
        fixture.Save();

        // Act
        var (exitCode, _, _) = Prior(fixture, "--model-dir", directory);
        var after = ConceptPrior.Load(priorPath, ConceptCatalog.Embedded);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.NotEqual(before.Provenance!.DataSha256, after.Provenance!.DataSha256);
        Assert.Equal(TrainingCorpus.Load(fixture.Root).DataSha256, after.Provenance.DataSha256);
    }

    /// <summary>Proves the entry point dispatches train-prior and lists it in its usage.</summary>
    [Fact]
    public void TrainPriorCommand_Program_DispatchesTrainPrior()
    {
        // Arrange
        var output = new StringWriter();
        var usage = new StringWriter();

        // Act
        var code = Program.Run(["train-prior", "--help"], output, TextWriter.Null);
        var unknown = Program.Run(["bogus"], TextWriter.Null, usage);

        // Assert
        Assert.Equal(0, code);
        Assert.Contains("Usage: train-prior", output.ToString());
        Assert.Equal(2, unknown);
        Assert.Contains("train-prior", usage.ToString());
    }
}
