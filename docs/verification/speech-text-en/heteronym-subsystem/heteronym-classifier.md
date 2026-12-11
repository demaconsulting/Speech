### HeteronymClassifier Verification

#### Verification Approach

`HeteronymClassifier` (with `HeteronymPrediction`, the explanation records and `FeatureDescriber`) and
`HeteronymModelProvider` (with `ModelLoadStatus`) are verified by
automated unit tests in `test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/HeteronymClassifierTests.cs` and
`FeatureDescriberTests.cs`. The
decision tests use the real inventory, the real feature extractor and the real model writer with hand-built weights: a
single weight on the bias feature of one reading makes the expected winner and the expected softmax confidence exact,
so the formulas are checked against closed-form values, not against the implementation. The contexts are described
with the real tokenizer and tagger through the fixture builder (see *HeteronymSubsystem Verification* for that
test-only dependency). The provider tests use a model source fake that can serve no model, a corrupt file or a failing
stream, and the real fixture model for the success path. No fake of the classifier or the model is needed.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK, on every target framework of the library
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: every test builds its own model bytes, provider and source; the concurrency tests start their own tasks
  and compare with single-threaded results

#### Acceptance Criteria

- **Decision**: with no weights the winner is the first candidate in the row order of the inventory with a confidence
  of exactly one half for two candidates; a reading that is not a candidate of the word never wins whatever its
  weights; the confidence equals the temperature-calibrated softmax of the top candidate for two and three candidates
  (to twelve decimals); a form with one candidate returns that reading with confidence 1; a target outside the
  sentence is rejected for both kinds of form
- **Model scoring**: a model that names only the readings of one word and gives a large bias to one of them decides that
  word by it, leaves the candidates of another word a tie, and gives a reading it does not name the score 0 (no per-word
  weight and no shared prior, so it cannot beat a named reading by a prior; the shipped model names every reading of the
  inventory, so none of its decisions depends on this); a shared prior of a role for every concept that holds adds to
  the readings of that role (that the model names) and makes the role win with the confidence the closed-form softmax
  gives
- **Adjective cue**: with a model that prefers the time reading of `minute` by a quarter of the cue's odds, a word
  tagged `ADJ` after a degree adverb or coordinated with an adjective gets `minute.tiny`, while the same model keeps
  `minute.time` when the word is tagged `NOUN`, when the word before it is a degree word tagged `ADJ` or when the
  coordinated word is not an adjective; a model that prefers the time reading by twice the cue's odds keeps it
- **Auxiliary cue**: with a model that prefers the plural of *doe* for `does` by a quarter of the cue's odds, `does`
  tagged `AUX` right after a name, a noun or a pronoun (also after a comma adverbial) gets `do.verb`, while the same
  model keeps `doe.plural` when the word follows a determiner, a numeral, an adjective or a possessive, when the word is
  tagged `NOUN`, at the start of a sentence and after an adverb; a model that prefers the noun by twice the cue's odds
  keeps it; an auxiliary-tagged word that has no reading with an `AUX` hint (`read`) is unchanged; and the embedded
  model reads the flagged sentence and the same construction with other names and subjects as `do.verb` and a
  free-standing plural noun as `doe.plural`
- **Postnominal adjective cue**: with a model that prefers the verb reading of `present` by a quarter of the cue's odds,
  the base form right after a singular indefinite pronoun (`kill everyone present .`, `Everyone present agreed`,
  `Anyone`, `Nobody`, `Everybody` and `Everything present`) gets `present.adj-noun`, while the same model keeps
  `present.verb` when an object or a complement starts right after the word (a determiner, a numeral or a pronoun),
  after an auxiliary or a modal before the pronoun (`Did anyone present a plan`, `Will everyone present the report`),
  after a verb that takes a bare infinitive (`Let everyone present their ideas`, `They made everyone present ... sign`),
  after a comma, for the inflected form `presents`, after a plural noun and after a pronoun that is not an indefinite
  one (`Those present`); the cue acts through the adjective hint of any heteronym (`close` after `Anyone` gets
  `close.adj-noun`, `live` after `Someone` gets `live.adj`, `live` in `Does anyone live here` keeps `live.verb`) and
  changes nothing for a form with no adjective reading (`record`); a model that prefers the verb by twice the cue's odds
  keeps it; and the embedded model reads the flagged sentence, `Everyone present agreed.` and the other positives as
  `present.adj-noun` and the controls as `present.verb`
