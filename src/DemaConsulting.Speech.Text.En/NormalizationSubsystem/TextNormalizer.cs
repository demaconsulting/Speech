using System.Text;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The English normalizer: decides, piece by piece, which spans of a text are spoken differently from how they are
///     written, and records the decisions as an <see cref="AlignedText"/>; the text itself is never rewritten.
/// </summary>
/// <remarks>
///     <para>
///     One left-to-right pass: <see cref="TextPreparer"/> folds look-alike characters (I-01), <see cref="SpanClassifier"/>
///     cuts the text into pieces and states their shape, and for each piece <see cref="DecisionTable"/> picks the
///     <see cref="Reading"/> whose cue test matches, reading the cues around it through <see cref="CueContext"/>. A reading
///     covers one or more consecutive pieces and yields disjoint spans, so the spans of a text are disjoint by construction
///     (a span can never overlap an earlier one, the defect of issue #128). Every span is built through
///     <see cref="AlignedTextBuilder"/>, which enforces the alignment contract, and carries the idea and rule that produced
///     it. <see cref="SentenceBreakPolicy"/> turns an abbreviation reading into sentence-break edits and
///     <see cref="CliticClassifier"/> classifies clitics when asked.
///     </para>
///     <para>
///     A user directive (rule 0, id <c>D-0</c>) wins over every reading for its token: Skip and Reading leave the token as
///     written, Replace is an <see cref="NormalizationKind.Override"/> span, Spell a spelled one and Pronounce a
///     <see cref="PronunciationMark"/>; the break edits of the reading the token would have had are still made, so a
///     directive never changes a sentence break. Every rule looks at a constant number of pieces around the piece it
///     decides, so the pass is linear in the text; an instance keeps no per-request state and is thread-safe.
///     </para>
///     <para>
///     Counts. A reading is <i>ambiguous</i> (<see cref="AlignedText.AmbiguousCount"/>) when a rule of the table settled it by a default although another
///     reading was possible: a slashed or dashed date valid in both orders (decided by the culture's order), a pair like <c>3/4</c> that is a fraction by default and
///     also a month and day, a bare four-digit number that a year cue would read as a year (<c>1999</c>, a cardinal by R16), an abbreviation whose prefix and suffix
///     readings both fit with no word around to decide (<c>They St.</c>). A reading is a <i>fallback</i> (<see cref="AlignedText.FallbackCount"/>) when a numeric shape is too large
///     or unreadable: a number of more than 15 digits read digit by digit, a number beyond the documented size left as written (a run of more than 64 digits, a fraction of more
///     than 32, a piece of more than <see cref="MaxNumericPieceLength"/> characters or a spoken value of more than <see cref="Verbalizers.MaxSpokenLength"/>), a group of digits too long for a date or a pair.
///     Each is counted once per reading, so the counts feed the diagnostics at no cost.
///     </para>
///     <para>
///     Chunk safety. The speech backends cut text at white space and at clause marks, so a span never covers white space, a semicolon, or a comma or colon that is not
///     between two ASCII digits (rule A5'): a reading that would cover one is cut there when it is a code-like token (<c>https://www.example.com</c> is "H T T P S", the colon
///     as written, then the rest) and left as written otherwise; a span spoken as nothing that is no dropped span is left out as well.
///     </para>
/// </remarks>
internal sealed class TextNormalizer
{
    /// <summary>The number of pieces visited between two cancellation checks.</summary>
    internal const int CancellationCheckInterval = 256;

    /// <summary>The longest piece that starts with a digit that is read as a number; a longer one is left as written and counted as a numeric fallback.</summary>
    internal const int MaxNumericPieceLength = 256;

    /// <summary>The lazily created default engine; creation loads the embedded word lists.</summary>
    private static readonly Lazy<TextNormalizer> DefaultEngine =
        new(static () => new TextNormalizer(NormalizationData.Default), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The word lists.</summary>
    private readonly NormalizationData _data;

    /// <summary>An optional observer called with the index of each piece as it is visited; tests use it to cancel at an exact point.</summary>
    private readonly Action<int>? _tokenVisited;

    /// <summary>
    ///     Initializes a new instance over the given word lists.
    /// </summary>
    /// <param name="data">The word lists. Must not be null.</param>
    /// <param name="tokenVisited">
    ///     An optional observer called with the zero-based index of each piece right before it is processed; a test seam
    ///     (production passes null).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    internal TextNormalizer(NormalizationData data, Action<int>? tokenVisited = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        _data = data;
        _tokenVisited = tokenVisited;
    }

