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
returns; `mic` is `M AY1 K` in any case and its forms `mics`, `mic's` and `mic’s` end `K S` (derived from the corrected
stem, source morphology) and `mic'd` is `M AY1 K T` from its own addition (the derivation would be the contraction
`M AY1 K AH0 D`), while `mick`, `Mick`, `mickey`, `Mickey's`, `mike`, `microphone`, `microwave` and `mice` are the
dictionary's; `vehicle`, `Vehicle`, `vehicle's`, `vehicle’s`, `vehicles` and `vehicles'` are `V IY1 IH0 K AH0 L` (with
`Z` for the plural and the possessives) from the corrections, without the `h` that the dictionary lists first (a
pronouncer without corrections has `V IY1 HH IH0 K AH0 L`, and `vehicles'` with a wrong vowel), while `vehicular`,
`vehement`, `vehemently`, `behemoth` and `prohibit` are the dictionary's; `Zhu`, `zhu` and `ZHU` are `JH UW1` from the
correction (the dictionary's `ZH UW1` is kept by a pronouncer without corrections), `Zhu's` and `Zhu’s` are `JH UW1 Z`
derived from the corrected stem and `Zhus` is `JH UW1 Z` from its own addition (the plural rule refuses a capitalized
word that ends in `us`), while `Zhou`, `Zhao` and `Zhang` are the dictionary's; `VTOL`, `vtol`, `VTOL's` and `VTOLs` are
`V IY1 T AA2 L` (with `Z` for the forms) and `eVTOL`, `evtol`, `eVTOLs` and `eVTOL's` are `IY2 V IY1 T AA2 L` (with `Z`
for the forms), the words from the additions (source lexicon) and the forms derived from the added stems (source
morphology), where a pronouncer without additions spells `VTOL` (`V IY1 T IY1 OW1 EH1 L`) and guesses `eVTOL`, while
`VSTOL` and `USGS` are still spelled and `STOL` and `TOL` are the dictionary's; `succubi` and `Succubi` are
`S AH1 K Y AH0 B AY2` and `incubi` `IH1 N K Y AH0 B AY2` from the additions (source lexicon), where a pronouncer without
additions guesses `S UW0 K UW1 B IY0`, while `succubus` and `incubus` stay with the letter-to-sound model and `cacti`,
`fungi`, `alumni`, `stimuli`, `nuclei` and `papyri` are unchanged; `besmirch` is `B IH0 S M ER1 CH` (the root stressed,
not the prefix) and its forms `besmirched` (`... CH T`), `besmirches` (`... CH IH0 Z`) and `besmirching`
(`... CH IH0 NG`) are derived from it (source morphology), while a pronouncer without additions guesses the word with
the letter-to-sound model, and the dictionary's `beseech`, `bespoke`, `bedraggled`, `bestow`, `betray` and `bemoan` are
the dictionary's; the forms of a reviewed stem follow it: `espied` (`IH0 S P AY1 D`), `espies` and `espying` from the
corrected `espy` (a pronouncer without corrections has `EH1 S P IY0 D`, the fault that was heard), `alchemists`,
`alchemist's`, `alchemists'` and `Alchemists` (`AE1 L K AH0 M IH0 S T S`; `AE1 L CH ...` without the correction),
`obelisks` and `obelisk's` (`AA1 B AH0 L IH2 S K S`), `servitors` and `erasures` from the added stems (source
morphology; the letter-to-sound model without the additions), while the listed `espy's`, `spy`, `spied`, `spies`,
`graveyard`, `gravely`, `graves`, `legitimate`, `legitimize`, `evacuated`, `evacuee`, `evaluated`, `alchemy`,
`espionage` and `espresso` are read as listed (never derived) and `alchemical`, `espial`, `erasable`, `servitude` and
`legitimately` are the same with and without the tables; `hideousness`, `endurable`, `malevolence`, `detestable`,
`unendurable`, `unutterable`, `fearlessness`, `deniable`, `swimmable` and `merriment`, which the dictionary lacks, are
the stem with its primary stress and the ending (`hideousness` is `HH IH1 D IY0 AH0 S N AH0 S`, `endurable`
`EH0 N D Y UH1 R AH0 B AH0 L`, `malevolence` `M AH0 L EH1 V AH0 L AH0 N S`; source morphology, one primary stress) in
any case of the first letter, where `hideousness` was guessed as `HH IH1 D AW0 S N AH0 S`, while 34 listed words of the
same shapes (`business`, `witness`, `harness`, `fitness`, `awareness`, `kindness`, `brightness`, `happiness`, `unless`,
`table`, `cable`, `unable`, `honest`, `interest`, `forest`, `harvest`, `comment`, `augment`, `violence`, `silence`,
`excellence`, `defiance`, `existence`, `reliable`, `preferable`, `admirable`, `desirable`, `regrettable`, `workable`,
`careless`, `ablest`, `noblest`, `doing`, `walkers`) are the dictionary's, `unfollowed` is unchanged and a made-up stem
plus `ness` still goes to the letter-to-sound model; `whereon` is `W EH0 R AA1 N` (and `Whereon`), `whereof`
`W EH0 R AH1 V`, `hereon`, `hereof`, `whereto` `W EH0 R T UW1`, `thereat`, `therefrom`, `therewith`, `hereunto` and
`thereunder` are the adverb with a reduced vowel and the preposition with its primary stress (source morphology) where
`whereon` was `W IH1 R IY0 AH0 N`; the same rule applied to the fourteen compounds that the dictionary lists
(`hereafter`, `hereby`, `herein`, `herewith`, `thereafter`, `thereby`, `therein`, `thereof`, `thereon`, `thereto`,
`thereupon`, `whereby`, `wherein`, `whereupon`) has the sounds of all fourteen, the primary stress on the preposition as
in thirteen and exactly the dictionary's pronunciation in seven, while those listed words, `where`, `there`, `here`,
`whereas`, `wherever`, `therefore`, `hereditary`, `heretic`, `heresy`, `therapy`, `hereford`, `thereabouts` and
`Thereon` are the dictionary's and `where` plus `onto` (a word outside the class) is the model's; the eleven narrow,
single-entry corrections `legit` (`L AH0 JH IH1 T`), `figuratively` (`F IH1 G Y ER0 AH0 T IH0 V L IY0`), `evacuate`
(`IH0 V AE1 K Y UW0 EY2 T`), `gravest` (`G R EY1 V AH0 S T`), `alchemist` (`AE1 L K AH0 M IH0 S T`), `espy`
(`IH0 S P AY1`), `immeasurable` (`IH0 M EH1 ZH ER0 AH0 B AH0 L`), `tsunami` (`S UW0 N AA1 M IY0`, the dictionary's
second variant without the audible t), `segue` (`S EH1 G W EY0`, the dictionary's second variant, which has the second
syllable that the first, `S EH1 G`, had lost), `matisse` (`M AA0 T IY1 S`, ma-TEES with the ah of the American
dictionaries) and `matisse's` (`M AA0 T IY1 S IH0 Z`) are read as corrected in any case of the first letter (source
lexicon), a pronouncer without corrections has the dictionary's first variants (`L EH1 JH IH0 T`, `G R AE1 V AH0 S T`,
`EH1 S P IY0`, `T S UW0 N AA1 M IY0`, `S EH1 G`, `M AE1 T IY0 S` and so on), and the related words `espionage`,
`espresso`, `spy`, `spied`, `graveyard`, `gravely`, `graves`, `gravity`, `legitimate`, `evacuated`, `evacuee`,
`evaluate`, `measurable`, `figurative`, `alchemy`, `tsar`, `tsetse`, `tsai`, `tsuji`, `league`, `plague`, `vogue`,
`fatigue`, `intrigue`, `matis`, `sequel` and `segment` are the dictionary's; the six narrow, single-word additions
`erasure` (`IH0 R EY1 SH ER0`), `servitor` (`S ER1 V AH0 T ER0`), `gibbous` (`G IH1 B AH0 S`), `obelisk`
(`AA1 B AH0 L IH2 S K`), `duvet` (`D UW0 V EY1`, the US doo-VAY) and `qwerty` (`K W ER1 T IY0`) are read as reviewed
(source lexicon), a pronouncer without additions guesses them with the letter-to-sound model (`EH1 R AH0 S UH0 R`,
`S ER0 V AY1 T ER0`, `G IH0 B UW1 S`, `OW1 B AH0 L IH0 S K`, `D UW0 V EH1 T`, `K ER1 T IY0`), and the dictionary's
`erase`, `erasers`, `erasing`, `servitude`, `gibbon` and `obedient` are unchanged. `segues`, `segued` and `segueing` end
the corrected stem with the ending (`S EH1 G W EY0 Z`, `... D`, `... IH0 NG`; source morphology; the bare tables gave
`S EH1 G Z`), `duvets` and `duvet's` end `D UW0 V EY1 Z`, and `bas` (the French word of *bas-relief*, a narrow reviewed
addition: `B AA1`) is read from the table in any case, where without it the morphology derived it as the plural of `ba`,
the letter names `B IY2 EY1 Z`: `bas-relief` is `B AA1 R IH0 L IY2 F` and `bas-reliefs` is `B AA1 R IY0 L IY2 F S`,
while `ba`, `bah`, `bass` and the controls `colonel`, `epitome`, `Worcester`, `Houston`, `licentious`, `Volkswagen`,
`Lesotho` and `midair` are the dictionary's and `papyrus` and `besmirch` the rows of earlier rounds. The batch 122 words
are read as reviewed in any case of the first letter (source lexicon): the corrections `doorknob` (`D AO1 R N AA2 B`)
and `doorknobs` (`... B Z`), where the bare tables give the dictionary's `D UW1 R N AA0 B`; the additions `dodecahedron`
(`D OW2 D EH2 K AH0 HH IY1 D R AH0 N`), `icosahedron`, `hexahedron`, `wendigo` (`W EH1 N D IH0 G OW2`) and `readme`
(`R IY1 D M IY2`, also as `README`), where the bare tables give the letter-to-sound guesses
(`D AA2 D IH0 K AH0 HH EH1 D R AH0 N`, `W EH0 N D IY1 G OW0`, `R EH1 D M IY0`); the plurals `dodecahedrons` and
`readmes` are derived from the stems (source morphology); every other dictionary word that begins with `door` has
`D AO1 R` except the names `doordarshan` and `doorenbos` (the audit of the corrections, asserted), and `door`, `doors`,
`doorbell`, `doormat`, `doorstep`, `doorway`, `knob`, `octahedron`, `polyhedron`, `tetrahedron`, `readily`, `reading`
and `readmit` are the dictionary's. The six words of the proofreader flags of 2026-12-14 are read as reviewed in any
case (source lexicon) and render for Kokoro as asserted: `cerebrospinal` (`S ER0 IY2 B R OW0 S P AY1 N AH0 L`),
`cerebrum` (`S ER0 IY1 B R AH0 M`), `choroid` (`K AO1 R OY2 D`, a hard k), `cognitohazard`
(`K AA0 G N IH1 T OW0 HH AE2 Z ER0 D`), `genomic` (`JH AH0 N OW1 M IH0 K`) and `krylon` (`K R AY1 L AA2 N`), where the
bare tables give the letter-to-sound guesses that were heard; the plurals `cerebrums`, `choroids`, `cognitohazards` and
`krylons` are derived from the stems (source morphology); `cerebral`, `spinal`, `genomics`, `genome`, `nylon`,
`incognito`, `cognition` and `hazard` are the dictionary's. The corrected `router` and `routers` are `R AW1 T ER0` and
`R AW1 T ER0 Z` (source lexicon; the dictionary's second variant, in any case of the first letter), `router's`,
`routers'` and the router in `wifi-router` follow the stem, the bare tables give the dictionary's first variant
`R UW1 T ER0`, and `route`, `routed`, `routes`, `routine`, `routines`, `routinely`, `reroute`, `rerouted`, `rout`,
`routing` and `outer` are the dictionary's own with and without the table. The corrected `copilot` and `copilots`
(`K OW1 P AY2 L AH0 T`, `... T S`) and `costar` and `costars` (`K OW1 S T AA2 R`, `... R Z`) have the secondary stress
that the dictionary's `AY0` and `AA0` lack, in any case and in the possessive and the `-ing` form (the bare tables give
the dictionary's entries); an audit of the dictionary's `co` plus a listed word of four or more letters finds only these
two words and the non-compounds `coburn`, `cochin`, `coding`, `coking`, `coping` and `covert` where a primary stress of
the second element is lost. The prefix rule gives a `co` word that nothing else knows `K OW` and the known remainder
(`codriver` is `K OW1 D R AY2 V ER0`, `cowriter`, `cosigner`, `coparent`, `cohousing`, `coworking`, the plural
`codrivers`, `cocreator` is `K OW2 K R IY0 EY1 T ER0`, `codeveloper`, `codefined`; source morphology), where the
letter-to-sound model guessed the vowel of `cod` or `cop`; every dictionary word that begins with `co` (an audit of all
of them) and the named words `copper`, `coffee`, `copy`, `cope`, `cobalt`, `coat`, `cog`, `cost`, `cold`, `collar`,
`comb`, `cord`, `corn`, `couple`, `cotton`, `cogent`, `coward`, `coupon`, `colander`, `coolant`, `cocoon`, `coworker`,
`coauthor`, `cooperate`, `coincidence`, `coastline` and `cobbler` are the dictionary's own in lower case and
capitalized, `colour` and `coloured` keep the American reading, `coolest` is derived, a capitalized or shouted
`Codriver` is the letter-to-sound model's, and an unknown remainder, a remainder of fewer than four letters and a null
word give no compound, and `cognates`, whose remainder `nates` is only a derived plural, is the letter-to-sound model's.
For the owner's *doorknob* the Kokoro phonemes of a sentence were `dˈuɹnɑb` before the fix and `dˈɔɹnˌɑb` after. For the
owner's *segue* the phonemes of a sentence were `S EH1 G` before the fix (`sˈɛɡ` in Kokoro, the second syllable missing
from the input, so the clipped word the owner heard was the phonemizer's and not the voice's) and `S EH1 G W EY0` after
(`sˈɛɡwA`). `agave` is `AH0 G AA1 V IY0` and `aquiver` `AH0 K W IH1 V ER0` from the additions (source lexicon), as are
`papyrus` (`P AH0 P AY1 R AH0 S`) and `papyri` (`... R AY2`) by their own rows, while the plural and the possessive
(`... S IH0 Z`) are derived from the added stem (source morphology); a pronouncer built without additions guesses them
with the letter-to-sound model; the forms of the words that earlier rounds reviewed (`mics`, `mic's`, `besmirched`,
`besmirches`, `besmirching`, `evtols`, `evtol's`, `papyruses`, `papyrus's`, `Zhu's`) are exactly the pronunciations of
the rows that they replaced; the British spellings `manoeuvring`, `manoeuvre`, `analyse`, `civilisation`, `oesophagus`,
`paediatric`, `calibre` and `anaemia` are the dictionary pronunciations of their American spellings (source morphology),
and the same words written with a capital are left to the letter-to-sound model; `Rhinemouth` is `R AY1 N M AH0 TH` and
`Tynemouth` ends in `M AH0 TH` (source morphology), `Portsmouth` is the dictionary's, and the lower-case `loudmouth`
keeps the full vowel; `tsunamis`, `yetis`, `yogis`, `delis`, `emus` and `tofus`, which the dictionary lacks and whose
stem it lists with a final `i` or `u`, are the stem with the plural ending `Z` (source morphology: `tsunamis` is
`S UW0 N AA1 M IY0 Z`, the reviewed stem without the audible t, where the letter-to-sound model guessed
`T S UW1 N AH0 M IH0 S`, and a pronouncer without the corrections derives the dictionary's `T S UW0 N AA1 M IY0 Z`), and
so are the capitalized `Tsunamis`, `Yetis`, `Yogis`, `Emus`, `Delis` and `Tofus` and the shouted `TSUNAMIS` (a sentence
may start with the word), while `HSUS` and `YETIS` (initialism shape) keep their letter names, `Zorblus` (no listed
stem) keeps the letter-to-sound path and the listed `taxis`, `menus`, `Willis`, `Paris`, `Davis`, `Lewis`, `Alexis`,
`bonus`, `status`, `gurus`, `basis`, `analysis`, `virus`, `campus` and `glass` keep the dictionary's pronunciation. The
reviewed correction `tsunami` is `S UW0 N AA1 M IY0` (the dictionary's first variant is `T S UW0 ...`) in any case and
`tsar`, `tsetse`, `tsai` and `tsuji` are the dictionary's. Measured on the 48,746 distinct spellings of the text corpora
(case kept), before the change: of the 21 capitalized spellings that end in `is` or `us` and have a listed stem that
ends in `i` or `u`, twenty are listed words (`Willis`, `Alexis`, `Davis`, `Lewis`, `Nazis`, `Skis`, `His`, `This`,
`APIs`, `URIs` ...) that are never derived, one, `Tsunamis`, is unlisted and was guessed (now `S UW0 N AA1 M IY0 Z`),
and one, `HSUS`, is spelled by its letter names and is kept so (a rule on every capitalized word would have read it
`SH UW1 Z`, so the rule excludes the initialism shape instead of only the capital letter); no spelling that was right
changes. `AICs`, `AIC's`, `AIC’s`, `AICs'` and `AICs’` are the letter names of `AIC` (`EY1 AY1 S IY1`) and `Z` with the
source spelled, `USGSs` and `USGS's` end in `IH0 Z`, and `GIFs` and `UAVs` are their stems and the ending (spelled,
where they were letter-to-sound guesses); `Is`, `As`, `Its`, `PCs`, `CDs`, `IDs`, `AIs`, `NASAs`, `LEGOs`, `UFOs`,
`OKs`, `ABCs`, `CEOs`, `PhDs`, `iOS` and the lower-case `aics` keep the source they had, and the shouted `AICS` is still
the four letter names.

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
`WordPronouncer_Pronounce_WordProbeEntries_FormsAndCompoundsFollowTheStem`,
`WordPronouncer_Pronounce_Batch122Words_AreReadAsReviewedAndNeighborsAreUnchanged`,
`WordPronouncer_Pronounce_ProofreaderFlagWords_AreReadAsReviewedAndRelatedWordsAreUnchanged`,
`WordPronouncer_Pronounce_RouterCorrection_TakesTheAmericanVariantAndLeavesTheRouteWordsAlone`,
`WordPronouncer_Pronounce_CopilotAndCostarCorrections_KeepAStressOnTheSecondElement`,
`WordPronouncer_Pronounce_CoPrefixOnAKnownWord_IsTheVowelOfGoPlusTheWordAndLeavesEveryOtherWordAlone`,
`WordPronouncer_SplitMixedCase_KnownPartsOfAnUnknownWord_AreSplitAndEverythingElseIsLeftAlone`,
`WordPronouncer_Pronounce_FormsOfReviewedStems_AreDerivedFromTheStem`,
`WordPronouncer_Pronounce_DerivationalEndings_ReadTheStemWithItsStressPlusTheEnding`,
`WordPronouncer_Pronounce_ArchaicCompounds_AreTheAdverbPlusTheStressedPreposition`,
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

##### The prefix re before a word the dictionary lacks

**Tests**: `WordPronouncer_Pronounce_RePrefixOnAKnownWordTheDictionaryLacks_HasTheFullVowel`,
`RenderingSubsystem_Prefix_ReBeforeAKnownWordTheDictionaryLacks_IsAFullVowelInKokoro` (see *RenderingSubsystem
Verification*)

`recontainment` is `R IY2 K AH0 N T EY1 N M AH0 N T` and `refiring` `R IY2 F AY1 R IH0 NG` (source `Morphology`), which
Kokoro renders `ɹˌikəntˈAnmənt` and `ɹifˈIɹɪŋ` where the reduced prefix gave `ɹəkəntˈAnmənt` and `ɹəfˈIɹɪŋ`; the words
built from a corrected stem (`rebuilding` under the prefix) have the same prefix. Counter-examples that must not change:
the listed `rebuild` (`R IY0 B IH1 L D`), the vowel-first `reanimating` (`R IY0 AE2 ...`, which the renderers already
read with a tense *i*), the hyphenated `re-firing` (`R IY0 F AY1 R IH0 NG`), `unfollow` and a word with an unknown
remainder (the letter-to-sound model). The 150 golden sentences and the out-of-vocabulary words contain no such word, so
no golden changes; Piper's rendering of such a word changes in the same way (`ɹˌiːkəntˈeɪnmənt` for `recontainment`).

##### Forms of reviewed stems

**Test**: `WordPronouncer_Pronounce_FormsOfReviewedStems_AreDerivedFromTheStem`

The morphology and the prefix rule read the stems through the lookup of a word on its own (correction, dictionary,
addition), so a form that no table lists follows a corrected or added stem. Measured, by pronouncing every distinct word
form of the repository's text corpora (29,388 spellings of `data/text-en`, the test data and the renderer corpora, with
their case) before and after the change: exactly one differs, `Alchemists` (the flagged class; `AE1 L CH ...` became
`AE1 L K ...`), and the test over all 124,926 dictionary words (every one is pronounced as listed except the
corrections) still passes, so no listed word is derived. The initialism plurals and possessives of the added acronyms
(`VTOLs`, `VTOL's`) take the stem's sound as before, now with the source morphology.

##### Derivational endings

**Test**: `WordPronouncer_Pronounce_DerivationalEndings_ReadTheStemWithItsStressPlusTheEnding`

An unlisted word that is a known stem plus `-ness`, `-less`, `-ment`, `-able`, `-ence` or `-ance` is the stem with its
stress and the ending (the examples are in the acceptance criteria). Measured on the same 29,388 spellings before and
after the change: 44 differ (the rest of the corpus, including every listed word, is untouched); in 29 of them the
pronunciation is the letter-to-sound model's own and only the source is now `Morphology`, and 15 change. Of the 15,
twelve are read right where the model was wrong: `malevolence` (`M AE2 L AH0 V OW1 ...` is now `M AH0 L EH1 V ...`),
`findable` (`F IH1 N D` is now `F AY1 N D`), `loveable` and `moveable` (the stem vowels), `merriment` (`M EH1 R AH0 ...`
is now `... R IY0 ...`), `dutifulness` (the stress of the listed `dutiful`: `D UW0 T IY1 ...` is now `D UW1 T IY0 ...`),
a hyphenated word in `able` after `reference`, a word in `able` after a brand name, `unexceptionable` and others; three
are changes of the reduced vowel or of the stress of a dictionary stem: `overridable` (the stem `override` has the noun
stress in the dictionary, `OW1 V ER0 R AY2 D`, which its own forms `overrides` and `overriding` share, so the derived
word follows it where the prefix rule had given `OW2 V ER0 R AY1 D ...`), `unworthiness` (`N IH0 S` is now `N AH0 S`,
the more common vowel of the dictionary) and a compound that ends in a word in `l` plus `less`, which now has `L L` as
the dictionary has in `soulless`. Not adopted, so unchanged: the words in `-ful` (`mirthful`).

##### Archaic compounds

**Test**: `WordPronouncer_Pronounce_ArchaicCompounds_AreTheAdverbPlusTheStressedPreposition`

`here`, `there` or `where` plus one of fourteen prepositions is the adverb with a reduced vowel and the stressed
preposition. Measured against the dictionary's own compounds (the test computes it): the rule gives the sounds of all
fourteen listed compounds (allowing `AA` for `AO` in `thereon` and `DH` for `TH` in `herewith`), the primary stress on
the preposition as in thirteen (`thereto` has the primary stress on the adverb and a secondary one on `to`) and the
whole pronunciation of seven; the seven others differ in the stress digit of the adverb vowel (`EH1`, `EH2`, `IH1`; in
`thereto` also in the stress of `to`) and in the choice between the `AO` and `AA` of `on` or the `TH` and `DH` of
`with`, which is why the adverb vowel is reduced. Measured on the 29,388 spellings of the text corpora and on the
124,926 dictionary words, before and after the change: four corpus words change (`hereto`, `hereunder`, `therefor`,
`thereunder`, each from a guess stressed on the adverb) and no dictionary word changes.

##### Mixed-case word of known parts

**Test**: `WordPronouncer_SplitMixedCase_KnownPartsOfAnUnknownWord_AreSplitAndEverythingElseIsLeftAlone`

A word written with a capital letter after a lower-case letter that the model would guess is cut at every such boundary
(`SplitMixedCase`): `DocPilot` is `Doc` (`D AA1 K`) and `Pilot` (`P AY1 L AH0 T`), and so are `PowerShell`,
`TypeScript`, `OneDrive`, `AirPods`, `AlphaGo`, `DevOps`, `SharePoint`, `FaceTime`, `SoundCloud`, `TripAdvisor`,
`JoeBiden`, `VanGogh` and `DocPilots`; `ChatGPT` is `Chat` and the spelled letters `G`, `P` and `T` (`CH AE1 T`,
`JH IY1`, `P IY1`, `T IY1`; source spelled), and so are `OpenAI`, `macOS`, `MySQL` and `NoSQL` (the short function words
`my` and `no`), `GraphQL`, `WebGL` and `mRNA`; `eBooks` and `iMac` start with the letter name of the single lower-case
letter; `macBlossom` is split, with the lower-case first part. Nothing else is: the words that are known as a whole
(`GitHub`, `YouTube`, `iPhone`, `McDonald`, `MacDonald`, `LinkedIn`, `BlackBerry`, `JavaScript`, `WordPress`, `PhD`,
`iOS`, `eBay`, `WiFi`, `LeBron`, `DiCaprio`, `MacTavish`, `McFly`, `iPad`, `iCloud`, `FedEx`, `SpaceX` and the others of
the test, all from the lexicon) never reach the rule; an unknown word with a part that is not a word (`TikTok`,
`PostgreSQL`, `MongoDB`, `DemaConsulting`), a name particle of two letters (`DeShawn`, `DeBlossom`, `LeBlossom`,
`DiBlossom`, `NuGet`), a single capital at the end (`iPhoneX`, `pH`, `kWh`), no lower-to-upper boundary (`NASA`, `Nasa`,
`nasa`, `SQLite`, `GPTChat`), a part that is neither a word nor a run of two to five capitals (`getElementById`,
`DocPILOTS`), the surname prefix `Mac` before a capitalized part (`MacBlossom`), a character that is not a letter
(`Doc-Pilot`, `DocPilot's`) or a null word give no split. Measured on the repository's text and test corpora (165
distinct mixed-case tokens): 42 qualify, among them `BitTorrent`, `KitKat`, `OnDemand`, `ShakeAlert`, `OneDrive`,
`OpenAI`, `ChatGPT`, `DocPilot` and `camelCase`; the goldens of the packages do not change.

