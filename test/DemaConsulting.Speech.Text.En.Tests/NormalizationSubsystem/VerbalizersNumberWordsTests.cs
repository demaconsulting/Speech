using System.Globalization;
using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for the number words of <see cref="Verbalizers"/>: cardinals, ordinals, years, decades, decimals and
///     digit sequences, compared against the independent <see cref="ReferenceNumberWords"/> implementation.
/// </summary>
public sealed class VerbalizersNumberWordsTests
{
    /// <summary>Proves every value from 0 to 9999 is spoken exactly as the independent reference speaks it.</summary>
    [Fact]
    public void NumberVerbalizer_Cardinal_EveryValueFrom0To9999_MatchesReference()
    {
        // Act / Assert: with and without leading zeros
        for (var value = 0UL; value <= 9999; value++)
        {
            var expected = ReferenceNumberWords.Cardinal(value);
            Assert.True(expected == Verbalizers.Cardinal(value.ToString(CultureInfo.InvariantCulture)), $"value {value}");
            Assert.True(expected == Verbalizers.Cardinal("000" + value.ToString(CultureInfo.InvariantCulture)), $"padded value {value}");
        }
    }

    /// <summary>Proves ten thousand seeded random values of up to 15 digits are spoken as the reference speaks them.</summary>
    [Fact]
    public void NumberVerbalizer_Cardinal_RandomValuesUpTo15Digits_MatchesReference()
    {
        // Arrange
        var random = new Random(20260801);

        // Act / Assert: the magnitude is drawn first so every length from 1 to 15 digits is well represented
        for (var iteration = 0; iteration < 10_000; iteration++)
        {
            var digits = random.Next(1, 16);
            var value = (ulong)(random.NextInt64(0, 1_000_000_000_000_000L) % (long)Math.Pow(10, digits));
            Assert.True(
                ReferenceNumberWords.Cardinal(value) == Verbalizers.Cardinal(value.ToString(CultureInfo.InvariantCulture)),
                $"value {value}");
        }
    }

    /// <summary>Proves the values on both sides of every scale boundary use the right scale words and skip empty groups.</summary>
    [Fact]
    public void NumberVerbalizer_Cardinal_ScaleBoundaries_UseCorrectScaleWords()
    {
        // Arrange
        (string Digits, string Spoken)[] cases =
        [
            ("999", "nine hundred ninety nine"),
            ("1000", "one thousand"),
            ("1001", "one thousand one"),
            ("999999", "nine hundred ninety nine thousand nine hundred ninety nine"),
            ("1000000", "one million"),
            ("1000001", "one million one"),
            ("1001000", "one million one thousand"),
            ("999999999", "nine hundred ninety nine million nine hundred ninety nine thousand nine hundred ninety nine"),
            ("1000000000", "one billion"),
            ("1000000000000", "one trillion"),
            ("999999999999999", "nine hundred ninety nine trillion nine hundred ninety nine billion nine hundred ninety nine million nine hundred ninety nine thousand nine hundred ninety nine"),
            ("000000", "zero"),
        ];

        // Act / Assert
        foreach (var (digits, spoken) in cases)
        {
            Assert.Equal(spoken, Verbalizers.Cardinal(digits));
        }
    }

