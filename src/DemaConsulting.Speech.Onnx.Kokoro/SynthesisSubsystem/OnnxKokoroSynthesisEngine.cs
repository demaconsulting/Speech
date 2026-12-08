using DemaConsulting.Speech.Onnx.Kokoro.ModelManagementSubsystem;
using DemaConsulting.Speech.SynthesisSubsystem;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace DemaConsulting.Speech.Onnx.Kokoro.SynthesisSubsystem;

/// <summary>
///     Real, production <see cref="ISynthesisBackend"/> running Kokoro-82M v1.0's bare ONNX graph
///     directly through ONNX Runtime - this package's first raw-ONNX synthesis engine, with no
///     bundled native inference engine.
/// </summary>
/// <remarks>
///     <b>Inference contract</b> (confirmed directly from <c>onnx-community/Kokoro-82M-v1.0-ONNX</c>'s
///     own README, downloaded and re-read in this project's development sandbox, and proven
///     end-to-end against a real loaded session in this package's Python validation spike before
///     this class was written): a single forward pass, no autoregressive loop and no KV-cache.
///     Inputs - <c>input_ids</c> (<see cref="long"/>, shape <c>[1, N]</c>, the phoneme token ids
///     padded with <see cref="KokoroPhonemeVocabulary.PadTokenId"/> at both the start and end),
///     <c>style</c> (<see cref="float"/>, shape <c>[1, 256]</c>, a voice's own style vector,
///     selected by phoneme-token count - see <see cref="SelectStyleVector"/>), and <c>speed</c>
///     (<see cref="float"/>, shape <c>[1]</c>, <c>1.0</c> = this voice's normal rate). Output: a
///     single raw waveform tensor at this model's own fixed <see cref="SampleRate"/>
///     (<c>24000</c>), confirmed the same way.
///     <para>
///     <b>Duration cap for short utterances.</b> The duration predictor gives the final sonorant of a short line
///     ("Nine.", "Morning.") a span of 13 to 15 frames (325 to 375 ms) and, for some words and voices, the decoder
///     fills the unvoiced remainder with a noise burst, heard as "nine-t". A modified graph (bundle <c>b2</c>) has an
///     optional fourth input, <c>max_duration</c> (<see cref="long"/>, shape <c>[1, N]</c>, one ceiling in frames per
///     padded token, index 0 the leading pad), that limits each token's predicted frames. The cap is applied only when
///     the burst is there (a two-pass, burst-triggered re-render): the span is just as long for many words that have
///     no burst (<c>twenty</c>, <c>happy</c>), and shortening the final token there changes how the decoder renders the
///     whole word (the end of <c>twenty</c> was clipped to "twe"). When the session declares the input, every part is
///     first run with a non-binding ceiling for every token, which is the unmodified graph's own audio. Only for a
///     part of at most 32 tokens whose last spoken symbol is a sonorant, and only when <see cref="HasTailNoiseBurst"/>
///     finds the noise burst in that audio, the part is run again with the final spoken sonorant capped at 4 frames
///     (100 ms) and the second audio is used; it ends about 250 ms earlier because the capped token's trailing span is
///     shorter, and nothing pads that back. Every other part is spoken from the first pass, bit-identical to the
///     unmodified graph. A graph without the input (bundle <c>b1</c>) gets exactly the three inputs it always got and
///     one pass, so the old behavior is unchanged. The graph's extra <c>duration</c> output (the frames per token) is a
///     diagnostic and is not read.
///     </para>
///     <para>
///     <b>Phonemization is owned entirely by this class's constructor-supplied
///     <see cref="KokoroPhonemePipeline"/></b>, not by the ONNX graph itself (phonemization is not
///     bundled inside the model or a native library): English phonemization from the
///     CMU Pronouncing Dictionary, rendered as Kokoro's phoneme symbols. As an
///     <see cref="IAnnotatedSynthesisBackend"/> the engine uses the annotations of the model's English text
///     analysis (spoken forms of numbers and abbreviations, the chosen reading of each heteronym); without
///     annotations the text is spoken as written, with default readings.
///     </para>
/// </remarks>
internal sealed class OnnxKokoroSynthesisEngine : IAnnotatedSynthesisBackend
{
    /// <summary>This model's own fixed output sample rate, in Hz, confirmed from its own README and this package's validation spike.</summary>
    internal const int SampleRate = 24000;

