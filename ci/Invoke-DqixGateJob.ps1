<# .SYNOPSIS
Runs the CI gate job with path-based scoping on branch and merge-request pipelines.
.DESCRIPTION
Full gate and ledger verification run on release/v1.0-integration, the default branch, tag
pipelines, milestone pipelines, manual/web/scheduled/api pipelines, and when the changed paths
touch a full-gate path or cannot be computed. Other branch and merge-request pipelines run only
the suites selected by ci/Select-DqixGateSuites.ps1 and skip the ledger verifier unless a
coverage, manifest or ledger path changed.
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [string]$ChangedPathsFile = '',
    [string]$BaseRef = '',
    [string]$HeadRef = '',
    [switch]$ForceAffected,
    [switch]$FullGate
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
function Invoke-Child([string]$ScriptPath, [string[]]$ScriptArguments) {
    $out = & $powershell -NoProfile -STA -ExecutionPolicy Bypass -File $ScriptPath @ScriptArguments 2>&1
    $code = $LASTEXITCODE
    foreach ($line in @($out)) { if ($null -ne $line) { Write-Host ([string]$line) } }
    return [int]$code
}
function Test-Truthy([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value)) { return $false }
    return @('1', 'true', 'yes', 'on') -contains $Value.Trim().ToLowerInvariant()
}
function Get-GitChangedPaths([string]$Base, [string]$Head) {
    # D7: git writes errors such as "fatal: bad object <sha>" to stderr. With
    # $ErrorActionPreference = 'Stop' and 2>&1, Windows PowerShell turns that stderr into a
    # terminating NativeCommandError before the exit code is checked, so the job died with no
    # CI-SCOPE line and never reached the fail-closed full gate. Keep the script-wide Stop
    # preference, relax it only around this one call, restore it, and judge by $LASTEXITCODE.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & git -C $RepoRoot diff --name-only $Base $Head 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
    }
    if ($code -ne 0) { return [pscustomobject]@{ Ok = $false; Paths = @() } }
    return [pscustomobject]@{ Ok = $true; Paths = @($out | Where-Object { $_ -isnot [System.Management.Automation.ErrorRecord] } | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_.Length -gt 0 }) }
}

$mode = 'affected'
$reasons = New-Object System.Collections.ArrayList
$changed = @()
$isFull = $false

# Explicit local switches for testing the selector without CI variables.
if ($FullGate) {
    $isFull = $true
    [void]$reasons.Add('FullGate switch')
} elseif (!$ForceAffected -and [string]::IsNullOrWhiteSpace($ChangedPathsFile) -and [string]::IsNullOrWhiteSpace($BaseRef) -and [string]::IsNullOrWhiteSpace($HeadRef)) {
    $source = [string]$env:CI_PIPELINE_SOURCE
    $branch = [string]$env:CI_COMMIT_BRANCH
    $tag = [string]$env:CI_COMMIT_TAG
    $defaultBranch = [string]$env:CI_DEFAULT_BRANCH
    if (Test-Truthy ([string]$env:DQIX_FULL_GATE) -or Test-Truthy ([string]$env:DQIX_MILESTONE_PIPELINE)) {
        $isFull = $true; [void]$reasons.Add('full-gate pipeline variable set')
    } elseif (![string]::IsNullOrWhiteSpace($tag)) {
        $isFull = $true; [void]$reasons.Add('tag pipeline')
    } elseif ($branch -eq 'release/v1.0-integration') {
        $isFull = $true; [void]$reasons.Add('release branch pipeline')
    } elseif (![string]::IsNullOrWhiteSpace($defaultBranch) -and $branch -eq $defaultBranch) {
        $isFull = $true; [void]$reasons.Add('default branch pipeline')
    } elseif ($branch -match '(?i)milestone' -or ([string]$env:CI_COMMIT_REF_NAME) -match '(?i)milestone') {
        $isFull = $true; [void]$reasons.Add('milestone pipeline')
    } elseif ($source -ne 'push' -and $source -ne 'merge_request_event') {
        $isFull = $true; [void]$reasons.Add('pipeline source is not push or merge_request_event: ' + $source)
    } elseif ($source -eq 'merge_request_event') {
        $base = [string]$env:CI_MERGE_REQUEST_DIFF_BASE_SHA
        $head = [string]$env:CI_COMMIT_SHA
        if ([string]::IsNullOrWhiteSpace($base) -or [string]::IsNullOrWhiteSpace($head)) {
            $isFull = $true; [void]$reasons.Add('merge request diff base is missing')
        } else {
            $diff = Get-GitChangedPaths $base $head
            if (!$diff.Ok) {
                $isFull = $true; [void]$reasons.Add('git diff failed for merge request')
            } else {
                $changed = @($diff.Paths)
                if ($changed.Count -eq 0) { $isFull = $true; [void]$reasons.Add('empty merge request diff; fail closed to the full gate') }
            }
        }
    } elseif ($source -eq 'push') {
        $base = [string]$env:CI_COMMIT_BEFORE_SHA
        $head = [string]$env:CI_COMMIT_SHA
        if ([string]::IsNullOrWhiteSpace($base) -or $base -match '^0+$' -or [string]::IsNullOrWhiteSpace($head)) {
            $isFull = $true; [void]$reasons.Add('push before-SHA is missing or zero')
        } else {
            $diff = Get-GitChangedPaths $base $head
            if (!$diff.Ok) {
                $isFull = $true; [void]$reasons.Add('git diff failed for branch push')
            } else {
                $changed = @($diff.Paths)
                if ($changed.Count -eq 0) { $isFull = $true; [void]$reasons.Add('empty branch push diff; fail closed to the full gate') }
            }
        }
    }
}

