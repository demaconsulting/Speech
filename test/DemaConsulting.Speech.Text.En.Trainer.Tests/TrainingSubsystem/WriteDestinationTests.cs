using System.Security.Cryptography;
using System.Text.RegularExpressions;
using DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;
using DemaConsulting.Speech.Text.En.Trainer.TrainingDataSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Tests of the one rule for a write destination, over every trainer command that writes and every place it can be asked to write: a
///     destination is allowed exactly when it is the committed destination of its own kind or lies entirely outside the repository, and
///     everything else inside the repository is refused with exit code 2 before anything is written or deleted.
/// </summary>
public sealed partial class WriteDestinationTests
{
    /// <summary>The trainer folder of a repository (the committed record, prior and pins).</summary>
    private const string Trainer = "tools/DemaConsulting.Speech.Text.En.Trainer";

    /// <summary>The folder of the committed model of a repository.</summary>
    private const string Resources = "src/DemaConsulting.Speech.Text.En/Resources";

    /// <summary>The folder of the committed evaluation record of a repository.</summary>
    private const string Evaluation = "docs/evaluation/text-en";

    /// <summary>The names of the trainer commands that write, one per kind of destination they take from the command line.</summary>
    private static readonly string[] CommandNames = ["train", "train-prior", "train-prior --prior", "evaluate", "evaluate-external", "check-data"];

    /// <summary>
    ///     The places inside the repository every command must refuse, as spelled on the command line (relative to the repository folder,
    ///     which is the current directory): a data folder, a folder of the committed model, a new folder, the repository root, a parent of a
    ///     committed folder, a folder inside a committed folder, and other spellings of these.
    /// </summary>
    private static readonly string[] SharedPlaces =
    [
        "data/text-en",
        "./data/text-en/",
        "docs/../data/text-en",
        "DATA/TEXT-EN",
        "{base}/data/text-en",
        "data/text-en/sub",
        Resources + "/subdir",
        "docs/new-folder",
        "docs",
        "docs/evaluation",
        Evaluation + "/sub",
        Evaluation + "/external/sub",
        Trainer + "/sub",
        ".",
    ];

    /// <summary>The committed folders of the other kinds that a command must refuse as its own destination, by command.</summary>
    private static readonly Dictionary<string, string[]> SiblingPlaces = new(StringComparer.Ordinal)
    {
        ["train"] = [Trainer, Resources, Evaluation, Evaluation + "/external"],
        ["train-prior"] = [Resources, Evaluation, Evaluation + "/external"],
        ["train-prior --prior"] = [Trainer, Resources, Evaluation, Evaluation + "/external"],

        // A record folder is a folder the command fills and cleans, so a folder that holds the repository overlaps it and is refused too
        ["evaluate"] = [Evaluation + "/external", Trainer, Resources, ".."],
        ["evaluate-external"] = [Evaluation, Trainer, Resources, ".."],
        ["check-data"] = [Trainer, Resources, Evaluation, Evaluation + "/external"],
    };

    /// <summary>
    ///     The kind of destination of each command, and the audited places in the source where a trainer command writes a file or a folder
    ///     (<see cref="WriteCalls"/>): the file, how many write calls it holds and which destination rule decides it.
    /// </summary>
    private static readonly Dictionary<string, (int Calls, string Rule)> AuditedWriteCalls = new(StringComparer.Ordinal)
    {
        ["CorpusCache.cs"] = (3, "the corpus cache folder, checked by CommittedArtifacts.RequireCacheFolder in CorpusCommand"),
        ["CorpusCommand.cs"] = (2, "cluster-sources.tsv and cluster-removals.tsv of the data folder, fixed by the command (no destination option)"),
        ["ExternalEvaluationRecord.cs"] = (2, "Destination.ExternalEvaluationRecord, authorized by evaluate-external before the write"),
        ["ExternalSourceCache.cs"] = (7, "the external source cache folder, checked by CommittedArtifacts.RequireCacheFolder in evaluate-external"),
        ["LeakageChecker.cs"] = (3, "Destination.LeakageReport (the report), and the transient case probe file of PathCase, created and deleted in a folder at once"),
        ["ConceptPrior.cs"] = (1, "Destination.Prior, authorized by train-prior before the write"),
        ["EvaluationRecord.cs"] = (3, "Destination.EvaluationRecord (the record and the deletion of obsolete files), authorized by evaluate before the write"),
        ["TrainCommand.cs"] = (4, "Destination.Model and Destination.Record, authorized by train before the write"),
        ["TrainPriorCommand.cs"] = (3, "Destination.Prior and Destination.Record, authorized by train-prior before the write"),
    };

