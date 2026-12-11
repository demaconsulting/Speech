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
        Assert.Equal(Repository, Committed.WorkingTree);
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
            var committed = CommittedArtifacts.Of(Path.Combine(folder, "data", "text-en"));
            var upperRoot = Path.Combine(Path.GetDirectoryName(folder)!, Path.GetFileName(folder).ToUpperInvariant());
            Assert.Equal(Directory.Exists(upperRoot), committed.IsInRepository(Path.Combine(upperRoot, "Docs", "Evaluation", "Text-En", "Summary.tsv")));
            Assert.Equal(Directory.Exists(upperRoot), committed.IsCommittedDestination(Destination.EvaluationRecord, Path.Combine(upperRoot, "Docs", "Evaluation", "Text-En")));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>Proves a link to a committed file or folder is the committed path, and a scratch folder that is a link into the repository is inside it: a symbolic link or junction cannot hide a committed artifact or turn the repository into a scratch folder.</summary>
    [Fact]
    public void CommittedArtifacts_IsCommittedDestination_LinkToCommittedFolder_IsCommitted()
    {
        // Arrange: a folder outside the repository that links to the trainer folder, one that links to a folder outside the repository
        using var fixture = new TrainingFixture();
        var committed = CommittedArtifacts.Of(fixture.Root);
        Directory.CreateDirectory(fixture.TrainerDirectory);
        Directory.CreateDirectory(fixture.ScratchDirectory);
        var link = Path.Combine(Path.GetTempPath(), "guard-link-" + Guid.NewGuid().ToString("N"));
        var outward = Path.Combine(Path.GetTempPath(), "guard-outward-" + Guid.NewGuid().ToString("N"));
        Assert.SkipUnless(DirectoryLink.TryCreate(link, fixture.TrainerDirectory), DirectoryLink.SkipReason);
        try
        {
            Assert.SkipUnless(DirectoryLink.TryCreate(outward, fixture.ScratchDirectory), DirectoryLink.SkipReason);
            try
            {
                // Act / Assert
                Assert.True(committed.IsCommittedDestination(Destination.Record, Path.Combine(link, "training.json")));
                Assert.True(committed.IsCommittedDestination(Destination.Prior, Path.Combine(link, "concept-prior.tsv")));
                Assert.False(committed.IsCommittedDestination(Destination.Prior, Path.Combine(link, "README.md")));
                Assert.True(committed.IsInRepository(Path.Combine(link, "README.md")));
                Assert.True(committed.IsInRepository(Path.Combine(link, "new-folder", "x.tsv")));
                Assert.False(committed.MayWrite(Destination.LeakageReport, Path.Combine(link, "report.tsv")));
                Assert.False(committed.IsInRepository(Path.Combine(outward, "new-folder", "x.tsv")));
                Assert.True(committed.MayWrite(Destination.LeakageReport, Path.Combine(outward, "new-folder", "x.tsv")));
            }
            finally
            {
                Directory.Delete(outward);
            }
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    /// <summary>Proves each kind of write has its own committed destination, matched exactly: not a file or folder inside it, not a parent of it, not the committed destination of another kind, in any spelling; and the leakage report has none.</summary>
    [Fact]
    public void CommittedArtifacts_IsCommittedDestination_ExactlyTheDestinationOfTheKind_OnlyThat()
    {
        // Arrange
        var trainer = Path.Combine(Repository, "tools", "DemaConsulting.Speech.Text.En.Trainer");

        // Act / Assert: each kind has its destination
        Assert.Equal(Committed.Model, Committed.CommittedPathOf(Destination.Model));
        Assert.Equal(Committed.Record, Committed.CommittedPathOf(Destination.Record));
        Assert.Equal(Committed.Prior, Committed.CommittedPathOf(Destination.Prior));
        Assert.Equal(Committed.EvaluationDirectory, Committed.CommittedPathOf(Destination.EvaluationRecord));
        Assert.Equal(Committed.ExternalDirectory, Committed.CommittedPathOf(Destination.ExternalEvaluationRecord));
        Assert.Null(Committed.CommittedPathOf(Destination.LeakageReport));
        Assert.Throws<ArgumentOutOfRangeException>(() => Committed.CommittedPathOf((Destination)99));

        // Exactly the destination, in any spelling
        Assert.True(Committed.IsCommittedDestination(Destination.Model, Committed.Model));
        Assert.True(Committed.IsCommittedDestination(Destination.Record, Path.Combine(trainer, "x", "..", "training.json")));
        Assert.True(Committed.IsCommittedDestination(Destination.Prior, Committed.Prior));
        Assert.True(Committed.IsCommittedDestination(Destination.EvaluationRecord, Committed.EvaluationDirectory + Path.DirectorySeparatorChar));
        Assert.True(Committed.IsCommittedDestination(Destination.ExternalEvaluationRecord, Path.Combine(Committed.EvaluationDirectory, ".", "external")));
        Assert.True(Committed.IsCommittedDestination(Destination.EvaluationRecord, Path.Combine(Committed.EvaluationDirectory, "..", "text-en")));

        // Not inside it, not a parent of it, not the other kind's destination
        Assert.False(Committed.IsCommittedDestination(Destination.EvaluationRecord, Committed.ExternalDirectory));
        Assert.False(Committed.IsCommittedDestination(Destination.ExternalEvaluationRecord, Committed.EvaluationDirectory));
        Assert.False(Committed.IsCommittedDestination(Destination.EvaluationRecord, Path.Combine(Committed.EvaluationDirectory, "summary.tsv")));
        Assert.False(Committed.IsCommittedDestination(Destination.EvaluationRecord, Path.Combine(Committed.EvaluationDirectory, "sub")));
        Assert.False(Committed.IsCommittedDestination(Destination.ExternalEvaluationRecord, Path.Combine(Committed.ExternalDirectory, "sub")));
        Assert.False(Committed.IsCommittedDestination(Destination.EvaluationRecord, Path.GetDirectoryName(Committed.EvaluationDirectory)!));
        Assert.False(Committed.IsCommittedDestination(Destination.Model, Path.GetDirectoryName(Committed.Model)!));
        Assert.False(Committed.IsCommittedDestination(Destination.Record, Committed.Prior));
        Assert.False(Committed.IsCommittedDestination(Destination.Prior, Committed.Record));
        Assert.False(Committed.IsCommittedDestination(Destination.Model, Committed.Pins[0]));
        Assert.False(Committed.IsCommittedDestination(Destination.LeakageReport, Committed.Model));
        Assert.False(Committed.IsCommittedDestination(Destination.EvaluationRecord, Path.Combine(Repository, "docs", "evaluation", "text-en-other")));
        Assert.Throws<ArgumentNullException>(() => Committed.IsCommittedDestination(Destination.Model, null!));

        // A data folder that is not a repository's data/text-en has no committed destinations
        var other = CommittedArtifacts.Of(Path.Combine(Repository, "elsewhere"));
        Assert.False(other.IsCommittedDestination(Destination.Model, other.Model));
    }

    /// <summary>Proves the repository working tree is found as the nearest folder with a <c>.git</c> entry, a folder (a clone) or a file (a worktree or submodule), from the start folder up, the start included and need not exist, and that the committed artifacts take it as their tree.</summary>
    [Fact]
    public void CommittedArtifacts_FindRepositoryRoot_NearestGitEntry_IsTheWorkingTree()
    {
        // Arrange: a clone (.git folder), a worktree (.git file) nested below a folder that has none, and a start that does not exist
        var folder = Path.Combine(Path.GetTempPath(), "guard-root-" + Guid.NewGuid().ToString("N"));
        var clone = Path.Combine(folder, "clone");
        var worktree = Path.Combine(folder, "worktree");
        Directory.CreateDirectory(Path.Combine(clone, ".git"));
        Directory.CreateDirectory(Path.Combine(clone, "data", "text-en"));
        Directory.CreateDirectory(Path.Combine(worktree, "data", "text-en"));
        File.WriteAllText(Path.Combine(worktree, ".git"), "a worktree points to its repository from this file\n");
        try
        {
            // The root is returned as a real path (every link resolved), and the temporary folder can be behind a link (on macOS
            // /var is /private/var), so the expectation is the real path of the folders made above
            var realClone = RealPath.Of(clone);
            var realWorktree = RealPath.Of(worktree);

            // Act / Assert
            Assert.Equal(realClone, CommittedArtifacts.FindRepositoryRoot(Path.Combine(clone, "data", "text-en")));
            Assert.Equal(realClone, CommittedArtifacts.FindRepositoryRoot(clone));
            Assert.Equal(realClone, CommittedArtifacts.FindRepositoryRoot(Path.Combine(clone, "not", "yet", "there")));
            Assert.Equal(realClone, CommittedArtifacts.FindRepositoryRoot(Path.Combine(clone, "x", "..", "data")));
            Assert.Equal(realWorktree, CommittedArtifacts.FindRepositoryRoot(Path.Combine(worktree, "data", "text-en")));
            Assert.Equal(realClone, CommittedArtifacts.Of(Path.Combine(clone, "data", "text-en")).WorkingTree);
            Assert.Equal(realWorktree, CommittedArtifacts.Of(Path.Combine(worktree, "data", "text-en")).WorkingTree);

            // The tree also decides what is inside: a folder of the clone that no committed location names is inside, a sibling is not
            var committed = CommittedArtifacts.Of(Path.Combine(clone, "data", "text-en"));
            Assert.True(committed.IsInRepository(Path.Combine(clone, "anything", "at", "all")));
            Assert.False(committed.IsInRepository(Path.Combine(folder, "scratch")));
            Assert.False(committed.IsInRepository(Path.Combine(folder, "clone-scratch")));
            Assert.Throws<ArgumentNullException>(() => CommittedArtifacts.FindRepositoryRoot(null!));

            // Without a .git entry above a data/text-en layout, the folder two levels above the data folder is the tree
            var bare = Path.Combine(Path.GetTempPath(), "guard-bare-" + Guid.NewGuid().ToString("N"));
            if (CommittedArtifacts.FindRepositoryRoot(bare) is null)
            {
                Assert.Equal(bare, CommittedArtifacts.Of(Path.Combine(bare, "data", "text-en")).WorkingTree);
                Assert.Null(CommittedArtifacts.Of(Path.Combine(bare, "elsewhere")).WorkingTree);
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>Proves what is inside the repository: the committed files and folders, any other file or folder of the working tree (a new folder, the repository root) and any folder that holds the repository, and what is not: a folder entirely outside it, also when it does not exist yet and when it only begins with the name of the repository folder.</summary>
    [Fact]
    public void CommittedArtifacts_IsInRepository_WorkingTreeAndItsParents_AreInsideAndOtherPlacesAreNot()
    {
        // Act / Assert: inside
        Assert.True(Committed.IsInRepository(Repository));
        Assert.True(Committed.IsInRepository(Committed.Model));
        Assert.True(Committed.IsInRepository(Path.Combine(Repository, "data", "text-en")));
        Assert.True(Committed.IsInRepository(Path.Combine(Repository, "data", "text-en", "sub", "x.tsv")));
        Assert.True(Committed.IsInRepository(Path.Combine(Repository, "src", "DemaConsulting.Speech.Text.En", "Resources", "subdir")));
        Assert.True(Committed.IsInRepository(Path.Combine(Repository, "docs", "new-folder")));
        Assert.True(Committed.IsInRepository(Path.Combine(Repository, "scratch", "concept-prior.tsv")));
        Assert.True(Committed.IsInRepository(Path.Combine(Repository, "x", "..", "docs")));
        Assert.True(Committed.IsInRepository(Path.GetDirectoryName(Repository)!));

        // Outside
        Assert.False(Committed.IsInRepository(Repository + "-scratch"));
        Assert.False(Committed.IsInRepository(Path.Combine(Path.GetTempPath(), "scratch", "heteronyms.bin")));
        Assert.False(Committed.IsInRepository(Path.Combine(Path.GetTempPath(), "guard-other-" + Guid.NewGuid().ToString("N"), "a", "b")));
        Assert.Throws<ArgumentNullException>(() => Committed.IsInRepository(null!));
    }

    /// <summary>Proves the one rule for a destination: allowed exactly when it is the committed destination of its own kind or entirely outside the repository, for every kind and every kind of place.</summary>
    /// <param name="kindValue">The kind of write (a <c>Destination</c>).</param>
    /// <param name="place">The place: committed, inside-committed, parent, other-kind, data, resources-subfolder, new-folder, root, outside, outside-dotdot, outside-new.</param>
    /// <param name="expected">Whether the write is allowed.</param>
    [Theory]
    [InlineData(Destination.Model, "committed", true)]
    [InlineData(Destination.Model, "inside-committed", false)]
    [InlineData(Destination.Model, "parent", false)]
    [InlineData(Destination.Model, "other-kind", false)]
    [InlineData(Destination.Model, "data", false)]
    [InlineData(Destination.Model, "new-folder", false)]
    [InlineData(Destination.Model, "root", false)]
    [InlineData(Destination.Model, "outside", true)]
    [InlineData(Destination.Record, "committed", true)]
    [InlineData(Destination.Record, "inside-committed", false)]
    [InlineData(Destination.Record, "parent", false)]
    [InlineData(Destination.Record, "other-kind", false)]
    [InlineData(Destination.Record, "data", false)]
    [InlineData(Destination.Record, "outside-dotdot", true)]
    [InlineData(Destination.Prior, "committed", true)]
    [InlineData(Destination.Prior, "inside-committed", false)]
    [InlineData(Destination.Prior, "parent", false)]
    [InlineData(Destination.Prior, "other-kind", false)]
    [InlineData(Destination.Prior, "data", false)]
    [InlineData(Destination.Prior, "resources-subfolder", false)]
    [InlineData(Destination.Prior, "outside-new", true)]
    [InlineData(Destination.EvaluationRecord, "committed", true)]
    [InlineData(Destination.EvaluationRecord, "inside-committed", false)]
    [InlineData(Destination.EvaluationRecord, "parent", false)]
    [InlineData(Destination.EvaluationRecord, "other-kind", false)]
    [InlineData(Destination.EvaluationRecord, "data", false)]
    [InlineData(Destination.EvaluationRecord, "resources-subfolder", false)]
    [InlineData(Destination.EvaluationRecord, "new-folder", false)]
    [InlineData(Destination.EvaluationRecord, "root", false)]
    [InlineData(Destination.EvaluationRecord, "outside", true)]
    [InlineData(Destination.ExternalEvaluationRecord, "committed", true)]
    [InlineData(Destination.ExternalEvaluationRecord, "inside-committed", false)]
    [InlineData(Destination.ExternalEvaluationRecord, "parent", false)]
    [InlineData(Destination.ExternalEvaluationRecord, "other-kind", false)]
    [InlineData(Destination.ExternalEvaluationRecord, "data", false)]
    [InlineData(Destination.ExternalEvaluationRecord, "resources-subfolder", false)]
    [InlineData(Destination.ExternalEvaluationRecord, "new-folder", false)]
    [InlineData(Destination.ExternalEvaluationRecord, "root", false)]
    [InlineData(Destination.ExternalEvaluationRecord, "outside-dotdot", true)]
    [InlineData(Destination.LeakageReport, "committed", false)]
    [InlineData(Destination.LeakageReport, "other-kind", false)]
    [InlineData(Destination.LeakageReport, "data", false)]
    [InlineData(Destination.LeakageReport, "new-folder", false)]
    [InlineData(Destination.LeakageReport, "outside", true)]
    public void CommittedArtifacts_MayWrite_EveryKindAndPlace_FollowsTheOneRule(object kindValue, string place, bool expected)
    {
        // Arrange
        var kind = (Destination)kindValue;
        var committed = Committed.CommittedPathOf(kind) ?? Path.Combine(Repository, "docs", "x-report.tsv");
        var outside = Path.Combine(Path.GetTempPath(), "outside-" + Guid.NewGuid().ToString("N"));
        var otherKind = kind switch
        {
            Destination.EvaluationRecord => Committed.ExternalDirectory,
            Destination.ExternalEvaluationRecord => Committed.EvaluationDirectory,
            _ => Committed.Pins[0],
        };
        var path = place switch
        {
            "committed" => committed,
            "inside-committed" => Path.Combine(committed, "sub"),
            "parent" => Path.GetDirectoryName(committed)!,
            "other-kind" => otherKind,
            "data" => Path.Combine(Repository, "data", "text-en"),
            "resources-subfolder" => Path.Combine(Repository, "src", "DemaConsulting.Speech.Text.En", "Resources", "subdir"),
            "new-folder" => Path.Combine(Repository, "docs", "new-folder"),
            "root" => Repository,
            "outside-dotdot" => Path.Combine(outside, "a", "..", "b"),
            "outside-new" => Path.Combine(outside, "not", "yet", "there.tsv"),
            _ => outside,
        };

        // Act / Assert
        Assert.Equal(expected, Committed.MayWrite(kind, path));
    }

    /// <summary>Proves a cache folder is the git-ignored external folder of the data folder (or inside it) or entirely outside the repository, and nothing else in the repository, through a link as well.</summary>
    [Fact]
    public void CommittedArtifacts_RequireCacheFolder_IgnoredFolderOrOutside_OnlyThose()
    {
        // Act / Assert
        Committed.RequireCacheFolder(Path.Combine(Repository, "data", "text-en", "external"));
        Committed.RequireCacheFolder(Path.Combine(Repository, "data", "text-en", "external", "cluster-corpus"));
        Committed.RequireCacheFolder(Path.Combine(Path.GetTempPath(), "cache-" + Guid.NewGuid().ToString("N")));
        foreach (var refused in new[]
        {
            Path.Combine(Repository, "data", "text-en"),
            Path.Combine(Repository, "data", "text-en", "x"),
            Path.Combine(Repository, "src", "cache"),
            Repository,
            Path.GetDirectoryName(Repository)!,
        })
        {
            var exception = Assert.Throws<InvalidDataException>(() => Committed.RequireCacheFolder(refused));
            Assert.Contains("cache folder must be", exception.Message, StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentNullException>(() => Committed.RequireCacheFolder(null!));
    }

    /// <summary>
    ///     Proves the rule of <see cref="RunScope"/> for every combination of what a run writes, whether it has an input that is not the
    ///     committed one and whether the command has a committed run: a run that writes nothing committed is free; a run that writes a
    ///     committed artifact must have no such input and must write committed artifacts only; a command without a committed run never writes one.
    /// </summary>
    /// <param name="writes">What the run writes: none, scratch, committed-all, committed-model-only, committed-and-scratch, evaluation-folder, evaluation-subfolder (the external record folder), the committed folder of the other kind (external-as-main, main-as-external), a subfolder of the committed folder (main-subfolder), or a place inside the repository that is none of them (in-repository).</param>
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
    [InlineData("external-as-main", false, true, "is inside the repository")]
    [InlineData("external-as-main", true, true, "is inside the repository")]
    [InlineData("main-as-external", false, true, "is inside the repository")]
    [InlineData("main-subfolder", false, true, "is inside the repository")]
    [InlineData("main-subfolder", true, true, "is inside the repository")]
    [InlineData("in-repository", false, true, "is inside the repository")]
    [InlineData("in-repository", true, true, "is inside the repository")]
    [InlineData("in-repository", true, false, "is inside the repository")]
    public void RunScope_Authorize_EveryCombination_FollowsTheRule(string writes, bool experiment, bool hasCommittedRun, string expected)
    {
        // Arrange
        var scope = new RunScope("train", Committed, hasCommittedRun);
        var scratch = Path.Combine(Path.GetTempPath(), "scratch-" + Guid.NewGuid().ToString("N"));
        (Destination Kind, string Path)[] paths = writes switch
        {
            "none" => [],
            "scratch" => [(Destination.Model, Path.Combine(scratch, "heteronyms.bin")), (Destination.Record, Path.Combine(scratch, "training.json"))],
            "committed-all" => [(Destination.Model, Committed.Model), (Destination.Record, Committed.Record)],
            "committed-model-only" => [(Destination.Model, Committed.Model)],
            "committed-and-scratch" => [(Destination.Record, Committed.Record), (Destination.Model, Path.Combine(scratch, "heteronyms.bin"))],
            "evaluation-folder" => [(Destination.EvaluationRecord, Committed.EvaluationDirectory)],
            "evaluation-subfolder" => [(Destination.ExternalEvaluationRecord, Committed.ExternalDirectory)],
            "external-as-main" => [(Destination.EvaluationRecord, Committed.ExternalDirectory)],
            "main-as-external" => [(Destination.ExternalEvaluationRecord, Committed.EvaluationDirectory)],
            "main-subfolder" => [(Destination.EvaluationRecord, Path.Combine(Committed.EvaluationDirectory, "sub"))],
            _ => [(Destination.Model, Path.Combine(Repository, "data", "text-en", "heteronyms.bin"))],
        };
        foreach (var (kind, path) in paths)
        {
            scope.Writes(kind, path);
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
            .Writes(Destination.EvaluationRecord, Committed.EvaluationDirectory)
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
        var scope = new RunScope("train", Committed).Writes(Destination.Record, alias).Input("--prune 0", isCommitted: false);

        // Act / Assert
        Assert.Throws<InvalidDataException>(scope.Authorize);
        Assert.Throws<ArgumentNullException>(() => new RunScope(null!, Committed));
        Assert.Throws<ArgumentNullException>(() => new RunScope("train", null!));
    }

    /// <summary>Proves the folders that hold committed files are inside the repository even when no working tree can be found (a data folder that is not a repository's data/text-en, with no .git entry above), and a path elsewhere is not.</summary>
    [Fact]
    public void CommittedArtifacts_IsInRepository_NoWorkingTree_TheCommittedFoldersAreStillInside()
    {
        // Arrange
        var other = CommittedArtifacts.Of(Path.Combine(Repository, "elsewhere"));

        // Act / Assert
        Assert.Equal(4, other.Folders.Count);
        Assert.All(other.Folders, folder => Assert.True(other.IsInRepository(Path.Combine(folder, "x.tsv"))));
        Assert.False(other.IsInRepository(Path.Combine(Path.GetTempPath(), "guard-elsewhere-" + Guid.NewGuid().ToString("N"), "x.tsv")));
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
    /// <param name="target">What the prior output is: committed-prior, committed-prior-alias, model, record, data-file, evaluation-file, new-folder-file, scratch-own, scratch-model, scratch-record.</param>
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
    [InlineData("committed-prior", true, true, "is the committed prior")]
    [InlineData("committed-prior-alias", true, true, "is the committed prior")]
    [InlineData("model", true, true, "is inside the repository")]
    [InlineData("record", true, true, "is inside the repository")]
    [InlineData("data-file", true, true, "is inside the repository")]
    [InlineData("evaluation-file", true, true, "is inside the repository")]
    [InlineData("new-folder-file", true, true, "is inside the repository")]
    [InlineData("new-folder-file", true, false, "is inside the repository")]
    [InlineData("new-folder-file", false, true, "is not the committed prior")]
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
            "new-folder-file" => Path.Combine(Repository, "docs", "new-folder", "my-prior.tsv"),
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
