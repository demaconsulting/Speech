using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The weights of one training epoch after averaging, quantizing and pruning, as they would be stored in a model.
/// </summary>
/// <param name="Epoch">The number of epochs trained so far, from 1.</param>
/// <param name="Weights">The deployable integer weights by bucket; zero means no stored weight. The array is reused by the next epoch.</param>
internal readonly record struct EpochWeights(int Epoch, short[] Weights);

/// <summary>
///     Trains the heteronym model: a candidate-restricted multi-class averaged perceptron over the hashed features,
///     in integer arithmetic.
/// </summary>
/// <remarks>
///     <para>
///     <b>Interim.</b> The perceptron learns in a hashed table (<see cref="LegacyHashing"/>); model format 2 has no hashed
///     table, so <see cref="ModelSelection"/> lays the learned weights out as per-headword dictionaries for the model
///     writer. The per-headword logistic trainer replaces all of this; nothing here is the design of that trainer.
///     </para>
///     <para>
///     <b>Learning.</b> For each training row the trainer scores the candidate readings of the row's form with the
///     same buckets, salts and integer sums the runtime used before model format 2 and, when the best candidate is not the
///     labeled one, adds one to the weights of the labeled candidate's buckets and subtracts one from those of the
///     predicted candidate's buckets, once per feature occurrence. An exact tie keeps the earlier candidate, the
///     runtime's tie rule. Rows are visited once per epoch in the configured order, and a natural row is visited as
///     many times per epoch as the settings say. The positional order is a seeded shuffle of the row positions; the
///     keyed order sorts the visits by a seeded key of the row id, so adding training rows never changes the order in
///     which the existing rows are visited relative to each other.
///     </para>
///     <para>
///     <b>Exact averaging.</b> The average of the weights after each of the <c>T</c> steps is computed exactly from
///     the current weight <c>W</c> and the time-weighted sum <c>U</c> of the updates as
///     <c>((T + 1) W - U) / T</c>, in 64-bit integers, then scaled, rounded half away from zero, clamped to 16-bit
///     range and pruned. No floating-point arithmetic is involved, so the result is identical on every platform.
///     </para>
///     <para>
///     <b>Overflow bound.</b> The arithmetic must never wrap silently, because a wrapped value would corrupt a weight
///     without any sign of it. Let <c>T</c> be the most steps training can take (the weighted rows visited per epoch
///     times <c>MaxEpochs</c>) and <c>F</c> the most feature occurrences one candidate has (conjoined plus shared).
///     A step changes one bucket at most <c>2F</c> times (the labeled and the predicted candidate), each time by one,
///     so <c>|W| &lt;= 2FT</c>. The inner term <c>(T + 1) W - U</c> equals the sum of <c>delta * (T + 1 - s)</c> over
///     the updates made at steps <c>s</c>, so <c>|(T + 1) W - U| &lt;= F T (T + 1)</c>, and every intermediate value
///     (<c>(T + 1) W</c> at most <c>2FT(T + 1)</c>, <c>U</c> at most <c>FT(T + 1)</c>) stays below
///     <c>2FT(T + 1)</c>. The constructor therefore requires <c>2 * Scale * F * T * (T + 1) + T</c> to fit in a
///     64-bit integer (this also covers the doubled numerator and the rounding term in <c>Quantize</c>) and
///     <c>2FT</c> to fit in a 32-bit integer (the live weights), computing the bound in 128-bit integers so the
///     check itself cannot overflow. Settings beyond the bound are rejected before any training; the arithmetic is
///     also <c>checked</c> so that a flaw in this derivation would throw instead of wrapping. For the committed
///     corpus and settings the bound is far inside the limits, so the committed model is unaffected.
///     </para>
///     <para>
///     Single-thread and allocation-bounded: two tables of 2^hashBits entries. One instance trains once; it is not
///     thread-safe.
///     </para>
/// </remarks>
internal sealed class HeteronymTrainer
{
    /// <summary>The largest magnitude a stored weight may have (the writer cannot store -32768).</summary>
    private const int MaxWeight = short.MaxValue;

