using System.Diagnostics.CodeAnalysis;

namespace DemaConsulting.Speech.Phonemes.En.LexiconSubsystem;

using StemLookup = Func<string, IReadOnlyList<Pronunciation>>;

/// <summary>
///     Derives the pronunciation of a word that the lexicon does not list from the pronunciation of its stem,
///     and appends contraction clitics to a host pronunciation.
/// </summary>
/// <remarks>
///     <para>
///     <b>Why.</b> A lexicon of 125,000 words still misses most inflected and derived forms (<c>unfollowed</c>,
///     <c>tweeted</c>, <c>zebra's</c>). English spells these regularly and pronounces them regularly, and the
///     sound of the ending depends only on the last phone of the stem (voiceless, voiced, or sibilant), so the
///     stem's lexicon pronunciation plus a fixed ending gives a result that is right for the vast majority of
///     words. The same sound rules also build the pronunciation of a heteronym's inflected forms from the
///     lemma's pronunciation (<see cref="Apply"/>) and attach the contraction clitics
///     (<see cref="AppendClitic"/>) to the previous word's pronunciation.
///     </para>
///     <para>
///     <b>Stem finding.</b> <see cref="TryDerive(string, Func{string, IReadOnlyList{Pronunciation}}, out Derivation?, bool)"/> proposes stem spellings for each ending (<c>makes</c>:
///     <c>make</c> before <c>mak</c>; <c>stopped</c>: <c>stop</c> by undoubling; <c>cried</c>: <c>cry</c>) and
///     takes the first one the lexicon knows, so no spelling rule needs to know the stem in advance. The
///     endings' sounds follow the majority convention of the CMU Pronouncing Dictionary itself (for example
///     <c>IH0 Z</c> rather than <c>AH0 Z</c> after a sibilant, <c>IH0 D</c> after <c>T</c> or <c>D</c>), as
///     measured on the dictionary by the tools project.
///     </para>
///     <para>
///     <b>Derivational endings.</b> Besides the inflections, five endings that do not move the stress of their stem
///     are derived for a word that no table lists: <c>-ness</c>, <c>-less</c>, <c>-ment</c>, <c>-able</c> and
///     the nouns in <c>-ence</c> and <c>-ance</c> of a stem in <c>-ent</c> and <c>-ant</c> (<c>hideousness</c>,
///     <c>endurable</c>, <c>malevolence</c>). Each was measured on the dictionary by the tools project and against the
///     letter-to-sound model on held-out words (see the design text), and an ending that gains too little over the
///     model (<c>-ful</c>, <c>-ible</c>) is not derived. An inflection always wins, and a stem needs three letters.
///     </para>
///     <para>
///     Stateless; thread-safe.
///     </para>
/// </remarks>
internal static class Morphology
{
    /// <summary>The shortest stem the stem finder will accept; single letters are in the lexicon as letter names and would mislead.</summary>
    private const int MinStemLength = 2;

    /// <summary>The shortest stem of a derivational ending (<c>-ness</c>, <c>-less</c>, <c>-ment</c>, <c>-able</c>, <c>-ence</c>, <c>-ance</c>): shorter ones are coincidences of spelling (<c>unless</c>, <c>bless</c>).</summary>
    private const int MinDerivationalStem = 3;

    /// <summary>The most derived pronunciations kept for one word, so stems with many variants cannot multiply without bound.</summary>
    private const int MaxPronunciations = 4;

    /// <summary>The deepest chain of derivations: <c>walkers</c> is <c>walker</c> plus <c>s</c>, and <c>walker</c> is <c>walk</c> plus <c>er</c>.</summary>
    private const int MaxDerivationDepth = 2;

    /// <summary>The endings the stem finder tries, in priority order, for a word without an apostrophe.</summary>
    /// <remarks>
    ///     The inflections come first, so an inflection always wins; the stress-neutral derivational endings (<c>-ness</c>,
    ///     <c>-less</c>, <c>-ment</c>, <c>-able</c>, <c>-ent</c> to <c>-ence</c>, <c>-ant</c> to <c>-ance</c>) follow, and a word of this
    ///     kind that the lexicon lists is never derived by the caller. <c>-ful</c> and <c>-ible</c> were measured and are not
    ///     derived: against the held-out letter-to-sound model they gain too little to justify a rule (see the design text).
    /// </remarks>
    private static readonly SuffixKind[] PlainKinds =
    [
        SuffixKind.PluralS,
        SuffixKind.PastEd,
        SuffixKind.Ing,
        SuffixKind.SuperlativeEst,
        SuffixKind.ComparativeEr,
        SuffixKind.AdverbLy,
        SuffixKind.NounNess,
        SuffixKind.AdjectiveLess,
        SuffixKind.NounMent,
        SuffixKind.AdjectiveAble,
        SuffixKind.NounEnce,
        SuffixKind.NounAnce,
    ];

    /// <summary>The spelling of each contraction ending (without the leading host) in priority order.</summary>
    private static readonly (string Ending, SuffixKind Kind)[] ApostropheEndings =
    [
        ("n't", SuffixKind.ContractionNt),
        ("'s", SuffixKind.PossessiveS),
        ("'d", SuffixKind.ContractionD),
        ("'ll", SuffixKind.ContractionLl),
        ("'ve", SuffixKind.ContractionVe),
        ("'re", SuffixKind.ContractionRe),
        ("'m", SuffixKind.ContractionM),
    ];

    /// <summary>Gets <c>IH0 Z</c>: the syllabic plural ending.</summary>
    private static readonly Phone[] SyllabicZ = [Phone.Create("IH", 0), Phone.Create("Z")];

    /// <summary>Gets <c>IH0 D</c>: the syllabic past ending.</summary>
    private static readonly Phone[] SyllabicD = [Phone.Create("IH", 0), Phone.Create("D")];

    /// <summary>Gets <c>IH0 NG</c>.</summary>
    private static readonly Phone[] IngEnding = [Phone.Create("IH", 0), Phone.Create("NG")];

