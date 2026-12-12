# Read-only area-script inventory: every AMDJ (.bmdj) and AMBL (.bmbl) script in the census,
# decoded from the ROM byte range the census names. Nothing is unpacked to disk, nothing is
# written outside -Out, and the ROM is opened read-only.
#
# It proves the placement and link-table dialects that carry positions:
#   0x6F  in the AMDJ scene script   the placement record the area manifest reads
#   0x73  in the AMBL scene script   a region: a type, a centre, a size and two angles
#   0x74  in the AMBL scene script   the record that always follows 0x73
#   0x72  in the AMBL scene script   the other doorway form: a volume, a destination, an arrival
#   0x6E  in the AMBL scene script   the map's start point, four floats
#
# The meanings written into docs/specs/map-link-table.md come from the public reading of the
# consumer code in DQIX/wiki (commit 35ff9d3ef01aa51256568e4b4e45460b9ab316d8). This driver
# checks the shape the code implies: which slot is a string, which slots are floats, and the
# counts those rules produce on this ROM.
#
# Exit 0 only when every file parses and every shape rule holds.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v4\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-placement')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $RomPath)) { throw "ROM not found: $RomPath" }
if (-not (Test-Path -LiteralPath $Census)) { throw "Census not found: $Census" }
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }

$script:failures = New-Object System.Collections.Generic.List[string]

function U16([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o+1] -shl 8) }
function U32([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o+1] -shl 8) -bor ([int]$b[$o+2] -shl 16) -bor ([int]$b[$o+3] -shl 24) }
function I32([byte[]]$b, [int]$o) { return [BitConverter]::ToInt32($b, $o) }

function Expand-Lz([byte[]]$src) {
    $type = [int]$src[0]
    $size = ([int]$src[1]) -bor ([int]$src[2] -shl 8) -bor ([int]$src[3] -shl 16)
    if ($size -le 0 -or $size -gt 4194304) { throw "decoded size out of range: $size" }
    $dst = New-Object byte[] $size
    $si = 4; $di = 0
    while ($di -lt $size) {
        if ($si -ge $src.Length) { throw 'LZ stream ends early' }
        $flags = [int]$src[$si]; $si++
        for ($bit = 7; $bit -ge 0 -and $di -lt $size; $bit--) {
            if ((($flags -shr $bit) -band 1) -eq 0) {
                if ($si -ge $src.Length) { throw 'LZ literal past end' }
                $dst[$di] = $src[$si]; $di++; $si++
            } else {
                if ($si + 1 -ge $src.Length) { throw 'LZ token past end' }
                $b1 = [int]$src[$si]
                if ($type -eq 0x10) {
                    $b2 = [int]$src[$si+1]; $si += 2
                    $len = ($b1 -shr 4) + 3
                    $disp = ((($b1 -band 0x0F) -shl 8) -bor $b2) + 1
                } else {
                    $nib = $b1 -shr 4
                    if ($nib -eq 0) {
                        $len = ((($b1 -band 0x0F) -shl 4) -bor [int]$src[$si+1]) + 0x11
                        $disp = (([int]$src[$si+2] -shl 8) -bor [int]$src[$si+3]) + 1
                        $si += 4
                    } elseif ($nib -eq 1) {
                        $len = ((($b1 -band 0x0F) -shl 12) -bor ([int]$src[$si+1] -shl 4) -bor ([int]$src[$si+2] -shr 4)) + 0x111
                        $disp = ((([int]$src[$si+2] -band 0x0F) -shl 8) -bor [int]$src[$si+3]) + 1
                        $si += 4
                    } else {
                        $len = $nib + 1
                        $disp = ((($b1 -band 0x0F) -shl 8) -bor [int]$src[$si+1]) + 1
                        $si += 2
                    }
                }
                if ($disp -gt $di) { throw 'LZ back-reference before start' }
                for ($k = 0; $k -lt $len -and $di -lt $size; $k++) { $dst[$di] = $dst[$di - $disp]; $di++ }
            }
        }
    }
    return $dst
}

