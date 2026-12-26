<# .SYNOPSIS
Verifies the UNPACKED workspace file count from source evidence (inventory rows, manifest or
preparation record), not from the directory output it checks.
.DESCRIPTION
Computes the expected unpacked file set from one source-evidence input and compares it with
the files on disk. The failure message names the evidence source and the missing or extra
paths. A different valid workspace with its own matching evidence passes; an incomplete
workspace fails. Read-only.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$InventoryPath = '',
    [string]$ManifestPath = '',
    [string]$PreparationRecordPath = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$workspaceRoot = (Resolve-Path -LiteralPath $Workspace).Path
$unpacked = Join-Path $workspaceRoot 'UNPACKED'
if (!(Test-Path -LiteralPath $unpacked -PathType Container)) {
    if ((Split-Path -Leaf $workspaceRoot) -ieq 'UNPACKED') { $unpacked = $workspaceRoot }
    else { throw ('UNPACKED folder not found under workspace: ' + $workspaceRoot) }
}
$sources = @([bool]$InventoryPath, [bool]$ManifestPath, [bool]$PreparationRecordPath) | Where-Object { $_ }
if (@($sources).Count -ne 1) { throw 'Provide exactly one evidence source: -InventoryPath, -ManifestPath or -PreparationRecordPath.' }
$expected = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$evidence = ''
if ($InventoryPath.Length -gt 0) {
    $invFull = (Resolve-Path -LiteralPath $InventoryPath).Path
    $inv = Get-Content -LiteralPath $invFull -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($entry in $inv.Entries) {
        $avail = [string]$entry.ExtractionAvailability
        $wsPath = [string]$entry.WorkspacePath
        if ($wsPath.Length -eq 0) { continue }
        if ($avail.Length -gt 0 -and $avail -ne 'workspace') { continue }
        $norm = $wsPath.Replace('\', '/').TrimStart('./')
        if ($norm.StartsWith('UNPACKED/', [StringComparison]::OrdinalIgnoreCase)) { $norm = $norm.Substring(9) }
        if ($norm.Length -gt 0) { [void]$expected.Add($norm) }
    }
    $evidence = 'inventory ' + $invFull + ' (ExtractionAvailability=workspace / WorkspacePath rows, ' + $expected.Count + ' unique paths)'
} elseif ($ManifestPath.Length -gt 0) {
    $manFull = (Resolve-Path -LiteralPath $ManifestPath).Path
    $rows = @(Import-Csv -LiteralPath $manFull)
    if ($rows.Count -eq 0) { throw ('Manifest has no rows: ' + $manFull) }
    $cols = @($rows[0].PSObject.Properties.Name)
    $pathCol = @('workspace_path','relative_path','unpacked_path','path') | Where-Object { $cols -contains $_ } | Select-Object -First 1
    if ($pathCol.Length -eq 0) { throw ('Manifest needs a workspace path column: ' + $manFull) }
    foreach ($row in $rows) {
        $status = [string]$row.status
        if ($status -and @('refused','fail','failed') -contains $status.ToLowerInvariant()) { continue }
        $norm = ([string]$row.$pathCol).Replace('\', '/').TrimStart('./')
        if ($norm.StartsWith('UNPACKED/', [StringComparison]::OrdinalIgnoreCase)) { $norm = $norm.Substring(9) }
        if ($norm.Length -gt 0) { [void]$expected.Add($norm) }
    }
    $evidence = 'manifest ' + $manFull + ' (column ' + $pathCol + ', ' + $expected.Count + ' unique paths)'
} else {
    $prepFull = (Resolve-Path -LiteralPath $PreparationRecordPath).Path
    $prep = Get-Content -LiteralPath $prepFull -Raw -Encoding UTF8 | ConvertFrom-Json
    $list = $null
    foreach ($name in @('Files','WorkspaceFiles','UnpackedFiles','FilesInWorkspaceUnpacked','Paths')) {
        if ($prep.PSObject.Properties.Name -contains $name -and $null -ne $prep.$name) { $list = @($prep.$name); break }
    }
    if ($null -eq $list) { throw ('Preparation record has no file list property: ' + $prepFull) }
    foreach ($item in $list) {
        if ($item -is [string]) { $text = [string]$item }
        else {
            $text = [string]$item.path
            if ($text.Length -eq 0) { $text = [string]$item.workspace_path }
        }
        $norm = $text.Replace('\', '/').TrimStart('./')
        if ($norm.StartsWith('UNPACKED/', [StringComparison]::OrdinalIgnoreCase)) { $norm = $norm.Substring(9) }
        if ($norm.Length -gt 0) { [void]$expected.Add($norm) }
    }
    $evidence = 'preparation record ' + $prepFull + ' (' + $expected.Count + ' unique paths)'
}
if ($expected.Count -eq 0) { throw ('Source evidence named no workspace files: ' + $evidence) }
$actual = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($file in [IO.Directory]::GetFiles($unpacked, '*', [IO.SearchOption]::AllDirectories)) {
    $rel = $file.Substring($unpacked.Length).TrimStart('\', '/').Replace('\', '/')
    if ($rel -match '(^|/)\.svn(/|$)') { continue }
    [void]$actual.Add($rel)
}
$missing = @($expected | Where-Object { !$actual.Contains($_) } | Sort-Object)
$extra = @($actual | Where-Object { !$expected.Contains($_) } | Sort-Object)
if ($actual.Count -ne $expected.Count -or $missing.Count -gt 0 -or $extra.Count -gt 0) {
    $detail = 'expected=' + $expected.Count + ' actual=' + $actual.Count + ' missing=' + $missing.Count + ' extra=' + $extra.Count + '; evidence=' + $evidence
    if ($missing.Count -gt 0) { $detail = $detail + '; first_missing=' + (($missing | Select-Object -First 3) -join ',') }
    if ($extra.Count -gt 0) { $detail = $detail + '; first_extra=' + (($extra | Select-Object -First 3) -join ',') }
    throw ('FAIL unpacked file count/set mismatch: ' + $detail)
}
Write-Host ('PASS unpacked file count=' + $actual.Count + '; evidence=' + $evidence)
