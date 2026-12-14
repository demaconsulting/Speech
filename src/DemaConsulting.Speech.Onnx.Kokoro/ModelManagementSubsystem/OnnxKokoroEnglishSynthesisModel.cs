using DemaConsulting.Speech.AudioSubsystem;
using DemaConsulting.Speech.ModelManagementSubsystem;
using DemaConsulting.Speech.Onnx.Kokoro.SynthesisSubsystem;
using DemaConsulting.Speech.Onnx.OnnxRuntimeSubsystem;
using DemaConsulting.Speech.SynthesisSubsystem;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;
using Microsoft.ML.OnnxRuntime;

namespace DemaConsulting.Speech.Onnx.Kokoro.ModelManagementSubsystem;

/// <summary>
///     Real, production <see cref="ISynthesisModel"/> backing Kokoro-82M v1.0, run directly
///     through ONNX Runtime with no bundled native inference engine.
/// </summary>
/// <remarks>
///     <b>Phonemization</b>: Kokoro v1.0 is a materially different release from earlier Kokoro
///     variants (upstream <c>hexgrad/Kokoro-82M</c> v1.0,
///     re-exported as bare ONNX by <c>onnx-community/Kokoro-82M-v1.0-ONNX</c>) with its own
///     tokenizer, its own per-voice style-vector file format, and - critically - no bundled
///     phonemizer at all: this v1.0 ONNX export performs
///     only the final waveform-generation forward pass, leaving text-to-phoneme conversion
///     entirely to the caller. This class owns that responsibility itself: its text analysis
///     (<see cref="TextAnalyzer"/>) and the <see cref="OnnxKokoroSynthesisEngine"/>'s English phonemization
///     (from the CMU Pronouncing Dictionary, rendered as Kokoro's phoneme symbols).
///     <para>
///     <b>Download provenance</b>: the model's files are originally published at
///     <c>https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX</c> (resolved via its
///     <c>resolve/main/...</c> raw-file URLs below). This project's development sandbox could not
///     reach Hugging Face directly (network policy), so the exact same bytes were instead fetched
///     through a locally configured download mirror and verified in place; the SHA-256 checksums
///     recorded in <see cref="BundleContents"/> were computed directly against those
///     downloaded bytes in this sandbox, not copied from any third-party listing.
///     </para>
///     <para>
///     <b>Download source</b>: the model is installed from one bundle on this project's <c>models</c>
///     GitHub release (<see cref="Bundles"/>, <c>kokoro-en-v1.0-int8-b2.zip</c>), so a user needs no
///     Hugging Face access. The zip holds the vendor files of <see cref="BundleContents"/> (the voices
///     unmodified, the model graph derived from the upstream graph, see below)
///     together with the Apache-2.0 <c>LICENSE</c>, a <c>NOTICE</c>, a <c>README.txt</c> and a
///     <c>model.json</c> that records each file's original URL. The zip itself is pinned by its
///     SHA-256, and every extracted file is checked again against its own pin in
///     <see cref="BundleContents"/>. A configured download mirror serves the zip at
///     <c>{mirror}/kokoro-onnx-v1_0-en/kokoro-en-v1.0-int8-b2.zip</c>. The earlier bundle
///     <c>kokoro-en-v1.0-int8-b1</c> (all files unmodified) stays on the release; an installation made from it keeps
///     working (the engine feeds a graph without the <c>max_duration</c> input as before) and is upgraded to the
///     current bundle by the next download (<c>DownloadAsync</c> or <c>speech-cli download kokoro-onnx-v1_0-en</c>,
///     no <c>--force</c> needed): the new bundle is installed beside the old one and the store switches to it, so the
///     old files stay usable until the switch and are kept as the previous bundle afterwards.
///     </para>
///     <para>
///     <b>Derived graph</b>: the shipped <c>onnx/model_quantized.onnx</c> is not the upstream file
///     (<see cref="UpstreamModelFile"/>, kept as provenance) but a graph derived from it by the model bundler's
///     <c>kokoro-duration-cap</c> transformation, which adds the optional <c>int64</c> input <c>max_duration</c>
///     (an upper bound, in frames, per input token) applied to the predicted token durations by a <c>Min</c> node,
///     and the <c>int64</c> output <c>duration</c> (the durations the decoder used). The weights and every other node
///     are the upstream bytes, and the waveform is bit-identical while <c>max_duration</c> does not bind; the
///     engine uses the input to cap the final sonorant of short lines (see <see cref="OnnxKokoroSynthesisEngine"/>).
///     The graph carries a <c>metadata_props</c> note that states the modification (Apache-2.0 section 4(b)). The
///     derivation is reproducible from the pinned upstream file, and both SHA-256 pins are compiled in.
///     </para>
///     <para>
///     <b>Graph variant</b>: the
///     <c>int8</c> (<c>model_quantized</c>) ONNX graph variant (92,361,116 bytes) was chosen over
///     the <c>fp16</c> variant (163,234,740 bytes) because the fp16 graph overflows to NaN - heard as
///     digital silence - for roughly one in ten inputs on the CPU execution provider, while the int8
///     graph produced none in a 150-sentence probe, runs at the same speed (real-time factor ~0.27
///     on CPU), and downloads about 71 MB less.
///     </para>
///     <para>
///     <b>License</b>: Apache License 2.0, matching the license family of the upstream
///     <c>hexgrad/Kokoro-82M</c> model lineage.
///     </para>
///     <para>
///     <b>Voice subset (Stage 2)</b>: this release ships 54 named voices across multiple
///     languages; this class declares only its 29 American/British <b>English</b> voices,
///     because its English phonemization only converts English text
///     to phonemes - feeding, say, the model's Japanese or Mandarin voices through an
///     English-only phonemizer would mispronounce their own language's text, so those 25
///     non-English voices are deliberately left undeclared rather than silently mismatched to
///     a phonemizer that cannot serve them. A later class supporting another source language
///     would phonemize differently and could then declare its own matching voice subset.
///     <b>Caveat for the British voices</b>: the phonemes are always General American, so a British voice
///     speaks American pronunciations in its own voice quality (for example the <c>r</c> in <c>car</c> is
///     pronounced). Their listening quality has not been evaluated separately; British English phonemes
///     are deferred.
///     Adding a further English voice later is purely additive: download and verify its
///     <c>.bin</c> file, add one <see cref="VoiceOrder"/>/<see cref="VoiceLabels"/> entry and
///     one <see cref="BundleContents"/> file entry, and publish a new bundle revision (the next
///     <c>-bN</c>) whose pin replaces the one in <see cref="Bundles"/>; no other code in this class
///     needs to change.
///     </para>
///     <para>
///     <b>Style vectors are indexed by utterance length, not just voice identity</b>: each
///     voice's <c>.bin</c> file is a flattened <c>(rows, 256)</c> float32 array, and the row
///     selected for one utterance depends on that utterance's own phoneme-token count - see
///     <see cref="OnnxKokoroSynthesisEngine.Generate"/>'s row-selection logic, which mirrors
///     the proven Python reference pipeline exactly. Every named voice (for example
///     <c>af_heart</c>) is <c>(510, 256)</c> (522,240 bytes - confirmed by exact arithmetic:
///     <c>510 * 256 * 4 bytes = 522,240 bytes</c>); the one exception is the bundled default
///     blend voice, <c>af</c> (with no name suffix), which is <c>(512, 256)</c>
///     (524,288 bytes) - a genuinely different shape confirmed directly against its downloaded
///     bytes, not a data-entry mistake.
///     </para>
/// </remarks>
public sealed class OnnxKokoroEnglishSynthesisModel : ISynthesisModel
{
    /// <summary>The stable catalog identifier for this model.</summary>
    public const string ModelId = "kokoro-onnx-v1_0-en";

