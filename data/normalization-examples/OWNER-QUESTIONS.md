# Owner questions from the label governance pass

Each question below is a shape that the non-holdout corpus labels in two ways and that no decision (Q1-Q35, R1-R51)
settles. No row of these groups was relabeled. Counts are rows of `examples.tsv` outside the holdout (a row with several
tokens counts once). The "recommendation" lines are the labeler's suggestion only, not a decision.

## 1. `XL` that could be a size or the numeral forty

- **Reading A (size, letters)**: `Class XL` -> "Class X L" (ex-001970: "Size XL and Class XL and Level LI ..."), `AR-XL`
  -> "A R X L" (ex-001965), `SCP-045-XL` -> "S C P zero four five X L" (ex-002845). 6 rows: ex-001956, ex-001970,
  ex-001965, ex-001974, ex-000101, ex-002845.
- **Reading B (numeral forty)**: `Class XL` -> "Class forty" (ex-000096: "Class XL, Level LVII and Chapter CDXL end."),
  `AR-XL` -> "A R forty" (ex-002976: "The AR-XL rifle jammed."). 3 rows: ex-000096, ex-000099, ex-002976.
- **Nearest**: R7 ("Read only in clear contexts ... Sizes are not numerals"), IDEAS T-09.1.
- **Recommendation**: letters for `XL` unless a clear numbering word (Chapter, Section, Part, Level, Article ...) is
  directly before it; `Class` and a code prefix are not clear enough.

## 2. Roman numeral after a letter-code prefix and a hyphen (`AR-II`, `MK-IV`, `SCP-IV`)

- **Reading A (the numeral is a number)**: "The AR-II rifle jammed." -> "The A R two rifle jammed." (ex-002963); `MK-IV`
  -> "M K four" (ex-000089, ex-001943, ex-002964); `SU-XXVII`, `F-IV`, `ABC-XXXIX`, `CD-II`, `ID-III` ... 24 rows
  (ex-000089, ex-001943, ex-001944, ex-001945, ex-001964, ex-001965, ex-001973, ex-002963 to ex-002970, ex-002972,
  ex-002976, ex-002977, ex-002981 to ex-002984, ex-002988, ex-002989).
- **Reading B (letters)**: "See SCP-IV for details." -> "See S C P I V for details." (ex-002877); `SCP-IV` and `MK-IV`
  (ex-001976); "The Ar-II rifle jammed." -> "A R I I" (ex-002980). 3 rows.
- **Nearest**: R7 (`SCP-045-IV` -> "dash four" is the case after a digit group; a numeral with no digit group is not
  decided), R14 (letter-letter hyphens are silent), IDEAS T-09.
- **Recommendation**: keep reading A (24 rows) and relabel the three outliers; if R7 "only in clear contexts" is meant
  strictly, reading B is the consistent one instead (24 rows would change).

## 3. Non-canonical numerals (`IIII`, `XXXX`, `MMMM`)

- **Reading A (read as a number)**: "Class IIII, Class VX, Class IXX and Class XXXX end." -> "Class four, ... Class
  forty" (ex-000097); `SCP-045-IIII` -> "S C P zero four five dash four" (ex-000101). 2 rows.
- **Reading B (spelled letters)**: `Henry IIII`, `Charles XXXX` -> "I I I I", "X X X X" (ex-001993); `AR-IIII`
  (ex-001965); `SCP-045-IIII` -> "... I I I I" (ex-001973); `Super Bowl IIII` (ex-002081); `Class MMMM` (ex-001956);
  "The year MMMM is odd." (ex-002707). 6 rows.
- **Nearest**: R7, R33 ("every valid numeral reads as a number").
- **Recommendation**: reading B (only the canonical subtractive form is a numeral).

## 4. A valid numeral that is also a word or an initialism after a designator (`Class MIX`, `Class MI`, `Class DC`, `Class MD`)

- **Reading A (word or letters)**: "Class MIX and ... Class MI and Class DC and Class MD" -> "Class MIX ... Class M I
  ... Class D C ... Class M D" (ex-001955). 1 row.
- **Reading B (number)**: `Class CV` -> "Class one hundred five", `Class XC` -> "ninety" (ex-001956); `Level LI`,
  `Grade XC` (ex-001970). 2 rows.
- **Nearest**: R7 ("clear contexts"), Q3.
- **Recommendation**: a designator word makes the context clear, so read the numeral (reading B) except for the words on
  the word list (`MIX`).

## 5. `ESA` and `DID`: word or letters

