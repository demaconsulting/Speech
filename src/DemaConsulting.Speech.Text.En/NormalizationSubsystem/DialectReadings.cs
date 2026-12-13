using System.Collections.Frozen;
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
    /// <summary>The tens of a written compound number (<c>twenty-five</c>), whose hyphen is silent (R44).</summary>
    private static readonly FrozenSet<string> TensWords = new[] { "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The units of a written compound number.</summary>
    private static readonly FrozenSet<string> OnesWords = new[] { "one", "two", "three", "four", "five", "six", "seven", "eight", "nine" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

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

        var parts = text.Split('-');
        var n = parts.Length;
        var spoken = new string?[n];
        var number = new bool[n];
        for (var i = 0; i < n; i++)
        {
            spoken[i] = ReadPart(cue, parts, i, out number[i]);
        }

        // A dangling hyphen (pre-), a hyphen between two capital groups (T-SQL, E-THEMIS) and a kebab id are silent
        if (parts[n - 1].Length == 0)
        {
            spoken[n - 1] = string.Empty;
        }

        var kebab = n >= 4 && Array.TrueForAll(parts, part => part.Length > 1 && part.All(char.IsAsciiLetterLower));
        var numberWords = n == 2 && TensWords.Contains(parts[0]) && OnesWords.Contains(parts[1]);

        // A number that leads a chain of lower-case words (12-year-old, 5-and-a-half) is spoken with every hyphen silent
        var numberLed = n >= 3 && number[0] && parts.Skip(1).All(part => part.Length > 0 && part.All(char.IsAsciiLetterLower));
        for (var i = 0; i < n; i++)
        {
            if (kebab || numberWords || numberLed || (i + 1 < n && WordReadings.IsUpperLetters(parts[i]) && WordReadings.IsUpperLetters(parts[i + 1])))
            {
                spoken[i] ??= parts[i];
                spoken[Math.Min(i + 1, n - 1)] ??= parts[Math.Min(i + 1, n - 1)];
            }
        }

        if (Array.TrueForAll(spoken, word => word is null))
        {
            return Reading.Leave("I-57", "T-11.6");
        }

        return HyphenSpans(piece, parts, spoken, number);
    }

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

        // A plural of a listed name (PhDs)
        if (word.Length > 3 && word[^1] == 's' && data.TryGetMixedCase(word[..^1], out var singular) && singular != word[..^1])
        {
            return (singular + "s", "T-18.1");
        }

        var pieces = new List<string>();
        var spelled = false;
        var known = false;
        for (var i = 0; i < word.Length; i++)
        {
            var boundary = i > 0 && char.IsAsciiLetterUpper(word[i])
                && (char.IsAsciiLetterLower(word[i - 1]) || (char.IsAsciiLetterUpper(word[i - 1]) && i + 1 < word.Length && char.IsAsciiLetterLower(word[i + 1])));
            if (boundary || pieces.Count == 0)
            {
                pieces.Add(string.Empty);
            }

            pieces[^1] += word[i];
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
    /// <returns>The spoken words.</returns>
    internal static string CodeWords(NormalizationData data, string text, SeparatorDialect dialect)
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
                words.Add(letters ? RunWords(data, run, start > 0 && text[start - 1] == '.', text.AsSpan(i).StartsWith("://", StringComparison.Ordinal)) : DigitRun(run));
            }
            else if (c == '%' && i + 2 < text.Length && char.IsAsciiHexDigit(text[i + 1]) && char.IsAsciiHexDigit(text[i + 2]))
            {
                words.Add("percent " + HexWords(text.Substring(i + 1, 2)));
                i += 3;
            }
            else if (c == '(' && (i + 1 == text.Length || text[i + 1] == ')'))
            {
                // Empty call parentheses are silent; a chunk that ends in ( has had its ) split off as a piece of its own
                i += i + 1 == text.Length ? 1 : 2;
            }
            else if (c == '-' && i + 1 < text.Length && text[i + 1] == '>')
            {
                words.Add("arrow");
                i += 2;
            }
            else
            {
                var name = Verbalizers.Separator(c, dialect, data);
                if (name is not null)
                {
                    words.Add(name);
                }

                i++;
            }
        }

        return string.Join(' ', words);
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
            PieceShape.Digits when rest.Length > 2 && prefix == "#" => DecisionTable.IdentifierDigits(rest, afterLetterCode: false).Words,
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

        return spans.Count == 0 ? Reading.Leave("I-57", "T-11.6") : new Reading("I-57", dashed ? "T-11.1" : "T-11.5", 1, [.. spans]);
    }

    /// <summary>Reads one part of a hyphenated token; <paramref name="number"/> tells whether the part starts a number (digits, or a Roman numeral read as a number); <see langword="null"/> when the part stays.</summary>
    private static string? ReadPart(CueContext cue, string[] parts, int i, out bool number)
    {
        var part = parts[i];
        var before = i > 0 ? parts[i - 1] : string.Empty;
        var after = i + 1 < parts.Length ? parts[i + 1] : string.Empty;
        number = part.Length > 0 && char.IsAsciiDigit(part[0]);
        if (part.Length == 0)
        {
            return null;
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

            // A plain count before a word (2000-seat) is a number; a group after a code or another group is an identifier
            return before.Length == 0 && after.Length > 0 && char.IsAsciiLetter(after[0]) ? NumericReadings.Value(part) : DigitRun(part);
        }

        if (number && TryNumberPart(part, out var words))
        {
            return words;
        }

        if (part.All(char.IsAsciiLetter))
        {
            var afterDigits = before.Length > 0 && before.All(char.IsAsciiDigit);
            var numeral = WordReadings.TryRoman(part, out var value)
                && (part.Length > 2 || (part.Length == 1 ? part[0] is 'I' or 'V' or 'X' or 'i' or 'v' or 'x' : part.AsSpan().IndexOfAny("CDMcdm") < 0))
                && ((afterDigits && WordReadings.IsUpperLetters(part)) || WordReadings.IsUpperLetters(before))
                && (afterDigits || before.All(char.IsAsciiLetter))
                && before.Length > 0
                && !(afterDigits && (part.Length == 1 || part.Equals("XL", StringComparison.OrdinalIgnoreCase)));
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

        return cue.Data.TryGetNameToken(part, out var token) ? token.Spoken : WordReadings.LetterDigitWords(cue.Data, part, capitalizeLone: true);
    }

    /// <summary>Tells whether a word is a time-zone code (<c>UTC</c>, <c>EST</c>).</summary>
    private static bool IsZoneCode(CueContext cue, string code) => cue.Data.TryGetZone(code, out var zone) && zone.Kind == ZoneKind.Zone;

    /// <summary>
    ///     Reads a part of letters that is no numeral: capitals spelled or as listed, a lone lower-case letter after a digit group a capital
    ///     (<c>033-a</c>), a listed initialism that is spelled in every case spelled (<c>speech-cli</c>), any other part as written.
    /// </summary>
    private static string? LetterPartWords(CueContext cue, string part, string before, bool last)
    {
        if (WordReadings.IsUpperLetters(part))
        {
            return WordReadings.SpellRun(cue.Data, part);
        }

        if (part.Length == 1)
        {
            return last && before.Length > 0 && char.IsAsciiDigit(before[^1]) ? part.ToUpperInvariant() : null;
        }

        return cue.Data.TryGetAcronym(part, out var listed) && listed is { AnyCase: true, Mode: AcronymMode.Letters } ? listed.Spoken : null;
    }

    /// <summary>Reads a number with thousands commas, a decimal point or an ordinal suffix that starts a hyphenated part (<c>1,500</c>, <c>2.5</c>, <c>4th</c>).</summary>
    private static bool TryNumberPart(string part, out string words)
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
        else if (suffix.Length == 2 && number.All(char.IsAsciiDigit) && suffix.ToLowerInvariant() is "st" or "nd" or "rd" or "th")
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
            return (piece.ToLowerInvariant(), "T-18.3");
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

    /// <summary>Reads a run of letters of a code-like token; <paramref name="afterDot"/> makes it a file extension, <paramref name="scheme"/> the scheme of a web address.</summary>
    private static string RunWords(NormalizationData data, string run, bool afterDot, bool scheme)
    {
        if (scheme)
        {
            return Verbalizers.Letters(run);
        }

        if (data.TryGetCodeWord(run, out var code) && (afterDot || code.Kind == CodeWordKind.Word))
        {
            // A word that is only the written word in capitals (EXAMPLE.COM) stays as written
            return code.Spoken.Equals(run, StringComparison.OrdinalIgnoreCase) ? run : code.Spoken;
        }

        if (run.Length is >= 2 and <= 4 && run.All(char.IsAsciiLetterLower) && run.AsSpan().IndexOfAny("aeiouy") < 0)
        {
            return Verbalizers.Letters(run);
        }

        if (WordReadings.IsUpperLetters(run))
        {
            return run.Length > 1 ? WordReadings.SpellRun(data, run) ?? run : run;
        }

        var camel = run.Skip(1).Any(char.IsAsciiLetterUpper);
        return camel ? CamelWords(data, run)?.Spoken ?? run : run;
    }

    /// <summary>Reads a run of digits of a code-like token: one or two digits as a number, more as an identifier.</summary>
    private static string DigitRun(string run) =>
        run.Length <= 2 ? TechnicalReadings.DashedComponent(run) : DecisionTable.IdentifierDigits(run, afterLetterCode: false).Words;
}
