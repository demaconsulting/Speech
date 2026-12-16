### HeteronymClassifier

**Purpose**: Choose which reading of an inventory form a word occurrence has, by scoring only the candidate readings
of that form with the per-word model, and report a temperature-calibrated confidence for the choice; explain a choice as
an exact sum of named terms; and supply the
classifier lazily and once, as a value that says what happened, through the `HeteronymModelProvider`. The unit decides
nothing about annotations, thresholds or overrides: it returns the index of the chosen reading and a number from 0 to
1.

**Data Model**:

- `HeteronymPrediction` (an internal read-only record struct): `ReadingIndex` (the table index of the chosen reading in
  the inventory) and `Confidence` (a number from 0 to 1)
- `HeteronymClassifier` (internal and sealed): the inventory, the model and the embedded `ConceptCatalog` it was built
  from, the model group, ordinal and prior role of every inventory reading (bound once, so a classification does no
  string work), the integer cue bonuses, an optional observer and the count of model-scored classifications. It is
  immutable apart from that counter, which is advanced with `Interlocked`
- `IContributionSink` (an internal interface) and `NoContributionSink` (an empty read-only struct): the scoring code is
  generic over a sink that is told of every non-zero model weight (the index of its feature in the extracted buffer, the
  candidate, whether it is the shared prior, the weight) and every curated cue (`HeteronymCue`, an enumeration, so the
  hot path allocates no name). `Classify` passes `NoContributionSink`, so the calls are specialized away; `Explain`
  passes a recording sink
- `HeteronymExplanation`, `CandidateExplanation`, `FeatureContribution`, `MarginTerm` and `ContributionKind` (internal
  records and an enumeration): the immutable result of `Explain`. `ContributionKind` is `Concept`, `SharedConcept`,
  `Pos`, `Structure`, `Lexical`, `Bias` or `Cue`. A `FeatureContribution` is a kind, a human-readable name, the reading
  index, the integer score and the same value in log-odds (`Score / (scale * temperature)`)
