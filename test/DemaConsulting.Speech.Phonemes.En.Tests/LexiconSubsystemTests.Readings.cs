using DemaConsulting.Speech.Phonemes.En.LexiconSubsystem;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Phonemes.En.Tests;

/// <summary>
///     Lexicon subsystem tests, reading pronunciations part: the subsystem contract that every reading id and every
///     (spelling, reading) pair of the English text analysis inventory resolves to a pronunciation, with every gap
///     explicit, and the tests of the ReadingPronunciations unit (headword, inflection, form override, gap and table
///     parsing). The reviewed sentence per reading id is the system test <c>SpeechPhonemesEn_ReadingGolden_*</c>.
/// </summary>
public sealed partial class LexiconSubsystemTests
{
    /// <summary>Proves the table has a row for exactly every reading id of the inventory and that every <c>cmu#N</c> row is that variant of the lexicon.</summary>
    [Fact]
    public void LexiconSubsystem_Readings_Table_CoversTheInventoryAndMatchesTheLexicon()
    {
        // Arrange
        var inventoryIds = ReadingInventory.Default.ReadingIds.ToHashSet(StringComparer.Ordinal);
        var tableIds = ReadingPronunciations.Default.Entries.Select(e => e.ReadingId).ToHashSet(StringComparer.Ordinal);

        // Act: every provenance-tagged row of the lexicon kind must be the named variant
        var wrongVariants = ReadingPronunciations.Default.Entries
            .Where(e => e.Source.StartsWith("cmu#", StringComparison.Ordinal))
            .Where(e =>
            {
                var variants = CmuLexicon.Default.Lookup(ReadingPronunciations.LemmaOf(e.ReadingId));
                var number = int.Parse(e.Source.AsSpan(4), System.Globalization.CultureInfo.InvariantCulture);
                return number > variants.Count || !variants[number - 1].Equals(e.Pronunciation);
            })
            .Select(e => e.ReadingId)
            .ToList();

        // Assert
        Assert.Equal(398, inventoryIds.Count);
        Assert.True(inventoryIds.SetEquals(tableIds));
        Assert.Empty(wrongVariants);
    }

    /// <summary>Proves every (form, reading id) pair of the inventory resolves to a non-empty pronunciation, and that the gap list is explicit and empty.</summary>
    [Fact]
    public void LexiconSubsystem_Readings_Resolve_EveryInventoryPair_ResolvesWithNoSilentGap()
    {
        // Arrange: the committed copy of the inventory's form table, checked against the embedded inventory first
        var pairs = ReadTsv("forms.tsv").Select(f => (Form: f[0], ReadingId: f[1])).ToList();
        var embeddedMatches = pairs.GroupBy(p => p.Form, StringComparer.Ordinal)
            .All(g => g.Select(p => p.ReadingId).Order(StringComparer.Ordinal)
                .SequenceEqual(ReadingInventory.Default.CandidatesFor(g.Key).Order(StringComparer.Ordinal)));
        var listedGaps = ReadTsv("reading-gaps.tsv").Select(f => (Form: f[0], ReadingId: f[1])).ToHashSet();

        // Act
        var unresolved = pairs
            .Where(p => !ReadingPronunciations.Default.TryResolve(p.Form, p.ReadingId, out var pronunciation) || pronunciation is null || pronunciation.Count == 0)
            .ToList();

        // Assert: 863 pairs, the same as the embedded inventory; nothing unresolved that is not listed; the target is zero gaps
        var unlisted = unresolved.Where(p => !listedGaps.Contains(p)).ToList();
        var staleGaps = listedGaps.Where(g => !unresolved.Contains(g)).ToList();
        Assert.Equal(863, pairs.Count);
        Assert.True(embeddedMatches);
        Assert.Empty(unlisted);
        Assert.Empty(staleGaps);
        Assert.Empty(unresolved);
    }

    /// <summary>Proves one spelling under one reading resolves from the table: the headword as listed, a regular inflection by the morphology rules, and an explicit form override that beats them.</summary>
    [Fact]
    public void ReadingPronunciations_TryResolve_HeadwordInflectionAndOverride_ResolveFromTheTables()
    {
        // Arrange
        var tables = ReadingPronunciations.Default;

        // Act
        var headword = tables.TryResolve("record", "record.noun", out var noun);
        var verb = tables.TryResolve("record", "record.verb", out var verbPronunciation);
        var inflected = tables.TryResolve("records", "record.noun", out var plural);
        var overridden = tables.TryResolve("does", "do.verb", out var does);

        // Assert: the headword as listed (noun stress first, verb stress second), the ending by the rules, the override as listed
        Assert.True(headword);
        Assert.Equal("R EH1 K ER0 D", noun!.ToString());
        Assert.True(verb);
        Assert.Equal("R AH0 K AO1 R D", verbPronunciation!.ToString());
        Assert.True(inflected);
        Assert.Equal("R EH1 K ER0 D Z", plural!.ToString());
        Assert.True(overridden);
        Assert.Equal("D AH1 Z", does!.ToString());
    }