    /// <summary>Gets <c>ER0</c>.</summary>
    private static readonly Phone[] ErEnding = [Phone.Create("ER", 0)];

    /// <summary>Gets <c>AH0 S T</c>.</summary>
    private static readonly Phone[] EstEnding = [Phone.Create("AH", 0), Phone.Create("S"), Phone.Create("T")];

    /// <summary>Gets <c>N AH0 S</c>: the noun ending <c>-ness</c>.</summary>
    private static readonly Phone[] NessEnding = [Phone.Create("N"), Phone.Create("AH", 0), Phone.Create("S")];

    /// <summary>Gets <c>L AH0 S</c>: the adjective ending <c>-less</c>.</summary>
    private static readonly Phone[] LessEnding = [Phone.Create("L"), Phone.Create("AH", 0), Phone.Create("S")];

    /// <summary>Gets <c>M AH0 N T</c>: the noun ending <c>-ment</c>.</summary>
    private static readonly Phone[] MentEnding = [Phone.Create("M"), Phone.Create("AH", 0), Phone.Create("N"), Phone.Create("T")];

    /// <summary>Gets <c>AH0 B AH0 L</c>: the adjective ending <c>-able</c>.</summary>
    private static readonly Phone[] AbleEnding = [Phone.Create("AH", 0), Phone.Create("B"), Phone.Create("AH", 0), Phone.Create("L")];

    /// <summary>Gets <c>S</c>: the sound that replaces the final <c>T</c> of a stem in <c>-ent</c> or <c>-ant</c> to give <c>-ence</c> or <c>-ance</c>.</summary>
    private static readonly Phone[] SEnding = [Phone.Create("S")];

    /// <summary>Gets <c>G AH0 S T</c>: the superlative ending after a stem that ends in a stressed <c>NG</c> (<c>strong</c>, <c>strongest</c>), where the velar stop is spoken.</summary>
    private static readonly Phone[] GEstEnding = [Phone.Create("G"), Phone.Create("AH", 0), Phone.Create("S"), Phone.Create("T")];

    /// <summary>Gets <c>L IY0</c>.</summary>
    private static readonly Phone[] LyEnding = [Phone.Create("L"), Phone.Create("IY", 0)];

    /// <summary>Gets <c>IY0</c>: the adverb ending after a stem that already ends in <c>L</c> (<c>accidental</c>, <c>accidentally</c>), where the two L sounds merge.</summary>
    private static readonly Phone[] IyEnding = [Phone.Create("IY", 0)];

    /// <summary>Gets <c>AH0 L IY0</c>, the ending of an adverb whose stem ends in <c>y</c> (<c>happy</c>, <c>happily</c>).</summary>
    private static readonly Phone[] IlyEnding = [Phone.Create("AH", 0), Phone.Create("L"), Phone.Create("IY", 0)];

