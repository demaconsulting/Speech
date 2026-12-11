using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The model-only decision of one row under two models, for the flip report.
/// </summary>
/// <param name="Headword">The headword group of the row.</param>
/// <param name="Gold">The labeled reading id.</param>
/// <param name="Previous">The reading id the previous model chooses.</param>
/// <param name="Current">The reading id the current model chooses.</param>
internal sealed record FlipRow(string Headword, string Gold, string Previous, string Current);

/// <summary>
///     The flips of one headword in one set.
/// </summary>
/// <param name="Headword">The headword group.</param>
/// <param name="Fixed">The rows that were wrong and are now right.</param>
/// <param name="Broken">The rows that were right and are now wrong.</param>
/// <param name="Changed">The rows that were wrong and are now another wrong reading.</param>
internal sealed record HeadwordFlips(string Headword, int Fixed, int Broken, int Changed);

/// <summary>
///     The flips of one set, with the headwords that changed.
/// </summary>
/// <param name="Set">The set name.</param>
/// <param name="Rows">The rows compared.</param>
/// <param name="Headwords">The headwords with at least one changed decision, in ordinal order of the name.</param>
internal sealed record SetFlips(string Set, int Rows, IReadOnlyList<HeadwordFlips> Headwords)
{
    /// <summary>Gets the rows fixed.</summary>
    public int Fixed => Headwords.Sum(static headword => headword.Fixed);

    /// <summary>Gets the rows broken.</summary>
    public int Broken => Headwords.Sum(static headword => headword.Broken);

    /// <summary>Gets the rows changed from one wrong reading to another.</summary>
    public int Changed => Headwords.Sum(static headword => headword.Changed);
}

/// <summary>
///     The churn of a change of the model: the model-only decisions that differ between a previous and a current model on every
///     training, development and gate row, listed per headword.
/// </summary>
/// <remarks>
///     <para>
///     A change meant to touch one word (rows of that word edited, the rest of the recipe unchanged) must list only that word:
///     the weights of every other headword are bit-identical, so their decisions are. The report is the review evidence for that
///     claim. It compares the decisions of the model alone (the integer scores of the candidates, a tie to the earlier
///     candidate), not the analyzer's end-to-end readings, so a curated cue or a replacement cannot hide or add a flip; the gate's
///     own <c>FLIP</c> lines (against the committed record) show the end-to-end change of the gate rows. The rows are those of
///     the corpus (aligned, with more than one candidate); a row's features are those of the current extractor and catalog, so
///     both models must have been trained for the current feature set.
///     </para>
///     <para>
///     Informational: the report never fails. Immutable after construction.
///     </para>
/// </remarks>
internal sealed class FlipReport
{
    /// <summary>
    ///     Initializes a report.
    /// </summary>
    /// <param name="sets">The flips of every set, in report order.</param>
    public FlipReport(IReadOnlyList<SetFlips> sets) => Sets = sets;

    /// <summary>Gets the flips of every set, in report order.</summary>
    public IReadOnlyList<SetFlips> Sets { get; }

    /// <summary>Gets the headwords that changed a decision in any set, in ordinal order.</summary>
    public IReadOnlyList<string> ChangedHeadwords =>
        [.. Sets.SelectMany(static set => set.Headwords.Select(static headword => headword.Headword)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>
    ///     Tallies the flips of one set from the decisions of its rows.
    /// </summary>
    /// <param name="set">The set name.</param>
    /// <param name="rows">The decisions of every row compared.</param>
    /// <returns>The flips of the set; a headword is listed only when a decision changed.</returns>
    public static SetFlips Tally(string set, IReadOnlyList<FlipRow> rows)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(rows);
        var byHeadword = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var change = HeteronymEvaluator.ClassifyFlip(row.Gold, row.Previous, row.Current);
            if (change is null)
            {
                continue;
            }

            if (!byHeadword.TryGetValue(row.Headword, out var counts))
            {
                byHeadword[row.Headword] = counts = new int[3];
            }

            var slot = change switch
            {
                "fixed" => 0,
                "broken" => 1,
                _ => 2,
            };
            counts[slot]++;
        }

        return new SetFlips(set, rows.Count, [.. byHeadword.Select(static pair => new HeadwordFlips(pair.Key, pair.Value[0], pair.Value[1], pair.Value[2]))]);
    }

