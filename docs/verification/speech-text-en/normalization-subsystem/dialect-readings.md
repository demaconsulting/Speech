### DialectReadings Verification

#### Verification Approach

`DialectReadings` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/WordGroupsTests.cs`: the dialect, hyphen, mark and
symbol, letter-digit and camel case tests. The unit is internal and reached through `InternalsVisibleTo`; no mock or
fake exists. Each test builds a `CueContext` over the real classifier's pieces of a short sentence (the helper at the
top of the class, with the first piece flagged as sentence start), with the embedded word lists
(`NormalizationData.Default`), calls the group method of `DecisionTable` for one piece (the rule that decides, which
calls this unit's readings) and compares the rule id that decided and the spoken words of the spans joined with `|`, so
an empty part between two bars is a silent (`Dropped`) span and an empty string is a reading that changes nothing. The
sentences are chosen so that each row is decided by a fact of a word list or by the shape of the token.

The barrier-safe cut is tested directly on `SplitAtBarriers` and, because `TextNormalizer` applies it to the spans of a
reading, through a subsystem test that runs 600 deterministic random texts built from numeric constructs, a web
address with a query, an e-mail address, a path, tag placeholders and hostile characters through the whole normalizer
and asserts for every span of the result that it holds no white space or semicolon and that a comma or colon lies only
between two digits. The direct tests build a span from `CodeWords` over a web address, so they need no decision table.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files; the generators of hostile text use a fixed seed

#### Acceptance Criteria

- **Dialects**: web addresses, e-mail addresses, paths, flags, hex literals, tags, entities and markdown marks are read
  piece by piece with the separators named by their dialect; text that is only prose punctuation stays as written
- **Barrier safety**: no span that the normalizer emits holds white space or a semicolon, or a comma or colon that is
  not between two digits, whatever the token
- **Hyphens**: a hyphen next to a changed part is silent, between digit groups says "dash", and stays in a compound
  word
- **Hyphenated letters**: a capital letter beside a word, or after an unlisted capital run, is spoken as the letter
  with a silent hyphen; a listed letter-and-word compound keeps its hyphen
- **A number joined to a code**: a number and a code part joined by a hyphen are one identifier on either side of the
  number, with or without a prefix; a count before an ordinary word, a range, a date and a unit keep their readings
- **Marks and symbols**: symbols, hash signs, emoticons, bracketed marks and heading markers are spoken by their
  symbol-table name or dropped as silent marks
- **Names**: camel and Pascal case words are split into known words, acronyms and spelled pieces or read as listed;
  letter-digit tokens and chemical formulas are read part by part

#### Test Scenarios

##### Web addresses, paths, code and markup

**Tests**: `WordGroups_DialectRules_Piece_IsReadByItsDialect`,
`DialectReadings_SplitAtBarriers_WebAddress_IsCutAtTheColon`,
`DialectReadings_SplitAtBarriers_SpanWithoutABarrier_IsReturnedWhole`,
`DialectReadings_SplitAtBarriers_WordsOfAnotherReading_ReturnsNull`,
`NormalizationSubsystem_AlignmentContract_RandomNumericText_SatisfiesAllInvariants`

`example.com` is "example dot com", `a@b.co` is "a at b dot co", `INFO@EXAMPLE.COM` keeps its capitals and
`a..b@example.com` says "dot dot"; `https://example.com:8080/x` is "H T T P S colon slash slash example dot com colon
eighty eighty slash x" and `http://127.0.0.1/` reads each octet. A path is read by the code dialect (`src/Foo/Bar.cs`
"source slash Foo slash Bar dot C S"), a flag `--force` "dash dash force", `0x10` "hex one zero", `.env` "dot env",
`foo_bar()` "foo underscore bar" with the brackets as a silent span, `804(2)` and `UTC(NIST)`. A tag `<b>` is "B", an
entity `&amp;` is "and", backticks around `make` are two silent spans, and `C#` is "C sharp", `@NASA` "at NASA", `6'2"`
"six foot two", `5-km-long` "five kilometer long" and `12-year-old` "twelve year old" (the hyphens silent), `PM2.5`
"P M two point five", `M6.0` "magnitude six point zero", `√9`, `±√2`, `∆t`, `§12`, `Brand™`, `Mon–Fri`, `Mr.Smith` and
`St.Louis` are read by their symbol or title. A dot run (`about.--It`) or a leading dot before capitals
(`.TONIGHT...`) is punctuation and stays, and `.SAT...SW` is the weekday name in capitals. In the subsystem test,
every span of every result is checked to be chunk-safe. `SplitAtBarriers` cuts the span of `https://example.com` inside
`See https://example.com now.` at its colon into the `Initialism` span `H T T P S` (offset 4, length 5) and the span
`slash slash example dot com` (offset 10, length 13), with the colon outside both; the span of `example.com`, which has
no
barrier, comes back as the one span it was, and a span whose words are not those of the token gives `null`.

##### Hyphens

**Tests**: `WordGroups_HyphensRules_Hyphen_IsSilentDashedOrKept`

