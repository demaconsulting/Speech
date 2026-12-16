# Text Review Tool

A developer tool (never packed or shipped) that lets an agent find normalization and pronunciation problems in whole
stories at machine speed, instead of by listening. It reads text files, splits them into the sentences the Proofreader
plays (the Proofreader's own splitter, compiled into the tool, so the sentence numbers match), runs every sentence
through the English front end the Kokoro and Piper voices use (text analysis, then the library's `SentenceChunker`, then
the phonemizer) and prints only the risky rows as TSV. A `*.md` or `*.markdown` file is reduced to plain prose first, as
the Proofreader does. A 10,000-word story takes a few seconds.

## Commands

Run from the repository root; the script builds the tool quietly and incrementally first:

```pwsh
pwsh ./scripts/review.ps1 -File story.md                                  # TSV on stdout, counts by kind on stderr
pwsh ./scripts/review.ps1 -File a.txt,b.md -Out artifacts/review.tsv      # several files, TSV to a file
pwsh ./scripts/review.ps1 -File story.md -Threshold 0.95                  # heteronyms below 0.95 (default 0.8)
pwsh ./scripts/review.ps1 -File story.md -AllHeteronyms                   # every heteronym reading
pwsh ./scripts/review.ps1 -File story.md -All                             # debugging: every span, reading and word
```

Or directly: `dotnet run --project tools/DemaConsulting.Speech.TextReview -c Release -- <file>... [-o <file>]
[--threshold <0..1>] [--all-heteronyms] [--all] [--culture <name>]`. Exit codes: 0 success, 2 a usage or file error.
How an agent judges the rows and writes flags is in `docs/technical_overview/listening-loop.md`, "Machine review".

## Columns

`file`, `sentence_index` (one-based, the Proofreader's), `kind`, `span`, `source_text`, `reading`, `rule`, `phonemes`,
`phoneme_source`, `heteronym`, `confidence`, `sentence`. Offsets are sentence-relative UTF-16, end exclusive.

- `normalized`: a span read differently from how it is written (number, symbol, abbreviation, hyphenation, capitals).
  Filled: `span` (offsets), `source_text`, `reading` (the spoken words), `rule` (the rule id with the idea id).
- `guessed-pronunciation`: a word whose phones are not from the lexicon, corrections or additions. Filled: `span` (the
  word), `phonemes` (ARPAbet), `phoneme_source`.
- `heteronym`: a decision below the threshold (every one with `--all-heteronyms`). Filled: `span` (offsets),
  `source_text`, `heteronym` (the chosen sense and `(alt runner-up)`), `confidence`, `phonemes`, `phoneme_source`.
- `word`: every word (`--all` only). Filled: `span` (the word), `phonemes`, `phoneme_source`.

`phoneme_source` is the phonemizer's source: `Morphology` (derived from a listed stem by the morphology rules),
`Spelled` (a word the lexicon lacks, read by letter names), `Digits`, `LetterToSound` (the fallback letter-to-sound
model: a real guess), `Unsupported` (a token the phonemizer cannot speak), and for a heteronym `Reading` (the chosen
reading was applied) or the fallback source when it could not be. A single letter name from a spelled initialism is not
a guess row; its `normalized` row reports the spelling. A heteronym tagged `[SingleCandidate]` or `[Override]` had
nothing to decide (confidence 1) and appears only with `--all-heteronyms`.

A `normalized` row appears for every span whose spoken words differ from its text, so a story full of numbers has many;
the `rule` column says which decision to check. The tool changes no behavior of the normalizer, the phonemizer or the
voices; a confidently wrong heteronym (high `confidence`) is only visible with `--all-heteronyms` or a higher threshold.
