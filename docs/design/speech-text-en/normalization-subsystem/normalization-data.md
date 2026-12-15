### NormalizationData

**Purpose**: Hold the word lists of the English normalizer as immutable, strictly validated, indexed data: the
abbreviations, acronyms, units, currencies, cue words and the other 18 lists (the data lists of
`data/normalization-examples/IDEAS.md`; list L-22, the syllable counts, is code in *Verbalizers Design*). The lists are
data, not code: **adding an acronym, an abbreviation, a unit or a cue word is a row in a table and needs no code
change**, and a defective edit fails the first test that loads the data with `file:line: reason`. The unit decides
nothing about text; it answers lookups for the readings, the cue context and the clitic classifier.

**Data Model**:

*The table files.* There are 22 tab-separated tables, embedded from
`src/DemaConsulting.Speech.Text.En/Resources/normalization/`
under the manifest names `DemaConsulting.Speech.Text.En.Resources.normalization.<file>.tsv`, which the project file sets
with a `LogicalName` pattern for the whole folder. `NormalizationData.TableNames` lists the 22 file names and a test
compares it with the embedded resources, so a new table without a loader (or a loader without its table) fails. A table
is UTF-8 **without a byte-order mark** and with **LF** line ends, and the reader is strict (`DataTable.Read`):

- a line that is empty, is exactly `#` or starts with `# ` is a comment and ignored (so a row may start with a `#`
  symbol); the first other line is the header and must equal the column list of the table exactly
- every row has exactly as many tab-separated cells as the header; no cell has leading or trailing white space; no cell
  is empty unless its column is declared optional; there is no carriage return, no byte-order mark or zero-width
  no-break space and no control character other than the tab
- the loader reads each resource through a strict UTF-8 decoder that does not detect a byte-order mark, so a BOM reaches
  the reader and is reported, and invalid UTF-8 is an error of the file

*The spoken-text grammar* is shared by every `spoken` column (`DataRow.Words`): one or more words of ASCII letters,
apostrophes and hyphens separated by single spaces, with no digit, no other character and no edge space (`jay-son`,
`o'clock`, `I triple E`). A silent emoticon is the one empty spoken cell. A *letter sequence* (`DataRow.Letters`, the
`SpelledGrammar` of *NormalizationAlignment Design*) is single capital letters separated by single spaces (`F B I`). An
enumeration cell is the kebab-case name of a member (`ext-letters` for `ExtLetters`) and an unknown value is rejected
with the list of the valid ones; a yes/no cell is `yes` or `no`.

*The tables* (columns; case rule of the lookup; the rules the loader enforces besides the grammar and the unique key):

- `acronyms.tsv` (L-01, L-02, L-15): `form, spoken, mode, ambiguous, case`; mode `word`, `letters` or `form`; case
  `exact` or `any`. Letters mode needs a letter sequence; word mode must be spoken as the form (only the case may
  differ)
- `letter-compounds.tsv` (L-03): `form, spoken, kind` (`compound`, `textspeak`, `hyphen`, `state`); a `hyphen` row is an
  established compound of a letter and a word (`T-shirt`) that keeps its hyphen, matched in every case, also with a
  plural or possessive `s`; a `state` row is a switch-state word in capitals (`ON`, `OFF`, `YES`) that a slash pair
  reads as the word, matched in capitals only
- `abbreviations.tsv` (L-04): `form, spoken, class, default, guard, note`; class `prefix`, `suffix`, `free`, `word`,
  `place`; guard `-` or the kebab-case conditions `next-cap`, `next-digit`, `prev-not-number`, `next-date`,
  `prev-number`, `next-number`, `prev-word` joined by `+`; the note is optional. The key is form, spoken and class, and
  **every form has exactly one default reading**
- `units.tsv` (L-05): `symbol, singular, plural, family, letter-cue`; the symbol is one token; the cue is `-` or a cue
  group that selects this reading of a letter-like symbol; the key is symbol and cue
- `currencies.tsv` (L-06): `sign, code, major-singular, major-plural, minor-singular, minor-plural, form`; sign, code
  and the minor names are optional; form `and-cents`, `short`, `none` or `old`. A row needs a sign or a code, a code is
  three capital ASCII letters, and `and-cents` and `short` need both minor names; signs and codes share one key space
- `symbols.tsv` (L-07): `symbol, context, spoken`; context `any`, `operand`, `before-number`, `after-number`,
  `before-word`, `alone`, `code`, `prose`; the symbol is one token; the key is symbol and context
- `places.tsv` (L-08): `form, spoken, kind` (`state`, `territory`, `compass`, `street`, `unit-word`); the key is form
  and kind, so a form may be a state code and a street type
- `code-words.tsv` (L-09): `form, spoken, kind` (`ext-letters`, `ext-word`, `word`); one token; an `ext-letters` row
  needs a letter sequence
- `cues.tsv` (L-10): `group, word, position`; group is one of the closed `CueGroup` set (a group is a code concept, its
  words are data, and a test requires every group to have words), position `before`, `after` or `either`; the word is
  one token and the key is group and word ignoring case
- `separators.tsv` (L-11): `char, spoken, dialect`; exactly one character; dialect `any`, `url` or `code`; the key is
  character and dialect
