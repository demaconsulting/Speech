### TextNormalizer Verification

#### Verification Approach

`TextNormalizer` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/TextNormalizerTests.cs`. Its collaborators (the
abbreviation resolver, the acronym recognizer and the alignment model) are real, with the embedded lexicons, so the
tests check the rule order and the period and sentence rules as they work in production. Token offsets come from the
real tokenizer of the part-of-speech package through the test helper `Fakes/NormalizationHarness.cs` (a test-only
dependency; no tagger is involved), because the rules are written against the tokenizer's real token shapes. Tests that
need exact control (cancellation, argument validation) hand-build `NormalizationToken` arrays, and cancellation is
triggered deterministically from the normalizer's token-visited observer (a test seam) at a chosen early token, without
asserting how many tokens were visited. The directive tests pass hand-built directives, placed on tokens of the real
tokenizer by token text, so the normalizer is tested without the dictionary. Most tests assert the exact spoken text
that results, obtained by applying the spans to the source. The inputs and expected texts of the symbol, mark, slash,
apostrophe, numeric-separation, shouting-sentence and abbreviation rows live in the golden files
`TestData/normalization-cases.tsv` and the examples corpus `data/normalization-examples/examples.tsv`, which the
subsystem tests run (see *NormalizationSubsystem Verification*); only a small inline theory of each rule remains here.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Dependencies**: the real tokenizer through `Fakes/NormalizationHarness.cs`; no network, files or hardware
- **Isolation**: each test builds its own inputs; `NormalizationHarness` passes `DateFieldOrder.MonthFirst` explicitly,
  so the golden rows with an ambiguous numeric date never depend on the culture of the machine; the cancellation tests
  create their own token sources

#### Acceptance Criteria

**Spans.** Each replacement lies on the exact characters of one token (with its period token where the abbreviation
rules say so), so the spans name the source characters. The numeric recognizer runs after the invisible-character and
clitic rules and before the abbreviation rule (`5 ft.` is a unit, `Ft. Worth` is still Fort), and a token a multi-token
match consumed is spoken once. An invisible-character run is dropped as one empty span while the emoji joiners stay. A
replacement is spelled exactly when its spoken text is a letter sequence, an ampersand initialism is decomposed into
spelled letter spans and an `and` span with unchanged spoken text and the possessive tail outside every span, and
adjacent replacements are separated by exactly one space. An empty text normalizes to nothing.

**Web addresses and identifiers.** A URL, an e-mail address and a bare domain are spoken as their pieces before the
clitic, abbreviation and acronym rules can take the token, an identifier of capital letters and digits has its
letters spelled and its digits read, a name joined to a number by a hyphen has its number read, and a file name or a
dotted name with an unknown ending is left as written.

**Roman numerals.** A canonical numeral of 2 to 39 is read as its cardinal after a designator noun (one space away, any
letter case; up to 99 after the designators of the divisions of a written work, `Chapter XLII`) or `World War` (up to
99 after `Super Bowl`), as *the* and its ordinal when it is a regnal number (directly
after the name of a ruler of a closed list, or after a title and a name), as the letters and the cardinal after a
short name and a hyphen, and as `dash` and the cardinal after a digit group of an identifier (`SCP-045-IV`); every other
numeral, a single letter and every word made of numeral letters is left as written,
proven over every string of one to four numeral letters and over every listed name and value.

**Periods and breaks.** A suffix abbreviation keeps its period at a sentence end and consumes it mid-sentence in both
token shapes, and forces a break only before a capitalized next word; a prefix title consumes its period and removes the
tokenizer break after it; the word reading of `No.` adds a break but no span; a name suffix before a credential keeps
the name in one sentence while a sentence starter still ends it; a dotted initialism needs its period token; and each
ambiguous resolution is counted once; an ambiguous initialism is left as a word in an all-capital sentence and inside a
shouted run of capitals (at least three other capital words that cannot be initialisms), but not next to a number, a
lower-case word, punctuation or only other initialisms; an ordinary vowel-less word of a closed list (`BY`, `MY`, `WHY`,
`TRY`, `SKY`) is left as a word in such a run with two other such words.

**Symbols and apostrophes.** Operators are spoken only where whitespace or a text edge sets them apart, marks are spoken
alone or touching a word, a slash only between two plain words, where a side that is an initialism is spelled as a token
of its own would be (`missing/KIA`, `KIA/WIA`, `DOA/POW`, `CEO/CFO`, `TV/PC`, the plural `PCs/MPs`; a side that reads as
a word such as `NASA/ESA`, a mixed-case word, a one-letter side such as `A/V` and the sides of a shouted sentence that
are ambiguous stay as written, with the slash still spoken); typographic apostrophes become plain ones inside clitics
and elisions while quote marks stay; the clitic roles follow the documented classification and are recorded only on
request.

**Directives.** A directive wins over every built-in rule for the spoken form of its token while the sentence-break
edits of the abbreviation rules are still made, so the reconciled breaks equal those without directives: a skip and a
reading directive emit nothing, a replace directive emits one override span, a spell directive spells ASCII letters (and
leaves anything else as written, counted as ignored), and a pronounce directive adds a mark without a span. A directive
on a consumed token is ignored and counted, applied and ignored directives are counted separately, and unordered,
repeated, negative or out-of-range directive indices are rejected.

**Contract.** A pre-canceled token and a cancellation requested mid-pass throw `OperationCanceledException`; invalid
arguments and token lists that do not describe the text are rejected; repeated normalization is deterministic and a
custom lexicon changes the outcome.

#### Test Scenarios

##### Spans, numeric rule and separation

**Tests**: `TextNormalizer_Normalize_SuffixPeriod_IsKeptAtSentenceEndAndConsumedMidSentence`,
`TextNormalizer_Normalize_EmptyTextAndTokens_ProducesNothing`,
`TextNormalizer_Normalize_NumericTokens_AreRecognizedBeforeAbbreviations`,
`TextNormalizer_Normalize_InvisibleCharacters_AreDroppedExplicitly` (a three-row theory),
`TextNormalizer_Normalize_SpelledReplacements_AreDecidedByShape`,
`TextNormalizer_Normalize_AmpersandInitialisms_AreDecomposedWithUnchangedSpokenText`,
`TextNormalizer_Normalize_AmpersandInitialismNextToReplacement_PadsExactlyOneSpace`,
`TextNormalizer_Normalize_PluralInitialisms_AreSpelledWithClitic` (a six-row theory),
`TextNormalizer_Normalize_PluralInitialism_EmitsStemAndClitic`

The spans name the exact source characters: `St` (period kept) at a sentence end and `St.` mid-sentence, `Ave.`
(consumed) and `Blvd` (kept) for the word-plus-period token shape. `5 Ft. Worth` reads `five feet. Worth` while `No. 5`
reads both readings. In a sentence with `FBI`, `U.S.`, `Dr.`, `&`, `J.`, `5 p.m.`, `$5`, `50%` and `3 kg`, exactly
`FBI`, `U.S.`, `J.` and `p.m.` are spelled and every spelled value is a letter sequence. `AT&T's` yields the spelled
span `A T`, the symbol span `" and "` and the spelled span `T`, with the spoken text `A T and T's`; with a trademark
mark directly before `AT&T` the result is `trademark A T and T` with no double space. `other SCPs, most` yields the
spelled span `S C P` (offset 6, length 3) and the span `'s` that is not spelled, on the final `s` (offset 9), with the
spoken text `other S C P's, most`. The numeric-separation, multi-token and invisible-character-in-number rows (`50%`,
`5 million USD`, `5–10`, a number with a zero-width space) are golden rows.

