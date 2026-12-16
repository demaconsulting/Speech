using DemaConsulting.Speech.Phonemes.En.LetterToSoundSubsystem;
using DemaConsulting.Speech.Phonemes.En.LexiconSubsystem;
using DemaConsulting.Speech.Phonemes.En.PhonemizerSubsystem;
using DemaConsulting.Speech.Phonemes.En.RenderingSubsystem;
using DemaConsulting.Speech.SynthesisSubsystem;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;

namespace DemaConsulting.Speech.Phonemes.En.Tests;

/// <summary>
///     Tests of the English phonemizer subsystem. Subsystem level, driven through the public contract with synthetic
///     annotations of the kinds the English text analysis defines: default pronunciation without annotations, reading
///     selection, host overrides, replacements and spelled letters, punctuation, contractions, compounds, digits, and
///     the honest reporting of out-of-vocabulary words and unsupported tokens. Unit level: the EnglishPhonemizer unit
///     (argument and annotation handling), the WordTokenizer unit (with the spoken text it tokenizes) and the
///     WordPronouncer unit (the priority list), driven directly.
/// </summary>
/// <remarks>
///     The pronunciations asserted are well-known CMU Pronouncing Dictionary entries or the documented sound rules of
///     the morphology. The end-to-end behavior with the real text analysis is covered by the system golden corpora tests.
/// </remarks>
public sealed class PhonemizerSubsystemTests
{
    /// <summary>The phonemizer under test (immutable and thread-safe).</summary>
    private static readonly EnglishPhonemizer Phonemizer = new();

    /// <summary>Proves that without annotations a word gets its default pronunciation (the dictionary's first variant) and nothing is normalized.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_NoAnnotations_UsesDefaultReadingsWithoutNormalization()
    {
        // Act: a heteronym, a bare digit, and a word that is only a stem plus an ending in the dictionary
        var result = Phonemizer.Phonemize("record 5 cats");

        // Assert: the first dictionary variant of record, the digit spelled out as a safe fallback, no replacements
        Assert.Equal(["record", "5", "cats"], result.Items.Select(i => i.Text));
        Assert.Equal("R AH0 K AO1 R D", result.Items[0].Arpabet);
        Assert.Equal(PronunciationSource.Lexicon, result.Items[0].Source);
        Assert.Equal("F AY1 V", result.Items[1].Arpabet);
        Assert.Equal(PronunciationSource.Digits, result.Items[1].Source);
        Assert.Equal("K AE1 T S", result.Items[2].Arpabet);
        Assert.Empty(result.OovWords);
        Assert.Empty(result.UnsupportedTokens);
    }

    /// <summary>Proves an empty annotation list behaves exactly like no annotations.</summary>
    [Fact]
    public void EnglishPhonemizer_Phonemize_EmptyAnnotations_EqualsNoAnnotations()
    {
        // Act
        var none = Phonemizer.Phonemize("The record was 5.");
        var empty = Phonemizer.Phonemize("The record was 5.", []);

        // Assert
        Assert.Equal(none.Items.Select(i => i.ToString()), empty.Items.Select(i => i.ToString()));
    }

    /// <summary>Proves a reading annotation selects the pronunciation of that reading, for the lemma, an inflected form and a possessive.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_ReadingAnnotation_SelectsThatReading()
    {
        // Act
        var noun = Phonemizer.Phonemize("record", [Reading(0, 6, "record.noun")]);
        var verb = Phonemizer.Phonemize("record", [Reading(0, 6, "record.verb")]);
        var plural = Phonemizer.Phonemize("records", [Reading(0, 7, "record.noun")]);
        var possessive = Phonemizer.Phonemize("record's", [Reading(0, 6, "record.noun")]);

        // Assert: noun stress on the first syllable, verb on the second; the ending follows the reading
        Assert.Equal("R EH1 K ER0 D", noun.Items[0].Arpabet);
        Assert.True(noun.Items[0].FromReading);
        Assert.Equal("record.noun", noun.Items[0].ReadingId);
        Assert.Equal("R AH0 K AO1 R D", verb.Items[0].Arpabet);
        Assert.Equal("R EH1 K ER0 D Z", plural.Items[0].Arpabet);
        Assert.Equal("R EH1 K ER0 D Z", possessive.Items[0].Arpabet);
        Assert.True(possessive.Items[0].FromReading);
        Assert.Equal("record's", possessive.Items[0].Text);
    }

    /// <summary>Proves the headword annotations (reading and pronunciation override) apply to a possessive or contraction with a straight and with a typographic apostrophe alike.</summary>
    [Theory]
    [InlineData("'")]
    [InlineData("\u2019")]
    public void PhonemizerSubsystem_Phonemize_HeadwordAnnotationsWithClitic_ApplyForBothApostrophes(string apostrophe)
    {
        // Act: a forced reading on the headword of a possessive, a host override on the headword of a possessive and of a
        // contraction; with the typographic apostrophe the text analysis also annotates the normalization of the apostrophe
        PhonemizedText Run(string word, string ending, params SegmentAnnotation[] annotations)
        {
            var normalized = apostrophe == "\u2019" ? [.. annotations, Norm(word.Length, 1, "'")] : annotations;
            return Phonemizer.Phonemize(word + apostrophe + ending, normalized);
        }

        var reading = Run("bass", "s", Reading(0, 4, "bass.music"));
        var fish = Run("bass", "s", Reading(0, 4, "bass.fish"));
        var possessive = Run("record", "s", Pronunciation(0, 6, "arpabet:R IY0 K AO1 R D"));
        var contraction = Run("record", "ll", Pronunciation(0, 6, "arpabet:R IY0 K AO1 R D"));
        var ipa = Run("record", "s", Pronunciation(0, 6, "ipa:ɹɪˈkɔɹd"));
        var ipaVowel = Run("sea", "s", Pronunciation(0, 3, "ipa:sˈiː"));
        var wholeToken = Run("record", "s", Pronunciation(0, 8, "arpabet:K AE1 T"));
        // Assert: the reading of the headword selects the pronunciation and the possessive ending follows it
        Assert.Equal("B EY1 S IH0 Z", reading.Items[0].Arpabet);
        Assert.Equal("B AE1 S IH0 Z", fish.Items[0].Arpabet);
        Assert.True(fish.Items[0].FromReading);
        Assert.Equal("bass's", fish.Items[0].Text); // the spoken text has the normalized apostrophe

        // Assert: the override of the headword wins and the ending follows it
        Assert.Equal("R IY0 K AO1 R D Z", possessive.Items[0].Arpabet);
        Assert.Equal(PronunciationSource.Override, possessive.Items[0].Source);
        Assert.Equal("record's", possessive.Items[0].Text);
        Assert.Equal("R IY0 K AO1 R D AH0 L", contraction.Items[0].Arpabet);
        Assert.Equal("ɹɪˈkɔɹdz", ipa.Items[0].IpaOverride);
        Assert.Equal("sˈiːz", ipaVowel.Items[0].IpaOverride);

        // Assert: an override of the whole token still beats everything
        Assert.Equal("K AE1 T", wholeToken.Items[0].Arpabet);
    }

    /// <summary>Proves a reading id that cannot be applied to the word is visible: the word keeps its default and the request is reported.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_ReadingThatDoesNotApply_FallsBackVisibly()
    {
        // Act: the id belongs to another word
        var result = Phonemizer.Phonemize("cat", [Reading(0, 3, "record.noun")]);

        // Assert
        var item = Assert.Single(result.Items);
        Assert.Equal("K AE1 T", item.Arpabet);
        Assert.False(item.FromReading);
        Assert.Equal("record.noun", item.ReadingId);
        Assert.Equal(PronunciationSource.Lexicon, item.Source);
    }

    /// <summary>Proves a host pronunciation override beats the reading and the dictionary, in ARPAbet and in IPA.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_PronunciationOverride_BeatsReadingAndLexicon()
    {
        // Act
        var arpabet = Phonemizer.Phonemize("record", [Reading(0, 6, "record.noun"), Pronunciation(0, 6, "arpabet:R IY0 K AO1 R D")]);
        var unstressed = Phonemizer.Phonemize("record", [Pronunciation(0, 6, "arpabet:K AE T")]);
        var ipa = Phonemizer.Phonemize("record", [Pronunciation(0, 6, "ipa:ɹɪˈkɔɹd")]);

        // Assert: the override wins; missing stress digits give the first vowel primary stress; the IPA is carried for the renderer
        Assert.Equal("R IY0 K AO1 R D", arpabet.Items[0].Arpabet);
        Assert.Equal(PronunciationSource.Override, arpabet.Items[0].Source);
        Assert.Equal("K AE1 T", unstressed.Items[0].Arpabet);
        Assert.Equal(PronunciationSource.Override, ipa.Items[0].Source);
        Assert.Equal("ɹɪˈkɔɹd", ipa.Items[0].IpaOverride);
        Assert.Equal("R AH0 K AO1 R D", ipa.Items[0].Arpabet); // the normal pronunciation travels with the IPA, for a voice that cannot represent it
    }

    /// <summary>Proves normalization and spell-out replacements are applied and the replacement text is what is pronounced.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_Replacements_AreSpoken()
    {
        // Act: an abbreviation replaced by a word, an initialism spelled, an empty replacement, and a clitic after the spelled letters
        var doctor = Phonemizer.Phonemize("Dr. Smith", [Norm(0, 3, "Doctor")]);
        var spelled = Phonemizer.Phonemize("FBI", [Spell(0, 3, "F B I")]);
        var possessive = Phonemizer.Phonemize("FBI's", [Spell(0, 3, "F B I")]);
        var silent = Phonemizer.Phonemize("a [x] b", [Norm(2, 3, string.Empty)]);

        // Assert
        Assert.Equal(["Doctor", "Smith"], doctor.Items.Select(i => i.Text));
        Assert.Equal("D AA1 K T ER0", doctor.Items[0].Arpabet);
        Assert.Equal(["EH1 F", "B IY1", "AY1"], spelled.Items.Select(i => i.Arpabet));
        Assert.All(spelled.Items, i => Assert.Equal(PronunciationSource.Spelled, i.Source));
        Assert.Equal(["EH1 F", "B IY1", "AY1 Z"], possessive.Items.Select(i => i.Arpabet));
        Assert.Equal(["a", "b"], silent.Items.Select(i => i.Text));
    }

    /// <summary>Proves a spelled letter is its letter name, never the article or the pronoun.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_SpelledLetterAOrI_IsTheLetterName()
    {
        // Act
        var result = Phonemizer.Phonemize("A I", [Spell(0, 3, "A I")]);

        // Assert
        Assert.Equal(["EY1", "AY1"], result.Items.Select(i => i.Arpabet));
    }

    /// <summary>Proves clause punctuation passes through as items, a run of one mark is one item, and the audio-tag placeholder is not an item.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_Punctuation_PassesThrough()
    {
        // Act
        var result = Phonemizer.Phonemize("Wait... what, then? \uFFFC Go!");

        // Assert
        Assert.Equal(["Wait", "...", "what", ",", "then", "?", "Go", "!"], result.Items.Select(i => i.Text));
        Assert.Equal(
            [PhonemizedItemKind.Word, PhonemizedItemKind.Punctuation, PhonemizedItemKind.Word, PhonemizedItemKind.Punctuation, PhonemizedItemKind.Word, PhonemizedItemKind.Punctuation, PhonemizedItemKind.Word, PhonemizedItemKind.Punctuation],
            result.Items.Select(i => i.Kind));
        Assert.All(result.Items.Where(i => i.Kind == PhonemizedItemKind.Punctuation), i => Assert.Empty(i.Phones));
    }

    /// <summary>Proves contractions, possessives, hyphenated compounds and derived forms are single words with the expected sounds.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_ContractionsPossessivesAndCompounds_AreOneWord()
    {
        // Act
        var result = Phonemizer.Phonemize("don't dog's dogs' well-known unfollowed 'tis");

        // Assert: apostrophes and hyphens stay inside the word; a later part of a compound has a secondary stress
        Assert.Equal(["don't", "dog's", "dogs'", "well-known", "unfollowed", "'tis"], result.Items.Select(i => i.Text));
        Assert.Equal("D OW1 N T", result.Items[0].Arpabet);
        Assert.Equal("D AO1 G Z", result.Items[1].Arpabet);
        Assert.Equal("D AO1 G Z", result.Items[2].Arpabet);
        Assert.Equal("W EH1 L N OW2 N", result.Items[3].Arpabet);
        Assert.Equal("AH0 N F AA1 L OW0 D", result.Items[4].Arpabet);
        Assert.Equal(PronunciationSource.Morphology, result.Items[4].Source);
        Assert.Empty(result.OovWords);
    }

    /// <summary>Proves the stress policy of hyphenated compounds: one primary stress on the first element and a secondary stress where a later element had a primary one, a small function word inside a compound is unstressed, a closed dictionary spelling is used as listed only when a part is not a word, and a word with a closed spelling of the same sounds takes the stress pattern of that spelling.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_HyphenatedCompounds_StressTheFirstPartAndReduceFunctionWords()
    {
        // Act
        var result = Phonemizer.Phonemize("a full-time job in a state-of-the-art day-to-day wi-fi battle-field self-evident twenty-one e-mail");

        // Assert: full-time has a closed dictionary entry (F UH1 L T AY2 M) but both parts are words, so the sounds are the parts' and the stress is the entry's
        Assert.Equal("F UH1 L T AY2 M", result.Items.Single(i => i.Text == "full-time").Arpabet);

        // Assert: of keeps its full vowel without stress and to is reduced inside a compound; the last part has the secondary stress
        Assert.Equal("S T EY1 T AH2 V DH AH0 AA2 R T", result.Items.Single(i => i.Text == "state-of-the-art").Arpabet);
        Assert.Equal("D EY1 T AH0 D EY2", result.Items.Single(i => i.Text == "day-to-day").Arpabet);

        // Assert: wi and fi are not words of their own, so the dictionary's closed spelling wifi is used as listed
        Assert.Equal("W AY1 F AY2", result.Items.Single(i => i.Text == "wi-fi").Arpabet);

        // Assert: the later part never has a primary stress (one voice would read two stressed words with a break between them)
        Assert.Equal("B AE1 T AH0 L F IY2 L D", result.Items.Single(i => i.Text == "battle-field").Arpabet);
        Assert.Equal("S EH1 L F EH2 V AH0 D AH0 N T", result.Items.Single(i => i.Text == "self-evident").Arpabet);
        Assert.Equal("T W EH1 N T IY0 W AH2 N", result.Items.Single(i => i.Text == "twenty-one").Arpabet);

        // Assert: a closed spelling that moves the stress to the second part (email: IY0 M EY1 L) is not followed
        Assert.Equal("IY1 M EY2 L", result.Items.Single(i => i.Text == "e-mail").Arpabet);
    }

    /// <summary>
    ///     Proves a single letter as the first element of a hyphenated compound is spoken by its letter name with the
    ///     compound's stress: the capital <i>A</i> that the dictionary's word <i>a</i> read as the article (<i>A-list</i>,
    ///     <i>A-frame</i>, <i>A-team</i>, <i>A-bomb</i>, <i>A-OK</i>, <i>A-game</i>, <i>A-side</i>, <i>A-Z</i>, <i>A-shaped</i>,
    ///     <i>A-listers</i>) and a lower-case <i>a-list</i>, while every letter <i>b</i> to <i>z</i> keeps the name it had
    ///     (<i>B-movie</i>, <i>T-shirt</i>, <i>X-ray</i>, <i>U-turn</i>, <i>C-section</i>, <i>Y-axis</i>, <i>e-mail</i>, <i>I-beam</i>),
    ///     the first element that is a word (<i>up-a-tree</i>, <i>mother-in-law</i>, <i>a-hunting</i> with the archaic prefix, the
    ///     interjection <i>a-ha</i> and the French <i>à-la-mode</i>, whose first element is the accented <i>à</i>) keeps the article, and the source stays the lexicon's.
    ///     Origin: word probe listening, kokoro-onnx-v1_0-en, voice am_adam, item 21 (<i>A-list</i> as <i>uh-list</i>).
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_SingleLetterFirstElement_IsTheLetterName()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var letterA = new Dictionary<string, string>
        {
            ["A-list"] = "EY1 L IH2 S T",
            ["a-list"] = "EY1 L IH2 S T",
            ["A-lister"] = "EY1 L IH2 S T ER0",
            ["A-listers"] = "EY1 L IH2 S T ER0 Z",
            ["A-frame"] = "EY1 F R EY2 M",
            ["A-team"] = "EY1 T IY2 M",
            ["A-bomb"] = "EY1 B AA2 M",
            ["A-OK"] = "EY1 OW2 K EY2",
            ["A-game"] = "EY1 G EY2 M",
            ["A-side"] = "EY1 S AY2 D",
            ["A-Z"] = "EY1 Z IY2",
            ["A-shaped"] = "EY1 SH EY2 P T",
            ["A-line"] = "EY1 L AY2 N",
        };

        // Act / Assert: the letter name, the compound's stress, the lexicon's source
        foreach (var (word, expected) in letterA)
        {
            var pronounced = pronouncer.Pronounce(word, null)!;
            Assert.Equal(expected, pronounced.Pronunciation.ToString());
            Assert.Equal(word == "A-listers" ? PronunciationSource.Morphology : PronunciationSource.Lexicon, pronounced.Source);
        }

        // Assert: every other letter is spoken as it was (the dictionary's word of the letter is the letter name), so only a changes
        var names = new Dictionary<char, string>
        {
            ['b'] = "B IY1",
            ['c'] = "S IY1",
            ['d'] = "D IY1",
            ['e'] = "IY1",
            ['f'] = "EH1 F",
            ['g'] = "JH IY1",
            ['h'] = "EY1 CH",
            ['i'] = "AY1",
            ['j'] = "JH EY1",
            ['k'] = "K EY1",
            ['l'] = "EH1 L",
            ['m'] = "EH1 M",
            ['n'] = "EH1 N",
            ['o'] = "OW1",
            ['p'] = "P IY1",
            ['q'] = "K Y UW1",
            ['r'] = "AA1 R",
            ['s'] = "EH1 S",
            ['t'] = "T IY1",
            ['u'] = "Y UW1",
            ['v'] = "V IY1",
            ['x'] = "EH1 K S",
            ['w'] = "D AH1 B AH0 L Y UW0",
            ['y'] = "W AY1",
            ['z'] = "Z IY1",
        };
        foreach (var (letter, name) in names)
        {
            // The same letter before a word the dictionary lists, with the first element read as the lexicon read it
            var compound = pronouncer.Pronounce($"{letter}-ray", null)!.Pronunciation.ToString();
            Assert.Equal($"{name} R EY2", compound);
        }

