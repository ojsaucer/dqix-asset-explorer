<# .SYNOPSIS
Real-ROM regression proof for the 2026-12-25 common-format coverage gaps.

.DESCRIPTION
Reads the canonical ledger gaps in text (1,452), texture-member (789), animation (19)
and screen-layer (38), materializes every row from the pinned ROM/workspace, runs the
standalone DqixCovGapExports decoder/exporter path, writes every converted output to a
temporary audit folder, and checks every CSV/JSON/TXT/PNG output with an independent
Python standard-library reader. Rows that cannot be exported keep an exact named refusal.

Writes the per-row completion-compatible manifest (-ManifestPath) and a per-family proof
summary (-ProofPath). No ROM-derived asset is written into the repository. Needs Windows
PowerShell -STA and Python 3 (py -3 or -PythonPath).
#>
[CmdletBinding()]
param(
    [string]$Inventory = 'C:/Users/johnn/Desktop/v1-acceptance/a2-reconciliation-2026-12-15/inv-run1/universal-inventory.json',
    [string]$Workspace = 'C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f',
    [string]$Rom = 'C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds',
    [string]$LedgerPath = '',
    [string]$ManifestPath = '',
    [string]$ProofPath = '',
    [string]$AuditDir = '',
    [string]$PythonPath = 'py',
    [switch]$KeepAudit,
    [int]$MaxRows = 0
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this proof script with Windows PowerShell -STA.' }
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($ManifestPath)) { $ManifestPath = Join-Path $Workbench 'export-cov-gaps-common-format-manifest-2026-12-25.tsv' }
if ([string]::IsNullOrWhiteSpace($ProofPath)) { $ProofPath = Join-Path $Workbench 'export-cov-gaps-proof-2026-12-25.tsv' }
if ([string]::IsNullOrWhiteSpace($AuditDir)) { $AuditDir = Join-Path $env:TEMP ('dqix-cov-gaps-proof-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
foreach ($path in @($Inventory, $Rom, $LedgerPath)) { if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw ('Required input is missing: ' + $path) } }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw ('Prepared workspace is missing: ' + $Workspace) }
$verifier = Join-Path $PSScriptRoot 'Verify-DqixCovGapsOutputs.py'
if (!(Test-Path -LiteralPath $verifier -PathType Leaf)) { throw ('Independent verifier is missing: ' + $verifier) }
if ($null -eq ('DqixCovGapExports' -as [type])) {
    Push-Location $RepoRoot
    try { . (Join-Path $RepoRoot 'scripts\CompileAll2.ps1') } finally { Pop-Location }
}
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName Microsoft.VisualBasic

$auditRoot = [IO.Path]::GetFullPath($AuditDir)
if (Test-Path -LiteralPath $auditRoot) { Remove-Item -LiteralPath $auditRoot -Recurse -Force }
foreach ($dir in @($auditRoot, (Join-Path $auditRoot 'out'), (Join-Path $auditRoot 'stage'))) { [void][IO.Directory]::CreateDirectory($dir) }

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
function Safe-Id([string]$Value) {
    $safe = ($Value -replace '[^A-Za-z0-9]', '_')
    if ($safe.Length -gt 36) { $safe = $safe.Substring(0, 36) }
    return $safe
}

Write-Host ('cov-gaps proof: rom=' + (Get-FileSha256 $Rom) + ' ledger=' + $LedgerPath)
$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$byId = @{}
foreach ($entry in $inv.Entries) {
    $id = [string]$entry.ResourceId
    if (!$byId.ContainsKey($id)) { $byId[$id] = $entry }
}

