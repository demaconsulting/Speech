namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The shape of a piece of text: what its characters look like, never what they mean.
/// </summary>
/// <remarks>
///     The classifier states shape only. Whether <see cref="Digits"/> is a year, an identifier or a quantity, whether a
///     <see cref="Word"/> is an abbreviation, and whether <see cref="Dotted"/> is a decimal, a version or an IP address
///     is decided by the decision table from the cues around the piece.
/// </remarks>
internal enum PieceShape
{
    /// <summary>One punctuation character split off a chunk: a bracket, a quote or <c>. , ; : ! ?</c>.</summary>
    Punct,

    /// <summary>A symbol or a run of symbols with no letter or digit (<c>&amp;</c>, <c>--</c>, <c>~/</c>, an emoji).</summary>
    Symbol,

    /// <summary>A text emoticon: <c>&lt;3</c>, <c>:)</c>, <c>;-)</c>, <c>:D</c>.</summary>
    Emoticon,

    /// <summary>Letters (and inner apostrophes) in ordinary case: <c>word</c>, <c>Word</c>, <c>don't</c>, a lone capital <c>A</c>.</summary>
    Word,

    /// <summary>Two or more capital letters that are not all Roman numeral letters: <c>FBI</c>, <c>NASA</c>.</summary>
    Capitals,

    /// <summary>Capital letters that are all Roman numeral letters (<c>IVXLCDM</c>), one or more: <c>IV</c>, <c>XL</c>, <c>I</c>.</summary>
    Roman,

    /// <summary>A lower-case letter followed by a capital inside the word: <c>getUserId</c>, <c>iPhone</c>, <c>GitHub</c>.</summary>
    Camel,

    /// <summary>Letters glued to digits that start with a letter: <c>A4</c>, <c>H2O</c>, <c>B12</c>, <c>x123</c>.</summary>
    LetterDigit,

    /// <summary>Groups of one or two letters joined by periods: <c>U.S</c>, <c>p.m</c>, <c>e.g</c>, <c>Ph.D</c>.</summary>
    DottedLetters,

    /// <summary>Letters joined by <c>/</c>, <c>&amp;</c> or <c>;</c>: <c>he/she</c>, <c>TCP/IP</c>, <c>AT&amp;T</c>, <c>TL;DR</c>.</summary>
    Compound,

    /// <summary>Letters and digits joined by hyphens, one letter group at least: <c>well-known</c>, <c>SCP-049</c>, <c>pre-</c>.</summary>
    Hyphenated,

    /// <summary>Digits or capitals followed by an apostrophe and <c>s</c>: <c>1989's</c>, <c>90's</c>, <c>CEO's</c>.</summary>
    ApostropheS,

    /// <summary>One group of digits: <c>5</c>, <c>1066</c>, <c>007</c>.</summary>
    Digits,

    /// <summary>Digits with comma thousands separators and an optional decimal part: <c>1,234</c>, <c>1,234.50</c>.</summary>
    Number,

    /// <summary>Digit groups joined by periods, the first group may be empty: <c>3.14</c>, <c>.5</c>, <c>1.2.3</c>, <c>192.168.0.1</c>, <c>07.12.2026</c>.</summary>
    Dotted,

    /// <summary>Digit groups joined by hyphens or en dashes: <c>9-5</c>, <c>555-1234</c>, <c>2026-12-07</c>.</summary>
    Dashed,

    /// <summary>Digit groups joined by slashes: <c>3/4</c>, <c>07/12/2026</c>, <c>24/7</c>.</summary>
    Slash,

    /// <summary>Digit groups joined by colons: <c>5:30</c>, <c>16:9</c>, <c>01:02:03</c>.</summary>
    Colon,

    /// <summary>Digit groups joined by <c>x</c>, <c>X</c> or <c>×</c>: <c>1920x1080</c>, <c>4x4</c>.</summary>
    Times,

    /// <summary>Digit groups joined by <c>^</c>: <c>10^100</c>, <c>2^10</c>.</summary>
    Power,

    /// <summary>A number with an exponent: <c>3e-4</c>, <c>1e5</c>, <c>1.5e10</c>.</summary>
    Scientific,

    /// <summary>Digit groups with more than one kind of separator, or comma groups that are no thousands: <c>3,14</c>, <c>1.234,5</c>, <c>1,200/1,248</c>.</summary>
    NumericMixed,

    /// <summary>A number and an ordinal suffix: <c>1st</c>, <c>22nd</c>, <c>03rd</c>, <c>4TH</c>.</summary>
    Ordinal,

    /// <summary>A number glued to letters or unit marks: <c>5kg</c>, <c>10K</c>, <c>5pm</c>, <c>3D</c>, <c>100km/h</c>, <c>5°C</c>.</summary>
    DigitsLetters,

    /// <summary>A number glued to a percent sign: <c>50%</c>, <c>-5%</c>.</summary>
    Percent,

    /// <summary>A hexadecimal literal or hash: <c>0xFF</c>, <c>a1b2c3d4e5</c>.</summary>
    Hex,

    /// <summary>A web address: <c>https://example.com/a</c>, <c>www.example.com</c>.</summary>
    Url,

