# Family samples: up to three rows per family, tested the same way.
#
# Read-only. For 24 families with one measured example or none, this reads the first bytes at the
# true ROM offset and applies the same probes to every row: LZ10 decode, NARC at 0/3/5, GPC1/GPC2
# at 0/5, ASCII ratio. It reports what fits and never names a format that the bytes do not show.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Census,
    [Parameter(Mandatory = $true)][string]$RomPath,
    [int]$PerFamily = 3,
    [string[]]$Families,
    [string]$Out = (Join-Path $env:TEMP 'a03-samples')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }

function U32([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o + 1] -shl 8) -bor ([int]$b[$o + 2] -shl 16) -bor ([int]$b[$o + 3] -shl 24) }

function Expand-Lz10([byte[]]$src, [int]$start, [int]$limit) {
    if ($start + 4 -gt $src.Length) { return $null }
    if ($src[$start] -ne 0x10) { return $null }
    $size = ([int]$src[$start + 1]) -bor ([int]$src[$start + 2] -shl 8) -bor ([int]$src[$start + 3] -shl 16)
    if ($size -le 0 -or $size -gt 64MB) { return $null }
    $dst = New-Object byte[] $size
    $sp = $start + 4; $dp = 0; $flags = 0; $left = 0
    while ($dp -lt $size) {
        if ($left -eq 0) {
            if ($sp -ge $src.Length) { return $null }
            $flags = [int]$src[$sp]; $sp++; $left = 8
        }
        if (($flags -band 0x80) -ne 0) {
            if ($sp + 1 -ge $src.Length) { return $null }
            $b1 = [int]$src[$sp]; $b2 = [int]$src[$sp + 1]; $sp += 2
            $len = (($b1 -shr 4) -band 0xF) + 3
            $disp = ((($b1 -band 0xF) -shl 8) -bor $b2) + 1
            if ($disp -gt $dp) { return $null }
            for ($i = 0; $i -lt $len -and $dp -lt $size; $i++) { $dst[$dp] = $dst[$dp - $disp]; $dp++ }
        }
        else {
            if ($sp -ge $src.Length) { return $null }
            $dst[$dp] = $src[$sp]; $dp++; $sp++
        }
        $flags = ($flags -shl 1) -band 0xFF; $left--
    }
    return $dst
}

$rows = @(Import-Csv -LiteralPath $Census)
$byPath = @{}
foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$path, [int]$guard) {
    if ($memo.ContainsKey($path)) { return $memo[$path] }
    $r = $byPath[$path]; $o = [long]$r.offset
    if ([int]$r.depth -gt 0) { $o = $o + (AbsOffset ([string]$r.container) ($guard - 1)) }
    $memo[$path] = $o; return $o
}

