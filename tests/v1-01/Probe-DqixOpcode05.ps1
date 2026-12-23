<#
.SYNOPSIS
Tests the 9-integer + 4-float 0x05 body against the measured action material.

.DESCRIPTION
Reads the same 2,463 scripts as the opcode census. For every 0x05 it keeps the
file family and the argument values. The main shape is 9 integers and 4 floats
(13 arguments). For that shape it prints each integer slot's range and the hits
of three range tests:
  - the slot is an actspl member position (0..83);
  - the slot is a numeric .bact id from actspl, actskl, actetc, actdef or
    battleaction.dat (the measured set, not a guessed 115,107);
  - the slot is a battleaction.dat record index (0..52).
It prints the float range, the count in 0..1, the count below 0, and the exact
0 and 1 counts. It also scans every opcode for the same 9-integer signature, so
the shape can be compared across file families. No slot is named unless one of
the tests holds for every record.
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

# Measured action material.
$bactIds = @{}; $bactNames = 0
foreach ($file in @('skill\actspl.nsarc', 'skill\actskl.nsarc', 'skill\actetc.nsarc', 'bin\actdef.nsarc')) {
    $arc = [NarcReader]::Read([IO.File]::ReadAllBytes((Join-Path $Root $file)))
    if ($arc.Error) { continue }
    foreach ($m in $arc.Members) {
        $bactNames++
        $mm = [regex]::Match($m.Name, '(\d+)\.bact$')
        if ($mm.Success) { $bactIds[[int]$mm.Groups[1].Value] = 1 }
    }
}
$battle = [DqixGraphics]::ReadPac([IO.File]::ReadAllBytes((Join-Path $Root 'bin\battleaction.dat')))
foreach ($e in $battle) {
    $mm = [regex]::Match($e.Name, '(\d+)\.bact$')
    if ($mm.Success) { $bactIds[[int]$mm.Groups[1].Value] = 1 }
}
$actspl = [NarcReader]::Read([IO.File]::ReadAllBytes((Join-Path $Root 'skill\actspl.nsarc')))
"measured action material: {0} .bact names; {1} numeric ids ({2}..{3}); actspl {4} members; battleaction.dat {5} records" -f $bactNames, $bactIds.Count, (($bactIds.Keys | Measure-Object -Minimum).Minimum), (($bactIds.Keys | Measure-Object -Maximum).Maximum), $actspl.Members.Count, $battle.Count

$main = New-Object System.Collections.Generic.List[object]
$byShape = @{}
$files = @{}; $bySuffix = @{}
$total = 0
$shapesByOpcode = @{}