# ---------------------------------------------------------------- read target ledger gaps
# The selected gap set is stable across reruns: the existing manifest records the 2,298
# target rows (text 1,452, texture-member 789, animation 19, screen-layer 38). The ledger's
# converted_export_common_format column is rewritten after proof, so do not re-select from it.
$targetFamilies = @('text', 'animation', 'texture-member', 'screen-layer')
$targetIds = New-Object 'System.Collections.Generic.HashSet[string]'
if (Test-Path -LiteralPath $ManifestPath -PathType Leaf) {
    foreach ($prior in (Import-Csv -LiteralPath $ManifestPath -Delimiter "`t")) {
        if ($prior.resource_id) { [void]$targetIds.Add([string]$prior.resource_id) }
    }
}
if ($targetIds.Count -eq 0) { throw ('target manifest is missing or empty: ' + $ManifestPath) }
$ledgerRows = New-Object 'System.Collections.Generic.List[object]'
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($LedgerPath)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters(','); $parser.HasFieldsEnclosedInQuotes = $true; $parser.TrimWhiteSpace = $false
try {
    $header = $parser.ReadFields()
    $ci = @{}; for ($i = 0; $i -lt $header.Length; $i++) { $ci[$header[$i]] = $i }
    while (!$parser.EndOfData) {
        $f = $parser.ReadFields()
        if ($null -eq $f -or $f.Length -lt $header.Length) { continue }
        $fam = $f[$ci['family']]
        $rid = [string]$f[$ci['resource_id']]
        if ($targetFamilies -notcontains $fam) { continue }
        if (!$targetIds.Contains($rid)) { continue }
        $ledgerRows.Add([pscustomobject]@{
            ResourceId = $rid; OriginalPath = [string]$f[$ci['original_path']]
            Family = [string]$fam; Format = [string]$f[$ci['format']]
            ContentSha256 = ([string]$f[$ci['content_sha256']]).ToLowerInvariant()
            SizeBytes = [int64]$f[$ci['size_bytes']]; Layer = [string]$f[$ci['layer']]
        })
    }
} finally { $parser.Close() }
$expected = @{ 'text'=1452; 'texture-member'=789; 'animation'=19; 'screen-layer'=38 }
foreach ($fam in $targetFamilies) {
    $n = @($ledgerRows | Where-Object { $_.Family -eq $fam }).Count
    if ($n -ne [int]$expected[$fam]) { throw ('expected ' + $expected[$fam] + ' ledger gap rows for ' + $fam + ', got ' + $n) }
}
if ($MaxRows -gt 0 -and $ledgerRows.Count -gt $MaxRows) { $ledgerRows = $ledgerRows.GetRange(0, $MaxRows) }
Write-Host ('target gap rows: ' + $ledgerRows.Count)

