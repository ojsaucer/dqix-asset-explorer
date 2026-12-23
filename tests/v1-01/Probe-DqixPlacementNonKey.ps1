<#
.SYNOPSIS
Tests the 0x74 first values that are not 0x6c keys, and compares the repeated
24-argument placement bodies.

.DESCRIPTION
For every map with a .bmbl and a companion .amdj, the .bmdj scripts give four
candidate key sets: the 0x6c keys, the 0x6d first arguments (and every integer
argument of 0x6d), the 0x6f first arguments, and the 0x6f second arguments.
Every 0x74 that has an argument and whose first value is not a 0x6c key of its
own map is tested against each set, against the 0x73 ids of the same script and
of the same map, against the 0-based index and the 0x6f count, and against the
0x6c keys of every map in the corpus.

Every 24-argument 0x74 is kept with the 0x73 before it. The bodies are grouped
by their full argument tuple. A group with more than one record is a repeat; the
script prints the members of each group and whether their paired 0x73 records
are identical. A second grouping uses slot 0 alone, and prints which slots vary
inside the group.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'),
    [int]$Show = 10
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

function Get-Script {
    param([byte[]]$Data)
    $read = Read-ScriptBound -B $Data -Label 'member'
    if (-not $read.Ok) {
        $expanded = Try-Lz $Data
        if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label 'member' }
    }
    return $read
}

$nonKey = New-Object System.Collections.Generic.List[object]
$shape24 = New-Object System.Collections.Generic.List[object]
$allKeys = @{}; $allKeyMaps = @{}
$sixdTuples = New-Object System.Collections.Generic.List[object]
$sixfFirst = New-Object System.Collections.Generic.List[int]
$mapsRead = 0; $scriptsRead = 0; $total74 = 0; $argRecords = 0
$sixdCountTested = 0; $sixdCountEqual = 0
$hits = @{ SixD = 0; SixDAll = 0; SixFKey = 0; SixFRes = 0; SameScript73 = 0; SameMap73 = 0; Prev73 = 0; Index = 0; InSixFRange = 0; GlobalKey = 0 }

foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $Root 'data\data\map') -File -Filter *.ambl)) {
    $ambl = [NarcReader]::Read([IO.File]::ReadAllBytes($file.FullName))
    if ($ambl.Error) { continue }
    $mapsRead++
    $keys = @{}; $sixd = @{}; $sixdAll = @{}; $sixfKey = @{}; $sixfRes = @{}
    $sixfCount = 0
    $amdjPath = Join-Path $Root ('data\data\map\' + $file.BaseName + '.amdj')
    if (Test-Path -LiteralPath $amdjPath) {
        $amdj = [NarcReader]::Read([IO.File]::ReadAllBytes($amdjPath))
        if (-not $amdj.Error) {
            foreach ($member in $amdj.Members) {
                if ([IO.Path]::GetExtension($member.Name).ToLowerInvariant() -ne '.bmdj') { continue }
                $r = Get-Script $member.Data
                if (-not $r.Ok) { continue }
                $memberD = New-Object System.Collections.Generic.List[int]
                $memberF = 0
                foreach ($ins in $r.Instructions) {
                    if ($ins.Opcode -eq 0x6c -and $ins.Args.Count -ge 1 -and $ins.Args[0] -is [int]) { $keys[$ins.Args[0]] = 1 }
                    elseif ($ins.Opcode -eq 0x6d) {
                        if ($ins.Args.Count -ge 1 -and $ins.Args[0] -is [int]) { $sixd[$ins.Args[0]] = 1; $memberD.Add([int]$ins.Args[0]) }
                        foreach ($a in $ins.Args) { if ($a -is [int]) { $sixdAll[$a] = 1 } }
                        $parts = New-Object System.Collections.ArrayList
                        foreach ($a in $ins.Args) { [void]$parts.Add([string]$a) }
                        $sixdTuples.Add([pscustomobject]@{ Map = $file.BaseName; Tuple = ($parts -join ', '); First = $(if ($ins.Args.Count -ge 1) { $ins.Args[0] } else { $null }) })
                    }
                    elseif ($ins.Opcode -eq 0x6f) {
                        $sixfCount++; $memberF++
                        if ($ins.Args.Count -ge 1 -and $ins.Args[0] -is [int]) { $sixfKey[$ins.Args[0]] = 1; $sixfFirst.Add([int]$ins.Args[0]) }
                        if ($ins.Args.Count -ge 2 -and $ins.Args[1] -is [int]) { $sixfRes[$ins.Args[1]] = 1 }
                    }
                }
                foreach ($v in $memberD) { $sixdCountTested++; if ($v -eq $memberF) { $sixdCountEqual++ } }
            }
        }
    }
    foreach ($v in $keys.Keys) {
        $allKeys[$v] = 1
        if (-not $allKeyMaps.ContainsKey($v)) { $allKeyMaps[$v] = @{} }
        $allKeyMaps[$v][$file.BaseName] = 1
    }

    $bmbls = @($ambl.Members | Where-Object { [IO.Path]::GetExtension($_.Name).ToLowerInvariant() -eq '.bmbl' })
    if ($bmbls.Count -eq 0) { continue }
    $scripts = New-Object System.Collections.Generic.List[object]
    $map73 = @{}
    foreach ($member in $bmbls) {
        $read = Get-Script $member.Data
        if (-not $read.Ok) { continue }
        $scripts.Add([pscustomobject]@{ Member = $member.Name; List = $read.Instructions })
        foreach ($ins in $read.Instructions) {
            if ($ins.Opcode -eq 0x73 -and $ins.Args.Count -ge 1 -and $ins.Args[0] -is [int]) { $map73[$ins.Args[0]] = 1 }
        }
    }
    foreach ($s in $scripts) {
        $scriptsRead++
        $list = $s.List
        $placementIndex = 0
        for ($i = 0; $i -lt $list.Count; $i++) {
            $ins = $list[$i]
            if ($ins.Opcode -eq 0x73) { $placementIndex++; continue }
            if ($ins.Opcode -ne 0x74) { continue }
            $total74++
            $hasArg = $ins.Args.Count -gt 0
            if ($hasArg) { $argRecords++ }
            $prev = if ($i -gt 0) { $list[$i - 1] } else { $null }
            $first = if ($hasArg) { $ins.Args[0] } else { $null }
            $isKey = ($hasArg -and $first -is [int] -and $keys.ContainsKey($first))
            if ($hasArg -and -not $isKey) {
                $h = @{
                    SixD = ($first -is [int] -and $sixd.ContainsKey($first))
                    SixDAll = ($first -is [int] -and $sixdAll.ContainsKey($first))
                    SixFKey = ($first -is [int] -and $sixfKey.ContainsKey($first))
                    SixFRes = ($first -is [int] -and $sixfRes.ContainsKey($first))
                    SameScript73 = ($first -is [int] -and @($list | Where-Object { $_.Opcode -eq 0x73 -and $_.Args.Count -ge 1 -and $_.Args[0] -eq $first }).Count -gt 0)
                    SameMap73 = ($first -is [int] -and $map73.ContainsKey($first))
                    Prev73 = ($null -ne $prev -and $prev.Opcode -eq 0x73 -and $prev.Args.Count -ge 1 -and $prev.Args[0] -eq $first)
                    Index = ($first -is [int] -and $first -eq ($placementIndex - 1))
                    InSixFRange = ($first -is [int] -and $first -ge 0 -and $first -lt $sixfCount)
                }
                foreach ($k in $h.Keys) { if ($h[$k]) { $script:hits[$k]++ } }
                $nonKey.Add([pscustomobject]@{
                    Map = $file.BaseName; Member = $s.Member; Shape = $ins.Args.Count
                    First = $first; SixD = $h.SixD; SixDAll = $h.SixDAll; SixFKey = $h.SixFKey; SixFRes = $h.SixFRes
                    SameScript73 = $h.SameScript73; SameMap73 = $h.SameMap73; Prev73 = $h.Prev73
                    Index = $h.Index; InSixFRange = $h.InSixFRange
                    SixDSize = $sixd.Count; SixFSize = $sixfKey.Count
                    GlobalKey = $false; GlobalMaps = 0
                })
            }
            if ($ins.Args.Count -eq 24) {
                $parts = New-Object System.Collections.ArrayList
                foreach ($a in $ins.Args) { [void]$parts.Add([string]$a) }
                $prevParts = @()
                if ($null -ne $prev -and $prev.Opcode -eq 0x73) { foreach ($a in $prev.Args) { $prevParts += [string]$a } }
                $shape24.Add([pscustomobject]@{
                    Map = $file.BaseName; Member = $s.Member
                    Args = @($ins.Args); Tuple = ($parts -join ', '); Prev = ($prevParts -join ', ')
                })
            }
        }
    }
}

# Cross-map test: the value is a 0x6c key of any map.
foreach ($r in $nonKey) {
    if ($r.First -is [int] -and $allKeyMaps.ContainsKey($r.First)) {
        $r.GlobalKey = $true
        $r.GlobalMaps = $allKeyMaps[$r.First].Count
        $hits.GlobalKey++
    }
}

"maps read: {0}; .bmbl scripts read: {1}; 0x74 records: {2}; with an argument: {3}" -f $mapsRead, $scriptsRead, $total74, $argRecords
"records with an argument whose first value is not a 0x6c key of the same map: {0}" -f $nonKey.Count
""
"tests. Each test is a set membership or equality on the first value of those records:"
"  a 0x6d first argument in the same map: {0} of {1}" -f $hits.SixD, $nonKey.Count
"  any integer argument of a 0x6d in the same map: {0} of {1}" -f $hits.SixDAll, $nonKey.Count
"  a 0x6f first argument in the same map: {0} of {1}" -f $hits.SixFKey, $nonKey.Count
"  a 0x6f second argument in the same map: {0} of {1}" -f $hits.SixFRes, $nonKey.Count
"  a 0x73 id anywhere in the same script: {0} of {1}" -f $hits.SameScript73, $nonKey.Count
"  a 0x73 id anywhere in the same map: {0} of {1}" -f $hits.SameMap73, $nonKey.Count
"  the 0x73 id immediately before it: {0} of {1}" -f $hits.Prev73, $nonKey.Count
"  the 0-based placement index: {0} of {1}" -f $hits.Index, $nonKey.Count
"  in 0..(0x6f count - 1) of the same map: {0} of {1}" -f $hits.InSixFRange, $nonKey.Count
"  a 0x6c key of any map in the corpus: {0} of {1}" -f $hits.GlobalKey, $nonKey.Count
""
"chance context: the candidate set size in the map of each record:"
foreach ($name in @('SixDSize', 'SixFSize')) {
    $sizes = @($nonKey | ForEach-Object { $_.$name } | Sort-Object)
    if ($sizes.Count -eq 0) { continue }
    $median = $sizes[[int][Math]::Floor($sizes.Count / 2)]
    "  {0}: min {1}, median {2}, max {3}" -f $name, $sizes[0], $median, $sizes[-1]
}
""
"0x6d first value equals the count of 0x6f rows in the same .bmdj: {0} of {1} 0x6d rows" -f $sixdCountEqual, $sixdCountTested
"the 0x6d rows in the companion .bmdj scripts: {0}" -f $sixdTuples.Count
"  first-value spread: {0} distinct" -f (@($sixdTuples | ForEach-Object { $_.First } | Sort-Object -Unique).Count)
"  top tuples:"
    $sixdTuples | Group-Object Tuple | Sort-Object Count -Descending | Select-Object -First $Show | ForEach-Object { "    {0}x ({1})" -f $_.Count, $_.Name }
"  top first values: {0}" -f (($sixdTuples | Group-Object First | Sort-Object Count -Descending | Select-Object -First $Show | ForEach-Object { '{0}x{1}' -f $_.Name, $_.Count }) -join ', ')
""
"the 0x6d hits, with the rows that hold the value:"
$shown = 0
foreach ($r in ($nonKey | Where-Object { $_.SixD })) {
    $rows = @($sixdTuples | Where-Object { $_.Map -eq $r.Map -and ($_.Tuple -split ', ') -contains [string]$r.First } | Select-Object -First 2 | ForEach-Object { $_.Tuple })
    "  {0} {1} value {2} -> {3}" -f $r.Map, $r.Member, $r.First, ($rows -join ' | ')
    $shown++
    if ($shown -ge $Show) { break }
}
""
"the 0x6f hits:"
foreach ($r in ($nonKey | Where-Object { $_.SixFKey } | Select-Object -First $Show)) {
    "  {0} {1} value {2}" -f $r.Map, $r.Member, $r.First
}
""
"non-key records with a global key match, by value (value xrecords, maps holding the key):"
$nonKey | Where-Object { $_.GlobalKey } | Group-Object First | Sort-Object Count -Descending | Select-Object -First $Show | ForEach-Object {
    "  {0} x{1}; maps holding it as a 0x6c key: {2}" -f $_.Name, $_.Count, $_.Group[0].GlobalMaps
}

""
"shape 24: {0} records" -f $shape24.Count
$groups = $shape24 | Group-Object Tuple
"distinct whole bodies: {0}; groups with a repeat: {1}" -f $groups.Count, (@($groups | Where-Object { $_.Count -gt 1 }).Count)
$extra = 0
foreach ($g in $groups) { if ($g.Count -gt 1) { $extra += $g.Count - 1 } }
"extra records in a repeat group: {0}" -f $extra
$identicalPrev = 0; $repeatGroups = 0
foreach ($g in ($groups | Where-Object { $_.Count -gt 1 })) {
    $repeatGroups++
    "  repeat x{0}: ({1})" -f $g.Count, $g.Group[0].Tuple
    foreach ($r in $g.Group) { "    {0} {1}; 0x73 ({2})" -f $r.Map, $r.Member, $r.Prev }
    $prevSet = @($g.Group | ForEach-Object { $_.Prev } | Sort-Object -Unique)
    "    distinct paired 0x73 tuples: {0}" -f $prevSet.Count
    if ($prevSet.Count -eq 1) { $identicalPrev++ }
}
"repeat groups whose paired 0x73 is also identical: {0} of {1}" -f $identicalPrev, $repeatGroups

""
"shape 24 grouped by slot 0 alone:"
$byKey = $shape24 | Group-Object { [string]$_.Args[0] }
"  distinct slot-0 values: {0}; values with more than one record: {1}" -f $byKey.Count, (@($byKey | Where-Object { $_.Count -gt 1 }).Count)
$shown = 0
foreach ($g in ($byKey | Where-Object { $_.Count -gt 1 } | Sort-Object Count -Descending)) {
    $varying = New-Object System.Collections.ArrayList
    for ($p = 0; $p -lt 24; $p++) {
        $vals = @($g.Group | ForEach-Object { [string]$_.Args[$p] } | Sort-Object -Unique)
        if ($vals.Count -gt 1) { [void]$varying.Add(('{0}({1})' -f $p, $vals.Count)) }
    }
    "  slot 0 = {0}: {1} records; varying slots: {2}" -f $g.Name, $g.Count, $(if ($varying.Count -eq 0) { 'none' } else { $varying -join ', ' })
    $shown++
    if ($shown -ge 8) { break }
}