function Add-Script {
    param([byte[]]$Bytes, [string]$Label, [string]$Family)
    $read = Read-ScriptBound -B $Bytes -Label $Label
    if (-not $read.Ok) {
        $expanded = Try-Lz $Bytes
        if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label $Label }
    }
    if (-not $read.Ok) { return }
    foreach ($ins in $read.Instructions) {
        $sig = ''
        foreach ($a in $ins.Args) {
            if ($a -is [float]) { $sig += 'f' }
            elseif ($a -is [string]) { $sig += 's' } else { $sig += 'i' }
        }
        $op = '0x' + $ins.Opcode.ToString('x2')
        if (-not $shapesByOpcode.ContainsKey($op)) { $shapesByOpcode[$op] = @{} }
        if ($sig -eq 'iiiiiiiiiffff' -or $sig -eq 'iiiiiiiii') {
            if (-not $shapesByOpcode[$op].ContainsKey($sig)) { $shapesByOpcode[$op][$sig] = 0 }
            $shapesByOpcode[$op][$sig]++
        }
        if ($ins.Opcode -ne 0x05) { continue }
        $script:total++
        $files[$Label] = 1 + [int]$files[$Label]
        $suffix = if ($Label -match 'place\.bin$') { 'place.bin' } elseif ($Label -match 'npc\.bin$') { 'npc.bin' } elseif ($Label -match '\.dat$') { 'dat' } else { 'other' }
        $script:bySuffix[$suffix] = 1 + [int]$script:bySuffix[$suffix]
        $n = $ins.Args.Count
        if (-not $byShape.ContainsKey($sig)) { $byShape[$sig] = 0 }
        $byShape[$sig]++
        if ($sig -eq 'iiiiiiiiiffff') {
            $ints = New-Object int[] 9
            $floats = New-Object double[] 4
            $ii = 0; $fi = 0
            foreach ($a in $ins.Args) {
                if ($a -is [float]) { $floats[$fi] = [double]$a; $fi++ } else { $ints[$ii] = [int]$a; $ii++ }
            }
            $main.Add([pscustomobject]@{ Label = $Label; Family = $Family; Ints = $ints; Floats = $floats })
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

"0x05 instructions: {0}; main shape (9 ints + 4 floats): {1}" -f $total, $main.Count
"0x05 shapes: {0}" -f (($byShape.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} x{1}' -f $_.Key, $_.Value }) -join ', ')
"0x05 instructions by file suffix: {0}" -f (($bySuffix.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ')
$mainFam = @{}; $mainSuffix = @{}
foreach ($r in $main) {
    $mainFam[$r.Family] = 1 + [int]$mainFam[$r.Family]
    $suf = if ($r.Label -match 'place\.bin$') { 'place.bin' } elseif ($r.Label -match '\.dat$') { 'dat' } else { 'other' }
    $mainSuffix[$suf] = 1 + [int]$mainSuffix[$suf]
}
"main shape by family: {0}" -f (($mainFam.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ')
"main shape by file suffix: {0}" -f (($mainSuffix.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ')
"0x05 files (top {0}):" -f $Show
$files.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First $Show | ForEach-Object { "  {0}x {1}" -f $_.Value, $_.Key }

""
"integer slots of the main shape (0..8):"
$actsplPos = $actspl.Members.Count
for ($slot = 0; $slot -lt 9; $slot++) {
    $vals = @($main | ForEach-Object { $_.Ints[$slot] })
    $distinct = @($vals | Sort-Object -Unique)
    $inActspl = @($vals | Where-Object { $_ -ge 0 -and $_ -lt $actsplPos }).Count
    $inBact = @($vals | Where-Object { $bactIds.ContainsKey($_) }).Count
    $inBattle = @($vals | Where-Object { $_ -ge 0 -and $_ -lt $battle.Count }).Count
    $top = ($vals | Group-Object | Sort-Object Count -Descending | Select-Object -First 5 | ForEach-Object { '{0}x{1}' -f $_.Name, $_.Count }) -join ', '
    "  slot {0}: range {1}..{2}; distinct {3}; 0..{4} {5}; .bact id {6}; battleindex 0..{7} {8}; top {9}" -f `
        $slot, ($vals | Measure-Object -Minimum).Minimum, ($vals | Measure-Object -Maximum).Maximum, $distinct.Count, ($actsplPos - 1), $inActspl, $inBact, ($battle.Count - 1), $inBattle, $top
}

""
"float slots of the main shape (0..3):"
for ($slot = 0; $slot -lt 4; $slot++) {
    $vals = @($main | ForEach-Object { $_.Floats[$slot] })
    $inUnit = @($vals | Where-Object { $_ -ge 0 -and $_ -le 1 }).Count
    $negative = @($vals | Where-Object { $_ -lt 0 }).Count
    $zero = @($vals | Where-Object { $_ -eq 0 }).Count
    $one = @($vals | Where-Object { $_ -eq 1 }).Count
    $distinct = @($vals | Sort-Object -Unique).Count
    $top = ($vals | Group-Object | Sort-Object Count -Descending | Select-Object -First 4 | ForEach-Object { '{0}x{1}' -f $_.Name, $_.Count }) -join ', '
    "  slot {0}: range {1}..{2}; distinct {3}; in 0..1 {4} of {5}; negative {6}; exact 0 {7}; exact 1 {8}; top {9}" -f `
        $slot, ($vals | Measure-Object -Minimum).Minimum, ($vals | Measure-Object -Maximum).Maximum, $distinct, $inUnit, $vals.Count, $negative, $zero, $one, $top
}

""
"top 8 main-shape tuples:"
$main | Group-Object { ($_.Ints -join ',') + ' | ' + ($_.Floats -join ',') } | Sort-Object Count -Descending | Select-Object -First 8 | ForEach-Object { "  {0}x ({1})" -f $_.Count, $_.Name }

""
"where the 9-int + 4-float signature appears:"
$shapesByOpcode.GetEnumerator() | Sort-Object Name | Where-Object { $_.Value.ContainsKey('iiiiiiiiiffff') } | ForEach-Object {
    "  {0}: {1} records" -f $_.Key, $_.Value['iiiiiiiiiffff']
}
"where the 9-integer signature appears:"
$shapesByOpcode.GetEnumerator() | Sort-Object Name | Where-Object { $_.Value.ContainsKey('iiiiiiiii') } | ForEach-Object {
    "  {0}: {1} records" -f $_.Key, $_.Value['iiiiiiiii']
}
