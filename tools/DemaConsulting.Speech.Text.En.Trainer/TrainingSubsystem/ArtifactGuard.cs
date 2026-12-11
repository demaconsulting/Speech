using DemaConsulting.Speech.Text.En.Trainer.TrainingDataSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     Whether a command reads the concept prior (<c>train</c>, <c>evaluate</c>) or writes it (<c>train-prior</c>), so the guard
///     classifies <c>--prior</c> as an experiment input or as an output that must not alias another artifact.
/// </summary>
internal enum PriorUse
{
    /// <summary>The prior is read: another file than the committed prior makes the run an experiment.</summary>
    Input,

    /// <summary>The prior is written: the committed run writes the committed prior, a scratch run a file of its own.</summary>
    Output,
}

/// <summary>
///     What a trainer command writes, by kind: each kind has at most one committed destination, which a committed run writes and
///     nothing else may.
/// </summary>
internal enum Destination
{
    /// <summary>The heteronym model file written by <c>train</c>; its committed destination is the model of the repository.</summary>
    Model,

    /// <summary>The training record file written by <c>train</c> and <c>train-prior</c>; its committed destination is <c>training.json</c> of the trainer folder.</summary>
    Record,

    /// <summary>The concept prior file written by <c>train-prior</c>; its committed destination is <c>concept-prior.tsv</c> of the trainer folder.</summary>
    Prior,

    /// <summary>The folder of the evaluation record written by <c>evaluate --write</c>; its committed destination is exactly <c>docs/evaluation/text-en</c>.</summary>
    EvaluationRecord,

    /// <summary>The folder of the external evaluation record written by <c>evaluate-external --write</c>; its committed destination is exactly <c>docs/evaluation/text-en/external</c>.</summary>
    ExternalEvaluationRecord,

    /// <summary>The leakage report file written by <c>check-data</c>; it has no committed destination, so only a place outside the repository is allowed.</summary>
    LeakageReport,
}

