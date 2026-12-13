### CueContext

**Purpose**: Give the rules of the decision table bounded access to the pieces around the piece being decided and
answer their cue questions from the word lists: "is the word before this number a year cue?", "does a counted noun
follow?", "does this piece start a sentence?". The unit keeps a rule's cost constant however long the text is, because a
cue is looked for within a fixed window only, and it keeps the cue words out of the code, because every cue word is a
row of the cue table (see *NormalizationData Design*). It decides nothing about a reading.

**Data Model**: `CueContext` is internal and sealed. One instance serves one normalization pass: it holds the word lists
(`Data`), the prepared text the pieces index (`Text`), the ascending pieces (`Count`, the indexer), one
sentence-start flag per piece, the day/month order of the pass (`DateOrder`, a `DateFieldOrder`) and a lazily allocated
array of the strings of the pieces asked for so far. It is created by `TextNormalizer` for each text, is not thread-safe
and needs none, because a pass is single-threaded. The window is `Window` = 3 pieces on either side, counting the
brackets and quotes that are skipped.

**Key Methods**:

- **Constructor(data, text, pieces, startsSentence, dateOrder)**: a null argument throws `ArgumentNullException`, and a
  flag list whose length is not the number of pieces throws `ArgumentException`
- **Previous(index)** and **Next(index)**: the index of the nearest word-like neighbor before or after a piece, or -1.
  The search takes at most `Window` steps: an opening or closing bracket or quote (`( ) [ ] { } " ' “ ” ‘ ’ « »`) is
  looked through and counts as a step, a piece that is not punctuation is the answer, and any other punctuation piece (a
  period, comma, colon, semicolon, `!` or `?`) ends the search with -1, as does the start or end of the text
- **PreviousIs(group, index)**: whether the word before a piece is a cue word of a group at the position before (or
  either side). An abbreviation and its period directly before the piece count as one cue word (`Hwy. 101`,
  `Vol. 3`, `c. 1500`): the piece two before is a plain word touching the period, and the word with or without the
  period is listed before the piece. An ordinary word and a period still end the window (`Eat. 101`)
- **NextIs(group, index)**: whether the word after a piece is a cue word of a group at the position after (or either
  side)
- **IsCue(group, neighbor, position)**: whether the piece at an index is a cue word of a group at a position; a negative
  index and a punctuation piece are never cues, and the word is matched in every case and may be a symbol such as `#`.
  A word listed for either side matches both positions
- **Is(group, index)** and **IsExact(group, index)**: whether a piece, of any shape (`@` too), is a listed word
  of a group at either position, in every case or exactly as listed (`Jr` is a name suffix and `jr` is not); an index
  outside the text is no piece and never a cue
- **Word(index)**: the characters of a piece as a string, created at most once per piece and only for a piece a rule
  tests against a list, so pieces that no rule looks at cost nothing; **SpanOf(index)** gives the characters without a
  copy
- **StartsSentence(index)**: whether the piece is the first of the text or where the tokenizer starts a sentence
- **TouchesNext(index)**: whether the next piece starts exactly where this one ends, as a word and its period do

**Error Handling**: invalid constructor arguments throw as above. `IsCue` answers false for a negative index and `Is`
and `IsExact` for an index outside the text; every other member needs an index of a piece of the text.

**Dependencies**: `SpanClassifier` (`Piece` and `PieceShape`) and `NormalizationData` (the cue table, `CueGroup`,
`CuePosition` and the exact-case list). The `DateFieldOrder` it carries is defined with the *TextNormalizer Design*
unit, which creates the context.

**Callers**: `TextNormalizer` (creates it), the decision table, its fact predicates and the reading builders (every cue
test), and the tests.
