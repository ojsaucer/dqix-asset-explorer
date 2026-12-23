<#
.SYNOPSIS
Tests whether the .bact names listed in the three refused .dat files resolve to a member.

.DESCRIPTION
spell.dat, spell2.dat and battleaction.dat carry readable .bact names but no proved
layout. This script takes every .bact name out of them and asks three indices:
Level-5 PAC members (file level, plus PAC members stored in a GPC2), NARC members,
and GPC2 members. It prints one line per name that no container holds.

Names are stored in every one of these containers, so a miss is a real miss:
PAC and NARC name tables are plain text, and GPC2 names are read from the
compressed name block by the shipped reader.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED')
)
$ErrorActionPreference = 'Stop'

$repo = Join-Path $PSScriptRoot '..\..'
Push-Location $repo
try {
    . .\scripts\CompileAll2.ps1 | Out-Null
    if (-not ('NarcReader' -as [type])) {
        $text = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixNarcCensus.ps1') -Raw
        $match = [regex]::Match($text, "(?s)Add-Type -TypeDefinition @'\r?\n(.*?)\r?\n'@")
        if (-not $match.Success) { throw 'NARC reader source not found in the census script.' }
        Add-Type -TypeDefinition $match.Groups[1].Value
    }
} finally { Pop-Location }

$data = Join-Path $Root 'data\data'
$index = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$where = @{}
$pacFiles = 0; $pacMembers = 0
$narcFiles = 0; $narcMembers = 0
$gp2Files = 0; $gp2Members = 0

# 1. Level-5 PAC files at file level.
foreach ($file in (Get-ChildItem -LiteralPath $data -Recurse -File -Filter *.pac)) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    if ($bytes.Length -ge 4 -and [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -eq 'NARC') { continue }
    try { $entries = [DqixGraphics]::ReadPac($bytes) } catch { continue }
    $pacFiles++
    $label = $file.FullName.Substring($Root.Length).TrimStart('\')
    foreach ($entry in $entries) { [void]$index.Add($entry.Name); if (-not $where.ContainsKey($entry.Name)) { $where[$entry.Name] = 'PAC ' + $label }; $pacMembers++ }
}

# 2. NARC files. Read four bytes first so large files are not loaded twice.
foreach ($file in (Get-ChildItem -LiteralPath $data -Recurse -File)) {
    if ($file.Length -lt 4) { continue }
    $stamp = New-Object byte[] 4
    $stream = [IO.File]::OpenRead($file.FullName)
    try { [void]$stream.Read($stamp, 0, 4) } finally { $stream.Dispose() }
    if ([Text.Encoding]::ASCII.GetString($stamp) -ne 'NARC') { continue }
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    try { $archive = [NarcReader]::Read($bytes) } catch { continue }
    $narcFiles++
    $label = $file.FullName.Substring($Root.Length).TrimStart('\')
    foreach ($member in $archive.Members) { [void]$index.Add($member.Name); if (-not $where.ContainsKey($member.Name)) { $where[$member.Name] = 'NARC ' + $label }; $narcMembers++ }
}

# 3. GPC2 members, and a PAC stored inside a GPC2.
foreach ($file in (Get-ChildItem -LiteralPath $data -Recurse -File -Filter *.gp2)) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    try { $archive = [DqixGpcVerifier]::Read($bytes) } catch { continue }
    $gp2Files++
    $label = $file.FullName.Substring($Root.Length).TrimStart('\')
    foreach ($member in $archive.Members) {
        [void]$index.Add($member.Name)
        if (-not $where.ContainsKey($member.Name)) { $where[$member.Name] = 'GPC2 ' + $label }
        $gp2Members++
        if ($member.Name -like '*.pac') {
            try {
                foreach ($entry in [DqixGraphics]::ReadPac($member.Data)) {
                    [void]$index.Add($entry.Name)
                    if (-not $where.ContainsKey($entry.Name)) { $where[$entry.Name] = ('PAC ' + $label + ' > ' + $member.Name) }
                    $pacMembers++
                }
            } catch { }
        }
    }
}

"containers indexed: pac $pacFiles ($pacMembers members), narc $narcFiles ($narcMembers), gp2 $gp2Files ($gp2Members)"
"distinct member names: $($index.Count)"

$names = @{}
foreach ($name in @('spell.dat', 'spell2.dat', 'battleaction.dat')) {
    $path = Join-Path $data ('bin\' + $name)
    $bytes = [IO.File]::ReadAllBytes($path)
    $text = [Text.Encoding]::ASCII.GetString($bytes)
    $found = [regex]::Matches($text, '[A-Za-z0-9_\\/]+\.bact') | ForEach-Object { $_.Value }
    $names[$name] = @($found | Sort-Object -Unique)
}

foreach ($name in $names.Keys | Sort-Object) {
    $list = $names[$name]
    $hit = @($list | Where-Object { $index.Contains($_) })
    $miss = @($list | Where-Object { -not $index.Contains($_) })
    ""
    "{0}: {1} distinct .bact names, {2} resolve, {3} do not" -f $name, $list.Count, $hit.Count, $miss.Count
    foreach ($h in ($hit | Select-Object -First 3)) { "  HIT  $h  <- " + $where[$h] }
    foreach ($m in $miss) { "  MISS $m" }
}
