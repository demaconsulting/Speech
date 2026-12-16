using System.Globalization;
using System.Text;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.HeteronymSubsystem;

/// <summary>
///     Proves, on the shipped model and every training and development row of the repository's <c>data/text-en</c> folder,
///     that the classifier's indexed scoring gives exactly the integer scores of the plain definition of the model: a binary
///     search over each group's sorted keys and over each role's sorted prior keys. No holdout or generalization row is read.
/// </summary>
public sealed class HeteronymScoringReferenceTests
{
    /// <summary>The name under which the heteronym model is embedded in the package.</summary>
    private const string ModelResourceName = "DemaConsulting.Speech.Text.En.Resources.heteronyms.bin";

    /// <summary>The number of columns of a labeled row file.</summary>
    private const int ColumnCount = 9;

    /// <summary>
    ///     Proves <see cref="HeteronymClassifier.ScoreModel(ReadOnlySpan{int}, ReadOnlySpan{uint}, int, Span{int})"/> equals the
    ///     reference scorer for every candidate of every aligned, ambiguous training and development row, and that the decision
    ///     and the explanation of the classifier that uses it agree with those scores.
    /// </summary>
    [Fact]
    public void HeteronymClassifier_ScoreModel_TrainAndDevRows_EqualsTheReferenceScorer()
    {
        // Arrange: the shipped model and inventory, and the committed rows
        var root = FindRepositoryRoot();
        var inventory = ReadingInventory.Default;
        using var stream = typeof(HeteronymModel).Assembly.GetManifestResourceStream(ModelResourceName);
        Assert.NotNull(stream);
        var model = HeteronymModel.Load(stream);
        var classifier = new HeteronymClassifier(inventory, model);
        var groupStart = new int[model.GroupCount + 1];
        for (var group = 0; group < model.GroupCount; group++)
        {
            groupStart[group + 1] = groupStart[group] + model.GroupKeys(group).Length;
        }

        var rows = new[] { "train.tsv", "dev.tsv" }
            .SelectMany(name => ReadRows(Path.Combine(root, "data", "text-en", name)))
            .ToArray();

        // Act: score every aligned, ambiguous row both ways
        var scored = 0;
        var different = 0;
        var nonZero = 0;
        foreach (var row in rows)
        {
            if (!Prepare(inventory, row, out var context, out var target, out var formIndex, out var candidates, out var features, out var legacyCount)
                || candidates.Length < 2)
            {
                continue;
            }

            var scores = new int[candidates.Length];
            classifier.ScoreModel(candidates, features, legacyCount, scores);
            var expected = ReferenceScores(inventory, model, groupStart, candidates, features, legacyCount);
            scored++;
            different += scores.AsSpan().SequenceEqual(expected) ? 0 : 1;
            nonZero += scores.Any(static score => score != 0) ? 1 : 0;

            // The decision and the explanation use the same scoring: the explanation's terms add up exactly (it throws when they do not)
            var prediction = classifier.Classify(context, target, formIndex);
            var explanation = classifier.Explain(context, target, formIndex);
            Assert.Equal(prediction.ReadingIndex, explanation.ReadingIndex);
        }

        // Assert
        Assert.True(scored > 20_000);
        Assert.True(nonZero > scored / 2);
        Assert.Equal(0, different);
    }

