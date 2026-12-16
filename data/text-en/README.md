<!-- markdownlint-disable MD013 MD060 table-too-wide -->

# Text.En Heteronym Data

License: CC0-1.0 AND CC-BY-3.0-US AND Public-Domain

Training, development and holdout data, the reading inventory and the provenance records for the English heteronym
classifier of `DemaConsulting.Speech.Text.En`. A *heteronym reading* is one pronunciation of a written word (`record` as a
noun or as a verb, `read` in the past or the present). The classifier picks the reading of every ambiguous word in context;
this folder holds what it is trained on and checked against. Everything here is open data with its license and provenance
recorded per file and per row. Nothing here is legal advice.

## Contents

| File | Rows | What | License |
| --- | ---: | --- | --- |
| [readings.tsv](readings.tsv) | 398 | inventory v1.1 and the lemma `id`: one row per reading (`reading_id lemma pos_hint description status`), 208 lemmas: the 318 readings of the 162 WHD homographs plus 77 extension readings and the 3 readings of `id` | CC0-1.0 |
| [forms.tsv](forms.tsv) | 863 | candidate readings per surface form (`form reading_id kind`): 506 forms | CC0-1.0 |
| [whd-mapping.tsv](whd-mapping.tsv) | 326 | id-to-id mapping `whd_wordid reading_id` for the external evaluation (ids only, no text, no IPA, no gloss) | CC0-1.0 |
| [bench-mapping.tsv](bench-mapping.tsv) | 60 | id-to-id mapping `bench_key reading_id` for the external evaluation: the benchmark's own reading key of a word to our reading id (ids only, no text, no IPA, no gloss) | CC0-1.0 |
| [train.tsv](train.tsv) | 20,610 | training rows: 13,809 synthetic (9,242 first round, 3,172 second round, 650 third round, 521 fourth round, fifth to ninth batch), 1,621 LLM-labeled natural, 5,180 UPOS-derived natural | per row (`license` column) |
| [dev.tsv](dev.tsv) | 3,341 | development rows (model selection): 2,040 synthetic, 317 LLM-labeled natural, 984 UPOS-derived natural | per row |
| [holdout-natural.tsv](holdout-natural.tsv) | 1,167 | natural rows reserved for the final accuracy gate, document-separated; never used for training or model selection (283 LLM-labeled, 884 UPOS-derived) | per row |
| [holdout-independent.tsv](holdout-independent.tsv) | 1,972 | test-only rows, 5 per reading (2 for `jesus.spanish`), written blind by a different model family than the training data | CC0-1.0 |
| [harvest-provenance.tsv](harvest-provenance.tsv) | 9,269 | per natural row: source document, PartOfSpeech corpus, sentence id, label method (`upos` or `llm`) | CC0-1.0 |
| [synthetic-provenance.tsv](synthetic-provenance.tsv) | 15,849 | per synthetic row: generation batch, template (split unit), id in the first-round spike | CC0-1.0 |
| [exclusions.tsv](exclusions.tsv) | 70 | rows and candidates removed (evaluation-set overlap, audit and holdout-review drops, template conflicts, one skipped by the labeler) with reason | CC0-1.0 |
| [gaps-v4.tsv](gaps-v4.tsv) | 398 | per reading: train natural/synthetic, dev, holdouts, synthetic and natural rows still needed | CC0-1.0 |
| [extension-candidates.tsv](extension-candidates.tsv) | 61 | the ranked proposal of heteronyms that inventory v1 did not cover (natural frequency, class Y/R/S); rank 61 is `id`, proposed by a listening finding and not by a corpus count | CC0-1.0 |
| [extension-decisions.tsv](extension-decisions.tsv) | 61 | the decision per candidate (add or defer) with the CMUdict evidence | CC0-1.0 |
| [leakage-report.tsv](leakage-report.tsv) | 96 | per evaluation set and split: exact, near-duplicate and 5-gram overlap counts | CC0-1.0 |
| [regression.tsv](regression.tsv) | 657 | evaluation overlay and gate set: owner-flagged sentences, analyzer and golden test sentences and selected training and development rows, each referenced and marked seen or unseen in training (see "Evaluation Overlays") | per row |
| [generalization.tsv](generalization.tsv) | 242 | the blind generalization test set: 13 target words, 64 families, 135 `novel-vocabulary` and 107 `novel-construction` rows, 80 rows the curated cues cannot solve (see "Evaluation Overlays") | CC0-1.0 |
| [cluster-sources.tsv](cluster-sources.tsv) | 336 | the public-domain corpus: every candidate Project Gutenberg book with its US public-domain basis, mirror URL and, for the 280 used books, the SHA-256 and size of its normalized body; 45 development and holdout books excluded and 11 domain candidates rejected, each with the reason; for every domain book, the publication year and its evidence (see "Public-Domain Corpus") | CC0-1.0 |
| [cluster-removals.tsv](cluster-removals.tsv) | 6 | the corpus sentences the leakage audit removed, by book, paragraph, sentence and SHA-256 (no text) | CC0-1.0 |
| [audit/](audit/audit-summary.md) | 8 files | blind relabel audit, adjudication, holdout review, final review, the generalization review and the regression screen: summary, the 85 adjudicated rows, the 13 description fixes, the consistency fixes, the holdout review, the final review, the blind label review of the generalization set, the blind ambiguity screen of the regression overlay | CC0-1.0 |
| [MANIFEST.tsv](MANIFEST.tsv) | | size, SHA-256 and row count of every file; verified by `check-data` | CC0-1.0 |
| [check-output.txt](check-output.txt) | | output of the Python prototype of the checks (schema, licenses, leakage) and of the gap report that built these files; kept as the historical baseline that `check-data` ports | CC0-1.0 |
| [prompts/](prompts/README.md) | 15 | the prompts that produced the generated, LLM-labeled and audited data, and the prompt of the blind generalization set | CC0-1.0 |
| [ATTRIBUTION.md](ATTRIBUTION.md) | | attribution for the MASC-derived sentences | |

Row format of `train.tsv`, `dev.tsv`, `holdout-natural.tsv` and `holdout-independent.tsv` (UTF-8, LF, no quoting, header row):

```text
id  lemma  reading_id  sentence  start  end  source  license  split
```

`sentence[start:end]` is the surface form of the target word (UTF-16 code units, end exclusive, NFC text). `lemma` is the
dictionary lemma of the reading (`wound` meaning "coiled" has lemma `wind`). `source` is `synthetic` (first round), `synthetic-v2`
(second round), `synthetic-v3` (third round), `synthetic-v4` (fourth round), `independent-holdout` or `harvest-<corpus>[-llm]`. `license` is the license class of the sentence text: `CC0-1.0`,
`CC-BY-3.0-US` or `Public-Domain`. `split` is `train`, `dev`, `holdout-natural` or `test` (`holdout-independent.tsv` only). The
sentences of natural rows are tokenized by single spaces in MASC and silver text (`ca n't`), as in the PartOfSpeech corpora.
The text preparation of the analyzer joins a detached `n't` to its auxiliary (`does n't` is `doesn't`, rule P-04, R61), which leaves no
target word to score, so in the 21 `holdout-natural` rows whose target `does` was followed by `n't` that word reads `not` (same length, same
offsets; the labels and the target stay) since 2026-12-16; the 89 train and 14 dev rows of the same shape are unchanged, because the training data
hash covers them (the dev rows are part of the fit), so the record scores those 14 dev rows as having no reading.

**Read these files with quoting disabled** (split on tabs): sentences contain double quotation marks and some start with one. A reader with CSV quoting
enabled drops the leading quotation mark and shifts the offsets of such a row by 1 to 3 characters (this is what made a blind review report 7 "invalid spans"; the files were
correct, see Audit). `check-data` validates every row with a strict whole-word span check (scalar-aware, UTF-16 offsets).

### TSV conventions

Every `.tsv` file of this folder follows the same conventions, and `check-data` enforces them:

- Columns are separated by one tab character. There is **no quoting and no escaping**: a C# reader must split every line on `'\t'` and must not use a CSV or
  quoting parser. A sentence that starts with `"` keeps the quotation mark, and its `start` and `end` offsets count it.
- UTF-8 without a byte-order mark, LF line endings (no CR), a final newline, no empty line, the same number of columns in every line, and text in Unicode
  normalization form NFC.
- The first line is the header row. `#` comment lines occur only in `MANIFEST.tsv`.
- Offsets are UTF-16 code units (the native .NET `string` index), `start` inclusive and `end` exclusive.

## Rules of This Folder

