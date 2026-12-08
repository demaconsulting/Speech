using DemaConsulting.Speech.Onnx.Kokoro.ModelManagementSubsystem;

namespace DemaConsulting.Speech.Onnx.Kokoro.Tests.ModelManagementSubsystem;

/// <summary>
///     Unit tests for <see cref="KokoroPhonemeVocabulary"/>, the embedded
///     <c>tokenizer.json</c>-backed character-to-token-id vocabulary shared by
///     <see cref="OnnxKokoroEnglishSynthesisModel"/> and
///     <c>OnnxKokoroSynthesisEngine</c>.
/// </summary>
/// <remarks>
///     Token ids asserted below (<c>'a'</c> = 43, <c>'z'</c> = 68) were confirmed directly
///     against this package's own embedded <c>Resources/kokoro-v1.0-tokenizer.json</c> resource,
///     not assumed; <c>'B'</c> was confirmed absent from that same vocabulary, standing in for a
///     phonemizer-produced character the model has no embedding for.
/// </remarks>
public sealed class KokoroPhonemeVocabularyTests
{
    /// <summary>
    ///     Proves that known, in-vocabulary characters convert to their confirmed token ids, in
    ///     order.
    /// </summary>
    [Fact]
    public void ToTokenIds_KnownChars_ReturnsConfirmedIdsInOrder()
    {
        // Arrange
        var vocabulary = new KokoroPhonemeVocabulary();

        // Act
        var ids = vocabulary.ToTokenIds("az");

        // Assert
        Assert.Equal([43, 68], ids);
    }

    /// <summary>
    ///     Proves that a character absent from the embedded vocabulary is silently dropped rather
    ///     than throwing or inserting a placeholder id.
    /// </summary>
    [Fact]
    public void ToTokenIds_UnknownChar_IsSkipped()
    {
        // Arrange
        var vocabulary = new KokoroPhonemeVocabulary();

        // Act
        var ids = vocabulary.ToTokenIds("aBz");

        // Assert: 'B' is not in the vocabulary and must be dropped, not substituted.
        Assert.Equal([43, 68], ids);
    }

    /// <summary>
    ///     Proves that an empty phoneme string returns an empty token id list rather than
    ///     throwing.
    /// </summary>
    [Fact]
    public void ToTokenIds_EmptyString_ReturnsEmptyList()
    {
        // Arrange
        var vocabulary = new KokoroPhonemeVocabulary();

        // Act
        var ids = vocabulary.ToTokenIds(string.Empty);

        // Assert
        Assert.Empty(ids);
    }

