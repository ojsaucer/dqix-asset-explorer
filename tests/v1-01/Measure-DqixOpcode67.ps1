<#
.SYNOPSIS
Measures opcode 0x67: its argument shapes, and the network strings it carries.

.DESCRIPTION
Reads the same corpus as the opcode census. For 0x67 it records the argument
counts, the position of each argument kind, the full tuples, and classifies every
string argument:
  - a dotted IPv4 address, with each octet at most 255;
  - a 12-hex-digit MAC address, with or without separators;
  - a 32-hex-digit identifier (16 bytes);
  - anything else.
It then counts the same three patterns in every other opcode, so a pattern that is
unique to 0x67 is shown as unique. The distinct addresses, identifiers, host names
and ports are printed with their counts, and so is the list of scripts that hold
0x67.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data'),
    [int]$Show = 12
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

function Test-IPv4 {
    param([string]$Text)
    if ($Text -notmatch '^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$') { return $false }
    foreach ($part in $Matches[1..4]) { if ([int]$part -gt 255) { return $false } }
    return $true
}
function Test-Mac12 {
    param([string]$Text)
    return ($Text -match '^[0-9A-Fa-f]{12}$') -or ($Text -match '^([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}$')
}
function Test-Hex32 {
    param([string]$Text)
    return $Text -match '^[0-9A-Fa-f]{32}$'
}

$rows = New-Object System.Collections.Generic.List[object]
$ipRows = New-Object System.Collections.Generic.List[object]
$ipByOpcode = @{}; $macByOpcode = @{}; $hexByOpcode = @{}
$argc = @{}
$posKind = @{}
$ipValues = @{}; $macValues = @{}; $hexValues = @{}; $otherStrings = @{}
$portValues = @{}
$scriptsWith = @{}
$total = 0; $withIp = 0; $withMac = 0; $withHex = 0; $withBoth = 0; $neither = 0
$instrWithString = 0

function Add-Opcode67 {
    param([byte[]]$Bytes, [string]$Label, [string]$Family)
    $read = Read-ScriptBound -B $Bytes -Label $Label
    if (-not $read.Ok) {
        $expanded = Try-Lz $Bytes
        if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label $Label }
    }
    if (-not $read.Ok) { return }
    foreach ($ins in $read.Instructions) {
        $op = '0x' + $ins.Opcode.ToString('x2')
        foreach ($a in $ins.Args) {
            if ($a -isnot [string] -or $a -eq '') { continue }
            if (Test-IPv4 $a) { $ipByOpcode[$op] = 1 + [int]$ipByOpcode[$op] }
            elseif (Test-Mac12 $a) { $macByOpcode[$op] = 1 + [int]$macByOpcode[$op] }
            elseif (Test-Hex32 $a) { $hexByOpcode[$op] = 1 + [int]$hexByOpcode[$op] }
        }
        if ($ins.Opcode -ne 0x67) { continue }
        $script:total++
        $thisIp = $false; $thisMac = $false; $thisHex = $false; $hasString = $false
        $n = $ins.Args.Count
        if (-not $argc.ContainsKey($n)) { $argc[$n] = 0 }
        $argc[$n]++
        for ($i = 0; $i -lt $n; $i++) {
            $a = $ins.Args[$i]
            $kind = 'int'
            if ($a -is [float]) { $kind = 'float' }
            elseif ($a -is [string]) {
                $hasString = $true
                $kind = 'string'
                if ($a -eq '') { $kind = 'empty' }
                elseif (Test-IPv4 $a) { $kind = 'ipv4'; $thisIp = $true; $ipValues[$a] = 1 + [int]$ipValues[$a] }
                elseif (Test-Mac12 $a) { $kind = 'mac'; $thisMac = $true; $macValues[$a] = 1 + [int]$macValues[$a] }
                elseif (Test-Hex32 $a) { $kind = 'hex32'; $thisHex = $true; $hexValues[$a] = 1 + [int]$hexValues[$a] }
                else { $otherStrings[$a] = 1 + [int]$otherStrings[$a] }
            }
            if (-not $posKind.ContainsKey($i)) { $posKind[$i] = @{} }
            $posKind[$i][$kind] = 1 + [int]$posKind[$i][$kind]
        }
        if ($thisIp) { $script:withIp++; $ipRows.Add([pscustomobject]@{ Label = $Label; Args = ($ins.Args -join ', ') }) }
        if ($thisMac) { $script:withMac++ }
        if ($thisHex) { $script:withHex++ }
        if ($thisIp -and ($thisMac -or $thisHex)) { $script:withBoth++ }
        if (-not $thisIp -and -not $thisMac -and -not $thisHex) { $script:neither++ }
        if ($hasString) { $script:instrWithString++ }
        $scriptsWith[$Label] = 1 + [int]$scriptsWith[$Label]
        # A port candidate: an integer in the 1024..65535 range next to an address.
        if ($thisIp) {
            foreach ($a in $ins.Args) {
                if ($a -is [int] -and $a -ge 1024 -and $a -le 65535) { $portValues[$a] = 1 + [int]$portValues[$a] }
            }
        }
        $parts = New-Object System.Collections.ArrayList
        foreach ($a in $ins.Args) { [void]$parts.Add([string]$a) }
        $rows.Add([pscustomobject]@{ Label = $Label; Family = $Family; Args = ($parts -join ', ') })
    }
}

