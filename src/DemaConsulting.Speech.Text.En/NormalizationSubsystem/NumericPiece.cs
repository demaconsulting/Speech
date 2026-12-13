namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     A number piece split into the sign glued before it and the text after the sign: what the decision table groups T-03 to
///     T-08 start from, so each group tests the prefix and splits the body in one place. Immutable and thread-safe.
/// </summary>
/// <param name="Prefix">The character glued before the number, or <c>'\0'</c> for none.</param>
/// <param name="Body">The text of the piece after the prefix.</param>
internal readonly record struct NumericPiece(char Prefix, string Body)
{
    /// <summary>Gets the words of a minus or plus prefix with their space, otherwise empty.</summary>
    internal string Sign => Prefix switch
    {
        '-' => "minus ",
        '+' => "plus ",
        _ => string.Empty,
    };

    /// <summary>
    ///     Splits a piece into its prefix and body.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="signOnly">Whether the prefix must be a minus or plus sign; otherwise any single glued character is a prefix.</param>
    /// <param name="number">The prefix and body (also when the result is <see langword="false"/>).</param>
    /// <returns><see langword="false"/> for a prefix of two characters or more, or a prefix that is no sign when <paramref name="signOnly"/> is set.</returns>
    internal static bool TryRead(CueContext cue, int index, bool signOnly, out NumericPiece number)
    {
        var length = cue[index].PrefixLength;
        var text = cue.Word(index);
        number = new NumericPiece(length == 1 ? text[0] : '\0', text[length..]);
        return length == 0 || (length == 1 && (!signOnly || text[0] is '-' or '+'));
    }
}
