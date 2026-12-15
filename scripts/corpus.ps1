# corpus.ps1
#
# PURPOSE:
#   The one fast entry point of the listening-flag loop (docs/technical_overview/listening-loop.md, "Fast path for
#   listening flags"). It is a developer convenience, not part of the build, and it changes no code.
#
#   Corpus mode (default): rebuilds the Text.En test project (incremental, net10.0 Release), runs the whole
#   normalization corpus (data/normalization-examples/examples.tsv, about 9,900 rows) in seconds with the refresh of the
#   `current` column switched on, and prints ONLY what changed against the committed baseline: new rows, new matches,
#   new deviations, changed outputs and relabeled ideals, with the summary counts. Nothing is printed for the rows
#   that did not change, so an empty report means "the corpus did not move".
#
#   Explain mode (-Explain "sentence"): rebuilds the CLI, runs `speech-cli analyze --explain` on the sentence and adds
#   a "Where" section: for each rule id the files and lines of the code and the IDEAS.md section that hold it, and the
#   data rows (normalization tables and Phonemes.En lexicon tables) whose first column is a word of the sentence.
#
# USAGE:
#   pwsh ./scripts/corpus.ps1                          Corpus run against the baseline HEAD
#   pwsh ./scripts/corpus.ps1 -Tests normalizer        The corpus run, then the tests a normalizer change needs
#   pwsh ./scripts/corpus.ps1 -Tests g2p               Only the tests a Phonemes.En lexicon or rule change needs
#   pwsh ./scripts/corpus.ps1 -Base origin/main        Baseline is the examples.tsv of another ref
#   pwsh ./scripts/corpus.ps1 -Explain "She read it."  Explain one sentence and locate the deciding rule and data
#   pwsh ./scripts/corpus.ps1 -Help                    Print this text
#
#   -Limit <n>   Rows shown per category (default 25).   -NoBuild   Skip the build (the binaries are current).
#   The test sets (net10.0, one project at a time): Text.En.Tests (normalizer only), Phonemes.En.Tests, Kokoro.Tests without
#   the real-model tests (Generate_Real*, which no front-end change can affect) and Piper.Tests. The Trainer tests are not in
#   the set: see "Fast path for listening flags" in the listening loop for when they run.
#
#   Exit code: 0 when the corpus test and the tests passed (every deviation listed, no stale entry); 1 otherwise.
#   The refresh rewrites the `current` column of examples.tsv in the working tree; that is the intended end state, so
#   commit it with the change. `git checkout data/normalization-examples/examples.tsv` undoes it.

param(
    # A sentence to explain and locate (Explain mode).
    [string]$Explain,

    # The tests to run after the corpus: normalizer (corpus, then Text.En, Phonemes.En, Kokoro, Piper) or g2p (no corpus).
    [ValidateSet('normalizer', 'g2p')]
    [string]$Tests,

    # Git ref whose committed examples.tsv is the baseline of the diff (default HEAD).
    [string]$Base = 'HEAD',

    # Rows shown per category.
    [int]$Limit = 25,

    # Skip the incremental build.
    [switch]$NoBuild,

    # Print the usage text and exit 0.
    [switch]$Help
)

$ErrorActionPreference = 'Stop'

if ($Help) {
    $lines = Get-Content $PSCommandPath
    for ($i = 1; $lines[$i].StartsWith('#'); $i++) { $lines[$i] -replace '^# ?', '' }
    exit 0
}

# Always work from the repository root of THIS checkout: .NET file calls use the process directory, not the shell location
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
[Environment]::CurrentDirectory = $root

$testProject = 'test/DemaConsulting.Speech.Text.En.Tests'
$cliProject = 'src/DemaConsulting.Speech.Cli'
$examplesPath = 'data/normalization-examples/examples.tsv'
$deviationsPath = 'data/normalization-examples/known-deviations.tsv'
$holdoutPath = 'data/normalization-examples/holdout.tsv'
$textEnSrc = 'src/DemaConsulting.Speech.Text.En'

function Invoke-IncrementalBuild([string]$project) {
    # dotnet build is already incremental (about 6 s when nothing changed); restore only when the project never was
    $restore = @(if (Test-Path (Join-Path $project 'obj/project.assets.json')) { '--no-restore' })
    $output = dotnet build $project -f net10.0 -c Release @restore -v q -nologo 2>&1
    if ($LASTEXITCODE -ne 0) {
        $output | Select-Object -Last 40 | ForEach-Object { Write-Host $_ }
        Write-Host "Build of $project failed."
        exit 1
    }
}

