### NumericExpressionRecognizer Verification

#### Verification Approach

`NumericExpressionRecognizer` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NumericExpressionRecognizerTests.cs`. The unit reads a
text and a token array, so the tests call `TryRecognize` directly. Token offsets come from the real tokenizer of the
part-of-speech package through the helper `Fakes/NormalizationHarness.cs` (a test-only dependency; no tagger is
involved), because the readers are written against the tokenizer's real token shapes (`$` and `5.50` as two tokens,
`5pm` as one, `5-10` as one, the en dash as three). Tests that need exact control (hostile token ranges, the span-shape
property, the caps, the sentence-boundary flags) hand-build `NormalizationToken` arrays. The spoken words are checked
against the documented policy tables; the broad value ranges (currency, units, years, times, ranges and the many
plain-number rows) are rows of the examples corpus `data/normalization-examples/examples.tsv` (the `ideal` column),
which the examples test runs (see *NormalizationSubsystem Verification*), so the unit tests keep one fact per reading
rule. The span-shape invariants are checked over generated token sequences instead of a list of examples.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK, on every target framework of the test project
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Dependencies**: the real tokenizer through `Fakes/NormalizationHarness.cs`; no network, files or hardware
- **Isolation**: each test builds its own tokens; the unit keeps no state

#### Acceptance Criteria

**Numbers.** Plain numbers are read by shape (integers, signs, decimals, a leading point); thousands grouping must be
exactly one to three digits followed by groups of three, otherwise the token is left as written and counted; a leading
zero reads digit by digit without a fallback. An ordinal is read only with the suffix its number requires, in either
case; decades only for tens and hundreds, with the apostrophe form spanning both tokens. Every year cue, quantity cue
and counted noun decides year or cardinal as documented; with no cue a number from 1100 is a year and below that a
cardinal, and the guess is counted only where the two readings differ.

**Currency and units.** Currency symbols read dollars and cents (singular only for exactly one, cents only for exactly
two fraction digits), a magnitude word or letter is a follow-up span, a suffix code or symbol is per token without cents
and a prefix code is left alone. Percent is read only after a number; a unit of the closed, case-sensitive table is read
with its singular and plural and period flag; a strict unit (`in`, `m`, `g`, `s`, `l`, `L`, `V`, `J`) only where nothing
but a unit can stand; unlisted letters and unknown units are left alone. A tilde before a number is `approximately`,
glued dimensions are read with `by`, and a number with glued brackets or a possessive is read without them. A number and
a unit that modify the noun after them (a determiner or possessive before the number, a noun-like word after the unit)
take the singular unit, for every kind of unit and for the glued and hyphenated forms; a measure that stands alone, a
distributive `every`, a sign, and the letters other than the meter keep the plural or the letter.

**Times and dates.** Valid `h:mm` times are read with the glued, separate and dotted meridiem forms and invalid shapes
are identity without a fallback. Numeric dates follow the three orders with the ambiguity flag where month and day could
be exchanged; a date written with periods (day, month and a four-digit year) is read day first under every order; a date
with a month name is read per token with the month and the comma untouched; an ordinal day next to a month is a date
part; only a Title Case month name is a month; and the date context stops at a sentence boundary the normalizer keeps
(the period after `May` or a full month name), not at the period of a month abbreviation.

**Digit groups.** Ranges, hyphen-separated identifiers, dotted numbers, slash fractions (ambiguous
when they could be a date), mixed numbers and vulgar fractions are read as documented, and the en dash is read as `to`
only between two numbers that are both read. **Phone numbers** are a class of their own, read before the other shapes
and digit by digit, one span per group, over the several tokens a bracket or an international number takes.

**Compounds and glued letters.** The number of a hyphenated compound (`12-year-old`, `2.5-inch`) is one span
over the digits with the hyphen and the word left as written, a four-digit integer in the year range reads like a
year, and a number with one capital letter or `k` glued to it (`10K`, `5G`, `3D`) is read as the number and the
spelled letter in two adjacent spans; so is a plain integer followed by a hyphen and exactly one capital letter
(`033-D`, `12-C`, `3-D`), whose second span covers the hyphen and the letter; other shapes are left to the other rules
and a number with a glued letter is not a range endpoint.

**Limits.** Every produced span has one of the documented shapes (no whitespace, a comma or colon only between two
digits, at most two spans); oversized tokens, digit runs, fraction digits and group counts beyond the caps are left as
written and flagged as fallbacks; hostile token ranges throw without overflow; non-numeric and deferred shapes are
neither recognized nor flagged.

#### Test Scenarios

##### Numbers: shapes, ordinals, decades and years

**Tests**: `NumericExpressionRecognizer_PlainNumbers_AreReadByShape` (a four-row theory),
`NumericExpressionRecognizer_ThousandsSeparators_MustBeExactlyGrouped`,
`NumericExpressionRecognizer_LeadingZeros_AreReadDigitByDigit`,
`NumericExpressionRecognizer_Ordinals_RequireMatchingSuffix`,
`NumericExpressionRecognizer_Decades_AreRecognizedOnlyForTensAndHundreds`,
`NumericExpressionRecognizer_ApostropheDecade_SpansBothAdjacentTokens`,
`NumericExpressionRecognizer_Year_CueTable_DecidesYearOrCardinal`,
`NumericExpressionRecognizer_Year_NoCue_UsesDefaultAndIsCountedAmbiguous`,
`NumericExpressionRecognizer_Year_Approximator_LeavesTheDecisionToTheFollowingContext`,
`NumericExpressionRecognizer_Year_Possessive_GetsTheDecisionOfTheBareNumber`,
`NumericExpressionRecognizer_Year_AboveRange_IsAYearOnlyOnAStrongCue`

The theory covers an integer, a signed number, a decimal and a thousands number. The grouping test accepts `1,234` and
`1,000,000` and flags `1,23`, `12,34,567` and `1.234,5` as fallbacks; the leading-zero test reads `007` digit by digit.
`1st` to `4th`, `11th` to `13th` and `22nd` are read, `1th` and `2st` are not; `1990s` and `90s` are decades, `5s` and
`1995s` are not; `'90s` gives one span from the apostrophe to the `s` over two tokens, while `rock'90s` is not a decade.
The cue table runs every year cue, a month, a date context, an era, every quantity cue, unit, percent sign, currency,
magnitude word and counted noun; `1999` and `1100` read as years and `1066` as a cardinal, each counted ambiguous once,
while `2000` to `2009` and `1000` are never counted. The approximator test shows that `about`, `around`, `approximately`
and `roughly` leave the decision to what follows (`about 1999`, `approximately 1850` and `Right around 1989,` read as
years and are counted; `around 1066` stays a cardinal; `about 1500 people`, `around 1989 people`,
`approximately 1200 meters`, `about 1999 %` and `roughly 1999 million` are cardinals and not counted) while `over` and
`nearly` still decide a quantity and `in` and `by` a year. The possessive test reads `the 1989's hit` as a year
(counted) and `the 1989's votes` as a cardinal, and leaves `the 2000's` and `the 1990's` decades, `3's` and `747's`
cardinals, `2134's` a cardinal and `1,989's` unread. The above-range test reads `in 2134`, `by 2500`, `since 2134`,
`until 2200`, `year 2999`, `2134 AD`, `in 2105` and `in 2100` as year-style words (`twenty one thirty four`,
`twenty five hundred`, `twenty one oh five`) and never counts them, while `in 2500 words`, `in 2134 %`,
`in 2134 million`, `2134 apples`, a bare `2134`, `around 2134`, `about 2134`, `over 2134`, `in 3456`, `in 3000`,
`in 2,134`, `in -2134` and `in 2134.5` stay cardinals.

