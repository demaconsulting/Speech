# Normalization ideas

This catalog is the **specification step before the rewrite** of the English text normalizer
(`src/DemaConsulting.Speech.Text.En`). It is derived from the labeled corpus in [examples.tsv](examples.tsv) and the
owner's decisions in [CONVENTIONS.md](CONVENTIONS.md) (round 1 `Q1` to `Q35`, round 2 `R1` to `R30`, technical decisions
`R31` to `R43`, owner decisions `R44` to `R55`; the later decision wins); the existing normalizer code was deliberately
not consulted. The `ideas` column of `examples.tsv` records, for every row, the ideas below that produce its `ideal`.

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
  letters are read as the plain ones; a missing space after a sentence period before a capital is inserted. An en dash
  directly before a number (or a point and a digit), at the start or after white space or an opening mark, and not
  after a word that holds a digit, is the minus sign: `from –107.4°C` is "from minus one hundred seven point four
  degrees Celsius", while `5 –10`, `2020 –2024`, `5–10` and `Mon–Fri` keep their reading (R54).
- **Decided by**: none (no competing idea).
- **Coverage**: 54 rows (0.6%); flagged: 0 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-009177: `It works fine.Then we shipped it.` -> `It works fine. Then we shipped it.`
  - ex-006079: `The offset was −3.14 on the last run.` -> `The offset was minus three point one four on the last run.`
  - ex-000412: `I saw −$5 in the notes.` -> `I saw minus five dollars in the notes.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-002442: math digit left unfolded; I-01 folds look-alike digits

### I-02 Markdown and table syntax is dropped

- **Statement**: Markdown and table syntax is not spoken, only the text it wraps (Q33).
- **Trigger**: `**bold**`, `*em*`, backticks, `[text](url)`, `| a | b |` rows, `##` headings.
- **Output**: The inner text; a link says its text and not its URL; table cells are separated by commas; a heading is
  its text.
- **Also**: Dot leaders before a figure are dropped; a ditto mark repeats the word above it (`” ` after `10 days`
  "days"). Underscore emphasis (`_word_`, `_several words_`, also `‘_My_,`, `to-_night_`, `Wrong._`) is dropped by the
  prepare stage (rule P-03, R60); an underscore inside a word (`snake_case`, `__init__`) is an identifier (I-17).
