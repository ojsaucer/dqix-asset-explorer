<#
.SYNOPSIS
Looks for mapname.bin texts inside the scripts of map\*.ambl, to join a name to a map id.

.DESCRIPTION
Reads every mapname record with the proved rule (u16 id, u16 8, u16 length, text),
then opens every map\*.ambl. An .ambl is a NARC, so each .bmbl/.bmdj member is read
as a script and its string and integer arguments are collected. Two joins are tried:
a mapname text that appears in one map, and a mapname id that appears as an integer.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'),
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

$b = [IO.File]::ReadAllBytes((Join-Path $Root 'data\data\bin\mapname.bin'))
$sjis = [Text.Encoding]::GetEncoding(932, [Text.EncoderFallback]::ExceptionFallback, [Text.DecoderFallback]::ExceptionFallback)
$names = New-Object System.Collections.Generic.List[object]
$offset = 0
while ($offset -lt $b.Length) {
    $id = [int]$b[$offset] -bor (([int]$b[$offset + 1]) -shl 8)
    $length = [int]$b[$offset + 4] -bor (([int]$b[$offset + 5]) -shl 8)
    $text = $sjis.GetString($b, $offset + 6, $length)
    $names.Add([pscustomobject]@{ Id = $id; Text = $text; Offset = $offset })
    $offset += 6 + $length
}
"mapname records: {0}" -f $names.Count

$byText = @{}
foreach ($n in $names) { if (-not $byText.ContainsKey($n.Text)) { $byText[$n.Text] = New-Object System.Collections.Generic.List[int] }; $byText[$n.Text].Add($n.Id) }

$idSet = @{}
foreach ($n in $names) { $idSet[$n.Id] = $true }
$mapDir = Join-Path $Root 'data\data\map'
$files = Get-ChildItem -LiteralPath $mapDir -File -Filter *.ambl
"map .ambl files: {0}" -f $files.Count
$matched = New-Object System.Collections.Generic.List[object]
$idHits = New-Object System.Collections.Generic.List[object]
$read = 0; $containers = 0; $parsed = 0; $members = 0
foreach ($file in $files) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    $scripts = New-Object System.Collections.Generic.List[object]
    if ((Test-Path -LiteralPath $file.FullName) -and $bytes.Length -ge 4 -and [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -eq 'NARC') {
        $archive = [NarcReader]::Read($bytes)
        if ($archive.Error) { continue }
        $containers++
        foreach ($member in $archive.Members) {
            $ext = [IO.Path]::GetExtension($member.Name).ToLowerInvariant()
            if ($ext -notin @('.bmbl', '.bmdj', '.bedl', '.bin')) { continue }
            $read = Read-ScriptBound -B $member.Data -Label ($file.Name + '/' + $member.Name)
            if (-not $read.Ok) { $expanded = Try-Lz $member.Data; if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label $member.Name } }
            $members++
            if ($read.Ok) { $scripts.Add($read); $parsed++ }
        }
    }
    else {
        $read = Read-ScriptBound -B $bytes -Label $file.Name
        if (-not $read.Ok) { $expanded = Try-Lz $bytes; if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label $file.Name } }
        $members++
        if ($read.Ok) { $scripts.Add($read); $parsed++ }
    }
    foreach ($script in $scripts) {
        $hits = @{}; $ints = @{}
        foreach ($instruction in $script.Instructions) {
            foreach ($argument in $instruction.Args) {
                if ($argument -is [string] -and $byText.ContainsKey($argument)) { $hits[$argument] = $true }
                elseif ($argument -is [int] -and $idSet.ContainsKey($argument)) { $ints[$argument] = $true }
            }
        }
        foreach ($text in $hits.Keys) { $matched.Add([pscustomobject]@{ Map = $file.BaseName; Text = $text; Ids = ($byText[$text] -join ',') }) }
        foreach ($value in $ints.Keys) { $idHits.Add([pscustomobject]@{ Map = $file.BaseName; Id = $value }) }
    }
}
"ambl containers read: {0}; script members tried: {1}; parsed: {2}" -f $containers, $members, $parsed
"name hits: {0} in {1} maps" -f $matched.Count, (@($matched | ForEach-Object { $_.Map }) | Sort-Object -Unique).Count
"id hits: {0} in {1} maps" -f $idHits.Count, (@($idHits | ForEach-Object { $_.Map }) | Sort-Object -Unique).Count
""
"first name matches:"
foreach ($row in ($matched | Select-Object -First $Show)) { "  map {0,-8} name id {1,-8} '{2}'" -f $row.Map, $row.Ids, $row.Text }
""
"first id matches:"
foreach ($row in ($idHits | Select-Object -First $Show)) { "  map {0,-8} carries id {1}" -f $row.Map, $row.Id }
""
"ambiguous texts (more than one id): {0}" -f (@($byText.Keys | Where-Object { $byText[$_].Count -gt 1 }).Count)
"records whose text is not unique: {0}" -f ($names.Count - $byText.Count)