##### Currency and units

**Tests**: `NumericExpressionRecognizer_Currency_SymbolsCentsAndSingular`,
`NumericExpressionRecognizer_Units_TableSingularPluralAndPeriod`,
`NumericExpressionRecognizer_TildeBracketsDimensionsAndPossessive_AreReadAroundTheNumber` (the attributive singular
unit has its own scenario below)

The currency test checks `$5`, `$1`, `$5.50`, `$5.5`, `$5.123`, `€5.50`, `¥5.25`, a magnitude word and letter after a
symbol amount, the per-token suffix code (`5 USD`, `5.50 EUR`, `5 million USD`) without cents, and `USD 5` left alone.
The unit test goes through every unit of the table for the singular for `1` and the plural for `5` and `1.0`, the glued
and the joined forms, that exactly the period-bearing units set the period flag, and that `5 m`, `5 g`, `5 Kg` and a
unit with no number before it are left alone; `5 in`, `1 in`, `4 in. long` and `5in` are inches (singular for one),
while `4 in 10 cases`, `4 in the morning`, `2 in a row`, `3 in total`, `in` before a line break and `5in the` keep the
preposition; `5 m`, `1 m.`, `300 m (`, `5 m x 5 m`, `5 m away`, `300 m from the station`, `1 m from the wall`,
`4 m upstream`, `5 m to the gate`, `5 m of rope`, `3.5 m above the floor`, `2 m by 3 m`, `5 m north of town`, `3 g,`,
`10 s)`, `2 L.`, `5 l per day`, `12 V` and `1 J` are the strict units, and `205 kPa`, `1 kWh`, `30 psi`, `60 dB`,
`3000 rpm`, `9 m/s`, `5 mA` and `3 sec.` table units, while `5 g of it`, `5 l is`, `5 s and`, `5 m is`, `5 m and`,
`5 M from`, `5 m by hand`, `5 g from`, `5 A`, `5 A.`, `5 a day`, `5 K`, `5 N,`, `74 W.`, `5 m` before a line break and
`5 m` and a line break before `from`, and the glued `5g`, `5s`, `5l`, `5in the`, `5Kg` and `5KG`, keep the letter; the
glued meter is its own test (`NumericExpressionRecognizer_GluedMeter_IsMetersOrMillionBeforeACountedNoun`): `10m`,
`10m drop` (no determiner before the number), `10m.`, `10m,`, `10m from the edge`, `1m`, `2.5m`, `1.0m`, `1,000m` and
`-5m` are meters (singular for exactly one, a `Unit` span over the whole token, counted as ambiguous), and `a 10m drop`
is `ten meter` over the same span, `10m people`, `3m users`, `2.5m dollars`, `1m copies`, `3M users`, `1.5M people` and
`10m Meters` are million (a `Number` span, not counted), `5g`, `5s`, `5l`, `5L`, `5V`, `5J`, `5M` and `10M.` with no
counted noun are not units, and `$10m`, `£5m` and `$5M` stay the currency rule's million reading; the percent forms
(`50%`, `50 %`, a `%` alone) are part of it. The fourth test reads `~1000 ft` as `approximately`, `one thousand` and
`feet`, a lone `~` before `5` as `approximately` and leaves `~ word` and `~x` alone; `June 12th(` gives `twelfth` over
the four characters of `12th`, `50)` gives `fifty`; `5x5`, `1920x1080` and `10×20` give the two numbers and `by`, while
`0x10` and `2x` are left alone; `747's` and `3’s` give the number over the digits only.

