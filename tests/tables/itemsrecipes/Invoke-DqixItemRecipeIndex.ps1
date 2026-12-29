# Read-only item, recipe, recipe-book, shop and equipment-stat regression test for Dragon Quest IX (USA).
# It opens the retail ROM read-only at the fixed container offsets, decodes the GPC2 members itself,
# asserts the fields verified in docs/specs/item-recipes-verified-2026-12-29.md, and checks the
# committed numeric index at data/items-recipes/item-recipes-index.json. Use -WriteIndex to regenerate
# that index; no ROM text is written to it.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Out = (Join-Path $env:TEMP 'a4-items-recipes'),
    [string]$Index = '',
    [switch]$WriteIndex
)
$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if ([string]::IsNullOrEmpty($Index)) { $Index = Join-Path $repoRoot 'data\items-recipes\item-recipes-index.json' }
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$outPath = (Resolve-Path -LiteralPath $Out).Path
if ($WriteIndex) {
    $indexPath = [System.IO.Path]::GetFullPath($Index)
} else {
    $indexPath = (Resolve-Path -LiteralPath $Index).Path
}
Add-Type -Path (Join-Path $PSScriptRoot 'DqixItemRecipeIndex.cs') -ReferencedAssemblies @('System.Core') -ErrorAction Stop
$romPath = (Resolve-Path -LiteralPath $Rom).Path
[void][DqixItemRecipeIndex]::Run($romPath, $outPath, $indexPath, [bool]$WriteIndex)
Write-Host ('checks: ' + (Join-Path $outPath 'checks.txt'))
Write-Host ('summary: ' + (Join-Path $outPath 'summary.txt'))
