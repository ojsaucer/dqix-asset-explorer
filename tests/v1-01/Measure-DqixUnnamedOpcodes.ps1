<#
.SYNOPSIS
Groups every unnamed opcode by frequency and argument shape, and resolves its strings.

.DESCRIPTION
Reads the same 2,463 scripts as the opcode census. An opcode is unnamed when it is
not in the coverage name table. For each unnamed opcode the script prints:
  - instructions, scripts and file families;
  - argument counts and type signatures (i is integer, f is float, s is string);
  - the instruction position: first, last, other;
  - string count, distinct strings, and how many resolve to a stored file, by
    exact relative path and by base name with and without extension;
  - the top whole argument tuples and the top strings, with the family of each.
A file index of every file under the data root gives the resolution test. A string
resolves when its path, with / separators and in lower case, is a stored relative
path; a base name resolves when a stored file has that name with any extension,
and a base name without extension resolves the same way. The script also runs
four narrow tests used to name a group:
  - 0x01: how often it is the first instruction, and how often it is not;
  - 0x03: string resolution by family, and the strings that resolve to no file;
  - 0x12: exact path resolution and extension counts;
  - 0x05: argument types, float range and integer count.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data'),
    [int]$Show = 8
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

$named = @{
    '0x6c' = 1; '0x73' = 1; '0x67' = 1; '0x65' = 1; '0x6f' = 1; '0x70' = 1; '0x6a' = 1; '0x6e' = 1
    '0x66' = 1; '0x64' = 1; '0x68' = 1; '0x6b' = 1; '0x6d' = 1; '0x71' = 1; '0x7b' = 1; '0x72' = 1
}

