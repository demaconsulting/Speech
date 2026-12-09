using System.Text.RegularExpressions;
using DemaConsulting.Speech.Phonemes.En.RenderingSubsystem;
using DemaConsulting.Speech.Phonemes.En.Tools.PhonemizerSubsystem;

namespace DemaConsulting.Speech.Phonemes.En.Tests;

/// <summary>
///     The listening findings archive (<c>data/listening/</c>): the replay of every archived finding through the real
///     English front end, and the structure of the archive itself.
/// </summary>
/// <remarks>
///     Every flagged pronunciation problem of a listening round is archived as an issue record (never the source
///     sentence) with its generalized class. Each record carries a short, self-authored example sentence and the
///     phonemes that the flagged span must render to; the theory below runs the example through the real
///     <c>EnglishTextAnalyzer</c>, the phonemizer and the renderer of the finding's model and compares the span, so a
///     rule change that re-introduces a finding fails by naming the finding and its class. The expectations are
///     written by hand from what the listener wanted and are never regenerated: a wrong output is fixed in the code,
///     never in the archive. A known miss (disposition <c>residual</c>) pins the current wrong output and carries the
///     correct target beside it, and fails in both directions: when the output changes and when it becomes right.
/// </remarks>
public sealed partial class SpeechPhonemesEnTests
{
    /// <summary>The columns of <c>findings.tsv</c>, in order.</summary>
    private static readonly string[] FindingColumns =
    [
        "id", "batch", "export_date", "provenance", "export_ref", "model", "settings", "span", "listener_category",
        "actual_category", "problem", "context", "phonemes_then", "phonemes_expected", "disposition", "resolution",
        "commit", "pinned_by", "class_id", "replay_model", "replay_sentence", "replay_phonemes", "replay_correct", "note"
    ];

    /// <summary>The columns of <c>classes.tsv</c>, in order.</summary>
    private static readonly string[] ClassColumns =
        ["class_id", "name", "component", "larger_issue", "rule_adopted", "counter_examples", "limits"];

    /// <summary>
    ///     The batches that are archived so far, by pull request number, with the number of findings of each. A batch is
    ///     added here in the same change that adds its rows, so a half-entered batch cannot pass.
    /// </summary>
    private static readonly Dictionary<int, int> ArchivedBatches = new() { [99] = 15, [100] = 13, [103] = 17, [106] = 25, [113] = 4, [115] = 25, [117] = 1, [118] = 3, [122] = 18 };

    /// <summary>
    ///     The planned size of a batch that is entered in several commits whose findings are not entered in id order (the ids
    ///     are allocated to the items of the batch plan): until the batch is complete its ids need not be contiguous, but
    ///     they must stay within one to the planned size. A batch that is not listed here must hold exactly the ids one to
    ///     its count, and so must a complete batch.
    /// </summary>
    private static readonly Dictionary<int, int> PlannedBatchSizes = new() { [122] = 19 };

    /// <summary>The four batches whose findings make up the complete archive of the first listening rounds.</summary>
    private static readonly int[] FirstRounds = [99, 100, 103, 106];

    /// <summary>The proofreader categories a listener (and the triage) can name.</summary>
    private static readonly string[] Categories =
        ["wrong-heteronym", "mispronounced-word", "normalization", "missing-or-extra-word", "prosody-or-pause", "voice-glitch", "other"];

    /// <summary>The dispositions of a finding.</summary>
    private static readonly string[] Dispositions = ["fixed", "owner-decision", "voice", "declined", "residual", "control"];

    /// <summary>The components that own a generalized class.</summary>
    private static readonly string[] Components =
    [
        "Text.En normalization", "Text.En heteronym", "Phonemes.En lexicon", "Phonemes.En morphology",
        "Phonemes.En phonemizer", "Phonemes.En renderer", "model chunking", "voice"
    ];

    /// <summary>The models of the archive, as the proofreader names them in an export.</summary>
    private static readonly string[] Models = ["kokoro-onnx-v1_0-en", "piper-onnx-libritts-r-en-us-medium"];

    /// <summary>The marks that may stand right before a span in a rendering: an opening mark or a dash.</summary>
    private const string MarksBeforeSpan = " “‘([—";

    /// <summary>The marks that may stand right after a span in a rendering: a clause mark, a closing mark or a dash.</summary>
    private const string MarksAfterSpan = " .,;:!?…”’)]—";

    /// <summary>The longest replay sentence: a guard against a pasted source sentence.</summary>
    private const int MaxReplaySentenceLength = 120;

