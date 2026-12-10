using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace DemaConsulting.Speech.Text.En.HeteronymSubsystem;

/// <summary>
///     One named concept of the <see cref="ConceptCatalog"/>, described for explanations and tests.
/// </summary>
/// <param name="Name">The unique name of the concept (for example <c>after determiner</c>); the stable identity of the concept.</param>
/// <param name="Family">The family the concept belongs to (<c>tagger</c>, <c>left context</c>, <c>right context</c>, <c>shape</c> or <c>topic</c>).</param>
/// <param name="Description">A plain-English sentence saying when the concept holds.</param>
/// <param name="Rule">The rule text exactly as written in the table (see <see cref="ConceptCatalog"/> for the language).</param>
/// <param name="IsWordScope">
///     Whether the concept is only meaningful for one word (a topic) and must not be shared across words; false for a concept
///     that carries grammar knowledge shared by every word with the same reading role.
/// </param>
internal readonly record struct ConceptInfo(string Name, string Family, string Description, string Rule, bool IsWordScope);

/// <summary>
///     The frozen, versioned catalog of named concepts that describe the context of a heteronym target in plain
///     grammatical terms ("a determiner comes right before", "the tagger is sure the target is a noun", "water words
///     nearby"), defined as data and evaluated deterministically.
/// </summary>
/// <remarks>
///     <para>
///     <b>Why data.</b> A concept is a human-reviewable statement, not a learned weight, so a model can be explained in
///     the catalog's own words and a change of the catalog is a visible, deliberate edit of two tables
///     (<c>concepts.tsv</c> and <c>lists.tsv</c>, embedded in the assembly) rather than a code change. The catalog is
///     versioned (<see cref="Version"/>) and fingerprinted (<see cref="Sha256"/>), so a model trained against one catalog
///     can detect that it is paired with another.
///     </para>
///     <para>
///     <b>Rule language.</b> A concept is one or more alternative rules separated by <c> || </c>; a rule is a conjunction
///     of atoms separated by <c> &amp; </c>. An atom may be negated with a leading <c>!</c>. The atoms are
///     <c>tag[o]=ADP|SCONJ</c> (a Universal Dependencies tag; <c>OUT</c> is no tag),
///     <c>class[o]=det|modal</c> (the closed class: <c>none</c>, <c>punct</c>, <c>num</c>, <c>det</c>, <c>pron</c>,
///     <c>modal</c>, <c>aux</c>, <c>to</c>, <c>neg</c>, <c>prep</c>, <c>conj</c>, or <c>out</c> beyond the sentence),
///     <c>word[o]=a|the|@list</c> (a normalized word, or every word of a list of <c>lists.tsv</c>) and
///     <c>punct[o]=,|.</c> (the exact punctuation mark), each at an offset <c>o</c> from the target (<c>-3</c>, <c>+1</c>)
///     or over a window <c>a..b</c> in which any token may match (offsets run from -8 to +8; offset 0, the target
///     itself, is skipped); and the target atoms <c>target.tag=VERB</c>, <c>target.conf&gt;=2</c> (or <c>&lt;=</c>; the
///     confidence bucket 0 to 3), <c>target.shape=initcap</c> (<c>nonword</c>, <c>digits</c>, <c>lower</c>, <c>capital</c>,
///     <c>allcaps</c>, <c>initcap</c>, <c>mixed</c>), <c>target.suffix=ing|ed</c> (the last one to three letters),
///     <c>first</c> (no word precedes the target) and <c>last</c> (no word follows it).
///     </para>
///     <para>
///     <b>Strict tables.</b> Both tables must be LF-terminated, free of a byte order mark, carriage returns, control
///     characters, blank lines and padding blanks, and in Unicode normalization form C. Any defect is a defective build and
///     <see cref="Parse"/> throws <see cref="InvalidDataException"/> with a message naming the table, the line and the
///     concept: an unknown atom, tag, class, shape or list, a duplicate name or list, an empty rule or value, an offset
///     out of range, an unnormalized word (a capital, a curly apostrophe, or digits that can never match), two words that
///     share a hash, more than <see cref="MaxConcepts"/> concepts, or a list no rule uses.
///     </para>
///     <para>
///     <b>Compiled evaluation.</b> The rules are compiled once into flat arrays of mask tests, because the catalog is
///     evaluated for every classified target and the first, interpreted implementation (hash-set tests over every token
///     for every concept) cost about ten times more than the whole feature extraction. Each tag, class, word-list and
///     punctuation atom is a bit mask over a per-token bit (one bit per tag, class, word-list membership or punctuation
///     mark); one pass over at most 16 neighbors computes those bits (one hash lookup per word token, not one per
///     topic), the bits of each distinct window are combined once, and every atom then costs one AND. Evaluation does not
///     allocate on the heap. The instance is immutable and thread-safe.
///     </para>
/// </remarks>
internal sealed class ConceptCatalog
{
    /// <summary>The version of the catalog format and of the shipped concept set; recorded in a model that is trained against it.</summary>
    internal const int Version = 1;

    /// <summary>The most concepts a catalog may hold: the active set is returned as one 128-bit value.</summary>
    internal const int MaxConcepts = 128;

    /// <summary>The largest offset from the target that an atom may reach, in either direction.</summary>
    internal const int MaxWindowOffset = 8;

    /// <summary>
    ///     The feature template number under which a concept becomes a model feature; part of the feature-set definition
    ///     (see <see cref="HeteronymFeatureExtractor"/>).
    /// </summary>
    internal const uint FeatureTemplate = 40;

    /// <summary>The manifest name of the embedded concepts table.</summary>
    internal const string ConceptsResourceName = "DemaConsulting.Speech.Text.En.Resources.concepts.tsv";

    /// <summary>The manifest name of the embedded word lists table.</summary>
    internal const string ListsResourceName = "DemaConsulting.Speech.Text.En.Resources.lists.tsv";

    /// <summary>The exact header line of the concepts table.</summary>
    private const string ConceptsHeader = "name\tfamily\tdescription\trule\tscope";

    /// <summary>The exact header line of the lists table.</summary>
    private const string ListsHeader = "list\twords";

    /// <summary>The number of offsets from <c>-MaxWindowOffset</c> to <c>+MaxWindowOffset</c>, the target's own offset included.</summary>
    private const int OffsetCount = (2 * MaxWindowOffset) + 1;

    /// <summary>The most distinct word sets (lists and literal word groups) a catalog may use: each is one bit of a 64-bit mask.</summary>
    private const int MaxWordSets = 64;

    /// <summary>The most distinct punctuation marks a catalog may use: each is one bit of a 64-bit mask.</summary>
    private const int MaxPunctuation = 64;

    /// <summary>The most distinct windows a catalog may use; bounds the stack space of one evaluation.</summary>
    private const int MaxWindows = 256;

    /// <summary>The highest Universal Dependencies tag code.</summary>
    private const int MaxUposCode = 17;

    /// <summary>The bit of a closed class mask that stands for a position outside the sentence (class code 255).</summary>
    private const int OutsideClassBit = 11;

    /// <summary>The highest confidence bucket.</summary>
    private const int MaxConfidenceBucket = 3;

    /// <summary>The number of kinds of window atoms (tag, class, word and punctuation).</summary>
    private const int WindowKindCount = 4;

    /// <summary>The closed class names in code order (code 0 to 10).</summary>
    private static readonly string[] ClassNames = ["none", "punct", "num", "det", "pron", "modal", "aux", "to", "neg", "prep", "conj"];

    /// <summary>The shape names for the shape codes 1 to 7 (the name at index <c>i</c> is shape code <c>i + 1</c>).</summary>
    private static readonly string[] ShapeNames = ["nonword", "digits", "lower", "capital", "allcaps", "initcap", "mixed"];

    /// <summary>The tag names accepted by tag atoms.</summary>
    private static readonly string[] TagNames =
        ["ADJ", "ADP", "ADV", "AUX", "CCONJ", "DET", "INTJ", "NOUN", "NUM", "PART", "PRON", "PROPN", "PUNCT", "SCONJ", "SYM", "VERB", "X"];

