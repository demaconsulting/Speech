namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     Bounded-window access to the pieces around the piece being decided, and the cue-list tests over
///     <see cref="NormalizationData"/> (stage 3 of the pipeline: the cues of ideas I-09 to I-15).
/// </summary>
/// <remarks>
///     <para>
///     A rule of the decision table asks "is the word before this number a year cue?", "does a counted noun follow?",
///     "does this piece start a sentence?". The context answers from at most <see cref="Window"/> pieces on either side
///     (brackets and quotes are skipped, any other punctuation ends the window), so the pass over a text stays linear and
///     a cue test costs the same however long the text is. The text of a piece is turned into a string at most once, and
///     only for a piece a rule actually tests against a list, so the pieces that no rule looks at cost nothing.
///     </para>
///     <para>
///     One instance serves one normalization pass: it is created from the classified pieces, caches strings and is not
///     thread-safe; the pass is single-threaded.
///     </para>
/// </remarks>
internal sealed class CueContext
{
    /// <summary>The number of pieces a cue may be away from the piece it explains, counting skipped brackets and quotes.</summary>
    internal const int Window = 3;

    /// <summary>The pieces of the text, in order.</summary>
    private readonly IReadOnlyList<Piece> _pieces;

    /// <summary>Whether each piece starts a tokenizer sentence.</summary>
    private readonly bool[] _startsSentence;

    /// <summary>The strings of the pieces asked for so far; allocated on first use.</summary>
    private string?[]? _words;

    /// <summary>
    ///     Initializes a new context over the pieces of one text.
    /// </summary>
    /// <param name="data">The word lists. Must not be null.</param>
    /// <param name="text">The prepared text the pieces index. Must not be null.</param>
    /// <param name="pieces">The pieces in text order. Must not be null.</param>
    /// <param name="startsSentence">Whether each piece starts a sentence; one entry per piece. Must not be null.</param>
    /// <param name="dateOrder">The day/month order of an ambiguous numeric date.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="startsSentence"/> does not have one entry per piece.</exception>
    internal CueContext(NormalizationData data, string text, IReadOnlyList<Piece> pieces, bool[] startsSentence, DateFieldOrder dateOrder)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(pieces);
        ArgumentNullException.ThrowIfNull(startsSentence);
        if (startsSentence.Length != pieces.Count)
        {
            throw new ArgumentException("There must be one sentence-start flag per piece.", nameof(startsSentence));
        }