    /// <summary>The Kokoro renderer, configured as the Kokoro model package configures it.</summary>
    private static readonly MisakiRenderer KokoroReplayRenderer = new(MisakiProfile.Us, useWeakForms: true);

    /// <summary>The Piper renderer, configured as the Piper model package configures it.</summary>
    private static readonly EspeakIpaRenderer PiperReplayRenderer = new(EspeakIpaProfile.EnUs);

    /// <summary>One row of <c>classes.tsv</c>.</summary>
    /// <param name="Fields">The fields by column name.</param>
    private sealed record ListeningClass(IReadOnlyDictionary<string, string> Fields)
    {
        /// <summary>Gets a field.</summary>
        /// <param name="column">The column name.</param>
        /// <returns>The value.</returns>
        public string this[string column] => Fields[column];
    }

    /// <summary>One row of <c>findings.tsv</c>.</summary>
    /// <param name="Fields">The fields by column name.</param>
    private sealed record ListeningFinding(IReadOnlyDictionary<string, string> Fields)
    {
        /// <summary>Gets a field.</summary>
        /// <param name="column">The column name.</param>
        /// <returns>The value.</returns>
        public string this[string column] => Fields[column];
    }

    /// <summary>Gets the finding ids that have a replay as theory data: every finding whose replay model is not <c>none</c>.</summary>
    /// <returns>One theory case per finding id, so that the id is in the display name of the test.</returns>
    public static TheoryData<string> ReplayIds()
    {
        var ids = new TheoryData<string>();
        foreach (var finding in ReadFindings().Where(f => f["replay_model"] != "none"))
        {
            ids.Add(finding["id"]);
        }

        return ids;
    }

    /// <summary>
    ///     Proves that the example of an archived finding still renders the flagged span to the recorded phonemes. The
    ///     example runs through the real text analysis and phonemizer and the renderer of the finding's model; a fixed
    ///     finding that no longer matches is re-introduced, and a known miss must keep its current wrong output.
    /// </summary>
    /// <param name="id">The finding id.</param>
    [Theory]
    [MemberData(nameof(ReplayIds))]
    public void SpeechPhonemesEn_ListeningFindings_ReplayedExample_KeepsTheExpectedPhonemes(string id)
    {
        // Arrange: the finding, its class and the rendering of its example for its model
        var finding = ReadFindings().Single(f => f["id"] == id);
        var listeningClass = ReadClasses().Single(c => c["class_id"] == finding["class_id"]);
        var rendered = RenderForModel(finding["replay_model"], finding["replay_sentence"]);
        var who = $"Finding {id} ({listeningClass["class_id"]}: {listeningClass["name"]})";
        var example = $"example \"{finding["replay_sentence"]}\", span \"{finding["span"]}\"";
        var output = $"\"{rendered}\"";

        // Act: compare the flagged span (and, for a known miss, the correct target)
        var matchesRecorded = ContainsSpan(rendered, finding["replay_phonemes"]);
        var matchesCorrect = finding["replay_correct"].Length > 0 && ContainsSpan(rendered, finding["replay_correct"]);

        // Assert
        if (finding["disposition"] == "residual")
        {
            Assert.False(matchesCorrect, $"{who} is now correct: change its disposition to fixed and move replay_correct into replay_phonemes. The {example} renders {output}.");
            Assert.True(matchesRecorded, $"{who}: the known miss changed. The {example} was pinned at {finding["replay_phonemes"]} but renders {output}.");
            return;
        }

        var rule = $"Rule adopted: {listeningClass["rule_adopted"]} Counter-examples that must not change: {listeningClass["counter_examples"]}";
        Assert.True(matchesRecorded, $"{who} is re-introduced: {example} expected {finding["replay_phonemes"]} in {output}. {rule}");
    }

