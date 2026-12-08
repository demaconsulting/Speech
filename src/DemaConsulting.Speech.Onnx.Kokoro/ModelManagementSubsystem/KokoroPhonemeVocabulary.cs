using System.Reflection;
using System.Text.Json;

namespace DemaConsulting.Speech.Onnx.Kokoro.ModelManagementSubsystem;

/// <summary>
///     Loads Kokoro v1.0's own character-level IPA phoneme vocabulary (one Unicode character
///     mapped to one integer token id) from this package's embedded copy of its
///     <c>tokenizer.json</c>, and converts a phoneme string into the token id sequence the ONNX
///     model expects.
/// </summary>
/// <remarks>
///     Confirmed directly from the real <c>onnx-community/Kokoro-82M-v1.0-ONNX</c>
///     <c>tokenizer.json</c> (downloaded and inspected in this project's development sandbox, and
///     re-embedded verbatim as <c>Resources/kokoro-v1.0-tokenizer.json</c>): the model consumes
///     a simple per-character vocabulary under the <c>model.vocab</c> JSON object - no
///     byte-pair-encoding or sub-word merging, unlike a typical text LLM tokenizer. A character
///     not present in the vocabulary (for example a stray symbol the phonemizer did not produce)
///     is simply dropped, matching the proven Python reference pipeline's own
///     <c>[vocab[c] for c in phonemes if c in vocab]</c> behavior exactly.
/// </remarks>
internal sealed class KokoroPhonemeVocabulary
{
    /// <summary>
    ///     The embedded resource name of Kokoro v1.0's own <c>tokenizer.json</c>, relative to this
    ///     assembly's default namespace.
    /// </summary>
    private const string ResourceName = "DemaConsulting.Speech.Onnx.Kokoro.Resources.kokoro-v1.0-tokenizer.json";

    /// <summary>
    ///     The maximum number of phoneme token ids the ONNX model accepts, leaving room for the
    ///     pad token <c>0</c> the model expects at both the start and end of <c>input_ids</c>
    ///     (confirmed from the real pipeline's own 512-token context window: <c>512 - 2 = 510</c>).
    /// </summary>
    public const int MaxPhonemeTokens = 510;

    /// <summary>The pad token id the model expects at both the start and end of <c>input_ids</c>.</summary>
    public const int PadTokenId = 0;

    /// <summary>
    ///     The symbols of the vocabulary that are voiced sonorants: the vowels (including the diphthong letters
    ///     <c>A I O Q W Y</c> and the syllabic mark <c>ᵊ</c>), the nasals, the liquids (<c>l ɹ ɻ r</c> and the
    ///     lateral <c>ʎ</c>) and the glides. A word that ends in one of them has no consonant release of its own,
    ///     which is what makes a noise burst after it an artifact (see <see cref="LastSpokenSonorantIndex"/>). The
    ///     flaps (<c>T</c>, <c>ɾ</c>, <c>ɽ</c>, left out on purpose: a flap is a short stop-like closure) and every
    ///     plosive, fricative and affricate are deliberately absent. Every other symbol of the vocabulary is
    ///     classified by the vocabulary test, which fails when a symbol is added without a decision.
    /// </summary>
    private const string SonorantSymbols = "AIOQWYᵊaeiouyɑɐɒæɔəɚɛɜɨɪɯøœʊʌɤᵻɥɰmnŋɳɲɴlɹɻrʎwjʋ";

    /// <summary>
    ///     The symbols that carry no speech sound of their own at the end of a phoneme string: the punctuation and
    ///     quote marks, the space, and the marks that only modify the segment before them (the stress marks
    ///     <c>ˈ ˌ</c>, the length mark <c>ː</c>, the aspiration <c>ʰ</c>, the palatalization <c>ʲ</c>, the
    ///     rounding <c>ᵝ</c>, the nasalization mark and the intonation arrows). Looking for the last segment
    ///     skips them, so <c>nʲ.</c> ends in the sonorant <c>n</c> and <c>tʰ.</c> in the plosive <c>t</c>.
    /// </summary>
    private const string NonSpokenSymbols = ";:,.!?—…\"()“” ˈˌːʰʲᵝ\u0303↓→↗↘";

    private readonly IReadOnlyDictionary<char, int> _vocab;

