[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$checks = 0
function Assert([bool]$Ok, [string]$Message) {
    if (-not $Ok) { throw "FAIL: $Message" }
    $script:checks++
}
function Refused([string]$Message, [scriptblock]$Action, [string]$Pattern) {
    $errorText = $null
    try { & $Action | Out-Null }
    catch {
        $errorText = $_.Exception.Message
        if ($_.Exception.InnerException) { $errorText = $errorText + ' ' + $_.Exception.InnerException.Message }
    }
    Assert ($null -ne $errorText) ($Message + ' was not refused')
    Assert ($errorText -match $Pattern) ($Message + ' refused with unexpected message: ' + $errorText)
}
Add-Type -AssemblyName System.Drawing
Add-Type -Path @(
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixLzDecompressor.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixGraphics.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixNarc.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixAssetContainers.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixGp2Extractor.cs'),
    (Join-Path $PSScriptRoot '..\src\DqixDesktop\Core\DqixResourceAccess.cs')
) -ReferencedAssemblies @('System.Core', 'System.Drawing') -ErrorAction Stop

function New-List { return ,(New-Object 'System.Collections.Generic.List[byte]') }
function Add-U16($l, [long]$v) { $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF)) }
function Add-U32($l, [long]$v) {
    $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF))
    $l.Add([byte](($v -shr 16) -band 0xFF)); $l.Add([byte](($v -shr 24) -band 0xFF))
}
function Add-Bytes($l, [byte[]]$bytes) { foreach ($b in $bytes) { $l.Add($b) } }
function Add-Ascii($l, [string]$s) { Add-Bytes $l ([Text.Encoding]::ASCII.GetBytes($s)) }
function Set-U32([byte[]]$b, [int]$off, [long]$v) { [Array]::Copy([BitConverter]::GetBytes([int]$v), 0, $b, $off, 4) }
function Align4([long]$v) { return [long](($v + 3) -band -4) }
function Sha([byte[]]$bytes) { $h = [Security.Cryptography.SHA256]::Create(); try { return ([BitConverter]::ToString($h.ComputeHash($bytes)).Replace('-', '').ToLowerInvariant()) } finally { $h.Dispose() } }
function BytesEqual([byte[]]$a, [byte[]]$b) {
    if ($a.Length -ne $b.Length) { return $false }
    for ($i = 0; $i -lt $a.Length; $i++) { if ($a[$i] -ne $b[$i]) { return $false } }
    return $true
}
function Pattern([int]$length, [int]$seed) {
    $b = New-Object byte[] $length
    for ($i = 0; $i -lt $length; $i++) { $b[$i] = [byte](($i * 7 + $seed) -band 0xFF) }
    return ,$b
}

function New-GpcMethod0([byte[]]$data) {
    $l = New-List
    Add-U32 $l ([long]$data.Length -shl 3)
    Add-Bytes $l $data
    return ,([byte[]]$l.ToArray())
}
function New-GpcMethod1Literals([byte[]]$data) {
    $l = New-List
    Add-U32 $l (([long]$data.Length -shl 3) -bor 1)
    $pos = 0
    while ($pos -lt $data.Length) {
        $l.Add([byte]0)
        for ($j = 0; $j -lt 8 -and $pos -lt $data.Length; $j++) { $l.Add($data[$pos]); $pos++ }
    }
    return ,([byte[]]$l.ToArray())
}
function New-GpcMethod4Literals([byte[]]$data) {
    $l = New-List
    Add-U32 $l (([long]$data.Length -shl 3) -bor 4)
    $pos = 0
    while ($pos -lt $data.Length) {
        $take = [Math]::Min(128, $data.Length - $pos)
        $l.Add([byte]($take - 1))
        for ($j = 0; $j -lt $take; $j++) { $l.Add($data[$pos + $j]) }
        $pos += $take
    }
    return ,([byte[]]$l.ToArray())
}
function New-GpcMethod3Constant([byte]$value, [int]$length) {
    $l = New-List
    Add-U32 $l (([long]$length -shl 3) -bor 3)
    Add-Bytes $l ([byte[]]@([byte]3, [byte]128, $value, [byte]0, [byte]0, [byte]0, [byte]0, [byte]0))
    Add-U32 $l 0
    return ,([byte[]]$l.ToArray())
}
function New-GpcMethod2Pair([byte]$low, [byte]$high, [int]$length) {
    $l = New-List
    Add-U32 $l (([long]$length -shl 3) -bor 2)
    Add-Bytes $l ([byte[]]@([byte]3, [byte]192, $low, $high, [byte]0, [byte]0, [byte]0, [byte]0))
    Add-U32 $l 0x55555555
    return ,([byte[]]$l.ToArray())
}
function New-Lz10Literals([byte[]]$data) {
    $l = New-List
    $l.Add([byte]0x10)
    $l.Add([byte]($data.Length -band 0xFF)); $l.Add([byte](($data.Length -shr 8) -band 0xFF)); $l.Add([byte](($data.Length -shr 16) -band 0xFF))
    $pos = 0
    while ($pos -lt $data.Length) {
        $l.Add([byte]0)
        for ($j = 0; $j -lt 8 -and $pos -lt $data.Length; $j++) { $l.Add($data[$pos]); $pos++ }
    }
    return ,([byte[]]$l.ToArray())
}