    /// <summary>
    ///     Applies an ending to a stem pronunciation by the sound rule of the ending.
    /// </summary>
    /// <remarks>
    ///     Only the sound is changed. Contractions are applied with <see cref="AppendClitic"/>. The spelling
    ///     changes (<c>y</c> to <c>i</c> in <c>happy</c>, <c>happily</c>; the dropped silent <c>e</c> of <c>endure</c>,
    ///     <c>endurable</c>; the <c>-ent</c> of <c>malevolent</c> that becomes the <c>-ence</c> of <c>malevolence</c>) are handled by <see cref="TryDerive(string, Func{string, IReadOnlyList{Pronunciation}}, out Derivation?, bool)"/>, not here.
    ///     The derivational endings <c>-ness</c>, <c>-less</c>, <c>-ment</c> and <c>-able</c> keep the stress of the
    ///     stem and add an unstressed ending; <c>-ence</c> and <c>-ance</c> replace the final <c>T</c> of the stem by <c>S</c>.
    /// </remarks>
    /// <param name="stem">The stem pronunciation; must not be empty.</param>
    /// <param name="kind">The ending.</param>
    /// <returns>The stem pronunciation followed by the ending's sounds.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="stem"/> is empty, or when <paramref name="kind"/> is <see cref="SuffixKind.NounEnce"/> or <see cref="SuffixKind.NounAnce"/> and the stem does not end in a reduced vowel, <c>N</c> and <c>T</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="kind"/> is a contraction kind.</exception>
    public static Pronunciation Apply(Pronunciation stem, SuffixKind kind)
    {
        ArgumentNullException.ThrowIfNull(stem);
        if (stem.Count == 0)
        {
            throw new ArgumentException("The stem pronunciation must not be empty.", nameof(stem));
        }

        var last = stem[stem.Count - 1];
        return kind switch
        {
            SuffixKind.PluralS or SuffixKind.PossessiveS => AddVoicedSibilant(stem, last),
            SuffixKind.PluralPossessive => stem,
            SuffixKind.PastEd => AddPast(stem, last),
            SuffixKind.Ing => stem.Append(IngEnding),
            SuffixKind.ComparativeEr => stem.Append(ErEnding),
            SuffixKind.SuperlativeEst => stem.Append(EndsInStressedNg(stem) ? GEstEnding : EstEnding),
            SuffixKind.AdverbLy => stem.Append(last == Phone.Create("L") ? IyEnding : LyEnding),
            SuffixKind.NounNess => stem.Append(NessEnding),
            SuffixKind.AdjectiveLess => stem.Append(LessEnding),
            SuffixKind.NounMent => stem.Append(MentEnding),
            SuffixKind.AdjectiveAble => stem.Append(AbleEnding),
            SuffixKind.NounEnce or SuffixKind.NounAnce => TakesNounEnding(stem)
                ? stem.DropLast(1).Append(SEnding)
                : throw new ArgumentException("The stem pronunciation of a word in -ent or -ant must end in a reduced vowel, N and T.", nameof(stem)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Use AppendClitic for contractions."),
        };
    }

    /// <summary>
    ///     Tells whether a stem pronunciation can take <c>-ence</c> or <c>-ance</c>: it ends in a reduced vowel, <c>N</c> and
    ///     <c>T</c> (<c>malevolent</c> is <c>... AH0 N T</c>, <c>malevolence</c> is <c>... AH0 N S</c>).
    /// </summary>
    /// <remarks>
    ///     A stem whose last vowel is stressed (a verb such as <i>present</i>, <c>P R IY0 Z EH1 N T</c> as a verb) is not
    ///     derived, because the dictionary's nouns in <c>-ence</c> and <c>-ance</c> are built on the reduced ending of an
    ///     adjective or a noun in <c>-ent</c> and <c>-ant</c>.
    /// </remarks>
    /// <param name="stem">The stem pronunciation.</param>
    /// <returns><see langword="true"/> when the stem ends in <c>AH0 N T</c> or <c>IH0 N T</c>.</returns>
    private static bool TakesNounEnding(Pronunciation stem) =>
        stem.Count >= 3
        && stem[stem.Count - 1] == Phone.Create("T")
        && stem[stem.Count - 2] == Phone.Create("N")
        && (stem[stem.Count - 3] == Phone.Create("AH", 0) || stem[stem.Count - 3] == Phone.Create("IH", 0));

    /// <summary>
    ///     Puts the comparative that the dictionary lists with its velar stop first among the variants of a spelling.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     The dictionary lists <i>stronger</i> twice, once without the <c>G</c> (<c>S T R AO1 NG ER0</c>) and once with
    ///     it (<c>... NG G ER0</c>); the first is a known defect, because English adjectives that end in <c>ng</c> speak the
    ///     <c>g</c> in the comparative and the superlative (<i>longer</i>, <i>younger</i>, <i>longest</i>, <i>strongest</i> all
    ///     have it), whereas an agentive <c>-er</c> or an <c>-ing</c> form does not (<i>singer</i>, <i>hanger</i>, <i>longing</i>). The
    ///     rule is read from the dictionary itself: a stem that ends in a stressed <c>NG</c> and whose <c>-est</c> form is
    ///     listed with <c>NG G</c> (<i>long</i>, <i>strong</i>, <i>young</i>) is an adjective of that kind, so its <c>-er</c> form with
    ///     <c>NG G ER0</c> comes first; the other <c>-er</c> words (the many agentives such as <i>singer</i>) are not touched. A
    ///     comparative that the dictionary lacks is derived without the stop (<see cref="Apply"/>), because the agentives
    ///     far outnumber the adjectives; a superlative that it lacks is derived with the stop, because the dictionary has it in
    ///     every <c>-est</c> form of a stem that ends in a stressed <c>NG</c>.
    ///     </para>
    ///     <para>
    ///     A spelling with a single variant is returned as it is: a direct dictionary entry always beats a derived form.
    ///     </para>
    /// </remarks>
    /// <param name="word">The lower-case spelling.</param>
    /// <param name="variants">The dictionary's variants of the spelling, in its order.</param>
    /// <param name="lexicon">The lexicon that supplies the stem and its superlative.</param>
    /// <returns>The variants, the velar comparative first when the rule applies; otherwise <paramref name="variants"/> unchanged.</returns>
    public static IReadOnlyList<Pronunciation> OrderVariants(string word, IReadOnlyList<Pronunciation> variants, CmuLexicon lexicon)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(variants);
        ArgumentNullException.ThrowIfNull(lexicon);
        if (variants.Count < 2 || word.Length < 4 || !word.EndsWith("er", StringComparison.Ordinal))
        {
            return variants;
        }

        var stem = word[..^2];
        if (!lexicon.Lookup(stem).Any(EndsInStressedNg) || !lexicon.Lookup(stem + "est").Any(EndsWithVelarSuperlative))
        {
            return variants;
        }

        return [.. variants.Where(EndsWithVelarComparative), .. variants.Where(v => !EndsWithVelarComparative(v))];
    }

    /// <summary>
    ///     Tells whether a pronunciation ends in a stressed vowel and <c>NG</c> (<c>strong</c>, <c>young</c>, but not <c>singing</c>).
    /// </summary>
    /// <param name="pronunciation">The pronunciation.</param>
    /// <returns><see langword="true"/> for such an ending.</returns>
    private static bool EndsInStressedNg(Pronunciation pronunciation) =>
        pronunciation.Count >= 2 && pronunciation[pronunciation.Count - 1] == Phone.Create("NG") && pronunciation[pronunciation.Count - 2].Stress == 1;

    /// <summary>
    ///     Tells whether a pronunciation ends in <c>NG G ER0</c>.
    /// </summary>
    /// <param name="pronunciation">The pronunciation.</param>
    /// <returns><see langword="true"/> for the comparative with the velar stop.</returns>
    private static bool EndsWithVelarComparative(Pronunciation pronunciation) =>
        pronunciation.Count >= 3
        && pronunciation[pronunciation.Count - 1] == Phone.Create("ER", 0)
        && pronunciation[pronunciation.Count - 2] == Phone.Create("G")
        && pronunciation[pronunciation.Count - 3] == Phone.Create("NG");

    /// <summary>
    ///     Tells whether a pronunciation ends in <c>NG G</c>, a reduced vowel and <c>S T</c>.
    /// </summary>
    /// <param name="pronunciation">The pronunciation.</param>
    /// <returns><see langword="true"/> for the superlative with the velar stop.</returns>
    private static bool EndsWithVelarSuperlative(Pronunciation pronunciation) =>
        pronunciation.Count >= 5
        && pronunciation[pronunciation.Count - 1] == Phone.Create("T")
        && pronunciation[pronunciation.Count - 2] == Phone.Create("S")
        && pronunciation[pronunciation.Count - 3].IsVowel
        && pronunciation[pronunciation.Count - 4] == Phone.Create("G")
        && pronunciation[pronunciation.Count - 5] == Phone.Create("NG");

