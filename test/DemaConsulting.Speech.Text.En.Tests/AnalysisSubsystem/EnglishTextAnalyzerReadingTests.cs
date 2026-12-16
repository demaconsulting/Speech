using System.Globalization;
using DemaConsulting.Speech.Diagnostics;
using DemaConsulting.Speech.SynthesisSubsystem;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.AnalysisSubsystem;

/// <summary>
///     Unit tests for the heteronym reading behavior of <see cref="EnglishTextAnalyzer"/>: the reading and
///     confidence annotations, their coexistence rules, the reading override, laziness, cancellation, the
///     detailed tokens and the counts-only diagnostics. The model is a fixture built through the real
///     pipeline and format and supplied through a counting provider; the tagger is the real one.
/// </summary>
public sealed class EnglishTextAnalyzerReadingTests
{
    /// <summary>The fixture model trained on the <c>record</c> examples, built once.</summary>
    private static readonly Lazy<byte[]> RecordModel = new(() => HeteronymFixtureModel.Build(HeteronymFixtureModel.RecordExamples));

    /// <summary>Proves a sentence with both readings of <c>record</c> gets, on exactly each word's span, the part of speech, the reading and the confidence in that order, valid and in text order.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_RecordSentence_EmitsReadingPairsOnExactSpansAfterPartOfSpeech()
    {
        // Arrange
        const string text = "I want to record a record.";
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value));

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: per word the three annotations share one span, in the order upos, reading, confidence
        var record = result.Annotations.Where(annotation => text.Substring(annotation.Start, annotation.Length) == "record").ToList();
        Assert.Equal(
            [TextEnAnnotations.PartOfSpeech, TextEnAnnotations.Reading, TextEnAnnotations.ReadingConfidence, TextEnAnnotations.PartOfSpeech, TextEnAnnotations.Reading, TextEnAnnotations.ReadingConfidence],
            record.Select(annotation => annotation.Kind));
        Assert.Equal(["record.verb", "record.noun"], Readings(result.Annotations).Select(reading => reading.Id));
        Assert.All(Readings(result.Annotations), reading =>
        {
            Assert.Equal("record", text.Substring(reading.Start, reading.Length));
            Assert.InRange(reading.Confidence, 0.0, 1.0);
            Assert.Matches("^[01]\\.[0-9]{3}$", reading.ConfidenceText);
        });
        Assert.Equal(result.Annotations.OrderBy(annotation => annotation.Start).Select(annotation => annotation.Start), result.Annotations.Select(annotation => annotation.Start));
    }

    /// <summary>Proves a default analyzer (the embedded model) emits the readings of the sentence, also when only normalization and readings are selected, and that requests without a heteronym word emit no readings and do not disturb later requests.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_DefaultAnalyzer_EmitsEmbeddedModelReadings()
    {
        // Arrange
        const string text = "I want to record a record.";
        var byDefault = new EnglishTextAnalyzer();
        var fresh = new EnglishTextAnalyzer();
        var readingOnly = new EnglishTextAnalyzer(
            new EnglishTextAnalyzerOptions { Annotations = TextEnAnnotationSelection.Normalization | TextEnAnnotationSelection.Reading });

        // Act
        var empty = byDefault.Analyze(string.Empty, TestContext.Current.CancellationToken);
        var plain = byDefault.Analyze("The cat sat on the mat.", TestContext.Current.CancellationToken);
        var defaultResult = byDefault.Analyze(text, TestContext.Current.CancellationToken);
        var readingResult = readingOnly.Analyze(text, TestContext.Current.CancellationToken);
        var freshResult = fresh.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: both readings, each with its confidence on the word's span, and no part of speech for the reading-and-normalization selection
        Assert.Equal(["record.verb", "record.noun"], Readings(defaultResult.Annotations).Select(reading => reading.Id));
        Assert.Equal(["record.verb", "record.noun"], Readings(readingResult.Annotations).Select(reading => reading.Id));
        Assert.All(Readings(readingResult.Annotations), reading => Assert.InRange(reading.Confidence, 0.0, 1.0));
        Assert.DoesNotContain(readingResult.Annotations, annotation => annotation.Kind == TextEnAnnotations.PartOfSpeech);

        // requests without a heteronym word emit nothing, and the later request equals that of a fresh analyzer
        Assert.Empty(Readings(empty.Annotations));
        Assert.Empty(Readings(plain.Annotations));
        Assert.Equal(
            Readings(freshResult.Annotations).Select(reading => (reading.Id, reading.ConfidenceText)),
            Readings(defaultResult.Annotations).Select(reading => (reading.Id, reading.ConfidenceText)));
    }

    /// <summary>
    ///     Proves the embedded model reads a heteronym after a degree adverb or next to a coordinated adjective, including
    ///     the listener-flagged <i>very minute and clear</i>, with one reading that is a candidate of the word; whether it
    ///     is the labeled reading is scored by the trainer's statistical gate through the regression overlay.
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="word">The heteronym in it.</param>
    /// <param name="labeled">The labeled reading of the word (scored by the gate).</param>
    [Theory]
    [InlineData("To the eastward, of course, these little boats were grey and very minute and clear, but to the westward they were little boats of gold.", "minute", "minute.tiny")]
    [InlineData("The difference was extremely minute.", "minute", "minute.tiny")]
    [InlineData("They were very close.", "close", "close.adj-noun")]
    [InlineData("She was so content.", "content", "content.satisfied")]
    [InlineData("Wait a minute and then go.", "minute", "minute.time")]
    [InlineData("Most content is free.", "content", "content.noun")]
    public void EnglishTextAnalyzer_Analyze_ListeningAndCueSentences_EmitOneCandidateReading(string text, string word, string labeled)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf(word, StringComparison.Ordinal);
        var candidates = ReadingInventory.Default.CandidatesFor(word);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: one reading on the word's span, a candidate of the word like the labeled reading
        var reading = Assert.Single(result.Annotations, annotation => annotation.Kind == TextEnAnnotations.Reading && annotation.Start == start);
        Assert.Contains(labeled, candidates);
        Assert.Contains(reading.Value, candidates);
    }

    /// <summary>
    ///     Proves the embedded model reads <i>does</i> after a subject as the verb and not as the plural of <i>doe</i>
    ///     (a listener-flagged sentence with a subject and <i>does have</i> was read as the deer), and keeps the noun reading
    ///     where the word is a noun. Each sentence of the first group is the verb, each of the second the plural noun.
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="expected">The reading of <i>does</i> that the sentence must get.</param>
    [Theory]
    [InlineData("Scans indicate that despite the damage, the patient does have a pulse beneath the cold skin.", "do.verb")]
    [InlineData("Despite this, Jones does have a heart.", "do.verb")]
    [InlineData("Bob does have a car.", "do.verb")]
    [InlineData("In truth, Paris does have a charm.", "do.verb")]
    [InlineData("However, Bob does have a car.", "do.verb")]
    [InlineData("Dr. Smith does have a car.", "do.verb")]
    [InlineData("She does not agree.", "do.verb")]
    [InlineData("The system does work.", "do.verb")]
    [InlineData("He does it daily.", "do.verb")]
    [InlineData("Where does it go?", "do.verb")]
    [InlineData("Rarely does he complain.", "do.verb")]
    [InlineData("Who does that?", "do.verb")]
    [InlineData("The does and the stags grazed in the meadow.", "doe.plural")]
    [InlineData("The does and fawns grazed.", "doe.plural")]
    [InlineData("A herd of does was seen at dawn.", "doe.plural")]
    [InlineData("The hunters saw does in the forest.", "doe.plural")]
    public void EnglishTextAnalyzer_Analyze_DoesAfterASubject_IsTheVerbAndAFreeStandingNounStaysThePlural(string text, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf("does", StringComparison.Ordinal);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert
        var reading = Assert.Single(Readings(result.Annotations), annotation => annotation.Start == start);
        Assert.Equal(expected, reading.Id);
    }

    /// <summary>
    ///     Proves the embedded model reads the base form of <i>present</i> right after a singular indefinite pronoun as the
    ///     adjective (a listener-flagged sentence ending in <i>everyone present</i> was read as the verb), and keeps the verb
    ///     where the base form is grammatical: with an object or complement after the word, after an inverted question or a
    ///     causative, after a comma, in the third person, and after a plural noun or a pronoun that is not an indefinite one.
    ///     The rule is a class rule over the adjective hint, so <i>close</i> and <i>content</i> after such a pronoun are adjectives too, while <i>does anyone live</i> keeps the verb.
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="word">The heteronym in it.</param>
    /// <param name="expected">The reading of the word that the sentence must get.</param>
    [Theory]
    [InlineData("Riders were sent to the farms and mills of those who opposed the crown in order to warn everyone present.", "present", "present.adj-noun")]
    [InlineData("Everyone present agreed.", "present", "present.adj-noun")]
    [InlineData("Anyone present could see.", "present", "present.adj-noun")]
    [InlineData("Someone present spoke.", "present", "present.adj-noun")]
    [InlineData("Everyone present at the meeting agreed.", "present", "present.adj-noun")]
    [InlineData("I want everyone present.", "present", "present.adj-noun")]
    [InlineData("Nobody present knew the answer.", "present", "present.adj-noun")]
    [InlineData("Everybody present signed the form.", "present", "present.adj-noun")]
    [InlineData("Everything present was destroyed.", "present", "present.adj-noun")]
    [InlineData("The gift is present.", "present", "present.adj-noun")]
    [InlineData("Let everyone present their ideas.", "present", "present.verb")]
    [InlineData("I told everyone present the news.", "present", "present.verb")]
    [InlineData("Did anyone present a plan?", "present", "present.verb")]
    [InlineData("Will everyone present the report?", "present", "present.verb")]
    [InlineData("Everyone, present the findings.", "present", "present.verb")]
    [InlineData("Everyone presents well.", "presents", "present.verb")]
    [InlineData("He will present the plan.", "present", "present.verb")]
    [InlineData("They present the findings.", "present", "present.verb")]
    [InlineData("Anyone close to him knew.", "close", "close.adj-noun")]
    [InlineData("Everyone content with the plan left.", "content", "content.satisfied")]
    [InlineData("Does anyone live in this house?", "live", "live.verb")]
    public void EnglishTextAnalyzer_Analyze_HeteronymAfterAnIndefinitePronoun_IsTheAdjectiveAndAVerbStaysTheVerb(string text, string word, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf(word, StringComparison.Ordinal);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert
        var reading = Assert.Single(Readings(result.Annotations), annotation => annotation.Start == start);
        Assert.Equal(expected, reading.Id);
    }

    /// <summary>
    ///     Proves the embedded model reads <i>Mobile</i> before a capitalized formation noun as the adjective (the
    ///     listener-flagged <i>a veteran of Mobile Task Force Delta-9</i> was read as the city) and keeps the city everywhere
    ///     else, including the phrases that look like it (<i>Mobile Bay</i>), after a preposition of place, with a formation
    ///     noun before the name, and for a word that has no proper-name reading (<i>Content Division</i>).
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="word">The heteronym in it.</param>
    /// <param name="expected">The reading the sentence must get.</param>
    [Theory]
    [InlineData("The man being questioned serves in Mobile Task Force Delta-9 (\"Night Owls\"), Peter Hale.", "Mobile", "mobile.movable")]
    [InlineData("He was assigned to Mobile Task Force Delta-9.", "Mobile", "mobile.movable")]
    [InlineData("Mobile Infantry arrived in the port of Mobile.", "Mobile", "mobile.movable")]
    [InlineData("A member of the Mobile Infantry spoke.", "Mobile", "mobile.movable")]
    [InlineData("Mobile Command ordered a retreat.", "Mobile", "mobile.movable")]
    [InlineData("She lives in Mobile, Alabama.", "Mobile", "mobile.city")]
    [InlineData("He flew to Mobile.", "Mobile", "mobile.city")]
    [InlineData("They left Mobile at dawn.", "Mobile", "mobile.city")]
    [InlineData("We drove through downtown Mobile.", "Mobile", "mobile.city")]
    [InlineData("Mobile Bay is a large estuary.", "Mobile", "mobile.city")]
    [InlineData("The infantry left for Mobile.", "Mobile", "mobile.city")]
    [InlineData("The Infantry Division left Mobile.", "Mobile", "mobile.city")]
    [InlineData("A mobile phone rang.", "mobile", "mobile.movable")]
    [InlineData("Mobile devices are popular.", "Mobile", "mobile.movable")]
    [InlineData("The Content Division published the report.", "Content", "content.noun")]
    public void EnglishTextAnalyzer_Analyze_CapitalizedWordBeforeAFormationNoun_IsTheAdjectiveAndACityStaysTheCity(string text, string word, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf(word, StringComparison.Ordinal);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: the reading is the grammatical one and the model is more sure of it than of all the others together
        var reading = Assert.Single(Readings(result.Annotations), annotation => annotation.Start == start);
        Assert.Equal(expected, reading.Id);
        Assert.InRange(reading.Confidence, 0.5, 1.0);
    }

    /// <summary>
    ///     Proves the embedded model reads <i>read</i> as the present in a concessive clause that fronts the base form (the
    ///     listener-flagged <i>Yet read as I might</i> was read as the past), as the past in a past narration after its
    ///     subject (the flagged <i>the words which I read</i> in a sentence with <i>had</i> and <i>was</i> was read as the
    ///     present), and the compounds <i>reread</i> and <i>misread</i> like <i>read</i> (the flagged <i>read it and reread
    ///     it</i> had no reading for the compound), while the sentences the cues do not match keep the model's reading.
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="word">The heteronym in it.</param>
    /// <param name="expected">The reading the sentence must get.</param>
    [Theory]
    [InlineData("Yet read as I might, in no manner could I account for the strange curse upon my line.", "read", "read.present")]
    [InlineData("Read as he might, he could not understand the text.", "Read", "read.present")]
    [InlineData("But read as we may, the answer stays hidden.", "read", "read.present")]
    [InlineData("Read as you will, the poem still rhymes.", "Read", "read.present")]
    [InlineData("That I had left at most but eleven years of further existence was made certain to me by the words which I read.", "read", "read.past")]
    [InlineData("The old man was alone, and the children read quietly by the fire.", "read", "read.past")]
    [InlineData("She had been ill for weeks, but I read the letter to her again.", "read", "read.past")]
    [InlineData("If I had not caught a glimpse of the opening words in the second act I should never have finished it, but as I stooped to pick it up, my eyes became riveted to the open page, and with a cry of terror, or perhaps it was of joy so poignant that I suffered in every nerve, I snatched the thing out of the coals and crept shaking to my bedroom, where I read it and reread it, and wept and laughed and trembled with a horror which at times assails me yet.", "reread", "read.past")]
    [InlineData("He reread the letter yesterday.", "reread", "read.past")]
    [InlineData("I will reread it tomorrow.", "reread", "read.present")]
    [InlineData("They proofread the report last night.", "proofread", "read.past")]
    [InlineData("Please proofread the report before noon.", "proofread", "read.present")]
    [InlineData("He misread the sign yesterday.", "misread", "read.past")]
    [InlineData("Do not misread the sign.", "misread", "read.present")]
    [InlineData("He said I read too much.", "read", "read.present")]
    [InlineData("We read every morning and discuss the book.", "read", "read.present")]
    [InlineData("He read as I might have.", "read", "read.past")]
    public void EnglishTextAnalyzer_Analyze_ReadAndItsCompounds_FollowTheClauseAndTheTense(string text, string word, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf(word, StringComparison.Ordinal);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: the reading is the grammatical one and the model is more sure of it than of the other reading
        var reading = Assert.Single(Readings(result.Annotations), annotation => annotation.Start == start);
        Assert.Equal(expected, reading.Id);
        Assert.True(reading.Confidence > 0.5, $"{word}: {reading.Id} at {reading.Confidence}");
    }

    /// <summary>
    ///     Proves the embedded model reads the metal <i>lead</i> as the metal when it is a bare noun or a modifier in a
    ///     material context (the owner-flagged <i>the lead pipe leaked</i> was read as the verb and guide, as were <i>Lead
    ///     paint</i>, <i>Lead is toxic</i> and <i>Lead poisoning</i>), while the guide, the verb and the idioms keep their
    ///     reading when no word of the material vocabulary is within three words or the tagger tags the word as a verb. It
    ///     also proves the guide, the example, the clue and the leash where a possessive determiner, an indefinite article or
    ///     the possessive of a dog stands right before <i>lead</i> and no noun follows (the owner-flagged <i>the dog's
    ///     lead</i> and <i>follow my lead</i> were read as the metal, as was the clue), while the metal and the modifier keep
    ///     their reading (a noun after <i>lead</i>, a word of the material vocabulary near; the possessive of a noun that is
    ///     not a dog is a recorded limit and not asserted).
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="expected">The reading of <i>lead</i> that the sentence must get.</param>
    [Theory]
    [InlineData("The lead pipe leaked.", "lead.metal")]
    [InlineData("Lead pipes leak.", "lead.metal")]
    [InlineData("Lead paint is dangerous.", "lead.metal")]
    [InlineData("The lead weight sank.", "lead.metal")]
    [InlineData("Lead poisoning is serious.", "lead.metal")]
    [InlineData("Lead is toxic.", "lead.metal")]
    [InlineData("The lead sinker pulled the line down.", "lead.metal")]
    [InlineData("Lead solder joined the old copper pipes.", "lead.metal")]
    [InlineData("They melted lead.", "lead.metal")]
    [InlineData("He put lead in the paint.", "lead.metal")]
    [InlineData("The lead singer quit.", "lead.guide")]
    [InlineData("The lead role went to her.", "lead.guide")]
    [InlineData("The lead actor smiled.", "lead.guide")]
    [InlineData("The lead guitarist left.", "lead.guide")]
    [InlineData("The lead investigator arrived.", "lead.guide")]
    [InlineData("The lead time is long.", "lead.guide")]
    [InlineData("They lead the pipe fitters to the site.", "lead.guide")]
    [InlineData("She will lead the paint crew.", "lead.guide")]
    [InlineData("Lead the paint crew now.", "lead.guide")]
    [InlineData("He took the lead in the race.", "lead.guide")]
    [InlineData("She has a lead of ten points.", "lead.guide")]
    [InlineData("Follow my lead.", "lead.guide")]
    [InlineData("She followed his lead.", "lead.guide")]
    [InlineData("The company lost its lead.", "lead.guide")]
    [InlineData("The dog's lead was red.", "lead.guide")]
    [InlineData("The puppy's lead was too short.", "lead.guide")]
    [InlineData("Keep the dog on a lead.", "lead.guide")]
    [InlineData("The detective had a lead.", "lead.guide")]
    [InlineData("The police have a promising lead.", "lead.guide")]
    [InlineData("He followed up on a new lead.", "lead.guide")]
    [InlineData("A lead is not a clue until it is checked.", "lead.guide")]
    [InlineData("The dog's lead pipe was bent.", "lead.metal")]
    [InlineData("My lead pencil broke.", "lead.metal")]
    [InlineData("A lead pipe ran under the kitchen.", "lead.metal")]
    [InlineData("The pipe's lead lining was removed.", "lead.metal")]
    [InlineData("There is no lead in the paint.", "lead.metal")]
    [InlineData("The dog ate lead paint.", "lead.metal")]
    public void EnglishTextAnalyzer_Analyze_LeadInAMaterialContext_IsTheMetalAndTheGuideKeepsItsReading(string text, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf("lead", StringComparison.OrdinalIgnoreCase);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: the reading of lead is the expected one and the model is more sure of it than of the other reading
        var reading = Assert.Single(Readings(result.Annotations), annotation => annotation.Start == start);
        Assert.Equal(expected, reading.Id);
        Assert.True(reading.Confidence > 0.5, $"lead: {reading.Id} at {reading.Confidence}");
    }

    /// <summary>
    ///     Proves the embedded model reads <i>row</i> as the line, the series or the place in a table or a seating plan where
    ///     a word of a table is near, a word of position stands before it, or it is part of <i>in a row</i> (the
    ///     owner-flagged <i>row</i> of <i>row and column</i> read as the quarrel), while the quarrel keeps its reading with
    ///     <i>about</i>, <i>over</i> or <i>with</i> right after it, after a possessive and a word of position, and the verb
    ///     of the boat is the line as before.
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="expected">The reading of <i>row</i> that the sentence must get.</param>
    [Theory]
    [InlineData("Each row of the table has a column.", "row.line")]
    [InlineData("Every row in the grid is numbered.", "row.line")]
    [InlineData("Insert a row above the header.", "row.line")]
    [InlineData("Select the row and the column you want.", "row.line")]
    [InlineData("Delete every row that is empty.", "row.line")]
    [InlineData("Select the entire row.", "row.line")]
    [InlineData("The top row is the header.", "row.line")]
    [InlineData("He sat in the front row.", "row.line")]
    [InlineData("He has won three games in a row.", "row.line")]
    [InlineData("A row of trees lined the road.", "row.line")]
    [InlineData("She will row the boat to the island.", "row.line")]
    [InlineData("I can row a boat.", "row.line")]
    [InlineData("He taught me to row a boat across the lake.", "row.line")]
    [InlineData("They had a row about money.", "row.argument")]
    [InlineData("They had a row with the neighbors.", "row.argument")]
    [InlineData("They had a noisy row.", "row.argument")]
    [InlineData("They are in a row over the hedge.", "row.argument")]
    [InlineData("They had a row about the seats.", "row.argument")]
    [InlineData("We had a row over the seats.", "row.argument")]
    [InlineData("The row about the spreadsheet cost him his job.", "row.argument")]
    [InlineData("A row broke out between the two sisters.", "row.argument")]
    [InlineData("Her first row with him was awful.", "row.argument")]
    [InlineData("Their last row was about money.", "row.argument")]
    [InlineData("They had another row last night.", "row.argument")]
    public void EnglishTextAnalyzer_Analyze_RowInATableOrASeries_IsTheLineAndTheQuarrelKeepsItsReading(string text, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf("row", StringComparison.OrdinalIgnoreCase);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: the reading of row is the expected one and the model is more sure of it than of the other reading
        var reading = Assert.Single(Readings(result.Annotations), annotation => annotation.Start == start);
        Assert.Equal(expected, reading.Id);
        Assert.True(reading.Confidence > 0.5, $"row: {reading.Id} at {reading.Confidence}");
    }

    /// <summary>
    ///     Proves the embedded model reads a lowercase <i>id</i> as the identifier (the two letters I and D) in technical
    ///     and everyday text, as the contraction <i>I'd</i> written without its apostrophe, and as the id of
    ///     psychoanalysis, in sentences that no training row repeats; the sentences are the model's held-out cases, and the
    ///     ones it misreads are pinned by <see cref="EnglishTextAnalyzer_Analyze_IdKnownMisses_KeepTheirCurrentReading"/>.
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="expected">The reading of <i>id</i> that the sentence must get.</param>
    [Theory]
    [InlineData("The id of the third record is missing.", "id.identifier")]
    [InlineData("Each id in this list was issued last year.", "id.identifier")]
    [InlineData("Paste the order id into the search box.", "id.identifier")]
    [InlineData("The api returns an id for every new item.", "id.identifier")]
    [InlineData("She forgot her id at home and could not enter.", "id.identifier")]
    [InlineData("The report shows the id, the name and the date.", "id.identifier")]
    [InlineData("Give me the id and I will find the file.", "id.identifier")]
    [InlineData("The id is generated when the user signs up.", "id.identifier")]
    [InlineData("A badge id is printed under the photo.", "id.identifier")]
    [InlineData("Is the id a number or a string?", "id.identifier")]
    [InlineData("This id was never used before.", "id.identifier")]
    [InlineData("The id of the winning entry is on the board.", "id.identifier")]
    [InlineData("You can copy the id from the address bar.", "id.identifier")]
    [InlineData("The id should not be shared with strangers.", "id.identifier")]
    [InlineData("Look up each id in the second table.", "id.identifier")]
    [InlineData("Their id was scanned at the door.", "id.identifier")]
    [InlineData("Send the id along with the request.", "id.identifier")]
    [InlineData("Id rather not talk about it now.", "id.contraction")]
    [InlineData("Maybe id better call her first.", "id.contraction")]
    [InlineData("I said id help, and I will.", "id.contraction")]
    [InlineData("Id have come earlier if I had known.", "id.contraction")]
    [InlineData("Honestly id just stay at home.", "id.contraction")]
    [InlineData("Id be lying if I said no.", "id.contraction")]
    [InlineData("Do you think id like the show?", "id.contraction")]
    [InlineData("I wish id seen it sooner.", "id.contraction")]
    [InlineData("Id love a cup of coffee right now.", "id.contraction")]
    [InlineData("I told him id be late.", "id.contraction")]
    [InlineData("Id never do that to a friend.", "id.contraction")]
    [InlineData("Id prefer to wait a little longer.", "id.contraction")]
    [InlineData("Sure thing, id be glad to.", "id.contraction")]
    [InlineData("The ego holds back the id when we are angry.", "id.psyche")]
    [InlineData("The id knows no logic and no time.", "id.psyche")]
    [InlineData("According to the theory, the id wants pleasure now.", "id.psyche")]
    [InlineData("The professor said the id comes from the Latin word for it.", "id.psyche")]
    [InlineData("The id is the primitive part of our nature.", "id.psyche")]
    [InlineData("She studied the id and its role in dreams.", "id.psyche")]
    [InlineData("The therapist spoke about the id and the unconscious.", "id.psyche")]
    [InlineData("In Freud's map of the mind the id sits below the ego.", "id.psyche")]
    [InlineData("The id has no sense of right and wrong.", "id.psyche")]
    [InlineData("The id acts on impulse alone.", "id.psyche")]
    [InlineData("The id lives in the basement of the psyche.", "id.psyche")]
    [InlineData("The id has fourteen digits.", "id.identifier")]
    [InlineData("She asked whether id mind helping.", "id.contraction")]
    [InlineData("A strong id can overwhelm a weak ego.", "id.psyche")]
    public void EnglishTextAnalyzer_Analyze_IdInContext_IsTheIdentifierTheContractionOrTheFreudianId(string text, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: the reading of id is the expected one and the model is more sure of it than of the others
        var reading = Assert.Single(Readings(result.Annotations), annotation => annotation.Start == IdStart(text));
        Assert.Equal(expected, reading.Id);
        Assert.True(reading.Confidence > 0.5, $"id: {reading.Id} at {reading.Confidence}");
    }

    /// <summary>
    ///     Pins the held-out sentences with <i>id</i> that the embedded model misreads: it fails when one of them becomes
    ///     right, so that the row is promoted to <see cref="EnglishTextAnalyzer_Analyze_IdInContext_IsTheIdentifierTheContractionOrTheFreudianId"/>
    ///     (each is a known miss of the regression overlay, with the labeled reading in the comment).
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="labeled">The reading the sentence is labeled with in the regression overlay.</param>
    /// <param name="current">The reading the model gives today (not the labeled one).</param>
    [Theory]
    [InlineData("Check that the id matches the name on the receipt.", "id.identifier", "id.psyche")]
    [InlineData("His id got the better of him at the party.", "id.psyche", "id.identifier")]
    [InlineData("The novel is a portrait of a man whose id never grew up.", "id.psyche", "id.identifier")]
    public void EnglishTextAnalyzer_Analyze_IdKnownMisses_KeepTheirCurrentReading(string text, string labeled, string current)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: the model still gives the wrong reading, so the row has to be promoted when it becomes right
        var reading = Assert.Single(Readings(result.Annotations), annotation => annotation.Start == IdStart(text));
        Assert.NotEqual(labeled, current);
        Assert.Equal(current, reading.Id);
    }

    /// <summary>
    ///     Proves that the written forms around <i>id</i> are unchanged: the capital letters <i>ID</i> and <i>IDs</i> stay
    ///     the initialism that is spelled (no reading), the words that only look like it (<i>Idaho</i>, <i>idea</i>,
    ///     <i>idle</i>) and the contraction with its apostrophe (<i>I'd</i>) get no reading, and the plural <i>ids</i> is
    ///     always the identifier.
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="word">The word to look at.</param>
    /// <param name="expected">The reading the word must get, or null for none.</param>
    [Theory]
    [InlineData("The ID is valid.", "ID", null)]
    [InlineData("Enter your user IDs here.", "IDs", null)]
    [InlineData("Idaho is a state in the west.", "Idaho", null)]
    [InlineData("The idea is simple.", "idea", null)]
    [InlineData("The engine will idle for a minute.", "idle", null)]
    [InlineData("I'd like to go home.", "I'd", null)]
    [InlineData("Show me the ids of the users.", "ids", "id.identifier")]
    [InlineData("Our Ids are stored in the table.", "Ids", "id.identifier")]
    public void EnglishTextAnalyzer_Analyze_IdAndItsLookalikes_KeepTheirReadingOrHaveNone(string text, string word, string? expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf(word, StringComparison.Ordinal);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert
        var reading = Readings(result.Annotations).Where(annotation => annotation.Start == start).Select(annotation => annotation.Id).SingleOrDefault();
        Assert.Equal(expected, reading);
    }

    /// <summary>
    ///     Finds the start of the whole word <i>id</i> (any case) in a sentence.
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <returns>The start of the first whole word <i>id</i>.</returns>
    private static int IdStart(string text) =>
        System.Text.RegularExpressions.Regex.Match(text, @"\b[Ii]d\b", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)).Index;

    /// <summary>Proves the auxiliary cue changes only <i>does</i>: another heteronym after a subject keeps its reading.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_OtherHeteronymAfterASubject_KeepsItsReading()
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();

        // Act
        var result = analyzer.Analyze("The wind blew across the field.", TestContext.Current.CancellationToken);

        // Assert
        var reading = Assert.Single(Readings(result.Annotations));
        Assert.Equal("wind.air", reading.Id);
    }

    /// <summary>Proves an analyzer given no model source emits no classified readings, also when only normalization and readings are selected.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_NoModelSource_EmitsNoReadings()
    {
        // Arrange
        const string text = "I want to record a record.";
        var none = new EnglishTextAnalyzer(new EnglishTextAnalyzerOptions(), PartOfSpeechAdapter.Shared, null, HeteronymModelProvider.None);
        var readingOnly = new EnglishTextAnalyzer(
            new EnglishTextAnalyzerOptions { Annotations = TextEnAnnotationSelection.Normalization | TextEnAnnotationSelection.Reading },
            PartOfSpeechAdapter.Shared,
            null,
            HeteronymModelProvider.None);

        // Act
        var defaultResult = none.Analyze(text, TestContext.Current.CancellationToken);
        var readingResult = readingOnly.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: no reading kinds anywhere, and nothing at all for the reading-and-normalization selection of this text
        Assert.DoesNotContain(defaultResult.Annotations, annotation => annotation.Kind is TextEnAnnotations.Reading or TextEnAnnotations.ReadingConfidence);
        Assert.Empty(readingResult.Annotations);
    }

    /// <summary>Proves no reading is emitted when the reading family is not selected, even with a model available.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_ReadingNotSelected_EmitsNoReadings()
    {
        // Arrange
        var source = new CountingModelSource(RecordModel.Value);
        var analyzer = new EnglishTextAnalyzer(
            new EnglishTextAnalyzerOptions { Annotations = TextEnAnnotationSelection.Normalization },
            PartOfSpeechAdapter.Shared,
            null,
            HeteronymFixtureModel.CreateProvider(source));

        // Act
        var result = analyzer.Analyze("I want to record a record.", TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain(result.Annotations, annotation => annotation.Kind is TextEnAnnotations.Reading or TextEnAnnotations.ReadingConfidence);
    }

    /// <summary>Proves a reading-only selection tags the text for context and emits readings but no part-of-speech annotation, and the detailed tokens stay untagged.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_ReadingOnlySelection_EmitsReadingsWithoutPartOfSpeech()
    {
        // Arrange
        const string text = "I want to record a record.";
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value), new EnglishTextAnalyzerOptions { Annotations = TextEnAnnotationSelection.Reading });

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);
        var detailed = analyzer.AnalyzeDetailed(text, TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain(result.Annotations, annotation => annotation.Kind == TextEnAnnotations.PartOfSpeech);
        Assert.Equal(["record.verb", "record.noun"], Readings(result.Annotations).Select(reading => reading.Id));
        Assert.All(detailed.Tokens, token =>
        {
            Assert.Null(token.PartOfSpeech);
            Assert.Equal(0.0, token.Confidence);
            Assert.False(token.IsKnownWord);
        });
    }

    /// <summary>Proves a single candidate form gets confidence 1.000 when the family is active (a model exists), and nothing without a model source.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_SingleCandidateForm_EmitsConfidenceOneOnlyWithModel()
    {
        // Arrange: pick a form with exactly one candidate
        var inventory = ReadingInventory.Default;
        var form = Enumerable.Range(0, inventory.FormCount).First(f => inventory.GetCandidates(f).Length == 1);
        var word = inventory.FormAt(form);
        var expectedId = inventory.ReadingIdAt(inventory.GetCandidates(form)[0]);
        var text = $"We saw the {word} there.";
        var sink = new RecordingDiagnostics();
        var withModel = CreateAnalyzer(new CountingModelSource(RecordModel.Value), new EnglishTextAnalyzerOptions { Diagnostics = sink });
        var withoutModel = new EnglishTextAnalyzer(new EnglishTextAnalyzerOptions(), PartOfSpeechAdapter.Shared, null, HeteronymModelProvider.None);

        // Act
        var result = withModel.Analyze(text, TestContext.Current.CancellationToken);
        var without = withoutModel.Analyze(text, TestContext.Current.CancellationToken);

        // Assert
        var reading = Assert.Single(Readings(result.Annotations));
        Assert.Equal(expectedId, reading.Id);
        Assert.Equal("1.000", reading.ConfidenceText);
        Assert.Equal(word, text.Substring(reading.Start, reading.Length));
        Assert.DoesNotContain(without.Annotations, annotation => annotation.Kind == TextEnAnnotations.Reading);
        Assert.Contains(sink.Events, e => e.Category == "TextEn.Heteronym" && e.Message.StartsWith("Assigned 1 heteronym readings: 0 classified, 1 single-candidate, 0 by override, 0 below", StringComparison.Ordinal));
    }

    /// <summary>Proves hyphenated compounds get no reading, while uppercase, sentence-initial and possessive uses of the word do, on the word's own token only.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_WordShapes_ReadingOnWholeTokenOnly()
    {
        // Arrange
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value));

        // Act
        var compound = Readings(analyzer.Analyze("A record-breaking year.", TestContext.Current.CancellationToken).Annotations);
        var upper = Readings(analyzer.Analyze("They RECORD it.", TestContext.Current.CancellationToken).Annotations);
        var initial = Readings(analyzer.Analyze("Record it now.", TestContext.Current.CancellationToken).Annotations);
        var text = "The record's value fell.";
        var possessive = Readings(analyzer.Analyze(text, TestContext.Current.CancellationToken).Annotations);

        // Assert
        Assert.Empty(compound);
        Assert.Single(upper);
        Assert.Single(initial);
        var onlyPossessive = Assert.Single(possessive);
        Assert.Equal("record", text.Substring(onlyPossessive.Start, onlyPossessive.Length));
    }

    /// <summary>Proves tag placeholders are separators: the words on both sides are annotated at the exact source offsets and the context is carried across the tag.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_TagPlaceholders_KeepOffsetsAndReadings()
    {
        // Arrange
        var text = "I want to record \uFFFC a record.";
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value));

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert
        var readings = Readings(result.Annotations);
        Assert.Equal(2, readings.Count);
        Assert.All(readings, reading => Assert.Equal("record", text.Substring(reading.Start, reading.Length)));
        Assert.Equal(text.IndexOf("record", StringComparison.Ordinal), readings[0].Start);
        Assert.Equal(text.LastIndexOf("record", StringComparison.Ordinal), readings[1].Start);
    }

    /// <summary>Proves a token that carries or lies inside a replacement, a pronunciation or any other override never gets a reading, while the rest of the text still does; checked over a mixed corpus. Also proves an override of the heteronym word itself, whatever its action, suppresses the classifier for that word only.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_MixedCorpus_ReadingNeverOverlapsReplacementOrPronunciation()
    {
        // Arrange
        var overrides = PronunciationOverrides.Create(
        [
            PronunciationOverrideEntry.Say("wound", "hurt"),
            PronunciationOverrideEntry.SpellOut("lead"),
            PronunciationOverrideEntry.Pronounce("tear", PronunciationScheme.Ipa, "tɪɹ"),
            PronunciationOverrideEntry.Skip("close"),
        ]);
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value), new EnglishTextAnalyzerOptions { Overrides = overrides });
        string[] corpus =
        [
            "Dr. Read said to record 5 minutes of the record and lead the wound to close a tear.",
            "It costs $5 million to record a record, and 3 kg of lead is read by Mr. Smith at 5pm.",
            "The wound was close; a tear fell on the record. Read it now! I read 20 pages of the record.",
            "FBI agents record U.S. records; the lead record reads 5 reads.",
        ];

        // Act / Assert
        var totalReadings = 0;
        foreach (var text in corpus)
        {
            var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);
            var covered = result.Annotations
                .Where(annotation => annotation.Kind is TextEnAnnotations.Normalized or TextEnAnnotations.SpellOut or TextEnAnnotations.Pronunciation)
                .ToList();
            var readings = Readings(result.Annotations);
            totalReadings += readings.Count;
            Assert.All(readings, reading =>
            {
                Assert.DoesNotContain(covered, other => other.Start < reading.Start + reading.Length && reading.Start < other.End);
                Assert.Contains(result.Annotations, annotation => annotation.Kind == TextEnAnnotations.ReadingConfidence && annotation.Start == reading.Start && annotation.Length == reading.Length);
            });
            Assert.Equal(readings.Count, result.Annotations.Count(annotation => annotation.Kind == TextEnAnnotations.ReadingConfidence));
        }

        Assert.True(totalReadings > 0, "the corpus must contain classified readings");

        // a skip, say, spell-out or pronunciation override on the heteronym word suppresses the classifier for that word only
        const string recordText = "I want to record a record.";
        var entries = new[]
        {
            PronunciationOverrideEntry.Skip("record"),
            PronunciationOverrideEntry.Say("record", "recorded"),
            PronunciationOverrideEntry.SpellOut("record"),
            PronunciationOverrideEntry.Pronounce("record", PronunciationScheme.Ipa, "r\u025Bk\u0254rd"),
        };
        foreach (var entry in entries)
        {
            var suppressed = CreateAnalyzer(new CountingModelSource(RecordModel.Value), new EnglishTextAnalyzerOptions { Overrides = PronunciationOverrides.Create([entry]) });
            Assert.Empty(Readings(suppressed.Analyze(recordText, TestContext.Current.CancellationToken).Annotations));
        }

        // an override of another word leaves both readings alone
        var other = CreateAnalyzer(new CountingModelSource(RecordModel.Value), new EnglishTextAnalyzerOptions { Overrides = PronunciationOverrides.Create([PronunciationOverrideEntry.Skip("want")]) });
        Assert.Equal(2, Readings(other.Analyze(recordText, TestContext.Current.CancellationToken).Annotations).Count);
    }

    /// <summary>Proves a reading override beats the classifier, emits the id with confidence 1.000 without any model, and is counted as applied and as an override reading.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_ReadingOverride_BeatsClassifierAndNeedsNoModel()
    {
        // Arrange: the model would say verb for the first "record"
        const string text = "I want to record a record.";
        var overrides = PronunciationOverrides.Create([PronunciationOverrideEntry.Reading("record", "record.noun")]);
        var sink = new RecordingDiagnostics();
        var withModel = CreateAnalyzer(new CountingModelSource(RecordModel.Value), new EnglishTextAnalyzerOptions { Overrides = overrides, Diagnostics = sink });
        var withoutModel = new EnglishTextAnalyzer(new EnglishTextAnalyzerOptions { Overrides = overrides });

        // Act
        var modelResult = withModel.Analyze(text, TestContext.Current.CancellationToken);
        var plainResult = withoutModel.Analyze(text, TestContext.Current.CancellationToken);

        // Assert
        Assert.All(new[] { modelResult, plainResult }, result =>
        {
            var readings = Readings(result.Annotations);
            Assert.Equal(["record.noun", "record.noun"], readings.Select(reading => reading.Id));
            Assert.All(readings, reading => Assert.Equal("1.000", reading.ConfidenceText));
        });
        Assert.Contains(sink.Events, e => e.Message.Contains("2 overrides applied", StringComparison.Ordinal));
        Assert.Contains(sink.Events, e => e.Category == "TextEn.Heteronym" && e.Message.StartsWith("Assigned 2 heteronym readings: 0 classified, 0 single-candidate, 2 by override, 0 below", StringComparison.Ordinal));
    }

    /// <summary>Proves a reading override is ignored when the reading family is not selected, and the override leaves the spoken text as written.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_ReadingOverrideWithoutReadingFamily_EmitsNothing()
    {
        // Arrange
        var overrides = PronunciationOverrides.Create([PronunciationOverrideEntry.Reading("record", "record.noun")]);
        var analyzer = new EnglishTextAnalyzer(new EnglishTextAnalyzerOptions { Annotations = TextEnAnnotationSelection.PartOfSpeech | TextEnAnnotationSelection.Normalization, Overrides = overrides });

        // Act
        var result = analyzer.Analyze("A record.", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(Readings(result.Annotations));
        Assert.DoesNotContain(result.Annotations, annotation => annotation.Kind is TextEnAnnotations.Normalized or TextEnAnnotations.SpellOut or TextEnAnnotations.Pronunciation);
    }

    /// <summary>Proves the detailed analysis carries the reading, the confidence and the low-confidence flag on the right tokens, and its annotations equal the language-neutral path's.</summary>
    [Fact]
    public void EnglishTextAnalyzer_AnalyzeDetailed_Readings_AreOnTokensAndEqualAnalyze()
    {
        // Arrange
        const string text = "I want to record a record.";
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value), new EnglishTextAnalyzerOptions { LowConfidenceThreshold = 1.0 });

        // Act
        var detailed = analyzer.AnalyzeDetailed(text, TestContext.Current.CancellationToken);
        var neutral = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert
        var withReading = detailed.Tokens.Where(token => token.Reading is not null).ToList();
        Assert.Equal(["record.verb", "record.noun"], withReading.Select(token => token.Reading));
        Assert.All(withReading, token =>
        {
            Assert.Equal("record", token.Text);
            Assert.InRange(token.ReadingConfidence, 0.5, 1.0);
            Assert.True(token.IsLowConfidenceReading);
        });
        Assert.All(detailed.Tokens.Where(token => token.Reading is null), token =>
        {
            Assert.Equal(0.0, token.ReadingConfidence);
            Assert.False(token.IsLowConfidenceReading);
        });
        Assert.Equal(Key(neutral.Annotations), Key(detailed.Annotations));
    }

    /// <summary>Proves the reading confidence is written with an invariant period and three decimals under any culture.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_ConfidenceText_IsInvariantUnderTurkishAndFrenchCultures()
    {
        // Arrange
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value));
        var previous = CultureInfo.CurrentCulture;
        try
        {
            foreach (var name in new[] { "tr-TR", "fr-FR", "ar-SA" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);

                // Act
                var readings = Readings(analyzer.Analyze("I want to record a record.", TestContext.Current.CancellationToken).Annotations);

                // Assert
                Assert.Equal(2, readings.Count);
                Assert.All(readings, reading => Assert.Matches("^[01]\\.[0-9]{3}$", reading.ConfidenceText));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Proves the low-confidence count follows the threshold option: zero counts none, one counts every classified reading, and a classified reading is emitted either way.</summary>
    /// <param name="threshold">The threshold.</param>
    /// <param name="expectedLow">The expected low-confidence count.</param>
    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.6, 0)]
    [InlineData(1.0, 2)]
    public void EnglishTextAnalyzer_Analyze_LowConfidenceThreshold_CountsClassifiedReadingsBelowIt(double threshold, int expectedLow)
    {
        // Arrange
        var sink = new RecordingDiagnostics();
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value), new EnglishTextAnalyzerOptions { Diagnostics = sink, LowConfidenceThreshold = threshold });

        // Act
        var result = analyzer.Analyze("I want to record a record.", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, Readings(result.Annotations).Count);
        var message = Assert.Single(sink.Events, e => e.Category == "TextEn.Heteronym").Message;
        Assert.Equal($"Assigned 2 heteronym readings: 2 classified, 0 single-candidate, 0 by override, {expectedLow} below confidence {threshold.ToString("0.00", CultureInfo.InvariantCulture)}.", message);
    }

    /// <summary>Proves the heteronym event is one fixed-word message with digits only: no words, no reading ids, no culture-specific digits, at most one per request, and none when nothing was assigned.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_Diagnostics_HeteronymEventIsCountsOnlyAndAtMostOnce()
    {
        // Arrange
        var sink = new RecordingDiagnostics();
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value), new EnglishTextAnalyzerOptions { Diagnostics = sink });
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");

            // Act
            _ = analyzer.Analyze("I want to record a record.", TestContext.Current.CancellationToken);
            _ = analyzer.Analyze("The cat sat on the mat.", TestContext.Current.CancellationToken);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        // Assert: two analysis events, one heteronym event for the first request only
        Assert.Equal(2, sink.Events.Count(e => e.Category == "TextEn.Analysis"));
        var heteronym = Assert.Single(sink.Events, e => e.Category == "TextEn.Heteronym");
        Assert.Equal(SpeechDiagnosticLevel.Info, heteronym.Level);
        Assert.Matches("^Assigned [0-9]+ heteronym readings: [0-9]+ classified, [0-9]+ single-candidate, [0-9]+ by override, [0-9]+ below confidence [0-9]\\.[0-9]{2}\\.$", heteronym.Message);
        Assert.DoesNotContain("record", heteronym.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("noun", heteronym.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Proves a corrupt or incompatible (newer inventory) model produces no readings and exactly one model warning per analyzer however many requests follow, while a model that is simply absent is silent.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_ModelWarning_OncePerAnalyzerOnlyForUnusableModel()
    {
        // Arrange
        var corrupt = RecordModel.Value.ToArray();
        corrupt[^1] ^= 0x01;
        var warnings = new RecordingDiagnostics();
        var silent = new RecordingDiagnostics();
        var incompatibleWarnings = new RecordingDiagnostics();
        var badAnalyzer = CreateAnalyzer(new CountingModelSource(corrupt), new EnglishTextAnalyzerOptions { Diagnostics = warnings });
        var absentAnalyzer = CreateAnalyzer(new CountingModelSource(null), new EnglishTextAnalyzerOptions { Diagnostics = silent });
        var incompatible = HeteronymFixtureModel.Build(HeteronymFixtureModel.RecordExamples, inventoryVersion: ReadingInventory.CurrentVersion + 1);
        var incompatibleAnalyzer = CreateAnalyzer(new CountingModelSource(incompatible), new EnglishTextAnalyzerOptions { Diagnostics = incompatibleWarnings });

        // Act
        var results = new[]
        {
            badAnalyzer.Analyze("I want to record a record.", TestContext.Current.CancellationToken),
            badAnalyzer.Analyze("They will record the meeting.", TestContext.Current.CancellationToken),
            absentAnalyzer.Analyze("I want to record a record.", TestContext.Current.CancellationToken),
            incompatibleAnalyzer.Analyze("I want to record a record.", TestContext.Current.CancellationToken),
            incompatibleAnalyzer.Analyze("I want to record a record.", TestContext.Current.CancellationToken),
        };

        // Assert
        Assert.All(results, result => Assert.Empty(Readings(result.Annotations)));
        var warning = Assert.Single(warnings.Events, e => e.Category == "TextEn.Model");
        Assert.Equal(SpeechDiagnosticLevel.Warning, warning.Level);
        Assert.Equal("Heteronym model unusable (invalid or incompatible file); readings disabled.", warning.Message);
        Assert.DoesNotContain(silent.Events, e => e.Category is "TextEn.Model" or "TextEn.Heteronym");
        Assert.DoesNotContain(warnings.Events, e => e.Category == "TextEn.Heteronym");
        Assert.Single(incompatibleWarnings.Events, e => e.Category == "TextEn.Model");
    }

    /// <summary>Proves cancellation between candidate words and during the last candidate throws without returning a result or reporting any event.</summary>
    /// <param name="cancelAfter">The number of classifications after which the observer cancels.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void EnglishTextAnalyzer_Analyze_Cancellation_ThrowsAndReportsNothing(int cancelAfter)
    {
        // Arrange: three candidate words
        const string text = "I want to record a record, then record it.";
        using var cancellation = new CancellationTokenSource();
        var source = new CountingModelSource(RecordModel.Value);
        var sink = new RecordingDiagnostics();
        var provider = HeteronymFixtureModel.CreateProvider(source, count =>
        {
            if (count == cancelAfter)
            {
                cancellation.Cancel();
            }
        });
        var analyzer = new EnglishTextAnalyzer(new EnglishTextAnalyzerOptions { Diagnostics = sink }, PartOfSpeechAdapter.Shared, null, provider);

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => analyzer.Analyze(text, cancellation.Token));
        Assert.Empty(sink.Events);
    }

    /// <summary>Proves one analyzer shared by 32 concurrent callers gives the same results as a sequential request.</summary>
    [Fact]
    public async Task EnglishTextAnalyzer_Analyze_ConcurrentCallers_GetIdenticalResults()
    {
        // Arrange
        const string text = "I want to record a record. They will record the meeting. This record is old.";
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value));
        var expected = Key(analyzer.Analyze(text, TestContext.Current.CancellationToken).Annotations);

        // Act
        var keys = await Task.WhenAll(Enumerable.Range(0, 32).Select(index => Task.Run(
            () => Key(analyzer.Analyze(text, CancellationToken.None).Annotations),
            TestContext.Current.CancellationToken)));

        // Assert
        Assert.All(keys, key => Assert.Equal(expected, key));
    }

    /// <summary>Proves a request whose heteronym word is in a later sentence builds the context of that sentence only: the readings match the single-sentence results.</summary>
    [Fact]
    public void EnglishTextAnalyzer_Analyze_MultipleSentences_ReadingsMatchSingleSentenceAnalysis()
    {
        // Arrange
        var analyzer = CreateAnalyzer(new CountingModelSource(RecordModel.Value));
        string[] sentences = ["They will record the meeting.", "This record is old."];

        // Act
        var together = Readings(analyzer.Analyze(string.Join(' ', sentences), TestContext.Current.CancellationToken).Annotations);
        var apart = sentences.SelectMany(sentence => Readings(analyzer.Analyze(sentence, TestContext.Current.CancellationToken).Annotations)).ToList();

        // Assert
        Assert.Equal(apart.Select(reading => (reading.Id, reading.ConfidenceText)), together.Select(reading => (reading.Id, reading.ConfidenceText)));
    }

    /// <summary>
    ///     Proves the embedded model reads <i>present</i> after a plural noun and before a preposition as the adjective (a
    ///     listener-flagged sentence with the adjective after a plural noun was read as the verb at 0.92) and <i>resumes</i> after
    ///     a noun subject as the verb (a flagged sentence with <i>resumes</i> after a noun was read as the noun at 0.54), while the
    ///     verb <i>present</i> with an object, the noun <i>resumes</i> after a verb and the base form <i>resume</i> keep their reading.
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="word">The heteronym in it.</param>
    /// <param name="expected">The reading of the word that the sentence must get.</param>
    [Theory]
    [InlineData("The kit removes the stray signals present in many older radios.", "present", "present.adj-noun")]
    [InlineData("[08:46] The service elevator resumes its climb.", "resumes", "resume.verb")]
    [InlineData("The samples present in the lab were tested twice.", "present", "present.adj-noun")]
    [InlineData("Guests present at the wedding signed the book.", "present", "present.adj-noun")]
    [InlineData("The speakers present their results to the board.", "present", "present.verb")]
    [InlineData("The reactor core resumes operation at dawn.", "resumes", "resume.verb")]
    [InlineData("The recruiter reads the resumes in the morning.", "resumes", "resume.noun")]
    [InlineData("The hearing will resume on Tuesday.", "resume", "resume.verb")]
    public void EnglishTextAnalyzer_Analyze_PresentAndResumesAfterANoun_GetTheReadingTheListenerExpected(string text, string word, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf(word, StringComparison.Ordinal);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: the reading is the expected one and the model is more sure of it than of the other
        var reading = Assert.Single(Readings(result.Annotations), annotation => annotation.Start == start);
        Assert.Equal(expected, reading.Id);
        Assert.Equal(word, text.Substring(reading.Start, reading.Length));
        Assert.True(reading.Confidence > 0.5, $"{word}: {reading.Id} at {reading.Confidence}");
    }

    /// <summary>
    ///     Proves the embedded model reads <i>live</i> as the adjective (not recorded) after a copula and "must be" (a listener-flagged
    ///     sentence with <i>must be live</i> was read as the verb at 0.95) while the verb <i>live</i> after a modal and a subject keeps its reading.
    /// </summary>
    /// <param name="text">The sentence.</param>
    /// <param name="expected">The reading of <i>live</i> that the sentence must get.</param>
    [Theory]
    [InlineData("The ceremony must be live; a taped replay does nothing.", "live.adj")]
    [InlineData("Tonight's concert is live from the arena.", "live.adj")]
    [InlineData("The family must live near the school.", "live.verb")]
    public void EnglishTextAnalyzer_Analyze_LiveAfterACopula_GetsTheReadingTheListenerExpected(string text, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf("live", StringComparison.Ordinal);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert
        var reading = Assert.Single(Readings(result.Annotations), annotation => annotation.Start == start);
        Assert.Equal(expected, reading.Id);
    }

    /// <summary>
    ///     Creates an analyzer over a counting model source.
    /// </summary>
    /// <param name="source">The model source.</param>
    /// <param name="options">The options; defaults when null.</param>
    /// <param name="adapter">The part-of-speech adapter; the shared one when null.</param>
    /// <returns>The analyzer.</returns>
    private static EnglishTextAnalyzer CreateAnalyzer(CountingModelSource source, EnglishTextAnalyzerOptions? options = null, PartOfSpeechAdapter? adapter = null) =>
        new(options ?? new EnglishTextAnalyzerOptions(), adapter ?? PartOfSpeechAdapter.Shared, null, HeteronymFixtureModel.CreateProvider(source));

    /// <summary>
    ///     Proves the embedded model reads the past tense <i>read</i> after a subject or an auxiliary in the machine-reviewed sentences (<i>It read in this
    ///     fashion</i>, <i>we had all three read this epistle</i>) and <i>putting</i> as the verb <i>put</i>, not the golf <i>putt</i> (<i>putting to death</i>).
    /// </summary>
    [Theory]
    [InlineData("It read in this fashion:", "read", "read.past")]
    [InlineData("“What a woman—oh, what a woman!” cried the King of Bohemia, when we had all three read this epistle.", "read", "read.past")]
    [InlineData("Oh! he says the king is coming in triumph; that he is dressed in state; that he has just finished putting to death, with his own hand, a thousand chained Israelitish prisoners!", "putting", "put.verb")]
    [InlineData("She was putting the kettle on the stove.", "putting", "put.verb")]
    public void EnglishTextAnalyzer_Analyze_MachineReviewedReadAndPutting_TakeTheRightReading(string text, string word, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf(word, StringComparison.Ordinal);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: one reading on the word, the expected one, and the model is more sure of it than of the other
        var reading = Readings(result.Annotations).Single(annotation => annotation.Start == start);
        Assert.Equal(expected, reading.Id);
        Assert.InRange(reading.Confidence, 0.5, 1.0);
    }

    /// <summary>
    ///     Proves the embedded model reads the part of speech of the words the machine review of modern English flagged: the noun <i>winds</i> after a direction and
    ///     before a number, the noun <i>use</i> in <i>use of</i>, the noun <i>refunds</i> after a modifier, an imperative <i>Document</i>, <i>Reject</i>,
    ///     the verb <i>estimates</i> after a noun subject and the noun <i>estimate</i> after a modifier.
    /// </summary>
    [Theory]
    [InlineData("NW winds 15 to 25 kt after midnight.", "winds", "wind.air")]
    [InlineData("Southeast winds near 10 mph, gusting higher.", "winds", "wind.air")]
    [InlineData("The trail winds along the creek.", "winds", "wind.coil")]
    [InlineData("Wider use of heat pumps is expected.", "use", "use.noun")]
    [InlineData("Customs refunds were paid in June.", "refunds", "refund.noun")]
    [InlineData("Document the retry logic in the readme.", "Document", "document.verb")]
    [InlineData("The panel estimates that eleven cases are linked.", "estimates", "estimate.verb")]
    [InlineData("Submit comments about this burden estimate to the office.", "estimate", "estimate.noun")]
    [InlineData("This parser implements the full grammar.", "implements", "implement.verb")]
    [InlineData("Reject stale tokens before the call.", "Reject", "reject.verb")]
    public void EnglishTextAnalyzer_Analyze_MachineReviewedModernEnglish_TakeTheRightPartOfSpeech(string text, string word, string expected)
    {
        // Arrange
        var analyzer = new EnglishTextAnalyzer();
        var start = text.IndexOf(word, StringComparison.Ordinal);

        // Act
        var result = analyzer.Analyze(text, TestContext.Current.CancellationToken);

        // Assert: one reading on the word, the expected one
        var reading = Readings(result.Annotations).Single(annotation => annotation.Start == start);
        Assert.Equal(expected, reading.Id);
    }

    /// <summary>
    ///     Pairs the reading annotations of a result with their confidence annotations.
    /// </summary>
    /// <param name="annotations">The annotations.</param>
    /// <returns>One entry per reading annotation, in text order.</returns>
    private static List<(int Start, int Length, string Id, string ConfidenceText, double Confidence)> Readings(IReadOnlyList<SegmentAnnotation> annotations)
    {
        var readings = new List<(int, int, string, string, double)>();
        foreach (var annotation in annotations.Where(a => a.Kind == TextEnAnnotations.Reading))
        {
            Assert.True(TextEnAnnotations.TryReadReading(annotation, out var id));
            var confidence = Assert.Single(annotations, other => other.Kind == TextEnAnnotations.ReadingConfidence && other.Start == annotation.Start && other.Length == annotation.Length);
            Assert.True(TextEnAnnotations.TryReadReadingConfidence(confidence, out var value));
            readings.Add((annotation.Start, annotation.Length, id, confidence.Value, value));
        }

        return readings;
    }

    /// <summary>
    ///     Builds a comparable key of annotations.
    /// </summary>
    /// <param name="annotations">The annotations.</param>
    /// <returns>A string equal for equal annotation lists.</returns>
    private static string Key(IReadOnlyList<SegmentAnnotation> annotations) =>
        string.Join(',', annotations.Select(a => $"{a.Start}:{a.Length}:{a.Kind}:{a.Value}"));
}