##### Attributive units (the singular modifier)

**Tests**: `NumericExpressionRecognizer_Units_AttributiveBeforeANoun_AreSingular` (a twenty-eight-row theory),
`NumericExpressionRecognizer_Units_NotAttributive_StayPlural` (a thirty-row theory),
`NumericExpressionRecognizer_Units_LettersAfterANumber_AreNotReadByTheFrame` (an eight-row theory),
`NumericExpressionRecognizer_IsGluedMeasure_NumberWithAUnit_IsAMeasure` (listening finding L122-17: the glued units of
the tables, with separators and decimals, are measures; `5K`, a plain number, `5s`, a word, a spaced measure and an
over-long token are not), `NumericExpressionRecognizer_HyphenatedUnitAbbreviation_IsSingularUnit` (a twelve-row theory),
`NumericExpressionRecognizer_HyphenatedCompound_ReadsOnlyTheNumber` (the compounds that keep their reading),
`SpeechTextEn_Analyze_AttributiveUnit_IsSingularWhateverTheSelection`, and the examples-corpus rows with the
`unit-attrib-*`, `unit-plural-*`, `unit-min-mid` and `unit-m-glued-drop` provenance (formerly `number-cases.tsv`)

The first theory runs units that are not the one that was heard (kilometer, kilogram, foot, ounce, pound, minute,
millimeter, gigabyte, mile per hour, kilometer per hour, revolution per minute, degrees Fahrenheit and Celsius, the
degree sign), the glued forms (`a 7m wall`, `a 5kg sack`, `a 30°C day`), a decimal, the spaced meter (`the 100 m race`,
`a 3 m pole`), one ordinal-like modifier (`the first 100 m race`, `a new 5 kg bag`), a possessive (`Tom's 10 km run`), a
plural noun, a dimension adjective before the noun (`a 10 m long pole`, `a 6 ft tall man`, `the 4 in. thick board`) and
the unit with its period (`a 5 min. read`); each is the number and the singular unit. The second theory is the
counter-example set, which must keep the plural: no determiner before the number (`She carried 300 m of rope`,
`She ran 10 km yesterday.`, `It is 10 m tall.`, `It dropped 10 m.`, `about 5 kg`), a preposition, an adverb, a
conjunction, a verb or an auxiliary after the unit (`The 10 km took an hour.`, `The 5 kg is heavy.`,
`The 5 kg isn't heavy.`, `The 5 kg costs more.`, `The 3 mi per day was enough.`, `The 5 km and the 8 km ended.`), a mark
or a new sentence after the unit, nothing after it, a dimension adjective with no noun after it, a distributive `every`
or `each`, a number before the number (`two 5 kg bags`), a contracted `is` (`It's 5 km uphill`, `That's 5 kg sugar`), a
modifier outside the closed list (`a challenging 10 km walk`), a sign (`a -5 °C day`) and a glued unit with nothing
noun-like after it. The third theory shows that the letters and the preposition are not read by the frame
(`the 2 L train`, `a 4 in nail`, `the 4 in the box`, `a 5 g sample`, `a 12 V battery`, `the 5 s pause`,
`the 100 m is a sprint`, `the 5 M gap`): the number is the only span. The hyphen theory reads `10-km`, `5-kg`, `3-ft`,
`5-mi`, `5-m`, `90-min`, `2.5-kg`, `1,500-m`, `1500-m`, `10-km/h`, `50-Hz` and `8-oz` as the number and the singular
unit, the second span covering the hyphen and the unit, and the compound theory above keeps `5-km-long`, `5-g`, `5-s`,
`5-in` and `10-minutes` as the number only. The system test reads one text with a determiner-led measure and a measure
that stands alone with the full annotation selection and with normalization only, and gets the same spoken text from
both.

