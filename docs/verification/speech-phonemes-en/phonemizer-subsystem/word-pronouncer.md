### WordPronouncer Verification

#### Verification Approach

`WordPronouncer` is verified by unit tests in `test/DemaConsulting.Speech.Phonemes.En.Tests/PhonemizerSubsystemTests.cs`
(the `WordPronouncer_*` tests) that construct it over the real lexicon, reading tables and letter-to-sound converter,
which its design documents as its collaborators, and call `Pronounce` for single words, asserting the pronunciation and
the source.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Isolation**: no files or network; the pronouncer is immutable

#### Acceptance Criteria

`record` with the reading `record.noun` is `R EH1 K ER0 D` from the reading, without a reading `R AH0 K AO1 R D` from
the lexicon; `unfollowed` is `AH0 N F AA1 L OW0 D` from the morphology; `Zorblax` comes from the letter-to-sound model;
`unfollow` is derived by prefix and stem with the source morphology and `under` stays a dictionary word; `café` equals
`cafe`; `full-time` is `F UH1 L T AY2 M` (a primary stress on the first part only, the compound break after `full`),
`state-of-the-art` has no primary stress on `of` and `the`, `wi-fi` is the closed dictionary spelling; `co-operate` and
`non-fiction` take the stress of the closed spelling (the primary stress on the root) and `re-enter`, `pre-war`,
`ex-wife` keep the primary stress on the root after the weak prefix (the compound golden of the rendering subsystem pins
all of them); `stronger` is `S T R AO1 NG G ER0` (the dictionary lists it with and without the `G`) and `singer` is
`S IH1 NG ER0`; and a word with characters outside the Latin alphabet has no pronunciation; `nobly` is `N OW1 B L IY0`
with the source lexicon where the dictionary lists `N AA1 B L IY0`, which a pronouncer built without corrections still
returns; `mic` is `M AY1 K` in any case and its forms `mics`, `mic's`, `mic’s` and `mic'd` end `K S` and `K T` from the
additions, while `mick`, `Mick`, `mickey`, `Mickey's`, `mike`, `microphone`, `microwave` and `mice` are the
dictionary's; `vehicle`, `Vehicle`, `vehicle's`, `vehicle’s`, `vehicles` and `vehicles'` are `V IY1 IH0 K AH0 L` (with
`Z` for the plural and the possessives) from the corrections, without the `h` that the dictionary lists first (a
pronouncer without corrections has `V IY1 HH IH0 K AH0 L`, and `vehicles'` with a wrong vowel), while `vehicular`,
`vehement`, `vehemently`, `behemoth` and `prohibit` are the dictionary's; `Zhu`, `zhu` and `ZHU` are `JH UW1` from the
correction (the dictionary's `ZH UW1` is kept by a pronouncer without corrections) and `Zhu's`, `Zhu’s` and `Zhus` are
`JH UW1 Z` from the additions, while `Zhou`, `Zhao` and `Zhang` are the dictionary's; `VTOL`, `vtol`, `VTOL's` and
`VTOLs` are `V IY1 T AA2 L` (with `Z` for the forms) and `eVTOL`, `evtol`, `eVTOLs` and `eVTOL's` are
`IY2 V IY1 T AA2 L` (with `Z` for the forms), from the additions (the plural and the possessive of `VTOL` by the
initialism rule, source lexicon), where a pronouncer without additions spells `VTOL` (`V IY1 T IY1 OW1 EH1 L`) and
guesses `eVTOL`, while `VSTOL` and `USGS` are still spelled and `STOL` and `TOL` are the dictionary's; `succubi` and
`Succubi` are `S AH1 K Y AH0 B AY2` and `incubi` `IH1 N K Y AH0 B AY2` from the additions (source lexicon), where a
pronouncer without additions guesses `S UW0 K UW1 B IY0`, while `succubus` and `incubus` stay with the letter-to-sound
model and `cacti`, `fungi`, `alumni`, `stimuli`, `nuclei` and `papyri` are unchanged; `besmirch` is `B IH0 S M ER1 CH`
(the root stressed, not the prefix) and its forms `besmirched` (`... CH T`), `besmirches` (`... CH IH0 Z`) and
`besmirching` (`... CH IH0 NG`) come from the additions, which a pronouncer without additions guesses with the
letter-to-sound model, while the dictionary's `beseech`, `bespoke`, `bedraggled`, `bestow`, `betray` and `bemoan` are
the dictionary's; the seven narrow, single-entry corrections `legit` (`L AH0 JH IH1 T`), `figuratively`
(`F IH1 G Y ER0 AH0 T IH0 V L IY0`), `evacuate` (`IH0 V AE1 K Y UW0 EY2 T`), `gravest` (`G R EY1 V AH0 S T`),
`alchemist` (`AE1 L K AH0 M IH0 S T`), `espy` (`IH0 S P AY1`) and `immeasurable` (`IH0 M EH1 ZH ER0 AH0 B AH0 L`) are
read as corrected in any case of the first letter (source lexicon), a pronouncer without corrections has the
dictionary's first variants (`L EH1 JH IH0 T`, `G R AE1 V AH0 S T`, `EH1 S P IY0` and so on), and the related words
`espionage`, `espresso`, `spy`, `spied`, `graveyard`, `gravely`, `graves`, `gravity`, `legitimate`, `evacuated`,
`evacuee`, `evaluate`, `measurable`, `figurative` and `alchemy` are the dictionary's; the four narrow, single-word
additions `erasure` (`IH0 R EY1 SH ER0`), `servitor` (`S ER1 V AH0 T ER0`), `gibbous` (`G IH1 B AH0 S`) and `obelisk`
(`AA1 B AH0 L IH2 S K`) are read as reviewed (source lexicon), a pronouncer without additions guesses them with the
letter-to-sound model (`EH1 R AH0 S UH0 R`, `S ER0 V AY1 T ER0`, `G IH0 B UW1 S`, `OW1 B AH0 L IH0 S K`), and the
dictionary's `erase`, `erasers`, `erasing`, `servitude`, `gibbon` and `obedient` are unchanged; `agave` is
`AH0 G AA1 V IY0` and `aquiver` `AH0 K W IH1 V ER0` from the additions (source lexicon), as are `papyrus`
(`P AH0 P AY1 R AH0 S`), `papyri` (`... R AY2`) and the possessive and plural (`... S IH0 Z`), each by its own row,
which a pronouncer built without additions guesses with the letter-to-sound model; the British spellings `manoeuvring`,
`manoeuvre`, `analyse`, `civilisation`, `oesophagus`, `paediatric`, `calibre` and `anaemia` are the dictionary
pronunciations of their American spellings (source morphology), and the same words written with a capital are left to
the letter-to-sound model; `Rhinemouth` is `R AY1 N M AH0 TH` and `Tynemouth` ends in `M AH0 TH` (source morphology),
`Portsmouth` is the dictionary's, and the lower-case `loudmouth` keeps the full vowel; `tsunamis`, `yetis`, `yogis`,
`delis`, `emus` and `tofus`, which the dictionary lacks and whose stem it lists with a final `i` or `u`, are the stem
with the plural ending `Z` (source morphology: `tsunamis` is `T S UW0 N AA1 M IY0 Z`, not the letter-to-sound guess
`T S UW1 N AH0 M IH0 S`), while the capitalized `Tsunamis` stays on the letter-to-sound path and the listed `taxis`,
`menus`, `Willis`, `Paris`, `Alexis`, `bonus`, `status`, `gurus`, `basis`, `analysis`, `virus`, `campus` and `glass`
keep the dictionary's pronunciation. `AICs`, `AIC's`, `AIC’s`, `AICs'` and `AICs’` are the letter names of `AIC`
(`EY1 AY1 S IY1`) and `Z` with the source spelled, `USGSs` and `USGS's` end in `IH0 Z`, and `GIFs` and `UAVs` are their
stems and the ending (spelled, where they were letter-to-sound guesses); `Is`, `As`, `Its`, `PCs`, `CDs`, `IDs`, `AIs`,
`NASAs`, `LEGOs`, `UFOs`, `OKs`, `ABCs`, `CEOs`, `PhDs`, `iOS` and the lower-case `aics` keep the source they had, and
the shouted `AICS` is still the four letter names.

#### Test Scenarios

##### Priority list

**Tests**: `WordPronouncer_Pronounce_ByPriority_ReportsTheSourceUsed`,
`WordPronouncer_Pronounce_ComparativeInNg_TakesTheVariantWithTheVelarStop`,
`WordPronouncer_Pronounce_LexiconCorrection_BeatsTheDictionaryEntry`,
`WordPronouncer_Pronounce_LexiconAddition_PronouncesAWordTheDictionaryLacks`,
`WordPronouncer_Pronounce_ClippedWordMic_IsReadLikeMikeInEveryForm`,
`WordPronouncer_Pronounce_VehicleCorrections_DropTheHInEveryFormAndLeaveRelatedWordsAlone`,
`WordPronouncer_Pronounce_VtolAdditions_AreReadLikeAWordInEveryForm`,
`WordPronouncer_Pronounce_LatinPluralAdditions_AreStressedOnTheFirstSyllable`,
`WordPronouncer_Pronounce_NameZhu_IsReadWithTheEnglishApproximationOfPinyinZh`,
`WordPronouncer_Pronounce_BesmirchAdditions_StressTheRootAndLeaveListedBeWordsAlone`,
`WordPronouncer_Pronounce_SingleEntryCorrections_AreReadAsCorrectedAndRelatedWordsAreUnchanged`,
`WordPronouncer_Pronounce_SingleWordAdditions_AreReadAsReviewedAndRelatedWordsAreUnchanged`,
`WordPronouncer_Pronounce_PluralOfAWordEndingInAVowelLetter_IsTheStemWithThePluralEnding`,
`WordPronouncer_Pronounce_PluralAndPossessiveOfAnInitialism_AreTheStemWithTheEnding`,
`WordPronouncer_Pronounce_BritishSpelling_IsTheAmericanDictionaryWord`,
`WordPronouncer_Pronounce_PlaceNameInMouth_HasTheReducedLastElement`,
`WordPronouncer_Pronounce_UnknownCapitals_AreSpelledByTheLetterNames`

`USGS` is spelled `Y UW1 EH1 S JH IY1 EH1 S` (source `Spelled`), while `Usgs` and the Roman-numeral letters `VII` go to
the letter-to-sound model, `NASA` is the dictionary's `N AE1 S AH0` and `COVID` the reviewed addition `K OW1 V IH0 D`.

##### Productive prefix

**Tests**: `WordPronouncer_Pronounce_ProductivePrefix_IsPrefixPlusKnownWord`,
`WordPronouncer_Pronounce_PrefixedWord_UsesTheCorrectedStem`

A corrected dictionary entry is corrected wherever the word is the stem of a prefixed word: the dictionary lists
`animating` as `AE2 N AH0 M EY1 T IH0 NG G`, the correction is `AE2 N AH0 M EY1 T IH0 NG`, and `reanimating`, the same
stem under another prefix and `re-animating` end like the corrected word, while a pronouncer built without corrections
still gives `reanimating` the extra final G; the words built from an uncorrected stem (`animated`, `finger`, `hunger`,
`building` and `following` under a prefix) are exactly the prefix and the dictionary's entry (or the dictionary's own
entry when it lists the word), a stem that really ends in `NG G` keeps it, and `nobly` is still the corrected
`N OW1 B L IY0`.

##### Diacritics, compounds and non-words

**Tests**: `WordPronouncer_Pronounce_DiacriticsCompoundsAndNonWords_FollowTheDocumentedRules`,
`WordPronouncer_Pronounce_CombiningForm_LeavesTheStressOnALongRoot` (a seven-row theory)

The combining-form theory gives `bio-mechanical` and `biomechanical` `B AY2 OW0 M AH0 K AE1 N IH0 K AH0 L`,
`neuro-imaging` and `ultra-modern` the root's primary stress, `bio-weapon` `B AY1 OW0 W EH2 P AH0 N` (a short root
stressed first), and keeps `bookshelf` and `sun-light` stressed on their first element.
