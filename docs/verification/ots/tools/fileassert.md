## FileAssert Verification

This document provides the verification evidence for the FileAssert OTS software item. Requirements
for this OTS item are defined in the FileAssert OTS Software Requirements document.

### Required Functionality

DemaConsulting.FileAssert validates PDF documents produced during the build, asserting
that each document exists and contains expected content. It provides OTS evidence for PrintMark
and independently confirms file assertion is functioning. Self-validation proves
the tool itself is operational before ReqStream consumes the results.

### Verification Approach

FileAssert is verified by two complementary layers of evidence. First, the CI pipeline runs
`fileassert --validate --results artifacts/fileassert-self-validation.trx` after all documents
have been generated, exercising FileAssert's built-in self-validation suite and recording
functional test results for ReqStream.

Second, FileAssert is used throughout the pipeline to validate every generated document before ReqStream runs — Build
Notes, Code Quality, Review Plan, Review Report, Design, Verification, User Guide, Technical Overview, Requirements, and
Trace Matrix. If FileAssert were non-functional, these validation steps would fail or produce incorrect results, causing
`reqstream --enforce` to report missing test coverage and fail the build. A passing CI build therefore constitutes
transitive evidence that FileAssert correctly asserted document content at each stage of the pipeline.

### Test Scenarios

#### FileAssert_Results

**Scenario**: FileAssert self-validation exercises the `--results` option, generating TRX test
results containing both passing and failing outcomes.

**Expected**: Writes a TRX results file with correctly classified pass and fail entries.

#### FileAssert_File

**Scenario**: FileAssert self-validation exercises a test configuration using a glob pattern to
assert file existence.

**Expected**: Passes when the specified file is present.

#### FileAssert_Text

**Scenario**: FileAssert self-validation exercises a test configuration using a `contains`
assertion to verify plain-text file content.

**Expected**: Passes when the specified content is present.

#### FileAssert_Html

**Scenario**: FileAssert self-validation exercises a test configuration using a `contains`
assertion to verify generated HTML file content.

**Expected**: Passes when the specified content is present in the HTML document.

#### FileAssert_Pdf

**Scenario**: FileAssert self-validation exercises a test configuration using a `contains`
assertion to verify generated PDF file content.

**Expected**: Passes when the specified content is present in the PDF document.
