# Normalization ideas

This catalog is the **specification step before the rewrite** of the English text normalizer
(`src/DemaConsulting.Speech.Text.En`). It is derived from the labeled corpus in
[examples.tsv](examples.tsv) and the owner's decisions in [CONVENTIONS.md](CONVENTIONS.md); the existing normalizer
code was deliberately not consulted. The `ideas` column of `examples.tsv` records, for every row, the ideas below that
produce its `ideal`.

> DRAFT (round 1): ideas, triggers, outputs and precedence only. Coverage, examples, exceptions, data lists, gaps,
> conflicts and open questions are added in the following rounds.

## How to read this catalog

The ideas follow the pipeline the examples imply. Each idea is small and general; the word lists and tables it needs
are named **data lists** (`L-nn`, see [Data lists](#data-lists)) so that special cases live in data, not in rules.

1. **Prepare** (I-01 to I-06): what is not spoken, and text that is left alone.
2. **Cues** (I-07 to I-12): the context checks that choose between two correct readings of the same text.
3. **Technical tokens** (I-13 to I-21): spans spoken literally, by shape.
4. **Structured values** (I-22 to I-38): spans that have a meaning (date, time, money, measure, range ...).
5. **Words** (I-39 to I-46): abbreviations, acronyms, symbols and places.
6. **Verbalizers** (I-47 to I-60): the shared ways of speaking numbers, letters and separators that every other idea
   calls.

Fields of an idea: **Statement** (one sentence), **Trigger** (text shape), **Cues** (context used), **Output**
(spoken form, with the decision `Qn` of CONVENTIONS.md where one applies), **Precedence** (neighbors it beats or loses
to).

General precedence, from the five principles: a more specific class beats a more general one (a phone number beats
"digits with dashes", a date beats "two numbers with a slash"); a technical token beats a word rule; a cue-chosen
reading beats the default reading; a curated list beats a fallback rule.

## 1. Prepare

### I-01 Invisible characters are whitespace

- **Statement**: Zero-width and other invisible characters (NBSP, ZWSP, soft hyphen, newline) are whitespace or
  removed and never spoken (Q29).
- **Trigger**: U+00A0, U+200B, U+00AD, U+FEFF, tabs and line breaks.
- **Output**: A single space where the character separated words, nothing where it sat inside a word.
- **Precedence**: Runs first; every other idea sees the cleaned text.

### I-02 Markup is dropped, its content is kept

- **Statement**: Markdown, HTML and table syntax is not spoken, only the text it wraps (Q33).
- **Trigger**: `**bold**`, `*em*`, backticks, `#` headings, `[text](url)`, `<b>`, `&amp;`, `| a | b |` rows.
- **Output**: The inner text; a link says its text and not its URL; entities are decoded; table cells are separated by
  commas.
- **Precedence**: Runs before the token ideas; text inside backticks is still spoken by I-14 (code).

### I-03 Silent marks

- **Statement**: Emoji and footnote or citation markers are not spoken, while a question mark in parentheses is
  (Q33).
- **Trigger**: Emoji; a bare number in parentheses or brackets after a clause (`(5)`, `[1]`); `(?)`.
- **Output**: Nothing; `(?)` is "question mark" in parentheses.
- **Precedence**: Loses to I-05 when the number begins a line (a list label).

### I-04 A restated number is spoken once

- **Statement**: A number written as words and again as figures in parentheses is spoken once, and both when the
  values differ (Q18).
- **Trigger**: `one (1) light`, `twenty-five (25) men`, `eight point five (8.50)`.
- **Output**: The words only when the values agree; both when they differ.
- **Precedence**: Beats I-47 for the parenthesized figure.

### I-05 List and heading markers

- **Statement**: A leading list label is spoken as a number or letter followed by a period; a bullet is silent.
- **Trigger**: `1.`, `(1)`, `(a)`, `II.`, `-`, `*`, a bullet at the start of a line.
- **Output**: "One." / "A." / "Two." for labels; nothing for bullets.
- **Precedence**: Beats I-30 (ordinal), I-36 (Roman) and I-03 at the line start.

### I-06 Plain text is left alone

- **Statement**: Words, ordinary punctuation and contractions are unchanged; typographic quotes are kept.
- **Trigger**: Any span no other idea claims.
- **Output**: The input.
- **Precedence**: Last; applies only when no other idea fires.

## 2. Cues

### I-07 Identifier or value

- **Statement**: A bare digit group is an identifier (pairs or digits) after an identifier cue and a value (cardinal)
  after a quantity cue (Q5, Q8, Q26).
- **Trigger**: A 3 or more digit number with no separator or sign.
- **Cues**: Identifier words (Flight, Room, Form, Model, RFC, Route, Section, Chapter, Item, Order, Account, `#`,
  `No.`) before it; a plural noun or unit after it means a value; a year cue means a year (I-08).
- **Output**: Value: cardinal (I-47). Identifier: grouped reading (I-49) or digits (I-48).
- **Precedence**: A year cue (I-08) wins over identifier for 4 digits; the identifier cue wins over a following noun.

### I-08 Year cue

- **Statement**: A 4-digit number is a year after a year cue and otherwise a quantity (Q26).
- **Trigger**: 4 digits 1000 to 2999 not followed by a unit or counted noun.
- **Cues**: `in`, `since`, `during`, `by`, `until`, `of`, a month name before it, `year`, `AD`, `BC`, `CE`.
- **Output**: Year reading (I-50); quantity: cardinal or hundreds (I-47, I-49).
- **Precedence**: Loses to a counted noun after it (`1500 rooms`), beats the plain cardinal.

### I-09 Attributive or predicate unit

- **Statement**: A unit before a noun is singular (`10 km walk`) and plural otherwise (Q21).
- **Trigger**: A number plus unit, currency or hyphenated compound.
- **Cues**: A noun follows the unit; a hyphen joins number and unit.
- **Output**: Singular unit name before a noun; plural otherwise; exactly one is singular.
- **Precedence**: Applies inside I-23, I-26 and I-28.

### I-10 Range or identifier hyphen

- **Statement**: Two numbers joined by a dash are a range after a plural noun and an identifier after a singular noun
  (Q12), read "through" for days, pages and months and "to" otherwise.
- **Trigger**: `n-n`, `n–n` between numbers, names of days or months.
- **Cues**: Preceding word plural or singular (`sections 3-4` versus `Section 3-4`), `pages`, `ages`, weekday
  names; the shape of the endpoints (an unreadable pair such as `1234-56` is still a range of years or numbers).
- **Output**: "through", "to" or "dash" between the endpoint readings.
- **Precedence**: Beats I-19 (dash groups) when the cue says range; loses to I-22 and I-23 for dates and times.

### I-11 Abbreviation position

- **Statement**: Position decides an ambiguous abbreviation: `Ms`, `St`, `Sr`, `Dr`, `Jr` (Q31).
- **Trigger**: A listed abbreviation with a period or capital.
- **Cues**: Before a capitalized word means a title (`St. Mary` Saint, `Dr. Smith` Doctor); after a name or at a
  clause end means a suffix or a street type (`Smith Sr.` Senior, `Main St.` Street, `Elm Dr.` Drive).
- **Output**: The expansion that position selects (L-06).
- **Precedence**: Applies inside I-39 and I-42.

### I-12 Numeric date order

- **Statement**: Dotted numeric dates are day first; slash dates follow the culture setting, month first for American
  (Q32).
- **Trigger**: Three numeric groups separated by `.` or `/`.
- **Cues**: A group above 12 fixes the day; an impossible value is not interpreted (Q13).
- **Output**: See I-22.
- **Precedence**: Beats I-16 (version) when the third group is a 4-digit year.

## 3. Technical tokens

### I-13 Web address and e-mail

- **Statement**: Web addresses, domain names and e-mail addresses are spoken piece by piece with "dot", "slash",
  "colon", "at" and "dash".
- **Trigger**: `scheme://`, `www.`, a dotted name ending in a TLD (`.com`, `.org`, `.gov`), `name@host`.
- **Output**: Scheme letters are spelled (`H T T P S`), words stay words, a known TLD or extension follows L-12,
  digits follow I-47, hyphen "dash", the `@` "at".
- **Precedence**: Beats I-14 (path), I-22 (date inside the URL) and I-37 (numbers inside).

### I-14 Path, code token, flag and command

- **Statement**: Code-like text is spoken literally: slash, dot, underscore, dash dash, `src` as "source", short
  extensions spelled and pronounceable ones as words (Q2).
- **Trigger**: `/`-separated paths, `~/`, `./`, `snake_case`, `--flag`, `file.ext`, `Foo.Bar`, shell commands,
  inline code.
- **Output**: Each separator by name (L-13); identifier words as words or letters per I-40; digits by I-47.
- **Precedence**: Beats I-41 (slash between words) and I-31 (dash between numbers) inside code.

### I-15 Hex and hash strings

- **Statement**: Long hexadecimal and hash strings are read character by character; `0x` is "hex" (Q19).
- **Trigger**: 6 or more hex characters mixing digits and letters, `0x..`, UUIDs, commit ids, digests.
- **Output**: Each digit as a digit, each letter as a spelled letter, groups separated by the same spaces.
- **Precedence**: Beats I-37 for the digit runs inside.

### I-16 Version

- **Statement**: A dotted numeric version is spoken with "point" and a leading `v` as "version" (Q7).
- **Trigger**: `v1.2.3`, `3.12.4`, `2.0`, `1.2.3-rc1`, after `Version`, `release`, `build`.
- **Cues**: Two or more dots; the words version, release, tag, build; `v` prefix; a 4-digit year as the last group is
  a date (I-12).
- **Output**: "version" + components joined by "point", each component a cardinal (`12` twelve, `04` zero four,
  `0` zero); a suffix word follows.
- **Precedence**: Loses to I-17 for four 0-255 groups, to I-22 for date shapes; beats I-52 (decimal) for 3+ groups.

### I-17 IP address and port

- **Statement**: IPv4 addresses are spoken with "dot", each octet at its shortest reading, and a port follows
  "colon" (Q7).
- **Trigger**: Four dotted groups of 0 to 255, optional `:port` or `/prefix`.
- **Output**: Octets of 1-2 digits and round hundreds as numbers, other 3-digit octets digit by digit.
- **Precedence**: Beats I-16 (version) for four groups; beats I-52 for the dots.

### I-18 Phone number

- **Statement**: A phone number is spoken digit by digit in groups with pauses; toll-free prefixes say "eight
  hundred"; `+` is "plus"; `ext.` is "extension" (Q23).
- **Trigger**: 7 or 10 digits in 3-4 or 3-3-4 groups, `(555)`, `+cc`, `1-800`, after `Call`, `Dial`, `tel`, `Fax`.
- **Output**: Groups separated by commas, digits by I-48; `800` as "eight hundred".
- **Precedence**: Beats I-19 and I-31 for the dashes; loses to I-22 when the groups are a date.

### I-19 Dashed digit groups

- **Statement**: Familiar patterns (SSN `123-45-6789`) are spoken in groups with pauses; an unfamiliar dashed digit
  group says "dash" between groups, and a dash between a letter and digits is silent (Q1).
- **Trigger**: Digit groups joined by `-`: SSN 3-2-4, ZIP+4, account `1234-5678`, `SCP-049-2`.
- **Output**: Groups by I-48 or I-49, joined by "dash" (or a pause for a familiar pattern).
- **Precedence**: Loses to I-18, I-22, I-31 (range cue), I-32; beats I-37.

### I-20 Letter-digit identifier

- **Statement**: A token of letters and digits is spoken as its parts: letters spelled or as a word, digit runs by
  the identifier reading (Q1, Q5, Q8).
- **Trigger**: `A4`, `B12`, `COVID-19`, `CVE-2026-1234`, `SCP-049`, `Room C4-26-05`, `5L`, `12B`.
- **Output**: Letter part per I-40 or I-54; digit runs by I-47 (a number), I-49 (identifier) or I-48.
- **Precedence**: Beats I-14 for plain identifiers; loses to I-29 (magnitude suffix) and I-28 (unit) when the letters
  are a unit or suffix.

### I-21 Chemical formula

- **Statement**: A chemical formula is spoken as spelled element letters with the digit counts as cardinals.
- **Trigger**: `H2O`, `CO2`, `NaHCO3`, subscript digits.
- **Output**: `H two O`, `C O two`.
- **Precedence**: Beats I-20.

## 4. Structured values

### I-22 Date

- **Statement**: A date is spoken as month name, ordinal day and year in the written order (Q4, Q32).
- **Trigger**: `Month d, yyyy`, `d Month yyyy`, `Mon. d`, `d/m/yyyy`, `d.m.yyyy`, `yyyy-mm-dd`, `the 3rd of May`,
  weekday abbreviations in a date.
- **Output**: Month names expanded; day an ordinal (`fifth`); written order kept ("the fifteenth of March" for
  day-first); year by I-50; no century added; impossible values are read as numbers with the separators (Q13).
- **Precedence**: Beats I-16, I-19, I-31, I-32 for the same shape.

### I-23 Clock time

- **Statement**: `h:mm` is "h mm" with "oh" for a single zero, `:00` is "o'clock" up to 12 and "hundred" from 13, with
  A M and P M spelled and no conversion (Q17).
- **Trigger**: `5:30`, `07:05`, `17:00`, `5 p.m.`, `2300`, `6:03 PM EST`, `18:03Z`, `00:00`, `4.30 P. M.`
- **Cues**: A time cue (`at`, `by`, `from`, am/pm, zone name) for a bare hour or 4 digits.
- **Output**: Hours and minutes as cardinals; "o'clock"; "hundred"; "midnight" for a standalone 00:00; zone and `Z`
  ("Zulu") per L-09.
- **Precedence**: Beats I-31 and I-32 for `h:mm`; an impossible value is not a time (Q13).

### I-24 Duration

- **Statement**: A duration with unit letters or `h:mm:ss` is spoken as counted units joined with commas and "and"
  (Q35).
- **Trigger**: `5h 30m 15s`, `1 hr. 15 min.`, `00:03:42` with a duration cue, `5h30`.
- **Output**: Each unit expanded and pluralized; "and" before the last.
- **Precedence**: Beats I-28 for adjacent unit pairs and I-23 for `h:mm:ss`.

### I-25 Year, decade, century and abbreviated year

- **Statement**: A year is spoken the American way and decades and centuries as their plural or ordinal; an
  abbreviated year is read as written with no century added (Q11, Q20, Q26).
- **Trigger**: 4 digits with a year cue; `1990s`, `'90s`, `30s`; `20th century`; `'05`; `1995-97`.
- **Cues**: I-08.
- **Output**: I-50; decades "nineteen nineties"; `'05` "oh five".
- **Precedence**: Beats I-47 when the cue is present; loses to I-22 inside a date.

### I-26 Currency

- **Statement**: Currency is spoken amount first then the currency name, with "and ... cents" for dollars (Q25).
- **Trigger**: `$5.50`, `€5`, `£4`, `5 USD`, `$10k`, `$5–$10`, `7s. 6d.`
- **Output**: Dollars: "five dollars and fifty cents"; pounds and euros: "five pounds fifty"; a code is its
  currency name; a range says the unit once at the end (Q34); a magnitude suffix is expanded (I-29).
- **Precedence**: Beats I-28 and I-37; I-29 is nested inside.

### I-27 Percent and per mille

- **Statement**: `%` is "percent", `‰` is "per mille" and `bps` is "basis points".
- **Trigger**: A number followed by `%`, `percent`, `per cent`, `‰`, `bps`.
- **Output**: Number per I-37 then the word.
- **Precedence**: Beats I-43 for the symbol.

### I-28 Measure

- **Statement**: A number followed by a unit is spoken with the unit's name, singular or plural by I-09 (Q21).
- **Trigger**: Number and a symbol or abbreviation of L-04 (`km`, `ft.`, `kg`, `mph`, `°C`, `5'10"`, `m²`, `µg/m³`,
  `KB`, `GiB`, `kt`).
- **Output**: Number per I-37, unit name per L-04 (compound units "per", "squared", "cubic"); a temperature says
  "degrees"; feet and inches "five foot ten".
- **Precedence**: Beats I-20 and I-29 when the letters are a listed unit; loses to I-26 with a currency sign.

### I-29 Magnitude suffix

- **Statement**: A letter suffix `K`, `M`, `B` after a number multiplies it; K is thousand at the shortest reading;
  `401k` is a name (Q28).
- **Trigger**: `10K`, `1.5k`, `2.7M`, `25m`, `$3k`, `128K tokens`, `4K display`.
- **Output**: `10K` "ten thousand"; `1.5k` "fifteen hundred"; `1.25k` "twelve hundred fifty"; M and B with
  "point".
- **Precedence**: Loses to I-28 when the letters are a unit (`25m` meters before a measure noun, million before a
  counted noun); beats I-20.

### I-30 Fraction

- **Statement**: A fraction is spoken by name when the denominator is common, else with "over"; a mixed number joins
  with "and"; a fraction of units uses "of" (Q10).
- **Trigger**: `3/4`, `1 1/2`, `½`, `5/16`, `22/7`.
- **Cues**: Denominator up to about 16 or a power of two up to 64 is named; singular or plural by numerator.
- **Output**: "three quarters", "one and a half", "five sixteenths", "twenty two over seven".
- **Precedence**: Loses to I-22 (date), I-32 ("out of", ratio) and I-14 (path); beats I-31.

### I-31 Range

- **Statement**: Two numbers or names joined by a dash or en dash are a range, spoken with "to" or "through" (Q12).
- **Trigger**: `9–5`, `10-20`, `Mon-Fri`, `1990-1999`, `5-10 minute`, `$5–$10`, `3-4`.
- **Cues**: I-10.
- **Output**: "to" by default; "through" for days, months-in-a-date, pages and sections; a unit once at the end
  (Q34); a year range reads both years (`1995-97` "nineteen ninety five to ninety seven").
- **Precedence**: Loses to I-19 for a singular-noun identifier and to I-32 for a score; beats I-37.

### I-32 Joined numbers

- **Statement**: Two numbers joined by `/`, `:`, `x`, `×` or `-` are "out of", "by", "to" or a pair by context
  (Q24).
- **Trigger**: `3/4 jobs passed`, `16:9`, `3-1`, `2x4`, `1920x1080`, `50/50`, `2 out of 3`.
- **Cues**: A score verb (won, lost) or sports noun means "to"; a size noun or `x` means "by"; a counted noun after a
  fraction-like value means "out of"; resolutions read as pairs.
- **Output**: "to", "by", "out of"; each side a cardinal or a pair reading (`1920x1080` "nineteen twenty by ten
  eighty").
- **Precedence**: Beats I-30 and I-31 when its cue is present.

### I-33 Coordinates and angles

- **Statement**: A degrees-minutes-seconds or decimal-degree coordinate is spoken with "degrees", "minutes",
  "seconds" and the direction word.
- **Trigger**: `36° 15′ 20″ N`, `40.7128° N`, `23.1N 49.8W`, `Lat. 5° 14' N`.
- **Output**: Counts per I-37, unit words, `N` "North".
- **Precedence**: Beats I-28 for `°` with a direction letter.

### I-34 Citation and legal reference

- **Statement**: A citation is spoken as written, in order: numbers as cardinals or pairs, punctuation silent (Q15).
- **Trigger**: `John 3:16`, `5 U.S.C. 804(2)`, `410 U.S. 113`, `Sec. 424.502`, `91 FR 10545`, `123 F.3d 456`.
- **Output**: Each number by I-47 or I-49, letters by I-54, a dotted section number with "point".
- **Precedence**: Beats I-23 (the colon) and I-30.

### I-35 Ordinal

- **Statement**: A numeric ordinal (`2nd`) is spoken as its ordinal word; a regnal or century Roman numeral is an
  ordinal with "the".
- **Trigger**: `1st`, `22d`, `the 3rd of`, `0th`, `XIX century`.
- **Output**: I-51.
- **Precedence**: Inside I-22 the ordinal day is part of the date.

### I-36 Roman numeral

- **Statement**: A Roman numeral is a number after a cue word or a name (a regnal number with "the") and a letter
  otherwise.
- **Trigger**: `Chapter IV`, `Henry VIII`, `Super Bowl XCIX`, `World War II`, `Type II`, `Class XL`.
- **Cues**: A preceding Chapter, Part, Book, Act, a king's name or Pope (`the eighth`); a single `I` or `V` or `X`
  that is an ordinary word or initial stays.
- **Output**: A cardinal (`Chapter four`), an ordinal with "the" (`Henry the eighth`); `II` after `Type` a cardinal.
- **Precedence**: Beats I-40 (initialism) for valid numerals after a cue; loses to I-06 for the word "I".

### I-37 Plain numbers

- **Statement**: A number with no other cue is a cardinal; digits with a decimal point read "point" then digits; a
  leading minus is "minus"; thousands separators are ignored; leading zeros and 5 or more digit identifiers are read
  digit by digit (Q5, Q14, Q19).
- **Trigger**: `42`, `1,234`, `3.14`, `.5`, `-5`, `000123`, `100000`.
- **Output**: I-47, I-52, I-48, I-60.
- **Precedence**: The default for numbers; every more specific idea beats it.

### I-38 Math and operators

- **Statement**: Operators between operands are spoken as words: plus, minus, times, equals, divided by, over, to the
  power of.
- **Trigger**: `5 - 3 = 2`, `a=b`, `3 * -2`, `2 ** 10`, `x^2`, `<`, `>`, `+-`, `×`.
- **Cues**: Spaces around `-` and operands on both sides.
- **Output**: I-43 words.
- **Precedence**: Loses to I-31 for `n-n` without spaces; beats I-14 outside code.

## 5. Words

### I-39 Titles and abbreviations

- **Statement**: A listed abbreviation is expanded to its word, the form depending on position (L-05, L-06).
- **Trigger**: `Dr.`, `Mr`, `Ms.`, `Prof.`, `Jr.`, `St.`, `Ave.`, `vs.`, `etc.`, `Co.`, `Inc.`, `sq. ft.`, `Sec.`,
  `No.`, weekdays, months.
- **Output**: `Doctor`, `Mister`, `Miz`, `Professor`, `Junior`, `versus`, `et cetera`, `Incorporated`.
- **Precedence**: Loses to I-40 for dotted initialisms (`U.S.` "U S"); I-11 chooses between readings.

### I-40 Acronym or initialism

- **Statement**: A curated list says some all-capital words as words and others as letters; an unknown pronounceable
  one is a word and an unpronounceable one is spelled (Q3, Q6).
- **Trigger**: 2 or more capitals, dotted initials (`U.S.A.`, `Ph.D.`), mixed-case such as `PhD`.
- **Output**: A word (`NASA`, `PIN`, `JSON` "jay-son") or spelled letters (`FBI` "F B I"); `WWI` and `WWII`
  expand.
- **Precedence**: Beats I-39 for dotted forms; loses to I-41 for compounds.

### I-41 Letter compound and slash

- **Statement**: `/` between words is "or"; between curated letter compounds it is dropped; other letter pairs say
  "slash" (Q16).
- **Trigger**: `he/she`, `TCP/IP`, `A/B`, `I/O`, `N/A`, `US/UK`, `and/or`.
- **Output**: "he or she", "T C P I P", "not applicable", "U S slash U K".
- **Precedence**: Beats I-14 outside code; loses to I-30.

### I-42 Places and addresses

- **Statement**: In an address a state code after a city expands, quadrants and street types expand, ZIP codes are
  digit by digit (Q22).
- **Trigger**: `Portland, OR`, `Main St NW`, `Washington, DC 20460`, `Apt. 4B`, `Hwy 1 N`.
- **Output**: State names (L-07), directions (L-08), `D C` spelled; ZIP by I-48.
- **Precedence**: Beats I-40 and I-39 inside an address; loses to I-18.

### I-43 Symbol table

- **Statement**: A lone symbol is spoken by a table that depends on its neighbors (Q9).
- **Trigger**: `&`, `@`, `~`, `≈`, `±`, `!=`, `&&`, `||`, `%d`, `+`, `=`, `/`, `\`.
- **Output**: L-10 entries: `&` "and", `~10` "about ten", `!=` "is not equal to", `≈` "approximately".
- **Precedence**: Loses to every idea that owns the symbol (I-13, I-14, I-26, I-27, I-38).

### I-44 `#` sign

- **Statement**: `#` before a number is "number", before a word "hashtag", after a number or alone "pound"; a
  leading `#` in code is "hash" (Q30).
- **Trigger**: `#5`, `#sunset`, `20#`, `press #`, `#!`.
- **Output**: As stated.
- **Precedence**: Loses to I-02 (heading) at the line start; beats I-43.

### I-45 Plural and possessive of letter-read

- **Statement**: A plural or possessive of an initialism is spelled with an apostrophe-s after the letters.
- **Trigger**: `CSPs`, `DVDs`, `PhDs`, `CEOs`.
- **Output**: "C S P's", "D V D's".
- **Precedence**: Applies inside I-40.

### I-46 Shouted text

- **Statement**: An all-capital sentence is normalized like normal text, but all-capital ordinary words stay words.
- **Trigger**: Lines of capitals: `RUN THE CLI NOW`, `CHAPTER XIV.`, `SHIP TO: 123 MAIN ST`.
- **Output**: Same as the lower-case equivalent; numbers and abbreviations expand, ordinary words are not spelled.
- **Precedence**: Applies inside I-40: a word in a shouted run is spelled only if it is on the initialism list.

## 6. Verbalizers

### I-47 Cardinal

- **Statement**: A whole number is its cardinal words in American style, with no "and".
- **Trigger**: Any value.
- **Output**: `1234` "one thousand two hundred thirty four"; `100` "one hundred"; `0` "zero".

### I-48 Digit by digit

- **Statement**: Digits are spoken one at a time; a single zero among other digits is "oh" and a repeated zero or a
  zero that is a whole group is "zero" (Q8b).
- **Trigger**: Identifiers of 5 or more digits, phone and ZIP groups, IP octets, leading-zero numbers.
- **Output**: `90210` "nine oh two one oh"; `3007` "three zero zero seven"; `0` "zero".
- **Precedence**: Applies the zero rule everywhere digits are spoken singly.

### I-49 Grouped reading

- **Statement**: A digit string is spoken in groups of two: a 3-digit string is a digit plus a pair, a 4-digit string
  is two pairs when neither pair starts with 0 and pairs are no longer than digits, round hundreds are "X hundred"
  (Q5, Q8, Q26).
- **Trigger**: Identifier 3 or 4 digits; clock `1700`; year; screen resolutions.
- **Output**: `128` "one twenty eight"; `1234` "twelve thirty four"; `3007` digits; `1500` "fifteen hundred".
- **Precedence**: Beats I-47 for identifiers; loses to I-47 for values.

### I-50 Year reading

- **Statement**: A year is two pairs; 2000 to 2009 are "two thousand ..."; round centuries are "X hundred" (Q11).
- **Trigger**: A 4-digit year, an abbreviated year.
- **Output**: `1905` "nineteen oh five"; `2010` "twenty ten"; `2005` "two thousand five"; `1900` "nineteen
  hundred".

### I-51 Ordinal words

- **Statement**: An ordinal is the cardinal with its last word turned into an ordinal word.
- **Output**: `first`, `second`, `twenty third`, `one hundredth`, `zeroth`.

### I-52 Decimal

- **Statement**: A decimal reads the integer part, "point", then each fraction digit; a missing integer part is "zero"
  except for batting averages; a comma decimal is read as written (Q19).
- **Output**: `3.14` "three point one four"; `.5` "point five" or "zero point five" by context; `3,14` "three comma
  one four".

### I-53 Fraction names

- **Statement**: Denominator names: half, third, quarter, fifth ... sixteenth; plural when the numerator exceeds
  one; otherwise "over" (Q10).

### I-54 Letter spelling

- **Statement**: A letter is spoken by its name with spaces; `a` stays a word where it is an article (Q3, Q6).
- **Output**: `FBI` "F B I".

### I-55 Unit names

- **Statement**: A unit symbol maps to its name; plural unless I-09 says singular; compound units join with "per",
  "squared", "cubed" (Q21).
- **Data**: L-04.

### I-56 Currency names

- **Statement**: Symbols and ISO codes map to names; dollars and cents are joined with "and", pounds and euros use
  the short form (Q25).
- **Data**: L-11.

### I-57 Spoken separators

- **Statement**: Punctuation inside a technical token has a spoken name: dot, slash, colon, dash, underscore, at,
  tilde, star, backslash.
- **Data**: L-13.

### I-58 Date speaking

- **Statement**: Month name, ordinal day, then year; day-first input keeps "the Nth of Month".
- **Output**: "March fifth twenty twenty four", "the fifteenth of March".

### I-59 Time speaking

- **Statement**: Hour and minute as numbers with "oh" for a single zero, "o'clock", "hundred", A M, P M and zone
  letters spelled (Q17).

### I-60 Sign words

- **Statement**: `-` before a number is "minus", `+` is "plus", `±` is "plus or minus" (Q14).

## Data lists

To be completed in a later round.
