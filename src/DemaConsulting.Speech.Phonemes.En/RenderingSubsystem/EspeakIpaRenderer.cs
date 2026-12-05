using System.Text;
using DemaConsulting.Speech.Phonemes.En.LexiconSubsystem;
using DemaConsulting.Speech.Phonemes.En.PhonemizerSubsystem;

namespace DemaConsulting.Speech.Phonemes.En.RenderingSubsystem;

/// <summary>
///     Renders a <see cref="PhonemizedText"/> as the espeak-style IPA phoneme string the Piper voices expect:
///     stress marks before the vowel, one symbol per sound (<c>tʃ</c>, <c>oʊ</c>, <c>ɜː</c>), a flap for American
///     <c>t</c>, words separated by a space and the clause punctuation passed through.
/// </summary>
/// <remarks>
///     <para>
///     The mapping from ARPAbet is authored from phonetics and from the symbol inventory (<c>phoneme_id_map</c>) of
///     the Piper <c>en_US</c> voice; the committed coverage tests prove that every pronunciation of the dictionary
///     renders to symbols of that inventory. The measured agreement with the espeak-ng en-us voice the model was
///     trained on is reported in <c>docs/evaluation/phonemes-en/renderers.md</c>.
///     </para>
///     <para>
///     <b>Weak forms.</b> In running speech the small function words (articles, prepositions, auxiliaries,
///     pronouns) are unstressed and often have a reduced vowel; the model was trained on text where they are, so by
///     default the renderer replaces the full form of about sixty such words with their weak form. Turn this off
///     with <c>useWeakForms: false</c> to render every word in its dictionary form.
///     </para>
///     <para>
///     A word the host pronounced with an IPA override is checked against the voice's symbol table (see
///     <c>IpaSymbols</c>); an override that cannot be represented completely is not approximated, the word's normal
///     pronunciation is spoken instead. Instances are immutable and thread-safe.
///     </para>
/// </remarks>
public sealed class EspeakIpaRenderer
{
    /// <summary>The longest run of one clause mark that is rendered (an ellipsis is three dots).</summary>
    private const int MaxMarkRun = 3;

    /// <summary>The clause marks that pass through to the model.</summary>
    private const string ClauseMarks = ",;:.!?";

    /// <summary>The marks that become a comma (a pause) because the model has no symbol for them.</summary>
    private const string PauseMarks = "—–-()[]{}…";

    /// <summary>Whether function words are rendered in their weak form.</summary>
    private readonly bool _useWeakForms;

    /// <summary>
    ///     Initializes a renderer for the default profile (<see cref="EspeakIpaProfile.EnUs"/>) with weak forms.
    /// </summary>
    public EspeakIpaRenderer()
        : this(EspeakIpaProfile.EnUs)
    {
    }

