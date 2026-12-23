# Opcode coverage: how many scripts each opcode appears in, and which opcodes carry a name.
#
# The census counts instructions. This script counts scripts. For every script it keeps the set of
# opcodes it uses, so an opcode's coverage is the number of scripts that contain it at least once.
# Reading rules are the census rules: bound from the file, raw first, LZ only on failure.
#
# The name list is explicit and carries its evidence level:
#   proved   - measured in docs/specs (0x6c, 0x73)
#   loader   - accepted and interpreted by the app's area loader (0x65 group, 0x6f placement, 0x70 name)
#   carried  - accepted by the loader and not interpreted (0x64, 0x66, 0x68, 0x6a, 0x6b, 0x6d, 0x6e, 0x71, 0x7b)
#   source   - named only by the decompiled opcode table in DQIX-SCENE-AREA-RESEARCH.md (0x72)
# A number with no entry here is unnamed.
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

$names = @{
    '0x6c' = @{ Name = 'texture bank name (BMBL)'; Level = 'proved' }
    '0x73' = @{ Name = 'placement record (BMBL)'; Level = 'proved' }
    '0x67' = @{ Name = 'data row (the one network line is in apinfo.bin)'; Level = 'proved' }
    '0x74' = @{ Name = 'placement body (BMBL)'; Level = 'proved' }
    '0x03' = @{ Name = 'bare-name reference (sprite, character or action word)'; Level = 'proved' }
    '0x12' = @{ Name = 'stored model path (the string form)'; Level = 'proved' }
    '0x65' = @{ Name = 'area group (BMBL)'; Level = 'loader' }
    '0x6f' = @{ Name = 'placement (BMDJ)'; Level = 'loader' }
    '0x70' = @{ Name = 'group name'; Level = 'loader' }
    '0x64' = @{ Name = 'carried'; Level = 'carried' }
    '0x66' = @{ Name = 'carried'; Level = 'carried' }
    '0x68' = @{ Name = 'carried'; Level = 'carried' }
    '0x6a' = @{ Name = 'carried (resource-list setup in the decomp)'; Level = 'carried' }
    '0x6b' = @{ Name = 'carried (list terminator in the decomp)'; Level = 'carried' }
    '0x6d' = @{ Name = 'carried (allocate placement list in the decomp)'; Level = 'carried' }
    '0x6e' = @{ Name = 'carried (returns true in the decomp)'; Level = 'carried' }
    '0x71' = @{ Name = 'carried'; Level = 'carried' }
    '0x7b' = @{ Name = 'carried'; Level = 'carried' }
    '0x72' = @{ Name = 'resource alternatives'; Level = 'source' }
}

$perOpcode = @{}
$perOpcodeInstr = @{}
$perOpcodeExt = @{}
$samples = @{}
$scriptCount = 0
$refusals = 0
$provedScripts = 0
$namedScripts = 0

function Add-Coverage {
    param([byte[]]$Bytes, [string]$Label, [string]$Ext)
    $read = Read-ScriptBound -B $Bytes -Label $Label
    if (-not $read.Ok) {
        $expanded = Try-Lz $Bytes
        if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label $Label }
    }
    if (-not $read.Ok) { $script:refusals++; return }
    $script:scriptCount++
    $seen = @{}
    foreach ($i in $read.Instructions) {
        $key = '0x' + $i.Opcode.ToString('x2')
        if (-not $perOpcodeInstr.ContainsKey($key)) { $perOpcodeInstr[$key] = 0 }
        $perOpcodeInstr[$key]++
        if ($seen.ContainsKey($key)) { continue }
        $seen[$key] = $true
        if (-not $perOpcode.ContainsKey($key)) {
            $perOpcode[$key] = 0
            $perOpcodeExt[$key] = @{}
            $parts = New-Object System.Collections.ArrayList
            foreach ($a in $i.Args) { [void]$parts.Add([string]$a) }
            $samples[$key] = $parts -join ', '
        }
        $perOpcode[$key]++
        if (-not $perOpcodeExt[$key].ContainsKey($Ext)) { $perOpcodeExt[$key][$Ext] = 0 }
        $perOpcodeExt[$key][$Ext]++
    }
    if ($seen.ContainsKey('0x6c') -or $seen.ContainsKey('0x73')) { $script:provedScripts++ }
    foreach ($key in $seen.Keys) { if ($names.ContainsKey($key)) { $script:namedScripts++; break } }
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
            foreach ($entry in $entries) { Add-Coverage -Bytes $entry.Data -Label $label -Ext $ext }
            continue
        }
    }
    Add-Coverage -Bytes $bytes -Label $label -Ext $ext
}

foreach ($archive in (Get-ChildItem $Root -Recurse -File -Include '*.amdj', '*.ambl', '*.npc')) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($archive.FullName))
    if ($narc.Error) { continue }
    foreach ($member in $narc.Members) {
        if (-not $member.Name) { continue }
        $ext = [IO.Path]::GetExtension($member.Name).ToLowerInvariant()
        if ($ext -notin @('.bmdj', '.bmbl', '.bin', '.bedl', '.dat')) { continue }
        $family = if ($ext -eq '.dat') { 'dat member' } else { $ext }
        Add-Coverage -Bytes $member.Data -Label $member.Name -Ext $family
    }
}

$total = 0
foreach ($v in $perOpcodeInstr.Values) { $total += $v }
"scripts read: {0}; refused: {1}; instructions: {2}; distinct opcodes: {3}" -f $scriptCount, $refusals, $total, $perOpcode.Count
"scripts with 0x6c or 0x73 (proved names): {0}" -f $provedScripts
"scripts with any named opcode in the table below: {0}" -f $namedScripts
""
"named opcodes, by evidence:"
foreach ($level in @('proved', 'loader', 'carried', 'source')) {
    foreach ($key in ($names.Keys | Sort-Object)) {
        if ($names[$key].Level -ne $level) { continue }
        $count = if ($perOpcode.ContainsKey($key)) { $perOpcode[$key] } else { 0 }
        $where = if ($perOpcodeExt.ContainsKey($key)) { (($perOpcodeExt[$key].GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ') } else { '-' }
        "  {0,-5} {1,-9} {2,6} scripts {3,7} instructions  {4,-18} {5}" -f $key, $level, $count, $perOpcodeInstr[$key], $where, $names[$key].Name
    }
}
""
"top twelve opcodes by instruction count, named or not:"
$perOpcodeInstr.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 12 | ForEach-Object {
    $key = $_.Key
    $label = if ($names.ContainsKey($key)) { $names[$key].Level } else { 'unnamed' }
    "  {0,-5} {1,7} instructions {2,5} scripts  {3}" -f $key, $_.Value, $perOpcode[$key], $label
}
""
"top unnamed opcodes by instruction count:"
$unnamed = $perOpcodeInstr.GetEnumerator() | Where-Object { -not $names.ContainsKey($_.Key) } | Sort-Object Value -Descending
$unnamed | Select-Object -First 12 | ForEach-Object {
    $key = $_.Key
    $where = if ($perOpcodeExt.ContainsKey($key)) { (($perOpcodeExt[$key].GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ') } else { '-' }
    "  {0,-5} {1,7} instructions {2,5} scripts  {3,-24} e.g. ({4})" -f $key, $_.Value, $perOpcode[$key], $where, $samples[$key]
}
