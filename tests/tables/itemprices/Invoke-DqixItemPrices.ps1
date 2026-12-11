# Read-only item prices. It copies the item packages out of the ROM into its own output folder
# (never the ROM or a prepared workspace), then decodes the price words with
# tests/tables/itemprices/DqixItemPrices.cs. The GPC2 container reader is the items table's.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Out = (Join-Path $env:TEMP 'a03-itemprices'),
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv')
)

$ErrorActionPreference = 'Stop'
$romPath = (Resolve-Path -LiteralPath $Rom).Path
$censusPath = (Resolve-Path -LiteralPath $Census).Path
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$outPath = (Resolve-Path -LiteralPath $Out).Path
$rawDir = Join-Path $outPath 'packages'
if (-not (Test-Path -LiteralPath $rawDir)) { New-Item -ItemType Directory -Path $rawDir -Force | Out-Null }

$rows = Import-Csv -LiteralPath $censusPath
$wanted = @{}
foreach ($row in $rows) {
    if ($row.layer -ne 'rom') { continue }
    if ($row.path -notmatch '^data/data/prm/(itemname|itemdt_[a-z]*|itemdt)\.gp2$') { continue }
    $wanted[$row.path] = $row
}
if ($wanted.Count -eq 0) { throw 'The census holds no item packages; run Invoke-DqixRomCensus.ps1 first.' }

$stream = [System.IO.File]::OpenRead($romPath)
try {
    foreach ($name in ($wanted.Keys | Sort-Object)) {
        $row = $wanted[$name]
        $target = Join-Path $rawDir (Split-Path -Leaf $name)
        $size = [int]$row.size
        $buffer = New-Object byte[] $size
        $stream.Position = [long]$row.offset
        $read = 0
        while ($read -lt $size) {
            $got = $stream.Read($buffer, $read, $size - $read)
            if ($got -le 0) { throw ("Short read on " + $name) }
            $read += $got
        }
        [System.IO.File]::WriteAllBytes($target, $buffer)
    }
}
finally { $stream.Dispose() }
Write-Host ("extracted " + $wanted.Count + " packages to " + $rawDir)

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'tests\tables\items\DqixItemsTable.cs'),
    (Join-Path $PSScriptRoot 'DqixItemPrices.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop

$json = [DqixItemPrices]::Run($rawDir, $outPath)
Write-Host ("summary: " + $json)