function Read-NarcMembers([byte[]]$b, [ref]$names) {
    if ($b.Length -lt 32 -or [Text.Encoding]::ASCII.GetString($b, 0, 4) -ne 'NARC') { throw 'not a NARC' }
    $count = U16 $b 14; $pos = U16 $b 12
    $fatCount = 0; $fatAt = -1; $payload = -1; $namesAt = -1
    for ($i = 0; $i -lt $count; $i++) {
        if ($pos + 8 -gt $b.Length) { throw 'NARC chunk past end' }
        $size = U32 $b ($pos + 4)
        if ($size -lt 8 -or $pos + $size -gt $b.Length) { throw 'NARC chunk size out of range' }
        $magic = [Text.Encoding]::ASCII.GetString($b, $pos, 4)
        if ($magic -eq 'BTAF') { $fatCount = U16 $b ($pos + 8); $fatAt = $pos + 12 }
        if ($magic -eq 'BTNF') { $namesAt = $pos + 8 }
        if ($magic -eq 'GMIF') { $payload = $pos + 8 }
        $pos += $size
    }
    if ($fatAt -lt 0 -or $payload -lt 0) { throw 'NARC without BTAF/GMIF' }
    $list = New-Object System.Collections.Generic.List[object]
    for ($i = 0; $i -lt $fatCount; $i++) {
        $s = U32 $b ($fatAt + $i * 8); $e = U32 $b ($fatAt + $i * 8 + 4)
        if ($e -lt $s -or $payload + $e -gt $b.Length) { throw "NARC member $i range out of bounds" }
        $raw = New-Object byte[] ($e - $s)
        [Buffer]::BlockCopy($b, $payload + $s, $raw, 0, $e - $s)
        $list.Add($raw)
    }
    $nameList = New-Object System.Collections.Generic.List[string]
    if ($namesAt -ge 0) {
        if ((U16 $b ($namesAt + 4)) -ne 0 -or (U16 $b ($namesAt + 6)) -ne 1) { throw 'NARC name table is not flat' }
        $p = $namesAt + (U32 $b $namesAt)
        for ($i = 0; $i -lt $fatCount; $i++) {
            $n = [int]$b[$p]; $p++
            if ($n -le 0 -or $n -ge 128 -or $p + $n -gt $b.Length) { throw "NARC member name $i out of range" }
            $nameList.Add([Text.Encoding]::ASCII.GetString($b, $p, $n)); $p += $n
        }
    }
    $names.Value = $nameList
    return $list
}

$rows = New-Object System.Collections.Generic.List[object]
$regions = New-Object System.Collections.Generic.List[object]
$transitions = New-Object System.Collections.Generic.List[object]
$starts = New-Object System.Collections.Generic.List[object]
$ops = @{}
$refusals = New-Object System.Collections.Generic.List[string]
$aki = [Text.Encoding]::GetEncoding(932)
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$badShapes = New-Object System.Collections.Generic.List[string]

function Read-Range([long]$offset, [int]$size) {
    $buf = New-Object byte[] $size
    $rom.Position = $offset
    $read = 0
    while ($read -lt $size) { $n = $rom.Read($buf, $read, $size - $read); if ($n -le 0) { throw 'ROM read short' }; $read += $n }
    return $buf
}

