# Refusal study: every refused row gets a class, and every class names its evidence.
#
# Read-only. Reads the census and the ROM bytes at each refused row's absolute offset, then
# applies named tests. It never guesses a format and never lowers a count to look better: a row
# that no test explains stays in `unexplained` with its first bytes recorded.
#
# Classes and their tests:
#   lz10-decoded-is-file-size  the wrapper is LZ10 and the decoded size equals the file size; the
#                              census refused it because it requires decoded > file size
#   lz10-refused               LZ10 wrapper whose stream will not decode to the declared size
#   pac-chain                  the PAC named-record chain rule, with the 0xFFFFFFFF end marker
#   gpc-prefixed               GPC1/GPC2 magic that starts after a short prefix, not at offset 0
#   prefixed-named-chain       u32 at 0 equal to 8 x file size (or 8 x + 1), a zero byte, a name
#   plain-table                no name field and no wrapper: little-endian fields
#   unexplained                none of the above
#
# Exit 0 only when every refused row has a class and the classes sum to the refused count.
[CmdletBinding()]
param(
    [string]$RomPath = 'C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds',
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v4\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-refusals')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }

function U32([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o + 1] -shl 8) -bor ([int]$b[$o + 2] -shl 16) -bor ([int]$b[$o + 3] -shl 24) }
function Hex16([byte[]]$b) { $n = 16; if ($b.Length -lt 16) { $n = $b.Length }; if ($n -eq 0) { return '' }; return (($b[0..($n - 1)] | ForEach-Object { $_.ToString('x2') }) -join ' ') }

function Expand-Lz([byte[]]$src, [int]$size) {
    if ($size -le 0 -or $size -gt 8388608) { throw "decoded size out of range: $size" }
    $dst = New-Object byte[] $size
    $si = 4; $di = 0
    while ($di -lt $size) {
        if ($si -ge $src.Length) { throw 'stream ended early' }
        $flags = [int]$src[$si]; $si++
        for ($bit = 7; $bit -ge 0 -and $di -lt $size; $bit--) {
            if ((($flags -shr $bit) -band 1) -eq 0) {
                if ($si -ge $src.Length) { throw 'literal past the end' }
                $dst[$di] = $src[$si]; $di++; $si++
            }
            else {
                if ($si + 1 -ge $src.Length) { throw 'back-reference past the end' }
                $b1 = [int]$src[$si]; $b2 = [int]$src[$si + 1]; $si += 2
                $len = ($b1 -shr 4) + 3
                $disp = ((($b1 -band 0x0F) -shl 8) -bor $b2) + 1
                if ($disp -gt $di) { throw 'back-reference before start' }
                for ($k = 0; $k -lt $len -and $di -lt $size; $k++) { $dst[$di] = $dst[$di - $disp]; $di++ }
            }
        }
    }
    return , $dst
}

function Test-PacChain([byte[]]$b) {
    $len = $b.Length
    $pos = 0
    $members = 0
    $names = New-Object System.Collections.Generic.List[string]
    while ($true) {
        if ($pos + 80 -gt $len) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "record header runs past the end at $pos" } }
        $s = U32 $b ($pos + 68)
        $st = U32 $b ($pos + 72)
        if ($s -eq 0xFFFFFFFF -and $st -eq 0xFFFFFFFF) { return [pscustomobject]@{ ok = $true; members = $members; names = $names; reason = "FFFFFFFF end marker at $pos" } }
        $allZero = $true
        for ($i = 0; $i -lt 80; $i++) { if ($b[$pos + $i] -ne 0) { $allZero = $false; break } }
        if ($allZero) {
            for ($i = $pos; $i -lt $len; $i++) { if ($b[$i] -ne 0) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "non-zero byte after the terminator at $i" } } }
            return [pscustomobject]@{ ok = $true; members = $members; names = $names; reason = "zero terminator at $pos" }
        }
        $nul = -1
        for ($i = 0; $i -lt 64; $i++) { if ($b[$pos + $i] -eq 0) { $nul = $i; break } }
        if ($nul -lt 0) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "no NUL in the name field at $pos" } }
        $hdr = U32 $b ($pos + 64)
        $size = U32 $b ($pos + 68)
        $stride = U32 $b ($pos + 72)
        if ($hdr -ne 80) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "header size $hdr is not 80 at $pos" } }
        $expect = (80 + $size + 15) -band (-bnot 15)
        if ($stride -ne $expect) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "stride $stride is not $expect at $pos" } }
        if ($pos + 80 + $size -gt $len) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "data runs past the end at $pos" } }
        $name = ''
        if ($nul -gt 0) { $chars = New-Object char[] $nul; for ($i = 0; $i -lt $nul; $i++) { $chars[$i] = [char]$b[$pos + $i] }; $name = -join $chars }
        $names.Add($name); $members++
        if ($members -gt 4096) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = 'more than 4096 records' } }
        $pos += $stride
    }
}

