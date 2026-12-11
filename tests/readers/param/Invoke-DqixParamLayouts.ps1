# Read-only param-block run. It copies the 13 members of data/data/tmap/param.pac out of the ROM by
# their census offsets, checks each copy against the census SHA-256, then proves the 24-byte record
# grid. It writes only to -Out; the ROM and any prepared workspace are only read.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-param')
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
Add-Type -Path (Join-Path $PSScriptRoot 'DqixParamLayouts.cs') -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop

$raw = Join-Path $Out 'raw'
if (-not (Test-Path -LiteralPath $raw)) { New-Item -ItemType Directory -Path $raw -Force | Out-Null }

$rows = Import-Csv -LiteralPath $Census
$container = $rows | Where-Object { $_.path -eq 'data/data/tmap/param.pac' -and $_.layer -eq 'rom' } | Select-Object -First 1
if (-not $container) { throw 'The census has no file row for data/data/tmap/param.pac.' }
$members = @($rows | Where-Object { $_.container -eq 'data/data/tmap/param.pac' -and $_.layer -eq 'member' })
if ($members.Count -eq 0) { throw 'The census lists no members of data/data/tmap/param.pac.' }

$romBytes = [System.IO.File]::ReadAllBytes($Rom)
$base = [int64]$container.offset
$sha = [System.Security.Cryptography.SHA256]::Create()
$matched = 0
foreach ($m in $members) {
    $start = $base + [int64]$m.offset
    $len = [int]$m.size
    $slice = New-Object byte[] $len
    [Array]::Copy($romBytes, $start, $slice, 0, $len)
    $hash = ([BitConverter]::ToString($sha.ComputeHash($slice))).Replace('-', '').ToLowerInvariant()
    if ($hash -ne $m.sha256.ToLowerInvariant()) {
        Write-Host ("REFUSED " + $m.member_name + ": census SHA-256 " + $m.sha256 + " but the ROM bytes hash to " + $hash)
        continue
    }
    [System.IO.File]::WriteAllBytes((Join-Path $raw $m.member_name), $slice)
    $matched++
}
Write-Host ("members " + $members.Count + ", SHA-256 matched and written " + $matched)
if ($matched -ne $members.Count) { throw 'Not every param member matched its census SHA-256.' }

$summaryPath = [DqixParamLayouts]::Run($raw, $Out)
$s = Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json
Write-Host ("summary: " + $summaryPath)
Write-Host ("files " + $s.Files + " records " + $s.Records + " stride " + $s.Stride +
    " markerEveryRecord " + $s.MarkerWordAtPlus4Is0xFF + " gapsAll24 " + $s.GapsAll24 +
    " sameTailLength " + $s.TailLengthSameInEveryFile)
foreach ($f in $s.FileRows) {
    Write-Host ("  " + $f.Name + ": " + $f.Records + " records, tail offset " + $f.TailOffset + ", tail " + $f.TailLength + " B, zeros at end " + ($f.TailHex.Length - $f.TailHex.TrimEnd('0').Length))
}
Write-Host ("rows " + $s.Records + "; csv " + (Join-Path $Out 'param-records.csv'))
