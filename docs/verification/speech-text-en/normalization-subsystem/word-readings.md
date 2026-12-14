### WordReadings Verification

#### Verification Approach

`WordReadings` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/WordGroupsTests.cs`: the Roman, abbreviation-or-word
and apostrophe s tests, and the Roman numeral parser test. The unit is internal and reached through
`InternalsVisibleTo`; no mock or fake exists. Each test builds a `CueContext` over the real classifier's pieces of a
short sentence (the helper at the top of the class, with the first piece flagged as sentence start), with the embedded
word lists (`NormalizationData.Default`), and calls the group method of `DecisionTable` for one piece (the rule that
decides, which calls this unit's readings). The check compares the rule id that decided and the spoken words of the
spans, joined with `|`, so a wrong reading is attributed to one row; for an abbreviation it also checks the role, the
number of pieces covered and the end of the period. The parser `TryRoman` is called directly. The sentences are chosen
so that each row is decided by a fact of a word list or by the words around the piece. The readings in whole
sentences are covered by the corpus rows of the decision table tests (see *DecisionTable Verification*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files

#### Acceptance Criteria

- **Roman numerals**: only the canonical form of a numeral from 1 to 3999 is accepted; a numeral is read as a cardinal
  after a head word or series name, as a regnal ordinal after a ruler's name, as an ordinal before an era noun, as a
  number by itself when it is no word or initialism, and stays letters for a size, a name or an initial
- **Abbreviations**: titles, street types, months, weekdays, states, compass letters, Latin and chat forms are expanded
  by their context; a word that is also an abbreviation stays a word where the context says so; an abbreviation absorbs
  its period and carries the role that decides the sentence break
- **Initialisms**: listed acronyms are spelled or said as words by their list row, an unlisted capital token by the
  fallback test, shouted text keeps ordinary words, a plural of an initialism says its letters and an `s`, and a
  possessive or a plural with an apostrophe is a decade, a year, a number or an initialism form
- **Switch-state pairs and plurals with es**: a slash pair of switch-state words in capitals is read as the words and
  not spelled; the same words alone and the state codes keep their reading; `OSes` is the letters and the plural of the
  last letter name

#### Test Scenarios

##### Roman numerals

**Tests**: `WordGroups_RomanRules_Numeral_IsReadByItsContext`,
`WordGroups_TryRoman_Letters_AcceptsOnlyTheCanonicalNumeral`

`Chapter XIV`, `Super Bowl L`, `World War II`, `The Classes III` and `Vol. II` give a cardinal ("fourteen", "fifty",
"Two", "three"); `Henry VIII`, `John Smith III`, `John Smith Jr. III` and `Henry V` give "the eighth", "the third"
and "the fifth"; `In the XIV century` gives "fourteenth"; `Vitamin C` and `size XL` keep the letters (`X L`); `Ohalo
III` and `MMXXVI` with no context are numbers ("twenty twenty six"); `II. Methods` at the start of a line is an
outline label ("two", rule T-12.1); `Henry V. Smith` leaves `V` as an initial, `He had an IV drip` spells `I V` and
`Henry V Smith signed` and `Francis X Bushman` leave the letter because a name follows. The parser accepts `XIV`,
`xlii`, `CDXL` and `MMXXIV` with the values 14, 42, 440 and 2024, and rejects `IIII`, `VX`, `IC`, `MMMM` and `ABC`.

##### Abbreviations and the period

**Tests**: `WordGroups_AbbreviationOrWordRules_Word_IsExpandedSpelledOrLeft`,
`WordGroups_AbbreviationOrWordRules_AbbreviationWithPeriod_CarriesRoleAndPeriodEnd`

The abbreviation rows give titles ("Doctor", "Mister", "Miz"), street types and
saints by the words around (`Market St.` is "Street" and `St. Louis` is "Saint"), states after a city or a comma
("Missouri", "Texas", "Maryland"), compass letters by their context ("north", "northwest", "Southeast", "south"), months
and weekdays with their period ("December", "Friday"), a head word before a numeral ("Volume", "page", "Part",
"Latitude"), `No.` as "number" before a number and as a word otherwise, `M 6.4` as "Magnitude", Latin forms ("for
example") and the units `kg` and `lb` as plural or singular names by the words around them. A word that is also an
abbreviation stays a word in `Thanks, hon. See you.` and `It was born IN May.`. In shouted text `DR. JONES`
is "DOCTOR". An abbreviation with its period covers two pieces, ends the period at the end of the second piece and
carries a role: `Dr.` before a name is a prefix, `St.` after a street name a suffix (also before a new sentence, as in
`Maple Dr. He likes it.`), and `etc.` is free.

##### Switch-state pairs and plural initialisms with es

**Tests**: `WordGroups_Normalize_SwitchStatePair_IsReadAsWordsAndNeverSpelled`,
`WordGroups_Normalize_PluralInitialismWithEs_IsTheLettersAndTheLetterNamePlural`,
`NormalizationData_IsStateWord_ListedCapitals_AreMatchedInCapitalsOnly`,
`WordGroups_AbbreviationOrWordRules_Word_IsExpandedSpelledOrLeft`

`ON/OFF`, `OFF/ON`, `YES/NO`, `IN/OUT`, `START/STOP`, `HIGH/LOW`, `OPEN/CLOSED` and `UP/DOWN` are read as the words
joined by "slash" (`ON slash OFF`), and are not spelled (`O N`). `ON` alone, `tea OR coffee`, `Portland, OR`,
`Indianapolis, IN`, `Toronto, ON`, `on/off` and `Yes/No` keep their reading, and `ON/EXIT` (a part that is not listed)
is read as before. `OSes` is "O Esses" and `PBXes` is "P B Exes"; `PCs` is "P Cs" and `BIOSes` and `NASAs` are left.

##### Initialisms and apostrophe s

**Tests**: `WordGroups_AbbreviationOrWordRules_Word_IsExpandedSpelledOrLeft`,
`WordGroups_ApostropheSRules_Piece_IsPluralOrPossessive`

Listed acronyms are spelled (`ID` "I D", `US` "U S", `CEOs` "C E Os", `fbi` "F B I") or said as a word (`A MIX tape`
is unchanged); an unlisted capital token is spelled by the fallback test (`KYBXQ` "K Y B X Q") or left
(`GLORP`); in `I AM FINE, THANK YOU.` the shouted words stay words. `J. Smith` is the letter `J`, dotted capitals in
`N.W. Ayer` are `N W` and `Mr. W.` leaves a name initial. Chat and text-speak forms are spelled or expanded, `imo` and
`fbi` in lower case included. For apostrophe s, `CEO's` is "C E O's", `1989's` "nineteen eighty nine's", `90's` a decade
("nineties"), `747's` "seven forty seven's", `Henry VIII's` "the eighth's", `NIST's` and `EPA's` their letters and an
`'s`, `NASA's` is left, and the plural of an initialism or a small number is "C Ds" and "threes"; `No. 1's house` is
"one's".