- **Reading A (kept as words)**: `ESA` -> "NASA ESA" (ex-000175: "We met at AM FM CD in the US NASA ESA today."), "NASA
  slash ESA" (ex-000052, ex-001926); `DID` -> "CIVIL and DID" (ex-000102). 4 rows.
- **Reading B (spelled)**: `ESA` -> "E S A" (ex-002167, ex-003457, ex-003501, ex-003562); `DID` -> "D I D" (ex-001954,
  ex-001955, ex-001968, ex-002216; ex-001968 has the same fragment "CIVIL and DID" as ex-000102). 8 rows.
- **Nearest**: Q3 (curated list in both directions; the library list `acronyms.tsv` has ESA and DID as letters, PIN and
  MIX as words), R9.
- **Recommendation**: reading B for both (the curated list decides).

## 6. `St.` before a capitalized word after a street-like name

- **Reading A (Saint)**: "Elm St. Louis is far." -> "Elm Saint Louis is far." (ex-000022); "Go see Jones St. Smith" ->
  "Jones Saint Smith" (ex-000023). 2 rows.
- **Reading B (Street, sentence end)**: "Turn left on 5th St. Louis is ahead." -> "fifth Street. Louis is ahead."
  (ex-000016); "Wall St. Journal is a paper." -> "Wall Street Journal ..." (ex-000021). 2 rows.
- **Nearest**: Q31 ("Position decides", `St. Mary St.`), IDEAS T-10.6 (the rule lists a place name first, so
  `5th St. Louis` would be Saint, against ex-000016).
- **Recommendation**: Street after an ordinal street name (`5th St.`) and after a business or street name on a short
  list (`Wall St.`), Saint otherwise.

## 7. `US$5`: dollars or "U S dollars"

- **Reading A**: "The label says US$5 near the door." -> "five dollars" (ex-000435, ex-001117). 2 rows.
- **Reading B**: "Pay US$5 at the door." -> "Pay five U S dollars at the door." (ex-008809). 1 row.
- **Nearest**: Q25 (a code is read as the currency name), R46.
- **Recommendation**: reading A ("US$" is the dollar code; `5 USD` is "five dollars").

## 8. Round 4-digit identifiers (`SCP-2000`, `Room 1100`, `Suite 2000`)

- **Reading A (as a number: "two thousand", "eleven hundred")**: ex-002319, ex-002322, ex-002323, ex-002325, ex-002805,
  ex-002810, ex-002811 (`SCP-2000` -> "S C P two thousand"), ex-001784 (`Model 2000-A`), ex-001522 (`File 2100-21`),
  ex-005737 and ex-008039 (`RX 6800`, `RX 7900`), ex-005759 (`Ram 1500`), ex-005765, ex-005766, ex-005773, ex-007219,
  ex-008376, ex-004257 (`Room 1100`, `Suite 2000`, `Bus 1500`, `Suite 1500`, `Flight 1100`, `Room 3000`), ex-009654
  (`T-1000`). About 20 rows.
