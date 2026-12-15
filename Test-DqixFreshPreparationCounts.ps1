<#
.SYNOPSIS
Real-ROM check: fresh-workspace preparation with the portable exe must reach the full library counts.
.DESCRIPTION
Runs the shipped single-file executable headlessly with -Prepare <rom> -Workspace <root>\ws -NoOpen
and DOTNET_BUNDLE_EXTRACT_BASE_DIR=<root>\extract. The root must be a new folder. The check fails
unless preparation exits 0, reports Complete: True, writes 12 executed stage receipts with no
INCOMPLETE.txt, validates a checkpoint with exactly 16,026 canonical assets and 21,042 occurrences,
extracts the pinned apicula.exe into <ws>\Runtime\tools, and leaves no missing-tool rows in
TEXTURE_CONTEXT\review.csv. It never reuses an existing workspace and never touches the accepted
workspace or the ROM. It needs the retail USA YDQE ROM and is not part of the ROM-free gate.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ExePath,
    [Parameter(Mandatory=$true)][string]$RomPath,
    [Parameter(Mandatory=$true)][string]$Root,
    [ValidateRange(1,240)][int]$TimeoutMinutes = 120
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:checks = 0
function Assert([string]$Name, [bool]$Ok, [string]$Detail) {
    if (-not $Ok) { throw "FAIL: $Name $(if ($Detail) { '(' + $Detail + ')' })" }
    $script:checks++
    Write-Host ("PASS: " + $Name)
}
$ExePath = [IO.Path]::GetFullPath($ExePath)
$RomPath = [IO.Path]::GetFullPath($RomPath)
$Root = [IO.Path]::GetFullPath($Root)
$expectedAssets = 16026
$expectedOccurrences = 21042
$pinnedApicula = 'b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8'
if (!(Test-Path -LiteralPath $ExePath -PathType Leaf)) { throw "Executable not found: $ExePath" }
if (!(Test-Path -LiteralPath $RomPath -PathType Leaf)) { throw "ROM not found: $RomPath" }
if (Test-Path -LiteralPath $Root) { throw "The fresh root already exists: $Root. Pass a new folder; this check never reuses data." }
$workspace = Join-Path $Root 'ws'
$extract = Join-Path $Root 'extract'
$outLog = Join-Path $Root 'prepare.out.txt'
$errLog = Join-Path $Root 'prepare.err.txt'
[void][IO.Directory]::CreateDirectory($workspace)
[void][IO.Directory]::CreateDirectory($extract)

