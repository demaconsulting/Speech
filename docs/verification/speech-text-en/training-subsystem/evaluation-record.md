### EvaluationRecord Verification

#### Verification Approach

`EvaluationRecord` is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/EvaluationRecordTests.cs`. The tests render a
hand-built evaluation (one natural holdout set with its strata, a ten-refit margin and the gate floor of 9,400 basis
points) whose figures are written into the test as
exact text, so the expected file content is stated independently of the unit and any change of a column, a figure or a
format fails a test. The comparison tests write the files into a temporary folder and then edit, delete or leave them.
Nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test has its own temporary folder, deleted on disposal

#### Acceptance Criteria

- **Files**: the summary file has its header line and one row with the exact integer counts and basis-point ratios of
  the sample (for example 1,100 of 1,167 as 9,426); the gate file holds the image and previous image hashes, the
  bootstrap settings and, for the gate set, its rows, clusters, correct rows, accuracy, interval bounds, floor,
  flips and `pass`, and ends with the verdict `pass`, `fail` when the set is below its floor and `not evaluated`
  when there are no sets; the source, reading and confidence files list every group with its counts, its basis-point
  accuracy and the baseline count; basis
  points format as `93.12%`, `+2.46%` and `-0.05%` for the given sign option.
- **Margin**: for the sample (ten refit counts 1,090, 1,095, 1,100, 1,105, 1,110 and five times 1,100 of 1,167 rows,
  floor 9,400, the shipped model 1,100 correct) the file is its header line and the single row
  `holdout-natural 1167 9400 1100 9426 10 7 9426 45 9335 1090 1110` followed by the ten counts separated by commas (the
  mean is 9,426, the deviation 5.27 rows or 45 basis points, the mean minus two deviations 1,089.46 rows or 9,335 basis
  points rounded down); a report without the margin has the header line only; the margin file is a missing, edited or
  correct file like the others in the comparison.
- **Overlay files**: a report with a generalization overlay keeps the summary, source, reading and confidence files of
  the report without it as a byte-identical prefix, followed by the overlay's lines, and leaves the gate file of a gate
  on the natural holdout and the margin file unchanged; the overlay rows file has its header and one exact line per row
  (with `-` where a mark does not apply) and the curated ablation file its header and one exact line per slice; without
  overlays both files have their header only.
- **Gate rows and flips**: a first write lists the three gate rows ordered by id with the previous reading equal to the
  current one and an empty flips file, and compares as current; after a record of an older model, a record of the
  current model and then one with a fourth row, the previous column and previous image stay those of the older model,
  the new row has `-` and the flips file lists the one row that became wrong as `broken`; a write of a new model image
  takes the committed current column as the previous one and the committed image as the previous image, lists one
  `fixed` and one `broken` row, counts them in the gate file and compares as current.
- **Deterministic**: the files of the same evaluation are equal on every rendering, in ordinal file-name order, with
  line feeds only and a final line feed; a written folder compares as current, and an appended and a deleted file are
  named.
- **File set**: the declared record files equal the rendered ones and do not include `seeds.tsv`; a written folder with
  its `README.md` and an `external` subfolder has nothing unexpected, and a folder that does not exist holds nothing; a
  `seeds.tsv` left behind leaves `Compare` empty (the defect) but is reported by `Unexpected`, `Write` deletes it,
  returns its name, leaves the README and the subfolder alone and has nothing to delete the second time; any other file
  or folder is reported in ordinal name order, never deleted, and another case of a record file name is that file
  exactly when the file system says so.

#### Test Scenarios

##### Files

**Tests**: `EvaluationRecord_Render_Summary_HasExactFigures`, `EvaluationRecord_Render_Gate_HasPerSetFiguresAndVerdict`,
`EvaluationRecord_Render_Gate_FailAndNotEvaluated`, `EvaluationRecord_Render_Groups_ListEveryGroup`,
`EvaluationRecord_FormatPercent_FormatsBasisPoints` (a theory over three cases)

The summary, the source and reading files are compared with the expected text, and a confidence line
with its expected text. The sample, gated on its natural holdout at 9,400 basis points, gives the verdict `pass`; the
sample with 1,000 correct gives `fail`; an evaluation without sets gives `not evaluated`.

##### Margin

**Tests**: `EvaluationRecord_Render_Margin_HasFloorShippedAndStatistics`,
`EvaluationRecord_Render_MarginNotRun_HasHeaderOnly`

The margin file of the sample is compared with the exact text, whose statistics are worked out in the comment of the
test from the counts; with the margin removed from the report the file has the header line only.

##### Gate rows and flips

**Tests**: `EvaluationRecord_Write_FirstWrite_PreviousEqualsCurrentAndNoFlips`,
`EvaluationRecord_Write_SameModel_KeepsThePreviousColumn`, `EvaluationRecord_Write_NewModel_RotatesAndReportsFlips`,
`EvaluationRecord_ReadCommitted_MissingOrWrittenFiles_AreNoStateOrTheRecordedState`,
`EvaluationRecord_ReadCommitted_NotCanonicalFile_ThrowsInvalidDataException` (a theory over twenty-one defects of the
two gate files: a carriage return, a byte order mark, a missing final line feed, an empty line, a blank around a cell, a
repeated or unordered row or key, another header, a wrong cell count, an empty cell, the images reordered and invalid
UTF-8; each makes the read and the write throw and name the file)

Each test writes records into a temporary folder in sequence and compares the gate rows, flips and gate files with the
expected text, so the rotation is checked against the folder's committed state as the command uses it.

##### Overlay files

**Test**: `EvaluationRecord_Render_Overlays_AppendedWithRowsAndCuratedAblation`

A hand-built generalization overlay of two rows in one family (the cue priors change one row) is added to the sample
report, and the files are compared with the sample's files and with the expected text.

##### Deterministic files and staleness

**Tests**: `EvaluationRecord_Render_IsDeterministicWithLineFeedsOnly`,
`EvaluationRecord_WriteThenCompare_DetectsEditedAndMissingFiles`

Two renderings have the same names in ordinal order and the same content, with no carriage return and a final line feed.
A written folder compares as current; after a file is appended to and another deleted, the two are named.

##### File set of the folder

**Tests**: `EvaluationRecord_RecordFiles_AreExactlyTheRenderedFiles`,
`EvaluationRecord_Unexpected_RecordReadmeAndExternalFolder_AreAllowed`,
`EvaluationRecord_WriteAfterSeedsFile_DeletesTheObsoleteFileOnly`,
`EvaluationRecord_Unexpected_OtherFilesAndFolders_AreReportedAndNeverDeleted`; the command is verified with
`EvaluateCommand_Run_UnexpectedFilesInTheRecordFolder_CheckNamesThemAndWriteDeletesTheObsoleteOnes` (a clean folder with
a README and an `external` folder checks current; with a `seeds.tsv` and a `notes.txt` added, `--check` exits 1 naming
both and `FAILED (2 files)`, `--write` removes the seeds file and says so, and the next check names the notes file only)
