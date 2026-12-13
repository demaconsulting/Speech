using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="TechnicalReadings"/>: digit-by-digit reading, versions, IP addresses, phone numbers and the
///     groups of a dashed identifier.
/// </summary>
public sealed class TechnicalReadingsTests
{
    /// <summary>Proves digits of any length are read one by one, in chunks, with one space between words.</summary>
    [Fact]
    public void TechnicalReadings_SpellDigits_MoreThan64Digits_ReadsEveryDigit()
    {
        // Act
        var spoken = TechnicalReadings.SpellDigits(new string('7', 70));

        // Assert
        var words = spoken.Split(' ');
        Assert.Equal(70, words.Length);
        Assert.All(words, word => Assert.Equal("seven", word));
    }

    /// <summary>Proves the groups of a version: one or two digits a number, three a digit and a pair, four a year, a leading zero or five digits one by one (I-19).</summary>
    /// <param name="groups">The groups joined by a dot.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("1.2.3", "one point two point three")]
    [InlineData("2026.12.07", "twenty twenty six point twelve point zero seven")]
    [InlineData("10.0.19045", "ten point zero point one nine oh four five")]
    [InlineData("1.2.3.1900", "one point two point three point nineteen hundred")]
    [InlineData("1.234.5678", "one point two thirty four point fifty six seventy eight")]
    [InlineData("07.12.0999", "zero seven point twelve point zero nine nine nine")]
    [InlineData(".5.3", "zero point five point three")]
    public void TechnicalReadings_Version_Groups_AreReadByTheirLength(string groups, string expected)
    {
        // Act
        var spoken = TechnicalReadings.Version(groups.Split('.'), " point ");

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves the octets of an IP address: short groups and round hundreds as numbers, other three digits one by one (I-20, Q7).</summary>
    /// <param name="groups">The octets joined by a dot.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("192.168.0.1", "one nine two dot one six eight dot zero dot one")]
    [InlineData("10.100.108.4", "ten dot one hundred dot one oh eight dot four")]
    [InlineData("256.1.1.1", "two five six dot one dot one dot one")]
    [InlineData("10.20.30.40", "ten dot twenty dot thirty dot forty")]
    public void TechnicalReadings_IpAddress_Octets_AreReadAtTheirShortestReading(string groups, string expected)
    {
        // Act
        var spoken = TechnicalReadings.IpAddress(groups.Split('.'));

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves the phone shapes: 3-4, 3-3-4, 1-3-3-4, three or more short groups after a plus; ranges and longer groups are none (T-04.3).</summary>
    /// <param name="groups">The groups joined by a dash.</param>
    /// <param name="prefix">The sign before the first group, or a space for none.</param>
    /// <param name="expected">Whether the groups have a phone shape.</param>
    [Theory]
    [InlineData("555-1234", ' ', true)]
    [InlineData("555-123-4567", ' ', true)]
    [InlineData("1-800-555-1234", ' ', true)]
    [InlineData("44-20-7946-0958", '+', true)]
    [InlineData("1-2", '+', false)]
    [InlineData("5-10", ' ', false)]
    [InlineData("12345-6789", ' ', false)]
    [InlineData("555-12-3456", ' ', false)]
    [InlineData("555-1234", '-', false)]
    public void TechnicalReadings_IsPhoneShape_Groups_AreAPhoneByTheirLengths(string groups, char prefix, bool expected)
    {
        // Act
        var phone = TechnicalReadings.IsPhoneShape(groups.Split('-'), prefix == ' ' ? '\0' : prefix);

        // Assert
        Assert.Equal(expected, phone);
    }

    /// <summary>Proves a phone number is read in groups with pauses, a toll-free code as listed, a leading zero as oh and a plus as "plus" (I-21, Q23).</summary>
    /// <param name="groups">The groups joined by a dash.</param>
    /// <param name="plus">Whether a plus sign starts the number.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("555-0147", false, "five five five, oh one four seven")]
    [InlineData("1-800-555-1234", false, "one eight hundred, five five five, one two three four")]
    [InlineData("1-234-567-8901", false, "one, two three four, five six seven, eight nine oh one")]
    [InlineData("1-234-567-8901", true, "plus one, two three four, five six seven, eight nine oh one")]
    [InlineData("555-014-7000", false, "five five five, oh one four, seven zero zero zero")]
    public void TechnicalReadings_Phone_Groups_AreReadWithPauses(string groups, bool plus, string expected)
    {
        // Act
        var spoken = TechnicalReadings.Phone(groups.Split('-'), plus, NormalizationData.Default);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves the groups of a dashed identifier are read by their length with "dash" between them, and a familiar pattern with pauses (I-22).</summary>
    [Fact]
    public void TechnicalReadings_DashedGroupsAndPausedGroups_ReadTheGroups()
    {
        // Act
        var dashed = TechnicalReadings.DashedGroups(["5495", "22"]);
        var leadingZero = TechnicalReadings.DashedGroups(["049", "2"]);
        var unreadablePair = TechnicalReadings.DashedGroups(["12", "3456"]);
        var paused = TechnicalReadings.PausedGroups(["123", "45", "6789"]);

        // Assert
        Assert.Equal("five four nine five dash twenty two", dashed);
        Assert.Equal("zero four nine dash two", leadingZero);
        Assert.Equal("twelve dash three four five six", unreadablePair);
        Assert.Equal("one two three, four five, six seven eight nine", paused);
    }

    /// <summary>Proves the ISBN shape (ten or thirteen digits in four or more groups) and the shape string of digit groups.</summary>
    [Fact]
    public void TechnicalReadings_IsIsbnAndShapeOf_DigitGroups_AreRecognized()
    {
        // Act / Assert
        Assert.True(TechnicalReadings.IsIsbn(["978", "3", "16", "148410", "0"]));
        Assert.True(TechnicalReadings.IsIsbn(["0", "306", "40615", "2"]));
        Assert.False(TechnicalReadings.IsIsbn(["12", "34", "56", "78"]));
        Assert.False(TechnicalReadings.IsIsbn(["978", "3", "16"]));
        Assert.Equal("334", TechnicalReadings.ShapeOf(["555", "123", "4567"]));
        Assert.Equal("9", TechnicalReadings.ShapeOf(["12345678901"]));
    }
}
