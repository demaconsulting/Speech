using System.Globalization;
using System.Text;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     Decides, token by token, which spans of an English text are spoken differently from how
///     they are written, and records those decisions as an <see cref="AlignedText"/>; the text
///     itself is never rewritten.
/// </summary>
/// <remarks>
///     One linear pass over the tokens applies an ordered list of rules, the first match winning:
///     user overrides (host-supplied directives, which win over every other rule for the spoken
///     form; the sentence-break edits of the abbreviation rules are kept), invisible
///     characters, web addresses, clitics, numeric expressions, lexicon abbreviations, acronyms and
///     initialisms, identifiers that mix letters and digits, symbols and marks, and elision apostrophes. Replacements that are letter
///     sequences (initialisms, initials, meridiems) are marked as spelled, so they are annotated
///     <c>en.spell</c> rather than <c>en.norm</c>. Every rule looks at a constant
///     number of neighboring tokens, so the pass is linear in the text length whatever the text
///     contains. The rules are lexical and orthographic only; the part-of-speech tagger is never
///     consulted, so the result does not depend on which annotations the analyzer was asked for.
///     Numbers, ordinals, years, currency, percent, units, times, dates and digit groups are read
///     by <see cref="NumericExpressionRecognizer"/> (en-US only), which also reads the number of a
///     hyphenated compound (<c>12-year-old</c>) and a number with a capital letter glued to it (<c>10K</c>);
///     URLs, e-mail addresses and bare domains are read by <see cref="WebAddressRecognizer"/> and
///     identifiers such as <c>A4</c> or <c>COVID-19</c> by <see cref="AlphanumericTokenRecognizer"/>, which also
///     reads a Roman numeral from 2 to 39 after a designator noun (<c>Class III</c>) or <c>World War</c>, up to 99 after
///     <c>Super Bowl</c> and after the nouns that number the divisions of a written work (<c>Chapter XLII</c>, <c>Title IX</c>),
///     and as <i>the</i> and an ordinal when it is a regnal number (<c>Henry VIII</c>, <c>King Zog II</c>;
///     the given names and titles of rulers are a closed list), and in a name joined to it by a hyphen
///     (<c>AR-II</c>) or after the digits of an identifier (<c>SCP-045-IV</c>); every other Roman numeral (a sequel such as
///     <c>Rocky II</c>, a single letter) passes through unchanged. A lone capital <c>A</c> that labels a noun
///     (<c>Lid A</c>, <c>Plan A</c>) is marked as the spelled letter, so it is not the article.
///     Markup and the hyphen policy are deliberately not handled yet and pass
///     through untouched. An instance keeps no per-request state and is thread-safe.
/// </remarks>
internal sealed class TextNormalizer
{
    /// <summary>The number of tokens visited between two cancellation checks.</summary>
    internal const int CancellationCheckInterval = 256;

