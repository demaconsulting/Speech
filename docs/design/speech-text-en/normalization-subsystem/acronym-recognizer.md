### AcronymRecognizer

**Purpose**: Decide whether one token is an acronym or initialism that is spoken letter by letter, and give
its spoken form. The recognition is case-sensitive on purpose: `US` is the country, but `us` and `Us` are the
pronoun, and `IT` is the department, but `It` is the pronoun. Acronyms that are read as words (`NASA`,
`NATO`) are deliberately not listed and, because they contain a vowel, are left as written.

**Data Model**:

*The lexicon* is the embedded resource `acronyms.tsv`: UTF-8, LF, tab-separated, written from scratch by DEMA
Consulting, with the same comment, blank-line and header conventions as the abbreviation lexicon. Each data
line has three columns:

- `form`: The all-capital token exactly as written: one or more upper-case ASCII letters
- `spoken`: The letters spoken one by one, separated by single spaces (`F B I`); never empty
- `ambiguous`: `yes` when the form is also an ordinary English word in capitals (`US`, `IT`, `AM`): it is then left
  alone inside an all-capital sentence; otherwise `no`

The listed forms are US, USA, UK, EU, UN, UAE, FBI, CIA, NSA, IRS, DOJ, TV, PC, CEO, CFO, CTO, HR, PR, ID, IT, AI, ML,
API, URL, HTML, CSS, CLI, SQL, PDF, CPU, GPU, USB, LED, LCD, DVD, CD, GPS, ATM, SUV, DNA, RNA, HIV, MRI, AM, PM, BBC,
CNN, NBC, NPR, HBO, MBA, LLC, VIP, FAQ, ASAP, DIY, FYI, KIA, MIA, WIA, POW, DOA, AKA, GED, IRA, ETA, ICU, IED, EOD, WWI
and WWII; `US`, `IT`, `AM` and `POW` are marked ambiguous. `CLI` is listed for a reason of its own: its letters are
Roman numerals (`C`, `L`, `I`) and it has a vowel, so the rule for unlisted capitals leaves it a word (the guard that
protects `MIX`, `CIVIL` and `DID`), and only a listed form, which is checked first, reaches it; any other initialism
that has a vowel and is made only of numeral letters needs a row in the same way, and the guard itself is unchanged.
Only the all-capitals `CLI` is a row here: the recognizer matches every listed form in its exact case, so the lower-case
`cli` and the capitalized `Cli` are not recognized by this unit. No common English word is spelled `cli`, so by the
owner's decision they are also the initialism, and the abbreviation table spells them `C L I` (rows `cli` and `Cli`, see
*AbbreviationResolver Design*), which `TextNormalizer` consults before this recognizer; the case policy of the
recognizer is not widened for any other word. The last fourteen are initialisms with a vowel that the pronunciation
dictionary has as a word or a name (`KIA` the car brand, `MIA` and `IRA` names, `POW` and `GED` words, `AKA` read as a
word) or lacks; a reviewed list rather than a rule decides them, because no rule tells `KIA` from `NASA`. `WWI` and
`WWII` are in the table for their prefixed forms (`pre-WWII`, `post-WWI`) only: a standalone `WWII` is expanded to
`World War two` by the abbreviation table, which `TextNormalizer` consults before this recognizer, so the prefixed form
(spelled `pre W W I I`) and the standalone form differ, a documented inconsistency that a separate decision may resolve.
An unlisted capital word with a vowel that the dictionary also lacks is spelled by the phonemizer (see *WordPronouncer
Design* of `DemaConsulting.Speech.Phonemes.En`). `AcronymMatch(Spoken, TokenEndsWithPeriod, Plural, PrefixLength)` is
the result: the letters to speak, whether the token itself ends with the period of a dotted form, whether the token is
the plural of an initialism (its last character, a lower-case `s`, is not part of `Spoken`), and how many leading
characters are a lower-case prefix that stays as written (`3` for `pre-SCP`; the initialism then starts at the hyphen).

Fixed limits (code constants): an initialism has at least two and at most six upper-case letters, a
rule-spelled one at most five, a group beside an ampersand at most four, and a prefix at most eight.

**Key Methods**:

- **FromTsv(reader)**: parses a lexicon. It rejects, with an `InvalidDataException` that names the one-based
  line number, a wrong column count, a form that is empty or not entirely upper-case ASCII letters, an empty
  spoken text or one with surrounding whitespace, an ambiguity column other than `yes` or `no`, and a
  duplicate form. A null reader throws `ArgumentNullException`
- **Default**: the recognizer over the embedded lexicon, created once on first use under `Lazy<T>`
- **TryRecognize(token, sentenceIsAllCapitals, out match)**: applies the rules below in order and returns
  the first that matches; `sentenceIsAllCapitals` is the shouting guard the caller computed for the token's
  tokenizer sentence (for a listed ambiguous word it is also true inside a shouted run of capitals of a mixed
  sentence, see *TextNormalizer Design*)
- **IsAmbiguous(token)**: whether the token is a listed form flagged `ambiguous` (`US`, `IT`, `AM`, `POW`)
- **IsVowellessWord(token)**: whether the token (any letter case, two to five letters) is an ordinary English word
  without a vowel letter of a closed list (`BY`, `MY`, `WHY`, `TRY`, `SKY`, `GYM`, `HYMN`, `MYTH`, `HMM`, `SHH`, ...);
  the list is closed by nature of the rule (the English words with no `A E I O U` are a finite set and the unit has no
  dictionary). The caller leaves such a word as a word in a shouted run with two other evidence words