    /// <summary>An e-mail address: <c>name@example.com</c>.</summary>
    Email,

    /// <summary>A dotted name that ends in a word of two or more characters: <c>example.com</c>, <c>settings.json</c>, <c>node.js</c>.</summary>
    Domain,

    /// <summary>A file system path: <c>src/Foo/Bar.cs</c>, <c>~/.bashrc</c>, <c>C:\temp</c>.</summary>
    Path,

    /// <summary>A command-line flag: <c>-v</c>, <c>--no-restore</c>.</summary>
    Flag,

    /// <summary>A hash sign glued to a word: <c>#sunset</c>, <c>#include</c>, <c>#ff8800</c>.</summary>
    Hash,

    /// <summary>A tag or placeholder in angle brackets: <c>&lt;b&gt;</c>, <c>&lt;package-id&gt;</c>, <c>&lt;0-903&gt;</c>.</summary>
    Tag,

    /// <summary>An HTML entity: <c>&amp;amp;</c>, <c>&amp;#39;</c>.</summary>
    Entity,

    /// <summary>Anything else: letters mixed with symbols, underscores, quotes (<c>parse_input</c>, <c>C#</c>, <c>6'2"</c>).</summary>
    Mixed,
}

/// <summary>
///     One piece of the text: a core of one shape with the punctuation around its chunk split off as pieces of their own.
/// </summary>
/// <param name="Start">The UTF-16 offset of the first character, in the original text (the view has the same offsets).</param>
/// <param name="Length">The number of UTF-16 code units; positive.</param>
/// <param name="Shape">What the characters look like.</param>
/// <param name="PrefixLength">
///     The number of leading characters that are a sign, a currency sign, a hash, an approximation sign or a version
///     <c>v</c> glued to a number (<c>$5.50</c> has prefix 1, shape <see cref="PieceShape.Dotted"/>); the shape describes the
///     rest. Zero for a piece with no such prefix.
/// </param>
internal readonly record struct Piece(int Start, int Length, PieceShape Shape, int PrefixLength = 0)
{
    /// <summary>
    ///     Gets the exclusive end offset of the piece.
    /// </summary>
    internal int End => Start + Length;
}

/// <summary>
///     Splits a prepared text into pieces and states the shape of each (stage 2 of the pipeline).
/// </summary>
/// <remarks>
///     <para>
///     The text is cut into whitespace-delimited chunks; each chunk loses its opening brackets and quotes and its trailing
///     punctuation as single-character <see cref="PieceShape.Punct"/> pieces, and what is left is one core piece whose
///     shape is decided by its characters alone (<see cref="PieceShape"/>). A chunk that is an emoticon or an entity is
///     one piece. So a piece never contains whitespace, the pieces are ascending and disjoint, and the characters between
///     two pieces are whitespace; a multi-chunk reading ("May 5, 2024") is a run of consecutive pieces.
///     </para>
///     <para>
///     The classifier reads each character a constant number of times, uses no regular expression and no data table, and
///     allocates only the piece list, so it is linear in the text. Stateless and thread-safe.
///     </para>
/// </remarks>
internal static class SpanClassifier
{
    /// <summary>The number of chunks between two cancellation checks.</summary>
    internal const int CancellationCheckInterval = 256;

    /// <summary>The number of characters of one very long chunk after which the cancellation token is checked again.</summary>
    private const int CharacterCheckInterval = 4096;

    /// <summary>The bits of the separators found between digit groups.</summary>
    [Flags]
    private enum Separators
    {
        /// <summary>No separator.</summary>
        None = 0,

        /// <summary>A period.</summary>
        Dot = 1,

        /// <summary>A comma.</summary>
        Comma = 2,

        /// <summary>A hyphen or an en dash.</summary>
        Dash = 4,

        /// <summary>A slash.</summary>
        Slash = 8,

        /// <summary>A colon.</summary>
        Colon = 16,

        /// <summary>An <c>x</c>, <c>X</c> or <c>×</c>.</summary>
        Times = 32,

        /// <summary>A caret.</summary>
        Power = 64,

        /// <summary>An exponent marker <c>e</c> or <c>E</c> (with an optional sign).</summary>
        Exponent = 128,
    }

