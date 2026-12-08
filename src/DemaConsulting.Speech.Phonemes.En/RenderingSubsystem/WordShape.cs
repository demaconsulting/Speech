using DemaConsulting.Speech.Phonemes.En.LexiconSubsystem;

namespace DemaConsulting.Speech.Phonemes.En.RenderingSubsystem;

/// <summary>
///     Questions about the shape of a word's phones that the phonetic rules of both renderers ask: where the stress
///     is, what stands next to a phone, where a <c>t</c> is flapped, and whether the word is one of the numbers thirteen
///     to nineteen.
/// </summary>
/// <remarks>The class is stateless and thread-safe.</remarks>
internal static class WordShape
{
    /// <summary>The base symbols of the stems of the numbers thirteen to nineteen (before <c>T IY N</c>); a closed set, the names of the numbers.</summary>
    private static readonly string[][] TeenStems =
    [
        ["TH", "ER"], ["F", "AO", "R"], ["F", "IH", "F"], ["S", "IH", "K", "S"], ["S", "EH", "V", "AH", "N"], ["EY"], ["N", "AY", "N"],
    ];

    /// <summary>
    ///     Gets the ordinal (among the vowels) of the first primary-stressed vowel.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <returns>The ordinal, or <c>-1</c> when no vowel has primary stress.</returns>
    public static int TonicOrdinal(ReadOnlySpan<Phone> phones)
    {
        var ordinal = -1;
        foreach (var phone in phones)
        {
            if (!phone.IsVowel)
            {
                continue;
            }

            ordinal++;
            if (phone.Stress == 1)
            {
                return ordinal;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Tests whether a word is one of the numbers thirteen to nineteen in one of its forms: the stem of the number name
    ///     followed by <c>t</c>, a stressed <c>IY</c> and <c>n</c>, and then the end of the word (the cardinal), <c>th</c> (the
    ///     ordinal), <c>z</c> (the plural and the possessive) or <c>th s</c> (the plural of the ordinal).
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <param name="teenVowelIndex">The index of the <c>IY</c> of <i>-teen</i>, or <c>-1</c> when the word is not such a number.</param>
    /// <returns>
    ///     <see langword="true"/> for one of the seven numbers in one of these forms; other words that contain <c>T IY N</c>
    ///     (<i>routine</i>, <i>canteen</i>, <i>fifteener</i>, <i>fifteenfold</i>, <i>fortino</i>) are not.
    /// </returns>
    /// <remarks>
    ///     The set of seven stems is closed because it is inherent in the names of the numbers: the sounds before
    ///     <i>-teen</i> of <i>thirteen</i>, <i>fourteen</i>, <i>fifteen</i>, <i>sixteen</i>, <i>seventeen</i>, <i>eighteen</i> and
    ///     <i>nineteen</i>. The stress digit of the
    ///     stem's vowel is not compared (the dictionary lists several: <c>EY0</c> and <c>EY1</c> of <i>eighteen</i>,
    ///     <c>IH0</c> of <i>fifteen</i>), and the <c>IY</c> may carry the stress digit 1 or 2 (<i>seventeens</i> and
    ///     <i>thirteen's</i> have <c>IY2</c>). A hyphenated compound (<i>fifteen-year-old</i>) is one item whose phones end in
    ///     another element, so it is not detected.
    /// </remarks>
    public static bool IsTeenNumber(ReadOnlySpan<Phone> phones, out int teenVowelIndex)
    {
        teenVowelIndex = -1;
        foreach (var stem in TeenStems)
        {
            var length = stem.Length;
            if (SymbolAt(phones, length) != "T"
                || SymbolAt(phones, length + 1) != "IY" || phones[length + 1].Stress < 1
                || SymbolAt(phones, length + 2) != "N"
                || !StemMatches(phones, stem)
                || !IsTeenNumberEnding(phones, length + 3))
            {
                continue;
            }

            teenVowelIndex = length + 1;
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Tests whether the phones from an index on are the end of a teen number: nothing, <c>th</c>, <c>z</c> or <c>th s</c>.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <param name="start">The index after the <c>n</c> of <i>-teen</i>.</param>
    /// <returns><see langword="true"/> for one of these endings.</returns>
    private static bool IsTeenNumberEnding(ReadOnlySpan<Phone> phones, int start) =>
        (phones.Length - start) switch
        {
            0 => true,
            1 => SymbolAt(phones, start) is "TH" or "Z",
            2 => SymbolAt(phones, start) == "TH" && SymbolAt(phones, start + 1) == "S",
            _ => false,
        };

    /// <summary>
    ///     Tests whether the leading phones of a word are a stem, ignoring stress digits.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <param name="stem">The base symbols of the stem.</param>
    /// <returns><see langword="true"/> when the first phones have exactly these base symbols.</returns>
    private static bool StemMatches(ReadOnlySpan<Phone> phones, string[] stem)
    {
        for (var i = 0; i < stem.Length; i++)
        {
            if (SymbolAt(phones, i) != stem[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Counts the vowels of a word.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <returns>The number of vowel phones.</returns>
    public static int CountVowels(ReadOnlySpan<Phone> phones)
    {
        var count = 0;
        foreach (var phone in phones)
        {
            count += phone.IsVowel ? 1 : 0;
        }

        return count;
    }

    /// <summary>
    ///     Gets the base symbol of the phone at an index.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <param name="index">The index; outside the word it is the empty string.</param>
    /// <returns>The symbol without stress digit.</returns>
    public static string SymbolAt(ReadOnlySpan<Phone> phones, int index) =>
        index >= 0 && index < phones.Length ? phones[index].BaseSymbol : string.Empty;

    /// <summary>
    ///     Tests whether the phone at an index is a vowel.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <param name="index">The index.</param>
    /// <returns><see langword="true"/> when the index is inside the word and the phone is a vowel.</returns>
    public static bool IsVowelAt(ReadOnlySpan<Phone> phones, int index) =>
        index >= 0 && index < phones.Length && phones[index].IsVowel;

    /// <summary>
    ///     Tests whether a <c>t</c> is flapped: between a vowel (or the <c>r</c> after it) and a <em>reduced</em> unstressed
    ///     vowel, as in <i>city</i>, <i>water</i>, <i>quality</i> and <i>party</i>. A <c>t</c> before an unstressed <c>ah</c> or
    ///     <c>ih</c> and an <c>n</c> (the syllabic <c>n</c> of <i>tightening</i>, <i>button</i>, <i>written</i>) is not flapped: both
    ///     reference engines write a plain <c>t</c> (or a glottal stop), never a flap. Nor is a <c>t</c> before an
    ///     unstressed vowel that is not reduced (<c>aa</c>, <c>ae</c>, <c>ao</c>, <c>aw</c>, <c>ay</c>, <c>eh</c>, <c>oy</c>,
    ///     <c>uh</c>): the dictionary writes the secondary stress of such a syllable as unstressed
    ///     (<i>orangutan</i> is <c>AO0 R AE1 NG AH0 T AE0 N</c>, <i>cortex</i>, <i>vortex</i>, <i>portent</i>, <i>futon</i>), and a
    ///     full vowel keeps its plain <c>t</c> in both reference engines, where a flap makes <i>orangutan</i> sound as if
    ///     it had a <c>d</c>.
    /// </summary>
    /// <param name="phones">The phones of the word.</param>
    /// <param name="index">The index of the consonant.</param>
    /// <returns><see langword="true"/> when the consonant is a flapped <c>t</c>.</returns>
    public static bool IsFlap(ReadOnlySpan<Phone> phones, int index)
    {
        if (SymbolAt(phones, index) != "T" || index == 0 || index + 1 >= phones.Length)
        {
            return false;
        }

        var next = phones[index + 1];

        // A secondary stress on the final -y is not realized (see EspeakWordRules), so the t before it is flapped as before an unstressed vowel (ability, identity)
        var finalY = next.Stress == 2 && next.BaseSymbol == "IY" && index + 2 == phones.Length;
        if (!next.IsVowel || (next.Stress != 0 && !finalY))
        {
            return false;
        }

        // An unstressed vowel that is a full vowel in the dictionary (a secondary stress written as unstressed) keeps the plain t (orangutan, cortex, futon)
        if (next.Stress == 0 && next.BaseSymbol is "AA" or "AE" or "AO" or "AW" or "AY" or "EH" or "OY" or "UH")
        {
            return false;
        }

        // A syllabic n (T AH0 N, T IH0 N) keeps the plain t: a flap and a schwa before the n is heard as an extra syllable (tighter plus a suffix)
        if (next.Stress == 0 && next.BaseSymbol is "AH" or "IH" && SymbolAt(phones, index + 2) == "N")
        {
            return false;
        }

        var before = index - 1;
        if (SymbolAt(phones, before) == "R" && before >= 1)
        {
            before--;
        }

        return IsVowelAt(phones, before);
    }

    /// <summary>
    ///     Tests whether the vowel at an index is the vowel of a closing inflection: <c>-ed</c> after <c>t</c> or <c>d</c>,
    ///     <c>-es</c> after a sibilant.
    /// </summary>
    /// <param name="phones">The phones.</param>
    /// <param name="index">The index of the vowel.</param>
    /// <returns><see langword="true"/> when the word ends with this vowel and <c>d</c> or <c>z</c> in that environment.</returns>
    public static bool IsInflectionEnding(ReadOnlySpan<Phone> phones, int index)
    {
        if (index + 2 != phones.Length || index == 0)
        {
            return false;
        }

        var before = phones[index - 1].BaseSymbol;
        return phones[index + 1].BaseSymbol switch
        {
            "D" => before is "T" or "D",
            "Z" => before is "S" or "Z" or "SH" or "ZH" or "CH" or "JH",
            _ => false,
        };
    }
}
