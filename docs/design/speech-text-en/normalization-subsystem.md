## NormalizationSubsystem Design

![NormalizationSubsystem Structure](TextEnNormalizationSubsystemView.svg)

### Overview

The SpeechTextEn NormalizationSubsystem decides which spans of an English text are spoken differently from how they are
written (numbers, dates, times, currency, measures, abbreviations, acronyms and initialisms, symbols and marks, web
addresses, code and identifiers, Roman numerals and invisible characters) and records the decisions as spans with their
spoken replacements, together with the sentence-break edits that follow from them. It never rewrites the text, never
consults the part-of-speech tagger and never reads the culture. Host-supplied pronunciation overrides arrive as token
directives that the subsystem applies before any built-in rule (rule 0).

The subsystem is a pipeline of small stages around **one decision table**. Its specification is a document, not the
code: `data/normalization-examples/IDEAS.md` lists the ideas (I-01 to I-67), the ordered rule groups of the decision
table (T-00 to T-18) and the data lists (L-01 to L-24), and `data/normalization-examples/CONVENTIONS.md` holds the
owner's decisions on how written English is read aloud. The labeled corpus `examples.tsv` of the same folder is the
acceptance evidence. It contains the following units:

- **TextNormalizer**: the internal entry and orchestrator; one left-to-right pass over the pieces of a text applies the
  user directives (rule 0), asks the decision table for a reading at each piece, and emits the spans of the reading
  through the alignment builder with the separating spaces, the sentence capital and the chunk-safety rule A5'. It also
  owns the `Reading` values, `ChunkSafety` and the `DateFieldOrder` of the culture
- **SpanClassifier**: stages 1 and 2 of the pipeline: `TextPreparer` folds look-alike characters and finds the invisible
  characters, and the classifier cuts the text into pieces and states the shape of each (digit groups, dotted, dashed
  and slashed numbers, words in several cases, web addresses, paths, tags and so on); it states shape only, never
  meaning
- **CueContext**: stage 3: bounded-window access (three pieces either side) to the pieces around the one being decided,
  and the cue-list tests over the data lists ("is the word before this number a year cue?")
- **DecisionTable**: stage 4: the ordered rule blocks T-00 to T-18, one method per group of the catalog, the first
  matching rule wins and the last rule of a group is its default, plus the named predicates (`NumericFacts`,
  `WordFacts`) and the number-piece parser (`NumericPiece`) that give the conditions of a rule their names
- **NumericReadings**, **TechnicalReadings**, **WordReadings** and **DialectReadings**: the reading builders: they
  build the words and the spans of a reading once a rule has decided it (numbers, dates, times, money and measures;
  versions, IP addresses, phone numbers and identifier groups; Roman numerals, abbreviations, initialisms and plurals;
  URLs, paths, code words, markup, marks and symbols, camel-case words and formulas)
- **Verbalizers**: the shared ways of speaking numbers, letters and separators that every reading calls (cardinal,
  digits with the one zero rule, pairs, grouped digits, year, ordinal, decimal, fraction, currency, unit, letters,
  separators and the capital of a sentence start), so that one rule has one implementation
- **NormalizationData**: the word lists as data: 22 embedded tab-separated tables (`Resources/normalization/*.tsv`),
  read by a strict loader, validated once and indexed for fast lookup
- **SentenceBreakPolicy**: turns the role of an abbreviation reading into the period decision and the forced and
  suppressed sentence breaks; it also hosts the `CliticClassifier`, which records the role of each clitic on request
- **NormalizationAlignment**: the alignment model: the public `NormalizationKind` and `CliticKind` enumerations, the
  token, span, pronunciation-mark and directive values (a span carries the idea and the rule that produced it), the
  `AlignedTextBuilder` that enforces the alignment contract and the immutable `AlignedText` result

### Interfaces

The subsystem exposes only the `NormalizationKind` and `CliticKind` enumerations publicly, in the
`DemaConsulting.Speech.Text.En.NormalizationSubsystem` namespace; they are declared in `NormalizationAlignment.cs`
because the public analysis result of the AnalysisSubsystem names them. Everything else is internal. The analyzer calls
`TextNormalizer.Normalize(text, tokens, classifyClitics, cancellationToken, directives, dateOrder)` on the shared
`TextNormalizer.Default` with the neutralized text, the token offsets (with the tokenizer's sentence starts), the
possibly empty token directives of the host's pronunciation overrides and the `DateFieldOrder` (month first or day
first) that it resolved from the host's culture with `DateFieldOrders.Of`. It reads the returned `AlignedText`: the
spans (each with its kind, spelled flag, idea id and rule id), the pronunciation marks, the forced and suppressed breaks
with `ReconcileBreaks`, the clitic marks, the ambiguity and numeric-fallback counts and the counts of overrides applied
and ignored.

The subsystem consumes nothing but the Speech library's `TextAnalysisConventions` (for the tag placeholder character)
and the framework: its production code does not reference the `DemaConsulting.PartOfSpeech` package, the analyzer, the
override dictionary, the diagnostics reporter or the options. A directive is a plain value (token index, kind, optional
text), so the dictionary and its matching rules stay entirely in the AnalysisSubsystem. Only the tests use the real
tokenizer of the OTS package (see *PartOfSpeech Design*), through a test helper, to produce the token offsets the
analyzer would supply. The word lists are embedded resources of the library assembly, read through
`NormalizationData.Default`.

### Design

