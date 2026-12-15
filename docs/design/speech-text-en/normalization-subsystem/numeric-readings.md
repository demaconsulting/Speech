### NumericReadings

**Purpose**: Build the words and the spans of the numeric readings that the decision table picks: times and values,
and quantities such as money, fractions, percentages, magnitudes, durations, powers and units. The unit answers "how
is this number said?" for rules that have already decided what the number is; whether a piece is one of these things
is the decision table's question and is never asked here (see *DecisionTable Design*). It keeps the number readings in
one place so that "five thirty", "fifteen hundred" and "five and three quarters" are said the same way wherever a rule
needs them.

**Data Model**: `NumericReadings` is internal, static, stateless and thread-safe. A *word reading* takes the digit
groups of a piece as text and returns the spoken words as a string; a *span reading* takes the `CueContext` and the
index of a piece and returns a `Reading` (declared in `Reading.cs`, owned by the *TextNormalizer Design* unit) whose
`ReadSpan` replacements lie inside the pieces it covers, or a `Try` method that returns whether the pieces are such a
number. The numbers themselves are said by `Verbalizers`; this unit chooses between a cardinal, an ordinal, a year, a
pair or digits one by one. The fixed facts are constants: the vulgar fraction glyphs and their numerators and
denominators, the superscript digits and the most spaced digit groups that are scanned after the first
(`MaxSpacedGroups` = 6, so the scan is bounded per piece). Money names, fraction denominators, units, magnitudes,
months, zones and symbols are rows of the word lists (see *NormalizationData Design*).

*Times and values.*

- Times: a military time `hhmm` (valid for an hour 0 to 24 and a minute 0 to 59: `0000` is "midnight", a round hour
  is "hundred", a leading zero of the hour is read one by one); a compact clock before a meridiem (`500 PM`); `h.mm`
  (a single zero as "oh", "o'clock" up to 12 and "hundred" after); `h:mm` and `h:mm:ss` (midnight, "o'clock", the
  seconds as "and ss seconds" and a zero seconds dropped); a time glued to its meridiem, `Z` or zone (`5:30PM`,
  `18:03Z`); a duration as counted units, zero units dropped and the last joined by "and" (`1d 4h 2m`, `1h30m`,
  `5:30:15` after a duration cue)
- Values: a whole number as a cardinal, or digit by digit with a leading zero or beyond 15 digits; a written amount
  with thousands separators up to 21 digits; a decimal with the whole part (zero when missing), "point" and every
  fraction digit with its zeros, a fraction of more than 15 digits read like an identifier; groups no other rule knows
  (spaced groups of three, underscore groups, comma groups that are no thousands, a number with a comma after a
  decimal point)
- Ranges and pairs: a pair is a range by its endpoints (a descending pair too; a leading zero makes it none and a year
  with a shorthand end such as `1995-97` needs a larger end); a pair is read with its connector ("to", "through",
  "and", "minus"), years as years and a contiguous set (pages) as identifiers; single digits joined by dashes are a
  list; a month range, an ordinal range, a percent range, a range with a unit, an en or em dash range

*Quantities.*

- Fractions: named when the denominator is on the denominator list and the numerator is below 20 (or the denominator is
  32 or more), a numerator with a leading zero digit by digit, otherwise "over"; a vulgar glyph or fraction slash alone
  or after a whole number ("and"); a fraction with a plural suffix (`3/4s`)
- Money: dollars and cents, the short pound and euro form, a decimal with the currency name when there are more than two
  decimals or no minor unit, a range that says the currency once, a currency code or sign word beside its amount, a
  sign before the number (`£ 4`), old British money (`26s. 4d.`, `2/6`) and a price with no sign after a price word
- Percent and magnitude: percent and per mille, a magnitude suffix or word (`10K`, `1.5k` "fifteen hundred", `2.7M`),
  a range of percentages that says "percent" once
- Powers and scales: a caret, glyph or letter power, scientific notation, a times or by between sizes
  (`8.5x11`), degree, minute and second marks, a compass letter after them, feet and inches (`5′10″`, "five foot ten")
- Plurals and amounts: a plural number (`1990s` "nineteen nineties", `5s` "fives"), a size side, a counted unit,
  singular for exactly one

*Completing a quantity.* After a number reading, `CompleteQuantity` takes the piece that follows into the same
reading when it completes the quantity: a percent sign (modulo between two numbers), "per cent" written out, a
currency sign or code, a listed unit symbol (also after a magnitude word) or the meridiem of a time, the period of an
abbreviation included unless it ends the sentence. The reading then covers two or more pieces.

*Span invariants.* A span lies inside whitespace-free text. A number and the word after it are always two spans, one
per piece, so no span holds white space; a gap that is not a plain space stays as written between them. A silent
part (the brackets of a restated number, a currency sign before its number) is a `Dropped` span. A shape the unit
cannot say within its limits is left as written and the reading is marked `Fallback`: a date group, a currency amount
or a whole part of more than 15 digits, or a percent or amount that is no plain number.

**Key Methods**:

- **IsMilitaryTime**, **MilitaryTime**, **CompactClock**, **ClockTime**, **Clock**, **Duration**: the time words above
- **Value**, **Decimal**, **Amount**, **PluralNumber**, **NumberPair**, **NumberList**, **IsRange**,
  **IsShorthandYearEnd**: the value and range words
- **Fraction**, **Money**, **Magnitude**, **Power**, **Scientific**, **Side**: the quantity words
- **Date**, **Literal**: the span readings the numeric date test uses for a date (month day year, or day first with
  "the" and "of", idea I-25) and for three numbers with their separators spoken (idea I-66)
- **TryCurrencyCode**, **TryRestated** (the spoken form before the brackets ends at a word boundary: white space, the
  start of the text or an opening bracket or quote), **TryGroups**, **TryMixed**, **TryOldMoney**, **TryRangeUnit** (a
  range with a unit, a times sign or a meridiem; a bare number, a hyphen, a number and a code letter is an identifier
  read by `DialectReadings.Hyphenated`, R56), **TryFractionSuffix**, **TryPrefixedUnit**: the whole-piece readings the
  decision table tries before the group of a piece decides
- **CompleteQuantity**, **AttachMeridiem**, **AttachMeasure**, **PercentReading**, **CurrencyAmount**,
  **DayFirstDate**: the span readings of groups T-13 and T-15 and the completion above

**Error Handling**: the unit throws no exception of its own: a method that cannot read its shape returns `false`,
`null` or a reading that changes nothing, and a size limit leaves the text as written and marks the reading `Fallback`.
The word readings assume the digits their caller has already checked (a method documented for four digits is not
validated for another length).

**Dependencies**: `CueContext` (the pieces and the cue words), `SpanClassifier` (`Piece` and `PieceShape`),
`NormalizationData` (money, denominators, units, magnitudes, months, zones, symbols and idioms),
`NormalizationAlignment`
(the `NormalizationKind` of a span), `Verbalizers` (cardinals, ordinals, years, digits and separators),
`TechnicalReadings` (identifier digits for a contiguous set, a phone group or a vanity code) and `WordReadings` (the
role of the period of a meridiem). The shared values `Reading` and `ReadSpan` are declared in `Reading.cs` and owned by
`TextNormalizer`, and the facts of `NumericFacts` are the pure tests that the decision table passes in the cue context;
neither is modelled as a dependency.

**Callers**: `DecisionTable` (every numeric group, `CompleteQuantity` after every group, the numeric date test),
`DialectReadings` (numbers inside code-like tokens, hyphenated parts and glued symbols), `NumericFacts` (some readings
as a test of shape, such as the abbreviated year and the vulgar fraction) and the tests.
