<#
.SYNOPSIS
Measures the battle-action data containers and the action name table.

.DESCRIPTION
Reads prm\actdt_a.gp2, prm\actdt_b.gp2, prm\actname.nat, bin\actdef.nsarc,
skill\actspl.nsarc and bin\battleaction.dat. Prints the member counts, decoded
sizes and names, so a range test can use a measured record count instead of a
guessed one. The GPC2 reader is the project verifier. The .nat file is printed as
printable strings only; it is not decoded.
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

foreach ($name in @('prm\actdt_a.gp2', 'prm\actdt_b.gp2')) {
    $path = Join-Path $Root $name
    $bytes = [IO.File]::ReadAllBytes($path)
    $sha = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($bytes)).Replace('-', '').ToLowerInvariant()
    "=== {0}: {1} bytes, SHA-256 {2}" -f $name, $bytes.Length, $sha
    if ($bytes.Length -lt 4 -or [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -ne 'GPC2') { "  not a GPC2 file"; continue }
    $arc = [DqixGpcVerifier]::Read($bytes)
    $total = 0
    foreach ($m in $arc.Members) { $total += $m.Data.Length }
    "  members {0}; decoded total {1}; unreferenced {2}" -f $arc.Members.Count, $total, $arc.UnreferencedPayloadBytes
    $i = 0
    foreach ($m in ($arc.Members | Select-Object -First 6)) {
        "  #{0} {1} stored {2} decoded {3}" -f $i, $m.Name, $m.StoredLength, $m.Data.Length
        $i++
    }
    "  last member: {0} decoded {1}" -f $arc.Members[$arc.Members.Count - 1].Name, $arc.Members[$arc.Members.Count - 1].Data.Length
}

$nat = [IO.File]::ReadAllBytes((Join-Path $Root 'prm\actname.nat'))
"=== prm\actname.nat: {0} bytes" -f $nat.Length
$text = [Text.Encoding]::ASCII.GetString($nat)
$tokens = [regex]::Matches($text, '[ -~]{3,}') | ForEach-Object { $_.Value }
"  printable runs: {0}" -f @($tokens).Count
$tokens | Select-Object -First 10 | ForEach-Object { "  '{0}'" -f $_ }

foreach ($name in @('bin\actdef.nsarc', 'skill\actspl.nsarc', 'skill\actskl.nsarc', 'skill\actetc.nsarc')) {
    $path = Join-Path $Root $name
    $bytes = [IO.File]::ReadAllBytes($path)
    $arc = [NarcReader]::Read($bytes)
    "=== {0}: {1} bytes; members {2}" -f $name, $bytes.Length, $(if ($arc.Error) { 'REFUSED ' + $arc.Error } else { $arc.Members.Count })
    if (-not $arc.Error) {
        $arc.Members | Select-Object -First 8 | ForEach-Object { "  {0} {1}" -f $_.Name, $_.Data.Length }
    }
}

$battle = [DqixGraphics]::ReadPac([IO.File]::ReadAllBytes((Join-Path $Root 'bin\battleaction.dat')))
"=== bin\battleaction.dat records: {0}" -f $battle.Count
"  first {0}; last {1}" -f $battle[0].Name, $battle[$battle.Count - 1].Name
$indices = @()
foreach ($entry in $battle) {
    $m = [regex]::Match($entry.Name, '(\d+)\.bact$')
    if ($m.Success) { $indices += [int]$m.Groups[1].Value }
}
"  numeric ids in names: {0}; range {1}..{2}" -f $indices.Count, ($indices | Measure-Object -Minimum).Minimum, ($indices | Measure-Object -Maximum).Maximum

$actspl = [NarcReader]::Read([IO.File]::ReadAllBytes((Join-Path $Root 'skill\actspl.nsarc')))
if (-not $actspl.Error) {
    $ids = @()
    foreach ($m in $actspl.Members) {
        $mm = [regex]::Match($m.Name, '(\d+)\.bact$')
        if ($mm.Success) { $ids += [int]$mm.Groups[1].Value }
    }
    "=== actspl names with a numeric id: {0}; range {1}..{2}" -f $ids.Count, ($ids | Measure-Object -Minimum).Minimum, ($ids | Measure-Object -Maximum).Maximum
    "  names: {0}" -f (($actspl.Members | Select-Object -First 6 | ForEach-Object { $_.Name }) -join ', ')
}
