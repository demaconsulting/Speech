using System.Globalization;

namespace DemaConsulting.Speech.Text.En.HeteronymSubsystem;

/// <summary>
///     Gives a human-readable name to a feature of the heteronym feature set, from the identity the extractor reports
///     (template number and two arguments) and the tokens of the sentence.
/// </summary>
/// <remarks>
///     <para>
///     A feature is a hash, so its name has to be rebuilt: the template says what kind of evidence it is, its arguments
///     say which offsets and codes, and the tokens (with the analyzed text, when the caller has it) say which words.
///     Without the text a word feature keeps its template and offset (<c>word[-1]</c>) and a word it cannot show is named
///     by position only; a text that does not belong to the tokens (the form's hash differs) is treated as absent, so a
///     name is never wrong, only less specific. A word is shown in its normalized form, which is the form the model
///     learned: ASCII letters lower case, curly apostrophes plain, a number as <c>&lt;num&gt;</c>.
///     </para>
///     <para>
///     The names are part of the explanation contract only as far as the tests pin them; the identity of a feature is its
///     key. The type is static and thread-safe.
///     </para>
/// </remarks>
internal static class FeatureDescriber
{
    /// <summary>The hash of the normalized form of a number.</summary>
    private static readonly uint NumberHash = FeatureHashing.Fnv1a("<num>");

    /// <summary>The names of the Universal Dependencies tag codes 0 to 17.</summary>
    private static readonly string[] TagNames =
    [
        "none", "ADJ", "ADP", "ADV", "AUX", "CCONJ", "DET", "INTJ", "NOUN", "NUM", "PART", "PRON", "PROPN", "PUNCT", "SCONJ", "SYM", "VERB", "X",
    ];

    /// <summary>
    ///     Names one feature.
    /// </summary>
    /// <param name="template">The template number the extractor reported.</param>
    /// <param name="first">The first template argument.</param>
    /// <param name="second">The second template argument.</param>
    /// <param name="sentence">The tokens of the sentence the feature was extracted from.</param>
    /// <param name="target">The index of the target token.</param>
    /// <param name="text">The analyzed text the tokens index, or <see langword="null"/> when the caller has none.</param>
    /// <param name="catalog">The concept catalog, for the name of a concept feature. Must not be null.</param>
    /// <returns>The name.</returns>
    internal static string Describe(
        uint template,
        uint first,
        uint second,
        ReadOnlySpan<ContextToken> sentence,
        int target,
        string? text,
        ConceptCatalog catalog)
    {
        var offset = (int)first - HeteronymFeatureExtractor.OffsetBase;
        switch (template)
        {
            case HeteronymFeatureExtractor.TplBias:
                return "per-word bias";
            case HeteronymFeatureExtractor.ConceptTemplate:
                return (int)first < catalog.Count ? catalog.Concepts[(int)first].Name : $"concept #{first}";
            case HeteronymFeatureExtractor.TplTarget:
                return Value("target", Form(sentence, target, 0, text));
            case HeteronymFeatureExtractor.TplTargetSuffix:
                return Value($"target suffix-{first}", Suffix(Form(sentence, target, 0, text), (int)first));
            case HeteronymFeatureExtractor.TplTargetShape:
                return $"target shape={ShapeName(first)}";
            case HeteronymFeatureExtractor.TplWord:
                return Value($"word[{Offset(offset)}]", Form(sentence, target, offset, text));
            case HeteronymFeatureExtractor.TplPrevBigram:
                return Value("bigram[-2,-1]", Join(" ", Form(sentence, target, -2, text), Form(sentence, target, -1, text)));
            case HeteronymFeatureExtractor.TplNextBigram:
                return Value("bigram[+1,+2]", Join(" ", Form(sentence, target, 1, text), Form(sentence, target, 2, text)));
            case HeteronymFeatureExtractor.TplSurround:
                return Value("surround[-1,+1]", Join(" _ ", Form(sentence, target, -1, text), Form(sentence, target, 1, text)));
            case HeteronymFeatureExtractor.TplPrevWordTarget:
                return Value("word[-1]+target", Join(" ", Form(sentence, target, -1, text), Form(sentence, target, 0, text)));
            case HeteronymFeatureExtractor.TplNeighborShape:
                return $"shape[{Offset(offset)}]={ShapeName(second)}";
            case HeteronymFeatureExtractor.TplNeighborSuffix2:
                return Value($"suffix2[{Offset(offset)}]", Suffix(Form(sentence, target, offset, text), 2));
            case HeteronymFeatureExtractor.TplNeighborSuffix3:
                return Value($"suffix3[{Offset(offset)}]", Suffix(Form(sentence, target, offset, text), 3));
            case HeteronymFeatureExtractor.TplBag:
                return BagName(first, sentence, target, text);
            case HeteronymFeatureExtractor.TplClass:
                return $"class[{Offset(offset)}]={ClassName(second)}";
            case HeteronymFeatureExtractor.TplClassPairLR:
                return $"class[-1,+1]={ClassName(first)},{ClassName(second)}";
            case HeteronymFeatureExtractor.TplClassPairLL:
                return $"class[-2,-1]={ClassName(first)},{ClassName(second)}";
            case HeteronymFeatureExtractor.TplClassPairRR:
                return $"class[+1,+2]={ClassName(first)},{ClassName(second)}";
            case HeteronymFeatureExtractor.TplFuncWord:
                return Value($"function word[{Offset(offset)}]", Form(sentence, target, offset, text));
            case HeteronymFeatureExtractor.TplDetDist:
                return Distance("determiner", first);
            case HeteronymFeatureExtractor.TplModalDist:
                return Distance("modal", first);
            case HeteronymFeatureExtractor.TplToDist:
                return Distance("to", first);
            case HeteronymFeatureExtractor.TplAuxDist:
                return Distance("auxiliary", first);
            case HeteronymFeatureExtractor.TplNegDist:
                return Distance("negation", first);
            case HeteronymFeatureExtractor.TplInitial:
                return first == 1 ? "sentence-initial" : "not sentence-initial";
            case HeteronymFeatureExtractor.TplPosIdx:
                return $"words before={first.ToString(CultureInfo.InvariantCulture)}";
            case HeteronymFeatureExtractor.TplLastWord:
                return first == 1 ? "last word" : "words follow";
            case HeteronymFeatureExtractor.TplPunctPrev:
                return Punctuation("punct[-1]", first, sentence, target, -1, text);
            case HeteronymFeatureExtractor.TplPunctNext:
                return Punctuation("punct[+1]", first, sentence, target, 1, text);
            case HeteronymFeatureExtractor.TplTargetUpos:
                return $"target tag {TagName(first)} (conf {second.ToString(CultureInfo.InvariantCulture)})";
            case HeteronymFeatureExtractor.TplTargetUposOnly:
                return $"target tag {TagName(first)}";
            case HeteronymFeatureExtractor.TplNeighborUpos:
                return $"tag[{Offset(offset)}]={TagName(second)}";
            case HeteronymFeatureExtractor.TplUposBigram:
                return UposBigramName(first, second);
            default:
                return $"feature {template.ToString(CultureInfo.InvariantCulture)}({first.ToString(CultureInfo.InvariantCulture)},{second.ToString(CultureInfo.InvariantCulture)})";
        }
    }

