using System.Collections.Concurrent;
using DemaConsulting.Speech.Onnx.Kokoro.ModelManagementSubsystem;
using DemaConsulting.Speech.Onnx.Kokoro.SynthesisSubsystem;
using DemaConsulting.Speech.Onnx.Kokoro.Tests.ModelManagementSubsystem;
using DemaConsulting.Speech.SynthesisSubsystem;
using Microsoft.ML.OnnxRuntime;
using ProductionKokoroModel = DemaConsulting.Speech.Onnx.Kokoro.ModelManagementSubsystem.OnnxKokoroEnglishSynthesisModel;

namespace DemaConsulting.Speech.Onnx.Kokoro.Tests.SynthesisSubsystem;

/// <summary>
///     Behavior tests for <see cref="OnnxKokoroSynthesisEngine"/>: constructor argument validation,
///     the zero-token short-circuit, the disposed-engine guard, style-vector selection, the annotated
///     path and the split of text that exceeds the model's token limit, and
///     <see cref="OnnxKokoroSynthesisEngine.RunProbeInference"/>'s successful-probe path - all against a
///     tiny, hand-built ONNX test fixture (<c>TestData/fake-kokoro-model.onnx</c>) whose single node
///     forwards its <c>style</c> input straight through as the output, never the real ~88 MiB
///     production model.
/// </summary>
public sealed class OnnxKokoroSynthesisEngineTests
{
    private static readonly string FixtureModelPath = Path.Combine(AppContext.BaseDirectory, "TestData", "fake-kokoro-model.onnx");

