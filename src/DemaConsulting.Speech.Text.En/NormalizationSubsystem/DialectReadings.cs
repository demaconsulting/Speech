using System.Globalization;
using System.Text;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The readings of code-like and technical words that the decision table calls (ideas I-03, I-16 to I-18, I-23, I-24, I-57 and
///     R27): hyphenated tokens, camel and Pascal case words, chemical formulas, web addresses, paths, flags, tags and hex strings.
///     Each reading takes the text of a piece and returns the spoken words; whether a piece is one of these is decided by the
///     rules, never here. Stateless and thread-safe.
/// </summary>
internal static class DialectReadings
{
    /// <summary>The stand-in <see cref="CodeWords"/> puts where a separator must stay outside every span; it never appears in the words of a span.</summary>
    private const string BarrierMark = "\u0001";

    /// <summary>
    ///     Reads a token of letters, digits and hyphens part by part (I-57, T-11): a hyphen next to a part that changes is silent,
    ///     between two digit groups it says "dash", and a hyphen between two unchanged parts (a compound word) stays.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the hyphenated piece, or of a digit-first mixed piece with hyphens.</param>
    /// <returns>The reading, one span for each run of changed parts; a reading that changes nothing for a compound word.</returns>
    internal static Reading Hyphenated(CueContext cue, int index)
    {
        var piece = cue[index];
        var text = cue.Word(index);
        if (cue.Data.TryGetIdiom(text, out var idiom))
        {
            return Reading.Say("I-57", "T-11.5", NormalizationKind.Number, piece.Start, piece.Length, idiom.Spoken);
        }

        if (cue.Data.TryGetNameToken(text, out var token) && token.Kind == NameTokenKind.LetterDigit)
        {
            return Reading.Say("I-23", "T-11.5", NormalizationKind.Initialism, piece.Start, piece.Length, token.Spoken);
        }

        if (text.Any(char.IsSymbol))
        {
            return Reading.Leave("I-57", "T-11.6");
        }

        var parts = text.Split('-');
        var n = parts.Length;
        if (n == 2 && parts.All(part => part.Length == 1 && char.IsAsciiLetter(part[0])) && char.IsAsciiLetterUpper(parts[0][0]) == char.IsAsciiLetterUpper(parts[1][0]))
        {
            // A range of letters (A-Z) says "to"
            return Reading.Say("I-34", "T-11.5", NormalizationKind.Symbol, piece.Start, piece.Length, parts[0] + " to " + parts[1]);
        }
        if (WeekdayRange(cue.Data, parts) is { } days)
        {
            return Reading.Say("I-46", "T-11.5", NormalizationKind.Abbreviation, piece.Start, piece.Length, days);
        }

        var spoken = new string?[n];
        var number = new bool[n];

        // A lone lower-case letter that starts the token (x86-64, i7-12700K) is spoken as written, unless an identifier head stands before it (Item o5-2)
        var headed = cue.PreviousIs(CueGroup.Identifier, index);
        for (var i = 0; i < n; i++)
        {
            spoken[i] = ReadPart(cue, parts, i, headed, out number[i]);
        }

        // A dangling hyphen (pre-), a hyphen between two capital groups (T-SQL, E-THEMIS) and a kebab id are silent
        if (parts[n - 1].Length == 0)
        {
            spoken[n - 1] = string.Empty;
        }

        var kebab = n >= 4 && Array.TrueForAll(parts, part => part.Length > 1 && part.All(char.IsAsciiLetterLower)) && !Array.Exists(parts, part => cue.Data.IsCue(CueGroup.FunctionWord, part, CuePosition.Either));
        var numberWords = n == 2 && cue.Data.IsCue(CueGroup.NumberWord, parts[0], CuePosition.Before) && cue.Data.IsCue(CueGroup.NumberWord, parts[1], CuePosition.After);

        // A number that leads a chain of lower-case words or lone capitals (12-year-old, 5-and-a-half, 3-D-printed) is spoken with every hyphen silent
        var numberLed = n >= 3 && number[0] && parts.Skip(1).All(part => part.Length > 0 && (part.All(char.IsAsciiLetterLower) || (part.Length == 1 && char.IsAsciiLetterUpper(part[0]))));
        for (var i = 0; i < n; i++)
        {
            if (kebab || numberWords || numberLed || IsSilentCapitalHyphen(parts, spoken, i))
            {
                spoken[i] ??= parts[i];
                spoken[Math.Min(i + 1, n - 1)] ??= parts[Math.Min(i + 1, n - 1)];
            }
        }

        // The letter A is the article to a voice: beside a part that changes it joins the run, and its span spells it (A-1 is "A one" with the letter A)
        for (var i = 0; i < n; i++)
        {
            if (spoken[i] is null && parts[i] == "A" && IsBesideChangedPart(spoken, i))
            {
                spoken[i] = "A";
            }
        }

        // A lone capital letter beside a word (Division-P, S-wave, Class-A) or after an acronym (GRU-P's) is a letter, not a part of the word; an established compound (T-shirt) keeps its hyphen
        if (!cue.Data.IsHyphenCompound(text))
        {
            SpellLoneLetters(cue, index, parts, spoken);
        }

        if (Array.TrueForAll(spoken, word => word is null))
        {
            return Reading.Leave("I-57", "T-11.6");
        }

        return HyphenSpans(piece, parts, spoken, number);
    }

    /// <summary>Tells whether a part is one capital letter, with an optional possessive (<c>P</c>, <c>P's</c>).</summary>
    private static bool IsLoneCapital(string part) =>
        (part.Length == 1 && char.IsAsciiLetterUpper(part[0])) || (part.Length == 3 && char.IsAsciiLetterUpper(part[0]) && part[1] is '\'' or '\u2019' && part[2] == 's');

    /// <summary>
    ///     Gives a lone capital letter next to an unchanged word, or next to an unlisted capital run of two to four letters outside shouted text, its own spoken form
    ///     (the letter); the capital run is then spelled too. The hyphen between them is silent (R52).
    /// </summary>
    private static void SpellLoneLetters(CueContext cue, int index, string[] parts, string?[] spoken)
    {
        var shouted = false;
        var shoutedKnown = false;
        for (var i = 0; i < parts.Length; i++)
        {
            if (!IsUnset(spoken, parts, i) || !IsLoneCapital(parts[i]))
            {
                continue;
            }

            for (var k = i - 1; k <= i + 1; k += 2)
            {
                if (k < 0 || k >= parts.Length || parts[k].Length < 2 || !parts[k].All(char.IsAsciiLetter))
                {
                    continue;
                }

                // A capital run that is spelled already (FBI-P's) takes the letter with it
                if (!IsUnset(spoken, parts, k))
                {
                    if (WordReadings.IsUpperLetters(parts[k]))
                    {
                        spoken[i] = parts[i];
                        break;
                    }

                    continue;
                }
                if (!WordReadings.IsUpperLetters(parts[k]))
                {
                    // Only a plain word (class, Class) counts; a camel-case name (LibriTTS-R) is left to its own rules
                    if (parts[k].Skip(1).All(char.IsAsciiLetterLower))
                    {
                        spoken[i] = parts[i];
                        break;
                    }

                    continue;
                }

                if (parts[k].Length > 4 || cue.Data.TryGetAcronym(parts[k], out _))
                {
                    continue;
                }

                if (!shoutedKnown)
                {
                    shouted = WordReadings.IsShouted(cue, index);
                    shoutedKnown = true;
                }

                if (!shouted)
                {
                    spoken[k] = Verbalizers.Letters(parts[k]);
                    spoken[i] = parts[i];
                    break;
                }
            }
        }
    }

    /// <summary>
    ///     Tells whether part <paramref name="i"/> has no spoken form of its own yet; a capital group that only the silent hyphen of two capital groups (GRU-P) kept as written is
    ///     still open to being spelled.
    /// </summary>
    private static bool IsUnset(string?[] spoken, string[] parts, int i) =>
        spoken[i] is null || (spoken[i] == parts[i] && WordReadings.IsUpperLetters(parts[i]));

    /// <summary>Tells whether an adjacent part of part <paramref name="i"/> already has a spoken form.</summary>
    private static bool IsBesideChangedPart(string?[] spoken, int i) =>
        (i > 0 && spoken[i - 1] is not null) || (i + 1 < spoken.Length && spoken[i + 1] is not null);

    /// <summary>Tells whether a Roman numeral part is small enough to be one: three letters or more, a single I, V or X, or two letters with no C, D or M.</summary>
    private static bool IsSmallRoman(string part) =>
        part.Length > 2 || (part.Length == 1 ? part[0] is 'I' or 'V' or 'X' or 'i' or 'v' or 'x' : part.AsSpan().IndexOfAny("CDMcdm") < 0);

    /// <summary>
    ///     Tells whether the hyphen after part <paramref name="i"/> joins two capital groups and is silent (<c>T-SQL</c>, <c>E-THEMIS</c>); two ordinary capitalized words that stay as written
    ///     (<c>POST-TROPICAL</c>, <c>RED-HEADED</c> in a shouted line) are a compound that keeps its hyphen.
    /// </summary>
    private static bool IsSilentCapitalHyphen(string[] parts, string?[] spoken, int i) =>
        i + 1 < parts.Length && WordReadings.IsUpperLetters(parts[i]) && WordReadings.IsUpperLetters(parts[i + 1])
        && !(spoken[i] is null && spoken[i + 1] is null && IsCapitalWord(parts[i]) && IsCapitalWord(parts[i + 1]));

    /// <summary>Tells whether capitals are an ordinary word: three or more letters with a vowel.</summary>
    private static bool IsCapitalWord(string part) => part.Length >= 3 && part.AsSpan().IndexOfAny("AEIOU") >= 0;

    /// <summary>
    ///     Reads a symbol of the symbol table that is glued to a number or to letters (<c>§12</c>, <c>√9</c>, <c>∆t</c>, <c>±√2</c>): the symbol's name and then the number or the letters;
    ///     the square root in front of a number is "the square root of" unless a sign comes before it.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="text">The token.</param>
    /// <param name="context">The context of the symbol at the start: before a number for the token itself, any for a symbol after another one.</param>
    /// <returns>The spoken words, or <see langword="null"/> for any other token.</returns>
    private static string? GluedSymbol(NormalizationData data, string text, SymbolContext context)
    {
        if (text.Length < 2 || char.IsAscii(text[0]) || !data.TryGetSymbol(text[..1], context, out var name))
        {
            return null;
        }

        var rest = text[1..];
        string? body;
        if (rest.All(char.IsAsciiDigit))
        {
            body = NumericReadings.Value(rest);
        }
        else if (rest.Length <= 3 && rest.All(char.IsAsciiLetter))
        {
            body = rest;
        }
        else
        {
            body = GluedSymbol(data, rest, SymbolContext.Any);
        }

        return body is null ? null : name + " " + body;
    }

    /// <summary>
    ///     Reads a title or saint abbreviation glued to a capitalized name (<c>Mr.Smith</c>, <c>St.Louis</c>) as the title and the name, so the token is no domain name.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="text">The token.</param>
    /// <returns>The spoken words, or <see langword="null"/> for any other token.</returns>
    internal static string? GluedTitle(NormalizationData data, string text)
    {
        var dot = text.IndexOf('.', StringComparison.Ordinal);
        var name = dot > 0 ? text[(dot + 1)..] : string.Empty;
        if (name.Length < 2 || !char.IsAsciiLetterUpper(name[0]) || !name.Skip(1).All(char.IsAsciiLetterLower))
        {
            return null;
        }

        var title = data.GetAbbreviations(text[..(dot + 1)]).FirstOrDefault(row => row.Role == AbbreviationRole.Prefix);
        return title is null ? null : title.Spoken + " " + name;
    }

    /// <summary>Reads two weekday names or abbreviations joined by a hyphen or an en dash, the first with an optional period (<c>Mon–Fri</c>, <c>Mon.-Fri</c>), as a range; <see langword="null"/> for any other token.</summary>
    internal static string? WeekdaysThrough(NormalizationData data, string text)
    {
        var dash = text.IndexOfAny(['-', '\u2013']);
        return dash > 0 ? WeekdayRange(data, [text[..dash].TrimEnd('.'), text[(dash + 1)..]]) : null;
    }

    /// <summary>Reads two weekday names or abbreviations joined by a hyphen (<c>Mon-Fri</c>) as a range; <see langword="null"/> for any other parts.</summary>
    private static string? WeekdayRange(NormalizationData data, string[] parts) =>
        parts.Length == 2 && data.TryGetCalendar(parts[0], out var first) && first.Kind == CalendarKind.Weekday && data.TryGetCalendar(parts[1], out var last) && last.Kind == CalendarKind.Weekday
            ? first.Canonical + " through " + last.Canonical
            : null;

    /// <summary>
    ///     Reads a camel or Pascal case word (R27, T-18): an established name as listed, otherwise its pieces: a known word or a
    ///     proper-name piece as written, an acronym in its listed form, any other piece spelled.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="word">Letters with a capital after a lower-case letter.</param>
    /// <returns>The spoken words and the rule of T-18 that decided, or <see langword="null"/> when the word is spoken as written.</returns>
    internal static (string Spoken, string Rule)? CamelWords(NormalizationData data, string word)
    {
        if (!word.All(char.IsAsciiLetter))
        {
            return null;
        }

        if (data.TryGetMixedCase(word, out var listed))
        {
            return listed == word ? null : (listed, "T-18.1");
        }

        // An acronym of the lists written in mixed case (SaaS)
        if (data.TryGetAcronym(word, out var acronym))
        {
            return acronym.Mode == AcronymMode.Word ? null : (acronym.Spoken, "T-18.1");
        }

        // A plural of a listed name (PhDs is "P H Ds", iPhones is said as written)
        if (word.Length > 3 && word[^1] == 's' && data.TryGetMixedCase(word[..^1], out var singular))
        {
            return singular == word[..^1] ? null : (singular + "s", "T-18.1");
        }

        // A name of Mc and a capitalized surname (McEnery) is one word
        if (word.Length > 4 && word.StartsWith("Mc", StringComparison.Ordinal) && char.IsAsciiLetterUpper(word[2]) && word.AsSpan(3).IndexOfAnyExceptInRange('a', 'z') < 0)
        {
            return null;
        }

        var pieces = new List<string>();
        var spelled = false;
        var known = false;
        var pieceStart = 0;
        for (var i = 1; i <= word.Length; i++)
        {
            if (i == word.Length || IsCamelBoundary(word, i))
            {
                pieces.Add(word[pieceStart..i]);
                pieceStart = i;
            }
        }

        for (var i = 0; i < pieces.Count; i++)
        {
            var (words, pieceRule) = PieceWords(data, pieces[i]);
            pieces[i] = words;
            spelled |= pieceRule == "T-18.5";
            known |= pieceRule == "T-18.3";
        }

        var spoken = string.Join(' ', pieces);
        var rule = "T-18.4";
        if (spelled)
        {
            rule = "T-18.default";
        }
        else if (known)
        {
            rule = "T-18.3";
        }

        return spoken == word ? null : (spoken, rule);
    }

    /// <summary>Tells whether a camel or Pascal case word starts a new piece at an index: a capital after a lower-case letter, or the last capital of a run before a lower-case letter.</summary>
    private static bool IsCamelBoundary(string word, int i) =>
        char.IsAsciiLetterUpper(word[i])
        && (char.IsAsciiLetterLower(word[i - 1]) || (char.IsAsciiLetterUpper(word[i - 1]) && i + 1 < word.Length && char.IsAsciiLetterLower(word[i + 1])));

    /// <summary>
    ///     Reads a chemical formula (I-24, T-17.1): each element symbol spelled and each digit run as a number.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="token">Capitals, lower-case letters and digits.</param>
    /// <returns>The spoken words, or <see langword="null"/> when a symbol is no element or no digit follows one.</returns>
    internal static string? Formula(NormalizationData data, string token)
    {
        var words = new List<string>();
        var digits = false;
        var i = 0;
        while (i < token.Length)
        {
            if (char.IsAsciiDigit(token[i]))
            {
                var start = i;
                while (i < token.Length && char.IsAsciiDigit(token[i]))
                {
                    i++;
                }

                words.Add(TechnicalReadings.DashedComponent(token.AsSpan(start, i - start)));
                digits = true;
                continue;
            }

            var length = i + 1 < token.Length && char.IsAsciiLetterLower(token[i + 1]) ? 2 : 1;
            if (!char.IsAsciiLetterUpper(token[i]) || !data.IsElement(token.Substring(i, length)))
            {
                return null;
            }

            words.Add(Verbalizers.Letters(token.AsSpan(i, length)));
            i += length;
        }

        return digits ? string.Join(' ', words) : null;
    }

    /// <summary>
    ///     Reads a code-like token piece by piece (I-16, I-17, Q2, Q27): words as written or by the code word list, extensions as
    ///     listed, capitals spelled, digit runs as identifiers, every separator by its name.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="text">The token: a web address, e-mail address, path, flag or code.</param>
    /// <param name="dialect">The dialect that selects the separator names.</param>
    /// <param name="markBarriers">
    ///     Whether a separator that no span may cover (<see cref="ChunkSafety.IsBarrier"/>: a colon, comma or semicolon that is not between digits)
    ///     is not named but stands as <see cref="BarrierMark"/>, so the words can be cut where the written text must stay outside every span.
    /// </param>
    /// <returns>The spoken words.</returns>
    internal static string CodeWords(NormalizationData data, string text, SeparatorDialect dialect, bool markBarriers = false)
    {
        var words = new List<string>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsAsciiDigit(c) && (i == 0 || text[i - 1] is '/' or '@') && IpHost(text, i) is { } host)
            {
                // A web address with an IP address for its host: each octet by the shortest reading (Q7)
                words.Add(TechnicalReadings.IpAddress(host.Split('.')));
                i += host.Length;
            }
            else if (char.IsAsciiLetter(c) || char.IsAsciiDigit(c))
            {
                var letters = char.IsAsciiLetter(c);
                var start = i;
                while (i < text.Length && (letters ? char.IsAsciiLetter(text[i]) : char.IsAsciiDigit(text[i])))
                {
                    i++;
                }

                var run = text[start..i];
                words.Add(letters ? RunWords(data, run, start > 0 && text[start - 1] == '.', text.AsSpan(i).StartsWith("://", StringComparison.Ordinal), start == 1 && text[0] == '.') : DigitRun(run));
            }
            else if (c == '%' && i + 2 < text.Length && char.IsAsciiHexDigit(text[i + 1]) && char.IsAsciiHexDigit(text[i + 2]))
            {
                words.Add("percent " + HexWords(text.Substring(i + 1, 2)));
                i += 3;
            }
            else if (c is '(' or ')' && dialect == SeparatorDialect.Code)
            {
                // The brackets of a call or a citation group (foo(), 804(2), 1866(j)(2)) are silent; a chunk that ends in ( has had its ) split off as a piece of its own
                i++;
            }
            else if (c == '-' && i + 1 < text.Length && text[i + 1] == '>')
            {
                words.Add("arrow");
                i += 2;
            }
            else if (char.IsLetterOrDigit(c) || char.IsSurrogate(c))
            {
                // A letter or digit beyond ASCII (and a surrogate) is never dropped: it stays as written for the backend
                var length = char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
                words.Add(text.Substring(i, length));
                i += length;
            }
            else
            {
                var name = markBarriers && ChunkSafety.IsBarrier(text, i) ? BarrierMark : SeparatorName(data, text, i, dialect);
                if (name is not null)
                {
                    words.Add(name);
                }

                i++;
            }
        }

        return string.Join(' ', words);
    }

    /// <summary>
    ///     Cuts the span of a code-like token (a web address, a path, a flag) at every character that no span may cover (a colon, comma or semicolon that is not between digits):
    ///     each part between two such characters becomes a span of its own with the words of its part, and the characters themselves stay as written. A web address
    ///     <c>https://www.example.com</c> is so "H T T P S" before its colon and "slash slash W W W dot example dot com" after it.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="view">The prepared text the span indexes.</param>
    /// <param name="span">A span whose words are those <see cref="CodeWords"/> gives for its text, in the web address or in the code dialect.</param>
    /// <returns>The spans in order, ascending and disjoint; <see langword="null"/> when the words of the span are not those of such a token.</returns>
    internal static List<ReadSpan>? SplitAtBarriers(NormalizationData data, string view, ReadSpan span)
    {
        var source = view.Substring(span.Start, span.Length);
        var inner = source.Trim('<', '>');
        string? marked = null;
        foreach (var dialect in new[] { SeparatorDialect.Url, SeparatorDialect.Code })
        {
            if (CodeWords(data, inner, dialect) == span.Spoken)
            {
                marked = CodeWords(data, inner, dialect, markBarriers: true);
                break;
            }
        }

        if (marked is null)
        {
            return null;
        }

        var parts = marked.Split(BarrierMark[0]);
        var barriers = 0;
        for (var i = 0; i < source.Length; i++)
        {
            barriers += ChunkSafety.IsBarrier(source, i) ? 1 : 0;
        }

        if (parts.Length != barriers + 1)
        {
            return null;
        }

        var result = new List<ReadSpan>();
        var from = 0;
        var part = 0;
        for (var i = 0; i <= source.Length; i++)
        {
            if (i < source.Length && !ChunkSafety.IsBarrier(source, i))
            {
                continue;
            }

            if (i > from)
            {
                var words = parts[part].Trim();
                var kind = span.Kind;
                if (words.Length == 0)
                {
                    kind = NormalizationKind.Dropped;
                }
                else if (SpelledGrammar.IsLetterSequence(words))
                {
                    kind = NormalizationKind.Initialism;
                }

                result.Add(new ReadSpan(span.Start + from, i - from, words, kind));
            }

            part++;
            from = i + 1;
        }

        return result;
    }

    /// <summary>
    ///     Gets the name of the separator at an index: a period between two groups of one to three digits (<c>3.5</c>, <c>424.514</c>, <c>net-10.0</c>) is "point", as in a version or a decimal;
    ///     longer groups (<c>2305.12345</c>, <c>10.1000</c>) and every other separator are named by the dialect.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="text">The token.</param>
    /// <param name="at">The index of the separator.</param>
    /// <param name="dialect">The dialect that selects the separator names.</param>
    /// <returns>The name, or <see langword="null"/> for a separator that is silent.</returns>
    private static string? SeparatorName(NormalizationData data, string text, int at, SeparatorDialect dialect)
    {
        if (text[at] != '.')
        {
            return Verbalizers.Separator(text[at], dialect, data);
        }

        var left = at;
        while (left > 0 && char.IsAsciiDigit(text[left - 1]))
        {
            left--;
        }

        var right = at + 1;
        while (right < text.Length && char.IsAsciiDigit(text[right]))
        {
            right++;
        }

        var point = at - left is >= 1 and <= 3 && right - at - 1 is >= 1 and <= 3;
        return point ? "point" : Verbalizers.Separator('.', dialect, data);
    }

    /// <summary>Gets the four dotted groups of one to three digits that start at an offset (the host of <c>http://192.168.1.1/</c>), or <see langword="null"/> when none do.</summary>
    private static string? IpHost(string text, int start)
    {
        var end = start;
        while (end < text.Length && (char.IsAsciiDigit(text[end]) || text[end] == '.'))
        {
            end++;
        }

        var host = text[start..end];
        var groups = host.Split('.');
        return groups.Length == 4 && groups.All(group => group.Length is >= 1 and <= 3) ? host : null;
    }

    /// <summary>
    ///     Reads a hexadecimal literal or hash (I-18, R40): <c>0x</c> is "hex", then each run of digits by the zero rule and each letter spelled.
    /// </summary>
    /// <param name="text">The literal.</param>
    /// <returns>The spoken words.</returns>
    internal static string HexWords(string text)
    {
        var hex = text.Length > 2 && text[0] == '0' && text[1] is 'x' or 'X';
        var words = new List<string>();
        for (var i = hex ? 2 : 0; i < text.Length; i++)
        {
            if (text[i] == '-')
            {
                // The dashes of a UUID are silent (R40)
                continue;
            }

            words.Add(char.IsAsciiDigit(text[i]) ? Verbalizers.Digits(text.AsSpan(i, 1)) : Verbalizers.Letters(text.AsSpan(i, 1)));
        }

        return (hex ? "hex " : string.Empty) + string.Join(' ', words);
    }

    /// <summary>
    ///     Reads a tag or placeholder in angle brackets without its brackets (I-03, R23, R43): a tag name is read as a word or its
    ///     letters, <c>/</c> says "slash", a numeric range says "to".
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="inner">The characters between the angle brackets.</param>
    /// <returns>The spoken words.</returns>
    internal static string TagWords(NormalizationData data, string inner)
    {
        if (inner.Length == 0)
        {
            return string.Empty;
        }

        if (inner.StartsWith('/'))
        {
            return "slash " + TagWords(data, inner[1..]);
        }

        if (inner.EndsWith('/'))
        {
            return TagWords(data, inner[..^1]) + " slash";
        }

        var range = inner.Split('-');
        if (range.Length == 2 && range.All(part => part.Length > 0 && part.All(char.IsAsciiDigit)))
        {
            return NumericReadings.Value(range[0]) + " to " + NumericReadings.Value(range[1]);
        }

        if (inner.Contains("://", StringComparison.Ordinal) || inner.Contains('@', StringComparison.Ordinal))
        {
            return CodeWords(data, inner, SeparatorDialect.Url);
        }

        return string.Join(' ', inner.Split('-').Select(part => part.Length is >= 1 and <= 2 && part.All(char.IsAsciiLetter) ? Verbalizers.Letters(part) : CodeWords(data, part, SeparatorDialect.Code)));
    }

    /// <summary>
    ///     Reads a number with a glued sign or mark in front of it (<c>~10</c>, <c>#5</c>, <c>&gt;=3</c>): the word of the symbol
    ///     table for the position before a number and the number.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of a piece with a prefix.</param>
    /// <returns>The spoken words, or <see langword="null"/> when the symbol or the number has no reading here.</returns>
    internal static string? PrefixedNumber(CueContext cue, int index)
    {
        var piece = cue[index];
        var prefix = cue.Text.Substring(piece.Start, piece.PrefixLength);
        var rest = cue.Text.Substring(piece.Start + piece.PrefixLength, piece.Length - piece.PrefixLength);
        if (prefix == "#" && piece.Shape == PieceShape.Digits)
        {
            // #000 is a colour (R21); #2026 is a year: a hashtag before a lower-case noun, otherwise a number
            if (rest.Length is 3 or 6 && rest.All(c => c == '0'))
            {
                return "pound " + HexWords(rest);
            }

            var next = cue.Next(index);
            var noun = next >= 0 && cue[next].Shape == PieceShape.Word && char.IsLower(cue.Text[cue[next].Start]) && !cue.IsCue(CueGroup.FunctionWord, next, CuePosition.Either);
            if (rest.Length == 4 && rest.StartsWith("20", StringComparison.Ordinal))
            {
                return (noun ? "hashtag " : "number ") + Verbalizers.Year(rest);
            }
        }
        var number = piece.Shape switch
        {
            PieceShape.Digits when rest.Length > 2 && prefix == "#" => TechnicalReadings.PairedDigits(rest),
            PieceShape.Digits => NumericReadings.Value(rest),
            PieceShape.Number when !rest.Contains('.', StringComparison.Ordinal) => NumericReadings.Value(rest.Replace(",", string.Empty, StringComparison.Ordinal)),
            PieceShape.Percent when rest.AsSpan(0, rest.Length - 1).IndexOfAnyExceptInRange('0', '9') < 0 => NumericReadings.Value(rest.AsSpan(0, rest.Length - 1)) + " percent",
            PieceShape.Dashed when prefix == "#" => TechnicalReadings.DashedGroups(rest.Replace('\u2013', '-').Split('-')),
            PieceShape.Dotted when prefix == "#" && rest[0] != '.' => TechnicalReadings.Version(rest.Split('.'), " dot "),
            PieceShape.Dotted when prefix != "#" && rest.Count(c => c == '.') == 1 && rest[0] != '.' => NumericReadings.Decimal(rest.AsSpan(0, rest.IndexOf('.', StringComparison.Ordinal)), rest.AsSpan(rest.IndexOf('.', StringComparison.Ordinal) + 1)),
            _ => null,
        };
        return number is not null && cue.Data.TryGetSymbol(prefix, SymbolContext.BeforeNumber, out var word) ? word + " " + number : null;
    }

    /// <summary>Reads a hashtag that starts with digits (<c>#2024-goals</c>, <c>#5things</c>): "hashtag", a four-digit year as a year, other digits as numbers, the words as written, the hyphens silent; <see langword="null"/> for any other piece.</summary>
    internal static string? NumberedHashtag(CueContext cue, int index)
    {
        var piece = cue[index];
        var rest = cue.Text.Substring(piece.Start + piece.PrefixLength, piece.Length - piece.PrefixLength);
        if (cue.Text[piece.Start] != '#' || piece.Shape is not (PieceShape.Mixed or PieceShape.DigitsLetters) || rest.Count(char.IsAsciiLetter) < 3
            || !rest.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') || !cue.Data.TryGetSymbol("#", SymbolContext.BeforeWord, out var tag))
        {
            return null;
        }

        var words = new List<string> { tag };
        var i = 0;
        while (i < rest.Length)
        {
            var digits = char.IsAsciiDigit(rest[i]);
            var start = i;
            while (i < rest.Length && rest[i] != '-' && char.IsAsciiDigit(rest[i]) == digits)
            {
                i++;
            }

            var run = rest[start..i];
            i += i == start ? 1 : 0;
            if (run.Length == 0)
            {
                continue;
            }

            words.Add(digits ? HashtagDigits(run) : run);
        }

        return string.Join(' ', words);
    }

    /// <summary>Reads a run of digits in a hashtag: a four-digit year of the 1900s or 2000s as a year, any other digits as a number.</summary>
    private static string HashtagDigits(string digits) =>
        digits.Length == 4 && digits[0] is '1' or '2' ? Verbalizers.Year(digits) : NumericReadings.Value(digits);

    /// <summary>Gets the index of the last part of the run of spoken parts that starts at <paramref name="start"/>; <paramref name="start"/> itself when that part is unchanged.</summary>
    private static int LastOfRun(string?[] spoken, int start)
    {
        var last = start;
        while (spoken[start] is not null && last + 1 < spoken.Length && spoken[last + 1] is not null)
        {
            last++;
        }

        return last;
    }

    /// <summary>Builds the reading of a hyphenated token: one span for each run of changed parts, the hyphens next to the run included.</summary>
    private static Reading HyphenSpans(Piece piece, string[] parts, string?[] spoken, bool[] number)
    {
        var n = parts.Length;
        var starts = new int[n];
        for (var i = 1; i < n; i++)
        {
            starts[i] = starts[i - 1] + parts[i - 1].Length + 1;
        }

        var spans = new List<ReadSpan>();
        var dashed = false;
        for (var i = 0; i < n; i = LastOfRun(spoken, i) + 1)
        {
            if (spoken[i] is null)
            {
                continue;
            }

            var last = LastOfRun(spoken, i);

            // A hyphen next to an empty part belongs to a run of hyphens (--, T------) and stays as written
            var from = starts[i] - (i > 0 && parts[i - 1].Length > 0 ? 1 : 0);
            var to = starts[last] + parts[last].Length + (last < n - 1 && parts[last + 1].Length > 0 ? 1 : 0);
            if (to == from)
            {
                continue;
            }

            var words = new StringBuilder();
            var previous = -1;
            var letters = false;
            for (var k = i; k <= last; k++)
            {
                var word = spoken[k];
                if (string.IsNullOrEmpty(word))
                {
                    continue;
                }

                var dash = previous >= 0 && char.IsAsciiDigit(parts[previous][^1]) && number[k];
                dashed |= dash;
                var joiner = previous < 0 ? string.Empty : " ";
                words.Append(dash ? " dash " : joiner).Append(word);
                letters |= WordReadings.IsUpperLetters(parts[k]);
                previous = k;
            }

            var kind = NormalizationKind.Number;
            if (words.Length == 0)
            {
                kind = NormalizationKind.Dropped;
            }
            else if (letters)
            {
                kind = NormalizationKind.Initialism;
            }

            spans.Add(new ReadSpan(piece.Start + from, to - from, words.ToString(), kind));
        }

        if (spans.Count == 0)
        {
            return Reading.Leave("I-57", "T-11.6");
        }

        return new Reading("I-57", dashed ? "T-11.1" : "T-11.5", 1, [.. spans]);
    }

    /// <summary>Reads the parts with a reading of their own: a possessive (<c>SCP-093's</c>, <c>AR-II's</c>: the stem and the 's), a version (<c>v1.2.3</c>) and a pre-release tag after a number (<c>rc</c>, <c>rc1</c>); <see langword="null"/> for any other part.</summary>
    private static string? SpecialPart(CueContext cue, string[] parts, int i, ref bool number)
    {
        var part = parts[i];
        if (part.Length > 2 && part[^2] is '\'' or '\u2019' && part[^1] is 's')
        {
            var stemParts = (string[])parts.Clone();
            stemParts[i] = part[..^2];
            var stem = ReadPart(cue, stemParts, i, true, out number);
            return stem is null ? null : stem + part[^2..];
        }

        if (i == 0 && part.Length > 1 && part[0] is 'v' && char.IsAsciiDigit(part[1]) && TryNumberPart(cue.Data, part[1..], out var version))
        {
            return "version " + version;
        }

        return i > 0 && parts[i - 1].Length > 0 && char.IsAsciiDigit(parts[i - 1][^1]) ? Prerelease(cue.Data, part) : null;
    }

    /// <summary>Reads one part of a hyphenated token; <paramref name="number"/> tells whether the part starts a number (digits, or a Roman numeral read as a number); <paramref name="headed"/> tells that a lone lower-case letter of the first part is spoken as a capital; <see langword="null"/> when the part stays.</summary>
    private static string? ReadPart(CueContext cue, string[] parts, int i, bool headed, out bool number)
    {
        var part = parts[i];
        var before = i > 0 ? parts[i - 1] : string.Empty;
        var after = i + 1 < parts.Length ? parts[i + 1] : string.Empty;
        number = part.Length > 0 && char.IsAsciiDigit(part[0]);
        if (part.Length == 0)
        {
            return null;
        }

        if (SpecialPart(cue, parts, i, ref number) is { } special)
        {
            return special;
        }

        if (NumericReadings.Vulgar(part, cue.Data, afterWhole: false) is { } vulgar)
        {
            number = true;
            return vulgar;
        }

        if (part.All(char.IsAsciiDigit))
        {
            // A signed offset after a zone code (UTC-5) is "minus"
            if (parts.Length == 2 && i == 1 && IsZoneCode(cue, before))
            {
                return "minus " + NumericReadings.Value(part);
            }

            // A plain count before an ordinary word (2000-seat) is a number; a number joined to a code part on either side (SCP-3966-A, 3966-A, 3966-Alpha) is an identifier (R56)
            return before.Length == 0 && after.Length > 0 && char.IsAsciiLetter(after[0]) && !NumericFacts.IsCodePart(cue.Data, after)
                ? NumericReadings.Value(part)
                : DigitRun(part, designation: true);
        }

        if (number && TryNumberPart(cue.Data, part, out var words))
        {
            return words;
        }

        if (part.All(char.IsAsciiLetter))
        {
            var afterDigits = before.Length > 0 && before.All(char.IsAsciiDigit);
            var numeral = WordReadings.TryRoman(part, out var value)
                && IsSmallRoman(part)
                && ((afterDigits && WordReadings.IsUpperLetters(part)) || WordReadings.IsUpperLetters(before))
                && (afterDigits || before.All(char.IsAsciiLetter))
                && before.Length > 0
                && !(afterDigits && (part.Length == 1 || cue.Data.IsCue(CueGroup.Size, part, CuePosition.Either)));
            if (numeral)
            {
                number = true;
                return Verbalizers.Cardinal(value);
            }

            if (before.Length > 0 && char.IsAsciiDigit(before[0]) && part.Length >= 2 && cue.Data.TryGetUnit(part, out var unit))
            {
                return unit.Singular;
            }

            return LetterPartWords(cue, part, before, i == parts.Length - 1);
        }

        if (before.Length > 0 && char.IsAsciiDigit(before[0]) && part.Length >= 2 && cue.Data.TryGetUnit(part, out var measure))
        {
            return measure.Singular;
        }

        if (cue.Data.TryGetAcronym(part, out var established) && established.Mode == AcronymMode.Form)
        {
            return established.Spoken;
        }

        // A lone lower-case letter is spoken as a capital after the first part (win-x64) and, in the first, after an identifier head (Item o5-2)
        return cue.Data.TryGetNameToken(part, out var token) ? token.Spoken : WordReadings.LetterDigitWords(cue.Data, part, capitalizeLone: i > 0 || headed);
    }

    /// <summary>Tells whether a word is a time-zone code (<c>UTC</c>, <c>EST</c>).</summary>
    private static bool IsZoneCode(CueContext cue, string code) => cue.Data.TryGetZone(code, ZoneKind.Zone, out _);

    /// <summary>
    ///     Reads a part of letters that is no numeral: capitals spelled or as listed, a lone lower-case letter after a digit group a capital
    ///     (<c>033-a</c>), a listed initialism that is spelled in every case spelled (<c>speech-cli</c>), any other part as written.
    /// </summary>
    private static string? LetterPartWords(CueContext cue, string part, string before, bool last)
    {
        if (WordReadings.IsUpperLetters(part))
        {
            // A Greek-letter or NATO word in capitals (3966-ALPHA) is the word; a short one (PI, MU) stays spelled
            return part.Length >= 4 && before.Length > 0 && before.All(char.IsAsciiDigit) && cue.Data.TryGetNameToken(part.ToLowerInvariant(), out var word)
                && word.Kind is NameTokenKind.Greek or NameTokenKind.Nato
                ? word.Spoken
                : WordReadings.SpellRun(cue.Data, part);
        }

        if (part.Length == 1)
        {
            return last && before.Length > 0 && char.IsAsciiDigit(before[^1]) ? part.ToUpperInvariant() : null;
        }

        return cue.Data.TryGetAcronym(part, out var listed) && listed is { AnyCase: true, Mode: AcronymMode.Letters } ? listed.Spoken : null;
    }

    /// <summary>Reads a pre-release tag with an optional one or two digit number (<c>rc</c>, <c>rc1</c>, <c>beta2</c>) by the name-token list; <see langword="null"/> for another part or a tag said as written.</summary>
    private static string? Prerelease(NormalizationData data, string part)
    {
        var split = part.AsSpan().IndexOfAnyInRange('0', '9');
        var tag = split < 0 ? part : part[..split];
        var number = split < 0 ? string.Empty : part[split..];
        if (tag.Length == 0 || !tag.All(char.IsAsciiLetter) || number.Length > 2 || !number.All(char.IsAsciiDigit) || !data.TryGetNameToken(tag, out var token) || token.Kind is not (NameTokenKind.Prerelease or NameTokenKind.Greek))
        {
            return null;
        }

        if (number.Length == 0)
        {
            return token.Spoken == tag ? null : token.Spoken;
        }

        return token.Spoken + " " + TechnicalReadings.DashedComponent(number);
    }

    /// <summary>Reads a number with thousands commas, a decimal point or an ordinal suffix that starts a hyphenated part (<c>1,500</c>, <c>2.5</c>, <c>4th</c>).</summary>
    private static bool TryNumberPart(NormalizationData data, string part, out string words)
    {
        words = string.Empty;
        var end = 0;
        while (end < part.Length && (char.IsAsciiDigit(part[end]) || part[end] is ',' or '.'))
        {
            end++;
        }

        var number = part[..end];
        var suffix = part[end..];
        var split = number.Split(',');
        if (suffix.Length == 0 && split.Length > 1 && split[0].Length <= 3 && split.Skip(1).All(group => group.Length == 3 && group.All(char.IsAsciiDigit)))
        {
            words = NumericReadings.Value(string.Concat(split));
        }
        else if (suffix.Length == 0 && number.Count(c => c == '.') == 1 && number.All(c => c == '.' || char.IsAsciiDigit(c)) && number[0] != '.' && number[^1] != '.')
        {
            var dot = number.IndexOf('.', StringComparison.Ordinal);
            words = NumericReadings.Decimal(number.AsSpan(0, dot), number.AsSpan(dot + 1));
        }
        else if (suffix.Length == 0 && number.Count(c => c == '.') >= 2 && number.Split('.').All(group => group.Length > 0 && group.All(char.IsAsciiDigit)))
        {
            // A version or an address in front of a tag (1.2.3-beta, 192.168.1.1-beta): the version reading, "dot" for four groups of an address
            var groups = number.Split('.');
            words = groups.Length == 4 && groups.All(group => group.Length <= 3) ? TechnicalReadings.IpAddress(groups) : TechnicalReadings.Version(groups, " point ");
        }
        else if (suffix.Length == 2 && number.All(char.IsAsciiDigit) && data.IsCue(CueGroup.OrdinalSuffix, suffix, CuePosition.Either))
        {
            words = Verbalizers.Ordinal(number);
        }
        else if (suffix == "s" && number.Length >= 2 && number.All(char.IsAsciiDigit))
        {
            // A decade or a plural (1990s, B-52s): the plural of the number, a decade as the year's plural (R29)
            words = number[^1] == '0' && number.Length is 2 or 4 ? Verbalizers.Decade(number) : Verbalizers.Cardinal(number) + "s";
        }

        return words.Length > 0;
    }

    /// <summary>Reads one piece of a camel or Pascal case word: a known word or proper-name piece as written, an acronym as listed, any other piece spelled.</summary>
    private static (string Words, string Rule) PieceWords(NormalizationData data, string piece)
    {
        var upper = WordReadings.IsUpperLetters(piece);
        if (!upper && data.IsWordPart(piece))
        {
            return (piece, "T-18.3");
        }

        if (data.TryGetAcronym(piece.ToUpperInvariant(), out var info) && (upper || char.IsAsciiLetterUpper(piece[0])))
        {
            return (info.Mode == AcronymMode.Word ? piece : info.Spoken, "T-18.3");
        }

        if (piece.Length > 1 && char.IsAsciiLetterUpper(piece[0]) && piece.Skip(1).All(char.IsAsciiLetterLower))
        {
            return (piece, "T-18.4");
        }

        return upper && piece.Length == 1 || (!upper && piece.Length >= 4) ? (piece, "T-18.4") : (Verbalizers.Letters(piece), "T-18.5");
    }

    /// <summary>Reads a run of letters of a code-like token; <paramref name="afterDot"/> makes it a file extension, <paramref name="scheme"/> the scheme of a web address, <paramref name="leadingDot"/> a name like <c>.NET</c> whose capitals are said as the listed word.</summary>
    private static string RunWords(NormalizationData data, string run, bool afterDot, bool scheme, bool leadingDot)
    {
        if (scheme)
        {
            // A scheme with no vowel (http, ftp, ssh) is spelled; any other (file, gopher) is a word
            return run.AsSpan().IndexOfAny("aeiouyAEIOUY") < 0 ? Verbalizers.Letters(run) : run;
        }

        if (data.TryGetCodeWord(run, out var code) && (afterDot || code.Kind == CodeWordKind.Word))
        {
            // A word that is only the written word in capitals (EXAMPLE.COM) stays as written
            return code.Spoken.Equals(run, StringComparison.OrdinalIgnoreCase) && !leadingDot ? run : code.Spoken;
        }

        if (run.Length is >= 2 and <= 4 && run.All(char.IsAsciiLetterLower) && run.AsSpan().IndexOfAny("aeiouy") < 0)
        {
            return Verbalizers.Letters(run);
        }

        if (WordReadings.IsUpperLetters(run))
        {
            return run.Length > 1 ? WordReadings.SpellOrKeep(data, run) : run;
        }

        var camel = run.Skip(1).Any(char.IsAsciiLetterUpper);
        return camel ? CamelWords(data, run)?.Spoken ?? run : run;
    }

    /// <summary>Reads a run of digits of a code-like token: one or two digits as a number, more as an identifier; a hyphenated part is a designation (R55).</summary>
    private static string DigitRun(string run, bool designation = false)
    {
        if (run.Length <= 2)
        {
            return TechnicalReadings.DashedComponent(run);
        }

        return designation ? TechnicalReadings.DesignationDigits(run).Words : TechnicalReadings.IdentifierDigits(run, afterLetterCode: false).Words;
    }

    /// <summary>Reads a word of letters inside backticks by the code dialect (<c>dotnet</c> is "dot net", <c>ls</c> "L S"); <see langword="null"/> for any other piece.</summary>
    internal static string? BacktickWord(NormalizationData data, string text, string inner) =>
        text.Contains('`', StringComparison.Ordinal) && inner.Length > 0 && inner.All(char.IsAsciiLetter) ? CodeWords(data, inner, SeparatorDialect.Code) : null;

    /// <summary>Gets the symbol an HTML entity stands for, or <see langword="null"/> for an entity that is left.</summary>
    internal static string? EntitySymbol(string entity) => entity[1..^1] switch
    {
        "amp" => "&",
        "lt" => "<",
        "gt" => ">",
        "copy" => "\u00A9",
        "reg" => "\u00AE",
        "trade" => "\u2122",
        _ => null,
    };

    /// <summary>Counts the markdown marks to drop around a word: backticks, a doubled emphasis mark, or a pair of single marks.</summary>
    internal static (int Lead, int Trail) Marks(string text)
    {
        // A name between double underscores (__init__) is code, not emphasis
        if (text.StartsWith("__", StringComparison.Ordinal))
        {
            return (0, 0);
        }
        var lead = 0;
        while (lead < text.Length - 1 && text[lead] is '*' or '_' or '~' or '`')
        {
            lead++;
        }

        var trail = 0;
        while (trail < text.Length - lead - 1 && text[text.Length - 1 - trail] is '*' or '_' or '~' or '`')
        {
            trail++;
        }

        var paired = lead > 0 && trail > 0;
        var dropLead = lead > 0 && (text[0] == '`' || lead >= 2 || paired);
        var dropTrail = trail > 0 && (text[^1] == '`' || trail >= 2 || paired);
        return (dropLead ? lead : 0, dropTrail ? trail : 0);
    }

    /// <summary>Builds the reading of a piece whose marks are dropped and whose inner text, when <paramref name="words"/> is not null, is read.</summary>
    internal static Reading MarkSpans(Piece piece, int lead, int trail, string? words, string idea, string rule)
    {
        var spans = new List<ReadSpan>();
        if (lead > 0)
        {
            spans.Add(new ReadSpan(piece.Start, lead, string.Empty, NormalizationKind.Dropped));
        }

        if (words is not null)
        {
            spans.Add(new ReadSpan(piece.Start + lead, piece.Length - lead - trail, words, NormalizationKind.Symbol));
        }

        if (trail > 0)
        {
            spans.Add(new ReadSpan(piece.End - trail, trail, string.Empty, NormalizationKind.Dropped));
        }

        return new Reading(lead + trail > 0 ? "I-02" : idea, lead + trail > 0 && words is null ? "T-14.4" : rule, 1, [.. spans]);
    }

    /// <summary>
    ///     Reads a chain of parenthesized subparagraph markers whose outer brackets are pieces of their own (<c>b)(5)(ii</c> for <c>(b)(5)(ii)</c>): digits and lower-case Roman numerals of the
    ///     letters i, v and x are cardinals, a single letter is read as written (R74).
    /// </summary>
    /// <param name="text">The token without its outer brackets.</param>
    /// <returns>The spoken words, or <see langword="null"/> when the token is no such chain.</returns>
    private static string? SubparagraphChain(string text)
    {
        if (!text.Contains(")(", StringComparison.Ordinal))
        {
            return null;
        }

        var words = new List<string>();
        var numerals = 0;
        foreach (var group in text.Split(")(", StringSplitOptions.None))
        {
            if (group.Length is 0 or > 4 || !group.All(char.IsAsciiLetterOrDigit))
            {
                return null;
            }

            if (group.All(char.IsAsciiDigit))
            {
                words.Add(NumericReadings.Value(group));
                numerals++;
            }
            else if (group.All(c => c is 'i' or 'v' or 'x') && WordReadings.TryRoman(group, out var value))
            {
                words.Add(WordReadings.RomanWords(value, regnal: false));
                numerals++;
            }
            else if (group.Length == 1)
            {
                words.Add(group);
            }
            else
            {
                return null;
            }
        }

        return numerals > 0 ? string.Join(' ', words) : null;
    }

    /// <summary>
    ///     Reads a mixed piece of letters and symbols (<c>C#</c>, <c>@NASA</c>, <c>6'2"</c>, <c>parse_input</c>, <c>Ctrl+C</c>); <see langword="null"/> when it stays; sets the idea and rule.
    /// </summary>
    internal static string? MixedWords(CueContext cue, string text, ref string rule, ref string idea)
    {
        var data = cue.Data;
        rule = "T-14.5";
        idea = "I-53";

        // A symbol-table name (C#, C++, ^C), a mention (@NASA), a generic (List<int>), a height (6'2")
        if (data.TryGetSymbol(text, SymbolContext.Any, out var named))
        {
            return named;
        }

        var marks = MarkNames(data, text) ?? ProtocolVersion(data, text) ?? WeekdaysThrough(data, text) ?? GluedSymbol(data, text, SymbolContext.BeforeNumber);
        if (marks is not null)
        {
            return marks;
        }

        if (text.Length > 1 && text[0] == '@' && text.Skip(1).All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            return "at " + CodeWords(data, text[1..], SeparatorDialect.Code);
        }

        // A chain of parenthesized subparagraph markers (b)(5)(ii): the numerals are cardinals (R74)
        if (SubparagraphChain(text) is { } chain)
        {
            rule = "T-14.12";
            idea = "I-41";
            return chain;
        }

        var open = text.IndexOf('<', StringComparison.Ordinal);
        if (open > 0 && text[^1] == '>' && text[..open].All(char.IsAsciiLetterOrDigit) && text[(open + 1)..^1].All(char.IsAsciiLetterOrDigit))
        {
            rule = "T-14.3";
            idea = "I-17";
            return CodeWords(data, text[..open], SeparatorDialect.Code) + " of " + CodeWords(data, text[(open + 1)..^1], SeparatorDialect.Code);
        }

        var quote = text.IndexOf('\'', StringComparison.Ordinal);
        if (quote > 0 && text[^1] == '"' && text[..quote].All(char.IsAsciiDigit) && text[(quote + 1)..^1].All(char.IsAsciiDigit) && quote + 2 < text.Length)
        {
            return NumericReadings.Value(text.AsSpan(0, quote)) + " foot " + NumericReadings.Value(text.AsSpan(quote + 1, text.Length - quote - 2));
        }

        // A key chord (Ctrl+Shift+P): the plus is silent (R19)
        var keys = text.Split('+');
        if (keys.Length >= 2 && Array.TrueForAll(keys, key => key.Length > 0 && key.All(char.IsAsciiLetterOrDigit)) && data.TryGetCodeWord(keys[0], out var modifier) && modifier.Kind == CodeWordKind.Word)
        {
            rule = "T-14.3";
            idea = "I-17";
            return string.Join(' ', keys.Select(key => CodeWords(data, key, SeparatorDialect.Code)));
        }

        // Code: an underscore, a call, a scope, a variable, an at sign or a path escape
        var code = text[0] == '.' || text.IndexOfAny(['_', '(', ')', '$', '{', '}', '=', ':', '[', ']', '<', '>', '|', '+', '%', '~', '@', '/']) >= 0;
        if (!code)
        {
            return null;
        }

        rule = "T-14.3";
        idea = "I-17";
        var dialect = text.Contains('#', StringComparison.Ordinal) && text.Contains('.', StringComparison.Ordinal) ? SeparatorDialect.Url : SeparatorDialect.Code;
        return BracketedAcronym(data, text) ?? CodeWords(data, text, dialect);
    }

    /// <summary>
    ///     Reads an acronym with another in brackets (<c>UTC(NIST)</c>) as the two acronyms and their brackets, not as a call: the closing bracket is a piece of its own that the caller drops.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="text">The token without its closing bracket.</param>
    /// <returns>The spoken words with both brackets, or <see langword="null"/> for any other token.</returns>
    private static string? BracketedAcronym(NormalizationData data, string text)
    {
        var open = text.IndexOf('(', StringComparison.Ordinal);
        if (open < 2 || text.Length - open < 3 || !WordReadings.IsUpperLetters(text.AsSpan(0, open)) || !WordReadings.IsUpperLetters(text.AsSpan(open + 1)))
        {
            return null;
        }

        var outer = text[..open];
        var inner = text[(open + 1)..];
        return WordReadings.SpellOrKeep(data, outer) + " (" + WordReadings.SpellOrKeep(data, inner) + ")";
    }

    /// <summary>
    ///     Reads a token that is read before the URL, code and prose dialects: a weekday abbreviation after a leading period (<c>.SAT</c>) or letters glued to a decimal (<c>PM2.5</c>).
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="text">The token without its marks.</param>
    /// <returns>The words with the idea and rule that produced them, or <see langword="null"/> for any other token.</returns>
    internal static (string Words, string Idea, string Rule)? NamedToken(NormalizationData data, string text)
    {
        if (ForecastWeekday(data, text) is { } day)
        {
            return (day, "I-46", "T-14.6");
        }

        return GluedDecimal(data, text) is { } glued ? (glued, "I-64", "T-14.5") : null;
    }

    /// <summary>Reads a weekday abbreviation in capitals after a leading period (<c>.SAT</c> is ".SATURDAY"), as a marine forecast heads a period; <see langword="null"/> for any other token or a weekday written in full.</summary>
    internal static string? ForecastWeekday(NormalizationData data, string text) =>
        text.Length >= 4 && text[0] == '.' && WordReadings.IsUpperLetters(text.AsSpan(1)) && data.TryGetCalendar(text[1..], out var day)
        && day.Kind == CalendarKind.Weekday && !day.Canonical.Equals(text[1..], StringComparison.OrdinalIgnoreCase)
            ? "." + day.Canonical.ToUpperInvariant()
            : null;

    /// <summary>
    ///     Reads one to six letters glued to a decimal number (<c>PM2.5</c>, <c>M6.0</c>, <c>Mw10.5</c>, <c>net10.0</c>, <c>X3.4</c>): the letters as the magnitude of the symbol table, a listed acronym,
    ///     spelled capitals or the word as written, then the decimal as a number with "point".
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="text">The token.</param>
    /// <returns>The spoken words, or <see langword="null"/> for any other token.</returns>
    internal static string? GluedDecimal(NormalizationData data, string text)
    {
        var digits = text.AsSpan().IndexOfAnyInRange('0', '9');
        var point = text.IndexOf('.', StringComparison.Ordinal);
        if (digits is < 1 or > 6 || point <= digits || point == text.Length - 1)
        {
            return null;
        }

        var letters = text[..digits];
        var whole = text[digits..point];
        var fraction = text[(point + 1)..];
        if (whole.Length > 3 || !letters.All(char.IsAsciiLetter) || !whole.All(char.IsAsciiDigit) || !fraction.All(char.IsAsciiDigit))
        {
            return null;
        }

        return LetterPrefixWords(data, letters) + " " + NumericReadings.Decimal(whole, fraction);
    }

    /// <summary>Reads the letters in front of a number: the magnitude letter by the symbol table, a listed acronym as listed, other capitals spelled or kept as a word, any other letters as written.</summary>
    private static string LetterPrefixWords(NormalizationData data, string letters)
    {
        if (data.TryGetSymbol(letters, SymbolContext.BeforeNumber, out var symbol) && letters.Length == 1)
        {
            return symbol;
        }

        if (data.TryGetAcronym(letters, out var listed))
        {
            return listed.Mode == AcronymMode.Word ? letters : listed.Spoken;
        }

        return letters.Length > 1 && WordReadings.IsUpperLetters(letters) ? WordReadings.SpellOrKeep(data, letters) : letters;
    }

    /// <summary>Reads marks alone or glued to letters (<c>™®</c>, <c>Brand™</c>, <c>A™®B</c>): each mark by its symbol-table name, the letters between them as written; <see langword="null"/> when no mark is in the token or another character is.</summary>
    internal static string? MarkNames(NormalizationData data, string text)
    {
        var words = new List<string>();
        var letters = new StringBuilder();
        var marked = false;
        foreach (var c in text)
        {
            if (char.IsAsciiLetter(c))
            {
                letters.Append(c);
                continue;
            }

            if (char.GetUnicodeCategory(c) != UnicodeCategory.OtherSymbol || !data.TryGetSymbol(c.ToString(), SymbolContext.Any, out var name))
            {
                return null;
            }

            if (letters.Length > 0)
            {
                words.Add(letters.ToString());
                letters.Clear();
            }

            words.Add(name);
            marked = true;
        }

        if (letters.Length > 0)
        {
            words.Add(letters.ToString());
        }

        return marked ? string.Join(' ', words) : null;
    }

    /// <summary>Reads capitals, a slash and a version (<c>HTTP/2</c>, <c>HTTP/1.1</c>, <c>OS/2</c>): the capitals spelled or as listed, the version as a number; <see langword="null"/> for any other token.</summary>
    internal static string? ProtocolVersion(NormalizationData data, string text)
    {
        var slash = text.IndexOf('/', StringComparison.Ordinal);
        if (slash < 2 || !WordReadings.IsUpperLetters(text.AsSpan(0, slash)))
        {
            return null;
        }

        var version = text[(slash + 1)..];
        var groups = version.Split('.');
        if (Array.Exists(groups, group => group.Length == 0 || !group.All(char.IsAsciiDigit)))
        {
            return null;
        }

        return WordReadings.SpellOrKeep(data, text[..slash]) + " " + (groups.Length == 1 ? NumericReadings.Value(version) : TechnicalReadings.Version(groups, " point "));
    }

    /// <summary>Reads a hash glued to a word: a hex colour or a directive is "pound", any other word a hashtag (R21).</summary>
    internal static Reading HashReading(CueContext cue, int index, string text)
    {
        var piece = cue[index];
        var rest = text[1..];
        var colour = rest.Length is 3 or 6 && rest.All(char.IsAsciiHexDigit) && (rest.Any(char.IsAsciiDigit) || rest.Distinct().Count() == 1);
        var directive = cue.Data.IsExact(CueGroup.Directive, rest);
        return Reading.Say("I-54", "T-12.1", NormalizationKind.Symbol, piece.Start, piece.Length, HashSpoken(cue, rest, colour, directive));
    }

    /// <summary>Says what a hash and the word glued to it are spoken as: a colour or a directive is "pound", any other word a hashtag.</summary>
    private static string HashSpoken(CueContext cue, string rest, bool colour, bool directive)
    {
        if (colour)
        {
            return "pound " + HexWords(rest);
        }

        if (directive)
        {
            return "pound " + rest;
        }

        return (cue.Data.TryGetSymbol("#", SymbolContext.BeforeWord, out var tag) ? tag : "hashtag") + " " + CodeWords(cue.Data, rest, SeparatorDialect.Code);
    }

    /// <summary>The weekday abbreviations of a forecast day tag and the day each is.</summary>
    private static readonly Dictionary<string, string> TagDays = new(StringComparer.Ordinal)
    {
        ["SUN"] = "Sunday",
        ["MON"] = "Monday",
        ["TUE"] = "Tuesday",
        ["TUES"] = "Tuesday",
        ["WED"] = "Wednesday",
        ["THU"] = "Thursday",
        ["THUR"] = "Thursday",
        ["THURS"] = "Thursday",
        ["FRI"] = "Friday",
        ["SAT"] = "Saturday",
    };

    /// <summary>
    ///     Pre-routing rule T-14.11 (R72): a forecast day tag, a weekday abbreviation in capitals after a period or at the start of a line and before an ellipsis, with an optional
    ///     <c>NIGHT</c> (<c>.THU...</c>, <c>.SAT NIGHT...</c>), is the day name: "Thursday", "Saturday night". The ellipsis stays; the words of the forecast after it are literal (R24).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="reading">The reading, when the piece is a day tag.</param>
    /// <returns><see langword="true"/> when the piece is a day tag.</returns>
    internal static bool TryDayTag(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var piece = cue[index];
        var text = cue.Word(index);
        if (text.Length < 3 || !(text[0] == '.' || char.IsAsciiLetterUpper(text[0])))
        {
            return false;
        }

        var dotted = text[0] == '.';
        if (!TagDays.TryGetValue(dotted ? text[1..] : text, out var day) || (!dotted && !WordFacts.StartsLine(cue, index)))
        {
            return false;
        }

        // The tag ends in an ellipsis, directly or after NIGHT
        if (EllipsisAt(cue.Text, piece.End))
        {
            reading = Reading.Say("I-46", "T-14.11", NormalizationKind.Abbreviation, piece.Start, piece.Length, day);
            return true;
        }

        if (index + 1 < cue.Count && cue.Word(index + 1) == "NIGHT" && EllipsisAt(cue.Text, cue[index + 1].End))
        {
            reading = new Reading("I-46", "T-14.11", 2, [new ReadSpan(piece.Start, piece.Length, day, NormalizationKind.Abbreviation), new ReadSpan(cue[index + 1].Start, cue[index + 1].Length, "night", NormalizationKind.Abbreviation)]);
            return true;
        }

        return false;
    }

    /// <summary>Tells whether at least two periods stand at an offset of a text.</summary>
    private static bool EllipsisAt(string text, int at) =>
        at + 1 < text.Length && text[at] == '.' && text[at + 1] == '.';

    /// <summary>
    ///     Pre-routing rule T-12.8 (R63): a cell boundary of a Markdown table row is a short pause (a comma), a pipe at the edge of a row is silent, and every piece of a
    ///     ruler row (<c>|---|:--:|</c>) is silent, so a pipe is never spoken in a table. The colons of an alignment marker stay as written (no span may cover a colon).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="reading">The reading, when the piece belongs to a table row.</param>
    /// <returns><see langword="true"/> when the piece is a pipe of a table row or a piece of a ruler row.</returns>
    internal static bool TryTableMark(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var text = cue.Text;
        var piece = cue[index];
        if (text[piece.Start] is not ('|' or '-' or ':'))
        {
            return false;
        }

        var first = RowStart(text, piece.Start);
        if (IsRulerRow(text, first))
        {
            reading = RulerReading(text, piece);
            return true;
        }

        return TryCellPipe(text, piece, first, out reading);
    }

    /// <summary>Finds the start of the line of an offset, past its leading white space.</summary>
    private static int RowStart(string text, int at)
    {
        var first = at;
        while (first > 0 && text[first - 1] != '\n')
        {
            first--;
        }

        while (first < at && char.IsWhiteSpace(text[first]))
        {
            first++;
        }

        return first;
    }

    /// <summary>Tells whether a line is a ruler row: it starts and ends with a pipe and holds only pipes, hyphens, alignment colons and white space, with at least one hyphen.</summary>
    private static bool IsRulerRow(string text, int first)
    {
        if (text[first] != '|')
        {
            return false;
        }

        var hyphens = 0;
        var end = first;
        while (end < text.Length && text[end] != '\n' && text[end] is '|' or '-' or ':' or ' ' or '\t' or '\r')
        {
            hyphens += text[end] == '-' ? 1 : 0;
            end++;
        }

        if (end < text.Length && text[end] != '\n')
        {
            return false;
        }

        while (end > first && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        return hyphens > 0 && end - first > 1 && text[end - 1] == '|';
    }

    /// <summary>Reads a pipe of a row of cells: the row starts and ends with a pipe; the pipes at its edges are silent, the others are a pause.</summary>
    private static bool TryCellPipe(string text, Piece piece, int first, out Reading reading)
    {
        reading = default;
        if (piece.Length != 1 || text[piece.Start] != '|' || text[first] != '|')
        {
            return false;
        }

        var last = piece.End;
        while (last < text.Length && text[last] != '\n')
        {
            last++;
        }

        while (last > piece.Start && char.IsWhiteSpace(text[last - 1]))
        {
            last--;
        }

        if (text[last - 1] != '|' || last - first < 3)
        {
            return false;
        }

        reading = piece.Start == first || piece.Start == last - 1
            ? new Reading("I-02", "T-12.8", 1, [new ReadSpan(piece.Start, 1, string.Empty, NormalizationKind.Dropped)])
            : Reading.Say("I-02", "T-12.8", NormalizationKind.Symbol, piece.Start, 1, ",");
        return true;
    }

    /// <summary>Makes the silent reading of a piece of a ruler row: every run of the piece without a colon is dropped; a colon stays as written.</summary>
    private static Reading RulerReading(string text, Piece piece)
    {
        var spans = new List<ReadSpan>();
        var from = piece.Start;
        for (var i = piece.Start; i <= piece.End; i++)
        {
            if (i < piece.End && text[i] != ':')
            {
                continue;
            }

            if (i > from)
            {
                spans.Add(new ReadSpan(from, i - from, string.Empty, NormalizationKind.Dropped));
            }

            from = i + 1;
        }

        return new Reading("I-02", "T-12.8", 1, [.. spans]);
    }

    /// <summary>
    ///     Pre-routing rule T-14.8 (R65): an at sign and a handle is "at" and the handle split at its case changes and digits, underscores, dots and hyphens silent, digits one at
    ///     a time (<c>@j_smith42</c> is "at J smith four two"). An e-mail address has text before its at sign and is another shape.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="reading">The reading, when the piece is a mention.</param>
    /// <returns><see langword="true"/> when the piece is a mention.</returns>
    internal static bool TryMention(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var piece = cue[index];
        var text = cue.Word(index);
        if (text.Length < 2 || text[0] != '@' || !(char.IsAsciiLetter(text[1]) || text[1] == '_'))
        {
            return false;
        }

        var suffix = text.EndsWith("'s", StringComparison.Ordinal) || text.EndsWith("\u2019s", StringComparison.Ordinal) ? text[^2..] : string.Empty;
        var handle = text[1..^suffix.Length];
        if (handle.Length == 0 || !handle.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-') || !handle.Any(char.IsAsciiLetter))
        {
            return false;
        }

        var words = new List<string> { "at" };
        foreach (var part in handle.Split(['_', '.', '-'], StringSplitOptions.RemoveEmptyEntries))
        {
            words.AddRange(MentionParts(cue.Data, part));
        }

        reading = Reading.Say("I-53", "T-14.8", NormalizationKind.Symbol, piece.Start, piece.Length, string.Join(' ', words) + suffix);
        return true;
    }

    /// <summary>Splits a run of a handle at its digits and case changes: a digit run is spelled one digit at a time, a lone letter is the capital letter, a run of capitals is read as an acronym.</summary>
    private static IEnumerable<string> MentionParts(NormalizationData data, string part)
    {
        var i = 0;
        while (i < part.Length)
        {
            var start = i;
            if (char.IsAsciiDigit(part[i]))
            {
                while (i < part.Length && char.IsAsciiDigit(part[i]))
                {
                    i++;
                }

                yield return TechnicalReadings.SpellDigits(part.AsSpan(start, i - start));
                continue;
            }

            // A letter run ends before a digit, before a capital after a lower-case letter, and before the last capital of a capital run followed by lower case (NASAFan)
            i++;
            while (i < part.Length && char.IsAsciiLetter(part[i]))
            {
                var lowerToUpper = char.IsAsciiLetterLower(part[i - 1]) && char.IsAsciiLetterUpper(part[i]);
                var capitalRunEnds = i + 1 < part.Length && char.IsAsciiLetterUpper(part[i - 1]) && char.IsAsciiLetterUpper(part[i]) && char.IsAsciiLetterLower(part[i + 1]);
                if (lowerToUpper || capitalRunEnds)
                {
                    break;
                }

                i++;
            }

            var run = part[start..i];
            yield return MentionRun(data, run);
        }
    }

    /// <summary>Reads one run of letters of a handle: a lone letter is the capital letter, a run of capitals is read as an acronym, any other run by the code dialect (a word stays, an unpronounceable run is spelled).</summary>
    private static string MentionRun(NormalizationData data, string run)
    {
        if (run.Length == 1)
        {
            return run.ToUpperInvariant();
        }

        return WordReadings.IsUpperLetters(run) ? WordReadings.SpellOrKeep(data, run) : CodeWords(data, run, SeparatorDialect.Code);
    }

    /// <summary>The names of shell variables that stay "dollar" and a word (<c>$HOME</c>), never a ticker tag.</summary>
    private static readonly HashSet<string> ShellVariables = new(StringComparer.Ordinal)
    {
        "HOME", "PATH", "USER", "PWD", "SHELL", "TERM", "LANG", "TEMP", "TMP", "TMPDIR", "EDITOR", "DISPLAY", "IFS", "UID", "GID", "HOST", "MAIL", "PS1", "PS2",
    };

    /// <summary>
    ///     Pre-routing rule T-14.9 (R70): a ticker tag, a dollar sign glued to two to five capitals (<c>$AAPL</c>), is the ticker spelled with no "dollar" ("A A P L"). A shell variable
    ///     (<c>$HOME</c>) and a dollar amount are not ticker tags.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="reading">The reading, when the piece is a ticker tag.</param>
    /// <returns><see langword="true"/> when the piece is a ticker tag.</returns>
    internal static bool TryTickerTag(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var piece = cue[index];
        var text = cue.Word(index);
        if (text.Length is < 3 or > 6 || text[0] != '$' || !WordReadings.IsUpperLetters(text.AsSpan(1)) || ShellVariables.Contains(text[1..]))
        {
            return false;
        }

        reading = Reading.Say("I-53", "T-14.9", NormalizationKind.Initialism, piece.Start, piece.Length, Verbalizers.Letters(text.AsSpan(1)));
        return true;
    }

    /// <summary>
    ///     Pre-routing rule T-14.10 (R69): a bare web address (a scheme or <c>www.</c>, then a host) is read as its domain and its path: no scheme, no <c>www</c>, no port, no query and no
    ///     fragment, each <c>/</c> of the path is "slash", each segment is read as the code dialect reads it and a trailing slash is silent
    ///     (<c>https://www.github.com/org/repo?tab=1</c> is "github dot com slash org slash repo"). The rest of the address is dropped; a colon, comma or semicolon of it cannot be covered by a span
    ///     (A5') and stays as written.
    /// </summary>
    /// <param name="data">The word lists.</param>
    /// <param name="piece">The piece, a <see cref="PieceShape.Url"/>.</param>
    /// <param name="address">The address as written.</param>
    /// <returns>The reading, or <see langword="null"/> when the address has no host with a dot.</returns>
    internal static Reading? UrlDomainReading(NormalizationData data, Piece piece, string address)
    {
        var from = 0;
        var scheme = address.IndexOf("://", StringComparison.Ordinal);
        if (scheme > 0)
        {
            from = scheme + 3;
        }

        var end = address.AsSpan(from).IndexOfAny("/?#\\");
        end = end < 0 ? address.Length : from + end;
        if (end <= from)
        {
            return null;
        }

        // The path runs from the end of the host to a query or fragment; slashes that end it are silent
        var pathStart = end;
        var queryAt = address.AsSpan(pathStart).IndexOfAny("?#");
        var pathEnd = queryAt < 0 ? address.Length : pathStart + queryAt;
        while (pathEnd > pathStart && address[pathEnd - 1] is '/' or '\\')
        {
            pathEnd--;
        }

        var login = address.LastIndexOf('@', end - 1, end - from);
        if (login >= 0)
        {
            // A user name or password with a character that no span may cover is left to the code dialect
            if (address.AsSpan(from, login - from).IndexOfAny(":,;") >= 0)
            {
                return null;
            }

            from = login + 1;
        }

        var spanEnd = end;
        var hasPort = false;
        var port = address.LastIndexOf(':', end - 1, end - from);
        if (port > from && address.AsSpan(port + 1, end - port - 1).ToString().All(char.IsAsciiDigit))
        {
            // A port after a digit is covered with its host (the colon sits between digits); after a letter its colon stays as written
            spanEnd = char.IsAsciiDigit(address[port - 1]) ? end : port;
            end = port;
            hasPort = true;
        }

        if (end - from > 4 && address.AsSpan(from, 4).Equals("www.", StringComparison.OrdinalIgnoreCase))
        {
            from += 4;
        }

        var host = address.AsSpan(from, end - from).ToString();
        if (host.Length == 0 || !host.Contains('.', StringComparison.Ordinal) || !host.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-') || host.EndsWith('.') || host.StartsWith('.'))
        {
            return null;
        }

        var spans = new List<ReadSpan>();
        DropRuns(address, piece.Start, 0, from, spans);
        if (!hasPort)
        {
            // The domain and the path in one span, read part by part: "github dot com slash org slash repo"
            var text = address.AsSpan(from, pathEnd - from).ToString();
            spans.Add(new ReadSpan(piece.Start + from, pathEnd - from, CodeWords(data, text, SeparatorDialect.Url), NormalizationKind.Symbol));
        }
        else
        {
            spans.Add(new ReadSpan(piece.Start + from, spanEnd - from, CodeWords(data, host, SeparatorDialect.Url), NormalizationKind.Symbol));
            DropRuns(address, piece.Start, spanEnd, pathStart, spans);
            if (pathEnd > pathStart)
            {
                spans.Add(new ReadSpan(piece.Start + pathStart, pathEnd - pathStart, CodeWords(data, address.AsSpan(pathStart, pathEnd - pathStart).ToString(), SeparatorDialect.Url), NormalizationKind.Symbol));
            }
        }

        DropRuns(address, piece.Start, Math.Max(pathEnd, spanEnd), address.Length, spans);
        return new Reading("I-16", "T-14.10", 1, [.. spans]);
    }

    /// <summary>Adds a dropped span for each run of a part of a token that holds no character a span may not cover.</summary>
    private static void DropRuns(string token, int offset, int from, int to, List<ReadSpan> spans)
    {
        var start = from;
        for (var i = from; i <= to; i++)
        {
            if (i < to && !ChunkSafety.IsBarrier(token, i))
            {
                continue;
            }

            if (i > start)
            {
                spans.Add(new ReadSpan(offset + start, i - start, string.Empty, NormalizationKind.Dropped));
            }

            start = i + 1;
        }
    }
}