    /// <summary>
    ///     Proves that the archive is well formed: both files have their columns and no stray characters, every finding
    ///     has a unique id, a class that exists, a vocabulary value in each coded column and a replay that is complete
    ///     exactly where it is required, every pinning row that a finding names exists, and no example is a sentence of
    ///     a corpus that holds source text.
    /// </summary>
    [Fact]
    public void SpeechPhonemesEn_ListeningFindings_Archive_IsWellFormed()
    {
        // Arrange: the raw text of both files, then the parsed rows
        var findingsText = File.ReadAllBytes(TestFile(Path.Combine("listening", "findings.tsv")));
        var classesText = File.ReadAllBytes(TestFile(Path.Combine("listening", "classes.tsv")));
        var findings = ReadFindings();
        var classes = ReadClasses();
        var overlayIds = ReadColumn(TestFile("regression.tsv"), 0);
        var goldenIds = ReadColumn(TestFile("kokoro-pipeline-golden.tsv"), 0);
        var corpusSentences = ReadColumn(TestFile("regression.tsv"), 3).Concat(ReadColumn(TestFile("kokoro-pipeline-golden.tsv"), 1)).ToHashSet(StringComparer.Ordinal);
        var classIds = classes.Select(c => c["class_id"]).ToList();

        // Act: collect every violation, so that one run reports them all
        var problems = new List<string>();
        problems.AddRange(CheckText(findingsText, "findings.tsv"));
        problems.AddRange(CheckText(classesText, "classes.tsv"));
        problems.AddRange(CheckClasses(classes, findings));
        problems.AddRange(CheckBatches(findings));
        foreach (var finding in findings)
        {
            problems.AddRange(CheckFinding(finding, classIds, overlayIds, goldenIds, corpusSentences));
        }

        // Assert
        Assert.Equal(ArchivedBatches.Values.Sum(), findings.Count);
        Assert.Empty(problems);
    }

    /// <summary>Checks that a file has no carriage return, no byte order mark and ends with a line feed.</summary>
    /// <param name="bytes">The raw bytes of the file (a decoding reader would drop a byte order mark).</param>
    /// <param name="name">The file name for the messages.</param>
    /// <returns>The problems found.</returns>
    private static List<string> CheckText(byte[] bytes, string name)
    {
        var problems = new List<string>();
        if (bytes.Contains((byte)'\r'))
        {
            problems.Add($"{name}: contains a carriage return (LF line ends only)");
        }

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            problems.Add($"{name}: starts with a byte order mark");
        }

        if (bytes.Length == 0 || bytes[^1] != (byte)'\n')
        {
            problems.Add($"{name}: does not end with a line feed");
        }

