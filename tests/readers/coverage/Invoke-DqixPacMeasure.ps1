# PAC measure: every `.pac` occurrence against the named-record chain rule.
#
# Read-only. Re-measures the list in docs/specs/pac-named-entry-chain.md, which was written
# before the chain rule accepted zero padding after the terminator and the 0xFFFFFFFF end
# marker. Splits physical files from nested members, so the two numbers are never added.
[CmdletBinding()]
param(
    [string]$RomPath = 'C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds',
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v4\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-pac')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }
function U32([byte[]]$b, [int]$o) { return ([int]$b[$o]) -bor ([int]$b[$o + 1] -shl 8) -bor ([int]$b[$o + 2] -shl 16) -bor ([int]$b[$o + 3] -shl 24) }

function Test-PacChain([byte[]]$b) {
    $len = $b.Length
    $pos = 0
    $members = 0
    $names = New-Object System.Collections.Generic.List[string]
    while ($true) {
        if ($pos + 80 -gt $len) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "record header runs past the end at $pos" } }
        $s = U32 $b ($pos + 68)
        $st = U32 $b ($pos + 72)
        if ($s -eq 0xFFFFFFFF -and $st -eq 0xFFFFFFFF) { return [pscustomobject]@{ ok = $true; members = $members; names = $names; reason = "FFFFFFFF end marker at $pos" } }
        $allZero = $true
        for ($i = 0; $i -lt 80; $i++) { if ($b[$pos + $i] -ne 0) { $allZero = $false; break } }
        if ($allZero) {
            for ($i = $pos; $i -lt $len; $i++) { if ($b[$i] -ne 0) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "non-zero byte after the terminator at $i" } } }
            return [pscustomobject]@{ ok = $true; members = $members; names = $names; reason = "zero terminator at $pos" }
        }
        $nul = -1
        for ($i = 0; $i -lt 64; $i++) { if ($b[$pos + $i] -eq 0) { $nul = $i; break } }
        if ($nul -lt 0) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "no NUL in the name field at $pos" } }
        $hdr = U32 $b ($pos + 64); $size = U32 $b ($pos + 68); $stride = U32 $b ($pos + 72)
        if ($hdr -ne 80) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "header size $hdr is not 80 at $pos" } }
        $expect = (80 + $size + 15) -band (-bnot 15)
        if ($stride -ne $expect) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "stride $stride is not $expect at $pos" } }
        if ($pos + 80 + $size -gt $len) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = "data runs past the end at $pos" } }
        $name = ''
        if ($nul -gt 0) { $chars = New-Object char[] $nul; for ($i = 0; $i -lt $nul; $i++) { $chars[$i] = [char]$b[$pos + $i] }; $name = -join $chars }
        $names.Add($name); $members++
        if ($members -gt 4096) { return [pscustomobject]@{ ok = $false; members = $members; names = $names; reason = 'more than 4096 records' } }
        $pos += $stride
    }
}

$rows = Import-Csv -LiteralPath $Census
$byPath = @{}
foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$path, [int]$guard) {
    if ($memo.ContainsKey($path)) { return $memo[$path] }
    if ($guard -le 0) { throw 'container chain too deep' }
    $r = $byPath[$path]
    $o = [long]$r.offset
    if ([int]$r.depth -gt 0) { $o = $o + (AbsOffset ([string]$r.container) ($guard - 1)) }
    $memo[$path] = $o
    return $o
}

$pacs = @($rows | Where-Object { $_.path -match '\.pac$' })
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$findings = New-Object System.Collections.Generic.List[object]
foreach ($r in $pacs) {
    $abs = AbsOffset ([string]$r.path) 32
    $size = [int]$r.size
    $buf = New-Object byte[] $size
    $rom.Position = $abs
    $got = 0
    while ($got -lt $size) { $n = $rom.Read($buf, $got, $size - $got); if ($n -le 0) { break }; $got += $n }
    $res = Test-PacChain $buf
    $findings.Add([pscustomobject]@{
            path = $r.path; layer = $r.layer; container = $r.container; size = $size
            opened = $res.ok; records = $res.members; reason = $res.reason
            first_name = $(if ($res.names.Count -gt 0) { $res.names[0] } else { '' })
            census_structure = $r.structure
        })
}
$rom.Dispose()

$findings | Export-Csv -LiteralPath (Join-Path $Out 'pac-files.csv') -NoTypeInformation -Encoding UTF8
$physical = @($findings | Where-Object { $_.layer -eq 'rom' })
$members = @($findings | Where-Object { $_.layer -eq 'member' })
$physOpen = @($physical | Where-Object { $_.opened })
$physShut = @($physical | Where-Object { -not $_.opened })
$memOpen = @($members | Where-Object { $_.opened })
$memShut = @($members | Where-Object { -not $_.opened })
$summary = [pscustomobject]@{
    schema = 'dqix-pac-measure-1'
    pac_occurrences = $findings.Count
    physical_files = $physical.Count
    physical_opened = $physOpen.Count
    physical_refused = $physShut.Count
    member_files = $members.Count
    members_opened = $memOpen.Count
    members_refused = $memShut.Count
    records_in_physical = ($physOpen | Measure-Object -Property records -Sum).Sum
    records_in_members = ($memOpen | Measure-Object -Property records -Sum).Sum
    refused_names = @($physShut | ForEach-Object { $_.path })
}
$summary | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $Out 'pac-summary.json') -Encoding UTF8

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("PAC occurrences: $($findings.Count)")
$lines.Add("  physical files: $($physical.Count), opened $($physOpen.Count), refused $($physShut.Count), records $(($physOpen | Measure-Object -Property records -Sum).Sum)")
$lines.Add("  nested members: $($members.Count), opened $($memOpen.Count), refused $($memShut.Count), records $(($memOpen | Measure-Object -Property records -Sum).Sum)")
$lines.Add('')
$lines.Add('physical files that stay refused:')
foreach ($f in $physShut) { $lines.Add(("  {0} size={1}: {2}" -f $f.path, $f.size, $f.reason)) }
$lines.Add('')
$lines.Add('nested members that stay refused, first 10:')
foreach ($f in ($memShut | Select-Object -First 10)) { $lines.Add(("  {0} size={1}: {2}" -f $f.path, $f.size, $f.reason)) }
$lines | Set-Content -LiteralPath (Join-Path $Out 'pac-report.txt') -Encoding UTF8
$lines | ForEach-Object { Write-Output $_ }
exit 0
