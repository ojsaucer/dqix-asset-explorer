<#
.SYNOPSIS
Dumps the .bmbl header of one map and scans every map .bmbl for a map name id outside the instructions.

.DESCRIPTION
A .bmbl is a script: u32 count, u32 string-pool offset, u32 pool size, u32 word at +12,
and instructions from 16 up to the pool offset. The header is those first 16 bytes.
Between the last instruction and the pool offset there may be a gap.

This probe prints the header of one .bmbl, then for every .bmbl in map\*.ambl:
  - the distribution of the header words,
  - whether any header u16/u32 equals a mapname.bin id,
  - whether the gap after the instructions is all zero,
  - whether any gap u16/u32 equals a mapname.bin id.
Instruction bytes are found with the census reader, so nothing in the stream is counted as header.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'),
    [string]$Map = 'B01M05',
    [int]$Show = 20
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

# Instruction size, the same arithmetic the reader uses.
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

# mapname.bin records, with the proved rule.
$names = [IO.File]::ReadAllBytes((Join-Path $Root 'data\data\bin\mapname.bin'))
$sjis = [Text.Encoding]::GetEncoding(932)
$idSet = @{}
$offset = 0
while ($offset -lt $names.Length) {
    $id = [int]$names[$offset] -bor (([int]$names[$offset + 1]) -shl 8)
    $length = [int]$names[$offset + 4] -bor (([int]$names[$offset + 5]) -shl 8)
    if (-not $idSet.ContainsKey($id)) { $idSet[$id] = $sjis.GetString($names, $offset + 6, $length) }
    $offset += 6 + $length
}
"mapname ids: {0}" -f $idSet.Count

