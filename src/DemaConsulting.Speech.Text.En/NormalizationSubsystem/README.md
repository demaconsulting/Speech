# NormalizationSubsystem

The English text normalizer: tokenizer output, facts, the `DecisionTable`, readings, and the data tables in
`../Resources/normalization/`.

Fixing a listening flag here? Do not read these files to find the rule. Run
`pwsh ./scripts/corpus.ps1 -Explain "the sentence"`: it names the rule id, the code line, the `IDEAS.md` section and the
data rows. The symptom-to-file map, the test selection and the documentation rule are in "Fast path for listening
flags" at the top of `docs/technical_overview/listening-loop.md`.

- A rule is recorded only in `data/normalization-examples/CONVENTIONS.md` and the corpus
  (`data/normalization-examples/examples.tsv`), never in a per-rule requirement, design or verification page.
- The rule ids (`T-nn.m`) of `DecisionTable.cs` and `IDEAS.md` must be equal (`SpecConsistencyTests`).
