using System.Text;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The readings of technical digit groups that the decision table calls (ideas I-19 to I-22): versions, IP addresses, phone
///     numbers and the groups of a dashed identifier. Each reading takes the digit groups of a piece as strings and returns the
///     spoken words; whether a piece is one of these is decided by the rules, never here. Stateless and thread-safe.
/// </summary>
internal static class TechnicalReadings
{
    /// <summary>The number of digits one call of <see cref="Verbalizers.Digits"/> reads.</summary>
    private const int DigitsPerChunk = 64;

    /// <summary>The separators between the digit groups of a dashed or dotted piece of a phone number.</summary>
    private static readonly char[] PhoneSeparators = ['-', '.', '\u2013'];

    /// <summary>The digits of the three groups of a North American number after the optional 1.</summary>
    private static readonly int[] NorthAmericanShape = [3, 3, 4];

    /// <summary>
    ///     Reads digits one at a time with the zero rule (I-60), in chunks of 64 digits so a number of any length is read.
    /// </summary>
    /// <param name="digits">One or more ASCII digits.</param>
    /// <returns>The words.</returns>
    internal static string SpellDigits(ReadOnlySpan<char> digits)
    {
        if (digits.Length <= DigitsPerChunk)
        {
            return Verbalizers.Digits(digits);
        }

        var words = new StringBuilder();
        for (var start = 0; start < digits.Length; start += DigitsPerChunk)
        {
            if (start > 0)
            {
                words.Append(' ');
            }

            words.Append(Verbalizers.Digits(digits.Slice(start, Math.Min(DigitsPerChunk, digits.Length - start))));
        }

        return words.ToString();
    }

    /// <summary>
    ///     Reads one digit group of a dashed identifier or range of rules T-04.2 and T-04.7: one or two digits as a number (a leading
    ///     zero one by one), three or more as identifier digits (T-02).
    /// </summary>
    /// <param name="group">The digits of the group.</param>
    /// <returns>The words.</returns>
    internal static string DashedComponent(ReadOnlySpan<char> group) =>
        group.Length <= 2 ? SmallGroup(group) : IdentifierDigits(group, afterLetterCode: false).Words;

    /// <summary>
    ///     Reads one digit group of a designation (<c>SCP-5001</c>, <c>ISO 9001</c>): like <see cref="DashedComponent"/>, except that the group
    ///     is read by <see cref="DesignationDigits"/> (T-02.5, R55).
    /// </summary>
    /// <param name="group">The digits of the group.</param>
    /// <returns>The words.</returns>
    internal static string DesignationComponent(ReadOnlySpan<char> group) =>
        group.Length <= 2 ? SmallGroup(group) : DesignationDigits(group).Words;

    /// <summary>
    ///     Reads digit groups as an identifier (I-22): each group by <see cref="DashedComponent"/>, the connector between them.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <param name="connector">The words between the groups, with their spaces; <c> dash </c> for dashed groups.</param>
    /// <returns>The words.</returns>
    internal static string DashedGroups(string[] groups, string connector = " dash ") =>
        string.Join(connector, groups.Select(group => DashedComponent(group)));

    /// <summary>
    ///     Reads 3 or more digits as an identifier (T-02, I-60, I-61): after a letter code digit by digit, a digit and a pair, N hundred or N thousand, pairs, digit by digit.
    /// </summary>
    /// <param name="digits">Three or more ASCII digits.</param>
    /// <param name="afterLetterCode">Whether a letter code directly precedes the digits (<c>SCP-2000</c>); only the hyphenated pieces know, so no rule of T-01 to T-04 passes true.</param>
    /// <returns>The words, and the rule that decided (T-02.1 to T-02.4 or <c>T-02.default</c>).</returns>
    internal static (string Words, string Rule) IdentifierDigits(ReadOnlySpan<char> digits, bool afterLetterCode)
    {
        // T-02.1 After a letter code and 4 or more digits: digit by digit (I-60)
        if (afterLetterCode && digits.Length >= 4)
        {
            return (SpellDigits(digits), "T-02.1");
        }

        // T-02.2 Exactly 3 digits, not a round hundred: a digit and a pair; a round hundred is its cardinal (I-61). A leading zero reads digit by digit (T-02.default)
        if (digits.Length == 3 && digits[0] != '0')
        {
            return (Verbalizers.Grouped(digits), "T-02.2");
        }

        // T-02.3 Exactly 4 digits that are a round hundred "N hundred" or an exact thousand "N thousand" (I-61)
        if (digits.Length == 4 && digits[0] != '0' && digits[2..].SequenceEqual("00"))
        {
            return (Verbalizers.Grouped(digits), "T-02.3");
        }

        // T-02.4 Exactly 4 digits: pairs when neither starts with 0 and they say no more syllables than the digits (I-61); otherwise digit by digit
        if (digits.Length == 4)
        {
            var spoken = Verbalizers.FourDigitIdentifier(digits);
            return (spoken, spoken == Verbalizers.Digits(digits) ? "T-02.default" : "T-02.4");
        }

        // T-02.default Digit by digit with the zero rule (I-60)
        return (SpellDigits(digits), "T-02.default");
    }

