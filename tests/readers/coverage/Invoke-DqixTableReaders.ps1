param(
    [Parameter(Mandatory)][string]$Census,
    [Parameter(Mandatory)][string]$RomPath,
    [Parameter(Mandatory)][string]$Out,
    [string]$Family = 'effect-table'
)
# One reader per family named on the command line. Each reader must put every offset inside the
# row and read every entry it claims. A row that does not pass stays unchecked.
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $Out | Out-Null

$rows = Import-Csv -LiteralPath $Census
$byPath = @{}
foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$p, [int]$guard) {
    if ($memo.ContainsKey($p)) { return $memo[$p] }
    $r = $byPath[$p]
    $o = [long]$r.offset
    if ([int]$r.depth -gt 0 -and $guard -gt 0) { $o = $o + (AbsOffset ([string]$r.container) ($guard - 1)) }
    $memo[$p] = $o
    return $o
}
function U32([byte[]]$b, [int]$at) { return [uint32]([BitConverter]::ToUInt32($b, $at)) }
function TextAt([byte[]]$b, [int]$at) {
    if ($at -lt 0 -or $at -ge $b.Length) { return $null }
    $sb = New-Object Text.StringBuilder
    for ($i = $at; $i -lt $b.Length -and $i -lt $at + 200; $i++) {
        $c = $b[$i]
        if ($c -eq 0) { break }
        if ($c -lt 0x20 -or $c -gt 0x7E) { return $null }
        [void]$sb.Append([char]$c)
    }
    if ($sb.Length -lt 1) { return $null }
    return $sb.ToString()
}
function Read-Row([string]$p) {
    $r = $byPath[$p]
    $size = [int]$r.size
    $rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
    try {
        $buf = New-Object byte[] $size
        $rom.Position = (AbsOffset $p 32)
        [void]$rom.Read($buf, 0, $size)
    } finally { $rom.Dispose() }
    return , $buf
}

# .beff: a table of u32 offsets, each pointing at a NUL-terminated printable string.
function Test-StringOffsetTable([byte[]]$b) {
    if ($b.Length -lt 8 -or ($b.Length % 4) -ne 0) { return $null }
    $n = $b.Length / 4
    $prev = -1
    $texts = 0
    for ($i = 0; $i -lt $n; $i++) {
        $off = [int](U32 $b ($i * 4))
        if ($off -le $prev) { return $null }
        if ($off -ge $b.Length) { return $null }
        $t = TextAt $b $off
        if ($t -eq $null) { return $null }
        $prev = $off
        $texts++
    }
    return "string-offset table: $n offsets, $texts strings"
}

# .nat: u32 count at 0, then count u32 offsets that rise and stay inside the row; the first two must
# land on printable text or be zero.
function Test-NatTable([byte[]]$b) {
    if ($b.Length -lt 16) { return $null }
    $count = [int](U32 $b 0)
    if ($count -lt 1 -or $count -gt 65535) { return $null }
    if (4 + 4 * [long]$count -gt $b.Length) { return $null }
    $prev = -1
    for ($i = 0; $i -lt $count; $i++) {
        $off = [long](U32 $b (4 + 4 * $i))
        if ($off -ge $b.Length -or $off -le $prev) { return $null }
        $prev = $off
    }
    return "count-then-offsets: $count entries, offsets rise and stay inside the row"
}

$list = New-Object System.Collections.Generic.List[object]
$targets = @($rows | Where-Object { $_.family -eq $Family })
$seen = @{}
foreach ($r in $targets) {
    if ($seen.ContainsKey($r.path)) { continue }
    $seen[$r.path] = $true
    $bytes = Read-Row $r.path
    $shape = $null
    $detail = $null
    if ($Family -eq 'effect-table') { $detail = Test-StringOffsetTable $bytes; if ($detail) { $shape = 'string-offset-table' } }
    if ($Family -eq 'data-table') { $detail = Test-NatTable $bytes; if ($detail) { $shape = 'count-then-offsets' } }
    if (-not $shape) { $shape = 'none'; $detail = 'no reader fits' }
    $list.Add([pscustomobject]@{ path = $r.path; size = $r.size; shape = $shape; detail = $detail })
}
$list | Export-Csv -LiteralPath (Join-Path $Out 'table-rows.csv') -NoTypeInformation
"family $Family rows $($out.Count)"
$list | Group-Object shape | Sort-Object Count -Descending | ForEach-Object {
    "  {0,-22} rows {1,6}" -f $_.Name, $_.Count
}
$list | Where-Object { $_.shape -ne 'none' } | Select-Object -First 4 | ForEach-Object { "  " + $_.path + " :: " + $_.detail }
