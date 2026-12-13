### Verbalizers Verification

#### Verification Approach

`Verbalizers` is verified by automated unit tests in two files of
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/`. `VerbalizersTests.cs` checks every method against
the decisions of `data/normalization-examples/CONVENTIONS.md` with a fixed table of examples.
`VerbalizersNumberWordsTests.cs` compares the number words with an **independent reference implementation**,
`ReferenceNumberWords` (`test/DemaConsulting.Speech.Text.En.Tests/Fakes/ReferenceNumberWords.cs`), which is deliberately
a different algorithm
(a recursion over `ulong` that splits at the largest unit not above the value and an explicit table of every ordinal
word, where the production code scans groups of three digits and applies a suffix rule), so a defect shared by both is
unlikely. The reference also owns the closed vocabulary that every numeric output must stay inside. The unit is internal
and is reached through `InternalsVisibleTo`; no mock is used and the currency, unit, denominator and separator tests
read the embedded word lists (`NormalizationData.Default`). The names of the reference tests keep the prefix
`NumberVerbalizer_` of the class that the unit replaced.

The splitting of a replacement into spelled and word parts (`SplitLetterRuns`) is tested directly in
`VerbalizersTests.cs` (see the *Letters* scenario) and is also exercised where it is used, through the normalizer and
the
analyzer, whose golden rows contain `Q&A` and glued meridiems such as `5pm` (see *TextNormalizer Verification*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files; the culture test restores the current culture and the current
  UI culture

#### Acceptance Criteria

- **Number words**: every cardinal and ordinal from 0 to 9999 (also with leading zeros), ten thousand seeded random
  values of up to 15 digits and every year from 1000 to 9999 equal the reference; the scale boundaries use the right
  scale word and skip empty groups; a cardinal has no `and`; the written suffix agrees with the ordinal word for 1 to
  1000; decades, decimals with their fraction digits and the month names and day ordinals are spoken as specified
- **Digit readings**: a single inner zero is `oh` and every other zero is `zero`; a phone group may start with `oh`;
  pairs, a digit and a pair, round hundreds and thousands are spoken as specified; four identifier digits are pairs or
  digits by syllable count with ties to pairs; the syllable counts follow list L-22
- **Quantities**: a fraction is named for a numerator below 20 and a named denominator and is `N over M` otherwise, with
  `a half` after a whole number; money is spoken with its currency form and singular for exactly one; a unit is
  singular for exactly one and before a noun
- **Letters**: letters are spaced capitals that satisfy the spelled grammar, a replacement that mixes words with single
  capital letters is split into spelled and word parts over the source (or is not split when it cannot be), a separator
  has its name from the data by dialect and none for an unknown character, and only the first letter of a value is
  capitalized
- **Limits**: the worst case of every reading stays within 1,024 characters and no output has a digit, a word outside
  the reference vocabulary, an edge or doubled space; the words are identical under foreign cultures; anything that is
  not ASCII digits, an empty or oversized input and a wrong shape are rejected with an argument exception

#### Test Scenarios

##### Cardinals and ordinals against the reference

**Tests**: `NumberVerbalizer_Cardinal_EveryValueFrom0To9999_MatchesReference`,
`NumberVerbalizer_Cardinal_RandomValuesUpTo15Digits_MatchesReference`,
`NumberVerbalizer_Cardinal_ScaleBoundaries_UseCorrectScaleWords`,
`NumberVerbalizer_Ordinal_EveryValueFrom0To9999_MatchesReference`, `Verbalizers_CardinalAndOrdinal_SpeakAmericanWords`

Every value from 0 to 9999 is spoken as the reference speaks it, plain and padded with three zeros, and ten thousand
seeded random values of 1 to 15 digits agree as well. The values on both sides of every scale boundary up to
`999999999999999` use the right scale words and skip empty groups, and `000000` is `zero`. Every ordinal from 0 to 9999
equals the reference and, for 1 to 1000, ends the way the written suffix `st`, `nd`, `rd` or `th` says. The fixed
examples include `1234` (`one thousand two hundred thirty four`), `01` (`first`), `12` (`twelfth`), `40` (`fortieth`)
and the rejection of a negative `long`.

##### Years, decades, decimals and the calendar

**Tests**: `Verbalizers_Year_SpeaksTheAmericanYear`, `Verbalizers_Decade_SpeaksThePluralDecade`,
`Verbalizers_Decimal_SpeaksPointDigitsAndTheSpecialForms`,
`NumberVerbalizer_Year_EveryValueFrom1000To9999_MatchesReference`, `NumberVerbalizer_Decade_Forms_AreSpoken`,
`NumberVerbalizer_Decimal_FractionDigitsAreSpelledIncludingZeros`,
`NumberVerbalizer_Calendar_MonthNamesAndDayOrdinals_AreSpoken`

Every four-digit year from 1000 to 9999 equals the reference year words. `1905` is `nineteen oh five`, `2005`
`two thousand five`, `2010` `twenty ten`, `2100` `twenty one hundred`, `2639` `twenty six thirty nine`, `05` `oh five`
and `999` `nine ninety nine`; five digits are rejected. The decades `10` to `90` are `tens` to `nineties`, `1990` is
`nineteen nineties`, `2000` `two thousands`. A decimal reads the fraction digit by digit with zeros kept
(`three point one four`), a missing integer part is `zero` or, for a leading point only, nothing, a comma decimal
says `comma`, 32 fraction digits are read, and a batting average `.300` is `point three hundred`. The month names of
the data and every day ordinal from 1 to 31 equal the reference.

##### Digit readings

**Tests**: `Verbalizers_Digits_ZeroRule_SpeaksOhOnlyForASingleInnerZero`,
`Verbalizers_Digits_LeadingZeroIsOh_SpeaksOhForTheStartOfAPhoneGroup`,
`Verbalizers_Grouped_TwoToFourDigits_SpeaksPairs`, `Verbalizers_FourDigitIdentifier_SpeaksPairsOrDigitsBySyllables`,
`Verbalizers_Syllables_CountsTheWordsByL22`

`90210` is `nine oh two one oh`, `3007` `three zero zero seven`, `04` `zero four` and `0` `zero`; with
`leadingZeroIsOh`, `0199` starts with `oh`. `128` is `one twenty eight`, `1234` `twelve thirty four`, `1500`
`fifteen hundred`. `4090` is `forty ninety`, `1040` `ten forty`, and `3007`, `2048` and `8446` are read digit by digit.
The syllable counts of `zero`, `seven`, `eleven`, `twelve`, `thirteen`, `twenty five` and `one hundred` follow L-22 and
the empty text has none.

##### Fractions, money and units

**Tests**: `Verbalizers_Fraction_NamesTheDenominatorOrSaysOver`, `Verbalizers_Currency_SpeaksMajorAndMinorUnits`,
`Verbalizers_Unit_IsSingularForExactlyOneOrBeforeANoun`

`1/2` is `one half` and `a half` after a whole number, `3/4` stays `three quarters`, `5/16` is `five sixteenths`,
`22/7`, `3/17` and `25/4` use `over`. `$5.50` is `five dollars and fifty cents`, `$1` `one dollar`, `$1.01`
`one dollar and one cent`, `$5.00` `five dollars`, `£5.50` `five pounds fifty`, `£5.05` `five pounds oh five`, `£0.50`
`fifty pence` and `¥500` `five hundred yen`. `km` is `kilometer` for `1` and before a noun, and `kilometers` for `5`,
`1.0` and `0`.

##### Letters, separators and the capital

**Tests**: `Verbalizers_Letters_SpellsSpacedCapitals`, `Verbalizers_Separator_SpeaksTheNameFromTheDataByDialect`,
`Verbalizers_CapitalizeFirst_ChangesOnlyTheFirstLetter`,
`Verbalizers_SplitLetterRuns_LettersAmongWords_SplitsIntoSpelledAndWordParts`,
`Verbalizers_SplitLetterRuns_NoRunOrMisalignedRun_ReturnsNull`

`FBI` is `F B I`, `pm` is `P M`, `a` is `A`, the output satisfies `SpelledGrammar`, and an empty text and `A1` are
rejected. `.` is `dot`, `/` in code `slash`, `&` is `and` in a web address and `ampersand` in any other dialect, and a
snowman has no name. `five people` becomes `Five people`, a leading padding space is kept, `World War two` is unchanged
and an empty or blank text is returned as it is. `Q&A` spoken `Q and A` splits into the spelled `Q`, the word `and`
over `&` and the spelled `A`; `5pm` spoken `five P M` into the word `five` over `5` and the spelled `P M` over `pm`;
`AT&T's` spoken `A T and T's` into the spelled `A T` and the words `and T's` over `&T's`. The result is `null` when
there is no letter run (`5%`), when the only part would be one spelled run (`FBI`), and when a run does not align with
the
letters of the source (`Q&A` spoken `Q and B` or `Q A`).

##### Limits, cultures and rejection

**Tests**: `Verbalizers_Digits_MalformedInput_ThrowsArgumentException`,
`Verbalizers_Grouped_WrongLength_ThrowsArgumentException`, `NumberVerbalizer_WorstCaseInputs_StayWithinOutputBound`,
`NumberVerbalizer_UnderForeignCultures_GivesIdenticalWords`, `NumberVerbalizer_InvalidDigits_ThrowArgumentException`

The longest cardinal and ordinal (`877877877877877`), 64 digits read one by one and the decimals at their caps are at
most 1,024 characters. A sweep over 0 to 2200 through every reading gives output with no digit, only the vocabulary of
the reference, no edge space and no doubled space. A sample of number words and a month name is the same under the
Turkish, Arabic, German, Thai and Persian cultures. Empty text, letters, a sign, spaces, a comma and non-ASCII digits
are rejected by cardinal, ordinal and digits; 16 significant digits, 65 digits, a bad fraction, a five-digit year, a
decade that is not a decade and a grouped reading of one or five digits are rejected as well.
