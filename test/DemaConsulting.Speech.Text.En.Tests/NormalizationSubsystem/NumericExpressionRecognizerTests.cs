using System.Globalization;
using System.Text.RegularExpressions;
using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="NumericExpressionRecognizer"/>: what each token of a numeric
///     expression is spoken as, the shapes of the spans, the limits, and the tokens it must
///     leave alone. The tokens are the real tokenizer's, exactly as the normalizer sees them.
/// </summary>
public sealed class NumericExpressionRecognizerTests
{
    /// <summary>The closed shape of the words a numeric span may speak: letters, single spaces and an apostrophe, never a digit.</summary>
    private static readonly Regex SpokenShape = new("^[A-Za-z' ]+$", RegexOptions.CultureInvariant);

    /// <summary>
    ///     Runs the recognizer at one token of a text, tokenized by the real tokenizer.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The token index.</param>
    /// <param name="match">The match when the result is <see langword="true"/>.</param>
    /// <returns>Whether the token starts a numeric expression.</returns>
    private static bool Try(string text, int index, out NumericMatch match) =>
        NumericExpressionRecognizer.TryRecognize(text, NormalizationHarness.Tokenize(text), index, DateFieldOrder.MonthFirst, out match);

    /// <summary>
    ///     Runs the recognizer over a text taken as one single token, bypassing the tokenizer, so a shape such as
    ///     <c>1.2.3.</c> is judged whole instead of being split into a number and a period.
    /// </summary>
    /// <param name="token">The text of the token.</param>
    /// <param name="match">The match when the result is <see langword="true"/>.</param>
    /// <returns>Whether the token starts a numeric expression.</returns>
    private static bool TryToken(string token, out NumericMatch match) =>
        NumericExpressionRecognizer.TryRecognize(token, [new NormalizationToken(0, token.Length, true)], 0, DateFieldOrder.MonthFirst, out match);

    /// <summary>
    ///     Describes the spans of a match over a text taken as one single token (no tokenizer) as their spoken words joined by a bar.
    /// </summary>
    /// <param name="token">The text of the token.</param>
    /// <returns>The spoken words of every span joined by <c>|</c>; <see langword="null"/> when the token is not numeric.</returns>
    private static string? SpokenAtToken(string token)
    {
        if (!TryToken(token, out var match))
        {
            return null;
        }

        return string.Join('|', Enumerable.Range(0, match.SpanCount).Select(i => match[i].Spoken));
    }

    /// <summary>
    ///     Proves a glued measure is a token of a number and a unit that the numeric rules read as a measure, over the units
    ///     of the tables and the meter, with separators and decimals, and that a spelled capital, a letter that is not a
    ///     unit, a plain number, a word, a spaced measure and an over-long token are not.
    ///     Origin: Listening batch 122 (finding L122-17); every example here is authored for the test.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_IsGluedMeasure_NumberWithAUnit_IsAMeasure()
    {
        // Assert: a number with a glued unit
        foreach (var measure in new[] { "10m", "5kg", "3ft", "2.5cm", "1,000m", "10km", "72\u00B0F", "5in", "9MB", "30mph" })
        {
            Assert.True(NumericExpressionRecognizer.IsGluedMeasure(measure), measure);
        }

        // Assert: not a measure
        foreach (var other in new[] { "5K", "10", "10x", "m", "kg", "10apples", "5s", "x10", "10m5", "", "1", new string('1', 200) + "m", "5 m" })
        {
            Assert.False(NumericExpressionRecognizer.IsGluedMeasure(other), other);
        }
    }

    /// <summary>
    ///     Describes the spans of a match as their spoken words joined by a bar.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The token index.</param>
    /// <returns>The spoken words of every span joined by <c>|</c>; <see langword="null"/> when the token is not numeric.</returns>
    private static string? SpokenAt(string text, int index)
    {
        if (!Try(text, index, out var match))
        {
            return null;
        }

        return string.Join('|', Enumerable.Range(0, match.SpanCount).Select(i => match[i].Spoken));
    }

    /// <summary>
    ///     Describes the spans of a match over hand-built tokens (no tokenizer) as their spoken words joined by a bar.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="tokens">The hand-built tokens.</param>
    /// <param name="index">The token index.</param>
    /// <returns>The spoken words of every span joined by <c>|</c>; <see langword="null"/> when the token is not numeric.</returns>
    private static string? SpokenAtTokens(string text, NormalizationToken[] tokens, int index)
    {
        if (!NumericExpressionRecognizer.TryRecognize(text, tokens, index, DateFieldOrder.MonthFirst, out var match))
        {
            return null;
        }

        return string.Join('|', Enumerable.Range(0, match.SpanCount).Select(i => match[i].Spoken));
    }

    /// <summary>
    ///     Tells whether any token of a text (tokenized by the real tokenizer) is read with the given spoken words.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The spoken words to look for.</param>
    /// <returns><see langword="true"/> when some token's reading equals <paramref name="spoken"/>.</returns>
    private static bool AnyTokenSpeaks(string text, string spoken) =>
        Enumerable.Range(0, NormalizationHarness.Tokenize(text).Length).Any(i => SpokenAt(text, i) == spoken);

    /// <summary>Proves plain numbers are read by their shape: integers, signs, decimals, thousands and leading points (the full range of values is the golden file's).</summary>
    /// <param name="text">The token.</param>
    /// <param name="spoken">The expected words.</param>
    [Theory]
    [InlineData("42", "forty two")]
    [InlineData("1,234", "one thousand two hundred thirty four")]
    [InlineData("-3.5", "minus three point five")]
    [InlineData(".5", "point five")]
    public void NumericExpressionRecognizer_PlainNumbers_AreReadByShape(string text, string spoken)
    {
        // Act
        var recognized = Try(text, 0, out var match);

        // Assert
        Assert.True(recognized);
        Assert.Equal(1, match.SpanCount);
        Assert.Equal(spoken, match[0].Spoken);
        Assert.Equal(NormalizationKind.Number, match[0].Kind);
        Assert.Equal(0, match[0].Start);
        Assert.Equal(text.Length, match[0].Length);
        Assert.Equal(1, match.TokensConsumed);
        Assert.False(match.Fallback);
    }

    /// <summary>Proves thousands separators must be exactly en-US: any other grouping is left as written and counted, never guessed.</summary>
    [Fact]
    public void NumericExpressionRecognizer_ThousandsSeparators_MustBeExactlyGrouped()
    {
        // Assert: valid groupings are read
        foreach (var valid in new[] { "1,000", "12,345", "123,456", "1,234,567", "999,999,999", "1,000.5" })
        {
            Assert.True(Try(valid, 0, out var good), valid);
            Assert.Equal(1, good.SpanCount);
            Assert.False(good.Fallback);
        }

        // Assert: every other comma or period grouping is left as written and counted as a fallback
        foreach (var invalid in new[] { "1,23", "12,34,567", "1,2,3", "1.234,5", "1,0000", "0,123", "01,234", "1,234,56", "1,234.5,6" })
        {
            Assert.True(Try(invalid, 0, out var bad), invalid);
            Assert.Equal(0, bad.SpanCount);
            Assert.True(bad.Fallback, invalid);
            Assert.Equal(1, bad.TokensConsumed);
        }
    }

    /// <summary>Proves a number that starts with a zero (and has more than one digit) is an identifier read digit by digit, never a fallback.</summary>
    [Fact]
    public void NumericExpressionRecognizer_LeadingZeros_AreReadDigitByDigit()
    {
        // Act / Assert
        Assert.Equal("zero zero seven", SpokenAt("007", 0));
        Assert.Equal("zero zero", SpokenAt("00", 0));
        Assert.Equal("zero one two three", SpokenAt("0123", 0));
        Assert.Equal("zero", SpokenAt("0", 0));
        Assert.Equal("zero zero point five", SpokenAt("00.5", 0));
        Assert.False(Try("007", 0, out var match) && match.Fallback);
        Assert.True(Try("0" + new string('1', 64), 0, out var tooLong));
        Assert.Equal(0, tooLong.SpanCount);
        Assert.True(tooLong.Fallback);
    }

    /// <summary>Proves an ordinal needs the suffix that belongs to its number, in either case, and a leading zero is no ordinal.</summary>
    [Fact]
    public void NumericExpressionRecognizer_Ordinals_RequireMatchingSuffix()
    {
        // Assert: right suffix
        Assert.Equal("first", SpokenAt("1st", 0));
        Assert.Equal("second", SpokenAt("2nd", 0));
        Assert.Equal("third", SpokenAt("3rd", 0));
        Assert.Equal("eleventh", SpokenAt("11th", 0));
        Assert.Equal("twenty second", SpokenAt("22nd", 0));
        Assert.Equal("one thousandth", SpokenAt("1,000th", 0));
        Assert.Equal("first", SpokenAt("1ST", 0));
        Assert.Equal("one hundred twelfth", SpokenAt("112TH", 0));

        // Assert: wrong suffix, leading zero, signs and decimals are identity without a fallback
        foreach (var identity in new[] { "1th", "2st", "3nd", "11st", "12nd", "13rd", "01st", "-1st", "1.5th", "21th" })
        {
            Assert.False(Try(identity, 0, out _), identity);
        }

        // Assert: beyond 15 digits is a fallback
        Assert.True(Try("1234567890123456th", 0, out var tooLong));
        Assert.True(tooLong.Fallback);
        Assert.Equal(0, tooLong.SpanCount);
    }

    /// <summary>Proves decades are recognized for tens and hundreds only, in both apostrophe styles, and nothing else ending in s is a decade.</summary>
    [Fact]
    public void NumericExpressionRecognizer_Decades_AreRecognizedOnlyForTensAndHundreds()
    {
        // Assert: recognized
        Assert.Equal("nineteen nineties", SpokenAt("1990s", 0));
        Assert.Equal("nineties", SpokenAt("90s", 0));
        Assert.Equal("nineteen hundreds", SpokenAt("1900s", 0));
        Assert.Equal("two thousands", SpokenAt("2000s", 0));
        Assert.Equal("twenty tens", SpokenAt("2010s", 0));
        Assert.Equal("nineteen nineties", SpokenAt("1990's", 0));
        Assert.Equal("nineties", SpokenAt("90\u2019s", 0));
        Assert.Equal("tens", SpokenAt("10s", 0));

        // Assert: identity
        foreach (var identity in new[] { "5s", "05s", "00s", "10000s", "1995s", "195s", "2100s", "999s", "1,990s", "-90s", "1.0s" })
        {
            Assert.False(Try(identity, 0, out _), identity);
        }
    }

    /// <summary>Proves a lone apostrophe and the decade token after it are one span over both adjacent tokens, and only when the apostrophe opens a word.</summary>
    [Fact]
    public void NumericExpressionRecognizer_ApostropheDecade_SpansBothAdjacentTokens()
    {
        // Arrange: the real tokenizer splits the apostrophe from the decade
        foreach (var apostrophe in new[] { "'", "\u2019", "\u2018" })
        {
            var text = $"the {apostrophe}90s";

            // Act
            var recognized = Try(text, 1, out var match);

            // Assert: one span, covering both tokens
            Assert.True(recognized, apostrophe);
            Assert.Equal(1, match.SpanCount);
            Assert.Equal(2, match.TokensConsumed);
            Assert.Equal(4, match[0].Start);
            Assert.Equal(4, match[0].Length);
            Assert.Equal("nineties", match[0].Spoken);
        }

        // Assert: after a letter or digit it is not a decade; hand-built tokens, as the tokenizer would keep rock'90s whole
        NormalizationToken[] tokens = [new(0, 4, true), new(4, 1, false), new(5, 3, false)];
        Assert.False(NumericExpressionRecognizer.TryRecognize("rock'90s", tokens, 1, out _));

        // Assert: not a decade token after it, or no token at all
        Assert.False(Try("the '95s", 1, out _));
        Assert.False(Try("the '", 1, out _));
        Assert.False(Try("the ' 90s", 1, out _));
    }

    /// <summary>Proves each documented cue decides between a year and a cardinal for a four-digit number.</summary>
    [Fact]
    public void NumericExpressionRecognizer_Year_CueTable_DecidesYearOrCardinal()
    {
        // Arrange: (text, index of the number, expected words, expected ambiguity)
        (string Text, int Index, string Spoken)[] cases =
        [
            ("in 1999", 1, "nineteen ninety nine"),
            ("since 1999", 1, "nineteen ninety nine"),
            ("until 1999", 1, "nineteen ninety nine"),
            ("till 1999", 1, "nineteen ninety nine"),
            ("by 1999", 1, "nineteen ninety nine"),
            ("during 1999", 1, "nineteen ninety nine"),
            ("circa 1999", 1, "nineteen ninety nine"),
            ("before 1999", 1, "nineteen ninety nine"),
            ("after 1999", 1, "nineteen ninety nine"),
            ("year 1999", 1, "nineteen ninety nine"),
            ("IN 1999", 1, "nineteen ninety nine"),
            ("in 1066", 1, "ten sixty six"),
            ("1066 AD", 0, "ten sixty six"),
            ("1999 BCE", 0, "nineteen ninety nine"),
            ("over 1999", 1, "one thousand nine hundred ninety nine"),
            ("nearly 1999", 1, "one thousand nine hundred ninety nine"),
            ("only 1999", 1, "one thousand nine hundred ninety nine"),
            ("than 1999", 1, "one thousand nine hundred ninety nine"),
            ("1999 people", 0, "one thousand nine hundred ninety nine"),
            ("1999 dollars", 0, "one thousand nine hundred ninety nine"),
            ("1999 years", 0, "one thousand nine hundred ninety nine"),
            ("1999 kg", 0, "one thousand nine hundred ninety nine|kilograms"),
            ("1999 %", 0, "one thousand nine hundred ninety nine|percent"),
            ("1999 USD", 0, "one thousand nine hundred ninety nine|dollars"),
            ("1999 million", 0, "one thousand nine hundred ninety nine"),
            ("in 1999 people", 1, "nineteen ninety nine"),
        ];

        // Act / Assert: a cue never counts as ambiguous
        foreach (var (text, index, spoken) in cases)
        {
            Assert.True(Try(text, index, out var match), text);
            Assert.Equal(spoken, string.Join('|', Enumerable.Range(0, match.SpanCount).Select(i => match[i].Spoken)));
            Assert.False(match.Ambiguous, text);
        }
    }

    /// <summary>
    ///     Proves an approximator (about, around, approximately, roughly) does not decide between a year and a quantity:
    ///     what follows the number does. With no counted noun, unit, percent sign or magnitude after it the number gets
    ///     the default (a year from 1100, counted as a guess where the readings differ); with one it is a cardinal; the
    ///     quantifiers (over, under, nearly, only, than) still decide a quantity and the year cues still decide a year.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice=am_adam, flags-7 row 5 (<c>right around 1989</c>).
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_Year_Approximator_LeavesTheDecisionToTheFollowingContext()
    {
        // Arrange: (text, index of the number, expected words, expected ambiguity)
        (string Text, int Index, string Spoken, bool Ambiguous)[] cases =
        [
            ("about 1999", 1, "nineteen ninety nine", true),
            ("around 1999", 1, "nineteen ninety nine", true),
            ("approximately 1850", 1, "eighteen fifty", true),
            ("roughly 1500", 1, "fifteen hundred", true),
            ("Right around 1989,", 2, "nineteen eighty nine", true),
            ("around 1066", 1, "one thousand sixty six", true),
            ("about 2000", 1, "two thousand", false),
            ("about 1500 people", 1, "one thousand five hundred", false),
            ("around 1989 people", 1, "one thousand nine hundred eighty nine", false),
            ("approximately 1200 meters", 1, "one thousand two hundred", false),
            ("about 1999 %", 1, "one thousand nine hundred ninety nine", false),
            ("roughly 1999 million", 1, "one thousand nine hundred ninety nine", false),
            ("over 1989", 1, "one thousand nine hundred eighty nine", false),
            ("nearly 1989", 1, "one thousand nine hundred eighty nine", false),
            ("in 1989", 1, "nineteen eighty nine", false),
            ("by 1989", 1, "nineteen eighty nine", false),
        ];

        // Act / Assert
        foreach (var (text, index, spoken, ambiguous) in cases)
        {
            Assert.True(Try(text, index, out var match), text);
            Assert.Equal(spoken, match[0].Spoken);
            Assert.Equal(ambiguous, match.Ambiguous);
        }
    }

    /// <summary>
    ///     Proves the possessive of a plain four-digit number in the year range that is not a decade gets the same
    ///     year-or-cardinal decision as the bare number (<c>1989's</c> is a year unless a counted noun follows), and that
    ///     a short number, a number with separators, a number above the year range and a decade keep their reading.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_Year_Possessive_GetsTheDecisionOfTheBareNumber()
    {
        // Arrange: (text, index of the number, expected words, expected ambiguity)
        (string Text, int Index, string Spoken, bool Ambiguous)[] cases =
        [
            ("the 1989's hit", 1, "nineteen eighty nine", true),
            ("the 1989\u2019s hit", 1, "nineteen eighty nine", true),
            ("the 1989's votes", 1, "one thousand nine hundred eighty nine", false),
            ("in 1989's", 1, "nineteen eighty nine", false),
            ("over 1989's", 1, "one thousand nine hundred eighty nine", false),
            ("the 1066's end", 1, "one thousand sixty six", true),
            ("the 2000's", 1, "two thousands", false),
            ("the 1990's", 1, "nineteen nineties", false),
            ("the 3's", 1, "three", false),
            ("the 747's wings", 1, "seven hundred forty seven", false),
            ("the 2134's", 1, "two thousand one hundred thirty four", false),
        ];

        // Act / Assert
        foreach (var (text, index, spoken, ambiguous) in cases)
        {
            Assert.True(Try(text, index, out var match), text);
            Assert.Equal(spoken, match[0].Spoken);
            Assert.Equal(ambiguous, match.Ambiguous);
        }

        // Assert: a possessive on a number with separators is not read by this rule, as before
        Assert.False(Try("the 1,989's", 1, out _));
    }