function Get-BmblMembers {
    param([string]$Base)
    $path = Join-Path $Root ('data\data\map\' + $Base + '.ambl')
    if (-not (Test-Path $path)) { return @() }
    $archive = [NarcReader]::Read([IO.File]::ReadAllBytes($path))
    if ($archive.Error) { return @() }
    $out = New-Object System.Collections.Generic.List[object]
    foreach ($member in $archive.Members) {
        if ([IO.Path]::GetExtension($member.Name).ToLowerInvariant() -ne '.bmbl') { continue }
        $data = $member.Data
        if ($data.Length -ge 4 -and ($data[0] -eq 0x10 -or $data[0] -eq 0x11)) {
            $expanded = Try-Lz $data
            if ($null -ne $expanded) { $data = $expanded }
        }
        $out.Add([pscustomobject]@{ Name = $member.Name; Data = $data })
    }
    return $out
}

$members = @(Get-BmblMembers $Map)
"map {0} .bmbl members: {1}" -f $Map, $members.Count
foreach ($member in $members) {
    $data = $member.Data
    if ($data.Length -lt 16) { "  {0}: too short" -f $member.Name; continue }
    $count = [BitConverter]::ToUInt32($data, 0)
    $start = [BitConverter]::ToUInt32($data, 4)
    $slen = [BitConverter]::ToUInt32($data, 8)
    $word12 = [BitConverter]::ToUInt32($data, 12)
    $end = 16
    $read = Read-ScriptBound -B $data -Label $member.Name
    if ($read.Ok) { $end = Get-InstructionEnd $data $count }
    $gap = $start - $end
    $gapZero = $true
    for ($i = $end; $i -lt $start; $i++) { if ($data[$i] -ne 0) { $gapZero = $false; break } }
    ""
    "member {0}: bytes {1}; count {2}; pool at {3}; pool {4} bytes; word+12 {5}" -f $member.Name, $data.Length, $count, $start, $slen, $word12
    "  header: count {0}, pool {1}, pool size {2}, word+12 {3}" -f $count, $start, $slen, $word12
    "  instructions 16..{0} ({1} bytes); gap {2}..{3} = {4} bytes, all zero: {5}" -f $end, ($end - 16), $end, $start, $gap, $gapZero
    $limit = [Math]::Min($data.Length, 80)
    for ($row = 0; $row -lt $limit; $row += 16) {
        $stop = [Math]::Min($row + 15, $data.Length - 1)
        $hex = (($data[$row..$stop] | ForEach-Object { $_.ToString('x2') }) -join ' ')
        "  {0,4}  {1}" -f $row, $hex
    }
    $gapHex = 'none'
    if ($gap -gt 0) { $gapHex = (($data[$end..($start - 1)] | ForEach-Object { $_.ToString('x2') }) -join ' ') }
    "  gap bytes: {0}" -f $gapHex
    $nul = 0
    for ($i = $start; $i -lt $start + $slen; $i++) { if ($data[$i] -eq 0) { $nul++ } }
    "  NUL bytes in the pool: {0}; word+12 {1}" -f $nul, $word12
    $rows = New-Object System.Collections.Generic.List[string]
    foreach ($at in @(0, 4, 8, 12)) {
        $value = [BitConverter]::ToUInt32($data, $at)
        $mark = if ($idSet.ContainsKey([int]$value)) { "  <- mapname id '{0}'" -f $idSet[[int]$value] } else { '' }
        [void]$rows.Add(('  +{0,3} u32 {1,10}{2}' -f $at, $value, $mark))
    }
    "  header u32 values:"
    $rows | ForEach-Object { $_ }
}

""
$word12Values = @{}
$headerIdHits = New-Object System.Collections.Generic.List[object]
$gapIdHits = New-Object System.Collections.Generic.List[object]
$maps = 0; $members2 = 0; $withGap = 0; $nonzeroGap = 0
$stringCountMatch = 0; $stringCountTest = 0
$gapShapes = @{}
$textHits = New-Object System.Collections.Generic.List[object]
foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $Root 'data\data\map') -File -Filter *.ambl)) {
    $maps++
    foreach ($member in @(Get-BmblMembers $file.BaseName)) {
        $members2++
        $data = $member.Data
        if ($data.Length -lt 16) { continue }
        $start = [BitConverter]::ToUInt32($data, 4)
        if ($start -lt 16 -or $start -gt $data.Length) { continue }
        $read = Read-ScriptBound -B $data -Label $member.Name
        if (-not $read.Ok) { continue }
        $end = Get-InstructionEnd $data ([BitConverter]::ToUInt32($data, 0))
        if ($end -gt $start) { continue }
        $word12 = [BitConverter]::ToUInt32($data, 12)
        if (-not $word12Values.ContainsKey($word12)) { $word12Values[$word12] = 0 }
        $word12Values[$word12]++
        if ($start -gt $end) { $withGap++ }
        $gapZero = $true
        for ($i = $end; $i -lt $start; $i++) { if ($data[$i] -ne 0) { $gapZero = $false; break } }
        if (-not $gapZero) { $nonzeroGap++ }
        for ($at = 0; $at + 2 -le 16; $at += 2) {
            $value = [int]$data[$at] -bor (([int]$data[$at + 1]) -shl 8)
            if ($idSet.ContainsKey($value)) { $headerIdHits.Add([pscustomobject]@{ Map = $file.BaseName; Member = $member.Name; At = $at; Value = $value }) }
        }
        for ($at = 0; $at + 4 -le 16; $at += 2) {
            $value = [BitConverter]::ToUInt32($data, $at)
            if ($value -le 65535 -and $idSet.ContainsKey([int]$value)) { $headerIdHits.Add([pscustomobject]@{ Map = $file.BaseName; Member = $member.Name; At = ('u32+' + $at); Value = $value }) }
        }
        for ($at = $end; $at + 4 -le $start; $at += 2) {
            $value = [BitConverter]::ToUInt32($data, $at)
            if ($value -le 65535 -and $idSet.ContainsKey([int]$value)) { $gapIdHits.Add([pscustomobject]@{ Map = $file.BaseName; Member = $member.Name; At = ('u32+' + $at); Value = $value }) }
        }
        $slen = [BitConverter]::ToUInt32($data, 8)
        if ($start + $slen -le $data.Length) {
            $nul = 0
            for ($i = $start; $i -lt $start + $slen; $i++) { if ($data[$i] -eq 0) { $nul++ } }
            $stringCountTest++
            if ($nul -eq [int]$word12) { $stringCountMatch++ }
        }
        if ($start + $slen -le $data.Length) {
            $at = $start
            while ($at -lt $start + $slen) {
                $stop = $at
                while ($stop -lt $start + $slen -and $data[$stop] -ne 0) { $stop++ }
                if ($stop -gt $at) {
                    $text = $sjis.GetString($data, $at, $stop - $at)
                    if ($idSet.Values -contains $text) { $textHits.Add([pscustomobject]@{ Map = $file.BaseName; Member = $member.Name; Text = $text }) }
                }
                $at = $stop + 1
            }
        }
        $shape = if ($start -gt $end) { (($data[$end..($start - 1)] | ForEach-Object { $_.ToString('x2') }) -join ' ') } else { 'none' }
        if (-not $gapShapes.ContainsKey($shape)) { $gapShapes[$shape] = 0 }
        $gapShapes[$shape]++
    }
}
function Get-MapIdHitCount($rows) { return @($rows | Where-Object { $_.Value -ge 19999 }).Count }
"header scan: maps {0}; parsed .bmbl members {1}; header u16 mapname-id hits {2} (id 19999+: {3})" -f $maps, $members2, $headerIdHits.Count, (Get-MapIdHitCount $headerIdHits)
"pool strings that equal a mapname text: {0}" -f $textHits.Count
"  members with a gap after the instructions: {0}; gaps not all zero: {1}" -f $withGap, $nonzeroGap
"  gap u16 mapname-id hits: {0}" -f $gapIdHits.Count
"word+12 values: {0}" -f (($word12Values.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0}x{1}' -f $_.Key, $_.Value }) -join ' ')
"word+12 equals the NUL count of the pool: {0} of {1}" -f $stringCountMatch, $stringCountTest
"gap shapes (top 5):"
$gapShapes.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 5 | ForEach-Object { "  {0,4}x  {1}" -f $_.Value, $_.Key }
"header hits by field:"
$headerIdHits | Group-Object At | Sort-Object Name | ForEach-Object { "  {0,-9} {1,4} hits" -f $_.Name, $_.Count }
"header hits:"
$headerIdHits | Select-Object -First $Show | ForEach-Object { "  map {0,-8} {1,-12} +{2} id {3}" -f $_.Map, $_.Member, $_.At, $_.Value }
"gap hits:"
$gapIdHits | Select-Object -First $Show | ForEach-Object { "  map {0,-8} {1,-12} +{2} id {3}" -f $_.Map, $_.Member, $_.At, $_.Value }
