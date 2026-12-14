# Normalization examples

`examples.tsv` is a corpus of English text-normalization examples for DemaConsulting.Speech. It is **evidence for a
future rewrite** of the normalizer (`src/DemaConsulting.Speech.Text.En`): the examples are the truth, the current code
is not. Real-text and generated examples were added to the tests' examples; ideas and patterns are derived from them,
and the normalizer is rewritten from those ideas. The labels follow the owner's decisions in
[CONVENTIONS.md](CONVENTIONS.md), which is the specification seed for that rewrite. The ideas themselves are in
[IDEAS.md](IDEAS.md); the `ideas` column of `examples.tsv` and `ideas-review.tsv` tie every example to them.

## Labeling standard

Normalization turns written English into the words a careful **American** reader would say aloud, so the voice never
has to guess. Read as a person would (context decides: `1990` the year versus "1990 people"; `Dr.` Doctor versus
Drive); when context cannot decide, take the most common reading; never lose meaning (digits, signs, units and
identifiers survive). Normalization owns numbers and numeric expressions, symbols, abbreviations,
acronyms/initialisms and special tokens (URLs, e-mail addresses, IP addresses, versions, identifiers). Word
pronunciation and heteronyms are not its job, so they are not labeled here.

## File format

`examples.tsv` is UTF-8, LF line ends, tab separated, with a header line and one example per row. A tab, line break or
backslash inside a cell is written `\t`, `\n`, `\\`; a character that is invisible, a control, a space other than
U+0020, a combining mark or a lone surrogate is written `\uXXXX` (as in the golden files under
`test/DemaConsulting.Speech.Text.En.Tests/TestData`).

| Column | Meaning |
| ------ | ------- |
| `id` | Stable id, `ex-000001` and up; never reused. |
| `input` | A natural sentence (not a bare token). |
| `ideal` | The FINAL ideal spoken text of the whole sentence per the labeling standard and the conventions. |
| `tags` | One or more category tags, comma separated. |
| `source` | Test method, golden row, finding id (`L122-17`), `class:<id>` or table entry. |
| `status` | Where the example came from (below). |
| `current` | What the current normalizer speaks for `input`, written by the snapshot test. |
| `note` | Optional: why the example exists or the lesson; `question:` marks an open question. |
| `basis` | Why `ideal` is what it is (below). |
| `ideas` | The ideas of [IDEAS.md](IDEAS.md) that produce `ideal` (below). |

### Basis values

Two labelers (the author and a second, blind model) labeled every input; the disagreements were classified, the owner
decided the convention questions (`CONVENTIONS.md`), and the final `ideal` was set for every row under them.

- `agreed`: both labelers agreed and no convention changed the reading.
- `convention:Qn` or `convention:Rn`: a decision of `CONVENTIONS.md` (round 1 `Q1` to `Q35`, round 2 `R1` to `R30`,
  technical decisions `R31` to `R43`, owner decisions `R44` to `R52`) decided or changed the label; several decisions
  are joined with `+` (`convention:Q5+Q8b`, `convention:Q26+R16`).
- `resolved`: the labelers disagreed because one of them erred; the correct reading was taken.
- `judged`: an unclear row, decided by the principles with no specific decision applying.

### Status values

- `test-labeled`: the expected value was taken from a test or golden file (the test's expectation of the token,
  placed in the whole sentence). The test may encode today's behavior, so `ideal` can still differ from the
  labeling standard: the note then says so.
- `finding`: from the listening archive (`data/listening`), using the replay sentence and the accepted reading.
- `needs-label`: the sources give no usable expectation (for example a test only says a token is left alone); the
  `ideal` is a best guess.
- `real-labeled`: a sentence taken (shortened where needed) from a real, license-clean text recorded in
  `SOURCES.md`, labeled by the author of this file per the labeling standard; the `source` column starts with the
  source id of `SOURCES.md`.
- `model-authored`: a sentence written for this file in the style of AI-assistant technical prose (status reports,
  pull request descriptions, explanations), labeled by its author.
- `generated`: a systematic variation written to probe where the reading of a pattern changes (see below); the
  `source` is `GEN:<family>`.

### Notes