    /// <summary>Gets the pattern of the calls that write, create, move or delete a file or a folder.</summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"\bFile\.(WriteAll\w*|AppendAll\w*|Create\w*|Delete|Move|Copy|Replace|SetAttributes|OpenWrite|Open)\b|\bDirectory\.(CreateDirectory|CreateSymbolicLink|Delete|Move)\b|\bnew\s+(StreamWriter|FileStream)\b|\.Save\(|\.CreateText\(|\.OpenWrite\(")]
    private static partial Regex WriteCalls();

    /// <summary>
    ///     Proves every command that writes is covered by the table of this class, and every kind of destination is taken by a command of it:
    ///     adding a command or a kind of destination without a row here fails this test.
    /// </summary>
    [Fact]
    public void WriteDestination_EveryKindOfDestination_IsTakenByACommandOfTheTable()
    {
        // Act
        var kinds = Enum.GetValues<Destination>().Select(static kind => kind.ToString()).Order(StringComparer.Ordinal).ToArray();
        var covered = new[]
        {
            Destination.Model, Destination.Record, Destination.Prior, Destination.EvaluationRecord, Destination.ExternalEvaluationRecord, Destination.LeakageReport,
        }.Select(static kind => kind.ToString()).Order(StringComparer.Ordinal).ToArray();

        // Assert
        Assert.Equal(kinds, covered);
        Assert.Equal(CommandNames.Order(StringComparer.Ordinal), SiblingPlaces.Keys.Order(StringComparer.Ordinal));
        Assert.All(CommandNames, name => Assert.NotNull(Run(name)));
    }

    /// <summary>
    ///     Proves every place in the trainer's sources that writes or deletes a file is one the destination rule was audited for: a new
    ///     write call in a file, or in a new file, fails this test until the call has been given a destination that goes through
    ///     <see cref="RunScope"/> (or <see cref="CommittedArtifacts.RequireCacheFolder"/>) and is listed in <c>AuditedWriteCalls</c> and in the audit table of the
    ///     ArtifactGuard design.
    /// </summary>
    [Fact]
    public void WriteDestination_WriteCallsInTheTrainerSources_AreTheAuditedOnes()
    {
        // Arrange
        var source = FindTrainerSources();
        Assert.SkipWhen(source is null, "The trainer sources are not beside the test binaries.");

        // Act
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (relative.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) || relative.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                continue;
            }