##### Single letter as the first element of a compound

**Tests**: `WordPronouncer_Pronounce_SingleLetterFirstElement_IsTheLetterName`,
`PhonemizerSubsystem_Phonemize_ACompoundWithTheLetterA_IsStressedOnTheLetter` (see *PhonemizerSubsystem Verification*)

`A-list`, `a-list`, `A-lister`, `A-listers`, `A-frame`, `A-team`, `A-bomb`, `A-OK`, `A-game`, `A-side`, `A-Z`,
`A-shaped` and `A-line` start with the letter name `EY1` and have the stress of a compound (`A-list` is
`EY1 L IH2 S T`), where they had the article `AH0` and the stress on the second element. Counter-examples that must not
change: every letter `b` to `z` before `-ray` is its name and a secondary stress on `ray` (the dictionary's word of the
letter has the same phones, so only `a` differs, which the test checks for all 25), `B-movie`, `T-shirt`, `X-ray`,
`U-turn`, `C-section`, `Y-axis`, `e-mail`, `I-beam` and `B-side` are as they were, and the article stays in the archaic
`a-hunting` and `a-going`, the interjection `a-ha` and `A-ha`, the French `à-la-mode` and `À-la-carte` (written with
the accented `à`), and where `a` is not the first element (`up-a-tree`,
`mother-in-law`). A closed dictionary spelling was tried and rejected as the evidence for the article: it would keep
`a-line` as the article (the dictionary lists `aline` as `AH0 L AY1 N`). The 150 golden sentences and the 115
out-of-vocabulary words contain no such compound, so no sentence, Kokoro or Piper golden changes (the compound golden
and the pipeline row `j25` gain the new pins).

