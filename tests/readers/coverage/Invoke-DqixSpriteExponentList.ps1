# Sprite exponent list: for the rows the app loader refused, name the part that goes past the bound.
#
# Read-only. The `.spr` layout is the one the loader reads: u16 head fields, u16 version, then frames
# of (u16 width, u16 height, u16 parts, u16 zero) and parts of (s16 x, s16 y, u16 wx, u16 hy), each
# followed by its pixels. The loader requires wx <= 7 and hy <= 7. This lists every refused row with
# the selectors it carries and whether a 5-byte wrapper had to be skipped first.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Census,
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][string]$LoadsCsv,
    [string]$Out = (Join-Path $env:TEMP 'a03-sprxp')
)
$ErrorActionPreference = 'Stop'
function U16([byte[]]$b, [int]$o) { return $b[$o] -bor ($b[$o + 1] -shl 8) }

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
$bad = @(Import-Csv -LiteralPath $LoadsCsv | Where-Object { $_.status -ne 'loaded' })
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$res = New-Object System.Collections.Generic.List[object]
foreach ($b in $bad) {
    $size = [int]$byPath[$b.path].size
    $buf = New-Object byte[] $size
    $rom.Position = (AbsOffset ([string]$b.path) 32)
    $got = 0
    while ($got -lt $size) { $k = $rom.Read($buf, $got, $size - $got); if ($k -le 0) { break }; $got += $k }
    $wrapper = ''
    $skip = 0
    if ($size -ge 6 -and $buf[4] -eq 0) {
        $u = [BitConverter]::ToUInt32($buf, 0)
        if ([long]($u -shr 3) -eq $size) { $wrapper = 'size-x8 + zero byte'; $skip = 5 }
    }
    # Walk the frames from the payload start and find the first part that breaks the bound.
    $width = U16 $buf ($skip + 0); $version = U16 $buf ($skip + 2)
    $pos = $skip + 4
    $maxWx = -1; $maxHy = -1; $parts = 0
    if ($version -eq 3 -or $version -eq 4) {
        while ($pos + 8 -le $size) {
            $frameW = U16 $buf $pos; $frameH = U16 $buf ($pos + 2); $n = U16 $buf ($pos + 4)
            $pos += 8
            if ($n -eq 0 -or $n -gt 512) { break }
            $stop = $false
            for ($p = 0; $p -lt $n; $p++) {
                if ($pos + 8 -gt $size) { $stop = $true; break }
                $wx = U16 $buf ($pos + 4); $hy = U16 $buf ($pos + 6)
                $parts++
                if ($wx -gt $maxWx) { $maxWx = $wx }
                if ($hy -gt $maxHy) { $maxHy = $hy }
                $bits = $(if ($version -eq 3) { 4 } else { 8 })
                if ($wx -gt 7 -or $hy -gt 7) {
                    # Past the loader's bound the part size is not computable, so the walk stops here.
                    # The selectors above are the evidence; nothing is scaled.
                    $stop = $true
                    break
                }
                $pos += 8 + [int]((8 -shl $wx) * (8 -shl $hy) * $bits / 8)
            }
            if ($stop) { break }
        }
    }
    $res.Add([pscustomobject]@{ path = $b.path; size = $size; wrapper = $wrapper; width = $width; version = $version; parts = $parts; max_wx = $maxWx; max_hy = $maxHy; over_bound = $(if ($maxWx -gt 7 -or $maxHy -gt 7) { 'yes' } else { 'no' }) })
}
$rom.Dispose()
$res | Export-Csv -LiteralPath (Join-Path $Out 'sprite-exponents.csv') -NoTypeInformation -Encoding UTF8
"refused rows: $($res.Count)"
"over the bound (wx or hy > 7): $(@($res | Where-Object { $_.over_bound -eq 'yes' }).Count)"
"wrapped: $(@($res | Where-Object { $_.wrapper -ne '' }).Count)"
$res | Group-Object max_wx | Sort-Object Name | ForEach-Object { "  max wx $($_.Name): $($_.Count) row(s)" }
$res | Select-Object -First 5 | ForEach-Object { "  $($_.path) size=$($_.size) wx=$($_.max_wx) hy=$($_.max_hy) wrapper='$($_.wrapper)'" }
exit 0
