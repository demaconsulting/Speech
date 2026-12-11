using System.Text;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.ExternalEvaluationSubsystem;

/// <summary>
///     One external set's evaluation of the model under test and the accounting of its conversion.
/// </summary>
/// <param name="Evaluation">The end-to-end evaluation, with the accuracy interval.</param>
/// <param name="Counts">The conversion accounting.</param>
internal sealed record ExternalSetResult(SetEvaluation Evaluation, ConversionCounts Counts);

/// <summary>
///     Everything the external evaluation record reports.
/// </summary>
/// <param name="ImageSha256">The SHA-256 (hex) of the uncompressed image of the evaluated model.</param>
/// <param name="Evaluation">The evaluation settings.</param>
/// <param name="Pins">The pins of the external sources.</param>
/// <param name="Sets">The evaluated sets in the order they are reported.</param>
internal sealed record ExternalEvaluationReport(
    string ImageSha256,
    EvaluationSettings Evaluation,
    ExternalSourcePins Pins,
    IReadOnlyList<ExternalSetResult> Sets);

/// <summary>
///     Renders the external evaluation as a small set of deterministic tab-separated files, and compares such files with a
///     folder, so a committed record can be regenerated and verified.
/// </summary>
/// <remarks>
///     <para>
///     The same conventions as <see cref="EvaluationRecord"/>: integers and basis points only, a fixed column order, LF
///     line endings, no byte order mark, a final newline, no time stamp or host name. The files hold only counts, our own
///     reading ids, set and stratum names and the pins; no sentence, target word or external label is ever written.
///     Stateless and thread-safe.
///     </para>
/// </remarks>
internal static class ExternalEvaluationRecord
{
    /// <summary>The sources and settings file.</summary>
    public const string SourcesFile = "sources.tsv";

    /// <summary>The conversion accounting file.</summary>
    public const string ConversionFile = "conversion.tsv";

    /// <summary>The summary file.</summary>
    public const string SummaryFile = "summary.tsv";

    /// <summary>The per-stratum file.</summary>
    public const string BySourceFile = "by-source.tsv";

    /// <summary>The per-reading file.</summary>
    public const string ByReadingFile = "per-reading.tsv";

    /// <summary>The per-confidence file.</summary>
    public const string ConfidenceFile = "confidence.tsv";

    /// <summary>
    ///     The files of the external evaluation record folder, exactly: what <see cref="Render"/> returns.
    /// </summary>
    public static readonly IReadOnlyList<string> RecordFiles = [SourcesFile, ConversionFile, SummaryFile, BySourceFile, ByReadingFile, ConfidenceFile];

    /// <summary>
    ///     The files an earlier layout of the external record wrote and the current one does not (the seed study, <c>seeds.tsv</c>):
    ///     <see cref="Write"/> deletes them and <see cref="Unexpected"/> reports them.
    /// </summary>
    public static readonly IReadOnlyList<string> ObsoleteFiles = ["seeds.tsv"];