- **Open licenses only.** CC0, public domain and CC BY (with attribution). No share-alike, non-commercial or no-derivative
  material. `check-data` enforces it (see "Check" below): a license allow-list, a per-source license policy and a list of forbidden terms.
- **Evaluation-only sets are never committed.** WikipediaHomographData (CC BY-SA text) and heteronym-bench (CC BY-SA data)
  are fetched at evaluation time only. The only traces of them here are the id-only `whd-mapping.tsv` and `bench-mapping.tsv`. No sentence of any
  evaluation set is in these files (`check-data` with the external leakage check, see "Leakage"). Misaki data is not used anywhere in this folder.
- **Reading ids are self-owned.** `lemma.discriminator[.sub]`, lowercase ASCII `[a-z0-9-]`, immutable once released
  (a mistake is fixed by deprecating the id and adding a new one), versioned inventory, no IPA and no third-party text.
- **Model-written labels are labeled as such.** Generated sentences and LLM-chosen readings were written by language models; every
  such row in `train.tsv`, `dev.tsv` and `holdout-natural.tsv` was judged blind by a second model of another family (see Audit for the exact coverage); no human reviewed them. The row `source` and the provenance files say which rows are which.

## Provenance and Licensing

### Natural sentences (harvest): 9,269 rows in 2,526 documents

Sentences are the training sentences of the PartOfSpeech corpora (data identical to PartOfSpeech tag `0.1.0-beta.4`; `git diff
0.1.0-beta.4 HEAD -- data` is empty). Each row records its document in `harvest-provenance.tsv` (`source_id`).

| Corpus (`source`) | Sentence license class | Basis |
| --- | --- | --- |
| `harvest-masc` | `CC-BY-3.0-US` (attribution required, see [ATTRIBUTION.md](ATTRIBUTION.md)) | MASC written genres, CC BY 3.0 US |
| `harvest-open-train` | `CC0-1.0` (Tatoeba) or `Public-Domain` (US federal works, Project Gutenberg) | per document statement in PartOfSpeech `open/sources.tsv` |
| `harvest-silver` | `CC0-1.0` (Tatoeba) or `Public-Domain` (Gutenberg) | PartOfSpeech `silver/sources.tsv` |
| `harvest-imperative`, `-compound`, `-compound-2`, `-tech-*`, `-headings`, `-headings-2` | `Public-Domain` (US federal works, 17 U.S.C. 105) | PartOfSpeech `*/sources.tsv` |

`check-data` does not recompute the license class from the PartOfSpeech source tables (that recomputation was done once while the data was built; its
result is recorded in `check-output.txt`, and the PartOfSpeech data is not available to the check). It enforces a per-source license policy instead:
`harvest-masc` and `harvest-masc-llm` rows are `CC-BY-3.0-US` only, `harvest-open-train*` and `harvest-silver*` rows are `CC0-1.0` or `Public-Domain`, every
other `harvest-*` row is `Public-Domain` only, and every harvested row has an entry in `harvest-provenance.tsv`. The sentences
are not claimed by DEMA Consulting. Labels are two kinds:

- `label_method = upos` (7,048 rows, 1,847 of them for the extension readings): the reading is derived by rule from the part-of-speech tag
  in the PartOfSpeech corpus (UPOS to reading, only for words whose readings are fully decided by the part of speech; the PartOfSpeech
  tags are themselves Penn-treebank-derived for MASC and model-written elsewhere). Rule and exclusions: see "Harvest rules" below.
- `label_method = llm` (2,221 rows, `source` ends in `-llm`): the part of speech does not decide the reading (`read`, `wind`, `job`,
  `reading`, `used`, `tears`, `recount`, ...); a language model chose the reading from the sentence and skipped what it could not decide.
  First round: 1,405 rows (1,410 labeled by `claude-sonnet-5.5` on 2026-11-15, [prompt](prompts/labeling-harvest-llm.md), plus the 2 re-marked `recount` rows, minus 7 rows dropped by the audit); second round: 818
  rows for the extension forms (`claude-sonnet-5.5`, 2026-11-16, [prompt](prompts/labeling-natural-v2.md); 1 candidate skipped as garbled). The 2 `recount`
  rows that the rule had produced were checked by hand and re-marked as labeled (owner decision).

### Synthetic sentences: 15,849 rows

- **First round**: 10,528 rows, generated on 2026-11-15 by four GitHub Copilot CLI sub-agents (`general-purpose`) running Anthropic
  `claude-sonnet-5.5`, each writing from scratch for the (homograph, reading) pairs of its share, with no access to any test set, the web or
  any external corpus ([prompt](prompts/generation-synthetic.md)). Part 3 was assembled from 28 batch files by a validating script; parts 1 and
  2 left no batch records. 28 percent of the rows use an inflected or irregular form (`forms.tsv` kind `derived`; those forms usually leave no
  noun/verb ambiguity, so they add generic context signal).
- **Second round**: 3,820 rows, generated on 2026-11-16 by four sub-agents (`synth2-0` to `synth2-3`, `claude-sonnet-5.5`) for the readings that
  still lacked rows (the extension readings and the readings short of 40 rows), writing in batches of 5-10 sentences per reading
  (602 batches, `synthetic-provenance.tsv`) and seeing the reading descriptions but not the holdout, any evaluation set or the web
  ([prompt](prompts/generation-synthetic-v2.md)). The `source` is `synthetic-v2`.
- **Third round**: 650 rows (664 written, 14 dropped because their template was already a dev template of the same reading), generated by two sub-agents (`synth3-0`,
  `synth3-1`, `claude-sonnet-5.5`; 2026-11-17 00:16 to 00:20 local time, 05:16 to 05:20 UTC) to fill the remaining gap to 40 training rows per reading, all train
  ([prompt](prompts/generation-synthetic-v3.md)). The `source` is `synthetic-v3`; all 650 rows were reviewed blind afterwards (see Audit).
