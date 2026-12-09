### NumericExpressionRecognizer

**Purpose**: Recognize the numeric expressions of English text at a token and say how each token of the
expression is spoken: numbers, ordinals, decimals, fractions, years and decades, currency, percent, units,
times, dates and digit groups. The unit answers one question for one candidate token: does an expression start
here, which spans does it consist of, how many tokens does it consume, and was the reading a counted default
or a numeric fallback. It builds no `AlignedText`, decides no period or sentence break and keeps no state;
`TextNormalizer` owns those decisions and `NumberVerbalizer` builds the words.

**Data Model**: `NumericExpressionRecognizer` is an `internal static` class holding read-only tables, the
limits below and two internal value types:

- `NumericSpan(Start, Length, Spoken, Kind)`: one replacement the match asks for. `Kind` is `Number`,
  `Currency`, `DateTime` or `Unit` (see *NormalizationAlignment Design*)
- `NumericMatch`: a readonly struct with up to two spans held inline (`SpanCount`, indexer; a phone number or
  identifier has one span per digit group, at most eight, held in an array), `TokensConsumed` (at least 1),
  `Ambiguous` (at most one count per match), `Fallback` (the token looks numeric but is left as written, or was
  read digit by digit because of a limit) and `PeriodUnit` (the last span is a unit token that may carry an
  abbreviation period, so `TextNormalizer` applies its period and sentence rules to it). A match with no span
  and `Fallback` set means "numeric-looking, left as written"

*Limits.* They bound the work per token and the size of any value and are enforced before a reading is built.

- Token length scanned (`MaxTokenLength`): 128 characters; a number-like token beyond it is left as written,
  fallback, without scanning it
- Digit groups per number (`MaxGroups`): 8; more is left as written, fallback
- Cardinal: 15 digits (999 trillion); 16 to 64 digits are read digit by digit, fallback; more is left as
  written, fallback
- Fraction digits of a decimal: 32; more is left as written, fallback
- Ordinal: 15 digits; more is left as written, fallback
- Digit-by-digit total of a hyphen or dotted group number: 64 digits; more is left as written, fallback
- Telephone number: at most 8 groups, 8 to 15 digits when it starts with a plus sign, and at most 24 tokens
  examined; anything beyond is not a telephone number (the other readers then see the token)
- Neighbor token examined as a word (unit, month, cue word): 16 characters; a longer neighbor is never a cue
- Look-behind and look-ahead: at most 3 tokens, each a constant-time test
- Spoken value: 1,024 characters; the writer throws rather than truncates

*Tokens and context.* The tokenizer is whitespace driven and not uniform: `$5.50` is two tokens (`$`, `5.50`),
`¥500` and `-$5` one, `50%` two, `5pm` one, `5-10` one, `5–10` (en dash) three, `1990's` one and `'90s` two.
The recognizer therefore classifies whole tokens by shape and never assumes a split. Two tokens are **joined**
when they are adjacent or separated by exactly one space, no-break space (U+00A0) or narrow no-break space
(U+202F); a tag placeholder is already one space, so a number, a tag and a unit still join. Every neighbor
access checks the neighbor's length and bounds first, so a hostile token list cannot overflow or cause a long
scan.

*Vocabularies* (private tables; case-sensitive unless stated):

- **Months**: the twelve Title Case full names and the abbreviations `Jan Feb Mar Apr Jun Jul Aug Sep Sept Oct
  Nov Dec`, each with or without one trailing period (`IsMonthToken`). `May` is a month only in Title Case
  and only with a day or year neighbor (`May 5`, `in May 2024`); `may 5` and `May I go?` are untouched. Only
  the period of a month **abbreviation** (`Jan.`, `Sept.`) continues a date: the abbreviation lexicon consumes
  that period and suppresses the tokenizer's break after it. A full name and `May` have no lexicon row, so the
  period after them ends the sentence and the next number has no date context (`May. 5 people`)
- **Year cues** (previous token, ignoring case): in, since, until, till, by, during, circa, before, after, year
- **Quantity cues** (previous token, ignoring case): over, under, nearly, exactly, only, just, almost, than, all,
  some, another, these, those, many, few, total. The approximators `about`, `around`, `approximately` and `roughly`
  are **not** cues: they approximate a date as readily as a count (`around 1989`, `around 1989 people`), so what
  follows the number decides
- **Quantity nouns** (next token, ignoring case): people, persons, users, items, words, steps, times, days,
  hours, minutes, seconds, dollars, euros, pounds, miles, feet, meters, kilometers, units, pieces, copies,
  cases, points, votes, members, students, employees, customers, participants, visitors, calories, years
- **Eras** (next token, after a four-digit number): `AD`, `A.D.`, `BC`, `B.C.`, `BCE`, `CE`
- **Magnitude words** (lowercase): thousand, million, billion, trillion
- **Fraction denominators**: 2 to 10, 16, 32, 64, 100; **vulgar fractions**: `½ ⅓ ⅔ ¼ ¾ ⅛ ⅜ ⅝ ⅞`
- **Currencies**: `$` and `USD` (dollar(s), cent(s)); `€` and `EUR` (euro(s), cent(s)); `£` and `GBP`
  (pound(s), penny/pence); `¥` and `JPY` (yen, yen; no minor unit)
- **Units** (the word-like and single-letter units `in`, `m`, `g`, `s`, `l`, `L`, `V`, `J` are in the strict table
  below):

| Written | Singular | Plural | Written | Singular | Plural |
| --- | --- | --- | --- | --- | --- |
| `mm` | millimeter | millimeters | `MB` | megabyte | megabytes |
| `cm` | centimeter | centimeters | `GB` | gigabyte | gigabytes |
| `km` | kilometer | kilometers | `TB` | terabyte | terabytes |
| `ft`, `Ft` | foot | feet | `Hz` | hertz | hertz |
| `yd` | yard | yards | `kHz` | kilohertz | kilohertz |
| `mi` | mile | miles | `MHz` | megahertz | megahertz |
| `mph` | mile per hour | miles per hour | `GHz` | gigahertz | gigahertz |
| `km/h` | kilometer per hour | kilometers per hour | `ms` | millisecond | milliseconds |
| `mg` | milligram | milligrams | `hr`, `hrs` | hour | hours |
| `kg` | kilogram | kilograms | `min` | minute | minutes |
| `lb`, `lbs` | pound | pounds | `°` | degree | degrees |
| `oz` | ounce | ounces | `°C` | degree Celsius | degrees Celsius |
| `ml` | milliliter | milliliters | `°F` | degree Fahrenheit | degrees Fahrenheit |
| `KB`, `kB` | kilobyte | kilobytes | `PB` | petabyte | petabytes |
| `nm` | nanometer | nanometers | `µm`, `μm` | micrometer | micrometers |
| `m/s` | meter per second | meters per second | `km/s` | kilometer per second | kilometers per second |
| `kph` | kilometer per hour | kilometers per hour | `rpm` | revolution per minute | revolutions per minute |
| `µg`, `μg` | microgram | micrograms | `mL` | milliliter | milliliters |
| `cL` | centiliter | centiliters | `dL` | deciliter | deciliters |
| `Pa` | pascal | pascals | `hPa` | hectopascal | hectopascals |
| `kPa` | kilopascal | kilopascals | `MPa` | megapascal | megapascals |
| `GPa` | gigapascal | gigapascals | `dB` | decibel | decibels |
| `psi` | pound per square inch | pounds per square inch | `mA` | milliampere | milliamperes |
| `mW` | milliwatt | milliwatts | `kW` | kilowatt | kilowatts |
| `MW` | megawatt | megawatts | `GW` | gigawatt | gigawatts |
| `Wh` | watt hour | watt hours | `kWh` | kilowatt hour | kilowatt hours |
| `MWh` | megawatt hour | megawatt hours | `GWh` | gigawatt hour | gigawatt hours |
| `mV` | millivolt | millivolts | `kV` | kilovolt | kilovolts |
| `kJ` | kilojoule | kilojoules | `MJ` | megajoule | megajoules |
| `kN` | kilonewton | kilonewtons | `kcal` | kilocalorie | kilocalories |
| `µs`, `μs` | microsecond | microseconds | `ns` | nanosecond | nanoseconds |
| `sec`, `secs` | second | seconds | `Mbps` | megabit per second | megabits per second |
| `Gbps` | gigabit per second | gigabits per second | | | |

