# Text family first pass: classify every `text` row by its first bytes.
#
# Read-only. The census marks all 24,009 `text` rows `unchecked`, so no reader has walked them. This
# pass reads 8 bytes of each row at its true ROM offset and puts it in one class: the size-x8
# wrapper, a printable string, an LZ10 head, or no fit. It names no format.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Census,
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Out = (Join-Path $env:TEMP 'a03-textpass')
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
$classes = @{}
$ext = @{}
$buf = New-Object byte[] 8
foreach ($r in $text) {
    $size = [int]$r.size
    $n = [Math]::Min(8, $size)
    if ($n -le 0) { $cls = 'empty'; }
    else {
        $rom.Position = (AbsOffset ([string]$r.path) 32)
        [void]$rom.Read($buf, 0, $n)
        $u = 0
        if ($n -ge 4) { $u = U32 $buf 0 }
        $printable = 0
        for ($i = 0; $i -lt $n; $i++) { if ($buf[$i] -ge 32 -and $buf[$i] -lt 127) { $printable++ } }
        if ($n -ge 5 -and ([long]$u -shr 3) -eq $size -and $buf[4] -eq 0) { $cls = 'size-x8-wrapper' }
        elseif ($n -ge 4 -and $buf[0] -eq 0x10) { $cls = 'lz10-head' }
        elseif ($printable -eq $n) { $cls = 'printable' }
        elseif ($printable -ge [Math]::Ceiling($n * 0.75)) { $cls = 'mostly-printable' }
        else { $cls = 'no-fit' }
    }
    if (-not $classes.ContainsKey($cls)) { $classes[$cls] = 0 }; $classes[$cls]++
    $e = [IO.Path]::GetExtension([string]$r.path); if (-not $ext.ContainsKey($e)) { $ext[$e] = 0 }; $ext[$e]++
}
$rom.Dispose()
$summary = foreach ($k in $classes.Keys) { [pscustomobject]@{ class = $k; rows = $classes[$k] } }
$summary | Sort-Object rows -Descending | Export-Csv -LiteralPath (Join-Path $Out 'text-classes.csv') -NoTypeInformation -Encoding UTF8
$extRows = foreach ($k in $ext.Keys) { [pscustomobject]@{ extension = $k; rows = $ext[$k] } }
$extRows | Sort-Object rows -Descending | Export-Csv -LiteralPath (Join-Path $Out 'text-extensions.csv') -NoTypeInformation -Encoding UTF8
"text rows: $($text.Count)"
$summary | Sort-Object rows -Descending | ForEach-Object { "  {0,-18} {1,6}" -f $_.class, $_.rows }
"extensions:"
$extRows | Sort-Object rows -Descending | Select-Object -First 6 | ForEach-Object { "  {0,-14} {1,6}" -f $_.extension, $_.rows }
exit 0
