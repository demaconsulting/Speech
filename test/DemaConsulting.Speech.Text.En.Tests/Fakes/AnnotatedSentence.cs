using System.Globalization;
using System.Text;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.Fakes;

/// <summary>
///     Builds described sentences from the annotated notation of the concept example file, so a test states a context in a
///     line of text instead of constructing tokens by hand.
/// </summary>
/// <remarks>
///     The notation is space-separated tokens <c>text/TAG</c> (the tag is the text after the last slash; <c>-</c> is
///     untagged), each optionally followed by <c>?c0</c> to <c>?c3</c> for the tag confidence bucket (3 when omitted); the
///     target token is wrapped in brackets: <c>They/PRON will/AUX [lead/VERB?c2] us/PRON ./PUNCT</c>. Stateless and
///     thread-safe.
/// </remarks>
internal static class AnnotatedSentence
{
    /// <summary>The tag confidence that falls in each bucket 0 to 3.</summary>
    private static readonly double[] BucketConfidence = [0.5, 0.75, 0.95, 0.995];

    /// <summary>
    ///     Parses an annotated sentence.
    /// </summary>
    /// <param name="annotated">The annotated text.</param>
    /// <returns>The described tokens and the index of the bracketed target.</returns>
    /// <exception cref="FormatException">The text has no target, several targets or a malformed token.</exception>
    public static (ContextToken[] Tokens, int Target) Parse(string annotated)
    {
        var items = annotated.Split(' ');
        var text = new StringBuilder();
        var parts = new List<(int Start, string Word, string? Tag, double Confidence)>();
        var target = -1;
        foreach (var raw in items)
        {
            var item = raw;
            if (item.StartsWith('[') && item.EndsWith(']'))
            {
                if (target >= 0)
                {
                    throw new FormatException($"More than one target in '{annotated}'.");
                }

                target = parts.Count;
                item = item[1..^1];
            }

            var bucket = 3;
            var question = item.LastIndexOf("?c", StringComparison.Ordinal);
            if (question >= 0)
            {
                bucket = int.Parse(item[(question + 2)..], CultureInfo.InvariantCulture);
                item = item[..question];
            }

            var slash = item.LastIndexOf('/');
            if (slash <= 0 || slash == item.Length - 1)
            {
                throw new FormatException($"Token '{raw}' in '{annotated}' is not text/TAG.");
            }

            var tag = item[(slash + 1)..];
            parts.Add((text.Length, item[..slash], tag == "-" ? null : tag, BucketConfidence[bucket]));
            text.Append(item[..slash]).Append(' ');
        }

        if (target < 0)
        {
            throw new FormatException($"No [target] in '{annotated}'.");
        }

        var built = text.ToString();
        return ([.. parts.Select(p => HeteronymContext.Create(built, p.Start, p.Word.Length, p.Tag, p.Confidence))], target);
    }
}
