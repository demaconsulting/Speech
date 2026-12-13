# English Text Analysis

This chapter describes the optional `DemaConsulting.Speech.Text.En` package: an English implementation of
the `ITextAnalyzer` seam that a synthesis model can supply (see "Text analysis for model authors" in the usage guide for
the seam itself). It gives a phoneme-driven engine the sentence-level context it needs to say English text well: the
part of speech of each word, how abbreviations, symbols, initialisms and numbers are spoken, which sentence a word is
in, and which reading a heteronym such as "record" has. The analysis is delivered as **annotations on ranges of the
original text**; the text itself is never rewritten.

The details of the annotation values may still change between versions. The command-line tool and the demo
application have no switch for it, but they use it: the Kokoro and Piper models (see "Kokoro and Piper" in the
synthesizing chapter) return an `EnglishTextAnalyzer` from `ISynthesisModel.TextAnalyzer`, so `speech-cli speak` and
the demo speak numbers, dates, URLs and heteronyms the way this chapter describes. Install it with:

```bash
dotnet add package DemaConsulting.Speech.Text.En
```

## Using the Analyzer

A model for English returns the analyzer from `ISynthesisModel.TextAnalyzer`, and its backend implements
`IAnnotatedSynthesisBackend` to receive the annotations of each chunk:

```csharp
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;

// In your ISynthesisModel implementation (one shared instance is fine; it is thread-safe):
//     private static readonly ITextAnalyzer Analyzer = new EnglishTextAnalyzer();
//     public ITextAnalyzer? TextAnalyzer => Analyzer;
```

The Speech library calls the analyzer once per request, before it splits the text into chunks, and re-bases the
annotations onto each chunk. An annotation that a chunk boundary would split is dropped rather than clipped, so the
analyzer only produces spans that the chunker never cuts. The analyzer
also supplies authoritative sentence boundaries, so the abbreviation period of "Dr. Smith" does not split a sentence
and the period of "Main St. It is nice." does. A model that supplies this analyzer should keep
`ISpeechModel.NormalizeText` as the identity (the default), because the analyzer already describes how abbreviations and
numbers are spoken and two normalizations would disagree.

## The Annotations

There are six annotation kinds. Each has a typed reader on `TextEnAnnotations`; a reader returns `false` for another
kind or a malformed value and never throws. A backend ignores every kind it does not recognize.

| Kind | Reader | Value | Meaning |
| --- | --- | --- | --- |
| `en.upos` | `TryReadPartOfSpeech` | `NOUN`, `VERB`, ... | The Universal Dependencies part of speech of a word |
| `en.norm` | `TryReadReplacement` | plain words | Speak these words instead of the covered text |
| `en.spell` | `TryReadReplacement` | `F B I` | Speak these letters by letter name |
| `en.pron` | `TryReadPronunciation` | `ipa:...`, `arpabet:...` | Phonemes for the covered word |
| `en.reading` | `TryReadReading` | `record.noun` | The reading id of a heteronym |
| `en.reading-confidence` | `TryReadReadingConfidence` | `0.000` to `1.000` | How sure the model is |

All offsets are UTF-16 indices into the text the analyzer received. `en.norm` and `en.spell` are the *replacement*
annotations. They are ascending, never overlap each other, and never start or end on whitespace, so a backend can apply
them as one ordered sequence. `en.pron` marks a word that is **not** replaced. `en.upos` is independent of everything
else and may overlap any other annotation.

**What gets annotated.** A word gets `en.upos` (punctuation and symbols do not). Normalization annotates only what is
spoken differently from how it is written:

- abbreviations (`Dr.` is `Doctor`, `St.` is `Saint` or `Street` from the words around it, `Jan.` is `January`, and the
  titles and nouns of a closed table such as `Rep.`, `Det.`, `Govt.`, `Univ.` and `Qty`; a title that is also a word,
  such as `Fr.`, `Del.`, `Sec.` or `Hon.`, is read only before a capitalized word; `WWI`, `WWII` and `WW2` are `World
  War one`, `World War two`, while `pre-WWII` stays spelled; the chat abbreviations `fwiw`, `imo`, `imho`, `tbh`,
  `btw`, `afaik`, `afaict` and `iirc` are read in full in any of their three case forms and `omg` is spelled; `CLI`,
  `cli` and `Cli` are spelled `C L I`, while the hyphenated `speech-cli` is left as written)
- symbols (`&` is `and`, the copyright sign is `copyright`) and typographic apostrophes in contractions (which are
  canonicalized to the plain `'`)