- **HasInitialismShape(token)**: whether a token of two to six capitals is listed, or has two to five capitals that
  are vowel-less or Roman-numeral-shaped, and is not a word of the vowel-less list; a capital word without that shape
  (`CHARLES`, `FOR`, `NASA`) or a vowel-less word of the list (`BY`, `TRY`) is the evidence of shouting that the run
  guard counts

**Rule order for one token**:

1. **Dotted letters** (`U.S.`, `U.S.A.`, `J.R.R.`, `p.m.`, and `U.S` without its final period): ASCII letters
   at even offsets and periods at odd offsets, at least two letters, and no other character. The spoken form
   upper-cases every letter and separates them with spaces (`U.S.A.` becomes `U S A`);
   `TokenEndsWithPeriod` says whether the final period is part of the token. The caller treats the form
   without its own period as an initialism only when the tokenizer split the period off as an adjacent token.
   Lexicon abbreviations such as `e.g.` and `Ph.D.` are matched by the abbreviation resolver first
2. **Ampersand initialisms** (`AT&T`, `R&D`, `Q&A`): groups of one to four capital ASCII letters joined by
   `&` (at least two groups), optionally followed by a possessive `'s` in any apostrophe style. The groups are
   spelled and joined by `" and "`: `AT&T` becomes `A T and T`, and `AT&T's` becomes `A T and T's`
3. **Listed forms**: an upper-case token of two to six capital ASCII letters that is in the lexicon is spoken
   as listed, unless it is marked ambiguous and the sentence is all capitals
4. **Rule-spelled forms**: an unlisted token of two to five capital ASCII letters is spelled letter by letter
   when the sentence is not all capitals, it contains none of A, E, I, O, U and it is not shaped like a Roman
   numeral (only the letters I, V, X, L, C, D, M). `NYC` and `HTTP` are spelled; `NASA`, `NATO`, a Roman-numeral
   shape such as `MMMM` and a single letter are not
5. **Plural of a plain form**: a token of two to six capital ASCII letters followed by one lower-case `s` (`SCPs`,
   `CDs`, `URLs`, `MPs`, `ATMs`, `ETAs`) is recognized exactly when the capitals are recognized by rules 3 and 4, so
   the plural of a listed or vowel-less initialism is built in. The decision for the stem never uses the shouting
   guard (a lower-case `s` shows that the sentence is not shouted). `Spoken` is the stem (`S C P`) and `Plural` is
   set; the caller speaks the stem and then the clitic `'s`, exactly as for the possessive (`S C P's`), so the
   phonemizer needs no rule of its own. The plural of an acronym read as a word (`NASAs`, `UFOs`), of a Roman-numeral
   shape (`MCs`), of a mixed-case form (`PhDs`, which the dictionary has) and of a single letter is not recognized
6. **Prefixed form** (`pre-SCP`, `anti-SCPs`, `ex-FBI`, `non-US`, `post-NSA`, `co-CEO`, `pre-WWII`): a prefix of one to
   eight ASCII letters with at least one lower-case letter (`pre`, `Pre`, `ex`; not an all-capital `T`), a hyphen and
   a tail that rules 3 to 5 recognize, with the shouting guard off for the tail (a lower-case prefix shows the
   sentence is not shouted). `PrefixLength` is the length of the prefix; the prefix stays as written, a word of its
   own, and the caller starts the initialism's span at the hyphen, so the spoken text is `pre S C P`, not a
   hyphenated compound whose capitals the phonemizer would run into a made-up word and whose hyphen before a number
   it would speak as a dash with a pause. An acronym read as a word (`anti-NATO`, `post-NASA`, `non-ASCII`), a
   mixed-case name (`Wi-Fi`, `X-Men`), a longer hyphenated chain (`anti-SCP-related`) and an all-capital prefix
   (`T-SQL`, `PRE-SCP`) are not recognized. A prefix before an identifier or a hyphenated number (`pre-SCP-035`,
   `pre-WW2`) is read by `AlphanumericTokenRecognizer.RecognizePrefixed`, which uses the same prefix test
7. **Side of a slash word pair**: `TextNormalizer` asks for each side of a pair of two or more ASCII letters on
   either side of one slash (`missing/KIA`, `KIA/WIA`, `DOA/POW`) the same question as for a token of its own, so
   rules 3 to 5 apply to the side with the shouting guard of its sentence; the tokenizer keeps the pair as one token,
   so without this the pair never reached the recognizer. No API changes: the caller passes the side's characters
8. Anything else is not an initialism

**Error Handling**: `FromTsv` throws `InvalidDataException` naming the line for a malformed table and
`ArgumentNullException` for a null reader. `Default` throws `InvalidDataException` if the embedded resource is
missing or malformed, a defective build that is deterministic and therefore cached by the `Lazy<T>`.
`TryRecognize` never throws: a token of any content, including an empty one or one with characters outside
the ASCII letters, simply is not recognized.

**Dependencies**: the framework only (resource loading and string handling).

**Callers**: `TextNormalizer` (rule 4, and rule 5 for the sides of a slash word pair), and the tests.
