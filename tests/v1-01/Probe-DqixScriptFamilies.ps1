# Two probes:
#   1. The three .npc members the census refused: show the first 16 bytes of each member as stored.
#   2. Opcode 0x6c in BMBL and 0x73 in BMDJ: does a 0x6c name resolve to a stored .nsbtx member of the
#      same archive, and what shape do the 0x73 arguments have?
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
        # The NARC reader is the census script's own inline type; reuse that text, not a copy.
        $text = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixNarcCensus.ps1') -Raw
        $match = [regex]::Match($text, "(?s)Add-Type -TypeDefinition @'\r?\n(.*?)\r?\n'@")
        if (-not $match.Success) { throw 'NARC reader source not found in the census script.' }
        Add-Type -TypeDefinition $match.Groups[1].Value
    }
} finally { Pop-Location }

Write-Host '== the three refused .npc members, as stored'
foreach ($spec in @(@{A = 'D14.npc'; M = 'D14npc.bin' }, @{A = 'S06.npc'; M = 'S06npc.bin' }, @{A = 'S12.npc'; M = 'S12place.bin' })) {
    $path = Join-Path $Root ('scenario\' + $spec.A)
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($path))
    $member = $narc.Members | Where-Object { $_.Name -eq $spec.M } | Select-Object -First 1
    if ($null -eq $member) { Write-Host ("{0}: member missing" -f $spec.M); continue }
    $b = $member.Data
    $hex = ($b[0..([Math]::Min(15, $b.Length - 1))] | ForEach-Object { $_.ToString('x2') }) -join ' '
    $declared = if ($b.Length -ge 4) { [BitConverter]::ToUInt32($b, 0) } else { 0 }
    Write-Host ("{0} stored {1} bytes, first 16: {2}" -f $spec.M, $b.Length, $hex)
    if ($b.Length -ge 4 -and ($b[0] -eq 0x10 -or $b[0] -eq 0x11)) {
        $size = ([int]$b[1]) -bor (([int]$b[2]) -shl 8) -bor (([int]$b[3]) -shl 16)
        Write-Host ("  LZ{0} header, declared decoded size {1}; plain read would see header word {2}" -f ($(if ($b[0] -eq 0x10) { '10' } else { '11' })), $size, $declared)
    } else {
        Write-Host ("  no LZ stamp; header word {0}, second {1}, third {2}" -f $declared, [BitConverter]::ToUInt32($b, 4), [BitConverter]::ToUInt32($b, 8))
    }
}

Write-Host ''
Write-Host '== opcode 0x6c in BMBL: name against a stored member'
$ambls = Get-ChildItem (Join-Path $Root 'map') -Filter '*.ambl'
$withName = 0; $totalNames = 0; $resolved = 0; $unresolved = New-Object System.Collections.ArrayList
$groupSamples = New-Object System.Collections.ArrayList
foreach ($ambl in $ambls) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($ambl.FullName))
    if ($narc.Error) { continue }
    $members = @{}
    foreach ($m in $narc.Members) { if ($m.Name) { $members[$m.Name.ToLowerInvariant()] = $true } }
    foreach ($m in $narc.Members) {
        if (-not $m.Name -or -not $m.Name.EndsWith('.bmbl', [StringComparison]::OrdinalIgnoreCase)) { continue }
        $data = $m.Data
        if ($data.Length -ge 4 -and ($data[0] -eq 0x10 -or $data[0] -eq 0x11)) {
            try { $data = [DqixLzDecompressor]::Decompress($data) } catch { continue }
        }
        try { $ins = [DqixAreaScenes]::ReadScript($data) } catch { continue }
        if ($ins.Count -gt 0) { $withName++ }
        foreach ($i in $ins) {
            if ($i.Opcode -eq 0x6c) {
                foreach ($a in $i.Args) {
                    if ($a -isnot [string] -or $a.Length -eq 0) { continue }
                    $totalNames++
                    $key = ($a + '.nsbtx').ToLowerInvariant()
                    if ($members.ContainsKey($key)) { $resolved++ }
                    elseif ($unresolved.Count -lt 5) { [void]$unresolved.Add($ambl.Name + ' -> ' + $a) }
                }
            }
        }
        if ($groupSamples.Count -lt 1) {
            foreach ($i in $ins) { if ($i.Opcode -eq 0x65) { $parts = ($i.Args | ForEach-Object { [string]$_ }) -join ', '; [void]$groupSamples.Add($m.Name + ' 0x65 (' + $parts + ')'); break } }
        }
    }
}
Write-Host ("archives with a parsed .bmbl: {0} of {1}" -f $withName, $ambls.Count)
Write-Host ("0x6c string arguments: {0}; names with a stored .nsbtx member: {1}; without: {2}" -f $totalNames, $resolved, ($totalNames - $resolved))
$unresolved | ForEach-Object { Write-Host "  no member: $_" }
$groupSamples | ForEach-Object { Write-Host "  sample $_" }

