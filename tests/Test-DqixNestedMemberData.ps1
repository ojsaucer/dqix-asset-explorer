[CmdletBinding()]
param(
    [string]$RomPath,
    [string]$EvidenceDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'scripts/CompileAll2.ps1')
$checks = 0
function Assert([bool]$ok, [string]$message) { if (!$ok) { throw "FAIL: $message" }; $script:checks++ }

function New-TestNarc([byte[][]]$Members) {
    $fatBytes = 12 + 8 * $Members.Count
    $dataBytes = 0
    foreach ($member in $Members) { $dataBytes += $member.Length }
    $total = 16 + $fatBytes + 16 + 8 + $dataBytes
    $buffer = [IO.MemoryStream]::new(); $writer = [IO.BinaryWriter]::new($buffer)
    try {
        $writer.Write([Text.Encoding]::ASCII.GetBytes('NARC')); $writer.Write([uint16]0xfffe); $writer.Write([uint16]0x0100)
        $writer.Write([uint32]$total); $writer.Write([uint16]16); $writer.Write([uint16]3)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BTAF')); $writer.Write([uint32]$fatBytes); $writer.Write([uint32]$Members.Count)
        $offset = 0
        foreach ($member in $Members) { $writer.Write([uint32]$offset); $offset += $member.Length; $writer.Write([uint32]$offset) }
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BTNF')); $writer.Write([uint32]16); $writer.Write([uint64]4)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('GMIF')); $writer.Write([uint32](8 + $dataBytes))
        foreach ($member in $Members) { $writer.Write($member) }
        return ,$buffer.ToArray()
    } finally { $writer.Dispose() }
}

function New-Lz10Literal([byte[]]$InputBytes) {
    if ($InputBytes.Length -gt 0xffffff) { throw 'Synthetic LZ fixture exceeds LZ10 range.' }
    $buffer = [IO.MemoryStream]::new(); $buffer.WriteByte(0x10)
    $buffer.WriteByte([byte]($InputBytes.Length -band 0xff)); $buffer.WriteByte([byte](($InputBytes.Length -shr 8) -band 0xff))
    $buffer.WriteByte([byte](($InputBytes.Length -shr 16) -band 0xff))
    for ($i = 0; $i -lt $InputBytes.Length; ) {
        $buffer.WriteByte(0)
        for ($bit = 0; $bit -lt 8 -and $i -lt $InputBytes.Length; $bit++, $i++) { $buffer.WriteByte($InputBytes[$i]) }
    }
    return ,$buffer.ToArray()
}

$leaf = [byte[]](0x4e,0x45,0x53,0x54,0x45,0x44,0x21)
$inner = New-TestNarc -Members (,$leaf)
$outer = New-TestNarc -Members (,$inner)
$plain = [DqixArchiveMemberActions]::ReadContainerRelation($outer, 0x2000, 'fixture.narc', 'UNPACKED/data/fixture.narc!#0!#0')
$outerMemberOffset = [DqixArchiveView]::Read($outer, 'fixture.narc').MemberList[0].Offset
Assert ($plain.Layout -eq 'plain-range' -and $plain.RomOffset -eq (0x2000 + $outerMemberOffset + $plain.ContainerOffset)) 'Uncompressed nested member did not resolve to a plain ROM range.'
Assert ($plain.StoredLength -eq $leaf.Length -and [Convert]::ToBase64String($plain.StoredBytes) -ceq [Convert]::ToBase64String($leaf)) 'Uncompressed nested member stored bytes/length differ.'
$relative = [int]($plain.RomOffset - 0x2000)
Assert ([Convert]::ToBase64String($plain.StoredBytes) -ceq [Convert]::ToBase64String([byte[]]$outer[$relative..($relative + $plain.StoredLength - 1)])) 'Plain member bytes do not match a fresh independent range read.'

$packedInner = New-Lz10Literal -InputBytes $inner
$packedOuter = New-TestNarc -Members (,$packedInner)
$layered = [DqixArchiveMemberActions]::ReadContainerRelation($packedOuter, 0x3000, 'packed.narc', 'UNPACKED/data/packed.narc!#0!#0')
Assert ($layered.Layout -eq 'layered' -and $null -eq $layered.RomOffset) 'Packed ancestor was assigned a plain ROM offset.'
Assert ($layered.OffsetLayer -like '*decoded stream*' -and $layered.ContainerOffset -ge 0) 'Packed member did not identify its decoded offset layer.'
Assert ($layered.StoredLength -eq $leaf.Length -and [Convert]::ToBase64String($layered.StoredBytes) -ceq [Convert]::ToBase64String([byte[]]$inner[$layered.ContainerOffset..($layered.ContainerOffset + $layered.StoredLength - 1)])) 'Layered stored bytes do not match a fresh independent decoded-layer range read.'
$missing = [DqixArchiveMemberActions]::ReadContainerRelation($outer, 0x2000, 'fixture.narc', 'UNPACKED/data/fixture.narc!#3!#0')
Assert ($missing.Layout -eq 'unavailable' -and $missing.Reason) 'Missing member did not return an explicit unavailable result.'

