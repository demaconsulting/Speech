using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for <see cref="TextNormalizer"/>: symbols and marks, apostrophes and clitics,
///     dropped characters, the period and sentence-break rules, cancellation, argument validation
///     and determinism. Its collaborators (the abbreviation resolver, the acronym recognizer and
///     the alignment model) are real; tokens come from the real tokenizer through the harness.
/// </summary>
public sealed class TextNormalizerTests
{
    /// <summary>Normalizes a text and returns the spoken form.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with every normalization applied.</returns>
    private static string Spoken(string text) => NormalizationHarness.Normalize(text).ApplySpokenForms();

    /// <summary>Proves standalone operators are spoken, but only when whitespace sets them apart (the golden file holds the other operators).</summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("a & b", "a and b")]
    [InlineData("a < b", "a less than b")]
    [InlineData("a=b", "a=b")]
    [InlineData("a +b", "a +b")]
    public void TextNormalizer_Normalize_Operators_AreSpokenOnlyWhenSetApart(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>Proves marks are spoken whether they stand alone or touch a word, with a separating space where a letter touches (the golden file holds the other marks).</summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("\u00A9 2025", "copyright twenty twenty five")]
    [InlineData("A\u2122B", "A trademark B")]
    [InlineData("\u2122\u00AE", "trademark registered")]
    public void TextNormalizer_Normalize_Marks_AreSpoken(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves a lone number sign after a word is the word <i>number</i> before a colon or a number, and is left alone at the
    ///     start of a line, before a word or with no word before it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Item #: SCP-184", "Item number: S C P one hundred eighty four")]
    [InlineData("Case # 12 is open.", "Case number twelve is open.")]
    [InlineData("See item #12 now.", "See item number twelve now.")]
    [InlineData("# 5 Reasons", "# five Reasons")]
    [InlineData("Item # Title", "Item # Title")]
    [InlineData("Item\n# 5", "Item\n# five")]
    [InlineData("5 # 6", "five # six")]
    public void TextNormalizer_Normalize_NumberSign_IsTheWordNumberOnlyAfterAWordBeforeAColonOrNumber(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves an editorial question or exclamation mark in brackets is dropped whole (not spoken and not a pause), with
    ///     the bracket its own token or glued to an ordinal before it, while a bracket that holds words is kept.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Date:  June 12th(?), done", "Date:  June twelfth, done")]
    [InlineData("He was 12 (?) years old.", "He was twelve  years old.")]
    [InlineData("It worked (!) at once.", "It worked  at once.")]
    [InlineData("Really (?!) yes.", "Really  yes.")]
    [InlineData("Why (not?) now.", "Why (not?) now.")]
    [InlineData("Is it (? no", "Is it (? no")]
    public void TextNormalizer_Normalize_EditorialMarkInBrackets_IsDropped(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves a plain integer joined by a hyphen to exactly one capital letter is spoken as the number and the letter
    ///     whatever punctuation touches the token (a closing bracket, a comma, a period, a colon), while a lower case
    ///     letter or a longer compound keeps the compound reading.
    ///     Origin: Proofreader listening flags, piper-onnx-libritts-r-en-us-medium, speaker 0, SCP-033, flags 4 to 6.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("(Incident report 033-D), requiring", "(Incident report zero three three D), requiring")]
    [InlineData("Read document 033-A.", "Read document zero three three A.")]
    [InlineData("Read 033-A: now", "Read zero three three A: now")]
    [InlineData("Item 12-C is open", "Item twelve C is open")]
    [InlineData("A 3-D model", "A three D model")]
    [InlineData("A 3-D-printed model", "A three-D-printed model")]
    [InlineData("Read 033-a now", "Read zero three three-a now")]
    [InlineData("Read 033-Safe now", "Read zero three three-Safe now")]
    public void TextNormalizer_Normalize_NumberHyphenCapitalLetter_IsTheNumberAndTheSpelledLetter(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves a telephone number is read digit by digit in a sentence, in every layout, with its hyphens, brackets and
    ///     spaces kept as written, a leading plus sign spoken <i>plus</i>, and the words and numbers around it unchanged;
    ///     a year range, a date, a range and a number with another grouping are not telephone numbers.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Call 1-(234)-567-8901 now.", "Call one-(two three four)-five six seven-eight nine zero one now.")]
    [InlineData("Phone: (234) 567-8901 or 567-8901.", "Phone: (two three four) five six seven-eight nine zero one or five six seven-eight nine zero one.")]
    [InlineData("Dial +1 234 567 8901, 3 times.", "Dial plus one two three four five six seven eight nine zero one, three times.")]
    [InlineData("Dial +44 20 7946 0958 (UK) or 234.567.8901.", "Dial plus four four two zero seven nine four six zero nine five eight (U K) or two three four five six seven eight nine zero one.")]
    [InlineData("In 1990-1995 on 2024-01-15, pages 10-20, score 3-2 and 234 567 8901.", "In nineteen ninety to nineteen ninety five on January fifteenth twenty twenty four, pages ten to twenty, score three to two and two hundred thirty four five hundred sixty seven eight thousand nine hundred one.")]
    public void TextNormalizer_Normalize_PhoneNumbers_AreReadDigitByDigitWithTheirSeparatorsKept(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves the hyphen between two digit groups of an identifier that is not a phone number, a date or a range is the
    ///     word <i>dash</i>, with and without a letter prefix and with several prefix shapes, while the hyphen between letters
    ///     and digits is not spoken and the ranges, dates and scores keep their own words.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice=am_adam, SCP-049, flags 4 and 5.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("SCP-049-2 instances express active biological functions.", "S C P zero four nine dash two instances express active biological functions.")]
    [InlineData("Instances of SCP-049-2, as well as SCP-049.", "Instances of S C P zero four nine dash two, as well as S C P zero four nine.")]
    [InlineData("The resulting 049-2 instance became animated.", "The resulting zero four nine dash two instance became animated.")]
    [InlineData("Addendum 035-04: the file.", "Addendum zero three five dash zero four: the file.")]
    [InlineData("Part MK-12-3 and ID-123-45 and X-7-9.", "Part M K twelve dash three and I D one hundred twenty three dash forty five and X seven dash nine.")]
    [InlineData("The code 123-45-6789 is private.", "The code one two three dash four five dash six seven eight nine is private.")]
    [InlineData("Not pages 5-10 or 1990-1995 or 2024-01-15 or 3-2.", "Not pages five to ten or nineteen ninety to nineteen ninety five or January fifteenth twenty twenty four or three to two.")]
    [InlineData("SCP-093-T2 and SCP-035 and 12-year-old.", "S C P zero nine three T two and S C P zero three five and twelve-year-old.")]
    [InlineData("Agent O5-2 and B12-3, MK12-3-4 and O5-2's rank.", "Agent O five dash two and B twelve dash three, M K twelve dash three dash four and O five dash two's rank.")]
    [InlineData("The R2-D2 and A4-sized sheet, pages 5-10, 1990-1995.", "The R2-D2 and A4-sized sheet, pages five to ten, nineteen ninety to nineteen ninety five.")]
    public void TextNormalizer_Normalize_HyphenBetweenDigitGroups_IsTheWordDash(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves in a sentence that a hyphenated part number is an identifier read digit by digit with the word <i>dash</i>,
    ///     not a numeric range, while plausible ranges, scores, year spans, phone numbers and compounds keep their readings.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Part 10029-116 shipped.", "Part one zero zero two nine dash one one six shipped.")]
    [InlineData("Order 5495-22 and 97468-01.", "Order five four nine five dash two two and nine seven four six eight dash zero one.")]
    [InlineData("Range 10000-20000 units.", "Range one zero zero zero zero dash two zero zero zero zero units.")]
    [InlineData("Read pages 10-20 and ages 3-5.", "Read pages ten to twenty and ages three to five.")]
    [InlineData("She won 4-2 and they won 3-2.", "She won four to two and they won three to two.")]
    [InlineData("From 1995-97 and 2020-21.", "From nineteen ninety five to ninety seven and twenty twenty to twenty one.")]
    [InlineData("In 1990-1995, 1999-2001 and 1914-1918.", "In nineteen ninety to nineteen ninety five, nineteen ninety nine to two thousand one and nineteen fourteen to nineteen eighteen.")]
    [InlineData("Call 555-0137 for the 12-year-old.", "Call five five five-zero one three seven for the twelve-year-old.")]
    [InlineData("Agent O5-2 and SCP-049-2.", "Agent O five dash two and S C P zero four nine dash two.")]
    public void TextNormalizer_Normalize_PartNumbers_AreDigitIdentifiersNotRanges(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves in a sentence that a day written before a month name is spoken <i>the Nth of Month</i> (no comma added, a
    ///     comma written in the source kept, no second <i>the</i>), while month-first dates, a lowercase month and a number
    ///     that is not a day keep their readings.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Due 15 March 2027.", "Due the fifteenth of March twenty twenty seven.")]
    [InlineData("Due 15 March.", "Due the fifteenth of March.")]
    [InlineData("Due 1st March and 2nd Apr.", "Due the first of March and the second of April.")]
    [InlineData("Due 15 Mar 2027.", "Due the fifteenth of March twenty twenty seven.")]
    [InlineData("Due 15 Mar.", "Due the fifteenth of March.")]
    [InlineData("Due 15 Mar and 3 Jan, then 1 Sept 2027.", "Due the fifteenth of March and the third of January, then the first of September twenty twenty seven.")]
    [InlineData("Due 15 Mar then go.", "Due the fifteenth of March then go.")]
    [InlineData("Ask Mar about Jan today.", "Ask Mar about Jan today.")]
    [InlineData("Due 15 March, 2027.", "Due the fifteenth of March, twenty twenty seven.")]
    [InlineData("Due the 15 March 2027.", "Due the fifteenth of March twenty twenty seven.")]
    [InlineData("Due March 15, 2027.", "Due March fifteenth, twenty twenty seven.")]
    [InlineData("Due 15 may 2027.", "Due fifteen may twenty twenty seven.")]
    [InlineData("Due 32 March.", "Due thirty two March.")]
    public void TextNormalizer_Normalize_DayFirstWrittenDates_AreTheNthOfMonth(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves a bracketed numeral that restates the number before it is dropped, for words before digits and digits
    ///     before words, capitalized or hyphenated or of several words, and only when the values match.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("One (1) wrist mounted light", "One  wrist mounted light")]
    [InlineData("with three (3) hours", "with three  hours")]
    [InlineData("twenty-five (25) men", "twenty-five  men")]
    [InlineData("one hundred and five (105) days", "one hundred and five  days")]
    [InlineData("3 (three) boys", "three  boys")]
    [InlineData("three (4) girls", "three (four) girls")]
    [InlineData("page one (2) here", "page one (two) here")]
    [InlineData("in 2024 (one) case", "in twenty twenty four (one) case")]
    [InlineData("a standard eight point five (8.5) by eleven (11) inch sheet", "a standard eight point five  by eleven  inch sheet")]
    [InlineData("a sheet 8.5 (eight point five) wide", "a sheet eight point five    wide")]
    [InlineData("eight point five (8.50) here", "eight point five  here")]
    [InlineData("zero point two five (0.25) here", "zero point two five  here")]
    [InlineData("ten point zero (10.0) here", "ten point zero  here")]
    [InlineData("three thousand (3,000) here", "three thousand  here")]
    [InlineData("one thousand two hundred (1,200) here", "one thousand two hundred  here")]
    [InlineData("3,000 (three thousand) here", "three thousand   here")]
    [InlineData("one half (1/2) here", "one half  here")]
    [InlineData("three quarters (3/4) here", "three quarters  here")]
    [InlineData("1/2 (one half) here", "one half   here")]
    [InlineData("two thirds (4/6) here", "two thirds  here")]
    [InlineData("eight point five (8.6) here", "eight point five (eight point six) here")]
    [InlineData("eight point five (5) here", "eight point five (five) here")]
    [InlineData("twenty five (5) here", "twenty five (five) here")]
    [InlineData("one hundred and five (5) here", "one hundred and five (five) here")]
    [InlineData("one half (1/3) here", "one half (one third) here")]
    [InlineData("one half (0.5) here", "one half  here")]
    [InlineData("two half (1/2) here", "two half (one half) here")]
    public void TextNormalizer_Normalize_RestatedNumberInBrackets_IsDroppedOnlyWhenTheValuesMatch(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves the exact values of the numbers a restatement may hold: digits (plain, with thousands separators, decimal,
    ///     slash fraction) and words (cardinal, point and digit words, fraction words) give the same reduced value for the
    ///     same number, and malformed shapes give none.
    /// </summary>
    [Fact]
    public void TextNormalizer_NumberValues_DigitsAndWordsGiveTheSameExactValue()
    {
        // Assert: the same number in the two forms is one value
        AssertSameValue("8.5", "eight point five");
        AssertSameValue("8.50", "eight point five");
        AssertSameValue("0.25", "zero point two five");
        AssertSameValue("10.0", "ten point zero");
        AssertSameValue("3,000", "three thousand");
        AssertSameValue("1,200", "one thousand two hundred");
        AssertSameValue("1,200.5", "one thousand two hundred point five");
        AssertSameValue("1/2", "one half");
        AssertSameValue("2/4", "one half");
        AssertSameValue("3/4", "three quarters");
        AssertSameValue("1/3", "one third");
        AssertSameValue("0.5", "one half");
        AssertSameValue("105", "one hundred and five");

        // Assert: other shapes have no value
        foreach (var digits in new[] { "1,00", "1,0000", ",100", "100,", "1,,000", "1.", "1/0", "1/", "/2", "1/2/3", "1.2.3", "1234567890", "1.2345678901", "5th" })
        {
            Assert.False(TextNormalizer.TryParseDigitsValue(digits, out _), digits);
        }

        foreach (var words in new[] { "point five", "five point", "five point ten", "five point five five five five five five five five five five", "half", "two half", "one halves", "zero halves", "one half half" })
        {
            Assert.False(TextNormalizer.TryParseNumberWordsValue(words.Split(' '), out _), words);
        }
    }

    /// <summary>Asserts a digit spelling and a word spelling have the same exact value.</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="words">The words.</param>
    private static void AssertSameValue(string digits, string words)
    {
        Assert.True(TextNormalizer.TryParseDigitsValue(digits, out var fromDigits), digits);
        Assert.True(TextNormalizer.TryParseNumberWordsValue(words.Split(' '), out var fromWords), words);
        Assert.Equal(fromDigits, fromWords);
    }

    /// <summary>
    ///     Proves a lone dimension sign between measures is <i>by</i>, <i>times</i> before an arithmetic operator, that
    ///     an <c>x</c> that is a variable, a letter of a name or the start of a word is left alone, and that a meter before a
    ///     word of distance (<i>300 m from the station</i>) is read as the unit.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("5 m x 5 m x 5 m.", "five meters by five meters by five meters.")]
    [InlineData("The beacon tower stood 300 m from the station, a squat steel mast.", "The beacon tower stood three hundred meters from the station, a squat steel mast.")]
    [InlineData("He lives 1 m from the wall.", "He lives one meter from the wall.")]
    [InlineData("It is 2 m by 3 m.", "It is two meters by three meters.")]
    [InlineData("a 2 x 4 board", "a two by four board")]
    [InlineData("10 \u00D7 20 cm", "ten by twenty centimeters")]
    [InlineData("3 x 4 = 12", "three times four equals twelve")]
    [InlineData("Let x = 5.", "Let x equals five.")]
    [InlineData("Malcolm X spoke.", "Malcolm X spoke.")]
    [InlineData("An X-ray of 5 x-rays.", "An X-ray of five x-rays.")]
    [InlineData("5 cats x 3", "five cats x three")]
    public void TextNormalizer_Normalize_DimensionSign_IsByBetweenMeasures(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves a lone dimension sign after a number with a glued unit is <i>by</i> too (the same rule as for a spaced
    ///     measure), for the units of the table and for a number with thousands separators or a fraction, with <i>times</i>
    ///     before an arithmetic operator, while a spelled capital after a number, a letter that is not a unit, a word, a
    ///     variable, a sign without spaces, a hexadecimal number, a name and a bare sign are left as written.
    ///     Origin: owner listening of issue #119 (finding L122-17); the sentences here are authored for the test.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("The pit is 4m x 5m x 2m deep.", "The pit is four meters by five meters by two meters deep.")]
    [InlineData("Make it 10m x 10m x 10m.", "Make it ten meters by ten meters by ten meters.")]
    [InlineData("Cut 5kg x 3 and 2.5cm x 4.", "Cut five kilograms by three and two point five centimeters by four.")]
    [InlineData("Order 3ft \u00D7 4ft and 1,000m x 2.", "Order three feet by four feet and one thousand meters by two.")]
    [InlineData("Check 3m x 4 = 12.", "Check three meters times four equals twelve.")]
    [InlineData("A 10m x 10m room.", "A ten meters by ten meters room.")]
    [InlineData("Use 1920x1080 and 2 x 4.", "Use one thousand nine hundred twenty by one thousand eighty and two by four.")]
    [InlineData("An Xbox, an x-ray, 0x1F and let x = 5.", "An Xbox, an x-ray, 0x1F and let x equals five.")]
    [InlineData("It is 5K x 3, 10 apples x 3, x 5 and 2 x.", "It is five K x three, ten apples x three, x five and two x.")]
    [InlineData("The 5s x 4 and the x2 model.", "The 5s x four and the x2 model.")]
    [InlineData("Joined 10mx10m and 10m \u00D710m.", "Joined 10mx10m and ten meters \u00D710m.")]
    public void TextNormalizer_Normalize_DimensionSign_AfterAGluedMeasureIsBy(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>Proves adjacent word-producing replacements are separated by exactly one space, with the source offsets unchanged.</summary>
    [Fact]
    public void TextNormalizer_Normalize_AdjacentMarks_PadExactlyOneSpaceAndKeepOffsets()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("A\u2122\u00AEB");

        // Assert: the later span pads its own left side; the offsets are those of the marks
        Assert.Equal([" trademark", " registered "], aligned.Spans.Select(span => span.Spoken));
        Assert.Equal([1, 2], aligned.Spans.Select(span => span.Start));
        Assert.Equal([1, 1], aligned.Spans.Select(span => span.Length));
        var spoken = aligned.ApplySpokenForms();
        Assert.Equal("A trademark registered B", spoken);
        Assert.DoesNotContain("  ", spoken, StringComparison.Ordinal);
    }

    /// <summary>Proves a name suffix directly before a credential consumes its period and keeps the name in one sentence, removing a tokenizer break between two credentials, while a suffix before a word that starts a sentence still ends the sentence.</summary>
    [Fact]
    public void TextNormalizer_Normalize_NameSuffixBeforeCredential_ConsumesPeriodAndKeepsNameTogether()
    {
        // Arrange
        const string suffixAndCredential = "John Smith Jr. Ph.D. spoke.";
        const string twoCredentials = "Ann Lee Ph.D. M.D. spoke.";
        const string suffixBeforeStarter = "I met John Smith Jr. He left.";
        var tokenizerBreaks = NormalizationHarness.TokenizerBreaks(twoCredentials);

        // Act
        var first = NormalizationHarness.Normalize(suffixAndCredential);
        var second = NormalizationHarness.Normalize(twoCredentials);
        var third = NormalizationHarness.Normalize(suffixBeforeStarter);

        // Assert: "Jr." is consumed with its period and no break is forced after it
        Assert.Equal("Jr.", suffixAndCredential.Substring(first.Spans[0].Start, first.Spans[0].Length));
        Assert.Empty(first.ForcedBreaks);
        Assert.Empty(first.ReconcileBreaks(NormalizationHarness.TokenizerBreaks(suffixAndCredential)));

        // Assert: the tokenizer's break between the two credentials is removed
        Assert.NotEmpty(tokenizerBreaks);
        Assert.Equal(tokenizerBreaks, second.SuppressedBreaks);
        Assert.Empty(second.ReconcileBreaks(tokenizerBreaks));

        // Assert: a suffix before a word that starts a sentence still forces the break before "He"
        Assert.Equal([suffixBeforeStarter.IndexOf("He", StringComparison.Ordinal)], third.ReconcileBreaks(NormalizationHarness.TokenizerBreaks(suffixBeforeStarter)));
    }

    /// <summary>Proves a slash between two plain words is spoken, and every other slash use is left alone (the golden file holds the other slash forms).</summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("he/she", "he slash she")]
    [InlineData("km/h", "km/h")]
    [InlineData("and/or", "and or")]
    public void TextNormalizer_Normalize_Slash_IsSpokenOnlyBetweenWords(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves each side of a slash word pair that is an initialism is decided as a token of its own - spelled when it is
    ///     listed or has no vowel, with the slash spoken between - and that every other pair, an acronym read as a word, a
    ///     shouted sentence and a single letter side keep their reading.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice=am_adam, SCP-049 flags-4 row 2 (<c>missing/KIA</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("deemed missing/KIA.", "deemed missing slash K I A.")]
    [InlineData("They were KIA/MIA.", "They were K I A slash M I A.")]
    [InlineData("KIA/WIA counts.", "K I A slash W I A counts.")]
    [InlineData("the DOA/POW file", "the D O A slash P O W file")]
    [InlineData("the CEO/CFO team", "the C E O slash C F O team")]
    [InlineData("read TV/PC news", "read T V slash P C news")]
    [InlineData("the US/UK deal", "the U S slash U K deal")]
    [InlineData("the PCs/MPs here", "the P C's slash M P's here")]
    [InlineData("pick he/she or and/or either/or", "pick he slash she or and or either slash or")]
    [InlineData("speed in km/h and kg/m", "speed in km/h and kg/m")]
    [InlineData("an A/V cable and an I/O port", "an A/V cable and an I/O port")]
    [InlineData("NASA/ESA agree", "NASA slash ESA agree")]
    [InlineData("the Yes/No box", "the Yes slash No box")]
    [InlineData("THE US/IT TEAM IS HERE", "THE US slash IT TEAM IS HERE")]
    [InlineData("SO TV/PC IS NOT HERE", "SO T V slash P C IS NOT HERE")]
    [InlineData("A 1/2 share", "A one half share")]
    public void TextNormalizer_Normalize_InitialismsInASlashPair_AreSpelled(string text, string spoken)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert: the spelled spans hold letters only, the slash is its own span
        Assert.Equal(spoken, aligned.ApplySpokenForms());
        Assert.All(aligned.Spans.Where(span => span.Kind == NormalizationKind.Initialism && span.Spelled), span =>
            Assert.True(span.Spoken.Trim().All(character => character is >= 'A' and <= 'Z' or ' ')));
    }

    /// <summary>Proves a slash pair of initialisms is three spans in text order: the letters, the slash and the letters.</summary>
    [Fact]
    public void TextNormalizer_Normalize_InitialismSlashPair_EmitsThreeSpans()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("a missing/KIA b");

        // Assert
        Assert.Collection(
            aligned.Spans,
            slash =>
            {
                Assert.Equal(9, slash.Start);
                Assert.Equal(1, slash.Length);
                Assert.Equal("slash", slash.Spoken.Trim());
            },
            letters =>
            {
                Assert.Equal(10, letters.Start);
                Assert.Equal(3, letters.Length);
                Assert.Equal("K I A", letters.Spoken.Trim());
                Assert.True(letters.Spelled);
            });
    }

    /// <summary>
    ///     Proves a Roman numeral from 2 to 39 after a designator noun or <c>World War</c> is read as its cardinal, in the
    ///     contexts where a numeral is the number of a member of a series, with the designator in any case, before a mark and
    ///     at the end of a sentence, and in a name joined to it by a hyphen.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice=am_adam, SCP-049 flags-3 row 1 (<c>Class III</c>)
    ///     and flags-4 row 1 (<c>AR-II</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("within a Class III harness", "within a Class three harness")]
    [InlineData("a Type II diabetes", "a Type two diabetes")]
    [InlineData("class II and Level XX", "class two and Level twenty")]
    [InlineData("Chapter IV: Part VII, Act II, Scene III.", "Chapter four: Part seven, Act two, Scene three.")]
    [InlineData("Section IX of Article XXXIX and Book XIV", "Section nine of Article thirty nine and Book fourteen")]
    [InlineData("Phase II, Stage III, Tier IV, Grade V", "Phase two, Stage three, Tier four, Grade V")]
    [InlineData("Appendix VI and Volume XXIV and Category XIX", "Appendix six and Volume twenty four and Category nineteen")]
    [InlineData("Mark II tank", "Mark two tank")]
    [InlineData("CLASS III", "CLASS three")]
    [InlineData("World War II and World War I and World War III", "World War two and World War one and World War three")]
    [InlineData("world war ii and world war II", "world war ii and world war two")]
    [InlineData("in AR-II sites and MK-IV tanks", "in A R two sites and M K four tanks")]
    [InlineData("the XM-VII and AR-II's range", "the XM-VII and A R two's range")]
    [InlineData("the SU-XXVII and F-IV", "the S U twenty seven and F four")]
    [InlineData("Title IX applies, as does Title IV.", "Title nine applies, as does Title four.")]
    [InlineData("Read Chapter XLII, Part LI, Book XC and Section XL.", "Read Chapter forty two, Part fifty one, Book ninety and Section forty.")]
    [InlineData("The Super Bowl LVIII halftime and Super Bowl L.", "The Super Bowl fifty eight halftime and Super Bowl fifty.")]
    [InlineData("File SCP-045-IV was moved.", "File S C P zero four five dash four was moved.")]
    [InlineData("SCP-045-IX and SCP-045-XXXIX's file", "S C P zero four five dash nine and S C P zero four five dash thirty nine's file")]
    [InlineData("MK-12-3-IV and ID-123-IX", "M K twelve dash three dash four and I D one hundred twenty three dash nine")]
    public void TextNormalizer_Normalize_RomanNumeralInAContext_IsReadAsACardinal(string text, string spoken)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert: the numeral span is a number, the spelled span of a name holds letters only
        Assert.Equal(spoken, aligned.ApplySpokenForms());
        Assert.All(aligned.Spans.Where(span => span.Kind == NormalizationKind.Number), span => Assert.False(span.Spelled));
        Assert.All(aligned.Spans.Where(span => span.Spelled), span => Assert.All(span.Spoken.Trim(), character => Assert.True(character is >= 'A' and <= 'Z' or ' ')));
    }

    /// <summary>
    ///     Proves a Roman numeral is read in no other case: a single letter (<c>Vitamin C</c>, <c>Type D</c>, <c>Chapter I</c>,
    ///     <c>Malcolm X</c>), a word or initialism made of numeral letters (<c>MIX</c>, <c>CIVIL</c>, <c>DID</c>, <c>LIVID</c>,
    ///     <c>MI</c>, <c>DC</c>, <c>CD</c>, <c>MD</c>, <c>CV</c>, <c>LCD</c>, <c>XL</c>), a numeral above 39 or in a
    ///     non-canonical form, a numeral without a designator or a ruler's name (<c>Rocky II</c>, <c>Final Fantasy VII</c>,
    ///     <c>Apollo XI</c>, <c>IV fluids</c>), a surname before it (<c>Henry Ford II</c>), a plural
    ///     or other word before it, a lower-case or mixed-case numeral, a mark or a line break between the two, and a hyphen
    ///     name of numeral letters only.
    /// </summary>
    /// <param name="text">The text, which must be left as written.</param>
    [Theory]
    [InlineData("Vitamin C and Type D and Chapter I and Malcolm X and Generation X")]
    [InlineData("Level V and Act V and Phase X and Class L and Class C and Class D and Class M")]
    [InlineData("a DID patient, a MIX tape, a CIVIL case, LIVID, MI, DC, MD, CV, XL")]
    [InlineData("Class MIX and Class CIVIL and Class DID and Class LIVID and Class MI and Class DC and Class MD")]
    [InlineData("Class CV and Class XL and Class XC and Class MMMM")]
    [InlineData("Class XL, Level LVII, Chapter CDXL")]
    [InlineData("Class IIII, Class VX, Class IXX, Class XXXX, Class IL, Class IC, Class VV")]
    [InlineData("Rocky II, Final Fantasy VII, Apollo XI, Henry Ford II, Martin Luther King III, Louis Armstrong II, Super Bowl C")]
    [InlineData("IV fluids and an IV drip and VII sins")]
    [InlineData("the Classes III and the Class's III and two Classes III")]
    [InlineData("Class iii and Class Iii and Class iII and chapter Iv")]
    [InlineData("Class\nIII and Class  III and Class - III and Class, III and Class. III")]
    [InlineData("the CD-II disc and X-ray and V-neck and T-SQL and CD-ROM and AC-DC and WI-FI")]
    [InlineData("the AR-XL and AR-I and AR-V and AR-LVII and AR-CDXL and Ar-II and AR-ii and AR-IIII")]
    [InlineData("the ABCD-II and AR-II-B and -II")]
    [InlineData("The Class of the Part and the Level of the Mark")]
    [InlineData("an IV drip, MIX, CIVIL and DID, then IX and XLII with no designator")]
    [InlineData("Title I and Title V and Title X and Section L and Chapter I")]
    [InlineData("Size XL and Class XL and Level LI and Grade XC and Category LX and Mark XLII")]
    [InlineData("Chapter C and Chapter CI and Chapter IIII and Chapter XXXX and Chapter IC and Chapter VX")]
    [InlineData("Titles IX and title ix and Title Ix and Title iX")]
    [InlineData("SCP-045-IIII and SCP-045-iv and Ar-II and pre-SCP-045-IIII")]
    public void TextNormalizer_Normalize_RomanNumeralWithoutItsContext_IsLeftAsWritten(string text)
    {
        // Act / Assert
        Assert.Equal(text, Spoken(text));
    }

    /// <summary>
    ///     Proves the groups after a digit group that are not a canonical Roman numeral of two or more letters with a value of 2 to
    ///     39 keep their spelled-letter reading, and the hyphen after a letter group is still not spoken: a single letter, a
    ///     value above 39, and a group after a letter group (<c>SCP-045-XL</c>, <c>SCP-045-I</c>, <c>SCP-093-EX</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("SCP-045-XL and SCP-045-I and SCP-045-V", "S C P zero four five X L and S C P zero four five I and S C P zero four five V")]
    [InlineData("SCP-093-EX and SCP-093-D and SCP-093-T2", "S C P zero nine three E X and S C P zero nine three D and S C P zero nine three T two")]
    [InlineData("SCP-IV and MK-IV and SCP-045-2", "S C P four and M K four and S C P zero four five dash two")]
    public void TextNormalizer_Normalize_LaterGroupThatIsNotACanonicalNumeral_KeepsItsSpelledReading(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves a Roman numeral that is a regnal number is read as <i>the</i> and its ordinal, directly after the given name of
    ///     a ruler and after one to three capitalized words that follow a title, before a mark, a possessive and the end of the
    ///     text; a single <c>I</c> is read only after a title and a listed name.
    ///     Origin: Word-probe listening 2026-12-07, kokoro-onnx-v1_0-en, voice=am_adam, items 13 (<c>Henry VIII</c>) and 14
    ///     (<c>Elizabeth II</c>); the sentences here are authored for the test.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Henry VIII ruled.", "Henry the eighth ruled.")]
    [InlineData("Elizabeth II reigned.", "Elizabeth the second reigned.")]
    [InlineData("Louis XIV built it, Charles III and Pius XII.", "Louis the fourteenth built it, Charles the third and Pius the twelfth.")]
    [InlineData("Henry VIII's wives and Edward VI's tutor.", "Henry the eighth's wives and Edward the sixth's tutor.")]
    [InlineData("She read about Richard III", "She read about Richard the third")]
    [InlineData("Shakespeare wrote Henry V.", "Shakespeare wrote Henry the fifth.")]
    [InlineData("Henry V was a king, and Pius X a pope.", "Henry the fifth was a king, and Pius the tenth a pope.")]
    [InlineData("Pope John Paul II and Pope John XXIII", "Pope John Paul the second and Pope John the twenty third")]
    [InlineData("King Zog II and Empress Maria Theresa III and Queen Elizabeth I", "King Zog the second and Empress Maria Theresa the third and Queen Elizabeth the first")]
    [InlineData("King Henry I went home and Queen Mary II died.", "King Henry the first went home and Queen Mary the second died.")]
    [InlineData("the Tsar Ivan IV, the Kaiser Wilhelm II", "the Tsar Ivan the fourth, the Kaiser Wilhelm the second")]
    [InlineData("HENRY VIII and Elizabeth\u00A0II", "HENRY the eighth and Elizabeth\u00A0II")]
    public void TextNormalizer_Normalize_RegnalNumber_IsTheOrdinal(string text, string spoken)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert: every numeral is one number span that is not spelled
        Assert.Equal(spoken, aligned.ApplySpokenForms());
        Assert.All(aligned.Spans, span => Assert.Equal((NormalizationKind.Number, false), (span.Kind, span.Spelled)));
    }

    /// <summary>
    ///     Proves the regnal rule leaves what it must: a sequel, a brand or a person with a numeral (<c>Rocky II</c>,
    ///     <c>Malcolm X</c>, <c>Apollo XI</c>), a generational suffix after a surname, a single <c>I</c> without a title (the pronoun),
    ///     a single <c>V</c> or <c>X</c> that is followed by a capitalized word (a middle initial), lower or mixed case, a value
    ///     above 39, a non-canonical numeral, a numeral after a word that is neither a listed name nor after a title, a title
    ///     with more than three words before the numeral, and an abbreviation (<c>Henry V. Smith</c>).
    /// </summary>
    /// <param name="text">The text, which must be left as written.</param>
    [Theory]
    [InlineData("Then Henry I went home and Mary I think.")]
    [InlineData("Rocky II, Malcolm X, Apollo XI, Final Fantasy VII and Victoria II.")]
    [InlineData("Henry Ford II and Louis Armstrong II and George Foreman III.")]
    [InlineData("Francis X Bushman and Henry V Smith and Pius X Society")]
    [InlineData("henry viii and Henry Viii and HENRY viii and Elizabeth iI")]
    [InlineData("Edward XL, Henry IIII, Henry IIX, Henry LVIII and Charles XXXX")]
    [InlineData("King Kong I and the King I met")]
    [InlineData("King of the Large Old Hill II and the Kings Zog II")]
    [InlineData("Henry V. Smith and Henry V. It was good.")]
    [InlineData("Henry, VIII and Henry - VIII and Henry\nVIII and Henry  VIII and Henry. VIII")]
    public void TextNormalizer_Normalize_RegnalNumberLookalikes_AreLeftAsWritten(string text)
    {
        // Act / Assert: nothing is read as a regnal number (an abbreviation or an initialism may still be spelled by its own rule)
        var aligned = NormalizationHarness.Normalize(text);
        Assert.DoesNotContain(aligned.Spans, span => span.Kind == NormalizationKind.Number);
    }

    /// <summary>
    ///     Proves exactly the canonical numerals from 2 to 39 are read after every listed name, with the expected ordinal from an
    ///     independent reference, a single <c>I</c> only after a title, and the designators and <c>World War</c> still give the
    ///     cardinal, so the two rules never meet.
    /// </summary>
    [Fact]
    public void TextNormalizer_Normalize_EveryRegnalNameAndValue_IsItsOrdinal()
    {
        // Arrange: the closed list of the design, written out as an independent reference
        var names = new[]
        {
            "Henry", "Edward", "Richard", "John", "William", "George", "Charles", "James", "Elizabeth", "Mary", "Stephen", "Louis",
            "Philip", "Francis", "Frederick", "Napoleon", "Peter", "Catherine", "Alexander", "Nicholas", "Paul", "Pius",
            "Benedict", "Gregory", "Leo", "Clement", "Innocent", "Urban", "Boniface", "Julius", "Sixtus", "Adrian",
            "Leopold", "Wilhelm", "Ferdinand", "Ivan", "Mehmed", "Suleiman", "Ramesses", "Ramses", "Thutmose", "Amenhotep",
            "Ptolemy", "Darius", "Xerxes", "Nebuchadnezzar", "Kamehameha", "Haakon", "Olav", "Harald", "Christian", "Gustav",
            "Constantine", "Otto", "Maximilian", "Joseph", "Albert",
        };

        // Act / Assert
        Assert.Equal(names.Length, names.Distinct().Count());
        foreach (var name in names)
        {
            for (var value = 2; value <= 39; value++)
            {
                Assert.Equal($"{name} the {ReferenceNumberWords.Ordinal((ulong)value)} ruled", Spoken($"{name} {RomanReference(value)} ruled"));
            }

            Assert.Equal($"{name} I ruled", Spoken($"{name} I ruled"));
            Assert.Equal($"King {name} the first ruled", Spoken($"King {name} I ruled"));
        }

        foreach (var title in new[] { "King", "Queen", "Pope", "Emperor", "Empress", "Tsar", "Czar", "Sultan", "Shah", "Pharaoh", "Kaiser" })
        {
            Assert.Equal($"{title} Zog the second ruled", Spoken($"{title} Zog II ruled"));
        }
    }

    /// <summary>
    ///     Proves <c>Super Bowl</c> is a designator that takes a canonical numeral up to 99 as its cardinal, for every value from
    ///     1 to 99 against an independent reference, and nothing above 99 or non-canonical.
    /// </summary>
    [Fact]
    public void TextNormalizer_Normalize_SuperBowlNumerals_AreCardinalsUpTo99()
    {
        // Act / Assert
        for (var value = 1; value <= 99; value++)
        {
            Assert.Equal($"Super Bowl {ReferenceNumberWords.Cardinal((ulong)value)} was played", Spoken($"Super Bowl {RomanReference(value)} was played"));
        }

        Assert.Equal("Super Bowl C and Super Bowl IIII and Super Bowl CI", Spoken("Super Bowl C and Super Bowl IIII and Super Bowl CI"));
        Assert.Equal("super bowl lviii", Spoken("super bowl lviii"));
    }

    /// <summary>Proves a read regnal number is one number span over the numeral alone, so a possessive stays as written and the source is never rewritten.</summary>
    [Fact]
    public void TextNormalizer_Normalize_RegnalNumber_IsOneNumberSpanOverTheNumeral()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("Henry VIII's");

        // Assert
        var span = Assert.Single(aligned.Spans);
        Assert.Equal((6, 4, "the eighth", NormalizationKind.Number), (span.Start, span.Length, span.Spoken.Trim(), span.Kind));
        Assert.Equal(0, aligned.AmbiguousCount);
    }

    /// <summary>
    ///     Proves the cardinal of a Roman numeral after a designator is the cardinal of its value written with two or more letters
    ///     and every designator noun, in capitals and with the designator capitalized, lower case or shouted, with the
    ///     expected words from an independent reference: every value from 2 to 99 after a noun that numbers the divisions of a
    ///     written work or of a body of law (and <c>Title</c>), from 2 to 39 after the technical designators, and a value above
    ///     the maximum is left as written.
    /// </summary>
    [Fact]
    public void TextNormalizer_Normalize_EveryValueAfterEveryDesignator_IsItsCardinal()
    {
        // Arrange
        var narrative = new[] { "chapter", "part", "volume", "act", "scene", "book", "section", "appendix", "article", "title" };
        var technical = new[] { "class", "level", "type", "phase", "stage", "tier", "grade", "category", "mark" };

        // Act / Assert
        for (var value = 2; value <= 99; value++)
        {
            var numeral = RomanReference(value);
            if (numeral.Length < 2)
            {
                continue;
            }

            foreach (var designator in narrative.Concat(technical))
            {
                var maximum = narrative.Contains(designator) ? 99 : 39;
                foreach (var word in new[] { designator, char.ToUpperInvariant(designator[0]) + designator[1..], designator.ToUpperInvariant() })
                {
                    var expected = value <= maximum ? $"{word} {ReferenceNumberWords.Cardinal((ulong)value)}" : $"{word} {numeral}";
                    Assert.Equal(expected, Spoken($"{word} {numeral}"));
                }
            }
        }
    }

    /// <summary>Proves the spans of a read numeral: one number span, no ambiguity.</summary>
    [Fact]
    public void TextNormalizer_Normalize_RomanNumeral_IsOneNumberSpan()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("a Class III harness");

        // Assert
        var span = Assert.Single(aligned.Spans);
        Assert.Equal((8, 3, "three", NormalizationKind.Number), (span.Start, span.Length, span.Spoken.Trim(), span.Kind));
        Assert.Equal(0, aligned.AmbiguousCount);
    }

    /// <summary>Proves a hyphen name and numeral are two spans: the spelled letters, then the hyphen with the numeral, so no hyphen is left.</summary>
    [Fact]
    public void TextNormalizer_Normalize_HyphenatedRomanNumeral_IsLettersThenNumber()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("in AR-II sites");

        // Assert
        Assert.Collection(
            aligned.Spans,
            letters =>
            {
                Assert.Equal((3, 2, "A R", NormalizationKind.Initialism), (letters.Start, letters.Length, letters.Spoken.Trim(), letters.Kind));
                Assert.True(letters.Spelled);
            },
            number =>
            {
                Assert.Equal((5, 3, "two", NormalizationKind.Number), (number.Start, number.Length, number.Spoken.Trim(), number.Kind));
                Assert.False(number.Spelled);
            });
    }

    /// <summary>
    ///     Proves the rule never changes a text that has no designator-and-numeral or hyphen-name-and-numeral pair, over every
    ///     token made only of the numeral letters up to four letters long (the numerals and the words that look like
    ///     them): such a token alone, or after a word that is not a designator, is left as written.
    /// </summary>
    [Fact]
    public void TextNormalizer_Normalize_NumeralLettersWithoutAContext_AreNeverChanged()
    {
        // Arrange
        var tokens = NumeralLetterTokens(4).ToList();

        // Act / Assert
        Assert.Equal(7 + 49 + 343 + 2401, tokens.Count);
        foreach (var token in tokens)
        {
            // A listed initialism made of numeral letters (ID, CD, LCD) may be spelled by its own rule; never read as a number
            AssertWrittenOrSpelled($"Hello {token}", "Hello ", token);
            AssertWrittenOrSpelled($"They went to the {token} is here", "They went to the ", token, " is here");
        }
    }

    /// <summary>
    ///     Proves exactly the canonical numerals from 2 to 39 are read after a designator, over every token made only of the
    ///     numeral letters up to four letters long (and the longer numerals), against the independent reference conversion of
    ///     the values: nothing else, and no value that is not a numeral, changes.
    /// </summary>
    [Fact]
    public void TextNormalizer_Normalize_NumeralLettersAfterADesignator_AreReadExactlyWhenCanonicalFrom2To39()
    {
        // Arrange
        var canonical = Enumerable.Range(2, 38).Where(value => RomanReference(value).Length >= 2).ToDictionary(RomanReference, value => value);

        // Act / Assert
        foreach (var token in NumeralLetterTokens(4).Where(token => token.Length >= 2).Concat(canonical.Keys).Distinct())
        {
            if (canonical.TryGetValue(token, out var value))
            {
                Assert.Equal($"Class {ReferenceNumberWords.Cardinal((ulong)value)}", Spoken($"Class {token}"));
            }
            else
            {
                AssertWrittenOrSpelled($"Class {token}", "Class ", token);
            }
        }
    }

    /// <summary>Asserts a text is spoken as written, or with the token spelled by its letters (a listed initialism such as <c>ID</c>).</summary>
    /// <param name="text">The text.</param>
    /// <param name="before">The text before the token.</param>
    /// <param name="token">The token.</param>
    /// <param name="after">The text after the token.</param>
    private static void AssertWrittenOrSpelled(string text, string before, string token, string after = "")
    {
        var spoken = Spoken(text);
        Assert.True(spoken == text || spoken == before + string.Join(' ', token.ToCharArray()) + after, $"'{text}' was spoken '{spoken}'");
    }

    /// <summary>The seven letters of the Roman numerals.</summary>
    private static readonly string[] NumeralLetters = ["I", "V", "X", "L", "C", "D", "M"];

    /// <summary>Gets every string of one to <paramref name="length"/> numeral letters.</summary>
    /// <param name="length">The longest length.</param>
    /// <returns>The strings, shortest first.</returns>
    private static IEnumerable<string> NumeralLetterTokens(int length)
    {
        var current = new List<string> { string.Empty };
        for (var i = 0; i < length; i++)
        {
            current = [.. current.SelectMany(prefix => NumeralLetters.Select(letter => prefix + letter))];
            foreach (var token in current)
            {
                yield return token;
            }
        }
    }

    /// <summary>Writes a value from 1 to 99 as a Roman numeral, by an independent method (the subtractive table).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The numeral.</returns>
    private static string RomanReference(int value)
    {
        var table = new (int Value, string Numeral)[] { (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") };
        var result = new System.Text.StringBuilder();
        foreach (var (unit, numeral) in table)
        {
            while (value >= unit)
            {
                result.Append(numeral);
                value -= unit;
            }
        }

        return result.ToString();
    }

    /// <summary>Proves invisible characters are dropped explicitly (one span per run) and the joiners that glue emoji are kept.</summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    /// <param name="spans">The expected number of spans.</param>
    [Theory]
    [InlineData("a\u200B\u200B\u200Bb", "ab", 1)]
    [InlineData("a\u200Bb\u00ADc", "abc", 2)]
    [InlineData("a\u200Db", "a\u200Db", 0)]
    public void TextNormalizer_Normalize_InvisibleCharacters_AreDroppedExplicitly(string text, string spoken, int spans)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert
        Assert.Equal(spoken, aligned.ApplySpokenForms());
        Assert.Equal(spans, aligned.Spans.Count);
        Assert.All(aligned.Spans, span => Assert.Equal(NormalizationKind.Dropped, span.Kind));
    }

    /// <summary>Proves typographic apostrophes are canonicalized inside clitics and elisions, and quote marks stay (the golden file holds the other apostrophe forms).</summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("it\u2019s", "it's")]
    [InlineData("\u2019Tis the season", "'Tis the season")]
    [InlineData("dogs\u2019", "dogs\u2019")]
    [InlineData("\u2018quoted\u2019", "\u2018quoted\u2019")]
    public void TextNormalizer_Normalize_Apostrophes_AreCanonicalizedOnlyInsideWords(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>Proves clitics are classified from the neighboring words only.</summary>
    /// <param name="text">The text.</param>
    /// <param name="clitic">The apostrophe-bearing token.</param>
    /// <param name="expected">The expected role.</param>
    [Theory]
    [InlineData("I don't know", "n't", CliticKind.Not)]
    [InlineData("we're here", "'re", CliticKind.Are)]
    [InlineData("we've gone", "'ve", CliticKind.Have)]
    [InlineData("we'll go", "'ll", CliticKind.Will)]
    [InlineData("I'm here", "'m", CliticKind.Am)]
    [InlineData("I'd go", "'d", CliticKind.Would)]
    [InlineData("I'd better go", "'d", CliticKind.Had)]
    [InlineData("It's cold", "'s", CliticKind.Is)]
    [InlineData("It's been cold", "'s", CliticKind.Has)]
    [InlineData("He's never been", "'s", CliticKind.Has)]
    [InlineData("Let's go", "'s", CliticKind.Us)]
    [InlineData("John's book", "'s", CliticKind.Possessive)]
    [InlineData("John's going home", "'s", CliticKind.Is)]
    [InlineData("It\u2019s cold", "\u2019s", CliticKind.Is)]
    public void TextNormalizer_Normalize_Clitics_AreClassifiedFromContext(string text, string clitic, CliticKind expected)
    {
        // Arrange
        var tokens = NormalizationHarness.Tokenize(text);

        // Act
        var aligned = NormalizationHarness.Normalize(text, classifyClitics: true);

        // Assert: exactly one clitic is marked, it is the expected token, and its role is the expected one
        var mark = Assert.Single(aligned.Clitics);
        Assert.Equal(clitic, text.Substring(mark.Start, mark.Length));
        Assert.Equal(expected, mark.Kind);
        Assert.Contains(tokens, token => token.Start == mark.Start && token.Length == mark.Length);
    }

    /// <summary>Proves clitics are not classified unless requested, while apostrophes are still canonicalized.</summary>
    [Fact]
    public void TextNormalizer_Normalize_CliticsNotRequested_RecordsNoCliticsButStillCanonicalizes()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("It\u2019s cold and I don\u2019t mind", classifyClitics: false);

        // Assert
        Assert.Empty(aligned.Clitics);
        Assert.Equal("It's cold and I don't mind", aligned.ApplySpokenForms());
    }

    /// <summary>Proves a sentence-final suffix keeps its period outside the span and a mid-sentence one consumes it, for both token shapes.</summary>
    [Fact]
    public void TextNormalizer_Normalize_SuffixPeriod_IsKeptAtSentenceEndAndConsumedMidSentence()
    {
        // Arrange
        const string ending = "I live on Main St. It is nice.";
        const string middle = "Elm St. is closed.";
        const string separate = "Walk down Elm Ave. today.";
        const string separateEnding = "We met on Sunset Blvd. Everyone came.";

        // Act
        var kept = NormalizationHarness.Normalize(ending).Spans.Single();
        var consumed = NormalizationHarness.Normalize(middle).Spans.Single();
        var separateConsumed = NormalizationHarness.Normalize(separate).Spans.Single();
        var separateKept = NormalizationHarness.Normalize(separateEnding).Spans.Single();

        // Assert: spans name the exact source characters
        Assert.Equal("St", ending.Substring(kept.Start, kept.Length));
        Assert.Equal("St.", middle.Substring(consumed.Start, consumed.Length));
        Assert.Equal("Ave.", separate.Substring(separateConsumed.Start, separateConsumed.Length));
        Assert.Equal("Blvd", separateEnding.Substring(separateKept.Start, separateKept.Length));
    }

    /// <summary>Proves a prefix title always consumes its period and removes a tokenizer break after it.</summary>
    [Fact]
    public void TextNormalizer_Normalize_PrefixTitle_ConsumesPeriodAndSuppressesTokenizerBreak()
    {
        // Arrange: the tokenizer splits "Sen" "." and breaks before "Smith"
        const string text = "Sen. Smith spoke.";
        var tokenizerBreaks = NormalizationHarness.TokenizerBreaks(text);

        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert
        Assert.Equal("Sen.", text.Substring(aligned.Spans[0].Start, aligned.Spans[0].Length));
        Assert.Equal(tokenizerBreaks, aligned.SuppressedBreaks);
        Assert.Empty(aligned.ReconcileBreaks(tokenizerBreaks));
    }

    /// <summary>Proves a suffix forces a break before a capitalized next word only when none exists, and never before a lower-case or digit word.</summary>
    [Fact]
    public void TextNormalizer_Normalize_SuffixBeforeNextWord_ForcesBreakOnlyBeforeCapitalizedWord()
    {
        // Act
        var capital = NormalizationHarness.Normalize("Maple Dr. He likes it.");
        var lower = NormalizationHarness.Normalize("Maple Dr. is nice.");
        var digit = NormalizationHarness.Normalize("Maple Dr. 5 times.");

        // Assert
        Assert.Equal([10], capital.ForcedBreaks);
        Assert.Empty(lower.ForcedBreaks);
        Assert.Empty(digit.ForcedBreaks);
    }

    /// <summary>
    ///     Proves the title and noun abbreviations added for the word-probe findings read like the older rows: a title consumes its
    ///     period and removes the tokenizer break after it (so <c>Rep. Smith</c> is one phrase), a noun is spoken in full mid-sentence
    ///     and at a sentence end, and the guards keep the title forms off the ordinary words (<c>Rep. of Ireland</c>, <c>5 sec.</c>).
    ///     Origin: Word-probe listening 2026-12-07, kokoro-onnx-v1_0-en, voice=am_adam, items 17 to 19 (<c>Rep.</c>, <c>Govt.</c>,
    ///     <c>Qty</c>); the sentences here are authored for the test.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Rep. Smith voted no.", "Representative Smith voted no.")]
    [InlineData("The Reps. Smith and Jones voted.", "The Representatives Smith and Jones voted.")]
    [InlineData("Hon. Judge Brown presided.", "Honorable Judge Brown presided.")]
    [InlineData("Det. Jones, Pvt. Lee, Cdr. Ray, Insp. Gadget, Brig. Hart and Atty. Gray met.", "Detective Jones, Private Lee, Commander Ray, Inspector Gadget, Brigadier Hart and Attorney Gray met.")]
    [InlineData("Msgr. Kelly, Fr. Tuck, Amb. Rice, Del. Wu and Sec. Clark spoke.", "Monsignor Kelly, Father Tuck, Ambassador Rice, Delegate Wu and Secretary Clark spoke.")]
    [InlineData("The Govt. of India and the govt. said so.", "The Government of India and the government said so.")]
    [InlineData("Ask the Univ. of Texas about the avg. price incl. tax.", "Ask the University of Texas about the average price including tax.")]
    [InlineData("Qty. 5 and QTY 5 and Qty 5 and qty. 5 are listed.", "Quantity five and Quantity five and Quantity five and quantity five are listed.")]
    public void TextNormalizer_Normalize_TitleAndNounAbbreviations_AreSpokenInFull(string text, string spoken)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert
        Assert.Equal(spoken, aligned.ApplySpokenForms());
        Assert.Equal(0, aligned.AmbiguousCount);
    }

    /// <summary>Proves a title abbreviation consumes its period and leaves no break after it, and a sentence-final noun abbreviation keeps the sentence end.</summary>
    [Fact]
    public void TextNormalizer_Normalize_NewTitleAndNounRows_KeepTheSentenceStructure()
    {
        // Arrange
        const string title = "Rep. Smith spoke. Det. Jones left.";
        var breaks = NormalizationHarness.TokenizerBreaks(title);

        // Act
        var aligned = NormalizationHarness.Normalize(title);
        var ending = NormalizationHarness.Normalize("He works for the govt. Then he left.");

        // Assert: the period belongs to the span and the break after each title is suppressed
        Assert.Equal("Rep.", title.Substring(aligned.Spans[0].Start, aligned.Spans[0].Length));
        Assert.Equal("Rep. Smith spoke.\u00A6Det. Jones left.", NormalizationHarness.JoinSentences(title, aligned.ReconcileBreaks(breaks)));
        Assert.Equal("He works for the government. Then he left.", ending.ApplySpokenForms());
    }

    /// <summary>
    ///     Proves the guards and the closed table leave the ordinary words alone: a title with a lower-case word after it, the seconds of a
    ///     number, the plain words that spell like a form without its period or case, and the lower-case form of a title.
    /// </summary>
    /// <param name="text">The text, which must be left as written (no abbreviation span).</param>
    [Theory]
    [InlineData("The Rep. of Ireland won and the Hon. lady spoke.")]
    [InlineData("Wait 5 Sec. Clark came and 10 sec. later.")]
    [InlineData("Do ten reps, and the rep said hon, fr and del and sec.")]
    [InlineData("The sec. hand and fr. and det. and hon. are lower case.")]
    [InlineData("Avg price and Govt policy and Univ students and Incl tax.")]
    public void TextNormalizer_Normalize_TitleAndNounLookalikes_AreLeftAsWritten(string text)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert: no abbreviation span (a number or unit span may exist)
        Assert.DoesNotContain(aligned.Spans, span => span.Kind == NormalizationKind.Abbreviation);
    }

    /// <summary>Proves the word reading of <c>No.</c> adds a break but no span.</summary>
    [Fact]
    public void TextNormalizer_Normalize_WordReading_ForcesBreakWithoutSpan()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("No. I don't know.");

        // Assert
        Assert.Empty(aligned.Spans);
        Assert.Equal([4], aligned.ForcedBreaks);
    }

    /// <summary>Proves the ambiguity counter counts defaults and competing cues once each and not clear readings.</summary>
    [Fact]
    public void TextNormalizer_Normalize_AmbiguousResolutions_AreCountedOnce()
    {
        // Act / Assert
        Assert.Equal(0, NormalizationHarness.Normalize("Dr. Smith lives on Main St. It is nice.").AmbiguousCount);
        Assert.Equal(1, NormalizationHarness.Normalize("They St. said so.").AmbiguousCount);
        Assert.Equal(2, NormalizationHarness.Normalize("They St. said so. They Dr. said so.").AmbiguousCount);
    }

    /// <summary>Proves a dotted initialism without its own period needs the separate period token, and consumes or keeps it by the sentence rule; a dotted form with no period token after it is left alone.</summary>
    [Fact]
    public void TextNormalizer_Normalize_DottedInitialismWithSeparatePeriod_IsHandled()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("Meet at 5 p.m. Then sleep.");
        var withoutPeriodToken = NormalizationHarness.Normalize("the x.y thing");

        // Assert: the hour is read by the numeric rule and the dotted form by the initialism rule
        Assert.Equal(2, aligned.Spans.Count);
        Assert.Equal(NormalizationKind.Number, aligned.Spans[0].Kind);
        Assert.Equal("five", aligned.Spans[0].Spoken);
        var span = aligned.Spans[1];
        Assert.Equal(NormalizationKind.Initialism, span.Kind);
        Assert.Equal("P M", span.Spoken);
        Assert.Empty(withoutPeriodToken.Spans);
    }

    /// <summary>Proves a pre-canceled token throws before any work.</summary>
    [Fact]
    public void TextNormalizer_Normalize_PreCanceledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        const string text = "Dr. Smith";
        var tokens = NormalizationHarness.Tokenize(text);

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => TextNormalizer.Default.Normalize(text, tokens, false, cancellation.Token));
    }

    /// <summary>Proves cancellation requested while a long text is being normalized ends the request with OperationCanceledException instead of a result.</summary>
    [Fact]
    public void TextNormalizer_Normalize_CanceledMidPass_ThrowsOperationCanceledException()
    {
        // Arrange: 1,000 one-letter tokens; the observer cancels while an early token is visited
        var text = string.Concat(Enumerable.Repeat("a ", 1000));
        var tokens = Enumerable.Range(0, 1000).Select(i => new NormalizationToken(i * 2, 1, i == 0)).ToArray();
        using var cancellation = new CancellationTokenSource();
        var normalizer = new TextNormalizer(
            AbbreviationResolver.Default,
            AcronymRecognizer.Default,
            index =>
            {
                if (index == 10)
                {
                    cancellation.Cancel();
                }
            });

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => normalizer.Normalize(text, tokens, false, cancellation.Token));
    }

    /// <summary>Proves a numeric token is recognized before the abbreviation lexicon: <c>5 ft.</c> is a unit while <c>Ft. Worth</c> is still Fort, and <c>No. 5</c> reads both.</summary>
    [Fact]
    public void TextNormalizer_Normalize_NumericTokens_AreRecognizedBeforeAbbreviations()
    {
        // Act
        var unit = NormalizationHarness.Normalize("He is 5 ft. tall.");
        var fort = NormalizationHarness.Normalize("Ft. Worth is far.");
        var reference = NormalizationHarness.Normalize("Item No. 5 shipped.");

        // Assert: the unit rule owns "ft." after a number; the lexicon owns it before a name; both rules fire in a reference
        Assert.Equal("He is five feet tall.", unit.ApplySpokenForms());
        Assert.Equal([NormalizationKind.Number, NormalizationKind.Unit], unit.Spans.Select(span => span.Kind));
        Assert.Equal("Fort Worth is far.", fort.ApplySpokenForms());
        Assert.Equal(NormalizationKind.Abbreviation, Assert.Single(fort.Spans).Kind);
        Assert.Equal("Item Number five shipped.", reference.ApplySpokenForms());
    }

    /// <summary>Proves a URL, an e-mail address and a bare domain are spoken as their pieces before any other rule can claim the token, while file names and dotted names with an unknown ending are left as written.</summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Visit https://www.example.com/docs?id=7 today.", "Visit H T T P S:W W W dot example dot com slash docs question mark id equals 7 today.")]
    [InlineData("Mail john.smith@example.com, now.", "Mail john dot smith at example dot com, now.")]
    [InlineData("See www.example.org/a-b_c.", "See W W W dot example dot org slash a dash b underscore c.")]
    [InlineData("Visit example.com. Then relax.", "Visit example dot com. Then relax.")]
    [InlineData("Open report.pdf or Node.js now.", "Open report.pdf or Node.js now.")]
    public void TextNormalizer_Normalize_WebAddresses_AreSpokenAsTheirPieces(string text, string spoken)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert
        Assert.Equal(spoken, aligned.ApplySpokenForms());
        Assert.Equal(spoken == text, aligned.Spans.Count == 0);
    }

    /// <summary>Proves an identifier of capital letters and digits has its letters spelled and its digits read, and a name joined to a number by a hyphen has only the number read.</summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Use paper A4 and vitamin B12 with H2O and MP3.", "Use paper A four and vitamin B twelve with H two O and M P three.")]
    [InlineData("COVID-19 and Catch-22 spread.", "COVID nineteen and Catch twenty two spread.")]
    [InlineData("Item SCP-184 and the F-16.", "Item S C P one hundred eighty four and the F sixteen.")]
    [InlineData("The COVID19 wave.", "The COVID19 wave.")]
    public void TextNormalizer_Normalize_LettersAndDigits_AreSpelledAndRead(string text, string spoken)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert
        Assert.Equal(spoken, aligned.ApplySpokenForms());
        Assert.All(aligned.Spans, span => Assert.Equal(span.Kind == NormalizationKind.Initialism, span.Spoken.Trim().All(character => character is >= 'A' and <= 'Z' or ' ')));
    }

