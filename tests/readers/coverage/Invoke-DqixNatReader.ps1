param(
    [Parameter(Mandatory)][string]$Census,
    [Parameter(Mandatory)][string]$RomPath,
    [Parameter(Mandatory)][string]$Out
)
# Read-only. The `.nat` table shape, from docs/specs/table-readers.md:
#   byte 0..2 = u24 count, byte 3 = a small flag, then the record body, then a text block at the tail.
# The body stride is proved per file NAME first (the names with several rows), then the same stride is
# applied to the other names; a name whose body does not divide refuses.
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
function U24([byte[]]$b) { return [long]$b[0] + ([long]$b[1] -shl 8) + ([long]$b[2] -shl 16) }
# The text block is the run of zero or printable bytes at the end of the row, exactly as the product
# loose-family probe computes it.
function TextStart([byte[]]$b) {
    $i = $b.Length - 1
    while ($i -ge 0 -and ($b[$i] -eq 0 -or $b[$i] -ge 0x20)) { $i-- }
    return ($i + 1)
}
function Strings([byte[]]$b, [int]$from) {
    $n = 0; $at = $from
    while ($at -lt $b.Length) {
        $end = $at
        while ($end -lt $b.Length -and $b[$end] -ne 0) { $end++ }
        if ($end -gt $at) { $n++ }
        $at = $end + 1
    }
    return $n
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

$targets = @($rows | Where-Object { $_.family -eq 'data-table' })
$seen = @{}
$files = New-Object System.Collections.Generic.List[object]
foreach ($r in $targets) {
    if ($seen.ContainsKey($r.path)) { continue }
    $seen[$r.path] = $true
    $name = [IO.Path]::GetFileName($r.member_name)
    if (-not $name) { $name = [IO.Path]::GetFileName($r.path) }
    $bytes = Read-Row $r.path
    $size = $bytes.Length
    $count = 0; $flag = 0; $textAt = 0; $strings = 0; $body = 0
    if ($size -ge 8) { $count = U24 $bytes; $flag = $bytes[3]; $textAt = TextStart $bytes; $strings = Strings $bytes $textAt; $body = $textAt - 4 }
    $files.Add([pscustomobject]@{
            name = $name; path = $r.path; size = $size; count = $count; flag = $flag
            text_start = $textAt; strings = $strings; body = $body
        })
}

# Which strides divide the body for every file of one name. A name needs one common stride.
$strides = 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 28, 32, 36, 40, 44, 48
$byName = $files | Group-Object name
$nameStride = @{}
foreach ($g in $byName) {
    $ok = New-Object System.Collections.Generic.List[int]
    foreach ($s in $strides) {
        $all = $true
        foreach ($f in $g.Group) {
            if ($f.body -le 0 -or ($f.body % $s) -ne 0 -or $f.strings -lt 1) { $all = $false; break }
        }
        if ($all) { $ok.Add($s) }
    }
    # The widest common stride is the record width that the body divides cleanly.
    if ($ok.Count -gt 0) { $nameStride[$g.Name] = $ok[$ok.Count - 1] } else { $nameStride[$g.Name] = 0 }
}
$proved = @($byName | Where-Object { $nameStride[$_.Name] -gt 0 } | ForEach-Object { $_.Name })
$unproved = @($byName | Where-Object { $nameStride[$_.Name] -eq 0 } | ForEach-Object { $_.Name })

$result = New-Object System.Collections.Generic.List[object]
foreach ($f in $files) {
    $s = [int]$nameStride[$f.name]
    $shape = 'none'
    $detail = 'no common stride, or the head or the text tail fails'
    if ($s -gt 0 -and $f.count -ge 1 -and $f.count -le 65535 -and $f.flag -le 0x0F -and $f.strings -ge 1) {
        $shape = 'u24-count-flag-body-text'
        $detail = "count $($f.count), flag $($f.flag), stride $s, body $($f.body), text at $($f.text_start), $($f.strings) strings"
    }
    $result.Add([pscustomobject]@{ path = $f.path; name = $f.name; size = $f.size; shape = $shape; detail = $detail })
}
$result | Export-Csv -LiteralPath (Join-Path $Out 'nat-rows.csv') -NoTypeInformation

"data-table rows $($files.Count) over $($byName.Count) names"
"  names with a proved stride : $($proved.Count)"
"  names that refuse          : $($unproved.Count)"
"  rows decoded by the rule   : " + @($result | Where-Object { $_.shape -ne 'none' }).Count
$byName | Sort-Object Count -Descending | Select-Object -First 12 | ForEach-Object {
    "  {0,-22} rows {1,3} stride {2,3}" -f $_.Name, $_.Count, $nameStride[$_.Name]
}
if ($unproved.Count -gt 0) { "  first refusing names: " + (($unproved | Select-Object -First 8) -join ', ') }
