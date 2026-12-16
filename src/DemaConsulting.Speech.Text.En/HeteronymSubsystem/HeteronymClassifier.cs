namespace DemaConsulting.Speech.Text.En.HeteronymSubsystem;

/// <summary>
///     The outcome of classifying one heteronym occurrence.
/// </summary>
/// <param name="ReadingIndex">The table index of the chosen reading in the <see cref="ReadingInventory"/>.</param>
/// <param name="Confidence">The calibrated confidence of the choice, from 0 to 1.</param>
internal readonly record struct HeteronymPrediction(int ReadingIndex, double Confidence);

/// <summary>
///     Chooses which reading of an inventory form a word occurrence has, by scoring only that form's
///     candidate readings with a <see cref="HeteronymModel"/>, and reports a temperature-calibrated
///     confidence.
/// </summary>
/// <remarks>
///     <para>
///     <b>Candidate-restricted.</b> Only the candidates of the word's form are scored, so a reading that is
///     not a candidate can never win, whatever the weights of the model. A form with one candidate is not
///     ambiguous: its reading is returned with confidence 1 without touching the model.
///     </para>
///     <para>
///     <b>Decision.</b> A candidate's score is the sum, over the extracted features (the features of the sentence and the
///     concepts that hold), of the integer weight that the candidate's headword group stores for the feature's key and the
///     candidate's reading, plus the shared prior weight of the candidate's role for each concept. The highest integer
///     score wins; <b>an exact tie goes to the candidate
///     that comes first in the inventory's <c>forms.tsv</c> row order</b>, because the inventory has no
///     default reading (a trained model's bias feature normally breaks real ties). The decision uses integers
///     only, so it is identical on every platform.
///     </para>
///     <para>
///     <b>Adjective cue.</b> Grammar that marks the word as an adjective is added to the model's evidence as a fixed
///     prior: when the tagger tags the word <c>ADJ</c> and a degree adverb stands right before it (<i>very minute</i>,
///     <i>so close</i>, <i>quite content</i>) or it is coordinated with another adjective (<i>minute and clear</i>,
///     <i>grey and minute</i>), every candidate whose part-of-speech hint includes <c>ADJ</c> gets a bonus worth odds of
///     <see cref="AdjectiveCueLogOdds"/> (about 9 to 1) on the model's own calibrated scale. The model's features
///     see these constructions too rarely to weigh them (the flagged <i>very minute and clear</i> got the time reading at
///     0.59), while a degree adverb before a word that the tagger reads as an adjective leaves almost no room for a noun
///     or a verb. It is a prior, not a rule: a strong contrary verdict of the model still wins. The bonus is an integer, so
///     the decision stays integer-only; the training never sees it, so the model and its training record are unchanged.
///     </para>
///     <para>
///     <b>Noun-form cue.</b> A reading can be a noun of its lemma and still never a noun of a given form: <c>wind.coil</c>
///     is a noun as <i>a wind</i> (a bend), but <i>wound</i> is only its past tense. When the tagger tags such a form
///     <c>NOUN</c> and exactly one candidate can be a noun of it (<see cref="ReadingInventory.CanBeNoun"/>), that
///     candidate gets a prior of <see cref="NounFormCueLogOdds"/> (the flagged <i>a knife wound</i> got the coil reading
///     at 0.55). The prior is small on purpose: the tagger also tags a verb <c>NOUN</c> now and then (<i>the tape wound
///     onto the spool</i>), and a strong prior or a hard constraint lost that development row; a cue for every noun or
///     verb tag over all heteronyms lost 1 to 2 points of development accuracy and 11 rows of the external set, so the
///     cue is limited to the forms that rule a reading out by themselves.
///     </para>
///     <para>
///     <b>Past-time cue.</b> A clause with <i>yesterday</i>, <i>ago</i>, <i>previously</i> or <i>last</i> before a word of time
///     gives a past-tense candidate a prior of <see cref="PastTimeCueLogOdds"/>, unless the word follows an auxiliary or a
///     particle (<i>did not read</i>, <i>to read</i>), which take the base form whatever the time.
///     </para>
///     <para>
///     <b>Context cues.</b> A short table of cue words per reading marks a use the training data seldom shows: a word of
///     the body or of a material within <see cref="ContextCueWindow"/> words of <i>tear</i> (<i>a deep muscle tear</i>, <i>a
///     tear in the fabric</i>, <i>wear and tear</i>) gives the rip reading a prior of <see cref="ContextCueLogOdds"/>. The
///     training data has one noun use of that reading, so the evidence is a prior. The same table holds the material cue of the metal
///     <i>lead</i>: a word of a closed vocabulary of the material domain (<i>pipe</i>, <i>paint</i>, <i>poisoning</i>,
///     <i>tin</i> ...) within the window gives <c>lead.metal</c> a prior of <see cref="LeadMetalCueLogOdds"/> (<i>the lead
///     pipe leaked</i>, <i>lead paint</i>), unless the tagger tags <i>lead</i> <c>VERB</c> or <c>AUX</c> (<i>lead the
///     pipe fitters</i>). The vocabulary is closed by nature of a cue prior: a material word that is not in it gets no help.
///     The line <i>row</i> has a cue of its own against the quarrel: a closed vocabulary of tables and seating (<i>column</i>,
///     <i>seat</i>, <i>aisle</i>, <i>grid</i> ...) near it, or the structure of <see cref="HasRowLineCue"/> (<i>each row</i>,
///     <i>the first row</i>, <i>in a row</i>), gives <c>row.line</c> a prior of
///     <see cref="ContextCueLogOdds"/> each, unless <i>about</i>, <i>over</i>, <i>with</i> or <i>between</i> follows (<i>a row
///     about the seating</i>). The guide <i>lead</i> has its own cue (<see cref="HasLeadGuideCue"/>): a possessive determiner
///     (<i>follow my lead</i>), an indefinite article (also with an adjective between, <i>a promising lead</i>) or the
///     possessive of a dog or a puppy (<i>the dog's lead</i>) directly before <i>lead</i>, with no noun or adjective right
///     after it, gives <c>lead.guide</c> a prior of <see cref="LeadGuideCueLogOdds"/>, unless a word of the material vocabulary
///     is within the window.
///     </para>
///     <para>
///     <b>Auxiliary cue.</b> When the tagger tags the word <c>AUX</c> and the word right before it is a subject-like word
///     (<c>PROPN</c>, <c>NOUN</c> or a <c>PRON</c> that is not a possessive: <i>she does not</i>, <i>the system does work</i>,
///     <i>Jones does have</i>), every candidate whose part-of-speech hint includes <c>AUX</c> gets a prior of
///     <see cref="AuxiliaryCueLogOdds"/> (a flagged sentence with a name as the subject of <i>does have</i> after a comma adverbial
///     read <i>does</i> as the plural of <i>doe</i> at 0.71). The model has too few rows with a subject, such as a name,
///     that is far from the start of a sentence and follows a comma adverbial, so it reads the noun; a subject before an
///     auxiliary is grammar, not vocabulary. The cue is blocked after a determiner, a numeral, an adjective, a
///     preposition or a possessive (<i>the does</i>, <i>two does</i>, <i>of does</i>, <i>their does</i>), where the word is a
///     noun, and it is expressed through the part-of-speech hint, so it covers a future auxiliary reading as well. Today
///     only <c>do.verb</c> has an <c>AUX</c> hint, so it acts on one word. It is a prior like the others: a strong
///     contrary verdict of the model still wins.
///     </para>
///     <para>
///     <b>Postnominal adjective cue.</b> A singular indefinite pronoun (<i>everyone</i>, <i>anyone</i>, <i>someone</i>,
///     <i>nobody</i>, <i>everything</i> ...) takes a third-person-singular verb, so the <em>base form</em> of a word that
///     directly follows it cannot be a present-tense verb: <i>everyone present</i> is the adjective (<i>everyone who is
///     here</i>), the verb would be <i>presents</i>. The tagger and the model read the verb (the flagged <i>in order to kill
///     everyone present</i> got the verb reading at 0.79). When the word right after such a pronoun is the base form of the
///     lemma of a candidate (<see cref="ReadingInventory.IsBaseForm"/>), every candidate whose part-of-speech hint includes
///     <c>ADJ</c> gets a prior of <see cref="PostnominalCueLogOdds"/> (odds of 20 to 1: a violated agreement is a hard
///     constraint, larger than the grammatical cues of the other priors). The cue is blocked where the base form is
///     grammatical: when an object or a complement starts right after the word (a determiner, a numeral, a noun, an
///     adjective or a pronoun: <i>let everyone present their ideas</i>, <i>I told everyone present the news</i>), after an
///     auxiliary or a modal before the pronoun (<i>does anyone live here</i>, <i>will everyone present the plan</i>), and
///     after a verb that takes a bare infinitive after its object (<i>let</i>, <i>make</i>, <i>help</i>, <i>see</i>, <i>hear</i>
///     ...). It is expressed through the part-of-speech hint, so it covers every adjective and verb heteronym after such a
///     pronoun (<i>anyone close</i>, <i>everyone content</i>), not one word. After a plural noun (<i>the members present
///     voted</i>) the verb is grammatical, so the cue does not apply there; that construction stays with the model.
///     </para>
///     <para>
///     <b>Unit-modifier cue.</b> A capitalized word directly before a capitalized noun for a military formation (<i>task
///     force</i>, <i>infantry</i>, <i>command</i>, <i>division</i>, <i>brigade</i>, <i>battalion</i>, <i>regiment</i>,
///     <i>squadron</i>, <i>platoon</i>, <i>unit</i>) modifies it. When the word could also be read as a proper name because
///     it is capitalized (a candidate whose part-of-speech hint includes <c>PROPN</c>: the city <i>Mobile</i>, the month
///     <i>August</i>), every candidate whose hint includes <c>ADJ</c> gets a prior of <see cref="UnitModifierCueLogOdds"/>
///     (odds of 20 to 1; the flagged <i>a veteran of Mobile Task Force
///     Delta-9</i> got the city at 0.89 because the tagger tags the capitalized run as proper nouns). This cue is
///     <b>narrow on purpose</b>: a general rule that a capitalized <i>Mobile</i> without a place frame is the adjective was
///     tested and rejected, because the training, development, holdout and overlay data have city rows with no locative
///     preposition and no <i>Alabama</i> or <i>Bay</i> (<i>downtown Mobile</i>, <i>left Mobile at dawn</i>), and city
///     phrases such as <i>Mobile Bay</i>, <i>Mobile County</i> and <i>Mobile Police Department</i> look structurally like
///     <i>Mobile Task Force</i>. Only a formation noun right after the word is a reliable signal, and the cue looks at the
///     words after the target only (it is not symmetric like the context cue), so <i>the infantry left for Mobile</i> is
///     not touched. A preposition before the word does not matter (<i>a veteran of Mobile Task Force</i>, <i>assigned to
///     Mobile Infantry</i>). The proper-name condition keeps the cue off a capitalized word that has no proper-name reading
///     to correct (<i>the Content Division</i> is a division about content, not a satisfied one); a city that names a
///     formation (<i>the Mobile Division</i> of a police force) is read as the adjective, which is the known cost of a
///     narrow structural cue.
///     </para>
///     <para>
///     <b>Confidence.</b> With scores <c>s</c> and the top score <c>m</c>, the confidence is
///     <c>1 / sum(exp((s - m) / (scale * temperature)))</c> over the candidates, clamped to [0, 1]. Only this
///     reported number uses <see cref="Math.Exp(double)"/>; it can differ in the last bits between platforms,
///     which rounding to three decimals hides except exactly on a rounding or threshold boundary.
///     </para>
///     <para>
///     <b>Explanation.</b> <see cref="Explain"/> returns the same decision as a sum of named terms: the per-word weight of
///     each named concept, part-of-speech, structure and lexical feature and of the bias, the shared prior of each
///     concept for the candidate's role, and each curated cue. The terms are integers that add up exactly to the
///     candidate's score, so the explanation can never disagree with the decision. Both methods run the same scoring
///     code; the scoring is generic over a sink (<see cref="IContributionSink"/>) that <see cref="Classify"/> sets to an
///     empty struct, which keeps the classification free of any cost for the explanation.
///     </para>
///     <para>
///     Instances are immutable and thread-safe; <see cref="Classify"/> allocates nothing (its feature buffers
///     are on the stack).
///     </para>
/// </remarks>
internal sealed class HeteronymClassifier
{
    /// <summary>The prior log-odds the adjective cue adds to an adjective reading (ln 9: odds of about 9 to 1).</summary>
    internal const double AdjectiveCueLogOdds = 2.2;

