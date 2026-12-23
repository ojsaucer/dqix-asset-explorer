<#
.SYNOPSIS
Scans the .bmdj header and the 41-byte .dat member of an .ambl for a map name id.

.DESCRIPTION
Two file kinds are tested with the same counted scan the .bmbl header got:
  - every .bmdj member of map\*.amdj: the 16 header bytes, the padding after the
    instructions, and the string pool, against the 461 mapname.bin ids and the
    134 texts;
  - every .dat member of map\*.ambl: every u16 and u32 at every byte offset, and
    its size spread and hex dump for two maps.
The probe also checks whether the .bmdj header word at +0x0C equals its pool's
NUL count, as it does for .bmbl.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'),
    [string]$ShowMap = 'B01M05',
    [int]$Show = 6
)
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '..\..'
Push-Location $repo
try {
    . .\scripts\CompileAll2.ps1 | Out-Null
    if (-not ('DqixLzDecompressor' -as [type])) { Add-Type -Path (Join-Path $repo 'src\DqixDesktop\Containers\DqixLzDecompressor.cs') }
    if (-not ('NarcReader' -as [type])) {
        $narcText = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixNarcCensus.ps1') -Raw
        $narcMatch = [regex]::Match($narcText, "(?s)Add-Type -TypeDefinition @'\r?\n(.*?)\r?\n'@")
        if (-not $narcMatch.Success) { throw 'NARC reader source not found in the census script.' }
        Add-Type -TypeDefinition $narcMatch.Groups[1].Value
    }
} finally { Pop-Location }

$census = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixScriptOpcodeCensus.ps1') -Raw
foreach ($function in @('Read-ScriptBound', 'Try-Lz')) {
    $m = [regex]::Match($census, "(?ms)^function $function \{.*?^\}")
    if (-not $m.Success) { throw "function $function not found in the census script." }
    Invoke-Expression $m.Value
}

function Get-InstructionEnd {
    param([byte[]]$B, [int]$Count)
    $pos = 16
    for ($j = 0; $j -lt $Count; $j++) {
        $argc = [int]$B[$pos + 2]
        $argsAt = $pos + ((3 + (($argc + 3) -shr 2) + 3) -band (-bnot 3))
        $pos = $argsAt + $argc * 4
    }
    return $pos
}

$names = [IO.File]::ReadAllBytes((Join-Path $Root 'data\data\bin\mapname.bin'))
$sjis = [Text.Encoding]::GetEncoding(932)
$idSet = @{}
$textSet = @{}
$offset = 0
while ($offset -lt $names.Length) {
    $id = [int]$names[$offset] -bor (([int]$names[$offset + 1]) -shl 8)
    $length = [int]$names[$offset + 4] -bor (([int]$names[$offset + 5]) -shl 8)
    $text = $sjis.GetString($names, $offset + 6, $length)
    if (-not $idSet.ContainsKey($id)) { $idSet[$id] = $text }
    $textSet[$text] = 1
    $offset += 6 + $length
}
"mapname ids: {0}; texts: {1}" -f $idSet.Count, $textSet.Count

