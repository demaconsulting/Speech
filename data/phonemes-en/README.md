<!-- markdownlint-disable MD013 MD060 table-too-wide -->

# Phonemes.En Data

License: BSD-style (CMUdict); nothing is committed from CMUdict itself

The inputs and pins behind the embedded pronunciation lexicon of `DemaConsulting.Speech.Phonemes.En`. The lexicon is derived
from the CMU Pronouncing Dictionary (CMUdict) and nothing else: no misaki, WikiPron or espeak-ng data is used anywhere in this
repository. This folder holds only the pins; the dictionary itself is fetched into a local, git-ignored cache and the derived
resource lives in the library. Nothing here is legal advice.

## Contents

| File | What |
| --- | --- |
| [MANIFEST.tsv](MANIFEST.tsv) | pins: SHA-256, size and row count of the CMUdict input and of the uncompressed lexicon and letter-to-sound model images; verified by `build-lexicon --check` and `train-lts --check` |
| [reading-pronunciations.tsv](reading-pronunciations.tsv) | the reviewed, frozen ARPAbet pronunciation of every heteronym reading id of `DemaConsulting.Speech.Text.En` (398 rows: `reading_id`, `arpabet`, `source`); embedded in the library |
| [form-overrides.tsv](form-overrides.tsv) | the few inflected spellings the morphology rules cannot derive from a reading's headword (`does`, `lives`, `dove` ...); embedded in the library |
| [lexicon-corrections.tsv](lexicon-corrections.tsv) | the reviewed corrections of the few CMUdict entries that are transcription errors (`nobly`, `novelly`, `animating`, and `mic`, the clipped microphone, which CMUdict lists as the name Mick, and `vehicle` with its three other forms, which it lists with an `h` first, and the name `zhu`, which it lists with the voiced fricative `ZH`; and eleven narrow, single-entry fixes, each reviewed alone and none of them a rule: `legit`, `alchemist` and `segue`, whose first variant is the wrong one (`segue` lists the first syllable only, `S EH1 G`, which the voice said as "seg"; the second variant `S EH1 G W EY0` is the word, so the other `-gue` words ending in `G`, `league`, `plague` and `vogue`, are right and no rule is warranted), `matisse` and `matisse's`, whose vowels and stress are not the French painter's ma-TEES (`M AA0 T IY1 S`, with the ah of the American dictionaries), `tsunami`, whose first variant has the audible t of the ts- form and whose second variant, the one without it that American speech usually says, was chosen after a listening review (its plural and possessive follow the corrected stem), `espy`, listed as the name, `evacuate`, `figuratively`, `gravest` and `immeasurable`, whose vowels or stress disagree with their own stems and forms; and `doorknob` with its plural `doorknobs`, which CMUdict lists with the vowel of *do* where every other `door` word has the vowel of *door*; and `router` with its plural `routers`, which CMUdict lists with the British vowel of *too* first and the American vowel of *cow* second, so the dictionary's own second variant is taken, a dialect pair of one word and not a rule; and `copilot` and `costar` with their plurals, which CMUdict lists with no stress on the vowel of the second element, so the voice ran the two elements together: an audit of its `co` compounds found only these two, and the secondary stress is added, while a `co` compound the dictionary lacks is built by a prefix rule of the word pronouncer, not by a row): `word`, `arpabet` and the reason; embedded in the library and consulted by the word pronouncer before the dictionary (the dictionary image and its pins are not touched) |
| [lexicon-additions.tsv](lexicon-additions.tsv) | the reviewed additions of the few words CMUdict lacks whose letter-to-sound guess a listener flagged (e.g. `agave`, `aquiver`, `papyrus`, `besmirch`, the acronyms read as words `vtol` and `evtol`, the Latin plurals `succubi` and `incubi`, the plural `zhus` of the name `zhu`, the verb form `mic'd`, which the morphology would give as a contraction, and the stems of the narrow, single-entry additions `erasure`, `servitor`, `gibbous`, `obelisk`, `duvet` (US doo-VAY), `qwerty` (KWER-tee) and `bas` (the French word of bas-relief with its silent s, which the morphology read as the plural of `ba`), the Platonic solids `dodecahedron`, `icosahedron` and `hexahedron` (a closed family that the dictionary half lists), `wendigo` and `readme` (the imperative read me), `cerebrospinal`, `cerebrum`, `choroid`, `cognitohazard`, `genomic` and `krylon` (the words of the proofreader flags of 2026-12-14), each reviewed alone and none of them a rule): `word`, `arpabet` and the reason; embedded in the library and consulted by the word pronouncer after the dictionary (an addition never shadows a dictionary word). The other forms of a corrected or added word (`espied`, `alchemists`, `mics`, `besmirched`, `obelisks`, `segues`, `duvets`) are not rows: the morphology reads the reviewed corrections and additions as stems |
| [reading-gaps.tsv](reading-gaps.tsv) | the committed list of (spelling, reading id) pairs that cannot be resolved; expected to be empty (header only) |
| [renderer-corpus.tsv](renderer-corpus.tsv) | 300 own-written sentences (CC0) that, with the golden sentences, make the tuning corpus of the renderer measurement (`measure-oracle`; see `docs/evaluation/phonemes-en/renderers.md`) |
| [renderer-validation.tsv](renderer-validation.tsv) | 60 further own-written sentences (CC0), written after the renderer rules were frozen and used only for the held-out measurement |
| `external/` | git-ignored local cache: `external/cmudict/cmudict.dict` and its `LICENSE` (never committed) |
| `work/` | git-ignored scratch for measurements (never committed) |