    /// <summary>The parameter id used for this model's voice-selection <see cref="ChoiceParameter"/>.</summary>
    public const string VoiceParameterId = "voice";

    /// <summary>The relative install path of the downloaded ONNX model graph (also read by the model bundler tool).</summary>
    internal const string ModelRelativeInstallPath = "onnx/model_quantized.onnx";

    /// <summary>The default voice used when no selection is supplied.</summary>
    private const string DefaultVoice = "af_heart";

    /// <summary>
    ///     Test-only seam that, when set, creates the ONNX <see cref="InferenceSession"/> instead of
    ///     <see cref="OnnxExecutionProviderSelector.Create"/>.
    /// </summary>
    /// <remarks>
    ///     Lets a test substitute a derived session that records its own disposal through the public
    ///     <c>Dispose(bool)</c> override point, so it can verify the session is released when a later
    ///     step (reading a voice file, constructing the vocabulary or phonemizer) fails - something
    ///     otherwise unobservable from outside this method, since the local <c>session</c> variable
    ///     is never exposed to callers on a failure path. Production callers never set this; it
    ///     exists solely for <c>DemaConsulting.Speech.Onnx.Kokoro.Tests</c> (see
    ///     <c>InternalsVisibleTo</c> in this project's <c>.csproj</c>).
    /// </remarks>
    internal static Func<string, IReadOnlyList<string>?, Action<InferenceSession>?, InferenceSession>? SessionFactory { get; set; }

