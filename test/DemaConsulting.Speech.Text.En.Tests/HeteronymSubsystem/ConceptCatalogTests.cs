using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.HeteronymSubsystem;

/// <summary>
///     Unit tests for <see cref="ConceptCatalog"/>: the strict parsing of the two data tables, the meaning of every atom of
///     the rule language, the named examples of every concept, the equivalence of the compiled evaluator with a naive
///     reference interpreter, the golden activations through the real tagger, and the determinism, version and
///     fingerprint of the catalog.
/// </summary>
public sealed class ConceptCatalogTests
{
    /// <summary>The header line of the concepts table.</summary>
    private const string ConceptsHeader = "name\tfamily\tdescription\trule\tscope\n";

    /// <summary>The header line of the lists table.</summary>
    private const string ListsHeader = "list\twords\n";

    /// <summary>A valid lists table with one list, <c>alpha</c>.</summary>
    private const string ValidLists = ListsHeader + "alpha\tone two\n";

    /// <summary>A valid concepts table with one concept that uses the list <c>alpha</c>.</summary>
    private const string ValidConcepts = ConceptsHeader + "base\tfamily\tA concept.\tword[+1]=@alpha\tshared\n";

    /// <summary>The name of the examples file in the <c>TestData</c> folder.</summary>
    private const string ExamplesFileName = "concept-examples.tsv";

    /// <summary>The name of the golden activations file in the <c>TestData</c> folder.</summary>
    private const string ActivationsFileName = "concept-activations.tsv";

    /// <summary>The number of random sentences the equivalence property test compares.</summary>
    private const int RandomSentenceCount = 5000;

    /// <summary>The tag names, for random sentences.</summary>
    private static readonly string[] TagNames =
        ["ADJ", "ADP", "ADV", "AUX", "CCONJ", "DET", "INTJ", "NOUN", "NUM", "PART", "PRON", "PROPN", "PUNCT", "SCONJ", "SYM", "VERB", "X"];

    /// <summary>The punctuation marks, for random sentences.</summary>
    private static readonly string[] Marks = [",", ".", ";", ":", "-", "(", "?", "!", "\""];

    /// <summary>Function words and clitics the rules name, for random sentences.</summary>
    private static readonly string[] FunctionWords =
    [
        "the", "a", "to", "will", "can", "have", "is", "was", "not", "never", "n't", "of", "in", "and", "or", "but", "that", "which", "who", "how",
        "if", "as", "'s", "'re", "'m", "I", "they", "him", "three", "when", "because", "while", "though", "being",
    ];

    /// <summary>The word endings, for random words.</summary>
    private static readonly string[] Endings = ["", "s", "ed", "ing", "e", "t", "ate", "se"];

    /// <summary>
    ///     Gets the defective tables the strict parser must reject, each with the fragment its message must contain.
    /// </summary>
    public static TheoryData<string, string, string, string> Defects
    {
        get
        {
            var data = new TheoryData<string, string, string, string>();
            AddConceptDefects(data);
            AddRuleDefects(data);
            AddListDefects(data);
            AddLimitDefects(data);
            return data;
        }
    }

    /// <summary>Proves the embedded catalog holds the documented concept set: 80 uniquely named concepts in five families, the topics alone word-scoped.</summary>
    [Fact]
    public void ConceptCatalog_Embedded_HoldsTheShippedConceptSet()
    {
        // Act
        var catalog = ConceptCatalog.Embedded;

        // Assert
        Assert.Equal(80, catalog.Count);
        Assert.Equal(catalog.Count, catalog.Concepts.Select(c => c.Name).Distinct(StringComparer.Ordinal).Count());
        var families = catalog.Concepts.GroupBy(c => c.Family).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(
            new Dictionary<string, int> { ["tagger"] = 10, ["left context"] = 27, ["right context"] = 19, ["shape"] = 9, ["topic"] = 15 },
            families);
        Assert.All(catalog.Concepts, c => Assert.Equal(c.Family == "topic", c.IsWordScope));
        Assert.All(catalog.Concepts, c => Assert.False(string.IsNullOrWhiteSpace(c.Description) || string.IsNullOrWhiteSpace(c.Rule)));
    }

    /// <summary>Proves the embedded catalog is one shared instance.</summary>
    [Fact]
    public void ConceptCatalog_Embedded_IsLoadedOnce() => Assert.Same(ConceptCatalog.Embedded, ConceptCatalog.Embedded);

    /// <summary>Proves the version of the shipped catalog is 1.</summary>
    [Fact]
    public void ConceptCatalog_Version_IsOne() => Assert.Equal(1, ConceptCatalog.Version);

    /// <summary>Proves every concept has a feature key that is the feature hash of its name, so reordering the table changes no key, and the keys are unique and not the key of any other template.</summary>
    [Fact]
    public void ConceptCatalog_FeatureKey_IsTheFeatureHashOfTheNameAndUnique()
    {
        // Arrange
        var catalog = ConceptCatalog.Embedded;

        // Act
        var keys = Enumerable.Range(0, catalog.Count).Select(catalog.FeatureKey).ToArray();

        // Assert
        Assert.Equal(40u, ConceptCatalog.FeatureTemplate);
        Assert.Equal(catalog.Concepts.Select(concept => FeatureHashing.Feature(ConceptCatalog.FeatureTemplate, FeatureHashing.Fnv1a(concept.Name), 0)), keys);
        Assert.Equal(catalog.Count, keys.Distinct().Count());
    }