    /// <summary>The corpus whose rows are trained on.</summary>
    private readonly TrainingCorpus _corpus;

    /// <summary>The settings.</summary>
    private readonly TrainingSettings _settings;

    /// <summary>The bucket mask.</summary>
    private readonly uint _mask;

    /// <summary>The number of leading training-file rows of the positional prefix (the positional-then-keyed order only).</summary>
    private readonly int _prefixRows;

    /// <summary>
    ///     Initializes a trainer.
    /// </summary>
    /// <param name="corpus">The corpus. Must not be null.</param>
    /// <param name="settings">The settings. Must not be null and valid.</param>
    /// <param name="prefixRows">
    ///     The number of leading rows of the training file that the positional-then-keyed order shuffles positionally;
    ///     <see cref="TrainingSettings.PositionalPrefixRows"/> unless a test uses a corpus of a few rows.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     The settings are out of range, or, for this corpus, they could overflow the integer averaging arithmetic
    ///     (see the class remarks); the message names the settings to reduce.
    /// </exception>
    public HeteronymTrainer(TrainingCorpus corpus, TrainingSettings settings, int prefixRows = TrainingSettings.PositionalPrefixRows)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        RequireNoOverflow(corpus, settings, prefixRows);
        _corpus = corpus;
        _settings = settings;
        _prefixRows = prefixRows;
        _mask = (uint)((1L << settings.HashBits) - 1);
    }

    /// <summary>
    ///     Rejects settings that could make the integer averaging arithmetic overflow on this corpus.
    /// </summary>
    /// <remarks>
    ///     Silent wrap-around would corrupt weights with no visible sign, so the worst case is bounded up front, from the
    ///     corpus and the settings, using the derivation in the class remarks. The bound is computed in 128-bit
    ///     integers, which cannot overflow for any int-sized corpus and the validated settings.
    /// </remarks>
    /// <param name="corpus">The corpus whose rows will be trained on.</param>
    /// <param name="settings">The validated settings.</param>
    /// <param name="prefixRows">The number of rows of the positional prefix.</param>
    /// <exception cref="InvalidDataException">The worst-case value does not fit the 64-bit or 32-bit arithmetic.</exception>
    private static void RequireNoOverflow(TrainingCorpus corpus, TrainingSettings settings, int prefixRows)
    {
        // The weighted number of rows visited per epoch and the most feature occurrences of one candidate.
        Int128 visits = 0;
        Int128 features = 0;
        for (var i = 0; i < corpus.Train.Count; i++)
        {
            var row = corpus.Train[i];
            if (!row.IsAligned || !row.IsAmbiguous)
            {
                continue;
            }

            var isTail = settings.RowOrder == RowVisitingOrder.PositionalThenKeyed && i >= prefixRows;
            var rowVisits = row.Row.IsNatural ? settings.NaturalWeight : 1;
            visits += isTail ? TrainingSettings.TailVisitsPerEpoch : rowVisits;
            features = Int128.Max(features, row.Features.Length);
        }

        // T, the 64-bit bound on the scaled numerator and its rounding, and the 32-bit bound on a live weight.
        Int128 steps = visits * settings.MaxEpochs;
        Int128 numeratorBound = (2 * (Int128)settings.Scale * features * steps * (steps + 1)) + steps;
        Int128 weightBound = 2 * features * steps;
        if (numeratorBound > long.MaxValue || weightBound > int.MaxValue)
        {
            throw new InvalidDataException(
                $"the settings could overflow the integer averaging arithmetic on this corpus (scale {settings.Scale}, "
                + $"naturalWeight {settings.NaturalWeight}, maxEpochs {settings.MaxEpochs}, up to {steps} training steps "
                + $"of up to {features} features); reduce scale, naturalWeight or maxEpochs");
        }
    }

    /// <summary>
    ///     Scores the candidates of a prepared row with integer weights and returns the best candidate position.
    /// </summary>
    /// <typeparam name="TWeights">The weight source.</typeparam>
    /// <param name="inventory">The inventory that supplies the salts.</param>
    /// <param name="row">The aligned, ambiguous row.</param>
    /// <param name="weights">The weights.</param>
    /// <param name="mask">The bucket mask of the weights.</param>
    /// <param name="scores">Receives the integer score of every candidate; at least as long as the candidate list.</param>
    /// <returns>The position of the best candidate in the row's candidate list; a tie keeps the earlier one.</returns>
    public static int Decide<TWeights>(ReadingInventory inventory, PreparedRow row, TWeights weights, uint mask, Span<int> scores)
        where TWeights : struct, LegacyHashing.IWeightSource
    {
        var best = 0;
        for (var c = 0; c < row.Candidates.Count; c++)
        {
            var reading = row.Candidates[c];
            scores[c] = LegacyHashing.ScoreCandidate(weights, row.Features, LegacyHashing.LabelSalt(inventory, reading), mask);
            if (scores[c] > scores[best])
            {
                best = c;
            }
        }

        return best;
    }

    /// <summary>
    ///     Trains for the configured number of epochs and reports the deployable weights after each one.
    /// </summary>
    /// <param name="onEpoch">Called after each epoch with its deployable weights; the array must not be kept past the call.</param>
    public void Train(Action<EpochWeights> onEpoch)
    {
        ArgumentNullException.ThrowIfNull(onEpoch);

        // The rows that carry signal, and the visiting order with natural rows repeated.
        var (used, prefixRows) = UsedRows(_corpus, _prefixRows);
        var schedule = new VisitSchedule(used, prefixRows, _settings);
        var table = 1 << _settings.HashBits;
        var weights = new int[table];
        var sums = new long[table];
        var deployable = new short[table];

        // The positional-then-keyed order trains the rows after the positional prefix as a perceptron of their own
        // (separate live weights, sums and step count), so that they cannot move a weight that the prefix rows learned;
        // the deployable weights lay its result over the prefix model wherever the prefix model has no weight.
        var separate = _settings.RowOrder == RowVisitingOrder.PositionalThenKeyed;
        var tailWeights = separate ? new int[table] : [];
        var tailSums = separate ? new long[table] : [];
        var tailDeployable = separate ? new short[table] : [];
        Span<int> scores = stackalloc int[ReadingInventory.MaxCandidates];
        var inventory = _corpus.Inventory;
        long step = 0;
        long tailStep = 0;

        for (var epoch = 1; epoch <= _settings.MaxEpochs; epoch++)
        {
            schedule.NextEpoch();
            for (var position = 0; position < schedule.Count; position++)
            {
                var isTail = schedule.IsTail(position);
                var liveWeights = isTail ? tailWeights : weights;
                var liveSums = isTail ? tailSums : sums;
                var currentStep = isTail ? ++tailStep : ++step;
                var row = used[schedule.RowAt(position)];
                var predicted = Decide(inventory, row, new IntWeights(liveWeights), _mask, scores);
                var gold = IndexOf(row.Candidates, row.LabelIndex);
                if (predicted == gold)
                {
                    continue;
                }

                Update(liveWeights, liveSums, row, inventory, row.Candidates[gold], +1, currentStep);
                Update(liveWeights, liveSums, row, inventory, row.Candidates[predicted], -1, currentStep);
            }

            Quantize(weights, sums, step, deployable);
            if (separate && tailStep > 0)
            {
                Quantize(tailWeights, tailSums, tailStep, tailDeployable);
                for (var bucket = 0; bucket < deployable.Length; bucket++)
                {
                    if (deployable[bucket] == 0)
                    {
                        deployable[bucket] = tailDeployable[bucket];
                    }
                }
            }

            onEpoch(new EpochWeights(epoch, deployable));
        }
    }

    /// <summary>
    ///     Gets the order in which training visits the rows in each epoch, as row ids and repeat numbers.
    /// </summary>
    /// <remarks>
    ///     Training needs no such list; it exists so that the visiting order, which determines the learned weights,
    ///     can be inspected and its properties (repeatability, and for the keyed order the stability of the existing
    ///     rows' relative order when rows are added) verified directly. It replays exactly the schedule
    ///     <see cref="Train"/> uses, without training. The settings are validated; the overflow bound is not checked
    ///     because nothing is computed with weights.
    /// </remarks>
    /// <param name="corpus">The corpus. Must not be null.</param>
    /// <param name="settings">The settings; the seed, the natural-row weight, the epoch count and the order are used. Must not be null and valid.</param>
    /// <param name="prefixRowCount">The number of leading training-file rows of the positional prefix of the positional-then-keyed order.</param>
    /// <returns>One list per epoch, in visiting order, of the row id and the repeat number (0 for the first visit of the row in the epoch).</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidDataException">The settings are out of range.</exception>
    internal static IReadOnlyList<IReadOnlyList<(string Id, int Repeat)>> VisitOrder(TrainingCorpus corpus, TrainingSettings settings, int prefixRowCount = TrainingSettings.PositionalPrefixRows)
    {
        ArgumentNullException.ThrowIfNull(corpus);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();

        var (used, prefixRows) = UsedRows(corpus, prefixRowCount);
        var schedule = new VisitSchedule(used, prefixRows, settings);
        var epochs = new List<IReadOnlyList<(string Id, int Repeat)>>(settings.MaxEpochs);
        for (var epoch = 1; epoch <= settings.MaxEpochs; epoch++)
        {
            schedule.NextEpoch();
            var visits = new List<(string Id, int Repeat)>(schedule.Count);
            for (var position = 0; position < schedule.Count; position++)
            {
                visits.Add((used[schedule.RowAt(position)].Row.Id, schedule.RepeatAt(position)));
            }

            epochs.Add(visits);
        }

        return epochs;
    }

    /// <summary>
    ///     Computes the sort key of one visit in the keyed visiting order.
    /// </summary>
    /// <remarks>
    ///     The key is a chain of SplitMix64 output mixes (the first output of <see cref="DeterministicRandom"/> for a
    ///     given state): the seed, then the epoch, the row-id hash and the repeat number, each combined by exclusive or
    ///     and mixed again. It depends on nothing but these four values, so a row keeps its key, and therefore its
    ///     place relative to every other existing row, when rows are added to or removed from the corpus; and a
    ///     different seed or epoch gives an unrelated order.
    /// </remarks>
    /// <param name="seed">The training seed.</param>
    /// <param name="epoch">The epoch, from 1.</param>
    /// <param name="idHash">The 64-bit FNV-1a hash of the row id (see <see cref="RowIdHash"/>).</param>
    /// <param name="repeat">The repeat number of the visit within the epoch, from 0.</param>
    /// <returns>The key; visits are taken in increasing key order.</returns>
    internal static ulong VisitKey(ulong seed, int epoch, ulong idHash, int repeat)
    {
        var key = Mix(seed);
        key = Mix(key ^ (ulong)epoch);
        key = Mix(key ^ idHash);
        return Mix(key ^ (ulong)repeat);
    }

    /// <summary>
    ///     Computes the 64-bit FNV-1a hash of a row id over its UTF-8 bytes.
    /// </summary>
    /// <remarks>
    ///     The row id, not the row's position, identifies a row in the keyed order, so the hash must be a fixed,
    ///     platform-independent function of the id text; FNV-1a (offset basis 14695981039346656037, prime
    ///     1099511628211) is such a function.
    /// </remarks>
    /// <param name="id">The row id. Must not be null.</param>
    /// <returns>The hash.</returns>
    internal static ulong RowIdHash(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        const ulong OffsetBasis = 14695981039346656037UL;
        const ulong Prime = 1099511628211UL;
        var hash = OffsetBasis;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(id))
        {
            hash = unchecked((hash ^ b) * Prime);
        }

        return hash;
    }

    /// <summary>
    ///     Mixes a 64-bit value: the first SplitMix64 output of a generator whose state is the value.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The mixed value.</returns>
    private static ulong Mix(ulong value) => new DeterministicRandom(value).NextUInt64();

    /// <summary>
    ///     Selects the rows that carry signal: aligned rows whose form has more than one candidate reading.
    /// </summary>
    /// <param name="corpus">The corpus.</param>
    /// <param name="prefixRowCount">The number of leading training-file rows of the positional prefix.</param>
    /// <returns>
    ///     The rows, in training-file order, and how many of them come from the first
    ///     <paramref name="prefixRowCount"/> rows of the training file (the positional prefix of the
    ///     positional-then-keyed order).
    /// </returns>
    private static (List<PreparedRow> Rows, int PrefixRows) UsedRows(TrainingCorpus corpus, int prefixRowCount)
    {
        var used = new List<PreparedRow>();
        var prefix = 0;
        for (var i = 0; i < corpus.Train.Count; i++)
        {
            var row = corpus.Train[i];
            if (row.IsAligned && row.IsAmbiguous)
            {
                used.Add(row);
                prefix += i < prefixRowCount ? 1 : 0;
            }
        }

        return (used, prefix);
    }

    /// <summary>
    ///     Finds a reading in a candidate list.
    /// </summary>
    /// <param name="candidates">The candidates.</param>
    /// <param name="reading">The reading index.</param>
    /// <returns>The position, which exists because the row was validated.</returns>
    private static int IndexOf(IReadOnlyList<int> candidates, int reading)
    {
        for (var i = 0; i < candidates.Count; i++)
        {
            if (candidates[i] == reading)
            {
                return i;
            }
        }

        throw new InvalidOperationException("The label is not a candidate.");
    }

    /// <summary>
    ///     Adds a delta to every bucket one candidate's features select, once per feature occurrence.
    /// </summary>
    /// <param name="weights">The current weights.</param>
    /// <param name="sums">The time-weighted sums of the updates.</param>
    /// <param name="row">The row.</param>
    /// <param name="inventory">The inventory that supplies the salts.</param>
    /// <param name="reading">The candidate reading.</param>
    /// <param name="delta">The change, +1 or -1.</param>
    /// <param name="step">The current step number.</param>
    private void Update(int[] weights, long[] sums, PreparedRow row, ReadingInventory inventory, int reading, int delta, long step)
    {
        var label = LegacyHashing.LabelSalt(inventory, reading);
        foreach (var feature in row.Features)
        {
            var bucket = LegacyHashing.Bucket(feature, label, _mask);
            weights[bucket] = checked(weights[bucket] + delta);
            sums[bucket] = checked(sums[bucket] + (delta * step));
        }
    }

    /// <summary>
    ///     Averages, scales, rounds, clamps and prunes the weights.
    /// </summary>
    /// <param name="weights">The current weights.</param>
    /// <param name="sums">The time-weighted sums.</param>
    /// <param name="steps">The number of steps so far.</param>
    /// <param name="result">Receives the deployable weights.</param>
    private void Quantize(int[] weights, long[] sums, long steps, short[] result)
    {
        var scale = (long)_settings.Scale;
        for (var bucket = 0; bucket < weights.Length; bucket++)
        {
            if (weights[bucket] == 0 && sums[bucket] == 0)
            {
                result[bucket] = 0;
                continue;
            }

            // The exact average of the post-step weights, scaled: scale * ((T + 1) W - U) / T, rounded half away from
            // zero. Checked: the constructor's bound makes overflow impossible, and this turns any flaw in that
            // derivation into an exception rather than a silently corrupted weight.
            var numerator = checked(scale * (((steps + 1) * weights[bucket]) - sums[bucket]));
            var magnitude = checked((2 * Math.Abs(numerator)) + steps) / (2 * steps);
            var rounded = (int)Math.Min(magnitude, MaxWeight);
            if (rounded <= _settings.PruneThreshold)
            {
                rounded = 0;
            }

            result[bucket] = (short)(numerator < 0 ? -rounded : rounded);
        }
    }

    /// <summary>The live integer weights as a weight source.</summary>
    /// <param name="Weights">The weights by bucket.</param>
    private readonly record struct IntWeights(int[] Weights) : LegacyHashing.IWeightSource
    {
        /// <inheritdoc/>
        public int GetWeight(uint bucket) => Weights[bucket];
    }

    /// <summary>
    ///     The visits of one training run (each used row as many times per epoch as its weight says) and their order
    ///     in the current epoch.
    /// </summary>
    /// <remarks>
    ///     The visits are listed once, in training-file order with the repeats of a row together. The positional order
    ///     shuffles the list of visit positions in place at the start of every epoch with one generator seeded once,
    ///     exactly the schedule of the first trained models. The keyed order sorts the visits by
    ///     <see cref="VisitKey"/> afresh each epoch, ties going to the ordinal row id, then the repeat number, then
    ///     the file position (the last only for duplicate ids, which the data checks forbid), so the order is total
    ///     and the sort deterministic. Not thread-safe; one instance belongs to one run.
    /// </remarks>
    private sealed class VisitSchedule
    {
        /// <summary>The row index (into the used rows) of each visit.</summary>
        private readonly int[] _rowOf;

        /// <summary>The repeat number of each visit.</summary>
        private readonly int[] _repeatOf;

        /// <summary>The visit indexes in the current epoch's order.</summary>
        private readonly int[] _schedule;

        /// <summary>The row ids, by row index, for the keyed tie-break.</summary>
        private readonly string[] _ids;

        /// <summary>The row-id hashes, by row index, for the keyed order.</summary>
        private readonly ulong[] _idHashes;

        /// <summary>The keys of the visits in the current epoch (keyed order only).</summary>
        private readonly ulong[] _keys;

        /// <summary>The settings.</summary>
        private readonly TrainingSettings _settings;

        /// <summary>The generator of the positional shuffle.</summary>
        private readonly DeterministicRandom _random;

        /// <summary>The number of visits of the positional prefix (the positional-then-keyed order only).</summary>
        private readonly int _prefixVisits;

        /// <summary>The prefix visits in their current shuffled order, created by the first epoch (the positional-then-keyed order only).</summary>
        private int[]? _head;

        /// <summary>The current epoch, from 1 after the first <see cref="NextEpoch"/>.</summary>
        private int _epoch;

        /// <summary>
        ///     Initializes the visits of the used rows.
        /// </summary>
        /// <param name="used">The used rows, in training-file order.</param>
        /// <param name="prefixRows">How many of the first used rows belong to the positional prefix of the positional-then-keyed order.</param>
        /// <param name="settings">The validated settings.</param>
        public VisitSchedule(IReadOnlyList<PreparedRow> used, int prefixRows, TrainingSettings settings)
        {
            _settings = settings;
            _random = new DeterministicRandom(settings.Seed);
            _ids = new string[used.Count];
            _idHashes = new ulong[used.Count];
            var rows = new List<int>();
            var repeats = new List<int>();
            for (var i = 0; i < used.Count; i++)
            {
                _ids[i] = used[i].Row.Id;
                _idHashes[i] = RowIdHash(_ids[i]);
                var count = used[i].Row.IsNatural ? settings.NaturalWeight : 1;
                if (settings.RowOrder == RowVisitingOrder.PositionalThenKeyed && i >= prefixRows)
                {
                    count = TrainingSettings.TailVisitsPerEpoch;
                }
                for (var r = 0; r < count; r++)
                {
                    rows.Add(i);
                    repeats.Add(r);
                }

                if (i == prefixRows - 1)
                {
                    _prefixVisits = rows.Count;
                }
            }

            _rowOf = [.. rows];
            _repeatOf = [.. repeats];
            _schedule = new int[_rowOf.Length];
            for (var v = 0; v < _schedule.Length; v++)
            {
                _schedule[v] = v;
            }

            _keys = new ulong[_rowOf.Length];
        }

        /// <summary>Gets the number of visits per epoch.</summary>
        public int Count => _schedule.Length;

        /// <summary>
        ///     Gets the row index of the visit at a position of the current epoch.
        /// </summary>
        /// <param name="position">The position, from 0.</param>
        /// <returns>The index into the used rows.</returns>
        public int RowAt(int position) => _rowOf[_schedule[position]];

        /// <summary>
        ///     Gets the repeat number of the visit at a position of the current epoch.
        /// </summary>
        /// <param name="position">The position, from 0.</param>
        /// <returns>The repeat number, from 0.</returns>
        public int RepeatAt(int position) => _repeatOf[_schedule[position]];

        /// <summary>
        ///     Tells whether the visit at a position of the current epoch belongs to a row added after the positional
        ///     prefix (the positional-then-keyed order only).
        /// </summary>
        /// <remarks>
        ///     Such a visit trains a perceptron of its own (see <see cref="Train"/>), so the weights that the earlier
        ///     rows learn, and their average, are exactly what training on the prefix alone gives.
        /// </remarks>
        /// <param name="position">The position, from 0.</param>
        /// <returns><see langword="true"/> for a visit of a row after the prefix.</returns>
        public bool IsTail(int position) =>
            _settings.RowOrder == RowVisitingOrder.PositionalThenKeyed && _schedule[position] >= _prefixVisits;

        /// <summary>
        ///     Advances to the next epoch and orders its visits.
        /// </summary>
        public void NextEpoch()
        {
            _epoch++;
            if (_settings.RowOrder == RowVisitingOrder.Positional)
            {
                // The shuffle continues from the previous epoch's order with the same generator.
                _random.Shuffle(_schedule.AsSpan());
                return;
            }

            if (_settings.RowOrder == RowVisitingOrder.PositionalThenKeyed)
            {
                OrderTailThenPrefix();
                return;
            }

            // Keyed: every visit's key depends only on the seed, the epoch, its row id and its repeat number.
            for (var v = 0; v < _keys.Length; v++)
            {
                _keys[v] = VisitKey(_settings.Seed, _epoch, _idHashes[_rowOf[v]], _repeatOf[v]);
                _schedule[v] = v;
            }

            Array.Sort(_schedule, Compare);
        }

        /// <summary>
        ///     Orders the visits of the positional-then-keyed order for the current epoch: first the visits after the
        ///     prefix in the keyed order, then the prefix visits in their positional shuffle (one generator, the order
        ///     continuing from epoch to epoch, exactly the shuffle of a corpus of just those rows).
        /// </summary>
        /// <remarks>
        ///     A visit after the prefix has a key (see <see cref="VisitKey"/>) that depends only on the seed, the epoch,
        ///     its row id and its repeat number, so the relative order of any two visits after the prefix never depends
        ///     on how many rows are added, and the prefix visits cannot move. The visits after the prefix come first.
        /// </remarks>
        private void OrderTailThenPrefix()
        {
            _head ??= Enumerable.Range(0, _prefixVisits).ToArray();
            _random.Shuffle(_head.AsSpan());

            var tail = new int[_keys.Length - _prefixVisits];
            for (var t = 0; t < tail.Length; t++)
            {
                var v = _prefixVisits + t;
                tail[t] = v;
                _keys[v] = VisitKey(_settings.Seed, _epoch, _idHashes[_rowOf[v]], _repeatOf[v]);
            }

            Array.Sort(tail, Compare);
            tail.CopyTo(_schedule, 0);
            _head.CopyTo(_schedule, tail.Length);
        }

        /// <summary>
        ///     Compares two visits in the keyed order: key, then ordinal row id, then repeat number, then file position.
        /// </summary>
        /// <param name="a">The first visit index.</param>
        /// <param name="b">The second visit index.</param>
        /// <returns>Negative, zero or positive as <paramref name="a"/> comes first, is the same visit, or comes later.</returns>
        private int Compare(int a, int b)
        {
            var byKey = _keys[a].CompareTo(_keys[b]);
            if (byKey != 0)
            {
                return byKey;
            }

            var byId = string.CompareOrdinal(_ids[_rowOf[a]], _ids[_rowOf[b]]);
            if (byId != 0)
            {
                return byId;
            }

            var byRepeat = _repeatOf[a].CompareTo(_repeatOf[b]);
            return byRepeat != 0 ? byRepeat : a.CompareTo(b);
        }
    }
}

/// <summary>The deployable integer weights as a weight source.</summary>
/// <param name="Weights">The weights by bucket.</param>
internal readonly record struct ShortWeights(short[] Weights) : LegacyHashing.IWeightSource
{
    /// <inheritdoc/>
    public int GetWeight(uint bucket) => Weights[bucket];
}
