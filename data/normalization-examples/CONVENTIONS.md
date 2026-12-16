# Normalization conventions

**Fixing a listening flag?** Start with "Fast path for listening flags" at the top of
`docs/technical_overview/listening-loop.md` (`pwsh ./scripts/corpus.ps1`). Owner decisions and examples are recorded in
this file and the corpus. A new decision-table rule id must also be in the `IDEAS.md` catalog, which
`SpecConsistencyTests` enforces. Requirements, design and verification docs are per software item, never per rule.

These are the owner's decisions (2026-12-11) on how written English is turned into the words a careful American
reader would say aloud, so the voice never has to guess. They settle the questions the labeling of
`examples.tsv` raised and are the specification seed for the rewrite of the normalizer: a label in the `ideal`
column follows them, and the `basis` column names the decision that set or changed a label (for example
`convention:Q5`). The number of a decision (`Q1` to `Q35`) is stable and never reused.

A second round of decisions (2026-12-12, `R1` to `R30`, at the end of this file) followed an independent review of
`IDEAS.md`; a third group (`R31` to `R43`) records technical decisions of the final review that the owner should verify,
and a last group (`R44` to `R61`, owner decisions of the third review, the proofreader flags and the thousand reading of
a designation) closes the remaining questions. They refine the first round and **win where the two conflict**; the
section "Where round 2 overrides round 1" lists the places. A `basis` such as `convention:Q26+R16` names both.

## Recurring principles

1. **Classify the token first.**
   - Decide whether it is an identifier or a value, and whether it is a familiar pattern such as a phone number, SSN,
     ZIP+4, date or IP address.
   - Each class has its own speaking convention.
   - An unknown digit group falls back to saying "dash" between groups.
2. **Among correct readings, prefer the shortest to say.** This applies to identifier pairs versus digits, IP octets
   and magnitude suffixes. Shorter is not always better; established usage wins.
3. **Read what is written.**
   - Don't invent a century, convert a 24-hour time to P.M., or reorder a date.
   - Don't interpret impossible values; read their digits with the separators spoken.
4. **Curated lists decide established usage.** Lists cover acronyms said as words or as letters, letter compounds
   (TCP/IP), and expansions (WWII). Fallback rules cover unknown cases.
5. **Use American English.** Cardinals have no "and"; years are said the American way.

## Decisions

### Q1: Hyphens in identifiers

- **Decision**: "dash" only between digit groups that aren't a familiar pattern; none between letters and digits;
  familiar patterns use pauses.
- **Examples**:
  - SCP-049-2 → S C P zero four nine dash two
  - SCP-0492 → S C P zero four nine two
  - 555-123-4567 → five five five, one two three, four five six seven
  - 123-45-6789 → pauses
  - 90210-1234 → nine oh two one oh dash one two three four (the ZIP follows the zero rule Q8b, see R25)

### Q2: Code-like tokens

- **Decision**: Speak literally: "slash", src → "source", short extensions spelled, every hyphen in a flag spoken,
  pronounceable extensions as developers say them, "underscore".
- **Examples**:
  - src/Foo/Bar.cs → source slash Foo slash Bar dot C S
  - --no-restore → dash dash no dash restore
  - settings.json → settings dot jay-son
  - config.yaml → config dot yammel
  - parse_input → parse underscore input

### Q3: Acronym as a word or letters

- **Decision**: Curated list in both directions; for unknown acronyms, say a pronounceable one as a word and spell it
  otherwise.
- **Examples**:
  - NASA (word), NIST → N I S T, JSON → jay-son, PIN → pin, CEO/EPA/UFO/USA as letters
  - GLORP → glorp
  - KYBXQ → K Y B X Q

### Q4: Day-first dates with a month name

- **Decision**: Keep the written order.
- **Examples**:
  - 15 Mar 2027 → the fifteenth of March twenty twenty seven

### Q5: Identifiers of 4 or more digits

- **Decision**: Identifier or value first; for a 4-digit identifier, pairs if neither pair starts with 0 and pairs are
  no longer than digits (ties go to pairs), else digit by digit with "zero"; 5 or more digits digit by digit; values as
  cardinals with no "and". The number of a designation of the shape D00D (`SCP-5001`) is the exception, a cardinal by
  R55.
- **Examples**:
  - 4090 forty ninety
  - 8080 eighty eighty
  - Flight 1234 twelve thirty four
  - Form 1040 ten forty
  - RFC 8446 eight four four six
  - Model 3007 three zero zero seven
  - 1234 people one thousand two hundred thirty four

### Q6: Expandable initialisms

- **Decision**: Spell them; expand only WWI and WWII.
- **Examples**:
  - FYI → F Y I
  - Ph.D. → P H D
  - WWII → World War Two

### Q7: Versions and IP addresses

- **Decision**: Versions use "point"; IP addresses use "dot"; each octet gets its shortest reading (1–2 digits and round
  hundreds as numbers, other 3-digit octets digit by digit).
- **Examples**:
  - v1.2.3 → version one point two point three
  - 192.168.1.1 → one nine two dot one six eight dot one dot one
  - 10.100.108.4 → ten dot one hundred dot one zero eight dot four
  - 255.255.255.0 → two five five dot … dot zero

### Q8: 3-digit identifiers

- **Decision**: A digit plus a pair.
- **Examples**:
  - Route 128 → one twenty eight
  - room 305 → three oh five
  - 404 → four oh four

### Q8b: Zero or "oh"

- **Decision**: "oh" for a single zero among other digits; "zero" for repeated zeros and for a zero that is a whole
  group or value. It applies except for the designation shape D00D and D000 (`SCP-5001`), which R55 reads as a
  cardinal.
- **Examples**:
  - 307 three oh seven
  - 90210 nine oh two one oh
  - 7:05 seven oh five
  - 3007 three zero zero seven
  - 192.168.0.0 … dot zero dot zero
  - 1.0 one point zero

### Q9: Symbols

- **Decision**: A symbol table that depends on context.
- **Examples**:
  - ≈ approximately
  - ~10 about ten
  - != is not equal to
  - A & B → A and B
  - ~/.bashrc → tilde slash dot bash R C
  - && → and and
  - || → or or

### Q10: Fractions

- **Decision**: Named when the denominator is up to about 16 or a power of two up to 64; otherwise "over"; mixed numbers
  with "and".
- **Examples**:
  - 3/4 cup → three quarters of a cup
  - 1 1/2 → one and a half
  - 5/16 inch → five sixteenths inch
  - 22/7 → twenty two over seven

### Q11: Years

- **Decision**: 2000–2009 "two thousand …"; 2010 onward "twenty …".
- **Examples**:
  - 2005 two thousand five
  - 2010 twenty ten
  - 2026 twenty twenty six
  - 1905 nineteen oh five
  - 1900 nineteen hundred

### Q12: Range dashes

- **Decision**: "through" for days and pages, "to" otherwise; a plural noun means a range, a singular noun an
  identifier.
- **Examples**:
  - Monday–Friday → Monday through Friday
  - 9–5 → nine to five
  - sections 3-4 → three through four
  - Section 3-4 → three dash four
  - Addendum 176-1 → Addendum one seventy six dash one (R59)
  - December 26-29th → December twenty sixth through twenty ninth (R59)

### Q13: Impossible times and dates

- **Decision**: Not interpreted; digits with spoken separators.
- **Examples**:
  - 25:99 → twenty five colon ninety nine
  - 13/13/2024 → thirteen slash thirteen slash twenty twenty four

### Q14: Leading minus

- **Decision**: "minus".
- **Examples**:
  - -5°C → minus five degrees Celsius

### Q15: Citations

- **Decision**: As written, in order.
- **Examples**:
  - John 3:16 → John three sixteen
  - 5 U.S.C. 804(2) → five U S C eight oh four two

### Q16: Slashes

- **Decision**: "or" between words; curated letter compounds drop the slash; other letter pairs say "slash".
- **Examples**:
  - he/she → he or she
  - TCP/IP → T C P I P
  - A/B → A B
  - I/O → I O
  - N/A → not applicable
  - US/UK → U S slash U K

### Q17: Clock times