##### French phrases with an accented à

**Tests**: `WordPronouncer_Pronounce_FrenchPhraseWithAGrave_IsStressedOnTheLastElement`,
`PhonemizerSubsystem_Phonemize_AFrenchPhraseInASentence_IsStressedOnItsLastElement`,
`RenderingSubsystem_Compounds_StressTheFirstPartAndSecondTheLaterOnes` and the compound golden (see *RenderingSubsystem
Verification*)

`tête-à-tête` (also `Tête-à-tête`, `TÊTE-À-TÊTE`, with combining accents, and `tete-à-tete`, whose only accent is the
middle one) is `T EH2 T AH0 T EH1 T`, `tête-à-têtes` ends in `S`, `vis-à-vis` is `V IH2 S AH0 V IH1 S`, `pied-à-terre`
is `P AY2 D AH0 T EH1 R AH0` (and with a plural `Z`) and `face-à-face` is `F EY2 S AH0 F EY1 S`: one primary stress, in
the last element, the first element secondary; they were stressed on the first element (`T EH1 T AH0 T EH2 T`).
Counter-examples that must not change: the unaccented `tete-a-tete`, `up-a-tree`, `mother-in-law`, `cul-de-sac`,
`coup-de-grâce`, `well-known` and `déjà-vu`, and the accent lookup of `café`, `naïve`, `résumé` and `façade` (dictionary
hits; the audit of about thirty accented words found no lookup defect, only this stress). Both renderings keep the
stress marks (`tˌɛɾətˈɛt` for Piper and for Kokoro: the secondary stress is written at the start of the second element
and the primary one in the last element). The 150 golden sentences and the 115 out-of-vocabulary words contain no such
phrase, so no sentence, Kokoro or Piper golden changes (the compound golden and the pipeline row `j26` gain the new
pins).