- `FeatureDescriber` (internal and static): names a feature from its identity (template number and two arguments, as the
  extractor's observer reports them), the tokens and the optional analyzed text
- `ModelLoadStatus` (an internal enumeration): `NotShipped` (the provider has no model source, or the source supplied
  none; not an error), `Loaded`, `Invalid` (a model exists but cannot be read: corrupt, truncated or otherwise invalid,
  or the source failed to open) and `Incompatible` (the file is well-formed but does not fit this build)
- `HeteronymModelProvider` (internal and sealed): an optional function that opens the model, an optional inventory (the
  default inventory when null), two optional test observers (a load observer and the classification observer handed to
  the classifier) and a `Lazy<T>` in `ExecutionAndPublication` mode that holds the cached result, a classifier or a
  failure status. The static `Embedded` provider looks for the manifest resource
  `DemaConsulting.Speech.Text.En.Resources.heteronyms.bin`, which the package embeds, so `Embedded` is configured and
  loads the shipped model. The static `None` provider has no source, so it is not configured and its status is
  `NotShipped`

**Scoring and decision.** For a form with several candidates, `Classify` extracts the features of the target once (the
features of the sentence, then one feature for every concept of the catalog that holds), then scores every candidate
with integers only:

- the score of a candidate is the sum, over every extracted feature key `k`, of the integer weight that the candidate's
  headword group stores for `k` and the candidate's reading (found with one dictionary search per feature and group,
  which serves every candidate of the group), plus, for every concept feature, the shared prior weight of the
  candidate's role for that concept. A key with no stored weight adds 0, and so does a reading the model does not name
  (an older model with a newer inventory): it has no group, so it gets neither a per-word weight nor the shared prior
  (the prior is the offset of the model's own fit of a group, which such a reading never took part in), scores exactly 0
  and cannot beat a reading the model names by a prior the model never gave it. The sum is an `int`; the most it can
  reach, about 160 features times 32,767, fits with room to spare. A feature key that occurs twice counts twice
- the highest score wins and a candidate replaces the current best only when its score is **strictly greater**, so an
  exact tie goes to the candidate that comes **first in the order of the rows of `forms.tsv`** (decision: the inventory
  has no default reading, and a trained model's bias feature normally breaks real ties, so exact ties are rare)
- only the candidates of the form are scored, so a reading that is not a candidate can never win, however large the
  weights of its own features
- the weights are exact per headword: the weights that decide a word are the ones of its group (the readings that
  compete for its forms, see *ReadingInventory Design*) and nothing a model holds for another headword reaches its
  candidates; the only evidence shared across words is the prior of the candidate's role for the concepts that hold

The decision uses integers only, so it is identical on every platform and runtime. A form with exactly one candidate is
not ambiguous: the result is that reading with confidence 1 and neither the extractor nor the model is touched.

**Adjective cue.** Grammar that marks the word as an adjective is added to the model's evidence as a fixed prior. When
the tagger tags the target `ADJ` and either a degree adverb tagged `ADV` stands right before it (`very`, `so`, `too`,
`quite`, `extremely`, `most` and 23 more: *very minute*, *so close*, *quite content*) or a coordinating conjunction
joins it to a word tagged `ADJ` (*minute and clear*, *grey and minute*, also after one degree adverb on the right:
*minute and very clear*), every candidate whose part-of-speech hint includes `ADJ` (see *ReadingInventory Design*,
`IsAdjective`) gets the integer bonus `round(scale * temperature * 2.2)` added to its score: odds of about 9 to 1 on the
model's own calibrated scale (`AdjectiveCueLogOdds`). Both signals must agree, the tag and the construction, so a degree
word in another role (*the very minute he came*, where *very* is tagged `ADJ` and *minute* `NOUN`) does not trigger it.
It is a prior, not a rule: a model that is confident of another reading keeps it. Decision: the training data shows
these constructions too rarely for the model to weigh them (the listener-flagged *grey and very minute and clear* got
the time reading
at 0.59), while a degree adverb before a word that the tagger reads as an adjective leaves almost no room for a noun or
a verb. The bonus is computed once from the model's header, so the decision stays integer-only, and the trainer never
sees it: the model and its training record do not contain it, and the evaluation (which runs the analyzer and the
classifier) measures it. The measured effect is in `tools/DemaConsulting.Speech.Text.En.Trainer/RUN-LOG.md`.

**Auxiliary cue.** A subject before an auxiliary is grammar, not vocabulary. When the tagger tags the target `AUX` and
the token right before it is tagged `PROPN`, `NOUN` or `PRON` and is not a possessive word (*my*, *your*, *his*, *her*,
*its*, *our*, *their*, which the tagger may also tag `PRON`), every candidate whose part-of-speech hint includes `AUX`
(see *ReadingInventory Design*, `IsAuxiliary`) gets `round(scale * temperature * 2.2)` (`AuxiliaryCueLogOdds`, odds of
about 9 to 1). The cue is blocked after a determiner, a numeral, an adjective, a preposition, a conjunction or a
possessive, and at the start of a sentence, which are the places where the word is a noun or an inverted auxiliary (*the
does*, *two does*, *of does*, *their does*), so the model keeps its reading there. It is expressed through the
part-of-speech hint, not the word, so a future reading with an `AUX` hint is covered; today only `do.verb` has one, so
the cue acts on the single word *does* and adds nothing for another heteronym. Decision: a listener-flagged sentence
with a name as the subject of *does have* after a comma adverbial read *does* as the plural of *doe* at 0.71, and so do
the same sentences with any other name (*Despite this, Jones does have a heart.*), while the model reads the sentences
without the comma adverbial and those with a pronoun subject right: the training data has 394 rows of `do.verb` against
39 of `doe.plural`, almost all *does not* or *doesn't*, and no row with a name as the subject of *does have*. Training
rows would need the full data audit and a retrain with a flip review, and a general part-of-speech cue was measured and
lost development accuracy (see the noun-form cue), so the cue is a prior limited to a subject followed by an
auxiliary-tagged word. Known residual: *Two does grazed near the fence.* is read as the verb by the model alone (the
tagger tags the word `AUX` after a number); the cue is blocked after a numeral so it does not make that worse, and
fixing it needs a model change.

**Postnominal adjective cue.** A singular indefinite pronoun takes a third-person-singular verb, so the base form of a
word directly after it cannot be a present-tense verb: *everyone present* is the adjective (*everyone who is here*), the
verb would be *presents*. When the token right before the target is one of *everyone*, *everybody*, *anyone*, *anybody*,
*someone*, *somebody*, *nobody*, *everything*, *anything*, *something* and *nothing* (a closed class of grammar words),
every candidate whose part-of-speech hint includes `ADJ` and whose form is the lemma itself (see *ReadingInventory
Design*, `IsAdjective` and `IsBaseForm`; *presents* never qualifies) gets `round(scale * temperature * 3.0)`
(`PostnominalCueLogOdds`, odds of about 20 to 1). The value is larger than the ln 9 of the other grammatical priors
because a violated agreement is a hard constraint; it was chosen by that argument and the gate, not by the flagged
sentence (the model's margin on the flagged sentences is at most ln(0.945/0.055) = 2.8). `HasPostnominalCue` holds the
structure only and is blocked where the base form is grammatical: when the next token starts an object or a complement
(a determiner, a numeral, a noun, a proper noun, an adjective or a pronoun: *let everyone present their ideas*, *I told
everyone present the news*), when an auxiliary or a modal stands before the pronoun (*does anyone live here*, *will
everyone present the report*, *why would anyone abstract money*) and when a verb that takes a bare infinitive after its
object stands before it (*let*, *make*, *help*, *see*, *hear*, *watch*, *feel* and their forms). The cue does not look
at the target's own tag, which the tagger gets wrong exactly here (it tags *everyone present* `VERB` in most probes),
and it is expressed through the hint, so it covers every adjective and verb heteronym after such a pronoun (*anyone
close*, *everyone content*, *someone articulate*), not one word. Decision: the listener-flagged *in order to kill
everyone present* read the verb at 0.79, and so did the same construction after *anyone*, *someone*, *nobody*,
*everybody* and *everything* (0.51 to 0.95); a data fix would need per-lemma rows and the full audit and retrain. Known
residuals: after a plural noun (*the members present voted*) the verb is grammatical and the cue does not apply, so the
model decides (0.63 verb); a relative pronoun after the word (*everybody present who knew*) blocks the cue, because the
pronoun class cannot tell it from an object pronoun.

**Unit-modifier cue.** A capitalized word directly before a capitalized noun for a military formation (*Task Force* or
*Task Forces*, *Infantry*, *Command*, *Division*, *Brigade*, *Battalion*, *Regiment*, *Squadron*, *Platoon*, *Unit*,
*Units*) modifies it. When the word could also be read as a proper name because it is capitalized (a candidate whose
part-of-speech hint includes `PROPN`: the city *Mobile*, the month *August*; see *ReadingInventory Design*,
`IsProperNoun`), every candidate whose hint includes `ADJ` gets `round(scale * temperature * 3.0)`
(`UnitModifierCueLogOdds`, odds of about 20 to 1). `HasUnitModifierCue` holds the structure only (the initial-capital
shape of the word and of the next token, and the next token in the closed list or *task* and *force*), looks at the
words after the target only, does not look at the tag of the word and does not look at a preposition before it. **The
cue is narrow on purpose.** A general rule ("a capitalized *Mobile* with no place frame is the adjective") was tested
and rejected: by the planning measurement 10 of the 52 `mobile.city` rows of the training, development, holdout and
overlay data have no locative preposition before and no *Alabama*, *Bay*, *County* or *River* after (*downtown Mobile*,
*left Mobile at dawn*), so such a prior would push them toward `mobile.movable`, and *Mobile Bay*, *Mobile County* and
*Mobile Police Department* are city phrases that look structurally like *Mobile Task Force*; those, and every phrase
whose second word is not in the list, are untouched. The proper-name condition was added after the first version moved
*The Content Division published the report.* from the noun to `content.satisfied`: a word without a proper-name reading
has nothing the capital letter misleads. The size is ln 20 because ln 9 left the flagged *a veteran of Mobile Task Force
Delta-9* with the city at 0.53 (the tagger tags the capitalized run `PROPN` and the model is then 0.89 to 0.90 sure of
the city); this is the one constant in the classifier that the flagged sentence set, and the cue applies only to the
closed formation phrases. Known cost: a city that names a formation (*the Mobile Division of a police force*) is read as
the adjective. Decision: the listener-flagged sentence with *a veteran of Mobile Task Force Delta-9* (a unit name in
quotes and a person's name after it) read the city; at the start of a sentence the tagger says `ADJ` and the model is
right already.

**Noun-form cue.** A reading can be a noun of its lemma and never a noun of a given form: `wind.coil` is a noun as *a
wind* (a bend), but *wound* is only its past tense (see *ReadingInventory Design*, `CanBeNoun`). When the tagger tags
the target `NOUN`, exactly one candidate can be a noun of the form, and another candidate is ruled out by the form
itself, that candidate gets `round(scale * temperature * 1.0)` (`NounFormCueLogOdds`, odds of about 2.7 to 1). Decision:
the flagged *a knife wound* got the coil reading at 0.55. The prior is small on purpose: the tagger tags a verb `NOUN`
now and then (*the tape wound onto the spool*), and a prior of ln 9 or more, or a hard constraint, lost that development
row; a cue for every noun or verb tag over all heteronyms was measured too and lost 1 to 2 points of development
accuracy and 11 rows of the external `whd-eval` set, so the cue is limited to the forms that rule a reading out by
themselves.

**Past-time cue.** When the target's clause has *yesterday*, *ago*, *previously* or *last* before a word of time (*last
night*, *last week*), before or after the target, and the target does not follow an auxiliary or a particle (*did not
read*, *to read*, *will read* take the base form whatever the time; one adverb may stand between), every past-tense
candidate (role `past`, see `IsPastTense`) gets `round(scale * temperature * 2.2)` (`PastTimeCueLogOdds`). The clause
ends at a coordinating or subordinating conjunction or a semicolon, so the time of another clause does not decide the
word (*I read the book, and yesterday she read it*); a comma does not end it, so a fronted adverbial counts (*Last
night, I read it*). Decision: the tense of *read* depends on words that the training data seldom shows together with
it.

**Fronted base-form cue.** A word the tagger tags `VERB` that starts its clause (before it only conjunctions, adverbs,
interjections and punctuation) and is followed by *as*, an optional determiner, a subject (`PRON`, `NOUN` or `PROPN`)
and a modal (*might*, *may*, *could*, *can*, *would*, *will*) is the base form of a concessive clause (*Try as I might*,
*Read as he might*): a clause without a subject has no past tense. When the form has a past-tense candidate, every
candidate that is not a past tense gets `round(scale * temperature * 3.0)` (`FrontedBaseFormCueLogOdds`, ln 20, odds of
about 20 to 1, a violated structure as in the postnominal cue). `HasFrontedBaseFormCue` holds the structure and the
classifier tests the roles, so the cue acts through `IsPastTense` and covers every past or present heteronym, not one
word. A subject before the verb (*He read as I might have*, *She read as we spoke*), a coordinated verb after a full
clause (*She sang and read as he might*), a missing modal (*Read as you go*) and a missing *as* leave it off. The
training and development data contain no such row (0 of 23,089 aligned rows), so its evidence is the unit tests and the
overlay rows. Known limit: an adjective between the determiner and the subject (*as the old man might*) is not matched.
Decision: the flagged *Yet read as I might* read the past at 0.78.

**Past-narrative cue.** A word tagged `VERB` right after a subject (`PRON` that is not a possessive, `NOUN` or `PROPN`;
one adverb may stand between), with no auxiliary or modal before that subject (*had she read* is an inverted question
and its verb is not finite), in a sentence that has *was*, *were*, *had* or *did* outside the quotation the word is in
(one quotation state is tracked from the straight and curly double quotation marks), gives a past-tense candidate whose
spelling is the form's own (`IsBaseForm`: the zero-marked past, today only `read.past`)
`round(scale * temperature * 1.5)` (`PastNarrativeCueLogOdds`, odds of about 4.5 to 1). It is the weakest prior on
purpose: a present-tense statement inside a past narration (*He was told that I read too much*) is its counter-case, so
it must not outweigh a confident model. Evidence: over the training and development rows it acts on 19 rows, 18 with the
past reading (the one miss has its *was* in a subordinate clause), and over the gate sets it fixes one natural-holdout
row and breaks none. Decision: the flagged *the words which I read* in a sentence with *had* and *was* read the present
at 0.76 (the model's margin there is ln(0.76 / 0.24) = 1.15, so a smaller prior would not move it).

**Context cues.** A short table of cue words per reading marks a use the training data seldom shows: for `tear.rip`,
words of the body and of materials (*muscle*, *ligament*, *tendon*, *hamstring*, *fabric*, *canvas*, *seam*, *wear*
and 15 more). A candidate with a cue word within three words of the target (`ContextCueWindow`) gets
`round(scale * temperature * 2.2)` (`ContextCueLogOdds`). Decision: the training data has one noun use of the rip
reading against its verb uses and the noun uses of the drop from the eye, so the flagged *a deep muscle tear* got the
drop at 0.72. Adding training rows was tried (a fourth synthetic round of 110 rows): it fixed the flagged words, but
it moved other readings in the held-out checks (*the bass player caught a bass*, *a tear in his eye*, *I
read every night*), so the data round was not kept. All the cues, like the adjective cue, are priors that the trainer
never sees and that leave a confident model its reading.

**Material cue of `lead`.** The same table carries a second entry, `lead.metal`, with its own strength and a flag that
blocks the cue for a verb. Each entry of the table is `(reading, words, log-odds, blocked-for-verbs)`; `tear.rip` has
`ContextCueLogOdds` (ln 9) and no block, `lead.metal` has `LeadMetalCueLogOdds` = ln 20 = 3.0 and the block.
`ContextCuePrior` returns the log-odds of the entry when the reading has cue words and one is within three words of the
target and, for a blocked entry, the tagger does not tag the target `VERB` or `AUX`, and 0 otherwise; `HasContextCue`
(used by the trainer's cue mirror) is `ContextCuePrior > 0`, so the evaluator needs no change. The vocabulary is
**closed**, as every cue prior is: 55 words in four groups, the products and parts made of the metal (*pipe*, *paint*,
*weight*, *apron*, *shot*, *bullet*, *plate*, *crystal*, *solder*, *sinker* and the like, 29), the mined and chemical
forms (*ore*, *mines*, *smelter*, *acetate*, *oxide*, *isotope* and the like, 12), contamination and poisoning
(*poison*, *poisoning*, *toxic*, *contamination*, *exposure*, 7) and the other named metals (*tin*, *zinc*, *copper*,
*mercury*, *arsenic*, *cadmium*, *aluminum*, 7). A metal noun with no listed word near it is read as before. Left out on
purpose are the general words of the domain that stand near the guide as well (*metal*, *heavy*, *soft*, *iron*, *gold*,
*sheet* for the music, *mine* the pronoun) and *flashing* and *ingot*, which two frozen generalization rows marked
`cue_unsolvable=yes` contain. Decision: the committed model reads the metal as a bare noun or a modifier as `lead.guide`
at 0.62 to 0.92 (the flagged *the lead pipe leaked*, and *lead paint*, *lead poisoning*); no training row, because
retraining re-rolls other readings. The shared ln 9 was measured on a 66-sentence probe and left three of 21 material
frames wrong (the sentence-initial *Lead pipes leak*, *Lead shot*, *Lead crystal*); ln 20 left one (a cue word four
words away); the gate sets and the old overlay rows did not separate the two, so the value follows the probe. The tag
block keeps the verb in *They lead the pipe fitters to the site* and *She will lead the paint crew*. Evidence: over all
sets a cue word is in the window of 33 of 78 `lead.metal` rows and of none of the 137 `lead.guide` rows, and the gate
flip report has three `lead.guide -> lead.metal` fixes and no broken row. Known costs: a material word within three
words of a guide use (*the lead pipe fitter*, *took the lead in the mines race*). Not fixed with it, the opposite
direction: *the dog's lead*, *follow my lead*, *found a lead*, and the hyphenated *lead-based*. The opposite direction
is fixed in batch 122 by a structural cue (the next paragraph).

**Structural cue of the guide `lead`.** `ContextCuePrior` also handles `lead.guide`: it adds `LeadGuideCueLogOdds` (ln
20 = 3.0, the value of the metal cue, the same word pair the other way) when `HasLeadGuideCue` holds and no word of the
material vocabulary of `lead.metal` is within three words. The cue is grammar and not a word list: the metal is a mass
noun that takes no indefinite article, and a possessive names the owner of one lead (the example, the leash). The token
directly before *lead* is (a) a possessive determiner (*my*, *your*, *his*, *her*, *its*, *our*, *their*), (b) *a*, *an*
or *another*, also with one adjective and an optional degree adverb between (*a promising lead*, *a very good lead*),
or (c) the possessive clitic *'s* or *'* after *dog*, *dogs*, *puppy* or *puppies* (a closed list, inherent to its
lexical part), and no noun, proper noun or adjective follows *lead* (*a lead pipe*, *my lead pencil*, *her lead role*
keep the model). **The possessive clitic of any other noun is not a cue**: *the guide's lead* and *the team's lead* have
the same structure, and the frozen generalization row `gen-0137` (*The guide's lead brought scouts toward the cairn.*)
is marked as one that no cue may solve, so the evaluation refuses a cue that fires on it. Decision: the committed model
reads the noun after a possessive or an article as the metal at 0.5 to 0.9 (51 metal against 78 guide train rows); no
training row, because retraining re-rolls other readings. A probe of 122 sentences showed ln 9 and ln 20 fixing the same
33 frames with several of them left at 0.51 to 0.55 at ln 9, so ln 20 is used. Evidence: the cue fires on none of the
`lead.metal` rows of any set, and the gate flip report has two `lead.metal -> lead.guide` fixes (`gen-0138`, `gen-0140`)
and no broken row. Not fixed: the possessive of other nouns (*the team's lead*), *the lead* after a plain *the*, *no
lead* and *any lead*, and *dogs' lead ropes*; a leash vocabulary (*dog*, *leash*, *collar* within the window) was left
out because the same words stand near the metal (*Dog toys contain lead*). The hyphenated *lead-based* is a control and
is already right.

**Table and position cue of `row`.** A third entry of the table, `row.line` (blocked for verbs), holds a closed
vocabulary of tables and seating (*column*, *columns*, *seat*, *seats*, *seating*, *aisle*, *aisles*, *grid*,
*spreadsheet*, *matrix*, *database*, *header*, *cell*, *cells*; 14 words, inherent to a cue prior; *table* is left out
on purpose, a row at the dinner table), and `ContextCuePrior` adds a structural cue, `HasRowLineCue`, for the same
reading: a word of position directly before *row* (*each*, *every*, *first*, *last*, *top*, *bottom*, *front*, *back*,
*middle*, *entire*, *next*, *previous*; *another* and *second* are not in the list, the quarrel has them) unless a
possessive or `'s` stands before that word (*their first row as a couple* is a quarrel), and the idiom *in a row*. Both
use the shared `ContextCueLogOdds` (ln 9) and add up when both are there (*every row in the grid*), and a quarrel
preposition right after *row* (*about*, *over*, *with*, *between*) blocks both. Decision: the committed model reads the
bare noun as the quarrel (`row.argument`: 68 rows of the data are quarrels, 107 are lines) at up to 0.98 for *every row
in the grid*; no training row, because retraining re-rolls other readings. The strength was measured on a 97-sentence
probe (table frames, series, quarrels and counter-examples): ln 9 and ln 20 gave the same readings except that ln 20
also read *their row in the column* as the line, so the shared ln 9 is used. Evidence: over all sets a cue (a table
word, a position word or *in a row*) is in none of the 68 `row.argument` rows (28 of them have a quarrel preposition
after *row*) and in 37 of the 107 `row.line` rows, and the gate flip report is empty. A cue for *row of* (*a row of
candles*) was tried and dropped: it solves a frozen generalization row that is marked as one no cue may solve. Known
costs: a quarrel next to a table word (*they had a row in the aisle* is read as the line) and a quarrel about a first,
last or entire something after a plain *the* (*it was the first row of the marriage*). Not fixed: *each row contains a
name* (the model is at 0.97 for the quarrel and one cue is not enough), a sentence-initial *Row three*, a street name
ending in *Row* and a quarrel in *in a row with ...* where the model alone reads the line.

**Confidence.** With the candidate scores `s`, the top score `m`, and the model's `scale` and `temperature`, the
confidence is `1 / sum(exp((s - m) / (scale * temperature)))` over the candidates, computed in `double` and clamped to
the range 0 to 1; it is the softmax probability of the winning candidate at the model's temperature. With no weights at
all, two candidates give exactly 0.5 and three give one third. A higher temperature lowers the confidence and never
changes the decision. Only this reported number uses `Math.Exp`; it may differ in its last bits between platforms, which
rounding to three decimals (as the analyzer does when it writes the confidence) hides except exactly on a rounding or
threshold boundary. That small boundary effect is documented and accepted; the model bytes and the decisions never
depend on it.

**Explanation.** `Explain(sentence, target, formIndex, text)` reports the same decision as a sum of named, additive
terms, so that a person (and a future `analyze --explain` command) can see why a reading won. It runs the same scoring
and cue code as `Classify`, with a sink that records every term, and returns an immutable `HeteronymExplanation`:

- the chosen reading, the confidence (identical to `Classify` for the same input), the **runner-up** (the best of the
  other candidates; the earlier one on a tie), the **margin** (the winner's integer score minus the runner-up's) and,
  for every candidate in the inventory's candidate order, its integer score, its calibrated probability and its terms
- the **terms of a candidate add up exactly (integers) to its score**, including the curated cues; `Explain` throws
  `InvalidOperationException` if they ever did not, because that is a defect and a wrong explanation must never be
  handed out. A term of 0 is not listed; a feature that occurs more than once for the target (a word twice in the bag of
  content words) is one term with its weights added and its count in the name (`bag: tape (x2)`)
- the kinds are `Concept` (the per-word weight of a named concept, named by the concept), `SharedConcept` (the shared
  prior of the candidate's role for the concept, named `<concept> (shared prior, role <role>)`), `Pos` (the tagger's
  tags of the target and its neighbors, such as `target tag VERB (conf 3)` and `tag[-1]=DET`), `Structure` (closed
  classes, distances, position, punctuation, shapes and endings, such as `class[-1]=det` and `words before=2`),
  `Lexical` (the target's form, the words, bigrams and the bag, such as `word[-1]=the` and `bag: password`), `Bias`
  (`per-word bias`) and `Cue` (each curated cue that fired, such as `cue: adjective`, or `cue: context (lead.metal)` for
  the context cue of a reading). The kind of a feature comes from `HeteronymFeatureExtractor.KindOf`, the table next to
  the template constants that the trainer's regularization classes use too
- names show the words when the caller passes the analyzed text that the tokens index (`text`); without it, or when the
  text does not reproduce a token's form hash, a name keeps its template and offset (`word[-1]`) and a word it cannot
  show is named by position or by the hash of the form, so a name is never wrong, only less specific. Names are
  culture-independent
- `GetMarginTerms(top)` breaks the margin down: for every kind-and-name the winner's term minus the runner-up's, the
  `top` largest by absolute value first, then one `all other` term with the sum of the rest; the returned scores add up
  exactly to the margin. A form with one candidate is not scored by the model: its explanation has that candidate with
  score 0, no terms, confidence 1, no runner-up and margin 0

`Explain` allocates its result and is for diagnosis, not for the speech path; `Classify` stays allocation-free because
the sink is a struct that does nothing, so the explanation costs the classification nothing. `Explain` does not count as
a classification for the observer. Thread-safe.

**Key Methods**:

- **`ScoreModel<TSink>`(candidates, features, legacyCount, scores, sink)** (internal): the integer model score of every
  candidate as defined above: the per-word weights of each candidate's group for every feature key, then the shared
  prior weights of its role for the concept keys that follow the first `legacyCount` keys; the sink is told of every
  non-zero weight. It is the **single definition of a candidate's model score**: `Classify`, `Explain` and the trainer's
  evaluator (through the overload without a sink) all use it, so training, run time and explanations cannot disagree
  about a score. It reads only the spans and the model and allocates nothing. Its cost is the model's lookups (one hash
  probe per feature and group, see *HeteronymModel Design*): about 1.1 microseconds per target of the 2.1 of a
  classification on the development rows (measured in the RUN-LOG of the trainer, entry of 2026-12-10, *Classification
  cost*)
- **`ApplyCues<TSink>`** (private): adds the curated cues to the model scores and tells the sink of each; the single
  definition of the cue arithmetic for `Classify` and `Explain`

- **HeteronymClassifier(inventory, model, classified)**: checks that the model fits this build and the inventory, and
  throws `InvalidDataException` otherwise: the model's feature-set version must equal the version this build extracts,
  the model's inventory version must not exceed the inventory's (**inventory-version policy**: an older model works with
  a newer inventory because its weights bind to reading ids, and a reading it does not name scores 0 (no per-word weight
  and no shared prior), but a model of a newer inventory may score readings this build does not know) and the model's
  concept catalog (its version and the SHA-256 of the tables) must equal the embedded `ConceptCatalog` (the concept
  features and the shared prior are only meaningful against the catalog the weights were trained with). A null inventory
  or model throws `ArgumentNullException`. The optional observer receives the running count right after each
  model-scored classification, so a test can act at an exact classification (for example, cancel the analysis at an
  exact word); production passes null
- **Classify(sentence, target, formIndex)**: as above, extracting the features into a stack buffer of
  `HeteronymFeatureExtractor.MaxFeatures` keys, scoring with `ScoreModel` and `ApplyCues` with `NoContributionSink`, and
  choosing; the feature buffer and the candidate scores are on the stack, so a classification allocates nothing. A
  target that is negative or not below the sentence length throws `ArgumentOutOfRangeException`; it is checked first,
  before the single-candidate shortcut, so every form rejects a bad target. Thread-safe: any number of threads may
  classify concurrently on one instance and get the single-threaded results
- **Explain(sentence, target, formIndex, text)**: as above under *Explanation*; the same argument check as `Classify`
- **HeteronymModelProvider.IsConfigured**: whether a model source exists, answered without opening or loading it (for
  the embedded provider, whether the manifest resource exists). An analyzer uses it at construction to decide whether
  the reading family can be effective at all
- **HeteronymModelProvider.Inventory**: the supplied inventory or the default one
- **HeteronymModelProvider.GetClassifier(out status)**: returns the shared classifier and `Loaded`, or null and the
  failure status. The first call runs the load once, under the lazy's lock; every later call, from any thread, gets the
  same result. The load opens the source (null or no source means `NotShipped`), loads the stream strictly (any
  `InvalidDataException`, `IOException`, `UnauthorizedAccessException` or `NotSupportedException` means `Invalid`, and
  so does a failure to open; a well-formed model of another feature-set version loads) and builds the classifier (an
  `InvalidDataException` of the compatibility check, a feature-set mismatch, a newer inventory or another concept
  catalog, means `Incompatible`). The stream is disposed. **A failure is cached as a status value, not as a cached
  exception**, so a
  corrupt model is opened once, not on every request, and every caller sees the same status. Laziness: a provider that
  is never asked for a classifier never opens its source, however it is otherwise used
- **HeteronymModelProvider(open, inventory, loadObserver, classificationObserver)**: the constructor for a model source
  that tests supply (and that `Embedded` uses for the resource); the load observer is called when the load starts, which
  lets a test count loads

**Error Handling**: the constructor, `Classify` and `Explain` throw the argument exceptions above (`Explain` also throws
`InvalidOperationException` for an explanation that does not add up, a defect); the incompatibility of a model
is an `InvalidDataException` from the constructor that the provider turns into the status `Incompatible`. The provider
never throws for a model problem: absence (no model source) is `NotShipped`, a damaged or unreadable model is `Invalid`
and a model that does not fit is `Incompatible`. The one exception is a defective embedded inventory table or concept
catalog, which is a broken build with nothing to degrade to (the provider touches the embedded catalog before it loads
the model, so such a defect is never mistaken for an incompatible model); its `InvalidDataException` propagates from the
load and, because the lazy caches an exception, is the same for every caller. The analyzer turns `Invalid` and
`Incompatible` into one fixed
warning (see *AnalysisDiagnostics Design*) and `NotShipped` (no model source) into silence.

**Dependencies**: `ReadingInventory` (candidates, groups, roles, version), `HeteronymFeatureExtractor` (features,
feature identities and kinds), `ConceptCatalog` (the embedded catalog, concept names and hash), `HeteronymModel`
(weights, prior and the header values) and the framework.

**Callers**: `EnglishTextAnalyzer` (one provider per analyzer, usually the shared `Embedded` one, through its
per-request reading pass), the trainer (`ScoreModel` for model selection and `Classify` for the evaluator's direct
path), the future `speech-cli analyze --explain` (`Explain`) and the tests.