    /// <summary>The lazily loaded embedded catalog.</summary>
    private static readonly Lazy<ConceptCatalog> EmbeddedCatalog = new(LoadEmbedded, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The concepts in table order; the index is the bit of the active set.</summary>
    private readonly ConceptInfo[] _concepts;

    /// <summary>The first alternative of each concept, plus one final entry equal to the alternative count.</summary>
    private readonly int[] _conceptAlternativeStart;

    /// <summary>The first atom of each alternative, plus one final entry equal to the atom count.</summary>
    private readonly int[] _alternativeAtomStart;

    /// <summary>The compiled atoms of every alternative of every concept, in order.</summary>
    private readonly CompiledAtom[] _atoms;

    /// <summary>The distinct windows; an atom refers to one by index.</summary>
    private readonly Window[] _windows;

    /// <summary>For each offset from -8 to +8, which window kinds read that offset (one bit per <see cref="WindowKind"/>).</summary>
    private readonly byte[] _offsetNeeds;

    /// <summary>The suffix sets of the suffix atoms.</summary>
    private readonly SuffixSet[] _suffixSets;

    /// <summary>The word-set membership mask of every list word, keyed by the hash of its normalized form.</summary>
    private readonly FrozenDictionary<uint, ulong> _wordMasks;

    /// <summary>The punctuation mask of every punctuation mark an atom names, keyed by the hash of its exact text.</summary>
    private readonly FrozenDictionary<uint, ulong> _punctuationMasks;

    /// <summary>The length in code units of the shortest word of any list.</summary>
    private readonly int _shortestWord;

    /// <summary>The length in code units of the longest word of any list.</summary>
    private readonly int _longestWord;

    /// <summary>Whether any atom needs to know that no word precedes the target.</summary>
    private readonly bool _usesFirst;

    /// <summary>Whether any atom needs to know that no word follows the target.</summary>
    private readonly bool _usesLast;

    /// <summary>The SHA-256 of the canonical bytes of the two tables.</summary>
    private readonly byte[] _sha256;

    /// <summary>The model feature key of each concept, by concept index.</summary>
    private readonly uint[] _featureKeys;

    /// <summary>
    ///     Initializes a catalog from its compiled parts; only <see cref="Parse"/> calls it.
    /// </summary>
    /// <param name="compiled">The compiled catalog.</param>
    /// <param name="sha256">The fingerprint of the tables.</param>
    private ConceptCatalog(Compiled compiled, byte[] sha256)
    {
        _concepts = compiled.Concepts;
        _conceptAlternativeStart = compiled.ConceptAlternativeStart;
        _alternativeAtomStart = compiled.AlternativeAtomStart;
        _atoms = compiled.Atoms;
        _windows = compiled.Windows;
        _offsetNeeds = compiled.OffsetNeeds;
        _suffixSets = compiled.SuffixSets;
        _wordMasks = compiled.WordMasks;
        _punctuationMasks = compiled.PunctuationMasks;
        _shortestWord = compiled.ShortestWord;
        _longestWord = compiled.LongestWord;
        _usesFirst = compiled.UsesFirst;
        _usesLast = compiled.UsesLast;
        _sha256 = sha256;

        // The feature key of a concept is the feature hash of its name, so reordering the table changes no key; two
        // concepts whose keys collide would be one feature to a model, which is a defect of the table.
        _featureKeys = new uint[_concepts.Length];
        var seen = new HashSet<uint>(_concepts.Length);
        for (var i = 0; i < _concepts.Length; i++)
        {
            _featureKeys[i] = FeatureHashing.Feature(FeatureTemplate, FeatureHashing.Fnv1a(_concepts[i].Name), 0);
            if (!seen.Add(_featureKeys[i]))
            {
                throw new InvalidDataException($"concepts.tsv: the name of concept '{_concepts[i].Name}' has the same feature key as another concept.");
            }
        }
    }

    /// <summary>
    ///     Gets the catalog embedded in this assembly, loaded once on first use.
    /// </summary>
    /// <exception cref="InvalidDataException">An embedded table is missing or malformed (a defective build); the message names the table, the line and a fixed reason.</exception>
    internal static ConceptCatalog Embedded => EmbeddedCatalog.Value;

    /// <summary>
    ///     Gets the number of concepts.
    /// </summary>
    internal int Count => _concepts.Length;

    /// <summary>
    ///     Gets the concepts in table order; the index of a concept is its bit in the value <see cref="Evaluate"/> returns.
    /// </summary>
    internal IReadOnlyList<ConceptInfo> Concepts => _concepts;

    /// <summary>
    ///     Gets the model feature key of a concept.
    /// </summary>
    /// <param name="index">The concept index, from 0 to <see cref="Count"/> minus 1.</param>
    /// <returns>
    ///     The 32-bit feature hash of the concept's name under <see cref="FeatureTemplate"/>: the key of the concept's
    ///     per-word feature and of its shared role weight in a model. Unique within the catalog.
    /// </returns>
    internal uint FeatureKey(int index) => _featureKeys[index];

    /// <summary>
    ///     Gets the SHA-256 fingerprint (32 bytes) of the canonical bytes of the concepts table followed by the lists table.
    /// </summary>
    /// <remarks>
    ///     The canonical bytes are the UTF-8 text of the tables as the strict parser accepts them (LF line endings, no byte
    ///     order mark), so the fingerprint is the same on every operating system and changes with every edit of either
    ///     table. A model records it to prove which catalog it was trained against.
    /// </remarks>
    internal ReadOnlySpan<byte> Sha256 => _sha256;

    /// <summary>
    ///     Gets the fingerprint as 64 lower-case hexadecimal digits.
    /// </summary>
    internal string Sha256Hex => Convert.ToHexString(_sha256).ToLowerInvariant();

    /// <summary>
    ///     Parses, validates and compiles a catalog from the text of its two tables.
    /// </summary>
    /// <param name="conceptsTable">The text of <c>concepts.tsv</c>. Must not be null.</param>
    /// <param name="listsTable">The text of <c>lists.tsv</c>. Must not be null.</param>
    /// <returns>The compiled catalog.</returns>
    /// <exception cref="ArgumentNullException">A table is null.</exception>
    /// <exception cref="InvalidDataException">A table is malformed; the message names the table, the line and the concept.</exception>
    /// <remarks>
    ///     Every defect the strict rules list in the type's remarks is reported, never repaired, because a defect in a
    ///     frozen catalog means the model and the data disagree about what a concept means. Culture-independent and
    ///     thread-safe.
    /// </remarks>
    internal static ConceptCatalog Parse(string conceptsTable, string listsTable)
    {
        ArgumentNullException.ThrowIfNull(conceptsTable);
        ArgumentNullException.ThrowIfNull(listsTable);

        // Read both tables in full before compiling, so every defect is found in table order and a rule's list reference
        // can be checked against the lists table.
        var lists = ParseLists(listsTable);
        var parsed = ParseConcepts(conceptsTable);
        var compiled = Compile(parsed, lists);
        var canonical = Encoding.UTF8.GetBytes(string.Concat(conceptsTable, listsTable));
        return new ConceptCatalog(compiled, SHA256.HashData(canonical));
    }

    /// <summary>
    ///     Finds the concepts that hold for one target of a sentence.
    /// </summary>
    /// <param name="sentence">The described tokens of the target's own sentence.</param>
    /// <param name="target">The index of the target token in <paramref name="sentence"/>.</param>
    /// <returns>A bit set in which bit <c>i</c> is set when the concept at index <c>i</c> of <see cref="Concepts"/> holds.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is negative or not before the end of <paramref name="sentence"/>.</exception>
    /// <remarks>
    ///     The hot path of the catalog, called once per classified target. It reads only the fields a
    ///     <see cref="ContextToken"/> already carries, allocates nothing on the heap (the working bits live on the stack),
    ///     consults no culture and is safe to call concurrently. Positions beyond the sentence read as tag 0 and class 255
    ///     and never match a word or a punctuation atom.
    /// </remarks>
    internal UInt128 Evaluate(ReadOnlySpan<ContextToken> sentence, int target)
    {
        if ((uint)target >= (uint)sentence.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(target), "The target is outside the sentence.");
        }

        // Step 1: the per-offset bits, computed once for the offsets some window reads.
        Span<ulong> offsetBits = stackalloc ulong[WindowKindCount * OffsetCount];
        FillOffsetBits(sentence, target, offsetBits);

        // Step 2: the value of each distinct window is the OR of its offsets' bits, so every atom later costs one AND.
        Span<ulong> windowValues = stackalloc ulong[_windows.Length];
        for (var w = 0; w < windowValues.Length; w++)
        {
            var window = _windows[w];
            var row = (int)window.Kind * OffsetCount;
            ulong value = 0;
            for (var o = window.Low; o <= window.High; o++)
            {
                value |= offsetBits[row + o + MaxWindowOffset];
            }

            windowValues[w] = value;
        }

        // Step 3: the sentence-edge facts, only when some atom asks for them.
        var isFirst = _usesFirst && NoWordBefore(sentence, target);
        var isLast = _usesLast && NoWordAfter(sentence, target);

        // Step 4: evaluate each concept's alternatives with short-circuiting, setting the concept's bit when one holds.
        ulong low = 0;
        ulong high = 0;
        ref readonly var targetToken = ref sentence[target];
        for (var c = 0; c < _concepts.Length; c++)
        {
            var fired = false;
            var alternativeEnd = _conceptAlternativeStart[c + 1];
            for (var a = _conceptAlternativeStart[c]; a < alternativeEnd && !fired; a++)
            {
                fired = true;
                var atomEnd = _alternativeAtomStart[a + 1];
                for (var i = _alternativeAtomStart[a]; i < atomEnd; i++)
                {
                    ref readonly var atom = ref _atoms[i];

                    // The window atoms are by far the most common, so they are decided here without a call.
                    var holds = atom.Kind == AtomKind.Window
                        ? (windowValues[atom.Index] & atom.Mask) != 0
                        : AtomHolds(in atom, in targetToken, isFirst, isLast);
                    if (holds == atom.Negate)
                    {
                        fired = false;
                        break;
                    }
                }
            }

            if (fired)
            {
                if (c < 64)
                {
                    low |= 1UL << c;
                }
                else
                {
                    high |= 1UL << (c - 64);
                }
            }
        }

        return new UInt128(high, low);
    }

