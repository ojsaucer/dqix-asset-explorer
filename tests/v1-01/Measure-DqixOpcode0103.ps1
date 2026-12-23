<#
.SYNOPSIS
Measures the arguments of opcode 0x01 and 0x03 across the corpus.

.DESCRIPTION
Reads the same 1,806 scripts as the opcode census. For 0x01 and 0x03 it records:
  - the argument-count distribution,
  - the instruction position in the script (first, last, other),
  - the top full argument tuples,
  - for integer arguments, the range and distinct count,
  - for string arguments, the distinct strings, how many end in a known file
    extension, and how many equal a stored member name of a map archive.
A resource name index is built from the .ambl/.amdj member names (base name,
without extension) and the .dat record names, so a name hit means the string
names a real member of this ROM.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data')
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

# Resource name index: base names of map archive members and .dat record names.
$resourceNames = @{}
$extKinds = @('.bmbl', '.bmdj', '.dat', '.nsbtx', '.nsbmd', '.nsbca', '.nsbta', '.nsbma', '.nsbtp', '.bin', '.bact', '.ncer', '.nanr')
foreach ($archive in (Get-ChildItem -LiteralPath (Join-Path $Root 'map') -File -Include '*.ambl', '*.amdj')) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($archive.FullName))
    if ($narc.Error) { continue }
    foreach ($member in $narc.Members) {
        if (-not $member.Name) { continue }
        $resourceNames[[IO.Path]::GetFileNameWithoutExtension($member.Name)] = $true
        $resourceNames[$member.Name] = $true
    }
}
"resource names in map archives: {0}" -f $resourceNames.Count

# Sprite and character base names: the short codes 0x03 carries look like n079a and s156.
$sprNames = @{}
foreach ($dir in @('ani', 'chara', 'chara_sub')) {
    $path = Join-Path $Root $dir
    if (-not (Test-Path $path)) { continue }
    foreach ($f in (Get-ChildItem -LiteralPath $path -File -Recurse)) { $sprNames[$f.BaseName] = 1 }
}
"sprite and character base names: {0}" -f $sprNames.Count

$stats = @{}
foreach ($op in @('0x01', '0x03')) {
    $stats[$op] = @{
        Instr = 0; Scripts = 0
        Argc = @{}
        Pos = @{ First = 0; Last = 0; Other = 0 }
        Tuples = @{}
        Ints = New-Object System.Collections.Generic.List[int]
        Strings = @{}
        ExtHits = 0; NameHits = 0; SprHits = 0; StringArgs = 0
        Examples = New-Object System.Collections.Generic.List[string]
        Families = @{}
    }
}

function Add-Opcode {
    param([byte[]]$Bytes, [string]$Label, [string]$Family)
    $read = Read-ScriptBound -B $Bytes -Label $Label
    if (-not $read.Ok) {
        $expanded = Try-Lz $Bytes
        if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label $Label }
    }
    if (-not $read.Ok) { return }
    $list = $read.Instructions
    $seen = @{}
    for ($i = 0; $i -lt $list.Count; $i++) {
        $ins = $list[$i]
        if ($ins.Opcode -ne 0x01 -and $ins.Opcode -ne 0x03) { continue }
        $s = $stats['0x' + $ins.Opcode.ToString('x2')]
        $s.Instr++
        $s.Families[$Family] = 1
        if (-not $seen.ContainsKey($ins.Opcode)) { $seen[$ins.Opcode] = $true; $s.Scripts++ }
        $n = $ins.Args.Count
        if (-not $s.Argc.ContainsKey($n)) { $s.Argc[$n] = 0 }
        $s.Argc[$n]++
        if ($i -eq 0) { $s.Pos.First++ } elseif ($i -eq $list.Count - 1) { $s.Pos.Last++ } else { $s.Pos.Other++ }
        $parts = New-Object System.Collections.ArrayList
        foreach ($a in $ins.Args) { [void]$parts.Add([string]$a) }
        $tuple = $parts -join ', '
        if (-not $s.Tuples.ContainsKey($tuple)) { $s.Tuples[$tuple] = 0 }
        $s.Tuples[$tuple]++
        foreach ($a in $ins.Args) {
            if ($a -is [int]) { $s.Ints.Add($a) }
            elseif ($a -is [string] -and $a -ne '') {
                $s.Strings[$a] = 1
                $s.StringArgs++
                foreach ($ext in $extKinds) { if ($a.EndsWith($ext, [StringComparison]::OrdinalIgnoreCase)) { $s.ExtHits++; break } }
                if ($resourceNames.ContainsKey($a) -or $resourceNames.ContainsKey([IO.Path]::GetFileNameWithoutExtension($a))) { $s.NameHits++ }
                if ($sprNames.ContainsKey($a)) { $s.SprHits++ }
            }
        }
        if ($s.Examples.Count -lt 6) { $s.Examples.Add(('{0} [{1}] ({2})' -f $Label, $Family, $tuple)) }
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
            foreach ($entry in $entries) { Add-Opcode -Bytes $entry.Data -Label $label -Family 'dat' }
            continue
        }
    }
    Add-Opcode -Bytes $bytes -Label $label -Family 'bin'
}
foreach ($archive in (Get-ChildItem $Root -Recurse -File -Include '*.amdj', '*.ambl', '*.npc')) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($archive.FullName))
    if ($narc.Error) { continue }
    foreach ($member in $narc.Members) {
        if (-not $member.Name) { continue }
        $ext = [IO.Path]::GetExtension($member.Name).ToLowerInvariant()
        if ($ext -notin @('.bmdj', '.bmbl', '.bin', '.bedl')) { continue }
        $family = if ($ext -eq '.bmbl') { 'bmbl' } elseif ($ext -eq '.bmdj') { 'bmdj' } else { 'archive member' }
        Add-Opcode -Bytes $member.Data -Label $member.Name -Family $family
    }
}

foreach ($op in @('0x01', '0x03')) {
    $s = $stats[$op]
    $name = $op
    ""
    "=== {0}: {1} instructions in {2} scripts; families {3}" -f $name, $s.Instr, $s.Scripts, (($s.Families.Keys | Sort-Object) -join ', ')
    "argument counts: {0}" -f (($s.Argc.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')
    "position: first {0}, last {1}, other {2}" -f $s.Pos.First, $s.Pos.Last, $s.Pos.Other
    if ($s.Ints.Count -gt 0) {
        $min = ($s.Ints | Measure-Object -Minimum).Minimum
        $max = ($s.Ints | Measure-Object -Maximum).Maximum
        "integer arguments: {0}; range {1}..{2}; distinct {3}" -f $s.Ints.Count, $min, $max, (@($s.Ints | Sort-Object -Unique).Count)
    }
    if ($s.Strings.Count -gt 0) {
        "string arguments: {0} total, {1} distinct; with a known extension {2}; equal to a map member name {3}; equal to a sprite or chara name {4}" -f $s.StringArgs, $s.Strings.Count, $s.ExtHits, $s.NameHits, $s.SprHits
        "top strings: {0}" -f (($s.Strings.Keys | Select-Object -First 12) -join ' | ')
    }
    "top tuples:"
    $s.Tuples.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 8 | ForEach-Object {
        "  {0,6}x  ({1})" -f $_.Value, $_.Key
    }
    "examples (first met):"
    foreach ($e in $s.Examples) { "  $e" }
}
