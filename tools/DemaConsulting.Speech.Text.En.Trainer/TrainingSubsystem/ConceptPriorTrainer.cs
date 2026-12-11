using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     How well the shared layer alone decides readings of words it was not fitted on.
/// </summary>
/// <param name="Correct">The held-out rows the prior decides correctly, over all folds.</param>
/// <param name="Rows">The held-out rows scored, over all folds.</param>
/// <param name="FoldCorrect">The rows decided correctly in each fold.</param>
/// <param name="FoldRows">The rows scored in each fold.</param>
internal sealed record PriorCrossValidation(int Correct, int Rows, IReadOnlyList<int> FoldCorrect, IReadOnlyList<int> FoldRows)
{
    /// <summary>Gets the accuracy in basis points (9290 is 92.90%), rounded half up; 0 when no row was scored.</summary>
    public int BasisPoints => BasisPointsOf(Correct, Rows);

    /// <summary>
    ///     Computes an accuracy in basis points, rounded half up.
    /// </summary>
    /// <param name="correct">The rows decided correctly; 0 to <paramref name="rows"/>.</param>
    /// <param name="rows">The rows scored; not negative.</param>
    /// <returns>The accuracy (9290 is 92.90%); 0 when no row was scored.</returns>
    public static int BasisPointsOf(int correct, int rows) => rows == 0 ? 0 : (int)(((2L * correct * 10_000) + rows) / (2L * rows));
}

/// <summary>
///     Fits the frozen shared concept prior with one global logistic regression, and measures how well it generalizes to words it
///     was not fitted on.
/// </summary>
/// <remarks>
///     <para>
///     <b>What is fitted.</b> The prior has a weight for each pair of a role that several lemmas share (such as <c>noun</c> or
///     <c>verb</c>) and a shared-scope concept. A training row takes part when its labeled reading and at least one other
///     candidate have such roles; the candidates are those readings, the features of a candidate are the shared-scope concepts that
///     hold for the target, keyed by the candidate's role, and there is no offset and no bias. All rows are fitted together, so
///     the weights are what the concepts say about a role across every word. Natural rows count
///     <see cref="FitSettings.NaturalWeight"/> times, the penalty is <see cref="Regularization.Prior"/>, and the fit uses
///     the training rows only (the development rows stay a selection set). Weights are quantized and pruned like the weights of a
///     headword (<see cref="HeteronymTrainer.Quantize"/>).
///     </para>
///     <para>
///     <b>Canonical.</b> Rows are sorted by content (<see cref="HeteronymTrainer.CompareRows"/>) and the parameters by role and
///     concept name, so the fit depends on the set of rows only, not on the file order or the catalog order.
///     </para>
///     <para>
///     <b>Cross-validation.</b> <see cref="CrossValidate"/> assigns the lemmas alphabetically to five folds (lemma <c>i</c> of the
///     sorted list to fold <c>i mod 5</c>), fits a prior on the training rows of the other four folds and scores the training and
///     development rows of the held-out lemmas by the prior alone. Only lemmas all of whose readings have a shared role are
///     scored, since the prior has nothing to say about the others. The number answers "does a change of the concept
///     catalog, of the prior's strength or of the tagger help the layer that new words rely on?" without a word being in its own
///     fit.
///     </para>
///     <para>
///     Stateless and thread-safe.
///     </para>
/// </remarks>
internal static class ConceptPriorTrainer
{
    /// <summary>The number of folds of the held-out-lemma cross-validation.</summary>
    public const int Folds = 5;

    /// <summary>The fewest lemmas a role must have to be shared.</summary>
    public const int MinimumLemmasOfSharedRole = 2;