- **Decided by**: T-12.
- **Coverage**: 34 rows (0.3%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-006539: `### Known issues in 1.2` -> `Known issues in one point two`
  - ex-005423: `## Changes in v2.3.1` -> `Changes in version two point three point one`
  - ex-009415: `# Getting started with the CLI` -> `Getting started with the C L I`
- **Known exceptions**: none flagged.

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
- **Coverage**: 23 rows (0.2%); flagged: 0 conflict, 0 misfit, 0 partial.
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
  without the brackets and spoken by the normal rules (`[FIPS140]` "Fips one forty", `[RFC8446]` "R F C eight four four
  six", R28); a mark that is itself being named (`* = estimate`) is spoken.
- **Output**: Nothing; `(?)` "question mark"; `(!)` "exclamation mark"; `[12]` as object "reference twelve".
- **Also**: `(?!)` is spoken as both marks; `(c)` and a `©` glued to a year after the word Copyright are silent.
- **Decided by**: T-12.
- **Coverage**: 60 rows (0.6%); flagged: 3 conflict, 1 misfit, 1 partial.
- **Examples**:
  - ex-001815: `Really (?!) yes.` -> `Really (question mark exclamation mark) yes.`
  - ex-001812: `Date: June 12th(?), done` -> `Date: June twelfth (question mark), done`
  - ex-000329: `June 12th(?), then the 3rd) and 2nd.` -> `June twelfth question mark, then the third) and second.`
- **Known exceptions**: none flagged.

### I-05 Emoticons

- **Statement**: A text emoticon is spoken from a list; emoji stay silent (R20).
- **Trigger**: `<3`, `:)`, `:(`, `;)`, `:D`.
- **Output**: "heart", "smiley" and the frown word of R20 (L-21); an emoticon not on the list is dropped.
- **Decided by**: T-12.
- **Coverage**: 7 rows (0.1%); flagged: 0 conflict, 0 misfit, 1 partial.
- **Examples**:
  - ex-009441: `Thanks ;) that helped.` -> `Thanks winking face that helped.`
  - ex-009439: `That was fun :) see you soon.` -> `That was fun smiley see you soon.`
- **Known exceptions**: none flagged.

### I-06 A restated number is spoken once

- **Statement**: A number written as words and again as figures in parentheses, in either order, is spoken once when
  the values agree and both when they differ (Q18).
- **Trigger**: `one (1) light`, `3 (three)`, `twenty-five (25)`, `eight point five (8.50)`, `half (1/2)`; the spoken
  form may stand after an opening bracket or quote (`(fifty (50) centimeter thickness)`, `[fifty (50) cm]`).
- **Output**: The first form only; unequal values keep both. A converted value or a repeated unit in parentheses is
  not a restated number: I-31 speaks it (R47).
- **Decided by**: none (no competing idea).
- **Coverage**: 51 rows (0.5%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-000533: `one half (1/2) here` -> `one half here`
  - ex-006134: `We need seven (7) copies and four (4) binders.` -> `We need seven copies and four binders.`
  - ex-001876: `Take 1/2 (one half) here.` -> `Take one half here.`
- **Known exceptions**: none flagged.

### I-07 List and heading labels

- **Statement**: A leading list label is spoken as a number or letter followed by a period; a bullet is silent; an
  inline enumerator `(1)` is spoken as a number.
- **Trigger**: `1.`, `(1)`, `(a)`, `II.`, `-`, `*`, a bullet at the start of a line.
- **Output**: "One." / "A." / "Two."; nothing for bullets.
- **Also**: An inline outline label (`I.`, `iv.`, `iii.`) is spoken as a number; an inline bullet separator is a comma.
- **Decided by**: T-12.
- **Coverage**: 61 rows (0.6%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-000063: `• First item` -> ` First item`
  - ex-004514: `III. A Case of Identity` -> `three. A Case of Identity`
  - ex-004893: `2. Use same test for uncooked mixtures, allowing one minute for bread to brown.` ->
    `Two. Use same test for uncooked mixtures, allowing one minute for bread to brown.`
- **Known exceptions**: none flagged.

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
- **Cues**: Identifier words before it (L-10: Flight, Room, Form, Model, RFC, Route, Bay, badge, Section, Chapter, Item,
  Order, Account, `#`, `No.`); a street number before a street type; service codes (L-17) are digit by digit; a quantity
  word before (`over`, `nearly`, `only`), a counter word (`Vol.`, `p.`), a counted noun, unit, `%` or magnitude word
  after, a comma or a currency sign mean a value.
- **Output**: Value: cardinal (I-59) or, for a round hundred before a counted noun, "N hundred" (I-61). Identifier:
  grouped reading (I-61) or digits (I-60); line and page numbers are grouped like identifiers (R12).
- **Decided by**: T-01.
- **Coverage**: 460 rows (4.7%); flagged: 4 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-000285: `by 2000 votes` -> `by two thousand votes`
  - ex-001052: `Sales were reported in 2134 % terms.` ->
    `Sales were reported in two thousand one hundred thirty four percent terms.`
  - ex-007203: `The diner is at 110 Broad St. across from the park.` ->
    `The diner is at one ten Broad Street across from the park.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-004950: Roman II after a recipe name has no head-word cue (T-09.3)

### I-10 Year cue

- **Statement**: A 4-digit number is a year only after a year cue; with no cue it is a cardinal (R16).
- **Trigger**: 4 digits, any value; a 3-digit year is digit plus pair.
- **Cues**: `in`, `since`, `until`, `by`, `during`, `circa`, `before`, `after`, `of`, `from`, `year`, `AD`, `BC`, a
  month name or `Q3` before it, `around` or `about` plus an event; a date context; `(1999)`; a counted noun, unit,
  `%` or magnitude word after it cancels the cue (`1500 rooms`), except when the noun starts a new clause (`In 1999
  people stopped`) or the number dates the noun (`1995 dollars`).
- **Output**: Year reading (I-62); otherwise a cardinal.
- **Also**: Further year cues: `©`, `Copyright`, `FY`, `PERIOD:`, `Between`, `Established`, `pre-` before 4 digits, a
  work, product, event or plan title (`1984`, `Windows Server 2022`, `Paris 2024`, `Vision 2030`, and a numbered place
  name of a name word, a hyphen and digits: `Site-19 1993`, `Area-51 1993`, R58), a model year before a
  make (`1999 Ford`), an author-year citation (`Smith, 1996`), a year as a sentence subject before a verb, a quoted bare
  year and a list of years after a verb; a spaced operator makes the number an operand, not a year; a quote mark plus a
  counted noun (`'60 seconds`) is no year; a model code before a number (`RX 6800`, `Ram 1500`) is an identifier cue.
- **Also**: A dateline year after a place (`Boston, ..., 1771`) is a year; `population`, `total` and similar nouns
  before `of` make a value (`population of 1812`).
- **Decided by**: T-01, T-12.
- **Coverage**: 536 rows (5.5%); flagged: 1 conflict, 1 misfit, 1 partial.
- **Examples**:
  - ex-005884: `In 1999.` -> `In nineteen ninety nine.`
  - ex-005625: `The vase is dated c. 1250 by the museum.` -> `The vase is dated circa twelve fifty by the museum.`
  - ex-005638: `The fort fell in 1066 AD according to one account.` ->
    `The fort fell in ten sixty six A D according to one account.`
- **Known exceptions**: none flagged.

### I-11 Attributive or predicate unit

- **Statement**: A unit used as a modifier is singular (`10 km walk`), a unit after a count is plural, and exactly one
  is singular (Q21).
- **Trigger**: A number plus unit, currency or hyphenated compound.
- **Cues**: A noun follows the unit; a hyphen joins number and unit; a verb, adverb, preposition, `per`, `and` or
  nothing follows means plural (a determiner alone does not force singular); a written plural (`lbs.`, `oz.`) before
  a mass noun stays plural; a unit already written out is never changed.
- **Output**: Singular unit name before a noun, "one" plus singular for exactly 1 (not 1.0); plural otherwise.
- **Also**: An adjective after the unit (`a 10 m long room`) keeps the unit singular; a unit before a mass noun
  (`2 tbsp. sugar`) stays plural.
- **Decided by**: none (no competing idea).
- **Coverage**: 345 rows (3.5%); flagged: 3 conflict, 2 misfit, 2 partial.
- **Examples**:
  - ex-000047: `It runs at km/h speed.` -> `It runs at kilometer per hour speed.`
  - ex-005211: `every utterance attenuated by 20 dB` -> `every utterance attenuated by twenty decibels`
  - ex-008870: `He earned 5% on the $5,000 deposit.` -> `He earned five percent on the five thousand dollar deposit.`
- **Known exceptions** (2 rows labeled against the rule or an open decision):
  - ex-004635: label reads '1-2' as one half; T-04.9 would give a range
  - ex-004636: label reads '1-2' as one half; T-04.9 would give a range

### I-12 Range or identifier

- **Statement**: Two numbers joined by a dash are a range after a plural noun and an identifier after a singular
  noun (Q12, R13).
- **Trigger**: `n-n`, `n–n` between numbers, days, months, pages.
- **Cues**: A plural noun before (`sections 3-4`, `ages 3-5`, `people`) or `between`: range; a singular noun or `#`
  before (`Section 3-4`, `Room 12-14`): identifier; with no noun the endpoints decide: the right one must not start
  with 0, a shorthand year end must be larger than the start's last two digits, an unreadable pair (`12-3456`) is an
  identifier, `9–5` is a range although it descends.
- **Decided by**: none (no competing idea).
- **Coverage**: 200 rows (2.0%); flagged: 2 conflict, 1 misfit, 1 partial.
- **Examples**:
  - ex-001532: `Read ages 3-5 now` -> `Read ages three to five now`
  - ex-009621: `Between 1,000-2,000 people attended.` -> `Between one thousand and two thousand people attended.`
  - ex-006054: `Students in 10th-12th grade may apply.` -> `Students in tenth through twelfth grade may apply.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-000672: T-04.9 would read a range; label is dash identifier

### I-13 Abbreviation position and word use

- **Statement**: Position decides an ambiguous abbreviation and an ordinary word keeps its meaning (Q31).
- **Trigger**: A listed abbreviation (L-04) with or without a period.
- **Cues**: Before a capitalized name: title or Saint; after a street or business name: street type or company; after a
  name: suffix; after a number: unit; before chapter:verse: a book; `Mar.` and `Sun.` stay words after `the`, `not` or a
  pronoun; `No.` is "number" before a number and after `the`, the word "no" otherwise (R45); a bare listed abbreviation
  expands whatever follows; `Jan` without a period stays a name.
- **Output**: The expansion the position selects (L-04).
- **Decided by**: T-10, T-13.
- **Coverage**: 415 rows (4.2%); flagged: 15 conflict, 1 misfit, 1 partial.
- **Examples**:
  - ex-003092: `Dr. Smith` -> `Doctor Smith`
  - ex-009585: `The sec. hand moved 5 notches.` -> `The second hand moved five notches.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-008249: T-13.1 would give March, five miles; label keeps the verb

### I-14 Dotted, slashed and dashed digit groups: which class

- **Statement**: Digit groups joined by `.`, `/`, `-` or `:` are classified by the ordered tests of T-03 to T-06:
  date, IP address, version, phone number, range, identifier, ratio, score, count pair, fraction, duration or time
  (Q7, Q13, Q32, R3, R4, R22).
- **Trigger**: Two to four numeric groups with one of those separators.
- **Cues**: Version word or `v`, `#`, phone cue, date cue, ratio or score or counter noun, plural or singular noun,
  group values (month 1-12, day 1-31, octet 0-255).
- **Output**: Hands the span to the idea the table names.
- **Decided by**: none (no competing idea).
- **Coverage**: 348 rows (3.5%); flagged: 12 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-008452: `The pond is 1/2 mile wide.` -> `The pond is one half mile wide.`
  - ex-006342: `The meetings are on 1/2, 2/3, and 3/4.` ->
    `The meetings are on January second, February third, and March fourth.`
  - ex-008229: `Dated 3.4.2026 by the Berlin office.` ->
    `Dated the third of April twenty twenty six by the Berlin office.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-001575: T-04.1 makes it a date; label keeps identifier after hash; undecided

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
- **Coverage**: 590 rows (6.0%); flagged: 5 conflict, 2 misfit, 5 partial.
- **Examples**:
  - ex-003215: `OK, let's go.` -> `Okay, let's go.`
  - ex-008534: `He rolled two 5s in a row.` -> `He rolled two fives in a row.`
  - ex-002669: `Tune the AM radio and read the HTTP, FBI and CLI docs.` ->
    `Tune the A M radio and read the H T T P, F B I and C L I docs.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-008512: T-08.3 reads in as the word; label says inches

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
- **Coverage**: 210 rows (2.1%); flagged: 0 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-003012: `Write to a@b.co soon.` -> `Write to a at b dot co soon.`
  - ex-003029: `Visit -bad.com for a laugh.` -> `Visit dash bad dot com for a laugh.`
  - ex-009214: `Messages from no-reply@accounts.example.com are automated.` ->
    `Messages from no dash reply at accounts dot example dot com are automated.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-009191: R4 reads ISO date naturally; I-17 and T-14.2 keep digits in paths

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
- **Coverage**: 306 rows (3.1%); flagged: 7 conflict, 3 misfit, 1 partial.
- **Examples**:
  - ex-006582: `Undo with Cmd+Z.` -> `Undo with Command Z.`
  - ex-009286: `We target .NET 8 here.` -> `We target dot net eight here.`
  - ex-009360: `Run chmod 755 run.sh before the test.` -> `Run chmod seven five five run dot S H before the test.`
- **Known exceptions** (3 rows labeled against the rule or an open decision):
  - ex-000826: I-43 lists 1_000 as a plain number; label speaks underscore
  - ex-005150: repo id has a slash: T-11.2 says dash; label silent (R14)
  - ex-009382: Q3 fallback reads ERR and ENT as words; label spells all

### I-18 Hex and hash strings

- **Statement**: Long hexadecimal and hash strings are read character by character; `0x` is "hex", then the digits one
  by one (Q19, R40).
- **Trigger**: 6 or more hex characters mixing digits and letters, `0x..`, `0b..`, UUIDs, commit ids, digests,
  plates, tail numbers, MAC and IPv6 addresses.
- **Output**: Each digit as a digit (zero rule I-60), each letter as a spelled letter (I-65).
- **Also**: `0b` is "binary" and `0o` "octal"; a 3-digit hex color after `#` is read character by character; UUID
  hyphens are silent.
- **Decided by**: none (no competing idea).
- **Coverage**: 38 rows (0.4%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-001727: `Write 0x10 to the register.` -> `Write hex one zero to the register.`
  - ex-009005: `Try ::1 for the loopback address.` -> `Try colon colon one for the loopback address.`
  - ex-006524: `Set the color to #FF8800 in the stylesheet.` ->
    `Set the color to pound F F eight eight zero zero in the stylesheet.`
- **Known exceptions**: none flagged.

### I-19 Version

- **Statement**: A dotted numeric version is spoken with "point"; a leading `v` or a written "version" is spoken
  "version" (Q7, R22).
- **Trigger**: `v1.2.3`, `3.12.4`, `2.0`, `1.2.3-rc1`, `Section 3.1.2`, after `Version`, `release`, `build`.
- **Output**: Components joined by "point"; a component is read by I-59 (1-2 digits), I-61 (3-4 digits or a year
  pair), I-60 (leading zero or 5+ digits); a pre-release suffix follows as a word (`beta`, `R C one`).
- **Decided by**: T-03.
- **Coverage**: 164 rows (1.7%); flagged: 14 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-001662: `Try 2.1-beta now.` -> `Try two point one beta now.`
  - ex-005423: `## Changes in v2.3.1` -> `Changes in version two point three point one`
  - ex-001616: `The tag 1.2.3.1900 was reused.` ->
    `The tag one point two point three point nineteen hundred was reused.`
- **Known exceptions**: none flagged.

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
- **Also**: Vanity numbers (a toll-free code and letters: `800-FLOWERS`) read their letters as a word; any other three
  digits joined to letters are a code (R56); `0800` is "oh eight hundred"; `x123` is an extension marker like `ext.`.
- **Decided by**: T-03, T-04.
- **Coverage**: 131 rows (1.3%); flagged: 2 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-000710: `Call 555-1234 now.` -> `Call five five five, one two three four now.`
  - ex-008964: `Fax: 555-1234 or (555) 987-6543.` ->
    `Fax: five five five, one two three four, or five five five, nine eight seven, six five four three.`
- **Known exceptions**: none flagged.

### I-22 Familiar and unknown dashed digit groups

- **Statement**: A familiar pattern (SSN, ZIP+4, ISBN, card number) is spoken in groups with pauses; any other
  dashed digit group says "dash" between groups (Q1, R15, R25).
- **Trigger**: Digit groups joined by `-`: SSN 3-2-4, ZIP+4, ISBN, card groups, account `1234-5678`, `SCP-049-2`,
  `12-3456`.
- **Output**: SSN, ISBN and card groups with pauses and no dash; ZIP+4 "dash" between the five and the four, each
  part by I-60; other groups by I-60 or I-61 joined by "dash". A number joined by a hyphen to a code part (a letter in
  either case, `3B`, `B2`, a Roman numeral, a capital initialism, a Greek-letter or NATO word) is an identifier on
  either side of the number (`3966-A`, `3966-Alpha`, `3966-3B`, `800-63B`), read like the same code after a prefix; the
  dash is spoken only between a digit and a number (R56).
- **Decided by**: T-03, T-04, T-11.
- **Coverage**: 156 rows (1.6%); flagged: 6 conflict, 5 misfit, 1 partial.
- **Examples**:
  - ex-001580: `Lot 049-2 is sealed.` -> `Lot zero four nine dash two is sealed.`
  - ex-002874: `Item o5-2 shipped.` -> `Item O five dash two shipped.`
  - ex-003105: `Record SCP-049-2 in the log.` -> `Record S C P zero four nine dash two in the log.`
- **Known exceptions** (3 rows labeled against the rule or an open decision):
  - ex-004196: T-02.1 says digits after letter code; label groups 855 (R24)
  - ex-004208: T-00.2 excludes two-digit-year dash date without zero padding; label reads date
  - ex-004292: T-00.2 excludes two-digit-year dash date without zero padding; label reads date

### I-23 Letter-digit identifier

- **Statement**: A token of letters and digits is spoken as its parts: letters spelled or as a word, digit runs by
  the identifier reading, the hyphen between letters and digits silent (Q1, R14).
- **Trigger**: `A4`, `B12`, `COVID-19`, `CVE-2026-1234`, `SCP-049`, `C4-26-05`, `5L`, `12B`, `3-D`, `Q3`.
- **Output**: A letter part by I-65 or as a word (L-01); a digit run by I-59 (1-2 digits), I-61 (3-4 digits) or
  I-60; `win-x64` "win X sixty four"; a Roman numeral after the code is a number with a spoken dash (`SCP-045-IV`
  "S C P zero four five dash four", R7).
- **Decided by**: T-08, T-09, T-17.
- **Coverage**: 647 rows (6.6%); flagged: 16 conflict, 3 misfit, 0 partial.
- **Examples**:
  - ex-001760: `Use version5 now.` -> `Use version five now.`
  - ex-009655: `Our 4-H club meets on Mondays.` -> `Our four H club meets on Mondays.`
  - ex-009656: `Add non-3D models to the list.` -> `Add non three D models to the list.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-004248: T-02.1 says digits after letter code; label groups 452 (R24)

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
  cue, `the 3rd of May`, weekday abbreviations, `Sept. 11`; a lower-case `may` after a number and before a word is the
  verb (R57).
- **Cues**: T-03 to T-05; a month token in any case (not the lower-case `may`) expands only next to a day or year
  number; a counted noun right after the number cancels the date (`May 5 people` "May, five people").
- **Output**: "March fifth, twenty twenty four"; day first: "the fifteenth of March"; ISO and compact dates read as
  natural dates, comma-less; the year by I-62, a two-digit year as written (`oh five`); a shape with no valid
  month/day order (`13/13/2024`) is read as numbers with the separators.
- **Decided by**: T-04, T-05, T-13.
- **Coverage**: 706 rows (7.2%); flagged: 3 conflict, 4 misfit, 2 partial.
- **Examples**:
  - ex-000639: `5 Mar.` -> `the fifth of March.`
  - ex-002487: `Sun. Mar. 5 is late.` -> `Sunday March fifth is late.`
  - ex-006283: `The hearing is set for 11/16 in the morning.` ->
    `The hearing is set for November sixteenth in the morning.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-001456: stray period after May: date or sentence end undecided

### I-26 Clock time

- **Statement**: `h:mm` is "h mm" with "oh" for a single zero, `:00` is "o'clock" up to 12 and "hundred" from 13,
  with A M and P M spelled and no conversion (Q17, R6).
- **Trigger**: `5:30`, `07:05`, `17:00`, `5 p.m.`, `2300 hours`, `6:03 PM EST`, `18:03Z`, `0000 UTC`, `12:00 noon`,
  `4.30 P. M.`, `UTC-08:00`.
- **Cues**: A time cue (`at`, `by`, `from`, am/pm, zone, `hours`) for a bare hour or 4 digits; `h.mm` is a time with
  am/pm or `at`.
- **Output**: Hours and minutes as cardinals; "o'clock" (also with a meridiem, but not for a colon-less hour); "hundred"
  for a 24-hour `:00`; `0000 UTC` "midnight U T C"; a four-digit time with a cue is military (`1530 hours` "fifteen
  thirty hours"); an ISO `T` is silent; `12:00 noon` "twelve noon"; `h:mm:ss` of a time of day "h mm and ss seconds"
  with zero seconds dropped (R26); zones and `Z` ("Zulu") per L-12; offsets are signed hours (`UTC-08:00` "U T C minus
  eight hours"); an impossible value is read as numbers.
- **Also**: An hour-only Zulu (`19Z`) is "nineteen Zulu"; a day-and-time group `29/2100Z` reads "twenty nine slash
  twenty one hundred Zulu"; a minute offset `+5:30` is "plus five thirty".
- **Decided by**: T-01, T-03, T-06.
- **Coverage**: 391 rows (4.0%); flagged: 2 conflict, 2 misfit, 3 partial.
- **Examples**:
  - ex-000549: `He pointed at 00:00 again.` -> `He pointed at midnight again.`
  - ex-000554: `She wrote 5PM on the sign.` -> `She wrote five P M on the sign.`
  - ex-004977: `Wednesdays, at 10 A. M. and 7.45 P. M.` -> `Wednesdays, at ten A M and seven forty five P M.`
- **Known exceptions**: none flagged.

### I-27 Duration

- **Statement**: A duration with unit letters is spoken as counted units joined by commas and "and" (Q35).
- **Trigger**: `5h 30m 15s`, `1 hr. 15 min.`, `00:03:42` after took or lasted, `5h30`, `5'30" per mile`.
- **Output**: Each unit expanded and pluralized; "and" before the last; a pair of non-time units (`5 lb 3 oz`) is
  two measures without "and" (I-31).
- **Also**: Fractional seconds read "point" and the digits; leading zero units of an elapsed stamp are dropped.
- **Also**: With a duration context `01:02:03` reads "one hour, two minutes and three seconds" (R26).
- **Decided by**: T-06, T-08, T-15.
- **Coverage**: 31 rows (0.3%); flagged: 1 conflict, 0 misfit, 1 partial.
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
- **Coverage**: 529 rows (5.4%); flagged: 2 conflict, 0 misfit, 1 partial.
- **Examples**:
  - ex-005808: `In '05 she graduated and moved to Boston.` -> `In oh five she graduated and moved to Boston.`
  - ex-004464: `“It was in the early ’60’s at the diggings.` -> `“It was in the early sixties at the diggings.`
  - ex-004698: `In the same way it shortened itself twenty-five miles at Black Hawk Point in 1699.` ->
    `In the same way it shortened itself twenty five miles at Black Hawk Point in sixteen ninety nine.`
- **Known exceptions**: none flagged.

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
- **Coverage**: 449 rows (4.6%); flagged: 8 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-006836: `Only $5!!!` -> `Only five dollars!!!`
  - ex-001114: `The ticket costs 5€ at the door.` -> `The ticket costs five euros at the door.`
  - ex-000421: `He pointed at $3B again.` -> `He pointed at three billion dollars again.`
- **Known exceptions**: none flagged.

### I-30 Percent and per mille

- **Statement**: `%` is "percent", `‰` is "per mille" and `bps` is "basis points".
- **Trigger**: A number followed by `%`, `percent`, `per cent`, `‰`, `bps`.
- **Output**: Number then the word; a range says it once at the end.
- **Decided by**: T-15.
- **Coverage**: 234 rows (2.4%); flagged: 1 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-000446: `She wrote % on the sign.` -> `She wrote percent on the sign.`
  - ex-006681: `It was a 100% increase, then 1,000% more.` ->
    `It was a one hundred percent increase, then one thousand percent more.`
  - ex-005214: `the combined change cost one word on the LibriSpeech subset (4.64% to 4.82%)` ->
    `the combined change cost one word on the LibriSpeech subset (four point six four to four point eight two percent)`
- **Known exceptions**: none flagged.

### I-31 Measure

- **Statement**: A number followed by a unit is spoken with the unit's name, singular or plural by I-11 (Q21).
- **Trigger**: Number and a symbol or abbreviation of L-05 (`km`, `ft.`, `kg`, `mph`, `°C`, `5'10"`, `m²`, `µg/m³`,
  `KB`, `GiB`, `kt`); a bare unit with no number.
- **Output**: Number per I-43, unit per L-05 (compound units "per", "squared", "cubic"); a converted value in
  parentheses is spoken in full after the first, the parentheses are pauses and no word is inserted (`2 m (6.6 ft)`
  "two meters, six point six feet"); a unit symbol alone in parentheses after the unit it repeats is spoken as its
  unit name (`(ft³/s)`, R47); a temperature says
  "degrees"; feet and inches "five foot ten"; a range says the unit once at the end (`65° to 68° F`); `per kg` is
  singular; a bare unit is expanded too.
- **Decided by**: T-08, T-10, T-15.
- **Coverage**: 1001 rows (10.2%); flagged: 9 conflict, 4 misfit, 6 partial.
- **Examples**:
  - ex-001214: `The limit is five kg.` -> `The limit is five kilograms.`
  - ex-000453: `He pointed at 1.0 kg again.` -> `He pointed at one point zero kilograms again.`
  - ex-008624: `Gravity pulls at 9.8 m/s² near the ground.` ->
    `Gravity pulls at nine point eight meters per second squared near the ground.`
- **Known exceptions**: none flagged.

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
  "over" (`22/7` "twenty two over seven"); improper fractions below that are named ("five halves"); "of a" is kept when
  it is written and never added (R41: `1/2 mile` "one half mile", `1/2 of a cup` "one half of a cup").
- **Decided by**: T-05.
- **Coverage**: 292 rows (3.0%); flagged: 3 conflict, 3 misfit, 2 partial.
- **Examples**:
  - ex-004933: `⅓ cup molasses` -> `one third of a cup molasses`
  - ex-006252: `Take a 1/2-hour walk after lunch.` -> `Take a one half hour walk after lunch.`
  - ex-006473: `The pie was split 1/2 and 1/2.` -> `The pie was split one half and one half.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-002376: T-05.14 says numerator 20 or more reads over; label names it

### I-34 Range

- **Statement**: Two numbers or names joined by a dash or en dash are a range; "through" for contiguous sets, "to"
  for months and quantities, "and" after `between`, a list for a chain (Q12, R13).
- **Trigger**: `9–5`, `10-20`, `Mon-Fri`, `1990-1999`, `5-10 minute`, `$5–$10`, `between 5-10`, `steps 1-2-3`,
  `a-b`.
- **Output**: "through" for pages, lines, grades, weekdays, citations and the days of one month (`1st-3rd of June`);
  "to" otherwise (months, a span from one month to another such as `January 1–May 17`, quantities, years, `<0-903>`);
  `between 5-10` "between five and ten"; `steps 1-2-3` "steps one, two, three"; a unit once at the end (Q34), a percent
  range once; a year range reads both years.
- **Also**: A slash year pair (`2024/25`) and an ellipsis between numbers (`1…5`) read "to"; `between 8 to 10` is
  "between eight and ten". A typed hyphen between a number and a number with a code letter glued to it (`3966-3B`,
  `800-63B`) is no range but an identifier with a dash (R56); an en dash keeps the range (`5–10D`), and so do a unit, a
  times sign and a meridiem after the second number (`10-20kg`, `5-10x`, `10-12pm`).
- **Decided by**: T-04, T-14.
- **Coverage**: 304 rows (3.1%); flagged: 3 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-000684: `I saw a–b in the notes.` -> `I saw a to b in the notes.`
  - ex-001478: `She counted 1,23–5 in total.` -> `She counted one comma two three to five in total.`
  - ex-001477: `Try 1–2D views of the scene.` -> `Try one to two D views of the scene.`
- **Known exceptions**: none flagged.

### I-35 Ratio, odds, scale and resolution

- **Statement**: Two numbers joined by `:`, `/`, `-` or `x` after a ratio, odds, scale, mix or screen cue are spoken
  "to" or "by" (Q24).
- **Trigger**: `16:9`, `3:2`, `3:2:1 mix`, `5/2 to win`, `1:50 scale`, `1920x1080`, `50/1 odds`, `2x4`.
- **Output**: "to" for a ratio, odds, scale or mix; "by" for a size or resolution, each side a cardinal or a pair
  reading (I-61); a three-term ratio reads "to ... to".
- **Decided by**: T-05, T-06, T-07.
- **Coverage**: 63 rows (0.6%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-001724: `Draw a 5x5 grid.` -> `Draw a five by five grid.`
  - ex-008683: `Buy 2x4 lumber for the frame.` -> `Buy two by four lumber for the frame.`
  - ex-005571: `The mix is 3:2:1 sand, gravel, and cement.` ->
    `The mix is three to two to one sand, gravel, and cement.`
- **Known exceptions**: none flagged.

### I-36 Score and record

- **Statement**: Two numbers after a score verb or sports noun are spoken "to"; a record or tally says "and"
  (Q24).
- **Trigger**: `won 4-2`, `102-98`, `2:1`, `7-2 record`, `3-5 start`, `10-10 at halftime`, `0-0`.
- **Output**: "four to two"; a record "seven to two"; a tie "zero to zero" (R42).
- **Also**: A score cue (L-10) decides; `went 5-0` "went five to zero".
- **Decided by**: T-04, T-05, T-06.
- **Coverage**: 46 rows (0.5%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-001535: `She won 3-2` -> `She won three to two`
  - ex-006400: `The team's record is 10-2.` -> `The team's record is ten to two.`
  - ex-008136: `He won the set 6:4 in under an hour.` -> `He won the set six to four in under an hour.`
- **Known exceptions**: none flagged.

### I-37 Count pair and idioms

- **Statement**: Two numbers that count something are spoken "of", "out of" or "over"; fixed idioms drop the
  connector (Q24, L-17).
- **Trigger**: `3/4 jobs passed`, `5/5 overall`, `Slide 3/10`, `120/80`, `24/7`, `9/11 attacks`, `50/50`, `70/30`.
- **Cues**: A counter noun (page, step, file, slide) gives "of"; a rating or counted success noun gives "out of"; a
  blood-pressure noun gives "over"; an idiom on L-17 is read as two numbers.
- **Output**: "three out of four", "slide three of ten", "one twenty over eighty", "twenty four seven".
- **Decided by**: T-05, T-07.
- **Coverage**: 94 rows (1.0%); flagged: 6 conflict, 0 misfit, 1 partial.
- **Examples**:
  - ex-006362: `Score: 7/10.` -> `Score: seven out of ten.`
  - ex-008310: `We remember 9/11 every year.` -> `We remember nine eleven every year.`
  - ex-006294: `In the days after 9/11, airports changed.` -> `In the days after nine eleven, airports changed.`
- **Known exceptions**: none flagged.

### I-38 Coordinates and angles

- **Statement**: A degrees-minutes-seconds or decimal-degree coordinate is spoken with "degrees", "minutes",
  "seconds" and the direction word.
- **Trigger**: `36° 15′ 20″ N`, `40.7128° N`, `23.1N 49.8W`, `Lat. 5° 14' N`.
- **Output**: Counts per I-43, unit words, `N` "North".
- **Decided by**: none (no competing idea).
- **Coverage**: 31 rows (0.3%); flagged: 0 conflict, 0 misfit, 2 partial.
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
- **Coverage**: 84 rows (0.9%); flagged: 1 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-009701: `The verse is Psalm 23:4.` -> `The verse is Psalm twenty three four.`
  - ex-006907: `Rev. 21:4 promises comfort.` -> `Revelation twenty one four promises comfort.`
  - ex-009706: `1 Cor. 13:4 defines love.` -> `First Corinthians thirteen four defines love.`
- **Known exceptions**: none flagged.

### I-40 Ordinal

- **Statement**: A numeric ordinal (`2nd`) is spoken as its ordinal word, whatever suffix is written.
- **Trigger**: `1st`, `22d`, `the 3rd of`, `0th`, `11st`, `01st`.
- **Output**: I-63; the value decides, not the suffix (`01st` "first", R50).
- **Decided by**: none (no competing idea).
- **Coverage**: 291 rows (3.0%); flagged: 2 conflict, 0 misfit, 1 partial.
- **Examples**:
  - ex-006056: `Was she 2nd?` -> `Was she second?`
  - ex-004638: `down to his 79th year, in which this is written.` ->
    `down to his seventy ninth year, in which this is written.`
  - ex-004406: `The next day, 7th December, they stopped for a quarter of an hour at Green River station.` ->
    `The next day, the seventh of December, they stopped for a quarter of an hour at Green River station.`
- **Known exceptions**: none flagged.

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
- **Coverage**: 314 rows (3.2%); flagged: 1 conflict, 1 misfit, 1 partial.
- **Examples**:
  - ex-003527: `It launched from Operations and Support Building II at Kennedy Space Center in Florida.` ->
    `It launched from Operations and Support Building two at Kennedy Space Center in Florida.`
  - ex-000092: `Take Vitamin C, Type D, Level V, Chapter I, Malcolm X and Generation X.` ->
    `Take Vitamin C, Type D, Level five, Chapter one, Malcolm X and Generation X.`
  - ex-005559: `Read Chapter IV before the 3-1 comeback story on page 12.` ->
    `Read Chapter four before the three to one comeback story on page twelve.`
- **Known exceptions**: none flagged.

### I-42 Regnal numeral

- **Statement**: A Roman numeral after a ruler's, pope's or person's name is an ordinal with "the" (R7).
- **Trigger**: `Henry VIII`, `Pope John Paul II`, `Elizabeth II`, `Henry Ford II`.
- **Cues**: A name or title (L-16) before it; the numeral is an initial before a capitalized word (`Henry V. Smith`)
  and regnal at a clause end (`wrote Henry V.`).
- **Output**: "Henry the eighth"; ordinal by I-63.
- **Decided by**: T-09.
- **Coverage**: 137 rows (1.4%); flagged: 1 conflict, 0 misfit, 2 partial.
- **Examples**:
  - ex-002083: `Henry VIII's` -> `Henry the eighth's`
  - ex-001983: `Pope John Paul II and Pope John XXIII` -> `Pope John Paul the second and Pope John the twenty third`
  - ex-001995: `King of the Large Old Hill II and the Kings Zog II` ->
    `King of the Large Old Hill the second and the Kings Zog the second`
- **Known exceptions**: none flagged.

### I-43 Plain numbers

- **Statement**: A number with no other cue is a cardinal; a decimal point is "point"; a leading minus is "minus";
  thousands separators are ignored; a leading zero and an identifier of 5 or more digits are read digit by digit
  (Q5, Q14, Q19, R16).
- **Trigger**: `42`, `1,234`, `3.14`, `.5`, `-5`, `000123`, `100000`, `5 million`, `1,23`, `1_000`.
- **Output**: I-59, I-64, I-60; a magnitude word is kept; a comma that is not a thousands separator is "comma"
  between groups.
- **Also**: Space-grouped digits (`76 483 522`) are one number; a typo `6, 000` keeps the comma and space.
- **Decided by**: T-03, T-15.
- **Coverage**: 1225 rows (12.5%); flagged: 6 conflict, 2 misfit, 7 partial.
- **Examples**:
  - ex-000851: `Item 5.` -> `Item five.`
  - ex-006716: `She said “5 minutes” twice.` -> `She said “five minutes” twice.`
  - ex-001073: `The box was labeled 1000 on the side.` -> `The box was labeled one thousand on the side.`
- **Known exceptions** (1 row labeled against the rule or an open decision):
  - ex-002439: math digit left unfolded; I-01 folds look-alike digits

### I-44 Math, exponents and operators

- **Statement**: Operators between operands are spoken as words, and scientific notation reads "times ten to the"
  (R18, R19).
- **Trigger**: `5 - 3 = 2`, `a=b`, `3 * -2`, `2 ** 10`, `x^2`, `10^8`, `3e-4`, `1e5`, `x/y`, `O(n^2)`, `<`, `>`, `+-`.
- **Cues**: Spaces around `-`; operands on both sides; a calculation verb (`Evaluate 9-5`) makes a glued dash
  "minus".
- **Output**: Operator words (L-07); `±` "plus or minus"; `10^8` "ten to the eighth", `x^2` "x squared", `x^3` "x
  cubed", `10^100` "ten to the one hundredth" (R30); `3e-4` "three times ten to the minus fourth"; `x/y` "x over y".
- **Also**: `f(x)` "f of x", `5!` "five factorial", a negative exponent `10^-3` "ten to the minus third", superscripts
  "cubed" and "to the sixth", big-O `O(n)` "O of n", an en dash as minus, a trailing `5-` "five minus".
- **Decided by**: T-04, T-07, T-12, T-15.
- **Coverage**: 211 rows (2.2%); flagged: 1 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-006598: `Pair A+B with C+D.` -> `Pair A plus B with C plus D.`
  - ex-006627: `If x = 3, the check passes.` -> `If x equals three, the check passes.`
  - ex-000526: `She wrote 3 x 4 = 12 on the sign.` -> `She wrote three times four equals twelve on the sign.`
- **Known exceptions**: none flagged.

### I-45 Times sign

- **Statement**: `x` or `×` after a number is "times" for a multiple and "by" between measures.
- **Trigger**: `10x`, `2x speed`, `5 cats x 3`, `3 x 4 = 12`, `3ft × 4ft`.
- **Cues**: A counted noun or a bare number before `x`, or `x` before `=`, means "times"; a unit, size noun or
  dimension means "by"; a fixed idiom (`24x7`) drops the connector.
- **Output**: "times" or "by".
- **Decided by**: T-07.
- **Coverage**: 70 rows (0.7%); flagged: 1 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-006727: `Repeat it 3x.` -> `Repeat it three times.`
  - ex-001480: `The span was 5–10x in total.` -> `The span was five to ten times in total.`
  - ex-001904: `Order 3ft × 4ft and 1,000m x 2.` -> `Order three feet by four feet and one thousand meters by two.`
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
- **Coverage**: 814 rows (8.3%); flagged: 11 conflict, 3 misfit, 2 partial.
- **Examples**:
  - ex-003073: `Mr Smith` -> `Mister Smith`
  - ex-002132: `Avg price and Govt policy and Univ students and Incl tax.` ->
    `Average price and Government policy and University students and Including tax.`
  - ex-007306: `Ms. Rivera spoke at the Jackson, MS event.` -> `Miz Rivera spoke at the Jackson, Mississippi event.`
- **Known exceptions**: none flagged.

### I-47 Latin and reference abbreviations

- **Statement**: A Latin or reference abbreviation is expanded from a list (R8).
- **Trigger**: `e.g.`, `i.e.`, `cf.`, `a.k.a.`, `etc.`, `&c.`, `viz.`, `et al.`.
- **Output**: "for example", "that is", "compare", "also known as", "et cetera".
- **Decided by**: T-10.
- **Coverage**: 101 rows (1.0%); flagged: 3 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-004858: `Wo, See Yup, &c.` -> `Wo, See Yup, et cetera.`
  - ex-007102: `Spears, bows, &c. were sold at the market.` -> `Spears, bows, et cetera were sold at the market.`
  - ex-006866: `Compare the results (cf. Table 3).` -> `Compare the results (compare Table three).`
- **Known exceptions**: none flagged.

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
- **Coverage**: 1344 rows (13.7%); flagged: 10 conflict, 10 misfit, 2 partial.
- **Examples**:
  - ex-007510: `She sells a SaaS product.` -> `She sells a sass product.`
  - ex-008198: `The a.m. shift starts early.` -> `The A M shift starts early.`
  - ex-002216: `A MIX tape, a CIVIL case, a DID patient and a MILD cold.` ->
    `A MIX tape, a CIVIL case, a D I D patient and a MILD cold.`
- **Known exceptions** (3 rows labeled against the rule or an open decision):
  - ex-001955: valid numerals MIX, MI, DC, MD after Class are spelled; T-09.3 says cardinal
  - ex-002877: T-09.3: letter code before a numeral reads cardinal; label spells I V
  - ex-008454: L-05 lists psi as pounds per square inch; label spells letters

### I-50 Letter compound and slash

- **Statement**: `/` between words is "or"; between curated letter compounds it is dropped or says "and"; other pairs
  say "slash" (Q16).
- **Trigger**: `he/she`, `TCP/IP`, `A/B`, `I/O`, `N/A`, `US/UK`, `and/or`, `Q&A`, `TL;DR`, `w/o`.
- **Output**: "he or she", "T C P I P", "not applicable", "U S slash U K"; `and/or` "and or"; `Q&A` "Q and A".
- **Also**: A slash between names or letter groups that are not on L-03 says "slash" (`ACME/DOE` "ACME slash D O E",
  R34). A slash pair whose every part is a switch-state word on L-03 (kind `state`) is read as the words and not
  spelled (`ON/OFF` "ON slash OFF", `YES/NO` "YES slash NO", `IN/OUT`), in either order; the same words alone, or
  next to a word that is not listed, are left to T-10 (the state codes `Portland, OR` and `Indianapolis, IN` stay the
  states) (R53).
- **Decided by**: T-12, T-14.
- **Coverage**: 108 rows (1.1%); flagged: 1 conflict, 0 misfit, 1 partial.
- **Examples**:
  - ex-006435: `Salary: N/A` -> `Salary: not applicable`
  - ex-006440: `Check the I/O errors in the log.` -> `Check the I O errors in the log.`
  - ex-008026: `S/N 00417 is on the back panel.` -> `Serial number zero zero four one seven is on the back panel.`
- **Known exceptions**: none flagged.

### I-51 Places

- **Statement**: A state or territory code after a city and compass letters expand; `D C` is spelled (Q22).
- **Trigger**: `Portland, OR`, `Virginia City, M.T.`, `Washington, DC`, `Main St NW`, `E. S. E.` bearings, `Hwy 1 N`.
- **Output**: State names (L-08), compass words; `D C` spelled.
- **Decided by**: T-08.
- **Coverage**: 200 rows (2.0%); flagged: 4 conflict, 0 misfit, 1 partial.
- **Examples**:
  - ex-007301: `Omaha, NE has a big zoo.` -> `Omaha, Nebraska has a big zoo.`
  - ex-007307: `Offices are in Austin, TX; Denver, CO; and Salem, OR.` ->
    `Offices are in Austin, Texas; Denver, Colorado; and Salem, Oregon.`
  - ex-007336: `Dr. Lane lives on Lane Dr. in Seattle, WA.` -> `Doctor Lane lives on Lane Drive in Seattle, Washington.`
- **Known exceptions**: none flagged.

### I-52 Addresses

- **Statement**: In an address street types and unit words expand, a ZIP code is read by the zero rule and a house
  number is an identifier (Q22, R25).
- **Trigger**: `Main St`, `Pine Dr.`, `Apt. 4B`, `Ste. 12`, `Seattle, WA 98101`, `1200 Pennsylvania Ave. NW`.
- **Output**: Street types and unit words per L-08; ZIP by I-60 ("nine oh two one oh"); house numbers by I-61.
- **Decided by**: T-10.
- **Coverage**: 185 rows (1.9%); flagged: 9 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-002467: `Walk down Elm Ln. today.` -> `Walk down Elm Lane today.`
  - ex-002134: `They St. said so. They Dr. said so.` -> `They Street said so. They Doctor said so.`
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
- **Coverage**: 437 rows (4.5%); flagged: 9 conflict, 1 misfit, 1 partial.
- **Examples**:
  - ex-000145: `(+) and a +b` -> `plus and a plus b`
  - ex-000298: `She wrote +3 on the sign.` -> `She wrote plus three on the sign.`
  - ex-006612: `Her plus/minus rating was +3 last night.` -> `Her plus or minus rating was plus three last night.`
- **Known exceptions**: none flagged.

### I-54 `#` sign

- **Statement**: `#` is "hashtag" on a tag, "number" before an identifier number, "pound" for a preprocessor
  directive or hex color and "hash" in a URL fragment (Q30, R21).
- **Trigger**: `#5`, `#sunset`, `#2026 challenge`, `20#`, `press #`, `#include`, `#ff8800`, `page.html#intro`.
- **Output**: As stated; `#2026 challenge` "hashtag twenty twenty six challenge"; `#include` "pound include";
  `#ff8800` "pound F F eight eight zero zero"; `Item #: 5` "Item number: five"; `C#` is "C sharp".
- **Decided by**: T-12.
- **Coverage**: 94 rows (1.0%); flagged: 1 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-001809: `Item # Title` -> `Item number Title`
  - ex-006146: `Item # 5 is out of stock.` -> `Item number five is out of stock.`
  - ex-001572: `Open item #1-3 first.` -> `Open item number one dash three first.`
- **Known exceptions**: none flagged.

### I-55 Plural of letters and numbers

- **Statement**: A plural of an initialism is its letters plus `s` in the form the phonemizer reads correctly; a
  plural of a number is the plural of its reading, a decade being the plural of a year (R9).
- **Trigger**: `CSPs`, `PhDs`, `CEOs`, `5s`, `90s`, `'90s`, `1990s`, `00s`, `1995s`.
- **Output**: "C S Ps", "P H Ds", "C E Os" (a plain `s`, R31, to verify with the phonemizer); "fives",
  "nineties", "nineteen nineties", "two thousands"; word acronyms keep the plain suffix (`NASAs`). A listed or
  spelled initialism that ends in the letter S or X and takes `es` (`OSes`, `PBXes`) is its letters with the last one
  said as the plural of its name ("O Esses", "P B Exes"): "O Ses" would be read as a word (R53).
- **Decided by**: T-08, T-16.
- **Coverage**: 235 rows (2.4%); flagged: 2 conflict, 1 misfit, 1 partial.
- **Examples**:
  - ex-009524: `The ’60’s were loud.` -> `The sixties were loud.`
  - ex-000968: `Pop was big in the 1990's.` -> `Pop was big in the nineteen nineties.`
  - ex-005679: `Flappers defined the roaring '20s for a generation.` ->
    `Flappers defined the roaring twenties for a generation.`
- **Known exceptions**: none flagged.

### I-56 Possessive of letters and numbers

- **Statement**: A possessive of an initialism is its letters plus `'s`; a possessive of a word acronym is the word
  plus `'s`; a possessive 4-digit year is the year plus `'s` (R48).
- **Trigger**: `FBI's`, `CEOs'`, `NASA's`, `3's`.
- **Output**: "F B I's", "C E O's", "NASA's".
- **Decided by**: T-16.
- **Coverage**: 57 rows (0.6%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-001729: `The 747's wings are long.` -> `The seven forty seven's wings are long.`
  - ex-007543: `The EU's rules take effect in May.` -> `The E U's rules take effect in May.`
  - ex-002836: `Agent O5-2's desk is empty.` -> `Agent O five dash two's desk is empty.`
- **Known exceptions**: none flagged.

### I-57 Hyphen speaking

- **Statement**: A prefix hyphen, a letter-digit hyphen and a letter-letter hyphen are silent; a hyphen between digit
  groups, inside a URL, path or file name is "dash"; a `--` in a command or code context is "dash dash", and a
  spaced `--` in prose is a typed em dash, a pause (Q1, Q27, R14).
- **Trigger**: `-` in `pre-SCP`, `CPU-bound`, `ex-FBI`, `B-52`, `CC-BY`, `win-x64`, `12-year-old`, `pre-`,
  `my-site.dev`, `--`, `093--7`.
- **Cues**: Inside I-16, I-17 or between two digit groups: "dash"; a prefix, a compound, letter-digit or
  letter-letter: silent; a dangling hyphen (`pre- and post-`) is silent; a doubled hyphen inside a code is one
  hyphen; a number-unit compound has a silent hyphen (R38: `12-month` "twelve month"); the hyphen of a written compound
  number is silent (R44: `twenty-five` "twenty five"); a lone capital letter beside a word or after an unlisted capital
  run is spoken as the letter apart (R52: `Class-A` "Class A", `GRU-P's` "G R U P's") unless the compound is on L-03.
- **Output**: "dash", "dash dash", a pause (the em dash) or nothing; `---` in code is "dash dash dash"; a hyphen
  between ordinary words is unchanged.
- **Decided by**: T-11.
- **Coverage**: 466 rows (4.7%); flagged: 13 conflict, 2 misfit, 4 partial.
- **Examples**:
  - ex-002897: `The prefix pre- is short.` -> `The prefix pre is short.`
  - ex-005636: `The rollout is planned for mid-2027 in most regions.` ->
    `The rollout is planned for mid twenty twenty seven in most regions.`
  - ex-005136: `A heteronym sentence becomes a row of the regression overlay, data/text-en/regression.tsv.` ->
    `A heteronym sentence becomes a row of the regression overlay, data slash text dash en slash regression dot T S V.`
- **Known exceptions**: none flagged.

### I-58 Shouted text

- **Statement**: An all-capital run is normalized like ordinary text, but its ordinary words stay words and the words
  that replace numbers stay lower case.
- **Trigger**: Runs of capitals: `RUN THE CLI NOW`, `CHAPTER XIV.`, `SHIP TO: 123 MAIN ST`.
- **Cues**: A run with ordinary words (including vowel-less ones such as BY, WHY, L-15) is shouted; ambiguous
  listed words (AM, IT, US, WHO) stay words in it unless a number, `the` or a preposition precedes; unambiguous
  listed ones (FBI) are still spelled.
- **Output**: Numbers and abbreviations expand (`NOVEMBER twenty twenty six`, `WORLD WAR two`).
- **Decided by**: T-08, T-10.
- **Coverage**: 153 rows (1.6%); flagged: 3 conflict, 3 misfit, 3 partial.
- **Examples**:
  - ex-003697: `WIND (MPH)` -> `WIND (miles per hour)`
  - ex-003648: `.REST OF THIS AFTERNOON...Partly sunny with a 20 percent chance of rain.` ->
    `.REST OF THIS AFTERNOON...Partly sunny with a twenty percent chance of rain.`
  - ex-002193: `ALMOST PRE-SCP-035 LEVELS.` -> `ALMOST PRE S C P zero three five LEVELS.`
- **Known exceptions** (3 rows labeled against the rule or an open decision):
  - ex-003703: bare 1873 has no year cue (R16, R32); label reads a year
  - ex-003705: legend hyphen: T-12.1 bullet beats T-12.2; label speaks minus
  - ex-007709: L-15 ID stays a word in a shouted run; label spells it

## 6. Verbalizers

### I-59 Cardinal

- **Statement**: A whole number is its cardinal words in American style, with no "and".
- **Output**: `1234` "one thousand two hundred thirty four"; `0` "zero"; `1000` "one thousand".
- **Decided by**: T-01, T-16.
- **Coverage**: 5026 rows (51.2%); flagged: 63 conflict, 13 misfit, 12 partial.
- **Examples**:
  - ex-004688: `And he ranked A 1, too.` -> `And he ranked A one, too.`
  - ex-006725: `She drives a 4x4.` -> `She drives a four by four.`
  - ex-009458: `The disk is 50% full.` -> `The disk is fifty percent full.`
- **Known exceptions**: none flagged.

### I-60 Digit by digit and the zero rule

- **Statement**: Digits are spoken one at a time, and the zero rule applies everywhere digits are spoken singly: a
  single zero among other digits is "oh" (also at the start of a phone group), a zero that starts the whole number or
  version component, a repeated zero and a zero standing alone are "zero" (Q8b, R25). The number of a designation of the
  shape D00D is not read digit by digit (T-02.5, R55).
- **Trigger**: Identifiers of 5 or more digits, phone and ZIP groups, IP octets, hex and hash strings, leading-zero
  numbers.
- **Output**: `90210` "nine oh two one oh"; `62704-1234` "six two seven oh four dash one two three four"; `3007`
  "three zero zero seven"; `04` "zero four"; `0199` in a phone number "oh one nine nine".
- **Decided by**: T-01, T-02, T-04.
- **Coverage**: 711 rows (7.2%); flagged: 5 conflict, 5 misfit, 1 partial.
- **Examples**:
  - ex-001823: `Read 033-Safe now` -> `Read zero three three Safe now.`
  - ex-000726: `She wrote +33 1 23 45 67 89 on the sign.` ->
    `She wrote plus three three, one, two three, four five, six seven, eight nine on the sign.`
  - ex-009093: `The variable x123 holds the count.` -> `The variable x one two three holds the count.`
- **Known exceptions**: none flagged.

### I-61 Grouped reading

- **Statement**: A digit string is spoken in groups of two: a 3-digit string is a digit plus a pair; a 4-digit string
  is two pairs when neither pair starts with 0 and the pairs say no more syllables than the digits (L-22, ties go to
  pairs); round hundreds are "X hundred" (Q5, Q8, Q26, R12). The number of a designation of the shape D00D is the
  cardinal (`SCP-5001` "five thousand one", T-02.5, R55).
- **Output**: `128` "one twenty eight"; `1234` "twelve thirty four"; `3007` and `2048` digits; `1500` "fifteen
  hundred"; `1000` "one thousand", `3000` "three thousand"; line and page numbers `120` "one twenty".
- **Decided by**: T-01, T-02.
- **Coverage**: 457 rows (4.7%); flagged: 13 conflict, 6 misfit, 2 partial.
- **Examples**:
  - ex-000273: `about 1500 people` -> `about fifteen hundred people`
  - ex-009768: `He loved Fahrenheit 451 and Windows 95.` ->
    `He loved Fahrenheit four fifty one and Windows ninety five.`
  - ex-000199: `Item SCP-184 and A-1 and SCP-049.` -> `Item S C P one eighty four and A one and S C P zero four nine.`
- **Known exceptions**: none flagged.

### I-62 Year reading

- **Statement**: A year is two pairs; 2000 to 2009 are "two thousand ..."; round centuries are "X hundred" (Q11).
- **Output**: `1905` "nineteen oh five"; `2010` "twenty ten"; `2005` "two thousand five"; `1900` "nineteen hundred".
- **Decided by**: T-01, T-16.
- **Coverage**: 1045 rows (10.7%); flagged: 2 conflict, 4 misfit, 3 partial.
- **Examples**:
  - ex-005884: `In 1999.` -> `In nineteen ninety nine.`
  - ex-004622: `"Paris, January 31, 1783."` -> `"Paris, January thirty first, seventeen eighty three."`
  - ex-000611: `The label says 15 March 2027 near the door.` ->
    `The label says the fifteenth of March twenty twenty seven near the door.`
- **Known exceptions**: none flagged.

### I-63 Ordinal words

- **Statement**: An ordinal is the cardinal with its last word turned into an ordinal word.
- **Output**: `first`, `second`, `twenty third`, `one hundredth`, `zeroth`.
- **Decided by**: none (no competing idea).
- **Coverage**: 1066 rows (10.9%); flagged: 6 conflict, 4 misfit, 5 partial.
- **Examples**:
  - ex-000639: `5 Mar.` -> `the fifth of March.`
  - ex-003322: `The party starts on Jan. 5 at noon.` -> `The party starts on January fifth at noon.`
  - ex-004419: `had been arrested, on the 17th day of December, at Edinburgh.` ->
    `had been arrested, on the seventeenth day of December, at Edinburgh.`
- **Known exceptions**: none flagged.

### I-64 Decimal

- **Statement**: A decimal reads the integer part, "point", then each fraction digit; a missing integer part is
  "zero" (Q19).
- **Output**: `3.14` "three point one four"; `.5` "zero point five"; `.300` "point three hundred"; `3,14` "three
  comma one four".
- **Also**: Space-grouped fraction digits are read as plain digits.
- **Also**: In a batting average `.300` reads "point three hundred"; every other leading point is "zero point" (R36).
- **Decided by**: T-03.
- **Coverage**: 515 rows (5.2%); flagged: 3 conflict, 1 misfit, 3 partial.
- **Examples**:
  - ex-009690: `1.1 Scope of the Agreement` -> `One point one Scope of the Agreement`
  - ex-001750: `We raised 1.5M in seed funding.` -> `We raised one point five million in seed funding.`
  - ex-005373: `0.1 + 0.2 != 0.3 in binary floating point.` ->
    `Zero point one plus zero point two is not equal to zero point three in binary floating point.`
- **Known exceptions**: none flagged.

### I-65 Letter spelling

- **Statement**: A letter is spoken by its name with spaces between letters (Q3, Q6).
- **Output**: `FBI` "F B I".
- **Decided by**: T-09.
- **Coverage**: 2305 rows (23.5%); flagged: 21 conflict, 10 misfit, 4 partial.
- **Examples**:
  - ex-007911: `Chapter VX is a misprint.` -> `Chapter V X is a misprint.`
  - ex-008198: `The a.m. shift starts early.` -> `The A M shift starts early.`
  - ex-007063: `C. S. Lewis and T. S. Eliot were friends.` -> `C S Lewis and T S Eliot were friends.`
- **Known exceptions**: none flagged.

### I-66 Spoken separators

- **Statement**: Punctuation inside a technical token has a spoken name (L-11).
- **Output**: dot, slash, colon, dash, underscore, at, tilde, star, backslash.
- **Decided by**: T-05, T-06.
- **Coverage**: 548 rows (5.6%); flagged: 6 conflict, 4 misfit, 2 partial.
- **Examples**:
  - ex-009366: `Add -v for details.` -> `Add dash v for details.`
  - ex-008159: `Seat 12:3 was empty all night.` -> `Seat twelve colon three was empty all night.`
  - ex-009428: `Write &lt;b&gt; in the page.` -> `Write ampersand l t semicolon b ampersand g t semicolon in the page.`
- **Known exceptions**: none flagged.

### I-67 Case of spoken words

- **Statement**: A spoken number or expansion is lower case, except at the start of a sentence or list item and in a
  few proper names (`World War Two`); inside a shouted run it stays lower case. A number already written as words
  stays as written and a sentence-initial digit reads normally and is capitalized (`Twenty-five people` and
  `25 people` both give "Twenty five people", R44).
- **Output**: "Five. Preheat ..."; "WORLD WAR two"; "NOVEMBER twenty twenty six".
- **Decided by**: none (no competing idea).
- **Coverage**: 167 rows (1.7%); flagged: 1 conflict, 3 misfit, 0 partial.
- **Examples**:
  - ex-002194: `He fought in WWII.` -> `He fought in World War Two.`
  - ex-000646: `We finished in May. 5 people stayed.` -> `We finished in May. Five people stayed.`
  - ex-005298: `1,200/1,248 tests passed; 48 were skipped.` ->
    `One thousand two hundred out of one thousand two hundred forty eight tests passed; forty eight were skipped.`
- **Known exceptions**: none flagged.

## Decision table

Wherever two or more ideas can claim the same text, exactly one group below applies. Within a group the tests are
applied **in order; the first test that matches decides; the last rule is the default**. A test names a cue the
text itself contains (a word, a shape or a value range); no test depends on how common a reading is. A "counted
noun" is a plural noun that the number counts (`people`, `rooms`, `files`); a "head" is a word from L-10.

### T-00 Numeric date test (R3)

Used by T-03.6, T-04.1 and T-05.2 so that dotted, slashed and dashed dates follow one rule. A dotted group whose
first number has 4 digits (`2026.12.07`) never reaches this test: it is a version by T-03.6 (Q7).

1. A year-first shape `yyyy-mm-dd` or `yyyy/mm/dd` (not `yyyy.mm.dd`, no leading minus) with month 1 to 12 and day
   1 to 31 -> date, spoken month day year.
2. Three groups with the year last (4 digits, or 2 digits when every group is zero-padded or the separator is `/`):
   try the primary order first, day first for `.` and month first for `/` and `-` (Q32); if its month is 1 to 12 and
   its day 1 to 31 -> date (also 2/30 and 31 June: the day need not exist).
3. Otherwise try the other order; if it is valid -> date, spoken in that order (`12.25.2024` "December twenty
   fifth twenty twenty four", `25/12/2024` "the twenty fifth of December twenty twenty four").
4. A leading minus before the groups (`-12/25/2024`) or a 4-digit year group that starts with 0 (`0999`) -> not a
   date: the numbers read as written (rules 1 to 3 do not apply to these shapes).
5. Default (no valid order: `13/13/2024`, `2024-13-01`) -> literal: the numbers with the separator spoken ("slash",
   "dash", "dot"), by T-01 to T-02 for the digits.

### T-01 Bare digit group of 3 or more digits

1. An identifier cue before the number (L-10), a street number before a street type, a number after a street name or
   an address dash (`Road—249`), a code-constant cue (`HTTP`, `status`, `error`, `exit code`), an aircraft model
   on L-17 (`747`, `737`), or a call, dial or text cue before it -> identifier (I-09): reading by T-02.
2. A comma thousands separator -> value: full cardinal (I-59); a currency sign -> value; a round hundred from 1100 to
   9900 written without a comma, after a currency sign or before a counted noun or a unit -> "N hundred" (I-61).
3. A time cue (`at`, `by`, `wake`, `hours`, `UTC`, `GMT`, `Zulu`) and exactly 4 digits that make a valid hour and minute
   (hour 0 to 24, a leading zero is "zero": `0530` "zero five thirty") -> military time (I-26).
4. A year cue (I-10: also after a title comma, `for`, `to`, `born`, `died`, `dated`, `the date`, and after a dash in
   a standard id) -> year (I-62); a counted noun, unit, `%` or magnitude word right after the number cancels the
   cue, unless that noun starts a new clause or the number dates the noun (`1995 dollars`). A sentence-final period is
   no obstacle (`We met in 2024.`); a capitalized name word or a numbered place name (`Site-19 1993`) before the number
   is a title cue, an all-capital code (`SCP-3966 1993`) or a one-letter head (`B-12 1993`) is not (R58).
5. A quantity word before (`over`, `nearly`, `only`), or a counted noun, unit, `%` or magnitude word after ->
   value: cardinal (I-59).
6. Exactly 4 digits that are a round hundred from 1100 to 9900 and no other cue -> "N hundred" (I-61, R32); any
   other 3 to 5 digits and no other cue -> full cardinal (I-59, R16, R32).
7. Three to six digits after `PR`, `issue` or `pull request` -> an issue or pull request number, a digit and pairs like
   `#3617` (I-60, R64).
8. Three to six digits after `ending in`, `ends in` or `last four` (not an exact thousand) -> the ending of a card or
   account number, digit by digit (I-60, R71).
9. Default (6 or more digits) -> digit by digit (I-60).

### T-02 Identifier reading of 3 or more digits

1. After a letter code and 4 or more digits (`SCP-2000`, `CMS-6100`) -> digit by digit (I-60); 3 digits follow rule 2
   (`STS-111`).
2. Exactly 3 digits, not a round hundred -> a digit plus a pair (I-61); a round hundred -> cardinal.
3. Exactly 4 digits and a round hundred (not a thousand) -> "N hundred" (I-61); an exact thousand -> "N thousand".
4. Exactly 4 digits, neither pair starts with 0 and the pairs say no more syllables than the digits (L-22) -> pairs
   (I-61).
5. The number of a code or designation (R55): exactly 4 digits, no leading zero, hundreds and tens digits both 0 and a
   last digit that is not 0 (`SCP-5001`, `ISO 9001`, `SCP-1001`) -> the cardinal with no "and" (I-61); it applies before
   the default and only where no fixed format decides: a phone cue, a street number or word, a citation, a counter or
   section head, `port`, `ext`, `line`, a named product, `PIN`, `code` and `passcode` keep rules 1 to 4 and 6, and so do
   `#` numbers, URLs, paths and formulas. A general scorer was tried for this rule and narrowed (below).
6. Default -> digit by digit with the zero rule (I-60).

*Trial, not adopted: a general syllable scorer for T-02.5.* For every code of 3 or 4 digits the scorer generated the
digits with the zero rule, the digits with "oh" for every zero, the cardinal and the grouped reading, scored each by its
L-22 syllables plus 2 for each repeated word, and spoke the lowest (ties to fewer words, then to the convention). It
moved 136 corpus rows (111 matched labels before and then deviated) and contradicted owner-approved labels: `AES-128`,
`Route 128` and `Flight UA 237` lost their digit and pair, `SCP-035` and `007` became "oh three five" and "oh oh seven"
against the zero rule of Q1 and Q8b, `RFC 2119` and `SCP-9999` ("ninety nine ninety nine") changed. The open questions
were the length limit (4 digits), the scope of the repeated-word penalty and the syllable table (`seventy` and
`seventeen` as three syllables). It stays a backlog item; the rule above is the one case where the owner's reading was
clear.

### T-03 Dotted digit groups (`.`)

1. A version cue before (`v`, `version`, `release`, `build`, `rev`, `tag`, `Install`, or a product or license name
   on L-18 such as `iOS`, `Python`, `Ubuntu`, `TLS`) -> version (I-19), even if the shape is a date or an
   address.
2. `Sec.`, `Section`, `§` or a citation before -> section number (I-39), read with "point".
3. A `#` before -> identifier (I-22).
4. A phone shape (T-04.3) -> phone number (I-21).
5. `h.mm` before `a.m.`/`p.m.` or after `at` -> clock time (I-26).
6. Three groups whose first number has 4 digits (`2026.12.07`, `2024.1.15`) -> version (I-19), never a date (Q7).
   Three groups with a 4-digit year last, or three zero-padded 2-digit groups (`07.12.26`) -> the date test T-00 (day
   first, then month first); no valid order -> literal "dot" numbers. Three short groups (`1.2.30`, `3.2.1`) ->
   version (I-19).
7. Four groups, each 0 to 255, and no cue -> IP address (I-20); four groups with an octet above 255 and no cue ->
   the same reading with literal dots.
8. A euro sign and groups of exactly three digits after the first -> a number with thousands separators (I-43).
9. Two groups: `or later` after, or a version cue before -> version (I-19); otherwise -> decimal (I-64).
10. Default (three or more groups) -> version (I-19).

### T-04 Dashed digit groups (`-`, `–`)

1. Three groups that pass the date test T-00 (`yyyy-mm-dd`, `mm-dd-yyyy`, `dd-mm-yyyy`) -> date (I-25); no valid
   order -> "dash" between the groups (I-22). Eight digits `yyyymmdd` with a date cue (`stamped`, `dated`, `on`) ->
   date, without one -> digit by digit (I-60).
2. A `#` or a singular identifier head before (`Room`, `Part`, `File`, `Ticket`, `Bay`) -> identifier with "dash"
   (I-22).
3. A phone shape -> phone number (I-21): 3-4, 3-3-4, `(555)` alone, `+cc` or `1-800`; a group longer than 4 digits
   or a group count other than the shapes above is not a phone shape.
4. SSN 3-2-4, ISBN or card groups -> pauses and no dash (I-22). A ZIP+4 (5 digits, dash, 4 digits) -> the zero rule
   and "dash" (I-22).
5. Three or more single numbers joined by dashes (`1-2-3-4`) -> a list (I-34).
6. A score cue before or after (L-10: `won`, `lost`, `beat`, `led`, `went`, `scored`, `record`, `start`, `tie`, `draw`,
   `halftime`, `overtime`, `vote`, `split`, `final`) -> score "to" (I-36), also `5-0`.
7. A plural noun or `between` before, or a unit, plural noun or meridiem after the pair, or a letter-digit pair
   after a plural noun (`Grades K-5`) -> range (I-34).
8. A calculation verb before, or a spaced dash between two amounts (`$5 - $3`) -> "minus" (I-44).
9. No cue: the right number has no leading zero, has at most one digit more than the left (or is a 1 or 2 digit
   shorthand end of a year from 1000 to 2999 that is larger than the left's last digits, read as written: `1726-7`
   "seventeen twenty six to seven", R35) and the left has at most 4 digits -> range "to" (I-34); `9-5` and `10-2` are
   ranges although they descend.
10. A leading-dash number of three digits (and up to three capitals: `-132`, `-251N`, `-271NX`) in a list of model
    designations, after a comma, `and` or `or` and a designation such as `A319-115` or `777-200ER` -> "dash" and the
    designation digits (I-22), never "minus" or a unit (machine review of modern English; `-5` and `-5 N` stay a minus).
11. Default -> "dash" between the groups (I-22).

### T-05 Slash between numbers (`/`)

1. An idiom on L-17 with 2 or 3 groups (`24/7`, `50/50`, `24/7/365`) -> the numbers, no connector (I-37).
2. Three groups -> the date test T-00 (month first, then day first; also Feb 30) -> date (I-25); no valid order ->
   numbers with "slash" (I-66).
3. A date cue before (`on`, `due`, `starts`, `by`, `moved to`, `set for`, `meet`, `birthday`, `anniversary`, a weekday,
   a clock time, `@ time`) -> date (I-25) when the month and day are valid, otherwise numbers with "slash" (I-66).
4. A price cue and a shilling shape (`2/6`) -> old money (I-29).
5. A counter or identifier head before, or a counter noun after (page, step, file, slide, epoch: `Slide 3/10`) ->
   "of" (I-37). This beats the fraction rule 8, so `Part 2/3 of the series` is "two of three".
6. A rating, test or score word within three words before (`rated`, `give`, `would recommend`, `quiz`, `tests`,
   `passed`: `she passed 0/5 of the tests`) -> "out of" (I-37). This beats the fraction rule 8.
7. A blood pressure noun before (`BP`, `pressure`, `mmHg`) -> "over", each number as an identifier reading (I-37).
8. `of the` right after the pair, or a unit, container or adjective (`full`) after it -> fraction (I-33).
9. An event idiom on L-17 (`9/11` after `the`, `since`, `after`, `post-`) that no cue rule above took -> the numbers,
   no connector (I-37).
10. Two numbers of two digits that make a hundred (`70/30`) -> the numbers, no connector (I-37). The corpus reads such
    a split as two numbers, not as a fraction.
11. A quantity word before (`over`, `nearly`, `only`), a counted noun after, or a pair with a decimal or a comma
    (`31.2/32`, `4.5/5`) -> "out of" (I-37).
12. A ratio, odds or scale cue (`ratio`, `mix`, `scale`, `odds`, `favorite`, `long shot`, `pays`), odds written "to
    win" -> "to" (I-35); a score cue (L-10: `won`, `lost`, `beat`, `led`, `went`) -> score "to" (I-36).
13. Two numbers like a blood pressure reading (`140/90`: 2 to 3 digits, the first from 70 to 260 and larger, the
    second from 40 to 140) with no other cue -> "over" (I-37).
14. Default -> fraction (I-33), a leading-zero numerator by its value: by name when the denominator is on L-14 and the
    numerator is below 20, otherwise "over".

### T-06 Colon between numbers (`:`)

1. A duration cue (`finished in`, `took`, `Duration`, `Elapsed`, `runtime`, `lasted`, `time was`, `long`) and three
   groups -> duration: "one hour, two minutes and three seconds" (I-27, R26).
2. A ratio, scale, mix or odds noun -> ratio "to" (I-35); a score verb or noun (`won`, `ended`) -> score "to" (I-36).
3. A book name before `3:16` -> citation (I-39).
4. Hour 0 to 24 and a 2-digit minute 0 to 59 -> clock time (I-26); three groups of a time of day read "h mm and ss
   seconds", zero seconds dropped (R26).
5. Default -> numbers with "colon" (I-66).

### T-07 `x`, `×`, `^` and exponents

1. `x` or `×` before a power of ten (`3 × 10^8`) -> "times" (I-44).
2. A digit glued to `x` that is followed by an operator or sits in an equation with other letters (`2x + 3`,
   `y = 2x`) -> a variable: "two x" (I-44).
3. `x` between two numbers of a spaced calculation that has a `=` after it (`3 x 4 = 12`, `1/2 x 1/2 = 1/4`) -> "times"
   (I-45).
4. A unit, size noun or dimension after the pair (`6 x 7 inches`, `24x7 cells`, pixels, squares) -> "by" (I-35); this
   beats the idiom list of rule 5.
5. `Nx` before a role noun (`10x engineer`) -> "ten x"; otherwise a fixed idiom on L-17 (`24x7`, `4x4`, `2x4`) -> the
   idiom's listed spoken form (I-37).
6. `Nx` with a counted noun, a bare number before `x`, or `x` before a quantity (`x 5`, `x2`) -> "times" (I-45).
7. `^` or `**` -> exponent (I-44, R30): `^2` "squared", `^3` "cubed", any other exponent "to the" and an ordinal
   without "power" (`10^100` "ten to the one hundredth"); a digit, `e` and a digit (`3e-4`) -> "times ten to the" (R18).
8. Default (two bare numbers) -> "by" (I-35).

### T-08 A letter or short word after a number, or in an address

0. Counted units in a row (`5h 30m 15s`, `1h30m`) -> duration (I-27, Q35). This is tested before the rules below.
1. An identifier head before (L-10: `Runway`, `Room`, `Type`, `Model`, `Block`, `Pad`, `Bay`, `Complex`, `cell`,
   `wing`), or a street word after (`221B Baker Street`, R60) -> the letter stays a letter (I-23).
2. The token is on the K name list (L-18: race, resolution, memory size) -> a name with the letter spelled (I-32).
3. `in`: before a dimension word, after `a` plus a number before a noun, or at a clause end -> inches (I-31);
   otherwise the word.
4. `m` or `M`: distance context (gap, from, long, tall, wide) -> meters (I-31); a currency sign before or a counted
   noun after -> million (I-32); a time word before `m` (`after`, `within`, `every`) -> minutes (I-27).
5. `s` after a number (R29): a time cue before it (`wait`, `after`, `timeout`, `every`, `within`, `takes`) -> seconds
   (I-31); `.` beside shillings -> shillings (I-29); an apostrophe, `the`, `in his`, `mid-`, `early`, `late`, or a year
   ending in 0 -> decade (I-55); default -> the plural of the number (`two 6s` "two sixes", `5s` "fives") (I-55). Two
   decades joined by a slash (`20s/30s`) -> both decades with "slash" between them (I-55).
6. A listed unit letter followed by a noun the unit cannot measure (`3d printer`, `2 L train`, `L shirts`) -> a
   label letter (I-23); `g` with a force noun -> G.
7. A listed unit symbol (L-05) -> unit (I-31).
8. After a capitalized place name (comma optional) or before a place noun, a two-letter code on L-08 -> state
   (I-51); a compass letter before a wind noun, after a distance or a street type, or at an address end ->
   direction (I-51).
9. All-capital `US` outside a shouted run (T-10.1) -> "U S", also at a sentence start (I-49, R46). After `the`, a
   preposition or a digit, an ambiguous capital word (L-15) -> initialism (I-49); after a verb or at
   a sentence start -> the word; inside a shouted run -> the word (I-58).
10. Default -> the token as written, spelled if it is a capital run (I-49).

### T-09 Roman numerals

1. A garment or product size (`size XL`, `XL shirt`, `Cygnus XL`) -> letters (I-65).
2. A name on the regnal list (L-16) before the numeral -> regnal ordinal (I-42), except before a capitalized word,
   where the letter is an initial (`Henry V. Smith`); a person's name that is not on the list (`Malcolm X`) -> letters.
3. A head word or series name (L-10, L-16: `Chapter`, `Class`, `Rocky`, `Apollo`, `Saturn`, `Mark`, a letter code such
   as `AR-`) before a valid numeral, in any case, not a lone C, D, L or M -> cardinal (I-41); after `Super Bowl` every
   valid numeral is a number, a lone L or C too (`Super Bowl L` "Super Bowl fifty", R33). A lone `I` after a head word
   written in lower case is the pronoun (`the second act I should`), not a numeral: R7 reads only clear contexts
   (T-09.8 keeps it as the word).
4. After a letter-digit code -> a number with a spoken dash (I-23, I-41); a single letter or `XL` stays letters.
5. After a code the numeral is a number in any case (`SCP-045-iv`); an elided numeral after `and` follows the numeral
   before it (`World War I and II`). `the`, a numeral and a time noun or event noun (`century`, `Games`, `Corps`) ->
   ordinal (I-41); a mark or a line break between the head word and the numeral breaks the pair, and a head word used as
   a verb (`Type vi`) is no head.
6. After a year cue or inside `from ... to` -> a number (I-41); `in Roman numerals` -> letters.
7. `WWI`, `WWII`, `WW1`, `WW2` -> World War One, Two (I-49, R7, R51); `WWIII` and `WW3` stay letters.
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
   title or Saint (I-46); `Co.` between a place and a state -> County; `No.` before a number, a Roman numeral or
   after `the` -> "number" (I-13, R45); a sentence-initial `No.` with no number -> the word "no". A lower-case weekday
   word with a period (`she sat.`, `the sun.`) is the word; only before a month or a number is it the day (R60).
7. On the established-form or acronym-word list (L-01) -> that form (I-49); the dotted form of an established word
   (`O.K.`) -> letters.
8. On the initialism list (L-02) or dotted capitals -> letters (I-49); a single middle initial loses its period.
9. An unknown capital token -> the fallback test of I-49.
10. A lower-case Roman numeral of the letters i, v and x between parentheses that is a subparagraph marker (`(iv)`,
    `(ii)`; a single letter `(i)` only in a chain or after a section word) -> a cardinal (I-41, R74).
11. An ordinary word of the shout list (L-10, group `shout-word`) in capitals, in a sentence that also has lower-case
    words, and not on the acronym list -> the word (I-58, R75).
12. Default -> left as written (I-08).

### T-11 Hyphens

1. Between two digit groups (`800-63B` too) -> "dash" (I-22). The same holds with or without a prefix: the hyphen is
   spoken only when the part before it ends in a digit and the part after it starts a number (`3966-3B`, `3966-IV`,
   `SCP-3966-3B`); a code letter or word after a number (`3966-A`, `3966-Alpha`) is silent (R56).
2. Inside a URL, path, file name or flag -> "dash" (I-16, I-17), even before a letter-digit token.
3. A standalone `--`: in a command or code context (inside backticks, or within three words after a command name from
   the `command` cue group, as in `git checkout -- file.txt`; a flag with its name glued to it is item 2) -> "dash
   dash" (I-57); in prose, a spaced `--` between words is a typed em dash -> a pause, spoken as the em dash (R14).
4. A doubled hyphen inside a code -> one hyphen.
5. A prefix, letter-digit, letter-letter, kebab-id or dangling hyphen -> silent (I-57); a capital letter beside a word
   (`Class-A`, `S-wave`) or after an unlisted capital run of two to four letters (`GRU-P's`) is spoken as the letter
   apart and the hyphen is silent, unless the token is a letter compound of L-03 that keeps its hyphen (`T-shirt`,
   `X-ray`; R52). A compound of two ordinary words stays unchanged here (item 6): the word pronouncer reads each of its
   parts as a word with its own stress where the compound ends in an `-ing` participle (R52).
6. Default -> unchanged (a compound word). A plain count before an ordinary word (`2000-seat`, `12-Gauge`, `50-Hz`) is a
   number; a number joined to a code part (a letter, a capital initialism, `B2`, `3B`, a Roman numeral, a Greek-letter
   or NATO word in any case) is an identifier on either side of the number (R56).

### T-12 Marks, brackets and symbols

1. A line-start list label (`1.`, `(a)`, `II.`, a bullet) -> label (I-07); a lone `C`, `D`, `L` or `M` after prose is a
   letter, not a label (`an unassuming D. But`, R60); a `#` and a space at the start of a line
   is a heading marker and silent, also before a number (I-02, R49); `#5` glued to a number, and `#` inside a
   sentence, follow I-54 ("number five").
2. A mark that is itself named in the sentence (a legend) -> spoken (I-04).
3. An emoticon on L-21 -> its word, an emoji -> silent (I-05).
4. `(?)` and `(!)` -> spoken (I-04).
5. A number in brackets after prose -> silent; as the object, an enumerator, a comma value or a data value
   (`NW (300)`) -> spoken as a number; year-shaped -> year (I-10) (I-04).
6. A footnote star or dagger glued to a word or an amount -> silent; `5*` -> "star".
7. Operators between operands (`=`, `<`, `>`, `≤`, `≥`, `≠`, `±`, `+/-`, `%` as modulo) -> I-44; `&` inside a letter
   compound on L-03 (`AT&T`, `R&D`, `Q&A`) -> I-50.
8. A Markdown table row (a line that starts and ends with a pipe): the pipe between two cells -> a short pause (a
   comma), a pipe at an edge of the row -> silent; a ruler row (`|---|:--:|`) -> silent (I-02, R63).
9. Default -> every other symbol by the symbol table (I-53), including `C#`.

### T-13 A month word that may be a plain word

1. A counted noun right after the day number -> not a date: the month word expands and the number is a cardinal
   (`May 5 people` "May, five people", `Dec. 25 people` "December, twenty five people") (R5).
2. A sentence boundary between the month word and the number -> not a date.
3. `Month d` with a valid day, in any case -> date (I-25).
4. `Mar.`, `Sun.` or `May` after `the`, `not` or a pronoun, or a period-less month with no day or year -> the word
   (I-13). A lower-case `may` after a number and before a word is the verb: `3 may enter` keeps the word and the
   cardinal; `may 5` stays "May fifth" (R57, R5).
5. Default -> the word.

### T-14 Dialects: URL, code, markup, prose

1. A placeholder (`<package-id>`, `<n>`, `<0-903>`) anywhere, also inside a path or a URL -> its brackets are silent
   (I-03); a numeric range inside it is a range "to" (`<0-903>` "zero to nine hundred three", I-34).
2. Inside a URL -> the URL dialect (I-16), including `#` "hash", `&` "and" and hyphen "dash"; brackets wrapped around
   a URL or e-mail address are silent.
3. Inside code, a command line or a code-like token (I-17: media type, branch name, port mapping, `HTTP/1.1`,
   `HTTP/2`, `$1` shell argument, generics `List<T>`, `repo#12`) -> the code dialect. A file glob (`*.rs`, `'*.toml'`)
   is code as well: its star is spoken, never dropped as an emphasis mark.
4. A tag or entity (I-03) -> the markup dialect, entities decoded first.
5. Prose: letter compounds (I-50), letters glued to a decimal (`PM2.5`, `net10.0`: the letters, then "point"), a
   number and a hyphenated word (`11-hour`, `2.5-inch`: the hyphen is silent, I-57), math slash `x/y` "x over y" for
   lower-case variables, `$5/hr` "per hour", word/word "or", then the symbol table (I-53). A camel or Pascal case word
   in any dialect is read by T-18.
6. A weekday abbreviation with a leading period in capitals (`.SAT...SW` -> `.SATURDAY`) or a weekday range whose
   last weekday keeps its period (`Mon.-Fri.` "Monday through Friday") -> the weekday names (I-46). This is tested
   before rules 2 to 5, because the period belongs to the abbreviation, not to a domain name.
7. The colon of a web address scheme (`https://`) or of a drive (`C:\`, `D:/`) belongs to its token: a span may cover
   it and the sentence chunker does not cut there (I-16, I-17, R66, R69).
8. An at sign glued to a handle that starts with a letter or underscore -> "at" and the handle split at its case
   changes and digits; underscores, dots and hyphens silent, digits one at a time (I-53, R65).
9. A dollar sign glued to two to five capitals (`$AAPL`) -> the ticker spelled, with no "dollar"; a shell variable
   (`$HOME`) is no ticker tag (I-53, R70).
10. A bare web address (a scheme or `www.`) with a host that has a dot -> its domain and its path: no scheme, `www`,
    port, query or fragment; each `/` is "slash", a trailing slash is silent (I-16, R69).
11. A weekday abbreviation in capitals after a period or at the start of a line, an optional `NIGHT`, and an ellipsis
    (`.THU...`, `.SAT NIGHT...`) -> the day name, "Thursday", "Saturday night" (I-46, R72).
12. A chain of parenthesized subparagraph markers (`(b)(5)(ii)`) -> digits and lower-case Roman numerals of i, v and x
    as cardinals, a single letter as written (I-41, R74).
13. Default -> left as written (I-08): prose, and a dot run or a leading dot before capitals (`...said`,
    `.TONIGHT...Clear`) is punctuation, not "dot".

### T-15 Currency, percent, measure

1. A `$n` shell argument -> code dialect "dollar n" (T-14).
2. A currency sign or code, or a price verb with two decimals (R17) -> currency (I-29); with a euro sign, a comma
   followed by two digits is a decimal and followed by three digits is a thousands separator. A whole amount before a
   noun is singular (`a £300 loan`), but not before a participle or a past-tense verb (`only £300 borrowed money`, R60).
3. `%` between two numbers with spaces -> modulo (I-44).
4. `%`, `percent`, `per mille` -> percent (I-30).
5. A listed unit symbol -> measure (I-31); a pace `5'30" per mile` -> duration (I-27).
6. A magnitude suffix after a currency sign or a counted noun -> magnitude inside the currency (I-32).
7. Default -> plain number (I-43).

### T-16 Apostrophe s after a letter or number

1. A decade year ending in 0 (`1990's thing`, `the 90's`) -> decade plural (I-55).
2. A 4-digit number from 1000 to 2099 (`1989's hit`, `1989's`) -> a year (I-62) with the possessive (I-56), also with
   no noun after it (R48).
3. Another number of 4 or more digits (`1,989's`, `2134's`) -> the cardinal (I-59) with the possessive (I-56).
4. A noun follows (`CEO's office`, `NASA's`) or a contraction (`CEO's arrived`) -> possessive form (I-56).
5. Default (`'60's`, `3's`, `CD's`) -> plural (I-55).

### T-17 Letter-digit token: identifier or formula

1. Every capital group is a chemical element symbol (L-23) and a digit follows at least one of them (`H2O`, `CO2`,
   `NaHCO3`) -> formula (I-24).
2. A five-character code of a digit, `E` and three digits that scientific notation would read (`3E005`, `6E001`) after
   the head word of an export control list (the acronym of the classification number) or within twenty words of another
   export control code (`3A004`) -> the digit, the letter E and the spelled digits (I-23: "three E zero zero five");
   with no such context (`3E5 grams`) it stays scientific notation (T-07).
3. Default (`A4`, `B12`, `N95`, `COVID-19`) -> letter-digit identifier (I-23).

### T-18 Camel and Pascal case words (R27)

Applies to every word with a lowercase letter or digit followed by a capital, in every dialect of T-14.

1. The word is on the established-name list (L-19: `iPhone`, `macOS` "mac O S", `GitHub`) -> its listed form.
2. Otherwise split before every capital that follows a lowercase letter or digit, and before the last capital of a
   capital run that is followed by a lowercase letter (`getUserId` -> `get`, `User`, `Id`).
3. A piece that is a known word (L-24) -> that word; a piece on L-01 or L-02 -> its listed form (`Id` -> "I D").
4. A piece with a capital followed by lowercase letters that is not a known word is a proper-name piece and is read as a
   word (`Dema`, `Onnx`, `Libri`).
5. Default -> any other piece (a lowercase run, an all-capital run) is spelled letter by letter (`msADV` -> "M S A D
   V").

## Data lists

The ideas keep special cases in data. Each list is named, says where it is consulted and what happens to an entry
that is not on it. Entries are samples, not the full list; `->` separates the written form from the spoken form.

- **L-01 Acronyms said as words**: tokens that must not be spelled (I-49, I-58, I-23).
  - Entries: NASA, NATO, FIPS -> fips, LASER, COVID, ASCII, RAM, ZIP, PIN, SCUBA; respelled and established forms JSON
    -> jay-son, JPEG -> jay-peg, SaaS -> sass, IEEE -> I triple E, kubectl -> cube control, OK -> okay (R10).
  - Not on the list: the fallback test of I-49.
- **L-02 Initialisms said as letters**: the closed set spelled letter by letter, chat words included (I-49, I-48,
  I-58).
  - Entries: CSAT, FBI, CIA, NYC, CEO, URL, API, SQL, ID, PhD -> P H D, DC -> D C, XL -> X L; chat words
    imo, fwiw, brb, lol, tbh, btw, omg, asap, fyi (always letters, R9); lower-case unit and tool names cfs, ppm, rpm,
    mms, cc.
  - Not on the list: the fallback test of I-49.
- **L-03 Letter compounds and text-speak**: slash, ampersand and semicolon compounds, digit words and the established
  hyphen compounds of a letter and a word (I-50, I-48, I-57).
  - Entries: TCP/IP -> T C P I P, A/B -> A B, I/O -> I O, Q&A -> Q and A, AT&T -> A T and T, N/A -> not
    applicable, S/N -> serial number, TL;DR -> T L D R; gr8 -> great, 4u -> for you, l8r -> later; kind `hyphen`
    (stays as written, R52): T-shirt, X-ray, A-list, U-turn, V-neck, D-Day, e-mail; kind `state` (read as the word
    in a slash pair, R53): ON, OFF, OPEN, CLOSED, YES, NO, IN, OUT, START, STOP, HIGH, LOW, UP, DOWN.
  - Not on the list: `X/Y` of letters says "slash", of words "or"; `Class-A` and `S-wave` read apart (R52); `ON`,
    `IN`, `NO` or `UP` outside a slash pair of state words are not read by this list (R53).
- **L-04 Title and position abbreviations**: expansion plus the position rule (I-13, I-46, I-52).
  - Entries: Mr -> Mister, Ms -> Miz, Mrs -> Missus, Dr, Prof, Rev, Hon, Rep, Jr, Sr, St, Co, Inc, Corp, Cir,
    Nos., vs -> versus, sq. ft., Mon..Sun, Jan..Dec; place names St. Louis, St. Paul, Ft. Worth, Mt. Rainier.
  - Not on the list: left as written; the abbreviation period is absorbed mid-sentence.
- **L-05 Units**: unit symbol -> singular and plural name (I-11, I-31, I-15).
  - Entries: 12H forecast hours -> hours, kg, km, m, ft, in, lb, oz, mph, km/h, m/s, m2 -> square meters, degC ->
    degrees Celsius, KB, GiB, psi -> pounds per square inch, kt, mb -> millibars.
  - Not on the list: left as written.
- **L-06 Currency**: signs, codes, names, minor units, old British money (I-29).
  - Entries: dollar, euro, pound -> pence, yen (no cents), USD, JPY, Rs -> rupees, s. -> shillings, d. -> pence,
    4d. -> fourpence.
  - Not on the list: an unknown code is spelled.
- **L-07 Symbol table**: one spoken form per symbol with the context that selects it (I-53, I-44, I-54).
  - Entries: & -> and, @ -> at, an apostrophe between letters -> apostrophe, -> -> to, + -> plus, = -> equals, ~ ->
    about, ≈ -> approximately, ± -> plus or minus, § -> section, © -> copyright, C# -> C sharp, ^C -> control C, => ->
    implies, √ -> square root of, ♭ -> flat.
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
    identifier: Flight, Room, Form, Model, Route, Block, Pad, Bay, badge, cell, wing, #, No., HTTP, status, error, exit
    code, a number after a street name or an address dash; range: pages, ages, Grades; score: won, lost, beat, led,
    went, scored, record, start, tie, vote, split; version: version, release, build, tag, Install; phone: Call, Dial,
    Fax; head words: Chapter, Class, Type, Level, Super Bowl, World War, Mark, Part; fixed-number heads, before a number
    that a fixed format, a secret or an established name reads and the thousand reading of R55 never reads: pin, code,
    passcode, port, extension, ext, line, p., pp., vol., volume, chapter, Office, Fahrenheit, Boeing, Airbus, Porsche,
    Xbox, PlayStation.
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
  - Entries: regnal Henry, Elizabeth, Louis, Pope John Paul, Pius; series Rocky, Apollo, Saturn, Artemis, Apple II,
    Final Fantasy, Super Bowl; stay letters Malcolm X, Plan B, Vitamin D, size XL.
  - Not on the list: letters.
- **L-17 Fixed idioms, events, service codes and names**: readings that rules cannot derive (I-09, I-21, I-37).
  - Entries: aircraft models 747, 737 and 737-800, team names such as 76ers and 49ers (listed spoken forms); 24/7 ->
    twenty four seven, 24/7/365, 9/11 -> nine eleven, 50/50, 4x4 -> four by four, 10-4 -> ten four, 911 -> nine one one,
    1-800 -> one eight hundred, 747, 401k -> four oh one K, Catch-22, Y2K, 76ers and 49ers (spoken as words).
  - Not on the list: normal number rules.
- **L-18 Letter-digit names, K names and tags**: letters glued to numbers that are name, tag or unit (I-23, I-32,
  I-19).
  - Entries: 3D, 5G, B12, A4, MP3, IPv6, SHA-256; K names race, runner, display, video, cache, RAM; products iOS,
    Python, Ubuntu, TLS; pre-release alpha, beta, rc -> R C.
  - Not on the list: letters spelled, digits by the identifier rules.
- **L-19 Mixed-case names**: internal capitals decide the spelled part, brand names stay whole (I-49, T-18).
  - Entries: iOS -> i O S, macOS -> mac O S, WaSP, OSIRIS-REx, eXploration, CoCoRaHS, WebAuthn, WiFi,
    NeMo, ARPAbet, arXiv, iPhone 5s, McDonald's, LaTeX, TikTok, DemaConsulting, OnnxRuntime,
    LibriSpeech, OpenAI -> Open A I, ChatGPT -> Chat G P T, iPhone, eBay, GitHub.
  - Not on the list: split by T-18.
- **L-20 Latin and reference abbreviations**: the expansions of R8 (I-47).
  - Entries: viz. -> namely, et seq. -> and following, et al. -> and others, e.g. -> for example, i.e. -> that is, cf.
    -> compare, a.k.a. -> also known as, etc. -> et cetera, &c. -> et cetera, c/o -> care of, w/o -> without, w/ ->
    with, viz.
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

- **L-24 Known word parts**: the English words that a camel-case piece may be (T-18).
  - Entries: get, set, user, file, name, max, value, stream, reader, id (as "I D" through L-02).
  - Not on the list: the piece is spelled letter by letter.

## Coverage

Every one of the 9,812 rows of `examples.tsv` carries an `ideas` value. The review left each row in exactly one of
these states (a row with several flags counts once, in the first state of this order: gap, partial, misfit,
conflict, clean). The figures of the previous pass are in parentheses.

| State | Rows | Share | Meaning |
| ----- | ---: | ----: | ------- |
| Clean | 9,676 (9,650) | 98.6% | The ideas produce the `ideal`; includes 379 `none` rows. |
| Conflict | 85 (78) | 0.9% | Two ideas claim the same text; the table names the rule. |
| Misfit | 25 (51) | 0.3% | The label deviates from the rule or one decision is open. |
| Partial | 26 (19) | 0.3% | A small part needs a rule or list entry. |
| Gap | 0 (0) | 0.0% | No idea explains the change. |

So 9,761 rows (99.5%) are explained outright and 9,786 (99.7%) when the label deviations are counted as
explained. Before round 3 the figures were 9,478 clean, 78 conflict, 237 misfit and 19 partial. Round 3 changed 287
labels under R3 and R26 to R43 (R31 57, R38 54, R27 26, R14 23, R3 20, R41 19); the owner decisions R44 to R51
changed 115 more (R44 56, R45 33, R48 8, R49 6, R51 4, R46, R47 and R50 at most 3 each) and cleared the last 26
flagged rows of eight small groups. The ten ideas with the most rows are the verbalizers and the
broad classifiers: I-59 cardinal (5,026), I-65 letter spelling (2,305), I-49 acronym or initialism (1,344), I-43
plain numbers (1,225), I-63 ordinal words (1,066), I-62 year reading (1,045), I-31 measure (1,001), I-46 titles
and position abbreviations (814), I-60 digit by digit (711) and I-25 date (706). The 67 ideas are spread over the
pipeline as 8 (prepare), 7 (cues), 9 (technical tokens), 21 (structured values), 13 (words) and 9 (verbalizers).

## Gaps

No row is left without an idea. Twenty-six rows are `partial`: the idea fits, but a small rule or list entry is
missing (see `ideas-review.tsv`):

- Roman numerals and the pronoun `I`: `Henry I went`, `King Kong I`, `Henry V. It` (`ex-001988`, `ex-001994`,
  `ex-001996`).
- Weather bulletin leftovers, read literally under R24: zone-list hyphens, a bare `38 50 N` (`ex-003660`,
  `ex-003719`, `ex-003720`, `ex-003709`, `ex-003710`, `ex-003713`).
- Table columns: the commas a column adds and a spaced dash between two clock readings (`ex-003899`, `ex-003900`,
  `ex-003896`).
- Number forms: a comma group that is not thousands, a typo `6, 000`, a decimal ordinal `1.5th`, the suffixes
  `3/4s` and `3/4ths` (`ex-000931`, `ex-004016`, `ex-000960`, `ex-006261`, `ex-006262`).
- Single rows: a signed number with `s` and no time cue (`ex-000980`, `ex-005204`), near-miss chat forms
  (`ex-002209`), `BY` outside shouted text (`ex-002677`), an open-ended `5–` (`ex-001486`), a four-digit hour with
  P M (`ex-008185`), `737-800` (`ex-009803`), the emoticon `:D` (`ex-006841`), a kebab id (`ex-005233`).

## Conflicts

A conflict is a row in which two ideas could claim the same text. The [Decision table](#decision-table) decides every
such pair; its 19 groups hold 138 ordered rules (the first matching rule wins and the last is the default). Both
reviews' findings are encoded: one date test (T-00) serves dotted, slashed and dashed dates; camel case is a nested rule
(T-18) that every dialect reaches; the `x` group tests variables before calculations; scores have a cue list and a
default; and the last rule of every group is marked as the default. The final assignment left 85 rows flagged, where the
label shows the winner but the rule is a judgment between two close cues: T-10 abbreviation, initialism or word (18),
T-11 hyphens (15), T-03 dotted groups (11), T-05 slash between numbers (9), T-08 letter after a number (8), T-04 dashed
groups (7), T-14 dialects (5), and 12 rows in the other groups. The recurring competitions, and the rule that decides
them:

- A short ambiguous token against a unit or magnitude: T-08.4 (`10m drop` meters, `$10m` million, `after 10m`
  minutes).
- A version cue against a date or an address: T-03.1 (`Build 1.10.2.3`); without a cue four groups are an address
  (T-03.7).
- A date against a fraction or a ratio: T-05.2 and T-05.3 for a date cue, T-05.5 to T-05.8 and T-05.11 to T-05.13 for
  counter, rating, blood pressure, fraction, quantity, ratio and score cues.
- A range against an identifier or a score: T-04.2 (singular head or `#`), T-04.6 (score cue), T-04.7 (plural noun),
  T-04.9 (endpoints).
- A year against a value: T-01.4 and T-01.5 (a counted noun cancels the cue unless it starts a new clause).
- A title against a street type: T-10.6 (place-name list first, then street, then title).
- A Roman numeral against a name, a head word or letters: T-09.
- A symbol against an operator or a compound: T-12.7 (the symbol table is the default, T-12.8).
- A hyphen against a letter-digit token: T-11.

## Open questions for the owner

No question group is open. The owner's decisions R44 to R51 closed the last eight groups: sentence-initial numbers
(R44), `No.` (R45), `US` (R46), converted units in parentheses (R47), possessive years (R48), the heading `#`
(R49), `01st` (R50) and `WW1`/`WW2` (R51).

The 25 misfit and 26 partial rows are single rows, each listed with a one-line comment in `ideas-review.tsv`; none
repeats in a group of two or more. One item still needs verification rather than a decision: the technical
decisions R31 to R43 are the orchestrator's, and the plural-initialism form (`C E Os`, R31) should be checked with
the phonemizer.
