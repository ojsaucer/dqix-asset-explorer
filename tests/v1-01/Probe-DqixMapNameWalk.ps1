<#
.SYNOPSIS
Walks mapname.bin with one record rule and reports whether it ends on the last byte.

.DESCRIPTION
Rule: u16 a, u16 b, u16 text length, that many Shift-JIS bytes. The walk starts at
byte 0, so the first u16 is part of the first record and nothing is skipped. The walk
must end exactly at the file length. A stop prints the offset, the values read there
and the bytes left, so a failure names its byte.
#>
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED',
    [int]$Show = 10
)
$ErrorActionPreference = 'Stop'
$path = Join-Path $Root 'data\data\bin\mapname.bin'
$b = [IO.File]::ReadAllBytes($path)
"bytes: {0}" -f $b.Length
$sjis = [Text.Encoding]::GetEncoding(932, [Text.EncoderFallback]::ExceptionFallback, [Text.DecoderFallback]::ExceptionFallback)

function U16([int]$o) { [int]$b[$o] -bor (([int]$b[$o + 1]) -shl 8) }

$offset = 0
$records = 0
$leading = @{}
$constants = @{}
$lengths = @{}
while ($offset -lt $b.Length) {
    if ($offset + 6 -gt $b.Length) { "STOP at {0}: 6 bytes needed, {1} left" -f $offset, ($b.Length - $offset); break }
    $leadingValue = U16 $offset
    $constant = U16 ($offset + 2)
    $length = U16 ($offset + 4)
    if ($length -gt 256 -or $offset + 6 + $length -gt $b.Length) {
        "STOP at {0}: a={1} b={2} length={3} needs {4} bytes, {5} left" -f $offset, $leadingValue, $constant, $length, (6 + $length), ($b.Length - $offset)
        break
    }
    try { $text = $sjis.GetString($b, $offset + 6, $length) }
    catch { "STOP at {0}: a={1} length={2} is not valid Shift-JIS" -f $offset, $leadingValue, $length; break }
    if (-not $leading.ContainsKey($leadingValue)) { $leading[$leadingValue] = 0 }
    $leading[$leadingValue]++
    if (-not $constants.ContainsKey($constant)) { $constants[$constant] = 0 }
    $constants[$constant]++
    if (-not $lengths.ContainsKey($length)) { $lengths[$length] = 0 }
    $lengths[$length]++
    if ($records -lt $Show) { "  record {0,4} at {1,5}: a={2,5} b={3,2} length={4,3} text='{5}'" -f $records, $offset, $leadingValue, $constant, $length, $text }
    $offset += 6 + $length
    $records++
}
""
"records: {0}; end offset {1}; file {2}; exact: {3}" -f $records, $offset, $b.Length, ($offset -eq $b.Length)
"second word values: {0}" -f (($constants.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')
"distinct first words: {0}; smallest {1}, largest {2}" -f $leading.Count, (($leading.Keys | Measure-Object -Minimum).Minimum), (($leading.Keys | Measure-Object -Maximum).Maximum)
"last 16 bytes: {0}" -f ([BitConverter]::ToString($b, $b.Length - 16, 16))
