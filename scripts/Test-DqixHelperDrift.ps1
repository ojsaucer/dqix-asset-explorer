<#
.SYNOPSIS
Verifies the collapsed single-source helper layout and its recorded evidence.
.DESCRIPTION
The six helpers that used to exist as loose root files and under src\DqixDesktop now have one
source copy under src\DqixDesktop. The release bundle and the desktop project both bind that
copy (under the same flat file name). This suite fails if a root copy reappears, if a source
copy disappears, or if the recorded source hash differs from tests\workbench\helper-port-drift.json.

The record keeps the reviewed pre-collapse drift entries as HistoricDrift and adds the
collapse evidence (removed root SHA256 at ea59b806, current source SHA256, bytes and lines).

  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixHelperDrift.ps1
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixHelperDrift.ps1 -EmitBaseline
#>
[CmdletBinding()]
param(
    [switch]$EmitBaseline
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$pairs = @('DqixModelResources.cs', 'DqixResearchStore.cs', 'DqixTextureCatalog.cs', 'DqixTextureExport.cs', 'DqixTextureViewer.cs', 'DqixViewerStartup.cs')
$repoRoot = Split-Path -Parent $PSScriptRoot
$baselinePath = Join-Path $repoRoot 'tests\workbench\helper-port-drift.json'
$baseCommit = 'ea59b806'
$checks = 0
function Assert([bool]$Ok, [string]$Message) { if (-not $Ok) { throw "FAIL: $Message" }; $script:checks++ }
function Get-FileSha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($Path))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-RemovedRootSha256([string]$Name, [string]$Temp) {
    $out = Join-Path $Temp ('root-' + $Name)
    $err = $out + '.err'
    $args = '--no-pager show ' + $baseCommit + ':' + $Name
    $p = Start-Process -FilePath 'git' -ArgumentList $args -WorkingDirectory (Split-Path -Parent $PSScriptRoot) -RedirectStandardOutput $out -RedirectStandardError $err -NoNewWindow -Wait -PassThru
    if ($p.ExitCode -ne 0) { return '' }
    return Get-FileSha256 $out
}