    /// <summary>
    ///     Reads 3 or more digits of an issue or pull request number in pairs (R64): a digit and pairs, a pair with a zero first as "oh" and the digit
    ///     (<c>3617</c> is "thirty six seventeen", <c>3607</c> "thirty six oh seven", <c>361</c> "three sixty one", <c>36170</c> "three sixty one seventy"); a round
    ///     hundred or thousand keeps its cardinal (<c>3600</c>, T-02.3) and a number with a leading zero is read digit by digit.
    /// </summary>
    /// <param name="digits">Three or more ASCII digits.</param>
    /// <returns>The words.</returns>
    internal static string PairedDigits(ReadOnlySpan<char> digits)
    {
        if (digits.Length < 3 || digits[0] == '0')
        {
            return SpellDigits(digits);
        }

        if (digits.Length == 3 || (digits.Length == 4 && digits[2..].SequenceEqual("00")))
        {
            return IdentifierDigits(digits, afterLetterCode: false).Words;
        }

        var words = new List<string>();
        var at = 0;
        if (digits.Length % 2 == 1)
        {
            words.Add(Verbalizers.Digits(digits[..1]));
            at = 1;
        }

        for (; at < digits.Length; at += 2)
        {
            var pair = digits.Slice(at, 2);
            if (pair[0] != '0')
            {
                words.Add(Verbalizers.Cardinal(pair));
            }
            else
            {
                words.Add(pair[1] == '0' ? "zero zero" : "oh " + Verbalizers.Digits(pair[1..]));
            }
        }

        return string.Join(' ', words);
    }

    /// <summary>
    ///     Reads 3 or more digits as the number of a code or designation (T-02.5, R55): four digits with no leading zero whose hundreds and tens digits are both 0
    ///     and whose last digit is not (<c>5001</c>, <c>3008</c>) are the cardinal with no "and" (<c>five thousand one</c>); every other number keeps the reading of
    ///     <see cref="IdentifierDigits"/> (an exact thousand is already the cardinal by T-02.3).
    /// </summary>
    /// <param name="digits">Three or more ASCII digits.</param>
    /// <returns>The words, and the rule that decided.</returns>
    internal static (string Words, string Rule) DesignationDigits(ReadOnlySpan<char> digits)
    {
        // T-02.5 Four digits, no leading zero, hundreds and tens digits both 0: the cardinal (R55)
        if (digits.Length == 4 && digits[0] != '0' && digits[1..3].SequenceEqual("00") && digits[3] != '0')
        {
            return (Verbalizers.Cardinal(digits), "T-02.5");
        }

        return IdentifierDigits(digits, afterLetterCode: false);
    }

    /// <summary>
    ///     Reads the digit groups of a familiar pattern (SSN, card number, ISBN) one by one with pauses (I-22, R15).
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns>The words, one comma-separated run per group.</returns>
    internal static string PausedGroups(string[] groups) => string.Join(", ", groups.Select(group => SpellDigits(group)));

    /// <summary>
    ///     Tells whether dashed groups are an ISBN: four or more groups of ten digits, or thirteen digits starting 978 or 979.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns><see langword="true"/> for an ISBN-10 or ISBN-13 shape.</returns>
    internal static bool IsIsbn(string[] groups)
    {
        var total = groups.Sum(group => group.Length);
        return groups.Length >= 4 && (total == 10 || (total == 13 && (groups[0] is "978" or "979")));
    }

    /// <summary>
    ///     Gets the shape of digit groups: the length of each group as one digit, 9 for nine or more.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns>For example <c>334</c> for a 3-3-4 group.</returns>
    internal static string ShapeOf(string[] groups) =>
        new(groups.Select(group => (char)('0' + Math.Min(group.Length, 9))).ToArray());

