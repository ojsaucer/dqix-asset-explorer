# Read-only area-script inventory: every AMDJ (.bmdj) and AMBL (.bmbl) script in the census,
# decoded from the ROM byte range the census names. Nothing is unpacked to disk, nothing is
# written outside -Out, and the ROM is opened read-only.
#
# It proves the placement dialects that carry positions:
#   0x6F  in the AMDJ scene script      the placement record the area manifest reads
#   0x73  in the AMBL scene script      the placement position record
#   0x74  in the AMBL scene script      the record that always follows 0x73
#   0x72  in the AMBL scene script      a record that names another area and carries positions
#
# Exit 0 only when every file parses, both 0x73 and 0x74 close as one adjacent pair each, and
# every 0x73 record has nine arguments.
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
$ops = @{}
$refusals = New-Object System.Collections.Generic.List[string]
$aki = [Text.Encoding]::GetEncoding(932)
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')

function Read-Range([long]$offset, [int]$size) {
    $buf = New-Object byte[] $size
    $rom.Position = $offset
    $read = 0
    while ($read -lt $size) { $n = $rom.Read($buf, $read, $size - $read); if ($n -le 0) { throw 'ROM read short' }; $read += $n }
    return $buf
}

try {
    $censusRows = Import-Csv -LiteralPath $Census
    Write-Output "census rows: $($censusRows.Count)"
    $areas = [ordered]@{}
    foreach ($row in $censusRows) {
        if ($row.path -notmatch '\.(amdj|ambl)$') { continue }
        if ($row.depth -ne '0') { continue }
        if ($areas.Contains($row.path)) { continue }
        $areas[$row.path] = $row
    }
    $fileCount = 0
    Write-Output "area files found: $($areas.Count)"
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
                    $kinds = New-Object System.Text.StringBuilder
                    for ($k = 0; $k -lt $argc; $k++) {
                        $kind = ([int]$data[$pos + 3 + ($k -shr 2)] -shr (2 * ($k -band 3))) -band 3
                        [void]$kinds.Append($kind)
                        $v = I32 $data ($argsAt + $k * 4)
                        if ($kind -eq 2) { $nums.Add(([BitConverter]::ToSingle($data, $argsAt + $k * 4)).ToString('R')) }
                        else { $nums.Add($v.ToString([Globalization.CultureInfo]::InvariantCulture)) }
                        if ($kind -eq 0 -and $v -ge 0) {
                            $at = $start + $v; $stop = $at
                            if ($at -lt $data.Length) {
                                while ($stop -lt $start + $length -and $data[$stop] -ne 0) { $stop++ }
                                $texts.Add($aki.GetString($data, $at, $stop - $at))
                            } else { $texts.Add('<out of range>') }
                        }
                    }
                    $key = ('0x{0:X4}' -f $op)
                    $entry = $ops[$key]
                    if (-not $entry) { $entry = @{ Count = 0; Argcs = @{} }; $ops[$key] = $entry }
                    $entry.Count++
                    $entry.Argcs["$argc"] = 1
                    $rows.Add([pscustomobject]@{
                        area = $area; source = $ext; member = $name; index = $j; opcode = $key
                        argc = $argc; kinds = $kinds.ToString(); args = ($nums -join '|'); texts = ($texts -join '|')
                    })
                    $pos = $argsAt + $argc * 4
                }
            }
        } catch {
            $refusals.Add("$path : $($_.Exception.Message)")
        }
    }
} finally {
    $rom.Dispose()
}

$csv = Join-Path $Out 'area-script-instructions.csv'
$rows | Export-Csv -LiteralPath $csv -NoTypeInformation -Encoding UTF8

# Invariants.
$count73 = @($rows | Where-Object { $_.opcode -eq '0x0073' }).Count
$count74 = @($rows | Where-Object { $_.opcode -eq '0x0074' }).Count
$pairs = 0; $badNext = 0; $orphan74 = 0; $badArgc73 = 0
foreach ($g in ($rows | Group-Object area, source, member)) {
    $list = $g.Group
    for ($i = 0; $i -lt $list.Count; $i++) {
        if ($list[$i].opcode -eq '0x0073') {
            if ([int]$list[$i].argc -ne 9) { $badArgc73++ }
            if ($i + 1 -lt $list.Count -and $list[$i+1].opcode -eq '0x0074') { $pairs++ } else { $badNext++ }
        } elseif ($list[$i].opcode -eq '0x0074' -and ($i -eq 0 -or $list[$i-1].opcode -ne '0x0073')) { $orphan74++ }
    }
}
$wrongSource = @($rows | Where-Object {
    ($_.opcode -eq '0x006F' -and $_.source -ne 'amdj') -or
    (($_.opcode -eq '0x0073' -or $_.opcode -eq '0x0074' -or $_.opcode -eq '0x0072') -and $_.source -ne 'ambl')
}).Count

if ($fileCount -le 0) { $script:failures.Add('no area files scanned') }
if ($refusals.Count -ne 0) { $script:failures.Add("$($refusals.Count) files refused") }
if ($count73 -eq 0 -or $count73 -ne $count74) { $script:failures.Add("0x73 and 0x74 disagree: $count73 / $count74") }
if ($pairs -ne $count73) { $script:failures.Add("0x73 not always followed by 0x74: $pairs of $count73") }
if ($badNext -ne 0 -or $orphan74 -ne 0) { $script:failures.Add("broken pairs: $badNext / $orphan74") }
if ($badArgc73 -ne 0) { $script:failures.Add("0x73 records without nine arguments: $badArgc73") }
if ($wrongSource -ne 0) { $script:failures.Add("dialect found in the wrong script: $wrongSource") }

$opcodeRows = foreach ($k in ($ops.Keys | Sort-Object)) {
    [pscustomobject]@{
        opcode = $k
        count = $ops[$k].Count
        argument_counts = (($ops[$k].Argcs.Keys | Sort-Object { [int]$_ }) -join '/')
    }
}
$opcodeRows | Export-Csv -LiteralPath (Join-Path $Out 'area-script-opcodes.csv') -NoTypeInformation -Encoding UTF8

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
    closed = ($script:failures.Count -eq 0)
    failures = @($script:failures)
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'area-script-summary.json') -Encoding UTF8

Write-Output ("files={0} instructions={1} opcodes={2} refusals={3} placements_0x6f={4} pairs_0x73_0x74={5} closed={6}" -f `
    $summary.files, $summary.instructions, $summary.opcodes, $summary.refusals, $summary.placements_scene_0x6f,
    $summary.pairs_0x73_0x74, $summary.closed)
if ($script:failures.Count -ne 0) { foreach ($f in $script:failures) { Write-Output "FAIL: $f" }; exit 1 }
exit 0