foreach ($file in Get-ChildItem $Root -Recurse -File) {
    $ext = $file.Extension.ToLowerInvariant()
    if ($ext -notin @('.bin', '.dat', '.bmdj', '.bmbl', '.bedl')) { continue }
    if ($file.Length -lt 16 -or $file.Length -gt 16777216) { continue }
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    $label = $file.FullName.Substring($Root.Length)
    if ($ext -eq '.dat') {
        $entries = $null
        try { $entries = [DqixGraphics]::ReadPac($bytes) } catch { $entries = $null }
        if ($null -ne $entries -and $entries.Count -gt 0) {
            foreach ($entry in $entries) { Add-Opcode67 -Bytes $entry.Data -Label $label -Family 'dat' }
            continue
        }
    }
    Add-Opcode67 -Bytes $bytes -Label $label -Family 'bin'
}
foreach ($archive in (Get-ChildItem $Root -Recurse -File -Include '*.amdj', '*.ambl', '*.npc')) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($archive.FullName))
    if ($narc.Error) { continue }
    foreach ($member in $narc.Members) {
        if (-not $member.Name) { continue }
        $ext = [IO.Path]::GetExtension($member.Name).ToLowerInvariant()
        if ($ext -notin @('.bmdj', '.bmbl', '.bin', '.bedl', '.dat')) { continue }
        $family = if ($ext -eq '.dat') { 'dat member' } elseif ($ext -eq '.bmbl') { 'bmbl' } elseif ($ext -eq '.bmdj') { 'bmdj' } else { 'archive member' }
        Add-Opcode67 -Bytes $member.Data -Label $member.Name -Family $family
    }
}

"0x67 instructions: {0} in {1} scripts" -f $total, $scriptsWith.Count
"with a string argument: {0}" -f $instrWithString
"with a dotted IPv4 address: {0}" -f $withIp
"with a 12-digit MAC address: {0}" -f $withMac
"with a 32-digit (16-byte) identifier: {0}" -f $withHex
"with an address and an identifier: {0}" -f $withBoth
"with none of the three: {0}" -f $neither
"argument counts: {0}" -f (($argc.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')

""
"argument kind by position (0 is the first argument):"
foreach ($i in ($posKind.Keys | Sort-Object)) {
    $parts = $posKind[$i].GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }
    "  argument {0}: {1}" -f $i, ($parts -join ', ')
}

""
"rows that carry a dotted address, by file:"
foreach ($r in $ipRows) { "  {0}: ({1})" -f $r.Label, $r.Args }
""
"distinct dotted addresses: {0}" -f $ipValues.Count
$ipValues.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "  {0}x  {1}" -f $_.Value, $_.Key }
"distinct 32-digit identifiers: {0}" -f $hexValues.Count
$hexValues.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "  {0}x  {1}" -f $_.Value, $_.Key }
"distinct 12-digit MAC addresses: {0}" -f $macValues.Count
$macValues.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 5 | ForEach-Object { "  {0}x  {1}" -f $_.Value, $_.Key }
"non-address strings (top {0}):" -f $Show
$otherStrings.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First $Show | ForEach-Object { "  {0}x  '{1}'" -f $_.Value, $_.Key }
"integers of 1024..65535 in a 0x67 that has an address (port candidates): {0}" -f $portValues.Count
$portValues.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 6 | ForEach-Object { "  {0}x  {1}" -f $_.Value, $_.Key }

""
"scripts with 0x67:"
$scriptsWith.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 20 | ForEach-Object { "  {0,4}x  {1}" -f $_.Value, $_.Key }

""
"the same strings in every other opcode:"
"  dotted addresses by opcode: {0}" -f (($ipByOpcode.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ')
"  MAC addresses by opcode: {0}" -f (($macByOpcode.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ')
"  32-digit identifiers by opcode: {0}" -f (($hexByOpcode.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ')

""
"full tuples (first {0}):" -f $Show
$seen = @{}
foreach ($row in $rows) {
    if ($seen.ContainsKey($row.Args)) { continue }
    $seen[$row.Args] = 1
    "  [{0}] {1}" -f $row.Family, $row.Args
    if ($seen.Count -ge $Show) { break }
}
