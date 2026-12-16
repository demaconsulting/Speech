### DialectReadings

**Purpose**: Build the readings of code-like and technical words: web addresses, e-mail addresses, paths, flags,
hexadecimal literals, tags and placeholders, markup, hyphenated tokens, marks and symbols glued to words and numbers,
camel and Pascal case words, and chemical formulas. In these tokens the separators (a dot, a slash, an underscore) have
spoken names that depend on the *dialect* of the token ("dot" in a web address, "point" between small digit groups,
"slash" in a path), and some of their characters are ones that no span may cover. The unit speaks each piece of the
token by its dialect and cuts the result at those characters. Whether a piece is such a token is the decision table's
question and is never asked here (see *DecisionTable Design*).

**Data Model**: `DialectReadings` is internal, static, stateless and thread-safe. A *word reading* takes the text of a
token (and the word lists) and returns the spoken words or `null` when the token stays as written; a *span reading*
takes the `CueContext` and the index of a piece and returns a `Reading` (declared in `Reading.cs`, owned by the
*TextNormalizer Design* unit). The names of separators, code words, extensions, symbols, element symbols, mixed-case
names, acronyms, weekdays and name tokens are rows of the word lists (see *NormalizationData Design*): the separator
rows carry a dialect (any, URL or code), and a new separator name or code word is a data edit. The only constant is the
stand-in character that marks a chunk barrier inside the words of a token.

*Dialects.* `CodeWords` reads a token piece by piece. A run of letters is read as a word, a listed code word or
extension, or spelled when it is in capitals; a run of digits is read as an identifier; a web address whose host is an
IP address reads each octet by its shortest reading; `%` and two hex digits are "percent" and the digits; `->` is
"arrow"; the round brackets of a call or citation group are silent in the code dialect; a letter or digit beyond ASCII
and a surrogate pair are never dropped and stay as written for the backend; every other character is named by the
separator table for the dialect, or is silent when its row says so; and a period between two digit groups of one to
three digits is "point" (`3.5`, `net-10.0`). Hex literals and UUIDs are read as "hex" and one digit or letter at a
time (the dashes of a UUID are silent). Tags and placeholders are read without their brackets (a tag name as a word or
its letters, a leading or trailing `/` as "slash", a numeric range as "to"); an HTML entity is decoded for a few names
(`&amp;`, `&lt;`, `&gt;`, `&copy;`, `&reg;`, `&trade;`); the markdown marks around a word (backticks, a doubled `**` or
`__`, a pair of single marks) are dropped as silent spans and the word inside is read, while a name between double
underscores (`__init__`) is code. A mixed piece of letters and symbols is read by the first reading that knows it: a
symbol-table name (`C#`), a mention (`@NASA`), a generic (`List<int>`, the name, "of" and the argument), a height
(`6'2"`), a key chord (`Ctrl+Shift+P`, the plus silent), a title glued to a name (`Mr.Smith`, `St.Louis`), a
weekday range
(`Mon–Fri`), letters glued to a decimal (`PM2.5`, `net10.0`), an acronym with another in brackets (`UTC(NIST)`) and
code with an underscore, a call, a scope, a variable or a path escape.