        foreach (var (word, expected) in new[]
        {
            ("B-movie", "B IY1 M UW2 V IY0"), ("T-shirt", "T IY1 SH ER2 T"), ("X-ray", "EH1 K S R EY2"), ("U-turn", "Y UW1 T ER2 N"),
            ("C-section", "S IY1 S EH2 K SH AH0 N"), ("Y-axis", "W AY1 AE2 K S AH0 S"), ("e-mail", "IY1 M EY2 L"), ("I-beam", "AY1 B IY2 M"),
            ("B-side", "B IY1 S AY2 D"),
        })
        {
            Assert.Equal(expected, pronouncer.Pronounce(word, null)!.Pronunciation.ToString());
        }

        // Assert: a first element that is not the letter keeps the article (the archaic prefix, the interjection, a middle a)
        foreach (var (word, expected) in new[]
        {
            ("a-hunting", "AH0 HH AH1 N T IH0 NG"), ("a-going", "AH0 G OW1 IH0 NG"), ("a-ha", "AH0 HH AA1"), ("A-ha", "AH0 HH AA1"),
            ("up-a-tree", "AH1 P AH0 T R IY2"), ("mother-in-law", "M AH1 DH ER0 IH0 N L AO2"),
            ("à-la-mode", "AH0 L AA1 M OW2 D"), ("À-la-carte", "AH0 L AA1 K AA2 R T"),
        })
        {
            Assert.Equal(expected, pronouncer.Pronounce(word, null)!.Pronunciation.ToString());
        }
    }

    /// <summary>Proves a hyphenated compound pronounced part by part, with the first element a single letter, is stressed on the letter in both renderings.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_ACompoundWithTheLetterA_IsStressedOnTheLetter()
    {
        // Act
        var result = Phonemizer.Phonemize("An A-list actor in a T-shirt.");

        // Assert
        Assert.Equal("EY1 L IH2 S T", result.Items.Single(i => i.Text == "A-list").Arpabet);
        Assert.Equal("T IY1 SH ER2 T", result.Items.Single(i => i.Text == "T-shirt").Arpabet);
        Assert.Empty(result.OovWords);
    }

    /// <summary>
    ///     Proves a French phrase written <c>X-à-Y</c> with the accented <c>à</c> in the middle is stressed on its last element
    ///     (the primary stress there, a secondary stress on the first element, the <c>à</c> unstressed): <i>tête-à-tête</i> in any
    ///     case and with a combining accent, its plural, <i>vis-à-vis</i>, <i>pied-à-terre</i>, <i>face-à-face</i>; while the unaccented
    ///     <i>tete-a-tete</i>, the English compounds with a middle <i>a</i> (<i>up-a-tree</i>), the other French phrases
    ///     (<i>cul-de-sac</i>, <i>coup-de-grâce</i>), the ordinary compounds (<i>well-known</i>, <i>mother-in-law</i>) and the words
    ///     whose accent is looked up (<i>café</i>, <i>naïve</i>, <i>résumé</i>, <i>façade</i>) are as they were.
    ///     Origin: word probe listening, kokoro-onnx-v1_0-en, voice am_adam, item 25 (<i>tête-à-tête</i> stressed on the first syllable).
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_FrenchPhraseWithAGrave_IsStressedOnTheLastElement()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var french = new (string Word, string Expected)[]
        {
            ("tête-à-tête", "T EH2 T AH0 T EH1 T"),
            ("Tête-à-tête", "T EH2 T AH0 T EH1 T"),
            ("TÊTE-À-TÊTE", "T EH2 T AH0 T EH1 T"),
            ("te\u0302te-a\u0300-te\u0302te", "T EH2 T AH0 T EH1 T"),
            ("tete-à-tete", "T EH2 T AH0 T EH1 T"),
            ("tête-à-têtes", "T EH2 T AH0 T EH1 T S"),
            ("vis-à-vis", "V IH2 S AH0 V IH1 S"),
            ("pied-à-terre", "P AY2 D AH0 T EH1 R AH0"),
            ("pied-à-terres", "P AY2 D AH0 T EH1 R AH0 Z"),
            ("face-à-face", "F EY2 S AH0 F EY1 S"),
        };
        var unchanged = new (string Word, string Expected)[]
        {
            ("tete-a-tete", "T EH1 T AH0 T EH2 T"),
            ("up-a-tree", "AH1 P AH0 T R IY2"),
            ("mother-in-law", "M AH1 DH ER0 IH0 N L AO2"),
            ("cul-de-sac", "K AH1 L D IY2 S AE2 K"),
            ("coup-de-grâce", "K UW1 D IY2 G R EY2 S"),
            ("well-known", "W EH1 L N OW2 N"),
            ("déjà-vu", "D IY1 JH AH0 V UW2"),
            ("café", "K AH0 F EY1"),
            ("naïve", "N AY2 IY1 V"),
            ("résumé", "R IH0 Z UW1 M"),
            ("façade", "F AH0 S AA1 D"),
        };

        // Act / Assert: the primary stress is in the last element only
        foreach (var (word, expected) in french)
        {
            var pronounced = pronouncer.Pronounce(word, null)!;
            Assert.Equal(expected, pronounced.Pronunciation.ToString());
            Assert.Equal(1, pronounced.Pronunciation.Phones.ToArray().Count(phone => phone.IsVowel && phone.Stress == 1));
            Assert.True(pronounced.ElementStarts is { Count: 2 }, word);
            Assert.True(LastPrimaryIndex(pronounced.Pronunciation) >= pronounced.ElementStarts[1], word);
        }

        // Assert: nothing else changes
        foreach (var (word, expected) in unchanged)
        {
            Assert.Equal(expected, pronouncer.Pronounce(word, null)!.Pronunciation.ToString());
        }
    }

    /// <summary>Proves a French phrase in a sentence is stressed on its last element and the rest of the sentence is untouched.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_AFrenchPhraseInASentence_IsStressedOnItsLastElement()
    {
        // Act
        var result = Phonemizer.Phonemize("They had a tête-à-tête over coffee, vis-à-vis the fire.");

        // Assert
        Assert.Equal("T EH2 T AH0 T EH1 T", result.Items.Single(i => i.Text == "tête-à-tête").Arpabet);
        Assert.Equal("V IH2 S AH0 V IH1 S", result.Items.Single(i => i.Text == "vis-à-vis").Arpabet);
        Assert.Equal("K AA1 F IY0", result.Items.Single(i => i.Text == "coffee").Arpabet);
        Assert.Empty(result.OovWords);
    }

    /// <summary>Proves a bare digit string is spoken digit by digit, one item per digit.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_BareDigits_AreSpokenOneByOne()
    {
        // Act
        var result = Phonemizer.Phonemize("42");

        // Assert
        Assert.Equal(["F AO1 R", "T UW1"], result.Items.Select(i => i.Arpabet));
        Assert.All(result.Items, i => Assert.Equal(PronunciationSource.Digits, i.Source));
    }

    /// <summary>Proves an unknown word is never silent: it is pronounced, flagged out of vocabulary and reported once.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_UnknownWord_IsFlaggedAndReported()
    {
        // Act
        var result = Phonemizer.Phonemize("Zorblax met Zorblax");

        // Assert
        Assert.True(result.Items[0].Oov);
        Assert.NotEmpty(result.Items[0].Phones);
        Assert.False(result.Items[1].Oov);
        Assert.Equal(["Zorblax"], result.OovWords);
    }

    /// <summary>Proves a token that cannot be pronounced is kept as an unsupported item and reported, never dropped.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_UnsupportedTokens_AreKeptAndReported()
    {
        // Act
        var result = Phonemizer.Phonemize("Hi 😀 there 日本 and #");

        // Assert
        Assert.Equal(["Hi", "😀", "there", "日本", "and", "#"], result.Items.Select(i => i.Text));
        Assert.Equal(["😀", "日本", "#"], result.UnsupportedTokens);
        Assert.All(result.Items.Where(i => i.Kind == PhonemizedItemKind.Unsupported), i =>
        {
            Assert.Empty(i.Phones);
            Assert.Equal(PronunciationSource.None, i.Source);
        });
    }

    /// <summary>
    ///     Proves a word with a typographic ligature (<i>ﬁre</i>, <i>ﬂow</i>) or a Latin letter that has no decomposition
    ///     (<i>æ</i>, <i>œ</i>, <i>ø</i>, <i>ł</i>, <i>đ</i>, <i>þ</i>) is folded to its transliteration, pronounced as that word, and never
    ///     dropped or reported: the flagged <i>manœuvring</i> is <i>manoeuvring</i> (the British spelling rule), and <i>Œdipus</i>,
    ///     <i>oﬃce</i>, <i>Ærial</i>, <i>Øre</i>, <i>łow</i>, <i>Đavid</i> and <i>Þor</i> have the pronunciation of their folded spelling, with the
    ///     written text kept as the item's text; the letters that the folding already reached (<i>café</i>, <i>naïve</i>, <i>maß</i>,
    ///     <i>Zoë</i>) are unchanged; and a letter outside the Latin alphabet (Greek, Cyrillic) is still unsupported and reported.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-4 row 2.
    /// </summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_LigaturesAndLettersWithoutDecomposition_AreFoldedAndNeverDropped()
    {
        // Arrange: the written spelling and the spelling it folds to
        var pairs = new (string Written, string Folded)[]
        {
            ("manœuvring", "manoeuvring"),
            ("scarabæus", "scarabaeus"),
            ("scarabæi", "scarabaei"),
            ("Encyclopædia", "Encyclopaedia"),
            ("antennæ", "antennae"),
            ("Œdipus", "Oedipus"),
            ("ﬁre", "fire"),
            ("ﬂow", "flow"),
            ("oﬃce", "office"),
            ("Ærial", "Aerial"),
            ("Øre", "Ore"),
            ("łow", "low"),
            ("Đavid", "David"),
            ("Þor", "Thor"),
            ("maß", "mass"),
            ("café", "cafe"),
            ("naïve", "naive"),
            ("Zoë", "Zoe"),
        };

        // Act / Assert: the same pronunciation as the folded word, the written text kept, nothing unsupported
        foreach (var (written, folded) in pairs)
        {
            var result = Phonemizer.Phonemize(written);
            var item = Assert.Single(result.Items);
            Assert.Equal(PhonemizedItemKind.Word, item.Kind);
            Assert.Equal(written, item.Text);
            Assert.NotEqual(PronunciationSource.None, item.Source);
            Assert.Equal(Assert.Single(Phonemizer.Phonemize(folded).Items).Arpabet, item.Arpabet);
            Assert.Empty(result.UnsupportedTokens);
        }

        // Assert: the flagged word keeps its place in a sentence, the British spelling rule reads the folded one, and plain oe and ae words are untouched
        var sentence = Phonemizer.Phonemize("The regiment is manœuvring out in the county.");
        var maneuvering = Assert.Single(sentence.Items, i => i.Text == "manœuvring");
        Assert.Equal(PronunciationSource.Morphology, maneuvering.Source);
        Assert.Equal(CmuLexicon.Default.Lookup("maneuvering")[0].ToString(), maneuvering.Arpabet);
        Assert.Empty(sentence.UnsupportedTokens);
        Assert.All(new[] { "poem", "aesthetic", "does" }, word => Assert.Equal(PronunciationSource.Lexicon, Assert.Single(Phonemizer.Phonemize(word).Items).Source));

        // Assert: a letter outside the Latin alphabet is still reported (never silent) and keeps its place
        var foreign = Phonemizer.Phonemize("a \u03B4 b \u043C\u0438\u0440");
        Assert.Equal(["\u03B4", "\u043C\u0438\u0440"], foreign.UnsupportedTokens);
        Assert.Equal(4, foreign.Items.Count);
    }

    /// <summary>Proves a presentation ligature (<i>ﬁ</i>, <i>ﬂ</i>) is a letter of the word it is in: <i>ﬁre</i> is one word token, not an unsupported run and a word.</summary>
    [Fact]
    public void WordTokenizer_Tokenize_PresentationLigature_IsALetterOfTheWord()
    {
        // Arrange
        var spoken = SpokenText.Build("The ﬁre and ﬂow \u2122", null);

        // Act
        var tokens = WordTokenizer.Tokenize(spoken, CmuLexicon.Default);

        // Assert: four words and the unsupported trademark sign
        Assert.Equal(["The", "ﬁre", "and", "ﬂow", "\u2122"], tokens.Select(t => spoken.Text.Substring(t.Start, t.Length)));
        Assert.Equal([TokenKind.Word, TokenKind.Word, TokenKind.Word, TokenKind.Word, TokenKind.Unsupported], tokens.Select(t => t.Kind));
    }

    /// <summary>Proves a word with a diacritic is looked up without it.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_Diacritics_AreFoldedForLookup()
    {
        // Act
        var accented = Phonemizer.Phonemize("café");
        var plain = Phonemizer.Phonemize("cafe");

        // Assert
        Assert.Equal(plain.Items[0].Arpabet, accented.Items[0].Arpabet);
        Assert.Equal("café", accented.Items[0].Text);
    }

    /// <summary>Proves malformed or out-of-range annotations are ignored rather than corrupting the result.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_AnnotationOutsideTheText_IsIgnored()
    {
        // Act: a replacement that runs past the end of the text, and a reading id of the wrong shape
        var result = Phonemizer.Phonemize("cat", [Norm(0, 50, "dog"), Reading(0, 3, "NOT A READING")]);

        // Assert
        Assert.Equal("K AE1 T", Assert.Single(result.Items).Arpabet);
    }

    /// <summary>Proves null text is rejected.</summary>
    [Fact]
    public void EnglishPhonemizer_Phonemize_NullText_Throws()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => Phonemizer.Phonemize(null!));
        Assert.Throws<ArgumentNullException>(() => Phonemizer.Phonemize(null!, []));
    }

    /// <summary>Proves the words, punctuation, digits and unsupported runs of a text are classified and the audio-tag placeholder is skipped.</summary>
    [Fact]
    public void WordTokenizer_Tokenize_WordsPunctuationDigitsAndUnsupportedRuns_AreClassified()
    {
        // Arrange
        var spoken = SpokenText.Build("Wait... don't well-known 42 \U0001F600 \uFFFC go!", null);

        // Act
        var tokens = WordTokenizer.Tokenize(spoken, CmuLexicon.Default);

        // Assert: apostrophes and hyphens stay inside a word, a run of one mark is one token, the placeholder is skipped
        Assert.Equal(
            ["Wait", "...", "don't", "well-known", "42", "\U0001F600", "go", "!"],
            tokens.Select(t => spoken.Text.Substring(t.Start, t.Length)));
        Assert.Equal(
            [TokenKind.Word, TokenKind.Punctuation, TokenKind.Word, TokenKind.Word, TokenKind.Digits, TokenKind.Unsupported, TokenKind.Word, TokenKind.Punctuation],
            tokens.Select(t => t.Kind));
    }

    /// <summary>Proves a hyphen whose neighbors are both replacement text (the groups of a phone number, each replaced on its own) ends the word and is a punctuation token, while the hyphen of a compound, or one with an original neighbor, stays inside the word.</summary>
    [Fact]
    public void WordTokenizer_Tokenize_HyphenBetweenTwoReplacements_IsPunctuationNotACompoundJoint()
    {
        // Arrange: "555-0147" with both groups replaced; "COVID-19" with the number replaced; "twelve-year-old" untouched
        var phone = SpokenText.Build("555-0147", [Norm(0, 3, "five five five"), Norm(4, 4, "zero one four seven")]);
        var covid = SpokenText.Build("COVID-19", [Norm(6, 2, "nineteen")]);
        var compound = SpokenText.Build("twelve-year-old", null);

        // Act
        var phoneTokens = WordTokenizer.Tokenize(phone, CmuLexicon.Default);
        var covidTokens = WordTokenizer.Tokenize(covid, CmuLexicon.Default);
        var compoundTokens = WordTokenizer.Tokenize(compound, CmuLexicon.Default);

        // Assert: the hyphen is a token of its own between the groups; the other two stay one word each
        Assert.Equal(["five", "five", "five", "-", "zero", "one", "four", "seven"], phoneTokens.Select(t => phone.Text.Substring(t.Start, t.Length)));
        Assert.Equal(TokenKind.Punctuation, phoneTokens[3].Kind);
        Assert.Equal([TokenKind.Word], covidTokens.Select(t => t.Kind));
        Assert.Equal([TokenKind.Word], compoundTokens.Select(t => t.Kind));
    }

    /// <summary>Proves a leading apostrophe belongs to a word only when the dictionary lists it that way, and otherwise is a quote mark.</summary>
    [Fact]
    public void WordTokenizer_Tokenize_LeadingApostrophe_IsPartOfAWordOnlyWhenTheDictionaryListsIt()
    {
        // Act
        var tis = WordTokenizer.Tokenize(SpokenText.Build("'tis", null), CmuLexicon.Default);
        var quoted = WordTokenizer.Tokenize(SpokenText.Build("'hello'", null), CmuLexicon.Default);

        // Assert
        Assert.Equal([TokenKind.Word], tis.Select(t => t.Kind));
        Assert.Equal([TokenKind.Punctuation, TokenKind.Word, TokenKind.Punctuation], quoted.Select(t => t.Kind));
    }

    /// <summary>Proves the spoken text applies a replacement to its span, speaks a spelled replacement letter by letter, and ignores an annotation that does not fit the text.</summary>
    [Fact]
    public void WordTokenizer_Tokenize_ReplacementsAndSpelledLetters_AreAppliedAndBadAnnotationsIgnored()
    {
        // Act
        var replaced = SpokenText.Build("Dr. Smith", [Norm(0, 3, "Doctor")]);
        var outside = SpokenText.Build("cat", [Norm(0, 50, "dog")]);
        var spelled = SpokenText.Build("FBI's", [Spell(0, 3, "F B I")]);
        var letters = WordTokenizer.Tokenize(spelled, CmuLexicon.Default);

        // Assert: the replacement is spoken in place of the span; an out-of-range annotation changes nothing
        Assert.Equal("Doctor Smith", replaced.Text);
        Assert.Equal("cat", outside.Text);

        // Assert: one letter token per spelled letter, then the clitic that the replacement boundary cut off
        Assert.Equal([TokenKind.Letter, TokenKind.Letter, TokenKind.Letter, TokenKind.Clitic], letters.Select(t => t.Kind));
    }

    /// <summary>Proves the dictionary's first variant is the default except that the comparative of an adjective in <c>ng</c> takes the variant with the velar stop (<i>stronger</i> is listed with and without it), while an agentive does not.</summary>
    [Fact]
    public void WordPronouncer_Pronounce_ComparativeInNg_TakesTheVariantWithTheVelarStop()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var stronger = pronouncer.Pronounce("stronger", null);
        var singer = pronouncer.Pronounce("singer", null);

        // Assert: both come from the dictionary; the adjective has the stop, the agentive does not
        Assert.Equal((PronunciationSource.Lexicon, "S T R AO1 NG G ER0"), (stronger!.Source, stronger.Pronunciation.ToString()));
        Assert.Equal((PronunciationSource.Lexicon, "S IH1 NG ER0"), (singer!.Source, singer.Pronunciation.ToString()));
    }

    /// <summary>Proves each source of the priority list is used in order and reported: the reading, the dictionary's first variant, the morphology rules, a productive prefix, and the letter-to-sound model last.</summary>
    [Fact]
    public void WordPronouncer_Pronounce_ByPriority_ReportsTheSourceUsed()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var reading = pronouncer.Pronounce("record", "record.noun");
        var listed = pronouncer.Pronounce("record", null);
        var derived = pronouncer.Pronounce("unfollowed", null);
        var guessed = pronouncer.Pronounce("Zorblax", null);

        // Assert: the reading beats the dictionary, which beats the rules, which beat the model
        Assert.Equal((PronunciationSource.Reading, "R EH1 K ER0 D"), (reading!.Source, reading.Pronunciation.ToString()));
        Assert.Equal((PronunciationSource.Lexicon, "R AH0 K AO1 R D"), (listed!.Source, listed.Pronunciation.ToString()));
        Assert.Equal((PronunciationSource.Morphology, "AH0 N F AA1 L OW0 D"), (derived!.Source, derived.Pronunciation.ToString()));
        Assert.Equal(PronunciationSource.LetterToSound, guessed!.Source);
        Assert.True(guessed.Pronunciation.Count > 0);
    }

    /// <summary>Proves a productive prefix on a known word is pronounced as prefix plus word, and a word that merely begins like a prefix is left to the dictionary.</summary>
    [Fact]
    public void WordPronouncer_Pronounce_ProductivePrefix_IsPrefixPlusKnownWord()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var prefixed = pronouncer.Pronounce("unfollow", null);
        var real = pronouncer.Pronounce("under", null);

        // Assert
        Assert.NotNull(prefixed);
        Assert.Equal(PronunciationSource.Morphology, prefixed.Source);
        Assert.StartsWith("AH0 N F AA1 L", prefixed.Pronunciation.ToString(), StringComparison.Ordinal);
        Assert.Equal(PronunciationSource.Lexicon, real!.Source);
    }

    /// <summary>
    ///     Proves the prefix <i>re</i> has its full vowel with a secondary stress before a known word that begins with a consonant and
    ///     that the dictionary lacks (<i>recontainment</i>, <i>refiring</i>), and nothing else changes: a word the dictionary lists
    ///     (<i>rebuild</i>), a word whose remainder begins with a vowel (<i>reanimating</i>), the hyphenated forms, another prefix
    ///     (<i>unfollow</i>) and a word whose remainder is unknown.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_RePrefixOnAKnownWordTheDictionaryLacks_HasTheFullVowel()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var recontainment = pronouncer.Pronounce("recontainment", null);
        var refiring = pronouncer.Pronounce("refiring", null);
        var rebuild = pronouncer.Pronounce("rebuild", null);
        var reanimating = pronouncer.Pronounce("reanimating", null);
        var hyphenated = pronouncer.Pronounce("re-firing", null);
        var preprinted = pronouncer.Pronounce("pre-printed", null);
        var reenter = pronouncer.Pronounce("re-enter", null);
        var unfollow = pronouncer.Pronounce("unfollow", null);
        var unknown = pronouncer.Pronounce("re" + "xyz", null);

        // Assert: the prefix is the full vowel with a secondary stress before a consonant, and the remainder keeps its stress
        Assert.Equal("R IY2 K AH0 N T EY1 N M AH0 N T", recontainment!.Pronunciation.ToString());
        Assert.Equal("R IY2 F AY1 R IH0 NG", refiring!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Morphology, refiring.Source);

        // Assert: the hyphenated pre- and re- keep the full vowel with a secondary stress before a consonant (pre-printed: P R IY2 ...), and not before a vowel (re-enter)
        Assert.Equal("R IY2 F AY1 R IH0 NG", hyphenated!.Pronunciation.ToString());
        Assert.StartsWith("P R IY2 P R IH1 N", preprinted!.Pronunciation.ToString(), StringComparison.Ordinal);
        Assert.StartsWith("R IY0 EH1 N", reenter!.Pronunciation.ToString(), StringComparison.Ordinal);

        // Assert: a listed word, a vowel after the prefix, another prefix and an unknown remainder are as before
        Assert.Equal("R IY0 B IH1 L D", rebuild!.Pronunciation.ToString());
        Assert.Equal("R IY0 AE2 N AH0 M EY1 T IH0 NG", reanimating!.Pronunciation.ToString());
        Assert.StartsWith("AH0 N F AA1 L", unfollow!.Pronunciation.ToString(), StringComparison.Ordinal);
        Assert.Equal(PronunciationSource.LetterToSound, unknown!.Source);
    }

    /// <summary>Proves diacritics are folded for lookup, a hyphenated compound has its first part stressed and a secondary stress on the later ones, a small function word inside it is unstressed, and text that is no word has no pronunciation.</summary>
    [Fact]
    public void WordPronouncer_Pronounce_DiacriticsCompoundsAndNonWords_FollowTheDocumentedRules()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var accented = pronouncer.Pronounce("café", null);
        var plain = pronouncer.Pronounce("cafe", null);
        var fullTime = pronouncer.Pronounce("full-time", null);
        var stateOfTheArt = pronouncer.Pronounce("state-of-the-art", null);
        var wifi = pronouncer.Pronounce("wi-fi", null);
        var notAWord = pronouncer.Pronounce("日本", null);

        // Assert
        Assert.Equal(plain!.Pronunciation.ToString(), accented!.Pronunciation.ToString());
        Assert.Equal("F UH1 L T AY2 M", fullTime!.Pronunciation.ToString());
        Assert.Equal(3, fullTime.CompoundBreak);
        Assert.Equal("S T EY1 T AH2 V DH AH0 AA2 R T", stateOfTheArt!.Pronunciation.ToString());
        Assert.Equal([4, 6, 8], stateOfTheArt.ElementStarts);
        Assert.Equal("W AY1 F AY2", wifi!.Pronunciation.ToString());
        Assert.Null(notAWord);
    }

    /// <summary>
    ///     Proves a correction of the reviewed table beats the dictionary's own entry of the word: the dictionary lists
    ///     <i>nobly</i> with the vowel of <i>knobbly</i>, the correction has the vowel of <i>noble</i>, and a pronouncer
    ///     with no corrections still returns the dictionary's entry.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_LexiconCorrection_BeatsTheDictionaryEntry()
    {
        // Arrange
        var corrected = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var uncorrected = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));

        // Act
        var nobly = corrected.Pronounce("nobly", null);
        var noble = corrected.Pronounce("noble", null);
        var dictionary = uncorrected.Pronounce("nobly", null);
        var ordinary = corrected.Pronounce("battle", null);

        // Assert: the stem's vowel (as in noble) instead of the dictionary's, from the lexicon step of the priority list
        Assert.Equal("N OW1 B L IY0", nobly!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Lexicon, nobly.Source);
        Assert.Equal("N OW1 B AH0 L", noble!.Pronunciation.ToString());
        Assert.Equal("N AA1 B L IY0", dictionary!.Pronunciation.ToString());
        Assert.Equal("B AE1 T AH0 L", ordinary!.Pronunciation.ToString());
    }

    /// <summary>
    ///     Proves the reviewed additions pronounce words the dictionary lacks that the letter-to-sound model gets wrong
    ///     (<i>agave</i> a-GAH-vee, <i>aquiver</i> with the vowel of <i>quiver</i>, <i>papyrus</i> pa-PY-rus and its
    ///     Latin plural, with its plural and possessive derived from the added stem by the morphology), from the lexicon
    ///     step of the priority list, and that a pronouncer with no additions falls back to the letter-to-sound model for
    ///     them.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_LexiconAddition_PronouncesAWordTheDictionaryLacks()
    {
        // Arrange
        var added = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var none = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, additions: LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));

        // Act
        var agave = added.Pronounce("agave", null);
        var aquiver = added.Pronounce("aquiver", null);
        var guessed = none.Pronounce("agave", null);
        var papyrus = added.Pronounce("papyrus", null);
        var papyri = added.Pronounce("papyri", null);
        var papyruses = added.Pronounce("papyruses", null);
        var possessive = added.Pronounce("papyrus's", null);
        var papyrusGuessed = none.Pronounce("papyrus", null);

        // Assert
        Assert.Equal("AH0 G AA1 V IY0", agave!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Lexicon, agave.Source);
        Assert.Equal("AH0 K W IH1 V ER0", aquiver!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.LetterToSound, guessed!.Source);
        Assert.Equal("P AH0 P AY1 R AH0 S", papyrus!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Lexicon, papyrus.Source);
        Assert.Equal("P AH0 P AY1 R AY2", papyri!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Lexicon, papyri.Source);
        Assert.Equal("P AH0 P AY1 R AH0 S IH0 Z", papyruses!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Morphology, papyruses.Source);
        Assert.Equal("P AH0 P AY1 R AH0 S IH0 Z", possessive!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Morphology, possessive.Source);
        Assert.Equal(PronunciationSource.LetterToSound, papyrusGuessed!.Source);
    }

    /// <summary>
    ///     Proves a reviewed correction applies wherever the corrected word is a stem the pronouncer builds a longer word
    ///     from, not only when it is read on its own: the dictionary lists <i>animating</i> with a final <c>G</c> sound (the
    ///     only <i>-ing</i> word of the dictionary that has it), the correction removes it, and <i>reanimating</i>, the same
    ///     stem under another prefix and the hyphenated <i>re-animating</i>, which are built from that entry, lose it too; a
    ///     pronouncer with no corrections still has the dictionary's <c>G</c> in all of them. Prefixed words of an uncorrected
    ///     stem, including a stem that really has <c>NG G</c> (<i>finger</i>), and the earlier correction (<i>nobly</i>) are
    ///     unchanged.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, SCP-049, flags-3 row 7.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_PrefixedWord_UsesTheCorrectedStem()
    {
        // Arrange
        var corrected = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var uncorrected = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));
        string Pron(WordPronouncer pronouncer, string word) => pronouncer.Pronounce(word, null)!.Pronunciation.ToString();

        // Act
        var listed = CmuLexicon.Default.Lookup("animating")[0].ToString();

        // Assert: the dictionary entry is the one with the extra G, and the corrected word and its prefixed forms do not have it
        Assert.Equal("AE2 N AH0 M EY1 T IH0 NG G", listed);
        Assert.Equal("AE2 N AH0 M EY1 T IH0 NG", Pron(corrected, "animating"));
        Assert.Equal("R IY0 AE2 N AH0 M EY1 T IH0 NG", Pron(corrected, "reanimating"));
        Assert.Equal("AH0 N AE2 N AH0 M EY1 T IH0 NG", Pron(corrected, "un" + "animating"));
        Assert.EndsWith("AE2 N AH0 M EY1 T IH0 NG", Pron(corrected, "re-animating"), StringComparison.Ordinal);
        Assert.EndsWith("NG G", Pron(uncorrected, "reanimating"), StringComparison.Ordinal);

        // Assert: a word built from an uncorrected dictionary stem is exactly the prefix and the dictionary's entry of the stem
        foreach (var (written, prefix, stem) in new[] { ("un", "AH0 N", "animated"), ("un", "AH0 N", "finger"), ("re", "R IY2", "hunger"), ("re", "R IY2", "building"), ("un", "AH0 N", "following") })
        {
            var word = written + stem;
            var expected = CmuLexicon.Default.Contains(word) ? CmuLexicon.Default.Lookup(word)[0].ToString() : $"{prefix} {CmuLexicon.Default.Lookup(stem)[0]}";
            Assert.Equal(expected, Pron(corrected, word));
        }

        Assert.EndsWith("NG G ER0", Pron(corrected, "re" + "hunger"), StringComparison.Ordinal);
        Assert.Equal("N OW1 B L IY0", Pron(corrected, "nobly"));
    }

    /// <summary>
    ///     Proves the clipped common word <i>mic</i>, which the dictionary lists as the name <i>Mick</i>, is read like
    ///     <i>mike</i> in every form (the correction for the word, the plural and the possessive derived from the correction by
    ///     the morphology, the one verb form <i>mic'd</i> an addition because the morphology would give the contraction, the case of
    ///     the first letter free), and that the name <i>Mick</i>, <i>Mickey</i>, the headword
    ///     <i>mike</i> and the words that merely begin with the letters are unchanged.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, SCP-049, flags-3 row 10.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_ClippedWordMic_IsReadLikeMikeInEveryForm()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var forms = new[] { "mic", "Mic", "MIC", "mics", "mic's", "mic\u2019s", "mic'd" }.Select(w => pronouncer.Pronounce(w, null)!.Pronunciation.ToString()).ToArray();
        var controls = new[] { "mick", "Mick", "mickey", "Mickey's", "mike", "microphone", "microwave", "mice" }.Select(w => pronouncer.Pronounce(w, null)!.Pronunciation.ToString()).ToArray();

        // Assert: the common word, in every form, has the vowel of mike
        Assert.Equal(["M AY1 K", "M AY1 K", "M AY1 K", "M AY1 K S", "M AY1 K S", "M AY1 K S", "M AY1 K T"], forms);

        // Assert: the controls keep their dictionary pronunciations (the name and the others are distinct headwords)
        Assert.Equal(CmuLexicon.Default.Lookup("mick")[0].ToString(), controls[0]);
        Assert.Equal("M IH1 K", controls[0]);
        Assert.Equal("M IH1 K", controls[1]);
        Assert.Equal("M IH1 K IY0", controls[2]);
        Assert.Equal("M IH1 K IY0 Z", controls[3]);
        Assert.Equal("M AY1 K", controls[4]);
        Assert.Equal(CmuLexicon.Default.Lookup("microphone")[0].ToString(), controls[5]);
        Assert.Equal(CmuLexicon.Default.Lookup("microwave")[0].ToString(), controls[6]);
        Assert.Equal(CmuLexicon.Default.Lookup("mice")[0].ToString(), controls[7]);
    }

    /// <summary>
    ///     Proves the reviewed corrections of <i>vehicle</i> (the dictionary lists the noun with the <c>h</c> first and without it
    ///     second, and the possessive and the plural possessive only with it, the latter with a wrong vowel) speak the noun
    ///     without the <c>h</c> in the word and its three other forms, from the lexicon step of the priority list, while the
    ///     adjective <i>vehicular</i>, which keeps the <c>h</c>, and the other words with a non-initial <c>h</c> are the
    ///     dictionary's, and a pronouncer with no corrections still has the <c>h</c>.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-5 row 5.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_VehicleCorrections_DropTheHInEveryFormAndLeaveRelatedWordsAlone()
    {
        // Arrange
        var corrected = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var uncorrected = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));

        // Act
        var forms = new[] { "vehicle", "Vehicle", "vehicles", "vehicle's", "vehicle\u2019s", "vehicles'" }.Select(w => corrected.Pronounce(w, null)!).ToArray();
        var dictionary = new[] { "vehicle", "vehicles", "vehicle's", "vehicles'" }.Select(w => uncorrected.Pronounce(w, null)!.Pronunciation.ToString()).ToArray();
        var controls = new[] { "vehicular", "vehement", "behemoth", "prohibit", "vehemently" }.Select(w => corrected.Pronounce(w, null)!).ToArray();

        // Assert: no h in the noun, in any form, from the reviewed table
        Assert.Equal(["V IY1 IH0 K AH0 L", "V IY1 IH0 K AH0 L", "V IY1 IH0 K AH0 L Z", "V IY1 IH0 K AH0 L Z", "V IY1 IH0 K AH0 L Z", "V IY1 IH0 K AH0 L Z"], forms.Select(w => w.Pronunciation.ToString()));
        Assert.All(forms, w => Assert.Equal(PronunciationSource.Lexicon, w.Source));

        // Assert: the dictionary's own variants are still there (the correction is its second variant), the first with the h
        Assert.Equal(["V IY1 HH IH0 K AH0 L", "V IY1 HH IH0 K AH0 L Z", "V IY1 HH IH0 K AH0 L Z", "V EH1 HH IH0 K AH0 L Z"], dictionary);
        Assert.Contains(CmuLexicon.Default.Lookup("vehicle"), p => p.ToString() == "V IY1 IH0 K AH0 L");

        // Assert: the words that keep the h are the dictionary's
        Assert.Equal("V IY0 HH IH1 K Y AH0 L ER0", controls[0].Pronunciation.ToString());
        Assert.All(controls, (w, i) => Assert.Equal(CmuLexicon.Default.Lookup(new[] { "vehicular", "vehement", "behemoth", "prohibit", "vehemently" }[i])[0].ToString(), w.Pronunciation.ToString()));
    }

    /// <summary>
    ///     Proves the reviewed additions of <i>vtol</i> and <i>eVTOL</i> (acronyms read as words, which an unknown word written in
    ///     capitals would otherwise be spelled letter by letter) are read VEE-tol in the word and its forms, the plural and the
    ///     possessive of <i>VTOL</i> and the forms of <i>eVTOL</i> being derived from the added stem by the morphology, while a pronouncer with no additions still spells <i>VTOL</i> and guesses the mixed-case <i>eVTOL</i>, and the
    ///     other unlisted capitals (<i>VSTOL</i>, <i>USGS</i>) are still spelled and the listed <i>STOL</i> and <i>TOL</i> are the
    ///     dictionary's.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-7 row 4.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_VtolAdditions_AreReadLikeAWordInEveryForm()
    {
        // Arrange
        var added = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var none = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, additions: LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));

        // Act
        var vtol = new[] { "VTOL", "vtol", "VTOL's", "VTOL\u2019s" }.Select(w => added.Pronounce(w, null)!).ToArray();
        var plural = added.Pronounce("VTOLs", null)!;
        var evtol = new[] { "eVTOL", "evtol" }.Select(w => added.Pronounce(w, null)!).ToArray();
        var evtolForms = new[] { "eVTOLs", "eVTOL's" }.Select(w => added.Pronounce(w, null)!).ToArray();
        var spelled = none.Pronounce("VTOL", null)!;
        var guessed = none.Pronounce("eVTOL", null)!;
        var controls = new[] { "VSTOL", "USGS", "STOL", "TOL" }.Select(w => added.Pronounce(w, null)!).ToArray();

        // Assert: VEE-tol, from the lexicon step of the priority list
        Assert.Equal(["V IY1 T AA2 L", "V IY1 T AA2 L", "V IY1 T AA2 L Z", "V IY1 T AA2 L Z"], vtol.Select(w => w.Pronunciation.ToString()));
        Assert.All(vtol.Take(2), w => Assert.Equal(PronunciationSource.Lexicon, w.Source));
        Assert.All(vtol.Skip(2), w => Assert.Equal(PronunciationSource.Morphology, w.Source));
        Assert.Equal("V IY1 T AA2 L Z", plural.Pronunciation.ToString());
        Assert.Equal(["IY2 V IY1 T AA2 L", "IY2 V IY1 T AA2 L"], evtol.Select(w => w.Pronunciation.ToString()));
        Assert.Equal(["IY2 V IY1 T AA2 L Z", "IY2 V IY1 T AA2 L Z"], evtolForms.Select(w => w.Pronunciation.ToString()));
        Assert.All(evtol, w => Assert.Equal(PronunciationSource.Lexicon, w.Source));
        Assert.All(evtolForms, w => Assert.Equal(PronunciationSource.Morphology, w.Source));

        // Assert: without the additions VTOL is spelled and the mixed-case eVTOL is guessed (the faults that were heard)
        Assert.Equal("V IY1 T IY1 OW1 EH1 L", spelled.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Spelled, spelled.Source);
        Assert.Equal(PronunciationSource.LetterToSound, guessed.Source);

        // Assert: the other capitals are unchanged: spelled when unlisted, the dictionary's when listed
        Assert.Equal(PronunciationSource.Spelled, controls[0].Source);
        Assert.Equal(PronunciationSource.Spelled, controls[1].Source);
        Assert.Equal(CmuLexicon.Default.Lookup("stol")[0].ToString(), controls[2].Pronunciation.ToString());
        Assert.Equal(CmuLexicon.Default.Lookup("tol")[0].ToString(), controls[3].Pronunciation.ToString());
    }

    /// <summary>
    ///     Proves the reviewed additions <i>succubi</i> and <i>incubi</i> (Latin plurals the dictionary lacks, which the
    ///     letter-to-sound model stressed after the first syllable, suh-KOO-bee) are read SUCK-yuh-by and IN-cue-by with the final
    ///     <c>AY2</c> that the dictionary writes in <i>stimuli</i> and <i>nuclei</i>, from the lexicon step of the priority list,
    ///     in any case of the first letter, while a pronouncer with no additions guesses them, and the singulars (which the
    ///     dictionary lacks too and which the model already read right for <i>succubus</i>), and the dictionary's own Latin
    ///     plurals (<i>cacti</i>, <i>fungi</i>, <i>alumni</i>, <i>stimuli</i>, <i>nuclei</i>) and the addition <i>papyri</i> are unchanged.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-7 row 8.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_LatinPluralAdditions_AreStressedOnTheFirstSyllable()
    {
        // Arrange
        var added = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var none = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, additions: LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));

        // Act
        var succubi = new[] { "succubi", "Succubi" }.Select(w => added.Pronounce(w, null)!).ToArray();
        var incubi = added.Pronounce("incubi", null)!;
        var guessed = new[] { "succubi", "incubi" }.Select(w => none.Pronounce(w, null)!).ToArray();
        var singulars = new[] { "succubus", "incubus" }.Select(w => added.Pronounce(w, null)!).ToArray();
        var listed = new[] { "cacti", "fungi", "alumni", "stimuli", "nuclei", "papyri" };

        // Assert: the first syllable is stressed and the ending is the dictionary's own -i, from the reviewed table
        Assert.All(succubi, w => Assert.Equal("S AH1 K Y AH0 B AY2", w.Pronunciation.ToString()));
        Assert.All(succubi, w => Assert.Equal(PronunciationSource.Lexicon, w.Source));
        Assert.Equal("IH1 N K Y AH0 B AY2", incubi.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Lexicon, incubi.Source);

        // Assert: without the additions the model guesses the stress on the second syllable
        Assert.All(guessed, w => Assert.Equal(PronunciationSource.LetterToSound, w.Source));
        Assert.Equal("S UW0 K UW1 B IY0", guessed[0].Pronunciation.ToString());

        // Assert: the singulars are unchanged (the model's guess; the stress of incubus is recorded in the design text, not changed)
        Assert.All(singulars, w => Assert.Equal(PronunciationSource.LetterToSound, w.Source));
        Assert.Equal("S AH1 K Y AH0 B AH0 S", singulars[0].Pronunciation.ToString());

        // Assert: the dictionary's own Latin plurals and the earlier addition are unchanged
        foreach (var word in listed.Take(5))
        {
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), added.Pronounce(word, null)!.Pronunciation.ToString());
        }

        Assert.Equal("P AH0 P AY1 R AY2", added.Pronounce("papyri", null)!.Pronunciation.ToString());
    }

    /// <summary>
    ///     Proves the reviewed correction of <i>Zhu</i> (the dictionary lists the name as <c>ZH UW1</c>, a voiced fricative; the
    ///     standard English approximation of the pinyin <i>zh</i> is <c>JH</c>, as in the BBC guides that render <i>Zhou</i> as
    ///     <i>Joe</i>) is read <c>JH UW1</c> in the word, in any case of the letters (the table is not case sensitive, so the
    ///     lower-case word follows), and with the possessive and the plural (both derived from the corrected word; the plural
    ///     is also a reviewed row from the earlier round, from the time the plural rule refused a capitalized word), while a pronouncer with no corrections still has the dictionary's <c>ZH</c>, and the other names with
    ///     the pinyin <i>zh</i> (<i>Zhou</i>, <i>Zhao</i>, <i>Zhang</i>) are unchanged: it is a narrow, reviewed fix for one name,
    ///     not a pinyin rule.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-7 row 3.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_NameZhu_IsReadWithTheEnglishApproximationOfPinyinZh()
    {
        // Arrange
        var corrected = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var uncorrected = new WordPronouncer(
            CmuLexicon.Default,
            ReadingPronunciations.Default,
            LetterToSound.Default,
            LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")),
            LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));

        // Act
        var forms = new[] { "Zhu", "zhu", "ZHU" }.Select(w => corrected.Pronounce(w, null)!).ToArray();
        var related = new[] { "Zhu's", "Zhu\u2019s", "Zhus" }.Select(w => corrected.Pronounce(w, null)!).ToArray();
        var dictionary = new[] { "Zhu", "Zhu's" }.Select(w => uncorrected.Pronounce(w, null)!.Pronunciation.ToString()).ToArray();
        var guessedPlural = uncorrected.Pronounce("Zhus", null)!;
        var controls = new[] { "Zhou", "Zhao", "Zhang" }.Select(w => corrected.Pronounce(w, null)!).ToArray();

        // Assert: JH UW1 in every case, from the lexicon step of the priority list
        Assert.All(forms, w => Assert.Equal("JH UW1", w.Pronunciation.ToString()));
        Assert.All(forms, w => Assert.Equal(PronunciationSource.Lexicon, w.Source));
        Assert.All(related, w => Assert.Equal("JH UW1 Z", w.Pronunciation.ToString()));

        // Assert: the dictionary's own entry is ZH UW1, its possessive is derived from it when nothing is corrected or added, and so is the plural (the plural of a listed word ending in u, read by the vowel-final plural path for a capitalized word too)
        Assert.Equal("ZH UW1", CmuLexicon.Default.Lookup("zhu")[0].ToString());
        Assert.Equal(["ZH UW1", "ZH UW1 Z"], dictionary);
        Assert.Equal("ZH UW1 Z", guessedPlural.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Morphology, guessedPlural.Source);

        // Assert: the other pinyin names are the dictionary's
        Assert.All(controls, (w, i) => Assert.Equal(CmuLexicon.Default.Lookup(new[] { "zhou", "zhao", "zhang" }[i])[0].ToString(), w.Pronunciation.ToString()));
    }

    /// <summary>
    ///     Proves the reviewed additions of <i>besmirch</i> (a word the dictionary lacks, which the letter-to-sound model
    ///     stresses on its prefix) read be-SMIRCH in the word and its three other forms (the word from the table, the forms derived
    ///     from it), from the lexicon step of the priority list, while the dictionary's own be- words keep their listed pronunciation and a pronouncer with no
    ///     additions still falls back to the letter-to-sound model.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, SCP-049, flags-3 row 9.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_BesmirchAdditions_StressTheRootAndLeaveListedBeWordsAlone()
    {
        // Arrange
        var added = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var none = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, additions: LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));

        // Act
        var forms = new[] { "besmirch", "Besmirch", "besmirched", "besmirches", "besmirching" }.Select(w => added.Pronounce(w, null)!).ToArray();
        var guessed = none.Pronounce("besmirch", null);
        var listed = new[] { "beseech", "bespoke", "bedraggled", "bestow", "betray", "bemoan" };

        // Assert: the root carries the primary stress in every form: the word from the reviewed table, the three other forms derived from it
        Assert.Equal(["B IH0 S M ER1 CH", "B IH0 S M ER1 CH", "B IH0 S M ER1 CH T", "B IH0 S M ER1 CH IH0 Z", "B IH0 S M ER1 CH IH0 NG"], forms.Select(w => w.Pronunciation.ToString()));
        Assert.All(forms.Take(2), w => Assert.Equal(PronunciationSource.Lexicon, w.Source));
        Assert.All(forms.Skip(2), w => Assert.Equal(PronunciationSource.Morphology, w.Source));
        Assert.Equal(PronunciationSource.LetterToSound, guessed!.Source);

        // Assert: the dictionary's own be- words are the dictionary's (an addition never shadows one)
        foreach (var word in listed)
        {
            var pronounced = added.Pronounce(word, null)!;
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), pronounced.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, pronounced.Source);
        }
    }

    /// <summary>
    ///     Proves the eleven reviewed corrections of single wrong dictionary entries (<i>legit</i>, <i>alchemist</i> and <i>segue</i>, whose first
    ///     variant is the wrong one, <i>espy</i>, listed as a name, <i>evacuate</i>, <i>figuratively</i>, <i>gravest</i> and
    ///     <i>immeasurable</i>, whose vowel or stress disagrees with their own stems and forms, <i>tsunami</i>, whose first variant has the audible <i>t</i>
    ///     that American speech usually drops and whose second variant is the reading chosen, and <i>Matisse</i> with its possessive, whose vowels and stress are not
    ///     the French painter's ma-TEES) are read as corrected, from the
    ///     lexicon step of the priority list and in any case of the first letter, while a pronouncer with no corrections has the
    ///     dictionary's entries, and the words that are spelled alike or are forms of the same stems (<i>espionage</i>,
    ///     <i>spied</i>, <i>graveyard</i>, <i>gravely</i>, <i>legitimate</i>, <i>evacuated</i>, <i>evaluate</i>,
    ///     <i>measurable</i>, <i>alchemy</i>, and the other words with an initial <i>ts</i>: <i>tsar</i>, <i>tsetse</i>, <i>tsai</i>) are the dictionary's own. These are narrow, single-entry fixes, not rules.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-1 rows 1, 2 and 4, flags-2 rows 2 and 6,
    ///     flags-3 rows 3 and 5; word probe listening, item 12 (<i>tsunami</i>, heard with a distinct t).
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_SingleEntryCorrections_AreReadAsCorrectedAndRelatedWordsAreUnchanged()
    {
        // Arrange
        var corrected = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var uncorrected = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));
        var expected = new Dictionary<string, (string Corrected, string Dictionary)>
        {
            ["legit"] = ("L AH0 JH IH1 T", "L EH1 JH IH0 T"),
            ["figuratively"] = ("F IH1 G Y ER0 AH0 T IH0 V L IY0", "F IH0 G Y UH1 R AH0 T IH0 V L IY0"),
            ["evacuate"] = ("IH0 V AE1 K Y UW0 EY2 T", "IH0 V AE1 K Y AH0 EY2 T"),
            ["gravest"] = ("G R EY1 V AH0 S T", "G R AE1 V AH0 S T"),
            ["alchemist"] = ("AE1 L K AH0 M IH0 S T", "AE1 L CH AH0 M IH0 S T"),
            ["espy"] = ("IH0 S P AY1", "EH1 S P IY0"),
            ["immeasurable"] = ("IH0 M EH1 ZH ER0 AH0 B AH0 L", "IH2 M EH1 ZH ER0 AE2 B AH0 L"),
            ["tsunami"] = ("S UW0 N AA1 M IY0", "T S UW0 N AA1 M IY0"),
            ["segue"] = ("S EH1 G W EY0", "S EH1 G"),
            ["matisse"] = ("M AA0 T IY1 S", "M AE1 T IY0 S"),
            ["matisse's"] = ("M AA0 T IY1 S IH0 Z", "M AE1 T IY0 S IH0 Z"),
        };
        var controls = new[] { "espionage", "espresso", "spy", "spied", "graveyard", "gravely", "graves", "gravity", "legitimate", "evacuated", "evacuee", "evaluate", "measurable", "figurative", "alchemy", "tsar", "tsetse", "tsai", "tsuji", "league", "plague", "vogue", "fatigue", "intrigue", "matis", "sequel", "segment" };

        // Act / Assert: each word and its capitalized form are read as corrected, from the lexicon step
        foreach (var (word, pair) in expected)
        {
            var upper = char.ToUpperInvariant(word[0]) + word[1..];
            Assert.Equal(pair.Corrected, corrected.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(pair.Corrected, corrected.Pronounce(upper, null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, corrected.Pronounce(word, null)!.Source);

            // Assert: without the correction the dictionary's first variant is read (the fault that was heard)
            Assert.Equal(pair.Dictionary, uncorrected.Pronounce(word, null)!.Pronunciation.ToString());
        }

        // Assert: the related words are the dictionary's own
        foreach (var word in controls)
        {
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), corrected.Pronounce(word, null)!.Pronunciation.ToString());
        }
    }

    /// <summary>
    ///     Proves the six reviewed additions of single words the dictionary lacks (<i>erasure</i>, <i>servitor</i>,
    ///     <i>gibbous</i>, <i>obelisk</i>, <i>duvet</i> and <i>qwerty</i>) are read as reviewed from the lexicon step of the priority list, in any case of the
    ///     first letter, while a pronouncer with no additions still falls back to the letter-to-sound model (the guesses that were
    ///     heard), and the dictionary's own related words (<i>erase</i>, <i>erasers</i>, <i>servitude</i>, <i>gibbon</i>) are
    ///     unchanged. These are narrow, single-entry additions, not rules.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-1 row 5, flags-2 row 1, flags-3 rows 4,
    ///     6 and 7; word probe listening, items 28 and 29.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_SingleWordAdditions_AreReadAsReviewedAndRelatedWordsAreUnchanged()
    {
        // Arrange
        var added = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var none = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, additions: LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));
        var expected = new Dictionary<string, (string Added, string Guessed)>
        {
            ["erasure"] = ("IH0 R EY1 SH ER0", "EH1 R AH0 S UH0 R"),
            ["servitor"] = ("S ER1 V AH0 T ER0", "S ER0 V AY1 T ER0"),
            ["gibbous"] = ("G IH1 B AH0 S", "G IH0 B UW1 S"),
            ["obelisk"] = ("AA1 B AH0 L IH2 S K", "OW1 B AH0 L IH0 S K"),
            ["duvet"] = ("D UW0 V EY1", "D UW0 V EH1 T"),
            ["qwerty"] = ("K W ER1 T IY0", "K ER1 T IY0"),
        };

        // Act / Assert: each word and its capitalized form are read as reviewed, from the lexicon step; without the additions the model guesses
        foreach (var (word, pair) in expected)
        {
            var upper = char.ToUpperInvariant(word[0]) + word[1..];
            Assert.Equal(pair.Added, added.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(pair.Added, added.Pronounce(upper, null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, added.Pronounce(word, null)!.Source);
            Assert.Equal(pair.Guessed, none.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.LetterToSound, none.Pronounce(word, null)!.Source);
        }

        // Assert: the dictionary's related words are the dictionary's own (an addition never shadows one)
        foreach (var word in new[] { "erase", "erasers", "erasing", "servitude", "gibbon", "obedient" })
        {
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), added.Pronounce(word, null)!.Pronunciation.ToString());
        }
    }

    /// <summary>
    ///     Proves the batch 122 word fixes of the lexicon: the corrected <i>doorknob</i> and <i>doorknobs</i> (CMUdict lists the vowel of
    ///     <i>do</i>, where every other word that begins with <i>door</i> has the vowel of <i>door</i>, and the audit of those words finds
    ///     only two names, <i>Doordarshan</i> and <i>Doorenbos</i>, that differ), and the reviewed additions <i>dodecahedron</i>, <i>icosahedron</i>,
    ///     <i>hexahedron</i> (the other Platonic solids, which the dictionary lacks beside its tetrahedron and octahedron), <i>wendigo</i> and
    ///     <i>readme</i> (the present tense of <i>read</i>, where a part-by-part reading would take the past tense), are read as reviewed from the
    ///     lexicon step in any case, with their plurals derived from the stem, while a pronouncer without the tables gives the faults
    ///     that were heard and the neighbors (<i>doorbell</i>, <i>doormat</i>, <i>doorstep</i>, <i>knob</i>, <i>octahedron</i>,
    ///     <i>polyhedron</i>, <i>readily</i>, <i>reading</i>) are the dictionary's own. These are narrow, single-entry fixes and a closed family, not rules.
    ///     Origin: owner listening of issue #119, kokoro-onnx-v1_0-en, voice am_adam, additional items.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_Batch122Words_AreReadAsReviewedAndNeighborsAreUnchanged()
    {
        // Arrange
        var reviewed = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var empty = LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n"));
        var bare = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, empty, empty);
        var corrected = new Dictionary<string, (string Corrected, string Dictionary)>
        {
            ["doorknob"] = ("D AO1 R N AA2 B", "D UW1 R N AA0 B"),
            ["doorknobs"] = ("D AO1 R N AA2 B Z", "D UW1 R N AA0 B Z"),
        };
        var added = new Dictionary<string, (string Added, string Guessed)>
        {
            ["dodecahedron"] = ("D OW2 D EH2 K AH0 HH IY1 D R AH0 N", "D AA2 D IH0 K AH0 HH EH1 D R AH0 N"),
            ["icosahedron"] = ("AY2 K AA2 S AH0 HH IY1 D R AH0 N", "AY2 K OW0 S AA1 HH IH0 D R AH0 N"),
            ["hexahedron"] = ("HH EH2 K S AH0 HH IY1 D R AH0 N", "HH EH2 K S AH0 HH EH1 D R AH0 N"),
            ["wendigo"] = ("W EH1 N D IH0 G OW2", "W EH0 N D IY1 G OW0"),
            ["readme"] = ("R IY1 D M IY2", "R EH1 D M IY0"),
        };

        // Act / Assert: each corrected word, in any case, is the correction from the lexicon step; the bare tables give the dictionary's fault
        foreach (var (word, pair) in corrected)
        {
            var upper = char.ToUpperInvariant(word[0]) + word[1..];
            Assert.Equal(pair.Corrected, reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(pair.Corrected, reviewed.Pronounce(upper, null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce(word, null)!.Source);
            Assert.Equal(pair.Dictionary, bare.Pronounce(word, null)!.Pronunciation.ToString());
        }

        // Act / Assert: each added word, in any case, is the addition from the lexicon step; the bare tables give the letter-to-sound guess that was heard
        foreach (var (word, pair) in added)
        {
            var upper = char.ToUpperInvariant(word[0]) + word[1..];
            Assert.Equal(pair.Added, reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(pair.Added, reviewed.Pronounce(upper, null)!.Pronunciation.ToString());
            Assert.Equal(pair.Added, reviewed.Pronounce(word.ToUpperInvariant(), null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce(word, null)!.Source);
            Assert.Equal(pair.Guessed, bare.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.LetterToSound, bare.Pronounce(word, null)!.Source);
        }

        // Assert: the plurals of the added words follow the stem (morphology), not the guess
        Assert.Equal("D OW2 D EH2 K AH0 HH IY1 D R AH0 N Z", reviewed.Pronounce("dodecahedrons", null)!.Pronunciation.ToString());
        Assert.Equal("R IY1 D M IY2 Z", reviewed.Pronounce("readmes", null)!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Morphology, reviewed.Pronounce("readmes", null)!.Source);

        // Assert: the audit of the door words: only the two corrected words had the vowel of do; the other words of the dictionary
        // that begin with door have the vowel of door, except two names of other languages (the set is the dictionary's, so it is closed by the audit)
        var names = new[] { "doordarshan", "doorenbos" };
        var doorWords = CmuLexicon.Default.Entries().Where(e => e.Word.StartsWith("door", StringComparison.Ordinal) && !corrected.ContainsKey(e.Word) && !names.Contains(e.Word)).ToList();
        Assert.NotEmpty(doorWords);
        Assert.All(doorWords, e => Assert.StartsWith("D AO1 R", e.Pronunciations[0].ToString(), StringComparison.Ordinal));

        // Assert: the neighbors are the dictionary's own, with and without the tables
        foreach (var word in new[] { "door", "doors", "doorbell", "doormat", "doorstep", "doorway", "knob", "knobs", "octahedron", "polyhedron", "tetrahedron", "readily", "reading", "readmit", "doordarshan" })
        {
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce(word, null)!.Source);
            Assert.Equal(bare.Pronounce(word, null)!.Pronunciation.ToString(), reviewed.Pronounce(word, null)!.Pronunciation.ToString());
        }
    }

    /// <summary>
    ///     Proves the six reviewed additions of the proofreader flags of 2026-12-14: <i>cerebrospinal</i> (suh-ree-bro-SPY-nal),
    ///     <i>cerebrum</i> (stress on the long e of the second syllable), <i>choroid</i> (KOR-oid with a hard k), <i>cognitohazard</i> (kog-NIH-toh-HAZ-erd),
    ///     <i>genomic</i> (juh-NOH-mik) and <i>krylon</i> (KRY-lon, like the dictionary's nylon) are read as reviewed from the
    ///     lexicon step in any case, with their plurals derived from the stem, and Kokoro renders the pronunciations as
    ///     asserted, while a pronouncer without the tables gives the letter-to-sound guesses that were heard and the related
    ///     dictionary words (<i>cerebral</i>, <i>spinal</i>, <i>genomics</i>, <i>genome</i>, <i>nylon</i>, <i>incognito</i>,
    ///     <i>hazard</i>) are the dictionary's own. These are narrow, single-entry additions, not rules.
    ///     Origin: owner listening of the proofreader flags of 2026-12-14, kokoro-onnx-v1_0-en, voice am_adam.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_ProofreaderFlagWords_AreReadAsReviewedAndRelatedWordsAreUnchanged()
    {
        // Arrange
        var reviewed = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        using var emptyReader = new StringReader("word\tarpabet\tnote\n");
        var empty = LexiconCorrections.Parse(emptyReader);
        var bare = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, empty, empty);
        var added = new Dictionary<string, (string Added, string Guessed, string Kokoro)>
        {
            ["cerebrospinal"] = ("S ER0 IY2 B R OW0 S P AY1 N AH0 L", "S EH2 R AH0 B R OW1 S P IH2 N AH0 L", "səɹˌibɹOspˈInᵊl"),
            ["cerebrum"] = ("S ER0 IY1 B R AH0 M", "S ER0 EH1 B R AH0 M", "səɹˈibɹəm"),
            ["choroid"] = ("K AO1 R OY2 D", "CH AO1 R OY2 D", "kˈɔɹˌYd"),
            ["cognitohazard"] = ("K AA0 G N IH1 T OW0 HH AE2 Z ER0 D", "K AA2 G N IH0 T OW0 HH AE1 Z ER0 D", "kɑɡnˈɪɾOhˌæzəɹd"),
            ["genomic"] = ("JH AH0 N OW1 M IH0 K", "JH AH0 N AA1 M IH0 K", "ʤənˈOmɪk"),
            ["krylon"] = ("K R AY1 L AA2 N", "K R IH1 L AO0 N", "kɹˈIlˌɑn"),
        };

        // Act / Assert: each added word, in any case, is the addition from the lexicon step and renders as reviewed; the bare tables give the guess that was heard
        foreach (var (word, pair) in added)
        {
            var upper = char.ToUpperInvariant(word[0]) + word[1..];
            Assert.Equal(pair.Added, reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(pair.Added, reviewed.Pronounce(upper, null)!.Pronunciation.ToString());
            Assert.Equal(pair.Added, reviewed.Pronounce(word.ToUpperInvariant(), null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce(word, null)!.Source);
            Assert.Equal(pair.Kokoro, MisakiRenderer.RenderPronunciation(reviewed.Pronounce(word, null)!.Pronunciation));
            Assert.Equal(pair.Guessed, bare.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.LetterToSound, bare.Pronounce(word, null)!.Source);
        }

        // Assert: the plurals follow the stem through the morphology, not the guess
        foreach (var (plural, stem) in new[] { ("cerebrums", "cerebrum"), ("choroids", "choroid"), ("cognitohazards", "cognitohazard"), ("krylons", "krylon") })
        {
            Assert.Equal(added[stem].Added + " Z", reviewed.Pronounce(plural, null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Morphology, reviewed.Pronounce(plural, null)!.Source);
        }

        // Assert: the related dictionary words are the dictionary's own, with and without the tables
        foreach (var word in new[] { "cerebral", "spinal", "genomics", "genome", "nylon", "incognito", "hazard", "cognition" })
        {
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce(word, null)!.Source);
            Assert.Equal(bare.Pronounce(word, null)!.Pronunciation.ToString(), reviewed.Pronounce(word, null)!.Pronunciation.ToString());
        }
    }

    /// <summary>
    ///     Proves the reviewed correction of <i>router</i> and <i>routers</i> (listening finding L122-20): CMUdict lists the British reading
    ///     with the vowel of <i>too</i> first and the American reading with the vowel of <i>cow</i> second, so the correction takes the
    ///     dictionary's own second variant, in any case of the first letter, for the possessive and the plural possessive too, and for the
    ///     router inside a hyphenated compound; the dictionary already lists the first variant of <i>routing</i> with the vowel of
    ///     <i>cow</i>, which is the consistency argument. It is a narrow dialect pair of one word, not a rule: the words that
    ///     are spelled with <i>route</i> or <i>rout</i> and whose first variants are right (<i>route</i>, <i>routed</i>,
    ///     <i>routes</i>, <i>routine</i>, <i>routinely</i>, <i>reroute</i>, <i>rerouted</i>, <i>rout</i>, <i>routing</i>) and the other words that end
    ///     in <i>outer</i> (<i>outer</i>) are the dictionary's own, with and without the table.
    ///     Origin: owner listening of issue #119, kokoro-onnx-v1_0-en, voice am_adam, additional items.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_RouterCorrection_TakesTheAmericanVariantAndLeavesTheRouteWordsAlone()
    {
        // Arrange
        var reviewed = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var empty = LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n"));
        var bare = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, empty, empty);
        var expected = new (string Word, string Reviewed, string Bare)[]
        {
            ("router", "R AW1 T ER0", "R UW1 T ER0"),
            ("Router", "R AW1 T ER0", "R UW1 T ER0"),
            ("ROUTER", "R AW1 T ER0", "R UW1 T ER0"),
            ("routers", "R AW1 T ER0 Z", "R UW1 T ER0 Z"),
            ("router's", "R AW1 T ER0 Z", "R UW1 T ER0 Z"),
            ("routers'", "R AW1 T ER0 Z", "R UW1 T ER0 Z"),
            ("wifi-router", "W AY1 F AY2 R AW2 T ER0", "W AY1 F AY2 R UW2 T ER0"),
        };

        // Act / Assert: the American variant with the correction, the dictionary's first (British) variant without it
        foreach (var (word, expectedReviewed, expectedBare) in expected)
        {
            Assert.Equal(expectedReviewed, reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(expectedBare, bare.Pronounce(word, null)!.Pronunciation.ToString());
        }

        Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce("router", null)!.Source);
        Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce("routers", null)!.Source);

        // Assert: the argument of the fix is the dictionary's own: its two variants, and its form routing with the vowel of cow
        Assert.Equal(["R UW1 T ER0", "R AW1 T ER0"], CmuLexicon.Default.Lookup("router").Select(p => p.ToString()).ToArray());
        Assert.StartsWith("R AW1 T", CmuLexicon.Default.Lookup("routing")[0].ToString(), StringComparison.Ordinal);

        // Assert: the neighbors are the dictionary's own with and without the table (the correction is for one word and its plural)
        foreach (var word in new[] { "route", "routed", "routes", "routine", "routines", "routinely", "reroute", "rerouted", "rout", "routing", "outer" })
        {
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(bare.Pronounce(word, null)!.Pronunciation.ToString(), reviewed.Pronounce(word, null)!.Pronunciation.ToString());
        }
    }

    /// <summary>
    ///     Proves the reviewed correction of <i>copilot</i> and <i>copilots</i> (listening finding L122-21): CMUdict lists the vowel of
    ///     <i>pilot</i> with no stress at all (<c>K OW1 P AY0 L AH0 T</c>), so the voice ran the two elements together; the correction
    ///     has the secondary stress on it, in any case of the first letter, in the possessive and in the derived verb forms, while a
    ///     pronouncer without the table reads the dictionary's entry (the fault that was heard) and <i>pilot</i> is the dictionary's own.
    ///     An audit of every dictionary word that is <i>co</i> plus a listed word of four or more letters finds one more genuine compound whose
    ///     second element lost its stress entirely, <i>costar</i> with its plural, which is corrected too; the other entries that lose it
    ///     (<i>coburn</i>, <i>cochin</i>, <i>coding</i>, <i>coking</i>, <i>coping</i>, <i>covert</i>) are not compounds of <i>co</i> and a word. The four corrected words are narrow reviewed rows, not a rule.
    ///     Origin: owner listening of issue #119, kokoro-onnx-v1_0-en, voice am_adam, additional items.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_CopilotAndCostarCorrections_KeepAStressOnTheSecondElement()
    {
        // Arrange
        var reviewed = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var empty = LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n"));
        var bare = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, empty, empty);
        var expected = new (string Word, string Reviewed, string Bare)[]
        {
            ("copilot", "K OW1 P AY2 L AH0 T", "K OW1 P AY0 L AH0 T"),
            ("Copilot", "K OW1 P AY2 L AH0 T", "K OW1 P AY0 L AH0 T"),
            ("COPILOT", "K OW1 P AY2 L AH0 T", "K OW1 P AY0 L AH0 T"),
            ("copilots", "K OW1 P AY2 L AH0 T S", "K OW1 P AY0 L AH0 T S"),
            ("copilot's", "K OW1 P AY2 L AH0 T S", "K OW1 P AY0 L AH0 T S"),
            ("copiloting", "K OW1 P AY2 L AH0 T IH0 NG", "K OW1 P AY0 L AH0 T IH0 NG"),
        };

        // Act / Assert: the correction has the secondary stress on pilot; the bare table is the dictionary's unstressed vowel
        foreach (var (word, expectedReviewed, expectedBare) in expected)
        {
            Assert.Equal(expectedReviewed, reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(expectedBare, bare.Pronounce(word, null)!.Pronunciation.ToString());
        }

        Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce("copilot", null)!.Source);
        Assert.Equal("P AY1 L AH0 T", reviewed.Pronounce("pilot", null)!.Pronunciation.ToString());

        // Assert: the audit of the co compounds of the dictionary: when the second element is a listed word of four or more letters and
        // has the sounds of the word, a vowel that is primary in the word keeps a stress in the compound. Four words lose it that are
        // not a co compound at all (a name, an -ing form, a word that merely begins with co: the set is the dictionary's, closed by the audit),
        // and the genuine compounds that lose it are the two corrected words and costar with its plural, which are corrected too
        var lost = new List<string>();
        foreach (var entry in CmuLexicon.Default.Entries().Where(e => e.Word.Length >= 6 && e.Word.StartsWith("co", StringComparison.Ordinal) && e.Word.All(char.IsAsciiLetterLower)))
        {
            var rootVariants = CmuLexicon.Default.Lookup(entry.Word[2..]);
            foreach (var variant in entry.Pronunciations)
            {
                var phones = variant.Phones.ToArray();
                if (phones.Length < 3 || phones[0].BaseSymbol != "K" || phones[1].BaseSymbol != "OW")
                {
                    continue;
                }

                foreach (var root in rootVariants)
                {
                    var rootPhones = root.Phones.ToArray();
                    if (rootPhones.Length != phones.Length - 2 || !Enumerable.Range(0, rootPhones.Length).All(i => rootPhones[i].BaseSymbol == phones[i + 2].BaseSymbol))
                    {
                        continue;
                    }

                    var primary = Array.FindIndex(rootPhones, p => p.IsVowel && p.Stress == 1);
                    if (primary >= 0 && phones[primary + 2].Stress == 0)
                    {
                        lost.Add(entry.Word);
                    }
                }
            }
        }

        var notCompounds = new[] { "coburn", "cochin", "coding", "coking", "coping", "covert" };
        var compounds = new[] { "copilot", "copilots", "costar", "costars" };
        Assert.Equal(notCompounds.Concat(compounds).Order(StringComparer.Ordinal).ToArray(), lost.Distinct().Order(StringComparer.Ordinal).ToArray());

        // Assert: the genuine compounds have a stress on the vowel of their second element, and the other words are the dictionary's own
        Assert.Equal("K OW1 S T AA2 R", reviewed.Pronounce("costar", null)!.Pronunciation.ToString());
        Assert.Equal("K OW1 S T AA2 R Z", reviewed.Pronounce("costars", null)!.Pronunciation.ToString());
        Assert.Equal("K OW1 S T AA0 R", bare.Pronounce("costar", null)!.Pronunciation.ToString());
        foreach (var word in notCompounds)
        {
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), reviewed.Pronounce(word, null)!.Pronunciation.ToString());
        }
    }

    /// <summary>
    ///     Proves the prefix <i>co</i> before a known word that the dictionary lacks as a whole (listening finding L122-21): the
    ///     letter-to-sound model read <i>co</i> like the start of <i>cod</i> or <i>cop</i> (<i>codriver</i>, <i>cowriter</i>), where the
    ///     rule gives <c>K OW</c> and the word, with the secondary stress on the prefix before a root that keeps its stress
    ///     (<i>cocreator</i>, <i>codeveloper</i>, <i>codefined</i>) and the primary stress on the prefix before any other root
    ///     (<i>codriver</i>, <i>cosigner</i>, <i>coparent</i>), the plural and the verb form of the root included. The rule is the prefix rule and
    ///     reaches only a word that nothing else knows: every dictionary word that begins with <i>co</i> is the dictionary's own
    ///     (the audit of all of them), the named counter-examples (<i>copper</i>, <i>coffee</i>, <i>cobalt</i>, <i>coat</i>, <i>cog</i>, <i>cost</i>,
    ///     <i>cold</i>, <i>cotton</i>, <i>cogent</i>, <i>coward</i>, <i>coupon</i> and the others) are unchanged, the British spellings
    ///     (<i>colour</i>) keep the American reading, a word written with a capital (a name, or the start of a sentence) is left to the
    ///     letter-to-sound model, a remainder that is not a word or has fewer than four letters leaves the word alone, and a word that the
    ///     morphology derives (<i>coolest</i>, <i>coaches</i>) is derived and not split.
    ///     Origin: owner listening of issue #119, kokoro-onnx-v1_0-en, voice am_adam, additional items (the word <i>copilot</i> was
    ///     the flagged word; the class is the unlisted <i>co</i> compound).
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_CoPrefixOnAKnownWord_IsTheVowelOfGoPlusTheWordAndLeavesEveryOtherWordAlone()
    {
        // Arrange
        var reviewed = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var expected = new Dictionary<string, string>
        {
            ["codriver"] = "K OW1 D R AY2 V ER0",
            ["codrivers"] = "K OW1 D R AY2 V ER0 Z",
            ["cowriter"] = "K OW1 R AY2 T ER0",
            ["cosigner"] = "K OW1 S AY2 N ER0",
            ["coparent"] = "K OW1 P EH2 R AH0 N T",
            ["cohousing"] = "K OW1 HH AW2 Z IH0 NG",
            ["coworking"] = "K OW1 W ER2 K IH0 NG",
            ["cocreator"] = "K OW2 K R IY0 EY1 T ER0",
            ["codeveloper"] = "K OW2 D IH0 V EH1 L AH0 P ER0",
            ["codefined"] = "K OW2 D IH0 F AY1 N D",
        };

        // Act / Assert: the prefix and the known word, from the morphology step; the model alone guessed another vowel for the prefix
        foreach (var (word, phones) in expected)
        {
            var pronounced = reviewed.Pronounce(word, null)!;
            Assert.Equal(phones, pronounced.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Morphology, pronounced.Source);
            Assert.Equal(phones, reviewed.TryCoCompound(word)!.ToString());
            Assert.True(LetterToSound.Default.TryConvert(word, out var guessed));
            Assert.NotEqual(phones, guessed.ToString());
        }

        Assert.StartsWith("K AA1", LetterToSound.Default.TryConvert("codriver", out var driverGuess) ? driverGuess.ToString() : string.Empty, StringComparison.Ordinal);

        // Assert: the audit of the dictionary: every word that begins with co is the dictionary's own variant (or its reviewed correction), never the prefix rule's
        var coWords = CmuLexicon.Default.Entries().Where(e => e.Word.StartsWith("co", StringComparison.Ordinal)).ToList();
        Assert.True(coWords.Count > 2000);
        foreach (var entry in coWords)
        {
            var listed = LexiconCorrections.Default.TryGet(entry.Word, out var correction) ? correction : Morphology.OrderVariants(entry.Word, entry.Pronunciations, CmuLexicon.Default)[0];
            var pronounced = reviewed.Pronounce(entry.Word, null)!;
            Assert.Equal(listed.ToString(), pronounced.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, pronounced.Source);
        }

        // Assert: the named counter-examples are the dictionary's own, in lower case and capitalized
        foreach (var word in new[] { "copper", "coffee", "copy", "cope", "cobalt", "coat", "cog", "cost", "cold", "collar", "comb", "cord", "corn", "couple", "cotton", "cogent", "coward", "coupon", "colander", "coolant", "cocoon", "coworker", "coauthor", "cooperate", "coincidence", "coastline", "cobbler" })
        {
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            var capital = char.ToUpperInvariant(word[0]) + word[1..];
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), reviewed.Pronounce(capital, null)!.Pronunciation.ToString());
        }

        // Assert: the British spellings keep the American reading (the prefix rule comes after them), and a derived form is derived
        Assert.Equal(reviewed.Pronounce("color", null)!.Pronunciation.ToString(), reviewed.Pronounce("colour", null)!.Pronunciation.ToString());
        Assert.Equal(reviewed.Pronounce("colored", null)!.Pronunciation.ToString(), reviewed.Pronounce("coloured", null)!.Pronunciation.ToString());
        Assert.Equal("K UW1 L AH0 S T", reviewed.Pronounce("coolest", null)!.Pronunciation.ToString());

        // Assert: the guards: a word written with a capital (a name or the start of a sentence), a remainder that is not a word and a
        // remainder of fewer than four letters are not split; the method refuses a word that does not begin with co
        Assert.Equal(PronunciationSource.LetterToSound, reviewed.Pronounce("Codriver", null)!.Source);
        Assert.Equal(PronunciationSource.LetterToSound, reviewed.Pronounce("CODRIVER", null)!.Source);
        Assert.Equal(PronunciationSource.LetterToSound, reviewed.Pronounce("cozwxyq", null)!.Source);
        Assert.Equal(PronunciationSource.LetterToSound, reviewed.Pronounce("cognates", null)!.Source);
        Assert.Null(reviewed.TryCoCompound("cozwxyq"));
        Assert.Null(reviewed.TryCoCompound("cowl"));
        Assert.Null(reviewed.TryCoCompound("cozip"));
        Assert.Null(reviewed.TryCoCompound("driver"));
        Assert.Throws<ArgumentNullException>(() => reviewed.TryCoCompound(null!));
    }

    /// <summary>
    ///     Proves the split of a mixed-case word that the letter-to-sound model would guess as one (listening finding L122-22): a word
    ///     with a lower-case letter directly before a capital letter is cut at every such boundary, and when every part is a known word
    ///     (three or more letters, or one of the closed list of short function words), a single lower-case letter at the start
    ///     (the letter name) or a run of two to five capitals at the end (the letter names), the parts are the result
    ///     (<i>DocPilot</i>, <i>PowerShell</i>, <i>OneDrive</i>, <i>ChatGPT</i>, <i>OpenAI</i>, <i>macOS</i>, <i>MySQL</i>, <i>eBooks</i>, <i>iMac</i>,
    ///     <i>VanGogh</i>). Nothing else is split: a word that is known as a whole keeps its pronunciation (<i>GitHub</i>, <i>YouTube</i>,
    ///     <i>iPhone</i>, <i>McDonald</i>, <i>PhD</i>, <i>iOS</i>, <i>eBay</i>, <i>WiFi</i>, <i>LeBron</i>, <i>DiCaprio</i>, <i>MacTavish</i>,
    ///     <i>McFly</i>), a word with a part the model would guess (<i>TikTok</i>, <i>PostgreSQL</i>, <i>MongoDB</i>, <i>DemaConsulting</i>)
    ///     or a part of two letters that is not a function word (<i>DeShawn</i>, <i>NuGet</i>, <i>DeBlossom</i>) or a single capital at the end
    ///     (<i>SpaceX</i>, <i>pH</i>), a word with no lower-to-upper boundary (<i>NASA</i>, <i>Nasa</i>, <i>nasa</i>, <i>SQLite</i>, <i>GPTChat</i>), a
    ///     word that is not letters only (<i>Doc-Pilot</i>, <i>DocPilot's</i>: the phonemizer cuts the ending off first) and the surname prefix
    ///     <i>Mac</i> before a capitalized part (<i>MacBlossom</i>, while <i>macBlossom</i> is split).
    ///     Origin: owner listening of issue #119, kokoro-onnx-v1_0-en, voice am_adam, additional items.
    /// </summary>
    [Fact]
    public void WordPronouncer_SplitMixedCase_KnownPartsOfAnUnknownWord_AreSplitAndEverythingElseIsLeftAlone()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var split = new Dictionary<string, string>
        {
            ["DocPilot"] = "Doc|Pilot",
            ["PowerShell"] = "Power|Shell",
            ["TypeScript"] = "Type|Script",
            ["OneDrive"] = "One|Drive",
            ["AirPods"] = "Air|Pods",
            ["AlphaGo"] = "Alpha|Go",
            ["DevOps"] = "Dev|Ops",
            ["SharePoint"] = "Share|Point",
            ["FaceTime"] = "Face|Time",
            ["SoundCloud"] = "Sound|Cloud",
            ["TripAdvisor"] = "Trip|Advisor",
            ["JoeBiden"] = "Joe|Biden",
            ["VanGogh"] = "Van|Gogh",
            ["DocPilots"] = "Doc|Pilots",
            ["ChatGPT"] = "Chat|G|P|T",
            ["OpenAI"] = "Open|A|I",
            ["macOS"] = "mac|O|S",
            ["MySQL"] = "My|S|Q|L",
            ["NoSQL"] = "No|S|Q|L",
            ["GraphQL"] = "Graph|Q|L",
            ["WebGL"] = "Web|G|L",
            ["mRNA"] = "m|R|N|A",
            ["eBooks"] = "e|Books",
            ["iMac"] = "i|Mac",
            ["macBlossom"] = "mac|Blossom",
        };

        // Act / Assert: the parts, a letter name for each letter, the words from the lexicon or the morphology
        foreach (var (word, expected) in split)
        {
            var parts = pronouncer.SplitMixedCase(word);
            Assert.NotNull(parts);
            Assert.Equal(expected, string.Join('|', parts.Select(p => p.Text)));
            Assert.Equal(word, string.Concat(parts.Select(p => p.Text)));
            Assert.All(parts, p => Assert.True(p.Word.Source is PronunciationSource.Lexicon or PronunciationSource.Morphology or PronunciationSource.Spelled));
        }

        var doc = pronouncer.SplitMixedCase("DocPilot")!;
        Assert.Equal("D AA1 K", doc[0].Word.Pronunciation.ToString());
        Assert.Equal("P AY1 L AH0 T", doc[1].Word.Pronunciation.ToString());
        var chat = pronouncer.SplitMixedCase("ChatGPT")!;
        Assert.Equal(["CH AE1 T", "JH IY1", "P IY1", "T IY1"], chat.Select(p => p.Word.Pronunciation.ToString()).ToArray());
        Assert.Equal([PronunciationSource.Lexicon, PronunciationSource.Spelled, PronunciationSource.Spelled, PronunciationSource.Spelled], chat.Select(p => p.Word.Source).ToArray());

        // Assert: a word known as a whole is never split (it never reaches the rule), whatever its parts are
        foreach (var word in new[] { "GitHub", "YouTube", "iPhone", "McDonald", "MacDonald", "LinkedIn", "BlackBerry", "PhD", "iOS", "JavaScript", "WordPress", "eBay", "WiFi", "LeBron", "DiCaprio", "JoAnn", "LaToya", "MacTavish", "McFly", "iPad", "iCloud", "PhotoShop", "PlayStation", "FedEx", "SpaceX", "BuzzFeed", "McKinsey" })
        {
            Assert.Equal(PronunciationSource.Lexicon, pronouncer.Pronounce(word, null)!.Source);
            Assert.Null(pronouncer.SplitMixedCase(word));
        }

        // Assert: an unknown word with a part the model would guess, a name particle of two letters, a single capital at the end, no boundary
        // from a lower-case to an upper-case letter, a part that is not a word of its own, or the surname prefix Mac is left alone
        foreach (var word in new[] { "TikTok", "PostgreSQL", "MongoDB", "DemaConsulting", "DeShawn", "DeBlossom", "LeBlossom", "DiBlossom", "NuGet", "iPhoneX", "pH", "kWh", "NASA", "Nasa", "nasa", "SQLite", "GPTChat", "getElementById", "MacBlossom", "DocPILOTS", "Doc-Pilot", "DocPilot's", "Doc", "DocP" })
        {
            Assert.Null(pronouncer.SplitMixedCase(word));
        }

        Assert.Throws<ArgumentNullException>(() => pronouncer.SplitMixedCase(null!));
    }

    /// <summary>
    ///     Proves the phonemizer reads a mixed-case word that the letter-to-sound model would guess as the words it is made of, each with
    ///     its own item and stress (<i>DocPilot</i> as <i>Doc</i> and <i>Pilot</i>), and no longer reports it as out of the vocabulary; the
    ///     letters of a run of capitals are items of their own (<i>ChatGPT</i>); a possessive or contraction ending goes on the last part
    ///     (<i>DocPilot's</i>); a host override of the whole word is honored and the word is not split; every other word keeps its single item
    ///     (<i>GitHub</i>, <i>YouTube</i>, <i>iPhone</i>, <i>McDonald</i>, <i>DeShawn</i>, <i>NASA</i>, <i>doc</i>, <i>Docpilot</i>).
    ///     Origin: owner listening of issue #119, kokoro-onnx-v1_0-en, voice am_adam, additional items.
    /// </summary>
    [Fact]
    public void EnglishPhonemizer_Phonemize_MixedCaseWordOfKnownParts_IsSeparateWordsAndNotOutOfVocabulary()
    {
        // Act
        var docPilot = Phonemizer.Phonemize("DocPilot");
        var chat = Phonemizer.Phonemize("ChatGPT");
        var possessive = Phonemizer.Phonemize("DocPilot's features");
        var typographic = Phonemizer.Phonemize("DocPilot\u2019s");
        var plural = Phonemizer.Phonemize("DocPilots'");
        var overridden = Phonemizer.Phonemize("DocPilot", [Pronunciation(0, 8, "arpabet:D AA1 K P AY1 L AH0 T")]);
        var sentence = Phonemizer.Phonemize("Open DocPilot, then macOS.");

        // Assert: two word items from the dictionary, each with its own stress, nothing out of the vocabulary
        Assert.Equal(["Doc", "Pilot"], docPilot.Items.Select(i => i.Text).ToArray());
        Assert.Equal(["D AA1 K", "P AY1 L AH0 T"], docPilot.Items.Select(i => i.Arpabet).ToArray());
        Assert.All(docPilot.Items, i => Assert.Equal(PronunciationSource.Lexicon, i.Source));
        Assert.Empty(docPilot.OovWords);

        // Assert: the letters of a run of capitals are spelled items
        Assert.Equal(["Chat", "G", "P", "T"], chat.Items.Select(i => i.Text).ToArray());
        Assert.Equal([PronunciationSource.Lexicon, PronunciationSource.Spelled, PronunciationSource.Spelled, PronunciationSource.Spelled], chat.Items.Select(i => i.Source).ToArray());
        Assert.Empty(chat.OovWords);

        // Assert: the ending goes on the last part, with either apostrophe, and the plural possessive adds no sound
        Assert.Equal(["Doc", "Pilot's", "features"], possessive.Items.Select(i => i.Text).ToArray());
        Assert.Equal("P AY1 L AH0 T S", possessive.Items[1].Arpabet);
        Assert.Equal("P AY1 L AH0 T S", typographic.Items[1].Arpabet);
        Assert.Equal(["Doc", "Pilots'"], plural.Items.Select(i => i.Text).ToArray());
        Assert.Equal("P AY1 L AH0 T S", plural.Items[1].Arpabet);

        // Assert: a host override of the whole word wins and the word is one item
        var single = Assert.Single(overridden.Items);
        Assert.Equal(PronunciationSource.Override, single.Source);
        Assert.Equal("D AA1 K P AY1 L AH0 T", single.Arpabet);

        // Assert: in a sentence the parts are words between the punctuation
        Assert.Equal(["Open", "Doc", "Pilot", ",", "then", "mac", "O", "S", "."], sentence.Items.Select(i => i.Text).ToArray());

        // Assert: every other word keeps one item and its pronunciation (known as a whole, a name particle, an unknown part, all one case)
        foreach (var word in new[] { "GitHub", "YouTube", "iPhone", "McDonald", "PhD", "iOS", "eBay", "WiFi", "NASA", "Nasa", "doc", "Docpilot", "DeShawn", "TikTok", "NuGet", "pH" })
        {
            var item = Assert.Single(Phonemizer.Phonemize(word).Items);
            Assert.Equal(word, item.Text);
        }

        Assert.Equal(PronunciationSource.Lexicon, Phonemizer.Phonemize("GitHub").Items[0].Source);
        Assert.Equal(PronunciationSource.LetterToSound, Phonemizer.Phonemize("DeShawn").Items[0].Source);
        Assert.Equal(PronunciationSource.LetterToSound, Phonemizer.Phonemize("Docpilot").Items[0].Source);
    }

    /// <summary>
    ///     Proves the word-probe entries of the lexicon (<i>segue</i>, <i>Matisse</i>, <i>duvet</i>, <i>qwerty</i> and <i>bas</i>, each a narrow
    ///     reviewed row and none a rule) reach their forms and compounds: <i>segues</i>, <i>segued</i> and <i>segueing</i> keep the second
    ///     syllable of the corrected stem (the first variant, <c>S EH1 G</c>, had lost it, so the voice said "seg"); <i>duvets</i> and
    ///     <i>duvet's</i> follow the added stem; <i>bas</i> is the French word without its s, so <i>bas-relief</i> and
    ///     <i>bas-reliefs</i> are no longer the letter names of the plural of <i>ba</i> (<c>B IY2 EY1 Z</c>), while <i>ba</i>, <i>bah</i> and <i>bass</i>
    ///     are the dictionary's; and the control words that were heard right (<i>colonel</i>, <i>epitome</i>, <i>Worcester</i>, <i>Houston</i>,
    ///     <i>papyrus</i>, <i>besmirch</i>, <i>licentious</i>, <i>Volkswagen</i>, <i>Lesotho</i>, <i>midair</i>) keep the dictionary's or the reviewed
    ///     row's pronunciation. A pronouncer without the tables shows the faults that were heard.
    ///     Origin: word probe listening, kokoro-onnx-v1_0-en, voice am_adam, items 5, 26, 28, 29 and 30.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_WordProbeEntries_FormsAndCompoundsFollowTheStem()
    {
        // Arrange
        var reviewed = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var empty = LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n"));
        var bare = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, empty, empty);
        var forms = new (string Word, string Reviewed, string Bare)[]
        {
            ("segues", "S EH1 G W EY0 Z", "S EH1 G Z"),
            ("segued", "S EH1 G W EY0 D", "S EH1 G D"),
            ("segueing", "S EH1 G W EY0 IH0 NG", "S EH1 G IH0 NG"),
            ("duvets", "D UW0 V EY1 Z", "D UW1 V AH0 T S"),
            ("duvet's", "D UW0 V EY1 Z", "D UW0 V EH1 T S"),
            ("bas", "B AA1", "B IY2 EY1 Z"),
            ("Bas", "B AA1", "B IY2 EY1 Z"),
            ("bas-relief", "B AA1 R IH0 L IY2 F", "B IY2 EY1 Z R IH0 L IY2 F"),
            ("bas-reliefs", "B AA1 R IY0 L IY2 F S", "B IY2 EY1 Z R IY0 L IY2 F S"),
        };

        // Act / Assert: the forms follow the reviewed stems and the compound reads the French word as a word, where the bare tables gave the faults that were heard
        foreach (var (word, expectedReviewed, expectedBare) in forms)
        {
            Assert.Equal(expectedReviewed, reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(expectedBare, bare.Pronounce(word, null)!.Pronunciation.ToString());
        }

        Assert.Equal(PronunciationSource.Morphology, reviewed.Pronounce("segues", null)!.Source);
        Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce("bas", null)!.Source);

        // Assert: the neighbors of bas, the other -gue words and the controls are the dictionary's own
        foreach (var word in new[] { "ba", "bah", "bass", "league", "plague", "vogue", "colonel", "epitome", "Worcester", "Houston", "licentious", "Volkswagen", "Lesotho", "midair" })
        {
            Assert.Equal(CmuLexicon.Default.Lookup(word.ToLowerInvariant())[0].ToString(), reviewed.Pronounce(word, null)!.Pronunciation.ToString());
            Assert.Equal(reviewed.Pronounce(word, null)!.Pronunciation.ToString(), bare.Pronounce(word, null)!.Pronunciation.ToString());
        }

        // Assert: papyrus and besmirch are reviewed rows of earlier rounds and stay so
        Assert.Equal("P AH0 P AY1 R AH0 S", reviewed.Pronounce("papyrus", null)!.Pronunciation.ToString());
        Assert.Equal("B IH0 S M ER1 CH", reviewed.Pronounce("besmirch", null)!.Pronunciation.ToString());
    }

    /// <summary>
    ///     Proves a form of a reviewed stem is derived from the stem, not a row of its own: <i>espied</i>, <i>espies</i> and
    ///     <i>espying</i> from the corrected <i>espy</i>, <i>alchemists</i>, <i>alchemist's</i> and <i>alchemists'</i> from the
    ///     corrected <i>alchemist</i>, <i>obelisks</i> and <i>obelisk's</i>, <i>servitors</i> and <i>erasures</i> from the added
    ///     stems (source morphology), while a pronouncer without the corrections derives them from the dictionary's entry (the
    ///     faults that were heard: <i>espied</i> with the vowel and stress of the name, <i>alchemists</i> with the <c>CH</c>), a pronouncer without
    ///     the additions guesses them with the letter-to-sound model, the listed words are never derived (<i>espy's</i>,
    ///     <i>spied</i>, <i>spies</i>, <i>graveyard</i>, <i>gravely</i>, <i>legitimate</i>, <i>evacuated</i>, <i>evacuee</i>,
    ///     <i>evaluated</i>, <i>alchemy</i>) and the forms of the words that were already reviewed are what they were
    ///     (<i>mics</i>, <i>mic's</i>, <i>besmirched</i>, <i>besmirches</i>, <i>besmirching</i>, <i>evtols</i>, <i>papyruses</i>,
    ///     <i>papyrus's</i>, <i>Zhu's</i>) while <i>mic'd</i> and <i>Zhus</i>, whose derivation would differ, stay reviewed rows.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-2 row 3, flags-3 rows 3 and 7.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_FormsOfReviewedStems_AreDerivedFromTheStem()
    {
        // Arrange
        var reviewed = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var noCorrections = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));
        var noAdditions = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, additions: LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));
        var expected = new (string Word, string Pronunciation)[]
        {
            ("espied", "IH0 S P AY1 D"),
            ("espies", "IH0 S P AY1 Z"),
            ("espying", "IH0 S P AY1 IH0 NG"),
            ("alchemists", "AE1 L K AH0 M IH0 S T S"),
            ("alchemist's", "AE1 L K AH0 M IH0 S T S"),
            ("alchemists'", "AE1 L K AH0 M IH0 S T S"),
            ("Alchemists", "AE1 L K AH0 M IH0 S T S"),
            ("obelisks", "AA1 B AH0 L IH2 S K S"),
            ("obelisk's", "AA1 B AH0 L IH2 S K S"),
            ("servitors", "S ER1 V AH0 T ER0 Z"),
            ("erasures", "IH0 R EY1 SH ER0 Z"),
        };

        // Act / Assert: the forms follow the reviewed stems, from the morphology step
        foreach (var (word, pronunciation) in expected)
        {
            var pronounced = reviewed.Pronounce(word, null)!;
            Assert.Equal(pronunciation, pronounced.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Morphology, pronounced.Source);
        }

        // Assert: without the corrections the dictionary's stems give the heard faults; without the additions the model guesses
        Assert.Equal("EH1 S P IY0 D", noCorrections.Pronounce("espied", null)!.Pronunciation.ToString());
        Assert.Equal("AE1 L CH AH0 M IH0 S T S", noCorrections.Pronounce("alchemists", null)!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.LetterToSound, noAdditions.Pronounce("obelisks", null)!.Source);
        Assert.Equal(PronunciationSource.LetterToSound, noAdditions.Pronounce("servitors", null)!.Source);

        // Assert: a listed word is read as listed, never derived from a reviewed stem
        foreach (var word in new[] { "espy's", "spy", "spied", "spies", "graveyard", "gravely", "graves", "legitimate", "legitimize", "evacuated", "evacuee", "evaluated", "alchemy", "espionage", "espresso" })
        {
            var pronounced = reviewed.Pronounce(word, null)!;
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), pronounced.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, pronounced.Source);
        }

        // Assert: a word that is no form of a reviewed stem is not changed by the stems (the same answer with and without the tables)
        foreach (var word in new[] { "alchemical", "espial", "erasable", "servitude", "legitimately" })
        {
            Assert.Equal(noAdditions.Pronounce(word, null)!.Pronunciation.ToString(), reviewed.Pronounce(word, null)!.Pronunciation.ToString());
        }

        // Assert: the forms of the words reviewed in earlier rounds, now derived, are what the reviewed rows were
        Assert.Equal(
            ["M AY1 K S", "M AY1 K S", "B IH0 S M ER1 CH T", "B IH0 S M ER1 CH IH0 Z", "B IH0 S M ER1 CH IH0 NG", "IY2 V IY1 T AA2 L Z", "IY2 V IY1 T AA2 L Z", "P AH0 P AY1 R AH0 S IH0 Z", "P AH0 P AY1 R AH0 S IH0 Z", "JH UW1 Z"],
            new[] { "mics", "mic's", "besmirched", "besmirches", "besmirching", "evtols", "evtol's", "papyruses", "papyrus's", "Zhu's" }.Select(w => reviewed.Pronounce(w, null)!.Pronunciation.ToString()));

        // Assert: the two forms whose derivation would differ are reviewed rows of their own (the contraction of mic and would; the plural of Zhu, a row from the time the plural rule refused a capitalized word, with the sounds the derivation now gives too)
        Assert.Equal("M AY1 K T", reviewed.Pronounce("mic'd", null)!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce("mic'd", null)!.Source);
        Assert.Equal("JH UW1 Z", reviewed.Pronounce("Zhus", null)!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Lexicon, reviewed.Pronounce("Zhus", null)!.Source);
    }

    /// <summary>
    ///     Proves a word that the dictionary and the tables lack and that is a known stem plus a stress-neutral ending
    ///     (<i>hideousness</i>, <i>endurable</i>, <i>malevolence</i>, and the unflagged <i>detestable</i>, <i>unendurable</i>,
    ///     <i>unutterable</i>, <i>fearlessness</i>, <i>deniable</i>, <i>swimmable</i>) is read as the stem with its stress and the sound of
    ///     the ending, from the morphology step of the priority list, in any case of the first letter, where the letter-to-sound
    ///     model guessed (<i>hideousness</i> as <c>HH IH1 D AW0 S N AH0 S</c>); that every word of this shape that the
    ///     dictionary lists (<i>business</i>, <i>witness</i>, <i>harness</i>, <i>kindness</i>, <i>table</i>, <i>cable</i>,
    ///     <i>unable</i>, <i>honest</i>, <i>interest</i>, <i>forest</i>, <i>harvest</i>, <i>comment</i>, <i>augment</i>,
    ///     <i>violence</i>, <i>silence</i>, <i>excellence</i>, <i>reliable</i>, <i>preferable</i>, <i>admirable</i>,
    ///     <i>desirable</i>, <i>ablest</i>, <i>noblest</i>, <i>unless</i>) is the dictionary's and never derived; the inflection paths (<i>doing</i>,
    ///     <i>walkers</i>, <i>unfollowed</i>) are unchanged; and that a word with no known stem (<c>zorblax</c> plus <c>ness</c>) still goes to the model.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-2 row 8, flags-3 rows 1 and 2.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_DerivationalEndings_ReadTheStemWithItsStressPlusTheEnding()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var expected = new (string Word, string Pronunciation)[]
        {
            ("hideousness", "HH IH1 D IY0 AH0 S N AH0 S"),
            ("Hideousness", "HH IH1 D IY0 AH0 S N AH0 S"),
            ("endurable", "EH0 N D Y UH1 R AH0 B AH0 L"),
            ("malevolence", "M AH0 L EH1 V AH0 L AH0 N S"),
            ("detestable", "D IH0 T EH1 S T AH0 B AH0 L"),
            ("unendurable", "AH0 N EH0 N D Y UH1 R AH0 B AH0 L"),
            ("unutterable", "AH0 N AH1 T ER0 AH0 B AH0 L"),
            ("fearlessness", "F IH1 R L AH0 S N AH0 S"),
            ("deniable", "D IH0 N AY1 AH0 B AH0 L"),
            ("swimmable", "S W IH1 M AH0 B AH0 L"),
            ("merriment", "M EH1 R IY0 M AH0 N T"),
        };
        var listed = new[]
        {
            "business", "witness", "harness", "fitness", "awareness", "kindness", "brightness", "happiness", "unless", "table", "cable", "unable", "honest",
            "interest", "forest", "harvest", "comment", "augment", "violence", "silence", "excellence", "defiance", "existence", "reliable", "preferable",
            "admirable", "desirable", "regrettable", "workable", "careless", "ablest", "noblest", "doing", "walkers",
        };

        // Act / Assert: the stem's stress is kept and the word comes from the morphology step
        foreach (var (word, pronunciation) in expected)
        {
            var pronounced = pronouncer.Pronounce(word, null)!;
            Assert.Equal(pronunciation, pronounced.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Morphology, pronounced.Source);
            Assert.Single(pronounced.Pronunciation.Phones.ToArray(), phone => phone.Stress == 1);
        }

        // Assert: a listed word is the dictionary's, whatever stem and ending it seems to have
        foreach (var word in listed)
        {
            var pronounced = pronouncer.Pronounce(word, null)!;
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), pronounced.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, pronounced.Source);
        }

        // Assert: a word with no known stem is still the model's guess, and the inflected prefix form is unchanged
        Assert.Equal(PronunciationSource.LetterToSound, pronouncer.Pronounce("zorblax" + "ness", null)!.Source);
        Assert.Equal("AH0 N F AA1 L OW0 D", pronouncer.Pronounce("unfollowed", null)!.Pronunciation.ToString());
    }

    /// <summary>
    ///     Proves a word that is <i>here</i>, <i>there</i> or <i>where</i> joined to one of the prepositions of the dictionary's own
    ///     archaic compounds and that the dictionary lacks (<i>whereon</i>, <i>whereof</i>, <i>hereon</i>, <i>hereof</i>, <i>whereto</i>,
    ///     <i>thereat</i>, <i>therefrom</i>, <i>therewith</i>, <i>hereunto</i>, <i>thereunder</i>) is the adverb with a reduced vowel and the
    ///     preposition with its primary stress, from the morphology step of the priority list, in any case of the first letter, where
    ///     the letter-to-sound model guessed (<i>whereon</i> as <c>W IH1 R IY0 AH0 N</c>); that the rule reproduces the sounds of
    ///     all fourteen compounds that the dictionary lists, and their primary stress on the preposition in thirteen
    ///     (<i>thereto</i> has it on the adverb), exactly in seven; and that a listed compound, the other words that begin with the same
    ///     letters (<i>therefore</i>, <i>whereas</i>, <i>wherever</i>, <i>hereditary</i>, <i>heretic</i>, <i>heresy</i>, <i>therapy</i>,
    ///     <i>hereford</i>) and a compound with a word outside the class (<i>where</i> plus <i>onto</i>) are not changed.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-2 row 7.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_ArchaicCompounds_AreTheAdverbPlusTheStressedPreposition()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var expected = new (string Word, string Pronunciation)[]
        {
            ("whereon", "W EH0 R AA1 N"),
            ("Whereon", "W EH0 R AA1 N"),
            ("whereof", "W EH0 R AH1 V"),
            ("hereon", "HH IH0 R AA1 N"),
            ("hereof", "HH IH0 R AH1 V"),
            ("whereto", "W EH0 R T UW1"),
            ("thereat", "DH EH0 R AE1 T"),
            ("therefrom", "DH EH0 R F R AH1 M"),
            ("therewith", "DH EH0 R W IH1 DH"),
            ("hereunto", "HH IH0 R AH1 N T UW0"),
            ("thereunder", "DH EH0 R AH1 N D ER0"),
            ("whereunto", "W EH0 R AH1 N T UW0"),
        };
        var listed = new[]
        {
            "hereafter", "hereby", "herein", "herewith", "thereafter", "thereby", "therein", "thereof", "thereon", "thereto", "thereupon",
            "whereby", "wherein", "whereupon",
        };
        var unchanged = new[] { "where", "there", "here", "whereas", "wherever", "therefore", "hereditary", "heretic", "heresy", "therapy", "hereford", "thereabouts", "Thereon" };

        // Act / Assert: the adverb with a reduced vowel and the stressed preposition, from the morphology step
        foreach (var (word, pronunciation) in expected)
        {
            var pronounced = pronouncer.Pronounce(word, null)!;
            Assert.Equal(pronunciation, pronounced.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Morphology, pronounced.Source);
        }

        // Assert: the rule reproduces the dictionary's own compounds (the sounds of all, the stress of the preposition in 13, the whole pronunciation in 7)
        static string Sounds(Pronunciation p) => string.Join(' ', p.Phones.ToArray().Select(phone => phone.BaseSymbol switch { "AO" => "AA", "TH" => "DH", var other => other }));
        var sameSounds = 0;
        var stressedPreposition = 0;
        var exact = 0;
        foreach (var word in listed)
        {
            var rule = pronouncer.TryArchaicCompound(word)!;
            var dictionary = CmuLexicon.Default.Lookup(word);
            sameSounds += dictionary.Any(variant => Sounds(variant) == Sounds(rule)) ? 1 : 0;
            stressedPreposition += dictionary.Any(variant => LastPrimaryIndex(variant) == LastPrimaryIndex(rule)) ? 1 : 0;
            exact += dictionary.Any(variant => variant.Equals(rule)) ? 1 : 0;
        }

        Assert.Equal(14, sameSounds);
        Assert.Equal(13, stressedPreposition);
        Assert.Equal(7, exact);

        // Assert: a listed word and the words that merely begin with the same letters are the dictionary's, and a word outside the class is the model's
        foreach (var word in unchanged)
        {
            var pronounced = pronouncer.Pronounce(word, null)!;
            Assert.Equal(CmuLexicon.Default.Lookup(word)[0].ToString(), pronounced.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Lexicon, pronounced.Source);
        }

        Assert.Equal(PronunciationSource.LetterToSound, pronouncer.Pronounce("where" + "onto", null)!.Source);
    }

    /// <summary>Gets the index of the last primary-stressed vowel of a pronunciation, or -1.</summary>
    /// <param name="pronunciation">The pronunciation.</param>
    /// <returns>The index.</returns>
    private static int LastPrimaryIndex(Pronunciation pronunciation) =>
        Array.FindLastIndex(pronunciation.Phones.ToArray(), phone => phone.IsVowel && phone.Stress == 1);

    /// <summary>
    ///     Proves a word that ends in <c>is</c> or <c>us</c>, that the dictionary and the additions lack and whose stem the dictionary
    ///     lists with a final <c>i</c> or <c>u</c>, is the plural of that stem (<i>tsunamis</i>, <i>yetis</i>, <i>emus</i>), from
    ///     the morphology step of the priority list, where the letter-to-sound model guessed a nonsense word, whatever the case of its
    ///     first letter (the first word of a sentence is capitalized: <i>Tsunamis</i>, <i>Yetis</i>, <i>Emus</i>, and the shouted
    ///     <i>TSUNAMIS</i>); and that it is not applied to a word written as an initialism (<i>HSUS</i>, <i>YETIS</i>), to a word whose
    ///     stem is not listed (<i>analysis</i>, <i>virus</i>, <i>campus</i>, <i>Zorblus</i>) or to a word the dictionary lists
    ///     (<i>taxis</i>, <i>menus</i>, <i>Willis</i>, <i>Paris</i>, <i>Alexis</i>, <i>Davis</i>, <i>Lewis</i>, <i>bonus</i>, <i>status</i>,
    ///     <i>gurus</i>, which keep their own pronunciation). The stem is read as a word on its own, so the corrected
    ///     <i>tsunami</i> (the sound without the audible t, as the owner prefers) gives <i>tsunamis</i> the same sound. Measured on the
    ///     48,746 distinct spellings of the repository's text corpora, case kept: of the 21 capitalized spellings that end in <c>is</c>
    ///     or <c>us</c> and have a listed stem ending in <c>i</c> or <c>u</c>, twenty are listed words (names such as <i>Willis</i>,
    ///     <i>Alexis</i>, <i>Davis</i>, <i>Lewis</i>, and <i>His</i>, <i>This</i>) that never reach the rule, one is unlisted and a plural
    ///     (<i>Tsunamis</i>, now right) and one is an initialism (<i>HSUS</i>), which the rule leaves to its letter names.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-5 row 2; word probe listening, item 12.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_PluralOfAWordEndingInAVowelLetter_IsTheStemWithThePluralEnding()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);
        var uncorrected = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default, LexiconCorrections.Parse(new StringReader("word\tarpabet\tnote\n")));

        // Act
        var stems = new[] { ("tsunamis", "tsunami"), ("yetis", "yeti"), ("yogis", "yogi"), ("delis", "deli"), ("emus", "emu"), ("tofus", "tofu") };
        var derived = stems.Select(s => pronouncer.Pronounce(s.Item1, null)!).ToArray();
        var possessive = pronouncer.Pronounce("tsunami\u2019s", null)!;
        var listed = new[] { "taxis", "menus", "Willis", "Paris", "bonus", "status", "gurus", "Alexis", "Davis", "Lewis", "basis", "analysis", "virus", "campus", "glass" };

        // Assert: the stem, as a word on its own, with the plural ending Z (a vowel before it), from the morphology step
        for (var i = 0; i < stems.Length; i++)
        {
            Assert.Equal(PronunciationSource.Morphology, derived[i].Source);
            Assert.Equal(pronouncer.Pronounce(stems[i].Item2, null)!.Pronunciation + " Z", derived[i].Pronunciation.ToString());
        }

        // Assert: the apostrophe path was already right and agrees with the bare plural
        Assert.Equal(derived[0].Pronunciation.ToString(), possessive.Pronunciation.ToString());

        // Assert: tsunamis is the corrected stem (the dictionary's second variant, without the t) and a pronouncer with no corrections derives the dictionary's first
        Assert.Equal("S UW0 N AA1 M IY0 Z", derived[0].Pronunciation.ToString());
        Assert.Equal("T S UW0 N AA1 M IY0 Z", uncorrected.Pronounce("tsunamis", null)!.Pronunciation.ToString());

        // Assert: the capitalized plural (the first word of a sentence) and the shouted one are the plural too, where the letter-to-sound model guessed
        foreach (var (word, plural) in new[] { ("Tsunamis", "S UW0 N AA1 M IY0 Z"), ("TSUNAMIS", "S UW0 N AA1 M IY0 Z"), ("Yetis", "Y EH1 T IY0 Z"), ("Yogis", "Y OW1 G IY0 Z"), ("Emus", "IY1 M Y UW2 Z"), ("Delis", "D EH1 L IY0 Z"), ("Tofus", "T OW1 F UW0 Z") })
        {
            var pronounced = pronouncer.Pronounce(word, null)!;
            Assert.Equal(plural, pronounced.Pronunciation.ToString());
            Assert.Equal(PronunciationSource.Morphology, pronounced.Source);
        }

        // Assert: a word written as an initialism keeps its letter names (HSUS is not the plural of hsu), an unlisted stem keeps the letter-to-sound guess
        Assert.Equal(PronunciationSource.Spelled, pronouncer.Pronounce("HSUS", null)!.Source);
        Assert.Equal(PronunciationSource.Spelled, pronouncer.Pronounce("YETIS", null)!.Source);
        Assert.Equal(PronunciationSource.LetterToSound, pronouncer.Pronounce("Zorblus", null)!.Source);
        Assert.Equal(PronunciationSource.LetterToSound, pronouncer.Pronounce("zorblus", null)!.Source);

        // Assert: a word the dictionary lists keeps its own pronunciation and source
        foreach (var word in listed)
        {
            var pronounced = pronouncer.Pronounce(word, null)!;
            Assert.Equal(PronunciationSource.Lexicon, pronounced.Source);
            Assert.Equal(CmuLexicon.Default.Lookup(word.ToLowerInvariant())[0].ToString(), pronounced.Pronunciation.ToString());
        }
    }

    /// <summary>
    ///     Proves the plural, the possessive and the plural possessive of a word written as an initialism (two to five capitals
    ///     with a vowel, then a lower-case <c>s</c>, <c>'s</c>, <c>’s</c> or <c>s'</c>) are spoken like the stem (<i>AICs</i> is
    ///     the letter names of <i>AIC</i> and the ending, <i>GIFs</i> and <i>UAVs</i> the same), with the stem's source, where the
    ///     letter-to-sound model guessed a word for each; the ending is <c>Z</c> after a vowel (<i>C</i>) and <c>IH0 Z</c> after
    ///     <c>S</c> (<i>USGS's</i>); and the words the rule must not change keep the pronunciation and source they had:
    ///     one capital (<i>Is</i>, <i>As</i>, <i>Its</i>), no vowel or Roman numeral letters only (<i>PCs</i>, <i>CDs</i>, <i>IDs</i>),
    ///     dictionary stems (<i>NASAs</i>, <i>LEGOs</i>, <i>UFOs</i>, <i>OKs</i>, <i>ABCs</i>, <i>CEOs</i>), other case patterns
    ///     (<i>PhDs</i>, <i>iOS</i>), the shouted <i>AICS</i> and the lower-case <i>aics</i>.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice am_adam, flags-7 rows 6 and 7.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_PluralAndPossessiveOfAnInitialism_AreTheStemWithTheEnding()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var aic = pronouncer.Pronounce("AIC", null)!;
        var forms = new[] { "AICs", "AIC's", "AIC\u2019s", "AICs'", "AICs\u2019" }.Select(w => pronouncer.Pronounce(w, null)!).ToArray();
        var usgs = pronouncer.Pronounce("USGS", null)!;
        var usgsForms = new[] { "USGSs", "USGS's" }.Select(w => pronouncer.Pronounce(w, null)!).ToArray();
        var other = new[] { "GIFs", "UAVs" }.Select(w => (Plural: pronouncer.Pronounce(w, null)!, Stem: pronouncer.Pronounce(w[..^1], null)!)).ToArray();

        // Assert: the plural, the possessive and the plural possessive are the letter names of the stem (A I C) and the voiced ending
        Assert.Equal("EY1 AY1 S IY1", aic.Pronunciation.ToString());
        Assert.All(forms, w => Assert.Equal(aic.Pronunciation + " Z", w.Pronunciation.ToString()));
        Assert.All(forms, w => Assert.Equal(PronunciationSource.Spelled, w.Source));

        // Assert: after a sibilant the ending is syllabic
        Assert.All(usgsForms, w => Assert.Equal(usgs.Pronunciation + " IH0 Z", w.Pronunciation.ToString()));

        // Assert: GIF and UAV, which were spelled as singulars and guessed as plurals, are consistent with their stems
        Assert.All(other, pair => Assert.Equal(pair.Stem.Pronunciation + (pair.Stem.Pronunciation[pair.Stem.Pronunciation.Count - 1].IsVoiceless ? " S" : " Z"), pair.Plural.Pronunciation.ToString()));
        Assert.All(other, pair => Assert.Equal(PronunciationSource.Spelled, pair.Plural.Source));

        // Assert: the counter-examples keep the pronunciation and the source they had
        var controls = new (string Word, PronunciationSource Source)[]
        {
            ("Is", PronunciationSource.Lexicon), ("As", PronunciationSource.Lexicon), ("Its", PronunciationSource.Lexicon), ("PCs", PronunciationSource.Lexicon),
            ("CDs", PronunciationSource.Lexicon), ("IDs", PronunciationSource.Lexicon), ("AIs", PronunciationSource.Lexicon), ("NASAs", PronunciationSource.Morphology),
            ("LEGOs", PronunciationSource.Morphology), ("UFOs", PronunciationSource.Lexicon), ("OKs", PronunciationSource.Morphology), ("ABCs", PronunciationSource.Lexicon),
            ("CEOs", PronunciationSource.Morphology), ("PhDs", PronunciationSource.Morphology), ("iOS", PronunciationSource.Lexicon), ("aics", PronunciationSource.LetterToSound),
        };
        foreach (var (word, source) in controls)
        {
            Assert.Equal(source, pronouncer.Pronounce(word, null)!.Source);
        }

        Assert.Equal(aic.Pronunciation + " EH1 S", pronouncer.Pronounce("AICS", null)!.Pronunciation.ToString());
        Assert.Equal(CmuLexicon.Default.Lookup("is")[0].ToString(), pronouncer.Pronounce("Is", null)!.Pronunciation.ToString());
    }

    /// <summary>
    ///     Proves a word the dictionary lacks that is written as two to five capitals with a vowel is spelled by the letter
    ///     names (each letter keeping its stressed vowel), while the same letters in lower case or title case, letters of
    ///     Roman numerals only, a dictionary word written in capitals (<i>NASA</i>) and a reviewed addition (<i>COVID</i>) are
    ///     not.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_UnknownCapitals_AreSpelledByTheLetterNames()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var usgs = pronouncer.Pronounce("USGS", null);
        var title = pronouncer.Pronounce("Usgs", null);
        var roman = pronouncer.Pronounce("VII", null);
        var nasa = pronouncer.Pronounce("NASA", null);
        var covid = pronouncer.Pronounce("COVID", null);

        // Assert
        Assert.Equal("Y UW1 EH1 S JH IY1 EH1 S", usgs!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Spelled, usgs.Source);
        Assert.Equal(PronunciationSource.LetterToSound, title!.Source);
        Assert.Equal(PronunciationSource.LetterToSound, roman!.Source);
        Assert.Equal("N AE1 S AH0", nasa!.Pronunciation.ToString());
        Assert.Equal("K OW1 V IH0 D", covid!.Pronunciation.ToString());
    }

    /// <summary>
    ///     Proves a combining form (<i>bio-</i>, <i>electro-</i>, <i>micro-</i> ...) before a root of three or more syllables
    ///     or one stressed after its first syllable has the secondary stress and the root keeps the primary, hyphenated or
    ///     closed, while before a short root stressed first it carries the primary stress like the first element of any
    ///     compound, and a compound of two words keeps its first-element stress.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <param name="expected">The expected pronunciation.</param>
    [Theory]
    [InlineData("bio-mechanical", "B AY2 OW0 M AH0 K AE1 N IH0 K AH0 L")]
    [InlineData("biomechanical", "B AY2 OW0 M AH0 K AE1 N IH0 K AH0 L")]
    [InlineData("neuro-imaging", "N UH2 R OW0 IH1 M IH0 JH IH0 NG")]
    [InlineData("ultra-modern", "AH2 L T R AH0 M AA1 D ER0 N")]
    [InlineData("bio-weapon", "B AY1 OW0 W EH2 P AH0 N")]
    [InlineData("bookshelf", "B UH1 K SH EH2 L F")]
    [InlineData("sun-light", "S AH1 N L AY2 T")]
    public void WordPronouncer_Pronounce_CombiningForm_LeavesTheStressOnALongRoot(string word, string expected)
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var pronounced = pronouncer.Pronounce(word, null);

        // Assert
        Assert.Equal(expected, pronounced!.Pronunciation.ToString());
    }

    /// <summary>
    ///     Proves a British spelling the dictionary lacks is pronounced as the dictionary's American spelling of the word
    ///     (one rule or several together), while a capitalized word, which may be a name, is not respelled.
    /// </summary>
    /// <param name="word">The British spelling.</param>
    /// <param name="expected">The dictionary pronunciation of its American spelling.</param>
    [Theory]
    [InlineData("manoeuvring", "M AH0 N UW1 V ER0 IH0 NG")]
    [InlineData("manoeuvre", "M AH0 N UW1 V ER0")]
    [InlineData("analyse", "AE1 N AH0 L AY2 Z")]
    [InlineData("civilisation", "S IH2 V AH0 L IH0 Z EY1 SH AH0 N")]
    [InlineData("oesophagus", "IH0 S AA1 F AH0 G AH0 S")]
    [InlineData("paediatric", "P IY2 D IY0 AE1 T R IH0 K")]
    [InlineData("calibre", "K AE1 L AH0 B ER0")]
    [InlineData("anaemia", "AH0 N IY1 M IY0 AH0")]
    public void WordPronouncer_Pronounce_BritishSpelling_IsTheAmericanDictionaryWord(string word, string expected)
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var british = pronouncer.Pronounce(word, null);
        var capitalized = pronouncer.Pronounce(char.ToUpperInvariant(word[0]) + word[1..], null);

        // Assert
        Assert.Equal(expected, british!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Morphology, british.Source);
        Assert.Equal(PronunciationSource.LetterToSound, capitalized!.Source);
    }

    /// <summary>
    ///     Proves a capitalized word in <i>-mouth</i> that the dictionary lacks is an English place name with the reduced last
    ///     element of <i>Portsmouth</i> (<c>M AH0 TH</c>) after its first element, while a lower-case one keeps the full vowel.
    /// </summary>
    [Fact]
    public void WordPronouncer_Pronounce_PlaceNameInMouth_HasTheReducedLastElement()
    {
        // Arrange
        var pronouncer = new WordPronouncer(CmuLexicon.Default, ReadingPronunciations.Default, LetterToSound.Default);

        // Act
        var rhinemouth = pronouncer.Pronounce("Rhinemouth", null);
        var tynemouth = pronouncer.Pronounce("Tynemouth", null);
        var listed = pronouncer.Pronounce("Portsmouth", null);
        var common = pronouncer.Pronounce("loudmouth", null);

        // Assert
        Assert.Equal("R AY1 N M AH0 TH", rhinemouth!.Pronunciation.ToString());
        Assert.Equal(PronunciationSource.Morphology, rhinemouth.Source);
        Assert.EndsWith("M AH0 TH", tynemouth!.Pronunciation.ToString(), StringComparison.Ordinal);
        Assert.Equal("P AO1 R T S M AH0 TH", listed!.Pronunciation.ToString());
        Assert.DoesNotContain("AH0 TH", common!.Pronunciation.ToString(), StringComparison.Ordinal);
    }
    /// <summary>
    ///     Proves every word of the dictionary (all 124,926 headwords) is pronounced by the phonemizer exactly as the
    ///     dictionary lists it (its first variant, the velar comparative first for the adjectives in <i>ng</i>), whatever
    ///     the morphology rules, the prefix rule or the letter-to-sound model would derive, with the reviewed corrections
    ///     the only exceptions; a trailing apostrophe of the headword (the dropped-g headwords) is part of the word.
    /// </summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_EveryDictionaryWord_IsPronouncedAsTheDictionaryListsItExceptTheCorrections()
    {
        // Arrange
        var words = 0;
        var wrong = new List<string>();
        var notFromTheLexicon = new List<string>();

        // Act
        foreach (var entry in CmuLexicon.Default.Entries())
        {
            words++;
            var expected = LexiconCorrections.Default.TryGet(entry.Word, out var correction)
                ? correction
                : Morphology.OrderVariants(entry.Word, entry.Pronunciations, CmuLexicon.Default)[0];
            var item = Assert.Single(Phonemizer.Phonemize(entry.Word).Items);
            if (item.Arpabet != expected.ToString())
            {
                wrong.Add($"{entry.Word}: expected {expected}, got {item.Arpabet}");
            }

            if (item.Source != PronunciationSource.Lexicon)
            {
                notFromTheLexicon.Add($"{entry.Word}: {item.Source}");
            }
        }

        // Assert: nothing was derived where the dictionary has an entry
        Assert.Equal(124926, words);
        Assert.Empty(wrong);
        Assert.Empty(notFromTheLexicon);
    }

    /// <summary>Proves a word that the lexicon lists with a trailing apostrophe (the dropped-g headwords) keeps it (it is not a closing quote), while the apostrophe after another word stays a quote mark and the plural possessive keeps its own rule.</summary>
    [Fact]
    public void PhonemizerSubsystem_Phonemize_TrailingApostropheOfALexiconWord_StaysInTheWord()
    {
        // Arrange: the dictionary's headwords that end in an apostrophe after n (there are forty-one)
        var droppedG = CmuLexicon.Default.Entries().Where(e => e.Word.EndsWith("in'", StringComparison.Ordinal)).ToList();
        var first = droppedG[0];
        var second = droppedG[^1];

        // Act
        var result = Phonemizer.Phonemize($"He was {first.Word} and {second.Word} home, the dogs' bones, and 'quoted' words.");

        // Assert: the two are words of their own with the dictionary's sounds, and so is every other one alone
        Assert.Equal(41, droppedG.Count);
        Assert.Equal(["He", "was", first.Word, "and", second.Word, "home"], result.Items.Where(i => i.Kind == PhonemizedItemKind.Word).Take(6).Select(i => i.Text));
        Assert.Equal(first.Pronunciations[0].ToString(), result.Items.Single(i => i.Text == first.Word).Arpabet);
        Assert.Equal(second.Pronunciations[0].ToString(), result.Items.Single(i => i.Text == second.Word).Arpabet);
        Assert.All(droppedG, entry => Assert.Equal(entry.Word, Assert.Single(Phonemizer.Phonemize(entry.Word).Items).Text));

        // Assert: the plural possessive is one word and the quote marks around a word that is not listed stay marks
        Assert.Contains(result.Items, i => i.Text == "dogs'");
        Assert.Contains(result.Items, i => i.Kind == PhonemizedItemKind.Punctuation && i.Text == "'");
        Assert.Contains(result.Items, i => i.Kind == PhonemizedItemKind.Word && i.Text == "quoted");
    }

    /// <summary>Creates a reading annotation.</summary>
    /// <param name="start">The span start.</param>
    /// <param name="length">The span length.</param>
    /// <param name="id">The reading id.</param>
    /// <returns>The annotation.</returns>
    private static SegmentAnnotation Reading(int start, int length, string id) => new(start, length, TextEnAnnotations.Reading, id);

    /// <summary>Creates a pronunciation annotation.</summary>
    /// <param name="start">The span start.</param>
    /// <param name="length">The span length.</param>
    /// <param name="value">The <c>scheme:phonemes</c> value.</param>
    /// <returns>The annotation.</returns>
    private static SegmentAnnotation Pronunciation(int start, int length, string value) => new(start, length, TextEnAnnotations.Pronunciation, value);

    /// <summary>Creates a normalization annotation.</summary>
    /// <param name="start">The span start.</param>
    /// <param name="length">The span length.</param>
    /// <param name="value">The spoken replacement.</param>
    /// <returns>The annotation.</returns>
    private static SegmentAnnotation Norm(int start, int length, string value) => new(start, length, TextEnAnnotations.Normalized, value);

    /// <summary>Creates a spell-out annotation.</summary>
    /// <param name="start">The span start.</param>
    /// <param name="length">The span length.</param>
    /// <param name="value">The letters, separated by single spaces.</param>
    /// <returns>The annotation.</returns>
    private static SegmentAnnotation Spell(int start, int length, string value) => new(start, length, TextEnAnnotations.SpellOut, value);
}
