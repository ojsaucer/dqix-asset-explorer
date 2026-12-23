<#
.SYNOPSIS
Groups every 0x74 placement body by argument count and by argument type.

.DESCRIPTION
For every .bmbl member of map\*.ambl the script is read, and each 0x74 is kept
with its argument list, its position, and the 0x73 before it. The probe prints:
  - the count of records for each argument count, 0 to 24;
  - for each shape, the type seen at each position (integer, float, string,
    empty string), as the reader's 2-bit tag reports it;
  - for the most common shape, the value spread, repeats and what the values
    match (0x6c resource key of the same map, 0x73 id, 0-based index);
  - for the 24-argument shape, the constant positions and the string positions;
  - the records whose first argument is not a 0x6c resource key, grouped.
Types come from the tag byte in the instruction, not from a guess: tag 1 is an
integer, tag 2 a float, tag 0 a string offset.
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

function Get-Script {
    param([byte[]]$Data)
    $read = Read-ScriptBound -B $Data -Label 'member'
    if (-not $read.Ok) {
        $expanded = Try-Lz $Data
        if ($null -ne $expanded) { $read = Read-ScriptBound -B $expanded -Label 'member' }
    }
    return $read
}

$mapNames = @{}
foreach ($f in (Get-ChildItem -LiteralPath (Join-Path $Root 'data\data\map') -File -Filter *.ambl)) { $mapNames[$f.BaseName] = 1 }

$byShape = @{}
$sig = @{}
$records = New-Object System.Collections.Generic.List[object]
$nonKey = New-Object System.Collections.Generic.List[object]
$scriptsRead = 0; $mapsRead = 0
$shaShown = $false

foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $Root 'data\data\map') -File -Filter *.ambl)) {
    $ambl = [NarcReader]::Read([IO.File]::ReadAllBytes($file.FullName))
    if ($ambl.Error) { continue }
    $mapsRead++
    $keys = @{}
    $amdjPath = Join-Path $Root ('data\data\map\' + $file.BaseName + '.amdj')
    if (Test-Path -LiteralPath $amdjPath) {
        $amdj = [NarcReader]::Read([IO.File]::ReadAllBytes($amdjPath))
        if (-not $amdj.Error) {
            foreach ($member in $amdj.Members) {
                if ([IO.Path]::GetExtension($member.Name).ToLowerInvariant() -ne '.bmdj') { continue }
                $r = Get-Script $member.Data
                if (-not $r.Ok) { continue }
                foreach ($ins in $r.Instructions) {
                    if ($ins.Opcode -eq 0x6c -and $ins.Args.Count -ge 1 -and $ins.Args[0] -is [int]) { $keys[$ins.Args[0]] = 1 }
                }
            }
        }
    }
    foreach ($member in $ambl.Members) {
        if ([IO.Path]::GetExtension($member.Name).ToLowerInvariant() -ne '.bmbl') { continue }
        $data = $member.Data
        if ($data.Length -ge 4 -and ($data[0] -eq 0x10 -or $data[0] -eq 0x11)) {
            $expanded = Try-Lz $data
            if ($null -ne $expanded) { $data = $expanded }
        }
        $read = Read-ScriptBound -B $data -Label $member.Name
        if (-not $read.Ok) { continue }
        $scriptsRead++
        if ($script:shaShown -eq $false -and @($read.Instructions | Where-Object { $_.Opcode -eq 0x74 }).Count -gt 0) {
            $script:shaShown = $true
            $sha = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($data)).Replace('-', '').ToLowerInvariant()
            "measured member: {0}/{1}, {2} bytes, SHA-256 {3}" -f $file.BaseName, $member.Name, $data.Length, $sha
        }
        $list = $read.Instructions
        $placementIndex = 0
        for ($i = 0; $i -lt $list.Count; $i++) {
            $ins = $list[$i]
            if ($ins.Opcode -eq 0x73) { $placementIndex++; continue }
            if ($ins.Opcode -ne 0x74) { continue }
            $prev = if ($i -gt 0) { $list[$i - 1] } else { $null }
            $n = $ins.Args.Count
            # type string, as the tag byte gives it
            $types = @()
            foreach ($a in $ins.Args) {
                if ($a -is [float]) { $types += 'f' }
                elseif ($a -is [string]) { $types += $(if ($a -eq '') { 'e' } else { 's' }) }
                else { $types += 'i' }
            }
            $sigKey = $types -join ''
            if (-not $byShape.ContainsKey($n)) { $byShape[$n] = 0; $sig[$n] = @{} }
            $byShape[$n]++
            if (-not $sig[$n].ContainsKey($sigKey)) { $sig[$n][$sigKey] = 0 }
            $sig[$n][$sigKey]++
            $first = $ins.Args[0]
            $isKey = ($n -gt 0 -and $first -is [int] -and $keys.ContainsKey($first))
            $eqPrev = ($n -gt 0 -and $null -ne $prev -and $prev.Opcode -eq 0x73 -and $prev.Args.Count -gt 0 -and $prev.Args[0] -is [int] -and $first -is [int] -and $prev.Args[0] -eq $first)
            $eqIndex = ($n -gt 0 -and $first -is [int] -and $first -eq ($placementIndex - 1))
            $mapString = 0
            foreach ($a in $ins.Args) { if ($a -is [string] -and $mapNames.ContainsKey($a)) { $mapString++ } }
            $parts = New-Object System.Collections.ArrayList
            foreach ($a in $ins.Args) { [void]$parts.Add([string]$a) }
            $row = [pscustomobject]@{
                Map = $file.BaseName; Member = $member.Name; Shape = $n; Types = $sigKey
                Args = ($parts -join ', '); IsKey = $isKey; EqPrev = $eqPrev; EqIndex = $eqIndex
                MapString = $mapString; First = $first
            }
            $records.Add($row)
            if ($n -gt 0 -and -not $isKey) { $nonKey.Add($row) }
        }
    }
}