    /// <summary>Proves every ordinal from 0 to 9999 is spoken as the independent reference speaks it, and for 1 to 1000 ends the way the written suffix (st, nd, rd, th) says.</summary>
    [Fact]
    public void NumberVerbalizer_Ordinal_EveryValueFrom0To9999_MatchesReference()
    {
        // Act / Assert
        for (var value = 0UL; value <= 9999; value++)
        {
            var ordinal = Verbalizers.Ordinal(value.ToString(CultureInfo.InvariantCulture));
            Assert.True(ReferenceNumberWords.Ordinal(value) == ordinal, $"value {value}");

            if (value is >= 1 and <= 1000)
            {
                var suffix = (value % 100) is >= 11 and <= 13
                    ? "th"
                    : (value % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
                var last = ordinal.Split(' ')[^1];
                var wordSuffix = last switch { "first" => "st", "second" => "nd", "third" => "rd", _ => "th" };
                Assert.True(suffix == wordSuffix, $"value {value}: written suffix {suffix}, ordinal word {last}");
            }
        }
    }

    /// <summary>
    ///     Proves the year reading of a four-digit number is the reference's year words for every value from 1000 to 9999,
    ///     speaks a whole thousand and a thousand plus one to nine from 2000 up as their cardinal, and leaves a value below
    ///     1000 as a cardinal.
    /// </summary>
    [Fact]
    public void NumberVerbalizer_Year_EveryValueFrom1000To9999_MatchesReference()
    {
        // Act / Assert
        for (var value = 1000UL; value <= 9999; value++)
        {
            Assert.True(ReferenceNumberWords.Year(value) == Verbalizers.Year(value.ToString(CultureInfo.InvariantCulture)), $"value {value}");
        }

        Assert.Equal("twenty six thirty nine", Verbalizers.Year("2639"));
        Assert.Equal("forty seven fifteen", Verbalizers.Year("4715"));
        Assert.Equal("two thousand", Verbalizers.Year("2000"));
        Assert.Equal("three thousand eight", Verbalizers.Year("3008"));
        Assert.Equal("ten oh one", Verbalizers.Year("1001"));
        Assert.Equal("nineteen hundred", Verbalizers.Year("1900"));
        Assert.Equal("twenty one hundred", Verbalizers.Year("2100"));
        Assert.Equal("nine hundred ninety nine", Verbalizers.Year("0999"));
        Assert.Throws<ArgumentException>(() => Verbalizers.Year("12345"));
    }

    /// <summary>Proves the decade forms: two-digit decades, century decades, tens and the thousands.</summary>
    [Fact]
    public void NumberVerbalizer_Decade_Forms_AreSpoken()
    {
        // Arrange
        (string Digits, string Spoken)[] cases =
        [
            ("10", "tens"), ("20", "twenties"), ("30", "thirties"), ("40", "forties"), ("50", "fifties"),
            ("60", "sixties"), ("70", "seventies"), ("80", "eighties"), ("90", "nineties"),
            ("1990", "nineteen nineties"), ("1900", "nineteen hundreds"), ("1800", "eighteen hundreds"),
            ("2000", "two thousands"), ("2010", "twenty tens"), ("2090", "twenty nineties"), ("1000", "one thousands"),
            ("1060", "ten sixties"), ("1100", "eleven hundreds"),
        ];

        // Act / Assert
        foreach (var (digits, spoken) in cases)
        {
            Assert.Equal(spoken, Verbalizers.Decade(digits));
        }
    }

    /// <summary>Proves the fraction digits of a decimal are read one by one, zeros included, an empty integer part is just the point, and every digit is spelled in order.</summary>
    [Fact]
    public void NumberVerbalizer_Decimal_FractionDigitsAreSpelledIncludingZeros()
    {
        // Act / Assert
        Assert.Equal("three point one four", Verbalizers.Decimal("3", "14"));
        Assert.Equal("five point zero", Verbalizers.Decimal("5", "0"));
        Assert.Equal("zero point zero five", Verbalizers.Decimal("0", "05"));
        Assert.Equal("point five", Verbalizers.Decimal(string.Empty, "5", leadingPointOnly: true));
        Assert.Equal("zero point five", Verbalizers.Decimal(string.Empty, "5"));
        Assert.Equal("one thousand two hundred point two", Verbalizers.Decimal("1200", "2"));
        Assert.Equal("zero zero seven point five", Verbalizers.Decimal("007", "5"));
        Assert.Equal("three comma one four", Verbalizers.Decimal("3", "14", "comma"));
        Assert.Equal(
            "zero point " + string.Join(' ', Enumerable.Repeat("one", 32)),
            Verbalizers.Decimal("0", new string('1', 32)));
        Assert.Equal("zero one two three four five six seven eight nine", Verbalizers.Digits("0123456789"));
        Assert.Equal("seven", Verbalizers.Digits("7"));
        Assert.Equal(64, Verbalizers.Digits(new string('0', 64)).Split(' ').Length);
    }

    /// <summary>Proves the month names of the data and the day ordinals 1 to 31 are the reference's words.</summary>
    [Fact]
    public void NumberVerbalizer_Calendar_MonthNamesAndDayOrdinals_AreSpoken()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert
        for (var month = 1; month <= 12; month++)
        {
            Assert.Equal(ReferenceNumberWords.Month(month), data.GetMonthName(month));
        }

        for (var day = 1; day <= 31; day++)
        {
            Assert.Equal(
                "June " + ReferenceNumberWords.Ordinal((ulong)day) + " twenty twenty four",
                data.GetMonthName(6) + " " + Verbalizers.Ordinal(day.ToString(CultureInfo.InvariantCulture)) + " " + Verbalizers.Year("2024"));
        }
    }

