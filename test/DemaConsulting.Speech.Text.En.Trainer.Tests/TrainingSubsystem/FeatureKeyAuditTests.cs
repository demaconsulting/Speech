using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="FeatureKeyAudit"/> and <see cref="FeatureRecorder"/>: the check that no two different features of
///     one headword group share a 32-bit key, and the observer that records the features of an extraction.
/// </summary>
public sealed class FeatureKeyAuditTests
{
    /// <summary>Proves two features that share a key are refused, naming the group, the key and both features.</summary>
    [Fact]
    public void FeatureKeyAudit_Add_DifferentFeaturesWithOneKey_ThrowsNamingBoth()
    {
        // Arrange: a crafted collision (real ones are not findable on demand)
        var audit = new FeatureKeyAudit("lead");
        audit.Add(new RecordedFeature(0xDEADBEEF, new FeatureIdentity(HeteronymFeatureExtractor.TplWord, 3, 7)));

        // Act
        var error = Assert.Throws<InvalidDataException>(() => audit.Add(new RecordedFeature(0xDEADBEEF, new FeatureIdentity(HeteronymFeatureExtractor.TplBag, 9, 0))));

        // Assert
        Assert.Contains("lead", error.Message, StringComparison.Ordinal);
        Assert.Contains("0xDEADBEEF", error.Message, StringComparison.Ordinal);
        Assert.Contains($"template {HeteronymFeatureExtractor.TplWord} arguments 3, 7", error.Message, StringComparison.Ordinal);
        Assert.Contains($"template {HeteronymFeatureExtractor.TplBag} arguments 9, 0", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves the same feature seen in many rows is one key, and distinct features are distinct keys.</summary>
    [Fact]
    public void FeatureKeyAudit_Add_SameFeatureRepeated_IsNotACollision()
    {
        // Arrange
        var audit = new FeatureKeyAudit("record");
        var word = new RecordedFeature(11, new FeatureIdentity(HeteronymFeatureExtractor.TplWord, 1, 2));

        // Act
        audit.Add(word);
        audit.Add(word);
        audit.Add(new RecordedFeature(12, new FeatureIdentity(HeteronymFeatureExtractor.TplClass, 1, 2)));

        // Assert
        Assert.Equal(2, audit.KeyCount);
    }

    /// <summary>Proves the audit reports the family of each key by its template, and fails for a key it never saw.</summary>
    [Fact]
    public void FeatureKeyAudit_KindOf_RecordedKeys_FollowTheTemplateFamily()
    {
        // Arrange
        var audit = new FeatureKeyAudit("wind");
        audit.Add(new RecordedFeature(1, new FeatureIdentity(HeteronymFeatureExtractor.TplBias, 0, 0)));
        audit.Add(new RecordedFeature(2, new FeatureIdentity(HeteronymFeatureExtractor.TplWord, 1, 1)));
        audit.Add(new RecordedFeature(3, new FeatureIdentity(HeteronymFeatureExtractor.TplClass, 1, 1)));
        audit.Add(new RecordedFeature(4, new FeatureIdentity(HeteronymFeatureExtractor.TplTargetUpos, 1, 1)));
        audit.Add(new RecordedFeature(5, new FeatureIdentity(HeteronymFeatureExtractor.ConceptTemplate, 4, 0)));

        // Act / Assert
        Assert.Equal(FeatureKind.Bias, audit.KindOf(1));
        Assert.Equal(FeatureKind.Lexical, audit.KindOf(2));
        Assert.Equal(FeatureKind.Structure, audit.KindOf(3));
        Assert.Equal(FeatureKind.Pos, audit.KindOf(4));
        Assert.Equal(FeatureKind.Concept, audit.KindOf(5));
        Assert.Throws<KeyNotFoundException>(() => audit.KindOf(99));
        Assert.Throws<ArgumentNullException>(() => new FeatureKeyAudit(null!));
    }

    /// <summary>Proves the recorder keeps every feature of an extraction in order, and the real extractor's features never collide within one sentence.</summary>
    [Fact]
    public void FeatureRecorder_Observe_RealExtraction_RecordsEveryFeatureInOrderWithoutCollisions()
    {
        // Arrange
        var row = RowPreparerFor("They will lead the team today.", "lead", "lead.guide");
        var recorded = new List<RecordedFeature>();
        Span<uint> buffer = stackalloc uint[HeteronymFeatureExtractor.MaxFeatures];

        // Act
        HeteronymFeatureExtractor.Extract(row.Context!, row.Target, ConceptCatalog.Embedded, buffer, new FeatureRecorder(recorded), out _, out var count);
        var audit = new FeatureKeyAudit("lead");
        foreach (var feature in recorded)
        {
            audit.Add(feature);
        }

        // Assert
        Assert.Equal(count, recorded.Count);
        Assert.Equal(buffer[..count].ToArray(), recorded.Select(feature => feature.Key).ToArray());
        Assert.Equal(recorded.Select(feature => feature.Key).Distinct().Count(), audit.KeyCount);
        Assert.Equal(FeatureKind.Bias, audit.KindOf(recorded[0].Key));
    }

    /// <summary>
    ///     Prepares one row of the embedded inventory with its context.
    /// </summary>
    /// <param name="sentence">The sentence.</param>
    /// <param name="word">The target word.</param>
    /// <param name="reading">The labeled reading id.</param>
    /// <returns>The prepared row.</returns>
    private static PreparedRow RowPreparerFor(string sentence, string word, string reading)
    {
        var start = sentence.IndexOf(word, StringComparison.Ordinal);
        return RowPreparer.Prepare(
            new LabeledRow("audit", reading, sentence, start, start + word.Length, "synthetic"),
            ReadingInventory.Default,
            DemaConsulting.Speech.Text.En.AnalysisSubsystem.PartOfSpeechAdapter.Shared,
            keepContext: true);
    }
}