## CMUdict (the only pronunciation source)

- **Source**: <https://github.com/cmusphinx/cmudict>, file `cmudict.dict` (the same pin as `data/text-en/README.md`).
- **Pin**: SHA-256 `81917843c7f44ce2b094ac63873c2c7a4cf802040792c455ba3ca406891c3d22`, 3,618,488 bytes, 135,166 lines.
- **License**: BSD-style, copyright 1993-2015 Carnegie Mellon University. The notice is reproduced in
  `src/DemaConsulting.Speech.Phonemes.En/PACKAGE-LICENSE.md` and `THIRD-PARTY-NOTICES.md` and travels with the package.
- **Fetch** (from the repository root; the build verifies the hash and refuses any other file):

```pwsh
New-Item -ItemType Directory -Force data/phonemes-en/external/cmudict | Out-Null
curl.exe -sSL -o data/phonemes-en/external/cmudict/cmudict.dict https://raw.githubusercontent.com/cmusphinx/cmudict/master/cmudict.dict
curl.exe -sSL -o data/phonemes-en/external/cmudict/LICENSE https://raw.githubusercontent.com/cmusphinx/cmudict/master/LICENSE
```

## The Embedded Lexicon

`src/DemaConsulting.Speech.Phonemes.En/Resources/cmudict-en.bin.gz` is built from the pinned file by the tools project:

```pwsh
dotnet run --project tools/DemaConsulting.Speech.Phonemes.En.Tools -- build-lexicon           # writes the resource and the image row of MANIFEST.tsv
dotnet run --project tools/DemaConsulting.Speech.Phonemes.En.Tools -- build-lexicon --check   # verifies them (exit 1 when stale)
```

The rules (implemented in `tools/DemaConsulting.Speech.Phonemes.En.Tools/LexiconSubsystem/`):

- Only headwords of the letters a to z and apostrophes are kept: 133,973 of the 135,166 entries (hyphenated words and words with
  periods are dropped).
- `word(2)`, `word(3)` ... are ordered variants of `word`; the first is the default. Two identical repeated variants are dropped.
  Result: 124,926 words, 133,971 pronunciations.
- Each ARPAbet phone is one byte (consonants 1 to 24, each vowel with its stress digit 0, 1 or 2 from 25 to 69); words are sorted
  by ordinal order and front-coded in blocks of 32; the image is gzip-compressed. Image 1,675,386 bytes, resource about 0.8 MB (budget 1 MB).
- `--check` re-derives the image from the pinned source and compares it with the committed resource decompressed (the compressed
  bytes depend on the runtime's deflate and are never compared) and with `MANIFEST.tsv`, and proves that every entry reads back
  identical through the library's lookup.
- The morphology rules that derive words the lexicon lacks are measured against the lexicon itself with `measure-morphology`.
- The lexicon is the dictionary's own content, so a wrong entry is spoken wrong. The few that are transcription errors are
  corrected by `lexicon-corrections.tsv` at run time (found by comparing every word that is a stem plus a neutral suffix
  with its stem's entry and reading the disagreements, or by a listener's flag; the phonemizer's test over every word of the dictionary proves the
  corrections are the only words that are not pronounced as the dictionary lists them). The word pronouncer reads the
  corrections and the additions as stems of the morphology rules and of the prefix rule, in the order of a word on its own
  (correction, dictionary, addition), so a form that the dictionary lacks follows a corrected or added stem (`espied`,
  `alchemists`, `obelisks`); `measure-morphology` keeps reading the dictionary alone.

## Reading Pronunciations

The English text analysis labels a heteronym such as `record` with a reading id (`record.noun`, `record.verb`); the phonemizer needs
a pronunciation for every one of the 398 ids. CMUdict lists the variants of a heteronym but not which belongs to which sense, and
about a quarter of the heteronyms lack a variant altogether, so the mapping is a reviewed table, built like this:

- `propose-readings` proposes a row per reading id from CMUdict (variants matched by stress signature, so the noun gets the initial
  stress and the verb the final stress; `-ate` and `-ment` endings by sound rule) into the git-ignored `work/` folder.
- The proposals were reviewed and corrected by hand, then the whole table was audited a second time against the resolved
  pronunciation of every (spelling, reading id) pair. No misaki, WikiPron or espeak-ng data was consulted for any row.
- Each row's `source` says where it came from: `cmu#N` (variant `N` of the lemma in CMUdict), `rule:<name>` (derived from a CMUdict
  entry by a named sound rule) or `authored` (written from the CMUdict base entry and phonetic knowledge; this includes the three
  lemmas CMUdict lacks, `analyse`, `pasty` and `rerelease`, and two of the three readings of `id`: the identifier `AY1 D IY1`, a sound that CMUdict lists only
  as the plural `ids`, and the contraction `AY1 D`, taken from its entry for *I'd*; a reading pronunciation need not be a variant of the lemma in CMUdict, and
  the third reading of `id`, the Freudian id, is `cmu#1`).
