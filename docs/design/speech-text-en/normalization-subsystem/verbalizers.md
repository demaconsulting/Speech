### Verbalizers

**Purpose**: Speak numbers, letters and separators in English words for every reading of the normalizer. The unit
answers one question for text whose shape a reading has already tested: what are the words. It never looks at the
context and never decides which reading a text gets (that is the decision table, see *DecisionTable Design*), so one
rule (the zero rule, the year rule) has exactly one implementation however many readings use it. Besides the number
words it owns the letter spelling, the separator names, the splitting of a spoken value into spelled and word parts,
the sentence-initial capital and the syllable arithmetic of list L-22. The ideas are I-59 to I-66 and the capital of
I-67 of `data/normalization-examples/IDEAS.md`.

**Data Model**: `Verbalizers` is an `internal static` class. It holds only read-only word tables and constants, so it is
stateless and thread-safe.

*The spoken style*: every method reads **ASCII digits only** (`0` to `9`, never `char.IsDigit`, which accepts other
scripts) and returns **lower-case words separated by single spaces**, with no hyphen, no digit and no `and` inside a
cardinal (`one hundred one`, `twenty four`). The only capitals are those of `Letters` and `CapitalizeFirst`. No
method uses a culture-sensitive operation, so the current culture can never change a result.

*The limits* are named constants. A reading tests them before it calls, so a call outside them is a defect of the
caller and throws:

- `MaxCardinalDigits` = 15: significant digits (leading zeros do not count) of a cardinal, ordinal or year-like
  reading when the number is not written with separators (999 trillion)
- `MaxWrittenDigits` = 21: the limit a reading passes for a number written with thousands separators or as an
  ordinal (999 quintillion, the largest scale word)
- `MaxSpelledDigits` = 64: the most digits read one by one
- `MaxFractionDigits` = 32: the most digits read after a decimal point
- `MaxSpokenLength` = 1,024: the documented upper bound of any spoken value, in characters. The worst case of every
  method stays below it; the normalizer leaves a numeric span that would exceed it as written

*The vocabulary* is a closed set: the words of 0 to 19, the tens `twenty` to `ninety`, the scale words `thousand` to
`quintillion`, `hundred`, `oh`, `point`, the plural decade words (`tens` to `nineties`, `hundreds`, `thousands`) and the
ordinal words. `IsNumberWord` tells whether a word belongs to the spoken-number part of it.

**Key Methods** (all `internal static`):

- **Cardinal(digits, maxDigits)** and **Cardinal(value)**: groups of three digits from the right, each non-zero group as
  hundreds and a part below 100, then its scale word; empty groups are skipped; zero is `zero`
  (`one thousand two hundred thirty four`). The `long` overload takes a non-negative value
- **Ordinal(digits, maxDigits)**: the cardinal with its last word turned into its ordinal word: `first`, `second`,
  `third`, `fifth`, `eighth`, `ninth`, `twelfth`, a word ending in `y` takes `ieth`, any other takes `th`
  (`twenty third`, `one hundredth`, `zeroth`). A leading zero is ignored (`01st` is `first`)
- **Digits(digits, leadingZeroIsOh)**: the digits one at a time with the **one zero rule**: a single zero among other
  digits is `oh`; a zero that starts the number (unless `leadingZeroIsOh`, for the start of a phone group), a repeated
  zero and a lone zero are `zero` (`nine oh two one oh`, `three zero zero seven`, `zero`)
- **Grouped(digits)**: two digits are a pair, three a digit and a pair (`one twenty eight`), four two pairs
  (`twelve thirty four`); a round hundred is `fifteen hundred` and a round thousand its cardinal. A pair starting with
  zero is `oh` and the digit, `00` is `zero zero`
- **FourDigitIdentifier(digits)**: exactly four digits, two pairs when neither pair starts with 0 and the pairs say no
  more syllables than the digits one by one (ties go to pairs), otherwise the digits one by one (`forty ninety`, but
  `two oh four eight`)
