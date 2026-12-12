namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     Classifies the grammatical role of each clitic token (<c>'s</c>, <c>n't</c>, <c>'ll</c> ...) from the words around it, for
///     the detailed analysis only.
/// </summary>
/// <remarks>
///     <para>
///     The catalog of ideas has no idea for clitics (it only says contractions stay as written), but
///     <see cref="CliticKind"/> is part of the public analysis, so the lexical classification of the old normalizer lives on
///     here as a small unit of its own. It never changes the spoken text and is lexical only: a clitic is recognized by
///     its spelling, and an <c>'s</c> or <c>'d</c> is decided by the host word before it and the word after it, never by a
///     part-of-speech tag. A token that a user directive handles is not classified (the directive wins over every rule).
///     </para>
///     <para>
///     The word sets are small and closed on purpose; a miss falls back to the possessive (<c>'s</c>) or <c>would</c>
///     (<c>'d</c>). Stateless and thread-safe.
///     </para>
/// </remarks>
internal static class CliticClassifier
{
    /// <summary>The words after which an <c>'s</c> is a contraction rather than a possessive.</summary>
    private static readonly HashSet<string> ContractionHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "it", "he", "she", "that", "there", "here", "what", "who", "where", "when", "how", "why", "which",
        "everyone", "everybody", "someone", "somebody", "anyone", "anybody", "nobody", "everything",
        "something", "anything", "nothing",
    };

    /// <summary>The words that make a following <c>'s</c> mean <c>has</c>.</summary>
    private static readonly HashSet<string> HasFollowers = new(StringComparer.OrdinalIgnoreCase)
    {
        "been", "got", "gotten", "had", "done", "gone", "seen", "made", "taken", "come", "become",
    };

    /// <summary>The words that, after a noun or name, make a following <c>'s</c> a contraction.</summary>
    private static readonly HashSet<string> PossessiveContractionNext = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "not", "no", "been", "got", "gotten", "going", "gone", "being", "here", "there",
        "so", "too", "very", "all", "only", "back", "out", "up", "down", "over", "in", "on", "at",
    };

    /// <summary>The adverbs skipped when looking for the word after an <c>'s</c>.</summary>
    private static readonly HashSet<string> SkippedAfterS = new(StringComparer.OrdinalIgnoreCase)
    {
        "never", "always", "just", "already", "also", "still", "really", "now",
    };

    /// <summary>The adverbs skipped when looking for the word after a <c>'d</c>.</summary>
    private static readonly HashSet<string> SkippedAfterD = new(StringComparer.OrdinalIgnoreCase)
    {
        "never", "always", "just", "already", "also",
    };

    /// <summary>The words that make a following <c>'d</c> mean <c>had</c>.</summary>
    private static readonly HashSet<string> HadFollowers = new(StringComparer.OrdinalIgnoreCase)
    {
        "better", "been", "had", "got", "gone", "done", "seen", "taken", "made", "come",
    };

    /// <summary>
    ///     Records the role of every clitic token of a text.
    /// </summary>
    /// <param name="text">The text the tokens index. Must not be null.</param>
    /// <param name="tokens">The tokens of the text, ascending and disjoint, with <see cref="NormalizationToken.StartsSentence"/> set.</param>
    /// <param name="directives">The user directives, strictly ascending by token index; the tokens they name are skipped.</param>
    /// <param name="builder">Receives one <see cref="CliticMark"/> per clitic token, in order. Must not be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="builder"/> is null.</exception>
    internal static void Mark(string text, ReadOnlySpan<NormalizationToken> tokens, ReadOnlySpan<TokenDirective> directives, AlignedTextBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(builder);
        var directive = 0;
        for (var i = 0; i < tokens.Length; i++)
        {
            // A directive wins over every built-in rule for its token
            while (directive < directives.Length && directives[directive].TokenIndex < i)
            {
                directive++;
            }

            if (directive < directives.Length && directives[directive].TokenIndex == i)
            {
                continue;
            }

            if (TryGetClitic(tokens[i].In(text), out var provisional))
            {
                builder.MarkClitic(new CliticMark(tokens[i].Start, tokens[i].Length, Classify(text, tokens, i, provisional)));
            }
        }
    }

    /// <summary>
    ///     Recognizes a clitic token by its spelling.
    /// </summary>
    /// <param name="span">The token's characters.</param>
    /// <param name="kind">
    ///     The role the spelling gives: a fixed one, <see cref="CliticKind.Is"/> for an <c>'s</c> or
    ///     <see cref="CliticKind.Would"/> for a <c>'d</c> (both refined by context later); <see cref="CliticKind.None"/> otherwise.
    /// </param>
    /// <returns><see langword="true"/> for <c>n't</c>, <c>'re</c>, <c>'ve</c>, <c>'ll</c>, <c>'m</c>, <c>'s</c> and <c>'d</c> in any apostrophe style.</returns>
    internal static bool TryGetClitic(ReadOnlySpan<char> span, out CliticKind kind)
    {
        kind = CliticKind.None;

        // "n't": the apostrophe is the second character
        if (span.Length == 3 && char.ToLowerInvariant(span[0]) == 'n' && IsApostrophe(span[1]) && char.ToLowerInvariant(span[2]) == 't')
        {
            kind = CliticKind.Not;
            return true;
        }

        // Every other clitic starts with the apostrophe
        if (span.Length is 2 or 3 && IsApostrophe(span[0]))
        {
            var rest = span[1..];
            kind = rest.Length == 1
                ? char.ToLowerInvariant(rest[0]) switch
                {
                    's' => CliticKind.Is,
                    'd' => CliticKind.Would,
                    'm' => CliticKind.Am,
                    _ => CliticKind.None,
                }
                : (char.ToLowerInvariant(rest[0]), char.ToLowerInvariant(rest[1])) switch
                {
                    ('r', 'e') => CliticKind.Are,
                    ('v', 'e') => CliticKind.Have,
                    ('l', 'l') => CliticKind.Will,
                    _ => CliticKind.None,
                };
            return kind != CliticKind.None;
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a character is any apostrophe style.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for U+0027, U+2018, U+2019, U+201B and U+02BC.</returns>
    internal static bool IsApostrophe(char character) => character is '\'' or '\u2018' or '\u2019' or '\u201B' or '\u02BC';

    /// <summary>
    ///     Determines the grammatical role of a clitic from the words around it.
    /// </summary>
    /// <param name="text">The text the tokens index.</param>
    /// <param name="tokens">The tokens of the text.</param>
    /// <param name="index">The clitic token's index.</param>
    /// <param name="provisional">The role the spelling alone gives; <c>Is</c> and <c>Would</c> need context.</param>
    /// <returns>The final role; never <see cref="CliticKind.None"/>.</returns>
    private static CliticKind Classify(string text, ReadOnlySpan<NormalizationToken> tokens, int index, CliticKind provisional)
    {
        if (provisional == CliticKind.Would)
        {
            // 'd is "had" before a past participle (optionally after one adverb), else "would"
            var following = NextWord(text, tokens, index, SkippedAfterD);
            return following is not null && HadFollowers.Contains(following) ? CliticKind.Had : CliticKind.Would;
        }

        if (provisional != CliticKind.Is)
        {
            return provisional;
        }

        // 's: "let's", a contraction (is/has) or a possessive, from the host and the next word
        var host = index > 0 && tokens[index - 1].End == tokens[index].Start && char.IsLetter(text[tokens[index - 1].Start])
            ? tokens[index - 1].In(text).ToString()
            : null;
        if (host is not null && string.Equals(host, "let", StringComparison.OrdinalIgnoreCase))
        {
            return CliticKind.Us;
        }

        var next = NextWord(text, tokens, index, SkippedAfterS);
        var contraction = host is not null && ContractionHosts.Contains(host);
        if (!contraction)
        {
            // A noun or name host: a contraction only when the next word says so
            contraction = next is not null
                && (PossessiveContractionNext.Contains(next) || (next.Length >= 5 && next.EndsWith("ing", StringComparison.OrdinalIgnoreCase)));
        }

        if (!contraction)
        {
            return CliticKind.Possessive;
        }

        return next is not null && HasFollowers.Contains(next) ? CliticKind.Has : CliticKind.Is;
    }

    /// <summary>
    ///     Finds the word after a clitic, skipping at most one of the given adverbs, without leaving the sentence.
    /// </summary>
    /// <param name="text">The text the tokens index.</param>
    /// <param name="tokens">The tokens of the text.</param>
    /// <param name="index">The clitic token's index.</param>
    /// <param name="skipped">The adverbs that may be skipped.</param>
    /// <returns>The word, or <see langword="null"/> when there is none.</returns>
    private static string? NextWord(string text, ReadOnlySpan<NormalizationToken> tokens, int index, HashSet<string> skipped)
    {
        var word = WordAt(text, tokens, index + 1);
        if (word is not null && skipped.Contains(word))
        {
            word = WordAt(text, tokens, index + 2);
        }

        return word;
    }

    /// <summary>
    ///     Returns the text of a word token that does not start a new sentence.
    /// </summary>
    /// <param name="text">The text the tokens index.</param>
    /// <param name="tokens">The tokens of the text.</param>
    /// <param name="index">The token's index.</param>
    /// <returns>The word, or <see langword="null"/> when the token does not exist, starts a sentence or is not a word.</returns>
    private static string? WordAt(string text, ReadOnlySpan<NormalizationToken> tokens, int index)
    {
        if (index >= tokens.Length || tokens[index].StartsSentence || !char.IsLetter(text[tokens[index].Start]))
        {
            return null;
        }

        return tokens[index].In(text).ToString();
    }
}