    /// <summary>
    ///     Loads the catalog embedded in the assembly.
    /// </summary>
    /// <returns>The compiled catalog.</returns>
    /// <exception cref="InvalidDataException">A resource is missing or a table is malformed.</exception>
    /// <remarks>The tables are read as UTF-8 without detecting a byte order mark, so a stray mark is reported as the defect it is.</remarks>
    private static ConceptCatalog LoadEmbedded() => Parse(ReadResource(ConceptsResourceName), ReadResource(ListsResourceName));

    /// <summary>
    ///     Reads one embedded resource as text.
    /// </summary>
    /// <param name="name">The manifest resource name.</param>
    /// <returns>The text, byte for byte.</returns>
    /// <exception cref="InvalidDataException">The resource is missing.</exception>
    private static string ReadResource(string name)
    {
        using var stream = typeof(ConceptCatalog).GetTypeInfo().Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"The embedded resource '{name}' is missing.");
        using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false);
        return reader.ReadToEnd();
    }

    /// <summary>
    ///     Computes the per-offset bits of every window kind at every offset some window reads.
    /// </summary>
    /// <param name="sentence">The sentence tokens.</param>
    /// <param name="target">The target index.</param>
    /// <param name="bits">The output, laid out as one row of <see cref="OffsetCount"/> entries per <see cref="WindowKind"/>; every entry not read stays 0.</param>
    /// <remarks>
    ///     Offsets are visited once and each token is read once; the word kind costs one dictionary lookup per word token
    ///     whose length can be a list word's length, instead of one hash-set test per topic.
    /// </remarks>
    private void FillOffsetBits(ReadOnlySpan<ContextToken> sentence, int target, Span<ulong> bits)
    {
        for (var o = -MaxWindowOffset; o <= MaxWindowOffset; o++)
        {
            var needs = _offsetNeeds[o + MaxWindowOffset];
            if (needs == 0)
            {
                continue;
            }

            var column = o + MaxWindowOffset;
            var index = target + o;

            // A position beyond the sentence is the tag 0 and the class 255 and never a word or punctuation mark.
            if ((uint)index >= (uint)sentence.Length)
            {
                bits[((int)WindowKind.Tag * OffsetCount) + column] = 1UL;
                bits[((int)WindowKind.Class * OffsetCount) + column] = 1UL << OutsideClassBit;
                continue;
            }

            ref readonly var token = ref sentence[index];
            if ((needs & (1 << (int)WindowKind.Tag)) != 0)
            {
                bits[((int)WindowKind.Tag * OffsetCount) + column] = token.Upos <= MaxUposCode ? 1UL << token.Upos : 0UL;
            }

            if ((needs & (1 << (int)WindowKind.Class)) != 0)
            {
                bits[((int)WindowKind.Class * OffsetCount) + column] = ClassBit(token.Class);
            }

            if ((needs & (1 << (int)WindowKind.Word)) != 0
                && token.IsWord
                && token.LowerLength >= _shortestWord
                && token.LowerLength <= _longestWord
                && _wordMasks.TryGetValue(token.LowerHash, out var wordMask))
            {
                bits[((int)WindowKind.Word * OffsetCount) + column] = wordMask;
            }

            if ((needs & (1 << (int)WindowKind.Punctuation)) != 0
                && token.Class == HeteronymContext.ClassPunct
                && _punctuationMasks.TryGetValue(token.SurfaceHash, out var punctuationMask))
            {
                bits[((int)WindowKind.Punctuation * OffsetCount) + column] = punctuationMask;
            }
        }
    }

    /// <summary>
    ///     Maps a closed class code to its bit in a class mask.
    /// </summary>
    /// <param name="classCode">The class code of a token.</param>
    /// <returns>The bit of the class; the bit for "outside the sentence" for 255; 0 for a code no table names.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong ClassBit(byte classCode)
    {
        if (classCode < ClassNames.Length)
        {
            return 1UL << classCode;
        }

        return classCode == HeteronymContext.ClassOutside ? 1UL << OutsideClassBit : 0UL;
    }

    /// <summary>
    ///     Tests one compiled target atom (anything but a window atom), before any negation.
    /// </summary>
    /// <param name="atom">The atom; never a window atom, which the evaluator decides from the window values.</param>
    /// <param name="target">The target token.</param>
    /// <param name="isFirst">Whether no word precedes the target (valid only if some atom uses it).</param>
    /// <param name="isLast">Whether no word follows the target (valid only if some atom uses it).</param>
    /// <returns>Whether the atom holds, ignoring its negation flag.</returns>
    private bool AtomHolds(in CompiledAtom atom, in ContextToken target, bool isFirst, bool isLast)
    {
        switch (atom.Kind)
        {
            case AtomKind.TargetTag:
                return target.Upos <= MaxUposCode && ((1UL << target.Upos) & atom.Mask) != 0;
            case AtomKind.TargetShape:
                return target.Shape < 64 && ((1UL << target.Shape) & atom.Mask) != 0;
            case AtomKind.TargetConfidenceAtLeast:
                return target.ConfidenceBucket >= atom.Index;
            case AtomKind.TargetConfidenceAtMost:
                return target.ConfidenceBucket <= atom.Index;
            case AtomKind.TargetSuffix:
                var set = _suffixSets[atom.Index];
                return (target.Suffix1Hash != 0 && set.OneUnit.AsSpan().Contains(target.Suffix1Hash))
                    || (target.Suffix2Hash != 0 && set.TwoUnits.AsSpan().Contains(target.Suffix2Hash))
                    || (target.Suffix3Hash != 0 && set.ThreeUnits.AsSpan().Contains(target.Suffix3Hash));
            case AtomKind.First:
                return isFirst;
            default:
                return isLast;
        }
    }

    /// <summary>
    ///     Tests whether no word token precedes the target.
    /// </summary>
    /// <param name="sentence">The sentence tokens.</param>
    /// <param name="target">The target index.</param>
    /// <returns>True when every token before the target is punctuation or another non-word.</returns>
    private static bool NoWordBefore(ReadOnlySpan<ContextToken> sentence, int target)
    {
        for (var i = 0; i < target; i++)
        {
            if (sentence[i].IsWord)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Tests whether no word token follows the target.
    /// </summary>
    /// <param name="sentence">The sentence tokens.</param>
    /// <param name="target">The target index.</param>
    /// <returns>True when every token after the target is punctuation or another non-word.</returns>
    private static bool NoWordAfter(ReadOnlySpan<ContextToken> sentence, int target)
    {
        for (var i = target + 1; i < sentence.Length; i++)
        {
            if (sentence[i].IsWord)
            {
                return false;
            }
        }

        return true;
    }

    // ----- Parsing -----

    /// <summary>
    ///     Parses the lists table.
    /// </summary>
    /// <param name="table">The table text.</param>
    /// <returns>The lists in table order.</returns>
    /// <exception cref="InvalidDataException">The table is malformed.</exception>
    private static List<WordList> ParseLists(string table)
    {
        var lines = SplitTable(table, "lists.tsv", ListsHeader);
        var result = new List<WordList>(lines.Length);
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < lines.Length; i++)
        {
            var lineNumber = i + 2;
            var cells = lines[i].Split('\t');
            if (cells.Length != 2)
            {
                throw Defect("lists.tsv", lineNumber, null, $"expected 2 columns but found {cells.Length}");
            }

            var name = cells[0];
            if (!IsListName(name))
            {
                throw Defect("lists.tsv", lineNumber, name, "the list name must be lower-case letters, digits and hyphens, starting with a letter");
            }

            if (!names.Add(name))
            {
                throw Defect("lists.tsv", lineNumber, name, "duplicate list name");
            }

            var words = cells[1].Split(' ');
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var word in words)
            {
                CheckWord(word, "lists.tsv", lineNumber, name);
                if (!seen.Add(word))
                {
                    throw Defect("lists.tsv", lineNumber, name, $"duplicate word '{word}'");
                }
            }

            result.Add(new WordList(name, lineNumber, words));
        }

        if (result.Count == 0)
        {
            throw Defect("lists.tsv", 0, null, "the table holds no list");
        }

        return result;
    }

    /// <summary>
    ///     Parses the concepts table into concepts with parsed (but not yet compiled) rules.
    /// </summary>
    /// <param name="table">The table text.</param>
    /// <returns>The concepts in table order.</returns>
    /// <exception cref="InvalidDataException">The table is malformed.</exception>
    private static List<ParsedConcept> ParseConcepts(string table)
    {
        var lines = SplitTable(table, "concepts.tsv", ConceptsHeader);
        if (lines.Length == 0)
        {
            throw Defect("concepts.tsv", 0, null, "the table holds no concept");
        }

        if (lines.Length > MaxConcepts)
        {
            throw Defect("concepts.tsv", 0, null, $"the table holds {lines.Length} concepts; at most {MaxConcepts} are allowed");
        }

        var result = new List<ParsedConcept>(lines.Length);
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < lines.Length; i++)
        {
            var lineNumber = i + 2;
            var cells = lines[i].Split('\t');
            if (cells.Length != 5)
            {
                throw Defect("concepts.tsv", lineNumber, null, $"expected 5 columns but found {cells.Length}");
            }

            var name = cells[0];
            if (!names.Add(name))
            {
                throw Defect("concepts.tsv", lineNumber, name, "duplicate concept name");
            }

            var isWordScope = cells[4] switch
            {
                "shared" => false,
                "word" => true,
                _ => throw Defect("concepts.tsv", lineNumber, name, $"the scope must be 'shared' or 'word', not '{cells[4]}'"),
            };

            var alternatives = new List<List<ParsedAtom>>();
            foreach (var alternative in cells[3].Split(" || "))
            {
                var atoms = new List<ParsedAtom>();
                foreach (var atom in alternative.Split(" & "))
                {
                    atoms.Add(ParseAtom(atom, lineNumber, name));
                }

                alternatives.Add(atoms);
            }

            result.Add(new ParsedConcept(new ConceptInfo(name, cells[1], cells[2], cells[3], isWordScope), lineNumber, alternatives));
        }

        return result;
    }

    /// <summary>
    ///     Validates the text of a table and splits it into its data lines.
    /// </summary>
    /// <param name="table">The table text.</param>
    /// <param name="tableName">The table's file name, for messages.</param>
    /// <param name="header">The exact header line the table must start with.</param>
    /// <returns>The data lines, without the header and the final line feed.</returns>
    /// <exception cref="InvalidDataException">The table breaks a strict-format rule.</exception>
    private static string[] SplitTable(string table, string tableName, string header)
    {
        if (table.Length == 0 || table[^1] != '\n')
        {
            throw Defect(tableName, 0, null, "the table must end with a line feed");
        }

        if (table[0] == '\uFEFF')
        {
            throw Defect(tableName, 0, null, "the table must not start with a byte order mark");
        }

        if (table.Contains('\r', StringComparison.Ordinal))
        {
            throw Defect(tableName, 0, null, "the table must use line feeds only (found a carriage return)");
        }

        if (!table.IsNormalized(NormalizationForm.FormC))
        {
            throw Defect(tableName, 0, null, "the table is not in Unicode normalization form C");
        }

        var lines = table[..^1].Split('\n');
        if (lines[0] != header)
        {
            throw Defect(tableName, 1, null, $"the header must be exactly '{header.Replace("\t", "<TAB>", StringComparison.Ordinal)}'");
        }

        var data = new string[lines.Length - 1];
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 0)
            {
                throw Defect(tableName, i + 1, null, "blank line");
            }

            foreach (var cell in line.Split('\t'))
            {
                if (cell.Length == 0)
                {
                    throw Defect(tableName, i + 1, null, "empty cell");
                }

                if (cell[0] == ' ' || cell[^1] == ' ')
                {
                    throw Defect(tableName, i + 1, null, "a cell has leading or trailing blanks");
                }

                if (cell.Any(static c => char.IsControl(c)))
                {
                    throw Defect(tableName, i + 1, null, "a cell holds a control character");
                }
            }

            data[i - 1] = line;
        }

        return data;
    }

    /// <summary>
    ///     Parses one atom of a rule.
    /// </summary>
    /// <param name="text">The atom text, without the surrounding separators.</param>
    /// <param name="lineNumber">The table line, for messages.</param>
    /// <param name="concept">The concept name, for messages.</param>
    /// <returns>The parsed atom.</returns>
    /// <exception cref="InvalidDataException">The atom is unknown or malformed.</exception>
    private static ParsedAtom ParseAtom(string text, int lineNumber, string concept)
    {
        var original = text;
        if (text.Length == 0 || text[0] == ' ' || text[^1] == ' ')
        {
            throw Defect("concepts.tsv", lineNumber, concept, "the rule has an empty atom or an atom with surrounding blanks");
        }

        var negate = text[0] == '!';
        if (negate)
        {
            text = text[1..];
        }

        // The two atoms without arguments.
        if (text is "first" or "last")
        {
            return new ParsedAtom(text == "first" ? AtomKind.First : AtomKind.Last, negate, default, 0, 0, [], 0);
        }

        if (text.StartsWith("target.conf", StringComparison.Ordinal))
        {
            return ParseConfidenceAtom(text, negate, lineNumber, concept);
        }

        // Every other atom is "<selector>=<values>".
        var equals = text.IndexOf('=', StringComparison.Ordinal);
        if (equals <= 0)
        {
            throw Defect("concepts.tsv", lineNumber, concept, $"unknown atom '{original}'");
        }

        var selector = text[..equals];
        var values = SplitValues(text[(equals + 1)..], lineNumber, concept, original);
        if (selector.StartsWith("target.", StringComparison.Ordinal))
        {
            return ParseTargetAtom(selector[7..], values, negate, lineNumber, concept, original);
        }

        return ParseWindowAtom(selector, values, negate, lineNumber, concept, original);
    }

    /// <summary>
    ///     Parses a <c>target.conf&gt;=n</c> or <c>target.conf&lt;=n</c> atom.
    /// </summary>
    /// <param name="text">The atom text without a leading negation.</param>
    /// <param name="negate">Whether the atom is negated.</param>
    /// <param name="lineNumber">The table line, for messages.</param>
    /// <param name="concept">The concept name, for messages.</param>
    /// <returns>The parsed atom.</returns>
    /// <exception cref="InvalidDataException">The comparison or the bucket is malformed.</exception>
    private static ParsedAtom ParseConfidenceAtom(string text, bool negate, int lineNumber, string concept)
    {
        var rest = text[11..];
        if (rest.Length != 3 || (rest[..2] != ">=" && rest[..2] != "<=") || rest[2] < '0' || rest[2] > '0' + MaxConfidenceBucket)
        {
            throw Defect("concepts.tsv", lineNumber, concept, $"unknown atom '{text}' (expected target.conf>=n or target.conf<=n with n from 0 to {MaxConfidenceBucket})");
        }

        var kind = rest[0] == '>' ? AtomKind.TargetConfidenceAtLeast : AtomKind.TargetConfidenceAtMost;
        return new ParsedAtom(kind, negate, default, 0, 0, [], rest[2] - '0');
    }

    /// <summary>
    ///     Splits the value part of an atom at <c>|</c> and rejects empty and repeated values.
    /// </summary>
    /// <param name="text">The text after the equals sign.</param>
    /// <param name="lineNumber">The table line, for messages.</param>
    /// <param name="concept">The concept name, for messages.</param>
    /// <param name="atom">The whole atom, for messages.</param>
    /// <returns>The values in written order.</returns>
    /// <exception cref="InvalidDataException">A value is empty or repeated.</exception>
    private static string[] SplitValues(string text, int lineNumber, string concept, string atom)
    {
        var values = text.Split('|');
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            if (value.Length == 0)
            {
                throw Defect("concepts.tsv", lineNumber, concept, $"the atom '{atom}' has an empty value");
            }

            if (!seen.Add(value))
            {
                throw Defect("concepts.tsv", lineNumber, concept, $"the atom '{atom}' repeats the value '{value}'");
            }
        }

        return values;
    }

    /// <summary>
    ///     Parses <c>target.tag</c>, <c>target.shape</c> and <c>target.suffix</c> atoms.
    /// </summary>
    /// <param name="name">The part after <c>target.</c>.</param>
    /// <param name="values">The values.</param>
    /// <param name="negate">Whether the atom is negated.</param>
    /// <param name="lineNumber">The table line, for messages.</param>
    /// <param name="concept">The concept name, for messages.</param>
    /// <param name="atom">The whole atom, for messages.</param>
    /// <returns>The parsed atom.</returns>
    /// <exception cref="InvalidDataException">The atom or one of its values is unknown.</exception>
    private static ParsedAtom ParseTargetAtom(string name, string[] values, bool negate, int lineNumber, string concept, string atom)
    {
        switch (name)
        {
            case "tag":
                var unknownTag = values.FirstOrDefault(static v => Array.IndexOf(TagNames, v) < 0);
                if (unknownTag is not null)
                {
                    throw Defect("concepts.tsv", lineNumber, concept, $"unknown tag '{unknownTag}' in '{atom}'");
                }

                return new ParsedAtom(AtomKind.TargetTag, negate, default, 0, 0, values, 0);
            case "shape":
                var unknownShape = values.FirstOrDefault(static v => Array.IndexOf(ShapeNames, v) < 0);
                if (unknownShape is not null)
                {
                    throw Defect("concepts.tsv", lineNumber, concept, $"unknown shape '{unknownShape}' in '{atom}'");
                }

                return new ParsedAtom(AtomKind.TargetShape, negate, default, 0, 0, values, 0);
            case "suffix":
                foreach (var value in values)
                {
                    CheckWord(value, "concepts.tsv", lineNumber, concept);
                    if (value.Length > 3)
                    {
                        throw Defect("concepts.tsv", lineNumber, concept, $"the suffix '{value}' in '{atom}' is longer than three letters");
                    }
                }

                return new ParsedAtom(AtomKind.TargetSuffix, negate, default, 0, 0, values, 0);
            default:
                throw Defect("concepts.tsv", lineNumber, concept, $"unknown atom '{atom}'");
        }
    }

    /// <summary>
    ///     Parses a <c>tag[o]</c>, <c>class[o]</c>, <c>word[o]</c> or <c>punct[o]</c> atom.
    /// </summary>
    /// <param name="selector">The text before the equals sign, such as <c>tag[-1]</c>.</param>
    /// <param name="values">The values.</param>
    /// <param name="negate">Whether the atom is negated.</param>
    /// <param name="lineNumber">The table line, for messages.</param>
    /// <param name="concept">The concept name, for messages.</param>
    /// <param name="atom">The whole atom, for messages.</param>
    /// <returns>The parsed atom.</returns>
    /// <exception cref="InvalidDataException">The kind, the offsets or a value is invalid.</exception>
    private static ParsedAtom ParseWindowAtom(string selector, string[] values, bool negate, int lineNumber, string concept, string atom)
    {
        var open = selector.IndexOf('[', StringComparison.Ordinal);
        if (open <= 0 || selector[^1] != ']')
        {
            throw Defect("concepts.tsv", lineNumber, concept, $"unknown atom '{atom}'");
        }

        var kind = selector[..open] switch
        {
            "tag" => WindowKind.Tag,
            "class" => WindowKind.Class,
            "word" => WindowKind.Word,
            "punct" => WindowKind.Punctuation,
            _ => throw Defect("concepts.tsv", lineNumber, concept, $"unknown atom '{atom}'"),
        };

        // The offsets: one offset, or a window "a..b" in which any token may match.
        var range = selector[(open + 1)..^1];
        var dots = range.IndexOf("..", StringComparison.Ordinal);
        var low = ParseOffset(dots < 0 ? range : range[..dots], lineNumber, concept, atom);
        var high = dots < 0 ? low : ParseOffset(range[(dots + 2)..], lineNumber, concept, atom);
        if (low > high)
        {
            throw Defect("concepts.tsv", lineNumber, concept, $"the window of '{atom}' ends before it starts");
        }

        if (low == 0 && high == 0)
        {
            throw Defect("concepts.tsv", lineNumber, concept, $"the offset of '{atom}' is the target itself; use a target atom");
        }

        // Check that every value is one the kind knows; lists and literal words are resolved when compiling.
        foreach (var value in values)
        {
            switch (kind)
            {
                case WindowKind.Tag when value != "OUT" && Array.IndexOf(TagNames, value) < 0:
                    throw Defect("concepts.tsv", lineNumber, concept, $"unknown tag '{value}' in '{atom}'");
                case WindowKind.Class when value != "out" && Array.IndexOf(ClassNames, value) < 0:
                    throw Defect("concepts.tsv", lineNumber, concept, $"unknown class '{value}' in '{atom}'");
                case WindowKind.Word when value[0] != '@':
                    CheckWord(value, "concepts.tsv", lineNumber, concept);
                    break;
                case WindowKind.Punctuation:
                    CheckPunctuation(value, lineNumber, concept, atom);
                    break;
            }
        }

        return new ParsedAtom(AtomKind.Window, negate, kind, low, high, values, 0);
    }

    /// <summary>
    ///     Parses one offset of a window atom.
    /// </summary>
    /// <param name="text">The offset text, such as <c>-3</c> or <c>+1</c>.</param>
    /// <param name="lineNumber">The table line, for messages.</param>
    /// <param name="concept">The concept name, for messages.</param>
    /// <param name="atom">The whole atom, for messages.</param>
    /// <returns>The offset, from -8 to +8.</returns>
    /// <exception cref="InvalidDataException">The text is not an integer, or lies beyond the window limit.</exception>
    private static int ParseOffset(string text, int lineNumber, string concept, string atom)
    {
        if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var offset))
        {
            throw Defect("concepts.tsv", lineNumber, concept, $"the offset '{text}' of '{atom}' is not an integer");
        }

        if (offset < -MaxWindowOffset || offset > MaxWindowOffset)
        {
            throw Defect("concepts.tsv", lineNumber, concept, $"the offset {offset} of '{atom}' is beyond {MaxWindowOffset}");
        }

        return offset;
    }

    /// <summary>
    ///     Checks a punctuation value of a <c>punct</c> atom.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="lineNumber">The table line, for messages.</param>
    /// <param name="concept">The concept name, for messages.</param>
    /// <param name="atom">The whole atom, for messages.</param>
    /// <exception cref="InvalidDataException">The value holds a letter or a digit, so it could never be a punctuation token.</exception>
    private static void CheckPunctuation(string value, int lineNumber, string concept, string atom)
    {
        // Step through the scalars by index, so a supplementary-plane letter is one scalar and not two surrogates.
        for (var i = 0; i < value.Length;)
        {
            Rune.DecodeFromUtf16(value.AsSpan(i), out var rune, out var consumed);
            if (Rune.IsLetterOrDigit(rune))
            {
                throw Defect("concepts.tsv", lineNumber, concept, $"the punctuation '{value}' in '{atom}' holds a letter or digit");
            }

            i += consumed;
        }
    }

    /// <summary>
    ///     Checks that a word (or suffix) is in the normalized form a token's hash is computed from.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <param name="table">The table name, for messages.</param>
    /// <param name="lineNumber">The table line, for messages.</param>
    /// <param name="owner">The list or concept name, for messages.</param>
    /// <exception cref="InvalidDataException">
    ///     The word has no letter or digit, has an upper-case ASCII letter or a typographic apostrophe (a token's form never
    ///     has one), or is only digits (every number token has the single form <c>&lt;num&gt;</c>), so it could never match.
    /// </exception>
    private static void CheckWord(string word, string table, int lineNumber, string owner)
    {
        if (word.Length == 0)
        {
            throw Defect(table, lineNumber, owner, "empty word");
        }

        var hasLetterOrDigit = false;
        var onlyDigits = true;
        foreach (var rune in word.EnumerateRunes())
        {
            hasLetterOrDigit |= Rune.IsLetterOrDigit(rune);
            onlyDigits &= Rune.IsDigit(rune);
        }

        if (!hasLetterOrDigit)
        {
            throw Defect(table, lineNumber, owner, $"the word '{word}' has no letter or digit, so it can never match a word");
        }

        if (onlyDigits)
        {
            throw Defect(table, lineNumber, owner, $"the word '{word}' is only digits; every number has the single form <num> and never matches");
        }

        if (word.Any(static unit => unit is (>= 'A' and <= 'Z') or '\u2018' or '\u2019' or ' '))
        {
            throw Defect(table, lineNumber, owner, $"the word '{word}' is not normalized (use lower case, the plain apostrophe and no blank)");
        }
    }

    /// <summary>
    ///     Tests whether a text is a valid list name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True for lower-case ASCII letters, digits and hyphens that start with a letter.</returns>
    private static bool IsListName(string name)
    {
        return name.Length > 0
            && name[0] is >= 'a' and <= 'z'
            && name.All(static unit => unit is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
    }

    /// <summary>
    ///     Builds the exception for a defect in a table.
    /// </summary>
    /// <param name="table">The table's file name.</param>
    /// <param name="lineNumber">The 1-based line, or 0 for a defect of the whole table.</param>
    /// <param name="owner">The concept or list the line defines, or null.</param>
    /// <param name="reason">The fixed reason.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidDataException Defect(string table, int lineNumber, string? owner, string reason)
    {
        var where = lineNumber > 0 ? $"{table} line {lineNumber}" : table;
        return new InvalidDataException(owner is null ? $"{where}: {reason}." : $"{where} ('{owner}'): {reason}.");
    }

    // ----- Compiling -----

    /// <summary>
    ///     Compiles parsed concepts into the flat arrays the evaluator runs.
    /// </summary>
    /// <param name="parsed">The parsed concepts.</param>
    /// <param name="lists">The word lists.</param>
    /// <returns>The compiled parts of a catalog.</returns>
    /// <exception cref="InvalidDataException">A rule names an unknown list, a list is unused, a limit is exceeded or two words collide.</exception>
    private static Compiled Compile(List<ParsedConcept> parsed, List<WordList> lists)
    {
        var listByName = lists.ToDictionary(static l => l.Name, StringComparer.Ordinal);
        var wordSets = new List<string[]>();
        var setIds = new Dictionary<string, int>(StringComparer.Ordinal);
        var usedLists = new HashSet<string>(StringComparer.Ordinal);
        var punctuation = new Dictionary<string, int>(StringComparer.Ordinal);
        var windowIds = new Dictionary<Window, int>();
        var windows = new List<Window>();
        var suffixSets = new List<SuffixSet>();
        var atoms = new List<CompiledAtom>();
        var conceptStarts = new List<int>();
        var alternativeStarts = new List<int>();
        var usesFirst = false;
        var usesLast = false;

        foreach (var concept in parsed)
        {
            conceptStarts.Add(alternativeStarts.Count);
            foreach (var alternative in concept.Alternatives)
            {
                alternativeStarts.Add(atoms.Count);
                foreach (var atom in alternative)
                {
                    usesFirst |= atom.Kind == AtomKind.First;
                    usesLast |= atom.Kind == AtomKind.Last;
                    atoms.Add(CompileAtom(atom, concept, listByName, wordSets, setIds, usedLists, punctuation, windowIds, windows, suffixSets));
                }
            }
        }

        conceptStarts.Add(alternativeStarts.Count);
        alternativeStarts.Add(atoms.Count);

        // Every list must be used: a list nobody reads is a defect (a topic that was removed but not its words).
        var unused = lists.FirstOrDefault(list => !usedLists.Contains(list.Name));
        if (unused is not null)
        {
            throw Defect("lists.tsv", unused.Line, unused.Name, "no rule uses this list");
        }

        var (wordMasks, shortest, longest) = BuildWordMasks(wordSets);
        var punctuationMasks = BuildPunctuationMasks(punctuation);

        // Which window kinds read each offset, so the evaluator visits only those.
        var needs = new byte[OffsetCount];
        foreach (var window in windows)
        {
            for (var o = window.Low; o <= window.High; o++)
            {
                if (o != 0)
                {
                    needs[o + MaxWindowOffset] |= (byte)(1 << (int)window.Kind);
                }
            }
        }

        return new Compiled
        {
            Concepts = [.. parsed.Select(static p => p.Info)],
            ConceptAlternativeStart = [.. conceptStarts],
            AlternativeAtomStart = [.. alternativeStarts],
            Atoms = [.. atoms],
            Windows = [.. windows],
            OffsetNeeds = needs,
            SuffixSets = [.. suffixSets],
            WordMasks = wordMasks,
            PunctuationMasks = punctuationMasks,
            ShortestWord = shortest,
            LongestWord = longest,
            UsesFirst = usesFirst,
            UsesLast = usesLast,
        };
    }

    /// <summary>
    ///     Compiles one parsed atom, registering the windows, word sets, punctuation marks and suffix sets it needs.
    /// </summary>
    /// <param name="atom">The parsed atom.</param>
    /// <param name="concept">The concept the atom belongs to, for messages.</param>
    /// <param name="listByName">The lists by name.</param>
    /// <param name="wordSets">The registered word sets.</param>
    /// <param name="setIds">The ids of the registered word sets by key.</param>
    /// <param name="usedLists">Receives the names of the lists a rule uses.</param>
    /// <param name="punctuation">The registered punctuation marks.</param>
    /// <param name="windowIds">The ids of the registered windows.</param>
    /// <param name="windows">The registered windows.</param>
    /// <param name="suffixSets">The registered suffix sets.</param>
    /// <returns>The compiled atom.</returns>
    /// <exception cref="InvalidDataException">The atom names an unknown list or exceeds a limit.</exception>
    private static CompiledAtom CompileAtom(
        ParsedAtom atom,
        ParsedConcept concept,
        Dictionary<string, WordList> listByName,
        List<string[]> wordSets,
        Dictionary<string, int> setIds,
        HashSet<string> usedLists,
        Dictionary<string, int> punctuation,
        Dictionary<Window, int> windowIds,
        List<Window> windows,
        List<SuffixSet> suffixSets)
    {
        var line = concept.Line;
        var name = concept.Info.Name;
        switch (atom.Kind)
        {
            case AtomKind.TargetTag:
                return new CompiledAtom(atom.Kind, atom.Negate, 0, atom.Values.Aggregate(0UL, static (m, v) => m | (1UL << HeteronymContext.UposCode(v))));
            case AtomKind.TargetShape:
                return new CompiledAtom(atom.Kind, atom.Negate, 0, atom.Values.Aggregate(0UL, static (m, v) => m | (1UL << (Array.IndexOf(ShapeNames, v) + 1))));
            case AtomKind.TargetConfidenceAtLeast:
            case AtomKind.TargetConfidenceAtMost:
                return new CompiledAtom(atom.Kind, atom.Negate, atom.Number, 0);
            case AtomKind.TargetSuffix:
                suffixSets.Add(BuildSuffixSet(atom.Values, line, name));
                return new CompiledAtom(atom.Kind, atom.Negate, suffixSets.Count - 1, 0);
            case AtomKind.First:
            case AtomKind.Last:
                return new CompiledAtom(atom.Kind, atom.Negate, 0, 0);
        }

        // A window atom: its mask is over tag codes, class bits, word-set ids or punctuation ids.
        ulong mask = 0;
        switch (atom.Window)
        {
            case WindowKind.Tag:
                foreach (var value in atom.Values)
                {
                    mask |= value == "OUT" ? 1UL : 1UL << HeteronymContext.UposCode(value);
                }

                break;
            case WindowKind.Class:
                foreach (var value in atom.Values)
                {
                    mask |= value == "out" ? 1UL << OutsideClassBit : 1UL << Array.IndexOf(ClassNames, value);
                }

                break;
            case WindowKind.Word:
                mask = WordMask(atom, line, name, listByName, wordSets, setIds, usedLists);
                break;
            default:
                foreach (var value in atom.Values)
                {
                    if (!punctuation.TryGetValue(value, out var id))
                    {
                        id = punctuation.Count;
                        if (id >= MaxPunctuation)
                        {
                            throw Defect("concepts.tsv", line, name, $"more than {MaxPunctuation} distinct punctuation marks are used");
                        }

                        punctuation[value] = id;
                    }

                    mask |= 1UL << id;
                }

                break;
        }

        var window = new Window(atom.Window, atom.Low, atom.High);
        if (!windowIds.TryGetValue(window, out var windowId))
        {
            windowId = windows.Count;
            if (windowId >= MaxWindows)
            {
                throw Defect("concepts.tsv", line, name, $"more than {MaxWindows} distinct windows are used");
            }

            windowIds[window] = windowId;
            windows.Add(window);
        }

        return new CompiledAtom(AtomKind.Window, atom.Negate, windowId, mask);
    }

    /// <summary>
    ///     Computes the word-set mask of a word atom, registering the sets it uses.
    /// </summary>
    /// <param name="atom">The word atom.</param>
    /// <param name="line">The table line, for messages.</param>
    /// <param name="name">The concept name, for messages.</param>
    /// <param name="listByName">The lists by name.</param>
    /// <param name="wordSets">The registered word sets.</param>
    /// <param name="setIds">The ids of the registered word sets by key.</param>
    /// <param name="usedLists">Receives the names of the lists the atom uses.</param>
    /// <returns>The mask with one bit per word set the atom accepts.</returns>
    /// <exception cref="InvalidDataException">The atom names an unknown list or there are too many word sets.</exception>
    /// <remarks>
    ///     Each <c>@list</c> is a word set of its own, and the literal words of the atom together form one more set
    ///     (identified by their sorted contents, so two atoms that name the same literal words share it).
    /// </remarks>
    private static ulong WordMask(
        ParsedAtom atom,
        int line,
        string name,
        Dictionary<string, WordList> listByName,
        List<string[]> wordSets,
        Dictionary<string, int> setIds,
        HashSet<string> usedLists)
    {
        ulong mask = 0;
        var literals = new List<string>();
        foreach (var value in atom.Values)
        {
            if (value[0] != '@')
            {
                literals.Add(value);
                continue;
            }

            var listName = value[1..];
            if (!listByName.TryGetValue(listName, out var list))
            {
                throw Defect("concepts.tsv", line, name, $"unknown list '{value}'");
            }

            usedLists.Add(listName);
            mask |= 1UL << RegisterSet("@" + listName, list.Words, wordSets, setIds, line, name);
        }

        if (literals.Count > 0)
        {
            literals.Sort(StringComparer.Ordinal);
            mask |= 1UL << RegisterSet("=" + string.Join('|', literals), [.. literals], wordSets, setIds, line, name);
        }

        return mask;
    }

    /// <summary>
    ///     Registers a word set, or finds the id of an identical one.
    /// </summary>
    /// <param name="key">The identity of the set (<c>@list</c> or <c>=sorted|literal|words</c>).</param>
    /// <param name="words">The words of the set.</param>
    /// <param name="wordSets">The registered sets.</param>
    /// <param name="setIds">The ids by key.</param>
    /// <param name="line">The table line, for messages.</param>
    /// <param name="name">The concept name, for messages.</param>
    /// <returns>The bit index of the set.</returns>
    /// <exception cref="InvalidDataException">More than <see cref="MaxWordSets"/> sets are used.</exception>
    private static int RegisterSet(string key, string[] words, List<string[]> wordSets, Dictionary<string, int> setIds, int line, string name)
    {
        if (setIds.TryGetValue(key, out var id))
        {
            return id;
        }

        id = wordSets.Count;
        if (id >= MaxWordSets)
        {
            throw Defect("concepts.tsv", line, name, $"more than {MaxWordSets} distinct word lists and literal word groups are used");
        }

        setIds[key] = id;
        wordSets.Add(words);
        return id;
    }

    /// <summary>
    ///     Builds the hash-keyed membership masks of all words of all word sets.
    /// </summary>
    /// <param name="wordSets">The word sets; the index is the bit.</param>
    /// <returns>The frozen dictionary and the shortest and longest word length.</returns>
    /// <exception cref="InvalidDataException">Two different words have the same hash, so a token could match the wrong one.</exception>
    private static (FrozenDictionary<uint, ulong> Masks, int Shortest, int Longest) BuildWordMasks(List<string[]> wordSets)
    {
        var masks = new Dictionary<uint, ulong>();
        var owners = new Dictionary<uint, string>();
        var shortest = int.MaxValue;
        var longest = 0;
        for (var set = 0; set < wordSets.Count; set++)
        {
            foreach (var word in wordSets[set])
            {
                var hash = FeatureHashing.Fnv1a(word);
                if (owners.TryGetValue(hash, out var other) && !string.Equals(other, word, StringComparison.Ordinal))
                {
                    throw Defect("lists.tsv", 0, null, $"the words '{other}' and '{word}' have the same hash");
                }

                owners[hash] = word;
                masks[hash] = (masks.TryGetValue(hash, out var existing) ? existing : 0UL) | (1UL << set);
                shortest = Math.Min(shortest, word.Length);
                longest = Math.Max(longest, word.Length);
            }
        }

        return (masks.ToFrozenDictionary(), shortest == int.MaxValue ? 0 : shortest, longest);
    }

    /// <summary>
    ///     Builds the hash-keyed masks of the punctuation marks the atoms name.
    /// </summary>
    /// <param name="punctuation">The marks and their bit indexes.</param>
    /// <returns>The frozen dictionary.</returns>
    /// <exception cref="InvalidDataException">Two different marks have the same hash.</exception>
    private static FrozenDictionary<uint, ulong> BuildPunctuationMasks(Dictionary<string, int> punctuation)
    {
        var masks = new Dictionary<uint, ulong>();
        var owners = new Dictionary<uint, string>();
        foreach (var (mark, id) in punctuation)
        {
            var hash = FeatureHashing.Fnv1a(mark);
            if (owners.TryGetValue(hash, out var other))
            {
                throw Defect("concepts.tsv", 0, null, $"the punctuation marks '{other}' and '{mark}' have the same hash");
            }

            owners[hash] = mark;
            masks[hash] = 1UL << id;
        }

        return masks.ToFrozenDictionary();
    }

    /// <summary>
    ///     Builds the suffix set of a <c>target.suffix</c> atom: the hashes of its values, grouped by length.
    /// </summary>
    /// <param name="values">The suffixes, one to three code units each.</param>
    /// <param name="line">The table line, for messages.</param>
    /// <param name="name">The concept name, for messages.</param>
    /// <returns>The set.</returns>
    /// <exception cref="InvalidDataException">A suffix hashes to 0, which stands for "the form is shorter" in a token.</exception>
    private static SuffixSet BuildSuffixSet(string[] values, int line, string name)
    {
        var groups = new List<uint>[3] { [], [], [] };
        foreach (var value in values)
        {
            var hash = FeatureHashing.Fnv1a(value);
            if (hash == 0)
            {
                throw Defect("concepts.tsv", line, name, $"the suffix '{value}' has the reserved hash 0");
            }

            groups[value.Length - 1].Add(hash);
        }

        return new SuffixSet([.. groups[0]], [.. groups[1]], [.. groups[2]]);
    }

    // ----- Private types -----

    /// <summary>The kinds of compiled atom.</summary>
    private enum AtomKind : byte
    {
        /// <summary>A tag, class, word or punctuation test over a window of offsets.</summary>
        Window,

        /// <summary>The target's tag is one of a set.</summary>
        TargetTag,

        /// <summary>The target's shape is one of a set.</summary>
        TargetShape,

        /// <summary>The target's confidence bucket is at least a number.</summary>
        TargetConfidenceAtLeast,

        /// <summary>The target's confidence bucket is at most a number.</summary>
        TargetConfidenceAtMost,

        /// <summary>The target ends in one of a set of suffixes.</summary>
        TargetSuffix,

        /// <summary>No word precedes the target.</summary>
        First,

        /// <summary>No word follows the target.</summary>
        Last,
    }

    /// <summary>The kinds of window atom; the value is the row of the per-offset bit table and the bit of an offset's needs.</summary>
    private enum WindowKind : byte
    {
        /// <summary>A Universal Dependencies tag test.</summary>
        Tag = 0,

        /// <summary>A closed class test.</summary>
        Class = 1,

        /// <summary>A word-set membership test.</summary>
        Word = 2,

        /// <summary>A punctuation mark test.</summary>
        Punctuation = 3,
    }

    /// <summary>One distinct window of offsets of one kind.</summary>
    /// <param name="Kind">The kind of the atoms that read it.</param>
    /// <param name="Low">The first offset.</param>
    /// <param name="High">The last offset.</param>
    private readonly record struct Window(WindowKind Kind, int Low, int High);

    /// <summary>One compiled atom: what to test and against which precomputed value.</summary>
    /// <param name="Kind">The kind of the atom.</param>
    /// <param name="Negate">Whether the result is inverted.</param>
    /// <param name="Index">The window index, the suffix set index or the confidence bucket, by kind.</param>
    /// <param name="Mask">The bit mask the value is tested against, by kind.</param>
    private readonly record struct CompiledAtom(AtomKind Kind, bool Negate, int Index, ulong Mask);

    /// <summary>The suffix hashes of one suffix atom, grouped by the suffix length.</summary>
    /// <param name="OneUnit">The hashes of the one-letter suffixes.</param>
    /// <param name="TwoUnits">The hashes of the two-letter suffixes.</param>
    /// <param name="ThreeUnits">The hashes of the three-letter suffixes.</param>
    private sealed record SuffixSet(uint[] OneUnit, uint[] TwoUnits, uint[] ThreeUnits);

    /// <summary>One row of the lists table.</summary>
    /// <param name="Name">The list name.</param>
    /// <param name="Line">The table line.</param>
    /// <param name="Words">The words.</param>
    private sealed record WordList(string Name, int Line, string[] Words);

    /// <summary>One atom as written, before compiling.</summary>
    /// <param name="Kind">The kind.</param>
    /// <param name="Negate">Whether the atom is negated.</param>
    /// <param name="Window">The window kind of a window atom.</param>
    /// <param name="Low">The first offset of a window atom.</param>
    /// <param name="High">The last offset of a window atom.</param>
    /// <param name="Values">The values as written.</param>
    /// <param name="Number">The confidence bucket of a confidence atom.</param>
    private sealed record ParsedAtom(AtomKind Kind, bool Negate, WindowKind Window, int Low, int High, string[] Values, int Number);

    /// <summary>One concept as written, before compiling.</summary>
    /// <param name="Info">The description of the concept.</param>
    /// <param name="Line">The table line.</param>
    /// <param name="Alternatives">The alternative rules, each a conjunction of atoms.</param>
    private sealed record ParsedConcept(ConceptInfo Info, int Line, List<List<ParsedAtom>> Alternatives);

    /// <summary>The compiled parts of a catalog.</summary>
    private sealed class Compiled
    {
        /// <summary>Gets the concepts in table order.</summary>
        public required ConceptInfo[] Concepts { get; init; }

        /// <summary>Gets the first alternative of each concept, plus an end entry.</summary>
        public required int[] ConceptAlternativeStart { get; init; }

        /// <summary>Gets the first atom of each alternative, plus an end entry.</summary>
        public required int[] AlternativeAtomStart { get; init; }

        /// <summary>Gets the compiled atoms.</summary>
        public required CompiledAtom[] Atoms { get; init; }

        /// <summary>Gets the distinct windows.</summary>
        public required Window[] Windows { get; init; }

        /// <summary>Gets the window kinds that read each offset.</summary>
        public required byte[] OffsetNeeds { get; init; }

        /// <summary>Gets the suffix sets.</summary>
        public required SuffixSet[] SuffixSets { get; init; }

        /// <summary>Gets the word-set membership masks by word hash.</summary>
        public required FrozenDictionary<uint, ulong> WordMasks { get; init; }

        /// <summary>Gets the punctuation masks by mark hash.</summary>
        public required FrozenDictionary<uint, ulong> PunctuationMasks { get; init; }

        /// <summary>Gets the shortest list word length.</summary>
        public required int ShortestWord { get; init; }

        /// <summary>Gets the longest list word length.</summary>
        public required int LongestWord { get; init; }

        /// <summary>Gets whether an atom uses the first-word fact.</summary>
        public required bool UsesFirst { get; init; }

        /// <summary>Gets whether an atom uses the last-word fact.</summary>
        public required bool UsesLast { get; init; }
    }
}
