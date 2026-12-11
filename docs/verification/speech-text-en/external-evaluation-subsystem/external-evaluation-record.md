### ExternalEvaluationRecord Verification

#### Verification Approach

`ExternalEvaluationRecord` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/ExternalEvaluationSubsystem/ExternalEvaluationRecordTests.cs`. The
tests render a hand-built evaluation (three sets with their conversion counts, strata and per-reading tallies, and pins
of two fake sources) whose figures are written into the test, so the expected content is stated
independently of the unit. The fake sources carry words and labels that occur nowhere else, so the dataset-text test can
search the rendered files for them. Nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK, invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test has its own temporary folder, deleted on disposal

#### Acceptance Criteria

**Record.** Two renderings of the same evaluation have the six file names in ordinal order, the same content, line
feeds only, a final line feed and no byte order mark; the sources file holds the image hash, the settings and the pins
of each source (and no line about seeds), the conversion and summary files hold the counts and figures of each set, one
row per set; a written folder compares as current, and an edited file and a deleted file are named in file name order.

**Single result.** The file names are exactly by-source, confidence, conversion, per-reading, sources and summary; there
is neither a seeds file nor a margin file. The declared file set equals the rendered one. A folder with the six files
and a `README.md` has nothing unexpected; a `seeds.tsv` that the six files do not make stale is reported, `Write`
deletes it and returns its name, and any other file or any folder (a cache pointer, a subfolder) is reported and never
deleted.

**No dataset text.** No file contains any sentence, target word or label of the fake sources.

#### Test Scenarios

##### Record

**Tests**: `ExternalEvaluationRecord_Render_IsDeterministicWithFixedFilesAndLineFeeds`,
`ExternalEvaluationRecord_Render_SourcesAndConversion_ListPinsAndCounts`,
`ExternalEvaluationRecord_WriteThenCompare_DetectsEditedAndMissingFiles`

The bytes of two renderings are equal and have the properties above; the sources, conversion and summary files
are compared with the expected rows of the hand-built evaluation; after one file is edited and another deleted, both
are named in file name order, and a missing folder names all six files.

##### Single result

**Tests**: `ExternalEvaluationRecord_Render_HasNoSeedStudy`,
`ExternalEvaluationRecord_Render_SourcesAndConversion_ListPinsAndCounts`,
`ExternalEvaluationRecord_RecordFiles_AreExactlyTheRenderedFiles`,
`ExternalEvaluationRecord_UnexpectedAndWrite_SeedsFileIsDeletedOthersAreReported`; the command is verified with
`EvaluateExternalCommand_Run_UnexpectedFilesInTheRecordFolder_CheckNamesThemAndWriteDeletesTheObsoleteOnes` (exit 1 and
`STALE:` naming the seeds file and the other file, `--write` removes the seeds file and says so)

The set of file names is compared with the six expected names, and the absence of the two files is checked by name; the
conversion and summary files have one row for each of the three sets. A written folder with a README is clean; after a
`seeds.tsv`, a cache pointer file and a subfolder are added, the three are reported in name order and `Write` deletes
the first only.

##### No dataset text

**Test**: `ExternalEvaluationRecord_Render_HoldsNoDatasetText`

None of the words, labels or sentences of the fake sources is found in any rendered file.