    /// <summary>
    ///     Compares two models on every training, development and gate row.
    /// </summary>
    /// <param name="corpus">The corpus, whose training and development rows are compared and whose inventory names the headwords.</param>
    /// <param name="evaluator">The evaluator, which prepares the gate sets.</param>
    /// <param name="gateSets">The gate sets, in report order.</param>
    /// <param name="previous">The previous model file bytes.</param>
    /// <param name="current">The current model file bytes.</param>
    /// <returns>The report: <c>train</c>, <c>dev</c>, then the gate sets.</returns>
    /// <exception cref="InvalidDataException">A model does not load or does not fit this build, or a gate set cannot be read.</exception>
    public static FlipReport Compute(
        TrainingCorpus corpus,
        HeteronymEvaluator evaluator,
        IReadOnlyList<MarginGateSet> gateSets,
        byte[] previous,
        byte[] current)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(gateSets);
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        var before = new HeteronymClassifier(corpus.Inventory, HeteronymModel.Load(previous));
        var after = new HeteronymClassifier(corpus.Inventory, HeteronymModel.Load(current));
        var sets = new List<SetFlips>
        {
            Tally("train", Decide(corpus, corpus.Train, before, after)),
            Tally("dev", Decide(corpus, corpus.Dev, before, after)),
        };
        foreach (var gate in gateSets)
        {
            sets.Add(Tally(gate.Set, Decide(corpus, evaluator.PreparedRows(gate.Set, gate.Rows), before, after)));
        }

        return new FlipReport(sets);
    }

    /// <summary>
    ///     Prints the report: per set the totals and per headword the flips, then the changed headwords.
    /// </summary>
    /// <param name="previousPath">The previous model file, for the header.</param>
    /// <param name="currentPath">The current model file, for the header.</param>
    /// <param name="output">The output writer.</param>
    public void Print(string previousPath, string currentPath, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.WriteLine($"evaluate: FLIPS-AGAINST model-only decisions of {currentPath} against {previousPath}, per headword");
        foreach (var set in Sets)
        {
            output.WriteLine($"evaluate: FLIPS-AGAINST {set.Set}: {set.Rows} rows, fixed {set.Fixed}, broken {set.Broken}, changed {set.Changed}, {set.Headwords.Count} headwords changed");
            foreach (var headword in set.Headwords)
            {
                output.WriteLine($"evaluate: FLIPS-AGAINST {set.Set} {headword.Headword}: fixed {headword.Fixed}, broken {headword.Broken}, changed {headword.Changed}");
            }
        }

        var changed = ChangedHeadwords;
        output.WriteLine(changed.Count == 0
            ? "evaluate: FLIPS-AGAINST headwords changed: none"
            : $"evaluate: FLIPS-AGAINST headwords changed ({changed.Count}): {string.Join(", ", changed)}");
    }

    /// <summary>
    ///     Decides the rows that carry a decision with both models.
    /// </summary>
    /// <param name="corpus">The corpus, for the inventory.</param>
    /// <param name="rows">The prepared rows.</param>
    /// <param name="before">The previous model's classifier.</param>
    /// <param name="after">The current model's classifier.</param>
    /// <returns>The decisions of the aligned rows with more than one candidate, in row order.</returns>
    private static List<FlipRow> Decide(TrainingCorpus corpus, IReadOnlyList<PreparedRow> rows, HeteronymClassifier before, HeteronymClassifier after)
    {
        var inventory = corpus.Inventory;
        var decisions = new List<FlipRow>(rows.Count);
        foreach (var row in rows)
        {
            if (!row.IsAligned || !row.IsAmbiguous)
            {
                continue;
            }

            var candidates = row.Candidates.ToArray();
            decisions.Add(new FlipRow(
                inventory.GroupName(row.Group),
                inventory.ReadingIdAt(row.LabelIndex),
                inventory.ReadingIdAt(Best(before, candidates, row)),
                inventory.ReadingIdAt(Best(after, candidates, row))));
        }

        return decisions;
    }

    /// <summary>
    ///     Picks the candidate a model alone scores highest; a tie keeps the earlier candidate.
    /// </summary>
    /// <param name="classifier">The classifier.</param>
    /// <param name="candidates">The candidate reading indexes.</param>
    /// <param name="row">The prepared row.</param>
    /// <returns>The reading index.</returns>
    private static int Best(HeteronymClassifier classifier, int[] candidates, PreparedRow row)
    {
        var scores = new int[candidates.Length];
        classifier.ScoreModel(candidates, row.Features, row.LegacyCount, scores);
        var best = 0;
        for (var c = 1; c < scores.Length; c++)
        {
            best = scores[c] > scores[best] ? c : best;
        }

        return candidates[best];
    }
}
