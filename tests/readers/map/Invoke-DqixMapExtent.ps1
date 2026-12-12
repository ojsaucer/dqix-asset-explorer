# Read-only map extent and the frame test.
#
# Measures, for each named map, the collision box of its area archive in stored units, then asks
# whether one axis order, one sign and one scale puts that map's cast positions and the doorway
# arrivals that lead into it inside the box, on two maps at once.
#
# Inputs, all read-only:
#   the ROM, through the census byte ranges (.col2 members inside <area>.amdj, maplist9.bin)
#   cast-placements.csv  from tests/readers/cast/Invoke-DqixCastTables.ps1
#   link-transitions.csv from tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1
#
# Run order matters: run the two readers above first, then this one with their CSVs.
[CmdletBinding()]
param(
    [string]$RomPath = 'C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds',
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v4\census.csv'),
    [string]$CastPlacements = 'C:/Users/johnn/AppData/Local/Temp/a03-npc/cast-out/cast-placements.csv',
    [string]$LinkTransitions = 'C:/Users/johnn/AppData/Local/Temp/a03-npc/driver-out4/link-transitions.csv',
    [string]$Areas = 'C01,C01M14',
    [string]$Out = (Join-Path $env:TEMP 'a03-extent')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }

function U16([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o + 1] -shl 8) }
function U32([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o + 1] -shl 8) -bor ([int]$b[$o + 2] -shl 16) -bor ([int]$b[$o + 3] -shl 24) }
function S16([byte[]]$b, [int]$o) { return [BitConverter]::ToInt16($b, $o) }

function Expand-Lz([byte[]]$src) {
    $size = ([int]$src[1]) -bor ([int]$src[2] -shl 8) -bor ([int]$src[3] -shl 16)
    if ($size -le 0 -or $size -gt 4194304) { throw "decoded size out of range: $size" }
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

# --- maplist9.bin: map id <-> map code -------------------------------------------------
$idOfCode = @{}
$codeOfId = @{}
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
        $id = [BitConverter]::ToInt32($mb, $valsAt)
        $off = [BitConverter]::ToInt32($mb, $valsAt + 4 * 4)
        $at = $so + $off
        $stop = $at
        while ($stop -lt $mb.Length -and $mb[$stop] -ne 0) { $stop++ }
        $code = $aki.GetString($mb, $at, $stop - $at)
        if ($code -ne '') {
            if (-not $idOfCode.ContainsKey($code)) { $idOfCode[$code] = $id }
            if (-not $codeOfId.ContainsKey($id)) { $codeOfId[$id] = $code }
        }
    }
    $recAt = $valsAt + $vc * 4
}