- **Fourth round**: 480 rows for the one new lemma `id` (2026-12-09; 374 train and 106 dev: 209 and 43 for `id.identifier`, 62 and 28 for `id.contraction`, 103
  and 35 for `id.psyche`), written by the maintainer's coding agent (a Claude model) directly, with no prompt file, no sub-agent and no access to any test
  set, the owner's listening export or the web; the frames are the maintainers' own (technical text, identification cards, contractions without an
  apostrophe, psychoanalysis and literary criticism). They are numbered `syn4-1` to `syn4-480` in batches of at most 8 sentences per reading
  (`synthetic-provenance.tsv`), and a (reading, template) pair is in one split only. The `source` is `synthetic-v4`. **They were not part of the blind
  audit below** (no second model judged them, and the same model family wrote them as wrote the first three rounds); the evidence for them is the
  development rows, the fresh held-out set of the regression overlay and the gate (see the trainer's `RUN-LOG.md`, entry "New heteronym `id`"). The
  external leakage check was not run for them (no evaluation set is available here); the overlay check proves that no overlay sentence is a training row.
- **Fifth batch**: 44 rows, all `train` (2026-12-10): 20 `lead.guide`, 8 `lead.metal`, 12 `mobile.movable` (capitalized unit, product and service names such as
  "Mobile Medical Unit" and "Mobile Banking") and 4 `mobile.city`, numbered `syn4-481` to `syn4-524` with `source` `synthetic-v4` (they were first written as a
  spike batch under other ids and relabeled; no row text changed). They were written by the maintainer's coding agent after two archived listening examples
  (`L103-08`, `Mobile Task Force`, and `L122-06`, `a new lead`) had failed with the trained model, to close two gaps of the data (the capitalized unit-name sense of
  `mobile` and the noun uses of the guide sense of `lead`). **They were written knowing the failing sentences, so they are not independent evidence**; they were
  not part of the blind audit, and the external leakage check was not run for them. A one-off check on 2026-12-10 found no sentence of these 44 rows (compared as
  lower-case alphanumerics) in the listening findings, `dev.tsv`, `regression.tsv`, `generalization.tsv`, either holdout, the renderer corpora or the
  evaluation records; `check-data` proves the separation of every (reading, template) pair. The batches are `syn4-<reading>-bw<n>` in
  `synthetic-provenance.tsv` (at most 8 sentences per batch, `spike_id` `-`). Retraining with them changes the stored weights of the two words `lead` and `mobile` only
  (the trainer fits every headword on its own rows; see the trainer's README). The four affected rows of `gaps-v4.tsv` were recounted.
- **Sixth batch**: 87 rows, all `train` (2026-12-10), numbered `syn4-525` to `syn4-611` with `source` `synthetic-v4`: 45 `bow.bend` (24 for the gesture noun, such as
  "took a bow", "a low bow" and "her graceful bow"; 18 for the verb, such as "bow to the queen", "bow to pressure" and "bow out"; 3 for the front of a ship),
  26 `bow.weapon` (the hunting bow, the bow of a string instrument and the ribbon bow, in the same frames of "took", "made" and "gave" a bow, so that the gesture
  rows do not take over the ambiguous frames) and 16 `lead.guide` (the modifier uses: the lead role, actor, singer, author, counsel, time). They were written by the
  maintainer's coding agent from general usage (idioms and constructions, one frame per template) after the retrained model v2 read "took a bow" as the weapon and
  "the lead role" as the metal (see the trainer's `RUN-LOG.md`, entry "Heteronym model v2: repair of `bow` and `lead`"). **They were written knowing the failing
  sentences, so they are not independent evidence**; they were not part of the blind audit, and the external leakage check was not run for them. A one-off check on
  2026-12-10 found no sentence of these rows (compared as lower-case alphanumerics) in the listening findings, `dev.tsv`, `regression.tsv`, `generalization.tsv`, either
  holdout, the renderer corpora, the golden files or the evaluation records, and no template (two words on each side) of the same lemma in any of the splits or
  overlays; `check-data` proves the separation of every (reading, template) pair. The batches are `syn4-<reading>-bw<n>` in `synthetic-provenance.tsv` (at most 8
  sentences per batch, `spike_id` `-`; the batches continue the numbering of the fifth batch for `lead.guide`). Retraining with them changes the stored weights of
  the two words `bow` and `lead` only. The affected rows of `gaps-v4.tsv` were recounted. **Sixteen rows were removed again on 2026-12-10 (gate integrity):** the
  rows `syn4-612` to `syn4-627` (6 `bow.bend` in the batch `bw8`, 2 `bow.weapon` in the batch `bw5` and 8 `lead.metal` with the bare noun) had been written after a read
  of the four gate sets had shown that the sentences `gen-0118`, `gen-0122`, `gen-0145` and `hind-1175` were still read wrongly. The numbers `syn4-612` to `syn4-627`
  are not reused, and the 87 rows that stay were written before that read (see the RUN-LOG for the timeline and its caveat).
- **Seventh batch**: 38 rows, all `train` (2026-12-13), numbered `syn4-628` to `syn4-665` with `source` `synthetic-v4`, in the batches `syn4-<reading>-bw<n>` of
  `synthetic-provenance.tsv` (`spike_id` `-`, at most 8 sentences per batch, `bw1` and `bw2` of each reading): 12 `present.adj-noun` (the adjective after the noun it
  describes, before a preposition: *toxins present in the water*, *the people present at the meeting*), 6 `present.verb` (a plural noun as subject and an object
  after the verb, the contrast), 12 `resume.verb` (the third person *resumes* after a noun subject) and 8 `resume.noun` (the plural *resumes* of the noun, also
  after a noun, the contrast). They were written by the maintainer's coding agent from general usage, one construction per template, after two owner listening
  flags (the adjective `present` after *properties* and `resumes` after *chamber*, read as the verb at 0.92 and as the noun at 0.54; both are rows of the
  regression overlay, `reg-0649` and `reg-0650`). **They were written knowing the failing sentences, so they are not independent evidence**; they were not part
  of the blind audit, and the external leakage check was not run for them. The two flagged sentences are not training rows, and `check-data` proves the separation
  of every (reading, template) pair. Retraining with them changes the stored weights of the two words `present` and `resume` only (`evaluate --flips-against`
  lists no other word). The four affected rows of `gaps-v4.tsv` were recounted.
- **Eighth batch**: 23 rows, all `train` (2026-12-15), numbered `syn4-680` to `syn4-702` with `source` `synthetic-v4`, in the batches `syn4-<reading>-bw1`: 10 `read.past`
  (*The letter read in a hurried hand*, *we had all three read*), 7 `read.present` (the contrast, with a pronoun or plural subject), 6 `put.verb` (*putting to death*,
  *putting on a coat*). Written by the maintainer's coding agent after the machine review of five public-domain Gutenberg stories flagged *It read in this fashion*, *we had
  all three read this epistle* and *putting to death* (regression overlay `reg-0652` to `reg-0654`). **They were written knowing the failing sentences, so they are not
  independent evidence.** The groups `read` and `put` only were refitted; `gaps-v4.tsv` was recounted.
- **Ninth batch**: 165 rows, all `train` (2026-12-16), numbered `syn4-703` to `syn4-851` and `syn4-860` to `syn4-875` with `source` `synthetic-v4` (`syn4-852` to `syn4-859`, eight comma-clause *use of* rows, were removed again before the retrain because they broke two development and one natural holdout `use` row; the numbers are not reused), in the batches `syn4-<reading>-bw<n>`: 31 `wind.air`
  (the noun after a direction or a modifier and before a number or unit: *NW winds 10 to 15 kt*), 8 `wind.coil` (the verb, the contrast), and for the words `use`, `refund`,
  `document`, `reject`, `implement`, `estimate`, `increase`, `import`, `segment`, `supplement`, `insert`, `increment`, `alternate` and `read` the part of speech that the
  machine review of modern and technical English flagged (the noun *use of*, *tariff refunds*, the imperative *Document*, *Reject*, *Implement*, a plural noun subject and
  *estimates*, *winds increase*, *Due to the customs refunds, the board*, *The EPA estimates that*) with a few rows of the contrasting reading. Written by the maintainer's coding agent from general usage, one construction per template, after
  the review of eight modern texts (release notes, forecasts, a federal notice, a flu guidance page and others; no source wording is used). **They were written knowing the failing
  constructions, so they are not independent evidence.** Ten regression rows `reg-0655` to `reg-0664` and an analyzer test point at unseen sentences of the same
  constructions. Only the groups of these words were refitted; `gaps-v4.tsv` was recounted.

  Rows of the training file may be added at any position and in any order: the fit sorts the rows by id and fits every headword from its own rows, so the order of
  `train.tsv` is not part of the model and the file is an ordinary editable file. **Isolation:** the stored weights of a
  word depend only on that word's rows (and the concept catalog, the frozen concept prior and the recipe), so adding or editing the
  rows of one word changes that word and no other; `evaluate --flips-against <previous model>` shows it, and the trainer's README
  ("Maintainer workflows") gives the steps.

Every row was validated (offset slices to the target form, reading exists, no duplicate sentence, one target per sentence).

### Independent holdout: 1,972 rows

`holdout-independent.tsv` was written on 2026-11-16 by one sub-agent running OpenAI `gpt-5.6-luna`, a different model family than the authors of the
training data (`claude-sonnet-5.5`). It saw only `readings.tsv` and `forms.tsv` (never any training, development or labeled data) and wrote 5 sentences
for every reading, with realistic and difficult phrasing ([prompt](prompts/holdout-independent.md)). It is **test-only**: no model selection, no training, no
tuning on it. 3 rows (bare personal-name `jesus.spanish` sentences) were dropped in the consistency re-check, leaving 1,972 of 1,975.
Because the writer was told to cover every reading, it is balanced over readings, not over natural frequency.

### CC0 dedication

DEMA Consulting, as the owner of the generated and LLM-labeled content, dedicates to the public domain under
[CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/): the synthetic sentences (both rounds), the independent holdout, the readings chosen by
language models for natural sentences, the UPOS-to-reading labels, the audit records and the selection and arrangement of all files in this folder
(including the inventory, mappings, splits and reports). This is not a claim on the underlying natural sentences, whose licenses are stated per row.
The generation, labeling and audit sub-agents' output was accepted under the terms of the GitHub Copilot service as operated by the owner (provider terms
review: owner decision D10, approved). Models: Anthropic `claude-sonnet-5.5` (generation and labeling), OpenAI `gpt-5.6-luna` (independent holdout and
blind audit) and OpenAI `gpt-6.1-sol` (adjudication).

### Inventory and mappings

`readings.tsv`, `forms.tsv`, `whd-mapping.tsv` and `bench-mapping.tsv` are written by DEMA Consulting under CC0-1.0. The WikipediaHomographData ids
(`whd_wordid`) were used only to enumerate the homographs and their number of readings; descriptions are written in our own
words and contain no IPA, no WHD gloss and no WHD sentence. `bench-mapping.tsv` pairs the reading key that heteronym-bench gives each of its 30 words
(an identifier such as `reed` or `red`) with our reading id; it was checked against the benchmark's own description of each key and contains no benchmark sentence, IPA or gloss.

## Splits

- **Natural rows**: the unit is the source document (`harvest-provenance.tsv` `source_id`; a Tatoeba sentence is its own document,
  a MASC file, Gutenberg book or federal document holds many sentences). Bucket = first 8 hex digits of
  `SHA-1("text-en-split-v1|doc|<source_id>")` mod 100: 0-9 `holdout-natural`, 10-21 `dev`, otherwise `train`. All rows of a
  document, including both targets of one sentence and the LLM-labeled rows of the second round, are in one split. Result: holdout-natural 1,167 rows
  (12.6%) in 266 documents, dev 1,301 rows (14.0%) in 318 documents, train 6,801 rows in 1,942 documents.
- **Synthetic rows**: the unit is a *template*: the sentence with the target word replaced by `_` and kept two words on each side
  (lower-cased), for example `the royal _ was`. First round: the templates of a reading are ordered by
  `SHA-1("text-en-split-v1|syn|<reading_id>|<template>")` and moved to `dev` until 12 percent of the reading's rows are in dev. Second round: the generator
  assigned whole batches (about 85 percent train, 15 percent dev; `synthetic-provenance.tsv` `batch`). A batch is not a separation unit: after the 12 `move-to-train` fixes
  below, 7 of the 602 second-round batches have rows in both train and dev. The checks enforce that a
  (reading, template) pair is not in both train and dev; 12 dev rows whose template was also in train (after the second round and the relabels) were moved to
  train (`audit/consistency-fixes.tsv`, action `move-to-train`).
- **Holdouts**: `holdout-natural.tsv` is natural only and document-separated; `holdout-independent.tsv` is synthetic by another model family. Neither is used
  for training or model selection. No sentence is in two files, and `holdout-independent.tsv` was deduplicated against train and dev (no overlap was found).
- The checks fail if a sentence, a natural document or a synthetic template is in two splits. The separation units that are enforced are the **document** (natural rows)
  and the **(reading, template) pair** (synthetic rows); the second-round batch is not enforced.

## Leakage

All rows were compared with every evaluation set: WHD train, eval and its converted dev (not committed), heteronym-bench (all 566
items), PartOfSpeech `pos-gold`, `user36` (36 adversarial sentences) and `branch-gold` (the 500-sentence gold set with its listening pack, both from a local pre-release experiment),
the PartOfSpeech open dev and test, gold v2, shape probe, STE challenge and the shapes development tranches (24 sets,
31,324 sentences, 28,708 distinct keys). Rule: the key is the lower-case alphanumerics of the sentence (exact normalized match);
a near duplicate is a sentence of at least 8 words whose word 5-grams are at least 80 percent contained in the evaluation 5-grams.

- Removed before the files were written: 7 exact matches (all synthetic; short generic sentences such as "The dove is a symbol of
  peace." that appear in heteronym-bench or the `branch-gold` set) and 31 near duplicates (30 natural: boilerplate shared with the PartOfSpeech open
  dev/test sentences, the shapes development tranche of defined terms and pos-gold; 1 synthetic of the second round). List: `exclusions.tsv`.
- Remaining: 0 exact, 0 near duplicates in all four data files. Rows that share at least one word 5-gram with some evaluation set (generic phrases such
  as "at the end of the"): train 688 of 19,865, dev 93 of 3,235, holdout-natural 68 of 1,167, holdout-independent 4 of 1,972. Counts per set: `leakage-report.tsv`.

### Last full external leakage result

The last full run of the external leakage check was the Python prototype recorded in `check-output.txt` (2026-11-17), over the 24 evaluation sets named above
(31,324 sentences, 28,708 distinct keys): **0 exact matches and 0 near duplicates** in all four data files. Rows that share at least one word 5-gram with at least
one evaluation set: train 688 of 19,865, dev 93 of 3,235, holdout-natural 68 of 1,167, holdout-independent 4 of 1,972 (per set and split in `leakage-report.tsv`).

WikipediaHomographData and heteronym-bench are **evaluation-only and never committed**; the only traces of them in this folder are the id-only `whd-mapping.tsv` and `bench-mapping.tsv`.
Because the evaluation sets are not committed, `check-data` runs only the internal separation checks by default (and so does CI). The external check must be
re-run by an operator with local copies of the evaluation sets before any change of the data (command and options in "Check" below).

## Evaluation Overlays

Two evaluation files sit beside the splits. They are not splits: they are not part of the split separation, the per-reading
counts or `gaps-v4.tsv`, nothing is trained on them, and `check-data` checks them with rules of their own (`overlay`
findings). The protocol and the pre-registered use of both are in the trainer's `RUN-LOG.md`, entry "Word-cluster
subsystem (PR A)". Since the cleanup after PR B both are gate sets of the trainer's statistical quality gate, with the
two holdouts (`evaluate --gate`; thresholds and figures in `docs/evaluation/text-en/README.md`).

### Regression overlay: 657 rows

`regression.tsv` (`id lemma reading_id sentence start end origin ref seen_in_training license`) collects the sentences the
model has to keep getting right. Every row refers to where it comes from (`origin` and `ref`):

| Origin | Rows | Seen in training | Reference |
| --- | ---: | ---: | --- |
| `listening` | 24 | 0 | the owner's listening flags and their controls: *grey and very minute and clear*, *The difference was extremely minute*, *a knife wound or a deep muscle tear* (two targets), *Yesterday I read the whole book*, *The tape wound onto the spool*, *A tear ran down her cheek*, *a sentence with a name as the subject of does have* (`do.verb`, `reg-0537`), *in order to warn everyone present* (`present.adj-noun`, `reg-0540`), *a unit name after Mobile Task Force* (`mobile.movable`, `reg-0544`), *The area the storm affects is right beside ...* (`affect.verb`, a known miss of the model, `reg-0548`), *the words which I read* (`read.past`, `reg-0549`), *Yet read as I might* (`read.present`, `reg-0550`), the `reread` of a long sentence (`read.past`, `reg-0551`), *The lead pipe leaked.* (`lead.metal`, `reg-0558`), *Each row of the table has a column.* (`row.line`, `reg-0567`) and the three frames of the guide `lead` (`reg-0584` to `reg-0586`) and the three self-authored frames of the lowercase `id` (`reg-0596` to `reg-0598`) and the two flags of `present` and `resume` (`reg-0649`, `reg-0650`) (`RUN-LOG.md:<line>` or `<Name>Tests.cs:<line>`) |
| `analyzer-test` | 105 | 0 | the analyzer tests that assert a reading with the embedded model, 47 of them the fresh held-out set of `id` (44 right and 3 pinned known misses, `reg-0599` to `reg-0645`; three misses of the first model were read right by the model v2 and promoted) (`<Name>Tests.cs:<line>`) |
| `golden-pipeline` | 38 | 0 | the heteronym targets of the Piper pipeline golden sentences (the Kokoro golden has the same sentences), labeled from the reviewed expected phonemes (`piper-pipeline-golden.tsv:<id>`) |
| `golden-sentences` | 61 | 0 | the heteronym targets of the sentence golden whose expected phonemes match the reviewed readings golden of exactly one candidate, plus six inflected forms labeled from their phonemes and sentence (`sentences-golden.tsv:<id>`) |
| `golden-readings` | 394 | 6 | the end-to-end rows of the readings golden, one per reading (the three of `id` are `reg-0646` to `reg-0648`), and the 9 rows that were `forced` (the shipped model's misses, so the suite is not selected only for its correct answers; the ungrammatical one, `nominate.adj`, got a new sentence that the model reads right; `readings-golden.tsv:<line>`); 3 rows are already in the overlay as listening or analyzer rows |
| `data-row` | 21 | 19 | training and development rows of the flagged constructions: `wound.injury` with *knife*, *stab* or *bullet*; `tear.rip` with a word of the body or a material; `minute.tiny` after a degree adverb; `read.past` with a past-time phrase (`train.tsv:<id>` or `dev.tsv:<id>`) |

`seen_in_training` is `yes` exactly when the row refers to a training row, its sentence key equals a training sentence or
it nearly repeats one (the near-duplicate rule of "Leakage"); `check-data` recomputes it. No row refers to or repeats a
holdout sentence. A `data-row` reference must match the referenced row (lemma, reading, sentence, offsets and license);
the golden and test references are resolved by a trainer test that reads the repository's test files. Own-written and
golden rows are `CC0-1.0`; the listening sentences *To the eastward, of course, these little boats ...* and the three read
sentences of `reg-0549` to `reg-0551` are quoted from public-domain books and are `Public-Domain`; `data-row` rows carry the license of the referenced row. The file was built
once by a throwaway script from the golden files, the analyzer tests, the run log and the data rows.

**Test sentences stay out of training.** A row of the origins `listening`, `analyzer-test`, `golden-pipeline` and
`golden-sentences` must never be seen in training: when `check-data` finds such a sentence in the training data (referred
to, repeated or nearly repeated), that is a `leakage` finding, which changing the mark cannot clear. `golden-readings` is
not included, because 6 of its legacy rows repeat training sentences; for it the recomputed mark is the protection.

**Blind ambiguity screen and forks (2026-11-21).** A blind reviewer judged every row except the `data-row` rows, the 10
`forced` rows of the readings golden and the fork candidates (513 rows), with the prompt
[review-regression.md](prompts/review-regression.md); the record is
[audit/regression-review.tsv](audit/regression-review.tsv) (`id round original review agree confidence decision note`).
It agreed on 510. The pipeline golden *I read every night before bed.* (`reg-0050`, e05) was `unsure` (a habitual that is
natural in the present and in the past), so it was forked into *Nowadays I read every night before bed.* (`reg-0050`,
`read.present`, e05) and *When I was a child, I read every night before bed.* (`reg-0525`, `read.past`, the new e11); the
owner's present example *I read every night before bed, and I still do.* was judged past and not used. The forced row
*The doctor will confine her to bed.* was `unsure` only because `forms.tsv` lists `confines` and not `confine`; it cannot
be scored without an inventory change and was not added (`reg-0529` is unused). `reg-0520` to `reg-0524` are unused as
well (a failed attempt used them; see the trainer's `RUN-LOG.md`). After pull request review, the forced row
*The senator nominate awaited the vote.* (`reg-0532`, ungrammatical) was replaced in the readings golden by
*The nominate subspecies lives farther north than the others.*, which a second blind round confirmed as `nominate.adj`
(round 2 of the record); in the overlay it is the new row `reg-0536`, and `reg-0532` is retired. **An id is never
reused for another sentence**: a replaced sentence gets a new id, so the gate's per-row history
(`docs/evaluation/text-en/gate-rows.tsv`) never compares two different sentences under one id.

**Rows added after the screen (2026-12-04).** `reg-0537` to `reg-0539` were added with the auxiliary cue prior and are not
in the blind screen: the listening flag *Scans indicate that despite the damage, the patient does have a pulse beneath
the cold skin.* (`do.verb`, a paraphrase of the flagged sentence, which the model read as the plural of *doe* at 0.71 before the cue), an unflagged
analyzer-test positive of the same construction (*Despite this, Jones does have a heart.*, `reg-0538`) and an analyzer-test
counter-example that must keep the noun reading (*A herd of does was seen at dawn.*, `doe.plural`, `reg-0539`). None of
them is in training or may ever be.

**Rows added with the postnominal adjective cue (2026-12-05).** `reg-0540` to `reg-0543` are not in the blind screen
either: the listening flag *Riders were sent to the farms and mills of those who opposed the crown in order to warn everyone present.*
(`present.adj-noun`, read as the verb at 0.79 before the cue, `reg-0540`), an unflagged analyzer-test positive of the same
construction (*Everyone present agreed.*, `reg-0541`) and two analyzer-test controls that must keep the verb
(*Let everyone present their ideas.*, an object follows, `reg-0542`; *Everyone presents well.*, the inflected form,
`reg-0543`). None of them is in training or may ever be.

**Rows added with the unit-modifier cue (2026-12-05).** `reg-0544` to `reg-0547` are not in the blind screen either: the
listening flag *The man being questioned serves in Mobile Task Force Delta-9 ("Night Owls"), Peter Hale.*
(`mobile.movable`, read as the city at 0.89 before the cue, `reg-0544`), an unflagged analyzer-test positive of the same
construction (*He was assigned to Mobile Task Force Delta-9.*, `reg-0545`) and two analyzer-test controls that must keep
the city (*They left Mobile at dawn.*, `reg-0546`; *The infantry left for Mobile.*, `reg-0547`). None of them is in
training or may ever be.

**A known residual recorded in the same change (2026-12-05).** `reg-0548` is not a unit-modifier row: no cue prior applies
to it. It is the listening flag *The area the storm affects is right beside Lake Ladoga in northern Russia.* (`affect.verb`),
a **known miss** of the shipped model, which reads `affect.psych` at 1.00 because the tagger tags the verb as a plural
noun; no cue prior can fix it (see the trainer's `RUN-LOG.md`). The row stays in the overlay so the miss is visible in the
committed record and a later tagger or model fix shows as a `fixed` flip. It is not in training and may never be.

**Rows added with the material cue of `lead` (2026-12-08).** `reg-0558` to `reg-0566` are not in the blind screen either: the
listening flag *The lead pipe leaked.* (`lead.metal`, read as the guide at 0.68 before the cue, `reg-0558`), four own-written
analyzer-test positives of the same use as a bare noun or a modifier (*Lead pipes leak.*, *Lead paint is dangerous.*,
*The lead weight sank.*, *Lead poisoning is serious.*, `reg-0559` to `reg-0562`) and four analyzer-test controls that must
keep `lead.guide` (*The lead singer quit.*, *The lead role went to her.*, *The lead investigator arrived.*, and the verb
with a material word in its object, *They lead the pipe fitters to the site.*, `reg-0563` to `reg-0566`). None of them is in
training or may ever be.

**Rows added with the table cue of `row` (2026-12-09).** `reg-0567` to `reg-0583` are not in the blind screen either: the
listening flag *Each row of the table has a column.* (`row.line`, read as the quarrel at 0.71 before the cue, `reg-0567`),
eight own-written analyzer-test positives of the line, the series and the table (*Every row in the grid is numbered.*,
*Insert a row above the header.*, *Select the row and the column you want.*, *Delete every row that is empty.*, *The top row
is the header.*, *He has won three games in a row.*, *A row of trees lined the road.*, and the verb of the boat, *I can row a
boat.*, `reg-0568` to `reg-0575`) and eight analyzer-test controls that must keep `row.argument` (a quarrel about, with or
over something, after a possessive and a word of position, `reg-0576` to `reg-0583`). None of them is in training or may
ever be.

**Rows added with the guide cue of `lead` (2026-12-09).** `reg-0584` to `reg-0595` are not in the blind screen either: three
listening frames of the guide `lead` read as the metal before the cue (*The dog's lead was red.*, *Follow my lead.*, *The
police have a promising lead.*, `lead.guide`, `reg-0584` to `reg-0586`), five own-written analyzer-test guide uses
(*She followed his lead.*, *The company lost its lead.*, *Keep the dog on a lead.*, *The detective had a lead.*, *A lead is not
a clue until it is checked.*, `reg-0587` to `reg-0591`) and four analyzer-test controls that must keep `lead.metal` (a noun
after *lead*, and the mass noun: *The dog's lead pipe was bent.*, *My lead pencil broke.*, *A lead pipe ran under the
kitchen.*, *There is no lead in the paint.*, `reg-0592` to `reg-0595`). None of them is in training or may ever be.

### Generalization set (written blind)

`generalization.tsv` (`id lemma reading_id sentence start end kind family cue_forms cue_unsolvable source license`) is a
test set written blind by a model of another family that sees only `readings.tsv`, `forms.tsv` and
[its prompt](prompts/generalization.md), which was committed before the set was written. It covers 13 target words and 26 pairs of a target word and a reading (the prompt counts 27 slots; the writer gave the
pair *wound* as `wind.coil` 18 rows). Its
rows are novel by construction, and `check-data` enforces the novelty against the data as it is now:

- **N1**: no sentence equals a sentence of the four data files or of the regression overlay, or nearly repeats a training
  or development sentence;
- **N2** (`kind` `novel-vocabulary`): every designated cue word (`cue_forms`) is absent from the training and development
  sentences of the target's lemma group (the lemmas whose readings share a form, such as `wind` and `wound`);
- **N3** (`kind` `novel-construction`): no word trigram around the target (positions -2..0, -1..+1, 0..+2, target
  replaced) occurs at the same position around the target of a training or development row of the group.

Once the set has rows it must have at least 30 families (`family`, the cue or template family, the unit of the bootstrap)
of 2 to 12 rows, 90 `novel-vocabulary` and 70 `novel-construction` rows, 60 rows that the curated cues of the classifier
cannot solve (`cue_unsolvable=yes`) over 8 lemmas, and rows for at least two readings of every target. While the file
had its header only, these quotas did not apply. A staged copy is checked before it is
committed with `check-data --generalization <file>`, whose novelty findings give a generic reason and never name a
training row. Every row is `CC0-1.0` and has the source `generalization`.

**The frozen set: 242 rows** (2026-11-21 UTC). 64 families of 3 to 9 rows; 135 `novel-vocabulary` and 107
`novel-construction` rows; 80 `cue_unsolvable=yes` rows (54 and 26 by kind) over all 13 targets; 9 rows for every
reading except `bow.bend` (8) and `wind.coil` (27: 18 with the target *wound*, 9 with *wind* or *winds*). One
`gpt-5.6-luna` writer wrote 243 rows; four further rounds, each a new `gpt-5.6-luna` instance (the tool cannot message a
finished writer), replaced the rows that the novelty check rejected (61, 20 and 2 rows) and rewrote the 11 rows that
the first blind review did not confirm. A blind label review by `claude-sonnet-5.5` (sentence, span and candidate readings,
not the label) agreed with 232 of 243 rows; the 11 others were rewritten with their labels unchanged and all 11 were
confirmed by a second blind review. One rewritten row (`gen-0125`) failed the novelty rule N3 and was dropped. The
per-row review is [audit/generalization-review.tsv](audit/generalization-review.tsv) (`id round original review agree
confidence decision reason note`: one line per row and review round, `decision` `keep`, `rewritten` or `drop`), and the
rounds, models and times are in [the prompt's record](prompts/generalization.md). The set is read only as the protocol
of the trainer's `RUN-LOG.md` allows.

**Defect fix after the freeze.** The `cue_unsolvable` flag of `gen-0060` (*Beneath the pulley, the cord wound.*) was
corrected from `yes` to `no`: the noun-form cue detector of the evaluation fires on the row (the cue-unsolvable
validity check, exit code 2), so by definition the curated cues can act on it. The sentence, label, kind and family are
unchanged and the row stays in the set. No accuracy of the generalization set had been produced or seen. The fix is
logged in the trainer's `RUN-LOG.md` and in [the prompt's record](prompts/generalization.md); the frozen set was 81
`cue_unsolvable=yes` rows (27 `novel-construction`) before it.

## Public-Domain Corpus

The trainer's `corpus` command fetches a corpus of US public-domain books and audits it against every evaluation set,
so that a later context feature (word vectors or word classes) can be learned from a corpus whose origin and overlap
with the evaluation data are on record. No model uses the corpus. Word classes induced from it were tried and removed
after they did not improve the model (see the trainer's `RUN-LOG.md`, the PR B entries). The book texts are never
committed: they are fetched into the git-ignored `external/cluster-corpus/` and pinned by hash.

**Books.** `cluster-sources.tsv` lists 336 Project Gutenberg books; the 280 with status `used` form the corpus:

- **224 core books**: the 269 Project Gutenberg books of the PartOfSpeech corpora, with the US public-domain basis that
  PartOfSpeech recorded (copied verbatim; `basis_ref` names the PartOfSpeech file), minus the 26 books that hold
  development sentences (`excluded-dev`) and the 19 that hold natural-holdout sentences (`excluded-holdout`), recomputed
  from `harvest-provenance.tsv`. `check-data` recomputes them on every run.
- **56 domain books** published in 1929 or earlier (anatomy and first aid 16, textiles and sewing 11, sport 14, music 12,
  clocks 3), chosen from the mirror's catalog and accepted only when the book's RDF metadata states the rights "Public
  domain in the USA.", the language is English, no creator died after 1929, no creator or printer is a government body,
  the body has at least 50,000 bytes of prose, no year from 1930 to 2099 is printed in the first 200 body lines (except a
  B.C. date), the book is not an edition of another listed book, and **the publication year of the transcribed edition is
  1929 or earlier by evidence read in the book itself**. Each book's title page, imprint, copyright line and preface
  dates were read by hand, and the whole body was scanned for later years. The `year` column holds that year, and
  `license_basis` states the evidence, for example "title page: New York, Harper & Brothers, 1891; copyright 1891". For
  the five books with no imprint year in the transcription, the basis gives the latest year in the text and the author's
  death year. `basis_ref` holds the RDF URL, its SHA-256 and the retrieval date. **11 candidates were rejected** and
  stay listed with the reason and no pin (8 `rejected-license`: no publication year found, a later edition year in the
  front matter, or a transcribed text with chapters written after the author's death; 3 `rejected-content`: too short,
  or no plain text on the mirror).
- No US-government text and no sentence of this folder's CC0 training data is part of the corpus.

Every book was fetched only from the official mirror `gutenberg.pglaf.org` (never the main web site), one request at a
time at least 2 seconds apart. The body is the text between the start and end markers, without the transcriber credits,
the license and every paragraph that names Project Gutenberg; its SHA-256 and size are the pin.

**Leakage audit.** Every corpus sentence was compared with every sentence of `dev.tsv`,
`holdout-natural.tsv`, `holdout-independent.tsv`, `regression.tsv` and `generalization.tsv` (the same keys and thresholds
as the leakage check): equal sentences, near duplicates and evaluation sentences quoted inside a corpus paragraph. **6
corpus sentences in 5 books** were removed (two development, two natural-holdout and two regression sentences, quoted in
other books; none of the independent holdout or the generalization set); `cluster-removals.tsv` lists them by position
and hash.

**Identity, drift and re-pinning.** The identity of the corpus is the per-book `body_sha256` and `body_bytes` pins
of `cluster-sources.tsv`; there is no separate archive. `corpus --fetch` into an empty cache reproduces the corpus bit
for bit when every book is `fetched` or `cached`. A book whose mirror text no longer matches its pin is reported as
`failed: the mirror's text differs from the pin` and the run exits 1; a pin is never overwritten. For each such book:

1. Inspect the new text and decide to keep or drop the book (a reviewer judgment, as for any edit of
   `cluster-sources.tsv`).
2. To keep it, write `-` in its `body_sha256` and `body_bytes` and run `corpus --fetch --write-pins`, which fills only
   rows without a pin. `check-data` rejects a used book without a pin, so both edits are committed together.
3. To drop it, set its status to `rejected-content` with no pin.
4. Run `corpus --audit` (exit 1 when `cluster-removals.tsv` is stale), review the removals, then run
   `corpus --audit --write`.
5. Regenerate `MANIFEST.tsv`, run `check-data`, and record the re-pin in the trainer's `RUN-LOG.md`.

**Checks.** `check-data` verifies the schema of both tables, the pin and the public-domain basis of every used book, and
that no used book is a development or natural-holdout document. It cannot tell whether the removals are still current
(the audit needs the corpus cache, which CI does not have): `corpus --audit` compares them byte for byte and must be
re-run before the corpus is next used (see the trainer's README, `corpus`).

## Harvest rules

- Reading from UPOS only when the part of speech decides every reading of the homograph and exactly one reading covers that tag;
  lexical sense splits (tear, wind, winds, wound, bow, bass, sow, dove, row, axes) and `recount` are never derived from UPOS.
- Plural and third-person `-s/-es/-ies` forms of the noun/verb stress- or vowel-split words (`projects`, `records`) are harvested;
  `-ed/-ing` forms are not (always verbal). Voicing-only splits (house, close, mouth, excuse) are not harvested for inflections.
- Sentences are deduplicated by their alphanumeric lower-case key in the priority order masc, open-train, imperative, compound,
  compound-2, technical, headings, silver. `+foreign`, `disputed`, masked tokens and silver rows below 90 percent confidence are
  not used as rule-labeled rows; for the extension forms they went to the labeling candidates.
- Extension readings use the same rules on the forms listed in `extension-decisions.tsv` (exact lower-case form match; a token tagged
  by one UPOS that exactly one reading of the lemma covers). Forms whose reading the tag never decides (`used`, `rows`, `bows`,
  `putting`, `primer`, `sewer`) and tags that no reading covers (a proper noun, an unexpected tag) went to the labeling candidates (819 sentences from the
  TRAINING corpora only, document-split like the other natural rows, minus evaluation overlaps; 818 labeled, 1 skipped). Per-form
  exceptions were made in the one-off builder script (not part of the repository): `leads` and `tears` as verbs, `contents`, `closer`, and `does` as AUX/VERB (the NOUN tags of `does` are tagger errors).

## Inventory v1.1: mapping decisions and known quirks

Reading ids use the discriminators `noun`, `verb`, `adj`, `adj-noun` (an adjective and noun reading that share one pronunciation; owner
decision, accepted), `adv`, `adv-prep`, and meaning words (`bass.fish`, `lead.metal`, `tear.rip`) where the part of speech does not name the reading.
Plural nouns of another lemma keep their own lemma (`axis.plural`, `life.plural`, `analysis.plural`, `diagnosis.plural`; owner decision, accepted).
Descriptions are documentation: they may be improved (13 were, after the audit); ids do not change.

| Case | Decision |
| --- | --- |
| WHD `bow_nou-ship` | its pronunciation covers the bending gesture as well as the front of a ship: `bow.bend` (rhymes with "cow"); `bow_nou-knot` is `bow.weapon` (archery bow, ribbon, violin bow) |
| `lead_nou` / `lead_nou-vrb` | the suffix is misleading: `lead.metal` (the metal) and `lead.guide` (to guide, the lead position, a leash, a clue, **electrical and ECG leads**) |
| `correlate_nou-vrb`, `intrigue_nou-vrb` | the suffix says noun-verb but the pronunciation is the verb: `correlate.verb`, `intrigue.verb` |
| `read` | `read.past` (past tense, participle) and `read.present` (base, infinitive, imperative, present, **and the noun "a good read"**) |
| `wound_vrb`, `winds_*`, `wound_nou-vrb` | the form `wound` as the past of wind is `wind.coil` (lemma `wind`); injury is `wound.injury`; `winds` maps to `wind.air` and `wind.coil`; the form `wound` therefore has two candidate lemmas |
| `dove_vrb` | the past of dive: `dive.past`; `dove` is the bird `dove.bird` |
| `aged`, `blessed`, `learned`, `moped` | adjective reading under its own lemma (`aged.adj`); the participle reading under the verb lemma (`age.verb`, `bless.verb`, `learn.verb`, `mope.verb`) |
| `blessed` | audit finding: "blessed with/to/by" and "blessed enough" are one syllable and belong to `bless.verb` even when used as adjectives; `blessed.adj` is the two-syllable religious, attributive or emphatic use ("the Blessed Virgin", "a blessed relief") |
| `abuses`, `uses`, `lives_vrb` | merged into the readings of `abuse`, `use`, `live.verb` |
| `analyses`, `diagnoses`, `axes`, `lives_nou`, `confines` | plural nouns of another lemma get their own lemma: `analysis.plural` with `analyse.verb`, `diagnosis.plural` with `diagnose.verb`, `axis.plural` with `axe.tool`, `life.plural`, `confine.noun` with `confine.verb` |
| `recount_nou` / `recount_vrb` | the suffix is misleading: `recount.again` (count again; the noun "a recount") and `recount.narrate` (tell). The part of speech does not decide this pair, so `recount` is excluded from the rule-labeled harvest (owner decision). The first generator inverted the two readings for all 38 counting examples; the audit relabeled them to `recount.again`, which left `recount.narrate` with few rows until the third round filled it |
| WHD ids without suffix (`isolate`, `transform`, `compress`, `affect`, `rerelease`, `mate`, `minute`, `sow`, `polish`, `job`, ...) | each assigned from its pronunciation: `isolate.verb`, `transform.verb`, `compress.verb`, `affect.verb`, `rerelease.noun`, `mate.companion`, `minute.time`, `sow.plant`, `polish.shine`, `job.work` |
| `expose_nou`, `resume_nou` | the nouns are exposé and résumé (`expose.noun`, `resume.noun`); "do not expose" is the verb |
| `desert_nou` / `desert_vrb` | the dry region, including the plural "deserts" in that sense, is `desert.noun`; "(just) deserts" (what one deserves) shares the verb pronunciation and is `desert.verb` (rule: any `desert.noun` row with "just desert(s)" is relabeled; none existed). **Proper name Mount Desert Island (Maine)** is pronounced like "dessert", so it is labeled `desert.verb` although it is a noun (audit decision, 4 rows kept; 2 broken catalog sentences containing it were dropped); "Desert View" and "Desert Inn" stay `desert.noun` |
| `rodeo_geo` / `rodeo` | **Rodeo Drive and the town of Rodeo, California** share the second-syllable-stress pronunciation and are `rodeo.drive`; the cowboy event is `rodeo.event` |
| `jesus_es` / `jesus` | a bare personal name gives no cue for English versus Spanish pronunciation, so such rows were dropped (the audit dropped 1, the consistency check 7 in all files); rows with a Spanish cue (surname, place, band) stay `jesus.spanish` |
| `use` / `used` | `use.habitual` is "used to" for a former habit and accustomed ("be/get used to"); the participle "used to" of purpose ("a tool used to cut") and ordinary "used" are `use.verb` |
| `close_adj-nou` | includes the adverb; the noun meaning the end ("close of business", "at the close of the day") has the final z sound and is `close.verb` (6 natural rows relabeled); the extension form `closer` is `close.adj-noun` (nearer) or `close.verb` (one who closes) |
| `primer` | `primer.paint` includes an ignition or priming device ("engine primer"); `primer.textbook` is the elementary textbook |
| `content` | `content.satisfied` (adjective, noun contentment, verb "to content") and `content.noun` (the contents); not decidable by UPOS; the extension form `contents` is `content.noun` or `content.satisfied` |
| `reading_en` / `reading_geo` | a bare "Reading ..." with no cue was dropped (activity versus the town) |

Every WHD id maps to exactly one reading (`whd-mapping.tsv`); 326 ids map to 318 readings (8 ids share a reading). The 77 extension readings have no WHD id.

## Inventory Extension (owner decision, 2026-11-16)

`extension-candidates.tsv` (60 proposals, ranked by natural frequency in the training corpora; rank 61, added on 2026-12-09, is `id`, proposed by a listening finding and decided at once) was decided in `extension-decisions.tsv`:
every candidate of class Y (both readings common) or R (one reading rare, word very frequent) is added; a class S candidate (stress-only
difference) is added only when CMUdict lists at least two entries for the word whose stress patterns differ. Result: 45 candidates added
(35 Y, 6 R, 4 S: `research`, `inside`, `address`, `essay`), 15 class S candidates deferred (`nearby`, `overall`, `underground`, `overhead`,
`overweight`, `overlap`, `overlook`, `convoy`, `overlay`, `reboot`, `recoil`, `overdose`, `overload`, `overturn`, `overhaul`).
The 45 add 77 readings (38 new lemmas with two readings each plus `use.habitual`) and the forms of six existing lemmas (`tears`, `leads`,
`closer`, `contents`, `bows`, `rows`; no new reading). The `incorporate` candidate drops the form `incorporated` (both readings sound alike).

Evidence: CMUdict, the Carnegie Mellon University Pronouncing Dictionary (`cmudict.dict`, BSD-style license, copyright 1993-2015 Carnegie Mellon
University), read from `external/cmudict/` (a local cache that is not part of the data and not in the manifest; fetched from
<https://github.com/cmusphinx/cmudict>, SHA-256 `81917843c7f44ce2b094ac63873c2c7a4cf802040792c455ba3ca406891c3d22` at the time of use). It is used only to decide the class S
candidates; no CMUdict pronunciation is copied into the data. No other pronunciation dictionary is used (not misaki). The natural frequencies come
from the corpora. Descriptions of the new readings are written in our own words.

## Audit

Every model-written or model-labeled row of the train and dev files (16,397 rows: 10,532 first-round and 3,823 second-round synthetic rows, and
2,042 natural LLM-labeled rows) was relabeled blind by four `gpt-5.6-luna` sub-agents (a different family than the authors) on 2026-11-16, and the
85 disagreements (99.48 percent agreement) were adjudicated by `gpt-6.1-sol`: 39 `keep`, 38 `relabel` (all `recount`), 8 `drop`. 13 reading descriptions were
fixed and 15 further rows were corrected or dropped in a consistency re-check of the systematic readings. Method, figures, systematic issues and files:
[audit/audit-summary.md](audit/audit-summary.md).

**Holdout review.** The LLM-labeled natural rows of `holdout-natural.tsv` that were in the reviewed file (268 of the 285 then present) were judged blind by one
`gpt-6.1-sol` sub-agent (2026-11-17, local time 00:16 to 00:20; [prompt](prompts/holdout-review.md)): 266 agreed with the label (99.25 percent), 2 were `unsure`
(`harvest-u00640`, `harvest-u00641`: the tense is not fixed) and were dropped. The reviewer also recommended dropping 7 rows for "invalid target spans"; **the spans in the files are
valid**. Root cause: the reviewer's reader parsed the TSV with CSV quoting enabled, and each of the 7 sentences starts with a double quotation mark, which a quoting reader consumes,
shifting the offsets by 1 to 3 characters (a default CSV reader misreads 293 rows of the four files the same way). A strict whole-word span validator (the slice is a listed form of the
reading, case-insensitive, bounded by non-letter/non-digit characters or the string edges, UTF-16 offsets, scalar-aware) finds 0 defects in all 26,239 rows of the four data files, so nothing
needed fixing or dropping; the 7 rows were kept (the reviewer's pronunciation judgment agrees with the label in all 7). The validator is now part of `check-data` and the quoting
hazard is documented above. 17 LLM-labeled first-round holdout rows (`harvest-u*` ids, e.g. `wind`, `mate`) were not in the reviewed file; they were covered by the final review below.

**Final review.** A last blind review by `gpt-6.1-sol` (2026-11-17, local time 00:28 to 00:30) judged all 650 `synthetic-v3` rows of `train.tsv` and the 17 remaining LLM-labeled `holdout-natural.tsv` rows,
without the original labels and with its judgments frozen (hashed) before comparison: 667 of 667 agree (100 percent), no `unsure`, all kept (`audit/final-review.tsv`).

**Coverage, stated precisely.** Every row in `train.tsv`, `dev.tsv` and `holdout-natural.tsv` that a language model wrote (`source` `synthetic`, `synthetic-v2`, `synthetic-v3`) or whose reading a language model
chose (`source` ends in `-llm`) has been judged blind by a second model of another family than its author: the relabel audit (16,397 rows), the holdout review (268 rows) and the final review (667 rows)
together cover all of them, and the build script (not part of the repository) stopped if one was missing. Not covered: the 7,048 rule-labeled natural rows (`label_method = upos`; no model chose their reading) and
`holdout-independent.tsv` (an independent model-written test set that no third model reviewed), and the 480 `synthetic-v4` rows of the lemma `id`, which a model wrote and no second model judged. All reviews are second-model judgments, not human review; agreement is agreement with the label, not an
estimate of true pronunciation accuracy; the reviews preceded the later adjudication and consistency corrections (`audit/consistency-fixes.tsv`).

## Known Limitations

- Natural labels of `label_method = upos` are as good as the PartOfSpeech tags (MASC from the treebank; the others
  model-written) and as the rule above.
- 14 of 395 readings have 39 training rows, one short of 40 (14 rows in total; `gaps-v4.tsv`, after the third round). 115 readings have no natural row in training and 106 none in any split; 295 have
  fewer than 10 natural training rows. 2 readings have no dev row and 227 no holdout-natural row; every reading has holdout-independent rows.
- Synthetic sentences come from one model family and are more regular than real text; they carry 66 percent of the training rows. The independent
  holdout is also synthetic (another model family): it tests generalization across writers, not natural text; `holdout-natural.tsv` is the natural check.
- The extension rows follow the natural distribution: `do.verb` (about 530 rows) and `number.noun` (about 300) dominate their forms.
- The three readings of `id` have no natural row, no holdout-natural row and no holdout-independent row (the independent holdout needs a writer of another model
  family, and none was available); their held-out measurement is the development rows and the fresh set of the regression overlay (about 88 percent right), and the
  blind audit did not cover their rows (see "Fourth round").
- No human reviewed any model-chosen reading or generated sentence; the audits are second-model blind judgments (full coverage of model-written and model-labeled rows in the three splits, see Audit).
- The majority class dominates natural text (for example `house.noun` far above `house.verb`); do not read natural counts as priors.

## Check

The checks of this folder are implemented by the `check-data` command of the Text.En trainer tool. From the repository root:

```text
dotnet run --project tools/DemaConsulting.Speech.Text.En.Trainer -- check-data
```

Options:

- `--data <dir>`: the data folder to check (default: the first `data/text-en` folder found walking up from the current directory, then from the tool's folder).
- `--eval-sets <dir>` (or the environment variable `TEXTEN_EVAL_SETS`; the option wins): a folder of neutral evaluation sets for the optional external leakage check
  (see below).
- `--leakage-report <file>`: requires evaluation sets supplied via `--eval-sets` or `TEXTEN_EVAL_SETS`; writes the per-set and per-split counts in the format of `leakage-report.tsv`.
- `--generalization <file>`: checks a staged copy of the generalization set in place of the committed `generalization.tsv` (see "Evaluation Overlays");
  its novelty findings give a generic reason only.
- `--max-findings <n>`: the number of findings printed per check (the rest is counted).
- `--counts`: also prints the per-reading count table.
- `--help`: prints the usage.

Exit codes: 0 when all checks pass, 1 when there are findings, 2 for a usage or I/O error (including an evaluation-set folder that is missing or empty).
Every finding names the check, the file and the line.

What the command enforces, in this order:

1. **Manifest**: every file listed in `MANIFEST.tsv` exists and has the listed SHA-256, byte count and row count, every file of the folder is listed, and the entries
   are unique and sorted. `MANIFEST.tsv` itself, `external/` and `work/` are not listed.
2. **File format** of every `.tsv` file (see "TSV conventions"): no byte-order mark, no CR, final newline, no empty line, constant column count, NFC text.
3. **Schema**: header columns, reading id grammar, unique ids, lemma equal to the id prefix, part-of-speech hints, status, no IPA in the inventory, the mapping and
   the forms, the extension decisions, the four data files (known reading, lemma, split, source vocabulary, integer offsets), the strict whole-word span check,
   the provenance ids, and that `gaps-v4.tsv` equals the per-reading counts recomputed from the data files.
4. **Licenses**: every row `license` is one of `CC0-1.0`, `Public-Domain` or `CC-BY-3.0-US`, and the per-source policy of "Provenance and Licensing" holds (generated rows are
   `CC0-1.0`; MASC rows are `CC-BY-3.0-US`). A `CC-BY-3.0-US` row requires `ATTRIBUTION.md` to name MASC. No file path names an evaluation-only set (WikipediaHomographData,
   heteronym-bench, Wikipedia, Misaki and similar names), except exactly `whd-mapping.tsv`. No `.tsv` file (except `MANIFEST.tsv`; in the data files only the `id`, `source` and
   `license` cells) contains a forbidden license or source term: share-alike, non-commercial, no-derivatives (CC-BY-SA, CC-BY-NC, CC-BY-ND), Wikipedia or Misaki. Each of
   `README.md`, `prompts/README.md` and `audit/audit-summary.md` declares `License:` with allowed ids only.
5. **Internal separation**: a sentence is in only one data file, a natural document is in only one split, and a synthetic (reading, template) pair is in only one data file.
6. **Evaluation overlays**: the rules of "Evaluation Overlays" for `regression.tsv` and `generalization.tsv` (or the staged copy given with `--generalization`). In the
   overlays, every cell except the sentence is scanned for the forbidden terms of step 4.
7. **Corpus files**: the schema of `cluster-sources.tsv` and `cluster-removals.tsv`, a pin and a public-domain basis for every `used` book, and no `used` book is a
   development or natural-holdout document.

### External leakage check (optional)

When `--eval-sets <dir>` or `TEXTEN_EVAL_SETS` is given, the command also compares every row with the evaluation sets. The folder holds neutral files that an operator prepares from local
copies of the evaluation data (they are never committed, and the folder must not be inside this one): every `*.txt` file is one set with one sentence per line (UTF-8), and every `*.tsv`
file is one set whose header row has a `sentence` (or `text`) column (the sentences) and which has no quoting. The name of a set is the file name without its extension. A row whose key
(lower-case alphanumerics) equals a key of any set is a finding, and so is a sentence of at least 8 words whose word 5-grams are at least 80 percent contained in the evaluation 5-grams.
Without a folder, the output says that the external leakage check was skipped; that is what CI does.

### Manifest

`MANIFEST.tsv` has two `#` comment lines, then one tab-separated line per file: `file sha256 bytes rows`, sorted by relative path with `/`, where `rows` is the number of lines minus the
header for `.tsv` files and the number of lines for other files. It does not list itself, `external/` or `work/`. **Any change of a listed file, including a Markdown reflow, changes
its hash: regenerate the manifest after the last edit of the folder.** The trainer only verifies the manifest; the current file was written once by a throwaway script, and the format above
is all a regeneration needs.

### Review of the data files

The large TSV files (`train.tsv`, `dev.tsv`, `holdout-natural.tsv`, `holdout-independent.tsv`, both provenance tables, `exclusions.tsv`, `gaps-v4.tsv`, `extension-candidates.tsv`,
`audit/*.tsv` except `audit/generalization-review.tsv` and `audit/regression-review.tsv`, and `check-output.txt`) cannot be reviewed line by line and are not listed in the review configuration. They are controlled instead by `MANIFEST.tsv` (which is reviewed:
any change of any file changes it), by the `check-data` gates, by the documented second-model audits (see Audit), and by a sampled review recorded in the pull request.

### How the files were built

The files were built by one-off builder and check scripts that are not part of the repository (they read local spike folders, the PartOfSpeech data and a local CMUdict cache). The recipe is
described in this README ("Provenance and Licensing", "Splits", "Harvest rules", "Inventory Extension"), the exact prompts are under [prompts/](prompts/README.md), and the per-row
provenance is in the provenance files. `work/` and `external/` are local caches that are ignored by git and are not part of the data.