##### Times and dates

**Tests**: `NumericExpressionRecognizer_Times_ValidAndInvalidShapes`,
`NumericExpressionRecognizer_NumericDates_OrderAndValidation`,
`NumericExpressionRecognizer_NumericDates_FollowTheDateFieldOrder`,
`NumericExpressionRecognizer_DateFieldOrderOf_ReadsTheShortDatePattern` (a sixteen-row theory),
`NumericExpressionRecognizer_DateFieldOrderOf_InvariantCulture_IsMonthFirstAndNullThrows`,
`NumericExpressionRecognizer_MonthNameDates_DecomposePerToken`,
`NumericExpressionRecognizer_DayFirstMonthNameDates_AreSpokenWithTheAndOf`,
`NumericExpressionRecognizer_OrdinalDay_NextToMonth_IsDateTime`,
`NumericExpressionRecognizer_MonthContext_RequiresTitleCase`

The time test reads every valid shape of the table and leaves `25:99`, `5:60`, `5:30:15` and `13:30pm` as identity;
`5:30pm` and `5pm` give two adjacent spans inside the token (the time words, then the meridiem letters, with exact
offsets), `5 pm` and `5:30 pm` a time and a meridiem span, and `5:30 p.m.` a time span only (the initialism rule reads
the dotted letters). The numeric dates carry their ambiguity flags (`3/4/2024` counted, `12/12/2024`, `25/12/2024` and
`2024-12-25` not) and `13/13/2024`, `2/32/2024` and `5/5/5` are not dates. The order test reads twelve date tokens under
both `DateFieldOrder` values (and through the four-argument overload, which is month first): `07/12/2026` is
`July twelfth twenty twenty six` month first and `the seventh of December twenty twenty six` day first, `7/12/26`,
`03-04-2024`, `1/2/05`, `3/4/2024` and `12/01/1999` change the same way and are counted under both, `07/07/2026` changes
its form but is not counted, while `25/12/2026`, `12/25/2026`, `25-12-2026`, `2026-12-07` and `2026/07/12` read the same
under both; `13/13/2024`, `0/5/2024`, `2/32/2024`, `1/1/00` and `32/12/2024` are not dates under day first either;
`3/4`, `07.12.26`, `1,200`, `12.5` and `$5.50` read identically (and with the same count) under both; and
`~07/12/2026` reads `approximately` and then the day-first date, so the order reaches a date behind an approximation
sign. The pattern test feeds cloned invariant cultures with explicit short date patterns (no globalization data needed):
`M/d/yyyy`, `MM/dd/yyyy`, `yyyy/MM/dd`, `yyyy-MM-dd`, `yyyy'年'M'月'd'日'`, `MM/yyyy`, `yyyy`, `dd/mm/yyyy` (minutes,
not a month) and the unterminated `dd'/MM` are month first; `dd/MM/yyyy`, `d.M.yyyy`, `d-M-yy`, `yyyy-dd-MM`,
`"M" dd/MM` (quoted `M` skipped) and `\M dd/MM` (escaped `M` skipped) are day first, and `'d' M/dd` (quoted `d` skipped)
is month first. The invariant culture is month first and a null culture throws. `January 5, 2024`, `5th January 2024`
and `Dec 25 2024` are per-token spans with the month and the comma untouched. A day before a month name is the day-first
form: `15 March 2027`, `15th March 2027`, `1st March`, `15 Mar 2027` and `Sat. 5 Jan. 2024` give the day span
`the fifteenth of` (`the first of`, `the fifth of`) with the month and year spans as before and no comma inserted,
`15 March, 2027` keeps its source comma, `the 15 March 2027` gives `fifteenth of` (no second `the`), and
`March 15, 2027`, `March 15th`, `Dec 25 2026` and `Jan 5 Feb 3` (the day after a month) keep the month-first readings;
`15 may 2027`, `15 march 2027`, `32 March`, `015 March`, `15.5 March`, `15 days in March` and `5th of January` are not
day first, and a month on a hand-built token that starts a sentence leaves the day a plain ordinal (`fifth`). An ordinal
day next to a month (`January 5th`, `5th January`) is a `DateTime` span, while `the 5th floor`, `January 45th` and an
ordinal after a kept sentence boundary stay plain numbers. `may 5`, `MAY 5` and `jan 5` give no month context.
Hand-built tokens with the break flag on chosen tokens decide the boundary rule without the tokenizer: after `May.` or
`January.` the number is no day (`May. 5 people` is `five`), while `Jan. 5` and `Dec. 25 people` keep the date, and a
blank line between a month and a number ends it.