    /// <summary>
    ///     Proves a four-digit number from 2100 to 2999, above the range of the years, is read in year style only on a
    ///     strong year cue (a year cue word before it with no quantity after it, or an era after it), never counted as a
    ///     guess, and is a cardinal with no cue, with a quantity cue or approximator, with a quantity after it, above 2999
    ///     or in a separator or sign form.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice=am_adam, flags-7 row 5 (the cues of the listener's list).
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_Year_AboveRange_IsAYearOnlyOnAStrongCue()
    {
        // Arrange: (text, index of the number, expected words)
        (string Text, int Index, string Spoken)[] cases =
        [
            ("in 2134", 1, "twenty one thirty four"),
            ("In 2134", 1, "twenty one thirty four"),
            ("by 2500", 1, "twenty five hundred"),
            ("since 2134", 1, "twenty one thirty four"),
            ("until 2200", 1, "twenty two hundred"),
            ("year 2999", 1, "twenty nine ninety nine"),
            ("2134 AD", 0, "twenty one thirty four"),
            ("in 2105", 1, "twenty one oh five"),
            ("in 2100", 1, "twenty one hundred"),
            ("in 2500 words", 1, "two thousand five hundred"),
            ("in 2134 %", 1, "two thousand one hundred thirty four"),
            ("in 2134 million", 1, "two thousand one hundred thirty four"),
            ("2134 apples", 0, "two thousand one hundred thirty four"),
            ("2134", 0, "two thousand one hundred thirty four"),
            ("around 2134", 1, "two thousand one hundred thirty four"),
            ("about 2134", 1, "two thousand one hundred thirty four"),
            ("over 2134", 1, "two thousand one hundred thirty four"),
            ("in 3456", 1, "three thousand four hundred fifty six"),
            ("in 3000", 1, "three thousand"),
            ("in 2000", 1, "two thousand"),
            ("in 2099", 1, "twenty ninety nine"),
        ];

        // Act / Assert: never counted as a guess
        foreach (var (text, index, spoken) in cases)
        {
            Assert.True(Try(text, index, out var match), text);
            Assert.Equal(spoken, match[0].Spoken);
            Assert.False(match.Ambiguous, text);
        }

        // Assert: separators, a sign and a decimal are not a year
        Assert.Equal("two thousand one hundred thirty four", SpokenAt("in 2,134", 1));
        Assert.Equal("minus two thousand one hundred thirty four", SpokenAt("in -2134", 1));
        Assert.Equal("two thousand one hundred thirty four point five", SpokenAt("in 2134.5", 1));
    }

    /// <summary>Proves a four-digit number with no cue reads as a year from 1100 and as a cardinal below, and the guess is counted only where the readings differ.</summary>
    [Fact]
    public void NumericExpressionRecognizer_Year_NoCue_UsesDefaultAndIsCountedAmbiguous()
    {
        // Arrange: (number, expected words, counted)
        (string Text, string Spoken, bool Counted)[] cases =
        [
            ("1500", "fifteen hundred", true),
            ("1999", "nineteen ninety nine", true),
            ("1100", "eleven hundred", true),
            ("2010", "twenty ten", true),
            ("2099", "twenty ninety nine", true),
            ("1066", "one thousand sixty six", true),
            ("1001", "one thousand one", true),
            ("1000", "one thousand", false),
            ("2000", "two thousand", false),
            ("2001", "two thousand one", false),
            ("2009", "two thousand nine", false),
            ("2100", "two thousand one hundred", false),
            ("9999", "nine thousand nine hundred ninety nine", false),
            ("0999", "zero nine nine nine", false),
        ];

        // Act / Assert
        foreach (var (text, spoken, counted) in cases)
        {
            Assert.True(Try(text, 0, out var match), text);
            Assert.Equal(spoken, match[0].Spoken);
            Assert.Equal(counted, match.Ambiguous);
        }
    }

    /// <summary>Proves currency symbols read dollars and cents, singular only for exactly one, with the symbol and its number joined in one span.</summary>
    [Fact]
    public void NumericExpressionRecognizer_Currency_SymbolsCentsAndSingular()
    {
        // Arrange: the tokenizer splits "$" from the number, but keeps "-$5" and "\u00A5500" whole
        (string Text, string Spoken)[] cases =
        [
            ("$5", "five dollars"),
            ("$1", "one dollar"),
            ("$0", "zero dollars"),
            ("$5.50", "five dollars and fifty cents"),
            ("$1.01", "one dollar and one cent"),
            ("$0.99", "ninety nine cents"),
            ("$.99", "ninety nine cents"),
            ("$5.00", "five dollars"),
            ("$1.00", "one dollar"),
            ("$5.5", "five point five dollars"),
            ("$1,234.50", "one thousand two hundred thirty four dollars and fifty cents"),
            ("\u20AC5.50", "five euros and fifty cents"),
            ("\u00A31.01", "one pound and one penny"),
            ("\u00A30.50", "fifty pence"),
            ("\u00A5500", "five hundred yen"),
            ("\u00A55.25", "five point two five yen"),
            ("-$5", "minus five dollars"),
            ("$-5", "minus five dollars"),
        ];

        // Act / Assert
        foreach (var (text, spoken) in cases)
        {
            Assert.True(Try(text, 0, out var match), text);
            Assert.Equal(1, match.SpanCount);
            Assert.Equal(spoken, match[0].Spoken);
            Assert.Equal(NormalizationKind.Currency, match[0].Kind);
            Assert.Equal(0, match[0].Start);
            Assert.Equal(text.Length, match[0].Length);
            Assert.True(match.TokensConsumed <= 2);
        }

        // Assert: the symbol token and the number token are one span with no whitespace
        Assert.True(Try("pay $5.50 now", 1, out var pair));
        Assert.Equal(2, pair.TokensConsumed);
        Assert.Equal(4, pair[0].Start);
        Assert.Equal(5, pair[0].Length);

        // Assert: a magnitude word is its own token and takes the unit
        Assert.True(Try("$5 million", 0, out var word));
        Assert.Equal(2, word.SpanCount);
        Assert.Equal("five", word[0].Spoken);
        Assert.Equal(0, word[0].Start);
        Assert.Equal(2, word[0].Length);
        Assert.Equal("million dollars", word[1].Spoken);
        Assert.Equal(3, word[1].Start);
        Assert.Equal(7, word[1].Length);
        Assert.Equal(3, word.TokensConsumed);

        // Assert: a letter glued to the amount is one span; other letters, and a bare number with a letter, are not currency
        Assert.Equal("five million dollars", SpokenAt("$5M", 0));
        Assert.Equal("five point five million dollars", SpokenAt("$5.5M", 0));
        Assert.Equal("ten thousand dollars", SpokenAt("$10k", 0));
        Assert.Equal("five million euros", SpokenAt("\u20AC5M", 0));
        Assert.False(Try("$5X", 0, out _));
        Assert.Equal("ten|K", SpokenAt("10k", 0));
        Assert.Equal("two point five|billion dollars", SpokenAt("$2.5 billion", 0));

        // Assert: a code or symbol after a plain number is its own span, and a magnitude word between them is consumed without a span
        Assert.True(Try("5 million USD", 0, out var code));
        Assert.Equal(2, code.SpanCount);
        Assert.Equal("five", code[0].Spoken);
        Assert.Equal("dollars", code[1].Spoken);
        Assert.Equal(10, code[1].Start);
        Assert.Equal(3, code.TokensConsumed);
        Assert.Equal("one|dollar", SpokenAt("1 USD", 0));
        Assert.Equal("five|dollars", SpokenAt("5 USD", 0));
        Assert.Equal("five point five zero|euros", SpokenAt("5.50 EUR", 0));
        Assert.Equal("five hundred|yen", SpokenAt("500 JPY", 0));
        Assert.Equal("five|euros", SpokenAt("5 \u20AC", 0));
        Assert.Equal("five dollars", SpokenAt("5$", 0));
        Assert.Equal("five euros", SpokenAt("5\u20AC", 0));
        Assert.Equal("five", SpokenAt("5 million", 0));

        // Assert: a currency code before a number, and a code glued to a symbol, is never recognized
        Assert.False(Try("USD 5", 0, out _));
        Assert.Equal("five", SpokenAt("USD 5", 1));
        Assert.False(Try("US$5", 0, out _));
        Assert.False(Try("EUR5", 0, out _));
        Assert.False(Try("$", 0, out _));
        Assert.False(Try("$ 5", 0, out _));
        Assert.False(Try("$x", 0, out _));
        Assert.False(Try("$1,23", 0, out _));
    }

    /// <summary>Proves the unit table: singular for exactly one, plural otherwise, and the period flag only for the units that may carry one; also the exclusions and the percent sign.</summary>
    [Fact]
    public void NumericExpressionRecognizer_Units_TableSingularPluralAndPeriod()
    {
        // Arrange: (text, spoken, period unit)
        (string Text, string Spoken, bool PeriodUnit)[] cases =
        [
            ("5 kg", "five|kilograms", false),
            ("1 kg", "one|kilogram", false),
            ("1.0 kg", "one point zero|kilograms", false),
            ("5kg", "five kilograms", false),
            ("60 mph", "sixty|miles per hour", false),
            ("1 mph", "one|mile per hour", false),
            ("5 km/h", "five|kilometers per hour", false),
            ("10km/h", "ten kilometers per hour", false),
            ("72\u00B0F", "seventy two degrees Fahrenheit", false),
            ("1\u00B0C", "one degree Celsius", false),
            ("5\u00B0", "five degrees", false),
            ("72 \u00B0F", "seventy two|degrees Fahrenheit", false),
            ("440 Hz", "four hundred forty|hertz", false),
            ("5 MB", "five|megabytes", false),
            ("5 ms", "five|milliseconds", false),
            ("6 ft", "six|feet", true),
            ("1 ft", "one|foot", true),
            ("6 Ft", "six|feet", true),
            ("5ft", "five feet", true),
            ("5 lbs", "five|pounds", true),
            ("5 oz", "five|ounces", true),
            ("5 min", "five|minutes", true),
            ("5 hr", "five|hours", true),
            ("5 yd", "five|yards", true),
            ("5 mi", "five|miles", true),
            ("5 in", "five|inches", true),
            ("1 in", "one|inch", true),
            ("4 in. long", "four|inches", true),
            ("5in", "five inches", true),
            ("5 m", "five|meters", true),
            ("1 m.", "one|meter", true),
            ("300 m (", "three hundred|meters", true),
            ("5 m x 5 m", "five|meters", true),
            ("5 m away", "five|meters", true),
            ("300 m from the station", "three hundred|meters", true),
            ("1 m from the wall", "one|meter", true),
            ("4 m upstream", "four|meters", true),
            ("5 m to the gate", "five|meters", true),
            ("5 m of rope", "five|meters", true),
            ("3.5 m above the floor", "three point five|meters", true),
            ("2 m by 3 m", "two|meters", true),
            ("5 m north of town", "five|meters", true),
            ("3 g,", "three|grams", true),
            ("10 s)", "ten|seconds", true),
            ("2 L.", "two|liters", true),
            ("5 l per day", "five|liters", true),
            ("12 V", "twelve|volts", true),
            ("1 J", "one|joule", true),
            ("205 kPa", "two hundred five|kilopascals", false),
            ("1 kWh", "one|kilowatt hour", false),
            ("30 psi", "thirty|pounds per square inch", false),
            ("60 dB", "sixty|decibels", false),
            ("3000 rpm", "three thousand|revolutions per minute", false),
            ("9 m/s", "nine|meters per second", false),
            ("5 mA", "five|milliamperes", false),
            ("3 sec.", "three|seconds", true),
        ];

        // Act / Assert
        foreach (var (text, spoken, periodUnit) in cases)
        {
            Assert.True(Try(text, 0, out var match), text);
            Assert.Equal(spoken, string.Join('|', Enumerable.Range(0, match.SpanCount).Select(i => match[i].Spoken)));
            Assert.Equal(periodUnit, match.PeriodUnit);
            Assert.Equal(NormalizationKind.Unit, match[match.SpanCount - 1].Kind);
        }

        // Assert: a period token or a period inside the token belongs to the unit token, never to the span
        Assert.True(Try("6 ft. tall", 0, out var dotted));
        Assert.Equal(2, dotted.TokensConsumed);
        Assert.Equal(2, dotted[1].Start);
        Assert.Equal(3, dotted[1].Length);
        Assert.True(Try("180 lbs.", 0, out var separate));
        Assert.Equal(2, separate.TokensConsumed);
        Assert.Equal(4, separate[1].Start);
        Assert.Equal(3, separate[1].Length);

        // Assert: ambiguous, word-like and single-letter units, wrong case, and a unit with no number are left alone; the number is read, nothing follows it
        foreach (var excluded in new[] { "5 g of it", "5 l is", "5 s and", "5 m is", "5 m and", "5 m\nfrom", "5 M from", "5 m by hand", "5 g from", "5 A", "5 A.", "5 a day", "5 K", "5 N,", "74 W.", "5 m\nlong", "5 Kg", "5 KG", "5 MHZ", "5 Mb", "5 cm2", "5 inch", "4 in 10 cases", "4 in the morning", "2 in a row", "3 in total", "4 in\nthe box" })
        {
            Assert.True(Try(excluded, 0, out var left), excluded);
            Assert.Equal(1, left.SpanCount);
            Assert.Equal(1, left.TokensConsumed);
            Assert.False(left.PeriodUnit);
        }

        foreach (var glued in new[] { "5g", "5in the", "5Kg", "5KG", "5s", "5l" })
        {
            Assert.False(Try(glued, 0, out _), glued);
        }

        Assert.False(Try("kg", 0, out _));
        Assert.False(Try("five kg", 1, out _));

        // Assert: a percent sign is read only after a number, adjacent or one space away, and a number before it is a quantity, not a year
        Assert.Equal("fifty|percent", SpokenAt("50%", 0));
        Assert.Equal("fifty|percent", SpokenAt("50 %", 0));
        Assert.Equal("minus five|percent", SpokenAt("-5%", 0));
        Assert.Equal("one thousand nine hundred ninety nine|percent", SpokenAt("1999%", 0));
        Assert.False(Try("%", 0, out _));
        Assert.False(Try("50% off", 1, out _));
        Assert.Equal("fifty", SpokenAt("50  %", 0));
        Assert.False(Try("up %", 1, out _));
    }

    /// <summary>
    ///     Proves a number glued to the letter <c>m</c> is read: as <i>million</i> when a counted noun follows it (a capital
    ///     <c>M</c> too), otherwise as the meter, counted as ambiguous, for integers, decimals, thousands separators, a sign,
    ///     the singular for exactly one, and at the end of a clause or sentence; and every other glued single letter keeps
    ///     its reading (<c>5g</c>, <c>5s</c>, <c>5l</c>, <c>5L</c>, <c>5V</c>, <c>5J</c>, <c>5M</c> with no noun).
    ///     Origin: Word-probe listening 2026-12-07, kokoro-onnx-v1_0-en, voice=am_adam, item 15 (<c>10m</c> read digit by digit); the
    ///     sentences here are authored for the test.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_GluedMeter_IsMetersOrMillionBeforeACountedNoun()
    {
        // Arrange: (text, spoken, kind, counted as ambiguous)
        (string Text, string Spoken, NormalizationKind Kind, bool Ambiguous)[] rows =
        [
            ("10m", "ten meters", NormalizationKind.Unit, true),
            ("10m drop", "ten meters", NormalizationKind.Unit, true),
            ("10m.", "ten meters", NormalizationKind.Unit, true),
            ("10m,", "ten meters", NormalizationKind.Unit, true),
            ("10m from the edge", "ten meters", NormalizationKind.Unit, true),
            ("1m", "one meter", NormalizationKind.Unit, true),
            ("2.5m", "two point five meters", NormalizationKind.Unit, true),
            ("1.0m", "one point zero meters", NormalizationKind.Unit, true),
            ("1,000m", "one thousand meters", NormalizationKind.Unit, true),
            ("-5m", "minus five meters", NormalizationKind.Unit, true),
            ("10m people", "ten million", NormalizationKind.Number, false),
            ("3m users", "three million", NormalizationKind.Number, false),
            ("2.5m dollars", "two point five million", NormalizationKind.Number, false),
            ("1m copies", "one million", NormalizationKind.Number, false),
            ("3M users", "three million", NormalizationKind.Number, false),
            ("1.5M people", "one point five million", NormalizationKind.Number, false),
            ("10m Meters", "ten million", NormalizationKind.Number, false),
        ];

        // Act / Assert
        foreach (var (text, spoken, kind, ambiguous) in rows)
        {
            Assert.True(Try(text, 0, out var match), text);
            var span = match[0];
            Assert.Equal(1, match.SpanCount);
            Assert.Equal(spoken, span.Spoken);
            Assert.Equal(kind, span.Kind);
            Assert.Equal(ambiguous, match.Ambiguous);
            Assert.Equal(1, match.TokensConsumed);
        }

        // Assert: the span covers the whole glued token, so the written number and letter are replaced together; the unit
        // modifies the noun after it, so it is singular (a determiner before the number, a noun after the unit)
        Assert.True(Try("a 10m drop", 1, out var covered));
        Assert.Equal((2, 3), (covered[0].Start, covered[0].Length));
        Assert.Equal("ten meter", covered[0].Spoken);

        // Assert: the other glued single letters keep their reading, and a capital M with no counted noun is a spelled letter
        foreach (var kept in new[] { "5g", "5s", "5l", "5L", "5V", "5J", "5M", "5M from", "10M." })
        {
            Assert.False(Try(kept, 0, out var left) && left[0].Kind == NormalizationKind.Unit, kept);
        }

        // Assert: a currency sign or code before the number is read by the currency rule, not as meters
        Assert.Equal("ten million dollars", SpokenAt("$10m", 0));
        Assert.Equal("five million pounds", SpokenAt("\u00A35m", 0));
        Assert.Equal("five million dollars", SpokenAt("$5M", 0));
    }

