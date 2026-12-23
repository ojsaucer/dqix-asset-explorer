<#
.SYNOPSIS
Compares opcodes 0x13, 0x14, 0x21 and 0x22 as one operand family.

.DESCRIPTION
Reads the same 2,463 scripts as the opcode census. For each of the four opcodes
it prints every argument shape, the files that hold it, the integer values by
slot, and the string values with the directory and the stored-file test. It then
prints the overlap between the four opcodes:
  - do the same strings appear under more than one of them;
  - do the same integers appear under more than one of them;
  - which strings also appear under 0x12.
Every string is a .chr path in at least one form, so the test is whether the
operand pattern is shared while the opcode number and the other slots differ.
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

$pathIndex = @{}
foreach ($f in (Get-ChildItem -LiteralPath $Root -Recurse -File)) {
    if ($f.FullName.Length -le $Root.Length) { continue }
    $rel = $f.FullName.Substring($Root.Length).TrimStart([char[]]"\/").Replace('\', '/').ToLowerInvariant()
    $pathIndex[$rel] = 1
}

$ops = @(0x13, 0x14, 0x21, 0x22)
$stats = @{}
foreach ($op in $ops) {
    $key = '0x' + $op.ToString('x2')
    $stats[$key] = [pscustomobject]@{
        Key = $key; Instr = 0; Scripts = @{}; Files = @{}
        Shapes = @{}; Strings = @{}; StringFiles = @{}; Ints = @{}
        Dir = @{}; PathHit = 0; PathMiss = 0; Tuples = @{}
    }
}
$allStrings = @{}; $allInts = @{}; $twelve = @{}
$scripts = 0; $refusals = 0

function Add-Script {
    param([byte[]]$Bytes, [string]$Label, [string]$Family)
    $read = Read-ScriptBound -B $Bytes -Label $Label
    if (-not $read.Ok) {
        $expanded = Try-Lz $Bytes
        if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label $Label }
    }
    if (-not $read.Ok) { $script:refusals++; return }
    $script:scripts++
    foreach ($ins in $read.Instructions) {
        $op = '0x' + $ins.Opcode.ToString('x2')
        if ($ins.Opcode -eq 0x12) {
            foreach ($a in $ins.Args) { if ($a -is [string] -and $a -ne '') { $twelve[$a] = 1 } }
        }
        if ($ops -notcontains $ins.Opcode) { continue }
        $s = $stats[$op]
        $s.Instr++
        $s.Scripts[$script:scripts] = 1
        $s.Files[$Family] = 1 + [int]$s.Files[$Family]
        $parts = New-Object System.Collections.ArrayList
        foreach ($a in $ins.Args) { [void]$parts.Add([string]$a) }
        $tuple = $parts -join ', '
        if (-not $s.Tuples.ContainsKey($tuple)) { $s.Tuples[$tuple] = 0 }
        $s.Tuples[$tuple]++
        $sig = ''
        foreach ($a in $ins.Args) {
            if ($a -is [float]) { $sig += 'f' }
            elseif ($a -is [string]) { $sig += 's' } else { $sig += 'i' }
        }
        if (-not $s.Shapes.ContainsKey($sig)) { $s.Shapes[$sig] = 0 }
        $s.Shapes[$sig]++
        for ($i = 0; $i -lt $ins.Args.Count; $i++) {
            $a = $ins.Args[$i]
            if ($a -is [string] -and $a -ne '') {
                if (-not $s.Strings.ContainsKey($a)) { $s.Strings[$a] = 0; $s.StringFiles[$a] = @{} }
                $s.Strings[$a]++
                $s.StringFiles[$a][$Label] = 1
                $allStrings[$a] = 1
                $norm = $a.Replace('\', '/').TrimStart([char[]]"\/").ToLowerInvariant()
                $dir = if ($norm.Contains('/')) { ($norm -split '/')[0] } else { '(bare)' }
                $s.Dir[$dir] = 1 + [int]$s.Dir[$dir]
                if ($pathIndex.ContainsKey($norm)) { $s.PathHit++ } else { $s.PathMiss++ }
            } elseif ($a -is [int]) {
                if (-not $s.Ints.ContainsKey($i)) { $s.Ints[$i] = @{} }
                $s.Ints[$i][$a] = 1 + [int]$s.Ints[$i][$a]
                $allInts[$a] = 1
            }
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

"scripts read: {0}; refused: {1}" -f $scripts, $refusals
foreach ($op in $ops) {
    $key = '0x' + $op.ToString('x2')
    $s = $stats[$key]
    ""
    "=== {0}: {1} instructions in {2} scripts; families {3}" -f $key, $s.Instr, $s.Scripts.Count, (($s.Files.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ')
    "  shapes: {0}" -f (($s.Shapes.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} x{1}' -f $_.Key, $_.Value }) -join ', ')
    "  string directories: {0}; path exists {1}; miss {2}" -f (($s.Dir.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', '), $s.PathHit, $s.PathMiss
    "  top tuples:"
    $s.Tuples.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 5 | ForEach-Object { "    {0}x ({1})" -f $_.Value, $_.Key }
    "  integer slots:"
    foreach ($i in ($s.Ints.Keys | Sort-Object)) {
        $vals = $s.Ints[$i]
        $top = ($vals.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 5 | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ', '
        $sorted = @($vals.Keys | Sort-Object)
        "    slot {0}: {1} distinct, range {2}..{3}; {4}" -f $i, $vals.Count, $sorted[0], $sorted[-1], $top
    }
    "  top strings:"
    $s.Strings.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 6 | ForEach-Object {
        "    {0}x '{1}'" -f $_.Value, $_.Key
    }
}

""
"shared between the four opcodes:"
$sharedStrings = @{}
foreach ($str in $allStrings.Keys) {
    $where = @()
    foreach ($op in $ops) { $key = '0x' + $op.ToString('x2'); if ($stats[$key].Strings.ContainsKey($str)) { $where += $key } }
    if ($where.Count -gt 1) { $sharedStrings[$str] = ($where -join ',') }
}
"  strings under more than one of the four: {0}" -f $sharedStrings.Count
$sharedStrings.GetEnumerator() | Sort-Object Value | Select-Object -First 12 | ForEach-Object { "    '{0}' -> {1}" -f $_.Key, $_.Value }
"  strings that also appear under 0x12: {0}" -f (@($allStrings.Keys | Where-Object { $twelve.ContainsKey($_) }).Count)
$allStrings.Keys | Where-Object { $twelve.ContainsKey($_) } | Select-Object -First 8 | ForEach-Object { "    '{0}'" -f $_ }
$sharedInts = @{}
foreach ($v in $allInts.Keys) {
    $where = @()
    foreach ($op in $ops) {
        $k = '0x' + $op.ToString('x2')
        foreach ($slot in $stats[$k].Ints.Values) { if ($slot.ContainsKey($v)) { $where += $k; break } }
    }
    if ($where.Count -gt 1) { $sharedInts[$v] = ($where -join ',') }
}
"  integers under more than one of the four: {0}" -f $sharedInts.Count
$sharedInts.GetEnumerator() | Sort-Object Value | Select-Object -First 10 | ForEach-Object { "    {0} -> {1}" -f $_.Key, $_.Value }