/// <summary>
///     The committed artifacts of a repository that the trainer commands read or write: the heteronym model, the training record,
///     the frozen concept prior, the pins of the external datasets and the evaluation records.
/// </summary>
/// <remarks>
///     <para>
///     The locations are derived from the data folder (<c>&lt;repository&gt;/data/text-en</c>), the way every command derives
///     them, so a command run against another checkout names that checkout's files. Paths are compared as full paths with every
///     link resolved (<see cref="LeakageChecker.ResolveRealPath"/>) and with the letter case of the file system that holds them (asked
///     of the file system, <see cref="LeakageChecker.IsSamePath"/>, never assumed from the operating system), so a relative
///     path, a <c>..</c> segment, a link or another spelling of a committed path is the committed path.
///     </para>
///     <para>
///     <b>The one rule for a write destination</b> (<see cref="MayWrite"/>): a destination is allowed exactly when it is (a) the
///     committed destination of its own kind (<see cref="CommittedPathOf"/>): the same file or folder, not a folder inside it, not
///     a parent of it and not the committed destination of another kind; or (b) entirely outside the repository working tree
///     (<see cref="IsInRepository"/>, scratch). Everything else inside the repository is refused, whatever it holds.
///     </para>
///     <para>
///     Immutable and thread-safe.
///     </para>
/// </remarks>
/// <param name="Repository">The repository root, two levels above the data folder.</param>
/// <param name="Layout">Whether the data folder is a <c>data/text-en</c> folder, so that the locations below are those of a repository.</param>
/// <param name="Model">The committed model file.</param>
/// <param name="Record">The committed training record.</param>
/// <param name="Prior">The committed frozen concept prior.</param>
/// <param name="Pins">The pins of the external datasets and their per-file pins.</param>
/// <param name="EvaluationDirectory">The folder of the evaluation record (it contains the external evaluation record folder).</param>
/// <param name="ExternalDirectory">The folder of the external evaluation record.</param>
/// <param name="Data">The data folder the artifacts were derived from (the training data, the evaluation sets, <c>README.md</c> and <c>MANIFEST.tsv</c> are in it).</param>
/// <param name="WorkingTree">The root of the repository working tree (<see cref="FindRepositoryRoot"/>), or null when there is none to find.</param>
internal sealed record CommittedArtifacts(
    string Repository,
    bool Layout,
    string Model,
    string Record,
    string Prior,
    IReadOnlyList<string> Pins,
    string EvaluationDirectory,
    string ExternalDirectory,
    string Data,
    string? WorkingTree)
{
    /// <summary>
    ///     Finds the root of the repository working tree that holds a folder: the nearest folder, the start itself included, that
    ///     contains a <c>.git</c> entry (a folder, or the file of a worktree or a submodule). The start is resolved through every
    ///     link first, so a link into a repository finds that repository.
    /// </summary>
    /// <param name="start">The folder to start from (it need not exist). Must not be null.</param>
    /// <returns>The full real path of the root, or null when no folder from the start up holds a <c>.git</c> entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="start"/> is null.</exception>
    public static string? FindRepositoryRoot(string start)
    {
        ArgumentNullException.ThrowIfNull(start);
        for (var directory = new DirectoryInfo(LeakageChecker.ResolveRealPath(start)); directory is not null; directory = directory.Parent)
        {
            var entry = Path.Combine(directory.FullName, ".git");
            if (Directory.Exists(entry) || File.Exists(entry))
            {
                return directory.FullName;
            }
        }

        return null;
    }

    /// <summary>
    ///     Derives the committed locations from a data folder.
    /// </summary>
    /// <param name="dataRoot">The full path of the data folder. Must not be null.</param>
    /// <returns>The committed artifacts of the repository that holds the data folder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataRoot"/> is null.</exception>
    public static CommittedArtifacts Of(string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        var root = Path.GetFullPath(dataRoot);
        var repository = Path.GetFullPath(Path.Combine(root, "..", ".."));
        var trainer = Path.Combine(repository, "tools", "DemaConsulting.Speech.Text.En.Trainer");
        var evaluation = Path.Combine(repository, "docs", "evaluation", "text-en");
        var named = new DirectoryInfo(root);
        var layout = string.Equals(named.Name, "text-en", StringComparison.Ordinal)
            && string.Equals(named.Parent?.Name, "data", StringComparison.Ordinal);

        // The working tree is found from where the committed locations are (the repository above data/text-en), else from the data
        // folder itself; with no .git entry anywhere above, a data/text-en layout makes its repository folder the tree.
        var tree = FindRepositoryRoot(layout ? repository : root) ?? (layout ? repository : null);
        return new CommittedArtifacts(
            repository,
            layout,
            Path.Combine(repository, "src", "DemaConsulting.Speech.Text.En", "Resources", TrainCommand.ModelFileName),
            Path.Combine(trainer, TrainCommand.RecordFileName),
            Path.Combine(trainer, TrainCommand.PriorFileName),
            [Path.Combine(trainer, "external-sources.json"), Path.Combine(trainer, "external-files.tsv")],
            evaluation,
            Path.Combine(evaluation, "external"),
            root,
            tree);
    }

    /// <summary>
    ///     Gets the folders that hold committed files: the trainer folder (record, prior, pins and the tool's sources), the model
    ///     folder, the data folder and the evaluation record folder. A scratch run writes in none of them.
    /// </summary>
    public IReadOnlyList<string> Folders =>
    [
        Path.GetDirectoryName(Record)!,
        Path.GetDirectoryName(Model)!,
        Data,
        EvaluationDirectory,
    ];

    /// <summary>
    ///     Tells whether two paths name the same place: the same full path once links are resolved, with letter case compared as
    ///     the file system of each folder compares it (<see cref="LeakageChecker.IsSamePath"/>), not as the operating system
    ///     usually does. Spellings that may be one file when the file system cannot be asked count as the same.
    /// </summary>
    /// <param name="first">The first path. Must not be null.</param>
    /// <param name="second">The second path. Must not be null.</param>
    /// <returns><see langword="true"/> when the paths are the same.</returns>
    /// <exception cref="ArgumentNullException">A path is null.</exception>
    public static bool SamePath(string first, string second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return LeakageChecker.IsSamePath(first, second);
    }

    /// <summary>
    ///     Gets the committed destination of a kind of write.
    /// </summary>
    /// <param name="kind">The kind of write.</param>
    /// <returns>The committed file or folder, or null when the kind has none (<see cref="Destination.LeakageReport"/>).</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a kind.</exception>
    public string? CommittedPathOf(Destination kind) => kind switch
    {
        Destination.Model => Model,
        Destination.Record => Record,
        Destination.Prior => Prior,
        Destination.EvaluationRecord => EvaluationDirectory,
        Destination.ExternalEvaluationRecord => ExternalDirectory,
        Destination.LeakageReport => null,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a kind of write destination"),
    };

    /// <summary>
    ///     Tells whether a path is exactly the committed destination of a kind: the same file or folder, in any spelling. A folder
    ///     inside it, a parent of it and the committed destination of another kind are not. A data folder that is not a
    ///     repository's <c>data/text-en</c> has no committed destinations.
    /// </summary>
    /// <param name="kind">The kind of write.</param>
    /// <param name="path">The file or folder a command would write. Must not be null.</param>
    /// <returns><see langword="true"/> when writing the path is the committed run's write of this kind.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool IsCommittedDestination(Destination kind, string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Layout && CommittedPathOf(kind) is { } committed && SamePath(path, committed);
    }

    /// <summary>
    ///     Tells whether a path is inside the repository working tree or overlaps it (is the tree itself or a folder that holds
    ///     it), so that it is not entirely outside. Every link is resolved first, so a scratch folder that is a link into the tree,
    ///     or lies below one, is inside; a folder that does not exist yet is judged by its nearest existing ancestor. The folders that
    ///     hold committed files are inside as well, which matters when the data folder is not in a working tree.
    /// </summary>
    /// <param name="path">The file or folder a command would write. Must not be null.</param>
    /// <returns><see langword="true"/> when the path is not entirely outside the repository.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool IsInRepository(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        IEnumerable<string> roots = WorkingTree is null ? Folders : [WorkingTree, .. Folders];
        return roots.Any(root => LeakageChecker.IsInside(path, root) || LeakageChecker.IsInside(root, path));
    }

    /// <summary>
    ///     The one rule for a write destination: it is allowed exactly when it is the committed destination of its own kind
    ///     (<see cref="IsCommittedDestination"/>) or lies entirely outside the repository (<see cref="IsInRepository"/>).
    /// </summary>
    /// <param name="kind">The kind of write.</param>
    /// <param name="path">The file or folder a command would write. Must not be null.</param>
    /// <returns><see langword="true"/> when a command may write the path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool MayWrite(Destination kind, string path) => IsCommittedDestination(kind, path) || !IsInRepository(path);

    /// <summary>
    ///     Requires that a cache folder (downloaded third-party files) is the one place of the repository that is declared for it, the
    ///     git-ignored <c>external</c> folder of the data folder (or a folder inside it), or lies entirely outside the repository.
    /// </summary>
    /// <remarks>
    ///     The comparison is made on real paths: a link below an outside cache folder can lead into the repository, a link in the
    ///     data folder can move the repository, and a link in place of the ignored folder can lead into tracked files, so a lexical
    ///     comparison would not be a boundary. The ignored folder is judged by its own path (not its target).
    /// </remarks>
    /// <param name="cachePath">The requested cache folder. Must not be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="cachePath"/> is null.</exception>
    /// <exception cref="InvalidDataException">The cache folder is in the repository and not inside the ignored folder.</exception>
    public void RequireCacheFolder(string cachePath)
    {
        ArgumentNullException.ThrowIfNull(cachePath);
        var ignored = Path.Combine(LeakageChecker.ResolveRealPath(Data), "external");
        if (!LeakageChecker.IsLexicallyInside(LeakageChecker.ResolveRealPath(cachePath), ignored) && IsInRepository(cachePath))
        {
            throw new InvalidDataException(
                $"the cache folder must be inside {Path.Combine(Data, "external")} (git-ignored) or outside the repository {WorkingTree ?? Repository}; refusing {cachePath}");
        }
    }

    /// <summary>
    ///     Requires that the data folder is a repository's <c>data/text-en</c>, as the committed locations are derived from it.
    /// </summary>
    /// <param name="command">The command name for the message.</param>
    /// <param name="alternative">The option that names the location instead, for the message.</param>
    /// <exception cref="InvalidDataException">The data folder is not <c>data/text-en</c> under a <c>data</c> folder.</exception>
    public void RequireLayout(string command, string alternative)
    {
        if (!Layout)
        {
            throw new InvalidDataException(
                $"{command}: the committed locations are derived from a data folder named data/text-en, and the one in use is not, so they would name folders around {Repository}; use {alternative}");
        }
    }
}

