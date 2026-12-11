using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The fit of one headword group: what was fitted, how well the solver did, and the weights to store.
/// </summary>
/// <param name="Group">The group index in the inventory.</param>
/// <param name="Name">The group name (its smallest lemma).</param>
/// <param name="Rows">The training rows of the group that carry signal (aligned, ambiguous form).</param>
/// <param name="Parameters">The number of (reading, feature) parameters that were fitted.</param>
/// <param name="StoredWeights">The number of non-zero stored weights after pruning.</param>
/// <param name="Stop">Why the solver stopped.</param>
/// <param name="Iterations">The number of solver iterations.</param>
/// <param name="MaxGradient">The largest absolute gradient component at the fitted weights.</param>
/// <param name="WeightsSha256">The SHA-256 (lower-case hex) of the group's stored weights in canonical order (reading id, key): the group's identity for isolation checks.</param>
/// <param name="Model">The group as the model writer takes it, or <see langword="null"/> when the group has no stored weight.</param>
internal sealed record GroupFit(
    int Group,
    string Name,
    int Rows,
    int Parameters,
    int StoredWeights,
    SolverStop Stop,
    int Iterations,
    double MaxGradient,
    string WeightsSha256,
    ModelGroupInput? Model)
{
    /// <summary>Gets a value indicating whether the solver reached the tolerance.</summary>
    public bool Converged => Stop == SolverStop.Converged;
}

/// <summary>
///     Trains the heteronym model: for every headword group, an exact L2-regularized multinomial logistic regression over
///     that group's rows, quantized to 16-bit integers and pruned.
/// </summary>
/// <remarks>
///     <para>
///     <b>Isolation.</b> The weights of a group are a function of exactly three things: the group's own training rows, the
///     frozen <see cref="ConceptPrior"/> and the fixed <see cref="FitSettings"/>. There is no state shared between groups, no
///     random number, no iteration over all rows at once and no data-dependent global scaling; a group is fitted by
///     <see cref="FitGroup(int, Func{string, int, int[]}?)"/>, which reads only that group's rows. So adding, removing or changing rows of one headword
///     changes the stored weights of that group alone, and every other group's weights are bit-identical. That is the design
///     constraint the rest of this unit serves, and tests prove it on a small corpus and on the real data.
///     </para>
///     <para>
///     <b>Canonical order.</b> The fitted weights are a function of the set of rows, never of the order of the training file: rows of a
///     group are sorted by their content (id, reading, sentence, span, source; <see cref="CompareRows"/>), the parameters
///     are sorted by (reading id, key), and the parameters of a candidate are listed in increasing index. A shuffled
///     <c>train.tsv</c> therefore gives the same fitted weights (the same per-group weights, byte for byte). The model
///     header and the training record carry the SHA-256 of the exact bytes of <c>train.tsv</c> (honest provenance of the
///     input), so a reordered file gives the same weights under another data hash, and its whole model image differs from the
///     original's in those 32 header bytes and nowhere else. Groups are fitted in parallel, which is safe because they share
///     nothing, and are collected in group order.
///     </para>
///     <para>
///     <b>Model.</b> A group's parameters are one weight per reading and feature key; the features are those of the
///     extractor (feature set 2), each conjoined with every candidate reading of the row, so no weight is shared between
///     readings and nothing is hashed with other headwords. The score of a candidate is the sum over the occurrences of the row's
///     features (a feature that occurs twice counts twice, as at run time) plus a fixed offset: the frozen prior's weights of
///     the candidate's role for the concepts that hold, converted to log-odds. A natural (harvested) row counts
///     <see cref="FitSettings.NaturalWeight"/> times. Each parameter's penalty is the strength of its feature family
///     (<see cref="Regularization"/>). The objective is strictly convex, so the optimum is unique.
///     </para>
///     <para>
///     <b>Key audit.</b> A model stores 32-bit keys, so the trainer extracts every row's features again with an observer and
///     refuses to train a group in which two different features share a key (<see cref="FeatureKeyAudit"/>); the observed keys must
///     also equal the keys stored in the prepared row, which catches a drift between preparation and training.
///     </para>
///     <para>
///     <b>Quantization.</b> A stored weight is <c>round(w * Scale * Temperature)</c> (half away from zero), clamped to
///     -32767..32767 (the format cannot store -32768); a weight whose magnitude is at most the prune threshold is dropped.
///     </para>
///     <para>
///     One instance holds the corpus, the prior and the settings and can fit any group any number of times; it is thread-safe
///     (its state is read-only after construction).
///     </para>
/// </remarks>
internal sealed class HeteronymTrainer
{
    /// <summary>The largest magnitude a stored weight may have (the writer cannot store -32768).</summary>
    private const int MaxStoredWeight = short.MaxValue;