A note says why the example exists or what it teaches (for example `pair[Y01]: year after "in"`). A note starting with
`question:` flags a case no decision answers, for the owner to judge; a note starting with `decided Rn:` was such a
question until the round-2 decision `Rn` answered it. The `disagree:` notes of the earlier steps are
gone: the final `ideal` is settled, so a difference from `current` is simply the gap the rewrite has to close.

### Tags

Open vocabulary, separated by commas: `cardinal`, `ordinal`, `decimal`, `fraction`, `negative`, `date`, `time`, `year`,
`decade`, `century`, `currency`, `percent`, `measure`, `dimension`, `range`, `score`, `phone`, `ip`, `version`,
`identifier`, `roman`, `acronym`, `initialism`, `abbreviation`, `title`, `address`, `letter-label`, `url`, `email`,
`hashtag`, `symbol`, `math`, `shouted`, `plain` (nothing to normalize: the text must stay as it is), `punctuation`, and
`invisible` (invisible and zero-width characters). Real text added `temperature`, `coordinate`, `duration`, `filesize`,
`path`, `command`, `code`, `hash`, `markup`, `table`, `formula` and `list-marker`; the generated variations added
`ratio` (a colon or slash ratio such as 16:9). Add a tag when a new category is needed and list it here.

## Sources

- The golden files `normalization-cases.tsv` and `number-cases.tsv` (the latter retired from the test project once this
  corpus superseded it; the `source` column still names its rows) (rows whose input is a bare token or fragment are
  placed in a short neutral carrier sentence such as `She wrote <token> on the sign.`; rows whose point is the end of
  the text keep the token last; the tag placeholder and empty-text rows are skipped).
- Every test in `NormalizationSubsystem/*.cs` (recognizer tests became sentences, predicate tests became sentences
  where the predicate matters) and the normalization-relevant cases of `AnalysisSubsystem/*.cs`,
  `SpeechTextEnTests.cs` and `overrides-cases.tsv`.
- `data/listening/findings.tsv` and `classes.tsv`, and the sentences of the Phonemes.En golden file with
  normalizable content.
- A representative sample of `abbreviations.tsv` and `acronyms.tsv` of the library's resources.
- Real text (rows from `real-labeled` sources, listed with URL or path and license basis in `SOURCES.md`): US federal
  government works (NASA, the National Weather Service, NIST, USGS, BLS, the Federal Register, CDC), Project
  Gutenberg books (US public domain), and this repository's own documentation. Sentences are extracted for variety, not
  volume, and may be shortened; no source text is reproduced at length.
- Model-authored sentences: AI-assistant style technical prose (status reports, pull request descriptions,
  explanations) written for this file.

Identical inputs appear once. Test-derived rows whose test fixes only a number reading may carry an `ideal` that adds
the author's reading of the rest of the sentence; their note says so.

## Generated variations

Rows with the status `generated` (source `GEN:<family>`) probe where the reading of a pattern changes. Every note names
the kind of probe and a group id shared by the rows of one set: `pair[Y01]` (a minimal pair or set: the same token in
different contexts with different readings; the members are consecutive rows), `counter` (looks like the pattern but
is not), `format` (spacing, case, separators, punctuation and position around one reading), `limit` (sizes and
boundary values) and `probe` (other informative neighbors). The families are `num-year`, `num-cardinal`,
`ratio-fraction`, `symbols`, `abbreviation`, `address-state`, `acronym`, `roman-identifier`, `time-date`, `measure`,
`money-phone-net`, `url-code` and `misc-real`.

## Ideas

[IDEAS.md](IDEAS.md) is the catalog of the simple ideas (67, in pipeline order) that explain the `ideal` labels,
with the Decision table that settles every competition between ideas, the data lists they need, the gaps and the
open questions for the owner. The
`ideas` column of `examples.tsv` lists the ideas that produce each `ideal`, joined with `+` in the order they apply (for
example `I-22+I-53`); `none` means the input needs no change and `gap` means no idea explains the row. It was
assigned by judgment, example by example, and is a review result, not a test expectation: the
snapshot test only checks its format. `ideas-review.tsv` lists the rows the review flagged (`id`, `flag`, `comment`):

- `conflict`: two ideas could claim the same text; a rule of the Decision table decides and the label follows it.
- `misfit`: the label deviates from the rule of the idea or from the majority labeling of the same pattern; the
  comment names the group of the open question.