    /// <summary>
    ///     Gets the engine over the embedded word lists, created once on first use.
    /// </summary>
    internal static TextNormalizer Default => DefaultEngine.Value;

    /// <summary>
    ///     Normalizes one text.
    /// </summary>
    /// <param name="text">
    ///     The text, in which every audio-tag placeholder has already been replaced by a space. Must not be null. Offsets of
    ///     the result index exactly this string.
    /// </param>
    /// <param name="tokens">
    ///     The tokens of the text in order, non-overlapping and inside the text, with
    ///     <see cref="NormalizationToken.StartsSentence"/> set on the first token of each tokenizer sentence. The tokens are
    ///     used for directives, sentence starts and sentence breaks only; the classification does not depend on them.
    /// </param>
    /// <param name="classifyClitics">Whether to record the grammatical role of each clitic; off on the hot path.</param>
    /// <param name="cancellationToken">Checked before any work and every <see cref="CancellationCheckInterval"/> pieces.</param>
    /// <param name="directives">
    ///     User overrides already resolved to token indices, strictly ascending; empty (the default) when there are none. A
    ///     directive wins for the spoken form of its token but never changes a sentence break; one whose token was consumed by
    ///     an earlier multi-piece reading is ignored and counted.
    /// </param>
    /// <param name="dateOrder">
    ///     The day/month order of an ambiguous slash or dash numeric date; month first by default. This method never reads
    ///     the ambient culture: the caller resolves the order.
    /// </param>
    /// <returns>The aligned result; its spans, break edits and clitic marks all index <paramref name="text"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException">A token is empty, out of order or outside the text, or a directive names a token that does not exist or is not in strictly ascending order.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
    internal AlignedText Normalize(string text, ReadOnlySpan<NormalizationToken> tokens, bool classifyClitics, CancellationToken cancellationToken, ReadOnlySpan<TokenDirective> directives = default, DateFieldOrder dateOrder = DateFieldOrder.MonthFirst)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();

        // The pass indexes the text through the tokens, so a malformed token list is rejected up front. Start is checked
        // against the text length and Length against what remains after it, so the range is validated without computing
        // Start + Length (which can overflow for a hostile token and wrap around to look in bounds).
        var previousEnd = 0;
        foreach (var token in tokens)
        {
            if (token.Length <= 0 || token.Start < previousEnd || token.Start > text.Length || token.Length > text.Length - token.Start)
            {
                throw new ArgumentException("A token is empty, out of order or outside the text.", nameof(tokens));
            }

            previousEnd = token.End;
        }

        // Directives index the token list: strictly ascending and in range (no arithmetic on them)
        var previousIndex = -1;
        foreach (var directive in directives)
        {
            if (directive.TokenIndex <= previousIndex || directive.TokenIndex >= tokens.Length)
            {
                throw new ArgumentException("A directive names a token that does not exist or is out of order.", nameof(directives));
            }

            previousIndex = directive.TokenIndex;
        }

        // Prepare, classify, then decide piece by piece in one pass
        var prepared = TextPreparer.Prepare(text);
        var pieces = SpanClassifier.Classify(prepared.View, cancellationToken);
        var cue = new CueContext(_data, prepared.View, pieces, SentenceStarts(prepared.View, pieces, tokens), dateOrder);
        var builder = new AlignedTextBuilder(text);
        var pass = new Pass(this, text, tokens, directives, builder, cancellationToken, pieces, cue, prepared.Runs);
        pass.Run();
        if (classifyClitics)
        {
            CliticClassifier.Mark(_data, text, tokens, directives, builder);
        }