    /// <summary>Proves the same concepts in another table order keep their keys, so a model survives a reordering of the table (only an edit changes the hash of the tables).</summary>
    [Fact]
    public void ConceptCatalog_FeatureKey_TableOrder_DoesNotChangeTheKeys()
    {
        // Arrange: two concepts in both orders
        var first = "alpha\tfamily\tText.\ttag[-1]=DET\tshared\n";
        var second = "beta\tfamily\tText.\tword[+1]=@alpha\tshared\n";

        // Act
        var forward = ConceptCatalog.Parse(ConceptsHeader + first + second, ValidLists);
        var backward = ConceptCatalog.Parse(ConceptsHeader + second + first, ValidLists);

        // Assert
        Assert.Equal(forward.FeatureKey(0), backward.FeatureKey(1));
        Assert.Equal(forward.FeatureKey(1), backward.FeatureKey(0));
        Assert.NotEqual(forward.Sha256Hex, backward.Sha256Hex);
    }

    /// <summary>Proves the fingerprint is the SHA-256 of the bytes of the concepts table followed by the lists table.</summary>
    [Fact]
    public void ConceptCatalog_Sha256_IsTheHashOfTheEmbeddedTableBytes()
    {
        // Arrange: the raw bytes of the two embedded tables
        var bytes = ReadResourceBytes(ConceptCatalog.ConceptsResourceName).Concat(ReadResourceBytes(ConceptCatalog.ListsResourceName)).ToArray();

        // Act
        var catalog = ConceptCatalog.Embedded;

        // Assert
        Assert.Equal(32, catalog.Sha256.Length);
        Assert.Equal(SHA256.HashData(bytes), catalog.Sha256.ToArray());
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), catalog.Sha256Hex);
    }

    /// <summary>Proves a change of either table changes the fingerprint, and equal tables give equal fingerprints.</summary>
    [Fact]
    public void ConceptCatalog_Sha256_ChangesWithEitherTable()
    {
        // Act
        var baseline = ConceptCatalog.Parse(ValidConcepts, ValidLists).Sha256Hex;
        var repeated = ConceptCatalog.Parse(ValidConcepts, ValidLists).Sha256Hex;
        var otherConcepts = ConceptCatalog.Parse(ValidConcepts.Replace("A concept.", "Another concept.", StringComparison.Ordinal), ValidLists).Sha256Hex;
        var otherLists = ConceptCatalog.Parse(ValidConcepts, ValidLists.Replace("two", "three", StringComparison.Ordinal)).Sha256Hex;

        // Assert
        Assert.Equal(baseline, repeated);
        Assert.NotEqual(baseline, otherConcepts);
        Assert.NotEqual(baseline, otherLists);
        Assert.NotEqual(otherConcepts, otherLists);
    }

    /// <summary>Proves every defect of a table is reported as an <see cref="InvalidDataException"/> that names the defect.</summary>
    /// <param name="name">The case name, for the test report.</param>
    /// <param name="concepts">The concepts table text.</param>
    /// <param name="lists">The lists table text.</param>
    /// <param name="expected">The fragment the message must contain.</param>
    [Theory]
    [MemberData(nameof(Defects))]
    public void ConceptCatalog_Parse_DefectiveTable_ThrowsInvalidDataException(string name, string concepts, string lists, string expected)
    {
        // Act
        var exception = Assert.Throws<InvalidDataException>(() => ConceptCatalog.Parse(concepts, lists));

        // Assert
        Assert.True(exception.Message.Contains(expected, StringComparison.Ordinal), $"{name}: the message '{exception.Message}' does not contain '{expected}'.");
    }

    /// <summary>Proves a defect names the table, the line and the concept it was found in.</summary>
    [Fact]
    public void ConceptCatalog_Parse_DefectMessage_NamesTableLineAndConcept()
    {
        // Arrange: the defect is on line 3 of the concepts table
        var concepts = ValidConcepts + "second\tfamily\tText.\ttag[+1]=NOPE\tshared\n";

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => ConceptCatalog.Parse(concepts, ValidLists));

        // Assert
        Assert.StartsWith("concepts.tsv line 3 ('second'): ", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a null table is an argument error and not a table defect.</summary>
    [Fact]
    public void ConceptCatalog_Parse_NullTable_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => ConceptCatalog.Parse(null!, ValidLists));
        Assert.Throws<ArgumentNullException>(() => ConceptCatalog.Parse(ValidConcepts, null!));
    }

    /// <summary>Proves exactly 128 concepts are accepted and each one owns its bit in the 128-bit active set.</summary>
    [Fact]
    public void ConceptCatalog_Parse_ExactlyTheCap_IsAcceptedAndEveryBitIsUsable()
    {
        // Arrange: 127 concepts that hold for the first word and one that holds for the last word
        var rows = new StringBuilder(ConceptsHeader);
        rows.Append("base\tfamily\tText.\tword[+1]=@alpha\tshared\n");
        for (var i = 1; i < 127; i++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"first {i}\tfamily\tText.\tfirst\tshared\n");
        }

        rows.Append("last\tfamily\tText.\tlast\tshared\n");
        var catalog = ConceptCatalog.Parse(rows.ToString(), ValidLists);
        var (tokens, _) = AnnotatedSentence.Parse("[one/NOUN] two/NOUN");
        var last = AnnotatedSentence.Parse("one/NOUN [two/NOUN]").Target;

        // Act
        var atFirst = catalog.Evaluate(tokens, 0);
        var atLast = catalog.Evaluate(tokens, last);

        // Assert: bits 0 (the list word follows) to 126 hold at the first word, bit 127 only at the last
        Assert.Equal(128, catalog.Count);
        Assert.Equal(UInt128.MaxValue >> 1, atFirst);
        Assert.Equal(UInt128.One << 127, atLast);
    }

    /// <summary>Proves the meaning of every atom of the rule language on small hand-built sentences.</summary>
    /// <param name="rule">The rule under test.</param>
    /// <param name="annotated">The annotated sentence.</param>
    /// <param name="expected">Whether the rule must hold.</param>
    [Theory]
    [InlineData("target.tag=NOUN|VERB", "The/DET [lead/NOUN] ./PUNCT", true)]
    [InlineData("target.tag=NOUN|VERB", "The/DET [lead/ADJ] ./PUNCT", false)]
    [InlineData("!target.tag=NOUN", "The/DET [lead/VERB] ./PUNCT", true)]
    [InlineData("!target.tag=NOUN", "The/DET [lead/NOUN] ./PUNCT", false)]
    [InlineData("target.conf>=2", "The/DET [lead/NOUN?c2] ./PUNCT", true)]
    [InlineData("target.conf>=2", "The/DET [lead/NOUN?c1] ./PUNCT", false)]
    [InlineData("target.conf<=1", "The/DET [lead/NOUN?c1] ./PUNCT", true)]
    [InlineData("target.conf<=1", "The/DET [lead/NOUN?c2] ./PUNCT", false)]
    [InlineData("target.shape=lower", "The/DET [lead/NOUN] ./PUNCT", true)]
    [InlineData("target.shape=capital", "The/DET [A/NOUN] ./PUNCT", true)]
    [InlineData("target.shape=allcaps", "The/DET [NATO/PROPN] ./PUNCT", true)]
    [InlineData("target.shape=initcap", "The/DET [Lead/PROPN] ./PUNCT", true)]
    [InlineData("target.shape=mixed", "The/DET [iPhone/PROPN] ./PUNCT", true)]
    [InlineData("target.shape=digits", "The/DET [1999/NUM] ./PUNCT", true)]
    [InlineData("target.shape=nonword", "The/DET [-/PUNCT] ./PUNCT", true)]
    [InlineData("target.shape=initcap|allcaps", "The/DET [lead/NOUN] ./PUNCT", false)]
    [InlineData("target.suffix=s", "The/DET [leads/NOUN] ./PUNCT", true)]
    [InlineData("target.suffix=ing|ed", "The/DET [leading/VERB] ./PUNCT", true)]
    [InlineData("target.suffix=ing|ed", "The/DET [lead/VERB] ./PUNCT", false)]
    [InlineData("target.suffix=ate", "The/DET [separate/VERB] ./PUNCT", true)]
    [InlineData("target.suffix=ate", "The/DET [ate/VERB] ./PUNCT", true)]
    [InlineData("target.suffix=ate", "The/DET [at/VERB] ./PUNCT", false)]
    [InlineData("first", "[Lead/VERB] the/DET way/NOUN ./PUNCT", true)]
    [InlineData("first", "\"/PUNCT [Lead/VERB] the/DET way/NOUN ./PUNCT", true)]
    [InlineData("first", "They/PRON [lead/VERB] ./PUNCT", false)]
    [InlineData("last", "The/DET way/NOUN is/AUX [lead/NOUN] ./PUNCT", true)]
    [InlineData("last", "The/DET [lead/NOUN] way/NOUN ./PUNCT", false)]
    [InlineData("tag[-1]=DET", "The/DET [lead/NOUN] ./PUNCT", true)]
    [InlineData("tag[+1]=PUNCT", "The/DET [lead/NOUN] ./PUNCT", true)]
    [InlineData("tag[-2..-1]=DET", "The/DET old/ADJ [lead/NOUN] ./PUNCT", true)]
    [InlineData("tag[-2]=DET", "The/DET [lead/NOUN] ./PUNCT", false)]
    [InlineData("tag[-1..1]=NOUN", "The/DET [lead/NOUN] ./PUNCT", false)]
    [InlineData("tag[-1]=OUT", "[Lead/NOUN] the/DET way/NOUN ./PUNCT", true)]
    [InlineData("tag[-1]=OUT", "The/DET [lead/NOUN] ./PUNCT", false)]
    [InlineData("tag[-1]=OUT", "The/- [lead/NOUN] ./PUNCT", true)]
    [InlineData("!tag[-1]=NOUN", "[Lead/VERB] the/DET way/NOUN ./PUNCT", true)]
    [InlineData("class[-1]=det", "The/DET [lead/NOUN] ./PUNCT", true)]
    [InlineData("class[-1]=det|prep", "Of/ADP [lead/NOUN] ./PUNCT", true)]
    [InlineData("class[+1]=punct", "The/DET [lead/NOUN] ./PUNCT", true)]
    [InlineData("class[-1]=out", "[Lead/VERB] the/DET way/NOUN ./PUNCT", true)]
    [InlineData("class[+1]=out", "The/DET way/NOUN is/AUX [lead/NOUN]", true)]
    [InlineData("class[+1]=out", "The/DET [lead/NOUN] ./PUNCT", false)]
    [InlineData("class[-1]=none", "Old/ADJ [lead/NOUN] ./PUNCT", true)]
    [InlineData("class[-3..-1]=num", "3/NUM old/ADJ big/ADJ [lead/NOUN] ./PUNCT", true)]
    [InlineData("class[-3..-1]=num", "3/NUM very/ADV old/ADJ big/ADJ [lead/NOUN] ./PUNCT", false)]
    [InlineData("word[+1]=@alpha", "The/DET [lead/NOUN] one/NUM ./PUNCT", true)]
    [InlineData("word[+1]=@alpha", "The/DET [lead/NOUN] ONE/NUM ./PUNCT", true)]
    [InlineData("word[+1]=@alpha", "The/DET [lead/NOUN] three/NUM ./PUNCT", false)]
    [InlineData("word[-2..2]=three", "The/DET three/NUM [lead/NOUN] ./PUNCT", true)]
    [InlineData("word[+1]=it's|@alpha", "The/DET [lead/NOUN] it’s/PRON ./PUNCT", true)]
    [InlineData("word[+1]=@alpha", "The/DET [lead/NOUN] 1/NUM ./PUNCT", false)]
    [InlineData("word[+1]=@alpha", "The/DET [lead/NOUN]", false)]
    [InlineData("!word[+1]=@alpha", "The/DET [lead/NOUN]", true)]
    [InlineData("word[-8..8]=@alpha", "The/DET [lead/NOUN] a/DET b/DET c/DET d/DET e/DET f/DET g/DET one/NOUN", true)]
    [InlineData("word[-8..8]=@alpha", "The/DET [lead/NOUN] a/DET b/DET c/DET d/DET e/DET f/DET g/DET h/DET one/NOUN", false)]
    [InlineData("word[-8..8]=@alpha", "The/DET [one/NOUN] ./PUNCT", false)]
    [InlineData("punct[+1]=,|.", "The/DET [lead/NOUN] ./PUNCT", true)]
    [InlineData("punct[+1]=,|.", "The/DET [lead/NOUN] ;/PUNCT", false)]
    [InlineData("punct[-1]=(", "He/PRON said/VERB (/PUNCT [lead/VERB] ./PUNCT", true)]
    [InlineData("punct[+1]=-", "The/DET [lead/NOUN] -/PUNCT ./PUNCT", true)]
    [InlineData("punct[+1]=.", "The/DET [lead/NOUN]", false)]
    [InlineData("tag[-1]=DET & tag[+1]=PUNCT", "The/DET [lead/NOUN] ./PUNCT", true)]
    [InlineData("tag[-1]=DET & tag[+1]=NOUN", "The/DET [lead/NOUN] ./PUNCT", false)]
    [InlineData("tag[-1]=ADJ || tag[+1]=PUNCT", "The/DET [lead/NOUN] ./PUNCT", true)]
    [InlineData("tag[-1]=ADJ || tag[+1]=NOUN", "The/DET [lead/NOUN] ./PUNCT", false)]
    [InlineData("tag[-1]=DET & !target.tag=NOUN || first", "The/DET [lead/NOUN] ./PUNCT", false)]
    [InlineData("tag[-1]=DET & !target.tag=NOUN || first", "[Lead/NOUN] ./PUNCT", true)]
    public void ConceptCatalog_Evaluate_Atom_HasTheDocumentedMeaning(string rule, string annotated, bool expected)
    {
        // Arrange: a catalog whose second concept is the rule under test (the first keeps the list in use)
        var catalog = ConceptCatalog.Parse(
            ConceptsHeader + "base\tfamily\tText.\tword[+1]=@alpha\tshared\nunder test\tfamily\tText.\t" + rule + "\tshared\n",
            ValidLists);
        var (tokens, target) = AnnotatedSentence.Parse(annotated);

        // Act
        var active = catalog.Evaluate(tokens, target);

        // Assert
        Assert.Equal(expected, (active & (UInt128.One << 1)) != 0);
    }

    /// <summary>Proves a target outside the sentence is an argument error.</summary>
    [Fact]
    public void ConceptCatalog_Evaluate_TargetOutsideSentence_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var catalog = ConceptCatalog.Embedded;
        var (tokens, _) = AnnotatedSentence.Parse("The/DET [lead/NOUN] ./PUNCT");

        // Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.Evaluate(tokens, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.Evaluate(tokens, tokens.Length));
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.Evaluate([], 0));
    }

    /// <summary>Proves the example file gives every concept at least one positive and one negative example, and names no unknown concept.</summary>
    [Fact]
    public void ConceptCatalog_Examples_EveryConceptHasAPositiveAndANegativeExample()
    {
        // Arrange
        var examples = ReadExamples();
        var names = ConceptCatalog.Embedded.Concepts.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);

        // Act
        var positive = examples.Where(e => e.Positive).Select(e => e.Concept).ToHashSet(StringComparer.Ordinal);
        var negative = examples.Where(e => !e.Positive).Select(e => e.Concept).ToHashSet(StringComparer.Ordinal);

        // Assert
        Assert.Empty(names.Except(positive));
        Assert.Empty(names.Except(negative));
        Assert.Empty(positive.Concat(negative).Except(names));
    }

    /// <summary>Proves every example is decided as written: the named concept holds for a positive example and does not for a negative one.</summary>
    [Fact]
    public void ConceptCatalog_Examples_AreDecidedAsWritten()
    {
        // Arrange
        var catalog = ConceptCatalog.Embedded;
        var failures = new List<string>();

        // Act
        foreach (var example in ReadExamples())
        {
            var (tokens, target) = AnnotatedSentence.Parse(example.Sentence);
            var index = IndexOf(catalog, example.Concept);
            var fires = (catalog.Evaluate(tokens, target) & (UInt128.One << index)) != 0;
            if (fires != example.Positive)
            {
                failures.Add($"{example.Concept} ({(example.Positive ? "positive" : "negative")}): {example.Sentence}");
            }
        }

        // Assert
        Assert.Empty(failures);
    }

    /// <summary>Proves the compiled evaluator agrees with the naive reference interpreter for every concept on every example sentence.</summary>
    [Fact]
    public void ConceptCatalog_Evaluate_ExampleSentences_MatchTheReferenceInterpreter()
    {
        // Arrange
        var catalog = ConceptCatalog.Embedded;
        var reference = new ReferenceConceptInterpreter(ReadResourceText(ConceptCatalog.ListsResourceName));
        var disagreements = new List<string>();

        // Act
        foreach (var example in ReadExamples())
        {
            var (tokens, target) = AnnotatedSentence.Parse(example.Sentence);
            CompareWithReference(catalog, reference, tokens, target, example.Sentence, disagreements);
        }

        // Assert
        Assert.Empty(disagreements);
    }

    /// <summary>Proves, on thousands of seeded random sentences, that the compiled evaluator agrees with the reference interpreter and that every concept both holds and fails somewhere.</summary>
    [Fact]
    public void ConceptCatalog_Evaluate_RandomSentences_MatchTheReferenceInterpreter()
    {
        // Arrange
        var catalog = ConceptCatalog.Embedded;
        var listsText = ReadResourceText(ConceptCatalog.ListsResourceName);
        var reference = new ReferenceConceptInterpreter(listsText);
        var vocabulary = listsText.Split('\n').Skip(1).Where(l => l.Length > 0).SelectMany(l => l.Split('\t')[1].Split(' ')).Concat(FunctionWords).ToArray();
        var random = new Random(20260610);
        var disagreements = new List<string>();
        var holds = new int[catalog.Count];

        // Act
        for (var i = 0; i < RandomSentenceCount; i++)
        {
            var (tokens, target, description) = RandomSentence(random, vocabulary);
            var active = catalog.Evaluate(tokens, target);
            CompareWithReference(catalog, reference, tokens, target, description, disagreements);
            for (var c = 0; c < catalog.Count; c++)
            {
                holds[c] += (active & (UInt128.One << c)) != 0 ? 1 : 0;
            }
        }

        // Assert
        Assert.Empty(disagreements);
        for (var c = 0; c < catalog.Count; c++)
        {
            Assert.True(holds[c] > 0 && holds[c] < RandomSentenceCount, $"The random sentences never exercise both outcomes of '{catalog.Concepts[c].Name}'.");
        }
    }

    /// <summary>Proves 200 fixed sentences, tagged by the real tagger, activate exactly the concepts the golden file records, so a change of the tagger or of the catalog is a visible, deliberate failure.</summary>
    [Fact]
    public void ConceptCatalog_Evaluate_GoldenActivations_MatchTheRealTaggerAndTheFile()
    {
        // Arrange
        var catalog = ConceptCatalog.Embedded;
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "TestData", ActivationsFileName));
        Assert.Equal("id\tsentence\tconcepts", lines[0]);
        var differences = new List<string>();

        // Act
        var rows = lines.Skip(1).Where(line => line.Length > 0).ToList();
        foreach (var row in rows)
        {
            var columns = row.Split('\t');
            Assert.Equal(3, columns.Length);
            var (tokens, target) = TagWithRealTagger(columns[1]);
            var actual = string.Join('|', ActiveNames(catalog, catalog.Evaluate(tokens, target)));
            if (!string.Equals(actual, columns[2], StringComparison.Ordinal))
            {
                differences.Add($"{columns[0]}: expected '{columns[2]}' but got '{actual}'");
            }
        }

        // Assert
        Assert.Equal(200, rows.Count);
        Assert.Empty(differences);
    }

    /// <summary>Proves parsing and evaluation do not depend on the current culture: the tables parse to the same fingerprint and every example activates the same concepts.</summary>
    /// <param name="cultureName">The culture to run under.</param>
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("de-DE")]
    public void ConceptCatalog_Evaluate_UnderEveryCulture_GivesTheSameActiveSets(string cultureName)
    {
        // Arrange: the activation of every example under the invariant culture
        var examples = ReadExamples();
        var expected = ActivationsOf(ConceptCatalog.Embedded, examples);
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);

            // Act: parse the tables again under the other culture
            var catalog = ConceptCatalog.Parse(ReadResourceText(ConceptCatalog.ConceptsResourceName), ReadResourceText(ConceptCatalog.ListsResourceName));

            // Assert
            Assert.Equal(ConceptCatalog.Embedded.Sha256Hex, catalog.Sha256Hex);
            Assert.Equal(expected, ActivationsOf(catalog, examples));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Proves concurrent evaluation of one catalog gives the same answers as sequential evaluation.</summary>
    [Fact]
    public void ConceptCatalog_Evaluate_ConcurrentCalls_GiveTheSameAnswers()
    {
        // Arrange
        var catalog = ConceptCatalog.Embedded;
        var examples = ReadExamples().Select(e => AnnotatedSentence.Parse(e.Sentence)).ToArray();
        var expected = examples.Select(e => catalog.Evaluate(e.Tokens, e.Target)).ToArray();
        var mismatches = 0;

        // Act
        Parallel.For(0, 4000, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, i =>
        {
            var index = i % examples.Length;
            if (catalog.Evaluate(examples[index].Tokens, examples[index].Target) != expected[index])
            {
                Interlocked.Increment(ref mismatches);
            }
        });

        // Assert
        Assert.Equal(0, mismatches);
    }

    /// <summary>
    ///     Reads the examples file.
    /// </summary>
    /// <returns>The examples in file order.</returns>
    internal static List<(string Concept, bool Positive, string Sentence)> ReadExamples()
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "TestData", ExamplesFileName));
        Assert.Equal("concept\texpect\tsentence", lines[0]);
        return [.. lines.Skip(1).Where(line => line.Length > 0).Select(line =>
        {
            var columns = line.Split('\t');
            Assert.Equal(3, columns.Length);
            Assert.True(columns[1] is "positive" or "negative", $"Unknown expectation '{columns[1]}'.");
            return (columns[0], columns[1] == "positive", columns[2]);
        })];
    }

    /// <summary>
    ///     Reads one embedded resource of the library as raw bytes.
    /// </summary>
    /// <param name="name">The manifest resource name.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] ReadResourceBytes(string name)
    {
        using var stream = typeof(ConceptCatalog).GetTypeInfo().Assembly.GetManifestResourceStream(name);
        Assert.NotNull(stream);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>
    ///     Reads one embedded resource of the library as UTF-8 text.
    /// </summary>
    /// <param name="name">The manifest resource name.</param>
    /// <returns>The text.</returns>
    internal static string ReadResourceText(string name) => new UTF8Encoding(false).GetString(ReadResourceBytes(name));

    /// <summary>
    ///     Finds the index of a concept by name.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    /// <param name="name">The concept name.</param>
    /// <returns>The index.</returns>
    internal static int IndexOf(ConceptCatalog catalog, string name)
    {
        for (var i = 0; i < catalog.Count; i++)
        {
            if (catalog.Concepts[i].Name == name)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"Unknown concept '{name}'.");
    }

    /// <summary>
    ///     Lists the names of the active concepts, in catalog order.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    /// <param name="active">The active set.</param>
    /// <returns>The names.</returns>
    internal static IEnumerable<string> ActiveNames(ConceptCatalog catalog, UInt128 active) =>
        Enumerable.Range(0, catalog.Count).Where(i => (active & (UInt128.One << i)) != 0).Select(i => catalog.Concepts[i].Name);

    /// <summary>
    ///     Tokenizes and tags a sentence with the real tagger and finds the bracketed target.
    /// </summary>
    /// <param name="marked">The sentence with exactly one word in square brackets.</param>
    /// <returns>The described tokens of the target's sentence and the target index.</returns>
    internal static (ContextToken[] Tokens, int Target) TagWithRealTagger(string marked)
    {
        var open = marked.IndexOf('[', StringComparison.Ordinal);
        var close = marked.IndexOf(']', StringComparison.Ordinal);
        Assert.True(open >= 0 && close > open, $"No bracketed target in '{marked}'.");
        var text = marked.Remove(close, 1).Remove(open, 1);
        var sentences = PartOfSpeechAdapter.Shared.Analyze(text, tag: true, TestContext.Current.CancellationToken);
        foreach (var sentence in sentences)
        {
            for (var i = 0; i < sentence.Count; i++)
            {
                if (sentence[i].Start == open && sentence[i].Length == close - open - 1)
                {
                    return (PartOfSpeechAdapter.DescribeSentence(text, sentence, null)[..sentence.Count], i);
                }
            }
        }

        throw new InvalidOperationException($"The target of '{marked}' is not one token.");
    }

    /// <summary>
    ///     Adds the table-level and concept-row defects.
    /// </summary>
    /// <param name="data">The data to add to.</param>
    private static void AddConceptDefects(TheoryData<string, string, string, string> data)
    {
        data.Add("concepts header", ValidConcepts.Replace("name\tfamily", "name\tfamilies", StringComparison.Ordinal), ValidLists, "header must be exactly");
        data.Add("lists header", ValidConcepts, ValidLists.Replace("list\twords", "list\tword", StringComparison.Ordinal), "header must be exactly");
        data.Add("no final line feed", ValidConcepts[..^1], ValidLists, "must end with a line feed");
        data.Add("empty table", string.Empty, ValidLists, "must end with a line feed");
        data.Add("carriage return", ValidConcepts.Replace("\n", "\r\n", StringComparison.Ordinal), ValidLists, "line feeds only");
        data.Add("byte order mark", "\uFEFF" + ValidConcepts, ValidLists, "byte order mark");
        data.Add("not NFC", ValidConcepts.Replace("A concept.", "Cafe\u0301.", StringComparison.Ordinal), ValidLists, "normalization form C");
        data.Add("blank line", ValidConcepts + "\n", ValidLists, "blank line");
        data.Add("leading blank", ValidConcepts.Replace("\tA concept.", "\t A concept.", StringComparison.Ordinal), ValidLists, "leading or trailing blanks");
        data.Add("trailing blank", ValidConcepts.Replace("A concept.\t", "A concept. \t", StringComparison.Ordinal), ValidLists, "leading or trailing blanks");
        data.Add("empty cell", ValidConcepts.Replace("A concept.", string.Empty, StringComparison.Ordinal), ValidLists, "empty cell");
        data.Add("control character", ValidConcepts.Replace("A concept.", "A\u0001concept.", StringComparison.Ordinal), ValidLists, "control character");
        data.Add("too few columns", ValidConcepts.Replace("\tshared\n", "\n", StringComparison.Ordinal), ValidLists, "expected 5 columns");
        data.Add("too many columns", ValidConcepts.Replace("\tshared\n", "\tshared\textra\n", StringComparison.Ordinal), ValidLists, "expected 5 columns");
        data.Add("duplicate name", ValidConcepts + "base\tfamily\tOther.\tfirst\tshared\n", ValidLists, "duplicate concept name");
        data.Add("bad scope", ValidConcepts.Replace("shared", "global", StringComparison.Ordinal), ValidLists, "scope must be");
        data.Add("no concepts", ConceptsHeader, ValidLists, "holds no concept");
        data.Add("no lists", ValidConcepts, ListsHeader, "holds no list");
    }

    /// <summary>
    ///     Adds the rule defects.
    /// </summary>
    /// <param name="data">The data to add to.</param>
    private static void AddRuleDefects(TheoryData<string, string, string, string> data)
    {
        data.Add("unknown atom", Rule("bogus"), ValidLists, "unknown atom 'bogus'");
        data.Add("unknown atom kind", Rule("foo[+1]=x"), ValidLists, "unknown atom 'foo[+1]=x'");
        data.Add("double negation", Rule("!!first"), ValidLists, "unknown atom");
        data.Add("selector without bracket", Rule("tag=NOUN"), ValidLists, "unknown atom");
        data.Add("unknown tag", Rule("tag[+1]=NOUNS"), ValidLists, "unknown tag 'NOUNS'");
        data.Add("unknown target tag", Rule("target.tag=OUT"), ValidLists, "unknown tag 'OUT'");
        data.Add("unknown class", Rule("class[+1]=det|xyz"), ValidLists, "unknown class 'xyz'");
        data.Add("unknown shape", Rule("target.shape=weird"), ValidLists, "unknown shape 'weird'");
        data.Add("unknown target atom", Rule("target.color=red"), ValidLists, "unknown atom");
        data.Add("unknown list", Rule("word[+1]=@nope"), ValidLists, "unknown list '@nope'");
        data.Add("empty value", Rule("tag[+1]=NOUN||VERB"), ValidLists, "empty value");
        data.Add("repeated value", Rule("tag[+1]=NOUN|NOUN"), ValidLists, "repeats the value 'NOUN'");
        data.Add("offset too large", Rule("tag[+9]=NOUN"), ValidLists, "is beyond 8");
        data.Add("offset too small", Rule("tag[-9..-1]=NOUN"), ValidLists, "is beyond 8");
        data.Add("offset not an integer", Rule("tag[x]=NOUN"), ValidLists, "is not an integer");
        data.Add("empty offset", Rule("tag[]=NOUN"), ValidLists, "is not an integer");
        data.Add("reversed window", Rule("tag[+2..+1]=NOUN"), ValidLists, "ends before it starts");
        data.Add("target offset", Rule("tag[0]=NOUN"), ValidLists, "the target itself");
        data.Add("bad confidence number", Rule("target.conf>=4"), ValidLists, "target.conf");
        data.Add("bad confidence comparison", Rule("target.conf=2"), ValidLists, "target.conf");
        data.Add("suffix too long", Rule("target.suffix=action"), ValidLists, "longer than three letters");
        data.Add("suffix not normalized", Rule("target.suffix=Ed"), ValidLists, "not normalized");
        data.Add("punctuation with a letter", Rule("punct[+1]=a"), ValidLists, "holds a letter or digit");
        data.Add("empty alternative", Rule("tag[+1]=NOUN ||  || tag[-1]=VERB"), ValidLists, "empty atom");
        data.Add("empty conjunct", Rule("tag[+1]=NOUN &  & tag[-1]=VERB"), ValidLists, "empty atom");
        data.Add("unnormalized literal word", Rule("word[+1]=Word"), ValidLists, "not normalized");
        data.Add("curly apostrophe literal word", Rule("word[+1]=it\u2019s"), ValidLists, "not normalized");
        data.Add("digit literal word", Rule("word[+1]=42"), ValidLists, "only digits");
        data.Add("punctuation as word", Rule("word[+1]=-"), ValidLists, "no letter or digit");
    }

    /// <summary>
    ///     Adds the list defects.
    /// </summary>
    /// <param name="data">The data to add to.</param>
    private static void AddListDefects(TheoryData<string, string, string, string> data)
    {
        data.Add("wrong list columns", ValidConcepts, ListsHeader + "alpha\tone\ttwo\n", "expected 2 columns");
        data.Add("bad list name", ValidConcepts, ListsHeader + "Alpha\tone\n", "list name must be");
        data.Add("duplicate list", ValidConcepts, ValidLists + "alpha\tthree\n", "duplicate list name");
        data.Add("unused list", ValidConcepts, ValidLists + "beta\tthree\n", "no rule uses this list");
        data.Add("duplicate word", ValidConcepts, ListsHeader + "alpha\tone one\n", "duplicate word 'one'");
        data.Add("double blank between words", ValidConcepts, ListsHeader + "alpha\tone  two\n", "empty word");
        data.Add("capital word", ValidConcepts, ListsHeader + "alpha\tOne\n", "not normalized");
        data.Add("curly apostrophe word", ValidConcepts, ListsHeader + "alpha\tit\u2019s\n", "not normalized");
        data.Add("digit word", ValidConcepts, ListsHeader + "alpha\t42\n", "only digits");
        var (first, second) = FindCollidingWords();
        data.Add("colliding words", ValidConcepts, ListsHeader + "alpha\t" + first + " " + second + "\n", "have the same hash");
    }

    /// <summary>
    ///     Finds two different lower-case words with the same feature-set hash, by counting through five-letter words until the
    ///     32-bit hash repeats (a birthday collision, found after about seventy thousand words).
    /// </summary>
    /// <returns>The two colliding words.</returns>
    private static (string First, string Second) FindCollidingWords()
    {
        var seen = new Dictionary<uint, string>();
        for (var n = 0; n < 26 * 26 * 26 * 26 * 26; n++)
        {
            var letters = new char[5];
            var rest = n;
            for (var i = 0; i < letters.Length; i++)
            {
                letters[i] = (char)('a' + (rest % 26));
                rest /= 26;
            }

            var word = new string(letters);
            var hash = FeatureHashing.Fnv1a(word);
            if (seen.TryGetValue(hash, out var other))
            {
                return (other, word);
            }

            seen[hash] = word;
        }

        throw new InvalidOperationException("No colliding words found.");
    }

    /// <summary>
    ///     Adds the limit defects: too many concepts, word sets, punctuation marks and windows.
    /// </summary>
    /// <param name="data">The data to add to.</param>
    private static void AddLimitDefects(TheoryData<string, string, string, string> data)
    {
        // 129 concepts
        var many = new StringBuilder(ValidConcepts);
        for (var i = 0; i < 128; i++)
        {
            many.Append(CultureInfo.InvariantCulture, $"c{i}\tfamily\tText.\tfirst\tshared\n");
        }

        data.Add("too many concepts", many.ToString(), ValidLists, "at most 128");

        // 65 distinct word lists, each used by a concept
        var lists = new StringBuilder(ListsHeader);
        var concepts = new StringBuilder(ConceptsHeader);
        for (var i = 0; i < 65; i++)
        {
            lists.Append(CultureInfo.InvariantCulture, $"list{i}\tword{(char)('a' + (i / 26))}{(char)('a' + (i % 26))}\n");
            concepts.Append(CultureInfo.InvariantCulture, $"c{i}\tfamily\tText.\tword[+1]=@list{i}\tshared\n");
        }

        data.Add("too many word lists", concepts.ToString(), lists.ToString(), "distinct word lists");

        // 65 distinct punctuation marks
        var marks = string.Join('|', Enumerable.Range(0, 65).Select(i => ((char)(0x2200 + i)).ToString()));
        data.Add("too many punctuation marks", ValidConcepts + "marks\tfamily\tText.\tpunct[+1]=" + marks + "\tshared\n", ValidLists, "distinct punctuation marks");

        // 257 distinct windows in one rule
        var atoms = new List<string>();
        foreach (var kind in new[] { "tag", "class", "word", "punct" })
        {
            var value = kind switch { "tag" => "NOUN", "class" => "det", "word" => "@alpha", _ => "," };
            for (var low = -8; low <= 8; low++)
            {
                for (var high = low; high <= 8; high++)
                {
                    if ((low != 0 || high != 0) && atoms.Count < 257)
                    {
                        atoms.Add(string.Create(CultureInfo.InvariantCulture, $"{kind}[{low}..{high}]={value}"));
                    }
                }
            }
        }

        data.Add("too many windows", ConceptsHeader + "wide\tfamily\tText.\t" + string.Join(" & ", atoms) + "\tshared\n", ValidLists, "distinct windows");
    }

    /// <summary>
    ///     Builds a concepts table with the list-using base concept and one more concept with a rule.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The concepts table.</returns>
    private static string Rule(string rule) => ValidConcepts + "under test\tfamily\tText.\t" + rule + "\tshared\n";

    /// <summary>
    ///     Compares every concept of the compiled catalog with the reference interpreter for one sentence.
    /// </summary>
    /// <param name="catalog">The compiled catalog.</param>
    /// <param name="reference">The reference interpreter.</param>
    /// <param name="tokens">The sentence.</param>
    /// <param name="target">The target index.</param>
    /// <param name="description">The sentence description for failures.</param>
    /// <param name="disagreements">Receives one line per disagreement.</param>
    private static void CompareWithReference(ConceptCatalog catalog, ReferenceConceptInterpreter reference, ContextToken[] tokens, int target, string description, List<string> disagreements)
    {
        var active = catalog.Evaluate(tokens, target);
        for (var c = 0; c < catalog.Count; c++)
        {
            var compiled = (active & (UInt128.One << c)) != 0;
            if (compiled != reference.Holds(catalog.Concepts[c].Rule, tokens, target))
            {
                disagreements.Add($"{catalog.Concepts[c].Name}: {description}");
            }
        }
    }

    /// <summary>
    ///     Computes the active set of every example.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    /// <param name="examples">The examples.</param>
    /// <returns>The active sets as text, one per example.</returns>
    private static string[] ActivationsOf(ConceptCatalog catalog, List<(string Concept, bool Positive, string Sentence)> examples) =>
        [.. examples.Select(example =>
        {
            var (tokens, target) = AnnotatedSentence.Parse(example.Sentence);
            return catalog.Evaluate(tokens, target).ToString(CultureInfo.InvariantCulture);
        })];

    /// <summary>
    ///     Builds a random sentence rich in the words, tags, shapes, punctuation and endings the rules name.
    /// </summary>
    /// <param name="random">The seeded generator.</param>
    /// <param name="vocabulary">The words to draw from.</param>
    /// <returns>The described tokens, the target index and a printable description.</returns>
    private static (ContextToken[] Tokens, int Target, string Description) RandomSentence(Random random, string[] vocabulary)
    {
        var length = random.Next(1, 21);
        var text = new StringBuilder();
        var parts = new List<(int Start, string Word, string? Tag, double Confidence)>();
        var confidences = new[] { 0.5, 0.75, 0.95, 0.995 };
        for (var i = 0; i < length; i++)
        {
            var kind = random.Next(100);
            string word;
            if (kind < 45)
            {
                word = vocabulary[random.Next(vocabulary.Length)];
            }
            else if (kind < 60)
            {
                word = Marks[random.Next(Marks.Length)];
            }
            else if (kind < 67)
            {
                word = random.Next(2) == 0 ? "3" : "1999";
            }
            else if (kind < 75)
            {
                var source = vocabulary[random.Next(vocabulary.Length)];
                word = char.ToUpperInvariant(source[0]) + source[1..];
            }
            else if (kind < 78)
            {
                word = vocabulary[random.Next(vocabulary.Length)].ToUpperInvariant();
            }
            else
            {
                var stem = new string([.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => (char)('a' + random.Next(26)))]);
                word = stem + Endings[random.Next(Endings.Length)];
            }

            var tagIndex = random.Next(TagNames.Length + 1);
            string? tag = tagIndex < TagNames.Length ? TagNames[tagIndex] : null;
            parts.Add((text.Length, word, tag, confidences[random.Next(confidences.Length)]));
            text.Append(word).Append(' ');
        }

        var built = text.ToString();
        var tokens = parts.Select(p => HeteronymContext.Create(built, p.Start, p.Word.Length, p.Tag, p.Confidence)).ToArray();
        var target = random.Next(length);
        return (tokens, target, string.Join(' ', parts.Select((p, i) => i == target ? $"[{p.Word}/{p.Tag ?? "-"}]" : $"{p.Word}/{p.Tag ?? "-"}")));
    }
}
