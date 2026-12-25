<# .SYNOPSIS
Real-ROM regression proof for the 2026-12-25 remaining code, minimap-manifest,
rom-region and unknown-row groups.

.DESCRIPTION
Reads the 42 code rows, 3 minimap-manifest rows and 1 rom-region banner row from
the canonical ledger, plus the 600 previously refused unknown rows (250 16-byte
placeholders, 265 .svn metadata files, 85 tmap/tdata sections). It materializes
every row from the pinned ROM/workspace, runs the standalone DqixCovGapExports
path, writes outputs to a temporary audit folder and checks every pass output
with an independent Python standard-library reader. The .svn rows are checked as
version-control metadata and recorded as not_applicable; placeholders, minimap
rows and tdata sections 14/15 keep named refusals.

Writes the per-row manifest (-ManifestPath) and per-family proof summary
(-ProofPath). No ROM-derived asset is written into the repository. Needs Windows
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
    [switch]$KeepAudit
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this proof script with Windows PowerShell -STA.' }
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($ManifestPath)) { $ManifestPath = Join-Path $Workbench 'export-remaining-families-manifest-2026-12-25.tsv' }
if ([string]::IsNullOrWhiteSpace($ProofPath)) { $ProofPath = Join-Path $Workbench 'export-remaining-families-proof-2026-12-25.tsv' }
if ([string]::IsNullOrWhiteSpace($AuditDir)) { $AuditDir = Join-Path $env:TEMP ('dqix-remaining-proof-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
foreach ($path in @($Inventory, $Rom, $LedgerPath)) { if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw ('Required input is missing: ' + $path) } }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw ('Prepared workspace is missing: ' + $Workspace) }
$verifier = Join-Path $PSScriptRoot 'Verify-DqixRemainingFamiliesOutputs.py'
if (!(Test-Path -LiteralPath $verifier -PathType Leaf)) { throw ('Independent verifier is missing: ' + $verifier) }
if ($null -eq ('DqixCovGapExports' -as [type])) {
    Push-Location $RepoRoot
    try { . (Join-Path $RepoRoot 'scripts\CompileAll2.ps1') } finally { Pop-Location }
}
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName Microsoft.VisualBasic

$auditRoot = [IO.Path]::GetFullPath($AuditDir)
if (Test-Path -LiteralPath $auditRoot) { Remove-Item -LiteralPath $auditRoot -Recurse -Force }
foreach ($dir in @($auditRoot, (Join-Path $auditRoot 'out'), (Join-Path $auditRoot 'stage'), (Join-Path $auditRoot 'inputs'))) { [void][IO.Directory]::CreateDirectory($dir) }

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

Write-Host ('remaining-family proof: rom=' + (Get-FileSha256 $Rom) + ' ledger=' + $LedgerPath)
$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$byId = @{}
foreach ($entry in $inv.Entries) {
    $id = [string]$entry.ResourceId
    if (!$byId.ContainsKey($id)) { $byId[$id] = $entry }
}

# Read the ledger row metadata (family, format, layer, path, content hash, size).
$ledgerMap = @{}
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($LedgerPath)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters(','); $parser.HasFieldsEnclosedInQuotes = $true; $parser.TrimWhiteSpace = $false
try {
    $header = $parser.ReadFields()
    $ci = @{}; for ($i = 0; $i -lt $header.Count; $i++) { $ci[$header[$i]] = $i }
    while (!$parser.EndOfData) {
        $f = $parser.ReadFields()
        if ($f.Count -lt $header.Count) { continue }
        $rid = [string]$f[$ci['resource_id']]
        $ledgerMap[$rid] = [pscustomobject]@{
            ResourceId = $rid; OriginalPath = [string]$f[$ci['original_path']]
            Family = [string]$f[$ci['family']]; Format = [string]$f[$ci['format']]
            Layer = [string]$f[$ci['layer']]; ContentSha256 = ([string]$f[$ci['content_sha256']]).ToLowerInvariant()
            SizeBytes = [int64]$f[$ci['size_bytes']]
        }
    }
} finally { $parser.Close() }

