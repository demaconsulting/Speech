using System.Globalization;
using System.Text;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.Fakes;

/// <summary>
///     Builds a small training corpus with several headword groups in a temporary directory, so isolation, determinism and
///     ordering of the per-headword trainer can be tested on rows an editor can change one headword at a time.
/// </summary>
/// <remarks>
///     <para>
///     The inventory has four lemmas in four groups of three kinds: <c>lead</c> (verb and noun), <c>record</c> (verb and
///     noun), the two lemmas <c>wind</c> and <c>wound</c>, which share the form <c>wound</c> and so form one group
///     (<c>wind.verb</c>, <c>wind.noun</c>, <c>wound.noun</c>), and <c>bass</c> (a lemma with no training row). The roles
///     <c>verb</c> and <c>noun</c> are shared by several lemmas, so a prior can be fitted for them.
///     </para>
///     <para>
///     The training rows follow clear phrase patterns (<c>will lead the team</c> is the verb, <c>the lead pipe</c> is the noun).
///     The corpus loader reads exactly four files, and so does this fixture: <c>train.tsv</c>, <c>dev.tsv</c>, <c>readings.tsv</c>
///     and <c>forms.tsv</c>. The train rows are kept as cells so a test can edit them and save again. The folder is deleted on
///     disposal.
///     </para>
/// </remarks>
internal sealed class GroupedCorpusFixture : IDisposable
{
    /// <summary>The UTF-8 encoding without byte order mark used for every file the fixture writes.</summary>
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>The header of the labeled data files.</summary>
    private static readonly string[] DataHeader = ["id", "lemma", "reading_id", "sentence", "start", "end", "source", "license", "split"];

    /// <summary>The objects of the verb patterns.</summary>
    private static readonly string[] VerbObjects = ["team", "group", "class", "march", "parade", "tour", "hike", "project"];

    /// <summary>The things of the noun patterns.</summary>
    private static readonly string[] NounThings = ["pipe", "roof", "weight", "paint", "plate", "box", "ball", "sheet"];

    /// <summary>
    ///     Creates the fixture and writes its four files.
    /// </summary>
    public GroupedCorpusFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "texten-grouped-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);

        // The inventory: wind and wound are one group because they share the form wound.
        WriteTable("readings.tsv", ["reading_id", "lemma", "pos_hint", "description", "status"], [
            ["bass.fish", "bass", "NOUN", "The fish.", "active"],
            ["bass.music", "bass", "NOUN", "The low sound.", "active"],
            ["lead.noun", "lead", "NOUN", "The metal.", "active"],
            ["lead.verb", "lead", "VERB", "To guide.", "active"],
            ["record.noun", "record", "NOUN", "A written account.", "active"],
            ["record.verb", "record", "VERB", "To write down.", "active"],
            ["wind.noun", "wind", "NOUN", "Moving air.", "active"],
            ["wind.verb", "wind", "VERB", "To coil.", "active"],
            ["wound.noun", "wound", "NOUN", "An injury.", "active"],
        ]);
        WriteTable("forms.tsv", ["form", "reading_id", "kind"], [
            ["bass", "bass.fish", "base"],
            ["bass", "bass.music", "base"],
            ["lead", "lead.verb", "base"],
            ["lead", "lead.noun", "base"],
            ["record", "record.verb", "base"],
            ["record", "record.noun", "base"],
            ["wind", "wind.verb", "base"],
            ["wind", "wind.noun", "base"],
            ["wound", "wind.verb", "inflection"],
            ["wound", "wound.noun", "base"],
        ]);

        // Training rows: each reading has 16 rows of two patterns over eight fillers.
        foreach (var lemma in new[] { "lead", "record", "wind" })
        {
            AddPatterns(lemma, lemma + ".verb", lemma + ".noun");
        }

