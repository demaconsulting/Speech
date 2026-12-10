using System.Numerics;

namespace DemaConsulting.Speech.Text.En.HeteronymSubsystem;

/// <summary>
///     The family a feature belongs to; the trainer regularizes each family on its own and an explanation names features
///     by it.
/// </summary>
internal enum FeatureKind : byte
{
    /// <summary>The per-word bias: the prior of a reading before any evidence.</summary>
    Bias = 0,

    /// <summary>Evidence from particular words: the target's form, the words and bigrams around it, the bag of content words.</summary>
    Lexical = 1,

    /// <summary>Evidence from the shape of the context: closed classes, distances, position, punctuation, shapes and endings.</summary>
    Structure = 2,

    /// <summary>Evidence from the tagger: the part of speech of the target and its neighbors.</summary>
    Pos = 3,

    /// <summary>One named concept of the <see cref="ConceptCatalog"/> that holds for the target.</summary>
    Concept = 4,
}

/// <summary>
///     Receives the identity of every feature <see cref="HeteronymFeatureExtractor"/> writes, so an explanation can name
///     it and the trainer can audit that no two identities of one headword share a key.
/// </summary>
internal interface IFeatureObserver
{
    /// <summary>
    ///     Observes one feature, in the order it is written.
    /// </summary>
    /// <param name="key">The feature key written to the feature buffer.</param>
    /// <param name="template">The template number; <see cref="HeteronymFeatureExtractor.ConceptTemplate"/> for a concept.</param>
    /// <param name="first">The first template argument; the concept index for a concept.</param>
    /// <param name="second">The second template argument; 0 for a concept.</param>
    void Observe(uint key, uint template, uint first, uint second);
}

/// <summary>
///     The observer that observes nothing; the extraction call that takes no observer uses it, and the call is then
///     specialized so the observation costs nothing.
/// </summary>
internal readonly struct NoFeatureObserver : IFeatureObserver
{
    /// <inheritdoc/>
    public void Observe(uint key, uint template, uint first, uint second)
    {
    }
}

/// <summary>
///     Turns one tagged sentence and a target word into the hashed features the heteronym model
///     scores, deterministically and without allocating.
/// </summary>
/// <remarks>
///     <para>
///     <b>Feature set 2.</b> The templates are the part-of-speech-assisted set measured in the
///     heteronym spike: the bias, the target's form, suffixes and shape; the words at offsets -3 to
///     +3, their bigrams and the form around the target; the shapes and suffixes of the nearest
///     neighbors; a bag of content words within eight tokens; the closed classes around the target
///     and the distance to the nearest determiner, modal, <c>to</c>, auxiliary and negation on its
///     left; the position in the sentence and the punctuation next to the target; and the target's
///     and its neighbors' part of speech. Feature set 2 appends one feature for every concept of the
///     <see cref="ConceptCatalog"/> that holds for the target, in concept order. Differences from the spike: the
///     context is the target's own sentence (positions beyond it are the markers <c>&lt;S&gt;</c> and
///     <c>&lt;/S&gt;</c>, class 255, tag 0).
///     </para>
///     <para>
///     <b>One list, exact per-word weights.</b> The extractor writes one list of 32-bit feature keys. A model
///     keeps a dictionary of keys per headword group and a weight per reading and key, so the same key means the
///     same evidence for every reading of the word and nothing is hashed into a table shared with other words
///     (feature set 1 wrote a conjoined and a shared list and hashed both into one table). The key of a
///     feature is the hash of its template number and its two arguments, so two different features of one word
///     may share a key with a probability of about one in 2^32 per pair; the trainer audits that and refuses to
///     train when it happens. A key may appear more than once in the list (two equal words in the bag of content
///     words); a weight is then counted once per occurrence, which is the feature's count.
///     </para>
///     <para>
///     <b>Output.</b> The first <c>legacyCount</c> keys are the features of the sentence; the rest are the
///     concepts. The count never exceeds <see cref="MaxFeatures"/>; a caller that supplies a smaller buffer gets an
///     <see cref="InvalidOperationException"/>, which is a defect, never a data condition. A caller that needs the
///     identity of each feature passes an <see cref="IFeatureObserver"/>.
///     </para>
///     <para>
///     Nothing here depends on the culture, the operating system or the process; the type is
///     static and thread-safe. Any change to a template, a number or a hash must raise
///     <see cref="FeatureSetVersion"/>, which makes every older model unusable.
///     </para>
/// </remarks>
internal static class HeteronymFeatureExtractor
{
    /// <summary>The version of the feature set; a model records it and the classifier rejects any other.</summary>
    internal const int FeatureSetVersion = 2;

