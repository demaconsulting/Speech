## SbomMark Verification

This document provides the verification evidence for the `SbomMark` OTS software item.

### Required Functionality

SbomMark embeds a CycloneDX 1.6 and an SPDX 2.3 SBOM in each package during `dotnet pack`, and
its `sbommark` command verifies that the SBOMs describe the files of the package and checks them
against a conformance profile.

### Verification Approach

SbomMark is verified by three complementary layers of evidence. First, the CI build job runs
`dotnet sbommark --validate --results artifacts/sbommark-self-validation-{os}.trx`, exercising
SbomMark's built-in self-validation suite and recording the results for ReqStream.

Second, after `dotnet pack` the CI build job collects the packages into `artifacts/packages`, loops over
`artifacts/packages/*.nupkg` and, for each package it just built, runs `dotnet sbommark verify <package>` and
`dotnet sbommark check <package> --profile ntia-2021`. Either command exits with an error on any finding, so a
package whose SBOMs do not match its files, or that lacks an NTIA 2021 minimum element, fails the build. The
command-line tool package is pruned of the native runtimes that it does not support by its own project, before the
package is packed, so that `verify` sees the same files that the SBOMs describe; a prune after the pack would
make `verify` fail. The project also clears its publish folder first, so a file that an earlier build left there
cannot enter the package. An informational step also runs
`dotnet sbommark check <package> --profile bsi-tr-03183-2` for each package; it reports the BSI TR-03183-2 status
and never fails the job. The expected findings are `SBM7207` for `Microsoft.ML.OnnxRuntime` and the Chatterbox Turbo
tokenizer (unconcluded by owner decision), `SBM7213` for the libraries that the tool bundles, and `SBM7206` for
third-party packages.

Third, the CI build job runs `dotnet fileassert --results artifacts/fileassert-sbommark-{os}.trx sbommark`,
which asserts that each of the nine packages contains exactly one CycloneDX 1.6 and one SPDX 2.3 SBOM at their
standard paths.

### Test Scenarios

#### SbomMarkTool_GenerateBothFormats

**Scenario**: SbomMark self-validation generates the SBOMs of a package.

**Expected**: Writes both a CycloneDX and an SPDX document.

**Requirement coverage**: `Speech-OTS-SbomMark`.

#### SbomMarkTool_VerifyPackage

**Scenario**: SbomMark self-validation verifies a package against its embedded SBOMs.

**Expected**: Reports that the package matches its SBOMs.

**Requirement coverage**: `Speech-OTS-SbomMark`.

#### SbomMark_PackageSboms

**Scenario**: After `dotnet pack`, FileAssert checks the entries of each of the nine packages.

**Expected**: Every package contains one `_manifest/cyclonedx_1.6/manifest.cdx.json` entry that names
CycloneDX and one `_manifest/spdx_2.3/manifest.spdx.json` entry that names SPDX-2.3.

**Requirement coverage**: `Speech-OTS-SbomMark`.
