<#
.SYNOPSIS
Looks for the record shape of battleaction.dat and compares it with actspl.nsarc.

.DESCRIPTION
Prints the first bytes, then every readable .bact name with the bytes in front
of it, then the distance between neighbouring names. Loads the 84 members of
skill\actspl.nsarc so the two orders can be compared.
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
"battleaction.dat bytes: {0}" -f $dat.Length
"sha256: {0}" -f (Get-FileHash -LiteralPath (Join-Path $Root 'data\data\bin\battleaction.dat') -Algorithm SHA256).Hash.ToLowerInvariant()

""
"first 288 bytes:"
for ($i = 0; $i -lt 288; $i += 16) {
    $chunk = $dat[$i..([Math]::Min($i + 15, $dat.Length - 1))]
    $hex = ($chunk | ForEach-Object { $_.ToString('x2') }) -join ' '
    $txt = ($chunk | ForEach-Object { if ($_ -ge 32 -and $_ -lt 127) { [char]$_ } else { '.' } }) -join ''
    "{0,6}  {1,-47}  {2}" -f $i, $hex, $txt
}

""
"readable .bact names with the 12 bytes in front:"
$text = [Text.Encoding]::ASCII.GetString($dat)
$matches = [regex]::Matches($text, '[A-Za-z0-9_]{1,16}\.bact')
$previous = -1
foreach ($m in $matches) {
    $at = $m.Index
    $before = if ($at -ge 12) { (($dat[($at - 12)..($at - 1)]) | ForEach-Object { $_.ToString('x2') }) -join ' ' } else { '(start)' }
    $gap = if ($previous -ge 0) { $at - $previous } else { 0 }
    "{0,6}  gap {1,4}  {2,-38}  {3}" -f $at, $gap, $before, $m.Value
    $previous = $at
}
"names found: {0} (regex hits), distinct {1}" -f $matches.Count, (@($matches | ForEach-Object { $_.Value } | Sort-Object -Unique).Count)

""
"actspl.nsarc members:"
$arc = [NarcReader]::Read([IO.File]::ReadAllBytes((Join-Path $Root 'data\data\skill\actspl.nsarc')))
"{0} members" -f $arc.Members.Count
$i = 0
foreach ($member in $arc.Members) { "{0,3}  {1}  {2}" -f $i, $member.Name, $member.Data.Length; $i++ }
