### AlphanumericTokenRecognizer

**Purpose**: Decide whether one token is an identifier or name that mixes letters and digits and say how each
part is spoken, so that `A4` is read `A four` (not the article `A` and a number) and `COVID-19` is read
`COVID nineteen` (not a pause and `one nine`). It serves two shapes that no other rule reads: an identifier of
capital letters and digits, and a name joined to a number by a hyphen. It also holds the strict Roman numeral reading
(see *Roman numeral* below).

**Data Model**: both methods return the spans (`NumericSpan`: start, length, spoken text, kind) of one token in
text order, or `null`; every span indexes the text (`tokenStart` plus the offset in the token).

- **Identifier** (`A4`, `B12`, `H2O`, `R2D2`, `MP3`, `RTX4090`): a token of two to twelve ASCII characters that
  starts with a capital letter and alternates runs of one to three capital letters and one to four digits, with
  at least one digit run. Each letter run is one `Initialism` span with the letters separated by single spaces
  (`M P`); each digit run is one `Number` span, read as a cardinal when it has at most three digits and no
  leading zero (`B12` gives `B twelve`, `A100` gives `A one hundred`), in year style when it has four digits and
  no leading zero (`RTX4090` gives `R T X forty ninety`, `M1911` gives `M nineteen eleven`: the reading of
  `NumberVerbalizer.YearStyle`, one implementation with the year reading, so `A2000` is `A two thousand` and
  `B3008` is `B three thousand eight`) and digit by digit otherwise (a leading zero: `A007` gives
  `A zero zero seven`). A word of four or more capital letters
  before digits (`COVID19`) is not an identifier
- **Hyphenated name** (`SCP-184`, `F-16`, `COVID-19`, `Catch-22`, `Boeing-737`): ASCII letters, a hyphen and one to
  three ASCII digits (one to four after one to three capitals), at most 16 characters in all. The hyphen and the digits
  get one `Number` span read by the identifier convention (a cardinal for up to three digits without a leading zero,
  year style for four digits, digit by digit with a leading zero), so the name and the number are two words: neither one
  hyphenated compound (which ran the letters into the number, `S-C-P-one`) nor a pause. One to three capitals are an
  identifier's letter run and get a spelled `Initialism` span (`SCP-184` is `S C P one hundred eighty four`, `A-1` is
  `A one`, not the article; `SCP-049` is `S C P zero four nine`; `SCP-2639` is `S C P twenty six thirty nine`,
  `SCP-4715` `forty seven fifteen`, `SCP-2000` `two thousand`, `SCP-3008` `three thousand eight`, `SCP-1001`
  `ten oh one`, `SCP-1900` `nineteen hundred`: the four digits are read as a year is, the way a person says such a
  number, while a group of three digits stays a cardinal and a leading zero stays digit by digit); any other name
  (`COVID`, `Catch`) is left as written (`COVID nineteen`). After spelled capitals and their number, more hyphenated
  groups may follow, each digits, one to three capitals or an identifier (`SCP-093-T2` is `S C P zero nine three T two`,
  `SCP-093-EX` ends `E X`); the first span of each group covers its hyphen, so no hyphen is left between a letter and a
  spoken group. A hyphen between two digits (a group that starts with a digit after a group that ends with one:
  `SCP-049-2`, `SCP-035-04`, `MK-12-3`, `ID-123-45`, `SCP-093-T2-5`) is the word `dash`, a `Symbol` span over the hyphen
  alone, and the digits of the group are their own `Number` span, so `SCP-049-2` is `S C P zero four nine dash two` and
  every prefix shape reads the same way as the bare `049-2` of *NumericExpressionRecognizer Design*; the hyphen between
  the name and its number and before a letter group (`SCP-093-T2`, `SCP-049-2-A`) is still not spoken. The name before
  the hyphen may itself be an identifier of letters and digits (`O5-2`, `B12-3`, `MK12-3-4`): its letter and digit runs
  are spoken as for an identifier, every later group must be digits, and the hyphen after its last digit is the word
  `dash` (`O5-2` is `O five dash two`, like `SCP-049-2`); a later group of letters or an identifier (`R2-D2`,
  `A4-sized`, `MP3-player`) leaves the whole token to the other rules, as before, and so do groups of digits with no
  letters before them (`5-10`, `1990-1995`, `555-1234`, `12-year-old`). A later group that is a canonical Roman numeral
  of two or more letters with a value of 2 to 39 after a group that ends with a digit (`SCP-045-IV`, `ID-123-IX`,
  `MK-12-3-IV`) is the word `dash` (a `Symbol` span over the hyphen) and the cardinal of the numeral (a `Number`
  span), so `SCP-045-IV` is `S C P zero four five dash four`, consistent with the digit groups and with `AR-II`; a
  single letter (`SCP-045-I`), a value above 39 (`SCP-045-XL`), a non-canonical form (`SCP-045-IIII`) and a group after
  a letter group keep their reading
