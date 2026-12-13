namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     Turns the role of an abbreviation reading into the sentence-break edits and the period decision that reconcile the
///     tokenizer's sentence ends with how the normalizer read the abbreviation.
/// </summary>
/// <remarks>
///     <para>
///     The tokenizer treats titles such as <c>Dr.</c> and <c>St.</c> as never ending a sentence. The normalizer knows how it
///     read each abbreviation, through the <c>class</c> column of <c>abbreviations.tsv</c> (<see cref="AbbreviationRole"/>), and
///     the contract of <c>docs/design/speech-text-en.md</c> ("Why reconciliation exists") follows from that role alone:
///     </para>
///     <list type="bullet">
///     <item><description>the period of an abbreviation is absorbed into its span; the period of the sentence is not;</description></item>
///     <item><description>a period after a prefix (a title, <c>Doctor</c>) never ends a sentence: a tokenizer break after it is suppressed;</description></item>
///     <item><description>a period after a suffix or a word reading (<c>Street</c>, <c>No.</c> as the word) that is last in its sentence is kept, and a capitalized word after it gets a forced break;</description></item>
///     <item><description>a free or place abbreviation (<c>etc.</c>, <c>St. Louis</c>) takes the tokenizer's opinion;</description></item>
///     <item><description>a number after the period (<c>Hwy. 101</c>) belongs to the abbreviation's sentence, as after a prefix, unless the reading is a word (<c>May. 5 people</c>);</description></item>
///     <item><description>a name suffix or credential directly followed by another (<c>Jr. Ph.D.</c>) behaves like a prefix.</description></item>
///     </list>
///     The policy reads tokens only to find where the tokenizer put a sentence start. It is stateless and thread-safe; the
///     edits go to the <see cref="AlignedTextBuilder"/> of the pass.
/// </remarks>
internal static class SentenceBreakPolicy
{
    /// <summary>
    ///     Makes the break edits for an abbreviation whose period ends at <paramref name="periodEnd"/> and tells whether the
    ///     period stays outside the abbreviation's span as the sentence terminator.
    /// </summary>
    /// <param name="text">The text the tokens index. Must not be null.</param>
    /// <param name="tokens">The tokens of the text, ascending and disjoint.</param>
    /// <param name="periodEnd">The offset just after the abbreviation's period.</param>
    /// <param name="role">How the abbreviation reading relates to its neighbors.</param>
    /// <param name="continuesName">Whether the abbreviation directly continues into another name suffix or credential.</param>
    /// <param name="builder">Receives the forced and suppressed breaks. Must not be null.</param>
    /// <returns>
    ///     <see langword="true"/> when the period ends the sentence and so stays outside the span; <see langword="false"/> when
    ///     it is consumed into the abbreviation.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="builder"/> is null.</exception>
    internal static bool Apply(string text, ReadOnlySpan<NormalizationToken> tokens, int periodEnd, AbbreviationRole role, bool continuesName, AlignedTextBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(builder);

        // Find the first token after the period that is not a closing quote or bracket, remembering where the tokenizer put a
        // sentence break, if anywhere
        var following = FirstTokenAtOrAfter(tokens, periodEnd);
        var breakStart = -1;
        while (following < tokens.Length && IsClosingMark(text, tokens[following]))
        {
            if (breakStart < 0 && tokens[following].StartsSentence)
            {
                breakStart = tokens[following].Start;
            }

            following++;
        }

        var followingExists = following < tokens.Length;
        if (followingExists && breakStart < 0 && tokens[following].StartsSentence)
        {
            breakStart = tokens[following].Start;
        }

        var endsSentence = !followingExists || breakStart >= 0;

        // A number after the period belongs to the abbreviation's sentence (Hwy. 101, Sat. 5 Jan.); only a word reading (May. 5 people) ends one before it
        var effective = continuesName && role != AbbreviationRole.Prefix ? AbbreviationRole.Prefix : role;
        if (effective != AbbreviationRole.Word && followingExists && char.IsAsciiDigit(text[tokens[following].Start]))
        {
            effective = AbbreviationRole.Prefix;
        }

        // A name suffix or credential that continues into another one belongs to the same name: it behaves like a prefix
        switch (effective)
        {
            case AbbreviationRole.Prefix:
                // A title never ends a sentence: its period is consumed and a tokenizer break after it is removed
                if (endsSentence && breakStart >= 0)
                {
                    builder.SuppressBreak(breakStart);
                }

                return false;

            case AbbreviationRole.Suffix:
            case AbbreviationRole.Word:
                // A suffix ends the sentence when a capitalized word follows; the period is then the sentence's terminator
                if (!endsSentence && followingExists && char.IsUpper(text[tokens[following].Start]))
                {
                    builder.ForceBreak(tokens[following].Start);
                    return true;
                }

                return endsSentence;

            default:
                // A free or place abbreviation takes the tokenizer's opinion of the sentence end
                return endsSentence;
        }
    }

    /// <summary>
    ///     Finds the first token that starts at or after an offset.
    /// </summary>
    /// <param name="tokens">The tokens, ascending by start.</param>
    /// <param name="offset">The offset.</param>
    /// <returns>The index of the token, or the number of tokens when none starts at or after the offset.</returns>
    internal static int FirstTokenAtOrAfter(ReadOnlySpan<NormalizationToken> tokens, int offset)
    {
        var low = 0;
        var high = tokens.Length;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (tokens[middle].Start < offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>
    ///     Tells whether a token is a single closing quote or bracket.
    /// </summary>
    /// <param name="text">The text the token indexes.</param>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> for one closing character.</returns>
    private static bool IsClosingMark(string text, NormalizationToken token) =>
        token.Length == 1 && text[token.Start] is ')' or ']' or '}' or '"' or '\'' or '\u201D' or '\u2019' or '\u00BB';
}
