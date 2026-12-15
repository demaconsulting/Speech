### DecisionTable Verification

#### Verification Approach

`DecisionTable` is verified by automated unit tests in four files of
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/`: `DecisionTableTests.cs` (the routing, the numeric
date test T-00 and the digit-group rules T-01 to T-04), `NumericGroupsTests.cs` (T-05 to T-08, T-13 and T-15),
`WordGroupsTests.cs` (T-09 to T-12, T-14 and T-16 to T-18) and `SpecConsistencyTests.cs` (the catalog against the
code). The unit is internal and reached through `InternalsVisibleTo`; no mock or fake exists, so every test runs the
real classifier, the real word lists (`NormalizationData.Default`) and the real reading builders.

Three kinds of test are used. *Direct tests* build a `CueContext` over the real classifier's pieces for a short text
(the helper at the top of each test class, with the first piece flagged as sentence start and the date order chosen
by the test), call `DecisionTable.Decide`, `GroupOf`, `NumericDate` or a word-group method, and check the rule id, the
idea id, the pieces covered, the role and the spoken words of the reading, so a wrong rule is attributed to one row.
*Corpus rows* give a sentence with its labeled spoken text and run the whole normalizer
(`NormalizationHarness.NormalizeWith(TextNormalizer.Default, text)` and `ApplySpokenForms`), which proves the groups
work together with the cue context, the builders and the alignment. *Specification tests* read
`data/normalization-examples/IDEAS.md` and the source files and check that the rule ids and idea ids of the code and
of the specification are the same sets.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access; the specification tests read `data/normalization-examples/IDEAS.md`
  and the source folder, which they find by walking up from the test assembly to the repository

#### Acceptance Criteria

- **Routing**: each piece shape, glued prefix and neighbor-dependent shape is routed to its group, and plain
  punctuation to none
- **Order and defaults**: in a group the first matching rule decides, and the last rule is the default that applies
  when nothing before it matched
- **Rule and idea ids**: every reading records the rule and the idea that produced it, and the pieces it covers
- **Numeric date**: the date test reads the culture's order first, the other order when only it is valid and the
  numbers with the separator spoken when no order is valid; a shape that is no date reads nothing; a group too large
  for a cardinal is a fallback
- **Numeric groups**: the digit, dotted, dashed, slash, colon, times, letter-after-number, month and currency groups
  speak the rows of the labeled corpus
- **Word groups**: Roman numerals, abbreviations, hyphens, marks, dialects, apostrophe s, letter-digit tokens and camel
  case words are read by the rule the catalog names
- **Specification**: every rule and idea of IDEAS.md exists in the code and every rule and idea id of the code and of
  the corpus exists in IDEAS.md
- **Contract**: a null context is rejected

#### Test Scenarios

##### Routing and contract

**Tests**: `DecisionTable_GroupOf_PieceShape_IsRoutedToItsGroup`,
`NumericGroups_GroupOf_NeighborDependentPiece_IsRoutedToItsGroup`,
`DecisionTable_Decide_PlainPunctuation_LeavesTheTextAsWritten`,
`DecisionTable_Decide_LongPrefix_LeavesTheTextAsWritten`,
`DecisionTable_Decide_NullContext_ThrowsArgumentNullException`

A theory gives the group of a piece of each shape: three or more digits (`in 1066`, group 1), a plain number, a signed
number, a currency amount, a percent, thousands and an ordinal (15), dotted, dashed, slash and colon pieces (3 to 6), a
times sign, an exponent and scientific notation (7), digits with letters (8), Roman (9), titles, capitals, dotted
letters and a slashed alternative (10), a hyphenated word and `--` (11), `&&`, an emoticon, a hash word, `#5`, `~10` and
a bracketed number (12), `May 5` (13), a URL and an identifier with an underscore (14), `CEO's` and `1989's` (16),
`H2O` (17) and `getUserId` (18). The neighbor-dependent routing sends a day before a month (also in capitals and after
an ordinal) to 13, but not `32 March`, a times sign between numbers or after a digit to 7 (not between letters), and a
sign before a currency sign, a currency sign before a number, a trailing dollar and `100%` to 15. A comma after a number
is claimed by no group (-1) and `Decide` leaves it as written with `T-10.default` and idea I-08. A piece with a
two-character prefix that no rule of T-03 or T-04 reads (`-+0.99`, `+-5-10`) falls to the default of its group and
changes nothing. A null context throws from `Decide`, `GroupOf` and `NumericDate`. A lower-case `may` is no month (R57):
`may 5` is routed to group 10 and `3 may` to 15, while `march 3`, `May 5` and `MAY 5` go to 13. A four-digit year after
a numbered place name is a year (R58: `Moved to Site-19 1993.`, `Area-51 1993`) as after a capitalized word
(`Paris 1993`, `We met in 2024.`, `In 1999.`); after a lower-case word (`the site 1993`), an identifier head
(`Incident 1993`), an all-capital code (`SCP-3966 1993`), a one-letter head (`B-12 1993`) or before a counted noun
(`Site-19 1993 people`) it is a cardinal.

##### Numeric date test