    /// <summary>
    ///     Gets the name of a Universal Dependencies tag code.
    /// </summary>
    /// <param name="code">The tag code (the low byte is used).</param>
    /// <returns>The tag name, or <c>none</c> for 0 and for an unknown code.</returns>
    internal static string TagName(uint code) => code < TagNames.Length ? TagNames[code] : TagNames[0];

    /// <summary>
    ///     Formats a signed offset with an explicit plus sign.
    /// </summary>
    /// <param name="offset">The offset.</param>
    /// <returns>For example <c>-1</c> or <c>+2</c>.</returns>
    private static string Offset(int offset) =>
        offset > 0 ? "+" + offset.ToString(CultureInfo.InvariantCulture) : offset.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    ///     Builds <c>label=value</c>, or just the label when the value is unknown.
    /// </summary>
    /// <param name="label">The label.</param>
    /// <param name="value">The value, or null.</param>
    /// <returns>The name.</returns>
    private static string Value(string label, string? value) => value is null ? label : $"{label}={value}";

    /// <summary>
    ///     Joins two parts, or gives null when either is unknown.
    /// </summary>
    /// <param name="separator">The separator.</param>
    /// <param name="left">The left part, or null.</param>
    /// <param name="right">The right part, or null.</param>
    /// <returns>The joined text, or null.</returns>
    private static string? Join(string separator, string? left, string? right) => left is null || right is null ? null : left + separator + right;

    /// <summary>
    ///     Takes the last code units of a form.
    /// </summary>
    /// <param name="form">The form, or null.</param>
    /// <param name="count">The number of code units.</param>
    /// <returns>The suffix, or null when the form is unknown or shorter.</returns>
    private static string? Suffix(string? form, int count) => form is not null && form.Length >= count ? form[^count..] : null;

    /// <summary>
    ///     Names a closed-class distance feature.
    /// </summary>
    /// <param name="label">The class label.</param>
    /// <param name="distance">The distance, or 0 for none within the radius.</param>
    /// <returns>The name.</returns>
    private static string Distance(string label, uint distance) =>
        distance == 0
            ? $"no {label} within {HeteronymFeatureExtractor.DistanceRadius.ToString(CultureInfo.InvariantCulture)} before"
            : $"{label} {distance.ToString(CultureInfo.InvariantCulture)} before";

    /// <summary>
    ///     Gets the name of a shape code.
    /// </summary>
    /// <param name="shape">The shape code.</param>
    /// <returns>The name.</returns>
    private static string ShapeName(uint shape) => shape switch
    {
        1 => "symbol",
        2 => "digits",
        3 => "lower",
        4 => "single capital",
        5 => "all caps",
        6 => "initial capital",
        7 => "mixed",
        _ => "outside",
    };