    /// <summary>The symbol of every token id, the reverse of <see cref="_vocab"/>.</summary>
    private readonly IReadOnlyDictionary<int, char> _symbolsById;

    /// <summary>Initializes a new instance, loading and parsing the embedded vocabulary immediately.</summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the embedded resource is missing or does not contain the expected
    ///     <c>model.vocab</c> object - both indicate this assembly was built incorrectly, never a
    ///     runtime/environment condition a caller could recover from.
    /// </exception>
    public KokoroPhonemeVocabulary()
    {
        _vocab = LoadVocab();
        _symbolsById = _vocab.ToDictionary(entry => entry.Value, entry => entry.Key);
    }

    private static IReadOnlyDictionary<char, int> LoadVocab()
    {
        using var stream = typeof(KokoroPhonemeVocabulary).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{ResourceName}' is missing - this assembly was built incorrectly.");

        using var document = JsonDocument.Parse(stream);
        if (!document.RootElement.TryGetProperty("model", out var model) ||
            !model.TryGetProperty("vocab", out var vocab))
        {
            throw new InvalidOperationException(
                $"Embedded resource '{ResourceName}' is missing the expected 'model.vocab' object.");
        }

        var result = new Dictionary<char, int>();
        foreach (var entry in vocab.EnumerateObject())
        {
            // Every real vocab key observed in this model is exactly one UTF-16 code unit (the
            // vocabulary is single Unicode characters, including astral-plane-free IPA symbols) -
            // an entry with any other key length cannot be produced by a phonemizer emitting
            // individual chars, so it is skipped rather than throwing, keeping this loader
            // forward-compatible with a future tokenizer.json revision.
            if (entry.Name.Length == 1)
            {
                result[entry.Name[0]] = entry.Value.GetInt32();
            }
        }

        return result;
    }

    /// <summary>
    ///     Converts a phoneme string into the model's token id sequence, dropping any character
    ///     not present in the vocabulary.
    /// </summary>
    /// <param name="phonemes">The IPA phoneme string to convert. Must not be null.</param>
    /// <returns>
    ///     The token ids for each recognized character, in order, truncated to
    ///     <see cref="MaxPhonemeTokens"/> entries if necessary - never padded with
    ///     <see cref="PadTokenId"/>; the caller adds the leading/trailing pad token itself.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="phonemes"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<int> ToTokenIds(string phonemes)
    {
        ArgumentNullException.ThrowIfNull(phonemes);

        var ids = new List<int>(phonemes.Length);
        foreach (var c in phonemes)
        {
            if (_vocab.TryGetValue(c, out var id))
            {
                ids.Add(id);
            }
        }

        return ids.Count > MaxPhonemeTokens ? ids.GetRange(0, MaxPhonemeTokens) : ids;
    }

    /// <summary>
    ///     Finds the last spoken symbol of a token id sequence and returns its index when it is a voiced sonorant (a
    ///     vowel, a nasal, a liquid or a glide), looking past the closing punctuation, quote marks, spaces and
    ///     stress marks.
    /// </summary>
    /// <param name="ids">The token ids of one part, as <see cref="ToTokenIds"/> returns them. Must not be null.</param>
    /// <returns>
    ///     The index in <paramref name="ids"/> of the last symbol that is not punctuation, a space or a prosody
    ///     mark, when that symbol is a sonorant; <c>-1</c> when it is a plosive, fricative, affricate or any other
    ///     symbol, when an id is not in the vocabulary, and when the sequence holds no spoken symbol at all.
    /// </returns>
    /// <remarks>
    ///     Used to decide whether the duration of the final token of a short utterance may be capped: the
    ///     duration predictor gives a final sonorant a long span that the decoder fills with noise after the voiced
    ///     end of the word, while a final obstruent may carry the word's own release, which must be left alone.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="ids"/> is <see langword="null"/>.</exception>
    public int LastSpokenSonorantIndex(IReadOnlyList<int> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        for (var i = ids.Count - 1; i >= 0; i--)
        {
            if (!_symbolsById.TryGetValue(ids[i], out var symbol))
            {
                return -1;
            }

            if (NonSpokenSymbols.Contains(symbol))
            {
                continue;
            }

            return SonorantSymbols.Contains(symbol) ? i : -1;
        }

        return -1;
    }
}
