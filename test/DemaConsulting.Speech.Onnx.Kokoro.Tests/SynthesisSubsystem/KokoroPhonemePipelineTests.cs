using DemaConsulting.Speech.ModelManagementSubsystem;
using DemaConsulting.Speech.Onnx.Kokoro.ModelManagementSubsystem;
using DemaConsulting.Speech.Onnx.Kokoro.SynthesisSubsystem;
using DemaConsulting.Speech.Phonemes.En.PhonemizerSubsystem;
using DemaConsulting.Speech.Phonemes.En.RenderingSubsystem;
using DemaConsulting.Speech.SynthesisSubsystem;

namespace DemaConsulting.Speech.Onnx.Kokoro.Tests.SynthesisSubsystem;

/// <summary>
///     Pipeline tests for the text-to-token-ids path of the Kokoro engine: the model's real English text
///     analysis, the model's capability profile (a sentence is one segment), the real phonemizer and renderer and Kokoro's real
///     vocabulary, with no ONNX model involved. The golden corpus
///     (<c>TestData/kokoro-pipeline-golden.tsv</c>, sentences written for this repository: 12 sentences that
///     each carry both readings of a heteronym such as <c>record</c> or <c>wind</c>, 18 general sentences with
///     numbers, dates, currency, abbreviations and unknown names, 11 single-reading sentences, 4 sentences
///     from a listening review of the voice <c>am_adam</c> (<c>f01</c> to <c>f04</c>: <c>SCP-035</c>, the plural
///     <c>SCPs</c> and the prefixed <c>pre-SCP-035</c>) and 11 sentences from a second review of the same voice
///     (<c>g01</c>: <c>Class III</c>, <c>g02</c> and <c>g05</c>: <c>SCP-049-2</c>, <c>g03</c>: <c>orangutan</c>, <c>g04</c>: <c>reanimating</c>,
///     <c>g06</c>: <c>besmirch</c>, <c>g07</c>: <c>mic</c>, <c>g08</c>: <c>AR-II</c>, <c>g09</c>: <c>missing/KIA</c>, <c>g10</c>: <c>pre-digestion</c>,
///     <c>g11</c>: <c>049-2</c>), 1 sentence with three telephone number layouts (<c>h01</c>) and the sentences of a third
///     review of the same voice (<c>i01</c>: the stranded <c>to</c>, <c>i02</c>: <c>tsunamis</c>, <c>i03</c>: <c>beyond</c>, <c>i04</c>: <c>vehicle</c>, <c>i05</c>: <c>O5-2</c>, <c>i06</c>: <c>VTOL</c>, <c>i07</c>: <c>around 1989</c>, <c>i08</c> and <c>i09</c>: <c>AICs</c> and <c>AIC</c>, <c>i10</c>: <c>succubi</c>, ///     <c>i11</c>: <c>Zhu</c>, <c>i12</c>: <c>SCP-2000</c>) and the <c>j</c> sentences of a fourth review (single-entry lexicon fixes and the rules of the listening round; see the verification document) and the later <c>j</c> sentences of the word-probe round and the sentence <c>k01</c> of the teen-number round (a written date with <c>thirteenth</c>, <c>fifteenth</c> and <c>sixteen</c>)) pins the
///     phoneme string and the token ids the engine feeds the model.
/// </summary>
/// <remarks>
///     A change in the golden means the audio changes: review it by listening, not only by reading. The
///     golden records the text analysis's actual decisions. Three heteronym sentences of the first draft
///     (<c>read</c>, <c>lead</c> and <c>content</c> in the same sentence) were replaced because the classifier
///     labeled both occurrences alike; that is a known weakness of the text analysis, not of this pipeline.
///     For a heteronym the golden pins the committed model's reading, right or wrong: whether the reading is
///     right is judged by the Text.En trainer's statistical gate through the regression overlay, not here. The
///     habitual <c>I read every night before bed.</c> (e05), which allows both readings, was forked into a present
///     (e05) and a past (e11) sentence.
/// </remarks>
public sealed class KokoroPhonemePipelineTests
{
    private const char SeparatorOfParts = '|';