    /// <summary>
    ///     Appends a contraction clitic to the pronunciation of the word it follows.
    /// </summary>
    /// <remarks>
    ///     The clitic is attached the way the dictionary's own contractions are: <c>'s</c> follows the plural
    ///     rule, and the others lose their reduced vowel after a vowel (<c>I'll</c> is <c>AY1 L</c>) and take
    ///     <c>AH0</c> after a consonant (<c>it'll</c> is <c>IH1 T AH0 L</c>). Irregular contractions
    ///     (<c>don't</c>, <c>won't</c>) are in the lexicon and never come through here.
    /// </remarks>
    /// <param name="host">The host word's pronunciation; must not be empty.</param>
    /// <param name="clitic">A contraction kind (<see cref="SuffixKind.PossessiveS"/> or one of the <c>Contraction*</c> kinds).</param>
    /// <returns>The host pronunciation followed by the clitic's sounds.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="host"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="clitic"/> is not a clitic kind.</exception>
    public static Pronunciation AppendClitic(Pronunciation host, SuffixKind clitic)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (host.Count == 0)
        {
            throw new ArgumentException("The host pronunciation must not be empty.", nameof(host));
        }

        var last = host[host.Count - 1];
        var afterVowel = last.IsVowel;
        return clitic switch
        {
            SuffixKind.PossessiveS => AddVoicedSibilant(host, last),
            SuffixKind.ContractionD => host.Append(Reduced(afterVowel, "D")),
            SuffixKind.ContractionLl => host.Append(Reduced(afterVowel, "L")),
            SuffixKind.ContractionVe => host.Append(Reduced(afterVowel, "V")),
            SuffixKind.ContractionM => host.Append(Reduced(afterVowel, "M")),
            SuffixKind.ContractionRe => host.Append(afterVowel ? [Phone.Create("R")] : [Phone.Create("ER", 0)]),
            SuffixKind.ContractionNt => host.Append(afterVowel
                ? [Phone.Create("N"), Phone.Create("T")]
                : [Phone.Create("AH", 0), Phone.Create("N"), Phone.Create("T")]),
            _ => throw new ArgumentOutOfRangeException(nameof(clitic), clitic, "Not a clitic kind."),
        };
    }

    /// <summary>
    ///     Derives a pronunciation for a word that is not in the lexicon from the pronunciation of its stem.
    /// </summary>
    /// <remarks>
    ///     The caller looks the word up first; this is the fallback for a miss. When the word is in the
    ///     lexicon anyway (as the measurement of the tools project does on purpose), the result is what the
    ///     rules would have produced. A word with an apostrophe is read as a possessive or contraction (<c>cat's</c>,
    ///     <c>isn't</c>, <c>they'll</c>); any other word is tried against the plural, past, <c>-ing</c>,
    ///     superlative, comparative and adverb endings in that order. A plural ending is not tried on words that end in
    ///     <c>ss</c>, <c>us</c> or <c>is</c> (<c>glass</c>, <c>virus</c>, <c>analysis</c> are not plurals).
    /// </remarks>
    /// <param name="word">The word; case is ignored.</param>
    /// <param name="lexicon">The lexicon that supplies stem pronunciations.</param>
    /// <param name="derivation">Receives the derivation of the first ending whose stem resolves, or <see langword="null"/>.</param>
    /// <param name="allowDerivedStems"><see langword="true"/> to let the stem itself be derived (<c>walkers</c> through <c>walker</c>); <see langword="false"/> to accept only stems the lexicon lists.</param>
    /// <returns><see langword="true"/> when a derivation was found.</returns>
    public static bool TryDerive(string word, CmuLexicon lexicon, [NotNullWhen(true)] out Derivation? derivation, bool allowDerivedStems = true)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        return TryDerive(word, lexicon.Lookup, out derivation, allowDerivedStems);
    }

    /// <summary>
    ///     Derives a pronunciation for a word that is not in the lexicon from the pronunciation of its stem, reading the
    ///     stems through a lookup of the caller's choice.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     The word pronouncer passes the lookup that it uses for a word on its own: the reviewed correction, else the
    ///     dictionary, else the reviewed addition. A form of a corrected or added word (<c>espied</c> from the corrected
    ///     <c>espy</c>, <c>alchemists</c>, <c>obelisks</c>, <c>servitors</c>) is then derived from the reviewed stem and is
    ///     not a reviewed row of its own. The rules are those of
    ///     <see cref="TryDerive(string, CmuLexicon, out Derivation?, bool)"/>; only the source of the stems differs, and the
    ///     measurement of the tools project keeps reading the dictionary alone through that overload.
    ///     </para>
    ///     <para>
    ///     The caller looks the word up in the same lookup first; a word the lookup lists is never derived by the pronouncer.
    ///     </para>
    /// </remarks>
    /// <param name="word">The word; case is ignored.</param>
    /// <param name="stemLookup">Gives the pronunciations of a lower-case stem, or an empty list when the stem is unknown; must not return <see langword="null"/>.</param>
    /// <param name="derivation">Receives the derivation of the first ending whose stem resolves, or <see langword="null"/>.</param>
    /// <param name="allowDerivedStems"><see langword="true"/> to let the stem itself be derived (<c>walkers</c> through <c>walker</c>); <see langword="false"/> to accept only stems the lookup lists.</param>
    /// <returns><see langword="true"/> when a derivation was found.</returns>
    public static bool TryDerive(string word, Func<string, IReadOnlyList<Pronunciation>> stemLookup, [NotNullWhen(true)] out Derivation? derivation, bool allowDerivedStems = true)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(stemLookup);
        derivation = DeriveCore(word.ToLowerInvariant().Replace('\u2019', '\''), stemLookup, allowDerivedStems ? MaxDerivationDepth : 1);
        return derivation is not null;
    }

    /// <summary>
    ///     Derives the regular plural of a listed word that ends in the vowel letter <c>i</c> or <c>u</c>, which
    ///     <see cref="TryDerive(string, CmuLexicon, out Derivation?, bool)"/> refuses because of its <c>is</c> and <c>us</c> guard.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     The guard of the plural ending exists for <c>analysis</c>, <c>virus</c> and <c>glass</c>, which are not plurals, and
    ///     the measurement of the tools project audits it, so it stays. A lower-case word that ends in <c>is</c> or <c>us</c>
    ///     whose stem (the word without its <c>s</c>) is a listed word ending in <c>i</c> or <c>u</c> is the plural of that stem
    ///     (<c>tsunamis</c>, <c>yetis</c>, <c>yogis</c>, <c>delis</c>, <c>emus</c>, <c>tofus</c>): the dictionary lists the stem but
    ///     rarely the plural. Over the dictionary's own words (see the design text), the rule reproduces 64 of the 179 listed
    ///     <c>-is</c> words that have a listed <c>-i</c> stem (<c>taxis</c>, <c>skis</c>, <c>wikis</c>, <c>nazis</c>) and
    ///     12 of the 40 <c>-us</c> words that have a listed <c>-u</c> stem (<c>gurus</c>, <c>haikus</c>, <c>menus</c>); the others
    ///     are mostly names (<c>Willis</c>, <c>Alexis</c>), which are listed and never reach a derivation.
    ///     </para>
    ///     <para>
    ///     Through this overload only the dictionary's own entries are stems, not derived, corrected or added ones (the word
    ///     pronouncer uses the overload with a lookup, which reads the reviewed tables too), and the caller decides which
    ///     spellings the rule applies to: the word pronouncer applies it to a lower-case word and to a capitalized one (a
    ///     sentence may start with <i>Tsunamis</i>; a name the dictionary lists never reaches it, and the unlisted capitalized
    ///     <c>-is</c> and <c>-us</c> words of the repository's text corpora whose stem is listed are this one plural), but not to a word
    ///     written as an initialism (<i>HSUS</i>).
    ///     </para>
    /// </remarks>
    /// <param name="word">The lower-case word.</param>
    /// <param name="lexicon">The lexicon that supplies the stem.</param>
    /// <param name="derivation">Receives the plural of the stem, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the word is the plural of a listed word that ends in <c>i</c> or <c>u</c>.</returns>
    public static bool TryDeriveVowelFinalPlural(string word, CmuLexicon lexicon, [NotNullWhen(true)] out Derivation? derivation)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        return TryDeriveVowelFinalPlural(word, lexicon.Lookup, out derivation);
    }

    /// <summary>
    ///     Derives the regular plural of a word, found through a lookup of the caller's choice, that ends in the vowel letter
    ///     <c>i</c> or <c>u</c> (see <see cref="TryDeriveVowelFinalPlural(string, CmuLexicon, out Derivation?)"/>).
    /// </summary>
    /// <remarks>
    ///     The word pronouncer passes the lookup of a word on its own (the reviewed correction, the dictionary, the reviewed
    ///     addition), so the plural of a corrected or added stem that ends in <c>i</c> or <c>u</c> follows the stem. The caller
    ///     decides which spellings it applies to (see the overload with a lexicon).
    /// </remarks>
    /// <param name="word">The lower-case word.</param>
    /// <param name="stemLookup">Gives the pronunciations of a lower-case stem, or an empty list when the stem is unknown; must not return <see langword="null"/>.</param>
    /// <param name="derivation">Receives the plural of the stem, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the word is the plural of a known word that ends in <c>i</c> or <c>u</c>.</returns>
    public static bool TryDeriveVowelFinalPlural(string word, Func<string, IReadOnlyList<Pronunciation>> stemLookup, [NotNullWhen(true)] out Derivation? derivation)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(stemLookup);
        derivation = null;
        if (word.Length < MinStemLength + 1 || !(word.EndsWith("is", StringComparison.Ordinal) || word.EndsWith("us", StringComparison.Ordinal)))
        {
            return false;
        }

        var stem = word[..^1];
        var stems = Resolve(stem, stemLookup, 0);
        if (stems.Count == 0)
        {
            return false;
        }

        derivation = Build(stem, SuffixKind.PluralS, stems, adverbIly: false);
        return true;
    }

    /// <summary>
    ///     Applies a possessive or past/plural ending to the stem pronunciations of the stem found by a candidate stem.
    /// </summary>
    /// <param name="word">The lower-case word.</param>
    /// <param name="stemLookup">Gives the pronunciations of a lower-case stem.</param>
    /// <param name="depth">The number of derivation steps still allowed, counting this one.</param>
    /// <returns>The derivation, or <see langword="null"/>.</returns>
    private static Derivation? DeriveCore(string word, StemLookup stemLookup, int depth)
    {
        // A word with an apostrophe is a possessive or a contraction; a plain word is an inflection
        if (word.Contains('\''))
        {
            return TryDeriveApostrophe(word, stemLookup, depth);
        }

        foreach (var kind in PlainKinds)
        {
            foreach (var (stem, adverbIly) in Candidates(word, kind))
            {
                var stems = Resolve(stem, stemLookup, depth - 1);

                // -ence and -ance replace the final T of a stem in -ent or -ant, so only a stem with the reduced ending takes them
                if (kind is SuffixKind.NounEnce or SuffixKind.NounAnce)
                {
                    stems = [.. stems.Where(TakesNounEnding)];
                }

                if (stems.Count == 0)
                {
                    continue;
                }

                return Build(stem, kind, stems, adverbIly);
            }
        }

        return null;
    }

    /// <summary>
    ///     Reads a word with an apostrophe as a possessive or a contraction of a host word.
    /// </summary>
    /// <param name="word">The lower-case word.</param>
    /// <param name="stemLookup">Gives the pronunciations of a lower-case stem.</param>
    /// <param name="depth">The number of derivation steps still allowed.</param>
    /// <returns>The derivation, or <see langword="null"/>.</returns>
    private static Derivation? TryDeriveApostrophe(string word, StemLookup stemLookup, int depth)
    {
        // Plural possessive: the host already ends in s ("cats'") and gets no extra sound
        if (word.EndsWith("s'", StringComparison.Ordinal) && word.Length - 1 >= MinStemLength)
        {
            var host = word[..^1];
            var stems = Resolve(host, stemLookup, depth - 1);
            if (stems.Count > 0)
            {
                return new Derivation(host, SuffixKind.PluralPossessive, stems, stems);
            }
        }

        foreach (var (ending, kind) in ApostropheEndings)
        {
            if (!word.EndsWith(ending, StringComparison.Ordinal) || word.Length - ending.Length < MinStemLength)
            {
                continue;
            }

            // "isn't" -> "is", "they'll" -> "they", "zebra's" -> "zebra"
            var host = word[..^ending.Length];
            var hosts = Resolve(host, stemLookup, depth - 1);
            if (hosts.Count == 0)
            {
                continue;
            }

            var derived = hosts.Select(h => AppendClitic(h, kind)).ToList();
            return Build(host, kind, hosts, derived);
        }

        return null;
    }

    /// <summary>
    ///     Builds the derivation of every stem variant, dropping repeated results.
    /// </summary>
    /// <param name="stem">The stem word.</param>
    /// <param name="kind">The ending.</param>
    /// <param name="stems">The stem's pronunciations.</param>
    /// <param name="adverbIly"><see langword="true"/> when an adverb's stem ended in <c>y</c> and changed to <c>i</c>.</param>
    /// <returns>The derivation.</returns>
    private static Derivation Build(string stem, SuffixKind kind, IReadOnlyList<Pronunciation> stems, bool adverbIly)
    {
        var derived = new List<Pronunciation>(stems.Count);
        foreach (var s in stems)
        {
            // "happy" -> "happily": the final IY0 of the stem is replaced by AH0 L IY0 when it is present
            if (adverbIly && s[s.Count - 1] == Phone.Create("IY", 0))
            {
                derived.Add(s.DropLast(1).Append(IlyEnding));
            }
            else
            {
                derived.Add(Apply(s, kind));
            }
        }

        return Build(stem, kind, stems, derived);
    }

    /// <summary>
    ///     Builds the derivation from aligned stem and derived pronunciations, dropping repeats and capping the count.
    /// </summary>
    /// <param name="stem">The stem word.</param>
    /// <param name="kind">The ending.</param>
    /// <param name="stems">The stem pronunciations.</param>
    /// <param name="derived">The derived pronunciations aligned with <paramref name="stems"/>.</param>
    /// <returns>The derivation.</returns>
    private static Derivation Build(string stem, SuffixKind kind, IReadOnlyList<Pronunciation> stems, IReadOnlyList<Pronunciation> derived)
    {
        var keptStems = new List<Pronunciation>();
        var keptDerived = new List<Pronunciation>();
        for (var i = 0; i < derived.Count && keptDerived.Count < MaxPronunciations; i++)
        {
            if (!keptDerived.Contains(derived[i]))
            {
                keptStems.Add(stems[i]);
                keptDerived.Add(derived[i]);
            }
        }

        return new Derivation(stem, kind, keptStems, keptDerived);
    }

    /// <summary>
    ///     Finds the pronunciations of a stem: the lookup's, or when allowed a derived one.
    /// </summary>
    /// <param name="stem">The lower-case stem.</param>
    /// <param name="stemLookup">Gives the pronunciations of a lower-case stem.</param>
    /// <param name="depth">The number of derivation steps still allowed for the stem.</param>
    /// <returns>The pronunciations, empty when the stem is unknown.</returns>
    private static IReadOnlyList<Pronunciation> Resolve(string stem, StemLookup stemLookup, int depth)
    {
        if (stem.Length < MinStemLength)
        {
            return [];
        }

        var listed = stemLookup(stem);
        if (listed.Count > 0 || depth <= 0)
        {
            return listed;
        }

        return DeriveCore(stem, stemLookup, depth)?.Pronunciations ?? [];
    }

    /// <summary>
    ///     Proposes the stem spellings of a word for an ending, most likely first.
    /// </summary>
    /// <param name="word">The lower-case word.</param>
    /// <param name="kind">The ending.</param>
    /// <returns>The candidate stems; the flag marks an adverb whose <c>-ily</c> ending replaced a final <c>y</c>.</returns>
    private static IEnumerable<(string Stem, bool Ily)> Candidates(string word, SuffixKind kind)
    {
        switch (kind)
        {
            case SuffixKind.PluralS:
                if (word.Length >= 3 && word.EndsWith('s') && !HasAny(word, "ss", "us", "is"))
                {
                    yield return (word[..^1], false);
                    if (word.EndsWith("ies", StringComparison.Ordinal))
                    {
                        yield return (word[..^3] + "y", false);
                    }

                    if (word.EndsWith("es", StringComparison.Ordinal))
                    {
                        yield return (word[..^2], false);
                    }
                }

                break;

            case SuffixKind.PastEd:
                if (word.Length >= 4 && word.EndsWith("ed", StringComparison.Ordinal))
                {
                    foreach (var stem in WithSilentE(word[..^2]))
                    {
                        yield return (stem, false);
                    }

                    if (word.EndsWith("ied", StringComparison.Ordinal))
                    {
                        yield return (word[..^3] + "y", false);
                    }

                    if (Doubled(word[..^2]))
                    {
                        yield return (word[..^3], false);
                    }
                }

                break;

            case SuffixKind.Ing:
                if (word.Length >= 5 && word.EndsWith("ing", StringComparison.Ordinal))
                {
                    if (word.EndsWith("ying", StringComparison.Ordinal))
                    {
                        yield return (word[..^4] + "ie", false);
                    }

                    var root = word[..^3];
                    foreach (var stem in WithSilentE(root))
                    {
                        yield return (stem, false);
                    }

                    if (Doubled(root))
                    {
                        yield return (root[..^1], false);
                    }
                }

                break;

            case SuffixKind.SuperlativeEst:
                if (word.Length >= 5 && word.EndsWith("est", StringComparison.Ordinal))
                {
                    foreach (var stem in WithSilentE(word[..^3]))
                    {
                        yield return (stem, false);
                    }

                    if (word.EndsWith("iest", StringComparison.Ordinal))
                    {
                        yield return (word[..^4] + "y", false);
                    }

                    if (Doubled(word[..^3]))
                    {
                        yield return (word[..^4], false);
                    }
                }

                break;

            case SuffixKind.ComparativeEr:
                if (word.Length >= 4 && word.EndsWith("er", StringComparison.Ordinal))
                {
                    foreach (var stem in WithSilentE(word[..^2]))
                    {
                        yield return (stem, false);
                    }

                    if (word.EndsWith("ier", StringComparison.Ordinal))
                    {
                        yield return (word[..^3] + "y", false);
                    }

                    if (Doubled(word[..^2]))
                    {
                        yield return (word[..^3], false);
                    }
                }

                break;

            case SuffixKind.AdverbLy:
                if (word.Length >= 4 && word.EndsWith("ly", StringComparison.Ordinal))
                {
                    yield return (word[..^2], false);
                    if (word.EndsWith("ily", StringComparison.Ordinal))
                    {
                        yield return (word[..^3] + "y", true);
                    }
                }

                break;

            case SuffixKind.NounNess:
                foreach (var stem in JoinedStems(word, "ness"))
                {
                    yield return (stem, false);
                }

                break;

            case SuffixKind.AdjectiveLess:
                foreach (var stem in JoinedStems(word, "less"))
                {
                    yield return (stem, false);
                }

                break;

            case SuffixKind.NounMent:
                foreach (var stem in JoinedStems(word, "ment"))
                {
                    yield return (stem, false);
                }

                break;

            case SuffixKind.AdjectiveAble:
                if (word.Length - 4 >= MinDerivationalStem && word.EndsWith("able", StringComparison.Ordinal))
                {
                    // endurable from endure (silent e dropped), workable from work, regrettable from regret (doubled), reliable from rely
                    var bare = word[..^4];
                    if (bare.EndsWith('i'))
                    {
                        yield return (bare[..^1] + "y", false);
                    }

                    foreach (var stem in WithSilentE(bare))
                    {
                        yield return (stem, false);
                    }

                    if (Doubled(bare))
                    {
                        yield return (bare[..^1], false);
                    }
                }

                break;

            case SuffixKind.NounEnce:
                if (word.Length - 4 >= MinDerivationalStem && word.EndsWith("ence", StringComparison.Ordinal))
                {
                    yield return (word[..^4] + "ent", false);
                }

                break;

            case SuffixKind.NounAnce:
                if (word.Length - 4 >= MinDerivationalStem && word.EndsWith("ance", StringComparison.Ordinal))
                {
                    yield return (word[..^4] + "ant", false);
                }

                break;

            default:
                break;
        }
    }

    /// <summary>
    ///     Proposes the stems of a word that is a stem joined to a derivational ending: the letters before the ending, and
    ///     when they end in <c>i</c> the same with <c>y</c> first (<c>happiness</c> from <c>happy</c>, <c>penniless</c> from <c>penny</c>).
    /// </summary>
    /// <remarks>
    ///     The stem must have at least <see cref="MinDerivationalStem"/> letters, so a short word that merely ends in the
    ///     letters of the ending (<c>unless</c>, <c>bless</c>, <c>cement</c>) is not split. The <c>y</c> comes first
    ///     because a stem in <c>i</c> is a name far more often than a word: of the 82 dictionary words that end in
    ///     <c>ness</c> after an <c>i</c>, 72 have a listed stem in <c>y</c>, none has only a stem in <c>i</c>, and one has
    ///     both (<c>pettiness</c>: <c>petty</c> and a name).
    /// </remarks>
    /// <param name="word">The lower-case word.</param>
    /// <param name="ending">The spelling of the ending.</param>
    /// <returns>The candidate stems, most likely first; empty when the word does not end with the ending.</returns>
    private static IEnumerable<string> JoinedStems(string word, string ending)
    {
        if (word.Length - ending.Length < MinDerivationalStem || !word.EndsWith(ending, StringComparison.Ordinal))
        {
            yield break;
        }

        var bare = word[..^ending.Length];
        if (bare.EndsWith('i'))
        {
            yield return bare[..^1] + "y";
        }

        yield return bare;
    }

    /// <summary>
    ///     Proposes the two spellings of a stem before a vowel ending: the bare letters and the letters plus a silent <c>e</c>.
    /// </summary>
    /// <remarks>
    ///     English doubles the final consonant of a short stem before such an ending (<c>hop</c>, <c>hopped</c>) and
    ///     drops a silent <c>e</c> instead (<c>hope</c>, <c>hoped</c>), so a bare consonant-vowel-consonant ending
    ///     that was not doubled (<c>hop</c> in <c>hoped</c>, <c>mak</c> in <c>making</c>) is the silent-<c>e</c> stem
    ///     with its <c>e</c> dropped. The more likely spelling is returned first, which also keeps a rare name such
    ///     as <c>mak</c> from capturing <c>making</c>.
    /// </remarks>
    /// <param name="bare">The word without its ending.</param>
    /// <returns>The candidate stems, most likely first.</returns>
    private static IEnumerable<string> WithSilentE(string bare)
    {
        var shortStem = bare.Length >= 3
            && !IsVowelLetter(bare[^1]) && bare[^1] is not ('w' or 'x' or 'y')
            && IsVowelLetter(bare[^2])
            && !IsVowelLetter(bare[^3]);
        if (shortStem)
        {
            yield return bare + "e";
            yield return bare;
        }
        else
        {
            yield return bare;
            yield return bare + "e";
        }
    }

    /// <summary>
    ///     Tests whether a letter is a vowel letter.
    /// </summary>
    /// <param name="letter">The lower-case letter.</param>
    /// <returns><see langword="true"/> for a, e, i, o and u.</returns>
    private static bool IsVowelLetter(char letter) => letter is 'a' or 'e' or 'i' or 'o' or 'u';

    /// <summary>
    ///     Tests whether a word ends with a doubled consonant, as <c>stopp</c> does (<c>stopped</c>, <c>stopping</c>).
    /// </summary>
    /// <param name="stem">The word before the ending.</param>
    /// <returns><see langword="true"/> when the last two letters are the same consonant.</returns>
    private static bool Doubled(string stem) =>
        stem.Length >= 3 && stem[^1] == stem[^2] && !IsVowelLetter(stem[^1]);

    /// <summary>
    ///     Tests whether a word ends with any of the given endings.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <param name="endings">The endings.</param>
    /// <returns><see langword="true"/> when the word ends with one of them.</returns>
    private static bool HasAny(string word, params string[] endings) => endings.Any(e => word.EndsWith(e, StringComparison.Ordinal));

    /// <summary>
    ///     Adds the plural/possessive ending: <c>S</c> after a voiceless consonant, <c>IH0 Z</c> after a sibilant, <c>Z</c> otherwise.
    /// </summary>
    /// <param name="stem">The stem pronunciation.</param>
    /// <param name="last">The stem's last phone.</param>
    /// <returns>The pronunciation with the ending.</returns>
    private static Pronunciation AddVoicedSibilant(Pronunciation stem, Phone last)
    {
        if (last.IsSibilant)
        {
            return stem.Append(SyllabicZ);
        }

        return stem.Append([Phone.Create(last.IsVoiceless ? "S" : "Z")]);
    }

    /// <summary>
    ///     Adds the past ending: <c>IH0 D</c> after <c>T</c> or <c>D</c>, <c>T</c> after a voiceless consonant, <c>D</c> otherwise.
    /// </summary>
    /// <param name="stem">The stem pronunciation.</param>
    /// <param name="last">The stem's last phone.</param>
    /// <returns>The pronunciation with the ending.</returns>
    private static Pronunciation AddPast(Pronunciation stem, Phone last)
    {
        if (last == Phone.Create("T") || last == Phone.Create("D"))
        {
            return stem.Append(SyllabicD);
        }

        return stem.Append([Phone.Create(last.IsVoiceless ? "T" : "D")]);
    }

    /// <summary>
    ///     Gives a contraction consonant with the reduced vowel it takes after a consonant.
    /// </summary>
    /// <param name="afterVowel">Whether the host ends in a vowel.</param>
    /// <param name="consonant">The clitic consonant symbol.</param>
    /// <returns>The clitic's phones.</returns>
    private static Phone[] Reduced(bool afterVowel, string consonant) =>
        afterVowel ? [Phone.Create(consonant)] : [Phone.Create("AH", 0), Phone.Create(consonant)];
}

