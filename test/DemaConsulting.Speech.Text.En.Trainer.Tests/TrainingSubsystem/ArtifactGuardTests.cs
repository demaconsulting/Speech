using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="CommittedArtifacts"/> and <see cref="RunScope"/>: the one decision every trainer command shares,
///     whether a run is the committed run (it may write the committed artifacts) or an experiment (it may not), and how paths are
///     compared so no spelling of a committed path escapes it.
/// </summary>
public sealed class ArtifactGuardTests
{
    /// <summary>A repository folder that need not exist: the locations are derived from the data folder in it.</summary>
    private static readonly string Repository = Path.Combine(Path.GetTempPath(), "guard-" + Guid.NewGuid().ToString("N"));

    /// <summary>The committed artifacts of <see cref="Repository"/>.</summary>
    private static readonly CommittedArtifacts Committed = CommittedArtifacts.Of(Path.Combine(Repository, "data", "text-en"));

    /// <summary>Proves the committed locations are derived from the data folder, two levels above it, and the data folder name is checked.</summary>
    [Fact]
    public void CommittedArtifacts_Of_DataFolder_DerivesTheCommittedLocations()
    {
        // Act
        var other = CommittedArtifacts.Of(Path.Combine(Repository, "elsewhere"));

        // Assert
        Assert.True(Committed.Layout);
        Assert.Equal(Repository, Committed.Repository);
        Assert.Equal(Path.Combine(Repository, "src", "DemaConsulting.Speech.Text.En", "Resources", "heteronyms.bin"), Committed.Model);
        Assert.Equal(Path.Combine(Repository, "tools", "DemaConsulting.Speech.Text.En.Trainer", "training.json"), Committed.Record);
        Assert.Equal(Path.Combine(Repository, "tools", "DemaConsulting.Speech.Text.En.Trainer", "concept-prior.tsv"), Committed.Prior);
        string[] pins =
        [
            Path.Combine(Repository, "tools", "DemaConsulting.Speech.Text.En.Trainer", "external-sources.json"),
            Path.Combine(Repository, "tools", "DemaConsulting.Speech.Text.En.Trainer", "external-files.tsv"),
        ];
        Assert.Equal(pins, Committed.Pins);
        Assert.Equal(Path.Combine(Repository, "docs", "evaluation", "text-en"), Committed.EvaluationDirectory);
        Assert.Equal(Path.Combine(Repository, "docs", "evaluation", "text-en", "external"), Committed.ExternalDirectory);
        Assert.Equal(Path.Combine(Repository, "data", "text-en"), Committed.Data);
        Assert.False(other.Layout);
        Assert.False(CommittedArtifacts.Of(Path.Combine(Repository, "data", "other")).Layout);
        Assert.False(CommittedArtifacts.Of(Path.Combine(Repository, "x", "text-en")).Layout);
        Assert.Throws<ArgumentNullException>(() => CommittedArtifacts.Of(null!));
    }

