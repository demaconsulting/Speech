### NormalizationData Verification

#### Verification Approach

`NormalizationData` and the strict table reader behind it (`DataTable`, `DataRow`) are verified by automated unit tests
in `test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/NormalizationDataTests.cs`. The unit is internal
and is reached through `InternalsVisibleTo`; no mock or fake exists. The tests use two kinds of data. The **embedded
tables** are the real ones: they are loaded through `NormalizationData.Default` and `Load()` and checked for the file
rules, a loader for every file, rows in every list and the facts of the lookups. For the **defects**, a test copies
the embedded text of all 22 tables (`ReadEmbeddedTables()`), replaces one table or appends one row, and builds the
result with `FromTables`, so each rejection is attributed to one rule and the message is checked for the file, the
one-based line and the reason (`acronyms.tsv:2: column 'spoken' is empty`). The data-edit tests append one row to the
real table and check that the new row is found and that the shared default data is unchanged.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files on disk; the tables come from the assembly and the in-memory
  variants are private to each test

#### Acceptance Criteria

- **Embedded tables**: the loader's table names equal the 22 embedded resources, every embedded table follows the file
  rules, the data loads clean with rows in every list, `Default` is one shared instance and every cue group has words
- **Strict validation**: every defect of the file format, a header, a cell, a key (also one that differs only in case),
  an enumeration, a spoken form or letter sequence, and of the rules of the single tables (abbreviation defaults and
  guards, currencies, calendar, separators, denominators, elements, word parts), and a missing or unknown table, is
  rejected with `file:line: reason`; an empty optional cell, comments and blank lines are accepted; a null table set
  throws
- **Data driven**: a new acronym, abbreviation, unit or cue-word row added to its table is found with no code change
- **Lookups**: acronyms are found by exact case or in any case as the row says; units, currencies, symbols, separators,
  calendar spellings, denominators, Roman contexts, places, the small lists, element symbols, word parts and clitic
  words return the rows of the tables with the context, dialect, cue and case rules of their lists; cue words match by
  group, case and position

#### Test Scenarios

##### Embedded tables

**Tests**: `NormalizationData_TableNames_MatchEmbeddedResources`,
`NormalizationData_ReadEmbeddedTables_EachTable_FollowsTheFileRules`,
`NormalizationData_Load_EmbeddedTables_LoadsCleanWithRowsInEveryList`,
`NormalizationData_Default_IsLoadedOnceAndShared`, `NormalizationData_Cues_EveryGroupHasWords`

The manifest names of the normalization folder, without their prefix, equal the loader's table names and there are 22;
a theory over every table checks the file rules; the data loads clean and one lookup per list succeeds. Two reads of
`Default` are the same instance. Every member of the `CueGroup` enumeration has at least one cue word.

##### File format and cells

**Tests**: `NormalizationData_FromTables_HeaderMismatch_FailsWithFileAndLine`,
`NormalizationData_FromTables_NoHeader_Fails`, `NormalizationData_FromTables_WrongCellCount_Fails`,
`NormalizationData_FromTables_EmptyRequiredCell_Fails`, `NormalizationData_FromTables_EmptyOptionalCell_Loads`,
`NormalizationData_FromTables_CellWithSurroundingWhitespace_Fails`, `NormalizationData_FromTables_ByteOrderMark_Fails`,
`NormalizationData_FromTables_CarriageReturn_Fails`, `NormalizationData_FromTables_ControlCharacter_Fails`,
`NormalizationData_FromTables_CommentsAndBlankLines_AreIgnored`, `NormalizationData_FromTables_MissingTable_Fails`,
`NormalizationData_FromTables_UnknownTable_Fails`, `NormalizationData_FromTables_Null_ThrowsArgumentNullException`