"maps read: {0}; .bmbl scripts read: {1}; 0x74 records: {2}" -f $mapsRead, $scriptsRead, $records.Count
""
"records by argument count:"
foreach ($n in ($byShape.Keys | Sort-Object)) {
    $sigText = (($sig[$n].GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} x{1}' -f $_.Key, $_.Value }) -join ', ')
    "  {0,2} args: {1,5} records   types: {2}" -f $n, $byShape[$n], $sigText
}

""
"per position, for the shapes that matter:"
foreach ($n in @(1, 3, 4, 7, 10, 24)) {
    if (-not $byShape.ContainsKey($n)) { continue }
    $subset = @($records | Where-Object { $_.Shape -eq $n })
    "  shape {0} ({1} records):" -f $n, $subset.Count
    for ($p = 0; $p -lt $n; $p++) {
        $counts = @{}
        foreach ($r in $subset) {
            $k = $r.Types[$p]
            if (-not $counts.ContainsKey($k)) { $counts[$k] = 0 }
            $counts[$k]++
        }
        $text = (($counts.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ')
        "    arg {0,2}: {1}" -f $p, $text
    }
}

# The most common shape, and its values.
$common = ($byShape.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1)
$cn = [int]$common.Key
""
"most common shape: {0} arguments ({1} records, {2:P1} of all)" -f $cn, $common.Value, ($common.Value / $records.Count)
$subset = @($records | Where-Object { $_.Shape -eq $cn })
$values = @{}
foreach ($r in $subset) { $v = [string]$r.First; if (-not $values.ContainsKey($v)) { $values[$v] = 0 }; $values[$v]++ }
"  distinct first values: {0}; repeated: {1}" -f $values.Count, (@($values.Values | Where-Object { $_ -gt 1 }).Count)
"  top values: {0}" -f (($values.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First $Show | ForEach-Object { '{0} x{1}' -f $_.Key, $_.Value }) -join ', ')
"  first value is a 0x6c key of the same map: {0} of {1}" -f (@($subset | Where-Object { $_.IsKey }).Count), $subset.Count
"  first value equals the 0x73 id: {0}" -f (@($subset | Where-Object { $_.EqPrev }).Count)
"  first value equals the 0-based placement index: {0}" -f (@($subset | Where-Object { $_.EqIndex }).Count)
"  records with a map-name string: {0}" -f (@($subset | Where-Object { $_.MapString -gt 0 }).Count)
"  distinct whole records: {0}" -f (@($subset | ForEach-Object { $_.Args } | Sort-Object -Unique).Count)

# The 24-argument shape.
if ($byShape.ContainsKey(24)) {
    $subset = @($records | Where-Object { $_.Shape -eq 24 })
    ""
    "shape 24 ({0} records):" -f $subset.Count
    for ($p = 0; $p -lt 24; $p++) {
        $vals = @{}
        foreach ($r in $subset) {
            $parts = $r.Args -split ', '
            $v = if ($p -lt $parts.Count) { $parts[$p] } else { '?' }
            if (-not $vals.ContainsKey($v)) { $vals[$v] = 0 }
            $vals[$v]++
        }
        $top = (($vals.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 3 | ForEach-Object { '{0} x{1}' -f $_.Key, $_.Value }) -join ', ')
        "  arg {0,2}: {1,3} distinct; {2}" -f $p, $vals.Count, $top
    }
    "  first value is a 0x6c key: {0} of {1}" -f (@($subset | Where-Object { $_.IsKey }).Count), $subset.Count
    "  a string is a map archive name: {0} of {1}" -f (@($subset | Where-Object { $_.MapString -gt 0 }).Count), $subset.Count
    "  distinct whole records: {0}" -f (@($subset | ForEach-Object { $_.Args } | Sort-Object -Unique).Count)
}

# The tail: first argument is not a resource key.
""
"records with an argument whose first value is not a 0x6c key: {0}" -f $nonKey.Count
"  by shape: {0}" -f (($nonKey | Group-Object Shape | Sort-Object Count -Descending | ForEach-Object { '{0} x{1}' -f $_.Name, $_.Count }) -join ', ')
"  first value equals the 0x73 id: {0}" -f (@($nonKey | Where-Object { $_.EqPrev }).Count)
"  first value equals the 0-based index: {0}" -f (@($nonKey | Where-Object { $_.EqIndex }).Count)
"  first value types: {0}" -f (($nonKey | Group-Object { $_.Types.Substring(0, 1) } | ForEach-Object { '{0} x{1}' -f $_.Name, $_.Count }) -join ', ')
"  top first values: {0}" -f (($nonKey | Group-Object First | Sort-Object Count -Descending | Select-Object -First $Show | ForEach-Object { '{0} x{1}' -f $_.Name, $_.Count }) -join ', ')
$nonKey | Select-Object -First 8 | ForEach-Object { "  {0} {1} [{2}] ({3})" -f $_.Map, $_.Member, $_.Types, $_.Args }
