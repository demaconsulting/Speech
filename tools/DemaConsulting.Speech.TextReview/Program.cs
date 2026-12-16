using System.Diagnostics;
using System.Text;
using DemaConsulting.Speech.Proofreader.Text;

namespace DemaConsulting.Speech.TextReview;

/// <summary>
///     The text review tool: lists the risky rows of the English front end for whole texts.
/// </summary>
internal static class Program
{
    /// <summary>
    ///     Runs the tool.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <returns>0 on success, 2 for a usage or file error.</returns>
    public static int Main(string[] args)
    {
        ReviewOptions? options;
        try
        {
            options = ReviewOptions.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            Console.Error.WriteLine("Run with --help for the usage.");
            return 2;
        }

        if (options is null)
        {
            Console.Out.WriteLine(ReviewOptions.Usage);
            return 0;
        }

        try
        {
            return Run(options);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 2;
        }
    }

    /// <summary>
    ///     Reviews every file and writes the TSV and the summary.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <returns>The exit code.</returns>
    private static int Run(ReviewOptions options)
    {
        var missing = options.Files.FirstOrDefault(path => !File.Exists(path));
        if (missing is not null)
        {
            Console.Error.WriteLine($"error: the file '{missing}' does not exist.");
            return 2;
        }

        if (options.OutputPath is not null)
        {
            var output = Path.GetFullPath(options.OutputPath);
            var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var clash = options.Files.FirstOrDefault(path => string.Equals(Path.GetFullPath(path), output, comparison));
            if (clash is not null)
            {
                Console.Error.WriteLine($"error: the output file '{options.OutputPath}' is the input file '{clash}'.");
                return 2;
            }

            var directory = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        var clock = Stopwatch.StartNew();
        var splitter = new SentenceSplitter();
        var reviewer = new SentenceReviewer(options);
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal)
        {
            [SentenceReviewer.NormalizedKind] = 0,
            [SentenceReviewer.GuessedKind] = 0,
            [SentenceReviewer.HeteronymKind] = 0,
        };
        long sentences = 0;
        long words = 0;

        var utf8 = new UTF8Encoding(false);
        using var writer = options.OutputPath is null
            ? new StreamWriter(Console.OpenStandardOutput(), utf8, 1 << 16)
            : new StreamWriter(options.OutputPath, false, utf8, 1 << 16);
        TsvWriter.WriteHeader(writer);

        foreach (var path in options.Files)
        {
            var text = File.ReadAllText(path);
            var extension = Path.GetExtension(path);
            var isMarkdown = extension.Equals(".md", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".markdown", StringComparison.OrdinalIgnoreCase);
            var plain = isMarkdown ? MarkdownStripper.Strip(text) : text;

            foreach (var sentence in splitter.Split(plain))
            {
                sentences++;
                var found = reviewer.Review(path, sentence, out var wordCount);
                foreach (var row in found)
                {
                    TsvWriter.WriteRow(writer, row);
                    counts[row.Kind] = counts.GetValueOrDefault(row.Kind) + 1;
                }

                words += wordCount;
            }
        }

        writer.Flush();
        Console.Error.WriteLine($"TextReview: {options.Files.Count} file(s), {sentences} sentences, {words} words, {clock.Elapsed.TotalSeconds:0.0} s");
        foreach (var (kind, count) in counts)
        {
            Console.Error.WriteLine($"  {kind,-22} {count}");
        }

        return 0;
    }
}