##### Web addresses and identifiers

**Tests**: `TextNormalizer_Normalize_WebAddresses_AreSpokenAsTheirPieces` (a five-row theory),
`TextNormalizer_Normalize_LettersAndDigits_AreSpelledAndRead` (a three-row theory),
`TextNormalizer_Normalize_PrefixBeforeInitialismOrIdentifier_IsItsOwnWord` (a seven-row theory)

`Visit https://www.example.com/docs?id=7 today.` becomes
`Visit H T T P S:W W W dot example dot com slash docs question mark id equals 7 today.` (the colon after the scheme
stays, the two slashes are dropped); `Mail john.smith@example.com, now.` becomes
`Mail john dot smith at example dot com, now.`; the final period of `example.com.` stays the sentence's own;
`report.pdf` and `Node.js` have no span. `A4`, `B12`, `H2O` and `MP3` are read `A four`, `B twelve`, `H two O` and
`M P three`, `COVID-19` and `Catch-22` become `COVID nineteen` and `Catch twenty two`, `SCP-184` and `F-16` become
`S C P one hundred eighty four` and `F sixteen`, and `COVID19` is left alone; every spelled span is a letter sequence
and every other span is not. A lower-case prefix is a word of its own: `Near pre-SCP-035 rates.` becomes
`Near pre S C P zero three five rates.`, `anti-SCP`, `ex-FBI`, `non-US` and `pro-EU` become `anti S C P`, `ex F B I`,
`non U S` and `pro E U`, `pre-WW2` and `pre-WWII` become `pre W W two` and `pre W W I I`, `pre-SCPs` becomes
`pre S C P's`; `anti-NATO`, `post-NASA`, `pre-COVID-19`, `non-ASCII`, `T-SQL` and the shouted `PRE-SCP-035` are left
as written, and no span of these rows holds a hyphen. The remaining address and identifier rows are golden rows.

