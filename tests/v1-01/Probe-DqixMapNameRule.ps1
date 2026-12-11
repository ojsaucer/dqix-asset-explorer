<#
.SYNOPSIS
Tries the simplest record rule for mapname.bin and reports how far it walks.

.DESCRIPTION
Rule tried: u16 count at 0, then per record a u16 id, a u16 text length, and that
many Shift-JIS bytes. The walk stops at the first record whose length runs past
the file or whose text is not valid Shift-JIS. Every stop is printed with its
offset, so the rule is either shown to fit or shown to fail at a byte.
#>
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'
)
$ErrorActionPreference = 'Stop'
$path = Join-Path $Root 'data\data\bin\mapname.bin'
$b = [IO.File]::ReadAllBytes($path)
"mapname.bin bytes: {0}" -f $b.Length
"sha256: {0}" -f (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
"first word: {0}" -f ([int]$b[0] -bor (([int]$b[1]) -shl 8))
""

$sjis = [Text.Encoding]::GetEncoding(932, [Text.EncoderFallback]::ExceptionFallback, [Text.DecoderFallback]::ExceptionFallback)
$offset = 2
$count = 0
while ($offset + 4 -le $b.Length) {
    $id = [int]$b[$offset] -bor (([int]$b[$offset + 1]) -shl 8)
    $length = [int]$b[$offset + 2] -bor (([int]$b[$offset + 3]) -shl 8)
    if ($length -eq 0 -or $length -gt 64 -or $offset + 4 + $length -gt $b.Length) {
        "stop at {0}: id={1} length={2} does not fit (file {3})" -f $offset, $id, $length, $b.Length
        break
    }
    try { $text = $sjis.GetString($b, $offset + 4, $length) }
    catch { "stop at {0}: id={1} length={2} is not valid Shift-JIS" -f $offset, $id, $length; break }
    $count++
    if ($count -le 8) { "  record {0} at {1}: id={2} length={3} text='{4}'" -f ($count - 1), $offset, $id, $length, $text }
    $offset += 4 + $length
}
""
"records read: {0}, stopped at {1} of {2}" -f $count, $offset, $b.Length
"bytes left: {0}" -f ($b.Length - $offset)