    /// <summary>The most features of the sentence (not concepts) one target can have; the real maximum is 78.</summary>
    internal const int MaxLegacyFeatures = 96;

    /// <summary>The size of the feature buffer that is always enough: the sentence features and every concept a catalog may hold.</summary>
    internal const int MaxFeatures = MaxLegacyFeatures + ConceptCatalog.MaxConcepts;

    /// <summary>The template number of a concept feature.</summary>
    internal const uint ConceptTemplate = ConceptCatalog.FeatureTemplate;

    /// <summary>The farthest offset of the content-word bag.</summary>
    internal const int BagRadius = 8;

    /// <summary>The offset base that keeps an offset non-negative inside a hash argument.</summary>
    internal const int OffsetBase = 8;

    /// <summary>The farthest distance looked at for the closed-class distance features.</summary>
    internal const int DistanceRadius = 3;

    /// <summary>The template numbers; part of the feature-set definition. <see cref="FeatureDescriber"/> names the features by them.</summary>
    internal const uint TplBias = 0, TplTarget = 1, TplTargetSuffix = 2, TplTargetShape = 3, TplWord = 4, TplPrevBigram = 5,
        TplNextBigram = 6, TplSurround = 7, TplNeighborShape = 8, TplNeighborSuffix2 = 9, TplNeighborSuffix3 = 10,
        TplClass = 11, TplClassPairLR = 12, TplClassPairLL = 13, TplClassPairRR = 14, TplFuncWord = 15, TplDetDist = 16,
        TplModalDist = 17, TplToDist = 18, TplAuxDist = 19, TplNegDist = 20, TplInitial = 21, TplPosIdx = 22,
        TplPunctPrev = 23, TplPunctNext = 24, TplLastWord = 25, TplBag = 26, TplTargetUpos = 27, TplTargetUposOnly = 28,
        TplNeighborUpos = 29, TplUposBigram = 30, TplPrevWordTarget = 31;

    /// <summary>The hash of the sentence-start marker word.</summary>
    private static readonly uint StartMarker = FeatureHashing.Fnv1a("<S>");

    /// <summary>The hash of the sentence-end marker word.</summary>
    private static readonly uint EndMarker = FeatureHashing.Fnv1a("</S>");

    /// <summary>
    ///     Extracts the features of one target word.
    /// </summary>
    /// <param name="sentence">The tokens of the target's sentence in text order, punctuation included.</param>
    /// <param name="target">The index of the target token within <paramref name="sentence"/>.</param>
    /// <param name="catalog">The concept catalog whose active concepts are appended as features. Must not be null.</param>
    /// <param name="features">Receives the feature keys; at least <see cref="MaxFeatures"/> long.</param>
    /// <param name="legacyCount">The number of keys that are features of the sentence; the keys after them are concepts.</param>
    /// <param name="count">The total number of keys written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="catalog"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not inside <paramref name="sentence"/>.</exception>
    /// <exception cref="InvalidOperationException">The buffer is too small for the features (a defect: use <see cref="MaxFeatures"/>).</exception>
    /// <remarks>Allocation-free and thread-safe; the same input always writes the same keys in the same order.</remarks>
    internal static void Extract(
        ReadOnlySpan<ContextToken> sentence,
        int target,
        ConceptCatalog catalog,
        Span<uint> features,
        out int legacyCount,
        out int count) =>
        Extract(sentence, target, catalog, features, default(NoFeatureObserver), out legacyCount, out count);