    /// <summary>
    ///     Fits the prior on the training rows of a corpus.
    /// </summary>
    /// <param name="corpus">The corpus. Must not be null.</param>
    /// <param name="settings">The settings. Must not be null and valid.</param>
    /// <param name="catalog">The concept catalog the rows' concept bits refer to; the embedded catalog when null.</param>
    /// <returns>The prior, stored with the settings' scale and temperature; it has no weight when no row takes part.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="InvalidDataException">The settings are out of range or the solver did not converge.</exception>
    public static ConceptPrior Fit(TrainingCorpus corpus, FitSettings settings, ConceptCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        return Fit(corpus.Train, corpus.Inventory, settings, catalog ?? ConceptCatalog.Embedded);
    }

    /// <summary>
    ///     Makes the explicit empty prior: the shared layer switched off, a prior that has no weight.
    /// </summary>
    /// <param name="settings">The settings whose scale and temperature the prior is stored with. Must not be null and valid.</param>
    /// <param name="catalog">The concept catalog; the embedded catalog when null.</param>
    /// <returns>A prior without any weight: every candidate scores zero, so a model is fitted around offsets of zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
    /// <exception cref="InvalidDataException">The settings are out of range.</exception>
    public static ConceptPrior Empty(FitSettings settings, ConceptCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        return new ConceptPrior(catalog ?? ConceptCatalog.Embedded, settings.Scale, settings.Temperature, []);
    }

    /// <summary>
    ///     Measures the held-out-lemma accuracy of the prior.
    /// </summary>
    /// <param name="corpus">The corpus. Must not be null.</param>
    /// <param name="settings">The settings the priors are fitted with. Must not be null and valid.</param>
    /// <param name="catalog">The concept catalog; the embedded catalog when null.</param>
    /// <param name="empty">Whether the layer is the empty prior, which is not fitted: every fold scores with no weight, so the number is the accuracy of the runtime's tie rule (the earlier candidate).</param>
    /// <returns>The accuracy over the five folds.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="InvalidDataException">The settings are out of range or a fold's solver did not converge.</exception>
    public static PriorCrossValidation CrossValidate(TrainingCorpus corpus, FitSettings settings, ConceptCatalog? catalog = null, bool empty = false)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(settings);
        var concepts = catalog ?? ConceptCatalog.Embedded;
        var inventory = corpus.Inventory;
        var shared = SharedRoles(inventory);

        // The folds by lemma, alphabetically, and the lemmas the prior can decide completely.
        var lemmas = Enumerable.Range(0, inventory.ReadingCount).Select(reading => LemmaOf(inventory.ReadingIdAt(reading))).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var foldOf = new Dictionary<string, int>(lemmas.Length, StringComparer.Ordinal);
        for (var i = 0; i < lemmas.Length; i++)
        {
            foldOf[lemmas[i]] = i % Folds;
        }

        var eligible = lemmas.ToDictionary(
            static lemma => lemma,
            lemma => Enumerable.Range(0, inventory.ReadingCount)
                .Where(reading => LemmaOf(inventory.ReadingIdAt(reading)) == lemma)
                .All(reading => shared.Contains(inventory.RoleOf(reading))),
            StringComparer.Ordinal);

        var foldCorrect = new int[Folds];
        var foldRows = new int[Folds];
        for (var fold = 0; fold < Folds; fold++)
        {
            // Fit without the held-out lemmas (or take the empty prior), then score them with the prior alone.
            var fitRows = corpus.Train.Where(row => foldOf[LemmaOf(inventory.ReadingIdAt(row.LabelIndex))] != fold);
            var prior = empty ? Empty(settings, concepts) : Fit(fitRows, inventory, settings, concepts);
            foreach (var row in corpus.Train.Concat(corpus.Dev))
            {
                var lemma = LemmaOf(inventory.ReadingIdAt(row.LabelIndex));
                if (!row.IsAligned || !row.IsAmbiguous || foldOf[lemma] != fold || !eligible[lemma])
                {
                    continue;
                }

                foldRows[fold]++;
                if (row.Candidates[Decide(prior, inventory, row)] == row.LabelIndex)
                {
                    foldCorrect[fold]++;
                }
            }
        }

