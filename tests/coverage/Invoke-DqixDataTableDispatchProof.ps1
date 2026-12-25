<# .SYNOPSIS
Real-ROM proof that the shared All Files export dispatch reaches every data-table NAT row.

.DESCRIPTION
Runs ResolveExportRoute and ExportConvertedRow for all 303 data-table NAT inventory rows
from the pinned ROM/workspace. The 289 proved layouts must pass through the shared dispatch
and write table.csv/table.json/provenance.json; the 14 unproved layouts must be refused with
the exact measured reason recorded in export-data-table-common-format-manifest-2026-12-23.tsv.
Writes a per-row dispatch manifest and proof summary TSV. No ROM-derived asset is kept.
#>
[CmdletBinding()]
param(
    [string]$Inventory = 'C:/Users/johnn/Desktop/v1-acceptance/a2-reconciliation-2026-12-15/inv-run1/universal-inventory.json',
    [string]$Workspace = 'C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f',
    [string]$Rom = 'C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds',
    [string]$BaselineManifest = '',
    [string]$Ledger = '',
    [string]$ManifestPath = '',
    [string]$ProofPath = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($BaselineManifest)) { $BaselineManifest = Join-Path $Workbench 'export-data-table-common-format-manifest-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($Ledger)) { $Ledger = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($ManifestPath)) { $ManifestPath = Join-Path $Workbench 'export-data-table-dispatch-manifest-2026-12-25.tsv' }
if ([string]::IsNullOrWhiteSpace($ProofPath)) { $ProofPath = Join-Path $Workbench 'export-data-table-dispatch-proof-2026-12-25.tsv' }
foreach ($p in @($Inventory, $Rom, $BaselineManifest, $Ledger)) { if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw ('Required input is missing: ' + $p) } }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw ('Prepared workspace is missing: ' + $Workspace) }
if ($null -eq ('DqixCovGapExports' -as [type]) -or $null -eq ('DqixAllFilesStore' -as [type])) {
    Push-Location $RepoRoot
    try { . (Join-Path $RepoRoot 'scripts\CompileAll2.ps1') } finally { Pop-Location }
}
Add-Type -AssemblyName Microsoft.VisualBasic
function Get-BytesSha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-FileSha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create(); $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Clean([object]$Value) {
    if ($null -eq $Value) { return '' }
    return ([string]$Value).Replace("`t", ' ').Replace("`r", ' ').Replace("`n", ' ').Trim()
}
function Write-Tsv([string]$Path, [string[]]$Header, [System.Collections.Generic.List[string[]]]$Rows) {
    $text = New-Object System.Text.StringBuilder; [void]$text.AppendLine(($Header -join "`t"))
    foreach ($row in $Rows) {
        $cells = New-Object string[] $Header.Count
        for ($i = 0; $i -lt $Header.Count; $i++) { $cells[$i] = if ($i -lt $row.Length) { Clean $row[$i] } else { '' } }
        [void]$text.AppendLine(($cells -join "`t"))
    }
    [IO.File]::WriteAllText($Path, $text.ToString(), (New-Object System.Text.UTF8Encoding($false)))
}
$baseline = @{}
foreach ($r in (Import-Csv -LiteralPath $BaselineManifest -Delimiter "`t")) { $baseline[[string]$r.resource_id] = $r }
$ledgerStatus = @{}
foreach ($lr in (Import-Csv -LiteralPath $Ledger)) {
    if ([string]$lr.family -eq 'data-table' -and [string]$lr.format -eq 'NAT') { $ledgerStatus[[string]$lr.resource_id] = [string]$lr.converted_export_common_format }
}
$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$rows = @($inv.Entries | Where-Object { $_.ResourceCategory -eq 'data-table' -and $_.DetectedFormat -eq 'NAT' } | Sort-Object OriginalPath)
if ($rows.Count -ne 303) { throw ('expected 303 data-table NAT rows, got ' + $rows.Count) }
$session = [DqixResourceAccess]::Open($Rom)
$stage = Join-Path $env:TEMP ('dqix-datatable-dispatch-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$outRoot = Join-Path $stage 'out'; [void][IO.Directory]::CreateDirectory($stage); [void][IO.Directory]::CreateDirectory($outRoot)
$rowsOut = New-Object 'System.Collections.Generic.List[string[]]'
$passCount = 0; $refuseCount = 0; $bad = 0
try {
    $i = 0
    foreach ($entry in $rows) {
        $i++
        $rid = [string]$entry.ResourceId; $path = [string]$entry.OriginalPath; $fam = [string]$entry.ResourceCategory; $fmt = [string]$entry.DetectedFormat
        $file = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $entry, $Workspace, $stage)
        try { $bytes = [IO.File]::ReadAllBytes($file) } finally { try { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue } catch { } }
        if ($bytes.Length -ne [int64]$entry.Size -or (Get-BytesSha256 $bytes) -ne ([string]$entry.SHA256).ToLowerInvariant()) { throw ('materialized bytes mismatch for ' + $rid) }
        $route = [DqixCovGapExports]::ResolveExportRoute($fam, $fmt, [string]$entry.OriginalFilename, $path)
        $dest = Join-Path $outRoot ([string]$i + '-' + ($rid -replace '[^A-Za-z0-9]', '_'))
        $result = [DqixCovGapExports]::ExportConvertedRow($rid, $path, $fam, $fmt, [string]$entry.OriginalFilename, $bytes, $null, $dest, [Threading.CancellationToken]::None)
        $base = $baseline[$rid]
        if (!$ledgerStatus.ContainsKey($rid)) { throw ('ledger row missing for ' + $rid) }
        if ($ledgerStatus[$rid] -eq 'yes') { $expectedStatus = 'pass' } elseif ($ledgerStatus[$rid] -eq 'no') { $expectedStatus = 'refused' } else { throw ('unexpected ledger status for ' + $rid + ': ' + $ledgerStatus[$rid]) }
        if ($expectedStatus -eq 'refused' -and $null -eq $base) { throw ('baseline refusal row missing for ' + $rid) }
        $status = [string]$result.Status
        $ok = $false; $reason = ''; $sha = ''; $files = ''
        if ($expectedStatus -eq 'pass') {
            if (!$route.Supported -or $route.Converter -ne 'nat-table' -or $status -ne 'pass') { $reason = 'dispatch refused a proved NAT row: route=' + $route.Reason + '; ' + $result.Message }
            else {
                $csvPath = Join-Path $dest 'table.csv'; $jsonPath = Join-Path $dest 'table.json'; $provPath = Join-Path $dest 'provenance.json'
                if (!(Test-Path -LiteralPath $csvPath -PathType Leaf) -or !(Test-Path -LiteralPath $jsonPath -PathType Leaf) -or !(Test-Path -LiteralPath $provPath -PathType Leaf)) { $reason = 'dispatch wrote no CSV/JSON/provenance' }
                else {
                    $json = [IO.File]::ReadAllText($jsonPath)
                    if (!$json.Contains('"Rows"') -or !$json.Contains('"Schema"')) { $reason = 'dispatch JSON lacks schema/rows' }
                    else { $ok = $true; $sha = Get-FileSha256 $jsonPath; $files = $dest; $passCount++ }
                }
            }
        } else {
            $expectedPrefix = 'NAT data table refused: '
            $got = [string]$result.Message
            $expectedFull = $expectedPrefix + ([string]$base.reason)
            if ($status -eq 'refused' -and $route.Supported -and $route.Converter -eq 'nat-table' -and $got -ceq $expectedFull) { $ok = $true; $refuseCount++; $reason = $got }
            else { $reason = 'dispatch refusal differs: status=' + $status + ' route=' + $route.Reason + ' got=' + $got + ' expected=' + $expectedFull }
        }
        if (!$ok) { $bad++ }
        $baseReason = if ($null -ne $base) { [string]$base.reason } else { '' }
        $rowsOut.Add([string[]]@($rid, $path, $fam, $fmt, [string]$route.Supported, [string]$route.Converter, $status, [string]$result.Message, $ok, $expectedStatus, $baseReason, $sha, $files))
        if (($i % 50) -eq 0 -or $i -eq $rows.Count) { Write-Host ('data-table dispatch progress ' + $i + '/' + $rows.Count + ' pass=' + $passCount + ' refused=' + $refuseCount + ' bad=' + $bad) }
    }
} finally { $session.Dispose(); try { if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force } } catch { } }
if ($bad -ne 0 -or $passCount -ne 289 -or $refuseCount -ne 14) { throw ('dispatch proof failed: pass=' + $passCount + ' refused=' + $refuseCount + ' bad=' + $bad) }
Write-Tsv $ManifestPath @('resource_id','original_path','family','format','route_supported','route_converter','dispatch_status','dispatch_message','ok','expected_status','baseline_reason','json_sha256','output_folder') $rowsOut
$proof = New-Object 'System.Collections.Generic.List[string[]]'
$proof.Add([string[]]@('data-table', 'NAT', '303', '289', '14', '0', 'ResolveExportRoute + ExportConvertedRow passed all 289 proved rows with table.csv/table.json/provenance.json and refused all 14 unproved rows with exact baseline reasons'))
Write-Tsv $ProofPath @('family','format','rows','pass','refused','bad','note') $proof
Write-Host ('PASS data-table dispatch proof rows=303 pass=289 refused=14 manifest=' + $ManifestPath)
