# Read-only map extent: the placed collision box of one or more maps, and the frame test.
#
# The stored .col2 vertices are mesh-local. Each mesh is placed by a 0x6F record in the .amdj
# scene script: key, resource, position (floats, map units), parent, then optionally a second
# and a third vector. This reader applies the position and the local box at 1/4096, keeps the
# unplaced union beside it, and then tests the frame.
#
# Inputs, all read-only:
#   the ROM through the census byte ranges (.col2 and .bmdj members of <area>.amdj, maplist9.bin)
#   cast-placements.csv  from tests/readers/cast/Invoke-DqixCastTables.ps1
#   link-transitions.csv from tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1
[CmdletBinding()]
param(
    [string]$RomPath = 'C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds',
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v4\census.csv'),
    [string]$CastPlacements = 'C:/Users/johnn/AppData/Local/Temp/a03-npc/cast-out/cast-placements.csv',
    [string]$LinkTransitions = 'C:/Users/johnn/AppData/Local/Temp/a03-npc/driver-out4/link-transitions.csv',
    [string]$LinkRegions = 'C:/Users/johnn/AppData/Local/Temp/a03-npc/driver-out4/link-regions.csv',
    [string]$Areas = 'C01,C01M14,C01M15,M01,M02,C02',
    [string]$Out = (Join-Path $env:TEMP 'a03-extent'),
    [switch]$Dump
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }

function U16([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o + 1] -shl 8) }
function U32([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o + 1] -shl 8) -bor ([int]$b[$o + 2] -shl 16) -bor ([int]$b[$o + 3] -shl 24) }
function S16([byte[]]$b, [int]$o) { return [BitConverter]::ToInt16($b, $o) }
function I32([byte[]]$b, [int]$o) { return [BitConverter]::ToInt32($b, $o) }
function F32([byte[]]$b, [int]$o) { return [BitConverter]::ToSingle($b, $o) }

function Expand-Lz([byte[]]$src) {
    $size = ([int]$src[1]) -bor ([int]$src[2] -shl 8) -bor ([int]$src[3] -shl 16)
    if ($size -le 0 -or $size -gt 8388608) { throw "decoded size out of range: $size" }
    $dst = New-Object byte[] $size
    $si = 4; $di = 0
    while ($di -lt $size) {
        $flags = [int]$src[$si]; $si++
        for ($bit = 7; $bit -ge 0 -and $di -lt $size; $bit--) {
            if ((($flags -shr $bit) -band 1) -eq 0) { $dst[$di] = $src[$si]; $di++; $si++ }
            else {
                $b1 = [int]$src[$si]; $b2 = [int]$src[$si + 1]; $si += 2
                $len = ($b1 -shr 4) + 3
                $disp = ((($b1 -band 0x0F) -shl 8) -bor $b2) + 1
                if ($disp -gt $di) { throw 'LZ back-reference before start' }
                for ($k = 0; $k -lt $len -and $di -lt $size; $k++) { $dst[$di] = $dst[$di - $disp]; $di++ }
            }
        }
    }
    return , $dst
}

$aki = [Text.Encoding]::GetEncoding(932)