- **Decision**: "oh" for a single zero; ":00" is "o'clock" for hours up to 12 and "hundred" for hours 13–23; a
  standalone 00:00 is midnight; no P.M. conversion.
- **Examples**:
  - 07:05 seven oh five
  - 11:00 eleven o'clock
  - 17:00 seventeen hundred
  - 17:45 seventeen forty five

### Q18: A number restated in parentheses

- **Decision**: Spoken once; both when the values differ.
- **Examples**:
  - one (1) light → one light

### Q19: Unusual decimals and long strings

- **Decision**: A comma decimal is read as written; a batting average reads "point three hundred"; hex is read character
  by character.
- **Examples**:
  - 3,14 → three comma one four
  - .300 → point three hundred

### Q20: Abbreviated years

- **Decision**: Read as written; no century added.
- **Examples**:
  - 1995-97 → nineteen ninety five to ninety seven
  - '26 → twenty six
  - '05 → oh five

### Q21: Units

- **Decision**: Singular before a noun, plural otherwise.
- **Examples**:
  - 10 km walk → ten kilometer walk
  - 5 m² → five square meters
  - 6'2" → six foot two

### Q22: Places

- **Decision**: A state code after "City," expands; NYC and DC are spelled; quadrants expand; ZIP codes digit by digit.
- **Examples**:
  - Portland, OR → Portland, Oregon
  - Main St NW → Main Street Northwest

### Q23: Phone numbers

- **Decision**: Toll-free uses "eight hundred"; other groups digit by digit with pauses; "plus" before a country code;
  "extension".
- **Examples**:
  - 1-800-555-0199 → one eight hundred, five five five, oh one nine nine
  - ext. 42 → extension forty two

### Q24: Numbers joined by `/`, `:`, `x` or `-`

- **Decision**: By context: "out of", "by" or "to"; quantities as cardinals; screen resolutions as pairs.
- **Examples**:
  - 3/4 jobs passed → three out of four
  - 16:9 → sixteen by nine
  - 3-1 → three to one
  - 768 x 12 → seven hundred sixty eight by twelve
  - 1920x1080 → nineteen twenty by ten eighty

### Q25: Currency

- **Decision**: A code is read as the currency name; dollars with "and … cents"; pounds and euros in the short form; old
  British money traditionally.
- **Examples**:
  - 5 USD → five dollars
  - $5.50 → five dollars and fifty cents
  - £5.50 → five pounds fifty
  - 7s. 6d. → seven shillings and sixpence

### Q26: A bare 4-digit number

- **Decision**: A year cue gives a year; a quantity is a cardinal; round hundreds as "X hundred"; round thousands as
  "thousand".
- **Examples**:
  - in 1066 → ten sixty six
  - 1500 rooms → fifteen hundred rooms
  - 2000 → two thousand
  - 1050 → one thousand fifty

### Q27: Spoken hyphen word

- **Decision**: "dash"; a dangling prefix hyphen is silent.
- **Examples**:
  - my-site.dev → my dash site dot dev
  - pre- and post- → pre and post

### Q28: Letter suffixes

- **Decision**: K means thousand, at the shortest reading; M and B take "point"; 401k is a name.
- **Examples**:
  - 10K → ten thousand
  - 1.5k → fifteen hundred
  - 1.25k → twelve hundred fifty
  - 2.7M → two point seven million
  - 401k → four oh one K

### Q29: Invisible characters

- **Decision**: Whitespace; never spoken.
- **Examples**:
  - NBSP, ZWSP, newline

### Q30: `#`

- **Decision**: "number" before a number, "hashtag" before a word, "pound" after a number or alone.
- **Examples**:
  - #5 → number five
  - #sunset → hashtag sunset
  - 20# → twenty pound
  - press # → press pound

### Q31: Abbreviations Ms, St and Sr

- **Decision**: Position decides.
- **Examples**:
  - Ms. → Miz
  - St. Mary St. → Saint Mary Street
  - Sr. Agnes → Sister Agnes
  - Smith Sr. → Smith Senior

### Q32: Numeric date order

- **Decision**: Dotted is day first; slash follows the culture setting (US month first).
- **Examples**:
  - 07.12.2026 → the seventh of December …
  - 07/12/2026 → July twelfth …

### Q33: Markup

- **Decision**: Emoji, footnote markers and link URLs are not spoken; "(?)" is spoken.
- **Examples**:
  - [docs](url) → docs

### Q34: Units in a range

- **Decision**: The unit is said once at the end.
- **Examples**:
  - $5–$10 → five to ten dollars

### Q35: Durations and Zulu time

- **Decision**: Units expand; Z reads "Zulu".
- **Examples**:
  - 5h 30m 15s → five hours, thirty minutes and fifteen seconds
  - 18:03Z → eighteen oh three Zulu

## Round 2 decisions (2026-12-12)

These decisions follow the independent review of `IDEAS.md`. They extend and refine the decisions above and win where
the two conflict. Their number (`R1` to `R30`) is stable and never reused. The decisions `R31` to `R43` (technical
decisions) and `R44` to `R61` (owner decisions of the third review, the proofreader flags and the thousand reading of a
designation) follow in their own
sections and refine these rounds.

### Where round 2 overrides round 1

- **Q1** ZIP+4 example: the ZIP follows the zero rule (R25); an identifier dash group between letters or prefix and code
  is silent, a `--` in a command context is spoken (R14); a familiar ISBN or card pattern has pauses and no spoken dash
  (R15).
- **Q4, Q32** ISO and compact dates (R4); **Q13** impossible dates (R3): a structurally valid order is a date.
- **Q5, Q26** a bare 4 or 5 digit number is a cardinal unless a year cue (R16); line and page numbers are grouped
  like identifiers (R12).
- **Q6, Q3** chat abbreviations are always letters (R9); established acronym forms come from a list (R10); Latin
  and reference abbreviations expand from a list (R8).
- **Q7** version or IP address (R22); **Q10** named denominators include 100 and 1000 (R18); **Q12** range wording
  (R13); **Q9, Q16** math slash, key chords, protocol slash, emoticons (R19, R20); **Q17, Q35** special times
  (R6); **Q25** prices with no symbol (R17); **Q28** K and M suffixes (R1, R2); **Q30** `#` (R21); **Q33**
  citation markers, markup and placeholders (R11, R23).

### R1: K suffix

- **Decision**: K means thousand for quantities. A list keeps K in established names: races, resolutions and memory
  sizes.
- **Examples**:
  - 10K users → ten thousand users
  - 5K race → five K
  - 4K display → four K
  - 64K cache → sixty four K

### R2: M after a number

- **Decision**: With distance context (gap, from, long, tall, wide) M means meters; otherwise million. B means
  billion.
- **Examples**:
  - gap is 5M → gap is five meters
  - raised 5M → raised five million

### R3: Calendar-impossible dates

- **Decision**: One rule for dotted, slashed and dashed numeric dates: a structurally valid month and day order is
  read as a date even when the day does not exist (2/30/2026). The order tried first is day-first for dotted dates
  and month-first for slashed and dashed dates (Q32), then the other order; ISO year-first dates are year, month,
  day. Only a shape with no valid order is read literally with the separators. This refines Q13.
- **Examples**:
  - 2/30/2026 → February thirtieth twenty twenty six
  - 12.25.2024 → December twenty fifth twenty twenty four (day-first is invalid, month-first is valid)
  - 25/12/2024 → the twenty fifth of December twenty twenty four
  - 13/13/2024 → thirteen slash thirteen slash twenty twenty four

### R4: ISO and compact dates

- **Decision**: ISO dates read as natural dates. An eight-digit YYYYMMDD is a date only with a date cue; otherwise
  it is an identifier read digit by digit.
- **Examples**:
  - 2026-12-11 → December eleventh twenty twenty six
  - stamped 20261211 → stamped December eleventh twenty twenty six

### R5: Month names

- **Decision**: Months are recognized in any case. A counted noun right after the number cancels the date reading. The
  one exception is the modal `may` after a number (R57).
- **Examples**:
  - may 5 → May fifth
  - May 5 → May fifth
  - May 5 people → May, five people
  - Dec. 25 people → December, twenty five people

### R6: Special times