    /// <summary>The length, in float32 elements, of one voice's single style vector row.</summary>
    private const int StyleVectorWidth = 256;

    /// <summary>
    ///     The ONNX graph's phoneme-token-id input name, shared by <see cref="Generate"/> and
    ///     <see cref="RunProbeInference"/> so the two call sites can never drift apart.
    /// </summary>
    private const string InputIdsTensorName = "input_ids";

    /// <summary>
    ///     The ONNX graph's style-vector input name, shared by <see cref="Generate"/> and
    ///     <see cref="RunProbeInference"/> so the two call sites can never drift apart.
    /// </summary>
    private const string StyleTensorName = "style";

    /// <summary>
    ///     The ONNX graph's speed-scalar input name, shared by <see cref="Generate"/> and
    ///     <see cref="RunProbeInference"/> so the two call sites can never drift apart.
    /// </summary>
    private const string SpeedTensorName = "speed";

    /// <summary>
    ///     The name of the optional per-token duration ceiling input of the modified Kokoro graph (<c>int64</c>, shape
    ///     <c>[1, N]</c>, one value per padded input token, in output frames). The graph the bundle <c>b1</c> ships has
    ///     no such input; it is fed only when the loaded session declares it.
    /// </summary>
    private const string MaxDurationTensorName = "max_duration";

    /// <summary>Parts with at most this many phoneme tokens (the short utterances) get the final-token cap.</summary>
    private const int ShortUtteranceMaxTokens = 32;

    /// <summary>
    ///     The default cap, in frames, of the final spoken sonorant token of a short part: 4 frames of 600 samples are
    ///     100 ms at 24 kHz, enough for the natural decay of the vowel or nasal and too short for the noise burst that
    ///     the decoder otherwise fills a 13 to 15 frame span with.
    /// </summary>
    private const int DefaultFinalSonorantCapFrames = 4;

    /// <summary>A duration ceiling that never limits any token (about 1 million frames).</summary>
    private const long UnboundedDuration = 1L << 20;

    /// <summary>The length of one level frame of the tail detector, in milliseconds.</summary>
    private const int TailFrameMilliseconds = 10;

    /// <summary>The length of the span before the audible end that the tail detector measures, in milliseconds.</summary>
    private const int TailWindowMilliseconds = 150;

    /// <summary>
    ///     The level, in dBFS (full scale is 1.0), above which the RMS of a frame counts as audible: the audible end of
    ///     the audio is the end of the last frame above it.
    /// </summary>
    private const double AudibleFloorLevel = -70.0;

    /// <summary>
    ///     The least ratio of the energy of the second difference to the energy of the signal over the tail window that
    ///     counts as a noise burst. The ratio is 0.00 to 0.16 for every end of a word without a burst and 0.29 to 4.7
    ///     for every burst measured (four voices, 16 short lines), so 0.25 separates them.
    /// </summary>
    private const double TailBurstThreshold = 0.25;

    private readonly InferenceSession _session;
    private readonly KokoroPhonemePipeline _pipeline;
    private readonly IReadOnlyDictionary<int, float[]> _voiceStylesBySpeakerId;

    /// <summary>Whether the session's graph declares the <see cref="MaxDurationTensorName"/> input.</summary>
    private readonly bool _hasMaxDuration;

    /// <summary>The cap of the final sonorant token in frames; <c>0</c> (or less) never limits any token.</summary>
    private readonly int _finalSonorantCapFrames;