    /// <summary>
    ///     The largest magnitude of <c>weight * unit</c> that is still quantized (and clamped to <see cref="MaxStoredWeight"/>):
    ///     the 32-bit range, about 65,000 times the stored range. Anything beyond it is a diverged fit, not a saturated weight.
    /// </summary>
    public const double MaxScaledMagnitude = int.MaxValue;

    /// <summary>The corpus whose training rows are fitted.</summary>
    private readonly TrainingCorpus _corpus;

    /// <summary>The settings.</summary>
    private readonly FitSettings _settings;

    /// <summary>The frozen shared prior.</summary>
    private readonly ConceptPrior _prior;

    /// <summary>The concept catalog the rows' concept features come from.</summary>
    private readonly ConceptCatalog _catalog;

    /// <summary>The role of every reading, by reading index (computed once; the inventory builds a string per call).</summary>
    private readonly string[] _roleOf;

    /// <summary>The readings of every group in ordinal order of their ids, by group index.</summary>
    private readonly int[][] _readingsOfGroup;

    /// <summary>The training rows that carry signal, by group, each list in canonical order.</summary>
    private readonly SortedDictionary<int, List<PreparedRow>> _rowsByGroup = [];

    /// <summary>
    ///     Initializes a trainer.
    /// </summary>
    /// <param name="corpus">The corpus. Must not be null.</param>
    /// <param name="settings">The settings. Must not be null and valid.</param>
    /// <param name="prior">The frozen prior. Must not be null; it must have been stored with the settings' scale and temperature when it has weights.</param>
    /// <param name="catalog">The concept catalog of the rows and the prior; the embedded catalog when null.</param>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="InvalidDataException">The settings are out of range or the prior does not match them.</exception>
    public HeteronymTrainer(TrainingCorpus corpus, FitSettings settings, ConceptPrior prior, ConceptCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(prior);
        settings.Validate();
        prior.RequireStoredWith(settings);
        _corpus = corpus;
        _settings = settings;
        _prior = prior;
        _catalog = catalog ?? ConceptCatalog.Embedded;

        // The roles and the readings of every group, from the inventory alone.
        var inventory = corpus.Inventory;
        _roleOf = new string[inventory.ReadingCount];
        for (var reading = 0; reading < _roleOf.Length; reading++)
        {
            _roleOf[reading] = inventory.RoleOf(reading);
        }

        _readingsOfGroup = new int[inventory.GroupCount][];
        for (var group = 0; group < _readingsOfGroup.Length; group++)
        {
            _readingsOfGroup[group] = [.. Enumerable.Range(0, inventory.ReadingCount)
                .Where(reading => inventory.GroupOf(reading) == group)
                .OrderBy(inventory.ReadingIdAt, StringComparer.Ordinal)];
        }

        // The rows that carry signal, by group, each group sorted into the canonical order.
        foreach (var row in corpus.Train)
        {
            if (!row.IsAligned || !row.IsAmbiguous)
            {
                continue;
            }

            if (!_rowsByGroup.TryGetValue(row.Group, out var rows))
            {
                _rowsByGroup[row.Group] = rows = [];
            }

            rows.Add(row);
        }

        foreach (var rows in _rowsByGroup.Values)
        {
            rows.Sort(CompareRows);
        }
    }

    /// <summary>Gets the groups that have at least one training row that carries signal, in group order.</summary>
    public IReadOnlyList<int> TrainedGroups => [.. _rowsByGroup.Keys];

    /// <summary>
    ///     Compares two training rows in the canonical order: by content, never by position in the file.
    /// </summary>
    /// <remarks>
    ///     The keys are the row id, the labeled reading, the sentence, the span and the source, all ordinal. Two rows equal in all of
    ///     them have the same features and the same weight, so their relative order cannot matter.
    /// </remarks>
    /// <param name="a">The first row. Must not be null.</param>
    /// <param name="b">The second row. Must not be null.</param>
    /// <returns>Negative, zero or positive as <paramref name="a"/> comes before, equals or comes after <paramref name="b"/>.</returns>
    /// <exception cref="ArgumentNullException">A row is null.</exception>
    public static int CompareRows(PreparedRow a, PreparedRow b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var byId = string.CompareOrdinal(a.Row.Id, b.Row.Id);
        if (byId != 0)
        {
            return byId;
        }

        var byReading = string.CompareOrdinal(a.Row.ReadingId, b.Row.ReadingId);
        if (byReading != 0)
        {
            return byReading;
        }

        var bySentence = string.CompareOrdinal(a.Row.Sentence, b.Row.Sentence);
        if (bySentence != 0)
        {
            return bySentence;
        }

        var byStart = a.Row.Start.CompareTo(b.Row.Start);
        if (byStart != 0)
        {
            return byStart;
        }

        var byEnd = a.Row.End.CompareTo(b.Row.End);
        return byEnd != 0 ? byEnd : string.CompareOrdinal(a.Row.Source, b.Row.Source);
    }