A header of two columns after a comment and a blank line is reported on line 3, a table of only a comment has no
header, and a row with three of five cells is reported on line 2. An empty `spoken` cell is rejected and an empty
`note` (optional) is accepted. White space around a cell, a leading `U+FEFF`, a CRLF and `U+0001` are rejected with
their line. Comments, `#` alone and blank lines are ignored, while the `#` symbol of the symbol table is a row. A
removed table is `cues.tsv: the table is missing`, an extra one `extra.tsv: there is no table of this name`, and a
null set throws.

##### Keys, enumerations and grammar

**Tests**: `NormalizationData_FromTables_DuplicateKey_Fails`,
`NormalizationData_FromTables_DuplicateCueIgnoringCase_Fails`,
`NormalizationData_FromTables_UnknownEnumValue_Fails`, `NormalizationData_FromTables_UnknownCueGroup_Fails`,
`NormalizationData_FromTables_CueWordWithSpace_Fails`, `NormalizationData_FromTables_YesNoColumnWithOtherText_Fails`,
`NormalizationData_FromTables_LettersGrammarViolation_Fails`,
`NormalizationData_FromTables_SpokenGrammarViolation_Fails`,
`NormalizationData_FromTables_WordAcronymWithRespelling_Fails`, `NormalizationData_Default_SpokenFormsFollowTheGrammar`,
`DataRow_IsWords_Text_FollowsTheSpokenGrammar`, `DataRow_ToKebabCase_MemberName_IsLowerCaseWithHyphens`

A repeated acronym is reported on line 3 as `duplicate key 'ABC'`, and the cue words `in` and `IN` of one group are
one key. `shouted` is rejected for the mode column with the valid values listed, `nonsense` for the cue group, a cue
`foo bar` as not a single token and `maybe` as not yes or no. Letter sequences such as `AB C` and `a b c`, spoken
forms such as `two 2` and `a_b`, and a word acronym spoken as `space agency` are rejected. In the embedded data every
letters acronym agrees with its form, every word acronym differs from it only in case, and every spoken form of an
acronym, abbreviation and unit satisfies the grammar, which accepts `jay-son`, `o'clock` and `I triple E` and rejects
the empty text, edge or doubled spaces, a digit and a period. `ExtLetters` is `ext-letters` and `KName` is `k-name`.

##### Rules of single tables

**Tests**: `NormalizationData_FromTables_AbbreviationWithoutDefault_Fails`,
`NormalizationData_FromTables_AbbreviationWithTwoDefaults_Fails`, `NormalizationData_FromTables_UnknownGuard_Fails`,
`NormalizationData_Abbreviations_EveryFormHasExactlyOneDefault`,
`NormalizationData_FromTables_CurrencyWithoutSignOrCode_Fails`,
`NormalizationData_FromTables_CurrencyFormWithoutMinorUnit_Fails`,
`NormalizationData_FromTables_CurrencyCodeNotThreeCapitals_Fails`,
`NormalizationData_FromTables_CalendarNumberOutOfRange_Fails`,
`NormalizationData_FromTables_CalendarInconsistentName_Fails`,
`NormalizationData_FromTables_CalendarMissingWeekday_Fails`,
`NormalizationData_FromTables_SeparatorWithTwoCharacters_Fails`,
`NormalizationData_FromTables_DenominatorBelowTwo_Fails`,
`NormalizationData_FromTables_ElementSymbolWithThreeLetters_Fails`,
`NormalizationData_FromTables_WordPartInCapitals_Fails`

A form with no default reading and one with two are reported with their count, `next-foo` is an unknown guard, and
every abbreviation form of the embedded data has exactly one default. A currency with neither sign nor code, with
`and-cents` and no minor names, or with the code `Us` is rejected. Weekday 8, a second spelling of January named
`Januarium` and a calendar without a seventh weekday are rejected. The separator `ab`, the denominator 1, the element
`Hello` and the word part `Get` are rejected with their column.

##### Data edits without a code change