    /// <summary>
    ///     Proves a number and a unit that modify the noun right after them take the singular unit (the general rule: a
    ///     determiner or possessive before the number, with at most one ordinal-like word between, a noun-like word after the
    ///     unit), for every kind of unit: the table units written apart or glued, the temperature units, a decimal, the meter
    ///     (the only single letter that gains the frame), a dimension adjective before the noun, and a unit with its period.
    ///     Origin: Listening batch 118 (finding L118-01, kokoro-onnx-v1_0-en, voice=am_adam): a glued meter before a noun was
    ///     read plural; the sentences here are authored for the test.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The spoken words of the number and the unit joined by <c>|</c> (one word group when glued).</param>
    [Theory]
    [InlineData("a 7m wall", "seven meter")]
    [InlineData("A 5 km walk", "five|kilometer")]
    [InlineData("the 12 kg bag", "twelve|kilogram")]
    [InlineData("a 3 ft wall", "three|foot")]
    [InlineData("an 8 oz cup", "eight|ounce")]
    [InlineData("her 20 lb weights", "twenty|pound")]
    [InlineData("a 90 min drive", "ninety|minute")]
    [InlineData("a 3 mm gap", "three|millimeter")]
    [InlineData("their 2 GB limit", "two|gigabyte")]
    [InlineData("a 20 mph wind", "twenty|mile per hour")]
    [InlineData("a 10 km/h breeze", "ten|kilometer per hour")]
    [InlineData("a 3000 rpm motor", "three thousand|revolution per minute")]
    [InlineData("a 72 \u00B0F day", "seventy two|degree Fahrenheit")]
    [InlineData("a 30\u00B0C day", "thirty degree Celsius")]
    [InlineData("a 90\u00B0 turn", "ninety degree")]
    [InlineData("a 5kg sack", "five kilogram")]
    [InlineData("a 2.5 kg bag", "two point five|kilogram")]
    [InlineData("the 100 m race", "one hundred|meter")]
    [InlineData("a 3 m pole", "three|meter")]
    [InlineData("the first 100 m race", "one hundred|meter")]
    [InlineData("a new 5 kg bag", "five|kilogram")]
    [InlineData("Tom's 10 km run", "ten|kilometer")]
    [InlineData("the 5 kg bags", "five|kilogram")]
    [InlineData("a 10 m long pole", "ten|meter")]
    [InlineData("a 6 ft tall man", "six|foot")]
    [InlineData("the 4 in. thick board", "four|inch")]
    [InlineData("a 5 min. read", "five|minute")]
    [InlineData("a 5 min read", "five|minute")]
    public void NumericExpressionRecognizer_Units_AttributiveBeforeANoun_AreSingular(string text, string spoken)
    {
        // Act / Assert: some token of the text is the number and the singular unit
        Assert.True(AnyTokenSpeaks(text, spoken), text);
    }

    /// <summary>
    ///     Proves a number and a unit that do not modify a noun keep the plural: no determiner before the number, a
    ///     preposition, an adverb, a verb or an auxiliary after the unit, nothing or a mark or a new sentence after it, a
    ///     modifier outside the closed list, a distributive <i>every</i> or <i>each</i>, a contracted <i>is</i> before the
    ///     number, a sign, and a letter or a preposition that is not read as a unit at all.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The spoken words of the number and the unit joined by <c>|</c> (one word group when glued).</param>
    [Theory]
    [InlineData("She carried 300 m of rope", "three hundred|meters")]
    [InlineData("She ran 10 km yesterday.", "ten|kilometers")]
    [InlineData("The tower is 10 km away.", "ten|kilometers")]
    [InlineData("It dropped 10 m.", "ten|meters")]
    [InlineData("It weighed about 5 kg", "five|kilograms")]
    [InlineData("It was a 5 km.", "five|kilometers")]
    [InlineData("The 10 km took an hour.", "ten|kilometers")]
    [InlineData("The 5 kg is heavy.", "five|kilograms")]
    [InlineData("The 5 kg isn't heavy.", "five|kilograms")]
    [InlineData("The 5 kg costs more.", "five|kilograms")]
    [InlineData("The 10 km, though, was easy.", "ten|kilometers")]
    [InlineData("The 3 mi per day was enough.", "three|miles")]
    [InlineData("The 5 km and the 8 km ended.", "five|kilometers")]
    [InlineData("The 10 km that she swam was cold.", "ten|kilometers")]
    [InlineData("He ran the 10 km. Then he rested.", "ten|kilometers")]
    [InlineData("It is 10 m tall.", "ten|meters")]
    [InlineData("The tree is a 10 m tall.", "ten|meters")]
    [InlineData("The sail is a 10 m wide.", "ten|meters")]
    [InlineData("A 10 m long and 4 m wide room", "ten|meters")]
    [InlineData("Every 10 min Tom checked it.", "ten|minutes")]
    [InlineData("Each 5 km, rest.", "five|kilometers")]
    [InlineData("two 5 kg bags", "five|kilograms")]
    [InlineData("It's 5 km uphill", "five|kilometers")]
    [InlineData("That's 5 kg sugar for the cake.", "five|kilograms")]
    [InlineData("a challenging 10 km walk", "ten|kilometers")]
    [InlineData("a -5 \u00B0C day", "minus five|degrees Celsius")]
    [InlineData("He ran 10m yesterday", "ten meters")]
    [InlineData("It fell 10m.", "ten meters")]
    [InlineData("a 10m", "ten meters")]
    [InlineData("the 5kg is heavy", "five kilograms")]
    public void NumericExpressionRecognizer_Units_NotAttributive_StayPlural(string text, string spoken)
    {
        // Act / Assert: some token of the text is the number and the plural unit
        Assert.True(AnyTokenSpeaks(text, spoken), text);
    }

    /// <summary>
    ///     Proves the letters and the preposition that are units only where nothing else can stand are not read after a
    ///     determiner-led number just because a noun follows (<c>the 2 L train</c>, <c>a 4 in nail</c>, <c>the 4 in the
    ///     box</c>, <c>a 5 g of it</c>): only the meter gains the frame, and the number is the only span.
    /// </summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("the 2 L train")]
    [InlineData("a 4 in nail")]
    [InlineData("the 4 in the box")]
    [InlineData("a 5 g sample")]
    [InlineData("a 12 V battery")]
    [InlineData("the 5 s pause")]
    [InlineData("the 100 m is a sprint")]
    [InlineData("the 5 M gap")]
    public void NumericExpressionRecognizer_Units_LettersAfterANumber_AreNotReadByTheFrame(string text)
    {
        // Act
        var recognized = Try(text, 1, out var match);

        // Assert
        Assert.True(recognized, text);
        Assert.Equal(1, match.SpanCount);
        Assert.NotEqual(NormalizationKind.Unit, match[0].Kind);
        Assert.Equal(1, match.TokensConsumed);
    }

    /// <summary>
    ///     Proves a plain number, a hyphen and exactly a written unit (or the meter) are the number and the singular unit
    ///     (the hyphenated modifier is attributive by construction, no determiner needed): two spans, the second covering the
    ///     hyphen and the unit.
    ///     Origin: Listening batch 118 (finding L118-01); before it the hyphen and the unit were left as written.
    /// </summary>
    /// <param name="text">The token.</param>
    /// <param name="number">The expected words of the number.</param>
    /// <param name="unit">The expected words of the unit.</param>
    /// <param name="digits">The length of the number (the first span).</param>
    [Theory]
    [InlineData("10-km", "ten", "kilometer", 2)]
    [InlineData("5-kg", "five", "kilogram", 1)]
    [InlineData("3-ft", "three", "foot", 1)]
    [InlineData("5-mi", "five", "mile", 1)]
    [InlineData("5-m", "five", "meter", 1)]
    [InlineData("90-min", "ninety", "minute", 2)]
    [InlineData("2.5-kg", "two point five", "kilogram", 3)]
    [InlineData("1,500-m", "one thousand five hundred", "meter", 5)]
    [InlineData("1500-m", "one thousand five hundred", "meter", 4)]
    [InlineData("10-km/h", "ten", "kilometer per hour", 2)]
    [InlineData("50-Hz", "fifty", "hertz", 2)]
    [InlineData("8-oz", "eight", "ounce", 1)]
    public void NumericExpressionRecognizer_HyphenatedUnitAbbreviation_IsSingularUnit(string text, string number, string unit, int digits)
    {
        // Act
        var recognized = TryToken(text, out var match);

        // Assert
        Assert.True(recognized);
        Assert.Equal(2, match.SpanCount);
        Assert.Equal(number, match[0].Spoken);
        Assert.Equal(NormalizationKind.Number, match[0].Kind);
        Assert.Equal((0, digits), (match[0].Start, match[0].Length));
        Assert.Equal(unit, match[1].Spoken);
        Assert.Equal(NormalizationKind.Unit, match[1].Kind);
        Assert.Equal((digits, text.Length - digits), (match[1].Start, match[1].Length));
        Assert.Equal(1, match.TokensConsumed);
        Assert.False(match.PeriodUnit);
        Assert.False(match.Fallback);
    }

    /// <summary>Proves valid times are read in both clocks, invalid shapes are identity without a fallback, and a meridiem glued to the time, as a separate lowercase token, or dotted (the existing initialism rule) is read per token.</summary>
    [Fact]
    public void NumericExpressionRecognizer_Times_ValidAndInvalidShapes()
    {
        // Assert: valid
        (string Text, string Spoken)[] valid =
        [
            ("5:30", "five thirty"), ("12:30", "twelve thirty"), ("5:05", "five oh five"), ("5:00", "five o'clock"),
            ("17:45", "seventeen forty five"), ("17:00", "seventeen hundred"), ("07:05", "oh seven oh five"),
            ("07:00", "oh seven hundred"), ("0:30", "zero thirty"), ("00:00", "zero hundred"), ("23:59", "twenty three fifty nine"),
        ];
        foreach (var (text, spoken) in valid)
        {
            Assert.True(Try(text, 0, out var match), text);
            Assert.Equal(spoken, match[0].Spoken);
            Assert.Equal(NormalizationKind.DateTime, match[0].Kind);
            Assert.False(match.Fallback);
        }

        // Assert: invalid shapes are identity, not a fallback
        foreach (var invalid in new[] { "25:99", "24:00", "5:60", "3:2", "5:30:15", "1:1:1", "123:45", "5:300", "-5:30", "$5:30", "5:30x" })
        {
            Assert.False(Try(invalid, 0, out _), invalid);
        }

        // Assert: a meridiem glued to the time is two adjacent spans inside the one token: the hour or time as words and the meridiem letters
        Assert.Equal("five thirty|P M", SpokenAt("5:30pm", 0));
        Assert.Equal("five thirty|P M", SpokenAt("5:30PM", 0));
        Assert.Equal("five|P M", SpokenAt("5pm", 0));
        Assert.Equal("five|P M", SpokenAt("5PM", 0));
        Assert.Equal("twelve|A M", SpokenAt("12:00am", 0));

        // Assert: the offsets of the two halves of 5pm and 5:30pm abut exactly, cover the whole token and never overlap
        Assert.True(Try("5pm", 0, out var hourMatch));
        Assert.Equal((0, 1, 1, 2), (hourMatch[0].Start, hourMatch[0].Length, hourMatch[1].Start, hourMatch[1].Length));
        Assert.True(Try("5:30pm", 0, out var timeMatch));
        Assert.Equal((0, 4, 4, 2), (timeMatch[0].Start, timeMatch[0].Length, timeMatch[1].Start, timeMatch[1].Length));
        Assert.Equal(1, timeMatch.TokensConsumed);

        // Assert: separate lowercase is a second span; uppercase and dotted forms are left to the initialism rule
        Assert.Equal("five|P M", SpokenAt("5 pm", 0));
        Assert.Equal("five|A M", SpokenAt("5 am", 0));
        Assert.Equal("five thirty|P M", SpokenAt("5:30 pm", 0));
        Assert.Equal("five", SpokenAt("5 PM", 0));
        Assert.Equal("five", SpokenAt("5 p.m.", 0));
        Assert.Equal("five thirty", SpokenAt("5:30 p.m.", 0));

        // Assert: hour 0 and above 12 take no meridiem
        foreach (var noMeridiem in new[] { "0pm", "13pm", "13:30pm", "0:30pm", "5:30Pm" })
        {
            Assert.False(Try(noMeridiem, 0, out _), noMeridiem);
        }

        Assert.Equal("thirteen", SpokenAt("13 pm", 0));
    }

    /// <summary>Proves numeric dates: the three orders, ambiguity counting, validation, and the dates that are not dates.</summary>
    [Fact]
    public void NumericExpressionRecognizer_NumericDates_OrderAndValidation()
    {
        // Arrange: (text, spoken, ambiguous)
        (string Text, string Spoken, bool Ambiguous)[] dates =
        [
            ("12/25/2024", "December twenty fifth twenty twenty four", false),
            ("25/12/2024", "December twenty fifth twenty twenty four", false),
            ("2024-12-25", "December twenty fifth twenty twenty four", false),
            ("2024/12/25", "December twenty fifth twenty twenty four", false),
            ("12-25-2024", "December twenty fifth twenty twenty four", false),
            ("3/4/2024", "March fourth twenty twenty four", true),
            ("1/2/24", "January second twenty four", true),
            ("03-04-2024", "March fourth twenty twenty four", true),
            ("12/12/2024", "December twelfth twenty twenty four", false),
            ("1/1/05", "January first oh five", false),
            ("2/30/2024", "February thirtieth twenty twenty four", false),
            ("31/12/1999", "December thirty first nineteen ninety nine", false),
        ];

        // Act / Assert
        foreach (var (text, spoken, ambiguous) in dates)
        {
            Assert.True(Try(text, 0, out var match), text);
            Assert.Equal(spoken, match[0].Spoken);
            Assert.Equal(ambiguous, match.Ambiguous);
            Assert.Equal(NormalizationKind.DateTime, match[0].Kind);
        }

        // Assert: not dates; slash forms are identity, hyphen forms fall back to the identifier reading
        foreach (var notDate in new[] { "13/13/2024", "0/5/2024", "2/32/2024", "1/1/00", "5/5/5", "1/1/0999", "2024/13/01", "12/25/24x", "1/2/3/4", "-12/25/2024" })
        {
            Assert.False(Try(notDate, 0, out _), notDate);
        }

        // The invalid date is read as an identifier, one span per group with the word dash for each hyphen
        Assert.Equal("two zero two four|dash|one three|dash|zero one", SpokenAt("2024-13-01", 0));
    }

    /// <summary>Proves the day/month order decides only a numeric date that is valid in both orders (slash, hyphen and two-digit-year forms): the same token is read month first or day first (and spoken in that order's form), a date valid in one order only is read in that order and spoken the same under both orders, year-first dates and equal parts do not change, and fractions, numbers and an approximation sign do not depend on the order (a dotted date is day first under either order: see the dotted date tests).</summary>
    [Fact]
    public void NumericExpressionRecognizer_NumericDates_FollowTheDateFieldOrder()
    {
        // Arrange: (text, month first spoken, day first spoken, ambiguous under both)
        (string Text, string MonthFirst, string DayFirst, bool Ambiguous)[] dates =
        [
            ("07/12/2026", "July twelfth twenty twenty six", "the seventh of December twenty twenty six", true),
            ("7/12/26", "July twelfth twenty six", "the seventh of December twenty six", true),
            ("03-04-2024", "March fourth twenty twenty four", "the third of April twenty twenty four", true),
            ("1/2/05", "January second oh five", "the first of February oh five", true),
            ("3/4/2024", "March fourth twenty twenty four", "the third of April twenty twenty four", true),
            ("12/01/1999", "December first nineteen ninety nine", "the twelfth of January nineteen ninety nine", true),
            ("07/07/2026", "July seventh twenty twenty six", "the seventh of July twenty twenty six", false),
            ("25/12/2026", "December twenty fifth twenty twenty six", "December twenty fifth twenty twenty six", false),
            ("12/25/2026", "December twenty fifth twenty twenty six", "December twenty fifth twenty twenty six", false),
            ("25-12-2026", "December twenty fifth twenty twenty six", "December twenty fifth twenty twenty six", false),
            ("2026-12-07", "December seventh twenty twenty six", "December seventh twenty twenty six", false),
            ("2026/07/12", "July twelfth twenty twenty six", "July twelfth twenty twenty six", false),
        ];

        // Act / Assert
        foreach (var (text, monthFirst, dayFirst, ambiguous) in dates)
        {
            Assert.True(NumericExpressionRecognizer.TryRecognize(text, [new NormalizationToken(0, text.Length, true)], 0, DateFieldOrder.MonthFirst, out var first), text);
            Assert.True(NumericExpressionRecognizer.TryRecognize(text, [new NormalizationToken(0, text.Length, true)], 0, DateFieldOrder.DayFirst, out var second), text);
            Assert.Equal(1, first.SpanCount);
            Assert.Equal(1, second.SpanCount);
            Assert.Equal(monthFirst, first[0].Spoken);
            Assert.Equal(dayFirst, second[0].Spoken);
            Assert.Equal(ambiguous, first.Ambiguous);
            Assert.Equal(ambiguous, second.Ambiguous);
            Assert.Equal(NormalizationKind.DateTime, second[0].Kind);

            // The four-argument overload is month first
            Assert.True(NumericExpressionRecognizer.TryRecognize(text, [new NormalizationToken(0, text.Length, true)], 0, out var defaulted), text);
            Assert.Equal(monthFirst, defaulted[0].Spoken);
        }

        // Assert: the order never validates a date: the same tokens are not dates under either order
        foreach (var notDate in new[] { "13/13/2024", "0/5/2024", "2/32/2024", "1/1/00", "32/12/2024" })
        {
            Assert.False(NumericExpressionRecognizer.TryRecognize(notDate, [new NormalizationToken(0, notDate.Length, true)], 0, DateFieldOrder.DayFirst, out _), notDate);
        }

        // Assert: everything else reads the same under both orders (a fraction that could be a date, a dotted number, plain numbers);
        // a dotted date is read day first under both orders and has its own tests (07.12.2026 was in this list before batch 118,
        // when a dotted form was never a date; it reads the same under both orders still, as a date)
        foreach (var same in new[] { "3/4", "07.12.2026", "07.12.26", "1,200", "12.5", "$5.50" })
        {
            Assert.True(NumericExpressionRecognizer.TryRecognize(same, [new NormalizationToken(0, same.Length, true)], 0, DateFieldOrder.MonthFirst, out var monthOrder), same);
            Assert.True(NumericExpressionRecognizer.TryRecognize(same, [new NormalizationToken(0, same.Length, true)], 0, DateFieldOrder.DayFirst, out var dayOrder), same);
            Assert.Equal(monthOrder.SpanCount, dayOrder.SpanCount);
            for (var i = 0; i < monthOrder.SpanCount; i++)
            {
                Assert.Equal(monthOrder[i].Spoken, dayOrder[i].Spoken);
            }

            Assert.Equal(monthOrder.Ambiguous, dayOrder.Ambiguous);
        }

        // Assert: the order reaches a date behind an approximation sign
        const string approximate = "~07/12/2026";
        Assert.True(NumericExpressionRecognizer.TryRecognize(approximate, [new NormalizationToken(0, approximate.Length, true)], 0, DateFieldOrder.DayFirst, out var approximately));
        Assert.Equal("approximately", approximately[0].Spoken);
        Assert.Equal("the seventh of December twenty twenty six", approximately[approximately.SpanCount - 1].Spoken);
    }

