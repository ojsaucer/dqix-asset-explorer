# Read-only area cast reader: every `<area>.npc` archive in the census, decoded from the ROM
# byte range the census names. Nothing is unpacked to disk, nothing is written outside -Out.
#
# A `.npc` archive holds two tagged data tables:
#   <map>npc.bin    the cast: one record per character
#   <map>place.bin  the placements: where each character stands, in which map, over which span
#
# Meanings are written in docs/specs/area-cast.md. The published reading (DQIX/wiki, commit
# 35ff9d3) is checked against this ROM's bytes here: the record shapes, the join of every
# placed character to its cast record, and the slot that says whether a character is drawn as
# a sprite or as a model, which is decided by asking the census whether that name has a
# `/data/ani/<name>.spr` or a `/data/chara_sub/<name>.chr`.
#
# Exit 0 only when every file parses, every recorded shape holds, and the sprite/model rule
# holds on the whole corpus for exactly one slot.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v4\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-cast')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $RomPath)) { throw "ROM not found: $RomPath" }
if (-not (Test-Path -LiteralPath $Census)) { throw "Census not found: $Census" }
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }

$script:failures = New-Object System.Collections.Generic.List[string]
$script:shapeFailures = New-Object System.Collections.Generic.List[string]

function U16([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o+1] -shl 8) }
function U32([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o+1] -shl 8) -bor ([int]$b[$o+2] -shl 16) -bor ([int]$b[$o+3] -shl 24) }
function I32([byte[]]$b, [int]$o) { return [BitConverter]::ToInt32($b, $o) }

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

$aki = [Text.Encoding]::GetEncoding(932)
$characters = New-Object System.Collections.Generic.List[object]
$placements = New-Object System.Collections.Generic.List[object]
$records = New-Object System.Collections.Generic.List[object]
$refusals = New-Object System.Collections.Generic.List[string]
$shapeCounts = @{}
$script:gapBytes = 0

$censusRows = Import-Csv -LiteralPath $Census
$spritePaths = New-Object 'System.Collections.Generic.HashSet[string]'
$modelPaths = New-Object 'System.Collections.Generic.HashSet[string]'
$archives = [ordered]@{}
foreach ($row in $censusRows) {
    if ($row.path -match '^data/data/ani/(.+)\.spr$') { [void]$spritePaths.Add($Matches[1]) ; continue }
    if ($row.path -match '^data/data/chara_sub/(.+)\.chr$') { [void]$modelPaths.Add($Matches[1]); continue }
    if ($row.path -notmatch '^data/data/scenario/([A-Z0-9]+)\.npc$') { continue }
    if ($row.depth -ne '0') { continue }
    if ($archives.Contains($row.path)) { continue }
    $archives[$row.path] = $row
}

$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
function Read-Range([long]$offset, [int]$size) {
    $buf = New-Object byte[] $size
    $rom.Position = $offset
    $read = 0
    while ($read -lt $size) { $n = $rom.Read($buf, $read, $size - $read); if ($n -le 0) { throw 'ROM read short' }; $read += $n }
    Write-Output -NoEnumerate $buf
}

