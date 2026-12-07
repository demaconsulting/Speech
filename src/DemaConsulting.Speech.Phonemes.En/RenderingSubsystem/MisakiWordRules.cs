using System.Text;
using DemaConsulting.Speech.Phonemes.En.LexiconSubsystem;
using static DemaConsulting.Speech.Phonemes.En.RenderingSubsystem.WordShape;

namespace DemaConsulting.Speech.Phonemes.En.RenderingSubsystem;

/// <summary>
///     The phonetic rules that turn the ARPAbet phones of one word into the misaki-style symbols of Kokoro.
/// </summary>
/// <remarks>
///     <para>
///     The basic mapping is the textbook correspondence between ARPAbet and the IPA of General American English, with
///     Kokoro's single-letter diphthongs (<c>A I O W Y</c>) and affricates (<c>ʧ ʤ</c>) and its <c>ɜɹ</c>/<c>əɹ</c> for
///     <c>ER</c>. The rules on top of it are the ones the model's training text shows: a flap for an unstressed
///     <c>t</c> between vowels, the lax <c>ᵻ</c> of the endings <c>-ed</c> and <c>-es</c>, the superscript schwa
///     <c>ᵊ</c> of a syllabic <c>l</c> or <c>n</c>, a plain schwa for a reduced <c>i</c> in a prefix, and the dropping
///     of a secondary stress right before the primary one. Every rule is a statement about phone classes and
///     positions, not about particular words.
///     </para>
///     <para>
///     The one rule about particular words is the closed set of the numbers thirteen to nineteen (the names of the
///     numbers; see <see cref="WordShape.IsTeenNumber"/>): the cardinal, the ordinal, the plural and the possessive
///     write the first vowel full with a secondary stress and the vowel of <i>-teen</i> with the primary stress
///     (<c>fˌɪftˈin</c>, <c>nˌIntˈinθ</c>), as the reference lexicon of misaki does in 14 of 14 entries (measured
///     locally, not committed). Without it the dictionary's unstressed <c>IH0</c> of <i>fifteen</i> and <i>sixteen</i> is
///     reduced to a schwa (heard as "fufteen") and the two primary stresses of <i>fourteen</i> and <i>nineteen</i> are
///     both written. The <c>ˌ</c> right before the <c>ˈ</c> is deliberate here. A compound (<i>fifteen-year-old</i>) and
///     the attributive stress shift are not covered.
///     </para>
///     <para>The class is stateless and thread-safe.</para>
/// </remarks>
internal static class MisakiWordRules
{
    /// <summary>The primary stress mark.</summary>
    private const string Primary = "ˈ";

    /// <summary>The secondary stress mark.</summary>
    private const string Secondary = "ˌ";