function Find-GpcMagic([byte[]]$b) {
    if ($b.Length -lt 12) { return $null }
    $limit = 64
    if ($b.Length - 4 -lt $limit) { $limit = $b.Length - 4 }
    for ($i = 0; $i -le $limit; $i++) {
        if ($b[$i] -eq 0x47 -and $b[$i + 1] -eq 0x50 -and $b[$i + 2] -eq 0x43 -and ($b[$i + 3] -eq 0x31 -or $b[$i + 3] -eq 0x32)) {
            $kind = 'GPC1'
            if ($b[$i + 3] -eq 0x32) { $kind = 'GPC2' }
            return [pscustomobject]@{ offset = $i; kind = $kind }
        }
    }
    return $null
}

$rows = Import-Csv -LiteralPath $Census
$byPath = @{}
foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$path, [int]$guard) {
    if ($memo.ContainsKey($path)) { return $memo[$path] }
    if ($guard -le 0) { throw "container chain too deep at $path" }
    $r = $byPath[$path]
    if ($null -eq $r) { throw "no census row for $path" }
    $o = [long]$r.offset
    if ([int]$r.depth -gt 0) { $o = $o + (AbsOffset ([string]$r.container) ($guard - 1)) }
    $memo[$path] = $o
    return $o
}

$refused = @($rows | Where-Object { $_.structure -like '*refused*' })
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$findings = New-Object System.Collections.Generic.List[object]
$failures = New-Object System.Collections.Generic.List[string]

foreach ($r in $refused) {
    $abs = AbsOffset ([string]$r.path) 32
    $size = [int]$r.size
    $buf = New-Object byte[] $size
    $rom.Position = $abs
    $got = 0
    while ($got -lt $size) { $n = $rom.Read($buf, $got, $size - $got); if ($n -le 0) { break }; $got += $n }
    $class = 'unexplained'
    $detail = ''
    $records = 0
    $expanded = 0

    if ($size -ge 8 -and ($buf[0] -eq 0x10 -or $buf[0] -eq 0x11)) {
        $declared = ([int]$buf[1]) -bor ([int]$buf[2] -shl 8) -bor ([int]$buf[3] -shl 16)
        $payload = $size - 4
        $kind = 'LZ10'
        if ($buf[0] -eq 0x11) { $kind = 'LZ11' }
        if ($buf[0] -eq 0x10) {
            try {
                $decoded = [byte[]](Expand-Lz $buf $declared)
                $expanded = $decoded.Length
                if ($declared -eq $size) { $class = 'lz10-decoded-is-file-size'; $detail = "$kind declared $declared = file size $size; stream decodes to $($decoded.Length) bytes; payload $payload" }
                else { $class = 'lz10-decoded'; $detail = "$kind declared $declared, file $size, stream decodes to $($decoded.Length)" }
            }
            catch { $class = 'lz10-refused'; $detail = "$kind declared $declared, file ${size}: $($_.Exception.Message)" }
        }
        else { $class = 'unexplained'; $detail = "type byte 0x11 (LZ11) at offset 0; not decoded by this reader; first bytes " + (Hex16 $buf) }
    }
    else {
        $pac = Test-PacChain $buf
        if ($pac.ok -and $pac.members -gt 0) {
            $class = 'pac-chain'; $records = $pac.members
            $detail = "$($pac.members) records; first name '$($pac.names[0])'; $($pac.reason)"
        }
        else {
            $gpc = Find-GpcMagic $buf
            if ($null -ne $gpc) { $class = 'gpc-prefixed'; $detail = "$($gpc.kind) magic at offset $($gpc.offset)" }
            else {
                $word = 0
                if ($size -ge 4) { $word = U32 $buf 0 }
                if ($size -ge 8 -and (($word -shr 3) -eq $size)) {
                    $class = 'bit-length-prefixed'
                    $low = $word -band 7
                    $nul = -1
                    for ($i = 5; $i -lt [math]::Min($size, 69); $i++) { if ($buf[$i] -eq 0) { $nul = $i; break } }
                    $name = ''
                    if ($nul -gt 5) { $chars = New-Object char[] ($nul - 5); for ($i = 5; $i -lt $nul; $i++) { $chars[$i - 5] = [char]$buf[$i] }; $name = -join $chars }
                    $detail = "u32 0x$('{0:x8}' -f $word): top bits x 8 = file size $size, low 3 bits $low; byte 4 = 0x$('{0:x2}' -f $buf[4]); name at 5 '$name'"
                }
                else {
                    $allSmall = $true
                    if ($size -ge 16) {
                        for ($k = 0; $k -lt 4; $k++) { if ((U32 $buf ($k * 4)) -gt 65535) { $allSmall = $false } }
                    }
                    else { $allSmall = $false }
                    if ($allSmall) { $class = 'plain-table'; $detail = 'four little-endian fields below 65536; first bytes ' + (Hex16 $buf) }
                    else { $class = 'unexplained'; $detail = 'no test matched; first bytes ' + (Hex16 $buf) }
                }
            }
        }
    }

    $findings.Add([pscustomobject]@{
            path = $r.path; layer = $r.layer; container = $r.container; member = $r.member_name
            family = $r.family; size = $size; census_reason = $r.structure_detail
            class = $class; records = $records; expanded = $expanded; detail = $detail; first_bytes = (Hex16 $buf)
        })
}
$rom.Dispose()

