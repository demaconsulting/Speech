### SpanClassifier

**Purpose**: Prepare a text for reading and cut it into pieces whose shape is stated, before any rule looks at what
the pieces mean. The unit has two parts: `TextPreparer` folds look-alike characters and finds the invisible ones (idea
`I-01`), and `SpanClassifier` splits the folded text into whitespace-free pieces and gives each the shape that its
characters alone decide. Whether a run of digits is a year, an identifier or a quantity, whether a word is an
abbreviation, and whether dotted digits are a decimal, a version or an IP address are the decision table's questions
(see *DecisionTable Design*); the unit never answers them.

**Data Model**:

*Prepared text* (`PreparedText`, internal): the `View`, a string of exactly the length of the original in which every
offset is the offset of the original (the original string itself when nothing had to change), and the `Runs`, the
ascending, disjoint `InvisibleRun(Start, Length, IsSpace)` records of the invisible characters, which the view shows as
white space. The folding is one UTF-16 unit for one unit, so a span over the view is a span over the original.

*Preparation rules* (`TextPreparer.Prepare`): full-width ASCII (U+FF01 to U+FF5E) becomes the plain character, the
decimal digits of other scripts become `0` to `9` and the minus sign U+2212 becomes `-`, and so does an en dash (U+2013)
that is a minus sign (`IsEnDashSign`, R54: directly followed by a digit or a point and a digit, at the start or after
white space or an opening bracket or quote, and the word before it holds no digit, so `from –107.4°C` is a minus and
`5 –10`, `5–10` and `Mon–Fri` are not); these folds have no span of their own. The soft hyphen, zero-width space, word
joiner, byte-order mark, the direction marks and the bidirectional embedding and isolate controls
(`IsDroppedCharacter`), and a combining mark directly after a digit, become a space of the view and are spoken as
nothing (rule `P-01`, a `Dropped` span emitted by the normalizer); a zero-width joiner or non-joiner between two letters
or digits becomes a space of the view and is spoken as one space (rule `P-02`), and anywhere else it is kept, because it
glues emoji. Consecutive invisible characters of the same kind are one run. Supplementary-plane mathematical letters,
single-character Roman numerals and superscript digits are not folded because they would change the length; the later
groups of the decision table read them.

*Piece* (`Piece(Start, Length, Shape, PrefixLength)`, internal record struct): a core of one shape, with the offsets of
the original text. `PrefixLength` is the number of leading characters, at most two, that are a sign, an approximation
or comparison sign, a currency sign, a hash or a version `v` glued to a number (`$5.50`: prefix 1, shape `Dotted`);
the shape describes the rest, and a piece with no such prefix has 0.

*Shapes* (`PieceShape`, internal): `Punct` (one bracket, quote or `. , ; : ! ?` split off a chunk), `Symbol`,
`Emoticon`, `Entity`; word shapes `Word`, `Capitals`, `Roman` (only `IVXLCDM` capitals), `Camel`, `LetterDigit`,
`DottedLetters`, `Compound` (letters joined by `/`, `&` or `;`), `Hyphenated`, `ApostropheS`, `Mixed`; numeric shapes
`Digits`, `Number` (comma thousands), `Dotted`, `Dashed`, `Slash`, `Colon`, `Times`, `Power`, `Scientific`,
`NumericMixed`, `Ordinal`, `DigitsLetters`, `Percent`, `Hex`; and the code-like shapes `Url`, `Email`, `Domain`, `Path`,
`Flag`, `Hash`, `Tag`. Each shape is documented on the enum member with examples.

**Key Methods**:

- **TextPreparer.Prepare(text)**: the view and the runs above; a plain text returns the same string and no run. A null
  text throws `ArgumentNullException`
- **TextPreparer.IsDroppedCharacter(character)**: whether a character is one of the format characters that are spoken as
  nothing; the joiners are not
- **SpanClassifier.Classify(view, cancellationToken)**: one scan over the folded view. The view is cut into
  whitespace-delimited chunks; a chunk that is an emoticon (`<3`, `:)`, `;-)`) or an entity (`&amp;`, `&#39;`) is one
  piece. In any other chunk the opening brackets and quotes (a single quote only before a capital, so `'90s` keeps its
  mark) and the trailing punctuation and closing quotes (a quote after a digit stays, as in `6'2"`) are one-character
  `Punct` pieces, and what remains is the core, which is a web or e-mail address or a tag if its characters say so, and
  otherwise a number, decided from its digit groups and the separators between them (a comma is a thousands separator
  only after one to three digits and before groups of three), or a word-like shape. An em dash between words and an
  ellipsis of three or more periods between a letter or digit and a letter or digit split the chunk, so the words and
  numbers beside them are read alone; a dash between two digits does not. The result is ascending and disjoint, no
  piece holds white space, only white space lies between two pieces, and a text with no non-whitespace character has no
  pieces. The cancellation token is checked at every 256th chunk
- **Limits**: the unit reads each character a constant number of times, uses no regex and no data table, and
  allocates only the piece list, so the cost is linear in the text; it is stateless and thread-safe

**Error Handling**: a null argument throws `ArgumentNullException` and a canceled token throws
`OperationCanceledException`. Every other text, however hostile, has a classification: a chunk that fits no shape is
`Mixed` or `Symbol`, and the classifier never throws for its content.

**Dependencies**: the framework only. No other unit, no word list and no OTS item.

**Callers**: `TextNormalizer` (`Prepare` and `Classify` once per text), `CueContext` (the pieces and their shapes), the
decision table and its fact predicates and the reading builders (`Piece` and `PieceShape`), and the tests.