- **Year(digits)**: four digits are two pairs (`nineteen oh five`, `twenty ten`, `nineteen hundred`) except a value
  below 1000, a whole thousand and 2001 to 2009 and the like from 2000 up, which are their cardinal
  (`two thousand five`); three digits are a digit and a pair; one or two digits are an abbreviated year (`oh five`,
  `twenty six`)
- **Decade(digits)**: the plural decade words without the `s` of the source: two digits ending in zero
  (`nineties`), four digits ending in zero from 1000 to 2099 (`nineteen nineties`, `nineteen hundreds`,
  `two thousands`); anything else throws
- **Decimal(integer, fraction, separator, leadingPointOnly)**: the integer part (a missing one is `zero` unless
  `leadingPointOnly`; more than one digit with a leading zero is read digit by digit), the separator word (`point`, or
  `comma` for `3,14`) and each fraction digit with zeros kept (`three point one four`). **BattingAverage(fraction)** is
  `point` and the cardinal of the digits (`point three hundred`)
- **Fraction(numerator, denominator, data, mixed)**: named when the numerator is 1 to 19 and the denominator is on the
  list of named denominators (`three quarters`, `one half`; `a half` and `a quarter` after a whole number),
  otherwise `N over M` (`twenty two over seven`)
- **Currency(currency, whole, cents)**: the major unit singular for exactly one, then the minor unit by the form of the
  currency: `and-cents` (`five dollars and fifty cents`), `short` (`five pounds fifty`, `five pounds oh five`), none
  and old money (the major unit only). `00` cents are none; a zero whole amount speaks the minor unit alone
- **Unit(unit, amount, attributive)**: the singular name for exactly the written amount `1` or before a noun, the
  plural otherwise (`1.0` and `0` are plural)
- **Letters(letters)**: ASCII letters as upper-case letters separated by single spaces (`F B I`), the shape of a
  spelled span; anything else throws
- **Separator(char, dialect, data)**: the spoken name of a separator from the separator table by dialect, or null
- **SplitLetterRuns(source, spoken)**: splits a replacement that mixes words with spelled letters (`Q and A` for
  `Q&A`, `five P M` for `5pm`) into parts (offset in the source, length, spoken, spelled): each run of single capital
  letters becomes a spelled part over the same number of source characters, and the words between runs become word
  parts over the source between them, so a letter name is never read as a word (the letter `A` is not the article).
  The result is null when the replacement has no letter run, is one run only, or the runs cannot be found in the source
  in order (case-insensitively, one source character per letter)
- **CapitalizeFirst(spoken)**: upper-cases the first letter after any padding and leaves the rest; the same instance
  when there is nothing to change (I-67)
- **Syllables(words)**: the syllables of spoken number words by L-22: one per word except `zero`, `seven`, the teens
  from `thirteen`, the tens words, `hundred`, `thousand`, `million`, `billion` and `trillion` (two) and `eleven`
  (three); the sum.
  `FourDigitIdentifier` uses it. **IsNumberWord(word)** and **ParseSmall(digits)** (up to four validated digits) are
  small helpers of the readings

**Error Handling**: the unit validates and never guesses. An empty span, a character other than `0` to `9`, a value
beyond a documented limit, a year or decade or grouped reading of the wrong shape, an empty or over-long fraction and
letters that are not ASCII letters throw `ArgumentException`; a negative whole number, numerator or a denominator
below 1 throws `ArgumentOutOfRangeException`; a null word list, currency, unit or spoken text throws
`ArgumentNullException`. None of these happens when a reading calls the unit, because the reading has tested the shape
and the limits first, so an exception here is a defect of the caller and never caused by the text being normalized.
Nothing is caught and nothing is logged.

**Dependencies**: `NormalizationData` (the named denominators, the separator names, and the `CurrencyInfo`, `UnitInfo`
and `SeparatorDialect` types). No other unit and no OTS item.

**Callers**: `NumericReadings`, `TechnicalReadings`, `WordReadings` and `DialectReadings` (every spoken value), the
decision table and its numeric facts (the readings it builds directly and the digit limits), `TextNormalizer` (letter
spelling for a directive, letter-run splitting, the sentence capital and the size limits) and the tests.