    /// <summary>Proves the date order is read from the short date pattern: day first only when a <c>d</c> comes before the first <c>M</c> (whatever the position of the year), quoted literals and escaped characters are skipped, <c>m</c> (minutes) is not a month, and a pattern without a day or a month is month first.</summary>
    /// <param name="pattern">The short date pattern.</param>
    /// <param name="expectedDayFirst">Whether the expected order is day first.</param>
    [Theory]
    [InlineData("M/d/yyyy", false)]
    [InlineData("MM/dd/yyyy", false)]
    [InlineData("dd/MM/yyyy", true)]
    [InlineData("d.M.yyyy", true)]
    [InlineData("d-M-yy", true)]
    [InlineData("yyyy/MM/dd", false)]
    [InlineData("yyyy-MM-dd", false)]
    [InlineData("yyyy-dd-MM", true)]
    [InlineData("yyyy'年'M'月'd'日'", false)]
    [InlineData("'d' M/dd", false)]
    [InlineData("\"M\" dd/MM", true)]
    [InlineData("\\M dd/MM", true)]
    [InlineData("dd/mm/yyyy", false)]
    [InlineData("MM/yyyy", false)]
    [InlineData("yyyy", false)]
    [InlineData("dd'/MM", false)]
    public void NumericExpressionRecognizer_DateFieldOrderOf_ReadsTheShortDatePattern(string pattern, bool expectedDayFirst)
    {
        // Arrange
        var culture = NormalizationHarness.CultureWithShortDatePattern(pattern);

        // Act
        var order = NumericExpressionRecognizer.DateFieldOrderOf(culture);

        // Assert
        Assert.Equal(expectedDayFirst ? DateFieldOrder.DayFirst : DateFieldOrder.MonthFirst, order);
    }

    /// <summary>Proves the order of the invariant culture is month first, and a missing culture is rejected.</summary>
    [Fact]
    public void NumericExpressionRecognizer_DateFieldOrderOf_InvariantCulture_IsMonthFirstAndNullThrows()
    {
        // Act / Assert
        Assert.Equal(DateFieldOrder.MonthFirst, NumericExpressionRecognizer.DateFieldOrderOf(CultureInfo.InvariantCulture));
        Assert.Throws<ArgumentNullException>(() => NumericExpressionRecognizer.DateFieldOrderOf(null!));
    }

    /// <summary>Proves a date written with a month name is read one token at a time: the day as an ordinal, the year by the year policy, the month and comma untouched.</summary>
    [Fact]
    public void NumericExpressionRecognizer_MonthNameDates_DecomposePerToken()
    {
        // Assert: "January 5, 2024" is [January][5][,][2024]: the month and the comma are not numeric
        Assert.False(Try("January 5, 2024", 0, out _));
        Assert.Equal("fifth", SpokenAt("January 5, 2024", 1));
        Assert.False(Try("January 5, 2024", 2, out _));
        Assert.True(Try("January 5, 2024", 3, out var year));
        Assert.Equal("twenty twenty four", year[0].Spoken);
        Assert.False(year.Ambiguous);
        Assert.Equal(NormalizationKind.DateTime, year[0].Kind);

        // Assert: the other orders and forms
        Assert.Equal("the fifth of", SpokenAt("5th January 2024", 0));
        Assert.Equal("the fifth of", SpokenAt("5 January 2024", 0));
        Assert.Equal("twenty twenty four", SpokenAt("5 January 2024", 2));
        Assert.Equal("twenty fifth", SpokenAt("December 25", 1));
        Assert.Equal("twenty twenty four", SpokenAt("May 2024", 1));
        Assert.Equal("twenty twenty four", SpokenAt("in May 2024", 2));
        Assert.Equal("twenty fifth", SpokenAt("Dec 25 2024", 1));
        Assert.Equal("twenty twenty four", SpokenAt("Dec 25 2024", 2));
        Assert.Equal("fifth", SpokenAt("May 5 people", 1));
        Assert.Equal("forty five", SpokenAt("May 45", 1));
        Assert.Equal("fifth", SpokenAt("Jan. 5", 2));
        Assert.Equal("twenty fifth", SpokenAt("Dec. 25, 2024", 2));
        Assert.Equal("twenty twenty four", SpokenAt("Dec. 25, 2024", 4));
        Assert.Equal("two thousand one", SpokenAt("Sept. 11, 2001", 4));
    }

    /// <summary>Proves a day written before a month name (<c>15 March 2027</c>, <c>1st March</c>, <c>15 Mar</c>) is spoken <c>the fifteenth of</c> (without a second <c>the</c> after a written <c>the</c>), while the month, the year and a comma written in the source keep their own readings and no comma is inserted; and that month-first dates, lowercase months, values above 31 and a month that starts a sentence do not change.</summary>
    [Fact]
    public void NumericExpressionRecognizer_DayFirstMonthNameDates_AreSpokenWithTheAndOf()
    {
        // Assert: the day is "the Nth of" and stays a DateTime span; the year after the month is read as a date year
        Assert.Equal("the fifteenth of", SpokenAt("15 March 2027", 0));
        Assert.Equal("the fifteenth of", SpokenAt("15th March 2027", 0));
        Assert.Equal("twenty twenty seven", SpokenAt("15 March 2027", 2));
        Assert.True(Try("15 March 2027", 0, out var day));
        Assert.Equal(NormalizationKind.DateTime, day[0].Kind);
        Assert.Equal(1, day.TokensConsumed);
        Assert.True(Try("15th March 2027", 0, out var ordinalDay));
        Assert.Equal(NormalizationKind.DateTime, ordinalDay[0].Kind);

        // Assert: the other written forms: no year, ordinal first, abbreviations with and without a period, a weekday before
        Assert.Equal("the fifteenth of", SpokenAt("15 March", 0));
        Assert.Equal("the first of", SpokenAt("1st March", 0));
        Assert.Equal("the fifteenth of", SpokenAt("15 Mar 2027", 0));
        Assert.Equal("the fifteenth of", SpokenAt("15 Mar. 2027", 0));
        Assert.Equal("the fifth of", SpokenAt("Sat. 5 Jan. 2024", 2));
        Assert.Equal("the twenty second of", SpokenAt("Monday 22 September", 1));
        Assert.Equal("the thirty first of", SpokenAt("31 Dec", 0));

        // Assert: a written "the" is not repeated, in any letter case
        Assert.Equal("fifteenth of", SpokenAt("the 15 March 2027", 1));
        Assert.Equal("fifteenth of", SpokenAt("The 15th Mar", 1));

        // Assert: a comma written in the source stays source text (it is never a span), and none is inserted without it
        Assert.Equal("the fifteenth of", SpokenAt("15 March, 2027", 0));
        Assert.False(Try("15 March, 2027", 2, out _));
        Assert.Equal("twenty twenty seven", SpokenAt("15 March, 2027", 3));

        // Assert: month-first dates keep their readings, including a day that follows a month and precedes another
        Assert.Equal("fifteenth", SpokenAt("March 15, 2027", 1));
        Assert.Equal("fifteenth", SpokenAt("March 15th", 1));
        Assert.Equal("twenty fifth", SpokenAt("Dec 25 2026", 1));
        Assert.Equal("fifth", SpokenAt("Jan 5 Feb 3", 1));
        Assert.Equal("third", SpokenAt("Jan 5 Feb 3", 3));

        // Assert: not a day-first date: a lowercase month (the verb "may", the verb "march"), a value above 31, a leading zero, a decimal
        Assert.Equal("fifteen", SpokenAt("15 may 2027", 0));
        Assert.Equal("fifteen", SpokenAt("15 march 2027", 0));
        Assert.Equal("thirty two", SpokenAt("32 March", 0));
        Assert.True(Try("015 March", 0, out var leadingZero));
        Assert.NotEqual(NormalizationKind.DateTime, leadingZero[0].Kind);
        Assert.Equal("fifteen point five", SpokenAt("15.5 March", 0));

        // Assert: "5th of January" is a plain number, as before; a month two tokens away is no month neighbor
        Assert.Equal("fifth", SpokenAt("5th of January", 0));
        Assert.Equal("fifteen", SpokenAt("15 days in March", 0));

        // Assert: a month that starts a sentence the normalizer keeps (hand-built tokens) is a new sentence, not the day's month: the day keeps the plain ordinal reading
        Assert.Equal("fifth", SpokenAtTokens("5 May I go", [new(0, 1, true), new(2, 3, true), new(6, 1, false), new(8, 2, false)], 0));
        Assert.Equal("the fifth of", SpokenAtTokens("5 May I go", [new(0, 1, true), new(2, 3, false), new(6, 1, false), new(8, 2, false)], 0));
    }

    /// <summary>Proves an ordinal day next to a month name is a date, as a bare day is (<c>January 5th</c>, <c>5th January</c> and the abbreviation forms are <c>DateTime</c>), while an ordinal that is not a day, or one after a sentence boundary the normalizer keeps, stays a plain number.</summary>
    [Fact]
    public void NumericExpressionRecognizer_OrdinalDay_NextToMonth_IsDateTime()
    {
        // Arrange: the ordinal after a month, before a month, and after an abbreviation with its period
        (string Text, int Index)[] cases = [("January 5th", 1), ("5th January", 0), ("Jan. 5th", 2), ("Dec 25th 2024", 1)];

        // Act / Assert: each reads as the ordinal and is a date part, the same as the bare-day form
        foreach (var (text, index) in cases)
        {
            Assert.True(Try(text, index, out var match), text);
            Assert.Equal(NormalizationKind.DateTime, match[0].Kind);
        }

        Assert.Equal("fifth", SpokenAt("January 5th", 1));
        Assert.Equal("the fifth of", SpokenAt("5th January", 0));
        Assert.Equal("twenty fifth", SpokenAt("Dec 25th 2024", 1));
        Assert.True(Try("January 5", 1, out var bare));
        Assert.Equal(NormalizationKind.DateTime, bare[0].Kind);

        // Assert: an ordinal that is not a day stays a plain number: no month, a month two tokens away, a value above 31, a grouped number or a lowercase month
        string[] plainTexts = ["the 5th floor", "5th of January", "January 45th", "January 1,000th", "may 5th"];
        int[] plainIndexes = [1, 0, 1, 1, 1];
        for (var i = 0; i < plainTexts.Length; i++)
        {
            Assert.True(Try(plainTexts[i], plainIndexes[i], out var plain), plainTexts[i]);
            Assert.Equal(NormalizationKind.Number, plain[0].Kind);
        }

        // Assert: the period after May ends the sentence and so the date; the period of Jan. does not
        Assert.True(Try("We finished in May. 5th people stayed.", 5, out var retained));
        Assert.Equal(NormalizationKind.Number, retained[0].Kind);
        Assert.True(Try("Jan. 5th", 2, out var kept));
        Assert.Equal(NormalizationKind.DateTime, kept[0].Kind);
    }

    /// <summary>Proves only the Title Case month name or abbreviation is a month (<c>may</c>, <c>MAY</c> and <c>jan</c> are not), and that a month supplies date context only while no sentence boundary the normalizer keeps lies between it and the number: the period after a full month name or <c>May</c> ends the sentence, a month abbreviation's period does not.</summary>
    [Fact]
    public void NumericExpressionRecognizer_MonthContext_RequiresTitleCase()
    {
        // Assert: vocabulary
        Assert.True(NumericExpressionRecognizer.IsMonthToken("May"));
        Assert.True(NumericExpressionRecognizer.IsMonthToken("January"));
        Assert.True(NumericExpressionRecognizer.IsMonthToken("Sept"));
        Assert.True(NumericExpressionRecognizer.IsMonthToken("Sept."));
        Assert.True(NumericExpressionRecognizer.IsMonthToken("Dec."));
        foreach (var notMonth in new[] { "may", "MAY", "jan", "JANUARY", "Jane", "Mon", "Sun.", "Marching", "Mayo", ".", string.Empty, "May.." })
        {
            Assert.False(NumericExpressionRecognizer.IsMonthToken(notMonth), notMonth);
        }

        // Assert: a lowercase month is no date context, so the number is a plain cardinal
        Assert.Equal("five", SpokenAt("may 5", 1));
        Assert.Equal("five", SpokenAt("MAY 5", 1));
        Assert.Equal("five", SpokenAt("jan 5", 1));
        Assert.Equal("fifth", SpokenAt("Jan 5", 1));

        // Assert: a period after May or a full month name is a sentence end, so the number is no day and no date year
        Assert.Equal("five", SpokenAt("May. 5 people", 2));
        Assert.Equal("five", SpokenAt("January. 5 people", 2));
        Assert.Equal("five", SpokenAt("We finished in May. 5 people stayed.", 5));
        Assert.True(Try("January. 1999 people", 2, out var cardinal));
        Assert.Equal("one thousand nine hundred ninety nine", cardinal[0].Spoken);
        Assert.Equal(NormalizationKind.Number, cardinal[0].Kind);
        Assert.Equal("the fifth of", SpokenAt("5 May. 5 people", 0));
        Assert.Equal("five", SpokenAt("5 May. 5 people", 3));
        Assert.True(Try("May. 5, 2024", 4, out var notDateYear));
        Assert.Equal("twenty twenty four", notDateYear[0].Spoken);
        Assert.Equal(NormalizationKind.Number, notDateYear[0].Kind);
        Assert.True(notDateYear.Ambiguous);

        // Assert: a month abbreviation's period keeps the date context (the lexicon consumes it)
        Assert.Equal("fifth", SpokenAt("Jan. 5", 2));
        Assert.Equal("nineteen ninety nine", SpokenAt("Sept. 1999 people", 2));
        Assert.Equal("twenty fifth", SpokenAt("Dec. 25 people", 2));
        Assert.True(Try("Mar. 5, 2024", 4, out var dateYear));
        Assert.Equal("twenty twenty four", dateYear[0].Spoken);
        Assert.Equal(NormalizationKind.DateTime, dateYear[0].Kind);
        Assert.False(dateYear.Ambiguous);

        // Assert: a blank line is a boundary without a period, and a boundary between day and year ends the date
        Assert.Equal("five", SpokenAt("Month: May\n\n5 people", 3));
        Assert.Equal("one thousand nine hundred ninety nine", SpokenAt("Month: May\n\n1999 people", 3));
        Assert.Equal("twenty fifth", SpokenAt("Dec 25\n\n2024 people", 1));
        Assert.Equal("two thousand twenty four", SpokenAt("Dec 25\n\n2024 people", 2));
        Assert.Equal("fifth", SpokenAt("Jan. 5\n\n2024 people", 2));
        Assert.Equal("two thousand twenty four", SpokenAt("Jan. 5\n\n2024 people", 3));

        // Assert: hand-built tokens decide the same way, with no tokenizer involved
        Assert.Equal("five", SpokenAtTokens("May. 5", [new(0, 3, true), new(3, 1, false), new(5, 1, false)], 2));
        Assert.Equal("fifth", SpokenAtTokens("Jan. 5", [new(0, 3, true), new(3, 1, false), new(5, 1, false)], 2));
        Assert.Equal("five", SpokenAtTokens("January. 5", [new(0, 7, true), new(7, 1, false), new(9, 1, false)], 2));
        Assert.Equal("five", SpokenAtTokens("May 5", [new(0, 3, true), new(4, 1, true)], 1));
        Assert.Equal("fifth", SpokenAtTokens("May 5", [new(0, 3, true), new(4, 1, false)], 1));
        Assert.Equal("fifth", SpokenAtTokens("Jan. 5", [new(0, 4, true), new(5, 1, true)], 1));
        Assert.Equal("five", SpokenAtTokens("May. 5", [new(0, 4, true), new(5, 1, false)], 1));

        // Assert: Jan. 5, 2024 is a date unless a boundary is kept inside it
        NormalizationToken[] whole = [new(0, 3, true), new(3, 1, false), new(5, 1, true), new(6, 1, false), new(8, 4, false)];
        Assert.True(NumericExpressionRecognizer.TryRecognize("Jan. 5, 2024", whole, 4, out var wholeYear));
        Assert.Equal(NormalizationKind.DateTime, wholeYear[0].Kind);
        Assert.Equal("twenty twenty four", wholeYear[0].Spoken);
        NormalizationToken[] split = [new(0, 3, true), new(3, 1, false), new(5, 1, true), new(6, 1, false), new(8, 4, true)];
        Assert.True(NumericExpressionRecognizer.TryRecognize("Jan. 5, 2024", split, 4, out var splitYear));
        Assert.Equal(NormalizationKind.Number, splitYear[0].Kind);
        Assert.True(splitYear.Ambiguous);
    }

