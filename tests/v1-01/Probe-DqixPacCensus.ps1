<#
.SYNOPSIS
Classifies every .pac file in the prepared workspace by container kind.

.DESCRIPTION
Two containers use the .pac extension in this ROM:
  - the Level-5 PAC: 80-byte entry records, name at record+0 (CP932, NUL padded),
    header word 80 at record+64, payload length at record+68,
    next-entry distance at record+72, unknown word at record+76.
  - a NARC: "NARC" stamp at offset 0, handled by the census reader.

This probe counts both, names the members of one chosen archive, and reads two
members back to show their first bytes.

.PARAMETER Root
UNPACKED root of the prepared workspace.

.PARAMETER Detail
Archive name (file name only, e.g. 'bin.pac') to dump in full.

.EXAMPLE
powershell -File Probe-DqixPacCensus.ps1 -Detail 'default.pac'
#>
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED',
    [string]$Detail = '',
    [switch]$List
)

$ErrorActionPreference = 'Stop'

# Reuse the measured NARC reader by pulling its Add-Type block out of the census script.
$census = Join-Path $PSScriptRoot 'Measure-DqixNarcCensus.ps1'
$text = [IO.File]::ReadAllText($census)
$m = [regex]::Match($text, '(?s)Add-Type -TypeDefinition @''\r?\n(.*?)\r?\n''@')
if (-not $m.Success) { throw 'NarcReader Add-Type block not found in the census script.' }
Add-Type -TypeDefinition $m.Groups[1].Value

function Read-U32([byte[]]$b, [int]$o) {
    [uint32]($b[$o] -bor ([uint32]$b[$o+1] -shl 8) -bor ([uint32]$b[$o+2] -shl 16) -bor ([uint32]$b[$o+3] -shl 24))
}

function Test-L5Pac([byte[]]$b) {
    if ($b.Length -lt 80) { return $false }
    if ((Read-U32 $b 64) -ne 80) { return $false }
    $size = Read-U32 $b 68
    $step = Read-U32 $b 72
    if ($size -gt ($b.Length - 80)) { return $false }
    $expected = [uint32](((80 + $size) + 15) -band (-bnot 15))
    return ($step -eq $expected)
}