function New-Narc([object[]]$datas) {
    $payload = New-List
    $entries = New-List
    foreach ($d in $datas) {
        $bytes = [byte[]]$d
        Add-U32 $entries $payload.Count
        Add-Bytes $payload $bytes
        Add-U32 $entries $payload.Count
    }
    $btaf = New-List
    Add-Ascii $btaf 'BTAF'; Add-U32 $btaf (12 + 8 * $datas.Length); Add-U16 $btaf $datas.Length; Add-U16 $btaf 0
    Add-Bytes $btaf $entries.ToArray()
    $btnf = New-List
    Add-Ascii $btnf 'BTNF'; Add-U32 $btnf 16; Add-U32 $btnf 4; Add-U32 $btnf 0
    $gmif = New-List
    Add-Ascii $gmif 'GMIF'; Add-U32 $gmif (8 + $payload.Count); Add-Bytes $gmif $payload.ToArray()
    $out = New-List
    Add-Ascii $out 'NARC'; Add-U16 $out 0xFFFE; Add-U16 $out 0x0100
    Add-U32 $out (16 + $btaf.Count + $btnf.Count + $gmif.Count); Add-U16 $out 0x10; Add-U16 $out 3
    Add-Bytes $out $btaf.ToArray(); Add-Bytes $out $btnf.ToArray(); Add-Bytes $out $gmif.ToArray()
    return ,([byte[]]$out.ToArray())
}

function New-Gpc([string]$signature, [bool]$uncompressed, [string[]]$names, [object[]]$stored) {
    $count = $stored.Length
    if ($names.Length -ne $count) { throw 'GPC fixture name/data count differs.' }
    $table = New-List
    $payload = New-List
    $nameBytesAll = New-List
    $previousCrc = [uint32]0
    for ($i = 0; $i -lt $count; $i++) {
        $candidate = $names[$i]
        $nb = [Text.Encoding]::ASCII.GetBytes($candidate)
        $crc = [DqixGpcVerifier]::NameCRC([byte[]]$nb)
        $suffix = 0
        while ($i -gt 0 -and [uint32]$crc -le $previousCrc) {
            $candidate = $names[$i] + '_' + $suffix
            $nb = [Text.Encoding]::ASCII.GetBytes($candidate)
            $crc = [DqixGpcVerifier]::NameCRC([byte[]]$nb)
            $suffix++
        }
        $previousCrc = [uint32]$crc
        $data = [byte[]]$stored[$i]
        while (($payload.Count % 4) -ne 0) { $payload.Add([byte]0) }
        Add-U32 $table $previousCrc
        Add-U32 $table ($payload.Count / 4)
        Add-U32 $table $data.Length
        Add-Bytes $payload $data
        Add-Bytes $nameBytesAll $nb
        $nameBytesAll.Add([byte]0)
    }
    while (($payload.Count % 4) -ne 0) { $payload.Add([byte]0) }
    while (($nameBytesAll.Count % 4) -ne 0) { $nameBytesAll.Add([byte]0) }
    $tableBytes = [byte[]]$table.ToArray()
    $namesBytes = [byte[]]$nameBytesAll.ToArray()
    $tableChunk = if ($signature -eq 'GPC2') { New-GpcMethod0 $tableBytes } else { $tableBytes }
    $namesChunk = if ($signature -eq 'GPC2') { New-GpcMethod0 $namesBytes } else { $namesBytes }
    $tableOffset = 20
    $namesOffset = $tableOffset + $tableChunk.Length
    $dataOffset = $namesOffset + $namesChunk.Length
    $flags = [long]($payload.Count / 4)
    if ($signature -eq 'GPC2' -and $uncompressed) { $flags = $flags -bor 0x10000000 }
    $out = New-List
    Add-Ascii $out $signature
    Add-U16 $out $count; Add-U16 $out ($tableOffset / 4); Add-U16 $out ($namesOffset / 4); Add-U16 $out ($dataOffset / 4)
    if ($signature -eq 'GPC2') { Add-U16 $out ($tableBytes.Length / 4); Add-U16 $out ($namesBytes.Length / 4) }
    else { Add-U16 $out 0; Add-U16 $out 0 }
    Add-U32 $out $flags
    Add-Bytes $out $tableChunk; Add-Bytes $out $namesChunk; Add-Bytes $out $payload.ToArray()
    return ,([byte[]]$out.ToArray())
}