    /// <summary>
    ///     Decides from the audio of the first pass of an eligible part whether it ends in a noise burst (the second
    ///     pass is run only then); <see cref="HasTailNoiseBurst"/> unless a test supplied another.
    /// </summary>
    private readonly Func<float[], bool> _tailBurstDetector;

    /// <summary>Guards <see cref="_disposed"/>, <see cref="_activeRuns"/> and the release of the session.</summary>
    private readonly object _lifetimeLock = new();

    /// <summary>Whether disposal has begun; no new run may start once it is set. Guarded by <see cref="_lifetimeLock"/>.</summary>
    private bool _disposed;

    /// <summary>How many runs currently hold a lease on the session. Guarded by <see cref="_lifetimeLock"/>.</summary>
    private int _activeRuns;

    /// <summary>Whether the session has been disposed, so it is disposed exactly once. Guarded by <see cref="_lifetimeLock"/>.</summary>
    private bool _sessionReleased;


    /// <summary>
    ///     Initializes a new instance of the <see cref="OnnxKokoroSynthesisEngine"/> class, taking
    ///     ownership of <paramref name="session"/> (disposed together with this engine).
    /// </summary>
    /// <param name="session">The loaded ONNX Runtime session for Kokoro v1.0's model graph. Must not be null.</param>
    /// <param name="pipeline">The text -&gt; phoneme token ids converter. Must not be null.</param>
    /// <param name="voiceStylesBySpeakerId">
    ///     Every installed voice's raw style-vector file contents (each a flattened
    ///     <c>(rows, 256)</c> float32 array, read directly from that voice's <c>.bin</c> file),
    ///     keyed by the engine-specific integer speaker id <c>ISynthesisModel.ResolveSpeakerId</c>
    ///     resolves a selection to. Must not be null or empty.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when any parameter is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="voiceStylesBySpeakerId"/> is empty.
    /// </exception>
    public OnnxKokoroSynthesisEngine(
        InferenceSession session,
        KokoroPhonemePipeline pipeline,
        IReadOnlyDictionary<int, float[]> voiceStylesBySpeakerId)
        : this(session, pipeline, voiceStylesBySpeakerId, DefaultFinalSonorantCapFrames)
    {
    }

    /// <summary>
    ///     Initializes a new instance with an explicit cap for the final sonorant token and an optional decision for the
    ///     second pass; the seam the tests use to compare the audio with and without the cap on the same graph and to
    ///     force or refuse the second pass.
    /// </summary>
    /// <param name="session">The loaded ONNX Runtime session for Kokoro v1.0's model graph. Must not be null.</param>
    /// <param name="pipeline">The text -&gt; phoneme token ids converter. Must not be null.</param>
    /// <param name="voiceStylesBySpeakerId">Every installed voice's raw style-vector file contents. Must not be null or empty.</param>
    /// <param name="finalSonorantCapFrames">
    ///     The cap of the final spoken sonorant token of a short part, in frames of 600 samples; <c>0</c> (or less)
    ///     feeds a ceiling that never limits anything and runs one pass only, which is the graph's own, unmodified
    ///     behavior.
    /// </param>
    /// <param name="tailBurstDetector">
    ///     The decision whether the audio of the first pass of an eligible part ends in a noise burst, so that the part
    ///     is run again with the cap; <see langword="null"/> uses <see cref="HasTailNoiseBurst"/>. The seam the tests
    ///     use to force or refuse the second pass and to see the audio of the first.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when a reference parameter other than the detector is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="voiceStylesBySpeakerId"/> is empty.</exception>
    internal OnnxKokoroSynthesisEngine(
        InferenceSession session,
        KokoroPhonemePipeline pipeline,
        IReadOnlyDictionary<int, float[]> voiceStylesBySpeakerId,
        int finalSonorantCapFrames,
        Func<float[], bool>? tailBurstDetector = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(voiceStylesBySpeakerId);
        if (voiceStylesBySpeakerId.Count == 0)
        {
            throw new ArgumentException(
                "At least one voice style vector must be supplied.",
                nameof(voiceStylesBySpeakerId));
        }

        _session = session;
        _hasMaxDuration = session.InputMetadata.ContainsKey(MaxDurationTensorName);
        _pipeline = pipeline;
        _voiceStylesBySpeakerId = voiceStylesBySpeakerId;
        _finalSonorantCapFrames = finalSonorantCapFrames;
        _tailBurstDetector = tailBurstDetector ?? HasTailNoiseBurst;
    }