    /// <summary>
    ///     Quantizes a fitted log-odds weight to the stored integer.
    /// </summary>
    /// <param name="weight">The fitted weight, finite.</param>
    /// <param name="unit">The stored units per unit of log-odds (<see cref="FitSettings.Unit"/>).</param>
    /// <param name="pruneThreshold">The magnitude up to which a stored weight is dropped.</param>
    /// <returns>
    ///     <c>round(weight * unit)</c> with halves away from zero, clamped to -32767..32767, or 0 when its magnitude is at most
    ///     <paramref name="pruneThreshold"/>.
    /// </returns>
    /// <remarks>
    ///     Clamping is the saturation of a weight that is large but plausible (a fitted log-odds weight is far below the 500 that
    ///     the stored range holds at the usual scale). A scaled value beyond <see cref="MaxScaledMagnitude"/>, or one that overflows
    ///     to an infinity although both factors are finite, is no weight but a diverged fit, and it is refused instead of being
    ///     clamped and stored as if it were a saturated weight.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="weight"/> or <paramref name="unit"/> is NaN or an infinity, or <c>weight * unit</c> is not finite or has a
    ///     magnitude above <see cref="MaxScaledMagnitude"/> (a diverged fit must never be stored as a clamped weight).
    /// </exception>
    public static short Quantize(double weight, double unit, int pruneThreshold)
    {
        if (!double.IsFinite(weight))
        {
            throw new ArgumentOutOfRangeException(nameof(weight), weight, "The weight to quantize must be finite (not NaN or an infinity).");
        }

        if (!double.IsFinite(unit))
        {
            throw new ArgumentOutOfRangeException(nameof(unit), unit, "The stored units per unit of log-odds must be finite (not NaN or an infinity).");
        }

        // Finite factors can still overflow to an infinity in the product (and Math.Clamp would then store the maximum), so the
        // scaled value is checked as well, before it is rounded and clamped.
        var scaled = weight * unit;
        if (!double.IsFinite(scaled) || Math.Abs(scaled) > MaxScaledMagnitude)
        {
            throw new ArgumentOutOfRangeException(
                nameof(weight),
                weight,
                $"The scaled weight (weight times unit) must be finite and at most {MaxScaledMagnitude} in magnitude; the fit diverged or the unit is out of range.");
        }

        var rounded = Math.Round(scaled, MidpointRounding.AwayFromZero);
        var clamped = Math.Clamp(rounded, -MaxStoredWeight, MaxStoredWeight);
        return (short)(Math.Abs(clamped) <= pruneThreshold ? 0 : clamped);
    }

    /// <summary>
    ///     Fits every group that has training rows and returns the fits in group order.
    /// </summary>
    /// <param name="multiplicity">
    ///     Null for the ordinary fit. For a bootstrap refit: tells, for a group name and its number of rows that carry signal, how many
    ///     times each row (in canonical order) counts; a row with a multiplicity of 0 is left out of the fit. It is called once per
    ///     group, possibly from several threads at once, and must be a pure function of its arguments.
    /// </param>
    /// <remarks>
    ///     Groups are fitted in parallel (they share nothing). A failure is reported as the failure of the lowest group index,
    ///     so the error does not depend on scheduling.
    /// </remarks>
    /// <returns>One fit per trained group, ordered by group index; every fit has converged.</returns>
    /// <exception cref="InvalidDataException">
    ///     A group has two features with the same key, or a group's solver did not reach the tolerance within the iteration limit
    ///     (the message names the groups).
    /// </exception>
    public IReadOnlyList<GroupFit> Train(Func<string, int, int[]>? multiplicity = null)
    {
        var groups = _rowsByGroup.Keys.ToArray();
        var fits = new GroupFit[groups.Length];
        var errors = new Exception?[groups.Length];
        Parallel.For(0, groups.Length, index =>
        {
            try
            {
                fits[index] = FitGroup(groups[index], multiplicity);
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or ArgumentException)
            {
                errors[index] = error;
            }
        });

        // Report the first failure by group order, not by scheduling.
        var failure = errors.FirstOrDefault(static error => error is not null);
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        var failed = fits.Where(static fit => !fit.Converged).ToList();
        if (failed.Count > 0)
        {
            var names = string.Join(", ", failed.Take(5).Select(static fit => $"{fit.Name} ({fit.Stop}, gradient {fit.MaxGradient:G3})"));
            throw new InvalidDataException(
                $"{failed.Count} headword group(s) did not reach the gradient tolerance {_settings.Tolerance:G3} within {_settings.MaxIterations} iterations: {names}");
        }

        return fits;
    }

