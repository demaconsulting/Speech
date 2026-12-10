namespace DemaConsulting.Speech.Text.En.HeteronymSubsystem;

/// <summary>
///     The kind of evidence one <see cref="FeatureContribution"/> of an explanation stands for.
/// </summary>
internal enum ContributionKind : byte
{
    /// <summary>The per-word weight of a named concept of the <see cref="ConceptCatalog"/>.</summary>
    Concept = 0,

    /// <summary>The shared prior weight that the candidate's reading role has for a named concept.</summary>
    SharedConcept = 1,

    /// <summary>The per-word weight of a part-of-speech feature of the target or its neighbors.</summary>
    Pos = 2,

    /// <summary>The per-word weight of a feature of the shape of the context (closed classes, distances, position, punctuation, shapes, endings).</summary>
    Structure = 3,

    /// <summary>The per-word weight of a feature of particular words (the target's form, the words, bigrams and the bag of content words).</summary>
    Lexical = 4,

    /// <summary>The per-word bias of the candidate.</summary>
    Bias = 5,

    /// <summary>A curated grammatical or lexical cue, a fixed prior that is not learned.</summary>
    Cue = 6,
}

/// <summary>
///     The curated cues that add a fixed prior to the score of a candidate, identified without a name so the scoring path
///     allocates nothing; <see cref="HeteronymClassifier.Explain"/> turns them into names.
/// </summary>
internal enum HeteronymCue : byte
{
    /// <summary>The adjective cue (a degree adverb before, or coordination with another adjective).</summary>
    Adjective = 0,

    /// <summary>The noun-form cue (only one candidate can be a noun of the form).</summary>
    NounForm = 1,

    /// <summary>The past-time cue (<i>yesterday</i>, <i>last night</i>).</summary>
    PastTime = 2,

    /// <summary>The auxiliary cue (a subject-like word before an auxiliary).</summary>
    Auxiliary = 3,

    /// <summary>The postnominal adjective cue (<i>everyone present</i>).</summary>
    Postnominal = 4,

    /// <summary>The unit-modifier cue (<i>Mobile Task Force</i>).</summary>
    UnitModifier = 5,

    /// <summary>The context cue of a reading (cue words near the target, or the structure of the clause).</summary>
    Context = 6,

    /// <summary>The fronted base-form cue (<i>read as I might</i>).</summary>
    FrontedBaseForm = 7,

    /// <summary>The past-narrative cue (a zero-marked past in a past narration).</summary>
    PastNarrative = 8,
}

/// <summary>
///     Receives every term that adds to a candidate's score while the classifier scores it, so an explanation can name
///     the terms and the classification itself pays nothing for them.
/// </summary>
/// <remarks>
///     The scoring methods are generic over the sink and the classifier passes <see cref="NoContributionSink"/>, an empty
///     struct, so the call is specialized away. A struct sink must reach its state through a reference.
/// </remarks>
internal interface IContributionSink
{
    /// <summary>
    ///     Observes one non-zero weight that the model adds to a candidate.
    /// </summary>
    /// <param name="featureIndex">The index of the feature in the buffer the extractor wrote (the feature's identity is the one the extractor's observer reported at that index).</param>
    /// <param name="candidate">The index of the candidate among the form's candidates.</param>
    /// <param name="shared">Whether the weight is the shared prior of the candidate's role (otherwise the per-word weight).</param>
    /// <param name="weight">The integer weight added.</param>
    void ModelWeight(int featureIndex, int candidate, bool shared, int weight);

    /// <summary>
    ///     Observes one curated cue that adds to a candidate.
    /// </summary>
    /// <param name="candidate">The index of the candidate among the form's candidates.</param>
    /// <param name="cue">The cue.</param>
    /// <param name="score">The integer score added.</param>
    void Cue(int candidate, HeteronymCue cue, int score);
}

/// <summary>
///     The sink that observes nothing; classification uses it and the calls cost nothing.
/// </summary>
internal readonly struct NoContributionSink : IContributionSink
{
    /// <inheritdoc/>
    public void ModelWeight(int featureIndex, int candidate, bool shared, int weight)
    {
    }

    /// <inheritdoc/>
    public void Cue(int candidate, HeteronymCue cue, int score)
    {
    }
}

/// <summary>
///     One named, additive term of a candidate's score.
/// </summary>
/// <param name="Kind">The kind of evidence.</param>
/// <param name="Name">A human-readable name, such as <c>word[-1]=the</c>, <c>target tag VERB (conf 3)</c> or <c>cue: adjective</c>.</param>
/// <param name="ReadingIndex">The table index of the candidate reading in the <see cref="ReadingInventory"/>.</param>
/// <param name="Score">The integer score the term adds to the candidate; never 0.</param>
/// <param name="LogOdds">The term in log-odds on the model's calibrated scale: <paramref name="Score"/> divided by the model's scale times its temperature.</param>
internal readonly record struct FeatureContribution(ContributionKind Kind, string Name, int ReadingIndex, int Score, double LogOdds);

/// <summary>
///     One term of the margin between the winner and the runner-up: what that feature gave the winner over the runner-up.
/// </summary>
/// <param name="Kind">The kind of evidence, or <see langword="null"/> for the combined remainder named <see cref="HeteronymExplanation.OtherName"/>.</param>
/// <param name="Name">The name of the feature, as in <see cref="FeatureContribution.Name"/>.</param>
/// <param name="Score">The winner's integer score for the feature minus the runner-up's; positive favors the winner.</param>
internal readonly record struct MarginTerm(ContributionKind? Kind, string Name, int Score);

