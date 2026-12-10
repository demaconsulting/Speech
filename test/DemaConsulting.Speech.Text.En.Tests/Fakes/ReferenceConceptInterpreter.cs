using System.Globalization;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.Fakes;

/// <summary>
///     A deliberately naive, independent interpreter of the concept rule language, used as the oracle the compiled
///     <see cref="ConceptCatalog"/> evaluator is compared with.
/// </summary>
/// <remarks>
///     It re-reads the rule text for every question and tests tokens one by one with hash sets, exactly the way the first
///     (spike) implementation did, and shares no code with the compiled evaluator, so agreement on thousands of
///     random sentences is evidence that the precomputed masks mean what the rule text says. It assumes the rule text is
///     valid (the catalog's strict parser is tested separately). Not thread-safe.
/// </remarks>
internal sealed class ReferenceConceptInterpreter
{
    /// <summary>The closed class names in code order.</summary>
    private static readonly string[] ClassNames = ["none", "punct", "num", "det", "pron", "modal", "aux", "to", "neg", "prep", "conj"];

    /// <summary>The shape names for the shape codes 1 to 7.</summary>
    private static readonly string[] ShapeNames = ["nonword", "digits", "lower", "capital", "allcaps", "initcap", "mixed"];

    /// <summary>The hashes of the words of each list.</summary>
    private readonly Dictionary<string, HashSet<uint>> _lists = new(StringComparer.Ordinal);

    /// <summary>
    ///     Initializes the interpreter with the lists table.
    /// </summary>
    /// <param name="listsTable">The text of <c>lists.tsv</c>, header included.</param>
    public ReferenceConceptInterpreter(string listsTable)
    {
        foreach (var line in listsTable.Split('\n').Skip(1).Where(static l => l.Length > 0))
        {
            var cells = line.Split('\t');
            _lists[cells[0]] = [.. cells[1].Split(' ').Select(static w => FeatureHashing.Fnv1aFolded(w))];
        }
    }

    /// <summary>
    ///     Tells whether a rule holds for a target.
    /// </summary>
    /// <param name="rule">The rule text.</param>
    /// <param name="sentence">The sentence tokens.</param>
    /// <param name="target">The target index.</param>
    /// <returns>True when any alternative has every atom holding.</returns>
    public bool Holds(string rule, ContextToken[] sentence, int target) =>
        rule.Split(" || ").Any(alternative => alternative.Split(" & ").All(atom => AtomHolds(atom, sentence, target)));

    /// <summary>
    ///     Tells whether one atom, with its optional negation, holds.
    /// </summary>
    /// <param name="atom">The atom text.</param>
    /// <param name="sentence">The sentence tokens.</param>
    /// <param name="target">The target index.</param>
    /// <returns>Whether the atom holds.</returns>
    private bool AtomHolds(string atom, ContextToken[] sentence, int target)
    {
        var negate = atom.StartsWith('!');
        var text = negate ? atom[1..] : atom;
        return RawHolds(text, sentence, target) != negate;
    }

    /// <summary>
    ///     Tells whether an atom without negation holds.
    /// </summary>
    /// <param name="text">The atom text.</param>
    /// <param name="sentence">The sentence tokens.</param>
    /// <param name="target">The target index.</param>
    /// <returns>Whether the atom holds.</returns>
    private bool RawHolds(string text, ContextToken[] sentence, int target)
    {
        var token = sentence[target];
        if (text == "first")
        {
            return sentence.Take(target).All(static t => !t.IsWord);
        }

        if (text == "last")
        {
            return sentence.Skip(target + 1).All(static t => !t.IsWord);
        }

        if (text.StartsWith("target.conf", StringComparison.Ordinal))
        {
            var number = int.Parse(text[13..], CultureInfo.InvariantCulture);
            return text[11] == '>' ? token.ConfidenceBucket >= number : token.ConfidenceBucket <= number;
        }

        var equals = text.IndexOf('=', StringComparison.Ordinal);
        var left = text[..equals];
        var values = text[(equals + 1)..].Split('|');
        if (left.StartsWith("target.", StringComparison.Ordinal))
        {
            return left[7..] switch
            {
                "tag" => values.Any(v => HeteronymContext.UposCode(v) == token.Upos),
                "shape" => values.Any(v => Array.IndexOf(ShapeNames, v) + 1 == token.Shape),
                _ => values.Any(v => SuffixMatches(token, v)),
            };
        }

        var open = left.IndexOf('[', StringComparison.Ordinal);
        var range = left[(open + 1)..^1];
        var dots = range.IndexOf("..", StringComparison.Ordinal);
        var low = int.Parse(dots < 0 ? range : range[..dots], CultureInfo.InvariantCulture);
        var high = dots < 0 ? low : int.Parse(range[(dots + 2)..], CultureInfo.InvariantCulture);
        var kind = left[..open];
        var wordHashes = kind == "word" ? ExpandWords(values) : [];
        for (var offset = low; offset <= high; offset++)
        {
            var index = target + offset;
            if (offset == 0)
            {
                continue;
            }

            var inside = index >= 0 && index < sentence.Length;
            var neighbor = inside ? sentence[index] : default;
            var matches = kind switch
            {
                "tag" => values.Any(v => (v == "OUT" ? 0 : HeteronymContext.UposCode(v)) == (inside ? neighbor.Upos : 0)),
                "class" => values.Any(v => (v == "out" ? HeteronymContext.ClassOutside : (byte)Array.IndexOf(ClassNames, v)) == (inside ? neighbor.Class : HeteronymContext.ClassOutside)),
                "word" => inside && neighbor.IsWord && wordHashes.Contains(neighbor.LowerHash),
                _ => inside && neighbor.Class == HeteronymContext.ClassPunct && values.Any(v => FeatureHashing.Fnv1a(v) == neighbor.SurfaceHash),
            };
            if (matches)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether the target ends in a suffix.
    /// </summary>
    /// <param name="token">The target token.</param>
    /// <param name="suffix">The suffix, one to three letters.</param>
    /// <returns>Whether the hash of the token's last letters equals the hash of the suffix.</returns>
    private static bool SuffixMatches(ContextToken token, string suffix)
    {
        var expected = FeatureHashing.Fnv1aFolded(suffix);
        var actual = suffix.Length switch
        {
            1 => token.Suffix1Hash,
            2 => token.Suffix2Hash,
            _ => token.Suffix3Hash,
        };
        return actual != 0 && actual == expected;
    }

    /// <summary>
    ///     Expands the values of a word atom (literal words and <c>@list</c> references) into hashes.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <returns>The hashes of every word.</returns>
    private HashSet<uint> ExpandWords(string[] values)
    {
        var hashes = new HashSet<uint>();
        foreach (var value in values)
        {
            if (value.StartsWith('@'))
            {
                hashes.UnionWith(_lists[value[1..]]);
            }
            else
            {
                hashes.Add(FeatureHashing.Fnv1aFolded(value));
            }
        }

        return hashes;
    }
}