    /// <summary>Proves the documented worst-case inputs of every reading stay inside the 1,024-character output bound, and no output of any reading contains a digit or leaves the independent reference's closed vocabulary.</summary>
    [Fact]
    public void NumberVerbalizer_WorstCaseInputs_StayWithinOutputBound()
    {
        // Arrange: the longest words repeated at every cap
        var spelled = new string('7', Verbalizers.MaxSpelledDigits);
        var fraction = new string('7', Verbalizers.MaxFractionDigits);
        var longestCardinal = "877877877877877";
        var worstCases = new List<string>
        {
            Verbalizers.Cardinal(longestCardinal),
            Verbalizers.Ordinal(longestCardinal),
            Verbalizers.Digits(spelled),
            Verbalizers.Decimal(longestCardinal, fraction),
            Verbalizers.Decimal("0" + spelled[..63], fraction),
            Verbalizers.Year("1888"),
        };

        // Arrange: a sweep over every reading
        var outputs = new List<string>(worstCases);
        for (var value = 0; value <= 2200; value++)
        {
            var digits = value.ToString(CultureInfo.InvariantCulture);
            outputs.Add(Verbalizers.Cardinal(digits));
            outputs.Add(Verbalizers.Ordinal(digits));
            outputs.Add(Verbalizers.Digits(digits));
            outputs.Add(Verbalizers.Decimal(digits, "05"));
            if (digits.Length == 4)
            {
                outputs.Add(Verbalizers.Year(digits));
            }
        }

        outputs.AddRange(new[] { "10", "20", "90", "1990", "2000", "1900" }.Select(decade => Verbalizers.Decade(decade)));

        // Assert
        Assert.All(worstCases, result => Assert.True(result.Length <= Verbalizers.MaxSpokenLength, $"{result.Length} characters"));
        foreach (var output in outputs)
        {
            Assert.DoesNotContain(output, character => character is >= '0' and <= '9');
            Assert.True(ReferenceNumberWords.IsInVocabulary(output), $"'{output}' leaves the closed vocabulary");
            Assert.Equal(output.Trim(), output);
            Assert.DoesNotContain("  ", output, StringComparison.Ordinal);
        }
    }

    /// <summary>Proves the words never depend on the current culture, including cultures with other digits, other casing rules and other calendars.</summary>
    [Fact]
    public void NumberVerbalizer_UnderForeignCultures_GivesIdenticalWords()
    {
        // Arrange
        static string Sample() => string.Join(
            "|",
            Verbalizers.Cardinal("1234567"),
            Verbalizers.Ordinal("21"),
            Verbalizers.Year("1999"),
            Verbalizers.Decade("1990"),
            Verbalizers.Decimal("3", "14"),
            NormalizationData.Default.GetMonthName(9),
            Verbalizers.Digits("0123456789"));
        var expected = Sample();
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;

        try
        {
            // Act / Assert: Turkish (capital and lowercase I), Arabic, German, Thai and Persian
            foreach (var name in new[] { "tr-TR", "ar-SA", "de-DE", "th-TH", "fa-IR" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);
                CultureInfo.CurrentUICulture = new CultureInfo(name);
                Assert.Equal(expected, Sample());
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    /// <summary>Proves anything that is not ASCII digits, an empty or oversized input, and out-of-range arguments are rejected with an argument exception.</summary>
    [Fact]
    public void NumberVerbalizer_InvalidDigits_ThrowArgumentException()
    {
        // Assert: not ASCII digits (letters, signs, spaces, other scripts, full-width and mathematical digits)
        foreach (var bad in new[] { string.Empty, "12a", "-5", " 5", "5 ", "1,2", "\u0663", "\uFF15", "5\u00B2", "\uD835\uDFD9" })
        {
            Assert.ThrowsAny<ArgumentException>(() => Verbalizers.Cardinal(bad));
            Assert.ThrowsAny<ArgumentException>(() => Verbalizers.Ordinal(bad));
            Assert.ThrowsAny<ArgumentException>(() => Verbalizers.Digits(bad));
        }

        // Assert: beyond the documented limits
        Assert.Throws<ArgumentException>(() => Verbalizers.Cardinal("1000000000000000"));
        Assert.Throws<ArgumentException>(() => Verbalizers.Digits(new string('1', 65)));
        Assert.Throws<ArgumentException>(() => Verbalizers.Decimal("1", string.Empty));
        Assert.Throws<ArgumentException>(() => Verbalizers.Decimal("1", new string('1', 33)));
        Assert.Throws<ArgumentException>(() => Verbalizers.Decimal("1", "x"));

        // Assert: shapes of the other readings
        Assert.Throws<ArgumentException>(() => Verbalizers.Year("19999"));
        Assert.Throws<ArgumentException>(() => Verbalizers.Decade("95"));
        Assert.Throws<ArgumentException>(() => Verbalizers.Decade("00"));
        Assert.Throws<ArgumentException>(() => Verbalizers.Decade("2100"));
    }
}