Write-Output ("PASS: $checks focused nested-member byte range, compression-layer, and unavailable-member checks.")
if ($RomPath) {
    if (!$EvidenceDirectory) { throw '-EvidenceDirectory is required with -RomPath.' }
    $paths = @(
        'UNPACKED/data/data/prm/mon_data.gp2!mon_data_it.nat',
        'UNPACKED/data/data/pack_lv5/enemy.gp2!z000a.mon!z000a.cchr!z000a.nsbmd',
        'UNPACKED/data/data/pack_lv5/enemy.gp2!z007a.mon!z007a.cchr!z007a.nsbmd',
        'UNPACKED/data/data/pack_lv5/enemy.gp2!z034c.mon!z034c.cchr!z034c.nsbmd',
        'UNPACKED/data/data/pack_lv5/enemy.gp2!z045b.mon!z045b.cchr!z045b.nsbmd',
        'UNPACKED/data/data/pack_lv5/enemy.gp2!z084b.mon!z084b.cchr!z084b.nsbmd'
    )
    $parents = @($paths | ForEach-Object { $i=$_.LastIndexOf('!'); if($i -gt 0){$parent=$_.Substring(0,$i); if($parent.Contains('!')){$parent}} } | Sort-Object -Unique)
    $allPaths = @($paths + $parents | Sort-Object -Unique)
    $results = [DqixArchiveMemberActions]::ReadRelationsFromRom($RomPath, [string[]]$allPaths)
    $byPath = @{}; foreach ($entry in $results) { $byPath[$entry.RelationPath] = $entry }
    $rom = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $RomPath))
    $rows = @(); $plainCount=0; $layeredCount=0; $unavailableCount=0
    foreach ($path in $paths) {
        $entry = $byPath[$path]
        if ($entry.Layout -eq 'unavailable') { $unavailableCount++; throw "Real relation unavailable: $path : $($entry.Reason)" }
        if ($entry.StoredLength -ne $entry.StoredBytes.Length) { throw "Stored length mismatch for $path" }
        if ($entry.Layout -eq 'plain-range') {
            $plainCount++
            $start=[long]$entry.RomOffset; $end=$start+$entry.StoredLength
            if ($start -lt 0 -or $end -gt $rom.Length) { throw "ROM range outside file for $path" }
            $independent=[byte[]]$rom[[int]$start..([int]$end-1)]
        } else {
            $layeredCount++
            $parent=$byPath[$entry.ParentRelationPath]
            if ($null -eq $parent -or $null -eq $parent.DecodedBytes) { throw "Decoded parent layer missing for $path" }
            $start=[int]$entry.ContainerOffset; $end=$start+$entry.StoredLength
            if ($start -lt 0 -or $end -gt $parent.DecodedBytes.Length) { throw "Decoded parent range outside layer for $path" }
            $independent=[byte[]]$parent.DecodedBytes[$start..($end-1)]
        }
        if ([Convert]::ToBase64String($independent) -cne [Convert]::ToBase64String($entry.StoredBytes)) { throw "Independent range bytes differ for $path" }
        if (!$entry.DecodedBytes -or $entry.DecodedBytes.Length -eq 0) { throw "Decoder returned no bytes for $path" }
        $rows += [pscustomobject]@{ path=$path;layout=$entry.Layout;romOffset=$entry.RomOffset;containerOffset=$entry.ContainerOffset;storedLength=$entry.StoredLength;decodedLength=$entry.DecodedBytes.Length;storedSha256=$entry.StoredSha256;decodedSha256=$entry.DecodedSha256;offsetLayer=$entry.OffsetLayer;reason=$entry.Reason }
    }
    $parentEvidence = @($parents | ForEach-Object {
        $parent = $byPath[$_]
        [pscustomobject]@{ path=$_;layout=$parent.Layout;romOffset=$parent.RomOffset;containerOffset=$parent.ContainerOffset;storedLength=$parent.StoredLength;decodedLength=if($parent.DecodedBytes){$parent.DecodedBytes.Length}else{0};storedSha256=$parent.StoredSha256;decodedSha256=$parent.DecodedSha256;bytesChangedByReader=($parent.StoredSha256 -cne $parent.DecodedSha256);offsetLayer=$parent.OffsetLayer;reason=$parent.Reason }
    })
    $storedLengthSum = ($rows | Measure-Object -Property storedLength -Sum).Sum
    $decodedLengthSum = ($rows | Measure-Object -Property decodedLength -Sum).Sum
    [void][IO.Directory]::CreateDirectory($EvidenceDirectory)
    $evidence=[pscustomobject]@{kind='dqix-nested-member-data-evidence';schemaVersion=1;romSha256=(Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant();sampleCount=$paths.Count;plainRange=$plainCount;layered=$layeredCount;unavailable=$unavailableCount;storedLengthSum=$storedLengthSum;decodedLengthSum=$decodedLengthSum;members=$rows;parentLayers=$parentEvidence}
    $evidence | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 -LiteralPath (Join-Path $EvidenceDirectory 'nested-member-data.json')
    $rows | Format-Table path,layout,romOffset,containerOffset,storedLength,decodedLength,storedSha256 -AutoSize
    Write-Output ("PASS: $($paths.Count) real nested relations, independent range bytes matched; plain=$plainCount layered=$layeredCount unavailable=$unavailableCount; evidence=$EvidenceDirectory")
}