    /// <summary>Proves an en dash is read as <c>to</c> only when both numbers around it are themselves read as numbers; otherwise the dash stays and each token follows its own rule.</summary>
    [Fact]
    public void NumericExpressionRecognizer_EnDashRange_RequiresBothEndpointsRead()
    {
        // Assert: the dash (token 1) is read when both endpoints are numbers by themselves
        var fiftyDigits = string.Concat(Enumerable.Repeat("1234567890", 5));
        foreach (var read in new[]
        {
            "5\u201310", "1990\u20132000", "1,234\u20135,678", "5.5\u20136.5", "0.5\u20131", "5:30\u20136:30", "5\u201310kg", "5\u201310pm",
            "5\u201310%", "5\u20131/2", "5\u20131,000", "01\u201302", fiftyDigits + "\u20135",
        })
        {
            Assert.True(Try(read, 1, out var dash), read);
            Assert.Equal("to", dash[0].Spoken);
            Assert.Equal(1, dash.SpanCount);
            Assert.Equal(1, dash.TokensConsumed);
            Assert.Equal(NormalizationKind.Number, dash[0].Kind);
        }

        // Assert: the dash is left as written when an endpoint is not read as a number
        foreach (var notRead in new[] { "1\u20132D", "1,23\u20135", "5\u201325:99", "5\u201310x", "1,23\u20135,67", "5\u201310D", "5\u2013.5", "D5\u201310", "a\u2013b", "5\u2013", "\u20135", "5 \u201310", "5\u2013 10" })
        {
            Assert.False(AnyTokenSpeaks(notRead, "to"), notRead);
        }

        // Assert: the endpoints keep their own readings
        Assert.Equal("one", SpokenAt("1\u20132D", 0));
        Assert.Equal("two|D", SpokenAt("1\u20132D", 2));
        Assert.True(Try("1,23\u20135", 0, out var counted));
        Assert.Equal(0, counted.SpanCount);
        Assert.True(counted.Fallback);
        Assert.Equal("five", SpokenAt("1,23\u20135", 2));
        Assert.False(Try("5\u201325:99", 2, out _));
        Assert.False(Try("5\u201310x", 2, out _));

        // Assert: a chain reads every dash between two read numbers and none next to an unread one
        Assert.Equal("to", SpokenAt("1\u20132\u20133", 1));
        Assert.Equal("to", SpokenAt("1\u20132\u20133", 3));
        Assert.False(Try("1\u20132D\u20133", 1, out _));
        Assert.False(Try("1\u20132D\u20133", 3, out _));

        // Assert: hand-built tokens at the edges and oversized neighbors are false, a malformed neighbor still throws
        const string text = "5\u201310";
        Assert.False(NumericExpressionRecognizer.TryRecognize(text, [new(1, 1, true), new(2, 2, false)], 0, out _));
        Assert.False(NumericExpressionRecognizer.TryRecognize(text, [new(0, 1, true), new(1, 1, false)], 1, out _));
        Assert.Throws<ArgumentException>(() => NumericExpressionRecognizer.TryRecognize(text, [new(0, 1, true), new(1, 1, false), new(int.MaxValue, 2, false)], 1, out _));
        var wide = new string('1', 129) + "\u20135";
        Assert.False(NumericExpressionRecognizer.TryRecognize(wide, [new(0, 129, true), new(129, 1, false), new(130, 1, false)], 1, out _));
    }

    /// <summary>Proves hyphen groups: ranges, years in order, local and long phone numbers, identifiers, and the leading-zero and size rules.</summary>
    [Fact]
    public void NumericExpressionRecognizer_HyphenGroups_RangePhoneIdAndDate()
    {
        // Arrange: (text, spoken words of each span joined by a bar); a range or date is one span, a phone number one span per
        // group and an identifier one span per group and one per hyphen (the word dash)
        (string Text, string Spoken)[] cases =
        [
            ("5-10", "five to ten"),
            ("100-200", "one hundred to two hundred"),
            ("5-3", "five to three"),
            ("1990-2000", "nineteen ninety to two thousand"),
            ("2020-2024", "twenty twenty to twenty twenty four"),
            ("2024-2020", "two zero two four|dash|two zero two zero"),
            ("555-1234", "five five five|one two three four"),
            ("555-0147", "five five five|zero one four seven"),
            ("555-123-4567", "five five five|one two three|four five six seven"),
            ("1-800-555-1234", "one|eight zero zero|five five five|one two three four"),
            ("123-45-6789", "one two three|dash|four five|dash|six seven eight nine"),
            ("01-02", "zero one|dash|zero two"),
            ("1234567890-5", "one two three four five six seven eight nine zero|dash|five"),
            ("2024-12-25", "December twenty fifth twenty twenty four"),
        ];

        // Act / Assert
        foreach (var (text, spoken) in cases)
        {
            Assert.True(Try(text, 0, out var match), text);
            Assert.Equal(spoken, SpokenAt(text, 0));
            Assert.Equal(spoken.Count(character => character == '|') + 1, match.SpanCount);
            Assert.False(match.Fallback);
        }

        // Assert: the spans of a phone number are the digit groups; the hyphens between them stay as written
        Assert.True(Try("555-0147", 0, out var phone));
        Assert.Equal((0, 3), (phone[0].Start, phone[0].Length));
        Assert.Equal((4, 4), (phone[1].Start, phone[1].Length));

        // Assert: seven groups (63 digits) are read digit by digit, one span per group and one per hyphen; eight groups (72 digits) are a fallback; signs, symbols and letters make the token identity
        Assert.True(Try(string.Join('-', Enumerable.Repeat(new string('1', 9), 7)), 0, out var spelled));
        Assert.Equal(13, spelled.SpanCount);
        Assert.False(spelled.Fallback);
        Assert.True(Try(string.Join('-', Enumerable.Repeat(new string('1', 9), 8)), 0, out var tooMany));
        Assert.True(tooMany.Fallback);
        Assert.Equal(0, tooMany.SpanCount);
        foreach (var identity in new[] { "-5-10", "5-10x", "$5-10", "5--10", "5-", "-" })
        {
            Assert.False(TryToken(identity, out _), identity);
        }

        // Assert: a number joined to a hyphenated capital letter is the number and the spelled letter; the lower case
        // letter and the longer compound stay as written
        Assert.Equal("five|D", SpokenAt("5-D", 0));
        Assert.Equal("five", SpokenAt("5-d", 0));

        // Assert: the area code in brackets is part of the phone number that starts at its bracket: one span per group
        Assert.Equal("five five five|one two three|four five six seven", SpokenAt("(555) 123-4567", 0));
        Assert.Equal("five hundred fifty five", SpokenAt("(555) only", 1));
        Assert.Null(SpokenAt("(555) only", 0));
    }