# --- collision boxes -------------------------------------------------------------------
$failures = New-Object System.Collections.Generic.List[string]
$areasSeen = 0
$boxes = New-Object System.Collections.Generic.List[object]
foreach ($areaRaw in ($Areas -split ',')) {
    $area = $areaRaw.Trim()
    if ($area -eq '') { continue }
    $areasSeen++
    $parent = $top["data/data/map/$area.amdj"]
    if (-not $parent) { $failures.Add("${area}: no archive"); continue }
    $members = @($censusRows | Where-Object { $_.container -eq "data/data/map/$area.amdj" -and $_.member_name -like '*.col2' })
    if ($members.Count -eq 0) { $failures.Add("${area}: no collision member"); continue }
    $minX = 1e9; $minY = 1e9; $minZ = 1e9
    $maxX = -1e9; $maxY = -1e9; $maxZ = -1e9
    $triangles = 0
    $exactBoxes = 0
    $looseBoxes = 0
    $shiftList = New-Object System.Collections.Generic.List[int]
    $parentOffset = [long]$parent.offset
    foreach ($m in $members) {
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
        # The header box must equal the box of the member's own vertices; if it does not, the parse is wrong.
        $hb0 = [double](S16 $b 8); $hb1 = [double](S16 $b 10); $hb2 = [double](S16 $b 12)
        $hb3 = [double](S16 $b 14); $hb4 = [double](S16 $b 16); $hb5 = [double](S16 $b 18)
        for ($t = 0; $t -lt $tc; $t++) {
            $tAt = $triAt + $t * 28
            for ($v = 0; $v -lt 3; $v++) {
                $x = [double](S16 $b ($tAt + $v * 6))
                $y = [double](S16 $b ($tAt + $v * 6 + 2))
                $z = [double](S16 $b ($tAt + $v * 6 + 4))
                if ($x -lt $minX) { $minX = $x }
                if ($x -gt $maxX) { $maxX = $x }
                if ($y -lt $minY) { $minY = $y }
                if ($y -gt $maxY) { $maxY = $y }
                if ($z -lt $minZ) { $minZ = $z }
                if ($z -gt $maxZ) { $maxZ = $z }
            }
        }
        $vx0 = 1e9; $vx1 = -1e9; $vy0 = 1e9; $vy1 = -1e9; $vz0 = 1e9; $vz1 = -1e9
        for ($t = 0; $t -lt $tc; $t++) {
            $tAt = $triAt + $t * 28
            for ($v = 0; $v -lt 3; $v++) {
                $x = [double](S16 $b ($tAt + $v * 6))
                $y = [double](S16 $b ($tAt + $v * 6 + 2))
                $z = [double](S16 $b ($tAt + $v * 6 + 4))
                if ($x -lt $vx0) { $vx0 = $x }; if ($x -gt $vx1) { $vx1 = $x }
                if ($y -lt $vy0) { $vy0 = $y }; if ($y -gt $vy1) { $vy1 = $y }
                if ($z -lt $vz0) { $vz0 = $z }; if ($z -gt $vz1) { $vz1 = $z }
            }
        }
        if ($vx0 -lt $hb0 -or $vx1 -gt $hb3 -or $vy0 -lt $hb1 -or $vy1 -gt $hb4 -or $vz0 -lt $hb2 -or $vz1 -gt $hb5) {
            $failures.Add("${area}: header box of $($m.member_name) does not enclose its own vertices")
            break
        }
        if ($vx0 -eq $hb0 -and $vx1 -eq $hb3 -and $vy0 -eq $hb1 -and $vy1 -eq $hb4 -and $vz0 -eq $hb2 -and $vz1 -eq $hb5) { $exactBoxes++ } else { $looseBoxes++ }
    }
    $mapId = $null
    if ($idOfCode.ContainsKey($area)) { $mapId = $idOfCode[$area] } else { $failures.Add("${area}: no maplist entry") }
    $shifts = ($shiftList | Sort-Object) -join '/'
    $boxes.Add([pscustomobject]@{
            area = $area; map_id = $mapId; collision_files = $members.Count; triangles = $triangles; shifts = $shifts
            exact_boxes = $exactBoxes; loose_boxes = $looseBoxes
            stored_min_x = $minX; stored_min_y = $minY; stored_min_z = $minZ
            stored_max_x = $maxX; stored_max_y = $maxY; stored_max_z = $maxZ
        })
}
$rom.Dispose()

# --- positions -------------------------------------------------------------------------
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
$divValues = @{ '1' = 1.0; '2' = 2.0; '4' = 4.0; '8' = 8.0; '16' = 16.0; '32' = 32.0; '64' = 64.0; '128' = 128.0; '256' = 256.0; '512' = 512.0; '1024' = 1024.0; '2048' = 2048.0; '4096' = 4096.0; '8192' = 8192.0; '16384' = 16384.0; '32768' = 32768.0 }
$orderNames = @('012', '021', '102', '120', '201', '210')
$signNames = @('+++', '++-', '+-+', '+--', '-++', '-+-', '--+', '---')

$rows = New-Object System.Collections.Generic.List[object]
foreach ($box in $boxes) {
    $castPts = New-Object System.Collections.Generic.List[object]
    if ($box.map_id -ne $null) {
        $key = [string]$box.map_id
        if ($castByMap.ContainsKey($key)) { $castPts = $castByMap[$key] }
    }
    $arrPts = New-Object System.Collections.Generic.List[object]
    if ($arrivalsByCode.ContainsKey($box.area)) { $arrPts = $arrivalsByCode[$box.area] }
    $bx0 = [double]($box.stored_min_x); $by0 = [double]($box.stored_min_y); $bz0 = [double]($box.stored_min_z)
    $bx1 = [double]($box.stored_max_x); $by1 = [double]($box.stored_max_y); $bz1 = [double]($box.stored_max_z)
    foreach ($divName in $divNames) {
        $d = $divValues[$divName]
        $lo0 = $bx0 / $d; $lo1 = $by0 / $d; $lo2 = $bz0 / $d
        $hi0 = $bx1 / $d; $hi1 = $by1 / $d; $hi2 = $bz1 / $d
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
                $hitCast = 0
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
                $hitArr = 0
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
                        area = $box.area; divisor = $divName; axis_order = $orderName; signs = $signName
                        cast_points = $castPts.Count; cast_inside = $hitCast
                        arrival_points = $arrPts.Count; arrival_inside = $hitArr
                        cast_fraction = [math]::Round($fracCast, 4); arrival_fraction = [math]::Round($fracArr, 4)
                        fraction_sum = [math]::Round($fracCast + $fracArr, 4)
                    })
            }
        }
    }
}

