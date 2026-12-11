using System.Globalization;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The experiment overrides of the fit recipe that the <c>train</c> and <c>train-prior</c> commands accept, as text.
/// </summary>
/// <remarks>
///     <para>
///     An override is written <c>--name value</c>, <c>--name=value</c> or <c>name=value</c>. The values are kept as text and
///     parsed here with the invariant culture, so an experiment such as <c>train --model-dir tmp lambda-lexical=0.5</c> never depends on the
///     culture of the machine. A value is a non-negative decimal number (digits, an optional decimal point and an optional
///     exponent, no sign, no separators); the integer settings need a whole number. The temperature is pinned and has no
///     override. Whether a number is in the valid range is decided by <see cref="FitSettings.Validate"/>.
///     </para>
///     <para>
///     Stateless and thread-safe.
///     </para>
/// </remarks>
internal static class FitOverrides
{
    /// <summary>The option names of the settings that take a whole number.</summary>
    private static readonly string[] WholeNumberOptions = ["--scale", "--prune", "--natural-weight", "--max-iterations"];

    /// <summary>The option names of the settings that take a real number.</summary>
    private static readonly string[] RealNumberOptions = ["--tolerance", "--lambda-lexical", "--lambda-structure", "--lambda-concept", "--lambda-bias", "--lambda-prior"];

    /// <summary>Gets every override option name, in the order the usage text lists them.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. WholeNumberOptions, .. RealNumberOptions];

    /// <summary>
    ///     Tells whether a name is an override option.
    /// </summary>
    /// <param name="name">The option name with its leading dashes.</param>
    /// <returns><see langword="true"/> when the name is an override.</returns>
    public static bool IsOverride(string name) => Names.Contains(name, StringComparer.Ordinal);

    /// <summary>
    ///     Checks that the text of an override has the form its setting needs.
    /// </summary>
    /// <param name="name">The option name with its leading dashes. Must be an override.</param>
    /// <param name="value">The text of the value.</param>
    /// <returns>The problem, or null when the text is acceptable.</returns>
    public static string? Check(string name, string value)
    {
        if (WholeNumberOptions.Contains(name, StringComparer.Ordinal))
        {
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _)
                ? null
                : $"option {name} needs a non-negative whole number";
        }

        return double.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? null
            : $"option {name} needs a non-negative number";
    }

    /// <summary>
    ///     Applies the overrides to a recipe and validates the result.
    /// </summary>
    /// <param name="settings">The recipe to start from. Must not be null.</param>
    /// <param name="overrides">The overrides by option name; each value must have passed <see cref="Check"/>. Must not be null.</param>
    /// <returns>The recipe with the overrides applied.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidDataException">An override names no setting or a setting is out of its range.</exception>
    public static FitSettings Apply(FitSettings settings, IReadOnlyDictionary<string, string> overrides)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(overrides);
        foreach (var (name, text) in overrides)
        {
            settings = name switch
            {
                "--scale" => settings with { Scale = Whole(text) },
                "--prune" => settings with { PruneThreshold = Whole(text) },
                "--natural-weight" => settings with { NaturalWeight = Whole(text) },
                "--max-iterations" => settings with { MaxIterations = Whole(text) },
                "--tolerance" => settings with { Tolerance = Real(text) },
                "--lambda-lexical" => settings with { Lambdas = settings.Lambdas with { Lexical = Real(text) } },
                "--lambda-structure" => settings with { Lambdas = settings.Lambdas with { Structure = Real(text) } },
                "--lambda-concept" => settings with { Lambdas = settings.Lambdas with { Concept = Real(text) } },
                "--lambda-bias" => settings with { Lambdas = settings.Lambdas with { Bias = Real(text) } },
                "--lambda-prior" => settings with { Lambdas = settings.Lambdas with { Prior = Real(text) } },
                _ => throw new InvalidDataException($"'{name}' is not a setting of the fit recipe"),
            };
        }

        settings.Validate();
        return settings;
    }

    /// <summary>
    ///     Reads a whole number with the invariant culture.
    /// </summary>
    /// <param name="text">The text, already checked.</param>
    /// <returns>The number.</returns>
    private static int Whole(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);

    /// <summary>
    ///     Reads a real number with the invariant culture.
    /// </summary>
    /// <param name="text">The text, already checked.</param>
    /// <returns>The number.</returns>
    private static double Real(string text) => double.Parse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture);
}