- initialisms, as `en.spell` (`FBI` is `F B I`, `U.S.` is `U S`, a glued meridiem such as the `pm` of `5pm` is `P M`);
  the plural of a listed or vowel-less initialism is the letters and the clitic `'s` (`SCPs` is `S C P` as `en.spell`
  and `'s` as `en.norm`, spoken like the possessive `SCP's`; `CDs`, `URLs`, `MPs` likewise), while the plural of an
  acronym read as a word (`NASAs`) is left; the plural or possessive of an initialism with a vowel that is not listed
  (`AICs`, `AIC's`, `GIFs`, `UAVs`) is left by the text analysis and the phonemizer speaks it like the stem, the letter
  names and the ending (`AICs` is `A I Cs`), so a stem that is a reviewed word keeps that word in the plural; so is the
  initialism on either side of a slash pair of words (`missing/KIA` is `missing slash K I A`, `DOA/POW`, `KIA/WIA`),
  each side decided as a token of its own; an acronym read as a word (`NASA/ESA`), a one-letter side (`A/V`) and
  mixed-case words (`Yes/No`) are left, and a hyphen pair (`POW-MIA`) is not split; a listed initialism that is also a
  word (`US`, `IT`, `AM`) is left as written in a shouted sentence and in a shouted run of capital words in a mixed
  sentence (`FOR I AM CHARLES LE SORCIER!`), but not beside a number or among other initialisms (`10 AM`,
  `the US FBI CIA`); likewise an ordinary English word without a vowel letter, of a closed list (`BY`, `MY`, `WHY`,
  `TRY`, `SKY`), is left as a word in a shouted run with two other capital words (`Read the sign: NOTE BY TEST
  SUBJECT.`) and spelled as letters otherwise (`BY 2026`, `TRY AGAIN please`)
- a lone capital `A` that labels a noun, as `en.spell` (`Lid A`, `Plan A`, `Vitamin A`, `Grade A beef`, `an A`,
  `the answer is A` are the letter name, like `Exhibit B` and `Type O`): the article is a lower-case word in running
  text, so the capital is the letter when it follows an article or a determiner, or an ordinary word that is not
  shouted, with no capitalized word after it. A title (`Make A Wish`, `Return Of A King`, `Have A Nice Day`), a sentence
  start (`A man came`), a shouted sentence (`WHAT A DAY`), `I A`, `A-list` and a name with an initial (`Mark A Smith`)
  keep the article; the list of grammar words that guard a title is closed (there is no tagger at this stage), and a
  title with a lower-case continuation (`Make A wish`) reads the letter
- en-US numbers: cardinals, thousands separators, negatives, decimals, ordinals, percentages, fractions, years and
  decades, currency (`$5.50` is `five dollars and fifty cents`), a closed list of units (`5 kg`, `72°F`, `205 kPa`; the
  units written like a word or a letter, such as `in`, `m` and `s`, only where nothing else can stand:
  `10 cm (4 in) tall`, `5 m x 5 m`, `300 m from the station`; a glued `10m` is `ten meters` and a glued `10m` before a
  counted noun is `ten million`, `10m people`; a number and a unit that modify the noun after them take the singular
  unit, `a 5 km walk` is `a five kilometer walk`, `the 100 m race`, `a 10m drop`, `a 12 kg bag`, `a 90 min drive` and
  the hyphenated `10-km` and `5-kg`, while a measure that stands alone keeps the plural, `300 m of rope`,
  `ran 10 km yesterday`, `10 km away`, `it dropped 10 m` and `10 m tall`; the rule is lexical (a determiner or
  possessive before the number, a noun after the unit, closed lists of function words and verbs that follow a measure,
  with no part of speech involved), so a verb that is not in the lists, such as `the 5 km glimmered`, reads the unit
  singular), dimensions (`2 x 4`, `1920x1080` with `by`, and between glued measures `10m x 10m x 10m` is
  `ten meters by ten meters by ten meters`; a spelled capital or a word before the sign, a variable and a sign without
  spaces are left as written), `~1000` as `approximately one thousand`, clock times, numeric and month-name dates,
  ranges, phone numbers and dotted numbers (`1,234` is `one thousand two hundred thirty four`, `1990s` is
  `nineteen nineties`), the number of a hyphenated compound (`12-year-old`), a plain integer joined to one capital
  letter by a hyphen (`033-D` is `zero three three D`, `3-D` is `three D`), and a number with a glued capital letter or
  `k` (`10K` is `ten K`, `5G`, `3D`)
- telephone numbers, each digit by digit with its hyphens and brackets kept as pauses: a local number (`567-8901`),
  ten digits as 3, 3 and 4 with hyphens or periods and an optional country prefix 1 (`234-567-8901`,
  `1-234-567-8901`, `234.567.8901`), the same with the area code in brackets (`(234) 567-8901`, `(234)-567-8901`,
  `1-(234)-567-8901`), and an international number (`+1 234 567 8901`, `+44 20 7946 0958`, `+33 1 23 45 67 89`: the
  plus sign is `plus`, 8 to 15 digits). A date, a year range (`1990-1995`), a range or score (`10-20`), another
  grouping and a version (`1.234.5678`) are not telephone numbers. Spaces and periods between the groups are not
  pauses