    /// <summary>Proves a data folder that is not a repository's data/text-en has no committed locations to derive, and the refusal names the command and the option to use.</summary>
    [Fact]
    public void CommittedArtifacts_RequireLayout_OtherFolder_ThrowsNamingTheCommandAndTheOption()
    {
        // Arrange
        var other = CommittedArtifacts.Of(Path.Combine(Repository, "elsewhere"));

        // Act
        Committed.RequireLayout("train", "--model-dir <dir>");
        var exception = Assert.Throws<InvalidDataException>(() => other.RequireLayout("train", "--model-dir <dir>"));

        // Assert
        Assert.Contains("train:", exception.Message, StringComparison.Ordinal);
        Assert.Contains("data/text-en", exception.Message, StringComparison.Ordinal);
        Assert.Contains("--model-dir <dir>", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves paths are compared as full paths: a relative path, a .. segment, a repeated separator and a trailing separator are the same path, and a sibling is not. The letter case is decided by the file system, in the next test.</summary>
    [Fact]
    public void CommittedArtifacts_SamePath_AnySpellingOfOnePath_IsTheSame()
    {
        // Arrange
        var trainer = Path.Combine(Repository, "tools", "DemaConsulting.Speech.Text.En.Trainer");
        var viaParent = Path.Combine(trainer, "..", "DemaConsulting.Speech.Text.En.Trainer", "training.json");
        var viaOther = Path.Combine(Repository, "tools", "elsewhere", "..", "DemaConsulting.Speech.Text.En.Trainer", "training.json");
        var relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), Committed.Record);

        // Act / Assert
        Assert.True(CommittedArtifacts.SamePath(Committed.Record, Committed.Record));
        Assert.True(CommittedArtifacts.SamePath(Committed.Record, viaParent));
        Assert.True(CommittedArtifacts.SamePath(viaOther, Committed.Record));
        Assert.True(CommittedArtifacts.SamePath(relative, Committed.Record));
        Assert.True(CommittedArtifacts.SamePath(trainer + Path.DirectorySeparatorChar, trainer));
        Assert.True(CommittedArtifacts.SamePath(Path.Combine(trainer, ".", "training.json"), Committed.Record));
        Assert.True(CommittedArtifacts.SamePath(Path.Combine(trainer, "training.json") + Path.AltDirectorySeparatorChar, Committed.Record));
        Assert.False(CommittedArtifacts.SamePath(Committed.Record, Committed.Prior));
        Assert.False(CommittedArtifacts.SamePath(Committed.Record, trainer));
        Assert.False(CommittedArtifacts.SamePath(Committed.Record, Committed.Record + "x"));
        Assert.False(CommittedArtifacts.SamePath(Committed.Record, Path.Combine(trainer, "training.json", "x")));
        Assert.Throws<ArgumentNullException>(() => CommittedArtifacts.SamePath(null!, "x"));
        Assert.Throws<ArgumentNullException>(() => CommittedArtifacts.SamePath("x", null!));
    }

