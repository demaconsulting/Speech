### AlphanumericTokenRecognizer Verification

#### Verification Approach

`AlphanumericTokenRecognizer` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/AlphanumericTokenRecognizerTests.cs`. The unit is a
pure function of one token's characters and its offset in the text, so the tests pass tokens as strings directly: no
tokenizer, no text and no other unit is involved. The tests compare the spoken texts of the returned spans, joined by a
bar, with the documented reading, and check offsets and kinds where they matter. The sentence-level rows
(`id-letter-digit`, `id-name-number`, `id-dash-*`) are rows of the golden file run by the subsystem tests, and the rule
order against the lexicons is verified by the `TextNormalizer` tests (see *NormalizationSubsystem Verification* and
*TextNormalizer Verification*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK, on every target framework of the test project
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files; the unit keeps no state

#### Acceptance Criteria

**Identifiers.** A token of capital letters and digits that starts with letters and alternates runs of one to three
letters and one to four digits is read with each letter run spelled and each digit run as a cardinal (up to three
digits, no leading zero), in year style (four digits, no leading zero) or digit by digit (a leading zero); the spans
are adjacent, cover the token and index the text through the token offset.
A word of four or more capitals before digits, more than four digits, lower case, a leading digit, no digits, a single
letter and an over-long token are not identifiers.

**Hyphenated names.** Letters, a hyphen and one to three digits (one to four after one to three capitals) give one
`Number` span over the hyphen and the digits, read by the identifier convention, and one to three capitals before the
hyphen a spelled `Initialism` span; more digits, no digits, mixed letters, a leading hyphen, digits before the hyphen
and ordinary compounds are not recognized. A later group of digits after a group that ends with a digit is separated by
the word `dash` in a `Symbol` span over the hyphen alone; a hyphen next to a letter is not spoken. A name that is itself
an identifier of letters and digits (`O5-2`) is spoken as that identifier, then the same `dash` and digits; a later
group of letters or an identifier is not recognized.

**Prefixed names.** A lower-case prefix of one to eight letters before an identifier or a hyphenated number of spelled
capitals leaves the prefix as written and gives the spans of the tail with the first one covering the hyphen after the
prefix; an all-capital, over-long or missing prefix, a name that is not spelled capitals and a lower-case tail are not
recognized.

**Roman numerals.** Every canonical numeral from I to XXXIX is read with its value (the expected numeral of each value
comes from an independent subtractive table); over every string of one to five numeral letters (19,607 strings) exactly
the canonical numerals of up to five letters are accepted, so `MIX`, `DID`, `MI`, `DC`, `CD`, `MD`, `CV`, `LCD`, `XL`
and `LVII` never are, nor lower or mixed case, `IIII`, `VX`, `XXXX`, a digit, a space, a period or a Unicode numeral.
The reader with a maximum is checked over the same strings against the canonical numerals from I to XCIX (`XL`, `L`,
`LVIII` and `XCIX` are read with a maximum of 99, none with 39, and `XIV` only with a maximum of 14 or more). The
designator nouns are matched whole and in any letter case (`class`, `Class`, `CLASS`) while `Classes`, `Class's`,
`Subclass`, `the` and the empty string are not designators. The ruler names and titles are matched as capitalized words
of their closed lists (`Henry`, `HENRY`, `King`, `KING`) and a lower-case word, a plural, a surname (`Ford`), a sequel
(`Rocky`, `Apollo`) and the empty string are not. A short name and a numeral joined by a hyphen are the
spelled letters and the cardinal, the number span starting at the hyphen, and a name of numeral letters only, a
single-letter or large or non-canonical or lower-case numeral, a name of four capitals and a longer chain are not
recognized.

#### Test Scenarios

##### Identifiers

**Tests**: `AlphanumericTokenRecognizer_RecognizeIdentifier_SpellsLettersAndReadsDigits` (a sixteen-row theory),
`AlphanumericTokenRecognizer_RecognizeIdentifier_SpansCoverTheTokenAtItsOffset`,
`AlphanumericTokenRecognizer_RecognizeIdentifier_OtherShapes_ReturnNull` (a ten-row theory)

`A4`, `B12`, `H2O`, `R2D2` and `MP3` give `A|four`, `B|twelve`, `H|two|O`, `R|two|D|two` and `M P|three`; `A100` reads
`one hundred`, `A007` reads its digits one by one, and four digits are read in year style: `RTX4090` is `forty ninety`,
`M1911` `nineteen eleven`, `A2000` `two thousand`, `B3008` `three thousand eight`, `C2639` `twenty six thirty nine`,
`D1001` `ten oh one`, `E1900` `nineteen hundred`, while a leading zero (`F0123`) stays digit by digit and three digits
(`G579`) a cardinal. `MP3` at offset 7 gives an `Initialism` span at 7 of
length 2 and a `Number` span at 9 of length 1. `COVID19`, `A12345`, `a4`, `A4b`, `4A`, `AB`, `A`, `A4-B`, a
fourteen-character token and the empty string return nothing.