$temp = Join-Path $env:TEMP ('dqix-helper-collapse-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $shipped = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\data\dqix-release-files.json') -Raw | ConvertFrom-Json
    $files = @($shipped.Files)
    foreach ($pair in $pairs) { Assert ($files -ccontains ('src/DqixDesktop/' + $pair)) "$pair is verified but the release does not ship it" }

    $current = @()
    foreach ($pair in $pairs) {
        $rootPath = Join-Path $repoRoot $pair
        $sourcePath = $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $pair -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $pair -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $pair) } )
        $rootPresent = Test-Path -LiteralPath $rootPath -PathType Leaf
        $sourcePresent = Test-Path -LiteralPath $sourcePath -PathType Leaf
        $bytes = 0; $lines = 0; $sourceSha = ''
        if ($sourcePresent) {
            $bytes = (Get-Item -LiteralPath $sourcePath).Length
            $lines = @([IO.File]::ReadAllLines($sourcePath)).Count
            $sourceSha = Get-FileSha256 $sourcePath
        }
        $current += [pscustomobject]@{
            File = $pair
            RootPresent = $rootPresent
            SourcePath = 'src\DqixDesktop\' + $pair
            SourceSHA256 = $sourceSha
            SourceBytes = $bytes
            SourceLines = $lines
            RemovedRootSHA256 = (Get-RemovedRootSha256 $pair $temp)
        }
    }

    $previous = $null
    if (Test-Path -LiteralPath $baselinePath -PathType Leaf) {
        $previous = Get-Content -LiteralPath $baselinePath -Raw | ConvertFrom-Json
    }
    $historic = @()
    if ($null -ne $previous -and $previous.PSObject.Properties['HistoricDrift']) { $historic = @($previous.HistoricDrift) }
    elseif ($null -ne $previous -and $previous.PSObject.Properties['Pairs']) {
        $historic = @($previous.Pairs | ForEach-Object {
            [ordered]@{ File = $_.File; ChangedLines = $_.ChangedLines; Hunks = $_.Hunks; DiffSHA256 = $_.DiffSHA256 }
        })
    }

    if ($EmitBaseline) {
        $record = @($current | ForEach-Object {
            [ordered]@{
                File = $_.File
                RootPresent = $_.RootPresent
                SourcePath = $_.SourcePath
                SourceSHA256 = $_.SourceSHA256
                SourceBytes = $_.SourceBytes
                SourceLines = $_.SourceLines
                RemovedRootSHA256 = $_.RemovedRootSHA256
            }
        })
        [pscustomobject]@{
            Generated = (Get-Date -Format 'yyyy-MM-dd')
            Mode = 'single-source'
            BaseCommit = $baseCommit
            Evidence = 'Loose root copies removed; src\DqixDesktop copies are the single source for DqixDesktop.csproj, the PowerShell host compile and the flat-name release bundle. SourceSHA256 and RemovedRootSHA256 are SHA256 bytes; HistoricDrift keeps the reviewed pre-collapse diff record.'
            Pairs = $record
            HistoricDrift = $historic
        } | ConvertTo-Json -Depth 8
        return
    }

    Assert (Test-Path -LiteralPath $baselinePath -PathType Leaf) 'the collapse evidence record is missing: tests\workbench\helper-port-drift.json'
    $baseline = Get-Content -LiteralPath $baselinePath -Raw | ConvertFrom-Json
    Assert ($baseline.Mode -ceq 'single-source') 'the baseline does not record single-source mode'
    Assert ($baseline.BaseCommit -ceq $baseCommit) 'the baseline does not record the pre-collapse base commit'
    Assert ($baseline.Evidence -match 'Loose root copies removed') 'the baseline lacks collapse evidence text'
    $reviewed = @($baseline.Pairs)
    Assert ($reviewed.Count -eq $pairs.Count) "the record covers $($reviewed.Count) file(s), the suite verifies $($pairs.Count)"
    $historic = @($baseline.HistoricDrift)
    Assert ($historic.Count -ge 5) 'the pre-collapse drift record is not retained'
    foreach ($entry in $historic) {
        Assert ($entry.File -and $entry.DiffSHA256 -match '^[a-f0-9]{64}$' -and $entry.Hunks -ge 0) "historic drift entry is incomplete: $($entry.File)"
    }
    foreach ($pair in $pairs) {
        $result = @($current | Where-Object { $_.File -ceq $pair })[0]
        $record = @($reviewed | Where-Object { $_.File -ceq $pair })[0]
        Assert ($null -ne $record) "the record does not cover $pair"
        Assert (!$result.RootPresent) "a loose root copy exists for $pair; the single source is $($result.SourcePath)"
        Assert ($result.SourceSHA256 -match '^[a-f0-9]{64}$') "the single source is missing: $($result.SourcePath)"
        Assert ($record.SourcePath -ceq $result.SourcePath) "the recorded source path differs for $pair"
        Assert ($record.SourceSHA256 -ceq $result.SourceSHA256) "the single source changed for $pair; update the record with -EmitBaseline after review"
        Assert ([int]$record.SourceBytes -eq $result.SourceBytes -and [int]$record.SourceLines -eq $result.SourceLines) "the recorded size differs for $pair"
        Assert ($record.RemovedRootSHA256 -match '^[a-f0-9]{64}$') "the removed root evidence is missing for $pair"
        Write-Host ("PASS: {0} has one source at {1} ({2} bytes, {3} lines, sha256 {4}); root removed." -f `
            $pair, $result.SourcePath, $result.SourceBytes, $result.SourceLines, $result.SourceSHA256.Substring(0, 16))
        $checks++
    }

    # Guard case (Agent 4): a loose copy of a tracked helper placed at the repository root must be
    # seen by the same lookup the loop above uses. The probe copies one helper to the repo root,
    # confirms the root lookup finds it, and removes it again.
    $probePair = $pairs[0]
    $probeRoot = Join-Path $repoRoot $probePair
    Assert (!(Test-Path -LiteralPath $probeRoot -PathType Leaf)) "a loose root copy exists for $probePair"
    try {
        Copy-Item -LiteralPath (Join-Path $repoRoot ('src\DqixDesktop\' + $probePair)) -Destination $probeRoot -Force
        Assert (Test-Path -LiteralPath (Join-Path $repoRoot $probePair) -PathType Leaf) 'a loose repo-root copy is not detected at the repo root'
        # Run this suite again in a child process while the loose copy exists: it must exit non-zero.
        $probeOut = Join-Path $temp 'loose-root-probe.out'
        $probeErr = Join-Path $temp 'loose-root-probe.err'
        $probeArguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $PSCommandPath + '"'
        $child = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList $probeArguments -WorkingDirectory $repoRoot -RedirectStandardOutput $probeOut -RedirectStandardError $probeErr -NoNewWindow -Wait -PassThru
        Assert ($child.ExitCode -ne 0) 'a loose repo-root copy passed the helper drift check'
    }
    finally { if (Test-Path -LiteralPath $probeRoot) { Remove-Item -LiteralPath $probeRoot -Force } }

    Write-Host ("PASS: {0} helper file(s) verified as single-source; {1} check(s). Record generated {2}." -f $pairs.Count, $checks, $baseline.Generated)
}
finally {
    Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue
}
