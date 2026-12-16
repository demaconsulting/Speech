using System.Globalization;

namespace DemaConsulting.Speech.TextReview;

/// <summary>
///     The options of one review run.
/// </summary>
/// <param name="Files">The text files to review, in order.</param>
/// <param name="OutputPath">The TSV output file, or <see langword="null"/> for standard output.</param>
/// <param name="Threshold">Heteronym readings with a lower confidence are reported.</param>
/// <param name="AllHeteronyms">Whether every heteronym reading is reported, whatever its confidence.</param>
/// <param name="All">Whether every normalization, heteronym and word is reported (debugging).</param>
/// <param name="Culture">The culture whose date order reads an ambiguous numeric date, or <see langword="null"/> for the current one.</param>
internal sealed record ReviewOptions(
    IReadOnlyList<string> Files,
    string? OutputPath,
    double Threshold,
    bool AllHeteronyms,
    bool All,
    CultureInfo? Culture)
{
    /// <summary>The default confidence below which a heteronym reading is reported.</summary>
    public const double DefaultThreshold = 0.8;

    /// <summary>The usage text.</summary>
    public const string Usage = """
        Usage: TextReview <file> [<file>...] [options]

        Lists only the risky rows of the English front end (normalization, text analysis, G2P) for whole texts, as TSV.
        A *.md or *.markdown file is reduced to plain prose first, like the Proofreader does.

        Options:
          -o, --out <file>      Write the TSV to <file> instead of standard output
          --threshold <0..1>    Report heteronym readings with a lower confidence (default 0.8)
          --all-heteronyms      Report every heteronym reading, whatever its confidence
          --all                 Debugging: report every normalization, heteronym reading and word
          --culture <name>      Culture whose date order reads an ambiguous numeric date (default: the current one)
          -h, --help            Print this text

        Kinds: normalized, guessed-pronunciation, heteronym (and word with --all). A count by kind goes to stderr.
        Exit codes: 0 success, 2 usage or file error.
        """;

    /// <summary>
    ///     Parses the command line.
    /// </summary>
    /// <param name="args">The arguments.</param>
    /// <returns>The options, or <see langword="null"/> when help was requested.</returns>
    /// <exception cref="ArgumentException">Thrown for a usage error.</exception>
    public static ReviewOptions? Parse(IReadOnlyList<string> args)
    {
        var files = new List<string>();
        string? output = null;
        var threshold = DefaultThreshold;
        var allHeteronyms = false;
        var all = false;
        CultureInfo? culture = null;

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "-h" or "--help":
                    return null;
                case "-o" or "--out":
                    output = Value(args, ref i, arg);
                    break;
                case "--threshold":
                    var text = Value(args, ref i, arg);
                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out threshold) || !double.IsFinite(threshold) || threshold is < 0 or > 1)
                    {
                        throw new ArgumentException($"--threshold needs a number from 0 to 1, not '{text}'.");
                    }

                    break;
                case "--all-heteronyms":
                    allHeteronyms = true;
                    break;
                case "--all":
                    all = true;
                    break;
                case "--culture":
                    var name = Value(args, ref i, arg);
                    try
                    {
                        culture = CultureInfo.GetCultureInfo(name);
                    }
                    catch (CultureNotFoundException ex)
                    {
                        throw new ArgumentException($"Unknown culture '{name}' for --culture.", ex);
                    }

                    break;
                default:
                    if (arg.StartsWith('-'))
                    {
                        throw new ArgumentException($"Unsupported option '{arg}'.");
                    }

                    // A comma separates files too, so a script can pass one argument for a list
                    files.AddRange(arg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                    break;
            }
        }

        if (files.Count == 0)
        {
            throw new ArgumentException("At least one text file is required.");
        }

        return new ReviewOptions(files, output, threshold, allHeteronyms, all, culture);
    }

    /// <summary>
    ///     Gets the value after an option.
    /// </summary>
    /// <param name="args">The arguments.</param>
    /// <param name="index">The index of the option; advanced to its value.</param>
    /// <param name="option">The option, for the message.</param>
    /// <returns>The value.</returns>
    private static string Value(IReadOnlyList<string> args, ref int index, string option)
    {
        if (index + 1 >= args.Count)
        {
            throw new ArgumentException($"{option} requires a value.");
        }

        return args[++index];
    }
}