$highHits = 0; $headerHits = 0; $gapHits = 0; $textHits = 0
$bmdj = 0; $bmdjParsed = 0; $nulMatch = 0; $nulTested = 0
$word12 = @{}
foreach ($archive in (Get-ChildItem -LiteralPath (Join-Path $Root 'data\data\map') -File -Filter *.amdj)) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($archive.FullName))
    if ($narc.Error) { continue }
    foreach ($member in $narc.Members) {
        if ([IO.Path]::GetExtension($member.Name).ToLowerInvariant() -ne '.bmdj') { continue }
        $bmdj++
        $data = $member.Data
        if ($data.Length -ge 4 -and ($data[0] -eq 0x10 -or $data[0] -eq 0x11)) {
            $expanded = Try-Lz $data
            if ($null -ne $expanded) { $data = $expanded }
        }
        if ($data.Length -lt 16) { continue }
        $read = Read-ScriptBound -B $data -Label $member.Name
        if (-not $read.Ok) { continue }
        $bmdjParsed++
        $start = [BitConverter]::ToUInt32($data, 4)
        $slen = [BitConverter]::ToUInt32($data, 8)
        $w12 = [BitConverter]::ToUInt32($data, 12)
        $end = Get-InstructionEnd $data ([BitConverter]::ToUInt32($data, 0))
        if ($start -gt $data.Length -or $end -gt $start) { continue }
        if (-not $word12.ContainsKey($w12)) { $word12[$w12] = 0 }
        $word12[$w12]++
        for ($at = 0; $at + 2 -le 16; $at += 2) {
            $v = [int]$data[$at] -bor (([int]$data[$at + 1]) -shl 8)
            if ($idSet.ContainsKey($v)) { $headerHits++; if ($v -ge 19999) { $highHits++ } }
        }
        for ($at = 0; $at + 4 -le 16; $at += 2) {
            $v = [BitConverter]::ToUInt32($data, $at)
            if ($v -le 65535 -and $idSet.ContainsKey([int]$v)) { $headerHits++; if ($v -ge 19999) { $highHits++ } }
        }
        for ($at = $end; $at + 2 -le $start; $at += 2) {
            $v = [int]$data[$at] -bor (([int]$data[$at + 1]) -shl 8)
            if ($idSet.ContainsKey($v)) { $gapHits++; if ($v -ge 19999) { $highHits++ } }
        }
        for ($at = $end; $at + 4 -le $start; $at += 2) {
            $v = [BitConverter]::ToUInt32($data, $at)
            if ($v -le 65535 -and $idSet.ContainsKey([int]$v)) { $gapHits++; if ($v -ge 19999) { $highHits++ } }
        }
        if ($start + $slen -le $data.Length) {
            $nul = 0
            for ($i = $start; $i -lt $start + $slen; $i++) { if ($data[$i] -eq 0) { $nul++ } }
            $nulTested++
            if ($nul -eq [int]$w12) { $nulMatch++ }
            $at = $start
            while ($at -lt $start + $slen) {
                $stop = $at
                while ($stop -lt $start + $slen -and $data[$stop] -ne 0) { $stop++ }
                if ($stop -gt $at) {
                    $text = $sjis.GetString($data, $at, $stop - $at)
                    if ($textSet.ContainsKey($text)) { $textHits++ }
                }
                $at = $stop + 1
            }
        }
    }
}
"bmdj members: {0}; parsed: {1}" -f $bmdj, $bmdjParsed
"bmdj header u16/u32 mapname-id hits: {0} (id 19999+: {1})" -f $headerHits, $highHits
"bmdj padding hits: {0}; pool texts that equal a mapname text: {1}" -f $gapHits, $textHits
"bmdj word+12 equals pool NUL count: {0} of {1}; values: {2}" -f $nulMatch, $nulTested, (($word12.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')

# The .dat member of an .ambl.
$datSizes = @{}
$datHits = 0; $datHigh = 0; $datCount = 0
$datLz = 0; $datExpandedHits = 0; $datExpandedHigh = 0; $datScript = 0
$datExamples = New-Object System.Collections.Generic.List[object]
foreach ($archive in (Get-ChildItem -LiteralPath (Join-Path $Root 'data\data\map') -File -Filter *.ambl)) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($archive.FullName))
    if ($narc.Error) { continue }
    foreach ($member in $narc.Members) {
        if ([IO.Path]::GetExtension($member.Name).ToLowerInvariant() -ne '.dat') { continue }
        $datCount++
        $data = $member.Data
        if (-not $datSizes.ContainsKey($data.Length)) { $datSizes[$data.Length] = 0 }
        $datSizes[$data.Length]++
        for ($at = 0; $at + 2 -le $data.Length; $at++) {
            $v = [int]$data[$at] -bor (([int]$data[$at + 1]) -shl 8)
            if ($idSet.ContainsKey($v)) { $datHits++; if ($v -ge 19999) { $datHigh++ } }
        }
        for ($at = 0; $at + 4 -le $data.Length; $at++) {
            $v = [BitConverter]::ToUInt32($data, $at)
            if ($v -le 65535 -and $idSet.ContainsKey([int]$v)) { $datHits++; if ($v -ge 19999) { $datHigh++ } }
        }
        $expanded = $null
        if ($data.Length -ge 8 -and ($data[0] -eq 0x10 -or $data[0] -eq 0x11)) { $expanded = Try-Lz $data }
        if ($null -ne $expanded) {
            $datLz++
            for ($at = 0; $at + 2 -le $expanded.Length; $at++) {
                $v = [int]$expanded[$at] -bor (([int]$expanded[$at + 1]) -shl 8)
                if ($idSet.ContainsKey($v)) { $datExpandedHits++; if ($v -ge 19999) { $datExpandedHigh++ } }
            }
            $read = Read-ScriptBound -B $expanded -Label $member.Name
            if ($read.Ok) { $datScript++ }
        }
        if ($archive.BaseName -eq $ShowMap) {
            $datExamples.Add([pscustomobject]@{ Map = $archive.BaseName; Name = $member.Name; Data = $data; Expanded = $expanded })
        }
    }
}
".dat members: {0}; sizes: {1}" -f $datCount, (($datSizes.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0}B x{1}' -f $_.Key, $_.Value }) -join ', ')
".dat u16/u32 mapname-id hits: {0} (id 19999+: {1})" -f $datHits, $datHigh
".dat members that start with 0x10/0x11 and expand: {0}; parse as a script: {1}" -f $datLz, $datScript
".dat expanded mapname-id hits: {0} (id 19999+: {1})" -f $datExpandedHits, $datExpandedHigh
foreach ($e in $datExamples) {
    ""
    "member {0}/{1}: {2} bytes" -f $e.Map, $e.Name, $e.Data.Length
    for ($row = 0; $row -lt $e.Data.Length; $row += 16) {
        $stop = [Math]::Min($row + 15, $e.Data.Length - 1)
        $hex = (($e.Data[$row..$stop] | ForEach-Object { $_.ToString('x2') }) -join ' ')
        "  {0,4}  {1}" -f $row, $hex
    }
    if ($null -ne $e.Expanded) {
        "  expanded: {0} bytes" -f $e.Expanded.Length
        for ($row = 0; $row -lt $e.Expanded.Length; $row += 16) {
            $stop = [Math]::Min($row + 15, $e.Expanded.Length - 1)
            $hex = (($e.Expanded[$row..$stop] | ForEach-Object { $_.ToString('x2') }) -join ' ')
            "  {0,4}  {1}" -f $row, $hex
        }
    }
}
