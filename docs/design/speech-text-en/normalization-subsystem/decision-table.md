### DecisionTable

**Purpose**: Decide, for each piece of the text, how it is spoken. The unit is the single decision table of the
normalizer: the shape of a piece routes it to one group of ordered rules, and in that group the first rule whose cue
test matches wins. It mirrors the decision table of `data/normalization-examples/IDEAS.md` (the specification: ideas
I-01 to I-67, rule groups T-00 to T-18) one to one, so the rule that produced a reading can be found in the catalog
and a new case is a new rule there and here, a data row or a convention, never a hidden branch. The unit chooses; it
does not build words: the words come from the reading builders and the verbalizers (see *NumericReadings Design*,
*TechnicalReadings Design*, *WordReadings Design*, *DialectReadings Design* and *Verbalizers Design*).

**Data Model**: `DecisionTable` is internal, static, stateless and thread-safe. It has no tables of its own: a rule is
an `if` on a named test, and the words of every cue come from the word lists through `CueContext`. The result of a
decision is a `Reading` (declared in `Reading.cs` and owned by the *TextNormalizer Design* unit): the idea id (`I-37`)
and the rule id (`T-05.6`) that decided, the number of pieces covered, the `ReadSpan` replacements, and for an
abbreviation its role and the end of its period. A reading with no spans leaves the text as written.

*Rule blocks.* One method per group, in the order of the catalog; the id and title of each rule are the comment above
its block, so the file reads like IDEAS.md. The order of the blocks is the precedence, and the **last block of a group
is its default**, which always applies (`T-05.default`). A rule tests only cues the text itself contains, never how
common a reading is. A group that is long keeps its later rules in a private continuation method (`DashedPair` for
T-04.6 to T-04.9) that the rule handing over calls, so each method stays inside the complexity limit.

*The groups.*

- T-00 numeric date test (below); T-01 a bare digit group of three or more digits (identifier, "N hundred", military
  time, year, value or digits); T-02 the identifier reading, entered from T-01 and implemented by the technical readings
- T-03 dotted groups (version, section number, identifier, phone, clock time, date, IP address, decimal); T-04 dashed
  groups (date, identifier, phone, SSN, card and ISBN, list, score, range, minus); T-05 slash (idiom, date, old money,
  fraction, out of, ratio, score, blood pressure); T-06 colon (duration, ratio, score, citation, clock time)
- T-07 `x`, `×`, `^` and exponents; T-08 a letter or short word after a number (duration, identifier letter, ordinal,
  time, magnitude, seconds, unit); T-13 a month word that may be a plain word; T-15 currency, percent and measure,
  the plain number and the ordinal
- T-09 Roman numerals; T-10 abbreviation, initialism or word; T-11 hyphens; T-12 marks, brackets and symbols; T-14
  dialects (URL, e-mail, path, flag, hex, tag, entity, markup, prose); T-16 apostrophe s; T-17 letter-digit tokens;
  T-18 camel and Pascal case words

*Routing.* `GroupOf` maps a piece to its group. The shapes that the neighbors tell come first (a day before a month
word is T-13, a times sign between numbers or glued to a number is T-07, a vulgar fraction glyph and a currency sign
next to a number are T-15), then a glued prefix (a currency sign is T-15; `#`, `~`, `≈`, `±`, `<`, `>`, `≥`, `≤` are
T-12), then the shape of the piece: digits of three or more characters T-01, other numbers, ordinals and percents
T-15, dotted T-03, dashed T-04, slash T-05, colon T-06, times, power and scientific T-07, digits and letters T-08,
Roman T-09, word, capitals, dotted letters and compound T-10, hyphenated and a hyphen-only symbol T-11, other
symbols, emoticons, hashes and a round opening or a square bracket T-12, apostrophe s T-16, letter-digit T-17, camel
T-18, and hex, URL, e-mail, domain, path, flag, tag, entity and mixed pieces T-14. Plain punctuation belongs to no
group (-1).

*Facts.* `NumericFacts` (groups T-00 to T-08, T-13, T-15: the shapes of digit groups, the cue words before and after a
number, units, version, identifier and phone cues, year cues, slash, dash and colon pairs, months and days) and
`WordFacts` (groups T-09 to T-12 and T-14 to T-18: Roman letters that stay letters, outline labels, initials before a
name, hyphen, mark and symbol contexts, dialect shapes, apostrophe s and letter-digit tokens) are static classes of pure
tests that give a rule condition its name, so a block reads like the catalog; a fact never builds a `Reading`.
`NumericPiece` splits a number piece into its glued sign and body for the groups that start from it. A month word is a
month in any case, except that a lower-case `may` is the modal verb and never the month (`NumericFacts.IsModalMay`, R57;
`May` and `MAY` stay months, and so does every other month in any case): the fact sits in `IsMonthName` and in the two
direct calendar lookups of the date cue and of the meridiem period, not in the data table, which still lists `may`. The
title cue before a four-digit year (`IsTitleBefore`) accepts a capitalized word and a numbered place name (a name word
of three letters or more, a hyphen and digits: `Site-19`, `Area-51`; R58), so `Moved to Site-19 1993.` reads a year; an
all-capital code, a one-letter head and a lower-case word are no title.