# File index: relative path, file name, and base name without extension, all lower case.
$pathIndex = @{}; $baseIndex = @{}; $stemIndex = @{}
foreach ($f in (Get-ChildItem -LiteralPath $Root -Recurse -File)) {
    if ($f.FullName.Length -le $Root.Length) { continue }
    $rel = $f.FullName.Substring($Root.Length).TrimStart([char[]]"\/").Replace('\', '/').ToLowerInvariant()
    $pathIndex[$rel] = 1
    $baseIndex[$f.Name.ToLowerInvariant()] = 1
    $stemIndex[$f.BaseName.ToLowerInvariant()] = 1
}
$mapNames = @{}
$mapDir = Join-Path $Root 'map'
if (Test-Path -LiteralPath $mapDir) {
    foreach ($f in (Get-ChildItem -LiteralPath $mapDir -File -Filter *.ambl)) { $mapNames[$f.BaseName] = 1 }
}

$stats = @{}
$scriptsRead = 0; $refusals = 0; $total = 0

function Get-Stats {
    param([string]$Key)
    if (-not $script:stats.ContainsKey($Key)) {
        $script:stats[$Key] = [pscustomobject]@{
            Key = $Key; Instr = 0; Scripts = 0
            Argc = @{}; Sig = @{}
            First = 0; Last = 0; Other = 0
            Strings = 0; DistinctStrings = @{}
            Ext = 0; PathHit = 0; BaseHit = 0; StemHit = 0; MapHit = 0; Chr = 0
            Floats = New-Object System.Collections.Generic.List[double]
            Ints = 0
            FamInstr = @{}; FamStrings = @{}; FamStem = @{}; FamMiss = @{}
            Tuples = @{}; StringCounts = @{}
        }
    }
    return $script:stats[$Key]
}

function Add-Script {
    param([byte[]]$Bytes, [string]$Label, [string]$Family)
    $read = Read-ScriptBound -B $Bytes -Label $Label
    if (-not $read.Ok) {
        $expanded = Try-Lz $Bytes
        if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label $Label }
    }
    if (-not $read.Ok) { $script:refusals++; return }
    $script:scriptsRead++
    $list = $read.Instructions
    $seen = @{}
    for ($i = 0; $i -lt $list.Count; $i++) {
        $ins = $list[$i]
        $key = '0x' + $ins.Opcode.ToString('x2')
        $script:total++
        if ($named.ContainsKey($key)) { continue }
        $s = Get-Stats $key
        $s.Instr++
        if (-not $s.FamInstr.ContainsKey($Family)) { $s.FamInstr[$Family] = 0 }
        $s.FamInstr[$Family]++
        if (-not $seen.ContainsKey($key)) { $seen[$key] = 1; $s.Scripts++ }
        if ($i -eq 0) { $s.First++ } elseif ($i -eq $list.Count - 1) { $s.Last++ } else { $s.Other++ }
        $n = $ins.Args.Count
        if (-not $s.Argc.ContainsKey($n)) { $s.Argc[$n] = 0 }
        $s.Argc[$n]++
        $sig = ''
        foreach ($a in $ins.Args) {
            if ($a -is [float]) { $sig += 'f'; $s.Floats.Add([double]$a) }
            elseif ($a -is [string]) { $sig += 's' } else { $sig += 'i'; $s.Ints++ }
        }
        if (-not $s.Sig.ContainsKey($sig)) { $s.Sig[$sig] = 0 }
        $s.Sig[$sig]++
        $parts = New-Object System.Collections.ArrayList
        foreach ($a in $ins.Args) { [void]$parts.Add([string]$a) }
        $tuple = $parts -join ', '
        if (-not $s.Tuples.ContainsKey($tuple)) { $s.Tuples[$tuple] = 0 }
        $s.Tuples[$tuple]++
        foreach ($a in $ins.Args) {
            if ($a -isnot [string] -or $a -eq '') { continue }
            $s.Strings++
            if (-not $s.DistinctStrings.ContainsKey($a)) { $s.DistinctStrings[$a] = 0 }
            $s.DistinctStrings[$a]++
            if (-not $s.StringCounts.ContainsKey($a)) { $s.StringCounts[$a] = 0 }
            $s.StringCounts[$a]++
            if (-not $s.FamStrings.ContainsKey($Family)) { $s.FamStrings[$Family] = 0 }
            $s.FamStrings[$Family]++
            $norm = $a.Replace('\', '/').TrimStart([char[]]"\/").ToLowerInvariant()
            if ($norm -match '\.[a-z0-9]{2,5}$') { $s.Ext++ }
            if ($norm.EndsWith('.chr')) { $s.Chr++ }
            if ($pathIndex.ContainsKey($norm)) { $s.PathHit++ }
            $leaf = ($norm -split '/')[-1]
            if ($baseIndex.ContainsKey($leaf)) { $s.BaseHit++ }
            $stem = $leaf -replace '\.[^.]*$', ''
            $hit = $stemIndex.ContainsKey($stem)
            if ($hit) {
                $s.StemHit++
                if (-not $s.FamStem.ContainsKey($Family)) { $s.FamStem[$Family] = 0 }
                $s.FamStem[$Family]++
            } else {
                if (-not $s.FamMiss.ContainsKey($Family)) { $s.FamMiss[$Family] = 0 }
                $s.FamMiss[$Family]++
            }
            if ($mapNames.ContainsKey($a)) { $s.MapHit++ }
        }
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
            foreach ($entry in $entries) { Add-Script -Bytes $entry.Data -Label $label -Family 'dat' }
            continue
        }
    }
    Add-Script -Bytes $bytes -Label $label -Family 'bin'
}
foreach ($archive in (Get-ChildItem $Root -Recurse -File -Include '*.amdj', '*.ambl', '*.npc')) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($archive.FullName))
    if ($narc.Error) { continue }
    foreach ($member in $narc.Members) {
        if (-not $member.Name) { continue }
        $ext = [IO.Path]::GetExtension($member.Name).ToLowerInvariant()
        if ($ext -notin @('.bmdj', '.bmbl', '.bin', '.bedl', '.dat')) { continue }
        $family = if ($ext -eq '.bmbl') { 'bmbl' } elseif ($ext -eq '.bmdj') { 'bmdj' } elseif ($ext -eq '.dat') { 'dat member' } else { 'archive member' }
        Add-Script -Bytes $member.Data -Label $member.Name -Family $family
    }
}

