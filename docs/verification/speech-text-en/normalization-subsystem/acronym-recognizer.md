### AcronymRecognizer Verification

#### Verification Approach

`AcronymRecognizer` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/AcronymRecognizerTests.cs`. The unit is a pure
function of one token's characters and the shouting-guard flag, so the tests pass tokens as strings directly:
no tokenizer, no text and no other unit is involved. The shipped lexicon (the real embedded `acronyms.tsv`)
is used for the behavior of the product, and small custom tables parsed from strings for the loader. The
case-sensitive behavior, which is the reason the unit exists, is checked with case pairs. The sentence-level
shouting rows (`acr-shouting-per-sentence` and the other initialism rows) are rows of the golden file run by the
subsystem tests (see *NormalizationSubsystem Verification*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files; the shipped lexicon is immutable and shared

#### Acceptance Criteria

**Recognition.** The listed initialisms are recognized in their exact case only (`US`, `FBI` yes; `us`, `Us`, `It` no);
a recognized token is spoken as its capital letters separated by spaces, including the rule-spelled `NYC`; in an
all-capital sentence an ambiguous form (`US`, `IT`, `AM`) and a rule-spelled form (`NYC`) are left alone while an
unambiguous listed form (`FBI`) and a dotted form (`U.S.`) are still spoken; capitals with a vowel (`NASA`),
Roman-numeral-shaped ones (`MMMM`), a single letter, over-long tokens and malformed dotted or ampersand shapes
are not initialisms; dotted letter forms are spoken upper-cased and spaced and report whether the token carries the
final period; ampersand forms are spoken group by group with `and` and keep a possessive tail; the plural of a listed or
vowel-less initialism (`SCPs`, `CDs`, `URLs`, `MPs`) is recognized with the stem spoken and the plural flag set, also in
a shouted sentence, while the plural of an acronym read as a word (`NASAs`, `UFOs`), a Roman-numeral shape (`MCs`), a
mixed-case form (`PhDs`), a single letter and an over-long stem is not.

**Lexicon.** The loader builds a custom lexicon that the recognizer then uses exactly; malformed rows are rejected with
an error naming the one-based line number; a null reader throws; and racing first uses of the default lexicon all give
the documented recognitions.

#### Test Scenarios

##### Recognition

**Tests**: `AcronymRecognizer_TryRecognize_CaseVariants_AreCaseSensitive` (an eight-row theory: `US`, `FBI` and `CLI`
are recognized, `us`, `Us`, `It`, and the lower-case `cli` and capitalized `Cli`, which the abbreviation table spells
and this unit does not, are not), `AcronymRecognizer_TryRecognize_Initialism_IsSpokenLetterByLetter` (`FBI`, `ASAP`,
`NYC` and the reviewed initialisms that the pronunciation dictionary has as words or names, `KIA`, `MIA`, `POW`, `ETA`,
`WWI` and `WWII`, and `CLI`, whose Roman-numeral letters and vowel hide it from the rule for unlisted capitals),
`AcronymRecognizer_TryRecognize_ShoutingSentence_LeavesAmbiguousAndRuleSpelledForms`,
`AcronymRecognizer_TryRecognize_TokensThatAreNotInitialisms_AreNotRecognized` (a forty-two-row theory: `NASA`, two
Roman-numeral shapes (`MMMM` among them), the Roman-numeral-shaped words `MIX`, `CIVIL`, `DID` and `MILD` that the guard
keeps as words, `A`, a six- and a seven-letter vowel-less token, `Nyc`, `U..S`, `U,S.`, `a&b`, `ABCDE&F`, and the
plurals that are not initialisms: `NASAs`, `NATOs`, `UFOs`, `IQs`, `GIs`, `MCs`, `VMs`, `PhDs`, `Ms`, `As` and a
seven-letter stem, and the prefixed shapes below), `AcronymRecognizer_TryRecognize_DottedLetters_AreSpelled` (`U.S.`,
`p.m.` and `U.S`, with the period flag), `AcronymRecognizer_TryRecognize_AmpersandForms_AreSpelledWithAnd` (`AT&T`, the
typographic possessive `AT&T’s` and `A&B&C`), `AcronymRecognizer_TryRecognize_PluralInitialism_IsSpelledWithPluralFlag`
(a ten-row theory: `SCPs`, `CDs`, `URLs`, `MPs`, `IDs`, `ATMs`, `DVDs`, `ETAs`, `KIAs`, `USAs`: the stem is spoken and
`Plural` is set), `AcronymRecognizer_TryRecognize_PluralInShoutingSentence_IsStillRecognized` (`USs` in a shouted
sentence), `AcronymRecognizer_TryRecognize_PrefixedInitialism_IsTheTailSpokenAfterTheWord` (a nine-row theory:
`anti-SCP`, `pre-SCPs`, `ex-FBI`, `non-US`, `post-NSA`, `co-CEO`, `Pro-EU`, `pre-WWII` and `post-WWI`, with the spoken
tail, the prefix length and the plural flag),
`AcronymRecognizer_TryRecognize_PrefixedInitialismInShoutingSentence_IsStillRecognized` (`non-US` in a shouted
sentence), `AcronymRecognizer_Shapes_AmbiguousAndInitialismForms_AreDistinguished` (a twenty-two-row theory: the four
ambiguous forms `AM`, `US`, `IT`, `POW` are ambiguous and have the shape of an initialism; `FBI`, `CLI`, `HTTP`, `NYC`,
`TV` and the Roman-numeral-shaped `MIX` have the shape but are not ambiguous; `FOR`, `CHARLES`, `NASA`, `LE`, the
vowel-less words `BY`, `MY`, `WHY`, `SKY` and `PSYCH`, a lower-case `am` and a single letter have neither),
`AcronymRecognizer_IsVowellessWord_MatchesTheClosedListWholeAndInAnyCase` (a twenty-four-row theory: the words of the
list in capitals, lower case and mixed case, never shaped like an initialism, and not `NYC`, `TV`, `FBI`, `US`, `BYE`,
`MYTHS`, `RHYTHM`, a single letter and the empty string) and
`AcronymRecognizer_TryRecognize_VowellessWord_IsSpelledUnlessTheSentenceIsShouted` (`BY` is `B Y` outside a shouted
sentence and left alone inside one, as any other vowel-less token; `by` and `By` are never recognized)

With the shouting guard on, `US`, `IT`, `AM` and `NYC` are not recognized while `FBI` and `U.S.` are; with it off, `US`
is recognized. The plural and the prefixed form are recognized even with the guard on, because the lower-case `s` or
prefix shows the sentence is not shouted. `WWI` and `WWII` are listed (`W W I`, `W W I I`) for the recognizer's own use
and the prefixed forms; the text normalizer reads a standalone one as words through the abbreviation table. A prefix
before an acronym read as a word (`anti-NATO`, `post-NASA`, `non-ASCII`, `pre-COVID`), a mixed-case name (`Wi-Fi`,
`X-Men`, `e-mail`), an all-capital prefix (`T-SQL`, `PRE-SCP`), a missing or doubled prefix (`-SCP`, `pre-`,
`pre--SCP`), a longer chain (`pre-SCP-035`, `pre-SCP-related`), a nine-letter prefix and a prefix with a digit are not
initialisms (the same theory as the other non-initialisms, forty-two rows).

##### Lexicon loader and concurrent first use

**Tests**: `AcronymRecognizer_FromTsv_CustomLexicon_IsUsed`,
`AcronymRecognizer_FromTsv_MalformedRow_ThrowsInvalidDataExceptionNamingTheLine` (a seven-row theory),
`AcronymRecognizer_FromTsvAndDefault_NullReaderAndConcurrentFirstUse_BehaveAsDocumented`

A custom table with comments, a blank line and CRLF endings lists `NASA` (recognized as listed) and an
ambiguous `XY` (left alone when the sentence is shouted). The malformed tables have a wrong column count, a
lower-case form, an empty form, an empty spoken text, a spoken text with surrounding whitespace, an unknown
ambiguity value and a duplicate form (reported on line 3, the others on line 2). A null reader throws, and
thirty-two tasks using the default lexicon for the first time at once all recognize `US` as `U S` and `us` as no
initialism; whether the default is one shared, lazily created instance is a design choice and is not asserted.