    /// <summary>
    ///     Proves that the constructor throws <see cref="ArgumentNullException"/> for each
    ///     individually-null required parameter.
    /// </summary>
    [Fact]
    public void Constructor_NullSession_ThrowsArgumentNullException()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new OnnxKokoroSynthesisEngine(
            null!,
            NewPipeline(),
            SingleVoiceStyles()));
    }

    /// <summary>
    ///     Proves that the constructor throws <see cref="ArgumentNullException"/> for a null
    ///     phoneme pipeline.
    /// </summary>
    [Fact]
    public void Constructor_NullPipeline_ThrowsArgumentNullException()
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new OnnxKokoroSynthesisEngine(
            session,
            null!,
            SingleVoiceStyles()));
    }

    /// <summary>
    ///     Proves that the constructor throws <see cref="ArgumentNullException"/> for a null
    ///     voice-styles dictionary.
    /// </summary>
    [Fact]
    public void Constructor_NullVoiceStyles_ThrowsArgumentNullException()
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new OnnxKokoroSynthesisEngine(
            session,
            NewPipeline(),
            null!));
    }

    /// <summary>
    ///     Proves that the constructor throws <see cref="ArgumentException"/> for an empty
    ///     voice-styles dictionary, since <see cref="OnnxKokoroSynthesisEngine"/> cannot select a
    ///     fallback voice with no voices supplied at all.
    /// </summary>
    [Fact]
    public void Constructor_EmptyVoiceStyles_ThrowsArgumentException()
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);

        // Act & Assert
        Assert.Throws<ArgumentException>(() => new OnnxKokoroSynthesisEngine(
            session,
            NewPipeline(),
            new Dictionary<int, float[]>()));
    }

    /// <summary>
    ///     Proves that <see cref="ISynthesisBackend.SampleRate"/> is Kokoro's own fixed 24000 Hz
    ///     output rate.
    /// </summary>
    [Fact]
    public void SampleRate_IsAlways24000()
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);
        ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());

        // Act & Assert
        Assert.Equal(24000, engine.SampleRate);
    }

    /// <summary>
    ///     Proves that <see cref="OnnxKokoroSynthesisEngine.Generate"/> short-circuits to an empty
    ///     <see cref="BackendAudio"/>, never running the ONNX graph at all, when the text has nothing
    ///     to say (empty, or only a character the voice has no sound for).
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("\U0001F600")]
    public void SynthesisSubsystem_TextWithoutSounds_ReturnsEmptyAudio(string text)
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);
        using ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());

        // Act
        var audio = engine.Generate(text, 1.0f, speakerId: 0);

        // Assert
        Assert.Empty(audio.Samples);
        Assert.Equal(24000, audio.SampleRate);
    }

    /// <summary>
    ///     Proves that a word absent from the dictionary is still spoken (never silently dropped).
    /// </summary>
    [Fact]
    public void SynthesisSubsystem_UnknownWord_IsStillSpoken()
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);
        using ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());

        // Act
        var audio = engine.Generate("notarealenglishwordxyz", 1.0f, speakerId: 0);

        // Assert
        Assert.NotEmpty(audio.Samples);
    }

    /// <summary>
    ///     Proves that <see cref="OnnxKokoroSynthesisEngine.Generate"/> throws
    ///     <see cref="ArgumentNullException"/> for a null text argument, before attempting any
    ///     phonemization.
    /// </summary>
    [Fact]
    public void Generate_NullText_ThrowsArgumentNullException()
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);
        using ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => engine.Generate(null!, 1.0f, speakerId: 0));
    }

    /// <summary>
    ///     Proves that <see cref="OnnxKokoroSynthesisEngine.Generate"/> throws
    ///     <see cref="ObjectDisposedException"/> once this engine has been disposed, rather than
    ///     running against a disposed native session.
    /// </summary>
    [Fact]
    public void Generate_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        var session = new InferenceSession(FixtureModelPath);
        ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());
        engine.Dispose();

        // Act & Assert
        Assert.Throws<ObjectDisposedException>(() => engine.Generate("cat", 1.0f, speakerId: 0));
    }

    /// <summary>
    ///     Proves that disposing this engine twice is a harmless no-op, matching
    ///     <see cref="IDisposable"/>'s standard idempotency contract.
    /// </summary>
    [Fact]
    public void Dispose_CalledTwice_DoesNotThrow()
    {
        // Arrange
        var session = new InferenceSession(FixtureModelPath);
        ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());

        // Act
        engine.Dispose();
        var exception = Record.Exception(engine.Dispose);

        // Assert
        Assert.Null(exception);
    }

    /// <summary>
    ///     Proves that <see cref="OnnxKokoroSynthesisEngine.RunProbeInference"/> runs its
    ///     representative inference successfully, without throwing, against a session that can
    ///     actually run the graph - the "candidate accepted" path
    ///     <see cref="Onnx.OnnxRuntimeSubsystem.OnnxExecutionProviderSelector.Create"/> relies on.
    /// </summary>
    [Fact]
    public void RunProbeInference_RunnableSession_DoesNotThrow()
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);

        // Act
        var exception = Record.Exception(() => OnnxKokoroSynthesisEngine.RunProbeInference(session));

        // Assert
        Assert.Null(exception);
    }

    /// <summary>
    ///     Proves that <see cref="OnnxKokoroSynthesisEngine.Generate"/> selects the style-vector row
    ///     indexed by the utterance's phoneme-token count. The fixture model forwards the style
    ///     input as its output, and each synthetic row is filled with its own row index.
    /// </summary>
    [Fact]
    public void Generate_MultiRowVoice_SelectsRowByTokenCount()
    {
        // Arrange
        var pipeline = NewPipeline();
        var tokenCount = Assert.Single(pipeline.ToTokenIds("cat", null)).Count;
        using var session = new InferenceSession(FixtureModelPath);
        using ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(
            session,
            pipeline,
            new Dictionary<int, float[]> { [0] = BuildRowIndexedVoice(rowCount: tokenCount + 3) });

        // Act
        var audio = engine.Generate("cat", 1.0f, speakerId: 0);

        // Assert
        Assert.All(audio.Samples, sample => Assert.Equal((float)tokenCount, sample));
    }

    /// <summary>
    ///     Proves that <see cref="OnnxKokoroSynthesisEngine.Generate"/> clamps to the voice's last
    ///     style-vector row when the utterance is longer than the voice's row count.
    /// </summary>
    [Fact]
    public void Generate_ShortVoice_ClampsToLastRow()
    {
        // Arrange
        var pipeline = NewPipeline();
        var tokenCount = Assert.Single(pipeline.ToTokenIds("cat", null)).Count;
        using var session = new InferenceSession(FixtureModelPath);
        using ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(
            session,
            pipeline,
            new Dictionary<int, float[]> { [0] = BuildRowIndexedVoice(rowCount: tokenCount) });

        // Act
        var audio = engine.Generate("cat", 1.0f, speakerId: 0);

        // Assert
        Assert.All(audio.Samples, sample => Assert.Equal((float)(tokenCount - 1), sample));
    }

    /// <summary>
    ///     Proves that <see cref="OnnxKokoroSynthesisEngine.Generate"/> falls back to the first
    ///     available voice, rather than throwing, for an unrecognized speaker id.
    /// </summary>
    [Fact]
    public void Generate_UnknownSpeakerId_FallsBackToFirstVoice()
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);
        using ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(
            session,
            NewPipeline(),
            new Dictionary<int, float[]> { [3] = Enumerable.Repeat(7.0f, 256).ToArray() });

        // Act
        var audio = engine.Generate("cat", 1.0f, speakerId: 99);

        // Assert
        Assert.NotEmpty(audio.Samples);
        Assert.All(audio.Samples, sample => Assert.Equal(7.0f, sample));
    }

    /// <summary>
    ///     Proves that the annotated path speaks the text with the annotations: a replacement annotation changes
    ///     what is phonemized, so the style row chosen by the token count differs from the plain call.
    /// </summary>
    [Fact]
    public void SynthesisSubsystem_AnnotatedReplacement_IsSpokenAsReplaced()
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);
        using var annotatedEngine = new OnnxKokoroSynthesisEngine(
            session,
            NewPipeline(),
            new Dictionary<int, float[]> { [0] = BuildRowIndexedVoice(rowCount: 400) });
        var annotations = new[] { new SegmentAnnotation(0, 4, "en.norm", "twenty twenty-six") };

        // Act
        var plain = annotatedEngine.Generate("2026", 1.0f, speakerId: 0);
        var annotated = annotatedEngine.GenerateAnnotated("2026", annotations, 1.0f, speakerId: 0);

        // Assert: the replacement is much longer than four digits spoken one by one
        Assert.NotEmpty(plain.Samples);
        Assert.NotEmpty(annotated.Samples);
        Assert.True(annotated.Samples[0] > plain.Samples[0], "The annotated text should phonemize to more tokens.");
    }

    /// <summary>
    ///     Proves that the annotated path speaks the reading the model's text analysis chose for a heteronym:
    ///     the adjective <c>separate</c> has fewer sounds than the verb reading the plain call uses, so the
    ///     style row chosen by the token count differs.
    /// </summary>
    [Fact]
    public void SynthesisSubsystem_AnnotatedHeteronym_IsSpokenWithTheChosenReading()
    {
        // Arrange
        const string text = "A separate room.";
        var analysis = new ProductionKokoroModel().TextAnalyzer!.Analyze(text, CancellationToken.None);
        using var session = new InferenceSession(FixtureModelPath);
        using var engine = new OnnxKokoroSynthesisEngine(
            session,
            NewPipeline(),
            new Dictionary<int, float[]> { [0] = BuildRowIndexedVoice(rowCount: 400) });

        // Act
        var plain = engine.Generate(text, 1.0f, speakerId: 0);
        var annotated = engine.GenerateAnnotated(text, analysis.Annotations, 1.0f, speakerId: 0);

        // Assert
        Assert.True(annotated.Samples[0] < plain.Samples[0], "The adjective reading has fewer sounds than the verb reading.");
    }

    /// <summary>
    ///     Proves that a segment that phonemizes to more tokens than the model accepts is spoken in parts rather
    ///     than truncated: every part is one run of the graph (the fixture returns one style row per run).
    /// </summary>
    [Fact]
    public void SynthesisSubsystem_TextBeyondTokenLimit_IsSpokenInSeveralParts()
    {
        // Arrange
        using var session = new InferenceSession(FixtureModelPath);
        using ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());
        var text = string.Join(' ', Enumerable.Repeat("The cat sat on the mat, and the dog barked.", 40));

        // Act
        var audio = engine.Generate(text, 1.0f, speakerId: 0);

        // Assert
        Assert.Equal(0, audio.Samples.Length % 256);
        Assert.True(audio.Samples.Length / 256 >= 3, "About 1,000 tokens need at least three runs of the graph.");
    }

    /// <summary>
    ///     Proves that disposing the engine releases its ONNX Runtime session. The release is observed
    ///     through the session's disposal rather than by running a freed native session.
    /// </summary>
    [Fact]
    public void Dispose_ReleasesSession()
    {
        // Arrange
        var session = new DisposalTrackingInferenceSession(FixtureModelPath);
        ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());

        // Act
        engine.Dispose();

        // Assert
        Assert.True(session.WasDisposed);
    }

    /// <summary>
    ///     Proves a disposal that starts while a synthesis is running waits for it: the running synthesis still returns
    ///     its audio, a synthesis started after the disposal began is refused, and the session is released only after the
    ///     running synthesis has finished, exactly once even though two callers disposed concurrently.
    /// </summary>
    [Fact]
    public async Task Dispose_WhileSynthesisRuns_WaitsForTheRunAndReleasesTheSessionOnce()
    {
        // Arrange: a synthesis held inside the engine, so the overlap with the disposals is deterministic
        var session = new DisposalTrackingInferenceSession(FixtureModelPath);
        var engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());
        var gate = new BlockingAnnotationList();
        var running = Task.Run(() => engine.GenerateAnnotated("cat", gate, 1.0f, speakerId: 0), TestContext.Current.CancellationToken);
        Assert.True(gate.Entered.WaitOne(TimeSpan.FromSeconds(60)));

        // Act: two callers dispose while the synthesis is still running
        var firstDispose = Task.Run(engine.Dispose, TestContext.Current.CancellationToken);
        var secondDispose = Task.Run(engine.Dispose, TestContext.Current.CancellationToken);
        while (Record.Exception(() => engine.Generate("cat", 1.0f, speakerId: 0)) is not ObjectDisposedException)
        {
            Thread.Yield();
        }

        var releasedWhileRunning = session.DisposeCount;
        gate.Release();
        var audio = await running.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        await Task.WhenAll(new List<Task> { firstDispose, secondDispose }).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, releasedWhileRunning);
        Assert.NotEmpty(audio.Samples);
        Assert.Equal(1, session.DisposeCount);
    }

    /// <summary>Proves concurrent disposals release the session exactly once and none of them throws.</summary>
    [Fact]
    public void Dispose_ConcurrentCallers_ReleaseTheSessionOnce()
    {
        // Arrange
        var session = new DisposalTrackingInferenceSession(FixtureModelPath);
        var engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());

        // Act
        var exceptions = new ConcurrentBag<Exception>();
        Parallel.For(0, 16, _ =>
        {
            var exception = Record.Exception(engine.Dispose);
            if (exception is not null)
            {
                exceptions.Add(exception);
            }
        });

        // Assert
        Assert.Empty(exceptions);
        Assert.Equal(1, session.DisposeCount);
    }

    /// <summary>
    ///     Proves synthesis racing a disposal either completes with audio or is refused with
    ///     <see cref="ObjectDisposedException"/>, never anything else, and the session is released exactly once.
    /// </summary>
    [Fact]
    public async Task Generate_ConcurrentWithDispose_CompletesOrThrowsObjectDisposed()
    {
        // Arrange
        var session = new DisposalTrackingInferenceSession(FixtureModelPath);
        var engine = new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());
        using var start = new ManualResetEventSlim(false);
        var outcomes = new ConcurrentBag<object>();
        var workers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            start.Wait();
            for (var i = 0; i < 25; i++)
            {
                try
                {
                    outcomes.Add(engine.Generate("cat", 1.0f, speakerId: 0).Samples.Length);
                }
                catch (Exception exception)
                {
                    outcomes.Add(exception);
                }
            }
        }, TestContext.Current.CancellationToken)).ToList();
        var disposer = Task.Run(() =>
        {
            start.Wait();
            engine.Dispose();
        }, TestContext.Current.CancellationToken);

        // Act
        start.Set();
        await Task.WhenAll(new List<Task>(workers) { disposer }).WaitAsync(TimeSpan.FromSeconds(120), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(200, outcomes.Count);
        Assert.All(outcomes, outcome =>
        {
            if (outcome is int length)
            {
                Assert.True(length > 0);
            }
            else
            {
                Assert.IsType<ObjectDisposedException>(outcome);
            }
        });
        Assert.Equal(1, session.DisposeCount);
    }

    /// <summary>
    ///     Proves that, with a graph that has the <c>max_duration</c> input, the engine caps the final spoken sonorant
    ///     token of a short line at 4 frames and feeds a non-binding ceiling for every other token. The fake graph's
    ///     waveform is the ceiling vector the engine fed (index 0 is the leading pad), so the position is exact; the
    ///     closing punctuation and quotes after the sonorant are skipped.
    /// </summary>
    [Theory]
    [InlineData("Nine.", 1)]
    [InlineData("Morning.", 1)]
    [InlineData("\u201CMorning.\u201D", 2)]
    public void Generate_ModifiedGraphShortSonorantFinalLine_CapsTheFinalSonorantToken(string text, int symbolsAfterTheSonorant)
    {
        // Arrange
        var tokenCount = Assert.Single(NewPipeline().ToTokenIds(text, null)).Count;

        // Act
        var ceilings = Assert.Single(FedCeilings(FakeKokoroGraph.Build(withMaxDuration: true), text));

        // Assert: padded input = leading pad + tokens + trailing pad; the sonorant is the token before the closing symbols
        Assert.Equal(tokenCount + 2, ceilings.Length);
        var cappedIndex = tokenCount - symbolsAfterTheSonorant;
        for (var i = 0; i < ceilings.Length; i++)
        {
            Assert.Equal(i == cappedIndex ? 4L : 1L << 20, ceilings[i]);
        }
    }

    /// <summary>
    ///     Proves that a short line that ends in a plosive, fricative or affricate gets only non-binding ceilings: the
    ///     final obstruent may carry the word's own release.
    /// </summary>
    [Theory]
    [InlineData("Eight.")]
    [InlineData("Catch.")]
    [InlineData("Yes.")]
    public void Generate_ModifiedGraphObstruentFinalLine_FeedsOnlyUnboundedCeilings(string text)
    {
        // Act
        var ceilings = Assert.Single(FedCeilings(FakeKokoroGraph.Build(withMaxDuration: true), text));

        // Assert
        Assert.All(ceilings, ceiling => Assert.Equal(1L << 20, ceiling));
    }

    /// <summary>Proves that a part with only closing punctuation and no spoken symbol gets only non-binding ceilings.</summary>
    [Fact]
    public void Generate_ModifiedGraphPunctuationOnlyPart_FeedsOnlyUnboundedCeilings()
    {
        // Act
        var ceilings = Assert.Single(FedCeilings(FakeKokoroGraph.Build(withMaxDuration: true), "?!"));

        // Assert
        Assert.All(ceilings, ceiling => Assert.Equal(1L << 20, ceiling));
    }

    /// <summary>
    ///     Proves that a part of more than 32 tokens is not a short utterance: its final sonorant is not capped.
    /// </summary>
    [Fact]
    public void Generate_ModifiedGraphLongSonorantFinalPart_FeedsOnlyUnboundedCeilings()
    {
        // Arrange
        const string text = "The old man walked slowly along the quiet river road every morning before the sun came up and then he went home again.";
        var ids = Assert.Single(NewPipeline().ToTokenIds(text, null));
        Assert.True(ids.Count > 32, "The text must be a long part.");
        Assert.True(NewPipeline().LastSpokenSonorantIndex(ids) >= 0, "The part must end in a sonorant.");

        // Act
        var ceilings = Assert.Single(FedCeilings(FakeKokoroGraph.Build(withMaxDuration: true), text));

        // Assert
        Assert.Equal(ids.Count + 2, ceilings.Length);
        Assert.All(ceilings, ceiling => Assert.Equal(1L << 20, ceiling));
    }

    /// <summary>Proves that a part of exactly 32 tokens still counts as short and a part of 33 tokens does not.</summary>
    [Fact]
    public void Generate_ModifiedGraphPartAtTheTokenLimit_IsCappedUpToThirtyTwoTokens()
    {
        // Arrange: "Nine" is 4 tokens and each following " a" adds 2, so 14 of them make 32; "no" is 3 tokens, so 15 make 33
        var pipeline = NewPipeline();
        var graph = FakeKokoroGraph.Build(withMaxDuration: true);
        var shortText = "Nine" + string.Concat(Enumerable.Repeat(" a", 14));
        var longText = "no" + string.Concat(Enumerable.Repeat(" a", 15));
        Assert.Equal(32, Assert.Single(pipeline.ToTokenIds(shortText, null)).Count);
        Assert.Equal(33, Assert.Single(pipeline.ToTokenIds(longText, null)).Count);

        // Act
        var shortCeilings = Assert.Single(FedCeilings(graph, shortText));
        var longCeilings = Assert.Single(FedCeilings(graph, longText));

        // Assert
        Assert.Equal(4L, shortCeilings[32]);
        Assert.All(longCeilings, ceiling => Assert.Equal(1L << 20, ceiling));
    }

    /// <summary>
    ///     Proves that every part of a long text gets its own ceilings: the parts of more than 32 tokens stay
    ///     non-binding and a short final part is capped at its own sonorant, in the order of the parts.
    /// </summary>
    [Fact]
    public void Generate_ModifiedGraphSeveralParts_EachPartGetsItsOwnCeilings()
    {
        // Arrange
        var text = string.Join(' ', Enumerable.Repeat("The cat sat on the mat.", 73)) + " Nine.";
        var parts = NewPipeline().ToTokenIds(text, null);
        Assert.True(parts.Count >= 3, "The text must need several parts.");
        Assert.True(parts[^1].Count <= 32, "The last part must be short.");

        // Act
        var fed = FedCeilings(FakeKokoroGraph.Build(withMaxDuration: true), text);

        // Assert
        Assert.Equal(parts.Count, fed.Count);
        for (var part = 0; part < parts.Count; part++)
        {
            Assert.Equal(parts[part].Count + 2, fed[part].Length);
            var capped = Array.IndexOf(fed[part], 4L);
            if (part < parts.Count - 1)
            {
                Assert.Equal(-1, capped);
            }
            else
            {
                Assert.Equal(parts[part].Count - 1, capped);
            }
        }
    }

    /// <summary>
    ///     Proves the constructor seam for the cap: a cap of 6 frames is fed as 6, and a cap of 0 feeds a non-binding
    ///     ceiling everywhere, which is the graph's own behavior.
    /// </summary>
    [Theory]
    [InlineData(6, 6L)]
    [InlineData(0, 1L << 20)]
    public void Generate_ModifiedGraphWithCapSeam_FeedsTheGivenCap(int capFrames, long expectedAtTheSonorant)
    {
        // Act
        var ceilings = Assert.Single(FedCeilings(FakeKokoroGraph.Build(withMaxDuration: true), "Nine.", capFrames));

        // Assert
        // Assert: the sonorant is followed by the period and the trailing pad
        for (var i = 0; i < ceilings.Length; i++)
        {
            Assert.Equal(i == ceilings.Length - 3 ? expectedAtTheSonorant : 1L << 20, ceilings[i]);
        }
    }

    /// <summary>
    ///     Proves backward compatibility with the graph that has no <c>max_duration</c> input (the bundle
    ///     <c>b1</c>): the engine feeds exactly the three inputs it always fed - ONNX Runtime refuses a run with an
    ///     input the graph does not declare - and the audio is the graph's own output.
    /// </summary>
    [Fact]
    public void Generate_GraphWithoutMaxDuration_FeedsOnlyTheThreeInputs()
    {
        // Arrange
        using var session = new InferenceSession(FakeKokoroGraph.Build(withMaxDuration: false));
        using ISynthesisBackend engine = new OnnxKokoroSynthesisEngine(
            session,
            NewPipeline(),
            new Dictionary<int, float[]> { [0] = Enumerable.Repeat(3.0f, 256).ToArray() });

        // Act
        var audio = engine.Generate("Nine.", 1.0f, speakerId: 0);

        // Assert: the graph forwards the style row
        Assert.Equal(256, audio.Samples.Length);
        Assert.All(audio.Samples, sample => Assert.Equal(3.0f, sample));
    }

    /// <summary>
    ///     Proves that the probe inference feeds the <c>max_duration</c> input when the graph declares it: ONNX
    ///     Runtime fails a run that lacks a declared input, so a probe that did not feed it would reject the modified
    ///     graph on every execution provider.
    /// </summary>
    [Fact]
    public void RunProbeInference_ModifiedGraph_FeedsMaxDuration()
    {
        // Arrange
        using var session = new InferenceSession(FakeKokoroGraph.Build(withMaxDuration: true));

        // Act
        var exception = Record.Exception(() => OnnxKokoroSynthesisEngine.RunProbeInference(session));

        // Assert
        Assert.Null(exception);
    }

    /// <summary>Proves that the probe inference feeds nothing extra to a graph without the <c>max_duration</c> input.</summary>
    [Fact]
    public void RunProbeInference_GraphWithoutMaxDuration_DoesNotThrow()
    {
        // Arrange
        using var session = new InferenceSession(FakeKokoroGraph.Build(withMaxDuration: false));

        // Act
        var exception = Record.Exception(() => OnnxKokoroSynthesisEngine.RunProbeInference(session));

        // Assert
        Assert.Null(exception);
    }

    /// <summary>
    ///     Runs <paramref name="text"/> through an engine on the fake graph that has the <c>max_duration</c> input and
    ///     returns, for each part, the ceiling vector the engine fed (the fake graph's waveform).
    /// </summary>
    private static List<long[]> FedCeilings(byte[] graph, string text, int? capFrames = null)
    {
        using var session = new InferenceSession(graph);
        using var engine = capFrames is { } cap
            ? new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles(), cap)
            : new OnnxKokoroSynthesisEngine(session, NewPipeline(), SingleVoiceStyles());

        var audio = ((ISynthesisBackend)engine).Generate(text, 1.0f, speakerId: 0);
        var parts = NewPipeline().ToTokenIds(text, null);
        var result = new List<long[]>();
        var offset = 0;
        foreach (var part in parts)
        {
            var length = part.Count + 2;
            result.Add(audio.Samples.Skip(offset).Take(length).Select(sample => (long)sample).ToArray());
            offset += length;
        }

        Assert.Equal(offset, audio.Samples.Length);
        return result;
    }

    /// <summary>Builds a voice of <paramref name="rowCount"/> 256-float rows, each filled with its own row index.</summary>
    private static float[] BuildRowIndexedVoice(int rowCount)
    {
        var voice = new float[rowCount * 256];
        for (var row = 0; row < rowCount; row++)
        {
            Array.Fill(voice, (float)row, row * 256, 256);
        }

        return voice;
    }

    /// <summary>Builds a single-voice style dictionary with one all-zero 256-float row.</summary>
    private static Dictionary<int, float[]> SingleVoiceStyles() => new() { [0] = new float[256] };

    /// <summary>Builds the shipped phoneme pipeline.</summary>
    private static KokoroPhonemePipeline NewPipeline() => new(new KokoroPhonemeVocabulary());

    /// <summary>
    ///     Resolves the real installed model directory using the same default store root
    ///     <see cref="ProductionKokoroModel"/>'s own download
    ///     descriptor installs to, without depending on <c>SpeechModelStore</c>'s non-test-only
    ///     construction path.
    /// </summary>
    private static string InstalledModelDirectory => Path.Join(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DemaConsulting.Speech",
        "Models",
        ProductionKokoroModel.ModelId,
        "current");

    /// <summary>
    ///     Whether the real, ~88 MiB production Kokoro model - all 30 vendor files of its bundle,
    ///     not merely a non-empty directory, since a partial/interrupted real install must still
    ///     skip rather than fail - is installed in this environment.
    /// </summary>
    private static bool IsRealModelInstalled => Directory.Exists(InstalledModelDirectory) &&
        ProductionKokoroModel.Bundles.SelectMany(bundle => bundle.Contents.Files).All(
            file => File.Exists(Path.Join(InstalledModelDirectory, file.RelativeInstallPath)));

    /// <summary>
    ///     Proves, end-to-end, that the real production Kokoro model (when installed in this
    ///     environment - see sibling test class
    ///     <c>DemaConsulting.Speech.Onnx.Kokoro.Tests.ModelManagementSubsystem.OnnxKokoroEnglishSynthesisModelTests</c>
    ///     for the equivalent always-run synthetic-fixture test) synthesizes non-empty, real
    ///     24000 Hz audio for known English text through
    ///     <see cref="ProductionKokoroModel.CreateBackend"/> and
    ///     <see cref="ISynthesisBackend.Generate"/> together, and that the two readings of a
    ///     heteronym sound different. Skipped (not failed) when the
    ///     real model is not installed, matching this repository's established
    ///     real-model-skip convention.
    /// </summary>
    [Fact]
    public void Generate_RealInstalledModel_ProducesNonEmptyAudio()
    {
        // Arrange
        if (!IsRealModelInstalled)
        {
            Assert.Skip("The real production Kokoro ONNX model is not installed in this environment.");
        }

        var model = new ProductionKokoroModel();
        using var backend = model.CreateBackend(InstalledModelDirectory);

        // Act
        var audio = backend.Generate("The quick brown fox jumps over the lazy dog.", 1.0f, speakerId: 0);

        // Assert
        Assert.NotEmpty(audio.Samples);
        Assert.Equal(24000, audio.SampleRate);
        Assert.Contains(audio.Samples, sample => Math.Abs(sample) > 0.01f);
    }

    /// <summary>
    ///     Proves, against a real graph that has the <c>max_duration</c> input (skipped when there is none - see
    ///     <see cref="FindDurationModelPath"/>), that a short line that ends in a sonorant no longer ends in the noise
    ///     burst that was heard as "nine-t", and that the test can tell: with the cap the last 150 ms of the audible
    ///     speech keep only a small part of their energy in the fast changes of a noise (a first-difference ratio
    ///     that measured at most 0.14 for these lines with the cap), and without the cap on the same graph, through the
    ///     constructor seam, the burst is there (the ratio measured 1.0 to 1.2). Only thresholds are asserted, never
    ///     exact samples.
    /// </summary>
    [Fact]
    public void Generate_RealDurationGraph_ShortSonorantLines_HaveNoTailBurstOnlyWithTheCap()
    {
        // Arrange
        var modelPath = FindDurationModelPath() ?? SkipWithoutDurationModel();
        using var capped = CreateRealEngine(modelPath, "am_adam", FinalSonorantCapFramesDefault);
        using var uncapped = CreateRealEngine(modelPath, "am_adam", 0);

        // Act and assert
        foreach (var text in new[] { "Nine.", "Morning.", "\u201CMorning.\u201D" })
        {
            var withCap = capped.Generate(text, 1.0f, speakerId: 0).Samples;
            var withoutCap = uncapped.Generate(text, 1.0f, speakerId: 0).Samples;
            Assert.True(withCap.Count(sample => Math.Abs(sample) > 0.01f) > 1000, $"'{text}' with the cap has no audible speech.");
            Assert.True(withoutCap.Count(sample => Math.Abs(sample) > 0.01f) > 1000, $"'{text}' without the cap has no audible speech.");

            var cappedRatio = TailDifferenceRatio(withCap);
            var uncappedRatio = TailDifferenceRatio(withoutCap);
            Assert.True(cappedRatio < 0.3, $"'{text}' still ends in noise with the cap (difference ratio {cappedRatio:F2}).");
            Assert.True(uncappedRatio > 0.6, $"'{text}' has no tail burst without the cap (difference ratio {uncappedRatio:F2}).");
            Assert.True(withCap.Length < withoutCap.Length, $"'{text}' does not end earlier with the cap.");
        }
    }

    /// <summary>
    ///     Proves, against a real graph that has the <c>max_duration</c> input (skipped when there is none), that the
    ///     cap acts on other voices too: a short line that ends in a sonorant ends without noise in four voices (the
    ///     difference ratio measured at most 0.18 over 16 lines and voices).
    /// </summary>
    [Fact]
    public void Generate_RealDurationGraph_ShortSonorantLinesInOtherVoices_HaveNoTailBurst()
    {
        // Arrange
        var modelPath = FindDurationModelPath() ?? SkipWithoutDurationModel();

        // Act and assert
        foreach (var (voice, texts) in new[]
        {
            ("bm_george", new[] { "Nine.", "\u201CMorning.\u201D" }),
            ("af_heart", new[] { "One.", "Morning." }),
            ("am_puck", new[] { "Nine.", "\u201CMorning.\u201D" }),
        })
        {
            using var engine = CreateRealEngine(modelPath, voice, FinalSonorantCapFramesDefault);
            foreach (var text in texts)
            {
                var samples = engine.Generate(text, 1.0f, speakerId: 0).Samples;
                Assert.True(samples.Count(sample => Math.Abs(sample) > 0.01f) > 1000, $"'{text}' in {voice} has no audible speech.");
                var ratio = TailDifferenceRatio(samples);
                Assert.True(ratio < 0.3, $"'{text}' in {voice} still ends in noise (difference ratio {ratio:F2}).");
            }
        }
    }

    /// <summary>
    ///     Proves, against a real graph that has the <c>max_duration</c> input (skipped when there is none), that the
    ///     lines the cap must not touch come out bit-identical with and without it: a short line that ends in a
    ///     plosive, a fricative or an affricate keeps its own release (<c>Eight.</c>, <c>Yes.</c>, <c>Catch.</c>), and
    ///     a sentence of more than 32 tokens keeps its end.
    /// </summary>
    [Fact]
    public void Generate_RealDurationGraph_ObstruentFinalAndLongLines_AreIdenticalWithAndWithoutTheCap()
    {
        // Arrange
        var modelPath = FindDurationModelPath() ?? SkipWithoutDurationModel();
        using var capped = CreateRealEngine(modelPath, "am_adam", FinalSonorantCapFramesDefault);
        using var uncapped = CreateRealEngine(modelPath, "am_adam", 0);

        // Act and assert
        foreach (var text in new[]
        {
            "Eight.",
            "Catch.",
            "Yes.",
            "The quick brown fox jumps over the lazy dog, and then it went home for the night.",
        })
        {
            var withCap = capped.Generate(text, 1.0f, speakerId: 0).Samples;
            var withoutCap = uncapped.Generate(text, 1.0f, speakerId: 0).Samples;
            Assert.True(withCap.Count(sample => Math.Abs(sample) > 0.01f) > 1000, $"'{text}' has no audible speech.");
            Assert.True(withCap.AsSpan().SequenceEqual(withoutCap), $"'{text}' differs with the cap.");
        }
    }

    /// <summary>The cap, in frames, the engine uses by default (the one this package ships).</summary>
    private const int FinalSonorantCapFramesDefault = 4;

    /// <summary>The environment variable that names a graph with the <c>max_duration</c> input for the real-graph tests.</summary>
    private const string DurationModelVariable = "SPEECH_KOKORO_DURATION_MODEL";

    /// <summary>The graph for the real-graph tests, found once: <see cref="FindDurationModelPath"/>.</summary>
    private static readonly Lazy<string?> DurationModel = new(LocateDurationModel);

    /// <summary>
    ///     Finds a real Kokoro graph that has the <c>max_duration</c> input: the file named by the environment variable
    ///     <c>SPEECH_KOKORO_DURATION_MODEL</c> when it is set (the voices still come from the installed model), else the
    ///     installed model when its graph has the input (the bundle <c>b2</c>).
    /// </summary>
    /// <returns>The path of the graph, or <see langword="null"/> when there is none (the tests skip).</returns>
    private static string? FindDurationModelPath() => DurationModel.Value;

    private static string? LocateDurationModel()
    {
        var named = Environment.GetEnvironmentVariable(DurationModelVariable);
        if (!string.IsNullOrEmpty(named))
        {
            // A graph that does not declare the cap (the b1 file, or any other) is skipped, never run.
            return File.Exists(named) && Directory.Exists(Path.Join(InstalledModelDirectory, "voices")) && DeclaresDurationCap(named)
                ? named
                : null;
        }

        var installed = Path.Join(InstalledModelDirectory, "onnx", "model_quantized.onnx");
        return IsRealModelInstalled && File.Exists(installed) && DeclaresDurationCap(installed) ? installed : null;
    }

    /// <summary>
    ///     Reports whether the graph at <paramref name="modelPath"/> declares the <c>max_duration</c> input and the
    ///     <c>duration</c> output (bundle <c>b2</c>), so that a b1 or otherwise unmodified graph is never used by the
    ///     real-graph tests.
    /// </summary>
    /// <param name="modelPath">The path of an ONNX file.</param>
    /// <returns><see langword="true"/> when it loads and declares both; <see langword="false"/> otherwise.</returns>
    private static bool DeclaresDurationCap(string modelPath)
    {
        try
        {
            using var session = new InferenceSession(modelPath);
            return session.InputMetadata.ContainsKey("max_duration") && session.OutputMetadata.ContainsKey("duration");
        }
        catch (OnnxRuntimeException)
        {
            return false;
        }
    }

    private static string SkipWithoutDurationModel()
    {
        Assert.Skip(
            $"No real Kokoro graph that declares the max_duration input and the duration output (bundle b2): set {DurationModelVariable} to one, or install the b2 bundle. A graph without them (the b1 file) is not used.");
        return string.Empty;
    }

    /// <summary>Validates that the real-graph tests accept only a graph that declares the cap input and output.</summary>
    [Fact]
    public void OnnxKokoroSynthesisEngine_DeclaresDurationCap_GraphWithAndWithoutTheInput_OnlyTheModifiedGraphQualifies()
    {
        // Arrange: a graph with max_duration (and duration), a graph without (the b1 shape) and a file that is no graph
        var directory = Directory.CreateTempSubdirectory("kokoro-cap-");
        try
        {
            var modified = Path.Join(directory.FullName, "modified.onnx");
            var plain = Path.Join(directory.FullName, "plain.onnx");
            var invalid = Path.Join(directory.FullName, "invalid.onnx");
            File.WriteAllBytes(modified, FakeKokoroGraph.Build(withMaxDuration: true));
            File.WriteAllBytes(plain, FakeKokoroGraph.Build(withMaxDuration: false));
            File.WriteAllBytes(invalid, [1, 2, 3]);

            // Act / Assert: only the modified graph qualifies; an unreadable file does not throw
            Assert.True(DeclaresDurationCap(modified));
            Assert.False(DeclaresDurationCap(plain));
            Assert.False(DeclaresDurationCap(invalid));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     Creates an engine on the real graph <paramref name="modelPath"/> with the style vectors of the installed
    ///     voice <paramref name="voice"/> as speaker 0.
    /// </summary>
    private static OnnxKokoroSynthesisEngine CreateRealEngine(string modelPath, string voice, int capFrames)
    {
        var bytes = File.ReadAllBytes(Path.Join(InstalledModelDirectory, "voices", $"{voice}.bin"));
        var styles = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, styles, 0, bytes.Length);
        return new OnnxKokoroSynthesisEngine(
            new InferenceSession(modelPath),
            NewPipeline(),
            new Dictionary<int, float[]> { [0] = styles },
            capFrames);
    }

    /// <summary>
    ///     Measures how noise-like the last 150 ms of the speech in <paramref name="samples"/> are: the share of the
    ///     energy that a first difference keeps (about 0.02 for a voiced sound, 1 to 2 for noise), where the speech
    ///     ends at the last sample above 1 % of the peak.
    /// </summary>
    private static double TailDifferenceRatio(float[] samples)
    {
        var threshold = 0.01f * samples.Max(sample => Math.Abs(sample));
        var end = Array.FindLastIndex(samples, sample => Math.Abs(sample) > threshold) + 1;
        double energy = 0;
        double differenceEnergy = 0;
        for (var i = Math.Max(1, end - 3600); i < end; i++)
        {
            energy += (double)samples[i] * samples[i];
            var difference = (double)samples[i] - samples[i - 1];
            differenceEnergy += difference * difference;
        }

        return differenceEnergy / (energy + 1e-20);
    }
}