    /// <summary>
    ///     Initializes a renderer.
    /// </summary>
    /// <param name="profile">The dialect profile.</param>
    /// <param name="useWeakForms">Whether the small function words are rendered in their weak (unstressed, reduced) form.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="profile"/> is not a defined profile.</exception>
    public EspeakIpaRenderer(EspeakIpaProfile profile, bool useWeakForms = true)
    {
        if (!Enum.IsDefined(profile))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), profile, "The profile is not defined.");
        }

        _useWeakForms = useWeakForms;
    }

    /// <summary>
    ///     Renders a phonemized text.
    /// </summary>
    /// <param name="text">The phonemized text.</param>
    /// <returns>The phoneme string: words separated by a space, punctuation attached to the word before it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public string Render(PhonemizedText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Render(text.Items);
    }

    /// <summary>
    ///     Renders a phonemized text as parts that each stay within a symbol limit, for a voice model that accepts only
    ///     so much per call.
    /// </summary>
    /// <param name="text">The phonemized text.</param>
    /// <param name="maxSymbols">The most symbols (Unicode scalar values, spaces included) a part may have; at least 16.</param>
    /// <returns>
    ///     The phoneme strings of the parts in speaking order, each rendered exactly as <see cref="Render(PhonemizedText)"/>
    ///     would render that stretch of text; empty when the text has no sound. The text is split between words,
    ///     preferably after a clause mark, so no text is dropped; only a single word longer than the limit exceeds it.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxSymbols"/> is less than 16.</exception>
    public IReadOnlyList<string> RenderParts(PhonemizedText text, int maxSymbols)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSymbols, PhonemeStream.MinPartSymbols);
        return PhonemeStream.Split(text.Items, RenderItems(text.Items), maxSymbols, Render);
    }

    /// <summary>
    ///     Renders a sequence of items.
    /// </summary>
    /// <param name="items">The items, for example a slice of <see cref="PhonemizedText.Items"/> (a chunk of a long text).</param>
    /// <returns>The phoneme string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    internal string Render(IReadOnlyList<PhonemizedItem> items) =>
        PhonemeStream.Join(RenderItems(items), items, string.Empty, string.Empty, _useWeakForms ? WeakForms.GroupedWithPrevious(items) : null);

    /// <summary>
    ///     Renders every item on its own, so a long text can be split between items.
    /// </summary>
    /// <param name="items">The items.</param>
    /// <returns>
    ///     One string per item: the phonemes of a word, the mark a punctuation item becomes, or an empty string for an
    ///     item that has no sound in this voice (a quotation mark, an unsupported token).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    internal IReadOnlyList<string> RenderItems(IReadOnlyList<PhonemizedItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var pieces = new string[items.Count];
        var grouped = _useWeakForms ? WeakForms.GroupedWithPrevious(items) : null;
        var previousMark = false;
        var pauseIndex = -1;
        var textStart = true;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            switch (item.Kind)
            {
                case PhonemizedItemKind.Word:
                    pieces[i] = RenderWord(item, PhonemeStream.StartsWithVowel(items, i + 1), PhonemeStream.NextWordText(items, i + 1), PhonemeStream.PreviousWordText(items, i - 1), PhonemeStream.IsStranded(items, i + 1), textStart);
                    previousMark = false;
                    pauseIndex = -1;
                    textStart = false;
                    break;
                case PhonemizedItemKind.Punctuation:
                    pieces[i] = RenderMark(item.Text, previousMark);
                    if (pieces[i].Length > 0 && ClauseMarks.Contains(item.Text[0], StringComparison.Ordinal))
                    {
                        // A clause mark right after a comma made from a bracket or dash replaces it, so two pause marks never
                        // follow each other (the blank piece also keeps a split from falling between them)
                        if (pauseIndex >= 0)
                        {
                            pieces[pauseIndex] = string.Empty;
                            pauseIndex = -1;
                        }
                    }
                    else if (pieces[i].Length > 0)
                    {
                        pauseIndex = i;
                    }

                    previousMark = pieces[i].Length > 0 || previousMark;
                    break;
                default:
                    pieces[i] = string.Empty;
                    break;
            }
        }

        // A function word and the article joined to it are said as one group, whose forms can differ from the words' own (of a is əvə)
        for (var i = 1; grouped is not null && i < items.Count; i++)
        {
            if (grouped[i])
            {
                (pieces[i - 1], pieces[i]) = WeakForms.InGroup(items[i - 1].Text, pieces[i - 1], items[i].Text, pieces[i]);
            }
        }

        return pieces;
    }

    /// <summary>
    ///     Renders one pronunciation on its own (the dictionary form, without the weak-form table).
    /// </summary>
    /// <param name="pronunciation">The pronunciation.</param>
    /// <returns>The IPA symbols.</returns>
    internal static string RenderPronunciation(Pronunciation pronunciation)
    {
        ArgumentNullException.ThrowIfNull(pronunciation);
        return EspeakWordRules.Render(pronunciation.Phones);
    }

    /// <summary>
    ///     Renders a word item: an IPA override checked against the voice (or the normal pronunciation when it cannot be represented), a function word in its weak form, any other word from its phones.
    /// </summary>
    /// <param name="item">The word item.</param>
    /// <param name="nextStartsWithVowel">Whether the next word starts with a vowel.</param>
    /// <param name="nextWord">The text of the next word, or <see langword="null"/>.</param>
    /// <param name="previousWord">The text of the word immediately before it, or <see langword="null"/>.</param>
    /// <param name="stranded">Whether a clause or closing mark follows the word, or the text ends.</param>
    /// <param name="textStart">Whether the word is the first word of the text (the first word of an utterance of the voice).</param>
    /// <returns>The IPA symbols.</returns>
    private string RenderWord(PhonemizedItem item, bool nextStartsWithVowel, string? nextWord, string? previousWord, bool stranded, bool textStart)
    {
        if (item.IpaOverride is not null)
        {
            // An override the voice cannot represent completely is not approximated: the word's normal pronunciation is spoken instead
            var translated = IpaSymbols.ToPiper(item.IpaOverride);
            if (translated is not null)
            {
                return translated;
            }

            // A word with no normal pronunciation either keeps what can be represented of the override
            if (item.Pronunciation.Count == 0)
            {
                return IpaSymbols.ToPiperLossy(item.IpaOverride);
            }
        }

        var demoted = false;
        var weak = string.Empty;
        var known = _useWeakForms && item.Source == PronunciationSource.Lexicon && !WeakForms.IsContentUse(item) && WeakForms.TryGet(item.Text, nextStartsWithVowel, nextWord, previousWord, stranded, espeakStyle: true, out weak, out demoted);

        // The first word of the text (of an utterance) gets a secondary stress on a full-vowel weak form: the voice swallows an unmarked one there
        if (known && weak.Length > 0 && textStart)
        {
            weak = WeakForms.AtTextStart(item.Text, weak);
        }


        var text = known && weak.Length > 0 ? weak : EspeakWordRules.Render(item.Pronunciation.Phones, demoted, item.ElementStarts);

        // An r-colored vowel at the end of a word is joined to a vowel-initial word by a linking r
        return nextStartsWithVowel && (text.EndsWith('ɚ') || text.EndsWith("ɜː", StringComparison.Ordinal)) ? text + "ɹ" : text;
    }

    /// <summary>
    ///     Renders a punctuation item.
    /// </summary>
    /// <param name="text">The punctuation text (one mark, or a run of one repeated mark).</param>
    /// <param name="previousMark">Whether the previous rendered item was already a pause mark.</param>
    /// <returns>The mark, or an empty string when the voice has no sound for it.</returns>
    private static string RenderMark(string text, bool previousMark)
    {
        var mark = text[0];
        if (ClauseMarks.Contains(mark, StringComparison.Ordinal))
        {
            return new string(mark, Math.Min(text.Length, MaxMarkRun));
        }

        // Dashes, brackets and the ellipsis only pause; after a mark that already pauses they add nothing
        return PauseMarks.Contains(mark, StringComparison.Ordinal) && !previousMark ? "," : string.Empty;
    }
}

/// <summary>
///     The dialect profile of an <see cref="EspeakIpaRenderer"/>.
/// </summary>
/// <remarks>Single-valued today; it is the seam through which another dialect (British English) can be added without changing the constructor.</remarks>
public enum EspeakIpaProfile
{
    /// <summary>General American English, as the Piper <c>en_US</c> voices were trained on it.</summary>
    EnUs = 0,
}
