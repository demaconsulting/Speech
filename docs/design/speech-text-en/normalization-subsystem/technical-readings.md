### TechnicalReadings

**Purpose**: Build the words of technical digit groups: identifiers, versions, IP addresses and phone numbers. The
unit says how the digits of such a token are grouped and paced so that a listener can write them down, for example
"one twenty eight" for room 128, "one nine two dot one six eight dot zero dot one" for an address and "five five five,
one two three four" for a phone number. Whether a piece is one of these is decided by the decision table, never here
(see *DecisionTable Design*).

**Data Model**: `TechnicalReadings` is internal, static, stateless and thread-safe. Most readings take the digit groups
of a piece as strings (the text between the dots or dashes) and return the spoken words. Three take the `CueContext`
and return a `Reading` (declared in `Reading.cs`, owned by the *TextNormalizer Design* unit): the phone number written
as several pieces, a phone number with a bracketed area code and a vanity number. The constants are the number of
digits read in one chunk (`DigitsPerChunk` = 64), the separators of a phone group and the digit counts of a North
American number (3, 3 and 4 after an optional 1). The toll-free and service codes (`1-800`, `911`) are rows of the idiom
list (see *NormalizationData Design*).

*Identifiers.* Digit by digit with the zero rule is the base reading (`SpellDigits`); it reads in chunks of 64 digits
joined by a space, so a token of any length is read and no single call is unbounded. The identifier reading of three or
more digits (`IdentifierDigits`, rules T-02.1 to T-02.4 and the default of the catalog) is: after a letter code and four
or more digits, digit by digit; exactly three digits with no leading zero, a digit and a pair ("one twenty eight") and a
round hundred as its cardinal; four digits that are a round hundred or an exact thousand as "N hundred" or "N thousand";
four other digits as two pairs when neither starts with 0 and the pairs say no more syllables than the digits;
everything else digit by digit. The number of a code or designation is then read by `DesignationDigits` (T-02.5, R55):
four digits with no leading zero whose hundreds and tens digits are both 0 and whose last digit is not (`SCP-5001`,
`ISO 9001`, `SCP-3008`) are the cardinal with no "and" ("five thousand one"; an exact thousand is already the cardinal
by T-02.3), and every other number keeps `IdentifierDigits`. A general scorer that chose among candidate readings by
syllables was tried and narrowed to this shape (see R55). `IdentifierReading` uses `DesignationDigits` unless a phone
cue, a shortcode, a street number or street word, a citation, a counter or section head or a fixed-number head (`pin`,
`code`, `passcode`, `port`, `ext`, `line`, a named product) stands before the number; the hyphenated parts and the
letter-digit names of `DialectReadings` and `WordReadings` and the letter after a number (`12B`) use it too, the code
dialect (URLs, paths, formulas), `#` numbers and the digits of a video resolution do not. A dashed identifier reads each
group by its length (one or two digits as a number, three or more as identifier digits) with "dash" between the groups;
the groups of a familiar pattern (a US social security number, a card number, an ISBN) are read digit by digit with a
comma pause between the groups (`PausedGroups`). An ISBN is four or more groups with ten digits in all, or thirteen
digits in all starting with 978 or 979; `ShapeOf` gives the length of each group as one character (9 for nine or more)
so the rules can compare a shape.

*Versions and addresses.* A version reads each group by its length: one or two digits as a number (a leading zero one
by one, an empty group before a leading point as "zero"), three digits as a digit and a pair, four digits as a year, a
group with a leading zero or of five or more digits one by one, with the separator the caller chooses ("point"). An
IP address says "dot" between octets and reads one or two digits as a number, a round hundred as its cardinal and
other three-digit groups digit by digit. An address with a port says the address, "colon" and the port as identifier
digits (two to five digits).

*Phone numbers.* Digit groups have a phone shape when they are 3-4, 3-3-4 or 1-3-3-4, or three or more groups of at most
four digits after a plus sign. A phone number is read in groups with a comma pause after each, "plus" before the country
code, a listed service code (`1-800`) as listed and a single zero at the start of a group as "oh". A number written as
several pieces (`+1 234 567 8901`, `(234) 567 8901`) is read by `TryPhone` as one reading with one span per
whitespace-free chunk, so a pause (a trailing comma in the words) falls only at the end of a chunk and no span holds
white space; the groups come only from digit pieces of at most six digits and dashed or dotted pieces whose groups have
one to four digits, and a plus-signed number may have up to 15 digits in all. A bracketed area code in one chunk
(`(234)-567-8901`) and a vanity number (a toll-free code and letters: `800-FLOWERS`, `1-800-GOT-JUNK`; three other
digits joined to letters are a code, R56) are read as one span.

**Key Methods**:

- **SpellDigits(digits)**, **IdentifierDigits(digits, afterLetterCode)**, **DesignationDigits(digits)** and
  **IdentifierReading(cue, index)**: the digit-by-digit and identifier readings; `DesignationDigits` adds the cardinal
  of T-02.5 for the number of a designation; `IdentifierReading` reads a bare digit group that an identifier cue decided
  (a listed service code after a call cue as listed, otherwise `DesignationDigits` or, after a fixed-format head,
  `IdentifierDigits`) and gives the idea I-60 or I-61
- **DashedComponent**, **DesignationComponent**, **DashedGroups(groups, connector)**, **PausedGroups(groups)**,
  **IsIsbn(groups)**,
  **ShapeOf(groups)**: the dashed and paused groups
- **Version(groups, separator)**, **IpAddress(groups)** and **TryAddressWithPort(body)**: versions and addresses
- **IsPhoneShape(groups, prefix)**, **Phone(groups, plus, data)** and **PhoneSegments**: the phone shapes and words
- **TryPhone(cue, index)**, **TryBracketedPhone(cue, index)** and **TryVanity(cue, index)**: the phone readings that
  need the pieces

**Error Handling**: `TryPhone` throws `ArgumentNullException` for a null context. A shape a method cannot read
returns `false` and leaves the text to the caller (a number that is no phone number, a plus-signed number whose groups
are longer than four digits, groups that do not complete a North American number). No method fails for another input;
the digit readings assume the digits their caller has checked.

**Dependencies**: `CueContext` (the pieces of a phone number), `SpanClassifier` (`PieceShape`), `NormalizationData` (the
idiom list of service codes), `NormalizationAlignment` (the `NormalizationKind` of a span) and `Verbalizers` (digits,
cardinals, years, grouped digits). The shared values `Reading` and `ReadSpan` are declared in `Reading.cs` and owned by
`TextNormalizer`. `WordReadings.IsUpperLetters` is called back for the capitals of a vanity number; the model leaves
that call out so the dependencies stay acyclic.

**Callers**: `DecisionTable` (the digit, dotted and dashed groups, the phone readings before any group decides),
`NumericFacts` (the phone and ISBN shapes), `NumericReadings` (identifier digits for a contiguous set), `WordReadings`
and `DialectReadings` (identifier digits and dashed components of the numeric parts of a token) and the tests.
