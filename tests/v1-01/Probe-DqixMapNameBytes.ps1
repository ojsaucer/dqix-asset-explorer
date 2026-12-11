<#
.SYNOPSIS
Dumps the first 320 bytes of mapname.bin as hex and Shift-JIS text.
#>
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'
)
$ErrorActionPreference = 'Stop'
$b = [IO.File]::ReadAllBytes((Join-Path $Root 'data\data\bin\mapname.bin'))
"bytes: {0}" -f $b.Length
$sjis = [Text.Encoding]::GetEncoding(932)
for ($i = 0; $i -lt 320; $i += 16) {
    $end = [Math]::Min($i + 15, $b.Length - 1)
    $chunk = $b[$i..$end]
    $hex = ($chunk | ForEach-Object { $_.ToString('x2') }) -join ' '
    $txt = $sjis.GetString($b, $i, $end - $i + 1) -replace '[^\x20-\x7e\u3000-\u30ff\u4e00-\u9fff]', '.'
    "{0,5}  {1,-47}  {2}" -f $i, $hex, $txt
}
