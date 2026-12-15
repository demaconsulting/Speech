### NumericReadings Verification

#### Verification Approach

`NumericReadings` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NumericReadingsTests.cs` (times, values, decimals,
pairs and lists) and in the `NumericReadings_*` tests of `NumericGroupsTests.cs` (fractions, money, magnitudes,
durations, powers, plurals and amounts). The unit is internal and reached through `InternalsVisibleTo`; no mock or fake
exists. The word readings are static functions of digit groups, so they are called directly with the digits of a row
and the spoken words are compared exactly; the money and fraction rows use the real word lists
(`NormalizationData.Default`). The span readings (date, currency code, completion of a quantity) are exercised through
the decision table, whose tests build a `CueContext` over the real classifier's pieces (see
*DecisionTable Verification*),
and one test here checks that a decimal before a currency code is split into two spans, each at its own piece.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files

#### Acceptance Criteria

- **Times**: four digits are a military time only for an hour of 0 to 24 and a minute of 0 to 59; midnight, a round hour
  as "hundred" and the zero of an hour read one by one; `h.mm` and `h:mm:ss` are said with "oh", "o'clock", "hundred"
  and the seconds as "and ss seconds"; a duration drops zero units and joins the last with "and"
- **Values**: a whole number is a cardinal, digit by digit with a leading zero or beyond 15 digits; a decimal keeps
  every zero of its fraction, says zero for a missing whole part and reads a long fraction digit by digit
- **Ranges and lists**: a pair is a range by its endpoints (descending pairs included, a leading zero and an
  unreadable year end excluded); a pair is read with its connector, years as years and a contiguous set like
  identifiers; single digits joined by dashes are a list
- **Quantities**: fractions are named by the denominator list or say "over"; money says dollars and cents, the short
  pound form and a decimal with the currency name; a magnitude says hundreds from 1100 to 9999 and thousands or millions
  otherwise; powers, scientific notation, sizes, plural numbers and amounts are said as numbers as written; a decimal
  before a currency code splits the money words around the currency name; a number that brackets restate is spoken once,
  also after an opening bracket or quote

#### Test Scenarios

##### Restated numbers

**Tests**: `NumericGroups_Normalize_RestatedNumberAfterAnOpeningMark_IsSpokenOnce`

The spoken form before `(50)` is a restatement when it ends the text at a word boundary, and an opening bracket or quote
is such a boundary: `(fifty (50) centimeter thickness)` is "(fifty centimeter thickness)", `[fifty (50) cm]` and
`"fifty (50) cm"` say the amount once, as `the fifty (50) cm` and `a fifty (50) cm slab` always did, `one (1) light`,
`three (3) boys` and `half (1/2)` are unchanged and `(One (1) is read once.` is "(One is read once." The word `the`
before `(50)` is no restatement, so `(the (50) item)` keeps its number as "(the (fifty) item)".

##### Clock and military times

**Tests**: `NumericReadings_IsMilitaryTime_FourDigits_NeedsAValidHourAndMinute`,
`NumericReadings_MilitaryTime_FourDigits_ReadsHourAndMinute`,
`NumericReadings_ClockTime_HourAndMinute_ReadsThemAsNumbers`,
`NumericReadings_ClockAndDuration_SpeakTimesAndCountedUnits`

`0530`, `2400` and `0000` are valid times and `2460`, `2500`, `1960` and `530` are not. `0000` is "midnight", `0530` is
"zero five thirty", `0800` "zero eight hundred", `0005` "zero zero oh five", `1530` "fifteen thirty" and `2000`
"twenty hundred". `h.mm` gives "five o'clock", "twelve o'clock", "seventeen hundred", "seven oh five" and "twelve
thirty". `h:mm[:ss]` gives "five thirty", "seven o'clock", "midnight", "five thirty and fifteen seconds" and "twelve
o'clock" for `12:00:00`; the duration of `5:30:15` is "five hours, thirty minutes and fifteen seconds", zero units are
dropped ("three minutes and forty two seconds") and the singular is used for one ("one hour and one second", "zero
seconds").

##### Values and decimals

**Tests**: `NumericReadings_Value_Digits_AreACardinalOrDigitByDigit`,
`NumericReadings_Decimal_WholeAndFraction_ReadsPointAndTheDigits`

`1500` is a cardinal and `0` is "zero"; `007` is read digit by digit; 15 nines are a cardinal and 16 digits are read
one by one with "oh" for zero. A decimal says "three point one four", "zero point five" for a missing whole part, "zero
zero point five" for a whole part of `00`, keeps the zero of `1.0` and `0.05`, and reads a 16-digit fraction digit by
digit.

##### Pairs, ranges and lists

**Tests**: `NumericReadings_IsRange_Endpoints_DecideTheRange`,
`NumericReadings_NumberPair_TwoGroups_ReadsThemWithTheConnector`,
`NumericReadings_NumberList_SingleDigits_AreSeparatedByCommas`

`5` and `10`, the descending `9` and `5` and `102` and `98` are ranges, and so are `1995` and `97`, `1726` and `7` and
`2008` and `09` (a shorthand year end larger than the last digits). `1995` and `95`, `1999` and `00`, `049` and `2`,
`01` and `02`, `12` and `3456`, `10029` and `116` and `5495` and `22` are not. A pair is read with its connector:
"five to ten", "one hundred two to ninety eight", years as years ("nineteen ninety to nineteen ninety five"), a
shorthand end as a year ("nineteen ninety five to ninety seven", "two thousand eight to oh nine"), "nineteen fourteen
and nineteen seventeen", digit by digit with a leading zero, "nine minus five", and a contiguous set as identifiers
("one twelve through one eighteen"). `1`, `2`, `3`, `4` are "one, two, three, four".

##### Fractions and money

**Tests**: `NumericReadings_Fraction_NamesTheDenominatorOrSaysOver`,
`NumericReadings_Money_SpeaksTheAmountAndTheCurrency`,
`NumericGroups_Decide_DecimalBeforeCurrencyCode_SplitsTheMoneyWordsAroundTheName`

A denominator on the list is named: "three quarters", "one half", "zero fifths", "sixty three sixty fourths", "thirty
seven hundredths"; `22/7` and `123/456` say "over", and so do a zero denominator and a numerator with a leading zero
("zero one over two"). Money: `$5.50` is "five dollars and fifty cents", `$5.123` "five point one two three dollars",
`£0.01` "one penny", `£1.01` "one pound oh one", `¥1.00` "one point zero zero yen" and `€5` "five euros". `5.50 EUR` is
two spans, "five" and "euros fifty", at the offsets of its two pieces.

##### Magnitudes, powers, plurals and amounts

**Tests**: `NumericReadings_Magnitude_SpeaksTheNumberAndTheMagnitude`,
`NumericReadings_PowersPluralsAndAmounts_SpeakNumbersAsWritten`

`10K` is "ten thousand", `1.5k` "fifteen hundred", `1.25k` "twelve hundred fifty", `120k` "one hundred twenty thousand",
`1000k` "one million", `2.7M` "two point seven million" and `5B` "five billion". Powers: "two squared", "two cubed",
"ten to the one hundredth"; scientific `3e-4` "three times ten to the minus fourth"; a size side `1920` "nineteen
twenty"; plural numbers "fives", "nineties", "nineteen nineties", "two thousands" and "zero zeros"; amounts with
thousands separators keep every zero of the fraction ("one thousand two hundred thirty four point five zero"), a
missing whole part is "zero point five" and a leading zero is read digit by digit.