##### Roman numerals

**Tests**: `TextNormalizer_Normalize_RomanNumeralInAContext_IsReadAsACardinal` (a twenty-row theory),
`TextNormalizer_Normalize_RomanNumeralWithoutItsContext_IsLeftAsWritten` (a twenty-two-row theory),
`TextNormalizer_Normalize_LaterGroupThatIsNotACanonicalNumeral_KeepsItsSpelledReading` (a three-row theory),
`TextNormalizer_Normalize_RegnalNumber_IsTheOrdinal` (a twelve-row theory),
`TextNormalizer_Normalize_RegnalNumberLookalikes_AreLeftAsWritten` (a ten-row theory),
`TextNormalizer_Normalize_EveryRegnalNameAndValue_IsItsOrdinal`,
`TextNormalizer_Normalize_SuperBowlNumerals_AreCardinalsUpTo99`,
`TextNormalizer_Normalize_RegnalNumber_IsOneNumberSpanOverTheNumeral`,
`TextNormalizer_Normalize_EveryValueAfterEveryDesignator_IsItsCardinal`,
`TextNormalizer_Normalize_RomanNumeral_IsOneNumberSpan`,
`TextNormalizer_Normalize_HyphenatedRomanNumeral_IsLettersThenNumber`,
`TextNormalizer_Normalize_NumeralLettersWithoutAContext_AreNeverChanged` and
`TextNormalizer_Normalize_NumeralLettersAfterADesignator_AreReadExactlyWhenCanonicalFrom2To39`