*The numeric date test T-00.* Three digit groups joined by one separator (`.`, `/`, `-` or an en dash) are a date or
they are not, and one test serves T-03.6, T-04.1 and T-05.2 so dotted, slashed and dashed dates agree. A leading sign,
a dotted year-first shape (a version), a four-digit year that starts with 0 unless the groups are slashed, or a shape
that is not three groups is no date (T-00.4, a reading that changes nothing, so the caller reads the numbers as
written). A year-first shape (`yyyy-mm-dd`) with a valid month and day is month, day, year (T-00.1). With the year
last (four digits, or two digits when both other groups are zero-padded or the separator is a slash) the *primary
order* is tried first (day first for `.`, otherwise the order of `CueContext.DateOrder`, month first by default), even
for a day the month lacks (`2/30/2026`) (T-00.2); if only the other order is valid it is read (T-00.3: `12.25.2024`,
`25/12/2024`); otherwise the numbers are spoken with the separator named (T-00.5, idea I-66). A slashed or dashed date
that is valid in both orders with different numbers is read in the primary order and counted as ambiguous.

*Counts.* A reading is marked `Ambiguous` when a rule settled it by a default although another reading was possible (a
date valid in both orders, a bare number a year cue would read as a year, a pair such as `3/4` that is a fraction and
also a day and a month, an abbreviation whose context is inconclusive) and `Fallback` when a numeric shape is left as
written or read digit by digit because of a size limit or because it is unreadable (a digit group of more than 15
digits, an ordinal, amount or percent too large or malformed to say, a plain number no rule can read);
`TextNormalizer` adds them up (see *TextNormalizer Design*).

*Known deviations.* Where the code differs from IDEAS.md the rule block says so in a comment, and three rules are not
implemented (T-07.2, T-11.4 and T-15.1); the corpus rows that differ are listed in
`data/normalization-examples/known-deviations.tsv`.

**Key Methods**:

- **Decide(cue, index)**: the entry point for the piece at `index`. A phone number written as several pieces, a number
  with a suffix glued to it that its own group does not know (a power, per mille, degree marks, counted units, old
  money, an abbreviated year, a range with a unit, a vanity number), a currency code beside its amount, a number
  restated in brackets and digit groups no other rule knows are read as a whole first (each is recorded under the rule
  of the group it belongs to, such as T-04.3, T-07.7, T-08.8 or T-15.4). Otherwise the group of `GroupOf` decides
  and `NumericReadings.CompleteQuantity` takes in the percent sign, currency, unit or meridiem that follows a number
  reading. A piece no group claims is left as written with `T-10.default` and idea I-08. A null context throws
  `ArgumentNullException`
- **GroupOf(cue, index)**: the routing above; the group number 1 or 3 to 18, or -1. Group T-02 is entered from T-01 and
  group T-00 from T-03, T-04 and T-05
- **NumericDate(cue, index)**: the date test T-00, internal so the three groups and the tests share it. It returns a
  date (rules T-00.1 to T-00.3, idea I-25), the numbers with the separator spoken (T-00.5, I-66; a group of more than 15
  digits is left as written and counted as a fallback) or a reading that changes nothing (T-00.4)
- **Roman**, **AbbreviationOrWord**, **Hyphens**, **MarksAndSymbols**, **Dialect**, **ApostropheS**, **LetterDigit**
  and **CamelCase** (internal): the word groups T-09, T-10, T-11, T-12, T-14, T-16, T-17 and T-18, internal so that the
  tests can reach each group without routing. The numeric groups are private and reached through `Decide`

**Error Handling**: a null context throws `ArgumentNullException`. No other input fails: a rule that cannot read its
shape falls to the default of its group, which leaves the text as written and counts a fallback where a numeric shape
was not read.

**Dependencies**: `CueContext` (every cue test and the date order), `SpanClassifier` (`Piece` and `PieceShape`),
`NormalizationData` (the word lists and their record types, read through the context), `NormalizationAlignment` (the
`NormalizationKind` of a span), `Verbalizers` (the numbers and letters a rule speaks directly), and the four reading
builders `NumericReadings`, `TechnicalReadings`, `WordReadings` and `DialectReadings`, which build the words of a rule.
The shared values `Reading` and `ReadSpan` (declared in `Reading.cs`, owned by `TextNormalizer`), the `DateFieldOrder`
carried by the context and the `ChunkSafety` rule are used here and by the builders, but are not modelled as a
dependency. Some reading builders also call a few pure facts of this unit (`WordReadings` uses
`NumericFacts.IsMonthName` and `WordFacts` tests); the model leaves that call back out so the dependencies stay
acyclic.

**Callers**: `TextNormalizer` (one `Decide` per undirected piece) and the tests.