- **Unit-modifier cue**: with a model that prefers the city reading of *Mobile* by a quarter of the cue's odds, a
  capitalized *Mobile* right before a capitalized *Task Force*, *Task Forces*, *Infantry*, *Command* or *Division* gets
  `mobile.movable` (also after *of* and *to*), and *August* before *Brigade* gets `august.majestic` over the month,
  while the same model keeps the city for *Mobile Bay Command*, *Mobile County*, *Mobile Police Department*, *Mobile
  Team Alpha*, *Mobile Task Group*, a lone *Mobile Task*, a lower-case formation noun, a lower-case or all-capital
  target, a formation noun before the word (*the Infantry left Mobile*), *lives in Mobile* and *downtown Mobile*, and
  keeps `content.noun` for *the Content Division*, a word without a proper-name reading; a model that prefers the city
  by twice the cue's odds keeps it; the structure test alone holds for each formation noun and for `Task Force` and
  `Task Forces` and fails for the others; the embedded model reads the flagged sentence and *He was assigned to Mobile
  Task Force Omega-2.* as `mobile.movable` and the city sentences as `mobile.city`
- **Noun-form, past-time and context cues**: with a model that leans weakly toward one reading, `wound` tagged `NOUN`
  gets `wound.injury` while `wound` tagged `VERB` keeps `wind.coil` and `tear` (both readings nouns) gets no noun-form
  cue; `read` with *yesterday*, *ago* or *last night* in its clause gets `read.past` but not after an auxiliary or a
  particle, not without a past-time word, not after *at last* and not when the past-time word is in another clause;
  `tear` within three words of *muscle*, *fabric* or *wear* gets `tear.rip`, while a cue word four words away or none
  keeps `tear.drop`; `lead` within three words of a word of the closed material vocabulary (*pipe*, *paint*,
  *poisoning*, *tin* ...) gets `lead.metal` when the model leans weakly toward `lead.guide`, unless the tagger tags it
  `VERB` or `AUX`, and the guide uses (*lead singer*, *role*, *took the lead*), the general words left out of the
  vocabulary (*heavy metal*, *iron*, *sheet*, *mine*) and a cue word four words away keep `lead.guide`; `row` next to a
  word of a table (*column*, *seat*, *grid* ...), after a word of position (*each*, *every*, *the first*, *the front*)
  or in *in a row* gets `row.line` when the model leans weakly toward `row.argument`, unless *about*, *over*, *with* or
  *between* follows or a possessive stands before the word of position, and a quarrel (*a row about money*, *a noisy
  row*, *another row*) keeps `row.argument`; `lead` after a possessive determiner (*my*), an indefinite article (*a*,
  *a promising*) or the possessive of a dog gets `lead.guide` when the model leans weakly toward `lead.metal`, unless a
  noun follows (*my lead pencil*, *a lead pipe*), a material word is within three words (*a toxic lead*), or the
  possessive belongs to another noun (*the team's lead*)
- **Read-tense cues**: with a model that leans weakly toward the past reading of `read`, a verb that starts a concessive
  clause (`yet read as I might , ...`, `read as he might`, `but read as we may`, `read as you will`,
  `read as Anna could` and `" read as I might "`) gets `read.present`, while the same model keeps `read.past` when a
  subject stands before the verb (`he read as I might have`, `she read as we spoke`), without a modal
  (`read as you go`), without *as* (`read like I might`), after a full clause (`she sang and read as he might`), later
  in the sentence (`hard as I tried , I could not read it`) and when a model is sure of the past (twice the cue's odds).
  With a model that leans weakly toward the present, a verb right after its subject (one adverb allowed) in a sentence
  with *was*, *were*, *had* or *did* gets `read.past` (`... the words which I read`,
  `she had been tired , but I read the letter`, `I often read`, a noun subject, a name subject), while it keeps
  `read.present` without a past auxiliary, after a modal, an auxiliary or a particle, in an inverted question
  (`had she read it`, `did you often read it`), when the past auxiliary is in another quotation, when the word is tagged
  `NOUN`, and when a model is sure of the present; the embedded model reads the flagged sentences, the compounds
  `reread`, `misread` and `proofread` in a past and in a present sentence and the controls (`He read as I might have.`,
  `He said I read too much.`) as the grammar says
- **Model compatibility**: a model for a newer inventory, a model of another feature set and a model of another concept
  catalog (another version or another hash of the tables) are rejected while an older or equal inventory with the
  embedded catalog is accepted; null arguments are rejected
- **Explanation**: for every ambiguous form of the inventory, in two sentences, with a model that has a weight for every
  feature of the sentence and every candidate and a shared prior for every concept and role, the terms of each candidate
  add up to its integer score, the chosen reading equals the one `Classify` returns, the confidence equals it exactly
  and equals the softmax of the explained scores (to twelve decimals), no term is 0 or unnamed, and the kinds concept,
  shared concept, part of speech, structure, lexical and bias all occur. A model trained on the record examples explains
  *They will record the meeting.* with named terms for the bias, the words around the target, the bag, the structure and
  tag features, and one term for every concept that holds (counted with the catalog); without the text, or with a text
  that does not belong to the tokens, the names keep their template and offset and show no word. The adjective cue is a
  term `cue: adjective` of exactly the integer bonus on the adjective reading only; the metal context cue is the term
  `cue: context (lead.metal)` of 192 (3.0 log-odds) and the model's bias is the only term of the other reading; the
  shared prior gives one term per active concept, named with the role, for the candidate whose role has weights, and
  none for the other. The runner-up and the margin are exact (the margin 106 is the cue 141 minus the bias 35), the
  margin terms are the largest differences by name and an `all other` remainder and add up to the margin, an exact tie
  gives the first candidate, the next one as runner-up, a margin of 0 and no terms, a single-candidate form gives one
  candidate without a runner-up or terms, a target outside the sentence is rejected for both kinds of form, the observer
  is not called, and concurrent callers get the single-threaded explanation term for term
- **Feature names**: the extractor's features of a real target all get a specific, unique name with and without the
  text; words are shown normalized (lower case, a number as `<num>`, the sentence markers `<S>` and `</S>`), punctuation
  shows the sentence edge, none or the mark (with the text), and tags, tag pairs, classes, distances and positions are
  named from their codes
- **Allocation**: 1,000 classifications of an ambiguous form after warm-up allocate 0 bytes on the calling thread
- **Thread safety and observer**: concurrent callers obtain the single-threaded results; the observer receives the
  running count of model-scored classifications only
- **Model supply**: the embedded provider is configured and loads the embedded model, the provider with no source is
  not configured and has no model, concurrent first requests all receive a classifier whose predictions equal those
  of a sequentially obtained one, and an absent, corrupt, unreadable, newer-inventory, other-feature-set or
  other-concept-catalog model is
  reported as a status value with no classifier and never as an exception. Whether a source is opened lazily, once, and
  whether a failure is cached rather than retried are design choices (see *HeteronymClassifier Design*) and are not
  asserted

#### Test Scenarios

##### Decision

**Tests**: `HeteronymClassifier_Classify_NoWeights_TieGoesToFirstCandidate`,
`HeteronymClassifier_Classify_NonCandidateWithHugeWeight_NeverWins`,
`HeteronymClassifier_Classify_TwoCandidates64Apart_ConfidenceIsCalibratedSoftmax`,
`HeteronymClassifier_Classify_ThreeCandidates_ConfidenceIsInRangeAndTopOne`,
`HeteronymClassifier_Classify_SingleCandidateForm_ReturnsConfidenceOne`,
`HeteronymClassifier_Classify_TargetOutsideSentence_ThrowsArgumentOutOfRangeException`

With an empty model, `record` in `I want to record it .` is `record.noun`, which is listed before `record.verb` in the
forms table, with a confidence of exactly 0.5. A bias weight of 32,767 for `read.past`, which is not a candidate of
`record`, changes nothing. A weight of 64 on the bias feature of `record.verb` at scale 64 and temperature 2 makes
`record.verb` win with the confidence 1/(1+e^-0.5). For the first form of the inventory with three candidates, a weight
of 128 on the middle candidate makes it win with the confidence e^2 / (e^2 + 2). The first single-candidate form
returns its only reading with confidence exactly 1. A target that is negative, equal to the sentence length or
`int.MaxValue` throws `ArgumentOutOfRangeException` naming `target` for an ambiguous form, and a target equal to the
length does so for a single-candidate form.

##### Model scoring

**Tests**: `HeteronymClassifier_Classify_ReadingsTheModelDoesNotName_ScoreZeroAndOtherHeadwordsAreIsolated`,
`HeteronymClassifier_Classify_SharedPrior_AddsToTheRoleOfEveryCandidate`,
`HeteronymClassifier_ScoreModel_ReadingTheModelDoesNotName_GetsNoSharedPrior`,
`HeteronymClassifier_ScoreModel_ReadingTheModelNames_GetsItsSharedPrior`,
`HeteronymModel_Embedded_NamesEveryReadingOfTheInventory`,
`HeteronymClassifier_Classify_TwoCandidates64Apart_ConfidenceIsCalibratedSoftmax`

A model that holds a bias of 200 for `lead.metal` alone (it names no other reading) makes `lead` in
`We saw the lead there .` the metal, while `record` in `I want to record it .` is the tie of an empty model
(`record.noun`, confidence exactly 0.5): the weight of the lead group does not reach the record candidates, and the
readings the model does not name score 0. A model that names the readings of `record` and holds a prior of 64 for the
role `verb` for every concept that holds for `record` in `I want to record it .` makes `record.verb` win with the
confidence 1/(1+e^-(n*64/64)), n being the number of concepts that hold (to nine decimals); the weight of a candidate's
own group and the prior of its role are the only evidence. A model that names `record.noun` only, with a prior of 32 for
the role `noun` and of 64 for the role `verb`, scores `record.noun` n*32 and the reading it does not name exactly 0 (the
64 of its role is not given to it), so the named reading wins in the classification and in the explanation: the
explanation lists the n prior terms of the named reading, none for the other, and the terms add up to each score; with
both readings named the verb reading wins by its larger prior and both scores equal the sum of their terms. The shipped
model names every reading of the inventory (checked by a test), so the rule changes none of its decisions. The scenario
of the confidence formula (the bias of `record.verb` at 64) is also described under *Decision*.

##### Adjective cue

**Tests**: `HeteronymClassifier_Classify_AdjectiveCue_DecidesAWeaklyContestedAdjective`,
`HeteronymClassifier_Classify_AdjectiveCueAgainstAConfidentModel_ModelWins`

The contexts are built with explicit tags. A bias weight of a quarter of the cue's odds (scale 64, temperature 1) for
`minute.time`: `very minute and clear` (`ADV ADJ CCONJ ADJ`), `so minute that`, `grey and minute` and
`minute and very clear` give `minute.tiny` with a confidence above one half; `wait a minute` (`NOUN`),
`the very minute he came` (`very` tagged `ADJ`, `minute` tagged `NOUN`), `very minute` with `minute` tagged `NOUN` and
`a minute and clear` with a noun after the conjunction keep `minute.time`. A bias of twice the cue's odds keeps
`minute.time` for `very minute` (`ADV ADJ`).

##### Auxiliary cue

**Tests**: `HeteronymClassifier_Classify_AuxiliaryCue_DecidesAWeaklyContestedAuxiliary`,
`HeteronymClassifier_Classify_AuxiliaryCueAgainstAConfidentModel_ModelWins`,
`HeteronymClassifier_Classify_AuxiliaryCueOnAWordWithoutAnAuxiliaryReading_ChangesNothing`,
`EnglishTextAnalyzer_Analyze_DoesAfterASubject_IsTheVerbAndAFreeStandingNounStaysThePlural`,
`EnglishTextAnalyzer_Analyze_OtherHeteronymAfterASubject_KeepsItsReading`

The contexts are built with explicit tags and a bias weight of a quarter of the cue's odds for `doe.plural`:
`despite this , Jones does have a heart` (`PROPN AUX`), `Bob does have a car`, `She does not agree`,
`The system does work`, `He does it daily` and `Who does that` give `do.verb`; `The does and the stags grazed`,
`A herd of does was seen`, `Two does grazed near the fence` (`AUX` after `NUM`), `Wild does grazed` (after `ADJ`),
`Their does grazed` and `Her does grazed` (possessives tagged `PRON`), `Bob does have a car` with `does` tagged `NOUN`,
`does she agree` (first word) and `Where does it go` (after an adverb) keep `doe.plural`. A bias of twice the cue's odds
keeps `doe.plural` for `Bob does have`. For `read` tagged `AUX` after a name the test holds, but the model's
`read.present` is kept because no reading of it has an `AUX` hint. The analyzer test runs the embedded model and the
real tagger: the flagged sentence (a name after a comma adverbial), the same construction with other names,
`She does not agree.`, `The system does work.`, `He does it daily.`, `Where does it go?`, `Rarely does he complain.` and
`Who does that?` give `do.verb`; `The does and the stags grazed in the meadow.`, `The does and fawns grazed.`,
`A herd of does was seen at dawn.` and `The hunters saw does in the forest.` give `doe.plural`; the wind in
`The wind blew across the field.` stays `wind.air`. `Two does grazed near the fence.` is a known failure of the model
alone and is not asserted.

##### Postnominal adjective cue

**Tests**: `HeteronymClassifier_Classify_PostnominalCue_DecidesTheBaseFormAfterASingularIndefinitePronoun`,
`HeteronymClassifier_Classify_PostnominalCue_ActsThroughTheAdjectiveHintOfAnyHeteronym`,
`HeteronymClassifier_Classify_PostnominalCueAgainstAConfidentModel_ModelWins`,
`HeteronymClassifier_HasPostnominalCue_Structure_FiresOnlyWhereTheBaseFormCannotBeAVerb`,
`EnglishTextAnalyzer_Analyze_HeteronymAfterAnIndefinitePronoun_IsTheAdjectiveAndAVerbStaysTheVerb`

The contexts are built with explicit tags and a bias weight of a quarter of the cue's odds for `present.verb`. The
positive group has the base form after `everyone`, `anyone`, `nobody`, `everybody`, `everything` and `something`, with
an adverbial, a verb, an auxiliary or the end of the sentence after the word. The controls are the cases where the base
form is a verb (an object or complement after the word, an inverted question, a causative, a comma, a plural noun, a
third-person form, a pronoun that is not indefinite) and a model that is sure of the verb. The structure test alone is
checked for the first token of a sentence, the end of a sentence and each blocking class. The analyzer test runs the
embedded model and the real tagger: the flagged sentence, `Everyone present agreed.`, `Anyone present could see.`,
`Someone present spoke.`, `Everyone present at the meeting agreed.`, `I want everyone present.`,
`Nobody present knew the answer.`, `Everybody present signed the form.` and `Everything present was destroyed.` give
`present.adj-noun`, as do `Anyone close to him knew.` (`close.adj-noun`) and `Everyone content with the plan left.`
(`content.satisfied`); `Let everyone present their ideas.`, `I told everyone present the news.`,
`Did anyone present a plan?`, `Will everyone present the report?`, `Everyone, present the findings.`,
`Everyone presents well.`, `He will present the plan.`, `They present the findings.` and
`Does anyone live in this house?` give the verb.

##### Unit-modifier cue

**Tests**: `HeteronymClassifier_Classify_UnitModifierCue_PrefersTheAdjectiveOverAProperNameBeforeAFormationNoun`,
`HeteronymClassifier_Classify_UnitModifierCueAgainstAConfidentModel_ModelWins`,
`HeteronymClassifier_HasUnitModifierCue_Structure_FiresOnlyBeforeACapitalizedFormationNoun`,
`HeteronymClassifier_HasUnitModifierCue_FormationNounBeforeTheWord_DoesNotFire`,
`EnglishTextAnalyzer_Analyze_CapitalizedWordBeforeAFormationNoun_IsTheAdjectiveAndACityStaysTheCity`

The contexts are built with explicit tags and a bias weight of a quarter of the cue's odds for the reading the model
leans to. The positive group has *Mobile* before *Task Force Omega-2*, *Task Forces*, *Infantry*, *Command*, *Division*
and *Units* (after a preposition, a determiner or nothing) and *August* before *Brigade*. The controls are the cases the
cue is narrow against: city phrases (*Mobile Bay Command*, *Mobile County*, *Mobile Police Department*), second words
that are not in the closed list (*Team*, *Task Group*, a lone *Task*), a formation noun that is not capitalized, a
lower-case and an all-capital target, a formation noun before the word, a city after a preposition of place or after
*downtown*, and *the Content Division*, whose word has no proper-name reading. The structure test alone is checked for
each formation noun and the cases above, and a model that is sure of the city keeps it. The analyzer test runs the
embedded model and the real tagger: the flagged sentence, *He was assigned to Mobile Task Force Omega-2.*, *Mobile
Infantry arrived in the port of Mobile.* (the unit, the first word), *A member of the Mobile Infantry spoke.* and
*Mobile Command ordered a retreat.* give `mobile.movable`, as do *A mobile phone rang.* and *Mobile devices are
popular.*; *She lives in Mobile, Alabama.*, *He flew to Mobile.*, *They left Mobile at dawn.*, *We drove through
downtown Mobile.*, *Mobile Bay is a large estuary.*, *The infantry left for Mobile.* and *The Infantry Division left
Mobile.* give `mobile.city`, and *The Content Division published the report.* gives `content.noun`.

##### Noun-form, past-time and context cues

**Tests**: `HeteronymClassifier_Classify_NounFormCue_DecidesAFormThatOnlyOneReadingMakesANoun`,
`HeteronymClassifier_Classify_PastTimeCue_DecidesTheTenseOfAWeaklyContestedVerb`,
`HeteronymClassifier_Classify_ContextCue_DecidesAReadingTheTrainingDataSeldomShows`,
`HeteronymClassifier_Classify_LeadMaterialCue_DecidesTheMetal`,
`HeteronymClassifier_Classify_LeadMaterialCue_BlockedForAVerbTag`,
`HeteronymClassifier_Classify_LeadNoCueWord_KeepsTheModel`,
`HeteronymClassifier_ContextCuePrior_IsPerReading`, `HeteronymClassifier_Classify_RowLineCue_DecidesTheLine`,
`HeteronymClassifier_Classify_RowLineCue_KeepsTheQuarrel`,
`HeteronymClassifier_ContextCuePrior_RowLine_AddsTheTableWordAndTheStructure`,
`HeteronymClassifier_Classify_LeadGuideCue_DecidesTheGuide`,
`HeteronymClassifier_Classify_LeadGuideCue_KeepsTheMetalAndTheModifier`,
`HeteronymClassifier_ContextCuePrior_LeadGuide_IsPerReading`, and, end to end with the embedded model,
`EnglishTextAnalyzer_Analyze_LeadInAMaterialContext_IsTheMetalAndTheGuideKeepsItsReading` and
`EnglishTextAnalyzer_Analyze_RowInATableOrASeries_IsTheLineAndTheQuarrelKeepsItsReading`

The contexts are built with explicit tags and a bias weight for one reading below the cue's odds: `a knife wound or`
(`DET NOUN NOUN CCONJ`) gets `wound.injury` and `she wound the clock` keeps `wind.coil`; `yesterday I read the book`,
`two days ago she read it`, `last night we read aloud`, `she read it two days ago` and `last night , I read it` get
`read.past`, while `yesterday I wanted to read`, `last night I did not read`, `I read the book`, `at last we read it`
and a past-time word after `and`, `because` or `;` keep `read.present`; `a deep muscle tear and`, `a tear in the fabric`
and `wear and tear` get `tear.rip`, while `a tear ran down her cheek` and a cue word four words away keep `tear.drop`.
For `lead`, with a model that leans weakly toward `lead.guide`: `the lead pipe leaked`, `lead pipes leak`,
`lead paint is dangerous`, `lead shot was banned`, `lead is toxic`, `the lead and tin alloy melted` and
`the lead investigator studied poisoning` (three words away, the accepted cost) get `lead.metal`;
`they lead the pipe fitters`, `she will lead the paint crew`, `lead the paint crew now` and a `lead` tagged `AUX` keep
`lead.guide` (the block), and so do `the lead singer quit`, `the lead role is mine`, `he took the lead in the race`,
`a heavy metal lead guitarist`, `the lead sheet` and a poisoning word four words away (no cue word in the window).
`HeteronymClassifier_ContextCuePrior_IsPerReading` shows that the two vocabularies do not mix: *fabric* gives
`lead.metal` nothing and *pipe* gives `tear.rip` nothing. The end-to-end theory reads the embedded model's `lead` in the
same sentences and the idioms (*They melted lead*, *He put lead in the paint*) and expects the metal or the guide as
listed; the regression overlay rows `reg-0558` to `reg-0566` and the replay of `L118-03` keep it from returning. For
`row`, with a model that leans weakly toward `row.argument`: `each row of the table has a column`,
`every row in the grid is numbered`, `insert a row above the header`, `select the row and the column you want`,
`the aisle row was empty`, `the seats in the row were taken`, `she sat in the first row of seats`,
`he sat in the front row`, `select the entire row`, `the top row is the header`, `they won three games in a row` and
`it rained for five days in a row` get `row.line`; `they had a row about money`, `a row with the neighbors`,
`a noisy row`, `she was in a row with her boss`, `they are in a row over the hedge`, `a row about the seating plan` and
`the row about the spreadsheet` (the quarrel preposition blocks the cue even with a table word near),
`their first row as a couple` and `the club 's first row` (a possessive before the word of position), `another row`,
`the club 's second row` (not words of position) and the verb `the two sisters row near the seats` (the vocabulary is
blocked for a verb tag) keep `row.argument`.
`HeteronymClassifier_ContextCuePrior_RowLine_AddsTheTableWordAndTheStructure` shows the table word and the structure add
up (twice the prior for *every row in the grid*), each acts alone, and *row* gets nothing next to a place that is not a
table (*at the stadium*) and `row.argument` never gets the cue. The end-to-end theory reads the embedded model's `row`
in these frames and in the boat verb (*She will row the boat*, *I can row a boat*, *He taught me to row a boat*), which
must stay the line; the regression overlay rows `reg-0567` to `reg-0583` and the replay of `L122-13` keep it from
returning. For the guide `lead`, with a model that leans weakly toward `lead.metal`: `follow my lead`,
`she followed his lead`, `we will follow their lead`, `the dog 's lead was red` (the possessive of a dog),
`the puppy 's lead was too short`, `the detective had a lead`, `a promising lead was found`, `that is a very good lead`,
`that is another lead` and `keep the dog on a lead` get `lead.guide`; `my lead pencil broke`,
`a lead pipe ran under the kitchen`, `a small lead fragment` (a noun after `lead`), `her lead role` (an adjective after
it), `he found a toxic lead` (a material word near), `a lead in the pipe was found`, `the team 's lead grew` and
`the guide 's lead brought scouts` (the possessive of a noun that is not a dog is no cue),
`there is no lead in the paint`, `any lead would help`, `they melted lead` and `lead is toxic` (no determiner of the
cue) keep `lead.metal`. `HeteronymClassifier_ContextCuePrior_LeadGuide_IsPerReading` shows that the guide cue and the
metal cue each act on their own reading only (*follow my lead* gives the guide a prior and the metal none, *the lead
pipe leaked* the reverse); the regression overlay rows `reg-0584` to `reg-0595` and the replays of `L122-04` to
`L122-06` keep the guide from returning to the metal, and the replay of the control `L122-07` pins the hyphenated
compound.

##### Read-tense cues

**Tests**: `HeteronymClassifier_HasFrontedBaseFormCue_Structure_FiresOnlyForTheConcessiveClause` (a twenty-row theory,
with the same shape tagged as a noun and as an adjective, which must not fire),
`HeteronymClassifier_Classify_FrontedBaseFormCue_DecidesTheTenseAgainstAWeakLeanToThePast`,
`HeteronymClassifier_HasPastNarrativeCue_Structure_FiresOnlyForAFiniteVerbAfterItsSubjectInAPastNarration` (a
sixteen-row theory), `HeteronymClassifier_Classify_PastNarrativeCue_IsAWeakPriorForTheZeroMarkedPast`,
`EnglishTextAnalyzer_Analyze_ReadAndItsCompounds_FollowTheClauseAndTheTense` (a seventeen-row theory)

The structure tests pass explicit tags and check the positives (`yet read as I might`, a determiner and a noun as the
subject, a name, a quotation, the narrations with a pronoun, a noun, a name, an adverb between) and the counter-examples
listed in the acceptance criteria, one by one, because each is a class of the construction that the cue must not touch.
Two boundaries are recorded as such: an adjective between the determiner and the subject (`read as the old man might`)
is not matched, and a past auxiliary inside another quotation does not count. The classification tests use a bias weight
of a quarter of the cue's odds for the reading the model leans to, and a bias of twice the cue's odds for the confident
model. The analyzer test runs the embedded model and the real tagger on the three flagged sentences (the long sentence
with `reread` in full), own-written sentences for each class and the compounds: `Yet read as I might, ...`,
`Read as he might, ...`, `But read as we may, ...`, `Read as you will, ...`, `He reread the letter yesterday.`,
`I will reread it tomorrow.`, `They proofread the report last night.`, `Please proofread the report before noon.`,
`He misread the sign yesterday.` and `Do not misread the sign.` give the reading the grammar says, as do the narrations
(`... the words which I read.`, `The old man was alone, and the children read quietly by the fire.`,
`She had been ill for weeks, but I read the letter to her again.`) and the controls (`He read as I might have.`,
`He said I read too much.`, `We read every morning and discuss the book.`).

##### Model compatibility

**Tests**: `HeteronymClassifier_Constructor_InventoryVersionCompatibility_IsChecked`,
`HeteronymClassifier_Constructor_FeatureSetAndConceptCatalogCompatibility_IsChecked`,
`HeteronymClassifier_Constructor_NullArgument_ThrowsArgumentNullException`

A model written for the inventory revision plus one is rejected with an `InvalidDataException` whose message names the
newer inventory; models for revision 1 and for the current revision are accepted. A model whose header names a feature
set one above the build's is rejected as a different feature set; a model with one bit of the embedded catalog's hash
flipped and a model with another concepts version are rejected as a different concept catalog; a model written for the
embedded catalog is accepted. A null inventory and a null model throw `ArgumentNullException`.

##### Thread safety and observer

**Tests**: `HeteronymClassifier_Classify_ConcurrentCallers_GetSingleThreadedResults`,
`HeteronymClassifier_Classify_Observer_ReceivesRunningCount`

A classifier over the fixture model, four sentences with `record` and sixteen tasks of 200 rounds each classify the
same contexts; every prediction equals the single-threaded prediction (the explanation's concurrency is verified under
*Explanation*). The observer (the test seam that lets a caller
act at an exact classification, for example to cancel) is not called for a single-candidate form, and three
classifications of an ambiguous form call it with 1, 2 and 3.

##### Model supply

**Tests**: `HeteronymModelProvider_EmbeddedAndNone_EmbeddedLoadsAndNoneHasNoModel`,
`HeteronymModelProvider_GetClassifier_ConcurrentFirstCalls_GetClassifiersWithSequentialPredictions`,
`HeteronymModelProvider_GetClassifier_NoModel_ReportsNotShipped`,
`HeteronymModelProvider_GetClassifier_CorruptOrFailingSource_ReportsInvalid`,
`HeteronymModelProvider_GetClassifier_ModelOfNewerInventory_ReportsIncompatible`,
`HeteronymModelProvider_GetClassifier_ModelOfOtherFeatureSet_ReportsIncompatible`,
`HeteronymModelProvider_GetClassifier_OtherConceptCatalog_ReportsIncompatible`

The embedded provider is configured and returns a classifier with status `Loaded`, while the provider with no source is
not configured, returns no classifier and reports `NotShipped`. Thirty-two concurrent first requests each receive a
classifier with status `Loaded` that classifies both `record` words of `I want to record a record.` exactly as a
classifier from a separate, sequentially used provider does, and the provider exposes the default inventory. A source
with no model gives `NotShipped` and no classifier, however often it is asked. A model with its last byte changed, a
source that throws `IOException` and one that throws `UnauthorizedAccessException` all give `Invalid` and no
classifier without throwing. A well-formed model written for a newer inventory gives `Incompatible` and no classifier,
and so does a well-formed model whose header names another feature-set version (1, 3 and 65,535) and one that names
another concepts hash.

##### Explanation

**Tests**: `HeteronymClassifier_Explain_EveryAmbiguousForm_TermsSumToTheScoreAndMatchClassify`,
`HeteronymClassifier_Explain_RecordModelWithText_NamesEveryKindOfFeature`,
`HeteronymClassifier_Explain_WithoutTextOrWithForeignText_NamesKeepTemplateAndOffset`,
`HeteronymClassifier_Explain_AdjectiveCue_IsATermOfTheAdjectiveReading`,
`HeteronymClassifier_Explain_ContextCue_NamesTheReadingAndScalesTheLogOdds`,
`HeteronymClassifier_Explain_SharedPrior_ListsEachConceptOfTheRole`,
`HeteronymClassifier_Explain_RunnerUpAndMarginTerms_BreakTheMarginDown`,
`HeteronymClassifier_Explain_NoWeights_IsATieWithNoTerms`,
`HeteronymClassifier_Explain_SingleCandidateForm_HasNoRunnerUpAndNoTerms`,
`HeteronymClassifier_Explain_TargetOutsideSentence_ThrowsArgumentOutOfRangeException`,
`HeteronymClassifier_Explain_Observer_IsNotCalled`,
`HeteronymClassifier_Explain_ConcurrentCallers_GetSingleThreadedExplanations`

The exactness test builds, for every ambiguous form of the inventory, a sentence with the form after *the* and one with
it after *will*, tags them with the real tagger, and writes a model whose weights for every feature of those sentences
and every candidate are a fixed pseudo-random mix of positive, negative and absent values, with a shared prior of
varying weight for every concept and role. For each sentence it checks the acceptance criteria above against
`Classify` on the same model: identical reading and confidence, terms that add up to every candidate's score, scores
that reproduce the confidence, and every kind of term present. The naming tests use the model trained on the record
examples (every feature of *They will record the meeting.* has a weight for the verb reading, so each appears as a term)
and check the exact names, for example `word[-1]=will`, `bigram[-2,-1]=they will`, `bag: meeting` and `class[-1]=modal`.
The cue tests use the tags of the existing cue tests and closed-form integers: the adjective bonus is `round(64 * 2.2)`
= 141 and the metal context cue `round(64 * 3.0)` = 192. The shared-prior test gives the verb role a weight of 64 for
every concept that holds, so the verb reading has that many terms of 64 and the margin is their sum.

##### Feature names

**Tests**: `FeatureDescriber_Describe_EveryTemplate_HasASpecificName`,
`FeatureDescriber_Describe_WordsMarkersNumbersAndPunctuation_AreShown`,
`FeatureDescriber_Describe_CodesAndPositions_AreNamed`
(in `test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/FeatureDescriberTests.cs`)

The first test extracts every feature of a real target with the extractor's observer and names each with and without the
text: none falls back to the generic `feature n(a,b)` name and all names are unique. The second checks words (a
capitalized word is shown lower case, `Dr.` keeps its period), the number form, the sentence markers and the three
punctuation values. The third checks tags, tag pairs, classes, distances, positions, the concept name and the fallback
name of an unknown template.

##### Allocation

**Tests**: `HeteronymClassifier_Classify_AmbiguousForm_AllocatesNothing`

After five warm-up calls, a thousand classifications of `record` in a sentence on the model trained on the record
examples allocate exactly 0 bytes on the calling thread.