    /// <summary>
    ///     Extracts the features of one target word and reports the identity of each to an observer.
    /// </summary>
    /// <typeparam name="TObserver">
    ///     The observer type. A struct observer is copied into the extraction, so it must reach its state through a
    ///     reference (a list or an array it holds); that also lets the call be specialized without any cost for
    ///     <see cref="NoFeatureObserver"/>.
    /// </typeparam>
    /// <param name="sentence">The tokens of the target's sentence in text order, punctuation included.</param>
    /// <param name="target">The index of the target token within <paramref name="sentence"/>.</param>
    /// <param name="catalog">The concept catalog whose active concepts are appended as features. Must not be null.</param>
    /// <param name="features">Receives the feature keys; at least <see cref="MaxFeatures"/> long.</param>
    /// <param name="observer">The observer, called once per feature in the order the keys are written.</param>
    /// <param name="legacyCount">The number of keys that are features of the sentence; the keys after them are concepts.</param>
    /// <param name="count">The total number of keys written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="catalog"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not inside <paramref name="sentence"/>.</exception>
    /// <exception cref="InvalidOperationException">The buffer is too small for the features (a defect: use <see cref="MaxFeatures"/>).</exception>
    internal static void Extract<TObserver>(
        ReadOnlySpan<ContextToken> sentence,
        int target,
        ConceptCatalog catalog,
        Span<uint> features,
        TObserver observer,
        out int legacyCount,
        out int count)
        where TObserver : IFeatureObserver
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if ((uint)target >= (uint)sentence.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(target), "The target is not a token of the sentence.");
        }

        var writer = new FeatureWriter<TObserver>(features, observer);
        var t = sentence[target];

        // The target itself: bias, form (which captures inflection), suffixes and shape.
        writer.Add(TplBias, 0, 0);
        writer.Add(TplTarget, t.LowerHash, 0);
        for (uint k = 1; k <= 3; k++)
        {
            if (t.LowerLength >= k)
            {
                writer.Add(TplTargetSuffix, k, SuffixHash(t, k));
            }
        }

        writer.Add(TplTargetShape, t.Shape, 0);

        // The words at -3..+3, the bigrams and the form around the target.
        for (var offset = -3; offset <= 3; offset++)
        {
            if (offset != 0)
            {
                writer.Add(TplWord, (uint)(offset + OffsetBase), WordHash(sentence, target, offset));
            }
        }

        writer.Add(TplPrevBigram, WordHash(sentence, target, -2), WordHash(sentence, target, -1));
        writer.Add(TplNextBigram, WordHash(sentence, target, 1), WordHash(sentence, target, 2));
        writer.Add(TplSurround, WordHash(sentence, target, -1), WordHash(sentence, target, 1));
        writer.Add(TplPrevWordTarget, WordHash(sentence, target, -1), t.LowerHash);

        // The shape and the endings of the nearest neighbors.
        for (var offset = -2; offset <= 2; offset++)
        {
            if (offset == 0)
            {
                continue;
            }

            var found = TryGet(sentence, target, offset, out var neighbor);
            writer.Add(TplNeighborShape, (uint)(offset + OffsetBase), found ? neighbor.Shape : 0u);
            if (found && neighbor.IsWord)
            {
                if (neighbor.LowerLength > 2)
                {
                    writer.Add(TplNeighborSuffix2, (uint)(offset + OffsetBase), neighbor.Suffix2Hash);
                }

                if (neighbor.LowerLength > 3)
                {
                    writer.Add(TplNeighborSuffix3, (uint)(offset + OffsetBase), neighbor.Suffix3Hash);
                }
            }
        }

        // The bag of content words within eight tokens: topical evidence for lexical heteronyms.
        for (var offset = -BagRadius; offset <= BagRadius; offset++)
        {
            if (offset != 0
                && TryGet(sentence, target, offset, out var content)
                && content.IsWord && content.Class == HeteronymContext.ClassNone && content.LowerLength > 2)
            {
                writer.Add(TplBag, content.LowerHash, 0);
            }
        }

        // The closed classes around the target and the closed words next to it.
        for (var offset = -3; offset <= 3; offset++)
        {
            if (offset != 0)
            {
                writer.Add(TplClass, (uint)(offset + OffsetBase), ClassAt(sentence, target, offset));
            }
        }

        writer.Add(TplClassPairLR, ClassAt(sentence, target, -1), ClassAt(sentence, target, 1));
        writer.Add(TplClassPairLL, ClassAt(sentence, target, -2), ClassAt(sentence, target, -1));
        writer.Add(TplClassPairRR, ClassAt(sentence, target, 1), ClassAt(sentence, target, 2));
        for (var offset = -2; offset <= 2; offset++)
        {
            if (offset != 0
                && TryGet(sentence, target, offset, out var functionWord)
                && functionWord.Class >= HeteronymContext.ClassDet)
            {
                writer.Add(TplFuncWord, (uint)(offset + OffsetBase), functionWord.LowerHash);
            }
        }

        writer.Add(TplDetDist, DistanceToClass(sentence, target, HeteronymContext.ClassDet), 0);
        writer.Add(TplModalDist, DistanceToClass(sentence, target, HeteronymContext.ClassModal), 0);
        writer.Add(TplToDist, DistanceToClass(sentence, target, HeteronymContext.ClassTo), 0);
        writer.Add(TplAuxDist, DistanceToClass(sentence, target, HeteronymContext.ClassAux), 0);
        writer.Add(TplNegDist, DistanceToClass(sentence, target, HeteronymContext.ClassNeg), 0);

        // The position in the sentence: words before (capped at three) and whether any follow.
        var wordsBefore = 0;
        for (var i = 0; i < target && wordsBefore < 3; i++)
        {
            if (sentence[i].IsWord)
            {
                wordsBefore++;
            }
        }

        var anyAfter = false;
        for (var i = target + 1; i < sentence.Length && !anyAfter; i++)
        {
            anyAfter = sentence[i].IsWord;
        }

        writer.Add(TplInitial, wordsBefore == 0 ? 1u : 0u, 0);
        writer.Add(TplPosIdx, (uint)wordsBefore, 0);
        writer.Add(TplLastWord, anyAfter ? 0u : 1u, 0);
        writer.Add(TplPunctPrev, PunctuationFeature(sentence, target, -1), 0);
        writer.Add(TplPunctNext, PunctuationFeature(sentence, target, 1), 0);

        // The part of speech of the target and its neighbors (the tagger's own tokens, so alignment is exact).
        writer.Add(TplTargetUpos, t.Upos, t.ConfidenceBucket);
        writer.Add(TplTargetUposOnly, t.Upos, 0);
        for (var offset = -2; offset <= 2; offset++)
        {
            if (offset != 0)
            {
                writer.Add(TplNeighborUpos, (uint)(offset + OffsetBase), UposAt(sentence, target, offset));
            }
        }

        writer.Add(TplUposBigram, UposAt(sentence, target, -1) | 0x100u, UposAt(sentence, target, 0));
        writer.Add(TplUposBigram, UposAt(sentence, target, 0) | 0x200u, UposAt(sentence, target, 1));
        writer.Add(TplUposBigram, UposAt(sentence, target, -1) | 0x300u, UposAt(sentence, target, 1));
        writer.Add(TplUposBigram, UposAt(sentence, target, -2) | 0x400u, UposAt(sentence, target, -1));
        writer.Add(TplUposBigram, UposAt(sentence, target, 1) | 0x500u, UposAt(sentence, target, 2));

        // The concepts that hold for the target, in concept order, each under the key the catalog assigns.
        legacyCount = writer.Count;
        var active = catalog.Evaluate(sentence, target);
        var low = (ulong)active;
        var high = (ulong)(active >> 64);
        while (low != 0)
        {
            var index = BitOperations.TrailingZeroCount(low);
            low &= low - 1;
            writer.AddConcept(catalog, index);
        }

        while (high != 0)
        {
            var index = 64 + BitOperations.TrailingZeroCount(high);
            high &= high - 1;
            writer.AddConcept(catalog, index);
        }

        count = writer.Count;
    }

    /// <summary>
    ///     Gets the family of a feature template.
    /// </summary>
    /// <param name="template">The template number.</param>
    /// <returns>
    ///     <see cref="FeatureKind.Bias"/> for the bias, <see cref="FeatureKind.Concept"/> for a concept,
    ///     <see cref="FeatureKind.Lexical"/> for the templates of particular words (the target's form, the words, bigrams
    ///     and neighbor endings, the bag, the previous word with the target), <see cref="FeatureKind.Pos"/> for the tagger's
    ///     tags and <see cref="FeatureKind.Structure"/> for every other template.
    /// </returns>
    /// <remarks>The trainer's regularization classes and the names of an explanation follow this table; it is part of the feature-set definition.</remarks>
    internal static FeatureKind KindOf(uint template) => template switch
    {
        TplBias => FeatureKind.Bias,
        ConceptTemplate => FeatureKind.Concept,
        TplTarget or TplWord or TplPrevBigram or TplNextBigram or TplSurround or TplNeighborSuffix2 or TplNeighborSuffix3
            or TplBag or TplPrevWordTarget => FeatureKind.Lexical,
        TplTargetUpos or TplTargetUposOnly or TplNeighborUpos or TplUposBigram => FeatureKind.Pos,
        _ => FeatureKind.Structure,
    };

    /// <summary>
    ///     Gets the hash of a token's last one, two or three code units.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="count">The number of trailing code units, 1 to 3.</param>
    /// <returns>The suffix hash.</returns>
    private static uint SuffixHash(in ContextToken token, uint count)
    {
        if (count == 1)
        {
            return token.Suffix1Hash;
        }

        return count == 2 ? token.Suffix2Hash : token.Suffix3Hash;
    }

    /// <summary>
    ///     Gets the token at an offset from the target, if it is inside the sentence.
    /// </summary>
    /// <param name="sentence">The sentence.</param>
    /// <param name="target">The target index.</param>
    /// <param name="offset">The offset, small and either sign.</param>
    /// <param name="token">The token when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the position holds a token.</returns>
    private static bool TryGet(ReadOnlySpan<ContextToken> sentence, int target, int offset, out ContextToken token)
    {
        var index = target + offset;
        if ((uint)index < (uint)sentence.Length)
        {
            token = sentence[index];
            return true;
        }

        token = default;
        return false;
    }

    /// <summary>
    ///     Gets the lower-case form hash of the word at an offset, or a sentence marker beyond the edge.
    /// </summary>
    /// <param name="sentence">The sentence.</param>
    /// <param name="target">The target index.</param>
    /// <param name="offset">The offset.</param>
    /// <returns>The word hash, or the start or end marker hash outside the sentence.</returns>
    private static uint WordHash(ReadOnlySpan<ContextToken> sentence, int target, int offset)
    {
        if (TryGet(sentence, target, offset, out var token))
        {
            return token.LowerHash;
        }

        return offset < 0 ? StartMarker : EndMarker;
    }

    /// <summary>
    ///     Gets the closed class of the token at an offset.
    /// </summary>
    /// <param name="sentence">The sentence.</param>
    /// <param name="target">The target index.</param>
    /// <param name="offset">The offset.</param>
    /// <returns>The class code, or 255 outside the sentence.</returns>
    private static uint ClassAt(ReadOnlySpan<ContextToken> sentence, int target, int offset) =>
        TryGet(sentence, target, offset, out var token) ? token.Class : HeteronymContext.ClassOutside;

    /// <summary>
    ///     Gets the tag code of the token at an offset.
    /// </summary>
    /// <param name="sentence">The sentence.</param>
    /// <param name="target">The target index.</param>
    /// <param name="offset">The offset.</param>
    /// <returns>The tag code, or 0 outside the sentence or when untagged.</returns>
    private static uint UposAt(ReadOnlySpan<ContextToken> sentence, int target, int offset) =>
        TryGet(sentence, target, offset, out var token) ? token.Upos : 0u;

    /// <summary>
    ///     Finds how far to the left, within three tokens, the nearest token of a class is.
    /// </summary>
    /// <param name="sentence">The sentence.</param>
    /// <param name="target">The target index.</param>
    /// <param name="wanted">The class code to look for.</param>
    /// <returns>1 to 3 for the distance, or 0 when there is none inside the sentence window.</returns>
    private static uint DistanceToClass(ReadOnlySpan<ContextToken> sentence, int target, byte wanted)
    {
        for (var distance = 1; distance <= DistanceRadius; distance++)
        {
            if (!TryGet(sentence, target, -distance, out var token))
            {
                return 0;
            }

            if (token.Class == wanted)
            {
                return (uint)distance;
            }
        }

        return 0;
    }

    /// <summary>
    ///     Describes the punctuation next to the target on one side.
    /// </summary>
    /// <param name="sentence">The sentence.</param>
    /// <param name="target">The target index.</param>
    /// <param name="offset">-1 for the left neighbor, 1 for the right.</param>
    /// <returns>1 at the sentence edge, 2 plus the hash of the mark for punctuation, otherwise 0.</returns>
    private static uint PunctuationFeature(ReadOnlySpan<ContextToken> sentence, int target, int offset)
    {
        if (!TryGet(sentence, target, offset, out var neighbor))
        {
            return 1;
        }

        return neighbor.Class == HeteronymContext.ClassPunct ? unchecked(2u + neighbor.SurfaceHash) : 0u;
    }

    /// <summary>
    ///     Appends feature keys to the caller-supplied buffer and reports each to the observer.
    /// </summary>
    /// <typeparam name="TObserver">The observer type.</typeparam>
    /// <remarks>
    ///     A <see langword="ref"/> struct so it can hold the span without allocating; it checks every append
    ///     against the buffer length, so a buffer that is too small is reported, never overrun.
    /// </remarks>
    private ref struct FeatureWriter<TObserver>
        where TObserver : IFeatureObserver
    {
        /// <summary>The feature buffer.</summary>
        private readonly Span<uint> _features;

        /// <summary>The observer; a struct observer keeps its state behind a reference, so the copy the writer holds is as good as the original.</summary>
        private readonly TObserver _observer;

        /// <summary>
        ///     Initializes a new instance.
        /// </summary>
        /// <param name="features">The feature buffer.</param>
        /// <param name="observer">The observer.</param>
        internal FeatureWriter(Span<uint> features, TObserver observer)
        {
            _features = features;
            _observer = observer;
            Count = 0;
        }

        /// <summary>Gets the number of keys written.</summary>
        internal int Count { get; private set; }

        /// <summary>
        ///     Appends a feature of the sentence.
        /// </summary>
        /// <param name="template">The template number.</param>
        /// <param name="first">The first argument.</param>
        /// <param name="second">The second argument.</param>
        internal void Add(uint template, uint first, uint second)
        {
            var key = FeatureHashing.Feature(template, first, second);
            Append(key);
            _observer.Observe(key, template, first, second);
        }

        /// <summary>
        ///     Appends the feature of one concept.
        /// </summary>
        /// <param name="catalog">The catalog.</param>
        /// <param name="index">The concept index.</param>
        internal void AddConcept(ConceptCatalog catalog, int index)
        {
            var key = catalog.FeatureKey(index);
            Append(key);
            _observer.Observe(key, ConceptTemplate, (uint)index, 0);
        }

        /// <summary>
        ///     Appends one key to the buffer.
        /// </summary>
        /// <param name="key">The feature key.</param>
        /// <exception cref="InvalidOperationException">The buffer is full.</exception>
        private void Append(uint key)
        {
            if (Count >= _features.Length)
            {
                throw new InvalidOperationException("The feature buffer is too small.");
            }

            _features[Count++] = key;
        }
    }
}