# Select the exact 646 rows: 42 code + 3 minimap-manifest + 1 rom-region + 600 unknown
# (250 identical 16-byte placeholders, 265 .svn rows, 85 tdata sections).
$selected = New-Object 'System.Collections.Generic.List[string]'
$unknownGroups = @{ placeholder = New-Object 'System.Collections.Generic.List[string]'; svn = New-Object 'System.Collections.Generic.List[string]'; tdata = New-Object 'System.Collections.Generic.List[string]' }
foreach ($id in ($ledgerMap.Keys | Sort-Object)) {
    $row = $ledgerMap[$id]
    if (@('code', 'minimap-manifest', 'rom-region') -contains $row.Family) { $selected.Add($id); continue }
    if ($row.Family -ne 'unknown') { continue }
    $p = $row.OriginalPath
    if ($p.Contains('.svn/')) { $unknownGroups.svn.Add($id); $selected.Add($id) }
    elseif ($p -match 'tdata\.gp2!tdata_(de|en|es|fr|it)\.pac!\d{4}\.bin$') { $unknownGroups.tdata.Add($id); $selected.Add($id) }
    elseif ($row.SizeBytes -eq 16 -and $row.ContentSha256 -eq 'a02c7a228ec02a8b994a3d4d34df006dfa47f8f70c8c496f1ed833030d7d2966') { $unknownGroups.placeholder.Add($id); $selected.Add($id) }
}
$expectedFamily = @{ 'code' = 42; 'minimap-manifest' = 3; 'rom-region' = 1 }
foreach ($fam in $expectedFamily.Keys) {
    $n = @($selected | Where-Object { $ledgerMap[$_].Family -eq $fam }).Count
    if ($n -ne [int]$expectedFamily[$fam]) { throw ('expected ' + $expectedFamily[$fam] + ' rows for ' + $fam + ', got ' + $n) }
}
if ($unknownGroups.svn.Count -ne 265 -or $unknownGroups.placeholder.Count -ne 250 -or $unknownGroups.tdata.Count -ne 85) {
    throw ('unknown group counts are svn=' + $unknownGroups.svn.Count + ' placeholder=' + $unknownGroups.placeholder.Count + ' tdata=' + $unknownGroups.tdata.Count + ', expected 265/250/85')
}
if ($selected.Count -ne 646) { throw ('selected rows ' + $selected.Count + ', expected 646') }
Write-Host ('target rows: ' + $selected.Count + ' (code 42, minimap-manifest 3, rom-region 1, unknown 600)')

$manifestHeader = @('resource_id','original_path','family','format','layer','status','refusal_group','reason','content_sha256','size_bytes','offset','header_hex','format_id','output_kind','output_count','output_files','output_sha256','check_csv','check_json','check_text','check_obj','check_png','check_gltf','check_fontbank','verifier','note')
$manifestRows = New-Object 'System.Collections.Generic.List[string[]]'
$planEntries = New-Object 'System.Collections.Generic.List[object]'
$failedRows = New-Object 'System.Collections.Generic.List[string]'
$summary = @{}

function Add-Summary([string]$family, [string]$format, [string]$kind, [string]$status) {
    $key = $family + '|' + $format + '|' + $kind
    if (!$summary.ContainsKey($key)) { $summary[$key] = @{ Family=$family; Format=$format; Kind=$kind; Pass=0; Refused=0; NotApplicable=0 } }
    if ($status -eq 'pass') { $summary[$key].Pass++ }
    elseif ($status -eq 'not_applicable') { $summary[$key].NotApplicable++ }
    else { $summary[$key].Refused++ }
}

