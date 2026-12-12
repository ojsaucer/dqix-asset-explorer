# No-shape tests: try the layouts this project already knows against rows that showed no stamp.
#
# Read-only. For each row it tests, in order:
#   1. count at zero: u32 count (or its low 12 bits) that fits, followed by that many 4-byte or 8-byte
#      records whose offsets land inside the row;
#   2. offset table: u32 at +0 is byte offset of the first record inside the row, and two consecutive
#      entries are increasing and inside the row;
#   3. size-x8 wrapper: `u32 >> 3 == size` and byte 4 zero.
# A row that fits none stays unchecked, with `none` recorded.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Census,
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Family = 'texture-member-no-shape',
    [string]$Out = (Join-Path $env:TEMP 'a03-noshape')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }
function U32([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o + 1] -shl 8) -bor ([int]$b[$o + 2] -shl 16) -bor ([int]$b[$o + 3] -shl 24) }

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

$targets = @($rows | Where-Object { $_.family -eq $Family })
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$res = New-Object System.Collections.Generic.List[object]
foreach ($r in $targets) {
    $size = [int]$r.size
    $n = [Math]::Min($size, 256)
    $buf = New-Object byte[] $n
    if ($n -gt 0) {
        $rom.Position = (AbsOffset ([string]$r.path) 32)
        $got = 0
        while ($got -lt $n) { $k = $rom.Read($buf, $got, $n - $got); if ($k -le 0) { break }; $got += $k }
    }
    $fit = 'none'; $detail = ''
    if ($size -ge 8) {
        $u = U32 $buf 0
        if (([long]($u -shr 3) -eq $size) -and $buf[4] -eq 0) { $fit = 'size-x8-wrapper'; $detail = 'payload at +5' }
    }
    if ($fit -eq 'none' -and $size -ge 16) {
        # count at zero, then a table of u32 that must stay inside the row
        $count = U32 $buf 0
        foreach ($mask in @(0xFFFFFFFF, 0xFFF)) {
            $c = $u -band $mask
            if ($c -ge 2 -and $c -le 4096 -and 4 + $c * 4 -le $size -and $n -ge 4 + 8) {
                $ok = $true
                for ($i = 0; $i -lt 2; $i++) { $v = U32 $buf (4 + $i * 4); if ($v -lt 0 -or $v -ge $size) { $ok = $false } }
                if ($ok) { $fit = "count-at-zero(0x$('{0:X}' -f $mask))"; $detail = "count $c"; break }
            }
        }
    }
    if ($fit -eq 'none' -and $size -ge 16) {
        $first = U32 $buf 0
        if ($first -ge 4 -and $first -lt $size -and $n -ge 8) {
            $second = U32 $buf 4
            if ($second -gt $first -and $second -lt $size) { $fit = 'offset-table'; $detail = "first $first, second $second" }
        }
    }
    if ($fit -eq 'none' -and $size -ge 128) {
        # A palette of u16 colours: many distinct values, none of them a plausible offset.
        $distinct = @{}
        for ($i = 0; $i + 1 -lt $n; $i += 2) { $v = $buf[$i] -bor ($buf[$i + 1] -shl 8); $distinct[$v] = 1 }
        if ($distinct.Count -ge 64) { $fit = 'u16-table'; $detail = "$($distinct.Count) distinct u16 in the first $n bytes" }
    }
    $res.Add([pscustomobject]@{ path = $r.path; layer = $r.layer; size = $size; fit = $fit; detail = $detail })
}
$rom.Dispose()
$res | Export-Csv -LiteralPath (Join-Path $Out 'no-shape-fits.csv') -NoTypeInformation -Encoding UTF8
$summary = $res | Group-Object fit | Sort-Object Count -Descending | ForEach-Object { [pscustomobject]@{ fit = $_.Name; rows = $_.Count; bytes = ($_.Group | Measure-Object size -Sum).Sum } }
$summary | Export-Csv -LiteralPath (Join-Path $Out 'no-shape-summary.csv') -NoTypeInformation -Encoding UTF8
"family $Family rows: $($targets.Count)"
foreach ($s in $summary) { "  {0,-20} rows {1,6} bytes {2,10}" -f $s.fit, $s.rows, $s.bytes }
exit 0