function New-Pac([string[]]$names, [object[]]$datas) {
    $out = New-List
    for ($i = 0; $i -lt $names.Length; $i++) {
        $data = [byte[]]$datas[$i]
        $start = $out.Count
        $step = [int](((80 + $data.Length) + 15) -band -16)
        $record = New-Object byte[] $step
        $nb = [Text.Encoding]::ASCII.GetBytes($names[$i])
        [Array]::Copy($nb, 0, $record, 0, $nb.Length)
        Set-U32 $record 64 80; Set-U32 $record 68 $data.Length; Set-U32 $record 72 $step
        [Array]::Copy($data, 0, $record, 80, $data.Length)
        Add-Bytes $out $record
    }
    Add-Bytes $out (New-Object byte[] 80)
    return ,([byte[]]$out.ToArray())
}

function New-CountOffset([object[]]$datas) {
    $count = $datas.Length
    $header = 4 + 4 * $count
    $offsets = New-Object long[] $count
    $cursor = $header
    for ($i = 0; $i -lt $count; $i++) { $offsets[$i] = $cursor; $cursor += ([byte[]]$datas[$i]).Length }
    $l = New-List
    Add-U32 $l $count
    for ($i = 0; $i -lt $count; $i++) { Add-U32 $l $offsets[$i] }
    foreach ($d in $datas) { Add-Bytes $l ([byte[]]$d) }
    return ,([byte[]]$l.ToArray())
}

$tmp = Join-Path ([IO.Path]::GetTempPath()) ('dqix-resource-access-' + [Guid]::NewGuid().ToString('N'))
    $largeRom = Join-Path $tmp 'large\large-package.nds'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $largeRom))