**Pipeline.** `TextNormalizer.Normalize` validates its arguments and then runs five stages. (1) **Prepare**:
`TextPreparer` folds full-width, other-script and minus-sign look-alikes one UTF-16 unit for one unit, so the folded
view has the offsets of the original, and records the invisible characters as runs. (2) **Classify**: `SpanClassifier`
cuts the view into pieces: each whitespace-delimited chunk loses its opening brackets and quotes and its trailing
punctuation as single-character pieces, and the core gets one `PieceShape` decided by its characters alone. (3)
**Cues**: a `CueContext` over the pieces answers cue questions from at most three pieces either side. (4) **Decide**:
for each piece `DecisionTable.Decide` routes the shape to one group of rules, tests the rules of the group in order and
returns the `Reading` of the first rule that matches; the reading builders and the verbalizers supply the words. (5)
**Emit**: the pass adds the spans of the reading to the `AlignedTextBuilder`, which enforces the alignment contract.

**One decision table.** All competition between readings of the same text is settled in one place: a group of
`DecisionTable` for each of the groups T-00 to T-18 of the catalog (numeric date test; bare digit groups; identifier
digits; dotted, dashed, slashed and colon groups; times signs and exponents; a letter or short word after a number;
Roman numerals; abbreviation, initialism or word; hyphens; marks, brackets and symbols; a month word that may be a plain
word; dialects: URL, code, markup and prose; currency, percent and measure; apostrophe s; letter-digit tokens; camel and
Pascal case words). Each rule is an `if` on a named predicate that returns a `Reading` carrying the idea (`I-37`) and
the rule (`T-05.6`) that produced it; the order of the blocks is the precedence and the last block of a group,
`T-xx.default`, always applies. A rule tests only a cue that the text itself contains (a word, a shape or a value
range), never how common a reading is. The code mirrors the catalog one to one, and `SpecConsistencyTests` fails when
the rule ids or idea ids of the code and the corpus differ from those of `IDEAS.md`.

**Every span records its origin.** A span of the result carries the idea and the rule that produced it: an idea of the
catalog (`I-25`) with a table rule (`T-00.2`), a prepare-stage character rule (`P-01` for a dropped invisible character,
`P-02` for a joiner spoken as one space) or a user directive (`D-0`). The command-line `analyze --explain` and the tests
read them, so a reading that surprises a user can be traced to one rule of the catalog.

**Maintainer rule.** A new case is one of three things: a **data edit** (a row in a table of `Resources/normalization`:
an acronym, an abbreviation, a unit, a currency, a cue word, a place; no code change), a **convention** (a decision in
`CONVENTIONS.md` that moves a label), or a **decision-table rule** (a new block in a group of `DecisionTable`, with its
idea and rule documented in `IDEAS.md` first). Nothing else decides a reading: no reading is added in a reading builder
that no rule of the table calls.

**Directives.** A user directive for a token is rule 0 (`D-0`) and wins over every reading of the table for the spoken
form, while the sentence-break edits the token's reading would have made are still made, so a directive never changes a
sentence break. A directive for a token that an earlier multi-piece reading consumed is ignored and counted.

**Sentence breaks.** `SentenceBreakPolicy` receives the abbreviation role of a reading (prefix, suffix, free, word,
place) and decides whether the period is absorbed into the span (a title: its period never ends a sentence, so a
tokenizer break after it is suppressed) or stays outside it as the sentence's period (a suffix or word reading that is
last in its sentence, where a capitalized next word gets a forced break). Month and weekday abbreviations and units such
as `ft.` use the same rule.

**Chunk safety and letter runs.** The speech chunker cuts at white space and at `,`, `;` and `:` without looking at the
text, so a span never covers white space, a semicolon, or a comma or colon that is not between two ASCII digits or the
colon of a scheme or a drive (rule
A5'): the `ChunkSafety` check of the pass cuts a code-like reading at such a character (the colon of `a: b` stays as
written, outside every span) and leaves any other reading as written. A replacement that mixes words and spelled letters
(`Q and A`, `five P M`) is split by `Verbalizers.SplitLetterRuns` so that each run of letters is its own spelled span.

**Unit collaboration.** `TextNormalizer` is the only unit that adds to the builder and the only one that knows the
contract; it depends on the classifier, the cue context, the decision table and the policy. `DecisionTable` depends on
the cue context, the data and the four reading builders and decides only; a reading builder takes the pieces it is given
and returns words, using `Verbalizers` for every number and letter and `NormalizationData` for every word list.
`Verbalizers` knows nothing of pieces: it turns validated ASCII digits and listed forms into words.
`NormalizationAlignment` is the passive model that all of them share.

**Concurrency, linearity and culture.** Every unit is immutable after construction or stateless; the default
`NormalizationData` and the default `TextNormalizer` are created under `Lazy<T>` with `ExecutionAndPublication`, a load
failure (a defective embedded table is a defective build) is deterministic and cached, and the per-request state of a
pass lives in a `ref struct` on the caller's stack, so one normalizer serves any number of concurrent requests. Every
rule looks at a constant number of pieces around the piece it decides, the classifier reads each character a constant
number of times, no unit uses a regular expression over the text and the pass checks the cancellation token every 256
pieces, so the pass is linear in the length of the text, also for repetitions and one huge token; a numeric piece
beyond the documented size is left as written and counted as a numeric fallback. No unit uses a culture-sensitive parse,
format, case change or comparison; the only culture input is the `DateFieldOrder` that the caller resolves, and only the
ASCII digits are read as digits.

**Resources.** The word lists are written for this package by DEMA Consulting under its MIT License. They are plain
tab-separated text, so a non-programmer can review them; the file format and every table are documented in
*NormalizationData Design*.