    /// <summary>
    ///     Renders the phones of a word.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <param name="demotePrimary">Whether the primary stress is rendered as a secondary stress (a prominent function word).</param>
    /// <returns>The symbols with stress marks.</returns>
    public static string Render(ReadOnlySpan<Phone> phones, bool demotePrimary = false)
    {
        var tonic = TonicOrdinal(phones);
        var vowelCount = CountVowels(phones);
        var teen = IsTeenNumber(phones, out var teenVowel);
        var builder = new StringBuilder(phones.Length * 2);
        var ordinal = -1;
        for (var i = 0; i < phones.Length; i++)
        {
            var phone = phones[i];
            if (!phone.IsVowel)
            {
                builder.Append(IsFlap(phones, i) ? "ɾ" : Consonant(phone.BaseSymbol));
                continue;
            }

            ordinal++;
            var last = ordinal == vowelCount - 1;
            var stress = phone.Stress;
            string mark;
            if (teen && ordinal == 0)
            {
                // The first vowel of one of the numbers thirteen to nineteen is full and carries a secondary stress, whatever the dictionary writes
                mark = Secondary;
                stress = Math.Max(stress, 2);
            }
            else if (teen && i == teenVowel)
            {
                mark = Primary;
            }
            else
            {
                mark = StressMark(phone, ordinal, tonic, last, demotePrimary);
            }

            builder.Append(mark);
            builder.Append(Nucleus(phones, i, ordinal, tonic, stress));
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Gets the stress mark of a vowel.
    /// </summary>
    /// <param name="phone">The vowel.</param>
    /// <param name="ordinal">The ordinal of the vowel among the vowels of the word.</param>
    /// <param name="tonic">The ordinal of the primary-stressed vowel, or <c>-1</c>.</param>
    /// <param name="last">Whether this is the last vowel.</param>
    /// <param name="demotePrimary">Whether a primary stress is rendered as a secondary stress.</param>
    /// <returns>The mark, or an empty string.</returns>
    private static string StressMark(Phone phone, int ordinal, int tonic, bool last, bool demotePrimary)
    {
        switch (phone.Stress)
        {
            case 1:
                return demotePrimary ? Secondary : Primary;
            case 2:
                // Right before the primary stress, and on a final -y, a secondary stress is not realized
                return (tonic == ordinal + 1) || (last && phone.BaseSymbol == "IY") ? string.Empty : Secondary;
            default:
                return string.Empty;
        }
    }

    /// <summary>
    ///     Gets the symbols of a consonant.
    /// </summary>
    /// <param name="symbol">The ARPAbet consonant.</param>
    /// <returns>The symbols.</returns>
    private static string Consonant(string symbol) => symbol switch
    {
        "B" => "b",
        "CH" => "ʧ",
        "D" => "d",
        "DH" => "ð",
        "F" => "f",
        "G" => "ɡ",
        "HH" => "h",
        "JH" => "ʤ",
        "K" => "k",
        "L" => "l",
        "M" => "m",
        "N" => "n",
        "NG" => "ŋ",
        "P" => "p",
        "R" => "ɹ",
        "S" => "s",
        "SH" => "ʃ",
        "T" => "t",
        "TH" => "θ",
        "V" => "v",
        "W" => "w",
        "Y" => "j",
        "Z" => "z",
        _ => "ʒ",
    };

    /// <summary>
    ///     Gets the symbols of a vowel in its context.
    /// </summary>
    /// <param name="phones">The phones of the word.</param>
    /// <param name="index">The index of the vowel.</param>
    /// <param name="ordinal">The ordinal of the vowel among the vowels of the word.</param>
    /// <param name="tonic">The ordinal of the primary-stressed vowel, or <c>-1</c>.</param>
    /// <param name="stress">The stress digit to render the vowel with (the dictionary's, except for the first vowel of the numbers thirteen to nineteen).</param>
    /// <returns>The symbols of the vowel.</returns>
    private static string Nucleus(ReadOnlySpan<Phone> phones, int index, int ordinal, int tonic, int stress)
    {
        return phones[index].BaseSymbol switch
        {
            "AA" => "ɑ",
            "AE" => "æ",
            "AH" => stress > 0 ? "ʌ" : UnstressedAh(phones, index),
            "AO" => "ɔ",
            "AW" => "W",
            "AY" => "I",
            "EH" => "ɛ",
            "ER" => stress > 0 ? "ɜɹ" : "əɹ",
            "EY" => "A",
            "IH" => stress > 0 ? "ɪ" : UnstressedIh(phones, index),
            "IY" => IyBeforeStress(phones, index, ordinal, tonic, stress) ? "ə" : "i",
            "OW" => "O",
            "OY" => "Y",
            "UH" => "ʊ",
            _ => "u",
        };
    }

    /// <summary>
    ///     Tests whether an unstressed <c>IY</c> stands in a prefix before the stress (<i>re-</i>, <i>de-</i>, <i>be-</i>), where it is a
    ///     schwa: as the first vowel of the word, or as the vowel of a <i>re-</i>, <i>de-</i> or <i>be-</i> syllable (the onset
    ///     <c>R</c>, <c>D</c> or <c>B</c>) that follows another prefix (<i>unrestricted</i>, <i>predetermined</i>, <i>unbeknownst</i>,
    ///     <i>comprehend</i>). It is not a schwa before another vowel (the hiatus of <i>create</i>, <i>react</i>,
    ///     <i>physiology</i>, <i>reanimating</i>), nor in the <i>pre-</i> that starts a word (<i>preheat</i>, <i>pretend</i>,
    ///     <i>pre-digestion</i>), nor anywhere else after the first vowel (<i>anymore</i>, <i>antibiotic</i>, <i>semicircular</i>,
    ///     the names): there it keeps its tense <c>i</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     The two exceptions follow the reference lexicon of misaki (measured locally, not committed): an unstressed
    ///     <c>IY</c> directly before a vowel is a tense <c>i</c> in 107 of the 114 words that have one before the stress, and
    ///     the initial <c>P R IY0</c> before a consonant in 51 of 60; before a consonant in <i>re-</i>, <i>de-</i> and
    ///     <i>be-</i> the lexicon is mixed, so those stay a schwa. Widening the second exception to every initial
    ///     <c>IY</c> was measured and rejected (134 words got worse).
    ///     </para>
    ///     <para>
    ///     The position rule is about phone classes, not words. The schwa is the vowel of a prefix, which stands at the start
    ///     of a word, or as <i>re-</i>, <i>de-</i> or <i>be-</i> after another prefix, which the phones show as the onset
    ///     <c>R</c>, <c>D</c> or <c>B</c> (the other prefixes with an <c>IY</c> that comes later in the word, <i>anti-</i>,
    ///     <i>semi-</i>, <i>multi-</i>, have the tense <c>i</c>). Every other unstressed <c>IY</c> after the first vowel is part
    ///     of a stem, a compound or a name (the dictionary writes the <i>y</i> of <i>any-more</i> and the <i>i</i> of <i>anti-</i>
    ///     as <c>IY0</c>), where the tense <c>i</c> is what the voice has.
    ///     The rule narrows the old one and widens nothing: a word that had the tense <c>i</c> still has it. Measured over the
    ///     lexicon's own words (the whole lexicon rendered before and after, see the verification text), the rule changes
    ///     the rendering of the words that had the schwa after the first vowel with another onset, and of no other.
    ///     </para>
    /// </remarks>
    /// <param name="phones">The phones of the word.</param>
    /// <param name="index">The index of the vowel.</param>
    /// <param name="ordinal">The vowel ordinal.</param>
    /// <param name="tonic">The ordinal of the primary-stressed vowel.</param>
    /// <param name="stress">The stress digit.</param>
    /// <returns><see langword="true"/> for a prefix vowel.</returns>
    private static bool IyBeforeStress(ReadOnlySpan<Phone> phones, int index, int ordinal, int tonic, int stress) =>
        stress == 0
        && tonic > ordinal
        && !IsVowelAt(phones, index + 1)
        && !(index == 2 && SymbolAt(phones, 0) == "P" && SymbolAt(phones, 1) == "R")
        && (ordinal == 0 || SymbolAt(phones, index - 1) is "R" or "D" or "B");

    /// <summary>
    ///     Gets the symbols of an unstressed <c>AH</c>.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <param name="index">The index of the vowel.</param>
    /// <returns>The symbols.</returns>
    private static string UnstressedAh(ReadOnlySpan<Phone> phones, int index)
    {
        var next = SymbolAt(phones, index + 1);
        var previous = SymbolAt(phones, index - 1);

        // The ending of a plural or a past tense is the lax i; so is that of -age
        if (IsInflectionEnding(phones, index))
        {
            return "ᵻ";
        }

        if (index + 2 == phones.Length && next == "JH")
        {
            return "ɪ";
        }

        // A syllabic l at the end of a word after a consonant (little, table) or after m (family), or n after t d s z p f (students, season)
        if (next == "L" && index > 0 && ((index + 2 == phones.Length && !IsGlideOrR(phones, index - 1)) || previous == "M"))
        {
            return "ᵊ";
        }

        if (next == "N" && previous is "T" or "D" or "S" or "Z" or "P" or "F" && ClosesWithNasalCluster(phones, index + 1))
        {
            return "ᵊ";
        }

        return "ə";
    }

    /// <summary>
    ///     Tests whether the phone at an index is <c>r</c>, <c>w</c>, <c>y</c> or an <c>r</c>-colored vowel, which keep a plain schwa before <c>l</c>.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <param name="index">The index.</param>
    /// <returns><see langword="true"/> for such a phone.</returns>
    private static bool IsGlideOrR(ReadOnlySpan<Phone> phones, int index) =>
        SymbolAt(phones, index) is "R" or "W" or "Y" or "ER";

    /// <summary>
    ///     Tests whether the <c>n</c> at an index ends the word or is followed by <c>t</c>, <c>s</c>, <c>d</c> or <c>z</c> and then the end of the word.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <param name="nIndex">The index of the <c>n</c>.</param>
    /// <returns><see langword="true"/> when the nasal closes the word, alone or with one more consonant.</returns>
    private static bool ClosesWithNasalCluster(ReadOnlySpan<Phone> phones, int nIndex)
    {
        if (nIndex + 1 == phones.Length)
        {
            return true;
        }

        return nIndex + 2 <= phones.Length && SymbolAt(phones, nIndex + 1) is "T" or "S" or "D" or "Z";
    }

    /// <summary>
    ///     Gets the symbols of an unstressed <c>IH</c>.
    /// </summary>
    /// <remarks>
    ///     An unstressed <c>IH</c> directly before another vowel (the hiatus of <i>beyond</i>, <i>vitiate</i>) is the full
    ///     lax <c>ɪ</c>, not a schwa: a schwa followed by a vowel is heard as the schwa vowel pair of another word
    ///     (<i>beyond</i> read as <i>bond</i>). It is the same statement as for the unstressed <c>IY</c>
    ///     (<see cref="IyBeforeStress"/>); the dictionary writes the hiatus vowel as <c>IY0</c> almost everywhere, so
    ///     only seven words are affected. The lax symbol is the one the rest of the table uses (<i>-ing</i>, <i>-ic</i>) and
    ///     what the Piper renderer writes for the same word.
    /// </remarks>
    /// <param name="phones">The phones.</param>
    /// <param name="index">The index of the vowel.</param>
    /// <returns>The symbols.</returns>
    private static string UnstressedIh(ReadOnlySpan<Phone> phones, int index)
    {
        var next = SymbolAt(phones, index + 1);
        var nextIsFinal = index + 2 == phones.Length;

        // Before another vowel (hiatus) the lax i is kept, and so it is in -ing, -ic, -ive, -age and -ish, and before a velar nasal inside the word
        if (IsVowelAt(phones, index + 1) || next == "NG" || (nextIsFinal && next is "K" or "V" or "JH" or "SH"))
        {
            return "ɪ";
        }

        if (IsInflectionEnding(phones, index))
        {
            return "ᵻ";
        }

        // A word-initial i before a velar or nasal (ex-, en-) stays an i; anywhere else the reduced i is a schwa
        return index == 0 && next is "K" or "G" or "N" ? "ɪ" : "ə";
    }
}