##### Digit groups

**Tests**: `NumericExpressionRecognizer_HyphenGroups_RangePhoneIdAndDate`,
`NumericExpressionRecognizer_HyphenRange_PlausibilityAndYearSpans` (a thirty-three-row theory),
`NumericExpressionRecognizer_HyphenIdentifiers_TheHyphenBetweenGroupsIsTheWordDash` (a seven-row theory),
`NumericExpressionRecognizer_HyphenIdentifiers_LeaveTheOtherHyphenShapesAlone` (a fourteen-row theory),
`NumericExpressionRecognizer_DottedGroups_VersionAndAddress`,
`NumericExpressionRecognizer_DottedDates_ThreePartsDayFirst_AreDates`,
`NumericExpressionRecognizer_DottedDates_NotDates_AreUnchanged`,
`NumericExpressionRecognizer_DottedDates_YearRangeIsTheSlashDatesRange`,
`NumericExpressionRecognizer_DottedDates_IgnoreTheCultureOrder`,
`SpeechTextEn_Analyze_DottedDate_IsADayFirstDateWhateverTheSelection`,`NumericExpressionRecognizer_SlashForms_FractionsDatesAndIdentity`,
`NumericExpressionRecognizer_VulgarFractionsAndMixedNumbers`,
`NumericExpressionRecognizer_EnDashRange_RequiresBothEndpointsRead`,
`TextNormalizer_Normalize_HyphenBetweenDigitGroups_IsTheWordDash` (an eight-row theory),
`TextNormalizer_Normalize_PartNumbers_AreDigitIdentifiersNotRanges` (a nine-row theory)