- web addresses: a URL with an `http`, `https` or `ftp` scheme or a leading `www`, an e-mail address and a bare domain
  with a well-known top-level domain are spoken with their separators as words (`john.smith@example.com` is `john dot
  smith at example dot com`; the scheme is spelled `H T T P S`, `www` is spelled, and the two slashes after the scheme
  are dropped); the words inside an address are left for the phonemizer
- letter-digit identifiers (`A4` is `A four`, `MP3`, `H2O`, `R2D2`) and a name joined to a number by a hyphen
  (`COVID-19`, `Catch-22`, `SCP-093-T2` is `S C P zero nine three T two`), keeping a possessive on the last word; the
  four digits of such an identifier are read as a year is, the way a person says a product or file number (`SCP-2639`
  is `S C P twenty six thirty nine`, `SCP-4715` is `forty seven fifteen`, `SCP-2000` is `two thousand`, `SCP-3008` is
  `three thousand eight`, `SCP-1001` is `ten oh one`, `RTX4090` is `R T X forty ninety`), while three digits stay a
  cardinal (`SCP-579`) and a leading zero stays digit by digit (`SCP-049`, `SCP-0123`); a lower-case prefix before an
  initialism, an identifier or such a name is a word of its own with the hyphen gone
  (`pre-SCP-035` is `pre S C P zero three five`, `anti-SCP`, `ex-FBI`, `pre-WW2`), while `anti-NATO` and `pre-COVID-19`
  are left as written
- digit groups joined by a hyphen that are not a telephone number, a date or a range are read digit by digit with the
  hyphen spoken as the word `dash`: `049-2` is `zero four nine dash two`, `035-04` is `zero three five dash zero four`,
  `123-45-6789` is `one two three dash four five dash six seven eight nine`, and the same hyphen inside an identifier
  after letters (`SCP-049-2` is `S C P zero four nine dash two`, `MK-12-3`, `ID-123-45`) and after an identifier of
  letters and digits (`O5-2` is `O five dash two`, `B12-3`) while the hyphen between the letters and the first number
  (`SCP-049`) is not spoken. A `#` glued before such groups is a label: the word `number`, then the groups as an
  identifier whatever they are (`#217-6` is `number two one seven dash six`, `#1-3` is `number one dash three`,
  `#555-1234` is `number five five five dash one two three four`), never a range, a score, a date or a telephone number;
  the same groups without the `#` keep their readings, and `#5`, `#2024-goals` and a hashtag are unchanged. A plausible
  range (`5-10`, `10-20`), a year range (`1990-1995`, and the shorthand `1995-97`, which is
  `nineteen ninety five to ninety seven`), a score (`3-2`, `4-2`) and a date (`2024-01-15`) keep their own words, and a
  form that is not read at all (`10-20kg`, `1,000-2,000`) keeps its hyphen as written
- a date written with a month name is read per token: `January 5, 2024` is `January fifth, twenty twenty four`, and a
  day written before the month is spoken as a date in English (`15 March 2027` is `the fifteenth of March twenty twenty
  seven`, `1st March` is `the first of March`, `15 Mar 2027` is `the fifteenth of March twenty twenty seven`); no
  comma is added, a comma you wrote stays (`15 March, 2027` is `the fifteenth of March, twenty twenty seven`), and a
  written `the` is not repeated (`the 15 March` is `the fifteenth of March`)
- a numeric date whose two leading parts are both 12 or below (`07/12/2026`) is read in the day/month order of the
  `Culture` option (see *Options and Diagnostics*): month first (`July twelfth twenty twenty six`) or day first (`the
  seventh of December twenty twenty six`). A date that only one order makes valid (`25/12/2026`, `12/25/2026`) and a
  year-first date (`2026-12-07`) read the same under every culture
- a numeric date written with periods (`07.12.2026`, `7.1.2026`) is read as a date, **day first under every culture**
  (`the seventh of December twenty twenty six`), or month first when only that order is valid (`12.25.2026` is
  `December twenty fifth twenty twenty six`): it needs exactly three parts, a one or two digit day, a one or two digit
  month and a four-digit year with the year range of a slash date (1000 to 9999), and a valid day and month. A two-digit
  year (`07.12.26`), a year-first form (`2026.12.07`, `2024.1.15`), a month of zero (`10.0.2026`), a version (`1.2.3`,
  `1.2.30`), an address (`192.168.1.1`) and a decimal (`3.14`) are not dates and stay numbers. A version number whose
  last part has four digits (`2.1.1234`) is read as a date: that is a known limit of the shared year range
