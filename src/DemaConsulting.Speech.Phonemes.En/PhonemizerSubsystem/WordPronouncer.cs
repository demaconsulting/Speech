using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DemaConsulting.Speech.Phonemes.En.LetterToSoundSubsystem;
using DemaConsulting.Speech.Phonemes.En.LexiconSubsystem;

namespace DemaConsulting.Speech.Phonemes.En.PhonemizerSubsystem;

/// <summary>
///     A pronounced word: the pronunciation and where it came from.
/// </summary>
/// <param name="Pronunciation">The ARPAbet pronunciation.</param>
/// <param name="Source">The source.</param>
/// <param name="ElementStarts">The index of the first phone of each element after the first of a hyphenated compound pronounced part by part, or <see langword="null"/> for any other word.</param>
/// <param name="Apart">The phones of a compound that is spoken as separate words, each element with the stress it has as a word (the primary stress of a later element is not demoted), or <see langword="null"/> for any other word; it is the same length as the pronunciation and its elements start at <paramref name="ElementStarts"/>.</param>
internal sealed record PronouncedWord(Pronunciation Pronunciation, PronunciationSource Source, IReadOnlyList<int>? ElementStarts = null, Pronunciation? Apart = null)
{
    /// <summary>Gets the index of the first phone of the second part of a compound pronounced part by part, or -1 for any other word.</summary>
    public int CompoundBreak => ElementStarts is { Count: > 0 } ? ElementStarts[0] : -1;
}

/// <summary>
///     Pronounces one word by the phonemizer's priority list: the reading the text analysis chose, then the
///     lexicon's first variant (the velar comparative first for <i>stronger</i>, see <see cref="Morphology.OrderVariants"/>), then the morphology rules, then the letter-to-sound fallback.
/// </summary>
/// <remarks>
///     <para>
///     A host-supplied override is handled by the phonemizer before it asks this class, because an override
///     replaces the word entirely. A hyphenated compound is pronounced as the lexicon's joined spelling when it has
///     one and a part is not a word of its own, otherwise part by part, with the stress of one compound word: a primary
///     stress on the first element and a secondary stress where a later element had a primary one
///     (<c>well-known</c>: <c>W EH1 L N OW2 N</c>). A single letter as the first element (<c>A-list</c>, <c>T-shirt</c>, <c>X-ray</c>)
///     is spoken by its letter name and not as the dictionary word of that letter (the article for <c>a</c>), except the
///     archaic prefix of a lower-case <c>a-hunting</c>, the interjection <c>a-ha</c> and the French <c>à-la-carte</c>. A French phrase written
///     <c>X-à-Y</c> with the accented <c>à</c> (<c>tête-à-tête</c>, <c>vis-à-vis</c>, <c>pied-à-terre</c>) has its primary
///     stress on the last element and a secondary stress on the first.
///     A word with a diacritic is looked up without it (<c>café</c> as <c>cafe</c>). A word the lexicon and the
///     inflection rules do not know is tried as a productive prefix (<c>un</c>, <c>re</c>, <c>over</c> ...) plus a
///     known word (<c>unfollowed</c>), as the prefix <i>co</i> plus a known word (<c>codriver</c>), then as an archaic compound of <i>here</i>, <i>there</i> or <i>where</i> and a preposition
///     (<c>whereon</c>), before it is handed to the letter-to-sound fallback.
///     </para>
///     <para>Stateless apart from its immutable collaborators; thread-safe.</para>
/// </remarks>
internal sealed class WordPronouncer
{
    /// <summary>The shortest remainder after a prefix for the split to be trusted.</summary>
    private const int MinPrefixedRemainder = 4;

    /// <summary>The fewest letters of every element of a compound that a voice speaks as separate words (a shorter element is a letter, a particle or a function word).</summary>
    private const int MinApartElement = 3;

    /// <summary>The fewest letters of the <i>-ing</i> participle that ends such a compound.</summary>
    private const int MinParticipleLength = 5;

    /// <summary>The spelling of the prefix <i>co</i> (<i>codriver</i>), which is not one of <see cref="Prefixes"/> because the dictionary's stress for it is a toss-up and it is applied after the British spellings.</summary>
    private const string CoLetters = "co";

    /// <summary>The prefix <i>co</i> with the primary stress, before a root that is a compound element (<i>codriver</i>: the root's own primary stress becomes secondary).</summary>
    private static readonly Pronunciation CoPrimary = Pronunciation.Parse("K OW1");

    /// <summary>The prefix <i>co</i> with the secondary stress, before a root that keeps its primary stress (<i>cooperate</i>).</summary>
    private static readonly Pronunciation CoSecondary = Pronunciation.Parse("K OW2");

    /// <summary>The names of the digits, spoken as lexicon words.</summary>
    private static readonly string[] DigitWords = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"];

    /// <summary>The fewest letters of a word that is a part of a mixed-case word (<i>Doc</i> of <i>DocPilot</i>); two-letter particles of names (<i>De</i>, <i>Le</i>, <i>Mc</i>) are not parts.</summary>
    private const int MinMixedCasePart = 3;

    /// <summary>The most capitals of a run at the end of a mixed-case word that is spoken by the letter names (<i>GPT</i> of <i>ChatGPT</i>).</summary>
    private const int MaxInitialismPart = 5;

    /// <summary>
    ///     The short function words that may be a part of a mixed-case word of fewer than <see cref="MinMixedCasePart"/> letters
    ///     (<i>MySQL</i>, <i>NoSQL</i>, <i>OnTime</i>); a closed list of English grammar, because a two-letter part is otherwise the particle of a name.
    /// </summary>
    private static readonly HashSet<string> ShortCompoundWords = new(
        ["my", "go", "no", "to", "in", "on", "up", "do", "be", "we", "me", "so", "by", "of", "or", "at", "as", "is", "it", "if", "an", "he"],
        StringComparer.Ordinal);

    /// <summary>The small function words that are unstressed when they are a later part of a hyphenated compound (<c>mother-in-law</c>).</summary>
    private static readonly HashSet<string> UnstressedCompoundParts = new(
        ["of", "the", "a", "an", "in", "to", "for", "and", "or", "on", "at", "by", "as"],
        StringComparer.Ordinal);

    /// <summary>The reduced sound of <i>to</i> and <i>of</i> inside a compound (<c>day-to-day</c>, <c>state-of-the-art</c>): the vowel of <i>of</i> stays the full one, without a stress mark.</summary>
    private static readonly Dictionary<string, Pronunciation> CompoundPartForms = new(StringComparer.Ordinal)
    {
        ["to"] = Pronunciation.Parse("T AH0"),
        ["of"] = Pronunciation.Parse("AH2 V"),
    };

    /// <summary>The productive prefixes and their sounds, longest first so that <c>counter</c> is tried before <c>co</c>-like shorter ones.</summary>
    private static readonly (string Prefix, Pronunciation Phones)[] Prefixes =
    [
        ("counter", Pronunciation.Parse("K AW2 N T ER0")),
        ("under", Pronunciation.Parse("AH2 N D ER0")),
        ("super", Pronunciation.Parse("S UW2 P ER0")),
        ("inter", Pronunciation.Parse("IH2 N T ER0")),
        ("multi", Pronunciation.Parse("M AH2 L T IY0")),
        ("semi", Pronunciation.Parse("S EH2 M IY0")),
        ("anti", Pronunciation.Parse("AE2 N T IY0")),
        ("over", Pronunciation.Parse("OW2 V ER0")),
        ("non", Pronunciation.Parse("N AA2 N")),
        ("out", Pronunciation.Parse("AW2 T")),
        ("sub", Pronunciation.Parse("S AH0 B")),
        ("dis", Pronunciation.Parse("D IH0 S")),
        ("mis", Pronunciation.Parse("M IH0 S")),
        ("pre", Pronunciation.Parse("P R IY0")),
        ("un", Pronunciation.Parse("AH0 N")),
        ("re", Pronunciation.Parse("R IY0")),
    ];

    /// <summary>
    ///     The prefixes of <see cref="Prefixes"/> that keep their full vowel, with a secondary stress, before a consonant in a word the dictionary lacks
    ///     (<i>recontainment</i>, <i>refiring</i> read as <i>ree-containment</i>, not with the schwa of <i>ruh-</i>). A curated list kept
    ///     apart from <see cref="Prefixes"/>, which also feeds <see cref="CompoundPrefixForms"/>, so a hyphenated <i>re-enter</i> and a word the dictionary lists
    ///     (<i>rebuild</i>) are unchanged.
    /// </summary>
    private static readonly Dictionary<string, Pronunciation> FullVowelPrefixes = new(StringComparer.Ordinal)
    {
        ["re"] = Pronunciation.Parse("R IY2"),
    };

    /// <summary>
    ///     The prefixes of <see cref="CompoundPrefixForms"/> that keep their full vowel, with a secondary stress, before a consonant of the word after a hyphen
    ///     (<i>pre-printed</i>, <i>re-firing</i> read with the long vowel IY2 of the prefix, not the reduced IY0); the hyphenated counterpart of <see cref="FullVowelPrefixes"/>, a small curated list.
    /// </summary>
    private static readonly Dictionary<string, Pronunciation> HyphenFullVowelPrefixes = new(StringComparer.Ordinal)
    {
        ["re"] = Pronunciation.Parse("R IY2"),
        ["pre"] = Pronunciation.Parse("P R IY2"),
    };

    /// <summary>The same prefixes with the primary stress they have as a word of their own, for the compound spoken as separate words.</summary>
    private static readonly Dictionary<string, Pronunciation> HyphenStressedPrefixes = new(StringComparer.Ordinal)
    {
        ["re"] = Pronunciation.Parse("R IY1"),
        ["pre"] = Pronunciation.Parse("P R IY1"),
    };

