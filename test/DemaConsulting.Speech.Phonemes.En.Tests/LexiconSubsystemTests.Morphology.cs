using DemaConsulting.Speech.Phonemes.En.LexiconSubsystem;
using DemaConsulting.Speech.Phonemes.En.Tools.MorphologySubsystem;

namespace DemaConsulting.Speech.Phonemes.En.Tests;

/// <summary>
///     Lexicon subsystem tests, morphology part: the tests of the Morphology unit (golden derivations of words
///     from their stems, the sound rules for endings and clitics) and the subsystem test of the measured agreement
///     of the rules with the lexicon itself (the evidence behind the rules).
/// </summary>
public sealed partial class LexiconSubsystemTests
{
    /// <summary>Proves regular inflections, possessives and contractions are derived from the lexicon's stem pronunciation with the ending that stem requires.</summary>
    [Theory]
    [InlineData("cats", "K AE1 T S")]
    [InlineData("dogs", "D AO1 G Z")]
    [InlineData("boxes", "B AA1 K S IH0 Z")]
    [InlineData("cries", "K R AY1 Z")]
    [InlineData("walked", "W AO1 K T")]
    [InlineData("wanted", "W AA1 N T IH0 D")]
    [InlineData("stopped", "S T AA1 P T")]
    [InlineData("cried", "K R AY1 D")]
    [InlineData("making", "M EY1 K IH0 NG")]
    [InlineData("running", "R AH1 N IH0 NG")]
    [InlineData("slowly", "S L OW1 L IY0")]
    [InlineData("accidentally", "AE2 K S AH0 D EH1 N T AH0 L IY0")]
    [InlineData("cat's", "K AE1 T S")]
    [InlineData("cats'", "K AE1 T S")]
    [InlineData("they'll", "DH EY1 L")]
    [InlineData("it'll", "IH1 T AH0 L")]
    [InlineData("isn't", "IH1 Z AH0 N T")]
    public void Morphology_TryDerive_RegularForm_DerivesFromStem(string word, string expected)
    {
        // Act
        var found = Morphology.TryDerive(word, CmuLexicon.Default, out var derivation);

        // Assert: the preferred derived pronunciation is the expected one
        Assert.True(found);
        Assert.Equal(expected, derivation!.Pronunciations[0].ToString());
    }

    /// <summary>Proves a word that is no known stem plus a known ending yields no derivation, so the caller falls back to letter-to-sound.</summary>
    [Theory]
    [InlineData("xyzzy")]
    [InlineData("qwxzs")]
    [InlineData("")]
    [InlineData("s")]
    public void Morphology_TryDerive_NoKnownStem_ReturnsFalse(string word)
    {
        // Act
        var found = Morphology.TryDerive(word, CmuLexicon.Default, out var derivation);

        // Assert
        Assert.False(found);
        Assert.Null(derivation);
    }

    /// <summary>Proves the regular plural of a listed word that ends in the vowel letter <c>i</c> or <c>u</c> is its stem with the plural ending, which <see cref="Morphology.TryDerive"/> refuses because of its <c>is</c> and <c>us</c> guard.</summary>
    [Theory]
    [InlineData("tsunamis", "tsunami")]
    [InlineData("yetis", "yeti")]
    [InlineData("yogis", "yogi")]
    [InlineData("delis", "deli")]
    [InlineData("origamis", "origami")]
    [InlineData("emus", "emu")]
    [InlineData("tofus", "tofu")]
    [InlineData("gnus", "gnu")]
    public void Morphology_TryDeriveVowelFinalPlural_ListedStem_IsTheStemWithThePluralEnding(string word, string stem)
    {
        // Act
        var found = Morphology.TryDeriveVowelFinalPlural(word, CmuLexicon.Default, out var derivation);
        var refused = Morphology.TryDerive(word, CmuLexicon.Default, out _);

        // Assert: the plural of every variant of the stem, the guard of the general rule unchanged
        Assert.True(found);
        Assert.Equal(stem, derivation!.Stem);
        Assert.Equal(SuffixKind.PluralS, derivation.Kind);
        Assert.Equal(CmuLexicon.Default.Lookup(stem).Select(s => Morphology.Apply(s, SuffixKind.PluralS).ToString()), derivation.Pronunciations.Select(p => p.ToString()));
        Assert.False(refused);
    }

