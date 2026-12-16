using DemaConsulting.Speech.Text.En.NormalizationSubsystem;
using DemaConsulting.Speech.Text.En.Tests.Fakes;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Unit tests for the numeric groups of the decision table, T-05 (slash), T-06 (colon), T-07 (times and exponents), T-08 (letters after a
///     number), T-13 (month words) and T-15 (currency, percent, measure), and for the readings they call in
///     <see cref="NumericReadings"/> and <see cref="TechnicalReadings"/>.
/// </summary>
public sealed class NumericGroupsTests
{
    /// <summary>Creates a context over the pieces of a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The context, month-first, with the first piece starting a sentence.</returns>
    private static CueContext Create(string text)
    {
        var pieces = SpanClassifier.Classify(text, CancellationToken.None);
        var starts = new bool[pieces.Count];
        starts[0] = true;
        return new CueContext(NormalizationData.Default, text, pieces, starts, DateFieldOrder.MonthFirst);
    }

    /// <summary>Proves rows of the labeled corpus are spoken as labeled, group by group (T-05 to T-08, T-13, T-15 and the phone number reading).</summary>
    /// <param name="text">The input.</param>
    /// <param name="expected">The labeled spoken text.</param>
    [Theory]
    [InlineData("Open 24/7 now.", "Open twenty four seven now.")]
    [InlineData("She wrote 1/2 on the sign.", "She wrote one half on the sign.")]
    [InlineData("I saw 3/4 in the notes.", "I saw three quarters in the notes.")]
    [InlineData("He pointed at 5/8 again.", "He pointed at five eighths again.")]
    [InlineData("The label says 1/100 near the door.", "The label says one hundredth near the door.")]
    [InlineData("Add 1/2 cup of milk.", "Add one half cup of milk.")]
    [InlineData("Wait 3 1/2 hours.", "Wait three and a half hours.")]
    [InlineData("Cut 5 3/4 inches off.", "Cut five and three quarters inches off.")]
    [InlineData("He rated it 5/5 overall.", "He rated it five out of five overall.")]
    [InlineData("Slide 7/12 shows the results.", "Slide seven of twelve shows the results.")]
    [InlineData("Meet on 3/4 at noon.", "Meet on March fourth at noon.")]
    [InlineData("We remember 9/11 every year.", "We remember nine eleven every year.")]
    [InlineData("Her blood pressure was 120/80 mmHg.", "Her blood pressure was one twenty over eighty millimeters of mercury.")]
    [InlineData("The ratio 5/2 equals two and a half.", "The ratio five to two equals two and a half.")]
    [InlineData("The seat cost 2/6 in the old money.", "The seat cost two shillings and sixpence in the old money.")]
    [InlineData("Step 2/5: install the dependencies.", "Step two of five: install the dependencies.")]
    [InlineData("Pi is roughly 22/7, a classic approximation.", "Pi is roughly twenty two over seven, a classic approximation.")]
    [InlineData("She passed 0/5 of the tests.", "She passed zero out of five of the tests.")]
    [InlineData("Disk usage is 31.2/32 GB.", "Disk usage is thirty one point two out of thirty two gigabytes.")]
    [InlineData("The label says 5:30 near the door.", "The label says five thirty near the door.")]
    [InlineData("He pointed at 5:05 again.", "He pointed at five oh five again.")]
    [InlineData("She wrote 5:00 on the sign.", "She wrote five o'clock on the sign.")]
    [InlineData("He pointed at 17:00 again.", "He pointed at seventeen hundred again.")]
    [InlineData("He pointed at 00:00 again.", "He pointed at midnight again.")]
    [InlineData("He pointed at 25:99 again.", "He pointed at twenty five colon ninety nine again.")]
    [InlineData("I saw 5:30 pm in the notes.", "I saw five thirty P M in the notes.")]
    [InlineData("The label says 5:30pm near the door.", "The label says five thirty P M near the door.")]
    [InlineData("She wrote 5:30 p.m.", "She wrote five thirty P M.")]
    [InlineData("The runner finished in 5:30:15 flat.", "The runner finished in five hours, thirty minutes and fifteen seconds flat.")]
    [InlineData("The label says 5:30:15 near the door.", "The label says five thirty and fifteen seconds near the door.")]
    [InlineData("The ratio was 3:2 in the end.", "The ratio was three to two in the end.")]
    [InlineData("The screen has a 16:9 aspect ratio.", "The screen has a sixteen by nine aspect ratio.")]
    [InlineData("John 3:16 is a famous verse.", "John three sixteen is a famous verse.")]
    [InlineData("He won the set 6:4 in under an hour.", "He won the set six to four in under an hour.")]
    [InlineData("Convert 18:03Z to local time.", "Convert eighteen oh three Zulu to local time.")]
    [InlineData("Draw a 5x5 grid.", "Draw a five by five grid.")]
    [InlineData("Set the display to 1920x1080 now.", "Set the display to nineteen twenty by ten eighty now.")]
    [InlineData("Cut a 2 x 4 board.", "Cut a two by four board.")]
    [InlineData("It runs at 2x speed.", "It runs at two times speed.")]
    [InlineData("The value 1e5 is large.", "The value one times ten to the fifth is large.")]
    [InlineData("The rate is 3e-4 today.", "The rate is three times ten to the minus fourth today.")]
    [InlineData("Set the limit to 2^10 now.", "Set the limit to two to the tenth now.")]
    [InlineData("The pit is 4m x 5m x 2m deep.", "The pit is four meters by five meters by two meters deep.")]
    [InlineData("He pointed at 5 m x 5 m x 5 m.", "He pointed at five meters by five meters by five meters.")]
    [InlineData("Pack 10 apples x 3 today.", "Pack ten apples times three today.")]
    [InlineData("Light travels 3 \u00D7 10^8 meters.", "Light travels three times ten to the eighth meters.")]
    [InlineData("The wall is 10m high.", "The wall is ten meters high.")]
    [InlineData("The cliff was a 10m drop.", "The cliff was a ten meter drop.")]
    [InlineData("The city has 10m people and 3M users.", "The city has ten million people and three million users.")]
    [InlineData("Rest after 10m, then go on.", "Rest after ten minutes, then go on.")]
    [InlineData("Wait 5s before you retry.", "Wait five seconds before you retry.")]
    [InlineData("Music in the 90s was loud.", "Music in the nineties was loud.")]
    [InlineData("Music of the 1990s was loud.", "Music of the nineteen nineties was loud.")]
    [InlineData("She wrote 5s on the sign.", "She wrote fives on the sign.")]
    [InlineData("He ran the 10K yesterday.", "He ran the ten K yesterday.")]
    [InlineData("She saved 3k for the trip.", "She saved three thousand for the trip.")]
    [InlineData("The repository has 1.5k stars.", "The repository has fifteen hundred stars.")]
    [InlineData("Seat 12B is mine.", "Seat twelve B is mine.")]
    [InlineData("The 3d printer jammed again.", "The three D printer jammed again.")]
    [InlineData("Uptime is 1d 4h 2m now.", "Uptime is one day, four hours and two minutes now.")]
    [InlineData("The temperature hit 72\u00B0F today.", "The temperature hit seventy two degrees Fahrenheit today.")]
    [InlineData("Add 5kg of flour.", "Add five kilograms of flour.")]
    [InlineData("I saw 1,000th in the notes.", "I saw one thousandth in the notes.")]
    [InlineData("I saw May 5 in the notes.", "I saw May fifth in the notes.")]
    [InlineData("I saw may 5 in the notes.", "I saw May fifth in the notes.")]
    [InlineData("Description: Shipped to Depot-12 1998.", "Description: Shipped to Depot twelve nineteen ninety eight.")]
    [InlineData("Shipped to Depot-12 1998 by train.", "Shipped to Depot twelve nineteen ninety eight by train.")]
    [InlineData("Moved to Area-51 1993 and Sector-7 2001.", "Moved to Area fifty one nineteen ninety three and Sector seven two thousand one.")]
    [InlineData("Moved to Paris 1993.", "Moved to Paris nineteen ninety three.")]
    [InlineData("We met in 2024.", "We met in twenty twenty four.")]
    [InlineData("In 1999.", "In nineteen ninety nine.")]
    [InlineData("Moved to the site 1993.", "Moved to the site one thousand nine hundred ninety three.")]
    [InlineData("Incident 1993.", "Incident one thousand nine hundred ninety three.")]
    [InlineData("Shipped to Depot-12 1998 people.", "Shipped to Depot twelve one thousand nine hundred ninety eight people.")]
    [InlineData("Moved to SCP-3966 1993.", "Moved to S C P three nine six six one thousand nine hundred ninety three.")]
    [InlineData("Moved to B-12 1993.", "Moved to B twelve one thousand nine hundred ninety three.")]
    [InlineData("They left on 15 may 2027 for good.", "They left on the fifteenth of May twenty twenty seven for good.")]
    [InlineData("It may 5th be a problem.", "It May fifth be a problem.")]
    [InlineData("No fewer than 3 may enter at any time.", "No fewer than three may enter at any time.")]
    [InlineData("The 3rd may be wrong.", "The third may be wrong.")]
    [InlineData("They left on 3rd may 2027.", "They left on the third of May twenty twenty seven.")]
    [InlineData("Come on May 3, or march 3, or MAY 3.", "Come on May third, or March third, or May third.")]
    [InlineData("Come on 3 May or 3 MAY or 3 march.", "Come on the third of May or the third of May or the third of March.")]
    [InlineData("The 3 may be wrong, and 5 p.m. may be late.", "The three may be wrong, and five P M may be late.")]
    [InlineData("I saw 15 March in the notes.", "I saw the fifteenth of March in the notes.")]
    [InlineData("He pointed at Dec 25 2024 again.", "He pointed at December twenty fifth twenty twenty four again.")]
    [InlineData("May 5 people came to see it.", "May, five people came to see it.")]
    [InlineData("We flew on 5th January at noon.", "We flew on the fifth of January at noon.")]
    [InlineData("Page May 45 is torn.", "Page May forty five is torn.")]
    [InlineData("The label says $5 near the door.", "The label says five dollars near the door.")]
    [InlineData("I saw $1 in the notes.", "I saw one dollar in the notes.")]
    [InlineData("She wrote $5.50 on the sign.", "She wrote five dollars and fifty cents on the sign.")]
    [InlineData("I saw $0.99 in the notes.", "I saw ninety nine cents in the notes.")]
    [InlineData("I saw \u20AC5.50 in the notes.", "I saw five euros fifty in the notes.")]
    [InlineData("She wrote \u00A33 on the sign.", "She wrote three pounds on the sign.")]
    [InlineData("She wrote \u00A5500 on the sign.", "She wrote five hundred yen on the sign.")]
    [InlineData("She wrote -$5 on the sign.", "She wrote minus five dollars on the sign.")]
    [InlineData("She wrote $5 million on the sign.", "She wrote five million dollars on the sign.")]
    [InlineData("She wrote $5M on the sign.", "She wrote five million dollars on the sign.")]
    [InlineData("I saw $10k in the notes.", "I saw ten thousand dollars in the notes.")]
    [InlineData("The label says 5 USD near the door.", "The label says five dollars near the door.")]
    [InlineData("He pointed at 5.50 EUR again.", "He pointed at five euros fifty again.")]
    [InlineData("He pointed at 5\u20AC again.", "He pointed at five euros again.")]
    [InlineData("Pay $1,234.50 now.", "Pay one thousand two hundred thirty four dollars and fifty cents now.")]
    [InlineData("Costs run $5-10 per person.", "Costs run five to ten dollars per person.")]
    [InlineData("I saw 50% in the notes.", "I saw fifty percent in the notes.")]
    [InlineData("He pointed at 50 % again.", "He pointed at fifty percent again.")]
    [InlineData("Allow 5-10% for waste.", "Allow five to ten percent for waste.")]
    [InlineData("Compute 10 % 3 to get the remainder.", "Compute ten modulo three to get the remainder.")]
    [InlineData("The limit is 5 kg.", "The limit is five kilograms.")]
    [InlineData("Wait 5 s and try again.", "Wait five seconds and try again.")]
    [InlineData("Add 3.5 kg of sugar.", "Add three point five kilograms of sugar.")]
    [InlineData("Take a 10 km walk.", "Take a ten kilometer walk.")]
    [InlineData("He earned 5% on the $5,000 deposit.", "He earned five percent on the five thousand dollar deposit.")]
    [InlineData("Our team finished 100th in the race.", "Our team finished one hundredth in the race.")]
    [InlineData("She finished 3RD in the heat.", "She finished third in the heat.")]
    [InlineData("25 people came.", "Twenty five people came.")]
    [InlineData("Call +1 234 567 8901 now.", "Call plus one, two three four, five six seven, eight nine oh one now.")]
    [InlineData("Call 1 800-555-0147 now.", "Call one eight hundred, five five five, oh one four seven now.")]
    [InlineData("Dial 234 567 8901 now.", "Dial two three four, five six seven, eight nine oh one now.")]
    [InlineData("Call (234) 567-8901 now.", "Call two three four, five six seven, eight nine oh one now.")]
    [InlineData("Call (234)-567-8901 now.", "Call two three four, five six seven, eight nine oh one now.")]
    [InlineData("Call 1-(234)-567-8901 now.", "Call one, two three four, five six seven, eight nine oh one now.")]
    [InlineData("Call +33 1 23 45 67 89 now.", "Call plus three three, one, two three, four five, six seven, eight nine now.")]
    [InlineData("She wrote Jan. 5, 2024 on the sign.", "She wrote January fifth, twenty twenty four on the sign.")]
    [InlineData("He pointed at 3 \u00BD again.", "He pointed at three and a half again.")]
    [InlineData("The board is 5\u00BD feet long.", "The board is five and a half feet long.")]
    [InlineData("Add \u00BD cup of milk.", "Add one half of a cup of milk.")]
    [InlineData("The gap is \u215B inch wide.", "The gap is one eighth inch wide.")]
    [InlineData("Use \u00BD-inch plywood for the shelf.", "Use one half inch plywood for the shelf.")]
    [InlineData("Pay $5 USD at the door.", "Pay five dollars at the door.")]
    [InlineData("Tolls run $5 to $10 on that road.", "Tolls run five to ten dollars on that road.")]
    [InlineData("Billing is $25/hr for consulting.", "Billing is twenty five dollars per hour for consulting.")]
    [InlineData("Estimates run $15-20 million for the project.", "Estimates run fifteen to twenty million dollars for the project.")]
    [InlineData("They raised 5 million USD last year.", "They raised five million dollars last year.")]
    [InlineData("The baby is 6 mos. old and weighs 18 lbs.", "The baby is six months old and weighs eighteen pounds.")]
    [InlineData("The trip takes 2 h 15 min by train.", "The trip takes two hours and fifteen minutes by train.")]
    [InlineData("Loads of 10-20kg are fine.", "Loads of ten to twenty kilograms are fine.")]
    [InlineData("Output improved 10-20x on the new chip.", "Output improved ten to twenty times on the new chip.")]
    [InlineData("Print 1,234\u20135,678 copies.", "Print one thousand two hundred thirty four to five thousand six hundred seventy eight copies.")]
    [InlineData("Use 5.5\u20136.5 cups of flour.", "Use five point five to six point five cups of flour.")]
    [InlineData("Between 1,000-2,000 people attended.", "Between one thousand and two thousand people attended.")]
    [InlineData("She carried a 2.5-kg bag.", "She carried a two point five kilogram bag.")]
    [InlineData("Try 1.2.3-alpha first.", "Try one point two point three alpha first.")]
    [InlineData("He was born in '90 in a small town.", "He was born in ninety in a small town.")]
    [InlineData("In '05 she graduated and moved to Boston.", "In oh five she graduated and moved to Boston.")]
    [InlineData("The area grows as x^2 for small x.", "The area grows as x squared for small x.")]
    [InlineData("Use 10^-3 as the scale.", "Use ten to the minus third as the scale.")]
    [InlineData("The area is 5\u00B2 units.", "The area is five squared units.")]
    [InlineData("Seawater salinity is about 35\u2030.", "Seawater salinity is about thirty five per mille.")]
    [InlineData("Pages 1 - 2 are blank.", "Pages one through two are blank.")]
    [InlineData("Add 5 - 10 drops of oil.", "Add five to ten drops of oil.")]
    [InlineData("Compute 9 - 5 first.", "Compute nine minus five first.")]
    [InlineData("He lived in 1849\u2014a city boomed.", "He lived in eighteen forty nine\u2014a city boomed.")]
    [InlineData("The service listens on 192.168.1.10:8080.", "The service listens on one nine two dot one six eight dot one dot ten colon eighty eighty.")]
    [InlineData("He said \"5\" and left.", "He said \"five\" and left.")]
    [InlineData("Use 3\" screws and 6' boards.", "Use three inch screws and six foot boards.")]
    [InlineData("The screen is 15\".", "The screen is fifteen inches.")]
    [InlineData("The gap is 1\" wide.", "The gap is one inch wide.")]
    [InlineData("He wrote 4,500\u2014not 5,400\u2014on the form.", "He wrote four thousand five hundred\u2014not five thousand four hundred\u2014on the form.")]
    [InlineData("Take one half (1/2) here.", "Take one half  here.")]
    [InlineData("We saw 3 (three) boys outside.", "We saw three  boys outside.")]
    [InlineData("It cost 7s. 6d. at the stall.", "It cost seven shillings and sixpence at the stall.")]
    [InlineData("The fee was \u00A34 5s. per term.", "The fee was four pounds five shillings per term.")]
    [InlineData("A pint cost 3d. back then.", "A pint cost threepence back then.")]
    [InlineData("It reached 32\u00B0 F., then fell.", "It reached thirty two degrees Fahrenheit, then fell.")]
    [InlineData("Tilt it 5\u00B0 to 10\u00B0 forward.", "Tilt it five to ten degrees forward.")]
    [InlineData("The invoice listed CAD 5 for shipping.", "The invoice listed  five Canadian dollars for shipping.")]
    [InlineData("The price is US$5 per unit.", "The price is five dollars per unit.")]
    [InlineData("She paid Rs 500 for it.", "She paid  five hundred rupees for it.")]
    [InlineData("Her balance showed $-5 after the charge.", "Her balance showed minus five dollars after the charge.")]
    [InlineData("A single 1\u00A2 coin rolled under the couch.", "A single one cent coin rolled under the couch.")]
    [InlineData("The 5 kg isn't heavy.", "The five kilograms isn't heavy.")]
    [InlineData("Allow 5%-10% for waste.", "Allow five to ten percent for waste.")]
    [InlineData("The log lists 12,34 events.", "The log lists twelve comma thirty four events.")]
    [InlineData("The label says 12,34,567 near the door.", "The label says twelve comma thirty four comma five hundred sixty seven near the door.")]
    [InlineData("Rows 7,8,9 are blank.", "Rows seven, eight, nine are blank.")]
    [InlineData("She wrote 50\u00A0% on the sign.", "She wrote fifty\u00A0percent on the sign.")] // A5': a span never holds white space, so the no-break space between the number and the percent sign stays as written
    [InlineData("He pointed at 5\u00A0kg again.", "He pointed at five\u00A0kilograms again.")] // A5': the no-break space between the number and the unit stays as written
    [InlineData("I saw 5\u00A0pm in the notes.", "I saw five\u00A0P M in the notes.")] // A5': the no-break space between the hour and the meridiem stays as written
    [InlineData("Single admission .50", "Single admission zero point five zero")]
    [InlineData("Open 5\u20136pm on weekdays.", "Open five to six P M on weekdays.")]
    [InlineData("Try 1\u20132D views of the scene.", "Try one to two D views of the scene.")]
    [InlineData("September\u2013November precipitation rose.", "September to November precipitation rose.")]
    [InlineData("During March\u2013April 2023 it rained.", "During March to April twenty twenty three it rained.")]
    [InlineData("The dam is 4 m upstream.", "The dam is four meters upstream.")]
    [InlineData("A 10 m long and 4 m wide room", "A ten meters long and four meters wide room")]
    [InlineData("He pointed at 1050 AM again.", "He pointed at ten fifty A M again.")]
    [InlineData("The study (1999) was small but careful.", "The study (nineteen ninety nine) was small but careful.")]
    [InlineData("The FY2027 plan ships in June.", "The F Y twenty twenty seven plan ships in June.")]
    [InlineData("Go to Rm. 304 and ask for Dana.", "Go to Room three oh four and ask for Dana.")]
    [InlineData("H.R. 1234 passed the House.", "H R twelve thirty four passed the House.")]
    [InlineData("The code 123-45-6789 is private.", "The code one two three, four five, six seven eight nine is private.")]
    [InlineData("1 Cor. 13:4 defines love.", "First Corinthians thirteen four defines love.")]
    [InlineData("She finished the marathon in 3:05:33.", "She finished the marathon in three hours, five minutes and thirty three seconds.")]
    [InlineData("Rated 4.5+ by most users.", "Rated four point five plus by most users.")]
    public void NumericGroups_Normalize_CorpusRows_AreSpokenAsLabeled(string text, string expected)
    {
        // Act
        var spoken = NormalizationHarness.NormalizeWith(TextNormalizer.Default, text).ApplySpokenForms();

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>
    ///     Proves a number restated in brackets is spoken once also when an opening bracket or quote stands before the spoken form (I-06, T-12.5):
    ///     <c>(fifty (50) centimeter thickness)</c> is no "fifty fifty", and a word that is no restatement (<c>the (50)</c>) keeps its number. The spaces
    ///     that the dropped brackets leave are collapsed.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The spoken text with single spaces.</param>
    [Theory]
    [InlineData("It is kept in a room constructed of cement (fifty (50) centimeter thickness), with a cage.", "It is kept in a room constructed of cement (fifty centimeter thickness), with a cage.")]
    [InlineData("Use (fifty (50) cm), [fifty (50) cm] and \"fifty (50) cm\".", "Use (fifty centimeters), [fifty centimeters] and \"fifty centimeters\".")]
    [InlineData("Use the fifty (50) cm and a fifty (50) cm slab.", "Use the fifty centimeters and a fifty centimeters slab.")]
    [InlineData("It has (the (50) item) inside.", "It has (the (fifty) item) inside.")]
    [InlineData("We have one (1) light and three (3) boys and half (1/2) a cup.", "We have one light and three boys and half a cup.")]
    [InlineData("(One (1) is read once.", "(One is read once.")]
    public void NumericGroups_Normalize_RestatedNumberAfterAnOpeningMark_IsSpokenOnce(string text, string expected)
    {
        // Act
        var spoken = NormalizationHarness.NormalizeWith(TextNormalizer.Default, text).ApplySpokenForms();

        // Assert
        Assert.Equal(expected, string.Join(' ', spoken.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>Proves the rule that decided and the idea that produced the words are recorded for each group.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the piece decided.</param>
    /// <param name="rule">The expected rule id.</param>
    /// <param name="idea">The expected idea id.</param>
    /// <param name="pieces">The expected number of pieces the reading covers.</param>
    [Theory]
    [InlineData("Meet on 3/4 at noon.", 2, "T-05.3", "I-25", 1)]
    [InlineData("Slide 7/12 shows", 1, "T-05.5", "I-37", 1)]
    [InlineData("We remember 9/11 every year.", 2, "T-05.9", "I-37", 1)]
    [InlineData("Pi is roughly 22/7.", 3, "T-05.default", "I-33", 1)]
    [InlineData("at 5:30", 1, "T-06.4", "I-26", 1)]
    [InlineData("at 5:30 pm", 1, "T-06.4", "I-26", 2)]
    [InlineData("The ratio was 3:2", 3, "T-06.2", "I-35", 1)]
    [InlineData("5x5 grid", 0, "T-07.8", "I-35", 1)]
    [InlineData("1e5", 0, "T-07.7", "I-44", 1)]
    [InlineData("10m people", 0, "T-08.5", "I-32", 1)]
    [InlineData("Wait 5s", 1, "T-08.6", "I-31", 1)]
    [InlineData("May 5", 0, "T-13.3", "I-25", 2)]
    [InlineData("May 5 people", 0, "T-13.1", "I-13", 1)]
    [InlineData("5 Jan", 0, "T-13.3", "I-25", 2)]
    [InlineData("$5.50", 0, "T-15.2", "I-29", 1)]
    [InlineData("$5 million", 0, "T-15.6", "I-32", 2)]
    [InlineData("50%", 0, "T-15.4", "I-30", 1)]
    [InlineData("5 km", 0, "T-15.5", "I-31", 2)]
    [InlineData("5 USD", 0, "T-15.2", "I-29", 2)]
    [InlineData("12", 0, "T-15.default", "I-43", 1)]
    [InlineData("3rd", 0, "T-15.default", "I-40", 1)]
    public void NumericGroups_Decide_Reading_RecordsTheRuleTheIdeaAndThePiecesCovered(string text, int index, string rule, string idea, int pieces)
    {
        // Act
        var reading = DecisionTable.Decide(Create(text), index);

        // Assert
        Assert.Equal(rule, reading.RuleId);
        Assert.Equal(idea, reading.IdeaId);
        Assert.Equal(pieces, reading.Pieces);
        Assert.True(reading.Changes);
    }

    /// <summary>Proves a number with a decimal and a currency code splits the money words around the currency name, and each span stays in its own piece.</summary>
    [Fact]
    public void NumericGroups_Decide_DecimalBeforeCurrencyCode_SplitsTheMoneyWordsAroundTheName()
    {
        // Act
        var reading = DecisionTable.Decide(Create("5.50 EUR"), 0);

        // Assert
        Assert.Equal(2, reading.Pieces);
        Assert.Equal(["five", "euros fifty"], reading.Spans!.Select(span => span.Spoken));
        Assert.Equal([0, 5], reading.Spans!.Select(span => span.Start));
    }

    /// <summary>Proves the routing of the pieces that only their neighbors decide: a day before a month, a times sign between numbers, a sign before a currency sign.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="expected">The group number.</param>
    [Theory]
    [InlineData("5 Jan", 0, 13)]
    [InlineData("15th March", 0, 13)]
    [InlineData("32 March", 0, 15)]
    [InlineData("MAY 5", 0, 13)]
    [InlineData("may 5", 0, 13)]
    [InlineData("3 may", 0, 15)]
    [InlineData("march 3", 0, 13)]
    [InlineData("5 m x 5 m", 2, 7)]
    [InlineData("3 \u00D7 4", 1, 7)]
    [InlineData("a x b", 1, 10)]
    [InlineData("10x", 0, 7)]
    [InlineData("-$5", 0, 15)]
    [InlineData("\u00A3 4", 0, 15)]
    [InlineData("5$", 0, 15)]
    [InlineData("100%", 0, 15)]
    public void NumericGroups_GroupOf_NeighborDependentPiece_IsRoutedToItsGroup(string text, int index, int expected)
    {
        // Act
        var group = DecisionTable.GroupOf(Create(text), index);

        // Assert
        Assert.Equal(expected, group);
    }

    /// <summary>Proves fractions are named by the list of denominators, a zero numerator and a large denominator are named, and the rest say "over".</summary>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("3", "4", "three quarters")]
    [InlineData("1", "2", "one half")]
    [InlineData("0", "5", "zero fifths")]
    [InlineData("22", "7", "twenty two over seven")]
    [InlineData("63", "64", "sixty three sixty fourths")]
    [InlineData("37", "100", "thirty seven hundredths")]
    [InlineData("5", "0", "five over zero")]
    [InlineData("01", "2", "zero one over two")]
    [InlineData("123", "456", "one hundred twenty three over four hundred fifty six")]
    public void NumericReadings_Fraction_NamesTheDenominatorOrSaysOver(string numerator, string denominator, string expected)
    {
        // Act
        var spoken = NumericReadings.Fraction(numerator, denominator, NormalizationData.Default);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves money: dollars and cents, a sub-unit sum, the short pound form, yen with a decimal and more than two decimals.</summary>
    /// <param name="sign">The currency sign.</param>
    /// <param name="whole">The whole digits.</param>
    /// <param name="fraction">The digits after the decimal mark.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("$", "5", "5", "five dollars and fifty cents")]
    [InlineData("$", "5", "123", "five point one two three dollars")]
    [InlineData("\u00A3", "0", "01", "one penny")]
    [InlineData("\u00A3", "1", "01", "one pound oh one")]
    [InlineData("\u00A5", "1", "00", "one point zero zero yen")]
    [InlineData("\u20AC", "5", "", "five euros")]
    public void NumericReadings_Money_SpeaksTheAmountAndTheCurrency(string sign, string whole, string fraction, string expected)
    {
        // Arrange
        Assert.True(NormalizationData.Default.TryGetCurrency(sign, out var currency));

        // Act
        var spoken = NumericReadings.Money(currency, whole, fraction);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves a magnitude: a thousand in hundreds from 1100 to 9999, thousands otherwise, and a decimal before a million.</summary>
    /// <param name="whole">The whole digits.</param>
    /// <param name="fraction">The digits after the decimal mark.</param>
    /// <param name="word">The magnitude word.</param>
    /// <param name="expected">The words.</param>
    [Theory]
    [InlineData("10", "", "thousand", "ten thousand")]
    [InlineData("1", "5", "thousand", "fifteen hundred")]
    [InlineData("1", "25", "thousand", "twelve hundred fifty")]
    [InlineData("120", "", "thousand", "one hundred twenty thousand")]
    [InlineData("1000", "", "thousand", "one million")]
    [InlineData("2", "7", "million", "two point seven million")]
    [InlineData("5", "", "billion", "five billion")]
    public void NumericReadings_Magnitude_SpeaksTheNumberAndTheMagnitude(string whole, string fraction, string word, string expected)
    {
        // Act
        var spoken = NumericReadings.Magnitude(whole, fraction, word);

        // Assert
        Assert.Equal(expected, spoken);
    }

    /// <summary>Proves times of day and durations: midnight, o'clock, hundred, seconds that are dropped when zero, counted units.</summary>
    [Fact]
    public void NumericReadings_ClockAndDuration_SpeakTimesAndCountedUnits()
    {
        // Act / Assert
        Assert.Equal("five thirty", NumericReadings.Clock("5", "30"));
        Assert.Equal("seven o'clock", NumericReadings.Clock("07", "00"));
        Assert.Equal("seventeen hundred", NumericReadings.Clock("17", "00"));
        Assert.Equal("midnight", NumericReadings.Clock("00", "00"));
        Assert.Equal("five thirty and fifteen seconds", NumericReadings.Clock("5", "30", "15"));
        Assert.Equal("twelve o'clock", NumericReadings.Clock("12", "00", "00"));
        Assert.Equal("five hours, thirty minutes and fifteen seconds", NumericReadings.Duration("5", "30", "15"));
        Assert.Equal("three minutes and forty two seconds", NumericReadings.Duration("00", "03", "42"));
        Assert.Equal("one hour and one second", NumericReadings.Duration("1", "00", "01"));
        Assert.Equal("zero seconds", NumericReadings.Duration("0", "00", "00"));
    }

    /// <summary>Proves powers, scientific notation, size sides, plural numbers and amounts.</summary>
    [Fact]
    public void NumericReadings_PowersPluralsAndAmounts_SpeakNumbersAsWritten()
    {
        // Act / Assert
        Assert.Equal("two squared", NumericReadings.Power("2", "2"));
        Assert.Equal("two cubed", NumericReadings.Power("2", "3"));
        Assert.Equal("ten to the one hundredth", NumericReadings.Power("10", "100"));
        Assert.Equal("three times ten to the minus fourth", NumericReadings.Scientific("3", "-4"));
        Assert.Equal("one point five times ten to the tenth", NumericReadings.Scientific("1.5", "10"));
        Assert.Equal("nineteen twenty", NumericReadings.Side("1920"));
        Assert.Equal("five", NumericReadings.Side("5"));
        Assert.Equal(["fives", "nineties", "nineteen nineties", "two thousands", "zero zeros"], new[] { "5", "90", "1990", "2000", "00" }.Select(NumericReadings.PluralNumber));
        Assert.Equal("one thousand two hundred thirty four point five zero", NumericReadings.Amount("1,234.50"));
        Assert.Equal("zero point five", NumericReadings.Amount(".5"));
        Assert.Equal("zero zero seven", NumericReadings.Amount("007"));
    }

    /// <summary>Proves the phone number reading takes a whole number written in several pieces, one span per whitespace-free chunk, and rejects what is no phone number.</summary>
    [Fact]
    public void TechnicalReadings_TryPhone_SeveralPieces_ReadsOneSpanPerChunk()
    {
        // Arrange
        var cue = Create("Call +1 234 567 8901 now and 5 apples 3 times.");

        // Act
        var found = TechnicalReadings.TryPhone(cue, 1, out var reading);
        var notPhone = TechnicalReadings.TryPhone(cue, 7, out _);
        var plusOnly = TechnicalReadings.TryPhone(Create("+5 10 15 20"), 0, out _);

        // Assert
        Assert.True(found);
        Assert.Equal(4, reading.Pieces);
        Assert.Equal(["plus one,", "two three four,", "five six seven,", "eight nine oh one"], reading.Spans!.Select(span => span.Spoken));
        Assert.Equal("I-21", reading.IdeaId);
        Assert.False(notPhone);
        Assert.False(plusOnly);
        Assert.Throws<ArgumentNullException>(() => TechnicalReadings.TryPhone(null!, 0, out _));
    }
}
