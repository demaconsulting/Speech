namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The chunk-safety rule of the alignment contract (A5'): the text a span covers contains no white space, never a semicolon,
///     and a comma or colon only between two ASCII digits. The speech backends cut text at white space and at clause marks, so a
///     span that holds one of them could be cut in half; a reading that would cover such a character leaves it outside its spans
///     (it stays as written, which the backends read as a pause) or is not applied at all.
/// </summary>
internal static class ChunkSafety
{
    /// <summary>
    ///     Tells whether the character at an index of a text is one that no span may cover: white space, a semicolon, or a comma or colon
    ///     that is not directly between two ASCII digits of the text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the character; inside the text.</param>
    /// <returns><see langword="true"/> when the character must stay outside every span.</returns>
    internal static bool IsBarrier(string text, int index)
    {
        var c = text[index];
        if (char.IsWhiteSpace(c) || c == ';')
        {
            return true;
        }

        return c is ',' or ':' && !(index > 0 && index + 1 < text.Length && char.IsAsciiDigit(text[index - 1]) && char.IsAsciiDigit(text[index + 1]));
    }

    /// <summary>
    ///     Tells whether the characters a span covers are chunk-safe: the same test as <see cref="IsBarrier"/>, but a comma or colon
    ///     counts as inside digits only when both digits are inside the span too.
    /// </summary>
    /// <param name="text">The text the span indexes.</param>
    /// <param name="start">The start of the span.</param>
    /// <param name="length">The length of the span.</param>
    /// <returns><see langword="true"/> when the span holds no barrier.</returns>
    internal static bool IsSafe(string text, int start, int length)
    {
        var end = start + length;
        for (var i = start; i < end; i++)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c) || c == ';')
            {
                return false;
            }

            if (c is ',' or ':' && !(i > start && i + 1 < end && char.IsAsciiDigit(text[i - 1]) && char.IsAsciiDigit(text[i + 1])))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Tells whether a spoken value is made of words only: letters, spaces, apostrophes, commas, hyphens and the em dash (a pause), no digit and no
    ///     symbol, because a backend reads the value as text and has nothing to say for a character that is neither a letter nor a pause.
    /// </summary>
    /// <param name="spoken">The spoken value.</param>
    /// <returns><see langword="true"/> for a speakable value.</returns>
    internal static bool IsSpeakable(string spoken)
    {
        return spoken.All(c => char.IsLetter(c) || char.IsSurrogate(c) || c is ' ' or '\'' or '\u2019' or ',' or '-' or '\u2014');
    }
}