Hyphen groups read plausible ranges (`5-10`, `1990-2000`) and identifiers (`049-2`, `123-45-6789`: one span per group
and the word `dash` in a span over each hyphen between two groups) and the leading-zero and size rules. The range theory
proves the plausibility rule: part numbers and implausible pairs are identifiers (`10029-116` is
`one zero zero two nine dash one one six`, `5495-22` is `five four nine five dash two two`, `97468-01`, `10000-20000`,
`1234567-8`, `5495-1234`, the reversed and equal four-digit pairs `2024-2020` and `2024-2024`, `1000-50`, `1999-00`,
`2100-21`), a year span in shorthand is read as a year and a cardinal (`1995-97` is
`nineteen ninety five to ninety seven`, `2020-21`, `1914-18`, `1861-65`, `1234-56`), and the ranges, long year spans and
scores that read `to` today are unchanged (`10-20`, `3-5`, `5-10`, `12-3456`, `1-100000`, `1990-1995`, `1999-2001`,
`1914-1918`, `3-2`, `4-2`, `5-3`, `12-3`, `100-50`, `102-98`, `10-10`), as are the phone shapes `555-0137` and
`123-4567`. The sentence theory repeats the part numbers, scores and year spans in running text next to `12-year-old`,
`O5-2` and `SCP-049-2`, which keep their readings. Dotted groups read versions and addresses with the word dot (`3.2.1`,
`192.168.0.1`) and the cardinal and digit-by-digit group rules and the eight-group cap, and `12.25.2024` is a date. The
batch 122 tests (listening findings L122-01 and L122-02, authored examples) are
`NumericExpressionRecognizer_DottedGroups_AddressIsDigitByDigit` (four groups of one to three digits, each at most 255,
are read digit by digit, including `10.20.30.40`, `255.255.255.255`, `0.0.0.0` and `127.0.0.1`; a group above 255 or of
four digits, three groups and five groups are a version; and a version word before a four-group number, in any case,
makes it a version while another word does not), `NumericExpressionRecognizer_DottedGroups_VersionUsesDot` (`1.10.2`,
`4.12.7`, `10.0.19045` and `2.1.1`; the decimals `3.14`, `14.30` and `2.1`, money, thousands and times keep their
reading, and so do the date and phone readings),
`NumericExpressionRecognizer_DottedGroups_VersionMarkerIsTheWordVersion` (`v1.2.3`, `V1.2.3`, `v2.0`, `v1.10.2.3`,
`v2.0.2026` and `v07.12.2026` are the word version over the marker and the number read as a version; `v2`, `v1,2,3`,
`v1:2`, `v1-2-3`, `v1.2.3x`, `v1.2.3-rc1` and a word that starts with v are not read) and
`NumericExpressionRecognizer_DottedGroups_PreReleaseTagIsPartOfTheVersion` (each of the nine tags of the closed list in
lower and upper case, with and without a marker, as a span of its own over the hyphen and the tag, `rc` spelled `R C` as
an `Initialism` span; `2.1.1234-beta` is a version; a tag outside the list, with a number, a second tag or a further
group is left as written; `2.1-beta` has no dot), and the analyzer test
`SpeechTextEn_Analyze_DottedNumber_AddressAndVersionUseDotWhateverTheSelection` reads an address, a marked version with
a tag, a version, money, a decimal, a date and a phone number in one text under both annotation selections; the
examples-corpus rows with the `dot-*` and `date-dotted-*` provenance (formerly `number-cases.tsv`) pin the same through
the normalizer. The hash label (listening finding L122-16, authored examples) is pinned by
`NumericExpressionRecognizer_HashIdentifier_IsTheWordNumberAndDashSeparatedDigits` (`#217-6`, `#1-3`, `#555-1234`,
`#12-34-56`, `#2024-01-15`, `#0042-7` and `#1990-1995` are the word number over the hash and the groups digit by digit
with a dash span over each hyphen, with the spans, kinds and offsets; the same groups without the hash keep their range,
score, phone, year-range and identifier readings; `#5` is `number five`; `#217-6x`, `#2024-goals`, `#hashtag`, `##5`,
`#217-`, `#-6`, `#217--6` and the en dash form are not read; more than 64 digits is a fallback),
`NumericExpressionRecognizer_PhoneNumbers_NeedAWordStartAndATokenEnd` (`#555-1234` is the label and not a phone number),
`TextNormalizer_Normalize_HashIdentifier_IsNumberAndDashSeparatedDigits` (a five-row theory in running text) and the
golden rows `hash-identifier` and `hash-identifier-unchanged`. The dotted date tests (listening finding L118-02) read
eleven unflagged dates (one and two digit parts, a leading zero, a day above twelve, the month-first fallback
`12.25.2026`, equal parts, years from 1850 to 2031) under both `DateFieldOrder` values with the same day-first reading
and the ambiguity flag; in a sentence, through the tokenizer, and before the period that ends it (`on 7.12.2026.`); they
leave twenty-one forms as the numbers they were, now read with the word dot (`1.2.3`, `1.2.30`, `1.2.10`, `192.168.1.1`,
`10.0.2026`, `07.12.26`, `13.13.2026`, `07.12.0999`, a fourth group, a decimal, and the year-first forms `2026.12.07`,
`2024.1.15` and `2026.12.31`) and a sign, a currency sign or a suffix as identity; they compare the dotted and the slash
reading of one day and month with twelve different last parts to pin that the year range is the slash date's, and record
the known limit that `2.1.1234` is read as a date (the test pins the range and does not assert that a version is a
date); and they check that the culture order never changes a dotted date while it changes `07/12/2026`; the analyzer
test `SpeechTextEn_Analyze_DottedDate_IsADayFirstDateWhateverTheSelection` runs the whole analyzer with all annotations
and with normalization only and reads the dotted dates the same way in both. Slash forms read fractions (`7/16`
ambiguous, `3/32` not), dates, and leave `24/7` and `9/11` alone; vulgar fractions are read alone, glued (`5½`) and
after a whole number (`3 ½`, `3 1/2`). The en dash is read as `to` only when both neighbors are read as numbers (`5–10`,
`1,234–5,678`, `5:30–6:30`, `5–10kg`, every dash of `1–2–3`); `1–2D` (its `2D` is a number with a glued letter, not a
complete number), `1,23–5`, `5–25:99` and `5–10x` keep the dash and every token follows its own rule. In the identifier
theory every second span is the dash over exactly one hyphen, and the others are digits only; in the other theory the
ranges, scores, year ranges and dates keep their words, and `10-20kg`, `1,000-2,000`, `1.5-2.5`, `10:30-11:30`, `-5-3`
and the spaced `1 - 2` are not read and keep their hyphen (not changed by the dash rule).