    /// <summary>
    ///     Tells whether digit groups have a phone number shape (T-04.3): 3-4, 3-3-4 or 1-3-3-4, or three or more groups of at most
    ///     four digits after a plus sign.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <param name="prefix">The sign glued before the first group, or <c>'\0'</c>.</param>
    /// <returns><see langword="true"/> for a phone shape; a group longer than four digits or any other count is none.</returns>
    internal static bool IsPhoneShape(string[] groups, char prefix)
    {
        if (prefix == '+')
        {
            return groups.Length >= 3 && Array.TrueForAll(groups, group => group.Length is >= 1 and <= 4);
        }

        return prefix == '\0' && ShapeOf(groups) is "34" or "334" or "1334";
    }

    /// <summary>
    ///     Reads a phone number (I-21): groups of digits with pauses, "plus" before a country code, a listed toll-free
    ///     code (<c>1-800</c>) as listed, a single zero at the start of a group as "oh" (Q23).
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <param name="plus">Whether a plus sign starts the number.</param>
    /// <param name="data">The word lists (the listed service codes).</param>
    /// <returns>The words.</returns>
    internal static string Phone(string[] groups, bool plus, NormalizationData data) =>
        (plus ? "plus " : string.Empty) + string.Join(", ", PhoneSegments(groups, data));

    /// <summary>
    ///     Reads the groups of a phone number one spoken segment each (I-21): a listed toll-free code (<c>1-800</c>) is one segment for
    ///     its two groups, any other group is its digits with a single zero at the start as "oh".
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <param name="data">The word lists (the listed service codes).</param>
    /// <returns>The segments, in order.</returns>
    internal static List<string> PhoneSegments(string[] groups, NormalizationData data)
    {
        var words = new List<string>();
        var first = 0;
        if (groups.Length > 2 && data.TryGetIdiom(groups[0] + "-" + groups[1], out var service) && service.Kind == IdiomKind.Service)
        {
            words.Add(service.Spoken);
            first = 2;
        }

        words.AddRange(groups.Skip(first).Select(group => Verbalizers.Digits(group, leadingZeroIsOh: true)));
        return words;
    }

    /// <summary>
    ///     Reads a phone number written as several pieces (I-21, Q23): <c>+1 234 567 8901</c>, <c>1 800-555-0147</c> and <c>(234) 567 8901</c>,
    ///     one span per whitespace-free chunk with the pauses at the chunk ends. The decision table calls it for a digit piece and group T-12
    ///     for an opening bracket; a text that is no phone number is left to the caller.
    /// </summary>
    /// <param name="cue">The context of the pass. Must not be null.</param>
    /// <param name="index">The index of the first piece: a digit piece, a plus-signed digit piece or an opening bracket.</param>
    /// <param name="reading">The reading over the pieces of the number, when there is one.</param>
    /// <returns><see langword="true"/> for a North American number (an optional 1, then 3, 3 and 4 digits) or a plus-signed number of three or more groups.</returns>
    internal static bool TryPhone(CueContext cue, int index, out Reading reading)
    {
        ArgumentNullException.ThrowIfNull(cue);
        reading = default;
        var groups = new List<string>();
        var chunks = new List<(int Start, int End, int Count)>();
        var plus = cue[index].PrefixLength == 1 && cue.Text[cue[index].Start] == '+';
        var last = index;
        var progress = PhoneProgress.Partial;
        for (var i = index; i < cue.Count && progress == PhoneProgress.Partial; i++)
        {
            var found = PhoneGroups(cue, i, plus && i == index);
            if (found is null)
            {
                break;
            }

            // A piece that touches the one before it belongs to the same chunk of the written number
            var piece = cue[i];
            if (i > index && cue.TouchesNext(i - 1))
            {
                chunks[^1] = (chunks[^1].Start, piece.End, chunks[^1].Count + found.Length);
            }
            else
            {
                chunks.Add((piece.Start, piece.End, found.Length));
            }

            groups.AddRange(found);
            last = i;
            progress = PhoneState(groups, plus);
        }

        var open = progress == PhoneProgress.Partial && plus && groups.Count >= 3 && (groups.Exists(group => group.Length >= 3) || groups.Sum(group => group.Length) >= 10);
        if (progress != PhoneProgress.Complete && !open)
        {
            return false;
        }

        var segments = PhoneSegments([.. groups], cue.Data);
        var merged = groups.Count - segments.Count;
        var spans = new ReadSpan[chunks.Count];
        var written = 0;
        var spoken = 0;
        for (var c = 0; c < chunks.Count; c++)
        {
            written += chunks[c].Count;
            var through = written == 0 ? -1 : Math.Max(0, written - 1 - merged);
            var words = (plus && c == 0 ? "plus " : string.Empty) + string.Join(", ", segments.Skip(spoken).Take(Math.Max(0, through - spoken + 1)));
            spoken = Math.Max(spoken, through + 1);
            words += c < chunks.Count - 1 ? "," : string.Empty;
            spans[c] = new ReadSpan(chunks[c].Start, chunks[c].End - chunks[c].Start, words, words.Length == 0 ? NormalizationKind.Dropped : NormalizationKind.Number);
        }

        reading = new Reading("I-21", "T-04.3", last - index + 1, spans);
        return true;
    }