The units `ft`, `Ft`, `yd`, `mi`, `lb`, `lbs`, `oz`, `hr`, `hrs`, `min`, `sec` and `secs` may carry an abbreviation
period (`ft.`). A unit is singular only for exactly `1` (no fraction, no leading zero); `1.0` and `1.5` are plural.

- **Strict units** (written like a word or a letter; read only where nothing but a unit can stand, see *Percent and
  units*): `in` (inch), `m` (meter), `g` (gram), `s` (second), `l` and `L` (liter), `V` (volt), `J` (joule). `A` (the
  article and the grade), `K` (the thousand of `50K`), `N` and `W` (the compass points of `40 N, 74 W`) are not
  units: the letter is left as written.

**Span shapes (normative).** Every span the unit produces has one of these shapes, none contains whitespace,
and a `,` or `:` appears only between two ASCII digits:

| Shape | Covers | Examples |
| --- | --- | --- |
| S1 | One token | `42`, `5kg`, `1,234.50` |
| S2 | A token and its adjacent period token (made by `TextNormalizer`) | `lbs` and `.` |
| S3 | A currency symbol token and its adjacent number token | `$` `5.50` |
| S4 | An apostrophe token and its adjacent decade token | `'` `90s` |
| S5 | The two halves of one glued-meridiem token | `5pm`: `5`, `pm` |
| S6 | The part of a token before glued brackets or a possessive | `12th(`: `12th` |
| S7 | The tilde and the number of a glued approximation (a unit may follow) | `~1000`: `~`, `1000` |
| S8 | The numbers and the sign (a `Symbol`, `by`) of glued dimensions | `5x5`: `5`, `x`, `5` |
| S9 | The number and the hyphen with its one capital letter of a hyphenated letter | `033-D`: `033`, `-D` |
| S10 | One digit group of a telephone number (`+` joins its country code) | `+44 20 7946`: `+44`, `20`, `7946` |
| S11 | The hyphen between two digit groups of an identifier, the word `dash` | `049-2`: `049`, `-`, `2` |

A construct of several tokens becomes several spans in source order, one per token or S3/S4 pair, never
reordered and never merged across a gap; a unit or currency word is attached to the unit token or the magnitude
word. `$5 million` is the span `$5` (`five`) and the span `million` (`million dollars`); `5 million USD` is the
span `5`, the consumed word `million` (no span) and the span `USD` (`dollars`).

#### Reading policy

The policy is normative: it is fixed, lexical (shapes, symbols, a few cue words; never the part of speech)
and en-US. Every entry below is a golden row of the subsystem tests, as are the identity cases. Spoken values
follow the conventions of *SpeechTextEn System Design*, *Spoken-Text Conventions*. Only the ASCII digits `0-9`
make a number; full-width, Arabic-Indic, mathematical and superscript digits are never numbers (identity).

**Shape classification.** A telephone number is recognized first, before the shape of any token is considered (see
*Digit groups, ranges, phone numbers, fractions*). Any other token that starts like a number is scanned once, left to
right, into a sign
(`-`, `+` or U+2212), an optional currency symbol or `#`, up to eight digit groups with the separator before
each (`,` `.` `:` `/` `-`; a separator continues the number only when a digit follows it) and the text after
the digits. A character outside this alphabet or a suffix that is not in the tables makes the token
**not numeric**: identity, no fallback count (`3D`, `101A`, `1e5`, `0x1F`, `1_000`, `Q3`). Otherwise the
separators decide the shape, and the shape decides the reader, in this order:

1. a single group (an integer, or a decimal when one period separates two groups, or en-US thousands when
   commas do): the plain-number readers below;
2. commas and periods only but not a valid en-US number (`1,23`, `1.234,5`, `12,34,567`, `1,2,3`): left as
   written, **fallback**;
3. a colon: a time; slashes: a fraction or a date; hyphens: a range, identifier or date; three
   or more periods: a dotted number (an address or a version, groups joined by `dot`), or a date when there are exactly
   three groups of a day, a month and a four-digit
   year (see *Dotted dates* below); any other mixture of separators (`10.0.0.1/24`): identity.

**Integers, decimals, ordinals, digit sequences.**

- `0`, `42`, `100`, `101`: `zero`, `forty two`, `one hundred`, `one hundred one` (no `and`)
- `1,234`, `1,000,000`: `one thousand two hundred thirty four`, `one million`; separators must be exactly one
  to three digits (no leading zero), then groups of three
- `-5`, `−7` (U+2212), `+3`: `minus five`, `minus seven`, `plus three`; a sign only when glued to the digits;
  with a time, date, range or dotted shape it is not read
- `007`, `00`, `0123`: `zero zero seven`, `zero zero`, `zero one two three`; a leading zero on more than one
  digit is an identifier, digit by digit, no fallback (up to 64 digits)
- 10 to 15 digits: cardinal (`1234567890` is `one billion ...`, no phone guess); 16 to 64 digits: digit by
  digit, **fallback +1**; over 64 digits, a token over 128 characters or over 8 groups: left as written,
  **fallback +1**, no span
- `1,23`, `1.234,5`, `12,34,567`: left as written, not en-US, **fallback +1**
- `3.5`, `.5`, `5.0`, `-3.5`, `1.234`: `three point five`, `point five`, `five point zero`, `minus three point
  five`, `one point two three four`; fraction digits one by one, zeros kept; a period is a decimal point, never
  thousands; over 32 fraction digits: left as written, **fallback**
- `1st`, `2nd`, `3rd`, `11th`, `21st`, `101st`, `1,000th`, `1ST`: `first`, `second`, `third`, `eleventh`,
  `twenty first`, `one hundred first`, `one thousandth`, `first`; the suffix (any case) must fit the number
  (`1th`, `2st`, `11st` stay identity); a leading zero (`01st`) is not an ordinal; over 15 digits: left as
  written, **fallback**