- **Decision**: 0000 with UTC is midnight. A four-digit time with a time cue is military time. The ISO T is
  silent. Offsets are signed hours.
- **Examples**:
  - 0000 UTC → midnight U T C
  - 1530 hours → fifteen thirty hours
  - UTC-08:00 → U T C minus eight hours
  - …T18:03Z → eighteen oh three Zulu

### R7: Roman numerals

- **Decision**: Read only in clear contexts. An identifier dash group gets a spoken dash (Q1). Regnal numbers are
  ordinals. Sizes are not numerals. "the" plus a time noun takes an ordinal. Only WWI and WWII expand.
- **Examples**:
  - SCP-045-IV → S C P zero four five dash four
  - Chapter XIV → Chapter fourteen
  - Henry VIII → Henry the eighth
  - size XL → size X L
  - the XIV century → the fourteenth century

### R8: Latin and reference abbreviations

- **Decision**: Expanded from a list.
- **Examples**:
  - e.g. → for example
  - i.e. → that is
  - cf. → compare
  - a.k.a. → also known as

### R9: Chat abbreviations

- **Decision**: Letters (Q6), with no exceptions. The spelling of plural initialisms is chosen by testing what the
  phonemizer reads correctly.
- **Examples**:
  - imo → I M O
  - brb → B R B
  - lol → L O L

### R10: Established acronym forms

- **Decision**: From the curated list.
- **Examples**:
  - IEEE → I triple E
  - JPEG → jay-peg
  - SaaS → sass
  - YAML → yammel
  - kubectl → cube control
  - OK → okay

### R11: Citation markers

- **Decision**: A footnote marker after prose is silent. A bracketed number that is the object of the sentence is
  spoken. An editorial (!) is spoken.
- **Examples**:
  - toxic [12]. → toxic.
  - See [12] → See reference twelve
  - (!) → exclamation mark

### R12: Line and page numbers

- **Decision**: Grouped, like identifiers.
- **Examples**:
  - lines 120–135 → lines one twenty through one thirty five

### R13: Range wording

- **Decision**: "through" for contiguous sets (pages, lines, grades, weekdays); "to" for months and quantities;
  "between" takes "and"; a dash chain becomes a list.
- **Examples**:
  - grades 3–5 → grades three through five
  - May–June → May to June
  - between 5–10 → between five and ten
  - steps 1–2–3 → steps one, two, three

### R14: Hyphens in letter codes

- **Decision**: Prefix, letter–digit and letter–letter hyphens are silent. A standalone `--` is spoken "dash dash" only
  in a command or code context: inside a command span (backticks), after a command name as the end-of-options separator
  (`git checkout -- file.txt`), or glued to a flag name (`--force`, read by the flag rules). In prose, a spaced `--`
  between words is a typed em dash and reads as a pause, like `—`; it is not spoken. (Owner-approved wording refinement:
  the first wording, "a standalone `--` is spoken", was meant for the command line, not for typed dashes.)
- **Examples**:
  - pre-SCP-035 → pre S C P zero three five
  - CC-BY → C C BY
  - win-x64 → win X sixty four
  - git checkout -- file.txt → git checkout dash dash file dot T X T
  - Wait -- I forgot → Wait — I forgot

### R15: ISBNs and card numbers

- **Decision**: Familiar patterns: digit groups with pauses and no spoken dash.
- **Examples**:
  - ISBN 978-3-16-148410-0 → I S B N nine seven eight, three, one six, one four eight four one oh, zero

### R16: Bare 4 and 5 digit numbers

- **Decision**: Read as a cardinal unless there is a year cue (in, since, by, around plus an event, "the year", a
  date context). This replaces the earlier default of reading 1100 to 2099 as a year.
- **Examples**:
  - ledger lists 1000 and 1001 → ledger lists one thousand and one thousand one
  - around 2134 → around twenty one thirty four

### R17: Prices with no symbol

- **Decision**: A price verb gives the short price form, with no invented currency; otherwise read as a decimal.
  With a euro sign, European separators are understood.
- **Examples**:
  - paid 8.45 → paid eight forty five
  - reading 8.45 → reading eight point four five
  - €1.200,50 → one thousand two hundred euros fifty

### R18: Fractions and scientific notation

- **Decision**: Named denominators include 100 and 1000. Scientific notation reads "times ten to the".
- **Examples**:
  - 1/100 → one hundredth
  - 3e-4 → three times ten to the minus fourth
  - 1e5 → one times ten to the fifth

### R19: Math slash and key chords

- **Decision**: A math slash is "over". The plus in a key chord is silent. A protocol version slash is silent.
- **Examples**:
  - x/y → x over y
  - Ctrl+Shift+P → control shift P
  - HTTP/2 → H T T P two

### R20: Emoticons

