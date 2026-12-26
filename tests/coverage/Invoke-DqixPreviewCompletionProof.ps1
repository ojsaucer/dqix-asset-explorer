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
    [string]$PriorCompletionPath = '',
    [string]$OutCsv = '',
    [int]$Workers = 4,
    [string]$RunId = 'agent2-preview-completion-2026-12-25',
    [string]$OutputRoot = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this proof script with Windows PowerShell -STA.' }
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($CanonicalPreviewPath)) { $CanonicalPreviewPath = Join-Path $Workbench 'manifests\agent2-preview-manifest.csv' }
if ([string]::IsNullOrWhiteSpace($PriorCompletionPath)) { $PriorCompletionPath = Join-Path $Workbench 'manifests/agent2-preview-completion-2026-12-25.csv' }
if ([string]::IsNullOrWhiteSpace($OutCsv)) { $OutCsv = Join-Path $Workbench 'manifests\agent2-preview-completion-2026-12-25.csv' }
foreach ($path in @($Inventory, $LedgerPath, $CanonicalPreviewPath, $PriorCompletionPath, $Rom)) { if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw ('Required input is missing: ' + $path) } }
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
# The probe selects the 13,605 non-gap preview=no rows of the pre-supplement ledger. A committed
# ledger that already includes a supplement has fewer preview=no rows, so rebuild that selection
# from the prior completion manifest in a temporary snapshot instead of changing the guard.
$ledgerRows = @(Import-Csv -LiteralPath $LedgerPath)
$selectedCount = @($ledgerRows | Where-Object { $_.non_gap -eq '1' -and $_.preview -eq 'no' }).Count
$tempLedger = $null
if ($selectedCount -ne 13605) {
    $canonicalIds = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($cr in (Import-Csv -LiteralPath $PriorCompletionPath)) { [void]$canonicalIds.Add([string]$cr.resource_id) }
    if ($canonicalIds.Count -ne 13605) { throw ('Prior preview-completion manifest has ' + $canonicalIds.Count + ' rows, expected 13605.') }
    foreach ($lr in $ledgerRows) { if ($canonicalIds.Contains([string]$lr.resource_id)) { $lr.preview = 'no' } }
    $tempLedger = Join-Path $env:TEMP ('dqix-pre-supplement-ledger-' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.csv')
    $ledgerRows | Export-Csv -LiteralPath $tempLedger -NoTypeInformation -Encoding UTF8
    Write-Output ('Pre-supplement ledger snapshot: ' + $selectedCount + ' -> ' + $canonicalIds.Count + ' preview=no non-gap rows in ' + $tempLedger)
    $LedgerPath = $tempLedger
}
$codeCommit = (git -C $RepoRoot rev-parse HEAD).Trim()
$outputRootArg = ''
if (-not [string]::IsNullOrWhiteSpace($OutputRoot)) {
    $outputRootFull = [IO.Path]::GetFullPath($OutputRoot)
    $repoFull = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if ($outputRootFull.StartsWith($repoFull, [StringComparison]::OrdinalIgnoreCase)) { throw 'OutputRoot must be outside the repository; no ROM-derived asset is written into the repository.' }
    $outputRootArg = $outputRootFull
}
$tempRoot = Join-Path $env:TEMP ('dqix-preview-completion-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($tempRoot)
try {
    $summary = [Dqix.Agent2.DqixPreviewCompletionProbe]::Run(
        [IO.Path]::GetFullPath($Inventory), [IO.Path]::GetFullPath($LedgerPath),
        [IO.Path]::GetFullPath($CanonicalPreviewPath), [IO.Path]::GetFullPath($Workspace),
        [IO.Path]::GetFullPath($Rom), [IO.Path]::GetFullPath($OutCsv), [IO.Path]::GetFullPath($tempRoot),
        $codeCommit, $RunId, $Workers, $outputRootArg)
    Write-Output $OutCsv
    Write-Output $summary
} finally {
    try { if (Test-Path -LiteralPath $tempRoot) { Remove-Item -LiteralPath $tempRoot -Recurse -Force } } catch { }
    if ($tempLedger) { try { if (Test-Path -LiteralPath $tempLedger) { Remove-Item -LiteralPath $tempLedger -Force } } catch { } }
}