    /// <summary>
    ///     This package's own verified voice subset, in <see cref="BundleContents"/>/speaker-id
    ///     order (index = the integer speaker id <see cref="ISynthesisModel.ResolveSpeakerId"/>
    ///     resolves a selection to). Limited to the model's American/British English voices,
    ///     because this class's English phonemization only handles
    ///     English text - see the type-level remarks for why the model's remaining
    ///     non-English-language voices are out of scope for this class.
    /// </summary>
    private static readonly IReadOnlyList<string> VoiceOrder =
    [
        "af_heart", "af_alloy", "af_aoede", "af_bella", "af_jessica", "af_kore", "af_nicole",
        "af_nova", "af_river", "af_sarah", "af_sky", "af",
        "am_adam", "am_echo", "am_eric", "am_fenrir", "am_liam", "am_michael", "am_onyx",
        "am_puck", "am_santa",
        "bf_alice", "bf_emma", "bf_isabella", "bf_lily",
        "bm_daniel", "bm_fable", "bm_george", "bm_lewis",
    ];

    /// <summary>The human-readable labels shown for each entry in <see cref="VoiceOrder"/>, in the same order.</summary>
    private static readonly IReadOnlyList<string> VoiceLabels =
    [
        "Heart (US female)", "Alloy (US female)", "Aoede (US female)", "Bella (US female)",
        "Jessica (US female)", "Kore (US female)", "Nicole (US female)", "Nova (US female)",
        "River (US female)", "Sarah (US female)", "Sky (US female)", "Default blend (US female)",
        "Adam (US male)", "Echo (US male)", "Eric (US male)", "Fenrir (US male)",
        "Liam (US male)", "Michael (US male)", "Onyx (US male)", "Puck (US male)",
        "Santa (US male)",
        "Alice (British female)", "Emma (British female)", "Isabella (British female)",
        "Lily (British female)",
        "Daniel (British male)", "Fable (British male)", "George (British male)",
        "Lewis (British male)",
    ];

    /// <summary>
    ///     The shared English text analyzer: created on first use (the analyzer loads its data lazily) and then
    ///     shared by every instance, because it is immutable and thread-safe. It selects the annotations the Kokoro
    ///     phonemization uses: normalization, reading and part of speech (the tag tells the noun <i>will</i> from the
    ///     auxiliary, which the renderer weakens).
    /// </summary>
    private static readonly Lazy<EnglishTextAnalyzer> SharedAnalyzer = new(
        () => new EnglishTextAnalyzer(new EnglishTextAnalyzerOptions
        {
            Annotations = TextEnAnnotationSelection.Normalization | TextEnAnnotationSelection.Reading | TextEnAnnotationSelection.PartOfSpeech,
        }));

    /// <summary>
    ///     The execution provider names this instance attempts, in order, before falling back to
    ///     CPU - forwarded unchanged to <see cref="OnnxExecutionProviderSelector.Create"/>. See
    ///     this class's constructor remarks.
    /// </summary>
    private readonly IReadOnlyList<string>? _preferredExecutionProviderNames;