/// <summary>
///     The kinds of word ending that <see cref="Morphology"/> can derive from a stem, each with a fixed
///     sound rule.
/// </summary>
internal enum SuffixKind
{
    /// <summary>Plural noun or third-person singular verb ending <c>-s</c>/<c>-es</c>: <c>S</c>, <c>Z</c> or <c>IH0 Z</c> chosen by the stem's last phone.</summary>
    PluralS,

    /// <summary>Past tense and participle ending <c>-ed</c>: <c>T</c>, <c>D</c> or <c>IH0 D</c> chosen by the stem's last phone.</summary>
    PastEd,

    /// <summary>Present participle and gerund ending <c>-ing</c>: <c>IH0 NG</c>.</summary>
    Ing,

    /// <summary>Possessive <c>'s</c> (also the contraction of <c>is</c>/<c>has</c>), the same sounds as <see cref="PluralS"/>.</summary>
    PossessiveS,

    /// <summary>Plural possessive <c>s'</c>: the plural itself, with no extra sound.</summary>
    PluralPossessive,

    /// <summary>Ending <c>-er</c> (comparative, or the agent noun): <c>ER0</c>.</summary>
    ComparativeEr,

    /// <summary>Superlative ending <c>-est</c>: <c>AH0 S T</c>.</summary>
    SuperlativeEst,

