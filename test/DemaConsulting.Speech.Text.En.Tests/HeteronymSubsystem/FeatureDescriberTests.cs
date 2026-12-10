using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.HeteronymSubsystem;

/// <summary>
///     Unit tests for <see cref="FeatureDescriber"/>: the names of the features of the heteronym feature set, with and
///     without the analyzed text.
/// </summary>
public sealed class FeatureDescriberTests
{
    /// <summary>The sentence of the tests, as space-separated tokens (the text and the tokens' spans agree).</summary>
    private const string Sentence = "Call 12 times , Dr. Record ! They ’ll record .";

    /// <summary>Proves every template of the feature set has a name that is specific to it: no template falls through to the generic name, and the names of different templates differ.</summary>
    [Fact]
    public void FeatureDescriber_Describe_EveryTemplate_HasASpecificName()
    {
        // Arrange: record the identity of every feature of a real target and name each, with and without the text
        var (context, target) = Describe(Sentence, "record");
        var catalog = ConceptCatalog.Embedded;
        var identities = new List<(uint Key, uint Template, uint First, uint Second)>();
        HeteronymFeatureExtractor.Extract(context, target, catalog, new uint[HeteronymFeatureExtractor.MaxFeatures], new Recorder(identities), out _, out _);

        // Act
        var named = identities.Select(i => FeatureDescriber.Describe(i.Template, i.First, i.Second, context, target, Sentence, catalog)).ToArray();
        var plain = identities.Select(i => FeatureDescriber.Describe(i.Template, i.First, i.Second, context, target, null, catalog)).ToArray();

        // Assert: the generic fallback name is never used, and every name is unique inside the one target
        Assert.DoesNotContain(named, name => name.StartsWith("feature ", StringComparison.Ordinal));
        Assert.DoesNotContain(plain, name => name.StartsWith("feature ", StringComparison.Ordinal));
        Assert.Equal(named.Length, named.Distinct().Count());
        Assert.Equal(plain.Length, plain.Distinct().Count());
        Assert.Equal(identities.Count, named.Length);
    }

