## SbomMark

### Purpose

SbomMark (`DemaConsulting.SbomMark.MSBuild` and `DemaConsulting.SbomMark.Tool`) is chosen to give each
packed project of the repository its software bill of materials (SBOM): a CycloneDX 1.6 and an SPDX 2.3
document that describe the package, the components it contains, and the files it ships. The SBOMs of the
libraries list their runtime dependencies, including the native runtime packages, and the third-party data
that their assemblies embed; the SBOM of the command-line tool also lists the libraries that it bundles.
Consumers of the packages can use them to inventory the dependencies and match them against vulnerability
data. Shipped third-party packages carry reviewed concluded licenses (`SbomMarkConclude`) in the SBOMs.

### Features Used

- Generation of the SBOMs during `dotnet pack`, embedded in each package at
  `_manifest/cyclonedx_1.6/manifest.cdx.json` and `_manifest/spdx_2.3/manifest.spdx.json`
- Decoration files for content that the restore graph cannot show: the third-party data that the assemblies
  embed as resources (data components with their licenses and `derived-from` sources)
- Bundled project components and `SbomMarkPublishedProjects` for the libraries that the tool package bundles
- Package verification (`sbommark verify`), which compares every file of a package with the files
  that the SBOM lists
- Conformance checking (`sbommark check --profile ntia-2021`), which evaluates the SBOM against the
  NTIA 2021 minimum elements
- The dependency report (`sbommark report`), which renders the SBOM of each package as a section of the build
  notes
- Built-in self-validation suite (`--validate`)

### Integration Pattern

The MSBuild extension is a build-time package reference of each of the nine packed projects
(`PrivateAssets="all"`), so it never becomes a dependency of a package. The projects set no SBOM identity or
supplier properties: the identity of each SBOM comes from the nuspec of the package, and its supplier defaults to
the package authors. `src/Directory.Build.props` sets `SbomMarkConformance` to `ntia-2021`, so that `dotnet pack`
evaluates the same conformance profile as the CI gate, and keeps a stale license review (`SBM3046`, `SBM3049`) a
visible warning instead of a failed build.

The projects that embed third-party data name a decoration file (`SbomMarkDecorationFile`): the tokenizer
vocabularies of the Kokoro and Chatterbox Turbo packages, the pronunciation data that the phonemes package derives
from the CMU Pronouncing Dictionary, and the heteronym model of the text-analysis package. Each is a component of
the kind `data` that the package contains, with its license and, where it was adapted from another work, a
`derived-from` relationship. The model weights and voices that the packages download on demand are not part of any
package and are not components. The command-line tool applies the decoration files of those libraries, because it
bundles their assemblies, and lists the libraries in `SbomMarkPublishedProjects`, so that they keep their package
identity in its SBOM. The tool also prunes the native runtimes that it does not support from its publish folder
before the package is packed, so that nothing changes the package after SbomMark has embedded the SBOMs.

The `sbommark` command is also consumed as a dotnet tool restored from the tool manifest. The CI
build job runs `dotnet sbommark --validate --results artifacts/sbommark-self-validation-{os}.trx`
before the build. After `dotnet pack` it collects the packages into `artifacts/packages`, loops over
`artifacts/packages/*.nupkg` and, for each one, runs `dotnet sbommark verify <package>` and
`dotnet sbommark check <package> --profile ntia-2021`, which fail the build on any finding. A further
informational step runs `dotnet sbommark check <package> --profile bsi-tr-03183-2` for each package and never
fails the job. The build job also runs `dotnet fileassert --results artifacts/fileassert-sbommark-{os}.trx sbommark`,
which asserts that every package contains both SBOMs and stores the results as OTS evidence. The documents job
runs `dotnet sbommark report` on each of the nine packages of the Windows build and includes the reports in the
build notes. Each invocation is a single process call with no persistent state.