function Get-GitText([string]$ref, [string]$path) {
    # The committed file as UTF-8 text (a pipe through PowerShell would re-decode it)
    $info = [System.Diagnostics.ProcessStartInfo]::new('git', "show ${ref}:$path")
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $info.UseShellExecute = $false
    $process = [System.Diagnostics.Process]::Start($info)
    $text = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "git show ${ref}:$path failed: $($process.StandardError.ReadToEnd())" }
    return $text
}

function ConvertFrom-Cell([string]$cell) {
    # The escapes of the examples file: \t \n \r \\ and \uXXXX
    if ($cell.IndexOf('\') -lt 0) { return $cell }
    return [regex]::Replace($cell, '\\(u[0-9A-Fa-f]{4}|t|n|r|\\)', {
            param($m)
            $v = $m.Groups[1].Value
            switch ($v[0]) {
                'u' { [string][char][Convert]::ToInt32($v.Substring(1), 16) }
                't' { "`t" }
                'n' { "`n" }
                'r' { "`r" }
                default { '\' }
            }
        })
}

function Test-SameSpeech([string]$actual, [string]$ideal) {
    # As the test does: runs of plain spaces count as one
    if ($actual -ceq $ideal) { return $true }
    return ([regex]::Replace((ConvertFrom-Cell $actual), ' {2,}', ' ').Trim(' ') -ceq [regex]::Replace((ConvertFrom-Cell $ideal), ' {2,}', ' ').Trim(' '))
}

function Read-Examples([string]$text) {
    # id -> row (input, ideal, current), in file order
    $rows = [ordered]@{}
    $lines = $text.Split("`n")
    for ($i = 1; $i -lt $lines.Length; $i++) {
        $c = $lines[$i].Split("`t")
        if ($c.Length -ne 10) { continue }
        $rows[$c[0]] = [pscustomobject]@{ Id = $c[0]; Input = $c[1]; Ideal = $c[2]; Current = $c[6]; Match = $false; Old = $null }
    }
    return $rows
}

function Format-Cell([string]$cell, [int]$max = 170) {
    $s = ConvertFrom-Cell $cell
    $s = $s -replace "`n", '\n' -replace "`t", '\t'
    if ($s.Length -gt $max) { $s = $s.Substring(0, $max) + '...' }
    return $s
}

function Show-Rows([string]$title, $rows, [scriptblock]$detail) {
    if (-not $rows -or @($rows).Count -eq 0) { return }
    Write-Host ''
    Write-Host "$title ($(@($rows).Count))"
    foreach ($row in @($rows) | Select-Object -First $Limit) {
        Write-Host "  $($row.Id)  $(Format-Cell $row.Input)"
        & $detail $row
    }
    if (@($rows).Count -gt $Limit) { Write-Host "  ... $(@($rows).Count - $Limit) more (use -Limit)" }
}

# ==============================================================================
# EXPLAIN MODE
# ==============================================================================

if ($Explain) {
    if (-not $NoBuild) { Invoke-IncrementalBuild $cliProject }
    $dll = Join-Path $cliProject 'bin/Release/net10.0/DemaConsulting.Speech.Cli.dll'
    $output = @(dotnet $dll analyze --explain --text $Explain 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        Write-Host "speech-cli analyze failed (exit $LASTEXITCODE):"
        $output | ForEach-Object { Write-Host "  $_" }
        exit 1
    }
    # The banner lines are noise
    $output | Where-Object { $_ -notmatch '^(Speech CLI version|Copyright \(c\))' } | ForEach-Object { Write-Host $_ }

    Write-Host ''
    Write-Host 'Where'
    $codeFiles = Get-ChildItem $textEnSrc -Recurse -Filter *.cs | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }
    $ideas = 'data/normalization-examples/IDEAS.md'
    $ruleIds = @($output | ForEach-Object { if ($_ -match 'rule (\S+?)[,\]]') { $Matches[1] } } | Select-Object -Unique)
    $ideaIds = @($output | ForEach-Object { if ($_ -match 'idea (\S+?)[,\]]') { $Matches[1] } } | Select-Object -Unique)
    foreach ($rule in $ruleIds) {
        $hits = @($codeFiles | Select-String -SimpleMatch "`"$rule`"" | Select-Object -First 5)
        $comments = @($codeFiles | Select-String -SimpleMatch "// $rule" | Select-Object -First 3)
        Write-Host "  rule $rule"
        foreach ($h in @($comments + $hits) | Select-Object -First 4) {
            $rel = [System.IO.Path]::GetRelativePath($root, $h.Path) -replace '\\', '/'
            Write-Host "    code  ${rel}:$($h.LineNumber)  $($h.Line.Trim() -replace '\s+', ' ' | ForEach-Object { if ($_.Length -gt 110) { $_.Substring(0, 110) } else { $_ } })"
        }
        $family = $rule -replace '\.(\d+|default)$', ''
        $doc = Select-String -Path $ideas -Pattern "^#{2,4} $([regex]::Escape($family))\b" | Select-Object -First 1
        if ($doc) { Write-Host "    doc   ${ideas}:$($doc.LineNumber)  $($doc.Line)" }
    }
    foreach ($idea in $ideaIds) {
        $doc = Select-String -Path $ideas -Pattern "^#{2,4} $([regex]::Escape($idea))\b" | Select-Object -First 1
        if ($doc) { Write-Host "  idea $idea  ${ideas}:$($doc.LineNumber)  $($doc.Line)" }
    }

    # Data rows (first column) that name a word of the sentence: normalization tables and Phonemes.En lexicon tables
    $tables = @(Get-ChildItem "$textEnSrc/Resources/normalization/*.tsv") + @('lexicon-additions', 'lexicon-corrections', 'form-overrides' | ForEach-Object { Get-Item "data/phonemes-en/$_.tsv" })
    $words = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($w in [regex]::Matches($Explain, "[\p{L}\p{N}][\p{L}\p{N}'\-]*")) {
        foreach ($part in @($w.Value.Trim('-', "'")) + $w.Value.Split('-')) { if ($part.Length -ge 3) { [void]$words.Add($part) } }
    }
    Write-Host '  data rows whose first column is a word of the sentence, words of 3+ letters (file:line  row; 4 per file)'
    $found = 0
    foreach ($table in $tables) {
        $n = 0
        $inFile = 0
        foreach ($line in [System.IO.File]::ReadLines($table.FullName)) {
            $n++
            if ($line.Length -eq 0 -or $line.StartsWith('#') -or $inFile -ge 4) { continue }
            $first = $line.Split("`t")[0]
            if ($words.Contains($first)) {
                $inFile++
                $rel = [System.IO.Path]::GetRelativePath($root, $table.FullName) -replace '\\', '/'
                $shown = ($line -replace "`t", ' | ')
                if ($shown.Length -gt 110) { $shown = $shown.Substring(0, 110) + '...' }
                Write-Host "    ${rel}:${n}  $shown"
                $found++
            }
        }
    }
    if ($found -eq 0) { Write-Host '    none: a lexicon word is added to data/phonemes-en/lexicon-additions.tsv, a name or acronym to a normalization table' }
    Write-Host '  symptom-to-location map: docs/technical_overview/listening-loop.md, "Fast path for listening flags"'
    exit 0
}

# ==============================================================================
# TEST SETS (-Tests)
# ==============================================================================

function Invoke-TestSet([string[]]$set) {
    # Builds and runs each project one at a time; prints one line per project and the failures only
    $failed = $false
    foreach ($entry in $set) {
        $project, $filter = $entry -split '\|', 2
        $watch = [System.Diagnostics.Stopwatch]::StartNew()
        if (-not $NoBuild) { Invoke-IncrementalBuild "test/$project" }
        $filterArgs = @(if ($filter) { $filter -split ' ' })
        $out = dotnet test --project "test/$project" -f net10.0 -c Release --no-build @filterArgs 2>&1
        $code = $LASTEXITCODE
        $summary = ($out | Where-Object { $_ -match '^\s+(total|failed|succeeded|skipped|duration):' } | ForEach-Object { $_.Trim() }) -join ' '
        Write-Host ("  {0,-34} {1}  ({2:F0} s) {3}" -f $project.Replace('DemaConsulting.Speech.', ''), $(if ($code -eq 0) { 'PASSED' } else { 'FAILED' }), $watch.Elapsed.TotalSeconds, $summary)
        if ($code -ne 0) {
            $failed = $true
            $out | Where-Object { $_ -match '^\s*failed |Assert|Expected|Actual|error' } | Select-Object -First 30 | ForEach-Object { Write-Host "    $_" }
        }
    }
    return -not $failed
}

$g2pSet = @(
    'DemaConsulting.Speech.Phonemes.En.Tests'
    'DemaConsulting.Speech.Onnx.Kokoro.Tests|--filter-not-method *Generate_Real*'
    'DemaConsulting.Speech.Onnx.Piper.Tests'
)
$normalizerSet = @('DemaConsulting.Speech.Text.En.Tests') + $g2pSet

if ($Tests -eq 'g2p') {
    Write-Host 'Tests for a Phonemes.En change (net10.0):'
    exit ($(if (Invoke-TestSet $g2pSet) { 0 } else { 1 }))
}

# ==============================================================================
# CORPUS MODE
# ==============================================================================

$timer = [System.Diagnostics.Stopwatch]::StartNew()
if (-not $NoBuild) { Invoke-IncrementalBuild $testProject }
$built = $timer.Elapsed.TotalSeconds

$baseText = Get-GitText $Base $examplesPath
$baseRows = Read-Examples $baseText

$env:SPEECH_UPDATE_EXAMPLES = '1'
$testOutput = dotnet test --project $testProject -f net10.0 -c Release --no-build --filter-method '*NormalizationExamples_Normalize*' 2>&1
$testExit = $LASTEXITCODE
Remove-Item Env:SPEECH_UPDATE_EXAMPLES
$tested = $timer.Elapsed.TotalSeconds - $built

$rows = Read-Examples ([System.IO.File]::ReadAllText((Join-Path $root $examplesPath), [System.Text.Encoding]::UTF8))
$known = @{}
foreach ($line in ([System.IO.File]::ReadAllLines((Join-Path $root $deviationsPath))) | Select-Object -Skip 1) {
    $c = $line.Split("`t")
    if ($c[0]) { $known[$c[0]] = $true }
}
$holdout = [System.Collections.Generic.HashSet[string]]::new()
foreach ($line in [System.IO.File]::ReadAllLines((Join-Path $root $holdoutPath))) {
    if ($line.Length -gt 0 -and $line[0] -ne '#' -and $line -ne 'id') { [void]$holdout.Add($line) }
}

$counts = @{ Rows = 0; Match = 0; HoldoutRows = 0; HoldoutMatch = 0; BaseMatch = 0; BaseHoldoutMatch = 0 }
$newRows = @(); $newDev = @(); $newMatch = @(); $changed = @(); $relabeled = @(); $unlisted = @(); $stale = @()
foreach ($row in $rows.Values) {
    $match = Test-SameSpeech $row.Current $row.Ideal
    $counts.Rows++
    if ($match) { $counts.Match++ }
    if ($holdout.Contains($row.Id)) { $counts.HoldoutRows++; if ($match) { $counts.HoldoutMatch++ } }
    if (-not $match -and -not $known.ContainsKey($row.Id)) { $unlisted += $row }
    if ($match -and $known.ContainsKey($row.Id)) { $stale += $row }

    $old = $baseRows[$row.Id]
    $row.Match = $match
    if (-not $old) { $newRows += $row; continue }
    $row.Old = $old
    $outputMoved = $old.Current -cne $row.Current
    $oldMatch = if (-not $outputMoved -and $old.Ideal -ceq $row.Ideal) { $match } else { Test-SameSpeech $old.Current $old.Ideal }
    if ($oldMatch) { $counts.BaseMatch++; if ($holdout.Contains($row.Id)) { $counts.BaseHoldoutMatch++ } }
    if ($oldMatch -and -not $match) { $newDev += $row }
    elseif (-not $oldMatch -and $match) { $newMatch += $row }
    elseif ($outputMoved) { $changed += $row }
    elseif ($old.Ideal -cne $row.Ideal) { $relabeled += $row }
}
$removed = @($baseRows.Keys | Where-Object { -not $rows.Contains($_) })

$detail = {
    param($r)
    if ($r.Old) { Write-Host "      was:   $(Format-Cell $r.Old.Current)" }
    Write-Host "      now:   $(Format-Cell $r.Current)"
    if (-not $r.Old -or $r.Old.Ideal -cne $r.Ideal) {
        if ($r.Old) { Write-Host "      ideal was: $(Format-Cell $r.Old.Ideal)" }
        Write-Host "      ideal: $(Format-Cell $r.Ideal)"
    } elseif (-not $r.Match) { Write-Host "      ideal: $(Format-Cell $r.Ideal)" }
}
$newDetail = {
    param($r)
    Write-Host "      now:   $(Format-Cell $r.Current)"
    Write-Host "      ideal: $(Format-Cell $r.Ideal)  [$(if ($r.Match) { 'match' } else { 'DEVIATES' })]"
}

Show-Rows 'NEW DEVIATIONS (matched the ideal at the baseline, no longer)' $newDev $detail
Show-Rows 'NEW MATCHES (deviated at the baseline, match now)' $newMatch $detail
Show-Rows 'CHANGED OUTPUT (same match status)' $changed $detail
Show-Rows 'RELABELED (the ideal changed, the output did not)' $relabeled $detail
Show-Rows 'NEW ROWS' $newRows $newDetail
if ($removed.Count -gt 0) { Write-Host ''; Write-Host "REMOVED ROWS ($($removed.Count)): $($removed -join ', ')  (ids are never reused: restore them)" }
if ($stale.Count -gt 0) { Write-Host ''; Write-Host "STALE known-deviations.tsv entries (they match now; remove them) ($($stale.Count)): $(($stale | ForEach-Object { $_.Id }) -join ', ')" }
Show-Rows 'UNLISTED DEVIATIONS (fix the normalizer, or list the row in known-deviations.tsv with a reason)' @($unlisted | Where-Object { $_.Old }) $newDetail
if (@($unlisted | Where-Object { -not $_.Old }).Count -gt 0) { Write-Host ''; Write-Host "Unlisted deviations among the NEW ROWS: $(@($unlisted | Where-Object { -not $_.Old }).Count) (fix the normalizer, or list the row in known-deviations.tsv with a reason)" }

$pct = if ($counts.Rows) { '{0:F1}' -f (100.0 * $counts.Match / $counts.Rows) } else { '0.0' }
$dm = $counts.Match - $counts.BaseMatch - @($newRows | Where-Object { $_.Match }).Count
Write-Host ''
Write-Host ("Corpus: {0} rows, {1} match ({2}%), holdout {3}/{4}, {5} deviate ({6} unlisted, {7} stale)" -f $counts.Rows, $counts.Match, $pct, $counts.HoldoutMatch, $counts.HoldoutRows, ($counts.Rows - $counts.Match), $unlisted.Count, $stale.Count)
Write-Host ("Versus {0}: new rows {1} ({2} match), new matches {3}, new deviations {4}, changed output {5}, relabeled {6}; match {7:+#;-#;+0} on the old rows, holdout {8:+#;-#;+0}" -f $Base, $newRows.Count, @($newRows | Where-Object { $_.Match }).Count, $newMatch.Count, $newDev.Count, $changed.Count, $relabeled.Count, $dm, ($counts.HoldoutMatch - $counts.BaseHoldoutMatch - @($newRows | Where-Object { $holdout.Contains($_.Id) -and $_.Match }).Count))
Write-Host ("Time: build {0:F1} s, corpus {1:F1} s. The current column is refreshed in the working tree (commit it with the change)." -f $built, $tested)

if ($testExit -ne 0) {
    Write-Host ''
    if ($unlisted.Count -gt 0 -or $stale.Count -gt 0) {
        Write-Host "The corpus test FAILED (exit $testExit) until the unlisted or stale rows above are fixed."
    } else {
        Write-Host "The corpus test FAILED (exit $testExit) with no deviation to blame; probably a format problem or a build failure:"
        $testOutput | Where-Object { $_ -match 'problem|line \d+:|failed|error' } | Select-Object -First 30 | ForEach-Object { Write-Host "  $_" }
    }
    exit 1
}

if ($Tests -eq 'normalizer') {
    Write-Host ''
    Write-Host 'Tests for a normalizer change (net10.0; Trainer tests: see the listening loop):'
    if (-not (Invoke-TestSet $normalizerSet)) { exit 1 }
}
exit 0