    /// <summary>Proves the names of the lexical templates show the normalized words, the sentence markers and the number form, and that the punctuation templates show the mark.</summary>
    [Fact]
    public void FeatureDescriber_Describe_WordsMarkersNumbersAndPunctuation_AreShown()
    {
        // Arrange: "Record" follows a comma and a title, "12" is a number two words before "times"
        var catalog = ConceptCatalog.Embedded;
        var (context, target) = Describe(Sentence, "Record");
        var (numberContext, numberTarget) = Describe(Sentence, "times");
        var (firstContext, firstTarget) = Describe(Sentence, "Call");
        var (lastContext, _) = Describe("Go and record .", "record");

        // Act / Assert: a capitalized word is shown in its normalized, lower-case form
        Assert.Equal("target=record", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplTarget, 0, 0, context, target, Sentence, catalog));
        Assert.Equal("word[-1]=dr.", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplWord, 7, 0, context, target, Sentence, catalog));
        Assert.Equal("target shape=initial capital", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplTargetShape, 6, 0, context, target, Sentence, catalog));
        Assert.Equal("shape[+1]=symbol", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplNeighborShape, 9, 1, context, target, Sentence, catalog));

        // A number is its normalized form, whatever the text; a marker stands beyond the sentence
        Assert.Equal("word[-1]=<num>", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplWord, 7, 0, numberContext, numberTarget, null, catalog));
        Assert.Equal("word[-1]=<S>", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplWord, 7, 0, firstContext, firstTarget, null, catalog));
        Assert.Equal("word[+1]=</S>", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplWord, 9, 0, lastContext, lastContext.Length - 1, null, catalog));

        // Punctuation: the sentence edge, none, and the mark itself with the text
        Assert.Equal("punct[-1]=sentence edge", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplPunctPrev, 1, 0, firstContext, firstTarget, Sentence, catalog));
        Assert.Equal("punct[+1]=none", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplPunctNext, 0, 0, firstContext, firstTarget, Sentence, catalog));
        var bang = context[target + 1];
        var bangFeature = unchecked(2u + bang.SurfaceHash);
        Assert.Equal("punct[+1]=!", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplPunctNext, bangFeature, 0, context, target, Sentence, catalog));
        Assert.Equal("punct[+1]", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplPunctNext, bangFeature, 0, context, target, null, catalog));
    }

    /// <summary>Proves the tag, tag-pair, class, distance and position templates are named from their codes.</summary>
    [Fact]
    public void FeatureDescriber_Describe_CodesAndPositions_AreNamed()
    {
        // Arrange
        var catalog = ConceptCatalog.Embedded;
        var (context, target) = Describe(Sentence, "record");

        // Act / Assert
        Assert.Equal("target tag VERB (conf 3)", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplTargetUpos, 16, 3, context, target, null, catalog));
        Assert.Equal("target tag NOUN", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplTargetUposOnly, 8, 0, context, target, null, catalog));
        Assert.Equal("tag[-2]=DET", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplNeighborUpos, 6, 6, context, target, null, catalog));
        Assert.Equal("tag[-1,0]=DET NOUN", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplUposBigram, 6 | 0x100u, 8, context, target, null, catalog));
        Assert.Equal("tag[+1,+2]=ADV none", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplUposBigram, 3 | 0x500u, 0, context, target, null, catalog));
        Assert.Equal("class[-1,+1]=det,punct", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplClassPairLR, HeteronymContext.ClassDet, HeteronymContext.ClassPunct, context, target, null, catalog));
        Assert.Equal("class[+2]=outside", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplClass, 10, 255, context, target, null, catalog));
        Assert.Equal("determiner 2 before", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplDetDist, 2, 0, context, target, null, catalog));
        Assert.Equal("no modal within 3 before", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplModalDist, 0, 0, context, target, null, catalog));
        Assert.Equal("sentence-initial", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplInitial, 1, 0, context, target, null, catalog));
        Assert.Equal("not sentence-initial", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplInitial, 0, 0, context, target, null, catalog));
        Assert.Equal("last word", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplLastWord, 1, 0, context, target, null, catalog));
        Assert.Equal("per-word bias", FeatureDescriber.Describe(HeteronymFeatureExtractor.TplBias, 0, 0, context, target, null, catalog));
        Assert.Equal(catalog.Concepts[3].Name, FeatureDescriber.Describe(ConceptCatalog.FeatureTemplate, 3, 0, context, target, null, catalog));
        Assert.Equal("feature 999(1,2)", FeatureDescriber.Describe(999, 1, 2, context, target, null, catalog));
        Assert.Equal("none", FeatureDescriber.TagName(0));
        Assert.Equal("none", FeatureDescriber.TagName(99));
    }

    /// <summary>
    ///     Describes a space-separated sentence with the tags left unset and finds the first token with a text.
    /// </summary>
    /// <param name="sentence">The sentence; its tokens are separated by single spaces.</param>
    /// <param name="word">The target token.</param>
    /// <returns>The context and the target index.</returns>
    private static (ContextToken[] Context, int Target) Describe(string sentence, string word)
    {
        var parts = sentence.Split(' ');
        var offset = 0;
        var context = new ContextToken[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            context[i] = HeteronymContext.Create(sentence, offset, parts[i].Length, null, 0);
            offset += parts[i].Length + 1;
        }

        var target = Array.IndexOf(parts, word);
        Assert.True(target >= 0);
        return (context, target);
    }

    /// <summary>
    ///     Records the identity of every feature the extractor writes.
    /// </summary>
    /// <param name="Seen">The list that receives the identities.</param>
    private readonly record struct Recorder(List<(uint Key, uint Template, uint First, uint Second)> Seen) : IFeatureObserver
    {
        /// <inheritdoc/>
        public void Observe(uint key, uint template, uint first, uint second) => Seen.Add((key, template, first, second));
    }
}
