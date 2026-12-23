<#
.SYNOPSIS
Looks for mapname region ids (20000 and up) inside the script of each map\*.ambl.

.DESCRIPTION
The low ids (1, 3) are common constants and are ignored. This probe keeps only ids
of 19999 and above, reports which map carries which id, and prints the opcode that
carried it, so a join is either shown or not.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'),
    [int]$Show = 12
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
$sjis = [Text.Encoding]::GetEncoding(932)
$nameById = @{}
$offset = 0
while ($offset -lt $b.Length) {
    $id = [int]$b[$offset] -bor (([int]$b[$offset + 1]) -shl 8)
    $length = [int]$b[$offset + 4] -bor (([int]$b[$offset + 5]) -shl 8)
    if ($id -ge 19999 -and -not $nameById.ContainsKey($id)) { $nameById[$id] = $sjis.GetString($b, $offset + 6, $length) }
    $offset += 6 + $length
}
"region ids 19999 and above: {0}" -f $nameById.Count

$rows = New-Object System.Collections.Generic.List[object]
foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $Root 'data\data\map') -File -Filter *.ambl)) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    if ([Text.Encoding]::ASCII.GetString($bytes, 0, 4) -ne 'NARC') { continue }
    $archive = [NarcReader]::Read($bytes)
    if ($archive.Error) { continue }
    foreach ($member in $archive.Members) {
        $ext = [IO.Path]::GetExtension($member.Name).ToLowerInvariant()
        if ($ext -notin @('.bmbl', '.bmdj', '.bedl', '.bin')) { continue }
        $script = Read-ScriptBound -B $member.Data -Label $member.Name
        if (-not $script.Ok) { $expanded = Try-Lz $member.Data; if ($null -ne $expanded) { $script = Read-ScriptBound -B $expanded -Label $member.Name } }
        if (-not $script.Ok) { continue }
        foreach ($instruction in $script.Instructions) {
            for ($i = 0; $i -lt $instruction.Args.Count; $i++) {
                $argument = $instruction.Args[$i]
                if ($argument -is [int] -and $nameById.ContainsKey($argument)) {
                    $rows.Add([pscustomobject]@{ Map = $file.BaseName; Id = $argument; Opcode = ('0x' + $instruction.Opcode.ToString('x2')) })
                }
            }
        }
    }
}
"id hits: {0} in {1} maps" -f $rows.Count, (@($rows | ForEach-Object { $_.Map }) | Sort-Object -Unique).Count
""
"per id: map count"
foreach ($group in ($rows | Group-Object Id | Sort-Object Name)) {
    "  id {0,5}  {1,3} maps  '{2}'" -f $group.Name, (@($group.Group | ForEach-Object { $_.Map }) | Sort-Object -Unique).Count, $nameById[[int]$group.Name]
}
""
"first rows:"
foreach ($row in ($rows | Select-Object -First $Show)) { "  map {0,-8} id {1,5} opcode {2}  '{3}'" -f $row.Map, $row.Id, $row.Opcode, $nameById[$row.Id] }
""
"opcodes that carry a region id:"
$rows | Group-Object Opcode | Sort-Object Count -Descending | ForEach-Object { "  {0}  {1}" -f $_.Name, $_.Count }
