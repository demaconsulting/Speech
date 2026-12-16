namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The chunk-safety rule of the alignment contract (A5'): the text a span covers contains no white space, never a semicolon,
///     and a comma or colon only between two ASCII digits or, for a colon, after a web address scheme or a drive letter (<c>https://</c>, <c>C:\</c>; rule T-14.7, R66, R69). The speech backends cut text at white space and at clause marks, so a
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

        return c is ',' or ':' && !(index > 0 && index + 1 < text.Length && char.IsAsciiDigit(text[index - 1]) && char.IsAsciiDigit(text[index + 1])) && !(c == ':' && IsAddressColon(text, index, 0, text.Length));
    }

    /// <summary>
    ///     Tells whether the colon at an index is the colon of a web address scheme (<c>https://</c>) or of a drive (<c>C:\Users</c>, <c>D:/data</c>), which belongs to its address
    ///     (R66, R69): the speech backends cut at such a colon no more than at the colon of <c>12:30</c>. <c>SentenceChunker</c> keeps the same two colons inside a chunk.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of a colon.</param>
    /// <param name="start">The start of the range the neighbors are looked up in.</param>
    /// <param name="end">The exclusive end of the range.</param>
    /// <returns><see langword="true"/> for the colon after a scheme or a drive letter.</returns>
    internal static bool IsAddressColon(string text, int index, int start, int end)
    {
        if (index <= start || index + 1 >= end || !char.IsAsciiLetter(text[index - 1]))
        {
            return false;
        }

        // A scheme: letters, then :// ; a drive: one letter that starts a word, then :\ or :/ (a bare drive root C:\ needs no more)
        if (index + 2 < end && text[index + 1] == '/' && text[index + 2] == '/')
        {
            return true;
        }

        return text[index + 1] is '\\' or '/' && (index - 1 == start || !char.IsLetterOrDigit(text[index - 2]));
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

            if (c is ',' or ':' && !(i > start && i + 1 < end && char.IsAsciiDigit(text[i - 1]) && char.IsAsciiDigit(text[i + 1])) && !(c == ':' && IsAddressColon(text, i, start, end)))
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