*Barriers.* The speech chunker cuts at a comma, a semicolon or a colon wherever one stands, so a span that covered one
would be cut in two (see *TextNormalizer Design*, rule A5'). A character is a *barrier* when it is white space, a
semicolon, or a comma or a colon that is not between two digits and not the colon of a scheme or a drive (`ChunkSafety`,
declared in `ChunkSafety.cs` and owned by `TextNormalizer`). `CodeWords` can mark the barriers in its words instead of
naming them, and `SplitAtBarriers` uses that to cut the span of a code-like token (a path, a flag, an identifier chain)
at every barrier: each part between two barriers is a span of its own with the words of its part, a part with no words
is a `Dropped` span, a part whose words are spelled letters is an `Initialism` span, and the barrier characters stay as
written outside every span, so `my_var,other_var` is "my underscore var" before its comma and "other underscore var"
after it. It returns `null` when the words of the span are not those that `CodeWords` gives for the text, so only a
token read in the web address or code dialect is cut.

*Web addresses.* A bare web address, one that starts with a scheme or `www.` and has a host with a dot, has a dedicated
reading (`UrlDomainReading`, rule T-14.10, R69) that is decided before the dialect rules. It speaks the domain and the
full path, in one span: the scheme, a leading `www.`, a user name, a port, the query and the fragment are dropped, each
`/` of the path is "slash", each segment is read as `CodeWords` reads that token in the web address dialect (words,
identifiers, numbers in pairs, a file extension after "dot"), and a trailing slash is silent
(`https://github.com/org/repo?tab=1` is "github dot com slash org slash repo"). The colon of a scheme sits inside the
span (A5'); the colon of a port after a letter cannot, so the port is spoken in two spans, the host and the path, and
its colon stays as written. A host with no dot, a domain with no scheme and an e-mail address use the dialect rules.

*Hyphens.* A token of letters, digits and hyphens is read part by part. A hyphen next to a part that changes is silent,
a hyphen between two digit groups says "dash", and a hyphen between two parts that stay as written (a compound word, a
kebab id of four or more lower-case parts) stays. The token is looked up first as an idiom or a name token; a range of
two single letters (`A-Z`) says "to", a weekday range "through", a number that leads a chain of lower-case words
(`12-year-old`) has every hyphen silent, a hyphen between two capital groups (`T-SQL`) is silent while two ordinary
capital words (`POST-TROPICAL`) keep it, a dangling hyphen (`pre-`) is silent, and a lone capital `A` beside a changed
part is spelled so a voice does not say the article. A lone capital letter beside an unchanged plain word (`Division-P`,
`S-wave`, `Class-A`, `Plan-B`), or beside an unlisted run of two to four capitals outside shouted text (`GRU-P's`,
`GRU-P`, whose run is spelled too, the possessive staying on the letter; two capital groups kept silent by the capital
hyphen rule still spell the run), is spoken as the letter with a silent hyphen (rule T-11.5, R52); a camel-case word
(`LibriTTS-R`) beside the letter is not a plain word and is left. An established compound of a letter and a word is a
row of kind `hyphen` of the letter-compound list (`T-shirt`, `X-ray`, `A-list`, `U-turn`, `Epi-X`); it is matched in
every case and with a plural or possessive `s`, and the token keeps its hyphen and is left to the word pronouncer. One
span covers each run of changed parts with the hyphens next to the run; a hyphen next to an empty part belongs to a run
of hyphens and stays as written. A token with a symbol in it is left.

*Marks and symbols.* A symbol of the symbol table glued to a number or letters is read by its name for that position
(`~10`, `#5` "number five", `≥3`, `§12`, `√9`, `∆t`, `±√2`), marks alone or glued to letters by their names (`™®`,
`Brand™`), a hash glued to a word as "hashtag" or "pound" (a hex colour or a directive), a hashtag that starts with
digits by its parts (`#2024-goals`), and the protocol version after capitals (`HTTP/2`).

*Names.* A camel or Pascal case word is looked up as a listed mixed-case name, an acronym written in mixed case or the
plural of a listed name (said as listed, or as written when the listing is the word), a name of `Mc` and a capitalized
surname is one word, and otherwise it is split before every capital that follows a lower-case letter or digit: each
piece is a known word or proper name as written, an acronym in its listed form or spelled (rules T-18.1, T-18.3, T-18.4
and the default). A chemical formula (`H2O`, `NaHCO3`) is read when every capital group is an element symbol of the
element list and at least one digit follows, with each symbol spelled and each digit run as a number.

**Key Methods**:

- **CodeWords(data, text, dialect, markBarriers)** and **SplitAtBarriers(data, view, span)**: the dialect reading and
  the barrier-safe cut; **HexWords**, **TagWords**, **EntitySymbol**, **BacktickWord**, **Marks**, **MarkSpans**,
  **MixedWords**, **NamedToken**, **GluedTitle**, **BracketedAcronym** (private), **WeekdaysThrough**,
  **ProtocolVersion**: the readings of the dialects above
- **Hyphenated(cue, index)**: the hyphen reading, returning one span for each run of changed parts; **SpellLoneLetters**
  (private) gives a lone capital letter its own spoken form (R52)
- **PrefixedNumber**, **NumberedHashtag**, **HashReading**, **MarkNames**, **GluedSymbol** (private): the marks and
  symbols
- **CamelWords(data, word)**, **Formula(data, token)**: the camel case and formula readings

**Error Handling**: no member throws for a well-formed argument: a token with no reading returns `null`, `false` or a
reading that changes nothing, and `SplitAtBarriers` returns `null` for a span it cannot cut safely, in which case
`TextNormalizer` leaves that span out (the token stays as written) rather than emit a span across a barrier.

**Dependencies**: `CueContext` (the pieces and the cue words), `SpanClassifier` (`Piece` and `PieceShape`),
`NormalizationData` (separators, code words, symbols, elements, mixed-case names, acronyms, weekdays and name tokens),
`NormalizationAlignment` (the `NormalizationKind` of a span and the letter-sequence grammar of a spelled span),
`Verbalizers` (letters, digits, separator names and years), and the other readings: `NumericReadings` (numbers inside a
token), `TechnicalReadings` (identifier digits, IP octets, versions) and `WordReadings` (spelling and acronym lookup).
The shared values `Reading` and `ReadSpan` and the barrier rule `ChunkSafety` are declared in `Reading.cs` and
`ChunkSafety.cs` and owned by `TextNormalizer`. `WordReadings` calls two members of this unit back (a protocol version
and a weekday range); the model leaves that call out so the dependencies stay acyclic.

**Callers**: `DecisionTable` (the hyphen, mark and symbol, dialect, letter-digit and camel case groups),
`TextNormalizer` (`SplitAtBarriers` on the span of a code-like token) and the tests.