    /// <summary>
    ///     Proves a hyphen between two numbers is a range (<i>to</i>) only when it is plausible: the left group has at most four
    ///     digits and the right number is larger, or both groups have at most three digits (a score such as <c>4-2</c>), or
    ///     the pair is a year span in shorthand (<c>1995-97</c>, left year 1100 to 2099, two digits above its last two); any
    ///     other pair is an identifier read digit by digit with the hyphen spoken as <i>dash</i>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the token that holds the pair.</param>
    /// <param name="spoken">The spoken words of each span joined by a bar.</param>
    [Theory]
    [InlineData("10029-116", 0, "one zero zero two nine|dash|one one six")]
    [InlineData("5495-22", 0, "five four nine five|dash|two two")]
    [InlineData("97468-01", 0, "nine seven four six eight|dash|zero one")]
    [InlineData("10000-20000", 0, "one zero zero zero zero|dash|two zero zero zero zero")]
    [InlineData("1234567-8", 0, "one two three four five six seven|dash|eight")]
    [InlineData("5495-1234", 0, "five four nine five|dash|one two three four")]
    [InlineData("2024-2020", 0, "two zero two four|dash|two zero two zero")]
    [InlineData("2024-2024", 0, "two zero two four|dash|two zero two four")]
    [InlineData("1000-50", 0, "one zero zero zero|dash|five zero")]
    [InlineData("1999-00", 0, "one nine nine nine|dash|zero zero")]
    [InlineData("1995-95", 0, "one nine nine five|dash|nine five")]
    [InlineData("2100-21", 0, "two one zero zero|dash|two one")]
    [InlineData("1995-97", 0, "nineteen ninety five to ninety seven")]
    [InlineData("2020-21", 0, "twenty twenty to twenty one")]
    [InlineData("1914-18", 0, "nineteen fourteen to eighteen")]
    [InlineData("1861-65", 0, "eighteen sixty one to sixty five")]
    [InlineData("1234-56", 0, "twelve thirty four to fifty six")]
    [InlineData("1990-1995", 0, "nineteen ninety to nineteen ninety five")]
    [InlineData("1999-2001", 0, "nineteen ninety nine to two thousand one")]
    [InlineData("1914-1918", 0, "nineteen fourteen to nineteen eighteen")]
    [InlineData("Read pages 10-20 now", 2, "ten to twenty")]
    [InlineData("Read ages 3-5 now", 2, "three to five")]
    [InlineData("5-10", 0, "five to ten")]
    [InlineData("12-3456", 0, "twelve to three thousand four hundred fifty six")]
    [InlineData("1-100000", 0, "one to one hundred thousand")]
    [InlineData("She won 3-2", 2, "three to two")]
    [InlineData("She won 4-2", 2, "four to two")]
    [InlineData("5-3", 0, "five to three")]
    [InlineData("12-3", 0, "twelve to three")]
    [InlineData("100-50", 0, "one hundred to fifty")]
    [InlineData("102-98", 0, "one hundred two to ninety eight")]
    [InlineData("10-10", 0, "ten to ten")]
    [InlineData("555-0137", 0, "five five five|zero one three seven")]
    [InlineData("123-4567", 0, "one two three|four five six seven")]
    public void NumericExpressionRecognizer_HyphenRange_PlausibilityAndYearSpans(string text, int index, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, SpokenAt(text, index));
        Assert.True(Try(text, index, out var match));
        Assert.False(match.Fallback);
        Assert.Equal(spoken.Count(character => character == '|') + 1, match.SpanCount);
    }

    /// <summary>
    ///     Proves every telephone layout is read digit by digit, one span per group, with the tokens it covers: the local
    ///     number, three, three and four digits with hyphens or periods, an optional country prefix <c>1</c>, a bracketed
    ///     area code joined by a space, a hyphen or nothing, and an international number with a plus sign.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the first token of the number.</param>
    /// <param name="consumed">The number of tokens the number covers.</param>
    /// <param name="spoken">The spoken words of each span joined by a bar.</param>
    [Theory]
    [InlineData("Call 567-8901 now.", 1, 1, "five six seven|eight nine zero one")]
    [InlineData("Call 234-567-8901 now.", 1, 1, "two three four|five six seven|eight nine zero one")]
    [InlineData("Call 1-234-567-8901 now.", 1, 1, "one|two three four|five six seven|eight nine zero one")]
    [InlineData("Call 1 800-555-0147 now.", 1, 2, "one|eight zero zero|five five five|zero one four seven")]
    [InlineData("Call 234.567.8901 now.", 1, 1, "two three four five six seven eight nine zero one")]
    [InlineData("Call 1-(234)-567-8901 now.", 1, 1, "one|two three four|five six seven|eight nine zero one")]
    [InlineData("Call (234)-567-8901 now.", 1, 2, "two three four|five six seven|eight nine zero one")]
    [InlineData("Call (234)567-8901 now.", 1, 2, "two three four|five six seven|eight nine zero one")]
    [InlineData("Call (234) 567-8901 now.", 1, 4, "two three four|five six seven|eight nine zero one")]
    [InlineData("Call 1 (234) 567-8901 now.", 1, 5, "one|two three four|five six seven|eight nine zero one")]
    [InlineData("Call (234) 567 8901 now.", 1, 5, "two three four|five six seven|eight nine zero one")]
    [InlineData("Call (234) 567.8901 now.", 1, 4, "two three four|five six seven eight nine zero one")]
    [InlineData("Call +1 234 567 8901 now.", 1, 4, "plus one|two three four|five six seven|eight nine zero one")]
    [InlineData("Call +1-234-567-8901 now.", 1, 1, "plus one|two three four|five six seven|eight nine zero one")]
    [InlineData("Call +1 (234) 567-8901 now.", 1, 5, "plus one|two three four|five six seven|eight nine zero one")]
    [InlineData("Call +1.234.567.8901 now.", 1, 1, "plus one two three four five six seven eight nine zero one")]
    [InlineData("Call +44 20 7946 0958 now.", 1, 4, "plus four four|two zero|seven nine four six|zero nine five eight")]
    [InlineData("Call +33 1 23 45 67 89 now.", 1, 6, "plus three three|one|two three|four five|six seven|eight nine")]
    [InlineData("Call +44 (20) 7946-0958 now.", 1, 5, "plus four four|two zero|seven nine four six|zero nine five eight")]
    [InlineData("Call +49 30 123456 now.", 1, 3, "plus four nine|three zero|one two three four five six")]
    public void NumericExpressionRecognizer_PhoneNumbers_AreReadDigitByDigitOneSpanPerGroup(string text, int index, int consumed, string spoken)
    {
        // Act
        var recognized = Try(text, index, out var match);

        // Assert: the whole number is one match; the separators between the spans are not covered, except the period
        Assert.True(recognized, text);
        Assert.Equal(spoken, SpokenAt(text, index));
        Assert.Equal(consumed, match.TokensConsumed);
        Assert.False(match.Fallback);
        Assert.False(match.Ambiguous);
        for (var s = 0; s < match.SpanCount; s++)
        {
            Assert.Equal(NormalizationKind.Number, match[s].Kind);
            Assert.DoesNotContain(text.Substring(match[s].Start, match[s].Length), character => character is ' ' or '-' or '(' or ')');
        }
    }

    /// <summary>
    ///     Proves what is not a telephone number: a year range, a date, a range or a score, an identifier of another
    ///     grouping, groups with spaces only, a short plus-number, a plus-number that is not ten digits after <c>+1</c>,
    ///     and a version. Each keeps the reading of its own shape.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the token.</param>
    /// <param name="spoken">The spoken words of each span joined by a bar; <see langword="null"/> when the token is not numeric.</param>
    [Theory]
    [InlineData("1990-1995", 0, "nineteen ninety to nineteen ninety five")]
    [InlineData("2024-01-15", 0, "January fifteenth twenty twenty four")]
    [InlineData("10-20", 0, "ten to twenty")]
    [InlineData("3-2", 0, "three to two")]
    [InlineData("12-3456", 0, "twelve to three thousand four hundred fifty six")]
    [InlineData("234 567 8901", 0, "two hundred thirty four")]
    [InlineData("1 234 567 8901", 0, "one")]
    [InlineData("+1 234 567 890", 0, "plus one")]
    [InlineData("+5 10 15 20", 0, "plus five")]
    [InlineData("+1 234 567 8901 3", 3, "eight thousand nine hundred one")]
    [InlineData("(234) only", 0, null)]
    [InlineData("(234) 567-890", 0, null)]
    [InlineData("(234 567-8901", 0, null)]
    [InlineData("A234-567-8901", 0, null)]
    [InlineData("1.234.5678", 0, "one dot two hundred thirty four dot five six seven eight")]
    [InlineData("192.168.0.1", 0, "one nine two dot one six eight dot zero dot one")]
    public void NumericExpressionRecognizer_PhoneNumbers_LeaveOtherShapesToTheirOwnReaders(string text, int index, string? spoken)
    {
        // Act
        var actual = SpokenAt(text, index);

        // Assert
        Assert.Equal(spoken, actual);
    }

    /// <summary>
    ///     Proves a <c>#</c> glued before hyphen-separated digit groups is an identifier label: it is the word number
    ///     and every group is read digit by digit with the word dash over each hyphen, never as a range, a score, a date
    ///     or a telephone number, whatever the groups (<c>#217-6</c>, <c>#1-3</c>, <c>#555-1234</c>, a three-group form and a
    ///     year-first form), each as a span of its own, while the same groups without the hash keep their readings, and the
    ///     hash forms that are not a hyphen identifier (<c>#5</c>, a hash with a letter suffix, a hashtag, an en dash)
    ///     keep theirs.
    ///     Origin: Listening batch 122 (finding L122-16); every example here is authored for the test.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_HashIdentifier_IsTheWordNumberAndDashSeparatedDigits()
    {
        // Assert: the label rule over the shape, in every group count and group size
        Assert.Equal("number|two one seven|dash|six", SpokenAtToken("#217-6"));
        Assert.Equal("number|one|dash|three", SpokenAtToken("#1-3"));
        Assert.Equal("number|five five five|dash|one two three four", SpokenAtToken("#555-1234"));
        Assert.Equal("number|one two|dash|three four|dash|five six", SpokenAtToken("#12-34-56"));
        Assert.Equal("number|two zero two four|dash|zero one|dash|one five", SpokenAtToken("#2024-01-15"));
        Assert.Equal("number|zero zero four two|dash|seven", SpokenAtToken("#0042-7"));
        Assert.Equal("number|one nine nine zero|dash|one nine nine five", SpokenAtToken("#1990-1995"));

        // Assert: the spans, the kinds and the offsets
        Assert.True(TryToken("#217-6", out var match));
        Assert.Equal(4, match.SpanCount);
        Assert.Equal((0, 1, NormalizationKind.Symbol), (match[0].Start, match[0].Length, match[0].Kind));
        Assert.Equal((1, 3, NormalizationKind.Number), (match[1].Start, match[1].Length, match[1].Kind));
        Assert.Equal((4, 1, NormalizationKind.Symbol), (match[2].Start, match[2].Length, match[2].Kind));
        Assert.Equal((5, 1, NormalizationKind.Number), (match[3].Start, match[3].Length, match[3].Kind));
        Assert.Equal(1, match.TokensConsumed);

        // Assert: through the tokenizer, in a sentence
        Assert.Equal("number|two one seven|dash|six", SpokenAt("See ticket #217-6 for details.", 2));

        // Assert: the same groups without the hash keep their readings (a range, a score, a phone number, a date, an identifier)
        Assert.Equal("two hundred seventeen to six", SpokenAt("217-6", 0));
        Assert.Equal("one to three", SpokenAt("1-3", 0));
        Assert.Equal("five five five|one two three four", SpokenAt("555-1234", 0));
        Assert.Equal("five to ten", SpokenAt("5-10", 0));
        Assert.Equal("three to two", SpokenAt("3-2", 0));
        Assert.Equal("nineteen ninety to nineteen ninety five", SpokenAt("1990-1995", 0));
        Assert.Equal("zero four nine|dash|two", SpokenAt("049-2", 0));

        // Assert: the other hash forms keep their readings
        Assert.Equal("number five", SpokenAt("#5", 0));
        foreach (var identity in new[] { "#217-6x", "#2024-goals", "#hashtag", "##5", "#217-", "#-6", "#217--6", "#217\u20136" })
        {
            Assert.False(TryToken(identity, out _), identity);
        }

        // Assert: more than 64 digits is a fallback, as for any identifier
        Assert.True(TryToken("#" + new string('1', 40) + "-" + new string('2', 40), out var tooLong));
        Assert.True(tooLong.Fallback);
        Assert.Equal(0, tooLong.SpanCount);
    }

    /// <summary>
    ///     Proves a telephone number needs a start of its own and an end of a token: a symbol or letter before it, a
    ///     suffix or a longer hyphen chain after it keep it from being one, and a number after it is not a group of it.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_PhoneNumbers_NeedAWordStartAndATokenEnd()
    {
        // Assert: nothing that glues to the number makes it a phone number
        Assert.Null(SpokenAt("A234-567-8901", 0));
        Assert.Equal("five five five|one two three four", SpokenAt("'555-1234'", 1));
        Assert.Equal("five five five|one two three four", SpokenAt("(555-1234)", 1));
        Assert.Equal(1, TryMatch("(555-1234)", 1).TokensConsumed);
        Assert.False(Try("555-1234x", 0, out _));
        Assert.False(Try("555-1234-5", 0, out var chain) && chain.SpanCount == 2);
        Assert.Equal("number|five five five|dash|one two three four", SpokenAt("#555-1234", 0));

        // Assert: closing brackets that end the last token stay with it, as written
        var bracketed = TryMatch("(Call (555) 123-4567)", 2);
        Assert.Equal(4, bracketed.TokensConsumed);
        Assert.Equal(("five five five", "one two three", "four five six seven"), (bracketed[0].Spoken, bracketed[1].Spoken, bracketed[2].Spoken));

        // Assert: a number after the phone number is not part of it
        var local = TryMatch("Call 567-8901 5 times", 1);
        Assert.Equal(1, local.TokensConsumed);
        Assert.Equal(2, local.SpanCount);
        var international = TryMatch("+1 234 567 8901 3", 0);
        Assert.Equal(4, international.TokensConsumed);
    }

    /// <summary>
    ///     Proves digit groups joined by hyphens that are not a phone number, a date or a range are an identifier read digit by
    ///     digit, and the hyphen between two groups is the word <i>dash</i> in a span of its own (the hyphen was a pause or
    ///     lost before): a leading zero, a three-two-four or three-three-five grouping, a chain, a long group.
    /// </summary>
    /// <param name="text">The token.</param>
    /// <param name="spoken">The spoken words of each span joined by a bar.</param>
    [Theory]
    [InlineData("049-2", "zero four nine|dash|two")]
    [InlineData("049-02", "zero four nine|dash|zero two")]
    [InlineData("035-04", "zero three five|dash|zero four")]
    [InlineData("123-45-6789", "one two three|dash|four five|dash|six seven eight nine")]
    [InlineData("1-2-3-4", "one|dash|two|dash|three|dash|four")]
    [InlineData("234-567-89012", "two three four|dash|five six seven|dash|eight nine zero one two")]
    [InlineData("1234567890-5", "one two three four five six seven eight nine zero|dash|five")]
    public void NumericExpressionRecognizer_HyphenIdentifiers_TheHyphenBetweenGroupsIsTheWordDash(string text, string spoken)
    {
        // Act
        var recognized = Try(text, 0, out var match);

        // Assert: every second span is the dash over exactly one hyphen
        Assert.True(recognized, text);
        Assert.Equal(spoken, SpokenAt(text, 0));
        Assert.False(match.Fallback);
        for (var s = 0; s < match.SpanCount; s++)
        {
            var covered = text.Substring(match[s].Start, match[s].Length);
            if (s % 2 == 1)
            {
                Assert.Equal(("-", "dash", NormalizationKind.Symbol), (covered, match[s].Spoken, match[s].Kind));
            }
            else
            {
                Assert.Equal(NormalizationKind.Number, match[s].Kind);
                Assert.DoesNotContain('-', covered);
            }
        }
    }

    /// <summary>
    ///     Proves the hyphens of the shapes that already had a reading are not changed: a range, a score, a year range and a
    ///     date keep their own words, and the forms that are not read (a unit or percent glued to the second group, groups
    ///     with thousands separators or decimals, a signed or spaced form) keep their hyphen as written.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the token.</param>
    /// <param name="spoken">The spoken words of each span joined by a bar; <see langword="null"/> when the token is not read.</param>
    [Theory]
    [InlineData("5-10", 0, "five to ten")]
    [InlineData("3-2", 0, "three to two")]
    [InlineData("1990-1995", 0, "nineteen ninety to nineteen ninety five")]
    [InlineData("2024-01-15", 0, "January fifteenth twenty twenty four")]
    [InlineData("12-25-2024", 0, "December twenty fifth twenty twenty four")]
    [InlineData("12-3456", 0, "twelve to three thousand four hundred fifty six")]
    [InlineData("10-20kg", 0, null)]
    [InlineData("1,000-2,000", 0, null)]
    [InlineData("1.5-2.5", 0, null)]
    [InlineData("10:30-11:30", 0, null)]
    [InlineData("-5-3", 0, null)]
    [InlineData("1 - 2", 1, null)]
    [InlineData("12-year-old", 0, "twelve")]
    [InlineData("033-D", 0, "zero three three|D")]
    public void NumericExpressionRecognizer_HyphenIdentifiers_LeaveTheOtherHyphenShapesAlone(string text, int index, string? spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, SpokenAt(text, index));
    }

    /// <summary>
    ///     Runs the recognizer at a token and returns the match, failing the test when the token is not recognized.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The token index.</param>
    /// <returns>The match.</returns>
    private static NumericMatch TryMatch(string text, int index)
    {
        Assert.True(Try(text, index, out var match), text);
        return match;
    }

    /// <summary>Proves dotted groups: versions and addresses, the cardinal and digit-by-digit group rules, the word dot between the groups and the eight-group cap; a three-group form with a four-digit year (12.25.2024) is a date, so it is not one of them.</summary>
    [Fact]
    public void NumericExpressionRecognizer_DottedGroups_VersionAndAddress()
    {
        // Assert
        Assert.Equal("three dot two dot one", SpokenAt("3.2.1", 0));
        Assert.Equal("two dot zero dot one", SpokenAt("2.0.1", 0));
        Assert.Equal("one nine two dot one six eight dot zero dot one", SpokenAt("192.168.0.1", 0));
        Assert.Equal("one dot zero two dot three", SpokenAt("1.02.3", 0));
        Assert.Equal("December twenty fifth twenty twenty four", SpokenAt("12.25.2024", 0));
        Assert.Equal("one dot two dot three dot four dot five dot six dot seven dot eight", SpokenAt("1.2.3.4.5.6.7.8", 0));

        // Assert: nine groups is a fallback; a leading point, a sign or a suffix is identity
        Assert.True(Try("1.2.3.4.5.6.7.8.9", 0, out var tooMany));
        Assert.True(tooMany.Fallback);
        Assert.Equal(0, tooMany.SpanCount);
        foreach (var identity in new[] { ".1.2.3", "-1.2.3", "1.2.3x", "1.2.3.", "1.2..3" })
        {
            Assert.False(TryToken(identity, out _), identity);
        }
    }

    /// <summary>
    ///     Proves four dotted groups of one to three digits, each at most 255, are an address and every group is read
    ///     digit by digit with the word dot between them, with a leading zero, a zero group and the edges 0 and 255, while
    ///     a group above 255 or with four digits, three groups and five groups are not an address (a version reads the
    ///     cardinal groups), and a version cue before a four-group number makes it a version.
    ///     Origin: Listening batch 122 (finding L122-01); every example here is authored for the test.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_DottedGroups_AddressIsDigitByDigit()
    {
        // Assert: the address rule, over the shape and not the example
        Assert.Equal("one nine two dot one six eight dot one dot one", SpokenAt("192.168.1.1", 0));
        Assert.Equal("one zero dot two zero dot three zero dot four zero", SpokenAt("10.20.30.40", 0));
        Assert.Equal("two five five dot two five five dot two five five dot two five five", SpokenAt("255.255.255.255", 0));
        Assert.Equal("zero dot zero dot zero dot zero", SpokenAt("0.0.0.0", 0));
        Assert.Equal("one two seven dot zero dot zero dot one", SpokenAt("127.0.0.1", 0));
        Assert.Equal("one dot two dot three dot four", SpokenAt("1.2.3.4", 0));

        // Assert: a group above 255 or of four digits, and a different number of groups, are not an address
        Assert.Equal("one dot two hundred fifty six dot three dot four", SpokenAt("1.256.3.4", 0));
        Assert.Equal("three hundred dot two dot one dot one", SpokenAt("300.2.1.1", 0));
        Assert.Equal("one dot two dot three dot one nine zero zero", SpokenAt("1.2.3.1900", 0));
        Assert.Equal("one dot two dot three dot four dot five", SpokenAt("1.2.3.4.5", 0));
        Assert.Equal("ten dot twenty dot thirty", SpokenAt("10.20.30", 0));

        // Assert: a version cue directly before a four-group number makes it a version, whatever the case; another word does not
        foreach (var cue in new[] { "version", "Version", "release", "build", "revision", "ver", "rev" })
        {
            Assert.Equal("one dot ten dot two dot three", SpokenAt($"{cue} 1.10.2.3", 1));
        }

        Assert.Equal("one dot one zero dot two dot three", SpokenAt("the 1.10.2.3", 1));
        Assert.Equal("one dot one zero dot two dot three", SpokenAt("1.10.2.3", 0));
        Assert.Equal("one dot one zero dot two dot three", SpokenAt("versions 1.10.2.3", 1));
    }

    /// <summary>
    ///     Proves a version with three or more groups says dot between them and reads each group of one to three digits
    ///     without a leading zero as a cardinal (<c>1.10.2</c>, <c>4.12.7</c>) and every other group digit by digit, and that
    ///     the decimals, which have exactly two groups, keep point (<c>3.14</c>, <c>14.30</c>, <c>2.1</c>, money, thousands
    ///     and times).
    ///     Origin: Listening batch 122 (finding L122-02); every example here is authored for the test.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_DottedGroups_VersionUsesDot()
    {
        // Assert: three groups and more are a version
        Assert.Equal("one dot ten dot two", SpokenAt("1.10.2", 0));
        Assert.Equal("four dot twelve dot seven", SpokenAt("4.12.7", 0));
        Assert.Equal("ten dot zero dot one nine zero four five", SpokenAt("10.0.19045", 0));
        Assert.Equal("two dot one dot one", SpokenAt("2.1.1", 0));
        Assert.Equal("one dot two dot three dot four dot five", SpokenAt("1.2.3.4.5", 0));

        // Assert: the decimals, money, thousands and times keep their reading
        Assert.Equal("three point one four", SpokenAt("3.14", 0));
        Assert.Equal("fourteen point three zero", SpokenAt("14.30", 0));
        Assert.Equal("two point one", SpokenAt("2.1", 0));
        Assert.Equal("five dollars and fifty cents", SpokenAt("$5.50", 0));
        Assert.Equal("one thousand two hundred thirty four point five", SpokenAt("1,234.5", 0));
        Assert.Equal("five thirty", SpokenAt("5:30", 0));

        // Assert: the version rule leaves the date and phone readings alone
        Assert.Equal("the seventh of December twenty twenty six", SpokenAt("07.12.2026", 0));
        Assert.Equal("two three four five six seven eight nine zero one", SpokenAt("234.567.8901", 0));
        Assert.Equal("plus one two three four five six seven eight nine zero one", SpokenAt("+1.234.567.8901", 0));
    }

    /// <summary>
    ///     Proves a version marker glued to its number (<c>v1.2.3</c>, <c>V1.2.3</c>) is read as the word version and the
    ///     number as a version with dot between the groups, also for two groups (<c>v2.0</c>, where the same two groups
    ///     without a marker are a decimal), and that a marker without a dot (<c>v2</c>), a word that starts with v, a
    ///     marker before a group of another separator or before a suffix that is not a tag, are not read.
    ///     Origin: Listening batch 122 (finding L122-02); every example here is authored for the test.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_DottedGroups_VersionMarkerIsTheWordVersion()
    {
        // Assert: the marker, in either case, over three groups and over two
        Assert.Equal("version|one dot two dot three", SpokenAtToken("v1.2.3"));
        Assert.Equal("version|one dot two dot three", SpokenAtToken("V1.2.3"));
        Assert.Equal("version|two dot zero", SpokenAtToken("v2.0"));
        Assert.Equal("version|one dot ten dot two dot three", SpokenAtToken("v1.10.2.3"));
        Assert.Equal("version|two dot zero dot two zero two six", SpokenAtToken("v2.0.2026"));
        Assert.Equal("version|zero seven dot twelve dot two zero two six", SpokenAtToken("v07.12.2026"));

        // Assert: the marker is one span of its own over the letter, then the number with the same offsets as without it
        Assert.True(TryToken("v1.2.3", out var match));
        Assert.Equal(2, match.SpanCount);
        Assert.Equal((0, 1, NormalizationKind.Symbol), (match[0].Start, match[0].Length, match[0].Kind));
        Assert.Equal((1, 5, NormalizationKind.Number), (match[1].Start, match[1].Length, match[1].Kind));
        Assert.Equal(1, match.TokensConsumed);

        // Assert: not a version marker
        foreach (var identity in new[] { "v2", "v", "V12", "v1,2,3", "v1:2", "v1/2/3", "v1-2-3", "v1.2.3x", "v1.2.3-rc1", "v1.2.", "v1..2", "version2.0", "vx.1.2", "x1.2.3" })
        {
            Assert.False(TryToken(identity, out _), identity);
        }
    }

    /// <summary>
    ///     Proves a pre-release tag of the closed list after a hyphen (<c>1.2.3-beta</c>) is part of the version in any
    ///     case: the tag is a span of its own over the hyphen and the word (the spelled <c>rc</c> as the letters), a date
    ///     shape with a tag is a version, and a tag that is not on the list, a tag with a number, a second tag and a hyphen
    ///     before a number leave the token as written.
    ///     Origin: Listening batch 122 (finding L122-02); every example here is authored for the test.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_DottedGroups_PreReleaseTagIsPartOfTheVersion()
    {
        // Assert: every tag of the closed list
        foreach (var (tag, spoken) in new[] { ("alpha", "alpha"), ("beta", "beta"), ("rc", "R C"), ("preview", "preview"), ("dev", "dev"), ("snapshot", "snapshot"), ("nightly", "nightly"), ("final", "final"), ("stable", "stable") })
        {
            Assert.Equal($"one dot two dot three|{spoken}", SpokenAtToken($"1.2.3-{tag}"));
            Assert.Equal($"one dot two dot three|{spoken}", SpokenAtToken($"1.2.3-{tag.ToUpperInvariant()}"));
            Assert.Equal($"version|one dot two dot three|{spoken}", SpokenAtToken($"v1.2.3-{tag}"));
        }

        // Assert: the spans, the kinds and the offsets
        Assert.True(TryToken("1.2.3-rc", out var match));
        Assert.Equal(2, match.SpanCount);
        Assert.Equal((0, 5, NormalizationKind.Number), (match[0].Start, match[0].Length, match[0].Kind));
        Assert.Equal((5, 3, NormalizationKind.Initialism), (match[1].Start, match[1].Length, match[1].Kind));
        Assert.True(TryToken("1.2.3-beta", out var beta));
        Assert.Equal(NormalizationKind.Symbol, beta[1].Kind);

        // Assert: a date shape with a tag is a version; four groups with a tag are read as a version of an address shape
        Assert.Equal("two dot one dot one two three four|beta", SpokenAtToken("2.1.1234-beta"));
        Assert.Equal("one nine two dot one six eight dot one dot one|beta", SpokenAtToken("192.168.1.1-beta"));

        // Assert: through the tokenizer, in a sentence
        Assert.True(AnyTokenSpeaks("Install 1.2.3-beta now.", "one dot two dot three|beta"));

        // Assert: a tag that is not on the list, with a number, a second tag, or a hyphen before a digit, is left as written
        foreach (var identity in new[] { "1.2.3-rc1", "1.2.3-alpha.2", "1.2.3-final2", "1.2.3-beta-2", "1.2.3-x", "1.2.3-", "1.2.3-gamma", "1.2.3-beta.", "1.2.3-beta-rc", "1.2.3--beta" })
        {
            Assert.False(TryToken(identity, out _), identity);
        }

        // Assert: a tag after two groups is no version tag: the decimal keeps point and the hyphen reading it had before
        Assert.DoesNotContain("dot", SpokenAtToken("2.1-beta") ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves three dotted numeric parts that are a day, a month and a four-digit year are a date, read day first
    ///     whenever both parts could be the month (whatever the order of the culture) and in the only valid order
    ///     otherwise, with one and two digit parts, leading zeros, any day and month, and a year of any decade.
    ///     Origin: Listening batch 118 (finding L118-02); every example here is authored for the test.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_DottedDates_ThreePartsDayFirst_AreDates()
    {
        // Arrange: (text, spoken, ambiguous: both parts at most 12 and different)
        (string Text, string Spoken, bool Ambiguous)[] dates =
        [
            ("07.12.2026", "the seventh of December twenty twenty six", true),
            ("7.12.2026", "the seventh of December twenty twenty six", true),
            ("7.1.2026", "the seventh of January twenty twenty six", true),
            ("03.04.1987", "the third of April nineteen eighty seven", true),
            ("1.9.2031", "the first of September twenty thirty one", true),
            ("12.01.1999", "the twelfth of January nineteen ninety nine", true),
            ("07.07.2026", "the seventh of July twenty twenty six", false),
            ("31.12.1999", "December thirty first nineteen ninety nine", false),
            ("15.6.1850", "June fifteenth eighteen fifty", false),
            ("12.25.2026", "December twenty fifth twenty twenty six", false),
            ("5.30.2030", "May thirtieth twenty thirty", false),
        ];

        // Act / Assert: the same reading under both orders, one DateTime span over the whole token
        foreach (var (text, spoken, ambiguous) in dates)
        {
            foreach (var order in new[] { DateFieldOrder.MonthFirst, DateFieldOrder.DayFirst })
            {
                Assert.True(NumericExpressionRecognizer.TryRecognize(text, [new NormalizationToken(0, text.Length, true)], 0, order, out var match), text);
                Assert.Equal(1, match.SpanCount);
                Assert.Equal(spoken, match[0].Spoken);
                Assert.Equal(NormalizationKind.DateTime, match[0].Kind);
                Assert.Equal(0, match[0].Start);
                Assert.Equal(text.Length, match[0].Length);
                Assert.Equal(ambiguous, match.Ambiguous);
                Assert.False(match.Fallback);
            }
        }

        // Assert: through the tokenizer, in a sentence, and before the period that ends the sentence (a token of its own)
        Assert.True(Try("The form was signed on 7.12.2026.", 5, out var final));
        Assert.Equal("the seventh of December twenty twenty six", final[0].Spoken);
        Assert.Equal(1, final.TokensConsumed);
        Assert.True(AnyTokenSpeaks("Pay by 03.04.1987 or 25.12.2026, please.", "the third of April nineteen eighty seven"));
        Assert.True(AnyTokenSpeaks("Pay by 03.04.1987 or 25.12.2026, please.", "December twenty fifth twenty twenty six"));
    }

    /// <summary>
    ///     Proves the dotted forms that are not a day, a month and a four-digit year keep their reading as a number, a
    ///     version or an address (digits with points), among them the year-first forms (<c>2026.12.07</c>, the calendar
    ///     version <c>2024.1.15</c>), and a dotted form with a sign, a currency sign, a suffix or a fourth group is no
    ///     date either.
    ///     Origin: Listening batch 118 (finding L118-02).
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_DottedDates_NotDates_AreUnchanged()
    {
        // Arrange: the reading before the rule, as digits with points
        (string Text, string Spoken)[] numbers =
        [
            ("1.2.3", "one dot two dot three"),
            ("1.2.30", "one dot two dot thirty"),
            ("1.2.10", "one dot two dot ten"),
            ("192.168.1.1", "one nine two dot one six eight dot one dot one"),
            ("07.12.26", "zero seven dot twelve dot twenty six"),
            ("7.12.26", "seven dot twelve dot twenty six"),
            ("31.12.99", "thirty one dot twelve dot ninety nine"),
            ("10.0.2026", "ten dot zero dot two zero two six"),
            ("0.5.2026", "zero dot five dot two zero two six"),
            ("00.12.2026", "zero zero dot twelve dot two zero two six"),
            ("13.13.2026", "thirteen dot thirteen dot two zero two six"),
            ("32.12.2026", "thirty two dot twelve dot two zero two six"),
            ("07.32.2026", "zero seven dot thirty two dot two zero two six"),
            ("07.12.0999", "zero seven dot twelve dot zero nine nine nine"),
            ("07.12.20266", "zero seven dot twelve dot two zero two six six"),
            ("007.12.2026", "zero zero seven dot twelve dot two zero two six"),
            ("07.12.2026.5", "zero seven dot twelve dot two zero two six dot five"),
            ("3.14.15.92", "three dot one four dot one five dot nine two"),
            ("2026.12.07", "two zero two six dot twelve dot zero seven"),
            ("2024.1.15", "two zero two four dot one dot fifteen"),
            ("2026.12.31", "two zero two six dot twelve dot thirty one"),
        ];

        // Act / Assert
        foreach (var (text, spoken) in numbers)
        {
            Assert.Equal(spoken, SpokenAt(text, 0));
            Assert.True(TryToken(text, out var match), text);
            Assert.All(Enumerable.Range(0, match.SpanCount), i => Assert.Equal(NormalizationKind.Number, match[i].Kind));
        }

        // Assert: two groups are a decimal, never a date
        Assert.Equal("three point one four", SpokenAt("3.14", 0));
        Assert.Equal("fourteen point three zero", SpokenAt("14.30", 0));

        // Assert: a sign, a currency sign, a suffix or a prefix is no dotted number and no dotted date (identity, as before)
        foreach (var identity in new[] { "-07.12.2026", "$07.12.2026", "07.12.2026th", "07.12.2026x", "07.12.2026-", ".07.12.2026" })
        {
            Assert.False(TryToken(identity, out _), identity);
        }

        // Assert: the other date shapes are not read as dotted (a dotted range is identity)
        Assert.False(TryToken("1.5.2026-2.5.2026", out _));
    }

    /// <summary>
    ///     Proves the year of a dotted date is exactly the year of the slash date (four digits, no leading zero, any
    ///     value from 1000 to 9999), so a version-like form whose last part has four digits follows it: this is the
    ///     documented limit of the rule (such a version is read as a date; the test pins what the shared range produces
    ///     and does not assert that a version is a date).
    ///     Origin: Listening batch 118 (finding L118-02).
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_DottedDates_YearRangeIsTheSlashDatesRange()
    {
        // Act / Assert: for every year form the dotted and the slash reading of the same parts agree, whether a date or not
        foreach (var year in new[] { "0000", "0999", "1000", "1234", "1999", "2026", "2099", "2100", "5000", "9999", "99999", "202" })
        {
            var dotted = "07.12." + year;
            var slashed = "07/12/" + year;
            var dottedIsDate = NumericExpressionRecognizer.TryRecognize(dotted, [new NormalizationToken(0, dotted.Length, true)], 0, DateFieldOrder.DayFirst, out var dottedMatch) && dottedMatch[0].Kind == NormalizationKind.DateTime;
            var slashIsDate = NumericExpressionRecognizer.TryRecognize(slashed, [new NormalizationToken(0, slashed.Length, true)], 0, DateFieldOrder.DayFirst, out var slashMatch) && slashMatch[0].Kind == NormalizationKind.DateTime;
            Assert.Equal(slashIsDate, dottedIsDate);
        }

        // Assert: what the shared range produces at its edges and for a version-like form (a known limit, see the design)
        Assert.Equal("the seventh of December one thousand", SpokenAt("07.12.1000", 0));
        Assert.Equal("the second of January twelve thirty four", SpokenAt("2.1.1234", 0));
        Assert.Equal("zero seven dot twelve dot zero nine nine nine", SpokenAt("07.12.0999", 0));
    }

    /// <summary>
    ///     Proves the order of the culture never decides a dotted date: it is day first under both orders (where the
    ///     slash form of the same parts follows the order), and the month-first fallback needs no order either.
    ///     Origin: Listening batch 118 (finding L118-02).
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_DottedDates_IgnoreTheCultureOrder()
    {
        foreach (var text in new[] { "07.12.2026", "3.4.1987", "12.25.2026", "25.12.2026", "07.07.2026" })
        {
            Assert.True(NumericExpressionRecognizer.TryRecognize(text, [new NormalizationToken(0, text.Length, true)], 0, DateFieldOrder.MonthFirst, out var monthFirst), text);
            Assert.True(NumericExpressionRecognizer.TryRecognize(text, [new NormalizationToken(0, text.Length, true)], 0, DateFieldOrder.DayFirst, out var dayFirst), text);
            Assert.Equal(monthFirst[0].Spoken, dayFirst[0].Spoken);
            Assert.Equal(monthFirst.Ambiguous, dayFirst.Ambiguous);
        }

        // Assert: the slash form of the same parts does follow the order, the dotted form is day first under both
        const string slash = "07/12/2026";
        Assert.True(NumericExpressionRecognizer.TryRecognize(slash, [new NormalizationToken(0, slash.Length, true)], 0, DateFieldOrder.MonthFirst, out var slashMonthFirst));
        Assert.Equal("July twelfth twenty twenty six", slashMonthFirst[0].Spoken);
        Assert.Equal("the seventh of December twenty twenty six", SpokenAtTokens("07.12.2026", [new NormalizationToken(0, 10, true)], 0));
    }

    /// <summary>Proves slash forms: simple fractions with their ambiguity rule, dates, and the forms that are neither.</summary>
    [Fact]
    public void NumericExpressionRecognizer_SlashForms_FractionsDatesAndIdentity()
    {
        // Arrange: (text, spoken, ambiguous)
        (string Text, string Spoken, bool Ambiguous)[] fractions =
        [
            ("1/2", "one half", true), ("2/3", "two thirds", true), ("3/4", "three quarters", true), ("7/16", "seven sixteenths", true),
            ("9/10", "nine tenths", true), ("1/100", "one hundredth", false), ("1/32", "one thirty second", false),
            ("15/16", "fifteen sixteenths", false), ("63/64", "sixty three sixty fourths", false), ("12/16", "twelve sixteenths", true),
        ];

        // Act / Assert
        foreach (var (text, spoken, ambiguous) in fractions)
        {
            Assert.True(Try(text, 0, out var match), text);
            Assert.Equal(spoken, match[0].Spoken);
            Assert.Equal(ambiguous, match.Ambiguous);
            Assert.Equal(NormalizationKind.Number, match[0].Kind);
        }

        // Assert: identity (no fallback): ratios, rates, equal parts, leading zeros, denominators outside the set, masks
        foreach (var identity in new[] { "24/7", "9/11", "5/5", "1/1", "0/5", "01/2", "1/02", "1/1000", "10.0.0.1/24", "1/2/", "/2", "1//2", "-1/2", "1/2x", "5/3" })
        {
            Assert.False(Try(identity, 0, out _), identity);
        }
    }

    /// <summary>
    ///     Proves a tilde before a number is <i>approximately</i> (glued or apart, with the unit after the number still read),
    ///     an ordinal or number with glued brackets is read without them, two numbers glued by a dimension sign are read
    ///     with <i>by</i> (but not a hexadecimal number), and a number with a possessive is read without it.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_TildeBracketsDimensionsAndPossessive_AreReadAroundTheNumber()
    {
        // Assert: approximation
        Assert.Equal("approximately|one thousand|feet", SpokenAt("~1000 ft", 0));
        Assert.Equal("approximately", SpokenAt("~ 5 km", 0));
        Assert.False(Try("~ word", 0, out _));
        Assert.False(Try("~x", 0, out _));

        // Assert: glued brackets are left out of the span
        Assert.Equal("twelfth", SpokenAt("June 12th(", 1));
        Assert.True(Try("June 12th(", 1, out var ordinal));
        Assert.Equal(4, ordinal[0].Length);
        Assert.Equal("fifty", SpokenAt("50)", 0));

        // Assert: glued dimensions, and the hexadecimal prefix left alone
        Assert.Equal("five|by|five", SpokenAt("5x5", 0));
        Assert.Equal("one thousand nine hundred twenty|by|one thousand eighty", SpokenAt("1920x1080", 0));
        Assert.Equal("ten|by|twenty", SpokenAt("10\u00D720", 0));
        Assert.False(Try("0x10", 0, out _));
        Assert.False(Try("2x", 0, out _));

        // Assert: a possessive stays outside the span
        Assert.Equal("seven hundred forty seven", SpokenAt("747's", 0));
        Assert.True(Try("3\u2019s", 0, out var possessive));
        Assert.Equal(1, possessive[0].Length);
    }

    /// <summary>Proves vulgar fractions are read alone, glued to a whole number, and after a whole number as a mixed number, and the written slash form after a whole number too.</summary>
    [Fact]
    public void NumericExpressionRecognizer_VulgarFractionsAndMixedNumbers()
    {
        // Assert: alone
        (string Text, string Spoken)[] vulgar =
        [
            ("\u00BD", "one half"), ("\u2153", "one third"), ("\u2154", "two thirds"), ("\u00BC", "one quarter"),
            ("\u00BE", "three quarters"), ("\u215B", "one eighth"), ("\u215C", "three eighths"), ("\u215D", "five eighths"),
            ("\u215E", "seven eighths"),
        ];
        foreach (var (text, spoken) in vulgar)
        {
            Assert.True(Try(text, 0, out var match), text);
            Assert.Equal(spoken, match[0].Spoken);
            Assert.False(match.Ambiguous);
        }

        // Assert: glued, and as a mixed number per token
        Assert.Equal("five and one half", SpokenAt("5\u00BD", 0));
        Assert.Equal("three|and one half", SpokenAt("3 \u00BD", 0));
        Assert.Equal("three|and one half", SpokenAt("3 1/2", 0));
        Assert.Equal("five|and three quarters", SpokenAt("5 3/4", 0));
        Assert.True(Try("3 1/2", 0, out var mixed));
        Assert.False(mixed.Ambiguous);
        Assert.Equal(2, mixed.TokensConsumed);

        // Assert: a signed number, a decimal or a number with a fraction that is not simple is not a mixed number
        Assert.Equal("minus three", SpokenAt("-3 1/2", 0));
        Assert.Equal("three point five", SpokenAt("3.5 1/2", 0));
        Assert.Equal("three", SpokenAt("3 9/11", 0));
        Assert.False(Try("-5\u00BD", 0, out _));
    }

    /// <summary>
    ///     Tells whether a match is the digit groups of a phone number or identifier: two or more number spans that each
    ///     cover digits only (with a plus sign or periods), with only hyphens, brackets and single spaces between them, or
    ///     separated by the span of a hyphen spoken as <i>dash</i>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="match">The match.</param>
    /// <returns><see langword="true"/> for the one-span-per-group reading.</returns>
    private static bool IsDigitGroupsMatch(string text, NumericMatch match)
    {
        if (match.SpanCount < 2)
        {
            return false;
        }

        for (var s = 0; s < match.SpanCount; s++)
        {
            var span = match[s];
            if (s > 0)
            {
                var gap = text.Substring(match[s - 1].Start + match[s - 1].Length, span.Start - (match[s - 1].Start + match[s - 1].Length));
                if (gap.Any(character => character is not ('-' or '(' or ')' or ' ' or '\u00A0' or '\u202F')))
                {
                    return false;
                }
            }

            if (IsDash(text, span) || IsHashLabel(text, span))
            {
                continue;
            }

            if (span.Kind != NormalizationKind.Number || text.Substring(span.Start, span.Length).Any(character => !(character is >= '0' and <= '9' or '.' or '+')))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Tells whether a span is the word <i>dash</i> over exactly one hyphen.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="span">The span.</param>
    /// <returns><see langword="true"/> for the span of a hyphen between two digit groups.</returns>
    private static bool IsDash(string text, NumericSpan span) =>
        span.Kind == NormalizationKind.Symbol && span.Spoken == "dash" && span.Length == 1 && text[span.Start] == '-';

    /// <summary>
    ///     Tells whether a span is the word <i>number</i> over exactly one hash sign (the label of <c>#217-6</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="span">The span.</param>
    /// <returns><see langword="true"/> for the span of a hash label.</returns>
    private static bool IsHashLabel(string text, NumericSpan span) =>
        span.Kind == NormalizationKind.Symbol && span.Spoken == "number" && span.Length == 1 && text[span.Start] == '#';

    /// <summary>
    ///     Proves over generated token streams that every match has only the documented shapes: whitespace-free spans of one
    ///     token or two adjacent tokens, <c>,</c> and <c>:</c> only between digits, no <c>;</c>, spoken words from the closed shape,
    ///     ascending disjoint spans inside the consumed tokens.
    /// </summary>
    [Fact]
    public void NumericExpressionRecognizer_Spans_AreOnlyTheDocumentedShapes_OverGeneratedTokens()
    {
        // Arrange: a deterministic generator over numeric-looking and hostile pieces
        string[] pieces =
        [
            "5", "50", "1,234", "1,234.50", "3.5", ".5", "-5", "+3", "$", "\u20AC", "\u00A3", "\u00A5", "$5", "$5.50", "5$", "5\u20AC", "5USD", "USD", "EUR",
            "5:30", "5:30pm", "5pm", "5:30PM", "pm", "am", "p.m.", "12/25/2024", "2024-12-25", "5-10", "555-1234", "3.2.1", "1/2", "\u00BD", "5\u00BD", "3 1/2",
            "1st", "22nd", "1990s", "90s", "'", "\u2019", "90s'", "'90s", "\u2013", "%", "50%", "kg", "5kg", "ft.", "ft", "lbs", "lbs.", "mph", "\u00B0F", "72\u00B0F",
            "million", "billion", "thousand", "$5M", "5M", "January", "Jan.", "Jan", "May", "May.", "Dec", "2024", "1999", "1066", "#5", "#", "(", ")", ",", ".", ";", ":", "-", "/",
            "007", "1e5", "0x1F", "5\u00B2", "\uFF15", "\u200B", "\uD835\uDFD9", "\uD83D", "e\u0301", "AD", "in", "about", new string('1', 17), new string('1', 70), new string('1', 130), "1.2.3.4.5.6.7.8.9",
            "10K", "10k", "3D", "12-year-old", "2.5-inch", "1500-word", "5-D", "12-C", "5-", "5-1",
            "~5", "~", "~$5", "5x5", "1920x1080", "0x10", "5\u00D72", "3's", "747's", "12th(", "5)", "50(", "m", "s", "x", "in",
            "234-567-8901", "567-8901", "1-(234)-567-8901", "234.567.8901", "234)-567-8901", "+1", "+44", "+1-234-567-8901", "20", "7946", "0958", "8901", "567-8901)", "(234)", "049-2", "123-45-6789", "035-04", "1-2-3",
            "v1.2.3", "V2.0", "v2", "1.2.3-beta", "1.2.3-rc", "192.168.1.1", "#217-6", "#12-34-56",
        ];
        string[] gaps = ["", " ", " ", "\u00A0", "\u202F", "  ", "\t", "\n"];
        var random = new Random(20260802);
        var shapes = 0;

        for (var iteration = 0; iteration < 2_000; iteration++)
        {
            var builder = new System.Text.StringBuilder();
            var count = random.Next(1, 8);
            for (var i = 0; i < count; i++)
            {
                builder.Append(pieces[random.Next(pieces.Length)]).Append(gaps[random.Next(gaps.Length)]);
            }

            var text = builder.ToString().TrimEnd();
            if (text.Length == 0)
            {
                continue;
            }

            var tokens = NormalizationHarness.Tokenize(text);
            for (var index = 0; index < tokens.Length; index++)
            {
                if (!NumericExpressionRecognizer.TryRecognize(text, tokens, index, out var match))
                {
                    continue;
                }

                // Assert: the consumed tokens exist and the match is non-empty
                var context = $"'{text.Replace("\n", "\\n").Replace("\t", "\\t")}' token {index}";
                var groupsMatch = IsDigitGroupsMatch(text, match);
                Assert.InRange(match.TokensConsumed, 1, groupsMatch ? 24 : 3);
                Assert.True(index + match.TokensConsumed <= tokens.Length, context);
                Assert.True(match.SpanCount > 0 || match.Fallback, context);
                var lastEnd = tokens[index].Start;
                for (var s = 0; s < match.SpanCount; s++)
                {
                    var span = match[s];
                    shapes++;

                    // Assert: inside the consumed tokens, ascending and disjoint
                    var consumedEnd = tokens[index + match.TokensConsumed - 1].Start + tokens[index + match.TokensConsumed - 1].Length;
                    Assert.True(span.Start >= lastEnd && span.Length > 0 && span.Start + span.Length <= consumedEnd, context);
                    lastEnd = span.Start + span.Length;

                    // Assert: no whitespace, no semicolon, a comma or colon only between two ASCII digits
                    var covered = text.Substring(span.Start, span.Length);
                    Assert.DoesNotContain(covered, character => char.IsWhiteSpace(character) || character == ';');
                    for (var c = 0; c < covered.Length; c++)
                    {
                        if (covered[c] is ',' or ':')
                        {
                            Assert.True(c > 0 && c < covered.Length - 1 && covered[c - 1] is >= '0' and <= '9' && covered[c + 1] is >= '0' and <= '9', $"{context}: separator in '{covered}'");
                        }
                    }

                    // Assert: a span covers one token or two adjacent tokens (symbol or apostrophe and the token after it),
                    // except the sub-token spans: the two halves of a glued meridiem, the number of a hyphenated compound,
                    // the number and the spelled capital letter of a number with a letter glued to it, the number before glued
                    // brackets, the tilde and the number of an approximation (which may take a unit after it), the numbers
                    // and the sign of glued dimensions, and the number before a possessive
                    var coveredTokens = tokens.Count(token => token.Start >= span.Start && token.Start + token.Length <= span.Start + span.Length);
                    if (groupsMatch)
                    {
                        // The groups of a phone number or identifier: only digits (and a plus sign or period) in each span
                        Assert.All(covered, character => Assert.True(character is >= '0' and <= '9' or '.' or '+' || IsDash(text, span) || IsHashLabel(text, span), $"{context}: group span '{covered}'"));
                    }
                    else if (coveredTokens == 0)
                    {
                        var own = tokens[index];
                        Assert.True(match.TokensConsumed == 1 || text[own.Start] == '~', context);
                        var isTimePart = s == 0 && match.SpanCount == 2 && span.Kind == NormalizationKind.DateTime && span.Start == own.Start && match[1].Start == span.Start + span.Length;
                        var isMeridiemPart = s == 1 && match.SpanCount == 2 && span.Kind == NormalizationKind.DateTime && span.Start + span.Length == own.Start + own.Length && span.Spoken is "P M" or "A M";
                        var isHyphenNumber = match.SpanCount == 1 && span.Kind == NormalizationKind.Number && span.Start == own.Start && text[span.Start + span.Length] == '-';
                        var isHyphenGroup = match.SpanCount >= 2 && span.Kind == NormalizationKind.Number && span.Start >= own.Start && span.Start + span.Length <= own.Start + own.Length
                            && ((span.Start + span.Length < own.Start + own.Length && text[span.Start + span.Length] == '-') || (span.Start > own.Start && text[span.Start - 1] == '-'));
                        var isLetterNumber = s == 0 && match.SpanCount == 2 && span.Kind == NormalizationKind.Number && span.Start == own.Start && match[1].Start == span.Start + span.Length && match[1].Length is 1 or 2;
                        var isGluedLetter = s == 1 && match.SpanCount == 2 && span.Kind == NormalizationKind.Initialism && span.Length == 1 && span.Start + span.Length == own.Start + own.Length && span.Spoken.Length == 1 && span.Spoken[0] is >= 'A' and <= 'Z';
                        var isHyphenLetter = s == 1 && match.SpanCount == 2 && span.Kind == NormalizationKind.Initialism && span.Length == 2 && text[span.Start] == '-' && span.Start + span.Length == own.Start + own.Length && span.Spoken.Length == 1 && span.Spoken[0] is >= 'A' and <= 'Z';
                        var ownText = text.AsSpan(own.Start, own.Length);
                        var isBeforeBrackets = ownText[^1] is '(' or ')' or '[' or ']' or '{' or '}' && span.Start + span.Length < own.Start + own.Length;
                        var isApproximation = ownText[0] is '~' && (span.Spoken == "approximately" || span.Start > own.Start);
                        var isDimension = ownText.ContainsAny('x', '\u00D7') && (span.Spoken == "by" || span.Kind == NormalizationKind.Number);
                        var isVersionPart = match.SpanCount >= 2 && span.Start >= own.Start && span.Start + span.Length <= own.Start + own.Length
                            && ((ownText[0] is 'v' or 'V' && (span.Start == own.Start || span.Start == own.Start + 1 || text[span.Start] == '-'))
                                || (ownText.Contains('-') && char.IsAsciiLetter(ownText[^1]) && (span.Start == own.Start || text[span.Start] == '-')));
                        var isPossessive = ownText.EndsWith("'s", StringComparison.Ordinal) && span.Start == own.Start && span.Start + span.Length == own.Start + own.Length - 2;
                        Assert.True(isTimePart || isMeridiemPart || isHyphenNumber || isHyphenGroup || isLetterNumber || isGluedLetter || isHyphenLetter || isBeforeBrackets || isApproximation || isDimension || isVersionPart || isPossessive, $"{context}: sub-token span '{covered}'");
                    }
                    else
                    {
                        Assert.InRange(coveredTokens, 1, 2);
                    }

                    if (coveredTokens == 2)
                    {
                        Assert.True(covered[0] is '$' or '\u20AC' or '\u00A3' or '\u00A5' or '\'' or '\u2019' or '\u2018', $"{context}: two-token span '{covered}'");
                    }

                    // Assert: closed spoken shape, no digit, bounded size, numeric kind (or the spelled letter of a glued capital)
                    Assert.Matches(SpokenShape, span.Spoken);
                    Assert.True(span.Spoken.Length <= NumberVerbalizer.MaxSpokenLength, context);
                    Assert.True(span.Kind is NormalizationKind.Number or NormalizationKind.Currency or NormalizationKind.DateTime or NormalizationKind.Unit or NormalizationKind.Initialism
                        || (span.Kind == NormalizationKind.Symbol && span.Spoken is "by" or "dash" or "number" or "version" or "alpha" or "beta" or "preview" or "dev" or "snapshot" or "nightly" or "final" or "stable"), context);
                }
            }
        }

        Assert.True(shapes > 1_000, "the generator must exercise many matches");
    }

    /// <summary>Proves the caps: a long numeric-looking token is never scanned and is a fallback, a long non-numeric token is identity, and the digit and group limits hold.</summary>
    [Fact]
    public void NumericExpressionRecognizer_Caps_LeaveOversizedTokensAsWrittenAndFlagFallback()
    {
        // Assert: a token of 129 characters that starts like a number is a fallback; one of 128 is scanned
        var longDigits = new string('1', NumericExpressionRecognizer.MaxTokenLength + 1);
        NormalizationToken[] huge = [new(0, longDigits.Length, true)];
        Assert.True(NumericExpressionRecognizer.TryRecognize(longDigits, huge, 0, out var capped));
        Assert.Equal(0, capped.SpanCount);
        Assert.True(capped.Fallback);
        Assert.Equal(1, capped.TokensConsumed);

        // Assert: a long token that does not start like a number is not numeric
        var word = new string('a', 500);
        NormalizationToken[] wordToken = [new(0, word.Length, true)];
        Assert.False(NumericExpressionRecognizer.TryRecognize(word, wordToken, 0, out _));
        var dollars = "$" + new string('1', 500);
        NormalizationToken[] dollarToken = [new(0, dollars.Length, true)];
        Assert.True(NumericExpressionRecognizer.TryRecognize(dollars, dollarToken, 0, out var dollarCap));
        Assert.True(dollarCap.Fallback);

        // Assert: digit limits at the boundaries
        Assert.False(Try(new string('9', 15), 0, out var fifteen) && fifteen.Fallback);
        Assert.True(Try(new string('9', 16), 0, out var sixteen));
        Assert.True(sixteen.Fallback);
        Assert.Equal(1, sixteen.SpanCount);
        Assert.True(Try(new string('9', 64), 0, out var sixtyFour));
        Assert.True(sixtyFour.Fallback);
        Assert.Equal(1, sixtyFour.SpanCount);
        Assert.True(Try(new string('9', 65), 0, out var sixtyFive));
        Assert.Equal(0, sixtyFive.SpanCount);
        Assert.True(sixtyFive.Fallback);
        Assert.True(Try("0." + new string('1', 32), 0, out var thirtyTwo));
        Assert.Equal(1, thirtyTwo.SpanCount);
        Assert.False(thirtyTwo.Fallback);
        Assert.True(Try("0." + new string('1', 33), 0, out var thirtyThree));
        Assert.Equal(0, thirtyThree.SpanCount);
        Assert.True(thirtyThree.Fallback);
    }

    /// <summary>Proves hostile token ranges (negative, empty, beyond the text, overflowing) are rejected with an exception and never read out of bounds.</summary>
    [Fact]
    public void NumericExpressionRecognizer_HostileTokenRanges_AreRejectedWithoutOverflow()
    {
        // Arrange
        const string text = "5 kg and $5 million";
        var good = new NormalizationToken(0, 1, true);
        NormalizationToken[][] hostile =
        [
            [new(0, 0, true)],
            [new(0, -1, true)],
            [new(-1, 2, true)],
            [new(text.Length, 1, true)],
            [new(text.Length + 1, 1, true)],
            [new(int.MaxValue, 1, true)],
            [new(1, int.MaxValue, true)],
            [new(int.MaxValue - 1, int.MaxValue, true)],
            [good, new(int.MaxValue, 5, false)],
            [good, new(2, int.MaxValue, false)],
            [good, new(2, -5, false)],
        ];

        // Act / Assert: the starting token or a neighbor that is read is rejected without overflowing
        foreach (var tokens in hostile)
        {
            Assert.Throws<ArgumentException>(() =>
            {
                for (var index = 0; index < tokens.Length; index++)
                {
                    NumericExpressionRecognizer.TryRecognize(text, tokens, index, out _);
                }
            });
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => NumericExpressionRecognizer.TryRecognize(text, [good], 1, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => NumericExpressionRecognizer.TryRecognize(text, [good], -1, out _));
        Assert.Throws<ArgumentNullException>(() => NumericExpressionRecognizer.TryRecognize(null!, [good], 0, out _));
    }

    /// <summary>Proves deferred shapes and non-numeric tokens are identity and never counted as a fallback.</summary>
    [Fact]
    public void NumericExpressionRecognizer_DeferredAndNonNumericShapes_AreIdentityWithoutFallback()
    {
        // Assert: deferred, mixed and non-ASCII shapes
        foreach (var identity in new[]
        {
            "1e5", "0x1F", "1_000", "101a", "mid-1990s", "1.5M", "5\u00B2", "\uFF15", "\u0663",
            "\uD835\uDFD9", "Q3", "F-16", "COVID-19", "VIII", "word", "the", "...", ",", ".", "-", "+", "#", "#x", "$", "5x", "5.", "5,", ".x",
        })
        {
            Assert.False(TryToken(identity, out _), identity);
        }

        // Assert: plain words with digits in the middle, and the lone symbols that other rules own
        Assert.False(Try("version5", 0, out _));
        Assert.False(Try("a + b", 1, out _));
        Assert.False(Try("a / b", 1, out _));
        Assert.False(Try("x = 5", 1, out _));
        Assert.Equal("five", SpokenAt("x = 5", 2));
    }

    /// <summary>Proves the number of a hyphenated compound is read and nothing else: the digits get a span, the hyphen and the word after them stay as written.</summary>
    /// <param name="text">The token.</param>
    /// <param name="spoken">The expected words of the digits.</param>
    /// <param name="digits">The length of the digits (the span).</param>
    [Theory]
    [InlineData("12-year-old", "twelve", 2)]
    [InlineData("5-year-old", "five", 1)]
    [InlineData("24-hour", "twenty four", 2)]
    [InlineData("2.5-inch", "two point five", 3)]
    [InlineData("1,500-seat", "one thousand five hundred", 5)]
    [InlineData("1500-word", "fifteen hundred", 4)]
    [InlineData("2000-seat", "two thousand", 4)]
    [InlineData("1000-year-old", "one thousand", 4)]
    [InlineData("3-D-printed", "three", 1)]
    [InlineData("3-D's", "three", 1)]
    [InlineData("9-a-side", "nine", 1)]
    [InlineData("5-km-long", "five", 1)]
    [InlineData("5-g", "five", 1)]
    [InlineData("5-s", "five", 1)]
    [InlineData("5-in", "five", 1)]
    [InlineData("10-minutes", "ten", 2)]
    [InlineData("033-Safe", "zero three three", 3)]
    [InlineData("1.5-D", "one point five", 3)]
    [InlineData("1,000-D", "one thousand", 5)]
    public void NumericExpressionRecognizer_HyphenatedCompound_ReadsOnlyTheNumber(string text, string spoken, int digits)
    {
        // Act
        var recognized = TryToken(text, out var match);

        // Assert
        Assert.True(recognized);
        Assert.Equal(1, match.SpanCount);
        Assert.Equal(spoken, match[0].Spoken);
        Assert.Equal(NormalizationKind.Number, match[0].Kind);
        Assert.Equal(0, match[0].Start);
        Assert.Equal(digits, match[0].Length);
        Assert.Equal('-', text[match[0].Length]);
        Assert.Equal(1, match.TokensConsumed);
        Assert.False(match.Fallback);
    }

    /// <summary>
    ///     Proves a plain integer joined to exactly one capital letter by a hyphen (<c>033-D</c>, <c>12-C</c>, <c>3-D</c>)
    ///     is the number and the spelled letter, like the glued form (<c>3D</c>): the second span covers the hyphen and the
    ///     letter, so the phonemizer cannot rebuild the compound <i>three-D</i> from the number and the left-over letter.
    ///     Origin: Proofreader listening flags, piper-onnx-libritts-r-en-us-medium, speaker 0, SCP-033, flags 4 to 6.
    /// </summary>
    /// <param name="text">The token.</param>
    /// <param name="number">The expected words of the number.</param>
    /// <param name="digits">The length of the digits (the first span).</param>
    /// <param name="letter">The expected spelled letter.</param>
    [Theory]
    [InlineData("3-D", "three", 1, "D")]
    [InlineData("033-D", "zero three three", 3, "D")]
    [InlineData("033-A", "zero three three", 3, "A")]
    [InlineData("12-C", "twelve", 2, "C")]
    [InlineData("100-W", "one hundred", 3, "W")]
    [InlineData("2000-A", "two thousand", 4, "A")]
    public void NumericExpressionRecognizer_HyphenatedCapitalLetter_ReadsTheNumberAndSpellsTheLetter(string text, string number, int digits, string letter)
    {
        // Act
        var recognized = TryToken(text, out var match);

        // Assert
        Assert.True(recognized);
        Assert.Equal(2, match.SpanCount);
        Assert.Equal(number, match[0].Spoken);
        Assert.Equal(NormalizationKind.Number, match[0].Kind);
        Assert.Equal((0, digits), (match[0].Start, match[0].Length));
        Assert.Equal(letter, match[1].Spoken);
        Assert.Equal(NormalizationKind.Initialism, match[1].Kind);
        Assert.Equal((digits, 2), (match[1].Start, match[1].Length));
        Assert.Equal('-', text[match[1].Start]);
        Assert.Equal(1, match.TokensConsumed);
        Assert.False(match.Fallback);
    }

    /// <summary>Proves the hyphenated-letter rule stays narrow: a lower case letter, a longer word, a second element, a possessive, a fraction, separators and a sign keep the compound reading or are left alone.</summary>
    [Fact]
    public void NumericExpressionRecognizer_HyphenatedCapitalLetter_LeavesOtherShapesAlone()
    {
        // Assert: the letter is spelled only as a capital that ends the token after a plain unsigned integer
        foreach (var text in new[] { "3-d", "033-Safe", "3-D-printed", "3-D's", "9-a-side", "1.5-D", "1,000-D", "5-D1" })
        {
            Assert.True(TryToken(text, out var match), text);
            Assert.Equal(1, match.SpanCount);
            Assert.Equal(NormalizationKind.Number, match[0].Kind);
        }

        foreach (var identity in new[] { "-5-D", "5-" })
        {
            Assert.False(TryToken(identity, out _), identity);
        }
    }

    /// <summary>Proves a number with one capital letter (or <c>k</c>) glued to it is read as the number and the spelled letter, in two adjacent spans of one token.</summary>
    /// <param name="text">The token.</param>
    /// <param name="number">The expected words of the number.</param>
    /// <param name="letter">The expected spelled letter.</param>
    [Theory]
    [InlineData("10K", "ten", "K")]
    [InlineData("10k", "ten", "K")]
    [InlineData("5G", "five", "G")]
    [InlineData("3D", "three", "D")]
    [InlineData("12B", "twelve", "B")]
    [InlineData("401K", "four hundred one", "K")]
    public void NumericExpressionRecognizer_CapitalLetterGlued_ReadsTheNumberAndSpellsTheLetter(string text, string number, string letter)
    {
        // Act
        var recognized = TryToken(text, out var match);

        // Assert
        Assert.True(recognized);
        Assert.Equal(2, match.SpanCount);
        Assert.Equal(number, match[0].Spoken);
        Assert.Equal(NormalizationKind.Number, match[0].Kind);
        Assert.Equal(0, match[0].Start);
        Assert.Equal(text.Length - 1, match[0].Length);
        Assert.Equal(letter, match[1].Spoken);
        Assert.Equal(NormalizationKind.Initialism, match[1].Kind);
        Assert.Equal(text.Length - 1, match[1].Start);
        Assert.Equal(1, match[1].Length);
    }

    /// <summary>Proves the letter rule stays narrow: a lowercase letter other than k, a second letter, a fraction, thousands separators and a sign are left to the other rules.</summary>
    [Fact]
    public void NumericExpressionRecognizer_CapitalLetterGlued_LeavesOtherShapesAlone()
    {
        // Assert: not matched by the glued-letter rule
        foreach (var identity in new[] { "10x", "5a", "10KB2", "1.5M", "1,000K", "-5K", "10Kx" })
        {
            Assert.False(TryToken(identity, out _), identity);
        }

        // Assert: the unit table still owns the units that are two letters
        Assert.Equal("five megabytes", SpokenAt("5MB", 0));
    }
}
