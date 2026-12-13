namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     One replacement a reading asks for: the exact characters it covers and the words that replace them.
/// </summary>
/// <param name="Start">The offset of the first covered character; the prepared view and the original text share offsets.</param>
/// <param name="Length">The number of covered UTF-16 code units; positive, never across whitespace (A5').</param>
/// <param name="Spoken">The words, before the engine adds the separating space of A6 and the capital of a sentence start (I-67).</param>
/// <param name="Kind">What produced the words (the kind mapping of the design: numbers, date and time, currency, unit, symbol, abbreviation, initialism).</param>
internal readonly record struct ReadSpan(int Start, int Length, string Spoken, NormalizationKind Kind)
{
    /// <summary>
    ///     Gets the exclusive end offset of the span.
    /// </summary>
    internal int End => Start + Length;
}

/// <summary>
///     What the decision table decided for the pieces from one index on: the spoken words of each span, the pieces the
///     reading consumed, the idea and rule that decided it and, for an abbreviation, how it relates to the sentence.
/// </summary>
/// <remarks>
///     A reading with no spans leaves the text as written (<see cref="Changes"/> is false). A reading that spans several
///     chunks ("May 5, 2024", "$5 million") carries one <see cref="ReadSpan"/> per piece or half piece, so every span stays
///     inside one whitespace-free piece. A struct with no allocation for the common reading that changes nothing.
/// </remarks>
/// <param name="IdeaId">The idea of <c>IDEAS.md</c> that produces the words (<c>I-19</c>); <c>I-08</c> for text left alone.</param>
/// <param name="RuleId">The rule that decided (<c>T-03.6</c>); a group's default is <c>T-03.default</c>.</param>
/// <param name="Pieces">The number of consecutive pieces the reading covers, starting at the decided piece; at least 1.</param>
/// <param name="Spans">The replacements, ascending and disjoint, inside the covered pieces; null or empty to leave the text as written.</param>
/// <param name="Role">For an abbreviation, how it relates to its neighbors (decides its period and the sentence break after it); null for any other reading.</param>
/// <param name="PeriodEnd">For an abbreviation with a period, the offset just after that period (the last character of the last span); -1 for none.</param>
/// <param name="ContinuesName">Whether a name suffix or credential directly continues into another one (<c>Jr. Ph.D.</c>), which makes it behave like a prefix.</param>
/// <param name="Ambiguous">Whether the reading is a group's default while another reading was possible (counted in the diagnostics).</param>
/// <param name="Fallback">Whether a numeric shape was left as written or read digit by digit because of a size limit or an unreadable shape (counted).</param>
internal readonly record struct Reading(
    string IdeaId,
    string RuleId,
    int Pieces = 1,
    ReadSpan[]? Spans = null,
    AbbreviationRole? Role = null,
    int PeriodEnd = -1,
    bool ContinuesName = false,
    bool Ambiguous = false,
    bool Fallback = false)
{
    /// <summary>
    ///     Gets whether the reading replaces any text.
    /// </summary>
    internal bool Changes => Spans is { Length: > 0 };

    /// <summary>
    ///     Creates a reading that leaves the text as written.
    /// </summary>
    /// <param name="ideaId">The idea; <c>I-08</c> for plain text.</param>
    /// <param name="ruleId">The rule.</param>
    /// <param name="pieces">The number of pieces the decision covers.</param>
    /// <returns>The reading; nothing is allocated.</returns>
    internal static Reading Leave(string ideaId, string ruleId, int pieces = 1) => new(ideaId, ruleId, pieces);

    /// <summary>
    ///     Creates a reading with one replacement.
    /// </summary>
    /// <param name="ideaId">The idea.</param>
    /// <param name="ruleId">The rule.</param>
    /// <param name="kind">What produced the words.</param>
    /// <param name="start">The offset of the first covered character.</param>
    /// <param name="length">The number of covered code units.</param>
    /// <param name="spoken">The spoken words.</param>
    /// <param name="pieces">The number of pieces the decision covers.</param>
    /// <returns>The reading.</returns>
    internal static Reading Say(string ideaId, string ruleId, NormalizationKind kind, int start, int length, string spoken, int pieces = 1) =>
        new(ideaId, ruleId, pieces, [new ReadSpan(start, length, spoken, kind)]);

    /// <summary>
    ///     Creates a reading of one piece that is a number.
    /// </summary>
    /// <param name="piece">The piece the reading covers.</param>
    /// <param name="ideaId">The idea that produces the words.</param>
    /// <param name="ruleId">The rule that decided.</param>
    /// <param name="words">The spoken words.</param>
    /// <returns>The reading with one span over the piece.</returns>
    internal static Reading Spoken(Piece piece, string ideaId, string ruleId, string words) =>
        Say(ideaId, ruleId, NormalizationKind.Number, piece.Start, piece.Length, words);

    /// <summary>
    ///     Creates the reading of a time or date piece.
    /// </summary>
    /// <param name="piece">The piece the reading covers.</param>
    /// <param name="ideaId">The idea that produces the words.</param>
    /// <param name="ruleId">The rule that decided.</param>
    /// <param name="words">The spoken words.</param>
    /// <returns>The reading with one span over the piece.</returns>
    internal static Reading Timed(Piece piece, string ideaId, string ruleId, string words) =>
        Say(ideaId, ruleId, NormalizationKind.DateTime, piece.Start, piece.Length, words);

    /// <summary>
    ///     Creates the reading of a group's default in a group whose rules leave the piece alone: the text is left as written.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece decided; must be a piece of the context.</param>
    /// <param name="ruleId">The rule id, <c>T-xx.default</c>.</param>
    /// <returns>A reading that changes nothing (idea <c>I-08</c>).</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a piece of the context.</exception>
    internal static Reading Default(CueContext cue, int index, string ruleId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, cue.Count);
        return Leave("I-08", ruleId);
    }
}
