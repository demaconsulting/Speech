using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="NumericReadings"/>: military and clock times, plain values, decimals, ranges, scores and lists.
/// </summary>
public sealed class NumericReadingsTests
{
    /// <summary>Proves four digits are a military time only for an hour of 0 to 23 and a minute of 0 to 59, or the hour 24 with minute 00 only (the shared clock range).</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="expected">Whether they are a valid time.</param>
    [Theory]
    [InlineData("0530", true)]
    [InlineData("2400", true)]
    [InlineData("0000", true)]
    [InlineData("2460", false)]
    [InlineData("2500", false)]
    [InlineData("1960", false)]
    [InlineData("530", false)]
    [InlineData("2430", false)]
    [InlineData("2401", false)]
    [InlineData("2359", true)]
    public void NumericReadings_IsMilitaryTime_FourDigits_NeedsAValidHourAndMinute(string digits, bool expected)
    {
        // Act
        var valid = NumericReadings.IsMilitaryTime(digits);

        // Assert
        Assert.Equal(expected, valid);
    }

    /// <summary>Proves the military time words: midnight, a round hour as hundred, the zero of the hour one by one (R6, Q17).</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("0000", "midnight")]
    [InlineData("0530", "zero five thirty")]
    [InlineData("0800", "zero eight hundred")]
    [InlineData("0005", "zero zero oh five")]
    [InlineData("1530", "fifteen thirty")]
    [InlineData("1500", "fifteen hundred")]
    [InlineData("2000", "twenty hundred")]
    public void NumericReadings_MilitaryTime_FourDigits_ReadsHourAndMinute(string digits, string expected)
    {
        // Act
        var spoken = NumericReadings.MilitaryTime(digits);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves the h.mm clock time: oh for a single zero, o'clock up to 12 and hundred after (Q17).</summary>
    /// <param name="hour">The hour.</param>
    /// <param name="minute">The minute.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("5", "00", "five o'clock")]
    [InlineData("12", "00", "twelve o'clock")]
    [InlineData("17", "00", "seventeen hundred")]
    [InlineData("7", "05", "seven oh five")]
    [InlineData("12", "30", "twelve thirty")]
    public void NumericReadings_ClockTime_HourAndMinute_ReadsThemAsNumbers(string hour, string minute, string expected)
    {
        // Act
        var spoken = NumericReadings.ClockTime(hour, minute);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves a plain value is a cardinal, and digit by digit with a leading zero or beyond 15 digits.</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("1500", "one thousand five hundred")]
    [InlineData("0", "zero")]
    [InlineData("007", "zero zero seven")]
    [InlineData("999999999999999", "nine hundred ninety nine trillion nine hundred ninety nine billion nine hundred ninety nine million nine hundred ninety nine thousand nine hundred ninety nine")]
    [InlineData("1234567890123456", "one two three four five six seven eight nine oh one two three four five six")]
    public void NumericReadings_Value_Digits_AreACardinalOrDigitByDigit(string digits, string expected)
    {
        // Act
        var spoken = NumericReadings.Value(digits);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves a decimal keeps every zero of the fraction, says zero for a missing whole part and reads a long fraction digit by digit.</summary>
    /// <param name="whole">The whole part.</param>
    /// <param name="fraction">The fraction.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("3", "14", "three point one four")]
    [InlineData("", "5", "zero point five")]
    [InlineData("00", "5", "zero zero point five")]
    [InlineData("1", "0", "one point zero")]
    [InlineData("0", "05", "zero point zero five")]
    [InlineData("0", "1234567890123456", "zero point one two three four five six seven eight nine oh one two three four five six")]
    public void NumericReadings_Decimal_WholeAndFraction_ReadsPointAndTheDigits(string whole, string fraction, string expected)
    {
        // Act
        var spoken = NumericReadings.Decimal(whole, fraction);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves a pair is a range by its endpoints: a descending pair is one, a leading zero is none, and a shorthand year end needs a larger end (T-04.9, R35).</summary>
    /// <param name="left">The left group.</param>
    /// <param name="right">The right group.</param>
    /// <param name="expected">Whether the pair is a range.</param>
    [Theory]
    [InlineData("5", "10", true)]
    [InlineData("9", "5", true)]
    [InlineData("102", "98", true)]
    [InlineData("1995", "97", true)]
    [InlineData("1726", "7", true)]
    [InlineData("2008", "09", true)]
    [InlineData("1995", "95", false)]
    [InlineData("1999", "00", false)]
    [InlineData("049", "2", false)]
    [InlineData("01", "02", false)]
    [InlineData("12", "3456", false)]
    [InlineData("10029", "116", false)]
    [InlineData("5495", "22", false)]
    public void NumericReadings_IsRange_Endpoints_DecideTheRange(string left, string right, bool expected)
    {
        // Act
        var range = NumericReadings.IsRange(left, right);

        // Assert
        Assert.Equal(expected, range);
    }

    /// <summary>Proves a pair is read with its connector: years as years, a shorthand end as a year, a contiguous set like identifiers.</summary>
    /// <param name="left">The left group.</param>
    /// <param name="right">The right group.</param>
    /// <param name="connector">The connector.</param>
    /// <param name="contiguous">Whether the pair names a contiguous set.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("5", "10", "to", false, "five to ten")]
    [InlineData("102", "98", "to", false, "one hundred two to ninety eight")]
    [InlineData("1990", "1995", "to", false, "nineteen ninety to nineteen ninety five")]
    [InlineData("1995", "97", "to", false, "nineteen ninety five to ninety seven")]
    [InlineData("2008", "09", "to", false, "two thousand eight to oh nine")]
    [InlineData("1914", "1917", "and", false, "nineteen fourteen and nineteen seventeen")]
    [InlineData("01", "02", "to", false, "zero one to zero two")]
    [InlineData("9", "5", "minus", false, "nine minus five")]
    [InlineData("112", "118", "through", true, "one twelve through one eighteen")]
    [InlineData("10", "20", "through", true, "ten through twenty")]
    public void NumericReadings_NumberPair_TwoGroups_ReadsThemWithTheConnector(string left, string right, string connector, bool contiguous, string expected)
    {
        // Act
        var spoken = NumericReadings.NumberPair(left, right, connector, contiguous);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves single digits joined by dashes are a list.</summary>
    [Fact]
    public void NumericReadings_NumberList_SingleDigits_AreSeparatedByCommas()
    {
        // Act
        var spoken = NumericReadings.NumberList(["1", "2", "3", "4"]);

        // Assert
        Assert.Equal("one, two, three, four", spoken);
    }

    /// <summary>Proves colon groups and a dotted clock time with a meridiem use the same range: 24:30 and 24.30 PM are no times.</summary>
    [Fact]
    public void NumericFacts_TryClockAndDottedClock_Hour24WithMinutes_IsNoTime()
    {
        // Act
        var colon = NumericFacts.TryClock(["24", "30"], out _);
        var midnight = NumericFacts.TryClock(["24", "00"], out var words);
        var aligned = NormalizationHarness.Normalize("Meet at 24.30 PM now.");

        // Assert
        Assert.False(colon);
        Assert.True(midnight);
        Assert.NotEmpty(words);
        Assert.DoesNotContain(aligned.Spans, span => span.Spoken.Contains("twenty four thirty", StringComparison.Ordinal));
    }
}