    /// <inheritdoc/>
    int ISynthesisBackend.SampleRate => SampleRate;

    /// <inheritdoc/>
    /// <remarks>
    ///     Speaks <paramref name="text"/> as written: every word gets its default reading and nothing is
    ///     normalized (numbers are only as good as the text). Text with nothing to say - empty, or only
    ///     characters the voice has no sound for - returns an empty <see cref="BackendAudio"/> directly
    ///     rather than running the ONNX graph on a content-free, all-padding input.
    /// </remarks>
    public BackendAudio Generate(string text, float speed, int speakerId)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Synthesize(text, null, speed, speakerId);
    }

    /// <inheritdoc/>
    /// <remarks>
    ///     Uses the <c>en.norm</c>, <c>en.spell</c>, <c>en.reading</c> and <c>en.pron</c> annotations of
    ///     <c>DemaConsulting.Speech.Text.En</c> (offsets relative to <paramref name="text"/>) and ignores
    ///     every other kind. A segment whose phonemes exceed the model's token limit is synthesized in
    ///     parts, split between words, and the parts' audio is joined.
    /// </remarks>
    public BackendAudio GenerateAnnotated(string text, IReadOnlyList<SegmentAnnotation> annotations, float speed, int speakerId)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(annotations);
        return Synthesize(text, annotations, speed, speakerId);
    }

    /// <summary>
    ///     Phonemizes <paramref name="text"/> and runs the graph once per part, holding a lease on the session for the
    ///     whole call.
    /// </summary>
    private BackendAudio Synthesize(string text, IReadOnlyList<SegmentAnnotation>? annotations, float speed, int speakerId)
    {
        EnterRun();
        try
        {
            return SynthesizeLeased(text, annotations, speed, speakerId);
        }
        finally
        {
            ExitRun();
        }
    }

    /// <summary>
    ///     The body of <see cref="Synthesize"/>; runs only while the caller holds a lease on the session.
    /// </summary>
    private BackendAudio SynthesizeLeased(string text, IReadOnlyList<SegmentAnnotation>? annotations, float speed, int speakerId)
    {
        var parts = _pipeline.ToTokenIds(text, annotations);
        List<float[]> audio = [];
        foreach (var ids in parts)
        {
            var paddedIds = new long[ids.Count + 2];
            paddedIds[0] = KokoroPhonemeVocabulary.PadTokenId;
            for (var i = 0; i < ids.Count; i++)
            {
                paddedIds[i + 1] = ids[i];
            }

            paddedIds[^1] = KokoroPhonemeVocabulary.PadTokenId;
            audio.Add(RunPart(paddedIds, ids, SelectStyleVector(speakerId, ids.Count), speed));
        }

        return audio.Count switch
        {
            0 => new BackendAudio([], SampleRate),
            1 => new BackendAudio(audio[0], SampleRate),
            _ => new BackendAudio(audio.SelectMany(samples => samples).ToArray(), SampleRate),
        };
    }

    /// <summary>
    ///     Runs one part: a first pass with a non-binding ceiling for every token (the unmodified graph's own audio) and,
    ///     only when the graph has the <see cref="MaxDurationTensorName"/> input, the part is short, its last spoken
    ///     symbol is a sonorant and the first audio ends in a noise burst, a second pass with that token capped, whose
    ///     audio replaces the first.
    /// </summary>
    /// <param name="paddedIds">The part's token ids with the padding.</param>
    /// <param name="ids">The part's token ids without the padding.</param>
    /// <param name="style">The style vector row of the part.</param>
    /// <param name="speed">The speed scalar.</param>
    /// <returns>The samples of the part.</returns>
    private float[] RunPart(long[] paddedIds, IReadOnlyList<int> ids, float[] style, float speed)
    {
        var ceilings = BuildUnboundedCeilings(paddedIds.Length);
        var samples = RunInference(paddedIds, style, speed, ceilings);
        var capIndex = FinalSonorantCapIndex(ids);
        if (ceilings is null || capIndex < 0 || !_tailBurstDetector(samples))
        {
            return samples;
        }

        ceilings[capIndex] = _finalSonorantCapFrames;
        return RunInference(paddedIds, style, speed, ceilings);
    }

    /// <summary>
    ///     Builds the non-binding ceiling of every padded token (index 0 is the leading pad).
    /// </summary>
    /// <param name="paddedLength">The number of padded input tokens.</param>
    /// <returns>
    ///     <paramref name="paddedLength"/> values, or <see langword="null"/> when the graph has no
    ///     <see cref="MaxDurationTensorName"/> input (nothing is fed then).
    /// </returns>
    private long[]? BuildUnboundedCeilings(int paddedLength)
    {
        if (!_hasMaxDuration)
        {
            return null;
        }

        var ceilings = new long[paddedLength];
        Array.Fill(ceilings, UnboundedDuration);
        return ceilings;
    }

    /// <summary>
    ///     Finds the padded index of the token that the second pass caps: the final spoken sonorant token of a short part
    ///     (at most <see cref="ShortUtteranceMaxTokens"/> tokens), when the cap is enabled.
    /// </summary>
    /// <param name="ids">The part's token ids without the padding.</param>
    /// <returns>The index in the padded input (index 0 is the leading pad), or <c>-1</c> when no token is capped.</returns>
    /// <remarks>
    ///     The cap acts on the frames after the speed division, so at a speed above 1 a given token is shorter and the
    ///     cap binds less often.
    /// </remarks>
    private int FinalSonorantCapIndex(IReadOnlyList<int> ids)
    {
        if (_finalSonorantCapFrames <= 0 || ids.Count > ShortUtteranceMaxTokens)
        {
            return -1;
        }

        var last = _pipeline.LastSpokenSonorantIndex(ids);

        // +1: index 0 of the padded input is the leading pad token.
        return last >= 0 ? last + 1 : -1;
    }

    /// <summary>
    ///     Reports whether the audio of a short utterance ends in the noise burst that the decoder fills an overlong
    ///     final span with (heard as "nine-t"), as opposed to a voiced ending that merely has the same long span.
    /// </summary>
    /// <param name="samples">The samples of the part, mono at <see cref="SampleRate"/>.</param>
    /// <returns>
    ///     <see langword="true"/> when the audio has an audible end at least 150 ms in and the ratio of the energy of the
    ///     second difference to the energy of the signal over the last 150 ms before that end is at least
    ///     <c>0.25</c>; <see langword="false"/> for silence, for audio that is empty, shorter than that, or entirely
    ///     below the audible floor, for a voiced ending, and for audio with a sample that is not a finite number in the
    ///     window.
    /// </returns>
    /// <remarks>
    ///     The audible end is the end of the last 10 ms frame (frames from the start of the audio) whose RMS is above
    ///     -70 dBFS. The second difference <c>x[i] - 2 x[i-1] + x[i-2]</c> weights the high frequencies heavily: the ratio
    ///     is 0.00 to 0.16 for the voiced decay of a word's end and 0.29 to 4.7 for a burst of noise (measured in four
    ///     voices on the 16 short lines, see the Listening Fixes 16 evaluation), where the first difference does not
    ///     separate a strong nasal tail from a burst. A burst whose ratio is below the threshold is not detected.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="samples"/> is <see langword="null"/>.</exception>
    internal static bool HasTailNoiseBurst(float[] samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var frame = SampleRate * TailFrameMilliseconds / 1000;
        var window = SampleRate * TailWindowMilliseconds / 1000;

        // The audible end: the end of the last whole frame whose level is above the floor (a NaN level never is).
        var end = 0;
        for (var frameIndex = samples.Length / frame; frameIndex > 0 && end == 0; frameIndex--)
        {
            double energy = 0;
            for (var i = (frameIndex - 1) * frame; i < frameIndex * frame; i++)
            {
                energy += (double)samples[i] * samples[i];
            }

            if (20 * Math.Log10(Math.Sqrt(energy / frame) + 1e-12) > AudibleFloorLevel)
            {
                end = frameIndex * frame;
            }
        }

        if (end < window)
        {
            return false;
        }

        double signal = 0;
        double secondDifference = 0;
        for (var i = end - window; i < end; i++)
        {
            if (!float.IsFinite(samples[i]))
            {
                return false;
            }

            signal += (double)samples[i] * samples[i];
            if (i >= end - window + 2)
            {
                var d = (double)samples[i] - (2.0 * samples[i - 1]) + samples[i - 2];
                secondDifference += d * d;
            }
        }

        return secondDifference / (signal + 1e-20) >= TailBurstThreshold;
    }

    private float[] RunInference(long[] paddedIds, float[] style, float speed, long[]? maxDurations)
    {
        var inputIdsTensor = new DenseTensor<long>(paddedIds, [1, paddedIds.Length]);
        var styleTensor = new DenseTensor<float>(style, [1, StyleVectorWidth]);
        var speedTensor = new DenseTensor<float>(new[] { speed }, [1]);

        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor(InputIdsTensorName, inputIdsTensor),
            NamedOnnxValue.CreateFromTensor(StyleTensorName, styleTensor),
            NamedOnnxValue.CreateFromTensor(SpeedTensorName, speedTensor),
        };
        if (maxDurations is not null)
        {
            inputs.Add(NamedOnnxValue.CreateFromTensor(
                MaxDurationTensorName,
                new DenseTensor<long>(maxDurations, [1, maxDurations.Length])));
        }

        using var results = _session.Run(inputs);
        return results[0].AsTensor<float>().ToArray();
    }

    /// <summary>
    ///     Selects the 256-element style vector row for <paramref name="speakerId"/> at the row
    ///     index matching <paramref name="tokenCount"/>, exactly mirroring the proven Python
    ///     reference pipeline's own <c>voices[len(ids)]</c> lookup - Kokoro's style vectors are
    ///     indexed by utterance phoneme-token length, not merely by voice identity.
    /// </summary>
    private float[] SelectStyleVector(int speakerId, int tokenCount)
    {
        // An unrecognized speaker id degrades to the first available voice rather than throwing -
        // ISynthesisModel.ResolveSpeakerId already guarantees a recognized id for every id it
        // itself returns, but this engine is defensive against being handed an id from outside
        // that contract too.
        if (!_voiceStylesBySpeakerId.TryGetValue(speakerId, out var voice))
        {
            voice = _voiceStylesBySpeakerId.Values.First();
        }

        var rowCount = voice.Length / StyleVectorWidth;
        var rowIndex = Math.Clamp(tokenCount, 0, rowCount - 1);

        var row = new float[StyleVectorWidth];
        Array.Copy(voice, rowIndex * StyleVectorWidth, row, 0, StyleVectorWidth);
        return row;
    }

    /// <summary>
    ///     Runs one representative inference (roughly sentence-length, so shape-dependent operator
    ///     failures such as DirectML's <c>ConvTranspose</c> error surface) on
    ///     <paramref name="session"/>, throwing <see cref="OnnxRuntimeException"/> if the session's
    ///     execution provider cannot run this model. Used by
    ///     <see cref="Onnx.OnnxRuntimeSubsystem.OnnxExecutionProviderSelector"/> to fall back to the next provider.
    /// </summary>
    /// <remarks>
    ///     The probe content is irrelevant - only whether the execution provider can run the
    ///     graph at all matters - but it must still be genuinely in-vocabulary, since an
    ///     out-of-vocabulary character would silently drop to zero tokens
    ///     (<see cref="KokoroPhonemeVocabulary.ToTokenIds"/>) and probe nothing. Rather than
    ///     trust an unchecked magic token id, this method asks a fresh
    ///     <see cref="KokoroPhonemeVocabulary"/> instance to tokenize the single character
    ///     <c>"a"</c>, which is always present in Kokoro v1.0's vocabulary (every real phoneme set
    ///     this model was trained on includes the plain ASCII letters) - verifying the id at
    ///     probe time rather than relying on a comment asserting a hard-coded id stays correct.
    /// </remarks>
    internal static void RunProbeInference(InferenceSession session)
    {
        var probeTokenId = new KokoroPhonemeVocabulary().ToTokenIds("a") switch
        {
            [var id] => (long)id,
            _ => throw new InvalidOperationException(
                "Kokoro's embedded vocabulary does not recognize the probe character 'a' - " +
                "the embedded tokenizer.json resource may be corrupt or from an incompatible " +
                "model revision."),
        };

        const int probeTokenCount = 40;
        var ids = new long[probeTokenCount + 2];
        for (var i = 1; i <= probeTokenCount; i++)
        {
            ids[i] = probeTokenId;
        }

        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor(InputIdsTensorName, new DenseTensor<long>(ids, [1, ids.Length])),
            NamedOnnxValue.CreateFromTensor(StyleTensorName, new DenseTensor<float>(new float[StyleVectorWidth], [1, StyleVectorWidth])),
            NamedOnnxValue.CreateFromTensor(SpeedTensorName, new DenseTensor<float>(new[] { 1.0f }, [1])),
        };
        if (session.InputMetadata.ContainsKey(MaxDurationTensorName))
        {
            var ceilings = new long[ids.Length];
            Array.Fill(ceilings, UnboundedDuration);
            inputs.Add(NamedOnnxValue.CreateFromTensor(
                MaxDurationTensorName,
                new DenseTensor<long>(ceilings, [1, ceilings.Length])));
        }

        using var results = session.Run(inputs);
    }


    /// <inheritdoc/>
    /// <remarks>
    ///     Safe to call from any thread and any number of times. The native session is never released while a run is
    ///     active: disposal first stops new runs (they fail with <see cref="ObjectDisposedException"/>), then waits for
    ///     the runs already in progress to finish, then disposes the session exactly once. Every caller returns only
    ///     after the session has been released. Do not call it from inside a run on the same thread (for example from a
    ///     callback), because it would wait for itself.
    /// </remarks>
    public void Dispose()
    {
        lock (_lifetimeLock)
        {
            // Stop admitting new runs first, so the wait below can only be for runs that already hold a lease.
            _disposed = true;
            while (_activeRuns > 0)
            {
                Monitor.Wait(_lifetimeLock);
            }

            // Release the session inside the lock: a concurrent second Dispose finds the flag already set and the
            // session released, so it neither disposes it again nor returns before it is gone.
            if (_sessionReleased)
            {
                return;
            }

            _sessionReleased = true;
            _session.Dispose();
        }
    }

    /// <summary>
    ///     Takes a lease on the session for one run, so disposal waits for the run instead of releasing the session
    ///     under it.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The engine has been disposed.</exception>
    private void EnterRun()
    {
        lock (_lifetimeLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _activeRuns++;
        }
    }

    /// <summary>
    ///     Returns the lease taken by <see cref="EnterRun"/> and wakes a disposer waiting for the last run to finish.
    /// </summary>
    private void ExitRun()
    {
        lock (_lifetimeLock)
        {
            _activeRuns--;
            if (_activeRuns == 0)
            {
                Monitor.PulseAll(_lifetimeLock);
            }
        }
    }
}
