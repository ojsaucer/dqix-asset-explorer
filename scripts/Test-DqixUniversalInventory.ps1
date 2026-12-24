[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$checks = 0
function Assert([bool]$Ok, [string]$Message) {
    if (-not $Ok) { throw "FAIL: $Message" }
    $script:checks++
}

# Synthetic gate: builds a tiny NDS image in a temp folder, runs the universal inventory twice, and
# checks discovery, identity, duplicates, nested/refused containers, unknown retention, workspace
# extraction status and byte-identical output. No ROM or prepared workspace is touched.
Add-Type -AssemblyName System.Drawing
Add-Type -Path @(
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixLzDecompressor.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixGp2Extractor.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixAssetContainers.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixNarc.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixGraphics.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixRomImport.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Data\DqixCensusRules.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Data\DqixUniversalInventory.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Preparation\InventoryStage.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions', 'System.Drawing') -ErrorAction Stop

function New-List { return ,(New-Object 'System.Collections.Generic.List[byte]') }
function Add-U16($l, [int]$v) {
    $l.Add([byte]($v -band 0xFF))
    $l.Add([byte](($v -shr 8) -band 0xFF))
}
function Add-U32($l, [long]$v) {
    $l.Add([byte]($v -band 0xFF))
    $l.Add([byte](($v -shr 8) -band 0xFF))
    $l.Add([byte](($v -shr 16) -band 0xFF))
    $l.Add([byte](($v -shr 24) -band 0xFF))
}
function Add-Ascii($l, [string]$s) {
    foreach ($b in [Text.Encoding]::ASCII.GetBytes($s)) { $l.Add($b) }
}
function Add-Bytes($l, [byte[]]$bytes) {
    foreach ($b in $bytes) { $l.Add($b) }
}
function Align4([int]$v) { return (($v + 3) -band -4) }
function Set-U32([byte[]]$b, [int]$off, [long]$v) {
    $tmp = [BitConverter]::GetBytes([int]$v)
    [Array]::Copy($tmp, 0, $b, $off, 4)
}

function New-Bmd0 {
    $l = New-List
    Add-Ascii $l 'BMD0'
    $l.Add([byte]0xFF); $l.Add([byte]0xFE); $l.Add([byte]0x00); $l.Add([byte]0x01)
    Add-U32 $l 0x20
    Add-U16 $l 0x10
    Add-U16 $l 1
    Add-U32 $l 0x1C
    while ($l.Count -lt 0x20) { $l.Add([byte]0) }
    return ,([byte[]]$l.ToArray())
}

function New-Narc([string[]]$names, [object[]]$datas) {
    $count = $names.Length
    if ($datas.Length -ne $count) { throw 'NARC fixture name/data count differs.' }
    $payload = New-List
    $entries = New-List
    for ($i = 0; $i -lt $count; $i++) {
        $d = [byte[]]$datas[$i]
        $start = $payload.Count
        Add-Bytes $payload $d
        Add-U32 $entries $start
        Add-U32 $entries $payload.Count
    }
    $btaf = New-List
    Add-Ascii $btaf 'BTAF'
    Add-U32 $btaf (12 + 8 * $count)
    Add-U16 $btaf $count
    Add-U16 $btaf 0
    Add-Bytes $btaf $entries.ToArray()

    $namesTable = New-List
    foreach ($n in $names) {
        $nb = [Text.Encoding]::ASCII.GetBytes($n)
        $namesTable.Add([byte]$nb.Length)
        Add-Bytes $namesTable $nb
    }
    $namesTable.Add([byte]0)
    $btnfData = New-List
    Add-U32 $btnfData 8
    Add-U16 $btnfData 0
    Add-U16 $btnfData 1
    Add-Bytes $btnfData $namesTable.ToArray()
    $btnf = New-List
    Add-Ascii $btnf 'BTNF'
    Add-U32 $btnf (8 + $btnfData.Count)
    Add-Bytes $btnf $btnfData.ToArray()

    $gmif = New-List
    Add-Ascii $gmif 'GMIF'
    Add-U32 $gmif (8 + $payload.Count)
    Add-Bytes $gmif $payload.ToArray()

    $total = 16 + $btaf.Count + $btnf.Count + $gmif.Count
    $out = New-List
    Add-Ascii $out 'NARC'
    Add-U16 $out 0xFFFE
    Add-U16 $out 0x0100
    Add-U32 $out $total
    Add-U16 $out 0x10
    Add-U16 $out 3
    Add-Bytes $out $btaf.ToArray()
    Add-Bytes $out $btnf.ToArray()
    Add-Bytes $out $gmif.ToArray()
    return ,([byte[]]$out.ToArray())
}

function New-Lz10([byte[]]$payload) {
    $l = New-List
    $l.Add([byte]0x10)
    $n = $payload.Length
    $l.Add([byte]($n -band 0xFF))
    $l.Add([byte](($n -shr 8) -band 0xFF))
    $l.Add([byte](($n -shr 16) -band 0xFF))
    $pos = 0
    while ($pos -lt $n) {
        $l.Add([byte]0)
        for ($j = 0; $j -lt 8 -and $pos -lt $n; $j++) {
            $l.Add($payload[$pos])
            $pos++
        }
    }
    return ,([byte[]]$l.ToArray())
}

function New-Gpc1([string]$name, [byte[]]$data) {
    $nb = [Text.Encoding]::ASCII.GetBytes($name)
    $names = New-List
    Add-Bytes $names $nb
    $names.Add([byte]0)
    $namesOffset = 32
    $dataOffset = Align4 ($namesOffset + $names.Count)
    if ((($dataOffset + $data.Length) % 4) -ne 0) { throw 'GPC fixture data must end on a 4-byte boundary.' }
    $l = New-List
    Add-Ascii $l 'GPC1'
    Add-U16 $l 1
    Add-U16 $l 5
    Add-U16 $l ($namesOffset / 4)
    Add-U16 $l ($dataOffset / 4)
    Add-U16 $l 0
    Add-U16 $l 0
    Add-U32 $l ($data.Length / 4)
    Add-U32 $l ([DqixGpcVerifier]::NameCRC([byte[]]$nb))
    Add-U32 $l 0
    Add-U32 $l $data.Length
    Add-Bytes $l $names.ToArray()
    while ($l.Count -lt $dataOffset) { $l.Add([byte]0) }
    Add-Bytes $l $data
    return ,([byte[]]$l.ToArray())
}

function New-Pac([string]$name, [byte[]]$data) {
    $step = Align4 (80 + $data.Length)
    $b = New-Object byte[] ($step + 80)
    $nb = [Text.Encoding]::ASCII.GetBytes($name)
    [Array]::Copy($nb, 0, $b, 0, $nb.Length)
    [Array]::Copy([BitConverter]::GetBytes([int]80), 0, $b, 64, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]$data.Length), 0, $b, 68, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]$step), 0, $b, 72, 4)
    [Array]::Copy($data, 0, $b, 80, $data.Length)
    return ,$b
}

