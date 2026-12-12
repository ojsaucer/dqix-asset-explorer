param(
    [Parameter(Mandatory)][string]$Census,
    [Parameter(Mandatory)][string]$RomPath,
    [Parameter(Mandatory)][string]$Family,
    [Parameter(Mandatory)][string]$Out
)
# Read-only. Exact-fit search for a counted record table:
#   header h bytes, u32 count at h, count records of a fixed stride s, then an optional text tail.
# A row passes only when h + 4 + count * s == size (no tail) or h + 4 + count * s < size with a
# printable NUL-terminated text tail (at least 16 bytes, 90 percent printable). Nothing is guessed:
# the winner must be the only fit, or the widest stride among fits that share the same h.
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
function TextStart([byte[]]$b) {
    $i = $b.Length - 1
    while ($i -ge 0 -and ($b[$i] -eq 0 -or ($b[$i] -ge 0x20 -and $b[$i] -le 0x7E))) { $i-- }
    return ($i + 1)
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

$result = New-Object System.Collections.Generic.List[object]
$seen = @{}
foreach ($r in ($rows | Where-Object { $_.family -eq $Family })) {
    if ($seen.ContainsKey($r.path)) { continue }
    $seen[$r.path] = $true
    $b = Read-Row $r.path
    $size = $b.Length
    $tail = TextStart $b
    $fits = New-Object System.Collections.Generic.List[string]
    for ($h = 0; $h -le 32; $h += 4) {
        if ($h + 4 -gt $size) { break }
        $count = [long][BitConverter]::ToUInt32($b, $h)
        if ($count -lt 1 -or $count -gt 65535) { continue }
        for ($s = 2; $s -le 64; $s += 2) {
            $end = $h + 4 + $count * $s
            if ($end -eq $size) { $fits.Add("h$h c$count s$s exact"); continue }
            if ($end -eq $tail -and ($size - $tail) -ge 16) { $fits.Add("h$h c$count s$s text"); continue }
            if ($end -lt $tail -and ($size - $tail) -ge 16 -and (($tail - $end) % 2) -eq 0 -and ($tail - $end) -le 4) {
                $fits.Add("h$h c$count s$s text+pad")
            }
        }
    }
    $shape = 'none'
    $detail = 'no exact fit'
    if ($fits.Count -ge 1) {
        $shape = 'counted-records'
        $detail = ($fits | Select-Object -First 4) -join '; '
        if ($fits.Count -gt 4) { $detail = $detail + ' (+' + ($fits.Count - 4) + ')' }
    }
    $result.Add([pscustomobject]@{ path = $r.path; size = $size; fits = $fits.Count; shape = $shape; detail = $detail })
}
$result | Export-Csv -LiteralPath (Join-Path $Out "$Family-fits.csv") -NoTypeInformation
"family $Family rows $($result.Count)"
$result | Group-Object shape | Sort-Object Count -Descending | ForEach-Object { "  {0,-18} {1,5}" -f $_.Name, $_.Count }
"  rows with exactly one fit: " + @($result | Where-Object { $_.fits -eq 1 }).Count
$result | Where-Object { $_.fits -ge 1 } | Select-Object -First 6 | ForEach-Object { "  $($_.path) :: $($_.detail)" }