$session = [DqixResourceAccess]::Open($Rom)
$index = 0
try {
    foreach ($rid in $selected) {
        $index++
        $row = $ledgerMap[$rid]
        $path = [string]$row.OriginalPath; $fam = [string]$row.Family; $fmt = [string]$row.Format
        $entry = $byId[$rid]
        if ($null -eq $entry) { throw ('inventory entry is missing for ' + $rid) }
        $rowDir = Join-Path (Join-Path $auditRoot 'out') ($index.ToString('D5') + '-' + (Safe-Id $rid))
        $status = 'refused'; $group = ''; $reason = ''; $outputKind = ''; $outputCount = 0; $outputFiles = ''; $outputSha = ''; $note = ''
        $checks = @{ csv='n/a'; json='n/a'; text='n/a'; png='n/a' }
        $files = New-Object 'System.Collections.Generic.List[object]'
        $headerHex = ''; $raw = $null; $rawHash = ''; $rule = ''; $planStatus = 'pass'
        try {
            $staged = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $entry, $Workspace, (Join-Path $auditRoot 'stage'))
            try { $raw = [IO.File]::ReadAllBytes($staged) } finally { try { Remove-Item -LiteralPath $staged -Force -ErrorAction SilentlyContinue } catch { } }
            if ($raw.Length -ne [int64]$entry.Size -or $raw.Length -ne [int64]$row.SizeBytes) { throw ('materialized length ' + $raw.Length + ' differs from inventory/ledger size') }
            $rawHash = Get-BytesSha256 $raw
            if ($rawHash -cne [string]$row.ContentSha256 -or $rawHash -cne ([string]$entry.SHA256).ToLowerInvariant()) { throw ('materialized SHA-256 ' + $rawHash + ' differs from ledger/inventory') }
            $headerHex = Header-Hex $raw
            $inputPath = Join-Path (Join-Path $auditRoot 'inputs') ($index.ToString('D5') + '.bin')
            [IO.File]::WriteAllBytes($inputPath, $raw)

            if ($fam -eq 'code') {
                $outDir = Join-Path $rowDir 'code'
                $result = [DqixCovGapExports]::ExportCodeArray($raw, $path, $outDir, 'member')
                $c = Join-Path $outDir 'member.c'
                if (!(Test-Path -LiteralPath $c -PathType Leaf)) { throw ('code export missing ' + $c) }
                $files.Add([pscustomobject]@{ kind='c'; path=$c })
                $status = 'pass'; $rule = 'code-c-array'; $outputKind = 'c'; $outputCount = 1
                $outputFiles = $c; $outputSha = Get-FileSha256 $c
                $checks.text = 'pass'
                $note = [string]$result.Bytes + ' byte(s) in lossless C byte array, ' + [string]$result.HexRows + ' line(s); not disassembly'
                Add-Summary $fam $fmt 'code-c-array' 'pass'
            } elseif ($fam -eq 'rom-region') {
                $outDir = Join-Path $rowDir 'banner'
                $result = [DqixCovGapExports]::ExportBanner($raw, $path, $outDir, 'banner')
                $png = Join-Path $outDir 'banner.png'; $txt = Join-Path $outDir 'banner.txt'
                foreach ($p in @($png, $txt)) { if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw ('banner export missing ' + $p) } }
                $files.Add([pscustomobject]@{ kind='png'; path=$png })
                $files.Add([pscustomobject]@{ kind='txt'; path=$txt })
                $status = 'pass'; $rule = 'nds-banner'; $outputKind = 'png+txt'; $outputCount = 2
                $outputFiles = $png + ';' + $txt; $outputSha = Get-FileSha256 $png
                $checks.png = 'pass'; $checks.text = 'pass'
                $note = '32x32 4bpp icon + 6 UTF-16LE titles; CRC16 ' + ([int]$result.Crc16).ToString('x4') + ' matches stored'
                Add-Summary $fam $fmt 'nds-banner' 'pass'
            } elseif ($fam -eq 'minimap-manifest') {
                $status = 'refused'; $group = 'minimap-no-layout'
                $reason = 'minimap-manifest refused: inventory offset ' + [string]$entry.Offset + ', header ' + $headerHex + ', format id ' + $fmt + '; no proved MBK/MAP layout in the six reference repositories; raw GPC2 member has no decoded form.'
                $note = 'no converted export; raw bytes left refused'
                Add-Summary $fam $fmt 'refused-minimap-no-layout' 'refused'
            } elseif ($fam -eq 'unknown') {
                if ($unknownGroups.svn -contains $rid) {
                    $leaf = $path.Substring($path.LastIndexOf('/') + 1)
                    $suffix = if ($leaf.EndsWith('.svn-base')) { '.svn-base' } else { $leaf }
                    if ($leaf -eq 'entries') { $norm = [Text.Encoding]::ASCII.GetString($raw).Replace("`r`n", "`n")
                        if (!($norm.Length -ge 3 -and $norm[0] -ge 0x30 -and $norm[0] -le 0x39 -and $norm.Contains("`ndir`n"))) { throw 'SVN entries content check failed' } }
                    elseif ($leaf -eq 'format') { if (!(([Text.Encoding]::ASCII.GetString($raw)).Trim() -match '^\d+$')) { throw 'SVN format content check failed' } }
                    elseif ($leaf -eq 'all-wcprops') { if (!([Text.Encoding]::ASCII.GetString($raw).StartsWith('K ') -and [Text.Encoding]::ASCII.GetString($raw).Contains('svn:'))) { throw 'SVN all-wcprops content check failed' } }
                    elseif (!$leaf.EndsWith('.svn-base')) { throw ('unexpected SVN metadata leaf ' + $leaf) }
                    $status = 'not_applicable'; $planStatus = 'not_applicable'; $rule = 'svn-metadata'; $group = 'svn-metadata'
                    $reason = 'not_applicable: path contains .svn/ and leaf is ' + $suffix + '; SVN version-control metadata, not a game asset; inventory offset ' + [string]$entry.Offset + ', header ' + $headerHex + ', format id ' + $fmt + '; rule svn-metadata.'
                    $note = 'SVN metadata suffix ' + $suffix + '; content check pass; not an asset'
                    Add-Summary 'unknown' $fmt 'svn-metadata-not-applicable' 'not_applicable'
                } elseif ($unknownGroups.placeholder -contains $rid) {
                    $expected = '00000000100000000000000000000000'
                    $hexAll = ([BitConverter]::ToString($raw)).Replace('-', '').ToLowerInvariant()
                    if ($raw.Length -ne 16 -or $hexAll -cne $expected) { throw ('placeholder bytes differ from the proved 16-byte headered empty container: ' + $hexAll) }
                    $status = 'refused'; $group = 'placeholder-16b'
                    $reason = 'placeholder refused: headered 16-byte empty container, not zero-length and not all-zero; exact bytes ' + $expected + ' (u32 0,16,0,0); no payload to export; inventory offset ' + [string]$entry.Offset + ', header ' + $headerHex + ', format id ' + $fmt + '.'
                    $note = 'empty placeholder record; no payload'
                    Add-Summary 'unknown' $fmt 'refused-placeholder-16b' 'refused'
                } else {
                    $outDir = Join-Path $rowDir 'tdata'
                    $section = [int]([IO.Path]::GetFileNameWithoutExtension($path.Substring($path.LastIndexOf('!') + 1)))
                    try {
                        $result = [DqixCovGapExports]::ExportTdata($raw, $path, $outDir, 'section')
                        $csv = Join-Path $outDir 'section.csv'; $json = Join-Path $outDir 'section.json'
                        foreach ($p in @($csv, $json)) { if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw ('tdata export missing ' + $p) } }
                        $files.Add([pscustomobject]@{ kind='csv'; path=$csv })
                        $files.Add([pscustomobject]@{ kind='json'; path=$json })
                        $status = 'pass'; $rule = 'tdata-record-table'; $outputKind = 'csv+json'; $outputCount = 2
                        $outputFiles = $csv + ';' + $json; $outputSha = Get-FileSha256 $json
                        $checks.csv = 'pass'; $checks.json = 'pass'
                        $textNote = ''; if ($result.TextFields -gt 0) { $textNote = ', ' + [string]$result.TextFields + ' text field(s)' }
                        $note = 'section ' + [string]$result.Section + ' ' + $result.Shape + ' shape, ' + [string]$result.Count + ' record(s), stride ' + [string]$result.RecordSize + $textNote
                        Add-Summary 'unknown' $fmt 'tdata-record-table' 'pass'
                    } catch {
                        $msg = $_.Exception.Message
                        $ref = $msg.IndexOf('refused:')
                        if ($ref -ge 0) {
                            $msg = $msg.Substring($ref)
                            $status = 'refused'; $group = 'tdata-unproved-section-14-15'
                            $reason = $msg + ' inventory offset ' + [string]$entry.Offset + ', header ' + $headerHex + ', format id ' + $fmt + '.'
                            $note = 'tdata section ' + [string]$section + ' kept refused'
                            Add-Summary 'unknown' $fmt 'refused-tdata-unproved-section' 'refused'
                        } else { throw }
                    }
                }
            } else { throw ('unexpected selected family ' + $fam) }

            if ($status -eq 'pass' -or $status -eq 'not_applicable') {
                $planEntries.Add([pscustomobject]@{
                    resource_id = $rid; family = $fam; format = $fmt; rule = $rule; status = $planStatus
                    original_path = $path; input_path = $inputPath; input_sha256 = $rawHash
                    files = @($files.ToArray())
                })
            }
        } catch {
            $failedRows.Add($rid + ': ' + $_.Exception.Message)
            $reason = $_.Exception.Message
        }
        $verifierText = if ($status -eq 'pass') { 'python remaining-family checks pending' } elseif ($status -eq 'not_applicable') { 'rule checks pass' } else { '' }
        $manifestRows.Add([string[]]@($rid, $path, $fam, $fmt, [string]$row.Layer, $status, $group, $reason, $rawHash, [string]$entry.Size,
            [string]$entry.Offset, $headerHex, $fmt, $outputKind, [string]$outputCount, $outputFiles, $outputSha,
            $checks.csv, $checks.json, $checks.text, 'n/a', $checks.png, 'n/a', 'n/a', $verifierText, $note))
        if (($index % 100) -eq 0 -or $index -eq $selected.Count) { Write-Host ('progress ' + $index + '/' + $selected.Count + ' failed=' + $failedRows.Count) }
    }
} finally {
    $session.Dispose()
}