function New-CountOffset([object[]]$datas) {
    $count = $datas.Length
    $header = 4 + 4 * $count
    $offsets = New-Object int[] $count
    $cursor = $header
    for ($i = 0; $i -lt $count; $i++) {
        $offsets[$i] = $cursor
        $cursor += ([byte[]]$datas[$i]).Length
    }
    $l = New-List
    Add-U32 $l $count
    foreach ($off in $offsets) { Add-U32 $l $off }
    foreach ($d in $datas) { Add-Bytes $l ([byte[]]$d) }
    return ,([byte[]]$l.ToArray())
}

function New-CountOffsetContainer([byte[]]$data) {
    $payload = New-List
    Add-U32 $payload $data.Length
    Add-U32 $payload (4 + 4)
    Add-Bytes $payload $data
    return ,([byte[]]$payload.ToArray())
}

$tmp = Join-Path ([IO.Path]::GetTempPath()) ('dqix-universal-inventory-' + [Guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $tmp -Force | Out-Null

    # Container fixtures.
    $bmd0 = New-Bmd0
    $plain = [byte[]]@(0xDE, 0xAD, 0xBE, 0xEF)
    $deepBytes = [byte[]]@(0x01, 0x02, 0x03, 0x04)
    $deepNarc = New-Narc -names @('deep.bin') -datas @(,$deepBytes)
    $countOffset = New-CountOffset -datas @($bmd0, [byte[]]@(0x55, 0x66, 0x77, 0x88))
    $innerNarc = New-Narc -names @('model.bmd', 'plain.bin', 'nested.narc', 'countoffset.pac') -datas @($bmd0, $plain, $deepNarc, $countOffset)
    $gpc1 = New-Gpc1 -name 'm.bin' -data ([byte[]]@(0x41, 0x42, 0x43, 0x44))
    $prefix = [int]($gpc1.Length -shl 3)
    $packedGp1 = New-Object byte[] (4 + $gpc1.Length)
    [Array]::Copy([BitConverter]::GetBytes($prefix), 0, $packedGp1, 0, 4)
    [Array]::Copy($gpc1, 0, $packedGp1, 4, $gpc1.Length)
    $badNarcList = New-List
    Add-Ascii $badNarcList 'NARC'
    for ($i = 0; $i -lt 12; $i++) { $badNarcList.Add([byte]0) }
    $badNarc = [byte[]]$badNarcList.ToArray()
    $pac = New-Pac -name 'b.bin' -data $bmd0
    $wrapBats = New-Lz10 -payload $plain
    $wrapCol2 = New-Lz10 -payload ([byte[]]@(1, 2, 3, 4, 5, 6, 7, 8))
    $mystery = [byte[]]@(0x11, 0x22, 0x33, 0x44)
    $childData = [Text.Encoding]::ASCII.GetBytes('CHILD')
    $overlayData = [Text.Encoding]::ASCII.GetBytes('OVERLAY!')

    # FNT: root directory (8 files) with one subdirectory (1 file).
    $rootNames = @('inner.narc', 'dup.narc', 'packed.gp1', 'bad.narc', 'demo.pac', 'wrap.bats', 'collided.col2', 'mystery.bin')
    $rootSub = New-List
    foreach ($n in $rootNames) {
        $nb = [Text.Encoding]::ASCII.GetBytes($n)
        $rootSub.Add([byte]$nb.Length)
        Add-Bytes $rootSub $nb
    }
    $rootSub.Add([byte]0x83)
    Add-Ascii $rootSub 'sub'
    Add-U16 $rootSub 0xF001
    $rootSub.Add([byte]0)
    $childSub = New-List
    $xb = [Text.Encoding]::ASCII.GetBytes('x.bin')
    $childSub.Add([byte]$xb.Length)
    Add-Bytes $childSub $xb
    $childSub.Add([byte]0)
    $fnt = New-List
    Add-U32 $fnt 16
    Add-U16 $fnt 0
    Add-U16 $fnt 2
    Add-U32 $fnt (16 + $rootSub.Count)
    Add-U16 $fnt 8
    Add-U16 $fnt 0
    Add-Bytes $fnt $rootSub.ToArray()
    Add-Bytes $fnt $childSub.ToArray()
    $fntBytes = [byte[]]$fnt.ToArray()

    $fileData = @($innerNarc, $innerNarc, [byte[]]$packedGp1, $badNarc, $pac, $wrapBats, $wrapCol2, $mystery, $childData, $overlayData)
    $arm9 = New-Object byte[] 0x40
    $arm7 = New-Object byte[] 0x40
    for ($i = 0; $i -lt 0x40; $i++) { $arm9[$i] = [byte](0xA0 + ($i % 16)); $arm7[$i] = [byte](0x50 + ($i % 16)) }
    $y9 = New-Object byte[] 32
    [Array]::Copy([BitConverter]::GetBytes([int]0), 0, $y9, 0, 4)
    [Array]::Copy([BitConverter]::GetBytes([int]9), 0, $y9, 24, 4)

    # Layout: header 0x000..0x200; DSi extended-header gap 0x200..0x4000; ARM9/ARM7/y9/FNT/FAT;
    # files on 512-byte boundaries with erased 0xFF padding; erased 0xFF tail to the ROM end.
    $arm9Off = 0x4000
    $arm7Off = 0x4040
    $y9Off = 0x4080
    $fntOff = 0x40A0
    $fatOff = [int]([Math]::Ceiling(($fntOff + $fntBytes.Length) / 512.0) * 512)
    $dataStart = [int]([Math]::Ceiling(($fatOff + 8 * $fileData.Length) / 512.0) * 512)
    $cursor = $dataStart
    $fatEntries = New-List
    $starts = New-Object int[] $fileData.Length
    for ($i = 0; $i -lt $fileData.Length; $i++) {
        $d = [byte[]]$fileData[$i]
        $starts[$i] = [int]([Math]::Ceiling($cursor / 512.0) * 512)
        Add-U32 $fatEntries $starts[$i]
        $cursor = $starts[$i] + $d.Length
        Add-U32 $fatEntries $cursor
    }
    $fatBytes = [byte[]]$fatEntries.ToArray()
    $romSize = [int]([Math]::Ceiling(($cursor + 512) / 512.0) * 512)
    $rom = New-Object byte[] $romSize
    for ($i = 0; $i -lt $rom.Length; $i++) { $rom[$i] = [byte]0xFF }
    for ($i = 0; $i -lt 512; $i++) { $rom[$i] = [byte]0 }
    for ($i = 0x200; $i -lt 0x4000; $i++) { $rom[$i] = [byte]0 }
    $rom[0x33C] = [byte]0xA5; $rom[0x378] = [byte]0x5A; $rom[0xF80] = [byte]0x3C
    $titleBytes = [Text.Encoding]::ASCII.GetBytes('DQIXINVTEST')
    [Array]::Copy($titleBytes, 0, $rom, 0, $titleBytes.Length)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('YDQE'), 0, $rom, 12, 4)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('01'), 0, $rom, 16, 2)
    Set-U32 $rom 0x20 $arm9Off; Set-U32 $rom 0x2C $arm9.Length
    Set-U32 $rom 0x30 $arm7Off; Set-U32 $rom 0x3C $arm7.Length
    Set-U32 $rom 0x40 $fntOff; Set-U32 $rom 0x44 $fntBytes.Length
    Set-U32 $rom 0x48 $fatOff; Set-U32 $rom 0x4C $fatBytes.Length
    Set-U32 $rom 0x50 $y9Off; Set-U32 $rom 0x54 $y9.Length
    Set-U32 $rom 0x58 0; Set-U32 $rom 0x5C 0
    Set-U32 $rom 0x68 0
    [Array]::Copy($arm9, 0, $rom, $arm9Off, $arm9.Length)
    [Array]::Copy($arm7, 0, $rom, $arm7Off, $arm7.Length)
    [Array]::Copy($y9, 0, $rom, $y9Off, $y9.Length)
    [Array]::Copy($fntBytes, 0, $rom, $fntOff, $fntBytes.Length)
    [Array]::Copy($fatBytes, 0, $rom, $fatOff, $fatBytes.Length)
    for ($i = 0; $i -lt $fileData.Length; $i++) {
        $d = [byte[]]$fileData[$i]
        [Array]::Copy($d, 0, $rom, $starts[$i], $d.Length)
    }
    $romPath = Join-Path $tmp 'fixture.nds'
    [IO.File]::WriteAllBytes($romPath, $rom)
    $romHashBefore = (Get-FileHash -LiteralPath $romPath -Algorithm SHA256).Hash

    # Prepared workspace fixture: all mapped files except mystery.bin, one mismatch, one extra.
    $ws = Join-Path $tmp 'workspace'
    $unpacked = Join-Path $ws 'UNPACKED'
    New-Item -ItemType Directory -Path $unpacked -Force | Out-Null
    function Write-Ws([string]$rel, [byte[]]$bytes) {
        $p = Join-Path $unpacked ($rel.Replace('/', '\'))
        $dir = Split-Path -Parent $p
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        [IO.File]::WriteAllBytes($p, $bytes)
    }
    Write-Ws 'data/inner.narc' $innerNarc
    $dupMismatch = [byte[]]$innerNarc.Clone()
    $dupMismatch[0] = [byte]0
    Write-Ws 'data/dup.narc' $dupMismatch
    Write-Ws 'data/packed.gp1' ([byte[]]$packedGp1)
    Write-Ws 'data/bad.narc' $badNarc
    Write-Ws 'data/demo.pac' $pac
    Write-Ws 'data/wrap.bats' $wrapBats
    Write-Ws 'data/collided.col2' $wrapCol2
    Write-Ws 'data/sub/x.bin' $childData
    Write-Ws 'overlay/overlay_0000.bin' $overlayData
    $header = New-Object byte[] 512
    [Array]::Copy($rom, 0, $header, 0, 512)
    Write-Ws 'header.bin' $header
    Write-Ws 'arm9.bin' $arm9
    Write-Ws 'arm7.bin' $arm7
    Write-Ws 'y9.bin' $y9
    Write-Ws 'y7.bin' (New-Object byte[] 0)
    Write-Ws 'data/extra.txt' ([Text.Encoding]::ASCII.GetBytes('extra'))

    $out1 = Join-Path $tmp 'out1'
    $out2 = Join-Path $tmp 'out2'
    $p1 = [DqixUniversalInventory]::Run($romPath, $ws, $out1)
    $p2 = [DqixUniversalInventory]::Run($romPath, $ws, $out2)
    $s1 = Join-Path $out1 'universal-inventory-summary.json'
    $s2 = Join-Path $out2 'universal-inventory-summary.json'
    $h1 = (Get-FileHash -LiteralPath $p1 -Algorithm SHA256).Hash
    $h2 = (Get-FileHash -LiteralPath $p2 -Algorithm SHA256).Hash
    Assert ($h1 -eq $h2) 'Repeated generation gave a different inventory file.'
    Assert ((Get-FileHash -LiteralPath $s1 -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $s2 -Algorithm SHA256).Hash) 'Repeated generation gave a different summary file.'
    # The same ROM and workspace contents under another build path must give the same summary:
    # no absolute workspace path may be recorded in the inventory output.
    $wsCopy = Join-Path $tmp 'workspace-copy'
    Copy-Item -LiteralPath $ws -Destination $wsCopy -Recurse
    $out3 = Join-Path $tmp 'out3'
    $p3 = [DqixUniversalInventory]::Run($romPath, $wsCopy, $out3)
    $s3 = Join-Path $out3 'universal-inventory-summary.json'
    Assert ((Get-FileHash -LiteralPath $p3 -Algorithm SHA256).Hash -eq $h1) 'Two build folders under different paths gave a different inventory file.'
    Assert ((Get-FileHash -LiteralPath $s3 -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $s1 -Algorithm SHA256).Hash) 'Two build folders under different paths gave a different summary file.'
    $summaryText = [IO.File]::ReadAllText($s1)
    Assert ($summaryText.IndexOf($tmp, [StringComparison]::OrdinalIgnoreCase) -lt 0) 'The inventory summary contains the absolute workspace path.'
    Assert ((Get-FileHash -LiteralPath $romPath -Algorithm SHA256).Hash -eq $romHashBefore) 'The ROM fixture changed.'
    Assert ([IO.File]::ReadAllBytes((Join-Path $unpacked 'data\extra.txt')).Length -eq 5) 'The workspace fixture changed.'

    $inv = Get-Content -LiteralPath $p1 -Raw -Encoding UTF8 | ConvertFrom-Json
    $summaryRoot = Get-Content -LiteralPath $s1 -Raw -Encoding UTF8 | ConvertFrom-Json
    $sum = $summaryRoot.Summary
    Assert ($inv.SchemaVersion -eq 1 -and $inv.Kind -ceq 'dqix-universal-resource-inventory') 'Inventory header is wrong.'
    Assert ($summaryRoot.Kind -ceq 'dqix-universal-resource-inventory-summary') 'Summary kind is wrong.'
    Assert ($sum.TotalEntries -eq @($inv.Entries).Count) 'TotalEntries does not match the entries array.'
    Assert ($sum.Layers.RomFiles -eq 10) 'Expected 10 FAT files.'
    Assert ($sum.Layers.ArchiveMembers -eq 16) 'Expected 16 archive member occurrences.'
    Assert ($sum.Layers.NonFatRegions -eq 7) 'Expected 7 non-FAT ROM regions.'
    Assert ($sum.Layers.Gaps -gt 0) 'Expected at least one unreferenced gap.'
    Assert ($sum.Containers.Discovered -eq 9) 'Expected 9 container occurrences discovered.'
    Assert ($sum.Containers.Opened -eq 8) 'Expected 8 containers opened.'
    Assert ($sum.Containers.Refused -eq 1) 'Expected 1 container refused.'
    Assert ($sum.Containers.MaxDepth -eq 2) 'Expected nested container depth 2.'
    Assert ($sum.BytePartition.Matches -eq $true) 'Byte partition does not match the ROM length.'
    Assert ($sum.BytePartition.OverlapBytes -eq 0) 'Byte partition reported overlap.'
    Assert ($sum.Invariants.UniqueIds -eq $true -and $sum.Invariants.ParentsValid -eq $true -and $sum.Invariants.ChildCountsValid -eq $true -and $sum.Invariants.DuplicateLinksValid -eq $true -and $sum.Invariants.ByteCoverageComplete -eq $true -and $sum.Invariants.CountsReconcile -eq $true) 'An inventory invariant is false.'
    Assert ($sum.WorkspaceCheck.Checked -eq $true) 'Workspace check did not run.'
    Assert ($sum.WorkspaceCheck.Workspace -ceq '.') "Workspace check path is not a stable relative form: $($sum.WorkspaceCheck.Workspace)"
    Assert ($sum.WorkspaceCheck.FilesInWorkspaceUnpacked -eq 15) 'Unexpected workspace file count.'
    Assert ($sum.WorkspaceCheck.MappedFiles -eq 15) 'Unexpected mapped file count.'
    Assert ($sum.WorkspaceCheck.Matched -eq 13) 'Unexpected workspace matched count.'
    Assert ($sum.WorkspaceCheck.MismatchedCount -eq 1) 'Unexpected workspace mismatch count.'
    Assert ($sum.WorkspaceCheck.MissingCount -eq 1) 'Unexpected workspace missing count.'
    Assert ($sum.WorkspaceCheck.UnmappedCount -eq 1) 'Unexpected workspace unmapped count.'
    Assert (@($sum.WorkspaceCheck.MismatchPaths) -contains 'UNPACKED/data/dup.narc') 'Mismatch path is missing.'
    Assert (@($sum.WorkspaceCheck.MissingPaths) -contains 'UNPACKED/data/mystery.bin') 'Missing path is missing.'
    Assert (@($sum.WorkspaceCheck.UnmappedPaths) -contains 'UNPACKED/data/extra.txt') 'Unmapped path is missing.'

    $fields = @('OriginalFilename','ResourceId','SourceContainer','OriginalPath','Offset','CompressedSize','DecompressedSize','DetectedFormat','DetectionConfidence','ResourceCategory','ParentResourceId','ChildCount','ExtractionAvailability','ParsingStatus','IdentificationStatus','WorkspacePath','Size','SHA256','Signature','ParseMessage','DuplicateOf','Depth','Layer','Note')
    $byId = @{}
    foreach ($e in @($inv.Entries)) {
        foreach ($f in $fields) { Assert ($null -ne $e.PSObject.Properties[$f]) ("Entry $($e.ResourceId) lacks field $f.") }
        Assert ($e.ResourceId.Length -gt 0 -and $e.OriginalFilename.Length -gt 0 -and $e.OriginalPath.Length -gt 0 -and $e.SourceContainer.Length -gt 0) 'Entry lacks a required text field.'
        Assert ($e.SHA256 -match '^[0-9a-f]{64}$') "Entry $($e.ResourceId) has a bad SHA-256."
        Assert ($e.Offset -ge 0 -and $e.Size -ge 0) "Entry $($e.ResourceId) has a bad offset/size."
        $byId[$e.ResourceId] = $e
    }
    function Entry([string]$id) {
        if (-not $byId.ContainsKey($id)) { throw "FAIL: missing entry $id" }
        return $byId[$id]
    }

    $e = Entry 'fat:0'
    Assert ($e.OriginalPath -eq 'data/inner.narc' -and $e.OriginalFilename -eq 'inner.narc' -and $e.SourceContainer -eq 'ROM') 'fat:0 path/container is wrong.'
    Assert ($e.ResourceCategory -eq 'package' -and $e.DetectedFormat -eq 'NARC' -and $e.DetectionConfidence -eq 'confirmed' -and $e.IdentificationStatus -eq 'identified') 'fat:0 identification is wrong.'
    Assert ($e.ParsingStatus -eq 'parsed' -and $e.ChildCount -eq 4 -and $e.ParentResourceId -eq '' -and $e.Layer -eq 'rom') 'fat:0 parse/parent is wrong.'
    Assert ($e.ExtractionAvailability -eq 'workspace' -and $e.WorkspacePath -eq 'UNPACKED/data/inner.narc') 'fat:0 workspace match is wrong.'
    Assert ($e.DuplicateOf -eq '') 'fat:0 must be the first duplicate occurrence.'

    $e = Entry 'fat:0!0'
    Assert ($e.OriginalPath -eq 'data/inner.narc!model.bmd' -and $e.SourceContainer -eq 'data/inner.narc' -and $e.ParentResourceId -eq 'fat:0' -and $e.Depth -eq 1) 'fat:0!0 path/parent is wrong.'
    Assert ($e.ResourceCategory -eq 'model' -and $e.DetectedFormat -eq 'BMD0' -and $e.DetectionConfidence -eq 'confirmed' -and $e.ParsingStatus -eq 'validated') 'fat:0!0 identification is wrong.'
    Assert ($e.ExtractionAvailability -eq 'on-demand' -and $e.WorkspacePath -eq '') 'Member must be on-demand.'
    Assert ($e.Offset -ge 0 -and $e.Size -eq 32) 'fat:0!0 offset/size is wrong.'
    $e = Entry 'fat:0!1'
    Assert ($e.OriginalFilename -eq 'plain.bin' -and $e.ResourceCategory -eq 'unknown' -and $e.IdentificationStatus -eq 'unknown' -and $e.DetectionConfidence -eq 'none' -and $e.ParsingStatus -eq 'not-attempted') 'Unknown member was not retained as unknown.'
    $e = Entry 'fat:0!2'
    Assert ($e.DetectedFormat -eq 'NARC' -and $e.ParsingStatus -eq 'parsed' -and $e.ChildCount -eq 1 -and $e.ParentResourceId -eq 'fat:0') 'Nested NARC member is wrong.'
    $e = Entry 'fat:0!2!0'
    Assert ($e.OriginalPath -eq 'data/inner.narc!nested.narc!deep.bin' -and $e.SourceContainer -eq 'data/inner.narc!nested.narc' -and $e.ParentResourceId -eq 'fat:0!2' -and $e.Depth -eq 2) 'Nested member path/parent is wrong.'
    Assert ($e.ResourceCategory -eq 'unknown' -and $e.IdentificationStatus -eq 'unknown') 'Nested unknown member was not retained.'
    $e = Entry 'fat:0!3'
    Assert ($e.OriginalPath -eq 'data/inner.narc!countoffset.pac' -and $e.ParentResourceId -eq 'fat:0' -and $e.Depth -eq 1) 'Count+offset container path/parent is wrong.'
    Assert ($e.ResourceCategory -eq 'package' -and $e.DetectedFormat -eq 'CountOffset' -and $e.ParsingStatus -eq 'parsed' -and $e.ChildCount -eq 2) 'Count+offset container identification is wrong.'
    $e = Entry 'fat:0!3!0'
    Assert ($e.OriginalFilename -eq '0000.bin' -and $e.OriginalPath -eq 'data/inner.narc!countoffset.pac!0000.bin' -and $e.ParentResourceId -eq 'fat:0!3' -and $e.Depth -eq 2) 'Count+offset first member identity is wrong.'
    Assert ($e.DetectedFormat -eq 'BMD0' -and $e.Size -eq 32 -and $e.IdentificationStatus -eq 'identified') 'Count+offset first member classification is wrong.'
    Assert ($e.Offset -eq 12) 'Count+offset first member offset is wrong.'
    $e = Entry 'fat:0!3!1'
    Assert ($e.OriginalFilename -eq '0001.bin' -and $e.Size -eq 4 -and $e.IdentificationStatus -eq 'unknown') 'Count+offset second member is wrong.'

    $e = Entry 'fat:1'
    Assert ($e.OriginalPath -eq 'data/dup.narc' -and $e.DuplicateOf -eq 'fat:0' -and $e.ChildCount -eq 4) 'Duplicate container occurrence is wrong.'
    Assert ($e.ExtractionAvailability -eq 'mismatch' -and $e.WorkspacePath -eq 'UNPACKED/data/dup.narc') 'Workspace mismatch status is wrong.'
    Assert ((Entry 'fat:1!0').DuplicateOf -eq 'fat:0!0' -and (Entry 'fat:1!0').ResourceId -ne 'fat:0!0') 'Duplicate member identity/link is wrong.'
    Assert ((Entry 'fat:1!2!0').DuplicateOf -eq 'fat:0!2!0') 'Duplicate nested member link is wrong.'
    Assert ($sum.DuplicateGroups -ge 4 -and $sum.DuplicateOccurrences -ge 5) 'Duplicate summary counts are too small.'

    $e = Entry 'fat:2'
    Assert ($e.DetectedFormat -eq 'GPC1' -and $e.ParsingStatus -eq 'parsed' -and $e.ChildCount -eq 1 -and $e.DecompressedSize -gt 0) 'Packed GP1 container is wrong.'
    Assert ((Entry 'fat:2!0').OriginalPath -eq 'data/packed.gp1!m.bin' -and (Entry 'fat:2!0').ParentResourceId -eq 'fat:2') 'Packed GP1 member is wrong.'
    $e = Entry 'fat:3'
    Assert ($e.ResourceCategory -eq 'package' -and $e.DetectedFormat -eq 'NARC' -and $e.DetectionConfidence -eq 'confirmed' -and $e.IdentificationStatus -eq 'identified') 'Refused NARC identification is wrong.'
    Assert ($e.ParsingStatus -eq 'refused' -and $e.ChildCount -eq 0 -and $e.ParseMessage.Length -gt 0) 'Refused NARC must record the refusal.'

    $e = Entry 'fat:4'
    Assert ($e.DetectedFormat -eq 'PAC' -and $e.ParsingStatus -eq 'parsed' -and $e.ChildCount -eq 1) 'PAC container is wrong.'
    $e = Entry 'fat:4!0'
    Assert ($e.ResourceCategory -eq 'model' -and $e.DetectedFormat -eq 'BMD0' -and $e.DetectionConfidence -eq 'confirmed' -and $e.ParsingStatus -eq 'validated') 'PAC member BMD0 is wrong.'

    $e = Entry 'fat:5'
    Assert ($e.ResourceCategory -eq 'unknown' -and $e.DetectedFormat -eq 'LZ10' -and $e.DetectionConfidence -eq 'wrapper-only' -and $e.IdentificationStatus -eq 'unknown') 'Wrapped unknown .bats is wrong.'
    Assert ($e.ParsingStatus -eq 'validated' -and $e.DecompressedSize -eq 4 -and $e.CompressedSize -gt $e.DecompressedSize) 'Wrapped unknown .bats size/parse is wrong.'
    $e = Entry 'fat:6'
    Assert ($e.ResourceCategory -eq 'collision' -and $e.DetectedFormat -eq 'COL2' -and $e.DetectionConfidence -eq 'probable' -and $e.IdentificationStatus -eq 'probable') 'Wrapped .col2 identification is wrong.'
    Assert ($e.ParsingStatus -eq 'validated' -and $e.DecompressedSize -eq 8) 'Wrapped .col2 size/parse is wrong.'
    $e = Entry 'fat:7'
    Assert ($e.ResourceCategory -eq 'unknown' -and $e.DetectedFormat -eq 'unknown' -and $e.DetectionConfidence -eq 'none' -and $e.ParsingStatus -eq 'not-attempted') 'Unknown root file is wrong.'
    Assert ($e.ExtractionAvailability -eq 'on-demand' -and $e.WorkspacePath -eq '') 'Missing workspace file must be on-demand.'

    $e = Entry 'fat:8'
    Assert ($e.OriginalPath -eq 'data/sub/x.bin' -and $e.OriginalFilename -eq 'x.bin' -and $e.ResourceCategory -eq 'unknown') 'Subdirectory FAT file is wrong.'
    $e = Entry 'fat:9'
    Assert ($e.OriginalPath -eq 'overlay/overlay_0000.bin' -and $e.ResourceCategory -eq 'code' -and $e.IdentificationStatus -eq 'identified' -and $e.WorkspacePath -eq 'UNPACKED/overlay/overlay_0000.bin') 'Overlay file is wrong.'

    foreach ($rid in @('region:header','region:fnt-table','region:fat-table','region:arm9-image','region:arm7-image','region:arm9-overlay-table','region:arm7-overlay-table')) {
        $e = Entry $rid
        Assert ($e.Layer -eq 'region' -and $e.SourceContainer -eq 'ROM' -and $e.IdentificationStatus -eq 'identified') "$rid is wrong."
    }
    Assert (-not $byId.ContainsKey('region:banner')) 'Banner region must be absent when the header banner offset is zero.'
    Assert ((Entry 'region:arm9-image').ExtractionAvailability -eq 'workspace' -and (Entry 'region:y9'.Replace('y9','arm9-overlay-table')).WorkspacePath -eq 'UNPACKED/y9.bin') 'Region workspace mapping is wrong.'
    $gapEntries = @($inv.Entries | Where-Object { $_.Layer -eq 'gap' })
    Assert ($gapEntries.Count -eq $sum.Layers.Gaps) 'Gap entry count differs from the summary.'
    Assert ($gapEntries.Count -gt 0 -and $gapEntries[0].ResourceCategory -eq 'unreferenced' -and $gapEntries[0].IdentificationStatus -eq 'unknown' -and $gapEntries[0].ExtractionAvailability -eq 'on-demand') 'Gap entry is wrong.'
    $padReason = 'erased-0xFF inter-file alignment padding to 512-byte file boundary'
    $tailReason = 'erased-0xFF ROM tail'
    $dsiReason = 'DSi extended-header hash slots + RSA-1024 signature; platform metadata, not a game asset'
    $dsiGap = @($gapEntries | Where-Object { $_.ResourceId -eq 'gap:0x00000200' })
    Assert ($dsiGap.Count -eq 1 -and $dsiGap[0].Note -ceq $dsiReason -and $dsiGap[0].Size -eq 15872) 'Mixed DSi extended-header gap reason is wrong.'
    $tailGaps = @($gapEntries | Where-Object { $_.Note -ceq $tailReason })
    Assert ($tailGaps.Count -eq 1 -and ($tailGaps[0].Offset + $tailGaps[0].Size) -eq $rom.Length) 'ROM tail gap reason is wrong.'
    $padGaps = @($gapEntries | Where-Object { $_.Note -ceq $padReason })
    Assert ($padGaps.Count -gt 0) 'Expected at least one erased-0xFF alignment padding gap.'
    foreach ($g in $padGaps) {
        Assert ((($g.Offset + $g.Size) % 512) -eq 0 -and $g.Size -ge 4 -and $g.Size -le 508) 'Alignment padding gap reason was applied to a non-padding gap.'
    }
    foreach ($g in $gapEntries) { Assert ($g.Note.Length -gt 0) 'Gap entry has an empty Note.' }

    $unknownNonGap = @($inv.Entries | Where-Object { $_.IdentificationStatus -eq 'unknown' -and $_.Layer -ne 'gap' })
    Assert ($unknownNonGap.Count -eq 10) "Expected 10 unknown non-gap occurrences, got $($unknownNonGap.Count)."
    Assert ($sum.UnknownEntries -eq ($unknownNonGap.Count + $gapEntries.Count)) 'UnknownEntries summary does not reconcile.'

    $noWorkspace = [DqixUniversalInventory]::Build($romPath, '')
    Assert ($noWorkspace.Summary['WorkspaceCheck'] -ne $null) 'Build without workspace returned no summary.'
    $wc = $noWorkspace.Summary['WorkspaceCheck']
    Assert ($wc['Checked'] -eq $false) 'Workspace check must be marked unchecked without a workspace.'
    $rootEntry = $null
    foreach ($x in $noWorkspace.Entries) { if ($x.ResourceId -eq 'fat:0') { $rootEntry = $x } }
    Assert ($rootEntry -ne $null -and $rootEntry.ExtractionAvailability -eq 'on-demand') 'Without a workspace, a root entry must be on-demand.'

    $stageOut = Join-Path $tmp 'stage-out'
    $stage = [Dqix.Preparation.InventoryStage]::Run($ws, $stageOut, $romPath, $null, [Threading.CancellationToken]::None)
    $stageInventory = Join-Path $stageOut 'universal-inventory.json'
    $stageSummary = Join-Path $stageOut 'universal-inventory-summary.json'
    Assert ($stage.SchemaVersion -eq 1) 'Inventory stage schema version is wrong.'
    Assert ($stage.Entries -eq $sum.TotalEntries) 'Inventory stage entry count differs from the summary.'
    Assert ($stage.InventorySHA256 -eq (Get-FileHash -LiteralPath $stageInventory -Algorithm SHA256).Hash.ToLowerInvariant()) 'Inventory stage SHA-256 differs from universal-inventory.json.'
    Assert ($stage.SummarySHA256 -eq (Get-FileHash -LiteralPath $stageSummary -Algorithm SHA256).Hash.ToLowerInvariant()) 'Inventory stage summary SHA-256 differs from universal-inventory-summary.json.'
    Assert ($stage.SummaryPath -eq 'UNIVERSAL_INVENTORY/universal-inventory-summary.json') 'Inventory stage summary path is wrong.'
    Assert ($stage.GenerationMilliseconds -ge 0) 'Inventory stage generation duration is missing.'

    [byte[]]$paramDat = New-Object byte[] 2417
    $paramDat[2376] = 10
    Assert ([DqixCensusRules]::ScriptDat($paramDat) -eq 'ok') 'A 2,417-byte raw param DAT table with move count 10 must validate.'
    $paramDat[2376] = 11
    Assert ([DqixCensusRules]::ScriptDat($paramDat) -eq 'refused: level-up move count 11 is above 10.') 'Move count 11 must refuse.'
    [byte[]]$paramShort = New-Object byte[] 2416
    Assert ([DqixCensusRules]::ScriptDat($paramShort) -eq 'refused: param DAT length 2416 is not 2417.') 'A short param DAT table must refuse.'
    Assert ([DqixCensusRules]::ScriptDat($null) -eq 'refused: no bytes.') 'Null param DAT bytes must refuse.'
    $paramDat[2376] = 4
    [byte[]]$paramHead = New-Object byte[] 64
    Assert ([DqixCensusRules]::Check('script', $paramHead, 2417, $paramDat, 'DAT') -eq 'ok') 'Script DAT rows must validate with the Script DAT rule.'
    Assert ([DqixCensusRules]::Check('script', $paramHead, 2417, $paramDat) -eq 'refused: type byte is not LZ10.') 'Script rows without the DAT format keep the LZ10 probe.'
    Write-Output ("PASS: $checks universal inventory checks. Synthetic entries: $($sum.TotalEntries); members: $($sum.Layers.ArchiveMembers); unknown non-gap: $($unknownNonGap.Count); gaps: $($gapEntries.Count); inventory sha256: $h1.")
}
finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