##### Compounds that end in an -ing participle

**Test**: `RenderingSubsystem_Compounds_IngParticiple_IsSpokenAsSeparateWordsByKokoroOnly` (see *RenderingSubsystem
Verification*)

`reality-bending` and `reality-manipulating` (unlisted compounds of known words that end in the participle of a known
verb) keep the one-word pronunciation, `R IY2 AE1 L AH0 T IY2 B EH2 N D IH0 NG`, and carry the stress each element has
as a word for a voice that speaks them apart; `mind-numbing` is the same shape. Counter-examples that must stay one word
in the Kokoro text: `long-term` and `well-known` (no participle), `sea-thing` (`thing` is no participle: the stem `th`
is no word), `up-and-coming` (a function word inside), `A-list` (a letter first), `re-entering` (a prefix first). The
150 golden sentences, the compound golden and the pipeline rows contain no such compound, so no golden changes.

##### Diacritics, compounds and non-words

**Tests**: `WordPronouncer_Pronounce_DiacriticsCompoundsAndNonWords_FollowTheDocumentedRules`,
`WordPronouncer_Pronounce_CombiningForm_LeavesTheStressOnALongRoot` (a seven-row theory)

Folding is also tested end to end by
`PhonemizerSubsystem_Phonemize_LigaturesAndLettersWithoutDecomposition_AreFoldedAndNeverDropped` (see
*PhonemizerSubsystem Verification*): the fourteen written spellings (`manœuvring`, `Œdipus`, `ﬁre`, `ﬂow`, `oﬃce`,
`Ærial`, `Øre`, `łow`, `Đavid`, `Þor`, `maß`, `café`, `naïve`, `Zoë`) have the pronunciation of their folded spelling,
one word item each with the written text kept and no unsupported token; `manœuvring` is read by the British spelling
rule (source morphology, `maneuvering`); the plain `poem`, `aesthetic` and `does` are the dictionary's; and the Greek
and Cyrillic words of a text with a Greek letter and a Cyrillic word are still reported as unsupported, in their place,
so only text of another script is skipped. Measured on the 29,388 spellings of the text corpora (which include phoneme
strings of the test data) and a list of Latin words with such letters (`Æschylus`, `Linnæus`, `mediæval`, `Œcumenical`,
`Mœbius`, `archæologists`): every one that was unsupported is now pronounced (95 words), and no word with only ASCII
letters or the letters that were folded before changes; over the 124,926 dictionary words none changes.

The combining-form theory gives `bio-mechanical` and `biomechanical` `B AY2 OW0 M AH0 K AE1 N IH0 K AH0 L`,
`neuro-imaging` and `ultra-modern` the root's primary stress, `bio-weapon` `B AY1 OW0 W EH2 P AH0 N` (a short root
stressed first), and keeps `bookshelf` and `sun-light` stressed on their first element.