        return new PriorCrossValidation(foldCorrect.Sum(), foldRows.Sum(), foldCorrect, foldRows);
    }

    /// <summary>
    ///     Describes how a prior was made, for the training record.
    /// </summary>
    /// <param name="prior">The prior. Must not be null.</param>
    /// <param name="corpus">The corpus the prior was fitted from. Must not be null.</param>
    /// <param name="settings">The settings the prior was fitted with. Must not be null.</param>
    /// <param name="validation">The held-out-lemma cross-validation of those settings. Must not be null.</param>
    /// <returns>The record block: the file hash, the data hash, the fit settings and the cross-validation.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static PriorRecord Describe(ConceptPrior prior, TrainingCorpus corpus, FitSettings settings, PriorCrossValidation validation)
    {
        ArgumentNullException.ThrowIfNull(prior);
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(validation);
        return new PriorRecord(
            prior.Sha256,
            corpus.DataSha256,
            prior.Count,
            settings.Lambdas.Prior,
            settings.PruneThreshold,
            settings.NaturalWeight,
            validation.Correct,
            validation.Rows,
            validation.BasisPoints);
    }

    /// <summary>
    ///     Finds the roles that several lemmas have: the roles the shared layer may carry weights for.
    /// </summary>
    /// <param name="inventory">The inventory. Must not be null.</param>
    /// <returns>The roles with at least <see cref="MinimumLemmasOfSharedRole"/> lemmas.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inventory"/> is null.</exception>
    public static IReadOnlySet<string> SharedRoles(ReadingInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        var lemmasOfRole = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        for (var reading = 0; reading < inventory.ReadingCount; reading++)
        {
            var role = inventory.RoleOf(reading);
            if (!lemmasOfRole.TryGetValue(role, out var lemmas))
            {
                lemmasOfRole[role] = lemmas = new HashSet<string>(StringComparer.Ordinal);
            }

            lemmas.Add(LemmaOf(inventory.ReadingIdAt(reading)));
        }

        return lemmasOfRole.Where(static pair => pair.Value.Count >= MinimumLemmasOfSharedRole).Select(static pair => pair.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    ///     Gets the lemma of a reading id: the text before the first dot.
    /// </summary>
    /// <param name="readingId">The reading id, such as <c>lead.noun</c>. Must not be null and valid.</param>
    /// <returns>The lemma.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="readingId"/> is null.</exception>
    public static string LemmaOf(string readingId)
    {
        ArgumentNullException.ThrowIfNull(readingId);
        return readingId[..readingId.IndexOf('.')];
    }

    /// <summary>
    ///     Fits a prior on a set of rows.
    /// </summary>
    /// <param name="rows">The rows; those that do not take part are ignored.</param>
    /// <param name="inventory">The inventory.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="catalog">The catalog.</param>
    /// <returns>The prior.</returns>
    /// <exception cref="InvalidDataException">The settings are out of range or the solver did not converge.</exception>
    private static ConceptPrior Fit(IEnumerable<PreparedRow> rows, ReadingInventory inventory, FitSettings settings, ConceptCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        var shared = SharedRoles(inventory);
        var wordScope = UInt128.Zero;
        for (var i = 0; i < catalog.Count; i++)
        {
            if (catalog.Concepts[i].IsWordScope)
            {
                wordScope |= UInt128.One << i;
            }
        }

        // The rows that take part, in canonical order: the label and another candidate have shared roles.
        var taking = new List<PreparedRow>();
        foreach (var row in rows)
        {
            if (row.IsAligned
                && row.IsAmbiguous
                && shared.Contains(inventory.RoleOf(row.LabelIndex))
                && row.Candidates.Count(candidate => shared.Contains(inventory.RoleOf(candidate))) >= 2)
            {
                taking.Add(row);
            }
        }

        taking.Sort(HeteronymTrainer.CompareRows);

        // The parameters: every (role, concept name) a row can use, sorted by ordinal comparison.
        var pairs = new HashSet<(string Role, string Concept)>();
        foreach (var row in taking)
        {
            var active = row.ConceptBits & ~wordScope;
            foreach (var candidate in row.Candidates.Where(candidate => shared.Contains(inventory.RoleOf(candidate))))
            {
                foreach (var concept in ConceptsOf(active))
                {
                    pairs.Add((inventory.RoleOf(candidate), catalog.Concepts[concept].Name));
                }
            }
        }

        var ordered = pairs.ToList();
        ordered.Sort(static (a, b) => string.CompareOrdinal(a.Role, b.Role) is var byRole and not 0 ? byRole : string.CompareOrdinal(a.Concept, b.Concept));
        var index = new Dictionary<(string Role, string Concept), int>(ordered.Count);
        for (var j = 0; j < ordered.Count; j++)
        {
            index[ordered[j]] = j;
        }

        // The logistic rows over the shared-role candidates only.
        var logistic = new List<LogisticRow>(taking.Count);
        foreach (var row in taking)
        {
            var active = row.ConceptBits & ~wordScope;
            var candidates = row.Candidates.Where(candidate => shared.Contains(inventory.RoleOf(candidate))).ToList();
            var parameters = new int[candidates.Count][];
            for (var c = 0; c < candidates.Count; c++)
            {
                var role = inventory.RoleOf(candidates[c]);
                parameters[c] = [.. ConceptsOf(active).Select(concept => index[(role, catalog.Concepts[concept].Name)]).Order()];
            }

            logistic.Add(new LogisticRow(parameters, new double[candidates.Count], candidates.IndexOf(row.LabelIndex), row.Row.IsNatural ? settings.NaturalWeight : 1.0));
        }

        // Solve and quantize into stored weights.
        var lambdas = Enumerable.Repeat(settings.Lambdas.Prior, ordered.Count).ToArray();
        var solution = LogisticSolver.Solve(logistic, lambdas, settings.MaxIterations, settings.Tolerance);
        if (!solution.Converged)
        {
            throw new InvalidDataException($"the concept prior fit did not reach the gradient tolerance {settings.Tolerance:G3} within {settings.MaxIterations} iterations ({solution.Stop}, gradient {solution.MaxGradient:G3})");
        }

        var weights = new List<PriorWeight>();
        for (var j = 0; j < ordered.Count; j++)
        {
            var stored = HeteronymTrainer.Quantize(solution.Weights[j], settings.Unit, settings.PruneThreshold);
            if (stored != 0)
            {
                weights.Add(new PriorWeight(ordered[j].Role, ordered[j].Concept, stored));
            }
        }

        return new ConceptPrior(catalog, settings.Scale, settings.Temperature, weights);
    }

    /// <summary>
    ///     Picks the candidate the prior alone prefers.
    /// </summary>
    /// <param name="prior">The prior.</param>
    /// <param name="inventory">The inventory.</param>
    /// <param name="row">The aligned, ambiguous row.</param>
    /// <returns>The position of the candidate with the largest sum of prior weights; a tie keeps the earlier candidate, the runtime's rule.</returns>
    private static int Decide(ConceptPrior prior, ReadingInventory inventory, PreparedRow row)
    {
        var best = 0;
        var bestScore = prior.Sum(inventory.RoleOf(row.Candidates[0]), row.ConceptBits);
        for (var c = 1; c < row.Candidates.Count; c++)
        {
            var score = prior.Sum(inventory.RoleOf(row.Candidates[c]), row.ConceptBits);
            if (score > bestScore)
            {
                best = c;
                bestScore = score;
            }
        }

        return best;
    }

    /// <summary>
    ///     Lists the concepts of a bit set in increasing index.
    /// </summary>
    /// <param name="bits">The concept bits.</param>
    /// <returns>The indexes of the set bits.</returns>
    private static IEnumerable<int> ConceptsOf(UInt128 bits)
    {
        for (var i = 0; i < ConceptCatalog.MaxConcepts; i++)
        {
            if (((bits >> i) & UInt128.One) != UInt128.Zero)
            {
                yield return i;
            }
        }
    }
}