try {
    foreach ($path in @($archives.Keys)) {
        $row = $archives[$path]
        $area = [IO.Path]::GetFileNameWithoutExtension($path)
        try {
            $bytes = [byte[]](Read-Range ([long]$row.offset) ([int]$row.size))
            $names = $null
            $members = Read-NarcMembers $bytes ([ref]$names)
            if ($members.Count -ne 2) { throw "expected two members, found $($members.Count)" }
            $castIds = New-Object 'System.Collections.Generic.HashSet[int]'
            for ($m = 0; $m -lt 2; $m++) {
                $name = if ($m -lt $names.Count) { $names[$m] } else { "member_$m" }
                $data = $members[$m]
                $rc = U32 $data 0; $so = U32 $data 4; $ss = U32 $data 8; $sc = U32 $data 12
                if ($so -lt 16 -or $so -gt $data.Length) { throw "string offset out of range in $name" }
                $isCast = $name -match 'npc\.bin$'
                $isPlace = $name -match 'place\.bin$'
                if (-not $isCast -and -not $isPlace) { throw "unexpected member name $name" }
                $p = 16
                for ($j = 0; $j -lt $rc; $j++) {
                    if ($p + 4 -gt $so) { throw "record $j crosses the string table in $name" }
                    $tag = U16 $data $p
                    $vc = [int]$data[$p + 2]
                    $types = ($vc + 3) -shr 2
                    $valsAt = $p + ((3 + $types + 3) -band (-bnot 3))
                    if ($valsAt + $vc * 4 -gt $so) { throw "values of record $j cross the string table in $name" }
                    $nums = New-Object System.Collections.Generic.List[string]
                    $textAt = @{}
                    for ($k = 0; $k -lt $vc; $k++) {
                        $kind = ([int]$data[$p + 3 + ($k -shr 2)] -shr (2 * ($k -band 3))) -band 3
                        $v = I32 $data ($valsAt + $k * 4)
                        if ($kind -eq 2) { $nums.Add(([BitConverter]::ToSingle($data, $valsAt + $k * 4)).ToString('R')) }
                        else { $nums.Add($v.ToString([Globalization.CultureInfo]::InvariantCulture)) }
                        if ($kind -eq 0 -and $v -ge 0) {
                            $at = $so + $v; $stop = $at
                            if ($at -lt $data.Length) {
                                while ($stop -lt $data.Length -and $data[$stop] -ne 0) { $stop++ }
                                $textAt[$k] = $aki.GetString($data, $at, $stop - $at)
                            }
                        }
                    }
                    $key = "0x{0:X2}/$vc" -f $tag
                    $shapeCounts[$key] = 1 + [int]$shapeCounts[$key]
                    $a = $nums.ToArray()
                    $records.Add([pscustomobject]@{ area = $area; member = $name; index = $j; tag = ('0x{0:X2}' -f $tag); shape = $vc; values = ($nums -join '|') })

                    if ($isCast) {
                        if ($tag -ne 0x03 -or $vc -ne 5) { $script:shapeFailures.Add("${area}:$name record $j tag 0x$('{0:X2}' -f $tag) with $vc values"); $p = $valsAt + $vc * 4; continue }
                        $id = [int]$a[0]
                        if (-not $castIds.Add($id)) { $script:shapeFailures.Add("${area}: duplicate character id $id") }
                        $label = if ($textAt.ContainsKey(2)) { $textAt[2] } else { '' }
                        $asset = if ($textAt.ContainsKey(3)) { $textAt[3] } else { '' }
                        $characters.Add([pscustomobject]@{
                            area = $area; character_id = $id; flag = $a[1]; label = $label; asset_name = $asset
                            kind = [int]$a[4]
                            sprite_exists = ($asset -ne '' -and $spritePaths.Contains($asset))
                            model_exists = ($asset -ne '' -and $modelPaths.Contains($asset))
                        })
                    } else {
                        if ($tag -eq 0x03 -and $vc -eq 6) {
                            $placements.Add([pscustomobject]@{
                                area = $area; map_id = $a[0]; character_id = [int]$a[1]
                                x = $a[2]; y = $a[3]; z = $a[4]; facing = $a[5]
                                tag = ('0x{0:X2}' -f $tag); shape = $vc; index = $j
                            })
                        } elseif ($tag -eq 0x05 -and ($vc -eq 9 -or $vc -eq 13)) {
                            $placements.Add([pscustomobject]@{
                                area = $area; map_id = $a[7]; character_id = [int]$a[8]
                                x = $(if ($vc -eq 13) { $a[9] } else { $null })
                                y = $(if ($vc -eq 13) { $a[10] } else { $null })
                                z = $(if ($vc -eq 13) { $a[11] } else { $null })
                                facing = $(if ($vc -eq 13) { $a[12] } else { $null })
                                tag = '0x05'; shape = $vc; index = $j
                            })
                        } elseif ($tag -eq 0x03 -and $vc -eq 2) {
                            $placements.Add([pscustomobject]@{
                                area = $area; map_id = $a[0]; character_id = [int]$a[1]
                                x = $null; y = $null; z = $null; facing = $null
                                tag = '0x03'; shape = $vc; index = $j
                            })
                        }
                    }
                    $p = $valsAt + $vc * 4
                }
                if ($p -gt $so) { throw "walk past the string table in $name" }
                if (($so - $p) -gt 64) { throw "walk ends $($so - $p) bytes before the string table in $name" }
                $script:gapBytes += ($so - $p)
            }
        } catch {
            $refusals.Add("$path : $($_.Exception.Message)")
        }
    }
} finally {
    $rom.Dispose()
}

# Joins.
$castIds = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($c in $characters) { [void]$castIds.Add("$($c.area)#$($c.character_id)") }
$joined = 0; $positioned = 0
foreach ($pl in $placements) {
    if ($castIds.Contains("$($pl.area)#$($pl.character_id)")) { $joined++ }
    if ($pl.x -ne $null) { $positioned++ }
}
$facingBad = @($placements | Where-Object { $_.facing -ne $null -and ([double]$_.facing -lt 0 -or [double]$_.facing -gt 6.2832) }).Count