# ---------------------------------------------------------------- container sibling access
$topCache = @{}; $nestedCache = @{}
function Get-Container-Members([string]$topPath) {
    if ($topCache.ContainsKey($topPath)) { return $topCache[$topPath] }
    $full = Join-Path (Join-Path $Workspace 'UNPACKED') ($topPath.Replace('/', '\'))
    if (!(Test-Path -LiteralPath $full -PathType Leaf)) { throw ('workspace top archive is missing: ' + $full) }
    $bytes = [IO.File]::ReadAllBytes($full)
    $entries = New-Object 'System.Collections.Generic.List[object]'
    try {
        $gpc = [DqixGpcVerifier]::Read($bytes)
        foreach ($m in $gpc.Members) { $entries.Add([pscustomobject]@{ Name=[string]$m.Name; Data=$m.Data }) }
    } catch {
        foreach ($p in [DqixGraphics]::ReadPac($bytes)) { $entries.Add([pscustomobject]@{ Name=[string]$p.Name; Data=$p.Data }) }
    }
    $topCache[$topPath] = $entries
    return $entries
}
function Get-Child-Members([string]$key, [byte[]]$data) {
    if ($nestedCache.ContainsKey($key)) { return $nestedCache[$key] }
    $entries = New-Object 'System.Collections.Generic.List[object]'
    try {
        foreach ($p in [DqixGraphics]::ReadPac($data)) { $entries.Add([pscustomobject]@{ Name=[string]$p.Name; Data=$p.Data }) }
    } catch {
        $gpc = [DqixGpcVerifier]::Read($data)
        foreach ($m in $gpc.Members) { $entries.Add([pscustomobject]@{ Name=[string]$m.Name; Data=$m.Data }) }
    }
    $nestedCache[$key] = $entries
    return $entries
}
function Get-Sibling-Sources([string]$path) {
    $parts = $path -split '!'
    if ($parts.Count -lt 2) { return @() }
    $top = $parts[0]
    $segs = @(); if ($parts.Count -gt 1) { $segs = @($parts[1..($parts.Count - 1)]) }
    if ($segs.Count -lt 1) { throw ('no member path in ' + $path) }
    $current = Get-Container-Members $top
    $key = $top
    for ($s = 0; $s -lt $segs.Count - 1; $s++) {
        $want = $segs[$s]
        $found = $null
        foreach ($m in $current) { if ($m.Name -ieq $want) { $found = $m; break } }
        if ($null -eq $found) { throw ('container member ' + $want + ' not found in ' + $key + ' for ' + $path) }
        $key = $key + '!' + $want
        $current = Get-Child-Members $key $found.Data
    }
    $sources = New-Object 'System.Collections.Generic.List[DqixTextureMemberSource]'
    foreach ($m in $current) { $sources.Add((New-Object DqixTextureMemberSource($m.Name, $m.Data))) }
    return $sources
}

# ---------------------------------------------------------------- manifest/plan rows
$manifestHeader = @('resource_id','original_path','family','format','layer','status','refusal_group','reason','content_sha256','size_bytes','offset','header_hex','format_id','output_kind','output_count','output_files','output_sha256','check_csv','check_json','check_text','check_obj','check_png','check_gltf','check_fontbank','verifier','note')
$manifestRows = New-Object 'System.Collections.Generic.List[string[]]'
$planEntries = New-Object 'System.Collections.Generic.List[object]'
$failedRows = New-Object 'System.Collections.Generic.List[string]'
$summary = @{}

function Add-Summary([string]$family, [string]$format, [string]$kind, [bool]$pass) {
    $key = $family + '|' + $format + '|' + $kind
    if (!$summary.ContainsKey($key)) { $summary[$key] = @{ Family=$family; Format=$format; Kind=$kind; Pass=0; Refused=0 } }
    if ($pass) { $summary[$key].Pass++ } else { $summary[$key].Refused++ }
}

$session = [DqixResourceAccess]::Open($Rom)
$index = 0
try {
    foreach ($row in $ledgerRows) {
        $index++
        $rid = [string]$row.ResourceId; $path = [string]$row.OriginalPath; $fam = [string]$row.Family; $fmt = [string]$row.Format
        $entry = $byId[$rid]
        if ($null -eq $entry) { throw ('inventory entry is missing for ' + $rid) }
        $leaf = $path.Substring($path.LastIndexOf('!') + 1)
        $ext = if ($leaf.LastIndexOf('.') -ge 0) { $leaf.Substring($leaf.LastIndexOf('.')).ToLowerInvariant() } else { '' }
        $rowDir = Join-Path (Join-Path $auditRoot 'out') ($index.ToString('D5') + '-' + (Safe-Id $rid))
        $status = 'refused'; $group = ''; $reason = ''; $outputKind = ''; $outputCount = 0; $outputFiles = ''; $outputSha = ''; $note = ''
        $checks = @{ csv='n/a'; json='n/a'; text='n/a'; png='n/a' }
        $files = New-Object 'System.Collections.Generic.List[object]'
        $headerHex = ''; $raw = $null; $rawHash = ''
        try {
            $staged = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $entry, $Workspace, (Join-Path $auditRoot 'stage'))
            try { $raw = [IO.File]::ReadAllBytes($staged) } finally { try { Remove-Item -LiteralPath $staged -Force -ErrorAction SilentlyContinue } catch { } }
            if ($raw.Length -ne [int64]$entry.Size) { throw ('materialized length ' + $raw.Length + ' differs from inventory size ' + $entry.Size) }
            $rawHash = Get-BytesSha256 $raw
            if ($rawHash -cne [string]$row.ContentSha256 -or $rawHash -cne ([string]$entry.SHA256).ToLowerInvariant()) { throw ('materialized SHA-256 ' + $rawHash + ' differs from ledger/inventory') }
            $headerHex = Header-Hex $raw

            if ($fam -eq 'text') {
                if ($ext -eq '.dat') {
                    $outDir = Join-Path $rowDir 'text'
                    $result = [DqixCovGapExports]::ExportText($raw, $path, $outDir, 'table')
                    $csv = Join-Path $outDir 'table.csv'; $json = Join-Path $outDir 'table.json'; $txt = Join-Path $outDir 'table.txt'
                    foreach ($p in @($csv, $json, $txt)) { if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw ('text export missing ' + $p) } }
                    $files.Add([pscustomobject]@{ kind='csv'; path=$csv; min_rows=($result.Rows + 1) })
                    $files.Add([pscustomobject]@{ kind='json'; path=$json; expect='text' })
                    $files.Add([pscustomobject]@{ kind='txt'; path=$txt; min_rows=1 })
                    $status = 'pass'; $outputKind = 'csv+json+txt'; $outputCount = 3
                    $outputFiles = $csv + ';' + $json + ';' + $txt; $outputSha = Get-FileSha256 $json
                    $note = $result.Rows.ToString() + ' string(s), ' + $result.Records.ToString() + ' record(s); ' + $result.Note
                    Add-Summary 'text' 'DQIX-text-table' 'LZ10+text-table' $true
                } elseif ($ext -eq '.nat') {
                    $result = [DqixCovGapExports]::ExportNatString($raw, $path, $rowDir, 'nat')
                    $csv = Join-Path $rowDir 'nat.csv'; $json = Join-Path $rowDir 'nat.json'; $txt = Join-Path $rowDir 'nat.txt'
                    foreach ($p in @($csv, $json, $txt)) { if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw ('NAT export missing ' + $p) } }
                    $files.Add([pscustomobject]@{ kind='csv'; path=$csv; min_rows=($result.Count + 1) })
                    $files.Add([pscustomobject]@{ kind='json'; path=$json; expect='nat'; count=$result.Count })
                    $files.Add([pscustomobject]@{ kind='txt'; path=$txt; min_rows=$result.Count })
                    $status = 'pass'; $outputKind = 'csv+json+txt'; $outputCount = 3
                    $outputFiles = $csv + ';' + $json + ';' + $txt; $outputSha = Get-FileSha256 $json
                    $note = $result.Count.ToString() + ' string(s), pool ' + $result.PoolSize.ToString() + ' byte(s), file ' + $result.FileLength.ToString() + ' byte(s)'
                    Add-Summary 'text' 'NAT' 'nat-string-table' $true
                } elseif ($ext -eq '.mes') {
                    $result = [DqixCovGapExports]::ExportMes($raw, $path, $rowDir, 'mes')
                    $png = Join-Path $rowDir 'mes.png'; $json = Join-Path $rowDir 'mes.json'
                    foreach ($p in @($png, $json)) { if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw ('MES export missing ' + $p) } }
                    $files.Add([pscustomobject]@{ kind='png'; path=$png })
                    $files.Add([pscustomobject]@{ kind='json'; path=$json; expect='mes'; glyphs=$result.GlyphCount })
                    $status = 'pass'; $outputKind = 'png+json'; $outputCount = 2
                    $outputFiles = $png + ';' + $json; $outputSha = Get-FileSha256 $png
                    $note = 'MES ' + $result.Width.ToString() + 'x' + $result.Height.ToString() + ', ' + $result.GlyphCount.ToString() + ' glyph(s); PNG occupancy sheet + metrics JSON'
                    Add-Summary 'text' 'DQIX-text-table' 'MES-font' $true
                } else {
                    $status = 'refused'; $group = 'text-other'; $reason = 'refused: text gap is neither a DQIX text table, NAT string bank nor MES font file: ' + $path
                    Add-Summary 'text' $fmt 'refused-other' $false
                }
            } elseif ($fam -eq 'animation') {
                $result = [DqixCovGapExports]::ExportAnimation($raw, $path, $rowDir, 'clip')
                $json = Join-Path $rowDir 'clip.json'
                if (!(Test-Path -LiteralPath $json -PathType Leaf)) { throw ('animation export missing ' + $json) }
                $files.Add([pscustomobject]@{ kind='json'; path=$json; expect='animation'; frames=$result.Frames; channels=$result.Channels })
                $status = 'pass'; $outputKind = 'json'; $outputCount = 1
                $outputFiles = $json; $outputSha = Get-FileSha256 $json
                $note = $result.Kind + ' clip, ' + $result.Frames.ToString() + ' frame(s), ' + $result.Channels.ToString() + ' channel(s), rule=' + $result.Rule + $(if ($result.Decoded) { '; LZ10 decoded' } else { '' })
                Add-Summary 'animation' $fmt 'LZ10+map-bta0-clip-json' $true
            } elseif ($fam -eq 'screen-layer') {
                $result = [DqixCovGapExports]::ExportScreenLayer($raw, $path, $rowDir, 'screen-layer')
                $csv = Join-Path $rowDir 'screen-layer.csv'; $json = Join-Path $rowDir 'screen-layer.json'; $txt = Join-Path $rowDir 'screen-layer.txt'
                foreach ($p in @($csv, $json, $txt)) { if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw ('screen-layer export missing ' + $p) } }
                $files.Add([pscustomobject]@{ kind='csv'; path=$csv; min_rows=($result.Rows + 1) })
                $files.Add([pscustomobject]@{ kind='json'; path=$json; expect='screen-layer'; layers=$result.Layers; middle=$result.Middle })
                $files.Add([pscustomobject]@{ kind='txt'; path=$txt; min_rows=$result.Rows })
                $status = 'pass'; $outputKind = 'csv+json+txt'; $outputCount = 3
                $outputFiles = $csv + ';' + $json + ';' + $txt; $outputSha = Get-FileSha256 $json
                $note = 'LI5 layers=' + $result.Layers.ToString() + ' middle=' + $result.Middle.ToString() + ' names=' + $result.Names.ToString() + ' tail=' + $result.Tail.ToString() + ' rows=' + $result.Rows.ToString()
                Add-Summary 'screen-layer' 'LI5' 'LI5-table-export' $true
            } elseif ($fam -eq 'texture-member') {
                if ($fmt -eq 'BCFG') {
                    $result = [DqixCovGapExports]::ExportBcfg($raw, $path, $rowDir, 'bcfg')
                    $csv = Join-Path $rowDir 'bcfg.csv'; $json = Join-Path $rowDir 'bcfg.json'
                    foreach ($p in @($csv, $json)) { if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw ('BCFG export missing ' + $p) } }
                    $files.Add([pscustomobject]@{ kind='csv'; path=$csv; min_rows=($result.Rows + 1) })
                    $files.Add([pscustomobject]@{ kind='json'; path=$json; expect='bcfg'; clips=$result.Clips })
                    $status = 'pass'; $outputKind = 'csv+json'; $outputCount = 2
                    $outputFiles = $csv + ';' + $json; $outputSha = Get-FileSha256 $json
                    $note = 'BCFG clip list ' + $result.Clips.ToString() + ' clip(s), ' + $result.Rows.ToString() + ' row(s)' + $(if ($result.Decoded) { '; LZ10 decoded' } else { '' })
                    Add-Summary 'texture-member' 'BCFG' 'LZ10+clip-list' $true
                } elseif ($fmt -eq 'BNSC') {
                    $sources = [DqixTextureMemberSource[]]@(Get-Sibling-Sources $path)
                    $png = Join-Path $rowDir 'screen.png'
                    $result = $null; $why = ''
                    $ok = [DqixCovGapExports]::TryExportScreen($raw, $path, $sources, $png, [ref]$result, [ref]$why)
                    if ($ok -and (Test-Path -LiteralPath $png -PathType Leaf)) {
                        $files.Add([pscustomobject]@{ kind='png'; path=$png })
                        $status = 'pass'; $outputKind = 'png'; $outputCount = 1
                        $outputFiles = $png; $outputSha = Get-FileSha256 $png
                        $note = 'BNSC ' + $result.Width.ToString() + 'x' + $result.Height.ToString() + '; tiles=' + $result.TilesName + '; palette=' + $result.PaletteName + '; ' + $result.Pairing
                        Add-Summary 'texture-member' 'BNSC' 'tile-index-fit-screen' $true
                    } else {
                        $status = 'refused'; $group = 'BNSC pairing'; $reason = if ($why) { $why } else { 'BNSC pairing not proved' }
                        Add-Summary 'texture-member' 'BNSC' 'refused-pairing' $false
                    }
                } elseif ($fmt -eq 'BNCG') {
                    $sources = [DqixTextureMemberSource[]]@(Get-Sibling-Sources $path)
                    $png = Join-Path $rowDir 'tiles.png'
                    $result = $null; $why = ''
                    $ok = [DqixCovGapExports]::TryExportTile($raw, $path, $sources, $png, [ref]$result, [ref]$why)
                    if ($ok -and (Test-Path -LiteralPath $png -PathType Leaf)) {
                        $files.Add([pscustomobject]@{ kind='png'; path=$png })
                        $status = 'pass'; $outputKind = 'png'; $outputCount = 1
                        $outputFiles = $png; $outputSha = Get-FileSha256 $png
                        $note = 'BNCG ' + $result.Width.ToString() + 'x' + $result.Height.ToString() + '; tiles=' + $result.TileCount.ToString() + '; palette=' + $result.PaletteName + '; banks=' + $result.Banks.ToString() + '; ' + $result.Pairing
                        Add-Summary 'texture-member' 'BNCG' 'tile-fit-bncg' $true
                    } else {
                        $status = 'refused'; $group = 'BNCG palette/bank'; $reason = if ($why) { $why } else { 'BNCG palette/bank not proved' }
                        Add-Summary 'texture-member' 'BNCG' 'refused-palette-bank' $false
                    }
                } elseif ($fmt -eq 'NCGR') {
                    $sources = [DqixTextureMemberSource[]]@(Get-Sibling-Sources $path)
                    $ncgrOutDir = Join-Path $rowDir 'ncgr-cells'
                    $result = $null; $why = ''
                    $ok = [DqixCovGapExports]::TryExportNcgr($raw, $path, $sources, $ncgrOutDir, [ref]$result, [ref]$why)
                    $cellFiles = @()
                    if ($ok -and $null -ne $result) { $cellFiles = @($result.Files) }
                    if ($ok -and $cellFiles.Count -gt 0) {
                        foreach ($cellFile in $cellFiles) {
                            if (!(Test-Path -LiteralPath $cellFile -PathType Leaf)) { throw ('NCGR cell PNG missing ' + $cellFile) }
                            $files.Add([pscustomobject]@{ kind='png'; path=$cellFile })
                        }
                        $status = 'pass'; $outputKind = 'png'; $outputCount = $cellFiles.Count
                        $outputFiles = ($cellFiles -join ';'); $outputSha = $result.Sha256
                        $note = 'NCGR OBJ cells=' + $result.CellCount.ToString() + '; tiles=' + $result.TileCount.ToString() + '; bits=' + $result.Bits.ToString() + '; ncer=' + $result.NcerName + '; palette=' + $result.PaletteName + '; banks=' + $result.Banks.ToString() + '; ' + $result.Pairing
                        Add-Summary 'texture-member' 'NCGR' 'objset-ncer-cell-png' $true
                    } else {
                        $status = 'refused'; $group = 'NCGR OBJ cell pairing'; $reason = if ($why) { $why } else { 'NCGR OBJ cell pairing not proved' }
                        Add-Summary 'texture-member' 'NCGR' 'refused-obj-cell-pairing' $false
                    }
                } else {
                    $status = 'refused'; $group = 'texture-other'; $reason = 'refused: unsupported texture-member format ' + $fmt
                    Add-Summary 'texture-member' $fmt 'refused-other' $false
                }
            }
            if ($status -eq 'pass') {
                if ($files.Count -eq 0) { throw ('pass row has no output files: ' + $path) }
                if ($outputFiles.Length -eq 0) { $outputFiles = (@($files | ForEach-Object { $_.path }) -join ';'); $outputCount = $files.Count }
                $planEntries.Add([pscustomobject]@{ resource_id=$rid; original_path=$path; family=$fam; format=$fmt; files=$files.ToArray() })
            }
        } catch {
            $msg = $_.Exception.Message
            if ($_.Exception.InnerException) { $msg = $_.Exception.InnerException.Message }
            if ($msg -like 'refused: MES declares 0 glyphs*') {
                $status = 'refused'; $group = 'MES-zero-glyphs'; $reason = $msg
                Add-Summary 'text' 'DQIX-text-table' 'refused-mes-zero-glyphs' $false
            } elseif ($msg -like 'BTP0: no pattern tracks.*') {
                $status = 'refused'; $group = 'animation-clip-variant'; $reason = 'refused: ' + $msg + ' (valid 96-byte PAT0 clip with frames stored, textureCount=0, paletteCount=0 and 0 tracks; no pattern data to export)'
                $note = 'empty PAT0 clip: 0 texture names, 0 palette names, 0 tracks; no pattern data to export'
                Add-Summary 'animation' $fmt 'refused-empty-pat0' $false
            } else {
                $status = 'failed'; $group = 'exception'; $reason = $msg
                $failedRows.Add($rid + ': ' + $msg)
                Add-Summary $fam $fmt 'failed-exception' $false
            }
            $planEntries.RemoveAll([Predicate[object]]{ param($x) $x.resource_id -eq $rid }) | Out-Null
            $files.Clear(); $outputKind = ''; $outputCount = 0; $outputFiles = ''; $outputSha = ''
        }
        foreach ($f in $files) {
            $k = [string]$f.kind
            if ($checks.ContainsKey($k)) { $checks[$k] = 'pending' }
        }
        if ($status -eq 'pass' -and $checks.csv -ne 'n/a') { $checks.csv = 'pass' }
        if ($status -eq 'pass' -and $checks.json -ne 'n/a') { $checks.json = 'pass' }
        if ($status -eq 'pass' -and $checks.text -ne 'n/a') { $checks.text = 'pass' }
        if ($status -eq 'pass' -and $checks.png -ne 'n/a') { $checks.png = 'pass' }
        $verifierText = if ($status -eq 'pass') { 'python csv/json/png/struct checks pending' } else { '' }
        $manifestRows.Add([string[]]@($rid, $path, $fam, $fmt, [string]$row.Layer, $status, $group, $reason, $rawHash, [string]$entry.Size,
            [string]$entry.Offset, $headerHex, $fmt, $outputKind, [string]$outputCount, $outputFiles, $outputSha,
            $checks.csv, $checks.json, $checks.text, 'n/a', $checks.png, 'n/a', 'n/a', $verifierText, $note))
        if (($index % 250) -eq 0 -or $index -eq $ledgerRows.Count) { Write-Host ('progress ' + $index + '/' + $ledgerRows.Count + ' failed=' + $failedRows.Count) }
    }
} finally {
    $session.Dispose()
}