    /// <summary>
    ///     Reads a vanity number (I-21): a toll-free code (800, 833, 844, 855, 866, 877, 888) and letter words glued with dashes, <c>800-FLOWERS</c> "eight hundred flowers", <c>1-800-GOT-JUNK</c> "one eight hundred got junk"; a number of any other three digits joined to letters is a code (R56).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the mixed piece.</param>
    /// <param name="reading">The reading, when the piece is such a number.</param>
    /// <returns><see langword="true"/> for a toll-free code, or 1 and a toll-free code, then one or more groups of letters.</returns>
    internal static bool TryVanity(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var parts = cue.Word(index).Split('-');
        var lead = parts.Length > 1 && parts[0] == "1" ? 1 : 0;
        if (cue[index].PrefixLength > 0 || parts.Length < lead + 2 || parts[lead] is not ("800" or "833" or "844" or "855" or "866" or "877" or "888")
            || !parts.Skip(lead + 1).All(part => part.Length > 0 && char.IsAsciiLetterUpper(part[0]) && part.All(char.IsAsciiLetter)))
        {
            return false;
        }

        var code = IdentifierDigits(parts[lead], afterLetterCode: false).Words;
        if (lead == 1)
        {
            code = cue.Data.TryGetIdiom("1-" + parts[1], out var service) && service.Kind == IdiomKind.Service ? service.Spoken : "one " + code;
        }

        reading = Reading.Say("I-21", "T-04.3", NormalizationKind.Number, cue[index].Start, cue[index].Length, code + " " + string.Join(' ', parts.Skip(lead + 1).Select(VanityWord)));
        return true;
    }

    /// <summary>Gets the spoken form of a letter group of a vanity number: capitals of a word (<c>FLOWERS</c>) are said as the lower-case word, a lone letter or a capitalized word (<c>033-D</c>, <c>033-Safe</c>) as written.</summary>
    private static string VanityWord(string part) =>
        part.Length > 1 && WordReadings.IsUpperLetters(part) ? part.ToLowerInvariant() : part;

    /// <summary>
    ///     Reads a phone number written as one chunk with a bracketed area code (I-21): <c>(234)-567-8901</c>, <c>(234)567-8901</c>, <c>1-(234)-567-8901</c>,
    ///     from the piece or from the opening bracket before it.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the mixed piece or of the opening bracket touching it.</param>
    /// <param name="reading">The reading, when the text is such a number.</param>
    /// <returns><see langword="true"/> for an optional 1, a bracketed area code and the groups of 3 and 4 digits.</returns>
    internal static bool TryBracketedPhone(CueContext cue, int index, out Reading reading)
    {
        reading = default;
        var open = cue[index].Shape == PieceShape.Punct && index + 1 < cue.Count && cue.TouchesNext(index);
        var last = open ? index + 1 : index;
        if (cue[last].Shape != PieceShape.Mixed)
        {
            return false;
        }

        var rest = (open ? "(" + cue.Word(last) : cue.Word(last)).AsSpan();
        var country = rest.StartsWith("1-", StringComparison.Ordinal);
        rest = country ? rest[2..] : rest;
        if (rest.Length < 13 || rest[0] != '(' || rest[4] != ')')
        {
            return false;
        }

        var area = rest[1..4];
        rest = rest[5..];
        rest = rest[0] == '-' ? rest[1..] : rest;
        if (rest.Length != 8 || rest[3] != '-' || area.IndexOfAnyExceptInRange('0', '9') >= 0 || rest[..3].IndexOfAnyExceptInRange('0', '9') >= 0 || rest[4..].IndexOfAnyExceptInRange('0', '9') >= 0)
        {
            return false;
        }

        var tail = new[] { area.ToString(), rest[..3].ToString(), rest[4..].ToString() };
        var groups = country ? new[] { "1" }.Concat(tail).ToArray() : tail;
        var start = cue[index].Start;
        reading = Reading.Say("I-21", "T-04.3", NormalizationKind.Number, start, cue[last].End - start, Phone(groups, plus: false, cue.Data), last - index + 1);
        return true;
    }