        AddWoundRows();
        Save();
    }

    /// <summary>Gets the data root: a folder with the four files.</summary>
    public string Root { get; }

    /// <summary>Gets the training rows as cells, in file order; edit them and call <see cref="Save"/>.</summary>
    public List<string[]> TrainRows { get; } = [];

    /// <summary>Gets the development rows as cells, in file order.</summary>
    public List<string[]> DevRows { get; } = [];

    /// <summary>
    ///     Renders a labeled row as cells, with the offsets computed from the target word.
    /// </summary>
    /// <param name="id">The row id.</param>
    /// <param name="readingId">The reading id.</param>
    /// <param name="sentence">The sentence, which must contain the word.</param>
    /// <param name="word">The target word.</param>
    /// <param name="source">The source column.</param>
    /// <param name="split">The split column.</param>
    /// <returns>The cells.</returns>
    public static string[] Row(string id, string readingId, string sentence, string word, string source = "synthetic", string split = "train")
    {
        var start = sentence.IndexOf(word, StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidOperationException($"'{word}' is not in '{sentence}'.");
        }

        var license = source.StartsWith("harvest-", StringComparison.Ordinal) ? "CC-BY-3.0-US" : "CC0-1.0";
        return [id, readingId.Split('.')[0], readingId, sentence, start.ToString(CultureInfo.InvariantCulture), (start + word.Length).ToString(CultureInfo.InvariantCulture), source, license, split];
    }

    /// <summary>
    ///     Writes the training and development files from the row lists.
    /// </summary>
    public void Save()
    {
        WriteTable("train.tsv", DataHeader, TrainRows);
        WriteTable("dev.tsv", DataHeader, DevRows);
    }

    /// <summary>
    ///     Writes the training file with its rows in the reverse order.
    /// </summary>
    public void SaveTrainReversed() => WriteTable("train.tsv", DataHeader, Enumerable.Reverse(TrainRows));

    /// <summary>Gets the folder for scratch output, a sibling of <see cref="Root"/> (the data folder), so entirely outside the repository.</summary>
    public string ScratchDirectory => Root + "-scratch";

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(ScratchDirectory))
        {
            Directory.Delete(ScratchDirectory, true);
        }

        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, true);
        }
    }

    /// <summary>
    ///     Adds the verb and noun rows of a lemma, and a few development rows of other fillers.
    /// </summary>
    /// <param name="lemma">The lemma, which is also the target word.</param>
    /// <param name="verb">The verb reading id.</param>
    /// <param name="noun">The noun reading id.</param>
    private void AddPatterns(string lemma, string verb, string noun)
    {
        for (var i = 0; i < VerbObjects.Length; i++)
        {
            TrainRows.Add(Row($"{lemma}-v{i:00}a", verb, $"They will {lemma} the {VerbObjects[i]} today.", lemma));
            TrainRows.Add(Row($"{lemma}-v{i:00}b", verb, $"Please {lemma} the {VerbObjects[i]} now.", lemma));
            TrainRows.Add(Row($"{lemma}-n{i:00}a", noun, $"The {lemma} {NounThings[i]} was very heavy.", lemma));
            TrainRows.Add(Row($"{lemma}-n{i:00}b", noun, $"A {lemma} {NounThings[i]} fell down.", lemma));
        }

        for (var i = 0; i < 3; i++)
        {
            DevRows.Add(Row($"dev-{lemma}-v{i}", verb, $"We {lemma} the {VerbObjects[i]} again.", lemma, "harvest-masc", "dev"));
            DevRows.Add(Row($"dev-{lemma}-n{i}", noun, $"That {lemma} {NounThings[i]} is old.", lemma, "harvest-masc", "dev"));
        }
    }

    /// <summary>
    ///     Adds the rows of the form <c>wound</c>: the past of <c>wind</c> and the injury, the two readings the form has.
    /// </summary>
    private void AddWoundRows()
    {
        for (var i = 0; i < VerbObjects.Length; i++)
        {
            TrainRows.Add(Row($"wound-v{i:00}a", "wind.verb", $"They wound the {VerbObjects[i]} yesterday.", "wound"));
            TrainRows.Add(Row($"wound-v{i:00}b", "wind.verb", $"We wound the {VerbObjects[i]} before.", "wound"));
            TrainRows.Add(Row($"wound-n{i:00}a", "wound.noun", $"The wound {NounThings[i]} was very heavy.", "wound"));
            TrainRows.Add(Row($"wound-n{i:00}b", "wound.noun", $"A wound {NounThings[i]} fell down.", "wound"));
        }

        DevRows.Add(Row("dev-wound-v0", "wind.verb", "We wound the team again.", "wound", "harvest-masc", "dev"));
        DevRows.Add(Row("dev-wound-n0", "wound.noun", "That wound pipe is old.", "wound", "harvest-masc", "dev"));
    }

    /// <summary>
    ///     Writes a table from a header and rows.
    /// </summary>
    /// <param name="name">The file name in the root.</param>
    /// <param name="header">The header cells.</param>
    /// <param name="rows">The rows.</param>
    private void WriteTable(string name, string[] header, IEnumerable<string[]> rows) =>
        File.WriteAllText(Path.Combine(Root, name), string.Join('\n', new[] { header }.Concat(rows).Select(cells => string.Join('\t', cells))) + "\n", Utf8);
}