$boxes | Export-Csv -LiteralPath (Join-Path $Out 'map-boxes.csv') -NoTypeInformation -Encoding UTF8
$rows | Export-Csv -LiteralPath (Join-Path $Out 'frame-candidates.csv') -NoTypeInformation -Encoding UTF8

# --- report ----------------------------------------------------------------------------
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("areas: $(($boxes | ForEach-Object { $_.area }) -join ', ')")
$lines.Add("maplist9: $entries entries, $($idOfCode.Count) codes")
foreach ($b in $boxes) {
    $lines.Add(("box {0}: id={1} files={2} triangles={3} shifts={4} header_box_exact={5} loose={6} stored x[{7}..{8}] y[{9}..{10}] z[{11}..{12}]" -f `
                $b.area, $b.map_id, $b.collision_files, $b.triangles, $b.shifts, $b.exact_boxes, $b.loose_boxes,
                $b.stored_min_x, $b.stored_max_x, $b.stored_min_y, $b.stored_max_y, $b.stored_min_z, $b.stored_max_z))
}
$lines.Add('')
$lines.Add('tightest divisor that still holds every point, per mapping (larger is tighter):')
$tight = New-Object System.Collections.Generic.List[object]
foreach ($b in $boxes) {
    $byKey = @{}
    foreach ($r in ($rows | Where-Object { $_.area -eq $b.area })) {
        if ($r.fraction_sum -lt 1.999) { continue }
        if ($r.cast_points -eq 0 -or $r.arrival_points -eq 0) { continue }
        $key = "$($r.axis_order)|$($r.signs)"
        $dv = $divValues[$r.divisor]
        if (-not $byKey.ContainsKey($key) -or $byKey[$key] -lt $dv) { $byKey[$key] = $dv }
    }
    $ordered = $byKey.GetEnumerator() | Sort-Object -Property Value -Descending | Select-Object -First 5
    foreach ($e in $ordered) {
        $lines.Add(("  {0}: order|signs={1} tightest divisor={2}" -f $b.area, $e.Key, $e.Value))
        $tight.Add([pscustomobject]@{ area = $b.area; mapping = $e.Key; tightest_divisor = $e.Value })
    }
}
$lines.Add('')
$lines.Add('divisors where one mapping holds every point on every map:')
$common = New-Object System.Collections.Generic.List[object]
foreach ($orderName in $orderNames) {
    foreach ($signName in $signNames) {
        $dmax = $null
        foreach ($divName in $divNames) {
            $ok = $true
            foreach ($b in $boxes) {
                $r = $rows | Where-Object { $_.area -eq $b.area -and $_.divisor -eq $divName -and $_.axis_order -eq $orderName -and $_.signs -eq $signName } | Select-Object -First 1
                if ($null -eq $r -or $r.fraction_sum -lt 1.999 -or $r.cast_points -eq 0 -or $r.arrival_points -eq 0) { $ok = $false; break }
            }
            if ($ok) { $dmax = $divValues[$divName] }
        }
        if ($dmax -ne $null) {
            $common.Add([pscustomobject]@{ mapping = "$orderName|$signName"; largest_common_divisor = $dmax })
            $lines.Add(("  order|signs={0}|{1} holds on every map up to divisor {2}" -f $orderName, $signName, $dmax))
        }
    }
}
if ($common.Count -eq 0) { $lines.Add('  none') }
$tight | Export-Csv -LiteralPath (Join-Path $Out 'frame-tightest.csv') -NoTypeInformation -Encoding UTF8
$common | Export-Csv -LiteralPath (Join-Path $Out 'frame-common.csv') -NoTypeInformation -Encoding UTF8
$lines.Add('')
foreach ($f in $failures) { $lines.Add("FAIL: $f") }
$lines | Set-Content -LiteralPath (Join-Path $Out 'frame-report.txt') -Encoding UTF8
$lines | ForEach-Object { Write-Output $_ }
if ($failures.Count -ne 0) { exit 1 }
exit 0
