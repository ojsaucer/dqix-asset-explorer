<#
.SYNOPSIS
Writes the first mapname.bin records to a UTF-8 file so the Shift-JIS text can be read.

.DESCRIPTION
Uses the proved rule: u16 id, u16 8, u16 text length, text. Writes every record
id and text, one per line, to the path given by -Out.
#>
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED',
    [string]$Out = 'artifacts\mapname.txt',
    [int]$Limit = 20
)
$ErrorActionPreference = 'Stop'
$b = [IO.File]::ReadAllBytes((Join-Path $Root 'data\data\bin\mapname.bin'))
$sjis = [Text.Encoding]::GetEncoding(932, [Text.EncoderFallback]::ExceptionFallback, [Text.DecoderFallback]::ExceptionFallback)
$lines = New-Object System.Collections.Generic.List[string]
$offset = 0
$index = 0
while ($offset -lt $b.Length -and $index -lt $Limit) {
    $id = [int]$b[$offset] -bor (([int]$b[$offset + 1]) -shl 8)
    $length = [int]$b[$offset + 4] -bor (([int]$b[$offset + 5]) -shl 8)
    $text = $sjis.GetString($b, $offset + 6, $length)
    $lines.Add(("{0,4}  id={1,6}  offset={2,5}  '{3}'" -f $index, $id, $offset, $text))
    $offset += 6 + $length
    $index++
}
$target = [IO.Path]::Combine((Get-Location).Path, $Out)
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
[IO.File]::WriteAllLines($target, $lines, (New-Object Text.UTF8Encoding $false))
"wrote {0} records to {1}" -f $lines.Count, $target