# Scene script walk, mirroring DqixAreaScenes.ScriptBody: u16 opcode, argc at +2, two type bits
# per argument, arguments padded to a word, then argc 32-bit values.
function Read-Script([byte[]]$b) {
    $count = U32 $b 0
    $start = U32 $b 4
    $length = U32 $b 8
    if ($start -lt 16 -or $start + $length -gt $b.Length) { throw "script string pool out of range: start=$start length=$length of $($b.Length)" }
    $out = New-Object System.Collections.Generic.List[object]
    $pos = 16
    for ($j = 0; $j -lt $count; $j++) {
        if ($pos + 4 -gt $start) { throw 'instruction overlaps the string pool' }
        $op = U16 $b $pos
        $argc = [int]$b[$pos + 2]
        if ($argc -gt 128) { throw "argument limit: $argc" }
        $argsAt = $pos + ((3 + [int][math]::Ceiling($argc / 4) + 3) -band (-bnot 3))
        if ($argsAt + $argc * 4 -gt $start) { throw 'arguments overlap the string pool' }
        $vals = New-Object object[] $argc
        $kinds = New-Object int[] $argc
        for ($i = 0; $i -lt $argc; $i++) {
            $kind = (([int]$b[$pos + 3 + [int][math]::Floor($i / 4)] -shr (2 * ($i % 4))) -band 3)
            $kinds[$i] = $kind
            if ($kind -eq 1) { $vals[$i] = (I32 $b ($argsAt + $i * 4)) }
            elseif ($kind -eq 2) { $vals[$i] = [double](F32 $b ($argsAt + $i * 4)) }
            elseif ($kind -eq 0) {
                $off = I32 $b ($argsAt + $i * 4)
                if ($off -lt 0) { $vals[$i] = $null }
                else {
                    $at = $start + $off
                    $stop = $at
                    while ($stop -lt $start + $length -and $b[$stop] -ne 0) { $stop++ }
                    $vals[$i] = $aki.GetString($b, $at, $stop - $at)
                }
            }
            else { throw 'unsupported argument tag 3' }
        }
        $out.Add([pscustomobject]@{ Opcode = $op; Args = $vals; Kinds = $kinds })
        $pos = $argsAt + $argc * 4
    }
    return $out
}

$censusRows = Import-Csv -LiteralPath $Census
$top = @{}
foreach ($r in $censusRows) { if ($r.depth -eq '0' -and -not $top.ContainsKey($r.path)) { $top[$r.path] = $r } }

$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
function Read-Range([long]$offset, [int]$size) {
    $buf = New-Object byte[] $size
    $rom.Position = $offset
    $read = 0
    while ($read -lt $size) { $n = $rom.Read($buf, $read, $size - $read); if ($n -le 0) { throw 'ROM read short' }; $read += $n }
    return , $buf
}

# maplist9.bin: map id <-> map code
$idOfCode = @{}
$ml = $top['data/data/map/maplist9.bin']
if (-not $ml) { throw 'maplist9.bin not in the census' }
$mb = [byte[]](Read-Range ([long]$ml.offset) ([int]$ml.size))
$rc = U32 $mb 0
$so = U32 $mb 4
$recAt = 16
$entries = 0
for ($j = 0; $j -lt $rc; $j++) {
    $tag = U16 $mb $recAt
    $vc = [int]$mb[$recAt + 2]
    $types = ($vc + 3) -shr 2
    $valsAt = $recAt + ((3 + $types + 3) -band (-bnot 3))
    if ($tag -eq 0x67 -and $vc -eq 22) {
        $entries++
        $id = I32 $mb $valsAt
        $off = I32 $mb ($valsAt + 16)
        $at = $so + $off
        $stop = $at
        while ($stop -lt $mb.Length -and $mb[$stop] -ne 0) { $stop++ }
        $code = $aki.GetString($mb, $at, $stop - $at)
        if ($code -ne '' -and -not $idOfCode.ContainsKey($code)) { $idOfCode[$code] = $id }
    }
    $recAt = $valsAt + $vc * 4
}

$failures = New-Object System.Collections.Generic.List[string]
$notes = New-Object System.Collections.Generic.List[string]
$boxes = New-Object System.Collections.Generic.List[object]