    /// <summary>
    ///     Initializes a new instance of the <see cref="OnnxKokoroEnglishSynthesisModel"/> class,
    ///     using <see cref="OnnxExecutionProviderSelector.DefaultProviderNames"/> (CPU-only).
    /// </summary>
    public OnnxKokoroEnglishSynthesisModel()
        : this(null)
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="OnnxKokoroEnglishSynthesisModel"/> class,
    ///     attempting <paramref name="preferredExecutionProviderNames"/> before falling back to
    ///     CPU.
    /// </summary>
    /// <param name="preferredExecutionProviderNames">
    ///     The ordered, accelerated execution provider names to attempt first (for example
    ///     <c>"DmlExecutionProvider"</c>), or <see langword="null"/> to use
    ///     <see cref="OnnxExecutionProviderSelector.DefaultProviderNames"/> (CPU-only). A host
    ///     application that wants GPU acceleration adds the matching native runtime package
    ///     itself (for example <c>Microsoft.ML.OnnxRuntime.DirectML</c>) and passes the matching
    ///     provider name here; this class never references a provider-specific package itself -
    ///     see <see cref="OnnxExecutionProviderSelector"/>'s remarks for the full rationale.
    /// </param>
    public OnnxKokoroEnglishSynthesisModel(IReadOnlyList<string>? preferredExecutionProviderNames)
    {
        _preferredExecutionProviderNames = preferredExecutionProviderNames;
    }

    /// <inheritdoc/>
    public string Id => ModelId;

    /// <inheritdoc/>
    public string DisplayName => "Kokoro v1.0 English (int8, 29 voices)";

    /// <summary>
    ///     <inheritdoc/>
    ///     See the type-level remarks' "License" paragraph.
    /// </summary>
    public string LicenseName => "Apache-2.0";

    /// <inheritdoc/>
    public Uri? LicenseUrl { get; } = new("https://www.apache.org/licenses/LICENSE-2.0");

    /// <inheritdoc/>
    /// <remarks>
    ///     The English text analysis of <c>DemaConsulting.Speech.Text.En</c>: it writes out numbers, dates,
    ///     currency and abbreviations and chooses the reading of each heteronym (<c>record</c> the noun or the
    ///     verb), which the synthesis engine uses when it phonemizes the text.
    /// </remarks>
    public ITextAnalyzer? TextAnalyzer => SharedAnalyzer.Value;

    /// <inheritdoc/>
    public SpeechModelRole Role => SpeechModelRole.Synthesis;

    /// <inheritdoc/>
    /// <remarks>
    ///     Declares exactly one tunable parameter: a closed-set voice/speaker selection. See the
    ///     type-level remarks for
    ///     why only 29 of 54 upstream voices are currently declared.
    /// </remarks>
    public IReadOnlyList<ISpeechModelParameter> Parameters { get; } =
    [
        new ChoiceParameter(
            VoiceParameterId,
            "Voice",
            "Selects one of this model's verified voices (accent and gender differ; this " +
            "release has no separate emotion-style control).",
            VoiceOrder
                .Zip(VoiceLabels, (value, label) => new ChoiceParameterOption(value, label))
                .ToList(),
            DefaultVoice),
    ];

    /// <inheritdoc/>
    /// <remarks>
    ///     Kokoro has no native inline Natural Language Audio Tag support: the profile (see
    ///     <see cref="ISynthesisModel.CapabilityProfile"/>) strips unsupported tags to plain narration and
    ///     renders pauses as real inserted silence for a model declaring
    ///     <see cref="SpeechModelAudioTagSupport.None"/>.
    /// </remarks>
    public SpeechModelAudioTagSupport AudioTagSupport => SpeechModelAudioTagSupport.None;

    /// <inheritdoc/>
    /// <remarks>
    ///     The library's default profile followed by one change: the clause pieces of a sentence (the core chunker splits
    ///     at every comma, semicolon and colon) are joined again, so the voice speaks a sentence as one utterance with its
    ///     commas, as it was trained to, and the voice's own padding of every call does not stack up into a long gap at a
    ///     comma; see <see cref="KokoroCapabilityProfile"/> for the reasons and the limits.
    /// </remarks>
    IModelCapabilityProfile ISynthesisModel.CapabilityProfile => KokoroCapabilityProfile.Instance;