try {
    New-Item -ItemType Directory -Path $tmp -Force | Out-Null
    $plain = Pattern 300 3
    $deep = [Text.Encoding]::ASCII.GetBytes('deep-member-bytes-0123456789')
    $nestedNarc = New-Narc @(,$deep)
    $pacMember0 = Pattern 96 11
    $pacBytes = New-Pac @('nested.bin') @(,$pacMember0)
    $nestedPacNarc = New-Pac @('entry.bin') @(,$nestedNarc)
    $gpc1Inner = New-Gpc 'GPC1' $true @('nested.narc') @(,$nestedNarc)
    $gpc1Root = New-Gpc 'GPC1' $true @('inner.narc') @(,$nestedNarc)
    $gpc2Root = New-Gpc 'GPC2' $false @('nested.pac', 'nested.narc', 'plain.bin', 'constant.bin', 'pair.bin') @(
        (New-GpcMethod4Literals $pacBytes), (New-GpcMethod1Literals $nestedNarc), (New-GpcMethod0 (Pattern 37 5)),
        (New-GpcMethod3Constant 0x5A 4), (New-GpcMethod2Pair 5 3 4)
    )
    $prefixed = New-GpcMethod1Literals $gpc1Inner
    $pacRoot = New-Pac @('inner.narc', 'plain2.bin') @($nestedNarc, (Pattern 33 9))
    $countOffset = New-CountOffset @($nestedPacNarc, (Pattern 41 13))
    $lzWrapped = New-Lz10Literals (New-Narc @(,$deep))
    $manyDatas = New-Object 'object[]' 8300
    for ($i = 0; $i -lt 8300; $i++) { $manyDatas[$i] = [byte[]]@([byte](($i * 13 + 5) -band 0xFF)) }
    $manyNarc = New-Narc $manyDatas
    $badNarcList = New-List; Add-Ascii $badNarcList 'NARC'; Add-U16 $badNarcList 0xFFFE; Add-U16 $badNarcList 0x0100; Add-U32 $badNarcList 32; Add-U16 $badNarcList 0x10; Add-U16 $badNarcList 3; Add-Ascii $badNarcList 'XXXX'; Add-U32 $badNarcList 0; Add-Bytes $badNarcList (New-Object byte[] 8)
    $badNarc = [byte[]]$badNarcList.ToArray()
    $goodPacList = New-List; Add-Bytes $goodPacList $pacBytes; Add-Bytes $goodPacList ([byte[]]@(0x99))
    $badPac = [byte[]]$goodPacList.ToArray()
    $badBackref = New-List; Add-U32 $badBackref ((([long]4) -shl 3) -bor 1); $badBackref.Add([byte]0x80); $badBackref.Add([byte]0); $badBackref.Add([byte]0)
    $badMember = New-Gpc 'GPC2' $false @('broken.bin') @(,([byte[]]$badBackref.ToArray()))
    $badCountOffsetList = New-List; Add-U32 $badCountOffsetList 2; Add-U32 $badCountOffsetList 20; Add-U32 $badCountOffsetList 12; Add-Bytes $badCountOffsetList (New-Object byte[] 20)
    $badCountOffset = [byte[]]$badCountOffsetList.ToArray()
    $unknownBytes = Pattern 19 21

    $files = @($plain, $nestedNarc, $gpc1Root, $gpc2Root, $prefixed, $pacRoot, $countOffset, $lzWrapped, $manyNarc, $badNarc, $badPac, $badMember, $badCountOffset, $unknownBytes)

    $fntOff = 0x200; $fntSize = 16; $fatOff = 0x220; $fatSize = 8 * $files.Length
    $dataStart = (Align4 ($fatOff + $fatSize)) + 64
    $total = $dataStart
    foreach ($f in $files) { $total += ([byte[]]$f).Length }
    $rom = New-Object byte[] $total
    $title = [Text.Encoding]::ASCII.GetBytes('DQIXACCESSTEST')
    [Array]::Copy($title, 0, $rom, 0, $title.Length)
    Set-U32 $rom 0x40 $fntOff; Set-U32 $rom 0x44 $fntSize; Set-U32 $rom 0x48 $fatOff; Set-U32 $rom 0x4C $fatSize
    Set-U32 $rom 0x20 0; Set-U32 $rom 0x2C 0; Set-U32 $rom 0x30 0; Set-U32 $rom 0x3C 0
    Set-U32 $rom 0x50 0; Set-U32 $rom 0x54 0; Set-U32 $rom 0x58 0; Set-U32 $rom 0x5C 0; Set-U32 $rom 0x68 0
    Set-U32 $rom $fntOff 4; Set-U32 $rom ($fntOff + 4) 0x00010000
    $cursor = $dataStart
    for ($i = 0; $i -lt $files.Length; $i++) {
        $bytes = [byte[]]$files[$i]
        Set-U32 $rom ($fatOff + $i * 8) $cursor
        $cursor += $bytes.Length
        Set-U32 $rom ($fatOff + $i * 8 + 4) $cursor
        [Array]::Copy($bytes, 0, $rom, $cursor - $bytes.Length, $bytes.Length)
    }
    # The ROM lives in its own folder and every export goes to a sibling folder, because the ROM
    # folder and the folders above it are read-only destinations.
    $romDir = Join-Path $tmp 'rom'
    [void][IO.Directory]::CreateDirectory($romDir)
    $outDir = Join-Path $tmp 'out'
    [void][IO.Directory]::CreateDirectory($outDir)
    $romPath = Join-Path $romDir 'fixture.nds'
    [IO.File]::WriteAllBytes($romPath, $rom)
    $romHashBefore = Sha $rom

    $session = [DqixResourceAccess]::Open($romPath)
    try {
        # The ROM folder and its parent are refused as export destinations (WAC-07).
        $strayInRom = Join-Path $romDir 'stray.spr'
        Refused 'Export into the ROM folder' { $session.Extract('fat:0', $strayInRom, '') } 'read-only'
        Assert (-not (Test-Path -LiteralPath $strayInRom)) 'The refused ROM folder export wrote no file'
        $strayBeside = Join-Path $tmp 'stray-parent.spr'
        Refused 'Export into a parent folder of the ROM folder' { $session.Extract('fat:0', $strayBeside, '') } 'read-only'
        Assert (-not (Test-Path -LiteralPath $strayBeside)) 'The refused parent export wrote no file'
        # Root FAT, region and gap extraction plus true-offset hex and EOF truncation.
        $outPlain = Join-Path $outDir 'plain.bin'
        $plainHash = $session.Extract('fat:0', $outPlain, '')
        Assert ($plainHash -ceq (Sha $plain)) 'Root FAT extraction hash differs.'
        Assert (BytesEqual ([IO.File]::ReadAllBytes($outPlain)) $plain) 'Root FAT extraction bytes differ.'
        $range = $session.ReadRange('fat:0', 5, 17)
        Assert ($range.Length -eq 17) 'Bounded range length differs.'
        Assert (BytesEqual $range ([byte[]]$plain[5..21])) 'Bounded range bytes differ.'
        $hex = $session.ReadHexRange('fat:0', 5, 17)
        Assert ($hex.StartsWith('00000005  ')) 'Hex range does not carry the true start offset.'
        Assert ($hex.Contains($plain[5].ToString('X2'))) 'Hex range lacks the first requested byte.'
        $tail = $session.ReadRange('fat:0', 295, 50)
        Assert ($tail.Length -eq 5 -and (BytesEqual $tail ([byte[]]$plain[295..299]))) 'Range read did not truncate exactly at EOF.'
        $tailHex = $session.ReadHexRange('fat:0', 295, 50)
        Assert ($tailHex.StartsWith('00000127  ')) 'EOF-truncated hex range has the wrong true offset.'
        Assert ($session.ReadRange('fat:0', 300, 10).Length -eq 0) 'Range at EOF must be empty.'
        Refused 'Range past EOF' { $session.ReadRange('fat:0', 301, 1) } 'offset'
        Refused 'Range over the per-call cap' { $session.ReadRange('fat:0', 0, [DqixResourceAccess]::MaxRangeBytes + 1) } 'per-call cap'
        $headerOut = Join-Path $outDir 'header.bin'
        Assert (($session.Extract('region:header', $headerOut, '')) -ceq (Sha ([byte[]]$rom[0..511]))) 'Header region extraction differs.'
        $gapStart = $fntOff + $fntSize
        $gapEnd = $fatOff
        $gapId = 'gap:0x' + $gapStart.ToString('X8')
        $gapOut = Join-Path $outDir 'gap.bin'
        $gapBytes = [byte[]]$rom[$gapStart..($gapEnd - 1)]
        Assert (($session.Extract($gapId, $gapOut, '')) -ceq (Sha $gapBytes)) 'Gap extraction differs.'
        Assert ($session.ReadRange($gapId, 2, 5).Length -eq 5) 'Gap bounded read differs.'
        $gapHex = $session.ReadHexRange($gapId, 2, 5)
        Assert ($gapHex.StartsWith('00000002  ')) 'Gap hex range does not carry the true offset.'
        Refused 'Unknown region' { $session.Size('region:no-such') } 'Unknown ROM region'
        Refused 'Unknown gap' { $session.Size('gap:0xDEADBEEF') } 'Unknown ROM gap'
        Refused 'Malformed resource id' { $session.Size('fat:abc') } 'Invalid resource id'
        Refused 'Missing ResourceId' { $session.Size('') } 'ResourceId'

        # Each package kind, plus nested members under PAC, prefixed and count+offset ancestors.
        $samples = @{
            'fat:1!0'    = $deep
            'fat:2!0!0'  = $deep
            'fat:3!0'    = $pacBytes
            'fat:3!0!0'  = $pacMember0
            'fat:3!1!0'  = $deep
            'fat:3!2'    = (Pattern 37 5)
            'fat:3!3'    = ([byte[]]@(0x5A, 0x5A, 0x5A, 0x5A))
            'fat:3!4'    = ([byte[]]@(0x35, 0x35, 0x35, 0x35))
            'fat:4'      = $prefixed
            'fat:4!0'    = $nestedNarc
            'fat:4!0!0'  = $deep
            'fat:5!0!0'  = $deep
            'fat:5!1'    = (Pattern 33 9)
            'fat:6!0'    = $nestedPacNarc
            'fat:6!0!0'  = $nestedNarc
            'fat:6!0!0!0' = $deep
            'fat:6!1'    = (Pattern 41 13)
            'fat:7!0'    = $deep
            'fat:8!8299' = ([byte[]]@([byte]((8299 * 13 + 5) -band 0xFF)))
        }
        $sampleIndex = 0
        foreach ($id in $samples.Keys) {
            $expected = [byte[]]$samples[$id]
            $dest = Join-Path $outDir ('sample-' + $sampleIndex + '.bin')
            $sampleIndex++
            try { $actualHash = $session.Extract($id, $dest, '') }
            catch { throw "FAIL: sample $id refused: $($_.Exception.Message)" }
            Assert ($actualHash -ceq (Sha $expected)) "Extraction hash differs for $id"
            Assert (BytesEqual ([IO.File]::ReadAllBytes($dest)) $expected) "Extraction bytes differ for $id"
            Assert ($session.Size($id) -eq $expected.Length) "Size differs for $id"
            $readBack = $session.ReadRange($id, 0, [Math]::Min(13, $expected.Length))
            Assert (BytesEqual $readBack ([byte[]]$expected[0..($readBack.Length - 1)])) "Range bytes differ for $id"
        }
        Assert ($session.Size('fat:8') -gt 0) 'Large member-count NARC size is zero.'
        Refused 'Member index outside the container' { $session.Size('fat:1!99') } 'outside container member count'
        Refused 'Non-container member lookup' { $session.Size('fat:13!0') } 'did not recognise'

        # Refusal cases for malformed containers and compressed streams.
        Refused 'Malformed NARC member lookup' { $session.Size('fat:9!0') } 'no BTAF'
        Refused 'PAC trailing data' { $session.Size('fat:10!0') } 'PAC data follows end marker'
        Refused 'Broken GPC2 compressed member' { $session.ReadRange('fat:11!0', 0, 4) } 'Invalid proprietary LZ backreference'
        Refused 'Malformed count+offset member lookup' { $session.Size('fat:12!0') } 'did not recognise'

        # Destination rules: no overwrite, never inside the prepared workspace, ROM unchanged.
        $existing = Join-Path $outDir 'existing.bin'
        [IO.File]::WriteAllBytes($existing, [byte[]]@(1, 2, 3))
        Refused 'Overwrite refusal' { $session.Extract('fat:0', $existing, '') } 'already holds'
        Assert (BytesEqual ([IO.File]::ReadAllBytes($existing)) ([byte[]]@(1, 2, 3))) 'Refused overwrite changed the existing file.'
        $workspace = Join-Path $tmp 'workspace'
        [void][IO.Directory]::CreateDirectory((Join-Path $workspace 'UNPACKED'))
        $insideWorkspace = Join-Path $workspace 'export.bin'
        Refused 'Prepared workspace refusal' { $session.Extract('fat:0', $insideWorkspace, $workspace) } 'protected location'
        Assert (-not (Test-Path -LiteralPath $insideWorkspace)) 'Refused workspace export created a file.'
        Assert ((Sha ([IO.File]::ReadAllBytes($romPath))) -ceq $romHashBefore) 'The ROM fixture changed.'
    } finally { $session.Dispose() }

    # Synthetic package larger than the old 64 MiB archive cap and member count > 8192.
    $bigMember = 1025 * 65536
    $narcTotal = 60 + $bigMember
    $bigChunk = New-Object byte[] 65536
    for ($i = 0; $i -lt $bigChunk.Length; $i++) { $bigChunk[$i] = [byte](($i * 31 + 7) -band 0xFF) }
    $headerBytes = New-Object byte[] 1024
    Set-U32 $headerBytes 0x20 0; Set-U32 $headerBytes 0x2C 0; Set-U32 $headerBytes 0x30 0; Set-U32 $headerBytes 0x3C 0
    Set-U32 $headerBytes 0x40 0x200; Set-U32 $headerBytes 0x44 16; Set-U32 $headerBytes 0x48 0x220; Set-U32 $headerBytes 0x4C 8
    Set-U32 $headerBytes 0x50 0; Set-U32 $headerBytes 0x54 0; Set-U32 $headerBytes 0x58 0; Set-U32 $headerBytes 0x5C 0; Set-U32 $headerBytes 0x68 0
    Set-U32 $headerBytes 0x200 4; Set-U32 $headerBytes 0x204 0x00010000
    Set-U32 $headerBytes 0x220 0x400; Set-U32 $headerBytes 0x224 (0x400 + $narcTotal)
    $fs = New-Object IO.FileStream($largeRom, [IO.FileMode]::Create, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    $bw = New-Object IO.BinaryWriter($fs)
    try {
        $bw.Write($headerBytes)
        $bw.Write([Text.Encoding]::ASCII.GetBytes('NARC')); $bw.Write([uint16]0xFFFE); $bw.Write([uint16]0x0100)
        $bw.Write([uint32]$narcTotal); $bw.Write([uint16]16); $bw.Write([uint16]3)
        $bw.Write([Text.Encoding]::ASCII.GetBytes('BTAF')); $bw.Write([uint32]20); $bw.Write([uint16]1); $bw.Write([uint16]0)
        $bw.Write([uint32]0); $bw.Write([uint32]$bigMember)
        $bw.Write([Text.Encoding]::ASCII.GetBytes('BTNF')); $bw.Write([uint32]16); $bw.Write([uint32]4); $bw.Write([uint32]0)
        $bw.Write([Text.Encoding]::ASCII.GetBytes('GMIF')); $bw.Write([uint32](8 + $bigMember))
        for ($i = 0; $i -lt 1025; $i++) { $bw.Write($bigChunk) }
    } finally { $bw.Dispose(); $fs.Dispose() }
    $largeSession = [DqixResourceAccess]::Open($largeRom)
    try {
        Assert ($largeSession.Size('fat:0') -gt 67108864) 'Large package does not exceed the old 64 MiB cap.'
        Assert ($largeSession.Size('fat:0!0') -eq $bigMember) 'Large package member size differs.'
        $bigRead = $largeSession.ReadRange('fat:0!0', 1024 * 65536, 65536)
        Assert ($bigRead.Length -eq 65536) 'Large package 64 KiB range read length differs.'
        Assert (BytesEqual $bigRead $bigChunk) 'Large package 64 KiB range bytes differ.'
        $lastBytes = $largeSession.ReadRange('fat:0!0', $bigMember - 100, 500)
        Assert ($lastBytes.Length -eq 100) 'Large package range did not truncate at EOF.'
        $edges = $largeSession.ReadRange('fat:0!0', 0, 16)
        Assert ($edges.Length -eq 16 -and $edges[0] -eq $bigChunk[0] -and $edges[15] -eq $bigChunk[15]) 'Large package start range differs.'
    } finally { $largeSession.Dispose() }

    Write-Output ("PASS: $checks resource access checks. Synthetic package kinds covered: FAT, region, gap, NARC, GPC1, GPC2, prefixed, PAC, count+offset, LZ10 wrapper, 8300-member NARC and a {0}-byte NARC over 64 MiB." -f $narcTotal)
}
finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
