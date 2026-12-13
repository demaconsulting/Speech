using System.Globalization;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The order of the day and the month in a numeric date whose first part is not a four-digit year
///     (<c>07/12/2026</c>, <c>7/12/26</c>, <c>07-12-2026</c>).
/// </summary>
/// <remarks>
///     Only a date that is valid in both orders (both parts 1 to 12) depends on the order; a date with a
///     part above 12 is read in the only valid order, and a year-first date (<c>2026-12-07</c>) is always
///     year, month, day.
/// </remarks>
internal enum DateFieldOrder
{
    /// <summary>The first part is the month (<c>07/12/2026</c> is July twelfth).</summary>
    MonthFirst = 0,

    /// <summary>The first part is the day (<c>07/12/2026</c> is the seventh of December).</summary>
    DayFirst = 1,
}

/// <summary>
///     Reads the day/month order of a culture, so the caller of the normalizer resolves the culture once and the
///     normalizer itself never reads the ambient culture.
/// </summary>
internal static class DateFieldOrders
{
    /// <summary>
    ///     Gets the day/month order of a culture's numeric dates from its short date pattern.
    /// </summary>
    /// <param name="culture">The culture. Must not be null.</param>
    /// <returns>
    ///     <see cref="DateFieldOrder.DayFirst"/> when the first <c>d</c> of the culture's
    ///     <see cref="DateTimeFormatInfo.ShortDatePattern"/> comes before its first <c>M</c> (<c>dd/MM/yyyy</c>,
    ///     <c>d.M.yyyy</c>, <c>yyyy-dd-MM</c>); otherwise <see cref="DateFieldOrder.MonthFirst"/> (<c>M/d/yyyy</c>,
    ///     <c>yyyy/MM/dd</c>, and a pattern with no <c>d</c> or no <c>M</c>). Quoted literals (<c>'de'</c>, <c>"d"</c>) and
    ///     backslash-escaped characters are skipped, and the letters are matched case-sensitively (<c>m</c> is minutes). The
    ///     position of the year does not matter: a year-first pattern is decided by the order of its day and month.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is null.</exception>
    internal static DateFieldOrder Of(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        var pattern = culture.DateTimeFormat.ShortDatePattern;
        var firstDay = -1;
        var firstMonth = -1;
        var position = 0;
        while (position < pattern.Length)
        {
            var character = pattern[position];
            if (character is '\'' or '"')
            {
                // A quoted literal runs to the closing quote of the same kind (or to the end of an unterminated one); a backslash inside it escapes the next character
                position = EndOfQuotedLiteral(pattern, position);
                continue;
            }

            if (character == '\\')
            {
                // A backslash escapes the next character.
                position += 2;
                continue;
            }

            if (character == 'd')
            {
                // One or two d are the day of the month; three or four (ddd, dddd) are the weekday name and no date field
                var run = 1;
                while (position + run < pattern.Length && pattern[position + run] == 'd')
                {
                    run++;
                }

                firstDay = firstDay < 0 && run <= 2 ? position : firstDay;
                position += run;
                continue;
            }

            if (character == 'M' && firstMonth < 0)
            {
                firstMonth = position;
            }

            position++;
        }

        return firstDay >= 0 && firstMonth >= 0 && firstDay < firstMonth ? DateFieldOrder.DayFirst : DateFieldOrder.MonthFirst;
    }

    /// <summary>Finds the end of a quoted literal of a date pattern: the position after its closing quote, skipping backslash-escaped characters.</summary>
    /// <param name="pattern">The date pattern.</param>
    /// <param name="open">The position of the opening quote.</param>
    /// <returns>The position after the closing quote, or the pattern's length for an unterminated literal.</returns>
    private static int EndOfQuotedLiteral(string pattern, int open)
    {
        var quote = pattern[open];
        var position = open + 1;
        while (position < pattern.Length)
        {
            if (pattern[position] == '\\')
            {
                position += 2;
            }
            else if (pattern[position] == quote)
            {
                return position + 1;
            }
            else
            {
                position++;
            }
        }

        return pattern.Length;
    }
}