    /// <summary>
    ///     The name of the <c>models</c>-release bundle that carries this model's vendor files (see
    ///     <see cref="BundleContents"/>): the voices unmodified and the model graph derived from the upstream graph (see
    ///     <see cref="UpstreamModelFile"/>).
    /// </summary>
    internal const string BundleName = "kokoro-en-v1.0-int8-b2";

    /// <summary>
    ///     The SHA-256 of the upstream <c>onnx/model_quantized.onnx</c> graph (92,361,116 bytes), the input of the
    ///     derivation that produces the shipped graph.
    /// </summary>
    internal const string UpstreamModelSha256 = "fbae9257e1e05ffc727e951ef9b9c98418e6d79f1c9b6b13bd59f5c9028a1478";

    /// <summary>
    ///     The SHA-256 of the shipped, derived <c>onnx/model_quantized.onnx</c> graph (see
    ///     <see cref="UpstreamModelFile"/>).
    /// </summary>
    internal const string DerivedModelSha256 = "b78235830c1c4b0b3e61ff4f6610f81012bbd39e9235d5eb567a40c7ab4c6bdd";

#pragma warning disable S1075 // This model's download URLs are intentionally compiled-in, reviewed literals - the whole point of a catalog entry is to name specific, checksum-verified release assets.
    /// <summary>
    ///     The original, unmodified upstream ONNX graph (original URL and SHA-256 pin) from which the shipped graph in
    ///     <see cref="BundleContents"/> is derived.
    /// </summary>
    /// <remarks>
    ///     Kept as provenance and as the input of the reproducible derivation: the non-shipped
    ///     <c>DemaConsulting.Speech.ModelBundler</c> tool resolves this file, applies its <c>kokoro-duration-cap</c>
    ///     transformation and proves that the result has the SHA-256 of the derived entry of
    ///     <see cref="BundleContents"/>. The graph differs from the upstream graph only by the added <c>max_duration</c>
    ///     input, the <c>Min</c> node that applies it, the <c>duration</c> output and a metadata note; the weights and
    ///     every other node are the upstream bytes. Immutable and safe to share across threads.
    /// </remarks>
    internal static SpeechModelDownloadFile UpstreamModelFile { get; } = new(
        new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/onnx/model_quantized.onnx"),
        UpstreamModelSha256,
        ModelRelativeInstallPath);
#pragma warning restore S1075