    private static readonly KokoroPhonemeVocabulary Vocabulary = new();
    private static readonly KokoroPhonemePipeline Pipeline = new(Vocabulary);
    private static readonly EnglishPhonemizer Phonemizer = new();
    private static readonly MisakiRenderer Renderer = new(MisakiProfile.Us, KokoroPhonemePipeline.UseWeakForms);

    /// <summary>Gets the golden rows as xunit theory data: id, sentence, phonemes, token ids.</summary>
    public static TheoryData<string, string, string, string> GoldenRows()
    {
        var rows = new TheoryData<string, string, string, string>();
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", "kokoro-pipeline-golden.tsv");
        foreach (var line in File.ReadAllLines(path).Skip(1).Where(line => line.Length > 0))
        {
            var columns = line.Split('\t');
            rows.Add(columns[0], columns[1], columns[2], columns[3]);
        }

        return rows;
    }

    /// <summary>
    ///     Proves that every sentence of the golden corpus, run the way a session runs it (analyze the whole text,
    ///     render it through the model's capability profile, which joins the clause pieces of a sentence into one
    ///     segment, speak each segment), produces exactly the pinned phoneme string and token ids.
    /// </summary>
    /// <param name="id">The sentence id.</param>
    /// <param name="sentence">The sentence.</param>
    /// <param name="phonemes">The pinned phoneme string, segments separated by <c>|</c>.</param>
    /// <param name="tokenIds">The pinned token ids, segments separated by <c>|</c>.</param>
    [Theory]
    [MemberData(nameof(GoldenRows))]
    public void KokoroPhonemePipeline_GoldenSentence_ProducesPinnedPhonemesAndTokenIds(string id, string sentence, string phonemes, string tokenIds)
    {
        // Arrange
        var chunks = ProfileSegments(sentence);

        // Act
        var actualPhonemes = string.Join(
            $" {SeparatorOfParts} ",
            chunks.Select(chunk => Renderer.Render(Phonemizer.Phonemize(chunk.Text, NullIfEmpty(chunk.Annotations)))));
        var actualIds = string.Join(
            $" {SeparatorOfParts} ",
            chunks.Select(chunk => string.Join(',', Assert.Single(Pipeline.ToTokenIds(chunk.Text, NullIfEmpty(chunk.Annotations))))));

        // Assert
        Assert.True(sentence.Length > 0, id);
        Assert.Equal(phonemes, actualPhonemes);
        Assert.Equal(tokenIds, actualIds);
    }

    /// <summary>
    ///     Proves that the reading the text analysis chooses for a heteronym reaches the model: in each of the
    ///     twelve heteronym sentences, which carry both readings of the word, the token ids differ from the ids of
    ///     the same text spoken with default readings.
    /// </summary>
    /// <param name="id">The sentence id.</param>
    [Theory]
    [InlineData("s01")]
    [InlineData("s02")]
    [InlineData("s03")]
    [InlineData("s04")]
    [InlineData("s05")]
    [InlineData("s06")]
    [InlineData("s07")]
    [InlineData("s08")]
    [InlineData("s09")]
    [InlineData("s10")]
    [InlineData("s11")]
    [InlineData("s12")]
    public void KokoroPhonemePipeline_HeteronymSentence_UsesTheChosenReadings(string id)
    {
        // Arrange
        var sentence = GoldenSentence(id);
        var analysis = new OnnxKokoroEnglishSynthesisModel().TextAnalyzer!.Analyze(sentence, CancellationToken.None);

        // Act
        var withReadings = Assert.Single(Pipeline.ToTokenIds(sentence, analysis.Annotations));
        var defaultReadings = Assert.Single(Pipeline.ToTokenIds(sentence, null));

        // Assert
        Assert.NotEqual(defaultReadings, withReadings);
    }

