### TechnicalReadings Verification

#### Verification Approach

`TechnicalReadings` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/TechnicalReadingsTests.cs` and by the
`TechnicalReadings_TryPhone_SeveralPieces_ReadsOneSpanPerChunk` test of `NumericGroupsTests.cs`. The unit is internal
and reached through `InternalsVisibleTo`; no mock or fake exists. The word readings are static functions of digit
groups, so the tests pass the groups of a row (the text split at its dots or dashes) and compare the spoken words
exactly; the phone and identifier readings use the real word lists (`NormalizationData.Default`) for the listed
service codes. The phone test builds a `CueContext` over the real classifier's pieces of a short text, with only the
first piece flagged as a sentence start. The identifier rules are also proved by the T-02 test of
`DecisionTableTests.cs`, and the readings in context by the corpus rows of the decision table tests (see
*DecisionTable Verification*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files

#### Acceptance Criteria

- **Digit by digit**: digits of any length are read one by one; a token longer than one chunk of 64 digits loses no
  digit
- **Identifiers**: three or more digits follow the identifier rules T-02.1 to T-02.4 and the default; four digits with
  no leading zero and a 0 in the hundreds and tens places, such as `5001`, are the cardinal ("five thousand one",
  T-02.5, R55) after a designation head, in a hyphenated code or after a letter, unless a fixed format (a port, a phone
  cue, a street number, a counter or section head, a PIN or code head, an extension, a line number, a named product)
  stands before the number; the groups of a dashed identifier are read by their length with "dash", a familiar pattern
  with pauses, an ISBN shape is recognized and the shape of groups is the length of each
- **Versions and addresses**: the groups of a version are read by their length, and the octets of an address at their
  shortest reading with "dot"
- **Phone numbers**: the phone shapes are recognized by the lengths of the groups, a phone number is read in groups with
  pauses, a listed service code as listed, a leading zero as "oh" and a plus as "plus"; a number written as several
  pieces is one reading with one span per whitespace-free chunk, and what is no phone number is rejected; a null
  context is rejected

#### Test Scenarios

##### Digits and identifiers

**Tests**: `TechnicalReadings_SpellDigits_MoreThan64Digits_ReadsEveryDigit`,
`DecisionTable_IdentifierDigits_ThreeOrMoreDigits_FollowsTheT02Rules`,
`DecisionTable_DesignationDigits_FourDigitsWithZeroHundredsAndTens_AreTheCardinal`,
`DecisionTable_Decide_ADesignationCue_ReadsThousandsAndAFixedFormatIsNot`,
`TechnicalReadings_DashedGroupsAndPausedGroups_ReadTheGroups`,
`TechnicalReadings_IsIsbnAndShapeOf_DigitGroups_AreRecognized`

Seventy sevens are read as 70 words "seven". The identifier rows give T-02.2 for `128` "one twenty eight", `305` "three
oh five" and the round `200` "two hundred"; T-02.3 for `1500` "fifteen hundred" and `3000` "three thousand"; T-02.4 for
`4090` "forty ninety"; the default for `007`, `8446`, `3007`, `0100` and `90210`, which are read digit by digit; and
T-02.1 for `2000` after a letter code ("two zero zero zero"), while `111` after a letter code is still T-02.2 ("one
eleven"). The designation rows give T-02.5 for `5001` "five thousand one", `3008` "three thousand eight" and `1001` "one
thousand one", and leave `010`, `007`, `128`, `305`, `5010` ("fifty ten"), `9999` ("nine nine nine nine"), `5000`
(T-02.3), `0123` and the five digits `50012` to the identifier rules. After a head, `Model 3007` is "three thousand
seven" and `Room 305` "three oh five", while `PIN 1001` and `gate code 1001` ("one zero zero one"), `port 8080`,
`extension 4455`, `line 128`, `the Boeing 747`, `DC 20500` and a call cue before `555` keep the identifier rules. The
dashed groups `5495-22` are "five four nine five dash twenty two", `049-2` "zero four nine dash two" and `12-3456`
"twelve dash three four five six"; the paused groups `123-45-6789` are "one two three, four five, six seven eight nine".
`978-3-16-148410-0` and `0-306-40615-2` are an ISBN and `12-34-56-78` and `978-3-16` are not; the shape of
`555-123-4567` is `334` and that of an 11-digit group is `9`.

##### Versions and addresses

**Tests**: `TechnicalReadings_Version_Groups_AreReadByTheirLength`,
`TechnicalReadings_IpAddress_Octets_AreReadAtTheirShortestReading`

`1.2.3` is "one point two point three"; `2026.12.07` reads the year as a year; `10.0.19045` reads the five-digit group
digit by digit; `1.2.3.1900` ends "nineteen hundred"; `1.234.5678` reads a three-digit group as a digit and a pair and
four digits as a year; a leading zero is read digit by digit; and `.5.3` says "zero" for the missing group. The octets
of `192.168.0.1` are "one nine two dot one six eight dot zero dot one", `10.100.108.4` reads the round `100` as "one
hundred" and `108` as "one oh eight", `256.1.1.1` reads `256` digit by digit and `10.20.30.40` reads every octet as a
number.

##### Phone numbers

**Tests**: `TechnicalReadings_IsPhoneShape_Groups_AreAPhoneByTheirLengths`,
`TechnicalReadings_Phone_Groups_AreReadWithPauses`,
`TechnicalReadings_TryPhone_SeveralPieces_ReadsOneSpanPerChunk`

`555-1234`, `555-123-4567`, `1-800-555-1234` and `44-20-7946-0958` after a plus are phone shapes; `1-2` after a plus,
`5-10`, `12345-6789`, `555-12-3456` and a number with a minus prefix are not. `555-0147` is "five five five, oh one four
seven"; `1-800-555-1234` reads the listed toll-free code as "one eight hundred"; `1-234-567-8901` gives "one, two three
four, five six seven, eight nine oh one" and, with a plus, "plus one, ..."; `555-014-7000` reads the single leading
zero of `014` as "oh" and the zeros of `7000` as "zero". In `Call +1 234 567 8901 now and 5 apples 3 times.` the
number is one
reading over four pieces with the spans "plus one,", "two three four,", "five six seven," and "eight nine oh one", idea
I-21; the later `5` is no phone number and `+5 10 15 20` is rejected; a null context throws `ArgumentNullException`.
