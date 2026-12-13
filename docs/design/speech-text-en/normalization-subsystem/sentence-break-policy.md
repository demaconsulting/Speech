### SentenceBreakPolicy

**Purpose**: Reconcile the sentence ends of the tokenizer with how the normalizer read an abbreviation, and classify the
grammatical role of clitics. The unit has two independent responsibilities that share the word "token level": the
**sentence-break policy** (`SentenceBreakPolicy`) turns the role of an abbreviation reading into the period decision and
the break edits that the alignment contract needs, and the **clitic classifier** (`CliticClassifier`) records the
role of each clitic token (`'s`, `n't`, `'ll`) for the detailed analysis. Neither changes the spoken text.

**Data Model**: both classes are internal, static and stateless, so they are thread-safe. They read tokens
(`NormalizationToken`, with the `StartsSentence` flag) and write to the `AlignedTextBuilder` of the pass. The
role of an abbreviation is the `AbbreviationRole` of its row in the abbreviation table: `Prefix` (precedes a name or a
number, `Dr. Smith`), `Suffix` (follows a name or street, `Main St.`), `Free` (either way, `etc.`), `Word` (the ordinary
word that has a real period, `No.` in "No. I don't") and `Place` (part of a place name, `St. Louis`). The context words
of the clitic classifier are the rows of the clitic table, by `CliticRole`: contraction hosts, words that make a
following `'s` mean *has*, words that make a noun's `'s` a contraction, adverbs skipped after `'s` and after `'d`, and
words that make `'d` mean *had*.

**Key Methods**:

The sentence-break policy has these methods:

- **Apply(text, tokens, periodEnd, role, continuesName, builder)**: for an abbreviation whose period ends at
  `periodEnd`, makes the break edits and returns whether the period ends the sentence and so stays outside the
  abbreviation's span (`true`), or is consumed into it (`false`). It finds the first token after the period that is not
  a single closing bracket or quote and remembers where the tokenizer started a sentence, if anywhere; the sentence
  ends when there is no following token or the tokenizer started one there. Then, by effective role:
  - *Prefix*: a title never ends a sentence; the period is consumed and a tokenizer break after it is suppressed
    (`SuppressBreak`)
  - *Suffix* and *Word*: when no sentence ends there and the next token starts with a capital, a break is forced there
    (`ForceBreak`) and the period is kept; otherwise the period is kept when the sentence ends and consumed when not
  - *Free* and *Place*: the tokenizer's opinion decides; the period is kept when the sentence ends
  - A name suffix or credential directly followed by another (`Jr. Ph.D.`, `continuesName`) behaves like a prefix, and
    so does any role except *Word* when a digit starts the next token (`Hwy. 101`), because a number after
    the period belongs to the abbreviation's sentence; after the word reading (`May. 5 people`) a sentence may end
- **FirstTokenAtOrAfter(tokens, offset)** (internal): binary search for the index of the first token that starts at or
  after an offset, or the number of tokens; the normalizer also uses it to find sentence starts. The policy only reads
  tokens to find where the tokenizer put a sentence start

The clitic classifier has these methods:

- **Mark(data, text, tokens, directives, builder)**: records one `CliticMark` for every clitic token, in order. A token
  that a directive names is skipped, because a directive wins over every rule
- **TryGetClitic(span, out kind)**: recognizes a token by its spelling, in any apostrophe style (`IsApostrophe`: U+0027,
  U+2018, U+2019, U+201B, U+02BC) and any case: `n't` is *Not*, `'re` *Are*, `'ve` *Have*, `'ll` *Will*, `'m` *Am*, and
  `'s` and `'d` are provisionally *Is* and *Would*. A whole word such as `don't` is not a clitic token
- **Provisional roles**: `'d` is *Had* when the next word, after skipping at most one adverb of the
  *skip after 'd* list, is a *had follower*, otherwise *Would*. `'s` is *Us* after `let`; otherwise it is a contraction
  when the host (the previous token, if it touches the clitic and starts with a letter) is a *contraction host*, or the
  next word (after skipping at most one adverb of the *skip after 's* list) is a *possessive next* word or has at least
  five characters and ends in `ing`; a contraction is *Has* before a *has follower* and *Is* otherwise, and
  anything else is *Possessive*. The next word is the following token only when it is a word that does not start a
  tokenizer sentence. The classification is lexical and never uses a part-of-speech tag; a miss falls back to possessive
  and to *would*, and a known limit is that a noun followed by a word in `-ing` reads as a contraction

**Error Handling**: `Apply` throws `ArgumentNullException` for a null text or builder, and `Mark` for a null word list,
text or builder. Anything the lists do not know is a defined result (the fallbacks above), never an error. The builder
rejects a break edit that is not on a token start, so a defective edit fails loudly.

**Dependencies**: `NormalizationAlignment` (`NormalizationToken`, `TokenDirective`, `CliticMark`, `CliticKind` and
`AlignedTextBuilder`) and `NormalizationData` (`AbbreviationRole`, the clitic word lists).

**Callers**: `TextNormalizer` (`Apply` for every abbreviation reading and a directive token, `Mark` when clitics
are asked for, `FirstTokenAtOrAfter` for sentence starts) and the tests.
