# Model Bundler

A maintainer tool (never packed or shipped) that publishes the ONNX models on the project's `models` GitHub release. It
packs each model's upstream files into a deterministic, SHA-256-pinned bundle zip. The files are unmodified copies, with
one documented exception: a bundle can declare a **derived file**, which the tool re-derives from the pinned upstream
file with a pinned transformation (see [Derived files](#derived-files)). Each zip also holds `LICENSE`, `NOTICE`,
`model.json` and `README.txt`. The tool can prove that a build reproduces byte for byte. It uploads a build without ever
replacing an existing asset.

The vendor files, their original URLs and their SHA-256 pins come from the model packages' internal `BundleContents`
members (Kokoro, NemotronStt, ChatterboxTurbo and Piper). The tool never declares a hash of its own. `bundles.json`
declares everything else about each bundle:

- the name parts and the catalog model ids that install the bundle (each id must be one safe directory name: lowercase
  letters and digits separated by single `.`, `_` or `-`). The ids are written into the bundle's `model.json` and
  `README.txt`, so a published bundle's ids are frozen with its bytes: the two Chatterbox Turbo bundles still list the
  precision-variant ids that were later removed from the catalog, and changing them would need a new bundle revision
- the upstream repository and the pinned snapshot
- the fixed bundle `date`, used in `README.txt` and for every zip timestamp (never the wall clock)
- the licenses and their texts in `licenses/` (a text path must be relative, without `..` segments, and resolve inside
  the tool's directory, so no other local file can be embedded in a bundle)
- the attribution and the `NOTICE` text
- optionally the `derivations` (see below)

`bundles.json` declares the current bundle of each model. The earlier Kokoro bundle `kokoro-en-v1.0-int8-b1` (all files
unmodified) is no longer declared: its zip stays on the release, and the tool at commit `7e12700d` builds it again byte
for byte.

## Commands

Run from the repository root:

```pwsh
# Build bundles from the installed models (no network needed when they are installed)
dotnet run --project tools/ModelBundler -c Release -- build `
  --bundle kokoro-en-v1.0-int8-b2 --bundle nemotron-3.5-asr-streaming-0.6b-20261011-int4-b1 `
  --bundle chatterbox-turbo-lm-20261014-fp16-b1 --bundle chatterbox-turbo-aux-20261014-int4-b1 `
  --source-store "$env:LOCALAPPDATA\DemaConsulting.Speech\Models" --output artifacts/model-bundles

# Prove the build reproduces: rebuild every listed bundle and compare byte for byte
dotnet run --project tools/ModelBundler -c Release -- verify --input artifacts/model-bundles `
  --source-store "$env:LOCALAPPDATA\DemaConsulting.Speech\Models"

# Show what an upload would do, then upload (the release must exist; see below)
dotnet run --project tools/ModelBundler -c Release -- upload --input artifacts/model-bundles --dry-run
dotnet run --project tools/ModelBundler -c Release -- upload --input artifacts/model-bundles
```

`build (--all | --bundle <name>...) --output <dir> [--source-store <root>] [--cache <dir>] [--skip-unavailable]`:

- Finds each vendor file in this order:
  1. with `--source-store`, the installed copy in the model's active bundle - `{root}/{modelId}/bundles/{bundle}/{path}`
     as named by the store's `active-bundle.json` pointer, or `{root}/{modelId}/current/{path}` for an older install
     that has no pointer yet - trying each model id of the bundle
     (a path that would resolve outside `{root}` fails the build before any file is read; a model whose
     `active-bundle.json` stays locked by another program is skipped as if it were not installed)
  2. the SHA-keyed cache `{cache}/{sha256}` (default `artifacts/model-bundler/cache`)
  3. a download of the file's original URL into the cache
- To build from vendor files downloaded by hand (for example where the original host is blocked), seed the cache:
  copy each file to `{cache}/{sha256}`, named by its lowercase SHA-256. The Piper bundle was built this way from the
  three original `rhasspy/piper-voices` files:

  ```pwsh
  Get-ChildItem <folder> -File | ForEach-Object {
    $sha = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    Copy-Item $_.FullName (Join-Path artifacts/model-bundler/cache $sha)
  }
  ```

  Build the Piper bundle without `--source-store` unless the store holds a bundle install of it: a Piper voice installed
  by an earlier version, from an earlier packaging, has a different graph, which fails its pin (by design).

- Hashes every copy and uses it only when it equals the compiled pin. A copy that differs from its pin always fails the
  build; it never falls through to the next source.
- `--skip-unavailable` skips, and reports, a bundle whose files cannot be found or downloaded.
- Writes `{name}.zip`, `SHA256SUMS` and `release-notes.md` (the release body) to the output directory.
- Prints `sha256  size  name` and `MATCH` (the packages already pin this zip) or `UPDATE CATALOG` (they do not, yet).
- Refuses a zip of 2 GiB or more (the GitHub release asset limit).

`verify --input <dir> [--source-store <root>] [--cache <dir>]` rebuilds each bundle listed in `SHA256SUMS` into a
scratch folder. It compares each zip byte for byte, and `release-notes.md` as well. Exit code 1 means a difference.

`upload --input <dir> [--repo <owner/name>] [--dry-run]` (default repository `demaconsulting/Speech`):

1. Checks that every local zip still has its `SHA256SUMS` digest.
2. Lists the release (`gh release view models --json assets`).
3. Skips a zip that is already published with the same digest.
4. Refuses the whole upload, before uploading anything, when a name is published with a different digest.
5. Uploads the rest with `gh release upload`, never with `--clobber`.

The tool never deletes or replaces an asset.

Exit codes: 0 success, 1 failure (a pin mismatch, an unavailable file without `--skip-unavailable`, a difference, a
refused upload), 2 an invalid command line.

## Derived Files

A bundle's `derivations` entry (`path`, `transform`, `description`) marks one vendor file as derived from an upstream
file by a transformation the tool knows (`VendorFileTransforms`). The model package declares both pins: the derived file
in `BundleContents` (its pin is the SHA-256 of the shipped bytes) and the original upstream file (original URL and
SHA-256) beside it, which the tool reads through `BundleCatalog.GetUpstreamFiles`. The tool resolves the upstream file
like any vendor file (order above, always verified against the upstream pin), runs the transformation into
`{cache}/derived/` and requires the result to equal the derived pin; a mismatch fails the build and names the actual
SHA-256. An installed copy that already equals the derived pin (an installed b2 model) is skipped, so a build, and
therefore `verify`, always re-derives the file from the upstream bytes. `README.txt`, `NOTICE` and `model.json` (the
`derivedFrom` property: upstream URL, SHA-256 and size, transformation, description) mark the file as modified and state
the change. The runtime installer ignores the `derivedFrom` property and checks the derived file against its pin like
any other. A bundle without derivations produces exactly the bytes it did before the feature existed.

The only transformation is `kokoro-duration-cap`, which turns the pinned onnx-community Kokoro int8 graph (SHA-256
`fbae9257e1e05ffc727e951ef9b9c98418e6d79f1c9b6b13bd59f5c9028a1478`, 92,361,116 bytes) into the graph of bundle b2: a
wire-level rewrite of the serialized ONNX `ModelProto` (no ONNX library; every field it does not change is copied byte
for byte, so the weights are the upstream bytes) that adds the `int64` input `max_duration` (`[1, sequence_length]`), a
`Min` node `max_duration_min` that clamps `/encoder/Cast_output_0` by it before the node `/encoder/Gather`, an
`Identity` node that exposes `/encoder/Gather_output_0` as the `int64` output `duration` (`[sequence_length]`), and one
`metadata_props` entry (`dema.speech.modification`) that states the modification. It fails with a specific message
unless the input has the expected shape. Without the metadata entry its result (92,361,329 bytes, SHA-256
`24702df8fa4b67235cd16abe38380e2ba213779dd2576b883d6e42b167d54784`) equals byte for byte the graph an independent Python
`onnx` 1.22.0 implementation wrote for the same edit; a test reproduces that hash when the upstream file is available
(the installed b1 model, or the file named by the environment variable `SPEECH_KOKORO_UPSTREAM_MODEL`). The shipped
graph (with the entry) is 92,361,631 bytes with SHA-256
`b78235830c1c4b0b3e61ff4f6610f81012bbd39e9235d5eb567a40c7ab4c6bdd`.

To build b2 without network access, use an installed b1 Kokoro model as the source store (the upstream graph and the 29
voices are then found in the store), or seed the cache as described above with the upstream graph and the voices. With
an installed b2 model the graph is not usable as the source (it is the derived file); the tool skips it and then needs
the upstream graph from the cache or a download.

## The Bundle

The zip is written by the tool's own stored-zip writer, so the bytes do not depend on the platform or the .NET version:

- no compression, with a CRC-32 per entry
- one fixed timestamp (the bundle date at 00:00:00)
- fixed version fields, zero attributes
- no extra fields, comments, data descriptors or Zip64

The entries are always in this order:

1. `README.txt`
2. `LICENSE`
3. `NOTICE`
4. `model.json`
5. the vendor files, in ordinal path order

Text entries are UTF-8 without a byte order mark and use LF line endings. The runtime (`SpeechModelBundle.InstallAsync`)
checks every vendor file against both `model.json` and the compiled pin.

## Publishing Order

1. Build and verify (above). Paste the printed zip SHA-256s into the packages' bundle pins on the pull request branch.
2. Create the release once, as a pre-release that is never "latest":

   ```pwsh
   gh release create models --repo demaconsulting/Speech --target main --prerelease --latest=false `
     --title "Models" --notes-file artifacts/model-bundles/release-notes.md
   ```

3. Upload with `upload`. Check the published digests with `gh release view models --json assets`.
4. Only then merge the package change. Publish the assets **before** the catalog change merges, so `main` never points
   at a missing asset.

Rules:

- Never use `--clobber`, and never delete an asset that a released package version references.
- Any change to a bundle's bytes (vendor files, license texts, notices or this tool's output) needs a new bundle name.
  Use the next revision `bN`, or a new upstream release token.
- To add bundles later, upload them, then update the release notes with `gh release edit models --notes-file ...`.

## Uploading the Kokoro Bundle b2

The Kokoro package pins `kokoro-en-v1.0-int8-b2.zip`: 107,544,941 bytes, SHA-256
`ee3c2fbf27414fd22879cea596751197b2ad021930d7972dce9aad824e2cf361`. It must be on the `models` release before the pull
request that pins it runs CI or merges, because CI and every user download it by that name. The earlier asset
`kokoro-en-v1.0-int8-b1.zip` stays (released package versions reference it). From the repository root, with a Kokoro b1
installation in the model store (it holds the upstream graph and the 29 voices):

```pwsh
# 1. Build and prove it reproduces (expect MATCH and VERIFIED)
dotnet run --project tools/ModelBundler -c Release -- build --bundle kokoro-en-v1.0-int8-b2 `
  --source-store "$env:LOCALAPPDATA\DemaConsulting.Speech\Models" --output artifacts/model-bundles
dotnet run --project tools/ModelBundler -c Release -- verify --input artifacts/model-bundles `
  --source-store "$env:LOCALAPPDATA\DemaConsulting.Speech\Models"

# 2. Show what the upload does, then upload (never with --clobber)
dotnet run --project tools/ModelBundler -c Release -- upload --input artifacts/model-bundles --dry-run
dotnet run --project tools/ModelBundler -c Release -- upload --input artifacts/model-bundles

# 3. Check the published digest (sha256:ee3c2fbf...cf361) and size
gh release view models --repo demaconsulting/Speech --json assets
```

Then add the b2 section of `artifacts/model-bundles/release-notes.md` to the release body (keep the sections of the
other bundles, including b1) with `gh release edit models --repo demaconsulting/Speech --notes-file <file>`, and push
the branch only afterward.
