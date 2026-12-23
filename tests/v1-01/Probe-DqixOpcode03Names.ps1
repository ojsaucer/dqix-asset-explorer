<#
.SYNOPSIS
Tests the 0x03 bare names that do not resolve to a sprite or character base name.

.DESCRIPTION
Reads the same 2,463 scripts as the opcode census and keeps every non-blank 0x03
string that is not a base name of a file in data\ani, data\chara or
data\chara_sub. It then builds four indexes from stored data:
  - the base name of every .nsbca/.nsbtp/.nsbta file or archive member;
  - every printable name-like token inside those animation files;
  - every printable name-like token in a .NCER or .NANR file (the cell names);
  - every .spr animation name, read with SprCompose from Invoke-DqixSprCompose.ps1.
Each unresolved 0x03 name is tested against all four. A hit is named; a miss is
reported and, when no index holds any of them, the set is closed as unresolved.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data'),
    [int]$Show = 20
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
    if (-not ('SprCompose' -as [type])) {
        $sprText = Get-Content (Join-Path $PSScriptRoot 'Invoke-DqixSprCompose.ps1') -Raw
        $sprMatch = [regex]::Match($sprText, "(?s)Add-Type -ReferencedAssemblies 'System.Drawing' -TypeDefinition @'\r?\n(.*?)\r?\n'@")
        if (-not $sprMatch.Success) { throw 'sprite parser source not found in Invoke-DqixSprCompose.ps1.' }
        Add-Type -ReferencedAssemblies 'System.Drawing' -TypeDefinition $sprMatch.Groups[1].Value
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

# Baseline: base names of the sprite and character files.
$spriteNames = @{}
foreach ($dir in @('ani', 'chara', 'chara_sub')) {
    $path = Join-Path $Root $dir
    if (-not (Test-Path -LiteralPath $path)) { continue }
    foreach ($f in (Get-ChildItem -LiteralPath $path -File -Recurse)) { $spriteNames[$f.BaseName.ToLowerInvariant()] = 1 }
}

$unresolved = @{}
$filesByName = @{}
$scripts = 0; $refusals = 0; $allStrings = 0; $resolved = 0; $blank = 0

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
        if ($ins.Opcode -ne 0x03) { continue }
        foreach ($a in $ins.Args) {
            if ($a -isnot [string] -or $a -eq '') { continue }
            $script:allStrings++
            if ($a.Trim() -eq '') { $script:blank++; continue }
            if ($spriteNames.ContainsKey($a.ToLowerInvariant())) { $script:resolved++; continue }
            if (-not $unresolved.ContainsKey($a)) { $unresolved[$a] = 0; $filesByName[$a] = @{} }
            $unresolved[$a]++
            $filesByName[$a][$Label] = 1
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

# An animation file: its base name, its container, and its printable name-like tokens.
$animBase = @{}; $animBaseFiles = @{}; $animToken = @{}
$animFiles = 0
function Add-Animation {
    param([byte[]]$Data, [string]$Name, [string]$Container)
    $base = [IO.Path]::GetFileNameWithoutExtension($Name)
    if ($base) {
        $low = $base.ToLowerInvariant()
        $script:animBase[$low] = 1
        if (-not $script:animBaseFiles.ContainsKey($low)) { $script:animBaseFiles[$low] = @{} }
        $script:animBaseFiles[$low][$Container] = 1
    }
    $script:animFiles++
    $text = [Text.Encoding]::ASCII.GetString($Data)
    foreach ($m in [regex]::Matches($text, '[A-Za-z0-9_]{3,}')) { $script:animToken[$m.Value.ToLowerInvariant()] = 1 }
}

$narcExts = @('.chr', '.npc', '.nsarc', '.ambl', '.amdj')
foreach ($file in (Get-ChildItem $Root -Recurse -File)) {
    $ext = $file.Extension.ToLowerInvariant()
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    if ($ext -in @('.nsbca', '.nsbtp', '.nsbta')) { Add-Animation -Data $bytes -Name $file.Name -Container $file.Name; continue }
    if ($bytes.Length -lt 8) { continue }
    if ($ext -in $narcExts) {
        $narc = [NarcReader]::Read($bytes)
        if ($narc.Error) { continue }
        foreach ($member in $narc.Members) {
            $mext = [IO.Path]::GetExtension($member.Name).ToLowerInvariant()
            if ($mext -in @('.nsbca', '.nsbtp', '.nsbta')) { Add-Animation -Data $member.Data -Name $member.Name -Container $file.Name }
        }
    }
}

# Cell names: every printable name-like token in an NCER or NANR file.
$cellToken = @{}
$cellFiles = 0
$stamps = @{ 'RECN' = 1; 'CEBK' = 1; 'LBAL' = 1; 'TXEU' = 1; 'KNBA' = 1; 'ABNK' = 1; 'RNAN' = 1; 'NANR' = 1; 'NCER' = 1; 'KBEC' = 1 }
foreach ($file in (Get-ChildItem $Root -Recurse -File -Include '*.NCER', '*.NANR', '*.ncer', '*.nanr')) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    $cellFiles++
    $text = [Text.Encoding]::ASCII.GetString($bytes)
    foreach ($m in [regex]::Matches($text, '[A-Za-z0-9_]{3,}')) {
        if ($stamps.ContainsKey($m.Value)) { continue }
        $cellToken[$m.Value.ToLowerInvariant()] = 1
    }
}

# Sprite animation names.
$sprAnim = @{}
$sprFiles = 0; $sprFailed = 0
foreach ($file in (Get-ChildItem (Join-Path $Root 'ani') -File -Filter '*.spr')) {
    $sprFiles++
    try {
        $list = [SprCompose]::Animations([IO.File]::ReadAllBytes($file.FullName))
        foreach ($a in $list) { if ($a.Name) { $sprAnim[$a.Name.ToLowerInvariant()] = 1 } }
    } catch { $sprFailed++ }
}

"scripts read: {0}; refused: {1}" -f $scripts, $refusals
"0x03 string arguments: {0}; blank or space {1}; resolve to a sprite/character base name {2}; unresolved {3} args, {4} distinct" -f $allStrings, $blank, $resolved, (@($unresolved.Values | Measure-Object -Sum).Sum), $unresolved.Count
"indexes: animation files {0} ({1} base names, {2} tokens); cell files {3} ({4} tokens); sprite sheets {5} ({6} animation names, {7} failed)" -f $animFiles, $animBase.Count, $animToken.Count, $cellFiles, $cellToken.Count, $sprFiles, $sprAnim.Count, $sprFailed

$hitAnimBase = 0; $hitAnimToken = 0; $hitCell = 0; $hitSpr = 0
$closed = New-Object System.Collections.Generic.List[object]
foreach ($name in $unresolved.Keys) {
    $low = $name.ToLowerInvariant()
    $a = $animBase.ContainsKey($low)
    $b = $animToken.ContainsKey($low)
    $c = $cellToken.ContainsKey($low)
    $d = $sprAnim.ContainsKey($low)
    if ($a) { $hitAnimBase++ }
    if ($b) { $hitAnimToken++ }
    if ($c) { $hitCell++ }
    if ($d) { $hitSpr++ }
    if (-not ($a -or $b -or $c -or $d)) { $closed.Add($name) }
}
"hits: animation base name {0}; animation token {1}; cell token {2}; sprite animation name {3}" -f $hitAnimBase, $hitAnimToken, $hitCell, $hitSpr
"names with no hit in any index: {0} distinct, {1} args" -f $closed.Count, (@($closed | ForEach-Object { $unresolved[$_] } | Measure-Object -Sum).Sum)
""
"the 13 names that hit an animation file base name, with one container:"
foreach ($name in $unresolved.Keys) {
    $low = $name.ToLowerInvariant()
    if (-not $animBase.ContainsKey($low)) { continue }
    $source = @($animBaseFiles[$low].Keys | Select-Object -First 1)
    "  {0,4}x '{1}' -> {2}" -f $unresolved[$name], $name, ($source -join ', ')
}
""
"unresolved names, by count:"
$unresolved.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First $Show | ForEach-Object {
    $name = $_.Key
    $low = $name.ToLowerInvariant()
    $where = @()
    if ($animBase.ContainsKey($low)) { $where += 'anim-base' }
    if ($animToken.ContainsKey($low)) { $where += 'anim-token' }
    if ($cellToken.ContainsKey($low)) { $where += 'cell-token' }
    if ($sprAnim.ContainsKey($low)) { $where += 'spr-anim' }
    $files = (@($filesByName[$name].Keys | Select-Object -First 3)) -join ' | '
    "  {0,4}x '{1}' -> {2}; {3}" -f $_.Value, $name, $(if ($where.Count) { $where -join ', ' } else { 'no hit' }), $files
}
""
"files that hold an unresolved name, by number of distinct names:"
$fileCount = @{}
foreach ($name in $unresolved.Keys) { foreach ($f in $filesByName[$name].Keys) { $fileCount[$f] = 1 + [int]$fileCount[$f] } }
$fileCount.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 12 | ForEach-Object { "  {0} unresolved names  {1}" -f $_.Value, $_.Key }