    /// <summary>
    ///     The prefixes that, written with a hyphen before a word, keep the primary stress on that word (<c>re-enter</c>,
    ///     <c>non-fiction</c>, <c>ex-wife</c>), with the sound and weak stress they have as a prefix. In the dictionary
    ///     the primary stress is on the root for 99 percent of the words with <c>un-</c>, 96 of <c>dis-</c>, 95 of <c>mis-</c>,
    ///     92 of <c>re-</c>, 87 of <c>ex-</c>, 85 of <c>de-</c>, 83 of <c>pre-</c>, 81 of <c>semi-</c>, 77 of <c>non-</c>, 76 of
    ///     <c>anti-</c> and 73 of <c>inter-</c>; for <c>co-</c>, <c>sub-</c>, <c>post-</c>, <c>multi-</c>, <c>super-</c> and
    ///     <c>pro-</c> it is a toss-up (and for <c>over-</c>, <c>under-</c>, <c>out-</c>, <c>self-</c> and the like it is on the
    ///     first element), so those are compounds like any other.
    /// </summary>
    private static readonly Dictionary<string, Pronunciation> CompoundPrefixForms = BuildCompoundPrefixForms();

    /// <summary>
    ///     The combining forms (<c>bio-</c>, <c>micro-</c>, <c>electro-</c> ...) with their sound as a first element, the
    ///     stressed vowel secondary. Before a root of three or more syllables, or one whose primary stress is not on its
    ///     first syllable, the root keeps the primary stress and the combining form has the secondary (<c>bio-mechanical</c>:
    ///     <c>B AY2 OW0 M AH0 K AE1 N IH0 K AH0 L</c>); before a shorter root with its stress first the word is a compound
    ///     like any other (<c>biomass</c>, <c>microchip</c>: the first element primary). In the dictionary the root has
    ///     the primary stress in 92 percent of the 188 words of an <c>-o</c> combining form and a root of three or more
    ///     syllables (90 percent of 60 for the others such as <c>mega-</c> and <c>ultra-</c>) and in 1.4 percent of the 145
    ///     with a root of one syllable.
    /// </summary>
    private static readonly Dictionary<string, Pronunciation> CombiningForms = new(StringComparer.Ordinal)
    {
        ["aero"] = Pronunciation.Parse("EH2 R OW0"),
        ["astro"] = Pronunciation.Parse("AE2 S T R OW0"),
        ["auto"] = Pronunciation.Parse("AO2 T OW0"),
        ["bio"] = Pronunciation.Parse("B AY2 OW0"),
        ["cardio"] = Pronunciation.Parse("K AA2 R D IY0 OW0"),
        ["electro"] = Pronunciation.Parse("IH0 L EH2 K T R OW0"),
        ["geo"] = Pronunciation.Parse("JH IY2 OW0"),
        ["hydro"] = Pronunciation.Parse("HH AY2 D R OW0"),
        ["hyper"] = Pronunciation.Parse("HH AY2 P ER0"),
        ["hypo"] = Pronunciation.Parse("HH AY2 P OW0"),
        ["immuno"] = Pronunciation.Parse("IH2 M Y AH0 N OW0"),
        ["infra"] = Pronunciation.Parse("IH2 N F R AH0"),
        ["macro"] = Pronunciation.Parse("M AE2 K R OW0"),
        ["mega"] = Pronunciation.Parse("M EH2 G AH0"),
        ["micro"] = Pronunciation.Parse("M AY2 K R OW0"),
        ["mono"] = Pronunciation.Parse("M AA2 N OW0"),
        ["multi"] = Pronunciation.Parse("M AH2 L T IY0"),
        ["nano"] = Pronunciation.Parse("N AE2 N OW0"),
        ["neo"] = Pronunciation.Parse("N IY2 OW0"),
        ["neuro"] = Pronunciation.Parse("N UH2 R OW0"),
        ["paleo"] = Pronunciation.Parse("P EY2 L IY0 OW0"),
        ["photo"] = Pronunciation.Parse("F OW2 T OW0"),
        ["poly"] = Pronunciation.Parse("P AA2 L IY0"),
        ["proto"] = Pronunciation.Parse("P R OW2 T OW0"),
        ["pseudo"] = Pronunciation.Parse("S UW2 D OW0"),
        ["psycho"] = Pronunciation.Parse("S AY2 K OW0"),
        ["retro"] = Pronunciation.Parse("R EH2 T R OW0"),
        ["socio"] = Pronunciation.Parse("S OW2 S IY0 OW0"),
        ["techno"] = Pronunciation.Parse("T EH2 K N OW0"),
        ["thermo"] = Pronunciation.Parse("TH ER2 M OW0"),
        ["ultra"] = Pronunciation.Parse("AH2 L T R AH0"),
    };

    /// <summary>The fewest syllables of a root that keeps its primary stress after a combining form.</summary>
    private const int MinStressKeepingRootSyllables = 3;

    /// <summary>
    ///     Builds the prefix table of hyphenated words: the productive prefixes whose root keeps the primary stress.
    /// </summary>
    /// <returns>The sound of each such prefix.</returns>
    private static Dictionary<string, Pronunciation> BuildCompoundPrefixForms()
    {
        string[] names = ["re", "pre", "un", "dis", "mis", "non", "anti", "semi", "inter"];
        var forms = new Dictionary<string, Pronunciation>(StringComparer.Ordinal);
        foreach (var (prefix, phones) in Prefixes)
        {
            if (Array.IndexOf(names, prefix) >= 0)
            {
                forms[prefix] = phones;
            }
        }

        // Prefixes that are not productive for the words the dictionary lacks (exacted and decide are not ex-wife and de-ice)
        forms["ex"] = Pronunciation.Parse("EH2 K S");
        forms["de"] = Pronunciation.Parse("D IY0");
        return forms;
    }

    /// <summary>The most British-spelling rules combined in one respelling.</summary>
    private const int MaxSpellingRules = 3;

    /// <summary>
    ///     The adverbs of the archaic compounds (<i>hereby</i>, <i>thereon</i>, <i>whereupon</i>) with their reduced sound
    ///     as a first element: the vowel of the adverb is unstressed, the stress is on the preposition.
    /// </summary>
    private static readonly (string Adverb, Pronunciation Sound)[] ArchaicAdverbs =
    [
        ("where", Pronunciation.Parse("W EH0 R")),
        ("there", Pronunciation.Parse("DH EH0 R")),
        ("here", Pronunciation.Parse("HH IH0 R")),
    ];

    /// <summary>
    ///     The prepositions that the dictionary's own archaic compounds end in (<i>hereafter</i>, <i>thereby</i>, <i>wherein</i>,
    ///     <i>thereof</i>, <i>thereon</i>, <i>thereto</i>, <i>thereupon</i>, <i>herewith</i>): a closed grammatical class, so a compound
    ///     with another word (<i>therefore</i>, <i>whereas</i>, <i>hereditary</i>) is not one of them.
    /// </summary>
    private static readonly string[] ArchaicPrepositions = ["after", "at", "by", "for", "from", "in", "into", "of", "on", "to", "unto", "upon", "with", "under"];

    /// <summary>The fewest letters of an <i>-ing</i> form that follows the archaic prefix <c>a-</c> (<c>a-going</c>, <c>a-hunting</c>).</summary>
    private const int MinArchaicStemLength = 4;

    /// <summary>The shortest first element of a place name in <c>-mouth</c>.</summary>
    private const int MinPlaceNameStem = 2;

    /// <summary>The reduced last element of an English place name in <c>-mouth</c>.</summary>
    private static readonly Pronunciation ReducedMouth = Pronunciation.Parse("M AH0 TH");

    /// <summary>The time any one spelling rule may take on one word (the words are short; this only bounds a pathological input).</summary>
    private static readonly TimeSpan SpellingRuleTimeout = TimeSpan.FromSeconds(1);

    /// <summary>
    ///     The correspondences between British and American spellings, each a pattern on the lower-case word and its
    ///     replacement (see <see cref="TryAmericanSpelling"/>). The contexts (a consonant before, a minimum length) keep
    ///     each rule to the words where the letters are the spelling convention and not part of the root.
    /// </summary>
    private static readonly (Regex Pattern, string Replacement)[] BritishSpellingRules =
    [
        (SpellingRule("oeu"), "eu"),
        (SpellingRule("(?<=^(?=.{7}).*[bcdfghjklmnpqrstvwxz])ae(?=[bcdfghjklmnpqrstvwxz])"), "e"),
        (SpellingRule("^oe(?=[bcdfghjklmnpqrstvwxz])|(?<=rh)oe(?=a)"), "e"),
        (SpellingRule("(?<=[a-z]{2}[bcdfghjklmnpqrstvwxz])our(?=$|s$|ed$|ing$|ite|ful|able|ably|less|ism|ist)"), "or"),
        (SpellingRule("(?<=[a-z]{3}[tbv])re$"), "er"),
        (SpellingRule("(?<=[a-z]{3}[tbv])res$"), "ers"),
        (SpellingRule("(?<=[a-z]{3}[tbv])red$"), "ered"),
        (SpellingRule("(?<=[a-z]{3}[tbv])ring$"), "ering"),
        (SpellingRule("(?<=[a-z]{3}[bcdfghjklmnpqrstvwxz])is(?=(e|es|ed|ing|ation|ations)$)"), "iz"),
        (SpellingRule("(?<=[a-z]{3})ys(?=(e|ed|ing)$)"), "yz"),
        (SpellingRule("(?<=[a-z]{2}[bcdfghjklmnpqrstvwxz][ae])ll(?=(ed|ing|er|ers)$)"), "l"),
        (SpellingRule("(?<=[a-z]{2}[fc])ence(?=s?$)"), "ense"),
        (SpellingRule("(?<=[a-z]{3})ogue(?=s?$)"), "og"),
        (SpellingRule("(?<=[a-z]{4})amme(?=s?$)"), "am"),
    ];
    /// <summary>The lexicon.</summary>
    private readonly CmuLexicon _lexicon;