    /// <summary>Proves the rule needs a listed stem that ends in <c>i</c> or <c>u</c> and a word that ends in <c>is</c> or <c>us</c>: <i>analysis</i>, <i>virus</i>, <i>status</i>, <i>campus</i> (no listed stem), <i>glass</i> and <i>cats</i> (other endings) are not derived.</summary>
    [Theory]
    [InlineData("analysis")]
    [InlineData("virus")]
    [InlineData("status")]
    [InlineData("campus")]
    [InlineData("bonus")]
    [InlineData("glass")]
    [InlineData("cats")]
    [InlineData("xyzzy")]
    [InlineData("is")]
    [InlineData("us")]
    [InlineData("")]
    public void Morphology_TryDeriveVowelFinalPlural_OtherWords_AreNotDerived(string word)
    {
        // Act
        var found = Morphology.TryDeriveVowelFinalPlural(word, CmuLexicon.Default, out var derivation);

        // Assert
        Assert.False(found);
        Assert.Null(derivation);
    }

    /// <summary>
    ///     Proves the evidence behind the vowel-final plural rule: over every lexicon entry that ends in <c>is</c> or <c>us</c> and has
    ///     a listed stem that ends in <c>i</c> or <c>u</c>, the entries that are the plural of the stem by the sound rule are a
    ///     minority (many are names, which are listed and so never derived), and the plurals the rule gives for the common
    ///     words that the dictionary does list (<i>taxis</i>, <i>skis</i>, <i>gurus</i>, <i>menus</i>) are the dictionary's own. Measured: 64 of 179
    ///     <c>-is</c> words and 12 of 40 <c>-us</c> words.
    /// </summary>
    [Fact]
    public void Morphology_TryDeriveVowelFinalPlural_ListedPlurals_AgreeWithTheDictionaryWhereItListsRealPlurals()
    {
        // Arrange
        var lexicon = CmuLexicon.Default;
        var counts = new Dictionary<string, (int Compared, int Same)>();

        // Act
        foreach (var suffix in new[] { "is", "us" })
        {
            var compared = 0;
            var same = 0;
            foreach (var entry in lexicon.Entries().Where(e => e.Word.Length >= 3 && e.Word.EndsWith(suffix, StringComparison.Ordinal) && lexicon.Contains(e.Word[..^1])))
            {
                compared++;
                var derived = lexicon.Lookup(entry.Word[..^1]).Select(s => Morphology.Apply(s, SuffixKind.PluralS).ToString()).ToList();
                same += entry.Pronunciations.Any(p => derived.Contains(p.ToString())) ? 1 : 0;
            }

            counts[suffix] = (compared, same);
        }

        // Assert: the measured populations (a change of the pinned dictionary changes them on purpose)
        Assert.Equal((179, 64), counts["is"]);
        Assert.Equal((40, 12), counts["us"]);
        foreach (var plural in new[] { "taxis", "skis", "wikis", "safaris", "gurus", "haikus", "menus" })
        {
            Assert.True(Morphology.TryDeriveVowelFinalPlural(plural, lexicon, out var derivation), plural);
            Assert.Contains(lexicon.Lookup(plural).Select(p => p.ToString()), listed => derivation.Pronunciations.Any(p => p.ToString() == listed));
        }
    }

    /// <summary>Proves the ending of a lemma's pronunciation is chosen by the lemma's last phone, and a clitic by whether its host ends in a vowel (the sound rules reading forms reuse).</summary>
    [Theory]
    [InlineData("K AE1 T", "PluralS", "K AE1 T S")]
    [InlineData("D AO1 G", "PluralS", "D AO1 G Z")]
    [InlineData("B AA1 K S", "PluralS", "B AA1 K S IH0 Z")]
    [InlineData("W AO1 K", "PastEd", "W AO1 K T")]
    [InlineData("P L EY1", "PastEd", "P L EY1 D")]
    [InlineData("W AA1 N T", "PastEd", "W AA1 N T IH0 D")]
    [InlineData("W AO1 K", "Ing", "W AO1 K IH0 NG")]
    [InlineData("S T R AO1 NG", "SuperlativeEst", "S T R AO1 NG G AH0 S T")]
    [InlineData("Y AH1 NG", "SuperlativeEst", "Y AH1 NG G AH0 S T")]
    [InlineData("S T R AO1 NG", "ComparativeEr", "S T R AO1 NG ER0")]
    [InlineData("W IH1 N IH0 NG", "SuperlativeEst", "W IH1 N IH0 NG AH0 S T")]
    [InlineData("B IH1 G", "SuperlativeEst", "B IH1 G AH0 S T")]
    public void Morphology_Apply_EndingByLastPhone(string stem, string kind, string expected)
    {
        // Act
        var result = Morphology.Apply(Pronunciation.Parse(stem), Enum.Parse<SuffixKind>(kind));

        // Assert
        Assert.Equal(expected, result.ToString());
    }