"files in the index: {0}; scripts read: {1}; refused: {2}; instructions: {3}" -f $pathIndex.Count, $scriptsRead, $refusals, $total
""
"unnamed opcodes, by instruction count:"
$rows = $stats.Values | Sort-Object Instr -Descending
foreach ($s in $rows) {
    "  {0} {1,6} instructions {2,4} scripts  first {3} last {4} other {5}" -f $s.Key, $s.Instr, $s.Scripts, $s.First, $s.Last, $s.Other
    "    families: {0}" -f (($s.FamInstr.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ')
    "    arg counts: {0}" -f (($s.Argc.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 6 | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')
    "    signatures: {0}" -f (($s.Sig.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 4 | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')
    "    strings: {0} total, {1} distinct; with extension {2}; exact path {3}; file name {4}; base name {5}; map name {6}" -f $s.Strings, $s.DistinctStrings.Count, $s.Ext, $s.PathHit, $s.BaseHit, $s.StemHit, $s.MapHit
    "    top tuples:" -f 0
    $s.Tuples.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 3 | ForEach-Object { "      {0}x ({1})" -f $_.Value, $_.Key }
    if ($s.DistinctStrings.Count -gt 0) {
        "    top strings: {0}" -f (($s.StringCounts.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 5 | ForEach-Object { "'{0}' x{1}" -f $_.Key, $_.Value }) -join ', ')
    }
}

""
"narrow tests:"
$one = $stats['0x01']
if ($null -ne $one) {
    "  0x01: {0} instructions, first {1}, other {2}; strings {3}" -f $one.Instr, $one.First, $one.Other, $one.Strings
}
$three = $stats['0x03']
if ($null -ne $three) {
    "  0x03: {0} instructions in {1} scripts; string args {2}; base name hits {3}; distinct {4}" -f $three.Instr, $three.Scripts, $three.Strings, $three.StemHit, $three.DistinctStrings.Count
    $blank = 0
    foreach ($kv in $three.StringCounts.GetEnumerator()) { if ($kv.Key.Trim() -eq '') { $blank += $kv.Value } }
    "  0x03 blank or space strings: {0}; non-blank {1}" -f $blank, ($three.Strings - $blank)
    "  0x03 string args and base-name hits by family:"
    foreach ($fam in ($three.FamStrings.Keys | Sort-Object)) {
        $hit = if ($three.FamStem.ContainsKey($fam)) { $three.FamStem[$fam] } else { 0 }
        "    {0}: {1} strings, {2} resolve" -f $fam, $three.FamStrings[$fam], $hit
    }
    $miss = @($three.DistinctStrings.Keys | Where-Object {
            $norm = $_.Replace('\', '/').ToLowerInvariant()
            $leaf = ($norm -split '/')[-1]
            -not $stemIndex.ContainsKey(($leaf -replace '\.[^.]*$', ''))
        })
    "  0x03 strings with no stored base name: {0} distinct" -f $miss.Count
    $miss | Select-Object -First $Show | ForEach-Object { "    '{0}' x{1}" -f $_, $three.StringCounts[$_] }
}
$twelve = $stats['0x12']
if ($null -ne $twelve) {
    "  0x12: {0} instructions in {1} scripts; string args {2} (all .chr {3}); exact path {4}; distinct {5}" -f $twelve.Instr, $twelve.Scripts, $twelve.Strings, $twelve.Chr, $twelve.PathHit, $twelve.DistinctStrings.Count
    "  0x12 string args and exact-path hits by family:"
    foreach ($fam in ($twelve.FamStrings.Keys | Sort-Object)) {
        $hit = if ($twelve.FamStem.ContainsKey($fam)) { $twelve.FamStem[$fam] } else { 0 }
        "    {0}: {1} strings" -f $fam, $twelve.FamStrings[$fam]
    }
    "  0x12 top strings: {0}" -f (($twelve.StringCounts.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First $Show | ForEach-Object { "'{0}' x{1}" -f $_.Key, $_.Value }) -join ', ')
    $miss12 = @($twelve.DistinctStrings.Keys | Where-Object { -not $pathIndex.ContainsKey($_.Replace('\', '/').TrimStart([char[]]"\/").ToLowerInvariant()) })
    "  0x12 strings with no exact stored path: {0} distinct; top: {1}" -f $miss12.Count, (($miss12 | Select-Object -First $Show | ForEach-Object { "'{0}'" -f $_ }) -join ', ')
}
$five = $stats['0x05']
if ($null -ne $five -and $five.Floats.Count -gt 0) {
    $min = ($five.Floats | Measure-Object -Minimum).Minimum
    $max = ($five.Floats | Measure-Object -Maximum).Maximum
    "  0x05: {0} float args; range {1}..{2}; {3} integer args; {4} strings" -f $five.Floats.Count, $min, $max, $five.Ints, $five.Strings
}
