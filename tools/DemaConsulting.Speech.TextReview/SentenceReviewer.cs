using System.Globalization;
using DemaConsulting.Speech.Phonemes.En.PhonemizerSubsystem;
using DemaConsulting.Speech.Proofreader.Text;
using DemaConsulting.Speech.SynthesisSubsystem;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;

namespace DemaConsulting.Speech.TextReview;

/// <summary>
///     Runs one sentence through the English front end the way the Kokoro and Piper voices do and picks out the risky rows.
/// </summary>
/// <remarks>
///     The analyzer is configured like the one the voices share (normalization, readings, parts of speech). The sentence
///     is analyzed on its own, as the Proofreader does, cut into the voices' chunks by the library's
///     <see cref="SentenceChunker"/> with the analyzer's own sentence breaks and annotations, and every chunk is
///     phonemized with its annotations: the words and phones in the rows are what the voices receive. The normalization
///     spans (with the rule that decided each) and the heteronym decisions (with the runner-up) come from the analyzer's
///     explain API, which <c>speech-cli analyze --explain</c> prints. Not thread-safe: the phonemizer instance is shared.
/// </remarks>
internal sealed class SentenceReviewer
{
    /// <summary>The kind of a normalization row.</summary>
    public const string NormalizedKind = "normalized";

    /// <summary>The kind of a guessed-pronunciation row.</summary>
    public const string GuessedKind = "guessed-pronunciation";

    /// <summary>The kind of a heteronym row.</summary>
    public const string HeteronymKind = "heteronym";

    /// <summary>The kind of a row for any word (only with <c>--all</c>).</summary>
    public const string WordKind = "word";

    /// <summary>The analyzer of the text.</summary>
    private readonly EnglishTextAnalyzer _analyzer;

    /// <summary>The phonemizer the voices use.</summary>
    private readonly EnglishPhonemizer _phonemizer = new();

    /// <summary>The options of the run.</summary>
    private readonly ReviewOptions _options;

    /// <summary>
    ///     Initializes a new instance of the <see cref="SentenceReviewer"/> class.
    /// </summary>
    /// <param name="options">The options of the run.</param>
    public SentenceReviewer(ReviewOptions options)
    {
        _options = options;
        _analyzer = new EnglishTextAnalyzer(new EnglishTextAnalyzerOptions
        {
            Culture = options.Culture,
            Annotations = TextEnAnnotationSelection.Normalization | TextEnAnnotationSelection.Reading | TextEnAnnotationSelection.PartOfSpeech,
        });
    }

    /// <summary>
    ///     Reviews one sentence.
    /// </summary>
    /// <param name="file">The file the sentence is from.</param>
    /// <param name="sentence">The sentence.</param>
    /// <param name="wordCount">The number of words the voices speak in the sentence.</param>
    /// <returns>The risky rows of the sentence: normalizations, then heteronym readings, then guessed pronunciations, each in text order.</returns>
    public IReadOnlyList<ReviewRow> Review(string file, ProofreadSentence sentence, out int wordCount)
    {
        var text = sentence.Text;
        var number = sentence.Index + 1;

        var explanation = _analyzer.Explain(text, CancellationToken.None);
        var analysis = _analyzer.Analyze(text, CancellationToken.None);
        var words = new List<PhonemizedItem>();
        var unsupported = new List<PhonemizedItem>();
        foreach (var chunk in SentenceChunker.ChunkAligned(text, analysis.Annotations, analysis.SentenceBreaks))
        {
            foreach (var item in _phonemizer.Phonemize(chunk.Text, chunk.Annotations).Items)
            {
                if (item.Kind == PhonemizedItemKind.Word)
                {
                    words.Add(item);
                }
                else if (item.Kind == PhonemizedItemKind.Unsupported)
                {
                    unsupported.Add(item);
                }
            }
        }

        wordCount = words.Count;
        var rows = new List<ReviewRow>();

        foreach (var span in explanation.Spans)
        {
            var spoken = span.Spoken.Trim();
            if (_options.All || !spoken.Equals(span.Source, StringComparison.Ordinal))
            {
                var rule = span.IdeaId.Length == 0 ? span.RuleId : $"{span.RuleId} (idea {span.IdeaId})";
                rows.Add(new ReviewRow(file, number, NormalizedKind, Offsets(span.Start, span.Length), span.Source, spoken.Length == 0 ? "(dropped)" : spoken, rule, string.Empty, string.Empty, string.Empty, string.Empty, text));
            }
        }

        var claimed = new HashSet<PhonemizedItem>();
        foreach (var reading in explanation.Readings)
        {
            var decided = reading.Origin == ReadingOrigin.Classified;
            if (!(_options.All || _options.AllHeteronyms || (decided && reading.Confidence < _options.Threshold)))
            {
                continue;
            }

            // The phones the voice got for this reading: the next word that asked for it (an unapplied request shows its fallback source)
            var item = words.FirstOrDefault(w => !claimed.Contains(w) && w.ReadingId == reading.ReadingId && w.Text.Equals(reading.Token, StringComparison.OrdinalIgnoreCase));
            if (item is not null)
            {
                claimed.Add(item);
            }

            var alternative = reading.RunnerUpId is null ? string.Empty : $" (alt {reading.RunnerUpId})";
            var how = reading.Origin == ReadingOrigin.Classified ? string.Empty : $" [{reading.Origin}]";
            rows.Add(new ReviewRow(
                file,
                number,
                HeteronymKind,
                Offsets(reading.Start, reading.Length),
                reading.Token,
                string.Empty,
                string.Empty,
                item?.Arpabet ?? string.Empty,
                item?.Source.ToString() ?? string.Empty,
                reading.ReadingId + alternative + how,
                reading.Confidence.ToString("0.000", CultureInfo.InvariantCulture),
                text));
        }

        foreach (var word in words)
        {
            if (_options.All)
            {
                rows.Add(new ReviewRow(file, number, WordKind, word.Text, string.Empty, string.Empty, string.Empty, word.Arpabet, word.Source.ToString(), word.ReadingId ?? string.Empty, string.Empty, text));
            }
            else if (IsGuessed(word))
            {
                rows.Add(new ReviewRow(file, number, GuessedKind, word.Text, string.Empty, string.Empty, string.Empty, word.Arpabet, word.Source.ToString(), string.Empty, string.Empty, text));
            }
        }

        foreach (var item in unsupported)
        {
            rows.Add(new ReviewRow(file, number, GuessedKind, item.Text, string.Empty, string.Empty, string.Empty, string.Empty, "Unsupported", string.Empty, string.Empty, text));
        }

        return rows;
    }

    /// <summary>
    ///     Tells whether the phones of a word are a guess: not from the lexicon (with its corrections and additions), a
    ///     heteronym reading or an override.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns><see langword="true"/> for a word derived by the morphology rules, spelled out or guessed letter by letter.</returns>
    private static bool IsGuessed(PhonemizedItem word) => word.Source switch
    {
        PronunciationSource.Morphology or PronunciationSource.Digits or PronunciationSource.LetterToSound => true,

        // A single letter is the letter name of a spelled initialism, which the normalizer row already reports
        PronunciationSource.Spelled => word.Text.Length > 1,
        _ => false,
    };

    /// <summary>
    ///     Formats a sentence-relative span.
    /// </summary>
    /// <param name="start">The first offset.</param>
    /// <param name="length">The length.</param>
    /// <returns><c>start-end</c>, the end exclusive.</returns>
    private static string Offsets(int start, int length) =>
        string.Create(CultureInfo.InvariantCulture, $"{start}-{start + length}");
}
