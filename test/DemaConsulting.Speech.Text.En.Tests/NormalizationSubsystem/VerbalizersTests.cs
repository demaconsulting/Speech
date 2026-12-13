using DemaConsulting.Speech.Text.En.NormalizationSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="Verbalizers"/>: the shared ways of speaking digits (the one zero rule), pairs, years,
///     ordinals, decimals, fractions, money, units, letters, separators and the sentence-initial capital. The expected
///     values are the decisions of <c>data/normalization-examples/CONVENTIONS.md</c> and the ideals of its corpus.
/// </summary>
public sealed class VerbalizersTests
{
    /// <summary>Proves the zero rule: a single zero among other digits is oh, a repeated zero, a leading zero and a lone zero are zero (I-60, Q8b, R25).</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="expected">The spoken words.</param>
    [Theory]
    [InlineData("90210", "nine oh two one oh")]
    [InlineData("3007", "three zero zero seven")]
    [InlineData("305", "three oh five")]
    [InlineData("404", "four oh four")]
    [InlineData("04", "zero four")]
    [InlineData("0", "zero")]
    [InlineData("100", "one zero zero")]
    [InlineData("007", "zero zero seven")]
    [InlineData("1050", "one oh five oh")]
    public void Verbalizers_Digits_ZeroRule_SpeaksOhOnlyForASingleInnerZero(string digits, string expected)
    {
        // Act
        var spoken = Verbalizers.Digits(digits);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves a single zero that starts a phone group is oh when asked (0199 in a phone number, I-60).</summary>
    [Fact]
    public void Verbalizers_Digits_LeadingZeroIsOh_SpeaksOhForTheStartOfAPhoneGroup()
    {
        // Act / Assert
        Assert.Equal("oh one nine nine", Verbalizers.Digits("0199", leadingZeroIsOh: true));
        Assert.Equal("zero zero one", Verbalizers.Digits("001", leadingZeroIsOh: true));
    }

    /// <summary>Proves digits that are empty, not ASCII digits or longer than 64 are rejected.</summary>
    [Fact]
    public void Verbalizers_Digits_MalformedInput_ThrowsArgumentException()
    {
        // Act / Assert
        Assert.Throws<ArgumentException>(() => Verbalizers.Digits(string.Empty));
        Assert.Throws<ArgumentException>(() => Verbalizers.Digits("12a"));
        Assert.Throws<ArgumentException>(() => Verbalizers.Digits(new string('7', 65)));
    }

    /// <summary>Proves pairs, a digit and a pair, round hundreds and round thousands (I-61, Q5, Q8, Q26).</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="expected">The spoken words.</param>
    [Theory]
    [InlineData("128", "one twenty eight")]
    [InlineData("305", "three oh five")]
    [InlineData("404", "four oh four")]
    [InlineData("200", "two hundred")]
    [InlineData("45", "forty five")]
    [InlineData("05", "oh five")]
    [InlineData("1234", "twelve thirty four")]
    [InlineData("1205", "twelve oh five")]
    [InlineData("1500", "fifteen hundred")]
    [InlineData("1000", "one thousand")]
    [InlineData("3000", "three thousand")]
    public void Verbalizers_Grouped_TwoToFourDigits_SpeaksPairs(string digits, string expected)
    {
        // Act
        var spoken = Verbalizers.Grouped(digits);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves a grouped reading of one or five digits is rejected.</summary>
    [Fact]
    public void Verbalizers_Grouped_WrongLength_ThrowsArgumentException()
    {
        // Act / Assert
        Assert.Throws<ArgumentException>(() => Verbalizers.Grouped("5"));
        Assert.Throws<ArgumentException>(() => Verbalizers.Grouped("12345"));
    }

    /// <summary>Proves four identifier digits are pairs when no pair starts with 0 and the pairs are no longer to say than the digits, otherwise digits (T-02.4, L-22, Q5).</summary>
    /// <param name="digits">The four digits.</param>
    /// <param name="expected">The spoken words.</param>
    [Theory]
    [InlineData("4090", "forty ninety")]
    [InlineData("8080", "eighty eighty")]
    [InlineData("1234", "twelve thirty four")]
    [InlineData("1040", "ten forty")]
    [InlineData("1990", "nineteen ninety")]
    [InlineData("3007", "three zero zero seven")]
    [InlineData("2048", "two oh four eight")]
    [InlineData("8446", "eight four four six")]
    public void Verbalizers_FourDigitIdentifier_SpeaksPairsOrDigitsBySyllables(string digits, string expected)
    {
        // Act
        var spoken = Verbalizers.FourDigitIdentifier(digits);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves years: pairs, oh, hundred, two thousand for 2000 to 2009, abbreviated years and three-digit years (I-62, Q11, Q20).</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="expected">The spoken words.</param>
    [Theory]
    [InlineData("1905", "nineteen oh five")]
    [InlineData("1900", "nineteen hundred")]
    [InlineData("1066", "ten sixty six")]
    [InlineData("1999", "nineteen ninety nine")]
    [InlineData("2000", "two thousand")]
    [InlineData("2005", "two thousand five")]
    [InlineData("2009", "two thousand nine")]
    [InlineData("2010", "twenty ten")]
    [InlineData("2026", "twenty twenty six")]
    [InlineData("2100", "twenty one hundred")]
    [InlineData("999", "nine ninety nine")]
    [InlineData("05", "oh five")]
    [InlineData("26", "twenty six")]
    public void Verbalizers_Year_SpeaksTheAmericanYear(string digits, string expected)
    {
        // Act
        var spoken = Verbalizers.Year(digits);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves decades are plurals of the year (R29): the 1990s are the nineteen nineties.</summary>
    /// <param name="digits">The decade digits.</param>
    /// <param name="expected">The spoken words.</param>
    [Theory]
    [InlineData("1990", "nineteen nineties")]
    [InlineData("90", "nineties")]
    [InlineData("2000", "two thousands")]
    [InlineData("2010", "twenty tens")]
    public void Verbalizers_Decade_SpeaksThePluralDecade(string digits, string expected)
    {
        // Act
        var spoken = Verbalizers.Decade(digits);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves cardinals have no "and", and ordinals turn the last word into its ordinal (I-59, I-63, R50).</summary>
    [Fact]
    public void Verbalizers_CardinalAndOrdinal_SpeakAmericanWords()
    {
        // Act / Assert
        Assert.Equal("one thousand two hundred thirty four", Verbalizers.Cardinal("1234"));
        Assert.Equal("zero", Verbalizers.Cardinal("0"));
        Assert.Equal("forty two", Verbalizers.Cardinal(42L));
        Assert.Equal("first", Verbalizers.Ordinal("1"));
        Assert.Equal("first", Verbalizers.Ordinal("01"));
        Assert.Equal("twelfth", Verbalizers.Ordinal("12"));
        Assert.Equal("twenty third", Verbalizers.Ordinal("23"));
        Assert.Equal("fortieth", Verbalizers.Ordinal("40"));
        Assert.Equal("one hundredth", Verbalizers.Ordinal("100"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Verbalizers.Cardinal(-1L));
    }

    /// <summary>Proves decimals read the fraction digit by digit, a missing integer part is zero, a comma decimal says comma and a batting average says point three hundred (I-64, Q19, R36).</summary>
    [Fact]
    public void Verbalizers_Decimal_SpeaksPointDigitsAndTheSpecialForms()
    {
        // Act / Assert
        Assert.Equal("three point one four", Verbalizers.Decimal("3", "14"));
        Assert.Equal("zero point five", Verbalizers.Decimal(string.Empty, "5"));
        Assert.Equal("one point zero", Verbalizers.Decimal("1", "0"));
        Assert.Equal("zero point zero five", Verbalizers.Decimal("0", "05"));
        Assert.Equal("three comma one four", Verbalizers.Decimal("3", "14", "comma"));
        Assert.Equal("point five", Verbalizers.Decimal(string.Empty, "5", leadingPointOnly: true));
        Assert.Equal("point three hundred", Verbalizers.BattingAverage("300"));
        Assert.Throws<ArgumentException>(() => Verbalizers.Decimal("3", string.Empty));
    }

    /// <summary>Proves fractions: named denominators with a numerator below 20, a half in a mixed number, and "over" otherwise (I-33, Q10, R18).</summary>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator.</param>
    /// <param name="mixed">Whether the fraction follows a whole number.</param>
    /// <param name="expected">The spoken words.</param>
    [Theory]
    [InlineData(1, 2, false, "one half")]
    [InlineData(1, 2, true, "a half")]
    [InlineData(3, 4, false, "three quarters")]
    [InlineData(3, 4, true, "three quarters")]
    [InlineData(5, 16, false, "five sixteenths")]
    [InlineData(1, 100, false, "one hundredth")]
    [InlineData(22, 7, false, "twenty two over seven")]
    [InlineData(3, 17, false, "three over seventeen")]
    [InlineData(25, 4, false, "twenty five over four")]
    public void Verbalizers_Fraction_NamesTheDenominatorOrSaysOver(int numerator, int denominator, bool mixed, string expected)
    {
        // Act
        var spoken = Verbalizers.Fraction(numerator, denominator, NormalizationData.Default, mixed);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves money: dollars and cents, the short pound form, a currency without a minor unit, and the singular for exactly one (I-29, Q25).</summary>
    /// <param name="sign">The currency sign.</param>
    /// <param name="whole">The whole digits.</param>
    /// <param name="cents">The minor digits.</param>
    /// <param name="expected">The spoken words.</param>
    [Theory]
    [InlineData("$", "5", "50", "five dollars and fifty cents")]
    [InlineData("$", "5", "", "five dollars")]
    [InlineData("$", "1", "", "one dollar")]
    [InlineData("$", "0", "50", "fifty cents")]
    [InlineData("$", "1", "01", "one dollar and one cent")]
    [InlineData("$", "5", "00", "five dollars")]
    [InlineData("\u00A3", "5", "50", "five pounds fifty")]
    [InlineData("\u00A3", "5", "05", "five pounds oh five")]
    [InlineData("\u00A3", "0", "50", "fifty pence")]
    [InlineData("\u00A5", "500", "", "five hundred yen")]
    public void Verbalizers_Currency_SpeaksMajorAndMinorUnits(string sign, string whole, string cents, string expected)
    {
        // Arrange
        Assert.True(NormalizationData.Default.TryGetCurrency(sign, out var currency));

        // Act
        var spoken = Verbalizers.Currency(currency, whole, cents);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves a unit is singular for exactly one and before a noun, and plural otherwise, including 1.0 (I-11, Q21).</summary>
    [Fact]
    public void Verbalizers_Unit_IsSingularForExactlyOneOrBeforeANoun()
    {
        // Arrange
        Assert.True(NormalizationData.Default.TryGetUnit("km", out var kilometer));

        // Act / Assert
        Assert.Equal("kilometer", Verbalizers.Unit(kilometer, "1"));
        Assert.Equal("kilometers", Verbalizers.Unit(kilometer, "5"));
        Assert.Equal("kilometers", Verbalizers.Unit(kilometer, "1.0"));
        Assert.Equal("kilometers", Verbalizers.Unit(kilometer, "0"));
        Assert.Equal("kilometer", Verbalizers.Unit(kilometer, "10", attributive: true));
    }

    /// <summary>Proves letters are spelled as spaced capitals, the shape of a spelled span (I-65, A11).</summary>
    [Fact]
    public void Verbalizers_Letters_SpellsSpacedCapitals()
    {
        // Act / Assert
        Assert.Equal("F B I", Verbalizers.Letters("FBI"));
        Assert.Equal("P M", Verbalizers.Letters("pm"));
        Assert.Equal("A", Verbalizers.Letters("a"));
        Assert.True(SpelledGrammar.IsLetterSequence(Verbalizers.Letters("NASA")));
        Assert.Throws<ArgumentException>(() => Verbalizers.Letters(string.Empty));
        Assert.Throws<ArgumentException>(() => Verbalizers.Letters("A1"));
    }

    /// <summary>Proves separators have their spoken names from the data, by dialect, and an unknown character has none (I-66, L-11).</summary>
    [Fact]
    public void Verbalizers_Separator_SpeaksTheNameFromTheDataByDialect()
    {
        // Arrange
        var data = NormalizationData.Default;

        // Act / Assert
        Assert.Equal("dot", Verbalizers.Separator('.', SeparatorDialect.Any, data));
        Assert.Equal("slash", Verbalizers.Separator('/', SeparatorDialect.Code, data));
        Assert.Equal("and", Verbalizers.Separator('&', SeparatorDialect.Url, data));
        Assert.Equal("ampersand", Verbalizers.Separator('&', SeparatorDialect.Any, data));
        Assert.Null(Verbalizers.Separator('\u2603', SeparatorDialect.Any, data));
    }

    /// <summary>Proves the sentence-initial capital changes only the first letter and leaves a leading padding space and an already capital word alone (I-67, R44).</summary>
    [Fact]
    public void Verbalizers_CapitalizeFirst_ChangesOnlyTheFirstLetter()
    {
        // Act / Assert
        Assert.Equal("Five people", Verbalizers.CapitalizeFirst("five people"));
        Assert.Equal(" Five", Verbalizers.CapitalizeFirst(" five"));
        Assert.Equal("World War two", Verbalizers.CapitalizeFirst("World War two"));
        Assert.Equal(string.Empty, Verbalizers.CapitalizeFirst(string.Empty));
        Assert.Equal(" ", Verbalizers.CapitalizeFirst(" "));
    }

    /// <summary>Proves the syllable arithmetic of L-22: digit words are one syllable except zero and seven, teens and tens words are two, eleven is three, twelve one and hundred and thousand two.</summary>
    /// <param name="words">The spoken number words.</param>
    /// <param name="expected">The number of syllables.</param>
    [Theory]
    [InlineData("one two three four", 4)]
    [InlineData("zero", 2)]
    [InlineData("seven", 2)]
    [InlineData("eleven", 3)]
    [InlineData("twelve", 1)]
    [InlineData("thirteen", 2)]
    [InlineData("twenty five", 3)]
    [InlineData("one hundred", 3)]
    [InlineData("two thousand", 3)]
    [InlineData("", 0)]
    public void Verbalizers_Syllables_CountsTheWordsByL22(string words, int expected)
    {
        // Act
        var syllables = Verbalizers.Syllables(words);

        // Assert
        Assert.Equal(expected, syllables);
    }

    /// <summary>Renders the parts of a letter-run split as <c>start+length:spoken</c>, a spelled part followed by <c>*</c>, joined with spaces.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The rendering.</returns>
    private static string Describe(IEnumerable<(int Start, int Length, string Spoken, bool Spelled)> parts) =>
        string.Join(' ', parts.Select(part => $"{part.Start}+{part.Length}:{part.Spoken}{(part.Spelled ? "*" : string.Empty)}"));

    /// <summary>Proves a replacement that mixes words with single capital letters is split into spelled letter runs over the letters of the source and word parts over the source between them.</summary>
    /// <param name="source">The source text of the span.</param>
    /// <param name="spoken">The replacement.</param>
    /// <param name="expected">The rendered parts.</param>
    [Theory]
    [InlineData("Q&A", "Q and A", "0+1:Q* 1+1:and 2+1:A*")]
    [InlineData("5pm", "five P M", "0+1:five 1+2:P M*")]
    [InlineData("AT&T's", "A T and T's", "0+2:A T* 2+4:and T's")]
    public void Verbalizers_SplitLetterRuns_LettersAmongWords_SplitsIntoSpelledAndWordParts(string source, string spoken, string expected)
    {
        // Act
        var parts = Verbalizers.SplitLetterRuns(source, spoken);

        // Assert
        Assert.NotNull(parts);
        Assert.Equal(expected, Describe(parts));
    }

    /// <summary>Proves there is nothing to split, so the result is <see langword="null"/>, when the replacement has no letter run, only one letter run, or a letter run that does not align with the letters of the source.</summary>
    /// <param name="source">The source text of the span.</param>
    /// <param name="spoken">The replacement.</param>
    [Theory]
    [InlineData("5%", "five percent")]
    [InlineData("FBI", "F B I")]
    [InlineData("Q&A", "Q and B")]
    [InlineData("Q&A", "Q A")]
    public void Verbalizers_SplitLetterRuns_NoRunOrMisalignedRun_ReturnsNull(string source, string spoken)
    {
        // Act
        var parts = Verbalizers.SplitLetterRuns(source, spoken);

        // Assert
        Assert.Null(parts);
    }
}