if (!$isFull) {
    if (![string]::IsNullOrWhiteSpace($ChangedPathsFile)) {
        if (!(Test-Path -LiteralPath $ChangedPathsFile -PathType Leaf)) { throw ('Changed paths file is missing: ' + $ChangedPathsFile) }
        $changed = @(Get-Content -LiteralPath $ChangedPathsFile -Encoding UTF8 | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_.Length -gt 0 })
    } elseif (![string]::IsNullOrWhiteSpace($BaseRef) -or ![string]::IsNullOrWhiteSpace($HeadRef)) {
        $base = if ([string]::IsNullOrWhiteSpace($BaseRef)) { 'HEAD~1' } else { $BaseRef }
        $head = if ([string]::IsNullOrWhiteSpace($HeadRef)) { 'HEAD' } else { $HeadRef }
        $diff = Get-GitChangedPaths $base $head
        if (!$diff.Ok) { throw ('git diff failed for ' + $base + '..' + $head) }
        $changed = @($diff.Paths)
    }
}

$selector = Join-Path $PSScriptRoot 'Select-DqixGateSuites.ps1'
$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('dqix-ci-scope-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($tempDir)
$selectionFile = Join-Path $tempDir 'selected-suites.txt'
try {
    if ($isFull) {
        # Ask the selector for the full suite list so CI-SCOPE prints the real suite count
        # (153), not 0. The pipeline is not given a selection file in full mode.
        $fullSelection = & $selector -RepoRoot $RepoRoot -Full
        if ($null -eq $fullSelection) { throw 'Suite selector returned no result.' }
        $selection = [pscustomobject]@{ Mode = 'full'; Suites = @($fullSelection.Suites); LedgerVerification = $true; Reasons = @($reasons); ChangedPaths = @($changed) }
    } else {
        $changedFile = Join-Path $tempDir 'changed-paths.txt'
        Set-Content -LiteralPath $changedFile -Value @($changed) -Encoding ASCII
        $selection = & $selector -RepoRoot $RepoRoot -ChangedPathsFile $changedFile -OutFile $selectionFile
        if ($null -eq $selection) { throw 'Suite selector returned no result.' }
    }
    $selectedCount = @($selection.Suites).Count
    $mode = [string]$selection.Mode
    Write-Host ('CI-SCOPE|mode=' + $mode + '|suites=' + $selectedCount + '|ledger=' + [string]$selection.LedgerVerification + '|changed=' + @($changed).Count + '|reasons=' + (@($selection.Reasons) -join '; '))
    if ($mode -eq 'affected') { Write-Host ('CI-SCOPE|selected=' + (@($selection.Suites) -join ',')) }

    $pipeline = Join-Path $PSScriptRoot 'Run-DqixPipeline.ps1'
    $pipelineArgs = @('-Stage', 'test', '-RepoRoot', $RepoRoot)
    if ($mode -eq 'affected') { $pipelineArgs += @('-SuiteSelectionFile', $selectionFile) }
    $code = Invoke-Child $pipeline $pipelineArgs
    if ($code -ne 0) { exit $code }

    if ([bool]$selection.LedgerVerification) {
        Write-Host 'LEDGER|run|coverage, manifest or ledger path changed, or full pipeline'
        $code = Invoke-Child (Join-Path $RepoRoot 'tests\coverage\Test-DqixLedgerRoundTrip.ps1') @()
        if ($code -ne 0) { exit $code }
        $verifier = Join-Path $RepoRoot 'tests\coverage\Verify-DqixCoverageLedger.ps1'
        if (!(Test-Path -LiteralPath $verifier -PathType Leaf)) { throw ('Coverage ledger verifier is missing: ' + $verifier) }
        $code = Invoke-Child $verifier @('-ReportDirectory', 'dist/coverage')
        if ($code -ne 0) { exit $code }
    } else {
        Write-Host 'LEDGER|skipped|no coverage, manifest or ledger path changed'
    }
    exit 0
} finally {
    Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
}
