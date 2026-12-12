# Normalization conventions

These are the owner's decisions (2026-12-11) on how written English is turned into the words a careful American
reader would say aloud, so the voice never has to guess. They settle the questions the labeling of
`examples.tsv` raised and are the specification seed for the rewrite of the normalizer: a label in the `ideal`
column follows them, and the `basis` column names the decision that set or changed a label (for example
`convention:Q5`). The number of a decision (`Q1` to `Q35`) is stable and never reused.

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
  - 90210-1234 → nine zero two one zero dash one two three four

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
  cardinals with no "and".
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
  group or value.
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