    /// <summary>
    ///     The vendor files of the <see cref="BundleName"/> bundle: the derived ONNX model graph plus this
    ///     model's 29 verified English voice style vectors, each with its original upstream URL,
    ///     SHA-256 pin and install path.
    /// </summary>
    /// <remarks>
    ///     This is the single source of truth for the per-file pins: <see cref="Bundles"/> uses it as
    ///     the bundle's contents (so the installer checks every extracted file against these pins), and
    ///     the non-shipped <c>DemaConsulting.Speech.ModelBundler</c> tool (which
    ///     sees this member through <c>InternalsVisibleTo</c>) packs exactly these files into the
    ///     bundle, so no SHA-256 is declared twice. The first entry is the derived graph (its URL is the
    ///     upstream graph's, kept as provenance; its pin is <see cref="DerivedModelSha256"/>); the voices are
    ///     unmodified upstream files. Immutable and safe to share across threads.
    /// </remarks>
#pragma warning disable S1075 // This model's download URLs are intentionally compiled-in, reviewed literals - the whole point of a catalog entry is to name specific, checksum-verified release assets.
    internal static SpeechModelDownloadDescriptor BundleContents { get; } = new(
    [
        new SpeechModelDownloadFile(
            UpstreamModelFile.Uri,
            DerivedModelSha256,
            ModelRelativeInstallPath),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_heart.bin"),
            "d583ccff3cdca2f7fae535cb998ac07e9fcb90f09737b9a41fa2734ec44a8f0b",
            "voices/af_heart.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_alloy.bin"),
            "c4a6b876047fd7fb472edf4ebd63cfac7c3b958a7cae7c106e8f038ca6308c45",
            "voices/af_alloy.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_aoede.bin"),
            "4a004c33430762e2461eedb2013fad808ef4ab3121f5300f554476caf58d8361",
            "voices/af_aoede.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_bella.bin"),
            "f69d836209b78eb8c66e75e3cda491e26ea838a3674257e9d4e5703cbaf55c8b",
            "voices/af_bella.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_jessica.bin"),
            "a240a5e3c15b43563d6e923bdca8ef5613a23471d9b77653694012435df23bd8",
            "voices/af_jessica.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_kore.bin"),
            "9be5221b6a941c04b561959b8ff0b06e809444dcc4ab7e75a7b23606f691819e",
            "voices/af_kore.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_nicole.bin"),
            "cd2191ab31b914ed7b318416b0e4440fdf392ddad9106a060819aa600a64f59a",
            "voices/af_nicole.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_nova.bin"),
            "18778272caa0d0eebaea251c35fd635f038434f9eee5e691d02a174bd328414f",
            "voices/af_nova.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_river.bin"),
            "00a2bcf82b1d86e8f19902ede58c65ccf6c0e43b44b7d74fad54e5d8933c9c30",
            "voices/af_river.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_sarah.bin"),
            "4409fbc125afabacc615d94db5398d847006a737b0247d6892b7a9a0007a2f0a",
            "voices/af_sarah.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af_sky.bin"),
            "4435255c9744f3f31659e0d714ab7689bf65d9e77ec1cce060f083912614f0b9",
            "voices/af_sky.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/af.bin"),
            "a4f11d9d055a12bfa0db2668a3e4f0ef8fd1f1ccca69494479718e44dbf9e41a",
            "voices/af.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/am_adam.bin"),
            "162b035ed91cfc48b6046982184c645f72edcdd1b82843347f605d7bf7b15716",
            "voices/am_adam.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/am_echo.bin"),
            "3968b92c3c4cd1c4416dbded36c13eaa388a90d5788d02a13e4d781f5f8cf3c3",
            "voices/am_echo.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/am_eric.bin"),
            "e8b5be17edd1e3636901ce7598baafe2dc8dd8ff707a0c23bf9e461add7e2832",
            "voices/am_eric.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/am_fenrir.bin"),
            "c27989f741f7ee34d273a39d8a595cc0837d35f5ced9a29b7cc162614616df43",
            "voices/am_fenrir.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/am_liam.bin"),
            "52403be32fd047c6a44517cb0bcd6b134f2a18baa73e70ef41651e0eab921ade",
            "voices/am_liam.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/am_michael.bin"),
            "1d1f21dd8da39c30705cd4c75d039d265e9bc4a2a93ed09bc9e1b1225eb95ba1",
            "voices/am_michael.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/am_onyx.bin"),
            "da5d135b424164916d75a68ffb4c2abce3d7d5ccc82dd1ee6cf447ce286145e6",
            "voices/am_onyx.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/am_puck.bin"),
            "fcf73c989033e9233e0b98713eca600c8c74dcc1614b37009d5450ff4a2274a0",
            "voices/am_puck.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/am_santa.bin"),
            "61150cf726ab6c5ed7a99f90a304f91f5a72c00c592e89ec94e5df11c319227a",
            "voices/am_santa.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/bf_alice.bin"),
            "08afa6ba24da61ea5e8efa139e5aadc938d83f0a6da5a900adaf763ac1da5573",
            "voices/bf_alice.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/bf_emma.bin"),
            "669fe0647f9dd04fcab92f1439a40eeb4c8b4ab1f82e4996fe3d918ce4a63b73",
            "voices/bf_emma.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/bf_isabella.bin"),
            "3754352c4aaa46d17f27654ab7518d65b62ad6163a0f55a5f4330c2da2c4e94f",
            "voices/bf_isabella.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/bf_lily.bin"),
            "5e0ee32ebe64a467124976b14e69590746f1c4ce41a12b587a50c862edfea335",
            "voices/bf_lily.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/bm_daniel.bin"),
            "6b3194bbceffb746733cbc22c8f593dd44e401a71d53895a2dca891bc595a1e8",
            "voices/bm_daniel.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/bm_fable.bin"),
            "f889083196807b4adb15e9204252165f503b8d33d3982e681c52443c49d798f1",
            "voices/bm_fable.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/bm_george.bin"),
            "c4b235a4c1f2cd3b939fed08b899ce9385638b763f7b73a59616c4fc9bd6c9bc",
            "voices/bm_george.bin"),
        new SpeechModelDownloadFile(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/voices/bm_lewis.bin"),
            "b8f671cef828c30e66fdf0b0756a76bba58f6bb3398cbbf27058642acbcedb97",
            "voices/bm_lewis.bin"),
    ]);
