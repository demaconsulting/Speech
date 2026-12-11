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
internal sealed record CommittedArtifacts(
    string Repository,
    bool Layout,
    string Model,
    string Record,
    string Prior,
    IReadOnlyList<string> Pins,
    string EvaluationDirectory,
    string ExternalDirectory,
    string Data)
{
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
        return new CommittedArtifacts(
            repository,
            layout,
            Path.Combine(repository, "src", "DemaConsulting.Speech.Text.En", "Resources", TrainCommand.ModelFileName),
            Path.Combine(trainer, TrainCommand.RecordFileName),
            Path.Combine(trainer, TrainCommand.PriorFileName),
            [Path.Combine(trainer, "external-sources.json"), Path.Combine(trainer, "external-files.tsv")],
            evaluation,
            Path.Combine(evaluation, "external"),
            root);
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
    ///     Tells whether a path is one of the committed artifacts, or lies inside the committed evaluation records.
    /// </summary>
    /// <param name="path">The path of a file or folder a command would write. Must not be null.</param>
    /// <returns><see langword="true"/> when writing the path changes a committed artifact.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool Contains(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return SamePath(path, Model)
            || SamePath(path, Record)
            || SamePath(path, Prior)
            || Pins.Any(pin => SamePath(path, pin))
            || LeakageChecker.IsInside(path, EvaluationDirectory);
    }

    /// <summary>
    ///     Tells whether a path is a committed artifact (<see cref="Contains"/>) or lies inside a folder that holds committed files
    ///     (<see cref="Folders"/>): the data files, <c>README.md</c> and <c>MANIFEST.tsv</c>, the trainer's own sources, the other
    ///     files of the model folder.
    /// </summary>
    /// <param name="path">The path of a file a command would write. Must not be null.</param>
    /// <returns><see langword="true"/> when the path is a committed artifact or in a committed folder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public bool IsCommittedOrInCommittedFolder(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Contains(path) || Folders.Any(folder => LeakageChecker.IsInside(path, folder));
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
///     <b>The rule.</b> A run lists the files it writes and the inputs that are not the committed ones: a recipe override, a prior
///     other than the committed prior, a model other than the committed model, a record other than the committed record, other pins.
///     (1) A run that writes none of the committed artifacts is free: it is a scratch run, whatever its inputs. (2) A run that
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

    /// <summary>The files and folders the run writes.</summary>
    private readonly List<string> _writes = [];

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
    ///     Adds a file or folder the run writes.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <returns>This scope.</returns>
    public RunScope Writes(string path)
    {
        _writes.Add(path);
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
    ///     writes an explicit prior to a file that is none of the committed artifacts, lies in none of the folders that hold
    ///     them, and is not the model or the record the run writes (it would replace the binary model or the record with the
    ///     text of the prior). A prior that is not named takes the folder's place and is the committed prior exactly when the folder
    ///     is the committed trainer folder, which is the committed run.
    ///     </para>
    /// </remarks>
    /// <param name="path">The full path the prior is written to.</param>
    /// <param name="isExplicit">Whether the path was named (<c>--prior</c>) rather than taken from the folder.</param>
    /// <param name="scratchRun">Whether the run names a scratch folder (<c>--model-dir</c>).</param>
    /// <param name="siblings">The other files the run writes (the model and the record), which the prior must not be.</param>
    /// <returns>This scope.</returns>
    public RunScope PriorOutput(string path, bool isExplicit, bool scratchRun, params string[] siblings)
    {
        _writes.Add(path);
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

        if (_committed.IsCommittedOrInCommittedFolder(path))
        {
            _refusals.Add(
                $"--prior {path} is a committed file or lies in a folder that holds committed files (the trainer, model, data and evaluation folders); "
                + "a scratch run (--model-dir) never writes there, so name a file of its own");
        }
        else if (siblings.Any(sibling => CommittedArtifacts.SamePath(path, sibling)))
        {
            _refusals.Add($"--prior {path} is also the model or the record this run writes; name another file for the prior");
        }

        return this;
    }

    /// <summary>
    ///     Refuses a run that would put an experiment into the committed files, or that would write only some of them.
    /// </summary>
    /// <exception cref="InvalidDataException">The run breaks the rule of this class; the message names the inputs and the files.</exception>
    public void Authorize()
    {
        if (_refusals.Count > 0)
        {
            throw new InvalidDataException($"{_command}: {string.Join("; ", _refusals)}");
        }

        var committed = _writes.Where(_committed.Contains).ToList();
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
                + "an experiment writes to a scratch folder (--model-dir, or --record-dir for an evaluation record) and never to the committed files");
        }

        var others = _writes.Where(path => !_committed.Contains(path)).ToList();
        if (others.Count > 0)
        {
            throw new InvalidDataException(
                $"{_command}: the run would write the committed {Name(committed)} together with {Name(others)}; "
                + "a run writes either the committed files only (no --model-dir, no --record-dir) or a scratch folder only, never a mixture");
        }
    }

    /// <summary>
    ///     Names paths for a message.
    /// </summary>
    /// <param name="paths">The paths.</param>
    /// <returns>The file names, quoted.</returns>
    private static string Name(IEnumerable<string> paths) => string.Join(" and ", paths.Select(static path => $"'{path}'"));
}
