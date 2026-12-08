using System.Collections.Concurrent;
using DemaConsulting.Speech.ModelManagementSubsystem;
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
    ///     The first sample of the burst in <see cref="BuildUtterance"/>: 0.3 s of silence and 0.4 s of voice.
    /// </summary>
    private const int UtteranceBurstStart = 16800;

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
    ///     Proves that a noise burst after the voiced end of an utterance is silenced and the number of samples stays
    ///     the same, so the pause the engine adds after the speech is neither longer nor shorter.
    /// </summary>
    [Fact]
    public void SuppressTailNoise_TrailingBurst_IsSilencedAndKeepsLength()
    {
        // Arrange
        var samples = BuildUtterance(burstMilliseconds: 80, burstAmplitude: 0.05f);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Equal(samples.Length, result.Length);
        Assert.All(result.Skip(UtteranceBurstStart), sample => Assert.Equal(0f, sample));
    }

    /// <summary>
    ///     Proves that the audio before the burst is kept, apart from a 10 ms fade-out that only ever lowers the
    ///     samples of the voiced end, and that the start of the audio is not touched.
    /// </summary>
    [Fact]
    public void SuppressTailNoise_TrailingBurst_KeepsTheVoicedPartAndFadesItsEnd()
    {
        // Arrange
        var samples = BuildUtterance(burstMilliseconds: 80, burstAmplitude: 0.05f);
        const int fadeStart = UtteranceBurstStart - 240;

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Equal(samples.Take(fadeStart), result.Take(fadeStart));
        for (var i = fadeStart; i < UtteranceBurstStart; i++)
        {
            Assert.True(Math.Abs(result[i]) <= Math.Abs(samples[i]), $"Sample {i} was raised by the fade.");
        }

        Assert.Equal(samples[fadeStart], result[fadeStart]);
    }

    /// <summary>Proves that audio without a burst comes back as the same array, byte for byte.</summary>
    [Fact]
    public void SuppressTailNoise_NoBurst_ReturnsTheSameArray()
    {
        // Arrange
        var samples = BuildUtterance(burstMilliseconds: 0, burstAmplitude: 0f);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Same(samples, result);
    }

    /// <summary>
    ///     Proves that a noise that is followed by a louder voiced sound (a fricative inside a word) is not a tail and
    ///     stays.
    /// </summary>
    [Fact]
    public void SuppressTailNoise_NoiseFollowedByLouderVoice_ReturnsTheSameArray()
    {
        // Arrange
        var samples = new float[24000];
        var random = new Random(11);
        for (var i = 7200; i < 9600; i++)
        {
            samples[i] = (float)((random.NextDouble() * 0.1) - 0.05);
        }

        for (var i = 9600; i < 16800; i++)
        {
            samples[i] = (float)(0.5 * Math.Sin(2.0 * Math.PI * 180.0 * i / 24000.0));
        }

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Same(samples, result);
    }

    /// <summary>
    ///     Proves that a noise run that is followed by a quieter voiced sound that does not decay like the dying away of
    ///     the voice (a steady sound, one that lasts more than 140 ms, or one that runs to the end of the part) is a
    ///     sound of the utterance (an inner fricative with a weak vowel after it) and is not removed, although the
    ///     voiced sound is more than 6 dB below the noise. A weak segment that does decay is the known limit, see
    ///     <c>SuppressTailNoise_DecayingVowelAfterInnerNoise_IsKnownLimitCleared</c>.
    /// </summary>
    /// <param name="amplitude">The amplitude of the quieter voiced sound (the noise has 0.05).</param>
    /// <param name="voicedMilliseconds">The length of the quieter voiced sound.</param>
    /// <param name="silenceMilliseconds">The silence after the quieter voiced sound; 0 ends the part with it.</param>
    [Theory]
    [InlineData(0.015f, 150, 100)]
    [InlineData(0.008f, 150, 100)]
    [InlineData(0.015f, 100, 200)]
    [InlineData(0.015f, 220, 0)]
    [InlineData(0.015f, 150, 0)]
    [InlineData(0.015f, 60, 0)]
    [InlineData(0.008f, 60, 0)]
    [InlineData(0.015f, 80, 20)]
    public void SuppressTailNoise_NoiseFollowedByQuieterVoice_ReturnsTheSameArray(
        float amplitude,
        int voicedMilliseconds,
        int silenceMilliseconds)
    {
        // Arrange
        var samples = BuildUtteranceWithAfterBurst(
            [(voicedMilliseconds, amplitude, amplitude, false), (silenceMilliseconds, 0f, 0f, false)]);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Same(samples, result);
    }

    /// <summary>
    ///     Proves that a sound that starts again after the noise (a quiet voiced sound that gets louder) is not the
    ///     dying away of the voice, even when it is short.
    /// </summary>
    [Fact]
    public void SuppressTailNoise_NoiseFollowedByVoiceThatGetsLouder_ReturnsTheSameArray()
    {
        // Arrange
        var samples = BuildUtteranceWithAfterBurst(
            [(30, 0.008f, 0.008f, false), (30, 0.015f, 0.015f, false), (100, 0f, 0f, false)]);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Same(samples, result);
    }

    /// <summary>
    ///     Proves that a quieter voiced sound that is steady is not the dying away of the voice: a short steady sound
    ///     after the noise (60 ms of a constant 0.015 amplitude at 180 Hz, then 100 ms of silence) stays within the
    ///     length and no-rise limits, but does not decay, so it is speech and is not removed with the burst.
    /// </summary>
    [Fact]
    public void SuppressTailNoise_BurstFollowedBySteadyVoice_ReturnsTheSameArray()
    {
        // Arrange
        var samples = BuildUtteranceWithAfterBurst([(60, 0.015f, 0.015f, false), (100, 0f, 0f, false)]);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Same(samples, result);
    }

    /// <summary>
    ///     Proves that the voiced frames after the burst must fall clearly: a decay of the voice (6 dB over 60 ms, or
    ///     less than 140 ms of it) is silenced together with the burst, a level that falls by less than 2 dB does not
    ///     count as the dying away of the voice and the sound stays, and so does a steady sound of only 10 or 20 ms
    ///     (one or two frames are no decay) and a sound that is less than 6 dB under the burst.
    /// </summary>
    /// <param name="startAmplitude">The amplitude of the voiced sound at its start.</param>
    /// <param name="endAmplitude">The amplitude of the voiced sound at its end.</param>
    /// <param name="voicedMilliseconds">The length of the voiced sound; silence of 100 ms follows it.</param>
    /// <param name="isSilenced">Whether the burst and the voiced sound are removed.</param>
    [Theory]
    [InlineData(0.015f, 0.008f, 60, true)]
    [InlineData(0.015f, 0.003f, 80, true)]
    [InlineData(0.012f, 0.0003f, 60, true)]
    [InlineData(0.015f, 0.0135f, 60, false)]
    [InlineData(0.015f, 0.015f, 40, false)]
    [InlineData(0.012f, 0.012f, 80, false)]
    [InlineData(0.015f, 0.015f, 20, false)]
    [InlineData(0.015f, 0.015f, 10, false)]
    [InlineData(0.026f, 0.008f, 60, false)]
    [InlineData(0.018f, 0.008f, 60, true)]
    public void SuppressTailNoise_VoiceAfterBurst_IsRemovedOnlyWhenItDecays(
        float startAmplitude,
        float endAmplitude,
        int voicedMilliseconds,
        bool isSilenced)
    {
        // Arrange
        var samples = BuildUtteranceWithAfterBurst(
            [(voicedMilliseconds, startAmplitude, endAmplitude, false), (100, 0f, 0f, false)]);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        if (isSilenced)
        {
            Assert.All(result.Skip(UtteranceBurstStart), sample => Assert.Equal(0f, sample));
        }
        else
        {
            Assert.Same(samples, result);
        }
    }

    /// <summary>
    ///     Pins a known limit of the detector (the owner accepted it, no further change): an inner noise run (a
    ///     fricative) that is followed by a weak voiced segment that decays naturally and then padding cannot be told
    ///     from a burst followed by the decoder's hum with a waveform-only model, so the noise and the segment are
    ///     cleared. The exposure is limited by the gates of <c>ConditionPartAudio</c>, which this method does not
    ///     know.
    /// </summary>
    [Fact]
    public void SuppressTailNoise_DecayingVowelAfterInnerNoise_IsKnownLimitCleared()
    {
        // Arrange: voiced body, noise (the inner fricative), 80 ms of weak voiced sound from 0.018 down to 0.003, silence
        var samples = BuildUtteranceWithAfterBurst([(80, 0.018f, 0.003f, false), (100, 0f, 0f, false)]);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.NotSame(samples, result);
        Assert.Equal(samples.Length, result.Length);
        Assert.All(result.Skip(UtteranceBurstStart), sample => Assert.Equal(0f, sample));
    }

    /// <summary>
    ///     Proves the limit on a rise inside a decaying tail: the level of a real tail wobbles with the phase of the
    ///     hum (a small rise of the level is still the dying away), but a sound that starts again (a rise of more
    ///     than 6 dB over the quietest voiced frame before it) is speech, even when the tail falls overall.
    /// </summary>
    /// <param name="middleAmplitude">
    ///     The amplitude of a 20 ms steady sound in the middle of a tail that falls from 0.012 to 0.0015 before it and
    ///     from the middle amplitude to 0.0006 after it (0.0015 is -59 dBFS).
    /// </param>
    /// <param name="isSilenced">Whether the burst and the tail are removed.</param>
    [Theory]
    [InlineData(0.0015f, true)]
    [InlineData(0.002f, true)]
    [InlineData(0.006f, false)]
    [InlineData(0.012f, false)]
    public void SuppressTailNoise_DecayingTailWithARise_IsRemovedOnlyWhenTheRiseIsSmall(
        float middleAmplitude,
        bool isSilenced)
    {
        // Arrange
        var samples = BuildUtteranceWithAfterBurst(
        [
            (50, 0.012f, 0.0015f, false),
            (20, middleAmplitude, middleAmplitude, false),
            (50, middleAmplitude, 0.0006f, false),
            (100, 0f, 0f, false),
        ]);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        if (isSilenced)
        {
            Assert.All(result.Skip(UtteranceBurstStart), sample => Assert.Equal(0f, sample));
        }
        else
        {
            Assert.Same(samples, result);
        }
    }

    /// <summary>
    ///     Proves the classification of every audible frame after the burst by one table: a frame under the absolute
    ///     silence floor of -70 dBFS is silence (however it looks), and every frame above it must be noise or part of
    ///     a decaying voiced tail, so a voiced sound at any level above the floor, however quiet and also far below
    ///     the burst, is kept when it is steady, rises, restarts, runs to the end or is longer than 140 ms. The burst
    ///     is uniform noise of amplitude 0.05 (-31 dBFS), the voiced sound a 180 Hz sine: an amplitude of 0.0006 is
    ///     -67 dBFS (RMS), 0.0003 is -73 dBFS, 0.003 is -50 dBFS and 0.001 is -63 dBFS (43 dB below the burst). A run
    ///     of one or two voiced frames (10 or 20 ms) is silenced only when every frame is at or under -60 dBFS and the
    ///     second is at least 2 dB below the first; a steady or rising short sound, or one above -60 dBFS, stays. The
    ///     one row that clears a steady sound is the single 10 ms frame at -63 dBFS, which cannot show a decay (a
    ///     documented limit of the rule).
    /// </summary>
    /// <param name="description">What the row shows.</param>
    /// <param name="startAmplitude">The amplitude of the voiced sound at its start.</param>
    /// <param name="endAmplitude">The amplitude of the voiced sound at its end (a straight line in dB between them).</param>
    /// <param name="voicedMilliseconds">The length of the voiced sound.</param>
    /// <param name="silenceMilliseconds">The silence after the voiced sound; 0 ends the part with it.</param>
    /// <param name="isSilenced">Whether the burst and everything after it are removed.</param>
    [Theory]
    [InlineData("steady, 12 dB below the old 20 dB relative window", 0.001f, 0.001f, 60, 100, false)]
    [InlineData("steady, 25 dB below the old relative window", 0.003f, 0.003f, 80, 100, false)]
    [InlineData("steady, 3 dB above the absolute floor", 0.0006f, 0.0006f, 60, 100, false)]
    [InlineData("steady, 3 dB below the absolute floor", 0.0003f, 0.0003f, 60, 100, true)]
    [InlineData("steady, 3 dB below the absolute floor, long", 0.0003f, 0.0003f, 200, 100, true)]
    [InlineData("steady, far below the absolute floor", 0.00002f, 0.00002f, 100, 100, true)]
    [InlineData("rising from above to above the floor", 0.0006f, 0.003f, 60, 100, false)]
    [InlineData("rising from below to above the floor", 0.0003f, 0.003f, 80, 100, false)]
    [InlineData("rising, onset-like, loud", 0.003f, 0.012f, 40, 100, false)]
    [InlineData("decaying, far above the floor", 0.012f, 0.0006f, 60, 100, true)]
    [InlineData("decaying, quiet, ends above the floor", 0.003f, 0.0006f, 60, 100, true)]
    [InlineData("decaying, quiet, ends below the floor", 0.003f, 0.0001f, 80, 100, true)]
    [InlineData("decaying, entirely below the floor", 0.0003f, 0.00005f, 60, 100, true)]
    [InlineData("decaying by less than 2 dB, quiet", 0.001f, 0.0009f, 60, 100, false)]
    [InlineData("decaying for 140 ms, the longest tail", 0.012f, 0.0006f, 140, 100, true)]
    [InlineData("decaying for 150 ms, too long", 0.012f, 0.0006f, 150, 100, false)]
    [InlineData("decaying for 200 ms, too long", 0.012f, 0.0006f, 200, 100, false)]
    [InlineData("decaying but running to the end of the part", 0.003f, 0.0006f, 60, 0, false)]
    [InlineData("steady quiet running to the end of the part", 0.001f, 0.001f, 60, 0, false)]
    [InlineData("a 20 ms steady quiet sound", 0.001f, 0.001f, 20, 100, false)]
    [InlineData("a 20 ms steady sound above the short-run ceiling", 0.003f, 0.003f, 20, 100, false)]
    [InlineData("a 10 ms steady sound above the short-run ceiling", 0.002f, 0.002f, 10, 100, false)]
    [InlineData("a 10 ms sound at -63 dBFS, one frame that cannot show a decay (documented limit)", 0.001f, 0.001f, 10, 100, true)]
    [InlineData("a 10 ms sound just above the floor", 0.0006f, 0.0006f, 10, 100, true)]
    [InlineData("a 20 ms quiet sound that decays by 3 dB", 0.001f, 0.0005f, 20, 100, true)]
    [InlineData("a 20 ms quiet sound that decays through the floor", 0.002f, 0.0001f, 20, 100, true)]
    [InlineData("a 20 ms decay above the short-run ceiling", 0.012f, 0.003f, 20, 100, false)]
    [InlineData("a 20 ms quiet sound that rises", 0.0005f, 0.001f, 20, 100, false)]
    [InlineData("a 30 ms steady quiet sound", 0.001f, 0.001f, 30, 100, false)]
    [InlineData("silence, the padding", 0f, 0f, 60, 100, true)]
    [InlineData("silence to the end of the part", 0f, 0f, 160, 0, true)]
    public void SuppressTailNoise_AudioAfterBurst_IsClassifiedByTheAbsoluteFloor(
        string description,
        float startAmplitude,
        float endAmplitude,
        int voicedMilliseconds,
        int silenceMilliseconds,
        bool isSilenced)
    {
        // Arrange
        var samples = BuildUtteranceWithAfterBurst(
            [(voicedMilliseconds, startAmplitude, endAmplitude, false), (silenceMilliseconds, 0f, 0f, false)]);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        if (isSilenced)
        {
            Assert.True(result.Skip(UtteranceBurstStart).All(sample => sample == 0f), description);
        }
        else
        {
            Assert.True(ReferenceEquals(samples, result), description);
        }
    }

    /// <summary>
    ///     Proves that noise-like frames after the burst are more of the burst (never speech to keep), at any level
    ///     above and below the silence floor, and that a quiet voiced sound behind such noise is still judged: the
    ///     noise only ever adds to the silenced part, it cannot hide a voiced sound.
    /// </summary>
    /// <param name="description">What the row shows.</param>
    /// <param name="noiseAmplitude">The amplitude of the noise after the burst (the burst has 0.05).</param>
    /// <param name="noiseMilliseconds">The length of the noise after the burst.</param>
    /// <param name="voiceAmplitude">The amplitude of a steady voiced sound of 60 ms after that noise; 0 for none.</param>
    /// <param name="isSilenced">Whether the burst and everything after it are removed.</param>
    [Theory]
    [InlineData("a longer noise run only", 0.05f, 60, 0f, true)]
    [InlineData("a weaker noise run (14 dB below)", 0.01f, 60, 0f, true)]
    [InlineData("a very quiet noise run above the floor", 0.002f, 100, 0f, true)]
    [InlineData("a noise run below the floor", 0.00005f, 100, 0f, true)]
    [InlineData("quiet noise, then a steady quiet voiced sound", 0.002f, 60, 0.001f, false)]
    [InlineData("quiet noise, then a steady voiced sound below the floor", 0.002f, 60, 0.0003f, true)]
    public void SuppressTailNoise_NoiseAfterBurst_IsPartOfTheBurst(
        string description,
        float noiseAmplitude,
        int noiseMilliseconds,
        float voiceAmplitude,
        bool isSilenced)
    {
        // Arrange
        var samples = BuildUtteranceWithAfterBurst(
        [
            (noiseMilliseconds, noiseAmplitude, noiseAmplitude, true),
            (60, voiceAmplitude, voiceAmplitude, false),
            (100, 0f, 0f, false),
        ]);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        if (isSilenced)
        {
            Assert.True(result.Skip(UtteranceBurstStart).All(sample => sample == 0f), description);
        }
        else
        {
            Assert.True(ReferenceEquals(samples, result), description);
        }
    }

    /// <summary>
    ///     Proves that speech in a final partial frame is judged: when the length of the part is not a multiple of
    ///     10 ms, a voiced sound in the remainder after the burst must not be removed with it (the remainder is 1 to
    ///     239 samples of a voiced sound that is quieter or louder than the burst, at levels from far above to just
    ///     above the silence floor), and a remainder below the floor is silence.
    /// </summary>
    /// <param name="remainderLength">The number of samples after the last complete 10 ms frame.</param>
    /// <param name="amplitude">The amplitude of the voiced sound in the remainder.</param>
    /// <param name="isSilenced">Whether the burst is removed (the remainder is under the silence floor).</param>
    [Theory]
    [InlineData(1, 0.015f, false)]
    [InlineData(100, 0.015f, false)]
    [InlineData(239, 0.015f, false)]
    [InlineData(100, 0.05f, false)]
    [InlineData(1, 0.001f, false)]
    [InlineData(100, 0.001f, false)]
    [InlineData(239, 0.001f, false)]
    [InlineData(100, 0.0006f, false)]
    [InlineData(1, 0.0003f, true)]
    [InlineData(100, 0.0003f, true)]
    [InlineData(239, 0.0003f, true)]
    public void SuppressTailNoise_VoiceInFinalPartialFrame_IsJudgedByTheAbsoluteFloor(
        int remainderLength,
        float amplitude,
        bool isSilenced)
    {
        // Arrange
        var samples = BuildUtteranceWithRemainder(remainderLength, amplitude);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        if (isSilenced)
        {
            Assert.Equal(samples.Length, result.Length);
            Assert.All(result.Skip(UtteranceBurstStart), sample => Assert.Equal(0f, sample));
        }
        else
        {
            Assert.Same(samples, result);
        }
    }

    /// <summary>
    ///     Proves that a final partial frame of silence does not keep the burst: the burst is removed, the
    ///     remainder stays silent and the length does not change.
    /// </summary>
    [Fact]
    public void SuppressTailNoise_SilenceInFinalPartialFrame_StillSilencesTheBurst()
    {
        // Arrange
        var samples = BuildUtteranceWithRemainder(100, 0f);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Equal(samples.Length, result.Length);
        Assert.All(result.Skip(UtteranceBurstStart), sample => Assert.Equal(0f, sample));
    }

    /// <summary>
    ///     Proves that the dying away of the voice after the burst (a decaying low-frequency tail of 60 ms, as the
    ///     voices produce it) does not keep the burst: it is silenced together with the burst.
    /// </summary>
    [Fact]
    public void SuppressTailNoise_BurstFollowedByDecayingVoice_IsSilenced()
    {
        // Arrange
        var samples = BuildUtteranceWithAfterBurst([(60, 0.012f, 0.0003f, false), (100, 0f, 0f, false)]);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Equal(samples.Length, result.Length);
        Assert.All(result.Skip(UtteranceBurstStart), sample => Assert.Equal(0f, sample));
    }

    /// <summary>
    ///     Proves that a quieter voiced sound before the final noise is kept: a fricative, a quieter voiced sound and
    ///     then the burst of the tail remove only the burst, and the voiced sound stays untouched.
    /// </summary>
    [Fact]
    public void SuppressTailNoise_QuieterVoiceBeforeTheFinalBurst_KeepsTheVoice()
    {
        // Arrange
        var samples = BuildUtteranceWithAfterBurst(
            [(150, 0.015f, 0.015f, false), (80, 0.05f, 0.05f, true), (100, 0f, 0f, false)]);
        const int voiceStart = UtteranceBurstStart + 1920;
        const int finalBurstStart = voiceStart + 3600;
        const int fadeStart = finalBurstStart - 240;

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Equal(samples.Take(fadeStart), result.Take(fadeStart));
        Assert.All(result.Skip(finalBurstStart), sample => Assert.Equal(0f, sample));
    }

    /// <summary>Proves that a noise of less than 30 ms (a click, not a burst) is not removed.</summary>
    [Fact]
    public void SuppressTailNoise_BurstShorterThanThirtyMilliseconds_ReturnsTheSameArray()
    {
        // Arrange
        var samples = BuildUtterance(burstMilliseconds: 20, burstAmplitude: 0.05f);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Same(samples, result);
    }

    /// <summary>Proves that a noise more than 45 dB below the peak (the noise floor) is not removed.</summary>
    [Fact]
    public void SuppressTailNoise_BurstBelowTheFloor_ReturnsTheSameArray()
    {
        // Arrange
        var samples = BuildUtterance(burstMilliseconds: 80, burstAmplitude: 0.0005f);

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Same(samples, result);
    }

    /// <summary>
    ///     Proves that audio that is too short to hold a burst after a voiced sound is returned unchanged, whatever it
    ///     holds: noise of up to four frames (959 samples is three complete frames and a partial one, 960 is four
    ///     complete frames), and noise that starts at the very first frame (there is no voiced sound before it, so it
    ///     is the audio, not a tail).
    /// </summary>
    /// <param name="length">The number of samples of noise (amplitude 0.05).</param>
    [Theory]
    [InlineData(1)]
    [InlineData(239)]
    [InlineData(240)]
    [InlineData(719)]
    [InlineData(959)]
    [InlineData(960)]
    [InlineData(24000)]
    public void SuppressTailNoise_NoiseThatStartsAtTheFirstFrame_ReturnsTheSameArray(int length)
    {
        // Arrange
        var random = new Random(5);
        var samples = new float[length];
        for (var i = 0; i < length; i++)
        {
            samples[i] = (float)(((random.NextDouble() * 2.0) - 1.0) * 0.05);
        }

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Same(samples, result);
    }

    /// <summary>
    ///     Proves that a noise burst is only a tail when a voiced frame (at or above -70 dBFS and not noise-like)
    ///     precedes it: after leading silence only, after a leading sound that is noise-like or under the silence
    ///     floor, the noise is the opening sound of the part and stays, while any voiced frame before it, even a
    ///     single quiet one, makes it a tail that is removed.
    /// </summary>
    /// <param name="description">What the row shows.</param>
    /// <param name="leadingNoiseAmplitude">The amplitude of a leading noise of 60 ms (0 for none).</param>
    /// <param name="leadingVoicedAmplitude">The amplitude of a leading 180 Hz voiced sound (0 for none).</param>
    /// <param name="leadingVoicedMilliseconds">The length of the leading voiced sound.</param>
    /// <param name="isBurstRemoved">Whether the burst (80 ms of noise at 7200 samples) is removed.</param>
    [Theory]
    [InlineData("leading silence only", 0f, 0f, 0, false)]
    [InlineData("a loud leading noise", 0.05f, 0f, 0, false)]
    [InlineData("a quiet leading noise", 0.005f, 0f, 0, false)]
    [InlineData("a leading voiced sound under the silence floor", 0f, 0.0003f, 60, false)]
    [InlineData("a voiced body", 0f, 0.2f, 60, true)]
    [InlineData("a single voiced frame", 0f, 0.2f, 10, true)]
    [InlineData("a quiet voiced sound above the silence floor", 0f, 0.001f, 60, true)]
    public void SuppressTailNoise_BurstAfterLeadingSilence_IsRemovedOnlyWhenVoicedAudioPrecedesIt(
        string description,
        float leadingNoiseAmplitude,
        float leadingVoicedAmplitude,
        int leadingVoicedMilliseconds,
        bool isBurstRemoved)
    {
        // Arrange: 50 ms of silence, the leading sound, silence, an 80 ms burst at 7200 and silence to 1 s
        const int leadingStart = 1200;
        const int burstStart = 7200;
        var samples = new float[24000];
        var random = new Random(11);
        for (var i = leadingStart; i < leadingStart + (60 * 24); i++)
        {
            samples[i] = (float)(((random.NextDouble() * 2.0) - 1.0) * leadingNoiseAmplitude);
        }

        for (var i = leadingStart; i < leadingStart + (leadingVoicedMilliseconds * 24); i++)
        {
            samples[i] = (float)(leadingVoicedAmplitude * Math.Sin(2.0 * Math.PI * 180.0 * i / 24000.0));
        }

        for (var i = burstStart; i < burstStart + (80 * 24); i++)
        {
            samples[i] = (float)(((random.NextDouble() * 2.0) - 1.0) * 0.05);
        }

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        if (isBurstRemoved)
        {
            Assert.True(result.Skip(burstStart).All(sample => sample == 0f), description);
        }
        else
        {
            Assert.True(ReferenceEquals(samples, result), description);
        }
    }

    /// <summary>
    ///     Proves that audio that holds a NaN or an infinity, which cannot be measured, is never conditioned, wherever
    ///     the value lies (in the voiced sound, in the burst, after the burst).
    /// </summary>
    /// <param name="position">The index of the non-finite sample.</param>
    /// <param name="useInfinity">Whether the sample is an infinity (a NaN otherwise).</param>
    [Theory]
    [InlineData(10000, false)]
    [InlineData(10000, true)]
    [InlineData(UtteranceBurstStart + 100, false)]
    [InlineData(UtteranceBurstStart + 100, true)]
    [InlineData(UtteranceBurstStart + 3000, false)]
    [InlineData(23999, false)]
    [InlineData(23999, true)]
    public void SuppressTailNoise_NonFiniteSample_ReturnsTheSameArray(int position, bool useInfinity)
    {
        // Arrange
        var samples = BuildUtterance(burstMilliseconds: 80, burstAmplitude: 0.05f);
        samples[position] = useInfinity ? float.NegativeInfinity : float.NaN;

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Same(samples, result);
    }

    /// <summary>
    ///     Proves how a single frame that is not noise inside the noise run is judged: a frame of silence or under the
    ///     floor is a gap in the burst (the burst starts before it and the whole run is removed), but a clearly voiced
    ///     frame above -70 dBFS is speech between two noises, so the burst starts after it and that sound stays (apart
    ///     from the 10 ms fade before the burst, which is the voiced frame itself).
    /// </summary>
    /// <param name="description">What the row shows.</param>
    /// <param name="gapAmplitude">The amplitude of the 180 Hz voiced frame of 10 ms between 30 ms and 40 ms of noise.</param>
    /// <param name="isWholeRunRemoved">Whether the run before the gap is removed too.</param>
    [Theory]
    [InlineData("silence", 0f, true)]
    [InlineData("a voiced frame under the floor", 0.0003f, true)]
    [InlineData("a quiet voiced frame above the floor", 0.0006f, false)]
    [InlineData("a loud voiced frame", 0.2f, false)]
    public void SuppressTailNoise_VoicedFrameBetweenNoises_EndsTheBurstBeforeIt(
        string description,
        float gapAmplitude,
        bool isWholeRunRemoved)
    {
        // Arrange
        const int gapStart = UtteranceBurstStart + (30 * 24);
        const int burstStart = gapStart + (10 * 24);
        var samples = BuildUtterance(burstMilliseconds: 0, burstAmplitude: 0f);
        var random = new Random(31);
        for (var i = UtteranceBurstStart; i < burstStart + (40 * 24); i++)
        {
            var inGap = i >= gapStart && i < burstStart;
            samples[i] = inGap
                ? (float)(gapAmplitude * Math.Sin(2.0 * Math.PI * 180.0 * i / 24000.0))
                : (float)(((random.NextDouble() * 2.0) - 1.0) * 0.05);
        }

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        if (isWholeRunRemoved)
        {
            Assert.True(result.Skip(UtteranceBurstStart).All(sample => sample == 0f), description);
        }
        else
        {
            Assert.True(samples.Take(gapStart).SequenceEqual(result.Take(gapStart)), description);
            Assert.True(result.Skip(burstStart).All(sample => sample == 0f), description);
            Assert.True(result.Skip(gapStart).Take(10 * 24).Any(sample => sample != 0f), description);
        }
    }

    /// <summary>Proves that empty, too short and silent audio is returned unchanged, without throwing.</summary>
    /// <param name="length">The number of samples.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(256)]
    [InlineData(24000)]
    public void SuppressTailNoise_EmptyShortOrSilentAudio_ReturnsTheSameArray(int length)
    {
        // Arrange
        var samples = new float[length];

        // Act
        var result = OnnxKokoroSynthesisEngine.SuppressTailNoise(samples);

        // Assert
        Assert.Same(samples, result);
    }

    /// <summary>Proves that the method rejects a null array.</summary>
    [Fact]
    public void SuppressTailNoise_NullSamples_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => OnnxKokoroSynthesisEngine.SuppressTailNoise(null!));
    }

    /// <summary>
    ///     Proves that a short part that ends in a sonorant (<c>Nine.</c>, <c>“Morning.”</c>) has its burst removed
    ///     through the engine's gate.
    /// </summary>
    /// <param name="text">The text of the utterance.</param>
    [Theory]
    [InlineData("Nine.")]
    [InlineData("\u201CMorning.\u201D")]
    public void ConditionPartAudio_ShortPartEndingInSonorant_RemovesTheBurst(string text)
    {
        // Arrange
        var pipeline = NewPipeline();
        var ids = Assert.Single(pipeline.ToTokenIds(text, null));
        using var session = new InferenceSession(FixtureModelPath);
        using var engine = new OnnxKokoroSynthesisEngine(session, pipeline, SingleVoiceStyles());
        var audio = BuildUtterance(burstMilliseconds: 80, burstAmplitude: 0.05f);

        // Act
        var result = engine.ConditionPartAudio(ids, audio);

        // Assert
        Assert.Equal(audio.Length, result.Length);
        Assert.All(result.Skip(UtteranceBurstStart), sample => Assert.Equal(0f, sample));
    }

    /// <summary>
    ///     Proves that a short part that ends in a plosive, fricative or affricate keeps its audio: the same noise is
    ///     the legitimate release of <c>Eight.</c>, <c>Yes.</c> and <c>Catch.</c>.
    /// </summary>
    /// <param name="text">The text of the utterance.</param>
    [Theory]
    [InlineData("Eight.")]
    [InlineData("Yes.")]
    [InlineData("Catch.")]
    public void ConditionPartAudio_ShortPartEndingInObstruent_KeepsTheAudio(string text)
    {
        // Arrange
        var pipeline = NewPipeline();
        var ids = Assert.Single(pipeline.ToTokenIds(text, null));
        using var session = new InferenceSession(FixtureModelPath);
        using var engine = new OnnxKokoroSynthesisEngine(session, pipeline, SingleVoiceStyles());
        var audio = BuildUtterance(burstMilliseconds: 80, burstAmplitude: 0.05f);

        // Act
        var result = engine.ConditionPartAudio(ids, audio);

        // Assert
        Assert.Same(audio, result);
    }

    /// <summary>
    ///     Proves that a part of more than <see cref="OnnxKokoroSynthesisEngine.ShortUtteranceMaxTokens"/> tokens is
    ///     never conditioned, even when it ends in a sonorant.
    /// </summary>
    [Fact]
    public void ConditionPartAudio_LongPartEndingInSonorant_KeepsTheAudio()
    {
        // Arrange
        var pipeline = NewPipeline();
        var ids = Assert.Single(pipeline.ToTokenIds(
            "After the long count was finally done, we agreed that the total number was nine.",
            null));
        Assert.True(ids.Count > OnnxKokoroSynthesisEngine.ShortUtteranceMaxTokens);
        using var session = new InferenceSession(FixtureModelPath);
        using var engine = new OnnxKokoroSynthesisEngine(session, pipeline, SingleVoiceStyles());
        var audio = BuildUtterance(burstMilliseconds: 80, burstAmplitude: 0.05f);

        // Act
        var result = engine.ConditionPartAudio(ids, audio);

        // Assert
        Assert.Same(audio, result);
    }

    /// <summary>
    ///     Builds a synthetic utterance at 24000 Hz: 0.3 s of silence, 0.4 s of a voiced sound that decays over its last
    ///     40 ms, a noise burst of <paramref name="burstMilliseconds"/> (uniform noise of the given amplitude) and
    ///     silence to a length of 1 s.
    /// </summary>
    private static float[] BuildUtterance(int burstMilliseconds, float burstAmplitude)
    {
        var samples = new float[24000];
        for (var i = 7200; i < UtteranceBurstStart; i++)
        {
            var decay = Math.Min(1.0, (UtteranceBurstStart - i) / 960.0);
            samples[i] = (float)(0.5 * Math.Max(0.1, decay) * Math.Sin(2.0 * Math.PI * 180.0 * i / 24000.0));
        }

        var random = new Random(7);
        for (var i = UtteranceBurstStart; i < UtteranceBurstStart + (burstMilliseconds * 24); i++)
        {
            samples[i] = (float)(((random.NextDouble() * 2.0) - 1.0) * burstAmplitude);
        }

        return samples;
    }

    /// <summary>
    ///     Builds <see cref="BuildUtterance"/> (80 ms burst) with <paramref name="remainderLength"/> samples more at
    ///     the end, so that the length is not a multiple of the 10 ms analysis frame: the remainder holds a 180 Hz
    ///     voiced sound of <paramref name="amplitude"/> (silence for 0).
    /// </summary>
    private static float[] BuildUtteranceWithRemainder(int remainderLength, float amplitude)
    {
        var body = BuildUtterance(burstMilliseconds: 80, burstAmplitude: 0.05f);
        var samples = new float[body.Length + remainderLength];
        Array.Copy(body, samples, body.Length);
        for (var i = body.Length; i < samples.Length; i++)
        {
            samples[i] = (float)(amplitude * Math.Sin((2.0 * Math.PI * 180.0 * i / 24000.0) + 1.0));
        }

        return samples;
    }

    /// <summary>
    ///     Builds <see cref="BuildUtterance"/> with an 80 ms burst and then the given segments after it: each is a
    ///     length in milliseconds, a start and an end amplitude (a straight line in dB between them, 0 is silence)
    ///     and whether it is uniform noise instead of a 180 Hz voiced sound. The array ends with the last segment.
    /// </summary>
    private static float[] BuildUtteranceWithAfterBurst((int Milliseconds, float StartAmplitude, float EndAmplitude, bool Noise)[] segments)
    {
        var burstEnd = UtteranceBurstStart + (80 * 24);
        var length = burstEnd + segments.Sum(segment => segment.Milliseconds * 24);
        var samples = new float[Math.Max(length, burstEnd)];
        Array.Copy(BuildUtterance(burstMilliseconds: 80, burstAmplitude: 0.05f), samples, burstEnd);

        var random = new Random(23);
        var position = burstEnd;
        foreach (var (milliseconds, startAmplitude, endAmplitude, noise) in segments)
        {
            var count = milliseconds * 24;
            for (var i = 0; i < count && startAmplitude > 0f; i++)
            {
                var fraction = count > 1 ? (double)i / (count - 1) : 0.0;
                var amplitude = startAmplitude * Math.Pow(endAmplitude / startAmplitude, fraction);
                samples[position + i] = noise
                    ? (float)(((random.NextDouble() * 2.0) - 1.0) * amplitude)
                    : (float)(amplitude * Math.Sin(2.0 * Math.PI * 180.0 * (position + i) / 24000.0));
            }

            position += count;
        }

        return samples;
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
    ///     Proves, against the real production model (skipped when it is not installed), that a one-word line that
    ///     ends in a sonorant no longer ends in the noise burst that was heard as "nine-t": the last 150 ms of the
    ///     speech keep only a small part of their energy in the fast changes of a noise (a voiced sound keeps below
    ///     0.1, the burst measured 0.7 to 1.2). Only thresholds are asserted, never exact samples, because the
    ///     execution provider that runs the model may differ between machines.
    /// </summary>
    [Fact]
    public void Generate_RealInstalledModel_ShortSonorantWords_HaveNoTailBurst()
    {
        // Arrange
        if (!IsRealModelInstalled)
        {
            Assert.Skip("The real production Kokoro ONNX model is not installed in this environment.");
        }

        var model = new ProductionKokoroModel();
        using var backend = model.CreateBackend(InstalledModelDirectory);

        // Act and assert
        foreach (var (voice, text) in new[]
        {
            ("am_adam", "Nine."),
            ("am_adam", "Morning."),
            ("am_adam", "\u201CMorning.\u201D"),
            ("am_adam", "One."),
            ("bm_george", "Nine."),
            ("af_heart", "One."),
            ("am_puck", "Nine."),
        })
        {
            var audio = backend.Generate(text, 1.0f, RealVoiceId(model, voice));
            Assert.NotEmpty(audio.Samples);
            Assert.Contains(audio.Samples, sample => Math.Abs(sample) > 0.01f);
            var ratio = TailDifferenceRatio(audio.Samples);
            Assert.True(ratio < 0.3, $"'{text}' in {voice} still ends in noise (difference ratio {ratio:F2}).");
        }
    }

    /// <summary>
    ///     Proves, against the real production model (skipped when it is not installed), that a one-word line that
    ///     ends in a plosive, fricative or affricate keeps its own release: the end of <c>Eight.</c>, <c>Yes.</c> and
    ///     <c>Catch.</c> stays noise-like (the difference ratio measured 1.2 to 3.2 and is asserted above 0.5).
    /// </summary>
    [Fact]
    public void Generate_RealInstalledModel_ShortObstruentWords_KeepTheirRelease()
    {
        // Arrange
        if (!IsRealModelInstalled)
        {
            Assert.Skip("The real production Kokoro ONNX model is not installed in this environment.");
        }

        var model = new ProductionKokoroModel();
        using var backend = model.CreateBackend(InstalledModelDirectory);

        // Act and assert
        foreach (var (voice, text) in new[]
        {
            ("am_adam", "Eight."),
            ("af_heart", "Yes."),
            ("af_heart", "Catch."),
        })
        {
            var audio = backend.Generate(text, 1.0f, RealVoiceId(model, voice));
            Assert.Contains(audio.Samples, sample => Math.Abs(sample) > 0.01f);
            var ratio = TailDifferenceRatio(audio.Samples);
            Assert.True(ratio > 0.5, $"'{text}' in {voice} lost its final release (difference ratio {ratio:F2}).");
        }
    }

    /// <summary>Resolves the speaker id of <paramref name="voice"/> through the model's own voice parameter.</summary>
    private static int RealVoiceId(ProductionKokoroModel model, string voice) =>
        ((ISynthesisModel)model).ResolveSpeakerId(new Dictionary<string, object>
        {
            [ProductionKokoroModel.VoiceParameterId] = voice,
        });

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