Write-Host ''
Write-Host '== opcode 0x73 in BMDJ: argument shapes'
$amdj = Get-ChildItem (Join-Path $Root 'map') -Filter '*.amdj'
$count73 = 0; $files73 = 0; $samples = New-Object System.Collections.ArrayList
foreach ($a in $amdj) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($a.FullName))
    if ($narc.Error) { continue }
    foreach ($m in $narc.Members) {
        if (-not $m.Name -or -not $m.Name.EndsWith('.bmdj', [StringComparison]::OrdinalIgnoreCase)) { continue }
        $data = $m.Data
        if ($data.Length -ge 4 -and ($data[0] -eq 0x10 -or $data[0] -eq 0x11)) {
            try { $data = [DqixLzDecompressor]::Decompress($data) } catch { continue }
        }
        try { $ins = [DqixAreaScenes]::ReadScript($data) } catch { continue }
        $found = 0
        foreach ($i in $ins) {
            if ($i.Opcode -ne 0x73) { continue }
            $found++; $count73++
            if ($samples.Count -lt 3) {
                $kinds = ($i.Args | ForEach-Object { if ($_ -is [double]) { 'f' } elseif ($_ -is [int]) { 'i' } elseif ($_ -is [string]) { 's' } else { '?' } }) -join ''
                $parts = ($i.Args | ForEach-Object { [string]$_ }) -join ', '
                [void]$samples.Add(($m.Name + ' [' + $kinds + '] (' + $parts + ')'))
            }
        }
        if ($found -gt 0) { $files73++ }
    }
}
Write-Host ("0x73 instructions in map archives: {0} in {1} files" -f $count73, $files73)
$samples | ForEach-Object { Write-Host "  sample $_" }

Write-Host ''
Write-Host '== where 0x73 does live'
$hits = New-Object System.Collections.ArrayList
$where = @{}
foreach ($file in (Get-ChildItem $Root -Recurse -File)) {
    $ext = $file.Extension.ToLowerInvariant()
    $labels = @()
    if ($ext -in @('.bin', '.dat')) { $labels += @(@{ Label = $file.Name; Data = [IO.File]::ReadAllBytes($file.FullName) }) }
    if ($ext -in @('.ambl', '.amdj', '.npc')) {
        $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($file.FullName))
        if ($narc.Error) { continue }
        foreach ($m in $narc.Members) { if ($m.Name) { $labels += @(@{ Label = $file.Name + '/' + $m.Name; Data = $m.Data }) } }
    }
    foreach ($l in $labels) {
        $data = $l.Data
        if ($data.Length -ge 4 -and ($data[0] -eq 0x10 -or $data[0] -eq 0x11)) {
            $size = ([int]$data[1]) -bor (([int]$data[2]) -shl 8) -bor (([int]$data[3]) -shl 16)
            if ($size -ge 32 -and $size -ne $data.Length) { try { $data = [DqixLzDecompressor]::Decompress($data) } catch { } }
        }
        try { $ins = [DqixAreaScenes]::ReadScript($data) } catch { continue }
        $n = 0
        foreach ($i in $ins) { if ($i.Opcode -eq 0x73) { $n++ } }
        if ($n -gt 0) {
            $key = [IO.Path]::GetExtension($l.Label).ToLowerInvariant()
            if (-not $where.ContainsKey($key)) { $where[$key] = 0 }
            $where[$key]++
            if ($hits.Count -lt 4) {
                $first = ($ins | Where-Object { $_.Opcode -eq 0x73 } | Select-Object -First 1)
                $parts = ($first.Args | ForEach-Object { [string]$_ }) -join ', '
                [void]$hits.Add(($l.Label + ' (' + $n + 'x) (' + $parts + ')'))
            }
        }
    }
}
Write-Host 'files with 0x73, by member extension:'
$where.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { Write-Host ("  {0,5}  {1}" -f $_.Value, $_.Key) }
$hits | ForEach-Object { Write-Host "  sample $_" }