`within a Class III harness`, `Type II diabetes`, `Level XX`, `Chapter IV: Part VII, Act II, Scene III.`,
`Section IX of Article XXXIX`, `Mark II tank`, `CLASS III`, `World War II`, `World War I` and `World War III` read the
cardinal after the designator (`Class three`, `Level twenty`, `Article thirty nine`, `World War one`), also before a
mark and at the end of a sentence, and `AR-II`, `MK-IV` and `SU-XXVII` become `A R two`, `M K four` and
`S U twenty seven` with no hyphen left; a single `Number` span covers the numeral and the spelled span of a name holds
letters only. `Title IX` reads `Title nine`, and `Chapter XLII`, `Part LI`, `Book XC` and `Section XL` read their
cardinal up to 99 (the narrative designators), while `Class XL`, `Level LI`, `Grade XC`, `Category LX`, `Mark XLII` and
`Size XL` stay (the technical designators keep 39); `Title I`, `Title V`, `Section L`, `Chapter I`, `Chapter C`,
`Chapter CI`, `Titles IX`, `title ix` and `Title Ix` stay. `SCP-045-IV`, `SCP-045-IX`, `SCP-045-XXXIX's`, `MK-12-3-IV`
and `ID-123-IX` read `dash` and the cardinal after the digits (`S C P zero four five dash four`), while `SCP-045-XL`,
`SCP-045-I`, `SCP-045-V`, `SCP-093-EX`, `SCP-093-D` and `SCP-093-T2` keep their spelled letters and `SCP-045-IIII`,
`SCP-045-iv` and `pre-SCP-045-IIII` stay as written; `an IV drip`, `MIX`, `CIVIL`, `DID` and `Rocky II` are never read
(owner decision: a Roman numeral is converted only in a clear context). `Super Bowl LVIII` reads
`Super Bowl fifty eight` (every value from 1 to 99 against an independent reference; `Super Bowl C`, `Super Bowl CI`,
`Super Bowl IIII` and lower case stay). A regnal number is *the* and its ordinal: `Henry VIII`, `Elizabeth II`,
`Louis XIV`, `Charles III`, `Pius XII`, `Richard III` at the end of the text, `Henry VIII's` (the span covers the
numeral alone, so the possessive stays), `Henry V`, `Pius X`, `Pope John Paul II`, `King Zog II` and `Queen Elizabeth I`
(a single `I` only after a title and a listed name); every listed name with every value from 2 to 39 against an
independent reference of the ordinals, every title with an unlisted name, and a single `I` left after every listed name
without a title. These stay as written: a single letter (`Vitamin C`, `Type D`, `Chapter I`, `Level V`, `Malcolm X`,
`Generation X`), the words and initialisms made of numeral letters (`MIX`, `CIVIL`, `DID`, `LIVID`, `MI`, `DC`, `MD`,
`CV`, `XL`, also as the word after `Class`), a numeral above 39 or not canonical (`Class XL`, `Level LVII`,
`Class IIII`, `Class VX`, `Class XXXX`, `Edward XL`, `Henry IIII`), a numeral with no designator, ruler's name or title
(`Rocky II`, `Final Fantasy VII`, `Apollo XI`, `Victoria II`, `IV fluids`), a generational suffix after a surname
(`Henry Ford II`, `Martin Luther King III`, `Louis Armstrong II`), a single `I` without a title
(`Then Henry I went home`), a single `V` or `X` before a capitalized word (`Francis X Bushman`, `Henry V Smith`),
`Henry V.` before a word (the abbreviation rule's initial), a plural or possessive designator (`Classes III`), a
lower-case or mixed-case numeral (`Class iii`, `Class Iii`, `henry viii`), a numeral that a comma, a period, a hyphen, a
line break or a second space separates from the word before it, `CD-II`, `V-neck`, `X-ray`, `T-SQL`, `AC-DC`, `WI-FI`
and the hyphen names whose numeral is a single letter, above 39 or not in capitals. The documented residue is
`King John I think so`, which reads `the first`. The listed `CD` and `LCD` keep their own spelling (`C D`, `L C D`). The
independent checks: every value from 2 to 99 with a two-letter-or-longer numeral after each of the 19 designators in
three letter cases reads the cardinal of an independent reference of the number words up to the maximum of its
designator (99 for the ten narrative designators, 39 for the nine technical ones) and nothing above it; over every
string of one to four numeral letters (2,800) alone and after a plain word nothing changes but a listed initialism, and
after `Class` exactly the canonical numerals from 2 to 39 of two or more letters are read. The golden rows `roman-*` and
the three `id-roman-*` rows of the number cases pin the same contexts.

##### Period and sentence rules

**Tests**: `TextNormalizer_Normalize_PrefixTitle_ConsumesPeriodAndSuppressesTokenizerBreak`,
`TextNormalizer_Normalize_SuffixBeforeNextWord_ForcesBreakOnlyBeforeCapitalizedWord`,
`TextNormalizer_Normalize_TitleAndNounAbbreviations_AreSpokenInFull` (an eight-row theory),
`TextNormalizer_Normalize_NewTitleAndNounRows_KeepTheSentenceStructure`,
`TextNormalizer_Normalize_TitleAndNounLookalikes_AreLeftAsWritten` (a five-row theory),
`TextNormalizer_Normalize_WorldWarInitialisms_AreSpokenAsWordsWhenStandalone` (a seven-row theory: `WWII.`, `WWI`,
`WWIII`, `WW1`, `WW2`, `WW3`, a possessive, `World War II` beside `WWII`, and the unchanged `pre-WWII`, `post-WWI`,
`WWE`, `WWW` and `WWIV`; the golden rows `acr-wwii` and `abbr-world-war` pin the same),
`TextNormalizer_Normalize_ChatAbbreviations_AreSpokenInFullOrSpelled` (a nine-row theory: `Fwiw, I agree.`,
`I think so, fwiw.`, `imo` and `imho` between commas, `BTW` and `tbh`, `afaik`, `afaict` and `iirc`, the shouted
`FWIW IMO`, the spelled `Omg` and `OMG`, and the unchanged `bat`, `tab`, `oat` and near-misses of the forms; the golden
rows `chat-*` pin the same in all three case forms),
`TextNormalizer_Normalize_CliInitialism_IsSpelledAndTheRomanLetterGuardIsUnchanged` (an eleven-row theory: `CLI`, `cli`
and `Cli` spelled `C L I`, also at the end of a sentence, the plural `CLIs`, `CLI` in an all-capitals sentence, and the
unchanged `MIX`, `CIVIL`, `DID`, `MILD`, `client`, `click`, `clip`, `Clio`, `Clive`, `clinic` and the hyphenated
`speech-cli` and `cli-tool`; the golden row `cli-spelled` pins the three case forms; the all-capitals form is spelled by
the acronym recognizer and the other two by the abbreviation table),
`TextNormalizer_Normalize_WordReading_ForcesBreakWithoutSpan`,
`TextNormalizer_Normalize_DottedInitialismWithSeparatePeriod_IsHandled`,
`TextNormalizer_Normalize_NameSuffixBeforeCredential_ConsumesPeriodAndKeepsNameTogether`,
`TextNormalizer_Normalize_AmbiguousResolutions_AreCountedOnce`,
`TextNormalizer_Normalize_ShoutedRunInMixedSentence_LeavesAmbiguousWord` (a thirteen-row theory),
`TextNormalizer_Normalize_ShoutedRunWithAVowellessWord_LeavesTheWordWithTwoOtherWords` (a sixteen-row theory)

For `Sen. Smith spoke.` the tokenizer break is suppressed and nothing is left after reconciliation.
`Maple Dr. He likes it.` forces the break before `He`, while `Maple Dr. is nice.` and `Maple Dr. 5 times.` force none.
`No. I don't know.` has no span and one forced break. In `John Smith Jr. Ph.D. spoke.` the span of `Jr.` includes its
period and no break is forced; in `Ann Lee Ph.D. M.D. spoke.` the tokenizer's break between the credentials is
suppressed; in `I met John Smith Jr. He left.` the only break is before `He`. `5 p.m. Then sleep.` yields the number
span `five` and one `Initialism` span `P M`, and `x.y` yields none. The ambiguity count is 0 for clear readings and 1
per inconclusive `They St.`. The unit-period rows (`6 ft. tall`, `He is 6 ft. Then he left.`, `180 lbs.`) and the
shouting rows (`The US team won. LET US GO NOW.`) are golden rows. `Rep. Smith voted no.`, the other new titles (`Det.`,
`Pvt.`, `Hon.`, `Msgr.`, `Fr.`, `Sec.` and the rest), `Govt.`, `Univ.`, `avg.`, `incl.` and the `Qty` forms are spoken
in full with a count of 0, a title consumes its period and leaves no break after it,
`He works for the govt. Then he left.` keeps the sentence end, and `The Rep. of Ireland`, `Wait 5 Sec. Clark`, `Hon.` or
`Fr.` or `Sec.` or `Rep.` before a lower-case word, and `Avg`, `Govt`, `Univ` and `Incl` written without their period
have no abbreviation span (the golden rows `title-rep-*`, `title-father-delegate`, `abbr-govt-univ-avg-qty` and
`abbr-qty` pin the same). The shouted-run theory pins the flagged shape (`FOR I AM CHARLES LE SORCIER!` after a
lower-case clause, a quoted `"FOR I AM THE KING OF ALL."`, evidence words on both sides of the word, an apostrophe word
`DON'T`, and `US` and `IT` as the same class) with the counter-examples that must keep the spelled reading: `10 AM`,
`the AM radio and the US FBI CIA`, `AM, FM, CD`, `AM FM CD in the US NASA ESA` (only two evidence words), a whole
`US citizens`, `he said I am tired`, `NASA alone`, and the documented limit `He yelled I AM HERE` (a short shout is not
detected). The golden rows `acr-shouted-run*` and `acr-run-*` pin the same with their sentence splits. The vowel-less
theory `TextNormalizer_Normalize_ShoutedRunWithAVowellessWord_LeavesTheWordWithTwoOtherWords` (a sixteen-row theory)
pins the ordinary vowel-less words: `NOTE BY TEST SUBJECT` after a lower-case lead-in, inside a sentence and as a whole
shouted sentence, `TRY AGAIN NOW`, `WHY DID YOU GO`, `MY HOUSE IS BURNING` and `SKY` at the end of a run read as words
with two or more other words, while `TRY AGAIN please` and `NOTE BY please` (one other word), `BY 2026` (a number ends
the run), `the US BY the book`, `Filed BY CIA FBI NSA` (initialisms are no evidence), `NOTE NYC TEST SUBJECT` (`NYC` is
not on the closed list), `Said, BY the way` and the listed ambiguous words (`He yelled I AM HERE`, `the US NASA ESA`)
keep the spelled reading.

##### Symbols and apostrophes

**Tests**: `TextNormalizer_Normalize_Operators_AreSpokenOnlyWhenSetApart` (a four-row theory),
`TextNormalizer_Normalize_Marks_AreSpoken` (a three-row theory),
`TextNormalizer_Normalize_AdjacentMarks_PadExactlyOneSpaceAndKeepOffsets`,
`TextNormalizer_Normalize_Slash_IsSpokenOnlyBetweenWords` (a three-row theory),
`TextNormalizer_Normalize_NumberSign_IsTheWordNumberOnlyAfterAWordBeforeAColonOrNumber` (a seven-row theory),
`TextNormalizer_Normalize_EditorialMarkInBrackets_IsDropped` (a six-row theory),
`TextNormalizer_Normalize_RestatedNumberInBrackets_IsDroppedOnlyWhenTheValuesMatch` (a 27-row theory),
`TextNormalizer_NumberValues_DigitsAndWordsGiveTheSameExactValue`,
`TextNormalizer_Normalize_NumberHyphenCapitalLetter_IsTheNumberAndTheSpelledLetter` (an eight-row theory),
`TextNormalizer_Normalize_DimensionSign_IsByBetweenMeasures` (an eight-row theory),
`TextNormalizer_Normalize_DimensionSign_AfterAGluedMeasureIsBy` (an eleven-row theory, listening finding L122-17:
`4m x 5m x 2m`, `10m x 10m x 10m`, `5kg x 3`, `2.5cm x 4`, `3ft × 4ft`, `1,000m x 2` read `by` and `3m x 4 = 12`
`times`, `A 10m x 10m room` keeps the plural unit; `1920x1080` and `2 x 4` unchanged; `Xbox`, `x-ray`, `0x1F`,
`let x = 5`, `5K x 3`, `10 apples x 3`, `x 5`, `2 x`, `5s x 4`, `x2`, `10mx10m` and `10m ×10m` keep the letter),
`NumericExpressionRecognizer_IsGluedMeasure_NumberWithAUnit_IsAMeasure` (the glued units of the tables, with separators
and decimals, are measures; `5K`, a plain number, `5s`, a word, a spaced measure and an over-long token are not) and the
golden row `unit-glued-dimensions`, `TextNormalizer_Normalize_Apostrophes_AreCanonicalizedOnlyInsideWords` (a four-row
theory), `TextNormalizer_Normalize_Clitics_AreClassifiedFromContext` (one row per role plus negatives),
`TextNormalizer_Normalize_LoneCapitalA_IsTheLetterOnlyAsALabel` (a seventeen-row theory, listening finding L122-19:
`Lid A`, `Plan A`, `Vitamin A`, `Grade A beef`, `Option A`, `an A`, `the A team`, `my A grade`, `the answer is A`,
`Choose A, B or C`, `in A major` and `Section A` are the spelled letter, with the other letters (`Exhibit B`, `Type O`)
unchanged; `Make A Wish`, `WHAT A DAY`, `Have A Nice Day`, `Alice Has A Cat`, `Return Of A King`, `In A Nutshell`,
`Get A Grip`, `Sing Row A Boat`, `A Lid Was Found.`, `A man came`, the lower-case `a`, a shouted sentence
(`THE LID A FITS HERE`), `A-list`, `A-team`, `I A` and `Mark A Smith` stay the article, and the text itself is never
rewritten), `TextNormalizer_Normalize_LabelLetterA_IsOneSpelledInitialismSpan` (one span at offset 4, length 1, spoken
`A`, spelled, kind `Initialism`), the Phonemes.En test
`SpeechPhonemesEn_Phonemize_LoneCapitalLetterAfterANoun_IsSpokenByItsLetterNameInBothVoices` (`Lid A` is the spelled
item `EY1`, rendered `ˈA` by Kokoro and `ˈeɪ` by Piper; the title-case `A` and the lower-case `a` are lexicon items) and
the golden rows `letter-label-after-noun` and `letter-label-title-case`,
`TextNormalizer_Normalize_CliticsNotRequested_RecordsNoCliticsButStillCanonicalizes`

Examples: `Date:  June 12th(?), done` becomes `Date:  June twelfth, done` and `(!)` is dropped while `(not?)` stays;
`One (1) wrist` becomes `One  wrist` and `3 (three) boys` `three  boys` while `three (4) girls` keeps both; a restated
decimal, number with separators or fraction is dropped the same way (`eight point five (8.5) by eleven (11) inch`
becomes `eight point five  by eleven  inch`, `three thousand (3,000)`, `one half (1/2)`, `8.5 (eight point five)`; the
value is compared exactly, so `8.50` and `2/4` match `eight point five` and `one half`) while `eight point five (8.6)`
and the end of a longer number (`twenty five (5)`, `eight point five (5)`, `one hundred and five (5)`) keep the bracket;
the digits and words parsers return the same reduced value for the same number and none for a malformed shape;
`5 m x 5 m x 5 m.` becomes `five meters by five meters by five meters.` and `3 x 4 = 12`
`three times four equals twelve` while `Let x = 5.`, `Malcolm X`, `X-ray` and `5 cats x 3` keep the letter;
`Item #: SCP-184` becomes `Item number: S C P one hundred eighty four` and `Case # 12` `Case number twelve`, while
`# 5 Reasons`, `Item # Title`, a `#` at the start of a line and `5 # 6` keep the sign; `a & b` becomes `a and b` but
`a=b` and `(+)` stay; `Brand™ rocks` becomes `Brand trademark rocks`; the two replacements of `A™®B` are `" trademark"`
and `" registered "` at offsets 1 and 2 with no double space; `he/she` becomes `he slash she` while `km/h` and `24/7`
stay; `a missing/KIA b` gives the slash span (offset 9, length 1) and then the spelled span `K I A` (offset 10,
length 3) (`TextNormalizer_Normalize_InitialismsInASlashPair_AreSpelled`, a sixteen-row theory, and
`TextNormalizer_Normalize_InitialismSlashPair_EmitsThreeSpans`). Contractions and elisions get the plain apostrophe
while a trailing `dogs’` and `‘quoted’` stay. The classification theory asserts exactly one clitic mark per row, on the
expected token, with the documented role (`n't` Not, `'re` Are, `'ve` Have, `'ll` Will, `'m` Am, `'d` Would or Had, `'s`
as Us, Is, Has and Possessive). When roles are not requested no mark is recorded but the apostrophes are still
canonicalized. The remaining operator, mark, slash and apostrophe forms are golden rows.

##### Directives

**Tests**: `TextNormalizer_Normalize_SkipDirective_EmitsNothingAndCountsApplied`,
`TextNormalizer_Normalize_ReadingDirective_SpokenAsWrittenAndCountsApplied`,
`TextNormalizer_Normalize_ReplaceDirective_EmitsOverrideSpanWithSinglePadding`,
`TextNormalizer_Normalize_SpellDirective_SpellsAsciiLettersOnly`,
`TextNormalizer_Normalize_PronounceDirective_AddsMarkWithoutSpan`,
`TextNormalizer_Normalize_DirectiveOnBuiltInToken_BeatsEveryBuiltInRule` (a four-row theory),
`TextNormalizer_Normalize_DirectiveOnConsumedToken_IsIgnoredAndCounted` (a two-row theory),
`TextNormalizer_Normalize_MixedDirectives_CountAppliedAndIgnoredSeparately`,
`TextNormalizer_Normalize_InvalidDirectiveIndices_ThrowArgumentException` (a five-row theory)

A skip directive on `US` in `US troops` leaves no span and no mark, counts one applied override and leaves the text as
written; a reading directive (value `record.noun`) behaves exactly like a skip, so the reading id never reaches the
spoken text. A replace directive on `Nginx` yields one `Override` span at offset 4, length 5, not spelled, with the
value `engine ex`, and after a trademark mark it gets exactly one separating space. A spell directive on `gif` yields
the spelled span `G I F`; on `café` it yields no span and one ignored override. A pronounce directive on `Polish` yields
a mark with the exact token range and value, no span and an unchanged text. On a symbol-bearing token, a lexicon
abbreviation, a listed acronym and an ampersand initialism a skip directive leaves no built-in span inside the token.
For a token consumed by a number match (a unit, a magnitude word) the spans equal those without the directive and one
override is ignored. Four skip directives over `US 5 kg FBI and $3 million` count two applied and two ignored. The
indices of the invalid-index theory (repeated, descending, negative, too large, extreme) are rejected without arithmetic
on the index.

##### Directive sentence breaks

**Tests**: `TextNormalizer_Normalize_DirectiveOnAbbreviation_KeepsBuiltInSentenceBreaks` (a five-row theory),
`TextNormalizer_Normalize_DirectiveOnFig_ReviewExampleHasNoSentenceBreak`,
`TextNormalizer_Normalize_DefectiveDirective_StillKeepsBuiltInSentenceBreaks` (a three-row theory)

For every row and for each of the four directive kinds (skip, replace, spell, pronounce) the reconciled breaks equal
those of the text without the directive and the sentences match the pinned literals (`See Fig. 5 for details.` is one
sentence; `We saw the plot in Fig. It was good.` splits after `Fig.`; `Hello—Dr. Smith left.` keeps its suppression).
The spans come from the directive alone and never cover a separate period token. The review example has the tokenizer
break suppressed with and without a `Say` directive. A defective directive (a spell-out of a token that is not ASCII
letters, a replacement or pronunciation without a value) is ignored and counted and still keeps the built-in breaks. The
seeded differential test over random abbreviation-rich text lives at subsystem level (see *NormalizationSubsystem
Verification*).

##### Contract: cancellation, arguments and determinism

**Tests**: `TextNormalizer_Normalize_PreCanceledToken_ThrowsOperationCanceledException`,
`TextNormalizer_Normalize_CanceledMidPass_ThrowsOperationCanceledException`,
`TextNormalizer_NormalizeAndConstructor_InvalidArguments_Throw`,
`TextNormalizer_Normalize_TokenRangeOverflowingOrOutsideText_ThrowsArgumentException` (a three-row theory),
`TextNormalizer_Normalize_SecondTokenOverflowing_ThrowsArgumentException`,
`TextNormalizer_Normalize_RepeatedAndCustomLexicons_AreDeterministic`

A canceled token throws before any work. For 1000 hand-built one-letter tokens an observer cancels the token while an
early token is visited, and the pass throws `OperationCanceledException` instead of returning a result; how many tokens
are visited is not asserted. A null collaborator or text throws `ArgumentNullException`; an empty token, overlapping
tokens, a token outside the text and a token whose end would overflow throw `ArgumentException`. Two runs over one text
agree, and a normalizer over a custom lexicon in which only `Dr.` is listed reads
`Doc Smith and Mr. Jones live on Main St.` while the default reads `Doctor Smith and Mister Jones live on Main Street.`
Cancellation during a numeric pass and under many directives is observed at the subsystem level.
