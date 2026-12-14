### WordReadings

**Purpose**: Build the readings of words that the decision table picks: Roman numerals, abbreviations and titles,
places and calendar words, Latin forms, initialisms and acronyms, plural and possessive forms of them, and letter and
digit tokens. The unit answers "how is this word said, and does its period end the sentence?" for rules that have
already decided what the word is; whether a piece is one of these is the decision table's question and is never asked
here (see *DecisionTable Design*). Which words are abbreviations, acronyms, places, months or cues is data (see
*NormalizationData Design*), so adding an entry needs no change here.

**Data Model**: `WordReadings` is internal, static, stateless and thread-safe. A *span reading* takes the `CueContext`
and the index of a word and returns a `Reading` (declared in `Reading.cs`, owned by the *TextNormalizer Design* unit)
or a `Try` method that returns whether the word has such a reading; the others return words or answer a question about
the pieces around a word. The only word sets in the code are two closed classes of function words that tell the article
`A` from a letter name (determiners, and grammar words and common verbs, after which a capital `A` of a title-case
phrase stays an article); the Roman numeral symbols are constants. The lists of abbreviations (with their guards, role
and default row), acronyms (with their mode: said as a word, spelled, or a respelled form), calendar words, places,
Latin forms, Roman numeral contexts and cue words are rows of the tables. The unit looks at the pieces around a word
only through the bounded window of the cue context; the scan for shouted text looks back at most 32 pieces (and twice
as far forward).

*Roman numerals.* A Roman numeral is accepted only in its canonical form, 1 to 3999, of at most 15 letters, in any
case (`IIII`, `VX`, `IC` and `MMMM` are letters). The context of a numeral is found from the one or two words before it
in the Roman context table: a head word or series name (`Chapter`, `Rocky`) makes it a cardinal, a ruler's name
(`Henry`, also a capitalized name after a ruler's name or title: `King Zog II`) a regnal ordinal with "the", and a name
or head whose letter stays a letter (`Malcolm X`, `size XL`) keeps the letters; an abbreviation with its period
before the
numeral counts as the head word (`Vol. II`), and a ruler's name before a comma still decides. A numeral with no context
is a number when it is `II`, `XI` or three or more letters, unless the word is on the non-numeral list or is an acronym
(`MIX`, `LIV`).

*Abbreviations.* The rows of an abbreviation form (with the period when the form is listed with one) are filtered by
their guards (the next word starts with a capital, a digit, a number or a date, the previous token is or is not a
number, a word stands before it); a guarded row is preferred to an unguarded one; where a prefix reading and a suffix
reading both pass (`Dr. Smith`, `Main Dr.`; `St. Louis`, `Main St.`) the words around decide, and when they do not
the default row of the form stands and the reading is marked ambiguous. The reading absorbs the touching period into
its span and carries the **role** (prefix, suffix, free, word or place) and the end of the period, which is what the
sentence-break policy uses to decide whether the period ends the sentence (see *SentenceBreakPolicy Design*); a street
type before a compass code never ends its sentence, and `No.` before a number or after "the" is "number" while the
ordinary word `No.` keeps its period and is not replaced. The same
holds for the other readings of this family: a month or weekday with its period (`Dec.`, `Mon.`, a weekday range
`Mon.-Fri.`), a state code after a city or before a ZIP code and a compass letter in an address (by the words around:
after a wind word a lower-case direction, before a name a capitalized one), a Latin or reference form (`e.g.`, `c/o`,
`et al.`, written as one span for each word so no span holds a space; a lone `c` only before a number), the meridiem
`p.m.` (its period never ends the sentence when a zone, a month or a weekday follows) and a lone `M` before a
magnitude of an earthquake. Inside shouted text the expansion keeps capitals (`DR.` is "DOCTOR").

*Initialisms.* An all-capital word is spelled letter by letter when the acronym list says so, said as written when the
list says it is a word, said in its respelled form when it has one, and otherwise by the fallback test: two letters, no
vowel, or a run of three consonants is spelled and a longer word with a vowel stays a word (in shouted text only a word
with no vowel is spelled). A sentence is *shouted* when it has at least three alphabetic pieces of two or more letters,
all in capitals; an ambiguous word of the lists stays a word there. A plural of an initialism says its letters and a
plain `s` (`CEOs` is "C E Os"; an initialism that ends in `S` or `X` and takes `es` is its letters with the last one
said as the plural of its name, `OSes` is "O Esses", because "Ses" is read as a word, R53), a possessive keeps its
apostrophe, dotted capitals (`U.S.`, `R.N.`) and a single capital with its period before a name (`J. Smith`) are
letters, a lone capital `A` that labels a noun (`Plan A`, `the answer is A`) is the letter name (the text stays and a
one-letter spelled span makes a backend say the letter), letters joined by `/` or `&` say "slash", "or", "over" or "and"
by their kind (a slash pair whose parts are all switch-state words of the compound list, kind `state`, such as `ON/OFF`
or `YES/NO`, is read as those words, not spelled, R53), and a token of letters and digits is read by its parts (capitals
spelled or as listed, digit runs by the identifier reading, lower-case and capitalized words as written, a
consonant-only group beside digits as an initialism).

**Key Methods**:

- **TryRoman(letters, out value)**, **IsRomanLetters**, **RomanContext(cue, index)**, **IsPlainNumeral**,
  **RomanWords(value, regnal)**: the numeral parser, its context and words
- **TryAbbreviation(cue, index, shouted)**, **TryCalendar**, **TryWeekdayRange**, **TryPlace**, **TryLatin**,
  **TryMagnitude**, **TryCompound**, **MeridiemRole**: the abbreviation readings; **Abbreviation(...)** builds the span
  and role they share
- **IsShouted**, **IsShoutedSentence**, **SpellRun**, **SpellOrKeep**, **IsSpelledByFallback**, **PluralLetters**,
  **TryDottedLetters**, **TryInitial**, **TryLetterLabel**, **LetterDigitWords**: the initialism readings
- **PeriodEnd**, **WordAfter**, **IsNameWord**, **IsUpperLetters**, **IsInitial**, **FollowsTitleOrInitial**: the
  small questions about the pieces around a word that the decision table also asks

**Error Handling**: no member throws for a well-formed context: a word with no reading returns `false`, `null` or a
reading that changes nothing, and the decision table then applies the default of its group.

**Dependencies**: `CueContext` (the pieces and the cue words), `SpanClassifier` (`Piece` and `PieceShape`),
`NormalizationData` (abbreviations, acronyms, calendar words, places, Latin forms, Roman contexts and cue words),
`NormalizationAlignment` (the `NormalizationKind` of a span), `Verbalizers` (letters, cardinals and ordinals) and
`TechnicalReadings` (identifier digits and dashed components inside a letter-digit token). The shared values `Reading`
and `ReadSpan` are declared in `Reading.cs` and owned by `TextNormalizer`; the abbreviation role is a record of the
word lists. A few members call back into units that depend on this one (`DialectReadings` for a protocol version and a
weekday range, and the pure facts of `DecisionTable`); the model leaves those calls out so the dependencies stay
acyclic.

**Callers**: `DecisionTable` (the Roman, abbreviation, apostrophe s and letter-digit groups, and `WordFacts`),
`NumericReadings` (the role of a meridiem's period), `DialectReadings` (letter parts, initialisms and numerals inside
tokens) and the tests.