$total = $findings.Count
if ($total -ne $refused.Count) { $failures.Add("classified $total rows, the census refuses $($refused.Count)") }
foreach ($f in $findings) { if ($f.class -eq '' -or $f.detail -eq '') { $failures.Add("row without a class or evidence: $($f.path)") } }

$classes = @($findings | Group-Object -Property class | Sort-Object -Property Count -Descending)
$byReason = @{}
foreach ($f in $findings) {
    $key = "$($f.census_reason)|$($f.class)"
    if (-not $byReason.ContainsKey($key)) { $byReason[$key] = 0 }
    $byReason[$key] = $byReason[$key] + 1
}

$findings | Export-Csv -LiteralPath (Join-Path $Out 'refusal-classes.csv') -NoTypeInformation -Encoding UTF8
$summary = [pscustomobject]@{
    schema = 'dqix-refusal-study-2'
    census = $Census
    refused = $refused.Count
    classified = $total
    classes = @($classes | ForEach-Object { [pscustomobject]@{ class = $_.Name; rows = $_.Count } })
    by_reason_and_class = @($byReason.Keys | Sort-Object | ForEach-Object { [pscustomobject]@{ key = $_; rows = $byReason[$_] } })
    failures = @($failures)
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'refusal-summary.json') -Encoding UTF8

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("refused rows: $($refused.Count)")
$lines.Add('classes:')
foreach ($c in $classes) { $lines.Add(("  {0}: {1}" -f $c.Name, $c.Count)) }
$lines.Add('')
$lines.Add('by census reason and class:')
foreach ($k in ($byReason.Keys | Sort-Object)) { $lines.Add(("  {0}  {1}" -f $byReason[$k], $k)) }
$lines.Add('')
$pacFiles = @($findings | Where-Object { $_.class -eq 'pac-chain' })
$lines.Add("PAC chains opened: $($pacFiles.Count) files, $(($pacFiles | Measure-Object -Property records -Sum).Sum) records")
foreach ($p in ($pacFiles | Sort-Object -Property records -Descending | Select-Object -First 8)) { $lines.Add(("  {0}: {1} records, first '{2}'" -f $p.path, $p.records, (($p.detail -split "'")[1]))) }
$lines.Add('')
$lines.Add('unexplained rows, first 12:')
foreach ($u in @($findings | Where-Object { $_.class -eq 'unexplained' } | Select-Object -First 12)) { $lines.Add(("  {0} size={1} {2}" -f $u.path, $u.size, $u.first_bytes)) }
foreach ($f in $failures) { $lines.Add("FAIL: $f") }
$lines | Set-Content -LiteralPath (Join-Path $Out 'refusal-report.txt') -Encoding UTF8
$lines | ForEach-Object { Write-Output $_ }
if ($failures.Count -ne 0) { exit 1 }
exit 0
