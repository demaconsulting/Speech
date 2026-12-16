using System.Globalization;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The readings of words that the decision table calls (ideas I-13, I-41, I-42, I-46 to I-52, I-55, I-56, I-58 and I-65):
///     Roman numerals, abbreviations and titles, initialisms, places, plurals and the letter and hyphen parts of a token. Each
///     reading takes the pieces around the one being decided and returns the <see cref="Reading"/>; whether a piece is one of
///     these is decided by the rules, never here. Stateless and thread-safe.
/// </summary>
internal static class WordReadings
{
    /// <summary>The Roman numeral symbols from the largest down, for the canonical form of a value.</summary>
    private static readonly (int Value, string Symbol)[] RomanSymbols =
        [(1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")];

    /// <summary>The most pieces <see cref="IsShoutedSentence"/> looks back from a piece; it looks twice as far forward from the start it finds.</summary>
    private const int ShoutScanPieces = 32;

    /// <summary>
    ///     The articles and determiners after which a capital <c>A</c> is a letter (<c>an A</c>, <c>the A team</c>): an article never follows one.
    ///     A closed class of function words.
    /// </summary>
    private static readonly HashSet<string> LetterLabelDeterminers = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "this", "that", "my", "your", "his", "her", "our", "their", "its", "no", "every", "each", "any", "some",
    };

    /// <summary>
    ///     The grammar words and the common verbs after which a capital <c>A</c> stays the article of a title-case phrase
    ///     (<c>Have A Nice Day</c>, <c>Alice Has A Cat</c>, <c>Return Of A King</c>) when the word is capitalized in the middle of a sentence and
    ///     not a label: prepositions, conjunctions, auxiliaries, wh-words, adverbs and the verbs that most often head such a phrase. Closed by
    ///     necessity: the normalizer has no dictionary or tagger, so the verbs of a title cannot be told apart from the nouns of a label in
    ///     general; the capitalized word after the <c>A</c> catches the rest.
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

    /// <summary>
    ///     Gets the offset just after a period that touches the end of a piece (the period of an abbreviation).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns>The offset after the period, or -1 when no period touches the piece.</returns>
    internal static int PeriodEnd(CueContext cue, int index) =>
        cue.TouchesNext(index) && cue[index + 1].Shape == PieceShape.Punct && cue.Text[cue[index + 1].Start] == '.' ? cue[index + 1].End : -1;

    /// <summary>
    ///     Finds the first word-like piece at or after an index, looking through opening and closing brackets and quotes.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="from">The index to start at.</param>
    /// <returns>The index of the piece, or -1 when other punctuation or the end of the text comes first.</returns>
    internal static int WordAfter(CueContext cue, int from)
    {
        for (var i = from; i < cue.Count; i++)
        {
            if (cue[i].Shape != PieceShape.Punct)
            {
                return i;
            }

            if (cue.Text[cue[i].Start] is not ('(' or '[' or '{' or '"' or '\u201C' or '\u00AB' or '\'' or '\u2018' or ')' or ']' or '}' or '\u201D' or '\u00BB'))
            {
                return -1;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Tells whether a piece is a capitalized word that is no sentence starter, so it can be a name.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece; negative for none.</param>
    /// <returns><see langword="true"/> for a name-like word.</returns>
    internal static bool IsNameWord(CueContext cue, int index) =>
        index >= 0 && cue[index].Shape == PieceShape.Word && char.IsUpper(cue.Text[cue[index].Start]) && !cue.IsExact(CueGroup.Starter, index);

    /// <summary>
    ///     Tells whether letters are all Roman numeral letters in any case.
    /// </summary>
    /// <param name="text">The characters.</param>
    /// <returns><see langword="true"/> for one or more of <c>IVXLCDM</c>.</returns>
    internal static bool IsRomanLetters(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (char.ToUpperInvariant(c) is not ('I' or 'V' or 'X' or 'L' or 'C' or 'D' or 'M'))
            {
                return false;
            }
        }

        return !text.IsEmpty;
    }

    /// <summary>
    ///     Tells whether text is made of upper-case ASCII letters only.
    /// </summary>
    /// <param name="text">The characters.</param>
    /// <returns><see langword="true"/> for one or more capitals.</returns>
    internal static bool IsUpperLetters(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (c is < 'A' or > 'Z')
            {
                return false;
            }
        }

        return !text.IsEmpty;
    }

    /// <summary>
    ///     Reads a Roman numeral in any case; only the canonical form is a numeral (<c>IIII</c>, <c>VX</c> and <c>IC</c> are not).
    /// </summary>
    /// <param name="letters">The characters.</param>
    /// <param name="value">The value, 1 to 3999.</param>
    /// <returns><see langword="true"/> for a valid numeral.</returns>
    internal static bool TryRoman(ReadOnlySpan<char> letters, out int value)
    {
        value = 0;
        if (letters.Length is 0 or > 15 || !IsRomanLetters(letters))
        {
            return false;
        }

        var total = 0;
        for (var i = 0; i < letters.Length; i++)
        {
            var current = RomanDigit(letters[i]);
            total += i + 1 < letters.Length && current < RomanDigit(letters[i + 1]) ? -current : current;
        }

        var rest = total;
        var offset = 0;
        foreach (var (amount, symbol) in RomanSymbols)
        {
            while (rest >= amount)
            {
                if (offset + symbol.Length > letters.Length || !letters.Slice(offset, symbol.Length).Equals(symbol, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                offset += symbol.Length;
                rest -= amount;
            }
        }

        var valid = total is > 0 and < 4000 && offset == letters.Length;
        value = valid ? total : 0;
        return valid;
    }

    /// <summary>
    ///     Tells whether a valid numeral that no context decided is read as a number: <c>II</c>, <c>XI</c> and three or more letters, but for the
    ///     words and initialisms among them (<c>MIX</c>, <c>LIV</c>, <c>CLI</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="letters">The capital letters of a valid numeral.</param>
    /// <returns><see langword="true"/> for a numeral that is read as a number.</returns>
    internal static bool IsPlainNumeral(CueContext cue, ReadOnlySpan<char> letters) =>
        (letters.SequenceEqual("II") || letters.SequenceEqual("XI") || letters.Length >= 3)
        && letters.ToString() is var word && !cue.Data.IsExact(CueGroup.NonNumeral, word)
        && !cue.Data.TryGetAcronym(word, out _);

    /// <summary>
    ///     Gets the context that decides how a Roman numeral is read from the one or two words before it (list L-16).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the numeral.</param>
    /// <returns>The kind of the context; <see cref="RomanContextKind.Regnal"/> also for a name after a ruler's name or title; <see langword="null"/> for none.</returns>
    internal static RomanContextKind? RomanContext(CueContext cue, int index)
    {
        var one = cue.Previous(index);

        // A head abbreviation with its period before the numeral (Vol. II, Ch. IV)
        if (one < 0 && index >= 2 && cue[index - 1].Shape == PieceShape.Punct && cue.Text[cue[index - 1].Start] == '.' && cue.TouchesNext(index - 2)
            && cue.Data.TryGetRomanContext(cue.Word(index - 2), out var abbreviation))
        {
            return abbreviation.Kind;
        }
        if (one < 0)
        {
            // A ruler's name before a comma (John Smith, III, signed) still decides
            var skipped = index > 0 && cue[index - 1].Shape == PieceShape.Punct && cue.Text[cue[index - 1].Start] == ',' ? RomanContext(cue, index - 1) : null;
            return skipped == RomanContextKind.Regnal ? skipped : null;
        }

        var two = cue.Previous(one);
        if (two >= 0 && cue.Data.TryGetRomanContext(cue.Word(two) + " " + cue.Word(one), out var pair))
        {
            return pair.Kind;
        }

        if (cue.Data.TryGetRomanContext(cue.Word(one), out var single) && single.Kind != RomanContextKind.RegnalTitle)
        {
            return single.Kind;
        }

        // A capitalized name after a ruler's name or title: King Zog II, John Smith III
        var name = cue[one].Shape == PieceShape.Word && char.IsUpper(cue.Text[cue[one].Start]);
        return name && two >= 0 && cue.Data.TryGetRomanContext(cue.Word(two), out var title) && title.Kind is RomanContextKind.Regnal or RomanContextKind.RegnalTitle
            ? RomanContextKind.Regnal
            : null;
    }

    /// <summary>
    ///     Tells whether a piece is a single capital with its period before a name or another initial (<c>J. Smith</c>, <c>A. B. Jones</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the one-letter piece.</param>
    /// <returns><see langword="true"/> for an initial.</returns>
    internal static bool IsInitial(CueContext cue, int index)
    {
        var next = WordAfter(cue, index + 2);
        var named = IsNameWord(cue, next) || (next >= 0 && cue[next].Length == 1 && char.IsUpper(cue.Text[cue[next].Start]) && PeriodEnd(cue, next) >= 0);
        return cue[index].Length == 1 && char.IsUpper(cue.Text[cue[index].Start]) && PeriodEnd(cue, index) >= 0
            && ((named && !cue.IsExact(CueGroup.NameSuffix, next)) || FollowsTitleOrInitial(cue, index));
    }

    /// <summary>
    ///     Tells whether a title or another initial with its period stands right before a piece (<c>Mr. W.</c>, <c>J. A.</c>), which makes a capital with its period an initial wherever the name goes on.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a piece after a title or an initial.</returns>
    internal static bool FollowsTitleOrInitial(CueContext cue, int index)
    {
        if (index < 2 || cue[index - 1].Shape != PieceShape.Punct || cue.Text[cue[index - 1].Start] != '.' || !cue.TouchesNext(index - 2))
        {
            return false;
        }

        var word = cue.Word(index - 2);
        return (word.Length == 1 && char.IsUpper(word[0]))
            || cue.Data.GetAbbreviations(word + ".").Any(row => row.Role == AbbreviationRole.Prefix && (row.Note.StartsWith("title", StringComparison.Ordinal) || row.Note.StartsWith("rank", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Tells whether an all-capital word is part of a shouted run: a neighbor is an ordinary all-capital word.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the all-capital word.</param>
    /// <returns><see langword="true"/> for a word in an all-capital run of ordinary words.</returns>
    internal static bool IsShouted(CueContext cue, int index)
    {
        var before = index;

        // The period that touches an abbreviation (DR. JONES) is no sentence mark that ends the look ahead
        var after = PeriodEnd(cue, index) >= 0 ? index + 1 : index;
        for (var step = 0; step < 3; step++)
        {
            before = before < 0 ? -1 : StepWord(cue, before, -1);
            after = after < 0 ? -1 : StepWord(cue, after, 1);
            if (IsShoutedWord(cue, before) || IsShoutedWord(cue, after))
            {
                return true;
            }

            // The evidence must be a run: a capitalized ordinary word (Henry in "OR; Henry VIII") ends the look in its direction
            before = IsTitleCaseWord(cue, before) ? -1 : before;
            after = IsTitleCaseWord(cue, after) ? -1 : after;
        }

        return false;
    }

    /// <summary>Tells whether a piece is a capitalized ordinary word (Henry), which is no part of an all-capital run; the plural s of an initialism (SCPs) does not make one.</summary>
    private static bool IsTitleCaseWord(CueContext cue, int index)
    {
        if (index < 0)
        {
            return false;
        }

        var span = cue.SpanOf(index);
        var body = span.Length > 2 && span[^1] == 's' && char.IsAsciiLetterUpper(span[^2]) ? span[..^1] : span;
        return char.IsAsciiLetterUpper(body[0]) && body.IndexOfAnyInRange('a', 'z') >= 0;
    }

    /// <summary>Finds the word-like piece before or after a piece, looking across commas, colons, brackets and quotes but not across a sentence mark.</summary>
    private static int StepWord(CueContext cue, int from, int direction)
    {
        var i = from + direction;
        while (i >= 0 && i < cue.Count && cue[i].Shape == PieceShape.Punct && cue.Text[cue[i].Start] is not ('.' or '!' or '?'))
        {
            i += direction;
        }

        return i >= 0 && i < cue.Count && cue[i].Shape != PieceShape.Punct ? i : -1;
    }

    /// <summary>
    ///     Spells an all-capital run: a listed form in its listed reading, otherwise the letters of the fallback test of I-49.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="run">One or more capitals.</param>
    /// <param name="shouted">Whether the run is inside shouted text, where a word with a vowel stays a word.</param>
    /// <returns>The spoken words, or <see langword="null"/> when the run stays as written (a word or a single letter).</returns>
    internal static string? SpellRun(NormalizationData data, string run, bool shouted = false)
    {
        if (data.TryGetAcronym(run, out var info))
        {
            // A word acronym written in capitals that is said with other case (FIPS is "Fips") is replaced by it
            var sameWord = info.Mode == AcronymMode.Word && info.Spoken == run;
            return sameWord ? null : info.Spoken;
        }

        return IsSpelledByFallback(run, shouted) ? Verbalizers.Letters(run) : null;
    }

    /// <summary>
    ///     Spells an all-capital run like <see cref="SpellRun"/>, or keeps it as written when it stays a word or a single letter.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="run">One or more capitals.</param>
    /// <returns>The spoken words, or <paramref name="run"/> itself.</returns>
    internal static string SpellOrKeep(NormalizationData data, string run) => SpellRun(data, run) ?? run;

    /// <summary>
    ///     Applies the fallback test of I-49 to an unlisted all-capital token: two letters, no vowel or a run of three consonants is
    ///     spelled; a longer word with a vowel stays a word.
    /// </summary>
    /// <param name="caps">The capitals.</param>
    /// <param name="shouted">Whether the token is inside shouted text, where only a token with no vowel is spelled.</param>
    /// <returns><see langword="true"/> when the token is spelled letter by letter.</returns>
    internal static bool IsSpelledByFallback(ReadOnlySpan<char> caps, bool shouted)
    {
        if (caps.Length < 2)
        {
            return false;
        }

        var vowels = 0;
        var run = 0;
        var longest = 0;
        foreach (var c in caps)
        {
            if (c is 'A' or 'E' or 'I' or 'O' or 'U')
            {
                vowels++;
                run = 0;
            }
            else
            {
                longest = Math.Max(longest, ++run);
            }
        }

        if (vowels == 0 || shouted)
        {
            return vowels == 0;
        }

        return caps.Length == 2 || (caps.Length <= 6 && IsRomanLetters(caps)) || (caps.Length <= 5 && longest >= 3);
    }

    /// <summary>
    ///     Reads the plural of an initialism: its letters and a plain <c>s</c> on the last one (<c>CEOs</c> is "C E Os", R31); a stem that
    ///     ends in the letter S or X takes <c>es</c>, said as the plural of the letter name (<c>OSes</c> is "O Esses", R53).
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="word">Two or more capitals and an <c>s</c>, three or more capitals and an <c>S</c>, or two or more capitals ending in S or X and <c>es</c>.</param>
    /// <returns>The spoken words, or <see langword="null"/> when the word is no plural of an initialism.</returns>
    internal static string? PluralLetters(NormalizationData data, string word)
    {
        var last = word[^1];
        if (word.Length >= 4 && word.EndsWith("es", StringComparison.Ordinal) && word[^3] is 'S' or 'X' && IsUpperLetters(word.AsSpan(0, word.Length - 2)))
        {
            return EsPluralLetters(data, word[..^2]);
        }

        var stem = word[..^1];
        if (stem.Length < 2 || !IsUpperLetters(stem) || (last != 's' && !(last == 'S' && stem.Length >= 3)))
        {
            return null;
        }

        if (data.TryGetAcronym(stem, out var info))
        {
            return info.Mode is AcronymMode.Letters or AcronymMode.Form && (last == 's' || !info.Ambiguous) ? info.Spoken + last : null;
        }

        return last == 's' && IsSpelledByFallback(stem, false) ? Verbalizers.Letters(stem) + last : null;
    }

    /// <summary>
    ///     Reads an initialism that ends in the letter S or X with the plural <c>es</c> (<c>OSes</c>): its letters, the last one as the
    ///     plural of its name ("Esses", "Exes"), because "Ses" would be read as a word.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="stem">Two or more capitals that end in S or X.</param>
    /// <returns>The spoken words, or <see langword="null"/> when the stem is no initialism that is spelled.</returns>
    private static string? EsPluralLetters(NormalizationData data, string stem)
    {
        string? letters = null;
        if (data.TryGetAcronym(stem, out var info))
        {
            if (info.Mode == AcronymMode.Letters)
            {
                letters = info.Spoken;
            }
        }
        else if (IsSpelledByFallback(stem, false))
        {
            letters = Verbalizers.Letters(stem);
        }

        // The listed letters must end in the letter itself (O S), not in a word that stands for it
        var letter = stem[^1];
        if (letters is null || letters[^1] != letter || (letters.Length > 1 && letters[^2] != ' '))
        {
            return null;
        }

        return letters[..^1] + (letter == 'S' ? "Esses" : "Exes");
    }

    /// <summary>Reads a count of one to three digits with no leading zero as its cardinal and an ending (<c>3's</c> is "threes"); <see langword="null"/> for any other digits.</summary>
    internal static string? SmallCount(string digits, string ending) =>
        digits.Length <= 3 && (digits[0] != '0' || digits.Length == 1) ? Verbalizers.Cardinal(digits) + ending : null;

    /// <summary>
    ///     Reads a Roman numeral after the context that decided it, or tells that it stays letters.
    /// </summary>
    /// <param name="value">The value of the numeral.</param>
    /// <param name="regnal">Whether the numeral is regnal.</param>
    /// <returns>An ordinal with "the" for a regnal numeral, otherwise a cardinal.</returns>
    internal static string RomanWords(int value, bool regnal) =>
        regnal ? "the " + Verbalizers.Ordinal(value.ToString(CultureInfo.InvariantCulture)) : Verbalizers.Cardinal(value);

    /// <summary>
    ///     Builds the reading of an abbreviation, an initialism or a title over a piece and, when it touches, its period (the
    ///     period is absorbed into the span; the sentence-break policy of the engine gives it back at a sentence end).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="absorb">Whether the touching period belongs to the abbreviation.</param>
    /// <param name="ideaId">The idea.</param>
    /// <param name="ruleId">The rule.</param>
    /// <param name="spoken">The words.</param>
    /// <param name="role">How the abbreviation relates to its neighbors.</param>
    /// <param name="kind">What produced the words.</param>
    /// <param name="continuesName">Whether a name suffix directly continues into another one.</param>
    /// <returns>The reading, covering the period piece too when it is absorbed.</returns>
    internal static Reading Abbreviation(CueContext cue, int index, bool absorb, string ideaId, string ruleId, string spoken, AbbreviationRole role, NormalizationKind kind = NormalizationKind.Abbreviation, bool continuesName = false)
    {
        var piece = cue[index];
        var end = absorb ? cue[index + 1].End : piece.End;
        return new Reading(ideaId, ruleId, absorb ? 2 : 1, [new ReadSpan(piece.Start, end - piece.Start, spoken, kind)], absorb ? role : (AbbreviationRole?)null, absorb ? end : -1, continuesName);
    }

    /// <summary>
    ///     Reads a listed abbreviation or title (T-10.6): the readings of <c>abbreviations.tsv</c> chosen by their guards and, for a
    ///     title or street type that both read, by the words around.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word, capitals, dotted letters or Roman piece.</param>
    /// <param name="shouted">Whether the word is inside shouted text, which keeps the expansion in capitals.</param>
    /// <param name="reading">The reading when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the piece is a listed abbreviation.</returns>
    internal static bool TryAbbreviation(CueContext cue, int index, bool shouted, out Reading reading)
    {
        reading = default;
        var word = cue.Word(index);
        var period = PeriodEnd(cue, index) >= 0;
        var upper = shouted && word.Length > 1 && IsUpperLetters(word);
        var key = upper ? string.Concat(word.AsSpan(0, 1), word.AsSpan(1).ToString().ToLowerInvariant()) : word;
        IReadOnlyList<AbbreviationInfo> rows = period ? cue.Data.GetAbbreviations(key + ".") : Array.Empty<AbbreviationInfo>();
        var absorbed = rows.Count > 0;
        if (!absorbed)
        {
            rows = cue.Data.GetAbbreviations(key);
        }

        var next = WordAfter(cue, index + (period ? 2 : 1));
        var inconclusive = false;
        var row = rows.Count > 0 ? ChooseReading(cue, index, next, rows, out inconclusive) : null;
        if (row is null)
        {
            return false;
        }

        // A listed place name (St. Louis) makes the saint reading, whatever stands before
        if (period && absorbed)
        {
            var named = SaintOrChosen(cue, key, next, rows, row);
            inconclusive &= ReferenceEquals(named, row);
            row = named;
        }

        var idea = row.Note.StartsWith("address", StringComparison.Ordinal) ? "I-52" : "I-46";
        if (row.Role == AbbreviationRole.Word)
        {
            // R45: the word before a number is "number"; after "the" too; anywhere else the word keeps its period
            var previous = cue.Previous(index);
            if (cue.Is(CueGroup.Article, previous))
            {
                reading = Abbreviation(cue, index, absorbed, "I-13", "T-10.6", "number", AbbreviationRole.Prefix);
                return true;
            }

            reading = new Reading("I-13", "T-10.6", absorbed ? 2 : 1, null, absorbed ? AbbreviationRole.Word : (AbbreviationRole?)null, absorbed ? cue[index + 1].End : -1);
            return true;
        }

        var spoken = upper ? row.Spoken.ToUpperInvariant() : row.Spoken;

        // A street type before a compass code (Ave. NW) never ends its sentence
        var role = row.Role == AbbreviationRole.Suffix && next >= 0 && cue.Data.GetPlaces(cue.Word(next)).Any(place => place.Kind == PlaceKind.Compass) ? AbbreviationRole.Prefix : row.Role;
        reading = Abbreviation(cue, index, absorbed, idea, "T-10.6", spoken, role, NormalizationKind.Abbreviation, role is AbbreviationRole.Suffix or AbbreviationRole.Free && cue.IsExact(CueGroup.NameSuffix, next)) with { Ambiguous = inconclusive };
        return true;
    }

    /// <summary>Gets the prefix reading of a form that starts a listed place name (<c>St. Louis</c>), otherwise the reading the words around chose.</summary>
    private static AbbreviationInfo SaintOrChosen(CueContext cue, string key, int next, IReadOnlyList<AbbreviationInfo> rows, AbbreviationInfo chosen) =>
        next >= 0 && cue.Data.GetAbbreviations(key + ". " + cue.Word(next)).Count > 0 && rows.FirstOrDefault(row => row.Role == AbbreviationRole.Prefix) is { } saint ? saint : chosen;

    /// <summary>
    ///     Reads a month or weekday abbreviation with its period (<c>Dec.</c>, <c>Mon.</c>) as the full name (I-13, T-10.6); a word that
    ///     a pronoun or <c>the</c> stands before stays a word.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word.</param>
    /// <param name="reading">The reading when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a calendar abbreviation.</returns>
    internal static bool TryCalendar(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        if (PeriodEnd(cue, index) < 0)
        {
            return TryWeekday(cue, index, out reading);
        }

        if (!cue.Data.TryGetCalendar(cue.Word(index) + ".", out var entry) || cue.PreviousIs(CueGroup.Pronoun, index))
        {
            return false;
        }

        // A weekday before a month (Sun. Mar. 5) is part of the date: its period never ends a sentence
        var next = WordAfter(cue, index + 2);
        var beforeMonth = entry.Kind == CalendarKind.Weekday && next >= 0 && NumericFacts.IsMonthName(cue, cue.Word(next));

        // A lower-case weekday word (she sat. he sun.) is a day only in a date context: before a month or a number (R60)
        if (entry.Kind == CalendarKind.Weekday && char.IsLower(cue.Word(index)[0]) && !beforeMonth && !(next >= 0 && char.IsAsciiDigit(cue.Text[cue[next].Start])))
        {
            return false;
        }

        reading = Abbreviation(cue, index, true, "I-46", "T-10.6", entry.Canonical, beforeMonth ? AbbreviationRole.Prefix : AbbreviationRole.Suffix);
        return true;
    }

    /// <summary>
    ///     Reads a weekday range whose last weekday keeps its period (<c>Mon.-Fri.</c>) as the two days (I-46, T-14.6): the period belongs to the abbreviation, so a number after it
    ///     continues the sentence.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the mixed piece.</param>
    /// <param name="reading">The reading when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for such a range.</returns>
    internal static bool TryWeekdayRange(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        if (cue[index].Shape != PieceShape.Mixed || PeriodEnd(cue, index) < 0 || DialectReadings.WeekdaysThrough(cue.Data, cue.Word(index)) is not { } days)
        {
            return false;
        }

        var next = WordAfter(cue, index + 2);
        var role = next >= 0 && char.IsAsciiDigit(cue.Text[cue[next].Start]) ? AbbreviationRole.Prefix : AbbreviationRole.Suffix;
        reading = Abbreviation(cue, index, true, "I-46", "T-14.6", days, role);
        return true;
    }

    /// <summary>Reads a weekday abbreviation with no period before a month or a number (<c>Fri Dec 11</c>, <c>Mon 5</c>) as the full name, in capitals for a shouted one (I-46).</summary>
    private static bool TryWeekday(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var word = cue.Word(index);
        var shouted = word.Length > 1 && IsUpperLetters(word);
        var key = shouted ? string.Concat(word.AsSpan(0, 1), word.AsSpan(1).ToString().ToLowerInvariant()) : word;
        var next = index + 1 < cue.Count && cue.Text[cue[index + 1].Start] == ',' ? index + 2 : index + 1;
        if (next >= cue.Count || !cue.Data.TryGetCalendar(key, out var entry) || entry.Kind != CalendarKind.Weekday || entry.Canonical == key)
        {
            return false;
        }

        if (!char.IsAsciiDigit(cue.Text[cue[next].Start]) && !NumericFacts.IsMonthName(cue, cue.Word(next)))
        {
            return false;
        }

        reading = Abbreviation(cue, index, false, "I-46", "T-10.6", shouted ? entry.Canonical.ToUpperInvariant() : entry.Canonical, AbbreviationRole.Suffix);
        return true;
    }

    /// <summary>
    ///     Reads a state code after a city, or a compass letter in an address, as its name (I-51, Q22, T-10.6).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the capitals, single letter or dotted letters.</param>
    /// <param name="reading">The reading when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a state or a direction.</returns>
    internal static bool TryPlace(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var word = cue.Word(index);
        var dotted = cue[index].Shape == PieceShape.DottedLetters;

        // A form with its period (Ore., Ala., N.Y.) takes the period; a code (OR, NW) never does
        var forms = PeriodEnd(cue, index) >= 0 && cue[index].Shape != PieceShape.Capitals ? cue.Data.GetPlaces(word + ".") : Array.Empty<PlaceInfo>();
        var absorb = forms.Count > 0;
        if (!absorb)
        {
            forms = cue.Data.GetPlaces(word);
        }

        foreach (var place in forms)
        {
            if (place.Kind is PlaceKind.State or PlaceKind.Territory && IsStateContext(cue, index))
            {
                reading = Abbreviation(cue, index, absorb, "I-51", "T-10.6", place.Spoken, AbbreviationRole.Free);
                return true;
            }

            if (place.Kind == PlaceKind.Compass && CompassCase(cue, index) is { } capitalize)
            {
                var spoken = capitalize ? Verbalizers.CapitalizeFirst(place.Spoken) : place.Spoken;
                var period = !dotted && cue[index].Length == 1 && PeriodEnd(cue, index) >= 0 && capitalize;
                reading = Abbreviation(cue, index, absorb || period, "I-51", "T-10.6", spoken, AbbreviationRole.Prefix);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Reads a single capital with its period before a name or another initial as the letter without the period (I-49, T-10.8).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the one-letter piece.</param>
    /// <param name="reading">The reading when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for an initial.</returns>
    internal static bool TryInitial(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        if (!IsInitial(cue, index))
        {
            return false;
        }

        reading = Abbreviation(cue, index, true, "I-49", "T-10.8", cue.Word(index), AbbreviationRole.Prefix, NormalizationKind.Initialism);
        return true;
    }

    /// <summary>
    ///     Reads a lone capital <c>A</c> as the letter name when the words around it say it is a label and not the article (<c>Lid A</c>,
    ///     <c>Plan A</c>, <c>Vitamin A</c>, <c>an A</c> on a test, <c>the answer is A</c>): the text stays as written and a one-letter spelled span makes a
    ///     backend say the letter (a plain <c>A</c> is the article to it). The article is a lower-case word in running text, so the capital is
    ///     a letter in these places only: directly after an article or a determiner (<c>an A</c>, <c>the A team</c>, <c>my A</c>: an article never
    ///     follows one), or after an ordinary word of two or more letters that is not shouted, when no capitalized word follows. A capitalized
    ///     grammar word in the middle of a sentence (a preposition, conjunction, auxiliary, wh-word or one of the common verbs that head a title-case
    ///     phrase) before it keeps the article, because it is the middle of a title (<c>Have A Nice Day</c>, <c>Alice Has A Cat</c>); the same word in
    ///     lower case or as the first word of a sentence does not (<c>choose A</c>, <c>Choose A, B or C</c>). The capitalized word after the <c>A</c> is what
    ///     tells a label from a title (<c>Make A Wish</c>, <c>Return Of A King</c>). A sentence start, a shouted sentence, a word of one letter before it
    ///     (<c>I A</c>) and any other piece (<c>A-list</c>, <c>A's</c>) are left alone.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="reading">The reading when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the letter is a label and is spelled.</returns>
    internal static bool TryLetterLabel(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var piece = cue[index];
        if (piece.Length != 1 || cue.Text[piece.Start] != 'A' || index == 0 || cue.StartsSentence(index))
        {
            return false;
        }

        // The word before it is an ordinary word of two or more letters, one space away
        var beforeIndex = index - 1;
        var before = cue[beforeIndex];
        if (before.Shape == PieceShape.Punct || before.End + 1 != piece.Start || cue.Text[before.End] != ' ')
        {
            return false;
        }

        var beforeWord = cue.Word(beforeIndex);
        if (beforeWord.Length < 2 || !IsAllLetters(beforeWord) || IsShoutedSentence(cue, index))
        {
            return false;
        }

        if (!LetterLabelDeterminers.Contains(beforeWord))
        {
            // An ordinary word before it, not shouting; a capitalized grammar word in the middle of a sentence is the middle of a title
            // (Have A Nice Day), a lower-case one or the first word of a sentence is not (the answer is A, Choose A, B or C), and no
            // capitalized word after it
            if (IsAllCapitals(beforeWord) || (char.IsUpper(beforeWord[0]) && !cue.StartsSentence(beforeIndex) && LetterLabelGrammarWords.Contains(beforeWord)))
            {
                return false;
            }

            var next = index + 1;
            if (next < cue.Count && !cue.StartsSentence(next) && char.IsUpper(cue.Text[cue[next].Start]))
            {
                return false;
            }
        }

        reading = Reading.Say("I-65", "T-10.8", NormalizationKind.Initialism, piece.Start, 1, "A");
        return true;
    }

    /// <summary>
    ///     Tells whether the sentence of a piece is written entirely in capitals: at least three alphabetic pieces of two or more letters, all upper-case.
    ///     Only the pieces within <see cref="ShoutScanPieces"/> of the piece are looked at, so the cost does not depend on the length of the sentence.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> for a shouted sentence.</returns>
    private static bool IsShoutedSentence(CueContext cue, int index)
    {
        var first = index;
        for (var steps = 0; first > 0 && !cue.StartsSentence(first) && steps < ShoutScanPieces; steps++)
        {
            first--;
        }

        var words = 0;
        for (var i = first; i < cue.Count && (i == first || !cue.StartsSentence(i)) && i - first < 2 * ShoutScanPieces; i++)
        {
            var word = cue.SpanOf(i);
            if (word.Length >= 2 && IsAllLetters(word))
            {
                words++;
                if (!IsAllCapitals(word))
                {
                    return false;
                }
            }
        }

        return words >= 3;
    }

    /// <summary>
    ///     Tells whether the sentence of a piece has a lower-case word: a word piece of lower-case letters only. Only the pieces within <see cref="ShoutScanPieces"/> of the piece are looked at.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <returns><see langword="true"/> when the sentence is not written entirely in capitals.</returns>
    internal static bool HasLowerCaseWord(CueContext cue, int index)
    {
        var first = index;
        for (var steps = 0; first > 0 && !cue.StartsSentence(first) && steps < ShoutScanPieces; steps++)
        {
            first--;
        }

        for (var i = first; i < cue.Count && (i == first || !cue.StartsSentence(i)) && i - first < 2 * ShoutScanPieces; i++)
        {
            var word = cue.SpanOf(i);
            if (cue[i].Shape == PieceShape.Word && IsAllLetters(word) && word.IndexOfAnyInRange('A', 'Z') < 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tells whether every character is a letter.</summary>
    private static bool IsAllLetters(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (!char.IsLetter(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether every character is an upper-case letter.</summary>
    private static bool IsAllCapitals(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (!char.IsUpper(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Reads a Latin or reference abbreviation from list L-20 (<c>e.g.</c>, <c>etc.</c>, <c>c/o</c>, <c>et al.</c>) as its expansion (I-47, T-10.4).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word, dotted letters or compound piece.</param>
    /// <param name="reading">The reading when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a listed form.</returns>
    internal static bool TryLatin(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var word = cue.Word(index);
        var period = PeriodEnd(cue, index) >= 0;
        var next = WordAfter(cue, index + (period ? 2 : 1));

        // A form of two words (et al., et seq.): one span for each word, so no span holds a space
        if (next >= 0 && PeriodEnd(cue, next) >= 0 && cue.Data.TryGetLatinAbbreviation(word + " " + cue.Word(next) + ".", out var pair))
        {
            var cut = pair.IndexOf(' ', StringComparison.Ordinal);
            var end = cue[next + 1].End;
            reading = new Reading("I-47", "T-10.4", next + 2 - index, [new ReadSpan(cue[index].Start, cue[index].Length, pair[..cut], NormalizationKind.Abbreviation), new ReadSpan(cue[next].Start, end - cue[next].Start, pair[(cut + 1)..], NormalizationKind.Abbreviation)], AbbreviationRole.Free, end);
            return true;
        }

        var absorb = false;
        string? spoken = null;
        if (period && cue.Data.TryGetLatinAbbreviation(word + ".", out var withPeriod))
        {
            absorb = true;
            spoken = withPeriod;
        }
        else if (cue.Data.TryGetLatinAbbreviation(word, out var plain))
        {
            spoken = plain;
        }

        if (spoken is null)
        {
            return false;
        }

        // A lone c before a number is circa; otherwise a lone letter is no abbreviation
        if (word.Length == 1 && (next < 0 || !char.IsAsciiDigit(cue.Text[cue[next].Start])))
        {
            return false;
        }

        reading = Abbreviation(cue, index, absorb, "I-47", "T-10.4", spoken, AbbreviationRole.Free);
        return true;
    }

    /// <summary>
    ///     Tells whether a word is two capital letters that are not an ambiguous acronym (a time-zone-like pair such as <c>ET</c> after a meridiem).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="word">The word.</param>
    /// <returns><see langword="true"/> for a plain pair of capitals.</returns>
    private static bool IsUnambiguousLetterPair(CueContext cue, string word) =>
        word.Length == 2 && IsUpperLetters(word) && !(cue.Data.TryGetAcronym(word, out var acronym) && acronym.Ambiguous);

    /// <summary>
    ///     Gets the role of the period of a meridiem (<c>p.m.</c>): a time-zone code (<c>EST</c>, <c>ET</c>) or a month or weekday after it continues the time, so the period never ends a sentence.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="periodIndex">The index of the period piece.</param>
    /// <param name="otherwise">The role when the time does not go on.</param>
    /// <returns><see cref="AbbreviationRole.Prefix"/> when the time goes on, otherwise <paramref name="otherwise"/>.</returns>
    internal static AbbreviationRole MeridiemRole(CueContext cue, int periodIndex, AbbreviationRole otherwise)
    {
        var next = WordAfter(cue, periodIndex + 1);
        var word = next >= 0 ? cue.Word(next) : string.Empty;
        var zone = cue.Data.TryGetZone(word, ZoneKind.Zone, out _);
        var continues = next >= 0 && (cue.Data.TryGetCalendar(word, out _) || zone || IsUnambiguousLetterPair(cue, word));
        return continues ? AbbreviationRole.Prefix : otherwise;
    }

    /// <summary>
    ///     Reads a lone <c>M</c> before a decimal with one fraction digit (<c>M 7.4 - 295 km ESE of Attu</c>) as the magnitude of an earthquake (I-15, T-10.6); the word is capitalized at the start of a sentence.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the one-letter piece.</param>
    /// <param name="reading">The reading when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a magnitude letter.</returns>
    internal static bool TryMagnitude(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var next = cue.Next(index);
        if (cue.Word(index) != "M" || next < 0 || !WordFacts.IsOneDecimal(cue, next) || !cue.Data.TryGetSymbol("M", SymbolContext.BeforeNumber, out var magnitude))
        {
            return false;
        }

        reading = Reading.Say("I-15", "T-10.6", NormalizationKind.Symbol, cue[index].Start, 1, cue.StartsSentence(index) ? Verbalizers.CapitalizeFirst(magnitude) : magnitude);
        return true;
    }

    /// <summary>
    ///     Reads letters joined by periods (<c>U.S.</c>, <c>a.m.</c>, <c>N.Y.</c>, <c>R.N.</c>) as their letters or their listed reading (I-49, T-10.8).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the dotted-letters piece.</param>
    /// <param name="reading">The reading when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the dotted letters have a reading.</returns>
    internal static bool TryDottedLetters(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var word = cue.Word(index);
        var absorb = PeriodEnd(cue, index) >= 0;
        if (cue.Data.TryGetZone(word, ZoneKind.Meridiem, out var zone))
        {
            reading = Abbreviation(cue, index, absorb, "I-49", "T-10.8", zone.Spoken, absorb ? MeridiemRole(cue, index + 1, AbbreviationRole.Free) : AbbreviationRole.Free, NormalizationKind.Initialism);
            return true;
        }

        // Lower-case letters joined by periods with no period after them (x.y) are a dotted name
        if (!absorb && word.All(c => c == '.' || char.IsAsciiLetterLower(c)))
        {
            reading = Reading.Say("I-17", "T-14.3", NormalizationKind.Symbol, cue[index].Start, cue[index].Length, string.Join(" dot ", word.Split('.')));
            return true;
        }

        var letters = word.Replace(".", string.Empty, StringComparison.Ordinal);
        if (!IsUpperLetters(letters) || letters.Length < 2)
        {
            return false;
        }

        reading = Abbreviation(cue, index, absorb, "I-49", "T-10.8", Verbalizers.Letters(letters), AbbreviationRole.Free, NormalizationKind.Initialism);
        return true;
    }

    /// <summary>
    ///     Reads letters joined by <c>/</c> or <c>&amp;</c> (I-50): a listed compound drops the slash, two names or initialisms say
    ///     "slash", two words "or", two lower-case letters "over", an ampersand "and". A pair of switch-state words in capitals (<c>ON/OFF</c>)
    ///     is read as the words, with "slash" (R53).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the compound piece.</param>
    /// <param name="reading">The reading when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the compound has a reading.</returns>
    internal static bool TryCompound(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var piece = cue[index];
        var word = cue.Word(index);
        // The possessive of a replaced name is spoken with a straight apostrophe (AT&T’s is "A T and T's")
        var possessive = word.Length > 3 && word[^2] is '\'' or '\u2019' && word[^1] is 's' or 'S' ? "'" + word[^1] : string.Empty;
        var core = word[..^possessive.Length];
        if (cue.Data.TryGetLetterCompound(core, out var listed) && listed.Kind == LetterCompoundKind.Compound)
        {
            reading = Reading.Say("I-50", "T-10.7", NormalizationKind.Symbol, piece.Start, piece.Length, listed.Spoken + possessive);
            return true;
        }

        var separator = core.Contains('/', StringComparison.Ordinal) ? '/' : '&';
        if (DialectReadings.ProtocolVersion(cue.Data, core) is { } protocol)
        {
            reading = Reading.Say("I-50", "T-10.7", NormalizationKind.Symbol, piece.Start, piece.Length, protocol + possessive);
            return true;
        }

        var parts = core.Split(separator);
        if (parts.Length < 2 || Array.Exists(parts, part => part.Length == 0 || !part.All(char.IsAsciiLetter)))
        {
            return false;
        }

        // A pair with an initialism in it (NASA/ESA, Caltech/IPAC, missing/KIA) says "slash"
        var allCaps = Array.TrueForAll(parts, part => IsUpperLetters(part)) || Array.Exists(parts, part => part.Length >= 2 && IsUpperLetters(part));
        var allLetters = Array.TrueForAll(parts, part => part.Length == 1 && char.IsAsciiLetterLower(part[0]));
        if (!allCaps && Array.Exists(parts, part => part.Skip(1).Any(char.IsAsciiLetterUpper)))
        {
            return false;
        }

        var connector = Connector(separator, allCaps, allLetters);
        // T-14.5 (R53) A slash pair of switch-state words in capitals (ON/OFF, OPEN/CLOSED, YES/NO) is read as the words: the fallback of I-49 would spell ON and NO
        var states = separator == '/' && Array.TrueForAll(parts, cue.Data.IsStateWord);
        var spoken = string.Join(connector, parts.Select(part => !states && IsUpperLetters(part) ? SpellOrKeep(cue.Data, part) : part));
        reading = Reading.Say("I-50", "T-14.5", NormalizationKind.Symbol, piece.Start, piece.Length, spoken + possessive);
        return true;
    }

    /// <summary>
    ///     Reads a token of letters and digits as its parts (I-23): capitals spelled or as a listed word, digit runs by the identifier
    ///     reading, lower-case and capitalized words as written.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="token">Letters and digits, starting with a letter; a token with any other character (a unit mark, a symbol) is left as written.</param>
    /// <param name="shouted">Whether the token is inside shouted text.</param>
    /// <param name="capitalizeLone">Whether a lone lower-case letter is spoken as a capital (the <c>x</c> of <c>win-x64</c>).</param>
    /// <returns>The spoken words, or <see langword="null"/> when nothing changes.</returns>
    internal static string? LetterDigitWords(NormalizationData data, string token, bool shouted = false, bool capitalizeLone = false)
    {
        // A symbol inside the token (72°FCOVID) has no reading here and would stay in the spoken words: the token is not a letter-digit name
        if (!IsPlainWordToken(token))
        {
            return null;
        }

        var parts = new List<string>();
        var changed = false;
        var afterDigits = false;
        var i = 0;
        while (i < token.Length)
        {
            var digits = char.IsAsciiDigit(token[i]);
            var start = i;
            while (i < token.Length && char.IsAsciiDigit(token[i]) == digits)
            {
                i++;
            }

            var run = token[start..i];
            if (digits)
            {
                var year = parts.Count > 0 && run.Length == 4 && data.IsCue(CueGroup.Year, parts[^1].Replace(" ", string.Empty, StringComparison.Ordinal), CuePosition.Before);
                string words;
                if (year)
                {
                    words = Verbalizers.Year(run);
                }
                else if (run.Length <= 2)
                {
                    words = TechnicalReadings.DashedComponent(run);
                }
                else
                {
                    words = TechnicalReadings.DesignationDigits(run).Words;
                }

                parts.Add(words);
                changed = true;
            }
            else if (afterDigits && run == "s" && char.IsAsciiLetterUpper(token[0]))
            {
                parts[^1] += "s";
            }
            else if (afterDigits && run is "'s" or "\u2019s")
            {
                // The possessive of a letter-digit name (B12's) stays joined to its last word
                parts[^1] += run;
            }
            else
            {
                var spelled = IsUpperLetters(run) ? SpellRun(data, run, shouted) : NamedLetter(data, run);
                if (capitalizeLone && run.Length == 1 && char.IsAsciiLetter(run[0]))
                {
                    spelled = run.ToUpperInvariant();
                }
                else if (IsConsonantRun(run))
                {
                    // A mixed-case or lower-case group with no vowel beside digits (Mp3, WWw2, fp16, w32tm) is an initialism: its letters are spelled
                    spelled = Verbalizers.Letters(run.ToUpperInvariant());
                }

                parts.Add(spelled ?? run);
                changed |= spelled is not null;
            }

            afterDigits = digits;
        }

        return changed ? string.Join(' ', parts) : null;
    }

    /// <summary>Tells whether a token is written with what a letter-digit name is made of: letters, digits, an apostrophe, an underscore or a period; a unit mark (<c>°</c>, <c>²</c>) or another symbol makes it no plain word token.</summary>
    private static bool IsPlainWordToken(string token) =>
        token.All(c => char.IsLetterOrDigit(c) || c is '\'' or '\u2019' or '_' or '.');

    /// <summary>Gets the name the symbol table gives a lone letter outside ASCII (<c>β</c> is "beta"); <see langword="null"/> for any other run of letters.</summary>
    private static string? NamedLetter(NormalizationData data, string run) =>
        run.Length == 1 && !char.IsAscii(run[0]) && data.TryGetSymbol(run, SymbolContext.Any, out var name) ? name : null;

    /// <summary>Tells whether a run is two or three ASCII letters that are not all capitals and hold no lower-case vowel (<c>Mp</c>, <c>WWw</c>, <c>fp</c>, <c>tm</c>).</summary>
    private static bool IsConsonantRun(string run) =>
        run.Length is 2 or 3 && !IsUpperLetters(run) && run.All(char.IsAsciiLetter) && run.AsSpan().IndexOfAny("aeiouy") < 0;

    /// <summary>Gets the word that joins the parts of an unlisted compound.</summary>
    private static string Connector(char separator, bool allCaps, bool allLetters)
    {
        if (separator == '&')
        {
            return " and ";
        }

        if (allCaps)
        {
            return " slash ";
        }

        return allLetters ? " over " : " or ";
    }

    /// <summary>Gets the value of one Roman digit letter in any case.</summary>
    private static int RomanDigit(char letter) => char.ToUpperInvariant(letter) switch
    {
        'I' => 1,
        'V' => 5,
        'X' => 10,
        'L' => 50,
        'C' => 100,
        'D' => 500,
        _ => 1000,
    };

    /// <summary>Tells whether a piece is an ordinary all-capital word of a shouted run: three or more capitals with a vowel that no list spells; a forecast heading (<c>.SATURDAY</c>, a leading period before capitals that are no code word) is one.</summary>
    private static bool IsShoutedWord(CueContext cue, int index)
    {
        if (index < 0 || cue[index].Length < 3)
        {
            return false;
        }

        var word = cue.Word(index);
        if (cue[index].Shape == PieceShape.Mixed && word[0] == '.')
        {
            var heading = word.TrimStart('.');
            return heading.Length >= 3 && IsUpperLetters(heading) && !cue.Data.TryGetCodeWord(heading, out _);
        }

        if (cue[index].Shape is not (PieceShape.Capitals or PieceShape.Roman))
        {
            return false;
        }

        if (cue.Data.TryGetAcronym(word, out var info))
        {
            return info.Mode == AcronymMode.Word || info.Ambiguous;
        }

        return word.AsSpan().IndexOfAny("AEIOU") >= 0;
    }

    /// <summary>
    ///     Chooses among the readings of an abbreviation form: those whose guards pass, a guarded one before an unguarded one, and
    ///     between a prefix and a suffix reading the words around decide; <see langword="null"/> when no reading passes.
    /// </summary>
    private static AbbreviationInfo? ChooseReading(CueContext cue, int index, int next, IReadOnlyList<AbbreviationInfo> rows, out bool inconclusive)
    {
        inconclusive = false;
        var passing = rows.Where(row => GuardsPass(cue, index, next, row.Guards)).ToList();
        var pair = passing.Exists(row => row.Role == AbbreviationRole.Prefix) && passing.Exists(row => row.Role == AbbreviationRole.Suffix);
        if (!pair && passing.Count > 1 && passing.Exists(row => row.Guards != AbbreviationGuards.None))
        {
            passing.RemoveAll(row => row.Guards == AbbreviationGuards.None);
        }

        var prefix = passing.Find(row => row.Role == AbbreviationRole.Prefix);
        var suffix = passing.Find(row => row.Role == AbbreviationRole.Suffix);
        var fallback = passing.Find(row => row.IsDefault) ?? passing.FirstOrDefault();
        if (passing.Count < 2 || prefix is null || suffix is null)
        {
            return fallback;
        }

        // A prefix and a suffix reading (Dr. Smith, Main Dr.; St. Louis, Main St.): the words around decide
        var previous = cue.Previous(index);
        var second = previous < 0 ? -1 : cue.Previous(previous);
        var numberBefore = previous >= 0 && char.IsAsciiDigit(cue.Text[cue[previous].Start]);
        var nameBefore = IsNameWord(cue, previous);
        var nameAfter = (IsNameWord(cue, next) || (next >= 0 && cue[next].Length == 1 && char.IsUpper(cue.Text[cue[next].Start]) && PeriodEnd(cue, next) >= 0)) && !cue.IsExact(CueGroup.NameSuffix, next);
        var suffixCue = numberBefore || (nameBefore && (!cue.StartsSentence(previous) || !nameAfter));
        var strongSuffix = numberBefore || (nameBefore && second >= 0 && char.IsAsciiDigit(cue.Text[cue[second].Start]));
        var strongPrefix = previous < 0 || char.IsLower(cue.Text[cue[previous].Start]) || cue.IsCue(CueGroup.Determiner, previous, CuePosition.Before);
        if (strongSuffix || (suffixCue && !nameAfter))
        {
            return suffix;
        }

        // Counted ambiguous: a prefix and a suffix reading are both possible and the words around disagree (a name before and after: Jones St. Smith) or none decides, so the form's default stands
        inconclusive = suffixCue || (!nameAfter && !strongPrefix);
        return nameAfter || strongPrefix ? prefix : fallback;
    }

    /// <summary>Tests the context conditions of an abbreviation reading; <paramref name="next"/> is the word after it, or -1.</summary>
    private static bool GuardsPass(CueContext cue, int index, int next, AbbreviationGuards guards)
    {
        var nextDigit = next >= 0 && (char.IsAsciiDigit(cue.Text[cue[next].Start]) || (cue[next].Shape == PieceShape.Roman && PeriodEnd(cue, next) < 0) || WordFacts.IsLowerNumeral(cue, next));
        var nextNumber = next >= 0 && (char.IsAsciiDigit(cue.Text[cue[next].Start]) || (cue[next].Shape == PieceShape.Roman && cue[next].Length >= 2 && PeriodEnd(cue, next) < 0));
        var previous = cue.Previous(index);
        var previousDigit = previous >= 0 && char.IsAsciiDigit(cue.Text[cue[previous].Start]);
        var nextCap = next >= 0 && char.IsUpper(cue.Text[cue[next].Start]);
        var nextDate = guards.HasFlag(AbbreviationGuards.NextDate) && (nextDigit || (next >= 0 && NumericFacts.IsMonthName(cue, cue.Word(next))));
        return Holds(guards, AbbreviationGuards.NextCap, nextCap)
            && Holds(guards, AbbreviationGuards.NextDigit, nextDigit)
            && Holds(guards, AbbreviationGuards.NextNumber, nextNumber)
            && Holds(guards, AbbreviationGuards.NextDate, nextDate)
            && Holds(guards, AbbreviationGuards.PrevWord, previous >= 0)
            && Holds(guards, AbbreviationGuards.PrevNotNumber, !previousDigit)
            && Holds(guards, AbbreviationGuards.PrevNumber, previousDigit);
    }

    /// <summary>Tells whether a condition that a reading's guards ask for holds: a guard that is not asked for always does.</summary>
    private static bool Holds(AbbreviationGuards guards, AbbreviationGuards flag, bool fact) => !guards.HasFlag(flag) || fact;

    /// <summary>
    ///     Tells whether a two-letter code stands where a state does: after a capitalized place name and a comma, before a ZIP code
    ///     or a place noun.
    /// </summary>
    private static bool IsStateContext(CueContext cue, int index)
    {
        var before = index - 1;
        var comma = before >= 0 && cue[before].Shape == PieceShape.Punct && cue.Text[cue[before].Start] == ',';
        before -= comma ? 1 : 0;
        var named = before >= 0 && ((cue[before].Shape == PieceShape.Word && char.IsUpper(cue.Text[cue[before].Start]) && !cue.IsExact(CueGroup.Starter, before)) || WordFacts.IsShoutedCity(cue, before));
        var zip = index + 1 < cue.Count && cue[index + 1].Shape == PieceShape.Digits && cue[index + 1].Length == 5;

        // A code that ends the clause after a city (Austin TX, Denver CO and Salem OR) is a state too
        var trailing = index + 1 >= cue.Count || (cue[index + 1].Shape == PieceShape.Punct && cue.Text[cue[index + 1].Start] is ',' or '.' or ';') || cue.IsExact(CueGroup.And, index + 1);

        // A capitalized place name and a comma make the code a state whatever follows (Portland, OR; Portland, OR. Portland, OR in 2019);
        // an interjection before the comma (Sure, OK) is a Starter cue word and no place name
        return (named && (comma || zip || trailing)) || cue.NextIs(CueGroup.PlaceNoun, index);
    }

    /// <summary>
    ///     Decides a compass code by its words: after a wind word (<c>Winds NW</c>) or before a preposition (<c>the SW to the NE</c>, <c>NE of Omaha</c>) a lower-case
    ///     direction; before a name (<c>NW Portland</c>) a capitalized one.
    /// </summary>
    private static bool? CompassByWords(CueContext cue, int index, int next)
    {
        var previous = cue.Previous(index);
        var wind = previous >= 0 && cue.IsCue(CueGroup.Wind, previous, CuePosition.Either);
        var preposition = cue[index].Length >= 2 && cue.IsExact(CueGroup.Preposition, next);
        if (wind || preposition)
        {
            return false;
        }

        return cue[index].Length >= 2 && IsNameWord(cue, next) && !FollowsTitleOrInitial(cue, index) ? true : null;
    }

    /// <summary>
    ///     Tells whether a compass form stands directly before a number of a forecast (<c>SE 4 ft</c>, <c>NNE 10 to 15 kt</c>): a compound of two or three letters, or a single letter whose number has a unit after it.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the compass piece.</param>
    /// <returns><see langword="true"/> for a direction before a number.</returns>
    private static bool IsDirectionBeforeNumber(CueContext cue, int index)
    {
        var number = index + 1;
        if (number >= cue.Count || cue[number].Shape is not (PieceShape.Digits or PieceShape.Number) || PeriodEnd(cue, index) >= 0)
        {
            return false;
        }

        // The number, an optional range (10 to 15, 10-15) and then a unit of measure that is no preposition (a forecast says "SE 4 ft", a flight code "SW 1000 boards")
        var at = number + 1;
        if (at + 1 < cue.Count && IsRangeConnector(cue.Word(at)) && cue[at + 1].Shape is PieceShape.Digits or PieceShape.Number)
        {
            at += 2;
        }

        return at < cue.Count && cue[at].Shape == PieceShape.Word && !cue.Is(CueGroup.InchSymbol, at) && cue.Data.GetUnits(cue.Word(at)).Any();
    }

    /// <summary>Tells whether a word joins the two numbers of a range in any case (<c>to</c>, <c>TO</c>, <c>or</c>, <c>and</c>, a hyphen).</summary>
    private static bool IsRangeConnector(string word) =>
        word == "-" || word.Equals("to", StringComparison.OrdinalIgnoreCase) || word.Equals("or", StringComparison.OrdinalIgnoreCase) || word.Equals("and", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Decides whether a compass letter is a direction: capitalized after a street type or before a street name, lower case after
    ///     a highway number or before a wind noun; <see langword="null"/> for no direction.
    /// </summary>
    private static bool? CompassCase(CueContext cue, int index)
    {
        var before = index - 1;
        before -= before >= 1 && cue[before].Shape == PieceShape.Punct && cue.Text[cue[before].Start] == '.' ? 1 : 0;
        var next = WordAfter(cue, index + (PeriodEnd(cue, index) >= 0 ? 2 : 1));
        if (before >= 0 && cue[before].Shape == PieceShape.Word && cue.Data.GetPlaces(cue.Word(before)).Any(place => place.Kind == PlaceKind.Street))
        {
            return true;
        }

        var numeric = before >= 0 && cue[before].Shape != PieceShape.Punct && char.IsAsciiDigit(cue.Text[cue[before].End - 1]);
        if (numeric && IsNameWord(cue, next) && cue[index].Length == 1 && PeriodEnd(cue, index) >= 0)
        {
            return true;
        }

        // A compass form directly before a number is a direction (SE 4 ft, NNE 10 to 15 kt); a single letter needs a unit after the number (W 12 ft) (R72)
        if (IsDirectionBeforeNumber(cue, index))
        {
            return false;
        }

        if (CompassByWords(cue, index, next) is { } byWords)
        {
            return byWords;
        }

        var highway = numeric && (cue[before].Shape == PieceShape.Hyphenated || cue.PreviousIs(CueGroup.Identifier, before));

        // A distance (12 mi N of, 3 km S of) or "the" before the letter (from the S, the S side) makes it a direction
        return highway || WordFacts.IsDistanceBefore(cue, before) || cue.PreviousIs(CueGroup.Article, index) || cue.NextIs(CueGroup.Wind, index) ? false : null;
    }
}
