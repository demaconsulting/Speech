using DemaConsulting.Speech.Text.En.Trainer.ExternalEvaluationSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;

/// <summary>
///     Runs the <c>train</c>, <c>evaluate</c> and <c>evaluate-external</c> commands in memory against a <see cref="TrainingFixture"/>.
/// </summary>
internal static class CommandHarness
{
    /// <summary>
    ///     Runs <c>train</c> with the fixture folder as the current directory.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    /// <param name="args">The command arguments.</param>
    /// <returns>The exit code, standard output and standard error.</returns>
    public static (int ExitCode, string Output, string Error) Train(TrainingFixture fixture, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = TrainCommand.Run(args, output, error, fixture.BaseDirectory, fixture.BaseDirectory);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>
    ///     Runs <c>evaluate</c> with the fixture folder as the current directory.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    /// <param name="args">The command arguments.</param>
    /// <returns>The exit code, standard output and standard error.</returns>
    public static (int ExitCode, string Output, string Error) Evaluate(TrainingFixture fixture, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = EvaluateCommand.Run(args, output, error, fixture.BaseDirectory, fixture.BaseDirectory);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>
    ///     Runs <c>evaluate-external</c> with the fixture folder as the current directory.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    /// <param name="fetcher">Opens an archive instead of the network, or null for the default download.</param>
    /// <param name="args">The command arguments.</param>
    /// <returns>The exit code, standard output and standard error.</returns>
    public static (int ExitCode, string Output, string Error) EvaluateExternal(TrainingFixture fixture, Func<Uri, CancellationToken, Stream>? fetcher, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = EvaluateExternalCommand.Run(args, output, error, fixture.BaseDirectory, fixture.BaseDirectory, fetcher);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>
    ///     Runs <c>train-prior</c> with the fixture folder as the current directory.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    /// <param name="args">The command arguments.</param>
    /// <returns>The exit code, standard output and standard error.</returns>
    public static (int ExitCode, string Output, string Error) TrainPrior(TrainingFixture fixture, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = TrainPriorCommand.Run(args, output, error, fixture.BaseDirectory, fixture.BaseDirectory);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>
    ///     Fits the prior into a model folder (<c>train-prior</c>) and then trains the model there (<c>train</c>), as every
    ///     training now needs the frozen prior as an input.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    /// <param name="modelDirectory">The model folder.</param>
    /// <param name="args">Further arguments of <c>train</c> (the experiment overrides apply to the prior fit too when it accepts them).</param>
    /// <returns>The result of <c>train-prior</c> when it failed, else the result of <c>train</c>.</returns>
    public static (int ExitCode, string Output, string Error) TrainWithPrior(TrainingFixture fixture, string modelDirectory, params string[] args)
    {
        var prior = TrainPrior(fixture, "--model-dir", modelDirectory);
        return prior.ExitCode != 0 ? prior : Train(fixture, ["--model-dir", modelDirectory, .. args]);
    }

    /// <summary>
    ///     Trains the fixture into the committed locations of its repository layout (the prior with <c>train-prior</c>, then the model with
    ///     <c>train</c>, neither with <c>--model-dir</c>), as the maintainer's committed run does.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    public static void TrainCommitted(TrainingFixture fixture)
    {
        var prior = TrainPrior(fixture);
        var (exitCode, output, error) = prior.ExitCode != 0 ? prior : Train(fixture);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"training the fixture into the committed locations failed with {exitCode}: {output}{error}");
        }
    }

    /// <summary>
    ///     Trains the fixture into its model folder, as most tests need a model: the prior first, then the model.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    /// <returns>The path of the model folder.</returns>
    public static string TrainFixtureModel(TrainingFixture fixture)
    {
        var (exitCode, output, error) = TrainWithPrior(fixture, fixture.ModelDirectory);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"training the fixture failed with {exitCode}: {output}{error}");
        }

        return fixture.ModelDirectory;
    }

    /// <summary>
    ///     Replaces the gate thresholds of the training record in a model folder, as a fixture whose data has only some
    ///     gate sets needs.
    /// </summary>
    /// <param name="modelDirectory">The model folder.</param>
    /// <param name="thresholds">The gate sets and their thresholds in basis points, in ordinal order of the sets.</param>
    public static void SetGateThresholds(string modelDirectory, params (string Set, int BasisPoints)[] thresholds)
    {
        var path = Path.Combine(modelDirectory, TrainCommand.RecordFileName);
        var record = TrainingRecord.Parse(File.ReadAllText(path));
        var gate = thresholds.Select(static threshold => new GateThreshold(threshold.Set, threshold.BasisPoints)).ToList();
        File.WriteAllText(path, (record with { Evaluation = record.Evaluation with { GateThresholds = gate } }).ToJson());
    }
}
