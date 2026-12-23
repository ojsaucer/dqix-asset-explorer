<#
.SYNOPSIS
Tests what the 0x74 after each 0x73 names, using the companion .amdj of the same map.

.DESCRIPTION
For every map with both an .ambl and an .amdj, the .amdj .bmdj scripts are read and
their 0x6c resources are collected: the first argument as a key and the string
argument as a name. Then every 0x74 in the .bmbl is checked three ways:
  - does it carry a string, and is that string a stored member name of the .amdj;
  - is that string one of the .bmdj 0x6c resource names;
  - is the 0x74 first integer a 0x6c resource key of the same map.
The argument shape of 0x74 is also counted, so a one-integer form and a
twenty-four-argument form are told apart.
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
        $narcText = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixNarcCensus.ps1') -Raw
        $narcMatch = [regex]::Match($narcText, "(?s)Add-Type -TypeDefinition @'\r?\n(.*?)\r?\n'@")
        if (-not $narcMatch.Success) { throw 'NARC reader source not found in the census script.' }
        Add-Type -TypeDefinition $narcMatch.Groups[1].Value
    }
} finally { Pop-Location }

$census = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixScriptOpcodeCensus.ps1') -Raw
foreach ($function in @('Read-ScriptBound', 'Try-Lz')) {
    $m = [regex]::Match($census, "(?ms)^function $function \{.*?^\}")
    if (-not $m.Success) { throw "function $function not found in the census script." }
    Invoke-Expression $m.Value
}

function Get-Script {
    param([byte[]]$Data)
    $read = Read-ScriptBound -B $Data -Label 'member'
    if (-not $read.Ok) {
        $expanded = Try-Lz $Data
        if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label 'member' }
    }
    return $read
}

$total74 = 0; $withString = 0; $strings = 0; $memberHit = 0; $nameHit = 0; $mapHit = 0
$keyHit = 0; $keyTested = 0
$mapNames = @{}
foreach ($f in (Get-ChildItem -LiteralPath (Join-Path $Root 'data\data\map') -File -Filter *.ambl)) { $mapNames[$f.BaseName] = 1 }
$shapes = @{}
$scripts = 0
$mapsWithBoth = 0
$missingCompanion = New-Object System.Collections.Generic.List[string]

foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $Root 'data\data\map') -File -Filter *.ambl)) {
    $ambl = [NarcReader]::Read([IO.File]::ReadAllBytes($file.FullName))
    if ($ambl.Error) { continue }
    $bmbls = @($ambl.Members | Where-Object { [IO.Path]::GetExtension($_.Name).ToLowerInvariant() -eq '.bmbl' })
    if ($bmbls.Count -eq 0) { continue }
    $amdjPath = Join-Path $Root ('data\data\map\' + $file.BaseName + '.amdj')
    if (-not (Test-Path -LiteralPath $amdjPath)) { $missingCompanion.Add($file.BaseName); continue }
    $amdj = [NarcReader]::Read([IO.File]::ReadAllBytes($amdjPath))
    if ($amdj.Error) { continue }
    $mapsWithBoth++
    $memberNames = @{}
    $resKeys = @{}
    $resNames = @{}
    foreach ($member in $amdj.Members) {
        if (-not $member.Name) { continue }
        $memberNames[[IO.Path]::GetFileNameWithoutExtension($member.Name)] = 1
        $memberNames[$member.Name] = 1
        if ([IO.Path]::GetExtension($member.Name).ToLowerInvariant() -ne '.bmdj') { continue }
        $read = Get-Script $member.Data
        if (-not $read.Ok) { continue }
        foreach ($ins in $read.Instructions) {
            if ($ins.Opcode -ne 0x6c) { continue }
            if ($ins.Args.Count -ge 2) {
                $key = $ins.Args[0]
                if ($key -is [int]) { $resKeys[$key] = 1 }
                if ($ins.Args[1] -is [string] -and $ins.Args[1] -ne '') { $resNames[$ins.Args[1]] = 1 }
            }
        }
    }
    foreach ($member in $bmbls) {
        $read = Get-Script $member.Data
        if (-not $read.Ok) { continue }
        $scripts++
        foreach ($ins in $read.Instructions) {
            if ($ins.Opcode -ne 0x74) { continue }
            $total74++
            $n = $ins.Args.Count
            if (-not $shapes.ContainsKey($n)) { $shapes[$n] = 0 }
            $shapes[$n]++
            $carried = $false
            foreach ($a in $ins.Args) {
                if ($a -isnot [string] -or $a -eq '') { continue }
                $carried = $true
                $strings++
                if ($memberNames.ContainsKey($a) -or $memberNames.ContainsKey([IO.Path]::GetFileNameWithoutExtension($a))) { $memberHit++ }
                if ($resNames.ContainsKey($a)) { $nameHit++ }
                if ($mapNames.ContainsKey($a)) { $mapHit++ }
            }
            if ($carried) { $withString++ }
            if ($ins.Args.Count -gt 0 -and $ins.Args[0] -is [int]) {
                $keyTested++
                if ($resKeys.ContainsKey($ins.Args[0])) { $keyHit++ }
            }
        }
    }
}

"maps with both .ambl and .amdj: {0}; .bmbl scripts read: {1}; maps without .amdj: {2}" -f $mapsWithBoth, $scripts, $missingCompanion.Count
"0x74 instructions: {0}; with at least one string: {1}" -f $total74, $withString
"string arguments: {0}; equal to an .amdj member name: {1}; equal to a .bmdj 0x6c resource name: {2}" -f $strings, $memberHit, $nameHit
"string arguments equal to a map archive base name: {0} of {1}" -f $mapHit, $strings
"0x74 first argument that is a .bmdj 0x6c resource key: {0} of {1}" -f $keyHit, $keyTested
"0x74 argument-count shapes: {0}" -f (($shapes.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')
if ($missingCompanion.Count -gt 0) { "maps without .amdj: {0}" -f (($missingCompanion | Select-Object -First 8) -join ', ') }
