using System.Text;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     One data row of a normalization table, with the file name and line number that every error message names.
/// </summary>
/// <remarks>
///     A row is immutable. The typed accessors (<see cref="Value{T}"/>, <see cref="YesNo"/>, <see cref="Words"/>,
///     <see cref="Letters"/>) validate a cell and throw an <see cref="InvalidDataException"/> in the common
///     <c>&lt;file&gt;:&lt;line&gt;: &lt;reason&gt;</c> form, so a defective data edit is reported where it was made.
/// </remarks>
internal sealed class DataRow
{
    /// <summary>The cells of the row, one per column of the header.</summary>
    private readonly string[] _cells;

    /// <summary>The column names of the table, for error messages.</summary>
    private readonly IReadOnlyList<string> _header;

    /// <summary>
    ///     Initializes a new instance of the <see cref="DataRow"/> class.
    /// </summary>
    /// <param name="file">The name of the table file.</param>
    /// <param name="line">The one-based line number of the row.</param>
    /// <param name="header">The column names of the table.</param>
    /// <param name="cells">The cells, one per column.</param>
    internal DataRow(string file, int line, IReadOnlyList<string> header, string[] cells)
    {
        File = file;
        Line = line;
        _header = header;
        _cells = cells;
    }

    /// <summary>Gets the name of the table file the row came from.</summary>
    internal string File { get; }

    /// <summary>Gets the one-based line number of the row in its file.</summary>
    internal int Line { get; }

    /// <summary>Gets a cell.</summary>
    /// <param name="column">The zero-based column index.</param>
    /// <returns>The cell text; empty only for a column that was declared optional.</returns>
    internal string this[int column] => _cells[column];

    /// <summary>
    ///     Creates the exception for a defect of this row.
    /// </summary>
    /// <param name="reason">What is wrong.</param>
    /// <returns>An <see cref="InvalidDataException"/> that reads <c>file:line: reason</c>.</returns>
    internal InvalidDataException Error(string reason) => new($"{File}:{Line}: {reason}");

    /// <summary>
    ///     Reads a cell that holds one value of an enumeration, written in lower-case kebab-case
    ///     (<c>ExtLetters</c> is <c>ext-letters</c>).
    /// </summary>
    /// <typeparam name="T">The enumeration.</typeparam>
    /// <param name="column">The zero-based column index.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">The cell names no member of the enumeration.</exception>
    internal T Value<T>(int column)
        where T : struct, Enum
    {
        // Compare the cell with the kebab-case name of every member; the enumerations are small and the
        // tables are read once, so no name table is cached
        var members = Enum.GetValues<T>().ToDictionary(m => ToKebabCase(m.ToString()), StringComparer.Ordinal);
        return members.TryGetValue(_cells[column], out var value)
            ? value
            : throw Error($"unknown value '{_cells[column]}' in column '{_header[column]}' (expected one of: {string.Join(", ", members.Keys)})");
    }

    /// <summary>
    ///     Reads a <c>yes</c> or <c>no</c> cell.
    /// </summary>
    /// <param name="column">The zero-based column index.</param>
    /// <returns><see langword="true"/> for <c>yes</c>.</returns>
    /// <exception cref="InvalidDataException">The cell is neither <c>yes</c> nor <c>no</c>.</exception>
    internal bool YesNo(int column) => _cells[column] switch
    {
        "yes" => true,
        "no" => false,
        _ => throw Error($"column '{_header[column]}' must be 'yes' or 'no' but is '{_cells[column]}'"),
    };

    /// <summary>
    ///     Reads a spoken-text cell: words of ASCII letters, apostrophes and hyphens, single spaces between the
    ///     words, no digits and no other character.
    /// </summary>
    /// <param name="column">The zero-based column index.</param>
    /// <param name="allowEmpty">Whether an empty cell is valid (a silent mark).</param>
    /// <returns>The cell text.</returns>
    /// <exception cref="InvalidDataException">The text does not follow the spoken-text grammar.</exception>
    internal string Words(int column, bool allowEmpty = false) =>
        (allowEmpty && _cells[column].Length == 0) || IsWords(_cells[column])
            ? _cells[column]
            : throw Error($"column '{_header[column]}' is not a spoken form (letters, apostrophes, hyphens and single spaces only): '{_cells[column]}'");

    /// <summary>
    ///     Reads a letter-sequence cell: single capital letters separated by single spaces (<c>F B I</c>).
    /// </summary>
    /// <param name="column">The zero-based column index.</param>
    /// <returns>The cell text.</returns>
    /// <exception cref="InvalidDataException">The text is not a letter sequence.</exception>
    internal string Letters(int column) =>
        SpelledGrammar.IsLetterSequence(_cells[column])
            ? _cells[column]
            : throw Error($"column '{_header[column]}' is not a letter sequence ('F B I'): '{_cells[column]}'");

    /// <summary>
    ///     Tells whether a text follows the spoken-text grammar.
    /// </summary>
    /// <param name="value">The text to test.</param>
    /// <returns><see langword="true"/> for one or more words of ASCII letters, apostrophes and hyphens separated by single spaces.</returns>
    internal static bool IsWords(string value)
    {
        // A leading space is refused by starting as if a space had just been read
        var previousSpace = true;
        foreach (var c in value)
        {
            if (c == ' ')
            {
                if (previousSpace)
                {
                    return false;
                }

                previousSpace = true;
            }
            else if (char.IsAsciiLetter(c) || c is '\'' or '-')
            {
                previousSpace = false;
            }
            else
            {
                return false;
            }
        }

        // An empty text or a trailing space is no word
        return !previousSpace;
    }