    /// <summary>
    ///     Fits one headword group from its own rows alone.
    /// </summary>
    /// <remarks>
    ///     Pure with respect to everything outside the group: it reads this group's rows, the prior and the settings. A group
    ///     without a row that carries signal gives an empty fit. A solver that does not converge is reported in the result,
    ///     not thrown, so a caller can examine it; <see cref="Train"/> refuses it.
    /// </remarks>
    /// <param name="group">The group index.</param>
    /// <param name="multiplicity">The bootstrap multiplicities (see <see cref="Train"/>), or null for the ordinary fit.</param>
    /// <returns>The fit.</returns>
    /// <exception cref="InvalidDataException">Two different features of the group share a key.</exception>
    /// <exception cref="InvalidOperationException">A row has no context, or the features extracted again differ from the prepared row's.</exception>
    /// <exception cref="ArgumentException">The multiplicities are not one non-negative number per row.</exception>
    public GroupFit FitGroup(int group, Func<string, int, int[]>? multiplicity = null)
    {
        var inventory = _corpus.Inventory;
        var name = inventory.GroupName(group);
        if (!_rowsByGroup.TryGetValue(group, out var allRows))
        {
            return new GroupFit(group, name, 0, 0, 0, SolverStop.Converged, 0, 0, HashOf([], inventory, group), null);
        }

        // A bootstrap refit keeps the rows drawn at least once, each counted as often as it was drawn.
        var rows = allRows;
        int[]? counts = null;
        if (multiplicity is not null)
        {
            var drawn = multiplicity(name, allRows.Count);
            if (drawn.Length != allRows.Count || drawn.Any(static count => count < 0))
            {
                throw new ArgumentException($"the multiplicities of group {name} must be {allRows.Count} non-negative numbers");
            }

            rows = [];
            var kept = new List<int>();
            for (var i = 0; i < drawn.Length; i++)
            {
                if (drawn[i] > 0)
                {
                    rows.Add(allRows[i]);
                    kept.Add(drawn[i]);
                }
            }

            counts = [.. kept];
            if (rows.Count == 0)
            {
                return new GroupFit(group, name, 0, 0, 0, SolverStop.Converged, 0, 0, HashOf([], inventory, group), null);
            }
        }

        var readings = _readingsOfGroup[group];
        var rankOf = new Dictionary<int, int>(readings.Length);
        for (var rank = 0; rank < readings.Length; rank++)
        {
            rankOf[readings[rank]] = rank;
        }

        // The features of every row with their identities, audited for key collisions.
        var audit = new FeatureKeyAudit(name);
        var features = new RecordedFeature[rows.Count][];
        ExtractAndAudit(rows, audit, features);

        // The parameters: one per (reading rank, key) that some row of the group can use, in sorted order.
        var parameterKeys = new List<ulong>();
        for (var r = 0; r < rows.Count; r++)
        {
            foreach (var reading in rows[r].Candidates)
            {
                var rank = (ulong)rankOf[reading] << 32;
                foreach (var feature in features[r])
                {
                    parameterKeys.Add(rank | feature.Key);
                }
            }
        }

        parameterKeys.Sort();
        var distinct = parameterKeys.Distinct().ToList();
        var index = new Dictionary<ulong, int>(distinct.Count);
        var lambdas = new double[distinct.Count];
        for (var j = 0; j < distinct.Count; j++)
        {
            index[distinct[j]] = j;
            lambdas[j] = _settings.Lambdas.For(audit.KindOf(unchecked((uint)distinct[j])));
        }

        // The logistic rows: the parameters of each candidate (sorted, so the order of the features cannot matter), the prior offsets and the gold candidate.
        var unit = _settings.Unit;
        var logistic = new LogisticRow[rows.Count];
        for (var r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            var candidates = row.Candidates;
            var parameters = new int[candidates.Count][];
            var offsets = new double[candidates.Count];
            for (var c = 0; c < candidates.Count; c++)
            {
                var rank = (ulong)rankOf[candidates[c]] << 32;
                var list = new int[features[r].Length];
                for (var f = 0; f < list.Length; f++)
                {
                    list[f] = index[rank | features[r][f].Key];
                }

                Array.Sort(list);
                parameters[c] = list;
                offsets[c] = _prior.Count == 0 ? 0.0 : _prior.Sum(_roleOf[candidates[c]], row.ConceptBits) / unit;
            }

            logistic[r] = new LogisticRow(parameters, offsets, GoldOf(row), (row.Row.IsNatural ? _settings.NaturalWeight : 1.0) * (counts?[r] ?? 1));
        }

        // Solve, then quantize and prune into the stored weights in canonical order.
        var solution = LogisticSolver.Solve(logistic, lambdas, _settings.MaxIterations, _settings.Tolerance);
        var weights = new List<ModelWeightInput>();
        for (var j = 0; j < distinct.Count; j++)
        {
            var stored = Quantize(solution.Weights[j], unit, _settings.PruneThreshold);
            if (stored != 0)
            {
                weights.Add(new ModelWeightInput(unchecked((uint)distinct[j]), (int)(distinct[j] >> 32), stored));
            }
        }

        var model = weights.Count == 0
            ? null
            : new ModelGroupInput([.. readings.Select(inventory.ReadingIdAt)], weights);
        return new GroupFit(
            group,
            name,
            rows.Count,
            distinct.Count,
            weights.Count,
            solution.Stop,
            solution.Iterations,
            solution.MaxGradient,
            HashOf(weights, inventory, group),
            model);
    }