function Get-Sha256([byte[]]$b, [int]$offset, [int]$length) {
    $slice = New-Object byte[] $length
    [Array]::Copy($b, $offset, $slice, 0, $length)
    $hash = [Security.Cryptography.SHA256]::Create().ComputeHash($slice)
    return (($hash | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Read-L5Pac([byte[]]$b) {
    $rows = New-Object System.Collections.Generic.List[object]
    $offset = 0
    while ($true) {
        if (($b.Length - $offset) -lt 80) { throw ("truncated record at {0}" -f $offset) }
        $zero = $true
        for ($i = 0; $i -lt 80; $i++) { if ($b[$offset + $i] -ne 0) { $zero = $false; break } }
        $size = Read-U32 $b ($offset + 68)
        $step = Read-U32 $b ($offset + 72)
        if ($zero -or ($size -eq [uint32]::MaxValue -and $step -eq [uint32]::MaxValue)) {
            if (($offset + 80) -ne $b.Length) { throw ("data follows end marker at {0}" -f $offset) }
            return $rows
        }
        if ((Read-U32 $b ($offset + 64)) -ne 80) { throw ("bad header word at {0}" -f $offset) }
        $nul = $offset
        while ($nul -lt ($offset + 64) -and $b[$nul] -ne 0) { $nul++ }
        if ($nul -ge ($offset + 64)) { throw ("unterminated name at {0}" -f $offset) }
        $name = [Text.Encoding]::GetEncoding(932).GetString($b, $offset, $nul - $offset)
        $rows.Add([pscustomobject]@{
            Index       = $rows.Count
            Name        = $name
            RecordOffset= $offset
            DataOffset  = $offset + 80
            Length      = [int]$size
            Step        = [int]$step
            Unknown     = (Read-U32 $b ($offset + 76))
        })
        $offset += [int]$step
        if ($rows.Count -gt 100000) { throw 'member limit' }
    }
}

$files = Get-ChildItem -LiteralPath $Root -Recurse -File -Filter *.pac
$kinds = @{}
$nonAsciiNames = 0
$script:endFfff = 0
$script:endZero = 0
$l5 = New-Object System.Collections.Generic.List[object]
$narc = New-Object System.Collections.Generic.List[object]
$other = New-Object System.Collections.Generic.List[object]
$bact = New-Object System.Collections.Generic.List[object]

foreach ($file in $files) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    $rel = $file.FullName.Substring($Root.Length).TrimStart('\')
    $kind = 'other'
    if ($bytes.Length -ge 4 -and [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -eq 'NARC') {
        $kind = 'narc'
        try {
            $archive = [NarcReader]::Read($bytes)
            $narc.Add([pscustomobject]@{ Path = $rel; Members = $archive.Members.Count })
            foreach ($member in $archive.Members) {
                if ($member.Name -like '*.bact') { $bact.Add([pscustomobject]@{ Archive = $rel; Name = $member.Name; Length = $member.Data.Length; Kind = 'narc' }) }
            }
        }
        catch { $other.Add([pscustomobject]@{ Path = $rel; Why = ('NARC refused: ' + $_.Exception.Message) }); $kind = 'narc-refused' }
    }
    elseif (Test-L5Pac $bytes) {
        $kind = 'l5pac'
        try {
            $rows = Read-L5Pac $bytes
            $tail = $bytes.Length - 80
            if ((Read-U32 $bytes ($tail + 68)) -eq [uint32]::MaxValue) { $script:endFfff++ } else { $script:endZero++ }
            $l5.Add([pscustomobject]@{ Path = $rel; Bytes = $bytes.Length; Members = $rows.Count })
            foreach ($row in $rows) {
                if ($row.Name -match '[^\x00-\x7f]') { $script:nonAsciiNames++; "  CP932 NAME {0}: {1}" -f $rel, $row.Name }
                if ($row.Name -like '*.bact') { $bact.Add([pscustomobject]@{ Archive = $rel; Name = $row.Name; Length = $row.Length; Kind = 'l5pac' }) }
            }
        }
        catch { $other.Add([pscustomobject]@{ Path = $rel; Why = ('L5 PAC refused: ' + $_.Exception.Message) }); $kind = 'l5pac-refused' }
    }
    else {
        $stamp = ''
        if ($bytes.Length -ge 4) { $stamp = [BitConverter]::ToString($bytes, 0, 4) }
        $other.Add([pscustomobject]@{ Path = $rel; Why = ('unknown stamp ' + $stamp) })
    }
    if (-not $kinds.ContainsKey($kind)) { $kinds[$kind] = 0 }
    $kinds[$kind]++
}

"pac files: {0}" -f $files.Count
"kinds:"
$kinds.GetEnumerator() | Sort-Object Name | ForEach-Object { "  {0,-16} {1}" -f $_.Key, $_.Value }
"L5 PAC members total: {0}" -f (($l5 | Measure-Object Members -Sum).Sum)
"L5 names with a non-ASCII byte: {0}" -f $script:nonAsciiNames
"L5 end marker: 0xFFFFFFFF {0}, all-zero {1}" -f $script:endFfff, $script:endZero
"NARC .pac members total: {0}" -f (($narc | Measure-Object Members -Sum).Sum)
"unknown / refused: {0}" -f $other.Count
foreach ($row in $other) { "  REFUSED {0}: {1}" -f $row.Path, $row.Why }

""
".bact members across .pac archives: {0}" -f $bact.Count
$bact | Group-Object Archive | Sort-Object Count -Descending | Select-Object -First 10 | ForEach-Object { "  {0,-40} {1}" -f $_.Name, $_.Count }

if ($List) {
    ""
    "per-archive member table:"
    foreach ($row in ($l5 | Sort-Object Path)) {
        $bytes = [IO.File]::ReadAllBytes((Join-Path $Root $row.Path))
        $names = (Read-L5Pac $bytes | ForEach-Object { $_.Name }) -join ', '
        "L5  {0}  {1}  [{2}]" -f $row.Path, $row.Members, $names
    }
    foreach ($row in ($narc | Sort-Object Path)) {
        $bytes = [IO.File]::ReadAllBytes((Join-Path $Root $row.Path))
        $names = ([NarcReader]::Read($bytes).Members | ForEach-Object { $_.Name }) -join ', '
        "NARC {0}  {1}  [{2}]" -f $row.Path, $row.Members, $names
    }
}

if ($Detail) {
    $target = $files | Where-Object { $_.Name -eq $Detail } | Select-Object -First 1
    if (-not $target) { throw ("archive not found: " + $Detail) }
    $bytes = [IO.File]::ReadAllBytes($target.FullName)
    $sha = (Get-FileHash -LiteralPath $target.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    ""
    "archive: {0}" -f $target.FullName.Substring($Root.Length).TrimStart('\')
    "sha256:  {0}" -f $sha
    "bytes:   {0}" -f $bytes.Length
    $rows = Read-L5Pac $bytes
    "members: {0}" -f $rows.Count
    ""
    $rows | Format-Table Index, RecordOffset, DataOffset, Length, Step, Unknown, Name -AutoSize | Out-String -Width 200
    foreach ($row in ($rows | Select-Object -First 2)) {
        $slice = New-Object byte[] 16
        [Array]::Copy($bytes, $row.DataOffset, $slice, 0, [Math]::Min(16, $row.Length))
        "member[{0}] {1}: first 16 = {2}" -f $row.Index, $row.Name, ([BitConverter]::ToString($slice))
        "member[{0}] sha256 = {1}" -f $row.Index, (Get-Sha256 $bytes $row.DataOffset $row.Length)
    }
}