    /// <summary>
    ///     Converts the name of an enumeration member to the kebab-case spelling used in the tables.
    /// </summary>
    /// <param name="name">The member name, in PascalCase.</param>
    /// <returns>The name with a hyphen before every capital but the first, in lower case (<c>ExtLetters</c> gives <c>ext-letters</c>).</returns>
    internal static string ToKebabCase(string name)
    {
        var kebab = new StringBuilder(name.Length + 4);
        foreach (var c in name)
        {
            if (char.IsUpper(c) && kebab.Length > 0)
            {
                kebab.Append('-');
            }

            kebab.Append(char.ToLowerInvariant(c));
        }

        return kebab.ToString();
    }
}

/// <summary>
///     The strict reader of the tab-separated normalization tables.
/// </summary>
/// <remarks>
///     The format is UTF-8 without a byte order mark and with LF line ends. A line that is empty, is exactly
///     <c>#</c> or starts with <c>#</c> and a space is ignored (so a row may start with a <c>#</c> symbol); the
///     first other line is the header and must equal the expected column list. Every defect is reported as an
///     <see cref="InvalidDataException"/> whose message reads <c>file:line: reason</c>; nothing is repaired or skipped,
///     so a data edit that is wrong fails loudly the first time the data is loaded. The reader keeps no state.
/// </remarks>
internal static class DataTable
{
    /// <summary>
    ///     Reads one table.
    /// </summary>
    /// <param name="text">The text of the table file.</param>
    /// <param name="file">The file name, used in every error message.</param>
    /// <param name="header">The expected column names, in order.</param>
    /// <param name="optionalColumns">The names of the columns whose cell may be empty; every other cell must have text.</param>
    /// <returns>The data rows, in file order.</returns>
    /// <exception cref="InvalidDataException">
    ///     The file has a byte order mark, a carriage return or a control character, no header or a different header,
    ///     a row with the wrong number of cells, or a cell with surrounding whitespace or (unless optional) no text.
    /// </exception>
    internal static IReadOnlyList<DataRow> Read(
        string text,
        string file,
        IReadOnlyList<string> header,
        IReadOnlyCollection<string>? optionalColumns = null)
    {
        var rows = new List<DataRow>();
        var headerSeen = false;
        var lineNumber = 0;
        var start = 0;
        while (start <= text.Length)
        {
            // Take the next LF-terminated line; the text after the last LF is a line only when it is not empty
            var end = text.IndexOf('\n', start);
            if (end < 0)
            {
                end = text.Length;
            }

            lineNumber++;
            var line = text[start..end];
            start = end + 1;

            // Characters that must never occur, anywhere in a line
            if (line.Contains('\r'))
            {
                throw Fail(file, lineNumber, "carriage return (the file must use LF line ends)");
            }

            if (line.Contains('\uFEFF'))
            {
                throw Fail(file, lineNumber, "byte order mark or zero width no-break space (the file must be UTF-8 without a BOM)");
            }

            if (line.Any(IsForbiddenControl))
            {
                throw Fail(file, lineNumber, $"control character U+{(int)line.First(IsForbiddenControl):X4}");
            }

            // Blank lines and comments carry no data
            if (line.Length == 0 || line == "#" || line.StartsWith("# ", StringComparison.Ordinal))
            {
                continue;
            }

            var cells = line.Split('\t');
            if (!headerSeen)
            {
                if (!cells.SequenceEqual(header))
                {
                    throw Fail(file, lineNumber, $"the header must be [{string.Join(", ", header)}] but is [{string.Join(", ", cells)}]");
                }

                headerSeen = true;
                continue;
            }

            if (cells.Length != header.Count)
            {
                throw Fail(file, lineNumber, $"expected {header.Count} cells but found {cells.Length}");
            }

            for (var i = 0; i < cells.Length; i++)
            {
                if (cells[i] != cells[i].Trim())
                {
                    throw Fail(file, lineNumber, $"column '{header[i]}' has leading or trailing whitespace");
                }

                if (cells[i].Length == 0 && optionalColumns?.Contains(header[i]) != true)
                {
                    throw Fail(file, lineNumber, $"column '{header[i]}' is empty");
                }
            }

            rows.Add(new DataRow(file, lineNumber, header, cells));
        }

        if (!headerSeen)
        {
            throw new InvalidDataException($"{file}: the table has no header line");
        }

        return rows;
    }

    /// <summary>
    ///     Adds a keyed value and refuses a key that is already present.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="map">The table being built.</param>
    /// <param name="row">The row the value came from, for the message.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidDataException">The key is a duplicate.</exception>
    internal static void AddUnique<T>(Dictionary<string, T> map, DataRow row, string key, T value)
    {
        if (!map.TryAdd(key, value))
        {
            throw row.Error($"duplicate key '{key}'");
        }
    }

    /// <summary>
    ///     Creates the exception for a defect on one line.
    /// </summary>
    /// <param name="file">The file name.</param>
    /// <param name="line">The one-based line number.</param>
    /// <param name="reason">What is wrong.</param>
    /// <returns>The exception.</returns>
    private static InvalidDataException Fail(string file, int line, string reason) => new($"{file}:{line}: {reason}");

    /// <summary>
    ///     Tells whether a character may never occur in a table: a control character other than the tab.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for a forbidden control character.</returns>
    private static bool IsForbiddenControl(char c) => char.IsControl(c) && c != '\t';
}
