<#
.SYNOPSIS
Validates the Agent 2 preview and converted-export manifests against the canonical inventory.
.DESCRIPTION
Checks one row per inventory occurrence, the README columns, SHA-256 equality, unique
ResourceId values, status values, named reasons for refusals/failures, and the pinned
inventory SHA-256. Read-only; exits non-zero on any mismatch.
#>
[CmdletBinding()]
param(
    [string]$Inventory = (Join-Path $env:TEMP 'v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'),
    [string]$ManifestDir = '',
    [string]$InventorySha = '8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if ([string]::IsNullOrWhiteSpace($ManifestDir)) { $ManifestDir = Join-Path $repo 'docs\workbench\manifests' }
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
$summary = [Dqix.Agent2.DqixAgent2ManifestBuilder]::Validate(
    [IO.Path]::GetFullPath($Inventory),
    [IO.Path]::GetFullPath($ManifestDir),
    $InventorySha)
Write-Output $summary
