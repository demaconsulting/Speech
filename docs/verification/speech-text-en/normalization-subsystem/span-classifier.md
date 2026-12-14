### SpanClassifier Verification

#### Verification Approach

`SpanClassifier` and `TextPreparer` are verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/SpanClassifierTests.cs` and `TextPreparerTests.cs`. The
unit is internal and reached through `InternalsVisibleTo`. It needs no word list and has no collaborator, so the tests
call the real static methods and no mock or fake exists. The classifier tests render the pieces of a text as
`text/Shape` pairs, so the expectations state shape only and never mention a reading; the property test checks the
structure of the pieces of hostile texts directly. The preparer tests compare the folded view and the invisible runs.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files

#### Acceptance Criteria

- **Cutting**: a chunk loses its brackets, quotes and trailing punctuation as one-character pieces and keeps its core as
  one piece; an emoticon, an entity, an ellipsis between words and an em dash between words are cut as documented; an
  empty or all-white-space text has no pieces
- **Shapes**: digit groups have the shape of their separator (thousands, decimal, dotted, dashed, slash, colon, times,
  power, exponent, mixed), numbers glued to letters, a percent sign, an ordinal suffix or a hex form have their own
  shape, and word-like cores have the shape of their characters (case, Roman letters, camel case, letters with digits,
  compounds, hyphens, dotted names, addresses, paths, flags, hashes, tags, entities, emoticons, symbols)
- **Prefix**: a glued sign, currency sign, hash, approximation sign or version `v` is recorded as the prefix and the
  shape describes the rest
- **Structure**: for any text the pieces are ascending, disjoint, inside the text, free of white space, and only white
  space lies between them
- **Preparation**: a plain text returns the same string and no run; look-alikes fold one unit for one unit; an en dash
  before a number is a minus sign unless a number comes before it; invisible
  characters are white space of the view and one run per kind; a joiner is a space only between letters or digits; a
  combining mark is dropped only after a digit
- **Contract**: a null text is rejected by both classes and a canceled token stops the classification of a long text

#### Test Scenarios

##### Cutting a chunk into pieces

**Tests**: `SpanClassifier_Classify_ChunkPunctuation_IsSplitIntoPieces`,
`SpanClassifier_Classify_EmptyOrWhitespaceText_HasNoPieces`

The theory covers the split of `Dr.`, a trailing comma, brackets, `(?)`, `e.g.,`, `U.S.`, quotes, the sentence of issue
#128 (`(~1400km), with ~10m of`), `May 5, 2024` (three chunks, the comma its own piece), `WINDS...30 MPH` (the
ellipsis is a `Symbol` piece between two words), `.TONIGHT...Clear.`, a single quote before a capital (`'St. Louis`,
`‘Mr. Jones`) and the no-break space, tab and newline as separators. An empty text and a blank text have no
pieces.

##### Shape of numbers

**Tests**: `SpanClassifier_Classify_Numbers_HaveTheShapeOfTheirGroups`,
`SpanClassifier_Classify_PrefixedNumber_RecordsThePrefixLength`

`1066` is `Digits`, `1,234` and `1,234.50` are `Number`, `3,14` and `1.234,5` are `NumericMixed`, `3.14`, `.5` and
`192.168.0.1` are `Dotted`, `07/12/2026` and `3/4` are `Slash`, `2026-12-07` and `9–5` are `Dashed`, `5:30` is `Colon`,
`1920x1080` is `Times`, `10^100` is `Power`, `3e-4` and `1e5` are `Scientific`, `1st` and `22ND` are `Ordinal`, `5kg`,
`10K`, `5:30pm` and `100km/h` are `DigitsLetters`, `50%` is `Percent`, `1989's` is `ApostropheS`, and `0xFF` and
`a1b2c3d4e5` are `Hex`. `$5.50`, `-5`, `~10m`, `#5`, `v1.2.3` and `€1.200,50` have prefix length 1 and the shape of the
rest, and `5` has prefix 0; the piece always covers the whole text.

##### Shape of words and code-like text

**Tests**: `SpanClassifier_Classify_WordLikeCores_HaveTheShapeOfTheirCharacters`