    /// <summary>
    ///     Proves the three readings of <i>id</i> resolve to their own pronunciations: the identifier as the letters I and D (a
    ///     pronunciation CMUdict lists only for the plural), the contraction as <i>I'd</i> and the Freudian id as the
    ///     dictionary's own <i>id</i>; the plural <i>ids</i> follows the identifier by the morphology rules and is a form of the
    ///     identifier only.
    /// </summary>
    [Fact]
    public void ReadingPronunciations_TryResolve_IdReadings_ResolveToTheirOwnPronunciations()
    {
        // Arrange
        var tables = ReadingPronunciations.Default;

        // Act
        var identifier = tables.TryResolve("id", "id.identifier", out var letters);
        var capitalized = tables.TryResolve("id", "id.contraction", out var contraction);
        var psyche = tables.TryResolve("id", "id.psyche", out var freudian);
        var plural = tables.TryResolve("ids", "id.identifier", out var letterPlural);
        var pluralCandidates = ReadingInventory.Default.CandidatesFor("ids");
        var singularCandidates = ReadingInventory.Default.CandidatesFor("id");

        // Assert
        Assert.True(identifier);
        Assert.Equal("AY1 D IY1", letters!.ToString());
        Assert.True(capitalized);
        Assert.Equal("AY1 D", contraction!.ToString());
        Assert.True(psyche);
        Assert.Equal("IH1 D", freudian!.ToString());
        Assert.True(plural);
        Assert.Equal("AY1 D IY1 Z", letterPlural!.ToString());

        // Assert: the identifier comes first (the tie-break of the classifier), and the plural is only the identifier's
        Assert.Equal(["id.identifier", "id.contraction", "id.psyche"], singularCandidates);
        Assert.Equal(["id.identifier"], pluralCandidates);
    }

    /// <summary>
    ///     Proves the compounds of <i>read</i> take the pronunciation of their form override under both readings, the stress of
    ///     the compound on the head (<i>reread</i>, <i>misread</i>, <i>proofread</i>), while the headword and its regular
    ///     inflections keep resolving as before and the compound has no resolution under a reading of another lemma.
    /// </summary>
    [Fact]
    public void ReadingPronunciations_TryResolve_CompoundsOfRead_ResolveFromTheFormOverrides()
    {
        // Arrange
        var tables = ReadingPronunciations.Default;

        // Act
        var resolved = new[] { "reread", "misread", "proofread" }
            .SelectMany(form => new[] { "read.past", "read.present" }.Select(id => (Form: form, Id: id, Found: tables.TryResolve(form, id, out var p), Text: p?.ToString())))
            .ToList();
        var headword = tables.TryResolve("read", "read.past", out var past);
        var inflected = tables.TryResolve("reads", "read.present", out var third);
        var wrongLemma = tables.TryResolve("reread", "record.noun", out var none);

        // Assert
        Assert.All(resolved, r => Assert.True(r.Found, $"{r.Form} {r.Id}"));
        Assert.Equal(
            ["R IY2 R EH1 D", "R IY2 R IY1 D", "M IH0 S R EH1 D", "M IH0 S R IY1 D", "P R UW1 F R EH2 D", "P R UW1 F R IY2 D"],
            resolved.Select(r => r.Text));
        Assert.True(headword);
        Assert.Equal("R EH1 D", past!.ToString());
        Assert.True(inflected);
        Assert.Equal("R IY1 D Z", third!.ToString());
        Assert.False(wrongLemma);
        Assert.Null(none);
    }

    /// <summary>Proves a pair that has no row, no regular inflection and no override is a gap that is reported, never a default.</summary>
    [Fact]
    public void ReadingPronunciations_TryResolve_UnknownReadingOrUnrelatedForm_IsAGap()
    {
        // Act
        var unknownReading = ReadingPronunciations.Default.TryResolve("record", "nonsense.reading", out var none1);
        var unrelatedForm = ReadingPronunciations.Default.TryResolve("cat", "record.noun", out var none2);

        // Assert
        Assert.False(unknownReading);
        Assert.Null(none1);
        Assert.False(unrelatedForm);
        Assert.Null(none2);
        Assert.Throws<ArgumentNullException>(() => ReadingPronunciations.Default.TryResolve(null!, "record.noun", out _));
    }

    /// <summary>Proves malformed tables are rejected with a format error naming the file and line, and a repeated reading id is rejected.</summary>
    [Fact]
    public void ReadingPronunciations_Parse_MalformedTables_AreRejected()
    {
        // Arrange
        const string header = "reading_id\tarpabet\tsource\n";
        const string overridesHeader = "form\treading_id\tarpabet\tnote\n";

        // Act and assert: a good table parses; a wrong source, a non-ARPAbet phone and a repeated id do not
        var good = ReadingPronunciations.Parse(new StringReader(header + "record.noun\tR EH1 K ER0 D\tauthored\n"), new StringReader(overridesHeader));
        Assert.Single(good.Entries);
        Assert.Throws<FormatException>(() => ReadingPronunciations.Parse(new StringReader(header + "record.noun\tR EH1 K ER0 D\tguessed\n"), new StringReader(overridesHeader)));
        Assert.Throws<FormatException>(() => ReadingPronunciations.Parse(new StringReader(header + "record.noun\tR QQ1 K\tauthored\n"), new StringReader(overridesHeader)));
        Assert.Throws<FormatException>(() => ReadingPronunciations.Parse(new StringReader(header + "a.b\tAH0\tauthored\na.b\tAH0\tauthored\n"), new StringReader(overridesHeader)));
    }