#pragma warning restore S1075

    /// <summary>
    ///     The <c>models</c>-release bundle this model installs from: one zip holding the
    ///     files of <see cref="BundleContents"/> (voices unmodified, graph derived), pinned by the zip's own SHA-256.
    /// </summary>
    /// <remarks>
    ///     Public so a host or a mirror administrator can list exactly which zip (name, URL and
    ///     SHA-256) this model downloads. The zip pin is the published asset's checksum; the
    ///     bundle bytes are reproducible, so the pin never changes for this bundle revision.
    ///     Declared after <see cref="BundleContents"/> because static initializers run in textual
    ///     order. Immutable and safe to share across threads.
    /// </remarks>
    public static IReadOnlyList<SpeechModelBundle> Bundles { get; } =
    [
        new SpeechModelBundle(
            new Uri(SpeechModelBundle.ModelsReleaseBaseUri, BundleName + ".zip"),
            "ee3c2fbf27414fd22879cea596751197b2ad021930d7972dce9aad824e2cf361",
            BundleContents),
    ];

    /// <inheritdoc/>
    /// <remarks>
    ///     Declares the single zip of <see cref="Bundles"/>; <see cref="InstallAsync"/> then extracts
    ///     the ONNX model graph plus this model's 29 verified English voice style vectors (the files
    ///     of <see cref="BundleContents"/>). This model's phoneme vocabulary is
    ///     not downloaded at all - it is embedded directly in this package (see
    ///     <see cref="KokoroPhonemeVocabulary"/>), since it is small, fixed, and versioned together
    ///     with this class's own token-id handling code. See the type-level remarks for the exact
    ///     byte counts and SHA-256 provenance.
    /// </remarks>
    public SpeechModelDownloadDescriptor DownloadDescriptor { get; } = SpeechModelBundle.CreateDescriptor(Bundles);

    /// <summary>
    ///     Extracts and verifies the downloaded bundle of <see cref="Bundles"/> in the staging
    ///     directory, leaving the vendor files at their install paths and the bundle's license
    ///     files under <c>licenses/kokoro-en-v1.0-int8-b2/</c>.
    /// </summary>
    /// <param name="stagedFilesDirectory">The staging directory holding the downloaded, checksum-verified zip.</param>
    /// <param name="cancellationToken">A token to observe while extracting.</param>
    /// <returns>A task that completes once the bundle is extracted and the zip is deleted.</returns>
    /// <remarks>
    ///     Delegates to <see cref="SpeechModelBundle.InstallAsync"/>, which rejects any unsafe entry
    ///     name, any extra or missing file, and any file whose SHA-256 differs from its pin in
    ///     <see cref="BundleContents"/>; an exception here leaves no partial install.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when <paramref name="stagedFilesDirectory"/> is null or empty.</exception>
    /// <exception cref="InvalidDataException">Thrown when the zip or one of its files fails verification.</exception>
    public Task InstallAsync(string stagedFilesDirectory, CancellationToken cancellationToken = default) =>
        SpeechModelBundle.InstallAsync(Bundles, stagedFilesDirectory, cancellationToken);

    /// <inheritdoc/>
    AudioFormat ISynthesisModel.PreferredAudioFormat => AudioFormat.Mono(OnnxKokoroSynthesisEngine.SampleRate);

    /// <summary>
    ///     Builds a loaded <see cref="OnnxKokoroSynthesisEngine"/> backend: creates the ONNX
    ///     Runtime session for the downloaded model graph (via
    ///     <see cref="OnnxExecutionProviderSelector"/>, using this instance's own constructor
    ///     -supplied preferred provider names), loads this model's embedded phoneme vocabulary and
    ///     English phonemization, and reads every declared voice's style-vector file into memory.
    /// </summary>
    /// <remarks>
    ///     The ONNX session is created before any voice-style file is read, so a missing or
    ///     unreadable voice file (or any other failure reading voices/constructing the vocabulary
    ///     or phonemization) can still occur after the session already exists. This method holds the
    ///     session in a local variable across that later work and disposes it itself in a
    ///     <see langword="catch"/> block before rethrowing if any of it fails, since the engine
    ///     that would otherwise own the session's lifetime is never constructed on that path -
    ///     this is the only way to avoid leaking the native session handle on a partial failure.
    /// </remarks>
    /// <inheritdoc/>
    public ISynthesisBackend CreateBackend(string installedModelDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(installedModelDirectory);

        var modelPath = Path.Combine(installedModelDirectory, Path.Combine(ModelRelativeInstallPath.Split('/')));
        var session = (SessionFactory ?? OnnxExecutionProviderSelector.Create)(
            modelPath,
            _preferredExecutionProviderNames,
            OnnxKokoroSynthesisEngine.RunProbeInference);

        try
        {
            var voiceStylesBySpeakerId = new Dictionary<int, float[]>();
            for (var speakerId = 0; speakerId < VoiceOrder.Count; speakerId++)
            {
                var voicePath = Path.Combine(installedModelDirectory, "voices", $"{VoiceOrder[speakerId]}.bin");
                var bytes = File.ReadAllBytes(voicePath);
                var floats = new float[bytes.Length / sizeof(float)];
                Buffer.BlockCopy(bytes, 0, floats, 0, bytes.Length);
                voiceStylesBySpeakerId[speakerId] = floats;
            }

            return new OnnxKokoroSynthesisEngine(
                session,
                new KokoroPhonemePipeline(new KokoroPhonemeVocabulary()),
                voiceStylesBySpeakerId);
        }
        catch
        {
            // Voice-file loading (or vocabulary/pipeline construction) failed after the ONNX
            // session was already created: ownership of the session never passed to the engine,
            // since the engine's constructor is never reached, so this method - not the
            // never-constructed engine - must dispose it here rather than leak the native
            // session handle.
            session.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Resolves the selected <see cref="VoiceParameterId"/> value in
    ///     <paramref name="parameterValues"/> to this class's own <see cref="VoiceOrder"/> index.
    /// </summary>
    /// <param name="parameterValues">
    ///     The untyped key-value bag supplied to <c>SpeechSynthesizerFactory.LoadAsync</c>, or
    ///     <see langword="null"/>.
    /// </param>
    /// <returns>
    ///     The speaker id for the selected voice; <see cref="DefaultVoice"/>'s index (<c>0</c>)
    ///     when <paramref name="parameterValues"/> is <see langword="null"/>, does not contain
    ///     <see cref="VoiceParameterId"/>, or contains a value that is not a declared option's
    ///     value.
    /// </returns>
    /// <remarks>
    ///     Never throws: an unrecognized or missing selection degrades to this model's own
    ///     declared default voice rather than failing synthesis.
    /// </remarks>
    int ISynthesisModel.ResolveSpeakerId(IReadOnlyDictionary<string, object>? parameterValues)
    {
        var selectedVoice = DefaultVoice;
        if (parameterValues is not null &&
            parameterValues.TryGetValue(VoiceParameterId, out var value) &&
            value is string voiceValue)
        {
            selectedVoice = voiceValue;
        }

        var defaultIndex = -1;
        for (var ordinal = 0; ordinal < VoiceOrder.Count; ordinal++)
        {
            if (string.Equals(VoiceOrder[ordinal], selectedVoice, StringComparison.Ordinal))
            {
                return ordinal;
            }

            if (string.Equals(VoiceOrder[ordinal], DefaultVoice, StringComparison.Ordinal))
            {
                defaultIndex = ordinal;
            }
        }

        return defaultIndex;
    }
}
