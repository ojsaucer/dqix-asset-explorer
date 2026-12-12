# SDAT inventory: make the audio population visible and counted.
#
# Read-only. It reads each `.sdat` in the census at its true ROM offset, parses it with the
# application's own SDAT reader (`DqixSdatArchive.Read`), and counts sequences, sequence archives,
# banks, wave archives, samples and streams. It counts the `#define` lines in each `.sadl`.
# It does not decode or render audio; the app already does that.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Census,
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][string]$CodeRoot,
    [string]$Out = (Join-Path $env:TEMP 'a03-sdat')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }
Add-Type -Path @((Join-Path $CodeRoot 'DqixExportRules.cs'), (Join-Path $CodeRoot 'DqixAudioInventory.cs')) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop

$rows = @(Import-Csv -LiteralPath $Census)
$byPath = @{}
foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$path, [int]$guard) {
    if ($memo.ContainsKey($path)) { return $memo[$path] }
    $r = $byPath[$path]; $o = [long]$r.offset
    if ([int]$r.depth -gt 0) { $o = $o + (AbsOffset ([string]$r.container) ($guard - 1)) }
    $memo[$path] = $o; return $o
}
function ReadAt($rom, [string]$path, [int]$size) {
    $buf = New-Object byte[] $size
    $rom.Position = (AbsOffset $path 32)
    $got = 0
    while ($got -lt $size) { $n = $rom.Read($buf, $got, $size - $got); if ($n -le 0) { break }; $got += $n }
    return $buf
}

$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$sdats = New-Object System.Collections.Generic.List[object]
$sadls = New-Object System.Collections.Generic.List[object]
foreach ($r in $rows) {
    if ($r.layer -ne 'rom') { continue }
    if ($r.path -match '\.sdat$') {
        $bytes = ReadAt $rom $r.path ([int]$r.size)
        $a = [DqixSdat]::Read($bytes, $r.path)
        $sdats.Add([pscustomobject]@{
                path = $r.path; bytes = [int]$r.size
                sequences = $a.Sequences; sequence_archives = $a.SequenceArchives
                banks = $a.Banks; wave_archives = $a.WaveArchives
                samples = $a.Samples.Count; streams = $a.Streams.Count
                describe = $a.Describe()
            })
    }
    elseif ($r.path -match '\.sadl$') {
        $bytes = ReadAt $rom $r.path ([int]$r.size)
        $text = [Text.Encoding]::ASCII.GetString($bytes)
        $lines = $text -split "`r?`n"
        $defines = @($lines | Where-Object { $_ -match '^\s*#define\b' })
        $prefixes = @{}
        foreach ($d in $defines) {
            if ($d -match '^\s*#define\s+([A-Za-z]+)_') { $k = $Matches[1]; if (-not $prefixes.ContainsKey($k)) { $prefixes[$k] = 0 }; $prefixes[$k]++ }
            else { if (-not $prefixes.ContainsKey('other')) { $prefixes['other'] = 0 }; $prefixes['other']++ }
        }
        $sadls.Add([pscustomobject]@{
                path = $r.path; bytes = [int]$r.size; lines = @($lines).Count
                defines = $defines.Count
                prefix_counts = (($prefixes.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join ' ')
                includes = @($lines | Where-Object { $_ -match '^\s*#include' }).Count
            })
    }
}
$rom.Dispose()

$sdats | Export-Csv -LiteralPath (Join-Path $Out 'sdat-inventory.csv') -NoTypeInformation -Encoding UTF8
$sadls | Export-Csv -LiteralPath (Join-Path $Out 'sadl-inventory.csv') -NoTypeInformation -Encoding UTF8
$totals = [pscustomobject]@{
    schema              = 'dqix-sdat-inventory-1'
    sdat_files          = $sdats.Count
    sequences           = ($sdats | Measure-Object sequences -Sum).Sum
    sequence_archives   = ($sdats | Measure-Object sequence_archives -Sum).Sum
    banks               = ($sdats | Measure-Object banks -Sum).Sum
    wave_archives       = ($sdats | Measure-Object wave_archives -Sum).Sum
    samples             = ($sdats | Measure-Object samples -Sum).Sum
    streams             = ($sdats | Measure-Object streams -Sum).Sum
    sadl_files          = $sadls.Count
    sadl_defines        = ($sadls | Measure-Object defines -Sum).Sum
    population_rows     = [int](($sdats | Measure-Object sequences -Sum).Sum + ($sdats | Measure-Object sequence_archives -Sum).Sum + ($sdats | Measure-Object banks -Sum).Sum + ($sdats | Measure-Object wave_archives -Sum).Sum + ($sdats | Measure-Object samples -Sum).Sum + ($sdats | Measure-Object streams -Sum).Sum)
}
$totals | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'sdat-totals.json') -Encoding UTF8
$totals | ConvertTo-Json | Write-Output
$sdats | Format-Table path, bytes, sequences, sequence_archives, banks, wave_archives, samples, streams -AutoSize | Out-String -Width 200 | Write-Output
$sadls | Format-Table path, lines, defines, prefix_counts -AutoSize | Out-String -Width 200 | Write-Output
exit 0