$exeItem = Get-Item -LiteralPath $ExePath
$exeHash = (Get-FileHash -LiteralPath $ExePath -Algorithm SHA256).Hash.ToLowerInvariant()
$romHash = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host ("executable: {0} ({1} bytes, sha256 {2})" -f $ExePath, $exeItem.Length, $exeHash)
Write-Host ("ROM: {0} (sha256 {1})" -f $RomPath, $romHash)
$oldExtract = $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $extract
$clock = [Diagnostics.Stopwatch]::StartNew()
try {
    $process = Start-Process -FilePath $ExePath -ArgumentList @('-Prepare', $RomPath, '-Workspace', $workspace, '-NoOpen') `
        -PassThru -NoNewWindow -RedirectStandardOutput $outLog -RedirectStandardError $errLog
    # Touch the process handle before it exits. Without this, Windows PowerShell 5.1 can leave
    # Process.ExitCode empty on a Start-Process -PassThru object after WaitForExit(timeout).
    $null = $process.Handle
    if (!$process.WaitForExit($TimeoutMinutes * 60000)) {
        try { $process.Kill() } catch { }
        throw ("Preparation timed out after {0} minutes; see {1}" -f $TimeoutMinutes, $outLog)
    }
    $exit = $process.ExitCode
} finally {
    if ($null -eq $oldExtract) { Remove-Item Env:\DOTNET_BUNDLE_EXTRACT_BASE_DIR -ErrorAction SilentlyContinue }
    else { $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $oldExtract }
}
$clock.Stop()
$outText = if (Test-Path -LiteralPath $outLog) { Get-Content -LiteralPath $outLog -Raw } else { '' }
$errText = if (Test-Path -LiteralPath $errLog) { Get-Content -LiteralPath $errLog -Raw } else { '' }
Write-Host ("preparation exit {0} in {1:N1} s" -f $exit, $clock.Elapsed.TotalSeconds)
Assert 'preparation exits 0' ($exit -eq 0) "exit $exit; $errText"
Assert 'preparation reports Complete: True' ($outText -match '(?m)^Complete: True\s*$') ($outText -split "`r?`n" | Select-Object -Last 8 | Out-String)

$builds = @(Get-ChildItem -LiteralPath $workspace -Recurse -Directory -Depth 2 -Filter 'b-*' -ErrorAction SilentlyContinue)
Assert 'one prepared build folder exists under the fresh workspace' ($builds.Count -eq 1) ("count=" + $builds.Count)
$build = $builds[0].FullName
Assert 'INCOMPLETE.txt is absent from the fresh build' (-not (Test-Path -LiteralPath (Join-Path $build 'INCOMPLETE.txt')))
$receipts = @(Get-ChildItem -LiteralPath $build -File -Filter 'stage-*.json')
Assert 'the fresh build has 12 stage receipts' ($receipts.Count -eq 12) ("count=" + $receipts.Count)
$reused = @()
foreach ($receipt in $receipts) {
    $record = Get-Content -LiteralPath $receipt.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    if ([string]$record.Mode -cne 'executed') { $reused += ($receipt.Name + '=' + [string]$record.Mode) }
}
Assert 'every stage receipt is executed, never reused from a donor' ($reused.Count -eq 0) ($reused -join ', ')

$checkpointPath = Join-Path $build 'checkpoint\viewer-checkpoint.json'
Assert 'the checkpoint exists' (Test-Path -LiteralPath $checkpointPath -PathType Leaf) $checkpointPath
$checkpoint = Get-Content -LiteralPath $checkpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
Assert 'the checkpoint is validated and artifact-validated' ($checkpoint.Status -ceq 'validated' -and $checkpoint.ArtifactValidated -eq $true) ("Status=$($checkpoint.Status) ArtifactValidated=$($checkpoint.ArtifactValidated)")
Write-Host ("checkpoint counts: CanonicalAssets={0} Occurrences={1} (expected {2}/{3})" -f $checkpoint.CanonicalAssets, $checkpoint.Occurrences, $expectedAssets, $expectedOccurrences)
Assert 'the fresh checkpoint reaches exactly 16,026 canonical assets' ([int]$checkpoint.CanonicalAssets -eq $expectedAssets) ("actual=" + $checkpoint.CanonicalAssets)
Assert 'the fresh checkpoint reaches exactly 21,042 occurrences' ([int]$checkpoint.Occurrences -eq $expectedOccurrences) ("actual=" + $checkpoint.Occurrences)

$tool = Join-Path $workspace 'Runtime\tools\apicula-latest-windows\apicula.exe'
Assert 'the pinned apicula converter is extracted into the workspace tools folder' (Test-Path -LiteralPath $tool -PathType Leaf) $tool
$toolHash = (Get-FileHash -LiteralPath $tool -Algorithm SHA256).Hash.ToLowerInvariant()
Assert 'the workspace apicula converter matches the pinned SHA-256' ($toolHash -eq $pinnedApicula) $toolHash

$review = Join-Path $build 'TEXTURE_CONTEXT\review.csv'
Assert 'TEXTURE_CONTEXT\review.csv exists' (Test-Path -LiteralPath $review -PathType Leaf) $review
$missingTool = @(Select-String -LiteralPath $review -SimpleMatch -Pattern 'The Nitro metadata tool could not be started' -ErrorAction SilentlyContinue)
Assert 'no review row reports that the Nitro metadata tool could not be started' ($missingTool.Count -eq 0) ("rows=" + $missingTool.Count)

Write-Host ("PASS: {0} fresh-preparation count checks. Root: {1}" -f $script:checks, $Root)