        Data = data;
        Text = text;
        _pieces = pieces;
        _startsSentence = startsSentence;
        DateOrder = dateOrder;
    }

    /// <summary>Gets the word lists.</summary>
    internal NormalizationData Data { get; }

    /// <summary>Gets the prepared text the pieces index.</summary>
    internal string Text { get; }

    /// <summary>Gets the day/month order of an ambiguous numeric date (the culture setting of the caller).</summary>
    internal DateFieldOrder DateOrder { get; }

    /// <summary>Gets the number of pieces.</summary>
    internal int Count => _pieces.Count;

    /// <summary>
    ///     Gets a piece.
    /// </summary>
    /// <param name="index">The index, 0 to <see cref="Count"/> - 1.</param>
    /// <returns>The piece.</returns>
    internal Piece this[int index] => _pieces[index];

    /// <summary>
    ///     Gets the characters of a piece without copying them.
    /// </summary>
    /// <param name="index">The piece's index.</param>
    /// <returns>The characters, prefix included.</returns>
    internal ReadOnlySpan<char> SpanOf(int index) => Text.AsSpan(_pieces[index].Start, _pieces[index].Length);

    /// <summary>
    ///     Gets the text of a piece as a string, for a list lookup; the string is created once per piece.
    /// </summary>
    /// <param name="index">The piece's index.</param>
    /// <returns>The characters, prefix included.</returns>
    internal string Word(int index)
    {
        _words ??= new string?[_pieces.Count];
        return _words[index] ??= SpanOf(index).ToString();
    }

    /// <summary>
    ///     Tells whether a piece starts a sentence.
    /// </summary>
    /// <param name="index">The piece's index.</param>
    /// <returns><see langword="true"/> for the first piece of the text and for a piece where the tokenizer starts a sentence.</returns>
    internal bool StartsSentence(int index) => _startsSentence[index];

    /// <summary>
    ///     Tells whether two consecutive pieces touch (no whitespace between them), as a word and its period do.
    /// </summary>
    /// <param name="index">The index of the first piece; the second is the next one.</param>
    /// <returns><see langword="true"/> when a next piece exists and starts exactly where this one ends.</returns>
    internal bool TouchesNext(int index) => index + 1 < _pieces.Count && _pieces[index].End == _pieces[index + 1].Start;

    /// <summary>
    ///     Finds the nearest piece before a piece that is a word-like neighbor: brackets and quotes are skipped, any other
    ///     punctuation ends the search.
    /// </summary>
    /// <param name="index">The piece's index.</param>
    /// <returns>The neighbor's index, or -1 when there is none within the <see cref="Window"/>.</returns>
    internal int Previous(int index) => Neighbor(index, -1);

    /// <summary>
    ///     Finds the nearest piece after a piece that is a word-like neighbor: brackets and quotes are skipped, any other
    ///     punctuation ends the search.
    /// </summary>
    /// <param name="index">The piece's index.</param>
    /// <returns>The neighbor's index, or -1 when there is none within the <see cref="Window"/>.</returns>
    internal int Next(int index) => Neighbor(index, 1);

    /// <summary>
    ///     Tells whether the neighbor before a piece is a cue word of a group; an abbreviation and its period directly before the
    ///     piece (<c>No.</c>, <c>Vol.</c>, <c>c.</c>) count as one word.
    /// </summary>
    /// <param name="group">The cue group.</param>
    /// <param name="index">The index of the piece the cue explains.</param>
    /// <returns><see langword="true"/> when the word before is listed for the group as a cue before (or either side).</returns>
    internal bool PreviousIs(CueGroup group, int index) =>
        IsCue(group, Previous(index), CuePosition.Before) || IsAbbreviationBefore(group, index);

    /// <summary>
    ///     Tells whether the neighbor after a piece is a cue word of a group.
    /// </summary>
    /// <param name="group">The cue group.</param>
    /// <param name="index">The index of the piece the cue explains.</param>
    /// <returns><see langword="true"/> when the word after is listed for the group as a cue after (or either side).</returns>
    internal bool NextIs(CueGroup group, int index) => IsCue(group, Next(index), CuePosition.After);

    /// <summary>
    ///     Tells whether a piece is a cue word of a group at a position.
    /// </summary>
    /// <param name="group">The cue group.</param>
    /// <param name="neighbor">The index of the piece; a negative index is no piece and never a cue.</param>
    /// <param name="position">Where the word stands relative to the piece it explains.</param>
    /// <returns><see langword="true"/> when the piece is a word of the group (letters or a symbol such as <c>#</c>, matched in every case).</returns>
    internal bool IsCue(CueGroup group, int neighbor, CuePosition position) =>
        neighbor >= 0 && _pieces[neighbor].Shape != PieceShape.Punct && Data.IsCue(group, Word(neighbor), position);

    /// <summary>
    ///     Tells whether a piece is a word of a group at either position, in every case; any shape counts (<c>@</c> too).
    /// </summary>
    /// <param name="group">The cue group.</param>
    /// <param name="index">The index of the piece; an index outside the text is no piece and never a cue.</param>
    /// <returns><see langword="true"/> when the group lists the piece's text.</returns>
    internal bool Is(CueGroup group, int index) => (uint)index < (uint)_pieces.Count && Data.IsCue(group, Word(index), CuePosition.Either);

    /// <summary>
    ///     Tells whether a piece is a word of a group exactly as listed, for a rule that counts the case.
    /// </summary>
    /// <param name="group">The cue group.</param>
    /// <param name="index">The index of the piece; an index outside the text is no piece and never a cue.</param>
    /// <returns><see langword="true"/> when the group lists the piece's text in this case.</returns>
    internal bool IsExact(CueGroup group, int index) => (uint)index < (uint)_pieces.Count && Data.IsExact(group, Word(index));

    /// <summary>
    ///     Tells whether the word and period directly before a piece are a cue word of a group, with the period (<c>vol.</c>) or without it (<c>Hwy</c>).
    /// </summary>
    /// <param name="group">The cue group.</param>
    /// <param name="index">The index of the piece the cue explains.</param>
    /// <returns><see langword="true"/> for a word of letters, touching a period, that is a cue before the piece.</returns>
    private bool IsAbbreviationBefore(CueGroup group, int index) =>
        index >= 2
        && _pieces[index - 1].Shape == PieceShape.Punct
        && Text[_pieces[index - 1].Start] == '.'
        && TouchesNext(index - 2)
        && _pieces[index - 2].Shape == PieceShape.Word
        && (IsCue(group, index - 2, CuePosition.Before) || Data.IsCue(group, Word(index - 2) + ".", CuePosition.Before));

    /// <summary>
    ///     Finds the neighbor of a piece in one direction.
    /// </summary>
    /// <param name="index">The piece's index.</param>
    /// <param name="step">-1 for before, 1 for after.</param>
    /// <returns>The neighbor's index, or -1.</returns>
    private int Neighbor(int index, int step)
    {
        var current = index;
        for (var hops = 0; hops < Window; hops++)
        {
            current += step;
            if (current < 0 || current >= _pieces.Count)
            {
                return -1;
            }

            if (_pieces[current].Shape != PieceShape.Punct)
            {
                return current;
            }

            // Brackets and quotes are looked through; a period, comma or colon ends the window
            if (SpanOf(current)[0] is not ('(' or ')' or '[' or ']' or '{' or '}' or '"' or '\'' or '\u201C' or '\u201D' or '\u2018' or '\u2019' or '\u00AB' or '\u00BB'))
            {
                return -1;
            }
        }

        return -1;
    }
}