    /// <summary>The prior log-odds the auxiliary cue adds to an auxiliary reading (ln 9: odds of about 9 to 1).</summary>
    internal const double AuxiliaryCueLogOdds = 2.2;

    /// <summary>
    ///     The prior log-odds the postnominal adjective cue adds to an adjective reading (ln 20: odds of about 20 to 1). Larger
    ///     than the other grammatical priors because a base form after a singular indefinite pronoun breaks subject-verb agreement.
    /// </summary>
    internal const double PostnominalCueLogOdds = 3.0;

    /// <summary>
    ///     The prior log-odds the unit-modifier cue adds to an adjective reading (ln 20: odds of about 20 to 1). A ln 9 prior left
    ///     the flagged sentence with the city at 0.53, because the model is confident (0.89 to 0.90) of the city reading when the
    ///     tagger tags the capitalized run as proper nouns.
    /// </summary>
    internal const double UnitModifierCueLogOdds = 3.0;

    /// <summary>The prior log-odds the noun-form cue adds to the one reading that can be a noun (1: odds of about 2.7 to 1).</summary>
    internal const double NounFormCueLogOdds = 1.0;

    /// <summary>
    ///     The prior log-odds the fronted base-form cue adds to every reading that is not a past tense (ln 20: odds of about 20
    ///     to 1): a verb with no subject before it that is followed by <i>as</i>, a subject and a modal (<i>read as I might</i>)
    ///     is the base form, never the past tense, which a subject-less clause cannot have.
    /// </summary>
    internal const double FrontedBaseFormCueLogOdds = 3.0;

    /// <summary>
    ///     The prior log-odds the past-narrative cue adds to a zero-marked past tense (1.5: odds of about 4.5 to 1). Weak on
    ///     purpose: a present-tense statement inside a past narration (<i>he was told that I read too much</i>) is its counter-case.
    /// </summary>
    internal const double PastNarrativeCueLogOdds = 1.5;

    /// <summary>The tag code of <c>VERB</c>.</summary>
    private static readonly byte VerbTag = HeteronymContext.UposCode("VERB");

    /// <summary>The tag code of <c>INTJ</c>.</summary>
    private static readonly byte InterjectionTag = HeteronymContext.UposCode("INTJ");

    /// <summary>The tag code of <c>PUNCT</c>.</summary>
    private static readonly byte PunctuationTag = HeteronymContext.UposCode("PUNCT");

    /// <summary>The hash of <i>as</i>, which follows the fronted verb of a concessive clause (<i>try as I might</i>).</summary>
    private static readonly uint AsHash = FeatureHashing.Fnv1a("as");

    /// <summary>The hashes of the modals that close a concessive clause (<i>as I might</i>, <i>as he may</i>, <i>as we will</i>).</summary>
    private static readonly HashSet<uint> ConcessiveModals =
        [.. new[] { "might", "may", "could", "can", "would", "will" }.Select(word => FeatureHashing.Fnv1a(word))];

    /// <summary>The hashes of the past auxiliaries and copulas that put a narration in the past (<i>was</i>, <i>were</i>, <i>had</i>, <i>did</i>).</summary>
    private static readonly HashSet<uint> PastAuxiliaryWords =
        [.. new[] { "was", "were", "had", "did" }.Select(word => FeatureHashing.Fnv1a(word))];

    /// <summary>The surface hashes of the straight and curly double quotation marks, which open or close a quotation.</summary>
    private static readonly HashSet<uint> QuotationMarks =
        [.. new[] { "\"", "\u201C", "\u201D" }.Select(mark => FeatureHashing.Fnv1a(mark))];

    /// <summary>The tag code of <c>ADJ</c>.</summary>
    private static readonly byte AdjectiveTag = HeteronymContext.UposCode("ADJ");

    /// <summary>The tag code of <c>NOUN</c>.</summary>
    private static readonly byte NounTag = HeteronymContext.UposCode("NOUN");

    /// <summary>The tag code of <c>AUX</c>.</summary>
    private static readonly byte AuxiliaryTag = HeteronymContext.UposCode("AUX");

    /// <summary>The tag code of <c>PROPN</c>.</summary>
    private static readonly byte ProperNounTag = HeteronymContext.UposCode("PROPN");

    /// <summary>The tag code of <c>PRON</c>.</summary>
    private static readonly byte PronounTag = HeteronymContext.UposCode("PRON");

    /// <summary>The hashes of the possessive words that the tagger may tag <c>PRON</c> but that stand before a noun, not before a verb.</summary>
    private static readonly HashSet<uint> PossessiveWords =
        [.. new[] { "my", "your", "his", "her", "its", "our", "their" }.Select(word => FeatureHashing.Fnv1a(word))];

    /// <summary>The tag code of <c>PART</c>.</summary>
    private static readonly byte ParticleTag = HeteronymContext.UposCode("PART");

    /// <summary>The tag code of <c>SCONJ</c>.</summary>
    private static readonly byte SubordinatingConjunctionTag = HeteronymContext.UposCode("SCONJ");

    /// <summary>The tag code of <c>DET</c>.</summary>
    private static readonly byte DeterminerTag = HeteronymContext.UposCode("DET");

    /// <summary>The tag code of <c>NUM</c>.</summary>
    private static readonly byte NumeralTag = HeteronymContext.UposCode("NUM");

    /// <summary>
    ///     The hashes of the singular indefinite pronouns that take a third-person-singular verb and that a postnominal
    ///     adjective can follow (<i>everyone present</i>). A closed class of grammar words.
    /// </summary>
    private static readonly HashSet<uint> IndefinitePronouns =
    [
        .. new[]
        {
            "everyone", "everybody", "anyone", "anybody", "someone", "somebody", "nobody",
            "everything", "anything", "something", "nothing",
        }.Select(word => FeatureHashing.Fnv1a(word)),
    ];

    /// <summary>
    ///     The hashes of the verbs that take a bare infinitive after their object (<i>let everyone present their ideas</i>,
    ///     <i>made everyone sign</i>, <i>helped anyone live</i>, <i>saw someone read</i>): after one of them a base form
    ///     directly behind the pronoun is a verb. The auxiliary verbs and modals are found by their word class instead.
    /// </summary>
    private static readonly HashSet<uint> BareInfinitiveVerbs =
    [
        .. new[]
        {
            "let", "lets", "make", "makes", "made", "making", "help", "helps", "helped", "helping",
            "see", "sees", "saw", "hear", "hears", "heard", "watch", "watches", "watched", "feel", "feels", "felt",
        }.Select(word => FeatureHashing.Fnv1a(word)),
    ];

    /// <summary>The hashes of the single-word nouns of a military formation that a capitalized word modifies (<i>Mobile Infantry</i>).</summary>
    private static readonly HashSet<uint> FormationNouns =
    [
        .. new[]
        {
            "infantry", "command", "division", "brigade", "battalion", "regiment", "squadron", "platoon", "unit", "units",
        }.Select(word => FeatureHashing.Fnv1a(word)),
    ];

    /// <summary>The hash of <i>task</i>, the first word of <i>task force</i>.</summary>
    private static readonly uint TaskHash = FeatureHashing.Fnv1a("task");

    /// <summary>The hashes of <i>force</i> and <i>forces</i>, the second word of <i>task force</i>.</summary>
    private static readonly HashSet<uint> ForceWords = [FeatureHashing.Fnv1a("force"), FeatureHashing.Fnv1a("forces")];

    /// <summary>The surface hash of a semicolon, which ends a clause.</summary>
    private static readonly uint SemicolonHash = FeatureHashing.Fnv1a(";");

    /// <summary>The prior log-odds the past-time cue adds to a past-tense reading (ln 9: odds of about 9 to 1).</summary>
    internal const double PastTimeCueLogOdds = 2.2;

    /// <summary>The hashes of the words that place a clause in the past on their own (<i>yesterday</i>, <i>ago</i>).</summary>
    private static readonly HashSet<uint> PastTimeWords = [.. new[] { "yesterday", "ago", "previously" }.Select(word => FeatureHashing.Fnv1a(word))];

    /// <summary>The prior log-odds a context cue adds to its reading (ln 9: odds of about 9 to 1).</summary>
    internal const double ContextCueLogOdds = 2.2;

    /// <summary>The number of words on each side of a word that a context cue is looked for in.</summary>
    internal const int ContextCueWindow = 3;

    /// <summary>
    ///     The prior log-odds the material cue of <c>lead.metal</c> adds (ln 20: odds of about 20 to 1, the value of the other
    ///     cues that correct a reading against the grammar the model learned). The shared <see cref="ContextCueLogOdds"/>
    ///     is not enough here: the metal used as a modifier or a bare noun at the start of a sentence (<i>Lead pipes
    ///     leak</i>, <i>Lead paint is dangerous</i>) is read as the verb or adjective <c>lead.guide</c> with a confidence
    ///     of up to 0.92.
    /// </summary>
    internal const double LeadMetalCueLogOdds = 3.0;