##### Phone numbers

**Tests**: `NumericExpressionRecognizer_PhoneNumbers_AreReadDigitByDigitOneSpanPerGroup` (a twenty-row theory),
`NumericExpressionRecognizer_PhoneNumbers_LeaveOtherShapesToTheirOwnReaders` (a sixteen-row theory),
`NumericExpressionRecognizer_PhoneNumbers_NeedAWordStartAndATokenEnd`,
`TextNormalizer_Normalize_PhoneNumbers_AreReadDigitByDigitWithTheirSeparatorsKept` (a five-row theory), the
examples-corpus rows with the `phone-*` provenance (formerly `number-cases.tsv`) and the `num-phone-forms` row of
`normalization-cases.tsv`

The local number, three, three and four digits with hyphens or periods (with or without the country prefix `1`), the
same with a bracketed area code joined by a space, a hyphen or nothing, and the international numbers with a plus
sign (`+1 234 567 8901`, `+1-234-567-8901`, `+1 (234) 567-8901`, `+44 20 7946 0958`, `+33 1 23 45 67 89`) are each one
match that covers all the tokens of the number, with one span per group read digit by digit (the plus sign in the
span of the country code, a period-joined run of groups one span) and the hyphens, brackets and spaces left as written
between the spans. A year range, a date, a range or a score, a grouping that is not one of the layouts, groups with
spaces only, a plus-number of fewer than eight digits or of nine digits after `+1`, a version and an address, a number
glued to a letter or symbol, and a number after the phone number are not read as a phone number (or not extended by
it); the closing brackets of a bracketed phrase stay with the last token.

##### Hyphenated compounds and glued letters