if ($failedRows.Count -gt 0) {
    throw ('remaining-family proof failed rows (' + $failedRows.Count + '): ' + (($failedRows | Select-Object -First 10) -join ' | '))
}

# ---------------------------------------------------------------- independent Python verification
$planPath = Join-Path $auditRoot 'plan.json'
$resultPath = Join-Path $auditRoot 'result.json'
$planDoc = [ordered]@{ entries = @($planEntries.ToArray()) }
[IO.File]::WriteAllText($planPath, ($planDoc | ConvertTo-Json -Depth 10), (New-Object System.Text.UTF8Encoding($false)))
if ($PythonPath -eq 'py') { & py @('-3', $verifier, '--plan', $planPath, '--result', $resultPath) } else { & $PythonPath $verifier --plan $planPath --result $resultPath }
$pyExit = $LASTEXITCODE
if ($pyExit -ne 0) {
    $detail = if (Test-Path -LiteralPath $resultPath) { [IO.File]::ReadAllText($resultPath) } else { 'no result file' }
    throw ('independent Python verifier failed (exit ' + $pyExit + '): ' + $detail)
}
$verifiedText = [IO.File]::ReadAllText($resultPath)
if (-not $verifiedText.Contains('"ok": true')) { throw 'independent Python verifier reported failures' }
for ($i = 0; $i -lt $manifestRows.Count; $i++) {
    $cells = $manifestRows[$i]
    if ($cells[5] -eq 'pass') { $cells[24] = 'python remaining-family checks pass' }
    $manifestRows[$i] = $cells
}