- an address or a version written with periods (three or more groups that are not a date) is read with the word `dot`
  between the groups: an address of exactly four groups of one to three digits, each at most 255, digit by digit
  (`192.168.1.1` is `one nine two dot one six eight dot one dot one`), and every other version with cardinal groups
  (`1.10.2` is `one dot ten dot two`, `4.12.7` is `four dot twelve dot seven`) and a group with a leading zero or more
  than three digits digit by digit (`10.0.19045` is `ten dot zero dot one nine zero four five`). A `v` or `V` glued to
  the number is the word version (`v1.2.3` is `version one dot two dot three`, and `v2.0` is `version two dot zero`),
  and a pre-release tag after a hyphen is part of the version when it is one of `alpha`, `beta`, `rc` (spelled `R C`),
  `preview`, `dev`, `snapshot`, `nightly`, `final` and `stable` (`1.2.3-beta` is `one dot two dot three beta`). A
  decimal of two groups keeps `point` (`3.14`, `2.1`), and a section number such as `2.1.1` is read as a version. Known
  limits: a four-part version of small parts (`1.10.2.3`) is read as an address unless a version word (`version`,
  `release`, `build`, `revision`, `ver`, `rev`) is directly before it, a tag with a number (`1.2.3-rc1`) and `v2`
  without a dot are left as written
- a hyphen between two numbers is a range (`to`) only when it is plausible: the left number has at most four digits
  and the right number is larger (`pages 10-20`, `1990-1995`), or both have at most three digits (a score such as
  `4-2`), or the pair is a year span in shorthand (a left year from 1100 to 2099 and two digits above its last two,
  `1995-97`, `2020-21`). Anything else is a part number read as an identifier: `10029-116` is `one zero zero two
  nine dash one one six`, `5495-22` is `five four nine five dash two two`, and so are a reversed or equal pair of
  four-digit numbers (`2024-2020`). A left number of five or more digits is always an identifier, so
  `10000-20000` is `one zero zero zero zero dash two zero zero zero zero`; an en dash (`10000–20000`) keeps the
  range reading
- Roman numerals in the contexts where they are numbers: a numeral from `II` to `XXXIX` (capitals, canonical form) after
  a designator noun (`class`, `level`, `type`, `phase`, `stage`, `tier`, `grade`, `category`, `mark`, in any letter
  case) is its cardinal (`Class III` is `Class three`), and so is a numeral up to `XCIX` after a noun that numbers the
  divisions of a written work or of a body of law (`chapter`, `part`, `volume`, `act`, `scene`, `book`, `section`,
  `appendix`, `article`, `title`: `Chapter IV` is `Chapter four`, `Chapter XLII` is `Chapter forty two`, `Title IX` is
  `Title nine`); a numeral after `World War` is its cardinal too (`World War II` is `World War two`, and the single `I`
  only in `World War I`), a numeral up to `XCIX` after `Super Bowl` is its cardinal (`Super Bowl LVIII` is
  `Super Bowl fifty eight`), a short name joined to such a numeral by a hyphen (`AR-II` is `A R two`, `MK-IV`) is its
  spelled letters and the cardinal, and a numeral after a digit group of an identifier is `dash` and the cardinal
  (`SCP-045-IV` is `S C P zero four five dash four`; a single letter, a value above 39 and a non-canonical form keep
  their reading). The lists of designator nouns are closed by necessity: a Roman numeral is converted only in these
  clear contexts, so `an IV drip`, `MIX`, `CIVIL` and `Rocky II` are never read. A **regnal number** is read as *the*
  and an ordinal: a numeral directly after the given name of a ruler from a closed list (`Henry VIII` is
  `Henry the eighth`, `Elizabeth II`, `Louis XIV`, `Charles III`, `Pius XII`, `Henry VIII's`), or after a title and a
  name (`King Zog II`, `Pope John Paul II`); a single letter is read only after a title and a listed name for `I`
  (`Queen Elizabeth I`) and directly after a listed name for `V` and `X` (`Henry V`). A sequel, a brand or a person with
  a numeral (`Rocky II`, `Final Fantasy VII`, `Apollo XI`, `Malcolm X`, `Henry Ford II`), a single letter (`Vitamin C`,
  `Type D`, `Level V`, `Chapter I`, `Then Henry I went home`), a word or initialism made of numeral letters (`MIX`,
  `CIVIL`, `DID`, `MD`), a numeral above 39 (`Class XL`, `Edward XL`) and a numeral with no such word before it
  (`IV fluids`) are left as written
- bracketed asides that are not meant to be read: an editorial `(?)` or `(!)`, and a numeral that restates the number
  before it (`One (1)` is read once; so are a decimal, a number with separators and a fraction,
  `eight point five (8.5)`)
