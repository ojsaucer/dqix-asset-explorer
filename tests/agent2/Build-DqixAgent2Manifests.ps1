<#
.SYNOPSIS
Builds the Agent 2 preview and converted-export manifests for the canonical ledger.
.DESCRIPTION
Combines the real-ROM Agent 2 coverage probe CSV files with the committed verified export
manifests and writes one row per canonical inventory occurrence. Rows without per-row
evidence get a named refusal. Reads only; no ROM asset is stored in the repository.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Inventory,
    [Parameter(Mandatory = $true)][string]$ProbeDir,
    [string]$WorkspaceFilesCsv = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\TEXTURE_2D\files.csv'),
    [string]$OutDir = '',
    [string]$CodeCommit = '',
    [string]$RunId = 'agent2-real-rom-2026-12-18'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $repo 'docs\workbench\manifests' }
if ([string]::IsNullOrWhiteSpace($CodeCommit)) {
    $CodeCommit = (git -C $repo rev-parse HEAD).Trim()
}
$previewPath = Join-Path $OutDir 'agent2-preview-manifest.csv'
$exportPath = Join-Path $OutDir 'agent2-converted-export-manifest.csv'
if (-not $env:DQIX_COMPILE_CACHE) { $env:DQIX_COMPILE_CACHE = Join-Path $env:TEMP 'dqix-agent2-compile-cache' }
$extras = @(
    'src/DqixDesktop/Shell/DqixThemedSplit.cs',
    'src/DqixDesktop/Shell/AllFilesPage.cs',
    'DqixCensusRules.cs',
    'DqixUniversalInventory.cs',
    'tests/agent2/Build-DqixAgent2Manifests.cs'
)
Push-Location $repo
try {
    $DqixCompileExtras = $extras
    . (Join-Path $repo 'scripts\CompileAll2.ps1')
} finally { Pop-Location }
$summary = [Dqix.Agent2.DqixAgent2ManifestBuilder]::Build(
    [IO.Path]::GetFullPath($Inventory),
    [IO.Path]::GetFullPath($ProbeDir),
    [IO.Path]::GetFullPath($WorkspaceFilesCsv),
    $repo,
    [IO.Path]::GetFullPath($previewPath),
    [IO.Path]::GetFullPath($exportPath),
    $CodeCommit,
    $RunId)
Write-Output $previewPath
Write-Output $exportPath
Write-Output $summary
