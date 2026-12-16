# review.ps1
#
# PURPOSE:
#   The machine review of a story (docs/technical_overview/listening-loop.md, "Machine review"). It is a developer
#   convenience, not part of the build, and it changes no code. It builds tools/DemaConsulting.Speech.TextReview
#   (incremental, quiet, net10.0 Release) and runs it on the text files: the tool splits them into the sentences the
#   Proofreader plays, runs each through the English front end the voices use and prints ONLY the risky rows as TSV:
#   normalized spans (with the rule id), guessed pronunciations (not in the lexicon, corrections or additions) and
#   heteronym readings of low confidence. A count by kind goes to stderr. A 10,000-word story takes seconds.
#
# USAGE:
#   pwsh ./scripts/review.ps1 -File story.md                       TSV on stdout
#   pwsh ./scripts/review.ps1 -File a.txt,b.md -Out artifacts/review.tsv
#   pwsh ./scripts/review.ps1 -File story.md -Threshold 0.9        Heteronyms below 0.9 (default 0.8)
#   pwsh ./scripts/review.ps1 -File story.md -AllHeteronyms        Every heteronym reading
#   pwsh ./scripts/review.ps1 -File story.md -All                  Debugging: every span, reading and word
#   pwsh ./scripts/review.ps1 -Help                                Print this text
#
#   -NoBuild   Skip the build (the binaries are current).
#   Columns: file, sentence_index, kind, span, source_text, reading, rule, phonemes, phoneme_source, heteronym,
#   confidence, sentence (see tools/DemaConsulting.Speech.TextReview/README.md).
#
#   Exit code: 0 on success; 1 on a usage or build error; 2 when the tool rejects its input (a missing file).

param(
    # The text files to review (a *.md file is reduced to plain prose first, like the Proofreader does).
    [string[]]$File,

    # The TSV file to write instead of standard output.
    [string]$Out,

    # Heteronym readings with a lower confidence are reported.
    [double]$Threshold = 0.8,

    # Report every heteronym reading, whatever its confidence.
    [switch]$AllHeteronyms,

    # Debugging: report every normalization, heteronym reading and word.
    [switch]$All,

    # Skip the incremental build.
    [switch]$NoBuild,

    # Print the usage text and exit 0.
    [switch]$Help
)

$ErrorActionPreference = 'Stop'

function Write-Usage {
    $lines = Get-Content $PSCommandPath
    for ($i = 1; $lines[$i].StartsWith('#'); $i++) { $lines[$i] -replace '^# ?', '' }
}

if ($Help) {
    Write-Usage
    exit 0
}

if (-not $File) {
    Write-Host 'error: -File is required.'
    Write-Usage
    exit 1
}

# Resolve the paths against the caller's directory before moving to the repository root
$files = @($File | ForEach-Object { $_ -split ',' } | Where-Object { $_ } | ForEach-Object { [IO.Path]::GetFullPath($_, (Get-Location).ProviderPath) })
$outPath = if ($Out) { [IO.Path]::GetFullPath($Out, (Get-Location).ProviderPath) }

# Always work from the repository root of THIS checkout: .NET file calls use the process directory, not the shell location
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
[Environment]::CurrentDirectory = $root

$project = 'tools/DemaConsulting.Speech.TextReview'

if (-not $NoBuild) {
    # dotnet build is already incremental; restore only when the project never was
    $restore = @(if (Test-Path (Join-Path $project 'obj/project.assets.json')) { '--no-restore' })
    $output = dotnet build $project -f net10.0 -c Release @restore -v q -nologo 2>&1
    if ($LASTEXITCODE -ne 0) {
        $output | Select-Object -Last 40 | ForEach-Object { Write-Host $_ }
        Write-Host "Build of $project failed."
        exit 1
    }
}

$toolArgs = @($files)
if ($outPath) { $toolArgs += @('--out', $outPath) }
$toolArgs += @('--threshold', $Threshold.ToString([Globalization.CultureInfo]::InvariantCulture))
if ($AllHeteronyms) { $toolArgs += '--all-heteronyms' }
if ($All) { $toolArgs += '--all' }

dotnet (Join-Path $project 'bin/Release/net10.0/DemaConsulting.Speech.TextReview.dll') @toolArgs
exit $LASTEXITCODE