if ($failedRows.Count -gt 0) {
    throw ('cov-gaps proof failed rows (' + $failedRows.Count + '): ' + (($failedRows | Select-Object -First 10) -join ' | '))
}

# ---------------------------------------------------------------- independent Python verification
$planPath = Join-Path $auditRoot 'plan.json'
$resultPath = Join-Path $auditRoot 'result.json'
$planDoc = [ordered]@{ entries = @($planEntries.ToArray()) }
[IO.File]::WriteAllText($planPath, ($planDoc | ConvertTo-Json -Depth 8), (New-Object System.Text.UTF8Encoding($false)))
if ($PythonPath -eq 'py') { & py @('-3', $verifier, '--plan', $planPath, '--result', $resultPath) } else { & $PythonPath $verifier --plan $planPath --result $resultPath }
$pyExit = $LASTEXITCODE
if ($pyExit -ne 0) {
    $detail = if (Test-Path -LiteralPath $resultPath) { [IO.File]::ReadAllText($resultPath) } else { 'no result file' }
    throw ('independent Python verifier failed (exit ' + $pyExit + '): ' + $detail)
}
$verifiedText = [IO.File]::ReadAllText($resultPath)
if (-not $verifiedText.Contains('"ok": true')) { throw 'independent Python verifier reported failures' }