    /// <summary>
    ///     Proves that a segment longer than the model's token limit is split into parts that each fit the limit,
    ///     that no text is dropped, and that the parts end after a clause mark when the text has them.
    /// </summary>
    [Fact]
    public void KokoroPhonemePipeline_TextBeyondTokenLimit_IsSplitAtClauseBoundariesWithoutLoss()
    {
        // Arrange
        const string sentence = "The cat sat on the mat, and the dog barked.";
        var single = Assert.Single(Pipeline.ToTokenIds(sentence, null)).Count;
        var text = string.Join(' ', Enumerable.Repeat(sentence, 40));
        var clauseMarkIds = new[] { Vocabulary.ToTokenIds(",")[0], Vocabulary.ToTokenIds(".")[0] };

        // Act
        var parts = Pipeline.ToTokenIds(text, null);

        // Assert
        Assert.True(parts.Count >= 3, "About 1,500 tokens need at least three parts.");
        Assert.All(parts, part => Assert.InRange(part.Count, 1, KokoroPhonemeVocabulary.MaxPhonemeTokens));
        Assert.True(parts.Sum(part => part.Count) >= 40 * single, "No word may be dropped.");
        Assert.All(parts.Take(parts.Count - 1), part => Assert.Contains(part[^1], clauseMarkIds));
    }

    /// <summary>
    ///     Proves that the small function words are spoken in their weak forms: the pipeline gives the token ids
    ///     of the renderer with weak forms switched on, which differ from the ids of the full forms.
    /// </summary>
    [Fact]
    public void KokoroPhonemePipeline_FunctionWords_AreSpokenInTheirWeakForms()
    {
        // Arrange
        const string sentence = "A cup of the tea and a bowl of the soup.";
        var text = Phonemizer.Phonemize(sentence);
        var weak = Vocabulary.ToTokenIds(new MisakiRenderer(MisakiProfile.Us, useWeakForms: true).Render(text));
        var full = Vocabulary.ToTokenIds(new MisakiRenderer(MisakiProfile.Us, useWeakForms: false).Render(text));

        // Act
        var actual = Assert.Single(Pipeline.ToTokenIds(sentence, null));

        // Assert
        Assert.NotEqual(full, weak);
        Assert.Equal(weak, actual);
    }

    /// <summary>
    ///     Proves that text without a sound in this voice produces no token ids and that a null text is rejected.
    /// </summary>
    [Fact]
    public void KokoroPhonemePipeline_EmptyOrSoundlessText_ProducesNoPartsAndNullIsRejected()
    {
        // Act & Assert
        Assert.Empty(Pipeline.ToTokenIds(string.Empty, null));
        Assert.Empty(Pipeline.ToTokenIds("\U0001F600", null));
        Assert.Throws<ArgumentNullException>(() => Pipeline.ToTokenIds(null!, null));
    }

    /// <summary>
    ///     Proves that the pipeline finds the final spoken sonorant through its own token ids: <c>Nine.</c> ends in
    ///     <c>n</c> (the token before the period), <c>Eight.</c> in <c>t</c> (no sonorant).
    /// </summary>
    [Fact]
    public void KokoroPhonemePipeline_LastSpokenSonorantIndex_FollowsTheLastSpokenSymbol()
    {
        // Arrange & Act
        var nine = Assert.Single(Pipeline.ToTokenIds("Nine.", null));
        var eight = Assert.Single(Pipeline.ToTokenIds("Eight.", null));

        // Assert
        Assert.Equal(nine.Count - 2, Pipeline.LastSpokenSonorantIndex(nine));
        Assert.Equal(-1, Pipeline.LastSpokenSonorantIndex(eight));
    }

    /// <summary>Runs the model's analysis over a text and renders it through the model's capability profile, as the session does (the clause pieces of a sentence are one segment).</summary>
    private static IReadOnlyList<SpeechSegment> ProfileSegments(string text)
    {
        var model = new OnnxKokoroEnglishSynthesisModel();
        var analysis = model.TextAnalyzer!.Analyze(text, CancellationToken.None);
        var spans = new[] { TaggedTextSpan.PlainText(text, analysis.Annotations, analysis.SentenceBreaks) };
        return ((ISynthesisModel)model).CapabilityProfile.Render(spans, model).Segments;
    }

    /// <summary>Returns the annotations, or null when there are none (the session then calls the plain generation).</summary>
    private static IReadOnlyList<SegmentAnnotation>? NullIfEmpty(IReadOnlyList<SegmentAnnotation> annotations) =>
        annotations.Count > 0 ? annotations : null;

    /// <summary>Returns the sentence of a golden row.</summary>
    private static string GoldenSentence(string id)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", "kokoro-pipeline-golden.tsv");
        return File.ReadAllLines(path).Select(line => line.Split('\t')).First(columns => columns[0] == id)[1];
    }
}