- **Possessive** (`SCP-093's`, `B12's`): an `'s` (straight or typographic apostrophe) at the end of either shape is
  not covered; it stays as written after the last spoken word (`zero nine three's`), which the phonemizer reads as the
  possessive of that word (*three's*), not as the letter `S`
- **Prefixed form** (`pre-SCP-035`, `post-SCP-4715`, `pre-WW2`, `anti-A-1`): a prefix of one to eight ASCII letters with
  at least one lower-case letter (so `pre`, `Pre` and `iPhone`, but not the `T` of `T-SQL` or `PRE`), a hyphen and a
  tail that is an identifier or a hyphenated number whose name is spelled capitals. The prefix is not covered: it stays
  as written and is a word of its own. The spans are those of the tail, the first one widened to cover the hyphen after
  the prefix (as the later groups of a hyphenated name do), so `pre-SCP-035` is `pre S C P zero three five` and no
  hyphen is left for the phonemizer to read as a dash with a pause. A tail whose name is not spelled capitals
  (`pre-COVID-19`, `pre-Catch-22`) and a lower-case tail are left to the other rules

- **Roman numeral** (`TryReadRomanNumeral`, `IsRomanDesignator`, `IsRegnalName`, `IsRegnalTitle`,
  `RecognizeHyphenatedRoman`): a numeral of capitals in its canonical form only - a tens group (`X`, `XX`, `XXX`, and
  for the overload with a maximum `XL`, `L`, `LX`, `LXX`, `LXXX`, `XC`) and one of `I`, `II`, `III`, `IV`, `V`, `VI`,
  `VII`, `VIII` or `IX` - so its value is 1 to 39 (`XXXIX`) by default and up to the given maximum (at most 99, used for
  `Super Bowl` and the narrative designators) with it. Nothing else is a numeral: not lower or mixed case, not a
  non-canonical order (`IIII`, `VX`,
  `IXX`), not a value above the maximum (`XL`, `LVII` by default), and so not a word or an initialism that only has
  numeral letters (`MIX`, `DID`, `MI`, `DC`, `CD`, `MD`, `CV`, `LCD`; `CIVIL` and `LIVID` also have other letters). A
  designator is one of the singular nouns in any letter case that number a member of a series. The **narrative
  designators** (`chapter`, `part`, `volume`, `act`, `scene`, `book`, `section`, `appendix`, `article`, `title`: the
  divisions of a written work or of a body of law) take a numeral up to 99 (`Chapter XLII`), because a book has more
  than 39 chapters and `XL` to `XCIX` are not otherwise ambiguous after such a noun; the **technical designators**
  (`class`, `level`, `type`, `phase`, `stage`, `tier`, `grade`, `category`, `mark`) keep the maximum of 39, where `XL`
  and `LI` collide with sizes and codes (`Size XL`). `RomanDesignatorMaximum` gives the maximum (0 for any other word).
  Both lists are closed by necessity: a numeral that no listed noun introduces (`an IV drip`, `MIX`, `Rocky II`) is
  not read, and the owner decision is that a Roman numeral is converted only in a clear context. A **regnal name** is
  one of about sixty given names of rulers (Henry,
  Edward, Richard, John, William, George, Charles, James, Elizabeth, Mary, Louis, Philip, Francis, Peter, Catherine,
  Paul, Pius, Leo, Gregory, Wilhelm, Ivan, Ramesses, ...) and a **regnal title** one of `King`, `Queen`, `Pope`,
  `Emperor`, `Empress`, `Tsar`, `Czar`, `Sultan`, `Shah`, `Pharaoh`, `Kaiser`, each a capitalized word (any case after
  the first letter). Both are closed lists by necessity (a regnal name is a finite historical fact, and the same words
  name people and series everywhere else); names whose only numeral is a sequel or a brand (`Victoria II`) or a person
  (`Malcolm X`) are deliberately not on the list. The unit only reads the numeral and knows the classes of words;
  whether a numeral stands after a designator, a ruler's name or a title is decided by `TextNormalizer`. A **hyphenated
  Roman name** (`AR-II`, `MK-IV`, `SU-XXVII`, with an optional possessive `'s` left as written) is one to three capitals
  of which at least one is not a numeral letter (so `CD-II` and `X-II` are left), a hyphen and a canonical numeral of
  two or more letters with a value of 2 to 39: the spelled `Initialism` span of the letters, then a `Number` span from
  the hyphen over the numeral, read as the cardinal (`AR-II` is `A R two`); a single letter, a value above 39 or lower
  case is left to the other rules

**Key Methods**:

- **RecognizeIdentifier(token, tokenStart)**: a first pass checks that the token is alternating runs within
  the limits; a second pass builds one span per run
- **RecognizeHyphenatedNumber(token, tokenStart)**: splits at the first hyphen, checks the letters before it
  and the digits after it, and returns the spelled span of one to three capitals (if they are) and the span of the
  hyphen and the digits
- **RecognizeHyphenatedRoman(token, tokenStart)**: the same split for a Roman numeral after the hyphen: the name
  must be capitals with a letter that is not a numeral letter, the numeral two or more letters of value 2 to 39
- **TryReadRomanNumeral(token, out value)** and **TryReadRomanNumeral(token, maxValue, out value)**: compare the token
  with the ten tens groups and the nine unit numerals and accept a value up to the maximum (39 for the first form);
  **IsRomanDesignator(word)**, **RomanDesignatorMaximum(word)** (99 for the narrative designators, 39 for the technical
  ones, 0 otherwise), **IsRegnalName(word)** and **IsRegnalTitle(word)**: whole-word comparisons with the
  closed lists, the last two requiring a capital first letter
- **RecognizePrefixed(token, tokenStart)**: checks the prefix (through `AcronymRecognizer.IsPrefix`) and a capital
  first letter of the tail, reads the tail with the two methods above (the first must give a spelled span), and
  widens the first span of the tail to cover the hyphen

**Error Handling**: none. A token of any content is simply not recognized: lower case, a leading digit, a
single letter, digits only, more than four digits in a run, an over-long token and every other shape return
`null`. Each character is visited a constant number of times, so the work is linear in the (limited) token
length.

**Dependencies**: `NumberVerbalizer` (cardinal and digit-by-digit words), `NumericSpan` and `NormalizationKind`
of the same subsystem.

**Callers**: `TextNormalizer` (rule 4a for a numeral after a designator, rule 4b, after the abbreviation and acronym
lexicons so that an entry of either wins), and the tests.