- `partial`: the ideas explain most of the sentence, a small part needs a rule or list entry that does not exist yet.
- `gap`: no idea explains the change (the `ideas` value is `gap`).

## Acceptance test

`NormalizationSubsystem/NormalizationExamplesTests.cs` normalizes every `input` (the real tokenizer, then the spans
applied, as in the golden-file test) and asserts that the result equals the `ideal` column (compared as speech: runs of
plain spaces count as one), except for the rows listed in `known-deviations.tsv` (a header `id` and `reason`, then one
tab-separated line per row: a unique id of `examples.tsv` and a non-empty one-line reason). The test asserts exactly
that set: every row that is not listed matches its ideal, and every listed row still deviates, so a stale entry fails
the test and says to remove it. The exact-match rate (target 97%) is reported in the failure message only. The `current`
column records what the shipped normalizer speaks for every input; after an intended change, refresh the column and
review the diff:

```powershell
$env:SPEECH_UPDATE_EXAMPLES = '1'
dotnet test test/DemaConsulting.Speech.Text.En.Tests -f net10.0 --filter-method "*NormalizationExamples*"
Remove-Item Env:SPEECH_UPDATE_EXAMPLES
```

Only the `current` column is rewritten. When a new example is added, leave `current` empty and run the refresh. An input
the normalizer throws on is recorded as `!EXCEPTION <TypeName>` and is a deviation.

## Maintainer workflow for a new case

A case nobody has seen yet goes through the same path every time. The longer version, with the listening archive, is in
the technical overview chapter "The Listening-Improvement Loop".

1. **Record the finding** (the listening archive, `data/listening`, or a note with the sentence and the reading that
   was expected).
2. **Add rows** to `examples.tsv`: the sentence with its `ideal`, two or three counter-examples that must stay
   unchanged, and the `ideas` and `basis` columns. Take the highest id plus one (an id is never reused) and leave
   `current` empty.
3. **Classify the fix**:
   - **(a) Data edit**: a row in a list of `src/DemaConsulting.Speech.Text.En/Resources/normalization/*.tsv`, with no
     code change. Example: the unlisted agency `USDA` would be read as a word; the row
     `USDA<TAB>U S D A<TAB>letters<TAB>no<TAB>exact` in `acronyms.tsv`, like the `EPA` row, spells it.
   - **(b) New owner convention**: a decision in [CONVENTIONS.md](CONVENTIONS.md) that changes labels, a `### Rn:` block
     with a **Decision** and **Examples**; the next free number is `R53`. Example: `R49`, a line-start `#` before a
     space is a silent heading marker (`# 5 Results` is `Five Results`); the relabeled rows get `convention:R49`.
   - **(c) New decision-table rule**: a named predicate in `NumericFacts` or `WordFacts`, a reading in the `*Readings`
     files and the rule block in `DecisionTable.cs`, described in [IDEAS.md](IDEAS.md) with its precedence. Example:
     rule `T-01.2` (a round hundred before a counted noun is "N hundred": `1500 people` is `fifteen hundred people`)
     is the predicate `NumericFacts.IsRoundHundred` with `IsCountedAfter`, the words of `Verbalizers.Grouped`, and
     the block `if (round && counted) return Spoken(piece, "I-61", "T-01.2", ...)` in `DecisionTable.BareDigits`,
     before `T-01.3` because the first matching block wins. `SpecConsistencyTests` keeps the rule ids of the code and
     of `IDEAS.md` equal.
4. **Run the corpus test** (command above). Its failure names exactly the rows that changed or still deviate.
5. **Rows that cannot be matched** without a one-off hack go to `known-deviations.tsv` with a one-line reason; a stale
   entry fails the test.
6. **Explain**: `speech-cli analyze --explain --text "..."` prints which idea and rule fired for each span and why a
   heteronym got its reading. Last, refresh the `current` column with `SPEECH_UPDATE_EXAMPLES=1` and review the diff.

## Holdout

`holdout.tsv` lists 10% of the rows (seeded random sample, method in its header) that are never used to tune the
normalizer: do not read them while writing rules. The developer report (`SPEECH_EXAMPLES_REPORT=1`) prints their
exact-match rate separately, so over-fitting to the other rows shows.