    /// <summary>The reading tables.</summary>
    private readonly ReadingPronunciations _readings;

    /// <summary>The reviewed corrections of wrong dictionary entries.</summary>
    private readonly LexiconCorrections _corrections;

    /// <summary>The reviewed additions: words the dictionary lacks, consulted after it.</summary>
    private readonly LexiconCorrections _additions;

    /// <summary>The out-of-vocabulary fallback.</summary>
    private readonly LetterToSound _letterToSound;

    /// <summary>
    ///     Initializes a pronouncer.
    /// </summary>
    /// <param name="lexicon">The lexicon.</param>
    /// <param name="readings">The reading tables.</param>
    /// <param name="letterToSound">The fallback for words the lexicon and the morphology cannot pronounce.</param>
    /// <param name="corrections">The reviewed corrections of wrong dictionary entries, or <see langword="null"/> for the embedded table.</param>
    /// <param name="additions">The reviewed additions of words the dictionary lacks, or <see langword="null"/> for the embedded table.</param>
    public WordPronouncer(CmuLexicon lexicon, ReadingPronunciations readings, LetterToSound letterToSound, LexiconCorrections? corrections = null, LexiconCorrections? additions = null)
    {
        _lexicon = lexicon;
        _readings = readings;
        _letterToSound = letterToSound;
        _corrections = corrections ?? LexiconCorrections.Default;
        _additions = additions ?? LexiconCorrections.Additions;
    }

    /// <summary>
    ///     Pronounces a word.
    /// </summary>
    /// <param name="word">The word as written; any case, apostrophes straight or typographic.</param>
    /// <param name="readingId">The reading id the text analysis chose for it, or <see langword="null"/>.</param>
    /// <returns>The pronounced word, or <see langword="null"/> when the word contains letters that cannot be pronounced.</returns>
    public PronouncedWord? Pronounce(string word, string? readingId)
    {
        var normalized = Normalize(word);
        if (normalized is null)
        {
            return null;
        }

        // A word written with a capital is treated as a name by the rules that read the spelling of an unknown word
        var capitalized = word.Length > 0 && char.IsUpper(word[0]);
        return normalized.Contains('-') ? PronounceCompound(normalized, capitalized, StartsWithGraveA(word), IsFrenchPhrase(word)) : PronounceSimple(normalized, readingId, capitalized, IsInitialismShape(word), InitialismStem(word));
    }

    /// <summary>
    ///     Tells whether a word as written begins with the accented <c>à</c>, the French preposition of <c>à-la-carte</c> and
    ///     <c>à-la-mode</c>, which is not the letter <c>A</c>.
    /// </summary>
    /// <param name="word">The word as written.</param>
    /// <returns><see langword="true"/> when the first letter is <c>à</c> or <c>À</c>, whether precomposed or with a combining accent.</returns>
    private static bool StartsWithGraveA(string word)
    {
        var folded = word.Normalize(NormalizationForm.FormC);
        return folded.Length > 0 && folded[0] is '\u00E0' or '\u00C0';
    }

