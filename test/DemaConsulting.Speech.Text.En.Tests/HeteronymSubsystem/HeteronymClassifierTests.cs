using System.Buffers.Binary;
using System.Globalization;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.HeteronymSubsystem;

/// <summary>
///     Unit tests for <see cref="HeteronymClassifier"/> and <see cref="HeteronymModelProvider"/>:
///     candidate-restricted scoring, the tie rule, calibrated confidence, compatibility checks, and the
///     failure-contained model supply.
/// </summary>
public sealed class HeteronymClassifierTests
{
    /// <summary>The fixed-point scale of the hand-built models.</summary>
    private const float Scale = 64f;

    /// <summary>Proves that, with no weights at all, the tie goes to the first candidate in the inventory's row order and the confidence is exactly one half.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_NoWeights_TieGoesToFirstCandidate()
    {
        // Arrange
        var (inventory, classifier) = Create([]);
        var (context, target, form) = Prepare(inventory, "I want to record it .", "record");

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert: record.noun is listed before record.verb in forms.tsv
        Assert.Equal("record.noun", inventory.ReadingIdAt(prediction.ReadingIndex));
        Assert.Equal(0.5, prediction.Confidence, 12);
    }

    /// <summary>Proves the confidence is the temperature-calibrated softmax of the top candidate: two candidates 64 apart at scale 64 and temperature 2 give 1/(1+e^-0.5).</summary>
    [Fact]
    public void HeteronymClassifier_Classify_TwoCandidates64Apart_ConfidenceIsCalibratedSoftmax()
    {
        // Arrange: weight the bias feature of record.verb by 64 (one unit of real score)
        const float temperature = 2f;
        var inventory = ReadingInventory.Default;
        var (context, target, form) = Prepare(inventory, "I want to record it .", "record");
        var (_, classifier) = Create([BiasWeight(inventory, "record.verb", 64)], temperature);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal("record.verb", inventory.ReadingIdAt(prediction.ReadingIndex));
        Assert.Equal(1 / (1 + Math.Exp(-1 / (double)temperature)), prediction.Confidence, 12);
    }

    /// <summary>Proves a reading that is not a candidate of the word can never win, however large the weight of its own features.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_NonCandidateWithHugeWeight_NeverWins()
    {
        // Arrange: a huge bias for read.past (not a candidate of "record") and none for the candidates
        var inventory = ReadingInventory.Default;
        var (context, target, form) = Prepare(inventory, "I want to record it .", "record");
        var (_, classifier) = Create([BiasWeight(inventory, "read.past", short.MaxValue)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert: the choice is a record reading and the tie rule applies
        Assert.StartsWith("record.", inventory.ReadingIdAt(prediction.ReadingIndex), StringComparison.Ordinal);
        Assert.Equal(0.5, prediction.Confidence, 12);
    }

    /// <summary>Proves a form with three candidates gets a confidence from one third to one, that picks the top-scoring candidate.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_ThreeCandidates_ConfidenceIsInRangeAndTopOne()
    {
        // Arrange: find a form with three candidates and favor its middle one
        var inventory = ReadingInventory.Default;
        var form = Enumerable.Range(0, inventory.FormCount).First(f => inventory.GetCandidates(f).Length == 3);
        var candidates = inventory.GetCandidates(form).ToArray();
        var word = inventory.FormAt(form);
        var (context, target, formIndex) = Prepare(inventory, $"We saw the {word} there .", word);
        var (_, classifier) = Create([BiasWeight(inventory, inventory.ReadingIdAt(candidates[1]), 128)]);

        // Act
        var prediction = classifier.Classify(context, target, formIndex);

        // Assert: softmax with scores 0, 128, 0 at scale 64 and temperature 1 is e^2 / (e^2 + 2)
        Assert.Equal(candidates[1], prediction.ReadingIndex);
        Assert.Equal(Math.Exp(2) / (Math.Exp(2) + 2), prediction.Confidence, 12);
        Assert.InRange(prediction.Confidence, 1.0 / 3, 1.0);
    }

    /// <summary>Proves a single-candidate form returns its reading with confidence 1.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_SingleCandidateForm_ReturnsConfidenceOne()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var form = Enumerable.Range(0, inventory.FormCount).First(f => inventory.GetCandidates(f).Length == 1);
        var word = inventory.FormAt(form);
        var (context, target, formIndex) = Prepare(inventory, $"We saw the {word} there .", word);
        var (_, classifier) = Create([]);

        // Act
        var prediction = classifier.Classify(context, target, formIndex);

        // Assert
        Assert.Equal(inventory.GetCandidates(form)[0], prediction.ReadingIndex);
        Assert.Equal(1.0, prediction.Confidence);
    }

    /// <summary>Proves the observer receives the running count of model-scored classifications, so a test can act at an exact one, and is not called for a single-candidate form, which no model scores.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_Observer_ReceivesRunningCount()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var (context, target, form) = Prepare(inventory, "I want to record it .", "record");
        var singleForm = Enumerable.Range(0, inventory.FormCount).First(f => inventory.GetCandidates(f).Length == 1);
        var singleWord = inventory.FormAt(singleForm);
        var (singleContext, singleTarget, singleFormIndex) = Prepare(inventory, $"We saw the {singleWord} there .", singleWord);
        var counts = new List<int>();
        var (_, classifier) = Create([], observer: counts.Add);

        // Act
        classifier.Classify(singleContext, singleTarget, singleFormIndex);
        classifier.Classify(context, target, form);
        classifier.Classify(context, target, form);
        classifier.Classify(context, target, form);

        // Assert
        Assert.Equal([1, 2, 3], counts);
    }

    /// <summary>Proves a model trained for a newer inventory than the runtime has is rejected, while an older model works with a newer inventory.</summary>
    [Fact]
    public void HeteronymClassifier_Constructor_InventoryVersionCompatibility_IsChecked()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var newer = HeteronymModel.Load(HeteronymModelWriter.Compile(inventory.Version + 1, 1f, Scale, [], []));
        var older = HeteronymModel.Load(HeteronymModelWriter.Compile(1, 1f, Scale, [], []));
        var same = HeteronymModel.Load(HeteronymModelWriter.Compile(inventory.Version, 1f, Scale, [], []));

