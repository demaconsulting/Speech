### Morphology Verification

#### Verification Approach

`Morphology` is verified by unit tests in
`test/DemaConsulting.Speech.Phonemes.En.Tests/LexiconSubsystemTests.Morphology.cs` (the `Morphology_*` tests) against
the real lexicon for the derivation, and with pronunciations written in the test for the sound rules, which need no
lexicon. The golden derivations are written out in the tests as theories; the statistical agreement with the dictionary
is the subsystem test (see *LexiconSubsystem Verification*).

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Isolation**: no files or network; the rules are pure functions

#### Acceptance Criteria

Seventeen regular forms are derived to the expected pronunciation (plurals `cats dogs boxes cries`, pasts
`walked wanted stopped cried`, `-ing` forms `making running`, `slowly`, `accidentally`, and the possessives and
contractions `cat's cats' they'll it'll isn't`); four words that no stem explains (`xyzzy`, `qwxzs`, the empty string
and `s`) give no derivation; the ending of a stem is chosen by its last phone (`K AE1 T` plural `K AE1 T S`, `D AO1 G`
plural `D AO1 G Z`, `B AA1 K S` plural `B AA1 K S IH0 Z`, and the past tense forms `T`, `D` and `IH0 D`); and a clitic
is attached by the last phone of its host (`AY1` + `'ll` is `AY1 L`, `IH1 T` + `'ll` is `IH1 T AH0 L`). A superlative
after a stem that ends in a stressed `NG` takes the velar stop (`S T R AO1 NG` + `-est` is `S T R AO1 NG G AH0 S T`, but
`W IH1 N IH0 NG` + `-est` does not) and a derived comparative does not; the dictionary variants of `stronger`, `longer`
and `younger` start with the one that ends in `NG G ER0`, and those of `singer`, `hanger`, `linger` and `cat` keep their
dictionary order.

#### Test Scenarios

##### Derivation from a known stem

**Tests**: `Morphology_TryDerive_RegularForm_DerivesFromStem` (a seventeen-row theory),
`Morphology_TryDerive_NoKnownStem_ReturnsFalse` (a four-row theory),
`Morphology_TryDerive_StemLookup_ReadsTheStemsFromTheLookup`,
`Morphology_TryDerive_DerivationalEnding_KeepsTheStemAndAddsTheEnding` (a seventeen-row theory),
`Morphology_TryDerive_DerivationalEnding_RefusesShortStemsUnknownStemsAndStressedEndings`

The derivational endings keep the stem and its stress and add the sound of the ending: `hideousness` is
`HH IH1 D IY0 AH0 S N AH0 S` (stem `hideous`), `happiness` and `pettiness` have the stem in `y` (`happy`, `petty`, not a
name in `i`), `fearlessness` is derived through the derived stem `fearless`, `careless`, `penniless` (`penny`) and
`merciless` (`mercy`), `merriment` (`merry`), `endurable` (`endure`, the silent `e` dropped), `detestable`, `workable`,
`regrettable` (`regret`, the doubled consonant), `reliable` (`rely`), `swimmable`, `malevolence` (from `malevolent`, the
final `T` replaced by `S`) and `defiance` (from `defiant`); the plural `kindnesses` is the inflection of `kindness`, so
an inflection still comes first. A word whose stem has fewer than three letters (`unless`, `bless`) or is unknown (a
made-up stem plus `ness`) is not derived, `presence` is derived only from the variants of `present` that end in a
reduced vowel, `N` and `T` (every derived variant ends `AH0 N S`) and `Apply` throws `ArgumentException` for the
stressed verb variant `P R IY0 Z EH1 N T`. The sound of each ending is also pinned in
`Morphology_Apply_EndingByLastPhone`.

The overload with a stem lookup reads the stems from the lookup: with a lookup that answers for the reviewed stems
`espy` (`IH0 S P AY1`), `obelisk` and `zhu` and for the dictionary otherwise, `espied` is `IH0 S P AY1 D`, `obelisks`
and `obelisk's` end `S K S`, and `zhus` is `JH UW1 Z` by the vowel-final plural path; the overload with a lexicon still
reads the dictionary alone (`espied` is `EH1 S P IY0 D`); a lookup that knows nothing gives no derivation and a null
lookup throws `ArgumentNullException`.

##### Plural of a listed word that ends in a vowel letter

**Tests**: `Morphology_TryDeriveVowelFinalPlural_ListedStem_IsTheStemWithThePluralEnding` (an eight-row theory),
`Morphology_TryDeriveVowelFinalPlural_OtherWords_AreNotDerived` (an eleven-row theory),
`Morphology_TryDeriveVowelFinalPlural_ListedPlurals_AgreeWithTheDictionaryWhereItListsRealPlurals`

`tsunamis`, `yetis`, `yogis`, `delis`, `origamis`, `emus`, `tofus` and `gnus` are the plural of their listed stem (every
variant of the stem with the plural ending), while the general `TryDerive` still refuses them (its `is` and `us` guard
is unchanged); `analysis`, `virus`, `status`, `campus`, `bonus` (no listed stem), `glass`, `cats` (another ending),
`is`, `us` and the empty string are not derived. The measurement over the dictionary's own words that end in `is` or
`us` and have a listed stem that ends in `i` or `u` is pinned: 64 of 179 `-is` words and 12 of 40 `-us` words are
reproduced, and every one of `taxis`, `skis`, `wikis`, `safaris`, `gurus`, `haikus` and `menus` agrees with the
dictionary's own entry. The rule is applied to a capitalized word too (a sentence may start with `Tsunamis`), and not to
a word written as an initialism; the corpus measurement behind that is in *WordPronouncer Verification*.

##### Sound of the ending

**Tests**: `Morphology_Apply_EndingByLastPhone` (a twelve-row theory), `Morphology_AppendClitic_ByHostLastPhone` (a
five-row theory)

##### Order of the dictionary variants

**Test**: `Morphology_OrderVariants_ComparativeInNg_StartsWithTheVelarStop` (a seven-row theory)