        return builder.Build();
    }

    /// <summary>
    ///     Finds which pieces start a sentence: the first piece, and each piece where a token that the tokenizer started a sentence with begins.
    /// </summary>
    /// <param name="view">The prepared text.</param>
    /// <param name="pieces">The pieces in order.</param>
    /// <param name="tokens">The tokens in order.</param>
    /// <returns>One flag per piece.</returns>
    private static bool[] SentenceStarts(string view, List<Piece> pieces, ReadOnlySpan<NormalizationToken> tokens)
    {
        var starts = new bool[pieces.Count];
        var token = 0;
        for (var i = 0; i < pieces.Count; i++)
        {
            while (token < tokens.Length && tokens[token].Start < pieces[i].Start)
            {
                token++;
            }

            starts[i] = i == 0 || (token < tokens.Length && tokens[token].Start == pieces[i].Start && tokens[token].StartsSentence)
                || (starts[i - 1] && IsOpeningMarkBefore(view, pieces[i - 1], pieces[i]));
        }

        return starts;
    }

    /// <summary>
    ///     Tells whether a piece is a single opening quote or bracket that directly touches the next piece: the tokenizer starts the sentence with the quote
    ///     (<c>"Choose A, B or C"</c>) but the classifier splits it off, so the word after it starts the sentence too.
    /// </summary>
    /// <param name="view">The prepared text.</param>
    /// <param name="mark">The piece before.</param>
    /// <param name="next">The piece after.</param>
    /// <returns><see langword="true"/> for an opening mark that touches <paramref name="next"/>.</returns>
    private static bool IsOpeningMarkBefore(string view, Piece mark, Piece next) =>
        mark.Shape == PieceShape.Punct && mark.Length == 1 && mark.Start + 1 == next.Start && view[mark.Start] is '"' or '\'' or '(' or '[' or '{' or '\u201C' or '\u2018' or '\u00AB';

    /// <summary>
    ///     The state and steps of one normalization pass. A ref struct because it holds the token spans; it lives on the
    ///     caller's stack and is never shared, which keeps the engine itself free of per-request state.
    /// </summary>
    private ref struct Pass
    {
        /// <summary>The owning engine, for its test seam.</summary>
        private readonly TextNormalizer _owner;

        /// <summary>The text being normalized (the original, not the folded view; the offsets are the same).</summary>
        private readonly string _text;

        /// <summary>The tokens of the text.</summary>
        private readonly ReadOnlySpan<NormalizationToken> _tokens;

        /// <summary>The user directives, resolved to token indices, strictly ascending.</summary>
        private readonly ReadOnlySpan<TokenDirective> _directives;

        /// <summary>The collector of the pass's decisions.</summary>
        private readonly AlignedTextBuilder _builder;

        /// <summary>The cancellation token.</summary>
        private readonly CancellationToken _cancellationToken;

        /// <summary>The pieces of the text.</summary>
        private readonly List<Piece> _pieces;

        /// <summary>The context the decision table reads its cues from.</summary>
        private readonly CueContext _cue;

        /// <summary>The runs of invisible characters, ascending.</summary>
        private readonly IReadOnlyList<InvisibleRun> _runs;

        /// <summary>Whether the text ends with a sentence mark (closing quotes and brackets and white space aside).</summary>
        private readonly bool _endsTerminated;

        /// <summary>The index of the first directive not yet applied or ignored.</summary>
        private int _directiveCursor;

        /// <summary>The end of the last token a directive claimed; pieces that start before it are skipped.</summary>
        private int _claimedEnd;

        /// <summary>The index of the first invisible run not yet emitted.</summary>
        private int _runCursor;

        /// <summary>The number of pieces visited, for the periodic cancellation check.</summary>
        private int _visited;

        /// <summary>
        ///     Initializes a new pass.
        /// </summary>
        /// <param name="owner">The owning engine.</param>
        /// <param name="text">The text.</param>
        /// <param name="tokens">The validated tokens.</param>
        /// <param name="directives">The validated directives.</param>
        /// <param name="builder">The collector of decisions.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="pieces">The classified pieces.</param>
        /// <param name="cue">The cue context over the pieces.</param>
        /// <param name="runs">The invisible runs of the text.</param>
        internal Pass(TextNormalizer owner, string text, ReadOnlySpan<NormalizationToken> tokens, ReadOnlySpan<TokenDirective> directives, AlignedTextBuilder builder, CancellationToken cancellationToken, List<Piece> pieces, CueContext cue, IReadOnlyList<InvisibleRun> runs)
        {
            _owner = owner;
            _text = text;
            _tokens = tokens;
            _directives = directives;
            _builder = builder;
            _cancellationToken = cancellationToken;
            _pieces = pieces;
            _cue = cue;
            _runs = runs;
            _endsTerminated = EndsTerminated(text) && !EndsInAbbreviation(cue);
            _directiveCursor = 0;
            _claimedEnd = 0;
            _runCursor = 0;
            _visited = 0;
        }

        /// <summary>
        ///     Walks every piece once, applying the reading the decision table picks.
        /// </summary>
        internal void Run()
        {
            var index = 0;
            while (index < _pieces.Count)
            {
                // Look at the cancellation token periodically; the interval counts visited pieces, so a multi-piece reading cannot skip a check
                CountVisited();
                _owner._tokenVisited?.Invoke(index);
                var next = ProcessPiece(index);
                for (var consumed = index + 1; consumed < next; consumed++)
                {
                    CountVisited();
                }

                index = next;
            }

            // Invisible characters after the last span, then the directives that named no piece
            FlushInvisible(int.MaxValue);
            for (; _directiveCursor < _directives.Length; _directiveCursor++)
            {
                _builder.CountOverrideIgnored();
            }
        }

        /// <summary>Tells whether text ends with a sentence mark, looking past white space, closing quotes and brackets.</summary>
        private static bool EndsTerminated(string text)
        {
            var end = text.Length;
            while (end > 0 && (char.IsWhiteSpace(text[end - 1]) || text[end - 1] is ')' or ']' or '}' or '"' or '\'' or '\u201D' or '\u2019' or '\u00BB'))
            {
                end--;
            }

            return end > 0 && text[end - 1] is '.' or '!' or '?' or '\u2026';
        }

        /// <summary>Tells whether the text ends with a unit, month or weekday abbreviation and its period (<c>1 ft.</c>, <c>15 Mar.</c>), which makes it no complete sentence.</summary>
        private static bool EndsInAbbreviation(CueContext cue)
        {
            var last = cue.Count - 1;
            if (last < 1 || cue[last].Shape != PieceShape.Punct || cue.Text[cue[last].Start] != '.' || !cue.TouchesNext(last - 1))
            {
                return false;
            }

            var word = cue.Word(last - 1);
            return cue.Data.GetUnits(word).Count > 0 || cue.Data.TryGetCalendar(word + ".", out _);
        }

        /// <summary>
        ///     Counts one visited piece and checks the cancellation token at every <see cref="CancellationCheckInterval"/>th one.
        /// </summary>
        private void CountVisited()
        {
            _visited++;
            if (_visited % CancellationCheckInterval == 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();
            }
        }

        /// <summary>
        ///     Decides and applies the piece at <paramref name="index"/>: a user directive first (rule 0), otherwise the decision table.
        /// </summary>
        /// <param name="index">The piece's index.</param>
        /// <returns>The index of the next piece still to be processed.</returns>
        private int ProcessPiece(int index)
        {
            var piece = _pieces[index];
            if (piece.Start < _claimedEnd)
            {
                return index + 1;
            }

            // A directive whose token starts before this piece was consumed by an earlier multi-piece reading: the reading is
            // atomic and wins, so the directive is ignored and counted
            while (_directiveCursor < _directives.Length && DirectiveToken(_directiveCursor).Start < piece.Start)
            {
                _builder.CountOverrideIgnored();
                _directiveCursor++;
            }

            var reading = IsOversizedNumber(piece) ? Reading.Leave("I-43", "T-15.default") with { Fallback = true } : DecisionTable.Decide(_cue, index);
            if (_directiveCursor < _directives.Length && DirectiveToken(_directiveCursor).Start < piece.End)
            {
                // A directive changes how the word is spoken, never where a sentence ends: the break edits the piece would have had are still made
                ApplyBreakEdits(reading);
                ApplyDirectives(piece);
                return index + 1;
            }

            return ApplyReading(index, reading);
        }

        /// <summary>
        ///     Gets the token a directive names.
        /// </summary>
        /// <param name="directive">The index into the directive list.</param>
        /// <returns>The token.</returns>
        private readonly NormalizationToken DirectiveToken(int directive) => _tokens[_directives[directive].TokenIndex];

        /// <summary>
        ///     Makes the sentence-break edits of an abbreviation reading without emitting anything.
        /// </summary>
        /// <param name="reading">The reading.</param>
        /// <returns><see langword="true"/> when the period ends the sentence and stays outside the abbreviation's span.</returns>
        private readonly bool ApplyBreakEdits(in Reading reading) =>
            reading.Role is { } role
            && reading.PeriodEnd >= 0
            && SentenceBreakPolicy.Apply(_text, _tokens, reading.PeriodEnd, role, reading.ContinuesName, _builder);

        /// <summary>
        ///     Emits a reading: its break edits and counts, then its spans.
        /// </summary>
        /// <param name="index">The index of the reading's first piece.</param>
        /// <param name="reading">The reading.</param>
        /// <returns>The index of the next piece still to be processed.</returns>
        private int ApplyReading(int index, in Reading reading)
        {
            var next = index + Math.Clamp(reading.Pieces, 1, _pieces.Count - index);

            // A reading is counted even when it leaves the text as written (a numeric shape beyond the size limits is a fallback, whatever reading produced it)
            if (reading.Ambiguous)
            {
                _builder.CountAmbiguous();
            }

            var oversized = HasOversizedNumber(reading.Spans);
            if (reading.Fallback || oversized)
            {
                _builder.CountFallback();
            }

            if (reading.Spans is not { Length: > 0 } spans || oversized)
            {
                // A word reading changes nothing but the break
                ApplyBreakEdits(reading);
                return next;
            }

            // The abbreviation period is absorbed into the span unless it ends the sentence
            if (ApplyBreakEdits(reading) && spans[^1].End == reading.PeriodEnd && spans[^1].Length > 1)
            {
                spans = [.. spans[..^1], spans[^1] with { Length = spans[^1].Length - 1 }];
            }

            spans = KeepChunkSafe(spans);

            // Two spans that touch leave the separating space to the later one, so there is exactly one space between them
            for (var i = 0; i < spans.Length; i++)
            {
                var touchesNext = i + 1 < spans.Length && spans[i + 1].Start == spans[i].End;
                Emit(spans[i].Start, spans[i].Length, spans[i].Spoken, spans[i].Kind, null, reading.IdeaId, reading.RuleId, !touchesNext);
            }

            return next;
        }

        /// <summary>
        ///     Tells whether a piece is a number written beyond the documented size: a piece that starts with a digit (after a glued sign) and is longer than
        ///     <see cref="MaxNumericPieceLength"/> characters, holds more than <see cref="Verbalizers.MaxSpelledDigits"/> digits in a row or more than
        ///     <see cref="Verbalizers.MaxFractionDigits"/> after a decimal point. Such a piece is left as written and counted as a numeric fallback, so no spoken value outgrows
        ///     <see cref="Verbalizers.MaxSpokenLength"/> and a hostile token costs no more than one scan.
        /// </summary>
        /// <param name="piece">The piece.</param>
        /// <returns><see langword="true"/> for a number too large to read.</returns>
        private readonly bool IsOversizedNumber(Piece piece)
        {
            var text = _cue.Text;
            var from = piece.Start + piece.PrefixLength;
            if (from >= piece.End || !(char.IsAsciiDigit(text[from]) || (text[from] == '.' && from + 1 < piece.End && char.IsAsciiDigit(text[from + 1]))))
            {
                return false;
            }

            if (piece.End - from > MaxNumericPieceLength)
            {
                return true;
            }

            var run = 0;
            for (var i = from; i < piece.End; i++)
            {
                run = char.IsAsciiDigit(text[i]) ? run + 1 : 0;
                if (run > Verbalizers.MaxSpelledDigits || (run > Verbalizers.MaxFractionDigits && i - run >= 0 && text[i - run] == '.'))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        ///     Tells whether a span of a number, date, amount or unit has more spoken characters than <see cref="Verbalizers.MaxSpokenLength"/>.
        /// </summary>
        /// <param name="spans">The spans of a reading.</param>
        /// <returns><see langword="true"/> when one of them is too long.</returns>
        private static bool HasOversizedNumber(ReadSpan[]? spans)
        {
            foreach (var span in spans ?? [])
            {
                if (span.Kind is NormalizationKind.Number or NormalizationKind.Currency or NormalizationKind.DateTime or NormalizationKind.Unit && span.Spoken.Length > Verbalizers.MaxSpokenLength)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        ///     Enforces the chunk-safety rule (A5') and the alignment contract's rule on empty values over the spans of a reading: a span that is spoken as nothing but is not a
        ///     dropped one is left out (its text stays as written), and a span that covers white space, a semicolon, or a comma or colon that is not between digits is cut at those
        ///     characters when its words are those of a code-like token (<see cref="DialectReadings.SplitAtBarriers"/>) and left out otherwise.
        /// </summary>
        /// <param name="spans">The spans of a reading, ascending and disjoint.</param>
        /// <returns>The spans that may be emitted, ascending and disjoint; <paramref name="spans"/> itself when nothing had to change.</returns>
        private readonly ReadSpan[] KeepChunkSafe(ReadSpan[] spans)
        {
            List<ReadSpan>? kept = null;
            for (var i = 0; i < spans.Length; i++)
            {
                var span = spans[i];
                var blank = span.Kind != NormalizationKind.Dropped && (string.IsNullOrWhiteSpace(span.Spoken) || (span.Kind != NormalizationKind.Override && !ChunkSafety.IsSpeakable(span.Spoken)));
                if (!blank && ChunkSafety.IsSafe(_text, span.Start, span.Length))
                {
                    kept?.Add(span);
                    continue;
                }

                kept ??= [.. spans.Take(i)];
                if (!blank && DialectReadings.SplitAtBarriers(_owner._data, _cue.Text, span) is { } parts)
                {
                    var text = _text;
                    kept.AddRange(parts.Where(part => ChunkSafety.IsSafe(text, part.Start, part.Length)));
                }
            }

            return kept is null ? spans : [.. kept];
        }

        /// <summary>
        ///     Applies the directives whose tokens start inside a piece.
        /// </summary>
        /// <param name="piece">The piece.</param>
        private void ApplyDirectives(Piece piece)
        {
            while (_directiveCursor < _directives.Length && DirectiveToken(_directiveCursor).Start < piece.End)
            {
                var token = DirectiveToken(_directiveCursor);
                var directive = _directives[_directiveCursor++];
                if (ApplyDirective(token, directive))
                {
                    _builder.CountOverrideApplied();
                }
                else
                {
                    _builder.CountOverrideIgnored();
                }

                _claimedEnd = Math.Max(_claimedEnd, token.End);
            }
        }

        /// <summary>
        ///     Applies one directive to its token.
        /// </summary>
        /// <param name="token">The token the directive names.</param>
        /// <param name="directive">The directive.</param>
        /// <returns>
        ///     <see langword="true"/> when the directive was applied; <see langword="false"/> for a defective one (a spell-out whose token is
        ///     not made of ASCII letters only, or a replacement or pronunciation without a value), in which case the token is spoken as written.
        /// </returns>
        private bool ApplyDirective(NormalizationToken token, TokenDirective directive)
        {
            switch (directive.Kind)
            {
                case TokenDirectiveKind.Skip:
                case TokenDirectiveKind.Reading:
                    // Nothing is emitted: the token is spoken as written (a reading directive only concerns the analyzer's reading annotation)
                    return true;

                case TokenDirectiveKind.Replace when !string.IsNullOrEmpty(directive.Value):
                    Emit(token.Start, token.Length, directive.Value, NormalizationKind.Override, false, DirectiveRuleId, DirectiveRuleId, true);
                    return true;

                case TokenDirectiveKind.Spell when IsAsciiLetters(token.In(_text)):
                    Emit(token.Start, token.Length, Verbalizers.Letters(token.In(_text)), NormalizationKind.Override, true, DirectiveRuleId, DirectiveRuleId, true);
                    return true;

                case TokenDirectiveKind.Pronounce when !string.IsNullOrEmpty(directive.Value):
                    FlushInvisible(token.Start);
                    _builder.AddPronunciation(new PronunciationMark(token.Start, token.Length, directive.Value));
                    return true;

                default:
                    // A directive without its value, or a spell-out of a token that is not ASCII letters, is defective: the token is left as written
                    return false;
            }
        }

        /// <summary>
        ///     Tells whether characters are non-empty and ASCII letters only.
        /// </summary>
        /// <param name="letters">The characters.</param>
        /// <returns><see langword="true"/> for one or more ASCII letters.</returns>
        private static bool IsAsciiLetters(ReadOnlySpan<char> letters)
        {
            if (letters.IsEmpty)
            {
                return false;
            }

            foreach (var c in letters)
            {
                if (!char.IsAsciiLetter(c))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        ///     Adds one span, after the invisible characters before it, giving the replacement the sentence-initial capital (I-67) and
        ///     one separating space where a letter or digit touches the span or the previous replacement ends with a letter (A6).
        /// </summary>
        /// <param name="start">The span's start.</param>
        /// <param name="length">The span's length.</param>
        /// <param name="spoken">The replacement before capital and padding.</param>
        /// <param name="kind">What produced the replacement.</param>
        /// <param name="spelled">Whether the replacement is spoken by letter name; <see langword="null"/> decides by shape (a letter sequence <c>[A-Z]( [A-Z])*</c> that is no override).</param>
        /// <param name="ideaId">The idea that produced the words.</param>
        /// <param name="ruleId">The rule that decided.</param>
        /// <param name="allowRightPad">Whether the right-hand separating space may be added; false where the next span touches this one.</param>
        private void Emit(int start, int length, string spoken, NormalizationKind kind, bool? spelled, string ideaId, string ruleId, bool allowRightPad)
        {
            FlushInvisible(start);

            // An emoji glued between two words or digits is silent, but it keeps them apart: it is spoken as one space (R68)
            if (kind == NormalizationKind.Dropped && ruleId == "T-12.3" && Rune.IsLetterOrDigit(RuneBefore(start)) && Rune.IsLetterOrDigit(RuneAt(start + length)))
            {
                _builder.Add(new NormalizedSpan(start, length, " ", NormalizationKind.Symbol, false) { IdeaId = ideaId, RuleId = ruleId });
                return;
            }

            var isSpelled = spelled ?? (kind != NormalizationKind.Override && SpelledGrammar.IsLetterSequence(spoken));
            if (!isSpelled && kind is not (NormalizationKind.Override or NormalizationKind.Dropped) && Verbalizers.SplitLetterRuns(_text.AsSpan(start, length), spoken) is { } parts)
            {
                for (var i = 0; i < parts.Count; i++)
                {
                    var (offset, partLength, partSpoken, partSpelled) = parts[i];
                    Emit(start + offset, partLength, partSpoken, partSpelled ? NormalizationKind.Initialism : kind, partSpelled, ideaId, ruleId, i == parts.Count - 1 && allowRightPad);
                }

                return;
            }

            if (!isSpelled && kind != NormalizationKind.Override && Capitalizes(start, length, spoken))
            {
                spoken = Verbalizers.CapitalizeFirst(spoken);
            }

            // A dropped span is empty and never padded; the neighbors are read as whole Unicode scalars, not UTF-16 units
            if (kind != NormalizationKind.Dropped && spoken.Length > 0)
            {
                var padLeft = char.IsLetter(spoken[0]) && (Rune.IsLetterOrDigit(RuneBefore(start)) || _builder.TouchesPreviousSpokenLetter(start));
                var padRight = allowRightPad && char.IsLetter(spoken[^1]) && Rune.IsLetterOrDigit(RuneAt(start + length));
                if (padLeft || padRight)
                {
                    spoken = (padLeft ? " " : string.Empty) + spoken + (padRight ? " " : string.Empty);
                }
            }

            _builder.Add(new NormalizedSpan(start, length, spoken, kind, isSpelled) { IdeaId = ideaId, RuleId = ruleId });
        }

        /// <summary>
        ///     Emits the spans of the invisible runs that end at or before an offset and that no span covers.
        /// </summary>
        /// <param name="upTo">The offset; runs that end after it are kept for later.</param>
        private void FlushInvisible(int upTo)
        {
            while (_runCursor < _runs.Count && _runs[_runCursor].End <= upTo)
            {
                var run = _runs[_runCursor++];
                if (run.Start >= _builder.CoveredEnd)
                {
                    // A zero-width space or soft hyphen is spoken as nothing; a joiner between two letters as one space
                    var spoken = run.IsSpace ? " " : string.Empty;
                    var kind = run.IsSpace ? NormalizationKind.Symbol : NormalizationKind.Dropped;
                    var rule = run.IsMarkup ? TextPreparer.MarkupRuleId : TextPreparer.DropRuleId;
                    if (run.IsJoin)
                    {
                        // The auxiliary is spoken as nothing and its negation as the whole word, so no white space is left before a following mark
                        if (run.IsJoinTail)
                        {
                            var hostEnd = run.Start;
                            while (hostEnd > 0 && char.IsWhiteSpace(_text[hostEnd - 1]))
                            {
                                hostEnd--;
                            }

                            var hostStart = hostEnd;
                            while (hostStart > 0 && char.IsLetter(_text[hostStart - 1]))
                            {
                                hostStart--;
                            }

                            spoken = string.Concat(_text.AsSpan(hostStart, hostEnd - hostStart), _text.AsSpan(run.Start, run.Length));
                            kind = NormalizationKind.Symbol;
                        }
                        else
                        {
                            kind = NormalizationKind.Dropped;
                        }

                        rule = TextPreparer.JoinRuleId;
                    }
                    else if (run.IsSpace)
                    {
                        rule = TextPreparer.SpaceRuleId;
                    }

                    _builder.Add(new NormalizedSpan(run.Start, run.Length, spoken, kind) { IdeaId = run.IsMarkup ? "I-02" : "I-01", RuleId = rule });
                }
            }
        }

        /// <summary>
        ///     Tells whether a replacement gets the sentence-initial capital (I-67): it starts a sentence the tokenizer did not hand back to an
        ///     abbreviation, the sentence is complete (ends with a mark, or a heading: a capitalized word follows), and the written text
        ///     is no sign (<c>+5</c>, <c>@bob</c>) and does not keep the case of its first letter (<c>macOS</c> is "mac", <c>OK</c> is "okay").
        /// </summary>
        /// <param name="start">The start of the span.</param>
        /// <param name="length">The length of the span.</param>
        /// <param name="spoken">The replacement.</param>
        /// <returns><see langword="true"/> when the first letter is capitalized.</returns>
        private readonly bool Capitalizes(int start, int length, string spoken)
        {
            if (spoken.Length == 0 || !IsSentenceStart(start) || !AfterSentenceMark(start) || _builder.IsBreakSuppressed(start))
            {
                return false;
            }

            var written = _text[start];
            var keepsCase = char.IsLower(written) ? written == spoken[0] : start + 1 < _text.Length && char.IsUpper(written) && char.IsUpper(_text[start + 1]) && char.ToUpperInvariant(spoken[0]) == written;
            if (written is '@' or '#' or '+' or '-' or '~' or '.' or '\u2212' || keepsCase)
            {
                return false;
            }

            return _endsTerminated || SentenceFollows(start) || IsHeading(start + length);
        }

        /// <summary>
        ///     Tells whether the text before an offset ends a sentence: the start of the text with no white space before the offset, or a sentence mark that is no part of an ellipsis
        ///     or dot leader, closing quotes and brackets and white space aside (a number after a paragraph with no mark or after an ellipsis starts no sentence).
        /// </summary>
        private readonly bool AfterSentenceMark(int offset)
        {
            var i = offset - 1;
            var spaced = false;
            while (i >= 0 && (char.IsWhiteSpace(_text[i]) || "\"'()[]\u201C\u201D\u2018\u2019\u00AB\u00BB".Contains(_text[i], StringComparison.Ordinal)))
            {
                spaced |= char.IsWhiteSpace(_text[i]);
                i--;
            }

            return i < 0 ? !spaced : _text[i] is '!' or '?' || (_text[i] == '.' && (i == 0 || _text[i - 1] != '.') && _builder.CoveredEnd <= i);
        }

        /// <summary>Tells whether a token that the tokenizer started a sentence with comes after the one at an offset.</summary>
        private readonly bool SentenceFollows(int offset)
        {
            for (var token = SentenceBreakPolicy.FirstTokenAtOrAfter(_tokens, offset) + 1; token < _tokens.Length; token++)
            {
                if (_tokens[token].StartsSentence)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Tells whether a capitalized word of lower-case letters (a heading: <c>1.1 Scope</c>) follows an offset after spaces.</summary>
        private readonly bool IsHeading(int offset)
        {
            var i = offset;
            while (i < _text.Length && _text[i] == ' ')
            {
                i++;
            }

            return i > offset && i + 1 < _text.Length && char.IsUpper(_text[i]) && char.IsLower(_text[i + 1]);
        }

        /// <summary>
        ///     Tells whether a span starting at an offset starts a sentence (the text's first piece, or a token the tokenizer opened a sentence with).
        /// </summary>
        /// <param name="offset">The offset.</param>
        /// <returns><see langword="true"/> for the start of a sentence.</returns>
        private readonly bool IsSentenceStart(int offset)
        {
            // Opening quotes and brackets before the span belong to the token that starts the sentence (“No. 31 Lyon Place)
            var begin = offset;
            while (begin > 0 && "\"'([\u201C\u2018\u00AB".Contains(_text[begin - 1], StringComparison.Ordinal))
            {
                begin--;
            }

            if (_pieces.Count > 0 && begin == _pieces[0].Start)
            {
                return true;
            }

            var token = SentenceBreakPolicy.FirstTokenAtOrAfter(_tokens, begin);
            return token < _tokens.Length && _tokens[token].Start == begin && _tokens[token].StartsSentence;
        }

        /// <summary>
        ///     Reads the Unicode scalar that ends immediately before an index.
        /// </summary>
        /// <param name="index">The index the scalar must end at; may be 0.</param>
        /// <returns>The scalar, or <see cref="Rune.ReplacementChar"/> when there is none or the text is malformed there.</returns>
        private readonly Rune RuneBefore(int index)
        {
            Rune.DecodeLastFromUtf16(_text.AsSpan(0, index), out var rune, out _);
            return rune;
        }

        /// <summary>
        ///     Reads the Unicode scalar that starts at an index.
        /// </summary>
        /// <param name="index">The index the scalar starts at; may be the text length.</param>
        /// <returns>The scalar, or <see cref="Rune.ReplacementChar"/> at the end of the text or where it is malformed.</returns>
        private readonly Rune RuneAt(int index)
        {
            Rune.DecodeFromUtf16(_text.AsSpan(index), out var rune, out _);
            return rune;
        }

        /// <summary>The rule id of a user directive (rule 0); a directive has no idea of the catalog.</summary>
        private const string DirectiveRuleId = "D-0";
    }
}