- A row is the pronunciation of the reading's own headword. An inflected spelling (`records`, `abused`, `abusing`) is that
  pronunciation plus the sound of the ending by the morphology rules; `form-overrides.tsv` holds the spellings that rule cannot give.
- `propose-readings --check` verifies the table: exactly the inventory's reading ids, every `cmu#N` row equal to the lexicon's
  variant, every one of the 863 (spelling, reading id) pairs of `data/text-en/forms.tsv` resolves, and the pairs that do not are
  exactly the committed `reading-gaps.tsv` (there are none). The library's tests assert the same, and the readings golden
  corpus (`test/DemaConsulting.Speech.Phonemes.En.Tests/TestData/readings-golden.tsv`, one sentence per reading id) pins the
  pronunciation of every reading id end to end.

```pwsh
dotnet run --project tools/DemaConsulting.Speech.Phonemes.En.Tools -- propose-readings            # writes work/reading-review.tsv and a proposed table
dotnet run --project tools/DemaConsulting.Speech.Phonemes.En.Tools -- propose-readings --check    # verifies the committed tables (exit 1 when inconsistent)
```

## The Embedded Letter-To-Sound Model

`src/DemaConsulting.Speech.Phonemes.En/Resources/lts-en.bin.gz` pronounces a word that neither the lexicon nor the morphology
rules know. It holds the weights of three small neural networks (a phone network, a primary-stress network and a
secondary-stress network, quantized to integers) that the tools project trains from the pinned CMUdict alone:

```pwsh
dotnet run --project tools/DemaConsulting.Speech.Phonemes.En.Tools -- train-lts           # trains on all entries (about 8 minutes), writes the resource and the lts-en.bin row of MANIFEST.tsv
dotnet run --project tools/DemaConsulting.Speech.Phonemes.En.Tools -- train-lts --check   # retrains and verifies them (exit 1 when stale)
dotnet run --project tools/DemaConsulting.Speech.Phonemes.En.Tools -- benchmark-lts       # the held-out benchmark behind docs/evaluation/phonemes-en/oov.md
```

The training is deterministic (seeded, fixed-order arithmetic, no dependence on the number of cores), so `--check` compares the
re-derived image with the committed resource decompressed and with the image row of `MANIFEST.tsv`. The shipped model is trained
on all entries with exactly the settings of the model that `benchmark-lts` trains on the training part of a stem-family
split to measure held-out quality; the evaluation record `docs/evaluation/phonemes-en/oov.md` states the numbers, the split and
the decision against the rules and g2p_en alternatives.

## Measurement Oracles (local only)

espeak-ng (GPL-3) and misaki may be installed on a developer machine **outside the repository** purely to measure the renderers.
No project references them, and their outputs and any data derived from them are never committed; only aggregate numbers and this
project's own golden files are. The tools command `measure-oracle` exports our renderings of the corpora
(`renderer-corpus.tsv`, `renderer-validation.tsv`, the golden sentences and the most frequent dictionary words of the text-analysis
training sentences) to a folder outside the repository (or the git-ignored `work/` folder) for a comparison script kept outside the
repository; the aggregate numbers
and the phonetic classes of disagreement are recorded in `docs/evaluation/phonemes-en/renderers.md` and `renderers.tsv`.

## Third-Party Test Data

`test/DemaConsulting.Speech.Onnx.Piper.Tests/TestData/en_US-libritts_r-medium.onnx.trimmed.json` is a trimmed copy of the
configuration of the Piper `en_US` `libritts_r` medium voice (the fields this repository reads, including the
symbol table `phoneme_id_map` with 159 symbols). The voice is
licensed CC BY 4.0 (trained on LibriTTS-R, OpenSLR resource 141, <http://www.openslr.org/141/>; voice from the Piper project,
<https://github.com/OHF-Voice/piper1-gpl>); the attribution is in the file itself. The Piper tests use it to build the voice's symbol
table, and the Phonemes.En tests link the same file to prove that the renderer emits no symbol the voice does not know.
