# Normalization ideas

This catalog is the **specification step before the rewrite** of the English text normalizer
(`src/DemaConsulting.Speech.Text.En`). It is derived from the labeled corpus in
[examples.tsv](examples.tsv) and the owner's decisions in [CONVENTIONS.md](CONVENTIONS.md); the existing normalizer
code was deliberately not consulted. The `ideas` column of `examples.tsv` records, for every row, the ideas below that
produce its `ideal`.

> Status: the ideas were derived in three passes over all 9,812 rows (assign, correct the catalog, re-judge the
> flagged rows). Sections [Coverage](#coverage), [Data lists](#data-lists), [Gaps](#gaps), [Conflicts](#conflicts)
> and [Open questions](#open-questions-for-the-owner) follow the 58 ideas.

## How to read this catalog

The ideas follow the pipeline the examples imply. Each idea is small and general; the word lists and tables it needs
are named **data lists** (`L-nn`, see [Data lists](#data-lists)) so that special cases live in data, not in rules.

1. **Prepare** (I-01 to I-06): what is not spoken, and text that is left alone.
2. **Cues** (I-07 to I-13): the context checks that choose between two correct readings of the same text.
3. **Technical tokens** (I-14 to I-21): spans spoken literally, by shape.
4. **Structured values** (I-22 to I-40): spans that have a meaning (date, time, money, measure, range ...).
5. **Words** (I-41 to I-49): abbreviations, acronyms, symbols, places, hyphens and shouted text.
6. **Verbalizers** (I-50 to I-58): the shared ways of speaking numbers, letters and separators that every other idea
   calls.

Fields of an idea: **Statement** (one sentence), **Trigger** (text shape), **Cues** (context used), **Output**
(spoken form, with the decision `Qn` of CONVENTIONS.md where one applies), **Precedence** (neighbors it beats or
loses to), **Coverage** (rows of `examples.tsv` the idea takes part in, with the flags the review left on them),
**Examples** (clean rows) and **Known exceptions** (rows whose label deviates from the rule: a labeling
inconsistency or an open owner decision, see [Open questions](#open-questions-for-the-owner)).

The `ideas` column lists every idea that fired for a row, joined with `+`, in the order they are applied: the
classifier, any cue idea that was needed to choose the reading, and the verbalizers used. `none` means the sentence
needs no change and `gap` means no idea explains the row.

General precedence, from the five principles: a more specific class beats a more general one (a phone number beats
"digits with dashes", a date beats "two numbers with a slash"); a technical token beats a word rule; a cue-chosen
reading beats the default reading; a curated list beats a fallback rule. The precedence of two ideas is almost never
a total order: the cue ideas of stage 2 decide, so the [Conflicts](#conflicts) table names the deciding cue.

## 1. Prepare

### I-01 Clean the characters

- **Statement**: Invisible characters are whitespace or removed, and look-alike characters are folded to plain ones,
  before anything else is read (Q29).
- **Trigger**: U+00A0, U+202F, U+200B, U+200C, U+200D, U+00AD, U+FEFF, bidi marks, tabs, line breaks; full-width,
  Arabic-Indic and mathematical letters and digits; combining marks after a digit.
- **Output**: NBSP, tab and line breaks are whitespace; the soft hyphen is removed and joins the pieces; zero-width
  space, joiner and non-joiner between letters become a space in most labels (open question); look-alike digits and
  letters are read as the plain ones.
- **Precedence**: Runs first; every other idea sees the cleaned text.
- **Coverage**: 53 rows (0.5%); flagged: 0 conflict, 5 misfit, 0 partial.
- **Examples**:
  - ex-000832: `I saw ٣ in the notes.` -> `I saw three in the notes.`
  - ex-006079: `The offset was −3.14 on the last run.` -> `The offset was minus three point one four on the last run.`
  - ex-005450: `Recall dropped from 0.92 to 0.85 (−7 points).` ->
    `Recall dropped from zero point nine two to zero point eight five (minus seven points).`
- **Known exceptions** (4 rows labeled against the rule):
  - ex-001997: "Henry, VIII" and "Henry. VIII" read cardinal eight with no head word
  - ex-002109: ZWJ between letters kept; most labels turn it into a space
  - ex-002439: math digit 𝟙 left unfolded; I-01 folds look-alike digits

### I-02 Markup is dropped, its content is kept

- **Statement**: Markdown, HTML and table syntax is not spoken, only the text it wraps (Q33).
- **Trigger**: `**bold**`, `*em*`, backticks, `[text](url)`, `&amp;`, `| a | b |` rows, `##` headings.
- **Output**: The inner text; a link says its text and not its URL; entities are decoded; table cells are separated
  by commas; a heading is its text.
- **Precedence**: Runs before the token ideas; text inside backticks is still spoken by I-15. A `<b>` that is not
  real markup is "less than b greater than" (I-45). A `#` followed by a space is not a heading marker (I-46).
- **Coverage**: 40 rows (0.4%); flagged: 1 conflict, 1 misfit, 1 partial.
- **Examples**:
  - ex-009425: `Tom &amp; Jerry are on at five.` -> `Tom and Jerry are on at five.`
  - ex-006557: `The tag &lt;b&gt; makes text bold.` -> `The tag less than b greater than makes text bold.`
  - ex-009416: `## Version 2.0 notes` -> `Version two point zero notes`
- **Known exceptions** (4 rows labeled against the rule):
  - ex-009426: precedence: I-02 runs first, yet a named entity is spelled, not decoded
  - ex-009427: precedence: I-02 runs first, yet a named entity is spelled, not decoded
  - ex-009428: precedence: I-02 runs first, yet named escaped brackets are spelled, not decoded

### I-03 Silent marks

- **Statement**: Emoji, footnote or reference markers and bracket decorations are not spoken, while `(?)` and `(!)`
  are (Q33).
- **Trigger**: Emoji; emoticons (`:)`, `;)`, `<3`); a bare number or range in parentheses or brackets after a clause
  (`(5)`, `[1]`); `(?)`, `(!)`.
- **Output**: Nothing; `(?)` "(question mark)", `(!)` "(exclamation point)"; a mark that is itself being named
  (`* = estimate`) is spoken ("asterisk").
- **Precedence**: Loses to I-05 at the start of a line (a label), to I-04 (a restated number), to I-08 (`(1999)` is a
  year) and to I-37 when the number stands as an object (`says (5) near the door`).
- **Coverage**: 23 rows (0.2%); flagged: 1 conflict, 2 misfit, 1 partial.
- **Examples**:
  - ex-001814: `It worked (!) at once.` -> `It worked (exclamation point) at once.`
  - ex-001813: `He was 12 (?) years old.` -> `He was twelve (question mark) years old.`
  - ex-001812: `Date: June 12th(?), done` -> `Date: June twelfth (question mark), done`
- **Known exceptions** (8 rows labeled against the rule):
  - ex-000329: "(?)" spoken "question mark" without parentheses; I-03 says "(question mark)"
  - ex-004220: inline enumerators (1), (2) spoken; I-03 drops a bare number in parentheses
  - ex-004271: inline enumerator (1) spoken; I-03 drops a bare number in parentheses

### I-04 A restated number is spoken once

- **Statement**: A number written as words and again as figures in parentheses, in either order, is spoken once when
  the values agree and both when they differ (Q18).
- **Trigger**: `one (1) light`, `3 (three)`, `twenty-five (25)`, `eight point five (8.50)`, `half (1/2)`, `(lbs.)`
  after the unit it repeats.
- **Output**: The first form only; a unit repeated in parentheses is dropped; unequal values keep both.
- **Precedence**: Beats I-50 for the parenthesized figure and I-03.
- **Coverage**: 50 rows (0.5%); flagged: 0 conflict, 0 misfit, 0 partial.
- **Examples**:
  - ex-000533: `one half (1/2) here` -> `one half here`
  - ex-001859: `They waited with three (3) hours to spare.` -> `They waited with three hours to spare.`
  - ex-001864: `Read page one (2) here.` -> `Read page one (two) here.`
- **Known exceptions** (3 rows labeled against the rule):
  - ex-004041: parenthesized restated measure spoken twice; I-04 says speak once
  - ex-004043: parenthesized restated measure spoken twice; I-04 says speak once
  - ex-004048: repeated unit (km/h) spoken plural; I-04 drops a unit repeated in parentheses

### I-05 List and heading labels

- **Statement**: A leading list label is spoken as a number or letter followed by a period; a bullet is silent.
- **Trigger**: `1.`, `(1)`, `(a)`, `II.`, `-`, `*`, a bullet at the start of a line.
- **Output**: "One." / "A." / "Two."; nothing for bullets.
- **Precedence**: Beats I-35, I-36 and I-03 at the line start.
- **Coverage**: 51 rows (0.5%); flagged: 0 conflict, 7 misfit, 0 partial.
- **Examples**:
  - ex-000063: `• First item` -> ` First item`
  - ex-009679: `II. Methods and materials` -> `Two. Methods and materials`
  - ex-005951: `5. Preheat the oven and grease the pan.` -> `Five. Preheat the oven and grease the pan.`
- **Known exceptions** (12 rows labeled against the rule):
  - ex-003617: list label 1) said one with no period; I-05 says One.
  - ex-003705: precedence: lone - read minus; I-45 loses to I-05 bullet at line start
  - ex-003761: leading * bullet kept; I-05 says silent (3760, 3764 drop it)

### I-06 Plain text is left alone

- **Statement**: Words, ordinary punctuation, contractions and typographic quotes are unchanged.
- **Trigger**: Any span no other idea claims.
- **Output**: The input. Rows needing no change carry `none`; curly apostrophes may be straightened, which is not
  speech.
- **Precedence**: Last.
- **Coverage**: 10 rows (0.1%); flagged: 1 conflict, 1 misfit, 0 partial.
- **Examples**:
  - ex-003975: `M 6.4 - Fiji region` -> `Magnitude six point four - Fiji region`
  - ex-003976: `M 5.9 - western Indian-Antarctic Ridge` -> `Magnitude five point nine - western Indian-Antarctic Ridge`
- **Known exceptions** (1 row labeled against the rule):
  - ex-002225: I-41>I-43: w/o is a listed abbreviation; misfit: curly apostrophe straightened, I-06 keeps it

## 2. Cues

### I-07 Identifier or value

- **Statement**: A bare digit group is an identifier after an identifier cue and a value after a quantity cue (Q5,
  Q8, Q26).
- **Trigger**: A 3 or more digit number with no separator or sign.
- **Cues**: Identifier words before it (Flight, Room, Form, Model, RFC, Route, Section, Chapter, Item, Order,
  Account, `#`, `No.`, a street number before a street type); a quantifier before it (`over`, `nearly`, `only`, `more
  than`), a counter word (`Vol.`, `p.`), a counted plural noun, unit, `%` or magnitude word after it mean a value; a
  year cue means a year (I-08); service codes (911) are fixed idioms (L-17).
- **Output**: Value: cardinal (I-50) or "N hundred" (I-52). Identifier: grouped reading (I-52) or digits (I-51).
- **Precedence**: A year cue (I-08) beats identifier for 4 digits, but a counted noun after the number beats the year
  cue; an identifier cue beats a following noun; a comma or currency sign always means a value.
- **Coverage**: 348 rows (3.5%); flagged: 5 conflict, 12 misfit, 8 partial.
- **Examples**:
  - ex-000285: `by 2000 votes` -> `by two thousand votes`
  - ex-009567: `Exec. Order 12866 governs the review.` -> `Executive Order one two eight six six governs the review.`
  - ex-003878: `Learn more about the SI in NIST SP 330 and SP 811.` ->
    `Learn more about the S I in N I S T S P three thirty and S P eight eleven.`
- **Known exceptions** (3 rows labeled against the rule):
  - ex-001034: possessive 's keeps year reading despite "over"; I-07 says quantifier means value
  - ex-007174: ZIP+4 reads "zero" (seven zero four); plain ZIP reads "oh" (007173)
  - ex-008021: "twenty one fifty" is 5 syllables vs 4 digits; Q5 gives digits

### I-08 Year cue

- **Statement**: A 4-digit number is a year after a year cue and, with no cue at all, a year when it can be one and no
  counted noun or unit follows (Q26).
- **Trigger**: 4 digits, 1100 to 2099 without a cue, any 4 digits with one; a 3-digit year is digit plus pair.
- **Cues**: `in`, `since`, `until`, `by`, `during`, `circa`, `before`, `after`, `of`, `year`, `AD`, `BC`, a month
  name or `Q3` before it, an approximator (`about`, `around`) is transparent; a counted noun, unit, `%`, magnitude
  word or currency after it cancels the cue (`1500 rooms`, `2134 million`), except when the noun starts a new clause
  (`In 1999 people stopped`) or the number dates the noun (`1995 dollars`); 1000 to 1099 and exact thousands without
  a cue are cardinals.
- **Output**: Year reading (I-53); a quantity is a cardinal, or "N hundred" for a round hundred without a comma (I-50,
  I-52).
- **Precedence**: A counted noun after it beats the cue; beats the plain cardinal and I-03.
- **Coverage**: 610 rows (6.2%); flagged: 6 conflict, 18 misfit, 9 partial.
- **Examples**:
  - ex-005884: `In 1999.` -> `In nineteen ninety nine.`
  - ex-001496: `The study covers 2020-2024.` -> `The study covers twenty twenty to twenty twenty four.`
  - ex-006996: `Oct. 2023 was unusually dry.` -> `October twenty twenty three was unusually dry.`
- **Known exceptions** (14 rows labeled against the rule):
  - ex-000263: bare 1066 with no cue read as year; I-08 says 1000-1099 are cardinals
  - ex-000288: possessive 's keeps year reading before a counted noun; I-08 cancels the cue
  - ex-001019: bare 1066 read as year; I-08 says 1000-1099 are cardinals

### I-09 Attributive or predicate unit

- **Statement**: A unit used as a modifier is singular (`10 km walk`, `5 m² room`), a unit after a count is plural,
  and exactly one is singular (Q21).
- **Trigger**: A number plus unit, currency or hyphenated compound.
- **Cues**: A noun follows the unit; a hyphen joins number and unit; a verb, adverb, preposition, `per`, `and` or
  nothing follows means plural (a determiner alone does not force singular); a unit already written out is never
  changed; a written plural (`lbs.`, `oz.`) before a mass noun stays plural; a mass-noun phrase (`ounces of flour`)
  stays plural.
- **Output**: Singular unit name before a noun, "one" plus singular for exactly 1 (not 1.0); plural otherwise.
- **Precedence**: Applies inside I-23, I-26 and I-28.
- **Coverage**: 313 rows (3.2%); flagged: 13 conflict, 12 misfit, 1 partial.
- **Examples**:
  - ex-005980: `The rod is 5 mm thick and 20 cm long.` ->
    `The rod is five millimeters thick and twenty centimeters long.`
  - ex-008691: `We ordered a 12" pizza for lunch.` -> `We ordered a twelve inch pizza for lunch.`
  - ex-008152: `Wait 1 min, then 1 h, then 1 s.` -> `Wait one minute, then one hour, then one second.`
- **Known exceptions** (5 rows labeled against the rule):
  - ex-000047: bare km/h before noun "speed" is plural; I-09 says singular before a noun
  - ex-004002: 14,000km before noun fault length read plural; I-09 says singular before a noun
  - ex-006966: 12 pt. before "for" read singular "point"; I-09 says plural

### I-10 Range or identifier

- **Statement**: Two numbers joined by a dash are a range after a plural noun and an identifier after a singular noun
  (Q12).
- **Trigger**: `n-n`, `n–n` between numbers, days, months, pages.
- **Cues**: A plural noun before (`sections 3-4`, `ages 3-5`, `people`), a singular noun or `#` before
  (`Section 3-4`, `Room 12-14`, `ticket #217-6`), `between`; with no noun the endpoints decide: the right one must not
  start with 0, a shorthand year end must be larger than the start's last two digits, and an unreadable pair such as
  `12-3456` is an identifier; `9–5` is a range although it descends (idiom).
- **Output**: "to", "through" or "dash" (I-31, I-20).
- **Precedence**: The noun cue beats the endpoint shape; beats I-20 when the cue says range; loses to I-22 and I-23.
- **Coverage**: 154 rows (1.6%); flagged: 6 conflict, 13 misfit, 3 partial.
- **Examples**:
  - ex-001532: `Read ages 3-5 now` -> `Read ages three to five now`
  - ex-005293: `Use 18-25 questions as a rough complexity heuristic, not a hard limit or target` ->
    `Use eighteen to twenty five questions as a rough complexity heuristic, not a hard limit or target`
  - ex-005713: `The album was recorded in 1995-97 at an old studio.` ->
    `The album was recorded in nineteen ninety five to ninety seven at an old studio.`
- **Known exceptions** (3 rows labeled against the rule):
  - ex-001490: chain 1–2–3 after "steps" read as list "one, two, three", not "to"
  - ex-001578: descending 217-6 read as range "to"; I-10 expects identifier or "and"
  - ex-009803: 737-800 aircraft model read "dash" though endpoint rule says range

### I-11 Abbreviation position and word use

- **Statement**: Position decides an ambiguous abbreviation (`Ms`, `St`, `Sr`, `Dr`, `Ft`, `Sec`, `Co`, `Ste`, `Fr`,
  `Rep`) and an ordinary word keeps its meaning (Q31).
- **Trigger**: A listed abbreviation with or without a period.
- **Cues**: Before a capitalized name: title or Saint (`St. Mary`, `Dr. Smith`); after a street or business name:
  street type or company (`Wall St. Journal`, `Acme Co.`); after a name: suffix (`Smith Sr.`); after a number: unit
  (`5 ft.`, `5 Sec. Clark`); before chapter:verse: a book (`Gen. 1:1`); `Mar.`, `Sun.` and `No.` stay words after
  `the`, `not` or a pronoun and before a capitalized sentence. A bare listed abbreviation expands whatever follows;
  `Jan` without a period stays a name. Exceptions that name a place (`Ft. Worth`, `Mt. Davidson`) are list entries.
- **Output**: The expansion that position selects (L-04).
- **Precedence**: The number cue beats the name cue; applies inside I-41 and I-44.
- **Coverage**: 332 rows (3.4%); flagged: 21 conflict, 6 misfit, 4 partial.
- **Examples**:
  - ex-003092: `Dr. Smith` -> `Doctor Smith`
  - ex-007170: `Pvt. Hale and Cpl. Reyes met Adm. Cho at Ft. Meade.` ->
    `Private Hale and Corporal Reyes met Admiral Cho at Fort Meade.`
  - ex-003034: `Dr. Smith & Mr. Jones live on Main St. It is nice.` ->
    `Doctor Smith and Mister Jones live on Main Street. It is nice.`
- **Known exceptions** (1 rows labeled against the rule):
  - ex-007235: Ste. before a place name reads Saint; I-11 lists Ste only as Suite

### I-12 Dotted and slashed digit groups: which class

- **Statement**: Digit groups joined by `.`, `/` or `-` are classified by shape and cue: date, IPv4 address, version,
  phone number, decimal or identifier (Q7, Q13, Q32).
- **Trigger**: Three or four numeric groups with `.`, `/` or `-`.
- **Cues**: A version word or `v` before it (`Version`, `release`, `build`, `rev`, `tag`) makes a version and beats
  even a valid date; four groups of 0 to 255 with no version cue are an address; dotted dates are day first, slash
  and dash dates are month first; a dotted group that is valid only month first (`12.25.2024`) is read as numbers
  with "dot", one that is impossible both ways (`13.13.2026`) is a version; a year-first dotted group
  (`2026.12.07`) is a version; a slash date whose month slot is out of range is not re-read day first (read as
  numbers with "slash"); a day up to 31 is a date even if the month is shorter (Feb 30); phone shape (3-3-4, 3-4)
  after Call, Dial, Fax; a `#` before the group makes an identifier.
- **Output**: Class chosen: I-22, I-18, I-17, I-19, I-55 or I-20.
- **Precedence**: Version cue beats everything; valid date beats version; address beats version without a cue.
- **Coverage**: 284 rows (2.9%); flagged: 30 conflict, 11 misfit, 1 partial.
- **Examples**:
  - ex-006313: `We leave on 5/2.` -> `We leave on May second.`
  - ex-008241: `The field was blank, shown as 00/00/0000.` ->
    `The field was blank, shown as zero zero slash zero zero slash zero zero zero zero.`
  - ex-001371: `The deadline is 12-25-2024 at noon.` ->
    `The deadline is December twenty fifth twenty twenty four at noon.`
- **Known exceptions** (8 rows labeled against the rule):
  - ex-000604: four dotted groups with 2026 (not an address) read with "dot", not "point"
  - ex-000760: second 1.10.2.3 has no version cue yet reads "point"; ex-000754 says "dot"
  - ex-001382: 1/1/00 read as numbers; 1/1/05 and 1/2/24 are read as dates

### I-13 Short ambiguous token

- **Statement**: A one- or two-letter token that can be a unit, a magnitude, an ordinary word, an initialism or a state
  code is read by its neighbors.
- **Trigger**: `m`, `M`, `K`, `s`, `l`, `d`, `g`, `A`, `L`, `N`, `E`, `S`, `W`, `in`, `a`, `pt`, `MB`, `US`, `IT`,
  `AM`, `OR`, `OK`, `ME`, `HI`, `OH`, `PA`, `LA`, `WHO`, `ID`, `M 7.4`.
- **Cues**: After a number: `m` is meters, `M` before a counted noun or after a currency sign is million, `in` is
  inches only before a dimension word or at a clause end, `s` is seconds (a price with a period is shillings, a
  tens plural is a decade), `g` is grams (G-force only with a force noun), `K` is thousand; a time word before `m`
  means minutes; after an identifier head (`Runway`, `Room`, `Type`) a letter stays a letter (`5L`, `4G`); a
  compass letter after a street type or at an address end is a direction; after `City,` a two-letter code is a
  state; after `the`, a preposition or a digit an ambiguous capital word is an initialism, after a verb or at a
  sentence start it is the word; `M` before a decimal in an earthquake line is "Magnitude"; in a shouted run
  ambiguous words stay words unless a number or `the` precedes (I-49).
- **Output**: The reading the cue selects (L-05, L-15).
- **Precedence**: Decides first; beats I-28, I-29, I-21 and I-42 for these tokens; loses to a longer idea that owns
  the token.
- **Coverage**: 478 rows (4.9%); flagged: 30 conflict, 19 misfit, 2 partial.
- **Examples**:
  - ex-003215: `OK, let's go.` -> `Okay, let's go.`
  - ex-008536: `The 5s are sold out in the store.` -> `The fives are sold out in the store.`
  - ex-008564: `She sat in room 5B near the window.` -> `She sat in room five B near the window.`
- **Known exceptions** (12 rows labeled against the rule):
  - ex-001247: glued "5M from the goal" is meters; spaced "5 M from closing" is million
  - ex-003046: sentence-start US spelled; I-13 says an ambiguous capital there is the word
  - ex-004045: number plus in before a verb read inches; I-13 allows only dimension word or clause end

## 3. Technical tokens

### I-14 Web address and e-mail

- **Statement**: Web addresses, domain names and e-mail addresses are spoken piece by piece with "dot", "slash",
  "colon", "at" and "dash".
- **Trigger**: `scheme://`, `www.`, a dotted name ending in a TLD, `name@host`, `[at]`, `AT`/`DOT` spelled.
- **Output**: Scheme letters are spelled (`H T T P S`), words stay words, a label on the letters list is spelled even
  in lower case (`time.nist.gov` "time dot N I S T dot gov"), a known extension follows L-09, numbers in a path read
  grouped (I-52), `#` is "hash", `?` "question mark", `=` "equals", `&` "and", `~` "tilde".
- **Precedence**: Beats I-15, I-22 (except a date-shaped path segment), I-37 and I-46 inside the address; loses to
  I-42 for a listed initialism label.
- **Coverage**: 210 rows (2.1%); flagged: 2 conflict, 7 misfit, 8 partial.
- **Examples**:
  - ex-003012: `Write to a@b.co soon.` -> `Write to a at b dot co soon.`
  - ex-009164: `The domains example.com, example.net, and example.org are reserved.` ->
    `The domains example dot com, example dot net, and example dot org are reserved.`
  - ex-009139: `The spec (see https://example.com/spec) covers this.` ->
    `The spec (see H T T P S colon slash slash example dot com slash spec) covers this.`
- **Known exceptions** (3 rows labeled against the rule):
  - ex-009125: query "&" said "ampersand"; I-14 says "and" (ex-009192 says "and")
  - ex-009126: query "&" said "ampersand"; I-14 says "and" (ex-009192 says "and")
  - ex-009192: query "&" said "and" per I-14, but "ampersand" in ex-009125 and ex-009126

### I-15 Path, code token, flag and command

- **Statement**: Code-like text is spoken literally: slash, dot, underscore, dash dash, `src` as "source", short
  extensions spelled and pronounceable ones as words (Q2).
- **Trigger**: `/`-separated paths, `~/`, `./`, `snake_case`, `--flag`, `file.ext`, `Foo.Bar`, shell commands,
  inline code, camel and Pascal case words inside prose.
- **Output**: Each separator by name (L-11); words as words or letters; digits by I-50; camel case split at the
  capitals in prose and in URL segments; a compact date or date-shaped id inside a kebab name is read as digits.
- **Precedence**: Beats I-43, I-32, I-31 and I-38 inside code and in code-like prose tokens (media type
  `text/plain`, branch `origin/main`, port mapping `8080:80`, flag `head -5`), and I-22 for date-shaped ids in file
  names; loses to I-14.
- **Coverage**: 294 rows (3.0%); flagged: 11 conflict, 11 misfit, 25 partial.
- **Examples**:
  - ex-009303: `The class StreamReader owns the buffer.` -> `The class Stream Reader owns the buffer.`
  - ex-003021: `Save it as file.txt first.` -> `Save it as file dot T X T first.`
  - ex-009361: `Stop it with kill -9 1234 if it hangs.` -> `Stop it with kill dash nine twelve thirty four if it hangs.`
- **Known exceptions** (5 rows labeled against the rule):
  - ex-005261: "b two" lower case; same -b2 suffix is "B two" in ex-005193
  - ex-005378: "MaxValue" left whole; I-15 splits Pascal case in prose
  - ex-006538: #include says "pound include"; catalog says "hash include"; angle brackets silent

### I-16 Hex and hash strings

- **Statement**: Long hexadecimal and hash strings are read character by character; `0x` is "hex" (Q19).
- **Trigger**: 6 or more hex characters mixing digits and letters, `0x..`, UUIDs, commit ids, digests, plates, tail
  numbers, MAC and IPv6 addresses.
- **Output**: Each digit as a digit ("zero" for a leading zero), each letter as a spelled letter.
- **Precedence**: Beats I-37 for the digit runs inside.
- **Coverage**: 36 rows (0.4%); flagged: 0 conflict, 7 misfit, 5 partial.
- **Examples**:
  - ex-009330: `The flag is 0xFF in the header.` -> `The flag is hex F F in the header.`
  - ex-008035: `Wire it to GB82 WEST 1234 5698 7654 32.` ->
    `Wire it to G B eight two W E S T one two three four five six nine eight seven six five four three two.`
  - ex-006524: `Set the color to #FF8800 in the stylesheet.` ->
    `Set the color to hash F F eight eight zero zero in the stylesheet.`
- **Known exceptions** (7 rows labeled against the rule):
  - ex-000825: 0x1F read "zero x one F"; I-16 says 0x is "hex"
  - ex-001727: 0x read "zero x" plus digits; I-16 says "hex"
  - ex-001747: 0x read "zero x" plus digits; I-16 says "hex"

### I-17 Version

- **Statement**: A dotted numeric version is spoken with "point"; a leading `v` or a written "version" is spoken
  "version" (Q7).
- **Trigger**: `v1.2.3`, `3.12.4`, `2.0`, `1.2.3-rc1`, `Section 3.1.2`, after `Version`, `release`, `build`.
- **Cues**: I-12.
- **Output**: Components joined by "point"; a component is read by I-50 (1-2 digits), I-52 (3-4 digits, or a year
  pair), I-51 (leading zero or 5+ digits); a pre-release suffix follows as a word (`beta`, `R C one`).
- **Precedence**: Loses to I-18 for four 0-255 groups without a version cue and to I-22 for a valid date without
  one; beats I-55 for 3 or more groups (`or later` after a two-group number is a version, a unit word after it means
  a decimal).
- **Coverage**: 188 rows (1.9%); flagged: 15 conflict, 11 misfit, 6 partial.
- **Examples**:
  - ex-001662: `Try 2.1-beta now.` -> `Try two point one beta now.`
  - ex-009077: `Compare 1.2.3 against 1.2.4 and 1.3.0 and 2.0.0.` ->
    `Compare one point two point three against one point two point four and one point three point zero and two point zero point zero.`
  - ex-007990: `The monitor has HDMI 2.1 input.` -> `The monitor has H D M I two point one input.`
- **Known exceptions** (4 rows labeled against the rule):
  - ex-003060: I-19>I-17: 3-3-4 dotted shape is a phone without a cue; misfit: tail 8901 read "zero", not "oh"
  - ex-003139: 1.2.3-beta read "dot"; I-17 and ex-003126 read "point"
  - ex-005578: precedence: two-group 3.12 read as version; I-17 beats I-55 only for 3+ groups

### I-18 IP address and port

- **Statement**: IPv4 addresses are spoken with "dot", each octet at its shortest reading, and a port follows
  "colon" (Q7).
- **Trigger**: Four dotted groups of 0 to 255, optional `:port` or `/prefix`.
- **Output**: Octets of 1-2 digits and round hundreds as numbers, other 3-digit octets digit by digit.
- **Precedence**: Beats I-17 without a version cue.
- **Coverage**: 45 rows (0.5%); flagged: 1 conflict, 3 misfit, 0 partial.
- **Examples**:
  - ex-008991: `Ping 8.8.8.8 to test the link.` -> `Ping eight dot eight dot eight dot eight to test the link.`
  - ex-000764: `I saw 10.0.0.1/24 in the notes.` ->
    `I saw ten dot zero dot zero dot one slash twenty four in the notes.`
  - ex-009004: `The service answers at 127.0.0.1:5432 locally.` ->
    `The service answers at one two seven dot zero dot zero dot one colon five four three two locally.`
- **Known exceptions** (1 rows labeled against the rule):
  - ex-009015: 256 is not a valid octet, yet read as an address

### I-19 Phone number

- **Statement**: A phone number is spoken digit by digit in groups with pauses; toll-free `1-800` says "eight
  hundred"; `+` is "plus"; `ext.` is "extension" (Q23).
- **Trigger**: 7 or 10 digits in 3-4 or 3-3-4 groups with `-`, `.`, space or `(555)`, `+cc`, `1-800`, after `Call`,
  `Dial`, `tel`, `Fax`.
- **Output**: Groups separated by commas, digits by I-51 (a group-initial zero is "oh" after `5`s and in a 4-digit
  group); service codes (911, 9-1-1) digit by digit.
- **Precedence**: Beats I-20 and I-31 for the dashes when the shape is 3-4 or 3-3-4; loses to I-22 when the groups are
  a date, to I-20 when a group is too long (`234-567-89012`), and to I-10 when a plural noun or `Part` cue says range
  or identifier.
- **Coverage**: 133 rows (1.4%); flagged: 5 conflict, 5 misfit, 9 partial.
- **Examples**:
  - ex-000710: `Call 555-1234 now.` -> `Call five five five, one two three four now.`
  - ex-001584: `He wrote '555-1234' on the note.` -> `He wrote 'five five five, one two three four' on the note.`
  - ex-000715: `The label says (234)-567-8901 near the door.` ->
    `The label says two three four, five six seven, eight nine oh one near the door.`
- **Known exceptions** (3 rows labeled against the rule):
  - ex-003060: I-19>I-17: 3-3-4 dotted shape is a phone without a cue; misfit: tail 8901 read "zero", not "oh"
  - ex-004299: middle initial N. keeps its period; other initials drop it (3482, 4025)
  - ex-008963: x123 extension read digit by digit; 3-digit ids elsewhere are grouped

### I-20 Dashed digit groups and identifiers

- **Statement**: Familiar patterns (SSN `123-45-6789`) are spoken in groups with pauses; any other dashed digit
  group says "dash" between groups (Q1).
- **Trigger**: Digit groups joined by `-`: SSN 3-2-4, ZIP+4, account `1234-5678`, `SCP-049-2`, `12-3456`.
- **Output**: Groups by I-51 or I-52, joined by "dash" (a pause for a familiar pattern).
- **Precedence**: Loses to I-19, I-22, I-31 (range cue), I-32; beats I-37.
- **Coverage**: 165 rows (1.7%); flagged: 8 conflict, 22 misfit, 6 partial.
- **Examples**:
  - ex-000745: `It was item 035-04.` -> `It was item zero three five dash zero four.`
  - ex-002865: `Council O5-2-A met.` -> `Council O five dash two A met.`
  - ex-002820: `Test SCP-093-7 again.` -> `Test S C P zero nine three dash seven again.`
- **Known exceptions** (4 rows labeled against the rule):
  - ex-003942: citation-key brackets kept; 3938, 3939, 3946 drop them
  - ex-008977: SSN-shaped id after Ticket says "dash"; I-20 says familiar patterns use pauses
  - ex-008980: counting chant 1-2-3 has silent hyphens; I-20 says "dash"

### I-21 Letter-digit identifier and formula

- **Statement**: A token of letters and digits is spoken as its parts: letters spelled or as a word, digit runs by
  the identifier reading, the hyphen between letters and digits silent (Q1, Q5, Q8).
- **Trigger**: `A4`, `B12`, `COVID-19`, `CVE-2026-1234`, `SCP-049`, `C4-26-05`, `5L`, `12B`, `3-D`, `H2O`, `NaHCO3`.
- **Output**: A letter part by I-56 or as a word (L-01); a digit run by I-50 (1-2 digits), I-52 (3-4 digits) or I-51;
  a formula's element letters are spelled and counts are cardinals (`H two O`).
- **Precedence**: Beats I-15 for plain identifiers; I-13 decides first whether the letters are a unit (`5 L` liters)
  or part of the name (`Runway 5L`); `401k` and `3-D` are names; a Roman numeral after a letter-digit id stays
  letters (`SCP-045-IV`, with exceptions).
- **Coverage**: 659 rows (6.7%); flagged: 20 conflict, 47 misfit, 19 partial.
- **Examples**:
  - ex-001760: `Use version5 now.` -> `Use version five now.`
  - ex-002794: `The key A1B2C3D4E5F6G7 is long.` -> `The key A one B two C three D four E five F six G seven is long.`
  - ex-008002: `CWE-79 is cross-site scripting.` -> `C W E seventy nine is cross-site scripting.`
- **Known exceptions** (23 rows labeled against the rule):
  - ex-000100: precedence: I-36>I-21; numeral after SCP-045 id read as cardinal, catalog says stays letters
  - ex-000101: precedence: I-36>I-21; -XL, -I, -IIII after SCP id read as cardinals
  - ex-000204: "pre-SCP-049-2" keeps the pre- hyphen as written but ex-000163 "pre-SCP-035" drops it

## 4. Structured values

### I-22 Date

- **Statement**: A date is spoken as month name, ordinal day and year in the written order; abbreviations expand
  (Q4, Q32).
- **Trigger**: `Month d, yyyy`, `d Month yyyy`, `Mon. d`, `d/m/yyyy`, `d.m.yyyy`, `yyyy-mm-dd`, `the 3rd of May`,
  weekday abbreviations, `Sept. 11`.
- **Cues**: I-12; a month token expands only next to a day or year number (lowercase `may 5` is not a date; `May 5
  people` is a cardinal, `Dec. 25 people` a date); after `on` a slash pair is a date, after `of` or a quantity a
  fraction (I-30), `9/11` after `the` or `after` is the event.
- **Output**: "March fifth, twenty twenty four"; day first: "the fifteenth of March"; ISO year first is spoken month
  day year; the year by I-53, a two-digit year as written (`oh five`); a day of 1 to 31 is a date even for Feb 30;
  an out-of-range group is read as numbers with the separators (Q13).
- **Precedence**: Beats I-17, I-20, I-31, I-32 for the same shape when the cue says date; a valid month-first dashed
  date beats I-20; an out-of-range month makes I-20 win.
- **Coverage**: 694 rows (7.1%); flagged: 19 conflict, 20 misfit, 8 partial.
- **Examples**:
  - ex-000639: `5 Mar.` -> `the fifth of March.`
  - ex-008206: `See you on December 11th.` -> `See you on December eleventh.`
  - ex-004743: `Jackson's victory over the British, January 8, 1815.` ->
    `Jackson's victory over the British, January eighth, eighteen fifteen.`
- **Known exceptions** (8 rows labeled against the rule):
  - ex-001456: stray period after May dropped and date read; ex-001452 treats it as sentence end
  - ex-003899: table-column commas uncovered; 5-digit day count 61044 read as cardinal
  - ex-003900: table-column commas uncovered; 0000 UTC read digit by digit, not midnight or hundred

### I-23 Clock time

- **Statement**: `h:mm` is "h mm" with "oh" for a single zero, `:00` is "o'clock" up to 12 and "hundred" from 13, with
  A M and P M spelled and no conversion (Q17).
- **Trigger**: `5:30`, `07:05`, `17:00`, `5 p.m.`, `2300`, `6:03 PM EST`, `18:03Z`, `00:00`, `12:00 noon`, `4.30 P. M.`
- **Cues**: A time cue (`at`, `by`, `from`, am/pm, zone) for a bare hour or 4 digits; `h.mm` is a time with am/pm
  or `at`; a ratio or scale noun (`ratio`, `mix`, `scale`) makes `3:2` a ratio (I-32); a book name before `3:16`
  makes a citation (I-34); a game-clock noun keeps it a time.
- **Output**: Hours and minutes as cardinals; "o'clock" (also with a meridiem); "hundred" for a 24-hour `:00`;
  "midnight" for a standalone 00:00; `12:00 noon` "twelve noon"; `h:mm:ss` "h mm ss" or, after a duration cue,
  "h hours, mm minutes and ss seconds"; `0530` "zero five thirty"; a colon-less hour with a meridiem (`500 PM`)
  has no "o'clock"; an ISO `T` between date and time is "at"; zone and `Z` ("Zulu") per L-12; an impossible value
  is read as numbers (Q13).
- **Precedence**: Beats I-31 and I-55 for `h:mm` and `h.mm`; loses to I-24 with a duration cue, to I-32 with a ratio
  cue and to I-34 after a book name.
- **Coverage**: 389 rows (4.0%); flagged: 3 conflict, 20 misfit, 11 partial.
- **Examples**:
  - ex-000549: `He pointed at 00:00 again.` -> `He pointed at midnight again.`
  - ex-002457: `Meet at 5:30 pm. Then go.` -> `Meet at five thirty P M. Then go.`
  - ex-006553: `The Q&A session starts at 3 pm.` -> `The Q and A session starts at three P M.`
- **Known exceptions** (11 rows labeled against the rule):
  - ex-000569: impossible 13:30pm read as a time without "colon"; Q13 says spoken separators
  - ex-003664: hhmm plus meridiem read five P M without o'clock; I-23 says o'clock
  - ex-003666: hhmm plus meridiem read five P M without o'clock; I-23 says o'clock

### I-24 Duration

- **Statement**: A duration with unit letters is spoken as counted units joined by commas and "and" (Q35).
- **Trigger**: `5h 30m 15s`, `1 hr. 15 min.`, `00:03:42` after took or lasted, `5h30`, `5'30" per mile`.
- **Output**: Each unit expanded and pluralized; "and" before the last; a pair of non-time units (`5 lb 3 oz`) is
  just two measures without "and" (I-28).
- **Precedence**: Beats I-28 for adjacent time units and I-23 for `h:mm:ss` with a duration cue.
- **Coverage**: 29 rows (0.3%); flagged: 5 conflict, 0 misfit, 4 partial.
- **Examples**:
  - ex-008340: `Uptime is 1d 4h 2m now.` -> `Uptime is one day, four hours and two minutes now.`
  - ex-008343: `Run time is 2 h 15 min on average.` -> `Run time is two hours and fifteen minutes on average.`
  - ex-008141: `The clip lasts 1:05:33.5 in total.` ->
    `The clip lasts one hour, five minutes and thirty three point five seconds in total.`
- **Known exceptions**: none flagged.

### I-25 Year, century and abbreviated year

- **Statement**: A year is spoken the American way, a century as an ordinal, and an abbreviated year as written with
  no century added (Q11, Q20, Q26).
- **Trigger**: 4 digits with a year cue; `20th century`; `'05`; `1995-97`; `mid-1990s`.
- **Output**: I-53; `'05` "oh five"; `'00` "zero zero".
- **Precedence**: Beats I-50 when the cue is present; loses to I-22 inside a date.
- **Coverage**: 495 rows (5.0%); flagged: 1 conflict, 16 misfit, 10 partial.
- **Examples**:
  - ex-008303: `Back in '05 we moved west.` -> `Back in oh five we moved west.`
  - ex-009581: `Prior work agrees (Smith et al., 2020).` -> `Prior work agrees (Smith et al., twenty twenty).`
  - ex-000579: `The label says 1/2/24 near the door.` -> `The label says January second twenty four near the door.`
- **Known exceptions** (3 rows labeled against the rule):
  - ex-004615: one-digit year end read "seven"; ex-005002 and ex-005004 complete it to "forty seven"
  - ex-005002: one-digit year end completed to "forty seven"; ex-004615 reads "seven"
  - ex-005003: one-digit year end completed to "forty seven"; ex-004615 reads "seven"

### I-26 Currency

- **Statement**: Currency is spoken amount first then the currency name; dollars add "and ... cents"; old British money
  is spoken traditionally (Q25).
- **Trigger**: `$5.50`, `€5`, `£4`, `5 USD`, `US$5`, `$10k`, `$5–$10`, `7s. 6d.`, `.50` as price.
- **Output**: "five dollars and fifty cents"; sub-dollar "ninety nine cents"; pounds and euros short "five pounds
  fifty"; yen has no cents; a code is its currency name (L-06); a range or magnitude says the unit once at the end
  (Q34); three or more decimals are a decimal plus the name; `7s. 6d.` "seven shillings and sixpence", `2/6` and
  `30s.` likewise; a number of hundreds after a currency sign is "forty seven hundred"; exactly one is singular.
- **Precedence**: Beats I-28, I-30, I-37 and I-47 (`30s.`); loses to I-45 for a shell variable (`$1` "dollar one");
  I-29 is nested inside.
- **Coverage**: 452 rows (4.6%); flagged: 8 conflict, 8 misfit, 16 partial.
- **Examples**:
  - ex-008825: `The stamp was £0.01 in the old scheme.` -> `The stamp was one penny in the old scheme.`
  - ex-000383: `The label says $5 near the door.` -> `The label says five dollars near the door.`
  - ex-000880: `I saw ¥1.00 in the notes.` -> `I saw one point zero zero yen in the notes.`
- **Known exceptions** (1 rows labeled against the rule):
  - ex-009082: €1.200 read as 1200 (dot thousands); I-26 says three decimals are a decimal

### I-27 Percent and per mille

- **Statement**: `%` is "percent", `‰` is "per mille" and `bps` is "basis points".
- **Trigger**: A number followed by `%`, `percent`, `per cent`, `‰`, `bps`.
- **Output**: Number then the word; a range says it once at the end.
- **Precedence**: Beats I-45 for the symbol.
- **Coverage**: 232 rows (2.4%); flagged: 0 conflict, 5 misfit, 0 partial.
- **Examples**:
  - ex-004430: `and five per cent. on the sum that might be recovered.` ->
    `and five percent on the sum that might be recovered.`
  - ex-005399: `The new tests cover 100% of the 2 changed files.` ->
    `The new tests cover one hundred percent of the two changed files.`
  - ex-003648: `.REST OF THIS AFTERNOON...Partly sunny with a 20 percent chance of rain.` ->
    `.REST OF THIS AFTERNOON...Partly sunny with a twenty percent chance of rain.`
- **Known exceptions** (5 rows labeled against the rule):
  - ex-004960: "per cent" kept as two words; I-27 says "percent"
  - ex-004961: "per cent" kept as two words; I-27 says "percent"
  - ex-005219: "from X% to Y%" says percent twice; "X% to Y%" says it once

### I-28 Measure

- **Statement**: A number followed by a unit is spoken with the unit's name, singular or plural by I-09 (Q21).
- **Trigger**: Number and a symbol or abbreviation of L-05 (`km`, `ft.`, `kg`, `mph`, `°C`, `5'10"`, `m²`, `µg/m³`,
  `KB`, `GiB`, `kt`); a bare unit with no number.
- **Output**: Number per I-37, unit per L-05 (compound units "per", "squared", "cubic"); a temperature says
  "degrees"; feet and inches "five foot ten"; a range says the unit once at the end (`65° to 68° F`); `per kg` is
  singular; a bare unit with no number is expanded too (`the kg`).
- **Precedence**: Beats I-21 and I-29 when the letters are a listed unit (after I-13 decides); loses to I-26 with a
  currency sign.
- **Coverage**: 1006 rows (10.3%); flagged: 21 conflict, 28 misfit, 8 partial.
- **Examples**:
  - ex-003697: `WIND (MPH)` -> `WIND (miles per hour)`
  - ex-008147: `Allow 90 min for the drive.` -> `Allow ninety minutes for the drive.`
  - ex-007161: `The baby is 6 mos. old and weighs 18 lbs.` -> `The baby is six months old and weighs eighteen pounds.`
- **Known exceptions** (6 rows labeled against the rule):
  - ex-001296: "10 m long ... room" plural before a noun; "6 ft tall man" is singular
  - ex-002586: I-28>I-41: Sec. after a number is seconds; misfit: sentence period dropped, kept in ex-002129
  - ex-004095: msADV spelled M S A D V here but m s A D V in 4078, 4096

### I-29 Magnitude suffix

- **Statement**: A letter suffix `K`, `M`, `B` after a number multiplies it; K is thousand at the shortest reading;
  `401k` is a name (Q28).
- **Trigger**: `10K`, `1.5k`, `2.7M`, `25m`, `$3k`, `128K tokens`, `4K display`, `5K race`.
- **Output**: `10K` "ten thousand" (also for a race or display, see the open question); `1.5k` "fifteen
  hundred"; `1.25k` "twelve hundred fifty"; M and B with "point"; `401k` "four oh one K".
- **Precedence**: I-13 decides unit versus magnitude first; the name list (L-17) beats it for `401k`.
- **Coverage**: 103 rows (1.0%); flagged: 5 conflict, 3 misfit, 2 partial.
- **Examples**:
  - ex-001788: `She ran 10k today.` -> `She ran ten thousand today.`
  - ex-000421: `He pointed at $3B again.` -> `He pointed at three billion dollars again.`
  - ex-000422: `She wrote $1.5m on the sign.` -> `She wrote one point five million dollars on the sign.`
- **Known exceptions** (5 rows labeled against the rule):
  - ex-008570: 4K display read "four K"; I-29 lists 4K display as "four thousand"
  - ex-008724: 5K race read "five K"; I-29 says thousand (race/display open question)
  - ex-008725: 5K run read "five K" while 5K money is "five thousand"

### I-30 Fraction

- **Statement**: A fraction is spoken by name when the denominator is common and "over" otherwise; a mixed number
  joins with "and" (Q10).
- **Trigger**: `3/4`, `1 1/2`, `½`, `5/16`, `22/7`, `5/2`, `1/100`.
- **Cues**: Denominator up to about 16, or 32 or 64, is named, plural when the numerator exceeds one (improper
  fractions are named too: "five halves"); larger denominators are "over" (`22/7`; the labels split on 100 and
  1000); "of a" before a cooking volume unit (`one half of a cup`), none before inch or mile.
- **Output**: "three quarters", "one and a half", "five sixteenths", "twenty two over seven".
- **Precedence**: Loses to I-22 (date), I-32 ("out of", ratio), I-26 (`2/6` old money) and I-15 (path); beats I-31.
- **Coverage**: 293 rows (3.0%); flagged: 8 conflict, 12 misfit, 6 partial.
- **Examples**:
  - ex-004933: `⅓ cup molasses` -> `one third of a cup molasses`
  - ex-006207: `Pour ⅓ of the batter into the pan.` -> `Pour one third of the batter into the pan.`
  - ex-006258: `The fee is ½% of the balance.` -> `The fee is one half percent of the balance.`
- **Known exceptions** (11 rows labeled against the rule):
  - ex-002380: "won 0/2 of the games" named "zero halves"; ex-001715 reads "out of"
  - ex-002381: "won 2/2 of the games" named "two halves"; ex-001715 reads "out of"
  - ex-006185: 1/100 named "hundredth"; catalog says denominators of 100 and up read "over"; labels split

### I-31 Range

- **Statement**: Two numbers or names joined by a dash or en dash are a range, spoken with "to" or "through" (Q12).
- **Trigger**: `9–5`, `10-20`, `Mon-Fri`, `1990-1999`, `5-10 minute`, `$5–$10`, `between 5-10`.
- **Cues**: I-10.
- **Output**: "to" by default (months and dates too: `September to November`); "through" for weekdays, pages and
  citation ranges; `between A-B` "between A and B"; a unit once at the end (Q34), a percent range once; a year range
  reads both years.
- **Precedence**: Loses to I-20 for an identifier, to I-32 for a score or record, to I-22 for dates with a year and to
  I-38 after a calculation verb (`Evaluate 9-5`); beats I-37.
- **Coverage**: 311 rows (3.2%); flagged: 7 conflict, 16 misfit, 7 partial.
- **Examples**:
  - ex-009611: `Pick a letter from A-Z.` -> `Pick a letter from A to Z.`
  - ex-000290: `Between 1914-1917 it ended.` -> `Between nineteen fourteen and nineteen seventeen it ended.`
  - ex-006749: `Open Mon–Fri, 9–5.` -> `Open Monday through Friday, nine to five.`
- **Known exceptions** (8 rows labeled against the rule):
  - ex-001577: I-46>I-31: hash blocks the year range; misfit: 1995 digit by digit, 1990 as pair
  - ex-001827: phone tail 8901 read "zero", but ex-001637 reads single zero "oh"
  - ex-003636: between 5-10 read between five to ten; I-31 says between A and B

### I-32 Paired numbers

- **Statement**: Two numbers joined by `/`, `:` or `-` are a ratio, score, odds, position or pair, spoken "to", "out
  of", "of", "over" or as a bare pair by context (Q24).
- **Trigger**: `3/4 jobs passed`, `16:9`, `3-1`, `50/50`, `2 out of 3`, `70/30`, `24/7`, `5/5 workers`.
- **Cues**: A score verb (won, lost) or sports noun means "to"; a rating or counted success noun means "out of"; a
  counter noun (page, step, file) means "of"; a ratio, mix or scale noun means "to"; a size or screen noun means
  "by"; a blood-pressure noun means "over"; a record or tally noun (`7-2 record`, `3-5 start`) says "and"; idioms
  (`24/7`, `9/11`, `70/30`) drop the connector.
- **Output**: "to", "by", "out of", "of", "over", "and" or a bare pair; each side a cardinal or a pair reading.
- **Precedence**: Beats I-30, I-31 and I-23 when its cue is present; loses to I-22 (`born on 9/11`) and I-31 after a
  plural counted noun (`pages 3-10`).
- **Coverage**: 171 rows (1.7%); flagged: 27 conflict, 7 misfit, 3 partial.
- **Examples**:
  - ex-001535: `She won 3-2` -> `She won three to two`
  - ex-006350: `Downloading file 3/10 now.` -> `Downloading file three of ten now.`
  - ex-006360: `5/5 checks passed on the first try.` -> `Five out of five checks passed on the first try.`
- **Known exceptions** (4 rows labeled against the rule):
  - ex-005443: "epoch 12/50" read "out of"; counter noun cue says "of"
  - ex-006396: set scores after "won" read bare pairs; catalog says "to"
  - ex-006401: record 5-0 reads "five and oh"; scores 2-0 read "two to zero"

### I-33 Coordinates and angles

- **Statement**: A degrees-minutes-seconds or decimal-degree coordinate is spoken with "degrees", "minutes",
  "seconds" and the direction word.
- **Trigger**: `36° 15′ 20″ N`, `40.7128° N`, `23.1N 49.8W`, `Lat. 5° 14' N`.
- **Output**: Counts per I-37, unit words, `N` "North".
- **Precedence**: Beats I-28 for `°` with a direction letter.
- **Coverage**: 31 rows (0.3%); flagged: 1 conflict, 1 misfit, 2 partial.
- **Examples**:
  - ex-008664: `Head N 45° E for two miles.` -> `Head north forty five degrees east for two miles.`
  - ex-008666: `The sun sat 23°30′ above the horizon.` ->
    `The sun sat twenty three degrees thirty minutes above the horizon.`
  - ex-008673: `The camp is at lat. 24° 24' S. in the survey.` ->
    `The camp is at latitude twenty four degrees twenty four minutes south in the survey.`
- **Known exceptions**: none flagged.

### I-34 Citation and legal reference

- **Statement**: A citation is spoken as written, in order: numbers as cardinals or pairs, punctuation silent (Q15).
- **Trigger**: `John 3:16`, `5 U.S.C. 804(2)`, `410 U.S. 113`, `Sec. 424.502`, `91 FR 10545`, `123 F.3d 456`.
- **Output**: Each number by I-50 or I-52, letters by I-56, a dotted section number with "point".
- **Precedence**: Beats I-23 (the colon) and I-30.
- **Coverage**: 83 rows (0.8%); flagged: 4 conflict, 5 misfit, 2 partial.
- **Examples**:
  - ex-009701: `The verse is Psalm 23:4.` -> `The verse is Psalm twenty three four.`
  - ex-004259: `40 CFR Parts 52 and 81` -> `forty C F R Parts fifty two and eighty one`
  - ex-004288: `This action is not a "major rule" as defined by 5 U.S.C. 804(2).` ->
    `This action is not a "major rule" as defined by five U S C eight oh four two.`
- **Known exceptions**: none flagged.

### I-35 Ordinal

- **Statement**: A numeric ordinal (`2nd`) is spoken as its ordinal word, whatever suffix is written.
- **Trigger**: `1st`, `22d`, `the 3rd of`, `0th`, `11st`, `01st`.
- **Output**: I-54; the value decides, not the suffix.
- **Precedence**: Inside I-22 the ordinal day is part of the date.
- **Coverage**: 290 rows (3.0%); flagged: 2 conflict, 7 misfit, 1 partial.
- **Examples**:
  - ex-006056: `Was she 2nd?` -> `Was she second?`
  - ex-006046: `The 2nd Amendment case reached the 9th Circuit.` ->
    `The second Amendment case reached the ninth Circuit.`
  - ex-004526: `This is the Devon County Chronicle of May 14th of this year.` ->
    `This is the Devon County Chronicle of May fourteenth of this year.`
- **Known exceptions** (4 rows labeled against the rule):
  - ex-000355: 01st read "zero first"; I-35 says the value decides ("first")
  - ex-000958: 01st read "zero first"; I-35 says the value decides ("first")
  - ex-007226: "floor" lower case here; "Floor" capitalized before a number (007224)

### I-36 Roman numeral

- **Statement**: A Roman numeral after a head word or a series name is a cardinal; with no head word it stays
  letters.
- **Trigger**: `Chapter IV`, `Super Bowl XCIX`, `World War II`, `Type II`, `Apollo XI`, `Rocky II`, `Artemis I`,
  `page vi`.
- **Cues**: Head words and series names (L-10): Chapter, Part, Act, Class, Type, Level, Phase, Super Bowl, World War,
  Apollo, Rocky; case does not matter after a head word; the value is a valid numeral (labels read up to 99, a few
  larger ones too); a single letter C, D, L, M stays a letter (`Chapter C`, `Class M`) and garment sizes stay letters
  (`Size XL`); after a letter-digit id the numeral stays letters (`SCP-045-IV`), after a letters-only name it is a
  cardinal (`AR-II`); `from I to V` reads numbers.
- **Output**: A cardinal (`Chapter four`); letters otherwise (I-56).
- **Precedence**: Beats I-42 for valid numerals after a head word; loses to I-40 after a ruler's or person's name
  and to I-21 after a letter-digit id.
- **Coverage**: 295 rows (3.0%); flagged: 4 conflict, 36 misfit, 8 partial.
- **Examples**:
  - ex-003527: `It launched from Operations and Support Building II at Kennedy Space Center in Florida.` ->
    `It launched from Operations and Support Building two at Kennedy Space Center in Florida.`
  - ex-001937: `The ranks are Phase II, Stage III, Tier IV, Grade V.` ->
    `The ranks are Phase two, Stage three, Tier four, Grade five.`
  - ex-004433: `CHAPTER I.` -> `CHAPTER one.`
- **Known exceptions** (28 rows labeled against the rule):
  - ex-000095: Super Bowl C read "one hundred"; catalog keeps a single C a letter
  - ex-000097: non-canonical IIII and XXXX read as numbers while VX and IXX stay letters
  - ex-000100: precedence: I-36>I-21; numeral after SCP-045 id read as cardinal, catalog says stays letters

### I-37 Plain numbers

- **Statement**: A number with no other cue is a cardinal; a decimal point is "point"; a leading minus is "minus";
  thousands separators are ignored; a leading zero and an identifier of 5 or more digits are read digit by digit,
  while a long number that is a value (`86400 s`, `100000 visitors`) is a cardinal (Q5, Q14, Q19).
- **Trigger**: `42`, `1,234`, `3.14`, `.5`, `-5`, `000123`, `100000`, `5 million`, `1,23`.
- **Output**: I-50, I-55, I-51; a magnitude word is kept; a comma that is not a thousands separator is "comma"
  between groups.
- **Precedence**: The default for numbers; every more specific idea beats it.
- **Coverage**: 1243 rows (12.7%); flagged: 23 conflict, 60 misfit, 32 partial.
- **Examples**:
  - ex-000851: `Item 5.` -> `Item five.`
  - ex-003170: `I have 3 cats and 12 dogs.` -> `I have three cats and twelve dogs.`
  - ex-000937: `The total showed 1,234,56 on screen.` ->
    `The total showed one comma two three four comma five six on screen.`
- **Known exceptions** (18 rows labeled against the rule):
  - ex-000289: 3's read three's not threes; 2134's read as year though above 2099
  - ex-000806: fraction zero spoken "oh" here but "zero" in ex-000807
  - ex-000807: fraction zero spoken "zero" here but "oh" in ex-000806

### I-38 Math, exponents and operators

- **Statement**: Operators between operands are spoken as words: plus, minus, times, equals, divided by, over, squared,
  to the power of.
- **Trigger**: `5 - 3 = 2`, `a=b`, `3 * -2`, `2 ** 10`, `x^2`, `10^8`, `3e-4`, `O(n^2)`, `<`, `>`, `+-`, `×`.
- **Cues**: Spaces around `-`; operands on both sides; a calculation verb (`Evaluate 9-5`, `what is 9-4`) makes a
  glued dash "minus".
- **Output**: Operator words (L-07); `±` "plus or minus"; `10^8` "ten to the eighth"; `x^2` "x squared".
- **Precedence**: Loses to I-31 for `n-n` after a plural noun, to I-39 for `x` and to I-06 for a spaced dash between
  two numbers in a title line; beats I-15 outside code.
- **Coverage**: 197 rows (2.0%); flagged: 4 conflict, 8 misfit, 14 partial.
- **Examples**:
  - ex-006598: `Pair A+B with C+D.` -> `Pair A plus B with C plus D.`
  - ex-005993: `The total was 12 + 3 = 15.` -> `The total was twelve plus three equals fifteen.`
  - ex-009339: `The epsilon is 1e-9 in the test.` -> `The epsilon is one E minus nine in the test.`
- **Known exceptions** (6 rows labeled against the rule):
  - ex-003880: superscript exponent read to the thirtieth power; I-38 gives ten to the eighth
  - ex-004042: superscript exponent read to the third power; I-38 gives ten to the eighth
  - ex-005264: label adds "power"; I-38 says "ten to the eighth"

### I-39 Times sign `x`

- **Statement**: `x` or `×` after a number is "times" for a multiple and "by" between measures.
- **Trigger**: `10x`, `2x speed`, `5 cats x 3`, `3 x 4 = 12`, `1920x1080`, `3ft × 4ft`, `2x4`.
- **Cues**: A counted noun or a bare number before `x`, or `x` before `=`, means "times"; a unit, size noun or
  dimension means "by"; a fixed idiom (`24x7`) drops the connector.
- **Output**: "times" or "by".
- **Precedence**: Beats I-38 for `x`; loses to I-32 for idioms.
- **Coverage**: 100 rows (1.0%); flagged: 1 conflict, 3 misfit, 3 partial.
- **Examples**:
  - ex-006727: `Repeat it 3x.` -> `Repeat it three times.`
  - ex-008900: `The room is a 10x10 box with no windows.` -> `The room is a ten by ten box with no windows.`
  - ex-001155: `The room is 5 m x 5 m.` -> `The room is five meters by five meters.`
- **Known exceptions** (4 rows labeled against the rule):
  - ex-005453: bare number before × read "by" per Q24; I-39 cue says "times"
  - ex-006118: 10x engineer read "ten x"; I-39 says "ten times"; idiom list needed
  - ex-006721: "by" before unit "inches" beats times for bare numbers; I-39 does not rank cues

### I-40 Regnal numeral

- **Statement**: A Roman numeral after a ruler's, pope's or person's name is an ordinal with "the".
- **Trigger**: `Henry VIII`, `Pope John Paul II`, `Elizabeth II`, `Henry Ford II`.
- **Cues**: A name or title (L-16) before it, including a person's name (`Louis Armstrong II`); the numeral is an
  initial before a capitalized word (`Henry V. Smith`) and regnal at a clause end (`wrote Henry V.`).
- **Output**: "Henry the eighth"; ordinal by I-54.
- **Precedence**: Beats I-36 and I-42; loses to I-06 for letters that are an initial or a name (`Pius X Society`).
- **Coverage**: 137 rows (1.4%); flagged: 3 conflict, 3 misfit, 1 partial.
- **Examples**:
  - ex-002083: `Henry VIII's` -> `Henry the eighth's`
  - ex-001983: `Pope John Paul II and Pope John XXIII` -> `Pope John Paul the second and Pope John the twenty third`
  - ex-007878: `The kings Henry I, Henry II and Henry III ruled.` ->
    `The kings Henry the first, Henry the second and Henry the third ruled.`
- **Known exceptions** (3 rows labeled against the rule):
  - ex-001988: "Henry I went" regnal but "Mary I think" pronoun; same position
  - ex-001989: precedence: Victoria II read cardinal; I-36 loses to I-40 after ruler name
  - ex-001994: precedence: King Kong I read cardinal; I-36 loses to I-40 after a title

## 5. Words

### I-41 Titles and abbreviations

- **Statement**: A listed abbreviation is expanded to its word, the form depending on position (L-04).
- **Trigger**: `Dr.`, `Mr`, `Ms.`, `Prof.`, `Jr.`, `St.`, `Ave.`, `vs.`, `etc.`, `e.g.`, `Co.`, `Inc.`, `sq. ft.`,
  `Sec.`, `No.`, weekdays, months, chat abbreviations (`btw`, `imo`).
- **Cues**: I-11; chat abbreviations are per entry (L-03): some expand (`imo`, `idk`, `afaik`, `fwiw`, `w/o`), some are
  spelled (`lol`, `tbh`, `asap`, `omg`), and every entry is spelled when written in all capitals; text-speak
  (`gr8`, `4u`, `B4`) expands; Latin abbreviations (`e.g.`, `i.e.`, `etc.`, `&c.`) expand although dotted.
- **Output**: `Doctor`, `Mister`, `Miz`, `Professor`, `Junior`, `versus`, `et cetera`, `Incorporated`; the
  abbreviation period is absorbed, a sentence period is kept.
- **Precedence**: Loses to I-42 for all-capital and dotted initialisms that are not Latin abbreviations; beats I-21
  (`gr8`), I-43 (`w/o`) and I-45 (`&c.`); loses to I-34 before chapter:verse.
- **Coverage**: 1089 rows (11.1%); flagged: 27 conflict, 19 misfit, 14 partial.
- **Examples**:
  - ex-003073: `Mr Smith` -> `Mister Smith`
  - ex-002205: `Afaik it is done, afaict too, iirc.` ->
    `As far as I know it is done, as far as I can tell too, if I recall correctly.`
- **Known exceptions** (17 rows labeled against the rule):
  - ex-000219: lowercase chat forms fwiw, imo, afaik spelled in a bare list; I-41 says they expand
  - ex-000220: capitalized chat forms spelled; I-41 says fwiw, imo, afaik expand in any case
  - ex-000656: "Dec. 25 people" read as sentence end here; ex-001459 reads it as a date

### I-42 Acronym or initialism

- **Statement**: A curated list says some all-capital words as words and others as letters; an unknown pronounceable
  one is a word and an unpronounceable one is spelled (Q3, Q6).
- **Trigger**: 2 or more capitals, dotted initials (`U.S.A.`, `Ph.D.`), mixed case such as `PhD`, `iOS`.
- **Output**: A word (`NASA`, `PIN`, `JSON` "jay-son") or spelled letters (`FBI` "F B I"); `WWI`, `WWII`, `WW1`,
  `WW2` expand.
- **Precedence**: Beats I-41 for dotted forms except the Latin abbreviations; beats I-14 for a listed label inside a
  host name; loses to I-43 for compounds, I-13 for ambiguous tokens and I-49 for a word in a shouted run.
- **Coverage**: 1360 rows (13.9%); flagged: 14 conflict, 83 misfit, 37 partial.
- **Examples**:
  - ex-007510: `She sells a SaaS product.` -> `She sells a sass product.`
  - ex-000174: `Tune to AM, FM, CD and so on.` -> `Tune to A M, F M, C D and so on.`
- **Known exceptions** (13 rows labeled against the rule):
  - ex-001965: AR-XL spelled while AR-LVII and a longer numeral read; XL exempt only after Size
  - ex-002196: WWIII "W W three" vs ex-002589 "W W I I I"; WW3 spelled vs ex-002592 expanded
  - ex-002579: precedence: all-capital QTY expands; I-41 says all-capital loses to I-42

### I-43 Letter compound and slash

- **Statement**: `/` between words is "or"; between curated letter compounds it is dropped; other pairs say "slash"
  (Q16).
- **Trigger**: `he/she`, `TCP/IP`, `A/B`, `I/O`, `N/A`, `US/UK`, `and/or`, `Q&A`, `TL;DR`, `24/7`.
- **Output**: "he or she", "T C P I P", "not applicable", "U S slash U K"; `and/or` "and or".
- **Precedence**: Beats I-15 outside code; loses to I-30 and I-32.
- **Coverage**: 110 rows (1.1%); flagged: 1 conflict, 8 misfit, 8 partial.
- **Examples**:
  - ex-006435: `Salary: N/A` -> `Salary: not applicable`
  - ex-005409: `TL;DR: the flaky test is fixed.` -> `T L D R: the flaky test is fixed.`
  - ex-000152: `He pointed at he/sh3 again.` -> `He pointed at he slash sh three again.`
- **Known exceptions** (7 rows labeled against the rule):
  - ex-002225: I-41>I-43: w/o is a listed abbreviation; misfit: curly apostrophe straightened, I-06 keeps it
  - ex-003458: a pair of proper names said slash; I-43 says or for plain words
  - ex-003463: a pair of proper names said slash; I-43 says or for plain words

### I-44 Places and addresses

- **Statement**: In an address a state or territory code after a city expands, compass letters and street types
  expand, and ZIP codes are digit by digit (Q22).
- **Trigger**: `Portland, OR`, `Virginia City, M.T.`, `Main St NW`, `Washington, DC 20460`, `Apt. 4B`, `Hwy 1 N`,
  `E. S. E.` bearings.
- **Output**: State names (L-08), compass words, `D C` spelled; ZIP by I-51 ("zero" for a leading zero).
- **Precedence**: Beats I-42 and I-41 inside an address and after `City,`; loses to I-13 for ambiguous tokens without a
  city cue (`Show your ID`, `AL East`, `tea OR coffee`) and to I-19.
- **Coverage**: 249 rows (2.5%); flagged: 15 conflict, 11 misfit, 3 partial.
- **Examples**:
  - ex-007301: `Omaha, NE has a big zoo.` -> `Omaha, Nebraska has a big zoo.`
  - ex-007244: `The ZIP code 02134 starts with a zero.` -> `The ZIP code zero two one three four starts with a zero.`
  - ex-007023: `Apt. 4B is on the left.` -> `Apartment four B is on the left.`
- **Known exceptions** (3 rows labeled against the rule):
  - ex-003719: trailing zone-list hyphen kept; 3659-3661 turn zone hyphens into commas
  - ex-007245: ZIP+4 reads "zero" where plain ZIP reads "oh" (007173, 007243)
  - ex-007268: precedence: I-44>I-13: OH before "Valley" is Ohio; I-13 says initialism after "the"

### I-45 Symbol table

- **Statement**: A lone symbol is spoken by a table that depends on its neighbors (Q9).
- **Trigger**: `&`, `@`, `~`, `≈`, `±`, `!=`, `&&`, `||`, `%d`, `+`, `=`, `/`, `\`, `->`, `C#`, `Ctrl+C`, `<3`.
- **Output**: L-07 entries: `&` "and", `~10` "about" or "approximately", `!=` "is not equal to", `≈`
  "approximately", `C#` "C sharp", `#include` "hash include", `Ctrl+C` "Control C"; a symbol named as a character
  (`the & key`) is spoken by name.
- **Precedence**: Loses to every idea that owns the symbol; beats I-03 when the mark is being defined.
- **Coverage**: 456 rows (4.6%); flagged: 11 conflict, 21 misfit, 25 partial.
- **Examples**:
  - ex-000145: `(+) and a +b` -> `plus and a plus b`
  - ex-006756: `A circle has area πr².` -> `A circle has area pi r squared.`
  - ex-009774: `Chanel N°5 is a classic perfume.` -> `Chanel Number five is a classic perfume.`
- **Known exceptions** (6 rows labeled against the rule):
  - ex-000139: apostrophe between folded lone letters spoken "apostrophe"; I-45 has no apostrophe entry
  - ex-003705: precedence: lone - read minus; I-45 loses to I-05 bullet at line start
  - ex-006641: "<3" left as written; I-45 lists it with no output; Q33 silent

### I-46 `#` sign

- **Statement**: `#` before a number is "number", before a word "hashtag", after a number or alone "pound"; in a URL or
  hex color it is "hash" (Q30).
- **Trigger**: `#5`, `#sunset`, `20#`, `press #`, `#fff`, `# 5`.
- **Output**: As stated; `Item #: 5` "Item number: five"; `C#` "C sharp" and `#include` "hash include" are the
  exceptions.
- **Precedence**: Beats I-45 and I-02 (a spaced `#` is not a heading) and a `#` before a dashed or dotted digit
  group makes an identifier (beats I-19, I-22, I-31); loses to I-14 and to the `C#` entry.
- **Coverage**: 96 rows (1.0%); flagged: 3 conflict, 4 misfit, 5 partial.
- **Examples**:
  - ex-006528: `So #blessed!` -> `So hashtag blessed!`
  - ex-009248: `We are #1 in the league.` -> `We are number one in the league.`
  - ex-009259: `Use #fff for white and #000 for black.` -> `Use hash F F F for white and hash zero zero zero for black.`
- **Known exceptions** (3 rows labeled against the rule):
  - ex-001577: I-46>I-31: hash blocks the year range; misfit: 1995 digit by digit, 1990 as pair
  - ex-001809: spaced "# Title" after Item read "number", not "hashtag"
  - ex-002224: #2024-goals read "hashtag", not "number"; I-46 says number before digits

### I-47 Plural of letters and numbers

- **Statement**: A plural or possessive of an initialism is its letters plus `'s` (the majority; some labels use a
  plain `s`); a plural of a number is the plural of its reading, a decade being the plural of a year.
- **Trigger**: `CSPs`, `PhDs`, `CEOs`, `FBI's`, `5s`, `3's`, `90s`, `'90s`, `1990s`, `00s`, `1995s`.
- **Output**: "C S P's", "P H D's", "F B I's"; "fives", "threes", "nineties", "nineteen nineties", "two thousands".
- **Precedence**: Applies inside I-42 and I-25; word acronyms keep the plain suffix (`NASAs`); I-13 and I-28 win for
  a unit `s` (`-90s` seconds) and I-26 for `30s.` shillings.
- **Coverage**: 244 rows (2.5%); flagged: 2 conflict, 18 misfit, 3 partial.
- **Examples**:
  - ex-000982: `We loved the '90s.` -> `We loved the nineties.`
  - ex-002143: `The SCPs' files.` -> `The S C P's files.`
  - ex-005663: `She grew up in the '90s in a small town.` -> `She grew up in the nineties in a small town.`
- **Known exceptions** (17 rows labeled against the rule):
  - ex-002209: a chat plural read "T B Hs" with no apostrophe; I-47 majority gives 's
  - ex-002726: plural spelled "J s" with a space; I-47 gives 's
  - ex-003377: plural initialism plain s, no apostrophe; I-47 majority is 's

### I-48 Hyphen speaking

- **Statement**: A hyphen is spoken "dash" inside a URL, path, code or identifier and between digit groups, and is
  silent between a word and a letter-read token or digit code.
- **Trigger**: `-` in `pre-SCP`, `CPU-bound`, `ex-FBI`, `B-52`, `SHA-256`, `12-year-old`, `pre-`, `my-site.dev`.
- **Cues**: Inside I-14, I-15 or between two digit groups: "dash"; a prefix, a compound or letter-digit: silent;
  a dangling hyphen (`pre- and post-`) is silent; a number-unit compound (`12-year-old`) keeps its written hyphens
  (spoken the same either way); the labels are split on a release suffix (`-rc1` silent, `-beta.2` "dash") and on
  license or platform names (`CC-BY`, `win-x64`).
- **Output**: "dash" or nothing; a hyphen between ordinary words is unchanged.
- **Precedence**: Applies after I-20, I-21 and I-42 decide the parts.
- **Coverage**: 348 rows (3.5%); flagged: 9 conflict, 22 misfit, 11 partial.
- **Examples**:
  - ex-002897: `The prefix pre- is short.` -> `The prefix pre is short.`
  - ex-005144: `The Kokoro v1.0 voice is licensed Apache-2.0` ->
    `The Kokoro version one point zero voice is licensed Apache two point zero`
  - ex-005087: `Encoding: UTF-8` -> `Encoding: U T F eight`
- **Known exceptions** (7 rows labeled against the rule):
  - ex-003516: hyphen kept in D N A-Inspired; I-48 says silent (STS-111 drops it)
  - ex-003517: hyphen kept in D N A-inspired; I-48 says silent (STS-111 drops it)
  - ex-003519: hyphen kept in Encapsulate-one; I-48 says silent (RL10C-3 drops it)

### I-49 Shouted text

- **Statement**: An all-capital run is normalized like ordinary text, but its ordinary words stay words and the words
  that replace numbers stay lower case.
- **Trigger**: Runs of capitals: `RUN THE CLI NOW`, `CHAPTER XIV.`, `SHIP TO: 123 MAIN ST`.
- **Cues**: A run with ordinary words (including vowel-less ones such as BY, WHY) is shouted; ambiguous listed words
  (AM, IT, US, WHO) stay words in it unless a number, `the` or a preposition precedes (`NINE A M`); unambiguous
  listed ones (FBI) are still spelled.
- **Output**: Numbers and abbreviations expand (`NOVEMBER twenty twenty six`, `WORLD WAR two`).
- **Precedence**: Applies inside I-42 and I-13; I-13 wins when its cue is present.
- **Coverage**: 109 rows (1.1%); flagged: 4 conflict, 9 misfit, 3 partial.
- **Examples**:
  - ex-000079: `THE FBI IS HERE.` -> `THE F B I IS HERE.`
  - ex-004433: `CHAPTER I.` -> `CHAPTER one.`
  - ex-003618: `KEY MESSAGE 1... Gusty winds & mountain snow showers continue today,` ->
    `KEY MESSAGE one... Gusty winds and mountain snow showers continue today,`
- **Known exceptions** (6 rows labeled against the rule):
  - ex-002193: prefix hyphen kept in PRE-S C P; ex-002187 drops it
  - ex-003685: 0600Z read digit by digit; 2100 UTC gets twenty one hundred
  - ex-004209: BILLING CODE 4120 read in pairs though 5 syllables exceed 4 digits

## 6. Verbalizers

### I-50 Cardinal

- **Statement**: A whole number is its cardinal words in American style, with no "and".
- **Output**: `1234` "one thousand two hundred thirty four"; `0` "zero"; `1500` "fifteen hundred" for a round hundred.
- **Coverage**: 5051 rows (51.5%); flagged: 135 conflict, 186 misfit, 99 partial.
- **Examples**:
  - ex-004688: `And he ranked A 1, too.` -> `And he ranked A one, too.`
  - ex-009787: `She is 5'9" tall.` -> `She is five foot nine tall.`
  - ex-007585: `She wore 3-D glasses.` -> `She wore three D glasses.`
- **Known exceptions** (1 rows labeled against the rule):
  - ex-002873: hyphens of 12-year-old dropped; ex-003066 keeps them

### I-51 Digit by digit

- **Statement**: Digits are spoken one at a time; a single zero among other digits is "oh" (also at the start of a
  phone group), a zero that starts the whole number or version component, a repeated zero and a zero standing alone
  are "zero" (Q8b).
- **Trigger**: Identifiers of 5 or more digits, phone and ZIP groups, IP octets, leading-zero numbers.
- **Output**: `90210` "nine oh two one oh"; `3007` "three zero zero seven"; `04` "zero four"; `0199` in a phone
  number "oh one nine nine"; ZIP+4 and UUID groups are the exceptions (open question).
- **Coverage**: 642 rows (6.5%); flagged: 19 conflict, 58 misfit, 25 partial.
- **Examples**:
  - ex-001823: `Read 033-Safe now` -> `Read zero three three-Safe now`
  - ex-008940: `Call 1 (800) 555-1234 for a free quote.` ->
    `Call one eight hundred, five five five, one two three four, for a free quote.`
  - ex-008987: `Connect to 10.0.0.1 to configure it.` -> `Connect to ten dot zero dot zero dot one to configure it.`
- **Known exceptions** (14 rows labeled against the rule):
  - ex-004068: inner single zero in 1305 said zero; I-51 says oh (5905 oh)
  - ex-004192: inner single zero in 07142026 said zero; I-51 says oh
  - ex-004195: inner single zero in 3501 said zero; I-51 says oh (4300 oh)

### I-52 Grouped reading

- **Statement**: A digit string is spoken in groups of two: a 3-digit string is a digit plus a pair, a 4-digit string
  is two pairs when neither pair starts with 0 and the pairs say no more syllables than the digits; round hundreds are
  "X hundred" (Q5, Q8, Q26).
- **Output**: `128` "one twenty eight"; `1234` "twelve thirty four"; `3007` digits; `2048` digits; `1500` "fifteen
  hundred"; `1000` "one thousand", `3000` "three thousand".
- **Coverage**: 455 rows (4.6%); flagged: 11 conflict, 31 misfit, 12 partial.
- **Examples**:
  - ex-001729: `The 747's wings are long.` -> `The seven forty seven's wings are long.`
  - ex-007194: `They rent 2010 Maple Ave. from a friend.` -> `They rent twenty ten Maple Avenue from a friend.`
  - ex-001691: `Code 07.12.2026.5 is reserved.` ->
    `Code zero seven point twelve point twenty twenty six point five is reserved.`
- **Known exceptions** (5 rows labeled against the rule):
  - ex-001497: 2024 read as pairs (5 syllables); I-52 syllable rule gives digits
  - ex-001518: 2024 read as pairs (5 syllables); I-52 syllable rule gives digits
  - ex-003435: NGC 1317 read in pairs though 5 syllables exceed 4 digits; I-52 says digits

### I-53 Year reading

- **Statement**: A year is two pairs; 2000 to 2009 are "two thousand ..."; round centuries are "X hundred" (Q11).
- **Output**: `1905` "nineteen oh five"; `2010` "twenty ten"; `2005` "two thousand five"; `1900` "nineteen hundred".
- **Coverage**: 1062 rows (10.8%); flagged: 10 conflict, 35 misfit, 25 partial.
- **Examples**:
  - ex-005884: `In 1999.` -> `In nineteen ninety nine.`
  - ex-002308: `It was built in 1999.` -> `It was built in nineteen ninety nine.`
  - ex-004726: `New Orleans Times-Democrat, 26 Aug, 1882.` ->
    `New Orleans Times-Democrat, the twenty sixth of August, eighteen eighty two.`
- **Known exceptions**: none flagged.

### I-54 Ordinal words

- **Statement**: An ordinal is the cardinal with its last word turned into an ordinal word.
- **Output**: `first`, `second`, `twenty third`, `one hundredth`, `zeroth`.
- **Coverage**: 1042 rows (10.6%); flagged: 23 conflict, 35 misfit, 14 partial.
- **Examples**:
  - ex-000639: `5 Mar.` -> `the fifth of March.`
  - ex-006059: `The card read “1st” in gold letters.` -> `The card read “first” in gold letters.`
  - ex-005045: `Francis Drake on the north, or between the 22d and 38th degrees of north latitude.` ->
    `Francis Drake on the north, or between the twenty second and thirty eighth degrees of north latitude.`
- **Known exceptions**: none flagged.

### I-55 Decimal

- **Statement**: A decimal reads the integer part, "point", then each fraction digit; a missing integer part is "zero"
  (Q19).
- **Output**: `3.14` "three point one four"; `.5` "zero point five"; `.300` "point three hundred"; `3,14` "three
  comma one four".
- **Coverage**: 499 rows (5.1%); flagged: 7 conflict, 27 misfit, 16 partial.
- **Examples**:
  - ex-003700: `AVERAGE SKY COVER 0.8` -> `AVERAGE SKY COVER zero point eight`
  - ex-002450: `It is 3.5 miles long.` -> `It is three point five miles long.`
  - ex-006617: `The error was 3.2 ± 0.4 (±12%).` ->
    `The error was three point two plus or minus zero point four (plus or minus twelve percent).`
- **Known exceptions** (11 rows labeled against the rule):
  - ex-000318: ".5" read "point five"; I-55 says a missing integer part is "zero"
  - ex-000324: "-.5" read "minus point five"; I-55 says a missing integer part is "zero"
  - ex-000923: ".5" read "point five"; I-55 says a missing integer part is "zero"

### I-56 Letter spelling

- **Statement**: A letter is spoken by its name with spaces between letters (Q3, Q6).
- **Output**: `FBI` "F B I".
- **Coverage**: 2191 rows (22.3%); flagged: 42 conflict, 140 misfit, 63 partial.
- **Examples**:
  - ex-007911: `Chapter VX is a misprint.` -> `Chapter V X is a misprint.`
  - ex-000112: `J. Smith and A. B. Jones left.` -> `J Smith and A B Jones left.`
  - ex-005082: `The code is licensed under the MIT License; see LICENSE.` ->
    `The code is licensed under the M I T License; see LICENSE.`
- **Known exceptions**: none flagged.

### I-57 Spoken separators

- **Statement**: Punctuation inside a technical token has a spoken name (L-11).
- **Output**: dot, slash, colon, dash, underscore, at, tilde, star, backslash.
- **Coverage**: 560 rows (5.7%); flagged: 16 conflict, 20 misfit, 27 partial.
- **Examples**:
  - ex-001485: `Pick option a–b from the list.` -> `Pick option a dash b from the list.`
  - ex-009273: `Add ${HOME}/bin to the path.` -> `Add dollar open brace HOME close brace slash bin to the path.`
  - ex-005070: `Requires .NET 8 or later.` -> `Requires dot net eight or later.`
- **Known exceptions**: none flagged.

### I-58 Case of spoken words

- **Statement**: A spoken number or expansion is lower case, except at the start of a sentence or list item and in a
  few proper names (`World War Two`); inside a shouted run it stays lower case.
- **Output**: "Five. Preheat ..."; "WORLD WAR two"; "NOVEMBER twenty twenty six".
- **Coverage**: 128 rows (1.3%); flagged: 5 conflict, 12 misfit, 1 partial.
- **Examples**:
  - ex-002194: `He fought in WWII.` -> `He fought in World War Two.`
  - ex-004470: `“4th. Hudson came. Same old platform.` -> `“Fourth. Hudson came. Same old platform.`
  - ex-004140: `CONSUMER PRICE INDEX - NOVEMBER 2026` -> `CONSUMER PRICE INDEX - NOVEMBER twenty twenty six`
- **Known exceptions** (2 rows labeled against the rule):
  - ex-004514: Roman list label "three." lower case before a mixed-case title; I-58 capitalizes
  - ex-009690: heading number 1.1 starts lowercase; I-58 capitalizes at text start (cf. ex-009691)

## Coverage

Every one of the 9,812 rows of `examples.tsv` carries an `ideas` value. The review left each row in exactly one of
these states (a row with several flags counts once, in the first state of this order: gap, partial, misfit,
conflict, clean).

| State | Rows | Share | Meaning |
| ----- | ---: | ----: | ------- |
| Clean | 9,052 | 92.3% | The ideas produce the `ideal`; includes 426 `none` rows. |
| Conflict | 225 | 2.3% | Two ideas claim the same text; the label shows the winner. |
| Misfit | 342 | 3.5% | The label deviates from the rule or from the pattern's majority. |
| Partial | 187 | 1.9% | A small part needs a rule or list entry that does not exist yet. |
| Gap | 6 | 0.1% | No idea explains the change (see [Gaps](#gaps)). |

So 9,277 rows (94.6%) are explained outright, 9,619 (98.0%) when the label deviations are counted as explained, and
only 6 rows have no explanation. In the second pass 652 rows were flagged as conflicts before the cues and precedence
lines of the catalog were corrected; 225 stay flagged because the deciding cue is a judgment, not a stated rule (see
[Conflicts](#conflicts)).

The ten ideas with the most rows are the verbalizers and the broad classifiers: I-50 cardinal (5,051), I-56 letter
spelling (2,191), I-42 acronym or initialism (1,360), I-37 plain numbers (1,243), I-41 titles and abbreviations
(1,089), I-53 year reading (1,062), I-54 ordinal words (1,042), I-28 measure (1,006), I-22 date (694) and I-21
letter-digit identifier (659). The 58 ideas are spread over the pipeline as 6 (prepare), 7 (cues), 8 (technical
tokens), 19 (structured values), 9 (words) and 9 (verbalizers).

## Data lists

The ideas keep special cases in data. Each list is named, says where it is consulted and what happens to an entry that
is not on it. Entries are samples, not the full list; `->` separates the written form from the spoken form.

- **L-01 Acronyms said as words**: Tokens that must not be spelled (I-42, I-49, I-21).
  - Entries: NASA, NATO, LASER, COVID, ASCII, RAM, ZIP; respelled JSON -> jay-son, JPEG -> jay-peg, SaaS
    -> sass, PIN -> pin.
  - Not on the list: Unknown pronounceable capitals stay a word (Q3).
- **L-02 Initialisms said as letters**: The closed set spelled letter by letter (I-42, I-47, I-49).
  - Entries: FBI, CIA, NYC, CEO, URL, API, SQL, ID, PhD -> P H D, DC -> D C, XL -> X L.
  - Not on the list: Unknown unpronounceable capitals are spelled.
- **L-03 Letter compounds and chat**: Slash, ampersand, semicolon compounds and chat forms (I-41, I-43).
  - Entries: TCP/IP -> T C P I P, A/B -> A B, Q&A -> Q and A, N/A -> not applicable, w/o -> without, TL;DR -> T L D R;
    imo, fwiw, afaik expand; lol, omg, asap spelled; gr8, 4u expand.
  - Not on the list: Unlisted `X/Y` of letters says "slash", of words "or".
- **L-04 Abbreviations**: Expansion plus the position rule (I-11, I-41).
  - Entries: Mr -> Mister, Ms -> Miz, Dr, Prof, Jr, Sr, St, Co, Inc, vs -> versus, e.g. -> for example, i.e. -> that is,
    etc., No. -> number, Mon..Sun, Jan..Dec.
  - Not on the list: Left as written; the abbreviation period is absorbed mid-sentence.
- **L-05 Units**: Unit symbol -> singular and plural name (I-09, I-28, I-13).
  - Entries: kg, km, m, ft, in, lb, oz, mph, km/h, m/s, m2 -> square meters, degC -> degrees Celsius, KB, GiB, psi, kt;
    ambiguous m, M, K, s, g, in with their cues.
  - Not on the list: A unit not on the list is left as written.
- **L-06 Currency**: Signs, codes, names, minor units, old British money (I-26).
  - Entries: dollar, euro, pound -> pence, yen (no cents), USD, JPY, Rs -> rupees, s. -> shillings, d. -> pence, 4d. ->
    fourpence.
  - Not on the list: An unknown code is spelled.
- **L-07 Symbol table**: One spoken form per symbol with the context that selects it (I-45, I-38, I-46).
  - Entries: & -> and, @ -> at, + -> plus, = -> equals, ~ -> about, approximately -> approximately, ± -> plus or minus,
    § -> section, © -> copyright, C# -> C sharp, ^C -> control C, => -> implies.
  - Not on the list: Decorative symbols are silent, others are named.
- **L-08 Places**: State and territory codes, compass letters, street types (I-44, I-11).
  - Entries: MD -> Maryland, OR -> Oregon, M.T. -> Montana Territory, NW -> Northwest, Ave, Blvd, Apt, Ste -> Suite.
  - Not on the list: Two letters with no city cue follow L-02.
- **L-09 Extensions and code words**: Which extensions are spelled and which are words (I-14, I-15).
  - Entries: .pdf -> P D F, .js -> J S, .cs -> C S, .md -> M D; .com, .org dot words; .json -> jay-son;
    src -> source, Ctrl -> Control.
  - Not on the list: An unknown extension of up to four unpronounceable letters is spelled.
- **L-10 Cue words**: The context words that select a reading (I-07, I-08, I-10, I-12, I-36).
  - Entries: Year: in, since, until, by, circa; value: over, nearly, only, people, rooms; identifier: Flight, Room,
    Form, Model, Route, #, No.; range: pages, ages; score: won, lost; version: version, release, build, tag; phone:
    Call, Dial, Fax; head words: Chapter, Class, Type, Level, Super Bowl, World War.
  - Not on the list: No cue: the default reading of the idea.
- **L-11 Spoken separators**: Names of punctuation inside tokens (I-57, I-14, I-15).
  - Entries: dot, slash, backslash, dash, underscore, colon, at, tilde, question mark, equals, ampersand, hash, star,
    pipe, open and close bracket.
  - Not on the list: A hyphen between ordinary words is silent.
- **L-12 Zones and meridiems**: Zone codes, Z, A M and P M (I-23).
  - Entries: EST, UTC, JST spelled; Z -> Zulu; a.m. -> A M; noon, midnight.
  - Not on the list: Three or four capitals after a clock time are spelled.
- **L-13 Months and weekdays**: Full names and the date-position test (I-22).
  - Entries: Jan..Dec with or without a period, Mon..Sun, Sept, Tues.
  - Not on the list: Not in date position: left as written.
- **L-14 Fraction names**: Denominator -> plural and singular name (I-30).
  - Entries: half, third, quarter, fifth ... sixteenth, thirty second, sixty fourth; 100 and above "over".
  - Not on the list: Larger denominators: "N over M".
- **L-15 Ambiguous and vowel-less words**: Capital words that stay words in shouted text or need a cue (I-13, I-49).
  - Entries: US, IT, AM, OR, WHO, OK, ID, POW; BY, WHY, MY, SKY, GYM, HYMN.
  - Not on the list: Isolated unknown capitals follow L-02.
- **L-16 Regnal names and Roman head words**: Names whose numeral is an ordinal and designators whose numeral is a
  cardinal (I-36, I-40).
  - Entries: Henry, Elizabeth, Louis, Pope John Paul, Pius; Rocky, Apollo, Final Fantasy, Super Bowl; stay letters:
    Malcolm X, Plan B, Vitamin D.
  - Not on the list: No head word: letters.
- **L-17 Fixed idioms, events and service codes**: Readings that rules cannot derive (I-07, I-19, I-32).
  - Entries: 24/7, 9/11 -> nine eleven, 50/50, 911 -> nine one one, 1-800 -> one eight hundred,
    401k -> four oh one K, Catch-22, Y2K.
  - Not on the list: Normal number rules.
- **L-18 Letter-digit names and tags**: Letters glued to numbers that are name, tag or unit (I-21, I-29, I-17).
  - Entries: 3D, 5G, H2O, B12, A4, MP3, IPv6, SHA-256; pre-release alpha, beta, rc -> R C.
  - Not on the list: Letters spelled, digits by the identifier rules.
- **L-19 Mixed-case names**: Internal capitals decide the spelled part (I-42).
  - Entries: iOS -> i O S, macOS -> mac O S, OpenAI -> Open A I, ChatGPT -> Chat G P T, iPhone, eBay, GitHub (kept).
  - Not on the list: A capital run inside a camel word is spelled.

## Gaps

Six rows have no explaining idea (`gap`): `ex-002103` (`the XIV` as an ordinal), `ex-009177` (a space missing after a
period), `ex-009369` (a spaced `--` read as commas) and the three emoticons `ex-009439`, `ex-009441`, `ex-009442`.
A further 187 rows are `partial`: the idea fits, but a rule or list entry is missing. They fall into ten groups
(counts are rows):

- Code and markup punctuation not in the tables: brackets, quotes, braces, empty `()`, `<T>`, `=>`, root and factorial
  signs, superscripts, `^C`, `#!`, percent escapes, mentioned tags: 55 rows (e.g. ex-009009, ex-009322, ex-009348,
  ex-006610, ex-006777, ex-009194); suggested home: L-07 and L-11 entries.
- Number literal forms: `3e-4`, `0b11`, `0o7`, `1_000`, space groups, European dot thousands, 3-digit hex colors: 20
  rows (e.g. ex-006092, ex-009334, ex-009336, ex-004034, ex-005914); suggested home: I-37, I-38, I-16.
- Roman numerals outside a head word: years, a noun ordinal (`XIV Games`), outline paths, `Ia`, `WWIII`: 16
  rows (e.g. ex-007879, ex-007900, ex-007896, ex-003436); suggested home: I-36 value rule.
- Prices and ledgers: dot leaders, bare prices, ditto marks, `$58/hour`, old pence, `Rs`: 18 rows (e.g. ex-005013,
  ex-004979, ex-004431, ex-009499, ex-009758); suggested home: I-26 and L-06.
- Time and zone forms: `19Z`, `0000 UTC`, ISO `T`, fractional seconds, zone lists, `Duration:` stamps: 20 rows (e.g.
  ex-003633, ex-003900, ex-008117, ex-008389, ex-003660); suggested home: I-23, I-24, L-12.
- Hyphen and dash forms: doubled, dangling, `R-E-S-P-E-C-T`, `sixty-six`, `5-`: 10 rows (e.g. ex-002861, ex-007653,
  ex-007870, ex-001486); suggested home: I-48.
- Lowercase abbreviations and short names: `cfs`, `ppm`, `rpm`, single middle initial, `Rev.`, `Nos.`, `dotnet`,
  `kubectl`: 28 rows (e.g. ex-004009, ex-003482, ex-009700, ex-009356); suggested home: L-02, L-04, L-09.
- Citation keys and reference marks: `[FIPS140]` read without brackets, `(c)`: 9 rows (e.g. ex-003938, ex-003952,
  ex-005141); suggested home: I-03.
- Identifier shapes: vanity phone numbers, `0800`, `802.11ac`, `9001:2015`, CVE year groups, `747`: 11 rows (e.g.
  ex-008947, ex-008946, ex-007974, ex-008001, ex-008078); suggested home: I-19, I-21, L-17.
- Emoticons, sentence-boundary repair, placeholders and usage lines: 10 rows (e.g. ex-009439, ex-009177, ex-005250,
  ex-005263); suggested home: I-03, new idea.

## Conflicts

A conflict is a row in which two ideas could claim the same text and the label shows which one wins. The precedence
lines of the ideas were verified against these rows and corrected where the labels contradicted them: I-17 loses to
I-22 only without a version cue, I-21 beats I-36 for a numeral after a letter-digit id, I-13 (short ambiguous token)
decides before I-28 and I-29, I-23 loses to I-32 for a ratio and to I-24 for a duration, I-49 loses to I-13 when a
number or `the` precedes, I-46 beats I-19, I-22 and I-31 when a `#` precedes the digit group. The table lists every
pair that occurs in at least four rows of the second pass (611 conflict rows in 157 pairs; the 52 pairs shown carry
438 rows). `A wins / B wins` counts the rows decided for the first and for the second idea of the pair; when both
counts are above zero the pair is **cue-decided**, not an order, and the cue column says which cue picks the winner.

- **I-13 / I-28** (35 / 0): The neighbors pick the reading of a glued `m`, `in`, `L`: a currency sign or counted noun
  means million, a time word means minutes, a dimension word means inches. See ex-000422.
- **I-07 / I-08** (12 / 8): A counted noun, unit or magnitude word after the number makes a value; a noun that starts a
  new clause (`In 1999 people`) keeps the year. See ex-001051, ex-001013.
- **I-13 / I-29** (17 / 0): Same cue table: before a noun `10m` is meters, after a currency sign or before a counted
  noun it is million. See ex-000517.
- **I-42 / I-44** (11 / 6): After `City,` or a street type a two-letter code or compass letter expands; without that cue
  it is letters (`Show your ID`, `AL East`). See ex-007275, ex-004783.
- **I-22 / I-37** (1 / 15): A counted noun, a lowercase `may` or a sentence end after the month keeps a cardinal; an
  abbreviated month (`Dec. 25`) stays a date. See ex-001459, ex-000632.
- **I-20 / I-31** (14 / 1): A singular noun, `#` or an unreadable pair (`12-3456`) makes an identifier; a plural noun
  makes a range. See ex-000742, ex-001515.
- **I-17 / I-18** (13 / 2): A version word (`Version`, `Build`, `v`) makes a version; four 0-255 groups with no cue are
  an address. See ex-000760, ex-000754.
- **I-22 / I-30** (9 / 6): A date cue (`on`, `due`, `starts`) makes a slash pair a date; `of the`, an adjective or a
  unit makes a fraction. See ex-006268, ex-001399.
- **I-30 / I-32** (3 / 11): A rating, ratio, odds or counted success noun gives "out of" or "to"; `of the` after the
  pair keeps the fraction. See ex-000782, ex-001713.
- **I-14 / I-42** (0 / 14): A label on the letters list is spelled even inside a host name (`time.nist.gov`). See
  ex-004059.
- **I-21 / I-36** (9 / 4): A Roman numeral after a letter-digit id stays letters (`SCP-045-IV`); 4 rows read "dash
  four". See ex-002839, ex-000100.
- **I-13 / I-49** (4 / 8): Inside a shouted run `AM`, `IT`, `US` stay words, unless a number, `the` or a preposition
  precedes. See ex-002697, ex-002665.
- **I-17 / I-22** (5 / 5): A version cue (`v`, `tag`) beats even a valid date; a valid day-first date beats a bare
  dotted version. See ex-000602, ex-000601.
- **I-11 / I-41** (10 / 0): `Mar.`, `Sun.`, `No.` after `the`, `not` or a pronoun stay words. See ex-002488.
- **I-21 / I-29** (8 / 1): `401k` is a name; `5K` and `128K` are thousand. See ex-001792, ex-007947.
- **I-06 / I-41** (9 / 0): `No.` before a capitalized sentence and period-less `Jan` stay words. See ex-002232.
- **I-41 / I-42** (6 / 2): Latin abbreviations (`e.g.`, `i.e.`) expand; other dotted initialisms are spelled. See
  ex-000034, ex-009171.
- **I-06 / I-40** (7 / 1): A numeral before a capitalized word or in a name (`Pius X Society`, `Malcolm X`) stays a
  letter. See ex-001991, ex-001981.
- **I-34 / I-55** (8 / 0): A dotted section number after `Sec.` or `section` is a citation, read with "point". See
  ex-004184.
- **I-23 / I-55** (8 / 0): `h.mm` before a.m./p.m. or after `at` is a time. See ex-004375.
- **I-09 / I-28** (0 / 8): A written plural (`lbs.`, `oz.`) stays plural before a mass noun. See ex-004894.
- **I-23 / I-32** (1 / 6): A ratio, scale or mix noun makes `3:2` a ratio. See ex-009723, ex-001342.
- **I-31 / I-32** (1 / 6): A score verb or record noun gives "to"/"and"; a plural noun such as `pages` gives a range.
  See ex-006393, ex-001494.
- **I-21 / I-28** (5 / 2): After an identifier head (`Runway 5L`) or a capital `-D` the letter is a label; a lowercase
  `-d` or a listed unit (`100-W`) is a unit. See ex-008542, ex-001509.
- **I-06 / I-38** (6 / 1): A spaced dash between numbers in a title or bulletin line stays; a calculation verb makes
  minus. See ex-003969, ex-003901.
- **I-22 / I-32** (3 / 4): A date verb (`starts`, `born on`) makes `10/10` a date; an odds, counter or event cue
  (`the 9/11 attacks`) makes a pair. See ex-006288, ex-006291.
- **I-21 / I-41** (2 / 5): A text-speak entry (`gr8`, `4u`) expands; after an identifier head (`Room 4U`) it is a label.
  See ex-007100, ex-007097.
- **I-13 / I-42** (6 / 0): After `the`, a preposition or a digit `US`, `IT`, `OK` are initialisms; at a sentence start
  or after a verb they are words. See ex-002650.
- **I-19 / I-20** (2 / 3): A 3-4 or 3-3-4 shape after Call, Dial or Fax is a phone number; a long group or a `Part` cue
  makes dashed groups. See ex-003177, ex-000743.
- **I-20 / I-22** (2 / 3): A valid month-first dashed date beats dashed groups; an out-of-range month or a `#` makes an
  identifier. See ex-000762, ex-001593.
- **I-23 / I-24** (0 / 5): A duration cue (`finished in`, `took`) makes `h:mm:ss` a duration. See ex-001343.
- **I-08 / I-37** (0 / 5): A sentence end between month and number cancels the year cue; the number is a count. See
  ex-001454.
- **I-31 / I-38** (2 / 3): A plural noun (`Pages 1 - 2`) makes a range; a calculation verb makes minus. See ex-001599,
  ex-006734.
- **I-41 / I-43** (5 / 0): `w/`, `w/o`, `c/o` are list entries. See ex-002225.
- **I-06 / I-42** (5 / 0): A vowel-less ordinary word (`RHYTHM`) stays a word; unpronounceable non-words are spelled.
  See ex-002694.
- **I-36 / I-42** (0 / 5): Garment size `XL` stays letters. See ex-002920.
- **I-12 / I-22** (5 / 0): A slash date is month first; an out-of-range month stays numbers with "slash" (not re-read
  day first). See ex-003048.
- **I-17 / I-55** (2 / 3): A version cue or software name before `3.12` makes a version; a unit word after makes a
  decimal. See ex-005578, ex-003962.
- **I-41 / I-45** (5 / 0): `&c.` is a listed Latin abbreviation. See ex-004858.
- **I-06 / I-13** (0 / 5): `in` after a fraction is inches (`1/2 in pipe`). See ex-006245.
- **I-03 / I-45** (1 / 4): A mark that is being named (`* = estimate`) is spoken; a glued footnote star after an amount
  is silent. See ex-006677, ex-006664.
- **I-36 / I-40** (2 / 2): A ruler or person list entry (`Louis Armstrong II`) is "the second"; works (`Rocky II`) are
  cardinal. See ex-001989, ex-000093.
- **I-03 / I-37** (0 / 4): A parenthesized number that stands as an object (`says (5)`) is spoken. See ex-000847.
- **I-28 / I-29** (2 / 2): A repeated unit word keeps meters (`10m Meters`); a bare spaced capital `M` is million. See
  ex-001239, ex-001186.
- **I-22 / I-35** (0 / 4): An ordinal that is not a day after a month (`January 45th grade`) is a plain ordinal. See
  ex-001444.
- **I-14 / I-46** (4 / 0): Inside a URL `#` is "hash". See ex-003017.
- **I-07 / I-37** (4 / 0): A quantity phrase (`one in 10000`) is a value: cardinal. See ex-003952.
- **I-49 / I-58** (0 / 4): In a shouted run the replacing words stay lower case. See ex-004111.
- **I-15 / I-43** (4 / 0): A code-like token (`origin/main`) says "slash". See ex-005102.
- **I-23 / I-34** (1 / 3): A book name before `3:16` makes a citation; otherwise a time. See ex-009702, ex-006324.
- **I-26 / I-47** (2 / 2): `30s.` with a period or price noun is shillings; `in his 30s` is a decade. See ex-009487,
  ex-009488.
- **I-26 / I-30** (4 / 0): A price cue makes `2/6` shillings and pence. See ex-009489.

Single-direction pairs confirm a fixed precedence (for example I-13 beats I-28 and I-29, I-14 beats I-42 for a
listed label inside a host name, I-11 beats I-41 for words such as `Mar.` and `Sun.`). The two pairs that remain
**unresolved** are I-21 against I-36 (a Roman suffix after a letter-digit id: 9 rows keep the letters, 4 read "dash
four") and I-17 against I-22 for a bare dotted number (5 rows each way, separated only by a `v` or `tag` cue).

## Open questions for the owner

These are the decisions the corpus cannot make. Each is stated so the owner can answer it; the recommended answer
follows the majority of the labels or the principles.

### Found while writing the catalog

1. **Zero or "oh" in a ZIP+4.** CONVENTIONS Q1 says `90210-1234` -> "nine zero two one zero dash one two three four",
   Q8b says `90210` -> "nine oh two one oh". The rows follow both: of 30 plain ZIP codes 24 say "oh", 3 say "zero"
   only; all 3 ZIP+4 rows with a single inner zero say "zero" (`ex-007174`, `ex-007245`, `ex-008032`). Recommended: one
   rule for the whole ZIP, "oh" for a single zero, "zero" for repeated and leading zeros; correct the Q1 example.
2. **K as a magnitude (Q28).** 54 rows have a digit directly before `K` or `k`: 44 say "thousand", 9 keep the letter
   or make a name (`401k`, `Y2K`, `4K video` -> "four K", `5K` -> "five K"), 1 says "million". For a race or a display
   16 rows say "thousand" and 3 say "K" (`ex-008570`, `ex-008724`, `ex-008726`). Does `10K` race or `4K` display say
   "ten K" while money and counts say "thousand"? Recommended: yes.
3. **Plural of an initialism.** `C S P's` (54 rows) or `C S Ps` (14 rows)? The catalog follows the majority.
4. **A bare 4-digit number.** Q26 says a quantity unless a year cue; the labels read a number from 1100 to 2099
   as a year (`1066` "ten sixty six", `2100` "twenty one hundred"). Which default does the owner want?
5. **Roman numerals without a head word or above 99.** 27 rows read `IX`, `-II`, `Chapter CI` as numbers or years,
   others keep the letters (`Chapter C`, `Size XL`). Is the rule "valid numeral after a head word, any value"?
6. **Hyphens.** `CPU-bound` "C P U bound" and `pre-SCP` are silent, `EPA-HQ-OAR` and `1.2.3-beta.2` say "dash". Q1 and
   Q27 do not decide. Recommended: silent between a word and a spelled token or letter-digit code, "dash" in URLs,
   paths and between digit groups.
7. **"to" or "through" for date ranges.** Q12 says "through" for days and pages; labels use "to" for month-name ranges
   (`September to November`, all 14 rows) and "through" for weekdays and pages (all 23 page rows).
8. **Fractions with a denominator of 100 or 1000.** "one hundredth" (3 rows) or "one over one hundred" (`ex-000779`)?
   Improper fractions ("five halves") are named in the labels; Q10 does not say.
9. **Chat and Latin abbreviations.** `e.g.` and `i.e.` expand in 6 rows and are spelled in 2; `fwiw`, `imo` and `afaik`
   expand in most rows and are spelled in a few. One rule per entry, or by case?
10. **Zero-width characters.** The zero-width space, joiner and non-joiner become a space in 3 rows and nothing in 1
    (the soft hyphen).
11. **Emoticons and emoji.** `:)` "smiley face", `;)` and `<3` "heart" are spoken in 4 rows, `:(` is silent, emoji are
    dropped in some rows and kept in others.
12. **Time forms.** `500 PM` has no "o'clock"; `0000 UTC` is digits while `2100 UTC` is "twenty one hundred"; `h:mm:ss`
    is a clock reading or a duration by cue only.

### The 244 `question:` notes, grouped

| Group | Rows |
| ----- | ---: |
| K as a magnitude versus a name (Q28) | 15 |
| M and B after a number; unit and suffix agreement (Q21, Q28) | 14 |
| Slash dates with a first part above 12; impossible dates (Q13, Q32) | 10 |
| ISO, dotted, compact and hyphenated numeric dates (Q32, Q4) | 10 |
| Month-name dates with lowercase, stray periods or a counted noun (Q4) | 7 |
| Times, offsets, Zulu stamps, four-digit military times (Q17, Q35) | 10 |
| Roman numerals and world-war abbreviations (Q6) | 10 |
| Latin and title abbreviations (Q6, Q31) | 15 |
| Chat and professional initialisms (Q6) | 5 |
| Word, letters or established name for acronyms and tool names (Q3) | 13 |
| Bracketed and parenthesized citation markers, restated numbers (Q15, Q18, Q33) | 10 |
| Page, line and section numbers (Q5, Q8, Q15) | 5 |
| Ranges: "to" versus "through", chains, open ends, year spans (Q12, Q20) | 12 |
| Hyphens in codes with letters (Q1, Q27) | 6 |
| Digit-group ids with phone, SSN or ISBN shape (Q1, Q5, Q23) | 6 |
| Bare four- and five-digit numbers (Q5, Q26) | 10 |
| Currency, implicit prices, archaic money (Q25) | 14 |
| Fractions, decimals, exponents (Q10, Q19) | 8 |
| Slashes between letters, operators and math symbols (Q9, Q16) | 11 |
| Silent versus spoken marks: bullets, emoticons, legends, Unicode (Q29, Q33) | 18 |
| The `#` sign (Q30) | 9 |
| Versions, IP-like numbers, file-name versions (Q7) | 6 |
| Code, CLI, URL and markup tokens (Q2, Q9) | 10 |
| Weather-bulletin codes (Q1, Q9, Q22) | 4 |
| Zero versus "oh" across identifiers (Q1, Q5, Q8b, Q20) | 6 |