        return problems;
    }

    /// <summary>
    ///     Checks that an export date follows the provenance rule: exactly <c>YYYY-MM-DD</c> for an exported row and for a
    ///     probe row (the day of the owner's listening), and <c>&lt;=YYYY-MM-DD</c> for a reconstructed row.
    /// </summary>
    /// <param name="exportDate">The <c>export_date</c> value.</param>
    /// <param name="provenance">The <c>provenance</c> value.</param>
    /// <returns><see langword="true"/> when the date is valid for the provenance.</returns>
    private static bool IsValidExportDate(string exportDate, string provenance)
    {
        var date = provenance switch
        {
            "export" or "probe" => exportDate,
            "reconstructed" when exportDate.StartsWith("<=", StringComparison.Ordinal) => exportDate[2..],
            _ => null,
        };
        return date is not null
            && Regex.IsMatch(date, @"^\d{4}-\d{2}-\d{2}$", RegexOptions.None, TimeSpan.FromSeconds(1))
            && DateOnly.TryParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _);
    }

    /// <summary>Validates that the text check sees a byte order mark, a carriage return and a missing final line feed.</summary>
    [Fact]
    public void SpeechPhonemesEn_ListeningFindings_CheckText_RawBytesWithBomCrOrNoFinalLf_ReportsProblems()
    {
        // Arrange: the same table text, clean and then damaged in each of the three ways
        var clean = "a\tb\n1\t2\n"u8.ToArray();
        byte[] bom = [0xEF, 0xBB, 0xBF, .. clean];

        // Act / Assert: a clean file passes; the BOM is seen on the raw bytes (a text reader would have dropped it)
        Assert.Empty(CheckText(clean, "t.tsv"));
        Assert.Contains(CheckText(bom, "t.tsv"), p => p.Contains("byte order mark", StringComparison.Ordinal));
        Assert.Contains(CheckText("a\r\n"u8.ToArray(), "t.tsv"), p => p.Contains("carriage return", StringComparison.Ordinal));
        Assert.Contains(CheckText("a\tb"u8.ToArray(), "t.tsv"), p => p.Contains("line feed", StringComparison.Ordinal));
    }

    /// <summary>Validates that the export date check ties the form of the date to the provenance.</summary>
    [Fact]
    public void SpeechPhonemesEn_ListeningFindings_IsValidExportDate_FormAgainstProvenance_Enforced()
    {
        // Act / Assert: the valid pairs
        Assert.True(IsValidExportDate("2026-12-05", "export"));
        Assert.True(IsValidExportDate("2026-12-07", "probe"));
        Assert.True(IsValidExportDate("<=2026-12-03", "reconstructed"));

        // Act / Assert: the mismatches and malformed values
        Assert.False(IsValidExportDate("<=2026-12-05", "export"));
        Assert.False(IsValidExportDate("<=2026-12-07", "probe"));
        Assert.False(IsValidExportDate("2026-12-03", "reconstructed"));
        Assert.False(IsValidExportDate("<=2026:12- 03", "reconstructed"));
        Assert.False(IsValidExportDate("2026-12-05", "unknown"));

        // Act / Assert: impossible calendar dates fail for each provenance
        Assert.False(IsValidExportDate("2026-02-31", "export"));
        Assert.False(IsValidExportDate("<=2026-99-99", "reconstructed"));
    }

    /// <summary>Checks the class table: ids, required fields, components, and the use of the classes by the findings.</summary>
    /// <param name="classes">The classes.</param>
    /// <param name="findings">The findings.</param>
    /// <returns>The problems found.</returns>
    private static List<string> CheckClasses(IReadOnlyList<ListeningClass> classes, IReadOnlyList<ListeningFinding> findings)
    {
        var problems = new List<string>();
        var ids = classes.Select(c => c["class_id"]).ToList();
        if (ids.Count != ids.Distinct(StringComparer.Ordinal).Count())
        {
            problems.Add("classes.tsv: a class id occurs twice");
        }

        foreach (var c in classes)
        {
            var id = c["class_id"];
            if (!Regex.IsMatch(id, "^[a-z][a-z0-9]*(-[a-z0-9]+)*$", RegexOptions.None, TimeSpan.FromSeconds(1)))
            {
                problems.Add($"class {id}: the id is not a kebab-case slug");
            }

            problems.AddRange(ClassColumns.Where(column => c[column].Length == 0).Select(column => $"class {id}: {column} is empty"));
            problems.AddRange(c["component"].Split(';').Where(part => !Components.Contains(part)).Select(part => $"class {id}: unknown component '{part}'"));
        }

        // Every class of the complete first rounds is the class of at least one finding; a half-entered archive cannot say that yet
        var used = findings.Select(f => f["class_id"]).ToHashSet(StringComparer.Ordinal);
        if (FirstRounds.All(ArchivedBatches.ContainsKey))
        {
            problems.AddRange(ids.Where(id => !used.Contains(id)).Select(id => $"class {id}: no finding uses it"));
        }

        return problems;
    }

    /// <summary>Checks that every archived batch has exactly its recorded findings, numbered one to n in order (within the planned size for a batch that is not complete yet).</summary>
    /// <param name="findings">The findings.</param>
    /// <returns>The problems found.</returns>
    private static List<string> CheckBatches(IReadOnlyList<ListeningFinding> findings)
    {
        var problems = new List<string>();
        var ids = findings.Select(f => f["id"]).ToList();
        if (ids.Count != ids.Distinct(StringComparer.Ordinal).Count())
        {
            problems.Add("findings.tsv: a finding id occurs twice");
        }

        if (!ids.SequenceEqual(ids.Order(StringComparer.Ordinal)))
        {
            problems.Add("findings.tsv: the ids are not in order (pull request, then export order)");
        }

        foreach (var (batch, count) in ArchivedBatches)
        {
            var highest = PlannedBatchSizes.GetValueOrDefault(batch, count);
            var allowed = Enumerable.Range(1, highest).Select(n => $"L{batch:000}-{n:00}").ToHashSet(StringComparer.Ordinal);
            var actual = ids.Where(id => id.StartsWith($"L{batch:000}-", StringComparison.Ordinal)).ToList();
            if (actual.Count != count || !actual.All(allowed.Contains))
            {
                problems.Add($"batch {batch}: expected {count} ids within L{batch:000}-01 to L{batch:000}-{highest:00}, found {actual.Count} ids");
            }
        }

        problems.AddRange(findings
            .Where(f => !ArchivedBatches.ContainsKey(int.Parse(f["batch"], System.Globalization.CultureInfo.InvariantCulture)))
            .Select(f => $"{f["id"]}: its batch is not in the archived batches of this test"));
        return problems;
    }

    /// <summary>Checks one finding: its fields, vocabularies, class, pins and replay.</summary>
    /// <param name="f">The finding.</param>
    /// <param name="classIds">The ids of the classes.</param>
    /// <param name="overlayIds">The ids of the regression overlay.</param>
    /// <param name="goldenIds">The ids of the Kokoro pipeline golden.</param>
    /// <param name="corpusSentences">The sentences of the corpora that hold source text.</param>
    /// <returns>The problems found.</returns>
    private static List<string> CheckFinding(
        ListeningFinding f,
        IReadOnlyList<string> classIds,
        IReadOnlySet<string> overlayIds,
        IReadOnlySet<string> goldenIds,
        IReadOnlySet<string> corpusSentences)
    {
        var id = f["id"];
        var problems = new List<string>();
        var replayColumns = new[] { "replay_sentence", "replay_phonemes", "replay_correct" };

        void Require(bool condition, string message)
        {
            if (!condition)
            {
                problems.Add($"{id}: {message}");
            }
        }

        // Identity, provenance and the coded columns
        Require(Regex.IsMatch(id, @"^L\d{3}-\d{2}$", RegexOptions.None, TimeSpan.FromSeconds(1)), "the id is not L{pull request}-{number}");
        Require(id.StartsWith($"L{int.Parse(f["batch"], System.Globalization.CultureInfo.InvariantCulture):000}-", StringComparison.Ordinal), "the id does not name the batch");
        Require(IsValidExportDate(f["export_date"], f["provenance"]), "export_date does not fit the provenance (YYYY-MM-DD for export and probe, <=YYYY-MM-DD for reconstructed)");
        Require(f["provenance"] is "export" or "reconstructed" or "probe", "provenance is not export, reconstructed or probe");
        Require(Models.Contains(f["model"]), "unknown model");
        Require(Categories.Contains(f["listener_category"]) && Categories.Contains(f["actual_category"]), "unknown category");
        Require(Dispositions.Contains(f["disposition"]), "unknown disposition");
        Require(classIds.Contains(f["class_id"]), $"class {f["class_id"]} does not exist");
        foreach (var column in FindingColumns.Except(replayColumns))
        {
            Require(f[column].Length > 0, $"{column} is empty (use - where there is nothing to say)");
        }

        // The fix: a commit and a pin where the disposition says something was changed
        var commits = f["commit"].Split(';');
        Require(commits.All(c => c == "-" || Regex.IsMatch(c, "^[0-9a-f]{8}$", RegexOptions.None, TimeSpan.FromSeconds(1))), "commit is not - or 8-character hashes separated by semicolons");
        var changed = f["disposition"] is "fixed" or "owner-decision";
        Require(!changed || f["commit"] != "-", "a fixed finding names its commit");
        var pins = f["pinned_by"].Split(';');
        Require(!changed || pins.Any(p => p != "none"), "a fixed finding names what pins it");
        foreach (var pin in pins)
        {
            var (kind, value) = SplitPin(pin);
            Require(kind is "golden" or "overlay" or "test" or "data" or "none", $"unknown pin '{pin}'");
            Require(kind != "golden" || goldenIds.Contains(value), $"golden row {value} does not exist");
            Require(kind != "overlay" || overlayIds.Contains(value), $"overlay row {value} does not exist");
            Require(kind is not ("test" or "data") || value.Length > 0, $"pin '{pin}' has no name");
        }

        // The replay: complete exactly where it applies, short, and not a sentence of a corpus that holds source text
        var replayModel = f["replay_model"];
        Require(replayModel is "kokoro" or "piper" or "none", "replay_model is not kokoro, piper or none");
        if (replayModel == "none")
        {
            Require(replayColumns.All(c => f[c].Length == 0), "a finding without a replay has empty replay fields");
        }
        else
        {
            Require(f["replay_sentence"].Length > 0 && f["replay_phonemes"].Length > 0, "a finding with a replay model needs a replay sentence and replay phonemes");
            Require(f["replay_sentence"].Length <= MaxReplaySentenceLength, $"the replay sentence is longer than {MaxReplaySentenceLength} characters (examples are short and self-authored)");
            Require(!corpusSentences.Contains(f["replay_sentence"]), "the replay sentence is a sentence of the overlay or the pipeline golden (examples are never source sentences)");
            Require(f["model"].StartsWith(replayModel, StringComparison.Ordinal), "replay_model does not match the model of the finding");
            Require(!f["replay_phonemes"].Contains('\t') && !f["replay_sentence"].Contains('\t'), "a tab in a replay field");
        }

        Require((f["replay_correct"].Length > 0) == (f["disposition"] == "residual"), "replay_correct is filled exactly for a residual finding");
        return problems;
    }

    /// <summary>Splits a pin token at its first colon.</summary>
    /// <param name="pin">The token, such as <c>golden:j01</c> or <c>none</c>.</param>
    /// <returns>The kind and the value (empty for <c>none</c>).</returns>
    private static (string Kind, string Value) SplitPin(string pin)
    {
        var colon = pin.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? (pin, string.Empty) : (pin[..colon], pin[(colon + 1)..]);
    }

    /// <summary>
    ///     Renders an example sentence the way the model package of a model does: the real text analysis and phonemizer,
    ///     then the renderer of the model (without the capability profile, which only joins and splits segments).
    /// </summary>
    /// <param name="model">The replay model, <c>kokoro</c> or <c>piper</c>.</param>
    /// <param name="sentence">The sentence.</param>
    /// <returns>The phoneme string.</returns>
    private static string RenderForModel(string model, string sentence)
    {
        var phonemized = GoldenCorpus.RunEndToEnd(sentence);
        return model switch
        {
            "kokoro" => KokoroReplayRenderer.Render(phonemized),
            "piper" => PiperReplayRenderer.Render(phonemized),
            _ => throw new InvalidOperationException($"Unknown replay model '{model}'.")
        };
    }

    /// <summary>
    ///     Finds a span of phonemes in a rendering as a whole run: it must start the text or follow a space or an
    ///     opening mark, and end the text or precede a space, a clause or closing mark or a dash, so that a short span
    ///     is not found inside a longer one.
    /// </summary>
    /// <param name="rendered">The rendered phoneme string.</param>
    /// <param name="span">The expected span.</param>
    /// <returns><see langword="true"/> when the span occurs as a whole run.</returns>
    private static bool ContainsSpan(string rendered, string span)
    {
        var from = 0;
        while (span.Length > 0)
        {
            var index = rendered.IndexOf(span, from, StringComparison.Ordinal);
            if (index < 0)
            {
                return false;
            }

            var end = index + span.Length;
            if ((index == 0 || MarksBeforeSpan.Contains(rendered[index - 1])) && (end == rendered.Length || MarksAfterSpan.Contains(rendered[end])))
            {
                return true;
            }

            from = index + 1;
        }

        return false;
    }

    /// <summary>Reads the findings of the archive.</summary>
    /// <returns>The findings in file order.</returns>
    private static List<ListeningFinding> ReadFindings() =>
        [.. ReadTable(TestFile(Path.Combine("listening", "findings.tsv")), FindingColumns).Select(row => new ListeningFinding(row))];

    /// <summary>Reads the classes of the archive.</summary>
    /// <returns>The classes in file order.</returns>
    private static List<ListeningClass> ReadClasses() =>
        [.. ReadTable(TestFile(Path.Combine("listening", "classes.tsv")), ClassColumns).Select(row => new ListeningClass(row))];

    /// <summary>
    ///     Reads a tab-separated table whose header must equal the expected columns; every row must have exactly that
    ///     many fields.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="columns">The expected columns.</param>
    /// <returns>One dictionary per row.</returns>
    /// <exception cref="InvalidDataException">Thrown when the header or the width of a row is wrong.</exception>
    private static List<Dictionary<string, string>> ReadTable(string path, string[] columns)
    {
        var lines = File.ReadAllLines(path);
        if (lines.Length == 0 || !lines[0].Split('\t').SequenceEqual(columns))
        {
            throw new InvalidDataException($"{Path.GetFileName(path)}: the header is not {string.Join(", ", columns)}");
        }

        var rows = new List<Dictionary<string, string>>();
        foreach (var (line, number) in lines.Skip(1).Select((line, index) => (line, index + 2)).Where(t => t.line.Length > 0))
        {
            var fields = line.Split('\t');
            if (fields.Length != columns.Length)
            {
                throw new InvalidDataException($"{Path.GetFileName(path)} line {number}: {fields.Length} fields instead of {columns.Length}");
            }

            rows.Add(columns.Zip(fields).ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.Ordinal));
        }

        return rows;
    }

    /// <summary>Reads one column of a tab-separated file with a header.</summary>
    /// <param name="path">The file.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The values without the header.</returns>
    private static HashSet<string> ReadColumn(string path, int column) =>
        [.. File.ReadLines(path).Skip(1).Where(line => line.Length > 0).Select(line => line.Split('\t')[column])];
}