**Tests**: `NumericExpressionRecognizer_HyphenatedCompound_ReadsOnlyTheNumber` (a nineteen-row theory),
`NumericExpressionRecognizer_HyphenatedCapitalLetter_ReadsTheNumberAndSpellsTheLetter` (a six-row theory),
`NumericExpressionRecognizer_HyphenatedCapitalLetter_LeavesOtherShapesAlone`,
`TextNormalizer_Normalize_NumberHyphenCapitalLetter_IsTheNumberAndTheSpelledLetter` (an eight-row theory, with the
bracket, comma, period and colon next to the token: `(Incident report 033-D), requiring` is `(Incident report zero three
three D), requiring`),
`NumericExpressionRecognizer_CapitalLetterGlued_ReadsTheNumberAndSpellsTheLetter` (a six-row theory),
`NumericExpressionRecognizer_CapitalLetterGlued_LeavesOtherShapesAlone`

`12-year-old`, `24-hour`, `2.5-inch` and `1,500-seat` give one `Number` span over the digits (`twelve`, `twenty four`,
`two point five`, `one thousand five hundred`) with the hyphen as the next character, and `1500-word` and `2000-seat`
read like years (`fifteen hundred`, `two thousand`); the same one span is the whole reading of `3-D-printed`, `3-D's`,
`9-a-side`, `5-km-long`, `5-g`, `5-s`, `5-in`, `10-minutes`, `033-Safe`, `1.5-D` and `1,000-D` (a number, a hyphen and
exactly a unit, `10-km` or `5-m`, is the number and the singular unit instead; see *Attributive units*). `3-D`, `033-D`,
`033-A`, `12-C`, `100-W` and `2000-A` give a `Number` span over the digits and an `Initialism` span over the hyphen and
the letter (`three` and `D`, `zero three three` and `D`); `3-d`, `3-D-printed`, `3-D's`, `1.5-D`, `1,000-D` and `5-D1`
give the one span of a compound, and `-5-D` and `5-` are not read by this rule. `10K`, `10k`, `5G`, `3D`, `12B` and
`401K` give a `Number` span and a one-character `Initialism` span (`ten` and `K`); `10x`, `5a`, `10KB2`, `1.5M`,
`1,000K`, `-5K` and `10Kx` are not read by this rule, and `5MB` stays the unit `five megabytes`. The range test above
shows `2D` of `1–2D` read as `two` and `D` while the en dash stays.

##### Span shapes

**Test**: `NumericExpressionRecognizer_Spans_AreOnlyTheDocumentedShapes_OverGeneratedTokens`

Seeded generated token sequences from the numeric alphabet are recognized at every index and every span of every match
is checked: inside the text, non-empty, ascending and disjoint, no whitespace, no `;`, a `,` or `:` only between two
ASCII digits, a spoken text that matches `[A-Za-z' ]+` with no digit, at most two spans (the digit groups of a phone
number or identifier, one span per group, are the exception and are checked as digits, periods or a plus sign only, with
only hyphens, brackets and single spaces between them) and at least one consumed token, and a two-token span only for a
currency symbol or apostrophe token with its adjacent number or decade token (or the two halves of a glued meridiem
token, the digits of a hyphenated compound, or the number and the glued capital letter (with its hyphen, when
hyphenated), which is an `Initialism` span).

##### Limits, hostile tokens and non-numeric shapes

**Tests**: `NumericExpressionRecognizer_Caps_LeaveOversizedTokensAsWrittenAndFlagFallback`,
`NumericExpressionRecognizer_HostileTokenRanges_AreRejectedWithoutOverflow`,
`NumericExpressionRecognizer_DeferredAndNonNumericShapes_AreIdentityWithoutFallback`

Tokens of 128 and 129 characters, digit runs of 15, 16, 64 and 65 digits, 32 and 33 fraction digits and 8 and 9 groups
behave as documented; a 129-character numeric token returns a fallback match without a scan. Token arrays with an empty
token, a negative start, a start or length near `int.MaxValue` and a token beyond the text throw `ArgumentException`
without an arithmetic overflow. `101a`, `1e5`, `0x1F`, `1_000`, `Q3`, `F-16`, `COVID-19`, `mid-1990s`, `1.5M`, `VIII`, a
full-width digit and a digit followed by a combining mark produce no match, no span and no fallback.

Concurrent recognition of the same tokens gives identical results; that is verified at subsystem level by
`NormalizationSubsystem_Normalize_ConcurrentRequests_ReturnIdenticalResults`.