    /// <summary>
    ///     Proves that a null phoneme string throws <see cref="ArgumentNullException"/> rather
    ///     than reaching the per-character loop with an unusable value.
    /// </summary>
    [Fact]
    public void ToTokenIds_NullPhonemes_ThrowsArgumentNullException()
    {
        // Arrange
        var vocabulary = new KokoroPhonemeVocabulary();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => vocabulary.ToTokenIds(null!));
    }

    /// <summary>
    ///     Proves that a phoneme string longer than <see cref="KokoroPhonemeVocabulary.MaxPhonemeTokens"/>
    ///     is truncated to exactly that many token ids, never padded with
    ///     <see cref="KokoroPhonemeVocabulary.PadTokenId"/> by this method itself (the caller adds
    ///     the leading/trailing pad token).
    /// </summary>
    [Fact]
    public void ToTokenIds_LongerThanMaxPhonemeTokens_IsTruncated()
    {
        // Arrange
        var vocabulary = new KokoroPhonemeVocabulary();
        var phonemes = new string('a', KokoroPhonemeVocabulary.MaxPhonemeTokens + 50);

        // Act
        var ids = vocabulary.ToTokenIds(phonemes);

        // Assert
        Assert.Equal(KokoroPhonemeVocabulary.MaxPhonemeTokens, ids.Count);
    }

    /// <summary>
    ///     Proves that <see cref="KokoroPhonemeVocabulary.PadTokenId"/> is the constant value
    ///     <see cref="OnnxKokoroEnglishSynthesisModel"/>'s padding logic depends on.
    /// </summary>
    [Fact]
    public void PadTokenId_IsZero()
    {
        // Arrange & Act & Assert
        Assert.Equal(0, KokoroPhonemeVocabulary.PadTokenId);
    }

    /// <summary>
    ///     Proves that a phoneme string whose last spoken symbol is a vowel, nasal, liquid or glide gives the index of
    ///     that symbol, also behind closing punctuation, a quote mark, a stress mark or a length mark.
    /// </summary>
    /// <param name="phonemes">The phoneme string (every symbol is one token).</param>
    /// <param name="expectedIndex">The index of the final sonorant.</param>
    [Theory]
    [InlineData("nˈIn.", 3)]
    [InlineData("“mˈɔɹnɪŋ.”", 7)]
    [InlineData("wˈʌn!", 3)]
    [InlineData("hɛlˈO", 4)]
    [InlineData("kˈɑɹ?", 3)]
    [InlineData("sˈiː.", 2)]
    [InlineData("jˈɛl", 3)]
    [InlineData("nʲ.", 0)]
    [InlineData("ˈɛnʲ", 2)]
    [InlineData("mˈɑmʲː.", 3)]
    [InlineData("bɑʎ", 2)]
    [InlineData("bɑʎʲ.", 2)]
    [InlineData("kˈɑr↗", 3)]
    [InlineData("wˈʌnᵝ.", 3)]
    public void LastSpokenSonorantIndex_SonorantFinalPhonemes_ReturnsTheIndexOfTheSonorant(string phonemes, int expectedIndex)
    {
        // Arrange
        var vocabulary = new KokoroPhonemeVocabulary();
        var ids = vocabulary.ToTokenIds(phonemes);
        Assert.Equal(phonemes.Length, ids.Count);

        // Act
        var result = vocabulary.LastSpokenSonorantIndex(ids);

        // Assert
        Assert.Equal(expectedIndex, result);
    }

    /// <summary>
    ///     Proves that a phoneme string whose last spoken symbol is a plosive, fricative or affricate gives -1, also when
    ///     it is followed by punctuation, and that a sequence with nothing spoken does too.
    /// </summary>
    /// <param name="phonemes">The phoneme string.</param>
    [Theory]
    [InlineData("ˈAt.")]
    [InlineData("jˈɛs.")]
    [InlineData("kˈæʧ.")]
    [InlineData("dˈæmɪʤ.")]
    [InlineData("ˈɛf “ˈIt.”")]
    [InlineData("tʰ.")]
    [InlineData("sʲ.")]
    [InlineData("ˈɛsʲː↘")]
    [InlineData("kˈæTʲ")]
    [InlineData(".")]
    [InlineData("ʲ")]
    [InlineData("")]
    public void LastSpokenSonorantIndex_ObstruentFinalOrEmptyPhonemes_ReturnsMinusOne(string phonemes)
    {
        // Arrange
        var vocabulary = new KokoroPhonemeVocabulary();

        // Act
        var result = vocabulary.LastSpokenSonorantIndex(vocabulary.ToTokenIds(phonemes));

        // Assert
        Assert.Equal(-1, result);
    }

    /// <summary>Proves that a token id the vocabulary does not know is not a sonorant and is not skipped.</summary>
    [Fact]
    public void LastSpokenSonorantIndex_UnknownTokenId_ReturnsMinusOne()
    {
        // Arrange
        var vocabulary = new KokoroPhonemeVocabulary();

        // Act
        var result = vocabulary.LastSpokenSonorantIndex([vocabulary.ToTokenIds("n")[0], int.MaxValue]);

        // Assert
        Assert.Equal(-1, result);
    }

    /// <summary>Proves that a null id sequence is rejected.</summary>
    [Fact]
    public void LastSpokenSonorantIndex_NullIds_ThrowsArgumentNullException()
    {
        // Arrange
        var vocabulary = new KokoroPhonemeVocabulary();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => vocabulary.LastSpokenSonorantIndex(null!));
    }

    /// <summary>
    ///     Proves that every symbol of the embedded vocabulary has been classified, in exactly one category, and
    ///     fails with the list of the symbols that are not: a change of the vocabulary forces a decision whether the
    ///     new symbol ends a word with a sonorant. The categories are the sonorants (vowels, nasals, liquids,
    ///     glides), the obstruents (plosives, fricatives, affricates, flaps and the glottal stop), the punctuation
    ///     (with the space), the modifiers that are not spoken on their own and the pad symbol.
    /// </summary>
    [Fact]
    public void LastSpokenSonorantIndex_VocabularySymbols_AreEachClassifiedInExactlyOneCategory()
    {
        // Arrange
        var categories = new Dictionary<string, string>
        {
            ["sonorant"] = SonorantSymbols,
            ["obstruent"] = ObstruentSymbols,
            ["punctuation"] = PunctuationSymbols,
            ["modifier"] = ModifierSymbols,
            ["other"] = OtherSymbols,
        };

        // Act
        var unclassified = new List<string>();
        var duplicated = new List<string>();
        foreach (var symbol in ReadVocabularySymbols())
        {
            var matches = categories.Where(category => category.Value.Contains(symbol)).ToList();
            if (matches.Count == 0)
            {
                unclassified.Add($"U+{(int)symbol:X4} '{symbol}'");
            }
            else if (matches.Count > 1)
            {
                duplicated.Add($"U+{(int)symbol:X4} '{symbol}'");
            }
        }

        // Assert
        Assert.True(unclassified.Count == 0, "Unclassified vocabulary symbols: " + string.Join(", ", unclassified));
        Assert.True(duplicated.Count == 0, "Symbols in more than one category: " + string.Join(", ", duplicated));
    }

    /// <summary>
    ///     Proves that <see cref="KokoroPhonemeVocabulary.LastSpokenSonorantIndex"/> treats every vocabulary symbol as
    ///     its category says: a sonorant is found wherever it stands, an obstruent and the pad symbol never are, and
    ///     punctuation and modifiers are skipped (a sonorant before them is still found, a plosive before them still
    ///     gives -1).
    /// </summary>
    [Fact]
    public void LastSpokenSonorantIndex_EveryVocabularySymbol_FollowsItsCategory()
    {
        // Arrange
        var vocabulary = new KokoroPhonemeVocabulary();
        var sonorantId = vocabulary.ToTokenIds("n")[0];
        var plosiveId = vocabulary.ToTokenIds("t")[0];
        var mismatches = new List<string>();

        // Act
        foreach (var symbol in ReadVocabularySymbols())
        {
            var id = vocabulary.ToTokenIds(symbol.ToString())[0];
            var isSonorant = SonorantSymbols.Contains(symbol);
            var isSkipped = PunctuationSymbols.Contains(symbol) || ModifierSymbols.Contains(symbol);

            var expectedAfterSonorant = -1;
            if (isSonorant)
            {
                expectedAfterSonorant = 1;
            }
            else if (isSkipped)
            {
                expectedAfterSonorant = 0;
            }

            if (vocabulary.LastSpokenSonorantIndex([id]) != (isSonorant ? 0 : -1) ||
                vocabulary.LastSpokenSonorantIndex([plosiveId, id]) != (isSonorant ? 1 : -1) ||
                vocabulary.LastSpokenSonorantIndex([sonorantId, id]) != expectedAfterSonorant)
            {
                mismatches.Add($"U+{(int)symbol:X4} '{symbol}'");
            }
        }

        // Assert
        Assert.True(mismatches.Count == 0, "Symbols not treated as classified: " + string.Join(", ", mismatches));
    }

    private const string SonorantSymbols = "AIOQWYᵊaeiouyɑɐɒæɔəɚɛɜɨɪɯøœʊʌɤᵻɥɰmnŋɳɲɴlɹɻrʎwjʋ";

    private const string ObstruentSymbols = "ʣʥʦʨꭧSTbcdfhkpqstvxzβɕçɖðʤɟɡʝɣχʁɽɾʂʃʈʧɸθʒʔ";

    private const string PunctuationSymbols = ";:,.!?—…\"()“” ";

    private const string ModifierSymbols = "ˈˌːʰʲᵝ\u0303↓→↗↘";

    private const string OtherSymbols = "$";

    private const string TokenizerResourceName = "DemaConsulting.Speech.Onnx.Kokoro.Resources.kokoro-v1.0-tokenizer.json";

    /// <summary>Reads every single-character symbol of the vocabulary from the embedded tokenizer resource.</summary>
    /// <returns>The symbols of <c>model.vocab</c>.</returns>
    private static List<char> ReadVocabularySymbols()
    {
        using var stream = typeof(KokoroPhonemeVocabulary).Assembly.GetManifestResourceStream(TokenizerResourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{TokenizerResourceName}' is missing.");
        using var document = System.Text.Json.JsonDocument.Parse(stream);
        return document.RootElement.GetProperty("model").GetProperty("vocab").EnumerateObject()
            .Where(entry => entry.Name.Length == 1)
            .Select(entry => entry.Name[0])
            .ToList();
    }
}
