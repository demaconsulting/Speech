### PhonemeStream

**Purpose**: Provide the layout that both renderers share and the splitter that cuts a long text into parts of a bounded
size, so that the two voices cannot disagree on spacing or on where a text is cut.

**Data Model**: stateless static helpers. Constants: the smallest part limit a caller may ask for (16 symbols), the
reserve kept free in every part (10 symbols) and the clause marks after which a text is preferably cut
(`, ; : . ! ? — …`). The cost of an item is its number of Unicode scalar values plus one for the space that separates
it. `WordShape` holds the helpers over a span of phones that the sound rules of both renderers share: the ordinal of the
vowel with the primary stress, the vowel count, the symbol and the vowel test at an index, the flap test (a `t` between
a vowel or `r` and a reduced unstressed vowel, or a final `y` that the dictionary stresses secondarily, as in *ability*,
but not before an unstressed `AH` or `IH` and an `n`, as in *tightening*, nor before an unstressed full vowel, as in
*orangutan*), the test for an inflection ending and the test for the numbers thirteen to nineteen (`IsTeenNumber`: one
of the seven stems of the number names, `T`, a stressed `IY`, `N`, and then nothing, `TH`, `Z` or `TH S`; it also gives
the index of the `-teen` vowel; *routine*, *canteen*, *fifteener* and the compound *fifteen-year-old* do not match).
`IpaSymbols` holds the two symbol tables (the character vocabulary of Kokoro's tokenizer and the Piper voice's
`phoneme_id_map`) and translates a host IPA string into the symbols of one voice, or reports that it cannot be
represented completely.

**Key Methods**:

- **Join(pieces, items, openingMarks, standaloneMarks, attached)**: concatenates the rendered pieces of the items: an
  item with an empty piece adds nothing; a word is separated from the previous output by one space unless it follows an
  opening mark or is attached to the word before it (a weak-form group); a closing mark attaches to the word before it;
  an opening mark gets a space before it and none after; a standalone mark (a dash) stands between spaces
- **StartsWithVowel(items, index)**, **NextWordText(items, index)**: what the next word is, which some weak forms depend
  on
- **IsStranded(items, index)**: whether nothing in the same phrase follows the word before `index`: there is no item
  there, or it is a punctuation item whose first character is a clause mark (`, ; : . ! ? …`), a dash (`— –`) or a
  closing mark (`) ] } ” ’ »`); an opening mark (`( [ { “ ‘ «`), a straight quote, a hyphen and any other
  item do not strand the word. The rule is every punctuation mark of `WordTokenizer.PunctuationMarks` except those
  non-stranding ones, so a mark added to the tokenizer strands by default and a test lists them all. A stranded `to`,
  `has` or `than` is spoken in its full form (see *WeakForms*)
- **Split(items, pieces, maxSymbols, render)**: with the budget `maxSymbols` minus the reserve, takes as many items as
  fit; when that is not all of the rest, the part ends at the best phrase boundary among them: after the last clause
  mark when the part holds at least a fifth of the budget, otherwise before the last conjunction or relative word
  (`and`, `that`, `which` ...) when it holds at least two fifths, otherwise after the last word that is not a function
  word (a word of the weak-form table or a conjunction) when it holds at least half, and otherwise after the last item
  that fits, so a part is not cut between a function word and the word it belongs to (`of | devotion`); a single item
  longer than the budget is one part; the run of items is rendered by the renderer's own function, so the part is
  exactly what `Render` gives for that stretch, and a part that renders to nothing is omitted. The reserve exists
  because rendering a run can differ from the sum of the pieces by a few symbols at its edges (a linking `ɹ`, a
  different weak form of `the`)

**Error Handling**: the helpers do not validate their arguments (the renderers do, before calling them); an empty
sequence gives no part.

**Dependencies**: the result types of the PhonemizerSubsystem.

**Callers**: `EspeakIpaRenderer` and `MisakiRenderer`.