    /// <summary>
    ///     Extracts the features of every row again with an observer, checks them against the prepared rows and audits their keys.
    /// </summary>
    /// <param name="rows">The rows of the group.</param>
    /// <param name="audit">The audit of the group.</param>
    /// <param name="features">Receives the features of every row, in the order the extractor writes them.</param>
    /// <exception cref="InvalidDataException">Two different features share a key.</exception>
    /// <exception cref="InvalidOperationException">A row has no context or its features differ from the prepared row's.</exception>
    private void ExtractAndAudit(List<PreparedRow> rows, FeatureKeyAudit audit, RecordedFeature[][] features)
    {
        var recorded = new List<RecordedFeature>(HeteronymFeatureExtractor.MaxFeatures);
        Span<uint> buffer = stackalloc uint[HeteronymFeatureExtractor.MaxFeatures];
        for (var r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            if (row.Context is null)
            {
                throw new InvalidOperationException($"row {row.Row.Id} has no classifier context; prepare the corpus with its contexts");
            }

            recorded.Clear();
            HeteronymFeatureExtractor.Extract(row.Context, row.Target, _catalog, buffer, new FeatureRecorder(recorded), out _, out var count);
            if (!buffer[..count].SequenceEqual(row.Features.AsSpan()))
            {
                throw new InvalidOperationException($"row {row.Row.Id}: the features extracted again differ from the prepared features (the extractor or the catalog changed since the corpus was prepared)");
            }

            foreach (var feature in recorded)
            {
                audit.Add(feature);
            }

            features[r] = [.. recorded];
        }
    }

    /// <summary>
    ///     Finds the position of the labeled reading among the candidates of a row.
    /// </summary>
    /// <param name="row">The row, whose label was validated to be a candidate.</param>
    /// <returns>The position.</returns>
    /// <exception cref="InvalidOperationException">The label is not a candidate.</exception>
    private static int GoldOf(PreparedRow row)
    {
        for (var i = 0; i < row.Candidates.Count; i++)
        {
            if (row.Candidates[i] == row.LabelIndex)
            {
                return i;
            }
        }

        throw new InvalidOperationException("The label is not a candidate.");
    }

    /// <summary>
    ///     Computes the identity hash of a group's stored weights.
    /// </summary>
    /// <param name="weights">The weights in canonical order (reading rank, then key).</param>
    /// <param name="inventory">The inventory, for the reading ids.</param>
    /// <param name="group">The group.</param>
    /// <returns>The SHA-256 as lower-case hex of the reading id, key and weight of every weight, in order.</returns>
    private string HashOf(List<ModelWeightInput> weights, ReadingInventory inventory, int group)
    {
        var readings = _readingsOfGroup[group];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> number = stackalloc byte[6];
        foreach (var weight in weights)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(inventory.ReadingIdAt(readings[weight.Reading])));
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(number, weight.Key);
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(number[4..], weight.Weight);
            hash.AppendData(number);
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
}