    /// <summary>
    ///     Gets the name of a closed-class code.
    /// </summary>
    /// <param name="code">The class code.</param>
    /// <returns>The name.</returns>
    private static string ClassName(uint code) => code switch
    {
        HeteronymContext.ClassNone => "word",
        HeteronymContext.ClassPunct => "punct",
        HeteronymContext.ClassNum => "num",
        HeteronymContext.ClassDet => "det",
        HeteronymContext.ClassPron => "pron",
        HeteronymContext.ClassModal => "modal",
        HeteronymContext.ClassAux => "aux",
        HeteronymContext.ClassTo => "to",
        HeteronymContext.ClassNeg => "neg",
        HeteronymContext.ClassPrep => "prep",
        HeteronymContext.ClassConj => "conj",
        _ => "outside",
    };

    /// <summary>
    ///     Names a tag-pair feature.
    /// </summary>
    /// <param name="first">The first argument: the left tag plus the pair id in the second byte.</param>
    /// <param name="second">The second argument: the right tag.</param>
    /// <returns>The name, for example <c>tag[-1,0]=DET NOUN</c>.</returns>
    private static string UposBigramName(uint first, uint second)
    {
        var pair = (first >> 8) switch
        {
            1 => "-1,0",
            2 => "0,+1",
            3 => "-1,+1",
            4 => "-2,-1",
            5 => "+1,+2",
            _ => "?",
        };
        return $"tag[{pair}]={TagName(first & 0xFF)} {TagName(second)}";
    }

    /// <summary>
    ///     Names a punctuation feature.
    /// </summary>
    /// <param name="label">The label.</param>
    /// <param name="value">The feature value: 1 at the sentence edge, 0 for none, 2 plus the hash of the mark.</param>
    /// <param name="sentence">The tokens.</param>
    /// <param name="target">The target index.</param>
    /// <param name="offset">The neighbor's offset, -1 or 1.</param>
    /// <param name="text">The analyzed text, or null.</param>
    /// <returns>The name.</returns>
    private static string Punctuation(string label, uint value, ReadOnlySpan<ContextToken> sentence, int target, int offset, string? text)
    {
        if (value == 1)
        {
            return $"{label}=sentence edge";
        }

        if (value == 0)
        {
            return $"{label}=none";
        }

        // The mark is the exact text of the neighbor, when the caller has the text and it matches the feature's hash
        var index = target + offset;
        if (text is not null && (uint)index < (uint)sentence.Length && Fits(sentence[index], text)
            && unchecked(2u + sentence[index].SurfaceHash) == value)
        {
            return $"{label}={text.Substring(sentence[index].Start, sentence[index].Length)}";
        }

        return label;
    }

    /// <summary>
    ///     Names a bag-of-words feature by finding the word in the window.
    /// </summary>
    /// <param name="hash">The hash of the word's normalized form.</param>
    /// <param name="sentence">The tokens.</param>
    /// <param name="target">The target index.</param>
    /// <param name="text">The analyzed text, or null.</param>
    /// <returns>The name; with the hash when the text does not give the word.</returns>
    private static string BagName(uint hash, ReadOnlySpan<ContextToken> sentence, int target, string? text)
    {
        for (var offset = -HeteronymFeatureExtractor.BagRadius; offset <= HeteronymFeatureExtractor.BagRadius; offset++)
        {
            var index = target + offset;
            if (offset != 0 && (uint)index < (uint)sentence.Length && sentence[index].LowerHash == hash)
            {
                var form = Form(sentence, target, offset, text);
                if (form is not null)
                {
                    return $"bag: {form}";
                }
            }
        }

        return $"bag word {hash.ToString("x8", CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    ///     Gets the normalized form of the word at an offset from the target.
    /// </summary>
    /// <param name="sentence">The tokens.</param>
    /// <param name="target">The target index.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="text">The analyzed text, or null.</param>
    /// <returns>
    ///     The normalized form (<c>&lt;S&gt;</c> or <c>&lt;/S&gt;</c> beyond the sentence, <c>&lt;num&gt;</c> for a number); null
    ///     when there is no text or it does not belong to the token.
    /// </returns>
    private static string? Form(ReadOnlySpan<ContextToken> sentence, int target, int offset, string? text)
    {
        var index = target + offset;
        if ((uint)index >= (uint)sentence.Length)
        {
            return offset < 0 ? "<S>" : "</S>";
        }

        var token = sentence[index];
        if (token.LowerHash == NumberHash)
        {
            return "<num>";
        }

        if (text is null || !Fits(token, text))
        {
            return null;
        }

        // Normalize like the context construction does, and trust the text only when it reproduces the token's hash
        var form = string.Create(token.Length, (text, token.Start), static (span, state) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                var unit = state.text[state.Start + i];
                span[i] = unit is '\u2018' or '\u2019' ? '\'' : FeatureHashing.FoldAscii(unit);
            }
        });
        return FeatureHashing.Fnv1a(form) == token.LowerHash ? form : null;
    }

    /// <summary>
    ///     Tells whether a token's span lies inside the text.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when the span is inside the text.</returns>
    private static bool Fits(in ContextToken token, string text) =>
        token.Start >= 0 && token.Length > 0 && token.Start <= text.Length && token.Length <= text.Length - token.Start;
}