**Tests**: `NormalizationData_FromTables_NewAcronymRow_IsFoundWithNoCodeChange`,
`NormalizationData_FromTables_NewAbbreviationRow_IsFoundWithNoCodeChange`,
`NormalizationData_FromTables_NewUnitRow_IsFoundWithNoCodeChange`,
`NormalizationData_FromTables_NewCueWordRow_IsFoundWithNoCodeChange`

One appended row (the acronym `ZORP`, the abbreviation `Zz.`, the unit `zorb`, the year cue `lustrum`) is found with
its mode, role and guard, its plural or its cue group, and the shared default data does not know it.

##### Typed lookups

**Tests**: `NormalizationData_TryGetAcronym_ListedForm_ReturnsTheSpokenForm`,
`NormalizationData_TryGetAcronym_WrongCaseOfExactRow_IsNotFound`,
`NormalizationData_TryGetAcronym_AmbiguousWords_AreMarkedAmbiguous`,
`NormalizationData_GetAbbreviations_GuardedReading_CarriesItsConditions`,
`NormalizationData_GetUnits_LetterSymbol_HasOneReadingPerCue`,
`NormalizationData_TryGetUnit_ListedSymbol_ReturnsItsNames`,
`NormalizationData_TryGetCurrency_SignAndCode_FindTheSameCurrency`,
`NormalizationData_TryGetSymbol_ContextRow_WinsOverTheFallback`,
`NormalizationData_TryGetSeparator_DialectRow_WinsOverTheFallback`,
`NormalizationData_TryGetCalendar_Spelling_ReturnsKindAndNumber`, `NormalizationData_GetMonthName_ReturnsFullNames`,
`NormalizationData_TryGetDenominator_NamedDenominator_ReturnsItsNames`,
`NormalizationData_TryGetRomanContext_Name_ReturnsItsRole`,
`NormalizationData_GetPlaces_StateCodeAndStreetType_AreFoundByKind`,
`NormalizationData_SmallLists_ReturnTheListedSpokenForms`,
`NormalizationData_IsElement_AndIsWordPart_FollowTheirCaseRules`,
`NormalizationData_IsHyphenCompound_ListedForm_MatchesInEveryCaseAndWithAPlural`,
`NormalizationData_IsStateWord_ListedCapitals_AreMatchedInCapitalsOnly`,
`NormalizationData_IsCliticWord_MatchesPerRoleInEveryCase_AndRejectsDefects`,
`NormalizationData_IsCue_YearGroup_MatchesWordAndPosition`,
`NormalizationData_IsCue_EitherSideWord_MatchesBothPositions`

`FBI` is `F B I`, `NASA` and `JSON` keep their forms, a chat word such as `imo` is found in any case while `nasa` and
`Cia` are not, and `US`, `IT` and `OR` are marked ambiguous while `FBI` is not. `Sec.` has a guarded reading and the
symbol `m` has the plain `meter` and a `minute` reading selected by the elapsed-time cue. The dollar is found by `$` and
by `USD` as one currency of form `and-cents`, the pound is `short` and the yen `none`. The `#` symbol is `number` before
a number, `hashtag` before a word and `pound` as the fallback, and `&` is `and` in a URL and `ampersand` in code. Month
and weekday spellings give kind and number in any case, the month names are full, named denominators give their names
and 7000 has none, Roman contexts give their roles, `OR` is a state and `Dr` a street type, and the small lists give
their spoken forms. `Na` is an element and `na` is not; `Get` is a word part in any case. `T-shirt` is an established
hyphen compound in any case and with a plural (`X-rays`, `A-list's`) while `S-wave` and `Class-A` are not. `ON`, `OFF`
and `NO` are switch-state words in capitals only (`On`, `on`, `OR` and `AUTO` are not). Clitic words match per role in
every case, and a bad role, a duplicate or a two-word row fails the load. A year cue is matched in any case and only at
its listed position, and a word listed for either side matches both.