            var count = WriteCalls().Count(File.ReadAllText(file));
            if (count > 0)
            {
                found[Path.GetFileName(file)] = count;
            }
        }

        // Assert
        var audited = AuditedWriteCalls.ToDictionary(static entry => entry.Key, static entry => entry.Value.Calls, StringComparer.Ordinal);
        Assert.Equal(audited.OrderBy(static entry => entry.Key, StringComparer.Ordinal), found.OrderBy(static entry => entry.Key, StringComparer.Ordinal));
    }

    /// <summary>
    ///     Proves, for each command, that a destination inside the repository that is not the committed destination of its kind is refused:
    ///     a data folder, a subfolder of the committed model folder, a new folder, the repository root, a parent of a committed folder, a
    ///     folder inside a committed folder, the committed folder of another kind, a scratch folder that is a link into the repository, and the
    ///     other spellings of these (relative, <c>..</c>, letter case, trailing separator, absolute). The exit code is 2, the refusal names the
    ///     rule, and nothing is written, created or deleted anywhere in the repository folder or its scratch folder.
    /// </summary>
    /// <param name="command">The command: train, train-prior, train-prior --prior, evaluate, evaluate-external or check-data.</param>
    [Theory]
    [InlineData("train")]
    [InlineData("train-prior")]
    [InlineData("train-prior --prior")]
    [InlineData("evaluate")]
    [InlineData("evaluate-external")]
    [InlineData("check-data")]
    public void WriteDestination_InsideTheRepositoryAndNotCommitted_IsRefusedAndNothingIsWritten(string command)
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainCommitted(fixture);
        var run = Run(command);
        var linked = Path.Combine(fixture.BaseDirectory, "docs", "linked");
        Directory.CreateDirectory(linked);
        var link = Path.Combine(fixture.ScratchDirectory, "link-into-repository");
        Directory.CreateDirectory(fixture.ScratchDirectory);
        var places = SharedPlaces.Concat(SiblingPlaces[command]).Select(place => place.Replace("{base}", fixture.BaseDirectory, StringComparison.Ordinal)).ToList();
        var linkCreated = DirectoryLink.TryCreate(link, linked);
        if (linkCreated)
        {
            places.Add(Path.Combine(link, "sub"));
            places.Add(link);
        }

        var before = Snapshot(fixture);
        var failures = new List<string>();

        try
        {
            // Act
            foreach (var place in places)
            {
                var (exitCode, output, error) = run(fixture, place);
                var named = error.Contains("is inside the repository", StringComparison.Ordinal)
                    || (command == "check-data" && error.Contains("outside the data folder", StringComparison.Ordinal));
                if (exitCode != 2 || !named || output.Contains("wrote", StringComparison.Ordinal))
                {
                    failures.Add($"{command} -> {place}: exit {exitCode}: {output}{error}");
                }
            }

            // Assert
            Assert.Empty(failures);
            Assert.Equal(before, Snapshot(fixture));
        }
        finally
        {
            if (linkCreated)
            {
                Directory.Delete(link);
            }
        }
    }

    /// <summary>
    ///     Proves the exact committed destinations of the other kinds are refused as a destination of a command: an evaluation record folder as
    ///     the external record folder and the reverse, the committed prior, record and model as the report of <c>check-data</c>, and the
    ///     committed model, record and evaluation files as the prior of a scratch <c>train-prior</c>; and nothing is written.
    /// </summary>
    [Fact]
    public void WriteDestination_CommittedDestinationOfAnotherKind_IsRefusedAndNothingIsWritten()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainCommitted(fixture);
        var before = Snapshot(fixture);
        var failures = new List<string>();

        // Act
        var results = new List<(string What, (int ExitCode, string Output, string Error) Result)>
        {
            ("evaluate as the external record folder", CommandHarness.Evaluate(fixture, "--write", "--record-dir", Evaluation + "/external")),
            ("evaluate-external as the evaluation record folder", CommandHarness.EvaluateExternal(fixture, null, "--write", "--record-dir", Evaluation)),
            ("evaluate-external as the evaluation record folder, spelled with ..", CommandHarness.EvaluateExternal(fixture, null, "--write", "--record-dir", "docs/evaluation/other/../text-en")),
        };
        foreach (var file in new[] { fixture.CommittedModel, fixture.CommittedRecord, fixture.CommittedPrior })
        {
            var report = CheckData(fixture, file);
            results.Add(($"check-data report {Path.GetFileName(file)}", report));
            var prior = CommandHarness.TrainPrior(fixture, "--model-dir", fixture.ModelDirectory, "--prior", file);
            results.Add(($"train-prior --prior {Path.GetFileName(file)} in a scratch run", prior));
        }

        // Assert
        foreach (var (what, (exitCode, output, error)) in results)
        {
            if (exitCode != 2 || output.Contains("wrote", StringComparison.Ordinal) || error.Length == 0)
            {
                failures.Add($"{what}: exit {exitCode}: {output}{error}");
            }
        }

        Assert.Empty(failures);
        Assert.Equal(before, Snapshot(fixture));
    }

    /// <summary>
    ///     Proves a destination entirely outside the repository is a scratch destination and works, in every spelling (absolute, relative to
    ///     the current directory, with a <c>..</c> segment, with a trailing separator, in a folder that does not exist yet), for the
    ///     commands that write a model folder, and that the committed files stay as they were.
    /// </summary>
    /// <param name="spelling">The spelling: absolute, relative, dotdot or trailing.</param>
    [Theory]
    [InlineData("absolute")]
    [InlineData("relative")]
    [InlineData("dotdot")]
    [InlineData("trailing")]
    public void WriteDestination_OutsideTheRepository_ModelFolderAndPriorAreWritten(string spelling)
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainCommitted(fixture);
        var committedBefore = Snapshot(fixture, committedOnly: true);
        var outside = Path.Combine(fixture.ScratchDirectory, "new", "folder");
        var named = spelling switch
        {
            "relative" => Path.GetRelativePath(fixture.BaseDirectory, outside),
            "dotdot" => Path.Combine(fixture.ScratchDirectory, "other", "..", "new", "folder"),
            "trailing" => outside + Path.DirectorySeparatorChar,
            _ => outside,
        };

        // Act
        var prior = CommandHarness.TrainPrior(fixture, "--model-dir", named);
        var model = CommandHarness.Train(fixture, "--model-dir", named);
        var ownPrior = CommandHarness.TrainPrior(fixture, "--model-dir", named, "--prior", Path.Combine(named, "own", "p.tsv"));

        // Assert
        Assert.Equal(0, prior.ExitCode);
        Assert.Equal(0, model.ExitCode);
        Assert.Equal(0, ownPrior.ExitCode);
        Assert.True(File.Exists(Path.Combine(outside, TrainCommand.ModelFileName)));
        Assert.True(File.Exists(Path.Combine(outside, TrainCommand.RecordFileName)));
        Assert.True(File.Exists(Path.Combine(outside, TrainCommand.PriorFileName)));
        Assert.True(File.Exists(Path.Combine(outside, "own", "p.tsv")));
        Assert.Equal(committedBefore, Snapshot(fixture, committedOnly: true));
    }

    /// <summary>
    ///     Proves the committed run of <c>evaluate</c> may write an evaluation record to a folder entirely outside the repository, in a
    ///     relative spelling as well, and that this writes nothing in the committed evaluation folder.
    /// </summary>
    [Fact]
    public void WriteDestination_OutsideTheRepository_EvaluationRecordIsWritten()
    {
        // Arrange
        using var fixture = new TrainingFixture();
        CommandHarness.TrainCommitted(fixture);
        var outside = Path.Combine(fixture.ScratchDirectory, "record");
        var committedBefore = Snapshot(fixture, committedOnly: true);

        // Act
        var absolute = CommandHarness.Evaluate(fixture, "--write", "--record-dir", outside);

        // Assert
        Assert.True(absolute.ExitCode == 0, absolute.Output + absolute.Error);
        Assert.True(Directory.GetFiles(outside).Length > 0);
        Assert.Equal(committedBefore, Snapshot(fixture, committedOnly: true));
        Assert.False(Directory.Exists(fixture.CommittedEvaluationDirectory));
    }

    /// <summary>
    ///     Proves a refused destination does not delete a file either: an obsolete <c>seeds.tsv</c> in a folder inside the repository that is not
    ///     the committed folder of the kind is left alone, where a write to the committed folder deletes it.
    /// </summary>
    [Fact]
    public void WriteDestination_RefusedFolderWithObsoleteFile_IsNotCleanedUp()
    {
        // Arrange: seeds.tsv is a file of an earlier layout that a write of the record deletes from its folder
        using var fixture = new TrainingFixture();
        CommandHarness.TrainCommitted(fixture);
        var subfolder = Path.Combine(fixture.CommittedEvaluationDirectory, "sub");
        Directory.CreateDirectory(subfolder);
        var seeds = Path.Combine(subfolder, "seeds.tsv");
        File.WriteAllText(seeds, "obsolete\n");
        var external = Path.Combine(fixture.CommittedExternalDirectory, "seeds.tsv");
        Directory.CreateDirectory(fixture.CommittedExternalDirectory);
        File.WriteAllText(external, "obsolete\n");
        var before = Snapshot(fixture);

        // Act
        var inside = CommandHarness.Evaluate(fixture, "--write", "--record-dir", subfolder);
        var sibling = CommandHarness.Evaluate(fixture, "--write", "--record-dir", fixture.CommittedExternalDirectory);
        var siblingOfExternal = CommandHarness.EvaluateExternal(fixture, null, "--write", "--record-dir", fixture.CommittedEvaluationDirectory);

        // Assert
        Assert.Equal(2, inside.ExitCode);
        Assert.Equal(2, sibling.ExitCode);
        Assert.Equal(2, siblingOfExternal.ExitCode);
        Assert.True(File.Exists(seeds));
        Assert.True(File.Exists(external));
        Assert.Equal(before, Snapshot(fixture));
    }

    /// <summary>
    ///     Gets the way to run a command with a destination, spelled as on the command line, relative to the repository folder.
    /// </summary>
    /// <param name="command">The command name of <see cref="CommandNames"/>.</param>
    /// <returns>The runner: given the fixture and the destination, it runs the command and returns its exit code, output and error.</returns>
    private static Func<TrainingFixture, string, (int ExitCode, string Output, string Error)> Run(string command) => command switch
    {
        "train" => static (fixture, place) => CommandHarness.Train(fixture, "--model-dir", place),
        "train-prior" => static (fixture, place) => CommandHarness.TrainPrior(fixture, "--model-dir", place),
        "train-prior --prior" => static (fixture, place) => CommandHarness.TrainPrior(fixture, "--model-dir", fixture.ModelDirectory, "--prior", Path.Combine(place, "my-prior.tsv")),
        "evaluate" => static (fixture, place) => CommandHarness.Evaluate(fixture, "--write", "--record-dir", place),
        "evaluate-external" => static (fixture, place) => CommandHarness.EvaluateExternal(fixture, null, "--write", "--record-dir", place),
        "check-data" => static (fixture, place) => CheckData(fixture, Path.Combine(place, "report.tsv")),
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "not a command of the table"),
    };

    /// <summary>
    ///     Runs <c>check-data</c> with a leakage report.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    /// <param name="report">The report file, as spelled on the command line.</param>
    /// <returns>The exit code, standard output and standard error.</returns>
    private static (int ExitCode, string Output, string Error) CheckData(TrainingFixture fixture, string report)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var evaluationSets = Path.Combine(fixture.ScratchDirectory, "eval-sets");
        var exitCode = CheckDataCommand.Run(
            ["--data", fixture.Root, "--eval-sets", evaluationSets, "--leakage-report", report],
            output,
            error,
            fixture.BaseDirectory,
            fixture.BaseDirectory,
            static _ => null);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>
    ///     Describes everything in the repository folder and in its scratch folder, so a test can prove a refused run neither wrote, created
    ///     nor deleted anything.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    /// <param name="committedOnly">Whether to describe only the committed files and the folder of the committed evaluation record.</param>
    /// <returns>One line per folder (its name) and per file (its name and SHA-256), in ordinal order.</returns>
    private static string[] Snapshot(TrainingFixture fixture, bool committedOnly = false)
    {
        var roots = committedOnly ? [fixture.CommittedModelDirectory, fixture.TrainerDirectory, fixture.CommittedEvaluationDirectory] : new[] { fixture.BaseDirectory, fixture.ScratchDirectory };
        var lines = new List<string>();
        foreach (var root in roots)
        {
            lines.Add("R " + Path.GetRelativePath(fixture.BaseDirectory, root) + (Directory.Exists(root) ? string.Empty : " (absent)"));
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var entry in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(fixture.BaseDirectory, entry);
                lines.Add(Directory.Exists(entry) ? "D " + relative : "F " + relative + " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(entry))));
            }
        }

        return [.. lines.Order(StringComparer.Ordinal)];
    }

    /// <summary>
    ///     Finds the trainer's source folder by walking up from the test binaries to the folder that holds <c>Speech.slnx</c>.
    /// </summary>
    /// <returns>The source folder, or <see langword="null"/> when it is not found.</returns>
    private static string? FindTrainerSources()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Speech.slnx")))
            {
                var folder = Path.Combine(directory.FullName, "tools", "DemaConsulting.Speech.Text.En.Trainer");
                return Directory.Exists(folder) ? folder : null;
            }
        }

        return null;
    }
}