A hyphen is silent next to a changed part (`pre-SCP-035` "S C P zero three five", `pre-COVID-19` "nineteen", `AR-II`
"A R two", `T-SQL` "T S Q L", `pre-WW2` "World War Two", `win-x64` "X sixty four", `UTC-5` "U T C minus five",
`Mon-Fri` "Monday through Friday"), says "dash" between digit groups (`SCP-049-2` "S C P zero four nine dash two",
`i7-12700K`, `o5-2`) and stays in an ordinary compound (`well-known`, `state-of-the-art`, `Epi-X`, `POST-TROPICAL`); a
listed name such as `WI-FI` is said as listed. A standalone `--` is "dash dash", a dangling `COVID-` is silent and a
spaced dash after a magnitude is left.

##### A number joined to a code

**Tests**: `DecisionTable_Normalize_NumberJoinedToACode_IsReadTheSameWithAndWithoutAPrefix`,
`DecisionTable_Normalize_NumberHyphenCodeOrCount_IsReadAsPinned`,
`NormalizationData_TryGetNameToken_GreekAndNatoWords_ArePrereleaseCodes`

The matrix test reads five number classes (`3966`, `5001`, `045`, `173`, `12`) with ten code suffixes (`A`, `a`,
`Alpha`, `alpha`, `ALPHA`, `Beta`, `B2`, `3B`, `IV`, `Omega-1`), each with and without `SCP-` and in four sentences
(after a period, a comma, a possessive and in the middle), against expected words written by hand: `3966-A` "three nine
six six A", `5001-A` "five thousand one A", `045-IV` "zero four five dash four", `3966-3B` "three nine six six dash
three B", `3966-Omega-1` "three nine six six Omega one", `12-B` "twelve B", and the same words after "S C P". The pinned
test holds what must not change (`pages 3-5`, `10-20`, `1990-1995`, dates, `10-12pm`, `10-20kg`, `5-10x`, the en dash
ranges `5–10D` and `1–2D`, `2000-seat`, `12-Gauge`, `50-Hz`, `COVID-19`, `F-16`, `800-FLOWERS`, `1.2.3-beta`) and the
owner's examples (`Experiment 3966-3B`, `Research 3966-Alpha`, `SP 800-63B` "S P eight hundred dash sixty three B"); the
data test lists the Greek-letter and NATO words as `prerelease` tokens and tells a code part from an ordinary word or a
unit.

##### Hyphenated letters

**Tests**: `WordGroups_HyphensRules_LetterNextToAWord_IsSpelledApartAsAnInitialism`,
`WordGroups_HyphensRules_Hyphen_IsSilentDashedOrKept`,
`NormalizationData_IsHyphenCompound_ListedForm_MatchesInEveryCaseAndWithAPlural`

A capital letter beside a plain word is the letter, spoken apart as a spelled span with the hyphen silent (`Division-P`
"P", `S-wave` "S", `Class-A` "A", `Plan-B` "B"), an unlisted capital run before a lone letter is spelled with it
(`GRU-P's` "G R U P's", `GRU-P` "G R U P"), and every span is an `Initialism`. A listed compound keeps its hyphen and
has no span (`T-shirt`, `X-rays` with the plural), and so does a camel-case name beside a letter (`LibriTTS-R`); a range
of two letters still says "to" (`A-Z`). The lookup of the list matches `T-shirt` in any case and `X-rays` and `A-list's`
with an ending, and does not match `S-wave` or `Class-A`. The examples corpus
(`NormalizationExamples_Normalize_EveryRow_...`) holds the sentences of the proofreader flags and their
counter-examples.

##### Marks, brackets and symbols

**Tests**: `WordGroups_MarksAndSymbolsRules_Mark_IsSpokenOrDropped`

`&` is "and", `#5` "number five", `~10` "about ten", `#sunset` "hashtag sunset", `#include` "pound include",
`#2024-goals`
"hashtag twenty twenty four goals" and a lone `#` at the start of a line is silent. The emoticon `:)` is "smiley",
`(?!)` keeps its brackets and names each mark, `[12]` is "reference twelve" with a silent closing bracket, and `∝` is
"is proportional to". The dollar sign is "dollar sign" in `Press the $ key` and "dollar" before the word sign, `§§` is
"sections", a lone `§` "section sign", `№` "Number", and `===` is "equals equals equals".

##### Camel case, letter-digit tokens and formulas

**Tests**: `WordGroups_CamelCaseRules_Word_IsSplitOrListed`,
`WordGroups_LetterDigitRules_Token_IsFormulaNameOrIdentifier`

`getUserId` is "get User I D", `StreamReader` "Stream Reader", `macOS` "mac O S" and `msADV` is spelled; `McEnery`,
`iPhone` and `iPhones` are left as written. `H2O` is a formula "H two O" (rule T-17.1); `A4`, `RTX4090`, `MP3`, `Mp3`,
`fp16`, `B12's` and `WWw2` are read by their parts ("A four", "R T X forty ninety", "M P three"); the listed names
`WW2`, `H8` and `l33t` are read as listed ("World War Two", "hate", "leet").