    /// <summary>Where a phone number stands after some of its groups.</summary>
    private enum PhoneProgress
    {
        /// <summary>The groups so far cannot make a phone number.</summary>
        Invalid,

        /// <summary>The groups so far may be the start of one.</summary>
        Partial,

        /// <summary>The groups are a complete number.</summary>
        Complete,
    }

    /// <summary>
    ///     Reads the digit groups one piece of a phone number brings.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="allowPlus">Whether a plus sign may be glued before the digits (the first piece).</param>
    /// <returns>The groups (none for a round bracket), or <see langword="null"/> when the piece cannot be part of a phone number.</returns>
    private static string[]? PhoneGroups(CueContext cue, int index, bool allowPlus)
    {
        var piece = cue[index];
        var text = cue.Word(index);
        switch (piece.Shape)
        {
            case PieceShape.Punct:
                return IsNumberBracket(cue, index, text) ? Array.Empty<string>() : null;
            case PieceShape.Digits when piece.PrefixLength == 0 || (allowPlus && piece.PrefixLength == 1):
                return text.Length - piece.PrefixLength <= 6 ? new[] { text[piece.PrefixLength..] } : null;
            case PieceShape.Dashed or PieceShape.Dotted when piece.PrefixLength == 0:
                var groups = text.Split(PhoneSeparators);
                return Array.TrueForAll(groups, group => group.Length is >= 1 and <= 4) ? groups : null;
            default:
                return null;
        }
    }

    /// <summary>
    ///     Tells whether a round bracket belongs to a phone number: an opening bracket before a digit piece, a closing bracket after the digits an opening bracket two pieces before it encloses (<c>(234) 567-8901</c>, not <c>(+44 20 7946 0958)</c> or <c>0958 (UK)</c>).
    /// </summary>
    private static bool IsNumberBracket(CueContext cue, int index, string text) =>
        text switch
        {
            "(" => index + 1 < cue.Count && cue[index + 1].Shape == PieceShape.Digits,
            ")" => index >= 2 && cue.Word(index - 2) == "(",
            _ => false,
        };

    /// <summary>
    ///     Judges the groups of a phone number read so far.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <param name="plus">Whether a plus sign starts the number.</param>
    /// <returns>Complete for 1 (optional), 3, 3 and 4 digits; Partial for a prefix of that shape, or for any plus-signed groups of up to 15 digits; otherwise Invalid.</returns>
    private static PhoneProgress PhoneState(List<string> groups, bool plus)
    {
        if (groups.Count == 0)
        {
            return PhoneProgress.Partial;
        }

        var lead = groups[0] == "1" ? 1 : 0;
        var shaped = groups.Count - lead <= 3;
        for (var k = 0; shaped && k < groups.Count - lead; k++)
        {
            shaped = groups[lead + k].Length == NorthAmericanShape[k];
        }

        if (shaped)
        {
            return groups.Count == lead + 3 ? PhoneProgress.Complete : PhoneProgress.Partial;
        }

        return plus && groups.Sum(group => group.Length) <= 15 ? PhoneProgress.Partial : PhoneProgress.Invalid;
    }

    /// <summary>
    ///     Reads the groups of a version or section number (I-19, I-39): each group by <see cref="VersionComponent"/>.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <param name="separator">The words between the groups, with their spaces (<c> point </c>).</param>
    /// <returns>The words.</returns>
    internal static string Version(string[] groups, string separator) =>
        string.Join(separator, groups.Select(group => VersionComponent(group)));

