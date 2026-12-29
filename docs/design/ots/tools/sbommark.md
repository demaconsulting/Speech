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
identity in its SBOM. Since SbomMark 0.1.5 each of these same-build libraries carries its own license in the SBOMs
that contain it (the license file of a library that embeds data, MIT for the others), not the license of the package
that is built, and since 0.1.6 also its own concluded license.

The reviewed license conclusions follow the owner decisions of 2026-12-17 (policy: the license of a package that bundles
other work is the AND of the declared license and the licenses of that work), in three forms. Conclusions that SbomMark
can state are `SbomMarkConclude` items in the project of each package, with a `Declared` guard that ends the conclusion
when the declared license of the package changes: `System.Numerics.Tensors` is `MIT AND BSD-3-Clause`,
`Microsoft.ML.OnnxRuntime.Managed` is `MIT` and `PortAudioSharp2` is `Apache-2.0`. Since 0.1.1 PartOfSpeech carries its
own SbomMark SBOM, which SbomMark merges (its embedded lexicon and weights, and the corpora and word lists that they
derive from, become components of the SBOMs of the packages that depend on it, so the decoration of the text package no
longer declares MASC itself, which would collide, `SBM4006`). The upstream SBOM states the concluded licenses of the
package and of every data component, but SbomMark keeps only the declared licenses of an upstream SBOM
(demaconsulting/SbomMark#88), so PartOfSpeech has no `SbomMarkConclude` item here on purpose (an owner decision: do not
work around an upstream tool problem locally, and a conclusion would be a second source that has to follow each
release): the NTIA 2021 gate that pack and CI apply passes without it, and the informational BSI check reports the
package as declared only (`SBM7207`) and the upstream components as upstream findings (`SBM7308`), which do not fail it.
Both go away when that issue is fixed. A conclusion that needs a `LicenseRef-` is a decoration override, because
SbomMark refuses a `LicenseRef-` in an item: the five `org.k2fsa.portaudio.runtime.*` packages are
`Apache-2.0 AND LicenseRef-PortAudio` in the file `src/sbom-decoration-portaudio.yaml` that the projects share (matched
by name, so that a patch release does not break the pack, with a component that carries the PortAudio license text).
Each library that carries a license file (Kokoro, Piper, Phonemes.En and Text.En) concludes its own license in the
decoration of its own project, as the expression on the first line of its `PACKAGE-LICENSE.md`; SbomMark carries that
conclusion into the SBOM of every package that references or bundles the library, so the SBOMs of those packages need no
override of their own. `Microsoft.ML.OnnxRuntime` (the native package) and the Chatterbox Turbo tokenizer stay
unconcluded by owner decision, so SbomMark reports them as declared (`SBM7207` of the BSI TR-03183-2 report).

The command-line tool prunes the native runtimes that it does not support (about 300 MB for every runtime identifier
that onnxruntime and portaudio bundle) in its project, as a target that runs after `Publish` and so before the package
is packed and before SbomMark embeds the SBOMs. This replaced a CI step that edited the package after the pack: a
package that a later step changes no longer matches its SBOMs, so `sbommark verify` fails on it. The same project
clears its publish folder before each publish (`CleanToolPublishDir`), because that folder lives under `bin/` and
survives between builds, and a file that an earlier publish left in it (a library at a version that the restore no
longer resolves) would be packed with the tool and hidden from the SBOM.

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