    /// <summary>
    ///     Renders the record files.
    /// </summary>
    /// <param name="report">The evaluation. Must not be null.</param>
    /// <returns>The file contents by file name, in ordinal name order.</returns>
    public static IReadOnlyDictionary<string, string> Render(ExternalEvaluationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var shared = new EvaluationReport(report.ImageSha256, report.Evaluation, report.Sets.Select(static set => set.Evaluation).ToList());
        return new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            [SourcesFile] = RenderSources(report),
            [ConversionFile] = RenderConversion(report),
            [SummaryFile] = RenderSummary(report),
            [BySourceFile] = EvaluationRecord.RenderGroups(shared, "source", static set => set.BySource),
            [ByReadingFile] = EvaluationRecord.RenderGroups(shared, "reading", static set => set.ByReading),
            [ConfidenceFile] = EvaluationRecord.RenderGroups(shared, "confidence", static set => set.ByConfidence),
        };
    }

    /// <summary>
    ///     Writes the record files into a folder, creating it when needed, and deletes the files of an earlier layout
    ///     (<see cref="ObsoleteFiles"/>) that the folder still holds.
    /// </summary>
    /// <param name="report">The evaluation.</param>
    /// <param name="directory">The folder.</param>
    /// <returns>The names of the obsolete files that were deleted, in ordinal order.</returns>
    public static IReadOnlyList<string> Write(ExternalEvaluationReport report, string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        Directory.CreateDirectory(directory);
        foreach (var (name, content) in Render(report))
        {
            File.WriteAllBytes(Path.Combine(directory, name), new UTF8Encoding(false).GetBytes(content));
        }

        return EvaluationRecord.DeleteObsolete(directory, ObsoleteFiles);
    }

    /// <summary>
    ///     Lists what the external record folder holds that is not part of the record: a file of an earlier layout, or any other
    ///     file or folder besides the record files and <see cref="EvaluationRecord.ReadmeFile"/>. The external evaluation cache lives
    ///     outside the repository (or in an ignored folder), so no cache pointer is expected here.
    /// </summary>
    /// <param name="directory">The record folder; a folder that does not exist holds nothing.</param>
    /// <returns>The names of the unexpected files and folders, in ordinal order.</returns>
    public static IReadOnlyList<string> Unexpected(string directory) =>
        EvaluationRecord.UnexpectedEntries(directory, RecordFiles, [EvaluationRecord.ReadmeFile], []);

    /// <summary>
    ///     Compares the record files of a folder with a fresh evaluation.
    /// </summary>
    /// <param name="report">The evaluation.</param>
    /// <param name="directory">The folder.</param>
    /// <returns>The names of the files that are missing or differ, in ordinal order; empty when the record is current.</returns>
    public static IReadOnlyList<string> Compare(ExternalEvaluationReport report, string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        var stale = new List<string>();
        foreach (var (name, content) in Render(report))
        {
            var path = Path.Combine(directory, name);
            if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(new UTF8Encoding(false).GetBytes(content)))
            {
                stale.Add(name);
            }
        }

        return stale;
    }

    /// <summary>
    ///     Renders the sources file: the model image, the settings and the pins.
    /// </summary>
    /// <param name="report">The evaluation.</param>
    /// <returns>The file text.</returns>
    private static string RenderSources(ExternalEvaluationReport report)
    {
        var text = new StringBuilder();
        text.Append("key\tvalue\n");
        EvaluationRecord.Row(text, "image_sha256", report.ImageSha256);
        EvaluationRecord.Row(text, "resamples", report.Evaluation.Resamples);
        EvaluationRecord.Row(text, "confidence_percent", report.Evaluation.ConfidencePercent);
        EvaluationRecord.Row(text, "bootstrap_seed", report.Evaluation.BootstrapSeed);
        foreach (var source in report.Pins.Sources.OrderBy(static s => s.Id, StringComparer.Ordinal))
        {
            EvaluationRecord.Row(text, source.Id + ".repository", source.Repository);
            EvaluationRecord.Row(text, source.Id + ".commit", source.Commit);
            EvaluationRecord.Row(text, source.Id + ".files", source.Files.Count);
            EvaluationRecord.Row(text, source.Id + ".bytes", source.TotalBytes);
            EvaluationRecord.Row(text, source.Id + ".files_sha256", source.FilesSha256);
            EvaluationRecord.Row(text, source.Id + ".license", source.License);
        }

        return text.ToString();
    }

    /// <summary>
    ///     Renders the conversion file: one row per set.
    /// </summary>
    /// <param name="report">The evaluation.</param>
    /// <returns>The file text.</returns>
    private static string RenderConversion(ExternalEvaluationReport report)
    {
        var text = new StringBuilder();
        text.Append("set\trows_read\trows_used");
        foreach (var reason in SkipReasons.All)
        {
            text.Append("\tskipped_").Append(reason.Replace('-', '_'));
        }

        text.Append("\tnon_ascii_rows\toffsets_converted\toffsets_repaired\texact_overlap_with_training\taligned\tsingle_candidate\tcovered\n");
        foreach (var set in report.Sets)
        {
            var cells = new List<object> { set.Evaluation.Set, set.Counts.Read, set.Counts.Used };
            cells.AddRange(SkipReasons.All.Select(reason => (object)set.Counts.Skipped.GetValueOrDefault(reason)));
            cells.AddRange([
                set.Counts.NonAsciiRows,
                set.Counts.OffsetsConverted,
                set.Counts.OffsetsRepaired,
                set.Counts.ExactOverlap,
                set.Evaluation.Aligned,
                set.Evaluation.SingleCandidate,
                set.Evaluation.Covered]);
            EvaluationRecord.Row(text, [.. cells]);
        }

        return text.ToString();
    }

    /// <summary>
    ///     Renders the summary file: one row per set, with the accuracy interval, the baselines and the improvement interval.
    /// </summary>
    /// <param name="report">The evaluation.</param>
    /// <returns>The file text.</returns>
    private static string RenderSummary(ExternalEvaluationReport report)
    {
        var text = new StringBuilder();
        text.Append("set\trows\tcorrect\taccuracy_bp\taccuracy_ci_lower_bp\taccuracy_ci_upper_bp\tupos_baseline_correct\tupos_baseline_bp\tmajority_baseline_correct\tmajority_baseline_bp\tfirst_baseline_correct\tfirst_baseline_bp\tdifference_bp\tci_lower_bp\tci_upper_bp\tci_lower_positive\tclusters\tparity_compared\tparity_mismatched\tparity_suppressed\n");
        foreach (var set in report.Sets.Select(static result => result.Evaluation))
        {
            var accuracy = set.AccuracyInterval ?? new BootstrapInterval(0, 0, 0, 0, false);
            EvaluationRecord.Row(
                text,
                set.Set,
                set.Rows,
                set.Correct,
                HeteronymEvaluator.RoundBasisPoints(set.Correct, set.Rows),
                accuracy.LowerBasisPoints,
                accuracy.UpperBasisPoints,
                set.UposBaselineCorrect,
                HeteronymEvaluator.RoundBasisPoints(set.UposBaselineCorrect, set.Rows),
                set.MajorityBaselineCorrect,
                HeteronymEvaluator.RoundBasisPoints(set.MajorityBaselineCorrect, set.Rows),
                set.FirstBaselineCorrect,
                HeteronymEvaluator.RoundBasisPoints(set.FirstBaselineCorrect, set.Rows),
                set.Interval.DifferenceBasisPoints,
                set.Interval.LowerBasisPoints,
                set.Interval.UpperBasisPoints,
                set.Interval.LowerIsPositive ? "yes" : "no",
                set.Interval.Clusters,
                set.Parity.Compared,
                set.Parity.Mismatched,
                set.Parity.Suppressed);
        }

        return text.ToString();
    }
}