foreach ($areaRaw in ($Areas -split ',')) {
    $area = $areaRaw.Trim()
    if ($area -eq '') { continue }
    $parent = $top["data/data/map/$area.amdj"]
    if (-not $parent) { $failures.Add("${area}: no archive"); continue }
    $parentOffset = [long]$parent.offset
    $allMembers = @($censusRows | Where-Object { $_.container -eq "data/data/map/$area.amdj" })
    $colMembers = @($allMembers | Where-Object { $_.member_name -like '*.col2' })
    $bmdjMembers = @($allMembers | Where-Object { $_.member_name -like '*.bmdj' })
    if ($colMembers.Count -eq 0) { $failures.Add("${area}: no collision member"); continue }
    if ($bmdjMembers.Count -eq 0) { $failures.Add("${area}: no scene script"); continue }

    # -- placements from every .bmdj of the archive
    $keys = @{}
    $placements = New-Object System.Collections.Generic.List[object]
    $vexCounts = @{ 0 = 0; 1 = 0; 2 = 0 }
    $posKindInt = 0
    foreach ($m in $bmdjMembers) {
        $b = [byte[]](Read-Range ($parentOffset + [long]$m.offset) ([int]$m.size))
        if ($b.Length -ge 4 -and $b[0] -eq 0x10) { $b = [byte[]](Expand-Lz $b) }
        $instr = Read-Script $b
        if ($Dump) {
            $shown = 0
            foreach ($i in $instr) {
                if ($i.Opcode -ne 0x6F) { continue }
                if ($shown -ge 40) { break }
                $shown++
                $parts = New-Object System.Collections.Generic.List[string]
                for ($a = 0; $a -lt $i.Args.Length; $a++) { $parts.Add("$a/$($i.Kinds[$a])=$($i.Args[$a])") }
                Write-Output ("  raw 0x6F argc=$($i.Args.Length): $($parts -join ' ')")
            }
        }
        foreach ($i in $instr) {
            if ($i.Opcode -eq 0x6C) {
                if ($i.Args.Length -lt 2) { $failures.Add("${area}: 0x6C with $($i.Args.Length) arguments"); break }
                $key = [int]$i.Args[0]
                $name = [string]$i.Args[1]
                $stem = [IO.Path]::GetFileNameWithoutExtension($name)
                if (-not $keys.ContainsKey($key)) { $keys[$key] = $stem }
            }
            elseif ($i.Opcode -eq 0x6F) {
                $n = $i.Args.Length
                if (-not ($n -eq 7 -or $n -eq 10 -or $n -eq 13 -or $n -eq 14)) { $failures.Add("${area}: 0x6F with $n arguments"); continue }
                if ($i.Kinds[2] -ne 2) { $posKindInt++ }
                $px = [double]$i.Args[2]; $py = [double]$i.Args[3]; $pz = [double]$i.Args[4]
                if ($i.Kinds[2] -ne 2) { $px = $px / 4096.0; $py = $py / 4096.0; $pz = $pz / 4096.0 }
                $v2 = $null; $v3 = $null
                if ($n -ge 10) { $v2 = @([double]$i.Args[7], [double]$i.Args[8], [double]$i.Args[9]) }
                if ($n -ge 13) { $v3 = @([double]$i.Args[10], [double]$i.Args[11], [double]$i.Args[12]) }
                $vecs = 0
                if ($null -ne $v2) { $vecs++ }
                if ($null -ne $v3) { $vecs++ }
                $vexCounts[$vecs] = $vexCounts[$vecs] + 1
                $name = ''
                if ($n -ge 7 -and $i.Kinds[6] -eq 0 -and $null -ne $i.Args[6]) { $name = [string]$i.Args[6] }
                $placements.Add([pscustomobject]@{
                        key = [int]$i.Args[0]; resource = [int]$i.Args[1]; parent = [int]$i.Args[5]; name = $name
                        x = $px; y = $py; z = $pz; v2 = $v2; v3 = $v3; argc = $n; script = $m.member_name
                    })
            }
        }
    }

    if ($Dump) {
        $named = @($placements | Where-Object { $_.name -ne '' })
        Write-Output ("  named placements={0}: {1}" -f $named.Count, (($named | ForEach-Object { "$($_.name)@$($_.x),$($_.y),$($_.z)" }) -join ' '))
    }

    # -- local and placed boxes per collision member
    $localMinX = 1e9; $localMinY = 1e9; $localMinZ = 1e9
    $localMaxX = -1e9; $localMaxY = -1e9; $localMaxZ = -1e9
    $placedMinX = 1e9; $placedMinY = 1e9; $placedMinZ = 1e9
    $placedMaxX = -1e9; $placedMaxY = -1e9; $placedMaxZ = -1e9
    $triangles = 0; $exactBoxes = 0; $looseBoxes = 0
    $placedMeshes = 0; $unplacedMeshes = 0; $throughParent = 0; $nonDefaultVectors = 0
    $doorCentres = New-Object System.Collections.Generic.List[object]
    foreach ($p in $placements) {
        if ($null -ne $p.v2 -and -not ($p.v2[0] -eq 1 -and $p.v2[1] -eq 1 -and $p.v2[2] -eq 1)) { $nonDefaultVectors++ }
        elseif ($null -ne $p.v3 -and -not ($p.v3[0] -eq 0 -and $p.v3[1] -eq 0 -and $p.v3[2] -eq 0)) { $nonDefaultVectors++ }
    }
    $shiftList = New-Object System.Collections.Generic.List[int]
    foreach ($m in $colMembers) {
        $b = [byte[]](Read-Range ($parentOffset + [long]$m.offset) ([int]$m.size))
        if ($b.Length -ge 4 -and $b[0] -eq 0x10) { $b = [byte[]](Expand-Lz $b) }
        if ($b.Length -lt 0x3C) { $failures.Add("${area}: short member $($m.member_name)"); break }
        if ((U32 $b 0) -ne 3) { $failures.Add("${area}: member $($m.member_name) header marker is not 3"); break }
        $shift = U32 $b 4
        if ($shift -gt 5) { $failures.Add("${area}: member $($m.member_name) shift $shift is out of range"); break }
        $shiftList.Add($shift)
        $tc = [int](U32 $b 0x14)
        $triAt = [int](U32 $b 0x24)
        if ($triAt + $tc * 28 -gt $b.Length) { $failures.Add("${area}: member $($m.member_name) triangle section is out of range"); break }
        $triangles += $tc
        $hb0 = [double](S16 $b 8); $hb1 = [double](S16 $b 10); $hb2 = [double](S16 $b 12)
        $hb3 = [double](S16 $b 14); $hb4 = [double](S16 $b 16); $hb5 = [double](S16 $b 18)
        $mx0 = 1e9; $my0 = 1e9; $mz0 = 1e9; $mx1 = -1e9; $my1 = -1e9; $mz1 = -1e9
        for ($t = 0; $t -lt $tc; $t++) {
            $tAt = $triAt + $t * 28
            for ($v = 0; $v -lt 3; $v++) {
                $x = [double](S16 $b ($tAt + $v * 6))
                $y = [double](S16 $b ($tAt + $v * 6 + 2))
                $z = [double](S16 $b ($tAt + $v * 6 + 4))
                if ($x -lt $mx0) { $mx0 = $x }
                if ($x -gt $mx1) { $mx1 = $x }
                if ($y -lt $my0) { $my0 = $y }
                if ($y -gt $my1) { $my1 = $y }
                if ($z -lt $mz0) { $mz0 = $z }
                if ($z -gt $mz1) { $mz1 = $z }
            }
        }
        if ($mx0 -lt $hb0 -or $mx1 -gt $hb3 -or $my0 -lt $hb1 -or $my1 -gt $hb4 -or $mz0 -lt $hb2 -or $mz1 -gt $hb5) {
            $failures.Add("${area}: header box of $($m.member_name) does not enclose its own vertices")
            break
        }
        if ($mx0 -eq $hb0 -and $mx1 -eq $hb3 -and $my0 -eq $hb1 -and $my1 -eq $hb4 -and $mz0 -eq $hb2 -and $mz1 -eq $hb5) { $exactBoxes++ } else { $looseBoxes++ }
        if ($mx0 -lt $localMinX) { $localMinX = $mx0 }; if ($mx1 -gt $localMaxX) { $localMaxX = $mx1 }
        if ($my0 -lt $localMinY) { $localMinY = $my0 }; if ($my1 -gt $localMaxY) { $localMaxY = $my1 }
        if ($mz0 -lt $localMinZ) { $localMinZ = $mz0 }; if ($mz1 -gt $localMaxZ) { $localMaxZ = $mz1 }

        # Place it. A named 0x6F record is the mesh instance; its position is its parent's when it
        # names a parent, else its own. The record's own name is at argument 6.
        # A collision member carries 'A' at index 3 where the placed instance carries 'M' (C01A14D1 -> C01M14D1).
        $stem = [IO.Path]::GetFileNameWithoutExtension($m.member_name)
        $stemKey = $stem
        if ($stem.Length -ge 4 -and $stem[3] -eq 'A') { $stemKey = $stem.Substring(0, 3) + 'M' + $stem.Substring(4) }
        $mine = @($placements | Where-Object { $_.name -eq $stemKey })
        if ($Dump) {
            Write-Output ("  {0} shift={1} tri={2} placements={3} local=[{4:F0}..{5:F0} {6:F0}..{7:F0} {8:F0}..{9:F0}]" -f `
                    $m.member_name, $shift, $tc, $mine.Count, $mx0, $mx1, $my0, $my1, $mz0, $mz1)
            foreach ($p in $mine) { Write-Output ("    key={0} parent={1} own=({2:F3},{3:F3},{4:F3}) v2={5} v3={6}" -f $p.key, $p.parent, $p.x, $p.y, $p.z, ($p.v2 -join ','), ($p.v3 -join ',')) }
        }
        if ($mine.Count -eq 0) { $unplacedMeshes++; continue }
        $placedMeshes++
        # The mesh's own stored coordinates are at 1/4096 of a map unit, scaled by 2 ** shift.
        $mf = [math]::Pow(2, [double]$shift)
        foreach ($p in $mine) {
            $tx = $p.x; $ty = $p.y; $tz = $p.z
            if ($p.parent -ge 0) {
                $node = @($placements | Where-Object { $_.key -eq $p.parent -and $_.parent -eq -1 } | Select-Object -First 1)
                if ($node.Count -gt 0) { $tx = $node[0].x; $ty = $node[0].y; $tz = $node[0].z; $throughParent++ }
            }
            $wx0 = $tx + $mx0 * $mf / 4096.0; $wx1 = $tx + $mx1 * $mf / 4096.0
            $wy0 = $ty + $my0 * $mf / 4096.0; $wy1 = $ty + $my1 * $mf / 4096.0
            $wz0 = $tz + $mz0 * $mf / 4096.0; $wz1 = $tz + $mz1 * $mf / 4096.0
            if ($wx0 -lt $placedMinX) { $placedMinX = $wx0 }; if ($wx1 -gt $placedMaxX) { $placedMaxX = $wx1 }
            if ($wy0 -lt $placedMinY) { $placedMinY = $wy0 }; if ($wy1 -gt $placedMaxY) { $placedMaxY = $wy1 }
            if ($wz0 -lt $placedMinZ) { $placedMinZ = $wz0 }; if ($wz1 -gt $placedMaxZ) { $placedMaxZ = $wz1 }
            if ($tc -le 4) {
                $doorCentres.Add([pscustomobject]@{ mesh = $m.member_name; x = ($wx0 + $wx1) / 2.0; y = ($wy0 + $wy1) / 2.0; z = ($wz0 + $wz1) / 2.0 })
            }
        }
    }
    $mapId = $null
    if ($idOfCode.ContainsKey($area)) { $mapId = $idOfCode[$area] } else { $failures.Add("${area}: no maplist entry") }
    # Door check: a placed quad should stand on a doorway record (0x73, type 2) of the same archive.
    $regions = @()
    if (Test-Path -LiteralPath $LinkRegions) {
        $regions = @((Import-Csv -LiteralPath $LinkRegions) | Where-Object { $_.area -eq $area -and $_.region_type -eq '2' })
    }
    $doorMatched = 0; $doorDistanceSum = 0.0; $doorDistanceMax = 0.0
    foreach ($dc in $doorCentres) {
        $best = 1e9
        foreach ($r in $regions) {
            $dx = $dc.x - [double]$r.centre_x; $dy = $dc.y - [double]$r.centre_y; $dz = $dc.z - [double]$r.centre_z
            $dist = [math]::Sqrt($dx * $dx + $dy * $dy + $dz * $dz)
            if ($dist -lt $best) { $best = $dist }
        }
        if ($best -le 1.5) { $doorMatched++ }
        if ($best -lt 1e9) { $doorDistanceSum += $best; if ($best -gt $doorDistanceMax) { $doorDistanceMax = $best } }
    }
    $doorMean = 0.0
    if ($doorCentres.Count -gt 0) { $doorMean = $doorDistanceSum / $doorCentres.Count }

    $photos = @{}
    $photos['0'] = $vexCounts[0]; $photos['1'] = $vexCounts[1]; $photos['2'] = $vexCounts[2]
    $boxes.Add([pscustomobject]@{
            area = $area; map_id = $mapId; collision_files = $colMembers.Count; triangles = $triangles
            shifts = (($shiftList | Sort-Object) -join '/'); exact_boxes = $exactBoxes; loose_boxes = $looseBoxes
            placements = $placements.Count; placed_meshes = $placedMeshes; unplaced_meshes = $unplacedMeshes
            through_parent = $throughParent; non_default_vectors = $nonDefaultVectors
            door_meshes = $doorCentres.Count; door_regions = $regions.Count; door_matched = $doorMatched
            door_mean = [math]::Round($doorMean, 3); door_max = [math]::Round($doorDistanceMax, 3)
            int_positions = $posKindInt
            local_min_x = $localMinX; local_min_y = $localMinY; local_min_z = $localMinZ
            local_max_x = $localMaxX; local_max_y = $localMaxY; local_max_z = $localMaxZ
            placed_min_x = $placedMinX; placed_min_y = $placedMinY; placed_min_z = $placedMinZ
            placed_max_x = $placedMaxX; placed_max_y = $placedMaxY; placed_max_z = $placedMaxZ
        })
    $notes.Add(("{0}: placements={1} with 0/1/2 extra vectors={2}/{3}/{4} placed meshes={5} unplaced={6} through parent={7}" -f `
                $area, $placements.Count, $vexCounts[0], $vexCounts[1], $vexCounts[2], $placedMeshes, $unplacedMeshes, $throughParent))
    $notes.Add(("{0}: door quads={1} doorway records={2} matched within 1.5 units={3} mean={4} max={5}" -f `
                $area, $doorCentres.Count, $regions.Count, $doorMatched, [math]::Round($doorMean, 3), [math]::Round($doorDistanceMax, 3)))
}
$rom.Dispose()

# -- positions
$castByMap = @{}
foreach ($c in (Import-Csv -LiteralPath $CastPlacements)) {
    if ($c.x -eq '' -or $c.x -eq $null) { continue }
    $key = [string]$c.map_id
    if (-not $castByMap.ContainsKey($key)) { $castByMap[$key] = New-Object System.Collections.Generic.List[object] }
    $castByMap[$key].Add([pscustomobject]@{ X = [double]$c.x; Y = [double]$c.y; Z = [double]$c.z })
}
$arrivalsByCode = @{}
foreach ($c in (Import-Csv -LiteralPath $LinkTransitions)) {
    if ($c.arrival_x -eq '' -or $c.arrival_x -eq $null) { continue }
    $key = $c.destination
    if (-not $arrivalsByCode.ContainsKey($key)) { $arrivalsByCode[$key] = New-Object System.Collections.Generic.List[object] }
    $arrivalsByCode[$key].Add([pscustomobject]@{ X = [double]$c.arrival_x; Y = [double]$c.arrival_y; Z = [double]$c.arrival_z })
}

$divNames = @('1', '2', '4', '8', '16', '32', '64', '128', '256', '512', '1024', '2048', '4096', '8192', '16384', '32768')
$orderNames = @('012', '021', '102', '120', '201', '210')
$signNames = @('+++', '++-', '+-+', '+--', '-++', '-+-', '--+', '---')
$rows = New-Object System.Collections.Generic.List[object]

foreach ($box in $boxes) {
    if ($box.placed_meshes -eq 0) { continue }
    $castPts = New-Object System.Collections.Generic.List[object]
    if ($box.map_id -ne $null) {
        $key = [string]$box.map_id
        if ($castByMap.ContainsKey($key)) { $castPts = $castByMap[$key] }
    }
    $arrPts = New-Object System.Collections.Generic.List[object]
    if ($arrivalsByCode.ContainsKey($box.area)) { $arrPts = $arrivalsByCode[$box.area] }
    $bx0 = [double]($box.placed_min_x); $by0 = [double]($box.placed_min_y); $bz0 = [double]($box.placed_min_z)
    $bx1 = [double]($box.placed_max_x); $by1 = [double]($box.placed_max_y); $bz1 = [double]($box.placed_max_z)
    foreach ($marginName in @('0', '1', '2')) {
    $mg = [double]$marginName
    foreach ($divName in $divNames) {
        $d = [double]$divName
        $lo0 = $bx0 / $d - $mg; $lo1 = $by0 / $d - $mg; $lo2 = $bz0 / $d - $mg
        $hi0 = $bx1 / $d + $mg; $hi1 = $by1 / $d + $mg; $hi2 = $bz1 / $d + $mg
        foreach ($orderName in $orderNames) {
            foreach ($signName in $signNames) {
                $s0 = 1; $s1 = 1; $s2 = 1
                if ($signName[0] -eq '-') { $s0 = -1 }
                if ($signName[1] -eq '-') { $s1 = -1 }
                if ($signName[2] -eq '-') { $s2 = -1 }
                $L0 = $lo0; $H0 = $hi0
                if ($s0 -lt 0) { $L0 = -$hi0; $H0 = -$lo0 }
                $L1 = $lo1; $H1 = $hi1
                if ($s1 -lt 0) { $L1 = -$hi1; $H1 = -$lo1 }
                $L2 = $lo2; $H2 = $hi2
                if ($s2 -lt 0) { $L2 = -$hi2; $H2 = -$lo2 }
                $hitCast = 0; $hitArr = 0
                foreach ($p in $castPts) {
                    $X = $p.X * $s0; $Y = $p.Y * $s1; $Z = $p.Z * $s2
                    $u = $X; $v = $Y; $w = $Z
                    if ($orderName -eq '021') { $v = $Z; $w = $Y }
                    elseif ($orderName -eq '102') { $u = $Y; $v = $X }
                    elseif ($orderName -eq '120') { $u = $Y; $v = $Z; $w = $X }
                    elseif ($orderName -eq '201') { $u = $Z; $v = $X; $w = $Y }
                    elseif ($orderName -eq '210') { $u = $Z; $v = $Y; $w = $X }
                    if ($u -ge $L0 -and $u -le $H0 -and $v -ge $L1 -and $v -le $H1 -and $w -ge $L2 -and $w -le $H2) { $hitCast++ }
                }
                foreach ($p in $arrPts) {
                    $X = $p.X * $s0; $Y = $p.Y * $s1; $Z = $p.Z * $s2
                    $u = $X; $v = $Y; $w = $Z
                    if ($orderName -eq '021') { $v = $Z; $w = $Y }
                    elseif ($orderName -eq '102') { $u = $Y; $v = $X }
                    elseif ($orderName -eq '120') { $u = $Y; $v = $Z; $w = $X }
                    elseif ($orderName -eq '201') { $u = $Z; $v = $X; $w = $Y }
                    elseif ($orderName -eq '210') { $u = $Z; $v = $Y; $w = $X }
                    if ($u -ge $L0 -and $u -le $H0 -and $v -ge $L1 -and $v -le $H1 -and $w -ge $L2 -and $w -le $H2) { $hitArr++ }
                }
                $fracCast = 0.0
                if ($castPts.Count -gt 0) { $fracCast = [double]$hitCast / [double]$castPts.Count }
                $fracArr = 0.0
                if ($arrPts.Count -gt 0) { $fracArr = [double]$hitArr / [double]$arrPts.Count }
                $rows.Add([pscustomobject]@{
                        area = $box.area; margin = $marginName; divisor = $divName; axis_order = $orderName; signs = $signName
                        cast_points = $castPts.Count; cast_inside = $hitCast
                        arrival_points = $arrPts.Count; arrival_inside = $hitArr
                        cast_fraction = [math]::Round($fracCast, 4); arrival_fraction = [math]::Round($fracArr, 4)
                        fraction_sum = [math]::Round($fracCast + $fracArr, 4)
                    })
            }
        }
    }
    }
}

$boxes | Export-Csv -LiteralPath (Join-Path $Out 'map-boxes.csv') -NoTypeInformation -Encoding UTF8
$rows | Export-Csv -LiteralPath (Join-Path $Out 'frame-candidates.csv') -NoTypeInformation -Encoding UTF8

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("areas: $(($boxes | ForEach-Object { $_.area }) -join ', ')")
$lines.Add("maplist9: $entries entries, $($idOfCode.Count) codes")
foreach ($n in $notes) { $lines.Add($n) }
foreach ($b in $boxes) {
    $lines.Add(("{0}: id={1} files={2} triangles={3} shifts={4} header_exact={5} loose={6}" -f `
                $b.area, $b.map_id, $b.collision_files, $b.triangles, $b.shifts, $b.exact_boxes, $b.loose_boxes))
    $lines.Add(("  placed   x[{0:F2}..{1:F2}] y[{2:F2}..{3:F2}] z[{4:F2}..{5:F2}]" -f $b.placed_min_x, $b.placed_max_x, $b.placed_min_y, $b.placed_max_y, $b.placed_min_z, $b.placed_max_z))
    $lines.Add(("  unplaced x[{0:F2}..{1:F2}] y[{2:F2}..{3:F2}] z[{4:F2}..{5:F2}] (stored units over 4096)" -f `
                ($b.local_min_x / 4096.0), ($b.local_max_x / 4096.0), ($b.local_min_y / 4096.0), ($b.local_max_y / 4096.0), ($b.local_min_z / 4096.0), ($b.local_max_z / 4096.0)))
}
$lines.Add('')
$lines.Add('tightest divisor that holds every cast point and arrival, per map, margin 1 map unit:')
foreach ($b in $boxes) {
    if ($b.placed_meshes -eq 0) { $lines.Add("  $($b.area): no placed mesh"); continue }
    $byKey = @{}
    foreach ($r in ($rows | Where-Object { $_.area -eq $b.area -and $_.margin -eq '1' })) {
        if ($r.fraction_sum -lt 1.999) { continue }
        if ($r.cast_points -eq 0 -or $r.arrival_points -eq 0) { continue }
        $key = "$($r.axis_order)|$($r.signs)"
        $dv = [double]$r.divisor
        if (-not $byKey.ContainsKey($key) -or $byKey[$key] -lt $dv) { $byKey[$key] = $dv }
    }
    $ordered = $byKey.GetEnumerator() | Sort-Object -Property Value -Descending | Select-Object -First 4
    foreach ($e in $ordered) { $lines.Add(("  {0}: order|signs={1} tightest divisor={2}" -f $b.area, $e.Key, $e.Value)) }
    if ($byKey.Count -eq 0) { $lines.Add("  $($b.area): nothing holds every point at any divisor") }
}
$lines.Add('')
foreach ($marginName in @('0', '1', '2')) {
    $lines.Add("mappings that hold every point on at least three maps, divisor 1, margin $marginName map units:")
    $full = @($rows | Where-Object { $_.margin -eq $marginName -and $_.divisor -eq '1' -and $_.fraction_sum -ge 1.999 -and $_.cast_points -gt 0 -and $_.arrival_points -gt 0 })
    $found = 0
    foreach ($orderName in $orderNames) {
        foreach ($signName in $signNames) {
            $maps = @($full | Where-Object { $_.axis_order -eq $orderName -and $_.signs -eq $signName } | Select-Object -ExpandProperty area -Unique)
            if ($maps.Count -ge 3) { $lines.Add(("  order|signs={0}|{1} maps={2} ({3})" -f $orderName, $signName, $maps.Count, ($maps -join ','))); $found++ }
        }
    }
    if ($found -eq 0) { $lines.Add('  none') }
}
foreach ($f in $failures) { $lines.Add("FAIL: $f") }
$lines | Set-Content -LiteralPath (Join-Path $Out 'frame-report.txt') -Encoding UTF8
$lines | ForEach-Object { Write-Output $_ }
if ($failures.Count -ne 0) { exit 1 }
exit 0