Ordinary words, `don't` and a lone `A` are `Word`; `FBI` and `NASA` are `Capitals`; `IV`, `I` and `MD` are `Roman`;
`getUserId`, `iPhone`, `McDonald's` are `Camel`; `H2O` and `A4` are `LetterDigit`; `CEO's` is `ApostropheS`; `he/she`,
`TCP/IP`, `AT&T`, `TL;DR` are `Compound`; `well-known` and `COVID-19` are `Hyphenated`; `example.com`, `settings.json`
and `my-site.dev` are `Domain`; `https://example.com/a` and `www.example.com` are `Url`; `name@example.com` is `Email`;
`src/Foo/Bar.cs` is `Path`; `--no-restore` and `-v` are `Flag`; `#sunset` and `#ff8800` are `Hash`; `<b>`,
`<package-id>` and `<0-903>` are `Tag`; `&amp;` is `Entity`; `<3`, `:)` and `;-)` are `Emoticon`; `parse_input` and `C#`
are `Mixed`; `&&`, `--` and a snowman are `Symbol`.

##### Structure and contract of the classifier

**Tests**: `SpanClassifier_Classify_AnyText_PiecesAreDisjointWhitespaceFreeAndOrdered`,
`SpanClassifier_Classify_CanceledToken_ThrowsOperationCanceledException`,
`SpanClassifier_Classify_NullText_ThrowsArgumentNullException`

Four hostile texts (the issue #128 sentence, runs of punctuation and symbols, surrogate pairs with zero-width characters
and combining marks, and repeated separators and signs) give pieces that are positive in length, ascending, inside the
text and free of white space, with only white space between them and after the last one. A text of more than twice the
cancellation interval in chunks throws `OperationCanceledException` for a canceled token, and a null text throws
`ArgumentNullException`.

##### Look-alike folding

**Tests**: `TextPreparer_Prepare_PlainText_ReturnsTheSameStringAndNoRuns`,
`TextPreparer_Prepare_LookAlikeCharacters_AreFoldedOneUnitForOneUnit`

`It costs $5.50 on 7/12/2026, ok?` returns the very same string and no run. Full-width digits and letters, Arabic-Indic,
extended Arabic-Indic and Devanagari digits and the minus sign fold to `50`, `Ab`, `3`, `7`, `12` and `-5`, with the
view as long as the text and no run.

##### En dash as a minus sign

**Tests**: `TextPreparer_Prepare_EnDashBeforeANumber_IsAMinusSignUnlessANumberPrecedesIt`

`from –107.4°C`, `–5 degrees`, `to –.5`, `(–3)` and the dash after an opening quote fold to the hyphen (`-107.4°C`), and
`Highs of –5 to –10` folds both dashes. `5 –10`, `2020 –2024` and `20°C –10°C` (a number before the dash), `5–10`
and `Mon–Fri` (glued to the word before), `it – 5` (a space after the dash), `it –x` and a dash at the end keep the en
dash. The view is as long as the text and has no run.

##### Invisible characters

**Tests**: `TextPreparer_Prepare_InvisibleCharacters_AreWhitespaceOfTheViewAndSpokenAsNothing`,
`TextPreparer_Prepare_ConsecutiveInvisibleCharacters_FormOneRunPerKind`,
`TextPreparer_Prepare_JoinerBetweenLetters_IsSpokenAsOneSpace`,
`TextPreparer_Prepare_CombiningMark_IsDroppedOnlyAfterADigit`,
`TextPreparer_IsDroppedCharacter_ListsTheFormatCharacters`, `TextPreparer_Prepare_NullText_ThrowsArgumentNullException`

A zero-width space, a soft hyphen, a byte-order mark and a bidirectional control each become one space of the view and
one run that is spoken as nothing. Three consecutive zero-width spaces are one run of length three, and two separated by
a letter are two runs. A joiner or non-joiner between two letters is one run that is spoken as a space, and a joiner at
the start of the text or beside a white space is kept with no run. A combining mark after a digit is dropped and one
after a letter is kept. The soft hyphen, zero-width space, word joiner, byte-order mark, direction marks and
bidirectional controls are the dropped characters; the joiner, a letter and a space are not. A null text is rejected.