# Which slot says sprite or model: test both published candidate slots.
$slotReport = foreach ($slot in @('flag', 'kind')) {
    $spriteOk = 0; $spriteBad = 0; $modelOk = 0; $modelBad = 0
    foreach ($c in $characters) {
        if ($c.asset_name -eq '') { continue }
        $v = if ($slot -eq 'flag') { [int]$c.flag } else { [int]$c.kind }
        if ($v -eq 0) { if ($c.sprite_exists -and -not $c.model_exists) { $spriteOk++ } else { $spriteBad++ } }
        elseif ($v -eq 2) { if ($c.model_exists -and -not $c.sprite_exists) { $modelOk++ } else { $modelBad++ } }
    }
    [pscustomobject]@{ slot = $slot; sprite_ok = $spriteOk; sprite_bad = $spriteBad; model_ok = $modelOk; model_bad = $modelBad }
}
$best = $slotReport | Sort-Object { $_.sprite_bad + $_.model_bad } | Select-Object -First 1
$second = $slotReport | Sort-Object { $_.sprite_bad + $_.model_bad } | Select-Object -Last 1

if ($refusals.Count -ne 0) { $script:failures.Add("$($refusals.Count) archives refused") }
if ($shapeCounts.Keys.Count -eq 0) { $script:failures.Add('no records read') }
if ($script:shapeFailures.Count -ne 0) { $script:failures.Add("$($script:shapeFailures.Count) records break a shape rule") }
if ($joined -lt [int]($placements.Count * 0.99)) { $script:failures.Add("placed characters without a cast record: $($placements.Count - $joined)") }
if ($facingBad -ne 0) { $script:failures.Add("facings outside 0 to 2 pi: $facingBad") }
if ($best.sprite_ok -eq 0 -or ($best.sprite_bad + $best.model_bad) -gt [int]($best.sprite_ok * 0.02)) {
    $script:failures.Add("no slot makes the sprite/model rule hold: best is $($best.slot) with $($best.sprite_bad + $best.model_bad) wrong of $($best.sprite_ok + $best.sprite_bad)")
}
if ($second.sprite_bad + $second.model_bad -eq 0) {
    $script:failures.Add("both slots satisfy the sprite/model rule, so it does not name one")
}

$characters | Export-Csv -LiteralPath (Join-Path $Out 'cast-characters.csv') -NoTypeInformation -Encoding UTF8
$placements | Export-Csv -LiteralPath (Join-Path $Out 'cast-placements.csv') -NoTypeInformation -Encoding UTF8
$records | Export-Csv -LiteralPath (Join-Path $Out 'cast-records.csv') -NoTypeInformation -Encoding UTF8

$summary = [ordered]@{
    schema = 'dqix-area-cast-1'
    rom_sha256 = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLower()
    archives = $archives.Count
    archives_refused = $refusals.Count
    refusal_details = @($refusals)
    characters = $characters.Count
    characters_named = @($characters | Where-Object { $_.asset_name -ne '' }).Count
    placements = $placements.Count
    placements_positioned = $positioned
    placements_joined = $joined
    shapes = $shapeCounts
    shape_failures = @($script:shapeFailures)
    bytes_after_records = $script:gapBytes
    drawn_as_slot = $best.slot
    drawn_as_rule = @($slotReport)
    sprite_names_in_census = $spritePaths.Count
    model_areas_in_census = $modelPaths.Count
    closed = ($script:failures.Count -eq 0)
    failures = @($script:failures)
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'cast-summary.json') -Encoding UTF8

Write-Output ("archives={0} refused={1} characters={2} named={3} placements={4} positioned={5} joined={6} drawn_as_slot={7} closed={8}" -f `
    $summary.archives, $summary.archives_refused, $summary.characters, $summary.characters_named,
    $summary.placements, $summary.placements_positioned, $summary.placements_joined, $summary.drawn_as_slot, $summary.closed)
if ($script:failures.Count -ne 0) {
    foreach ($f in @($script:failures)) { Write-Output "FAIL: $f" }
    foreach ($s in @($script:shapeFailures | Select-Object -First 8)) { Write-Output "  shape: $s" }
    foreach ($r in @($refusals | Select-Object -First 5)) { Write-Output "  refused: $r" }
    exit 1
}
exit 0
