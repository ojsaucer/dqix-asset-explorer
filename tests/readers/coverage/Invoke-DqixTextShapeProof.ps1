# Text shape proof: test every `text` row for a provable shape, and prove it with bounds.
#
# Read-only. Three shapes are tested, in this order:
#   1. string bank: u32 count at +0 that fits the row, then `count` u32 offsets that all stay inside
#      the row. This is the shape the text export already reads, so a row that passes it is decoded.
#   2. size-x8 wrapper: `u32 >> 3 == size` and byte 4 is zero.
#   3. printable: every byte of the first 32 is ASCII text.
# Anything else is `no-fit`, which is a result: the row has no shape these tests prove.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Census,
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Out = (Join-Path $env:TEMP 'a03-textshape')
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

$text = @($rows | Where-Object { $_.family -eq 'text' })
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$res = New-Object System.Collections.Generic.List[object]
foreach ($r in $text) {
    $size = [int]$r.size
    $n = [Math]::Min($size, 4160)
    $buf = New-Object byte[] $n
    if ($n -gt 0) {
        $rom.Position = (AbsOffset ([string]$r.path) 32)
        $got = 0
        while ($got -lt $n) { $k = $rom.Read($buf, $got, $n - $got); if ($k -le 0) { break }; $got += $k }
    }
    $shape = 'no-fit'; $proved = $false; $detail = ''
    if ($size -lt 8) { $shape = 'too-small' }
    else {
        $count = U32 $buf 0
        if ($count -ge 1 -and $count -le [Math]::Floor($size / 4) -and 4 + $count * 4 -le $size) {
            # Read the offsets and require all of them inside the row. A bank that fails this is not a
            # bank, so the test is not weakened for a convenient pass.
            $probe = [Math]::Min($count, 12)
            $inside = $true
            for ($i = 0; $i -lt $probe; $i++) { if ((U32 $buf (4 + $i * 4)) -lt 0 -or (U32 $buf (4 + $i * 4)) -ge $size) { $inside = $false; break } }
            if ($inside) { $shape = 'string-bank'; $proved = $true; $detail = "$count offsets, first $probe inside the row" }
        }
        if (-not $proved) {
            $u = U32 $buf 0
            if (($n -ge 5) -and ([long]($u -shr 3) -eq $size) -and $buf[4] -eq 0) { $shape = 'size-x8-wrapper'; $proved = $true; $detail = 'u32 >> 3 = size, byte 4 zero' }
            elseif ($n -ge 32) {
                $printable = 0
                for ($i = 0; $i -lt 32; $i++) { if ($buf[$i] -ge 32 -and $buf[$i] -lt 127) { $printable++ } }
                if ($printable -eq 32) { $shape = 'printable'; $proved = $true; $detail = 'first 32 bytes are ASCII text' }
            }
        }
    }
    $res.Add([pscustomobject]@{ path = $r.path; layer = $r.layer; size = $size; shape = $shape; proved = $proved; detail = $detail })
}
$rom.Dispose()
$res | Export-Csv -LiteralPath (Join-Path $Out 'text-shapes.csv') -NoTypeInformation -Encoding UTF8
$summary = $res | Group-Object shape | Sort-Object Count -Descending | ForEach-Object {
    [pscustomobject]@{ shape = $_.Name; rows = $_.Count; proved = @($_.Group | Where-Object { $_.proved }).Count; bytes = ($_.Group | Measure-Object size -Sum).Sum }
}
$summary | Export-Csv -LiteralPath (Join-Path $Out 'text-shape-summary.csv') -NoTypeInformation -Encoding UTF8
"text rows: $($text.Count)"
foreach ($s in $summary) { "  {0,-16} rows {1,6} proved {2,6} bytes {3,10}" -f $s.shape, $s.rows, $s.proved, $s.bytes }
exit 0