    /// <summary>
    ///     Reads a labeled row file: the sentence, the span of the target and the labeled reading of every row.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The rows in file order.</returns>
    private static IEnumerable<(string Reading, string Sentence, int Start, int End)> ReadRows(string path)
    {
        foreach (var line in File.ReadLines(path, new UTF8Encoding(false, true)).Skip(1))
        {
            var cells = line.Split('\t');
            Assert.Equal(ColumnCount, cells.Length);
            yield return (cells[2], cells[3], int.Parse(cells[4], CultureInfo.InvariantCulture), int.Parse(cells[5], CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    ///     Tokenizes and tags a row exactly as the analyzer does and extracts the features of its target.
    /// </summary>
    /// <param name="inventory">The inventory.</param>
    /// <param name="row">The row.</param>
    /// <param name="context">The classifier context of the target's sentence.</param>
    /// <param name="target">The index of the target within the context.</param>
    /// <param name="formIndex">The form index of the target.</param>
    /// <param name="candidates">The candidate reading indexes of the target's form.</param>
    /// <param name="features">The feature keys: the features of the sentence, then the concepts.</param>
    /// <param name="legacyCount">The number of leading keys that are features of the sentence.</param>
    /// <returns><see langword="true"/> when the target span is exactly one runtime token.</returns>
    private static bool Prepare(
        ReadingInventory inventory,
        (string Reading, string Sentence, int Start, int End) row,
        out ContextToken[] context,
        out int target,
        out int formIndex,
        out int[] candidates,
        out uint[] features,
        out int legacyCount)
    {
        context = [];
        target = -1;
        candidates = [];
        features = [];
        legacyCount = 0;
        Assert.True(inventory.TryFindForm(row.Sentence.AsSpan(row.Start, row.End - row.Start), out formIndex));
        candidates = inventory.GetCandidates(formIndex).ToArray();
        Assert.True(inventory.TryGetReadingIndex(row.Reading, out var labelIndex));
        Assert.Contains(labelIndex, candidates);

        var analysisText = EnglishTextAnalyzer.NeutralizePlaceholders(row.Sentence);
        var sentences = PartOfSpeechAdapter.Shared.Analyze(analysisText, tag: true, CancellationToken.None);
        var length = row.End - row.Start;
        foreach (var sentence in sentences)
        {
            for (var t = 0; t < sentence.Count; t++)
            {
                if (sentence[t].Start != row.Start || sentence[t].Length != length)
                {
                    continue;
                }

                var described = PartOfSpeechAdapter.DescribeSentence(analysisText, sentence, null);
                context = described[..sentence.Count];
                target = t;
                var keys = new uint[HeteronymFeatureExtractor.MaxFeatures];
                HeteronymFeatureExtractor.Extract(context, t, ConceptCatalog.Embedded, keys, out legacyCount, out var count);
                features = keys[..count];
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Scores the candidates the plain way: for every feature a binary search of the sorted keys of the candidate's group and a
    ///     scan of the row for the candidate's reading, and for every concept a binary search of the role's sorted prior keys.
    /// </summary>
    /// <param name="inventory">The inventory.</param>
    /// <param name="model">The model.</param>
    /// <param name="groupStart">The first row of each group, plus the total.</param>
    /// <param name="candidates">The candidate reading indexes.</param>
    /// <param name="features">The feature keys: the features of the sentence, then the concepts.</param>
    /// <param name="legacyCount">The number of leading keys that are features of the sentence.</param>
    /// <returns>The integer score of each candidate.</returns>
    private static int[] ReferenceScores(ReadingInventory inventory, HeteronymModel model, int[] groupStart, int[] candidates, uint[] features, int legacyCount)
    {
        var scores = new int[candidates.Length];
        for (var c = 0; c < candidates.Length; c++)
        {
            var bound = model.TryFindReading(inventory.ReadingIdAt(candidates[c]), out var group, out var ordinal);
            var role = model.FindRole(inventory.RoleOf(candidates[c]));
            for (var f = 0; f < features.Length; f++)
            {
                // Every key, the concepts included, may have a weight of its own in the group
                var index = bound ? model.GroupKeys(group).BinarySearch(features[f]) : -1;
                if (index >= 0)
                {
                    var row = groupStart[group] + index;
                    var ordinals = model.RowOrdinals(row);
                    for (var i = 0; i < ordinals.Length; i++)
                    {
                        if (ordinals[i] == ordinal)
                        {
                            scores[c] += model.RowWeights(row)[i];
                        }
                    }
                }

                // Every concept also has the shared weight of the candidate's role
                if (f >= legacyCount && role >= 0)
                {
                    var priorIndex = model.PriorKeys(role).BinarySearch(features[f]);
                    scores[c] += priorIndex >= 0 ? model.PriorWeights(role)[priorIndex] : 0;
                }
            }
        }

        return scores;
    }

    /// <summary>
    ///     Finds the repository root: the nearest folder above the test assembly that holds <c>Speech.slnx</c>.
    /// </summary>
    /// <returns>The full path of the repository root.</returns>
    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Speech.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (the folder with Speech.slnx) was not found above the test assembly.");
    }
}