# Mark verified pass rows with the accepted verifier string (must end with "checks pass").
for ($i = 0; $i -lt $manifestRows.Count; $i++) {
    $cells = $manifestRows[$i]
    if ($cells[5] -eq 'pass') { $cells[24] = 'python csv/json/png/struct checks pass' }
    $manifestRows[$i] = $cells
}

[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($ManifestPath))) | Out-Null
Write-Tsv $ManifestPath $manifestHeader $manifestRows

$proofHeader = @('family','format','mechanism','pass_rows','refused_rows')
$proofRows = New-Object 'System.Collections.Generic.List[string[]]'
foreach ($key in ($summary.Keys | Sort-Object)) {
    $s = $summary[$key]
    $proofRows.Add([string[]]@($s.Family, $s.Format, $s.Kind, [string]$s.Pass, [string]$s.Refused))
}
Write-Tsv $ProofPath $proofHeader $proofRows
# Regression checks for the proved animation rules on this real-ROM manifest.
$btaSummary = $summary['animation|BTA0|LZ10+map-bta0-clip-json']
$btpSummary = $summary['animation|BTP0|refused-empty-pat0']
if ($null -eq $btaSummary -or $btaSummary.Pass -ne 14 -or $btaSummary.Refused -ne 0) { throw 'animation regression: expected 14 passing map BTA0 clips with decoded native channels' }
if ($null -eq $btpSummary -or $btpSummary.Refused -ne 5 -or $btpSummary.Pass -ne 0) { throw 'animation regression: expected 5 refused empty PAT0 clips' }
# Regression checks for the proved texture-member rules on this real-ROM manifest.
$bncgPass = $summary['texture-member|BNCG|tile-fit-bncg']
$bncgRef = $summary['texture-member|BNCG|refused-palette-bank']
$ncgrPass = $summary['texture-member|NCGR|objset-ncer-cell-png']
$ncgrRef = $summary['texture-member|NCGR|refused-obj-cell-pairing']
$bnscPass = $summary['texture-member|BNSC|tile-index-fit-screen']
$bnscRef = $summary['texture-member|BNSC|refused-pairing']
if ($null -eq $bncgPass -or $bncgPass.Pass -ne 12 -or $bncgRef.Refused -ne 136) { throw 'texture regression: expected 12 passing BNCG sheets with screen-proved bank evidence and 136 refused BNCG rows' }
if ($null -eq $ncgrPass -or $ncgrPass.Pass -ne 101 -or $ncgrRef.Refused -ne 123) { throw 'texture regression: expected 101 passing NCGR OBJ cell exports and 123 refused NCGR rows' }
if ($null -eq $bnscPass -or $bnscPass.Pass -ne 135 -or $bnscRef.Refused -ne 156) { throw 'texture regression: expected 135 passing BNSC screens and 156 refused BNSC rows' }

$passTotal = @($manifestRows | Where-Object { $_[5] -eq 'pass' }).Count
$refuseTotal = @($manifestRows | Where-Object { $_[5] -eq 'refused' }).Count
Write-Host ('cov-gaps proof complete: rows=' + $manifestRows.Count + ' pass=' + $passTotal + ' refused=' + $refuseTotal + ' manifest=' + $ManifestPath + ' proof=' + $ProofPath)
if (!$KeepAudit) { try { Remove-Item -LiteralPath $auditRoot -Recurse -Force } catch { } } else { Write-Host ('audit kept: ' + $auditRoot) }