    /// <summary>
    ///     The prior log-odds the structural cue of <c>lead.guide</c> adds (ln 20, like <see cref="LeadMetalCueLogOdds"/>: the
    ///     same word pair in the opposite direction). The shared <see cref="ContextCueLogOdds"/> is not enough: the model reads
    ///     a possessed or indefinite <i>lead</i> as the metal at 0.9 (<i>the chief's lead was followed</i> kept the metal at
    ///     ln 9 and was the guide at ln 20, as was <i>the children's lead</i>).
    /// </summary>
    internal const double LeadGuideCueLogOdds = 3.0;

    /// <summary>The id of the metal reading of <i>lead</i>.</summary>
    private const string LeadMetalReading = "lead.metal";

    /// <summary>The id of the guide, clue and leash reading of <i>lead</i>.</summary>
    private const string LeadGuideReading = "lead.guide";

    /// <summary>
    ///     The words that, within <see cref="ContextCueWindow"/> words of <i>lead</i>, mark the metal (a closed vocabulary of the
    ///     material domain, see <see cref="ContextCues"/>). They give <c>lead.metal</c> its prior and block the structural cue
    ///     of <c>lead.guide</c>, so a possessive or indefinite <i>lead</i> in a material sentence keeps the metal.
    /// </summary>
    private static readonly HashSet<uint> LeadMetalWords =
    [
        .. new[]
        {
            // Products and parts made of the metal
            "pipe", "pipes", "plumbing", "paint", "paints", "weight", "weights", "apron", "aprons", "shot", "pellet", "pellets",
            "bullet", "bullets", "ammunition", "sheeting", "foil", "plate", "plates", "crystal", "solder", "soldering",
            "shielding", "fillings", "pencil", "pencils", "sinker", "sinkers", "roofing",

            // The mined and chemical forms
            "ore", "mines", "smelter", "smelting", "acetate", "oxide", "carbonate", "sulfide", "nitrate", "chromate",
            "isotope", "isotopes",

            // Contamination and poisoning
            "poison", "poisoning", "toxic", "toxicity", "contamination", "contaminated", "exposure",

            // The other named metals
            "tin", "zinc", "copper", "mercury", "arsenic", "cadmium", "aluminum",
        }.Select(word => FeatureHashing.Fnv1a(word)),
    ];

    /// <summary>The hashes of the indefinite determiners that take a countable noun and so never the metal (<i>a</i>, <i>an</i>, <i>another</i>).</summary>
    private static readonly HashSet<uint> CountableDeterminers =
        [.. new[] { "a", "an", "another" }.Select(word => FeatureHashing.Fnv1a(word))];

    /// <summary>
    ///     The hashes of the animals whose possessed <i>lead</i> is the leash (<i>the dog's lead</i>, <i>the puppy's lead</i>). A
    ///     closed list, inherent to a lexical cue. The possessive clitic of any other noun is not a cue, because the same
    ///     structure is the guide's example or clue in <i>the guide's lead brought scouts to the cairn</i>, which a frozen
    ///     generalization row marks as a use that no cue may solve.
    /// </summary>
    private static readonly HashSet<uint> LeashAnimals =
        [.. new[] { "dog", "dogs", "puppy", "puppies" }.Select(word => FeatureHashing.Fnv1a(word))];

    /// <summary>The id of the line, series and table reading of <i>row</i>.</summary>
    private const string RowLineReading = "row.line";

    /// <summary>
    ///     The words of a table, a grid or a seating plan that, within <see cref="ContextCueWindow"/> words of <i>row</i>, mark
    ///     the line reading. A closed vocabulary, inherent to a cue prior. <i>table</i> is deliberately not in it (<i>a row
    ///     at the dinner table</i>), nor is a place that a quarrel is held in (<i>kitchen</i>, <i>stadium</i>).
    /// </summary>
    private static readonly HashSet<uint> RowTableWords =
    [
        .. new[]
        {
            "column", "columns", "seat", "seats", "seating", "aisle", "aisles", "grid", "spreadsheet", "matrix", "database",
            "header", "cell", "cells",
        }.Select(word => FeatureHashing.Fnv1a(word)),
    ];

    /// <summary>
    ///     The hashes of the words that stand directly before <i>row</i> and give its place in a series or a table (<i>each
    ///     row</i>, <i>every row</i>, <i>the first row</i>, <i>the front row</i>). <i>another</i> and <i>second</i> are not in
    ///     the list: the quarrel has them (<i>another row</i>, <i>the club's second row this season</i>).
    /// </summary>
    private static readonly HashSet<uint> RowPositionWords =
    [
        .. new[]
        {
            "each", "every", "first", "last", "top", "bottom", "front", "back", "middle", "entire", "next", "previous",
        }.Select(word => FeatureHashing.Fnv1a(word)),
    ];

    /// <summary>
    ///     The hashes of the prepositions that a quarrel takes directly after <i>row</i> (<i>a row about money</i>, <i>a row
    ///     over the fence</i>, <i>a row with the neighbors</i>, <i>a row between the unions and the bosses</i>) and that block
    ///     the cues of <c>row.line</c>.
    /// </summary>
    private static readonly HashSet<uint> RowQuarrelPrepositions =
        [.. new[] { "about", "over", "with", "between" }.Select(word => FeatureHashing.Fnv1a(word))];

    /// <summary>The hash of <i>in</i>, which opens the idiom <i>in a row</i>.</summary>
    private static readonly uint InHash = FeatureHashing.Fnv1a("in");

    /// <summary>The hash of <i>a</i>.</summary>
    private static readonly uint AHash = FeatureHashing.Fnv1a("a");

    /// <summary>The hashes of the possessive clitic <i>'s</i> and of the apostrophe of a plural possessive.</summary>
    private static readonly HashSet<uint> PossessiveClitics =
        [.. new[] { "'s", "'" }.Select(word => FeatureHashing.Fnv1a(word))];

    /// <summary>
    ///     The words that, near a word, mark one of its readings where the training data has too few examples of that use
    ///     for the model to have learned it, with the prior each cue adds and whether the cue is blocked when the tagger
    ///     tags the word <c>VERB</c> or <c>AUX</c>:
    ///     <list type="bullet">
    ///     <item>
    ///     <description>
    ///     A rip of the body or of a material (<i>a deep muscle tear</i>, <i>a tear in the fabric</i>, <i>wear and tear</i>),
    ///     whose noun use the training data has once, against the verb uses of the rip reading and the noun uses of the drop
    ///     from the eye.
    ///     </description>
    ///     </item>
    ///     <item>
    ///     <description>
    ///     The metal <i>lead</i> (<i>the lead pipe</i>, <i>lead paint</i>, <i>lead poisoning</i>): a closed vocabulary of
    ///     the material domain, in four groups: products and parts made of the metal, its mined and chemical forms,
    ///     contamination and poisoning, and the other named metals it is alloyed with. The list is deliberately closed and
    ///     small, and a general word of the domain is left out (<i>metal</i>, <i>heavy</i>, <i>soft</i>, <i>iron</i>,
    ///     <i>gold</i>, <i>sheet</i>, <i>mine</i>), because the same word stands near the guide (<i>a heavy metal lead
    ///     guitarist</i>, <i>a lead sheet</i>, <i>the lead role is mine</i>). The cue is blocked when <i>lead</i> is
    ///     tagged <c>VERB</c> or <c>AUX</c>, so the verb in <i>lead the pipe fitters</i> and <i>lead the paint crew</i>
    ///     keeps its reading.
    ///     </description>
    ///     </item>
    ///     <item>
    ///     <description>
    ///     The line, series and table <i>row</i> (<i>each row of the table has a column</i>), against the quarrel: a closed
    ///     vocabulary of tables and seating (<i>column</i>, <i>seat</i>, <i>aisle</i>, <i>grid</i>, <i>spreadsheet</i> ...),
    ///     blocked for a verb, and the structural cue of <see cref="HasRowLineCue"/>. A quarrel preposition right after
    ///     <i>row</i> (<i>about</i>, <i>over</i>, <i>with</i>, <i>between</i>) blocks both.
    ///     </description>
    ///     </item>
    ///     <item>
    ///     <description>
    ///     The guide <i>lead</i> (<i>follow my lead</i>, <i>the dog's lead</i>, <i>a promising lead</i>), against the metal: no
    ///     word list but the structure of <see cref="HasLeadGuideCue"/> (a possessive determiner, an indefinite article, or the
    ///     possessive of a dog or a puppy before <i>lead</i>, no noun after it), blocked when a word of the material
    ///     vocabulary of the metal is within the window.
    ///     </description>
    ///     </item>
    /// </list>
    /// </summary>
    private static readonly (string ReadingId, HashSet<uint> Words, double LogOdds, bool BlockedForVerbs)[] ContextCues =
    [
        ("tear.rip", [.. new[]
        {
            "muscle", "muscles", "ligament", "ligaments", "tendon", "tendons", "hamstring", "meniscus", "cartilage", "rotator",
            "cuff", "acl", "labrum", "groin", "fabric", "cloth", "canvas", "sail", "seam", "sleeve", "lining", "denim", "wear",
        }.Select(word => FeatureHashing.Fnv1a(word))], ContextCueLogOdds, false),
        (LeadMetalReading, LeadMetalWords, LeadMetalCueLogOdds, true),
        (RowLineReading, RowTableWords, ContextCueLogOdds, true),
    ];

    /// <summary>The hash of <i>last</i>, which places a clause in the past before a word of time (<i>last night</i>).</summary>
    private static readonly uint LastHash = FeatureHashing.Fnv1a("last");

    /// <summary>The hashes of the words of time after <i>last</i> (<i>last night</i>, <i>last week</i>).</summary>
    private static readonly HashSet<uint> TimeNouns =
    [
        .. new[] { "night", "evening", "morning", "week", "weekend", "month", "year", "summer", "winter", "spring", "autumn", "fall", "time" }
            .Select(word => FeatureHashing.Fnv1a(word)),
    ];


    /// <summary>The tag code of <c>ADV</c>.</summary>
    private static readonly byte AdverbTag = HeteronymContext.UposCode("ADV");

    /// <summary>The tag code of <c>CCONJ</c>.</summary>
    private static readonly byte ConjunctionTag = HeteronymContext.UposCode("CCONJ");