- invisible formatting characters such as a soft hyphen or a zero-width space, as an `en.norm` annotation with an empty
  value ("speak nothing") rather than a silent loss

The value of a numeric annotation is plain words separated by single spaces, with no hyphen, comma or digit (`twenty
four`, never `twenty-four`); the words of one construct are separate annotations (`January 5, 2024` annotates the `5`
and the `2024` and leaves the month name and the comma alone, and `$5 million` annotates `$5` as `five` and `million` as
`million dollars`), so apply each annotation on its own range.

## Consuming the Annotations in a Backend

To get the spoken text of a chunk, collect the replacement annotations, sort them by `Start`, copy the text between them
unchanged, and insert each `Value` in place of its range. A value already carries any single separating space it needs,
so insert nothing else, and an empty value means "speak nothing". When `TryReadReplacement` reports `isSpelled`, speak
each capital letter by its **letter name**, never as a word: a lone `A` in `A T and T` is a letter, not the article.
Only `en.spell` means spell out; an `en.norm` value is always spoken as words, whatever letters it holds, so never infer
spelling from its shape.

```csharp
var replacements = new List<(int Start, int Length, string Value, bool IsSpelled)>();
foreach (var annotation in annotations)
{
    if (TextEnAnnotations.TryReadReplacement(annotation, out var spoken, out var isSpelled))
    {
        replacements.Add((annotation.Start, annotation.Length, spoken, isSpelled));
    }
    else if (TextEnAnnotations.TryReadPronunciation(annotation, out var scheme, out var phonemes))
    {
        // The word keeps its text. If the backend supports `scheme` (Ipa or Arpabet), speak `phonemes` for it
        // instead of the backend's own letter-to-sound result; otherwise speak the word as usual.
    }
    else if (TextEnAnnotations.TryReadReading(annotation, out var readingId))
    {
        // For example "record.noun"; the matching "en.reading-confidence" annotation covers the same range.
    }
}

replacements.Sort((a, b) => a.Start.CompareTo(b.Start));
// Copy the gaps unchanged, insert each Value in place of its range, and spell the IsSpelled values by letter name.
```

A few rules make this safe to implement:

- A word is either replaced or pronounced, never both, and a word that has a reading has neither (the reading is
  emitted only for a word that is spoken as written), so a backend never reconciles two decisions for one word.
- A number the analyzer cannot read is not annotated, so a backend must still be ready to receive digits.
- A backend that cannot use a reading id or a phoneme scheme speaks the word as it would without the annotation.

## Options and Diagnostics

`EnglishTextAnalyzerOptions` configures the analyzer:

| Option | Default | Effect |
| --- | --- | --- |
| `Annotations` | all | `TextEnAnnotationSelection` flags `PartOfSpeech`, `Normalization` and `Reading` |
| `Overrides` | none | A dictionary of pronunciation overrides; needs `Normalization` |
| `LowConfidenceThreshold` | `0.60` | A reading below it is counted as low confidence (still emitted) |
| `Culture` | current culture | The day/month order of an ambiguous numeric date (`07/12/2026`) only |
| `Diagnostics` | none | An `ISpeechDiagnostics` sink that receives counts, never text |

Normalization works on the tokens alone and does not load the tagger, so selecting only `Normalization` is the cheap
option. The first request that needs the tagger (part of speech or readings) loads about 1.3 MB of embedded data and is
slower than the rest; a host that wants that cost paid early can analyze one short text at start-up. The analyzer is
thread-safe, keeps no per-request state and never retains the text it analyzes. A non-empty `Overrides` dictionary with
`Normalization` not selected makes the constructor throw an `ArgumentException` instead of silently ignoring it.

The `Culture` option takes the order from the culture's short date pattern: a date is read day first when the first `d`
of the pattern comes before its first `M` (`en-GB` `dd/MM/yyyy`, `de-DE` `dd.MM.yyyy`) and month first otherwise
(`en-US` `M/d/yyyy`, the invariant culture). A year-first pattern is decided the same way by its day and month, so
`ja-JP` (`yyyy/MM/dd`) is month first. The default `null` follows `CultureInfo.CurrentCulture` of the calling thread,
read on every call, so one shared analyzer follows each caller; an explicit culture is fixed when the analyzer is
constructed. Set `Culture = CultureInfo.InvariantCulture` (month first) wherever the reading must not depend on the
machine, such as a service or a test. The culture changes nothing but this order: `1,200` is `one thousand two hundred`
under `de-DE` too, and decimals, currency, times and fractions such as `3/4` are never read by culture. An ambiguous
date is counted as an ambiguous reading in either order.

The diagnostics sink receives counts only:

- `TextEn.Analysis`, once per analyzed text: `Analyzed one text: N sentences, N tokens, N annotations, N unknown words,
  N normalizations, N ambiguous readings, N numeric fallbacks, N overrides applied, N overrides ignored.` An *ambiguous
  reading* is an abbreviation or number read by a documented default, a *numeric fallback* is a number left as written
  (or read digit by digit) because of a limit, and the override counts say what your dictionary changed. The message is
  informational; do not parse it.
- `TextEn.Heteronym` (level `Info`), when readings were assigned: how many were classified, had a single candidate, came
  from an override, or fell below the threshold.
- `TextEn.Model` (level `Warning`), once per analyzer, only when the heteronym model is unusable; the analysis then
  continues without classified readings.

No event contains a word, a spoken replacement, a reading id or any content of a dictionary. `AnalyzeDetailed` returns
the per-word data (tokens, normalizations, clitic roles, readings) to the caller instead of a sink.

## Pronunciation Overrides

No built-in table knows a product name, a brand or a person's name, and some words are read wrongly by any general rule.
A host corrects them with a **pronunciation override dictionary**: whole words, each with an action, applied before the
built-in rules. Overrides work by annotation only, so every offset stays valid.

| Action | TSV | Payload | What the word gets |
| --- | --- | --- | --- |
| `Skip` | `skip` | none | Spoken as written; no built-in rule runs for it |
| `Say` | `say` | plain words | One `en.norm` annotation with the payload |
| `SpellOut` | `spell` | none | One `en.spell` annotation with its letters |
| `Pronunciation` | `pron` | `ipa:...` or `arpabet:...` | One `en.pron` annotation; the word is not replaced |
| `Reading` | `reading` | a reading id | `en.reading` with confidence `1.000`; the model is not asked |

Build the dictionary once in code (it is immutable and thread-safe) or load it from a tab-separated file that someone
who is not a programmer maintains:

```csharp
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;

var overrides = PronunciationOverrides.Create(
[
    PronunciationOverrideEntry.Say("Nginx", "engine ex"),                   // case-insensitive by default
    PronunciationOverrideEntry.Say("Kubernetes", "koo ber net eez", caseSensitive: true),
    PronunciationOverrideEntry.SpellOut("GIF", caseSensitive: true),
    PronunciationOverrideEntry.Pronounce("Polish", PronunciationScheme.Ipa, "ˈpoʊlɪʃ", caseSensitive: true),
    PronunciationOverrideEntry.Skip("NASA", caseSensitive: true),
    PronunciationOverrideEntry.Reading("record", "record.noun"),
]);

// Or from a file: PronunciationOverrides.FromTsv(File.OpenText("pronunciations.tsv"))
var analyzer = new EnglishTextAnalyzer(new EnglishTextAnalyzerOptions { Overrides = overrides });
```

The file has one entry per line, `word`, `case` (`sensitive` or `insensitive`), `action` and a payload for `say`, `pron`
and `reading`, separated by tabs (shown here as `→`); empty lines and lines starting with `#` are ignored:

```text
# domain terms
Nginx→insensitive→say→engine ex
Kubernetes→sensitive→say→koo ber net eez
GIF→sensitive→spell
Polish→sensitive→pron→ipa:ˈpoʊlɪʃ
NASA→sensitive→skip
record→insensitive→reading→record.noun
```

With these entries `Use Nginx today.` is spoken `Use engine ex today.`, `A GIF file` is spoken `A G I F file`,
`Polish food` keeps its text and gives the backend the phonemes, and `NASA` stays as written.

- **Whole words only.** An entry matches one whole word, never part of a word and never several words (a key cannot
  contain a space). The text is split the way the tagger splits it, so `NASA's` matches the key `NASA`, while the
  hyphenated `Nginx-based` is one word that matches only as a whole.
- **A key cannot end with a period.** `Dr.`, `Mr.` and `U.S.` belong to the built-in abbreviation rules.
- **Case.** A case-sensitive entry beats a case-insensitive one for the same word; matching never depends on the
  machine's culture (`nginx`, `Nginx` and `NGINX` all match `Nginx`, on a Turkish computer too). Prefer case-sensitive
  entries for names and acronyms (`US` and `us`).
- **Precedence.** An override beats every built-in rule for its word. The one exception is a word that an *earlier*
  match of a number or unit has already used: with an entry for `kg`, `5 kg` is still `five kilograms` (the override is
  counted in `overrides ignored`), while a `kg` on its own is overridden.
- **Sentence breaks never change.** An override changes how a word is spoken, never where a sentence ends.
- **Errors.** `Create` throws an `ArgumentException` for the first bad entry (`Entry 3: <reason>.`) and `FromTsv` an
  `InvalidDataException` (`Line 4: <reason>.`); the reason is a fixed text and never the word or the payload, because a
  dictionary can hold names that must not reach a log. A dictionary holds at most 10,000 entries.