    /// <summary>Adverb ending <c>-ly</c>: <c>L IY0</c>.</summary>
    AdverbLy,

    /// <summary>Noun ending <c>-ness</c> (<c>hideousness</c>, <c>happiness</c>): <c>N AH0 S</c>, the stress of the stem kept.</summary>
    NounNess,

    /// <summary>Adjective ending <c>-less</c> (<c>hopeless</c>, <c>penniless</c>): <c>L AH0 S</c>, the stress of the stem kept.</summary>
    AdjectiveLess,

    /// <summary>Noun ending <c>-ment</c> (<c>agreement</c>, <c>merriment</c>): <c>M AH0 N T</c>, the stress of the stem kept.</summary>
    NounMent,

    /// <summary>Adjective ending <c>-able</c> (<c>endurable</c>, <c>regrettable</c>): <c>AH0 B AH0 L</c>, the stress of the stem kept.</summary>
    AdjectiveAble,

    /// <summary>Noun ending <c>-ence</c> of a stem in <c>-ent</c> (<c>malevolence</c> from <c>malevolent</c>): the final <c>T</c> of the stem becomes <c>S</c>.</summary>
    NounEnce,

    /// <summary>Noun ending <c>-ance</c> of a stem in <c>-ant</c> (<c>defiance</c> from <c>defiant</c>): the final <c>T</c> of the stem becomes <c>S</c>.</summary>
    NounAnce,

    /// <summary>Contraction <c>'d</c> (would, had).</summary>
    ContractionD,

    /// <summary>Contraction <c>'ll</c> (will).</summary>
    ContractionLl,

    /// <summary>Contraction <c>'ve</c> (have).</summary>
    ContractionVe,

    /// <summary>Contraction <c>'re</c> (are).</summary>
    ContractionRe,

    /// <summary>Contraction <c>'m</c> (am).</summary>
    ContractionM,

    /// <summary>Contraction <c>n't</c> (not).</summary>
    ContractionNt,
}

/// <summary>
///     A pronunciation derived for a word from the pronunciation of its stem.
/// </summary>
/// <param name="Stem">The stem word the derivation started from (for example <c>walk</c> for <c>walked</c>).</param>
/// <param name="Kind">The ending that was peeled off.</param>
/// <param name="StemPronunciations">The stem's pronunciation variants that were used.</param>
/// <param name="Pronunciations">The derived pronunciations, aligned by index with <paramref name="StemPronunciations"/>; the first is the preferred one.</param>
internal sealed record Derivation(
    string Stem,
    SuffixKind Kind,
    IReadOnlyList<Pronunciation> StemPronunciations,
    IReadOnlyList<Pronunciation> Pronunciations);