- `zones.tsv` (L-12): `form, spoken, kind` (`zone`, `meridiem`, `special`)
- `calendar.tsv` (L-13): `form, canonical, kind, number`; kind `month` or `weekday`; the number is 1 to 12 or 1 to 7;
  every spelling of one month or weekday has the same canonical name, and all 12 months and 7 weekdays must have one
- `denominators.tsv` (L-14): `denominator, singular, plural`; a whole number of 2 or more
- `roman-contexts.tsv` (L-16): `name, kind` (`regnal`, `regnal-title`, `series`, `head`, `stays-letters`); the name is
  words and may be several
- `idioms.tsv` (L-17): `form, spoken, kind` (`idiom`, `service`, `aircraft`, `team`, `event`, `name`); the form may be
  several tokens
- `name-tokens.tsv` (L-18): `form, spoken, kind` (`letter-digit`, `k-name`, `product`, `prerelease`: a tag after a
  version, and the Greek-letter names and NATO words a number is joined to by a hyphen, looked up in lower case, R56)
- `mixed-case-names.tsv` (L-19), `latin-abbreviations.tsv` (L-20), `emoticons.tsv` (L-21, spoken empty for a silent
  one): `form, spoken`
- `elements.tsv` (L-23): `symbol`, a capital and an optional lower-case letter
- `word-parts.tsv` (L-24): `word`, two or more lower-case ASCII letters; matched in every case
- `clitics.tsv`: `word, role`; one token; role `contraction-host`, `has-follower`, `possessive-next`, `skip-after-s`,
  `skip-after-d`, `had-follower`; a word may have several roles, the key is role and word ignoring case

*The typed rows* (`NormalizationRecords.cs`) are immutable records (`AcronymInfo`, `AbbreviationInfo`, `UnitInfo`,
`CurrencyInfo`, `SymbolInfo`, `PlaceInfo`, `CodeWordInfo`, `CueInfo`, `ZoneInfo`, `CalendarInfo`, `DenominatorInfo`,
`RomanContextInfo`, `IdiomInfo`, `NameTokenInfo`, `LetterCompoundInfo`) and the closed enumerations of the columns
(`AcronymMode`, `AbbreviationRole`, `AbbreviationGuards` (flags), `UnitFamily`, `CurrencyForm`, `SymbolContext`,
`CueGroup`, `CuePosition`, `SeparatorDialect`, `CliticRole` and the kinds). A new row of a known kind is a data edit; a
new kind of row (an enumeration member) is a code change. The records are indexed once into frozen dictionaries and
sets; an instance is immutable and thread-safe.

**Key Methods**:

- **Default** (static): the data of the embedded tables, created once under `Lazy<T>` with `ExecutionAndPublication`
  from `Load()`; the load is deterministic, so a failure is cached and every caller sees the same
  `InvalidDataException` (a defective build). **Load()** and **ReadEmbeddedTables()** (a copy of the 22 texts the caller
  may change) support tests
- **FromTables(tables)**: builds an instance from in-memory table texts by file name, for tests that change one row; a
  missing table (`cues.tsv: the table is missing`), an unknown table name or a defective table throws
  `InvalidDataException`, and a null set throws `ArgumentNullException`
- **Lists**: `Acronyms`, `Abbreviations`, `Units` and `Cues` in file order
- **Lookups** (none allocates on a miss): `TryGetAcronym` (an exact-case row first, then a row that matches in every
  case), `TryGetLetterCompound`, `IsHyphenCompound` (a `hyphen` row of the same table, in every case, also with a final
  `s` or `'s`), `IsStateWord` (a `state` row, in capitals only), `GetAbbreviations` (case-sensitive, a trailing period
  belongs to the form), `GetUnits` and `TryGetUnit` (the reading with no letter cue), `TryGetCurrency` (a sign or a
  code), `TryGetSymbol` (the context row, else the `any` row), `GetPlaces`, `TryGetCodeWord`, `IsCue` (by group, word
  and position, in every case; `either` matches both sides) and `IsExact` (the word as listed, for a rule that counts
  the case), `TryGetSeparator` (the dialect row, else the `any` row), `TryGetZone` (a form of the asked kind),
  `TryGetCalendar` and `GetMonthName` (1 to 12, otherwise `ArgumentOutOfRangeException`), `TryGetDenominator`,
  `TryGetRomanContext`, `TryGetIdiom`, `TryGetNameToken`, `TryGetMixedCase`, `TryGetLatinAbbreviation`,
  `TryGetEmoticon`, `IsCliticWord` (per role, in every case), `IsElement` and `IsWordPart`

**Error Handling**: every defect is an `InvalidDataException` whose message reads `<file>:<line>: <reason>` (the line is
one-based and counts comment and blank lines) or `<file>: <reason>` for a defect of a whole table, such as no header, a
missing weekday or a missing table. Nothing is repaired, skipped or defaulted, so a data edit that is wrong fails loudly
the first time the data is loaded, on every test that loads it. The lookups throw nothing for an unlisted text.

**Dependencies**: `NormalizationAlignment` (`SpelledGrammar`, the letter-sequence grammar that the `letters` and
`ext-letters` rows must satisfy). No other unit and no OTS item.

**Callers**: `CueContext`, `SentenceBreakPolicy` (clitic words), `Verbalizers`, `NumericReadings`, `TechnicalReadings`,
`WordReadings`, `DialectReadings`, `TextNormalizer` (which holds the instance) and the tests.