/// <summary>
///     The score of one candidate reading and every named term it is made of.
/// </summary>
/// <param name="ReadingIndex">The table index of the reading in the <see cref="ReadingInventory"/>.</param>
/// <param name="ReadingId">The reading id.</param>
/// <param name="Score">The integer total score, exactly the sum of the <paramref name="Contributions"/> scores.</param>
/// <param name="Probability">The calibrated softmax probability of the reading among the candidates, from 0 to 1.</param>
/// <param name="Contributions">The non-zero terms, largest absolute score first (ties by kind, then name); never null.</param>
internal sealed record CandidateExplanation(int ReadingIndex, string ReadingId, int Score, double Probability, IReadOnlyList<FeatureContribution> Contributions);

/// <summary>
///     Why the classifier chose a reading: for every candidate, its integer score as an exact sum of named terms.
/// </summary>
/// <remarks>
///     <para>
///     The explanation is a faithful copy of the decision, not an approximation: the chosen reading, the runner-up and the
///     confidence are the ones <see cref="HeteronymClassifier.Classify"/> returns for the same input, and the scores of the
///     candidates are the integers it compares. An instance is immutable.
///     </para>
///     <para>
///     A form with one candidate is not ambiguous and the model never scores it: the explanation then has that one
///     candidate with score 0 and no terms, the confidence is 1, there is no runner-up and the margin is 0.
///     </para>
/// </remarks>
/// <param name="ReadingIndex">The table index of the chosen reading.</param>
/// <param name="ReadingId">The id of the chosen reading.</param>
/// <param name="Confidence">The calibrated confidence of the choice, from 0 to 1.</param>
/// <param name="RunnerUpIndex">The table index of the runner-up reading, or -1 when the form has only one candidate.</param>
/// <param name="Margin">The winner's total score minus the runner-up's; 0 or more, and 0 only for a tie (which the first candidate wins) or a single candidate.</param>
/// <param name="ScoreScale">The model's scale times its temperature: the integer score that is one unit of log-odds.</param>
/// <param name="Candidates">The explanation of every candidate, in the order of the inventory's candidates for the form.</param>
internal sealed record HeteronymExplanation(
    int ReadingIndex,
    string ReadingId,
    double Confidence,
    int RunnerUpIndex,
    int Margin,
    double ScoreScale,
    IReadOnlyList<CandidateExplanation> Candidates)
{
    /// <summary>The name of the combined remainder term of <see cref="GetMarginTerms"/>.</summary>
    internal const string OtherName = "all other";

    /// <summary>Gets the explanation of the chosen reading.</summary>
    internal CandidateExplanation Winner => Candidates.First(candidate => candidate.ReadingIndex == ReadingIndex);

    /// <summary>Gets the explanation of the runner-up, or <see langword="null"/> when the form has only one candidate.</summary>
    internal CandidateExplanation? RunnerUp => RunnerUpIndex < 0 ? null : Candidates.First(candidate => candidate.ReadingIndex == RunnerUpIndex);

    /// <summary>
    ///     Breaks the margin between the winner and the runner-up into the terms that made it.
    /// </summary>
    /// <param name="top">The number of named terms to return; 0 or more.</param>
    /// <returns>
    ///     The <paramref name="top"/> features with the largest absolute difference between the winner's term and the runner-up's
    ///     (a feature one of them lacks counts as 0 there), largest first, then one <see cref="OtherName"/> term holding the sum
    ///     of the rest when there is a rest. The scores of the returned terms add up to exactly <see cref="Margin"/>; an empty list
    ///     when the form has only one candidate.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="top"/> is negative.</exception>
    /// <remarks>
    ///     Terms are matched by kind and name, so <c>word[-1]=the</c> of the winner meets <c>word[-1]=the</c> of the runner-up.
    ///     A term whose difference is 0 is dropped, because it explains nothing about the margin.
    /// </remarks>
    internal IReadOnlyList<MarginTerm> GetMarginTerms(int top)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(top);
        var runnerUp = RunnerUp;
        if (runnerUp is null)
        {
            return [];
        }

        // Subtract the runner-up's terms from the winner's, matching by kind and name
        var differences = new Dictionary<(ContributionKind Kind, string Name), int>();
        foreach (var term in Winner.Contributions)
        {
            differences[(term.Kind, term.Name)] = differences.GetValueOrDefault((term.Kind, term.Name)) + term.Score;
        }

        foreach (var term in runnerUp.Contributions)
        {
            differences[(term.Kind, term.Name)] = differences.GetValueOrDefault((term.Kind, term.Name)) - term.Score;
        }

        // Largest absolute difference first, with a total order so the result is deterministic
        var ordered = differences
            .Where(pair => pair.Value != 0)
            .OrderByDescending(pair => Math.Abs((long)pair.Value))
            .ThenBy(pair => pair.Key.Kind)
            .ThenBy(pair => pair.Key.Name, StringComparer.Ordinal)
            .Select(pair => new MarginTerm(pair.Key.Kind, pair.Key.Name, pair.Value))
            .ToList();
        var terms = ordered.Take(top).ToList();
        if (ordered.Count > top)
        {
            terms.Add(new MarginTerm(null, OtherName, ordered.Skip(top).Sum(term => term.Score)));
        }

        return terms;
    }
}