/// <summary>
///     Decides, in one place for every trainer command, whether a run is the committed run (it may write the committed artifacts) or
///     an experiment (it must not touch them).
/// </summary>
/// <remarks>
///     <para>
///     <b>The rule.</b> A run lists the files it writes, each with its kind (<see cref="Destination"/>), and the inputs that are not the
///     committed ones: a recipe override, a prior other than the committed prior, a model other than the committed model, a record other
///     than the committed record, other pins. (0) <b>Every destination</b> is checked first by the one destination rule
///     (<see cref="CommittedArtifacts.MayWrite"/>): exactly the committed destination of its kind, or entirely outside the repository;
///     a destination inside the repository that is not the committed one (a data folder, a subfolder of the committed folder, a folder
///     around it, the committed folder of another kind) is refused, whatever the inputs. (1) A run that writes none of the committed
///     artifacts is free: it is a scratch run, whatever its inputs. (2) A run that
///     writes a committed artifact must be the committed run: it has no input that is not the committed one, and every file it
///     writes is a committed artifact, so a folder that holds some of the committed files (the committed trainer folder as
///     <c>--model-dir</c>) cannot give a mixed write. (3) A command that has no committed run (the leakage report of
///     <c>check-data</c>) may write no committed artifact at all. A refusal is an <see cref="InvalidDataException"/>, which every
///     command reports as a usage error (exit code <c>2</c>) before anything is fitted or written.
///     </para>
///     <para>
///     Paths are compared by <see cref="CommittedArtifacts.SamePath"/>, so relative paths, <c>..</c> segments and links cannot
///     hide a committed file. Reading is never restricted: <c>--check</c> runs and the studies write nothing.
///     </para>
///     <para>
///     <b>The prior is an input or an output, stated explicitly.</b> <c>train</c> and <c>evaluate</c> read <c>--prior</c>
///     (<see cref="PriorInput"/>): a prior other than the committed one makes the run an experiment. <c>train-prior</c> writes it
///     (<see cref="PriorOutput"/>): an explicit prior is the committed prior in the committed run and a file of its own in a scratch
///     run, never another artifact, so the committed prior, the model, the record, the evaluation files, the data files and the
///     other files of the committed folders cannot be overwritten with the text of a prior. Reading the committed prior as an input
///     is always fine.
///     </para>
/// </remarks>
internal sealed class RunScope
{
    /// <summary>The command name for the messages.</summary>
    private readonly string _command;