- `#5`, `#007`: `number five`, `number zero zero seven`; a hash glued to the digits; `# 5` leaves the hash alone
  and reads `five`
- A token that ends with glued brackets (the tokenizer's `12th(` of `12th(?)`, `5)`) is read without them, with the
  same context (`June 12th(` is the day `twelfth`); the brackets are not covered and stay as written
- A possessive on a number (`747's`, `3’s`): the number is read over the digits and the `'s` stays as written after
  it (`seven hundred forty seven's`); a decade (`1990's`) is still the decade
- A tilde before a number, glued or as its own token joined to a number token (`~1000 ft`, `~ 5`): the tilde is
  `approximately` and the number (with its unit) is read as if the tilde were not there. The sign of approximate
  equality `≈` is the symbol rule's `approximately equal to`
- Two integers joined by a dimension sign in one token (`5x5`, `1920x1080`, `10×20`): three spans, the first
  number, `by` over the sign, the second number (`one thousand nine hundred twenty by one thousand eighty`); a first
  number that is a lone `0` is a hexadecimal prefix (`0x10`) and is left alone

**Years and decades (policy Y1).** The policy applies to an unsigned, separator-free, decimal-free four-digit
integer from 1000 to 2099; everything else is a cardinal (`2100` is `two thousand one hundred`), except that a
number from 2100 to 2999 is a year on a **strong year cue** (below). The first
matching case wins:

- The previous token is a year cue or a month (or the period after a month **abbreviation**), a date context
  (below) applies, or the next token is an era: **Year**, not counted (`in 1066` is `in ten sixty six`; `1066 AD`
  is `ten sixty six AD`; `before 1900` is `before nineteen hundred`)
- The previous token is a quantity cue, or the next token is a unit, percent sign, currency code or symbol,
  magnitude word or quantity noun: **Cardinal** (`about 1500 people`, `1500 kg` read `one thousand five hundred
  ...`; `2024%` is `two thousand twenty four percent`)
- No cue, 1100 to 2099: **Year**, counted **ambiguous** (`1999` is `nineteen ninety nine`); this includes a number
  after an approximator (`about 1999` is `about nineteen ninety nine`, `Right around 1989,` is `Right around nineteen
  eighty nine,`), while a counted noun, unit, percent sign, currency or magnitude after it still makes a quantity
  (`about 1500 people`, `around 1989 people`, `about 1200 meters`)
- No cue, 1000 to 1099: **Cardinal**, counted ambiguous (`1066` is `one thousand sixty six`)

A **possessive** on such a number (`1989's biggest hit`) gets the same decision as the bare number, with the same
cues and nouns after the `'s` token (`1989's votes` is a cardinal), and the span covers the digits only; a decade
(`1990's`, `1500's`), a number with separators (`1,989's`, not read by this rule), a short number (`3's`,
`747's`) and a number above the year range keep their reading.

A **strong year cue above the range**: an unsigned, separator-free, decimal-free four-digit integer from 2100 to 2999
is read in year style (`NumberVerbalizer.AppendYearStyle`, the same pairs as the years: `in 2134` is `in twenty one
thirty four`, `by 2500` is `by twenty five hundred`, `until 2200` `twenty two hundred`, `2134 AD`) only when the
previous token is a year cue word (`in since until till by during circa before after year`, any letter case) with no
quantity after the number (a percent sign, unit, currency, magnitude word or counted noun: `in 2500 words` is a
count) or the next token is an era. It is never counted ambiguous. It is a policy extension of the years 1000 to
2099, for a future date a listener expects as a year; with no cue (`2134 apples`, `2134`), after an approximator or a
quantity cue (`around 2134`, `over 2134`), above 2999, with separators (`2,134`) or a sign, the number stays a
cardinal, and a date context, a range (`2134-2140`) and a decade (`2100s`) above 2099 are unchanged.

Year words: `1905` `nineteen oh five`; `1900` `nineteen hundred`; `2010` `twenty ten`; `2099` `twenty ninety nine`.
The years 1000 and 2000 to 2009 read as their cardinals either way (`two thousand five`), so they are **never
counted ambiguous**: the flag is set only where the year and cardinal readings differ. `500 BC` is `five hundred
B C`, because the initialism rule spells `BC` (only `AD` stays).

A **date context** supplies the year cue when the previous token is a month (`May 2024`), a day that follows
a month (`Dec 25 2024`) or the comma after such a day (`January 5, 2024`); the year is then a `DateTime` span.
The look-behind covers at most three tokens and **never crosses a retained sentence boundary**: a boundary
before token *k* is retained when token *k* starts a sentence and token *k-1* is not the period of a month
abbreviation (the only break the abbreviation lexicon suppresses). Every link of the chain month, day, comma,
year is checked. After a full month name or `May` the period is a sentence end whether or not the tokenizer
flagged a break. Accepted residual: a month abbreviation plus a number is a date even at a sentence end
(`He left in Dec. 25 people stayed.` reads `December twenty fifth people stayed`, as the lexicon decides).

Decades: `1990s` `nineteen nineties`; `90s` `nineties`; `1900s` `nineteen hundreds`; `2000s` `two thousands`;
`2010s` `twenty tens`; `1990's` and `90's` the same; `'90s`, `’90s` and `‘90s` (an apostrophe token directly
before the decade token, S4, and no letter or digit before the apostrophe) `nineties`. Only a two-digit number
with a non-zero tens digit and a final zero, or a four-digit number from 1000 to 2099 ending in zero, followed
by `s` or `'s`, is a decade; `5s`, `10000s`, `1995s`, `2100s`, `00s` and `rock'90s` stay identity.

**Currency** (symbols `$ € £ ¥`, codes `USD EUR GBP JPY`).

- `$5`, `$1`, `$0`: `five dollars`, `one dollar`, `zero dollars`; singular only for exactly 1 (`$1`, `$1.00`)
- `$5.50`, `$1.01`, `$.99`, `$5.00`, `$0.00`: `five dollars and fifty cents`, `one dollar and one cent`,
  `ninety nine cents`, `five dollars`, `zero dollars`; minor units only for a symbol-prefixed amount with
  **exactly two** fraction digits, no magnitude, and a currency that has them
- `$5.5`, `$5.123`: `five point five dollars`, `five point one two three dollars`; other fraction lengths are a
  decimal and the plural unit
- `$1,234.50`: `one thousand two hundred thirty four dollars and fifty cents`
- `€5.50`, `£3`, `£0.50`, `£1.01`, `¥500`, `¥5.25`: `five euros and fifty cents`, `three pounds`, `fifty pence`,
  `one pound and one penny`, `five hundred yen`, `five point two five yen`; `¥` never takes minor units
- `-$5`, `$-5`, `−$5`, `-$0.99`: `minus five dollars`, `minus ninety nine cents`
- `$5 million`, `$2.5 billion`: `$5` is `five` and `million` is `million dollars`; per token, a lowercase
  magnitude word after a symbol amount carries the unit; no minor units
- `$5M`, `$5.5M`, `$10k`, `$3B` (letter `K k M m B b` glued, after a symbol only): `five million dollars`, `five
  point five million dollars`, `ten thousand dollars`, `three billion dollars`; bare `10k` and `1.5M` stay
  identity
- `5$`, `5€`, `5 €`: `five dollars`, `five euros`, `five` and `euros`
- `5 USD`, `1 USD`, `5.50 EUR`, `5 million USD`, `500 JPY`, `5USD`: `five` and `dollars`; `one` and `dollar`;
  `five point five zero` and `euros`; `five` and (`million`) and `dollars`; `five hundred` and `yen`; `five
  dollars`. A **suffix** code or symbol is a per-token follow-up of a plain number: the amount is a plain
  decimal and **never produces minor units**
- `US$5`, `USD 5`, `$ 5` (reads `$ five`), `$1,23` (**fallback**): identity

**Percent and units.**

- `%` after a number token, adjacent or after one space: the number is read as usual and `%` is `percent`
  (`50%`, `50 %`, `3.5%` is `three point five percent`, `-5%` is `minus five percent`). A `%` with no number
  before it, or after two spaces, stays identity
- A unit after a plain number, glued (`5kg`, one span `five kilograms`, `72°F`, `10km/h`) or joined (`5 kg`:
  the number, then the unit as its own span): `5 kg` is `five` and `kilograms`; `1 kg` is `one` and
  `kilogram`; `1.5 kg` is `one point five` and `kilograms`; `60 mph` is `sixty` and `miles per hour`;
  `-5°C` is `minus five degrees Celsius`; `6 ft.` is `six` and `feet`
- The unit table is case-sensitive: `5 Kg` and `5 MHZ` are identity
- **Attributive unit (the singular modifier).** A number and a unit that modify the noun after them take the singular
  unit whatever the number: `a 5 km walk` is `five` and `kilometer`, `the 100 m race` is `one hundred` and `meter`,
  `a 10m drop` is one span `ten meter`, `a 2.5 kg bag` is `two point five` and `kilogram`, `a 72 °F day` is
  `seventy two` and `degree Fahrenheit`, `a 5 min. read` is `five` and `minute`. The rule is general (every unit of the
  table, the temperature units, the glued forms, the inch and the meter, a decimal number), decided by `IsAttributive`
  in one place from the tokens alone, because normalization has no tagger and gives one spoken text whatever annotation
  families are selected; a tag could not decide it anyway (`walk` in `a 5 km walk` and `took` in
  `the 10 km took an hour` are both tagged as a verb after a noun). The frame holds when all of these hold:
  - the number is a plain unsigned number (not a currency amount, not a hash number) that does not start its sentence;
  - a **determiner or a possessive** stands directly before it, one space away: `a`, `an`, `the`, `this`, `that`,
    `another`, `my`, `your`, `his`, `her`, `its`, `our`, `their`, `whose` or a possessive `'s` (`Tom's 10 km run`), with
    at most one modifier of a closed list between (`first` to `tenth`, `next`, `last`, `final`, `new`, `same`, `other`,
    `whole`, `entire`, `full`, `extra`, `additional`: `the first 100 m race`); `every` and `each` are not determiners of
    the frame, because `every 10 min` and `each 5 km` are the distributive plural far more often than a modifier; a `'s`
    after `it`, `he`, `she`, `that`, `there`, `here`, `what`, `who`, `where`, `when`, `why`, `how`, `let` or `one` is
    the contracted `is`, not a possessive (`It's 5 km uphill`);
  - a word that can head a noun follows the unit, one space away (past the abbreviation period of the unit when that is
    a token of its own): it starts with a letter, is more than one letter, does not start a retained sentence and is not
    in the **closed word lists** below. A plural noun, an `-ed` form and an `-ing` form are nouns or modifiers
    (`the 5 kg bags` is `five kilogram bags`, `a 3 m raised platform`);
  - after a dimension adjective (`tall`, `wide`, `long`, `high`, `deep`, `thick`) the next word must satisfy the same
    test (`a 10 m long pole`, `a 6 ft tall man`); `10 m tall`, `a 10 m tall.` and `a 10 m long and 4 m wide room` keep
    the plural.

  The **closed word lists are inherent to a rule without a tagger** and are tables to extend by one word where a miss is
  heard: the function words that follow a measure standing alone (prepositions, conjunctions, determiners, pronouns,
  wh-words and adverbs of time, place and degree: `of`, `in`, `per`, `and`, `that`, `yesterday`, `away`, `ago`...), the
  auxiliary, modal and copula verbs in every form, the clitic forms of them (`isn't`, `it'll`, `we've`), and the finite
  verbs that take a measure as their subject (`took`, `ran`, `went`, `cost`, `rose`...; `takes`, `costs`, `weighs`,
  `lasts`...). A verb that is not listed (`the 5 km glimmered`) reads the unit singular: the cost of a miss is one wrong
  grammatical number, never a dropped word. A measure that stands alone stays plural: `300 m of rope`,
  `ran 10 km yesterday`, `10 km away`, `it dropped 10 m.`, `about 5 kg`, `the 10 km took an hour`, `10 m tall`,
  `two 5 kg bags`, `a challenging 10 km walk` (a modifier outside the closed list is not a frame), and `1 kg` is
  singular as before.
- **Strict units in the frame.** Of the strict units only the **meter** is also read in the frame: a spaced `m` after a
  determiner-led number and before a noun is `meter` (`the 100 m race`, `a 3 m pole`, `the 400 m hurdles`), a flag on
  the meter is the single strict-table exception, a fixed rule of the frame. `g`, `s`, `l`, `L`, `V`, `J` and `in`
  keep their rules, because a letter or the preposition is a plausible reading there (`the 2 L train`, `a 4 in nail`,
  `the 4 in the box`, `a 5 g sample`); a strict unit that is read for its own reasons (`a 4 in. thick board`,
  `a 10 m long pole`) is singular by the same rule. `the 100 m is a sprint` and `the 100 m in ten seconds` still leave
  the meter unread.
- **Hyphenated number and unit.** A plain number, a hyphen and **exactly** a written unit of the table (without its
  period) or the meter (`10-km`, `5-kg`, `3-ft`, `5-mi`, `5-m`, `2.5-kg`, `90-min`, `10-km/h`, `1,500-m`) are two spans:
  the number (a cardinal, also for a four-digit number, because it is a quantity) and the unit over the hyphen and the
  letters, read as the **singular** unit (`ten` and `kilometer`); a hyphenated modifier is attributive by construction,
  so no determiner is needed. A unit inside a longer compound (`5-km-long`), a word that is not a unit (`10-minutes`),
  `3-D`, `9-a-side` and the letters `g`, `s`, `l`, `L`, `V`, `J` and `in` after a hyphen keep the compound reading (they
  are too often not a unit).
- The strict units are written like the preposition `in` or like a letter, so they are read only where nothing else can
  stand: with their abbreviation period (`in.`, `m.`), at the end of the text, before a bracket (opening or closing) or
  a sentence or clause mark, before a dimension or rate word (`tall`, `wide`, `long`, `high`, `deep`, `thick`, `across`,
  `away`, `apart`, `per`), before `in diameter`, or before a dimension sign and another number (`5 m x 5 m`), never
  across a line break. The meter alone also goes on with a closed list of the prepositions and adverbs of a distance or
  direction (`from`, `to`, `of`, `above`, `below`, `beyond`, `behind`, `ahead`, `before`, `past`, `off`, `up`, `down`,
  `out`, `under`, `over`, `north`, `south`, `east`, `west`, `upstream`, `downstream`, `inland`, `offshore`) and with
  `by` and a number (`2 m by 3 m`), because the letter `m` has no plausible object there; the list is held per written
  form, so another letter could get its own list. The preposition always has its object after it and a letter goes on
  with its words: `10 cm (4 in) tall` is `four inches`, `300 m (~1000 ft)` is
  `three hundred meters (approximately one thousand feet)`, `5 m x 5 m x 5 m.` is `meters` three times, `1 in wide` is
  `one inch`, `10in tall` is `ten inches`, `300 m from the station` and `5 m of rope` are `meters`; `4 in 10 cases`,
  `4 in the morning`, `2 in a row`, `3 in total`, `5 g of it`, `5 m is` and `5 s and` keep the word or the letter.
  `IsGluedMeasure(token)` (internal) tells the text normalizer whether a token is one number with a glued unit that
  these rules read as a unit (`10m`, `5kg`, `3ft`: the token on its own is read with a `Unit` span; `5K`, `5s` and a
  plain number are not), so that a dimension sign after such a token is `by` (`10m x 10m x 10m`; see *TextNormalizer
  Design*, rule 1e) while the unit tables stay the single source. Glued, only the inch and the meter are read (`5s` is
  the plural of five, `5g` is as often `5G`, and a glued `l`, `L`, `V` or `J` is a number and a spelled letter). The
  meter follows the rule of the general case for a glued unit, which is a deliberate spelling: `10m` is `ten meters`
  where nothing modifies a noun (`10m.`, `2.5m`, `1,000m`, `-5m`, `1m` is `one meter`), and `ten meter` in the
  attributive frame (`a 10m drop`), counted as ambiguous because `10m` for ten minutes and `10m` for ten million are
  possible (the first is not supported, `10min` is); the exception is a counted noun of the quantity list after it
  (`10m people`, `3m users`, `2.5m dollars`), where the letter is the magnitude and `10m` is `ten million`, unambiguous
  (a capital `3M users` too; a capital with no such noun is a number and a spelled letter, and `1.5M` bare stays as
  written). A currency symbol before the number is read by the currency rule (`$10m` is `ten million dollars`). The
  closed noun list is the existing list of counted nouns of the year rule. The separate form keeps its stricter rule
  (`10 m drop` with no determiner before the number stays `ten m`; after one, `a 10 m drop`, the attributive frame reads
  `ten meter`), because a spaced `m` can be an initial (`Section 5 M.`). `pt` is not added: after a number it is a pint
  or a typographic point, and the text does not say which
- The optional abbreviation period of the period-bearing units uses the suffix period rules of `TextNormalizer`:
  `He is 6 ft. tall.` consumes the period, `He is 6 ft.` and `He is 6 ft. Then he left.` keep it (and force a
  break before the capitalized word), `5ft. tall` is `five feet tall`, and `5 Ft. Worth` is `five feet. Worth`
  (the suffix rules force a break before any capitalized word, even a name)

**Times.**

- `5:30`, `12:30`, `23:59`: `five thirty`, `twelve thirty`, `twenty three fifty nine`
- `5:05`, `5:00`, `12:00`: `five oh five`, `five o'clock`, `twelve o'clock`
- `17:45`, `17:00`: `seventeen forty five`, `seventeen hundred`
- `07:05`, `07:00`, `0:30`, `00:00`: `oh seven oh five`, `oh seven hundred`, `zero thirty`, `zero hundred`
- `5:30pm`, `5pm`, `12:00am` (glued, hour 1 to 12): two spans inside the token (S5): `five thirty` and `P M`;
  `five` and `P M`; `twelve` and `A M`
- `5 pm`, `5:30 pm`, `5 am` (a lowercase `am` or `pm` token joined to an hour or `h:mm`): the time words and
  `P M` or `A M` as separate spans; `5:30 p.m.`, `5 PM`, `5 a.m.`: the number per token and the initialism rule

Valid only for an hour 0 to 23 and minutes `00` to `59` written with two digits; a meridiem needs hour 1 to
12 (`13:30pm`, `0pm`, `13pm` stay identity). `25:99`, `3:2`, `5:60`, `5:30:15` and `1:1:1` stay identity (not a
fallback). A meridiem drops the `o'clock`/`hundred` of minute `00`.

**Dates.** A numeric date has the shape digits, one separator, digits, the same separator, digits; the year is
four digits (or two digits for a slash date), the month and day one or two digits.

**Date order.** The order of the day and the month of a numeric date whose first part is not a four-digit year is the
`DateFieldOrder` the caller passes (`MonthFirst`, the default, or `DayFirst`); a four-digit first part is always year,
month, day. The order decides a date only where both parts are at most 12; a date with a part above 12 is read in its
only valid order whatever the order is. A date read day first is spoken in the day-first form of the written dates
(`the seventh of December twenty twenty six`), a date read month first in the month-first form
(`July twelfth twenty twenty six`), and a date valid in one order only (`25/12/2026`, `12/25/2026`) and a year-first
date are spoken month first under both orders, so they never change with the culture. The order is an argument of
`TryRecognize` (the recognizer never reads the ambient culture, so it stays stateless and deterministic); the
four-argument overload is `MonthFirst`. `DateFieldOrderOf(culture)` derives it from the culture's
`DateTimeFormat.ShortDatePattern`: the pattern is scanned once, skipping quoted literals (`'...'`, `"..."`) and
backslash-escaped characters, and the order is `DayFirst` only when a `d` occurs before the first `M` (case-sensitive:
`m` is minutes); anything else, including a pattern without a `d` or an `M`, is `MonthFirst`. The position of the year
is not considered, so a year-first pattern is decided by its day and month: `yyyy/MM/dd` (ja-JP, sv-SE) is month first,
`yyyy-dd-MM` would be day first. Nothing but the date order of a slash, hyphen or two-digit-year date depends on the
culture (a number, decimal, currency amount, fraction such as `3/4` and time are unchanged, and a dotted date such as
`07.12.2026` is day first under every culture, see *Dotted dates*).

- `12/25/2024`, `25/12/2024`, `2024-12-25`, `12-25-2024`, `6/15/1999`: `December twenty fifth twenty twenty
  four`, ..., `June fifteenth nineteen ninety nine`; no count (a month or day above 12 decides the order, under
  either `DateFieldOrder`)
- `3/4/2024`, `1/2/24`, `03-04-2024`, `7/4/2076`, month first: `March fourth twenty twenty four`, `January second
  twenty four`, `July fourth twenty seventy six`; day first: `the third of April twenty twenty four`, `the first of
  February twenty four`, `the third of April twenty twenty four`, `the seventh of April twenty seventy six`;
  **ambiguous +1** under both orders (both parts at most 12 and different; the choice is a guess)
- `12/12/2024`, `1/1/2000`: `December twelfth twenty twenty four`, `January first two thousand` (month first; `the
  twelfth of December ...` and `the first of January ...` day first); no count (same parts)
- `2/30/2024`, `2024-02-30`: `February thirtieth twenty twenty four`; day at most 31, no calendar check
- `1/1/05`: `January first oh five`
- `13/13/2024`, `0/5/2024`, `2/32/2024`, `1/1/00`, `5/5/5`: identity, not a date
- `2024-13-01`: not a date; the hyphen-group rule applies (it is read as
  the groups `two zero two four`, `one three` and `zero one` with the word `dash` between them)

*Dotted dates.* Exactly three period-separated numeric parts (a one or two digit day, a one or two digit month and a
four-digit year) with a valid day (1 to 31) and month (1 to 12) are a date (`TryDotted` calls `TryDate` with the dotted
flag, so the validity is the slash date's, with no per-month day check): `07.12.2026`, `7.1.2026`, `31.12.1999`,
`12.25.2026`. The year range is the **same as the slash date's**, by decision of the owner: four digits that do not
start with zero, 1000 to 9999, so `07.12.0999` and a five-digit last part are not dates. The order is **day first by
default and independent of the culture** (the dotted flag replaces the order of the culture in the branch where both
parts are at most 12): `07.12.2026` is `the seventh of December twenty twenty six`, one span over the token, kind
`DateTime`, **ambiguous +1** when both parts are at most 12 and different (a default was chosen, as for a slash date).
When day first is impossible and month first is valid (`12.25.2026`) the date is read month first, and a date valid day
first only (`25.12.2026`, `31.12.1999`) is read day first; both are spoken in the month-first form, as the slash dates
of one valid order are (`December twenty fifth twenty twenty six`), and not counted. There is no culture option: a scan
of the platform's specific cultures found none that writes a dotted date month first with the year last (the
month-before-day dotted patterns are year first), so an override would be dead code; the sentence that the culture does
not change a dotted date stays true in the sense that it is day first under every culture. A two-digit year is never
read as a dotted date (`07.12.26` reads as the number it did: a version or a score has the same shape and a two-digit
year cannot be told from a day), nor is a year-first form (`2026.12.07`, the calendar version `2024.1.15`: a dotted date
is day, month, then the year last), and neither is a form with a sign, a currency sign, a suffix (`07.12.2026th`) or a
fourth group (`192.168.1.1`, `07.12.2026.5`), a month of zero (`10.0.2026`), a day or month out of range or a decimal
(`3.14`, `14.30`); a form with a version marker (`v2.0.2026`) is the marked version, and a pre-release tag makes the
shape a version (see the dotted numbers below). The dotted number that is not a date is read with the word dot since
batch 122. The final period of a sentence is a token of its own and is kept. **Known limit:** a version number or a
build number whose last part has four digits and whose first two parts are a valid day and month (`2.1.1234`) has the
shape of a date and is read as one (`the second of January twelve thirty four`); the year range is the slash date's on
purpose and is pinned by a test that compares it with the slash form (narrowing it to 1000 to 2099 would keep more
versions as numbers, at the price of a year outside it, and is one constant to change).

Dates with a month name: month names are matched in Title Case only. A day token is one or two digits from 1 to
31, without a leading zero, optionally with an ordinal suffix, directly after a month (or the period after a
month abbreviation, with no retained sentence boundary between them) or directly before a month.

- `January 5, 2024`, `December 25`, `in May 2024`, `May 5`, `Dec 25 2024`: `5` is `fifth`,
  `2024` is `twenty twenty four`; the month name, comma and suffix words stay untouched; no count (a date
  context supplies the year cue)
- **Day first** (a day before a month name): `15 March 2027`, `15th March 2027`, `1st March`, `15 March`, `15 Mar 2027`,
  `Sat. 5 Jan. 2024`: the day span is `the fifteenth of`, `the first of`, `the fifth of` (kind `DateTime`); the month
  and the year are read as before (`March`, `twenty twenty seven`), so `15 March 2027` is
  `the fifteenth of March twenty twenty seven`. **No comma is inserted** (a span must be one token with no whitespace
  edges and the verbalizer never adds punctuation); a comma written in the source stays source text (`15 March, 2027` is
  `the fifteenth of March, twenty twenty seven`, the year after the comma being a plain number with the default year
  reading counted). A written `the` before the day is not repeated (`the 15 March` is `the` and `fifteenth of`, any
  letter case). The rule applies to a day directly before a Title Case month token when (a) the day is not itself the
  day of a month-first date (a day directly after a month with no retained break, as in `Jan 5 Feb 3`, keeps the
  month-first reading) and (b) the month token does not start a retained sentence (a month at a sentence start, as in
  `5. May I go?` or hand-built tokens, is a new sentence; the day keeps the plain ordinal reading). Ambiguity judgment:
  the same Title Case rule as month-first (`may`, `march`, `MAR` are not months, so `15 may 2027` stays `fifteen`);
  `May` and `March` in Title Case directly after a day number are months (the verbs would be lowercase), a residual
  shared with `May 5 people`. A month abbreviation after a day number (`15 Mar`) is expanded by the abbreviation lexicon
  (a `prev-number` row per month, for the form without a period), so it is spoken `March`; a bare `Mar` elsewhere is
  left as written. `5th of January` stays a plain ordinal.
- `May 45`, `May 5 people`, `may 5`: `45` is a cardinal (above 31); `5` still a day; lowercase `may` is not a
  month
- `May. 5 people`, `January. 5 people`: `5` is `five`; the period after `May` or a full month name ends the
  sentence, so there is no date context
- `January. 1999 people`: `1999` is a cardinal (the noun decides); `May. 5, 2024`: `5` is `five` and `2024` a
  year by the default (one ambiguous reading)
- `Month: May`, blank line, `5 people`; `Dec 25`, blank line, `2024 people`: `5` is `five`; `25` is `twenty
  fifth` and `2024` is `two thousand twenty four`; a retained break stops the date
- `Jan. 5`, `Sept. 1999 people`, `Dec. 25, 2024`: `fifth`, `nineteen ninety nine`, `twenty fifth` and `twenty
  twenty four`; an abbreviation period keeps the date

**Digit groups, ranges, phone numbers, fractions.**

- `5-10`, `100-200`, `5-3`: `five to ten`, `one hundred to two hundred`, `five to three`; two hyphen groups, no
  leading zero, each at most 9 digits, not a 3-and-4-digit pair (a local phone number), and **plausible** as a
  range (see the rule below)
- `1990-2000`: `nineteen ninety to two thousand`; both groups four-digit years 1000 to 2099 and the first below
  the second read as years, otherwise as cardinals
- **Range plausibility.** A hyphen between two groups is the word `to` only when the left group has at most four
  digits and one of these holds: the right number is larger than the left (`5-10`, `12-3456`, `1990-1995`,
  `1999-2001`, `1914-1918`); both groups have at most three digits (a score or countdown, so `4-2`, `3-2`, `5-3`,
  `100-50` and `10-10` keep `to`); or the pair is a **year span in shorthand**, a four-digit year from 1100 to 2099
  and a two-digit right group without a leading zero above the last two digits of the year, read as the year and
  then the two digits as a cardinal (`1995-97` is `nineteen ninety five to ninety seven`, `2020-21` is `twenty
  twenty to twenty one`, `1914-18` is `nineteen fourteen to eighteen`). Every other pair is declined and read by
  the identifier rule below: `10029-116` (a left group of five or more digits), `5495-22`, `2024-2020` (a
  reversed or equal pair of four-digit numbers), `1999-00` and `10000-20000` read `one zero zero two nine dash one
  one six`, `five four nine five dash two two`, `two zero two four dash two zero two zero`, `one nine nine nine
  dash zero zero` and `one zero zero zero zero dash two zero zero zero zero`, because a part number must not be
  heard as a range
- `5–10` (en dash between two adjacent number tokens): `five to ten`; per token, the dash is `to` and each
  number follows its own policy (`1990–2000` counts one ambiguous reading); both neighbors must themselves be
  read as numbers (`1,234–5,678`, `5:30–6:30`, `5–10kg` read; `1–2D`, `1,23–5`, `5–25:99`, `5–10x` keep the dash
  and every token is read on its own); `5 – 10` and a dash between letters are identity
- **Telephone numbers** are their own class and are read before any other digit-group shape, digit by digit (`zero`
  for 0, as every digit sequence of the unit), **one span per group** with the separators between the spans left as
  written, so a later stage pauses where a speaker pauses: at a hyphen between two spans and at a bracket. A number
  is one of these layouts, over one token or several (a bracket and the groups of an international number are
  tokens of their own), and ends at the end of a token (or before closing brackets that end one), starts a word (a
  space, an opening bracket or quote or the start of the text before it) and is not extended by a number after it
  (`567-8901 5 times` is the local number and `5`):
  - the **local number** `567-8901` (3 and 4 digits, a hyphen; a period would be a decimal);
  - **ten digits as 3, 3 and 4** with all hyphens or all periods (`234-567-8901`, `234.567.8901`) and an optional
    country prefix `1` before them, joined by the same separator or a space (`1-234-567-8901`, `1 800-555-0147`);
  - the same with the **area code in brackets** (`(234) 567-8901`, `(234)-567-8901`, `(234)567-8901`,
    `1-(234)-567-8901`, `1 (234) 567-8901`, `(234) 567 8901`): the bracket joins the exchange by a space, a hyphen or
    nothing, and the exchange joins the line by a hyphen, a space or a period; a bracketed area code needs no hyphen
    to be a telephone number (`(555) 014-7000` stays one, with the exchange `014`);
  - an **international number**: a plus sign, a country code of 1 to 3 digits without a leading zero, then at least
    two groups of digits separated by spaces, hyphens or periods (an area code may be in brackets), 8 to 15 digits in
    all (the limit of E.164): `+44 20 7946 0958`, `+33 1 23 45 67 89`, `+49 30 123456`; the plus sign is spoken
    `plus` in the span of the country code (`plus four four`); `+1` is the North American plan, so it needs its ten
    digits as 3, 3 and 4 (`+1 234 567 8901`, `+1-234-567-8901`, `+1 (234) 567-8901`) and a number after them is not
    another group.

  Groups joined by a period are one span (a bare period between two spans would be read as the end of a sentence),
  so a dotted number has no pause inside it, and neither has a group separated only by a space: the pause comes from
  a hyphen between two spans or from a bracket. Everything else that looks like digit groups is not a telephone
  number and is read by its own shape: `1990-1995` (years), `2024-01-15` (a date), `10-20` and `3-2` (a range or a
  score), a 3-3-5 or 3-2-4 grouping (`123-45-6789`) and other hyphen groups (the identifier reading below), groups
  separated by spaces only (`234 567 8901` are three cardinals), `+5 10 15 20` (fewer than 8 digits), `+1 234 567 890`
  (nine digits after `+1`), versions and addresses with periods (`1.234.5678`, `192.168.0.1`)
- Other hyphen groups (`049-2`, `035-04`, `123-45-6789`, `01-02`, `2024-13-01`): an identifier, digits one by one, **one
  span per group and the word `dash` in a span of its own over each hyphen between two groups** (`049-2` is
  `zero four nine dash two`, `123-45-6789` is `one two three dash four five dash six seven eight nine`), so the hyphen
  is neither lost nor turned into a pause; the same rule as the later groups of `SCP-049-2` (see
  *AlphanumericTokenRecognizer Design*), where the hyphen between the letters and the digits is not spoken. Any other
  hyphen shape of two or more groups is read this way, not a fallback (over 64 digits in total is); a form that has
  another separator, a sign or a suffix (`10-20kg`, `1,000-2,000`, `1.5-2.5`, `10:30-11:30`, `-5-3`) is not read and
  keeps its hyphen. A match with more than two spans is the only one that carries an array. **A hash glued before the
  groups is an identifier label** (`#217-6`, `#1-3`, `#555-1234`, `#12-34-56`): the span over the `#` is the word
  `number` (kind `Symbol`, the word of `#5`), then the groups are read as an identifier, one span per group with `dash`
  over each hyphen (`#217-6` is `number two one seven dash six`); a hash label is never a range, a score, a date or a
  phone number (`#1-3` is `number one dash three`, where `1-3` is `one to three`); a hash before a letter suffix, a
  hashtag (`#2024-goals`), a doubled hash and an en dash (`#217–6`) are not read here and keep their reading
- `3.2.1`, `192.168.0.1`, `1.02.3`, `1.10.2`: `three dot two dot one`;
  `one nine two dot one six eight dot zero dot one`; `one dot zero two dot three`; `one dot ten dot two`; three or more
  period groups are joined by the word **dot** (a decimal, exactly two groups, keeps `point`). **Exactly four groups of
  one to three digits, each 0 to 255, are an address and every group is read digit by digit**; every other dotted number
  is a version: a group of one to three digits without a leading zero (or exactly `0`) is a cardinal, **any other group
  digit by digit**; at most 64 digits; over 8 groups is a fallback. A four-group form whose parts are all at most 255 is
  an address by shape, so a four-part version (`1.10.2.3`) is read digit by digit unless the word directly before it
  (one space or none away, any case) is one of `version`, `release`, `build`, `revision`, `ver` and `rev`
  (`build 1.10.2.3` is `one dot ten dot two dot three`): a known limit. A **version marker** `v` or `V` glued to a
  number of two or more period groups (`v1.2.3`, `V2.0`) is the word `version` in a span over the marker, then the
  number as a version (`version one dot two dot three`; two groups are a version with an explicit marker, so `v2.0` is
  `version two dot zero`, where `2.0` alone is a decimal); `v2` without a dot, a marker before another separator and a
  word that starts with `v` are not read. A **pre-release tag** after a hyphen is part of a dotted version of three or
  more groups (and of a marked one): `alpha`, `beta`, `rc`, `preview`, `dev`, `snapshot`, `nightly`, `final` and
  `stable` in any case, one span over the hyphen and the tag (the word, or `R C` as an `Initialism` span for `rc`), so
  nothing is left unspoken (`1.2.3-beta` is `one dot two dot three` and `beta`); the list is closed by nature of the
  construct, and a tag with a number or a further group (`1.2.3-rc1`, `1.2.3-alpha.2`) leaves the token as written. A
  tag makes a date-shaped form a version (`2.1.1234-beta`)
- `1/2`, `2/3`, `3/4`, `7/16`, `63/64`, `1/100`, `37/100`: `one half`, `two thirds`, `three quarters`, `seven
  sixteenths`, `sixty three sixty fourths`, `one hundredth`, `thirty seven hundredths`; numerator at least 1 and
  below the denominator, no leading zeros, denominator 2 to 10, 16, 32, 64 or 100; **ambiguous +1** when the
  numerator is at most 12 and the denominator at most 31 (`7/16` and `9/10` count; `3/32`, `15/16`, `63/64` do
  not)
- `24/7`, `9/11`, `5/5`, `0/5`, `01/2`, `10.0.0.1/24`: identity, not a fraction or a date
- `3 1/2`, `3 ½` (plain integer token, one space, fraction token): `three` and `and one half`; a mixed number,
  per token, **never ambiguous**
- `½ ⅓ ⅔ ¼ ¾ ⅛ ⅜ ⅝ ⅞`, `5½`: `one half`, `one third`, `two thirds`, `one quarter`, `three quarters`, `one eighth`,
  `three eighths`, `five eighths`, `seven eighths`; `five and one half`

**Left as written (identity, asserted by golden rows).** Roman numerals (the recognizer reads none; the normalizer reads
a numeral of 2 to 39 after a designator noun or `World War`, and a regnal number after a ruler's name, see
*TextNormalizer Design*, and leaves `Rocky II`); `mid-1990s` (a name before the number); `US$5` and `USD 5`; `h:mm:ss`
and ratios (`3:2`); non-ASCII digits and digits with combining marks, emoji or surrogate pairs next to them; `1e5`,
`0x1F`, `1_000`; bare `1.5M`; `5'10"`; decimal-comma locales; markup; a token that contains an invisible character (the
normalizer drops the invisible character and the number is not read). A number with a capital letter glued to it (`10K`,
`5G`, `3D`) is read as the number and the spelled letter, and `10k` as `ten K`; a plain integer joined to exactly one
capital letter by a hyphen (`033-D`, `12-C`, `3-D`) is read the same way, as the number and the spelled letter, the
hyphen being consumed with the letter (`3-D` gives `three D`, the same as `3D`), because the phonemizer would otherwise
rebuild the compound `three-D` from the spoken number and the left-over letter and give the letter a weak vowel (`033-A`
was heard as "zero three three-uh"); a lower case letter that is not a unit (`033-a`, `9-a-side` are ambiguous with the
article), a longer word (`033-Safe`) and a longer compound (`3-D-printed`, `3-D's`, `5-km-long`) keep the compound
reading. A plain number, a hyphen and exactly a unit of the table or the meter (`10-km`, `5-m`) is the number and the
singular unit (see *Percent and units*). The number of any other hyphenated compound is read and the rest left as
written (`12-year-old` gives `twelve-year-old`, `2.5-inch`; a four-digit integer in the year range is read like a year,
`1500-word` as `fifteen hundred`); names joined to a number by a hyphen (`F-16`, `COVID-19`) and identifiers such as
`Q3` and `A4` are read by rule 4b of the text normalizer, and URLs and e-mail addresses by its rule 1b. A glued capital
letter is not a complete number, so a range endpoint such as the `2D` of `1–2D` is still not read as one and the en dash
stays.

**Counts.** A match is counted at most once as **ambiguous** (a bare year or 1000 to 1099 cardinal that the cues did not
decide; a numeric date with both parts at most 12 and different, whichever order is used; a fraction that could be a
date) and, independently, as a **numeric fallback** when the token looked numeric but was left as written or read digit
by digit because of a limit or a non-en-US shape. A token that is not numeric at all produces neither.

**Key Methods**:

- **TryRecognize(text, tokens, index, [dateOrder,] out match)**: the overload without `dateOrder` is month first; a null
  text throws `ArgumentNullException`, an index outside `tokens` throws `ArgumentOutOfRangeException`, a token that is
  empty or outside the text throws `ArgumentException`. Otherwise it decides in constant work per token whether the
  token starts an expression: a telephone number (the token starts with a digit, `+` or `(`; see *Digit groups, ranges,
  phone numbers, fractions*) is read first, over as many tokens as it covers, then single-character tokens (currency
  symbol, apostrophe before a decade, en dash between two number tokens, vulgar fraction), then a token that does not
  start like a number returns false, a token over 128 characters is a fallback and is never scanned, and any other token
  is scanned once, classified by shape (see *Shape classification*) and routed to its reader. The caps are enforced
  before `NumberVerbalizer` builds the spoken value, so the verbalizer never throws for recognizer input. Postcondition:
  `TokensConsumed` is at least 1 and the spans satisfy the span shapes above
- **DateFieldOrderOf(culture)**: the date order of a culture's short date pattern as described under *Date order*; a
  null culture throws `ArgumentNullException`. Used by the `EnglishTextAnalyzer`, never by the recognizer itself
- **IsMonthToken(token)**: the month vocabulary shared with `AbbreviationResolver` (its `next-date` guard); the
  two lists are kept consistent by review

**Algorithmic bound, thread safety and culture.** Every scanner reads a token's characters a constant number of
times and never backtracks, groups, digits and neighbor tokens are bounded by the limits above and no regular
expression is used, so the work for a token is O(token length) and the whole pass stays linear. The class is
`static` and stateless with read-only tables, so concurrent calls give identical results. Only `char` arithmetic
and ordinal comparisons are used (case-insensitive word tests use ASCII folding), so the current culture never
changes a result.

**Error Handling**: invalid arguments throw as listed above and indicate a defect of the caller (the
normalizer validates its token list before the pass). Input text can never cause an exception: a hostile
token (very long, many separators, a digit run longer than the caps, supplementary-plane or lone surrogate
neighbors, combining marks) is either not numeric (identity) or a counted fallback. A numeric-looking token
that cannot be read is never partially consumed (A7).

**Dependencies**: `NumberVerbalizer` (every spoken value), and the *NormalizationAlignment* unit's
`NormalizationToken` and `NormalizationKind`. No OTS item and no lexicon file.

**Callers**: `TextNormalizer` (numeric rule), `AbbreviationResolver` (`IsMonthToken`), and the tests.