        // Act / Assert
        var exception = Assert.Throws<InvalidDataException>(() => new HeteronymClassifier(inventory, newer));
        Assert.Contains("newer reading inventory", exception.Message, StringComparison.Ordinal);
        Assert.NotNull(new HeteronymClassifier(inventory, older));
        Assert.NotNull(new HeteronymClassifier(inventory, same));
    }

    /// <summary>Proves a model of another feature set, another concepts version or another concepts hash is rejected as not fitting this build, and one built for the embedded catalog is accepted.</summary>
    [Fact]
    public void HeteronymClassifier_Constructor_FeatureSetAndConceptCatalogCompatibility_IsChecked()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var otherHash = ConceptCatalog.Embedded.Sha256.ToArray();
        otherHash[0] ^= 0x01;
        var otherFeatureSet = HeteronymFixtureModel.Build([]);
        BinaryPrimitives.WriteUInt16LittleEndian(otherFeatureSet.AsSpan(8), (ushort)(HeteronymFeatureExtractor.FeatureSetVersion + 1));
        var wrongHash = HeteronymModel.Load(HeteronymModelWriter.Compile(inventory.Version, 1f, Scale, [], [], conceptsSha256: otherHash));
        var wrongVersion = HeteronymModel.Load(HeteronymModelWriter.Compile(inventory.Version, 1f, Scale, [], [], conceptsVersion: ConceptCatalog.Version + 1));
        var right = HeteronymModel.Load(HeteronymModelWriter.Compile(inventory.Version, 1f, Scale, [], []));

        // Act / Assert
        Assert.Contains("different feature set", Assert.Throws<InvalidDataException>(() => new HeteronymClassifier(inventory, HeteronymModel.Load(otherFeatureSet))).Message, StringComparison.Ordinal);
        Assert.Contains("different concept catalog", Assert.Throws<InvalidDataException>(() => new HeteronymClassifier(inventory, wrongHash)).Message, StringComparison.Ordinal);
        Assert.Contains("different concept catalog", Assert.Throws<InvalidDataException>(() => new HeteronymClassifier(inventory, wrongVersion)).Message, StringComparison.Ordinal);
        Assert.NotNull(new HeteronymClassifier(inventory, right));
    }

    /// <summary>Proves the provider reports a model of another concept catalog as incompatible, never as an exception.</summary>
    [Fact]
    public void HeteronymModelProvider_GetClassifier_OtherConceptCatalog_ReportsIncompatible()
    {
        // Arrange
        var otherHash = ConceptCatalog.Embedded.Sha256.ToArray();
        otherHash[31] ^= 0x80;
        var provider = HeteronymFixtureModel.CreateProvider(new CountingModelSource(HeteronymFixtureModel.Build(HeteronymFixtureModel.RecordExamples, conceptsSha256: otherHash)));

        // Act
        var classifier = provider.GetClassifier(out var status);

        // Assert
        Assert.Null(classifier);
        Assert.Equal(ModelLoadStatus.Incompatible, status);
    }

    /// <summary>Proves a reading the model does not name scores zero, so a model trained for fewer readings still classifies, and that the weights of one headword never reach the candidates of another.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_ReadingsTheModelDoesNotName_ScoreZeroAndOtherHeadwordsAreIsolated()
    {
        // Arrange: a model that names only the lead readings, with a large bias for lead.metal
        var inventory = ReadingInventory.Default;
        var (_, classifier) = Create([BiasWeight(inventory, "lead.metal", 200)]);
        var (recordContext, recordTarget, recordForm) = Prepare(inventory, "I want to record it .", "record");
        var (leadContext, leadTarget, leadForm) = Prepare(inventory, "We saw the lead there .", "lead");

        // Act
        var record = classifier.Classify(recordContext, recordTarget, recordForm);
        var lead = classifier.Classify(leadContext, leadTarget, leadForm);

        // Assert: record is a tie (row order, one half); lead follows its own headword's weight
        Assert.Equal("record.noun", inventory.ReadingIdAt(record.ReadingIndex));
        Assert.Equal(0.5, record.Confidence, 12);
        Assert.Equal("lead.metal", inventory.ReadingIdAt(lead.ReadingIndex));
    }

    /// <summary>Proves the shared prior of a role adds to every reading of that role, whatever the word, scaled like any weight.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_SharedPrior_AddsToTheRoleOfEveryCandidate()
    {
        // Arrange: the prior favors the verb role for a concept that holds after "to" (every sentence below has "to" before the target)
        var inventory = ReadingInventory.Default;
        var catalog = ConceptCatalog.Embedded;
        var (context, target, form) = Prepare(inventory, "I want to record it .", "record");
        Span<uint> features = stackalloc uint[HeteronymFeatureExtractor.MaxFeatures];
        HeteronymFeatureExtractor.Extract(context, target, catalog, features, out var legacy, out var count);
        Assert.True(count > legacy);
        var prior = features[legacy..count].ToArray().Select(key => new ModelPriorInput("verb", key, 64)).ToList();
        var model = HeteronymModel.Load(HeteronymModelWriter.Compile(inventory.Version, 1f, Scale, [NamedGroup(inventory, "record.verb")], prior));
        var classifier = new HeteronymClassifier(inventory, model);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert: record.verb wins, by the prior of every active concept (the cues add nothing here)
        Assert.Equal("record.verb", inventory.ReadingIdAt(prediction.ReadingIndex));
        var expected = 1 / (1 + Math.Exp(-(count - legacy) * 64.0 / (Scale * 1.0)));
        Assert.Equal(expected, prediction.Confidence, 9);
    }

    /// <summary>
    ///     Proves a reading the model does not name gets no shared prior either, in the classification and in the explanation: a model of an
    ///     older inventory names some readings of a headword and gives its role a prior, the reading added since scores exactly zero and
    ///     cannot beat the readings the model names, the terms of the explanation add up to every score, and a named reading still gets its prior.
    /// </summary>
    [Fact]
    public void HeteronymClassifier_ScoreModel_ReadingTheModelDoesNotName_GetsNoSharedPrior()
    {
        // Arrange: the model names record.noun only (record.verb is "added since") and has prior weights for both roles, larger for the absent one
        var inventory = ReadingInventory.Default;
        var catalog = ConceptCatalog.Embedded;
        const string sentence = "I want to record it .";
        var (context, target, form) = Prepare(inventory, sentence, "record");
        var features = new uint[HeteronymFeatureExtractor.MaxFeatures];
        HeteronymFeatureExtractor.Extract(context, target, catalog, features, out var legacy, out var count);
        Assert.True(count > legacy);
        var concepts = features[legacy..count];
        var prior = concepts.Select(key => new ModelPriorInput("verb", key, 64)).Concat(concepts.Select(key => new ModelPriorInput("noun", key, 32))).ToList();
        var named = new ModelGroupInput(["record.noun"], []);
        var model = HeteronymModel.Load(HeteronymModelWriter.Compile(inventory.Version, 1f, Scale, [named], prior));
        var classifier = new HeteronymClassifier(inventory, model);
        Assert.True(model.FindRole("verb") >= 0);
        Assert.True(inventory.TryGetReadingIndex("record.noun", out var noun));
        Assert.True(inventory.TryGetReadingIndex("record.verb", out var verb));
        Span<int> scores = stackalloc int[2];
        ReadOnlySpan<int> candidates = [noun, verb];

        // Act
        classifier.ScoreModel(candidates, features.AsSpan(0, count), legacy, scores);
        var prediction = classifier.Classify(context, target, form);
        var explanation = classifier.Explain(context, target, form, sentence);

        // Assert: the named reading has its prior, the absent one nothing, and the named reading wins (with the prior it would have lost)
        var namedScore = (count - legacy) * 32;
        Assert.Equal(namedScore, scores[0]);
        Assert.Equal(0, scores[1]);
        Assert.Equal(noun, prediction.ReadingIndex);
        Assert.Equal(noun, explanation.ReadingIndex);
        Assert.Equal(namedScore, explanation.Margin);
        var namedExplained = explanation.Candidates.Single(candidate => candidate.ReadingIndex == noun);
        var absent = explanation.Candidates.Single(candidate => candidate.ReadingIndex == verb);
        Assert.Equal(namedScore, namedExplained.Score);
        Assert.Equal(count - legacy, namedExplained.Contributions.Count);
        Assert.All(namedExplained.Contributions, term => Assert.Equal(ContributionKind.SharedConcept, term.Kind));
        Assert.Equal(namedScore, namedExplained.Contributions.Sum(term => term.Score));
        Assert.Equal(0, absent.Score);
        Assert.Empty(absent.Contributions);
    }

    /// <summary>Proves the same model with the reading named scores the prior of its role, so only the model's naming decides whether the prior applies: the verb reading wins by its larger prior.</summary>
    [Fact]
    public void HeteronymClassifier_ScoreModel_ReadingTheModelNames_GetsItsSharedPrior()
    {
        // Arrange: the same prior as above, with both readings named
        var inventory = ReadingInventory.Default;
        var catalog = ConceptCatalog.Embedded;
        const string sentence = "I want to record it .";
        var (context, target, form) = Prepare(inventory, sentence, "record");
        var features = new uint[HeteronymFeatureExtractor.MaxFeatures];
        HeteronymFeatureExtractor.Extract(context, target, catalog, features, out var legacy, out var count);
        var concepts = features[legacy..count];
        var prior = concepts.Select(key => new ModelPriorInput("verb", key, 64)).Concat(concepts.Select(key => new ModelPriorInput("noun", key, 32))).ToList();
        var model = HeteronymModel.Load(HeteronymModelWriter.Compile(inventory.Version, 1f, Scale, [NamedGroup(inventory, "record.verb")], prior));
        var classifier = new HeteronymClassifier(inventory, model);

        // Act
        var explanation = classifier.Explain(context, target, form, sentence);

        // Assert
        Assert.Equal("record.verb", explanation.ReadingId);
        Assert.Equal((count - legacy) * 64, explanation.Winner.Score);
        Assert.Equal((count - legacy) * 64, explanation.Winner.Contributions.Sum(term => term.Score));
        Assert.Equal((count - legacy) * 32, explanation.RunnerUp!.Score);
        Assert.Equal((count - legacy) * 32, explanation.RunnerUp.Contributions.Sum(term => term.Score));
    }

    /// <summary>Proves null arguments are rejected by the constructor.</summary>
    [Fact]
    public void HeteronymClassifier_Constructor_NullArgument_ThrowsArgumentNullException()
    {
        // Arrange
        var model = HeteronymModel.Load(HeteronymModelWriter.Compile(1, 1f, Scale, [], []));

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => new HeteronymClassifier(null!, model));
        Assert.Throws<ArgumentNullException>(() => new HeteronymClassifier(ReadingInventory.Default, null!));
    }

    /// <summary>Proves a target outside the sentence (negative, equal to the length or beyond it) is rejected for both an ambiguous and a single-candidate form.</summary>
    /// <param name="singleCandidate">Whether to classify a single-candidate form (which takes the fast path) or a multi-candidate one.</param>
    /// <param name="targetKind">Which invalid target to use: -1 negative, 0 equal to the length, 1 beyond the length, 2 int.MinValue, 3 int.MaxValue.</param>
    [Theory]
    [InlineData(false, -1)]
    [InlineData(false, 0)]
    [InlineData(false, 3)]
    [InlineData(true, 0)]
    public void HeteronymClassifier_Classify_TargetOutsideSentence_ThrowsArgumentOutOfRangeException(bool singleCandidate, int targetKind)
    {
        // Arrange: a form of the requested kind and a sentence that contains it
        var inventory = ReadingInventory.Default;
        var form = Enumerable.Range(0, inventory.FormCount).First(f => (inventory.GetCandidates(f).Length == 1) == singleCandidate);
        var word = inventory.FormAt(form);
        var (context, _, _) = Prepare(inventory, $"We saw the {word} there .", word);
        var (_, classifier) = Create([]);
        var target = targetKind switch
        {
            -1 => -1,
            0 => context.Length,
            1 => context.Length + 1,
            2 => int.MinValue,
            _ => int.MaxValue,
        };

        // Act / Assert: the target is validated before the single-candidate shortcut
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => classifier.Classify(context, target, form));
        Assert.Equal("target", exception.ParamName);
    }

    /// <summary>Proves the classifier is thread-safe and deterministic: many threads classifying the same contexts get the single-threaded results.</summary>
    [Fact]
    public async Task HeteronymClassifier_Classify_ConcurrentCallers_GetSingleThreadedResults()
    {
        // Arrange: a real model trained on the record examples and four contexts
        var inventory = ReadingInventory.Default;
        var model = HeteronymModel.Load(HeteronymFixtureModel.Build(HeteronymFixtureModel.RecordExamples));
        var classifier = new HeteronymClassifier(inventory, model);
        string[] sentences = ["I want to record a record.", "They will record the meeting.", "This record is old.", "Nobody keeps a record now."];
        var work = sentences
            .Select(sentence =>
            {
                var (context, words) = HeteronymFixtureModel.Describe(sentence);
                var target = Array.FindIndex(words, word => word.Equals("record", StringComparison.OrdinalIgnoreCase));
                Assert.True(inventory.TryFindForm("record", out var form));
                return (context, target, form);
            })
            .ToArray();
        var expected = work.Select(item => classifier.Classify(item.context, item.target, item.form)).ToArray();

        // Act: 16 threads, 200 rounds each
        var tasks = Enumerable.Range(0, 16).Select(_ => Task.Run(
            () =>
            {
                for (var round = 0; round < 200; round++)
                {
                    for (var i = 0; i < work.Length; i++)
                    {
                        var prediction = classifier.Classify(work[i].context, work[i].target, work[i].form);
                        if (prediction != expected[i])
                        {
                            return false;
                        }
                    }
                }

                return true;
            },
            TestContext.Current.CancellationToken)).ToArray();
        var results = await Task.WhenAll(tasks);

        // Assert
        Assert.All(results, Assert.True);
    }

    /// <summary>Proves the embedded provider is configured and loads the embedded model (compatible with this build), while the provider with no source is not configured and never has a model.</summary>
    [Fact]
    public void HeteronymModelProvider_EmbeddedAndNone_EmbeddedLoadsAndNoneHasNoModel()
    {
        // Act
        var embedded = HeteronymModelProvider.Embedded.GetClassifier(out var embeddedStatus);
        var none = HeteronymModelProvider.None.GetClassifier(out var noneStatus);

        // Assert
        Assert.True(HeteronymModelProvider.Embedded.IsConfigured);
        Assert.NotNull(embedded);
        Assert.Equal(ModelLoadStatus.Loaded, embeddedStatus);
        Assert.False(HeteronymModelProvider.None.IsConfigured);
        Assert.Null(none);
        Assert.Equal(ModelLoadStatus.NotShipped, noneStatus);
    }

    /// <summary>Proves the shipped model names every reading of the inventory, so the rule that a reading the model does not name gets no shared prior changes no decision of the shipped model.</summary>
    [Fact]
    public void HeteronymModel_Embedded_NamesEveryReadingOfTheInventory()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        using var stream = typeof(HeteronymModelProvider).Assembly.GetManifestResourceStream(HeteronymModelProvider.EmbeddedResourceName);
        Assert.NotNull(stream);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var model = HeteronymModel.Load(buffer.ToArray());

        // Act
        var unnamed = Enumerable.Range(0, inventory.ReadingCount)
            .Select(inventory.ReadingIdAt)
            .Where(id => !model.TryFindReading(id, out _, out _))
            .ToArray();

        // Assert
        Assert.Empty(unnamed);
    }

    /// <summary>Proves 32 concurrent first requests all get a working classifier that gives the predictions of a sequential request.</summary>
    [Fact]
    public async Task HeteronymModelProvider_GetClassifier_ConcurrentFirstCalls_GetClassifiersWithSequentialPredictions()
    {
        // Arrange
        var source = new CountingModelSource(HeteronymFixtureModel.Build(HeteronymFixtureModel.RecordExamples));
        var provider = HeteronymFixtureModel.CreateProvider(source);
        var reference = HeteronymFixtureModel.CreateProvider(new CountingModelSource(HeteronymFixtureModel.Build(HeteronymFixtureModel.RecordExamples))).GetClassifier(out _);
        Assert.NotNull(reference);
        var (context, _) = HeteronymFixtureModel.Describe("I want to record a record.");
        Assert.True(ReadingInventory.Default.TryFindForm("record", out var form));
        var expected = new[] { 3, 5 }.Select(target => reference.Classify(context, target, form)).ToArray();

        // Act
        var tasks = Enumerable.Range(0, 32).Select(index => Task.Run(
            () =>
            {
                var classifier = provider.GetClassifier(out var status);
                return (status, predictions: classifier is null ? Array.Empty<HeteronymPrediction>() : new[] { 3, 5 }.Select(target => classifier.Classify(context, target, form)).ToArray());
            },
            TestContext.Current.CancellationToken)).ToArray();
        var results = await Task.WhenAll(tasks);

        // Assert
        Assert.All(results, result =>
        {
            Assert.Equal(ModelLoadStatus.Loaded, result.status);
            Assert.Equal(expected, result.predictions);
        });
        Assert.Equal(ReadingInventory.Default.Version, provider.Inventory.Version);
    }

    /// <summary>Proves a source with no model reports not shipped, quietly, however often it is asked.</summary>
    [Fact]
    public void HeteronymModelProvider_GetClassifier_NoModel_ReportsNotShipped()
    {
        // Arrange
        var provider = HeteronymFixtureModel.CreateProvider(new CountingModelSource(null));

        // Act
        var first = provider.GetClassifier(out var firstStatus);
        var second = provider.GetClassifier(out var secondStatus);

        // Assert
        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(ModelLoadStatus.NotShipped, firstStatus);
        Assert.Equal(ModelLoadStatus.NotShipped, secondStatus);
    }

    /// <summary>Proves a corrupt model and a failing source are reported as invalid values with no classifier, never thrown.</summary>
    [Fact]
    public void HeteronymModelProvider_GetClassifier_CorruptOrFailingSource_ReportsInvalid()
    {
        // Arrange
        var corruptBytes = HeteronymFixtureModel.Build(HeteronymFixtureModel.RecordExamples);
        corruptBytes[^1] ^= 0x01;
        var corruptProvider = HeteronymFixtureModel.CreateProvider(new CountingModelSource(corruptBytes));
        var failingProvider = HeteronymFixtureModel.CreateProvider(new CountingModelSource(null, new IOException("The disk is gone.")));
        var unreadableProvider = HeteronymFixtureModel.CreateProvider(new CountingModelSource(null, new UnauthorizedAccessException("No access.")));

        // Act
        var corrupt = corruptProvider.GetClassifier(out var corruptStatus);
        var failing = failingProvider.GetClassifier(out var failingStatus);
        var unreadable = unreadableProvider.GetClassifier(out var unreadableStatus);

        // Assert
        Assert.Null(corrupt);
        Assert.Null(failing);
        Assert.Null(unreadable);
        Assert.Equal(ModelLoadStatus.Invalid, corruptStatus);
        Assert.Equal(ModelLoadStatus.Invalid, failingStatus);
        Assert.Equal(ModelLoadStatus.Invalid, unreadableStatus);
    }

    /// <summary>Proves a well-formed model for a newer inventory than the build has is reported as incompatible.</summary>
    [Fact]
    public void HeteronymModelProvider_GetClassifier_ModelOfNewerInventory_ReportsIncompatible()
    {
        // Arrange
        var bytes = HeteronymFixtureModel.Build(HeteronymFixtureModel.RecordExamples, inventoryVersion: ReadingInventory.CurrentVersion + 1);
        var provider = HeteronymFixtureModel.CreateProvider(new CountingModelSource(bytes));

        // Act
        var classifier = provider.GetClassifier(out var status);

        // Assert
        Assert.Null(classifier);
        Assert.Equal(ModelLoadStatus.Incompatible, status);
    }

    /// <summary>Proves a well-formed model of another feature-set version is reported as incompatible, not invalid.</summary>
    /// <param name="featureSetVersion">A feature-set version other than the one this build extracts.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(65_535)]
    public void HeteronymModelProvider_GetClassifier_ModelOfOtherFeatureSet_ReportsIncompatible(int featureSetVersion)
    {
        // Arrange: a valid model whose header names another feature set (the header is not covered by the checksum)
        var bytes = HeteronymFixtureModel.Build(HeteronymFixtureModel.RecordExamples);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), (ushort)featureSetVersion);
        var provider = HeteronymFixtureModel.CreateProvider(new CountingModelSource(bytes));

        // Act
        var classifier = provider.GetClassifier(out var status);

        // Assert
        Assert.Null(classifier);
        Assert.Equal(ModelLoadStatus.Incompatible, status);
    }

    /// <summary>
    ///     Proves the adjective cue: a word the tagger reads as an adjective, right after a degree adverb or coordinated with
    ///     another adjective, gets its adjective reading even when the model leans weakly toward another reading, while
    ///     the same model keeps that other reading when the grammar does not mark an adjective.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="expected">The reading the classifier must choose for <c>minute</c>.</param>
    [Theory]
    [InlineData("very minute and clear", "ADV ADJ CCONJ ADJ", "minute.tiny")]
    [InlineData("so minute that", "ADV ADJ SCONJ", "minute.tiny")]
    [InlineData("grey and minute", "ADJ CCONJ ADJ", "minute.tiny")]
    [InlineData("minute and very clear", "ADJ CCONJ ADV ADJ", "minute.tiny")]
    [InlineData("wait a minute", "VERB DET NOUN", "minute.time")]
    [InlineData("the very minute he came", "DET ADJ NOUN PRON VERB", "minute.time")]
    [InlineData("very minute", "ADV NOUN", "minute.time")]
    [InlineData("a minute and clear", "DET ADJ CCONJ NOUN", "minute.time")]
    public void HeteronymClassifier_Classify_AdjectiveCue_DecidesAWeaklyContestedAdjective(string sentence, string tags, string expected)
    {
        // Arrange: a model that prefers the time reading by a small margin (a quarter of the cue's odds)
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "minute");
        var margin = (short)(Scale * HeteronymClassifier.AdjectiveCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "minute.time", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal(expected, inventory.ReadingIdAt(prediction.ReadingIndex));
        Assert.InRange(prediction.Confidence, 0.5, 1.0);
    }

    /// <summary>Proves the adjective cue is a prior, not a rule: a model that is sure of another reading keeps it.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_AdjectiveCueAgainstAConfidentModel_ModelWins()
    {
        // Arrange: the time reading is preferred by twice the cue's odds
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, "very minute", ["ADV", "ADJ"], "minute");
        var margin = (short)(Scale * HeteronymClassifier.AdjectiveCueLogOdds * 2);
        var (_, classifier) = Create([BiasWeight(inventory, "minute.time", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal("minute.time", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the noun-form cue: <i>wound</i> tagged as a noun gets the injury reading when the model leans weakly toward
    ///     the past of <i>wind</i> (which is never a noun in this form), while the same model keeps the coil reading when the
    ///     word is tagged as a verb, and a form whose readings are both nouns (<i>tear</i>) gets no cue.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="word">The target word.</param>
    /// <param name="leaning">The reading the model prefers by a small margin.</param>
    /// <param name="expected">The reading the classifier must choose.</param>
    [Theory]
    [InlineData("a knife wound or", "DET NOUN NOUN CCONJ", "wound", "wind.coil", "wound.injury")]
    [InlineData("she wound the clock", "PRON VERB DET NOUN", "wound", "wind.coil", "wind.coil")]
    [InlineData("a paper tear and", "DET NOUN NOUN CCONJ", "tear", "tear.drop", "tear.drop")]
    public void HeteronymClassifier_Classify_NounFormCue_DecidesAFormThatOnlyOneReadingMakesANoun(string sentence, string tags, string word, string leaning, string expected)
    {
        // Arrange: a model that prefers one reading by a small margin (half of the cue's odds)
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), word);
        var margin = (short)(Scale * HeteronymClassifier.NounFormCueLogOdds / 2);
        var (_, classifier) = Create([BiasWeight(inventory, leaning, margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal(expected, inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the context cue: <i>tear</i> near a word of the body or of a material (<i>muscle</i>, <i>fabric</i>,
    ///     <i>wear</i>) gets the rip reading when the model leans weakly toward the drop from the eye, while the same model
    ///     keeps the drop reading when no such word is within three words.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="expected">The reading the classifier must choose for <c>tear</c>.</param>
    [Theory]
    [InlineData("a deep muscle tear and", "DET ADJ NOUN NOUN CCONJ", "tear.rip")]
    [InlineData("a tear in the fabric", "DET NOUN ADP DET NOUN", "tear.rip")]
    [InlineData("wear and tear", "NOUN CCONJ NOUN", "tear.rip")]
    [InlineData("a tear ran down her cheek", "DET NOUN VERB ADV DET NOUN", "tear.drop")]
    [InlineData("a tear fell and later the muscle relaxed", "DET NOUN VERB CCONJ ADV DET NOUN VERB", "tear.drop")]
    public void HeteronymClassifier_Classify_ContextCue_DecidesAReadingTheTrainingDataSeldomShows(string sentence, string tags, string expected)
    {
        // Arrange: a model that prefers the drop reading by a small margin (a quarter of the cue's odds)
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "tear");
        var margin = (short)(Scale * HeteronymClassifier.ContextCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "tear.drop", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal(expected, inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the material cue of the metal <i>lead</i>: a word of the material vocabulary within three words (a product
    ///     of the metal, a mined or chemical form, contamination, another metal) gives <c>lead.metal</c> the prior when the
    ///     model leans weakly toward <c>lead.guide</c>, which is what the model reads for the metal used as a modifier or at
    ///     the start of a sentence (the owner-flagged <i>the lead pipe leaked</i>).
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    [Theory]
    [InlineData("the lead pipe leaked", "DET NOUN NOUN VERB")]
    [InlineData("the lead pipes leaked", "DET NOUN NOUN VERB")]
    [InlineData("lead pipes leak", "NOUN NOUN VERB")]
    [InlineData("lead paint is dangerous", "NOUN NOUN AUX ADJ")]
    [InlineData("a lead apron protects you", "DET NOUN NOUN VERB PRON")]
    [InlineData("the lead weight sank", "DET NOUN NOUN VERB")]
    [InlineData("lead shot was banned", "NOUN NOUN AUX VERB")]
    [InlineData("lead crystal glasses are heavy", "NOUN NOUN NOUN AUX ADJ")]
    [InlineData("lead poisoning is serious", "NOUN NOUN AUX ADJ")]
    [InlineData("lead is toxic", "NOUN AUX ADJ")]
    [InlineData("the lead and tin alloy melted", "DET NOUN CCONJ NOUN NOUN VERB")]
    [InlineData("mercury and lead are poisonous", "NOUN CCONJ NOUN AUX ADJ")]
    [InlineData("old lead water pipes were replaced", "ADJ NOUN NOUN NOUN AUX VERB")]
    [InlineData("the lead investigator studied poisoning", "DET NOUN NOUN VERB NOUN")]
    public void HeteronymClassifier_Classify_LeadMaterialCue_DecidesTheMetal(string sentence, string tags)
    {
        // Arrange: a model that prefers the guide reading by a small margin (a quarter of the cue's odds)
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "lead");
        var margin = (short)(Scale * HeteronymClassifier.LeadMetalCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "lead.guide", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal("lead.metal", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the material cue is blocked when the tagger tags <i>lead</i> as a verb or an auxiliary (the verb that has
    ///     a material word in its object, <i>lead the pipe fitters</i>, <i>lead the paint crew</i>), so the same model
    ///     keeps the guide reading.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    [Theory]
    [InlineData("they lead the pipe fitters to the site", "PRON VERB DET NOUN NOUN ADP DET NOUN")]
    [InlineData("she will lead the paint crew", "PRON AUX VERB DET NOUN NOUN")]
    [InlineData("lead the paint crew now", "VERB DET NOUN NOUN ADV")]
    [InlineData("we lead the tin miners", "PRON AUX DET NOUN NOUN")]
    public void HeteronymClassifier_Classify_LeadMaterialCue_BlockedForAVerbTag(string sentence, string tags)
    {
        // Arrange: the same weakly guide-leaning model as the cue theory
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "lead");
        var margin = (short)(Scale * HeteronymClassifier.LeadMetalCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "lead.guide", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert: the cue does not act and the model's reading stands
        Assert.Equal(0.0, HeteronymClassifier.ContextCuePrior(context, target, "lead.metal"));
        Assert.Equal("lead.guide", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the material cue needs a word of the closed vocabulary within three words: the guide uses (<i>lead
    ///     singer</i>, <i>lead role</i>, <i>lead actor</i>, <i>took the lead</i>), words of the domain that were left out of
    ///     the vocabulary on purpose (<i>metal</i>, <i>heavy</i>, <i>iron</i>, <i>mine</i>, <i>sheet</i>) and a material
    ///     word four words away (outside the window) keep the guide reading of the weakly guide-leaning model.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    [Theory]
    [InlineData("the lead singer quit", "DET ADJ NOUN VERB")]
    [InlineData("the lead role went to her", "DET ADJ NOUN VERB ADP PRON")]
    [InlineData("the lead actor smiled", "DET ADJ NOUN VERB")]
    [InlineData("the lead guitarist left", "DET ADJ NOUN VERB")]
    [InlineData("the lead investigator arrived", "DET ADJ NOUN VERB")]
    [InlineData("the lead time is long", "DET NOUN NOUN AUX ADJ")]
    [InlineData("he took the lead in the race", "PRON VERB DET NOUN ADP DET NOUN")]
    [InlineData("she has a lead of ten points", "PRON VERB DET NOUN ADP NUM NOUN")]
    [InlineData("a heavy metal lead guitarist joined", "DET ADJ NOUN NOUN NOUN VERB")]
    [InlineData("the lead iron workers left", "DET ADJ NOUN NOUN VERB")]
    [InlineData("the lead role is mine", "DET ADJ NOUN AUX PRON")]
    [InlineData("the lead sheet was lost", "DET NOUN NOUN AUX VERB")]
    [InlineData("the lead investigator studied the poisoning case", "DET ADJ NOUN VERB DET NOUN NOUN")]
    public void HeteronymClassifier_Classify_LeadNoCueWord_KeepsTheModel(string sentence, string tags)
    {
        // Arrange: the same weakly guide-leaning model as the cue theory
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "lead");
        var margin = (short)(Scale * HeteronymClassifier.LeadMetalCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "lead.guide", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal("lead.guide", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the material cue is the prior of its own reading only and is not the tear cue: <i>tear</i> near a word
    ///     of the material vocabulary keeps its reading, and <i>lead</i> near a word of the tear vocabulary keeps its.
    /// </summary>
    [Fact]
    public void HeteronymClassifier_ContextCuePrior_IsPerReading()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var (fabricContext, fabricTarget, _) = PrepareTagged(inventory, "the lead fabric bag", ["DET", "NOUN", "NOUN", "NOUN"], "lead");
        var (pipeContext, pipeTarget, _) = PrepareTagged(inventory, "a tear in the lead pipe", ["DET", "NOUN", "ADP", "DET", "NOUN", "NOUN"], "tear");
        var (tearContext, tearTarget, _) = PrepareTagged(inventory, "a tear in the fabric", ["DET", "NOUN", "ADP", "DET", "NOUN"], "tear");

        // Act and Assert: the metal gets nothing from fabric and the rip reading nothing from pipe or lead
        Assert.Equal(0.0, HeteronymClassifier.ContextCuePrior(fabricContext, fabricTarget, "lead.metal"));
        Assert.Equal(0.0, HeteronymClassifier.ContextCuePrior(pipeContext, pipeTarget, "tear.rip"));
        Assert.Equal(HeteronymClassifier.LeadMetalCueLogOdds, HeteronymClassifier.ContextCuePrior(pipeContext, 4, "lead.metal"));
        Assert.Equal(HeteronymClassifier.ContextCueLogOdds, HeteronymClassifier.ContextCuePrior(tearContext, tearTarget, "tear.rip"));
    }

    /// <summary>
    ///     Proves the structural cue of the guide <i>lead</i> (the example, the clue, the leash): a possessive determiner, an
    ///     indefinite article (also with an adjective, and a degree adverb, between), or the possessive of a dog or a puppy
    ///     directly before <i>lead</i>, with no noun or adjective after it, gives <c>lead.guide</c> the prior when the model
    ///     leans weakly toward <c>lead.metal</c>, which is what the model reads for the possessed or indefinite noun.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    [Theory]
    [InlineData("follow my lead", "VERB PRON NOUN")]
    [InlineData("she followed his lead", "PRON VERB PRON NOUN")]
    [InlineData("we will follow their lead", "PRON AUX VERB PRON NOUN")]
    [InlineData("the company lost its lead", "DET NOUN VERB PRON NOUN")]
    [InlineData("her lead widened in the second half", "PRON NOUN VERB ADP DET ADJ NOUN")]
    [InlineData("the dog 's lead was red", "DET NOUN PART NOUN AUX ADJ")]
    [InlineData("the puppy 's lead was too short", "DET NOUN PART NOUN AUX ADV ADJ")]
    [InlineData("the dogs ' lead broke", "DET NOUN PART NOUN VERB")]
    [InlineData("the detective had a lead", "DET NOUN VERB DET NOUN")]
    [InlineData("a promising lead was found", "DET ADJ NOUN AUX VERB")]
    [InlineData("that is a very good lead", "PRON AUX DET ADV ADJ NOUN")]
    [InlineData("that is another lead", "PRON AUX DET NOUN")]
    [InlineData("keep the dog on a lead", "VERB DET NOUN ADP DET NOUN")]
    public void HeteronymClassifier_Classify_LeadGuideCue_DecidesTheGuide(string sentence, string tags)
    {
        // Arrange: a model that prefers the metal by a small margin (a quarter of the cue's odds)
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "lead");
        var margin = (short)(Scale * HeteronymClassifier.LeadGuideCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "lead.metal", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal("lead.guide", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the structural cue of the guide <i>lead</i> leaves the metal and the modifier alone: a noun, a proper noun
    ///     or an adjective after <i>lead</i> makes it a modifier (<i>a lead pipe</i>, <i>my lead pencil</i>, <i>a small lead
    ///     fragment</i>), a word of the material vocabulary near keeps the metal (<i>a toxic lead</i>), the possessive of
    ///     any noun but a dog or a puppy is no cue (<i>the team's lead</i>, <i>the guide's lead</i>), and a mass-noun
    ///     determiner (<i>no</i>, <i>any</i>, <i>the</i>), a bare noun or a verb is none, so the same weakly metal-leaning
    ///     model keeps the metal.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    [Theory]
    [InlineData("my lead pencil broke", "PRON NOUN NOUN VERB")]
    [InlineData("a lead pipe ran under the kitchen", "DET NOUN NOUN VERB ADP DET NOUN")]
    [InlineData("even a small lead fragment can contaminate soil", "ADV DET ADJ NOUN NOUN AUX VERB NOUN")]
    [InlineData("the dog 's lead pipe was bent", "DET NOUN PART NOUN NOUN AUX VERB")]
    [InlineData("her lead role was praised", "PRON ADJ NOUN AUX VERB")]
    [InlineData("he found a toxic lead", "PRON VERB DET ADJ NOUN")]
    [InlineData("a lead in the pipe was found", "DET NOUN ADP DET NOUN AUX VERB")]
    [InlineData("the team 's lead grew", "DET NOUN PART NOUN VERB")]
    [InlineData("the guide 's lead brought scouts to the cairn", "DET NOUN PART NOUN VERB NOUN ADP DET NOUN")]
    [InlineData("there is no lead in the paint", "PRON AUX DET NOUN ADP DET NOUN")]
    [InlineData("any lead would help", "DET NOUN AUX VERB")]
    [InlineData("they melted lead", "PRON VERB NOUN")]
    [InlineData("the lead was melted down", "DET NOUN AUX VERB ADV")]
    [InlineData("lead is toxic", "NOUN AUX ADJ")]
    public void HeteronymClassifier_Classify_LeadGuideCue_KeepsTheMetalAndTheModifier(string sentence, string tags)
    {
        // Arrange: the same weakly metal-leaning model as the cue theory
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "lead");
        var margin = (short)(Scale * HeteronymClassifier.LeadGuideCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "lead.metal", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert: the cue does not act and the model's reading stands
        Assert.Equal(0.0, HeteronymClassifier.ContextCuePrior(context, target, "lead.guide"));
        Assert.Equal("lead.metal", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the guide cue and the metal cue are each the prior of their own reading and do not act on one another: in
    ///     <i>follow my lead</i> only the guide gets a prior, and in <i>the lead pipe</i> only the metal.
    /// </summary>
    [Fact]
    public void HeteronymClassifier_ContextCuePrior_LeadGuide_IsPerReading()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var (possessed, possessedTarget, _) = PrepareTagged(inventory, "follow my lead", ["VERB", "PRON", "NOUN"], "lead");
        var (pipe, pipeTarget, _) = PrepareTagged(inventory, "the lead pipe leaked", ["DET", "NOUN", "NOUN", "VERB"], "lead");

        // Act and Assert
        Assert.Equal(HeteronymClassifier.LeadGuideCueLogOdds, HeteronymClassifier.ContextCuePrior(possessed, possessedTarget, "lead.guide"));
        Assert.Equal(0.0, HeteronymClassifier.ContextCuePrior(possessed, possessedTarget, "lead.metal"));
        Assert.Equal(HeteronymClassifier.LeadMetalCueLogOdds, HeteronymClassifier.ContextCuePrior(pipe, pipeTarget, "lead.metal"));
        Assert.Equal(0.0, HeteronymClassifier.ContextCuePrior(pipe, pipeTarget, "lead.guide"));
    }

    /// <summary>
    ///     Proves the cue of the line <i>row</i> (a place in a table, a seating plan or a series): a word of a table near it
    ///     (<i>column</i>, <i>seat</i>, <i>grid</i> ...), a word of position right before it (<i>each</i>, <i>every</i>, <i>first</i>,
    ///     <i>front</i> ...) or the idiom <i>in a row</i> gives <c>row.line</c> the prior when the model leans
    ///     weakly toward the quarrel, which is what the model reads for the bare noun.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    [Theory]
    [InlineData("each row of the table has a column", "DET NOUN ADP DET NOUN VERB DET NOUN")]
    [InlineData("every row in the grid is numbered", "DET NOUN ADP DET NOUN AUX VERB")]
    [InlineData("every row contains a name", "DET NOUN VERB DET NOUN")]
    [InlineData("insert a row above the header", "VERB DET NOUN ADP DET NOUN")]
    [InlineData("select the row and the column you want", "VERB DET NOUN CCONJ DET NOUN PRON VERB")]
    [InlineData("the aisle row was empty", "DET NOUN NOUN AUX ADJ")]
    [InlineData("the seats in the row were taken", "DET NOUN ADP DET NOUN AUX VERB")]
    [InlineData("she sat in the first row of seats", "PRON VERB ADP DET ADJ NOUN ADP NOUN")]
    [InlineData("he sat in the front row", "PRON VERB ADP DET ADJ NOUN")]
    [InlineData("select the entire row", "VERB DET ADJ NOUN")]
    [InlineData("the top row is the header", "DET ADJ NOUN AUX DET NOUN")]
    [InlineData("they won three games in a row", "PRON VERB NUM NOUN ADP DET NOUN")]
    [InlineData("it rained for five days in a row", "PRON VERB ADP NUM NOUN ADP DET NOUN")]
    public void HeteronymClassifier_Classify_RowLineCue_DecidesTheLine(string sentence, string tags)
    {
        // Arrange: a model that prefers the quarrel by a small margin (a quarter of the cue's odds)
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "row");
        var margin = (short)(Scale * HeteronymClassifier.ContextCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "row.argument", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal("row.line", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the cue of the line <i>row</i> leaves the quarrel alone: a quarrel takes <i>about</i>, <i>over</i>, <i>with</i>
    ///     or <i>between</i> right after it (also after <i>in a row</i>, <i>the first row</i> and with a table word near), a
    ///     possessive before a word of position makes a quarrel of it (<i>their first row as a couple</i>), <i>another</i> and
    ///     <i>second</i> are not words of position, and a verb gets no help from a table word, so the same weakly
    ///     quarrel-leaning model keeps the quarrel.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    [Theory]
    [InlineData("they had a row about money", "PRON VERB DET NOUN ADP NOUN")]
    [InlineData("they had a row with the neighbors", "PRON VERB DET NOUN ADP DET NOUN")]
    [InlineData("they had a noisy row", "PRON VERB DET ADJ NOUN")]
    [InlineData("a row broke out between the two sisters", "DET NOUN VERB ADP ADP DET NUM NOUN")]
    [InlineData("she was in a row with her boss", "PRON AUX ADP DET NOUN ADP PRON NOUN")]
    [InlineData("they are in a row over the hedge", "PRON AUX ADP DET NOUN ADP DET NOUN")]
    [InlineData("they had a row about the seating plan", "PRON VERB DET NOUN ADP DET NOUN NOUN")]
    [InlineData("they had a row over the seats", "PRON VERB DET NOUN ADP DET NOUN")]
    [InlineData("the row about the spreadsheet cost him his job", "DET NOUN ADP DET NOUN VERB PRON PRON NOUN")]
    [InlineData("the first row between the neighbors began over a fence", "DET ADJ NOUN ADP DET NOUN VERB ADP DET NOUN")]
    [InlineData("their first row as a couple was about the dishes", "PRON ADJ NOUN ADP DET NOUN AUX ADP DET NOUN")]
    [InlineData("the club 's first row this season", "DET NOUN PART ADJ NOUN DET NOUN")]
    [InlineData("they had another row last night", "PRON VERB DET NOUN ADJ NOUN")]
    [InlineData("it is the club 's second row this season", "PRON AUX DET NOUN PART ADJ NOUN DET NOUN")]
    [InlineData("a row broke out last night", "DET NOUN VERB ADP ADJ NOUN")]
    [InlineData("the two sisters row near the seats", "DET NUM NOUN VERB ADP DET NOUN")]
    public void HeteronymClassifier_Classify_RowLineCue_KeepsTheQuarrel(string sentence, string tags)
    {
        // Arrange: the same weakly quarrel-leaning model as the cue theory
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "row");
        var margin = (short)(Scale * HeteronymClassifier.ContextCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "row.argument", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert: the cue does not act and the model's reading stands
        Assert.Equal(0.0, HeteronymClassifier.ContextCuePrior(context, target, "row.line"));
        Assert.Equal("row.argument", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the table word and the structure are two kinds of evidence that add up (<i>every row in the grid</i>), that
    ///     each acts alone, and that the cue belongs to <c>row.line</c> only.
    /// </summary>
    [Fact]
    public void HeteronymClassifier_ContextCuePrior_RowLine_AddsTheTableWordAndTheStructure()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var (both, bothTarget, _) = PrepareTagged(inventory, "every row in the grid is numbered", ["DET", "NOUN", "ADP", "DET", "NOUN", "AUX", "VERB"], "row");
        var (wordOnly, wordTarget, _) = PrepareTagged(inventory, "the row and the column meet", ["DET", "NOUN", "CCONJ", "DET", "NOUN", "VERB"], "row");
        var (structureOnly, structureTarget, _) = PrepareTagged(inventory, "every row contains a name", ["DET", "NOUN", "VERB", "DET", "NOUN"], "row");
        var (none, noneTarget, _) = PrepareTagged(inventory, "they had a row at the stadium", ["PRON", "VERB", "DET", "NOUN", "ADP", "DET", "NOUN"], "row");

        // Act and Assert
        Assert.Equal(2 * HeteronymClassifier.ContextCueLogOdds, HeteronymClassifier.ContextCuePrior(both, bothTarget, "row.line"));
        Assert.Equal(HeteronymClassifier.ContextCueLogOdds, HeteronymClassifier.ContextCuePrior(wordOnly, wordTarget, "row.line"));
        Assert.Equal(HeteronymClassifier.ContextCueLogOdds, HeteronymClassifier.ContextCuePrior(structureOnly, structureTarget, "row.line"));
        Assert.Equal(0.0, HeteronymClassifier.ContextCuePrior(none, noneTarget, "row.line"));
        Assert.Equal(0.0, HeteronymClassifier.ContextCuePrior(both, bothTarget, "row.argument"));
    }

    /// <summary>
    ///     Proves the past-time cue: <i>read</i> in a sentence placed in the past by <i>yesterday</i>, <i>ago</i> or <i>last</i>
    ///     and a word of time gets the past reading when the model leans weakly toward the present, but not after an
    ///     auxiliary or a particle (which take the base form) or without such a word.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="expected">The reading the classifier must choose for <c>read</c>.</param>
    [Theory]
    [InlineData("yesterday I read the book", "ADV PRON VERB DET NOUN", "read.past")]
    [InlineData("two days ago she read it", "NUM NOUN ADV PRON VERB PRON", "read.past")]
    [InlineData("last night we read aloud", "ADJ NOUN PRON VERB ADV", "read.past")]
    [InlineData("yesterday I wanted to read", "ADV PRON VERB PART VERB", "read.present")]
    [InlineData("last night I did not read", "ADJ NOUN PRON AUX PART VERB", "read.present")]
    [InlineData("I read the book", "PRON VERB DET NOUN", "read.present")]
    [InlineData("at last we read it", "ADP ADJ PRON VERB PRON", "read.present")]
    [InlineData("she read it two days ago", "PRON VERB PRON NUM NOUN ADV", "read.past")]
    [InlineData("last night , I read it", "ADJ NOUN PUNCT PRON VERB PRON", "read.past")]
    [InlineData("I read books , and yesterday she slept", "PRON VERB NOUN PUNCT CCONJ ADV PRON VERB", "read.present")]
    [InlineData("I read books because last week it rained", "PRON VERB NOUN SCONJ ADJ NOUN PRON VERB", "read.present")]
    [InlineData("I read books ; yesterday it rained", "PRON VERB NOUN PUNCT ADV PRON VERB", "read.present")]
    public void HeteronymClassifier_Classify_PastTimeCue_DecidesTheTenseOfAWeaklyContestedVerb(string sentence, string tags, string expected)
    {
        // Arrange: a model that prefers the present reading by a small margin (a quarter of the cue's odds)
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "read");
        var margin = (short)(Scale * HeteronymClassifier.PastTimeCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "read.present", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal(expected, inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the auxiliary cue: <i>does</i> tagged as an auxiliary right after a subject (a name, a noun or a pronoun)
    ///     gets the verb reading when the model leans weakly toward the plural of <i>doe</i>, while the same model keeps the
    ///     noun reading when the word is not tagged as an auxiliary, follows a determiner, a numeral, an adjective, a
    ///     preposition, a conjunction, a possessive or nothing, or when no cue applies.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="expected">The reading the classifier must choose for <c>does</c>.</param>
    [Theory]
    [InlineData("despite this , Jones does have a heart", "SCONJ PRON PUNCT PROPN AUX VERB DET NOUN", "do.verb")]
    [InlineData("Bob does have a car", "PROPN AUX VERB DET NOUN", "do.verb")]
    [InlineData("She does not agree", "PRON AUX PART VERB", "do.verb")]
    [InlineData("The system does work", "DET NOUN AUX VERB", "do.verb")]
    [InlineData("He does it daily", "PRON AUX PRON ADV", "do.verb")]
    [InlineData("Who does that", "PRON AUX PRON", "do.verb")]
    [InlineData("The does and the stags grazed", "DET NOUN CCONJ DET NOUN VERB", "doe.plural")]
    [InlineData("A herd of does was seen", "DET NOUN ADP NOUN AUX VERB", "doe.plural")]
    [InlineData("Two does grazed near the fence", "NUM AUX VERB ADP DET NOUN", "doe.plural")]
    [InlineData("Wild does grazed", "ADJ AUX VERB", "doe.plural")]
    [InlineData("Their does grazed", "PRON AUX VERB", "doe.plural")]
    [InlineData("Her does grazed", "PRON AUX VERB", "doe.plural")]
    [InlineData("Bob does have a car", "PROPN NOUN VERB DET NOUN", "doe.plural")]
    [InlineData("does she agree", "AUX PRON VERB", "doe.plural")]
    [InlineData("Where does it go", "ADV AUX PRON VERB", "doe.plural")]
    public void HeteronymClassifier_Classify_AuxiliaryCue_DecidesAWeaklyContestedAuxiliary(string sentence, string tags, string expected)
    {
        // Arrange: a model that prefers the noun reading by a small margin (a quarter of the cue's odds)
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), "does");
        var margin = (short)(Scale * HeteronymClassifier.AuxiliaryCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "doe.plural", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal(expected, inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the postnominal adjective cue: the base form of <i>present</i> right after a singular indefinite pronoun gets
    ///     the adjective reading when the model leans weakly toward the verb, while the same model keeps the verb reading
    ///     where the base form is grammatical (an object or complement right after the word, an inverted question or a
    ///     causative before the pronoun, a comma after the pronoun, a plural noun, an inflected form) or the pronoun is not
    ///     an indefinite one.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="word">The target word.</param>
    /// <param name="expected">The reading the classifier must choose for the target.</param>
    [Theory]
    [InlineData("in order to warn everyone present .", "ADP NOUN PART VERB PRON VERB PUNCT", "present", "present.adj-noun")]
    [InlineData("Everyone present agreed", "PRON VERB VERB", "present", "present.adj-noun")]
    [InlineData("Anyone present could see", "PRON VERB AUX VERB", "present", "present.adj-noun")]
    [InlineData("Nobody present knew the answer", "PRON VERB VERB DET NOUN", "present", "present.adj-noun")]
    [InlineData("Everyone present at the meeting agreed", "PRON VERB ADP DET NOUN VERB", "present", "present.adj-noun")]
    [InlineData("We thank everybody present for coming", "PRON VERB PRON ADJ ADP VERB", "present", "present.adj-noun")]
    [InlineData("Everything present was destroyed", "PRON VERB AUX VERB", "present", "present.adj-noun")]
    [InlineData("Something present moved", "PRON VERB VERB", "present", "present.adj-noun")]
    [InlineData("Let everyone present their ideas", "VERB PRON VERB DET NOUN", "present", "present.verb")]
    [InlineData("I told everyone present the news", "PRON VERB PRON VERB DET NOUN", "present", "present.verb")]
    [InlineData("Everyone present a gift to the winner", "PRON VERB DET NOUN ADP DET NOUN", "present", "present.verb")]
    [InlineData("They asked everyone present twelve questions", "PRON VERB PRON VERB NUM NOUN", "present", "present.verb")]
    [InlineData("She told everyone present them", "PRON VERB PRON VERB PRON", "present", "present.verb")]
    [InlineData("Did anyone present a plan", "AUX PRON VERB DET NOUN", "present", "present.verb")]
    [InlineData("Does anyone present at the meeting know", "AUX PRON VERB ADP DET NOUN VERB", "present", "present.verb")]
    [InlineData("Will everyone present the report", "AUX PRON VERB DET NOUN", "present", "present.verb")]
    [InlineData("They made everyone present at the meeting sign", "PRON VERB PRON VERB ADP DET NOUN VERB", "present", "present.verb")]
    [InlineData("Everyone , present the findings", "PRON PUNCT VERB DET NOUN", "present", "present.verb")]
    [InlineData("The members present voted", "DET NOUN VERB VERB", "present", "present.verb")]
    [InlineData("They present the findings", "PRON VERB DET NOUN", "present", "present.verb")]
    [InlineData("Everyone presents well", "PRON VERB ADV", "presents", "present.verb")]
    [InlineData("Those present agreed", "PRON VERB VERB", "present", "present.verb")]
    public void HeteronymClassifier_Classify_PostnominalCue_DecidesTheBaseFormAfterASingularIndefinitePronoun(string sentence, string tags, string word, string expected)
    {
        // Arrange: a model that prefers the verb reading by a small margin (a quarter of the cue's odds)
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), word);
        var margin = (short)(Scale * HeteronymClassifier.PostnominalCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "present.verb", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal(expected, inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the postnominal cue is a class rule over the part-of-speech hint, not a rule for one word: the base form of
    ///     another adjective and verb heteronym after an indefinite pronoun gets the adjective reading too, an inverted
    ///     question keeps the verb, and a form with no adjective reading (<i>record</i>) is unchanged.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="word">The target word.</param>
    /// <param name="leaning">The reading the model prefers by a small margin.</param>
    /// <param name="expected">The reading the classifier must choose.</param>
    [Theory]
    [InlineData("Anyone close agreed", "PRON ADJ VERB", "close", "close.verb", "close.adj-noun")]
    [InlineData("Someone live at the club", "PRON ADJ ADP DET NOUN", "live", "live.verb", "live.adj")]
    [InlineData("Does anyone live here", "AUX PRON VERB ADV", "live", "live.verb", "live.verb")]
    [InlineData("Everyone record agreed", "PRON VERB VERB", "record", "record.verb", "record.verb")]
    public void HeteronymClassifier_Classify_PostnominalCue_ActsThroughTheAdjectiveHintOfAnyHeteronym(string sentence, string tags, string word, string leaning, string expected)
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), word);
        var margin = (short)(Scale * HeteronymClassifier.PostnominalCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, leaning, margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal(expected, inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>Proves the postnominal cue is a prior, not a rule: a model that is sure of the verb reading keeps it.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_PostnominalCueAgainstAConfidentModel_ModelWins()
    {
        // Arrange: the verb reading is preferred by twice the cue's odds
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, "Everyone present agreed", ["PRON", "VERB", "VERB"], "present");
        var margin = (short)(Scale * HeteronymClassifier.PostnominalCueLogOdds * 2);
        var (_, classifier) = Create([BiasWeight(inventory, "present.verb", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal("present.verb", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the structure test of the postnominal cue alone: the pronoun class, the blocking words before the pronoun and
    ///     the object starters after the word, with the first token of the sentence and the end of the sentence as edges.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="expected">Whether the cue holds for the token <c>present</c>.</param>
    [Theory]
    [InlineData("present", "VERB", false)]
    [InlineData("everyone present", "PRON VERB", true)]
    [InlineData("Everyone present .", "PRON VERB PUNCT", true)]
    [InlineData("everybody present today", "PRON VERB ADV", true)]
    [InlineData("anybody present who knew", "PRON VERB PRON VERB", false)]
    [InlineData("she present", "PRON VERB", false)]
    [InlineData("everyone really present", "PRON ADV VERB", false)]
    [InlineData("can everyone present", "AUX PRON VERB", false)]
    [InlineData("could everyone present", "AUX PRON VERB", false)]
    [InlineData("help everyone present", "VERB PRON VERB", false)]
    [InlineData("see everyone present", "VERB PRON VERB", false)]
    [InlineData("warn everyone present", "VERB PRON VERB", true)]
    [InlineData("everyone present their ideas", "PRON VERB DET NOUN", false)]
    [InlineData("everyone present three ideas", "PRON VERB NUM NOUN", false)]
    [InlineData("everyone present ideas", "PRON VERB NOUN", false)]
    [InlineData("everyone present Bob", "PRON VERB PROPN", false)]
    [InlineData("everyone present them", "PRON VERB PRON", false)]
    [InlineData("everyone present at dawn", "PRON VERB ADP NOUN", true)]
    [InlineData("everyone present to speak", "PRON VERB PART VERB", true)]
    public void HeteronymClassifier_HasPostnominalCue_Structure_FiresOnlyWhereTheBaseFormCannotBeAVerb(string sentence, string tags, bool expected)
    {
        // Arrange
        var (context, target, _) = PrepareTagged(ReadingInventory.Default, sentence, tags.Split(' '), "present");

        // Act
        var cue = HeteronymClassifier.HasPostnominalCue(context, target);

        // Assert
        Assert.Equal(expected, cue);
    }

    /// <summary>
    ///     Proves the structure of the fronted base-form cue: a verb that starts its clause (nothing before it but a
    ///     conjunction, an adverb, an interjection or punctuation) and is followed by <i>as</i>, a subject and a modal is the
    ///     concessive base form, and it fires nowhere else: not with a subject before the verb, not without the modal, not
    ///     without <i>as</i>, not after a full clause (a coordinated verb), and not when the subject is no subject.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="expected">Whether the cue must fire for the first <c>read</c>.</param>
    [Theory]
    [InlineData("yet read as I might , in no manner could I account", "CCONJ VERB SCONJ PRON AUX PUNCT ADP DET NOUN AUX PRON VERB", true)]
    [InlineData("read as he might , he could not understand", "VERB SCONJ PRON AUX PUNCT PRON AUX PART VERB", true)]
    [InlineData("but read as we may , the answer stays hidden", "CCONJ VERB SCONJ PRON AUX PUNCT DET NOUN VERB ADJ", true)]
    [InlineData("read as the old man might , it is dull", "VERB SCONJ DET ADJ NOUN AUX PUNCT PRON AUX ADJ", false)]
    [InlineData("read as the man might , it is dull", "VERB SCONJ DET NOUN AUX PUNCT PRON AUX ADJ", true)]
    [InlineData("read as you will", "VERB SCONJ PRON AUX", true)]
    [InlineData("read as Anna could", "VERB SCONJ PROPN AUX", true)]
    [InlineData("\" read as I might \"", "PUNCT VERB SCONJ PRON AUX PUNCT", true)]
    [InlineData("he read as I might have", "PRON VERB SCONJ PRON AUX AUX", false)]
    [InlineData("she read as we spoke", "PRON VERB SCONJ PRON VERB", false)]
    [InlineData("read as you go", "VERB SCONJ PRON VERB", false)]
    [InlineData("read as I", "VERB SCONJ PRON", false)]
    [InlineData("read like I might", "VERB ADP PRON AUX", false)]
    [InlineData("she sang and read as he might", "PRON VERB CCONJ VERB SCONJ PRON AUX", false)]
    [InlineData("hard as I tried , I could not read it", "ADV SCONJ PRON VERB PUNCT PRON AUX PART VERB PRON", false)]
    [InlineData("the books read as I might", "DET NOUN VERB SCONJ PRON AUX", false)]
    [InlineData("they read", "PRON VERB", false)]
    [InlineData("read as I might , it is dull", "NOUN SCONJ PRON AUX PUNCT PRON AUX ADJ", false)]
    [InlineData("yet read as I might , it is dull", "CCONJ ADJ SCONJ PRON AUX PUNCT PRON AUX ADJ", false)]
    [InlineData("read as I might , it is dull", "VERB SCONJ PRON AUX PUNCT PRON AUX ADJ", true)]
    public void HeteronymClassifier_HasFrontedBaseFormCue_Structure_FiresOnlyForTheConcessiveClause(string sentence, string tags, bool expected)
    {
        // Arrange
        var (context, target, _) = PrepareTagged(ReadingInventory.Default, sentence, tags.Split(' '), "read");

        // Act
        var cue = HeteronymClassifier.HasFrontedBaseFormCue(context, target);

        // Assert
        Assert.Equal(expected, cue);
    }

    /// <summary>
    ///     Proves the fronted base-form cue acts on every reading that is not a past tense: a model that leans toward the past
    ///     reading by a quarter of the cue's odds reads the present in a concessive clause and keeps the past without it, so
    ///     the cue is a prior and a confident model still wins.
    /// </summary>
    [Fact]
    public void HeteronymClassifier_Classify_FrontedBaseFormCue_DecidesTheTenseAgainstAWeakLeanToThePast()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var weak = (short)(Scale * HeteronymClassifier.FrontedBaseFormCueLogOdds / 4);
        var strong = (short)(Scale * HeteronymClassifier.FrontedBaseFormCueLogOdds * 2);
        var (concessive, target, form) = PrepareTagged(inventory, "yet read as I might , I could not", ["CCONJ", "VERB", "SCONJ", "PRON", "AUX", "PUNCT", "PRON", "AUX", "PART"], "read");
        var (plain, plainTarget, _) = PrepareTagged(inventory, "yet she read as we spoke , I could not", ["CCONJ", "PRON", "VERB", "SCONJ", "PRON", "VERB", "PUNCT", "PRON", "AUX", "PART"], "read");
        var (_, weakClassifier) = Create([BiasWeight(inventory, "read.past", weak)]);
        var (_, strongClassifier) = Create([BiasWeight(inventory, "read.past", strong)]);

        // Act / Assert
        Assert.Equal("read.present", inventory.ReadingIdAt(weakClassifier.Classify(concessive, target, form).ReadingIndex));
        Assert.Equal("read.past", inventory.ReadingIdAt(weakClassifier.Classify(plain, plainTarget, form).ReadingIndex));
        Assert.Equal("read.past", inventory.ReadingIdAt(strongClassifier.Classify(concessive, target, form).ReadingIndex));
    }

    /// <summary>
    ///     Proves the structure of the past-narrative cue: a verb tagged <c>VERB</c> right after a subject (one adverb allowed
    ///     between) in a sentence with <i>was</i>, <i>were</i>, <i>had</i> or <i>did</i> outside the quotation the verb is
    ///     not in, with no auxiliary or modal before the subject, fires; every other shape does not.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="expected">Whether the cue must fire for the first <c>read</c>.</param>
    [Theory]
    [InlineData("that I had left was certain by the words which I read .", "SCONJ PRON AUX VERB AUX ADJ ADP DET NOUN PRON PRON VERB PUNCT", true)]
    [InlineData("she had been tired , but I read the letter again .", "PRON AUX AUX ADJ PUNCT CCONJ PRON VERB DET NOUN ADV PUNCT", true)]
    [InlineData("we were home and I often read late .", "PRON AUX ADV CCONJ PRON ADV VERB ADV PUNCT", true)]
    [InlineData("the old man was alone and the children read quietly .", "DET ADJ NOUN AUX ADJ CCONJ DET NOUN VERB ADV PUNCT", true)]
    [InlineData("Anna did leave and Bob read on .", "PROPN AUX VERB CCONJ PROPN VERB ADV PUNCT", true)]
    [InlineData("he said \" I was late \" and I read it .", "PRON VERB PUNCT PRON AUX ADJ PUNCT CCONJ PRON VERB PRON PUNCT", false)]
    [InlineData("I read the book .", "PRON VERB DET NOUN PUNCT", false)]
    [InlineData("he said I read too much .", "PRON VERB PRON VERB ADV ADJ PUNCT", false)]
    [InlineData("he was told that I would read it .", "PRON AUX VERB SCONJ PRON AUX VERB PRON PUNCT", false)]
    [InlineData("she did not read it .", "PRON AUX PART VERB PRON PUNCT", false)]
    [InlineData("had she read it ?", "AUX PRON VERB PRON PUNCT", false)]
    [InlineData("did you often read it ?", "AUX PRON ADV VERB PRON PUNCT", false)]
    [InlineData("I was tired and wanted to read .", "PRON AUX ADJ CCONJ VERB PART VERB PUNCT", false)]
    [InlineData("he said \" I read a lot \" and was gone .", "PRON VERB PUNCT PRON VERB DET NOUN PUNCT CCONJ AUX VERB PUNCT", false)]
    [InlineData("it was the read of my life .", "PRON AUX DET NOUN ADP PRON NOUN PUNCT", false)]
    [InlineData("I was tired , but his read was late .", "PRON AUX ADJ PUNCT CCONJ PRON NOUN AUX ADJ PUNCT", false)]
    public void HeteronymClassifier_HasPastNarrativeCue_Structure_FiresOnlyForAFiniteVerbAfterItsSubjectInAPastNarration(string sentence, string tags, bool expected)
    {
        // Arrange
        var (context, target, _) = PrepareTagged(ReadingInventory.Default, sentence, tags.Split(' '), "read");

        // Act
        var cue = HeteronymClassifier.HasPastNarrativeCue(context, target);

        // Assert
        Assert.Equal(expected, cue);
    }

    /// <summary>
    ///     Proves the past-narrative cue is a weak prior on the zero-marked past tense only: a model that leans toward the
    ///     present by a quarter of the cue's odds reads the past in a past narration and keeps the present without one, and a
    ///     model that is sure of the present keeps it.
    /// </summary>
    [Fact]
    public void HeteronymClassifier_Classify_PastNarrativeCue_IsAWeakPriorForTheZeroMarkedPast()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var weak = (short)(Scale * HeteronymClassifier.PastNarrativeCueLogOdds / 4);
        var strong = (short)(Scale * HeteronymClassifier.PastNarrativeCueLogOdds * 2);
        var (narration, target, form) = PrepareTagged(inventory, "she had been tired , but I read the letter again .", ["PRON", "AUX", "AUX", "ADJ", "PUNCT", "CCONJ", "PRON", "VERB", "DET", "NOUN", "ADV", "PUNCT"], "read");
        var (present, presentTarget, _) = PrepareTagged(inventory, "he said I read too much .", ["PRON", "VERB", "PRON", "VERB", "ADV", "ADJ", "PUNCT"], "read");
        var (_, weakClassifier) = Create([BiasWeight(inventory, "read.present", weak)]);
        var (_, strongClassifier) = Create([BiasWeight(inventory, "read.present", strong)]);

        // Act / Assert
        Assert.Equal("read.past", inventory.ReadingIdAt(weakClassifier.Classify(narration, target, form).ReadingIndex));
        Assert.Equal("read.present", inventory.ReadingIdAt(weakClassifier.Classify(present, presentTarget, form).ReadingIndex));
        Assert.Equal("read.present", inventory.ReadingIdAt(strongClassifier.Classify(narration, target, form).ReadingIndex));
    }

    /// <summary>Proves the auxiliary cue is a prior, not a rule: a model that is sure of the noun reading keeps it.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_AuxiliaryCueAgainstAConfidentModel_ModelWins()
    {
        // Arrange: the noun reading is preferred by twice the cue's odds
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, "Bob does have", ["PROPN", "AUX", "VERB"], "does");
        var margin = (short)(Scale * HeteronymClassifier.AuxiliaryCueLogOdds * 2);
        var (_, classifier) = Create([BiasWeight(inventory, "doe.plural", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal("doe.plural", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>Proves the auxiliary cue never changes another heteronym: a subject before an auxiliary-tagged <i>read</i> adds nothing, since no reading of it has an auxiliary hint.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_AuxiliaryCueOnAWordWithoutAnAuxiliaryReading_ChangesNothing()
    {
        // Arrange: a model that prefers the present reading by a small margin
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, "Bob read it", ["PROPN", "AUX", "PRON"], "read");
        var margin = (short)(Scale * HeteronymClassifier.AuxiliaryCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "read.present", margin)]);

        // Act
        var cue = HeteronymClassifier.HasAuxiliaryCue(context, target);
        var prediction = classifier.Classify(context, target, form);

        // Assert: the tag test is the word's tag and its subject, so it holds, yet no candidate gets the prior
        Assert.True(cue);
        Assert.Equal("read.present", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the unit-modifier cue: a capitalized word that can also be read as a proper name (<i>Mobile</i>, <i>August</i>)
    ///     gets the adjective reading when it stands right before a capitalized formation noun (<i>Task Force</i>,
    ///     <i>Infantry</i>, <i>Command</i>, <i>Division</i>, <i>Brigade</i>) and the model leans weakly toward the proper
    ///     name, while the same model keeps the proper name for the city phrases (<i>Mobile Bay</i>, <i>Mobile County</i>,
    ///     <i>Mobile Police Department</i>), after a preposition of place, before a formation noun that is not capitalized, with
    ///     a lower-case target, with a formation noun before the word, and for a word with no proper-name reading
    ///     (<i>Content Division</i>).
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The tag of each token.</param>
    /// <param name="word">The target word.</param>
    /// <param name="leaning">The reading the model prefers by a small margin.</param>
    /// <param name="expected">The reading the classifier must choose.</param>
    [Theory]
    [InlineData("a veteran of Mobile Task Force Delta-9", "DET NOUN ADP PROPN PROPN PROPN PROPN", "Mobile", "mobile.city", "mobile.movable")]
    [InlineData("assigned to Mobile Infantry", "VERB ADP PROPN PROPN", "Mobile", "mobile.city", "mobile.movable")]
    [InlineData("Mobile Task Forces arrived", "PROPN PROPN PROPN VERB", "Mobile", "mobile.city", "mobile.movable")]
    [InlineData("the Mobile Command ordered", "DET PROPN PROPN VERB", "Mobile", "mobile.city", "mobile.movable")]
    [InlineData("the Mobile Division moved", "DET PROPN PROPN VERB", "Mobile", "mobile.city", "mobile.movable")]
    [InlineData("the Mobile Units moved", "DET PROPN PROPN VERB", "Mobile", "mobile.city", "mobile.movable")]
    [InlineData("the August Brigade formed", "DET PROPN PROPN VERB", "August", "august.month", "august.majestic")]
    [InlineData("a member of Mobile Bay Command", "DET NOUN ADP PROPN PROPN PROPN", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("a member of Mobile County", "DET NOUN ADP PROPN PROPN", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("Mobile Police Department responded", "PROPN PROPN PROPN VERB", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("Mobile Team Alpha", "PROPN PROPN PROPN", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("Mobile Task Group", "PROPN PROPN PROPN", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("Mobile Task", "PROPN PROPN", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("Mobile infantry arrived", "PROPN NOUN VERB", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("a mobile Infantry unit", "DET ADJ PROPN NOUN", "mobile", "mobile.city", "mobile.city")]
    [InlineData("the Infantry left Mobile", "DET PROPN VERB PROPN", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("the Infantry Division left Mobile", "DET PROPN PROPN VERB PROPN", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("lives in Mobile", "VERB ADP PROPN", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("downtown Mobile", "ADJ PROPN", "Mobile", "mobile.city", "mobile.city")]
    [InlineData("MOBILE Infantry arrived", "PROPN PROPN VERB", "MOBILE", "mobile.city", "mobile.city")]
    [InlineData("the Content Division published", "DET PROPN PROPN VERB", "Content", "content.noun", "content.noun")]
    public void HeteronymClassifier_Classify_UnitModifierCue_PrefersTheAdjectiveOverAProperNameBeforeAFormationNoun(string sentence, string tags, string word, string leaning, string expected)
    {
        // Arrange: a model that prefers one reading by a small margin (a quarter of the cue's odds)
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, tags.Split(' '), word);
        var margin = (short)(Scale * HeteronymClassifier.UnitModifierCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, leaning, margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal(expected, inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>Proves the unit-modifier cue is a prior, not a rule: a model that is sure of the city keeps it.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_UnitModifierCueAgainstAConfidentModel_ModelWins()
    {
        // Arrange: the city reading is preferred by twice the cue's odds
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, "a veteran of Mobile Task Force", ["DET", "NOUN", "ADP", "PROPN", "PROPN", "PROPN"], "Mobile");
        var margin = (short)(Scale * HeteronymClassifier.UnitModifierCueLogOdds * 2);
        var (_, classifier) = Create([BiasWeight(inventory, "mobile.city", margin)]);

        // Act
        var prediction = classifier.Classify(context, target, form);

        // Assert
        Assert.Equal("mobile.city", inventory.ReadingIdAt(prediction.ReadingIndex));
    }

    /// <summary>
    ///     Proves the structure test of the unit-modifier cue alone: a capitalized word directly before a capitalized formation
    ///     noun or a capitalized <i>Task Force</i>, and nothing else.
    /// </summary>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="expected">Whether the cue holds for the token <c>Mobile</c>.</param>
    [Theory]
    [InlineData("Mobile Task Force Delta-9", true)]
    [InlineData("Mobile Task Forces", true)]
    [InlineData("Mobile Infantry", true)]
    [InlineData("Mobile Command", true)]
    [InlineData("Mobile Division", true)]
    [InlineData("Mobile Brigade", true)]
    [InlineData("Mobile Battalion", true)]
    [InlineData("Mobile Regiment", true)]
    [InlineData("Mobile Squadron", true)]
    [InlineData("Mobile Platoon", true)]
    [InlineData("Mobile Unit", true)]
    [InlineData("Mobile Units", true)]
    [InlineData("Mobile Bay", false)]
    [InlineData("Mobile County", false)]
    [InlineData("Mobile Team", false)]
    [InlineData("Mobile Task", false)]
    [InlineData("Mobile Task Group", false)]
    [InlineData("Mobile task force", false)]
    [InlineData("Mobile infantry", false)]
    [InlineData("Mobile", false)]
    [InlineData("MOBILE Infantry", false)]
    public void HeteronymClassifier_HasUnitModifierCue_Structure_FiresOnlyBeforeACapitalizedFormationNoun(string sentence, bool expected)
    {
        // Arrange: the tags are not consulted by the cue
        var parts = sentence.Split(' ');
        var (context, _, _) = PrepareTagged(ReadingInventory.Default, sentence, parts.Select(static _ => "PROPN").ToArray(), parts[0]);

        // Act
        var cue = HeteronymClassifier.HasUnitModifierCue(context, 0);

        // Assert
        Assert.Equal(expected, cue);
    }

    /// <summary>Proves the unit-modifier cue never reads a word before the formation noun, only after it: a formation noun before the word fires nothing.</summary>
    [Fact]
    public void HeteronymClassifier_HasUnitModifierCue_FormationNounBeforeTheWord_DoesNotFire()
    {
        // Arrange
        var (context, target, _) = PrepareTagged(ReadingInventory.Default, "The Infantry left Mobile", ["DET", "PROPN", "VERB", "PROPN"], "Mobile");

        // Act
        var cue = HeteronymClassifier.HasUnitModifierCue(context, target);

        // Assert
        Assert.False(cue);
    }

    /// <summary>
    ///     Proves every explanation is exact: for every ambiguous inventory form, in two sentences, the terms of each candidate add
    ///     up to its integer score, the chosen reading and the confidence are the ones <c>Classify</c> returns, and every kind of
    ///     evidence the model has (concept, shared concept, part of speech, structure, lexical, bias) shows up somewhere.
    /// </summary>
    [Fact]
    public void HeteronymClassifier_Explain_EveryAmbiguousForm_TermsSumToTheScoreAndMatchClassify()
    {
        // Arrange: a model with a weight for every feature of every test sentence and every candidate (positive, negative and
        // none), and a shared prior for every concept of every sentence and every role, so that all kinds of terms occur
        var inventory = ReadingInventory.Default;
        var catalog = ConceptCatalog.Embedded;
        string[] templates = ["We saw the {0} there .", "He will {0} it very well ."];
        var work = new List<(int Form, ContextToken[] Context, int Target, string Text)>();
        for (var form = 0; form < inventory.FormCount; form++)
        {
            if (inventory.GetCandidates(form).Length < 2)
            {
                continue;
            }

            var word = inventory.FormAt(form);
            foreach (var template in templates)
            {
                var text = string.Format(CultureInfo.InvariantCulture, template, word);
                var (context, words) = HeteronymFixtureModel.Describe(text);
                var target = Array.FindIndex(words, candidate => candidate.Equals(word, StringComparison.OrdinalIgnoreCase));
                if (target >= 0)
                {
                    work.Add((form, context, target, text));
                }
            }
        }

        Assert.True(work.Count > 400, "The inventory should give hundreds of ambiguous test sentences.");
        var weights = new Dictionary<(int Group, uint Key, int Reading), short>();
        var prior = new Dictionary<(string Role, uint Key), short>();
        var features = new uint[HeteronymFeatureExtractor.MaxFeatures];
        foreach (var item in work)
        {
            HeteronymFeatureExtractor.Extract(item.Context, item.Target, catalog, features, out var legacy, out var count);
            var candidates = inventory.GetCandidates(item.Form).ToArray();
            for (var f = 0; f < count; f++)
            {
                for (var k = 0; k < candidates.Length; k++)
                {
                    var weight = (short)((((f * 7) + (k * 13)) % 41 - 20) * 3);
                    if (weight != 0)
                    {
                        weights[(inventory.GroupOf(candidates[k]), features[f], candidates[k])] = weight;
                    }

                    if (f >= legacy)
                    {
                        prior[(inventory.RoleOf(candidates[k]), features[f])] = (short)(8 * (((f + k) % 5) + 1));
                    }
                }
            }
        }

        var groups = weights.Keys
            .Select(slot => slot.Group)
            .Distinct()
            .Order()
            .Select(group =>
            {
                var readings = Enumerable.Range(0, inventory.ReadingCount).Where(reading => inventory.GroupOf(reading) == group).ToArray();
                return new ModelGroupInput(
                    [.. readings.Select(inventory.ReadingIdAt)],
                    weights
                        .Where(pair => pair.Key.Group == group)
                        .Select(pair => new ModelWeightInput(pair.Key.Key, Array.IndexOf(readings, pair.Key.Reading), pair.Value))
                        .ToList());
            })
            .ToList();
        const float temperature = 20f;
        var model = HeteronymModel.Load(HeteronymModelWriter.Compile(
            inventory.Version,
            temperature,
            Scale,
            groups,
            prior.Select(pair => new ModelPriorInput(pair.Key.Role, pair.Key.Key, pair.Value)).ToList()));
        var classifier = new HeteronymClassifier(inventory, model);
        var scale = (double)Scale * temperature;
        var kinds = new HashSet<ContributionKind>();

        // Act / Assert: every sentence
        foreach (var item in work)
        {
            var prediction = classifier.Classify(item.Context, item.Target, item.Form);
            var explanation = classifier.Explain(item.Context, item.Target, item.Form, item.Text);

            // The decision is the one Classify makes
            Assert.Equal(prediction.ReadingIndex, explanation.ReadingIndex);
            Assert.Equal(inventory.ReadingIdAt(prediction.ReadingIndex), explanation.ReadingId);
            Assert.Equal(prediction.Confidence, explanation.Confidence);
            Assert.Equal(inventory.GetCandidates(item.Form).ToArray(), explanation.Candidates.Select(candidate => candidate.ReadingIndex).ToArray());

            // Each candidate's terms add up to its score, and the scores give the confidence of Classify
            var best = explanation.Candidates.Max(candidate => candidate.Score);
            var softmax = explanation.Candidates.Sum(candidate => Math.Exp((candidate.Score - best) / scale));
            Assert.Equal(prediction.Confidence, 1.0 / softmax, 12);
            Assert.Equal(best, explanation.Winner.Score);
            foreach (var candidate in explanation.Candidates)
            {
                Assert.Equal(candidate.Score, candidate.Contributions.Sum(term => term.Score));
                Assert.Equal(candidate.Contributions.Count, candidate.Contributions.Select(term => (term.Kind, term.Name)).Distinct().Count());
                foreach (var term in candidate.Contributions)
                {
                    Assert.NotEqual(0, term.Score);
                    Assert.False(string.IsNullOrWhiteSpace(term.Name));
                    Assert.Equal(candidate.ReadingIndex, term.ReadingIndex);
                    Assert.Equal(term.Score / scale, term.LogOdds);
                    kinds.Add(term.Kind);
                }
            }

            Assert.Equal(explanation.Winner.Score - explanation.RunnerUp!.Score, explanation.Margin);
            Assert.True(explanation.Margin >= 0);
        }

        Assert.Superset(new HashSet<ContributionKind>
        {
            ContributionKind.Concept,
            ContributionKind.SharedConcept,
            ContributionKind.Pos,
            ContributionKind.Structure,
            ContributionKind.Lexical,
            ContributionKind.Bias,
        }, kinds);
    }

    /// <summary>
    ///     Proves the names: a model trained on the record examples explains <i>They will record the meeting.</i> with the
    ///     per-word bias, the words around the target, the bag of content words, the structure and tag features, and the named
    ///     concepts that hold, each under its kind.
    /// </summary>
    [Fact]
    public void HeteronymClassifier_Explain_RecordModelWithText_NamesEveryKindOfFeature()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var catalog = ConceptCatalog.Embedded;
        var classifier = RecordClassifier();
        const string sentence = "They will record the meeting.";
        var (context, words) = HeteronymFixtureModel.Describe(sentence);
        var target = Array.FindIndex(words, word => word.Equals("record", StringComparison.Ordinal));
        Assert.True(inventory.TryFindForm("record", out var form));

        // Act
        var explanation = classifier.Explain(context, target, form, sentence);

        // Assert: the verb reading, trained on exactly this sentence, has a term for every feature of it
        Assert.Equal("record.verb", explanation.ReadingId);
        var terms = explanation.Winner.Contributions.ToDictionary(term => term.Name, term => term.Kind);
        Assert.Equal(ContributionKind.Bias, terms["per-word bias"]);
        foreach (var name in new[]
        {
            "target=record", "word[-1]=will", "word[+1]=the", "bigram[-2,-1]=they will", "surround[-1,+1]=will _ the",
            "word[-1]+target=will record", "bag: meeting",
        })
        {
            Assert.Equal(ContributionKind.Lexical, terms[name]);
        }

        foreach (var name in new[] { "target shape=lower", "target suffix-1=d", "class[-1]=modal", "words before=2", "punct[+1]=none", "words follow" })
        {
            Assert.Equal(ContributionKind.Structure, terms[name]);
        }

        Assert.Contains(explanation.Winner.Contributions, term => term.Kind == ContributionKind.Pos && term.Name.StartsWith("target tag ", StringComparison.Ordinal));
        Assert.Contains(explanation.Winner.Contributions, term => term.Kind == ContributionKind.Pos && term.Name.StartsWith("tag[-1]=", StringComparison.Ordinal));
        var concepts = explanation.Winner.Contributions.Where(term => term.Kind == ContributionKind.Concept).Select(term => term.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(concepts);
        Assert.Equal(
            (int)UInt128.PopCount(catalog.Evaluate(context, target)),
            concepts.Length);
        Assert.All(concepts, name => Assert.Contains(catalog.Concepts, concept => concept.Name == name));
        Assert.DoesNotContain(explanation.Winner.Contributions, term => term.Kind is ContributionKind.SharedConcept or ContributionKind.Cue);
    }

    /// <summary>Proves that without the text a name keeps its template and offset, and a text that does not belong to the tokens is ignored, never shown wrongly.</summary>
    [Fact]
    public void HeteronymClassifier_Explain_WithoutTextOrWithForeignText_NamesKeepTemplateAndOffset()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var classifier = RecordClassifier();
        const string sentence = "They will record the meeting.";
        var (context, words) = HeteronymFixtureModel.Describe(sentence);
        var target = Array.FindIndex(words, word => word.Equals("record", StringComparison.Ordinal));
        Assert.True(inventory.TryFindForm("record", out var form));
        var foreign = new string('x', sentence.Length);

        // Act
        var plain = classifier.Explain(context, target, form);
        var wrong = classifier.Explain(context, target, form, foreign);

        // Assert
        var names = plain.Winner.Contributions.Select(term => term.Name).ToArray();
        Assert.Contains("word[-1]", names);
        Assert.Contains("target", names);
        Assert.Contains("target suffix-1", names);
        Assert.Contains("per-word bias", names);
        Assert.Contains("word[+1]", names);
        Assert.DoesNotContain("word[-1]=will", names);
        Assert.Contains(names, name => name.StartsWith("bag word ", StringComparison.Ordinal));
        Assert.Equal(names, wrong.Winner.Contributions.Select(term => term.Name).ToArray());
    }

    /// <summary>Proves a curated cue is a term of its own, named and exact: the adjective cue adds its integer bonus to the adjective reading only, and the model's bias stays a term of the other reading.</summary>
    [Fact]
    public void HeteronymClassifier_Explain_AdjectiveCue_IsATermOfTheAdjectiveReading()
    {
        // Arrange: the model leans to the time reading by a quarter of the cue's odds
        const string sentence = "very minute and clear";
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, ["ADV", "ADJ", "CCONJ", "ADJ"], "minute");
        var margin = (short)(Scale * HeteronymClassifier.AdjectiveCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "minute.time", margin)]);
        var bonus = (int)Math.Round(Scale * HeteronymClassifier.AdjectiveCueLogOdds, MidpointRounding.AwayFromZero);

        // Act
        var explanation = classifier.Explain(context, target, form, sentence);

        // Assert
        Assert.Equal("minute.tiny", explanation.ReadingId);
        var tiny = explanation.Winner;
        var time = explanation.RunnerUp!;
        Assert.Equal("minute.time", time.ReadingId);
        Assert.Contains(tiny.Contributions, term => term.Kind == ContributionKind.Cue && term.Name == "cue: adjective" && term.Score == bonus);
        Assert.Equal(bonus / (double)Scale, tiny.Contributions.Single(term => term.Kind == ContributionKind.Cue).LogOdds, 12);
        Assert.DoesNotContain(time.Contributions, term => term.Kind == ContributionKind.Cue);
        Assert.Contains(time.Contributions, term => term.Kind == ContributionKind.Bias && term.Name == "per-word bias" && term.Score == margin);
        Assert.Equal(bonus - margin, explanation.Margin);
        Assert.Equal((double)Scale, explanation.ScoreScale);
    }

    /// <summary>Proves a context cue is named after the reading it acts on and scaled like every other cue: the material cue of the metal <i>lead</i> adds 3.0 log-odds.</summary>
    [Fact]
    public void HeteronymClassifier_Explain_ContextCue_NamesTheReadingAndScalesTheLogOdds()
    {
        // Arrange
        const string sentence = "the lead pipe leaked";
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, ["DET", "NOUN", "NOUN", "VERB"], "lead");
        var margin = (short)(Scale * HeteronymClassifier.LeadMetalCueLogOdds / 4);
        var (_, classifier) = Create([BiasWeight(inventory, "lead.guide", margin)]);

        // Act
        var explanation = classifier.Explain(context, target, form, sentence);

        // Assert: the metal has the cue as its only term; the guide has its bias
        Assert.Equal("lead.metal", explanation.ReadingId);
        var cue = Assert.Single(explanation.Winner.Contributions);
        Assert.Equal(new FeatureContribution(ContributionKind.Cue, "cue: context (lead.metal)", explanation.ReadingIndex, 192, 3.0), cue);
        var bias = Assert.Single(explanation.RunnerUp!.Contributions);
        Assert.Equal(ContributionKind.Bias, bias.Kind);
        Assert.Equal(margin, bias.Score);
        Assert.Equal(192 - margin, explanation.Margin);
    }

    /// <summary>Proves the shared prior is listed per concept and per role: every active concept is a term of the candidate whose role has a weight for it, and only of that candidate.</summary>
    [Fact]
    public void HeteronymClassifier_Explain_SharedPrior_ListsEachConceptOfTheRole()
    {
        // Arrange: the prior favors the verb role for every concept that holds, as in the classification test of the prior
        var inventory = ReadingInventory.Default;
        var catalog = ConceptCatalog.Embedded;
        var (context, target, form) = Prepare(inventory, "I want to record it .", "record");
        var features = new uint[HeteronymFeatureExtractor.MaxFeatures];
        HeteronymFeatureExtractor.Extract(context, target, catalog, features, out var legacy, out var count);
        var prior = features[legacy..count].Select(key => new ModelPriorInput("verb", key, 64)).ToList();
        var model = HeteronymModel.Load(HeteronymModelWriter.Compile(inventory.Version, 1f, Scale, [NamedGroup(inventory, "record.verb")], prior));
        var classifier = new HeteronymClassifier(inventory, model);
        var activeBits = catalog.Evaluate(context, target);
        var active = Enumerable.Range(0, catalog.Count).Where(index => ((activeBits >> index) & UInt128.One) == UInt128.One).Select(index => catalog.Concepts[index].Name).Order(StringComparer.Ordinal).ToArray();

        // Act
        var explanation = classifier.Explain(context, target, form, "I want to record it .");

        // Assert
        Assert.Equal("record.verb", explanation.ReadingId);
        Assert.Equal(count - legacy, explanation.Winner.Contributions.Count);
        Assert.All(explanation.Winner.Contributions, term =>
        {
            Assert.Equal(ContributionKind.SharedConcept, term.Kind);
            Assert.Equal(64, term.Score);
        });
        Assert.Equal(
            active.Select(name => $"{name} (shared prior, role verb)").ToArray(),
            explanation.Winner.Contributions.Select(term => term.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Empty(explanation.RunnerUp!.Contributions);
        Assert.Equal((count - legacy) * 64, explanation.Margin);
    }

    /// <summary>Proves the runner-up and the margin helper: the winner minus the runner-up by named term, the largest first, the rest combined, adding up to the margin exactly.</summary>
    [Fact]
    public void HeteronymClassifier_Explain_RunnerUpAndMarginTerms_BreakTheMarginDown()
    {
        // Arrange: a bias of 35 for the time reading, the cue of 141 for the tiny one (margin 106)
        const string sentence = "very minute and clear";
        var inventory = ReadingInventory.Default;
        var (context, target, form) = PrepareTagged(inventory, sentence, ["ADV", "ADJ", "CCONJ", "ADJ"], "minute");
        var (_, classifier) = Create([BiasWeight(inventory, "minute.time", 35)]);

        // Act
        var explanation = classifier.Explain(context, target, form, sentence);
        var all = explanation.GetMarginTerms(10);
        var topOne = explanation.GetMarginTerms(1);
        var none = explanation.GetMarginTerms(0);

        // Assert
        Assert.Equal(106, explanation.Margin);
        Assert.Equal(explanation.Candidates.First(candidate => candidate.ReadingIndex == explanation.RunnerUpIndex), explanation.RunnerUp);
        Assert.Equal([new MarginTerm(ContributionKind.Cue, "cue: adjective", 141), new MarginTerm(ContributionKind.Bias, "per-word bias", -35)], all);
        Assert.Equal([new MarginTerm(ContributionKind.Cue, "cue: adjective", 141), new MarginTerm(null, HeteronymExplanation.OtherName, -35)], topOne);
        Assert.Equal([new MarginTerm(null, HeteronymExplanation.OtherName, 106)], none);
        Assert.Equal(explanation.Margin, topOne.Sum(term => term.Score));
        Assert.Throws<ArgumentOutOfRangeException>(() => explanation.GetMarginTerms(-1));
    }

    /// <summary>Proves an exact tie is explained as a tie: the first candidate wins, the runner-up is the next one, the margin is 0 and no term is listed.</summary>
    [Fact]
    public void HeteronymClassifier_Explain_NoWeights_IsATieWithNoTerms()
    {
        // Arrange
        var (inventory, classifier) = Create([]);
        var (context, target, form) = Prepare(inventory, "I want to record it .", "record");

        // Act
        var explanation = classifier.Explain(context, target, form);

        // Assert
        Assert.Equal("record.noun", explanation.ReadingId);
        Assert.Equal("record.verb", inventory.ReadingIdAt(explanation.RunnerUpIndex));
        Assert.Equal(0, explanation.Margin);
        Assert.Equal(0.5, explanation.Confidence, 12);
        Assert.All(explanation.Candidates, candidate =>
        {
            Assert.Equal(0, candidate.Score);
            Assert.Equal(0.5, candidate.Probability, 12);
            Assert.Empty(candidate.Contributions);
        });
        Assert.Empty(explanation.GetMarginTerms(5));
    }

    /// <summary>Proves a form with one candidate is explained without the model: one candidate, score 0, confidence 1, no runner-up, no terms.</summary>
    [Fact]
    public void HeteronymClassifier_Explain_SingleCandidateForm_HasNoRunnerUpAndNoTerms()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var form = Enumerable.Range(0, inventory.FormCount).First(f => inventory.GetCandidates(f).Length == 1);
        var word = inventory.FormAt(form);
        var (context, target, formIndex) = Prepare(inventory, $"We saw the {word} there .", word);
        var (_, classifier) = Create([]);

        // Act
        var explanation = classifier.Explain(context, target, formIndex);

        // Assert
        Assert.Equal(inventory.GetCandidates(form)[0], explanation.ReadingIndex);
        Assert.Equal(1.0, explanation.Confidence);
        Assert.Equal(-1, explanation.RunnerUpIndex);
        Assert.Null(explanation.RunnerUp);
        Assert.Equal(0, explanation.Margin);
        var only = Assert.Single(explanation.Candidates);
        Assert.Equal(0, only.Score);
        Assert.Empty(only.Contributions);
        Assert.Empty(explanation.GetMarginTerms(3));
    }

    /// <summary>Proves a target outside the sentence is rejected for an ambiguous and a single-candidate form, like <c>Classify</c> does.</summary>
    /// <param name="singleCandidate">Whether to use a single-candidate form.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeteronymClassifier_Explain_TargetOutsideSentence_ThrowsArgumentOutOfRangeException(bool singleCandidate)
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var form = Enumerable.Range(0, inventory.FormCount).First(f => (inventory.GetCandidates(f).Length == 1) == singleCandidate);
        var word = inventory.FormAt(form);
        var (context, _, _) = Prepare(inventory, $"We saw the {word} there .", word);
        var (_, classifier) = Create([]);

        // Act / Assert
        Assert.Equal("target", Assert.Throws<ArgumentOutOfRangeException>(() => classifier.Explain(context, -1, form)).ParamName);
        Assert.Equal("target", Assert.Throws<ArgumentOutOfRangeException>(() => classifier.Explain(context, context.Length, form)).ParamName);
    }

    /// <summary>Proves an explanation is not a classification: the observer is not called, so a canceling test or counter sees only real classifications.</summary>
    [Fact]
    public void HeteronymClassifier_Explain_Observer_IsNotCalled()
    {
        // Arrange
        var counts = new List<int>();
        var (inventory, classifier) = Create([], observer: counts.Add);
        var (context, target, form) = Prepare(inventory, "I want to record it .", "record");

        // Act
        classifier.Explain(context, target, form);
        classifier.Classify(context, target, form);

        // Assert
        Assert.Equal([1], counts);
    }

    /// <summary>Proves the classification still allocates nothing now that its scoring is shared with the explanation: no byte is allocated over many calls of an ambiguous form.</summary>
    [Fact]
    public void HeteronymClassifier_Classify_AmbiguousForm_AllocatesNothing()
    {
        // Arrange: a trained model, a cue-free sentence and warm-up calls so that one-time initialization is not counted
        var inventory = ReadingInventory.Default;
        var classifier = RecordClassifier();
        var (context, words) = HeteronymFixtureModel.Describe("They will record the meeting.");
        var target = Array.FindIndex(words, word => word.Equals("record", StringComparison.Ordinal));
        Assert.True(inventory.TryFindForm("record", out var form));
        for (var i = 0; i < 5; i++)
        {
            classifier.Classify(context, target, form);
        }

        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            classifier.Classify(context, target, form);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert
        Assert.Equal(0, allocated);
    }

    /// <summary>Proves explanations are thread-safe and deterministic: many threads explaining the same contexts get the single-threaded explanation, term for term.</summary>
    [Fact]
    public async Task HeteronymClassifier_Explain_ConcurrentCallers_GetSingleThreadedExplanations()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var classifier = RecordClassifier();
        string[] sentences = ["I want to record a record.", "They will record the meeting.", "This record is old."];
        var work = sentences
            .Select(sentence =>
            {
                var (context, words) = HeteronymFixtureModel.Describe(sentence);
                var target = Array.FindIndex(words, word => word.Equals("record", StringComparison.OrdinalIgnoreCase));
                Assert.True(inventory.TryFindForm("record", out var form));
                return (sentence, context, target, form);
            })
            .ToArray();
        var expected = work.Select(item => Project(classifier.Explain(item.context, item.target, item.form, item.sentence))).ToArray();

        // Act: 8 threads, 50 rounds each
        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(
            () =>
            {
                for (var round = 0; round < 50; round++)
                {
                    for (var i = 0; i < work.Length; i++)
                    {
                        if (Project(classifier.Explain(work[i].context, work[i].target, work[i].form, work[i].sentence)) != expected[i])
                        {
                            return false;
                        }
                    }
                }

                return true;
            },
            TestContext.Current.CancellationToken)).ToArray();
        var results = await Task.WhenAll(tasks);

        // Assert
        Assert.All(results, Assert.True);
        Assert.All(expected, text => Assert.Contains("record.", text, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Builds a classifier over the model trained on the record examples.
    /// </summary>
    /// <returns>The classifier.</returns>
    private static HeteronymClassifier RecordClassifier() =>
        new(ReadingInventory.Default, HeteronymModel.Load(HeteronymFixtureModel.Build(HeteronymFixtureModel.RecordExamples)));

    /// <summary>
    ///     Flattens an explanation to a string that is equal exactly when the explanations are.
    /// </summary>
    /// <param name="explanation">The explanation.</param>
    /// <returns>The text.</returns>
    private static string Project(HeteronymExplanation explanation)
    {
        var text = new System.Text.StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{explanation.ReadingId}|{explanation.RunnerUpIndex}|{explanation.Margin}|{explanation.Confidence:R};");
        foreach (var candidate in explanation.Candidates)
        {
            text.Append(CultureInfo.InvariantCulture, $"{candidate.ReadingId}:{candidate.Score}:{candidate.Probability:R}:");
            foreach (var term in candidate.Contributions)
            {
                text.Append(CultureInfo.InvariantCulture, $"{term.Kind}|{term.Name}|{term.Score},");
            }

            text.Append(';');
        }

        return text.ToString();
    }

    /// <summary>
    ///     Builds a tagged context from a sentence of space-separated tokens and finds the target word.
    /// </summary>
    /// <param name="inventory">The inventory.</param>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="tags">The Universal Dependencies tag of each token.</param>
    /// <param name="word">The target word.</param>
    /// <returns>The context, the target index and the target's form index.</returns>
    private static (ContextToken[] Context, int Target, int Form) PrepareTagged(ReadingInventory inventory, string sentence, string[] tags, string word)
    {
        var parts = sentence.Split(' ');
        Assert.Equal(parts.Length, tags.Length);
        var starts = new List<int>();
        var offset = 0;
        foreach (var part in parts)
        {
            starts.Add(offset);
            offset += part.Length + 1;
        }

        var context = parts.Select((part, i) => HeteronymContext.Create(sentence, starts[i], part.Length, tags[i], 1.0)).ToArray();
        var target = Array.IndexOf(parts, word);
        Assert.True(target >= 0);
        Assert.True(inventory.TryFindForm(word, out var form));
        return (context, target, form);
    }
    /// <summary>
    ///     Builds an inventory and a classifier over a model made of weights.
    /// </summary>
    /// <param name="weights">The (reading id, feature key, weight) triples; a reading's weights go to the model group of its headword.</param>
    /// <param name="temperature">The calibration temperature.</param>
    /// <param name="observer">An optional classification observer.</param>
    /// <returns>The default inventory and the classifier.</returns>
    private static (ReadingInventory Inventory, HeteronymClassifier Classifier) Create(IEnumerable<(string ReadingId, uint Key, short Weight)> weights, float temperature = 1f, Action<int>? observer = null)
    {
        var inventory = ReadingInventory.Default;
        var groups = weights
            .GroupBy(weight =>
            {
                Assert.True(inventory.TryGetReadingIndex(weight.ReadingId, out var index));
                return inventory.GroupOf(index);
            })
            .Select(group =>
            {
                var readings = Enumerable.Range(0, inventory.ReadingCount).Where(reading => inventory.GroupOf(reading) == group.Key).Select(inventory.ReadingIdAt).ToArray();
                return new ModelGroupInput(readings, group.Select(weight => new ModelWeightInput(weight.Key, Array.IndexOf(readings, weight.ReadingId), weight.Weight)).ToList());
            })
            .ToList();
        var model = HeteronymModel.Load(HeteronymModelWriter.Compile(inventory.Version, temperature, Scale, groups, []));
        return (inventory, new HeteronymClassifier(inventory, model, observer));
    }

    /// <summary>
    ///     Names every reading of the headword group of a reading in a model, without a weight for any of them.
    /// </summary>
    /// <param name="inventory">The inventory.</param>
    /// <param name="readingId">A reading of the group.</param>
    /// <returns>The group input: all readings of the group, no weights.</returns>
    private static ModelGroupInput NamedGroup(ReadingInventory inventory, string readingId)
    {
        Assert.True(inventory.TryGetReadingIndex(readingId, out var index));
        var group = inventory.GroupOf(index);
        return new ModelGroupInput([.. Enumerable.Range(0, inventory.ReadingCount).Where(reading => inventory.GroupOf(reading) == group).Select(inventory.ReadingIdAt)], []);
    }

    /// <summary>
    ///     Gives the bias feature of a reading a weight: the one feature every sentence has, in the dictionary of the reading's headword.
    /// </summary>
    /// <param name="inventory">The inventory.</param>
    /// <param name="readingId">The reading id.</param>
    /// <param name="weight">The weight.</param>
    /// <returns>The (reading id, key, weight) triple.</returns>
    private static (string ReadingId, uint Key, short Weight) BiasWeight(ReadingInventory inventory, string readingId, short weight)
    {
        Assert.True(inventory.TryGetReadingIndex(readingId, out _));
        return (readingId, FeatureHashing.Feature(0, 0, 0), weight);
    }

    /// <summary>
    ///     Builds an untagged context from a sentence of space-separated tokens and finds the target word.
    /// </summary>
    /// <param name="inventory">The inventory.</param>
    /// <param name="sentence">The space-separated tokens.</param>
    /// <param name="word">The target word.</param>
    /// <returns>The context, the target index and the target's form index.</returns>
    private static (ContextToken[] Context, int Target, int Form) Prepare(ReadingInventory inventory, string sentence, string word)
    {
        var parts = sentence.Split(' ');
        var starts = new List<int>();
        var offset = 0;
        foreach (var part in parts)
        {
            starts.Add(offset);
            offset += part.Length + 1;
        }

        var context = parts.Select((part, i) => HeteronymContext.Create(sentence, starts[i], part.Length, null, 0)).ToArray();
        var target = Array.IndexOf(parts, word);
        Assert.True(target >= 0);
        Assert.True(inventory.TryFindForm(word, out var form));
        return (context, target, form);
    }
}