    /// <summary>
    ///     Tells whether a hyphenated word as written is a French phrase of the form <c>X-à-Y</c>: three elements whose middle one
    ///     is the accented <c>à</c> (<c>tête-à-tête</c>, <c>vis-à-vis</c>, <c>pied-à-terre</c>, <c>face-à-face</c>).
    /// </summary>
    /// <remarks>
    ///     The rule is keyed on the written accent, which <see cref="Normalize"/> folds away, so the English <c>up-a-tree</c> and
    ///     <c>mother-in-law</c>, the other French phrases (<c>cul-de-sac</c>, <c>coup-de-grâce</c>) and the unaccented
    ///     <c>tete-a-tete</c> are not touched.
    /// </remarks>
    /// <param name="word">The word as written.</param>
    /// <returns><see langword="true"/> for <c>tête-à-tête</c>, <c>vis-à-vis</c>, <c>TÊTE-À-TÊTE</c>; <see langword="false"/> otherwise.</returns>
    private static bool IsFrenchPhrase(string word)
    {
        var parts = word.Normalize(NormalizationForm.FormC).Split('-');
        return parts.Length == 3 && parts[0].Length > 0 && parts[2].Length > 0 && string.Equals(parts[1], "\u00E0", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Gets the name of a letter as a pronounced word.
    /// </summary>
    /// <param name="letter">A Latin letter.</param>
    /// <returns>The name, or <see langword="null"/> when the letter has no ASCII form.</returns>
    public static PronouncedWord? Letter(char letter)
    {
        var folded = Normalize(letter.ToString());
        if (folded is { Length: 1 } && LetterNames.TryGet(folded[0], out var name))
        {
            return new PronouncedWord(name, PronunciationSource.Spelled);
        }

        return null;
    }

    /// <summary>
    ///     Gets the name of a digit as a pronounced word.
    /// </summary>
    /// <param name="digit">An ASCII digit.</param>
    /// <returns>The word.</returns>
    public PronouncedWord Digit(char digit)
    {
        var variants = _lexicon.Lookup(DigitWords[digit - '0']);
        return new PronouncedWord(variants[0], PronunciationSource.Digits);
    }

    /// <summary>
    ///     Splits a word written in mixed case (<i>DocPilot</i>, <i>ChatGPT</i>, <i>macOS</i>) into the words and letters it is
    ///     made of, when the word as a whole would be guessed by the letter-to-sound model and every part is known.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     A word that has a lower-case letter directly before a capital letter is the written form of a compound (a product or
    ///     company name, an identifier): its parts are words, and a speaker says them as words with a stress each. The letter-to-sound model,
    ///     which has no notion of the joint, reads the whole as one nonsense word (<i>DocPilot</i> as <c>D AA1 K P IH0 L AH0 T</c>, with the
    ///     <i>p</i> run into the <i>k</i>; <i>OneDrive</i> with the vowel of <i>on</i>; <i>ChatGPT</i> as <i>chatpt</i>).
    ///     </para>
    ///     <para>
    ///     The rule is the general shape, not a list of names: the word is ASCII letters only and is cut at every boundary from a
    ///     lower-case to an upper-case letter; the first part is a word (lower case or capitalized) or a single lower-case letter
    ///     (<i>eBooks</i>, <i>iMac</i>: the letter name), the later parts are capitalized words, and the last may be a run of two to
    ///     five capitals (<i>GPT</i>, <i>SQL</i>, <i>OS</i>: the letter names). A part that is a word has at least
    ///     <see cref="MinMixedCasePart"/> letters, or is one of the closed list of short function words of
    ///     <see cref="ShortCompoundWords"/> (<i>MySQL</i>, <i>NoSQL</i>, <i>OnTime</i>), so the particles of names (<i>De</i>, <i>Le</i>, <i>Di</i>,
    ///     <i>La</i>, <i>Mc</i>: <i>DeShawn</i>, <i>LeBron</i>, <i>McFly</i>) are never parts, and neither is a first part <i>Mac</i>
    ///     before a capitalized word (the surname prefix: <i>MacTavish</i>). Every word part must be pronounced by the dictionary, the reviewed tables or the
    ///     morphology: one part that the model would guess (<i>Tik</i> of <i>TikTok</i>, <i>Postgre</i> of <i>PostgreSQL</i>) leaves the whole
    ///     word to the model. A word that is known as a whole (<i>GitHub</i>, <i>YouTube</i>, <i>iPhone</i>, <i>McDonald</i>, <i>LinkedIn</i>, <i>BlackBerry</i>, <i>PhD</i>, <i>iOS</i>)
    ///     is never split, because only a word that would be guessed reaches the rule; a token with no internal lower-to-upper boundary
    ///     (<i>NASA</i>, <i>Nasa</i>, <i>nasa</i>, <i>SQLite</i>, <i>GPTChat</i>) is not a candidate either.
    ///     </para>
    /// </remarks>
    /// <param name="written">The word as written, letters only (the caller cuts a possessive or contraction off first).</param>
    /// <returns>The text and the pronunciation of each part (a letter name for each letter of a run of capitals), or <see langword="null"/> when the word is not split.</returns>
    internal IReadOnlyList<(string Text, PronouncedWord Word)>? SplitMixedCase(string written)
    {
        ArgumentNullException.ThrowIfNull(written);
        if (written.Length <= MinMixedCasePart || !written.All(char.IsAsciiLetter))
        {
            return null;
        }

        // Cut at every boundary from a lower-case to an upper-case letter
        var parts = new List<string>();
        var start = 0;
        for (var i = 1; i < written.Length; i++)
        {
            if (char.IsAsciiLetterLower(written[i - 1]) && char.IsAsciiLetterUpper(written[i]))
            {
                parts.Add(written[start..i]);
                start = i;
            }
        }

        if (parts.Count == 0)
        {
            return null;
        }

        parts.Add(written[start..]);

        // The surname prefix Mac before a capitalized part is not a word of its own
        if (parts[0] == "Mac")
        {
            return null;
        }

        // Only a word that would be guessed is split: a word known as a whole keeps its pronunciation
        var whole = Pronounce(written, null);
        if (whole is null || whole.Source != PronunciationSource.LetterToSound)
        {
            return null;
        }

        var result = new List<(string Text, PronouncedWord Word)>();
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (i == 0 && part.Length == 1 && char.IsAsciiLetterLower(part[0]))
            {
                // A single lower-case letter in front of a word (eBooks, iMac) is the letter name
                result.Add((part, Letter(part[0])!));
            }
            else if (i == parts.Count - 1 && i > 0 && part.Length is >= 2 and <= MaxInitialismPart && part.All(char.IsAsciiLetterUpper))
            {
                // A run of capitals at the end (ChatGPT, MySQL, macOS) is spoken by the letter names
                result.AddRange(part.Select(letter => (letter.ToString(), Letter(letter)!)));
            }
            else if (IsMixedCaseWordPart(part, i == 0))
            {
                var pronounced = PronounceSimple(part.ToLowerInvariant(), null, capitalized: false);
                if (pronounced.Source is not (PronunciationSource.Lexicon or PronunciationSource.Morphology))
                {
                    return null;
                }

                result.Add((part, pronounced));
            }
            else
            {
                return null;
            }
        }

        return result;
    }

    /// <summary>
    ///     Tells whether a part of a mixed-case word has the shape of a word: a capital letter (not for the first part) and lower-case
    ///     letters, at least <see cref="MinMixedCasePart"/> of them in all or one of <see cref="ShortCompoundWords"/>.
    /// </summary>
    /// <param name="part">The part, ASCII letters only.</param>
    /// <param name="first">Whether it is the first part, which may be written in lower case.</param>
    /// <returns><see langword="true"/> for <c>Doc</c>, <c>Pilot</c>, <c>My</c>; for the first part also <c>mac</c>.</returns>
    private static bool IsMixedCaseWordPart(string part, bool first)
    {
        string rest;
        if (char.IsAsciiLetterUpper(part[0]))
        {
            rest = part[1..];
        }
        else
        {
            rest = first ? part : string.Empty;
        }

        return rest.Length > 0 && rest.All(char.IsAsciiLetterLower) && (part.Length >= MinMixedCasePart || ShortCompoundWords.Contains(part.ToLowerInvariant()));
    }

    /// <summary>
    ///     Pronounces a word that has no hyphen.
    /// </summary>
    /// <param name="word">The normalized word (lower case, ASCII letters and apostrophes).</param>
    /// <param name="readingId">The reading id, or <see langword="null"/>.</param>
    /// <param name="capitalized">Whether the word was written with a capital letter (a name, or the first word of a sentence).</param>
    /// <param name="initialism">Whether the word was written like an initialism (see <see cref="IsInitialismShape"/>).</param>
    /// <param name="initialismStem">The normalized stem when the word was written as an initialism with a lower-case plural or possessive ending (see <see cref="InitialismStem"/>), otherwise <see langword="null"/>.</param>
    /// <returns>The pronounced word.</returns>
    private PronouncedWord PronounceSimple(string word, string? readingId, bool capitalized, bool initialism = false, string? initialismStem = null)
    {
        // The reading the text analysis chose, when the table can resolve this spelling under it
        if (readingId is not null && _readings.TryResolve(word, readingId, out var read) && read is not null)
        {
            return new PronouncedWord(read, PronunciationSource.Reading);
        }

        // A word whose dictionary entry is a known transcription error (nobly)
        if (_corrections.TryGet(word, out var corrected))
        {
            return new PronouncedWord(corrected, PronunciationSource.Lexicon);
        }

        // The dictionary's first variant is the default
        var listed = _lexicon.Lookup(word);
        if (listed.Count > 0)
        {
            return new PronouncedWord(Morphology.OrderVariants(word, listed, _lexicon)[0], PronunciationSource.Lexicon);
        }

        // A word the dictionary lacks whose pronunciation was reviewed and added (agave, aquiver)
        if (_additions.TryGet(word, out var added))
        {
            return new PronouncedWord(added, PronunciationSource.Lexicon);
        }

        // A form the dictionary lacks, derived from its stem (cats, unfollowed, zebra's); a reviewed correction or addition is a stem too (espied, obelisks)
        if (Morphology.TryDerive(word, ListedOrCorrectedOrAdded, out var derivation))
        {
            return new PronouncedWord(derivation.Pronunciations[0], PronunciationSource.Morphology);
        }

        // A productive prefix on a known word (unfollow, rebuild, overpriced)
        var prefixed = TryPrefixed(word);
        if (prefixed is not null)
        {
            return new PronouncedWord(prefixed, PronunciationSource.Morphology);
        }

        // An archaic adverb compound the dictionary lacks (whereon, hereof, therewith): here, there or where plus a preposition; no name has this shape, so a capital (the start of a sentence) does not matter
        var archaic = TryArchaicCompound(word);
        if (archaic is not null)
        {
            return new PronouncedWord(archaic, PronunciationSource.Morphology);
        }

        // A British spelling of a dictionary word (manoeuvring, analyse, civilisation); not for a name, whose letters
        // are not a spelling convention (Kraemer is not Kremer)
        var american = capitalized ? null : TryAmericanSpelling(word);
        if (american is not null)
        {
            return new PronouncedWord(american, PronunciationSource.Morphology);
        }

        // An English place name in -mouth, whose last element is reduced (Portsmouth, Plymouth: M AH0 TH)
        var placeName = capitalized ? TryPlaceNameInMouth(word) : null;
        if (placeName is not null)
        {
            return new PronouncedWord(placeName, PronunciationSource.Morphology);
        }

        // The prefix co- on a known word the dictionary lacks as a whole (codriver, cocreator, cosigner); not for a name, and after the
        // British spellings (colour is not co-lour)
        var coCompound = capitalized ? null : TryCoCompound(word);
        if (coCompound is not null)
        {
            return new PronouncedWord(coCompound, PronunciationSource.Morphology);
        }

        // The plural of a listed word that ends in a vowel letter, which the plural guard of the morphology refuses (tsunamis, yetis, emus); also for a
        // capitalized word (a sentence may start with it: Tsunamis), but not for a word written as an initialism (HSUS is not the plural of hsu)
        if (!initialism && Morphology.TryDeriveVowelFinalPlural(word, ListedOrCorrectedOrAdded, out var vowelPlural))
        {
            return new PronouncedWord(vowelPlural.Pronunciations[0], PronunciationSource.Morphology);
        }

        // The plural or possessive of an initialism (AICs, AIC's, AICs'): the stem as it is spoken (a reviewed word, else the letter names) and the ending
        if (initialismStem is not null)
        {
            var stem = PronounceSimple(initialismStem, null, capitalized: true, initialism: true);
            return new PronouncedWord(Morphology.Apply(stem.Pronunciation, SuffixKind.PluralS), stem.Source);
        }

        // An initialism the dictionary lacks (USGS, NBER, ASPCA): spelled by the letter names, not guessed as a word
        if (initialism)
        {
            return new PronouncedWord(SpellLetters(word), PronunciationSource.Spelled);
        }

        // Out of vocabulary: never silent
        if (_letterToSound.TryConvert(word, out var guessed))
        {
            return new PronouncedWord(guessed, PronunciationSource.LetterToSound);
        }

        return new PronouncedWord(Pronunciation.Empty, PronunciationSource.LetterToSound);
    }

    /// <summary>
    ///     Tells whether a word as written has the shape of an initialism: two to five capital letters with a vowel, not
    ///     only the letters of Roman numerals.
    /// </summary>
    /// <param name="word">The word as written.</param>
    /// <returns><see langword="true"/> for <c>USGS</c>, <c>NBER</c>, <c>ASPCA</c>; <see langword="false"/> for <c>Usgs</c>, <c>NSFW</c> (no vowel: the text analysis spells it), <c>VII</c> and <c>CIVIC</c> (Roman numeral letters only) and words of six letters or more.</returns>
    /// <remarks>
    ///     A word that the dictionary, the reviewed additions and the rules do not know, written this way, is far more often
    ///     an initialism than a shouted word: on the repository's text corpora the letter names were right for most such
    ///     words, while the letter-to-sound guess for them is a nonsense word (<c>USGS</c> as <c>ʌsɡz</c>). The vowel-less
    ///     ones never reach here (the text analysis spells them outside shouted text).
    /// </remarks>
    private static bool IsInitialismShape(string word)
    {
        if (word.Length is < 2 or > 5)
        {
            return false;
        }

        var vowel = false;
        var roman = true;
        foreach (var character in word)
        {
            if (character is not (>= 'A' and <= 'Z'))
            {
                return false;
            }

            vowel |= character is 'A' or 'E' or 'I' or 'O' or 'U';
            roman &= character is 'I' or 'V' or 'X' or 'L' or 'C' or 'D' or 'M';
        }

        return vowel && !roman;
    }

    /// <summary>
    ///     Finds the stem of a word written as an initialism with a lower-case plural or possessive ending.
    /// </summary>
    /// <param name="word">The word as written.</param>
    /// <returns>
    ///     The normalized (lower-case) stem for <c>AICs</c>, <c>AIC's</c>, <c>AIC’s</c>, <c>AICs'</c> and <c>AICs’</c> when the
    ///     stem has the shape of an initialism (see <see cref="IsInitialismShape"/>); otherwise <see langword="null"/>
    ///     (<c>Is</c>, <c>As</c>, <c>Its</c>, <c>PCs</c> and <c>CDs</c> without a vowel, <c>IDs</c> of Roman numeral letters only,
    ///     <c>PhDs</c> in other case patterns).
    /// </returns>
    /// <remarks>
    ///     The plural and the possessive of an initialism are spoken like the stem, so the decision for <c>AIC</c> (the letter
    ///     names), <c>VTOL</c> (a reviewed word) or any other initialism is made once for the stem. The endings are the
    ///     same sounds (a plural, a possessive, a plural possessive).
    /// </remarks>
    private static string? InitialismStem(string word)
    {
        foreach (var ending in new[] { "'s", "\u2019s", "s'", "s\u2019", "s" })
        {
            if (word.Length > ending.Length && word.EndsWith(ending, StringComparison.Ordinal) && IsInitialismShape(word[..^ending.Length]))
            {
                return word[..^ending.Length].ToLowerInvariant();
            }
        }

        return null;
    }

    /// <summary>
    ///     Spells a word by the names of its letters, each with its own primary stress, as the dictionary writes many of
    ///     its initialisms (<c>ESPN</c> is <c>IY1 EH1 S P IY1 EH1 N</c>), so no letter loses its full vowel.
    /// </summary>
    /// <param name="word">The normalized (lower-case) word of ASCII letters.</param>
    /// <returns>The pronunciation.</returns>
    private static Pronunciation SpellLetters(string word)
    {
        var phones = new List<Phone>(word.Length * 3);
        foreach (var letter in word)
        {
            LetterNames.TryGet(letter, out var name);
            phones.AddRange(name.Phones);
        }

        return new Pronunciation(phones.ToArray());
    }

    /// <summary>
    ///     Makes the secondary stress of a combining form primary, for a first element that carries the main stress.
    /// </summary>
    /// <param name="form">The combining form's sound, its stressed vowel secondary.</param>
    /// <returns>The sound with that vowel primary.</returns>
    private static Pronunciation WithPrimaryStress(Pronunciation form)
    {
        var phones = form.Phones.ToArray();
        for (var i = 0; i < phones.Length; i++)
        {
            if (phones[i].IsVowel && phones[i].Stress == 2)
            {
                phones[i] = phones[i].WithStress(1);
                break;
            }
        }

        return new Pronunciation(phones);
    }

    /// <summary>
    ///     Pronounces a word as a productive prefix followed by a word the dictionary or the morphology knows.
    /// </summary>
    /// <remarks>
    ///     Only a word the dictionary does not list reaches here, and only a remainder of at least
    ///     <see cref="MinPrefixedRemainder"/> letters that is itself known is accepted, so a real word that merely begins like a
    ///     prefix is never split. The prefix is unstressed (or secondary) and the remainder keeps its stress.
    /// </remarks>
    /// <param name="word">The normalized word.</param>
    /// <returns>The pronunciation, or <see langword="null"/> when no prefix applies.</returns>
    private Pronunciation? TryPrefixed(string word)
    {
        foreach (var (prefix, reduced) in Prefixes)
        {
            if (word.Length - prefix.Length < MinPrefixedRemainder || !word.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var remainder = word[prefix.Length..];
            var listed = ListedOrCorrectedOrAdded(remainder);
            if (listed.Count > 0)
            {
                return WithPrefix(prefix, reduced, listed[0]);
            }

            if (Morphology.TryDerive(remainder, ListedOrCorrectedOrAdded, out var derivation))
            {
                return WithPrefix(prefix, reduced, derivation.Pronunciations[0]);
            }
        }

        // A combining form before a dictionary word that keeps its own stress (biomechanical, geopolitically)
        foreach (var (form, phones) in CombiningForms)
        {
            if (word.Length - form.Length < MinPrefixedRemainder || !word.StartsWith(form, StringComparison.Ordinal))
            {
                continue;
            }

            var listed = ListedOrCorrected(word[form.Length..]);
            if (listed.Count > 0 && KeepsItsStress(listed[0]))
            {
                return phones.Append(listed[0].Phones);
            }
        }

        return null;
    }

    /// <summary>
    ///     Joins a prefix and the pronunciation of the word it stands before. A prefix of <see cref="FullVowelPrefixes"/> has its full vowel with a
    ///     secondary stress before a consonant (<i>recontainment</i>, <i>refiring</i>), where a voice would reduce the unstressed vowel to a
    ///     schwa; before a vowel (<i>reanimating</i>, <i>reorientation</i>) it keeps its sound, which the renderers already read as a tense <i>i</i>.
    /// </summary>
    /// <param name="prefix">The prefix as written.</param>
    /// <param name="reduced">The sound of the prefix in the table of productive prefixes.</param>
    /// <param name="remainder">The pronunciation of the word after the prefix.</param>
    /// <returns>The pronunciation of the whole word.</returns>
    private static Pronunciation WithPrefix(string prefix, Pronunciation reduced, Pronunciation remainder)
    {
        var phones = FullVowelPrefixes.TryGetValue(prefix, out var full) && remainder.Count > 0 && !remainder[0].IsVowel ? full : reduced;
        return phones.Append(remainder.Phones);
    }

    /// <summary>
    ///     Pronounces a word that is the prefix <i>co</i> followed by a word the dictionary or the reviewed tables list
    ///     (<i>codriver</i>, <i>cocreator</i>, <i>cosigner</i>, <i>coplanner</i>) as <c>K OW</c> and the known word.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     The letter-to-sound model reads the <i>co</i> of an unknown word like the start of <i>cod</i> or <i>cop</i>
    ///     (<i>codriver</i> as <c>K AA1 D R AH0 V ER0</c>, <i>cowriter</i> as <i>cow-writer</i>), while the dictionary lists
    ///     the compounds that are known (<i>coauthor</i>, <i>coworker</i>, <i>cofounder</i>, <i>copayment</i>, <i>cooperate</i>)
    ///     with the vowel of <i>go</i> and the root of the word. The rule is the same prefix rule as <see cref="TryPrefixed"/>, with
    ///     the stress the dictionary has for its own <i>co</i> compounds: a root that keeps its stress (three or more syllables, or
    ///     a primary stress that is not on its first syllable: <i>cooperate</i>, <i>coincidence</i>) keeps its primary stress and
    ///     the prefix has the secondary stress, any other root (<i>coworker</i>, <i>cofounder</i>) takes the primary stress on the
    ///     prefix and its own primary stress as a secondary one, as in a compound.
    ///     </para>
    ///     <para>
    ///     It is a prefix rule and not a splitter: it is reached only by a word that the dictionary, the reviewed tables, the
    ///     morphology and the other prefixes do not know, so a listed word (<i>copper</i>, <i>coffee</i>, <i>cobalt</i>, <i>cogent</i>,
    ///     <i>coward</i>, <i>cotton</i>) is never split; the remainder has at least <see cref="MinPrefixedRemainder"/> letters and is
    ///     itself listed, corrected or added, never derived (a plural of a rare name that ends a word would be accepted: <i>cognates</i> is not <i>co</i> and
    ///     <i>nates</i>, the plural of <i>Nate</i>), so a stem that merely begins with <i>co</i> (<i>cold</i> in <i>coldest</i>,
    ///     <i>cost</i>) leaves no known remainder. The caller applies it to a word not written with a capital letter and after the
    ///     British spellings, so a name (<i>Cowell</i>) and <i>colour</i> are left alone. The remainder may be a name that the dictionary lists
    ///     (<i>cozumel</i> is <i>co</i> and <i>zumel</i>), which is the limit of a rule that trusts the dictionary.
    ///     </para>
    /// </remarks>
    /// <param name="word">The normalized word (lower case).</param>
    /// <returns>The pronunciation, or <see langword="null"/> when the word is not <i>co</i> and a known word of four or more letters.</returns>
    internal Pronunciation? TryCoCompound(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        if (word.Length - CoLetters.Length < MinPrefixedRemainder || !word.StartsWith(CoLetters, StringComparison.Ordinal))
        {
            return null;
        }

        var remainder = word[CoLetters.Length..];
        var listed = ListedOrCorrectedOrAdded(remainder);
        if (listed.Count == 0)
        {
            // Only a word the tables list, never a derived one: the plural of a rare name that ends a word would be accepted (cognates is not co and nates, the plural of Nate)
            return null;
        }

        var root = listed[0];
        return KeepsItsStress(root)
            ? CoSecondary.Append(root.Phones)
            : CoPrimary.Append(WithPrimaryAsSecondary(root).Phones);
    }

    /// <summary>
    ///     Gives a pronunciation's primary stresses the secondary stress, so that the stress of the first element of a compound is the only primary one.
    /// </summary>
    /// <param name="root">The pronunciation of a later element.</param>
    /// <returns>The pronunciation with every primary stress secondary.</returns>
    private static Pronunciation WithPrimaryAsSecondary(Pronunciation root)
    {
        var phones = root.Phones.ToArray();
        for (var i = 0; i < phones.Length; i++)
        {
            if (phones[i].IsVowel && phones[i].Stress == 1)
            {
                phones[i] = phones[i].WithStress(2);
            }
        }

        return new Pronunciation(phones);
    }

    /// <summary>
    ///     Pronounces a word that is <i>here</i>, <i>there</i> or <i>where</i> joined to a preposition (<i>whereon</i>, <i>hereof</i>,
    ///     <i>therewith</i>, <i>thereat</i>) as the adverb with a reduced vowel followed by the preposition with its primary stress.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     The dictionary lists fourteen of these compounds (<i>hereafter</i>, <i>hereby</i>, <i>herein</i>, <i>herewith</i>,
    ///     <i>thereafter</i>, <i>thereby</i>, <i>therein</i>, <i>thereof</i>, <i>thereon</i>, <i>thereto</i>, <i>thereupon</i>,
    ///     <i>whereby</i>, <i>wherein</i> and <i>whereupon</i>) and lacks many of the same pattern (<i>whereon</i>, <i>whereof</i>,
    ///     <i>hereon</i>, <i>hereof</i>, <i>whereto</i>, <i>therefrom</i>, <i>therewith</i>, <i>thereat</i>), which the letter-to-sound
    ///     model guessed (<i>whereon</i> as <c>W IH1 R IY0 AH0 N</c>, with the stress on the adverb and a vowel for the <i>o</i>).
    ///     The listed compounds have the adverb with a reduced vowel (<c>EH0</c>, <c>IH0</c>; <c>EH1</c> or <c>EH2</c> in five) and the
    ///     preposition with its primary stress (<i>whereby</i> <c>W EH0 R B AY1</c>, <i>thereafter</i> <c>DH EH0 R AE1 F T ER0</c>), which is
    ///     the pronunciation given here. The preposition is the variant of the word that has a primary stress (the dictionary
    ///     lists <i>in</i> first without one), or its first variant with its first vowel stressed.
    ///     </para>
    ///     <para>
    ///     The rule is a closed class of English grammar and not a compound splitter: the word must be exactly one of the three
    ///     adverbs followed by one of <see cref="ArchaicPrepositions"/>, so <i>therefore</i>, <i>whereas</i>, <i>wherever</i>,
    ///     <i>hereditary</i>, <i>heretic</i> and <i>therapy</i> are not touched. It comes after the dictionary, the morphology and the
    ///     prefixes, so a listed compound is never replaced. No name has this shape, so the case of the first letter (the start of a
    ///     sentence) does not matter.
    ///     </para>
    /// </remarks>
    /// <param name="word">The normalized word (lower case).</param>
    /// <returns>The pronunciation, or <see langword="null"/> when the word is not such a compound.</returns>
    internal Pronunciation? TryArchaicCompound(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        foreach (var (adverb, sound) in ArchaicAdverbs)
        {
            if (word.Length <= adverb.Length || !word.StartsWith(adverb, StringComparison.Ordinal))
            {
                continue;
            }

            // The rest must be one of the prepositions of the closed class, and a word the tables know
            var preposition = word[adverb.Length..];
            if (Array.IndexOf(ArchaicPrepositions, preposition) < 0)
            {
                continue;
            }

            var variants = ListedOrCorrectedOrAdded(preposition);
            if (variants.Count == 0)
            {
                continue;
            }

            return sound.Append(StressedVariant(variants).Phones);
        }

        return null;
    }

    /// <summary>
    ///     Gets the variant of a word that carries a primary stress, or the first variant with a primary stress put on its first vowel.
    /// </summary>
    /// <param name="variants">The variants of the word; not empty.</param>
    /// <returns>A pronunciation with exactly the primary stress that a stressed word has.</returns>
    private static Pronunciation StressedVariant(IReadOnlyList<Pronunciation> variants)
    {
        foreach (var variant in variants)
        {
            if (variant.Phones.ToArray().Any(phone => phone.IsVowel && phone.Stress == 1))
            {
                return variant;
            }
        }

        var phones = variants[0].Phones.ToArray();
        for (var i = 0; i < phones.Length; i++)
        {
            if (phones[i].IsVowel)
            {
                phones[i] = phones[i].WithStress(1);
                break;
            }
        }

        return new Pronunciation(phones);
    }

    /// <summary>
    ///     Gets the pronunciations of a word the dictionary lists, with its reviewed correction in place of them when it has
    ///     one: a corrected entry is corrected wherever the word is used as a stem of a longer word (<c>animating</c> inside
    ///     <c>reanimating</c>), not only when it is read on its own.
    /// </summary>
    /// <param name="word">The normalized word.</param>
    /// <returns>The corrected pronunciation alone, else the dictionary's variants (empty when the dictionary lacks the word).</returns>
    private IReadOnlyList<Pronunciation> ListedOrCorrected(string word) =>
        _corrections.TryGet(word, out var corrected) ? [corrected] : _lexicon.Lookup(word);

    /// <summary>
    ///     Gets the pronunciations of a word by the order of a word on its own: its reviewed correction, else the dictionary's
    ///     variants, else its reviewed addition; the lookup of every stem of the morphology and of the remainder of a prefixed word.
    /// </summary>
    /// <remarks>
    ///     A form of a corrected or an added word (<c>espied</c> from the corrected <c>espy</c>, <c>alchemists</c>,
    ///     <c>obelisks</c>, <c>servitors</c>) is derived from the reviewed stem, so it is not a reviewed row of its own. A word
    ///     that this lookup lists is read as listed and never derived (the pronouncer looks it up first), so only a word that
    ///     the correction, the dictionary and the additions all lack can change.
    /// </remarks>
    /// <param name="word">The normalized word.</param>
    /// <returns>The corrected pronunciation alone, else the dictionary's variants, else the added pronunciation alone (empty when no table has the word).</returns>
    private IReadOnlyList<Pronunciation> ListedOrCorrectedOrAdded(string word)
    {
        var listed = ListedOrCorrected(word);
        if (listed.Count > 0)
        {
            return listed;
        }

        return _additions.TryGet(word, out var added) ? [added] : listed;
    }

    /// <summary>
    ///     Tells whether a root keeps its primary stress after a combining form: it has at least
    ///     <see cref="MinStressKeepingRootSyllables"/> syllables, or its primary stress is not on its first syllable.
    /// </summary>
    /// <param name="root">The root's pronunciation.</param>
    /// <returns><see langword="true"/> for <c>mechanical</c>, <c>electric</c>; <see langword="false"/> for <c>mass</c>, <c>weapon</c>.</returns>
    private static bool KeepsItsStress(Pronunciation root)
    {
        var syllables = 0;
        var firstIsPrimary = false;
        foreach (var phone in root.Phones)
        {
            if (!phone.IsVowel)
            {
                continue;
            }

            if (syllables == 0)
            {
                firstIsPrimary = phone.Stress == 1;
            }

            syllables++;
        }

        return syllables >= MinStressKeepingRootSyllables || (syllables > 1 && !firstIsPrimary);
    }

    /// <summary>
    ///     Pronounces a word written in a British spelling as the dictionary's American spelling of it.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     The dictionary is American, so a British spelling it lacks (<i>manoeuvring</i>, <i>analyse</i>, <i>civilisation</i>,
    ///     <i>labours</i>, <i>quarrelling</i>) would go to the letter-to-sound model, which reads the unfamiliar letters
    ///     literally (<i>manoeuvring</i> as <c>M AE1 N OW0 UW2 V R IH0 NG</c>). The two spellings of these words sound the
    ///     same, so the word is respelled by the systematic correspondences (<c>oeu</c> to <c>eu</c>, <c>ae</c> and <c>oe</c>
    ///     to <c>e</c> in the classical words, <c>-our</c> to <c>-or</c>, <c>-tre</c>, <c>-bre</c> and <c>-vre</c> to
    ///     <c>-ter</c>, <c>-ber</c> and <c>-ver</c>, <c>-ise</c> and <c>-yse</c> to <c>-ize</c> and <c>-yze</c>, the doubled
    ///     <c>l</c> of <i>travelled</i>, <c>-ence</c> to <c>-ense</c> after <c>f</c> or <c>c</c>, <c>-ogue</c> to
    ///     <c>-og</c>, <c>-amme</c> to <c>-am</c>), alone and up to three together, and the first respelling that is a
    ///     dictionary word is taken.
    ///     </para>
    ///     <para>
    ///     A respelling is accepted only when it is itself a dictionary word, so a word that merely contains the letters
    ///     is never changed into a non-word. The rules are measured in <c>docs/evaluation/phonemes-en/renderers.md</c>:
    ///     on the lower-case words of the repository's text corpora that the dictionary lacks they rewrite 23 words, 22 of
    ///     them right; the wrong rewrites on dictionary words are names (<i>Kraemer</i>, <i>Oehler</i>), which is why the
    ///     caller does not apply them to a capitalized word.
    ///     </para>
    /// </remarks>
    /// <param name="word">The normalized word (lower case).</param>
    /// <returns>The pronunciation of the American spelling, or <see langword="null"/> when no respelling is a dictionary word.</returns>
    private Pronunciation? TryAmericanSpelling(string word)
    {
        // The rules that change this word, in table order
        var applicable = BritishSpellingRules.Where(rule => rule.Pattern.IsMatch(word)).ToList();

        // Fewer changes first: every single rule, then every pair, then every triple, in table order
        for (var size = 1; size <= Math.Min(MaxSpellingRules, applicable.Count); size++)
        {
            foreach (var combination in Combinations(applicable.Count, size))
            {
                var respelled = word;
                foreach (var index in combination)
                {
                    respelled = applicable[index].Pattern.Replace(respelled, applicable[index].Replacement);
                }

                var listed = respelled == word ? [] : ListedOrCorrected(respelled);
                if (listed.Count > 0)
                {
                    return Morphology.OrderVariants(respelled, listed, _lexicon)[0];
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     Enumerates the combinations of a size from the indexes 0 to <paramref name="count"/> - 1, in lexicographic order.
    /// </summary>
    /// <param name="count">The number of items.</param>
    /// <param name="size">The size of each combination, at most <paramref name="count"/>.</param>
    /// <returns>The combinations, each an ascending array of indexes.</returns>
    private static IEnumerable<int[]> Combinations(int count, int size)
    {
        var indexes = Enumerable.Range(0, size).ToArray();
        while (true)
        {
            yield return (int[])indexes.Clone();

            // Advance the rightmost index that can still move, then reset the ones after it
            var position = size - 1;
            while (position >= 0 && indexes[position] == count - size + position)
            {
                position--;
            }

            if (position < 0)
            {
                yield break;
            }

            indexes[position]++;
            for (var next = position + 1; next < size; next++)
            {
                indexes[next] = indexes[next - 1] + 1;
            }
        }
    }

    /// <summary>
    ///     Pronounces a capitalized word in <c>-mouth</c> that the dictionary lacks as an English place name.
    /// </summary>
    /// <remarks>
    ///     The <c>-mouth</c> of an English place name is reduced: the dictionary lists every such place name it has with
    ///     <c>M AH0 TH</c> (<i>Dartmouth</i>, <i>Falmouth</i>, <i>Monmouth</i>, <i>Plymouth</i>, <i>Portsmouth</i>,
    ///     <i>Weymouth</i>) and its only common nouns in <c>-mouth</c> with the full vowel (<i>cottonmouth</i>,
    ///     <i>frogmouth</i>). The letter-to-sound model gives an unknown one the full diphthong (<i>Rhinemouth</i> as
    ///     <c>R AY1 N M AW2 TH</c>), which the voice reads as two words, <i>Rhine</i> and <i>mouth</i>, lengthened and
    ///     with a pause between them. The first element is pronounced as a word of its own (dictionary, morphology or
    ///     letter-to-sound) and keeps its stress.
    /// </remarks>
    /// <param name="word">The normalized word (lower case).</param>
    /// <returns>The pronunciation, or <see langword="null"/> when the word does not end in <c>mouth</c> after at least two letters.</returns>
    private Pronunciation? TryPlaceNameInMouth(string word)
    {
        const string suffix = "mouth";
        if (word.Length < suffix.Length + MinPlaceNameStem || !word.EndsWith(suffix, StringComparison.Ordinal))
        {
            return null;
        }

        var stem = PronounceSimple(word[..^suffix.Length], null, capitalized: false).Pronunciation;
        return stem.Count == 0 ? null : stem.Append(ReducedMouth.Phones);
    }
    /// <summary>
    ///     Pronounces a hyphenated compound.
    /// </summary>
    /// <param name="word">The normalized word with at least one hyphen.</param>
    /// <param name="capitalized">Whether the word was written with a capital letter; it applies to the first part only.</param>
    /// <param name="accentedFirst">Whether the word was written with the accented <c>à</c> as its first letter (a French preposition, not the letter <c>A</c>).</param>
    /// <param name="frenchPhrase">Whether the word was written as a French <c>X-à-Y</c> phrase (see <see cref="IsFrenchPhrase"/>), which is stressed on its last element.</param>
    /// <returns>The pronounced word.</returns>
    private PronouncedWord PronounceCompound(string word, bool capitalized, bool accentedFirst = false, bool frenchPhrase = false)
    {
        var parts = word.Split('-', StringSplitOptions.RemoveEmptyEntries);

        // A compound the dictionary lists closed is used as listed only when a part is not a word of its own (wi-fi:
        // wifi); when every part is a word the sounds are those of the parts (re-sign is not resign), and the closed
        // spelling is consulted only for its stress pattern
        var joined = word.Replace("-", string.Empty, StringComparison.Ordinal);
        var listed = ListedOrCorrected(joined);
        if (listed.Count > 0 && !parts.All(_lexicon.Contains))
        {
            return new PronouncedWord(listed[0], PronunciationSource.Lexicon);
        }

        // Part by part; the small function words inside a compound (mother-in-law, state-of-the-art) are unstressed, and a
        // productive prefix (re-enter, non-fiction) has the sound and the weak stress of a prefix, not of the word of the same spelling
        var result = Pronunciation.Empty;
        var source = PronunciationSource.Lexicon;
        var starts = new List<int>();
        var plainWords = parts.Length > 1;
        Pronunciation? stressedPrefix = null;
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            var prefixForm = i == 0 && parts.Length > 1 && CompoundPrefixForms.TryGetValue(part, out var form0) ? form0 : null;

            // The curated prefixes of HyphenFullVowelPrefixes (pre-printed, re-firing) keep their full vowel with a secondary stress before a consonant, so a voice says the long vowel and not the reduced one
            if (prefixForm is not null && HyphenFullVowelPrefixes.TryGetValue(part, out var fullForm) && !"aeiouy".Contains(parts[1][0], StringComparison.Ordinal))
            {
                prefixForm = fullForm;
                stressedPrefix = HyphenStressedPrefixes[part];
            }
            // A single letter as the first element (A-list, T-shirt) is the letter, spoken by its name, not the dictionary word of
            // that letter (a is the article first); a lower-case a that is the archaic or interjection prefix, and the French à (à-la-carte), keep the article
            if (i == 0 && prefixForm is null && parts.Length > 1 && part.Length == 1 && !accentedFirst && !IsArticlePrefix(parts, capitalized) && LetterNames.TryGet(part[0], out var letterName))
            {
                prefixForm = letterName;
            }

            // A combining form has its own sound as a first element (bio- is not the word bio, B AY2 OW1): secondary before a
            // root that keeps its stress (bio-mechanical), primary before any other (bio-weapon, the root then secondary)
            if (i == 0 && prefixForm is null && parts.Length > 1 && CombiningForms.TryGetValue(part, out var combining))
            {
                prefixForm = KeepsItsStress(PronounceSimple(parts[1], null, capitalized: false).Pronunciation) ? combining : WithPrimaryStress(combining);
            }
            var pronounced = prefixForm is null ? PronounceSimple(part, null, capitalized && i == 0) : new PronouncedWord(prefixForm, PronunciationSource.Lexicon);
            source = (PronunciationSource)Math.Max((int)source, (int)pronounced.Source);

            // An element is a plain word when it is no prefix, combining form, letter or function word and the dictionary or the morphology knows it
            plainWords &= prefixForm is null && part.Length >= MinApartElement && pronounced.Source <= PronunciationSource.Morphology && !UnstressedCompoundParts.Contains(part) && !ShortCompoundWords.Contains(part);
            var phones = pronounced.Pronunciation.Phones;
            if (i > 0 && UnstressedCompoundParts.Contains(part))
            {
                phones = CompoundPartForms.TryGetValue(part, out var form) ? form.Phones : WithoutStress(pronounced.Pronunciation).Phones;
            }

            // Remember where each element after the first starts: a renderer whose voice stresses only the first part can demote the rest, and a sound rule must not look across the joint
            if (i > 0)
            {
                starts.Add(result.Count);
            }

            result = result.Append(phones);
        }

        // A single letter as the first element (e-mail) is spoken by its name with its own stress, so the closed spelling's pattern does not apply
        var closedSpelling = parts[0].Length == 1 ? Array.Empty<Pronunciation>() : listed;
        var stressedPhones = frenchPhrase && starts.Count == 2 ? FrenchPhraseStress(result, starts[1]) : CompoundStress(result, starts, closedSpelling);

        // An unlisted compound of known words that ends in an -ing participle (reality-bending) is two words to a voice that stresses each: keep the stress each element has
        var apart = plainWords && !frenchPhrase && listed.Count == 0 && IsParticiple(parts[^1]) ? result : null;

        // A curated prefix and one word (pre-printed, pre-war) is the stressed prefix and the word, each with its own stress, so a voice that drops a secondary stress before a primary one still says the long vowel of the prefix;
        // a closed spelling the dictionary lists (prewar) gives its own stress pattern to the whole word, which must not reduce the prefix again
        if (apart is null && stressedPrefix is not null && parts.Length == 2 && starts.Count == 1)
        {
            apart = stressedPrefix.Append(result.Phones[starts[0]..]);
            stressedPhones = HyphenFullVowelPrefixes[parts[0]].Append(stressedPhones.Phones[starts[0]..]);
        }

        return new PronouncedWord(stressedPhones, source, starts, apart);
    }

    /// <summary>
    ///     Tells whether a word is the <i>-ing</i> participle of a known verb (<c>bending</c>, <c>manipulating</c>, <c>running</c>), not a noun that merely ends in the letters (<c>thing</c>, <c>spring</c>).
    /// </summary>
    /// <param name="word">The normalized word.</param>
    /// <returns><see langword="true"/> when the word has at least <see cref="MinParticipleLength"/> letters, ends in <c>ing</c> and the lexicon has its stem, with the final <c>e</c> restored or a doubled consonant undone.</returns>
    private bool IsParticiple(string word)
    {
        if (word.Length < MinParticipleLength || !word.EndsWith("ing", StringComparison.Ordinal))
        {
            return false;
        }

        var stem = word[..^3];
        return _lexicon.Contains(stem) || _lexicon.Contains(stem + "e") || (stem[^1] == stem[^2] && _lexicon.Contains(stem[..^1]));
    }

    /// <summary>
    ///     Gives the phones of a French <c>X-à-Y</c> phrase (<c>tête-à-tête</c>, <c>vis-à-vis</c>) the stress it has in English:
    ///     the primary stress on the last element and a secondary stress on the first.
    /// </summary>
    /// <remarks>
    ///     French stresses the end of a phrase, and English keeps that for its loan phrases, where the stress of a true English
    ///     compound is on its first element and the voice read <i>tête-à-tête</i> with the stress on the first syllable. The primary stress of the last element is the one it has as
    ///     a word, or its first stressed vowel when it has none; the middle <c>à</c> is unstressed.
    /// </remarks>
    /// <param name="phones">The phones of the three elements.</param>
    /// <param name="lastStart">The index of the first phone of the last element.</param>
    /// <returns>The phones with a primary stress in the last element only, the first element's primary stress secondary.</returns>
    private static Pronunciation FrenchPhraseStress(Pronunciation phones, int lastStart)
    {
        var stressed = phones.Phones.ToArray();

        // Every primary stress before the last element is secondary
        for (var i = 0; i < lastStart; i++)
        {
            if (stressed[i].Stress == 1)
            {
                stressed[i] = stressed[i].WithStress(2);
            }
        }

        // The last element has one primary stress: its own, else its first secondary one, else its first vowel
        var primary = -1;
        var secondary = -1;
        var vowel = -1;
        for (var i = lastStart; i < stressed.Length; i++)
        {
            if (!stressed[i].IsVowel)
            {
                continue;
            }

            if (stressed[i].Stress == 1 && primary < 0)
            {
                primary = i;
            }
            else if (stressed[i].Stress == 1)
            {
                stressed[i] = stressed[i].WithStress(2);
            }

            secondary = stressed[i].Stress == 2 && secondary < 0 ? i : secondary;
            vowel = vowel < 0 ? i : vowel;
        }

        var tonic = primary;
        if (tonic < 0)
        {
            tonic = secondary >= 0 ? secondary : vowel;
        }

        if (tonic >= 0)
        {
            stressed[tonic] = stressed[tonic].WithStress(1);
        }

        return new Pronunciation(stressed);
    }

    /// <summary>
    ///     Tells whether the <c>a</c> that begins a hyphenated word is the article or the prefix <c>a-</c> and not the letter <c>A</c>.
    /// </summary>
    /// <remarks>
    ///     The letter is the default, as in <c>A-list</c>, <c>A-frame</c>, <c>A-OK</c> and a lower-case <c>a-list</c> (a closed
    ///     spelling in the dictionary is no evidence: it lists <i>aline</i> as <c>AH0 L AY1 N</c>, which is not <c>A-line</c>). The
    ///     exceptions are two closed classes: the archaic prefix of a lower-case <i>-ing</i> form (<c>a-hunting</c>, <c>a-going</c>)
    ///     and the interjection <c>a-ha</c>.
    /// </remarks>
    /// <param name="parts">The parts of the compound.</param>
    /// <param name="capitalized">Whether the word was written with a capital first letter.</param>
    /// <returns><see langword="true"/> when the first element keeps the sound of the article.</returns>
    private static bool IsArticlePrefix(string[] parts, bool capitalized)
    {
        if (parts[0] != "a" || parts.Length != 2)
        {
            return false;
        }

        // The interjection a-ha, whatever the case
        if (parts[1] == "ha")
        {
            return true;
        }

        // The archaic prefix before an -ing form (a-hunting, a-fishing)
        return !capitalized && parts[1].Length > MinArchaicStemLength && parts[1].EndsWith("ing", StringComparison.Ordinal);
    }

    /// <summary>
    ///     Gives the phones of a compound pronounced part by part the stress of one word.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     Pronounced part by part, every part of <c>battle-field</c> keeps a primary stress, and a voice then reads the
    ///     compound as two stressed words with a break between them. When the dictionary lists the closed spelling with
    ///     exactly the same sounds (<c>battlefield</c>, <c>cooperate</c>, <c>nonfiction</c>) its stress pattern is the
    ///     pattern of the word, wherever its primary stress falls (<c>K OW0 AA1 P ER0 EY2 T</c> has it on the root). The
    ///     closed spelling of a word that merely sounds different (<c>resign</c> is not <c>re-sign</c>) is not used.
    ///     </para>
    ///     <para>
    ///     Otherwise the stress is that of the parts with one primary stress: the first one stays and a later one becomes
    ///     a secondary stress, which is the pattern of a true compound (one main stress on its first element:
    ///     <c>B AE1 T AH0 L F IY2 L D</c>). A productive prefix has been given its own weak stress before, so the root of
    ///     <c>re-enter</c> or <c>non-fiction</c> keeps the primary stress it has as a word, and the prefix has none.
    ///     </para>
    /// </remarks>
    /// <param name="phones">The phones of all parts.</param>
    /// <param name="starts">The index of the first phone of each element after the first.</param>
    /// <param name="closed">The dictionary's variants of the closed spelling; may be empty.</param>
    /// <returns>The phones with the compound's stress.</returns>
    private static Pronunciation CompoundStress(Pronunciation phones, IReadOnlyList<int> starts, IReadOnlyList<Pronunciation> closed)
    {
        var stressed = phones.Phones.ToArray();
        var secondPartStart = starts.Count > 0 ? starts[0] : int.MaxValue;

        // The closed spelling's stress pattern, when it has the sounds of the parts
        foreach (var variant in closed)
        {
            if (variant.Count == stressed.Length && SameSounds(variant.Phones, stressed))
            {
                stressed = variant.Phones.ToArray();
                break;
            }
        }

        // One primary stress: the first; any later one is a secondary stress
        var seenPrimary = false;
        for (var i = 0; i < stressed.Length; i++)
        {
            if (stressed[i].Stress != 1)
            {
                continue;
            }

            if (seenPrimary && i >= secondPartStart)
            {
                stressed[i] = stressed[i].WithStress(2);
            }

            seenPrimary = true;
        }

        return new Pronunciation(stressed);
    }

    /// <summary>
    ///     Tests whether two phone sequences have the same sounds, whatever their stress.
    /// </summary>
    /// <param name="first">The first sequence.</param>
    /// <param name="second">The second sequence, of the same length.</param>
    /// <returns><see langword="true"/> when every pair of phones has the same base symbol.</returns>
    private static bool SameSounds(ReadOnlySpan<Phone> first, Phone[] second)
    {
        for (var i = 0; i < second.Length; i++)
        {
            if (first[i].BaseSymbol != second[i].BaseSymbol)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Builds one British-spelling pattern.
    /// </summary>
    /// <param name="pattern">The regular expression on the lower-case word.</param>
    /// <returns>The compiled pattern, culture-invariant and bounded in time.</returns>
    private static Regex SpellingRule(string pattern) => new(pattern, RegexOptions.CultureInvariant, SpellingRuleTimeout);
    /// <summary>
    ///     Removes every stress from a pronunciation.
    /// </summary>
    /// <param name="pronunciation">The pronunciation.</param>
    /// <returns>The pronunciation with all vowels unstressed.</returns>
    private static Pronunciation WithoutStress(Pronunciation pronunciation)
    {
        var phones = pronunciation.Phones.ToArray();
        for (var i = 0; i < phones.Length; i++)
        {
            if (phones[i].IsVowel)
            {
                phones[i] = phones[i].WithStress(0);
            }
        }

        return new Pronunciation(phones);
    }

    /// <summary>
    ///     The Latin letters that have no decomposition into a base letter and a mark, with their conventional transliteration
    ///     (<c>æ</c> as <c>ae</c>, <c>œ</c> as <c>oe</c>, <c>ø</c> as <c>o</c>, <c>ł</c> as <c>l</c>, <c>đ</c> and <c>ð</c> as <c>d</c>,
    ///     <c>þ</c> as <c>th</c>, dotless <c>ı</c> as <c>i</c>, <c>ħ</c> as <c>h</c>, <c>ŧ</c> as <c>t</c>, <c>ŋ</c> as <c>ng</c>, <c>ß</c> as <c>ss</c>),
    ///     keyed by the lower-case letter; the upper-case letter folds to the same text.
    /// </summary>
    private static readonly Dictionary<char, string> LatinLetterFolds = new()
    {
        ['\u00E6'] = "ae",
        ['\u0153'] = "oe",
        ['\u00F8'] = "o",
        ['\u0142'] = "l",
        ['\u0111'] = "d",
        ['\u00F0'] = "d",
        ['\u00FE'] = "th",
        ['\u0131'] = "i",
        ['\u0127'] = "h",
        ['\u0167'] = "t",
        ['\u014B'] = "ng",
        ['\u00DF'] = "ss",
    };

    /// <summary>
    ///     Lower-cases a word, straightens its apostrophes and folds it to the Latin alphabet: the diacritics are removed, a
    ///     typographic ligature is spelled out and a letter without a decomposition is transliterated.
    /// </summary>
    /// <remarks>
    ///     The compatibility decomposition spells out the presentation ligatures (<c>ﬁ</c> as <c>fi</c>, <c>ﬂ</c> as <c>fl</c>,
    ///     <c>ﬃ</c>, <c>ſ</c> as <c>s</c>, <c>ĳ</c> as <c>ij</c>) and separates a diacritic from its letter; the letters that no
    ///     decomposition reaches (<c>æ</c>, <c>œ</c>, <c>ø</c>, <c>ł</c>, <c>đ</c>, <c>ð</c>, <c>þ</c> ...) are in
    ///     <see cref="LatinLetterFolds"/>. A word that the tokenizer accepts as Latin letters is therefore never refused here for
    ///     a letter of these blocks (<c>manœuvring</c> was silently dropped from the speech before): it is folded and pronounced like
    ///     any other word. A letter outside the Latin alphabet (Greek, Cyrillic) still makes the word unsupported, which the
    ///     phonemizer reports.
    /// </remarks>
    /// <param name="word">The word.</param>
    /// <returns>The word in <c>a</c> to <c>z</c>, apostrophes and hyphens, or <see langword="null"/> when it contains anything else after folding.</returns>
    private static string? Normalize(string word)
    {
        var folded = new StringBuilder(word.Length);
        foreach (var c in word.Normalize(NormalizationForm.FormKD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (WordTokenizer.IsApostrophe(c))
            {
                folded.Append('\'');
            }
            else if (c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '-')
            {
                folded.Append(char.ToLowerInvariant(c));
            }
            else if (LatinLetterFolds.TryGetValue(char.ToLowerInvariant(c), out var replacement))
            {
                folded.Append(replacement);
            }
            else
            {
                return null;
            }
        }

        return folded.ToString();
    }
}
