<# .SYNOPSIS
Real-ROM preview-completion proof for the 13,605 non-gap ledger rows with preview=no.

.DESCRIPTION
Runs DqixPreviewCompletionProbe over all selected rows: reads each row from the pinned
inventory/ROM/workspace, calls production readers/renderers (text, MES, NAT string, BCFG,
strict texture-member pairing, tdata, game font, NDS banner, package listing, native NSBMD
geometry render for models), verifies every pass artifact and writes a supplemental preview
manifest with one row per selected occurrence. Rows without a product preview surface keep a
named reason. No ROM-derived asset is written into the repository.

Needs Windows PowerShell -STA and the pinned inventory, ledger, canonical preview manifest,
ROM and workspace.
#>
[CmdletBinding()]
param(
    [string]$Inventory = 'C:/Users/johnn/Desktop/v1-acceptance/a2-reconciliation-2026-12-15/inv-run1/universal-inventory.json',
    [string]$Workspace = 'C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f',
    [string]$Rom = 'C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds',
    [string]$LedgerPath = '',
    [string]$CanonicalPreviewPath = '',
    [string]$OutCsv = '',
    [int]$Workers = 4,
    [string]$RunId = 'agent2-preview-completion-2026-12-25'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this proof script with Windows PowerShell -STA.' }
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($CanonicalPreviewPath)) { $CanonicalPreviewPath = Join-Path $Workbench 'manifests\agent2-preview-manifest.csv' }
if ([string]::IsNullOrWhiteSpace($OutCsv)) { $OutCsv = Join-Path $Workbench 'manifests\agent2-preview-completion-2026-12-25.csv' }
foreach ($path in @($Inventory, $LedgerPath, $CanonicalPreviewPath, $Rom)) { if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw ('Required input is missing: ' + $path) } }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw ('Prepared workspace is missing: ' + $Workspace) }
if (-not $env:DQIX_COMPILE_CACHE) { $env:DQIX_COMPILE_CACHE = Join-Path $env:TEMP 'dqix-agent2-compile-cache' }
$extras = @(
    'src/DqixDesktop/Shell/DqixThemedSplit.cs',
    'src/DqixDesktop/Shell/AllFilesPage.cs',
    'DqixCensusRules.cs',
    'DqixUniversalInventory.cs',
    'tests/coverage/DqixPreviewCompletionProbe.cs'
)
Push-Location $RepoRoot
try {
    $DqixCompileExtras = $extras
    . (Join-Path $RepoRoot 'scripts\CompileAll2.ps1')
} finally { Pop-Location }
$codeCommit = (git -C $RepoRoot rev-parse HEAD).Trim()
$tempRoot = Join-Path $env:TEMP ('dqix-preview-completion-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($tempRoot)
try {
    $summary = [Dqix.Agent2.DqixPreviewCompletionProbe]::Run(
        [IO.Path]::GetFullPath($Inventory), [IO.Path]::GetFullPath($LedgerPath),
        [IO.Path]::GetFullPath($CanonicalPreviewPath), [IO.Path]::GetFullPath($Workspace),
        [IO.Path]::GetFullPath($Rom), [IO.Path]::GetFullPath($OutCsv), [IO.Path]::GetFullPath($tempRoot),
        $codeCommit, $RunId, $Workers)
    Write-Output $OutCsv
    Write-Output $summary
} finally {
    try { if (Test-Path -LiteralPath $tempRoot) { Remove-Item -LiteralPath $tempRoot -Recurse -Force } } catch { }
}
