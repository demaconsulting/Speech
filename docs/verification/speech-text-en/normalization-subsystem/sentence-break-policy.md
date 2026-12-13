### SentenceBreakPolicy Verification

#### Verification Approach

`SentenceBreakPolicy` and `CliticClassifier` are verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/NormalizationSubsystem/SentenceBreakPolicyTests.cs` and
`CliticClassifierTests.cs`.
The unit is internal and reached through `InternalsVisibleTo`. The tests use the real classes and a real
`AlignedTextBuilder` and no mock or fake. The policy tests write tokens by hand, with the tokenizer's sentence starts
placed exactly where each case needs them, so they do not depend on the tokenizer's opinion; the builder is then asked
for the forced and suppressed breaks. The clitic tests use the real tokenizer through the `NormalizationHarness`
helper and the embedded clitic word lists, and check the marks that the builder collected. The way the normalizer uses
the two classes is verified in the *TextNormalizer Verification* and, for the break edits of whole texts, at subsystem
level.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: no test needs network access or files

#### Acceptance Criteria

- **Period and break by role**: a suffix that ends a sentence keeps its period, makes no edit, a suffix or word reading
  forces a break before a joined capitalized word and never before a lower-case one, a prefix consumes its period and
  suppresses the tokenizer's break after it, a free or place abbreviation follows the tokenizer and the end of the text,
  a name suffix that continues a name behaves like a prefix, a number after the period belongs to the abbreviation's
  sentence unless the role is the word reading, and a closing bracket after the period is looked through
- **Token search**: the first token at or after an offset is found, also for an empty token list
- **Clitic roles**: each clitic is classified from its spelling and the words around it, in every apostrophe style, and
  only the tokens that are clitics are marked, in order; a token that a directive names is not marked; and clitics are
  marked only when the normalizer is asked to
- **Contract**: null arguments are rejected

#### Test Scenarios

##### Period and break edits by role

**Tests**: `SentenceBreakPolicy_Apply_SuffixBeforeTokenizerBreak_KeepsThePeriod`,
`SentenceBreakPolicy_Apply_SuffixBeforeNextWord_ForcesABreakOnlyBeforeACapital`,
`SentenceBreakPolicy_Apply_Prefix_ConsumesThePeriodAndSuppressesTheTokenizerBreak`,
`SentenceBreakPolicy_Apply_SuffixContinuingTheName_BehavesLikeAPrefix`,
`SentenceBreakPolicy_Apply_WordRole_ForcesABreakBeforeACapital`,
`SentenceBreakPolicy_Apply_ClosingBracketAfterThePeriod_IsSkipped`,
`SentenceBreakPolicy_Apply_FreeAndPlaceRoles_FollowTheTokenizerAndTheTextEnd`,
`SentenceBreakPolicy_Apply_NumberAfterThePeriod_ConsumesThePeriodUnlessTheRoleIsAWord`

In `I live on Main St. It is nice.` with the tokenizer's break before `It`, the suffix keeps its period and no break is
forced or suppressed. In `Maple Dr. He likes it.` the suffix forces a break at `He` and keeps the period, and in
`Maple Dr. is nice.` it forces nothing and consumes it. In `Sen. Smith spoke.` the prefix consumes the period and
suppresses the break at `Smith`, so the reconciled break list is empty. In `Jr. Ph.D. spoke.` the suffix
that continues the name suppresses the break at `Ph.D.` and consumes the period, and without it it keeps the
period and suppresses nothing. In `No. I don't know.` the word reading keeps the period and forces a break at `I`. In
`(See Main St.) It is.` the closing bracket after the period is skipped and the tokenizer's break before `It` is
respected. A free abbreviation before a lower-case word consumes its period, and before a break keeps it; at the
end of the text a place abbreviation keeps the period and a prefix consumes it. In `Hwy. 101 was closed.` a suffix
consumes the period and suppresses the break before `101`, and the word reading keeps the period and suppresses nothing.

##### Token search and contract of the policy

**Tests**: `SentenceBreakPolicy_FirstTokenAtOrAfter_FindsTheFirstTokenFromTheOffset`,
`SentenceBreakPolicy_Apply_NullArguments_Throw`

Over tokens at 0, 3 and 6 the offsets 0, 1, 3, 4, 6, 7 and 100 give the indices 0, 1, 1, 2, 2, 3 and 3, and
an empty token list gives 0. A null text or a null builder throws `ArgumentNullException`.

##### Clitic roles

**Tests**: `CliticClassifier_Mark_CliticToken_IsClassifiedFromContext`,
`CliticClassifier_Mark_SeveralOrNoClitics_AreMarkedInOrder`,
`CliticClassifier_Mark_DirectiveOnTheClitic_IsNotClassified`,
`CliticClassifier_TryGetClitic_RecognizesTheSpellingOfAClitic`,
`CliticClassifier_IsApostrophe_RecognizesEveryApostropheStyle`,
`CliticClassifier_Mark_NullArguments_Throw`, `NormalizationEngine_Normalize_Clitics_AreClassifiedOnlyWhenRequested`

`don't`, `we're`, `we've`, `we'll`, `I'm` and `I'd` give *Not*, *Are*, *Have*, *Will*, *Am* and *Would*; `I'd better` is
*Had*; `It's cold` is *Is*, `It's been cold` and `He's never been` are *Has*, `Let's go` is *Us*, `John's book` is
*Possessive* and `John's going home` is *Is*; the same holds with the typographic apostrophe. Exactly one clitic is
marked in each case, on its token. A text with no clitic has no mark, and `It's cold and I don't mind` is marked
*Is* then *Not*, in order. A skip directive on the `n't` token leaves it unmarked. The spelling test gives the fixed
role of `n't`, `N’T`, `'re`, `'ve`, `'ll`, `'m`, the provisional *Is* and *Would* of `'s`, `’S`, `'d`, and no clitic for
`'x`, `s`, a whole word such as `don't` and `''s`. The five apostrophe styles are recognized and a double quote and a
letter are not. A null word list, text or builder is rejected. In the normalizer, `It's cold and I don't mind` has the
roles *Is* and *Not* when clitics are requested and none otherwise.