##### Hyphenated names

**Tests**: `AlphanumericTokenRecognizer_RecognizeHyphenatedNumber_Name_ReadsTheNumberInPlaceOfTheHyphen` (a four-row
theory), `AlphanumericTokenRecognizer_RecognizeHyphenatedNumber_Capitals_AreSpelledThenTheNumber` (a seventeen-row
theory), `AlphanumericTokenRecognizer_RecognizeHyphenatedNumber_PossessiveAndLaterGroups_AreSpokenWithoutAJoint` (a
thirty-two-row theory), `AlphanumericTokenRecognizer_RecognizeIdentifier_Possessive_IsLeftAfterTheLastWord`,
`AlphanumericTokenRecognizer_RecognizeHyphenatedNumber_OtherShapes_ReturnNull` (a thirty-two-row theory)

`COVID-19`, `Catch-22`, `Boeing-737` and `Scp-184` at offset 5 give one span over the hyphen and the digits, at the
hyphen's offset, read `nineteen`, `twenty two`, `seven hundred thirty seven` and `one hundred eighty four`. `SCP-184`,
`F-16`, `B-52`, `A-1`, `SCP-049` and `SCP-1234` give a spelled span over the capitals (`S C P`, `F`, `B`, `A`) and a
number span over the hyphen and the digits (`one hundred eighty four`, `sixteen`, `fifty two`, `one`, `zero four nine`,
`twelve thirty four`); four digits are read in year style (`SCP-2000` `two thousand`, `SCP-3008` `three thousand eight`,
`SCP-2639` `twenty six thirty nine`, `SCP-4715` `forty seven fifteen`, `SCP-1001` `ten oh one`, `SCP-1900`
`nineteen hundred`, `SCP-1000` `one thousand`, `SCP-9999` `ninety nine ninety nine`), a leading zero (`SCP-0123`) digit
by digit and three digits (`SCP-579`, `SCP-999`) a cardinal; five digits (`SCP-12345`) are not recognized. `SCP-093's`
and `F-16` with a typographic possessive leave the possessive uncovered; `SCP-093-T2`, `SCP-093-EX`, `SCP-093-7` and
`SCP-093-T2's` give `S C P|zero nine three` and then `T|two`, `E X` or `seven`, each group's first span covering its
hyphen, except that the hyphen between two digits is the separate span `dash` (`SCP-093-7` gives
`S C P|zero nine three|dash|seven`; `SCP-049-2`, `MK-12-3`, `ID-123-45`, `SCP-049-2-A` (no dash before the letter),
`SCP-035-04-1` and `SCP-093-T2-5` (a dash after the digit of `T2`) read their groups apart); `B12's` gives `B|twelve`
ending before the apostrophe. `O5-2`, `O5-10`, `B12-3`, `MK12-3-4`, `O5-007`, `O5-2's` (straight and typographic) and
`A1B2-3` read a name that is itself an identifier of letters and digits (`O|five`) and then the word `dash` over the
hyphen after its last digit and each later digit group (`O|five|dash|two`, `M K|twelve|dash|three|dash|four`,
`dash|zero zero seven`). `COVID-1234`, `SCP-12345`, `COVID-`, `COVID-1a`, `-19`, `co2-19`, `well-known`, `a-b-12`,
`mid-1990s`, `COVID-19-related`, `COVID-19-T2`, `SCP-T2`, `SCP-093-t2` and `SCP-093--7` return nothing, and so do the
counters of the identifier-name rule: `R2-D2`, `A1-B2`, `A1-B`, `O5-2-A` (a later group of letters or an identifier),
`O5-`, `O5-12345`, `MP3-player`, `A4-sized`, `o5-2`, `O5a-2`, and the digit groups with no letters before them (`5-10`,
`1990-1995`, `555-1234`, `12-year-old`).

##### Prefixed identifiers and names

**Tests**: `AlphanumericTokenRecognizer_RecognizePrefixed_PrefixBeforeSpelledCapitals_IsItsOwnWord` (an eleven-row
theory), `AlphanumericTokenRecognizer_RecognizePrefixed_TokenStart_OffsetsTheSpans`,
`AlphanumericTokenRecognizer_RecognizePrefixed_OtherShapes_ReturnNull` (a sixteen-row theory)

