<#
.SYNOPSIS
Tests whether battleaction.dat indexes the 84 members of skill\actspl.nsarc by position.

.DESCRIPTION
The test is the simplest one that could be true: member position p of actspl.nsarc
against record p of battleaction.dat. It also lists the .dat record names that are
not actspl members, and reads each .dat record payload with the script reader.

The script reader is reused from Measure-DqixScriptOpcodeCensus.ps1 by pulling its
function text out of that file, not by keeping a copy.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED')
)
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '..\..'
Push-Location $repo
try {
    . .\scripts\CompileAll2.ps1 | Out-Null
    if (-not ('DqixLzDecompressor' -as [type])) { Add-Type -Path (Join-Path $repo 'src\DqixDesktop\Containers\DqixLzDecompressor.cs') }
    if (-not ('NarcReader' -as [type])) {
        $text = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixNarcCensus.ps1') -Raw
        $match = [regex]::Match($text, "(?s)Add-Type -TypeDefinition @'\r?\n(.*?)\r?\n'@")
        if (-not $match.Success) { throw 'NARC reader source not found in the census script.' }
        Add-Type -TypeDefinition $match.Groups[1].Value
    }
} finally { Pop-Location }

$census = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixScriptOpcodeCensus.ps1') -Raw
foreach ($function in @('Read-ScriptBound', 'Try-Lz')) {
    $m = [regex]::Match($census, "(?ms)^function $function \{.*?^\}")
    if (-not $m.Success) { throw "function $function not found in the census script." }
    Invoke-Expression $m.Value
}

$actspl = [NarcReader]::Read([IO.File]::ReadAllBytes((Join-Path $Root 'data\data\skill\actspl.nsarc')))
$memberNames = @($actspl.Members | ForEach-Object { $_.Name })
$memberIndex = @{}
for ($i = 0; $i -lt $memberNames.Count; $i++) { $memberIndex[$memberNames[$i]] = $i }

$files = @('spell.dat', 'spell2.dat', 'battleaction.dat')
$dat = @{}
foreach ($name in $files) {
    $dat[$name] = [DqixGraphics]::ReadPac([IO.File]::ReadAllBytes((Join-Path $Root ('data\data\bin\' + $name))))
}
"actspl.nsarc: {0} members" -f $memberNames.Count
foreach ($name in $files) { "{0}: {1} records" -f $name, $dat[$name].Count }
""

$battle = $dat['battleaction.dat']
"position  actspl member     battleaction record  agree"
$agree = 0; $both = 0
for ($p = 0; $p -lt $memberNames.Count; $p++) {
    $left = $memberNames[$p]
    $right = if ($p -lt $battle.Count) { $battle[$p].Name } else { '-' }
    $same = ($right -eq $left)
    if ($right -ne '-') { $both++ }
    if ($same) { $agree++ }
    "{0,8}  {1,-16}  {2,-20} {3}" -f $p, $left, $right, $(if ($same) { 'yes' } else { 'no' })
}
""
"positions compared: {0}; positions where both exist: {1}; positions that agree: {2}" -f $memberNames.Count, $both, $agree
"battleaction records with no actspl member at the same position: {0}" -f ($battle.Count - $agree)
""

# Is the battleaction order ascending in the actspl index?
$indices = @()
foreach ($entry in $battle) { if ($memberIndex.ContainsKey($entry.Name)) { $indices += $memberIndex[$entry.Name] } }
$ascending = $true
for ($i = 1; $i -lt $indices.Count; $i++) { if ($indices[$i] -le $indices[$i - 1]) { $ascending = $false } }
"battleaction names that are actspl members: {0} of {1}" -f $indices.Count, $battle.Count
"those indices ascend with the record order: {0}" -f $ascending
""

"record names with no actspl member of that name:"
$unresolved = New-Object System.Collections.Generic.List[string]
foreach ($name in $files) {
    foreach ($entry in $dat[$name]) {
        if (-not $memberIndex.ContainsKey($entry.Name) -and -not $unresolved.Contains($entry.Name)) { $unresolved.Add($entry.Name) }
    }
}
"count: {0}" -f $unresolved.Count
foreach ($name in ($unresolved | Sort-Object)) { "  $name" }
""

"each .dat record payload read with the script reader (raw first, LZ on failure):"
foreach ($name in $files) {
    $ok = 0; $failed = New-Object System.Collections.Generic.List[string]
    foreach ($entry in $dat[$name]) {
        $read = Read-ScriptBound -B $entry.Data -Label $entry.Name
        if (-not $read.Ok) {
            $expanded = Try-Lz $entry.Data
            if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label $entry.Name }
        }
        if ($read.Ok) { $ok++ } else { $failed.Add($entry.Name + ': ' + $read.Why) }
    }
    "{0}: {1} of {2} payloads parse as scripts" -f $name, $ok, $dat[$name].Count
    foreach ($f in $failed) { "  REFUSED $f" }
}