- **Phonemes.** The schemes `ipa` and `arpabet` are a closed list; the library checks only the syntax of the phonemes,
  and whether a symbol is in your backend's inventory is for the backend to decide.

## Heteronym Readings

A heteronym is a word whose pronunciation depends on its meaning, such as the noun and the verb of "record". The
analyzer marks each such word of its inventory (208 words with 398 readings, US English) with two annotations on the
same range: `en.reading`, a *reading id* such as `record.noun` or `record.verb`, and `en.reading-confidence`. A small
trained model (about 350 KB) that ships inside the package chooses the reading from the words around the heteronym and
from the part of speech, one sentence at a time; there is nothing to download or configure, and the readings are part of
the default selection. `ReadingInventory.Default` lists the reading ids and the forms they can carry, so a host can
validate its own. The compounds `reread`, `misread` and `proofread` carry the two readings of "read" (`read.past` and
`read.present`), and a few grammatical cues that need no training help the model with a fronted base form ("read as I
might") and with a past narration ("the words which I read" in a sentence with "was" or "had").

The reading never overlaps a replacement or a pronunciation, and a word has at most one. A reading below
`LowConfidenceThreshold` is counted and flagged (`AnalyzedToken.IsLowConfidenceReading` in the detailed result) but
still emitted, so a backend that wants to ignore uncertain readings compares the confidence itself. A host that needs a
specific reading for a word fixes it with a `Reading` override, which beats the model. If the model is present but
unusable, the readings are disabled and one warning is reported.

## Seeing Which Idea and Rule Spoke a Span

To see why a text is spoken the way it is, run `speech-cli analyze --text "..." --explain`. For every span that is
spoken differently from how it is written it prints the idea of `data/normalization-examples/IDEAS.md` and the
decision-table rule (`T-yy.z`; `P-nn` for a prepare-stage character rule, `D-0` for a user directive) that produced it,
and for every heteronym word the chosen reading, its confidence, the runner-up and the terms that made the margin. The
command uses an internal explain API of this package, not a public one; the CLI guide describes the output.

## Accuracy

The figures below are agreement with labeled readings, measured on held-out sentences that were never used to train the
model or to choose any setting. A word that gets no reading counts as wrong. They are the committed evaluation records
`docs/evaluation/text-en/` (internal sets) and `docs/evaluation/text-en/external/` (external sets).

| Held-out set | Words | Model | Part of speech alone | Most common reading |
| --- | ---: | ---: | ---: | ---: |
| Natural sentences (266 documents) | 1,167 | 97.6% | 90.7% | 82.9% |
| Sentences written blind by a different model family | 1,972 | 97.2% | 91.2% | 51.3% |
| External: Wikipedia homographs (WHD `eval`) | 1,615 | 92.5% | 90.6% | 69.7% |
| External: heteronym-bench (299 sentences) | 299 | 97.3% | 80.3% | 36.1% |

"Part of speech alone" is the reading the tag of the word decides, and "most common reading" is the reading the form has
most often in the training data. The 95 percent intervals of the external figures are 91.2 to 93.8 percent (WHD) and
95.3 to 99.0 percent (benchmark). Ten refits of the whole model on resampled training rows give 95.6 to 97.7 percent on
the natural set and 96.2 to 97.3 percent on the independent one, which shows how much the figures depend on the
training draw; 299 sentences can tell little.

These numbers come with limits that you should know:

- **The labels are not human-verified.** The internal labels were chosen by a rule from the part of speech or by a
  language model and audited blind by a second model; no person reviewed them. The accuracy is agreement with those
  labels, not a listener's judgment of the pronunciation, and the phoneme error rate is not measured.
- **The natural set flatters the tagger.** Part of its sentences come from the data on which the part-of-speech tagger
  was itself trained. The set written by a different model family never reached the tagger and agrees within about one
  point, but it is synthetic text.
- **The gain over the tag comes from the hard cases.** Where the reading follows from the part of speech the tag alone
  is already right, and the model is sometimes worse there: "read" in the past tense is right for 11 of 17 natural
  sentences where the tag alone gets all 17. The improvement over the tag (about 5.6 points on the natural set, 95
  percent interval 3.2 to 8.2) comes from words whose reading depends on meaning.
- **Some readings are weak.** On the independent set, "bass" the fish, "sewer" the seamstress, "number" the noun,
  "August" the month, "bow" the weapon, "frequent" the verb and "put" are right in at most two of five sentences.
- **The external figures are lower and are informational.** The text is Wikipedia prose or a language-model-written
  benchmark, the labels follow another convention (our mapping of their ids to our readings is ours), and the external
  sets cover only the 162 homographs of WHD (which include the benchmark's 30 words), not the other 45 words of the
  inventory. They never gate a build, and the datasets themselves are never part of the repository.
- **Confidence is informative.** At a confidence of 0.90 or more the reading was right for 99.3 percent of the natural
  words (1,036 of 1,043); below 0.60 only about half were right (10 of 21 in the natural set, 30 of 53 in the other).

## Limitations

- **US English only.** The lexicons, the spelling of the spoken forms and the number conventions are those of written US
  English: a comma separates thousands and the period is the decimal point, whatever the `Culture` option says. Text in
  other conventions (`1,23`) is left as written and counted. The one culture-dependent choice is the day/month order of
  a numeric date that could be read either way, which follows the `Culture` option (month first for the invariant
  culture); a date written with periods (`07.12.2026`) is always day first, under every culture (`the seventh of
  December twenty twenty six`), or month first when only that order is valid (`12.25.2026`), and only when it has a
  four-digit year in the range of a slash date, so `07.12.26` stays a number and a version number such as `2.1.1234`
  is read as the date it looks like.
- **Not read yet; passed through unchanged.** Roman numerals other than those read above (see *What gets
  annotated*): a sequel or a person with a numeral (`Rocky II`, `Apollo XI`, `Malcolm X`), a surname with a generational
  suffix (`Henry Ford II`), a regnal number of a ruler who is not on the closed list of names and has no title before
  it, `Henry V.` before a word, `IV fluids`, `Class XL`, `Chapter I`, names before a number
  (`mid-1990s`), prefix currency codes (`USD 5`), `h:mm:ss` times, ratios, `1.5M`, feet and inches written with primes
  (`5'10"`), the ampere, kelvin, newton and watt letters (`5 A`, `300 K`, `5 N`, `60 W`), non-ASCII digits, file names
  and dotted names such as `report.pdf` or `Node.js`, a domain with a top-level domain outside the short list, and
  markup (the address of a Markdown link is spoken after its text). A backend must be ready to receive digits.
- **Number limits.** A cardinal has at most 15 digits; 16 to 64 digits are read digit by digit; longer runs, tokens over
  128 characters and decimals with more than 32 fraction digits are left as written. Each case is counted as a numeric
  fallback.
- **Written dates.** A month name is recognized in Title Case only, so a lowercase `15 may 2027` or `15 march 2027`
  stays `fifteen` (the verbs), and a Title Case `May` or `March` after a day number is a month. A day before a month is
  read `the Nth of Month` unless it follows a month itself (`Jan 5 Feb 3` stays month first) or the month starts the
  next sentence. A month abbreviation is expanded before a digit, with its period, or after a day number (`15 Mar`,
  `15 Mar 2027`, `15 Mar.` and `1 Sept` are `March` and `September`); a bare `Mar` elsewhere is spoken as written.
  `5th of January` is a plain ordinal, not a date.
- **Ambiguous numbers use documented defaults.** A bare `1999` is a year and a bare `1066` a quantity, `3/4/2024` is
  March fourth under a month-first culture and the third of April under a day-first one (the `Culture` option decides;
  without it, the culture of the calling thread) and `7/16` a fraction; each default is counted so you can see how often
  the analysis had to guess. A four-digit number after `about`, `around`, `approximately` or `roughly` is decided by
  what follows it, like a bare one (`around 1989,` is `around nineteen eighty nine`, `around 1989 people` is a
  quantity). A number from 2100 to 2999 is a year only after a year cue word such as `in`, `by` or `since`, or before an
  era, and only when no quantity follows it (`in 2134` is `in twenty one thirty four`, `in 2500 words` and a bare `2134`
  are cardinals).
- **One sentence at a time.** The reading model sees only its own sentence, and a heteronym that is not in the inventory
  gets no reading.
- **Retained text.** The analyzer keeps no reference to analyzed text. The tagger it uses keeps the characters of the
  words it tags in private per-thread buffers while it works; the package pins a tagger version that clears them when
  each call ends, including when it throws. Managed strings that the tagger creates itself (for example the normalized
  copy of a non-ASCII word) cannot be cleared, so a host with a strict memory-forensics requirement should account for
  that.
- **No throughput claim.** The analysis is linear in the length of the text, but no speed figure is made or verified.

## Reproducing the Numbers

The training data, the trainer and the evaluation records are in the repository folders `data/text-en/`,
`tools/DemaConsulting.Speech.Text.En.Trainer/` and `docs/evaluation/text-en/`. A maintainer can verify the internal
record and, with network access once, the external one:

```bash
dotnet run -c Release --project tools/DemaConsulting.Speech.Text.En.Trainer -- evaluate --check
dotnet run -c Release --project tools/DemaConsulting.Speech.Text.En.Trainer -- evaluate-external --fetch --write
```

The external datasets are fetched into a folder that version control ignores, from pinned revisions verified file by
file, and nothing of them is committed or shipped.
