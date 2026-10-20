<#
.SYNOPSIS
Tests the public source-level map index against a synthetic complete 268-source corpus.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 process. The test writes only a temporary
fixture tree, never production assets. It verifies the exact corpus gate, hash-bound
rows, source-only output, and the fresh-output boundary.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ('DqixObg' -as [type]) { throw 'Run this script in a fresh PowerShell process.' }
$script:checks = 0
function Assert([string]$Name, [bool]$Condition) {
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:checks++
}
function Reject([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $exception = $null
    try { & $Action | Out-Null } catch {
        $exception = $_.Exception
        while ($null -ne $exception.InnerException) { $exception = $exception.InnerException }
    }
    Assert $Name ($null -ne $exception -and $exception.Message -match $Pattern)
}
function W16([byte[]]$Bytes, [int]$Offset, [int]$Value) {
    $Bytes[$Offset] = $Value -band 255
    $Bytes[$Offset + 1] = ($Value -shr 8) -band 255
}
function W32([byte[]]$Bytes, [int]$Offset, [long]$Value) {
    for ($i = 0; $i -lt 4; $i++) { $Bytes[$Offset + $i] = ($Value -shr (8 * $i)) -band 255 }
}
function Fixture([int]$Width = 3, [int]$Height = 2, [int]$Count = 3) {
    $bytes = New-Object byte[] (40 + 32 * $Count + 2 * $Width * $Height)
    $bytes[0] = $Width; $bytes[1] = $Height; $bytes[3] = 0xb5
    W32 $bytes 4 $Count
    W16 $bytes 8 0xffff
    W16 $bytes 10 0x801f
    W16 $bytes 12 0x03e0
    W16 $bytes 14 0x7c00
    W16 $bytes 16 0x4210
    W16 $bytes 38 0x7fff
    return ,$bytes
}

if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('opencode\dqix-map-sources-test-' + [guid]::NewGuid().ToString('N')) }
$root = [IO.Path]::GetFullPath($TestRoot)
if (Test-Path -LiteralPath $root) { throw 'Test root must be fresh.' }
[void][IO.Directory]::CreateDirectory($root)
try {
    $inventoryDirectory = Join-Path $root 'TEXTURE_2D'
    $assetDirectory = Join-Path $root 'assets'
    [void][IO.Directory]::CreateDirectory($inventoryDirectory)
    [void][IO.Directory]::CreateDirectory($assetDirectory)
    $inventoryPath = Join-Path $inventoryDirectory 'files.csv'
    $bytes = Fixture
    $rows = [Collections.Generic.List[object]]::new()
    for ($i = 0; $i -lt 268; $i++) {
        $name = 'map{0:D4}.obg' -f $i
        $path = Join-Path $assetDirectory $name
        [IO.File]::WriteAllBytes($path, $bytes)
        $rows.Add([pscustomobject][ordered]@{
            Id = 'd{0:D7}' -f $i
            Source = 'data\pack_lv5\minimap.gp2 > ' + $name
            Path = $path
        })
    }
    $rows | Export-Csv -LiteralPath $inventoryPath -NoTypeInformation -Encoding UTF8
    $output = Join-Path $root 'TEXTURE_MAPS'
    & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventoryPath -OutputPath $output | Out-Null

    $summary = Get-Content -LiteralPath (Join-Path $output 'summary.json') -Raw | ConvertFrom-Json
    Assert 'summary records the complete source corpus' ($summary.Sources -eq 268)
    Assert 'summary reports no native tile admissions' ($summary.NativeTileTargets -eq 0 -and $summary.NativeAdmissions -eq 0)
    Assert 'summary reports no inspection or replacement previews' ($summary.InspectionPreviews -eq 0 -and $summary.AssembledPreviewsAreReplacementAssets -eq $false)
    Assert 'summary is source-preview-only and binds the inventory' ($summary.Scope -eq 'source-preview-only' -and $summary.InventorySHA256 -eq (Get-FileHash -LiteralPath $inventoryPath -Algorithm SHA256).Hash.ToLowerInvariant())

    $index = @(Import-Csv -LiteralPath (Join-Path $output 'obg-sources.csv'))
    Assert 'index has exactly 268 rows' ($index.Count -eq 268)
    Assert 'index has 268 distinct source identities' (@($index | Select-Object -ExpandProperty Source -Unique).Count -eq 268)
    $first = $index | Where-Object { $_.Source -eq 'data\pack_lv5\minimap.gp2 > map0000.obg' } | Select-Object -First 1
    Assert 'first row has the expected source identity and name' ($null -ne $first -and $first.Name -eq 'map0000' -and $first.OriginalId -eq 'TEXTURE_2D:d0000000')
    Assert 'first row is an absolute hash-bound source path' ([IO.Path]::IsPathRooted($first.SourcePath) -and $first.SourceSHA256 -eq (Get-FileHash -LiteralPath $first.SourcePath -Algorithm SHA256).Hash.ToLowerInvariant())
    Assert 'first row has the parsed native dimensions and tile count' ($first.Width -eq '24' -and $first.Height -eq '16' -and $first.TileCount -eq '3')
    Assert 'first row is source-preview-only with no inspection PNG' ($first.Disposition -eq 'source-preview-only' -and [string]::IsNullOrEmpty($first.PreviewPath))
    Assert 'output contains only the source index and summary' (@(Get-ChildItem -LiteralPath $output -File | Select-Object -ExpandProperty Name | Sort-Object) -join ',' -eq 'obg-sources.csv,summary.json')

    Reject 'existing output is rejected as non-fresh' {
        & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventoryPath -OutputPath $output | Out-Null
    } 'must be fresh'
    $incompletePath = Join-Path $inventoryDirectory 'incomplete.csv'
    $rows | Select-Object -First 267 | Export-Csv -LiteralPath $incompletePath -NoTypeInformation -Encoding UTF8
    Reject 'incomplete corpus is rejected' {
        & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $incompletePath -OutputPath (Join-Path $root 'TEXTURE_MAPS_INCOMPLETE') | Out-Null
    } '268-source'
    Write-Host "Map source tests passed: $script:checks checks."
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
