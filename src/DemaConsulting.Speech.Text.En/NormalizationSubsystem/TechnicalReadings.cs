using System.Text;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The readings of technical digit groups that the decision table calls (ideas I-19 to I-22): versions, IP addresses, phone
///     numbers and the groups of a dashed identifier. Each reading takes the digit groups of a piece as strings and returns the
///     spoken words; whether a piece is one of these is decided by the rules, never here. Stateless and thread-safe.
/// </summary>
internal static class TechnicalReadings
{
    /// <summary>The number of digits one call of <see cref="Verbalizers.Digits"/> reads.</summary>
    private const int DigitsPerChunk = 64;

    /// <summary>
    ///     Reads digits one at a time with the zero rule (I-60), in chunks of 64 digits so a number of any length is read.
    /// </summary>
    /// <param name="digits">One or more ASCII digits.</param>
    /// <returns>The words.</returns>
    internal static string SpellDigits(ReadOnlySpan<char> digits)
    {
        if (digits.Length <= DigitsPerChunk)
        {
            return Verbalizers.Digits(digits);
        }

        var words = new StringBuilder();
        for (var start = 0; start < digits.Length; start += DigitsPerChunk)
        {
            if (start > 0)
            {
                words.Append(' ');
            }

            words.Append(Verbalizers.Digits(digits.Slice(start, Math.Min(DigitsPerChunk, digits.Length - start))));
        }

        return words.ToString();
    }

    /// <summary>
    ///     Reads one digit group of a dashed identifier or range of rules T-04.2 and T-04.7: one or two digits as a number (a leading
    ///     zero one by one), three or more as identifier digits (T-02).
    /// </summary>
    /// <param name="group">The digits of the group.</param>
    /// <returns>The words.</returns>
    internal static string DashedComponent(ReadOnlySpan<char> group) =>
        group.Length <= 2 ? SmallGroup(group) : DecisionTable.IdentifierDigits(group, afterLetterCode: false).Words;

    /// <summary>
    ///     Reads dashed digit groups as an identifier (I-22): each group by <see cref="DashedComponent"/>, "dash" between them.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns>The words.</returns>
    internal static string DashedGroups(string[] groups) => string.Join(" dash ", groups.Select(group => DashedComponent(group)));

    /// <summary>
    ///     Reads the digit groups of a familiar pattern (SSN, card number, ISBN) one by one with pauses (I-22, R15).
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns>The words, one comma-separated run per group.</returns>
    internal static string PausedGroups(string[] groups) => string.Join(", ", groups.Select(group => SpellDigits(group)));

    /// <summary>
    ///     Tells whether dashed groups are an ISBN: four or more groups of ten digits, or thirteen digits starting 978 or 979.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns><see langword="true"/> for an ISBN-10 or ISBN-13 shape.</returns>
    internal static bool IsIsbn(string[] groups)
    {
        var total = groups.Sum(group => group.Length);
        return groups.Length >= 4 && (total == 10 || (total == 13 && (groups[0] is "978" or "979")));
    }

    /// <summary>
    ///     Gets the shape of digit groups: the length of each group as one digit, 9 for nine or more.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns>For example <c>334</c> for a 3-3-4 group.</returns>
    internal static string ShapeOf(string[] groups) =>
        new(groups.Select(group => (char)('0' + Math.Min(group.Length, 9))).ToArray());

    /// <summary>
    ///     Tells whether digit groups have a phone number shape (T-04.3): 3-4, 3-3-4 or 1-3-3-4, or three or more groups of at most
    ///     four digits after a plus sign.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <param name="prefix">The sign glued before the first group, or <c>'\0'</c>.</param>
    /// <returns><see langword="true"/> for a phone shape; a group longer than four digits or any other count is none.</returns>
    internal static bool IsPhoneShape(string[] groups, char prefix)
    {
        if (prefix == '+')
        {
            return groups.Length >= 3 && Array.TrueForAll(groups, group => group.Length is >= 1 and <= 4);
        }

        return prefix == '\0' && ShapeOf(groups) is "34" or "334" or "1334";
    }

    /// <summary>
    ///     Reads a phone number (I-21): groups of digits with pauses, "plus" before a country code, a listed toll-free
    ///     code (<c>1-800</c>) as listed, a single zero at the start of a group as "oh" (Q23).
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <param name="plus">Whether a plus sign starts the number.</param>
    /// <param name="data">The word lists (the listed service codes).</param>
    /// <returns>The words.</returns>
    internal static string Phone(string[] groups, bool plus, NormalizationData data)
    {
        var words = new List<string>();
        var first = 0;
        if (groups.Length > 2 && data.TryGetIdiom(groups[0] + "-" + groups[1], out var service) && service.Kind == IdiomKind.Service)
        {
            words.Add(service.Spoken);
            first = 2;
        }

        words.AddRange(groups.Skip(first).Select(group => Verbalizers.Digits(group, leadingZeroIsOh: true)));
        return (plus ? "plus " : string.Empty) + string.Join(", ", words);
    }

    /// <summary>
    ///     Reads the groups of a version or section number (I-19, I-39): each group by <see cref="VersionComponent"/>.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <param name="separator">The words between the groups, with their spaces (<c> point </c>).</param>
    /// <returns>The words.</returns>
    internal static string Version(string[] groups, string separator) =>
        string.Join(separator, groups.Select(group => VersionComponent(group)));

    /// <summary>
    ///     Reads the octets of an IP address (I-20): one or two digits as a number, a round hundred as a number, other three digits
    ///     one by one, any longer group as a version component; "dot" between them.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns>The words.</returns>
    internal static string IpAddress(string[] groups) => string.Join(" dot ", groups.Select(group => Octet(group)));

    /// <summary>
    ///     Reads one group of a version: one or two digits as a number, three digits a digit and a pair, four digits as a year,
    ///     a group with a leading zero or of five or more digits one by one (I-19).
    /// </summary>
    /// <param name="group">The digits of the group; may be empty (the part before a leading point), which is "zero".</param>
    /// <returns>The words.</returns>
    private static string VersionComponent(ReadOnlySpan<char> group)
    {
        if (group.Length <= 2)
        {
            return SmallGroup(group);
        }

        if (group[0] == '0' || group.Length > 4)
        {
            return SpellDigits(group);
        }

        return group.Length == 4 ? Verbalizers.Year(group) : Verbalizers.Grouped(group);
    }

    /// <summary>
    ///     Reads one octet of an IP address.
    /// </summary>
    /// <param name="group">The digits of the group.</param>
    /// <returns>The words.</returns>
    private static string Octet(ReadOnlySpan<char> group)
    {
        if (group.Length == 3)
        {
            return group[0] != '0' && group[1..].SequenceEqual("00") ? Verbalizers.Cardinal(group) : SpellDigits(group);
        }

        return VersionComponent(group);
    }

    /// <summary>
    ///     Reads a group of at most two digits: a number, or one by one with a leading zero; an empty group is zero.
    /// </summary>
    /// <param name="group">Zero, one or two digits.</param>
    /// <returns>The words.</returns>
    private static string SmallGroup(ReadOnlySpan<char> group)
    {
        if (group.IsEmpty)
        {
            return "zero";
        }

        return group.Length == 2 && group[0] == '0' ? Verbalizers.Digits(group) : Verbalizers.Cardinal(group);
    }
}