- **Reading B (digit by digit)**: ex-000208 ("Hold SCP-2000, ... SCP-1900, ..." -> "S C P two zero zero zero ... one
  nine zero zero"). 1 row. (Q5 read literally gives B: the second pair `00` starts with 0.)
- **Nearest**: Q5, Q26/R32 (bare numbers), IDEAS T-02.1 against T-02.3.
- **Recommendation**: reading A, and state in Q5 that a round hundred or thousand identifier is read as a number.

## 9. Curly apostrophes in contractions

- **Reading A (straightened)**: "It’s here and I don’t mind." -> "It's here and I don't mind." (ex-000069, ex-000070,
  ex-000153 to ex-000156, ex-002111, ex-002114, ex-002225, ex-002228, ex-002412, ex-002414, ex-002747, ex-003076). 14
  rows.
- **Reading B (kept as written)**: real-text rows such as ex-004439 ("St. John’s Wood" -> "Saint John’s Wood"),
  ex-004474 ("St. George’s"), ex-004598 ("McQuire’s"). 76 rows keep U+2018/U+2019 (69 real, 6 test, 1 generated).
- **Nearest**: IDEAS I-08 ("typographic quotes are unchanged ... curly apostrophes may be straightened, which is not
  speech").
- **Recommendation**: keep as written (reading B).

## 10. Hyphen between lower-case word parts in a code token (kebab case)

- **Reading A (spoken "dash")**: `my-site.dev` (ex-003017, ex-009181), `my-component` (ex-009311), `leap-seconds.list`
  (ex-003897), `PACKAGE-LICENSE.md` (ex-005083), `build-server` (ex-006500), `apt-get` (ex-009362),
  `feature/add-retry-policy` (ex-005325), `kokoro-en-v1.0-int8-b2.zip` (ex-005261). 9 rows.
- **Reading B (silent)**: `global-packages` (ex-005078), `win-x64`, `macos-latest` (ex-005160), `whd-eval` (ex-005233),
  `nemotron-3.5-asr-streaming-0.6b-onnx-int4` (ex-005249), `@bob-dev` (ex-005420), `us-east-1` (ex-005491),
  `#ops-alerts` (ex-005505). 7 rows.
- **Nearest**: Q27 (`my-site.dev` -> "my dash site dot dev") against R14 (letter-letter and letter-digit hyphens are
  silent).
- **Recommendation**: "dash" for a hyphen between two lower-case words (Q27), silent only for letter codes and
  letter-digit parts (R14).

## 11. Case of the parts of a split camel or Pascal case identifier

- **Reading A (lower case, as the R27 example `getUserId` -> "get user I D")**: ex-009243, ex-009279, ex-009302,
  ex-009303, ex-009304, ex-009396 (`NullReferenceException` -> "null reference exception"). 6 generated rows.
- **Reading B (capitals kept)**: `PressOffice` -> "Press Office" (ex-004110), `AddPiperModels` (ex-005158), `ClassName`,
  `MethodUnderTest` (ex-005092), `DefaultMaxSamples` (ex-005264), `ShortPauseMilliseconds` (ex-005268),
  `FileNotFoundException` (ex-005327) ... 15 real and model-authored rows.
- **Nearest**: R27.
- **Recommendation**: reading A (the example in R27 is lower case, and case does not change the speech).

## 12. Capital of a spoken symbol word at the start of a sentence (`©`, `+`, `~`, `@`, `#`)

- **Reading A (capital)**: "© 2026 DEMA Consulting." -> "Copyright twenty twenty six ..." (ex-005405, ex-006787), "§ 12
  of the code" -> "Section twelve" (ex-009556), "√2 ≈ 1.414" -> "The square root of two ..." (ex-005551). 4 rows.
- **Reading B (lower case)**: "© MMXXVI Acme Press" -> "copyright twenty ..." (ex-007880), "+5 points for style." ->
  "plus five ..." (ex-006574), "~50 people came." -> "about fifty ..." (ex-006649), "@alice thanks for the fix!" -> "at
  alice ..." (ex-009238), "#blessed is trending again." -> "hashtag blessed ..." (ex-006526), ex-000145, ex-006605,
  ex-006491, ex-009246. 9 rows.
- **Nearest**: R44 (sentence-initial number is capitalized; applied to all digit-initial rows in this pass), IDEAS I-67.
- **Recommendation**: capital (reading A), extending R44 to every spoken expansion at the start of a sentence.

## 13. `t` after a number: "tons" or "metric tons"

- **Reading A**: "The truck carries 20 t of gravel." -> "twenty tons" (ex-008530, ex-008532). 2 rows.
- **Reading B**: "38 t (84,000 lbs.)" -> "thirty eight metric tons" (ex-003390, ex-003392, ex-003417). 3 rows.
- **Nearest**: Q21.
- **Recommendation**: "metric tons" (reading B); a ton is `ton`.

## 14. `≠`: "not equal to" or "is not equal to"

- **Reading A**: "a ± b ≠ c ≤ d ≥ e" -> "... b not equal to c less than or equal to d ..." (ex-000142). 1 row.
- **Reading B**: "Note that 2 + 2 ≠ 5." -> "two plus two is not equal to five" (ex-006625); `!=` -> "is not equal to"
  (ex-005371, ex-005373, ex-009466). 4 rows (1 with `≠`, 3 with `!=`).
- **Nearest**: Q9 (`!=` -> "is not equal to").
- **Recommendation**: "is not equal to" for both signs; relabel ex-000142.

## 15. Comma groups that are not thousands (`12,34,567`, `1,234,56`)

- **Reading A (digits after the first comma)**: "He pointed at 12,34,567 again." -> "twelve comma three four comma five
  six seven" (ex-000313); `1,234,56` -> "one comma two three four comma five six" (ex-000937). 2 rows.
- **Reading B (each group a cardinal)**: "The code was 12,34,567 on the sheet." -> "twelve comma thirty four comma five
  hundred sixty seven" (ex-000931). 1 row.
- **Nearest**: Q19 (comma decimal read as written, `3,14` -> "three comma one four"), Q13 (impossible values: each group
  as written, `25:99` -> "twenty five colon ninety nine").
- **Recommendation**: reading B (Q13 reads each group as a number; Q19 is for a single decimal comma).

## 16. A zero-width space inside a number (`5\u200B0`)

- **Reading A (dropped, joined)**: "The label says 5\u200B0 near the door." -> "fifty" (ex-000843); ex-000869 ("5\u200B0
  and ..."). 2 rows (the row note of ex-000843 is itself a `question:`).
- **Reading B (whitespace, as between letters: a zero-width space, joiner or non-joiner between letters is "a b" in
  ex-000064, ex-000068, ex-000158, ex-002109, and ex-002108 after this pass)**: no digit row yet, "five zero".
- **Nearest**: Q29 ("Whitespace; never spoken").
- **Recommendation**: reading B, for one rule for letters and digits (then ex-000843 -> "five zero").

## 17. `Rev.` before a revision code

- **Reading A (expanded)**: "Use Rev B of the board for the test." and "Use Rev. B ..." -> "revision B" (ex-009060,
  ex-009061). 2 rows.
- **Reading B (left)**: "Rev. 2 boards ship on Monday." -> "Rev two boards ship on Monday." (ex-009700). 1 row.
- **Nearest**: IDEAS I-46.
- **Recommendation**: "revision" (reading A); relabel ex-009700 to "Revision two boards ship on Monday."

## 18. A fraction with a large numerator and a named denominator (`63/64`)

- **Reading A (named)**: "The wire is 63/64 inch thick." -> "sixty three sixty fourths inch" (ex-002376); "Set the gap
  to 63/64 of an inch." (ex-001709). 2 rows.
- **Reading B (over)**: "She wrote 63/64 on the sign." -> "sixty three over sixty four" (ex-000778). 1 row.
- **Nearest**: Q10 (named up to a power of two of 64; `22/7` is "over"), IDEAS T-05.14 (numerator of 20 or more is
  "over").
- **Recommendation**: "over" when the numerator is 20 or more unless a measure noun follows (`63/64 inch`).

## 19. `US` inside a shouted run

- **Reading A (the pronoun stays)**: "LET US GO NOW." (ex-000078), "THEY WANT US OUT." (ex-007697), "JOIN US FOR DINNER
  TONIGHT." (ex-007699), also ex-000159, ex-002147, ex-002668, ex-002671, ex-002673, ex-002674, ex-002769, ex-003336,
  ex-007412 (first `US`). 12 rows.
- **Reading B ("U S")**: "THEY WANT THE US OUT." (ex-007698), "THE US/IT TEAM IS HERE." (ex-000053, ex-001928), "the US
  BY the book" (ex-002166), ex-000178, ex-002769 (`non-US`), ex-007412 (second `US`). 7 rows (all after `the` or `non-`;
  ex-002769 and ex-007412 hold both readings).
- **Nearest**: R46 ("All-capital `US` is always the initialism"), IDEAS T-08.9 ("outside a shouted run").
- **Recommendation**: keep the labels and word R46 as "outside a shouted run; after `the` also inside one".

## 20. A single leading zero in a digit-by-digit group (`0123`, `0147`)

- **Reading A ("zero")**: "Enter pin 0123" -> "zero one two three" (ex-000941), `Room 0999` -> "zero nine nine nine"
  (ex-002307), ZIP `02134` (ex-007244, ex-008031), `0100` (ex-005941), `0938` (ex-004179, ex-004210, ex-004302),
  ex-000305, ex-001079, ex-002784, ex-005791, ex-005794, ex-005795 ("zero two oh one"). About 16 rows.
- **Reading B ("oh")**: phone groups `555-0147` -> "five five five, oh one four seven" (ex-000702, ex-001499, ex-001541,
  ex-003177 ..., Q23 example `1-800-555-0199`), `0800 123 456` -> "oh eight hundred" (ex-008946). About 25 rows.
- **Nearest**: Q5 ("else digit by digit with zero"), Q8b ("oh for a single zero among other digits"), R25 ("One zero
  rule everywhere"), Q23.
- **Recommendation**: keep both (identifiers "zero", phone groups "oh", as the explicit examples say) and state it in
  Q8b; otherwise R25 suggests "oh" everywhere.

## Not classified

- `&nbsp;` and the other entities in code prose (ex-009427 "Use &nbsp; for a hard space." is labeled with the entity
  spoken; R23 says entities are decoded first).
- `<b>bold</b>` (ex-006636): the closing tag "slash B" has no decision.
- A state code in a list field with no city (ex-004261 "Air Plan Approval; OR; ..." -> "O R"; Q22 expands `OR` only
  after a city).
- Shouted weather lines where a time starts the line (ex-003688 "436 PM EST FRI DEC 11 2026") were not capitalized by
  R44 (inside a shouted run the words stay lower case, I-67).