`pre-SCP-035`, `Pre-SCP-035`, `anti-SCP-4715`, `post-SCP-1234`, `pre-SCP-093-EX`, `pre-SCP-035-D`, `pre-SCP-035's`,
`pre-WW2`, `post-MP3`, `non-A-1` and `iPhone-X2` give the spans of the tail, the first one covering the hyphen after the
prefix (`pre-SCP-035` covers `-SCP` and `-035` and reads `S C P|zero three five`; `pre-WW2` covers `-WW` and `2`); at
offset 20 `pre-SCP-035` gives spans at 23 and 27, each of length 4. `pre-COVID-19`, `pre-Catch-22`, `PRE-SCP-035`,
`T-SQL`, `pre-scp-035`, `-SCP-035`, `pre-`, `pre--SCP-035`, a nine-letter prefix, a prefix with a digit, `pre-SCP-`,
`pre-SCP`, a five-digit number, `pre-1990`, and the unprefixed `SCP-035` and `MP3` return nothing.

##### Roman numerals

**Tests**: `AlphanumericTokenRecognizer_TryReadRomanNumeral_CanonicalNumerals_GiveTheirValue` (the 39 values),
`AlphanumericTokenRecognizer_TryReadRomanNumeral_EveryNumeralLetterString_IsReadExactlyWhenCanonicalFrom1To39` (all
19,607 strings of one to five numeral letters: exactly the 35 canonical numerals of up to five letters are accepted),
`AlphanumericTokenRecognizer_TryReadRomanNumeral_OtherTokens_AreNotRead` (a twenty-one-row theory),
`AlphanumericTokenRecognizer_TryReadRomanNumeral_WithAMaximum_ReadsExactlyTheCanonicalNumeralsUpToIt`,
`AlphanumericTokenRecognizer_IsRegnalName_MatchesTheClosedListOfCapitalizedNames` (a fourteen-row theory),
`AlphanumericTokenRecognizer_IsRegnalTitle_MatchesTheClosedListOfCapitalizedTitles` (an eleven-row theory),
`AlphanumericTokenRecognizer_IsRomanDesignator_MatchesTheClosedClassOfSingularNouns` (a sixteen-row theory),
`AlphanumericTokenRecognizer_RomanDesignatorMaximum_IsTheLargestNumeralOfTheKind` (a twenty-three-row theory),
`AlphanumericTokenRecognizer_RecognizeHyphenatedRoman_NameAndNumeral_AreLettersAndCardinal` (a six-row theory) and
`AlphanumericTokenRecognizer_RecognizeHyphenatedRoman_OtherShapes_ReturnNull` (a twenty-nine-row theory)

`AR-II`, `MK-IV`, `SU-XXVII`, `F-IV`, `ABC-XXXIX` and `AR-II's` at offset 7 give the spelled letters and then the
cardinal (`A R|two`, `M K|four`, `S U|twenty seven`, `F|four`, `A B C|thirty nine`), the number span starting at the
hyphen. `CD-II`, `X-II`, `XM-VII`, `ID-III` (a name of numeral letters only), `AR-I`, `AR-V`, `AR-X` (a single letter),
`AR-XL`, `AR-LVII` (above 39), `AR-IIII`, `AR-ii`, `Ar-II`, `ar-II`, `ABCD-II`, `AR-II-B`, `AR-II-III`, `A1-II`, `AR-`,
`-II`, `AR--II`, `AR-II2`, `T-SQL`, `CD-ROM`, `AC-DC`, `WI-FI`, `SCP-035`, `pre-SCP`, `II` and the empty string return
nothing.

`Chapter`, `part`, `VOLUME`, `Act`, `Scene`, `Book`, `Section`, `Appendix`, `Article` and `Title` give the maximum 99,
`Class`, `level`, `Type`, `Phase`, `Stage`, `Tier`, `Grade`, `Category` and `Mark` give 39, and `Size`, `Titles`,
`Henry` and the empty string give 0. `Title` and `TITLE` are designators. The hyphenated name rows `SCP-045-IV`,
`SCP-045-XXXIX`, `SCP-045-IV's`, `ID-123-IX`, `MK-12-3-IV` and `O5-2-IV` give the word `dash` over the hyphen and the
cardinal after the digits (`S C P|zero four five|dash|four`), while `SCP-045-XL`, `SCP-045-I` and `SCP-045-V` keep the
spelled letters and `SCP-045-IIII`, `SCP-IV`, `SCP-045-iv` and `SCP-045-IV-` return nothing.