    /// <summary>
    ///     Splits a text into pieces.
    /// </summary>
    /// <param name="view">The prepared text (see <see cref="TextPreparer"/>). Must not be null.</param>
    /// <param name="cancellationToken">Checked every <see cref="CancellationCheckInterval"/> chunks.</param>
    /// <returns>The pieces in text order; empty for a text with no non-whitespace character.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="view"/> is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
    internal static List<Piece> Classify(string view, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(view);
        cancellationToken.ThrowIfCancellationRequested();
        var pieces = new List<Piece>();
        var chunks = 0;
        var i = 0;
        while (i < view.Length)
        {
            if (char.IsWhiteSpace(view[i]))
            {
                i++;
                continue;
            }

            // One chunk: the longest run of non-whitespace characters
            var start = i;
            while (i < view.Length && !char.IsWhiteSpace(view[i]))
            {
                i++;
                if (i % CharacterCheckInterval == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }

            if (++chunks % CancellationCheckInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            ClassifyRun(view, start, i, pieces, cancellationToken);
        }

        return pieces;
    }

    /// <summary>
    ///     Splits a chunk at its em dashes (<c>1849—a</c>, <c>4,500—not</c>, <c>FBI—and</c>), each dash a punctuation piece, and at an ellipsis between two words or numbers
    ///     (<c>WINDS...30</c>, <c>TONIGHT...Clear</c>), one symbol piece, so the words and numbers beside them are read alone;
    ///     a dash between two digits (<c>5—10</c>) and the chunk's own first and last character stay in the piece.
    /// </summary>
    /// <param name="view">The text.</param>
    /// <param name="start">The start of the chunk.</param>
    /// <param name="end">The exclusive end of the chunk.</param>
    /// <param name="pieces">Receives the pieces.</param>
    /// <param name="cancellationToken">Checked every <see cref="CharacterCheckInterval"/> characters of the chunk.</param>
    private static void ClassifyRun(string view, int start, int end, List<Piece> pieces, CancellationToken cancellationToken)
    {
        var from = start;
        var at = start;

        // Whether the whole chunk is a web address, e-mail address or tag is decided once, so a chunk of many ellipses stays linear
        var address = view.AsSpan(start, end - start).IndexOf("...", StringComparison.Ordinal) >= 0 && ClassifyAddress(view.AsSpan(start, end - start)) is not null;
        while (at < end - 1)
        {
            if (at % CharacterCheckInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var width = IsEmDashSplit(view, at, from) ? 1 : EllipsisWidth(view, at, from, end, address);
            if (width > 0)
            {
                ClassifyChunk(view, from, at, pieces);
                pieces.Add(new Piece(at, width, view[at] == '.' ? PieceShape.Symbol : PieceShape.Punct));
                from = at + width;
            }

            at = width > 0 ? from : at + 1;
        }

        ClassifyChunk(view, from, end, pieces);
    }

    /// <summary>
    ///     Measures an ellipsis of three or more periods that stands between a letter or digit and a letter or digit inside a chunk that is no web or e-mail address.
    /// </summary>
    /// <param name="view">The text.</param>
    /// <param name="at">The index of a period.</param>
    /// <param name="from">The start of the part of the chunk not yet cut off.</param>
    /// <param name="end">The exclusive end of the chunk.</param>
    /// <param name="address">Whether the whole chunk is a web address, e-mail address or tag, which has no ellipsis cut.</param>
    /// <returns>The number of periods, or 0 when the period starts no such ellipsis.</returns>
    private static int EllipsisWidth(string view, int at, int from, int end, bool address)
    {
        if (view[at] != '.' || at == from || !char.IsAsciiLetterOrDigit(view[at - 1]))
        {
            return 0;
        }

        var run = at;
        while (run < end && view[run] == '.')
        {
            run++;
        }

        var inside = run - at >= 3 && run < end && char.IsAsciiLetterOrDigit(view[run]);
        return inside && !address && !StartsWithWebAddress(view.AsSpan(from, end - from)) ? run - at : 0;
    }

    /// <summary>Tells whether an em dash at an index splits a chunk: it is not at the start of the part not yet cut off and not between two digits (<c>5—10</c>).</summary>
    private static bool IsEmDashSplit(string view, int at, int from) =>
        view[at] == '\u2014' && at > from && !(char.IsAsciiDigit(view[at - 1]) && char.IsAsciiDigit(view[at + 1]));

    /// <summary>Tells whether the part of a chunk after a cut starts a web address (the part is then no place for an ellipsis cut).</summary>
    private static bool StartsWithWebAddress(ReadOnlySpan<char> rest) =>
        rest.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || rest.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        || rest.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase)
        || (rest.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && rest.Length > 4);

    /// <summary>
    ///     Splits one chunk into its leading punctuation, its core and its trailing punctuation.
    /// </summary>
    /// <param name="view">The text.</param>
    /// <param name="start">The start of the chunk.</param>
    /// <param name="end">The exclusive end of the chunk.</param>
    /// <param name="pieces">Receives the pieces.</param>
    private static void ClassifyChunk(string view, int start, int end, List<Piece> pieces)
    {
        var chunk = view.AsSpan(start, end - start);
        if (IsEmoticon(chunk))
        {
            pieces.Add(new Piece(start, chunk.Length, PieceShape.Emoticon));
            return;
        }

        if (IsEntity(chunk))
        {
            pieces.Add(new Piece(start, chunk.Length, PieceShape.Entity));
            return;
        }

        // Peel the punctuation around the core, always leaving at least one character as the core
        var low = start;
        var high = end;
        while (high - low > 1 && IsOpening(view, low))
        {
            pieces.Add(new Piece(low, 1, PieceShape.Punct));
            low++;
        }

        while (high - low > 1 && IsClosing(view, high - 1, low))
        {
            high--;
        }

        var core = view.AsSpan(low, high - low);

        // An emoji run glued to a word, at an edge or inside (great👍, 🎉Party, go😀team), is a piece of its own, so it is silent and the words around it are read alone (R68)
        if (high - low > 1 && !IsEmojiRun(core))
        {
            AddCoreAroundEmoji(view, low, high, pieces);
        }
        else
        {
            AddCore(view, low, high, pieces);
        }

        for (var k = high; k < end; k++)
        {
            pieces.Add(new Piece(k, 1, PieceShape.Punct));
        }
    }

    /// <summary>
    ///     Adds the piece of a core with no emoji in it.
    /// </summary>
    /// <param name="view">The text.</param>
    /// <param name="low">The start of the core.</param>
    /// <param name="high">The exclusive end of the core.</param>
    /// <param name="pieces">Receives the piece.</param>
    private static void AddCore(string view, int low, int high, List<Piece> pieces)
    {
        var core = view.AsSpan(low, high - low);
        var address = ClassifyAddress(core);
        var prefix = address is null ? PrefixLength(core) : 0;
        pieces.Add(new Piece(low, core.Length, address ?? ClassifyCore(core, prefix), prefix));
    }

    /// <summary>
    ///     Adds the pieces of a core that holds emoji next to other characters: each run of emoji runes is a symbol piece and each stretch between the runs is a core of its own.
    /// </summary>
    /// <param name="view">The text.</param>
    /// <param name="low">The start of the core.</param>
    /// <param name="high">The exclusive end of the core.</param>
    /// <param name="pieces">Receives the pieces in text order.</param>
    private static void AddCoreAroundEmoji(string view, int low, int high, List<Piece> pieces)
    {
        var textStart = low;
        var at = low;
        while (at < high)
        {
            var width = RuneWidth(view, at, high);
            if (!IsEmojiRune(RuneAt(view, at, width)))
            {
                at += width;
                continue;
            }

            var runStart = at;
            while (at < high && IsEmojiRune(RuneAt(view, at, RuneWidth(view, at, high))))
            {
                at += RuneWidth(view, at, high);
            }

            if (runStart > textStart)
            {
                AddCore(view, textStart, runStart, pieces);
            }

            pieces.Add(new Piece(runStart, at - runStart, PieceShape.Symbol));
            textStart = at;
        }

        if (textStart < high)
        {
            AddCore(view, textStart, high, pieces);
        }
    }

    /// <summary>Gets the number of characters of the rune at an index: 2 for a surrogate pair inside the range, else 1.</summary>
    private static int RuneWidth(string view, int at, int high) =>
        at + 1 < high && char.IsHighSurrogate(view[at]) && char.IsLowSurrogate(view[at + 1]) ? 2 : 1;

    /// <summary>Gets the code point of the rune at an index.</summary>
    private static int RuneAt(string view, int at, int width) =>
        width == 2 ? char.ConvertToUtf32(view[at], view[at + 1]) : view[at];

    /// <summary>
    ///     Tells whether a character sequence is made only of emoji: pictographs and the joiners, variation selectors, skin tones and tag characters of their sequences.
    /// </summary>
    /// <param name="text">The characters.</param>
    /// <returns><see langword="true"/> when every rune is an emoji rune and at least one is no joiner.</returns>
    private static bool IsEmojiRun(ReadOnlySpan<char> text)
    {
        var any = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (!IsEmojiRune(rune.Value))
            {
                return false;
            }

            any |= !IsEmojiJoiner(rune.Value);
        }

        return any;
    }

    /// <summary>
    ///     Tells whether a code point is an emoji or a part of an emoji sequence: a pictograph of the emoji blocks, a joiner, a variation selector, a skin tone, a key cap or a tag character.
    /// </summary>
    /// <param name="value">The code point.</param>
    /// <returns><see langword="true"/> for an emoji code point.</returns>
    internal static bool IsEmojiRune(int value) =>
        value is >= 0x1F000 and <= 0x1FAFF or >= 0x2600 and <= 0x27BF or 0x2B50 or 0x2B55 or 0x231A or 0x231B or >= 0x23E9 and <= 0x23F3 or >= 0x23F8 and <= 0x23FA || IsEmojiJoiner(value);

    /// <summary>
    ///     Tells whether a code point only joins or modifies an emoji: the zero-width joiner, a variation selector, the key cap mark and a tag character.
    /// </summary>
    /// <param name="value">The code point.</param>
    /// <returns><see langword="true"/> for a joiner or selector.</returns>
    internal static bool IsEmojiJoiner(int value) =>
        value is 0x200D or 0x20E3 or >= 0xFE00 and <= 0xFE0F or >= 0xE0020 and <= 0xE007F;

    /// <summary>
    ///     Tells whether a character at the start of a chunk is an opening bracket or quote that is no part of the core: a bracket, a double quote, or a single quote before a capital (<c>'St. Louis</c>, <c>‘Mr.</c>), where an apostrophe word (<c>'90s</c>, <c>'tis</c>) keeps its mark.
    /// </summary>
    /// <param name="view">The text.</param>
    /// <param name="index">The index of the character.</param>
    /// <returns><see langword="true"/> for an opening mark.</returns>
    private static bool IsOpening(string view, int index) =>
        view[index] is '(' or '[' or '{' or '"' or '\u201C' or '\u00AB' || IsSingleQuoteBeforeCapital(view, index);

    /// <summary>
    ///     Tells whether the character at an index is a single quote directly before a capital letter, which opens a quotation.
    /// </summary>
    /// <param name="view">The text.</param>
    /// <param name="index">The index of the character.</param>
    /// <returns><see langword="true"/> for an opening single quote.</returns>
    private static bool IsSingleQuoteBeforeCapital(string view, int index) =>
        view[index] is '\'' or '\u2018' && index + 1 < view.Length && char.IsAsciiLetterUpper(view[index + 1]);

    /// <summary>
    ///     Tells whether a character of a chunk's end is punctuation that is not part of the core.
    /// </summary>
    /// <param name="view">The text.</param>
    /// <param name="index">The index of the character.</param>
    /// <param name="low">The start of the core; a quote before this index is not looked at.</param>
    /// <returns>
    ///     <see langword="true"/> for a closing bracket, <c>. , ; : ! ? …</c> and a closing quote; a quote directly after a
    ///     digit is a foot or inch mark (<c>6'2"</c>) and stays in the core.
    /// </returns>
    private static bool IsClosing(string view, int index, int low)
    {
        var c = view[index];
        if (c is '.' or ',' or ';' or ':' or '!' or '?' or ')' or ']' or '}' or '\u2026' or '\u00BB')
        {
            return true;
        }

        return c is '"' or '\'' or '\u2019' or '\u201D' && index > low && (!char.IsAsciiDigit(view[index - 1]) || IsQuotedAround(view, low, c));
    }

    /// <summary>
    ///     Tells whether a quote after a digit closes a quote opened right before the core (<c>"5"</c>) instead of marking inches.
    /// </summary>
    /// <param name="view">The text.</param>
    /// <param name="low">The start of the core.</param>
    /// <param name="closing">The closing quote character.</param>
    /// <returns><see langword="true"/> when the character before the core is the matching opening quote.</returns>
    private static bool IsQuotedAround(string view, int low, char closing) =>
        low > 0 && ((closing == '"' && view[low - 1] == '"') || (closing == '\u201D' && view[low - 1] == '\u201C'));

    /// <summary>
    ///     Tells whether a whole chunk is a text emoticon.
    /// </summary>
    /// <param name="chunk">The chunk.</param>
    /// <returns><see langword="true"/> for <c>&lt;3</c> and for two or three characters that are a face: eyes, an optional nose and a mouth.</returns>
    private static bool IsEmoticon(ReadOnlySpan<char> chunk)
    {
        if (chunk.SequenceEqual("<3"))
        {
            return true;
        }

        if (chunk.Length is not (2 or 3) || chunk[0] is not (':' or ';' or '='))
        {
            return false;
        }

        return (chunk.Length == 2 || chunk[1] == '-') && chunk[^1] is ')' or '(' or 'D' or 'P' or 'p' or '/' or '|';
    }

    /// <summary>
    ///     Tells whether a whole chunk is an HTML entity such as <c>&amp;amp;</c> or <c>&amp;#39;</c>.
    /// </summary>
    /// <param name="chunk">The chunk.</param>
    /// <returns><see langword="true"/> for <c>&amp;</c>, one to eight letters or digits (or <c>#</c> and digits) and <c>;</c>.</returns>
    private static bool IsEntity(ReadOnlySpan<char> chunk)
    {
        if (chunk.Length is < 3 or > 10 || chunk[0] != '&' || chunk[^1] != ';')
        {
            return false;
        }

        for (var i = 1; i < chunk.Length - 1; i++)
        {
            if (!char.IsAsciiLetterOrDigit(chunk[i]) && !(i == 1 && chunk[i] == '#'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Finds the sign, currency sign, hash or version <c>v</c> glued in front of a number.
    /// </summary>
    /// <param name="core">The core characters.</param>
    /// <returns>The number of prefix characters (at most two); 0 when the core has no prefix or the prefix is not followed by a number.</returns>
    private static int PrefixLength(ReadOnlySpan<char> core)
    {
        if (core.Length > 1 && core[0] is 'v' or 'V' && char.IsAsciiDigit(core[1]))
        {
            return 1;
        }

        var prefix = 0;
        while (prefix < core.Length && prefix < 2 && core[prefix] is '~' or '\u2248' or '\u00B1' or '+' or '-' or '$' or '\u00A3' or '\u20AC' or '\u00A5' or '\u20B9' or '#' or '<' or '>' or '\u2265' or '\u2264')
        {
            prefix++;
        }

        if (prefix == 0 || prefix >= core.Length)
        {
            return 0;
        }

        var next = core[prefix];
        var startsNumber = char.IsAsciiDigit(next) || (next == '.' && prefix + 1 < core.Length && char.IsAsciiDigit(core[prefix + 1]));
        return startsNumber ? prefix : 0;
    }

    /// <summary>
    ///     Decides the shape of a core.
    /// </summary>
    /// <param name="core">The core characters; not empty.</param>
    /// <param name="prefix">The prefix length found by <see cref="PrefixLength"/>.</param>
    /// <returns>The shape.</returns>
    private static PieceShape ClassifyCore(ReadOnlySpan<char> core, int prefix)
    {
        var body = core[prefix..];
        var startsNumber = char.IsAsciiDigit(body[0]) || (body[0] == '.' && body.Length > 1 && char.IsAsciiDigit(body[1]));
        return startsNumber ? ClassifyNumeric(body) : ClassifyWordLike(core);
    }

    /// <summary>
    ///     Recognizes a web address, an e-mail address or a tag by its characters.
    /// </summary>
    /// <param name="core">The core characters.</param>
    /// <returns>The shape, or <see langword="null"/> when the core is none of them.</returns>
    private static PieceShape? ClassifyAddress(ReadOnlySpan<char> core)
    {
        if (StartsWithWebAddress(core))
        {
            return PieceShape.Url;
        }

        var at = core.IndexOf('@');
        if (at > 0 && at < core.Length - 1 && core[(at + 1)..].IndexOf('@') < 0 && core[(at + 1)..].IndexOf('.') > 0 && core[^1] != '.')
        {
            return PieceShape.Email;
        }

        return core.Length >= 3 && core[0] == '<' && core[^1] == '>' ? PieceShape.Tag : null;
    }

    /// <summary>
    ///     Decides the shape of a core that starts with a digit or a point and a digit (after its prefix).
    /// </summary>
    /// <param name="body">The characters after the prefix.</param>
    /// <returns>The shape.</returns>
    private static PieceShape ClassifyNumeric(ReadOnlySpan<char> body)
    {
        if (IsHex(body))
        {
            return PieceShape.Hex;
        }

        // Read digit groups and the separators between them
        var found = Separators.None;
        var commasValid = true;
        var previous = '\0';
        var groups = 0;
        var i = 0;
        while (true)
        {
            var groupStart = i;
            while (i < body.Length && char.IsAsciiDigit(body[i]))
            {
                i++;
            }

            var length = i - groupStart;
            groups++;
            if (previous == ',' && length != 3)
            {
                commasValid = false;
            }

            var width = 0;
            var separator = i < body.Length ? SeparatorAt(body, i, out width) : Separators.None;
            if (separator == Separators.None)
            {
                break;
            }

            // Commas are thousands separators only after one to three digits, before groups of exactly three, and before the decimal point
            if (separator == Separators.Comma && ((groups == 1 && length is 0 or > 3) || found.HasFlag(Separators.Dot)))
            {
                commasValid = false;
            }

            if (separator == Separators.Dot && found.HasFlag(Separators.Dot) && found.HasFlag(Separators.Comma))
            {
                commasValid = false;
            }

            found |= separator;
            previous = body[i];
            i += width;
        }

        return i >= body.Length ? ShapeOfGroups(found, commasValid) : ShapeWithSuffix(body[i..], found);
    }

    /// <summary>
    ///     Names the shape of digit groups that end the core.
    /// </summary>
    /// <param name="found">The separators found.</param>
    /// <param name="commasValid">Whether every comma is a thousands separator.</param>
    /// <returns>The shape.</returns>
    private static PieceShape ShapeOfGroups(Separators found, bool commasValid) => found switch
    {
        Separators.None => PieceShape.Digits,
        Separators.Dot => PieceShape.Dotted,
        Separators.Dash => PieceShape.Dashed,
        Separators.Slash => PieceShape.Slash,
        Separators.Colon => PieceShape.Colon,
        Separators.Times => PieceShape.Times,
        Separators.Power => PieceShape.Power,
        Separators.Exponent or (Separators.Dot | Separators.Exponent) => PieceShape.Scientific,
        Separators.Comma or (Separators.Comma | Separators.Dot) => commasValid ? PieceShape.Number : PieceShape.NumericMixed,
        _ => PieceShape.NumericMixed,
    };

    /// <summary>
    ///     Names the shape of digit groups that are followed by other characters.
    /// </summary>
    /// <param name="suffix">The characters after the last digit group.</param>
    /// <param name="found">The separators found between the groups.</param>
    /// <returns>The shape.</returns>
    private static PieceShape ShapeWithSuffix(ReadOnlySpan<char> suffix, Separators found)
    {
        if (suffix.SequenceEqual("%"))
        {
            return PieceShape.Percent;
        }

        if (suffix.Length == 2 && suffix[0] is '\'' or '\u2019' && suffix[1] is 's' or 'S')
        {
            return PieceShape.ApostropheS;
        }

        var ordinal = suffix.Equals("st", StringComparison.OrdinalIgnoreCase) || suffix.Equals("nd", StringComparison.OrdinalIgnoreCase)
            || suffix.Equals("rd", StringComparison.OrdinalIgnoreCase) || suffix.Equals("th", StringComparison.OrdinalIgnoreCase);
        if (ordinal && found == Separators.None)
        {
            return PieceShape.Ordinal;
        }

        foreach (var c in suffix)
        {
            if (!char.IsLetter(c) && c is not ('\u00B0' or '\u00BA' or '\u00B2' or '\u00B3' or '\u00B5' or '/'))
            {
                return PieceShape.Mixed;
            }
        }

        return PieceShape.DigitsLetters;
    }

    /// <summary>
    ///     Reads the separator at an index when a digit follows it.
    /// </summary>
    /// <param name="body">The characters.</param>
    /// <param name="index">The index of the possible separator.</param>
    /// <param name="width">The number of characters the separator takes (two for an exponent with a sign).</param>
    /// <returns>The separator, or <see cref="Separators.None"/> when the character is not one followed by a digit.</returns>
    private static Separators SeparatorAt(ReadOnlySpan<char> body, int index, out int width)
    {
        var c = body[index];
        var next = index + 1 < body.Length ? body[index + 1] : '\0';
        width = 1;
        if (!char.IsAsciiDigit(next))
        {
            var signedExponent = c is 'e' or 'E' && next is '+' or '-' && index + 2 < body.Length && char.IsAsciiDigit(body[index + 2]);
            width = signedExponent ? 2 : 0;
            return signedExponent ? Separators.Exponent : Separators.None;
        }

        return c switch
        {
            '.' => Separators.Dot,
            ',' => Separators.Comma,
            '-' or '\u2013' => Separators.Dash,
            '/' => Separators.Slash,
            ':' => Separators.Colon,
            'x' or 'X' or '\u00D7' => Separators.Times,
            '^' => Separators.Power,
            'e' or 'E' => Separators.Exponent,
            _ => Separators.None,
        };
    }

    /// <summary>
    ///     Tells whether characters are a hexadecimal literal (<c>0xFF</c>) or a hash (seven or more hex digits with at least one letter and one digit).
    /// </summary>
    /// <param name="text">The characters.</param>
    /// <returns><see langword="true"/> for a hexadecimal literal or hash.</returns>
    private static bool IsHex(ReadOnlySpan<char> text)
    {
        var literal = text.Length > 2 && text[0] == '0' && text[1] is 'x' or 'X';
        var digits = 0;
        var letters = 0;
        for (var i = literal ? 2 : 0; i < text.Length; i++)
        {
            if (char.IsAsciiDigit(text[i]))
            {
                digits++;
            }
            else if (char.IsAsciiHexDigit(text[i]))
            {
                letters++;
            }
            else if (!(text.Length == 36 && text[i] == '-' && i is 8 or 13 or 18 or 23))
            {
                return false;
            }
        }

        return literal || (text.Length >= 7 && digits > 0 && letters > 0);
    }

    /// <summary>
    ///     Decides the shape of a core that does not start with a digit.
    /// </summary>
    /// <param name="core">The core characters, including a leading version <c>v</c> or prefix that is not followed by a number.</param>
    /// <returns>The shape.</returns>
    private static PieceShape ClassifyWordLike(ReadOnlySpan<char> core)
    {
        var scan = Scan(core);

        // No letter and no digit: a lone punctuation character, or a run of symbols
        if (scan.Letters == 0 && scan.Digits == 0)
        {
            return core.Length == 1 && core[0] is '.' or ',' or ';' or ':' or '!' or '?' or '(' or ')' or '[' or ']' or '{' or '}' or '"' or '\'' or '\u201C' or '\u201D' or '\u2018' or '\u2019' or '\u00AB' or '\u00BB' or '\u2026'
                ? PieceShape.Punct
                : PieceShape.Symbol;
        }

        if (scan.Backslash || scan.Slashes >= 2 || core[0] == '/' || core.StartsWith("~/", StringComparison.Ordinal))
        {
            return PieceShape.Path;
        }

        if (core[0] == '-' && core.Length > 1 && (char.IsLetterOrDigit(core[1]) || core[1] == '-'))
        {
            return PieceShape.Flag;
        }

        if (core[0] == '#' && core.Length > 1 && char.IsLetterOrDigit(core[1]))
        {
            return PieceShape.Hash;
        }

        if (scan.Other || scan.Underscore)
        {
            return PieceShape.Mixed;
        }

        if (scan.Dot)
        {
            return scan.Slashes > 0 || scan.Amp || scan.Semicolon ? PieceShape.Mixed : ClassifyDotted(core, scan);
        }

        if (scan.Slashes > 0 || scan.Amp || scan.Semicolon)
        {
            return PieceShape.Compound;
        }

        if (scan.Hyphen)
        {
            return PieceShape.Hyphenated;
        }

        if (scan.Digits > 0)
        {
            return IsHex(core) ? PieceShape.Hex : PieceShape.LetterDigit;
        }

        if (scan.Camel)
        {
            return PieceShape.Camel;
        }

        if (scan.Apostrophes > 0)
        {
            return IsCapitalsApostropheS(core) ? PieceShape.ApostropheS : PieceShape.Word;
        }

        return scan.Upper == scan.Letters ? ClassifyCapitals(core) : PieceShape.Word;
    }

    /// <summary>
    ///     Decides the shape of letters and digits joined by periods.
    /// </summary>
    /// <param name="core">The core characters.</param>
    /// <param name="scan">The character counts of the core.</param>
    /// <returns><see cref="PieceShape.DottedLetters"/>, <see cref="PieceShape.Domain"/> or <see cref="PieceShape.Mixed"/>.</returns>
    private static PieceShape ClassifyDotted(ReadOnlySpan<char> core, in CharacterScan scan)
    {
        var groups = 0;
        var longest = 0;
        var lastLength = 0;
        var length = 0;
        foreach (var c in core)
        {
            if (c == '.')
            {
                if (length == 0)
                {
                    return PieceShape.Mixed;
                }

                groups++;
                longest = Math.Max(longest, length);
                length = 0;
            }
            else
            {
                length++;
            }
        }

        // The group after the last period
        if (length == 0)
        {
            return PieceShape.Mixed;
        }

        groups++;
        longest = Math.Max(longest, length);
        lastLength = length;
        if (scan.Digits == 0 && !scan.Hyphen && longest <= 2)
        {
            return PieceShape.DottedLetters;
        }

        // A period that touches a hyphen (about.--It) is punctuation, not a domain name
        if (core.Contains(".-", StringComparison.Ordinal) || core.Contains("-.", StringComparison.Ordinal))
        {
            return PieceShape.Mixed;
        }

        return lastLength >= 2 && groups >= 2 ? PieceShape.Domain : PieceShape.Mixed;
    }

    /// <summary>
    ///     Decides the shape of an all-capital word.
    /// </summary>
    /// <param name="core">The capital letters.</param>
    /// <returns><see cref="PieceShape.Roman"/> when every letter is a Roman numeral letter, otherwise <see cref="PieceShape.Capitals"/> (or <see cref="PieceShape.Word"/> for one letter).</returns>
    private static PieceShape ClassifyCapitals(ReadOnlySpan<char> core)
    {
        var roman = true;
        foreach (var c in core)
        {
            roman &= c is 'I' or 'V' or 'X' or 'L' or 'C' or 'D' or 'M';
        }

        if (roman)
        {
            return PieceShape.Roman;
        }

        return core.Length == 1 ? PieceShape.Word : PieceShape.Capitals;
    }

    /// <summary>
    ///     Tells whether a core is capital letters followed by an apostrophe and <c>s</c> (<c>CEO's</c>).
    /// </summary>
    /// <param name="core">The core characters.</param>
    /// <returns><see langword="true"/> for one or more capitals, an apostrophe and <c>s</c>.</returns>
    private static bool IsCapitalsApostropheS(ReadOnlySpan<char> core)
    {
        if (core.Length < 3 || core[^1] is not ('s' or 'S') || core[^2] is not ('\'' or '\u2019'))
        {
            return false;
        }

        foreach (var c in core[..^2])
        {
            if (!char.IsUpper(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Counts the kinds of character of a core in one pass.
    /// </summary>
    /// <param name="core">The core characters.</param>
    /// <returns>The counts and flags.</returns>
    private static CharacterScan Scan(ReadOnlySpan<char> core)
    {
        var scan = default(CharacterScan);
        var previous = '\0';
        foreach (var c in core)
        {
            if (char.IsLetter(c))
            {
                scan.Letters++;
                if (char.IsUpper(c))
                {
                    scan.Upper++;
                    scan.Camel |= char.IsLower(previous) || char.IsAsciiDigit(previous);
                }
            }
            else if (char.IsAsciiDigit(c))
            {
                scan.Digits++;
            }
            else
            {
                scan.Note(c);
            }

            previous = c;
        }

        return scan;
    }

    /// <summary>The counts and flags of the characters of one core.</summary>
    private struct CharacterScan
    {
        /// <summary>The number of letters.</summary>
        internal int Letters;

        /// <summary>The number of upper-case letters.</summary>
        internal int Upper;

        /// <summary>The number of ASCII digits.</summary>
        internal int Digits;

        /// <summary>The number of apostrophes.</summary>
        internal int Apostrophes;

        /// <summary>The number of slashes.</summary>
        internal int Slashes;

        /// <summary>Whether a lower-case letter or a digit is followed by a capital.</summary>
        internal bool Camel;

        /// <summary>Whether the core has a hyphen.</summary>
        internal bool Hyphen;

        /// <summary>Whether the core has a period.</summary>
        internal bool Dot;

        /// <summary>Whether the core has a backslash.</summary>
        internal bool Backslash;

        /// <summary>Whether the core has an ampersand.</summary>
        internal bool Amp;

        /// <summary>Whether the core has a semicolon.</summary>
        internal bool Semicolon;

        /// <summary>Whether the core has an underscore.</summary>
        internal bool Underscore;

        /// <summary>Whether the core has any other character that is no letter or digit.</summary>
        internal bool Other;

        /// <summary>
        ///     Records a character that is no letter and no digit.
        /// </summary>
        /// <param name="c">The character.</param>
        internal void Note(char c)
        {
            switch (c)
            {
                case '\'' or '\u2019' or '\u02BC':
                    Apostrophes++;
                    break;
                case '/':
                    Slashes++;
                    break;
                case '-':
                    Hyphen = true;
                    break;
                case '.':
                    Dot = true;
                    break;
                case '\\':
                    Backslash = true;
                    break;
                case '&':
                    Amp = true;
                    break;
                case ';':
                    Semicolon = true;
                    break;
                case '_':
                    Underscore = true;
                    break;
                default:
                    Other = true;
                    break;
            }
        }
    }
}