[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($ManifestPath))) | Out-Null
Write-Tsv $ManifestPath $manifestHeader $manifestRows

$proofHeader = @('family','format','mechanism','pass_rows','refused_rows','not_applicable_rows')
$proofRows = New-Object 'System.Collections.Generic.List[string[]]'
foreach ($key in ($summary.Keys | Sort-Object)) {
    $s = $summary[$key]
    $proofRows.Add([string[]]@($s.Family, $s.Format, $s.Kind, [string]$s.Pass, [string]$s.Refused, [string]$s.NotApplicable))
}
Write-Tsv $ProofPath $proofHeader $proofRows

# Hard regression checks for the real-ROM groups.
$passTotal = 0; $refuseTotal = 0; $naTotal = 0
foreach ($s in $summary.Values) { $passTotal += $s.Pass; $refuseTotal += $s.Refused; $naTotal += $s.NotApplicable }
if ($manifestRows.Count -ne 646 -or $passTotal -ne 118 -or $refuseTotal -ne 263 -or $naTotal -ne 265) {
    throw ('remaining-family totals rows/pass/refused/not_applicable=' + $manifestRows.Count + '/' + $passTotal + '/' + $refuseTotal + '/' + $naTotal + ', expected 646/118/263/265')
}
foreach ($pair in @(@('code-c-array', 42), @('nds-banner', 1), @('tdata-record-table', 75))) {
    $sum = 0
    foreach ($key in $summary.Keys) { if ($key.EndsWith('|' + $pair[0])) { $sum += [int]$summary[$key].Pass } }
    if ($sum -ne [int]$pair[1]) { throw ('regression: expected ' + $pair[1] + ' pass rows for ' + $pair[0] + ', got ' + $sum) }
}
foreach ($pair in @(@('refused-minimap-no-layout', 3, 'Refused'), @('refused-placeholder-16b', 250, 'Refused'), @('refused-tdata-unproved-section', 10, 'Refused'), @('svn-metadata-not-applicable', 265, 'NotApplicable'))) {
    $sum = 0
    foreach ($key in $summary.Keys) { if ($key.EndsWith('|' + $pair[0])) { $sum += [int]$summary[$key][$pair[2]] } }
    if ($sum -ne [int]$pair[1]) { throw ('regression: expected ' + $pair[1] + ' rows for ' + $pair[0] + ', got ' + $sum) }
}
Write-Host ('remaining-family proof complete: rows=' + $manifestRows.Count + ' pass=' + $passTotal + ' refused=' + $refuseTotal + ' not_applicable=' + $naTotal + ' manifest=' + $ManifestPath + ' proof=' + $ProofPath)
if (!$KeepAudit) { try { Remove-Item -LiteralPath $auditRoot -Recurse -Force } catch { } } else { Write-Host ('audit kept: ' + $auditRoot) }
