<#
.SYNOPSIS
Tests whether 0x74 is the other half of the 0x73 placement pair in .bmbl.

.DESCRIPTION
For each .bmbl member in map\*.ambl the script is read and the 0x73 and 0x74
instructions are collected with their positions and arguments. The probe counts:
  - scripts with 0x73, with 0x74, and with both;
  - scripts where the two counts are equal;
  - how often a 0x73 is immediately followed by a 0x74;
  - how often the 0x74 first argument equals the paired 0x73 first argument;
  - how often the 0x74 first argument equals the 0-based placement index;
  - the argument-count distribution of both opcodes and the 0x74 value spread.
Two members are printed in full, with 0x73 and 0x74 side by side.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'),
    [int]$Show = 2,
    [string]$ShowMap = ''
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

$scripts73 = 0; $scripts74 = 0; $scriptsBoth = 0
$equalCounts = 0; $countTested = 0
$pairs = 0; $adjacent = 0; $sameArg = 0; $indexArg = 0
$argc73 = @{}; $argc74 = @{}
$values74 = @{}
$examples = New-Object System.Collections.Generic.List[object]

foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $Root 'data\data\map') -File -Filter *.ambl)) {
    if ($ShowMap -ne '' -and $file.BaseName -ne $ShowMap) { continue }
    $archive = [NarcReader]::Read([IO.File]::ReadAllBytes($file.FullName))
    if ($archive.Error) { continue }
    foreach ($member in $archive.Members) {
        if ([IO.Path]::GetExtension($member.Name).ToLowerInvariant() -ne '.bmbl') { continue }
        $read = Get-Script $member.Data
        if (-not $read.Ok) { continue }
        $list = $read.Instructions
        $i73 = @(); $i74 = @()
        for ($i = 0; $i -lt $list.Count; $i++) {
            if ($list[$i].Opcode -eq 0x73) { $i73 += $i } elseif ($list[$i].Opcode -eq 0x74) { $i74 += $i }
        }
        if ($i73.Count -gt 0) { $scripts73++ }
        if ($i74.Count -gt 0) { $scripts74++ }
        if ($i73.Count -gt 0 -and $i74.Count -gt 0) { $scriptsBoth++ }
        if ($i73.Count -gt 0 -or $i74.Count -gt 0) {
            $countTested++
            if ($i73.Count -eq $i74.Count) { $equalCounts++ }
        }
        for ($k = 0; $k -lt $i73.Count; $k++) {
            $at = $i73[$k]
            $pairs++
            if ($at + 1 -lt $list.Count -and $list[$at + 1].Opcode -eq 0x74) {
                $adjacent++
                $a = $list[$at].Args[0]
                $v = $list[$at + 1].Args[0]
                if ($a -is [int] -and $v -is [int] -and $a -eq $v) { $sameArg++ }
                if ($v -is [int] -and $v -eq $k) { $indexArg++ }
            }
        }
        foreach ($at in $i73) {
            $n = $list[$at].Args.Count
            if (-not $argc73.ContainsKey($n)) { $argc73[$n] = 0 }
            $argc73[$n]++
        }
        foreach ($at in $i74) {
            $n = $list[$at].Args.Count
            if (-not $argc74.ContainsKey($n)) { $argc74[$n] = 0 }
            $argc74[$n]++
            $v = $list[$at].Args[0]
            if ($v -is [int]) {
                if (-not $values74.ContainsKey($v)) { $values74[$v] = 0 }
                $values74[$v]++
            }
        }
        if ($examples.Count -lt $Show -and $i73.Count -ge 2 -and $i74.Count -ge 2) {
            $examples.Add([pscustomobject]@{ Map = $file.BaseName; Member = $member.Name; List = $list })
        }
    }
}

"scripts with 0x73: {0}; with 0x74: {1}; with both: {2}; tested: {3}" -f $scripts73, $scripts74, $scriptsBoth, $countTested
"scripts where the two counts are equal: {0} of {1}" -f $equalCounts, $countTested
"0x73 instructions: {0}; immediately followed by 0x74: {1}" -f $pairs, $adjacent
"  paired 0x74 first argument equals the 0x73 first argument: {0} of {1}" -f $sameArg, $adjacent
"  paired 0x74 first argument equals the 0-based placement index: {0} of {1}" -f $indexArg, $adjacent
"0x73 argument counts: {0}" -f (($argc73.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')
"0x74 argument counts: {0}" -f (($argc74.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')
"0x74 first argument values (top 12): {0}" -f (($values74.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 12 | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')

foreach ($example in $examples) {
    ""
    "member {0}/{1}: {2} instructions" -f $example.Map, $example.Member, $example.List.Count
    for ($i = 0; $i -lt $example.List.Count; $i++) {
        $ins = $example.List[$i]
        $op = '0x' + $ins.Opcode.ToString('x2')
        if ($ins.Opcode -ne 0x73 -and $ins.Opcode -ne 0x74) { continue }
        $parts = New-Object System.Collections.ArrayList
        foreach ($a in $ins.Args) { [void]$parts.Add([string]$a) }
        "  {0,3}  {1}  ({2})" -f $i, $op, ($parts -join ', ')
    }
}
