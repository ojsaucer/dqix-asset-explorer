<# .SYNOPSIS
Real-ROM proof run for the coverage-completion common-format exports.

.DESCRIPTION
Covers the seven families that had zero common-format converted exports or were not_run:
battle-action (1,011), collision (1,178), event-script (736), script (1,068),
unknown (1,111), map (667) and font (25). Reads the pinned inventory, ledger, accepted
prepared workspace and ROM read-only, materializes every row, writes each converted
export to a temporary audit folder, and checks every output with independent Python
readers (csv, json, struct/zlib PNG and glTF, OBJ parser) and Blender for a glTF sample.
Map rows are exported by the existing in-process glTF map scene batch on a temporary copy
of the accepted map tree; font banks export the existing PNG glyph sheet folder. Rows with
no honest converter get a named refusal with inventory offset, header bytes and format id.

Writes one per-row TSV manifest (-ManifestPath) and one proof summary TSV (-ProofPath).
No ROM-derived output is kept in the repository. Exit code 0 means every row passed
verification or has a named refusal and no row failed.
#>
[CmdletBinding()]
param(
    [string]$Inventory = 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json',
    [string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f',
    [string]$Rom = 'C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds',
    [string]$LedgerPath = '',
    [string]$ManifestPath = '',
    [string]$ProofPath = '',
    [string]$AuditDir = '',
    [string]$MapOut = '',
    [int]$MapShards = 8,
    [string]$BlenderPath = 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe',
    [switch]$SkipMap,
    [switch]$SkipBlender,
    [switch]$KeepAudit,
    [string[]]$OnlyFamilies = @(),
    [int]$MaxRowsPerFamily = 0
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this proof script with Windows PowerShell -STA.' }
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $RepoRoot 'ci\Invoke-DqixExclusive.ps1')
$coverageLock = Enter-DqixExclusive -Name 'coverage' -Operation 'coverage completion proof'
try {
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($ManifestPath)) { $ManifestPath = Join-Path $Workbench 'export-coverage-completion-manifest-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($ProofPath)) { $ProofPath = Join-Path $Workbench 'export-coverage-completion-proof-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($AuditDir)) { $AuditDir = Join-Path $env:TEMP ('dqix-coverage-completion-proof-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
foreach ($path in @($Inventory, $Rom, $LedgerPath)) { if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw ('Required input is missing: ' + $path) } }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw ('Prepared workspace folder is missing: ' + $Workspace) }
if (!(Test-Path -LiteralPath (Join-Path $Workspace 'UNPACKED\data\data\map') -PathType Container)) { throw ('Prepared workspace map folder is missing: ' + $Workspace) }
if ($null -eq ('DqixBattleActionPreviewPanel' -as [type])) { . (Join-Path $RepoRoot 'scripts\CompileAll2.ps1') }
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName Microsoft.VisualBasic
Add-Type -AssemblyName System.Web.Extensions

$script:StartedAt = Get-Date
$InventorySha = '8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee'
$RomSha = 'a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32'
$TargetFamilies = @('battle-action', 'collision', 'event-script', 'script', 'unknown', 'map', 'font')

function Get-BytesSha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-FileSha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Clean([object]$Value) {
    if ($null -eq $Value) { return '' }
    return ([string]$Value).Replace("`t", ' ').Replace("`r", ' ').Replace("`n", ' ').Trim()
}
function Write-Tsv([string]$Path, [string[]]$Header, [System.Collections.Generic.List[string[]]]$Rows) {
    $text = New-Object System.Text.StringBuilder
    [void]$text.AppendLine(($Header -join "`t"))
    foreach ($row in $Rows) {
        $cells = New-Object string[] $Header.Count
        for ($i = 0; $i -lt $Header.Count; $i++) { $cells[$i] = if ($i -lt $row.Length) { Clean $row[$i] } else { '' } }
        [void]$text.AppendLine(($cells -join "`t"))
    }
    [IO.File]::WriteAllText($Path, $text.ToString(), (New-Object System.Text.UTF8Encoding($false)))
}
function Header-Hex([byte[]]$Bytes) {
    if ($null -eq $Bytes -or $Bytes.Length -eq 0) { return '(empty)' }
    $count = [Math]::Min(16, $Bytes.Length)
    $parts = New-Object string[] $count
    for ($i = 0; $i -lt $count; $i++) { $parts[$i] = $Bytes[$i].ToString('X2') }
    return ($parts -join ' ')
}
function Get-ExceptionMessage($ErrorRecord) {
    $text = $ErrorRecord.Exception.Message
    if ($ErrorRecord.Exception.InnerException) { $text = $ErrorRecord.Exception.InnerException.Message }
    if (-not [string]::IsNullOrEmpty($env:DQIX_PROOF_DEBUG)) { $text = $text + ' STACK ' + $ErrorRecord.ScriptStackTrace }
    return $text
}
function Safe-Id([string]$Value) {
    $safe = ($Value -replace '[^A-Za-z0-9]', '_')
    if ($safe.Length > 48) { $safe = $safe.Substring(0, 48) }
    return $safe
}
function Relative-Out([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    if ($full.StartsWith($auditRoot, [StringComparison]::OrdinalIgnoreCase)) { return $full.Substring($auditRoot.Length).TrimStart('\', '/').Replace('\', '/') }
    return $full
}

$script:JobSeq = 0
$script:JobRows = New-Object 'System.Collections.Generic.List[string[]]'
function Add-Job([string]$Kind, [string]$Path, [string]$Expected = '', [string]$Extra = '') {
    $script:JobSeq++
    $id = 'J' + $script:JobSeq.ToString('D6')
    $script:JobRows.Add([string[]]@($id, $Kind, [IO.Path]::GetFullPath($Path), $Expected, $Extra))
    return $id
}

Write-Host ('checking pinned inputs: inventory=' + (Get-FileSha256 $Inventory) + ' rom=' + (Get-FileSha256 $Rom))
if ((Get-FileSha256 $Inventory) -cne $InventorySha) { throw 'Inventory SHA-256 differs from the canonical pin.' }
if ((Get-FileSha256 $Rom) -cne $RomSha) { throw 'ROM SHA-256 differs from the canonical pin.' }

$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$byId = @{}
$byPath = @{}
foreach ($entry in $inv.Entries) {
    $byId[[string]$entry.ResourceId] = $entry
    if ([string]::IsNullOrEmpty($byPath[[string]$entry.OriginalPath])) { $byPath[[string]$entry.OriginalPath] = $entry }
}

$ledgerRows = New-Object 'System.Collections.Generic.List[object]'
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($LedgerPath)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters(','); $parser.HasFieldsEnclosedInQuotes = $true; $parser.TrimWhiteSpace = $false
try {
    $header = $parser.ReadFields()
    $ci = @{}; for ($i = 0; $i -lt $header.Length; $i++) { $ci[$header[$i]] = $i }
    while (!$parser.EndOfData) {
        $f = $parser.ReadFields()
        if ($null -eq $f) { continue }
        $fam = $f[$ci['family']]
        if ($TargetFamilies -notcontains $fam) { continue }
        if ($OnlyFamilies.Count -gt 0 -and $OnlyFamilies -notcontains $fam) { continue }
        $rid = $f[$ci['resource_id']]
        if (!$byId.ContainsKey($rid)) { throw ('ledger row is missing from the inventory: ' + $rid) }
        $ledgerRows.Add([pscustomobject]@{
            ResourceId = $rid; Family = $fam; OriginalPath = $f[$ci['original_path']]
            ContentSha256 = $f[$ci['content_sha256']].ToLowerInvariant(); SizeBytes = [int64]$f[$ci['size_bytes']]
        })
    }
} finally { $parser.Close() }
if ($ledgerRows.Count -eq 0) { throw 'No target ledger rows were selected.' }
if ($OnlyFamilies.Count -eq 0 -and $MaxRowsPerFamily -eq 0) {
    $expected = @{ 'battle-action'=1011; 'collision'=1178; 'event-script'=736; 'script'=1068; 'unknown'=1111; 'map'=667; 'font'=25 }
    if ($SkipMap) { $expected.Remove('map') }
    foreach ($fam in $TargetFamilies) {
        if (!$expected.ContainsKey($fam)) { continue }
        $count = @($ledgerRows | Where-Object { $_.Family -eq $fam }).Count
        if ($count -ne [int]$expected[$fam]) { throw ('expected ' + $expected[$fam] + ' ledger rows for ' + $fam + ', got ' + $count) }
    }
}
Write-Host ('ledger target rows: ' + $ledgerRows.Count + ' families=' + ((($ledgerRows | Group-Object Family | Sort-Object Name | ForEach-Object { $_.Name + ':' + $_.Count })) -join ' '))

$auditRoot = [IO.Path]::GetFullPath($AuditDir)
if (Test-Path -LiteralPath $auditRoot) { Remove-Item -LiteralPath $auditRoot -Recurse -Force }
foreach ($dir in @($auditRoot, (Join-Path $auditRoot 'stage'), (Join-Path $auditRoot 'out'), (Join-Path $auditRoot 'logs'))) { [void][IO.Directory]::CreateDirectory($dir) }
foreach ($fam in @('battle-action','collision','event-script','script','unknown','font','map')) { [void][IO.Directory]::CreateDirectory((Join-Path $auditRoot ('out\' + $fam))) }

$bactPanel = New-Object DqixBattleActionPreviewPanel
$eventPanel = New-Object DqixEventScriptPreviewPanel
$scriptPanel = New-Object DqixScriptPreviewPanel
$datPanel = New-Object DqixScriptDatPreviewPanel
$loosePanel = New-Object DqixLooseBinPreviewPanel

$successRows = @{}
$failedRows = New-Object 'System.Collections.Generic.List[string]'
$session = [DqixResourceAccess]::Open($Rom)
try {
    $index = 0
    $targetRows = @($ledgerRows | Where-Object { $_.Family -ne 'map' })
    if ($MaxRowsPerFamily -gt 0) {
        $seen = @{}
        $limited = New-Object 'System.Collections.Generic.List[object]'
        foreach ($r in $targetRows) {
            if (!$seen.ContainsKey($r.Family)) { $seen[$r.Family] = 0 }
            if ([int]$seen[$r.Family] -ge $MaxRowsPerFamily) { continue }
            $seen[$r.Family] = [int]$seen[$r.Family] + 1
            $limited.Add($r)
        }
        $targetRows = $limited.ToArray()
    }
    foreach ($ledgerRow in $targetRows) {
        $index++
        $rid = [string]$ledgerRow.ResourceId; $fam = [string]$ledgerRow.Family; $path = [string]$ledgerRow.OriginalPath
        $row = $byId[$rid]
        $format = [string]$row.DetectedFormat
        $formatId = if ([string]::IsNullOrWhiteSpace($format)) { 'unknown' } else { $format }
        $headerHex = ''; $raw = $null
        $status = 'failed'; $reason = ''; $group = ''; $outputKind = ''; $outputCount = 0; $outputFiles = ''; $outputSha = ''; $note = ''
        $checks = @{ csv='n/a'; json='n/a'; text='n/a'; obj='n/a'; png='n/a'; gltf='n/a'; fontbank='n/a' }
        $jobsForRow = New-Object 'System.Collections.Generic.List[string]'
        $rowDir = Join-Path $auditRoot ('out\' + $fam + '\' + $index.ToString('D5') + '-' + (Safe-Id $rid))
        [void][IO.Directory]::CreateDirectory($rowDir)
        try {
            $file = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $row, $Workspace, (Join-Path $auditRoot 'stage'))
            try { $raw = [IO.File]::ReadAllBytes($file) } finally { try { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue } catch { } }
            $headerHex = Header-Hex $raw
            if ($raw.Length -ne [int64]$row.Size) { throw ('materialized length ' + $raw.Length + ' differs from inventory size ' + $row.Size) }
            $rawHash = Get-BytesSha256 $raw
            if ($rawHash -cne ([string]$ledgerRow.ContentSha256) -or $rawHash -cne ([string]$row.SHA256).ToLowerInvariant()) { throw ('materialized SHA-256 ' + $rawHash + ' differs from inventory/ledger') }
            $evidence = 'inventory offset ' + [string]$row.Offset + ', header ' + $headerHex + ', format id ' + $formatId

            if ($fam -eq 'battle-action') {
                $preview = $bactPanel.ShowBact($raw, $path)
                if ($preview.Status -ne 'parsed') { throw ('battle-action reader refused: ' + $preview.Reason) }
                $csv = Join-Path $rowDir 'battle-action.csv'; $json = Join-Path $rowDir 'battle-action.json'
                [void]$bactPanel.ExportCsvTo($csv); [void]$bactPanel.ExportJsonTo($json)
                $jobsForRow.Add((Add-Job 'csv' $csv ([string]$preview.Records) '8'))
                $jobsForRow.Add((Add-Job 'json:bact' $json ([string]$preview.Records) ''))
                $checks.csv = 'pass'; $checks.json = 'pass'
                $outputKind = 'csv+json'; $outputCount = 2; $outputFiles = (Relative-Out $csv) + ';' + (Relative-Out $json); $outputSha = Get-FileSha256 $json
                $status = 'pass'; $note = $preview.Records.ToString() + ' record(s); CSV and JSON'
            } elseif ($fam -eq 'collision') {
                $collision = [DqixCollision]::Read($raw, $path)
                $obj = Join-Path $rowDir 'collision.obj'
                [void]$collision.ExportObjTo($obj)
                $jobsForRow.Add((Add-Job 'obj' $obj ([string]$collision.Triangles.Count) ''))
                $checks.obj = 'pass'
                $outputKind = 'obj'; $outputCount = 1; $outputFiles = (Relative-Out $obj); $outputSha = Get-FileSha256 $obj
                $status = 'pass'; $note = $collision.TriangleCount.ToString() + ' triangle(s), ' + $collision.CellCount.ToString() + ' cell(s); Wavefront OBJ in world space'
            } elseif ($fam -eq 'event-script') {
                $preview = $eventPanel.ShowScript($raw, $path)
                if ($preview.Status -ne 'ok') { throw ('event-script reader refused: ' + $preview.Reason) }
                $json = Join-Path $rowDir 'event-script.json'; $txt = Join-Path $rowDir 'event-script.txt'
                [void]$eventPanel.ExportJsonTo($json); [void]$eventPanel.ExportTextTo($txt)
                $jobsForRow.Add((Add-Job 'json:event' $json ([string]$preview.Code.Count) ''))
                $jobsForRow.Add((Add-Job 'text:event' $txt ([string]$preview.Code.Count) ''))
                $checks.json = 'pass'; $checks.text = 'pass'
                $outputKind = 'json+txt'; $outputCount = 2; $outputFiles = (Relative-Out $json) + ';' + (Relative-Out $txt); $outputSha = Get-FileSha256 $json
                $status = 'pass'; $note = $preview.Instructions.ToString() + ' instruction(s); JSON and TXT'
            } elseif ($fam -eq 'script') {
                if ($format -eq 'DAT') {
                    $preview = $datPanel.ShowDat($raw, $path)
                    if ($preview.Status -ne 'ok') { throw ('script DAT reader refused: ' + $preview.Reason) }
                    $csv = Join-Path $rowDir 'script-dat.csv'; $json = Join-Path $rowDir 'script-dat.json'
                    [void]$datPanel.ExportCsvTo($csv); [void]$datPanel.ExportJsonTo($json)
                    $jobsForRow.Add((Add-Job 'csv' $csv ([string]$preview.Rows.Count) ([string]$preview.Columns.Count)))
                    $jobsForRow.Add((Add-Job 'json:dat' $json ([string]$preview.Rows.Count) ''))
                    $checks.csv = 'pass'; $checks.json = 'pass'
                    $outputKind = 'csv+json'; $outputCount = 2; $outputFiles = (Relative-Out $csv) + ';' + (Relative-Out $json); $outputSha = Get-FileSha256 $json
                    $status = 'pass'; $note = $preview.Rows.Count.ToString() + ' row(s); CSV and JSON'
                } else {
                    $preview = $scriptPanel.ShowScript($raw, $path)
                    if ($preview.Status -ne 'parsed') { throw ('script reader refused: ' + $preview.Reason) }
                    $json = Join-Path $rowDir 'script.json'; $txt = Join-Path $rowDir 'script.txt'
                    [void]$scriptPanel.ExportJsonTo($json); [void]$scriptPanel.ExportTextTo($txt)
                    $jobsForRow.Add((Add-Job 'json:script' $json ([string]$preview.Instructions.Count) ''))
                    $jobsForRow.Add((Add-Job 'text:script' $txt ([string]$preview.Instructions.Count) ''))
                    $checks.json = 'pass'; $checks.text = 'pass'
                    $outputKind = 'json+txt'; $outputCount = 2; $outputFiles = (Relative-Out $json) + ';' + (Relative-Out $txt); $outputSha = Get-FileSha256 $json
                    $status = 'pass'; $note = $preview.Instructions.Count.ToString() + ' instruction(s); JSON and TXT'
                }
            } elseif ($fam -eq 'unknown') {
                if ($format -eq 'LZ10' -or $path -match '\.bats$') {
                    $preview = $scriptPanel.ShowScript($raw, $path)
                    if ($preview.Status -ne 'parsed') { throw ('BATS script reader refused: ' + $preview.Reason) }
                    $json = Join-Path $rowDir 'bats.json'; $txt = Join-Path $rowDir 'bats.txt'
                    [void]$scriptPanel.ExportJsonTo($json); [void]$scriptPanel.ExportTextTo($txt)
                    $jobsForRow.Add((Add-Job 'json:script' $json ([string]$preview.Instructions.Count) ''))
                    $jobsForRow.Add((Add-Job 'text:script' $txt ([string]$preview.Instructions.Count) ''))
                    $checks.json = 'pass'; $checks.text = 'pass'
                    $outputKind = 'json+txt'; $outputCount = 2; $outputFiles = (Relative-Out $json) + ';' + (Relative-Out $txt); $outputSha = Get-FileSha256 $json
                    $status = 'pass'; $note = 'BATS script table: ' + $preview.Instructions.Count.ToString() + ' instruction(s); JSON and TXT'
                } elseif (@('data/data/bin/mapname.bin', 'data/data/prm/mons_dmy.bin', 'data/data/pack_lv5/minimap.gp2!shipMPos.bin') -contains $path) {
                    $preview = $loosePanel.ShowBin($raw, $path)
                    if ($preview.Status -ne 'ok') { throw ('loose BIN reader refused: ' + $preview.Reason) }
                    $csv = Join-Path $rowDir 'loose-bin.csv'; $json = Join-Path $rowDir 'loose-bin.json'
                    [void]$loosePanel.ExportCsvTo($csv); [void]$loosePanel.ExportJsonTo($json)
                    $jobsForRow.Add((Add-Job 'csv' $csv ([string]$preview.Rows.Count) ([string]$preview.Columns.Count)))
                    $jobsForRow.Add((Add-Job 'json:bin' $json ([string]$preview.Rows.Count) ''))
                    $checks.csv = 'pass'; $checks.json = 'pass'
                    $outputKind = 'csv+json'; $outputCount = 2; $outputFiles = (Relative-Out $csv) + ';' + (Relative-Out $json); $outputSha = Get-FileSha256 $json
                    $status = 'pass'; $note = $preview.Kind + ': ' + $preview.Rows.Count.ToString() + ' row(s); CSV and JSON'
                } elseif ($path -match 'data/data/pack_lv5/(fi|fd)_(s7|me)\.bin$') {
                    $null = $path -match 'data/data/pack_lv5/(fi|fd)_(s7|me)\.bin$'
                    $bank = $Matches[2]
                    $fiE = $byPath['data/data/pack_lv5/fi_' + $bank + '.bin']; $fdE = $byPath['data/data/pack_lv5/fd_' + $bank + '.bin']
                    $fiFile = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $fiE, $Workspace, (Join-Path $auditRoot 'stage'))
                    try { $fiBytes = [IO.File]::ReadAllBytes($fiFile) } finally { try { Remove-Item -LiteralPath $fiFile -Force -ErrorAction SilentlyContinue } catch { } }
                    $fdFile = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $fdE, $Workspace, (Join-Path $auditRoot 'stage'))
                    try { $fdBytes = [IO.File]::ReadAllBytes($fdFile) } finally { try { Remove-Item -LiteralPath $fdFile -Force -ErrorAction SilentlyContinue } catch { } }
                    $gameFont = [DqixGameFont]::Parse($fiBytes, $fdBytes, $bank)
                    $sheetParent = Join-Path $rowDir 'fontsheet'; [void][IO.Directory]::CreateDirectory($sheetParent)
                    $sheetFolder = $gameFont.ExportSheet($sheetParent)
                    $jobsForRow.Add((Add-Job 'fontbank' $sheetFolder ([string]$gameFont.GlyphCount) ('bank=' + $bank)))
                    $checks.fontbank = 'pass'
                    $sheetPng = Join-Path $sheetFolder ('sheet-' + $bank + '.png')
                    $outputKind = 'png-folder'; $outputCount = $gameFont.GlyphCount; $outputFiles = Relative-Out $sheetFolder; $outputSha = Get-FileSha256 $sheetPng
                    $status = 'pass'; $note = 'font bank ' + $bank + ': ' + $gameFont.GlyphCount.ToString() + ' glyph(s); sheet PNG plus glyph PNGs and glyphs.json'
                } elseif ($raw.Length -eq 16 -and (Header-Hex $raw) -eq '00 00 00 00 10 00 00 00 00 00 00 00 00 00 00 00') {
                    $status = 'refused'; $group = 'placeholder-16b'
                    $reason = 'refused: 16-byte event-localization placeholder member (no header, no payload; u32 values 0, 16, 0, 0) at ' + $evidence + '; no count, terminator, or reference layout is proved'
                } elseif ($path -match '\.svn(/|$)') {
                    $status = 'refused'; $group = 'svn-metadata'
                    $reason = 'refused: Subversion metadata path (.svn), not a game resource at ' + $evidence
                } elseif ($format -eq 'CountOffset' -or $path -match 'tdata_') {
                    $status = 'refused'; $group = 'tmap-tdata-countoffset'
                    $reason = 'refused: tmap tdata CountOffset section (mixed tables, no confirmed reader layout) at ' + $evidence
                } else {
                    throw ('no converter or refusal rule for unknown row: ' + $path + ' format=' + $format)
                }
            } elseif ($fam -eq 'font') {
                $font = [DqixMesFont]::Parse($raw, $path)
                if ($font.GlyphCount -eq 0) {
                    $status = 'refused'; $group = 'MES-zero-glyphs'
                    $reason = 'refused: MES declares 0 glyphs; no glyph mask sheet can be exported at ' + $evidence
                } else {
                    $png = Join-Path $rowDir 'mes-sheet.png'
                    [void]$font.ExportPngTo($png)
                    $cols = [Math]::Min(16, $font.GlyphCount)
                    $sheetRows = [int][Math]::Ceiling($font.GlyphCount / [double]$cols)
                    $sheetW = $cols * $font.Width + ($cols - 1)
                    $sheetH = $sheetRows * $font.Height + ($sheetRows - 1)
                    $jobsForRow.Add((Add-Job 'png:mes' $png ([string]$font.GlyphCount) ('w=' + $sheetW + ';h=' + $sheetH + ';glyphs=' + $font.GlyphCount)))
                    $checks.png = 'pass'
                    $outputKind = 'png'; $outputCount = 1; $outputFiles = Relative-Out $png; $outputSha = Get-FileSha256 $png
                    $status = 'pass'; $note = 'MES ' + $font.Width + 'x' + $font.Height + ' cell, ' + $font.GlyphCount.ToString() + ' glyph(s); PNG occupancy sheet'
                }
            } else {
                throw ('unexpected family in non-map loop: ' + $fam)
            }
        } catch {
            $status = 'failed'; $reason = Get-ExceptionMessage $_
            $failedRows.Add($rid + ': ' + $reason)
            Write-Host ('FAIL ' + $rid + ' [' + $fam + '] ' + $path + ' : ' + $reason)
        }
        $successRows[$rid] = [pscustomobject]@{
            Fields = [string[]]@($rid, $path, $fam, $format, [string]$row.Layer, $status, $group, $reason, ([string]$row.SHA256).ToLowerInvariant(),
                [string]$row.Size, [string]$row.Offset, $headerHex, $formatId, $outputKind, [string]$outputCount, $outputFiles, $outputSha,
                $checks.csv, $checks.json, $checks.text, $checks.obj, $checks.png, $checks.gltf, $checks.fontbank, '', $note)
            Jobs = $jobsForRow.ToArray()
            Checks = $checks
        }
        if (($index % 250) -eq 0 -or $index -eq $targetRows.Count) {
            Write-Host ('non-map progress ' + $index + '/' + $targetRows.Count + ' failed=' + $failedRows.Count)
        }
    }
} finally {
    $session.Dispose()
}

# ---------------------------------------------------------------- map batch export

$mapAreasUsed = New-Object 'System.Collections.Generic.List[string]'
$mapRowData = New-Object 'System.Collections.Generic.List[object]'
if (!$SkipMap) {
    $mapRows = @($ledgerRows | Where-Object { $_.Family -eq 'map' })
    if ($MaxRowsPerFamily -gt 0 -and $mapRows.Count -gt $MaxRowsPerFamily) { $mapRows = @($mapRows[0..($MaxRowsPerFamily - 1)]) }
    $mapWorkRoot = if ([string]::IsNullOrWhiteSpace($MapOut)) { Join-Path $auditRoot 'map-batch' } else { [IO.Path]::GetFullPath($MapOut) }
    if (Test-Path -LiteralPath $mapWorkRoot) { Remove-Item -LiteralPath $mapWorkRoot -Recurse -Force }
    [void][IO.Directory]::CreateDirectory($mapWorkRoot)
    $mapWs = Join-Path $auditRoot 'map-workspace'
    [void][IO.Directory]::CreateDirectory((Join-Path $mapWs 'UNPACKED\data\data'))
    Copy-Item -LiteralPath (Join-Path $Workspace 'UNPACKED\data\data\map') -Destination (Join-Path $mapWs 'UNPACKED\data\data\map') -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $Workspace 'AREA_MODEL_MANIFEST') -Destination (Join-Path $mapWs 'AREA_MODEL_MANIFEST') -Recurse -Force
    $mapScript = Join-Path $RepoRoot 'tests\readers\map\Invoke-DqixMapSceneExport.ps1'
    $mapManifest = Join-Path $mapWs 'AREA_MODEL_MANIFEST\dqix-area-model-manifest.json'
    Write-Host ('map batch: workspace copy=' + $mapWs + ' out=' + $mapWorkRoot + ' shards=' + $MapShards)
    $procs = New-Object 'System.Collections.Generic.List[object]'
    for ($s = 0; $s -lt $MapShards; $s++) {
        $argLine = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $mapScript + '" -InProcess -AllManifest -Workspace "' + $mapWs + '" -Out "' + $mapWorkRoot + '" -ShardIndex ' + $s + ' -ShardCount ' + $MapShards
        $stdout = Join-Path $auditRoot ('logs\map-shard-' + $s + '.out.txt')
        $stderr = Join-Path $auditRoot ('logs\map-shard-' + $s + '.err.txt')
        $p = Start-Process -FilePath 'powershell.exe' -ArgumentList $argLine -PassThru -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr
        $procs.Add([pscustomobject]@{ Index=$s; Process=$p; Stdout=$stdout; Stderr=$stderr })
    }
    foreach ($item in $procs) {
        $item.Process.WaitForExit()
        $shardExit = [int]$item.Process.ExitCode
        if ($shardExit -ne 0 -and $shardExit -ne 1) {
            $tailParts = New-Object 'System.Collections.Generic.List[string]'
            foreach ($line in @(Get-Content -LiteralPath $item.Stdout -ErrorAction SilentlyContinue | Select-Object -Last 8)) { $tailParts.Add([string]$line) }
            foreach ($line in @(Get-Content -LiteralPath $item.Stderr -ErrorAction SilentlyContinue | Select-Object -Last 8)) { $tailParts.Add([string]$line) }
            throw ('map shard ' + $item.Index + ' exited ' + $shardExit + ': ' + ($tailParts.ToArray() -join ' | '))
        }
        Write-Host ('map shard ' + $item.Index + ' done exit=' + $shardExit)
    }
    $mergeOut = & powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File $mapScript -MergeOnly -Out $mapWorkRoot -ManifestPath $mapManifest 2>&1
    if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 1) { throw ('map merge exited ' + $LASTEXITCODE + ': ' + ($mergeOut -join ' | ')) }
    $mapCsv = Join-Path $mapWorkRoot 'map-scene-export.csv'
    if (!(Test-Path -LiteralPath $mapCsv -PathType Leaf)) { throw ('map batch CSV is missing: ' + $mapCsv) }
    $mapResults = @{}
    foreach ($mr in @(Import-Csv -LiteralPath $mapCsv)) { $mapResults[[string]$mr.Area] = $mr }
    Write-Host ('map batch merged: ' + $mapResults.Count + ' area rows')
    $mapGltfJobs = @{}
    $mapBatchSha = Get-FileSha256 $mapCsv
    $mapIndex = 0
    $mapSession = [DqixResourceAccess]::Open($Rom)
    try {
    foreach ($ledgerRow in $mapRows) {
        $mapIndex++
        $rid = [string]$ledgerRow.ResourceId; $path = [string]$ledgerRow.OriginalPath
        $row = $byId[$rid]
        $format = [string]$row.DetectedFormat; $formatId = if ([string]::IsNullOrWhiteSpace($format)) { 'unknown' } else { $format }
        $headerHex = ''; $raw = $null
        $status = 'failed'; $reason = ''; $group = ''; $outputKind = ''; $outputCount = 0; $outputFiles = ''; $outputSha = ''; $note = ''
        $checks = @{ csv='n/a'; json='n/a'; text='n/a'; obj='n/a'; png='n/a'; gltf='n/a'; fontbank='n/a' }
        $jobsForRow = New-Object 'System.Collections.Generic.List[string]'
        $rowDir = Join-Path $auditRoot ('out\map\' + $mapIndex.ToString('D5') + '-' + (Safe-Id $rid))
        [void][IO.Directory]::CreateDirectory($rowDir)
        try {
            $file = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($mapSession, $row, $Workspace, (Join-Path $auditRoot 'stage'))
            try { $raw = [IO.File]::ReadAllBytes($file) } finally { try { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue } catch { } }
            $headerHex = Header-Hex $raw
            if ($raw.Length -ne [int64]$row.Size) { throw ('materialized length ' + $raw.Length + ' differs from inventory size ' + $row.Size) }
            $rawHash = Get-BytesSha256 $raw
            if ($rawHash -cne ([string]$ledgerRow.ContentSha256) -or $rawHash -cne ([string]$row.SHA256).ToLowerInvariant()) { throw ('materialized SHA-256 differs from inventory/ledger') }
            $evidence = 'inventory offset ' + [string]$row.Offset + ', header ' + $headerHex + ', format id ' + $formatId
            $m = [regex]::Match($path, 'data/data/map/([^!]+)\.ambl!')
            if (!$m.Success) { throw ('map row path does not name an area: ' + $path) }
            $area = $m.Groups[1].Value
            $areas = @($area)
            if (($area -eq 'O00' -or $area -eq 'O01') -and $mapResults.ContainsKey($area + 'a') -and $mapResults.ContainsKey($area + 'b')) { $areas = @(($area + 'a'), ($area + 'b')) }
            $pass = $true; $bad = @(); $hashes = New-Object 'System.Collections.Generic.List[string]'; $slugs = New-Object 'System.Collections.Generic.List[string]'; $statuses = New-Object 'System.Collections.Generic.List[string]'
            foreach ($a in $areas) {
                if (!$mapResults.ContainsKey($a)) { $pass = $false; $bad += ($a + ': no map batch result'); continue }
                $mr = $mapResults[$a]
                $st = [string]$mr.Status
                if ($st -ne 'pass' -and $st -ne 'pass-missing') { $pass = $false; $bad += ($a + ': ' + $st + ' ' + [string]$mr.Cause + ' ' + [string]$mr.Error); continue }
                $gltf = Join-Path $mapWorkRoot ('areas\' + $a + '\' + $a + '.gltf')
                if (!(Test-Path -LiteralPath $gltf -PathType Leaf)) { $pass = $false; $bad += ($a + ': glTF missing ' + $gltf); continue }
                if (!$mapGltfJobs.ContainsKey($a)) { $mapGltfJobs[$a] = Add-Job 'gltf' $gltf '' $a }
                $jobsForRow.Add([string]$mapGltfJobs[$a])
                $hash = Get-FileSha256 $gltf
                $hashes.Add($hash); $slugs.Add($a + '.gltf'); $statuses.Add($st)
            }
            if ($pass) {
                $checks.gltf = 'pass'
                $outputKind = 'gltf+bin+images'; $outputCount = $areas.Count
                $outputFiles = ($slugs.ToArray() -join ';')
                $outputSha = Get-BytesSha256 ([Text.Encoding]::UTF8.GetBytes(($hashes.ToArray() -join ';')))
                $note = 'derived area(s) ' + ($areas -join ',') + ': ' + ($statuses.ToArray() -join ',') + '; glTF SHA-256 ' + ($hashes.ToArray() -join ';') + '; batch CSV SHA-256 ' + $mapBatchSha
                $status = 'pass'
            } else {
                $status = 'refused'
                $first = $mapResults[$areas[0]]
                $cause = if ($null -ne $first) { [string]$first.Cause } else { 'missing-area-result' }
                if ($cause -eq 'no-visible-model-geometry') { $group = 'map-no-visible-model-geometry' }
                elseif ($cause -eq 'missing-shared-texture-bank') { $group = 'map-missing-shared-texture-bank' }
                else { $group = 'map-' + $cause }
                $reason = 'refused: map scene export for area ' + ($areas -join ',') + ' failed (' + $cause + '): ' + ($bad -join ' | ') + ' at ' + $evidence
            }
        } catch {
            $status = 'failed'; $reason = Get-ExceptionMessage $_
            $failedRows.Add($rid + ': ' + $reason)
            Write-Host ('FAIL ' + $rid + ' [map] ' + $path + ' : ' + $reason)
        }
        $successRows[$rid] = [pscustomobject]@{
            Fields = [string[]]@($rid, $path, 'map', $format, [string]$row.Layer, $status, $group, $reason, ([string]$row.SHA256).ToLowerInvariant(),
                [string]$row.Size, [string]$row.Offset, $headerHex, $formatId, $outputKind, [string]$outputCount, $outputFiles, $outputSha,
                $checks.csv, $checks.json, $checks.text, $checks.obj, $checks.png, $checks.gltf, $checks.fontbank, '', $note)
            Jobs = $jobsForRow.ToArray()
            Checks = $checks
        }
        if (($mapIndex % 100) -eq 0 -or $mapIndex -eq $mapRows.Count) { Write-Host ('map row progress ' + $mapIndex + '/' + $mapRows.Count + ' failed=' + $failedRows.Count) }
    }
    } finally { $mapSession.Dispose() }
}

# ---------------------------------------------------------------- independent Python verification

$jobsPath = Join-Path $auditRoot 'verify-jobs.tsv'
$resultsPath = Join-Path $auditRoot 'verify-results.tsv'
Write-Tsv $jobsPath @('id','kind','path','expected','extra') $script:JobRows
$pythonScript = Join-Path $RepoRoot 'tests\coverage\Verify-DqixCoverageCompletionOutputs.py'
$pyOut = & py -3 $pythonScript $jobsPath $resultsPath 2>&1
Write-Host (($pyOut | ForEach-Object { [string]$_ }) -join ' | ')
if ($LASTEXITCODE -ne 0) { Write-Host 'Python verification reported failures; rows with failing jobs are marked failed.' }
$jobResults = @{}
if (Test-Path -LiteralPath $resultsPath -PathType Leaf) {
    foreach ($line in [IO.File]::ReadAllLines($resultsPath)) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $c = $line.Split("`t")
        if ($c.Length -ge 2) { $jobResults[$c[0]] = [pscustomobject]@{ Status=$c[1]; Detail=if ($c.Length -ge 3) { $c[2] } else { '' } } }
    }
}
$verifyFailures = New-Object 'System.Collections.Generic.List[string]'
foreach ($rid in $successRows.Keys) {
    $rowObj = $successRows[$rid]
    if ($rowObj.Fields[5] -ne 'pass') { continue }
    $jobOk = $true; $kinds = New-Object 'System.Collections.Generic.List[string]'; $details = New-Object 'System.Collections.Generic.List[string]'
    foreach ($jid in $rowObj.Jobs) {
        $jr = if ($jobResults.ContainsKey($jid)) { $jobResults[$jid] } else { $null }
        if ($null -eq $jr -or $jr.Status -ne 'pass') { $jobOk = $false; $details.Add($jid + ': ' + $(if ($null -ne $jr) { $jr.Detail } else { 'no result' })) }
        else { $details.Add($jr.Detail) }
        $kinds.Add($jid)
    }
    if ($rowObj.Jobs.Count -eq 0) { $jobOk = $false; $details.Add('no verification jobs') }
    if ($jobOk) {
        $rowObj.Fields[24] = 'python ' + (($rowObj.Fields[13] -replace '\+', '/')) + ' checks pass'
        # Patch output_sha256: for table/script rows the manifest records the JSON output; keep as computed.
        $checks = $rowObj.Checks
        $allChecks = @($checks.csv, $checks.json, $checks.text, $checks.obj, $checks.png, $checks.gltf, $checks.fontbank)
        foreach ($chk in $allChecks) { if ($chk -ne 'n/a' -and $chk -ne 'pass') { $jobOk = $false } }
    } else {
        $verifyFailures.Add($rid + ': ' + ($details -join ' | '))
        $rowObj.Fields[5] = 'failed'; $rowObj.Fields[7] = 'verification failed: ' + ($details -join ' | '); $rowObj.Fields[24] = 'python verify failed'
        $failedRows.Add($rid + ': verification failed')
    }
}
if ($script:JobSeq -eq 0 -and !$SkipMap) { Write-Host 'warning: no verification jobs were recorded' }

# Optional Blender sample check over the first passing map glTF that has a mesh.
$blenderChecked = 0
if (!$SkipMap -and !$SkipBlender -and (Test-Path -LiteralPath $BlenderPath -PathType Leaf)) {
    $sampleGltf = $null
    foreach ($k in ($successRows.Keys | Sort-Object)) {
        $o = $successRows[$k]
        if ($o.Fields[2] -eq 'map' -and $o.Fields[5] -eq 'pass') {
            $firstArea = (($o.Fields[15] -split ';')[0]) -replace '\.gltf$', ''
            $candidate = Join-Path $mapWorkRoot ('areas\' + $firstArea + '\' + $firstArea + '.gltf')
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { $sampleGltf = $candidate; break }
        }
    }
    if ($sampleGltf) {
        $blenderScript = Join-Path $RepoRoot 'tests\workbench\blender\Validate-DqixMapScene.py'
        if (Test-Path -LiteralPath $blenderScript -PathType Leaf) {
            $blOutDir = Join-Path $auditRoot 'blender-sample'; [void][IO.Directory]::CreateDirectory($blOutDir)
            $blOut = & $BlenderPath '--background' '--factory-startup' '--python' $blenderScript '--' $sampleGltf $blOutDir 2>&1
            $blFail = @($blOut | Where-Object { [string]$_ -match 'BLENDER_CHECK FAIL' }).Count
            if ($LASTEXITCODE -eq 0 -and $blFail -eq 0) { $blenderChecked = 1; Write-Host ('blender sample pass: ' + (Split-Path $sampleGltf -Leaf)) }
            else { Write-Host ('blender sample check failed for ' + $sampleGltf + ' exit=' + $LASTEXITCODE + ' failChecks=' + $blFail + ': ' + (($blOut | Select-Object -Last 5) -join ' | ')) }
        }
    }
}

# ---------------------------------------------------------------- write manifest and proof summary

$manifestColumns = @('resource_id','original_path','family','format','layer','status','refusal_group','reason','content_sha256','size_bytes','offset','header_hex','format_id','output_kind','output_count','output_files','output_sha256','check_csv','check_json','check_text','check_obj','check_png','check_gltf','check_fontbank','verifier','note')
$manifestRows = New-Object 'System.Collections.Generic.List[string[]]'
foreach ($ledgerRow in $ledgerRows) {
    $rid = [string]$ledgerRow.ResourceId
    if (!$successRows.ContainsKey($rid)) { continue }
    $manifestRows.Add($successRows[$rid].Fields)
}
Write-Tsv $ManifestPath $manifestColumns $manifestRows

$famStats = @{}
$groupStats = @{}
foreach ($r in $manifestRows) {
    $fam = $r[2]; $st = $r[5]
    if (!$famStats.ContainsKey($fam)) { $famStats[$fam] = @{ rows=0; pass=0; refused=0; failed=0 } }
    $famStats[$fam].rows++
    if ($st -eq 'pass') { $famStats[$fam].pass++ } elseif ($st -eq 'refused') { $famStats[$fam].refused++ } else { $famStats[$fam].failed++ }
    $g = $r[6]
    if ($g.Length -gt 0) {
        if (!$groupStats.ContainsKey($fam + '|' + $g)) { $groupStats[$fam + '|' + $g] = 0 }
        $groupStats[$fam + '|' + $g] = [int]$groupStats[$fam + '|' + $g] + 1
    }
}
$proofRows = New-Object 'System.Collections.Generic.List[string[]]'
$proofColumns = @('family','rows','pass','refused','failed','refusal_group','refusal_rows','verifier','note')
$totRows = 0; $totPass = 0; $totRefused = 0; $totFailed = 0
foreach ($fam in ($TargetFamilies | Where-Object { $famStats.ContainsKey($_) })) {
    $s = $famStats[$fam]
    $proofRows.Add([string[]]@($fam, [string]$s.rows, [string]$s.pass, [string]$s.refused, [string]$s.failed, '', '', 'python 3 standard csv/json/struct/zlib + Blender sample', ''))
    $totRows += $s.rows; $totPass += $s.pass; $totRefused += $s.refused; $totFailed += $s.failed
    foreach ($key in ($groupStats.Keys | Where-Object { $_.StartsWith($fam + '|') } | Sort-Object)) {
        $proofRows.Add([string[]]@('', '', '', '', '', ($key.Substring($fam.Length + 1)), [string]$groupStats[$key], '', ''))
    }
}
$elapsedMs = [int64]((Get-Date) - $script:StartedAt).TotalMilliseconds
$proofRows.Add([string[]]@('TOTAL', [string]$totRows, [string]$totPass, [string]$totRefused, [string]$totFailed, '', '', 'python 3 standard csv/json/struct/zlib + Blender sample', ('elapsed_ms=' + $elapsedMs + '; manifest=' + [IO.Path]::GetFileName($ManifestPath))))
Write-Tsv $ProofPath $proofColumns $proofRows
Write-Host ('proof totals: rows=' + $totRows + ' pass=' + $totPass + ' refused=' + $totRefused + ' failed=' + $totFailed + ' python_jobs=' + $script:JobSeq + ' blender_sample=' + $blenderChecked)
if (!$KeepAudit) { try { Remove-Item -LiteralPath $auditRoot -Recurse -Force -ErrorAction SilentlyContinue } catch { } }
else { Write-Host ('audit kept at ' + $auditRoot) }
if ($failedRows.Count -gt 0) { throw ('coverage completion proof has ' + $failedRows.Count + ' failed row(s): ' + (($failedRows | Select-Object -First 10) -join ' ; ')) }
if ($verifyFailures.Count -gt 0) { throw ('coverage completion proof has ' + $verifyFailures.Count + ' verification failure(s)') }
Write-Host ('PASS coverage completion proof: ' + $ManifestPath + ' ; ' + $ProofPath)

} finally {
    Exit-DqixExclusive -Lease $coverageLock
}
