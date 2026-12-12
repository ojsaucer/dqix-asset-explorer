# Text bank reader: prove the text shapes with the framings the text export already uses.
#
# Read-only. Four shapes are tested per row, in this order, and each needs its offsets to land inside
# the row and its text to be NUL-terminated and printable:
#   1. bstr:        head 12 bytes, u32 number at +4, one NUL-terminated text at +12.
#   2. string bank: head u32 count in its low 12 bits, 8-byte (id, offset) entries, text base 4+8*count.
#   3. item_tmn:    head u32 count in bits 0-11 and text size in bits 12-31, 16-byte records, and
#                   4 + 16*count + textSize must equal the row length.
#   4. size-x8 wrapper: u32 >> 3 == size and byte 4 is zero. A wrapper is not content.
# A row that passes none stays unchecked.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Census,
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Family = 'text',
    [string]$Out = (Join-Path $env:TEMP 'a03-textbank')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }
function U32([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o + 1] -shl 8) -bor ([int]$b[$o + 2] -shl 16) -bor ([int]$b[$o + 3] -shl 24) }
function TextAt([byte[]]$b, [int]$start) {
    if ($start -lt 0 -or $start -ge $b.Length) { return $null }
    $end = $start
    while ($end -lt $b.Length -and $b[$end] -ne 0) { $end++ }
    if ($end -ge $b.Length) { return $null }
    if ($end -eq $start) { return '' }
    for ($i = $start; $i -lt $end; $i++) { if ($b[$i] -lt 32 -or $b[$i] -ge 127) { return $null } }
    return [Text.Encoding]::ASCII.GetString($b, $start, $end - $start)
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

$targets = @($rows | Where-Object { $_.family -eq $Family })
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$res = New-Object System.Collections.Generic.List[object]
foreach ($r in $targets) {
    $size = [int]$r.size
    $buf = New-Object byte[] $size
    if ($size -gt 0) {
        $rom.Position = (AbsOffset ([string]$r.path) 32)
        $got = 0
        while ($got -lt $size) { $k = $rom.Read($buf, $got, $size - $got); if ($k -le 0) { break }; $got += $k }
    }
    $shape = 'none'; $detail = ''; $strings = 0
    if ($size -ge 13) {
        $txt = TextAt $buf 12
        if ($txt -ne $null) {
            $exact = (12 + $txt.Length + 1 -eq $size)
            $shape = 'bstr'; $strings = 1
            $detail = $(if ($exact) { 'text at +12, exact length' } else { 'text at +12, ' + ($size - 13 - $txt.Length) + ' byte(s) after the text' })
        }
    }
    if ($shape -eq 'none' -and $size -ge 12) {
        $count = (U32 $buf 0) -band 0xFFF
        $base = 4 + 8 * $count
        if ($count -ge 1 -and $base -le $size) {
            $good = 0; $bad = 0
            $probe = [Math]::Min($count, 64)
            for ($i = 0; $i -lt $probe; $i++) {
                $off = U32 $buf (4 + $i * 8 + 4)
                if ($off -ge 0 -and $base + $off -lt $size -and (TextAt $buf ($base + $off)) -ne $null) { $good++ } else { $bad++ }
            }
            if ($bad -eq 0 -and $good -gt 0) { $shape = 'string-bank'; $detail = "count $count, base $base, $good of $probe texts"; $strings = $count }
        }
    }
    if ($shape -eq 'none' -and $size -ge 20) {
        $head = U32 $buf 0
        $count = $head -band 0xFFF
        $textSize = ($head -shr 12) -band 0xFFFFF
        if ($count -ge 1 -and (4 + 16 * $count + $textSize) -eq $size) { $shape = 'item-tmn'; $detail = "count $count, text $textSize, exact length"; $strings = $count }
    }
    if ($shape -eq 'none' -and $size -ge 17) {
        # Header seen in `data/data/bin/*.bin`: count, text offset, a third word, a second count, then
        # 8-byte records that start with an ASCII letter. The text is at the offset in the second word.
        $count = U32 $buf 0
        $textAt = U32 $buf 4
        $count2 = U32 $buf 12
        if ($count -ge 1 -and $count -le 65535 -and $count2 -ge 1 -and $count2 -le 65535 -and $textAt -ge (16 + 8 * $count2) -and $textAt -lt $size) {
            $first = TextAt $buf $textAt
            if ($first -ne $null) {
                $shape = 'count-text-offset'
                $head = $first.Substring(0, [Math]::Min(12, $first.Length))
                $detail = 'count ' + $count + ', count2 ' + $count2 + ', text at ' + $textAt + ' = ' + $head
                $strings = 1
            }
        }
    }
    if ($shape -eq 'none' -and $size -ge 5) {
        $u = U32 $buf 0
        if (([long]($u -shr 3) -eq $size) -and $buf[4] -eq 0) { $shape = 'size-x8-wrapper'; $detail = 'payload at +5, not decoded' }
    }
    $res.Add([pscustomobject]@{ path = $r.path; layer = $r.layer; size = $size; shape = $shape; strings = $strings; exact = $(if ($detail -like '*exact length*') { 'yes' } else { 'no' }); detail = $detail })
}
$rom.Dispose()
$res | Export-Csv -LiteralPath (Join-Path $Out 'text-banks.csv') -NoTypeInformation -Encoding UTF8
$summary = $res | Group-Object shape | Sort-Object Count -Descending | ForEach-Object {
    [pscustomobject]@{ shape = $_.Name; rows = $_.Count; strings = ($_.Group | Measure-Object strings -Sum).Sum; files = @($_.Group | ForEach-Object { $_.path -split '!' } | Select-Object -Unique).Count }
}
$summary | Export-Csv -LiteralPath (Join-Path $Out 'text-bank-summary.csv') -NoTypeInformation -Encoding UTF8
"family $Family rows: $($targets.Count)"
foreach ($s in $summary) { "  {0,-18} rows {1,6} strings {2,7} distinct paths {3,5}" -f $s.shape, $s.rows, $s.strings, $s.files }
exit 0
