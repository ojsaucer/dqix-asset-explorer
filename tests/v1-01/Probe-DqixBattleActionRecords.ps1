<#
.SYNOPSIS
Prints full battleaction.dat records and maps their names to actspl member indices.
#>
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'
)
$ErrorActionPreference = 'Stop'

if (-not ('NarcReader' -as [type])) {
    $text = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixNarcCensus.ps1') -Raw
    $match = [regex]::Match($text, "(?s)Add-Type -TypeDefinition @'\r?\n(.*?)\r?\n'@")
    if (-not $match.Success) { throw 'NARC reader source not found in the census script.' }
    Add-Type -TypeDefinition $match.Groups[1].Value
}

$dat = [IO.File]::ReadAllBytes((Join-Path $Root 'data\data\bin\battleaction.dat'))
$arc = [NarcReader]::Read([IO.File]::ReadAllBytes((Join-Path $Root 'data\data\skill\actspl.nsarc')))

$memberIndex = @{}
$names = New-Object System.Collections.Generic.List[string]
$i = 0
foreach ($member in $arc.Members) { $memberIndex[$member.Name] = $i; $names.Add($member.Name); $i++ }

function Dump([int]$from, [int]$to) {
    for ($i = $from; $i -lt $to; $i += 16) {
        $end = [Math]::Min($i + 15, $to - 1)
        $chunk = $dat[$i..$end]
        $hex = ($chunk | ForEach-Object { $_.ToString('x2') }) -join ' '
        $txt = ($chunk | ForEach-Object { if ($_ -ge 32 -and $_ -lt 127) { [char]$_ } else { '.' } }) -join ''
        "{0,6}  {1,-47}  {2}" -f $i, $hex, $txt
    }
}

"record 1, bytes 288..544:"
Dump 288 544
""
"record 2, bytes 544..800:"
Dump 544 800
""

$starts = @()
$text = [Text.Encoding]::ASCII.GetString($dat)
foreach ($m in [regex]::Matches($text, '[A-Za-z0-9_]{1,16}\.bact')) {
    if (($m.Index % 16) -eq 0 -and ($m.Index -eq 0 -or $dat[$m.Index - 1] -eq 0)) { $starts += $m.Index }
}
"16-aligned, NUL-preceded .bact names: {0}" -f $starts.Count
""
"member position  name        actspl index  gap from previous"
$previous = 0
foreach ($at in $starts) {
    $nul = $at
    while ($dat[$nul] -ne 0) { $nul++ }
    $name = [Text.Encoding]::ASCII.GetString($dat, $at, $nul - $at)
    $idx = if ($memberIndex.ContainsKey($name)) { [string]$memberIndex[$name] } else { 'MISS' }
    "{0,8}        {1,-12}  {2,12}  {3,8}" -f ($starts.IndexOf($at)), $name, $idx, ($at - $previous)
    $previous = $at
}
""
"records: {0}  file bytes: {1}  last record at {2}" -f $starts.Count, $dat.Length, $starts[$starts.Count - 1]
""
"tail 256 bytes:"
Dump ($dat.Length - 256) $dat.Length
