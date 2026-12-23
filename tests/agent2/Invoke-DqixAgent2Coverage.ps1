<#
.SYNOPSIS
Runs the Agent 2 real-ROM preview/export coverage probe for one or more families.
.DESCRIPTION
Compiles the production helpers and DqixAgent2CoverageProbe.cs, reads the canonical
universal inventory and real ROM read-only, runs production readers/panels, verifies
every output, and writes a per-occurrence CSV plus a summary JSON under -OutDir.
No ROM asset is stored in the repository.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Inventory,
    [Parameter(Mandatory = $true)][string]$Rom,
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$TempRoot = (Join-Path $env:TEMP 'dqix-agent2-coverage'),
    [string[]]$Families = @('data-table', 'effect-table', 'screen-layer', 'sound-defines', 'script-dat', 'unknown-bats', 'loose-bin', 'texture-member-bcfg'),
    [int]$Start = 0,
    [int]$Limit = 0,
    [string]$Tag = 'run',
    [switch]$NoExport
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not $env:DQIX_COMPILE_CACHE) { $env:DQIX_COMPILE_CACHE = Join-Path $env:TEMP 'dqix-agent2-compile-cache' }
$extras = @(
    'src/DqixDesktop/Shell/DqixThemedSplit.cs',
    'src/DqixDesktop/Shell/AllFilesPage.cs',
    'DqixCensusRules.cs',
    'DqixUniversalInventory.cs',
    'tests/agent2/DqixAgent2CoverageProbe.cs'
)
Push-Location $repo
try {
    $DqixCompileExtras = $extras
    . (Join-Path $repo 'scripts\CompileAll2.ps1')
} finally { Pop-Location }
$outDir = [IO.Path]::GetFullPath($OutDir)
[void][IO.Directory]::CreateDirectory($outDir)
$tempRoot = [IO.Path]::GetFullPath($TempRoot)
[void][IO.Directory]::CreateDirectory($tempRoot)
$csv = Join-Path $outDir ('agent2-' + $Tag + '.csv')
$summary = [Dqix.Agent2.DqixAgent2CoverageProbe]::Run(
    [IO.Path]::GetFullPath($Inventory),
    [IO.Path]::GetFullPath($Rom),
    $csv,
    $tempRoot,
    ($Families -join ','),
    $Start,
    $Limit,
    (-not $NoExport))
Write-Output $csv
Write-Output $summary