- **Decision**: Text emoticons are spoken from a list. Emoji are silent.
- **Examples**:
  - `<3` → heart
  - :) → smiley
  - :( → frowny

### R21: `#` refinements

- **Decision**: Hashtag on a tag; "number" only for identifier numbers; "pound" for preprocessor directives and hex
  colors; "hash" for URL fragments.
- **Examples**:
  - #2026 challenge → hashtag twenty twenty six challenge
  - #include → pound include
  - #ff8800 → pound F F eight eight zero zero
  - page.html#intro → page dot H T M L hash intro

### R22: Version or IP address

- **Decision**: Four groups of 0–255 with no cue are an IP address. A version cue wins. An impossible IP address
  with no cue is read with literal dots.
- **Examples**:
  - 1.2.3.4 → one dot two dot three dot four
  - version 1.2.3.4 → version one point two point three point four

### R23: Placeholders and markup

- **Decision**: Placeholder brackets are silent. Tag names are read without brackets. HTML entities are decoded
  first.
- **Examples**:
  - `<package-id>` → package I D
  - `<b>` tags → B tags
  - `&amp;` → ampersand

### R24: Weather codes

- **Decision**: No special handling; read literally.
- **Examples**:
  - MDZ509-510-VAZ503 → M D Z five oh nine, five ten, V A Z five oh three

### R25: Zero rule for ZIP codes

- **Decision**: One zero rule everywhere (Q8b). The Q1 ZIP+4 example changes accordingly.
- **Examples**:
  - 90210 → nine oh two one oh
  - 62704-1234 → six two seven oh four dash one two three four

### R26: Hours, minutes and seconds

- **Decision**: With a duration context (took, elapsed, runtime, lasted, long) `h:mm:ss` reads as counted units; a
  time of day reads "h mm" and "and ss seconds" (zero seconds are dropped).
- **Examples**:
  - took 01:02:03 → took one hour, two minutes and three seconds
  - at 17:45:03 → at seventeen forty five and three seconds

### R27: Mixed-case names

- **Decision**: Established names come from the list (iPhone, macOS → mac O S). A camel or Pascal case identifier
  splits into known word parts; the remaining unknown parts are spelled.
- **Examples**:
  - getUserId → get user I D
  - macOS → mac O S
  - msADV → M S A D V

### R28: Citation keys

- **Decision**: The brackets of a citation key are silent and the key is spoken by the normal rules. FIPS is on the
  list of acronyms said as words.
- **Examples**:
  - [FIPS140] → Fips one forty
  - [RFC8446] → R F C eight four four six

### R29: A number followed by s

- **Decision**: A time cue (wait, after, timeout, every) gives seconds; a decade is the plural of the year; otherwise
  the plural of the digit.
- **Examples**:
  - Wait 5s → Wait five seconds
  - the 1990s → the nineteen nineties
  - two 6s → two sixes

### R30: Caret exponents

- **Decision**: `^2` is "squared", `^3` is "cubed", any other exponent is "to the" and an ordinal, with no "power".
- **Examples**:
  - x^2 → x squared
  - 10^100 → ten to the one hundredth
  - 2^10 → two to the tenth

## Technical decisions of the review round (2026-12-12)

These decisions settle the groups of rows that were still open after round 2. They were taken by the reviewing
engineer under the five principles, are numbered `R31` to `R43` so the `basis` column can name them, and should be
verified by the owner.

### R31: Plural initialisms

- **Decision**: The plural of a spelled initialism is its letters followed by a plain `s`, the form to verify with the
  phonemizer; a possessive keeps `'s`.
- **Examples**:
  - CEOs → C E Os
  - CEO's office → C E O's office

### R32: Bare numbers with no cue

- **Decision**: With no cue (R16), a round hundred from 1100 to 9900 is "N hundred", any other number is a full
  cardinal (Q26).
- **Examples**:
  - 1500 → fifteen hundred
  - 1501 → one thousand five hundred one

### R33: Super Bowl numerals

- **Decision**: Super Bowl is a clear Roman context: every valid numeral reads as a number, a lone L or C too.
- **Examples**:
  - Super Bowl L → Super Bowl fifty

### R34: Slash between institution names

- **Decision**: Q16 applies: letter or name pairs that are not on the compound list say "slash".
- **Examples**:
  - ACME/DOE → ACME slash D O E

### R35: One-digit year-range ending

- **Decision**: A year range is read as written (Q20); no century or digit is added.
- **Examples**:
  - 1726-7 → seventeen twenty six to seven

### R36: Leading decimal point

- **Decision**: `.5` is "zero point five", except in a batting average (Q19).
- **Examples**:
  - .5 → zero point five
  - .300 batting average → point three hundred

### R37: Abbreviation period at a sentence end

- **Decision**: The abbreviation period is absorbed and the sentence period is kept.
- **Examples**:
  - It starts at 5 P. M. → It starts at five P M.

### R38: Hyphens in number-unit compounds

- **Decision**: The hyphen is silent in the spoken form.
- **Examples**:
  - 12-month → twelve month

### R39: Leading bullets

- **Decision**: A leading `*`, `-` or bullet is silent.
- **Examples**:
  - - Buy 3 eggs → Buy three eggs

### R40: `0x` prefix

- **Decision**: `0x` is "hex", then the digits one by one.
- **Examples**:
  - 0xFF → hex F F

### R41: Written "of a"

- **Decision**: A fraction keeps what is written: "of a" is not added and not removed.
- **Examples**:
  - 1/2 mile → one half mile
  - 1/2 of a cup → one half of a cup

### R42: Scores and records

- **Decision**: A score or record reads "to" (Q24), with "zero" for 0.
- **Examples**:
  - went 5-0 → went five to zero
  - won 4-2 → won four to two

### R43: Placeholder ranges

- **Decision**: A numeric range inside a placeholder reads "to"; the brackets are silent (R23).
- **Examples**:
  - `<0-903>` → zero to nine hundred three

## Owner decisions of the third review (2026-12-12)

The owner closed the last open groups of the catalog review. The numbers `R44` to `R51` are stable.

### R44: Number words and sentence-initial digits

- **Decision**: A number already written as words stays as written; a sentence-initial digit reads as the number
  normally. This refines Q26 and the sentence-start capitalization question.
- **Examples**:
  - Twenty-five people came. → Twenty five people came.
  - 25 people came. → Twenty five people came.

### R45: The `No.` abbreviation

- **Decision**: `No.` before a number is "number"; `No.` after `the` is the noun "number"; a sentence-initial `No.`
  with no number after it is the word "no".
- **Examples**:
  - No. 5 → number five
  - the No. of rows → the number of rows
  - No. I disagree. → No I disagree.

### R46: `US`

- **Decision**: All-capital `US` is always the initialism "U S", also at the start of a sentence. The lower-case
  word is "us".
- **Examples**:
  - US troops arrived. → U S troops arrived.

### R47: Converted unit in parentheses

- **Decision**: When a value is followed by a converted value in parentheses, both are spoken (Q18, they differ); the
  parentheses become pauses and no word is inserted.
- **Examples**:
  - 2 m (6.6 ft) → two meters, six point six feet
  - 5 miles (8 km) → five miles, eight kilometers

### R48: Possessive year

- **Decision**: A possessive 4-digit number is a year (R16), also with no noun after it.
- **Examples**:
  - 1989's harvest → nineteen eighty nine's harvest
  - It was 1989's. → It was nineteen eighty nine's.

### R49: Markdown heading marker

- **Decision**: A leading `#` followed by a space at the start of a line is a markdown heading marker and is silent,
  also before a number.
- **Examples**:
  - `# 5 Results` → Five Results

### R50: Leading-zero ordinal

- **Decision**: An ordinal with a leading zero reads by its value.
- **Examples**:
  - 01st → first

### R51: `WW1` and `WW2`

- **Decision**: `WW1` and `WW2` read like `WWI` and `WWII` (R7).
- **Examples**:
  - WW1 → World War One
  - WW2 → World War Two

## Owner decisions of the proofreader flags (2026-12-13)

These decisions answer the flags of the listening review of the Kokoro voice (`kokoro-onnx-v1_0-en`, voice `am_adam`).
Their numbers are stable and never reused.

### R52: Hyphenated parts read on their own

- **Decision**: In a hyphenated token each part is read on its own, by its own kind (classify the token first). A
  capital letter beside a word (`Division-P`, `S-wave`, `Class-A`) is the letter, spoken apart; an unlisted capital run
  of two to four letters before a lone capital letter (`GRU-P's`, also without the possessive: `GRU-P`) is a designation
  and is spelled, the possessive staying on the last letter. The hyphen is silent. An established compound of a letter
  and a word keeps its hyphen and is left to the word pronouncer: they are on a curated list (list L-03, kind `hyphen`:
  `T-shirt`, `X-ray`, `A-list`, `U-turn`, `V-neck`, `D-Day`). A compound of two ordinary words is also read word by
  word, each with its own stress, by the word pronouncer (not by the normalizer, which leaves it as written): the
  owner's examples are `reality-manipulating` and `reality-bending`; the rule is narrow, an unlisted compound of known
  words whose last element is an `-ing` participle (`mind-numbing`), because a general rule would change established
  readings such as `long-term` and `ice-cream`. Number ranges, dates and identifiers such as `SCP-5001-A` keep their own
  rules.
- **Examples**:
  - Section-Q analysts → Section Q analysts
  - recorded S-wave timings → recorded S wave timings
  - a Class-A storm warning → a Class A storm warning
  - DRM-Q's efforts → D R M Q's efforts
  - the board and DRM-Q agreed → the board and D R M Q agreed
  - a T-shirt → a T-shirt
  - reality-bending properties → reality-bending properties (the normalizer; the voice reads two words)

### R53: Switch-state words in capitals and plural initialisms with `es`

- **Decision**: Classify the token first. A switch-state word written in capitals (list L-03, kind `state`: `ON`,
  `OFF`, `OPEN`, `CLOSED`, `YES`, `NO`, `IN`, `OUT`, `START`, `STOP`, `HIGH`, `LOW`, `UP`, `DOWN`) is a word, not a
  letter group, and is read as written when it is paired with another such word by a slash, in either order; the
  connector is the one of capital pairs (Q16, R34): "slash". The safe context is the pair only: the same words alone
  (`labeled ON`), the conjunction `OR`, and the state codes `OR`, `IN` and `ON` after a city and a comma
  (`Portland, OR`, `Indianapolis, IN`, `Toronto, ON`) keep their own rules. The plural of an initialism that ends in
  the letter S or X and takes `es` (`OSes`, `PBXes`) is its letters with the last one said as the plural of its name,
  "Esses" and "Exes", because "Ses" is read as a word (sounds like seize); the plain `s` plural (`PCs`, `CDs`: "P
  Cs", "C Ds") is unchanged (R31).
- **Examples**:
  - Each panel has 1 lever marked ON/OFF. → Each panel has one lever marked ON slash OFF.
  - Mark YES/NO → Mark YES slash NO
  - Portland, OR; Indianapolis, IN → Portland, Oregon; Indianapolis, Indiana
  - OSes → O Esses
  - PBXes → P B Exes

### R54: An en dash before a number is a minus sign

- **Decision**: An en dash (U+2013) directly before a number is a minus sign, as the hyphen and the minus sign U+2212
  already are (Q14): `from –107.4°C` is "from minus one hundred seven point four degrees Celsius" (a cardinal has no
  "and", principle 5). The dash must be directly followed by a digit (or a point and a digit), stand at the start of the
  text or after white space or an opening bracket or quote, and not follow a word that holds a digit: a number before
  the dash makes it the middle of a range, so `5 –10` and `2020 –2024` stay ranges ("five to ten"), and a dash glued to
  the word or number before it (`5–10`, `Mon–Fri`, `555–1234`) is never a sign. The fold is made before the text is
  classified, one character for one character, so it changes no offset.
- **Examples**:
  - from –107.4°C → from minus one hundred seven point four degrees Celsius
  - Highs of –5 to –10°C → Highs of minus five to minus ten degrees Celsius
  - 5 –10 → five to ten
  - 5–10 → five to ten

### R55: The number of a designation of the shape D00D or D000 is a cardinal

- **Decision**: In a code or designation context (`SCP-5001`, `ISO 9001`, `Model 3007`, `Badge 2000`, `D1001`), a
  four-digit number with no leading zero whose hundreds and tens digits are both 0 (the shapes D00D and D000) is read as
  the cardinal, "X thousand" or "X thousand Y", with no "and": `SCP-5001` is "S C P five thousand one", `SCP-3008` "S C
  P three thousand eight", `ISO 9001` "I S O nine thousand one", `SCP-1001` "S C P one thousand one" and `Badge 2000`
  "Badge two thousand". The owner chose this reading because "five zero zero one" stutters. Everything else keeps its
  earlier reading: a leading zero (`SCP-049`, `007`, `0123`), three digits (`Route 128`, `AES-128`, `Room 305`,
  `SCP-173`), a four-digit number with another shape (`SCP-5010` "fifty ten", `SCP-9999`, `RFC 8446`, `RFC 2119`), five
  or more digits (`SCP-50012`) and a number after a head of a fixed format: a phone cue, a street number, a citation, a
  counter or section head, a port, an extension, a line, a page, a named product (`Office 365`, `Boeing 747`) and the
  heads PIN, code and passcode (`gate code 1001` stays "one zero zero one", `PIN 0123` stays digit by digit). The
  fixed-number heads are the data group `fixed-number` of `cues.tsv`.
- **History**: a general scorer was tried first. It generated the candidate readings of every code of three or four
  digits (digits, digits with "oh" for every zero, the cardinal, the grouped form) and spoke the one with the fewest
  syllables, adding a penalty for a repeated word. It moved 136 corpus rows and contradicted labels the owner had
  approved: `AES-128` "one twenty eight" became "one two eight" (as did `Route 128` and `Flight UA 237`), `SCP-035`
  "zero three five" became "oh three five" and `007` "zero zero seven" became "oh oh seven" (the zero or "oh" rule of
  Q1 and Q8b), `RFC 2119` changed, `SCP-9999` became "ninety nine ninety nine", and a digit and a pair (Q8) became
  digit by digit in about 36 rows. It was narrowed to the one shape above, where the owner's choice is clear. The
  trial is described in `IDEAS.md` (T-02.5) and left as a backlog item.
- **Examples**:
  - SCP-5001 → S C P five thousand one
  - SCP-3008 → S C P three thousand eight
  - ISO 9001 → I S O nine thousand one
  - SCP-1001 → S C P one thousand one
  - Badge 2000 → Badge two thousand
  - gate code 1001 → gate code one zero zero one
  - PIN 0123 → PIN zero one two three
  - SCP-5010 → S C P fifty ten
  - SCP-173 → S C P one seventy three
  - SCP-049 → S C P zero four nine

### R56: A number joined to a code by a hyphen is an identifier

- **Decision**: A number and a part joined by a hyphen are an identifier when the part is a code, on either side of the
  number: a letter in either case, letters and digits (`3B`, `B2`), a Roman numeral, a capital initialism, a
  Greek-letter word in any case (`Alpha`, `omega`) or a NATO word with a capital (`Zulu`, `HOTEL`). The number is read
  as the same code would be after a prefix: `3966-A` is "three nine six six A", like `SCP-3966-A` without "S C P". R55
  applies to D00D and D000 (`5001-A` is "five thousand one A"); a one or two digit number is said as a number (`12-B` is
  "twelve B", like `SCP-12-B`). The hyphen follows Q1 and is the same with or without a prefix: "dash" only when the
  part before it ends in a digit and the part after it starts a number (`3966-3B`, `3966-IV`), otherwise silent
  (`3966-A`, `3966-B2`, `3966-Alpha`, `3966-Omega-1`). A count before an ordinary word or a unit stays a number
  (`2000-seat`, `12-Gauge`, `50-Hz`, `150-hotel`, `3966-final`); a range, a date and a number with a unit or a meridiem
  keep their readings (`pages 3-5`, `1990-1995`, `10-20kg`, `10-12pm`); an en dash is a range (`5–10D`); a vanity number
  is a toll-free number (`800-FLOWERS`). A letter that is a unit symbol is a code when it is a capital (`3966-W`) and a
  unit when it is lower case (`10000-m`). A Greek-letter or NATO word in capitals is the word (`3966-ALPHA` is "three
  nine six six alpha", as `SCP-3966-ALPHA`; a word of up to three letters such as `PI` stays spelled). The words are the
  curated kinds `greek` and `nato` of `name-tokens.tsv`; `kilo` and `x-ray` are left out because they are ordinary
  words.
- **History**: `3966-A`, `3966-Alpha` and `3966-3B` read as a cardinal or as a range ("three thousand nine hundred sixty
  six to three B") while `SCP-3966-A` read as a code: the reading depended on whether letters stood before the number,
  and `3966-3B` differed with a possessive. The count exception of the hyphen reader ("a plain count before a word") was
  relaxed from any letter to an ordinary word, and the range with a unit (T-08.8) and the vanity number (T-04.3, any
  three digits) no longer take a code; no rule was added. The catalog already said "dash between two digit groups
  (`800-63B` too)" (I-22).
- **Examples**:
  - Experiment 3966-3B → Experiment three nine six six dash three B
  - Research 3966-Alpha → Research three nine six six Alpha
  - 3966-A → three nine six six A
  - 5001-A → five thousand one A
  - 3966-IV → three nine six six dash four
  - SP 800-63B → S P eight hundred dash sixty three B
  - pages 3-5 → pages three through five
  - a 2000-seat hall → a two thousand seat hall
  - 5–10D → five to ten D

### R57: A lower-case "may" after a number and before a word is the verb

- **Decision**: A word `may` written with a lower-case first letter, standing after a number (a plain number or an
  ordinal) and not before one, is the
  modal verb and no month: `no more than 3 may board` is "no more than three may board" (the voice read "the third of
  May"). Before a number it stays the month as R5 says (`may 5` is "May fifth", `15 may 2027` is "the fifteenth of May
  twenty twenty seven", `It may 5th be` is "It May fifth be"). `May` and `MAY` stay months, and every other month keeps
  its reading in any case (`march 3` is "March third"). The fact is in the decision table (`NumericFacts.IsModalMay`),
  not in the calendar data, which still lists `may`.
- **History**: The calendar lookup is case-insensitive, so every `may` beside a number was a date; "no more than 3 may
  board" was heard as a date. A first version made every lower-case `may` the verb and relabeled six rows; the owner
  kept R5 and narrowed the rule to the position after a number. Left as it is (not this decision): `we march 3 miles`
  is read "we March, three miles" by the counted-noun rule of T-13.
- **Examples**:
  - no more than 3 may board → no more than three may board
  - The 3rd may be wrong → The third may be wrong
  - 3rd may 2027 → the third of May twenty twenty seven
  - I saw may 5 in the notes → I saw May fifth in the notes
  - May 5 → May fifth
  - MAY 5 → May fifth
  - march 3 → March third

### R58: A year after a numbered place name is a year

- **Decision**: A four-digit year that stands after a numbered place name is read as a year: `Shipped to Depot-12 1998.`
  is "Shipped to Depot twelve nineteen ninety eight." The numbered place name is a name word with a capital first letter
  and a lower-case rest of at least three letters, a hyphen and digits (`Depot-12`, `Area-51`, `Sector-7`); it counts as
  the capitalized word that already makes a year after it (`Paris 2024`, `Windows Server 2022`, the title cue of I-10).
  This is the conservative choice: an all-capital code (`SCP-3966 1993`), a one-letter head (`B-12 1993`), a lower-case
  place word (`the site 1993`) and an identifier head (`Incident 1993`) are no title, and the number stays a cardinal.
  The existing guards apply: a counted noun after the number cancels the year (`Depot-12 1998 people`).
- **History**: The sentence-final period was suspected, but a year before a period reads as a year (`We met in 2024.`,
  `In 1999.`). The cause was that `Depot-12` is one hyphenated piece, and the title cue before a year accepted only a
  plain capitalized word, so `Depot-12 1998` fell to the cardinal of T-01.
- **Examples**:
  - Shipped to Depot-12 1998. → Shipped to Depot twelve nineteen ninety eight.
  - Moved to Area-51 1993 → Moved to Area fifty one nineteen ninety three
  - We met in 2024. → We met in twenty twenty four.
  - Moved to the site 1993. → Moved to the site one thousand nine hundred ninety three.
  - Moved to SCP-3966 1993. → Moved to S C P three nine six six one thousand nine hundred ninety three.

### R59: Day ranges, document-label identifiers, decimals with a letter and hyphenated prefixes

- **Decision** (owner, Proofreader flags of 2026-12-15, applying Q12 and Q11):
  - **Day ranges** after a month read "through" with an ordinal at both ends, wherever the suffix stands: a hyphen, an
    en dash or a spaced dash, the ordinal suffix on either end, on both or on neither (`December 26-29th`,
    `May 5th-7`, `January 1st – 14th`, `July 4 - 6`). The year after the range is a year (Q11: 2010 onward "twenty …").
    This replaces the "to" of the earlier day-range rows (`June 5-7`, `Jan. 1-3`, `Dec 11-12`); months and
    quantities keep "to" (R13).
  - **Document-label nouns** (the cue group `pair-label`: Addendum, Appendix, Exhibit, Interview, Experiment, Test,
    Incident, Document, Log, Entry, Report, Note, Exploration, Recovery, Procedure, Protocol) before a pair of dashed
    numbers make it an identifier read with "dash", like the singular nouns of Q12 (`Section 3-4`); a plural noun is
    still a range. The group acts only on a dashed pair, so a single number after the same noun keeps its own reading
    (`Incident 1993`, R58).
  - **A decimal and one letter** (`.0018c`, `0.5c`): the number as a decimal, a leading point read "point", and the
    letter stays the letter C.
  - **A hyphenated `pre-` or `re-` before a consonant** (`pre-printed`, `re-firing`) is the stressed prefix and the
    word, "pree printed", each with its own stress (Phonemes.En, `WordPronouncer`, a curated two-prefix list).
- **Examples**:
  - December 26-29th, 2011 → December twenty sixth through twenty ninth, twenty eleven
  - January 1st – 14th, 2012 → January first through fourteenth, twenty twelve
  - Addendum 176-1 → Addendum one seventy six dash one
  - Sections 3-4 → Sections three through four
  - a pace of .0018c → a pace of point zero zero one eight C

### R60: Underscore emphasis, a plain amount of money, a letter in prose, a lettered house number and a lower-case weekday word

- **Decision** (owner, machine review of five Gutenberg stories, 2026-12-15, applying Q33, Q25, Q7 and R5):
  - **Underscore emphasis is markup and is not spoken** (Q33). Gutenberg plain text and Markdown mark italics as
    `_word_` or `_several words_`. A leading `_` at the start of a word (after white space, an opening quote or bracket
    or a dash, and before a letter or digit) and the matching trailing `_` at the end of a word (before white space, a
    mark or the end, and after a letter, a digit or a sentence mark) are dropped, also next to punctuation and quotes
    (`‘_My_,`, `_too_-too`, `to-_night_`, `Wrong._`). A trailing marker with no leading one counts after a sentence mark
    or a closing quote (the sentence splitter cut the italics), and a leading one counts before a dash or an opening
    quote (`_—All in the Wrong._`). An underscore inside a word (`snake_case`, `MAX_VALUE`, `my_file.txt`), a double one
    (`__init__`), a lone leading one (`_private`) and the underscores of a path are not emphasis: they keep their
    identifier reading "underscore" (R14, Q2). The pair may wrap at most 300 characters.
  - **A plain amount of money is plural for every sign** (Q25): `£300`, `€300`, `¥300` and `$300` are "three hundred
    pounds", "euros", "yen" and "dollars". The singular of a compound adjective (`a £300 loan`, `a $500 application
    fee`) stays. A past participle or past-tense verb after the amount (`only £300 borrowed money`, `the other £300
    represented my keep`) is no noun, so the amount stays plain and plural, unless a determiner stands before it. The
    common irregular forms (`spent`, `paid`, `sold`, `made`, `bought`, `stolen` and the like) are rows of the
    `measure-verb` cue list, which makes the amount plain in any position.
  - **A lone capital letter in prose is a letter name**, never a Roman numeral. A lone `C`, `D`, `L` or `M` with a
    period is an outline label (`D. Methods`) only at the start of a sentence; after prose (`an unassuming D. But`,
    `and D. Harry`) it is the letter or an initial. `I`, `V` and `X` keep their readings (R5, Q7).
  - **A number with a letter before a street word is an identifier**, like a number after `Room` or `Gate` (R56):
    `221B Baker Street` is "two twenty one B Baker Street", not billions. A magnitude letter with no street word after
    it stays a magnitude (`5B dollars`).
  - **A lower-case weekday word with a period is the verb or noun** (`she sat.`, `the sun.`): `sat.`, `sun.`, `wed.`
    and the other days are weekdays in lower case only before a month or a number (`sun. 5 Mar.`). `Sat.` and `Sun.`
    keep the day.
  - The ligatures `æ` and `œ` are folded to `ae` and `oe` before the dictionary lookup (Phonemes.En), so
    `Encyclopædia`, `antennæ` and `manœuvre` are found.
- **History**: The Gutenberg italics were read "underscore carte blanche underscore" and broke the hyphenated words
  around them; the review of the stories found `£300` read "pound" before `borrowed`, `D.` read "five hundred" and
  `221B` read "billion". The marker is removed in the text preparation (rule `P-03`, idea I-02), so the rest of the
  engine never sees it; the lettered house number is rule T-08.1, the outline label rule T-12.1 and the weekday
  abbreviation rule T-10.6.
- **Examples**:
  - You have *carte blanche*. → You have carte blanche.
  - I wish to see you to-*night*, upon business. → I wish to see you to-night, upon business.
  - Set snake_case and __init__. → Set snake underscore case and underscore underscore init underscore underscore.
  - only £300 borrowed money → only three hundred pounds borrowed money
  - a £300 loan → a three hundred pound loan
  - an unassuming D. But he → an unassuming D. But he
  - 221B Baker Street → two twenty one B Baker Street
  - she sat. → she sat.
  - We met on Sat. 5 Mar. → We met on Saturday the fifth of March.

### R61: A detached "n't" is joined to its auxiliary

- **Decision** (owner, machine review of five Gutenberg stories, 2026-12-16):
  - Gutenberg plain text prints some contractions in two words, `did n’t`, `do n’t`, `would n’t`, with a straight or a
    typographic apostrophe, and sometimes wraps the line between them. A standalone `n't` or `n’t` after one of `did`,
    `do`, `does`, `is`, `are`, `was`, `were`, `has`, `have`, `had`, `could`, `would`, `should`, `must`, `might` or
    `need` (in any case) is joined to it and spoken as the one word, `didn’t`, with the apostrophe of the print and the
    case of the auxiliary. `ca n’t` is `can’t` and `wo n’t` is `won’t`.
  - A detached `n't` after any other word is left as written, and so is one that a letter follows. The text preparation
    makes the join (rule `P-04`, idea I-01); the white space between the two words holds at most one line break.
- **History**: The Gold-Bug prints `did n’t` and `would n’t` (wrapped across two lines) and `do n’t`; the negation was
  spelled by its letter names, "en ee tee".
- **Examples**:
  - I did n’t like it. → I didn’t like it.
  - “I do n’t tink noffin about it.” → “I don’t tink noffin about it.”
  - You ca n’t go and we wo n't stay. → You can’t go and we won't stay.
  - Did n’t she? → Didn’t she?
  - a cat n’t come → a cat n’t come

### R62: Readings found by the machine review of modern English

- **Decision** (machine review of modern and technical English, 2026-12-16; no new owner convention, the readings the
  existing decisions already imply, for the owner to confirm):
  - A leading-dash number of three digits, with up to three capitals, after a comma, `and` or `or` in a list that
    starts with a model designation (`737-700, -800`) is a dash suffix: `-800` is "dash eight hundred" and `-251N` is
    "dash two fifty one N", never "minus" or newtons. A negative number with no such list stays minus (rule `T-04.10`).
  - A listed compound unit (`mg/kg`, `mL/min`, `kg/dose`) says "per", and `fl oz` after a number is fluid ounces.
    `nm` is nautical miles when a distance word opens the number or its range (`from 20 to 60 nm`, `within 40 nm`).
  - A digit, `E` and three digits after `ECCN` or beside another export control code is a code, "three E zero zero
    five", not scientific notation (rule `T-17.2`).
  - `fiscal` and `quarter` are year cues (Q11): `fiscal 2026` is "fiscal twenty twenty six".
  - A weekday abbreviation with its period and a comma is a date cue (`Tues., 11/18`); two decades with a slash
    (`20s/30s`) are "twenties slash thirties"; the star of a file glob (`*.rs`) is spoken.
  - `Fwd` is "forward", `MacPorts` is "Mac Ports" and the pieces `no`, `ups` and `mac` are words in a camel-case name.
  - The Markdown reducer of the Proofreader tool removes the target of a link whose text wraps across lines or holds a
    bracket or a parenthesis, and of a reference link.
- **Examples**:
  - The kit fits the 737-700, -800 airplanes. → The kit fits the seven thirty seven dash seven hundred, dash eight
    hundred airplanes.
  - Give 5 mg/kg once daily. → Give five milligrams per kilogram once daily.
  - ECCN 3E005 → E C C N three E zero zero five
  - in fiscal 2026 → in fiscal twenty twenty six
  - Match *.rs files. → Match star dot R S files.
  - The reading fell to -132 overnight. → The reading fell to minus one hundred thirty two overnight.

### R63: Markdown table rows

- **Decision** (owner, 2026-12-16, modern-text review): a pipe is never spoken in a table. A row that starts and ends
  with a pipe (`| Name | Qty |`) is read cell by cell: the pipe between two cells is a short pause (a comma, "Name ,
  Quantity"), the pipes at the two edges of the row are silent. A ruler row (`|---|---|`, `| --- | :--: |`: only
  pipes, hyphens and alignment colons) is silent; a colon of an alignment marker stays as written because no span may
  cover a colon, and a chunk that holds only punctuation is merged into the one before it. A pipe in a sentence
  (`a|b`, `x | y`) is no table row and is read as before (rule `T-12.8`).
- **Examples**:
  - `| Item | Count |` and `| Tea | 4 |` → Item , Count / Tea , four
  - `|---|---|` → nothing

### R64: Issue and pull request numbers are read in pairs

- **Decision** (owner, 2026-12-16): a `#` number of three or more digits, and a bare number of three to six digits
  after `PR`, `issue` or `pull request`, is read as a digit and pairs, for a number of any length: four digits are two
  pairs (Q5 without its syllable test), a pair that starts with 0 is "oh" and the digit (Q8b), three digits are a digit
  and a pair (Q8), five digits a digit and two pairs. A round hundred or thousand keeps its cardinal (`#3600` is "thirty
  six hundred"), a number with a leading zero is read digit by digit, and a year-shaped `#2026` is still the year. A
  room, flight or other identifier keeps the Q5 reading (rules `T-12.1`, `T-01.7`).
- **Examples**:
  - #3617 → number thirty six seventeen
  - #3607 → number thirty six oh seven
  - #361 → number three sixty one
  - #36170 → number three sixty one seventy
  - PR 3607 → P R thirty six oh seven

### R65: Mentions

- **Decision** (owner, 2026-12-16): an at sign glued to a handle that starts with a letter or underscore is "at" and the
  handle split at its case changes and its digits: underscores, dots and hyphens are silent, a digit run is read digit
  by digit (Q8b), a lone letter is the capital letter, a run of capitals is read as an acronym, any other part as the
  code dialect reads a word. An e-mail address has text before the at sign and stays "me at site dot com"; `@5pm`
  starts with a digit and is no mention (rule `T-14.8`).
- **Examples**:
  - @j_smith42 → at J smith four two
  - @JohnSmith → at John Smith
  - @dev.ops → at dev ops
  - me@site.com → me at site dot com

### R66: The colon of a drive

- **Decision** (owner, 2026-12-16): a file path is read literally as before, and the drive is "C colon". The colon of a
  drive (a single letter that starts a word, then `:\` or `:/`, also a bare root such as `C:\` or `D:/`) and the colon
  of a web address scheme (`://`) are part of their token: the chunk-safety rule A5' lets a span cover them and the
  sentence chunker no longer cuts a chunk there. Any other colon stays a clause mark (rule `T-14.3`,
  `ChunkSafety.IsAddressColon`).
- **Examples**:
  - C:\Users\x → C colon backslash Users backslash x
  - D:/data/a.zip → D colon slash data slash a dot zip
  - C:\ → C colon backslash
  - ~/notes/a.txt → tilde slash notes slash a dot T X T

### R67: A digit glued to a word

- **Decision** (owner, 2026-12-16): a footnote digit glued to a word (`refunds1`, `fees2`, `adjusted(1)`) is read as
  written: the word and the digit as a number ("refunds one"). The reading is the one of a letter-digit token
  (`T-17.default`) and of a bracketed digit glued to a word (`T-14.3`); no rule strips the digit. A letter code with its
  number (`B12`) is read as before.
- **Examples**:
  - refunds1 → refunds one
  - fees2 → fees two
  - B12 → B twelve

### R68: Emoji are silent

- **Decision** (owner, 2026-12-16): an emoji is silent, also a zero-width-joiner sequence (`🏃‍♂️`), a skin tone, a
  variation selector, a flag and a tag sequence, and an emoji glued to a word (`work👍`) or inside one (`go😀team`):
  the emoji run is a piece of its own and is spoken as nothing, so the words around it are read alone, kept apart by one
  space, and no "unsupported" artifact is left. A key cap digit
  (`1️⃣`) is the digit "one": only its selector and enclosing mark are silent (rules `T-12.3`, `P-01`).
- **Examples**:
  - Good luck 😀 team. → Good luck team.
  - Great work👍 team. → Great work team.
  - go😀team → go team
  - Pick 1️⃣ first. → Pick one first.

### R69: Bare web addresses

- **Decision** (owner, 2026-12-16, amended by the owner in PR #146): a web address with a scheme or a leading `www.` is
  read as its domain and its path: no scheme, no `www`, no port, no query and no fragment. The subdomains stay. Each `/`
  of the path is "slash", each segment is read the way the normalizer reads that token (words, identifiers, numbers in
  pairs per Q5, a file extension after "dot": `index.html` is "index dot H T M L"), and a trailing slash is silent. An
  address with a host that has no dot (`http://localhost`), a bare domain (`example.com/help`) and an e-mail address are
  read as before. A Markdown link reads its link text only (the reducers of the review tool and the Proofreader remove
  its target) (rule `T-14.10`). The corpus rows that spell the scheme or leave out the path were relabeled to this
  reading when the current output follows R69. These rows keep their old ideal and stay known deviations, for these
  reasons: a colon after a letter (a port, `localhost:8080`, a user name) cannot be covered by a span, so it stays as
  written (ex-000195, 003001, 003032, 005331, 009117 to 009121, 009130, 009134); `https://.` has no host (ex-003005);
  the library does not reduce Markdown links, the reducers of the tools do (ex-009146, 009148, 009149); a path with
  parentheses or a percent escape has no agreed reading yet (ex-009140, 009194); and two rows differ for another
  reason, the stars read "star" where the ideal has a semicolon (ex-004109, 004139).
- **Examples**:
  - <https://github.com/demaconsulting/Speech/pull/146?tab=files> → github dot com slash demaconsulting slash Speech
    slash pull slash one forty six
  - <http://docs.example.org/a/b#top> → docs dot example dot org slash a slash b
  - www.example.com/docs/a → example dot com slash docs slash a

### R70: Ticker tags

- **Decision** (owner, 2026-12-16): a dollar sign glued to two to five capital letters is a ticker tag: the ticker is
  spelled with no "dollar". A dollar amount (`$5`) is unchanged, and a shell variable (`$HOME`, `$PATH`, `$USER` and the
  like) stays "dollar HOME" (rule `T-14.9`).
- **Examples**:
  - $AAPL → A A P L
  - $TSLA and $MSFT → T S L A and M S F T
  - $5 → five dollars

### R71: Card and account endings

- **Decision** (owner, 2026-12-16): a number of three to six digits after `ending in`, `ends in` or `last four` (also
  through a colon or the words `digits`, `is`, `are`, `the`, `of`, `card`, `account`, `number`) is read digit by digit
  with the zero rule of Q8b. Only after `ends in` is an exact thousand (`The calendar ends in 3000`) a value that keeps
  its cardinal; after `ending in` and `last four` it is digits too (`card ending in 4000` is "four zero zero zero")
  (rule `T-01.8`).
- **Examples**:
  - card ending in 4242 → card ending in four two four two
  - account ends in 0042 → account ends in zero zero four two
  - last four 1234 → last four one two three four
  - last four 4000 → last four four zero zero zero

### R72: Forecast shorthand

- **Decision** (owner, 2026-12-16): in forecast text only two things are read: a day tag, a weekday abbreviation in
  capitals after a period or at the start of a line and before an ellipsis, with an optional `NIGHT`, is the day name
  (`.THU...` "Thursday", `.SAT NIGHT...` "Saturday night"; rule `T-14.11`); and a compass abbreviation (`N`, `NE`, `SE`,
  `NNE` and so on) directly before a number that has a unit of measure after it (`SE 4 ft`, `NNE 10 to 15 kt`), or
  before `wind` or `winds`, is the direction in lower case. A flight code (`SW 1000`), `SAT` with no ellipsis and every
  other forecast word stay literal, as R24 says.
- **Examples**:
  - .THU...Sunny. → Thursday...Sunny.
  - .SAT NIGHT...Clear. → Saturday night...Clear.
  - SE 4 ft → southeast four feet
  - NNE 10 to 15 kt → north northeast ten to fifteen knots

### R73: Race and sports times, and ratings

- **Decision** (owner, 2026-12-16): an `H:MM:SS` time after a race or distance cue is a duration (rule `T-06.1`): the
  duration cue words now include `race`, `raced`, `ran`, `miles`, `mile`, `km`, `kilometers`, `5k`, `10k`, `triathlon`,
  `swam`, `rowed` and `cycled` next to `finished`, `marathon` and `took`. A clock time stays a clock time. A pair
  `N/5` or `N/10` with the numerator not above the denominator is a rating, "N out of M", when `stars`, `recommend` or
  `would ... again` follows in the sentence (rule `T-05.6`); a fraction of a thing (`3/5 of a cup`) and a date (`5/5`
  after `Due`) stay as they are.
- **Examples**:
  - 26.2 miles in 4:12:08 → ... in four hours, twelve minutes and eight seconds
  - 5/5, would sip again → five out of five, would sip again
  - 0/10 would not recommend → zero out of ten would not recommend
  - Add 3/5 of a cup, again. → Add three fifths of a cup, again.

### R74: Subparagraph markers

- **Decision** (owner, 2026-12-16): a lower-case Roman numeral of the letters i, v and x between parentheses is a
  cardinal when it is a legal subparagraph marker: a marker of two or more letters always (`(iv)` "four", `(ii)` "two");
  a single letter (`(i)`, `(v)`) only in a chain of parenthesized groups (`(a)(i)`) or after a section word
  (`paragraph (v)`), so the pronoun `(i)` and a word such as `(mix)` stay as they are. In a chain every digit group and
  every such numeral is a cardinal and a single letter is read as it is written (rules `T-10.10`, `T-14.12`).
- **Examples**:
  - (b)(5)(ii) → b five two
  - (a)(1)(iii) → a one three
  - (iv) → four
  - the pronoun (i) → unchanged

### R75: Shouted words

- **Decision** (owner, 2026-12-16): in a sentence that also has lower-case words, an all-capitals token of the shout
  list (`cues.tsv`, group `shout-word`: the ordinary words that the fallback test of I-49 would spell: two-letter words,
  words without a vowel or with three consonants in a row, words of Roman letters only) that is not on the acronym list
  is read as the word. A sentence entirely in capitals follows the older rules (`GO BIRDS` alone is "GO B I R D S"), and
  a listed acronym (`NASA`, `GAAP`, `NYSE`, `FBI`) stays as it is (rule `T-10.11`).
- **Examples**:
  - GO BIRDS and cheer loudly today. → unchanged (read as words)
  - Please say NO and then stand UP. → unchanged
  - The FBI and the NASA team won. → The F B I and the NASA team won.

### R76: Chat abbreviations

- **Decision** (owner, 2026-12-16): the common chat abbreviations that stand for one word read as that word: `ppl`
  "people", `tmrw` and `tmr` "tomorrow", `bday` "birthday", `thx` "thanks", `pls` and `plz` "please", `msg` "message",
  `b/c` "because", `w/` "with", `w/o` "without" and the like (`letter-compounds.tsv`, kind `textspeak`, which is the
  list; a capitalized form is a row of its own). The abbreviations that are letters stay spelled (`afk`, `brb`, `lol`,
  `omg`, `imo`, `btw`, `fyi`, `tbh`: `acronyms.tsv`) (rules `T-10.2`, `T-10.3`).
- **Examples**:
  - See you tmrw, ppl. → See you tomorrow, people.
  - Send a msg b/c I am out. → Send a message because I am out.
  - afk brb lol → A F K B R B L O L

### R77: A line break after a line with no closing punctuation ends the sentence

- **Decision** (owner, 2026-12-16, modern-text review): chat, log, list and table lines carry no final mark, so a line
  break ends the sentence there; a hard-wrapped paragraph must not split in the middle of a sentence. The shared
  decision is `SentenceChunker.FindLineBreaks` (the chunker used for synthesis calls it when it has no analyzer breaks,
  and `EnglishTextAnalyzer` adds its breaks to the sentence breaks, so the Proofreader and the review tool, which split
  with the analyzer, agree with the voices). A line break between two non-blank lines ends the sentence when the line
  before it does not already end in `.`, `!`, `?` or `…` (closing quotes and brackets after the mark are skipped; the
  sentence analysis decides those) and one of these holds:
  - a blank line separates the two lines;
  - the next line starts a new unit: a bullet (`-`, `*`, `+`, `•`, `–` or `>` and a space), an enumerator (`1.`, `2)`,
    `a)`), a table pipe, a Markdown heading (`#` and a space), a bracketed tag (`[INFO]`, `[09:15]`), a chat nick
    (`<ann>`), a time of day or an ISO date, or a speaker label (`Alice:`, a one-word nick in lower case);
  - the line before it is such an entry itself (a list, chat, log or table line) or a heading (at most 60 characters
    and eight words, all in capitals or in title case with a lower-case function word only between capitalized words, no
    comma, semicolon or colon, and no function or clause-starting word at its end: `Weekly Summary`, `CHAPTER I`), and
    the next line does not start in lower case (it would be the wrap of that entry).
  Nothing else splits: a short line of prose with no closing mark is a soft wrap, and a missing closing mark alone is
  no sentence end (`She went home` / `After dinner we slept` stays one sentence). A line that ends in `,`, `;` or a
  dash (or an opening bracket) splits only before a new unit. A long line followed by a lower-case line, a line that
  ends in a function word, a comma or a dash, is a soft wrap and is never split.
- **Examples**:
  - `<ann> lunch anyone` and `<raj> sure thing` on two lines → two sentences.
  - A table row `| Tea | 4 |` and the next row → one sentence each.
  - A heading `Weekly Summary` above a sentence → its own sentence.
  - `The committee reviewed every proposal that arrived during the` / `spring and then published a summary.` → one
    sentence (a soft wrap).
