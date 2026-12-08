### KokoroPhonemeVocabulary Verification

#### Verification Approach

`KokoroPhonemeVocabulary` is verified by automated unit tests in
`test/DemaConsulting.Speech.Onnx.Kokoro.Tests/ModelManagementSubsystem/KokoroPhonemeVocabularyTests.cs`
against this package's own embedded `Resources/kokoro-v1.0-tokenizer.json` resource. Token ids
asserted (`'a'` = 43, `'z'` = 68) were confirmed directly against that embedded resource, not
assumed; `'B'` was confirmed absent from the same vocabulary, standing in for a
phonemizer-produced character the model has no embedding for.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Onnx.Kokoro.Tests`
- **Isolation**: no test requires network access; every test uses the same embedded vocabulary
  resource shipped in the production assembly

#### Acceptance Criteria

Known, in-vocabulary characters convert to their confirmed token ids, in order; a character absent
from the embedded vocabulary is silently dropped rather than throwing or inserting a placeholder
id; an empty phoneme string returns an empty token id list; a phoneme string longer than
`MaxPhonemeTokens` is truncated to exactly that many token ids; `PadTokenId` is the constant value
`0`; a `null` phonemes argument throws `ArgumentNullException`; and `LastSpokenSonorantIndex` gives the index of the
last spoken symbol when it is a sonorant, past closing punctuation and modifier marks, and -1 for an obstruent, an
unknown id and a sequence with nothing spoken, with every symbol of the vocabulary classified in exactly one category.

#### Test Scenarios

##### Known characters convert to their confirmed token ids, in order

**Test**: `ToTokenIds_KnownChars_ReturnsConfirmedIdsInOrder`

##### An unknown character is skipped rather than substituted

**Test**: `ToTokenIds_UnknownChar_IsSkipped`

##### An empty string returns an empty token id list

**Test**: `ToTokenIds_EmptyString_ReturnsEmptyList`

##### A null phonemes argument throws ArgumentNullException

**Test**: `ToTokenIds_NullPhonemes_ThrowsArgumentNullException`

##### A phoneme string longer than MaxPhonemeTokens is truncated

**Test**: `ToTokenIds_LongerThanMaxPhonemeTokens_IsTruncated`

##### PadTokenId is zero

**Test**: `PadTokenId_IsZero`

##### The index of the last spoken sonorant is found past closing punctuation and marks

**Test**: `LastSpokenSonorantIndex_SonorantFinalPhonemes_ReturnsTheIndexOfTheSonorant` (a `[Theory]`)

Phoneme strings that end in a vowel, nasal, liquid or glide, behind a period, a quote mark, a stress mark, a length
mark, an intonation arrow, a palatalization, aspiration or rounding mark, or ending in the lateral `ʎ` or the rhotic
`r`, give the index of that sonorant (for example `nˈIn.` gives 3 and `nʲ.` gives 0).

##### A final obstruent, an empty sequence and an unknown id give -1

**Tests**: `LastSpokenSonorantIndex_ObstruentFinalOrEmptyPhonemes_ReturnsMinusOne` (a `[Theory]` over plosive,
fricative, affricate and flap endings, a plosive with a modifier such as `tʰ.`, a sequence with only punctuation or
modifiers and the empty string), `LastSpokenSonorantIndex_UnknownTokenId_ReturnsMinusOne`

##### Every symbol of the vocabulary is classified in exactly one category

**Tests**: `LastSpokenSonorantIndex_VocabularySymbols_AreEachClassifiedInExactlyOneCategory`,
`LastSpokenSonorantIndex_EveryVocabularySymbol_FollowsItsCategory`

The symbols of the embedded `tokenizer.json` are read and each must be in exactly one of the categories sonorant,
obstruent, punctuation, modifier and other; a symbol added by a vocabulary change fails the first test with its
code point. The second test checks, for every symbol alone, after a plosive and after a sonorant, that the answer
follows the category (a sonorant is found where it stands, an obstruent and the pad symbol give -1, punctuation and
modifiers are skipped).

##### A null id sequence throws ArgumentNullException

**Test**: `LastSpokenSonorantIndex_NullIds_ThrowsArgumentNullException`
