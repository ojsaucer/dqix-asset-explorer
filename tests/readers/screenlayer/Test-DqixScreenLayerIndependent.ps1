# Independent Agent 4 review check for the LI5 screen-layer reader and panel.
# Read-only over the accepted workspace and canonical inventory. Resolves all 38
# screen-layer occurrences, decodes the header, layer records, middle records,
# name slots and tail independently, then compares every output row with
# DqixScreenLayerPreview and DqixScreenLayerPreviewPanel.
# Writes only a temporary PNG under -TestRoot. Needs Windows PowerShell -STA.
[CmdletBinding()]
param(
    [string]$Workspace = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'),
    [string]$Inventory = (Join-Path $env:TEMP 'v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'),
    [string]$TestRoot,
    [string]$Root
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-screenlayer-review-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if (!$Root) { $Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path }
$Root = (Resolve-Path $Root).Path
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
if (!(Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Inventory not found: $Inventory" }
$unpacked = Join-Path $Workspace 'UNPACKED'
if (!(Test-Path -LiteralPath $unpacked -PathType Container)) { throw "UNPACKED folder not found: $unpacked" }
$expectedInventorySha = '7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802'

$script:passed = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:passed++
}
function Get-Sha256File([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Get-Sha256Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-U16([byte[]]$B, [int]$At) {
    return ([int]$B[$At] -bor ([int]$B[$At + 1] -shl 8))
}
function Get-U32([byte[]]$B, [int]$At) {
    return ([uint32]$B[$At] -bor ([uint32]$B[$At + 1] -shl 8) -bor ([uint32]$B[$At + 2] -shl 16) -bor ([uint32]$B[$At + 3] -shl 24))
}
function Set-U32([byte[]]$B, [int]$At, [uint32]$V) {
    $B[$At] = [byte]($V -band 0xFF)
    $B[$At + 1] = [byte](($V -shr 8) -band 0xFF)
    $B[$At + 2] = [byte](($V -shr 16) -band 0xFF)
    $B[$At + 3] = [byte](($V -shr 24) -band 0xFF)
}
function Invariant([uint32]$V) { return $V.ToString([Globalization.CultureInfo]::InvariantCulture) }
function InvariantI([int]$V) { return $V.ToString([Globalization.CultureInfo]::InvariantCulture) }
function HexOffset([int]$V) { return '0x' + $V.ToString('X4', [Globalization.CultureInfo]::InvariantCulture) }
function Ascii-Preview([byte[]]$B, [int]$At, [int]$Length) {
    $sb = New-Object Text.StringBuilder
    for ($i = 0; $i -lt $Length; $i++) {
        $v = $B[$At + $i]
        if ($v -ge 0x20 -and $v -le 0x7E) { [void]$sb.Append([char]$v) } else { [void]$sb.Append('.') }
    }
    return $sb.ToString()
}
function Decode-Name([byte[]]$Slice) {
    if ($Slice.Length -eq 0) { return @{ Name = ''; Encoding = 'empty' } }
    $ascii = $true
    foreach ($v in $Slice) { if ($v -lt 0x20 -or $v -gt 0x7E) { $ascii = $false; break } }
    if ($ascii) { return @{ Name = [Text.Encoding]::ASCII.GetString($Slice); Encoding = 'ascii' } }
    try {
        $sjis = [Text.Encoding]::GetEncoding(932)
        $text = $sjis.GetString($Slice)
        $back = $sjis.GetBytes($text)
        if ($back.Length -eq $Slice.Length) {
            $same = $true
            for ($i = 0; $i -lt $back.Length; $i++) { if ($back[$i] -ne $Slice[$i]) { $same = $false; break } }
            if ($same -and $text.Length -gt 0) { return @{ Name = $text; Encoding = 'shift-jis' } }
        }
    } catch { }
    return @{ Name = ('raw:' + [BitConverter]::ToString($Slice)); Encoding = 'unknown' }
}
function New-RecordRow([string]$Kind, [int]$Index, [int]$Offset, [int[]]$Values, [int]$Count, [byte[]]$Bytes, [int]$ByteLength) {
    $row = New-Object string[] 24
    for ($c = 0; $c -lt 24; $c++) { $row[$c] = '' }
    $row[0] = $Kind
    $row[1] = InvariantI $Index
    $row[2] = HexOffset $Offset
    for ($c = 0; $c -lt $Count; $c++) { $row[3 + $c] = InvariantI ([int]$Values[$c]) }
    $row[23] = Ascii-Preview $Bytes $Offset $ByteLength
    return ,$row
}
function Get-DecodedLayer([byte[]]$B) {
    $tableEnd = [int](Get-U32 $B 0x0C)
    $nameStart = [int](Get-U32 $B 0x10)
    $tailStart = [int](Get-U32 $B 0x14)
    $layerCount = [int](Get-U32 $B 0x18)
    $middleCount = ($nameStart - $tableEnd) / 40
    $nameSlots = ($tailStart - $nameStart) / 32
    $layerValues = New-Object 'System.Collections.Generic.List[object]'
    $middleValues = New-Object 'System.Collections.Generic.List[object]'
    $rows = New-Object 'System.Collections.Generic.List[object]'
    for ($i = 0; $i -lt $layerCount; $i++) {
        $at = 28 + 28 * $i
        $values = New-Object int[] 14
        for ($c = 0; $c -lt 14; $c++) { $values[$c] = Get-U16 $B ($at + 2 * $c) }
        $layerValues.Add($values)
        $rows.Add((New-RecordRow 'layer' $i $at $values 14 $B 28))
    }
    for ($i = 0; $i -lt $middleCount; $i++) {
        $at = $tableEnd + 40 * $i
        $values = New-Object int[] 20
        for ($c = 0; $c -lt 20; $c++) { $values[$c] = Get-U16 $B ($at + 2 * $c) }
        $middleValues.Add($values)
        $rows.Add((New-RecordRow 'middle' $i $at $values 20 $B 40))
    }
    $names = New-Object 'System.Collections.Generic.List[string]'
    $encodings = New-Object 'System.Collections.Generic.List[string]'
    for ($i = 0; $i -lt $nameSlots; $i++) {
        $at = $nameStart + 32 * $i
        $end = $at
        while ($end -lt $at + 32 -and $end -lt $B.Length -and $B[$end] -ne 0) { $end++ }
        $slice = New-Object byte[] ($end - $at)
        [Array]::Copy($B, $at, $slice, 0, $slice.Length)
        $decoded = Decode-Name $slice
        $names.Add([string]$decoded.Name)
        $encodings.Add([string]$decoded.Encoding)
    }
    $tail = New-Object 'System.Collections.Generic.List[int]'
    for ($at = $tailStart; $at + 1 -lt $B.Length; $at += 2) { $tail.Add((Get-U16 $B $at)) }
    return @{
        TableEnd = $tableEnd; NameStart = $nameStart; TailStart = $tailStart
        LayerCount = $layerCount; MiddleCount = $middleCount; NameSlots = $nameSlots
        TailCount = ($B.Length - $tailStart) / 2
        LayerValues = $layerValues; MiddleValues = $middleValues
        Rows = $rows; Names = $names; Encodings = $encodings; TailValues = $tail
    }
}
function Normalize-Path([string]$p) {
    $s = [string]$p
    $s = $s.Replace('\', '/').Replace('!', '/')
    while ($s.StartsWith('/')) { $s = $s.Substring(1) }
    return $s
}
function Find-Member([byte[]]$ArchiveBytes, [string]$Source, [string]$Wanted, [int]$Depth) {
    if ($null -eq $ArchiveBytes -or $Depth -gt 8 -or [string]::IsNullOrEmpty($Wanted)) { return $null }
    $entries = @([DqixArchiveTree]::Read($ArchiveBytes, $Source))
    foreach ($e in $entries) { if ((Normalize-Path $e.Path) -ieq $Wanted) { return ,$e.Data } }
    $slash = $Wanted.IndexOf('/')
    if ($slash -gt 0) {
        $first = $Wanted.Substring(0, $slash)
        $rest = $Wanted.Substring($slash + 1)
        foreach ($e in $entries) {
            $ep = Normalize-Path $e.Path
            if ($ep -ieq $first -or $ep.EndsWith('/' + $first, [StringComparison]::OrdinalIgnoreCase)) {
                $found = Find-Member $e.Data $e.Path $rest ($Depth + 1)
                if ($null -ne $found) { return ,$found }
            }
        }
        return $null
    }
    foreach ($e in $entries) {
        $ep = Normalize-Path $e.Path
        if ($ep.EndsWith('/' + $Wanted, [StringComparison]::OrdinalIgnoreCase)) { return ,$e.Data }
    }
    foreach ($e in $entries) {
        $ep = Normalize-Path $e.Path
        $looks = $e.IsArchive -or $e.Signature -eq 'PAC' -or $ep.EndsWith('.pac', [StringComparison]::OrdinalIgnoreCase) -or $ep.EndsWith('.gp2', [StringComparison]::OrdinalIgnoreCase) -or $ep.EndsWith('.gpc', [StringComparison]::OrdinalIgnoreCase)
        if (!$looks) { continue }
        $found = Find-Member $e.Data $e.Path $Wanted ($Depth + 1)
        if ($null -ne $found) { return ,$found }
    }
    return $null
}
function Get-PanelControl([object]$Panel, [string]$Name) {
    foreach ($control in $Panel.Controls) {
        if ([string]$control.Name -eq $Name) { return $control }
    }
    return $null
}
function Test-Refused([byte[]]$Bytes, [string]$Name, [string]$Pattern) {
    $p = [DqixScreenLayerPreview]::Read($Bytes, $Name)
    $cleared = ($p.Status -eq 'refused' -and $p.Rows.Count -eq 0 -and $p.Columns.Count -eq 0 -and $p.LayerRecordValues.Count -eq 0 -and $p.MiddleRecordValues.Count -eq 0 -and $p.Names.Count -eq 0 -and $p.NameEncodings.Count -eq 0 -and $p.TailValues.Count -eq 0 -and $p.LayerCount -eq 0 -and $p.MiddleCount -eq 0 -and $p.NameSlots -eq 0 -and $p.TailCount -eq 0 -and $p.Records -eq 0)
    Assert ("$Name is refused and cleared") ($cleared -and $p.Reason -eq $Pattern)
    return $p
}

Assert 'canonical inventory SHA-256 matches the audit document' ((Get-Sha256File $Inventory) -eq $expectedInventorySha)

$rows = New-Object 'System.Collections.Generic.List[object]'
foreach ($line in [IO.File]::ReadLines($Inventory)) {
    if ($line.IndexOf('"ResourceCategory":"screen-layer"') -lt 0) { continue }
    $clean = $line.Trim()
    if ($clean.EndsWith(',')) { $clean = $clean.Substring(0, $clean.Length - 1) }
    $rows.Add(($clean | ConvertFrom-Json))
}
Assert 'inventory lists 38 screen-layer rows' ($rows.Count -eq 38)
$byOrig = @{}
$byId = @{}
foreach ($row in $rows) {
    $orig = [string]$row.OriginalPath
    $name = [string]$row.OriginalFilename
    $id = [string]$row.ResourceId
    Assert ("$name inventory row is unique and screen-layer/LI5") (-not $byOrig.ContainsKey($orig) -and -not $byId.ContainsKey($id) -and [string]$row.ResourceCategory -eq 'screen-layer' -and [string]$row.DetectedFormat -eq 'LI5' -and [string]$row.ParsingStatus -eq 'validated' -and [string]$row.IdentificationStatus -eq 'identified' -and [string]$row.Signature -eq '0x4C493500' -and [string]$row.ParseMessage -eq '')
    $byOrig[$orig] = $row
    $byId[$id] = $row
}
Assert 'inventory has the loose lay_iie row and five four-slot lay_rrb rows' ($byOrig.ContainsKey('data/data/ani/lay_iie.lia') -and @($rows | Where-Object { ([string]$_.OriginalPath) -match '^data/data/ani/lay_rrb\.gp2!lay_rrb_(it|fr|en|de|es)\.lia$' }).Count -eq 5)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if ($null -eq ('DqixScreenLayerPreview' -as [type]) -or $null -eq ('DqixScreenLayerPreviewPanel' -as [type]) -or $null -eq ('DqixArchiveTree' -as [type])) {
    . (Join-Path $Root 'scripts\CompileAll2.ps1')
}
if ($null -eq ('DqixScreenLayerPreview' -as [type]) -or $null -eq ('DqixScreenLayerPreviewPanel' -as [type]) -or $null -eq ('DqixArchiveTree' -as [type])) {
    throw 'DqixScreenLayerPreview, DqixScreenLayerPreviewPanel and DqixArchiveTree are not compiled from the reviewed tree.'
}

# Independent resolution of all 38 rows from the accepted workspace.
$rawByOrig = @{}
$hashByOrig = @{}
$extractOk = 0
foreach ($row in $rows) {
    $orig = [string]$row.OriginalPath
    $bytes = $null
    if ($orig.IndexOf('!') -lt 0) {
        $loosePath = Join-Path $unpacked ($orig.Replace('/', '\'))
        if (Test-Path -LiteralPath $loosePath -PathType Leaf) { $bytes = [IO.File]::ReadAllBytes($loosePath) }
    } else {
        $parts = $orig.Split('!')
        $archivePath = Join-Path $unpacked ($parts[0].Replace('/', '\'))
        if (Test-Path -LiteralPath $archivePath -PathType Leaf) {
            $archiveBytes = [IO.File]::ReadAllBytes($archivePath)
            $wantedParts = @()
            for ($i = 1; $i -lt $parts.Length; $i++) { $wantedParts += $parts[$i] }
            $bytes = Find-Member $archiveBytes $archivePath (Normalize-Path ($wantedParts -join '/')) 0
        }
    }
    if ($null -eq $bytes -or [int]$bytes.Length -ne [int]$row.Size) { continue }
    $hash = Get-Sha256Bytes $bytes
    if ($hash -ne ([string]$row.SHA256).ToLowerInvariant()) { continue }
    $rawByOrig[$orig] = $bytes
    $hashByOrig[$orig] = $hash
    $extractOk++
}
Assert 'all 38 screen-layer occurrences resolve with inventory size and SHA-256' ($extractOk -eq 38 -and $rawByOrig.Count -eq 38)

$expectedColumns = @('kind', 'index', 'offset', 'u00', 'u01', 'u02', 'u03', 'u04', 'u05', 'u06', 'u07', 'u08', 'u09', 'u10', 'u11', 'u12', 'u13', 'u14', 'u15', 'u16', 'u17', 'u18', 'u19', 'text')
$parsed = 0
$refused = 0
$totalLayers = 0
$totalMiddle = 0
$totalNames = 0
$totalTail = 0
$totalRows = 0
$cellComparisons = 0
$badMetadata = 0
$badColumns = 0
$badRows = 0
$badValues = 0
$badNames = 0
$badTail = 0
$badNote = 0
$maxRows = 0
$fourSlotCount = 0
$twoSlotCount = 0
$previews = @{}
foreach ($row in $rows) {
    $orig = [string]$row.OriginalPath
    $name = [string]$row.OriginalFilename
    $bytes = $rawByOrig[$orig]
    $hash = $hashByOrig[$orig]
    $raw = Get-DecodedLayer $bytes
    $p = [DqixScreenLayerPreview]::Read($bytes, $name)
    Assert ("$orig parses OK") ($p.Status -eq 'ok' -and $p.Reason -eq '' -and $p.SourceName -eq $name)
    if ($p.Status -ne 'ok') { $refused++; continue }
    $parsed++
    $previews[$orig] = $p
    $wantRows = $raw.LayerCount + $raw.MiddleCount
    if ($p.Family -ne 'screen-layer' -or $p.StoredLength -ne $bytes.Length -or $p.DecodedLength -ne $bytes.Length -or $p.SourceSHA256 -ne $hash -or $p.LayerCount -ne $raw.LayerCount -or $p.MiddleCount -ne $raw.MiddleCount -or $p.NameSlots -ne $raw.NameSlots -or $p.TailCount -ne $raw.TailCount -or $p.Records -ne $wantRows -or $p.LayerTableEnd -ne $raw.TableEnd -or $p.NameBlockStart -ne $raw.NameStart -or $p.TailStart -ne $raw.TailStart) { $badMetadata++ }
    $colsOk = ($p.Columns.Count -eq 24 -and $p.ColumnWidths.Count -eq 24)
    if ($colsOk) {
        for ($c = 0; $c -lt 24; $c++) {
            if ($p.Columns[$c] -cne $expectedColumns[$c] -or $p.ColumnWidths[$c] -le 0) { $colsOk = $false }
        }
    }
    if (-not $colsOk) { $badColumns++ }
    $noteOk = ($p.Layout -match '28-byte layer records' -and $p.Layout -match '40-byte middle records' -and $p.Layout -match '32-byte name slots' -and $p.Layout -match 'u16 tail' -and $p.RenderLimits -match 'no layer is drawn' -and $p.RenderLimits -match 'no palette/graphics join' -and $p.Note -match 'a106274e8358f70e2f37ddad5edafc97205ac1cf' -and $p.Note -match 'b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7' -and $p.Note -match 'd2198899ca8f5469e8d72eabc90b93c63cb3de6d' -and $p.Note -match '51dc7350d74e75c1ff252ae351fd226a90908842' -and $p.Note -match '052943b8ee519cea23e8d48d0baac214b489c8f3' -and $p.Note -match '49060dd7f1f44797264d44a157acfa60bfc13ab4' -and $p.Note -match 'No LI5 or .lia parser')
    if (-not $noteOk) { $badNote++ }
    if ($p.Describe() -notmatch 'LI5 screen layers' -or $p.Describe() -notmatch ([string]$p.LayerCount + ' layer record') -or $p.Describe() -notmatch ([string]$p.MiddleCount + ' middle record') -or $p.Describe() -notmatch ([string]$p.NameSlots + ' name slot') -or $p.Describe() -notmatch ([string]$p.TailCount + ' tail u16') -or $p.Describe() -notmatch 'no layer is drawn') { $badMetadata++ }
    if ($p.LayerRecordValues.Count -ne $raw.LayerValues.Count) { $badValues++ } else {
        for ($i = 0; $i -lt $raw.LayerValues.Count; $i++) {
            $got = $p.LayerRecordValues[$i]; $want = $raw.LayerValues[$i]
            if ($got.Length -ne 14) { $badValues++; continue }
            for ($c = 0; $c -lt 14; $c++) { if ($got[$c] -ne $want[$c]) { $badValues++ } }
        }
    }
    if ($p.MiddleRecordValues.Count -ne $raw.MiddleValues.Count) { $badValues++ } else {
        for ($i = 0; $i -lt $raw.MiddleValues.Count; $i++) {
            $got = $p.MiddleRecordValues[$i]; $want = $raw.MiddleValues[$i]
            if ($got.Length -ne 20) { $badValues++; continue }
            for ($c = 0; $c -lt 20; $c++) { if ($got[$c] -ne $want[$c]) { $badValues++ } }
        }
    }
    if ($p.Names.Count -ne $raw.Names.Count -or $p.NameEncodings.Count -ne $raw.Encodings.Count) { $badNames++ } else {
        for ($i = 0; $i -lt $raw.Names.Count; $i++) {
            if ($p.Names[$i] -cne $raw.Names[$i] -or $p.NameEncodings[$i] -cne $raw.Encodings[$i]) { $badNames++ }
        }
    }
    if ($p.TailValues.Count -ne $raw.TailValues.Count) { $badTail++ } else {
        for ($i = 0; $i -lt $raw.TailValues.Count; $i++) { if ($p.TailValues[$i] -ne $raw.TailValues[$i]) { $badTail++ } }
    }
    if ($p.Rows.Count -ne $raw.Rows.Count) { $badRows += [Math]::Abs($p.Rows.Count - $raw.Rows.Count) + 1 } else {
        for ($r = 0; $r -lt $p.Rows.Count; $r++) {
            $got = $p.Rows[$r]; $want = $raw.Rows[$r]
            if ($got.Length -ne 24) { $badRows++; continue }
            for ($c = 0; $c -lt 24; $c++) {
                $cellComparisons++
                if ($got[$c] -cne $want[$c]) { $badRows++ }
            }
        }
    }
    $totalLayers += $p.LayerCount
    $totalMiddle += $p.MiddleCount
    $totalNames += $p.NameSlots
    $totalTail += $p.TailCount
    $totalRows += $p.Rows.Count
    if ($p.Rows.Count -gt $maxRows) { $maxRows = $p.Rows.Count }
    if ($p.NameSlots -eq 4) { $fourSlotCount++ } elseif ($p.NameSlots -eq 2) { $twoSlotCount++ }
}

Assert 'all 38 screen-layer rows parse and none are refused' ($parsed -eq 38 -and $refused -eq 0)
Assert '1,290 layer records, 974 middle records, 86 name slots and 974 tail values total' ($totalLayers -eq 1290 -and $totalMiddle -eq 974 -and $totalNames -eq 86 -and $totalTail -eq 974 -and $totalRows -eq 2264)
Assert 'all 2,264 grid rows and 24 cells per row match the independent raw decode' ($totalRows -eq 2264 -and $cellComparisons -eq 2264 * 24 -and $badRows -eq 0)
Assert 'all 38 previews have exact metadata, 24 columns and positive widths' ($badMetadata -eq 0 -and $badColumns -eq 0 -and $badNote -eq 0)
Assert 'all raw layer and middle values, names and tail values match' ($badValues -eq 0 -and $badNames -eq 0 -and $badTail -eq 0)
Assert '33 two-slot and 5 four-slot members are present' ($twoSlotCount -eq 33 -and $fourSlotCount -eq 5)
Assert 'maximum grid size is 99 rows at lay_iie.lia' ($maxRows -eq 99 -and $previews['data/data/ani/lay_iie.lia'].Rows.Count -eq 99)

$expectedFour = @('data/data/ani/lay_rrb.gp2!lay_rrb_it.lia', 'data/data/ani/lay_rrb.gp2!lay_rrb_fr.lia', 'data/data/ani/lay_rrb.gp2!lay_rrb_en.lia', 'data/data/ani/lay_rrb.gp2!lay_rrb_de.lia', 'data/data/ani/lay_rrb.gp2!lay_rrb_es.lia')
foreach ($path in $expectedFour) {
    Assert ("four-slot member " + $path) ($previews.ContainsKey($path) -and $previews[$path].NameSlots -eq 4 -and $previews[$path].Names.Count -eq 4)
}

$layIie = $previews['data/data/ani/lay_iie.lia']
$layIieName0 = -join ([char]0x4EEE, [char]0x305D, [char]0x3046, [char]0x3073)
Assert 'lay_iie.lia has the recorded SHA-256 and 3,452-byte size' ($hashByOrig['data/data/ani/lay_iie.lia'] -eq '2958504d5610b00158a88814ba1ea35b32a706c7a2d74bcc3acda8e381fcef23' -and $rawByOrig['data/data/ani/lay_iie.lia'].Length -eq 3452)
Assert 'lay_iie.lia has 57 layers, 42 middle records, 2 names and 42 tail values' ($layIie.LayerCount -eq 57 -and $layIie.MiddleCount -eq 42 -and $layIie.NameSlots -eq 2 -and $layIie.TailCount -eq 42 -and $layIie.LayerTableEnd -eq 1624 -and $layIie.NameBlockStart -eq 3304 -and $layIie.TailStart -eq 3368)
Assert 'lay_iie.lia names decode to the Shift-JIS name and tmp' ($layIie.Names[0] -ceq $layIieName0 -and $layIie.Names[1] -ceq 'tmp' -and $layIie.NameEncodings[0] -eq 'shift-jis' -and $layIie.NameEncodings[1] -eq 'ascii')
$definePreview = 0
foreach ($r in $layIie.Rows) {
    if ($r[0] -eq 'middle' -and $r[23] -match '#define LAY_') { $definePreview++ }
}
Assert 'lay_iie.lia middle rows show #define LAY_ text previews' ($definePreview -gt 0)

# Named refusals, including every refusal the document lists.
$base = $rawByOrig['data/data/ani/lay_iie.lia']
$p = Test-Refused $null 'missing.lia' 'refused: no bytes.'
Assert 'null refusal keeps the name' ($p.SourceName -eq 'missing.lia')
[byte[]]$shortBytes = New-Object byte[] 27
$p = [DqixScreenLayerPreview]::Read($shortBytes, 'short.lia')
Assert '27-byte member is refused as shorter than the 28-byte header' ($p.Status -eq 'refused' -and $p.Rows.Count -eq 0 -and $p.Reason -eq 'refused: member length 27 is shorter than the 28-byte header.')
[byte[]]$badMagic = [byte[]]$base.Clone(); $badMagic[0] = [byte][char]'X'
$null = Test-Refused $badMagic 'bad-magic.lia' 'refused: no LI5\0 magic.'
[byte[]]$badTag = [byte[]]$base.Clone(); $badTag[8] = [byte][char]'X'
$null = Test-Refused $badTag 'bad-tag.lia' 'refused: no NDS\0 tag.'
[byte[]]$badHeader = [byte[]]$base.Clone(); Set-U32 $badHeader 4 27
$null = Test-Refused $badHeader 'bad-header.lia' 'refused: header size 27 is not 28.'
[byte[]]$zeroCount = [byte[]]$base.Clone(); Set-U32 $zeroCount 0x18 0
$null = Test-Refused $zeroCount 'zero-count.lia' 'refused: layer count 0 is out of range.'
[byte[]]$hugeCount = [byte[]]$base.Clone(); Set-U32 $hugeCount 0x18 4097
$null = Test-Refused $hugeCount 'huge-count.lia' 'refused: layer count 4097 is out of range.'
[byte[]]$badEnd = [byte[]]$base.Clone(); Set-U32 $badEnd 0x0C 1625
$null = Test-Refused $badEnd 'bad-end.lia' 'refused: layer table ends at 1624 but the next block is at 1625.'
[byte[]]$descending = [byte[]]$base.Clone(); Set-U32 $descending 0x10 1623
$null = Test-Refused $descending 'descending.lia' 'refused: block offsets are not ascending inside the file.'
[byte[]]$outside = [byte[]]$base.Clone(); Set-U32 $outside 0x14 3454
$null = Test-Refused $outside 'outside.lia' 'refused: block offsets are not ascending inside the file.'
[byte[]]$badMiddle = [byte[]]$base.Clone(); Set-U32 $badMiddle 0x10 1625
$null = Test-Refused $badMiddle 'bad-middle.lia' 'refused: middle block is 1 bytes, not a multiple of 40.'
[byte[]]$badNames = [byte[]]$base.Clone(); Set-U32 $badNames 0x14 3369
$null = Test-Refused $badNames 'bad-names.lia' 'refused: the name block is empty or not a positive multiple of 32 (65 bytes).'
[byte[]]$zeroNames = [byte[]]$base.Clone(); Set-U32 $zeroNames 0x14 3304
$zeroNamePreview = [DqixScreenLayerPreview]::Read($zeroNames, 'zero-names.lia')
Assert 'empty name block is refused with a named name-block reason' ($zeroNamePreview.Status -eq 'refused' -and $zeroNamePreview.Rows.Count -eq 0 -and $zeroNamePreview.Reason -eq 'refused: the name block is empty or not a positive multiple of 32 (0 bytes).')
[byte[]]$oddTail = New-Object byte[] 3453
[Array]::Copy($base, 0, $oddTail, 0, $base.Length)
$null = Test-Refused $oddTail 'odd-tail.lia' 'refused: tail is an odd number of bytes.'
$p = [DqixScreenLayerPreview]::Refuse('x.lia', 'refused: test')
Assert 'Refuse keeps its name, reason and refusal description' ($p.Status -eq 'refused' -and $p.SourceName -eq 'x.lia' -and $p.Reason -eq 'refused: test' -and $p.Describe() -eq 'LI5 screen-layer refused: refused: test')

# Headless panel over real data and all three documented ShowMember forms.
$panel = New-Object DqixScreenLayerPreviewPanel
Assert 'RequiredControls lists the three panel controls' (([DqixScreenLayerPreviewPanel]::RequiredControls -join ',') -ceq 'ScreenLayerPreviewGrid,ScreenLayerPreviewSummary,ScreenLayerPreviewStatus')
$report = $panel.ControlReport()
Assert 'ControlReport names controls, reader, renderer and export' ($report -match 'ScreenLayerPreviewGrid' -and $report -match 'ScreenLayerPreviewSummary' -and $report -match 'ScreenLayerPreviewStatus' -and $report -match 'DqixScreenLayerPreview\.Read' -and $report -match 'DqixScreenLayerPreview\.RenderTableBitmap' -and $report -match 'DqixScreenLayerPreviewPanel\.ExportDisplayed')
Assert 'MissingControls is empty for the live panel' ([DqixScreenLayerPreviewPanel]::MissingControls($report).Count -eq 0)
Assert 'MissingControls lists all three for an empty report' ([DqixScreenLayerPreviewPanel]::MissingControls('').Count -eq 3)
$grid = Get-PanelControl $panel 'ScreenLayerPreviewGrid'
Assert 'panel has the grid, summary and status controls' ($null -ne $grid -and $null -ne (Get-PanelControl $panel 'ScreenLayerPreviewSummary') -and $null -ne (Get-PanelControl $panel 'ScreenLayerPreviewStatus'))

$panelShowOk = 0
foreach ($row in $rows) {
    $orig = [string]$row.OriginalPath
    $shown = $panel.ShowLayers($rawByOrig[$orig], [string]$row.OriginalFilename)
    $want = $rawByOrig[$orig]
    if ($shown.Status -eq 'ok' -and $panel.RowCount -eq $previews[$orig].Rows.Count -and $shown.SourceSHA256 -eq $hashByOrig[$orig]) { $panelShowOk++ }
}
Assert 'ShowLayers displays all 38 real rows with exact row counts' ($panelShowOk -eq 38)

$layPath = Join-Path $unpacked 'data\data\ani\lay_iie.lia'
$looseShown = $panel.ShowMember($layPath, 'lay_iie.lia')
Assert 'ShowMember reads loose lay_iie.lia with 99 rows' ($looseShown.Status -eq 'ok' -and $panel.RowCount -eq 99 -and $looseShown.SourceSHA256 -eq $hashByOrig['data/data/ani/lay_iie.lia'] -and $grid.Columns.Count -eq 24 -and $grid.Items[0].Text -eq 'layer' -and $grid.Items[98].Text -eq 'middle')
$rrbPath = Join-Path $unpacked 'data\data\ani\lay_rrb.gp2'
$rrbShown = $panel.ShowMember($rrbPath, 'lay_rrb_it.lia')
Assert 'ShowMember reads lay_rrb.gp2!lay_rrb_it.lia with 62 rows and 4 name slots' ($rrbShown.Status -eq 'ok' -and $panel.RowCount -eq 62 -and $rrbShown.NameSlots -eq 4 -and $rrbShown.Names.Count -eq 4 -and $rrbShown.SourceName -eq 'lay_rrb_it.lia')
$bgPath = Join-Path $unpacked 'data\data\ani\bgii21.gp2'
$nestedShown = $panel.ShowMember($bgPath, 'bgii21_it.pac!lay_iie.lia')
Assert 'ShowMember reads nested bgii21_it.pac!lay_iie.lia with 99 rows' ($nestedShown.Status -eq 'ok' -and $panel.RowCount -eq 99 -and $nestedShown.LayerCount -eq 57 -and $nestedShown.MiddleCount -eq 42 -and $nestedShown.SourceSHA256 -eq $hashByOrig['data/data/ani/bgii21.gp2!bgii21_it.pac!lay_iie.lia'])
$slashShown = $panel.ShowMember($bgPath, 'bgii21_it.pac/lay_iie.lia')
Assert 'ShowMember reads the slash form of the nested member' ($slashShown.Status -eq 'ok' -and $panel.RowCount -eq 99 -and $slashShown.SourceSHA256 -eq $nestedShown.SourceSHA256)

$directShown = $panel.ShowLayers($rawByOrig['data/data/ani/lay_iie.lia'], 'lay_iie.lia')
Assert 'ShowLayers reads real lay_iie bytes with 99 rows' ($directShown.Status -eq 'ok' -and $panel.RowCount -eq 99 -and $directShown.Names[0] -ceq $layIieName0)
$bmp = $directShown.RenderTableBitmap(960, 540, 99)
Assert 'RenderTableBitmap renders lay_iie at 960x540' ($null -ne $bmp -and $bmp.Width -eq 960 -and $bmp.Height -eq 540)
$bmp.Dispose()
$export = $panel.ExportDisplayed($run, [string[]]@(), 960, 540)
$pngPath = [string]$export.PngPath
Assert 'ExportDisplayed writes a non-empty PNG under the test root' ((Test-Path -LiteralPath $pngPath -PathType Leaf) -and ([IO.FileInfo]$pngPath).FullName.StartsWith($run, [StringComparison]::OrdinalIgnoreCase) -and ((Get-Item -LiteralPath $pngPath).Length -gt 1000))
[byte[]]$pngHead = [IO.File]::ReadAllBytes($pngPath)
Assert 'exported PNG has the PNG signature and recorded SHA-256' ($pngHead.Length -ge 8 -and $pngHead[0] -eq 0x89 -and $pngHead[1] -eq 0x50 -and $pngHead[2] -eq 0x4E -and $pngHead[3] -eq 0x47 -and [string]$export.PngSHA256 -eq (Get-Sha256File $pngPath))

$refusedShown = $panel.ShowLayers($shortBytes, 'short.lia')
$gridAfterRefusal = Get-PanelControl $panel 'ScreenLayerPreviewGrid'
Assert 'panel refusal clears rows, columns and status' ($refusedShown.Status -eq 'refused' -and $panel.RowCount -eq 0 -and $gridAfterRefusal.Columns.Count -eq 0 -and $refusedShown.Reason -eq 'refused: member length 27 is shorter than the 28-byte header.')
$missingArchive = $panel.ShowMember((Join-Path $run 'missing.gp2'), 'x.lia')
Assert 'ShowMember names a missing archive and clears rows' ($missingArchive.Status -eq 'refused' -and $missingArchive.Reason -match '^archive is missing: ' -and $panel.RowCount -eq 0)
$missingMember = $panel.ShowMember($rrbPath, 'missing.lia')
Assert 'ShowMember names a missing member in a real package' ($missingMember.Status -eq 'refused' -and $missingMember.Reason -eq 'member not found in lay_rrb.gp2: missing.lia' -and $panel.RowCount -eq 0)

# The document says a name block is refused when it is not a positive multiple of 32.
# Message "0 bytes, not a multiple of 32" is mathematically wrong; 0 is a multiple of 32.
Assert 'empty name block refusal wording says positive multiple or empty, not that 0 is not a multiple of 32' ($zeroNamePreview.Reason -match 'positive multiple|empty')
Write-Host ("Screen-layer independent checks passed: " + $script:passed)
Write-Host ("Screen-layer totals: " + $parsed + " parsed, " + $refused + " refused, " + $totalRows + " rows (" + $totalLayers + " layer + " + $totalMiddle + " middle), " + $totalNames + " names, " + $totalTail + " tail values, " + $cellComparisons + " cells compared")
Write-Host ("Screen-layer panel PNG: " + (Get-Item -LiteralPath $pngPath).Length + " bytes SHA-256 " + [string]$export.PngSHA256)
Write-Host ("Zero-name refusal message: " + [string]$zeroNamePreview.Reason)
exit 0