**Tests**: `DecisionTable_NumericDate_ThreeGroups_FollowTheOrderRule`,
`DecisionTable_NumericDate_GroupBeyondTheCardinalLimit_IsAFallback`,
`DecisionTable_Decide_DateShapedGroups_ReachTheDateTest`

For each of 17 texts the test gives the rule, the idea and the words. `07/12/2026` is July twelfth month first and the
seventh of December day first (T-00.2); `2026-12-07` and `2026/12/07` are read year first (T-00.1); `12.25.2024` and
`25/12/2024` take the other order (T-00.3); `2/30/2026` is read although the day does not exist; a dotted date is day
first and a two-digit year is read as such. `13/13/2024` and `2024-13-01` are numbers with the separator spoken
(T-00.5, idea I-66, kind Number); `2026.12.07`, `0999-01-01`, `-12/25/2024` and `5/6` are no date (T-00.4, no change).
A group of 17 digits in a slashed date is left as written and counted as a fallback. Through `Decide`, slashed,
dashed and dotted dates reach the test with the rules above, while `2026.12.07` and `1.2.30` are versions of T-03.6
and say "point".

##### Numeric group rules

**Tests**: `DecisionTable_Normalize_BareDigitGroup_FollowsTheT01Rules`,
`DecisionTable_Decide_BareDigitGroup_RecordsTheRuleAndTheIdea`,
`DecisionTable_IdentifierDigits_ThreeOrMoreDigits_FollowsTheT02Rules`,
`DecisionTable_Decide_DottedGroups_RecordTheRuleAndTheIdea`, `NumericGroups_Normalize_CorpusRows_AreSpokenAsLabeled`,
`NumericGroups_Decide_Reading_RecordsTheRuleTheIdeaAndThePiecesCovered`,
`NumericGroups_Decide_DecimalBeforeCurrencyCode_SplitsTheMoneyWordsAroundTheName`

The corpus rows run whole sentences and compare the spoken text with the label: identifiers, years, "N hundred",
military time, cardinals and digit-by-digit numbers (T-01, T-02); versions, section numbers, IP addresses, phone
numbers, ranges, scores, minus, lists and dates (T-03, T-04); fractions, "out of", ratios, blood pressure and old money
(T-05); clock times, durations, ratios and citations (T-06); times, by and powers (T-07); letters after numbers (T-08);
months (T-13); and currency, percent, units and magnitudes (T-15). The direct tests check, for bare digit groups, dotted
and dashed pieces and the slash, colon, times, letter, month and currency pieces, the rule, the idea, the pieces
covered and (for the dotted and dashed rows) the words, for example that `Highway 101` is T-02.2, `Room 1100` T-02.3, a
four-digit room number T-02.default, `at 7.45` T-03.5 and `5:30 pm` T-06.4 covering two pieces. `5.50 EUR` is two spans
in two pieces, "five" and "euros fifty", each at the offset of its own piece. The identifier reading gives each of
T-02.1 to T-02.4 and the default for its digit counts.

##### Word group rules

**Tests**: `WordGroups_RomanRules_Numeral_IsReadByItsContext`,
`WordGroups_AbbreviationOrWordRules_Word_IsExpandedSpelledOrLeft`,
`WordGroups_AbbreviationOrWordRules_AbbreviationWithPeriod_CarriesRoleAndPeriodEnd`,
`WordGroups_HyphensRules_Hyphen_IsSilentDashedOrKept`, `WordGroups_MarksAndSymbolsRules_Mark_IsSpokenOrDropped`,
`WordGroups_DialectRules_Piece_IsReadByItsDialect`, `WordGroups_ApostropheSRules_Piece_IsPluralOrPossessive`,
`WordGroups_LetterDigitRules_Token_IsFormulaNameOrIdentifier`, `WordGroups_CamelCaseRules_Word_IsSplitOrListed`

Each theory calls one group method directly on a text and an index, and checks the rule id and the spoken words of the
spans joined with `|` (an empty string for a reading that changes nothing). Roman: a head word, a ruler's name, a size,
an era noun, a label and a name whose letter stays a letter. Abbreviation or word: titles, street types, states and
compass letters by their context, Latin and chat forms, initialisms and the shouted-text rules, with the role and the
end of the period of an abbreviation. Hyphens, marks, dialects, apostrophe s, letter-digit tokens and camel case are
checked on the rows listed in the verification of the readings that build them (see *DialectReadings Verification* and
*WordReadings Verification*).

##### Specification consistency

**Tests**: `SpecConsistency_DecisionTable_EveryRuleOfIdeasExistsInTheCode`,
`SpecConsistency_DecisionTable_EveryRuleIdOfTheCodeIsARuleOfIdeas`,
`SpecConsistency_Ideas_EveryIdeaIdOfTheCodeAndTheCorpusIsAnIdeaOfIdeas`

The first reads the numbered rules of every group of IDEAS.md (at least 130) and the default of each group, and checks
that the source files mention each one as a rule id (the last rule may be written with its number or as `.default`).
The second finds every `T-nn.n` or `T-nn.default` id written in the source and checks that IDEAS.md lists it (the
prepare ids `P-nn` and the directive id `D-0` are not table rules). The third checks that every idea id named in the
source or in the `ideas` column of the examples corpus is an idea heading of IDEAS.md (at least 67), so a rule or an
idea cannot be added to or removed from only one side.