    /// <summary>
    ///     Proves another letter case of a path is the same path exactly when the file system of the folder says so, whatever the
    ///     operating system: the expectation is the file system's own answer for a real file (does the other spelling open it?),
    ///     asked without the code under test, for the file, for a folder in the path and for a path that does not exist yet.
    /// </summary>
    [Fact]
    public void CommittedArtifacts_SamePath_OtherCase_IsTheSameExactlyWhenTheFileSystemSaysSo()
    {
        // Arrange: a real file with letters of both cases in its name, in a real folder
        var folder = Path.Combine(Path.GetTempPath(), "Guard-Case-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "Sub"));
        try
        {
            var file = Path.Combine(folder, "Sub", "Training-Record.json");
            File.WriteAllText(file, "{}");
            var upperFile = Path.Combine(folder, "Sub", "TRAINING-RECORD.JSON");
            var upperFolder = Path.Combine(folder, "SUB", "Training-Record.json");
            var lowerAll = file.ToLowerInvariant();

            // The expectation, from the file system alone: the file opens under the other spelling or it does not
            var fileIsCaseInsensitive = File.Exists(upperFile);
            var lowerFileIsTheFile = File.Exists(lowerAll);
            var folderIsCaseInsensitive = File.Exists(upperFolder);

            // Act / Assert: an existing file and an existing folder
            Assert.Equal(fileIsCaseInsensitive, CommittedArtifacts.SamePath(file, upperFile));
            Assert.Equal(folderIsCaseInsensitive, CommittedArtifacts.SamePath(file, upperFolder));
            Assert.Equal(lowerFileIsTheFile, CommittedArtifacts.SamePath(file, lowerAll));
            Assert.True(CommittedArtifacts.SamePath(file, file));
            Assert.False(CommittedArtifacts.SamePath(file, Path.Combine(folder, "Sub", "Training-Record.json.old")));

            // A file that is not there yet, and a folder that is not there yet, follow the folder that would hold them
            var fresh = Path.Combine(folder, "Sub", "Fresh-File.json");
            var freshUpper = Path.Combine(folder, "Sub", "FRESH-FILE.JSON");
            Assert.Equal(fileIsCaseInsensitive, CommittedArtifacts.SamePath(fresh, freshUpper));
            var deepFresh = Path.Combine(folder, "Sub", "New-Folder", "Fresh-File.json");
            var deepFreshUpper = Path.Combine(folder, "Sub", "NEW-FOLDER", "FRESH-FILE.JSON");
            Assert.Equal(fileIsCaseInsensitive, CommittedArtifacts.SamePath(deepFresh, deepFreshUpper));

            // Containment follows the same answer: the evaluation folder is looked for under another case of the test folder
            var committed = CommittedArtifacts.Of(Path.Combine(folder, "Data", "Text-En"));
            var upperRoot = Path.Combine(Path.GetDirectoryName(folder)!, Path.GetFileName(folder).ToUpperInvariant());
            Assert.Equal(Directory.Exists(upperRoot), committed.Contains(Path.Combine(upperRoot, "Docs", "Evaluation", "Text-En", "Summary.tsv")));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>Proves a link to a committed file or folder is the committed path: a symbolic link or junction cannot hide a committed artifact.</summary>
    [Fact]
    public void CommittedArtifacts_Contains_LinkToCommittedFolder_IsCommitted()
    {
        // Arrange: a folder outside the repository that links to the trainer folder
        using var fixture = new TrainingFixture();
        var committed = CommittedArtifacts.Of(fixture.Root);
        Directory.CreateDirectory(fixture.TrainerDirectory);
        var link = Path.Combine(Path.GetTempPath(), "guard-link-" + Guid.NewGuid().ToString("N"));
        Assert.SkipUnless(DirectoryLink.TryCreate(link, fixture.TrainerDirectory), DirectoryLink.SkipReason);
        try
        {
            // Act / Assert
            Assert.True(committed.Contains(Path.Combine(link, "training.json")));
            Assert.True(committed.Contains(Path.Combine(link, "concept-prior.tsv")));
            Assert.False(committed.Contains(Path.Combine(link, "README.md")));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    /// <summary>Proves what counts as a committed artifact: the model, the record, the prior, the pins and everything inside the evaluation record folder, and nothing else (not another file of the trainer folder, not the data folder, not a folder whose name only begins like the record folder's).</summary>
    [Fact]
    public void CommittedArtifacts_Contains_CommittedFilesAndTheEvaluationTree_OnlyThose()
    {
        // Act / Assert
        Assert.True(Committed.Contains(Committed.Model));
        Assert.True(Committed.Contains(Committed.Record));
        Assert.True(Committed.Contains(Committed.Prior));
        Assert.All(Committed.Pins, pin => Assert.True(Committed.Contains(pin)));
        Assert.True(Committed.Contains(Committed.EvaluationDirectory));
        Assert.True(Committed.Contains(Path.Combine(Committed.EvaluationDirectory, "summary.tsv")));
        Assert.True(Committed.Contains(Committed.ExternalDirectory));
        Assert.True(Committed.Contains(Path.Combine(Committed.ExternalDirectory, "summary.tsv")));
        Assert.True(Committed.Contains(Path.Combine(Committed.EvaluationDirectory, "..", "text-en", "summary.tsv")));
        Assert.False(Committed.Contains(Path.Combine(Repository, "tools", "DemaConsulting.Speech.Text.En.Trainer", "README.md")));
        Assert.False(Committed.Contains(Path.Combine(Repository, "tools", "DemaConsulting.Speech.Text.En.Trainer")));
        Assert.False(Committed.Contains(Path.Combine(Repository, "data", "text-en", "train.tsv")));
        Assert.False(Committed.Contains(Path.Combine(Repository, "docs", "evaluation", "text-en-other", "summary.tsv")));
        Assert.False(Committed.Contains(Path.Combine(Repository, "docs", "evaluation", "other")));
        Assert.False(Committed.Contains(Path.Combine(Path.GetTempPath(), "scratch", "heteronyms.bin")));
        Assert.Throws<ArgumentNullException>(() => Committed.Contains(null!));
    }

    /// <summary>
    ///     Proves the rule of <see cref="RunScope"/> for every combination of what a run writes, whether it has an input that is not the
    ///     committed one and whether the command has a committed run: a run that writes nothing committed is free; a run that writes a
    ///     committed artifact must have no such input and must write committed artifacts only; a command without a committed run never writes one.
    /// </summary>
    /// <param name="writes">What the run writes: none, scratch, committed-all, committed-model-only, committed-and-scratch, evaluation-folder or evaluation-subfolder.</param>
    /// <param name="experiment">Whether some input is not the committed one.</param>
    /// <param name="hasCommittedRun">Whether the command has a committed run.</param>
    /// <param name="expected">The outcome: <c>ok</c>, or the text the refusal contains.</param>
    [Theory]
    [InlineData("none", false, true, "ok")]
    [InlineData("none", true, true, "ok")]
    [InlineData("scratch", false, true, "ok")]
    [InlineData("scratch", true, true, "ok")]
    [InlineData("scratch", true, false, "ok")]
    [InlineData("committed-all", false, true, "ok")]
    [InlineData("committed-all", true, true, "make this run an experiment")]
    [InlineData("committed-all", false, false, "never writes one")]
    [InlineData("committed-all", true, false, "never writes one")]
    [InlineData("committed-model-only", false, true, "ok")]
    [InlineData("committed-model-only", true, true, "make this run an experiment")]
    [InlineData("committed-and-scratch", false, true, "never a mixture")]
    [InlineData("committed-and-scratch", true, true, "make this run an experiment")]
    [InlineData("evaluation-folder", false, true, "ok")]
    [InlineData("evaluation-folder", true, true, "make this run an experiment")]
    [InlineData("evaluation-subfolder", false, true, "ok")]
    [InlineData("evaluation-subfolder", true, true, "make this run an experiment")]
    [InlineData("evaluation-folder", false, false, "never writes one")]
    public void RunScope_Authorize_EveryCombination_FollowsTheRule(string writes, bool experiment, bool hasCommittedRun, string expected)
    {
        // Arrange
        var scope = new RunScope("train", Committed, hasCommittedRun);
        var scratch = Path.Combine(Path.GetTempPath(), "scratch-" + Guid.NewGuid().ToString("N"));
        string[] paths = writes switch
        {
            "none" => [],
            "scratch" => [Path.Combine(scratch, "heteronyms.bin"), Path.Combine(scratch, "training.json")],
            "committed-all" => [Committed.Model, Committed.Record],
            "committed-model-only" => [Committed.Model],
            "committed-and-scratch" => [Committed.Record, Path.Combine(scratch, "heteronyms.bin")],
            "evaluation-folder" => [Committed.EvaluationDirectory],
            _ => [Committed.ExternalDirectory],
        };
        foreach (var path in paths)
        {
            scope.Writes(path);
        }

        scope.Input("--prune 0", !experiment);

        // Act
        var exception = Record.Exception(scope.Authorize);

        // Assert
        Assert.Equal(experiment, scope.IsExperiment);
        string[] expectedInputs = experiment ? ["--prune 0"] : [];
        Assert.Equal(expectedInputs, scope.ExperimentInputs);
        if (expected == "ok")
        {
            Assert.Null(exception);
        }
        else
        {
            var refusal = Assert.IsType<InvalidDataException>(exception);
            Assert.Contains(expected, refusal.Message, StringComparison.Ordinal);
            Assert.StartsWith("train:", refusal.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>Proves the refusal names every input that makes the run an experiment and the committed files it would have written, with an advice to use a scratch folder.</summary>
    [Fact]
    public void RunScope_Authorize_Experiment_NamesTheInputsAndTheCommittedFiles()
    {
        // Arrange
        var scope = new RunScope("evaluate", Committed)
            .Writes(Committed.EvaluationDirectory)
            .Input("the model m.bin", isCommitted: false)
            .Input("the training record r.json", isCommitted: true)
            .Input("the concept prior p.tsv", isCommitted: false);

        // Act
        var exception = Assert.Throws<InvalidDataException>(scope.Authorize);

        // Assert
        Assert.Contains("the model m.bin, the concept prior p.tsv", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("r.json", exception.Message, StringComparison.Ordinal);
        Assert.Contains(Committed.EvaluationDirectory, exception.Message, StringComparison.Ordinal);
        Assert.Contains("scratch folder", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves an alias of a committed path is a committed write: a relative path or a .. segment cannot hide it from the rule.</summary>
    [Fact]
    public void RunScope_Authorize_AliasOfACommittedPath_IsRefusedForAnExperiment()
    {
        // Arrange
        var alias = Path.Combine(Repository, "tools", "elsewhere", "..", "DemaConsulting.Speech.Text.En.Trainer", "training.json");
        var scope = new RunScope("train", Committed).Writes(alias).Input("--prune 0", isCommitted: false);

        // Act / Assert
        Assert.Throws<InvalidDataException>(scope.Authorize);
        Assert.Throws<ArgumentNullException>(() => new RunScope(null!, Committed));
        Assert.Throws<ArgumentNullException>(() => new RunScope("train", null!));
    }

    /// <summary>Proves the folders that hold committed files are the trainer, model, data and evaluation folders, and a path in any of them (or a committed artifact) is committed or in a committed folder, and a path elsewhere is not.</summary>
    [Fact]
    public void CommittedArtifacts_IsCommittedOrInCommittedFolder_FilesOfTheCommittedFolders_OnlyThose()
    {
        // Act / Assert
        Assert.Equal(4, Committed.Folders.Count);
        Assert.True(Committed.IsCommittedOrInCommittedFolder(Committed.Prior));
        Assert.True(Committed.IsCommittedOrInCommittedFolder(Path.Combine(Repository, "tools", "DemaConsulting.Speech.Text.En.Trainer", "Program.cs")));
        Assert.True(Committed.IsCommittedOrInCommittedFolder(Path.Combine(Repository, "src", "DemaConsulting.Speech.Text.En", "Resources", "other.bin")));
        Assert.True(Committed.IsCommittedOrInCommittedFolder(Path.Combine(Repository, "data", "text-en", "train.tsv")));
        Assert.True(Committed.IsCommittedOrInCommittedFolder(Path.Combine(Repository, "data", "text-en", "README.md")));
        Assert.True(Committed.IsCommittedOrInCommittedFolder(Path.Combine(Repository, "data", "text-en", "MANIFEST.tsv")));
        Assert.True(Committed.IsCommittedOrInCommittedFolder(Path.Combine(Repository, "docs", "evaluation", "text-en", "external", "summary.tsv")));
        Assert.False(Committed.IsCommittedOrInCommittedFolder(Path.Combine(Repository, "scratch", "concept-prior.tsv")));
        Assert.False(Committed.IsCommittedOrInCommittedFolder(Path.Combine(Repository, "data", "text-en-other", "train.tsv")));
        Assert.Throws<ArgumentNullException>(() => Committed.IsCommittedOrInCommittedFolder(null!));
    }

    /// <summary>Proves the prior as an input: it is an experiment input exactly when it is not the committed prior (any spelling of it is the committed prior), and a prior that cannot be told is not the committed one.</summary>
    [Fact]
    public void RunScope_PriorInput_OtherThanTheCommittedPrior_IsAnExperimentInput()
    {
        // Arrange
        var alias = Path.Combine(Repository, "tools", "elsewhere", "..", "DemaConsulting.Speech.Text.En.Trainer", "concept-prior.tsv");

        // Act
        var committed = new RunScope("evaluate", Committed).PriorInput("--prior a", alias);
        var other = new RunScope("evaluate", Committed).PriorInput("--prior b", Path.Combine(Repository, "scratch", "concept-prior.tsv"));
        var unknown = new RunScope("evaluate", Committed).PriorInput("no prior", null);

        // Assert
        Assert.False(committed.IsExperiment);
        Assert.True(other.IsExperiment);
        Assert.True(unknown.IsExperiment);
    }

    /// <summary>
    ///     Proves the prior as an output for every combination of the committed run (no scratch folder) and a scratch run, an explicit and an
    ///     implicit name, and what the file is: the committed run writes the committed prior only; a scratch run writes a file of its own that is
    ///     none of the committed artifacts, in none of the committed folders, and not the model or record of the run.
    /// </summary>
    /// <param name="target">What the prior output is: committed-prior, committed-prior-alias, model, record, data-file, evaluation-file, scratch-own, scratch-model, scratch-record.</param>
    /// <param name="scratchRun">Whether the run has a scratch folder.</param>
    /// <param name="isExplicit">Whether the path was named with <c>--prior</c>.</param>
    /// <param name="expected">The outcome: <c>ok</c>, or the text the refusal contains.</param>
    [Theory]
    [InlineData("committed-prior", false, true, "ok")]
    [InlineData("committed-prior-alias", false, true, "ok")]
    [InlineData("committed-prior", false, false, "ok")]
    [InlineData("model", false, true, "is not the committed prior")]
    [InlineData("record", false, true, "is not the committed prior")]
    [InlineData("data-file", false, true, "is not the committed prior")]
    [InlineData("evaluation-file", false, true, "is not the committed prior")]
    [InlineData("scratch-own", false, true, "--model-dir")]
    [InlineData("committed-prior", true, true, "committed file or lies in a folder")]
    [InlineData("committed-prior-alias", true, true, "committed file or lies in a folder")]
    [InlineData("model", true, true, "committed file or lies in a folder")]
    [InlineData("record", true, true, "committed file or lies in a folder")]
    [InlineData("data-file", true, true, "committed file or lies in a folder")]
    [InlineData("evaluation-file", true, true, "committed file or lies in a folder")]
    [InlineData("scratch-own", true, true, "ok")]
    [InlineData("scratch-own", true, false, "ok")]
    [InlineData("scratch-model", true, true, "also the model or the record")]
    [InlineData("scratch-record", true, true, "also the model or the record")]
    public void RunScope_PriorOutput_EveryCombination_FollowsTheRule(string target, bool scratchRun, bool isExplicit, string expected)
    {
        // Arrange
        var scratch = Path.Combine(Path.GetTempPath(), "scratch-" + Guid.NewGuid().ToString("N"));
        var path = target switch
        {
            "committed-prior" => Committed.Prior,
            "committed-prior-alias" => Path.Combine(Repository, "tools", "elsewhere", "..", "DemaConsulting.Speech.Text.En.Trainer", "concept-prior.tsv"),
            "model" => Committed.Model,
            "record" => Committed.Record,
            "data-file" => Path.Combine(Repository, "data", "text-en", "train.tsv"),
            "evaluation-file" => Path.Combine(Committed.EvaluationDirectory, "summary.tsv"),
            "scratch-model" => Path.Combine(scratch, "x", "..", "heteronyms.bin"),
            "scratch-record" => Path.Combine(scratch, "training.json"),
            _ => Path.Combine(scratch, "my-prior.tsv"),
        };
        var scope = new RunScope("train-prior", Committed);

        // Act
        scope.PriorOutput(path, isExplicit, scratchRun, Path.Combine(scratch, "heteronyms.bin"), Path.Combine(scratch, "training.json"));
        var exception = Record.Exception(scope.Authorize);

        // Assert
        if (expected == "ok")
        {
            Assert.Null(exception);
        }
        else
        {
            var refusal = Assert.IsType<InvalidDataException>(exception);
            Assert.Contains(expected, refusal.Message, StringComparison.Ordinal);
            Assert.StartsWith("train-prior:", refusal.Message, StringComparison.Ordinal);
        }
    }
}