    /// <summary>The hashes of the degree adverbs that grade an adjective right after them (<i>very</i>, <i>so</i>, <i>too</i> ...).</summary>
    private static readonly HashSet<uint> DegreeAdverbs =
    [
        .. new[]
        {
            "very", "so", "too", "quite", "extremely", "rather", "most", "more", "less", "really", "incredibly", "exceedingly",
            "remarkably", "fairly", "somewhat", "highly", "utterly", "terribly", "awfully", "perfectly", "completely", "entirely",
            "absolutely", "particularly", "especially", "unusually", "surprisingly", "equally", "pretty",
        }.Select(word => FeatureHashing.Fnv1a(word)),
    ];

    /// <summary>The model whose weights are scored.</summary>
    private readonly HeteronymModel _model;

    /// <summary>The concept catalog the model was trained against; the extractor evaluates it for every target.</summary>
    private readonly ConceptCatalog _catalog;

    /// <summary>The model group of each inventory reading, or -1 when the model does not name the reading.</summary>
    private readonly int[] _readingGroup;

    /// <summary>The position within its model group of each inventory reading; meaningful only where the group is not -1.</summary>
    private readonly int[] _readingOrdinal;

    /// <summary>The model prior role of each inventory reading, or -1 when the model does not name the reading or the prior has none for its role.</summary>
    private readonly int[] _readingRole;

    /// <summary>The integer score the adjective cue adds to an adjective reading: <see cref="AdjectiveCueLogOdds"/> on the model's scale.</summary>
    private readonly int _adjectiveCueBonus;

    /// <summary>The integer score the auxiliary cue adds: <see cref="AuxiliaryCueLogOdds"/> on the model's scale.</summary>
    private readonly int _auxiliaryCueBonus;

    /// <summary>The integer score the postnominal adjective cue adds: <see cref="PostnominalCueLogOdds"/> on the model's scale.</summary>
    private readonly int _postnominalCueBonus;

    /// <summary>The integer score the unit-modifier cue adds: <see cref="UnitModifierCueLogOdds"/> on the model's scale.</summary>
    private readonly int _unitModifierCueBonus;

    /// <summary>The integer score the noun-form cue adds: <see cref="NounFormCueLogOdds"/> on the model's scale.</summary>
    private readonly int _nounFormCueBonus;

    /// <summary>The integer score the past-time cue adds: <see cref="PastTimeCueLogOdds"/> on the model's scale.</summary>
    private readonly int _pastTimeCueBonus;

    /// <summary>The scale of the model's integer scores times its calibration temperature, which turns the log-odds prior of a context cue into an integer score.</summary>
    private readonly double _priorScale;

    /// <summary>The integer score the fronted base-form cue adds: <see cref="FrontedBaseFormCueLogOdds"/> on the model's scale.</summary>
    private readonly int _frontedBaseFormCueBonus;

    /// <summary>The integer score the past-narrative cue adds: <see cref="PastNarrativeCueLogOdds"/> on the model's scale.</summary>
    private readonly int _pastNarrativeCueBonus;
    /// <summary>The optional observer called after each model-scored classification, for tests.</summary>
    private readonly Action<int>? _classified;

    /// <summary>The number of model-scored classifications so far.</summary>
    private int _count;

    /// <summary>
    ///     Initializes a new instance, checking that the model fits this build and the inventory.
    /// </summary>
    /// <param name="inventory">The reading inventory the candidates come from. Must not be null.</param>
    /// <param name="model">The model. Must not be null.</param>
    /// <param name="classified">
    ///     An optional observer called with the running number of classifications right after each
    ///     model-scored one; tests use it to cancel at an exact token. Production passes null.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="inventory"/> or <paramref name="model"/> is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     The model's feature-set version is not the one this build extracts, the model was trained for a newer
    ///     inventory revision than <paramref name="inventory"/> has, or the model was trained with another concept
    ///     catalog than the one this build embeds (a different version or a different hash of the tables).
    /// </exception>
    internal HeteronymClassifier(ReadingInventory inventory, HeteronymModel model, Action<int>? classified = null)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(model);

        // A model binds its weights to reading ids, so an older model works with a newer inventory (a reading it does
        // not name scores zero), but a model of a newer inventory may name readings this build does not know.
        if (model.FeatureSetVersion != HeteronymFeatureExtractor.FeatureSetVersion)
        {
            throw new InvalidDataException("The heteronym model was trained with a different feature set than this build extracts.");
        }

        if (model.InventoryVersion > inventory.Version)
        {
            throw new InvalidDataException("The heteronym model was trained for a newer reading inventory than this build has.");
        }

        // The concept features are only meaningful against the catalog the weights were trained with.
        var catalog = ConceptCatalog.Embedded;
        if (model.ConceptsVersion != ConceptCatalog.Version || !model.ConceptsSha256.SequenceEqual(catalog.Sha256))
        {
            throw new InvalidDataException("The heteronym model was trained with a different concept catalog than this build embeds.");
        }

        Inventory = inventory;
        _model = model;
        _catalog = catalog;
        _classified = classified;

        // Bind the model's readings and roles to the inventory's reading indexes once, so classification does no string work.
        _readingGroup = new int[inventory.ReadingCount];
        _readingOrdinal = new int[inventory.ReadingCount];
        _readingRole = new int[inventory.ReadingCount];
        for (var reading = 0; reading < _readingGroup.Length; reading++)
        {
            _readingGroup[reading] = model.TryFindReading(inventory.ReadingIdAt(reading), out var group, out var ordinal) ? group : -1;
            _readingOrdinal[reading] = ordinal;

            // A reading the model does not name gets no prior either: the prior is the offset of the model's own fit of a group, which
            // a reading outside every group never took part in, so such a reading scores zero and cannot beat the readings the model names.
            _readingRole[reading] = _readingGroup[reading] >= 0 ? model.FindRole(inventory.RoleOf(reading)) : -1;
        }