    /// <summary>The committed artifacts of the repository the data folder belongs to.</summary>
    private readonly CommittedArtifacts _committed;

    /// <summary>Whether the command has a committed run at all.</summary>
    private readonly bool _hasCommittedRun;

    /// <summary>The kinds and paths of the files and folders the run writes.</summary>
    private readonly List<(Destination Kind, string Path)> _writes = [];

    /// <summary>The descriptions of the inputs that are not the committed ones.</summary>
    private readonly List<string> _experimentInputs = [];

    /// <summary>The refusals that hold whatever else the run does (an output that aliases another artifact, an experiment without a scratch folder).</summary>
    private readonly List<string> _refusals = [];

    /// <summary>
    ///     Initializes the scope of a run.
    /// </summary>
    /// <param name="command">The command name for the messages. Must not be null.</param>
    /// <param name="committed">The committed artifacts. Must not be null.</param>
    /// <param name="hasCommittedRun">Whether the command may write the committed artifacts at all (<c>train</c>, <c>train-prior</c>, <c>evaluate --write</c>, <c>evaluate-external --write</c>); false for a command whose output is never a committed artifact.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public RunScope(string command, CommittedArtifacts committed, bool hasCommittedRun = true)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(committed);
        _command = command;
        _committed = committed;
        _hasCommittedRun = hasCommittedRun;
    }

    /// <summary>Gets the inputs of the run that are not the committed ones, as described by the command.</summary>
    public IReadOnlyList<string> ExperimentInputs => _experimentInputs;

    /// <summary>Gets a value indicating whether the run is an experiment: some input is not the committed one.</summary>
    public bool IsExperiment => _experimentInputs.Count > 0;

    /// <summary>
    ///     Adds a file or folder the run writes, with the kind of write it is; the destination rule of
    ///     <see cref="CommittedArtifacts.MayWrite"/> is applied to it by <see cref="Authorize"/>.
    /// </summary>
    /// <param name="kind">The kind of write.</param>
    /// <param name="path">The full path.</param>
    /// <returns>This scope.</returns>
    public RunScope Writes(Destination kind, string path)
    {
        _writes.Add((kind, path));
        return this;
    }

    /// <summary>
    ///     States an input of the run and whether it is the committed one.
    /// </summary>
    /// <param name="description">What the input is, for the message (an option and its value).</param>
    /// <param name="isCommitted"><see langword="true"/> when the input is the committed one (the default); false makes the run an experiment.</param>
    /// <returns>This scope.</returns>
    public RunScope Input(string description, bool isCommitted)
    {
        if (!isCommitted)
        {
            _experimentInputs.Add(description);
        }

        return this;
    }

    /// <summary>
    ///     States the concept prior of a command that reads it (<c>train</c>, <c>evaluate</c>): an input, committed when it is the
    ///     committed prior.
    /// </summary>
    /// <param name="description">What the input is, for the message (an option and its value).</param>
    /// <param name="path">The prior file, or null when it cannot be told (then it is not the committed one).</param>
    /// <returns>This scope.</returns>
    public RunScope PriorInput(string description, string? path) =>
        Input(description, path is not null && CommittedArtifacts.SamePath(path, _committed.Prior));

    /// <summary>
    ///     States the concept prior of a command that writes it (<c>train-prior</c>): an output, whose name decides what the run is.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     The only writer of the committed prior is the committed run, which has no <c>--model-dir</c>: there an explicit prior must
    ///     be the committed prior, so another file is an experiment that needs <c>--model-dir</c>. A scratch run (<c>--model-dir</c>)
    ///     writes an explicit prior to a file of its own: the destination rule applies (outside the repository, since the committed
    ///     prior is not a scratch file), and the file is not the model or the record the run writes (it would replace the binary model
    ///     or the record with the text of the prior). A prior that is not named takes the folder's place and is the committed prior
    ///     exactly when the folder is the committed trainer folder, which is the committed run.
    ///     </para>
    /// </remarks>
    /// <param name="path">The full path the prior is written to.</param>
    /// <param name="isExplicit">Whether the path was named (<c>--prior</c>) rather than taken from the folder.</param>
    /// <param name="scratchRun">Whether the run names a scratch folder (<c>--model-dir</c>).</param>
    /// <param name="siblings">The other files the run writes (the model and the record), which the prior must not be.</param>
    /// <returns>This scope.</returns>
    public RunScope PriorOutput(string path, bool isExplicit, bool scratchRun, params string[] siblings)
    {
        _writes.Add((Destination.Prior, path));
        if (!isExplicit)
        {
            return this;
        }

        if (!scratchRun)
        {
            if (!CommittedArtifacts.SamePath(path, _committed.Prior))
            {
                _refusals.Add(
                    $"--prior {path} is not the committed prior, so this run is an experiment, and the committed run writes the committed prior only; "
                    + "an experiment writes to a scratch folder (--model-dir <dir>) and never to the committed files");
            }

            return this;
        }

        if (_committed.IsCommittedDestination(Destination.Prior, path))
        {
            _refusals.Add($"--prior {path} is the committed prior; a scratch run (--model-dir) never writes it, so name a file of its own outside the repository");
        }
        else if (siblings.Any(sibling => CommittedArtifacts.SamePath(path, sibling)))
        {
            _refusals.Add($"--prior {path} is also the model or the record this run writes; name another file for the prior");
        }

        return this;
    }

    /// <summary>
    ///     Refuses a run that writes a destination the rule of <see cref="CommittedArtifacts.MayWrite"/> does not allow, that would put
    ///     an experiment into the committed files, or that would write only some of them. Nothing is written or deleted before this is called.
    /// </summary>
    /// <exception cref="InvalidDataException">The run breaks the rule of this class; the message names the inputs and the files.</exception>
    public void Authorize()
    {
        var refusals = new List<string>(_refusals);
        foreach (var (kind, path) in _writes)
        {
            if (!_committed.MayWrite(kind, path))
            {
                var committedPath = _committed.Layout ? _committed.CommittedPathOf(kind) : null;
                refusals.Add(
                    $"{Describe(kind)} '{path}' is inside the repository {_committed.WorkingTree ?? _committed.Repository} (or around it) and is not exactly "
                    + (committedPath is null ? "a place outside it" : $"the committed destination '{committedPath}'")
                    + "; a run writes the committed destination of the kind exactly, or a scratch destination entirely outside the repository");
            }
        }

        if (refusals.Count > 0)
        {
            throw new InvalidDataException($"{_command}: {string.Join("; ", refusals)}");
        }

        var committed = _writes.Where(write => _committed.IsCommittedDestination(write.Kind, write.Path)).Select(static write => write.Path).ToList();
        if (committed.Count == 0)
        {
            return;
        }

        if (!_hasCommittedRun)
        {
            throw new InvalidDataException($"{_command}: {Name(committed)} is a committed artifact; this command never writes one, so choose another output");
        }

        if (_experimentInputs.Count > 0)
        {
            throw new InvalidDataException(
                $"{_command}: {string.Join(", ", _experimentInputs)} make this run an experiment, but it would write the committed {Name(committed)}; "
                + "an experiment writes to a scratch folder outside the repository (--model-dir, or --record-dir for an evaluation record) and never to the committed files");
        }

        var others = _writes.Where(write => !_committed.IsCommittedDestination(write.Kind, write.Path)).Select(static write => write.Path).ToList();
        if (others.Count > 0)
        {
            throw new InvalidDataException(
                $"{_command}: the run would write the committed {Name(committed)} together with {Name(others)}; "
                + "a run writes either the committed files only (no --model-dir, no --record-dir) or a scratch folder only, never a mixture");
        }
    }

    /// <summary>
    ///     Describes a kind of write for a message.
    /// </summary>
    /// <param name="kind">The kind of write.</param>
    /// <returns>The description.</returns>
    private static string Describe(Destination kind) => kind switch
    {
        Destination.Model => "the model file",
        Destination.Record => "the training record file",
        Destination.Prior => "the concept prior file",
        Destination.EvaluationRecord => "the evaluation record folder",
        Destination.ExternalEvaluationRecord => "the external evaluation record folder",
        _ => "the leakage report file",
    };

    /// <summary>
    ///     Names paths for a message.
    /// </summary>
    /// <param name="paths">The paths.</param>
    /// <returns>The file names, quoted.</returns>
    private static string Name(IEnumerable<string> paths) => string.Join(" and ", paths.Select(static path => $"'{path}'"));
}
