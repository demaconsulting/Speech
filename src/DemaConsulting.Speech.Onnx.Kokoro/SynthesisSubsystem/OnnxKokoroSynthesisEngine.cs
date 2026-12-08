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
    ///     The longest part, in phoneme tokens, whose end is conditioned by <see cref="SuppressTailNoise"/>. The
    ///     artifact it removes was measured only on short utterances: it is present up to 27 tokens (a short sentence
    ///     in <c>bm_george</c>) and absent in every utterance of 39 tokens or more, in all voices tried.
    /// </summary>
    internal const int ShortUtteranceMaxTokens = 32;

    /// <summary>The length of one analysis frame of <see cref="SuppressTailNoise"/>: 10 ms.</summary>
    private const int TailFrameLength = SampleRate / 100;

    /// <summary>The length of the fade-out that ends the voiced part before a removed burst: 10 ms.</summary>
    private const int TailFadeLength = SampleRate / 100;

    /// <summary>
    ///     The share of a frame's energy that a first difference of the signal keeps, from which a frame counts as
    ///     noise (a voiced frame keeps below 0.1, a burst about 1 to 2); this is the proxy of the high-frequency
    ///     share above 3 kHz (0.5 of the energy there is about a ratio of 0.7).
    /// </summary>
    private const double TailNoiseRatio = 0.7;

    /// <summary>The ratio from which a frame next to a noise frame joins the burst (about 0.25 of the energy above 3 kHz).</summary>
    private const double TailWeakNoiseRatio = 0.35;

    /// <summary>The zero-crossing rate a frame must also reach to join the burst as a weak noise frame.</summary>
    private const double TailWeakCrossingRate = 0.15;

    /// <summary>The level, in dB below the peak of the part, under which a frame is too quiet to count as a burst.</summary>
    private const double TailFloorDecibels = -45.0;

    /// <summary>How many dB quieter than the burst everything after it must be (the decay of the voice into silence).</summary>
    private const double TailDecayMarginDecibels = 6.0;

    /// <summary>The ratio under which a frame after the burst is a voiced frame, not noise (the weak noise ratio).</summary>
    private const double TailVoicedMaxRatio = TailWeakNoiseRatio;

    /// <summary>
    ///     The absolute level, in dBFS (the mean power of a 10 ms frame against a full-scale sample of 1.0), under which
    ///     a frame after the burst is silence. The padding and the quiet hiss that Kokoro's decoder leaves after and
    ///     before the voice were measured on 603 real renderings (29 voices): half of all padding frames lie under -103
    ///     dBFS and the hiss plateau is at -80 to -91 dBFS, 99.9 % of the leading and 97 % of the trailing padding
    ///     frames lie under -70 dBFS. A frame at or above this level is audio that must be classified, however quiet
    ///     (the burst itself is at -17 to -48 dBFS).
    /// </summary>
    private const double TailSilenceFloorDecibels = -70.0;

    /// <summary>
    ///     The most voiced frames (140 ms) above <see cref="TailSilenceFloorDecibels"/> that may follow a burst: the
    ///     dying away of the voice, not a sound. The real decaying tails of the fixed cases hold up to 12 of them
    ///     (<c>bm_george</c> <c>Nine.</c>: 12 frames falling from -40 to -68 dBFS).
    /// </summary>
    private const int TailMaxVoicedFrames = 14;

    /// <summary>
    ///     How many dB a voiced frame after the burst may lie above the quietest one before it (no new onset). The
    ///     real decaying tails are not monotonic: the level of a frame varies with the phase of the hum, up to 4.6 dB
    ///     above an earlier frame (<c>bm_george</c> <c>Morning.</c>); the speech-like sounds that follow a noise in
    ///     other renderings rise by 8 dB or more.
    /// </summary>
    private const double TailMaxRiseDecibels = 6.0;

    /// <summary>
    ///     How many dB quieter the second half of the voiced frames after the burst must be than the first half (their
    ///     mean levels): the dying away of the voice shows a decay, a steady sound does not (the real tails of the
    ///     fixed cases drop by 2.1 to 7.2 dB).
    /// </summary>
    private const double TailMinDecayDecibels = 2.0;

    /// <summary>
    ///     The fewest voiced frames (30 ms) after the burst from which the trend rule applies (the second half must be
    ///     <see cref="TailMinDecayDecibels"/> quieter than the first); a run of one or two frames is too short to show
    ///     a trend (the level of a frame varies by about a dB with the phase of the voice) and follows the short-run
    ///     rule instead (<see cref="TailShortRunCeilingDecibels"/>).
    /// </summary>
    private const int TailMinDecayFrames = 3;

    /// <summary>
    ///     The absolute level, in dBFS, that every voiced frame of a short run (one or two frames after the burst) must
    ///     not exceed. A single frame cannot show a decay and two frames show one only weakly, so a short run counts as
    ///     the last of the dying away only when it sits within 10 dB of <see cref="TailSilenceFloorDecibels"/>, where
    ///     the voice has all but died; a louder short sound is speech and stays. Measured on the 52 conditioned real
    ///     tails of three or more voiced frames (the nearest real thing to a short run, because no real tail has one or
    ///     two voiced frames), the last voiced frame lies at -69.9 to -52 dBFS (49 of 52 at or under -60 dBFS).
    /// </summary>
    private const double TailShortRunCeilingDecibels = -60.0;

    /// <summary>
    ///     The ratio under which a frame between two noise frames of a burst is clearly voiced (a voiced frame keeps
    ///     below 0.1): such a frame above the silence floor ends the burst there instead of being swallowed by it. The
    ///     real non-noise frames inside a burst keep 0.26 to 0.40.
    /// </summary>
    private const double TailGapVoicedMaxRatio = 0.2;

    /// <summary>The number of frames (30 ms) at the end of the part that must hold no voiced frame.</summary>
    private const int TailMinSilentFrames = 3;

    /// <summary>The fewest frames (30 ms) a burst must last; a shorter noise is part of the voiced sound.</summary>
    private const int TailMinBurstFrames = 3;

    /// <summary>How many frames that are not noise may lie inside one burst.</summary>
    private const int TailMaxGapFrames = 1;

    private readonly InferenceSession _session;
    private readonly KokoroPhonemePipeline _pipeline;
    private readonly IReadOnlyDictionary<int, float[]> _voiceStylesBySpeakerId;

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
        _pipeline = pipeline;
        _voiceStylesBySpeakerId = voiceStylesBySpeakerId;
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
            var partAudio = RunInference(paddedIds, SelectStyleVector(speakerId, ids.Count), speed);
            audio.Add(ConditionPartAudio(ids, partAudio));
        }

        return audio.Count switch
        {
            0 => new BackendAudio([], SampleRate),
            1 => new BackendAudio(audio[0], SampleRate),
            _ => new BackendAudio(audio.SelectMany(samples => samples).ToArray(), SampleRate),
        };
    }

    /// <summary>
    ///     Applies <see cref="SuppressTailNoise"/> to the audio of one part when the part is a short utterance that
    ///     ends in a sonorant, and returns every other part's audio as it is.
    /// </summary>
    /// <param name="ids">The part's phoneme token ids (without the pad tokens).</param>
    /// <param name="audio">The waveform the model returned for the part.</param>
    /// <returns>The audio to use for the part; the same length as <paramref name="audio"/>.</returns>
    /// <remarks>
    ///     The two conditions are the safeguards of the method: a long utterance never shows the burst, and after a
    ///     final plosive, fricative or affricate a noise at the end may be the word's own release (<c>Eight.</c>,
    ///     <c>Yes.</c>, <c>Catch.</c>), which must stay.
    /// </remarks>
    internal float[] ConditionPartAudio(IReadOnlyList<int> ids, float[] audio) =>
        ids.Count <= ShortUtteranceMaxTokens && _pipeline.EndsWithSonorant(ids)
            ? SuppressTailNoise(audio)
            : audio;

    /// <summary>
    ///     Removes the noise burst that Kokoro's voices put after the voiced end of a very short utterance that ends
    ///     in a sonorant (<c>Nine.</c> is heard as "nine-t", <c>“Morning.”</c> as "morning-t"), and returns the part's
    ///     audio with the same number of samples.
    /// </summary>
    /// <param name="samples">The waveform of one part, as the model returned it. Must not be null.</param>
    /// <returns>
    ///     <paramref name="samples"/> itself, unchanged, when no burst is found; otherwise a copy whose last voiced
    ///     frames fade out over 10 ms from where the burst starts and that is silent from there to the end.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///     The model returns only the waveform (no per-token durations), so the burst is found in the audio: the last
    ///     run of at least 30 ms of noise frames (10 ms frames whose first difference keeps most of their energy and
    ///     that cross zero often, which is high-frequency noise), louder than 45 dB below the peak and followed, to the
    ///     end of the part (including a final frame shorter than 10 ms), by nothing but the following (see
    ///     <see cref="IsSilentAfter"/>): silence (frames under -70 dBFS), more noise (noise-like frames), or a decaying
    ///     voiced tail; nothing may be louder than 6 dB below the burst. A noise run that is followed by any other
    ///     audio above -70 dBFS, however quiet (a steady, longer, restarting or end-running voiced sound), is a sound
    ///     of the utterance and is never touched. A legitimate final consonant (a
    ///     plosive release, an <c>s</c>) looks the same, which is why the caller only passes a part that ends in a
    ///     sonorant and is short; this method itself does not know the phonemes.
    ///     </para>
    ///     <para>
    ///     Known limit: an inner noise run (a fricative) followed by a weak voiced segment that decays naturally (at
    ///     most 140 ms, a fall of at least 2 dB, none in the last 30 ms) and then the padding cannot be told from a burst
    ///     followed by the decoder's hum with this waveform-only model (no per-token durations), so it may be
    ///     cleared. The exposure is limited by the gates of the caller: a part of at most 32 tokens whose last spoken
    ///     phoneme is a sonorant, and a voiced frame before the noise.
    ///     </para>
    ///     <para>
    ///     A burst is only a tail when speech precedes it: at least one voiced frame (at or above -70 dBFS and not
    ///     noise-like) must lie before the burst's first frame, see <see cref="HasVoicedFrameBefore"/>. A noise that
    ///     follows only silence or other noise (the opening sound of the part) is never touched.
    ///     The start of the audio is never touched, the length never changes (so the pause the engine already adds
    ///     after the speech stays as it is) and audio without a burst comes back byte-identical (also audio shorter
    ///     than four frames, silent audio, and audio that holds a NaN or an infinity, which cannot be measured).
    ///     Inside the burst, a single frame that is not noise (10 ms between two noise frames) belongs to it, unless it
    ///     is clearly voiced and above -70 dBFS, which ends the burst before it. The voiced audio before the burst is
    ///     kept except for its last 10 ms, which fade out to avoid a click.
    ///     </para>
    /// </remarks>
    internal static float[] SuppressTailNoise(float[] samples)
    {
        ArgumentNullException.ThrowIfNull(samples);

        var burstStart = FindTrailingBurst(samples);
        if (burstStart < 0)
        {
            return samples;
        }

        var result = (float[])samples.Clone();
        var fadeStart = Math.Max(0, burstStart - TailFadeLength);
        var fadeLength = burstStart - fadeStart;
        for (var i = fadeStart; i < burstStart; i++)
        {
            // Raised cosine from 1 (at fadeStart) towards 0 (at burstStart)
            result[i] *= (float)(0.5 * (1.0 + Math.Cos(Math.PI * (i - fadeStart) / fadeLength)));
        }

        Array.Clear(result, burstStart, result.Length - burstStart);
        return result;
    }

    /// <summary>
    ///     Finds where the trailing noise burst of <paramref name="samples"/> starts.
    /// </summary>
    /// <param name="samples">The waveform to analyze.</param>
    /// <returns>The first sample of the burst, a multiple of the frame length; -1 when there is no burst.</returns>
    private static int FindTrailingBurst(float[] samples)
    {
        var frameCount = samples.Length / TailFrameLength;
        if (frameCount <= TailMinBurstFrames)
        {
            return -1;
        }

        // A NaN propagates through Math.Max, so one check of the peak finds a NaN or an infinity anywhere: audio that
        // cannot be measured is left alone
        var peak = 0f;
        foreach (var sample in samples)
        {
            peak = Math.Max(peak, Math.Abs(sample));
        }

        if (!(peak > 0f) || !float.IsFinite(peak))
        {
            return -1;
        }

        // The complete frames find the burst; a final frame shorter than 10 ms is analyzed too, so that the check of
        // what follows the burst sees every sample that the clearing would remove
        var analyzedCount = (samples.Length + TailFrameLength - 1) / TailFrameLength;
        var peakDecibels = 20.0 * Math.Log10(peak);
        var level = new double[analyzedCount];
        var ratio = new double[analyzedCount];
        var crossing = new double[analyzedCount];
        for (var frame = 0; frame < analyzedCount; frame++)
        {
            AnalyzeFrame(samples, frame * TailFrameLength, peak, out level[frame], out ratio[frame], out crossing[frame]);
        }

        // The last strong noise frame, then the frames of the burst before it
        var last = frameCount - 1;
        while (last >= 0 && !(ratio[last] >= TailNoiseRatio && level[last] >= TailFloorDecibels))
        {
            last--;
        }

        if (last < 0)
        {
            return -1;
        }

        var first = last;
        var gap = 0;
        for (var frame = last - 1; frame >= 0 && gap <= TailMaxGapFrames; frame--)
        {
            if (ratio[frame] >= TailWeakNoiseRatio && crossing[frame] >= TailWeakCrossingRate)
            {
                first = frame;
                gap = 0;
            }
            else if (ratio[frame] < TailGapVoicedMaxRatio && level[frame] + peakDecibels >= TailSilenceFloorDecibels)
            {
                // A clearly voiced frame above the silence floor is speech, not a gap inside the noise: the burst
                // starts after it
                break;
            }
            else
            {
                gap++;
            }
        }

        if (last + 1 - first < TailMinBurstFrames || !HasVoicedFrameBefore(level, ratio, first, peakDecibels))
        {
            return -1;
        }

        // Speech after the noise is not a tail: the noise is only a tail when nothing but silence or the dying
        // away of the voice follows it until the end of the part
        var burstLevel = double.MinValue;
        for (var frame = first; frame <= last; frame++)
        {
            burstLevel = Math.Max(burstLevel, level[frame]);
        }

        return IsSilentAfter(level, ratio, last + 1, burstLevel, peakDecibels)
            ? first * TailFrameLength
            : -1;
    }

    /// <summary>
    ///     Decides whether a voiced frame precedes the noise run, which is the evidence that the noise comes after
    ///     speech (a tail) and is not the opening sound of the part.
    /// </summary>
    /// <param name="level">The level of every frame, in dB below the peak of the part.</param>
    /// <param name="ratio">The first-difference energy ratio of every frame (low for a voiced frame).</param>
    /// <param name="first">The first frame of the noise run; only the frames before it are examined.</param>
    /// <param name="peakDecibels">The peak of the part in dBFS, which turns a level into an absolute one.</param>
    /// <returns>True when at least one frame before <paramref name="first"/> is voiced.</returns>
    /// <remarks>
    ///     A voiced frame is a frame at or above <see cref="TailSilenceFloorDecibels"/> (-70 dBFS) that is not
    ///     noise-like (a first-difference ratio under <see cref="TailVoicedMaxRatio"/>), the same classification
    ///     that <see cref="IsSilentAfter"/> uses after the burst. Leading silence, leading noise-like sound and a
    ///     burst that starts at the first frame therefore have no voiced frame before the burst, and the candidate is
    ///     rejected.
    /// </remarks>
    private static bool HasVoicedFrameBefore(double[] level, double[] ratio, int first, double peakDecibels)
    {
        for (var frame = 0; frame < first; frame++)
        {
            if (level[frame] + peakDecibels >= TailSilenceFloorDecibels && ratio[frame] < TailVoicedMaxRatio)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Decides whether the frames from <paramref name="start"/> to the end of the part hold only silence, more
    ///     noise or the dying away of the voice, so that a noise run before them is a tail and not a sound inside the
    ///     utterance.
    /// </summary>
    /// <param name="level">The level of every frame, in dB below the peak of the part.</param>
    /// <param name="ratio">The first-difference energy ratio of every frame (low for a voiced frame).</param>
    /// <param name="start">The first frame after the noise run.</param>
    /// <param name="burstLevel">The loudest level of the noise run, in dB below the peak of the part.</param>
    /// <param name="peakDecibels">The peak of the part in dBFS, which turns a level into an absolute one.</param>
    /// <returns>True when only silence, noise or a decaying voiced tail follows the noise run.</returns>
    /// <remarks>
    ///     <para>
    ///     Every frame from <paramref name="start"/> to the end (the last may be a partial one) is classified, in this
    ///     order, and the first rule that applies decides:
    ///     </para>
    ///     <list type="number">
    ///         <item>louder than the burst minus <see cref="TailDecayMarginDecibels"/> (6 dB): not a tail, the
    ///         candidate is rejected;</item>
    ///         <item>an absolute level under <see cref="TailSilenceFloorDecibels"/> (-70 dBFS): silence, skipped;</item>
    ///         <item>a first-difference ratio of at least <see cref="TailVoicedMaxRatio"/> (noise-like): more of the
    ///         noise, skipped;</item>
    ///         <item>otherwise a voiced frame above the silence floor, however quiet. It is part of a decaying tail
    ///         only if all of these hold, and the candidate is rejected otherwise: at most
    ///         <see cref="TailMaxVoicedFrames"/> (14, 140 ms) voiced frames; none more than
    ///         <see cref="TailMaxRiseDecibels"/> (6 dB) above the quietest voiced frame before it (no new onset);
    ///         none in the last <see cref="TailMinSilentFrames"/> (3, 30 ms) frames of the part (a voiced sound that
    ///         runs to the end is not a tail); and the frames decay (see <see cref="ShowsDecay"/>): from
    ///         <see cref="TailMinDecayFrames"/> (3) voiced frames on, the mean level of the second half at least
    ///         <see cref="TailMinDecayDecibels"/> (2 dB) below that of the first half; with one or two voiced frames
    ///         every frame at or under <see cref="TailShortRunCeilingDecibels"/> (-60 dBFS) and, with two, the second
    ///         at least 2 dB below the first (a steady short sound is speech, not the dying away of the voice).</item>
    ///     </list>
    ///     <para>
    ///     There is no other level threshold: the only boundaries are the absolute silence floor, the relative
    ///     6 dB margin to the burst and the absolute ceiling of a short run. Limits that remain, by design: a sound
    ///     under the silence floor is silence however it looks; a noise-like frame (a high share of its energy in the
    ///     fast changes, measured by the first difference alone, without the zero-crossing rate) between the floor and
    ///     6 dB under the burst is more of the noise, so a quiet tonal sound of more than 2 kHz is judged as noise
    ///     (two of the 247 real noise-like frames after a burst cross zero under the burst's rate, one of them in a
    ///     fixed case, so the rate is not required here); and a single steady voiced frame (10 ms) at or under
    ///     -60 dBFS is cleared with the burst, because one frame cannot show whether it decays.
    ///     </para>
    /// </remarks>
    private static bool IsSilentAfter(double[] level, double[] ratio, int start, double burstLevel, double peakDecibels)
    {
        var voicedLevels = new List<double>();
        var lastVoiced = -1;
        var quietest = double.MaxValue;
        for (var frame = start; frame < level.Length; frame++)
        {
            if (level[frame] > burstLevel - TailDecayMarginDecibels)
            {
                return false;
            }

            if (level[frame] + peakDecibels < TailSilenceFloorDecibels || ratio[frame] >= TailVoicedMaxRatio)
            {
                continue;
            }

            if (voicedLevels.Count >= TailMaxVoicedFrames || level[frame] > quietest + TailMaxRiseDecibels)
            {
                return false;
            }

            voicedLevels.Add(level[frame]);
            quietest = Math.Min(quietest, level[frame]);
            lastVoiced = frame;
        }

        return lastVoiced < level.Length - TailMinSilentFrames && ShowsDecay(voicedLevels, peakDecibels);
    }

    /// <summary>
    ///     Decides whether the voiced frames after the burst (their levels in dB below the peak of the part) are the
    ///     dying away of the voice.
    /// </summary>
    /// <param name="voicedLevels">The levels of the voiced frames after the burst, in order.</param>
    /// <param name="peakDecibels">The peak of the part in dBFS, which turns a level into an absolute one.</param>
    /// <returns>True when the frames decay.</returns>
    /// <remarks>
    ///     From <see cref="TailMinDecayFrames"/> (3) frames on, the mean of the second half must be at least
    ///     <see cref="TailMinDecayDecibels"/> below the mean of the first half (the middle frame of an odd count
    ///     belongs to both halves). A run of one or two frames is too short to show a trend and must show an explicit
    ///     rule instead: every frame at or under <see cref="TailShortRunCeilingDecibels"/> (-60 dBFS), and with two
    ///     frames the second at least <see cref="TailMinDecayDecibels"/> below the first. A steady short sound, or
    ///     one that is louder than the ceiling, is speech and is not a tail. No frames at all (silence only) is
    ///     decaying.
    /// </remarks>
    private static bool ShowsDecay(List<double> voicedLevels, double peakDecibels)
    {
        if (voicedLevels.Count < TailMinDecayFrames)
        {
            return voicedLevels.All(level => level + peakDecibels <= TailShortRunCeilingDecibels)
                && (voicedLevels.Count < 2 || voicedLevels[0] - voicedLevels[1] >= TailMinDecayDecibels);
        }

        var half = (voicedLevels.Count + 1) / 2;
        var first = voicedLevels.Take(half).Average();
        var second = voicedLevels.Skip(voicedLevels.Count / 2).Average();
        return first - second >= TailMinDecayDecibels;
    }

    /// <summary>
    ///     Measures one frame (the last frame of a part may be shorter than <see cref="TailFrameLength"/>): its level,
    ///     how much of its energy a first difference keeps (high for noise, low for a voiced sound) and its
    ///     zero-crossing rate.
    /// </summary>
    private static void AnalyzeFrame(float[] samples, int offset, float peak, out double levelDecibels, out double differenceRatio, out double crossingRate)
    {
        var length = Math.Min(TailFrameLength, samples.Length - offset);
        double energy = 0;
        double differenceEnergy = 0;
        var crossings = 0;
        for (var i = offset; i < offset + length; i++)
        {
            double sample = samples[i];
            energy += sample * sample;
            if (i > offset)
            {
                var difference = sample - samples[i - 1];
                differenceEnergy += difference * difference;
                if (float.IsNegative(samples[i]) != float.IsNegative(samples[i - 1]))
                {
                    crossings++;
                }
            }
        }

        levelDecibels = 10.0 * Math.Log10((energy / length / ((double)peak * peak)) + 1e-18);
        differenceRatio = differenceEnergy / (energy + 1e-20);
        crossingRate = length > 1 ? (double)crossings / (length - 1) : 0.0;
    }

    private float[] RunInference(long[] paddedIds, float[] style, float speed)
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
