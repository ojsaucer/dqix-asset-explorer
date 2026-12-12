# Bit-length wrapper check: do the 30 members that hold a NARC share the wrapper the other 345 use?
#
# Read-only. For each path in -ListFile it reads the first 9 bytes at the true ROM offset and tests
# three things: first u32 >> 3 equals the file size, the low three bits, and the zero byte before
# the payload. It prints counts only; it names no format.
param([string]$Census, [string]$RomPath, [string]$ListFile)
$ErrorActionPreference = 'Stop'
$rows = Import-Csv -LiteralPath $Census
$byPath = @{}
foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$path, [int]$guard) {
    if ($memo.ContainsKey($path)) { return $memo[$path] }
    $r = $byPath[$path]; $o = [long]$r.offset
    if ([int]$r.depth -gt 0) { $o = $o + (AbsOffset ([string]$r.container) ($guard - 1)) }
    $memo[$path] = $o; return $o
}
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$sizePattern = 0; $narcAt5 = 0; $zeroAt4 = 0; $total = 0
$flags = @{}
foreach ($p in (Get-Content -LiteralPath $ListFile | Where-Object { $_.Trim().Length -gt 0 })) {
    $r = $byPath[$p]; $total++
    $size = [int]$r.size
    $buf = New-Object byte[] 9
    $rom.Position = (AbsOffset $p 32)
    [void]$rom.Read($buf, 0, 9)
    $u = [BitConverter]::ToUInt32($buf, 0)
    if ([long]($u -shr 3) -eq $size) { $sizePattern++ }
    $f = $u -band 7; if (-not $flags.ContainsKey($f)) { $flags[$f] = 0 }; $flags[$f]++
    if ($buf[4] -eq 0) { $zeroAt4++ }
    if ([Text.Encoding]::ASCII.GetString($buf, 5, 4) -eq 'NARC') { $narcAt5++ }
}
$rom.Dispose()
"rows            $total"
"u32 >> 3 = size $sizePattern"
"byte 4 is zero  $zeroAt4"
"NARC at 5       $narcAt5"
"low 3 bits      " + (($flags.GetEnumerator() | Sort-Object Name | ForEach-Object { "0x$($_.Name)=$($_.Value)" }) -join ' ')