    /// <summary>
    ///     Reads the octets of an IP address (I-20): one or two digits as a number, a round hundred as a number, other three digits
    ///     one by one, any longer group as a version component; "dot" between them.
    /// </summary>
    /// <param name="groups">The digit groups.</param>
    /// <returns>The words.</returns>
    internal static string IpAddress(string[] groups) => string.Join(" dot ", groups.Select(group => Octet(group)));

    /// <summary>
    ///     Reads one group of a version: one or two digits as a number, three digits a digit and a pair, four digits as a year,
    ///     a group with a leading zero or of five or more digits one by one (I-19).
    /// </summary>
    /// <param name="group">The digits of the group; may be empty (the part before a leading point), which is "zero".</param>
    /// <returns>The words.</returns>
    private static string VersionComponent(ReadOnlySpan<char> group)
    {
        if (group.Length <= 2)
        {
            return SmallGroup(group);
        }

        if (group[0] == '0' || group.Length > 4)
        {
            return SpellDigits(group);
        }

        return group.Length == 4 ? Verbalizers.Year(group) : Verbalizers.Grouped(group);
    }

    /// <summary>
    ///     Reads one octet of an IP address.
    /// </summary>
    /// <param name="group">The digits of the group.</param>
    /// <returns>The words.</returns>
    private static string Octet(ReadOnlySpan<char> group)
    {
        if (group.Length == 3)
        {
            return group[0] != '0' && group[1..].SequenceEqual("00") ? Verbalizers.Cardinal(group) : SpellDigits(group);
        }

        return VersionComponent(group);
    }

    /// <summary>
    ///     Reads a group of at most two digits: a number, or one by one with a leading zero; an empty group is zero.
    /// </summary>
    /// <param name="group">Zero, one or two digits.</param>
    /// <returns>The words.</returns>
    private static string SmallGroup(ReadOnlySpan<char> group)
    {
        if (group.IsEmpty)
        {
            return "zero";
        }

        return group.Length == 2 && group[0] == '0' ? Verbalizers.Digits(group) : Verbalizers.Cardinal(group);
    }

    /// <summary>
    ///     Reads a bare digit group an identifier cue decided (T-01.1): a listed service code after a call cue as listed, otherwise by T-02.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the digit piece.</param>
    /// <returns>The reading.</returns>
    internal static Reading IdentifierReading(CueContext cue, int index)
    {
        var piece = cue[index];
        if (cue.PreviousIs(CueGroup.Phone, index) && cue.Data.TryGetIdiom(cue.Word(index), out var service) && service.Kind == IdiomKind.Service)
        {
            return Reading.Spoken(piece, "I-09", "T-01.1", service.Spoken);
        }

        // The number of a designation is read by T-02.5 (R55); a phone cue, a shortcode, a street number, a citation, a counter or section head and a fixed-format head keep T-02
        var fixedFormat = cue.PreviousIs(CueGroup.Phone, index) || NumericFacts.IsShortcode(cue, index, cue.Previous(index)) || NumericFacts.IsStreetNumber(cue, index)
            || NumericFacts.IsStreetWord(cue, cue.Previous(index)) || NumericFacts.IsCitationNumber(cue, index) || NumericFacts.IsFixedNumberHead(cue, index)
            || cue.PreviousIs(CueGroup.Counter, index) || cue.PreviousIs(CueGroup.Section, index);
        var (words, rule) = fixedFormat ? IdentifierDigits(cue.SpanOf(index), afterLetterCode: false) : DesignationDigits(cue.SpanOf(index));
        var idea = rule is "T-02.1" or "T-02.default" ? "I-60" : "I-61";
        return Reading.Spoken(piece, idea, rule, words);
    }

    /// <summary>
    ///     Reads an IP address with a port (<c>192.168.1.10:8080</c>): the address with "dot", then "colon" and the port as an identifier (I-20).
    /// </summary>
    internal static bool TryAddressWithPort(string body, out string words)
    {
        words = string.Empty;
        var colon = body.IndexOf(':');
        var address = colon > 0 ? body[..colon].Split('.') : Array.Empty<string>();
        var port = colon > 0 ? body[(colon + 1)..] : string.Empty;
        if (address.Length != 4 || port.Length is < 2 or > 5 || !port.All(char.IsAsciiDigit) || !address.All(group => group.Length is >= 1 and <= 3 && group.All(char.IsAsciiDigit)))
        {
            return false;
        }

        words = IpAddress(address) + " colon " + IdentifierDigits(port, afterLetterCode: false).Words;
        return true;
    }
}