    /// <summary>
    ///     Proves the variants of a spelling are ordered so that the comparative of an adjective in <c>ng</c> that the
    ///     dictionary lists both with and without the velar stop (<i>stronger</i>) starts with the one that has it, derived
    ///     from the dictionary's own <c>-est</c> form, while the agentives and the other variant pairs keep the dictionary order.
    /// </summary>
    [Theory]
    [InlineData("stronger", "S T R AO1 NG G ER0")]
    [InlineData("longer", "L AO1 NG G ER0")]
    [InlineData("younger", "Y AH1 NG G ER0")]
    [InlineData("singer", "S IH1 NG ER0")]
    [InlineData("hanger", "HH AE1 NG ER0")]
    [InlineData("linger", "L IH1 NG G ER0")]
    [InlineData("cat", "K AE1 T")]
    public void Morphology_OrderVariants_ComparativeInNg_StartsWithTheVelarStop(string word, string expectedFirst)
    {
        // Act
        var variants = CmuLexicon.Default.Lookup(word);
        var ordered = Morphology.OrderVariants(word, variants, CmuLexicon.Default);

        // Assert: the same variants, the expected one first, and nothing lost
        Assert.Equal(expectedFirst, ordered[0].ToString());
        Assert.Equal(variants.Select(v => v.ToString()).Order(StringComparer.Ordinal), ordered.Select(v => v.ToString()).Order(StringComparer.Ordinal));
    }

    /// <summary>Proves clitics attach to the previous word's pronunciation by its last phone.</summary>
    [Theory]
    [InlineData("AY1", "ContractionLl", "AY1 L")]
    [InlineData("IH1 T", "ContractionLl", "IH1 T AH0 L")]
    [InlineData("D AA1 G", "PossessiveS", "D AA1 G Z")]
    [InlineData("AY1", "ContractionM", "AY1 M")]
    [InlineData("K UH1 D", "ContractionVe", "K UH1 D AH0 V")]
    public void Morphology_AppendClitic_ByHostLastPhone(string host, string clitic, string expected)
    {
        // Act
        var result = Morphology.AppendClitic(Pronunciation.Parse(host), Enum.Parse<SuffixKind>(clitic));

        // Assert
        Assert.Equal(expected, result.ToString());
    }

    /// <summary>
    ///     Proves the rules reproduce the dictionary's own choices: for every lexicon entry that is a listed stem plus
    ///     an ending, deriving it from the stem agrees with the entry in at least 98% of the plural, past,
    ///     <c>-ing</c> and possessive cases (the s/z/iz and t/d/id decision, ignoring the IH0/AH0 spelling of the
    ///     syllabic ending).
    /// </summary>
    [Fact]
    public void LexiconSubsystem_Morphology_Audit_RegularEndings_AgreeWithLexiconAtLeast98Percent()
    {
        // Act
        var reports = MorphologyAudit.Run(CmuLexicon.Default).ToDictionary(r => r.Kind);

        // Assert: large populations, and the class agreement of each regular ending meets the gate
        Assert.All(
            [SuffixKind.PluralS, SuffixKind.PastEd, SuffixKind.Ing, SuffixKind.PossessiveS],
            kind =>
            {
                Assert.True(reports[kind].Compared > 1000, kind + " has too few comparable entries");
                Assert.True(reports[kind].ClassRate >= 0.98, kind + " class agreement is " + reports[kind].ClassRate.ToString("P2", System.Globalization.CultureInfo.InvariantCulture));
            });
    }
}
