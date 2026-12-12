# Normalization ideas

This catalog is the **specification step before the rewrite** of the English text normalizer
(`src/DemaConsulting.Speech.Text.En`). It is derived from the labeled corpus in
[examples.tsv](examples.tsv) and the owner's decisions in [CONVENTIONS.md](CONVENTIONS.md) (round 1 `Q1` to `Q35`,
round 2 `R1` to `R25`, round 2 wins); the existing normalizer code was deliberately not consulted. The `ideas` column
of `examples.tsv` records, for every row, the ideas below that produce its `ideal`.

> Status: derived in three passes over all 9,812 rows, then revised after an independent review and the owner's
> round-2 decisions: one explicit [Decision table](#decision-table) replaces the prose precedence, the zero rule is
> stated once (I-60), five overloaded ideas were split and the data lists replace the fuzzy rules.

## How to read this catalog

The ideas follow the pipeline the examples imply. Each idea is small and general; the word lists and tables it needs
are named **data lists** (`L-nn`, see [Data lists](#data-lists)) so that special cases live in data, not in rules.

1. **Prepare** (I-01 to I-08): what is not spoken, what is spoken from a list, and text that is left alone.
2. **Cues** (I-09 to I-15): the context checks that choose between two correct readings of the same text.
3. **Technical tokens** (I-16 to I-24): spans spoken literally, by shape; URL, code and markup each have their own
   nested-token rules.
4. **Structured values** (I-25 to I-45): spans that have a meaning (date, time, money, measure, range ...).
5. **Words** (I-46 to I-58): abbreviations, acronyms, symbols, places, plurals, hyphens and shouted text.
6. **Verbalizers** (I-59 to I-67): the shared ways of speaking numbers, letters and separators that every other idea
   calls.

Fields of an idea: **Statement** (one sentence), **Trigger** (text shape), **Cues** (context used), **Output**
(spoken form, with the decision `Qn` or `Rn` of CONVENTIONS.md where one applies), **Decided by** (the group of the
[Decision table](#decision-table) that picks between this idea and its neighbors), **Coverage** (rows of
`examples.tsv` the idea takes part in, with the flags the review left on them), **Examples** (clean rows) and
**Known exceptions** (rows whose label deviates from the rule, see [Gaps](#gaps)).

The `ideas` column lists every idea that fired for a row, joined with `+`, in the order they are applied: the
classifier, any cue idea that was needed to choose the reading, and the verbalizers used. `none` means the sentence
needs no change and `gap` means no idea explains the row.

Classification is **cue first and deterministic**: the ideas never compete by "which is more specific". Wherever two
ideas can claim the same text, the [Decision table](#decision-table) lists the tests in order, the first test that
matches decides, and the last rule of every group is the default.

## 1. Prepare

### I-01 Clean the characters

- **Statement**: Invisible characters are whitespace or removed, and look-alike characters are folded to plain ones,
  before anything else is read (Q29).
- **Trigger**: U+00A0, U+202F, U+200B, U+200C, U+200D, U+00AD, U+FEFF, bidi marks, tabs, line breaks; full-width,
  Arabic-Indic and mathematical letters and digits; combining marks after a digit.
- **Output**: NBSP, tab and line breaks are whitespace; the soft hyphen is removed and joins the pieces; the
  zero-width space, joiner and non-joiner between letters become a space in most labels; look-alike digits and
  letters are read as the plain ones; a missing space after a sentence period before a capital is inserted.
- **Decided by**: none (no competing idea).
- **Coverage**: 54 rows (0.6%); flagged: 0 conflict, 3 misfit, 0 partial.
- **Examples**:
  - ex-009177: `It works fine.Then we shipped it.` -> `It works fine. Then we shipped it.`
  - ex-006079: `The offset was −3.14 on the last run.` -> `The offset was minus three point one four on the last run.`
  - ex-000412: `I saw −$5 in the notes.` -> `I saw minus five dollars in the notes.`
- **Known exceptions** (3 rows labeled against the rule or an open decision):
  - apostrophe between folded letters (1): ex-000139
  - regnal numeral separated (1): ex-001997
  - math digit fold (1): ex-002442

### I-02 Markdown and table syntax is dropped

- **Statement**: Markdown and table syntax is not spoken, only the text it wraps (Q33).
- **Trigger**: `**bold**`, `*em*`, backticks, `[text](url)`, `| a | b |` rows, `##` headings.
- **Output**: The inner text; a link says its text and not its URL; table cells are separated by commas; a heading is
  its text.
- **Also**: Dot leaders before a figure are dropped; a ditto mark repeats the word above it (`” ` after `10 days`
  "days").
- **Decided by**: T-12.
- **Coverage**: 30 rows (0.3%); flagged: 1 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-006539: `### Known issues in 1.2` -> `Known issues in one point two`
  - ex-005423: `## Changes in v2.3.1` -> `Changes in version two point three point one`
  - ex-009416: `## Version 2.0 notes` -> `Version two point zero notes`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - camelcase split (1): ex-005324

### I-03 HTML entities, tags and placeholders

- **Statement**: HTML entities are decoded first, a tag is read as its name without brackets and a placeholder's
  brackets are silent (R23).
- **Trigger**: `&amp;`, `&lt;`, `&nbsp;`, `<b>`, `</b>`, `<package-id>`, `<n>`, `<0-903>`, usage lines with `[ ]`.
- **Output**: The decoded character, then spoken by its own idea (in prose `&` is "and", a mention of the entity
  itself is "ampersand"); `<b> tags` "B tags"; `<package-id>` "package I D"; a closing tag says "slash" before the
  name.
- **Also**: A mentioned entity is spelled out (`&amp;` "ampersand"); a self-closing tag says "slash" after the name; an
  attribute reads `class="x"` "class equals x".
- **Decided by**: T-14.
- **Coverage**: 23 rows (0.2%); flagged: 0 conflict, 2 misfit, 0 partial.
- **Examples**:
  - ex-009425: `Tom &amp; Jerry are on at five.` -> `Tom and Jerry are on at five.`
  - ex-009426: `Type &amp; to write an ampersand.` -> `Type ampersand to write an ampersand.`
  - ex-009428: `Write &lt;b&gt; in the page.` -> `Write ampersand l t semicolon b ampersand g t semicolon in the page.`
- **Known exceptions**: none flagged.

### I-04 Silent and spoken marks

- **Statement**: Emoji and footnote or citation markers after prose are silent; a bracketed number that is the
  object of the sentence, `(?)` and `(!)` are spoken (Q33, R11).
- **Trigger**: Emoji; a bare number or range in parentheses or brackets (`(5)`, `[12]`, `(1-3)`); `(?)`, `(!)`.
- **Cues**: The marker follows a clause or sentence end: silent; the number is the object (`See [12]`, `says (5)`):
  spoken ("See reference twelve"); a year-shaped number (`(1999)`) is a year; a bracketed key (`[FIPS140]`) is read
  without the brackets; a mark that is itself being named (`* = estimate`) is spoken.
- **Output**: Nothing; `(?)` "question mark"; `(!)` "exclamation mark"; `[12]` as object "reference twelve".
- **Also**: `(?!)` is spoken as both marks; `(c)` and a `©` glued to a year after the word Copyright are silent.
- **Decided by**: T-12.
- **Coverage**: 53 rows (0.5%); flagged: 2 conflict, 11 misfit, 0 partial.
- **Examples**:
  - ex-001815: `Really (?!) yes.` -> `Really (question mark exclamation mark) yes.`
  - ex-001812: `Date: June 12th(?), done` -> `Date: June twelfth (question mark), done`
  - ex-005823: `As Smith (2003) argued, small samples mislead.` ->
    `As Smith (two thousand three) argued, small samples mislead.`
- **Known exceptions** (8 rows labeled against the rule or an open decision):
  - bracketed key brackets kept (7): ex-003920, ex-003935, ex-003942
  - bracketed number object (1): ex-000847

### I-05 Emoticons

- **Statement**: A text emoticon is spoken from a list; emoji stay silent (R20).
- **Trigger**: `<3`, `:)`, `:(`, `;)`, `:D`.
- **Output**: "heart", "smiley" and the frown word of R20 (L-21); an emoticon not on the list is dropped.
- **Decided by**: T-12.
- **Coverage**: 8 rows (0.1%); flagged: 0 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-009441: `Thanks ;) that helped.` -> `Thanks winking face that helped.`
  - ex-009439: `That was fun :) see you soon.` -> `That was fun smiley see you soon.`
- **Known exceptions**: none flagged.

### I-06 A restated number is spoken once

- **Statement**: A number written as words and again as figures in parentheses, in either order, is spoken once when
  the values agree and both when they differ (Q18).
- **Trigger**: `one (1) light`, `3 (three)`, `twenty-five (25)`, `eight point five (8.50)`, `half (1/2)`, `(lbs.)`
  after the unit it repeats.
- **Output**: The first form only; a unit repeated in parentheses is dropped; unequal values keep both.
- **Decided by**: none (no competing idea).
- **Coverage**: 52 rows (0.5%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-000533: `one half (1/2) here` -> `one half here`
  - ex-001859: `They waited with three (3) hours to spare.` -> `They waited with three hours to spare.`
  - ex-000535: `eight point five (5) here` -> `eight point five (five) here`
- **Known exceptions**: none flagged.

### I-07 List and heading labels

- **Statement**: A leading list label is spoken as a number or letter followed by a period; a bullet is silent; an
  inline enumerator `(1)` is spoken as a number.
- **Trigger**: `1.`, `(1)`, `(a)`, `II.`, `-`, `*`, a bullet at the start of a line.
- **Output**: "One." / "A." / "Two."; nothing for bullets.
- **Also**: An inline outline label (`I.`, `iv.`, `iii.`) is spoken as a number; an inline bullet separator is a comma.
- **Decided by**: T-12.
- **Coverage**: 61 rows (0.6%); flagged: 0 conflict, 8 misfit, 0 partial.
- **Examples**:
  - ex-000063: `• First item` -> ` First item`
  - ex-004514: `III. A Case of Identity` -> `three. A Case of Identity`
  - ex-004893: `2. Use same test for uncooked mixtures, allowing one minute for bread to brown.` ->
    `Two. Use same test for uncooked mixtures, allowing one minute for bread to brown.`
- **Known exceptions** (8 rows labeled against the rule or an open decision):
  - leading bullet kept (6): ex-003761, ex-003762, ex-003769
  - latin abbrev list (1): ex-004795
  - inline enumerator comma (1): ex-004955

### I-08 Plain text is left alone

- **Statement**: Words, ordinary punctuation, contractions and typographic quotes are unchanged.
- **Trigger**: Any span no other idea claims.
- **Output**: The input. Rows needing no change carry `none`; curly apostrophes may be straightened, which is not
  speech.
- **Decided by**: T-10.
- **Coverage**: 4 rows (0.0%); flagged: 0 conflict, 0 misfit, 3 partial.
- **Examples**:
  - ex-005125: `so a sequel or a person with a numeral (Rocky II, Malcolm X) is left as written` ->
    `so a sequel or a person with a numeral (Rocky two, Malcolm X) is left as written`
- **Known exceptions**: none flagged.

## 2. Cues

### I-09 Identifier or value

- **Statement**: A bare digit group of 3 or more digits is an identifier after an identifier cue and a value
  everywhere else (Q5, Q8, Q26, R16).
- **Trigger**: 3 or more digits with no separator or sign.
- **Cues**: Identifier words before it (L-10: Flight, Room, Form, Model, RFC, Route, Section, Chapter, Item, Order,
  Account, `#`, `No.`); a street number before a street type; service codes (L-17) are digit by digit; a quantity
  word before (`over`, `nearly`, `only`), a counter word (`Vol.`, `p.`), a counted noun, unit, `%` or magnitude word
  after, a comma or a currency sign mean a value.
- **Output**: Value: cardinal (I-59) or, for a round hundred before a counted noun, "N hundred" (I-61). Identifier:
  grouped reading (I-61) or digits (I-60); line and page numbers are grouped like identifiers (R12).
- **Decided by**: T-01.
- **Coverage**: 458 rows (4.7%); flagged: 4 conflict, 15 misfit, 0 partial.
- **Examples**:
  - ex-000285: `by 2000 votes` -> `by two thousand votes`
  - ex-001052: `Sales were reported in 2134 % terms.` ->
    `Sales were reported in two thousand one hundred thirty four percent terms.`
  - ex-007203: `The diner is at 110 Broad St. across from the park.` ->
    `The diner is at one ten Broad Street across from the park.`
- **Known exceptions** (9 rows labeled against the rule or an open decision):
  - bare 3digit number (2): ex-004683, ex-004684
  - round hundred no noun (2): ex-005623, ex-005837
  - bare three digit no cue (1): ex-000330

### I-10 Year cue

- **Statement**: A 4-digit number is a year only after a year cue; with no cue it is a cardinal (R16).
- **Trigger**: 4 digits, any value; a 3-digit year is digit plus pair.
- **Cues**: `in`, `since`, `until`, `by`, `during`, `circa`, `before`, `after`, `of`, `from`, `year`, `AD`, `BC`, a
  month name or `Q3` before it, `around` or `about` plus an event; a date context; `(1999)`; a counted noun, unit,
  `%` or magnitude word after it cancels the cue (`1500 rooms`), except when the noun starts a new clause (`In 1999
  people stopped`) or the number dates the noun (`1995 dollars`).
- **Output**: Year reading (I-62); otherwise a cardinal.
- **Also**: Further year cues: `©`, `Copyright`, `FY`, `PERIOD:`, `Between`, `Established`, `pre-` before 4 digits, a
  work, product, event or plan title (`1984`, `Windows Server 2022`, `Paris 2024`, `Vision 2030`), a model year before a
  make (`1999 Ford`), an author-year citation (`Smith, 1996`), a year as a sentence subject before a verb, a quoted bare
  year and a list of years after a verb; a spaced operator makes the number an operand, not a year; a quote mark plus a
  counted noun (`'60 seconds`) is no year; a model code before a number (`RX 6800`, `Ram 1500`) is an identifier cue.
- **Decided by**: T-01, T-12.
- **Coverage**: 534 rows (5.4%); flagged: 1 conflict, 16 misfit, 3 partial.
- **Examples**:
  - ex-005884: `In 1999.` -> `In nineteen ninety nine.`
  - ex-007322: `She was born in Santa Fe, N.M. in 1980.` -> `She was born in Santa Fe, New Mexico in nineteen eighty.`
  - ex-005759: `He restored a 1999 Dodge Ram 1500 last year.` ->
    `He restored a nineteen ninety nine Dodge Ram fifteen hundred last year.`
- **Known exceptions** (6 rows labeled against the rule or an open decision):
  - plural initialism form (2): ex-004244, ex-004247
  - number unit hyphen dropped (2): ex-004263, ex-004278
  - capital word or spelled (1): ex-002677

### I-11 Attributive or predicate unit

- **Statement**: A unit used as a modifier is singular (`10 km walk`), a unit after a count is plural, and exactly one
  is singular (Q21).
- **Trigger**: A number plus unit, currency or hyphenated compound.
- **Cues**: A noun follows the unit; a hyphen joins number and unit; a verb, adverb, preposition, `per`, `and` or
  nothing follows means plural (a determiner alone does not force singular); a written plural (`lbs.`, `oz.`) before
  a mass noun stays plural; a unit already written out is never changed.
- **Output**: Singular unit name before a noun, "one" plus singular for exactly 1 (not 1.0); plural otherwise.
- **Decided by**: none (no competing idea).
- **Coverage**: 327 rows (3.3%); flagged: 1 conflict, 6 misfit, 1 partial.
- **Examples**:
  - ex-005980: `The rod is 5 mm thick and 20 cm long.` ->
    `The rod is five millimeters thick and twenty centimeters long.`
  - ex-008451: `The compass was off by 1° at most.` -> `The compass was off by one degree at most.`
  - ex-004033: `35-millimeter film, NOT 35-mm film` -> `thirty five-millimeter film, NOT thirty five-millimeter film`
- **Known exceptions**: none flagged.

### I-12 Range or identifier

- **Statement**: Two numbers joined by a dash are a range after a plural noun and an identifier after a singular
  noun (Q12, R13).
- **Trigger**: `n-n`, `n–n` between numbers, days, months, pages.
- **Cues**: A plural noun before (`sections 3-4`, `ages 3-5`, `people`) or `between`: range; a singular noun or `#`
  before (`Section 3-4`, `Room 12-14`): identifier; with no noun the endpoints decide: the right one must not start
  with 0, a shorthand year end must be larger than the start's last two digits, an unreadable pair (`12-3456`) is an
  identifier, `9–5` is a range although it descends.
- **Decided by**: none (no competing idea).
- **Coverage**: 194 rows (2.0%); flagged: 2 conflict, 5 misfit, 0 partial.
- **Examples**:
  - ex-001532: `Read ages 3-5 now` -> `Read ages three to five now`
  - ex-001515: `We counted 10000-20000 people today.` -> `We counted ten thousand to twenty thousand people today.`
  - ex-000695: `The label says 5–10kg near the door.` -> `The label says five to ten kilograms near the door.`
- **Known exceptions** (4 rows labeled against the rule or an open decision):
  - year pair in non date id (1): ex-000670
  - glued x after number (1): ex-000686
  - day of month range through (1): ex-006053

### I-13 Abbreviation position and word use

- **Statement**: Position decides an ambiguous abbreviation and an ordinary word keeps its meaning (Q31).
- **Trigger**: A listed abbreviation (L-04) with or without a period.
- **Cues**: Before a capitalized name: title or Saint; after a street or business name: street type or company; after
  a name: suffix; after a number: unit; before chapter:verse: a book; `Mar.`, `Sun.`, `No.` stay words after `the`,
  `not` or a pronoun; a bare listed abbreviation expands whatever follows; `Jan` without a period stays a name.
- **Output**: The expansion the position selects (L-04).
- **Decided by**: T-13.
- **Coverage**: 412 rows (4.2%); flagged: 11 conflict, 9 misfit, 1 partial.
- **Examples**:
  - ex-003092: `Dr. Smith` -> `Doctor Smith`
  - ex-004739: `We visited the old St. Louis Hotel, now occupied by municipal offices.` ->
    `We visited the old Saint Louis Hotel, now occupied by municipal offices.`
  - ex-009057: `Check rev. 5 before shipping.` -> `Check revision five before shipping.`
- **Known exceptions** (5 rows labeled against the rule or an open decision):
  - no abbrev after the (3): ex-006148, ex-009771, ex-009772
  - number before place abbrev (1): ex-000495
  - month word verb cue (1): ex-008249

### I-14 Dotted, slashed and dashed digit groups: which class

- **Statement**: Digit groups joined by `.`, `/`, `-` or `:` are classified by the ordered tests of T-03 to T-06:
  date, IP address, version, phone number, range, identifier, ratio, score, count pair, fraction, duration or time
  (Q7, Q13, Q32, R3, R4, R22).
- **Trigger**: Two to four numeric groups with one of those separators.
- **Cues**: Version word or `v`, `#`, phone cue, date cue, ratio or score or counter noun, plural or singular noun,
  group values (month 1-12, day 1-31, octet 0-255).
- **Output**: Hands the span to the idea the table names.
- **Decided by**: none (no competing idea).
- **Coverage**: 343 rows (3.5%); flagged: 8 conflict, 6 misfit, 0 partial.
- **Examples**:
  - ex-003222: `Mix 1/2 cup of flour.` -> `Mix one half of a cup of flour.`
  - ex-006332: `The report is due 2/29 this leap year.` -> `The report is due February twenty ninth this leap year.`
  - ex-008239: `Dates before 1/1/1900 are rejected.` -> `Dates before January first nineteen hundred are rejected.`
- **Known exceptions** (4 rows labeled against the rule or an open decision):
  - year pair in non date id (1): ex-000595
  - short dial code dash (1): ex-001533
  - hash before iso date (1): ex-001575

### I-15 Short ambiguous token

- **Statement**: A one- or two-letter token that can be a unit, a magnitude, an ordinary word, an initialism, a
  letter label or a state code is read by its neighbors (R1, R2, Q22).
- **Trigger**: `m`, `M`, `K`, `s`, `l`, `d`, `g`, `A`, `L`, `N`, `E`, `S`, `W`, `in`, `a`, `pt`, `MB`, `US`, `IT`,
  `AM`, `OR`, `OK`, `ME`, `HI`, `OH`, `PA`, `LA`, `WHO`, `ID`, `M 7.4`.
- **Cues**: After a number: `m` is meters, `M` with distance context (gap, from, long, tall, wide) is meters and
  otherwise million, `B` is billion, `K` is thousand unless the token is on the K name list (L-18), `s` is seconds,
  `g` is grams, `in` is inches only before a dimension word or at a clause end; after an identifier head (`Runway`,
  `Room`, `Type`) a letter stays a letter (`5L`, `4G`); a compass letter after a street type or at an address end is
  a direction; after `City,` a two-letter code is a state; after `the`, a preposition or a digit an ambiguous capital
  word is an initialism, after a verb or at a sentence start it is the word; `M` before a decimal in an earthquake
  line is "Magnitude".
- **Also**: More cues: `MB`/`mb` after a pressure noun is millibars, `5M` after a log or file noun is megabytes, a molar
  noun makes `0.1 M` molar, `8 B` is bytes, a temperature verb (`boils`, `cools`) makes `373 K` kelvins, `g` after
  `pulled` or a turn noun is G force.
- **Decided by**: none (no competing idea).
- **Coverage**: 589 rows (6.0%); flagged: 5 conflict, 10 misfit, 1 partial.
- **Examples**:
  - ex-003215: `OK, let's go.` -> `Okay, let's go.`
  - ex-000077: `IT support helps. It works.` -> `I T support helps. It works.`
  - ex-005529: `The trail is 5 km long, or about 3 mi, with 300 m of climbing.` ->
    `The trail is five kilometers long, or about three miles, with three hundred meters of climbing.`
- **Known exceptions** (5 rows labeled against the rule or an open decision):
  - ambiguous us sentence start (3): ex-002151, ex-003046, ex-003150
  - number s suffix (1): ex-000980
  - in unit before in (1): ex-008512

## 3. Technical tokens

### I-16 Web address and e-mail

- **Statement**: A web address, domain name or e-mail address is spoken piece by piece with the nested rules of
  its own dialect (Q2, Q27, R21).
- **Trigger**: `scheme://`, `www.`, a dotted name ending in a TLD, `name@host`, `[at]`.
- **Output**: The scheme letters are spelled (`H T T P S`); host labels are words, or letters when on L-02 even in
  lower case (`time.nist.gov`); `.` "dot", `/` "slash", `:` "colon", `@` "at", `-` "dash", `_` "underscore", `?`
  "question mark", `=` "equals", `&` "and", `#` "hash", `~` "tilde"; a port reads as an identifier (I-61); path
  numbers read grouped (I-61); camel case is split (T-14).
- **Decided by**: T-11, T-14.
- **Coverage**: 210 rows (2.1%); flagged: 0 conflict, 3 misfit, 0 partial.
- **Examples**:
  - ex-003012: `Write to a@b.co soon.` -> `Write to a at b dot co soon.`
  - ex-000193: `Open http://localhost now.` -> `Open H T T P colon slash slash localhost now.`
  - ex-009112: `Clone it with ssh://git@example.com/team/app.git instead.` ->
    `Clone it with S S H colon slash slash git at example dot com slash team slash app dot git instead.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - iso date in url path (1): ex-009191

### I-17 Path, code token, flag and command

- **Statement**: Code-like text is spoken literally with the nested rules of the code dialect: slash, dot, underscore,
  dash dash, `src` as "source", key chords without the plus (Q2, R19).
- **Trigger**: `/`-separated paths, `~/`, `./`, `snake_case`, camelCase, `--flag`, `file.ext`, `Foo.Bar`, shell
  commands, inline code, key chords (`Ctrl+Shift+P`), media types and branch names (`text/plain`, `origin/main`),
  port mappings (`8080:80`).
- **Output**: Separators by name (L-11); extensions and words by L-09; `Ctrl+Shift+P` "control shift P"; camel and
  Pascal case split at the capitals (T-14); a compact date or date-shaped id in a kebab name is read as digits;
  `HTTP/2` "H T T P two".
- **Also**: Further code rules: empty call parentheses `()` are silent, generics `List<T>` say "of", quotes say "quote"
  and braces "open brace"/"close brace", a flag cluster is spelled (`-rf` "dash r f"), `^C` is "control C", a trailing
  `/` of a directory is dropped, a percent escape `%20` is "percent twenty", a glued run of words (a glued `Act` `of`
  `1995`) is split into words.
- **Decided by**: T-11, T-14.
- **Coverage**: 308 rows (3.1%); flagged: 8 conflict, 19 misfit, 0 partial.
- **Examples**:
  - ex-006582: `Undo with Cmd+Z.` -> `Undo with Command Z.`
  - ex-005140: `evaluate --set regression reports the overlay with and without the cue priors` ->
    `evaluate dash dash set regression reports the overlay with and without the cue priors`
- **Known exceptions** (14 rows labeled against the rule or an open decision):
  - camelcase split (6): ex-005158, ex-005268, ex-005271
  - odd number separators (1): ex-000826
  - three dotted groups path (1): ex-001618

### I-18 Hex and hash strings

- **Statement**: Long hexadecimal and hash strings are read character by character; `0x` is "hex" (Q19).
- **Trigger**: 6 or more hex characters mixing digits and letters, `0x..`, `0b..`, UUIDs, commit ids, digests,
  plates, tail numbers, MAC and IPv6 addresses.
- **Output**: Each digit as a digit (zero rule I-60), each letter as a spelled letter (I-65).
- **Also**: `0b` is "binary" and `0o` "octal"; a 3-digit hex color after `#` is read character by character; UUID
  hyphens are silent.
- **Decided by**: none (no competing idea).
- **Coverage**: 38 rows (0.4%); flagged: 0 conflict, 4 misfit, 0 partial.
- **Examples**:
  - ex-009330: `The flag is 0xFF in the header.` -> `The flag is hex F F in the header.`
  - ex-008011: `Check out commit 1e8ced56 for the fix.` -> `Check out commit one E eight C E D five six for the fix.`
  - ex-006524: `Set the color to #FF8800 in the stylesheet.` ->
    `Set the color to pound F F eight eight zero zero in the stylesheet.`
- **Known exceptions** (4 rows labeled against the rule or an open decision):
  - hex prefix 0x (4): ex-000825, ex-001727, ex-001747

### I-19 Version

- **Statement**: A dotted numeric version is spoken with "point"; a leading `v` or a written "version" is spoken
  "version" (Q7, R22).
- **Trigger**: `v1.2.3`, `3.12.4`, `2.0`, `1.2.3-rc1`, `Section 3.1.2`, after `Version`, `release`, `build`.
- **Output**: Components joined by "point"; a component is read by I-59 (1-2 digits), I-61 (3-4 digits or a year
  pair), I-60 (leading zero or 5+ digits); a pre-release suffix follows as a word (`beta`, `R C one`).
- **Decided by**: T-03.
- **Coverage**: 164 rows (1.7%); flagged: 10 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-001662: `Try 2.1-beta now.` -> `Try two point one beta now.`
  - ex-009446: `Driver version 1.2.3.4 is installed on the laptop.` ->
    `Driver version one point two point three point four is installed on the laptop.`
  - ex-001645: `The v2 API is stable.` -> `The version two A P I is stable.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - semver prerelease hyphen (1): ex-005355

### I-20 IP address and port

- **Statement**: An IPv4 address is spoken with "dot", each octet at its shortest reading, and a port follows
  "colon" (Q7, R22).
- **Trigger**: Four dotted groups of 0 to 255, optional `:port` or `/prefix`; four groups with an octet above 255
  and no cue are read the same way, with literal dots.
- **Output**: Octets of 1-2 digits and round hundreds as numbers, other 3-digit octets digit by digit.
- **Decided by**: T-03.
- **Coverage**: 51 rows (0.5%); flagged: 1 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-001612: `Localhost is 127.0.0.1.` -> `Localhost is one two seven dot zero dot zero dot one.`
  - ex-002431: `The router is at 192.168.0.1 on the network.` ->
    `The router is at one nine two dot one six eight dot zero dot one on the network.`
  - ex-009135: `Bind the server to 127.0.0.1 and not to the public address.` ->
    `Bind the server to one two seven dot zero dot zero dot one and not to the public address.`
- **Known exceptions**: none flagged.

### I-21 Phone number

- **Statement**: A phone number is spoken digit by digit in groups with pauses; toll-free `1-800` says "eight
  hundred"; `+` is "plus"; `ext.` is "extension" (Q23).
- **Trigger**: 7 or 10 digits in 3-4 or 3-3-4 groups with `-`, `.`, space or `(555)`, `+cc`, after `Call`, `Dial`,
  `Fax`; vanity letters.
- **Output**: Groups separated by commas, digits by I-60; service codes (911, 9-1-1) digit by digit.
- **Also**: Vanity numbers read their letters as a word; `0800` is "oh eight hundred"; `x123` is an extension marker
  like `ext.`.
- **Decided by**: T-03, T-04.
- **Coverage**: 132 rows (1.3%); flagged: 2 conflict, 2 misfit, 0 partial.
- **Examples**:
  - ex-000710: `Call 555-1234 now.` -> `Call five five five, one two three four now.`
  - ex-008964: `Fax: 555-1234 or (555) 987-6543.` ->
    `Fax: five five five, one two three four, or five five five, nine eight seven, six five four three.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - middle initial period (1): ex-004299

### I-22 Familiar and unknown dashed digit groups

- **Statement**: A familiar pattern (SSN, ZIP+4, ISBN, card number) is spoken in groups with pauses; any other
  dashed digit group says "dash" between groups (Q1, R15, R25).
- **Trigger**: Digit groups joined by `-`: SSN 3-2-4, ZIP+4, ISBN, card groups, account `1234-5678`, `SCP-049-2`,
  `12-3456`.
- **Output**: SSN, ISBN and card groups with pauses and no dash; ZIP+4 "dash" between the five and the four, each
  part by I-60; other groups by I-60 or I-61 joined by "dash".
- **Decided by**: T-03, T-04, T-11.
- **Coverage**: 158 rows (1.6%); flagged: 5 conflict, 11 misfit, 0 partial.
- **Examples**:
  - ex-001580: `Lot 049-2 is sealed.` -> `Lot zero four nine dash two is sealed.`
  - ex-002865: `Council O5-2-A met.` -> `Council O five dash two A met.`
  - ex-001844: `Agent O5-2 and SCP-049-2.` -> `Agent O five dash two and S C P zero four nine dash two.`
- **Known exceptions**: none flagged.

### I-23 Letter-digit identifier

- **Statement**: A token of letters and digits is spoken as its parts: letters spelled or as a word, digit runs by
  the identifier reading, the hyphen between letters and digits silent (Q1, R14).
- **Trigger**: `A4`, `B12`, `COVID-19`, `CVE-2026-1234`, `SCP-049`, `C4-26-05`, `5L`, `12B`, `3-D`, `Q3`.
- **Output**: A letter part by I-65 or as a word (L-01); a digit run by I-59 (1-2 digits), I-61 (3-4 digits) or
  I-60; `win-x64` "win X sixty four"; a Roman numeral after the code is a number with a spoken dash (`SCP-045-IV`
  "S C P zero four five dash four", R7).
- **Decided by**: T-08, T-09, T-17.
- **Coverage**: 649 rows (6.6%); flagged: 14 conflict, 24 misfit, 3 partial.
- **Examples**:
  - ex-001760: `Use version5 now.` -> `Use version five now.`
  - ex-007938: `A B-52 can carry a heavy load.` -> `A B fifty two can carry a heavy load.`
  - ex-000206: `Catch-22 and COVID-19 and F-16.` -> `Catch twenty two and COVID nineteen and F sixteen.`
- **Known exceptions** (7 rows labeled against the rule or an open decision):
  - lowercase letter after digit (3): ex-001822, ex-002874, ex-002875
  - number s suffix (1): ex-000976
  - roman after code edge (1): ex-002878

### I-24 Chemical formula

- **Statement**: A chemical formula is spoken as spelled element letters with the digit counts as cardinals.
- **Trigger**: `H2O`, `CO2`, `NaHCO3`, subscript digits; every capital group is an element symbol (L-23).
- **Output**: `H two O`, `C O two`.
- **Decided by**: T-17.
- **Coverage**: 10 rows (0.1%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-002772: `Water is H2O.` -> `Water is H two O.`
  - ex-007741: `Plants absorb CO2 and release oxygen.` -> `Plants absorb C O two and release oxygen.`
  - ex-000197: `Use paper A4 and vitamin B12 with H2O and MP3.` ->
    `Use paper A four and vitamin B twelve with H two O and M P three.`
- **Known exceptions**: none flagged.

## 4. Structured values

### I-25 Date

- **Statement**: A date is spoken as month name, ordinal day and year in the written order; a structurally valid
  month and day is a date even when the day does not exist (Q4, Q32, R3, R4, R5).
- **Trigger**: `Month d, yyyy`, `d Month yyyy`, `Mon. d`, `d/m/yyyy`, `d.m.yyyy`, `yyyy-mm-dd`, `yyyymmdd` with a date
  cue, `the 3rd of May`, weekday abbreviations, `Sept. 11`, `may 5`.
- **Cues**: T-03 to T-05; a month token in any case expands only next to a day or year number; a counted noun
  right after the number cancels the date (`May 5 people` "May, five people").
- **Output**: "March fifth, twenty twenty four"; day first: "the fifteenth of March"; ISO and compact dates read as
  natural dates, comma-less; the year by I-62, a two-digit year as written (`oh five`); a shape with no valid
  month/day order (`13/13/2024`) is read as numbers with the separators.
- **Decided by**: T-03, T-04, T-05, T-13.
- **Coverage**: 699 rows (7.1%); flagged: 2 conflict, 12 misfit, 0 partial.
- **Examples**:
  - ex-000639: `5 Mar.` -> `the fifth of March.`
  - ex-002487: `Sun. Mar. 5 is late.` -> `Sunday March fifth is late.`
  - ex-006283: `The hearing is set for 11/16 in the morning.` ->
    `The hearing is set for November sixteenth in the morning.`
- **Known exceptions** (7 rows labeled against the rule or an open decision):
  - column pause commas (2): ex-003899, ex-003900
  - hms time of day form (2): ex-008320, ex-008388
  - month abbrev edge (1): ex-001456

### I-26 Clock time

- **Statement**: `h:mm` is "h mm" with "oh" for a single zero, `:00` is "o'clock" up to 12 and "hundred" from 13,
  with A M and P M spelled and no conversion (Q17, R6).
- **Trigger**: `5:30`, `07:05`, `17:00`, `5 p.m.`, `2300 hours`, `6:03 PM EST`, `18:03Z`, `0000 UTC`, `12:00 noon`,
  `4.30 P. M.`, `UTC-08:00`.
- **Cues**: A time cue (`at`, `by`, `from`, am/pm, zone, `hours`) for a bare hour or 4 digits; `h.mm` is a time with
  am/pm or `at`.
- **Output**: Hours and minutes as cardinals; "o'clock" (also with a meridiem, but not for a colon-less hour); "hundred"
  for a 24-hour `:00`; `0000 UTC` "midnight U T C"; a four-digit time with a cue is military (`1530 hours` "fifteen
  thirty hours"); an ISO `T` is silent; `12:00 noon` "twelve noon"; `h:mm:ss` "h mm ss"; zones and `Z` ("Zulu") per
  L-12; offsets are signed hours (`UTC-08:00` "U T C minus eight hours"); an impossible value is read as numbers.
- **Also**: An hour-only Zulu (`19Z`) is "nineteen Zulu"; a day-and-time group `29/2100Z` reads "twenty nine slash
  twenty one hundred Zulu"; a minute offset `+5:30` is "plus five thirty".
- **Decided by**: T-01, T-03, T-06.
- **Coverage**: 391 rows (4.0%); flagged: 1 conflict, 24 misfit, 3 partial.
- **Examples**:
  - ex-000549: `He pointed at 00:00 again.` -> `He pointed at midnight again.`
  - ex-000855: `He left at 5 p.m. He left.` -> `He left at five P M. He left.`
  - ex-008088: `Flight 88 lands at 1:43PM local time.` -> `Flight eighty eight lands at one forty three P M local time.`
- **Known exceptions** (17 rows labeled against the rule or an open decision):
  - hms time of day form (6): ex-008100, ex-008101, ex-008102
  - abbrev period sentence end (5): ex-004972, ex-004973, ex-004974
  - clock seconds wording (3): ex-004096, ex-005259, ex-005349

### I-27 Duration

- **Statement**: A duration with unit letters is spoken as counted units joined by commas and "and" (Q35).
- **Trigger**: `5h 30m 15s`, `1 hr. 15 min.`, `00:03:42` after took or lasted, `5h30`, `5'30" per mile`.
- **Output**: Each unit expanded and pluralized; "and" before the last; a pair of non-time units (`5 lb 3 oz`) is
  two measures without "and" (I-31).
- **Also**: Fractional seconds read "point" and the digits; leading zero units of an elapsed stamp are dropped.
- **Decided by**: T-06, T-08, T-15.
- **Coverage**: 31 rows (0.3%); flagged: 1 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-008340: `Uptime is 1d 4h 2m now.` -> `Uptime is one day, four hours and two minutes now.`
  - ex-008144: `Cook it for 1h30m, then let it rest.` -> `Cook it for one hour and thirty minutes, then let it rest.`
  - ex-005547: `The train left at 9:05 and the trip took 2 h 15 min.` ->
    `The train left at nine oh five and the trip took two hours and fifteen minutes.`
- **Known exceptions**: none flagged.

### I-28 Year, century and abbreviated year

- **Statement**: A year is spoken the American way, a century as an ordinal, and an abbreviated year as written with
  no century added (Q11, Q20).
- **Trigger**: 4 digits with a year cue (I-10); `20th century`; `'05`; `1995-97`; `mid-1990s`.
- **Output**: I-62; `'05` "oh five"; `'00` "zero zero".
- **Decided by**: none (no competing idea).
- **Coverage**: 502 rows (5.1%); flagged: 0 conflict, 11 misfit, 0 partial.
- **Examples**:
  - ex-005808: `In '05 she graduated and moved to Boston.` -> `In oh five she graduated and moved to Boston.`
  - ex-005730: `She grew up in the 2000's, mostly in Texas.` -> `She grew up in the two thousands, mostly in Texas.`
  - ex-002287: `The form says 1/2/05.` -> `The form says January second oh five.`
- **Known exceptions** (5 rows labeled against the rule or an open decision):
  - one digit year end (3): ex-004615, ex-005002, ex-005003
  - approximator bare year number (1): ex-000281
  - bare year implicit context (1): ex-004522

### I-29 Currency

- **Statement**: Currency is spoken amount first then the currency name; dollars add "and ... cents"; old British
  money is spoken traditionally (Q25, R17).
- **Trigger**: `$5.50`, `€5`, `£4`, `5 USD`, `US$5`, `$10k`, `$5–$10`, `7s. 6d.`, `.50` as a price, `paid 8.45`.
- **Cues**: A price verb (paid, cost, price, fee, for) with no sign gives the short form; a euro sign makes
  European separators.
- **Output**: "five dollars and fifty cents"; sub-dollar "ninety nine cents"; pounds and euros short "five pounds
  fifty"; `paid 8.45` "eight forty five", with no currency invented; yen has no cents; a code is its currency name
  (L-06); a range or magnitude says the unit once at the end (Q34); three or more decimals are a decimal plus the
  name; `7s. 6d.`, `2/6` and `30s.` are shillings and pence; exactly one is singular.
- **Also**: `5l. 10s.` pounds beside shillings, `0d.` is dropped, `1/2d.` is "a halfpenny", `$5 USD` says the currency
  once, `$12 or $13` says the unit once, a lone `8d.` is "eight pence".
- **Decided by**: T-05, T-08, T-15.
- **Coverage**: 454 rows (4.6%); flagged: 8 conflict, 8 misfit, 0 partial.
- **Examples**:
  - ex-006836: `Only $5!!!` -> `Only five dollars!!!`
  - ex-001113: `The ticket costs 5$ at the door.` -> `The ticket costs five dollars at the door.`
  - ex-000421: `He pointed at $3B again.` -> `He pointed at three billion dollars again.`
- **Known exceptions** (4 rows labeled against the rule or an open decision):
  - bare money context (3): ex-004979, ex-005016, ex-005017
  - comma round hundred (1): ex-005575

### I-30 Percent and per mille

- **Statement**: `%` is "percent", `‰` is "per mille" and `bps` is "basis points".
- **Trigger**: A number followed by `%`, `percent`, `per cent`, `‰`, `bps`.
- **Output**: Number then the word; a range says it once at the end.
- **Decided by**: T-15.
- **Coverage**: 234 rows (2.4%); flagged: 1 conflict, 3 misfit, 0 partial.
- **Examples**:
  - ex-000446: `She wrote % on the sign.` -> `She wrote percent on the sign.`
  - ex-006681: `It was a 100% increase, then 1,000% more.` ->
    `It was a one hundred percent increase, then one thousand percent more.`
  - ex-003654: `.MONDAY...Rain. Highs in the mid 60s. Chance of rain near 100 percent.` ->
    `.MONDAY...Rain. Highs in the mid sixties. Chance of rain near one hundred percent.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - number unit hyphen dropped (1): ex-004143

### I-31 Measure

- **Statement**: A number followed by a unit is spoken with the unit's name, singular or plural by I-11 (Q21).
- **Trigger**: Number and a symbol or abbreviation of L-05 (`km`, `ft.`, `kg`, `mph`, `°C`, `5'10"`, `m²`, `µg/m³`,
  `KB`, `GiB`, `kt`); a bare unit with no number.
- **Output**: Number per I-43, unit per L-05 (compound units "per", "squared", "cubic"); a temperature says
  "degrees"; feet and inches "five foot ten"; a range says the unit once at the end (`65° to 68° F`); `per kg` is
  singular; a bare unit is expanded too.
- **Decided by**: T-08, T-10, T-15.
- **Coverage**: 1002 rows (10.2%); flagged: 9 conflict, 22 misfit, 4 partial.
- **Examples**:
  - ex-001214: `The limit is five kg.` -> `The limit is five kilograms.`
  - ex-001193: `The force was 5 N, no more.` -> `The force was five newtons, no more.`
  - ex-005855: `The furnace was set to 2000°F for the test.` ->
    `The furnace was set to two thousand degrees Fahrenheit for the test.`
- **Known exceptions** (6 rows labeled against the rule or an open decision):
  - bare unit before noun (1): ex-000047
  - unit before adjective (1): ex-001296
  - round hundred with comma (1): ex-001323

### I-32 Magnitude suffix

- **Statement**: A letter suffix after a number multiplies it: K is thousand, M million, B billion; K names are kept
  (R1, R2, Q28).
- **Trigger**: `10K`, `1.5k`, `2.7M`, `25m`, `$3k`, `128K tokens`, `4K display`, `5K race`, `64K cache`.
- **Output**: `10K users` "ten thousand users"; `1.5k` "fifteen hundred", `1.25k` "twelve hundred fifty" (a value
  from 1100 to 9999 is said in hundreds, any other in thousands); M and B with "point"; a name on L-18 keeps the
  letter (`5K race` "five K", `4K display` "four K", `64K cache` "sixty four K", `401k` "four oh one K").
- **Also**: `MM` and `bn` are million and billion; an `X` after `$5` is spelled.
- **Decided by**: T-08, T-15.
- **Coverage**: 106 rows (1.1%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-005969: `She saved 3k for the trip.` -> `She saved three thousand for the trip.`
  - ex-000518: `The city has 10m people and 3M users.` -> `The city has ten million people and three million users.`
  - ex-008827: `The firm raised £5m and later £2bn.` ->
    `The firm raised five million pounds and later two billion pounds.`
- **Known exceptions**: none flagged.

### I-33 Fraction

- **Statement**: A fraction is spoken by name when its denominator is on the list of named denominators (L-14) and with
  "over" otherwise; a mixed number joins with "and" (Q10, R18).
- **Trigger**: `3/4`, `1 1/2`, `½`, `5/16`, `22/7`, `5/2`, `1/100`, `1/1000`.
- **Output**: "three quarters", "one and a half", "five sixteenths", "one hundredth"; a numerator of 20 or more reads
  "over" (`22/7` "twenty two over seven"); improper fractions below that are named ("five halves"); "of a" before a
  cooking volume unit (`one half of a cup`), none before inch or mile.
- **Decided by**: T-05.
- **Coverage**: 293 rows (3.0%); flagged: 2 conflict, 12 misfit, 0 partial.
- **Examples**:
  - ex-004933: `⅓ cup molasses` -> `one third of a cup molasses`
  - ex-006219: `Use 3⁄4 teaspoon of baking soda.` -> `Use three quarters of a teaspoon of baking soda.`
  - ex-008089: `Come by at 7½ and bring cash.` -> `Come by at seven and a half and bring cash.`
- **Known exceptions** (10 rows labeled against the rule or an open decision):
  - fraction of a unit (4): ex-006246, ex-006247, ex-006251
  - won fraction of the (2): ex-002380, ex-002381
  - hyphen as fraction (2): ex-004635, ex-004636

### I-34 Range

- **Statement**: Two numbers or names joined by a dash or en dash are a range; "through" for contiguous sets, "to"
  for months and quantities, "and" after `between`, a list for a chain (Q12, R13).
- **Trigger**: `9–5`, `10-20`, `Mon-Fri`, `1990-1999`, `5-10 minute`, `$5–$10`, `between 5-10`, `steps 1-2-3`,
  `a-b`.
- **Output**: "through" for pages, lines, grades, weekdays and citations; "to" otherwise (months, quantities,
  years); `between 5-10` "between five and ten"; `steps 1-2-3` "steps one, two, three"; a unit once at the end
  (Q34), a percent range once; a year range reads both years.
- **Also**: A slash year pair (`2024/25`) and an ellipsis between numbers (`1…5`) read "to"; `between 8 to 10` is
  "between eight and ten".
- **Decided by**: T-04.
- **Coverage**: 305 rows (3.1%); flagged: 2 conflict, 11 misfit, 0 partial.
- **Examples**:
  - ex-000684: `I saw a–b in the notes.` -> `I saw a to b in the notes.`
  - ex-001478: `She counted 1,23–5 in total.` -> `She counted one comma two three to five in total.`
  - ex-001477: `Try 1–2D views of the scene.` -> `Try one to two D views of the scene.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - leading point zero (1): ex-001483

### I-35 Ratio, odds, scale and resolution

- **Statement**: Two numbers joined by `:`, `/`, `-` or `x` after a ratio, odds, scale, mix or screen cue are spoken
  "to" or "by" (Q24).
- **Trigger**: `16:9`, `3:2`, `3:2:1 mix`, `5/2 to win`, `1:50 scale`, `1920x1080`, `50/1 odds`, `2x4`.
- **Output**: "to" for a ratio, odds, scale or mix; "by" for a size or resolution, each side a cardinal or a pair
  reading (I-61); a three-term ratio reads "to ... to".
- **Decided by**: T-05, T-06, T-07.
- **Coverage**: 62 rows (0.6%); flagged: 0 conflict, 2 misfit, 0 partial.
- **Examples**:
  - ex-001724: `Draw a 5x5 grid.` -> `Draw a five by five grid.`
  - ex-008681: `She drives a 4x4 in the snow.` -> `She drives a four by four in the snow.`
  - ex-005467: `The ratio of positives to negatives is 1:20.` -> `The ratio of positives to negatives is one to twenty.`
- **Known exceptions** (2 rows labeled against the rule or an open decision):
  - x between numbers by vs times (1): ex-005453
  - idiom 24x7 vs dimension (1): ex-006115

### I-36 Score and record

- **Statement**: Two numbers after a score verb or sports noun are spoken "to"; a record or tally says "and"
  (Q24).
- **Trigger**: `won 4-2`, `102-98`, `2:1`, `7-2 record`, `3-5 start`, `10-10 at halftime`, `0-0`.
- **Output**: "four to two"; a record "seven and two"; a tie "zero zero" for `0-0`.
- **Decided by**: T-04, T-05, T-06.
- **Coverage**: 43 rows (0.4%); flagged: 0 conflict, 1 misfit, 1 partial.
- **Examples**:
  - ex-001535: `She won 3-2` -> `She won three to two`
  - ex-006400: `The team's record is 10-2.` -> `The team's record is ten and two.`
  - ex-001494: `The final score was 5-3 in overtime.` -> `The final score was five to three in overtime.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - tennis set scores (1): ex-006396

### I-37 Count pair and idioms

- **Statement**: Two numbers that count something are spoken "of", "out of" or "over"; fixed idioms drop the
  connector (Q24, L-17).
- **Trigger**: `3/4 jobs passed`, `5/5 overall`, `Slide 3/10`, `120/80`, `24/7`, `9/11 attacks`, `50/50`, `70/30`.
- **Cues**: A counter noun (page, step, file, slide) gives "of"; a rating or counted success noun gives "out of"; a
  blood-pressure noun gives "over"; an idiom on L-17 is read as two numbers.
- **Output**: "three out of four", "slide three of ten", "one twenty over eighty", "twenty four seven".
- **Decided by**: T-05, T-07.
- **Coverage**: 95 rows (1.0%); flagged: 5 conflict, 3 misfit, 0 partial.
- **Examples**:
  - ex-006362: `Score: 7/10.` -> `Score: seven out of ten.`
  - ex-006344: `See page 3/10 for the diagram.` -> `See page three of ten for the diagram.`
  - ex-006116: `The support desk answers 24/7 during launch week.` ->
    `The support desk answers twenty four seven during launch week.`
- **Known exceptions** (3 rows labeled against the rule or an open decision):
  - slash usage of capacity (1): ex-005507
  - blood pressure no noun (1): ex-006390
  - emoticon D word (1): ex-006841

### I-38 Coordinates and angles

- **Statement**: A degrees-minutes-seconds or decimal-degree coordinate is spoken with "degrees", "minutes",
  "seconds" and the direction word.
- **Trigger**: `36° 15′ 20″ N`, `40.7128° N`, `23.1N 49.8W`, `Lat. 5° 14' N`.
- **Output**: Counts per I-43, unit words, `N` "North".
- **Decided by**: none (no competing idea).
- **Coverage**: 31 rows (0.3%); flagged: 1 conflict, 1 misfit, 3 partial.
- **Examples**:
  - ex-008664: `Head N 45° E for two miles.` -> `Head north forty five degrees east for two miles.`
  - ex-008666: `The sun sat 23°30′ above the horizon.` ->
    `The sun sat twenty three degrees thirty minutes above the horizon.`
  - ex-008673: `The camp is at lat. 24° 24' S. in the survey.` ->
    `The camp is at latitude twenty four degrees twenty four minutes south in the survey.`
- **Known exceptions**: none flagged.

### I-39 Citation and legal reference

- **Statement**: A citation is spoken as written, in order: numbers as cardinals or pairs, punctuation silent (Q15).
- **Trigger**: `John 3:16`, `5 U.S.C. 804(2)`, `410 U.S. 113`, `Sec. 424.502`, `91 FR 10545`, `123 F.3d 456`.
- **Output**: Each number by I-59 or I-61, letters by I-65, a dotted section number with "point".
- **Decided by**: T-03, T-06.
- **Coverage**: 83 rows (0.8%); flagged: 0 conflict, 5 misfit, 2 partial.
- **Examples**:
  - ex-009701: `The verse is Psalm 23:4.` -> `The verse is Psalm twenty three four.`
  - ex-006907: `Rev. 21:4 promises comfort.` -> `Revelation twenty one four promises comfort.`
  - ex-009551: `The rule in 14 C.F.R. 91.103 requires preflight action.` ->
    `The rule in fourteen C F R ninety one point one oh three requires preflight action.`
- **Known exceptions** (2 rows labeled against the rule or an open decision):
  - number unit hyphen dropped (1): ex-004228
  - citation range wording (1): ex-004300

### I-40 Ordinal

- **Statement**: A numeric ordinal (`2nd`) is spoken as its ordinal word, whatever suffix is written.
- **Trigger**: `1st`, `22d`, `the 3rd of`, `0th`, `11st`, `01st`.
- **Output**: I-63; the value decides, not the suffix.
- **Decided by**: none (no competing idea).
- **Coverage**: 288 rows (2.9%); flagged: 2 conflict, 5 misfit, 1 partial.
- **Examples**:
  - ex-006056: `Was she 2nd?` -> `Was she second?`
  - ex-008242: `Payments land on the 1st, 11th, 21st, and 31st.` ->
    `Payments land on the first, eleventh, twenty first, and thirty first.`
  - ex-004406: `The next day, 7th December, they stopped for a quarter of an hour at Green River station.` ->
    `The next day, the seventh of December, they stopped for a quarter of an hour at Green River station.`
- **Known exceptions** (3 rows labeled against the rule or an open decision):
  - leading zero ordinal (2): ex-000355, ex-000958
  - hyphen compound kept (1): ex-009643

### I-41 Roman numeral

- **Statement**: A Roman numeral is read only in a clear context: after a head word or series name as a cardinal,
  after a time noun with "the" as an ordinal; with no clear context it stays letters (Q6, R7).
- **Trigger**: `Chapter XIV`, `Super Bowl XCIX`, `World War II`, `Type II`, `Apollo XI`, `Rocky II`, `page vi`, `the XIV
  century`.
- **Cues**: A head word or series name (L-10, L-16); case does not matter after a head word; a single letter C, D,
  L, M stays a letter; garment sizes stay letters (`size XL` "size X L"); after a letter-digit id the numeral is a
  number with a spoken dash (`SCP-045-IV`); `the` plus a numeral plus `century` or `Games` is an ordinal ("the
  fourteenth century"); only WWI and WWII expand.
- **Output**: A cardinal (`Chapter fourteen`); an ordinal for the time-noun case; letters otherwise (I-65).
- **Also**: A Roman year after `Copyright`, `Established` or `reads`, clock-face numerals and a numeral before a book
  name (`II Kings` "Second Kings") are numbers or ordinals; a letter after a numeral (`Ia`) is spelled.
- **Decided by**: T-09.
- **Coverage**: 316 rows (3.2%); flagged: 1 conflict, 15 misfit, 1 partial.
- **Examples**:
  - ex-003527: `It launched from Operations and Support Building II at Kennedy Space Center in Florida.` ->
    `It launched from Operations and Support Building two at Kennedy Space Center in Florida.`
  - ex-000092: `Take Vitamin C, Type D, Level V, Chapter I, Malcolm X and Generation X.` ->
    `Take Vitamin C, Type D, Level five, Chapter one, Malcolm X and Generation X.`
  - ex-009559: `Art. I, § 8 gives Congress the power to tax.` ->
    `Article one, section eight gives Congress the power to tax.`
- **Known exceptions** (11 rows labeled against the rule or an open decision):
  - super bowl lone roman (4): ex-000095, ex-001948, ex-001959
  - world war numeral case (2): ex-007801, ex-007803
  - world war number case (1): ex-001941

### I-42 Regnal numeral

- **Statement**: A Roman numeral after a ruler's, pope's or person's name is an ordinal with "the" (R7).
- **Trigger**: `Henry VIII`, `Pope John Paul II`, `Elizabeth II`, `Henry Ford II`.
- **Cues**: A name or title (L-16) before it; the numeral is an initial before a capitalized word (`Henry V. Smith`)
  and regnal at a clause end (`wrote Henry V.`).
- **Output**: "Henry the eighth"; ordinal by I-63.
- **Decided by**: T-09.
- **Coverage**: 137 rows (1.4%); flagged: 1 conflict, 3 misfit, 2 partial.
- **Examples**:
  - ex-002083: `Henry VIII's` -> `Henry the eighth's`
  - ex-001983: `Pope John Paul II and Pope John XXIII` -> `Pope John Paul the second and Pope John the twenty third`
  - ex-001995: `King of the Large Old Hill II and the Kings Zog II` ->
    `King of the Large Old Hill the second and the Kings Zog the second`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - hyphen compound kept (1): ex-007870

### I-43 Plain numbers

- **Statement**: A number with no other cue is a cardinal; a decimal point is "point"; a leading minus is "minus";
  thousands separators are ignored; a leading zero and an identifier of 5 or more digits are read digit by digit
  (Q5, Q14, Q19, R16).
- **Trigger**: `42`, `1,234`, `3.14`, `.5`, `-5`, `000123`, `100000`, `5 million`, `1,23`, `1_000`.
- **Output**: I-59, I-64, I-60; a magnitude word is kept; a comma that is not a thousands separator is "comma"
  between groups.
- **Also**: Space-grouped digits (`76 483 522`) are one number; a typo `6, 000` keeps the comma and space.
- **Decided by**: T-03, T-15.
- **Coverage**: 1240 rows (12.6%); flagged: 6 conflict, 42 misfit, 4 partial.
- **Examples**:
  - ex-000851: `Item 5.` -> `Item five.`
  - ex-008333: `We leave at a quarter to 5.` -> `We leave at a quarter to five.`
  - ex-009805: `I will be there 'til 9 and no later.` -> `I will be there 'til nine and no later.`
- **Known exceptions** (20 rows labeled against the rule or an open decision):
  - leading point zero (4): ex-000318, ex-000324, ex-000923
  - round hundred no cue (3): ex-001066, ex-001068, ex-001077
  - number unit hyphen dropped (3): ex-004166, ex-004167, ex-004217

### I-44 Math, exponents and operators

- **Statement**: Operators between operands are spoken as words, and scientific notation reads "times ten to the"
  (R18, R19).
- **Trigger**: `5 - 3 = 2`, `a=b`, `3 * -2`, `2 ** 10`, `x^2`, `10^8`, `3e-4`, `1e5`, `x/y`, `O(n^2)`, `<`, `>`, `+-`.
- **Cues**: Spaces around `-`; operands on both sides; a calculation verb (`Evaluate 9-5`) makes a glued dash
  "minus".
- **Output**: Operator words (L-07); `±` "plus or minus"; `10^8` "ten to the eighth"; `3e-4` "three times ten to
  the minus fourth"; `x/y` "x over y".
- **Also**: `f(x)` "f of x", `5!` "five factorial", a negative exponent `10^-3` "ten to the minus three", superscripts
  "cubed" and "to the sixth", big-O `O(n)` "O of n", an en dash as minus, a trailing `5-` "five minus".
- **Decided by**: T-04, T-07, T-12, T-15.
- **Coverage**: 208 rows (2.1%); flagged: 1 conflict, 9 misfit, 0 partial.
- **Examples**:
  - ex-006598: `Pair A+B with C+D.` -> `Pair A plus B with C plus D.`
  - ex-005993: `The total was 12 + 3 = 15.` -> `The total was twelve plus three equals fifteen.`
  - ex-006597: `Add 1000000 + 1 to overflow it.` -> `Add one million plus one to overflow it.`
- **Known exceptions** (4 rows labeled against the rule or an open decision):
  - exponent power suffix (3): ex-006103, ex-006104, ex-006111
  - exponent power word (1): ex-003880

### I-45 Times sign

- **Statement**: `x` or `×` after a number is "times" for a multiple and "by" between measures.
- **Trigger**: `10x`, `2x speed`, `5 cats x 3`, `3 x 4 = 12`, `3ft × 4ft`.
- **Cues**: A counted noun or a bare number before `x`, or `x` before `=`, means "times"; a unit, size noun or
  dimension means "by"; a fixed idiom (`24x7`) drops the connector.
- **Output**: "times" or "by".
- **Decided by**: T-07.
- **Coverage**: 69 rows (0.7%); flagged: 1 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-006727: `Repeat it 3x.` -> `Repeat it three times.`
  - ex-001895: `Trim it to 10 × 20 cm.` -> `Trim it to ten by twenty centimeters.`
  - ex-000525: `5x5 and 1920x1080 and 10 × 20.` -> `five by five and nineteen twenty by ten eighty and ten by twenty.`
- **Known exceptions**: none flagged.

## 5. Words

### I-46 Titles and position abbreviations

- **Statement**: A listed title or position abbreviation is expanded to its word, the form depending on position
  (Q31).
- **Trigger**: `Dr.`, `Mr`, `Ms.`, `Prof.`, `Jr.`, `St.`, `Co.`, `Inc.`, `vs.`, `sq. ft.`, `Sec.`, `No.`, weekdays,
  months.
- **Cues**: I-13.
- **Output**: `Doctor`, `Mister`, `Miz`, `Professor`, `Junior`, `versus`, `Incorporated`; the abbreviation period is
  absorbed, a sentence period is kept.
- **Also**: `Cir.`, `Rep.`, `Hon.`, `Nos.` are on L-04; a doubled abbreviation (`Sec. Sec.`) is plural; `Rev.` before a
  bare count stays.
- **Decided by**: T-10.
- **Coverage**: 815 rows (8.3%); flagged: 9 conflict, 17 misfit, 2 partial.
- **Examples**:
  - ex-003073: `Mr Smith` -> `Mister Smith`
  - ex-007169: `Msgr. Kelly asked Mr. Fox, Mrs. Fox, and Ms. Fox to wait.` ->
    `Monsignor Kelly asked Mister Fox, Missus Fox, and Miz Fox to wait.`
  - ex-006903: `Sr. engineers earn more than jr. engineers.` -> `Senior engineers earn more than junior engineers.`
- **Known exceptions** (8 rows labeled against the rule or an open decision):
  - st between names (2): ex-000022, ex-000023
  - clock seconds wording (1): ex-003968
  - number unit hyphen dropped (1): ex-004188

### I-47 Latin and reference abbreviations

- **Statement**: A Latin or reference abbreviation is expanded from a list (R8).
- **Trigger**: `e.g.`, `i.e.`, `cf.`, `a.k.a.`, `etc.`, `&c.`, `viz.`, `et al.`.
- **Output**: "for example", "that is", "compare", "also known as", "et cetera".
- **Decided by**: T-10.
- **Coverage**: 98 rows (1.0%); flagged: 2 conflict, 3 misfit, 1 partial.
- **Examples**:
  - ex-004858: `Wo, See Yup, &c.` -> `Wo, See Yup, et cetera.`
  - ex-007104: `Pots, pans, &c., were sold at the market.` -> `Pots, pans, et cetera, were sold at the market.`
  - ex-009575: `Jones, op. cit., p. 12.` -> `Jones, op cit, page twelve.`
- **Known exceptions** (2 rows labeled against the rule or an open decision):
  - viz abbreviation (2): ex-002469, ex-003301

### I-48 Chat abbreviations and text-speak

- **Statement**: A chat abbreviation is spelled letter by letter in every case; text-speak words expand (Q6, R9).
- **Trigger**: `imo`, `fwiw`, `brb`, `lol`, `tl;dr`, `omg`; `gr8`, `4u`, `l8r`, `B4`.
- **Output**: "I M O", "B R B", "L O L"; text-speak "great", "for you".
- **Decided by**: T-10.
- **Coverage**: 96 rows (1.0%); flagged: 1 conflict, 0 misfit, 1 partial.
- **Examples**:
  - ex-009751: `Text me B4 you leave.` -> `Text me before you leave.`
  - ex-002202: `I think so, fwiw.` -> `I think so, F W I W.`
  - ex-002205: `Afaik it is done, afaict too, iirc.` -> `A F A I K it is done, A F A I C T too, I I R C.`
- **Known exceptions**: none flagged.

### I-49 Acronym or initialism

- **Statement**: Curated lists say an acronym as a word, as letters or in an established form; an unknown one is a
  word if it passes the fallback test and is spelled otherwise (Q3, Q6, R10).
- **Trigger**: 2 or more capitals, dotted initials (`U.S.A.`, `Ph.D.`), mixed case such as `PhD`, `iOS`.
- **Output**: A word from L-01 (`NASA`, `PIN`); an established form (`JSON` "jay-son", `IEEE` "I triple E", `JPEG`
  "jay-peg", `SaaS` "sass", `kubectl` "cube control", `OK` "okay"); letters from L-02 (`FBI` "F B
  I"); `WWI`, `WWII` expand. Fallback for an unknown all-capital token of 3 to 5 letters: a word if it has a vowel
  (A, E, I, O, U) and no run of three consonants, otherwise spelled; 2 letters are spelled.
- **Decided by**: T-08, T-09, T-10.
- **Coverage**: 1343 rows (13.7%); flagged: 11 conflict, 63 misfit, 4 partial.
- **Examples**:
  - ex-007510: `She sells a SaaS product.` -> `She sells a sass product.`
  - ex-000037: `She holds a Ph.D. in physics.` -> `She holds a P H D in physics.`
  - ex-007064: `George W. Bush spoke after Harry S. Truman's museum opened.` ->
    `George W Bush spoke after Harry S Truman's museum opened.`
- **Known exceptions** (22 rows labeled against the rule or an open decision):
  - plural initialism form (7): ex-002726, ex-003377, ex-003378
  - ww1 ww2 digit forms (4): ex-002191, ex-002196, ex-002590
  - roman after code edge (2): ex-002877, ex-002980

### I-50 Letter compound and slash

- **Statement**: `/` between words is "or"; between curated letter compounds it is dropped or says "and"; other pairs
  say "slash" (Q16).
- **Trigger**: `he/she`, `TCP/IP`, `A/B`, `I/O`, `N/A`, `US/UK`, `and/or`, `Q&A`, `TL;DR`, `w/o`.
- **Output**: "he or she", "T C P I P", "not applicable", "U S slash U K"; `and/or` "and or"; `Q&A` "Q and A".
- **Decided by**: T-12, T-14.
- **Coverage**: 110 rows (1.1%); flagged: 2 conflict, 7 misfit, 1 partial.
- **Examples**:
  - ex-006435: `Salary: N/A` -> `Salary: not applicable`
  - ex-006440: `Check the I/O errors in the log.` -> `Check the I O errors in the log.`
  - ex-008026: `S/N 00417 is on the back panel.` -> `Serial number zero zero four one seven is on the back panel.`
- **Known exceptions** (2 rows labeled against the rule or an open decision):
  - slash in institution name (2): ex-003463, ex-003561

### I-51 Places

- **Statement**: A state or territory code after a city and compass letters expand; `D C` is spelled (Q22).
- **Trigger**: `Portland, OR`, `Virginia City, M.T.`, `Washington, DC`, `Main St NW`, `E. S. E.` bearings, `Hwy 1 N`.
- **Output**: State names (L-08), compass words; `D C` spelled.
- **Decided by**: T-08.
- **Coverage**: 200 rows (2.0%); flagged: 6 conflict, 2 misfit, 0 partial.
- **Examples**:
  - ex-007301: `Omaha, NE has a big zoo.` -> `Omaha, Nebraska has a big zoo.`
  - ex-007307: `Offices are in Austin, TX; Denver, CO; and Salem, OR.` ->
    `Offices are in Austin, Texas; Denver, Colorado; and Salem, Oregon.`
  - ex-007252: `Write to Vancouver, BC V6B 1A1 for details.` ->
    `Write to Vancouver, British Columbia V six B one A one for details.`
- **Known exceptions** (2 rows labeled against the rule or an open decision):
  - slash in institution name (1): ex-003615
  - zone trailing hyphen (1): ex-003719

### I-52 Addresses

- **Statement**: In an address street types and unit words expand, a ZIP code is read by the zero rule and a house
  number is an identifier (Q22, R25).
- **Trigger**: `Main St`, `Pine Dr.`, `Apt. 4B`, `Ste. 12`, `Seattle, WA 98101`, `1200 Pennsylvania Ave. NW`.
- **Output**: Street types and unit words per L-08; ZIP by I-60 ("nine oh two one oh"); house numbers by I-61.
- **Decided by**: T-10.
- **Coverage**: 185 rows (1.9%); flagged: 8 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-002467: `Walk down Elm Ln. today.` -> `Walk down Elm Lane today.`
  - ex-007281: `Her office is in Fresno, CA 93721.` -> `Her office is in Fresno, California nine three seven two one.`
  - ex-007226: `The lab is on the 3rd Fl. of the east wing.` -> `The lab is on the third floor of the east wing.`
- **Known exceptions**: none flagged.

### I-53 Symbol table

- **Statement**: A lone symbol is spoken by a table that depends on its neighbors (Q9).
- **Trigger**: `&`, `@`, `~`, `≈`, `±`, `!=`, `&&`, `||`, `%d`, `+`, `=`, `/`, `\`, `->`, `C#`.
- **Output**: L-07 entries: `&` "and", `~10` "about" or "approximately", `!=` "is not equal to", `≈` "approximately",
  `C#` "C sharp"; a symbol named as a character (`the & key`) is spoken by name.
- **Also**: L-07 also holds `√` "square root of", `♭` "flat", `=>` "implies", `≈` between operands "is approximately",
  `#!` "hash bang", `~` before a version "tilde" and `*` as an item separator ";".
- **Decided by**: T-12, T-14.
- **Coverage**: 439 rows (4.5%); flagged: 13 conflict, 11 misfit, 3 partial.
- **Examples**:
  - ex-000145: `(+) and a +b` -> `plus and a plus b`
  - ex-000119: `I saw §§ 5 in the notes.` -> `I saw sections five in the notes.`
  - ex-001802: `The footer says © 2025 and nothing more.` ->
    `The footer says copyright twenty twenty five and nothing more.`
- **Known exceptions** (2 rows labeled against the rule or an open decision):
  - handle hyphen (1): ex-005420
  - arrow symbol word (1): ex-009321

### I-54 `#` sign

- **Statement**: `#` is "hashtag" on a tag, "number" before an identifier number, "pound" for a preprocessor
  directive or hex color and "hash" in a URL fragment (Q30, R21).
- **Trigger**: `#5`, `#sunset`, `#2026 challenge`, `20#`, `press #`, `#include`, `#ff8800`, `page.html#intro`.
- **Output**: As stated; `#2026 challenge` "hashtag twenty twenty six challenge"; `#include` "pound include";
  `#ff8800` "pound F F eight eight zero zero"; `Item #: 5` "Item number: five"; `C#` is "C sharp".
- **Decided by**: T-12.
- **Coverage**: 96 rows (1.0%); flagged: 1 conflict, 4 misfit, 0 partial.
- **Examples**:
  - ex-001809: `Item # Title` -> `Item number Title`
  - ex-006146: `Item # 5 is out of stock.` -> `Item number five is out of stock.`
  - ex-001572: `Open item #1-3 first.` -> `Open item number one dash three first.`
- **Known exceptions** (2 rows labeled against the rule or an open decision):
  - line start hash space (2): ex-001808, ex-001810

### I-55 Plural of letters and numbers

- **Statement**: A plural of an initialism is its letters plus `s` in the form the phonemizer reads correctly; a
  plural of a number is the plural of its reading, a decade being the plural of a year (R9).
- **Trigger**: `CSPs`, `PhDs`, `CEOs`, `5s`, `90s`, `'90s`, `1990s`, `00s`, `1995s`.
- **Output**: "C S P's" (the majority form; the form is chosen by testing the phonemizer), "P H D's"; "fives",
  "nineties", "nineteen nineties", "two thousands"; word acronyms keep the plain suffix (`NASAs`).
- **Decided by**: T-08, T-16.
- **Coverage**: 231 rows (2.4%); flagged: 1 conflict, 22 misfit, 2 partial.
- **Examples**:
  - ex-009524: `The ’60’s were loud.` -> `The sixties were loud.`
  - ex-002718: `We saw three UFOs.` -> `We saw three U F O's.`
  - ex-005730: `She grew up in the 2000's, mostly in Texas.` -> `She grew up in the two thousands, mostly in Texas.`
- **Known exceptions** (8 rows labeled against the rule or an open decision):
  - number s suffix (4): ex-000378, ex-000972, ex-000975
  - plural initialism form (3): ex-003627, ex-003638, ex-009808
  - year apostrophe s before noun (1): ex-008268

### I-56 Possessive of letters and numbers

- **Statement**: A possessive of an initialism is its letters plus `'s`; a possessive of a word acronym is the word
  plus `'s`.
- **Trigger**: `FBI's`, `CEOs'`, `NASA's`, `3's`.
- **Output**: "F B I's", "C E O's", "NASA's".
- **Decided by**: T-16.
- **Coverage**: 49 rows (0.5%); flagged: 0 conflict, 4 misfit, 0 partial.
- **Examples**:
  - ex-001040: `Check the 2134's total.` -> `Check the two thousand one hundred thirty four's total.`
  - ex-007549: `The USA's roster is set.` -> `The U S A's roster is set.`
  - ex-001033: `It was the best summer in 1989's.` -> `It was the best summer in nineteen eighty nine's.`
- **Known exceptions** (2 rows labeled against the rule or an open decision):
  - bare three digit no cue (2): ex-000289, ex-001039

### I-57 Hyphen speaking

- **Statement**: A prefix hyphen, a letter-digit hyphen and a letter-letter hyphen are silent; a hyphen between digit
  groups, inside a URL, path or file name is "dash"; a standalone `--` is "dash dash" (Q1, Q27, R14).
- **Trigger**: `-` in `pre-SCP`, `CPU-bound`, `ex-FBI`, `B-52`, `CC-BY`, `win-x64`, `12-year-old`, `pre-`,
  `my-site.dev`, `--`, `093--7`.
- **Cues**: Inside I-16, I-17 or between two digit groups: "dash"; a prefix, a compound, letter-digit or
  letter-letter: silent; a dangling hyphen (`pre- and post-`) is silent; a doubled hyphen inside a code is one
  hyphen; a number-unit compound keeps its written hyphens (spoken the same either way).
- **Output**: "dash", "dash dash" or nothing; `---` is "dash dash dash"; a hyphen between ordinary words is
  unchanged.
- **Decided by**: T-11.
- **Coverage**: 414 rows (4.2%); flagged: 13 conflict, 28 misfit, 2 partial.
- **Examples**:
  - ex-002897: `The prefix pre- is short.` -> `The prefix pre is short.`
  - ex-005074: `The speech-cli command-line tool and an Avalonia demo application` ->
    `The speech C L I command-line tool and an Avalonia demo application`
  - ex-000202: `Test SCP-093-T2 now.` -> `Test S C P zero nine three T two now.`
- **Known exceptions** (2 rows labeled against the rule or an open decision):
  - zone trailing hyphen (1): ex-003720
  - spelled number hyphen (1): ex-003817

### I-58 Shouted text

- **Statement**: An all-capital run is normalized like ordinary text, but its ordinary words stay words and the words
  that replace numbers stay lower case.
- **Trigger**: Runs of capitals: `RUN THE CLI NOW`, `CHAPTER XIV.`, `SHIP TO: 123 MAIN ST`.
- **Cues**: A run with ordinary words (including vowel-less ones such as BY, WHY, L-15) is shouted; ambiguous
  listed words (AM, IT, US, WHO) stay words in it unless a number, `the` or a preposition precedes; unambiguous
  listed ones (FBI) are still spelled.
- **Output**: Numbers and abbreviations expand (`NOVEMBER twenty twenty six`, `WORLD WAR two`).
- **Decided by**: T-08, T-10.
- **Coverage**: 153 rows (1.6%); flagged: 3 conflict, 6 misfit, 5 partial.
- **Examples**:
  - ex-003697: `WIND (MPH)` -> `WIND (miles per hour)`
  - ex-003648: `.REST OF THIS AFTERNOON...Partly sunny with a 20 percent chance of rain.` ->
    `.REST OF THIS AFTERNOON...Partly sunny with a twenty percent chance of rain.`
  - ex-007703: `THE SHOW STARTS AT 9 AM.` -> `THE SHOW STARTS AT nine A M.`
- **Known exceptions** (6 rows labeled against the rule or an open decision):
  - zulu military time (2): ex-003685, ex-003686
  - bare year implicit context (1): ex-003703
  - legend hyphen vs bullet (1): ex-003705

## 6. Verbalizers

### I-59 Cardinal

- **Statement**: A whole number is its cardinal words in American style, with no "and".
- **Output**: `1234` "one thousand two hundred thirty four"; `0` "zero"; `1000` "one thousand".
- **Decided by**: T-01.
- **Coverage**: 5023 rows (51.2%); flagged: 53 conflict, 136 misfit, 13 partial.
- **Examples**:
  - ex-004688: `And he ranked A 1, too.` -> `And he ranked A one, too.`
  - ex-006725: `She drives a 4x4.` -> `She drives a four by four.`
  - ex-006973: `The proof is on p. 9.` -> `The proof is on page nine.`
- **Known exceptions**: none flagged.

### I-60 Digit by digit and the zero rule

- **Statement**: Digits are spoken one at a time, and the zero rule applies everywhere digits are spoken singly: a
  single zero among other digits is "oh" (also at the start of a phone group), a zero that starts the whole number or
  version component, a repeated zero and a zero standing alone are "zero" (Q8b, R25).
- **Trigger**: Identifiers of 5 or more digits, phone and ZIP groups, IP octets, hex and hash strings, leading-zero
  numbers.
- **Output**: `90210` "nine oh two one oh"; `62704-1234` "six two seven oh four dash one two three four"; `3007`
  "three zero zero seven"; `04` "zero four"; `0199` in a phone number "oh one nine nine".
- **Decided by**: T-01, T-02, T-04.
- **Coverage**: 714 rows (7.3%); flagged: 4 conflict, 30 misfit, 4 partial.
- **Examples**:
  - ex-001823: `Read 033-Safe now` -> `Read zero three three-Safe now`
  - ex-000726: `She wrote +33 1 23 45 67 89 on the sign.` ->
    `She wrote plus three three, one, two three, four five, six seven, eight nine on the sign.`
  - ex-000705: `He pointed at 1-800-555-0147 again.` ->
    `He pointed at one eight hundred, five five five, oh one four seven again.`
- **Known exceptions**: none flagged.

### I-61 Grouped reading

- **Statement**: A digit string is spoken in groups of two: a 3-digit string is a digit plus a pair; a 4-digit string
  is two pairs when neither pair starts with 0 and the pairs say no more syllables than the digits (L-22, ties go to
  pairs); round hundreds are "X hundred" (Q5, Q8, Q26, R12).
- **Output**: `128` "one twenty eight"; `1234` "twelve thirty four"; `3007` and `2048` digits; `1500` "fifteen
  hundred"; `1000` "one thousand", `3000` "three thousand"; line and page numbers `120` "one twenty".
- **Decided by**: T-01, T-02.
- **Coverage**: 471 rows (4.8%); flagged: 11 conflict, 39 misfit, 0 partial.
- **Examples**:
  - ex-000273: `about 1500 people` -> `about fifteen hundred people`
  - ex-008969: `Quote 2020-2021 was approved by finance.` ->
    `Quote twenty twenty dash twenty twenty one was approved by finance.`
  - ex-009552: `Sec. 424.514(d)(2) applies here.` -> `Section four twenty four point five fourteen D two applies here.`
- **Known exceptions**: none flagged.

### I-62 Year reading

- **Statement**: A year is two pairs; 2000 to 2009 are "two thousand ..."; round centuries are "X hundred" (Q11).
- **Output**: `1905` "nineteen oh five"; `2010` "twenty ten"; `2005` "two thousand five"; `1900` "nineteen hundred".
- **Decided by**: T-01.
- **Coverage**: 1035 rows (10.5%); flagged: 1 conflict, 29 misfit, 3 partial.
- **Examples**:
  - ex-005884: `In 1999.` -> `In nineteen ninety nine.`
  - ex-004622: `"Paris, January 31, 1783."` -> `"Paris, January thirty first, seventeen eighty three."`
  - ex-005730: `She grew up in the 2000's, mostly in Texas.` -> `She grew up in the two thousands, mostly in Texas.`
- **Known exceptions**: none flagged.

### I-63 Ordinal words

- **Statement**: An ordinal is the cardinal with its last word turned into an ordinal word.
- **Output**: `first`, `second`, `twenty third`, `one hundredth`, `zeroth`.
- **Decided by**: none (no competing idea).
- **Coverage**: 1055 rows (10.8%); flagged: 5 conflict, 24 misfit, 3 partial.
- **Examples**:
  - ex-000639: `5 Mar.` -> `the fifth of March.`
  - ex-003185: `He was 1st in line and she was 2nd.` -> `He was first in line and she was second.`
  - ex-006025: `She was the 100th, 101st, 102nd, and 103rd guest to arrive.` ->
    `She was the one hundredth, one hundred first, one hundred second, and one hundred third guest to arrive.`
- **Known exceptions**: none flagged.

### I-64 Decimal

- **Statement**: A decimal reads the integer part, "point", then each fraction digit; a missing integer part is
  "zero" (Q19).
- **Output**: `3.14` "three point one four"; `.5` "zero point five"; `.300` "point three hundred"; `3,14` "three
  comma one four".
- **Also**: Space-grouped fraction digits are read as plain digits.
- **Decided by**: T-03.
- **Coverage**: 518 rows (5.3%); flagged: 5 conflict, 22 misfit, 3 partial.
- **Examples**:
  - ex-009690: `1.1 Scope of the Agreement` -> `One point one Scope of the Agreement`
  - ex-001122: `The tag read $1,23 at the till.` -> `The tag read one comma two three dollars at the till.`
  - ex-005450: `Recall dropped from 0.92 to 0.85 (−7 points).` ->
    `Recall dropped from zero point nine two to zero point eight five (minus seven points).`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - leading point 300 (1): ex-006091

### I-65 Letter spelling

- **Statement**: A letter is spoken by its name with spaces between letters (Q3, Q6).
- **Output**: `FBI` "F B I".
- **Decided by**: T-09.
- **Coverage**: 2295 rows (23.4%); flagged: 21 conflict, 78 misfit, 6 partial.
- **Examples**:
  - ex-007911: `Chapter VX is a misprint.` -> `Chapter V X is a misprint.`
  - ex-000174: `Tune to AM, FM, CD and so on.` -> `Tune to A M, F M, C D and so on.`
  - ex-007406: `The U.S. dollar fell against the UK pound.` -> `The U S dollar fell against the U K pound.`
- **Known exceptions**: none flagged.

### I-66 Spoken separators

- **Statement**: Punctuation inside a technical token has a spoken name (L-11).
- **Output**: dot, slash, colon, dash, underscore, at, tilde, star, backslash.
- **Decided by**: T-05, T-06.
- **Coverage**: 555 rows (5.7%); flagged: 7 conflict, 15 misfit, 1 partial.
- **Examples**:
  - ex-009366: `Add -v for details.` -> `Add dash v for details.`
  - ex-008159: `Seat 12:3 was empty all night.` -> `Seat twelve colon three was empty all night.`
  - ex-003006: `The text ftp://-x is broken.` -> `The text F T P colon slash slash dash x is broken.`
- **Known exceptions**: none flagged.

### I-67 Case of spoken words

- **Statement**: A spoken number or expansion is lower case, except at the start of a sentence or list item and in a
  few proper names (`World War Two`); inside a shouted run it stays lower case.
- **Output**: "Five. Preheat ..."; "WORLD WAR two"; "NOVEMBER twenty twenty six".
- **Decided by**: none (no competing idea).
- **Coverage**: 134 rows (1.4%); flagged: 1 conflict, 7 misfit, 0 partial.
- **Examples**:
  - ex-002194: `He fought in WWII.` -> `He fought in World War Two.`
  - ex-005694: `1999 was a quiet year for the company.` -> `Nineteen ninety nine was a quiet year for the company.`
  - ex-007805: `He collected World War II-era posters.` -> `He collected World War Two era posters.`
- **Known exceptions**: none flagged.

## Decision table

Wherever two or more ideas can claim the same text, exactly one group below applies. Within a group the tests are
applied **in order; the first test that matches decides; the last rule is the default**. A test names a cue the
text itself contains (a word, a shape or a value range); no test depends on how common a reading is. A "counted
noun" is a plural noun that the number counts (`people`, `rooms`, `files`); a "head" is a word from L-10.

### T-01 Bare digit group of 3 or more digits

1. An identifier cue before the number (L-10), a street number before a street type, or a call, dial or text cue
   before it -> identifier (I-09): reading by T-02.
2. A comma thousands separator or a currency sign -> value: cardinal (I-59); a round hundred from 1100 to 9900
   written without a comma, after a currency sign or before a counted noun -> "N hundred" (I-61).
3. A time cue (`at`, `hours`, `UTC`, `GMT`, `Zulu`) and exactly 4 digits that make a valid hour and minute (hour 0 to
   24) -> military time (I-26).
4. A year cue (I-10: also after a title comma, `for`, `to`, `born`, `died`, `dated`, `the date`, and after a dash in
   a standard id) -> year (I-62); a counted noun, unit, `%` or magnitude word right after the number cancels the
   cue, unless that noun starts a new clause or the number dates the noun (`1995 dollars`).
5. A quantity word before (`over`, `nearly`, `only`), or a counted noun, unit, `%` or magnitude word after ->
   value: cardinal (I-59).
6. Exactly 3 to 5 digits and no other cue -> cardinal (I-59, R16).
7. Default (6 or more digits) -> digit by digit (I-60).

### T-02 Identifier reading of 3 or more digits

1. After a letter code (`SCP-2000`, `CMS-6100`) -> digit by digit (I-60).
2. Exactly 3 digits, not a round hundred -> a digit plus a pair (I-61); a round hundred -> cardinal.
3. Exactly 4 digits and a round hundred (not a thousand) -> "N hundred" (I-61); an exact thousand -> "N thousand".
4. Exactly 4 digits, neither pair starts with 0 and the pairs say no more syllables than the digits (L-22) -> pairs
   (I-61).
5. Default -> digit by digit with the zero rule (I-60).

### T-03 Dotted digit groups (`.`)

1. A version cue before (`v`, `version`, `release`, `build`, `rev`, `tag`, `Install`, or a product or license name
   on L-18 such as `iOS`, `Python`, `Ubuntu`, `TLS`) -> version (I-19), even if the shape is a date or an
   address.
2. `Sec.`, `Section`, `§` or a citation before -> section number (I-39), read with "point".
3. A `#` before -> identifier (I-22).
4. A phone shape (T-04.3) -> phone number (I-21).
5. `h.mm` before `a.m.`/`p.m.` or after `at` -> clock time (I-26).
6. Three groups with a 4-digit year group: valid day-first reading (day 1 to 31, month 1 to 12) -> date (I-25);
   valid only month-first -> numbers with literal "dot"; neither -> version (I-19). Three zero-padded 2-digit groups
   with a valid day-first reading (`07.12.26`) -> date.
7. Four groups, each 0 to 255, and no cue -> IP address (I-20); four groups with an octet above 255 and no cue ->
   the same reading with literal dots.
8. A euro sign and groups of exactly three digits after the first -> a number with thousands separators (I-43).
9. Two groups: `or later` after, or a version cue before -> version (I-19); otherwise -> decimal (I-64).
10. Default (three or more groups) -> version (I-19).

### T-04 Dashed digit groups (`-`, `–`)

1. A valid date shape (`yyyy-mm-dd`, `mm-dd-yyyy`) -> date (I-25); eight digits `yyyymmdd` with a date cue
   (`stamped`, `dated`, `on`) -> date, without one -> digit by digit (I-60).
2. A `#` or a singular identifier head before (`Room`, `Part`, `File`, `Ticket`) -> identifier with "dash" (I-22).
3. A phone shape -> phone number (I-21): 3-4, 3-3-4, `(555)` alone, `+cc` or `1-800`; a group longer than 4 digits
   or a group count other than the shapes above is not a phone shape.
4. SSN 3-2-4, ISBN or card groups -> pauses and no dash (I-22). A ZIP+4 (5 digits, dash, 4 digits) -> the zero rule
   and "dash" (I-22).
5. Three or more single numbers joined by dashes (`1-2-3-4`) -> a list (I-34).
6. A score or record noun before or after (`won`, `record`, `start`, `tie`, `halftime`) -> score (I-36).
7. A plural noun or `between` before, or a unit, plural noun or meridiem after the pair, or a letter-digit pair
   after a plural noun (`Grades K-5`) -> range (I-34).
8. A calculation verb before, or a spaced dash between two amounts (`$5 - $3`) -> "minus" (I-44).
9. No cue: the right number has no leading zero, has at most one digit more than the left (or is a 2-digit shorthand
   of a 4-digit year) and the left has at most 4 digits -> range "to" (I-34); `9-5` and `10-2` are ranges although
   they descend.
10. Default -> "dash" between the groups (I-22).

### T-05 Slash between numbers (`/`)

1. Three groups: month-first with month 1 to 12 and day 1 to 31 (also Feb 30) -> date (I-25); no valid order ->
   numbers with "slash" (I-66).
2. A date cue before (`on`, `due`, `starts`, `by`, `moved to`, a weekday, a clock time, `@ time`) -> date (I-25) when
   the month and day are valid, otherwise numbers with "slash" (I-66).
3. A price cue and a shilling shape (`2/6`) -> old money (I-29).
4. An idiom on L-17 (`24/7`, `9/11` after `the`, `since`, `after`, `post-`) -> two numbers (I-37).
5. A ratio, odds, scale or mix noun -> "to" (I-35); a score verb (`won`, `lost`, `beat`, `led`) -> score "to"
   (I-36).
6. A counter noun (page, step, file, slide, epoch) -> "of" (I-37); a rating, test or quiz noun -> "out of" (I-37); a
   blood pressure noun -> "over" (I-37).
7. A unit, container, `of the` or an adjective (`full`) after -> fraction (I-33).
8. Default -> fraction (I-33): by name when the denominator is on L-14 and the numerator is below 20, otherwise
   "over".

### T-06 Colon between numbers (`:`)

1. A duration cue (`finished in`, `took`, `Duration`, `Elapsed`, `long`) -> duration (I-27).
2. A ratio, scale, mix or odds noun -> ratio "to" (I-35); a score verb or noun (`won`, `ended`) -> score "to" (I-36).
3. A book name before `3:16` -> citation (I-39).
4. Hour 0 to 24 and a 2-digit minute 0 to 59 -> clock time (I-26).
5. Default -> numbers with "colon" (I-66).

### T-07 `x`, `×`, `^` and exponents

1. `x` or `×` before a power of ten (`3 × 10^8`) -> "times" (I-44).
2. `x` before `=`, or in a calculation -> "times" (I-45).
3. A fixed idiom on L-17 (`24x7`, `4x4`, `2x4`) -> the idiom's listed spoken form (I-37).
4. A unit, size noun or dimension after the pair (`6 x 7 inches`) -> "by" (I-35).
5. A variable (`2x + 3`) -> "two x".
6. `Nx` with a counted noun, a bare number before `x`, or `x` before a quantity (`x 5`, `x2`) -> "times" (I-45).
7. `^`, `**` or a superscript -> exponent (I-44); a digit, `e` and a digit (`3e-4`) -> "times ten to the" (I-44).
8. Default (two bare numbers) -> "by" (I-35).

### T-08 A letter or short word after a number, or in an address

1. An identifier head before (L-10: `Runway`, `Room`, `Type`, `Model`, `Block`, `Pad`, `Complex`, `cell`, `wing`) -> the
   letter stays a letter (I-23).
2. The token is on the K name list (L-18: race, resolution, memory size) -> a name with the letter spelled (I-32).
3. `in`: before a dimension word, after `a` plus a number before a noun, or at a clause end -> inches (I-31);
   otherwise the word.
4. `m` or `M`: distance context (gap, from, long, tall, wide) -> meters (I-31); a currency sign before or a counted
   noun after -> million (I-32); a time word before `m` (`after`, `within`, `every`) -> minutes (I-27).
5. `s` after a number: with an apostrophe, after `the`, `in his`, `mid-`, `early`, `late`, after a counted number
   (`two 5s`), or after a multiple of ten -> plural or decade (I-55); with `.` beside shillings -> shillings
   (I-29); otherwise -> seconds (I-31).
6. A listed unit letter followed by a noun the unit cannot measure (`3d printer`, `2 L train`, `L shirts`) -> a
   label letter (I-23); `g` with a force noun -> G.
7. A listed unit symbol (L-05) -> unit (I-31).
8. After a capitalized place name (comma optional) or before a place noun, a two-letter code on L-08 -> state
   (I-51); a compass letter before a wind noun, after a distance or a street type, or at an address end ->
   direction (I-51).
9. After `the`, a preposition or a digit, an ambiguous capital word (L-15) -> initialism (I-49); after a verb or at
   a sentence start -> the word; inside a shouted run -> the word (I-58).
10. Default -> the token as written, spelled if it is a capital run (I-49).

### T-09 Roman numerals

1. A garment or product size (`size XL`, `XL shirt`, `Cygnus XL`) -> letters (I-65).
2. A name on the regnal list (L-16) before the numeral -> regnal ordinal (I-42), except before a capitalized word,
   where the letter is an initial (`Henry V. Smith`); a person's name that is not on the list (`Malcolm X`) -> letters.
3. A head word or series name (L-10, L-16: `Chapter`, `Class`, `Rocky`, `Apollo`, `Saturn`, `Mark`, a letter code such
   as `AR-`) before a valid numeral, in any case, not a lone C, D, L or M -> cardinal (I-41).
4. After a letter-digit code -> a number with a spoken dash (I-23, I-41); a single letter or `XL` stays letters.
5. `the`, a numeral and a time noun or event noun (`century`, `Games`, `Corps`) -> ordinal (I-41).
6. After a year cue or inside `from ... to` -> a number (I-41); `in Roman numerals` -> letters.
7. `WWI`, `WWII` -> World War One, Two (I-49).
8. Default -> letters (I-65), or left alone.

### T-10 Abbreviation, initialism or word

1. Inside a shouted run an ambiguous word (L-15) -> stays a word (I-58); an unambiguous listed initialism is still
   spelled.
2. On the chat list -> letters in every case (I-48); `TL;DR` is chat, not a slash compound.
3. On the text-speak list -> expansion (I-48), except after an identifier head (`Room 4U`).
4. On the Latin and reference list (L-20: `e.g.`, `&c.`, `c/o`, `w/o`) -> expansion (I-47), beating the slash rules
   and the symbol table.
5. A number before a unit abbreviation (`5 Ft.`, `5 Sec.`) -> unit (I-31).
6. A place name on L-04 (`St. Louis`, `St. Paul`, `Ft. Worth`, `Mt. Rainier`) -> Saint, Fort or Mount (I-46). After a
   street name and before a capital, `St.` and `Dr.` -> street type (I-52); before a capitalized name otherwise ->
   title or Saint (I-46); `Co.` between a place and a state -> County; `No.` as an answer word (after `said,`, `was`,
   before a sentence break) -> the word.
7. On the established-form or acronym-word list (L-01) -> that form (I-49); the dotted form of an established word
   (`O.K.`) -> letters.
8. On the initialism list (L-02) or dotted capitals -> letters (I-49); a single middle initial loses its period.
9. An unknown capital token -> the fallback test of I-49.
10. Default -> left as written (I-08).

### T-11 Hyphens

1. Between two digit groups (`800-63B` too) -> "dash" (I-22).
2. Inside a URL, path, file name or flag -> "dash" (I-16, I-17), even before a letter-digit token.
3. A standalone `--` -> "dash dash" (I-57).
4. A doubled hyphen inside a code -> one hyphen.
5. A prefix, letter-digit, letter-letter, kebab-id or dangling hyphen -> silent (I-57).
6. Default -> unchanged (a compound word).

### T-12 Marks, brackets and symbols

1. A line-start list label (`1.`, `(a)`, `II.`, a bullet) -> label (I-07); a `# ` at the start of a line is dropped as
   markdown (I-02); inside a sentence `#` follows I-54.
2. A mark that is itself named in the sentence (a legend) -> spoken (I-04).
3. An emoticon on L-21 -> its word, an emoji -> silent (I-05).
4. `(?)` and `(!)` -> spoken (I-04).
5. A number in brackets after prose -> silent; as the object, an enumerator, a comma value or a data value
   (`NW (300)`) -> spoken as a number; year-shaped -> year (I-10) (I-04).
6. A footnote star or dagger glued to a word or an amount -> silent; `5*` -> "star".
7. Operators between operands (`=`, `<`, `>`, `≤`, `≥`, `≠`, `±`, `+/-`, `%` as modulo) -> I-44; `&` inside a letter
   compound on L-03 (`AT&T`, `R&D`, `Q&A`) -> I-50; every other symbol -> I-53, including `C#`.

### T-13 A month word that may be a plain word

1. A counted noun right after the day number -> not a date: the month word expands and the number is a cardinal
   (`May 5 people` "May, five people", `Dec. 25 people` "December, twenty five people") (R5).
2. A sentence boundary between the month word and the number -> not a date.
3. `Month d` with a valid day, in any case -> date (I-25).
4. `Mar.`, `Sun.` or `May` after `the`, `not` or a pronoun, or a period-less month with no day or year -> the word
   (I-13).
5. Default -> the word.

### T-14 Dialects: URL, code, markup, prose

1. A placeholder (`<package-id>`, `<n>`) anywhere, also inside a path or a URL -> its brackets are silent (I-03).
2. Inside a URL -> the URL dialect (I-16), including `#` "hash", `&` "and" and hyphen "dash"; brackets wrapped around
   a URL or e-mail address are silent.
3. Inside code, a command line or a code-like token (I-17: media type, branch name, port mapping, `HTTP/1.1`,
   `HTTP/2`, `$1` shell argument, generics `List<T>`, `repo#12`) -> the code dialect.
4. A tag or entity (I-03) -> the markup dialect, entities decoded first.
5. Otherwise -> prose: letter compounds (I-50), math slash `x/y` "x over y" for lower-case variables, `$5/hr` "per
   hour", word/word "or", then the symbol table (I-53).
6. A camel or Pascal case word is split before every capital that follows a lowercase letter or digit, and before
   the last capital of a capital run that is followed by a lowercase letter; each piece is spoken by its own list;
   brand names on L-19 stay whole.

### T-15 Currency, percent, measure

1. A `$n` shell argument -> code dialect "dollar n" (T-14).
2. A currency sign or code, or a price verb with two decimals (R17) -> currency (I-29); with a euro sign, a comma
   followed by two digits is a decimal and followed by three digits is a thousands separator.
3. `%` between two numbers with spaces -> modulo (I-44).
4. `%`, `percent`, `per mille` -> percent (I-30).
5. A listed unit symbol -> measure (I-31); a pace `5'30" per mile` -> duration (I-27).
6. A magnitude suffix after a currency sign or a counted noun -> magnitude inside the currency (I-32).
7. Default -> plain number (I-43).

### T-16 Apostrophe s after a letter or number

1. A noun follows (`1989's hit`, `CEO's office`, `NASA's`) -> possessive (I-56).
2. A contraction (`CEO's arrived`) -> possessive form (I-56).
3. Default (`1990's`, `'60's`, `3's`, `CD's`) -> plural (I-55).

### T-17 Letter-digit token: identifier or formula

1. Every capital group is a chemical element symbol (L-23) and a digit follows at least one of them (`H2O`, `CO2`,
   `NaHCO3`) -> formula (I-24).
2. Default (`A4`, `B12`, `N95`, `COVID-19`) -> letter-digit identifier (I-23).

## Data lists

The ideas keep special cases in data. Each list is named, says where it is consulted and what happens to an entry
that is not on it. Entries are samples, not the full list; `->` separates the written form from the spoken form.

- **L-01 Acronyms said as words**: tokens that must not be spelled (I-49, I-58, I-23).
  - Entries: NASA, NATO, LASER, COVID, ASCII, RAM, ZIP, PIN, SCUBA; respelled and established forms JSON -> jay-son,
    JPEG -> jay-peg, SaaS -> sass, IEEE -> I triple E, kubectl -> cube control, OK -> okay (R10).
  - Not on the list: the fallback test of I-49.
- **L-02 Initialisms said as letters**: the closed set spelled letter by letter, chat words included (I-49, I-48,
  I-58).
  - Entries: FBI, CIA, NYC, CEO, URL, API, SQL, ID, PhD -> P H D, DC -> D C, XL -> X L; chat words imo, fwiw, brb,
    lol, tbh, btw, omg, asap, fyi (always letters, R9); lower-case unit and tool names cfs, ppm, rpm, mms, cc.
  - Not on the list: the fallback test of I-49.
- **L-03 Letter compounds and text-speak**: slash, ampersand and semicolon compounds and digit words (I-50, I-48).
  - Entries: TCP/IP -> T C P I P, A/B -> A B, I/O -> I O, Q&A -> Q and A, AT&T -> A T and T, N/A -> not
    applicable, TL;DR -> T L D R; gr8 -> great, 4u -> for you, l8r -> later.
  - Not on the list: `X/Y` of letters says "slash", of words "or".
- **L-04 Title and position abbreviations**: expansion plus the position rule (I-13, I-46, I-52).
  - Entries: Mr -> Mister, Ms -> Miz, Mrs -> Missus, Dr, Prof, Rev, Hon, Rep, Jr, Sr, St, Co, Inc, Corp, Cir,
    Nos., vs -> versus, sq. ft., Mon..Sun, Jan..Dec; place names St. Louis, St. Paul, Ft. Worth, Mt. Rainier.
  - Not on the list: left as written; the abbreviation period is absorbed mid-sentence.
- **L-05 Units**: unit symbol -> singular and plural name (I-11, I-31, I-15).
  - Entries: kg, km, m, ft, in, lb, oz, mph, km/h, m/s, m2 -> square meters, degC -> degrees Celsius, KB, GiB, psi
    -> pounds per square inch, kt, mb -> millibars.
  - Not on the list: left as written.
- **L-06 Currency**: signs, codes, names, minor units, old British money (I-29).
  - Entries: dollar, euro, pound -> pence, yen (no cents), USD, JPY, Rs -> rupees, s. -> shillings, d. -> pence,
    4d. -> fourpence.
  - Not on the list: an unknown code is spelled.
- **L-07 Symbol table**: one spoken form per symbol with the context that selects it (I-53, I-44, I-54).
  - Entries: & -> and, @ -> at, + -> plus, = -> equals, ~ -> about, ≈ -> approximately, ± -> plus or minus, § ->
    section, © -> copyright, C# -> C sharp, ^C -> control C, => -> implies, √ -> square root of, ♭ -> flat.
  - Not on the list: decorative symbols are silent, others are named.
- **L-08 Places**: state and territory codes, compass letters, street types (I-51, I-52).
  - Entries: MD -> Maryland, OR -> Oregon, M.T. -> Montana Territory, NW -> Northwest, Ave, Blvd, Apt, Ste -> Suite.
  - Not on the list: two letters with no city cue follow T-08.9.
- **L-09 Extensions and code words**: which extensions are spelled and which are words (I-16, I-17).
  - Entries: .pdf -> P D F, .js -> J S, .cs -> C S, .md -> M D, .com -> dot com, .json -> jay-son; src -> source,
    Ctrl -> Control, dotnet -> dot net.
  - Not on the list: an unknown extension of up to four unpronounceable letters is spelled.
- **L-10 Cue words**: the context words that select a reading (I-09, I-10, I-12, I-41).
  - Entries: year: in, since, until, by, circa, Copyright, FY, Between; value: over, nearly, only, people, rooms;
    identifier: Flight, Room, Form, Model, Route, Block, Pad, cell, wing, #, No.; range: pages, ages, Grades;
    score: won, lost, beat; version: version, release, build, tag, Install; phone: Call, Dial, Fax; head words:
    Chapter, Class, Type, Level, Super Bowl, World War, Mark, Part.
  - Not on the list: no cue, the default of the group.
- **L-11 Spoken separators**: names of punctuation inside tokens (I-66, I-16, I-17).
  - Entries: dot, slash, backslash, dash, underscore, colon, at, tilde, question mark, equals, ampersand, hash, star,
    pipe, open and close bracket, quote.
  - Not on the list: a hyphen between ordinary words is silent.
- **L-12 Zones and meridiems**: zone codes, Z, A M and P M (I-26).
  - Entries: EST, UTC, JST spelled; Z -> Zulu; a.m. -> A M; noon, midnight.
  - Not on the list: three or four capitals after a clock time are spelled.
- **L-13 Months and weekdays**: full names and the date-position test (I-25, T-13).
  - Entries: Jan..Dec with or without a period, Mon..Sun, Sept, Tues.
  - Not on the list: not in date position, left as written.
- **L-14 Named denominators**: denominator -> plural and singular name (I-33).
  - Entries: 2 half, 3 third, 4 quarter, 5 fifth, 6 sixth, 7 seventh, 8 eighth, 9 ninth, 10 tenth, 11 eleventh, 12
    twelfth, 13 thirteenth, 14 fourteenth, 15 fifteenth, 16 sixteenth, 32 thirty second, 64 sixty fourth, 100
    hundredth, 1000 thousandth (R18).
  - Not on the list: "N over M".
- **L-15 Ambiguous and vowel-less words**: capital words that stay words in shouted text or need a cue (I-15, I-58).
  - Entries: US, IT, AM, OR, WHO, OK, ID, POW; BY, WHY, MY, SKY, GYM, HYMN, MYTH, MYTHS, RHYTHM.
  - Not on the list: isolated unknown capitals follow the fallback test of I-49.
- **L-16 Regnal names and Roman head words**: names whose numeral is an ordinal and designators whose numeral is a
  cardinal (I-41, I-42).
  - Entries: regnal Henry, Elizabeth, Louis, Pope John Paul, Pius; series Rocky, Apollo, Saturn, Artemis, Final
    Fantasy, Super Bowl; stay letters Malcolm X, Plan B, Vitamin D, size XL.
  - Not on the list: letters.
- **L-17 Fixed idioms, events, service codes and names**: readings that rules cannot derive (I-09, I-21, I-37).
  - Entries: 24/7 -> twenty four seven, 24/7/365, 9/11 -> nine eleven, 50/50, 4x4 -> four by four, 10-4 -> ten four,
    911 -> nine one one, 1-800 -> one eight hundred, 747, 401k -> four oh one K, Catch-22, Y2K, 76ers and 49ers
    (spoken as words).
  - Not on the list: normal number rules.
- **L-18 Letter-digit names, K names and tags**: letters glued to numbers that are name, tag or unit (I-23, I-32,
  I-19).
  - Entries: 3D, 5G, B12, A4, MP3, IPv6, SHA-256; K names race, runner, display, video, cache, RAM; products iOS,
    Python, Ubuntu, TLS; pre-release alpha, beta, rc -> R C.
  - Not on the list: letters spelled, digits by the identifier rules.
- **L-19 Mixed-case names**: internal capitals decide the spelled part, brand names stay whole (I-49, T-14.6).
  - Entries: iOS -> i O S, macOS -> mac O S, OpenAI -> Open A I, ChatGPT -> Chat G P T, iPhone, eBay, GitHub.
  - Not on the list: split by the camel-case rule.
- **L-20 Latin and reference abbreviations**: the expansions of R8 (I-47).
  - Entries: e.g. -> for example, i.e. -> that is, cf. -> compare, a.k.a. -> also known as, etc. -> et cetera, &c. ->
    et cetera, c/o -> care of, w/o -> without, w/ -> with, viz.
  - Not on the list: left as written.
- **L-21 Emoticons**: text emoticon -> word (I-05, R20).
  - Entries: `<3` -> heart, `:)` -> smiley, `:(` -> the frown word of R20.
  - Not on the list: dropped; emoji are silent.
- **L-22 Syllables of number words**: the length test of T-02.4 and the 4-digit pair rule (I-61).
  - Entries: each digit word is one syllable except zero and seven (two); eleven has three syllables, twelve one and the
    other teens two; every tens word has two; hundred and thousand have two each; a number is the sum of its words.
  - Not on the list: not applicable, the test is arithmetic.
- **L-23 Chemical element symbols**: the symbols that make a formula (I-24, T-17).
  - Entries: H, He, Li, C, N, O, F, Na, Mg, Al, Si, P, S, Cl, K, Ca, Fe, Cu, Zn, Ag, Au.
  - Not on the list: a letter-digit identifier.

## Coverage

Every one of the 9,812 rows of `examples.tsv` carries an `ideas` value. The review left each row in exactly one of
these states (a row with several flags counts once, in the first state of this order: gap, partial, misfit, conflict,
clean). The figures before the round-2 revision are in parentheses.

| State | Rows | Share | Meaning |
| ----- | ---: | ----: | ------- |
| Clean | 9,478 (9,052) | 96.6% | The ideas produce the `ideal`; includes 386 `none` rows. |
| Conflict | 78 (225) | 0.8% | Two ideas claim the same text; the table names the rule. |
| Misfit | 237 (342) | 2.4% | The label deviates from the rule or an owner decision is open. |
| Partial | 19 (187) | 0.2% | A small part needs a rule or list entry. |
| Gap | 0 (6) | 0.0% | No idea explains the change. |

So 9,556 rows (97.4%) are explained outright and all but 19 are explained when the label deviations are counted as
explained. The round-2 relabeling changed 273 labels and answered 140 open questions; a last pass fixed 108 more
labels that a written decision clearly contradicted. The ten ideas with the most rows are the verbalizers and the
broad classifiers: I-59 cardinal (5,023), I-65 letter spelling (2,295), I-49 acronym or initialism (1,343), I-43
plain numbers (1,240), I-63 ordinal words (1,055), I-62 year reading (1,035), I-31 measure (1,002), I-46 titles
and position abbreviations (815), I-60 digit by digit (714) and I-25 date (699). The 67 ideas are spread over the
pipeline as 8 (prepare), 7 (cues), 9 (technical tokens), 21 (structured values), 13 (words) and 9 (verbalizers).

## Gaps

No row is left without an idea. Nineteen rows are `partial`: the idea fits, but a rule or list entry is missing
(see `ideas-review.tsv`):

- A decimal ordinal `1.5th` and an open-ended `5–` (`ex-000960`, `ex-001486`).
- The pronoun `I` after a regnal name or title before a verb, and `Henry V. It` (`ex-001988`, `ex-001994`,
  `ex-001996`).
- Lower-case chat-like tokens that are not on the list (`ex-002209`), team names `76ers` and `49ers` (`ex-009728`,
  `ex-009729`).
- Weather bulletin leftovers: the trailing zone-list hyphen, a bare `38 50 N`, day-and-time
  `0600Z` groups (R24 asks for no special handling, so these are literal readings) (`ex-003660`, `ex-003709`,
  `ex-003713`, `ex-003685`).
- `et seq.` has no entry in the Latin list (`ex-004195`, `ex-004272`), a typo `6, 000` (`ex-004016`), and a
  plural initialism and a hyphen case in two long regulatory sentences (`ex-004247`, `ex-004278`).

## Conflicts

A conflict is a row in which two ideas could claim the same text. The [Decision table](#decision-table) decides every
such pair; its 17 groups hold 117 ordered rules (the first matching rule wins and the last is the default). The
table was verified against the rows: of the 359 conflict flags of the first assignment the revised table
resolved 278, and 81 stay flagged because the label shows the winner but the
rule is a judgment between two close cues. They fall in these groups: T-10 abbreviation, initialism or word (14), T-11
hyphens (11), T-08 letter after a number (9), T-03 dotted groups (8), T-14 dialects (8), T-04 dashed groups (6),
T-05 slash between numbers (6), T-12 marks and symbols (6), and 10 rows in T-01, T-06, T-07, T-09, T-13 and T-15.
The recurring competitions, and the rule that decides them:

- A short ambiguous token against a unit or magnitude: T-08.4 (`10m drop` meters, `$10m` million, `after 10m`
  minutes).
- A version cue against a date or an address: T-03.1 (`Build 1.10.2.3`); without a cue four groups are an address
  (T-03.7).
- A date against a fraction or a ratio: T-05.1 and T-05.2 for a date cue, T-05.5 and T-05.6 for a ratio, counter or
  rating noun, T-05.7 for a fraction.
- A range against an identifier or a score: T-04.2 (singular head or `#`), T-04.6 (score noun), T-04.7 (plural
  noun), T-04.9 (endpoints).
- A year against a value: T-01.4 and T-01.5 (a counted noun cancels the cue unless it starts a new clause).
- A title against a street type: T-10.6 (place-name list first, then street, then title).
- A Roman numeral against a name, a head word or letters: T-09.
- A symbol against an operator or a compound: T-12.7.
- A hyphen against a letter-digit token: T-11.

## Open questions for the owner

Round 2 settled the 25 questions of the review. The corpus still shows 237 rows (105 groups) whose label differs
from the catalog; most are single rows. The groups with three or more rows are the remaining decisions:

1. **Plural of an initialism** (16 rows): `C E Os` or `C E O's`? R9 says to test the phonemizer; the catalog
   states `'s`, the majority form.
2. **h:mm:ss time of day** (12 rows): "h mm ss" or "h mm and ss seconds", and does `00:00:00` read midnight?
3. **Bare numbers with no cue** (about 25 rows): a round hundred (`1500`, `1100`, comma `1,500`) "fifteen hundred" or
   a full cardinal, a bare 3-digit number "one oh three" or a cardinal, and does a year in a table cell or a
   bibliography count as a year cue?
4. **Camel-case identifiers** (8 rows): split into words (T-14.6) or left whole in the label?
5. **Number-unit compound hyphens** (8 rows, `12-month`): the hyphen is not spoken either way; which written form
   is the label?
6. **Citation keys** (7 rows, `[FIPS140]`): are the brackets dropped, as R11 does for markers?
7. **Leading bullets** (6 rows): kept as written or dropped (I-07)?
8. **A number with `s`** (6 rows, `5s`, `195s`, `1995s`, `-90s`): plural, seconds or a spelled `s`?
9. **`.5`** (5 rows): "point five" (as `.300` in Q19) or "zero point five"?
10. **Sentence period after `P. M.`** (5 rows): kept or absorbed?
11. **"of a" before mile and hour** (5 rows): only before cooking volume units?
12. **Roman numerals at the edges** (about 15 rows): `Super Bowl L` and `C` (4), WW1 to WW4 (4), a numeral right after a
    code in lower case (3), `No.` after `the` (4).
13. **`0x`** (4 rows): "hex" or "zero x" before the digits?
14. **Slash between institution names** (4 rows): "slash", "or" or "and"?
15. **A year range with a one-digit end** (4 rows, `1726-7`): "to seven" or completed?
16. **Exponents** (6 rows): does `10^n` add "power" ("ten to the third power")?

The remaining groups are one or two rows each and are listed in `ideas-review.tsv` with a group name.