        _adjectiveCueBonus = (int)Math.Round((double)model.Scale * model.Temperature * AdjectiveCueLogOdds, MidpointRounding.AwayFromZero);
        _auxiliaryCueBonus = (int)Math.Round((double)model.Scale * model.Temperature * AuxiliaryCueLogOdds, MidpointRounding.AwayFromZero);
        _postnominalCueBonus = (int)Math.Round((double)model.Scale * model.Temperature * PostnominalCueLogOdds, MidpointRounding.AwayFromZero);
        _unitModifierCueBonus = (int)Math.Round((double)model.Scale * model.Temperature * UnitModifierCueLogOdds, MidpointRounding.AwayFromZero);
        _nounFormCueBonus = (int)Math.Round((double)model.Scale * model.Temperature * NounFormCueLogOdds, MidpointRounding.AwayFromZero);
        _pastTimeCueBonus = (int)Math.Round((double)model.Scale * model.Temperature * PastTimeCueLogOdds, MidpointRounding.AwayFromZero);
        _priorScale = (double)model.Scale * model.Temperature;
        _frontedBaseFormCueBonus = (int)Math.Round((double)model.Scale * model.Temperature * FrontedBaseFormCueLogOdds, MidpointRounding.AwayFromZero);
        _pastNarrativeCueBonus = (int)Math.Round((double)model.Scale * model.Temperature * PastNarrativeCueLogOdds, MidpointRounding.AwayFromZero);
    }

    /// <summary>Gets the inventory whose candidates this classifier chooses among.</summary>
    internal ReadingInventory Inventory { get; }

    /// <summary>
    ///     Classifies one occurrence of an inventory form.
    /// </summary>
    /// <param name="sentence">The tokens of the occurrence's sentence in text order, punctuation included.</param>
    /// <param name="target">The index of the word within <paramref name="sentence"/>.</param>
    /// <param name="formIndex">The inventory form of the word, from <see cref="ReadingInventory.TryFindForm"/>.</param>
    /// <returns>The chosen reading and its confidence.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is negative or not below the length of <paramref name="sentence"/>, whatever the form's candidate count.</exception>
    /// <remarks>Thread-safe and allocation-free.</remarks>
    internal HeteronymPrediction Classify(ReadOnlySpan<ContextToken> sentence, int target, int formIndex)
    {
        // Validate the target before anything else, for every form: the single-candidate fast path below would
        // otherwise hide a caller defect that only an ambiguous form reveals. The unsigned comparison rejects a
        // negative index and an index at or beyond the length in one overflow-safe test.
        if ((uint)target >= (uint)sentence.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(target), "The target is not a token of the sentence.");
        }

        var candidates = Inventory.GetCandidates(formIndex);
        if (candidates.Length == 1)
        {
            return new HeteronymPrediction(candidates[0], 1.0);
        }

        // Extract the features once, and score every candidate from the model: the per-word weights of its group plus the shared prior of its role.
        Span<uint> features = stackalloc uint[HeteronymFeatureExtractor.MaxFeatures];
        HeteronymFeatureExtractor.Extract(sentence, target, _catalog, features, out var legacyCount, out var featureCount);
        Span<int> modelScores = stackalloc int[candidates.Length];
        ScoreModel(candidates, features[..featureCount], legacyCount, modelScores);

        // Add the curated cues to the model scores, then choose with integers: a strictly greater score wins,
        // so a tie keeps the earlier candidate.
        Span<int> scores = stackalloc int[candidates.Length];
        ApplyCues(sentence, target, formIndex, candidates, modelScores, scores, default(NoContributionSink));
        var best = 0;
        for (var c = 1; c < candidates.Length; c++)
        {
            if (scores[c] > scores[best])
            {
                best = c;
            }
        }

        // Calibrated confidence: the softmax probability of the top candidate at the model's temperature.
        var divisor = (double)_model.Scale * _model.Temperature;
        var sum = 0.0;
        for (var c = 0; c < scores.Length; c++)
        {
            sum += Math.Exp((scores[c] - scores[best]) / divisor);
        }

        var confidence = Math.Clamp(1.0 / sum, 0.0, 1.0);
        var prediction = new HeteronymPrediction(candidates[best], confidence);
        if (_classified is not null)
        {
            _classified(Interlocked.Increment(ref _count));
        }

        return prediction;
    }

    /// <summary>
    ///     Explains one classification: for every candidate, its integer score as an exact sum of named terms.
    /// </summary>
    /// <param name="sentence">The tokens of the occurrence's sentence in text order, punctuation included.</param>
    /// <param name="target">The index of the word within <paramref name="sentence"/>.</param>
    /// <param name="formIndex">The inventory form of the word, from <see cref="ReadingInventory.TryFindForm"/>.</param>
    /// <param name="text">
    ///     The analyzed text that the tokens' <see cref="ContextToken.Start"/> and <see cref="ContextToken.Length"/> index, or
    ///     <see langword="null"/>. With it the names show the words (<c>word[-1]=the</c>, <c>bag: password</c>); without it they show
    ///     the template and the offset only (<c>word[-1]</c>). A text that does not belong to the tokens is ignored for the words
    ///     it does not reproduce.
    /// </param>
    /// <returns>
    ///     The chosen reading, the runner-up, the confidence and every candidate's terms: the per-word weight of each named
    ///     concept, part-of-speech, structure and lexical feature and of the bias, the shared prior of each concept for the
    ///     candidate's role, and each curated cue that fired. The terms of a candidate add up exactly to its integer score,
    ///     and the choice and the confidence are the ones <see cref="Classify"/> returns for the same input.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is negative or not below the length of <paramref name="sentence"/>.</exception>
    /// <exception cref="InvalidOperationException">The terms do not add up to a candidate's score, which is a defect of this class and not a data condition.</exception>
    /// <remarks>
    ///     <para>
    ///     Explanations are for diagnosis (<c>speech-cli analyze --explain</c>), not for the speech path: this method allocates
    ///     its result and runs the same scoring code as <see cref="Classify"/> with a sink that records every term, so
    ///     <see cref="Classify"/> itself stays allocation-free. It does not count as a classification for the observer given to
    ///     the constructor. Thread-safe.
    ///     </para>
    ///     <para>
    ///     A term the model or a cue gives a candidate as 0 is not listed. A feature that occurs more than once for the target (a
    ///     word twice in the bag of content words) is one term with the weights added, named with its count (<c>bag: tape (x2)</c>).
    ///     </para>
    /// </remarks>
    internal HeteronymExplanation Explain(ReadOnlySpan<ContextToken> sentence, int target, int formIndex, string? text = null)
    {
        // The same target validation as Classify, for every form
        if ((uint)target >= (uint)sentence.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(target), "The target is not a token of the sentence.");
        }

        var candidates = Inventory.GetCandidates(formIndex).ToArray();
        var scale = (double)_model.Scale * _model.Temperature;
        if (candidates.Length == 1)
        {
            var only = candidates[0];
            var id = Inventory.ReadingIdAt(only);
            return new HeteronymExplanation(only, id, 1.0, -1, 0, scale, [new CandidateExplanation(only, id, 0, 1.0, [])]);
        }

        // Extract the features with their identities, and score through the recording sink
        var features = new uint[HeteronymFeatureExtractor.MaxFeatures];
        var identities = new List<(uint Template, uint First, uint Second)>(HeteronymFeatureExtractor.MaxFeatures);
        HeteronymFeatureExtractor.Extract(sentence, target, _catalog, features, new IdentityObserver(identities), out var legacyCount, out var featureCount);
        var weights = new List<(int Feature, int Candidate, bool Shared, int Weight)>();
        var cues = new List<(int Candidate, HeteronymCue Cue, int Score)>();
        var sink = new RecordingSink(weights, cues);
        var modelScores = new int[candidates.Length];
        ScoreModel(candidates, features.AsSpan(0, featureCount), legacyCount, modelScores, sink);
        var scores = new int[candidates.Length];
        ApplyCues(sentence, target, formIndex, candidates, modelScores, scores, sink);

        // The decision, exactly as Classify makes it: the first strictly greatest score; the runner-up is the next best
        var best = 0;
        for (var c = 1; c < candidates.Length; c++)
        {
            if (scores[c] > scores[best])
            {
                best = c;
            }
        }

        var runnerUp = -1;
        for (var c = 0; c < candidates.Length; c++)
        {
            if (c != best && (runnerUp < 0 || scores[c] > scores[runnerUp]))
            {
                runnerUp = c;
            }
        }

        // Group the recorded terms per candidate by kind and name, naming each feature once
        var names = new string?[featureCount];
        var grouped = new Dictionary<(ContributionKind Kind, string Name), (int Score, int Count)>[candidates.Length];
        for (var c = 0; c < grouped.Length; c++)
        {
            grouped[c] = [];
        }

        foreach (var (feature, candidate, shared, weight) in weights)
        {
            var (template, first, second) = identities[feature];
            string name;
            ContributionKind kind;
            if (shared)
            {
                kind = ContributionKind.SharedConcept;
                name = $"{_catalog.Concepts[(int)first].Name} (shared prior, role {Inventory.RoleOf(candidates[candidate])})";
            }
            else
            {
                kind = HeteronymFeatureExtractor.KindOf(template) switch
                {
                    FeatureKind.Bias => ContributionKind.Bias,
                    FeatureKind.Lexical => ContributionKind.Lexical,
                    FeatureKind.Structure => ContributionKind.Structure,
                    FeatureKind.Pos => ContributionKind.Pos,
                    _ => ContributionKind.Concept,
                };
                name = names[feature] ??= FeatureDescriber.Describe(template, first, second, sentence, target, text, _catalog);
            }

            Accumulate(grouped[candidate], kind, name, weight);
        }

        foreach (var (candidate, cue, score) in cues)
        {
            Accumulate(grouped[candidate], ContributionKind.Cue, CueName(cue, Inventory.ReadingIdAt(candidates[candidate])), score);
        }

        // The calibrated probabilities, computed like the confidence of Classify
        var sum = 0.0;
        for (var c = 0; c < scores.Length; c++)
        {
            sum += Math.Exp((scores[c] - scores[best]) / scale);
        }

        var explained = new CandidateExplanation[candidates.Length];
        for (var c = 0; c < explained.Length; c++)
        {
            var terms = grouped[c]
                .Where(pair => pair.Value.Score != 0)
                .Select(pair => new FeatureContribution(
                    pair.Key.Kind,
                    pair.Value.Count > 1 ? $"{pair.Key.Name} (x{pair.Value.Count})" : pair.Key.Name,
                    candidates[c],
                    pair.Value.Score,
                    pair.Value.Score / scale))
                .OrderByDescending(term => Math.Abs((long)term.Score))
                .ThenBy(term => term.Kind)
                .ThenBy(term => term.Name, StringComparer.Ordinal)
                .ToArray();

            // The breakdown is the score or this class is defective: never hand out an explanation that does not add up
            if (terms.Sum(term => (long)term.Score) != scores[c])
            {
                throw new InvalidOperationException("The explanation terms do not add up to the candidate score.");
            }

            var probability = Math.Clamp(Math.Exp((scores[c] - scores[best]) / scale) / sum, 0.0, 1.0);
            explained[c] = new CandidateExplanation(candidates[c], Inventory.ReadingIdAt(candidates[c]), scores[c], probability, terms);
        }

        return new HeteronymExplanation(
            candidates[best],
            Inventory.ReadingIdAt(candidates[best]),
            Math.Clamp(1.0 / sum, 0.0, 1.0),
            candidates[runnerUp],
            scores[best] - scores[runnerUp],
            scale,
            explained);
    }

    /// <summary>
    ///     Adds the curated cues to the model scores of the candidates.
    /// </summary>
    /// <typeparam name="TSink">The sink that observes each cue; <see cref="NoContributionSink"/> on the classification path.</typeparam>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <param name="formIndex">The inventory form of the word.</param>
    /// <param name="candidates">The candidate reading indexes.</param>
    /// <param name="modelScores">The integer model score of each candidate.</param>
    /// <param name="scores">Receives the model score plus the cues of each candidate; as long as <paramref name="candidates"/>.</param>
    /// <param name="sink">The sink, told of every cue that adds a non-zero score.</param>
    /// <remarks>Each cue is a fixed prior on the model's scale: the adjective cue adds its bonus to the adjective readings and so on, as documented on the class.</remarks>
    private void ApplyCues<TSink>(
        ReadOnlySpan<ContextToken> sentence,
        int target,
        int formIndex,
        ReadOnlySpan<int> candidates,
        ReadOnlySpan<int> modelScores,
        Span<int> scores,
        TSink sink)
        where TSink : IContributionSink
    {
        var cue = HasAdjectiveCue(sentence, target);
        var noun = OnlyNounOfTheForm(sentence[target].Upos, formIndex, candidates);
        var past = HasPastTimeCue(sentence, target);
        var auxiliary = HasAuxiliaryCue(sentence, target);
        var postnominal = HasPostnominalCue(sentence, target);
        var unitModifier = HasUnitModifierCue(sentence, target) && AnyProperNoun(candidates);
        var frontedBase = HasFrontedBaseFormCue(sentence, target) && AnyPastTense(candidates);
        var narrative = HasPastNarrativeCue(sentence, target);
        for (var c = 0; c < candidates.Length; c++)
        {
            var score = modelScores[c];
            if (cue && Inventory.IsAdjective(candidates[c]))
            {
                score += _adjectiveCueBonus;
                sink.Cue(c, HeteronymCue.Adjective, _adjectiveCueBonus);
            }

            if (c == noun)
            {
                score += _nounFormCueBonus;
                sink.Cue(c, HeteronymCue.NounForm, _nounFormCueBonus);
            }

            if (past && Inventory.IsPastTense(candidates[c]))
            {
                score += _pastTimeCueBonus;
                sink.Cue(c, HeteronymCue.PastTime, _pastTimeCueBonus);
            }

            if (auxiliary && Inventory.IsAuxiliary(candidates[c]))
            {
                score += _auxiliaryCueBonus;
                sink.Cue(c, HeteronymCue.Auxiliary, _auxiliaryCueBonus);
            }

            if (postnominal && Inventory.IsAdjective(candidates[c]) && Inventory.IsBaseForm(formIndex, candidates[c]))
            {
                score += _postnominalCueBonus;
                sink.Cue(c, HeteronymCue.Postnominal, _postnominalCueBonus);
            }

            if (unitModifier && Inventory.IsAdjective(candidates[c]))
            {
                score += _unitModifierCueBonus;
                sink.Cue(c, HeteronymCue.UnitModifier, _unitModifierCueBonus);
            }

            var contextPrior = ContextCuePrior(sentence, target, Inventory.ReadingIdAt(candidates[c]));
            if (contextPrior > 0)
            {
                var bonus = (int)Math.Round(_priorScale * contextPrior, MidpointRounding.AwayFromZero);
                score += bonus;
                sink.Cue(c, HeteronymCue.Context, bonus);
            }

            if (frontedBase && !Inventory.IsPastTense(candidates[c]))
            {
                score += _frontedBaseFormCueBonus;
                sink.Cue(c, HeteronymCue.FrontedBaseForm, _frontedBaseFormCueBonus);
            }

            if (narrative && Inventory.IsPastTense(candidates[c]) && Inventory.IsBaseForm(formIndex, candidates[c]))
            {
                score += _pastNarrativeCueBonus;
                sink.Cue(c, HeteronymCue.PastNarrative, _pastNarrativeCueBonus);
            }

            scores[c] = score;
        }
    }

    /// <summary>
    ///     Adds a term to the per-candidate table of terms, merging the weights of a feature that occurs more than once.
    /// </summary>
    /// <param name="terms">The candidate's table.</param>
    /// <param name="kind">The kind of the term.</param>
    /// <param name="name">The name of the term.</param>
    /// <param name="score">The integer score of this occurrence.</param>
    private static void Accumulate(Dictionary<(ContributionKind Kind, string Name), (int Score, int Count)> terms, ContributionKind kind, string name, int score)
    {
        terms.TryGetValue((kind, name), out var seen);
        terms[(kind, name)] = (seen.Score + score, seen.Count + 1);
    }

    /// <summary>
    ///     Names a curated cue for an explanation.
    /// </summary>
    /// <param name="cue">The cue.</param>
    /// <param name="readingId">The candidate reading the cue acted on; part of the name of a context cue, which is specific to a reading.</param>
    /// <returns>The name, beginning with <c>cue: </c>.</returns>
    private static string CueName(HeteronymCue cue, string readingId) => cue switch
    {
        HeteronymCue.Adjective => "cue: adjective",
        HeteronymCue.NounForm => "cue: noun form",
        HeteronymCue.PastTime => "cue: past time",
        HeteronymCue.Auxiliary => "cue: auxiliary",
        HeteronymCue.Postnominal => "cue: postnominal adjective",
        HeteronymCue.UnitModifier => "cue: unit modifier",
        HeteronymCue.Context => $"cue: context ({readingId})",
        HeteronymCue.FrontedBaseForm => "cue: fronted base form",
        _ => "cue: past narrative",
    };

    /// <summary>
    ///     The extractor observer that keeps the identity of every feature, in the order the keys are written.
    /// </summary>
    /// <param name="Seen">The list that receives the identities; the observer reaches its state through it.</param>
    private readonly record struct IdentityObserver(List<(uint Template, uint First, uint Second)> Seen) : IFeatureObserver
    {
        /// <inheritdoc/>
        public void Observe(uint key, uint template, uint first, uint second) => Seen.Add((template, first, second));
    }

    /// <summary>
    ///     The sink that records every term for <see cref="Explain"/>.
    /// </summary>
    /// <param name="Weights">Receives the model weights.</param>
    /// <param name="Cues">Receives the cues.</param>
    private readonly record struct RecordingSink(
        List<(int Feature, int Candidate, bool Shared, int Weight)> Weights,
        List<(int Candidate, HeteronymCue Cue, int Score)> Cues) : IContributionSink
    {
        /// <inheritdoc/>
        public void ModelWeight(int featureIndex, int candidate, bool shared, int weight) => Weights.Add((featureIndex, candidate, shared, weight));

        /// <inheritdoc/>
        public void Cue(int candidate, HeteronymCue cue, int score) => Cues.Add((candidate, cue, score));
    }

    /// <summary>
    ///     Tells whether the grammar around a word marks it as an adjective.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <returns>
    ///     <see langword="true"/> when the tagger tags the word <c>ADJ</c> and either a degree adverb tagged <c>ADV</c>
    ///     stands right before it, or a coordinating conjunction joins it to a word tagged <c>ADJ</c> (directly, or after
    ///     one degree adverb on the right: <i>minute and very clear</i>).
    /// </returns>
    /// <remarks>Both signals must agree, the tag and the construction, so a degree word in another role (<i>the very
    /// minute he came</i>, where <i>very</i> is an adjective and <i>minute</i> a noun) does not trigger the cue.</remarks>
    internal static bool HasAdjectiveCue(ReadOnlySpan<ContextToken> sentence, int target)
    {
        if (sentence[target].Upos != AdjectiveTag)
        {
            return false;
        }

        // A degree adverb right before the word
        if (IsTagged(sentence, target - 1, AdverbTag) && DegreeAdverbs.Contains(sentence[target - 1].LowerHash))
        {
            return true;
        }

        // Coordinated with an adjective on the left (grey and minute) or on the right (minute and clear, minute and very clear)
        if (IsTagged(sentence, target - 1, ConjunctionTag) && IsTagged(sentence, target - 2, AdjectiveTag))
        {
            return true;
        }

        if (!IsTagged(sentence, target + 1, ConjunctionTag))
        {
            return false;
        }

        var next = target + 2;
        if (IsTagged(sentence, next, AdverbTag) && DegreeAdverbs.Contains(sentence[next].LowerHash))
        {
            next++;
        }

        return IsTagged(sentence, next, AdjectiveTag);
    }

    /// <summary>
    ///     Finds the one candidate that can be a noun of this form, when the word is tagged as a noun and the form itself
    ///     rules out a reading that is a noun for its lemma.
    /// </summary>
    /// <param name="tag">The tag code of the word.</param>
    /// <param name="formIndex">The form of the word.</param>
    /// <param name="candidates">The candidate readings.</param>
    /// <returns>
    ///     The index in <paramref name="candidates"/> of the only reading that can be a noun of the form (see
    ///     <see cref="ReadingInventory.CanBeNoun"/>) when the word is tagged <c>NOUN</c> and another candidate's reading is a
    ///     noun only in other forms of its lemma (<c>wound</c>: <c>wind.coil</c> is a noun as <i>a wind</i>, a bend, but
    ///     <i>wound</i> is its past tense); -1 otherwise.
    /// </returns>
    private int OnlyNounOfTheForm(byte tag, int formIndex, ReadOnlySpan<int> candidates)
    {
        if (tag != NounTag)
        {
            return -1;
        }

        var found = -1;
        var ruledOut = false;
        for (var c = 0; c < candidates.Length; c++)
        {
            if (!Inventory.CanBeNoun(formIndex, candidates[c]))
            {
                ruledOut |= Inventory.IsNounOfItsLemma(candidates[c]);
                continue;
            }

            if (found >= 0)
            {
                return -1;
            }

            found = c;
        }

        return ruledOut ? found : -1;
    }

    /// <summary>
    ///     Tells whether a word that the tagger reads as an auxiliary follows a subject.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <returns>
    ///     <see langword="true"/> when the tagger tags the word <c>AUX</c> and the token right before it is tagged
    ///     <c>PROPN</c>, <c>NOUN</c> or <c>PRON</c> and is not a possessive word (<i>her</i>, <i>their</i>).
    /// </returns>
    /// <remarks>
    ///     A determiner, numeral, adjective, preposition or any other tag before the word does not fire the cue, so a noun
    ///     use (<i>the does</i>, <i>two does</i>, <i>of does</i>) keeps the model's reading. Both signals must agree, the
    ///     tag and the subject before it, so the cue does not depend on the word.
    /// </remarks>
    internal static bool HasAuxiliaryCue(ReadOnlySpan<ContextToken> sentence, int target)
    {
        if (sentence[target].Upos != AuxiliaryTag || target == 0)
        {
            return false;
        }

        var previous = sentence[target - 1];
        return (previous.Upos == ProperNounTag || previous.Upos == NounTag || previous.Upos == PronounTag)
            && !PossessiveWords.Contains(previous.LowerHash);
    }

    /// <summary>
    ///     Tells whether a word right after a singular indefinite pronoun is a postnominal adjective: the base form of a word
    ///     cannot be a present-tense verb there.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <returns>
    ///     <see langword="true"/> when the token right before the word is a singular indefinite pronoun (<i>everyone</i>,
    ///     <i>anyone</i>, <i>nobody</i>, <i>something</i> ...), the word before that pronoun is not an auxiliary, a modal or a
    ///     verb that takes a bare infinitive after its object, and the token after the word does not start an object or a
    ///     complement (a determiner, a numeral, a noun, a proper noun, an adjective or a pronoun).
    /// </returns>
    /// <remarks>
    ///     The structure only; whether a candidate gets the prior also depends on the candidate being an adjective reading
    ///     and the form being its lemma (<see cref="ReadingInventory.IsBaseForm"/>), which the caller tests per candidate.
    ///     The cue does not look at the word's own tag, which the tagger gets wrong exactly here. A comma between the
    ///     pronoun and the word (<i>Everyone, present the findings</i>) is a token of its own, so it does not fire.
    /// </remarks>
    internal static bool HasPostnominalCue(ReadOnlySpan<ContextToken> sentence, int target)
    {
        if (target < 1 || !IndefinitePronouns.Contains(sentence[target - 1].LowerHash))
        {
            return false;
        }

        // An inverted question or a causative (does anyone live here, let everyone present): the base form is a verb
        if (target >= 2)
        {
            var before = sentence[target - 2];
            if (before.Upos == AuxiliaryTag || before.Class is HeteronymContext.ClassAux or HeteronymContext.ClassModal
                || BareInfinitiveVerbs.Contains(before.LowerHash))
            {
                return false;
            }
        }

        // An object or a complement right after the word (let everyone present their ideas): the base form is a verb
        if (target + 1 < sentence.Length)
        {
            var next = sentence[target + 1];
            if (next.Upos == DeterminerTag || next.Upos == NumeralTag || next.Upos == NounTag || next.Upos == ProperNounTag
                || next.Upos == AdjectiveTag || next.Upos == PronounTag
                || next.Class is HeteronymContext.ClassDet or HeteronymContext.ClassPron or HeteronymContext.ClassNum)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Tells whether any candidate reading is a proper-name use of its lemma (a city, a month, a team).
    /// </summary>
    /// <param name="candidates">The candidate readings of the form.</param>
    /// <returns><see langword="true"/> when the part-of-speech hint of a candidate includes <c>PROPN</c>.</returns>
    private bool AnyProperNoun(ReadOnlySpan<int> candidates)
    {
        foreach (var candidate in candidates)
        {
            if (Inventory.IsProperNoun(candidate))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a capitalized word modifies a capitalized noun for a military formation right after it.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <returns>
    ///     <see langword="true"/> when the word has an initial capital and the next token is a capitalized formation noun
    ///     (<i>infantry</i>, <i>command</i>, <i>division</i>, <i>brigade</i>, <i>battalion</i>, <i>regiment</i>,
    ///     <i>squadron</i>, <i>platoon</i>, <i>unit</i>), or the next two tokens are a capitalized <i>task force</i>. Whether a
    ///     candidate gets the prior also depends on the form having a proper-name reading and the candidate being an
    ///     adjective reading, which the caller tests.
    /// </returns>
    /// <remarks>
    ///     Directional: only the words after the target count, so a formation noun before a name (<i>The Infantry left for
    ///     Mobile</i>) does nothing. The tag of the word is not consulted: the tagger tags the capitalized run as proper
    ///     nouns, and this is exactly the case. The cue is narrow by design (see the class remarks).
    /// </remarks>
    internal static bool HasUnitModifierCue(ReadOnlySpan<ContextToken> sentence, int target)
    {
        if (sentence[target].Shape != HeteronymContext.ShapeInitialCapital
            || target + 1 >= sentence.Length
            || sentence[target + 1].Shape != HeteronymContext.ShapeInitialCapital)
        {
            return false;
        }

        var next = sentence[target + 1].LowerHash;
        return FormationNouns.Contains(next)
            || (next == TaskHash && target + 2 < sentence.Length
                && sentence[target + 2].Shape == HeteronymContext.ShapeInitialCapital
                && ForceWords.Contains(sentence[target + 2].LowerHash));
    }

    /// <summary>
    ///     Tells whether a cue word of a reading stands near the word.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <param name="readingId">The candidate reading.</param>
    /// <returns>
    ///     <see langword="true"/> when the reading has cue words, one is within <see cref="ContextCueWindow"/> words of the
    ///     target, and the cue is not blocked by the tag of the target (see <see cref="ContextCuePrior"/>).
    /// </returns>
    internal static bool HasContextCue(ReadOnlySpan<ContextToken> sentence, int target, string readingId) =>
        ContextCuePrior(sentence, target, readingId) > 0;

    /// <summary>
    ///     Gets the prior a context cue adds to a reading.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <param name="readingId">The candidate reading.</param>
    /// <returns>
    ///     The log-odds of the cue (<see cref="ContextCueLogOdds"/>, or <see cref="LeadMetalCueLogOdds"/> for the metal
    ///     <i>lead</i>) when the reading has cue words and one is
    ///     within <see cref="ContextCueWindow"/> words of the target and, for a cue that is blocked for verbs, the tagger does
    ///     not tag the target <c>VERB</c> or <c>AUX</c>; for the line <i>row</i> also when the structure of the clause gives
    ///     the cue (see <see cref="HasRowLineCue"/>), and both add up; otherwise 0.
    /// </returns>
    internal static double ContextCuePrior(ReadOnlySpan<ContextToken> sentence, int target, string readingId)
    {
        if (string.Equals(readingId, RowLineReading, StringComparison.Ordinal))
        {
            // The quarrel takes about, over, with or between: no cue of the line reading acts there
            if (target + 1 < sentence.Length && RowQuarrelPrepositions.Contains(sentence[target + 1].LowerHash))
            {
                return 0;
            }

            // Two kinds of evidence, a word of a table near and the structure of the clause, add up when both are there
            var prior = WordCuePrior(sentence, target, readingId);
            return HasRowLineCue(sentence, target) ? prior + ContextCueLogOdds : prior;
        }

        if (string.Equals(readingId, LeadGuideReading, StringComparison.Ordinal))
        {
            // A word of the material domain near lead keeps the metal: the structure of the guide gives no cue there
            return !HasCueWordNear(sentence, target, LeadMetalWords) && HasLeadGuideCue(sentence, target) ? LeadGuideCueLogOdds : 0;
        }

        return WordCuePrior(sentence, target, readingId);
    }

    /// <summary>
    ///     Tells whether the structure of the clause marks <i>lead</i> as a countable or possessed noun that is not a modifier:
    ///     the guide, the example or the clue, or the leash (<i>follow my lead</i>, <i>the dog's lead</i>, <i>a promising
    ///     lead</i>), and not the metal. Two general facts of the grammar: the metal is a mass noun, which takes no
    ///     indefinite article (<i>a</i>, <i>an</i> and <i>another</i> before <i>lead</i>, or before one adjective and
    ///     <i>lead</i>), and a possessive before the noun (<i>my</i>, <i>her</i>, <i>the dog's</i>) names the owner of one
    ///     lead, which is the example or the leash and not the substance. A noun, a proper noun or an adjective right after
    ///     <i>lead</i> makes it a modifier (<i>a lead pipe</i>, <i>my lead pencil</i>, <i>her lead role</i>), where the model
    ///     and the other cues decide, so the structure gives no cue there. The caller blocks the cue where a word of the
    ///     material domain stands near (<i>the soil's lead poisoning</i>).
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of <i>lead</i>.</param>
    /// <returns><see langword="true"/> when the structure gives the guide reading.</returns>
    internal static bool HasLeadGuideCue(ReadOnlySpan<ContextToken> sentence, int target)
    {
        var before = target - 1;
        if (before < 0)
        {
            return false;
        }

        if (target + 1 < sentence.Length)
        {
            var next = sentence[target + 1].Upos;
            if (next == NounTag || next == ProperNounTag || next == AdjectiveTag)
            {
                return false;
            }
        }

        var previous = sentence[before];
        var possessed = PossessiveWords.Contains(previous.LowerHash)
            || (IsPossessiveMarker(previous) && before >= 1 && LeashAnimals.Contains(sentence[before - 1].LowerHash));
        if (possessed || CountableDeterminers.Contains(previous.LowerHash))
        {
            return true;
        }

        // An indefinite article, an adjective, and a degree adverb between them at most (a promising lead, a very good lead)
        if (before < 1 || sentence[before].Upos != AdjectiveTag)
        {
            return false;
        }

        var determiner = sentence[before - 1].Upos == AdverbTag ? before - 2 : before - 1;
        return determiner >= 0 && CountableDeterminers.Contains(sentence[determiner].LowerHash);
    }

    /// <summary>
    ///     Tells whether one of the words is within <see cref="ContextCueWindow"/> words of the target.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <param name="words">The hashes of the words.</param>
    /// <returns><see langword="true"/> when a word other than the target is in the window.</returns>
    private static bool HasCueWordNear(ReadOnlySpan<ContextToken> sentence, int target, HashSet<uint> words)
    {
        for (var i = Math.Max(0, target - ContextCueWindow); i <= Math.Min(sentence.Length - 1, target + ContextCueWindow); i++)
        {
            if (i != target && words.Contains(sentence[i].LowerHash))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether the structure of the clause marks <i>row</i> as a line, a series or a place in a table and not as a
    ///     quarrel. Two general facts of the grammar, none of them vocabulary of one sentence:
    ///     <list type="bullet">
    ///     <item>
    ///     <description>
    ///     A word of position directly before <i>row</i> (<see cref="RowPositionWords"/>: <i>each row</i>, <i>every row</i>, <i>the
    ///     first row</i>, <i>the front row</i>), unless a possessive stands before that word: <i>their first row as a couple</i>
    ///     is a quarrel, <i>the first row of seats</i> is not.
    ///     </description>
    ///     </item>
    ///     <item>
    ///     <description>The idiom <i>in a row</i> (<i>three wins in a row</i>, <i>five days in a row</i>).</description>
    ///     </item>
    ///     </list>
    ///     The caller blocks the cue where a preposition of the quarrel follows (<i>in a row with his own party</i>). A
    ///     structural cue for <i>row of</i> (<i>a row of candles</i>) was tried and dropped: it solves a frozen generalization
    ///     row that is marked as one no cue may solve (<i>a regimented row of flasks</i>), and the model reads that use alone.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of <i>row</i>.</param>
    /// <returns><see langword="true"/> when the structure gives the line reading.</returns>
    internal static bool HasRowLineCue(ReadOnlySpan<ContextToken> sentence, int target)
    {
        var before = target - 1;
        if (before < 0)
        {
            return false;
        }

        if (RowPositionWords.Contains(sentence[before].LowerHash))
        {
            return before == 0 || !IsPossessiveMarker(sentence[before - 1]);
        }

        return before >= 1 && sentence[before].LowerHash == AHash && sentence[before - 1].LowerHash == InHash;
    }

    /// <summary>
    ///     Tells whether a token marks possession of the noun after it: a possessive determiner (<i>my</i>, <i>her</i>) or the
    ///     clitic <i>'s</i> or the apostrophe of a plural possessive when the tagger tags it a particle.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> for a possessive determiner or a possessive clitic.</returns>
    private static bool IsPossessiveMarker(ContextToken token) =>
        PossessiveWords.Contains(token.LowerHash) || (token.Upos == ParticleTag && PossessiveClitics.Contains(token.LowerHash));

    /// <summary>
    ///     Gets the prior that the cue words of the table <see cref="ContextCues"/> add to a reading.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <param name="readingId">The candidate reading.</param>
    /// <returns>The log-odds of the cue of the reading, or 0 when no cue word is near or the tag of the target blocks it.</returns>
    private static double WordCuePrior(ReadOnlySpan<ContextToken> sentence, int target, string readingId)
    {
        foreach (var (cueReading, words, logOdds, blockedForVerbs) in ContextCues)
        {
            if (!string.Equals(cueReading, readingId, StringComparison.Ordinal))
            {
                continue;
            }

            if (blockedForVerbs && (sentence[target].Upos == VerbTag || sentence[target].Upos == AuxiliaryTag))
            {
                return 0;
            }

            for (var i = Math.Max(0, target - ContextCueWindow); i <= Math.Min(sentence.Length - 1, target + ContextCueWindow); i++)
            {
                if (i != target && words.Contains(sentence[i].LowerHash))
                {
                    return logOdds;
                }
            }
        }

        return 0;
    }

    /// <summary>
    ///     Tells whether the sentence places a word that may be a past tense in the past.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <returns>
    ///     <see langword="true"/> when the word's clause has <i>yesterday</i>, <i>ago</i>, <i>previously</i> or <i>last</i>
    ///     before a word of time (<i>last night</i>, <i>last week</i>), before or after the word, and the word does not
    ///     follow an auxiliary or a particle (<i>did not read</i>, <i>wanted to read</i>, <i>will read</i>, which take the
    ///     base form whatever the time).
    /// </returns>
    /// <remarks>
    ///     The clause ends at a coordinating or subordinating conjunction or a semicolon, so the time of another clause
    ///     (<i>I read the book, and yesterday she read it</i>) does not decide the word. A comma does not end it, so a
    ///     fronted adverbial counts (<i>Last night, I read it</i>).
    /// </remarks>
    internal static bool HasPastTimeCue(ReadOnlySpan<ContextToken> sentence, int target)
    {
        // The base form after an auxiliary or a particle, one adverb allowed between (did not read, to quickly read)
        var before = target - 1;
        if (IsTagged(sentence, before, AdverbTag) || (IsTagged(sentence, before, ParticleTag) && IsTagged(sentence, before - 1, AuxiliaryTag)))
        {
            before--;
        }

        if (IsTagged(sentence, before, AuxiliaryTag) || IsTagged(sentence, before, ParticleTag))
        {
            return false;
        }

        // The word's clause: from the boundary before it to the boundary after it
        var first = target;
        while (first > 0 && !IsClauseBoundary(sentence[first - 1]))
        {
            first--;
        }

        var end = target + 1;
        while (end < sentence.Length && !IsClauseBoundary(sentence[end]))
        {
            end++;
        }

        for (var i = first; i < end; i++)
        {
            var hash = sentence[i].LowerHash;
            if (PastTimeWords.Contains(hash) || (hash == LastHash && i + 1 < end && TimeNouns.Contains(sentence[i + 1].LowerHash)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether any candidate reading is a past tense.
    /// </summary>
    /// <param name="candidates">The candidate readings of the form.</param>
    /// <returns><see langword="true"/> when the id of a candidate has the role <c>past</c>.</returns>
    private bool AnyPastTense(ReadOnlySpan<int> candidates)
    {
        foreach (var candidate in candidates)
        {
            if (Inventory.IsPastTense(candidate))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a verb is the fronted base form of a concessive clause: <i>read as I might</i>, <i>try as he may</i>.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <returns>
    ///     <see langword="true"/> when the tagger tags the word <c>VERB</c>, no word that could be its subject, object-taking or
    ///     finite context stands before the word
    ///     (only a conjunction, an adverb, an interjection or punctuation, so the word starts its clause) and the words right after
    ///     it are <i>as</i>, an optional determiner, a subject (<c>PRON</c>, <c>NOUN</c> or <c>PROPN</c>) and a modal
    ///     (<i>might</i>, <i>may</i>, <i>could</i>, <i>can</i>, <i>would</i>, <i>will</i>).
    /// </returns>
    /// <remarks>
    ///     The grammar: a clause that starts with the verb has no subject, so the verb is an imperative or a base form, never a
    ///     past tense; the concessive <i>as</i> clause is the one place where a base form is fronted in declarative prose.
    ///     <i>He read as I might have</i> and <i>she read as we spoke</i> have a subject before the verb and do not match, and a
    ///     coordinated verb after a full clause (<i>she sang and read as he might</i>) has a subject earlier in the sentence and
    ///     does not match either. Whether a candidate gets the prior also depends on its not being a past tense, which the
    ///     caller tests.
    /// </remarks>
    internal static bool HasFrontedBaseFormCue(ReadOnlySpan<ContextToken> sentence, int target)
    {
        // Only a word the tagger tags VERB is a fronted base form: a noun or an adjective in the same shape is not
        if (sentence[target].Upos != VerbTag)
        {
            return false;
        }

        // The verb starts its clause: before it only conjunctions, adverbs, interjections and punctuation (Yet read as I might)
        for (var i = 0; i < target; i++)
        {
            var tag = sentence[i].Upos;
            if (tag != ConjunctionTag && tag != SubordinatingConjunctionTag && tag != AdverbTag && tag != InterjectionTag && tag != PunctuationTag)
            {
                return false;
            }
        }

        // As, an optional determiner, a subject and a modal after it
        var next = target + 1;
        if (next >= sentence.Length || sentence[next].LowerHash != AsHash)
        {
            return false;
        }

        next++;
        if (next < sentence.Length && sentence[next].Upos == DeterminerTag)
        {
            next++;
        }

        return next + 1 < sentence.Length && IsSubjectLike(sentence[next]) && ConcessiveModals.Contains(sentence[next + 1].LowerHash);
    }

    /// <summary>
    ///     Tells whether a past narration makes a zero-marked past tense likely for a bare verb after its subject.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="target">The index of the word.</param>
    /// <returns>
    ///     <see langword="true"/> when the tagger tags the word <c>VERB</c>, a subject-like token (<c>PRON</c> that is not a
    ///     possessive, <c>NOUN</c> or <c>PROPN</c>) stands right before it (one adverb allowed between) with no auxiliary or modal
    ///     before that subject (<i>had she read</i> is an inverted question and its verb is not finite), and the sentence has
    ///     <i>was</i>, <i>were</i>, <i>had</i> or <i>did</i> outside a quotation the word is not in (a quotation has its own
    ///     time).
    /// </returns>
    /// <remarks>
    ///     A weak prior (see <see cref="PastNarrativeCueLogOdds"/>). The word follows a subject directly, so no auxiliary, modal
    ///     or particle (<i>did not read</i>, <i>to read</i>, <i>will read</i>) takes it: it is a finite verb, present or past,
    ///     when its spelling is the same for both, and a sentence with a past auxiliary tells which is more likely. Whether a
    ///     candidate gets the prior also depends on its being a past tense that has the form's own spelling, which the caller tests.
    /// </remarks>
    internal static bool HasPastNarrativeCue(ReadOnlySpan<ContextToken> sentence, int target)
    {
        if (sentence[target].Upos != VerbTag)
        {
            return false;
        }

        var before = target - 1;
        if (IsTagged(sentence, before, AdverbTag))
        {
            before--;
        }

        if ((uint)before >= (uint)sentence.Length || !IsSubjectLike(sentence[before]))
        {
            return false;
        }

        // An auxiliary or a modal before the subject (had she read, did you read, will he read) is subject-auxiliary
        // inversion: the verb is not finite
        var beforeSubject = before - 1;
        if (IsTagged(sentence, beforeSubject, AdverbTag))
        {
            beforeSubject--;
        }

        if ((uint)beforeSubject < (uint)sentence.Length
            && (sentence[beforeSubject].Upos == AuxiliaryTag || sentence[beforeSubject].Class is HeteronymContext.ClassAux or HeteronymContext.ClassModal))
        {
            return false;
        }

        // The quotation state of every token: a past auxiliary only counts in the state of the word itself
        var inQuotation = false;
        var targetInQuotation = false;
        for (var i = 0; i < sentence.Length; i++)
        {
            if (sentence[i].SurfaceHash != 0 && QuotationMarks.Contains(sentence[i].SurfaceHash))
            {
                inQuotation = !inQuotation;
            }

            if (i == target)
            {
                targetInQuotation = inQuotation;
                break;
            }
        }

        inQuotation = false;
        for (var i = 0; i < sentence.Length; i++)
        {
            if (sentence[i].SurfaceHash != 0 && QuotationMarks.Contains(sentence[i].SurfaceHash))
            {
                inQuotation = !inQuotation;
            }
            else if (inQuotation == targetInQuotation && PastAuxiliaryWords.Contains(sentence[i].LowerHash))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a token can be the subject of a finite verb that follows it.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> for a noun, a proper noun or a pronoun that is not a possessive.</returns>
    private static bool IsSubjectLike(ContextToken token) =>
        token.Upos == NounTag || token.Upos == ProperNounTag || (token.Upos == PronounTag && !PossessiveWords.Contains(token.LowerHash));

    /// <summary>
    ///     Tells whether a token ends a clause for the past-time cue.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> for a coordinating or subordinating conjunction or a semicolon.</returns>
    private static bool IsClauseBoundary(ContextToken token) =>
        token.Upos == ConjunctionTag || token.Upos == SubordinatingConjunctionTag || (token.SurfaceHash != 0 && token.SurfaceHash == SemicolonHash);

    /// <summary>
    ///     Tells whether the token at an index exists and has a tag.
    /// </summary>
    /// <param name="sentence">The tokens of the sentence.</param>
    /// <param name="index">The index, which may be outside the sentence.</param>
    /// <param name="tag">The tag code.</param>
    /// <returns><see langword="true"/> when the index is inside the sentence and the token there has the tag.</returns>
    private static bool IsTagged(ReadOnlySpan<ContextToken> sentence, int index, byte tag) =>
        (uint)index < (uint)sentence.Length && sentence[index].Upos == tag;

    /// <summary>
    ///     Scores every candidate from the model: the per-word weights of the candidate's group for each feature, plus the
    ///     shared prior weight of the candidate's role for each concept (for a reading the model names).
    /// </summary>
    /// <param name="candidates">The candidate reading indexes.</param>
    /// <param name="features">The feature keys of the target: the features of the sentence, then the concepts.</param>
    /// <param name="legacyCount">The number of leading keys that are features of the sentence.</param>
    /// <param name="scores">Receives the integer model score of each candidate; as long as <paramref name="candidates"/>.</param>
    /// <remarks>
    ///     A reading the model does not name has no group and scores zero (no per-word weight and no shared prior), and so does a feature the group has no weight for.
    ///     One binary search per feature and group serves every candidate of that group; a duplicated key counts once per occurrence.
    /// </remarks>
    internal void ScoreModel(ReadOnlySpan<int> candidates, ReadOnlySpan<uint> features, int legacyCount, Span<int> scores) =>
        ScoreModel(candidates, features, legacyCount, scores, default(NoContributionSink));

    /// <summary>
    ///     Scores every candidate from the model and reports each weight that is added to a sink.
    /// </summary>
    /// <typeparam name="TSink">The sink; <see cref="NoContributionSink"/> costs nothing.</typeparam>
    /// <param name="candidates">The candidate reading indexes.</param>
    /// <param name="features">The feature keys of the target: the features of the sentence, then the concepts.</param>
    /// <param name="legacyCount">The number of leading keys that are features of the sentence.</param>
    /// <param name="scores">Receives the integer model score of each candidate; as long as <paramref name="candidates"/>.</param>
    /// <param name="sink">Told of every non-zero weight with the index of its feature in <paramref name="features"/>.</param>
    /// <remarks>The sum of the weights told to the sink for a candidate is exactly the score written for it.</remarks>
    internal void ScoreModel<TSink>(ReadOnlySpan<int> candidates, ReadOnlySpan<uint> features, int legacyCount, Span<int> scores, TSink sink)
        where TSink : IContributionSink
    {
        scores.Clear();
        for (var f = 0; f < features.Length; f++)
        {
            var feature = features[f];
            var lastGroup = -1;
            var row = -1;
            for (var c = 0; c < candidates.Length; c++)
            {
                var group = _readingGroup[candidates[c]];
                if (group < 0)
                {
                    continue;
                }

                if (group != lastGroup)
                {
                    row = _model.FindKey(group, feature);
                    lastGroup = group;
                }

                if (row < 0)
                {
                    continue;
                }

                var wanted = _readingOrdinal[candidates[c]];
                var ordinals = _model.RowOrdinals(row);
                for (var i = 0; i < ordinals.Length; i++)
                {
                    if (ordinals[i] == wanted)
                    {
                        var weight = _model.RowWeights(row)[i];
                        scores[c] += weight;
                        sink.ModelWeight(f, c, false, weight);
                        break;
                    }
                }
            }
        }

        for (var f = legacyCount; f < features.Length; f++)
        {
            for (var c = 0; c < candidates.Length; c++)
            {
                var role = _readingRole[candidates[c]];
                if (role >= 0)
                {
                    var weight = _model.GetPriorWeight(role, features[f]);
                    scores[c] += weight;
                    if (weight != 0)
                    {
                        sink.ModelWeight(f, c, true, weight);
                    }
                }
            }
        }
    }
}