$pool = $rows
if ($Families -and $Families.Count -gt 0) {
    $wanted = @($Families | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $pool = @($rows | Where-Object { $wanted -contains [string]$_.family })
    if ($pool.Count -eq 0) { throw "No census row matched: $($wanted -join ', ')" }
}
$picked = foreach ($grp in ($pool | Group-Object family)) {
    $grp.Group | Sort-Object path | Select-Object -First $PerFamily
}
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$res = New-Object System.Collections.Generic.List[object]
foreach ($r in $picked) {
    $size = [int]$r.size
    $n = [Math]::Min($size, 4096)
    $head = New-Object byte[] $n
    $abs = AbsOffset ([string]$r.path) 32
    $rom.Position = $abs
    $got = 0
    while ($got -lt $n) { $k = $rom.Read($head, $got, $n - $got); if ($k -le 0) { break }; $got += $k }

    $lz = $null
    if ($n -ge 4) { $lz = Expand-Lz10 $head 0 $size }
    $lzOut = ''
    if ($lz -ne $null) { $lzOut = 'lz10-decodes' }
    $narc = ''
    foreach ($at in 0, 3, 5) {
        if ($n -ge ($at + 4)) {
            $t = [Text.Encoding]::ASCII.GetString($head, $at, 4)
            if ($t -eq 'NARC') { $narc = "NARC@$at" }
        }
    }
    $gpc = ''
    foreach ($at in 0, 5) {
        if ($n -ge ($at + 4)) {
            $t = [Text.Encoding]::ASCII.GetString($head, $at, 4)
            if ($t -eq 'GPC1' -or $t -eq 'GPC2') { $gpc = "${t}@$at" }
        }
    }
    $ascii = 0
    foreach ($b in $head) { if ($b -ge 32 -and $b -lt 127) { $ascii++ } }
    $ratio = 0
    if ($n -gt 0) { $ratio = [Math]::Round(100 * $ascii / $n, 0) }
    $bitLen = ''
    if ($n -ge 5) {
        $u = U32 $head 0
        if ((([long]$u -shr 3) -eq $size) -and ($head[4] -eq 0)) { $bitLen = 'size-x8-wrapper' }
    }
    # A four-byte stamp is read in both byte orders, because Nitro files keep some magics reversed.
    $stamp = ''
    if ($n -ge 4) {
        $a = [Text.Encoding]::ASCII.GetString($head, 0, 4)
        $rev = -join @([char]$head[3], [char]$head[2], [char]$head[1], [char]$head[0])
        $known = @('CHAR', 'PALT', 'SCRN', 'NCER', 'NANR', 'NFTR', 'BMD0', 'BCA0', 'BTA0', 'BMA0', 'BTX0', 'SDAT', 'SBNK', 'SSEQ', 'SWAR', 'STRM', 'RLCN', 'SPRT')
        foreach ($cand in @($a, $rev)) { if ($known -contains $cand) { $stamp = 'stamp=' + $cand; break } }
        if (-not $stamp -and $a -match '^[A-Z]{4}$') { $stamp = 'stamp=' + $a }
    }
    $verdict = 'no probe fits'
    if ($lzOut) { $verdict = 'LZ10 decodes' }
    elseif ($narc) { $verdict = $narc }
    elseif ($bitLen) { $verdict = $bitLen }
    elseif ($gpc) { $verdict = $gpc }
    elseif ($stamp) { $verdict = $stamp }
    elseif ($ratio -ge 90) { $verdict = 'printable text' }
    $first = ($head[0..([Math]::Min(15, $n - 1))] | ForEach-Object { $_.ToString('x2') }) -join ' '
    $res.Add([pscustomobject]@{
            family = $r.family; layer = $r.layer; path = $r.path; size = $size
            layer_structure = $r.structure; probe = $verdict; ascii_percent = $ratio
            lz10 = $lzOut; narc = $narc; gpc = $gpc; bit_length_wrapper = $bitLen
            first_bytes = $first
            stamp = $stamp
            extension = [IO.Path]::GetExtension([string]$r.path)
        })
}
$rom.Dispose()
$res | Export-Csv -LiteralPath (Join-Path $Out 'family-samples.csv') -NoTypeInformation -Encoding UTF8
$summary = $res | Group-Object family, probe | Sort-Object Count -Descending | ForEach-Object {
    [pscustomobject]@{ family = ($_.Name -split ', ')[0]; probe = ($_.Name -split ', ')[1]; rows = $_.Count }
}
$summary | Export-Csv -LiteralPath (Join-Path $Out 'family-samples-summary.csv') -NoTypeInformation -Encoding UTF8
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("sampled rows: $($res.Count) over $(@($res | Group-Object family).Count) families")
$lines.Add('')
$lines.Add('first bytes of the first three rows per family:')
foreach ($g in ($res | Group-Object family)) {
    $lines.Add("  $($g.Name):")
    foreach ($row in ($g.Group | Select-Object -First 3)) { $lines.Add("    $($row.path) size=$($row.size) ext=$($row.extension) probe=$($row.probe)") ; $lines.Add("      $($row.first_bytes)") }
}
        if (-not $Families) { foreach ($s in $summary) { $lines.Add(("  {0,-16} {1,-20} {2,3}" -f $s.family, $s.probe, $s.rows)) } }
$lines | ForEach-Object { Write-Output $_ }
exit 0