    /// <summary>
    ///     Proves the table of reviewed corrections: it parses (word, ARPAbet, note), rejects a malformed row, an upper-case word, a
    ///     repeated word and a phone that is not ARPAbet, and every row of the shipped table replaces the first
    ///     variant the dictionary lists for the word, which the pronouncer would take (so no row is dead and none adds a word; the
    ///     correction of <i>vehicle</i> is the dictionary's own second variant, which is not the first).
    /// </summary>
    [Fact]
    public void ReadingPronunciations_LexiconCorrections_ParseAndShippedTable_AreWellFormedAndEveryRowCorrectsAnEntry()
    {
        // Arrange
        const string header = "word\tarpabet\tnote\n";

        // Act
        var good = LexiconCorrections.Parse(new StringReader(header + "nobly\tN OW1 B L IY0\ta reason\n\ncat\tK AE1 T\tanother\n"));
        var found = good.TryGet("nobly", out var nobly);
        var missing = good.TryGet("dog", out _);

        // Assert: parsed rows, looked up by word
        Assert.Equal(2, good.Entries.Count);
        Assert.True(found);
        Assert.Equal("N OW1 B L IY0", nobly!.ToString());
        Assert.False(missing);
        Assert.Throws<FormatException>(() => LexiconCorrections.Parse(new StringReader(header + "nobly\tN OW1 B L IY0\n")));
        Assert.Throws<FormatException>(() => LexiconCorrections.Parse(new StringReader(header + "Nobly\tN OW1 B L IY0\tx\n")));
        Assert.Throws<FormatException>(() => LexiconCorrections.Parse(new StringReader(header + "nobly\tN QQ1\tx\n")));
        Assert.Throws<FormatException>(() => LexiconCorrections.Parse(new StringReader(header + "nobly\tN OW1\tx\nnobly\tN OW1\ty\n")));
        Assert.Throws<ArgumentNullException>(() => LexiconCorrections.Parse(null!));

        // Assert: every shipped correction replaces the entry of the dictionary that the pronouncer would take (the first variant)
        Assert.NotEmpty(LexiconCorrections.Default.Entries);
        Assert.All(
            LexiconCorrections.Default.Entries,
            pair =>
            {
                var listed = CmuLexicon.Default.Lookup(pair.Key);
                Assert.NotEmpty(listed);
                Assert.NotEqual(listed[0], pair.Value);
            });
    }

    /// <summary>
    ///     Proves the shipped table of reviewed additions is well formed and adds only words: every row is a word the
    ///     dictionary does not list (so an addition never shadows a dictionary entry), with a pronunciation.
    /// </summary>
    [Fact]
    public void ReadingPronunciations_LexiconAdditions_ShippedTable_AddsOnlyWordsTheDictionaryLacks()
    {
        // Act
        var additions = LexiconCorrections.Additions.Entries;

        // Assert
        Assert.Contains("agave", additions.Keys);
        Assert.Contains("aquiver", additions.Keys);
        Assert.Contains("papyrus", additions.Keys);
        Assert.Contains("besmirch", additions.Keys);
        Assert.Contains("vtol", additions.Keys);
        Assert.Contains("succubi", additions.Keys);
        Assert.Contains("incubi", additions.Keys);
        Assert.Contains("evtol", additions.Keys);
        Assert.Contains("mic'd", additions.Keys);
        Assert.Contains("zhus", additions.Keys);
        foreach (var word in new[] { "erasure", "servitor", "gibbous", "obelisk", "dodecahedron", "icosahedron", "hexahedron", "wendigo", "readme", "cerebrospinal", "cerebrum", "choroid", "cognitohazard", "genomic", "krylon", "appertain", "aquiline", "avoirdupois", "betrothal", "carcase", "chamois", "coadjutor", "iodoform", "piteously", "scarabaeus", "settee", "surplice", "twopence", "amantadine", "baloxavir", "creatinine", "hemodialysis", "oseltamivir", "peramivir", "rapivab", "relenza", "gitignore", "json", "vscode", "qubit", "usr", "artemis", "kanye", "saquon", "moriches" })
        {
            Assert.Contains(word, additions.Keys);
        }
        Assert.All(
            additions,
            pair =>
            {
                Assert.Empty(CmuLexicon.Default.Lookup(pair.Key));
                Assert.NotEqual(0, pair.Value.Count);
            });
    }
    /// <summary>Gets the path of a file in the test data folder beside the test assembly.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The full path.</returns>
    private static string TestDataPath(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", name);

    /// <summary>Reads the data rows of a tab-separated test data file.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The fields of each row after the header.</returns>
    private static IEnumerable<string[]> ReadTsv(string name) =>
        File.ReadLines(TestDataPath(name)).Skip(1).Where(l => l.Length > 0).Select(l => l.Split('\t'));
}