function Num([string[]]$values, [int]$i) {
    if ($i -ge $values.Count -or [string]::IsNullOrEmpty($values[$i])) { return $null }
    $d = 0.0
    if ([double]::TryParse($values[$i], [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$d)) { return $d }
    return $null
}

try {
    $censusRows = Import-Csv -LiteralPath $Census
    $areas = [ordered]@{}
    foreach ($row in $censusRows) {
        if ($row.path -notmatch '\.(amdj|ambl)$') { continue }
        if ($row.depth -ne '0') { continue }
        if ($areas.Contains($row.path)) { continue }
        $areas[$row.path] = $row
    }
    $fileCount = 0
    $bmblFiles = 0; $bmblStartPoints = 0
    foreach ($path in @($areas.Keys)) {
        $row = $areas[$path]
        $fileCount++
        $area = [IO.Path]::GetFileNameWithoutExtension($path)
        $ext = [IO.Path]::GetExtension($path).TrimStart('.')
        try {
            $size = [int]$row.size
            if ($size -le 0 -or $size -gt 33554432) { throw "unexpected size $size" }
            $bytes = Read-Range ([long]$row.offset) $size
            $names = $null
            $members = Read-NarcMembers $bytes ([ref]$names)
            for ($i = 0; $i -lt $members.Count; $i++) {
                $name = if ($i -lt $names.Count) { $names[$i] } else { "member_$i" }
                if ($name -notmatch '\.(bmdj|bmbl)$') { continue }
                if ($name -like '*.bmbl') { $bmblFiles++ }
                $fileStarts = 0
                $data = $members[$i]
                if ($data.Length -ge 4 -and ($data[0] -eq 0x10 -or $data[0] -eq 0x11)) { $data = Expand-Lz $data }
                $count = U32 $data 0; $start = U32 $data 4; $length = U32 $data 8
                if ($start -lt 16 -or $start -gt $data.Length -or $length -gt $data.Length - $start) { throw "script header out of range in $name" }
                $pos = 16
                for ($j = 0; $j -lt $count; $j++) {
                    if ($pos + 4 -gt $start) { throw "instruction $j crosses strings in $name" }
                    $op = U16 $data $pos
                    $argc = [int]$data[$pos + 2]
                    if ($argc -gt 128) { throw "argument count $argc in $name" }
                    $typeWords = ($argc + 3) -shr 2
                    $argsAt = $pos + ((3 + $typeWords + 3) -band (-bnot 3))
                    if ($argsAt + $argc * 4 -gt $start) { throw "arguments cross strings in $name" }
                    $nums = New-Object System.Collections.Generic.List[string]
                    $texts = New-Object System.Collections.Generic.List[string]
                    $kindList = New-Object System.Collections.Generic.List[int]
                    $textAt = @{}
                    for ($k = 0; $k -lt $argc; $k++) {
                        $kind = ([int]$data[$pos + 3 + ($k -shr 2)] -shr (2 * ($k -band 3))) -band 3
                        $kindList.Add($kind)
                        $v = I32 $data ($argsAt + $k * 4)
                        if ($kind -eq 2) { $nums.Add(([BitConverter]::ToSingle($data, $argsAt + $k * 4)).ToString('R')) }
                        else { $nums.Add($v.ToString([Globalization.CultureInfo]::InvariantCulture)) }
                        if ($kind -eq 0 -and $v -ge 0) {
                            $at = $start + $v; $stop = $at
                            if ($at -lt $data.Length) {
                                while ($stop -lt $start + $length -and $data[$stop] -ne 0) { $stop++ }
                                $text = $aki.GetString($data, $at, $stop - $at)
                                $texts.Add($text); $textAt[$k] = $text
                            } else { $texts.Add('<out of range>') }
                        }
                    }
                    $key = ('0x{0:X4}' -f $op)
                    $entry = $ops[$key]
                    if (-not $entry) { $entry = @{ Count = 0; Argcs = @{} }; $ops[$key] = $entry }
                    $entry.Count++
                    $entry.Argcs["$argc"] = 1
                    $kinds = -join ($kindList | ForEach-Object { $_ })
                    $rows.Add([pscustomobject]@{
                        area = $area; source = $ext; member = $name; index = $j; opcode = $key
                        argc = $argc; kinds = $kinds; args = ($nums -join '|'); texts = ($texts -join '|')
                    })

                    # Region: type, centre, size, two angles. The rule the consumer code implies.
                    if ($key -eq '0x0073') {
                        if ($kinds -ne '122222222') { $badShapes.Add("${area}:${name}:$j 0x73 kinds $kinds") }
                        $a = $nums.ToArray()
                        $regions.Add([pscustomobject]@{
                            area = $area; source = $ext; member = $name; index = $j
                            region_type = $a[0]
                            centre_x = $a[1]; centre_y = $a[2]; centre_z = $a[3]
                            size_x = $a[4]; size_y = $a[5]; size_z = $a[6]
                            angle = $a[7]; angle_2 = $a[8]
                        })
                    }
                    # Transition: the destination is a string slot, the arrival four slots from 7.
                    if ($key -eq '0x0074' -or $key -eq '0x0072') {
                        $stringSlots = @($textAt.Keys | Sort-Object)
                        $destSlot = $null
                        if ($key -eq '0x0072') { $destSlot = 8 } elseif ($stringSlots.Count -eq 1 -and $stringSlots[0] -eq 4) { $destSlot = 4 }
                        if ($stringSlots.Count -gt 1) { $badShapes.Add("${area}:${name}:$j $key has $($stringSlots.Count) string slots") }
                        if ($key -eq '0x0074' -and $stringSlots.Count -eq 1 -and $stringSlots[0] -ne 4) {
                            $badShapes.Add("${area}:${name}:$j 0x74 destination at slot $($stringSlots[0])")
                        }
                        if ($key -eq '0x0074' -and $stringSlots.Count -eq 1) {
                            if ($argc -lt 11) { $badShapes.Add("${area}:${name}:$j 0x74 argc $argc carries a destination") }
                            for ($k = 7; $k -le 10; $k++) {
                                if ($k -ge $kindList.Count -or $kindList[$k] -ne 2) { $badShapes.Add("${area}:${name}:$j 0x74 arrival slot $k is not a float"); break }
                            }
                        }
                        if ($key -eq '0x0072' -and $kinds -ne '2222222101122221222222222') {
                            $badShapes.Add("${area}:${name}:$j 0x72 type map $kinds")
                        }
                        $arrAll = $nums.ToArray()
                        $arr = @((Num $arrAll 7), (Num $arrAll 8), (Num $arrAll 9), (Num $arrAll 10))
                        $dest = $null; if ($destSlot -ne $null -and $textAt.ContainsKey($destSlot)) { $dest = $textAt[$destSlot] }
                        $transitions.Add([pscustomobject]@{
                            area = $area; source = $ext; member = $name; index = $j
                            form = $key; shape_argc = $argc; destination = $dest
                            arrival_x = $arr[0]; arrival_y = $arr[1]; arrival_z = $arr[2]; arrival_facing = $arr[3]
                            tail_present = ($argc -gt 11)
                        })
                    }
                    # Start point: four floats.
                    if ($key -eq '0x006E' -and $argc -eq 4) {
                        if ($kinds -ne '2222') { $badShapes.Add("${area}:${name}:$j 0x6E kinds $kinds") }
                        $fileStarts++
                        $a = $nums.ToArray()
                        $starts.Add([pscustomobject]@{ area = $area; source = $ext; member = $name; x = $a[0]; y = $a[1]; z = $a[2]; facing = $a[3] })
                    }
                    $pos = $argsAt + $argc * 4
                }
                if ($name -like '*.bmbl') {
                    if ($fileStarts -ne 1) { $badShapes.Add("${area}:${name} has $fileStarts start points") }
                    $bmblStartPoints += $fileStarts
                }
            }
        } catch {
            $refusals.Add("$path : $($_.Exception.Message)")
        }
    }
} finally {
    $rom.Dispose()
}

$rows | Export-Csv -LiteralPath (Join-Path $Out 'area-script-instructions.csv') -NoTypeInformation -Encoding UTF8
$regions | Export-Csv -LiteralPath (Join-Path $Out 'link-regions.csv') -NoTypeInformation -Encoding UTF8
$transitions | Export-Csv -LiteralPath (Join-Path $Out 'link-transitions.csv') -NoTypeInformation -Encoding UTF8
$starts | Export-Csv -LiteralPath (Join-Path $Out 'map-start-points.csv') -NoTypeInformation -Encoding UTF8

# Invariants.
$count73 = @($rows | Where-Object { $_.opcode -eq '0x0073' }).Count
$count74 = @($rows | Where-Object { $_.opcode -eq '0x0074' }).Count
$pairs = 0; $badNext = 0; $orphan74 = 0
foreach ($g in ($rows | Group-Object area, source, member)) {
    $list = $g.Group
    for ($i = 0; $i -lt $list.Count; $i++) {
        if ($list[$i].opcode -eq '0x0073') {
            if ($i + 1 -lt $list.Count -and $list[$i+1].opcode -eq '0x0074') { $pairs++ } else { $badNext++ }
        } elseif ($list[$i].opcode -eq '0x0074' -and ($i -eq 0 -or $list[$i-1].opcode -ne '0x0073')) { $orphan74++ }
    }
}
$wrongSource = @($rows | Where-Object {
    ($_.opcode -eq '0x006F' -and $_.source -ne 'amdj') -or
    (@('0x0073','0x0074','0x0072') -contains $_.opcode -and $_.source -ne 'ambl')
}).Count

if ($fileCount -le 0) { $script:failures.Add('no area files scanned') }
if ($refusals.Count -ne 0) { $script:failures.Add("$($refusals.Count) files refused") }
if ($count73 -eq 0 -or $count73 -ne $count74) { $script:failures.Add("0x73 and 0x74 disagree: $count73 / $count74") }
if ($pairs -ne $count73) { $script:failures.Add("0x73 not always followed by 0x74: $pairs of $count73") }
if ($badNext -ne 0 -or $orphan74 -ne 0) { $script:failures.Add("broken pairs: $badNext / $orphan74") }
if ($wrongSource -ne 0) { $script:failures.Add("dialect found in the wrong script: $wrongSource") }
if ($badShapes.Count -ne 0) { $script:failures.Add("$($badShapes.Count) records break a published shape rule") }

$typeCounts = [ordered]@{}
foreach ($g in ($regions | Group-Object region_type | Sort-Object { [int]$_.Name })) { $typeCounts[$g.Name] = $g.Count }
$dest74 = @($transitions | Where-Object { $_.form -eq '0x0074' -and $_.destination -ne $null -and $_.destination -ne '' })
$dest72 = @($transitions | Where-Object { $_.form -eq '0x0072' -and $_.destination -ne $null -and $_.destination -ne '' })
$shapeCounts = [ordered]@{}
foreach ($g in ($transitions | Where-Object { $_.form -eq '0x0074' } | Group-Object shape_argc | Sort-Object { [int]$_.Name })) { $shapeCounts[$g.Name] = $g.Count }
$namedShapes = [ordered]@{}
foreach ($g in ($dest74 | Group-Object shape_argc | Sort-Object { [int]$_.Name })) { $namedShapes[$g.Name] = $g.Count }

$summary = [ordered]@{
    schema = 'dqix-area-script-inventory-1'
    rom_sha256 = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLower()
    census = (Resolve-Path -LiteralPath $Census).Path
    files = $fileCount
    instructions = $rows.Count
    opcodes = $ops.Count
    refusals = $refusals.Count
    refusal_details = @($refusals)
    placements_scene_0x6f = @($rows | Where-Object { $_.opcode -eq '0x006F' }).Count
    placements_ambl_0x73 = $count73
    records_0x74 = $count74
    pairs_0x73_0x74 = $pairs
    records_0x72 = @($rows | Where-Object { $_.opcode -eq '0x0072' }).Count
    areas_with_placements = @($rows | Where-Object { $_.opcode -eq '0x006F' -or $_.opcode -eq '0x0073' } | Select-Object -ExpandProperty area -Unique).Count
    region_types = $typeCounts
    regions_with_type_3 = $typeCounts['3']
    areas_with_type_3 = @($regions | Where-Object { $_.region_type -eq '3' } | Select-Object -ExpandProperty area -Unique).Count
    shape_0x74_records = $shapeCounts
    shape_0x74_transitions = $namedShapes
    transitions_0x74 = $dest74.Count
    transitions_0x72 = $dest72.Count
    transitions_total = $dest74.Count + $dest72.Count
    destinations_distinct_0x74 = @($dest74 | Select-Object -ExpandProperty destination -Unique).Count
    destinations_distinct_0x72 = @($dest72 | Select-Object -ExpandProperty destination -Unique).Count
    bmbl_files = $bmblFiles
    start_points = $bmblStartPoints
    shape_failures = @($badShapes)
    closed = ($script:failures.Count -eq 0)
    failures = @($script:failures)
}
$summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'area-script-summary.json') -Encoding UTF8

Write-Output ("files={0} instructions={1} opcodes={2} refusals={3} placements_0x6f={4} pairs_0x73_0x74={5} regions={6} transitions={7} start_points={8} closed={9}" -f `
    $summary.files, $summary.instructions, $summary.opcodes, $summary.refusals, $summary.placements_scene_0x6f,
    $summary.pairs_0x73_0x74, $count73, $summary.transitions_total, $summary.start_points, $summary.closed)
if ($script:failures.Count -ne 0) {
    foreach ($f in @($script:failures)) { Write-Output "FAIL: $f" }
    foreach ($s in @($badShapes | Select-Object -First 10)) { Write-Output "  shape: $s" }
    exit 1
}
exit 0