    /// <summary>
    ///     Proves the plural of an initialism is spoken as its letters and the clitic <c>'s</c>, in two adjacent spans (the spelled
    ///     letters, then the <c>'s</c>), and that acronyms read as words, mixed-case forms and the plural of a shouted token are left.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice=am_adam, flag K6.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Unlike other SCPs, most are safe.", "Unlike other S C P's, most are safe.")]
    [InlineData("The CDs and the URLs.", "The C D's and the U R L's.")]
    [InlineData("Seven MPs voted.", "Seven M P's voted.")]
    [InlineData("The SCPs' files.", "The S C P's' files.")]
    [InlineData("NASAs and PhDs stay.", "NASAs and PhDs stay.")]
    [InlineData("ONLY SCPs COUNT HERE.", "ONLY S C P's COUNT HERE.")]
    public void TextNormalizer_Normalize_PluralInitialisms_AreSpelledWithClitic(string text, string spoken)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert: the spelled spans stay letters only; the clitic span is the only other initialism span
        Assert.Equal(spoken, aligned.ApplySpokenForms());
        Assert.All(aligned.Spans.Where(span => span.Kind == NormalizationKind.Initialism), span =>
            Assert.True(span.Spelled ? span.Spoken.Trim().All(character => character is >= 'A' and <= 'Z' or ' ') : span.Spoken == "'s"));
    }

    /// <summary>
    ///     Proves a shouted run of capitals inside a mixed sentence leaves an ambiguous listed word as a word when the run has
    ///     at least three other words that cannot be initialisms, and that initialisms next to it, numbers, lower-case words,
    ///     punctuation and short shouts keep the spelled reading.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice=am_adam, flags-2 row 9 (<c>FOR I AM CHARLES LE SORCIER</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("I! that have lived for six hundred years, FOR I AM CHARLES LE SORCIER!", "I! that have lived for six hundred years, FOR I AM CHARLES LE SORCIER!")]
    [InlineData("He said \"FOR I AM THE KING OF ALL.\"", "He said \"FOR I AM THE KING OF ALL.\"")]
    [InlineData("Then he screamed STOP RIGHT NOW AM I CLEAR and left.", "Then he screamed STOP RIGHT NOW AM I CLEAR and left.")]
    [InlineData("They shouted DON'T YOU DARE LEAVE US NOW", "They shouted DON'T YOU DARE LEAVE US NOW")]
    [InlineData("Then IT CAME DOWN THE HILL AT US NOW.", "Then IT CAME DOWN THE HILL AT US NOW.")]
    [InlineData("Meet at 10 AM tomorrow.", "Meet at ten A M tomorrow.")]
    [InlineData("the AM radio and the US FBI CIA", "the A M radio and the U S F B I C I A")]
    [InlineData("Tune to AM, FM, CD and so on.", "Tune to A M, F M, C D and so on.")]
    [InlineData("We met at AM FM CD in the US NASA ESA today.", "We met at A M F M C D in the U S NASA ESA today.")]
    [InlineData("US citizens and the IT department", "U S citizens and the I T department")]
    [InlineData("he said I am tired", "he said I am tired")]
    [InlineData("He yelled I AM HERE to us all.", "He yelled I A M HERE to us all.")]
    [InlineData("NASA alone", "NASA alone")]
    public void TextNormalizer_Normalize_ShoutedRunInMixedSentence_LeavesAmbiguousWord(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves an ordinary vowel-less word (<c>BY</c>, <c>MY</c>, <c>WHY</c>, <c>TRY</c>, <c>SKY</c>; a closed list, because
    ///     Text.En has no dictionary) in a shouted run of capitals inside a mixed sentence is left as a word when the run has at
    ///     least two other words that cannot be initialisms, wherever it stands in the run, and keeps its spelled reading with
    ///     fewer, next to a number, a lower-case word, punctuation or only initialisms, and for a vowel-less token that is not on
    ///     the list. The listed ambiguous words still need three. A sentence that is all capitals needs no run.
    ///     Origin: Proofreader listening, kokoro-onnx-v1_0-en, voice=am_adam, issue 119 additional items (<c>NOTE BY TEST</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Read the sign: NOTE BY TEST SUBJECT.", "Read the sign: NOTE BY TEST SUBJECT.")]
    [InlineData("He wrote NOTE BY TEST on it.", "He wrote NOTE BY TEST on it.")]
    [InlineData("NOTE BY TEST SUBJECT.", "NOTE BY TEST SUBJECT.")]
    [InlineData("The sign said TRY AGAIN NOW please.", "The sign said TRY AGAIN NOW please.")]
    [InlineData("Then he cried WHY DID YOU GO today.", "Then he cried WHY DID YOU GO today.")]
    [InlineData("He shouted MY HOUSE IS BURNING.", "He shouted MY HOUSE IS BURNING.")]
    [InlineData("The label read KEEP YOUR EYES ON THE SKY today.", "The label read KEEP YOUR EYES ON THE SKY today.")]
    [InlineData("The sign said TRY AGAIN please.", "The sign said T R Y AGAIN please.")]
    [InlineData("The sign said NOTE BY please.", "The sign said NOTE B Y please.")]
    [InlineData("Wait until BY 2026 and the US and IT department.", "Wait until B Y twenty twenty six and the U S and I T department.")]
    [InlineData("Filed BY CIA FBI NSA today.", "Filed B Y C I A F B I N S A today.")]
    [InlineData("Read the sign: NOTE NYC TEST SUBJECT.", "Read the sign: NOTE N Y C TEST SUBJECT.")]
    [InlineData("Said, BY the way, and by now.", "Said, B Y the way, and by now.")]
    [InlineData("the US BY the book", "the U S B Y the book")]
    [InlineData("He yelled I AM HERE to us all.", "He yelled I A M HERE to us all.")]
    [InlineData("Say it NOTE BY TEST and the US NASA ESA today.", "Say it NOTE BY TEST and the U S NASA ESA today.")]
    public void TextNormalizer_Normalize_ShoutedRunWithAVowellessWord_LeavesTheWordWithTwoOtherWords(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves a lone capital <c>A</c> is the spelled letter (a one-letter initialism span, so the phonemizer says the letter
    ///     name) when it is a label and not the article: after a noun that is not shouted and not followed by a capitalized
    ///     word (<c>Lid A</c>, <c>Plan A</c>, <c>Vitamin A</c>, <c>Grade A</c>, <c>Appendix D and Option A</c>), after an
    ///     article or a determiner (<c>an A</c>, <c>the A team</c>), after a lower-case grammar word or the first word of a
    ///     sentence (<c>the answer is A</c>, <c>Choose A, B or C</c>), at the end of a sentence; and is left to the article in a
    ///     title case phrase (<c>Make A Wish</c>, <c>Return Of A King</c>, <c>Have A Nice Day</c>, <c>Alice Has A Cat</c>), a
    ///     sentence start, a shouted sentence, a hyphenated word (<c>A-list</c>), a lower-case <c>a</c>, a name with an initial
    ///     (<c>Mark A Smith</c>) and a word of one letter before it. The marked text shows each letter span in brackets.
    ///     Origin: Proofreader listening, kokoro-onnx-v1_0-en, voice=am_adam, issue 119 additional items (<c>Lid A</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="marked">The text with each lone-A letter span in square brackets.</param>
    [Theory]
    [InlineData("Lid A fits over tank B.", "Lid [A] fits over tank B.")]
    [InlineData("Plan A is ready, and Exhibit B follows.", "Plan [A] is ready, and Exhibit B follows.")]
    [InlineData("Take Vitamin A, Building C and Type O blood.", "Take Vitamin [A], Building C and Type O blood.")]
    [InlineData("Grade A beef and Appendix D and Option A.", "Grade [A] beef and Appendix D and Option [A].")]
    [InlineData("He got an A on the test, and she earned the A.", "He got an [A] on the test, and she earned the [A].")]
    [InlineData("This is a test of the A team and my A grade.", "This is a test of the [A] team and my [A] grade.")]
    [InlineData("I think the answer is A.", "I think the answer is [A].")]
    [InlineData("Choose A, B or C.", "Choose [A], B or C.")]
    [InlineData("He said A is for apple, in A major.", "He said [A] is for apple, in [A] major.")]
    [InlineData("Section A of the plan covers Plan A.", "Section [A] of the plan covers Plan [A].")]
    [InlineData("Make A Wish and WHAT A DAY.", "Make A Wish and WHAT A DAY.")]
    [InlineData("Have A Nice Day. Alice Has A Cat. Return Of A King. In A Nutshell.", "Have A Nice Day. Alice Has A Cat. Return Of A King. In A Nutshell.")]
    [InlineData("Sing Row A Boat and Get A Grip. It was A Tale Of Two Cities.", "Sing Row A Boat and Get A Grip. It was A Tale Of Two Cities.")]
    [InlineData("A Lid Was Found. A man came with a lid, a plan and a wish.", "A Lid Was Found. A man came with a lid, a plan and a wish.")]
    [InlineData("THE LID A FITS HERE. THE PLAN A IS READY NOW.", "THE LID A FITS HERE. THE PLAN A IS READY NOW.")]
    [InlineData("The A-list and the A-team, then Mark A Smith.", "The A-list and the A-team, then Mark A Smith.")]
    [InlineData("I A and so on.", "I A and so on.")]
    public void TextNormalizer_Normalize_LoneCapitalA_IsTheLetterOnlyAsALabel(string text, string marked)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert: the text itself is never rewritten and each letter span is one spelled initialism of the letter A
        var builder = new System.Text.StringBuilder(text);
        foreach (var span in aligned.Spans.Where(s => s.Kind == NormalizationKind.Initialism && s.Spelled && s.Length == 1 && s.Spoken.Trim() == "A").OrderByDescending(s => s.Start))
        {
            builder.Insert(span.Start + 1, ']').Insert(span.Start, '[');
        }

        Assert.Equal(marked, builder.ToString());
        Assert.Equal(text, aligned.ApplySpokenForms());
        Assert.Equal(0, aligned.AmbiguousCount);
    }

    /// <summary>Proves the spans of a label letter: one spelled one-character initialism span over the capital, nothing else changed.</summary>
    [Fact]
    public void TextNormalizer_Normalize_LabelLetterA_IsOneSpelledInitialismSpan()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("Lid A fits.");

        // Assert
        var span = Assert.Single(aligned.Spans);
        Assert.Equal((4, 1, "A", NormalizationKind.Initialism, true), (span.Start, span.Length, span.Spoken.Trim(), span.Kind, span.Spelled));
    }

    /// <summary>Proves the plural of an initialism is two touching spans: the letters, not padded on the right, and the <c>'s</c>.</summary>
    [Fact]
    public void TextNormalizer_Normalize_PluralInitialism_EmitsStemAndClitic()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("other SCPs, most");

        // Assert
        Assert.Collection(
            aligned.Spans,
            stem =>
            {
                Assert.Equal(6, stem.Start);
                Assert.Equal(3, stem.Length);
                Assert.Equal("S C P", stem.Spoken);
                Assert.True(stem.Spelled);
            },
            clitic =>
            {
                Assert.Equal(9, clitic.Start);
                Assert.Equal(1, clitic.Length);
                Assert.Equal("'s", clitic.Spoken);
                Assert.False(clitic.Spelled);
            });
    }

    /// <summary>
    ///     Proves a lower-case prefix before an initialism or an identifier is a word of its own and the hyphen goes, while an
    ///     acronym read as a word, a mixed-case name and an all-capital prefix are left as written.
    ///     Origin: Proofreader listening flags, kokoro-onnx-v1_0-en, voice=am_adam, flag K7.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Near pre-SCP-035 rates.", "Near pre S C P zero three five rates.")]
    [InlineData("The anti-SCP group and the ex-FBI agent.", "The anti S C P group and the ex F B I agent.")]
    [InlineData("A non-US firm and pro-EU votes.", "A non U S firm and pro E U votes.")]
    [InlineData("After pre-SCP-4715 and post-SCP-035-D.", "After pre S C P forty seven fifteen and post S C P zero three five D.")]
    [InlineData("Before pre-WW2 and pre-WWII, the pre-SCPs.", "Before pre W W two and pre W W I I, the pre S C P's.")]
    [InlineData("The anti-NATO and post-NASA, pre-COVID-19, non-ASCII, T-SQL.", "The anti-NATO and post-NASA, pre-COVID-19, non-ASCII, T-SQL.")]
    [InlineData("NEAR PRE-SCP-035 RATES.", "NEAR PRE-SCP-035 RATES.")]
    public void TextNormalizer_Normalize_PrefixBeforeInitialismOrIdentifier_IsItsOwnWord(string text, string spoken)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert: the prefix and its letters are never inside a span, and no span is left with a hyphen between two spoken words
        Assert.Equal(spoken, aligned.ApplySpokenForms());
        Assert.All(aligned.Spans, span => Assert.DoesNotContain("-", span.Spoken, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Proves the world war initialisms are spoken as words where they stand alone (<c>WWII</c> is <i>World War two</i>, the way
    ///     <c>World War II</c> is read), in the letter and the digit forms and at a sentence end, and that the forms with a
    ///     prefix, the other three-letter shapes and the unlisted forms are not: <c>pre-WWII</c> stays spelled (a documented
    ///     inconsistency), <c>WWW</c> is spelled by its own rule, and <c>WWE</c> and <c>WWIV</c>, which have no row, are left
    ///     exactly as they were.
    ///     Origin: Word-probe listening 2026-12-07, kokoro-onnx-v1_0-en, voice=am_adam, item 16 (<c>WWII</c> spelled as letters);
    ///     the sentences here are authored for the test.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("He fought in WWII.", "He fought in World War two.")]
    [InlineData("WWI began in 1914.", "World War one began in nineteen fourteen.")]
    [InlineData("WWIII and WW1 and WW2 and WW3.", "World War three and World War one and World War two and World War three.")]
    [InlineData("A WWII veteran and WWII's end.", "A World War two veteran and World War two's end.")]
    [InlineData("World War II and WWII agree.", "World War two and World War two agree.")]
    [InlineData("The pre-WWII and post-WWI years.", "The pre W W I I and post W W I years.")]
    [InlineData("The WWE and WWW and WWIV sites.", "The WWE and W W W and WWIV sites.")]
    public void TextNormalizer_Normalize_WorldWarInitialisms_AreSpokenAsWordsWhenStandalone(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>
    ///     Proves the chat abbreviations are spoken in full in the lower-case, capitalized and shouted spellings, before a comma and a
    ///     period (which stays the sentence end), that <c>omg</c> is spelled and flagged so, that <c>BTW</c> and <c>IMO</c>, which were a
    ///     spelled initialism and a name, are the words, and that ordinary lower-case words, and a near-miss, are left as written.
    ///     Origin: Word-probe listening 2026-12-07, kokoro-onnx-v1_0-en, voice=am_adam, item 20 (<c>fwiw</c>); the sentences here are
    ///     authored for the test.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Fwiw, I agree.", "For what it's worth, I agree.")]
    [InlineData("I think so, fwiw.", "I think so, for what it's worth.")]
    [InlineData("The plan works, imo, and imho it is cheap.", "The plan works, in my opinion, and in my humble opinion it is cheap.")]
    [InlineData("BTW the move is done, tbh I forgot.", "By the way the move is done, to be honest I forgot.")]
    [InlineData("Afaik it is done, afaict too, iirc.", "As far as I know it is done, as far as I can tell too, if I recall correctly.")]
    [InlineData("FWIW IMO THIS IS FINE.", "For what it's worth In my opinion THIS IS FINE.")]
    [InlineData("Omg, that is wild! OMG.", "O M G, that is wild! O M G.")]
    [InlineData("The bat in the tab is by it, not the oat.", "The bat in the tab is by it, not the oat.")]
    [InlineData("A fwiwx and a btwn and the tbhs stay.", "A fwiwx and a btwn and the tbhs stay.")]
    public void TextNormalizer_Normalize_ChatAbbreviations_AreSpokenInFullOrSpelled(string text, string spoken)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert
        Assert.Equal(spoken, aligned.ApplySpokenForms());
        Assert.Equal(0, aligned.AmbiguousCount);
        Assert.All(aligned.Spans.Where(span => span.Spoken.Trim() == "O M G"), span => Assert.True(span.Spelled));
    }

    /// <summary>
    ///     Proves the initialism <c>CLI</c> is spelled letter by letter in its all-capitals, lower-case and capitalized forms and in its
    ///     plural, also inside an all-capitals sentence: its letters are Roman numerals and it has a vowel, so the rule for unlisted
    ///     capitals leaves such a token a word and only a listed row reaches it. The guard itself is unchanged: the words made of
    ///     numeral letters (<c>MIX</c>, <c>CIVIL</c>, <c>DID</c>, <c>MILD</c>), near-miss words (<c>client</c>, <c>click</c>, <c>clip</c>,
    ///     <c>Clio</c>, <c>Clive</c>, <c>clinic</c>) and the hyphenated <c>speech-cli</c> and <c>cli-tool</c>, a documented limit, are
    ///     left as written. The all-capitals form is spelled by the initialism table and the lower-case and capitalized forms by the
    ///     abbreviation table (owner policy: no common English word is spelled <c>cli</c>, so every case form is the initialism).
    ///     Origin: owner listening of issue #119 (<c>CLI</c> read as a word); the sentences here are authored for the test.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("Run the CLI tool.", "Run the C L I tool.")]
    [InlineData("Use the cli to build it.", "Use the C L I to build it.")]
    [InlineData("Run the cli.", "Run the C L I.")]
    [InlineData("Cli tools are small.", "C L I tools are small.")]
    [InlineData("The CLIs are small.", "The C L I's are small.")]
    [InlineData("RUN THE CLI NOW.", "RUN THE C L I NOW.")]
    [InlineData("A MIX tape, a CIVIL case, a DID patient and a MILD cold.", "A MIX tape, a CIVIL case, a DID patient and a MILD cold.")]
    [InlineData("The client will click the clip of Clio.", "The client will click the clip of Clio.")]
    [InlineData("Clive visited the clinic.", "Clive visited the clinic.")]
    [InlineData("Install the speech-cli package.", "Install the speech-cli package.")]
    [InlineData("Run the cli-tool now.", "Run the cli-tool now.")]
    public void TextNormalizer_Normalize_CliInitialism_IsSpelledAndTheRomanLetterGuardIsUnchanged(string text, string spoken)
    {
        // Act
        var aligned = NormalizationHarness.Normalize(text);

        // Assert
        Assert.Equal(spoken, aligned.ApplySpokenForms());
    }

    /// <summary>
    ///     Proves a <c>#</c> glued before hyphen-separated digit groups is read as the word number and the groups digit by
    ///     digit with the word dash, in a sentence, before a comma, a period and in a list, while a phone number, a range, a
    ///     score, a year range and a hashtag keep their readings.
    ///     Origin: owner listening of issue #119 (finding L122-16); the sentences here are authored for the test.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="spoken">The expected spoken form.</param>
    [Theory]
    [InlineData("See ticket #217-6 for details.", "See ticket number two one seven dash six for details.")]
    [InlineData("Tickets #217-6, #12-34-56 and #5.", "Tickets number two one seven dash six, number one two dash three four dash five six and number five.")]
    [InlineData("Close #217-6.", "Close number two one seven dash six.")]
    [InlineData("Call 555-1234, see 5-10 and 3-2 and 1990-1995.", "Call five five five-one two three four, see five to ten and three to two and nineteen ninety to nineteen ninety five.")]
    [InlineData("The #2024-goals hashtag and #hashtag stay.", "The #2024-goals hashtag and #hashtag stay.")]
    public void TextNormalizer_Normalize_HashIdentifier_IsNumberAndDashSeparatedDigits(string text, string spoken)
    {
        // Act / Assert
        Assert.Equal(spoken, Spoken(text));
    }

    /// <summary>Proves bad arguments are rejected: null text, null collaborators, and malformed token lists.</summary>
    [Fact]
    public void TextNormalizer_NormalizeAndConstructor_InvalidArguments_Throw()
    {
        // Arrange
        const string text = "abc def";

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => new TextNormalizer(null!, AcronymRecognizer.Default));
        Assert.Throws<ArgumentNullException>(() => new TextNormalizer(AbbreviationResolver.Default, null!));
        Assert.Throws<ArgumentNullException>(() => TextNormalizer.Default.Normalize(null!, [], false, CancellationToken.None));
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, [new NormalizationToken(0, 0, true)], false, CancellationToken.None));
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, [new NormalizationToken(0, 5, true), new NormalizationToken(3, 2, false)], false, CancellationToken.None));
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, [new NormalizationToken(5, 5, true)], false, CancellationToken.None));
    }

    /// <summary>Proves a token whose end would overflow, or that starts past the text, is rejected with the documented ArgumentException rather than passing the range check.</summary>
    /// <param name="start">The token's start.</param>
    /// <param name="length">The token's length.</param>
    [Theory]
    [InlineData(int.MaxValue, 1)]
    [InlineData(7, 1)]
    [InlineData(-1, 2)]
    public void TextNormalizer_Normalize_TokenRangeOverflowingOrOutsideText_ThrowsArgumentException(int start, int length)
    {
        // Arrange: a seven-character text and one malformed token
        const string text = "abc def";
        var tokens = new[] { new NormalizationToken(start, length, true) };

        // Act / Assert
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, tokens, false, CancellationToken.None));
    }

    /// <summary>Proves a malformed token that follows a valid one is rejected even when the first token's end is the previous end.</summary>
    [Fact]
    public void TextNormalizer_Normalize_SecondTokenOverflowing_ThrowsArgumentException()
    {
        // Arrange
        const string text = "abc def";
        var tokens = new[] { new NormalizationToken(0, 3, true), new NormalizationToken(int.MaxValue - 1, 4, false) };

        // Act / Assert
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, tokens, false, CancellationToken.None));
    }

    /// <summary>Proves an empty text and an empty token list normalize to nothing.</summary>
    [Fact]
    public void TextNormalizer_Normalize_EmptyTextAndTokens_ProducesNothing()
    {
        // Act
        var aligned = TextNormalizer.Default.Normalize(string.Empty, [], true, CancellationToken.None);

        // Assert
        Assert.Empty(aligned.Spans);
        Assert.Empty(aligned.Clitics);
        Assert.Equal(0, aligned.AmbiguousCount);
    }

    /// <summary>Proves repeated normalization of one text is deterministic, and a custom lexicon changes the outcome.</summary>
    [Fact]
    public void TextNormalizer_Normalize_RepeatedAndCustomLexicons_AreDeterministic()
    {
        // Arrange
        const string text = "Dr. Smith & Mr. Jones live on Main St. The FBI said it\u2019s w/o proof.";
        var custom = new TextNormalizer(
            AbbreviationResolver.FromTsv(new StringReader("form\tspoken\tclass\tdefault\tguard\tnote\nDr.\tDoc\tprefix\tyes\t-\tn\n")),
            AcronymRecognizer.FromTsv(new StringReader("form\tspoken\tambiguous\n")));

        // Act
        var first = NormalizationHarness.Normalize(text).ApplySpokenForms();
        var second = NormalizationHarness.Normalize(text).ApplySpokenForms();
        var neutralized = NormalizationHarness.Neutralize(text);
        var customSpoken = custom.Normalize(neutralized, NormalizationHarness.Tokenize(neutralized), false, CancellationToken.None).ApplySpokenForms();

        // Assert
        Assert.Equal(first, second);
        Assert.StartsWith("Doctor Smith and Mister Jones live on Main Street.", first, StringComparison.Ordinal);
        Assert.StartsWith("Doc Smith and Mr. Jones live on Main St. The FBI said it's w/o proof.", customSpoken, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- user directives and spelled spans

    /// <summary>Finds the index of the first token whose characters equal a word.</summary>
    /// <param name="text">The (neutralized) text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="word">The word.</param>
    /// <returns>The token index.</returns>
    private static int IndexOf(string text, NormalizationToken[] tokens, string word)
    {
        for (var i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].In(text).SequenceEqual(word))
            {
                return i;
            }
        }

        throw new InvalidOperationException($"No token '{word}'.");
    }

    /// <summary>Normalizes a text with one directive on the first token equal to a word.</summary>
    /// <param name="text">The text.</param>
    /// <param name="word">The word whose token gets the directive.</param>
    /// <param name="kind">The directive kind.</param>
    /// <param name="value">The directive value.</param>
    /// <returns>The aligned result.</returns>
    private static AlignedText WithDirective(string text, string word, TokenDirectiveKind kind, string? value = null)
    {
        var tokens = NormalizationHarness.Tokenize(text);
        return NormalizationHarness.Normalize(text, false, [new TokenDirective(IndexOf(text, tokens, word), kind, value)]);
    }

    /// <summary>Proves a skip directive emits nothing for its token and is counted as applied.</summary>
    [Fact]
    public void TextNormalizer_Normalize_SkipDirective_EmitsNothingAndCountsApplied()
    {
        // Act
        var aligned = WithDirective("US troops", "US", TokenDirectiveKind.Skip);

        // Assert
        Assert.Empty(aligned.Spans);
        Assert.Empty(aligned.Pronunciations);
        Assert.Equal(1, aligned.OverridesApplied);
        Assert.Equal(0, aligned.OverridesIgnored);
        Assert.Equal("US troops", aligned.ApplySpokenForms());
    }

    /// <summary>Proves a reading directive speaks the token as written (like a skip), bypasses the built-in rules for it, and is counted as applied.</summary>
    [Fact]
    public void TextNormalizer_Normalize_ReadingDirective_SpokenAsWrittenAndCountsApplied()
    {
        // Act
        var aligned = WithDirective("US troops", "US", TokenDirectiveKind.Reading, "record.noun");

        // Assert: the built-in initialism rule would have spelled "US"; the directive leaves it, emitting nothing
        Assert.Empty(aligned.Spans);
        Assert.Empty(aligned.Pronunciations);
        Assert.Equal(1, aligned.OverridesApplied);
        Assert.Equal(0, aligned.OverridesIgnored);
        Assert.Equal("US troops", aligned.ApplySpokenForms());
    }

    /// <summary>Proves a replace directive emits one override span with the value, padded with exactly one space where a previous spoken letter touches it.</summary>
    [Fact]
    public void TextNormalizer_Normalize_ReplaceDirective_EmitsOverrideSpanWithSinglePadding()
    {
        // Arrange: the second text has a mark directly before the word, as two tokens
        const string touchingText = "\u2122Nginx";
        NormalizationToken[] touchingTokens = [new(0, 1, true), new(1, 5, false)];

        // Act
        var plain = WithDirective("use Nginx now", "Nginx", TokenDirectiveKind.Replace, "engine ex");
        var touching = TextNormalizer.Default.Normalize(touchingText, touchingTokens, false, CancellationToken.None, [new TokenDirective(1, TokenDirectiveKind.Replace, "engine ex")]);

        // Assert
        var span = Assert.Single(plain.Spans);
        Assert.Equal(new NormalizedSpan(4, 5, "engine ex", NormalizationKind.Override), span);
        Assert.False(span.Spelled);
        Assert.Equal(["trademark ", "engine ex"], touching.Spans.Select(item => item.Spoken));
        Assert.Equal("trademark engine ex", touching.ApplySpokenForms());
        Assert.DoesNotContain("  ", touching.ApplySpokenForms(), StringComparison.Ordinal);
    }

    /// <summary>Proves a spell directive spells the token's letters in capitals as a spelled override span, and a token that is not ASCII letters is left as written and counted as ignored.</summary>
    [Fact]
    public void TextNormalizer_Normalize_SpellDirective_SpellsAsciiLettersOnly()
    {
        // Arrange: the padded case has a mark directly before the word, as two tokens
        NormalizationToken[] touchingTokens = [new(0, 1, true), new(1, 3, false)];

        // Act
        var spelled = WithDirective("a gif b", "gif", TokenDirectiveKind.Spell);
        var padded = TextNormalizer.Default.Normalize("\u2122gif", touchingTokens, false, CancellationToken.None, [new TokenDirective(1, TokenDirectiveKind.Spell, null)]);
        var notLetters = WithDirective("a caf\u00E9 b", "caf\u00E9", TokenDirectiveKind.Spell);

        // Assert
        Assert.Equal(new NormalizedSpan(2, 3, "G I F", NormalizationKind.Override, true), Assert.Single(spelled.Spans));
        Assert.Equal(1, spelled.OverridesApplied);
        Assert.Equal(["trademark ", "G I F"], padded.Spans.Select(item => item.Spoken));
        Assert.True(padded.Spans[^1].Spelled);
        Assert.Equal("trademark G I F", padded.ApplySpokenForms());
        Assert.Empty(notLetters.Spans);
        Assert.Equal(0, notLetters.OverridesApplied);
        Assert.Equal(1, notLetters.OverridesIgnored);
    }

    /// <summary>Proves a pronounce directive attaches a pronunciation mark to the exact token, emits no span and leaves the spoken text unchanged.</summary>
    [Fact]
    public void TextNormalizer_Normalize_PronounceDirective_AddsMarkWithoutSpan()
    {
        // Act
        var aligned = WithDirective("food Polish food", "Polish", TokenDirectiveKind.Pronounce, "ipa:abc");

        // Assert
        Assert.Empty(aligned.Spans);
        Assert.Equal(new PronunciationMark(5, 6, "ipa:abc"), Assert.Single(aligned.Pronunciations));
        Assert.Equal("food Polish food", aligned.ApplySpokenForms());
        Assert.Equal(1, aligned.OverridesApplied);
    }

    /// <summary>Proves a directive wins over every built-in rule for its token: symbol-bearing token, lexicon abbreviation, listed acronym and ampersand initialism.</summary>
    /// <param name="text">The text.</param>
    /// <param name="word">The token that gets a skip directive.</param>
    [Theory]
    [InlineData("he/she left", "he/she")]
    [InlineData("Mr Smith left", "Mr")]
    [InlineData("US troops", "US")]
    [InlineData("the AT&T network", "AT&T")]
    public void TextNormalizer_Normalize_DirectiveOnBuiltInToken_BeatsEveryBuiltInRule(string text, string word)
    {
        // Arrange
        var neutralized = NormalizationHarness.Neutralize(text);
        var tokens = NormalizationHarness.Tokenize(neutralized);
        var index = IndexOf(neutralized, tokens, word);
        var builtIn = NormalizationHarness.Normalize(text);

        // Act
        var skipped = NormalizationHarness.Normalize(text, false, [new TokenDirective(index, TokenDirectiveKind.Skip, null)]);
        var replaced = NormalizationHarness.Normalize(text, false, [new TokenDirective(index, TokenDirectiveKind.Replace, "other words")]);

        // Assert: the built-in rule fired without the directive, and never with it
        Assert.DoesNotContain(skipped.Spans, span => span.Start >= tokens[index].Start && span.End <= tokens[index].End);
        Assert.Equal(1, skipped.OverridesApplied);
        var overrideSpan = Assert.Single(replaced.Spans, span => span.Kind == NormalizationKind.Override);
        Assert.Equal(tokens[index].Start, overrideSpan.Start);
        Assert.Equal(tokens[index].Length, overrideSpan.Length);
        Assert.DoesNotContain(replaced.Spans, span => span.Kind != NormalizationKind.Override && span.Start >= tokens[index].Start && span.End <= tokens[index].End);
        Assert.NotEmpty(builtIn.Spans);
    }

    /// <summary>Proves a directive on a token that an earlier multi-token match consumed (a unit or a magnitude word) is ignored and counted, and the match is unchanged.</summary>
    /// <param name="text">The text.</param>
    /// <param name="word">The consumed token that gets a directive.</param>
    [Theory]
    [InlineData("5 kg of rice", "kg")]
    [InlineData("$5 million", "million")]
    public void TextNormalizer_Normalize_DirectiveOnConsumedToken_IsIgnoredAndCounted(string text, string word)
    {
        // Arrange
        var neutralized = NormalizationHarness.Neutralize(text);
        var tokens = NormalizationHarness.Tokenize(neutralized);
        var baseline = NormalizationHarness.Normalize(text);

        // Act
        var aligned = NormalizationHarness.Normalize(text, false, [new TokenDirective(IndexOf(neutralized, tokens, word), TokenDirectiveKind.Replace, "other words")]);

        // Assert
        Assert.Equal(baseline.Spans, aligned.Spans);
        Assert.Equal(baseline.ApplySpokenForms(), aligned.ApplySpokenForms());
        Assert.Equal(0, aligned.OverridesApplied);
        Assert.Equal(1, aligned.OverridesIgnored);
    }

    /// <summary>Proves several directives are all counted correctly in one pass: applied, ignored, and applied again after an ignored one.</summary>
    [Fact]
    public void TextNormalizer_Normalize_MixedDirectives_CountAppliedAndIgnoredSeparately()
    {
        // Arrange
        const string text = "US 5 kg FBI and $3 million";
        var tokens = NormalizationHarness.Tokenize(text);
        TokenDirective[] directives =
        [
            new(IndexOf(text, tokens, "US"), TokenDirectiveKind.Skip, null),
            new(IndexOf(text, tokens, "kg"), TokenDirectiveKind.Skip, null),
            new(IndexOf(text, tokens, "FBI"), TokenDirectiveKind.Skip, null),
            new(IndexOf(text, tokens, "million"), TokenDirectiveKind.Skip, null),
        ];

        // Act
        var aligned = NormalizationHarness.Normalize(text, false, directives);

        // Assert
        Assert.Equal(2, aligned.OverridesApplied);
        Assert.Equal(2, aligned.OverridesIgnored);
    }

    /// <summary>Proves directives that are out of order, duplicated, negative or name a token that does not exist are rejected with an ArgumentException, without arithmetic on the index.</summary>
    /// <param name="first">The first directive's token index.</param>
    /// <param name="second">The second directive's token index.</param>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    [InlineData(-1, 0)]
    [InlineData(0, 2)]
    [InlineData(0, int.MaxValue)]
    public void TextNormalizer_Normalize_InvalidDirectiveIndices_ThrowArgumentException(int first, int second)
    {
        // Arrange: a text of exactly two tokens
        const string text = "ab cd";
        var tokens = NormalizationHarness.Tokenize(text);
        Assert.Equal(2, tokens.Length);
        TokenDirective[] directives = [new(first, TokenDirectiveKind.Skip, null), new(second, TokenDirectiveKind.Skip, null)];

        // Act / Assert
        Assert.Throws<ArgumentException>(() => TextNormalizer.Default.Normalize(text, tokens, false, CancellationToken.None, directives));
    }

    /// <summary>Proves the shape-based spelling decision: letter-name replacements are spelled, word replacements, symbols and numbers are not.</summary>
    [Fact]
    public void TextNormalizer_Normalize_SpelledReplacements_AreDecidedByShape()
    {
        // Act
        var aligned = NormalizationHarness.Normalize("The FBI and U.S. Army met Dr. Smith & J. Jones at 5 p.m. for $5 and 50% of 3 kg.");
        var neutralized = aligned.Source;

        // Assert
        var spelled = aligned.Spans.Where(span => span.Spelled).Select(span => neutralized.Substring(span.Start, span.Length)).ToList();
        Assert.Equal(["FBI", "U.S.", "J.", "p.m."], spelled);
        Assert.All(aligned.Spans.Where(span => span.Spelled), span => Assert.Matches("^[A-Z]( [A-Z])*$", span.Spoken.Trim()));
        Assert.All(aligned.Spans.Where(span => !span.Spelled), span => Assert.DoesNotMatch("^[A-Z]( [A-Z])*$", span.Spoken.Trim()));
    }

    /// <summary>Proves an ampersand initialism is decomposed into spelled letter spans and an <c>and</c> symbol span whose spoken text is the same as before, with the possessive tail outside every span.</summary>
    [Fact]
    public void TextNormalizer_Normalize_AmpersandInitialisms_AreDecomposedWithUnchangedSpokenText()
    {
        // Act
        var possessive = NormalizationHarness.Normalize("AT&T's");
        var typographic = NormalizationHarness.Normalize("AT&T\u2019s");
        var groups = NormalizationHarness.Normalize("Q&A and R&D");

        // Assert
        Assert.Equal(
            [new NormalizedSpan(0, 2, "A T", NormalizationKind.Initialism, true), new NormalizedSpan(2, 1, " and ", NormalizationKind.Symbol), new NormalizedSpan(3, 1, "T", NormalizationKind.Initialism, true)],
            possessive.Spans);
        Assert.Equal("A T and T's", possessive.ApplySpokenForms());
        Assert.Equal("A T and T's", typographic.ApplySpokenForms());
        Assert.Equal(new NormalizedSpan(4, 1, "'", NormalizationKind.Apostrophe), typographic.Spans[^1]);
        Assert.Equal("Q and A and R and D", groups.ApplySpokenForms());
        Assert.Equal(6, groups.Spans.Count);
        Assert.Equal(4, groups.Spans.Count(span => span.Spelled));
    }

    /// <summary>Proves an ampersand initialism next to letters and replacements is padded by exactly one space and no span touches whitespace.</summary>
    [Fact]
    public void TextNormalizer_Normalize_AmpersandInitialismNextToReplacement_PadsExactlyOneSpace()
    {
        // Arrange: a mark directly before the initialism, as two tokens
        NormalizationToken[] tokens = [new(0, 1, true), new(1, 4, false)];

        // Act
        var aligned = TextNormalizer.Default.Normalize("\u2122AT&T", tokens, false, CancellationToken.None);

        // Assert
        Assert.Equal("trademark A T and T", aligned.ApplySpokenForms());
        Assert.DoesNotContain("  ", aligned.ApplySpokenForms(), StringComparison.Ordinal);
    }

    /// <summary>The four directive kinds, with the value each needs, that the sentence-break tests apply in turn.</summary>
    private static readonly (TokenDirectiveKind Kind, string? Value)[] AllDirectiveKinds =
    [
        (TokenDirectiveKind.Skip, null),
        (TokenDirectiveKind.Replace, "other words"),
        (TokenDirectiveKind.Spell, null),
        (TokenDirectiveKind.Pronounce, "ipa:abc"),
    ];

    /// <summary>Finds the index of the n-th token that is a word, with or without its period.</summary>
    /// <param name="text">The (neutralized) text.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="word">The word, without a period.</param>
    /// <param name="occurrence">The zero-based occurrence to find.</param>
    /// <returns>The token index.</returns>
    private static int IndexOfWord(string text, NormalizationToken[] tokens, string word, int occurrence)
    {
        var seen = 0;
        for (var i = 0; i < tokens.Length; i++)
        {
            var span = tokens[i].In(text);
            if ((span.SequenceEqual(word) || (span.Length == word.Length + 1 && span[^1] == '.' && span[..^1].SequenceEqual(word))) && seen++ == occurrence)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"No token '{word}' number {occurrence}.");
    }

    /// <summary>Proves a directive on an abbreviation or an acronym never changes the sentence breaks: with any of the four kinds, mid-sentence or sentence-final, the reconciled breaks equal those of the text without the directive, while the spans and marks come from the directive alone.</summary>
    /// <param name="text">The text.</param>
    /// <param name="word">The abbreviation, without its period.</param>
    /// <param name="occurrence">Which occurrence of the word gets the directive.</param>
    /// <param name="expectedSentences">The expected sentences, without and with the directive, joined by the broken bar.</param>
    [Theory]
    [InlineData("We saw the plot in Fig. It was good.", "Fig", 0, "We saw the plot in Fig.¦It was good.")]
    [InlineData("Dr. Smith lives on Maple Dr. He likes it.", "Dr", 1, "Dr. Smith lives on Maple Dr.¦He likes it.")]
    [InlineData("He said No. I don't know.", "No", 0, "He said No.¦I don't know.")]
    [InlineData("Hello\u2014Dr. Smith left. Bye.", "Dr", 0, "Hello\u2014Dr. Smith left.¦Bye.")]
    [InlineData("John Smith Jr. Ph.D. He spoke.", "Ph.D", 0, "John Smith Jr. Ph.D.¦He spoke.")]
    public void TextNormalizer_Normalize_DirectiveOnAbbreviation_KeepsBuiltInSentenceBreaks(string text, string word, int occurrence, string expectedSentences)
    {
        // Arrange
        var neutralized = NormalizationHarness.Neutralize(text);
        var tokens = NormalizationHarness.Tokenize(neutralized);
        var index = IndexOfWord(neutralized, tokens, word, occurrence);
        var token = tokens[index];
        var tokenizerBreaks = NormalizationHarness.TokenizerBreaks(neutralized);
        var baseline = NormalizationHarness.Normalize(text);
        var baselineBreaks = baseline.ReconcileBreaks(tokenizerBreaks);
        var periodSeparate = token.End < neutralized.Length && neutralized[token.End] == '.' && neutralized[token.End - 1] != '.';
        var reach = token.End + (periodSeparate ? 1 : 0);
        var lettersOnly = neutralized.Substring(token.Start, token.Length).All(character => character is >= 'A' and <= 'Z' or >= 'a' and <= 'z');

        foreach (var (kind, value) in AllDirectiveKinds)
        {
            var context = $"'{text}', {word} #{occurrence}, {kind}";

            // Act
            var aligned = NormalizationHarness.Normalize(text, false, [new TokenDirective(index, kind, value)]);
            var breaks = aligned.ReconcileBreaks(tokenizerBreaks);

            // Assert: the breaks are the built-in ones, never changed by the directive
            Assert.True(baselineBreaks.SequenceEqual(breaks), $"breaks differ: {context}: [{string.Join(",", breaks)}] instead of [{string.Join(",", baselineBreaks)}]");
            Assert.Equal(expectedSentences, NormalizationHarness.JoinSentences(neutralized, baselineBreaks));
            Assert.Equal(expectedSentences, NormalizationHarness.JoinSentences(neutralized, breaks));

            // Assert: the directive is applied (a spell-out only for ASCII letters) and nothing else is spoken for the token
            var expectedApplied = kind != TokenDirectiveKind.Spell || lettersOnly;
            Assert.True(aligned.OverridesApplied == (expectedApplied ? 1 : 0) && aligned.OverridesIgnored == (expectedApplied ? 0 : 1), $"counts: {context}");
            Assert.True(aligned.AmbiguousCount <= baseline.AmbiguousCount, $"ambiguous: {context}");
            var touching = aligned.Spans.Where(span => span.Start < reach && span.End > token.Start).ToList();
            if (kind is TokenDirectiveKind.Replace or TokenDirectiveKind.Spell && expectedApplied)
            {
                var span = Assert.Single(touching);
                Assert.True(span.Kind == NormalizationKind.Override && span.Start == token.Start && span.Length == token.Length && span.Spelled == (kind == TokenDirectiveKind.Spell), $"span: {context}");
            }
            else
            {
                Assert.True(touching.Count == 0, $"unexpected span: {context}");
            }

            Assert.Equal(kind == TokenDirectiveKind.Pronounce ? 1 : 0, aligned.Pronunciations.Count(mark => mark.Start == token.Start && mark.Length == token.Length));
        }
    }

    /// <summary>Proves the pinned review example: with a directive on <c>Fig</c> the text <c>See Fig. 5 for details.</c> still has no sentence break, where the tokenizer alone would break after the period.</summary>
    [Fact]
    public void TextNormalizer_Normalize_DirectiveOnFig_ReviewExampleHasNoSentenceBreak()
    {
        // Arrange
        const string text = "See Fig. 5 for details.";
        var tokens = NormalizationHarness.Tokenize(text);
        var tokenizerBreaks = NormalizationHarness.TokenizerBreaks(text);

        // Act
        var plain = NormalizationHarness.Normalize(text);
        var replaced = WithDirective(text, "Fig", TokenDirectiveKind.Replace, "figure");

        // Assert
        Assert.Equal([9], tokenizerBreaks);
        Assert.Empty(plain.ReconcileBreaks(tokenizerBreaks));
        Assert.Empty(replaced.ReconcileBreaks(tokenizerBreaks));
        Assert.Equal([new NormalizedSpan(tokens[1].Start, 3, "figure", NormalizationKind.Override), new NormalizedSpan(tokens[3].Start, 1, "five", NormalizationKind.Number)], replaced.Spans);
        Assert.Equal("See figure. five for details.", replaced.ApplySpokenForms());
        Assert.Equal([9], replaced.SuppressedBreaks);
    }

    /// <summary>Proves a defective directive (a spell-out of a token that is not ASCII letters only, a replacement or pronunciation without a value) is ignored and counted, the token is spoken as written, and the built-in sentence breaks are still kept.</summary>
    /// <param name="text">The text.</param>
    /// <param name="word">The token, with or without its period, that gets the defective directive.</param>
    /// <param name="kindName">The name of the defective directive's kind; it never has a value.</param>
    [Theory]
    [InlineData("See Fig. 5 for details.", "Fig", "Replace")]
    [InlineData("Hello\u2014Dr. Smith left.", "Dr", "Pronounce")]
    [InlineData("We met in caf\u00E9. It was cold.", "caf\u00E9", "Spell")]
    public void TextNormalizer_Normalize_DefectiveDirective_StillKeepsBuiltInSentenceBreaks(string text, string word, string kindName)
    {
        // Arrange
        var kind = Enum.Parse<TokenDirectiveKind>(kindName);
        var neutralized = NormalizationHarness.Neutralize(text);
        var tokens = NormalizationHarness.Tokenize(neutralized);
        var index = IndexOfWord(neutralized, tokens, word, 0);
        var tokenizerBreaks = NormalizationHarness.TokenizerBreaks(neutralized);
        var baselineBreaks = NormalizationHarness.Normalize(text).ReconcileBreaks(tokenizerBreaks);

        // Act
        var aligned = NormalizationHarness.Normalize(text, false, [new TokenDirective(index, kind, null)]);

        // Assert
        Assert.Equal(0, aligned.OverridesApplied);
        Assert.Equal(1, aligned.OverridesIgnored);
        Assert.DoesNotContain(aligned.Spans, span => span.Start < tokens[index].End && span.End > tokens[index].Start);
        Assert.Empty(aligned.Pronunciations);
        Assert.True(baselineBreaks.SequenceEqual(aligned.ReconcileBreaks(tokenizerBreaks)), $"breaks differ for '{text}'");
    }
}