    /// <summary>The words after which an <c>'s</c> is a contraction rather than a possessive.</summary>
    private static readonly HashSet<string> ContractionHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "it", "he", "she", "that", "there", "here", "what", "who", "where", "when", "how", "why", "which",
        "everyone", "everybody", "someone", "somebody", "anyone", "anybody", "nobody", "everything",
        "something", "anything", "nothing",
    };

    /// <summary>The words that make a following <c>'s</c> mean <c>has</c>.</summary>
    private static readonly HashSet<string> HasFollowers = new(StringComparer.OrdinalIgnoreCase)
    {
        "been", "got", "gotten", "had", "done", "gone", "seen", "made", "taken", "come", "become",
    };

    /// <summary>The words that, after a noun or name, make a following <c>'s</c> a contraction.</summary>
    private static readonly HashSet<string> PossessiveContractionNext = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "not", "no", "been", "got", "gotten", "going", "gone", "being", "here", "there",
        "so", "too", "very", "all", "only", "back", "out", "up", "down", "over", "in", "on", "at",
    };

    /// <summary>The adverbs skipped when looking for the word after an <c>'s</c>.</summary>
    private static readonly HashSet<string> SkippedAfterS = new(StringComparer.OrdinalIgnoreCase)
    {
        "never", "always", "just", "already", "also", "still", "really", "now",
    };

    /// <summary>The adverbs skipped when looking for the word after a <c>'d</c>.</summary>
    private static readonly HashSet<string> SkippedAfterD = new(StringComparer.OrdinalIgnoreCase)
    {
        "never", "always", "just", "already", "also",
    };

    /// <summary>The words that make a following <c>'d</c> mean <c>had</c>.</summary>
    private static readonly HashSet<string> HadFollowers = new(StringComparer.OrdinalIgnoreCase)
    {
        "better", "been", "had", "got", "gone", "done", "seen", "taken", "made", "come",
    };

    /// <summary>The words that follow a leading apostrophe in an elision such as <c>'tis</c>.</summary>
    private static readonly HashSet<string> LeadingElisions = new(StringComparer.OrdinalIgnoreCase)
    {
        "tis", "twas", "til", "cause", "em",
    };

    /// <summary>
    ///     The articles and determiners after which a capital <c>A</c> is a letter (<c>an A</c>, <c>the A team</c>): an
    ///     article never follows one. A closed class of function words.
    /// </summary>
    private static readonly HashSet<string> LetterLabelDeterminers = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "this", "that", "my", "your", "his", "her", "our", "their", "its", "no", "every", "each", "any", "some",
    };

    /// <summary>
    ///     The grammar words and the common verbs after which a capital <c>A</c> stays the article of a title-case phrase
    ///     (<c>Have A Nice Day</c>, <c>Alice Has A Cat</c>, <c>Return Of A King</c>) when the word is capitalized in the middle of a
    ///     sentence and not a label: prepositions,
    ///     conjunctions, auxiliaries, wh-words, adverbs and the verbs that most often head such a phrase. Closed by
    ///     necessity: Text.En has no dictionary or tagger at this stage, so the verbs of a title cannot be told apart from the
    ///     nouns of a label in general; the capitalized word after the <c>A</c> catches the rest.
    /// </summary>
    private static readonly HashSet<string> LetterLabelGrammarWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "of", "in", "on", "at", "by", "for", "with", "to", "from", "as", "into", "onto", "over", "under", "about", "after",
        "before", "between", "through", "during", "without", "within", "upon", "via", "per", "than", "like", "near", "off",
        "up", "down", "out", "against", "among", "around", "behind", "beyond", "toward", "towards", "across", "along",
        "and", "or", "but", "nor", "yet", "so", "if", "when", "while", "because", "although", "though", "whether", "until",
        "is", "are", "was", "were", "be", "been", "being", "am", "has", "have", "had", "having", "do", "does", "did", "done",
        "will", "would", "can", "could", "shall", "should", "may", "might", "must",
        "what", "who", "whom", "whose", "which", "where", "why", "how", "there", "here", "then", "now", "just", "only", "also",
        "even", "still", "ever", "never", "always", "not", "such", "quite", "half", "many", "once", "rather",
        "get", "gets", "got", "make", "makes", "made", "take", "takes", "took", "give", "gives", "gave", "let", "lets",
        "see", "sees", "saw", "find", "finds", "found", "want", "wants", "need", "needs", "become", "became", "look", "looks",
        "go", "goes", "going", "come", "comes", "came", "buy", "build", "bring", "call", "play", "run", "say", "tell", "think",
        "use", "win", "write", "own", "keep", "show", "start", "put", "set", "send", "hold", "pay", "ask", "try",
        "love", "hate", "meet", "join", "choose", "pick", "read", "watch", "hear", "feel", "live", "work",
    };

    /// <summary>The lazily created default normalizer; creation loads both embedded lexicons.</summary>
    private static readonly Lazy<TextNormalizer> DefaultNormalizer =
        new(static () => new TextNormalizer(AbbreviationResolver.Default, AcronymRecognizer.Default), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The abbreviation lexicon and its context rules.</summary>
    private readonly AbbreviationResolver _abbreviations;

    /// <summary>The acronym and initialism recognizer.</summary>
    private readonly AcronymRecognizer _acronyms;

    /// <summary>An optional observer called with the index of each token as it is visited; tests use it to cancel at an exact point.</summary>
    private readonly Action<int>? _tokenVisited;

    /// <summary>
    ///     Initializes a new instance over the given lexicons.
    /// </summary>
    /// <param name="abbreviations">The abbreviation resolver. Must not be null.</param>
    /// <param name="acronyms">The acronym recognizer. Must not be null.</param>
    /// <param name="tokenVisited">
    ///     An optional observer called with the zero-based index of each token right before it is
    ///     processed; a test seam (production passes null).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="abbreviations"/> or <paramref name="acronyms"/> is null.</exception>
    internal TextNormalizer(AbbreviationResolver abbreviations, AcronymRecognizer acronyms, Action<int>? tokenVisited = null)
    {
        ArgumentNullException.ThrowIfNull(abbreviations);
        ArgumentNullException.ThrowIfNull(acronyms);
        _abbreviations = abbreviations;
        _acronyms = acronyms;
        _tokenVisited = tokenVisited;
    }

    /// <summary>
    ///     Gets the normalizer over the embedded lexicons, created once on first use.
    /// </summary>
    internal static TextNormalizer Default => DefaultNormalizer.Value;

    /// <summary>
    ///     Normalizes one text.
    /// </summary>
    /// <param name="text">
    ///     The text, in which every audio-tag placeholder has already been replaced by a space.
    ///     Must not be null. Offsets of the result index exactly this string.
    /// </param>
    /// <param name="tokens">
    ///     The tokens of the text in order, non-overlapping and inside the text, with
    ///     <see cref="NormalizationToken.StartsSentence"/> set on the first token of each
    ///     tokenizer sentence.
    /// </param>
    /// <param name="classifyClitics">
    ///     Whether to record the grammatical role of each clitic; off on the hot path because
    ///     only the detailed analysis reports it.
    /// </param>
    /// <param name="cancellationToken">
    ///     Checked before any work and every <see cref="CancellationCheckInterval"/> tokens.
    /// </param>
    /// <param name="directives">
    ///     User overrides already resolved to token indices, strictly ascending; empty (the
    ///     default) when there are none. A directive wins over every built-in rule for the spoken
    ///     form of its token, but the sentence-break edits of the abbreviation and acronym rules
    ///     are still made, so sentence breaks never depend on the directives; one whose token was
    ///     consumed by an earlier multi-token match is ignored and counted.
    /// </param>
    /// <param name="dateOrder">
    ///     The day/month order of an ambiguous numeric date (<c>07/12/2026</c>); month first by default. This
    ///     internal method never reads the ambient culture: the caller resolves the order.
    /// </param>
    /// <returns>The aligned result; its spans, break edits and clitic marks all index <paramref name="text"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException">A token is empty, out of order or outside the text, or a directive names a token that does not exist or is not in strictly ascending order.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
    internal AlignedText Normalize(string text, ReadOnlySpan<NormalizationToken> tokens, bool classifyClitics, CancellationToken cancellationToken, ReadOnlySpan<TokenDirective> directives = default, DateFieldOrder dateOrder = DateFieldOrder.MonthFirst)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();

        // The rules index the text through the tokens, so a malformed token list is rejected up
        // front rather than surfacing as an out-of-range read in the middle of a rule.
        var previousEnd = 0;
        foreach (var token in tokens)
        {
            // Start is checked against the text length and Length against what remains after it,
            // so the range is validated without ever computing Start + Length (which can
            // overflow for a hostile token and wrap around to look in bounds).
            if (token.Length <= 0
                || token.Start < previousEnd
                || token.Start > text.Length
                || token.Length > text.Length - token.Start)
            {
                throw new ArgumentException("A token is empty, out of order or outside the text.", nameof(tokens));
            }

            previousEnd = token.End;
        }

        // Directives index the token list: strictly ascending and in range (no arithmetic on them).
        var previousIndex = -1;
        foreach (var directive in directives)
        {
            if (directive.TokenIndex <= previousIndex || directive.TokenIndex >= tokens.Length)
            {
                throw new ArgumentException("A directive names a token that does not exist or is out of order.", nameof(directives));
            }

            previousIndex = directive.TokenIndex;
        }

        var builder = new AlignedTextBuilder(text);
        var pass = new Pass(this, text, tokens, classifyClitics, builder, cancellationToken, directives, dateOrder);
        pass.Run();
        return builder.Build();
    }

    /// <summary>
    ///     The state and rules of one normalization pass. A ref struct because it holds the token
    ///     span; it lives on the caller's stack and is never shared, which is what keeps the
    ///     normalizer itself free of per-request state.
    /// </summary>
    private ref struct Pass
    {
        /// <summary>
        ///     The number of words of two or more letters, besides the ambiguous one, that cannot be initialisms and
        ///     that a run of capitals needs before it is shouting.
        /// </summary>
        private const int ShoutedRunEvidenceWords = 3;

        /// <summary>
        ///     The same number for an ordinary English word without a vowel letter (<c>BY</c>, <c>TRY</c>, <c>SKY</c>; see
        ///     <see cref="AcronymRecognizer.IsVowellessWord"/>): such a word is not listed as an initialism and is
        ///     spelled by the vowel-less rule, so two other words are enough to show shouting; the listed ambiguous words
        ///     (<c>US</c>, <c>IT</c>, <c>AM</c>) keep the higher number because they are real initialisms.
        /// </summary>
        private const int ShoutedVowellessEvidenceWords = 2;

        /// <summary>The owning normalizer, for its lexicons and test seam.</summary>
        private readonly TextNormalizer _owner;

        /// <summary>The text being normalized.</summary>
        private readonly string _text;

        /// <summary>The tokens of the text.</summary>
        private readonly ReadOnlySpan<NormalizationToken> _tokens;

        /// <summary>Whether to record clitic roles.</summary>
        private readonly bool _classifyClitics;

        /// <summary>The collector of the pass's decisions.</summary>
        private readonly AlignedTextBuilder _builder;

        /// <summary>The cancellation token.</summary>
        private readonly CancellationToken _cancellationToken;

        /// <summary>The user overrides, resolved to token indices, strictly ascending.</summary>
        private readonly ReadOnlySpan<TokenDirective> _directives;

        /// <summary>The day/month order of an ambiguous numeric date.</summary>
        private readonly DateFieldOrder _dateOrder;

        /// <summary>The index of the first directive not yet applied or ignored.</summary>
        private int _directiveCursor;

        /// <summary>The index of the first token of the current tokenizer sentence.</summary>
        private int _sentenceStart;

        /// <summary>Whether the current sentence is all capitals: 0 not yet computed, 1 no, 2 yes.</summary>
        private int _allCapitals;

        /// <summary>The number of tokens visited, for the periodic cancellation check.</summary>
        private int _visited;

        /// <summary>
        ///     Initializes a new pass.
        /// </summary>
        /// <param name="owner">The owning normalizer.</param>
        /// <param name="text">The text.</param>
        /// <param name="tokens">The validated tokens.</param>
        /// <param name="classifyClitics">Whether to record clitic roles.</param>
        /// <param name="builder">The collector of decisions.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="directives">The validated user overrides.</param>
        /// <param name="dateOrder">The day/month order of an ambiguous numeric date.</param>
        internal Pass(TextNormalizer owner, string text, ReadOnlySpan<NormalizationToken> tokens, bool classifyClitics, AlignedTextBuilder builder, CancellationToken cancellationToken, ReadOnlySpan<TokenDirective> directives, DateFieldOrder dateOrder)
        {
            _owner = owner;
            _text = text;
            _tokens = tokens;
            _classifyClitics = classifyClitics;
            _builder = builder;
            _cancellationToken = cancellationToken;
            _directives = directives;
            _dateOrder = dateOrder;
            _directiveCursor = 0;
            _sentenceStart = 0;
            _allCapitals = 0;
            _visited = 0;
        }

        /// <summary>
        ///     Walks every token once, applying the rules.
        /// </summary>
        internal void Run()
        {
            var index = 0;
            while (index < _tokens.Length)
            {
                // Look at the cancellation token periodically; the interval counts visited
                // tokens so a multi-token span cannot skip a check.
                CountVisited();

                _owner._tokenVisited?.Invoke(index);

                // A new tokenizer sentence invalidates the cached all-capitals decision.
                if (index == 0 || _tokens[index].StartsSentence)
                {
                    _sentenceStart = index;
                    _allCapitals = 0;
                }

                var next = ProcessToken(index);

                // Each follow-up token the match consumed counts as visited too (the observer is not
                // called for it), so the check cadence holds for multi-token matches.
                for (var consumed = index + 1; consumed < next; consumed++)
                {
                    CountVisited();
                }

                index = next;
            }

            // Directives not reached were consumed as follow-up tokens of the last match.
            for (; _directiveCursor < _directives.Length; _directiveCursor++)
            {
                _builder.CountOverrideIgnored();
            }
        }

        /// <summary>
        ///     Counts one visited token and checks the cancellation token at every
        ///     <see cref="CancellationCheckInterval"/>th one.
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
        ///     Applies the first matching rule to the token at <paramref name="index"/>.
        /// </summary>
        /// <param name="index">The token's index.</param>
        /// <returns>The index of the next token still to be processed.</returns>
        private int ProcessToken(int index)
        {
            var token = _tokens[index];
            var span = token.In(_text);

            // Rule 0: a user override wins over every built-in rule for its token's spoken form. A
            // directive whose token lies before this one was consumed as a follow-up token of an
            // earlier match ("5 kg"): the match is atomic and wins, so the override is ignored and
            // counted.
            while (_directiveCursor < _directives.Length && _directives[_directiveCursor].TokenIndex < index)
            {
                _builder.CountOverrideIgnored();
                _directiveCursor++;
            }

            if (_directiveCursor < _directives.Length && _directives[_directiveCursor].TokenIndex == index)
            {
                // The directive changes how the word is spoken, never where a sentence ends: the
                // sentence-break edits of the abbreviation and acronym rules are still made, even
                // when the directive is defective and the token is spoken as written.
                PreserveBreakEdits(index, span);

                var directive = _directives[_directiveCursor++];
                if (ApplyDirective(token, span, directive))
                {
                    _builder.CountOverrideApplied();
                }
                else
                {
                    _builder.CountOverrideIgnored();
                }

                return index + 1;
            }

            // Rule 1: invisible characters (and a standalone bullet) are dropped explicitly. A token
            // that merely contains them is otherwise left alone.
            if (ContainsDropped(span) || IsBullet(span))
            {
                EmitDropped(token, span);
                return index + 1;
            }

            // Rule 1b: a web address (URL, e-mail address, bare domain) in one token: its separators are spoken as
            // words, before any rule can take the token for a clitic, an abbreviation or an acronym.
            if (WebAddressRecognizer.Recognize(span, token.Start) is { } addressSpans)
            {
                EmitSpans(addressSpans);
                return index + 1;
            }

            // Rule 1c: an editorial question or exclamation mark in brackets, (?) or (!), is not read: it is dropped
            // whole, so it is neither spoken nor a pause.
            if (TryDropEditorialMark(index, out var afterMark))
            {
                return afterMark;
            }

            // Rule 1d: a numeral in brackets that restates the number before it, One (1) or 3 (three), is not read
            // twice: the brackets and the restatement are dropped.
            if (TryDropRestatedNumber(index, out var afterRestatement))
            {
                return afterRestatement;
            }

            // Rule 1e: a dimension sign between two measures, 5 m x 5 m or 2 x 4, is "by" ("times" before an equals sign).
            if (IsDimensionSign(index, out var dimensionWord))
            {
                Emit(token.Start, token.Length, dimensionWord, NormalizationKind.Symbol);
                return index + 1;
            }

            // Rule 2: clitics ('s, n't, ...) get their apostrophe canonicalized and, on request, a role.
            if (TryGetClitic(span, out var cliticKind, out var apostropheOffset))
            {
                if (!IsPlainApostrophe(span[apostropheOffset]))
                {
                    Emit(token.Start + apostropheOffset, 1, "'", NormalizationKind.Apostrophe);
                }

                if (_classifyClitics)
                {
                    _builder.MarkClitic(new CliticMark(token.Start, token.Length, ClassifyClitic(index, cliticKind)));
                }

                return index + 1;
            }

            // Rule 2a: numeric expressions (numbers, currency, percent, units, times, dates), before the
            // lexicon so that "5 ft." reads the unit and "Jan. 5" leaves the number to this rule.
            if (NumericExpressionRecognizer.TryRecognize(_text, _tokens, index, _dateOrder, out var numeric))
            {
                return ApplyNumeric(index, numeric);
            }

            // Rule 3: lexicon abbreviations, resolved from their neighbors.
            if (_owner._abbreviations.TryResolve(_text, _tokens, index, out var abbreviation))
            {
                var periodInToken = !abbreviation.IncludesPeriodToken && span[^1] == '.';
                return ApplyPeriodRules(index, abbreviation.Spoken, NormalizationKind.Abbreviation, abbreviation.Class, periodInToken, abbreviation.IncludesPeriodToken, abbreviation.UsedDefault);
            }

            // Rule 4: acronyms and initialisms.
            if (TryApplyAcronym(index, span, out var next))
            {
                return next;
            }

            // Rule 4a: a Roman numeral after a designator noun (Class III, Chapter IV) or after World War is its cardinal.
            if (TryApplyRomanNumeral(index, span))
            {
                return index + 1;
            }

            // Rule 4d: a lone capital A after a noun is the letter, not the article (Lid A, Plan A, an A).
            if (TryApplyLetterLabel(index, span))
            {
                return index + 1;
            }

            // Rule 4b: identifiers and names that mix letters and digits (A4, H2O, MP3, COVID-19), after the lexicons
            // so an entry of either wins; a lower-case prefix before one of them (pre-SCP-035, pre-WW2) is its own word.
            if ((AlphanumericTokenRecognizer.RecognizeIdentifier(span, token.Start)
                ?? AlphanumericTokenRecognizer.RecognizeHyphenatedNumber(span, token.Start)
                ?? AlphanumericTokenRecognizer.RecognizeHyphenatedRoman(span, token.Start)
                ?? AlphanumericTokenRecognizer.RecognizePrefixed(span, token.Start)) is { } mixedSpans)
            {
                EmitSpans(mixedSpans);
                return index + 1;
            }

            // Rule 4c: a standalone number sign after a word, before a colon or a number (Item #: 5, Item # 5).
            if (IsNumberSign(index))
            {
                Emit(token.Start, token.Length, "number", NormalizationKind.Symbol);
                return index + 1;
            }

            // Rule 5: symbols and marks, standalone or inside a word.
            if (TryApplySymbol(token, span))
            {
                return index + 1;
            }

            // Rule 6: elision apostrophes inside a word; everything else is identity.
            EmitElisionApostrophes(index, span);
            return index + 1;
        }

        /// <summary>
        ///     Reads a Roman numeral when the words before it say it is a number: as its cardinal after a designator noun one
        ///     space before (<c>Class III</c>, <c>Chapter IV</c>), after <c>World War</c> (<c>World War II</c>, <c>World War I</c>,
        ///     the only place a single letter is a numeral there) and after <c>Super Bowl</c> (<c>Super Bowl LVIII</c>, up to 99);
        ///     as <i>the</i> and its ordinal when it is a regnal number, directly after the given name of a ruler
        ///     (<c>Henry VIII</c>, <c>Louis XIV</c>) or after one to three capitalized words that follow a ruler's title
        ///     (<c>King Zog II</c>).
        /// </summary>
        /// <param name="index">The token's index.</param>
        /// <param name="span">The token's characters.</param>
        /// <returns><see langword="true"/> when the numeral was emitted as a number.</returns>
        private bool TryApplyRomanNumeral(int index, ReadOnlySpan<char> span)
        {
            if (index == 0 || !TouchesBySpace(index - 1, index))
            {
                return false;
            }

            var before = _tokens[index - 1].In(_text);
            var twoWordsBefore = index >= 2 && TouchesBySpace(index - 2, index - 1) ? _tokens[index - 2].In(_text) : default;
            var worldWar = before.Equals("War", StringComparison.OrdinalIgnoreCase) && twoWordsBefore.Equals("World", StringComparison.OrdinalIgnoreCase);
            var superBowl = before.Equals("Bowl", StringComparison.OrdinalIgnoreCase) && twoWordsBefore.Equals("Super", StringComparison.OrdinalIgnoreCase);
            var token = _tokens[index];

            // A cardinal: a numeral after a designator, a World War or a Super Bowl; the maximum depends on which
            var maximum = superBowl ? AlphanumericTokenRecognizer.MaxSeriesRomanValue : Math.Max(AlphanumericTokenRecognizer.MaxRomanValue, AlphanumericTokenRecognizer.RomanDesignatorMaximum(before));
            if (AlphanumericTokenRecognizer.TryReadRomanNumeral(span, maximum, out var value))
            {
                // A single letter is a numeral only as the I of World War I or as a Super Bowl number; every other letter is a letter (Vitamin C, Type D)
                var readable = span.Length >= 2 ? worldWar || superBowl || AlphanumericTokenRecognizer.IsRomanDesignator(before) : superBowl || (worldWar && value == 1);
                if (readable)
                {
                    Emit(token.Start, token.Length, NumberVerbalizer.Cardinal(value.ToString(CultureInfo.InvariantCulture)), NormalizationKind.Number);
                    return true;
                }
            }

            // A regnal number: the ordinal after the name or title of a ruler, before a possessive too (Henry VIII's)
            var numeral = AlphanumericTokenRecognizer.WithoutPossessive(span);
            if (!AlphanumericTokenRecognizer.TryReadRomanNumeral(numeral, out var regnal) || !IsRegnalNumber(index, numeral.Length, regnal))
            {
                return false;
            }

            Emit(token.Start, numeral.Length, "the " + NumberVerbalizer.Ordinal(regnal.ToString(CultureInfo.InvariantCulture)), NormalizationKind.Number);
            return true;
        }

        /// <summary>
        ///     Reads a lone capital <c>A</c> as the letter name when the words around it say it is a label and not the
        ///     article (<c>Lid A</c>, <c>Plan A</c>, <c>Vitamin A</c>, <c>an A</c> on a test, <c>the answer is A</c>). The
        ///     article is a lower-case word in running text, so the capital is a letter in these places only: directly after
        ///     an article or a determiner (<c>an A</c>, <c>the A team</c>, <c>my A</c>: an article never follows one), or
        ///     after an ordinary word of two or more letters that is not shouted, when no capitalized word follows. A
        ///     capitalized grammar word in the middle of a sentence (a preposition, conjunction, auxiliary, wh-word or one of
        ///     the common verbs that head a title-case phrase) before it keeps the article, because it is the middle of a title
        ///     (<c>Have A Nice Day</c>, <c>Alice Has A Cat</c>); the same word in lower case or as the first word of a sentence
        ///     does not (<c>choose A</c>, <c>Choose A, B or C</c>). The
        ///     capitalized word after the <c>A</c> is what tells a label from a title (<c>Make A Wish</c>,
        ///     <c>Return Of A King</c>). A sentence start, a shouted sentence, a token with any other character
        ///     (<c>A-list</c>, <c>A.</c>) and a word of one letter before it (<c>I A</c>) are left alone.
        /// </summary>
        /// <param name="index">The token's index.</param>
        /// <param name="span">The token's characters.</param>
        /// <returns><see langword="true"/> when the letter was emitted as a spelled letter.</returns>
        private bool TryApplyLetterLabel(int index, ReadOnlySpan<char> span)
        {
            if (span.Length != 1 || span[0] != 'A' || index == 0 || _tokens[index].StartsSentence || !TouchesBySpace(index - 1, index))
            {
                return false;
            }

            var before = _tokens[index - 1].In(_text);
            if (before.Length < 2 || !IsAllLetters(before) || IsSentenceAllCapitals())
            {
                return false;
            }

            if (!IsLetterLabelDeterminer(before))
            {
                // An ordinary word before it, not shouting; a capitalized grammar word in the middle of a sentence is the middle
                // of a title (Have A Nice Day), a lower-case one or the first word of a sentence is not (the answer is A,
                // Choose A, B or C), and no capitalized word after it
                if (IsAllUpper(before) || (char.IsUpper(before[0]) && !_tokens[index - 1].StartsSentence && IsLetterLabelGrammarWord(before)))
                {
                    return false;
                }

                if (index + 1 < _tokens.Length && !_tokens[index + 1].StartsSentence && char.IsUpper(_text[_tokens[index + 1].Start]))
                {
                    return false;
                }
            }

            var token = _tokens[index];
            Emit(token.Start, token.Length, "A", NormalizationKind.Initialism, spelled: true);
            return true;
        }

        /// <summary>
        ///     Tells whether a word is an article or determiner after which a capital <c>A</c> is a letter.
        /// </summary>
        /// <param name="word">The word's characters, in any letter case.</param>
        /// <returns><see langword="true"/> for <c>an</c>, <c>the</c>, <c>my</c> and the others of the closed class.</returns>
        private static bool IsLetterLabelDeterminer(ReadOnlySpan<char> word) => LetterLabelDeterminers.Contains(word.ToString());

        /// <summary>
        ///     Tells whether a word is a grammar word or a common title verb after which a capital <c>A</c> stays the article.
        /// </summary>
        /// <param name="word">The word's characters, in any letter case.</param>
        /// <returns><see langword="true"/> for <c>of</c>, <c>have</c>, <c>make</c> and the others of the closed list.</returns>
        private static bool IsLetterLabelGrammarWord(ReadOnlySpan<char> word) => LetterLabelGrammarWords.Contains(word.ToString());

        /// <summary>
        ///     Tells whether a canonical Roman numeral is the regnal number of a ruler: it stands directly after the given name
        ///     of a ruler from the closed list, or (two or more letters only) after one to three capitalized words that follow
        ///     a ruler's title. A single <c>I</c> needs both a listed name and a title (<c>King Henry I</c>), because the
        ///     pronoun is otherwise the likelier reading; a single <c>V</c> or <c>X</c> needs a listed name and is left when a
        ///     capitalized word follows it, which makes it a middle initial (<c>Francis X Bushman</c>).
        /// </summary>
        /// <param name="index">The numeral's token index.</param>
        /// <param name="letters">The number of letters of the numeral.</param>
        /// <param name="value">The numeral's value.</param>
        /// <returns><see langword="true"/> when the numeral is read as <i>the</i> and an ordinal.</returns>
        private readonly bool IsRegnalNumber(int index, int letters, int value)
        {
            if (index == 0 || !TouchesBySpace(index - 1, index))
            {
                return false;
            }

            var listedName = AlphanumericTokenRecognizer.IsRegnalName(_tokens[index - 1].In(_text));
            if (letters >= 2)
            {
                return listedName || FollowsRulerTitle(index - 1);
            }

            if (!listedName)
            {
                return false;
            }

            if (value == 1)
            {
                return FollowsRulerTitle(index - 1);
            }

            var next = index + 1;
            return !(next < _tokens.Length && TouchesBySpace(index, next) && char.IsUpper(_text[_tokens[next].Start]));
        }

        /// <summary>
        ///     Tells whether a run of one to three capitalized words that ends at a token follows a ruler's title (<c>King</c>,
        ///     <c>Queen</c>, <c>Pope</c>), each word one space after the one before.
        /// </summary>
        /// <param name="last">The index of the last word of the run.</param>
        /// <returns><see langword="true"/> when a title stands one space before the run, which is no longer than three words.</returns>
        private readonly bool FollowsRulerTitle(int last)
        {
            const int MaxNameWords = 3;
            for (var first = last; first > last - MaxNameWords && first >= 0; first--)
            {
                if (!IsCapitalizedWord(_tokens[first].In(_text)) || (first < last && !TouchesBySpace(first, first + 1)))
                {
                    return false;
                }

                if (first >= 1 && TouchesBySpace(first - 1, first) && AlphanumericTokenRecognizer.IsRegnalTitle(_tokens[first - 1].In(_text)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        ///     Tells whether a token is a word of letters that starts with a capital letter.
        /// </summary>
        /// <param name="word">The token's characters.</param>
        /// <returns><see langword="true"/> for <c>Zog</c>, <c>Paul</c>; <see langword="false"/> for a mark, a number or a lower-case word.</returns>
        private static bool IsCapitalizedWord(ReadOnlySpan<char> word)
        {
            if (word.Length == 0 || !char.IsUpper(word[0]))
            {
                return false;
            }

            foreach (var character in word)
            {
                if (!char.IsLetter(character))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        ///     Tells whether the second token follows the first with exactly one space between them (no mark, no line break).
        /// </summary>
        /// <param name="first">The index of the first token.</param>
        /// <param name="second">The index of the second token.</param>
        /// <returns><see langword="true"/> when one space character separates the two tokens.</returns>
        private readonly bool TouchesBySpace(int first, int second) =>
            _tokens[first].End + 1 == _tokens[second].Start && _text[_tokens[first].End] == ' ';

        /// <summary>
        ///     Drops an editorial mark: <c>(?)</c>, <c>(!)</c>, <c>(?!)</c> and the like, the bracket either its own token or
        ///     glued to the end of the token before (the tokenizer's <c>12th(</c>).
        /// </summary>
        /// <param name="index">The token's index: the opening bracket, or the first mark when the bracket is glued.</param>
        /// <param name="next">The index of the token after the closing bracket when this method returns <see langword="true"/>.</param>
        /// <returns><see langword="true"/> when the token starts an editorial mark, which is then dropped.</returns>
        private bool TryDropEditorialMark(int index, out int next)
        {
            next = index;
            var token = _tokens[index];
            int bracket;
            int first;
            if (token.Length == 1 && _text[token.Start] == '(')
            {
                bracket = token.Start;
                first = index + 1;
            }
            else if (token.Start > 0 && _text[token.Start - 1] == '(' && _builder.CoveredEnd < token.Start && IsMarkRun(token.In(_text)))
            {
                bracket = token.Start - 1;
                first = index;
            }
            else
            {
                return false;
            }

            // One to three marks, each token touching the one before, then the closing bracket
            var end = bracket + 1;
            var marks = 0;
            var position = first;
            while (position < _tokens.Length && _tokens[position].Start == end && IsMarkRun(_tokens[position].In(_text)))
            {
                marks += _tokens[position].Length;
                end = _tokens[position].End;
                position++;
            }

            if (marks is 0 or > 3 || position >= _tokens.Length || _tokens[position].Start != end || _tokens[position].Length != 1 || _text[end] != ')')
            {
                return false;
            }

            Emit(bracket, 1, string.Empty, NormalizationKind.Dropped);
            for (var i = first; i <= position; i++)
            {
                Emit(_tokens[i].Start, _tokens[i].Length, string.Empty, NormalizationKind.Dropped);
            }

            next = position + 1;
            return true;
        }

        /// <summary>
        ///     Tells whether a token is only question and exclamation marks.
        /// </summary>
        /// <param name="span">The token's characters.</param>
        /// <returns><see langword="true"/> for <c>?</c>, <c>!</c>, <c>?!</c> and the like.</returns>
        private static bool IsMarkRun(ReadOnlySpan<char> span)
        {
            foreach (var character in span)
            {
                if (character is not ('?' or '!'))
                {
                    return false;
                }
            }

            return span.Length > 0;
        }

        /// <summary>
        ///     Drops a bracketed numeral that restates the number just before it: <c>One (1)</c>, <c>twenty-five (25)</c>,
        ///     <c>3 (three)</c>, <c>eight point five (8.5)</c>, <c>three thousand (3,000)</c>, <c>one half (1/2)</c>.
        /// </summary>
        /// <param name="index">The index of the opening bracket.</param>
        /// <param name="next">The index of the token after the closing bracket when this method returns <see langword="true"/>.</param>
        /// <returns>
        ///     <see langword="true"/> when the bracket, set apart by one space from a number (digits, or number words), holds
        ///     only the same number in the other form and is closed at once; the bracket, the numeral and the closing bracket
        ///     are then dropped. A different value (<c>three (4)</c>) is left alone, and so is a bracket that restates only
        ///     the end of a longer number (<c>twenty five (5)</c>, <c>eight point five (5)</c>).
        /// </returns>
        private bool TryDropRestatedNumber(int index, out int next)
        {
            next = index;
            var open = _tokens[index];
            if (open.Length != 1 || _text[open.Start] != '(' || index == 0 || index + 2 >= _tokens.Length)
            {
                return false;
            }

            // The restatement: digits, or up to five number words, touching the brackets
            var close = index + 1;
            var expected = open.End;
            while (close < _tokens.Length && close - index <= 6 && _tokens[close].Start <= expected + 1 && !(_tokens[close].Length == 1 && _text[_tokens[close].Start] == ')'))
            {
                expected = _tokens[close].End;
                close++;
            }

            if (close >= _tokens.Length || close == index + 1 || _tokens[close].Start != expected || _tokens[close].Length != 1 || _text[_tokens[close].Start] != ')'
                || _tokens[index + 1].Start != open.End)
            {
                return false;
            }

            if (!TryReadNumber(index + 1, close, out var inside, out var insideIsDigits))
            {
                return false;
            }

            // The number before: one space before the bracket, digits or a run of number words
            var previous = _tokens[index - 1];
            if (open.Start - previous.End != 1 || _text[previous.End] != ' ')
            {
                return false;
            }

            var matched = false;
            for (var first = index - 1; first >= Math.Max(0, index - 6) && !matched; first--)
            {
                if (first < index - 1 && _tokens[first + 1].Start - _tokens[first].End != 1)
                {
                    break;
                }

                // The other form only: words before digits, digits before words; and the whole number, not the end of a
                // longer one (twenty five (5), eight point five (5))
                matched = TryReadNumber(first, index, out var before, out var beforeIsDigits) && beforeIsDigits != insideIsDigits && before == inside
                    && !ContinuesANumberWord(first);
            }

            if (!matched)
            {
                return false;
            }

            for (var i = index; i <= close; i++)
            {
                Emit(_tokens[i].Start, _tokens[i].Length, string.Empty, NormalizationKind.Dropped);
            }

            next = close + 1;
            return true;
        }

        /// <summary>
        ///     Tells whether the token before a run of number words is itself part of the number, so that the run is only the
        ///     end of a longer number.
        /// </summary>
        /// <param name="first">The index of the first token of the run.</param>
        /// <returns>
        ///     <see langword="true"/> when the token before is a number word or <c>point</c> (<c>twenty</c> before <c>five</c>,
        ///     <c>point</c> before the digit word of a decimal), or <c>and</c> after a number word (<c>one hundred and five</c>).
        /// </returns>
        private readonly bool ContinuesANumberWord(int first)
        {
            if (first == 0 || _tokens[first].Start - _tokens[first - 1].End != 1)
            {
                return false;
            }

            var before = _tokens[first - 1].In(_text).ToString().ToLowerInvariant();
            if (IsNumberWord(before))
            {
                return true;
            }

            return before == "and" && first >= 2 && _tokens[first - 1].Start - _tokens[first - 2].End == 1 && IsNumberWord(_tokens[first - 2].In(_text).ToString().ToLowerInvariant());
        }

        /// <summary>
        ///     Tells whether a token's spelling is made only of number words (<c>five</c>, <c>twenty-five</c>, <c>hundred</c>,
        ///     <c>point</c>, <c>half</c>, <c>thirds</c>).
        /// </summary>
        /// <param name="word">The lower-case token.</param>
        /// <returns><see langword="true"/> when every hyphen-separated part is a number word.</returns>
        private static bool IsNumberWord(string word) =>
            word.Split('-').All(part => Array.IndexOf(SmallNumberWords, part) >= 0 || Array.IndexOf(TensNumberWords, part) >= 0
                || part is "hundred" or "thousand" or "million" or "point" || FractionWords.ContainsKey(part));

        /// <summary>
        ///     Reads the value of a run of tokens that is one number: a single token of ASCII digits (a plain integer, one
        ///     with thousands separators, a decimal or a slash fraction), or number words (<c>three</c>,
        ///     <c>Twenty-five</c>, <c>one hundred and five</c>, <c>eight point five</c>, <c>one half</c>).
        /// </summary>
        /// <param name="first">The index of the first token.</param>
        /// <param name="end">The index after the last token.</param>
        /// <param name="value">The exact value, as a reduced numerator and denominator, when this method returns <see langword="true"/>.</param>
        /// <param name="isDigits">Whether the number is written in digits.</param>
        /// <returns><see langword="true"/> when the tokens are exactly one number.</returns>
        private readonly bool TryReadNumber(int first, int end, out (long Numerator, long Denominator) value, out bool isDigits)
        {
            value = default;
            isDigits = false;
            var span = _tokens[first].In(_text);
            if (end - first == 1 && char.IsAsciiDigit(span[0]))
            {
                isDigits = true;
                return TryParseDigitsValue(span, out value);
            }

            var words = new List<string>();
            for (var i = first; i < end; i++)
            {
                foreach (var part in _tokens[i].In(_text).ToString().Split('-'))
                {
                    words.Add(part.ToLowerInvariant());
                }
            }

            return TryParseNumberWordsValue(words, out value);
        }

        /// <summary>
        ///     Tells whether a token is a dimension sign between two measures and how it is read.
        /// </summary>
        /// <param name="index">The token's index.</param>
        /// <param name="word">The word, <i>by</i> or <i>times</i>, when this method returns <see langword="true"/>.</param>
        /// <returns>
        ///     <see langword="true"/> for a lone <c>x</c> or <c>×</c> with one space on each side, after a number, after a
        ///     number with a glued unit (<c>10m x 10m</c>, <c>5kg x 3</c>) or after a unit word after a number
        ///     (<c>2 x 4</c>, <c>5 m x 5 m</c>), and before a number; <i>times</i> when an
        ///     arithmetic operator or relation follows the second number (<c>3 x 4 = 12</c>, <c>3 × 4 ÷ 2</c>), otherwise
        ///     <i>by</i>.
        /// </returns>
        private readonly bool IsDimensionSign(int index, out string word)
        {
            word = "by";
            var token = _tokens[index];
            if (token.Length != 1 || _text[token.Start] is not ('x' or '\u00D7') || index == 0 || index + 1 >= _tokens.Length
                || !SpacedBy(index - 1, index) || !SpacedBy(index, index + 1) || !char.IsAsciiDigit(_text[_tokens[index + 1].Start]))
            {
                return false;
            }

            // A number, a number with a glued unit, or a short unit word after a number, before the sign
            var previous = _tokens[index - 1].In(_text);
            var afterNumber = char.IsAsciiDigit(previous[^1])
                || NumericExpressionRecognizer.IsGluedMeasure(previous)
                || (index >= 2 && SpacedBy(index - 2, index - 1) && char.IsAsciiDigit(_text[_tokens[index - 2].End - 1]) && NumericExpressionRecognizer.IsUnitWord(previous));
            if (!afterNumber)
            {
                return false;
            }

            // Arithmetic: an operator or a relation after the second number (3 x 4 = 12, 3 × 4 ÷ 2)
            if (index + 2 < _tokens.Length && _tokens[index + 2].Length == 1 && _text[_tokens[index + 2].Start] is '=' or '+' or '-' or '*' or '/' or '\u00F7' or '\u2212' or '\u2248' or '<' or '>' or '\u2264' or '\u2265' or '\u2260' or '\u00D7')
            {
                word = "times";
            }

            return true;
        }

        /// <summary>
        ///     Tells whether two adjacent tokens are separated by exactly one space.
        /// </summary>
        /// <param name="left">The index of the left token.</param>
        /// <param name="right">The index of the right token.</param>
        /// <returns><see langword="true"/> when one space lies between them.</returns>
        private readonly bool SpacedBy(int left, int right) =>
            _tokens[right].Start - _tokens[left].End == 1 && _text[_tokens[left].End] == ' ';

        /// <summary>
        ///     Tells whether a token is a number sign standing for the word <i>number</i>.
        /// </summary>
        /// <param name="index">The token's index.</param>
        /// <returns>
        ///     <see langword="true"/> when the token is a lone <c>#</c> set apart by a space from a word of letters before it
        ///     and followed either directly by a colon (<c>Item #:</c>) or, after one space, by a token that starts with a
        ///     digit (<c>Item # 5</c>); otherwise <see langword="false"/>.
        /// </returns>
        /// <remarks>
        ///     A sign glued to its number (<c>#5</c>) is read by the numeric rule already. A sign that does not follow a word is
        ///     left alone, because at the start of a line it is a heading mark (<c>## 5 steps</c>, <c># 5 Reasons</c>), and a
        ///     sign before a word is a hashtag or a heading (<c># Title</c>), not a number.
        /// </remarks>
        private readonly bool IsNumberSign(int index)
        {
            var token = _tokens[index];
            if (token.Length != 1 || _text[token.Start] != '#' || index == 0 || index + 1 >= _tokens.Length)
            {
                return false;
            }

            // A word of letters before it, set apart by whitespace on the same line
            var previous = _tokens[index - 1];
            var gapBefore = _text.AsSpan(previous.End, token.Start - previous.End);
            if (gapBefore.Length == 0 || gapBefore.ContainsAny('\n', '\r') || !gapBefore.IsWhiteSpace())
            {
                return false;
            }

            foreach (var character in previous.In(_text))
            {
                if (!char.IsLetter(character))
                {
                    return false;
                }
            }

            // A colon right after it, or a number after one space
            var next = _tokens[index + 1];
            var nextText = next.In(_text);
            if (next.Start == token.End && nextText.Length > 0 && nextText[0] == ':')
            {
                return true;
            }

            return next.Start == token.End + 1 && _text[token.End] == ' ' && char.IsAsciiDigit(nextText[0]);
        }

        /// <summary>
        ///     Makes the sentence-break edits that the abbreviation (rule 3) and acronym (rule 4)
        ///     rules would make for a token that a directive handles, without emitting or counting
        ///     anything.
        /// </summary>
        /// <remarks>
        ///     Both call paths share the same <see cref="ApplyPeriodRules"/> and
        ///     <see cref="TryApplyAcronym"/> bodies, so the decisions cannot drift apart; the
        ///     precedence (an abbreviation match wins over the acronym rule) mirrors
        ///     <see cref="ProcessToken"/>. A built-in reading that the directive bypassed is not
        ///     counted as an ambiguous reading.
        /// </remarks>
        /// <param name="index">The index of the directive's token.</param>
        /// <param name="span">The token's characters.</param>
        private void PreserveBreakEdits(int index, ReadOnlySpan<char> span)
        {
            // Only a period, inside the token or as a separate adjacent token, makes those rules
            // touch sentence breaks; without one they are span-only and nothing is looked up.
            if (span[^1] != '.' && !HasAdjacentPeriodToken(index))
            {
                return;
            }

            if (_owner._abbreviations.TryResolve(_text, _tokens, index, out var abbreviation))
            {
                var periodInToken = !abbreviation.IncludesPeriodToken && span[^1] == '.';
                ApplyPeriodRules(index, abbreviation.Spoken, NormalizationKind.Abbreviation, abbreviation.Class, periodInToken, abbreviation.IncludesPeriodToken, abbreviation.UsedDefault, decisionOnly: true);
                return;
            }

            TryApplyAcronym(index, span, out _, decisionOnly: true);
        }

        /// <summary>
        ///     Applies a user override to its token.
        /// </summary>
        /// <param name="token">The token the directive names.</param>
        /// <param name="span">The token's characters.</param>
        /// <param name="directive">The directive.</param>
        /// <returns>
        ///     <see langword="true"/> when the directive was applied; <see langword="false"/> for a
        ///     defective directive (a spell-out whose token is not made of ASCII letters only, or a
        ///     replacement or pronunciation without a value), in which case the token is spoken as
        ///     written and no built-in replacement is made for it.
        /// </returns>
        private readonly bool ApplyDirective(NormalizationToken token, ReadOnlySpan<char> span, TokenDirective directive)
        {
            switch (directive.Kind)
            {
                case TokenDirectiveKind.Skip:
                case TokenDirectiveKind.Reading:
                    // Nothing is emitted: the token is spoken as written (a reading directive only
                    // concerns the analyzer's reading annotation, never the spoken text).
                    return true;

                case TokenDirectiveKind.Replace when !string.IsNullOrEmpty(directive.Value):
                    Emit(token.Start, token.Length, directive.Value, NormalizationKind.Override, spelled: false);
                    return true;

                case TokenDirectiveKind.Spell:
                    var spelling = SpellAsciiLetters(span);
                    if (spelling is null)
                    {
                        return false;
                    }

                    Emit(token.Start, token.Length, spelling, NormalizationKind.Override, spelled: true);
                    return true;

                case TokenDirectiveKind.Pronounce when !string.IsNullOrEmpty(directive.Value):
                    _builder.AddPronunciation(new PronunciationMark(token.Start, token.Length, directive.Value));
                    return true;

                default:
                    // A directive without its value is defective: the token is left as written.
                    return false;
            }
        }

        /// <summary>
        ///     Builds the spoken letters of a token made only of ASCII letters.
        /// </summary>
        /// <param name="letters">The token's characters.</param>
        /// <returns>The upper-case letters separated by single spaces, or <see langword="null"/> when the token is empty or holds anything but ASCII letters.</returns>
        private static string? SpellAsciiLetters(ReadOnlySpan<char> letters)
        {
            if (letters.IsEmpty)
            {
                return null;
            }

            var builder = new StringBuilder((letters.Length * 2) - 1);
            for (var i = 0; i < letters.Length; i++)
            {
                if (letters[i] is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z'))
                {
                    return null;
                }

                if (i > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(char.ToUpperInvariant(letters[i]));
            }

            return builder.ToString();
        }

        /// <summary>
        ///     Emits the spans of an ampersand initialism: one spelled span per group of capitals
        ///     and one <c>and</c> span per ampersand, so every spelled span is letters only. A
        ///     possessive tail is left outside the spans (its typographic apostrophe, if any,
        ///     gets the usual apostrophe span), which keeps the spoken text identical to
        ///     replacing the whole token.
        /// </summary>
        /// <param name="token">The token; already recognized as an ampersand initialism.</param>
        /// <param name="span">The token's characters.</param>
        private readonly void EmitAmpersandInitialism(NormalizationToken token, ReadOnlySpan<char> span)
        {
            var bodyLength = span.Length;
            var hasTail = span.Length > 2 && span[^1] is 's' && IsApostrophe(span[^2]);
            if (hasTail)
            {
                bodyLength -= 2;
            }

            var position = 0;
            while (position < bodyLength)
            {
                if (span[position] == '&')
                {
                    Emit(token.Start + position, 1, " and ", NormalizationKind.Symbol);
                    position++;
                    continue;
                }

                var groupStart = position;
                while (position < bodyLength && span[position] != '&')
                {
                    position++;
                }

                // The last group is not padded on its right when a possessive tail follows: the
                // tail is glued to the letters, as in the spoken text of the whole token.
                var glueTail = hasTail && position == bodyLength;
                Emit(token.Start + groupStart, position - groupStart, SpellGroup(span[groupStart..position]), NormalizationKind.Initialism, allowRightPad: !glueTail);
            }

            if (hasTail && !IsPlainApostrophe(span[^2]))
            {
                Emit(token.Start + span.Length - 2, 1, "'", NormalizationKind.Apostrophe);
            }
        }

        /// <summary>
        ///     Joins the letters of one group with single spaces.
        /// </summary>
        /// <param name="letters">The capital letters.</param>
        /// <returns>The letters separated by single spaces.</returns>
        private static string SpellGroup(ReadOnlySpan<char> letters)
        {
            var builder = new StringBuilder((letters.Length * 2) - 1);
            for (var i = 0; i < letters.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(letters[i]);
            }

            return builder.ToString();
        }

        /// <summary>
        ///     Emits the spans of a numeric match and applies the counts, the break edits and, for
        ///     a unit that may carry an abbreviation period, the period and sentence rules.
        /// </summary>
        /// <param name="index">The index of the match's first token.</param>
        /// <param name="match">The numeric match.</param>
        /// <returns>The index of the next token still to be processed.</returns>
        private int ApplyNumeric(int index, in NumericMatch match)
        {
            if (match.Fallback)
            {
                _builder.CountFallback();
            }

            if (match.Ambiguous)
            {
                _builder.CountAmbiguous();
            }

            // A tokenizer sentence that starts inside the expression (the tokenizer cut "Dec." from
            // "25", or a currency symbol from its number) must not end a sentence there, and a
            // consumed token that starts a sentence moves the sentence start used by the shouting guard.
            var last = index + match.TokensConsumed - 1;
            for (var i = index + 1; i <= last; i++)
            {
                if (!_tokens[i].StartsSentence)
                {
                    continue;
                }

                _sentenceStart = i;
                _allCapitals = 0;
                for (var s = 0; s < match.SpanCount; s++)
                {
                    var covered = match[s];
                    if (_tokens[i].Start > covered.Start && _tokens[i].Start < covered.Start + covered.Length)
                    {
                        _builder.SuppressBreak(_tokens[i].Start);
                    }
                }
            }

            var next = last + 1;
            for (var s = 0; s < match.SpanCount; s++)
            {
                var span = match[s];
                if (s == match.SpanCount - 1 && match.PeriodUnit)
                {
                    // The unit token is the last token consumed; its period (inside the token or a
                    // separate adjacent token) is consumed or kept by the abbreviation period rules.
                    var unit = _tokens[last];
                    var periodInToken = unit.Length > 1 && _text[unit.End - 1] == '.';
                    next = ApplyPeriodRules(last, span.Spoken, span.Kind, AbbreviationClass.Suffix, periodInToken, !periodInToken && HasAdjacentPeriodToken(last), false);
                }
                else
                {
                    // A following span that touches this one pads its own left side (the later span of
                    // two adjacent replacements carries the single separating space), so this span
                    // must not also pad its right side.
                    var touchesNext = s + 1 < match.SpanCount && match[s + 1].Start == span.Start + span.Length;
                    Emit(span.Start, span.Length, span.Spoken, span.Kind, allowRightPad: !touchesNext);
                }
            }

            return next;
        }

        /// <summary>
        ///     Emits the spans a recognizer found inside one token.
        /// </summary>
        /// <param name="spans">The spans in text order; each is one replacement inside the token.</param>
        /// <remarks>
        ///     A span that touches the next one leaves the separating space to the later span, which pads its own left
        ///     side, so two adjacent replacements are separated by exactly one space.
        /// </remarks>
        private readonly void EmitSpans(IReadOnlyList<NumericSpan> spans)
        {
            for (var s = 0; s < spans.Count; s++)
            {
                var span = spans[s];
                var touchesNext = s + 1 < spans.Count && spans[s + 1].Start == span.Start + span.Length;
                Emit(span.Start, span.Length, span.Spoken, span.Kind, allowRightPad: !touchesNext);
            }
        }

        /// <summary>
        ///     Emits the span of an abbreviation or initialism and applies the period and sentence
        ///     rules that go with its class.
        /// </summary>
        /// <param name="index">The index of the candidate's first token.</param>
        /// <param name="spoken">The spoken replacement.</param>
        /// <param name="kind">What produced the replacement.</param>
        /// <param name="abbreviationClass">How the abbreviation relates to the words around it.</param>
        /// <param name="periodInToken">Whether the token itself ends with the period.</param>
        /// <param name="periodToken">Whether a separate, adjacent period token follows.</param>
        /// <param name="ambiguous">Whether the reading is to be counted as ambiguous.</param>
        /// <param name="decisionOnly">
        ///     Whether to make only the sentence-break edits: nothing is emitted and nothing is
        ///     counted. Used for a token that a user directive handles (see
        ///     <see cref="PreserveBreakEdits"/>), so that the break decisions are exactly the ones the
        ///     built-in path makes.
        /// </param>
        /// <returns>The index of the next token still to be processed.</returns>
        private int ApplyPeriodRules(int index, string spoken, NormalizationKind kind, AbbreviationClass abbreviationClass, bool periodInToken, bool periodToken, bool ambiguous, bool decisionOnly = false)
        {
            var token = _tokens[index];
            var last = periodToken ? index + 1 : index;
            var keepPeriod = false;

            if (periodInToken || periodToken)
            {
                // Find the first token after the abbreviation that is not a closing quote or
                // bracket, remembering where the tokenizer put a sentence break, if anywhere.
                var following = last + 1;
                var breakStart = -1;
                while (following < _tokens.Length && IsClosingMark(_tokens[following]))
                {
                    if (breakStart < 0 && _tokens[following].StartsSentence)
                    {
                        breakStart = _tokens[following].Start;
                    }

                    following++;
                }

                var followingExists = following < _tokens.Length;
                if (followingExists && breakStart < 0 && _tokens[following].StartsSentence)
                {
                    breakStart = _tokens[following].Start;
                }

                var endsSentence = !followingExists || breakStart >= 0;

                // A name suffix or credential that directly continues into another one ("Jr.
                // Ph.D.") belongs to the same name and never ends the sentence: it behaves like
                // a prefix (period consumed, tokenizer break removed).
                var continuesName = abbreviationClass != AbbreviationClass.Prefix
                    && followingExists
                    && following == last + 1
                    && AbbreviationResolver.IsNameContinuation(_text, _tokens, index)
                    && AbbreviationResolver.IsNameContinuation(_text, _tokens, following);
                switch (continuesName ? AbbreviationClass.Prefix : abbreviationClass)
                {
                    case AbbreviationClass.Prefix:
                        // A title or similar never ends a sentence: its period is consumed and a
                        // tokenizer break after it is removed.
                        if (endsSentence && breakStart >= 0)
                        {
                            _builder.SuppressBreak(breakStart);
                        }

                        break;

                    case AbbreviationClass.Suffix:
                    case AbbreviationClass.Word:
                        // A suffix ends the sentence when a capitalized word follows; the period
                        // is then kept as the sentence's terminator.
                        if (!endsSentence && followingExists && char.IsUpper(_text[_tokens[following].Start]))
                        {
                            _builder.ForceBreak(_tokens[following].Start);
                            endsSentence = true;
                        }

                        keepPeriod = endsSentence;
                        break;

                    default:
                        // A free abbreviation takes the tokenizer's opinion of the sentence end.
                        keepPeriod = endsSentence;
                        break;
                }
            }

            if (decisionOnly)
            {
                return last + 1;
            }

            if (ambiguous)
            {
                _builder.CountAmbiguous();
            }

            // The word reading ("No." as the word) changes nothing but the break above.
            if (abbreviationClass != AbbreviationClass.Word)
            {
                var length = token.Length;
                if (periodToken && !keepPeriod)
                {
                    length++;
                }
                else if (periodInToken && keepPeriod)
                {
                    length--;
                }

                Emit(token.Start, length, spoken, kind);
            }

            return last + 1;
        }

        /// <summary>
        ///     Tries to treat a token as an acronym or initialism.
        /// </summary>
        /// <param name="index">The token's index.</param>
        /// <param name="span">The token's characters.</param>
        /// <param name="next">The index of the next token still to be processed when this method returns <see langword="true"/>.</param>
        /// <param name="decisionOnly">
        ///     Whether to make only the sentence-break edits of the period rules: nothing is emitted
        ///     and nothing is counted.
        /// </param>
        /// <returns><see langword="true"/> when a span was emitted (or, in decision-only mode, would have been).</returns>
        private bool TryApplyAcronym(int index, ReadOnlySpan<char> span, out int next, bool decisionOnly = false)
        {
            next = index + 1;

            // The shouting guard matters only for plain capitals of two to six letters, so the
            // sentence is examined only for those.
            var plainCapital = span.Length <= 6 && char.IsUpper(span[0]);
            if (!_owner._acronyms.TryRecognize(span, plainCapital && (IsSentenceAllCapitals() || IsShoutedAmbiguousWord(index, span)), out var match))
            {
                return false;
            }

            var token = _tokens[index];
            if (match.TokenEndsWithPeriod)
            {
                next = ApplyPeriodRules(index, match.Spoken, NormalizationKind.Initialism, AbbreviationClass.Free, periodInToken: true, periodToken: false, ambiguous: false, decisionOnly: decisionOnly);
                return true;
            }

            // A dotted form without its own final period is an initialism only when the tokenizer
            // split the period off as a separate adjacent token.
            if (span.Contains('.'))
            {
                if (!HasAdjacentPeriodToken(index))
                {
                    return false;
                }

                next = ApplyPeriodRules(index, match.Spoken, NormalizationKind.Initialism, AbbreviationClass.Free, periodInToken: false, periodToken: true, ambiguous: false, decisionOnly: decisionOnly);
                return true;
            }

            // The remaining forms never touch sentence breaks, so there is nothing to decide.
            if (decisionOnly)
            {
                return true;
            }

            // An ampersand initialism is decomposed into letter spans and "and" spans, so that every
            // spelled span holds letters only; the spoken text is the same as for the whole token.
            if (span.Contains('&'))
            {
                EmitAmpersandInitialism(token, span);
                return true;
            }

            // The plural of an initialism is the stem spelled, then the clitic 's as for the possessive
            // (SCPs is S C P's): two adjacent spans, so the spelled span holds letters only. The stem
            // does not pad its right side; the 's span starts with an apostrophe and pads neither.
            // A prefix before a hyphen (pre-SCP) stays as written and is a word of its own: the spelled
            // span starts at the hyphen, so it is separated from the prefix by exactly one space.
            EmitInitialism(token.Start, token.Length, match);
            return true;
        }

        /// <summary>
        ///     Emits the spans of a recognized initialism: the spelled letters, then the clitic <c>'s</c> of a plural.
        /// </summary>
        /// <param name="start">The start of the characters the match was recognized from.</param>
        /// <param name="length">The length of those characters: the prefix, the capitals and the plural <c>s</c>.</param>
        /// <param name="match">The recognition.</param>
        private void EmitInitialism(int start, int length, AcronymMatch match)
        {
            if (match.Plural || match.PrefixLength > 0)
            {
                var stemStart = start + match.PrefixLength;
                var stemLength = length - match.PrefixLength - (match.Plural ? 1 : 0);
                Emit(stemStart, stemLength, match.Spoken, NormalizationKind.Initialism, allowRightPad: !match.Plural);
                if (match.Plural)
                {
                    Emit(start + length - 1, 1, "'s", NormalizationKind.Initialism);
                }

                return;
            }

            Emit(start, length, match.Spoken, NormalizationKind.Initialism);
        }

        /// <summary>
        ///     Tries to treat a token as a symbol or mark, or to find a symbol inside a word.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <param name="span">The token's characters.</param>
        /// <returns><see langword="true"/> when at least one span was emitted.</returns>
        private bool TryApplySymbol(NormalizationToken token, ReadOnlySpan<char> span)
        {
            // A single-character token is an operator (only when set apart by whitespace, so
            // "<b>" and "a=b" are left alone) or a mark (which may touch a word).
            if (span.Length == 1)
            {
                var character = span[0];
                if (OperatorWords(character) is { } operatorWords)
                {
                    var leftOpen = token.Start == 0 || char.IsWhiteSpace(_text[token.Start - 1]);
                    var rightOpen = token.End == _text.Length || char.IsWhiteSpace(_text[token.End]);
                    if (!leftOpen || !rightOpen)
                    {
                        return false;
                    }

                    Emit(token.Start, 1, operatorWords, NormalizationKind.Symbol);
                    return true;
                }

                if (MarkWords(character) is { } markWords)
                {
                    Emit(token.Start, 1, markWords, NormalizationKind.Symbol);
                    return true;
                }

                return false;
            }

            // Inside a word: a mark, an ampersand between two letters, or the single slash of a word
            // pair. One left-to-right pass keeps the spans in text order; the sides of a pair that are
            // initialisms (missing/KIA, DOA/POW) are spelled before and after the slash.
            var pairIndex = span.Contains('/') && IsWordPair(span, out var slash) ? slash : -1;
            var emitted = pairIndex >= 0 && EmitInitialismSide(token.Start, span[..pairIndex]);
            for (var i = 0; i < span.Length; i++)
            {
                if (MarkWords(span[i]) is { } words)
                {
                    Emit(token.Start + i, 1, words, NormalizationKind.Symbol);
                    emitted = true;
                }
                else if (span[i] == '&' && i > 0 && i < span.Length - 1 && Rune.IsLetter(RuneBefore(span, i)) && Rune.IsLetter(RuneAt(span, i + 1)))
                {
                    Emit(token.Start + i, 1, " and ", NormalizationKind.Symbol);
                    emitted = true;
                }
                else if (i == pairIndex)
                {
                    Emit(token.Start + i, 1, " slash ", NormalizationKind.Symbol);
                    emitted = true;
                }
            }

            if (pairIndex >= 0)
            {
                emitted |= EmitInitialismSide(token.Start + pairIndex + 1, span[(pairIndex + 1)..]);
            }

            return emitted;
        }

        /// <summary>
        ///     Spells one side of a slash word pair when it is an initialism, decided exactly as a token of its own: listed,
        ///     or two to five capitals without a vowel, and not an ambiguous or unlisted capital word of a shouted sentence.
        /// </summary>
        /// <param name="start">The side's start in the text.</param>
        /// <param name="side">The side's characters: two to many ASCII letters.</param>
        /// <returns><see langword="true"/> when the side was emitted.</returns>
        private bool EmitInitialismSide(int start, ReadOnlySpan<char> side)
        {
            var plainCapital = side.Length <= 6 && char.IsUpper(side[0]);
            if (!_owner._acronyms.TryRecognize(side, plainCapital && IsSentenceAllCapitals(), out var match))
            {
                return false;
            }

            EmitInitialism(start, side.Length, match);
            return true;
        }

        /// <summary>
        ///     Replaces typographic apostrophes between two letters, and the leading apostrophe of
        ///     <c>'tis</c>-style elisions (whole, or split off by the tokenizer as a lone
        ///     apostrophe token), by the plain apostrophe.
        /// </summary>
        /// <param name="index">The token's index.</param>
        /// <param name="span">The token's characters.</param>
        private void EmitElisionApostrophes(int index, ReadOnlySpan<char> span)
        {
            var token = _tokens[index];

            // A lone typographic apostrophe that touches a following elision word ("’" "til").
            if (span.Length == 1 && IsTypographicApostrophe(span[0]))
            {
                var touchesElision = index + 1 < _tokens.Length
                    && _tokens[index + 1].Start == token.End
                    && LeadingElisions.Contains(_tokens[index + 1].In(_text).ToString());
                var leading = !Rune.IsLetterOrDigit(RuneBefore(_text, token.Start));
                if (touchesElision && leading)
                {
                    Emit(token.Start, 1, "'", NormalizationKind.Apostrophe);
                }

                return;
            }

            for (var i = 0; i < span.Length; i++)
            {
                if (!IsTypographicApostrophe(span[i]))
                {
                    continue;
                }

                var betweenLetters = i > 0 && i < span.Length - 1 && Rune.IsLetter(RuneBefore(span, i)) && Rune.IsLetter(RuneAt(span, i + 1));
                var leadingElision = i == 0 && span.Length > 1 && LeadingElisions.Contains(span[1..].ToString());
                if (betweenLetters || leadingElision)
                {
                    Emit(token.Start + i, 1, "'", NormalizationKind.Apostrophe);
                }
            }
        }

        /// <summary>
        ///     Emits one dropped span per maximal run of invisible characters in a token (the
        ///     whole token for a bullet).
        /// </summary>
        /// <param name="token">The token.</param>
        /// <param name="span">The token's characters.</param>
        private void EmitDropped(NormalizationToken token, ReadOnlySpan<char> span)
        {
            if (IsBullet(span))
            {
                Emit(token.Start, token.Length, string.Empty, NormalizationKind.Dropped);
                return;
            }

            var i = 0;
            while (i < span.Length)
            {
                if (!IsDroppedCharacter(span[i]))
                {
                    i++;
                    continue;
                }

                var runStart = i;
                while (i < span.Length && IsDroppedCharacter(span[i]))
                {
                    i++;
                }

                Emit(token.Start + runStart, i - runStart, string.Empty, NormalizationKind.Dropped);
            }
        }

        /// <summary>
        ///     Reads the Unicode scalar that ends immediately before an index, so boundary checks
        ///     see a supplementary-plane character as one character rather than a lone low surrogate.
        /// </summary>
        /// <param name="text">The text to read.</param>
        /// <param name="index">The index the scalar must end at; may be 0 or the text length.</param>
        /// <returns>
        ///     The scalar, or <see cref="Rune.ReplacementChar"/> (neither a letter nor a digit)
        ///     when there is none before <paramref name="index"/> or the text is malformed there.
        /// </returns>
        private static Rune RuneBefore(ReadOnlySpan<char> text, int index)
        {
            Rune.DecodeLastFromUtf16(text[..index], out var rune, out _);
            return rune;
        }

        /// <summary>
        ///     Reads the Unicode scalar that starts at an index; the counterpart of
        ///     <see cref="RuneBefore"/> for the character after a span.
        /// </summary>
        /// <param name="text">The text to read.</param>
        /// <param name="index">The index the scalar starts at; may equal the text length.</param>
        /// <returns>
        ///     The scalar, or <see cref="Rune.ReplacementChar"/> (neither a letter nor a digit)
        ///     when <paramref name="index"/> is at the end of the text or the text is malformed there.
        /// </returns>
        private static Rune RuneAt(ReadOnlySpan<char> text, int index)
        {
            Rune.DecodeFromUtf16(text[index..], out var rune, out _);
            return rune;
        }

        /// <summary>
        ///     Adds a span, giving the replacement one separating space on its left where a letter or
        ///     digit touches the span, or the previous replacement touches it and ends with a letter,
        ///     and on its right where a letter or digit touches the span; the replacement must itself
        ///     start or end with a letter, so spoken words never run together and two adjacent
        ///     replacements are separated by exactly one space.
        /// </summary>
        /// <param name="start">The span's start.</param>
        /// <param name="length">The span's length.</param>
        /// <param name="spoken">The replacement before padding.</param>
        /// <param name="kind">What produced the replacement.</param>
        /// <param name="spelled">
        ///     Whether the replacement is spoken by letter name; <see langword="null"/> decides by
        ///     shape (a letter sequence <c>[A-Z]( [A-Z])*</c> before padding is spelled).
        /// </param>
        /// <param name="allowRightPad">Whether the right-hand separating space may be added; false only where the next piece must stay glued.</param>
        private readonly void Emit(int start, int length, string spoken, NormalizationKind kind, bool? spelled = null, bool allowRightPad = true)
        {
            var isSpelled = spelled ?? (kind != NormalizationKind.Override && SpelledGrammar.IsLetterSequence(spoken));

            // Dropped and apostrophe replacements are never padded: one is empty and the other
            // must stay glued to its word.
            if (kind is not (NormalizationKind.Dropped or NormalizationKind.Apostrophe))
            {
                var end = start + length;
                // The neighbors are read as whole Unicode scalars, not UTF-16 code units, so a
                // supplementary-plane letter or digit (a surrogate pair) counts as one.
                var padLeft = char.IsLetter(spoken[0])
                    && (Rune.IsLetterOrDigit(RuneBefore(_text, start)) || _builder.TouchesPreviousSpokenLetter(start));
                var padRight = allowRightPad && Rune.IsLetterOrDigit(RuneAt(_text, end)) && char.IsLetter(spoken[^1]);
                if (padLeft || padRight)
                {
                    spoken = (padLeft ? " " : string.Empty) + spoken + (padRight ? " " : string.Empty);
                }
            }

            _builder.Add(new NormalizedSpan(start, length, spoken, kind, isSpelled));
        }

        /// <summary>
        ///     Determines the grammatical role of a clitic from the words around it.
        /// </summary>
        /// <param name="index">The clitic token's index.</param>
        /// <param name="provisional">
        ///     The role the clitic's spelling alone gives; <see cref="CliticKind.Is"/> stands for an
        ///     <c>'s</c> and <see cref="CliticKind.Would"/> for a <c>'d</c>, which need context.
        /// </param>
        /// <returns>The final role; never <see cref="CliticKind.None"/>.</returns>
        private readonly CliticKind ClassifyClitic(int index, CliticKind provisional)
        {
            if (provisional == CliticKind.Would)
            {
                // 'd is "had" before a past participle (optionally after one adverb), else "would".
                var following = NextWord(index, SkippedAfterD);
                return following is not null && HadFollowers.Contains(following) ? CliticKind.Had : CliticKind.Would;
            }

            if (provisional != CliticKind.Is)
            {
                return provisional;
            }

            // 's: "let's", a contraction (is/has) or a possessive, from the host and the next word.
            var host = index > 0 && _tokens[index - 1].End == _tokens[index].Start && char.IsLetter(_text[_tokens[index - 1].Start])
                ? _tokens[index - 1].In(_text).ToString()
                : null;
            if (host is not null && string.Equals(host, "let", StringComparison.OrdinalIgnoreCase))
            {
                return CliticKind.Us;
            }

            var next = NextWord(index, SkippedAfterS);
            var contraction = host is not null && ContractionHosts.Contains(host);
            if (!contraction)
            {
                // A noun or name host: a contraction only when the next word says so.
                contraction = next is not null
                    && (PossessiveContractionNext.Contains(next) || (next.Length >= 5 && next.EndsWith("ing", StringComparison.OrdinalIgnoreCase)));
            }

            if (!contraction)
            {
                return CliticKind.Possessive;
            }

            return next is not null && HasFollowers.Contains(next) ? CliticKind.Has : CliticKind.Is;
        }

        /// <summary>
        ///     Finds the word after a clitic, skipping at most one of the given adverbs, without
        ///     leaving the sentence.
        /// </summary>
        /// <param name="index">The clitic token's index.</param>
        /// <param name="skipped">The adverbs that may be skipped.</param>
        /// <returns>The word, or <see langword="null"/> when there is none.</returns>
        private readonly string? NextWord(int index, HashSet<string> skipped)
        {
            var word = WordAt(index + 1);
            if (word is not null && skipped.Contains(word))
            {
                word = WordAt(index + 2);
            }

            return word;
        }

        /// <summary>
        ///     Returns the text of a word token that does not start a new sentence.
        /// </summary>
        /// <param name="index">The token's index.</param>
        /// <returns>The word, or <see langword="null"/> when the token does not exist, starts a sentence or is not a word.</returns>
        private readonly string? WordAt(int index)
        {
            if (index >= _tokens.Length || _tokens[index].StartsSentence || !char.IsLetter(_text[_tokens[index].Start]))
            {
                return null;
            }

            return _tokens[index].In(_text).ToString();
        }

        /// <summary>
        ///     Tells whether the current tokenizer sentence is written entirely in capitals: at
        ///     least three alphabetic tokens of two or more letters, all upper-case. Computed
        ///     once per sentence.
        /// </summary>
        /// <returns><see langword="true"/> for a shouted sentence.</returns>
        private bool IsSentenceAllCapitals()
        {
            if (_allCapitals != 0)
            {
                return _allCapitals == 2;
            }

            var words = 0;
            var allUpper = true;
            for (var i = _sentenceStart; i < _tokens.Length && allUpper; i++)
            {
                if (i > _sentenceStart && _tokens[i].StartsSentence)
                {
                    break;
                }

                var token = _tokens[i].In(_text);
                if (token.Length >= 2 && IsAllLetters(token))
                {
                    words++;
                    allUpper = IsAllUpper(token);
                }
            }

            _allCapitals = allUpper && words >= 3 ? 2 : 1;
            return _allCapitals == 2;
        }

        /// <summary>
        ///     Tells whether a listed ambiguous word (<c>AM</c>, <c>US</c>, <c>IT</c>, <c>POW</c>) or an ordinary vowel-less
        ///     word (<c>BY</c>, <c>MY</c>, <c>TRY</c>; see <see cref="AcronymRecognizer.IsVowellessWord"/>) sits in a shouted
        ///     run of capitals inside a sentence that is not all capitals: a run of consecutive all-capital words, which
        ///     ends at a lower-case word, a number, a punctuation mark or the sentence end, with at least
        ///     <see cref="ShoutedRunEvidenceWords"/> (listed words) or <see cref="ShoutedVowellessEvidenceWords"/>
        ///     (vowel-less words) other words of two or more letters that cannot be initialisms.
        ///     The evidence words are what tells shouting (<c>FOR I AM CHARLES LE SORCIER</c>, <c>NOTE BY TEST SUBJECT</c>)
        ///     from a list of initialisms (<c>the US FBI CIA</c>), where the neighbors are initialisms themselves.
        /// </summary>
        /// <param name="index">The token's index.</param>
        /// <param name="span">The token's characters.</param>
        /// <returns><see langword="true"/> when the word is to be left as written.</returns>
        private bool IsShoutedAmbiguousWord(int index, ReadOnlySpan<char> span)
        {
            var required = 0;
            if (_owner._acronyms.IsAmbiguous(span))
            {
                required = ShoutedRunEvidenceWords;
            }
            else if (AcronymRecognizer.IsVowellessWord(span))
            {
                required = ShoutedVowellessEvidenceWords;
            }

            if (required == 0)
            {
                return false;
            }

            var evidence = 0;

            // Walk left to the start of the run, then right to its end; a token that starts a sentence is the last
            // of its direction (to the left) or ends the run (to the right).
            for (var i = index - 1; i >= 0 && !_tokens[i + 1].StartsSentence; i--)
            {
                if (!TryClassifyRunWord(_tokens[i].In(_text), out var isEvidence))
                {
                    break;
                }

                evidence += isEvidence ? 1 : 0;
            }

            for (var i = index + 1; i < _tokens.Length && !_tokens[i].StartsSentence; i++)
            {
                if (!TryClassifyRunWord(_tokens[i].In(_text), out var isEvidence))
                {
                    break;
                }

                evidence += isEvidence ? 1 : 0;
            }

            return evidence >= required;
        }

        /// <summary>
        ///     Classifies a token as a member of a run of capitals.
        /// </summary>
        /// <param name="token">The token's characters.</param>
        /// <param name="isEvidence">
        ///     Whether the word is evidence of shouting: two or more letters and not shaped like an initialism.
        /// </param>
        /// <returns>
        ///     <see langword="true"/> when the token is a word in capitals (letters and apostrophes, starting with a
        ///     letter); <see langword="false"/> for anything that ends a run.
        /// </returns>
        private readonly bool TryClassifyRunWord(ReadOnlySpan<char> token, out bool isEvidence)
        {
            isEvidence = false;
            if (token.Length == 0 || !char.IsLetter(token[0]))
            {
                return false;
            }

            var letters = 0;
            foreach (var character in token)
            {
                if (char.IsLetter(character))
                {
                    if (!char.IsUpper(character))
                    {
                        return false;
                    }

                    letters++;
                }
                else if (character is not ('\'' or '\u2019'))
                {
                    return false;
                }
            }

            isEvidence = letters >= 2 && !_owner._acronyms.HasInitialismShape(token);
            return true;
        }

        /// <summary>
        ///     Tells whether the token after <paramref name="index"/> is a lone period touching it.
        /// </summary>
        /// <param name="index">The token's index.</param>
        /// <returns><see langword="true"/> when a separate period token follows without a gap.</returns>
        private readonly bool HasAdjacentPeriodToken(int index) =>
            index + 1 < _tokens.Length
            && _tokens[index + 1].Length == 1
            && _tokens[index + 1].Start == _tokens[index].End
            && _text[_tokens[index].End] == '.';

        /// <summary>
        ///     Tells whether a token is a closing quote or bracket.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <returns><see langword="true"/> for a single closing character.</returns>
        private readonly bool IsClosingMark(NormalizationToken token) =>
            token.Length == 1 && _text[token.Start] is ')' or ']' or '}' or '"' or '\'' or '\u201D' or '\u2019' or '\u00BB';
    }

    /// <summary>The values of the number words below twenty.</summary>
    private static readonly string[] SmallNumberWords =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve",
        "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
    ];

    /// <summary>The number words of the tens, twenty first (index 0 is twenty).</summary>
    private static readonly string[] TensNumberWords = ["twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    /// <summary>
    ///     The fraction words after a whole number (<c>one half</c>, <c>three quarters</c>): the denominator and whether the
    ///     word is the plural (which follows a numerator of two or more; the singular follows exactly one).
    /// </summary>
    private static readonly Dictionary<string, (int Denominator, bool Plural)> FractionWords = new()
    {
        ["half"] = (2, false),
        ["halves"] = (2, true),
        ["third"] = (3, false),
        ["thirds"] = (3, true),
        ["quarter"] = (4, false),
        ["quarters"] = (4, true),
        ["fourth"] = (4, false),
        ["fourths"] = (4, true),
        ["fifth"] = (5, false),
        ["fifths"] = (5, true),
        ["sixth"] = (6, false),
        ["sixths"] = (6, true),
        ["seventh"] = (7, false),
        ["sevenths"] = (7, true),
        ["eighth"] = (8, false),
        ["eighths"] = (8, true),
        ["ninth"] = (9, false),
        ["ninths"] = (9, true),
        ["tenth"] = (10, false),
        ["tenths"] = (10, true),
    };

    /// <summary>The longest run of digits of one part of a restated number, so every exact value fits in a <see cref="long"/>.</summary>
    private const int MaxRestatedDigits = 9;

    /// <summary>
    ///     Reads the exact value of a number written in digits: a plain integer, an integer with thousands separators
    ///     (<c>3,000</c>), a decimal (<c>8.5</c>, <c>1,200.50</c>) or a slash fraction (<c>1/2</c>), each part of at most nine
    ///     digits.
    /// </summary>
    /// <param name="token">The token's characters, starting with a digit.</param>
    /// <param name="value">The reduced numerator and denominator when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the token is exactly one number of those shapes.</returns>
    internal static bool TryParseDigitsValue(ReadOnlySpan<char> token, out (long Numerator, long Denominator) value)
    {
        value = default;
        var slash = token.IndexOf('/');
        if (slash >= 0)
        {
            // A fraction: plain integers on both sides, a denominator that is not zero
            if (!TryParseDigitRun(token[..slash], out var top) || !TryParseDigitRun(token[(slash + 1)..], out var bottom) || bottom == 0)
            {
                return false;
            }

            value = ReduceValue(top, bottom);
            return true;
        }

        var point = token.IndexOf('.');
        var whole = point >= 0 ? token[..point] : token;
        if (!TryParseWholeNumber(whole, out var integer))
        {
            return false;
        }

        if (point < 0)
        {
            value = (integer, 1);
            return true;
        }

        var fraction = token[(point + 1)..];
        if (!TryParseDigitRun(fraction, out var digits))
        {
            return false;
        }

        long scale = 1;
        for (var i = 0; i < fraction.Length; i++)
        {
            scale *= 10;
        }

        value = ReduceValue((integer * scale) + digits, scale);
        return true;
    }

    /// <summary>
    ///     Reads a run of one to nine ASCII digits.
    /// </summary>
    /// <param name="digits">The characters.</param>
    /// <param name="value">The value when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the characters are only digits.</returns>
    private static bool TryParseDigitRun(ReadOnlySpan<char> digits, out long value)
    {
        value = 0;
        if (digits.Length is 0 or > MaxRestatedDigits)
        {
            return false;
        }

        foreach (var character in digits)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }

            value = (value * 10) + (character - '0');
        }

        return true;
    }

    /// <summary>
    ///     Reads a whole number written in digits, plain or with comma separators between groups of three
    ///     (<c>3,000</c>, <c>1,200,000</c>), of at most nine digits.
    /// </summary>
    /// <param name="text">The characters.</param>
    /// <param name="value">The value when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the characters are one such number.</returns>
    private static bool TryParseWholeNumber(ReadOnlySpan<char> text, out long value)
    {
        value = 0;
        if (text.IndexOf(',') < 0)
        {
            return TryParseDigitRun(text, out value);
        }

        // Separators: one to three digits, then groups of exactly three
        long total = 0;
        var digitCount = 0;
        var group = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && char.IsAsciiDigit(text[i]))
            {
                group++;
                digitCount++;
                total = (total * 10) + (text[i] - '0');
                continue;
            }

            var firstGroup = i == group;
            if (group == 0 || group > 3 || (!firstGroup && group != 3) || digitCount > MaxRestatedDigits || (i < text.Length && text[i] != ','))
            {
                return false;
            }

            group = 0;
        }

        value = total;
        return true;
    }

    /// <summary>
    ///     Reduces a fraction to lowest terms.
    /// </summary>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator, greater than zero.</param>
    /// <returns>The reduced numerator and denominator, so equal values are equal tuples.</returns>
    private static (long Numerator, long Denominator) ReduceValue(long numerator, long denominator)
    {
        var a = numerator;
        var b = denominator;
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a == 0 ? (numerator, denominator) : (numerator / a, denominator / a);
    }

    /// <summary>
    ///     Reads the exact value of a number written in words: a cardinal below a billion (see
    ///     <see cref="TryParseNumberWords"/>), a cardinal and <c>point</c> and digit words (<c>eight point five</c>, read digit
    ///     by digit), or a cardinal and a fraction word (<c>one half</c>, <c>three quarters</c>).
    /// </summary>
    /// <param name="words">The lower-case words (the parts of a hyphenated word are separate words).</param>
    /// <param name="value">The reduced numerator and denominator when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the words are one well-formed number of those shapes.</returns>
    internal static bool TryParseNumberWordsValue(IReadOnlyList<string> words, out (long Numerator, long Denominator) value)
    {
        value = default;
        if (words.Count == 0)
        {
            return false;
        }

        // A fraction word ends the number: a numerator of one before a singular word, two or more before a plural
        if (FractionWords.TryGetValue(words[^1], out var fraction))
        {
            var numerator = words.Take(words.Count - 1).ToList();
            if (numerator.Count == 0 || !TryParseNumberWords(numerator, out var top) || top < 1 || (fraction.Plural ? top < 2 : top != 1))
            {
                return false;
            }

            value = ReduceValue(top, fraction.Denominator);
            return true;
        }

        // A decimal: the whole number, point, and one to nine digit words
        var point = words.ToList().IndexOf("point");
        if (point < 0)
        {
            if (!TryParseNumberWords(words, out var whole))
            {
                return false;
            }

            value = (whole, 1);
            return true;
        }

        var digitWords = words.Count - point - 1;
        if (point == 0 || digitWords is < 1 or > MaxRestatedDigits || !TryParseNumberWords(words.Take(point).ToList(), out var integer))
        {
            return false;
        }

        long digits = 0;
        long scale = 1;
        for (var i = point + 1; i < words.Count; i++)
        {
            var digit = Array.IndexOf(SmallNumberWords, words[i]);
            if (digit is < 0 or > 9)
            {
                return false;
            }

            digits = (digits * 10) + digit;
            scale *= 10;
        }

        value = ReduceValue((integer * scale) + digits, scale);
        return true;
    }

    /// <summary>
    ///     Reads the value of a cardinal number written in words, below a billion.
    /// </summary>
    /// <param name="words">The lower-case words (the parts of a hyphenated word are separate words).</param>
    /// <param name="value">The value when this method returns <see langword="true"/>.</param>
    /// <returns>
    ///     <see langword="true"/> when the words are one well-formed number (<c>three</c>, <c>twenty five</c>,
    ///     <c>one hundred and five</c>, <c>two thousand</c>); <see langword="false"/> for any other word or order
    ///     (<c>three two</c>, <c>hundred</c>).
    /// </returns>
    internal static bool TryParseNumberWords(IReadOnlyList<string> words, out long value)
    {
        value = 0;
        long total = 0;
        long group = 0;
        long lastScale = 0;

        // What the previous word was: start, unit or teen, ten, hundred, and, scale
        var last = 's';
        foreach (var word in words)
        {
            var small = Array.IndexOf(SmallNumberWords, word);
            var tens = Array.IndexOf(TensNumberWords, word);
            var opensPlace = last is 's' or 'h' or 'a' or 'k';
            if (small >= 0)
            {
                // Zero only alone; a unit after a ten (twenty five); never after another unit or a teen
                var allowed = small == 0 ? words.Count == 1 : opensPlace || (last == 't' && small < 10);
                if (!allowed)
                {
                    return false;
                }

                group += small;
                last = 'u';
            }
            else if (tens >= 0)
            {
                if (!opensPlace)
                {
                    return false;
                }

                group += (tens + 2) * 10;
                last = 't';
            }
            else if (word == "hundred")
            {
                if (last != 'u' || group is < 1 or > 9)
                {
                    return false;
                }

                group *= 100;
                last = 'h';
            }
            else if (word == "and")
            {
                if (last is not ('h' or 'k'))
                {
                    return false;
                }

                last = 'a';
            }
            else if (word is "thousand" or "million")
            {
                long scale = word == "thousand" ? 1_000 : 1_000_000;
                if (last is not ('u' or 't' or 'h') || group == 0 || (lastScale != 0 && scale >= lastScale))
                {
                    return false;
                }

                total += group * scale;
                group = 0;
                lastScale = scale;
                last = 'k';
            }
            else
            {
                return false;
            }
        }

        if (last is 's' or 'a')
        {
            return false;
        }

        value = total + group;
        return true;
    }

    /// <summary>
    ///     Recognizes a clitic token by its spelling.
    /// </summary>
    /// <param name="span">The token's characters.</param>
    /// <param name="kind">
    ///     The role the spelling gives: a fixed one, <see cref="CliticKind.Is"/> for an <c>'s</c>
    ///     or <see cref="CliticKind.Would"/> for a <c>'d</c> (both refined by context later).
    /// </param>
    /// <param name="apostropheOffset">The offset of the apostrophe inside the token.</param>
    /// <returns><see langword="true"/> for <c>n't</c>, <c>'re</c>, <c>'ve</c>, <c>'ll</c>, <c>'m</c>, <c>'s</c> and <c>'d</c> in any apostrophe style.</returns>
    internal static bool TryGetClitic(ReadOnlySpan<char> span, out CliticKind kind, out int apostropheOffset)
    {
        kind = CliticKind.None;
        apostropheOffset = 0;

        // "n't": the apostrophe is the second character.
        if (span.Length == 3 && char.ToLowerInvariant(span[0]) == 'n' && IsApostrophe(span[1]) && char.ToLowerInvariant(span[2]) == 't')
        {
            kind = CliticKind.Not;
            apostropheOffset = 1;
            return true;
        }

        // Every other clitic starts with the apostrophe.
        if (span.Length is 2 or 3 && IsApostrophe(span[0]))
        {
            var rest = span[1..];
            kind = rest.Length == 1
                ? char.ToLowerInvariant(rest[0]) switch
                {
                    's' => CliticKind.Is,
                    'd' => CliticKind.Would,
                    'm' => CliticKind.Am,
                    _ => CliticKind.None,
                }
                : (char.ToLowerInvariant(rest[0]), char.ToLowerInvariant(rest[1])) switch
                {
                    ('r', 'e') => CliticKind.Are,
                    ('v', 'e') => CliticKind.Have,
                    ('l', 'l') => CliticKind.Will,
                    _ => CliticKind.None,
                };
            return kind != CliticKind.None;
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a token consists of a lone <c>/</c>-separated pair of words such as
    ///     <c>he/she</c>: two to many ASCII letters, one slash, two to many ASCII letters.
    /// </summary>
    /// <param name="span">The token's characters.</param>
    /// <param name="slashIndex">The offset of the slash when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a word pair.</returns>
    internal static bool IsWordPair(ReadOnlySpan<char> span, out int slashIndex)
    {
        slashIndex = span.IndexOf('/');
        if (slashIndex < 2 || span.Length - slashIndex - 1 < 2)
        {
            return false;
        }

        for (var i = 0; i < span.Length; i++)
        {
            if (i != slashIndex && !(span[i] is >= 'A' and <= 'Z' or >= 'a' and <= 'z'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Gets the words an operator symbol is spoken as.
    /// </summary>
    /// <param name="character">The symbol.</param>
    /// <returns>The spoken words, or <see langword="null"/> when the character is not a handled operator.</returns>
    internal static string? OperatorWords(char character) => character switch
    {
        '&' => "and",
        '@' => "at",
        '+' => "plus",
        '=' => "equals",
        '<' => "less than",
        '>' => "greater than",
        '/' => "slash",
        '\\' => "backslash",
        '\u00D7' => "times",
        '\u00F7' => "divided by",
        '\u00B1' => "plus or minus",
        '\u2248' => "approximately equal to",
        '\u2260' => "not equal to",
        '\u2264' => "less than or equal to",
        '\u2265' => "greater than or equal to",
        _ => null,
    };

    /// <summary>
    ///     Gets the words a mark is spoken as.
    /// </summary>
    /// <param name="character">The mark.</param>
    /// <returns>The spoken words, or <see langword="null"/> when the character is not a handled mark.</returns>
    internal static string? MarkWords(char character) => character switch
    {
        '\u00A9' => "copyright",
        '\u00AE' => "registered",
        '\u2122' => "trademark",
        '\u00A7' => "section",
        '\u00B6' => "paragraph",
        _ => null,
    };

    /// <summary>
    ///     Tells whether a span contains a character that is spoken as nothing.
    /// </summary>
    /// <param name="span">The characters.</param>
    /// <returns><see langword="true"/> when any character is in the dropped set.</returns>
    internal static bool ContainsDropped(ReadOnlySpan<char> span)
    {
        foreach (var character in span)
        {
            if (IsDroppedCharacter(character))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a character is an invisible format character that is spoken as nothing.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>
    ///     <see langword="true"/> for the soft hyphen, zero-width space, word joiner, byte-order
    ///     mark, the left-to-right and right-to-left marks and the bidirectional embedding and
    ///     isolate controls. The zero-width joiners are not included because they glue emoji.
    /// </returns>
    internal static bool IsDroppedCharacter(char character) =>
        character is '\u00AD' or '\u200B' or '\u2060' or '\uFEFF' or '\u200E' or '\u200F'
        || character is >= '\u202A' and <= '\u202E'
        || character is >= '\u2066' and <= '\u2069';

    /// <summary>
    ///     Tells whether a token is a standalone bullet.
    /// </summary>
    /// <param name="span">The token's characters.</param>
    /// <returns><see langword="true"/> for a single bullet character.</returns>
    internal static bool IsBullet(ReadOnlySpan<char> span) =>
        span.Length == 1 && span[0] is '\u2022' or '\u2023' or '\u25E6' or '\u2043' or '\u25AA' or '\u25CF';

    /// <summary>
    ///     Tells whether a character is any apostrophe style.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for U+0027, U+2018, U+2019, U+201B and U+02BC.</returns>
    internal static bool IsApostrophe(char character) => character == '\'' || IsTypographicApostrophe(character);

    /// <summary>
    ///     Tells whether a character is the plain ASCII apostrophe.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for U+0027.</returns>
    internal static bool IsPlainApostrophe(char character) => character == '\'';

    /// <summary>
    ///     Tells whether a character is a typographic apostrophe.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for U+2018, U+2019, U+201B and U+02BC.</returns>
    internal static bool IsTypographicApostrophe(char character) =>
        character is '\u2018' or '\u2019' or '\u201B' or '\u02BC';

    /// <summary>
    ///     Tells whether every character is a letter.
    /// </summary>
    /// <param name="span">The characters.</param>
    /// <returns><see langword="true"/> when all characters are letters.</returns>
    internal static bool IsAllLetters(ReadOnlySpan<char> span)
    {
        foreach (var character in span)
        {
            if (!char.IsLetter(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Tells whether every character is upper-case.
    /// </summary>
    /// <param name="span">The characters.</param>
    /// <returns><see langword="true"/> when all characters are upper-case.</returns>
    internal static bool IsAllUpper(ReadOnlySpan<char> span)
    {
        foreach (var character in span)
        {
            if (!char.IsUpper(character))
            {
                return false;
            }
        }

        return true;
    }
}
